using System.Text.Json;
using BotTraversal.Core;

// RC163: exit-based early release, body-blocked head patience.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

// Exit-based clearance: a head still inside a WT corridor never releases the portal.
double wt = FollowerPortalAdmission.ClearanceFor("WalkThrough", 4.0);
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(2.27, 0.3, wt, false), "RC162 raid case: head 2.27 m into a 4 m WT corridor does not release");
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(4.5, 0.3, wt, false), "head just past the exit (inside margin) does not release");
Check(FollowerPortalAdmission.HeadPhysicallyCleared(5.1, 0.3, wt, false), "head 1 m past the exit releases");
double climb = FollowerPortalAdmission.ClearanceFor("Climb", 1.2);
Check(!FollowerPortalAdmission.HeadPhysicallyCleared(1.2, 0.2, climb, false), "RC162 raid case: head standing on the climb landing does not release");
Check(FollowerPortalAdmission.HeadPhysicallyCleared(2.3, 0.2, climb, false), "head that walked off the landing releases");
for (double span = 0.2; span <= 15; span += 0.2)
    foreach (var kind in new[] { "WalkThrough", "PhysicalCorridor", "Vault", "Climb", "Jump", "DropDown" })
    {
        double c = FollowerPortalAdmission.ClearanceFor(kind, span);
        if (Math.Abs(c - (span + FollowerPortalAdmission.ExitClearanceMargin)) > 1e-9) throw new Exception("FAIL clearance not span+margin " + kind + " " + span);
        if (FollowerPortalAdmission.HeadPhysicallyCleared(span, 0, c, false)) throw new Exception("FAIL released at the exit itself " + kind + " " + span);
    }
Check(true, "clearance sweep: every kind/span requires exit + 1 m");

// Body-blocked patience.
Check(FollowerPortalAdmission.HeadBodyBlockedPatience(true, 0), "blocked at admission: wait");
Check(FollowerPortalAdmission.HeadBodyBlockedPatience(true, 9.9), "blocked within 10 s: wait");
Check(!FollowerPortalAdmission.HeadBodyBlockedPatience(true, 10), "blocked for 10 s: normal stall handling resumes");
Check(!FollowerPortalAdmission.HeadBodyBlockedPatience(false, 1), "not blocked: normal stall handling");
Check(!FollowerPortalAdmission.HeadBodyBlockedPatience(true, double.NaN), "NaN age: no patience");
Check(!FollowerPortalAdmission.HeadBodyBlockedPatience(true, -1), "negative age: no patience");

File.WriteAllText(args[0], JsonSerializer.Serialize(new { passed = true, checks = checks.Count, cases = checks, physicsSimulated = false, scope = "RC163 exit clearance, body-blocked patience" }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC163 queue clearance/patience checks");
