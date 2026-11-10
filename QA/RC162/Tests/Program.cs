using System.Text.Json;
using BotTraversal.Core;
using M = BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy;
using C = BotTraversal.CoreV2.Follow.LocomotionCarry;

// RC162: portal queue physical-clearance release, moving-leader release rule, locomotion carry admission.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }
bool AllLive(string b, int m, int s) => true;

// 1) Queue: early release keeps the head's own step and admits the next bot after spacing.
var q = new FollowerPortalAdmission();
Check(q.Admit("A", 1, 0, 0, 0, 0, 1, 0, 10, true, AllLive), "A admitted as head");
Check(!q.Admit("B", 2, 0, 0, 0, 0, 1, 0, 10.1, true, AllLive), "B waits while A owns the portal");
Check(q.ReleaseClearedHead(0, 0, 0, 1, 0, 11), "A physically cleared: ticket released");
Check(q.Owns("A", 1, 0), "released head keeps permission for its own step");
Check(q.Admit("A", 1, 0, 0, 0, 0, 1, 0, 11.1, true, AllLive), "released head is still admitted for its own step");
Check(!q.Admit("B", 2, 0, 0, 0, 0, 1, 0, 11.2, true, AllLive), "B respects 0.5 s spacing after early release");
Check(q.Admit("B", 2, 0, 0, 0, 0, 1, 0, 11.5, true, AllLive), "B admitted after spacing");
Check(q.Owns("A", 1, 0) && q.Owns("B", 2, 0), "released head and new head coexist");
Check(q.Admit("A", 1, 0, 0, 0, 0, 1, 0, 11.6, true, AllLive), "released head not frozen by the new owner");
Check(!q.Admit("A", 1, 1, 0, 0, 0, 1, 0, 11.6, true, AllLive), "released permission covers only the cleared step");
q.Complete("A", 1, 0, 12);
Check(!q.Owns("A", 1, 0) && q.Owns("B", 2, 0), "head completion clears only its released permission");
q.Complete("B", 2, 0, 13);
Check(!q.Admit("C", 3, 0, 0, 0, 0, 1, 0, 13.4, true, AllLive), "completion spacing is 0.5 s (blocked at +0.4)");
Check(q.Admit("C", 3, 0, 0, 0, 0, 1, 0, 13.5, true, AllLive), "completion spacing is 0.5 s (open at +0.5)");
q.Cancel("C", 14);
Check(!q.Admit("D", 4, 0, 0, 0, 0, 1, 0, 14.9, true, AllLive), "cancellation spacing stays 1.0 s");
Check(q.Admit("D", 4, 0, 0, 0, 0, 1, 0, 15.0, true, AllLive), "cancellation spacing open at +1.0");

var q2 = new FollowerPortalAdmission();
Check(!q2.ReleaseClearedHead(0, 0, 0, 1, 0, 1), "no ticket: nothing to release");
q2.Admit("A", 1, 0, 0, 0, 0, 1, 0, 1, true, AllLive);
q2.ReleaseClearedHead(0, 0, 0, 1, 0, 2);
bool aliveA = true;
bool Live2(string b, int m, int s) => b != "A" || aliveA;
aliveA = false;
Check(q2.Admit("B", 2, 0, 0, 0, 0, 1, 0, 2.6, true, Live2) && !q2.Owns("A", 1, 0), "dead released head is dropped");

var q3 = new FollowerPortalAdmission();
q3.Admit("A", 1, 0, 0, 0, 0, 1, 0, 1, true, AllLive);
q3.ReleaseClearedHead(0, 0, 0, 1, 0, 2);
q3.Cancel("A", 3);
Check(!q3.Owns("A", 1, 0), "cancelled released head loses permission");

var q4 = new FollowerPortalAdmission();
q4.Admit("A", 1, 0, 0, 0, 0, 1, 0, 1, true, AllLive);
q4.ReleaseClearedHead(0, 0, 0, 1, 0, 2);
Check(q4.Admit("A", 1, 1, 0, 0, 0, 1, 0, 2.2, true, AllLive), "released head may continue to its next step (continuation)");

// 2) Physical clearance thresholds (RC163 migration: head must be past the EXIT + 1 m for every kind).
Check(FollowerPortalAdmission.ClearanceFor("WalkThrough", 2) == 3.0, "RC163: WT corridor clears at span + 1 m");
Check(FollowerPortalAdmission.ClearanceFor("WalkThrough", 12) == 13.0, "RC163: long WT corridor clears only past its exit");
Check(FollowerPortalAdmission.ClearanceFor("Vault", 1) == 2.0, "RC163: action clears past landing + 1 m");
Check(Math.Abs(FollowerPortalAdmission.ClearanceFor("Jump", 3) - 4.0) < 1e-9, "RC163: jump clears past landing + 1 m");
Check(FollowerPortalAdmission.ClearanceFor("DropDown", double.NaN) == 2.2, "RC163: unknown span uses 1.2 m + 1 m");
Check(FollowerPortalAdmission.HeadPhysicallyCleared(2.5, 0.5, 2.0, false), "past clearance in lane: cleared");
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(1.9, 0.5, 2.0, false), "short of clearance: not cleared");
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(2.5, 3.0, 2.0, false), "far off the lane: not cleared");
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(5.0, 0.0, 2.0, true), "returning head never releases");
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(double.NaN, 0.0, 2.0, false), "NaN forward rejected");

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
