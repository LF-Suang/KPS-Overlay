// KPS Overlay - tosu state client (WinHTTP WebSocket, loopback only)
//
// Connects to a locally running tosu instance (default ws://127.0.0.1:24050/websocket/v2)
// and reports, via a caller-supplied callback, whether we currently have live osu!
// data, which display mode/preset to use, whether the user is actually playing, and
// whether a new run (fresh play or quick-retry) just started.
//
// Design notes / verified behaviour:
//  * Only /websocket/v2 is used. /websocket/v2/precise (per-key state) is never
//    opened: that endpoint is not needed here and replay key data is deliberately
//    not probed.
//  * The MinGW-w64 8.1.0 winhttp.h (2018) declares only the classic WinHTTP API.
//    It has NO prototypes, enums or constants for the WebSocket functions, although
//    winhttp.dll exports them. They are therefore resolved dynamically at runtime
//    via GetProcAddress; the base WinHTTP calls are linked normally against
//    libwinhttp.a (which is present and declares them).
//  * The upgraded WebSocket handle does not honour WinHTTP receive timeouts
//    (verified: a blocking receive on a silent server blocks forever), and
//    WinHttpWebSocketClose/Shutdown do not unblock a pending receive. So the
//    watchdog enforces the "stale" deadline by calling WinHttpCloseHandle on the
//    live socket from its own thread; this is verified to return promptly and to
//    make the pending receive return 12017 (ERROR_WINHTTP_OPERATION_CANCELLED).
//    The worker then reconnects. Ownership is handed over under a mutex so the
//    socket is closed exactly once.
//  * Fail closed: on disconnect, stale timeout, or a tosu error payload, the client
//    reports connected=false and playing=false. The last known mode string is kept
//    so an offline overlay can still draw the right keys (totals stay frozen).
//
// This header intentionally owns only the tosu link. The rest of the application
// owns input capture, counting, persistence and the local HTTP/WS server.
//
// Required from main:
//     #include "tosu.hpp"
//     void onTosu(bool connected, const std::string& mode,
//                 bool playing, bool newRun) { ... }   // called on a worker thread
//
// Callback contract:
//  * `connected` - true while live osu! data is flowing from tosu.
//  * `mode`      - "std" | "taiko" | "catch" | "<n>k" (e.g. "4k", "7k", "10k");
//                  "" until the first usable sample. Last value is retained while
//                  disconnected so offline rendering still knows the layout.
//  * `playing`   - true only during actual local gameplay. Watching a replay,
//                  spectating another player, menus and result screens are false.
//  * `newRun`    - true for exactly one callback when a fresh play or a quick retry
//                  is detected (caller should reset the per-run peak/counters).
//
// The callback is invoked from an internal worker thread (and, for the initial
// fail-closed state, once from start()'s caller). It must be thread-safe and must
// not call stopTosu()/startTosu() on itself.

#ifndef KPSOVERLAY_TOSU_HPP
#define KPSOVERLAY_TOSU_HPP

#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif

#include <windows.h>
#include <winhttp.h>

#include "json.hpp"

#include <atomic>
#include <chrono>
#include <cmath>
#include <condition_variable>
#include <cstdint>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

// Alias as requested; harmless if the includer also aliases it identically.
using json = nlohmann::json;

// Implemented by main.cpp. Called from the tosu rx thread.
// Declared here so the client can invoke it; documented in the façade below.
void onTosu(bool connected, const std::string& mode, bool playing, bool newRun);

namespace kp_tosu {

// ---------------------------------------------------------------------------
// Runtime-resolved WebSocket ABI (absent from the old MinGW winhttp.h).
// ---------------------------------------------------------------------------

#ifndef WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET
#define WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET 114
#endif

// Buffer type returned by WinHttpWebSocketReceive (winhttp.h enum, absent here).
// Matches WINHTTP_WEB_SOCKET_BUFFER_TYPE in Windows SDK winhttp.h.
enum WsBufferType : int {
    WS_BUF_BINARY_MESSAGE  = 0,
    WS_BUF_BINARY_FRAGMENT = 1,
    WS_BUF_UTF8_MESSAGE    = 2,
    WS_BUF_UTF8_FRAGMENT   = 3,
    WS_BUF_CLOSE           = 4
};

typedef HINTERNET (WINAPI *PFN_WsCompleteUpgrade)(HINTERNET, LPDWORD);
typedef DWORD     (WINAPI *PFN_WsSend)(HINTERNET, int, const void*, DWORD);
typedef DWORD     (WINAPI *PFN_WsReceive)(HINTERNET, void*, DWORD, DWORD*, DWORD*);
typedef DWORD     (WINAPI *PFN_WsClose)(HINTERNET, USHORT, const void*, DWORD);

struct WsApi {
    PFN_WsCompleteUpgrade completeUpgrade = nullptr;
    PFN_WsSend            send           = nullptr;   // reserved for future use
    PFN_WsReceive         receive        = nullptr;
    PFN_WsClose           close          = nullptr;   // graceful close (not for cancel)

    bool ok() const { return completeUpgrade && receive && close; }

    static const WsApi& get() {
        static WsApi api = load();
        return api;
    }

private:
    // FARPROC -> function pointer without triggering -Wcast-function-type.
    template <class Fn>
    static Fn resolve(HMODULE m, const char* name) {
        union { FARPROC raw; Fn fn; } u;
        u.raw = ::GetProcAddress(m, name);
        return u.fn;
    }

    static WsApi load() {
        WsApi a;
        HMODULE m = ::LoadLibraryW(L"winhttp.dll");
        if (!m) return a;
        a.completeUpgrade = resolve<PFN_WsCompleteUpgrade>(m, "WinHttpWebSocketCompleteUpgrade");
        a.send            = resolve<PFN_WsSend>(m, "WinHttpWebSocketSend");
        a.receive         = resolve<PFN_WsReceive>(m, "WinHttpWebSocketReceive");
        a.close           = resolve<PFN_WsClose>(m, "WinHttpWebSocketClose");
        return a;
    }
};

// ---------------------------------------------------------------------------
// JSON helpers (defensive; never throw on missing/odd shapes).
// ---------------------------------------------------------------------------

inline const json* at(const json& j, std::initializer_list<const char*> path) {
    const json* cur = &j;
    for (const char* key : path) {
        if (!cur->is_object()) return nullptr;
        auto it = cur->find(key);
        if (it == cur->end()) return nullptr;
        cur = &(*it);
    }
    return cur;
}

inline double num(const json& j, std::initializer_list<const char*> path, double dflt = 0.0) {
    const json* p = at(j, path);
    if (!p) return dflt;
    if (p->is_number()) return p->get<double>();
    if (p->is_boolean()) return p->get<bool>() ? 1.0 : 0.0;
    return dflt;
}

inline std::string str(const json& j, std::initializer_list<const char*> path, const std::string& dflt = std::string()) {
    const json* p = at(j, path);
    if (!p || !p->is_string()) return dflt;
    return p->get<std::string>();
}

inline bool flag(const json& j, std::initializer_list<const char*> path, bool dflt = false) {
    const json* p = at(j, path);
    if (!p) return dflt;
    if (p->is_boolean()) return p->get<bool>();
    if (p->is_number()) return p->get<double>() != 0.0;
    return dflt;
}

// ---------------------------------------------------------------------------
// Parsed view of one /websocket/v2 message.
// ---------------------------------------------------------------------------

struct Sample {
    bool        connected       = false;  // tosu produced usable osu! data
    bool        inPlay          = false;  // state == play
    bool        watching        = false;  // replay playback / spectating
    bool        playing         = false;  // real local gameplay
    std::string mode;                     // "std","taiko","catch","<n>k",""
    int         stateNumber     = -1;
    std::string stateName;

    // Run-identity fingerprints used for new-run / quick-retry detection.
    std::string beatmapChecksum;
    double      liveTime        = 0.0;
    double      score           = 0.0;
    double      hitTotal        = 0.0;
};

inline std::string modeFromNumber(int modeNumber, double csConverted, double csOriginal) {
    switch (modeNumber) {
        case 0: return "std";
        case 1: return "taiko";
        case 2: return "catch";
        case 3: {
            double cs = csConverted > 0.0 ? csConverted : csOriginal;
            if (cs <= 0.0) return "mania";
            int keys = (int)std::lround(cs);
            if (keys < 1) keys = 1;
            if (keys > 18) keys = 18;
            return std::to_string(keys) + "k";
        }
        default: return std::string();
    }
}

inline Sample parseSample(const json& j) {
    Sample s;

    // tosu sometimes answers with an error object instead of a v2 body.
    if (j.contains("error")) { s.connected = false; return s; }
    if (const json* msg = at(j, {"message"})) {
        if (msg->is_object() && msg->contains("error")) { s.connected = false; return s; }
    }
    if (!j.contains("state") && !j.contains("profile") && !j.contains("beatmap")) {
        s.connected = false;
        return s;
    }

    s.stateNumber = (int)num(j, {"state", "number"}, -1);
    s.stateName   = str(j, {"state", "name"});

    // Ruleset: play.mode reflects the current play; beatmap.mode is the map's
    // ruleset; profile.mode is the user's global mode. Fall back down that
    // chain. For mania, the key count comes from circle size (CS == keys).
    int modeNum = (int)num(j, {"play", "mode", "number"}, -1);
    if (modeNum < 0) modeNum = (int)num(j, {"beatmap", "mode", "number"}, -1);
    if (modeNum < 0) modeNum = (int)num(j, {"profile", "mode", "number"}, -1);

    double csConv = num(j, {"beatmap", "stats", "cs", "converted"}, 0.0);
    double csOrig = num(j, {"beatmap", "stats", "cs", "original"}, 0.0);
    s.mode = modeFromNumber(modeNum, csConv, csOrig);

    s.beatmapChecksum = str(j, {"beatmap", "checksum"});
    s.liveTime        = num(j, {"beatmap", "time", "live"}, 0.0);
    s.score           = num(j, {"play", "score"}, 0.0);
    s.hitTotal        = num(j, {"play", "hits", "0"}, 0.0)
                      + num(j, {"play", "hits", "50"}, 0.0)
                      + num(j, {"play", "hits", "100"}, 0.0)
                      + num(j, {"play", "hits", "300"}, 0.0)
                      + num(j, {"play", "hits", "geki"}, 0.0)
                      + num(j, {"play", "hits", "katu"}, 0.0);

    s.inPlay = (s.stateNumber == 2);

    // Watching / replay detection, v2 only.
    bool replayUi = flag(j, {"settings", "replayUIVisible"}, false);
    std::string bancho = str(j, {"profile", "banchoStatus", "name"});
    std::string localName = str(j, {"profile", "name"});
    std::string playName  = str(j, {"play", "playerName"});
    bool nameMismatch = !localName.empty() && !playName.empty() && playName != localName;

    // replayUIVisible is also true on some live mania sessions. Require a
    // positive local player match and playing status to override that UI flag.
    const bool localPlay = bancho == "playing" && !localName.empty() && playName == localName;
    s.watching = s.inPlay && (bancho == "watching" || nameMismatch || (replayUi && !localPlay));
    s.playing  = s.inPlay && !s.watching;

    s.connected = true;
    return s;
}

// ---------------------------------------------------------------------------
// Run tracker: new-play and quick-retry edge detection.
// ---------------------------------------------------------------------------

// Semantics:
//  * A "run" exists only while the user is actually playing (state==play and not
//    a replay/spectate). Watching a replay never opens or extends a run.
//  * newRun fires once when a run opens (first real-play sample, or play entered
//    from a non-play state) - including the first sample after tool launch.
//  * While a run is open, a quick retry is detected by the live chart time
//    dropping sharply. Retry detection is *armed* only after the run has
//    progressed past a small threshold, so the initial ramp-up never retriggers.
//  * A mid-run beatmap-checksum change also opens a new run.
// This uses run state rather than wall-clock cooldowns, so a retry pressed
// shortly after a run starts is still caught.
class RunTracker {
public:
    void reset() {
        prevInPlay_      = false;
        prevRealPlaying_ = false;
        prevLive_        = 0.0;
        prevChecksum_.clear();
        inRun_           = false;
        retryArmed_      = false;
    }

    // Returns true exactly once per detected run start / quick retry.
    bool update(const Sample& s) {
        if (!s.connected) { reset(); return false; }

        if (!s.inPlay || s.watching) {
            // Menus, results and replay playback end/never open a run.
            prevInPlay_      = s.inPlay;
            prevRealPlaying_ = false;
            prevLive_        = 0.0;
            inRun_           = false;
            retryArmed_      = false;
            if (!s.beatmapChecksum.empty()) prevChecksum_ = s.beatmapChecksum;
            return false;
        }

        // Real gameplay sample.
        bool newRun = false;
        const bool entering = !prevInPlay_ || !prevRealPlaying_;

        if (!inRun_ || entering) {
            newRun    = true;
            inRun_    = true;
            retryArmed_ = false;
        } else {
            // Mid-run: quick retry shows up as a sharp live-time regression.
            if (retryArmed_ && prevLive_ > 800.0 && s.liveTime + 400.0 < prevLive_) {
                newRun     = true;
                retryArmed_ = false;
            }
            // Mid-run beatmap change (e.g. retry into a different map).
            if (!newRun && !prevChecksum_.empty() && !s.beatmapChecksum.empty() &&
                s.beatmapChecksum != prevChecksum_) {
                newRun     = true;
                retryArmed_ = false;
            }
        }

        if (s.liveTime > 800.0) retryArmed_ = true;

        prevInPlay_      = true;
        prevRealPlaying_ = true;
        prevLive_        = s.liveTime;
        if (!s.beatmapChecksum.empty()) prevChecksum_ = s.beatmapChecksum;
        return newRun;
    }

private:
    bool        prevInPlay_      = false;
    bool        prevRealPlaying_ = false;
    double      prevLive_        = 0.0;
    std::string prevChecksum_;
    bool        inRun_           = false;
    bool        retryArmed_      = false;
};

// ---------------------------------------------------------------------------
// Client.
// ---------------------------------------------------------------------------

class TosuClient {
public:
    struct Config {
        std::wstring host = L"127.0.0.1";
        INTERNET_PORT port = 24050;
        std::wstring path = L"/websocket/v2";
        int staleMs      = 1500;   // no message for this long => fail closed + reconnect
        int connectMs    = 1500;   // WinHTTP connect timeout per attempt
        int handshakeMs  = 3000;   // send/receive timeout for the upgrade handshake
        int backoffMinMs = 250;
        int backoffMaxMs = 4000;
        int watchdogMs   = 200;
        size_t rxBufferBytes = 1u << 20;  // per-connection receive buffer (heap)
    };

    TosuClient() = default;
    ~TosuClient() { stop(); }
    TosuClient(const TosuClient&) = delete;
    TosuClient& operator=(const TosuClient&) = delete;

    void start(const Config& cfg) {
        bool expected = false;
        if (!running_.compare_exchange_strong(expected, true)) return;
        // Defined starting state for the UI before the first message arrives.
        emitInitial();
        if (!WsApi::get().ok()) {
            // winhttp.dll lacks the WebSocket exports (should not happen on a
            // supported Windows). Stay disconnected and do not spawn threads.
            running_ = false;
            return;
        }
        cfg_ = cfg;
        stop_.store(false);
        lastRxAtMs_.store(nowMs());
        {
            std::lock_guard<std::mutex> lk(handleMtx_);
            wsHandle_      = nullptr;
            foreignClosed_ = false;
        }
        workerThread_ = std::thread([this] { workerLoop(); });
        wdThread_ = std::thread([this] { watchdogLoop(); });
    }

    void stop() {
        if (!running_.exchange(false)) return;
        stop_.store(true);
        // Unblock a pending receive by closing the live handle from here
        // (verified prompt; the worker will not touch it again).
        hardCancelSocket();
        retryCv_.notify_one();
        if (wdThread_.joinable()) wdThread_.join();
        if (workerThread_.joinable()) workerThread_.join();
        std::lock_guard<std::mutex> lk(handleMtx_);
        wsHandle_      = nullptr;
        foreignClosed_ = false;
    }

    // Wake retry backoff; interrupt a live receive without starting any process.
    void requestReconnect() {
        HINTERNET h = nullptr;
        {
            std::lock_guard<std::mutex> lk(handleMtx_);
            reconnect_ = true;
            h = wsHandle_;
            if (h) {
                wsHandle_ = nullptr;
                foreignClosed_ = true;
            }
        }
        if (h) ::WinHttpCloseHandle(h);
        retryCv_.notify_one();
    }

    bool transportOpen() {
        std::lock_guard<std::mutex> lk(handleMtx_);
        return wsHandle_ != nullptr;
    }

    bool running() const { return running_.load(); }
    bool connected() const { return connected_.load(); }
    bool playing() const { return playing_.load(); }
    std::string mode() const {
        std::lock_guard<std::mutex> lk(modeMtx_);
        return mode_;
    }

private:
    static int64_t nowMs() {
        using namespace std::chrono;
        return duration_cast<milliseconds>(steady_clock::now().time_since_epoch()).count();
    }

    // Serialise the whole emit (transition check + onTosu) so the worker and
// the watchdog can never call onTosu concurrently or flip flags mid-emit.
    // Worker-thread-only fast path still holds; the watchdog only ever emits a
    // fail-closed transition, which is a no-op once the worker has done so.
    void emitState(bool connected, const std::string& mode, bool playing, bool newRun) {
        emitImpl(connected, mode, playing, newRun, /*force=*/false);
    }

    // Guarantee a defined initial callback on start(), even though there is no
    // change yet relative to the default (disconnected) state.
    void emitInitial() {
        std::string m;
        { std::lock_guard<std::mutex> lk(modeMtx_); m = mode_; }
        emitImpl(false, m, false, false, /*force=*/true);
    }

    void emitImpl(bool connected, const std::string& mode, bool playing, bool newRun, bool force) {
        std::lock_guard<std::mutex> g(emitMtx_);
        if (!force) {
            bool changed = (connected != lastConnected_) ||
                           (mode != lastMode_) || (playing != lastPlaying_);
            if (!changed && !newRun) return;
        }
        lastConnected_ = connected;
        lastMode_      = mode;
        lastPlaying_   = playing;
        connected_.store(connected);
        playing_.store(playing);
        { std::lock_guard<std::mutex> lk(modeMtx_); mode_ = mode; }
        ::onTosu(connected, mode, playing, newRun);
    }

    // One connect+handshake attempt. Returns an upgraded WS handle or nullptr.
    HINTERNET connectOnce() {
        const WsApi& ws = WsApi::get();
        HINTERNET session = ::WinHttpOpen(L"KPS Overlay/1.0",
                                          WINHTTP_ACCESS_TYPE_NO_PROXY,
                                          WINHTTP_NO_PROXY_NAME,
                                          WINHTTP_NO_PROXY_BYPASS,
                                          0);
        if (!session) return nullptr;
        ::WinHttpSetTimeouts(session, cfg_.connectMs, cfg_.connectMs, cfg_.handshakeMs, cfg_.handshakeMs);

        HINTERNET conn = ::WinHttpConnect(session, cfg_.host.c_str(), cfg_.port, 0);
        if (!conn) { ::WinHttpCloseHandle(session); return nullptr; }

        HINTERNET req = ::WinHttpOpenRequest(conn, L"GET", cfg_.path.c_str(), nullptr,
                                             WINHTTP_NO_REFERER,
                                             WINHTTP_DEFAULT_ACCEPT_TYPES, 0);
        if (!req) { ::WinHttpCloseHandle(conn); ::WinHttpCloseHandle(session); return nullptr; }

        BOOL ok = ::WinHttpSetOption(req, WINHTTP_OPTION_UPGRADE_TO_WEB_SOCKET, nullptr, 0);
        if (!ok) goto fail_req;

        ok = ::WinHttpSendRequest(req, WINHTTP_NO_ADDITIONAL_HEADERS, 0, nullptr, 0, 0, 0);
        if (!ok) goto fail_req;

        ok = ::WinHttpReceiveResponse(req, nullptr);
        if (!ok) goto fail_req;

        {
            DWORD status = 0, len = sizeof(status);
            if (!::WinHttpQueryHeaders(req,
                                       WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
                                       WINHTTP_HEADER_NAME_BY_INDEX,
                                       &status, &len, WINHTTP_NO_HEADER_INDEX) ||
                status != 101) {
                goto fail_req;
            }
        }

        {
            DWORD upErr = 0;
            HINTERNET upgraded = ws.completeUpgrade(req, &upErr);
            if (!upgraded) goto fail_req;
            ::WinHttpCloseHandle(req);
            ::WinHttpCloseHandle(conn);
            ::WinHttpCloseHandle(session);
            return upgraded;
        }

    fail_req:
        ::WinHttpCloseHandle(req);
        ::WinHttpCloseHandle(conn);
        ::WinHttpCloseHandle(session);
        return nullptr;
    }

    // Single worker thread: sole opener and sole closer of its own handles.
    // A watchdog or stop() can force a blocked receive to return by closing the
    // published socket from another thread; in that case the worker only nulls
    // its bookkeeping and never re-closes the handle (ownership handshake via
    // foreignClosed_). No cancel flag is needed, so it cannot leak into the
    // next connection.
    void workerLoop() {
        const WsApi& ws = WsApi::get();
        int backoff = cfg_.backoffMinMs;
        std::string carry;
        {
            std::lock_guard<std::mutex> lk(modeMtx_);
            carry = mode_;
        }

        while (!stop_.load()) {
            {
                std::lock_guard<std::mutex> lk(handleMtx_);
                if (reconnect_) backoff = cfg_.backoffMinMs;
                reconnect_ = false;
            }
            HINTERNET h = connectOnce();
            if (!h) {
                markDisconnected(carry);
                sleepBackoff(backoff);
                backoff = std::min(cfg_.backoffMaxMs, backoff * 2);
                continue;
            }

            // A stop requested during the connect: discard the fresh socket.
            if (stop_.load()) { ::WinHttpCloseHandle(h); break; }

            // Publish the handle so the watchdog/stop path can force a
            // blocked receive out. Publishing is under the lock together with
            // the flag check so a cancel that races us is observed here.
            {
                std::lock_guard<std::mutex> lk(handleMtx_);
                if (stop_.load() || reconnect_) { ::WinHttpCloseHandle(h); continue; }
                lastRxAtMs_.store(nowMs());
                foreignClosed_ = false;
                wsHandle_ = h;
            }
            backoff = cfg_.backoffMinMs;

            std::string localMode = carry;
            RunTracker tracker;

            // Receive buffer on the heap, not the worker stack (a fixed 1 MB
            // local array on a default-size thread stack risks overflow).
            std::vector<char> buf(cfg_.rxBufferBytes);
            std::string msgBuf;
            bool msgOverflow = false;
            constexpr size_t kMaxMsgBytes = 2u << 20;

            // Receive loop for this connection.
            while (!stop_.load()) {
                DWORD bytesRead = 0, bufferType = 0;
                DWORD rc = ws.receive(h, buf.data(), (DWORD)buf.size(), &bytesRead, &bufferType);

                if (rc != 0) break;          // 12017 forced close, 12030 peer closed, ...
                if (bufferType == WS_BUF_CLOSE) break;
                if (bytesRead == 0) {
                    if (bufferType == WS_BUF_UTF8_MESSAGE && msgBuf.empty()) {
                        continue;
                    }
                    if (bufferType != WS_BUF_UTF8_MESSAGE) {
                        continue;
                    }
                }

                if (bufferType == WS_BUF_BINARY_MESSAGE || bufferType == WS_BUF_BINARY_FRAGMENT) {
                    msgBuf.clear();
                    msgOverflow = false;
                    continue;
                }

                if (bufferType == WS_BUF_UTF8_FRAGMENT) {
                    if (!msgOverflow) {
                        if (msgBuf.size() + bytesRead > kMaxMsgBytes) {
                            msgBuf.clear();
                            msgOverflow = true;
                        } else {
                            msgBuf.append(buf.data(), bytesRead);
                        }
                    }
                    continue;
                }

                if (bufferType != WS_BUF_UTF8_MESSAGE) {
                    msgBuf.clear();
                    msgOverflow = false;
                    continue;
                }

                if (msgOverflow) {
                    msgBuf.clear();
                    msgOverflow = false;
                    continue;
                }

                const char* payloadPtr = buf.data();
                size_t payloadLen = bytesRead;
                if (!msgBuf.empty()) {
                    if (msgBuf.size() + bytesRead > kMaxMsgBytes) {
                        msgBuf.clear();
                        continue;
                    }
                    msgBuf.append(buf.data(), bytesRead);
                    payloadPtr = msgBuf.data();
                    payloadLen = msgBuf.size();
                }

                json j;
                try {
                    j = json::parse(payloadPtr, payloadPtr + payloadLen, nullptr, true, false);
                } catch (...) {
                    msgBuf.clear();
                    continue;  // ignore malformed frame; never fail closed on one bad frame
                }
                msgBuf.clear();

                Sample s = parseSample(j);
                if (!s.connected) {
                    emitState(false, localMode, false, false);
                    continue;
                }

                lastRxAtMs_.store(nowMs());
                if (!s.mode.empty()) localMode = s.mode;
                const bool newRun = tracker.update(s);
                emitState(true, localMode, s.playing, newRun);
            }

            // Hand the socket back. If a cancel path already closed it
            // (foreignClosed_), do not touch it again.
            bool foreign = false;
            {
                std::lock_guard<std::mutex> lk(handleMtx_);
                if (wsHandle_ == h) wsHandle_ = nullptr;
                foreign = foreignClosed_;
                foreignClosed_ = false;
            }
            if (!foreign) {
                if (ws.close) ws.close(h, 1000, nullptr, 0);
                ::WinHttpCloseHandle(h);
            }

            carry = localMode;
            emitState(false, carry, false, false);
            if (!stop_.load()) sleepBackoff(backoff);
            backoff = std::min(cfg_.backoffMaxMs, backoff * 2);
        }
    }

    void watchdogLoop() {
        while (!stop_.load()) {
            for (int i = 0; i < cfg_.watchdogMs / 50 && !stop_.load(); ++i) {
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
            }
            if (stop_.load()) break;

            if (nowMs() - lastRxAtMs_.load() > cfg_.staleMs) {
                // Fail closed now, then force the worker out of a blocking read.
                std::string m;
                { std::lock_guard<std::mutex> lk(modeMtx_); m = mode_; }
                emitState(false, m, false, false);
                hardCancelSocket();
            }
        }
    }

    // Close the live socket from a foreign thread to unblock a pending
    // receive. Ownership is transferred to us under the lock (foreignClosed_),
    // so the worker will not close or re-send on it. Verified: this call
    // returns promptly and the pending receive reports 12017.
    void hardCancelSocket() {
        HINTERNET h = nullptr;
        {
            std::lock_guard<std::mutex> lk(handleMtx_);
            h = wsHandle_;
            if (h) { wsHandle_ = nullptr; foreignClosed_ = true; }
        }
        if (h) ::WinHttpCloseHandle(h);
    }

    void markDisconnected(const std::string& mode) {
        std::string m = mode;
        if (m.empty()) { std::lock_guard<std::mutex> lk(modeMtx_); m = mode_; }
        emitState(false, m, false, false);
    }

    void sleepBackoff(int ms) {
        std::unique_lock<std::mutex> lk(handleMtx_);
        retryCv_.wait_for(lk, std::chrono::milliseconds(ms), [this] { return reconnect_ || stop_.load(); });
    }

    Config cfg_{};
    std::atomic<bool> running_{false};
    std::atomic<bool> stop_{false};
    std::atomic<bool> connected_{false};
    std::atomic<bool> playing_{false};
    std::atomic<int64_t> lastRxAtMs_{0};

    mutable std::mutex modeMtx_;
    std::string mode_;
    std::mutex emitMtx_;   // guards last* fields and serialises onTosu

    std::mutex handleMtx_;
    std::condition_variable retryCv_;
    bool reconnect_ = false;
    HINTERNET wsHandle_ = nullptr;      // live socket while connected, else null
    bool foreignClosed_ = false;        // a cancel path closed the live socket

    std::thread workerThread_;
    std::thread wdThread_;

    // Last emitted values (worker-thread only).
    bool        lastConnected_ = false;
    bool        lastPlaying_   = false;
    std::string lastMode_;
};

}  // namespace kp_tosu

// ---------------------------------------------------------------------------
// Public façade (matches the API expected by main).
// ---------------------------------------------------------------------------

namespace kp_tosu {
inline TosuClient& instance() {
    static TosuClient client;
    return client;
}
}  // namespace kp_tosu

inline void startTosu() {
    kp_tosu::TosuClient::Config cfg;
    cfg.host = L"127.0.0.1";
    cfg.port = 24050;
    cfg.path = L"/websocket/v2";
    cfg.staleMs = 1500;
    kp_tosu::instance().start(cfg);
}

inline void startTosu(const kp_tosu::TosuClient::Config& cfg) {
    kp_tosu::instance().start(cfg);
}

inline void stopTosu() {
    kp_tosu::instance().stop();
}

#endif  // KPSOVERLAY_TOSU_HPP