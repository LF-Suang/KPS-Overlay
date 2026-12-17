#ifndef UNICODE
#define UNICODE
#endif
#define _UNICODE
#define NOMINMAX
#define WIN32_LEAN_AND_MEAN
#ifndef _WIN32_WINNT
#define _WIN32_WINNT 0x0603
#endif
#include "json.hpp"
#include <algorithm>
#include <cmath>
#include <chrono>
#include <condition_variable>
#include <thread>
#include <cwchar>
#include <deque>
#include <fstream>
#include <map>
#include <mutex>
#include <string>
#include <vector>
#include <winsock2.h>
#include <windows.h>
#include <shellapi.h>
using J = nlohmann::json;
using U = unsigned long long;
static std::mutex mu;
static HWND wnd;
static NOTIFYICONDATAW icon{};
static UINT taskbar;
static std::map<std::string, std::vector<int>> bindings;
static std::vector<std::string> profiles;
static std::string mode, manualMode, activeGame;
static std::map<std::string,std::string> owners;
static decltype(bindings) gameKeys;
static const std::vector<int>& activeKeys() {
  static const std::vector<int> empty;
  const auto &table = activeGame.empty() ? bindings : gameKeys;
  auto it = table.find(activeGame.empty() ? mode : activeGame);
  return it == table.end() ? empty : it->second;
}
// Session-only. Menu, results and spectator updates must not replace a
// template that has actually been used for play.
static bool keepPlayedMode = false;
static bool online = false, playing = false, offlineCount = true,
            dirty = false;
static bool osuPresent = false, titlePlaying = false;
static std::wstring lastSongTitle;
static bool tosuEnabled = true;
// -1: just turned off, +1: just turned on, 0: unchanged (consumed by WM_APP+20)
static int tosuTransition = 0;
static std::string lastDefaultMode;
static U total = 0, epoch = 1, seq = 0;
static std::map<std::string, U> dailyCounts;
static std::string localDateKey() {
  SYSTEMTIME st{};
  GetLocalTime(&st);
  char date[24];
  std::snprintf(date, sizeof(date), "%04d-%02d-%02d", st.wYear, st.wMonth, st.wDay);
  return date;
}
static bool validDateKey(const std::string &s) {
  if (s.size() != 10 || s[4] != '-' || s[7] != '-') return false;
  for (size_t i = 0; i < s.size(); ++i)
    if (i != 4 && i != 7 && (s[i] < '0' || s[i] > '9')) return false;
  int y = std::stoi(s.substr(0,4)), m = std::stoi(s.substr(5,2)), d = std::stoi(s.substr(8));
  const int days[] = {31,28,31,30,31,30,31,31,30,31,30,31};
  bool leap = y % 4 == 0 && (y % 100 != 0 || y % 400 == 0);
  return y && m >= 1 && m <= 12 && d >= 1 && d <= days[m-1] + (m == 2 && leap);
}
// Keep the lifetime history separate from the selected display period.
// All counters use the same gameplay/offline eligibility rule.
enum class TotalPeriod { Startup, Day, Run, Lifetime };
static TotalPeriod totalPeriod = TotalPeriod::Startup;
static U startupTotal = 0, runTotal = 0, dayTotal = 0;
enum class AvgMode { RunActive, StartupActive, StartupTotal };
enum class ResetPeriod { Run, Startup, Daily };
static AvgMode avgMode = AvgMode::RunActive;
static ResetPeriod peakReset = ResetPeriod::Run, sessionReset = ResetPeriod::Run;
static ResetPeriod elapsedReset = ResetPeriod::Run, holdReset = ResetPeriod::Run;
static unsigned runPeak = 0, startupPeak = 0, dailyPeak = 0;
static std::string gameDate;
static void advanceGameDate(const std::string &date) {
  if (gameDate == date) return;
  gameDate = date;
  dayTotal = 0;
  dailyPeak = 0;
  dirty = true;
}
static U &displayTotal() {
  switch (totalPeriod) {
    case TotalPeriod::Day: return dayTotal;
    case TotalPeriod::Run: return runTotal;
    case TotalPeriod::Lifetime: return total;
    default: return startupTotal;
  }
}
static constexpr U AVG_IDLE_THRESHOLD_MS = 1500;
static bool idleGap(U now, U lastActMs) {
  return lastActMs && now > lastActMs && now - lastActMs >= AVG_IDLE_THRESHOLD_MS;
}
struct AverageWindow {
  U session = 0, firstTapMs = 0, lastActivityMs = 0, idleMs = 0, avgEndMs = 0;

  void tap(U now, bool hadKeyDown) {
    if (!session) firstTapMs = now;
    else if (!hadKeyDown && idleGap(now, lastActivityMs))
      idleMs += now - lastActivityMs;
    ++session;
    lastActivityMs = now;
    avgEndMs = 0;
  }
  U effectiveMs(U now, bool active, bool keyHeld) const {
    if (!session) return 0;
    U end = now;
    if (!active) end = avgEndMs ? avgEndMs : lastActivityMs;
    else if (!keyHeld && idleGap(now, lastActivityMs)) end = lastActivityMs;
    return end > firstTapMs + idleMs ? end - firstTapMs - idleMs : 0;
  }
};
static AverageWindow runAvg, startupAvg;
static U configVersion=1;
static std::vector<U> down, counts;
static std::vector<unsigned> upSamples;
static U recoveredReleases = 0, maxInputLagMs = 0, maxSaveMs = 0;
static constexpr UINT_PTR releaseTimer = 3;
static constexpr UINT releaseCheckMs = 20;
static std::deque<U> taps;
struct E {
  U seq, col, pressed, ms;
};
static std::deque<E> events;
static U clockms() {
  using namespace std::chrono;
  return duration_cast<milliseconds>(steady_clock::now().time_since_epoch()).count();
}
static U runResetGen = 0, holdSumMs = 0, holdCount = 0, lastHoldMs = 0;
static U startupHoldSumMs = 0, startupHoldCount = 0;
static void resetRunStats() {
  ++runResetGen;
  runPeak = 0;
  runAvg = {};
  holdSumMs = holdCount = lastHoldMs = 0;
  taps.clear();
  size_t n = activeKeys().size();
  down.resize(n, 0); // Preserve timestamps so releases still close their bars.
  counts.assign(n, 0);
}
static void resetRun() {
  ++epoch;
  seq = 0;
  events.clear();
  resetRunStats();
  down.assign(counts.size(), 0);
  upSamples.assign(down.size(), 0);
}
static void prune(U now) {
  while (!taps.empty() && now - taps.front() >= 1000)
    taps.pop_front();
  while (!events.empty() &&
         (now - events.front().ms > 5000 || events.size() > 512))
    events.pop_front();
}
static void pollOsuWindowTitle(bool &foundOsu, bool &inSong, std::wstring &songTitle) {
  foundOsu = inSong = false;
  songTitle.clear();
  struct Result { bool &found, &playing; std::wstring &song; } result{foundOsu, inSong, songTitle};
  EnumWindows([](HWND hwnd, LPARAM param) -> BOOL {
    if (!IsWindowVisible(hwnd)) return TRUE;
    int len = GetWindowTextLengthW(hwnd);
    if (len < 4) return TRUE;
    std::wstring title(len + 1, L'\0');
    title.resize(GetWindowTextW(hwnd, title.data(), len + 1));
    if (title.compare(0, 4, L"osu!") != 0) return TRUE;

    DWORD pid = 0;
    GetWindowThreadProcessId(hwnd, &pid);
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!process) return TRUE;
    wchar_t path[32768];
    DWORD size = 32768;
    BOOL ok = QueryFullProcessImageNameW(process, 0, path, &size);
    CloseHandle(process);
    if (!ok) return TRUE;
    const wchar_t *slash = wcsrchr(path, L'\\');
    if (_wcsicmp(slash ? slash + 1 : path, L"osu!.exe")) return TRUE;

    auto &r = *reinterpret_cast<Result *>(param);
    r.found = true;
    auto dash = title.find_first_not_of(L' ', 4);
    if (dash != title.npos && title[dash] == L'-' &&
        title.find_first_not_of(L" \t\r\n", dash + 1) != title.npos) {
      r.playing = true;
      r.song = std::move(title);
    }
    return FALSE;
  }, reinterpret_cast<LPARAM>(&result));
}
static void clearTitleState() {
  osuPresent = titlePlaying = false;
  lastSongTitle.clear();
}
static bool anyTrackedKeyDown() {
  return std::any_of(down.begin(), down.end(), [](U d) { return d != 0; });
}
static void freezeAvg() {
  const bool held = anyTrackedKeyDown();
  for (auto *avg : {&runAvg, &startupAvg})
    if (avg->session && !avg->avgEndMs)
      avg->avgEndMs = held ? clockms() : avg->lastActivityMs;
}
static double computeAvg(U effectiveMs, U sess) {
  double rawAvg = effectiveMs ? 1000.0 * sess / effectiveMs : 0.0;
  return std::round(rawAvg * 10.0) / 10.0;
}
void onTosu(bool connected, const std::string &m, bool game, bool newRun) {
  std::lock_guard<std::mutex> l(mu);
  if (connected) clearTitleState();
  const bool start = connected && game && (!playing || newRun);
  if (start) runTotal = 0;
  const bool followGame = connected && game;
  const bool unresolved = m.empty() || m == "mania";
  // Keep the manual default until the first real play begins, and do not wipe
  // an active layout when tosu has not resolved a concrete mode/key count yet.
  const bool takeMode = followGame && (start || !keepPlayedMode) && !unresolved;
  if (takeMode) keepPlayedMode = owners.count(m) != 0;
  const bool retain = (keepPlayedMode && !takeMode) || (followGame && unresolved);
  const auto gameId = retain ? activeGame : (followGame ? m : std::string());
  const auto target = retain ? mode : !followGame ? manualMode :
      (owners.count(m) ? owners.at(m) : std::string());
  if (mode != target || activeGame != gameId || connected != online) {
    activeGame = gameId;
    mode = target;
    resetRun();
  } else if (start) {
    resetRunStats();
  } else if (connected && playing && !game) {
    freezeAvg();
  }
  online = connected;
  playing = connected && game;
}
// Called with mu held. A recovered break is a visual release only: its real
// timestamp is unknown, so it must not become a hold-duration sample.
static void releaseLane(size_t col, U now, bool recovered) {
  if (!down[col]) return;
  const bool trackRun = playing || (!online && (!osuPresent || titlePlaying));
  if (!recovered) {
    lastHoldMs = now >= down[col] ? now - down[col] : 0;
    if (trackRun) {
      holdSumMs += lastHoldMs;
      ++holdCount;
      startupHoldSumMs += lastHoldMs;
      ++startupHoldCount;
    }
  }
  down[col] = 0;
  upSamples[col] = 0;
  events.push_back({++seq, col, 0, now});
  if (trackRun) {
    if (runAvg.session) runAvg.lastActivityMs = now;
    if (startupAvg.session) startupAvg.lastActivityMs = now;
  }
}

// Only validate lanes that Raw Input already put down. Never infer presses.
// A soft reset at song start/retry preserves real holds and pending checks.
template<class IsHeld>
static void reconcileHeldKeys(U now, IsHeld isHeld) {
  const auto &keys = activeKeys();
  for (size_t i = 0; i < down.size(); ++i) {
    if (!down[i]) continue;
    if (isHeld(keys[i])) {
      upSamples[i] = 0;
    } else if (++upSamples[i] >= 3) {
      releaseLane(i, now, true);
      ++recoveredReleases;
    }
  }
}
// Recover time spent in the Windows queue without quantizing normal taps
// to the coarse system tick. DWORD subtraction also handles tick rollover.
static U inputTime(U received, DWORD tick, DWORD sent) {
  const DWORD lag = tick - sent;
  return lag > 16 && lag <= 5000 && received > lag ? received - lag : received;
}
static void keyEvent(int vk, bool pressed, U timestamp = 0) {
  const U received = timestamp ? timestamp : clockms();
  std::lock_guard<std::mutex> l(mu);
  const auto &keys = activeKeys();
  auto k = std::find(keys.begin(), keys.end(), vk);
  if (k == keys.end()) return;
  size_t col = k - keys.begin();
  if (bool(down[col]) == pressed)
    return;
  const U processed = clockms();
  if (processed > received) maxInputLagMs = std::max(maxInputLagMs, processed - received);
  // Keep the stream monotonic across timer corrections and message batches.
  const U now = events.empty() ? received : std::max(received, events.back().ms);
  prune(now);
  if (!pressed) {
    releaseLane(col, now, false);
    return;
  }
  const bool trackRun = playing || (!online && (!osuPresent || titlePlaying));
  const bool hadKeyDown = anyTrackedKeyDown();
  // WM_TIMER runs after queued raw input, so a normal break always wins.
  if (!hadKeyDown && wnd) SetTimer(wnd, releaseTimer, releaseCheckMs, nullptr);
  down[col] = now;
  upSamples[col] = 0;
  events.push_back({++seq, col, 1, now});
  const auto date = localDateKey();
  advanceGameDate(date);
  auto &today = dailyCounts[date];
  if (today < ~U(0)) ++today;
  dirty = true;
  ++counts[col];
  taps.push_back(now);
  if (trackRun) {
    runAvg.tap(now, hadKeyDown);
    startupAvg.tap(now, hadKeyDown);
    const unsigned kps = (unsigned)taps.size();
    runPeak = std::max(runPeak, kps);
    startupPeak = std::max(startupPeak, kps);
    dailyPeak = std::max(dailyPeak, kps);
  }
  if (playing || (!online && offlineCount)) {
    for (U *counter : {&total, &startupTotal, &runTotal, &dayTotal})
      if (*counter < ~U(0)) ++*counter;
  }
}
std::string snapshot(std::string *statsOnly=nullptr) {
  static std::mutex snapshotMu;
  std::lock_guard<std::mutex> serialize(snapshotMu);
  std::unique_lock<std::mutex> l(mu);
  auto now = clockms();
  prune(now);
  // The pump calls this every frame. Reuse serialized state while idle;
  // refresh the clock periodically so new viewers get a current time anchor.
  static std::string cached, compact; static U previousConfig=0;
  static U e0=0, s0=0, t0=0, time0=0;
  static size_t k0=0, n0=0;
  static bool p0=false, off0=false, active0=false;
  static U end0=0, r0=0;
  static unsigned peak0=0;
  const unsigned peak = peakReset == ResetPeriod::Daily ? dailyPeak :
                        peakReset == ResetPeriod::Startup ? startupPeak : runPeak;
  const U session = sessionReset == ResetPeriod::Daily ? dayTotal :
                    sessionReset == ResetPeriod::Startup ? startupAvg.session : runAvg.session;
  const U avgEndMs = avgMode == AvgMode::RunActive ? runAvg.avgEndMs : startupAvg.avgEndMs;
  const bool active = playing || (!online && (!osuPresent || titlePlaying));
  const U shown = displayTotal();
  static U session0 = 0;
  if (peak0 != peak || session0 != session) cached.clear();
  session0 = session;
  peak0 = peak;
  if (r0==runResetGen && active0==active && end0==avgEndMs && previousConfig==configVersion && !cached.empty() && now-time0<250 && e0==epoch && s0==seq && t0==shown && k0==taps.size() && n0==events.size() && playing==p0 && offlineCount==off0) { if(statsOnly) *statsOnly=compact; return cached; }
  r0=runResetGen; active0=active; end0=avgEndMs;
  previousConfig=configVersion; time0=now; e0=epoch; s0=seq; t0=shown; k0=taps.size(); n0=events.size(); p0=playing; off0=offlineCount;
  J ds = J::array(), es = J::array();
  for (auto d : down) {
    if (d)
      ds.push_back(d);
    else
      ds.push_back(nullptr);
  }
  const auto recent = events;
  const bool held = anyTrackedKeyDown();
  const U runEffectiveMs = runAvg.effectiveMs(now, active, held);
  const U startupEffectiveMs = startupAvg.effectiveMs(now, active, held);
  const U elapsed = elapsedReset == ResetPeriod::Startup ? startupEffectiveMs : runEffectiveMs;
  const U holdSum = holdReset == ResetPeriod::Startup ? startupHoldSumMs : holdSumMs;
  const U samples = holdReset == ResetPeriod::Startup ? startupHoldCount : holdCount;
  double avg;
  if (avgMode == AvgMode::StartupTotal) {
    const U duration = startupAvg.session ? (now > startupAvg.firstTapMs ? now - startupAvg.firstTapMs : 1) : 0;
    avg = computeAvg(duration, startupAvg.session);
  } else if (avgMode == AvgMode::StartupActive) {
    avg = computeAvg(startupEffectiveMs, startupAvg.session);
  } else {
    avg = computeAvg(runEffectiveMs, runAvg.session);
  }
  J data = J{{"now", now},
           {"mode", mode},{"gameMode",activeGame},{"configVersion",configVersion},
           {"online", online},
           {"playing", playing},
           {"offlineCount", offlineCount},
           {"epoch", epoch},
           {"seq", seq},
           {"kps", taps.size()},
           {"peak", peak}, {"session", session},
           {"avg", avg}, {"elapsedMs", elapsed},
           {"avgHoldMs", samples ? (U)std::llround((double)holdSum / samples) : 0},
           {"lastHoldMs", lastHoldMs},
           {"total", std::to_string(shown)},
           {"counts", counts},
           {"down", ds}};
  // Serialize event history outside the input lock.
  l.unlock();
  compact = data.dump();
  if (statsOnly) *statsOnly = compact;
  for (const auto &e : recent) es.push_back({e.seq,e.col,e.pressed,e.ms});
  data["events"] = std::move(es);
  return cached = data.dump();
}
#include "tosu.hpp"
#include "resource.h"
#include <atomic>
static std::atomic<U> statsMerged{0}, liveMerged{0}, lastDisconnectMs{0}, sendFailures{0};
static std::string statusJson() {
  const bool transport = kp_tosu::instance().transportOpen();
  std::lock_guard<std::mutex> lock(mu);
  return J{{"tosuConnected", transport}, {"online", transport && online},
           {"playing", transport && playing}, {"mode", mode},{"gameMode",activeGame},
           {"tosuEnabled", tosuEnabled}, {"recoveredReleases", recoveredReleases},
           {"statsMerged",statsMerged.load()},{"liveMerged",liveMerged.load()},
           {"lastDisconnectMs",lastDisconnectMs.load()},{"sendFailures",sendFailures.load()},
           {"maxInputLagMs", maxInputLagMs}, {"maxSaveMs", maxSaveMs},
           {"configVersion", configVersion}}.dump();
}
#include "server.hpp"
static bool writeStatsFile(const std::string &out) {
  HANDLE h = CreateFileW(L"stats.tmp", GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
                         FILE_ATTRIBUTE_NORMAL, nullptr);
  if (h == INVALID_HANDLE_VALUE)
    return false;
  DWORD n = 0;
  bool ok = WriteFile(h, out.data(), out.size(), &n, nullptr) &&
            n == out.size() && FlushFileBuffers(h);
  CloseHandle(h);
  return ok && MoveFileExW(L"stats.tmp", L"stats.json",
                            MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH);
}

// Only the short snapshot copy shares a lock with Raw Input. Serialize file
// replacements separately, including explicit saves on shutdown/reset.
static std::mutex statsFileMu;
static bool saveStats(bool (*writeFile)(const std::string &) = writeStatsFile) {
  std::lock_guard<std::mutex> writer(statsFileMu);
  const U start = clockms();
  U savedTotal, savedDayTotal;
  unsigned savedDailyPeak;
  bool savedOfflineCount;
  std::string savedDate;
  decltype(dailyCounts) days;
  {
    std::lock_guard<std::mutex> l(mu);
    if (!dirty) return true;
    savedTotal = total;
    savedOfflineCount = offlineCount;
    savedDate = gameDate;
    savedDayTotal = dayTotal;
    savedDailyPeak = dailyPeak;
    days = dailyCounts;
    dirty = false; // Concurrent presses set it again while the file is in flight.
  }
  bool ok = false;
  try {
    ok = writeFile(J{{"total", std::to_string(savedTotal)}, {"daily", days},
                     {"gameDate", savedDate}, {"dayTotal", savedDayTotal},
                     {"dailyPeak", savedDailyPeak},
                     {"offlineCount", savedOfflineCount}}.dump(2) + "\n");
  } catch (const std::exception &) { /* Retry at the next autosave. */ }
  std::lock_guard<std::mutex> l(mu);
  if (!ok) dirty = true;
  maxSaveMs = std::max(maxSaveMs, clockms() - start);
  return ok;
}

static constexpr UINT statsSaved = WM_APP + 22;
class StatsWriter {
  std::mutex gate;
  std::condition_variable wake;
  bool stopping = false;
  std::thread worker;
public:
  StatsWriter() : worker([this] {
    bool healthy = true;
    std::unique_lock<std::mutex> lock(gate);
    while (!wake.wait_for(lock, std::chrono::seconds(1), [this] { return stopping; })) {
      lock.unlock();
      const bool ok = saveStats();
      if (ok != healthy) PostMessageW(wnd, statsSaved, ok, 0);
      healthy = ok;
      lock.lock();
    }
  }) {}
  ~StatsWriter() {
    {
      std::lock_guard<std::mutex> lock(gate);
      stopping = true;
    }
    wake.notify_one();
    worker.join();
    saveStats();
  }
};
static int vkFor(std::string s) {
  const auto first = s.find_first_not_of(" \t\r\n\f\v");
  if (first == std::string::npos) throw std::runtime_error("empty key");
  s = s.substr(first, s.find_last_not_of(" \t\r\n\f\v") - first + 1);
  for (char &c : s)
    if (c >= 'a' && c <= 'z')
      c -= 32;
  if (s.size() == 1 &&
      ((s[0] >= 'A' && s[0] <= 'Z') || (s[0] >= '0' && s[0] <= '9')))
    return s[0];
  static const std::map<std::string, int> names = {
      {"SPACE", VK_SPACE},  {",", VK_OEM_COMMA},       {"COMMA", VK_OEM_COMMA},
      {".", VK_OEM_PERIOD}, {"PERIOD", VK_OEM_PERIOD}, {";", VK_OEM_1},
      {"/", VK_OEM_2},      {"'", VK_OEM_7},           {"[", VK_OEM_4},
      {"]", VK_OEM_6},      {"\\", VK_OEM_5},          {"-", VK_OEM_MINUS},
      {"=", VK_OEM_PLUS},   {"`", VK_OEM_3},           {"TAB", VK_TAB},
      {"BACKSPACE", VK_BACK},
      {"LEFT", VK_LEFT},    {"RIGHT", VK_RIGHT},       {"UP", VK_UP},
      {"DOWN", VK_DOWN},    {"LSHIFT", VK_LSHIFT},     {"RSHIFT", VK_RSHIFT},
      {"ENTER", VK_RETURN}, {"LCTRL", VK_LCONTROL},    {"RCTRL", VK_RCONTROL},
      {"LALT", VK_LMENU},   {"RALT", VK_RMENU}};
  auto it = names.find(s);
  if (it != names.end())
    return it->second;
  if (s.size() > 2 && s.rfind("0X", 0) == 0) {
    size_t used;
    int v = std::stoi(s, &used, 16);
    if (v > 0 && v < 255 && used == s.size())
      return v;
  }
  throw std::runtime_error("unknown key: " + s);
}
static void reloadBindings(bool first) {
  std::ifstream f("config.json");
  J j;
  f >> j;
  std::string def=j.at("defaultMode"); decltype(bindings) next; decltype(profiles) names;
  bool nextTosu = j.value("tosuEnabled", true);
  TotalPeriod nextPeriod = TotalPeriod::Startup;
  AvgMode nextAvg = AvgMode::RunActive;
  ResetPeriod nextPeak = ResetPeriod::Run, nextSession = ResetPeriod::Run;
  ResetPeriod nextElapsed = ResetPeriod::Run, nextHold = ResetPeriod::Run;
  if (j.contains("stats") && j["stats"].is_object()) {
    const auto &stats = j.at("stats");
    auto avg = stats.find("avgMode");
    if (avg != stats.end()) {
      if (*avg == "startup_active") nextAvg = AvgMode::StartupActive;
      else if (*avg == "startup_total") nextAvg = AvgMode::StartupTotal;
    }
    auto resetPeriod = [&](const char *key, bool allowDaily) {
      auto it = stats.find(key);
      if (it != stats.end()) {
        if (*it == "startup") return ResetPeriod::Startup;
        if (allowDaily && *it == "daily") return ResetPeriod::Daily;
      }
      return ResetPeriod::Run;
    };
    nextPeak = resetPeriod("peakReset", true);
    nextSession = resetPeriod("sessionReset", true);
    nextElapsed = resetPeriod("elapsedReset", false);
    nextHold = resetPeriod("holdReset", false);
    auto period = stats.find("totalReset");
    if (period != stats.end()) {
      if (*period == "daily") nextPeriod = TotalPeriod::Day;
      else if (*period == "run") nextPeriod = TotalPeriod::Run;
      else if (*period == "never") nextPeriod = TotalPeriod::Lifetime;
    }
  }
  auto parseKeys = [](const J &obj) {
    std::vector<int> ks;
    for (auto &v : obj.at("keys")) {
      int k = vkFor(v);
      if (std::find(ks.begin(), ks.end(), k) != ks.end())
        throw std::runtime_error("duplicate key");
      ks.push_back(k);
    }
    if (ks.empty()) throw std::runtime_error("empty keys");
    return ks;
  };
  decltype(owners) routes;
  decltype(gameKeys) layouts;
  for (auto it = j.at("modes").begin(); it != j.at("modes").end(); ++it) {
    next[it.key()] = parseKeys(*it);
    names.push_back(it.key());
    if (!j.contains("gameBindings")) {
      routes[it.key()] = it.key();
      layouts[it.key()] = next.at(it.key());
    }
  }
  if (j.contains("gameBindings")) {
    const auto &games = j.at("gameBindings");
    if (!games.is_object()) throw std::runtime_error("invalid gameBindings");
    for (auto it = games.begin(); it != games.end(); ++it) {
      std::string owner = it->at("template");
      if (owner.empty()) continue; // preserve detached key sets
      if (!next.count(owner)) throw std::runtime_error("unknown template: " + owner);
      routes[it.key()] = owner;
      layouts[it.key()] = parseKeys(*it);
    }
  }
  if (!next.count(def))
    throw std::runtime_error("invalid defaultMode");
  std::lock_guard<std::mutex> lock(mu);
  auto previous = activeKeys();
  auto previousMode = mode;
  if (!first && nextTosu != tosuEnabled)
    tosuTransition = nextTosu ? 1 : -1;
  tosuEnabled = nextTosu;
  totalPeriod = nextPeriod;
  avgMode = nextAvg;
  peakReset = nextPeak;
  sessionReset = nextSession;
  elapsedReset = nextElapsed;
  holdReset = nextHold;
  // Keep a manually selected mode across hot reloads when it still exists and
  // the configured default has not changed (the editor also re-sends the mode).
  std::string keepManual = manualMode;
  bool keepOverride = !first && !keepManual.empty() && next.count(keepManual) &&
                      def == lastDefaultMode;
  // Apply the configured offline mode even after a manual tray override.
  bindings.swap(next); profiles.swap(names); manualMode=def;
  if (keepOverride) manualMode = keepManual;
  lastDefaultMode = def;
  owners.swap(routes);
  gameKeys.swap(layouts);
  if (first || !tosuEnabled || (!activeGame.empty() && !owners.count(activeGame)))
    keepPlayedMode = false;
  if (!tosuEnabled || (!online && !keepPlayedMode)) activeGame.clear();
  if (!activeGame.empty()) mode = owners.count(activeGame) ? owners.at(activeGame) : "";
  else if (!keepPlayedMode || !bindings.count(mode)) {
    keepPlayedMode = false;
    mode = manualMode;
  }
  if (first || previousMode != mode || previous != activeKeys()) resetRun();
  ++configVersion;
}
static void load(){reloadBindings(true);
  startupTotal = runTotal = dayTotal = 0;
  startupAvg = {};
  startupHoldSumMs = startupHoldCount = 0;
  startupPeak = dailyPeak = 0;
  offlineCount = true;
  gameDate = localDateKey();
  std::ifstream st("stats.json");
  if (!st) {
    if (GetFileAttributesW(L"stats.json") != INVALID_FILE_ATTRIBUTES ||
        GetLastError() != ERROR_FILE_NOT_FOUND)
      throw std::runtime_error("stats.json unreadable");
    dirty = true;
    if (!saveStats())
      throw std::runtime_error("stats.json not writable");
  } else {
    J x;
    st >> x;
    auto &v = x.at("total");
    auto text = v.is_string() ? v.get<std::string>() : v.dump();
    if (text.empty() || text.find_first_not_of("0123456789") != text.npos)
      throw std::runtime_error("bad total");
    total = std::stoull(text);
    if (x.contains("offlineCount") && x.at("offlineCount").is_boolean())
      offlineCount = x.at("offlineCount").get<bool>();
    // Legacy daily records also include menu presses. Never use them as game totals.
    if (x.contains("gameDate") && x.at("gameDate") == gameDate) {
      if (x.contains("dayTotal") && x.at("dayTotal").is_number_unsigned())
        dayTotal = x.at("dayTotal").get<U>();
      auto peak = x.find("dailyPeak");
      if (peak != x.end() && peak->is_number_unsigned() && peak->get<U>() <= UINT_MAX)
        dailyPeak = peak->get<unsigned>();
    }
    dailyCounts.clear();
    auto days = x.find("daily");
    if (days != x.end() && days->is_object()) {
      for (auto it = days->begin(); it != days->end(); ++it) {
        if (!validDateKey(it.key())) continue;
        if (it->is_number_unsigned()) dailyCounts.emplace(it.key(), it->get<U>());
        else if (it->is_string()) {
          const auto &s = it->get_ref<const std::string &>();
          if (!s.empty() && s.find_first_not_of("0123456789") == s.npos) {
            try { dailyCounts.emplace(it.key(), std::stoull(s)); }
            catch (const std::out_of_range &) { /* Ignore oversized counts. */ }
          }
        }
      }
    }
  }
}
static void openSettings(const wchar_t *args = nullptr, int show = SW_SHOWNORMAL) {
  if ((INT_PTR)ShellExecuteW(wnd, L"open", L".\\KPSOverlaySettings.exe", args, nullptr, show) <= 32)
    MessageBoxW(wnd, L"未能打开同目录的 KPSOverlaySettings.exe。", L"KPS Overlay", MB_ICONERROR);
}
static HWND overlayWindow() { return FindWindowW(nullptr, L"KPSOverlayDesktop"); }
static HWND settingsWindow() { return FindWindowW(nullptr, L"KPS Overlay 设置编辑器"); }
static void postOverlayMessage(UINT msg) {
  if (HWND overlay = overlayWindow()) PostMessageW(overlay, msg, 0, 0);
}
static void closeCompanionWindows() {
  postOverlayMessage(WM_CLOSE);
  if (HWND settings = settingsWindow()) PostMessageW(settings, WM_CLOSE, 0, 0);
}
static std::wstring utf8ToWide(const std::string &s) {
  if (s.empty()) return std::wstring();
  int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
  if (n <= 0) return std::wstring(s.begin(), s.end());
  std::wstring out(n, L'\0');
  MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &out[0], n);
  return out;
}
static void menu() {
  HMENU h = CreatePopupMenu();
  {
    std::lock_guard<std::mutex> l(mu);
    std::wstring label = !tosuEnabled
                             ? L"已关闭游戏联动"
                             : (online
                                    ? (playing ? L"已连接 tosu · 正在游玩" : L"已连接 tosu · 暂停累计按键次数")
                                    : L"未连接 tosu · 正在监听按键");
    label += L"  |  " + utf8ToWide(mode) + L"  |  " +
             std::to_wstring(displayTotal());
    AppendMenuW(h, MF_GRAYED, 0, label.c_str());
    AppendMenuW(h,
                MF_STRING | (offlineCount ? MF_CHECKED : 0),
                2, L"未连接 tosu 时也计入累计按键次数");
    for (size_t i = 0; i < profiles.size(); ++i) {
      auto &s = profiles[i];
      AppendMenuW(h,
                  MF_STRING | (online ? MF_GRAYED : 0) |
                      (s == mode ? MF_CHECKED : 0),
                  100 + i, utf8ToWide(s).c_str());
    }
  }
  AppendMenuW(h, MF_SEPARATOR, 0, nullptr);
  AppendMenuW(h, MF_STRING, 4, L"打开设置…");
  bool hasOverlay = overlayWindow() != nullptr;
  AppendMenuW(h, MF_STRING | (hasOverlay ? MF_CHECKED : 0), 6, L"显示桌面悬浮窗");
  UINT overlayFlags = MF_STRING | (hasOverlay ? MF_ENABLED : MF_GRAYED);
  AppendMenuW(h, overlayFlags, 7, L"锁定或解锁悬浮窗位置");
  AppendMenuW(h, overlayFlags, 8, L"开启或取消悬浮窗置顶");
  if (hasOverlay) AppendMenuW(h, MF_STRING, 9, L"将悬浮窗移到屏幕中央");
  AppendMenuW(h, MF_STRING, 10, L"清除卡住的按键显示（保留统计）");
  AppendMenuW(h, MF_STRING, 5, L"重新开始本局统计");
  AppendMenuW(h, MF_STRING, 3, L"清零累计按键次数…");
  AppendMenuW(h, MF_STRING, 1, L"退出 KPS Overlay");
  POINT p;
  GetCursorPos(&p);
  SetForegroundWindow(wnd);
  int id = TrackPopupMenu(h, TPM_RETURNCMD | TPM_RIGHTBUTTON, p.x, p.y, 0, wnd,
                          nullptr);
  DestroyMenu(h);
  if (id == 1)
    PostMessageW(wnd, WM_CLOSE, 0, 0);
  else if (id == 4) openSettings();
  else if (id == 6) {
    if (HWND overlay = overlayWindow()) PostMessageW(overlay, WM_CLOSE, 0, 0);
    else openSettings(L"--overlay", SW_SHOWNOACTIVATE);
  } else if (id == 7) postOverlayMessage(WM_APP + 30);
  else if (id == 8) postOverlayMessage(WM_APP + 31);
  else if (id == 9) postOverlayMessage(WM_APP + 32);
  else if (id == 3 && MessageBoxW(wnd, L"确定清零当前统计周期的按键次数？每日按键记录会保留。", L"KPS Overlay",
                                  MB_YESNO | MB_DEFBUTTON2) == IDYES) {
    {
      std::lock_guard<std::mutex> l(mu);
      displayTotal() = 0;
      dirty = true;
    }
    saveStats();
  } else {
    std::lock_guard<std::mutex> l(mu);
    if (id == 10) {
      const U now = clockms();
      for (size_t i = 0; i < down.size(); ++i) releaseLane(i, now, true);
    }
    if (id == 5)
      resetRun();
    if (id == 2) {
      offlineCount = !offlineCount;
      dirty = true;
    }
    if (!online && id >= 100 && size_t(id - 100) < profiles.size()) {
      if (mode == profiles[id - 100] && activeGame.empty()) return;
      activeGame.clear();
      keepPlayedMode = false;
      manualMode = mode = profiles[id - 100];
      resetRun();
    }
  }
}
static LRESULT CALLBACK proc(HWND w, UINT msg, WPARAM wp, LPARAM lp) {
  if (taskbar && msg == taskbar) {
    Shell_NotifyIconW(NIM_ADD, &icon);
    return 0;
  }
  if(msg==WM_APP+20){
    try{
      reloadBindings(false);
      int transition = 0;
      { std::lock_guard<std::mutex> l(mu); transition = tosuTransition; tosuTransition = 0; }
      if (transition < 0) {
        stopTosu();
        std::lock_guard<std::mutex> l(mu);
        online = false; playing = false;
        keepPlayedMode = false;
        mode = manualMode; resetRun();
      } else if (transition > 0) {
        startTosu();
      }
    }catch(const std::exception &e){MessageBoxA(wnd,e.what(),"KPS Overlay: configuration not applied",MB_ICONERROR);}
    return 0;
  }
  if (msg == WM_APP + 21) {
    bool enabled;
    { std::lock_guard<std::mutex> l(mu); enabled = tosuEnabled; }
    if (enabled)
      kp_tosu::instance().requestReconnect();
    return 0;
  }
  if (msg == WM_COPYDATA) {
    const COPYDATASTRUCT *cds = reinterpret_cast<const COPYDATASTRUCT *>(lp);
    if (cds && cds->dwData == 0x4B504D44 && cds->cbData > 0 && cds->cbData < 128 &&
        cds->lpData) {
      std::string target(static_cast<const char *>(cds->lpData), cds->cbData);
      if (!target.empty() && target.back() == '\0') target.pop_back();
      std::lock_guard<std::mutex> l(mu);
      if (!online && (mode != target || !activeGame.empty()) && bindings.count(target)) {
        activeGame.clear();
        keepPlayedMode = false;
        manualMode = mode = target;
        resetRun();
        ++configVersion;
      }
    }
    return TRUE;
  }
  if (msg == WM_INPUT) {
    RAWINPUT r{};
    UINT n = sizeof(r);
    if (GetRawInputData((HRAWINPUT)lp, RID_INPUT, &r, &n,
                        sizeof(RAWINPUTHEADER)) != UINT(-1) &&
        r.header.dwType == RIM_TYPEKEYBOARD) {
      auto &k = r.data.keyboard;
      int vk = k.VKey;
      if (vk == VK_SHIFT)
        vk = MapVirtualKeyW(k.MakeCode, MAPVK_VSC_TO_VK_EX);
      if (vk == VK_CONTROL)
        vk = k.Flags & RI_KEY_E0 ? VK_RCONTROL : VK_LCONTROL;
      if (vk == VK_MENU)
        vk = k.Flags & RI_KEY_E0 ? VK_RMENU : VK_LMENU;
      const DWORD sent = static_cast<DWORD>(GetMessageTime());
      keyEvent(vk, !(k.Flags & RI_KEY_BREAK), inputTime(clockms(), GetTickCount(), sent));
    }
    return DefWindowProcW(w, msg, wp, lp);
  }
  if (msg == WM_APP + 1 && lp == WM_LBUTTONDBLCLK) { openSettings(); return 0; }
  if (msg == WM_APP + 1 && lp == WM_RBUTTONUP) {
    menu();
    return 0;
  }
  if (msg == WM_TIMER && wp == releaseTimer) {
    std::lock_guard<std::mutex> lock(mu);
    reconcileHeldKeys(clockms(), [](int vk) {
      return (GetAsyncKeyState(vk) & 0x8000) != 0;
    });
    if (!anyTrackedKeyDown()) KillTimer(w, releaseTimer);
    return 0;
  }
  if (msg == WM_TIMER && wp == 2) {
    {
      std::lock_guard<std::mutex> lock(mu);
      advanceGameDate(localDateKey());
      if (online) {
        clearTitleState();
        return 0;
      }
    }
    bool found, inSong;
    std::wstring title;
    pollOsuWindowTitle(found, inSong, title);
    std::lock_guard<std::mutex> lock(mu);
    if (online) return 0;
    osuPresent = found;
    if (inSong && (!titlePlaying || title != lastSongTitle)) {
      titlePlaying = true;
      lastSongTitle = std::move(title);
      runTotal = 0;
      resetRunStats();
    } else if (!inSong && titlePlaying) {
      titlePlaying = false;
      lastSongTitle.clear();
      freezeAvg();
    }
    return 0;
  }
  if (msg == statsSaved) {
    wcscpy(icon.szTip, wp ? L"KPS Overlay · 右键设置" : L"KPS Overlay · 无法保存按键统计");
    Shell_NotifyIconW(NIM_MODIFY, &icon);
    return 0;
  }
  if (msg == WM_QUERYENDSESSION || msg == WM_ENDSESSION) {
    saveStats();
    if (msg == WM_ENDSESSION && wp) closeCompanionWindows();
    return TRUE;
  }
  if (msg == WM_DESTROY) {
    PostQuitMessage(0);
    return 0;
  }
  return DefWindowProcW(w, msg, wp, lp);
}
// A graceful update between songs can carry the last active template into
// the new process. Regular launches still use the configured startup mode.
static void resumeTemplate(const std::wstring &args) {
  const std::wstring prefix = L"--background --resume-mode=";
  if (args.compare(0, prefix.size(), prefix) || !tosuEnabled) return;
  const auto name = args.substr(prefix.size());
  for (const auto &entry : bindings) {
    if (utf8ToWide(entry.first) != name) continue;
    keepPlayedMode = true;
    if (mode != entry.first) {
      mode = entry.first;
      resetRun();
    }
    break;
  }
}
int WINAPI wWinMain(HINSTANCE inst, HINSTANCE, PWSTR args, int) {
  const bool showUI = !args || wcsstr(args, L"--background") == nullptr;
  wchar_t path[32768];
  GetModuleFileNameW(nullptr, path, 32768);
  if (auto slash = wcsrchr(path, L'\\'))
    *slash = 0;
  SetCurrentDirectoryW(path);
  HANDLE single = CreateMutexW(nullptr, FALSE, L"Local\\KPSOverlay-24170");
  if (!single) return 1;
  if (GetLastError() == ERROR_ALREADY_EXISTS) {
    if (showUI) openSettings();
    CloseHandle(single); return 0;
  }
  try {
    load();
    if (args) resumeTemplate(args);
  } catch (std::exception &e) {
    MessageBoxA(nullptr, e.what(), "KPS Overlay: check config.json / stats.json",
                MB_ICONERROR);
    return 1;
  }
  WNDCLASSW cl{};
  cl.lpfnWndProc = proc;
  cl.hInstance = inst;
  cl.lpszClassName = L"KPSOverlayTray";
  RegisterClassW(&cl);
  wnd = CreateWindowW(cl.lpszClassName, L"KPS Overlay", 0, 0, 0, 0, 0, nullptr,
                      nullptr, inst, nullptr);
  RAWINPUTDEVICE rd{1, 6, RIDEV_INPUTSINK, wnd};
  if (!wnd || !RegisterRawInputDevices(&rd, 1, sizeof(rd)) || !startServer()) {
    MessageBoxW(nullptr, L"无法注册键盘或监听 127.0.0.1:24170。", L"KPS Overlay",
                MB_ICONERROR);
    return 2;
  }
  icon.cbSize = sizeof(icon);
  icon.hWnd = wnd;
  icon.uID = 1;
  icon.uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP;
  icon.uCallbackMessage = WM_APP + 1;
  icon.hIcon = (HICON)LoadImageW(inst, MAKEINTRESOURCEW(IDI_KPSOVERLAY), IMAGE_ICON,
                                 GetSystemMetrics(SM_CXSMICON), GetSystemMetrics(SM_CYSMICON), LR_SHARED);
  wcscpy(icon.szTip, L"KPS Overlay · 右键设置");
  Shell_NotifyIconW(NIM_ADD, &icon);
  taskbar = RegisterWindowMessageW(L"TaskbarCreated");
  SetTimer(wnd, 2, 150, nullptr);
  {
    bool enabled;
    { std::lock_guard<std::mutex> l(mu); enabled = tosuEnabled; }
    if (enabled) startTosu();
  }
  if (showUI) openSettings();
  {
    StatsWriter autosave;
    MSG m;
    while (GetMessageW(&m, nullptr, 0, 0) > 0) {
      TranslateMessage(&m);
      DispatchMessageW(&m);
    }
  }
  closeCompanionWindows();
  Shell_NotifyIconW(NIM_DELETE, &icon);
  stopTosu();
  stopServer();
  CloseHandle(single);
  return 0;
}
