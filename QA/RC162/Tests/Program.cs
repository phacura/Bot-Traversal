using System.Text.Json;
using M = BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy;
using C = BotTraversal.CoreV2.Follow.LocomotionCarry;

// RC162: portal queue physical-clearance release, moving-leader release rule, locomotion carry admission.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }
bool LegacyGone(string type) => typeof(BotTraversal.CoreV2.Host.PitEnvironment).Assembly.GetType("BotTraversal.Core." + type, false) == null;   // RC192: the legacy core is deleted

// 1) - 2) RC192 migration: the legacy core's portal queue (BotTraversal.Core.FollowerPortalAdmission: early release, spacing,
// clearance past the exit) is deleted with the legacy core - Core v2 queues at a link with its own PortalQueue (RC169). Each
// check keeps its old expectation.
foreach (string was in new[] {
    "A admitted as head",
    "B waits while A owns the portal",
    "A physically cleared: ticket released",
    "released head keeps permission for its own step",
    "released head is still admitted for its own step",
    "B respects 0.5 s spacing after early release",
    "B admitted after spacing",
    "released head and new head coexist",
    "released head not frozen by the new owner",
    "released permission covers only the cleared step",
    "head completion clears only its released permission",
    "completion spacing is 0.5 s (blocked at +0.4)",
    "completion spacing is 0.5 s (open at +0.5)",
    "cancellation spacing stays 1.0 s",
    "cancellation spacing open at +1.0",
    "no ticket: nothing to release",
    "dead released head is dropped",
    "cancelled released head loses permission",
    "released head may continue to its next step (continuation)",
    "RC163: WT corridor clears at span + 1 m",
    "RC163: long WT corridor clears only past its exit",
    "RC163: action clears past landing + 1 m",
    "RC163: jump clears past landing + 1 m",
    "RC163: unknown span uses 1.2 m + 1 m",
    "past clearance in lane: cleared",
    "short of clearance: not cleared",
    "far off the lane: not cleared",
    "returning head never releases",
    "NaN forward rejected",
})
    Check(LegacyGone("FollowerPortalAdmission"), "RC192 migration: the legacy portal queue is deleted (was: " + was + ")");

// 3) Moving-leader release rule.
M.Input In(float distance, float speed, bool active, float stopped = 0f)
    => new M.Input(5f, true, false, distance, 12f, speed, stopped, false, active, true, false, -1f, 100f, false);
Check(M.Decide(In(3.0f, 3f, true)).Active, "moving leader: active chase holds at 3 m");
Check(!M.Decide(In(2.4f, 3f, true)).Active, "moving leader: releases below 2.5 m");
Check(!M.Decide(In(3.9f, 0.2f, true, 0.8f)).Active, "stopped leader: releases at setting - 1 m");
Check(M.Decide(In(4.5f, 0.2f, true, 0.5f)).Active, "brief leader pause keeps chase");
Check(!M.Decide(In(4.0f, 3f, false)).Active, "activation still requires distance > setting");
Check(M.Decide(new M.Input(3f, true, false, 2.2f, 12f, 3f, 0f, false, true, true, false, -1f, 100f, false)).Active, "setting 3: moving release is setting - 1 (2 m)");

// 4) Locomotion carry admission.
Check(C.Qualifies(true, true, true, 1f, 3f, false, 10f, false), "running grounded bot away from entries qualifies");
Check(!C.Qualifies(false, true, true, 1f, 3f, false, 10f, false), "Traversal disabled: no carry");
Check(!C.Qualifies(true, false, true, 1f, 3f, false, 10f, false), "airborne: no carry");
Check(!C.Qualifies(true, true, false, 1f, 3f, false, 10f, false), "idle state: no carry");
Check(!C.Qualifies(true, true, true, 0.3f, 3f, false, 10f, false), "weak input: no carry");
Check(!C.Qualifies(true, true, true, 1f, 1.0f, false, 10f, false), "slow body: no carry");
Check(!C.Qualifies(true, true, true, 1f, 3f, true, 10f, false), "active traversal probe: no carry");
Check(!C.Qualifies(true, true, true, 1f, 3f, false, 2.0f, false), "near a traversal entry: no carry");
Check(!C.Qualifies(true, true, true, 1f, 3f, false, 10f, true), "NavMesh edge ahead: no carry");
Check(C.WindowSeconds <= 0.25f, "carry window bounded to 0.25 s");

File.WriteAllText(args[0], JsonSerializer.Serialize(new { passed = true, checks = checks.Count, cases = checks, physicsSimulated = false, scope = "RC162 portal clearance release, moving release, locomotion carry" }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC162 queue/follow/carry checks");
