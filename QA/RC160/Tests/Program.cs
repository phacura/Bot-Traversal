using System.Text.Json;
using P = BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy;
using R = BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy.Reason;

// RC160: MovingLeaderFollowPolicy decision checks (pure, no game process, no physics).
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

P.Input In(float setting = 5f, bool eligible = true, bool pitForcing = false, float distance = 8f, float pitFollow = 12f,
    float leaderSpeed = 3f, float stopped = 0f, bool post = false, bool wasActive = false, bool due = false,
    bool path = false, float stale = -1f, float since = 100f)
    => new P.Input(setting, eligible, pitForcing, distance, pitFollow, leaderSpeed, stopped, post, wasActive, due, path, stale, since);

// Disabled / ineligible never force.
Check(P.Decide(In(setting: 0f)).Reason == R.Disabled && !P.Decide(In(setting: 0f)).Force, "setting 0 disables (PIT original behaviour)");
Check(!P.Decide(In(eligible: false)).Force && P.Decide(In(eligible: false)).Reason == R.Ineligible, "probe/mission/command/combat owner is never overridden");
Check(!P.Decide(In(distance: float.NaN)).Force, "non-finite distance is ignored");
Check(!P.Decide(In(pitForcing: true)).Force && P.Decide(In(pitForcing: true)).Reason == R.PitAlreadyForcing, "PIT's own forced call (patrol return) is left untouched");

// Activation.
Check(P.Decide(In(leaderSpeed: 0.5f)).Reason == R.Inactive, "standing leader: PIT settles normally");
Check(P.Decide(In(distance: 4f)).Reason == R.Inactive, "inside moving-follow distance: no chase");
var idle = P.Decide(In());
Check(idle.Active && idle.Force && idle.Reason == R.ForceIdleMover, "moving leader, pathless bot inside PIT radius: force chase now");
Check(Math.Abs(idle.SuppliedDistance - 12.25f) < 1e-4, "run margin is just outside PIT radius");
Check(idle.SuppliedDistance <= Math.Min(12f + 3f, 16f), "run margin stays below PIT sprint threshold");
var sprint = P.Decide(In(leaderSpeed: 5.5f));
Check(sprint.Force && sprint.SuppliedDistance > Math.Min(12f + 3f, 16f), "sprinting leader requests PIT sprint gait");
Check(P.Decide(In(leaderSpeed: 0.7f, post: true)).Force, "post-traversal window uses lower leader-moving threshold");
Check(!P.Decide(In(leaderSpeed: 0.7f, post: false)).Force, "outside post-traversal window 0.7 m/s is not moving");

// PIT already chases outside its radius.
var outside = P.Decide(In(distance: 14f));
Check(outside.Active && !outside.Force && outside.Reason == R.PitChasesNatively, "outside followDistance PIT chases by itself");

// Path refresh rules.
Check(P.Decide(In(path: true, stale: 1f)).Reason == R.PathFresh, "fresh path to leader is not recomputed");
Check(P.Decide(In(path: true, due: true)).Reason == R.ForceDecisionDue, "PIT cadence due: force chase instead of settle/StopMove");
// RC208 migration: a stale path is refreshed at most every 1.5 s (was: since 0.6f -> ForceStaleTarget, since 0.4f -> PathFresh, "every 0.5 s")
Check(P.Decide(In(path: true, stale: 4f, since: 1.6f)).Reason == R.ForceStaleTarget, "stale destination refreshed");
Check(P.Decide(In(path: true, stale: 4f, since: 1.4f)).Reason == R.PathFresh, "stale refresh limited to every 1.5 s");
Check(P.Decide(In(path: false, since: 0.1f)).Reason == R.PathFresh, "minimum 0.25 s between forced decisions");

// Hysteresis.
Check(P.Decide(In(wasActive: true, distance: 4.5f)).Active, "active state holds until 1 m inside setting");
// RC162 migration: while the leader keeps moving, release moved from (setting - 1 m) to 2.5 m.
Check(P.Decide(In(wasActive: true, distance: 3.9f)).Active, "RC162: moving leader keeps chase below setting - 1 m");
Check(!P.Decide(In(wasActive: true, distance: 2.4f)).Active, "RC162: moving leader releases at 2.5 m");
Check(!P.Decide(In(wasActive: true, distance: 3.9f, leaderSpeed: 0.2f, stopped: 0.8f)).Active, "stopped leader still releases 1 m inside setting");
Check(P.Decide(In(wasActive: true, leaderSpeed: 0.2f, stopped: 0.5f)).Active, "brief leader pause keeps chase (grace)");
Check(!P.Decide(In(wasActive: true, leaderSpeed: 0.2f, stopped: 0.8f)).Active, "leader stopped beyond grace: PIT settles");

// Exhaustive monotonic sweep: never force when disabled/ineligible/inside setting; always bounded distance.
int combinations = 0;
foreach (float setting in new[] { 0f, 3f, 5f, 8f, 12f })
foreach (bool eligible in new[] { false, true })
foreach (float distance in new[] { 0.5f, 3f, 5f, 7f, 11.9f, 12f, 20f })
foreach (float speed in new[] { 0f, 0.7f, 1.2f, 6f })
foreach (bool active in new[] { false, true })
foreach (bool due in new[] { false, true })
foreach (bool path in new[] { false, true })
{
    combinations++;
    var o = P.Decide(In(setting, eligible, false, distance, 12f, speed, speed < 1f ? 2f : 0f, false, active, due, path, path ? 0.5f : -1f, 10f));
    if (setting <= 0f || !eligible) Check(!o.Force && !o.Active, $"sweep off {setting}/{eligible}/{distance}/{speed}");
    if (o.Force)
    {
        if (distance >= 12f) throw new Exception("FAIL forced outside PIT radius");
        if (o.SuppliedDistance < 12f || o.SuppliedDistance > 12f + P.SprintMargin + 1e-3) throw new Exception("FAIL supplied distance bound");
        if (!active && distance <= setting) throw new Exception("FAIL activated inside setting");
    }
}
Check(combinations == 5 * 2 * 7 * 4 * 2 * 2 * 2, "exhaustive sweep covered " + combinations + " combinations");

File.WriteAllText(args[0], JsonSerializer.Serialize(new { passed = true, checks = checks.Count, cases = checks, combinations, physicsSimulated = false, scope = "RC160 moving-leader PIT follow decision" }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC160 moving-leader follow policy checks ({combinations} sweep combinations)");
