// KPS Overlay local browser-source server.
// Loopback-only HTTP (127.0.0.1:24170) with an allowlisted static file set and
// a WebSocket endpoint (/ws) that streams snapshot() results at ~60 Hz when the
// stable part of the snapshot changes.
//
// Public interface used by main.cpp:
//   bool startServer();   // false if the port/socket cannot be opened
//   void stopServer();
//
// Requires winsock2.h to be included before this header, and a
// std::string snapshot() declared/linked in the enclosing translation unit.
#pragma once
#ifndef KPSOVERLAY_SERVER_HPP
#define KPSOVERLAY_SERVER_HPP

#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0601
#endif
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdint>
#include <cstring>
#include <memory>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#ifndef MSG_NOSIGNAL
#define MSG_NOSIGNAL 0
#endif

namespace kps_overlay_server_detail {

constexpr unsigned short kpPort = 24170;
constexpr size_t kpMaxClients = 16;         // bounded concurrent sockets
constexpr size_t kpMaxHeaderBytes = 8192;   // request head cap
constexpr size_t kpMaxQueryBytes = 128;
constexpr size_t kpMaxWsPayload = 1024;     // client -> server frames are tiny
constexpr size_t kpMaxWsInbox = 4096;
constexpr size_t kpMaxOutBytes = 4u << 20;  // slow-client cap per connection
constexpr int kpIdleMs = 30000;      // WS keepalive interval
constexpr int kpHandshakeMs = 5000;  // request head must arrive this fast
constexpr size_t kpStaticMax = 4u << 20;
constexpr int kpSendTimeoutMs = 3000;

// ---------------------------------------------------------------------------
// small helpers
// ---------------------------------------------------------------------------
// Same clock the tray app uses for event timestamps (ms since boot).
inline unsigned long long kp_tick() { return ::GetTickCount64(); }

inline std::string kp_lower(std::string s) {
    for (char &c : s)
        if (c >= 'A' && c <= 'Z') c = char(c - 'A' + 'a');
    return s;
}
inline std::string kp_trim(const std::string &s) {
    size_t a = 0, b = s.size();
    while (a < b && (s[a] == ' ' || s[a] == '\t')) ++a;
    while (b > a && (s[b - 1] == ' ' || s[b - 1] == '\t')) --b;
    return s.substr(a, b - a);
}
inline bool kp_ieq(const std::string &a, const char *b) {
    return kp_lower(a) == kp_lower(std::string(b));
}
inline bool kp_hasToken(const std::string &value, const char *token) {
    // comma-separated header tokens, case-insensitive
    std::string v = kp_lower(value);
    std::string t = kp_lower(std::string(token));
    size_t p = 0;
    while (p <= v.size()) {
        size_t q = v.find(',', p);
        if (q == std::string::npos) q = v.size();
        if (kp_trim(v.substr(p, q - p)) == t) return true;
        if (q == v.size()) break;
        p = q + 1;
    }
    return false;
}
inline bool kp_isTchar(char c) {
    if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return true;
    switch (c) {
        case '!': case '#': case '$': case '%': case '&': case '\'': case '*':
        case '+': case '-': case '.': case '^': case '_': case '`': case '|': case '~':
            return true;
    }
    return false;
}
inline bool kp_isBase64Key(const std::string &s) {
    // Sec-WebSocket-Key: 16 random bytes base64-encoded => 24 chars ending "==".
    if (s.size() < 16 || s.size() > 64) return false;
    for (char c : s)
        if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
              (c >= '0' && c <= '9') || c == '+' || c == '/' || c == '='))
            return false;
    return true;
}

inline std::string kp_base64(const unsigned char *src, size_t n) {
    static const char *tab = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";
    std::string out;
    out.reserve((n + 2) / 3 * 4);
    for (size_t i = 0; i < n; i += 3) {
        unsigned v = (unsigned)src[i] << 16;
        if (i + 1 < n) v |= (unsigned)src[i + 1] << 8;
        if (i + 2 < n) v |= (unsigned)src[i + 2];
        out.push_back(tab[(v >> 18) & 63]);
        out.push_back(tab[(v >> 12) & 63]);
        out.push_back(i + 1 < n ? tab[(v >> 6) & 63] : '=');
        out.push_back(i + 2 < n ? tab[v & 63] : '=');
    }
    return out;
}

// Minimal SHA-1 (only used for the WebSocket accept key).
struct KpSha1 {
    uint32_t h[5] = {0x67452301u, 0xEFCDAB89u, 0x98BADCFEu, 0x10325476u, 0xC3D2E1F0u};
    uint64_t totalBytes = 0;
    static uint32_t rol(uint32_t v, int b) { return (v << b) | (v >> (32 - b)); }
    void block(const unsigned char *p) {
        uint32_t w[80];
        for (int i = 0; i < 16; ++i)
            w[i] = (uint32_t(p[i * 4]) << 24) | (uint32_t(p[i * 4 + 1]) << 16) |
                   (uint32_t(p[i * 4 + 2]) << 8) | uint32_t(p[i * 4 + 3]);
        for (int i = 16; i < 80; ++i) w[i] = rol(w[i - 3] ^ w[i - 8] ^ w[i - 14] ^ w[i - 16], 1);
        uint32_t a = h[0], b = h[1], c = h[2], d = h[3], e = h[4];
        for (int i = 0; i < 80; ++i) {
            uint32_t f, k;
            if (i < 20) { f = (b & c) | (~b & d); k = 0x5A827999u; }
            else if (i < 40) { f = b ^ c ^ d; k = 0x6ED9EBA1u; }
            else if (i < 60) { f = (b & c) | (b & d) | (c & d); k = 0x8F1BBCDCu; }
            else { f = b ^ c ^ d; k = 0xCA62C1D6u; }
            uint32_t t = rol(a, 5) + f + e + k + w[i];
            e = d; d = c; c = rol(b, 30); b = a; a = t;
        }
        h[0] += a; h[1] += b; h[2] += c; h[3] += d; h[4] += e;
    }
    void update(const std::string &data) {
        totalBytes += data.size();
        size_t i = 0;
        if (!tail.empty()) {
            size_t need = 64 - tail.size();
            if (data.size() < need) {
                tail.append(data);
                return;
            }
            tail.append(data, 0, need);
            block(reinterpret_cast<const unsigned char *>(tail.data()));
            tail.clear();
            i = need;
        }
        for (; i + 64 <= data.size(); i += 64)
            block(reinterpret_cast<const unsigned char *>(data.data()) + i);
        // remaining bytes are padded by finish()
        tail.assign(data.begin() + i, data.end());
    }
    std::string finish() {
        uint64_t bits = totalBytes * 8;
        tail.push_back(char(0x80));
        while (tail.size() % 64 != 56) tail.push_back(char(0));
        for (int i = 7; i >= 0; --i) tail.push_back(char((bits >> (i * 8)) & 0xFF));
        for (size_t i = 0; i < tail.size(); i += 64)
            block(reinterpret_cast<const unsigned char *>(tail.data()) + i);
        unsigned char out[20];
        for (int i = 0; i < 5; ++i) {
            out[i * 4] = (unsigned char)(h[i] >> 24);
            out[i * 4 + 1] = (unsigned char)(h[i] >> 16);
            out[i * 4 + 2] = (unsigned char)(h[i] >> 8);
            out[i * 4 + 3] = (unsigned char)h[i];
        }
        return std::string(reinterpret_cast<const char *>(out), 20);
    }
    std::string tail;
};

inline std::string kp_wsAccept(const std::string &key) {
    KpSha1 sha;
    sha.update(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11");
    std::string digest = sha.finish();
    return kp_base64(reinterpret_cast<const unsigned char *>(digest.data()), digest.size());
}

inline bool kp_sendAll(SOCKET s, const char *p, size_t n, ULONGLONG deadline) {
    while (n > 0) {
        if (kp_tick() > deadline) return false;
        int chunk = int(n > 16384 ? 16384 : n);
        int r = send(s, p, chunk, 0);
        if (r <= 0) {
            int e = WSAGetLastError();
            if (e == WSAEWOULDBLOCK) {
                Sleep(1); // socket is blocking; this only guards odd cases
                continue;
            }
            return false;
        }
        p += r;
        n -= size_t(r);
    }
    return true;
}

// ---------------------------------------------------------------------------
// connection state
// ---------------------------------------------------------------------------
struct KpClient {
    SOCKET s = INVALID_SOCKET;
    std::thread reader;
    std::thread writer;
    std::mutex wmu;
    std::condition_variable wcv;
    std::string out;              // bytes queued for the writer thread
    std::string in;               // unparsed request / frame bytes
    bool paced=false, statsOnly=false; // immutable after ws becomes true
    bool awaiting=false;             // protected by wmu
    std::string pending;             // newest complete snapshot only
    std::atomic<bool> ws{false};         // upgraded to WebSocket
    std::atomic<bool> closing{false};    // no more reads; flush and close
    std::atomic<bool> dead{false};
    std::atomic<bool> killed{false};
    std::atomic<bool> done{false};   // writer thread exited; socket is closed
    std::atomic<bool> pingSent{false}; // idle WebSocket probe already sent
    std::atomic<ULONGLONG> lastActivity{0};
    std::atomic<ULONGLONG> lastPing{0};

    void kill() { // hard stop: unblocks any pending recv/send
        if (killed.exchange(true)) return;
        shutdown(s, SD_BOTH);
        closesocket(s);
    }
    void finish() { // graceful stop after the last bytes were flushed
        if (killed.exchange(true)) return;
        shutdown(s, SD_SEND);
        closesocket(s);
    }
};

// One state object behind an accessor: header-only, no C++17 inline variables,
// and the constructors run before startServer() ever touches the socket.
struct KpState {
    SOCKET listener = INVALID_SOCKET;
    std::thread accept;
    std::thread pump;
    std::wstring root;
    std::atomic<bool> running{false};
    std::mutex mu;                          // guards clients
    std::vector<std::shared_ptr<KpClient>> clients;
    std::mutex snapMu;                      // guards the three fields below
    std::string snap, compact;              // latest full and stats snapshots
    bool haveSnap = false;
    std::string lastSig;                    // signature on the wire
};
inline KpState &kp_state() {
    static KpState st;
    return st;
}
inline std::mutex &kp_mu() { return kp_state().mu; }
inline std::vector<std::shared_ptr<KpClient>> &kp_clients() { return kp_state().clients; }
inline std::atomic<bool> &kp_running() { return kp_state().running; }
inline std::wstring &kp_root() { return kp_state().root; }

// Signature with the volatile "now" field stripped so an idle board does not
// stream at 60 Hz forever.
inline std::string kp_snapSig(const std::string &s) {
    std::string sig;
    sig.reserve(s.size());
    size_t i = 0;
    while (i < s.size()) {
        if (s.compare(i, 6, "\"now\":") == 0) {
            i += 6;
            if (i < s.size() && (s[i] == '-' || s[i] == '+')) ++i;
            while (i < s.size() && s[i] >= '0' && s[i] <= '9') ++i;
            continue;
        }
        sig.push_back(s[i++]);
    }
    return sig;
}

// ---------------------------------------------------------------------------
// response helpers
// ---------------------------------------------------------------------------
inline std::string kp_response(int code, const char *reason, const char *type,
                               const std::string &body, bool includeBody = true) {
    std::string r = "HTTP/1.1 " + std::to_string(code) + " " + reason + "\r\n";
    r += "Content-Type: ";
    r += type;
    r += "\r\nContent-Length: ";
    r += std::to_string(body.size());
    r += "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\n";
    r += "Connection: close\r\n\r\n";
    if (includeBody) r += body;
    return r;
}

inline void kp_queue(KpClient &c, std::string bytes) {
    bool notify = false;
    {
        std::lock_guard<std::mutex> l(c.wmu);
        if (c.out.size() + bytes.size() > kpMaxOutBytes) {
            c.dead = true;
        } else {
            c.out += bytes;
            notify = true;
        }
    }
    if (notify) c.wcv.notify_one();
}

// A paused OBS renderer must never accumulate a FIFO of old frames.
inline void kp_offer(KpClient &c, const std::string &frame) {
    if (!c.paced) { kp_queue(c,frame); return; }
    std::lock_guard<std::mutex> l(c.wmu);
    if (c.dead || c.closing) return;
    if (c.awaiting) {
        if (!c.pending.empty()) ++(c.statsOnly ? statsMerged : liveMerged);
        c.pending=frame;
        return;
    }
    if (c.out.size()+frame.size()>kpMaxOutBytes) { c.dead=true; return; }
    c.awaiting=true;
    c.out+=frame;
    c.wcv.notify_one();
}
inline void kp_ready(KpClient &c) {
    std::lock_guard<std::mutex> l(c.wmu);
    if (!c.awaiting || c.dead || c.closing) return;
    if (c.pending.empty()) { c.awaiting=false; return; }
    if (c.out.size()+c.pending.size()>kpMaxOutBytes) { c.dead=true; return; }
    c.out+=c.pending;
    c.pending.clear();
    c.wcv.notify_one();
}

inline void kp_httpReply(KpClient &c, int code, const char *reason, const char *type,
                         const std::string &body) {
    kp_queue(c, kp_response(code, reason, type, body));
    c.closing = true;
    c.wcv.notify_one();
}

// ---------------------------------------------------------------------------
// static file allowlist
// ---------------------------------------------------------------------------
struct KpStatic {
    const char *path;
    const wchar_t *file;
    const char *type;
};
inline const KpStatic *kp_staticFiles() {
    // function-local static: one copy, no C++17 inline variables
    static const KpStatic files[] = {
        {"/", L"index.html", "text/html; charset=utf-8"},
        {"/view.js", L"view.js", "text/javascript; charset=utf-8"},
        {"/config.json", L"config.json", "application/json; charset=utf-8"},
    };
    return files;
}
constexpr size_t kp_staticCount = 3;

inline bool kp_loadStatic(const std::wstring &file, std::string &out) {
    std::wstring path = kp_root() + L"\\" + file;
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    LARGE_INTEGER sz{};
    if (!GetFileSizeEx(h, &sz) || sz.QuadPart < 0 || sz.QuadPart > LONGLONG(kpStaticMax)) {
        CloseHandle(h);
        return false;
    }
    out.clear();
    out.resize(size_t(sz.QuadPart));
    size_t got = 0;
    bool ok = true;
    while (got < out.size()) {
        DWORD n = 0;
        DWORD want = DWORD(out.size() - got > 65536 ? 65536 : out.size() - got);
        if (!ReadFile(h, &out[got], want, &n, nullptr) || n == 0) { ok = false; break; }
        got += n;
    }
    CloseHandle(h);
    if (!ok) out.clear();
    return ok;
}

// ---------------------------------------------------------------------------
// request parsing / validation
// ---------------------------------------------------------------------------
struct KpRequest {
    std::string method, target, version;
    std::vector<std::pair<std::string, std::string>> headers;
    const std::string *hdr(const char *name) const {
        std::string n = kp_lower(std::string(name));
        for (auto &h : headers)
            if (h.first == n) return &h.second;
        return nullptr;
    }
};

inline bool kp_parseRequest(const std::string &head, KpRequest &req) {
    size_t lineEnd = head.find("\r\n");
    if (lineEnd == std::string::npos) return false;
    std::string line = head.substr(0, lineEnd);
    size_t sp1 = line.find(' ');
    size_t sp2 = sp1 == std::string::npos ? std::string::npos : line.find(' ', sp1 + 1);
    if (sp1 == std::string::npos || sp2 == std::string::npos) return false;
    if (line.find(' ', sp2 + 1) != std::string::npos) return false;
    req.method = line.substr(0, sp1);
    req.target = line.substr(sp1 + 1, sp2 - sp1 - 1);
    req.version = line.substr(sp2 + 1);
    if (req.method.empty() || req.target.empty()) return false;
    if (req.version != "HTTP/1.1" && req.version != "HTTP/1.0") return false;
    for (char c : req.method)
        if (!kp_isTchar(c)) return false;
    size_t pos = lineEnd + 2;
    while (pos < head.size()) {
        size_t e = head.find("\r\n", pos);
        if (e == std::string::npos) return false;
        std::string h = head.substr(pos, e - pos);
        pos = e + 2;
        if (h.empty()) continue;               // end of headers (we strip it)
        if (h[0] == ' ' || h[0] == '\t') return false;  // obs-fold is refused
        size_t c = h.find(':');
        if (c == std::string::npos || c == 0) return false;
        std::string name = h.substr(0, c);
        for (char ch : name)
            if (!kp_isTchar(ch)) return false;
        std::string value = kp_trim(h.substr(c + 1));
        req.headers.emplace_back(kp_lower(name), value);
        if (req.headers.size() > 64) return false;
    }
    return true;
}

// Only 127.0.0.1:24170 / localhost:24170 may be addressed (defeats DNS rebinding).
inline bool kp_hostOk(const std::string &host) {
    std::string h = kp_lower(kp_trim(host));
    return h == "127.0.0.1:24170" || h == "localhost:24170";
}
inline bool kp_originOk(const std::string &origin) {
    std::string o = kp_lower(kp_trim(origin));
    return o == "http://127.0.0.1:24170" || o == "http://localhost:24170";
}

// Request target: fixed path plus an optional cache-buster query. No percent
// decoding, no dot segments, no control characters, nothing the allowlist could
// be tricked into matching.
inline bool kp_targetOk(const std::string &target, std::string &path) {
    if (target.empty() || target[0] != '/') return false;
    if (target.size() > 256) return false;
    size_t q = target.find('?');
    path = target.substr(0, q);
    for (char c : target) {
        if ((unsigned char)c < 0x20 || c == 0x7f) return false;
        if (c == '\\' || c == '#') return false;
    }
    if (path.find('%') != std::string::npos) return false;
    if (path.find("..") != std::string::npos) return false;
    for (size_t i = 0; i < path.size(); ++i) {
        char c = path[i];
        bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                  (c >= '0' && c <= '9') || c == '/' || c == '_' || c == '-' || c == '.';
        if (!ok) return false;
    }
    if (q != std::string::npos) {
        std::string query = target.substr(q + 1);
        if (query.empty() || query.size() > kpMaxQueryBytes) return false;
        auto isHex = [](char ch) {
            return (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
        };
        for (size_t i = 0; i < query.size(); ++i) {
            char c = query[i];
            if (c == '%') {
                if (i + 2 >= query.size() || !isHex(query[i + 1]) || !isHex(query[i + 2])) return false;
                i += 2;
                continue;
            }
            bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                      (c >= '0' && c <= '9') || c == '=' || c == '&' || c == '_' ||
                      c == '-' || c == '.';
            if (!ok) return false;
        }
    }
    return true;
}

inline void kp_appendFrame(std::string &out, const std::string &payload) {
    out.push_back(char(0x81)); // FIN + text
    size_t n = payload.size();
    if (n < 126) {
        out.push_back(char(n));
    } else if (n < 65536) {
        out.push_back(char(126));
        out.push_back(char((n >> 8) & 0xFF));
        out.push_back(char(n & 0xFF));
    } else {
        out.push_back(char(127));
        for (int i = 7; i >= 0; --i) out.push_back(char((n >> (i * 8)) & 0xFF));
    }
    out += payload;
}
inline void kp_closeFrame(std::string &out, unsigned short code) {
    out.push_back(char(0x88));
    out.push_back(char(2));
    out.push_back(char((code >> 8) & 0xFF));
    out.push_back(char(code & 0xFF));
}

// ---------------------------------------------------------------------------
// WebSocket handshake + frames
// ---------------------------------------------------------------------------
inline void kp_failWs(KpClient &c, unsigned short code) {
    std::string frame;
    kp_closeFrame(frame, code);
    kp_queue(c, frame);
    c.closing = true;
    c.wcv.notify_one();
}

inline void kp_handleUpgrade(KpClient &c, const KpRequest &req) {
    const std::string *conn = req.hdr("connection");
    const std::string *up = req.hdr("upgrade");
    const std::string *ver = req.hdr("sec-websocket-version");
    const std::string *key = req.hdr("sec-websocket-key");
    if (req.method != "GET" || !conn || !up || !ver || !key ||
        !kp_hasToken(*conn, "upgrade") || !kp_ieq(*up, "websocket") ||
        kp_trim(*ver) != "13" || !kp_isBase64Key(kp_trim(*key))) {
        kp_httpReply(c, 400, "Bad Request", "text/plain; charset=utf-8",
                     "KPS Overlay: bad websocket handshake\n");
        return;
    }
    // Browsers always send Origin on WebSocket; requiring it blocks non-browser
    // local clients and any cross-site page.
    const std::string *origin = req.hdr("origin");
    if (!origin || !kp_originOk(*origin)) {
        kp_httpReply(c, 403, "Forbidden", "text/plain; charset=utf-8",
                     "KPS Overlay: origin not allowed\n");
        return;
    }
    std::string accept = kp_wsAccept(kp_trim(*key));
    std::string resp = "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n"
                       "Connection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n";
    {
        std::lock_guard<std::mutex> l(c.wmu);
        c.out += resp;
    }
    c.lastActivity = kp_tick();
    {
        std::lock_guard<std::mutex> l(kp_state().snapMu);
        c.ws = true;
        if (kp_state().haveSnap) {
            std::string frame;
            kp_appendFrame(frame,c.statsOnly ? kp_state().compact : kp_state().snap);
            kp_offer(c,frame);
        }
    }
    c.wcv.notify_one();
}

// Parses (and consumes) complete client frames from c.in. Returns false on a
// protocol violation (connection is closed).
inline bool kp_wsConsume(KpClient &c) {
    for (;;) {
        if (c.in.size() < 2) return true;
        const unsigned char *p = reinterpret_cast<const unsigned char *>(c.in.data());
        bool fin = (p[0] & 0x80) != 0;
        int op = p[0] & 0x0F;
        bool masked = (p[1] & 0x80) != 0;
        unsigned long long len = p[1] & 0x7F;
        size_t hdr = 2;
        if ((p[0] & 0x70) != 0) return false;      // reserved bits (no extensions)
        if (!masked) return false;                 // clients must mask
        if (len == 126) {
            if (c.in.size() < 4) return true;
            len = (static_cast<unsigned long long>(p[2]) << 8) | p[3];
            hdr = 4;
        } else if (len == 127) {
            if (c.in.size() < 10) return true;
            len = 0;
            for (int i = 0; i < 8; ++i) len = (len << 8) | p[2 + i];
            hdr = 10;
        }
        bool control = (op & 0x08) != 0;
        if (control && (!fin || len > 125)) return false;
        if (!control && len > kpMaxWsPayload) return false;
        if (!control && op != 0x1 && op != 0x2 && op != 0x0) return false;
        if (hdr + 4 + size_t(len) > c.in.size()) return true; // wait for the rest
        std::string payload;
        payload.resize(size_t(len));
        const unsigned char *mask = p + hdr;
        const unsigned char *data = p + hdr + 4;
        for (size_t i = 0; i < size_t(len); ++i)
            payload[i] = char(data[i] ^ mask[i & 3]);
        c.in.erase(0, hdr + 4 + size_t(len));
        if (op == 0x8) { // close: echo code and stop
            unsigned short code = 1000;
            if (payload.size() >= 2)
                code = (unsigned short)((unsigned char)payload[0] << 8 | (unsigned char)payload[1]);
            if (code < 1000 || code == 1005 || code == 1006 || code > 4999) code = 1000;
            std::string frame;
            kp_closeFrame(frame, code);
            kp_queue(c, frame);
            c.closing = true;
            c.wcv.notify_one();
            return true;
        }
        if (op == 0x9) { // ping -> pong
            std::string frame;
            frame.push_back(char(0x8A));
            frame.push_back(char(payload.size()));
            frame += payload;
            kp_queue(c, frame);
        }
        if (c.paced && fin && op==1 && payload=="ready") kp_ready(c);
    }
}

// ---------------------------------------------------------------------------
// request dispatch
// ---------------------------------------------------------------------------
inline void kp_handleRequest(KpClient &c, const std::string &head) {
    KpRequest req;
    if (!kp_parseRequest(head, req)) {
        kp_httpReply(c, 400, "Bad Request", "text/plain; charset=utf-8", "KPS Overlay: bad request\n");
        return;
    }
    const std::string *host = req.hdr("host");
    if (!host || !kp_hostOk(*host)) {
        kp_httpReply(c, 403, "Forbidden", "text/plain; charset=utf-8", "KPS Overlay: host not allowed\n");
        return;
    }
    const std::string *origin = req.hdr("origin");
    if (origin && !kp_originOk(*origin)) {
        kp_httpReply(c, 403, "Forbidden", "text/plain; charset=utf-8", "KPS Overlay: origin not allowed\n");
        return;
    }
    const std::string *site = req.hdr("sec-fetch-site");
    if (site && !kp_ieq(kp_trim(*site), "same-origin") && !kp_ieq(kp_trim(*site), "none")) {
        kp_httpReply(c, 403, "Forbidden", "text/plain; charset=utf-8", "KPS Overlay: cross-site request\n");
        return;
    }
    const std::string *te = req.hdr("transfer-encoding");
    const std::string *cl = req.hdr("content-length");
    if (te || (cl && kp_trim(*cl) != "0" && kp_trim(*cl) != "")) {
        kp_httpReply(c, 400, "Bad Request", "text/plain; charset=utf-8", "KPS Overlay: GET only\n");
        return;
    }
    if (req.method != "GET") {
        kp_httpReply(c, 405, "Method Not Allowed", "text/plain; charset=utf-8", "KPS Overlay: GET only\n");
        return;
    }
    std::string path;
    if (!kp_targetOk(req.target, path)) {
        kp_httpReply(c, 400, "Bad Request", "text/plain; charset=utf-8", "KPS Overlay: bad target\n");
        return;
    }
    if (path == "/status") {
        kp_httpReply(c, 200, "OK", "application/json; charset=utf-8", ::statusJson());
        return;
    }
    if (path == "/ws" || path == "/ws/live" || path == "/ws/stats") {
        c.paced = path != "/ws";
        c.statsOnly = path == "/ws/stats";
        kp_handleUpgrade(c, req);
        return;
    }
    const KpStatic *files = kp_staticFiles();
    for (size_t i = 0; i < kp_staticCount; ++i) {
        const auto &st = files[i];
        if (path == st.path) {
            std::string body;
            if (!kp_loadStatic(st.file, body)) {
                kp_httpReply(c, 404, "Not Found", "text/plain; charset=utf-8", "KPS Overlay: file missing\n");
                return;
            }
            kp_httpReply(c, 200, "OK", st.type, body);
            return;
        }
    }
    kp_httpReply(c, 404, "Not Found", "text/plain; charset=utf-8", "KPS Overlay: not found\n");
}

// ---------------------------------------------------------------------------
// per-connection threads
// ---------------------------------------------------------------------------
inline void kp_reader(std::shared_ptr<KpClient> c) {
    char buf[4096];
    for (;;) {
        if (!kp_running() || c->dead || c->closing) break;
        // Complete any already-buffered request/frames first.
        if (c->ws) {
            if (!kp_wsConsume(*c)) {
                kp_failWs(*c, 1002);
                break;
            }
        } else {
            size_t end = c->in.find("\r\n\r\n");
            if (end != std::string::npos && end + 2 > kpMaxHeaderBytes) end = std::string::npos;
            if (end != std::string::npos) {
                std::string head = c->in.substr(0, end + 2);
                kp_handleRequest(*c, head);
                if (c->ws) {
                    // Bytes after the blank line are already WS frames.
                    c->in.erase(0, end + 4);
                    continue;
                }
                c->in.clear();
                break; // one request per HTTP connection
            }
            if (c->in.size() > kpMaxHeaderBytes) {
                kp_httpReply(*c, 431, "Request Header Fields Too Large",
                             "text/plain; charset=utf-8", "KPS Overlay: header too large\n");
                break;
            }
        }
        int r = recv(c->s, buf, sizeof(buf), 0);
        if (r > 0) {
            c->lastActivity = kp_tick();
            c->pingSent = false; // pong or traffic proves the client is alive
            if (c->in.size() + size_t(r) > kpMaxWsInbox + kpMaxHeaderBytes) {
                c->dead = true;
                break;
            }
            c->in.append(buf, size_t(r));
            continue;
        }
        if (r == 0) break; // orderly shutdown
        int e = WSAGetLastError();
        if (e == WSAETIMEDOUT || e == WSAEWOULDBLOCK) continue;
        if (e == WSAECONNRESET) c->dead = true;
        break;
    }
    // The writer owns the socket from here: it flushes whatever was queued
    // (HTTP response / WS close frame) and only then closes.
    if (c->dead) c->kill();
    c->closing = true;
    c->wcv.notify_all();
}

inline void kp_writer(std::shared_ptr<KpClient> c) {
    bool graceful = false;
    for (;;) {
        std::string chunk;
        {
            std::unique_lock<std::mutex> l(c->wmu);
            c->wcv.wait_for(l, std::chrono::milliseconds(50), [&] {
                return c->dead.load() || c->closing || !c->out.empty();
            });
            if (c->dead) break;
            if (!c->out.empty()) {
                size_t take = c->out.size() > 65536 ? 65536 : c->out.size();
                chunk.assign(c->out, 0, take);
                c->out.erase(0, take);
            } else if (c->closing) {
                graceful = true; // everything queued has been flushed
                break;
            } else {
                continue;
            }
        }
        if (!kp_sendAll(c->s, chunk.data(), chunk.size(),
                        kp_tick() + kpSendTimeoutMs)) {
            if (c->ws && c->paced) ++sendFailures;
            break;
        }
    }
    c->dead = true;
    if (c->ws && c->paced)
        lastDisconnectMs = std::chrono::duration_cast<std::chrono::milliseconds>(
            std::chrono::system_clock::now().time_since_epoch()).count();
    if (graceful) c->finish();
    else c->kill();
    c->done = true; // socket fully closed; the reaper may join us now
    c->wcv.notify_all();
}

// ---------------------------------------------------------------------------
// accept loop + reaper
// ---------------------------------------------------------------------------
inline size_t kp_liveCount() {
    std::lock_guard<std::mutex> l(kp_mu());
    size_t n = 0;
    for (auto &c : kp_clients())
        if (!c->dead) ++n;
    return n;
}

inline void kp_reap() {
    std::vector<std::shared_ptr<KpClient>> finished;
    ULONGLONG now = kp_tick();
    {
        std::lock_guard<std::mutex> l(kp_mu());
        auto &v = kp_clients();
        for (size_t i = 0; i < v.size();) {
            auto &c = v[i];
            ULONGLONG last = c->lastActivity.load();
            ULONGLONG quiet = now > last ? now - last : 0;
            if (!c->dead && !c->ws && !c->closing && quiet > (ULONGLONG)kpHandshakeMs) {
                c->dead = true; // stalled before sending a complete request
                c->kill();
            } else if (!c->dead && c->ws && quiet > (ULONGLONG)kpIdleMs) {
                // Probe once, then give up: the client cannot keep the slot
                // alive forever by going silent.
                if (c->pingSent) {
                    ULONGLONG pingAt = c->lastPing.load();
                    if (now > pingAt && now - pingAt > (ULONGLONG)kpIdleMs) {
                        c->dead = true;
                        c->kill();
                    }
                } else {
                    std::string ping;
                    ping.push_back(char(0x89));
                    ping.push_back(char(0));
                    c->lastPing = now;
                    c->pingSent = true;
                    kp_queue(*c, ping);
                }
            }
            // Only reclaim once the writer thread has closed the socket, so a
            // request being served is never yanked mid-flush.
            if (c->done) {
                finished.push_back(c);
                v.erase(v.begin() + i);
            } else {
                ++i;
            }
        }
    }
    for (auto &c : finished) {
        if (c->reader.joinable()) c->reader.join();
        if (c->writer.joinable()) c->writer.join();
    }
}

inline void kp_acceptLoop() {
    ULONGLONG lastReap = kp_tick();
    while (kp_running()) {
        fd_set rs;
        FD_ZERO(&rs);
        FD_SET(kp_state().listener, &rs);
        timeval tv{0, 200 * 1000};
        int sel = select(0, &rs, nullptr, nullptr, &tv);
        if (sel > 0 && FD_ISSET(kp_state().listener, &rs)) {
            sockaddr_in sa{};
            int salen = sizeof(sa);
            SOCKET s = accept(kp_state().listener, reinterpret_cast<sockaddr *>(&sa), &salen);
            if (s != INVALID_SOCKET) {
                bool loopback = sa.sin_family == AF_INET &&
                                (ntohl(sa.sin_addr.s_addr) >> 24) == 127;
                size_t count = kp_liveCount();
                if (count >= kpMaxClients) {
                    kp_reap(); // drop finished sockets before refusing
                    count = kp_liveCount();
                }
                if (!loopback || count >= kpMaxClients) {
                    const char *deny = count >= kpMaxClients
                        ? "HTTP/1.1 503 Service Unavailable\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"
                        : "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                    // Unread request bytes would turn our FIN into a RST, so
                    // swallow whatever the client already sent, briefly.
                    char junk[256];
                    int rcv = 50;
                    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char *>(&rcv), sizeof(rcv));
                    while (recv(s, junk, sizeof(junk), 0) > 0) {
                    }
                    kp_sendAll(s, deny, strlen(deny), kp_tick() + 1000);
                    shutdown(s, SD_SEND); // let the refusal flush before FIN
                    closesocket(s);
                } else {
                    BOOL one = TRUE;
                    setsockopt(s, IPPROTO_TCP, TCP_NODELAY, reinterpret_cast<const char *>(&one), sizeof(one));
                    int rcv = 200, snd = 1000;
                    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char *>(&rcv), sizeof(rcv));
                    setsockopt(s, SOL_SOCKET, SO_SNDTIMEO, reinterpret_cast<const char *>(&snd), sizeof(snd));
                    auto c = std::make_shared<KpClient>();
                    c->s = s;
                    c->lastActivity = kp_tick();
                    c->writer = std::thread(kp_writer, c);
                    c->reader = std::thread(kp_reader, c);
                    std::lock_guard<std::mutex> l(kp_mu());
                    kp_clients().push_back(c);
                }
            }
        }
        if (kp_tick() - lastReap > 500) {
            lastReap = kp_tick();
            kp_reap();
        }
    }
}

inline std::string kp_takeSnapshot(std::string &compact) {
    try {
        return ::snapshot(&compact);
    } catch (...) {
        return std::string();
    }
}

inline void kp_pump() {
    // Sampled at ~60 Hz. A frame goes out only when the snapshot (minus the
    // volatile "now" field) differs from the last one on the wire.
    using clock = std::chrono::steady_clock;
    auto next = clock::now();
    while (kp_running()) {
        next += std::chrono::milliseconds(16);
        std::this_thread::sleep_until(next);
        auto behind = clock::now() - next;
        if (behind > std::chrono::milliseconds(100)) next = clock::now(); // don't burst-catch-up

        std::string compact, snap = kp_takeSnapshot(compact);
        if (snap.empty()) continue;
        std::string sig = kp_snapSig(snap);
        bool changed = false;
        {
            std::lock_guard<std::mutex> l(kp_state().snapMu);
            kp_state().snap = snap;
            kp_state().compact = compact;
            kp_state().haveSnap = true;
            if (sig != kp_state().lastSig) {
                kp_state().lastSig = sig;
                changed = true;
            }
        }
        if (!changed) continue;
        std::vector<std::shared_ptr<KpClient>> targets;
        {
            std::lock_guard<std::mutex> l(kp_mu());
            for (auto &c : kp_clients())
                if (c->ws && !c->dead) targets.push_back(c);
        }
        if (targets.empty()) continue;
        std::string frame;
        kp_appendFrame(frame, snap);
        std::string statsFrame;
        for (auto &c : targets) {
            if (c->statsOnly && statsFrame.empty()) kp_appendFrame(statsFrame,compact);
            kp_offer(*c,c->statsOnly ? statsFrame : frame);
        }
    }
}

inline void kp_resetState() {
    std::lock_guard<std::mutex> l(kp_state().snapMu);
    kp_state().snap.clear();
    kp_state().haveSnap = false;
    kp_state().lastSig.clear();
}

} // namespace kps_overlay_server_detail

// ---------------------------------------------------------------------------
// public interface
// ---------------------------------------------------------------------------
inline bool startServer() {
    using namespace kps_overlay_server_detail;
    if (kp_running()) return true;
    WSADATA wsa{};
    if (WSAStartup(MAKEWORD(2, 2), &wsa) != 0) return false;
    wchar_t path[32768];
    DWORD n = GetModuleFileNameW(nullptr, path, DWORD(sizeof(path) / sizeof(path[0])));
    if (n == 0 || n >= sizeof(path) / sizeof(path[0])) { WSACleanup(); return false; }
    kp_root() = path;
    size_t slash = kp_root().find_last_of(L'\\');
    if (slash != std::wstring::npos) kp_root().resize(slash);
    kp_resetState();
    kp_state().listener = socket(AF_INET, SOCK_STREAM, IPPROTO_TCP);
    if (kp_state().listener == INVALID_SOCKET) { WSACleanup(); return false; }
    BOOL exclusive = TRUE;
    setsockopt(kp_state().listener, SOL_SOCKET, SO_EXCLUSIVEADDRUSE,
               reinterpret_cast<const char *>(&exclusive), sizeof(exclusive));
    sockaddr_in addr{};
    addr.sin_family = AF_INET;
    addr.sin_port = htons(kpPort);
    addr.sin_addr.s_addr = htonl(INADDR_LOOPBACK);
    if (bind(kp_state().listener, reinterpret_cast<sockaddr *>(&addr), sizeof(addr)) == SOCKET_ERROR ||
        listen(kp_state().listener, 16) == SOCKET_ERROR) {
        closesocket(kp_state().listener);
        kp_state().listener = INVALID_SOCKET;
        WSACleanup();
        return false;
    }
    kp_running() = true;
    kp_state().accept = std::thread(kp_acceptLoop);
    kp_state().pump = std::thread(kp_pump);
    return true;
}

inline void stopServer() {
    using namespace kps_overlay_server_detail;
    if (!kp_running()) return;
    kp_running() = false;
    if (kp_state().listener != INVALID_SOCKET) {
        shutdown(kp_state().listener, SD_BOTH);
        closesocket(kp_state().listener);
        kp_state().listener = INVALID_SOCKET;
    }
    if (kp_state().accept.joinable()) kp_state().accept.join();
    std::vector<std::shared_ptr<KpClient>> clients;
    {
        std::lock_guard<std::mutex> l(kp_mu());
        clients.swap(kp_clients());
    }
    for (auto &c : clients) {
        c->dead = true;
        c->kill();
        c->wcv.notify_all();
    }
    for (auto &c : clients) {
        if (c->reader.joinable()) c->reader.join();
        if (c->writer.joinable()) c->writer.join();
    }
    if (kp_state().pump.joinable()) kp_state().pump.join();
    kp_resetState();
    WSACleanup();
}

#endif // KPSOVERLAY_SERVER_HPP