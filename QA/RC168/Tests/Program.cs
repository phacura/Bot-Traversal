using System.Text.Json;
using System.Text.RegularExpressions;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Knowledge;

// RC168: Core v2 agent (state machine, time budgets), Walk executor rules, resume order, failure ladder,
// core selection, and the static "one zero-input writer" pin.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

AgentStateMachine.Input Base(AgentState s, float now = 10f, float entered = 10f) => new AgentStateMachine.Input
{
    State = s, Now = now, StateEnteredAt = entered, EdgeClass = EdgeClass.Walk, LearnedDuration = 1f, CorridorLength = 4f,
    DistanceAtStateEntry = 6f, DistanceToStaging = 6f, TakeoverRadius = 1.0f, HasCrossing = true, PathStillContainsCrossing = true,
    Grounded = true, GroundedStableFor = 1f
};
AgentStateMachine.Decision D(AgentStateMachine.Input i) => AgentStateMachine.Decide(i);

// ---------- state transitions ----------
{
    var i = Base(AgentState.Idle); i.HasCrossing = false;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == null, "Idle without a crossing stays Idle");
    i.HasCrossing = true;
    Check(D(i).Next == AgentState.Tracking && D(i).Reason == "crossingFound", "Idle -> Tracking when the mover's path runs over a link");
    i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Idle && !D(i).Failure && D(i).Reason == null, "a suspended Idle agent never starts tracking, even with a link on its path");
}
{
    var i = Base(AgentState.Tracking);
    Check(D(i).Next == AgentState.Tracking, "Tracking far from the staging point keeps tracking");
    i.PathStillContainsCrossing = false;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "pathChanged" && !D(i).Failure, "Tracking -> Idle when the mover re-paths away from the link (not a failure)");
    i = Base(AgentState.Tracking); i.DistanceToStaging = 0.95f;
    Check(D(i).Next == AgentState.Execute && D(i).Reason == "enteredTakeoverRadius", "Tracking -> Execute inside the takeover radius");
    i = Base(AgentState.Tracking); i.MoverPastStaging = true;
    Check(D(i).Next == AgentState.Execute && D(i).Reason == "moverPassedStaging", "Tracking -> Execute when the mover already steers to the link end");
    i = Base(AgentState.Tracking, now: 10f + 15.1f); i.DistanceAtStateEntry = 6f;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "trackingTimeout", "Tracking gives the bot back after 10 s + distance / 1.2 m/s");
    i = Base(AgentState.Tracking); i.DistanceToStaging = float.PositiveInfinity;
    Check(D(i).Next == AgentState.Tracking, "a staging point on another floor (infinite distance) never triggers a takeover");
}
{
    var i = Base(AgentState.Execute); i.Executor = ExecutorStatus.Running;
    Check(D(i).Next == AgentState.Execute, "Execute while the executor runs");
    i.Executor = ExecutorStatus.Completed;
    Check(D(i).Next == AgentState.Exit && !D(i).Failure, "Execute -> Exit when the executor completes");
    i.Executor = ExecutorStatus.Failed; i.ExecutorFailure = "noProgress";
    Check(D(i).Next == AgentState.Recover && D(i).Failure && D(i).FailureReason == "noProgress", "Execute -> Recover with the executor's failure reason");
    i.ExecutorFailure = null;
    Check(D(i).FailureReason == "executorFailed", "a failure without a reason is still named");
    i = Base(AgentState.Execute, now: 10f + 6.01f); i.Executor = ExecutorStatus.Running;
    Check(D(i).Next == AgentState.Recover && D(i).FailureReason == "executeTimeout", "Execute times out after max(length / 1 m/s + 2, learned x 2 + 1) = 6 s for a 4 m corridor");
    // RC168 pin migrated in RC168c: giving the bot back mid-corridor left it off the NavMesh, stuck in the ground
    // (raid 20261112-155559 bigmap). Combat now waits until the crossing ends; only death releases at once.
    i = Base(AgentState.Execute); i.Executor = ExecutorStatus.Running; i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Execute && !D(i).Failure, "combat during a crossing waits until the bot is out of the corridor (RC168c)");
    i.Executor = ExecutorStatus.Completed;
    Check(D(i).Next == AgentState.Exit, "a suspended crossing still completes to the settle point");
    i = Base(AgentState.Execute); i.Executor = ExecutorStatus.Running; i.Suspend = SuspendReason.Dead;
    Check(D(i).Next == AgentState.Idle && !D(i).Failure && D(i).Reason == "suspended:Dead", "death during a crossing releases at once, without a failure");
    i = Base(AgentState.Tracking); i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Idle && !D(i).Failure && D(i).Reason == "suspended:Combat", "combat while tracking (bot still on the NavMesh) gives the bot back at once");
    i = Base(AgentState.Exit); i.GroundedStableFor = 0.12f; i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Rejoin, "combat during Exit lets the bot settle first");
    i = Base(AgentState.Rejoin); i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "suspended:Combat", "combat during Rejoin (bot on the NavMesh) ends at once");
    i = Base(AgentState.Approach); i.DistanceToStaging = 0.4f; i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "suspended:Combat", "a suspended re-approach stops at the staging point instead of walking the link again");
    i = Base(AgentState.Approach); i.DistanceToStaging = 3f; i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Approach, "a suspended re-approach still walks back to the staging point");
    Check(AgentStateMachine.HoldsBody(AgentState.Execute) && AgentStateMachine.HoldsBody(AgentState.Exit) && AgentStateMachine.HoldsBody(AgentState.Approach) &&
          !AgentStateMachine.HoldsBody(AgentState.Tracking) && !AgentStateMachine.HoldsBody(AgentState.Rejoin) && !AgentStateMachine.HoldsBody(AgentState.Idle),
        "the corridor states are exactly Execute, Exit and Approach");
}
{
    var i = Base(AgentState.Exit); i.GroundedStableFor = 0.12f;
    Check(D(i).Next == AgentState.Rejoin && D(i).Reason == "settled", "Exit -> Rejoin once grounded for 0.1 s");
    i.GroundedStableFor = 0.05f;
    Check(D(i).Next == AgentState.Exit, "Exit waits for a stable landing");
    i = Base(AgentState.Exit, now: 11.01f); i.Grounded = false; i.GroundedStableFor = 0f;
    Check(D(i).Next == AgentState.Rejoin && D(i).Reason == "exitTimeout", "Exit never holds the bot more than 1 s");
}
{
    var i = Base(AgentState.Rejoin);
    Check(D(i).Next == AgentState.Rejoin, "Rejoin waits for the mover");
    i.ConsumerWroteInput = true;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "rejoined", "Rejoin -> Idle when the mover writes again");
    i = Base(AgentState.Rejoin); i.RejoinExhausted = true;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "rejoinExhausted", "Rejoin ends when every resume strategy was tried");
    i = Base(AgentState.Rejoin, now: 11.01f);
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "rejoinTimeout", "Rejoin gives up after 1 s");
}
{
    var i = Base(AgentState.Approach); i.DistanceToStaging = 0.4f;
    Check(D(i).Next == AgentState.Execute && D(i).Reason == "reapproached", "Approach -> Execute back at the staging point");
    i = Base(AgentState.Approach, now: 10f + 8.01f); i.DistanceAtStateEntry = 20f; i.DistanceToStaging = 3f;
    Check(D(i).Failure && D(i).FailureReason == "approachTimeout", "Approach fails after at most 8 s");
    // RC168 pin migrated in RC169: Queue is used now (PortalAdmission, QA/RC169); Align and Suspended stay unused.
    foreach (var s in new[] { AgentState.Align, AgentState.Suspended })
        Check(D(Base(s)).Next == AgentState.Idle, "unused state " + s + " never holds a bot (RC168)");
    { var q = Base(AgentState.Queue); q.HasCrossing = false; Check(D(q).Next == AgentState.Idle, "Queue without a crossing gives the bot back (RC169)"); }
    Check(D(Base(AgentState.Recover)).Next == AgentState.Idle, "Recover hands back after the ladder");
}

// ---------- budgets ----------
Check(AgentStateMachine.Budget(AgentState.Tracking, EdgeClass.Walk, 1, 4, 0) == 10f && Math.Abs(AgentStateMachine.Budget(AgentState.Tracking, EdgeClass.Walk, 1, 4, 24) - 30f) < 1e-3 &&
      AgentStateMachine.Budget(AgentState.Tracking, EdgeClass.Walk, 1, 4, 500) == 90f, "budget: Tracking 10 s + distance / 1.2, capped at 90 s");
Check(AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1, 4, 0) == 6f && AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 5, 2, 0) == 11f &&
      AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1, 60, 0) == 25f && AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 0.3f, 0.2f, 0) == 3f,
      "budget: Walk Execute = max(length + 2, learned x 2 + 1), 3..25 s");
Check(AgentStateMachine.Budget(AgentState.Exit, EdgeClass.Walk, 1, 4, 0) == 1f && AgentStateMachine.Budget(AgentState.Rejoin, EdgeClass.Walk, 1, 4, 0) == 1f &&
      AgentStateMachine.Budget(AgentState.Approach, EdgeClass.Walk, 1, 4, 0.5f) == 3f && AgentStateMachine.Budget(AgentState.Approach, EdgeClass.Walk, 1, 4, 20f) == 8f,
      "budget: Exit 1 s, Rejoin 1 s, Approach 3..8 s");
Check(float.IsPositiveInfinity(AgentStateMachine.Budget(AgentState.Idle, EdgeClass.Walk, 1, 4, 0)) &&
      AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, float.NaN, float.NaN, float.NaN) == 3f, "budget: only Idle is unbounded; NaN inputs give the minimum");
{
    // Exhaustive: with no progress signal at all, every holding state is left within its budget (simulated clock).
    foreach (var s in new[] { AgentState.Tracking, AgentState.Approach, AgentState.Execute, AgentState.Exit, AgentState.Rejoin })
    {
        float t = 0f, limit = AgentStateMachine.Budget(s, EdgeClass.Walk, 1f, 4f, 6f);
        var i = Base(s, 0f, 0f); i.Executor = ExecutorStatus.Running; i.Grounded = false; i.GroundedStableFor = 0f;
        AgentState next = s;
        while (next == s && t < 200f) { t += 0.05f; i.Now = t; next = D(i).Next; }
        Check(next != s && t <= limit + 0.05f + 1e-3f, "simulated clock: " + s + " is left within its " + limit + " s budget");
    }
    // RC168c: a suspension that waits for the corridor end can never extend a state past its budget.
    foreach (var s in new[] { AgentState.Approach, AgentState.Execute, AgentState.Exit })
    {
        float t = 0f, limit = AgentStateMachine.Budget(s, EdgeClass.Walk, 1f, 4f, 6f);
        var i = Base(s, 0f, 0f); i.Executor = ExecutorStatus.Running; i.Grounded = false; i.GroundedStableFor = 0f; i.Suspend = SuspendReason.Combat;
        AgentState next = s;
        while (next == s && t < 200f) { t += 0.05f; i.Now = t; next = D(i).Next; }
        Check(next != s && t <= limit + 0.05f + 1e-3f, "simulated clock, in combat: " + s + " is still left within its " + limit + " s budget");
    }
}

// ---------- Walk policy ----------
{
    WalkPolicy.Project(3f, 2f, 0f, 0f, 10f, 0f, out float along, out float lateral, out float length);
    Check(Math.Abs(along - 3f) < 1e-4 && Math.Abs(Math.Abs(lateral) - 2f) < 1e-4 && Math.Abs(length - 10f) < 1e-4, "project: along and lateral on the corridor");
    WalkPolicy.Project(3f, 4f, 0f, 0f, 0f, 0f, out along, out lateral, out length);
    Check(length < 1e-3 && along == 0f && Math.Abs(lateral - 5f) < 1e-4, "project: a degenerate corridor gives the distance as lateral");
    Check(WalkPolicy.PursuitAlong(3f, 10f) == 4f && Math.Abs(WalkPolicy.PursuitAlong(9.8f, 10f) - 10.3f) < 1e-4 && WalkPolicy.PursuitAlong(-2f, 10f) == 1f && WalkPolicy.PursuitAlong(float.NaN, 10f) == 1f,
        "pursuit: 1 m ahead, at most 0.3 m past the end, never behind the start");
    Check(WalkPolicy.IsComplete(0.5f, 5f, 10f, 3f) && WalkPolicy.IsComplete(5f, 9.85f, 10f, 0.5f) && !WalkPolicy.IsComplete(5f, 9.85f, 10f, 1.2f) && !WalkPolicy.IsComplete(5f, 5f, 10f, 0f),
        "complete: within 0.55 m of the settle point, or at the end of the corridor and inside it");
    Check(WalkPolicy.TakeoverRadius(0f) == 0.9f && Math.Abs(WalkPolicy.TakeoverRadius(2f) - 1.3f) < 1e-4 && WalkPolicy.TakeoverRadius(6f) == 1.6f && WalkPolicy.TakeoverRadius(float.NaN) == 0.9f,
        "takeover radius: 0.7 + 0.3 x speed, 0.9..1.6 m");
    Check(float.IsPositiveInfinity(WalkPolicy.StagingDistance(0.5f, 2f)) && WalkPolicy.StagingDistance(0.5f, -0.5f) == 0.5f, "staging distance: another floor never counts");
    Check(WalkPolicy.Failure(10f, 9.5f, 2.1f, 0f) == "lateralDrift" && WalkPolicy.Failure(10f, 9.5f, 0.2f, 1.6f) == "fellBelowCorridor" &&
          WalkPolicy.Failure(10f, 8.4f, 0.2f, 0f) == "noProgress" && WalkPolicy.Failure(10f, 9f, 1.9f, 1.4f) == null, "walk failures: drift 2 m, 1.5 m below, 1.5 s without progress");
    Check(!WalkPolicy.Advanced(1f, 1.05f) && WalkPolicy.Advanced(1f, 1.1f), "progress counts in 0.1 m steps");
}
{
    // Simulated walks: a clean 5 m corridor completes inside the Execute budget; a blocked one fails by noProgress.
    float budget = AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1f, 5f, 0f);
    float t = 0f, x = -0.8f, best = x, last = 0f; string end = null;
    while (end == null && t < 60f)
    {
        t += 0.02f; x += 1.5f * 0.02f;
        WalkPolicy.Project(x, 0.1f, 0f, 0f, 5f, 0f, out float along, out float lat, out float len);
        if (WalkPolicy.IsComplete(Math.Abs(5f - x), along, len, Math.Abs(lat))) { end = "complete"; break; }
        if (WalkPolicy.Advanced(best, along)) { best = along; last = t; }
        end = WalkPolicy.Failure(t, last, Math.Abs(lat), 0f);
    }
    Check(end == "complete" && t < budget, "simulated walk: 5 m at 1.5 m/s completes (" + Math.Round(t, 2) + " s) inside the " + budget + " s budget");
    t = 0f; x = 1f; best = 1f; last = 0f; end = null;
    while (end == null && t < 60f)
    {
        t += 0.02f; x = 1.03f; // pressed against a wall
        WalkPolicy.Project(x, 0f, 0f, 0f, 5f, 0f, out float along, out float lat, out float len);
        if (WalkPolicy.Advanced(best, along)) { best = along; last = t; }
        end = WalkPolicy.Failure(t, last, Math.Abs(lat), 0f);
    }
    Check(end == "noProgress" && t <= 1.53f, "simulated walk: a blocked body fails by noProgress after 1.5 s");
    // Worst case ladder: stall, re-approach (budget), stall, walk back to staging (budget), detour - always ends.
    float approach = AgentStateMachine.Budget(AgentState.Approach, EdgeClass.Walk, 1f, 5f, 15f);
    float worst = 1.5f + approach + 1.5f + approach;
    Check(approach == 8f && worst <= 19f, "ladder: the worst case (stall, re-approach, stall, return, detour) ends within " + worst + " s");
}

// ---------- resume and ladder ----------
Check(WalkPolicy.FirstResume(true, true, 5, 2) == ResumeStrategy.AdvanceCorner, "resume: same path with corners after the link -> advance the corner index");
Check(WalkPolicy.FirstResume(true, true, 5, 4) == ResumeStrategy.ReissueDestination, "resume: the link ends the path -> re-issue the destination");
Check(WalkPolicy.FirstResume(false, true, 5, 2) == ResumeStrategy.ReissueDestination && WalkPolicy.FirstResume(true, false, 5, 2) == ResumeStrategy.ReissueDestination,
    "resume: the mover re-pathed or lost its path -> re-issue the destination");
Check(WalkPolicy.NextResume(ResumeStrategy.AdvanceCorner) == ResumeStrategy.ReissueDestination && WalkPolicy.NextResume(ResumeStrategy.ReissueDestination) == ResumeStrategy.None &&
      WalkPolicy.NextResume(ResumeStrategy.None) == ResumeStrategy.None, "resume order: advance corner -> re-issue -> let go");
Check(WalkPolicy.Ladder(1) == LadderStep.Reapproach && WalkPolicy.Ladder(2) == LadderStep.Detour && WalkPolicy.Ladder(7) == LadderStep.Detour, "ladder: re-approach once, then detour");
Check(WalkPolicy.IsBrake(3f, 1.4f) && !WalkPolicy.IsBrake(3f, 1.6f) && !WalkPolicy.IsBrake(0.8f, 0f), "handoff brake: losing more than half of a running speed");
{
    float[] xs = { 0, 5, 10, 10.4f, 20 }, ys = { 0, 0, 0, 0, 0 }, zs = { 0, 0, 0, 2.5f, 2.5f };
    Check(WalkPolicy.FindLinkPair(xs, ys, zs, 5, 0, 10, 0, 0, 10.4f, 0, 2.5f, 0.35f, 0.8f) == 2, "link pair found on the path");
    Check(WalkPolicy.FindLinkPair(xs, ys, zs, 5, 3, 10, 0, 0, 10.4f, 0, 2.5f, 0.35f, 0.8f) == 2, "link pair still found while the mover steers to the link end");
    Check(WalkPolicy.FindLinkPair(xs, ys, zs, 5, 4, 10, 0, 0, 10.4f, 0, 2.5f, 0.35f, 0.8f) == -1, "a link the mover has passed is ignored");
    Check(WalkPolicy.FindLinkPair(xs, ys, zs, 5, 0, 10, 2, 0, 10.4f, 0, 2.5f, 0.35f, 0.8f) == -1, "a link 2 m higher does not match");
    Check(WalkPolicy.FindLinkPair(xs, ys, zs, 5, 0, 10.4f, 0, 2.5f, 10, 0, 0, 0.35f, 0.8f) == -1, "a one-way link is not matched backwards");
}

// ---------- Walk link hint (test tools) ----------
Check(BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(0f) == "ahead" && BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(90f) == "right" &&
      BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(-90f) == "left" && BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(180f) == "behind" &&
      BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(-180f) == "behind", "hint bearing: ahead, right, left, behind");
Check(BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(40f) == "ahead-right" && BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(-130f) == "behind-left" &&
      BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(22f) == "ahead" && BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(23f) == "ahead-right" &&
      BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(370f) == "ahead" && BotTraversal.CoreV2.TestTools.TestToolsPolicy.Bearing(float.NaN) == "here",
      "hint bearing: 45-degree sectors, wrapped angles, NaN");

// ---------- core selection ----------
Check(!CoreSelector.Decide(CoreScope.Off, false, true), "scope Off: no bot belongs to Core v2");
Check(CoreSelector.Decide(CoreScope.TestBotsOnly, false, true), "scope TestBotsOnly: a test bot belongs to Core v2");
Check(!CoreSelector.Decide(CoreScope.TestBotsOnly, true, true) && !CoreSelector.Decide(CoreScope.TestBotsOnly, true, false), "a PIT follower never belongs to Core v2 in RC168");
Check(!CoreSelector.Decide(CoreScope.TestBotsOnly, false, false), "an ordinary bot never belongs to Core v2 in RC168");
// RC173 migration: AllNonPit is implemented and appended (was: "Enum.GetNames(typeof(CoreScope)).Length == 2")
Check(string.Join(",", Enum.GetNames(typeof(CoreScope))) == "Off,TestBotsOnly,AllNonPit", "F12 offers only the implemented scopes (Off, TestBotsOnly, RC173 AllNonPit)");

// ---------- static pins ----------
string root = AppContext.BaseDirectory;
while (root != null && !Directory.Exists(Path.Combine(root, "BotTraversal-1.0.1-SOURCE"))) root = Path.GetDirectoryName(root);
Check(root != null, "repository root found");
string agentDir = Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Agent");
string routingDir = Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Routing");
var files = Directory.GetFiles(agentDir, "*.cs").Concat(Directory.GetFiles(routingDir, "*.cs")).ToArray();
Check(files.Length >= 6, "agent and routing sources present (" + files.Length + ")");
int zeroWriters = 0, rawMoves = 0; string zeroFile = "";
foreach (string f in files)
{
    string src = File.ReadAllText(f);
    string name = Path.GetFileName(f);
    zeroWriters += Regex.Matches(src, @"\.Move\(\s*Vector2\.zero\s*\)").Count;
    if (Regex.IsMatch(src, @"\.Move\(\s*Vector2\.zero\s*\)")) zeroFile = name;
    int raw = Regex.Matches(src, @"\b(player|p|Player)\s*\.\s*Move\s*\(").Count;
    if (name != "MotionDriver.cs") Check(raw == 0, "no raw Player.Move outside MotionDriver (" + name + ")");
    rawMoves += raw;
    Check(!src.Contains("TryCommitNativePlayerMove") && !Regex.IsMatch(src, @"\.StopMove\s*\(") && !Regex.IsMatch(src, @"Mover\s*\.\s*Stop\s*\("),
        "agent code never stops the mover or uses the legacy writer (" + name + ")");
    Check(!src.Contains("NavMesh.AddLink"), "agent code never publishes links (" + name + ")");
}
Check(zeroWriters == 1 && zeroFile == "MotionDriver.cs", "exactly one zero-input write, in MotionDriver");
{
    string md = File.ReadAllText(Path.Combine(agentDir, "MotionDriver.cs"));
    int stopAt = md.IndexOf("internal static bool Stop(", StringComparison.Ordinal);
    int releaseAt = md.IndexOf("internal static void Release(", StringComparison.Ordinal);
    int zeroAt = md.IndexOf("Move(Vector2.zero)", StringComparison.Ordinal);
    Check(stopAt > 0 && zeroAt > stopAt && zeroAt < releaseAt, "the zero-input write lives inside MotionDriver.Stop");
    Check(md.Contains("intent == StopIntent.None") && md.Contains("v2.zeroInput.violation"), "Stop refuses (and records) a zero input without a reason");
    // RC177 migration: Core v2 asks its own follower list (PitFollowers.LegacyManages = the legacy BossPlayers.IsFollower)
    // RC192 migration: renamed PitDrivesItself (was: md.Contains("PitFollowers.LegacyManages(bot)) return false"))
    Check(md.Contains("PitFollowers.PitDrivesItself(bot)) return false"), "MotionDriver refuses PIT followers in RC168");
    Check(rawMoves == 3, "MotionDriver has exactly three raw Player.Move writers: Move, Stop and the release carry (" + rawMoves + ")");
}

// ---------- RC168b: test bots stay friendly to PIT followers ----------
{
    // RC168b raid 20261112-150329 bigmap: PIT followers killed test Scavs 2-6 s after spawn. PIT's Enemy.MakeEnemy
    // writes BotMemory.AddEnemy and BotEnemiesController.AddNew/SetInfo itself when BotsGroup.AddEnemy refuses.
    Check(BotTraversal.CoreV2.TestTools.TestToolsPolicy.ForceFriendly(false, true, false, false, true) &&
          BotTraversal.CoreV2.TestTools.TestToolsPolicy.ForceFriendly(true, false, false, false, true) &&
          BotTraversal.CoreV2.TestTools.TestToolsPolicy.ForceFriendly(true, true, true, true, false),
        "a PIT follower and a test bot are friendly in both directions; two test bots always are");
    Check(!BotTraversal.CoreV2.TestTools.TestToolsPolicy.ForceFriendly(false, false, false, false, true),
        "two ordinary bots are never forced friendly (hostility of the raid is untouched)");
    Check(!BotTraversal.CoreV2.TestTools.TestToolsPolicy.ForceFriendly(false, true, true, false, false) &&
          BotTraversal.CoreV2.TestTools.TestToolsPolicy.ForceFriendly(false, true, true, false, true),
        "an infected bot may fight a test bot only when '10 Friendly to infected' is off");
    string toolsDir = Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "TestTools");
    string hs = File.ReadAllText(Path.Combine(toolsDir, "TestBotHostility.cs"));
    Check(hs.Contains("AccessTools.Method(typeof(BotMemory), \"AddEnemy\", new[] { typeof(IPlayer), typeof(BotGroupEnemyInfo), typeof(bool) })"),
        "BotMemory.AddEnemy is guarded (every per-bot enemy record passes through it)");
    Check(hs.Contains("\"pitTeam.Utils.Enemy:MakeEnemy\"") && hs.Contains("__result = null; PitMakeEnemyBlocked++"),
        "PIT MakeEnemy is refused with its own null outcome for a forced-friendly pair");
    Check(hs.Contains("bot.BotsGroup.RemoveEnemy(other)") && hs.Contains("bot.Memory?.DeleteInfoAboutEnemy(other)"),
        "the sweep removes records through the game's own enemy-removal path (OnEnemyRemove for SAIN, GoalEnemy cleared)");
    Check(BotTraversal.CoreV2.TestTools.TestBotHostility.SweepInterval <= 0.25f, "the sweep runs at least four times a second");
    Check(Regex.Matches(hs, @"priority = Priority\.First").Count == 1 && Regex.Matches(hs, @"Patch\(harmony, ").Count >= 6,
        "every hostility prefix goes through the one Priority.First patch helper");
    string host = File.ReadAllText(Path.Combine(toolsDir, "TestToolsHost.cs"));
    Check(host.Contains("TestBotHostility.Sweep(world, now)") && host.Contains("TestBotHostility.ResetRaid()"),
        "the test tools tick runs the sweep and reset clears its counters");
    string targets = File.ReadAllText(Path.Combine(toolsDir, "TestBotTargets.cs"));
    Check(targets.Contains("orbitNotEnabledAtSpawn"), "ORBIT target mode on a bot spawned without ORBIT takeover names the cause");
    string levels = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Diagnostics", "DiagnosticLevels.cs"));
    Check(levels.Contains("\"test.hostility\""), "test.hostility is a summary event");
}

// ---------- RC168c: the first real crossing (raid 20261112-155559 bigmap) ----------
{
    // Link #157 was walked by its agent; the body passed the ends of neighbouring link #155 (same slope), the
    // physical leak scan revoked every link, the agent let go mid-corridor and the bot stayed stuck in the ground.
    string host = File.ReadAllText(Path.Combine(agentDir, "AgentHost.cs"));
    string v2host = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Host", "CoreV2Host.cs"));
    string plugin = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "BotTraversalPlugin.cs"));
    // Pin migrated in RC168e: the scan also passes the window start (track.At) for the agent-drove exemption.
    Check(v2host.Contains("AgentHost.PhysicalExempt(bot, track.Edge, track.At, now)") && !v2host.Contains("AgentHost.CrossedByAgent("),
        "physical leak scan exempts a Core v2 test bot on any Walk link, not only the agent's own edge");
    // Pin migrated in RC168e: same order, with the window start and DroveSince between the two checks.
    Check(Regex.IsMatch(host, @"PhysicalExempt\(BotOwner bot, int edgeId, float since, float now\)[\s\S]{0,200}CrossedByAgent\(bot, edgeId, now\)[\s\S]{0,200}CoreSelector\.IsV2\(bot\)[\s\S]{0,120}EdgeClass\.Walk"),
        "the exemption is limited to Core v2 bots and Walk links (every other bot is still checked)");
    Check(host.Contains("(a.FinishOnly || a.HoldsBody)") && host.Contains("a.BeginFinish(reason, now)") && host.Contains("MotionDriver.ReleaseAllExcept(KeepLeases)"),
        "a soft reset keeps an agent that holds a bot in a corridor, with its lease, until the crossing ends");
    // Pin migrated in RC168d: both exception paths go through Fault(), which does the one hard reset.
    Check(host.Contains("ResetAll(\"raidReset\", true)") && Regex.Matches(host, @"ResetAll\(""exception:"" \+ ex\.GetType\(\)\.Name, true\)").Count == 1 &&
          Regex.Matches(host, @"Fault\(""\[BT\] Core v2 agents[^""]*"", ex\)").Count == 2,
        "raid end and exceptions are hard resets (release at once)");
    // Pins migrated in RC169: per-class cooldowns (UsableClassMask) and the arbiter's EntryStillValid precondition (AgentRecovery.cs).
    Check(host.Contains("if (a.FinishOnly) return 0;") && host.Contains("a.UsableClassMask(Time.time)"), "a finishing agent's re-issued route never sees links");
    Check(File.ReadAllText(Path.Combine(agentDir, "AgentRecovery.cs")).Contains("pre.EntryStillValid = !FinishOnly &&"), "a finishing agent never walks the link a second time");
    Check(host.Contains("(!a.FinishOnly && !CoreSelector.IsV2(a.Bot))"), "switching the scope off does not drop a bot mid-corridor");
    // RC180 migration: no follower gate any more - with no followers the raid itself runs (Core v2 ticks the agents); the one
    // detached tick is in the branch where the raid does not run (traversal off, Fika client) (was: two TickDetached calls)
    Check(Regex.Matches(plugin, @"AgentHost\.TickDetached\(Time\.time\)").Count == 1 &&
          Regex.IsMatch(plugin, @"if\(!global::BotTraversal\.CoreV2\.Host\.RaidLifecyclePolicy\.Runs\([^)]*\)\)\s*\{\s*global::BotTraversal\.CoreV2\.Agent\.AgentHost\.TickDetached\(Time\.time\);"),
        "with traversal off (or on a Fika client), a held crossing is still walked to its end; with no followers the raid runs");
    // Pin migrated in RC168d: the same offset, read through the guarded Gap() (never a destroyed body).
    Check(Regex.Matches(host, @"body = Body\(\), navMesh = Gap\(\)").Count >= 3 && host.Contains("private object Gap() => BotMoverAdapter.TryPosition(Bot, out Vector3 p) ? NavGap(p) : null;"),
        "release and result events record the body's offset from the NavMesh");
}

// ---------- RC168d: uphill snap-back and the NullReferenceException flood (raid 20261112-163934 bigmap) ----------
{
    // #157 was crossed uphill (result "crossed", AdvanceCorner, 0.02 s) but the body was already 3.7 m back below
    // the staging point: BotMover.method_12 restored its pre-corridor link (_prevSuccessLinkedFrom). Later a removed
    // test bot's Release read Bot.Position on a destroyed transform: 19,750 exceptions, every frame, links revoked.
    string host = File.ReadAllText(Path.Combine(agentDir, "AgentHost.cs"));
    string adapter = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Routing", "BotMoverAdapter.cs"));
    string targets = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "TestTools", "TestBotTargets.cs"));
    string levels = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Diagnostics", "DiagnosticLevels.cs"));

    string Method(string src, string signature)
    {
        int at = src.IndexOf(signature, StringComparison.Ordinal);
        if (at < 0) throw new Exception("FAIL method not found: " + signature);
        int open = src.IndexOf('{', at), depth = 0;
        for (int k = open; k < src.Length; k++)
        {
            if (src[k] == '{') depth++;
            else if (src[k] == '}' && --depth == 0) return src.Substring(at, k - at + 1);
        }
        throw new Exception("FAIL unbalanced: " + signature);
    }

    // relink on handover
    Check(Regex.IsMatch(host, @"relinked = BotMoverAdapter\.Relink\(Bot, out relinkGap\);[\s\S]{0,200}AgentHost\.Suppress\(Bot, false\);\s*MotionDriver\.Release\(lease, true\);"),
        "Rejoin re-anchors BotMover at the body before the anti-snap patches stop skipping it");
    string relink = Method(adapter, "internal static bool Relink(BotOwner bot, out float gap)");
    foreach (string write in new[] { "m._prevSuccessLinkedFrom = hit.position;", "m._prevPosLinkedTime = now;", "m._linkedToNavmeshInitially = true;",
                                     "m._lastGoodCastPoint = hit.position;", "m._lastGoodCastPointTime = now;", "m._allowTeleport = false;", "m.PositionOnWayInner = body;" })
        Check(relink.Contains(write), "Relink writes " + write + " (what BotMover writes after a good SetPlayerToNavMesh)");
    Check(relink.Contains("NavMesh.SamplePosition(body, out UnityEngine.AI.NavMeshHit hit, RelinkRadius,") && BotTraversal.CoreV2.Routing.BotMoverAdapter.RelinkRadius <= 2f,
        "the new link is the nearest NavMesh point within 2 m of the body (a failed cast can only teleport next to the body)");
    Check(Regex.IsMatch(Method(host, "private void Release(string reason, float now, bool carry)"), @"if \(held && AgentHost\.Alive\(Bot\)\) BotMoverAdapter\.Relink\(Bot, out _\);"),
        "a release that held the body also re-anchors BotMover");
    Check(Regex.IsMatch(Method(host, "private bool Detour(string reason, float now, float cooldownSeconds)") /* RC169 signature */, @"if \(lease\.Valid && AgentHost\.Alive\(Bot\)\) BotMoverAdapter\.Relink\(Bot, out _\);"),
        "a detour from the staging point re-anchors BotMover before the re-issued route");
    Check(relink.Contains("if (m == null || !TryPosition(bot, out Vector3 body)) return false;") && relink.Contains("catch { return false; }"),
        "Relink does nothing for a missing or destroyed bot");

    // snap-back watch
    Check(TraversalAgent.SnapJumpMetres == 1f && TraversalAgent.SnapWatchSeconds >= 1.5f, "a one-tick jump over 1 m within 2 s of a handover is logged as v2.agent.snapBack");
    Check(Method(host, "internal void Tick(float now)").Contains("WatchSnap(now);") && host.Contains("BeginSnapWatch(now, relinked, relinkGap);"),
        "the watch starts at the handover and runs in every agent tick");
    Check(levels.Contains("\"v2.agent.snapBack\"") && levels.Contains("\"test.jump\""), "snapBack and test.jump are summary events");
    Check(targets.Contains("WatchJump(r, p, now);") && BotTraversal.CoreV2.TestTools.TestBotTargets.JumpMetres == 1f &&
          BotTraversal.CoreV2.TestTools.TestBotTargets.JumpMaxTickSeconds <= 0.25f && targets.Contains("jumps = r.Jumps"),
        "every test run logs one-tick jumps (BotMover snaps) with BotMover's link state, also without an agent");

    // never read a destroyed body
    Check(!host.Contains("V(Bot.Position)") && !host.Contains("NavGap(Bot.Position)"), "agent diagnostics never read Bot.Position directly");
    foreach (string sig in new[] { "private void Release(string reason, float now, bool carry)", "internal void BeginFinish(string reason, float now)",
                                   "private void Crossed(string reason, float now)", "internal void Drop(string reason, float now)", "internal void Reset(string reason, float now)" })
        Check(!Method(host, sig).Contains("Bot.Position"), sig + " never reads Bot.Position");
    Check(Method(host, "internal static bool Alive(BotOwner bot)").Contains("bot.Transform.Original != null"), "a bot whose transform is destroyed is not alive");
    Check(Method(adapter, "internal static bool TryPosition(BotOwner bot, out Vector3 position)").Contains("catch { return false; }"), "TryPosition swallows a destroyed transform");
    Check(!Method(targets, "private static void Finish(string id, Run r, string outcome, float now)").Contains("r.Bot.Position"), "test.result never reads a destroyed body");

    // one agent cannot take the loop down
    string tick = Method(host, "private static void TickAgents(float now, bool live)");
    Check(Regex.IsMatch(tick, @"try\s*\{[\s\S]*a\.Tick\(now\);[\s\S]*\}\s*catch \(Exception ex\)\s*\{\s*AgentFault\(a, ex, now\);\s*Gone\.Add\(kv\.Key\);"),
        "an agent that throws is dropped alone; the others keep ticking");
    string reset = Method(host, "internal static void ResetAll(string reason, bool hard)");
    Check(Regex.IsMatch(reset, @"catch \(Exception ex\) \{ AgentFault\(a, ex, now\); \}") && reset.IndexOf("Agents.Clear();") > reset.IndexOf("AgentFault"),
        "a reset always clears the agent table, even when an agent throws");
    string fault = Method(host, "private static void Fault(string where, Exception ex)");
    Check(fault.Contains("if (stack != lastFaultStack)") && fault.Contains("catch { Agents.Clear(); Suppressed.Clear(); }"),
        "an exception is logged once per distinct stack and the hard reset itself can never throw");
    string drop = Method(host, "internal void Drop(string reason, float now)");
    Check(drop.Contains("MotionDriver.Release(lease, false)") && drop.Contains("AgentHost.Suppress(Bot, false)"), "a dropped agent still gives back its lease and suppression");
}

// ---------- RC168e: a physical "leak" ended testing for the raid (raid 20261112-211018 bigmap) ----------
{
    // The agent walked WalkThrough #154; its body passed both ends of DropDown #48 in 0.5 s (no NavMesh path between
    // them): link.leak physical, every link revoked after the first successful run. Links are now bound to the run.
    string host = File.ReadAllText(Path.Combine(agentDir, "AgentHost.cs"));
    string v2host = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Host", "CoreV2Host.cs"));
    string targets = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "TestTools", "TestBotTargets.cs"));

    string Body(string src, string signature)
    {
        int at = src.IndexOf(signature, StringComparison.Ordinal);
        if (at < 0) throw new Exception("FAIL method not found: " + signature);
        int open = src.IndexOf('{', at), depth = 0;
        for (int k = open; k < src.Length; k++)
        {
            if (src[k] == '{') depth++;
            else if (src[k] == '}' && --depth == 0) return src.Substring(at, k - at + 1);
        }
        throw new Exception("FAIL unbalanced: " + signature);
    }

    // the false positive
    string drove = Body(host, "internal static bool DroveSince(BotOwner bot, float since)");
    Check(drove.Contains("a.State != AgentState.Idle && a.State != AgentState.Tracking") && drove.Contains("a.LastCrossedAt >= since - DroveGraceSeconds"),
        "a body the agent drove (or finished driving) during the scan window is no leak, whichever link's ends it passed");
    Check(AgentHost.DroveGraceSeconds >= 1f && AgentHost.DroveGraceSeconds <= 5f,
        "the grace after a crossing is short (1-5 s)");
    Check(Regex.IsMatch(Body(host, "internal static bool PhysicalExempt(BotOwner bot, int edgeId, float since, float now)"), @"CrossedByAgent[\s\S]*DroveSince\(bot, since\)[\s\S]*EdgeClass\.Walk"),
        "the physical exemption asks whether the bot's own agent drove it");

    // a test bot's leak is bound to its run
    string leak = Body(v2host, "private static void Leak(string source, BotOwner bot, int edgeId, object detail)");
    // RC177 migration: Core v2 asks its own follower list (PitFollowers.LegacyManages = the legacy BossPlayers.IsFollower)
    // RC192 migration: renamed PitDrivesItself (was: leak.Contains("!PitFollowers.LegacyManages(bot)"))
    Check(leak.Contains("TestBotRoster.IsTest(bot)") && leak.Contains("!PitFollowers.PitDrivesItself(bot)") && leak.Contains("TestRunLeaks < TestRunLeakLimit"),
        "only an F12 test bot (never a PIT follower), and only up to the limit, has its leak bound to its run");
    Check(Regex.IsMatch(leak, @"if \(testRun\)\s*\{\s*TestRunLeaks\+\+;\s*global::BotTraversal\.CoreV2\.Agent\.AgentHost\.EndFor\(bot, reason\);\s*global::BotTraversal\.CoreV2\.TestTools\.TestBotTargets\.End\(bot\.ProfileId, reason\);"),
        "a test-run leak ends that bot's agent and its run");
    Check(Regex.IsMatch(leak, @"else global::BotTraversal\.CoreV2\.Agent\.AgentHost\.ResetAll\(reason\);") &&
          Regex.IsMatch(leak, @"return;\s*\}\s*PrivateLinkPublisher\.DisableForRaid\(reason\);\s*phase = Phase\.Off;"),
        "every other leak still resets all agents and revokes every link for the raid");
    // RC172b2 migration: a Core v2 PIT follower's leak is bound to that follower (endFollowerRoute)
    // (was: "action = testRun ? \"endTestRun\" : \"disableAllLinksForRaid\"")
    // RC172b3 migration: a Core v2 follower's leak is logged and rescued (rescueAndContinue), a legacy follower's logged (followerLogged)
    // RC173 migration: a general bot's leak cools that bot's links (generalBotCooled)
    // (was: "... pitFollower ? \"followerLogged\" : \"disableAllLinksForRaid\"")
    Check(leak.Contains("action = testRun ? \"endTestRun\" : v2Follower ? \"rescueAndContinue\" : pitFollower ? \"followerLogged\" : general ? \"generalBotCooled\" : \"disableAllLinksForRaid\""), "link.leak records which action was taken");
    Check(BotTraversal.CoreV2.Host.CoreV2Host.TestRunLeakLimit >= 1 && BotTraversal.CoreV2.Host.CoreV2Host.TestRunLeakLimit <= 10 &&
          v2host.Contains("AgentPaths = 0; AgentCrossings = 0; TestRunLeaks = 0;"),
        "the limit is small and resets each raid");

    // links bound to the target run
    string visible = Body(host, "internal static int VisibleAreas(BotOwner bot, bool orbitDriven)");
    // RC172b migration: or inside a Core v2 PIT follower's BT route (was: "if (!TestBotTargets.Holds(bot)) return 0;")
    // RC172b2 migration: PitTrailDriver.LinksBound (the BT route also while issued, or the follower's own fight moves)
    // (was: "... !global::BotTraversal.CoreV2.Follow.PitTrailDriver.Holds(bot)) return 0;")
    // RC173 migration: or a general bot's own moves (07 = AllNonPit) (was: "...PitTrailDriver.LinksBound(bot)) return 0;")
    Check(visible.Contains("if (!TestBotTargets.Holds(bot) && !global::BotTraversal.CoreV2.Follow.PitTrailDriver.LinksBound(bot))") &&
          visible.Contains("if (!GeneralBots.Holds(bot)) return 0;"), "a test bot sees the Walk links only inside its own F12 target run");
    string holds = Body(targets, "internal static bool Holds(BotOwner bot)");
    Check(holds.Contains("if (id == issuingId) return true;") && holds.Contains("if (!GuardsRun(id)) return false;") && holds.Contains("if (kv.Key == id) return false;"),
        "the run holds the links while issued, while running (not ORBIT) and not once it was ended");
    string issue = Body(targets, "private static string Issue(BotOwner bot, Vector3 target, TestTargetMode mode, out string pathStatus, out int areas, bool force = false, bool plain = false)");   // RC169c migration: force (re-path) parameter; RC172a migration: plain (staging route on the plain NavMesh) parameter
    Check(Regex.IsMatch(issue, @"issuingId = bot\?\.ProfileId;[\s\S]*VisibleAreas[\s\S]*finally \{ issuingId = outer; \}"),
        "the first issue of a new target already sees the links (the run is created after it)");
    string tick = Body(targets, "internal static void Tick(float now)");
    Check(tick.IndexOf("PendingEnds") >= 0 && tick.IndexOf("PendingEnds") < tick.IndexOf("foreach (var kv in Runs)"),
        "ended runs are finished at the start of the next tick, never inside the run loop");
    // RC198 migration: the deferred targets are forgotten in the same reset (was: "Runs.Clear(); PendingEnds.Clear(); issuingId = null;")
    Check(targets.Contains("Runs.Clear(); PendingEnds.Clear(); Deferred.Clear(); TargetsDeferred = 0; DeferredSent = 0; issuingId = null;"), "a raid reset forgets ended runs");

    // one agent ends alone
    string endFor = Body(host, "internal static void EndFor(BotOwner bot, string reason)");
    Check(endFor.Contains("if (ticking) { PendingEnds.Add("), "a leak found inside an agent's own call waits for the tick");
    string end = Body(host, "private static void End(string id, string reason, float now)");
    Check(end.Contains("(a.FinishOnly || a.HoldsBody)") && end.Contains("a.BeginFinish(reason, now); return;") && end.Contains("Agents.Remove(id);"),
        "an agent in a corridor finishes it first; an idle one is removed at once");
    Check(Body(host, "private static void TickAgents(float now, bool live)").Contains("foreach (var kv in PendingEnds) End(kv.Key, kv.Value, now); PendingEnds.Clear();"),
        "pending ends run after the agent loop");
}

// ---------- RC168f: frozen after a downhill crossing; the target key reports the route (raid 20261112-220104 bigmap) ----------
{
    // After #154 downhill (crossed, relinked) the body never moved again: the same position to 1 cm for 60 s, every
    // new target PathComplete, the mover "moving", no resend. The test runs now detect this and unstick.
    string targets = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "TestTools", "TestBotTargets.cs"));
    string tools = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "TestTools", "TestToolsHost.cs"));
    // RC179 migration (retirement item 5): the five BotMover patches are Core v2's MoverPullBackGuard
    // (was: Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "Core", "FollowerTraversalTestPatch.cs"))
    string patch = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Agent", "MoverPullBackGuard.cs"));
    string host = File.ReadAllText(Path.Combine(agentDir, "AgentHost.cs"));
    string levels = File.ReadAllText(Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src", "CoreV2", "Diagnostics", "DiagnosticLevels.cs"));

    string Body(string src, string signature)
    {
        int at = src.IndexOf(signature, StringComparison.Ordinal);
        if (at < 0) throw new Exception("FAIL method not found: " + signature);
        int open = src.IndexOf('{', at), depth = 0;
        for (int k = open; k < src.Length; k++)
        {
            if (src[k] == '{') depth++;
            else if (src[k] == '}' && --depth == 0) return src.Substring(at, k - at + 1);
        }
        throw new Exception("FAIL unbalanced: " + signature);
    }

    // stuck watch
    Check(BotTraversal.CoreV2.TestTools.TestBotTargets.StuckMoveMetres <= 0.5f && BotTraversal.CoreV2.TestTools.TestBotTargets.StuckSeconds >= 2f &&
          BotTraversal.CoreV2.TestTools.TestBotTargets.StuckSeconds <= 5f && BotTraversal.CoreV2.TestTools.TestBotTargets.UnsticksPerRun <= 5,
        "a run still for 2-5 s (under 0.5 m) is stuck; few unsticks per run");
    string watch = Body(targets, "private static void WatchStuck(Run r, Vector3 p, float now)");
    Check(watch.Contains("AgentHost.HoldsBody(r.Bot)") && watch.Contains("r.StillAnchor = p; r.StillSince = now; r.UnstickStage = 0;"),
        "a body the agent holds, or one that moved, is never stuck");
    Check(watch.Contains("r.Unsticks >= UnsticksPerRun || still < StuckSeconds * (r.UnstickStage + 1)") && watch.Contains("Math.Min(r.UnstickStage + 1, 2)"),
        "stage 1 at 1x, stage 2 at 2x the stuck time, capped per run");
    Check(Regex.IsMatch(watch, @"stage == 2 && TeleportPoint\(r, p, out Vector3 point\)[\s\S]*Mover\.Teleport\(point\)[\s\S]*BotMoverAdapter\.Relink\(r\.Bot, out _\)[\s\S]*Issue\(r\.Bot, r\.Target, r\.Mode"),
        "stage 2 teleports along the path; every stage re-anchors BotMover and issues the target again");
    Check(watch.Contains("\"test.stuck\"") && watch.Contains("probe"), "every unstick is logged as test.stuck with the probe");
    Check(Body(targets, "internal static void Tick(float now)").Contains("if (r.Mode != TestTargetMode.Orbit) WatchStuck(r, p, now);"),
        "the watch runs for every non-ORBIT run after the arrival check");
    string tp = Body(targets, "private static bool TeleportPoint(Run r, Vector3 p, out Vector3 point)");
    Check(tp.Contains("Math.Min(1.5f, dir.magnitude)") && tp.Contains("NavMesh.SamplePosition(probe, out NavMeshHit hit, 1f,") && tp.Contains("< 0.5f) return false;"),
        "the teleport goes at most 1.5 m, onto the NavMesh, and only if it really moves the bot");
    string probe = Body(targets, "private static object Probe(Run r, Vector3 p)");
    foreach (string f in new[] { "LinkState(b)", "OwnsMover(m)", "ShouldSkipManualFixedUpdate(m)", "MotionDriver.IsLeased(b)", "AgentHost.StateOf(b)", "navLinks", "IsGrounded", "Physics.Raycast" })
        Check(probe.Contains(f), "test.stuck probe records " + f);

    // SetPlayerToNavMesh results
    // RC179 migration: the postfix is MoverPullBackGuard.NavMeshPostfix (was: PatchPostfix(BotMover __instance, Vector3 __state, EBotLinkResult __result))
    Check(Regex.IsMatch(patch, @"NavMeshPostfix\(BotMover __instance, Vector3 __state, EBotLinkResult __result\)[\s\S]{0,400}TestBotTargets\.NoteNavLink\(__instance, __result\); \} catch \{ \}"),
        "the SetPlayerToNavMesh postfix counts the result for test runs (never throws)");
    string note = Body(targets, "internal static void NoteNavLink(BotMover mover, EBotLinkResult result)");
    Check(note.Contains("if (Runs.Count == 0 || mover == null) return;") && note.Contains("EBotLinkResult.superFail"), "no cost without test runs; superFail counted apart");
    Check(targets.Contains("navLinkFails = new { fail = r.NavFailTotal, superFail = r.NavSuperFailTotal }") && targets.Contains("unsticks = r.Unsticks"),
        "test.result records unsticks and BotMover link failures");
    Check(levels.Contains("\"test.stuck\""), "test.stuck is a summary event");
    Check(host.Contains("internal static bool HoldsBody(BotOwner bot)") && host.Contains("internal static string StateOf(BotOwner bot)"), "agent helpers for the watch");

    // num8 reports the route (num5 merged into it)
    string key = Body(tools, "private static void OnTargetKey(GameWorld world)");
    Check(key.Contains("RouteText(firstSent)") && key.Contains("Options.TargetMode.Value != TestTargetMode.Orbit"),
        "the target key reports the Walk links on the route of the first bot sent");
    string text = Body(tools, "internal static string RouteText(BotOwner bot)");
    // Pin migrated in RC169: the route also lists Drop links, so the text no longer says "Walk".
    Check(text.Contains("LinksOffReason()") && text.Contains("\"route: no link\"") && text.Contains("TestBotTargets.RouteLinks(bot, RouteScratch)"),
        "route text: the links in order, none, or why links are off");
    Check(Body(tools, "private static void OnLinkKey(GameWorld world)").Contains("string off = LinksOffReason();"), "the hint key and the target key share the off reason");
    Check(targets.Contains("routeLinks = route"), "test.target records the route's links");
}

Console.WriteLine("RC168 agent: " + checks.Count + " checks");
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    passed = true, checks = checks.Count, cases = checks, physicsSimulated = false,
    scope = "RC168 Core v2 agent: state machine and budgets, Walk executor rules, resume order, failure ladder, core selection, one zero-input writer"
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC168 agent checks");
