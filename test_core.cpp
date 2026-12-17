// Run in an empty temporary directory with a copy of config.json; never use
// live stats.
#include "main.cpp"
#include <cassert>
#include <future>

static std::promise<void> startedWrite, allowWrite;
static bool slowWrite(const std::string &data) {
  startedWrite.set_value();
  if (allowWrite.get_future().wait_for(std::chrono::seconds(3)) != std::future_status::ready)
    return false;
  return writeStatsFile(data);
}
int main() {
  if (GetFileAttributesW(L"stats.json") != INVALID_FILE_ATTRIBUTES)
    return 2;
  load();
  kps_overlay_server_detail::KpClient slow;
  slow.paced=true;
  kp_offer(slow,"first");
  for(int i=0;i<100000;i++) kp_offer(slow,std::to_string(i));
  assert(slow.out=="first" && slow.pending=="99999" && !slow.dead);
  slow.out.clear(); kp_ready(slow);
  assert(slow.out=="99999" && slow.pending.empty());
  kp_ready(slow); assert(!slow.awaiting);
  assert(mode == "4k");
  assert(offlineCount && displayTotal()==0);
  // Idle tosu frames before the first real play must not overwrite manualMode.
  onTosu(true, "", false, false);
  assert(mode == "4k" && down.size() == 4);
  onTosu(true, "mania", false, false);
  assert(mode == "4k" && down.size() == 4);
  onTosu(true, "std", false, false);
  assert(mode == "4k" && down.size() == 4);
  keyEvent('D', true);
  assert(down[0] && seq == 1);
  keyEvent('D', false);
  onTosu(false, "", false, false);
  assert(mode == "4k" && down.size() == 4);
  dailyCounts.clear();
  dirty = false;
  // Exercise the explicit opt-out as well as the default path below.
  offlineCount = false;
  keyEvent('D', true);
  keyEvent('D', true);
  keyEvent('A', true);
  assert(seq == 1 && total == 0 && counts[0] == 1);
  assert(!playing && !offlineCount && dirty && dailyCounts.size() == 1 && dailyCounts.begin()->second == 1);
  // A save may resend the current template before or after WM_APP+20.
  const auto heldBeforeSave = down;
  const auto versionBeforeSave = configVersion;
  char same[] = "4k";
  COPYDATASTRUCT notify{0x4B504D44, sizeof(same), same};
  proc(nullptr, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&notify));
  assert(configVersion == versionBeforeSave);
  reloadBindings(false);
  assert(runAvg.session == 1 && runPeak == 1 && seq == 1 && down == heldBeforeSave);
  assert(counts[0] == 1 && events.size() == 1 && vkFor(" D ") == 'D');
  keyEvent('D', false);
  onTosu(true, "4k", true, true);
  keyEvent('F', true);
  keyEvent('J', true);
  assert(runPeak == 2 && total == 2);
  down[1] = clockms() - 42; // Deterministic lower bound without sleeping.
  keyEvent('F', false);
  assert(holdCount == 1 && lastHoldMs >= 42 && holdSumMs == lastHoldMs);
  down[2] = clockms() - 100;
  const auto held = down, beforeCounts = counts;
  const U oldEpoch = epoch, oldSeq = seq;
  const auto backlog = events.size();
  taps.clear(); // Isolate cache invalidation from the changing KPS window.
  assert(J::parse(snapshot()).at("session") == 2);
  onTosu(true, "4k", true, true);
  const auto soft = J::parse(snapshot());
  assert(epoch == oldEpoch && seq == oldSeq && down == held && events.size() == backlog);
  for (auto key : {"peak", "session", "avg", "elapsedMs", "lastHoldMs", "avgHoldMs"}) assert(soft.at(key) == 0);
  assert(holdCount == 0 && counts == std::vector<U>(beforeCounts.size(), 0));
  keyEvent('J', false);
  assert(seq == oldSeq+1 && events.back().pressed == 0 && holdCount == 1);
  assert(lastHoldMs >= 100 && J::parse(snapshot()).at("avgHoldMs") == lastHoldMs);
  assert(runPeak == 0 && total == 2);
  onTosu(true, "4k", false, false);
  keyEvent('K', true);
  assert(total == 2);
  onTosu(true, "9k", true, true);
  keyEvent('D', true);
  assert(seq == 0 && total == 2);
  onTosu(false, "", false, false);
  keyEvent('D', true);
  assert(!offlineCount && total == 2);
  offlineCount = true;
  keyEvent('D', false);
  keyEvent('D', true);
  assert(total == 3);
  assert(saveStats());
  std::ifstream f("stats.json");
  J v;
  f >> v;
  assert(v.at("total") == "3");
  onTosu(true, "catch", true, true);
  keyEvent(VK_OEM_PERIOD, true);
  keyEvent(VK_OEM_COMMA, true);
  assert(total == 4 && seq == 1);
  f.close();
  auto expected = dailyCounts;
  assert(saveStats());
  dailyCounts.clear(); total = 0;
  load();
  assert(total == 4 && dailyCounts == expected && offlineCount);
  std::ofstream("stats.json") << R"({"total":42})";
  load();
  assert(total == 42 && dailyCounts.empty() && offlineCount && dailyPeak == 0);
  offlineCount=false; dirty=true; assert(saveStats());
  load(); assert(!offlineCount);
  std::ofstream("stats.json") << R"({"total":"7","daily":{"2024-02-29":"11","2025-02-29":1,"2025-05-01":-1,"2025-05-02":"18446744073709551616"}})";
  load();
  assert(total == 7 && dailyCounts.size() == 1 && dailyCounts.at("2024-02-29") == 11);
  // A missing break in the song picker must not survive into gameplay.
  bindings["check6"] = {'S','D','F','J','K','L'};
  owners["check6"]="check6"; gameKeys["check6"]=bindings.at("check6");
  onTosu(true, "check6", true, true);
  onTosu(true, "check6", false, false);
  keyEvent('D', true);
  const auto allUp = [](int) { return false; };
  const auto onlyJ = [](int vk) { return vk == 'J'; };
  reconcileHeldKeys(clockms(), allUp);
  onTosu(true, "check6", true, true);
  keyEvent('J', true);
  reconcileHeldKeys(clockms(), onlyJ);
  assert(down[1] && down[3]);
  reconcileHeldKeys(clockms(), onlyJ);
  assert(!down[1] && down[3] && recoveredReleases == 1);
  assert(runAvg.session == 1 && counts[1] == 0 && counts[3] == 1 && holdCount == 0);
  // Even a long hold, repeat packets and a transient false up are harmless.
  down[3] = clockms() - 30000;
  for (int i = 0; i < 200; ++i) {
    reconcileHeldKeys(clockms(), allUp);
    reconcileHeldKeys(clockms(), allUp);
    reconcileHeldKeys(clockms(), onlyJ);
    keyEvent('J', true);
  }
  assert(down[3] && counts[3] == 1 && recoveredReleases == 1);
  keyEvent('J', false);
  assert(holdCount == 1 && lastHoldMs >= 30000);
  // Tap during play, missing break, late real break, then a normal tap.
  keyEvent('K', true);
  const auto totalBefore = total, seqBefore = seq, holdBefore = lastHoldMs;
  const auto dailyBefore = dailyCounts;
  for (int i = 0; i < 6; ++i) reconcileHeldKeys(clockms(), allUp);
  keyEvent('K', false);
  auto fixed = J::parse(snapshot());
  assert(!anyTrackedKeyDown() && fixed["down"][4].is_null());
  assert(seq == seqBefore + 1 && events.back().col == 4 && !events.back().pressed);
  assert(total == totalBefore && dailyCounts == dailyBefore && counts[4] == 1);
  assert(holdCount == 1 && lastHoldMs == holdBefore && recoveredReleases == 2);
  keyEvent('K', true);
  keyEvent('K', false);
  assert(!anyTrackedKeyDown() && runAvg.session == 3 && counts[4] == 2 && total == totalBefore + 1);
  assert(seq == seqBefore + 3 && holdCount == 2);
  // Switch modes with a pending recovery, then retry on the new binding.
  keyEvent('D', true);
  reconcileHeldKeys(clockms(), allUp);
  reconcileHeldKeys(clockms(), allUp);
  onTosu(true, "4k", true, true);
  keyEvent('F', true);
  reconcileHeldKeys(clockms(), allUp);
  assert(down[1]);
  onTosu(true, "4k", true, true);
  reconcileHeldKeys(clockms(), [](int vk) { return vk == 'F'; });
  assert(down[1] && recoveredReleases == 2);
  keyEvent('F', false);
  assert(!anyTrackedKeyDown());
  // A writer waiting for disk must leave both input and snapshot live.
  const auto beforeWrite = total;
  bool wrote = false;
  auto started = startedWrite.get_future();
  std::thread saver([&]{ wrote = saveStats(slowWrite); });
  assert(started.wait_for(std::chrono::seconds(2)) == std::future_status::ready);
  resetRun();
  const U initial = clockms();
  assert(inputTime(initial, 7, DWORD(7-200)) == initial-200);
  assert(inputTime(initial, 333, 333) == initial);
  // Delayed batch of short presses, including two overlapping lanes.
  keyEvent('J',true, inputTime(initial, 3000, 2780));
  keyEvent('K',true, inputTime(initial, 3000, 2830));
  keyEvent('J',false,inputTime(initial, 3000, 2845));
  assert(lastHoldMs == 65);
  keyEvent('K',false,inputTime(initial, 3000, 2900));
  assert(lastHoldMs == 70 && !anyTrackedKeyDown());
  const J during = J::parse(snapshot());
  assert(during["session"] == 2 && during["seq"] == 4);
  allowWrite.set_value();
  saver.join();
  assert(wrote && dirty && total == beforeWrite + 2);
  assert(!saveStats([](const std::string &){return false;}) && dirty);
  assert(saveStats() && !dirty);
  std::ifstream after("stats.json");
  after >> v;
  assert(v.at("total") == std::to_string(beforeWrite + 2));
  after.close();
  {
    StatsWriter writer;
    keyEvent('D',true);
    keyEvent('D',false);
  }
  assert(!dirty);
  std::ifstream("stats.json") >> v;
  assert(v.at("total") == std::to_string(beforeWrite + 3));

  J info = J::parse(R"({"state":{"number":2},"profile":{"name":"local","banchoStatus":{"name":"playing"}},"play":{"playerName":"local"},"settings":{"replayUIVisible":true}})");
  const auto active = kp_tosu::parseSample(info);
  assert(active.playing && !active.watching);
  info["play"]["playerName"] = "other";
  assert(kp_tosu::parseSample(info).watching);
  info["play"]["playerName"] = "local";
  info["profile"]["banchoStatus"]["name"] = "watching";
  assert(kp_tosu::parseSample(info).watching);
  info["profile"]["banchoStatus"]["name"] = "afk";
  assert(kp_tosu::parseSample(info).watching);
  info["state"]["number"] = 0;
  assert(!kp_tosu::parseSample(info).playing);
  // Settle a 6K run, then browse 4K/standard, watch a replay and reconnect.
  // Only the next local start can replace the displayed template.
  // An unresolved mania CS frame at start keeps the active layout until resolved.
  keepPlayedMode = false;
  mode = manualMode;
  activeGame.clear();
  onTosu(true, "mania", true, true);
  assert(mode == "4k" && down.size() == 4 && !keepPlayedMode);
  onTosu(true, "6k", true, false);
  assert(mode == "6k" && down.size() == 6 && manualMode == "4k" && keepPlayedMode);
  keyEvent('D', true);
  keyEvent('D', false);
  const U resultEpoch = epoch, resultTotal = total;
  onTosu(true, "std", false, false);
  onTosu(true, "4k", false, false);
  onTosu(true, "7k", false, false);
  assert(mode == "6k" && !playing && epoch == resultEpoch && runAvg.session == 1 && runPeak == 1);
  assert(J::parse(snapshot()).at("mode") == "6k");
  reloadBindings(false);
  assert(mode == "6k" && manualMode == "4k" && epoch == resultEpoch);
  keyEvent('D', true);
  keyEvent('D', false);
  assert(total == resultTotal && runAvg.session == 1);
  onTosu(false, "", false, false);
  reloadBindings(false);
  assert(mode == "6k" && !online);
  onTosu(true, "std", false, false);
  assert(mode == "6k" && online);
  onTosu(true, "4k", true, true);
  assert(mode == "4k" && playing && down.size() == 4 && runAvg.session == 0);
  onTosu(true, "7k", false, false);
  assert(mode == "4k");
  onTosu(true, "7k", true, false);
  assert(mode == "7k" && down.size() == 7);
  onTosu(false, "", false, false);
  proc(nullptr, WM_COPYDATA, 0, reinterpret_cast<LPARAM>(&notify));
  assert(mode == "4k" && !keepPlayedMode);
  resumeTemplate(L"--background --resume-mode=missing");
  assert(!keepPlayedMode && mode == "4k");
  resumeTemplate(L"--background --resume-mode=6k");
  onTosu(false, "", false, false);
  onTosu(true, "std", false, false);
  assert(mode == "6k" && down.size() == 6 && manualMode == "4k");
  onTosu(true, "7k", true, true);
  assert(mode == "7k" && down.size() == 7);
  J cfg; std::ifstream("config.json") >> cfg;
  cfg["gameBindings"] = {{"4k",{{"template","6k"},{"keys",{"A","S","D","F"}}}},
                         {"7k",{{"template","6k"},{"keys",cfg["modes"]["7k"]["keys"]}}}};
  std::ofstream("config.json") << cfg;
  reloadBindings(false);
  assert(mode=="6k" && activeGame=="7k" && down.size()==7);
  onTosu(true,"4k",true,true);
  assert(mode=="6k" && activeGame=="4k" && down.size()==4);
  keyEvent('A',true); assert(down[0]);
  std::string compact;
  auto full=J::parse(snapshot(&compact));
  assert(full.at("gameMode")=="4k" && !full.at("events").empty());
  full.erase("events"); assert(J::parse(compact)==full);
  onTosu(true,"6k",true,true);
  assert(mode.empty() && down.empty());

  // A restart clears the default counter without losing day or lifetime history.
  assert(saveStats());
  const U lifetime = total, today = dayTotal;
  const auto history = dailyCounts;
  load();
  assert(totalPeriod == TotalPeriod::Startup && J::parse(snapshot()).at("total")=="0");
  assert(total==lifetime && dayTotal==today && dailyCounts==history);
  onTosu(true,"4k",true,true);
  keyEvent('A',true); keyEvent('A',false);
  reloadBindings(false);
  assert(displayTotal()==1 && total==lifetime+1);
  auto period = [&](const char *value) {
    cfg["stats"]["totalReset"]=value;
    std::ofstream("config.json") << cfg;
    reloadBindings(false);
  };
  period("run");
  assert(displayTotal()==1);
  onTosu(true,"4k",true,true);
  assert(J::parse(snapshot()).at("total")=="0");
  keyEvent('A',true); keyEvent('A',false);
  onTosu(true,"4k",false,false);
  assert(displayTotal()==1);
  onTosu(true,"4k",true,false);
  assert(displayTotal()==0);
  period("startup"); assert(displayTotal()==2);
  period("never"); assert(displayTotal()==lifetime+2);
  period("daily"); assert(displayTotal()==today+2);
  assert(saveStats());
  load();
  assert(displayTotal()==today+2);
  const auto afterPlay=dailyCounts;
  advanceGameDate("2099-01-01");
  assert(J::parse(snapshot()).at("total")=="0" && total==lifetime+2 && dailyCounts==afterPlay);
  assert(saveStats());
  load();
  assert(displayTotal()==0 && total==lifetime+2 && dailyCounts==afterPlay);
  period("startup");
  onTosu(false,"",false,false);
  assert(!online && offlineCount && displayTotal()==0);
  for(int i=0;i<178;i++) {
    keyEvent('D',true); keyEvent('D',true); keyEvent('D',false);
  }
  std::string statsFrame;
  assert(J::parse(snapshot(&statsFrame)).at("total")=="178");
  assert(J::parse(statsFrame).at("total")=="178");
  onTosu(true,"4k",false,false);
  keyEvent('A',true); keyEvent('A',false);
  assert(displayTotal()==178);
  onTosu(false,"",false,false);
  keyEvent('D',true); keyEvent('D',false);
  assert(displayTotal()==179);
  assert(saveStats()); load();
  assert(displayTotal()==0 && offlineCount && total==lifetime+181);

  // Two taps over 500ms, a retry and 4500ms idle, then one tap over 1000ms.
  advanceGameDate("2000-01-01");
  const U startMs = clockms() - 10000;
  keyEvent('D', true, startMs);
  keyEvent('F', true, startMs + 100);
  keyEvent('D', false, startMs + 200);
  keyEvent('F', false, startMs + 500);
  assert(avgMode == AvgMode::RunActive && peakReset == ResetPeriod::Run);
  assert(J::parse(snapshot()).at("avg") == 4.0);
  resetRunStats();
  auto cleared = J::parse(snapshot());
  assert(cleared.at("session") == 0 && cleared.at("elapsedMs") == 0 && cleared.at("avgHoldMs") == 0);
  assert(runPeak == 0 && startupPeak == 2 && dailyPeak == 2);
  keyEvent('D', true, startMs + 5000);
  keyEvent('D', false, startMs + 6000);
  auto rules = [&](const char *avg, const char *peak) {
    cfg["stats"]["avgMode"] = avg;
    cfg["stats"]["peakReset"] = peak;
    std::ofstream("config.json") << cfg;
    reloadBindings(false);
    return J::parse(snapshot());
  };
  auto frame = rules("run_active", "run");
  assert(frame.at("avg") == 1.0 && frame.at("peak") == 1);
  frame = rules("startup_active", "startup");
  assert(frame.at("avg") == 2.0 && frame.at("peak") == 2);
  assert(frame.at("session") == 1 && frame.at("elapsedMs") == 1000);
  assert(frame.at("avgHoldMs") == 1000);
  auto &stats = cfg["stats"];
  stats["sessionReset"] = stats["elapsedReset"] = stats["holdReset"] = "startup";
  frame = rules("run_active", "run");
  assert(frame.at("session") == 3 && frame.at("elapsedMs") == 1500);
  assert(frame.at("avgHoldMs") == 533 && frame.at("avg") == 1.0);
  stats["sessionReset"] = "daily";
  stats["elapsedReset"] = stats["holdReset"] = "run";
  frame = rules("startup_total", "daily");
  assert(frame.at("session") == dayTotal && dayTotal == 3);
  assert(frame.at("elapsedMs") == 1000 && frame.at("avgHoldMs") == 1000);
  assert(frame.at("avg") == computeAvg(frame.at("now").get<U>() - startMs, 3));
  assert(frame.at("peak") == 2);
  advanceGameDate("2099-01-01");
  assert(J::parse(snapshot()).at("session") == 0);
  assert(J::parse(snapshot()).at("peak") == 0 && startupPeak == 2 && runPeak == 1);
  keyEvent('D', true); keyEvent('D', false);
  assert(saveStats());
  load();
  assert(J::parse(snapshot()).at("peak") == 1 && startupPeak == 0 && !startupAvg.session);
  assert(rules("startup_active", "startup").at("peak") == 0);
  std::ifstream("stats.json") >> v;
  v["gameDate"] = "2000-01-01";
  std::ofstream("stats.json") << v;
  load();
  assert(dailyPeak == 0);
  return 0;
}
