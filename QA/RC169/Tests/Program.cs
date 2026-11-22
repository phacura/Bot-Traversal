using System.Text.Json;
using System.Text.RegularExpressions;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.TestTools;

// RC169: failure arbiter (pure ladder, tickets, episodes), portal admission with 2-6 simulated bots, wait spots,
// the Drop executor rules, Queue / Approach / Recover in the state machine, the forced-failure test tool, static pins.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }
const float Eps = 1e-3f;
// hot-loop assertion: throws, never adds to the checks list
void Must(bool ok, Func<string> label) { if (!ok) throw new Exception("FAIL " + label()); }

// =====================================================================================================
// 1. Failure ladder: exhaustive, simulated clock
// =====================================================================================================
var noAttemptCauses = Enum.GetValues<FailureCause>().Where(c => FailureLadder.ClassOf(c) == FailureClass.NoAttempt).ToArray();
var attemptedCauses = Enum.GetValues<FailureCause>().Where(c => FailureLadder.ClassOf(c) == FailureClass.Attempted).ToArray();
Check(noAttemptCauses.Length == 6 && attemptedCauses.Length == 5, "causes: 6 without an attempt, 5 attempted (architecture 5.1)");

var knownReasons = new HashSet<string> { "alreadyRestaged", "noRoomBehindStaging", "entryInvalid", "alreadyRetried", "notTransient", "noPathWithoutEdge",
                                         "rescueNotAllowed", "noRescueCandidate", "noAlternateEdge", "classNotRescuable", "rescueEstimateLow", "settleUnreachable" };
int sequences = 0, finals = 0, resolvedRuns = 0, immediateEnds = 0, deadlineEnds = 0;
float worst = 0f;
string worstPath = "";

// One run of the ladder through the arbiter with a simulated clock.
// stepOutcome(k, step) -> (ok, durationFraction): fraction 1 = the step used its whole budget, 0 = it failed at once.
(bool definite, float seconds, string path, bool final) RunLadder(FailureReport report, FailureLadder.Input pre, Func<int, RecoveryStep, (bool ok, float fraction)> stepOutcome)
{
    FailureArbiter.Reset();
    var goal = new V3(0, 0, 0);
    RecoveryTicket t = FailureArbiter.Report("bot", report, pre, goal);
    float now = report.At;
    string path = "";
    for (int k = 0; k < 20; k++)
    {
        if (!t.Valid) return (true, now - report.At, path, false);                       // resolved (a step succeeded)
        path += (path.Length > 0 ? ">" : "") + t.Step;
        Must(t.FinalDeadline - report.At == FailureLadder.GuaranteeSeconds, () => "ticket deadline is the failure + 8 s");
        Must(t.StepDeadline <= t.FinalDeadline + Eps, () => "a step budget never runs past the final deadline (" + path + ")");
        if (t.SkippedBecause != null)
            foreach (string part in t.SkippedBecause.Split(','))
            {
                string[] kv = part.Split(':');
                bool known = part == "deadline" || kv.Length == 2 && (knownReasons.Contains(kv[1]) || kv[1] == "failed");
                Must(known, () => "every skipped step names its precondition: " + part);
            }
        if (t.Final) return (true, now - report.At, path, true);                           // teleport / release: a result by itself
        var (ok, fraction) = stepOutcome(k, t.Step);
        float budget = t.StepDeadline - now;
        now += FailureLadder.IsImmediate(t.Step) ? 0f : budget * fraction;
        if (FailureLadder.IsImmediate(t.Step) && ok) return (true, now - report.At, path, false); // route around / detour applied
        t = FailureArbiter.Advance("bot", t, ok, pre, goal, now);
    }
    return (false, now - report.At, path, false);
}

{
    var sides = Enum.GetValues<BodySide>();
    var classes = new[] { EdgeClass.Walk, EdgeClass.Drop };
    // outcome policies: every step fails using its full budget / fails at once / fails half-way; or the k-th step succeeds
    var policies = new List<(string name, Func<int, RecoveryStep, (bool, float)> f)>
    {
        ("allFailFull", (k, s) => (false, 1f)),
        ("allFailAtOnce", (k, s) => (false, 0f)),
        ("allFailHalf", (k, s) => (false, 0.5f)),
        ("firstSucceeds", (k, s) => (k == 0, k == 0 ? 0.3f : 1f)),
        ("secondSucceeds", (k, s) => (k == 1, k == 1 ? 0.6f : 1f)),
        ("thirdSucceeds", (k, s) => (k == 2, k == 2 ? 0.9f : 1f)),
    };
    foreach (var cls in new[] { FailureClass.NoAttempt, FailureClass.Attempted })
    foreach (var cause in cls == FailureClass.NoAttempt ? noAttemptCauses : attemptedCauses)
    foreach (var side in cls == FailureClass.NoAttempt ? new[] { BodySide.EntrySide } : sides)
    foreach (var ec in classes)
    for (int mask = 0; mask < (1 << 10); mask++)
    foreach (var (pname, policy) in policies)
    {
        bool B(int bit) => (mask & (1 << bit)) != 0;
        var pre = new FailureLadder.Input
        {
            HasRoomToRestage = B(0), EntryStillValid = B(1), PathExistsWithoutEdge = B(2), HasAlternateTemplate = B(3),
            CauseIsTransient = B(4), SettleReachableOnNavMesh = B(5), IsFollower = B(6), MayTeleport = B(7), BodyOffNavMesh = B(8),
            RescueAllowed = B(9), HasRescueCandidate = false, RescueSuccessEstimate = 0f, EdgeClass = ec
        };
        var report = new FailureReport { Class = cls, Cause = cause, EdgeId = 7, Side = side, At = 100f };
        var (definite, seconds, path, final) = RunLadder(report, pre, policy);
        sequences++;
        Must(definite, () => "every ladder ends in a definite result: " + cls + "/" + cause + "/" + side + "/" + ec + "/" + mask + "/" + pname + " -> " + path);
        if (seconds > FailureLadder.GuaranteeSeconds + Eps)
            Must(false, () => "definite result within 8 s: " + cls + "/" + cause + "/" + side + "/" + mask + "/" + pname + " took " + seconds + " s (" + path + ")");
        if (seconds > worst) { worst = seconds; worstPath = cls + "/" + side + ": " + path; }
        if (final) finals++; else if (path.EndsWith("RouteAround") || path.EndsWith("ReturnAndRouteAround")) immediateEnds++; else resolvedRuns++;
        if (Math.Abs(seconds - FailureLadder.GuaranteeSeconds) < Eps) deadlineEnds++;
        // the rescue search is not part of RC169: never chosen
        Must(!path.Contains("RescueSearch") && !path.Contains("ZeroShotRescue"), () => "no rescue step without a rescue candidate (RC169)");
        // the last step is the one the bot may take
        if (final)
        {
            var expected = FailureLadder.LastStep(pre.IsFollower, pre.MayTeleport, pre.BodyOffNavMesh);
            Must(path.EndsWith(expected.ToString()), () => "the final step is " + expected + " for follower=" + pre.IsFollower + " mayTeleport=" + pre.MayTeleport + " off=" + pre.BodyOffNavMesh);
        }
        // a step is never used twice in one ladder
        var used = path.Split('>');
        Must(used.Distinct().Count() == used.Length, () => "no step repeats within one failure (" + path + ")");
    }
    Check(sequences == (6 * 1 + 5 * 3) * 2 * 1024 * policies.Count, "exhaustive: " + sequences + " failure sequences simulated (11 causes x body sides x Walk/Drop x 1024 precondition sets x 6 outcome policies)");
    Check(true, "every one of them reached a definite result, named every skipped step, never repeated a step, never chose a rescue, ended with the bot's own last step");
    Check(worst <= FailureLadder.GuaranteeSeconds + Eps, "worst case " + Math.Round(worst, 3) + " s (" + worstPath + ") within the 8 s guarantee");
    Check(finals > 0 && resolvedRuns > 0 && immediateEnds > 0, "the simulation covers final steps (" + finals + "), resolved steps (" + resolvedRuns + ") and route-arounds (" + immediateEnds + ")");
}

// Hand-picked ladders (architecture 5.1 order)
{
    FailureLadder.Input All() => new FailureLadder.Input
    {
        HasRoomToRestage = true, EntryStillValid = true, PathExistsWithoutEdge = true, HasAlternateTemplate = true, CauseIsTransient = true,
        SettleReachableOnNavMesh = true, EdgeClass = EdgeClass.Walk, Now = 0f, FinalDeadline = 8f
    };
    FailureLadder.Decision N(FailureLadder.Input i) => FailureLadder.Next(i);
    var i = All(); i.Failure = new FailureReport { Class = FailureClass.NoAttempt, Cause = FailureCause.ApproachStalled };
    Check(N(i).Step == RecoveryStep.Restage && N(i).BudgetSeconds == 2f, "no attempt: Restage first (2 s)");
    i.Previous = RecoveryStep.Restage; i.Now = 2f;
    Check(N(i).Step == RecoveryStep.RetrySame && N(i).BudgetSeconds == 3f, "no attempt: then RetrySame (3 s)");
    i.Previous = RecoveryStep.RetrySame; i.Now = 5f;
    Check(N(i).Step == RecoveryStep.RouteAround && N(i).BudgetSeconds == 0f && FailureLadder.CooldownSeconds(RecoveryStep.RouteAround) == 30f,
        "no attempt: then RouteAround (immediate, 30 s cooldown)");
    i.Previous = RecoveryStep.RouteAround;
    Check(N(i).Final && N(i).Step == RecoveryStep.ReleaseUnreachable && N(i).SkippedBecause.Contains("RescueSearch:rescueNotAllowed"),
        "no attempt: rescue search skipped (named), then release unreachable");
    i = All(); i.Failure = new FailureReport { Class = FailureClass.NoAttempt }; i.HasRoomToRestage = false;
    Check(N(i).Step == RecoveryStep.RetrySame && N(i).SkippedBecause == "Restage:noRoomBehindStaging", "no room behind the staging point: Restage skipped and named");
    i.EntryStillValid = false;
    Check(N(i).Step == RecoveryStep.RouteAround && N(i).SkippedBecause == "Restage:noRoomBehindStaging,RetrySame:entryInvalid", "an invalid entry skips both retries");
    i.PathExistsWithoutEdge = false;
    Check(N(i).Final && N(i).Step == RecoveryStep.ReleaseUnreachable, "no way around: released as unreachable");
    i.IsFollower = true;
    Check(N(i).Step == RecoveryStep.Teleport && FailureLadder.CooldownSeconds(RecoveryStep.ReleaseUnreachable) == 120f, "a PIT follower is teleported instead (Recovery); release cooldown 120 s");
    i.IsFollower = false; i.MayTeleport = true;
    Check(N(i).Step == RecoveryStep.ReleaseUnreachable, "a test bot on the NavMesh is released, not teleported");
    i.BodyOffNavMesh = true;
    Check(N(i).Step == RecoveryStep.Teleport, "a test bot stranded off the NavMesh is put back (teleport, assisted)");

    i = All(); i.Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.FellShort, Side = BodySide.ExitSide };
    Check(N(i).Step == RecoveryStep.TreatAsPartial && N(i).BudgetSeconds == 1.5f, "attempted, exit side: treat as partial (1.5 s)");
    i.SettleReachableOnNavMesh = false;
    Check(N(i).Step == RecoveryStep.UnstickToNearestEnd && N(i).SkippedBecause == "TreatAsPartial:settleUnreachable", "exit side but settle unreachable: unstick to the nearer end");
    i.Previous = RecoveryStep.UnstickToNearestEnd; i.Now = 2f;
    Check(N(i).Final && N(i).SkippedBecause == "UnstickToNearestEnd:failed", "an unstick that fails goes straight to the last step");
    i = All(); i.Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.OffCourse, Side = BodySide.Middle };
    Check(N(i).Step == RecoveryStep.UnstickToNearestEnd && N(i).BudgetSeconds == 2f, "attempted, middle: unstick to the nearer end (2 s)");
    i = All(); i.Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.EngineRejected, Side = BodySide.EntrySide };
    Check(N(i).Step == RecoveryStep.RetryTransient, "attempted, entry side, transient cause: retry once");
    i.CauseIsTransient = false;
    Check(N(i).Step == RecoveryStep.AlternateTemplate && N(i).SkippedBecause == "RetryTransient:notTransient", "not transient: alternate edge");
    i.HasAlternateTemplate = false;
    Check(N(i).Step == RecoveryStep.ReturnAndRouteAround && N(i).SkippedBecause.Contains("ZeroShotRescue:rescueNotAllowed") && FailureLadder.CooldownSeconds(RecoveryStep.ReturnAndRouteAround) == 120f,
        "no alternate: zero-shot rescue skipped (named), return and route around (120 s cooldown)");
    i = All(); i.Failure = new FailureReport { Class = FailureClass.Attempted, Side = BodySide.EntrySide }; i.Now = 8f;
    Check(N(i).Final && N(i).SkippedBecause == "deadline", "at the final deadline the last step is chosen at once");
    i.Now = 7.2f;
    Check(N(i).BudgetSeconds <= 0.8f + Eps, "a step budget is cut to the time left (0.8 s)");
    i = All(); i.Failure = new FailureReport { Class = FailureClass.Attempted }; i.Previous = RecoveryStep.RetryTransient; i.PreviousSucceeded = true;
    Check(N(i).Resolved && N(i).Step == RecoveryStep.None, "a step that succeeded closes the ticket");
    i.PreviousSucceeded = false; i.Previous = RecoveryStep.Teleport;
    Check(N(i).Resolved, "a last step is a result by itself");
    i = All(); i.Failure = new FailureReport { Class = FailureClass.Attempted, Side = BodySide.EntrySide }; i.RescueAllowed = true; i.HasRescueCandidate = true;
    i.CauseIsTransient = false; i.HasAlternateTemplate = false; i.RescueSuccessEstimate = 0.5f;
    Check(N(i).SkippedBecause.Contains("ZeroShotRescue:rescueEstimateLow"), "a rescue under 60 % estimate is skipped");
    i.EdgeClass = EdgeClass.Drop; i.RescueSuccessEstimate = 0.9f;
    Check(N(i).SkippedBecause.Contains("ZeroShotRescue:classNotRescuable"), "a Drop is never rescued zero-shot");
    i.EdgeClass = EdgeClass.Walk;
    Check(N(i).Step == RecoveryStep.ZeroShotRescue, "a likely Walk rescue is tried when a candidate exists");
}

// Body side, cause names, transient causes
{
    Check(FailureLadder.SideOf(EdgeClass.Walk, 0.1f, false, false) == BodySide.EntrySide && FailureLadder.SideOf(EdgeClass.Walk, 0.5f, false, false) == BodySide.Middle &&
          FailureLadder.SideOf(EdgeClass.Walk, 0.9f, false, false) == BodySide.ExitSide && FailureLadder.SideOf(EdgeClass.Walk, float.NaN, false, false) == BodySide.EntrySide,
        "Walk side: <= 15 % entry, >= 85 % exit, middle between");
    Check(FailureLadder.SideOf(EdgeClass.Drop, 0.1f, false, false) == BodySide.EntrySide && FailureLadder.SideOf(EdgeClass.Drop, 0.2f, true, false) == BodySide.ExitSide &&
          FailureLadder.SideOf(EdgeClass.Drop, 0.9f, false, true) == BodySide.Middle, "Drop side: not descended = entry, descended = exit, airborne = middle");
    var map = new Dictionary<string, FailureCause>
    {
        ["approachTimeout"] = FailureCause.ApproachStalled, ["approachStalled"] = FailureCause.ApproachStalled, ["queueTimeout"] = FailureCause.QueueTimeout,
        ["queueStalled"] = FailureCause.QueueTimeout, ["entryInvalid"] = FailureCause.EntryInvalid, ["leaseRefused"] = FailureCause.EntryInvalid,
        ["bodyBlocked"] = FailureCause.BodyBlocked, ["motionRejected"] = FailureCause.EngineRejected, ["lateralDrift"] = FailureCause.OffCourse,
        ["fellBelowCorridor"] = FailureCause.LandingInvalid, ["landingInvalid"] = FailureCause.LandingInvalid, ["airborneTimeout"] = FailureCause.LandingInvalid,
        ["fellShort"] = FailureCause.FellShort, ["noProgress"] = FailureCause.ExecuteStalled, ["executeTimeout"] = FailureCause.ExecuteStalled,
        ["executorFailed"] = FailureCause.ExecuteStalled, ["forced:OffCourse"] = FailureCause.OffCourse, ["forced:QueueTimeout"] = FailureCause.QueueTimeout,
    };
    foreach (var kv in map) Check(FailureLadder.CauseOf(kv.Key) == kv.Value, "cause: " + kv.Key + " -> " + kv.Value);
    Check(FailureLadder.CauseOf(null) == FailureCause.ExecuteStalled && FailureLadder.CauseOf("forced:Nonsense") == FailureCause.ExecuteStalled, "unknown names are an execute stall");
    Check(FailureLadder.ClassOf(FailureLadder.CauseOf("queueStalled")) == FailureClass.NoAttempt && FailureLadder.ClassOf(FailureLadder.CauseOf("noProgress")) == FailureClass.Attempted,
        "a stalled queue is a failure without an attempt; an execute stall is attempted");
    Check(FailureLadder.IsTransient(FailureCause.BodyBlocked, false) && FailureLadder.IsTransient(FailureCause.EngineRejected, false) &&
          FailureLadder.IsTransient(FailureCause.ExecuteStalled, true) && !FailureLadder.IsTransient(FailureCause.ExecuteStalled, false) &&
          !FailureLadder.IsTransient(FailureCause.LandingInvalid, true), "transient: blocked, engine refused, or a stall behind a body");
}

// =====================================================================================================
// 2. Arbiter tickets: generations, episodes, staleness
// =====================================================================================================
{
    FailureArbiter.Reset();
    var pre = new FailureLadder.Input { HasRoomToRestage = true, EntryStillValid = true, PathExistsWithoutEdge = true, EdgeClass = EdgeClass.Walk };
    var goal = new V3(10, 0, 0);
    var r1 = new FailureReport { Class = FailureClass.NoAttempt, Cause = FailureCause.ApproachStalled, EdgeId = 3, At = 50f };
    var t1 = FailureArbiter.Report("a", r1, pre, goal);
    Check(t1.Valid && t1.Step == RecoveryStep.Restage && FailureArbiter.IsCurrent("a", t1), "first failure: a Restage ticket");
    var t2 = FailureArbiter.Advance("a", t1, true, pre, goal, 51f);
    Check(!t2.Valid && t2.Step == RecoveryStep.None && !FailureArbiter.TryGet("a", out _), "a step that worked closes the ticket");
    var r2 = r1; r2.At = 60f;
    var t3 = FailureArbiter.Report("a", r2, pre, goal);
    Check(t3.Step == RecoveryStep.RetrySame, "a second failure on the same edge within 20 s continues the ladder (no second Restage)");
    Check(FailureArbiter.StepsOf("a") == "Restage>RetrySame", "the episode keeps the ladder path");
    var t3b = FailureArbiter.Advance("a", t3, true, pre, goal, 61f);
    var r3 = r1; r3.At = 70f;
    var t4 = FailureArbiter.Report("a", r3, pre, goal);
    Check(t4.Step == RecoveryStep.RouteAround, "the third failure routes around (repeated failures cannot loop)");
    var r4 = r1; r4.At = 71f;
    var t5 = FailureArbiter.Report("a", r4, pre, goal);
    Check(t5.Final, "a fourth failure in the same episode ends with the last step");
    Check(!FailureArbiter.IsCurrent("a", t4) && FailureArbiter.IsCurrent("a", t5) && t5.Generation > t4.Generation, "a new ticket voids the old one (generation)");
    Check(!FailureArbiter.Advance("a", t4, false, pre, goal, 72f).Valid, "an outcome for a voided ticket is ignored");
    var far = r1; far.At = 71f + FailureArbiter.EpisodeSeconds + 0.1f;
    Check(FailureArbiter.Report("a", far, pre, goal).Step == RecoveryStep.Restage, "after 20 s quiet the ladder starts fresh");
    var other = r1; other.EdgeId = 4; other.At = far.At + 1f;
    Check(FailureArbiter.Report("a", other, pre, goal).Step == RecoveryStep.Restage, "a failure on another edge starts its own ladder");
    FailureArbiter.EndEpisode("a");
    Check(FailureArbiter.StepsOf("a") == "" && !FailureArbiter.TryGet("a", out _), "crossing the edge ends the episode");

    // class change inside one episode
    FailureArbiter.Reset();
    var na = new FailureReport { Class = FailureClass.NoAttempt, EdgeId = 9, At = 0f };
    var tA = FailureArbiter.Report("b", na, pre, goal);
    FailureArbiter.Advance("b", tA, true, pre, goal, 1f);
    var at = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.ExecuteStalled, Side = BodySide.EntrySide, EdgeId = 9, At = 3f };
    var preAt = pre; preAt.CauseIsTransient = true;
    var tB = FailureArbiter.Report("b", at, preAt, goal);
    Check(tB.Step == RecoveryStep.RetryTransient, "an attempted failure after a no-attempt step starts the attempted ladder");
    FailureArbiter.Advance("b", tB, true, preAt, goal, 4f);
    var na2 = na; na2.At = 6f;
    var tC = FailureArbiter.Report("b", na2, pre, goal);
    Check(tC.Step == RecoveryStep.RouteAround && tC.SkippedBecause.Contains("Restage:alreadyRestaged") && tC.SkippedBecause.Contains("RetrySame:alreadyRetried"),
        "steps already used in the episode stay used across classes (named as skipped)");

    // staleness: 5 s or a goal 5 m away
    Check(!TicketPolicy.IsStale(0f, 4.9f, goal, goal) && TicketPolicy.IsStale(0f, 5.1f, goal, goal), "a ticket is valid for 5 s");
    Check(TicketPolicy.IsStale(0f, 1f, goal, new V3(16, 0, 0)) && !TicketPolicy.IsStale(0f, 1f, goal, new V3(14, 0, 0)), "a goal that moved more than 5 m makes the ticket stale");
    Check(!TicketPolicy.IsStale(0f, 1f, new V3(float.NaN, 0, 0), goal), "an unknown goal never makes a ticket stale by distance");
    FailureArbiter.Reset();
    var tS = FailureArbiter.Report("c", new FailureReport { Class = FailureClass.NoAttempt, EdgeId = 1, At = 0f }, pre, goal);
    var same = FailureArbiter.Refresh("c", tS, goal, 1f);
    Check(same.Generation == tS.Generation, "a fresh ticket is not re-issued");
    var re = FailureArbiter.Refresh("c", tS, new V3(30, 0, 0), 1f);
    Check(re.Generation > tS.Generation && re.Step == tS.Step && re.FinalDeadline == tS.FinalDeadline && re.GoalAtIssue.X == 30f && FailureArbiter.StaleReissues == 1,
        "a stale ticket is re-issued from the current goal: same step, same 8 s deadline");
    Check(!FailureArbiter.IsCurrent("c", tS) && FailureArbiter.IsCurrent("c", re), "the re-issued ticket replaces the stale one");
    FailureArbiter.Cancel("c", "test");
    Check(!FailureArbiter.TryGet("c", out _), "cancel removes the ticket");
}

// =====================================================================================================
// 3. Portal admission: 2-6 simulated bots
// =====================================================================================================
{
    // pure rule
    var occ = new List<PortalAdmissionPolicy.Occupant>
    {
        new() { BotId = "x", Zone = PortalZone.Exit, PastSettleMetres = 0.5f, Order = 1 },
        new() { BotId = "y", Zone = PortalZone.Entry, Order = 2 },
        new() { BotId = "z", Zone = PortalZone.Entry, Order = 3 },
    };
    var inp = new PortalAdmissionPolicy.Input { Class = EdgeClass.Drop, Occupants = occ, RequesterId = "y", RequestCrossing = true, BlockingBodyMetres = float.PositiveInfinity };
    Check(PortalAdmissionPolicy.Decide(inp, out int q) == AdmissionResult.WaitForExitClear && q == 0, "the first in line waits while the previous body is under 1 m past the settle point");
    occ[0] = occ[0] with { PastSettleMetres = 1.0f };
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.Granted, "1 m past the settle point clears the link (RC163 rule)");
    inp.RequesterId = "z";
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.WaitForEntryZone && q == 1, "the second in line waits for the entry zone (index 1)");
    inp.RequesterId = "y"; inp.BlockingBodyMetres = 1.0f;
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.WaitBodyBlocked, "a body within 1.2 m in front extends the wait (blocked is not a failure)");
    inp.BlockingBodyMetres = float.PositiveInfinity;
    occ[0] = new() { BotId = "x", Zone = PortalZone.Crossing, AlongCorridor = 2f, Order = 1 };
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.WaitForExitClear, "Drop: never two bots in the crossing at once");
    inp.Class = EdgeClass.Walk; inp.AllowsFollowSpacing = true;
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.Granted, "Walk corridor: the next one may follow 1.5 m behind");
    occ[0] = occ[0] with { AlongCorridor = 1.2f };
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.WaitForExitClear, "Walk corridor: closer than 1.5 m waits");
    inp.RequestCrossing = false;
    Check(PortalAdmissionPolicy.Decide(inp, out q) == AdmissionResult.Granted && q == 0, "entry is granted to the first in line while another crosses");
    Check(PortalAdmissionPolicy.QueueIndex(null, "y") == 0 && PortalAdmissionPolicy.QueueIndex(occ, "nobody") == 0, "queue index of an unknown bot is 0");
    Check(PortalAdmissionPolicy.Cleared(PortalZone.Exit, 1f) && !PortalAdmissionPolicy.Cleared(PortalZone.Exit, 0.99f) && !PortalAdmissionPolicy.Cleared(PortalZone.Crossing, 5f),
        "cleared only in the exit zone, 1 m past the settle point");
}

(int grants, bool fifo, float p90, int maxShared, float minSpacing, bool monotone, float finishedAt) Simulate(int bots, EdgeClass cls, bool follow, float arrivalGap, int seed)
{
    PortalAdmission.Reset();
    const float L = 3f, dt = 0.05f, v = 1.5f;
    const int edge = 42;
    var rng = new Random(seed);
    var state = new int[bots];            // 0 not arrived, 1 waiting, 2 crossing, 3 done
    var along = new float[bots];
    var lastIndex = Enumerable.Repeat(int.MaxValue, bots).ToArray();
    var grantOrder = new List<int>();
    bool monotone = true;
    int maxShared = 0; float minSpacing = float.PositiveInfinity;
    float now = 0f;
    while (now < 120f && state.Any(s => s != 3))
    {
        now += dt;
        var order = Enumerable.Range(0, bots).OrderBy(_ => rng.Next()).ToArray();   // tick order must not matter
        foreach (int b in order)
        {
            string id = "bot" + b;
            if (state[b] == 0 && now >= b * arrivalGap + dt) state[b] = 1;
            if (state[b] == 1)
            {
                var e = PortalAdmission.RequestEntry(edge, id, now, out int idx);
                if (idx > lastIndex[b]) monotone = false;
                lastIndex[b] = idx;
                if (e == AdmissionResult.Granted &&
                    PortalAdmission.RequestCrossing(edge, id, cls, follow, float.PositiveInfinity, now, out idx) == AdmissionResult.Granted)
                { state[b] = 2; along[b] = 0f; grantOrder.Add(b); }
            }
            else if (state[b] == 2)
            {
                along[b] += v * dt;
                PortalAdmission.ReportZone(edge, id, along[b] < L ? PortalZone.Crossing : PortalZone.Exit, along[b] - L, along[b], now);
                if (!PortalAdmission.Holds(edge, id)) state[b] = 3;
            }
        }
        PortalAdmission.Tick(now);
        // invariants: bodies between the staging point and 1 m past the settle point
        var inside = Enumerable.Range(0, bots).Where(b => state[b] == 2 && along[b] < L + PortalAdmissionPolicy.ExitClearanceMetres).ToList();
        var inCorridor = Enumerable.Range(0, bots).Where(b => state[b] == 2 && along[b] < L).Select(b => along[b]).OrderBy(x => x).ToList();
        maxShared = Math.Max(maxShared, follow ? inCorridor.Count : inside.Count);
        for (int k = 1; k < inCorridor.Count; k++) minSpacing = Math.Min(minSpacing, inCorridor[k] - inCorridor[k - 1]);
    }
    bool fifo = grantOrder.SequenceEqual(Enumerable.Range(0, bots));
    return (grantOrder.Count, fifo, PortalAdmission.WaitP90(), maxShared, minSpacing, monotone, now);
}
{
    for (int n = 2; n <= 6; n++)
        for (int seed = 1; seed <= 5; seed++)
        {
            var s = Simulate(n, EdgeClass.Drop, false, 0.1f, seed * 31 + n);
            Check(s.grants == n && s.fifo, n + " bots on a Drop link (seed " + seed + "): every bot crosses, in arrival order");
            Check(s.maxShared == 1, n + " bots on a Drop link (seed " + seed + "): the crossing zone (staging to 1 m past settle) is never shared");
            Check(s.monotone, n + " bots (seed " + seed + "): a place in line never gets worse (no back and forth)");
            Check(PortalAdmission.Dropped == 0 && PortalAdmission.HolderCount(42) == 0, n + " bots (seed " + seed + "): every holder left by clearing the exit, none dropped");
            var w = Simulate(n, EdgeClass.Walk, true, 0.1f, seed * 17 + n);
            Check(w.grants == n && w.fifo && w.monotone, n + " bots on a Walk corridor (seed " + seed + "): every bot crosses in order");
            Check(n == 1 || w.minSpacing >= PortalAdmissionPolicy.CorridorFollowSpacing - 0.1f, n + " bots on a Walk corridor: at least 1.5 m between followers (" + Math.Round(w.minSpacing, 2) + ")");
            Check(w.finishedAt < s.finishedAt, n + " bots: following in a Walk corridor is faster than one at a time");
        }
    // acceptance shape: four bots arriving one after another (3 s apart) wait p90 <= 3 s
    var seq = Simulate(4, EdgeClass.Drop, false, 3f, 7);
    Check(seq.fifo && seq.p90 <= 3f, "4 bots in sequence on a Drop: wait p90 " + Math.Round(seq.p90, 2) + " s <= 3 s");
    var close = Simulate(4, EdgeClass.Drop, false, 2f, 7);
    Check(close.fifo && close.p90 > 0.3f && close.p90 <= 3f, "4 bots 2 s apart on a Drop (each crossing ~2.7 s): they do wait, p90 " + Math.Round(close.p90, 2) + " s <= 3 s");
    // RC169b: the handoff gap (link freed -> next waiting bot granted) is the admission's own delay
    Check(PortalAdmission.GapSeconds.Count >= 2 && PortalAdmission.GapP90() <= 0.1f,
        "RC169b: 4 bots 2 s apart on a Drop: handoff gap p90 " + Math.Round(PortalAdmission.GapP90(), 2) + " s (" + PortalAdmission.GapSeconds.Count + " samples) <= 0.1 s");
    Simulate(6, EdgeClass.Drop, false, 0.1f, 3);
    Check(PortalAdmission.GapSeconds.Count == 5 && PortalAdmission.GapP90() <= 0.1f, "RC169b: 6 bots at once on a Drop: 5 handoffs, gap p90 " + Math.Round(PortalAdmission.GapP90(), 2) + " s");
    var seqWalk = Simulate(4, EdgeClass.Walk, true, 3f, 7);
    Check(seqWalk.fifo && seqWalk.p90 <= 3f, "4 bots in sequence in a Walk corridor: wait p90 " + Math.Round(seqWalk.p90, 2) + " s <= 3 s");
    // stale holders
    PortalAdmission.Reset();
    PortalAdmission.RequestEntry(5, "gone", 0f, out _);
    PortalAdmission.RequestEntry(5, "next", 0.1f, out int idxNext);
    Check(idxNext == 1, "the second bot is index 1");
    PortalAdmission.RequestEntry(5, "next", 1.0f, out _);
    PortalAdmission.Tick(1.95f); PortalAdmission.RequestEntry(5, "next", 1.95f, out idxNext);
    Check(PortalAdmission.Holds(5, "gone") && idxNext == 1, "a holder is kept for 2 s without a report");
    PortalAdmission.Tick(2.2f); PortalAdmission.RequestEntry(5, "next", 2.2f, out idxNext);
    Check(!PortalAdmission.Holds(5, "gone") && idxNext == 0 && PortalAdmission.Dropped == 1, "a holder silent for 2 s is dropped; the next one moves up");
    PortalAdmission.LeaveAll("next");
    Check(PortalAdmission.HolderCount(5) == 0, "LeaveAll empties the line");
    PortalAdmission.RequestCrossing(6, "w", EdgeClass.Drop, false, float.PositiveInfinity, 0f, out _);
    PortalAdmission.RequestCrossing(6, "w", EdgeClass.Drop, false, float.PositiveInfinity, 0.5f, out _);
    Check(PortalAdmission.Granted == 1 && PortalAdmission.WaitSeconds.Count == 1, "a crossing is granted (and its wait sampled) once");
}

// =====================================================================================================
// 4. Wait spots
// =====================================================================================================
{
    var staging = new V3(0, 0, 0); var settle = new V3(0, -2, 3); var axis = new V3(0, 0, 1);
    for (int k = 0; k < 6; k++)
    {
        V3 s = WaitSpotPolicy.Spot(staging, axis, k);
        float back = -s.Z, side = s.X;
        Check(Math.Abs(back - (1.2f + k)) < Eps && Math.Abs(Math.Abs(side) - 0.45f) < Eps, "wait spot " + k + ": " + (1.2f + k) + " m behind the staging point, 0.45 m to the side");
        Check(!WaitSpotPolicy.InsideLane(s, staging, settle), "wait spot " + k + " is outside the link lane");
        if (k > 0)
        {
            V3 p = WaitSpotPolicy.Spot(staging, axis, k - 1);
            Check(Math.Sign(p.X) != Math.Sign(s.X), "neighbouring wait spots alternate sides");
            Check(Math.Sqrt((s.X - p.X) * (s.X - p.X) + (s.Z - p.Z) * (s.Z - p.Z)) >= 1.0, "neighbouring wait spots are at least 1 m apart");
        }
    }
    Check(WaitSpotPolicy.Spot(staging, axis, -3).Z == WaitSpotPolicy.Spot(staging, axis, 0).Z, "a negative index is the first spot");
    Check(WaitSpotPolicy.InsideLane(new V3(0.3f, 0, 1.5f), staging, settle) && WaitSpotPolicy.InsideLane(new V3(0, -2, 3.9f), staging, settle) &&
          !WaitSpotPolicy.InsideLane(new V3(0, -2, 4.1f), staging, settle) && !WaitSpotPolicy.InsideLane(new V3(1.0f, 0, 1.5f), staging, settle),
        "lane: staging to 1 m past settle, 0.8 m to each side");
    Check(!WaitSpotPolicy.InsideLane(new V3(0, 6, 1.5f), staging, settle), "a point on another floor is not in the lane");
    var diag = WaitSpotPolicy.Spot(new V3(5, 1, 5), new V3(3, 0, 4), 0);
    Check(Math.Abs(Math.Sqrt((diag.X - 5) * (diag.X - 5) + (diag.Z - 5) * (diag.Z - 5)) - Math.Sqrt(1.2 * 1.2 + 0.45 * 0.45)) < 1e-3 && diag.Y == 1f,
        "wait spots follow any axis and keep the staging height");
}

// =====================================================================================================
// 5. Drop executor rules (simulated falls)
// =====================================================================================================
(string? failure, ExecutorStatus status, float t, bool bounceSeen) Fall(float dropH, float length, float speed, float lateral, float ledgeY = float.NaN,
    bool blocked = false, float stopAt = float.NaN, float bounceAt = float.NaN, bool neverLands = false)
{
    var s = DropPolicy.Begin(0f, 0f, 0f);
    float t = 0f, x = 0f, y = 0f, vy = 0f, settleY = -dropH;
    bool bounceSeen = false;
    const float dt = 0.02f, edgeAt = 0.4f;
    while (t < 30f)
    {
        t += dt;
        if (float.IsNaN(stopAt) || x < stopAt) x += speed * dt;
        float floor = x < edgeAt ? 0f : (float.IsNaN(ledgeY) ? settleY : ledgeY);
        bool grounded;
        if (neverLands || y > floor + 1e-4f)
        {
            vy -= 9.81f * dt; y += vy * dt; grounded = false;
            if (!neverLands && y <= floor) { y = floor; vy = 0f; grounded = true; }
        }
        else { y = floor; vy = 0f; grounded = true; }
        bool reportGrounded = grounded;
        float reportVy = vy;
        if (!float.IsNaN(bounceAt) && Math.Abs(t - bounceAt) < dt / 2) { reportGrounded = true; reportVy = -4f; bounceSeen = true; }   // a one-frame "grounded" mid-fall
        var r = DropPolicy.Step(ref s, new DropPolicy.Input
        {
            Now = t, Along = x, Lateral = lateral, Length = length, BodyY = y, StagingY = 0f, SettleY = settleY,
            Grounded = reportGrounded, VerticalSpeed = reportVy, BlockedByBody = blocked
        });
        if (r.Status != ExecutorStatus.Running) return (r.Failure, r.Status, t, bounceSeen);
    }
    return ("none", ExecutorStatus.Running, t, bounceSeen);
}
{
    Check(DropPolicy.MinDescentMetres == 0.14f && DropPolicy.MinAirborneSeconds == 0.06f && DropPolicy.LandingStableSeconds == 0.30f &&
          DropPolicy.LandingMaxVerticalSpeed == 0.40f && DropPolicy.NoProgressSeconds == 1.2f && DropPolicy.FarSideRatio == 0.58f,
        "Drop constants are the legacy DropDown values the learning data was recorded with");
    Check(Math.Abs(DropPolicy.LandingLateral(1f) - 1.25f) < Eps && Math.Abs(DropPolicy.LandingLateral(3f) - 2.7f) < Eps, "landing corridor max(1.25, 0.9 x span)");
    Check(DropPolicy.HasDescended(0f, -0.9f, -1.6f) && !DropPolicy.HasDescended(0f, -0.7f, -1.6f) && DropPolicy.HasDescended(0f, -0.14f, -0.1f) && !DropPolicy.HasDescended(0f, -0.13f, -0.1f),
        "descended: half the expected drop, at least 0.14 m");
    Check(DropPolicy.NoProgress(false) == 1.2f && DropPolicy.NoProgress(true) == 3f, "no progress: 1.2 s, 3 s when blocked by a body (RC163)");

    float budget = AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Drop, 1f, 2f, 0f);
    var clean = Fall(1.8f, 2f, 1.5f, 0.1f);
    Check(clean.status == ExecutorStatus.Completed && clean.t < budget, "simulated drop 1.8 m over a 2 m span completes (" + Math.Round(clean.t, 2) + " s) inside the " + budget + " s budget");
    var small = Fall(0.3f, 1.2f, 1.2f, 0f);
    Check(small.status == ExecutorStatus.Completed, "a 0.3 m step down completes");
    var bounce = Fall(3f, 2f, 1.5f, 0f, bounceAt: 0.45f);
    Check(bounce.bounceSeen && bounce.status == ExecutorStatus.Completed && bounce.t > 0.45f + DropPolicy.LandingStableSeconds,
        "a one-frame grounded flag while still falling fast is not a landing");
    var wide = Fall(1.8f, 2f, 1.5f, 2.5f);
    Check(wide.failure == "lateralDrift" || wide.failure == "landingInvalid", "a body far off the axis fails (" + wide.failure + ")");
    var off = Fall(1.8f, 1f, 1.5f, 1.6f);
    Check(off.failure == "landingInvalid", "a landing beyond max(1.25, 0.9 x span) to the side is invalid");
    var ledge = Fall(3f, 2f, 1.5f, 0f, ledgeY: -0.6f, stopAt: 0.9f);
    Check(ledge.failure == "fellShort" && ledge.t < budget + 2f, "stuck on a ledge above the settle point fails as fellShort");
    var never = Fall(0f, 2f, 1.5f, 0f);
    Check(never.failure == "fellShort", "walking past the end without ever dropping is fellShort (the edge is not where the link says)");
    var wall = Fall(1.8f, 2f, 1.5f, 0f, stopAt: 0.2f);
    Check(wall.failure == "noProgress" && wall.t <= 0.2f / 1.5f + 1.2f + 0.1f, "pressed against something before the edge: noProgress after 1.2 s");
    var queued = Fall(1.8f, 2f, 1.5f, 0f, stopAt: 0.2f, blocked: true);
    Check(queued.failure == "noProgress" && queued.t >= 3f && queued.t <= 0.2f / 1.5f + 3f + 0.1f, "behind a body: the wait is extended to 3 s");
    var hang = Fall(1.8f, 2f, 1.5f, 0f, neverLands: true);
    Check(hang.failure == "airborneTimeout" && hang.t <= 3.5f, "airborne for more than 3 s fails (fell through the world)");
    // budgets
    Check(AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Drop, 0.5f, 0.5f, 0f) == 2.5f && AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Drop, 2f, 1f, 0f) == 4f &&
          AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Drop, 1f, 5f, 0f) == 6f && AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Drop, 10f, 1f, 0f) == 12f,
        "budget: Drop Execute = clamp(max(2 x learned, length + 1, 2.5), 2.5, 12)");
    Check(AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1, 4, 0) == 6f, "the Walk Execute budget is unchanged (RC168)");
}

// =====================================================================================================
// 6. State machine: Queue, Approach, Recover
// =====================================================================================================
{
    AgentStateMachine.Input Base(AgentState s, float now = 10f, float entered = 10f) => new AgentStateMachine.Input
    {
        State = s, Now = now, StateEnteredAt = entered, EdgeClass = EdgeClass.Drop, LearnedDuration = 1f, CorridorLength = 2f,
        DistanceAtStateEntry = 6f, DistanceToStaging = 6f, TakeoverRadius = 1.0f, HasCrossing = true, PathStillContainsCrossing = true,
        Grounded = true, GroundedStableFor = 1f
    };
    AgentStateMachine.Decision D(AgentStateMachine.Input i) => AgentStateMachine.Decide(i);
    var i = Base(AgentState.Tracking); i.EntryDenied = true;
    Check(D(i).Next == AgentState.Queue && D(i).Reason == "queued" && !D(i).Failure, "Tracking -> Queue when another bot is ahead in line");
    i = Base(AgentState.Tracking); i.DistanceToStaging = 0.8f; i.CrossingDenied = true;
    Check(D(i).Next == AgentState.Queue && D(i).Reason == "waitForCrossing", "at the takeover a link still crossed sends the bot to Queue, not Execute");
    i = Base(AgentState.Tracking); i.MoverPastStaging = true; i.CrossingDenied = true;
    Check(D(i).Next == AgentState.Queue, "a mover already past the staging point waits too");
    i = Base(AgentState.Tracking); i.DistanceToStaging = 0.8f;
    Check(D(i).Next == AgentState.Execute, "admitted at the takeover: Execute");
    i = Base(AgentState.Queue); i.EntryDenied = true;
    Check(D(i).Next == AgentState.Queue && !D(i).Failure, "Queue waits while the line is ahead");
    i.EntryDenied = false; i.CrossingDenied = false;
    Check(D(i).Next == AgentState.Approach && D(i).Reason == "admitted", "Queue -> Approach once admitted");
    i = Base(AgentState.Queue, now: 10f + 9.9f); i.CrossingDenied = true; i.SinceQueueProgress = 1f;
    Check(D(i).Next == AgentState.Queue, "a line that moves may wait up to 10 s");
    i.Now = 10f + 10.01f;
    Check(D(i).Failure && D(i).FailureReason == "queueTimeout" && D(i).Next == AgentState.Recover, "Queue fails to the arbiter after 10 s");
    i = Base(AgentState.Queue, now: 10f + 6.5f); i.CrossingDenied = true; i.SinceQueueProgress = 6.1f;
    Check(D(i).Failure && D(i).FailureReason == "queueStalled", "a line that has not moved for 6 s goes to the arbiter (route around)");
    i = Base(AgentState.Queue); i.HasCrossing = false; i.EntryDenied = true;
    Check(D(i).Next == AgentState.Idle && !D(i).Failure, "Queue gives the bot back when its path no longer crosses the link");
    i = Base(AgentState.Approach); i.DistanceToStaging = 0.4f; i.CrossingDenied = true;
    Check(D(i).Next == AgentState.Queue && D(i).Reason == "waitForCrossing", "an approach that arrives while the link is crossed waits in Queue");
    i = Base(AgentState.Approach); i.DistanceToStaging = 0.6f; i.ArriveMetres = 0.675f;
    Check(D(i).Next == AgentState.Execute, "a restage arrives within 1.5 x the tolerance");
    i = Base(AgentState.Approach, now: 11f); i.SinceApproachProgress = 0.8f; i.DistanceToStaging = 3f;
    Check(D(i).Failure && D(i).FailureReason == "approachStalled", "no 0.3 m progress for 0.75 s during an approach is a stall");
    i.SinceApproachProgress = 0.7f;
    Check(!D(i).Failure, "an approach still making progress keeps going");
    i = Base(AgentState.Recover); i.RecoverActive = true;
    Check(D(i).Next == AgentState.Recover, "Recover stays while an arbiter step drives the body");
    i.Now = 10f + 8.01f;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "recoverTimeout", "an active Recover never holds the bot past 8 s");
    i = Base(AgentState.Recover);
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "ladderApplied", "Recover without an active step hands back");
    Check(AgentStateMachine.HoldsBody(AgentState.Recover) && !AgentStateMachine.HoldsBody(AgentState.Queue), "Recover holds the body (between the ends); Queue does not");
    i = Base(AgentState.Recover); i.RecoverActive = true; i.Suspend = SuspendReason.Combat;
    Check(D(i).Next == AgentState.Recover, "combat during an unstick waits until the body is out of the corridor");
    i = Base(AgentState.Queue); i.Suspend = SuspendReason.Combat; i.EntryDenied = true;
    Check(D(i).Next == AgentState.Idle && D(i).Reason == "suspended:Combat", "combat while waiting in line gives the bot back at once");
    Check(AgentStateMachine.Budget(AgentState.Queue, EdgeClass.Drop, 1, 2, 0) == 10f && AgentStateMachine.Budget(AgentState.Recover, EdgeClass.Drop, 1, 2, 0) == 8f,
        "budget: Queue 10 s, Recover 8 s");
    // simulated clock: a line that never moves is left within its budget
    foreach (var stalled in new[] { true, false })
    {
        float t = 0f; var q = Base(AgentState.Queue, 0f, 0f); q.CrossingDenied = true;
        AgentState next = AgentState.Queue;
        while (next == AgentState.Queue && t < 100f) { t += 0.05f; q.Now = t; q.SinceQueueProgress = stalled ? t : 0f; next = D(q).Next; }
        Check(next == AgentState.Recover && t <= (stalled ? 6.05f : 10.05f) + Eps, "simulated clock: Queue (" + (stalled ? "stalled" : "moving") + ") is left after " + Math.Round(t, 2) + " s");
    }
}

// =====================================================================================================
// 7. Forced-failure test tool
// =====================================================================================================
{
    TestFailureInjector.Reset();
    var seen = new HashSet<FailureCause>();
    for (int k = 0; k < TestFailureInjector.CycleOrder.Length; k++) seen.Add(TestFailureInjector.Arm(ForcedFailureType.Cycle));
    Check(seen.Count == 8 && seen.Any(c => FailureLadder.ClassOf(c) == FailureClass.NoAttempt) && seen.Any(c => FailureLadder.ClassOf(c) == FailureClass.Attempted),
        "Cycle walks through all 8 forced failures, both classes");
    Check(TestFailureInjector.Pending == 8 && TestFailureInjector.ArmedTotal == 8, "every press arms one failure");
    Check(TestFailureInjector.TryTake(out var first) && first == TestFailureInjector.CycleOrder[0] && TestFailureInjector.Consumed == 1, "armed failures are consumed in order");
    for (int k = 0; k < 30; k++) TestFailureInjector.Arm(ForcedFailureType.OffCourse);
    Check(TestFailureInjector.Pending == 16, "at most 16 failures wait");
    TestFailureInjector.Reset();
    Check(TestFailureInjector.Pending == 0 && !TestFailureInjector.TryTake(out _), "reset clears the armed failures");
    foreach (ForcedFailureType ft in Enum.GetValues<ForcedFailureType>())
        if (ft != ForcedFailureType.Cycle) Check(TestFailureInjector.ToCause(ft).ToString() == ft.ToString(), "forced type " + ft + " is the cause of the same name");
    Check(!TestFailureInjector.ShouldFire(FailureCause.ExecuteStalled, false, 0.3f, 0.1f, false, false, false) &&
          TestFailureInjector.ShouldFire(FailureCause.ExecuteStalled, false, 0.4f, 0.1f, false, false, false), "ExecuteStalled fires 0.4 s into Execute (entry side)");
    Check(!TestFailureInjector.ShouldFire(FailureCause.OffCourse, false, 1f, 0.4f, false, false, false) && TestFailureInjector.ShouldFire(FailureCause.OffCourse, false, 1f, 0.5f, false, false, false) &&
          TestFailureInjector.ShouldFire(FailureCause.OffCourse, true, 1f, 0.1f, true, false, false), "OffCourse fires half-way (Drop: after the descent) - the middle");
    Check(!TestFailureInjector.ShouldFire(FailureCause.FellShort, false, 1f, 0.8f, false, false, false) && TestFailureInjector.ShouldFire(FailureCause.FellShort, false, 1f, 0.9f, false, false, false) &&
          !TestFailureInjector.ShouldFire(FailureCause.LandingInvalid, true, 1f, 0.9f, true, false, false) && TestFailureInjector.ShouldFire(FailureCause.LandingInvalid, true, 1f, 0.5f, true, true, false),
        "FellShort / LandingInvalid fire on the exit side (Drop: after landing)");
    Check(TestFailureInjector.ShouldFire(FailureCause.FellShort, false, 0f, 0f, false, false, true), "a crossing that ends first fires at completion");
    Check(FailureLadder.SideOf(EdgeClass.Walk, 0.9f, false, false) == BodySide.ExitSide && FailureLadder.SideOf(EdgeClass.Walk, 0.5f, false, false) == BodySide.Middle,
        "the firing points give the intended body sides");
}

// =====================================================================================================
// 8. Static pins
// =====================================================================================================
string root = AppContext.BaseDirectory;
while (root != null && !Directory.Exists(Path.Combine(root, "BotTraversal-1.0.1-SOURCE"))) root = Path.GetDirectoryName(root);
Check(root != null, "repository root found");
string src = Path.Combine(root!, "BotTraversal-1.0.1-SOURCE", "src");
string Read(params string[] parts) => File.ReadAllText(Path.Combine(new[] { src }.Concat(parts).ToArray()));
string Method(string text, string signature)
{
    int at = text.IndexOf(signature, StringComparison.Ordinal);
    if (at < 0) throw new Exception("FAIL method not found: " + signature);
    int open = text.IndexOf('{', at), depth = 0;
    for (int k = open; k < text.Length; k++)
    {
        if (text[k] == '{') depth++;
        else if (text[k] == '}' && --depth == 0) return text.Substring(at, k - at + 1);
    }
    throw new Exception("FAIL unbalanced: " + signature);
}
{
    string host = Read("CoreV2", "Agent", "AgentHost.cs");
    string recovery = Read("CoreV2", "Agent", "AgentRecovery.cs");
    string crowd = Read("CoreV2", "Agent", "AgentCrowd.cs");
    string md = Read("CoreV2", "Agent", "MotionDriver.cs");
    string levels = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs");
    string tools = Read("CoreV2", "TestTools", "TestToolsHost.cs");
    string targets = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    string plugin = Read("BotTraversalPlugin.cs");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());

    // the one zero-input reason
    var agentFiles = Directory.GetFiles(Path.Combine(src, "CoreV2", "Agent"), "*.cs");
    int stops = 0;
    foreach (string f in agentFiles)
    {
        string t = File.ReadAllText(f);
        if (Path.GetFileName(f) == "MotionDriver.cs") continue;
        stops += Regex.Matches(t, @"MotionDriver\.Stop\(").Count;
        Check(!Regex.IsMatch(t, @"MotionDriver\.Stop\([^)]*StopIntent\.(None|PlayerCommand|Combat|Medical|Dead)"), "agents stop a body only at a wait spot or a door (" + Path.GetFileName(f) + ")");
    }
    // RC169c migration: a second reason, the body standing while a door in a Walk corridor opens
    // RC171h migration: a third, the body standing at the crouch gate until it is down (AgentPosture, PostureChange)
    // RC172a2 migration: a fourth, a standing Climb turning in place before it climbs (AgentVault, TurnInPlace)
    Check(stops == 4 && Read("CoreV2", "Agent", "AgentVault.cs").Contains("MotionDriver.Stop(lease, StopIntent.TurnInPlace)") && crowd.Contains("MotionDriver.Stop(lease, StopIntent.ArrivedAtWaitSpot)") &&
          Read("CoreV2", "Agent", "AgentDoors.cs").Contains("MotionDriver.Stop(lease, StopIntent.DoorInteraction)") &&
          Read("CoreV2", "Agent", "AgentPosture.cs").Contains("MotionDriver.Stop(lease, StopIntent.PostureChange)"),
        "the zero inputs an agent writes: ArrivedAtWaitSpot (queue), DoorInteraction (a door opening, RC169c) and PostureChange (the crouch gate, RC171h)");
    Check(md.Contains("intent == StopIntent.None") && Regex.Matches(md, @"\.Move\(\s*Vector2\.zero\s*\)").Count == 1, "MotionDriver.Stop still owns the one zero write and refuses a reason-less stop");

    // link visibility: Walk and Drop, per-class cooldown (RC170 migration: and Vault/Climb; RC171 migration: and Jump)
    // RC171h migration: and the crouch Walk links (area 26)
    Check(host.Contains("LinkRules.VisibleAreas(false, true, ExecutorAreasMask, LinkRules.AllAreasMask, cooling)") &&
          host.Contains("internal const int ExecutorAreasMask = (1 << LinkRules.AreaWalk) | (1 << LinkRules.AreaDrop) | (1 << LinkRules.AreaVaultClimb) | (1 << LinkRules.AreaJump) | (1 << LinkRules.AreaCrouch);"),
        "test bots see Walk, Drop, (RC170) Vault/Climb and (RC171) Jump links (the classes with an executor), a class cooling down hidden");
    // RC172b migration: or to a Core v2 PIT follower's BT route (was: "if (!TestBotTargets.Holds(bot)) return 0;")
    // RC172b2 migration: PitTrailDriver.LinksBound - the BT route also while it is issued, or the follower's own moves in a
    // fight / under a PIT command (was: "... !global::BotTraversal.CoreV2.Follow.PitTrailDriver.Holds(bot)) return 0;")
    // RC173 migration: or a general bot's own moves (07 = AllNonPit, GeneralBots.Holds) (was: "...LinksBound(bot)) return 0;")
    Check(host.Contains("if (!TestBotTargets.Holds(bot) && !global::BotTraversal.CoreV2.Follow.PitTrailDriver.LinksBound(bot))") &&
          host.Contains("if (!GeneralBots.Holds(bot)) return 0;   // RC173"), "links stay bound to the bot's own F12 target run (RC168e)");

    // every failure goes to the arbiter, every decision and result is logged
    string failure = Method(recovery, "private void Failure(string reason, float now)");
    Check(failure.Contains("FailureArbiter.Report(Id, report, pre, Goal())") && failure.Contains("v2.agent.failure"), "every agent failure is reported to the arbiter");
    Check(recovery.Contains("\"v2.arbiter.decision\"") && recovery.Contains("\"v2.arbiter.result\"") && recovery.Contains("withinGuarantee"),
        "v2.arbiter.decision for every step, v2.arbiter.result with the 8 s check");
    foreach (string e in new[] { "v2.arbiter.decision", "v2.arbiter.result", "v2.arbiter.refresh", "v2.agent.queue", "v2.agent.admitted", "v2.agent.waitSpot", "v2.agent.alternate", "v2.agent.teleport", "test.forceFailure" })
        Check(levels.Contains("\"" + e + "\""), e + " is a summary event");
    // RC174 migration: the rescue search exists - the preconditions are measured (was: recovery.Contains("pre.HasRescueCandidate = false;"), "the rescue search is not part of RC169 (documented gap)")
    Check(recovery.Contains("RescuePreconditions(ref pre, report, body);") && !recovery.Contains("pre.HasRescueCandidate = false;"), "the rescue search is part of RC174 (the RC169 gap closed: AgentRescue)");
    Check(recovery.Contains("AgentHost.Teleports++") && recovery.Contains("\"teleported\""), "a teleport is counted apart (assisted, never a native crossing)");
    Check(!host.Contains("WalkCooldownUntil") && !host.Contains("failuresByEdge"), "the RC168 per-agent ladder is gone: the arbiter is the only decision maker");

    // crowd
    // RC172b3 migration: the body's distance to the staging point goes with the request (closer first; was: "..., now, out queueIndex)")
    // RC172c3 migration: the Vault follow distance goes with the request (was: "..., FollowSpacing, StagingBlocked(), now, ToStaging(), out queueIndex)")
    // RC172c5 migration: the request goes to the link's admission line (same-place links share one; was: "PortalAdmission.RequestCrossing(EdgeId, Id, ...")
    Check(crowd.Contains("PortalAdmission.RequestCrossing(Line, Id, edgeClass, FollowSpacing, FollowAlong, StagingBlocked(), now, ToStaging(), out queueIndex)") &&
          // RC173n migration: a Walk whose exit lies in a Jump run-up is crossed one at a time (RunUpPolicy.FollowSpacing; was: "private bool FollowSpacing => edgeClass == EdgeClass.Walk;")
          crowd.Contains("private bool FollowSpacing => RunUpPolicy.FollowSpacing(edgeClass == EdgeClass.Walk, edgeClass == EdgeClass.Walk && ExitInRunUp());"), "a crossing starts only when admitted; only Walk corridors allow following");
    // RC169b migration: the zone is the body's (crossing while still between the ends, Recover holds the link,
    // out of the lane is clear); the report still runs until the body clears.
    // RC172c5 migration: the report goes to the admission line (was: "PortalAdmission.ReportZone(portalEdge, Id, ...")
    Check(crowd.Contains("PortalAdmission.ReportZone(portalLine, Id, zone, PortalAdmissionPolicy.ClearancePast(inside, past), along, now)") &&
          crowd.Contains("PortalZone zone = PortalAdmissionPolicy.BodyZone(inside, past);"),
        "after the crossing the body reports its zone until it is 1 m past the settle point or out of the lane (RC169b)");
    Check(host.Contains("PortalAdmission.Tick(now);") && host.Contains("PortalAdmission.Reset();") && host.Contains("FailureArbiter.Reset();"), "admission ticks with the agents and resets with the raid");

    // test tools
    Check(Method(tools, "private static void OnForceFailureKey()").Contains("TestFailureInjector.Arm(type)") && tools.Contains("\"test.forceFailure\""), "the forced-failure hotkey arms one failure and logs it");
    Check(Method(tools, "internal static void Reset()").Contains("TestFailureInjector.Reset();"), "test tools reset clears armed failures");
    Check(plugin.Contains("\"12 強制失敗類型\"") && plugin.Contains("\"13 強制失敗快捷鍵\"") && plugin.Contains("KeyCode.Keypad4"), "F12 12 / 13: forced failure type and hotkey (Keypad4)");
    Check(Method(targets, "private static void WatchStuck(Run r, Vector3 p, float now)").Contains("AgentHost.Waits(r.Bot)"), "a bot waiting in line is not stuck");
    Check(Method(tools, "internal static string RouteText(BotOwner bot)").Contains("\"route: no link\""), "the route text covers Drop links too");
    // RC171h migration: HintClassMask 0xF -> 0x1F (the crouch Walk links too)
    Check(Method(tools, "private static void OnLinkKey(GameWorld world)").Contains("HintClassMask") && (0x1F & (1 << 1)) != 0 && tools.Contains("internal const int HintClassMask = 0x1F;"), "the link hint lists Drop links too (RC170g: every class, HintClassMask)");

    // no feature logic in the runtime
    foreach (string word in new[] { "FailureArbiter", "PortalAdmission", "DropExecutor", "TestFailureInjector", "WaitSpotPlanner" })
        Check(!runtime.Contains(word), "FollowerTraversalTestRuntime has no " + word + " logic");
    // followers untouched
    Check(md.Contains("BossPlayers.IsFollower(bot)) return false"), "MotionDriver still refuses PIT followers");
}

// =====================================================================================================
// 9. RC169b (raid 20261113-095714): exit clearance by lane, Recover holds the link, path change in
//    Queue / Approach, queue allowance per place, handoff gap, unstuck-to-exit, test-tool body spacing
// =====================================================================================================
{
    // 9.1 body zone and clearance (pure)
    Check(PortalAdmissionPolicy.BodyZone(true, -0.5f) == PortalZone.Crossing && PortalAdmissionPolicy.BodyZone(true, 0.2f) == PortalZone.Exit &&
          PortalAdmissionPolicy.BodyZone(false, -2f) == PortalZone.Exit, "RC169b: a body inside the lane before the settle point is crossing; past it or out of the lane, exit");
    Check(PortalAdmissionPolicy.Cleared(PortalZone.Exit, PortalAdmissionPolicy.ClearancePast(false, -2f)) &&
          PortalAdmissionPolicy.Cleared(PortalZone.Exit, PortalAdmissionPolicy.ClearancePast(false, 0.1f)),
        "RC169b: a body that left the lane sideways or backwards is clear at once");
    Check(PortalAdmissionPolicy.ClearancePast(true, 0.5f) == 0.5f && !PortalAdmissionPolicy.Cleared(PortalZone.Exit, PortalAdmissionPolicy.ClearancePast(true, 0.5f)) &&
          float.IsNaN(PortalAdmissionPolicy.ClearancePast(false, float.NaN)), "RC169b: inside the lane the 1 m rule is unchanged");
    // geometry with the real lane: Walk corridor 4 m along +z
    var st = new V3(0, 0, 0); var se = new V3(0, 0, 4);
    float Past(V3 p) => p.Z - se.Z;
    var sideways = new V3(1.6f, 0, 4.3f); var midLane = new V3(0.2f, 0, 2f); var justPast = new V3(0.1f, 0, 4.5f); var behind = new V3(0, 0, -1.5f);
    Check(!WaitSpotPolicy.InsideLane(sideways, st, se) && PortalAdmissionPolicy.Cleared(PortalAdmissionPolicy.BodyZone(false, Past(sideways)), PortalAdmissionPolicy.ClearancePast(false, Past(sideways))),
        "RC169b: 0.3 m past settle but 1.6 m to the side: cleared (raid: held until the 6 s limit)");
    Check(WaitSpotPolicy.InsideLane(midLane, st, se) && PortalAdmissionPolicy.BodyZone(true, Past(midLane)) == PortalZone.Crossing, "RC169b: a body in the middle of the corridor is crossing");
    Check(WaitSpotPolicy.InsideLane(justPast, st, se) && !PortalAdmissionPolicy.Cleared(PortalAdmissionPolicy.BodyZone(true, Past(justPast)), PortalAdmissionPolicy.ClearancePast(true, Past(justPast))),
        "RC169b: 0.5 m past settle inside the lane still holds the link");
    Check(!WaitSpotPolicy.InsideLane(behind, st, se) && PortalAdmissionPolicy.Cleared(PortalZone.Exit, PortalAdmissionPolicy.ClearancePast(false, Past(behind))),
        "RC169b: a body back behind the staging point (routed around) is clear");

    // 9.2 a body held in Recover blocks a Walk follower (raid: #161 admitted a follower into a stuck body)
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(161, "stuck", EdgeClass.Walk, true, float.PositiveInfinity, 0f, out _);
    PortalAdmission.RequestEntry(161, "next", 0.1f, out _);
    PortalAdmission.ReportZone(161, "stuck", PortalZone.Exit, -2.96f, 1.04f, 1f);                     // RC169: Recover reported Exit
    Check(PortalAdmission.RequestCrossing(161, "next", EdgeClass.Walk, true, float.PositiveInfinity, 1f, out _) == AdmissionResult.Granted,
        "RC169b (regression shape): an Exit report mid-corridor let a Walk follower in");
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(161, "stuck", EdgeClass.Walk, true, float.PositiveInfinity, 0f, out _);
    PortalAdmission.RequestEntry(161, "next", 0.1f, out _);
    PortalAdmission.ReportZone(161, "stuck", PortalZone.Crossing, -2.96f, 0f, 1f);                     // RC169b: Recover reports Crossing at 0
    Check(PortalAdmission.RequestCrossing(161, "next", EdgeClass.Walk, true, float.PositiveInfinity, 1f, out _) == AdmissionResult.WaitForExitClear,
        "RC169b: a body in Recover holds the whole link, Walk too");
    PortalAdmission.ReportZone(161, "stuck", PortalZone.Exit, PortalAdmissionPolicy.ClearancePast(false, -4f), -1.5f, 3f);   // unstuck to the entry, out of the lane
    Check(!PortalAdmission.Holds(161, "stuck") && PortalAdmission.RequestCrossing(161, "next", EdgeClass.Walk, true, float.PositiveInfinity, 3.4f, out _) == AdmissionResult.Granted,
        "RC169b: once the stuck body is out of the lane the next bot is admitted");
    Check(PortalAdmission.GapSeconds.Count == 1 && Math.Abs(PortalAdmission.GapSeconds[0] - 0.4f) < Eps, "RC169b: that handoff is measured (freed 3.0 s, granted 3.4 s)");

    // 9.3 handoff gap bookkeeping
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(7, "a", EdgeClass.Walk, true, float.PositiveInfinity, 0f, out _);
    PortalAdmission.ReportZone(7, "a", PortalZone.Crossing, -2f, 2f, 1f);
    Check(PortalAdmission.RequestCrossing(7, "b", EdgeClass.Walk, true, float.PositiveInfinity, 1f, out _) == AdmissionResult.Granted && PortalAdmission.GapSeconds.Count == 0,
        "RC169b: a Walk follower granted behind a crossing body is not a handoff");
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(8, "a", EdgeClass.Drop, false, float.PositiveInfinity, 0f, out _);
    PortalAdmission.ReportZone(8, "a", PortalZone.Exit, 1.2f, 4f, 2f);                                // cleared, nobody waiting
    PortalAdmission.RequestCrossing(8, "late", EdgeClass.Drop, false, float.PositiveInfinity, 5f, out _);
    Check(PortalAdmission.GapSeconds.Count == 0, "RC169b: a bot that arrives after the link was freed has no handoff gap");
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(9, "gone", EdgeClass.Drop, false, float.PositiveInfinity, 0f, out _);
    PortalAdmission.RequestEntry(9, "w", 0.1f, out _);
    for (float t = 0.2f; t <= 2.3f; t += 0.1f) { PortalAdmission.RequestEntry(9, "w", t, out _); PortalAdmission.Tick(t); }
    bool goneHeld = PortalAdmission.Holds(9, "gone");
    var wGrant = PortalAdmission.RequestCrossing(9, "w", EdgeClass.Drop, false, float.PositiveInfinity, 2.5f, out _);
    Check(!goneHeld && wGrant == AdmissionResult.Granted && PortalAdmission.GapSeconds.Count == 1 && PortalAdmission.GapSeconds[0] <= 0.5f + 0.01f,
        "RC169b: a crossing holder that went silent frees the link at the drop; the handoff is measured (" + goneHeld + " " + wGrant + " " + string.Join("/", PortalAdmission.GapSeconds) + ")");

    // 9.4 state machine: path change, per-place queue allowance
    AgentStateMachine.Input B(AgentState s, float now = 10f) => new AgentStateMachine.Input
    {
        State = s, Now = now, StateEnteredAt = 10f, EdgeClass = EdgeClass.Drop, LearnedDuration = 1f, CorridorLength = 2f,
        DistanceAtStateEntry = 6f, DistanceToStaging = 6f, TakeoverRadius = 1.0f, HasCrossing = true, PathStillContainsCrossing = true, Grounded = true, GroundedStableFor = 1f
    };
    var q = B(AgentState.Queue); q.EntryDenied = true; q.PathChanged = true;
    Check(AgentStateMachine.Decide(q).Next == AgentState.Idle && AgentStateMachine.Decide(q).Reason == "pathChanged" && !AgentStateMachine.Decide(q).Failure,
        "RC169b: a new route without the link ends the wait (raid: a re-targeted bot still crossed #41)");
    q = B(AgentState.Queue); q.PathChanged = true;     // even when admitted the same tick
    Check(AgentStateMachine.Decide(q).Next == AgentState.Idle, "RC169b: a changed path wins over an admission");
    var ap = B(AgentState.Approach); ap.PathChanged = true; ap.DistanceToStaging = 0.3f;
    Check(AgentStateMachine.Decide(ap).Next == AgentState.Idle && AgentStateMachine.Decide(ap).Reason == "pathChanged" && !AgentStateMachine.Decide(ap).Failure,
        "RC169b: an admitted approach ends on a new route (before Execute)");
    ap.PathChanged = false;
    Check(AgentStateMachine.Decide(ap).Next == AgentState.Execute, "RC169b: without a path change the approach still executes");
    Check(AgentStateMachine.QueueExtraFor(0) == 0f && AgentStateMachine.QueueExtraFor(1) == 4f && AgentStateMachine.QueueExtraFor(2) == 8f &&
          AgentStateMachine.QueueExtraFor(10) == 20f && AgentStateMachine.QueueExtraFor(-3) == 0f, "RC169b: queue allowance 4 s per bot ahead, at most 20 s");
    q = B(AgentState.Queue, 10f + 17.9f); q.CrossingDenied = true; q.SinceQueueProgress = 1f; q.QueueExtraSeconds = AgentStateMachine.QueueExtraFor(2);
    Check(AgentStateMachine.Decide(q).Next == AgentState.Queue, "RC169b: third in line (index 2) may wait 18 s while the line moves (raid: queueTimeout at 10 s)");
    q.Now = 10f + 18.01f;
    Check(AgentStateMachine.Decide(q).Failure && AgentStateMachine.Decide(q).FailureReason == "queueTimeout", "RC169b: ... and no longer");
    q.Now = 10f + 30.01f; q.QueueExtraSeconds = 1000f;
    Check(AgentStateMachine.Decide(q).Failure, "RC169b: the allowance is capped (10 + 20 s) whatever the input");
    q = B(AgentState.Queue, 10f + 6.5f); q.CrossingDenied = true; q.SinceQueueProgress = 6.1f; q.QueueExtraSeconds = 20f;
    Check(AgentStateMachine.Decide(q).FailureReason == "queueStalled", "RC169b: a line that does not move still goes to the arbiter after 6 s");
    Check(AgentStateMachine.Budget(AgentState.Queue, EdgeClass.Drop, 1, 2, 0) == 10f, "RC169b: the Queue budget table is unchanged (the allowance is per place)");

    // 9.5 simulated 4-bot Drop line with the RC169 crossing cycle: nobody times out
    {
        PortalAdmission.Reset();
        const float dt = 0.05f, cycle = 3.6f;      // raid: approach + 1.6 s fall + clearance
        int bots = 4; var granted = new float[bots]; var enteredAt = new float[bots]; var extra = new float[bots];
        for (int b = 0; b < bots; b++) { granted[b] = -1f; enteredAt[b] = 0.05f * b; }
        float t = 0f; bool timeout = false, timeoutWithoutAllowance = false; var crossingUntil = new float[bots];
        while (t < 60f && granted.Any(g => g < 0f))
        {
            t += dt;
            for (int b = 0; b < bots; b++)
            {
                string id = "q" + b;
                if (t < enteredAt[b]) continue;
                if (granted[b] < 0f)
                {
                    var e = PortalAdmission.RequestEntry(55, id, t, out int idx);
                    if (extra[b] == 0f && t - enteredAt[b] < dt * 1.5f) extra[b] = AgentStateMachine.QueueExtraFor(idx) + 1e-6f;
                    if (e == AdmissionResult.Granted && PortalAdmission.RequestCrossing(55, id, EdgeClass.Drop, false, float.PositiveInfinity, t, out _) == AdmissionResult.Granted)
                    { granted[b] = t; crossingUntil[b] = t + cycle; }
                    else
                    {
                        var s = B(AgentState.Queue, t); s.StateEnteredAt = enteredAt[b]; s.CrossingDenied = true; s.SinceQueueProgress = 0f; s.QueueExtraSeconds = extra[b];
                        if (AgentStateMachine.Decide(s).Failure) timeout = true;
                        s.QueueExtraSeconds = 0f;
                        if (AgentStateMachine.Decide(s).Failure) timeoutWithoutAllowance = true;
                    }
                }
                else if (PortalAdmission.Holds(55, id))
                    PortalAdmission.ReportZone(55, id, t < crossingUntil[b] ? PortalZone.Crossing : PortalZone.Exit, t < crossingUntil[b] ? -1f : 1f, 0f, t);
            }
        }
        Check(!timeout && granted.All(g => g > 0f), "RC169b: 4 bots in one Drop line (3.6 s per cycle): the fourth is admitted at " + Math.Round(granted.Max(), 1) + " s without a queueTimeout");
        Check(timeoutWithoutAllowance, "RC169b: the same line with the flat 10 s limit would have timed out the fourth (raid shape)");
    }

    // 9.6 test-tool spacing (pure)
    for (int n = 2; n <= 12; n++)
    {
        var pts = Enumerable.Range(0, n).Select(k => { TestToolsPolicy.SpreadOffset(k, n, out float dx, out float dz); return (dx, dz); }).ToList();
        float min = float.PositiveInfinity;
        for (int a = 0; a < n; a++) for (int c = a + 1; c < n; c++)
            min = Math.Min(min, (float)Math.Sqrt((pts[a].dx - pts[c].dx) * (pts[a].dx - pts[c].dx) + (pts[a].dz - pts[c].dz) * (pts[a].dz - pts[c].dz)));
        Check(min >= TestToolsPolicy.SpreadMinSpacingMetres - Eps, "RC169b: " + n + " bots sent to one point stand at least 1 m apart (" + Math.Round(min, 2) + " m)");
    }
    var cand = Enumerable.Range(0, TestToolsPolicy.CandidateCount).Select(k => { TestToolsPolicy.Candidate(k, out float dx, out float dz); return (dx, dz); }).ToList();
    Check(cand[0] == (0f, 0f) && cand.Skip(1).All(c => Math.Sqrt(c.dx * c.dx + c.dz * c.dz) >= 1f - Eps) &&
          cand.Select(c => (Math.Round(c.dx, 2), Math.Round(c.dz, 2))).Distinct().Count() == cand.Count,
        "RC169b: free-point candidates: the point itself, then 24 distinct points on 1.0 / 1.8 / 2.6 m rings");
    Check(TestToolsPolicy.SpawnClearanceMetres >= 0.8f && TestToolsPolicy.TeleportClearanceMetres >= 0.8f, "RC169b: spawn and teleport keep about a body width from others");

    // 9.7 static pins
    string host = Read("CoreV2", "Agent", "AgentHost.cs");
    string crowd = Read("CoreV2", "Agent", "AgentCrowd.cs");
    string tools = Read("CoreV2", "TestTools", "TestToolsHost.cs");
    string targets = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    string spawner = Read("CoreV2", "TestTools", "TestBotSpawner.cs");
    string tick = Method(host, "internal void Tick(float now)");
    Check(Regex.IsMatch(tick, @"input\.RecoverActive = TickRecover\(now\);[\s\S]{0,400}if \(State != AgentState\.Recover\) return;"),
        "RC169b: after an unstick reaches its end the tick does not decide on the stale Recover input (unstuck-to-exit goes Exit -> Rejoin)");
    string portal = Method(crowd, "private void TickPortal(float now)");
    Check(portal.Contains("WaitSpotPolicy.InsideLane(") && portal.Contains("if (current && State == AgentState.Recover) { zone = PortalZone.Crossing; along = 0f; inside = true; }"),
        "RC169b: the line uses the lane; a body in Recover holds the whole link");
    string tq = Method(crowd, "private void TickQueue(ref AgentStateMachine.Input input, float now)");
    Check(tq.Contains("input.PathChanged = !ticket.Valid && !detourAfterApproach && RouteLeftLink();") && tq.Contains("AgentStateMachine.QueueExtraFor(queueEntryIndex)"),
        "RC169b: Queue checks the route and the per-place allowance");
    Check(Method(crowd, "private void TickApproach(ref AgentStateMachine.Input input, float now)").Contains("RouteLeftLink()"), "RC169b: an admitted approach checks the route");
    // RC175a migration: the route carries a leg chain's link id while its leg is the crossing (was: "id != EdgeId")
    Check(Method(host, "private bool RouteLeftLink()").Contains("if (at < 0 || id != RouteEdgeId) return true;"), "RC169b: only a route without this link is a path change (a re-path over it re-anchors)");
    Check(host.Contains("gapP90 = Math.Round(PortalAdmission.GapP90(), 2)") && host.Contains("queuePathChanged = QueuePathChanged"), "RC169b: the summary reports the handoff gap and path changes in line");
    Check(Method(spawner, "internal static Vector3? PickSpawnPoint(Camera camera, out string error)").Contains("TestBodySpacing.TryFreePoint(null, nav.position, TestToolsPolicy.SpawnClearanceMetres"),
        "RC169b: a spawn avoids other bodies and spawns in flight");
    Check(Method(targets, "private static bool TeleportPoint(Run r, Vector3 p, out Vector3 point)").Contains("TestBodySpacing.TryFreePoint(r.Bot,"), "RC169b: the stuck teleport never lands on another body");
    Check(Method(tools, "private static void OnTargetKey(GameWorld world)").Contains("TestBodySpacing.SpreadTarget(hit.point, place++, Selected.Count, taken)"),
        "RC169b: bots sent together get their own spots");
    Check(Method(tools, "internal static void Reset()").Contains("TestBodySpacing.Reset();"), "RC169b: test tools reset clears the spacing state");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtime.Contains("TestBodySpacing") && !runtime.Contains("RouteLeftLink"), "RC169b: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 10. RC169c (raid 20261113-110528): re-path on re-issue (force), look-back after a crossing, entry-level
//     admission, doors in Walk corridors
// =====================================================================================================
{
    // 10.1 door rule (pure). RC169d migration: approach the interaction point first, swing fraction, 6 s wait
    const byte L = DoorPolicy.Locked, S = DoorPolicy.Shut, O = DoorPolicy.Open, I = DoorPolicy.Interacting, Br = DoorPolicy.Breaching;
    float inf = float.PositiveInfinity;
    Check(DoorPolicy.Decide(O, true, 0.3f, 0f, inf, 1f, 0f) == DoorAction.WalkOn && DoorPolicy.Decide(O, true, 0.3f, 2f, 0.5f, 0f, 0f) == DoorAction.WalkOn, "RC169c: an open door: walk on");
    Check(DoorPolicy.Decide(S, true, 2.5f, 0f, inf, 0f, 0f) == DoorAction.WalkOn, "RC169d: a shut door further than 2 m: keep walking up to it");
    Check(DoorPolicy.Decide(S, true, 0.99f, 0f, inf, 0f, 0f) == DoorAction.Approach,
        "RC169d: a shut door 0.99 m from its interaction point (raid: opened from there, stuck Interacting 4 s): walk to the point first");
    Check(DoorPolicy.Decide(S, true, 0.25f, 0.6f, inf, 0f, 0f) == DoorAction.Open, "RC169d: within 0.3 m of the interaction point: open it (EFT bots: sqr distance <= 0.09)");
    Check(DoorPolicy.Decide(S, true, 0.6f, 1.2f, inf, 0f, 1.0f) == DoorAction.Open && DoorPolicy.Decide(S, true, 0.6f, 1.2f, inf, 0f, 0.9f) == DoorAction.Approach,
        "RC169d: no closer for 1 s: open from where the body stands (EFT bots do the same)");
    Check(DoorPolicy.Decide(S, true, 0.25f, 1f, 1f, 0f, 0f) == DoorAction.Wait && DoorPolicy.Decide(S, true, 0.25f, 2.1f, 2.0f, 0f, 0f) == DoorAction.Open,
        "RC169d: the open request is repeated after 2 s while the door stays shut");
    Check(DoorPolicy.Decide(S, true, 2.5f, 0.5f, inf, 0f, 0f) == DoorAction.Approach, "RC169c: once engaged with a door the body does not walk on into it");
    Check(DoorPolicy.Decide(I, true, 0.2f, 0.5f, 0.5f, 0.3f, 0f) == DoorAction.Wait && DoorPolicy.Decide(Br, true, 0.2f, 0.5f, 0.5f, 0.1f, 0f) == DoorAction.Wait, "RC169c: a door swinging (or breached): wait");
    Check(DoorPolicy.Decide(I, true, 0.2f, 2f, 1f, 0.6f, 0f) == DoorAction.WalkOn && DoorPolicy.Decide(I, true, 0.2f, 5.9f, 5f, 0.59f, 0f) == DoorAction.Wait,
        "RC169d: a leaf swung 60 % of the way is walked through while EFT still reports Interacting");
    Check(DoorPolicy.Decide(L, true, 0.8f, 0f, inf, 0f, 0f) == DoorAction.FailLocked && DoorPolicy.Decide(S, false, 0.8f, 0f, inf, 0f, 0f) == DoorAction.FailLocked,
        "RC169c: a locked or inoperable door fails the crossing at once (the arbiter routes around)");
    Check(DoorPolicy.Decide(I, true, 0.2f, 6.01f, 5f, 0.1f, 0f) == DoorAction.FailTimeout && DoorPolicy.Decide(S, true, 0.8f, 6.01f, 3f, 0f, 2f) == DoorAction.FailTimeout &&
          DoorPolicy.Decide(I, true, 0.2f, 5.9f, 5f, 0.1f, 0f) == DoorAction.Wait,
        "RC169d: a door that is not passable 6 s after the body engaged it fails the crossing (was 4 s)");
    Check(DoorPolicy.Holds(DoorAction.Approach) && DoorPolicy.Holds(DoorAction.Open) && DoorPolicy.Holds(DoorAction.Wait) && !DoorPolicy.Holds(DoorAction.WalkOn) &&
          !DoorPolicy.Holds(DoorAction.FailLocked) && !DoorPolicy.Holds(DoorAction.None),
        "RC169d: approaching, opening and waiting hold the executor");
    Check(DoorPolicy.HandsOff(DoorAction.Wait, true) && DoorPolicy.HandsOff(DoorAction.Open, true) && !DoorPolicy.HandsOff(DoorAction.Wait, false) &&
          !DoorPolicy.HandsOff(DoorAction.Approach, true) && !DoorPolicy.HandsOff(DoorAction.WalkOn, true),
        "RC169d: while the interaction this agent started runs, the body gets no input and no steering");
    Check(Math.Abs(DoorPolicy.SwingFraction(45f, 0f, 90f) - 0.5f) < Eps && Math.Abs(DoorPolicy.SwingFraction(350f, 0f, -90f) - 10f / 90f) < 1e-3f &&
          Math.Abs(DoorPolicy.SwingFraction(180f, 170f, -170f) - 0.5f) < 1e-3f && DoorPolicy.SwingFraction(0f, 0f, 0.5f) == 0f &&
          DoorPolicy.SwingFraction(float.NaN, 0f, 90f) == 0f && DoorPolicy.SwingFraction(120f, 0f, 90f) == 1f,
        "RC169d: swing fraction from the leaf angle (wraps at 360, clamped, degenerate doors count as shut)");
    Check(DoorPolicy.InCorridorAhead(1.06f, 0.2f, 0.2f, 3.47f) && !DoorPolicy.InCorridorAhead(1.06f, 1.3f, 0.2f, 3.47f) &&
          !DoorPolicy.InCorridorAhead(3.9f, 0f, 0.2f, 3.47f) && !DoorPolicy.InCorridorAhead(0.5f, 0f, 1.5f, 3.47f) && DoorPolicy.InCorridorAhead(1.4f, 0f, 1.5f, 3.47f) &&
          !DoorPolicy.InCorridorAhead(3.0f, 0f, 0.2f, 3.47f),
        "RC169c: a door counts when it is in the lane and ahead within 2.5 m (0.3 m behind the body still counts)");
    float walkBudget = AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1f, 3.47f, 0f);
    // simulated #161 (RC169d): corridor 3.47 m, leaf at 1.06 m, interaction point 0.5 m before the leaf and 0.3 m to the
    // side; EFT's interaction takes 1.0 s of hand animation, then the leaf swings over 0.6 / 1.2 / 2.5 s
    foreach (float swingSeconds in new[] { 0.6f, 1.2f, 2.5f })
    {
        float t = 0f, along = 0f, lat = 0f, engagedAt = -1f, requested = float.NegativeInfinity, held = 0f, swingFrom = float.PositiveInfinity, best = float.PositiveInfinity, closerAt = 0f;
        byte state = S; bool failed = false, done = false; int opens = 0; float minDistAtOpen = float.NaN;
        const float dt = 0.05f;
        while (t < 30f && !failed && !done)
        {
            t += dt;
            float angle = t < swingFrom ? 0f : Math.Min(90f, 90f * (t - swingFrom) / swingSeconds);
            if (state == I && angle >= 90f) state = O;
            float dx = 0.56f - along, dz = 0.3f - lat, dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist < best - DoorPolicy.ApproachImproveMetres) { best = dist; closerAt = t; }
            float waited = engagedAt >= 0f ? t - engagedAt : 0f;
            float since = float.IsNegativeInfinity(requested) ? float.PositiveInfinity : t - requested;
            var a = DoorPolicy.InCorridorAhead(1.06f, 0f, along, 3.47f)
                ? DoorPolicy.Decide(state, true, dist, waited, since, DoorPolicy.SwingFraction(angle, 0f, 90f), t - closerAt) : DoorAction.None;
            if (DoorPolicy.Holds(a)) { if (engagedAt < 0f) engagedAt = t; held += dt; }
            if (a == DoorAction.Open) { requested = t; opens++; minDistAtOpen = dist; if (state == S) { state = I; swingFrom = t + 1.0f; } }
            else if (a == DoorAction.Approach) { float k = Math.Min(1f, 1.5f * dt / Math.Max(1e-3f, dist)); along += dx * k; lat += dz * k; }
            else if (a == DoorAction.FailLocked || a == DoorAction.FailTimeout) failed = true;
            else if (!DoorPolicy.Holds(a)) { along += 1.5f * dt; lat += (0f - lat) * Math.Min(1f, 2f * dt); }
            if (along >= 3.47f) done = true;
            var ex = new AgentStateMachine.Input { State = AgentState.Execute, Now = t, StateEnteredAt = 0f, EdgeClass = EdgeClass.Walk, LearnedDuration = 1f, CorridorLength = 3.47f, Executor = ExecutorStatus.Running, DoorHoldSeconds = held };
            if (!done && AgentStateMachine.Decide(ex).Failure) failed = true;
        }
        Check(done && !failed && opens == 1 && minDistAtOpen <= DoorPolicy.InteractWithinMetres && held <= DoorPolicy.MaxWaitSeconds,
            "RC169d: simulated door swinging " + swingSeconds + " s: approached to " + Math.Round(minDistAtOpen, 2) + " m, opened once, crossed in " + Math.Round(t, 2) +
            " s (budget " + Math.Round(walkBudget, 2) + " + held " + Math.Round(held, 2) + " s), no executeTimeout");
    }
    {
        // a door whose interaction never completes (the raid): timeout at 6 s, inside the Execute budget plus the hold allowance
        float t = 0f, engagedAt = -1f, held = 0f; bool timeout = false, budgetFirst = false;
        while (t < 20f && !timeout && !budgetFirst)
        {
            t += 0.05f;
            float waited = engagedAt >= 0f ? t - engagedAt : 0f;
            var a = DoorPolicy.Decide(I, true, 0.22f, waited, t, 0f, t);
            if (DoorPolicy.Holds(a)) { if (engagedAt < 0f) engagedAt = t; held += 0.05f; }
            timeout = a == DoorAction.FailTimeout;
            var ex = new AgentStateMachine.Input { State = AgentState.Execute, Now = t + 0.5f, StateEnteredAt = 0f, EdgeClass = EdgeClass.Walk, LearnedDuration = 1f, CorridorLength = 3.47f, Executor = ExecutorStatus.Running, DoorHoldSeconds = held };
            budgetFirst = !timeout && AgentStateMachine.Decide(ex).Failure;
        }
        Check(timeout && !budgetFirst, "RC169d: a stuck door interaction ends as doorTimeout (" + Math.Round(t, 2) + " s), not as executeTimeout");
    }
    var ex2 = new AgentStateMachine.Input { State = AgentState.Execute, Now = walkBudget + 2.9f, StateEnteredAt = 0f, EdgeClass = EdgeClass.Walk, LearnedDuration = 1f, CorridorLength = 3.47f, Executor = ExecutorStatus.Running, DoorHoldSeconds = 3f };
    Check(!AgentStateMachine.Decide(ex2).Failure, "RC169c: time held at a door extends the Walk Execute budget");
    ex2.DoorHoldSeconds = 0f;
    Check(AgentStateMachine.Decide(ex2).Failure && AgentStateMachine.Decide(ex2).FailureReason == "executeTimeout", "RC169c: ... and without a door the budget is unchanged");
    ex2.Now = walkBudget + DoorPolicy.MaxHoldSeconds + 0.01f; ex2.DoorHoldSeconds = 100f;
    Check(DoorPolicy.MaxHoldSeconds == 7f && AgentStateMachine.Decide(ex2).Failure && AgentStateMachine.Decide(ex2).FailureReason == "executeTimeout", "RC169d: ... by at most 7 s (was 5 s)");
    Check(FailureLadder.CauseOf("doorLocked") == FailureCause.ExecuteStalled && !FailureLadder.IsTransient(FailureLadder.CauseOf("doorLocked"), false),
        "RC169c: a locked door is a stalled crossing (alternate / route around)");
    foreach (string r in new[] { "doorTimeout", "doorInteractFailed" })
        Check(FailureLadder.CauseOf(r) == FailureCause.EngineRejected && FailureLadder.IsTransient(FailureLadder.CauseOf(r), false),
            "RC169d: " + r + " is retried over the same link first (raid: the door opened 2 s later, but the class was hidden 120 s and the bot walked 190 m)");

    // 10.2 look-back after a crossing (pure): raid shape, #41 crossed after the alternate, the mover's next corner = #44's top
    Check(WalkPolicy.IsLookBack(-143.7f, 2.36f, 0.71f, 0.82f, -143.7f, 0.87f, -139.56f, 1.04f), "RC169c: next corner on top of the drop just crossed is a look-back (raid)");
    Check(WalkPolicy.IsLookBack(-143.0f, 0.8f, 0.9f, 0.82f, -143.7f, 0.87f, -139.56f, 1.04f), "RC169c: next corner at the entry of a link just crossed is a look-back");
    Check(!WalkPolicy.IsLookBack(-135.0f, 0.88f, -2.25f, 0.82f, -143.7f, 0.87f, -139.56f, 1.04f), "RC169c: a corner ahead of the exit is not");
    Check(!WalkPolicy.IsLookBack(-139.8f, 0.8f, 4.0f, 0.82f, -143.7f, 0.87f, -139.56f, 1.04f), "RC169c: a corner beside the exit is not");
    Check(!WalkPolicy.IsLookBack(-141.5f, 0.8f, 5.5f, 0.82f, -143.7f, 0.87f, -139.56f, 1.04f), "RC169c: a route turning back on the low side, away from the entry, is not");

    // 10.3 static pins
    string host = Read("CoreV2", "Agent", "AgentHost.cs");
    string crowd = Read("CoreV2", "Agent", "AgentCrowd.cs");
    string doors = Read("CoreV2", "Agent", "AgentDoors.cs");
    string targets = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    Check(Method(host, "private bool Reissue()").Contains("Bot.GoToPoint(destination.Value, true, -1f, false, false, true, false, true)"),
        "RC169c: the agent's re-issue forces a new path (GoToPosition keeps the old path for the same target)");
    string core = Method(targets, "private static string IssueCore(BotOwner bot, Vector3 target, TestTargetMode mode, bool force, out string pathStatus)");
    Check(Regex.Matches(core, @"GoToPoint\(target, true, -1f, false, (true|false), true, false, force\)").Count == 2, "RC169c: the test tool's Native / LB issue passes force through");
    Check(Method(targets, "internal static bool Reissue(BotOwner bot)").Contains("out int areas, true)") &&
          Regex.Matches(targets, @"Issue\(r\.Bot, r\.Target, r\.Mode, out _, out int areas, true\)").Count == 2,
        "RC169c: re-issue, resend and stuck re-send force a new path");
    string tick = Method(host, "internal void Tick(float now)");
    Check(tick.Contains("if (now < lookWatchUntil && (State == AgentState.Idle || State == AgentState.Tracking)) WatchLookBack(now);") &&
          Method(host, "private void WatchLookBack(float now)").Contains("bool reissued = Reissue();") && host.Contains("\"v2.agent.lookBack\""),
        "RC169c: after a crossing a mover heading back over the link gets a new path (v2.agent.lookBack)");
    Check(Method(crowd, "private void AdmitTracking(ref AgentStateMachine.Input input, float now, bool takeover)").Contains("Math.Abs(Bot.Position.y - staging.y) > WalkPolicy.StagingMatchVertical"),
        "RC169c: a bot joins a link's line only from the entry level");
    Check(tick.Contains("DoorAction door = TickDoor(player, now, out string doorFailure);") && tick.Contains("exec.HoldProgress(now);") &&
          tick.Contains("if (doorHolding && status == ExecutorStatus.Running) DriveAtDoor(now);") && tick.Contains("input.DoorHoldSeconds = doorHoldSeconds;"),
        "RC169c: Walk Execute opens a shut door and waits for it before walking on");
    Check(doors.Contains("StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null)") && doors.Contains("NearDoorData?.CurrentDoorLinks()") && doors.Contains("\"v2.agent.door\""),
        "RC169c: doors are found among the bot's own door links (or the hit collider) and opened with EFT's bot call");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtime.Contains("DoorPolicy") && !runtime.Contains("TickDoor") && !runtime.Contains("WatchLookBack"), "RC169c: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 11. RC169d (raid 20261113-124940): door approach and hands-off, door timeout retried, WalkThrough records
//     with a raw end, per-edge link log, link hint reasons
// =====================================================================================================
{
    // 11.1 importer: settled ids unchanged, raw Walk records appended
    string P(float x, float y, float z) => "{\"x\":" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"z\":" + z.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
    string Rec(string kind, bool ss, bool se, float[] s, float[] e, int natives, bool disabled = false) =>
        "{\"Kind\":\"" + kind + "\",\"HasSettledStart\":" + (ss ? "true" : "false") + ",\"HasSettledEnd\":" + (se ? "true" : "false") +
        ",\"RawStart\":" + P(s[0], s[1], s[2]) + ",\"RawEnd\":" + P(e[0], e[1], e[2]) +
        (ss ? ",\"SettledStart\":" + P(s[0], s[1], s[2]) : "") + (se ? ",\"SettledEnd\":" + P(e[0], e[1], e[2]) : "") +
        ",\"NativeSuccessCount\":" + natives + ",\"FailedExecutions\":0,\"TraversalDuration\":1.0,\"Disabled\":" + (disabled ? "true" : "false") + "}";
    var recs = new[]
    {
        Rec("WalkThrough", true, true, new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 4f }, 5),                          // id 1
        Rec("WalkThrough", true, false, new[] { -151.4f, 1.30f, -43.8f }, new[] { -151.9f, 1.07f, -47.6f }, 38), // raw: the rugged passage
        Rec("DropDown", true, true, new[] { 10f, 2f, 0f }, new[] { 12f, 0f, 0f }, 6),                            // id 2
        Rec("WalkThrough", false, false, new[] { 20f, 0f, 0f }, new[] { 20f, 0f, 3f }, 2),                       // too few walks for a raw end
        Rec("DropDown", true, false, new[] { 30f, 2f, 0f }, new[] { 32f, 0f, 0f }, 50),                          // only Walk records may use a raw end
        Rec("WalkThrough", true, false, new[] { 0.3f, 0.1f, 0.2f }, new[] { 0.2f, 0f, 4.3f }, 9),               // repeats id 1
        Rec("WalkThrough", false, true, new[] { 40f, 0f, 0f }, new[] { 40f, 0f, 3f }, 3, true),                  // disabled
        Rec("WalkThrough", false, true, new[] { 50f, 0f, 0f }, new[] { 51f, 0.4f, 2f }, 3),                      // raw start
    };
    ImportResult ir = LegacyLearningImporter.Import("{\"Links\":[" + string.Join(",", recs) + "]}");
    var byId = ir.Edges.ToDictionary(e => e.Id);
    Check(ir.Read == 8 && ir.Imported == 4 && ir.ImportedRawEndpoints == 2 && ir.SkippedNoSettledPoints == 4 &&
          ir.Imported + ir.SkippedNoSettledPoints + ir.SkippedDisabled + ir.SkippedUnknownKind == ir.Read,
        "RC169d: import counts (" + ir.Imported + " imported, " + ir.ImportedRawEndpoints + " with a raw end, " + ir.SkippedNoSettledPoints + " still skipped); every record accounted for");
    Check(byId[1].Kind == EdgeKind.WalkThrough && !byId[1].RawEndpoints && byId[2].Kind == EdgeKind.DropDown && !byId[2].RawEndpoints,
        "RC169d: settled edges keep their ids (raw-end edges are numbered after them)");
    Check(byId[3].RawEndpoints && Math.Abs(byId[3].Exit.Z + 47.6f) < 1e-3f && byId[3].NativeSuccesses == 38 && byId[3].Class == EdgeClass.Walk &&
          byId[4].RawEndpoints && Math.Abs(byId[4].Entry.X - 50f) < 1e-3f,
        "RC169d: a WalkThrough walked >= 3 times whose start or end never settled uses the raw point (raid: the rugged passage north to south)");
    Check(!ir.Edges.Any(e => e.RawEndpoints && e.Class != EdgeClass.Walk) && !ir.Edges.Any(e => e.RawEndpoints && e.NativeSuccesses < LegacyLearningImporter.RawMinNativeSuccesses),
        "RC169d: no raw end for Drop / Vault / Climb / Jump, nor for a WalkThrough walked fewer than 3 times");
    Check(ir.Edges.Count(e => Math.Abs(e.Entry.X) < 1f && Math.Abs(e.Entry.Z) < 1f) == 1, "RC169d: a raw record that repeats an imported Walk edge is not imported twice");
    Check(!LegacyLearningImporter.RepeatsWalkEdge(ir.Edges, new V3(0f, 0f, 4f), new V3(0f, 0f, 0f)), "RC169d: the reverse direction is a different edge");

    // 11.2 static pins
    string doors = Read("CoreV2", "Agent", "AgentDoors.cs");
    string drive = Method(doors, "private void DriveAtDoor(float now)");
    Check(drive.Contains("if (DoorPolicy.HandsOff(doorAction, DoorRequested)) return;") && drive.IndexOf("HandsOff") < drive.IndexOf("MotionDriver.Move"),
        "RC169d: while EFT's door interaction this agent started runs, the body gets no write at all");
    Check(Regex.Matches(doors, @"MotionDriver\.Stop\(").Count == 1 && Method(doors, "private void StopAtDoor(float now, bool force)").Contains("MotionDriver.Stop(lease, StopIntent.DoorInteraction)"),
        "RC169d: one stop site for doors (the stop before the open request and the stand-still both go through it)");
    string tick = Method(doors, "private DoorAction TickDoor(Player player, float now, out string failure)");
    Check(tick.IndexOf("StopAtDoor(now, true);") >= 0 && tick.IndexOf("StopAtDoor(now, true);") < tick.IndexOf("StartDoorInteraction") &&
          tick.Contains("door.GetAngle(EDoorState.Shut)") && tick.Contains("door.GetAngle(EDoorState.Open)") && tick.Contains("door.CurrentAngle"),
        "RC169d: the body stops before the open request; the leaf angle decides when the door is passable");
    string host = Read("CoreV2", "Host", "CoreV2Host.cs");
    Check(host.Contains("\"link.edges\"") && Method(host, "private static void PublishSome()").Contains("ReportEdges();") && host.Contains("importedRawEndpoints = r.ImportedRawEndpoints"),
        "RC169d: the log lists every imported edge with its result (link.edges)");
    Check(Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs").Contains("\"link.edges\""), "RC169d: link.edges is a summary event");
    string hint = Method(Read("CoreV2", "TestTools", "TestToolsHost.cs"), "private static void OnLinkKey(GameWorld world)");
    // RC169e migration: the event now also says where it measured from (camera or body)
    Check(hint.Contains("CoreV2Host.ImportedEdges") && hint.Contains("links = listed, unused") && hint.Contains("reason = e.Reason"), "RC169d: the F12 link key also names learned links nearby that bots cannot use, with the reason");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtime.Contains("DriveAtDoor") && !runtime.Contains("RawEndpoints") && !runtime.Contains("ReportEdges"), "RC169d: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 12. RC169e (raid 20261113-134318): Walk slides bounded to the line and exit-side completion, Walk -> Drop chain
//     links (the slope), portal-queue enrolment with the same-chain step before the queued one, link hint from the
//     camera, validator details and the Walk failure trace
// =====================================================================================================
{
    // 12.1 importer: the slope WalkThrough + DropDown become one Drop link
    string P(float x, float y, float z) => "{\"x\":" + x.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"y\":" + y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"z\":" + z.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
    string Rec(string kind, bool ss, bool se, float[] s, float[] e, int natives) =>
        "{\"Kind\":\"" + kind + "\",\"HasSettledStart\":" + (ss ? "true" : "false") + ",\"HasSettledEnd\":" + (se ? "true" : "false") +
        ",\"RawStart\":" + P(s[0], s[1], s[2]) + ",\"RawEnd\":" + P(e[0], e[1], e[2]) +
        (ss ? ",\"SettledStart\":" + P(s[0], s[1], s[2]) : "") + (se ? ",\"SettledEnd\":" + P(e[0], e[1], e[2]) : "") +
        ",\"NativeSuccessCount\":" + natives + ",\"FailedExecutions\":0,\"TraversalDuration\":1.0,\"Disabled\":false}";
    var recs = new[]
    {
        Rec("WalkThrough", false, false, new[] { -143.6f, 2.85f, 10.9f }, new[] { -141.8f, 2.99f, 11.0f }, 387),  // the slope walk (raw both ends)
        Rec("DropDown", false, false, new[] { -141.9f, 2.99f, 11.2f }, new[] { -139.1f, 0.81f, 11.2f }, 122),     // the slope drop
        Rec("WalkThrough", false, false, new[] { -143.6f, 2.85f, 10.9f }, new[] { -142.2f, 2.96f, 10.9f }, 5),   // a shorter copy of the walk
        Rec("WalkThrough", true, false, new[] { 60f, 0f, 0f }, new[] { 62f, 0f, 0f }, 9),                        // junction 1.7 m off the line
        Rec("DropDown", false, true, new[] { 62f, 0f, 0f }, new[] { 62f, -2f, 3f }, 9),
        Rec("WalkThrough", true, true, new[] { 70f, 0f, 0f }, new[] { 72f, 0f, 0f }, 5),                         // settled junction: two links
        Rec("DropDown", true, true, new[] { 72f, 0f, 0f }, new[] { 75f, -2f, 0f }, 5),
        Rec("WalkThrough", true, false, new[] { 80f, 0f, 0f }, new[] { 82f, 0f, 0f }, 2),                        // walked twice only
        Rec("DropDown", false, true, new[] { 82f, 0f, 0f }, new[] { 85f, -2f, 0f }, 10),
    };
    ImportResult ir = LegacyLearningImporter.Import("{\"Links\":[" + string.Join(",", recs) + "]}");
    var chains = ir.Edges.Where(e => e.Chain != null).ToList();
    Check(ir.ImportedChains == 1 && chains.Count == 1 && ir.Imported - ir.ImportedChains + ir.SkippedNoSettledPoints + ir.SkippedDisabled + ir.SkippedUnknownKind == ir.Read,
        "RC169e: one Walk -> Drop chain from the slope records (" + ir.ImportedChains + "); chains are counted apart from the records");
    var slope = chains[0];
    Check(slope.Kind == EdgeKind.DropDown && slope.Class == EdgeClass.Drop && slope.Chain == "walk+drop" &&
          Math.Abs(slope.Entry.X + 143.6f) < 1e-3f && Math.Abs(slope.Exit.X + 139.1f) < 1e-3f && slope.NativeSuccesses == 122 && slope.RawEndpoints,
        "RC169e: the slope link runs from the walk's start (-143.6, 2.85, 10.9) to the drop's end (-139.1, 0.81, 11.2), walks = the fewer of the two (122)");
    Check(slope.Id == ir.Edges.Max(e => e.Id) && ir.Edges.Where(e => e.Chain == null).All(e => e.Id < slope.Id),
        "RC169e: chain links are numbered after the settled and raw-end edges (their ids do not change)");
    Check(PublishPolicy.Eligibility(slope) == null && Math.Abs(slope.Axis.X - 0.998f) < 0.01f,
        "RC169e: the chain passes the learning gate as a Drop link; its axis is walk start to drop end");
    Check(!ir.Edges.Any(e => e.Chain != null && e.Entry.X > 50f),
        "RC169e: no chain when the junction is 1.7 m off the line, when both ends of the junction settled (two links already), or for a record walked fewer than 3 times");
    Check(LegacyLearningImporter.ChainJoins(new V3(-141.8f, 2.99f, 11.0f), new V3(-141.9f, 2.99f, 11.2f)) &&
          !LegacyLearningImporter.ChainJoins(new V3(0f, 0f, 0f), new V3(0.9f, 0f, 0f)) && !LegacyLearningImporter.ChainJoins(new V3(0f, 0f, 0f), new V3(0f, 0.6f, 0f)),
        "RC169e: a junction joins within 0.75 m and 0.5 m height");
    Check(LegacyLearningImporter.ChainStraight(new V3(0f, 0f, 0f), new V3(2f, 0f, 0.5f), new V3(4f, -2f, 0f)) &&
          !LegacyLearningImporter.ChainStraight(new V3(0f, 0f, 0f), new V3(2f, 0f, 0.7f), new V3(4f, -2f, 0f)) &&
          !LegacyLearningImporter.ChainStraight(new V3(0f, 0f, 0f), new V3(-0.5f, 0f, 0f), new V3(4f, -2f, 0f)),
        "RC169e: the junction must lie between the ends within 0.6 m of the line (the Drop executor walks a straight line)");
    Check(LegacyLearningImporter.RepeatsEdge(ir.Edges, EdgeClass.Drop, slope.Entry, slope.Exit) && !LegacyLearningImporter.RepeatsEdge(ir.Edges, EdgeClass.Walk, slope.Entry, slope.Exit),
        "RC169e: the shorter copy of the walk does not add a second slope link (same class, same ends)");

    // 12.2 Walk executor rules: slides bounded to the line, exit-side completion
    Check(!WalkPolicy.SlideOutward(0.3f, 0f, 1f, -1f, 0f) && WalkPolicy.SlideOutward(1.0f, 0f, 1f, -0.8f, 0.6f) && !WalkPolicy.SlideOutward(1.0f, 0f, 1f, 0.8f, 0.6f) &&
          WalkPolicy.SlideOutward(-1.0f, 0f, 1f, 0.8f, 0.6f) && !WalkPolicy.SlideOutward(1.0f, 0f, 1f, 0f, 1f),
        "RC169e: past 0.6 m off the line a slide leading further out is refused; inward and straight slides stay");
    Check(Math.Abs(WalkPolicy.LateralRate(0f, 1f, -1f, 0f) - 1f) < 1e-4f, "RC169e: lateral rate uses the corridor's sign (left positive, as Project)");
    // simulated #153: corridor 5.02 m north; between 3.5 and 4.5 m a rock face turns every step into a slide 50 degrees west
    float Sim(bool bounded)
    {
        float x = 0f, z = 0f, maxLat = 0f;
        for (int i = 0; i < 400 && z < 5.02f; i++)
        {
            WalkPolicy.Project(x, z, 0f, 0f, 0f, 5.02f, out float along, out float lateral, out float length);
            float tz = Math.Min(length, along + WalkPolicy.LookaheadMetres);
            float dx = 0f - x, dz = tz - z, dl = (float)Math.Sqrt(dx * dx + dz * dz);
            dx /= dl; dz /= dl;
            if (z > 3.5f && z < 4.5f)
            {
                float sx = -0.766f, sz = 0.643f;   // the slide the wall gives (west = left, positive lateral)
                if (bounded && WalkPolicy.SlideOutward(lateral, 0f, 1f, sx, sz))
                {
                    float rz = Math.Min(length, along + WalkPolicy.RecentreLookaheadMetres), rx = 0f - x, rl = (float)Math.Sqrt(rx * rx + (rz - z) * (rz - z));
                    dx = rx / rl; dz = (rz - z) / rl * 0.3f;   // the rock lets little through toward the line
                }
                else { dx = sx; dz = sz; }
            }
            x += dx * 0.05f; z += dz * 0.05f;
            maxLat = Math.Max(maxLat, Math.Abs(x));
        }
        return maxLat;
    }
    float unbounded = Sim(false), bounded = Sim(true);
    Check(unbounded > 0.9f && bounded <= WalkPolicy.SlideLateralMetres + 0.06f,
        "RC169e: simulated rock face: free sliding drifts " + Math.Round(unbounded, 2) + " m off the line, bounded sliding " + Math.Round(bounded, 2) + " m");
    Check(WalkPolicy.ExitSideReached(4.2f, 5.02f, 1.2f, 1.6f) && !WalkPolicy.ExitSideReached(3.0f, 5.02f, 1.2f, 1.6f) &&
          !WalkPolicy.ExitSideReached(4.2f, 5.02f, float.PositiveInfinity, 1.6f) && !WalkPolicy.ExitSideReached(4.2f, 5.02f, 6f, 1.6f) &&
          WalkPolicy.ExitSideReached(4.2f, 5.02f, 2.9f, 0.5f),
        "RC169e: a walk stalled in its last quarter completes when the plain NavMesh reaches the settle point within max(3, 1.5 x distance + 1) m");
    Check(WalkPolicy.ExitSideCandidate("noProgress") && WalkPolicy.ExitSideCandidate("lateralDrift") && !WalkPolicy.ExitSideCandidate("fellBelowCorridor") && !WalkPolicy.ExitSideCandidate(null),
        "RC169e: only noProgress and lateralDrift may become an exit-side completion");

    // 12.3 portal-queue enrolment with the same-chain step before the queued one (legacy followers)
    Check(BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(true, false, -2.47, 1.23, -0.12),
        "RC169e: raid: Leon 2.5 m before the slope walk's exit, same chain, not crossed: enrolled with #198 then #117 (was #117 alone)");
    Check(!BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(true, false, 0.3, 1.5, 0) &&
          !BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(false, false, -2.47, 1.23, -0.12) &&
          !BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(true, true, -2.47, 1.23, -0.12) &&
          !BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(true, false, -2.47, 5.5, 0) &&
          !BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(true, false, -2.47, 1.23, 1.0) &&
          !BotTraversal.Core.FollowerCapabilityPassagePolicy.EnrolWithPredecessor(true, false, double.NaN, 1.23, 0),
        "RC169e: no prefix past the step's exit, across chains, after this bot crossed it, beyond 5 m or 0.65 m height, or for bad numbers");

    // 12.4 static pins
    string walk = Read("CoreV2", "Agent", "WalkExecutor.cs");
    string constrain = Method(walk, "private Vector3 Constrain(Player player, Vector3 pos, Vector3 delta)");
    // RC169f migration: the lateral is measured from the lane segment (0 while the body still walks to the lane's start)
    Check(constrain.Contains("WalkPolicy.SlideOutward(laneLateral, axis.x, axis.z, slide.x, slide.z)") &&
          constrain.IndexOf("SlideOutward") < constrain.IndexOf("Slides++") && constrain.Contains("return Recentre(pos, dir);"),
        "RC169e: the Walk executor refuses an outward slide before it counts one, and steers back to the line");
    string wtick = Method(walk, "internal ExecutorStatus Tick(Player player, float now, out Vector3 direction)");
    Check(wtick.IndexOf("OnExitSide(pos, along, toEnd)") >= 0 && wtick.IndexOf("OnExitSide(pos, along, toEnd)") < wtick.IndexOf("FailureReason = failure") &&
          walk.Contains("NavMesh.AllAreas & ~Topology.LinkRules.AllAreasMask"),
        "RC169e: before a walk fails it checks the exit side on the plain NavMesh (the links themselves hidden)");
    // RC170 migration: the Walk trace only for the Walk class; Vault/Climb completions come from its executor (RC171 migration: Jump too)
    Check(Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("walk = !inside || edgeClass != EdgeClass.Walk ? null : WalkTrace()") &&
          Read("CoreV2", "Agent", "AgentHost.cs").Contains("completion = edgeClass == EdgeClass.Drop ? null : edgeClass == EdgeClass.VaultClimb ? vault.Completion : edgeClass == EdgeClass.Jump ? jump.Completion : exec.Completion"),
        "RC169e: v2.agent.failure carries the Walk trace (lateral, slides, the last wall hit) for a failure inside the crossing; v2.agent.result says how a walk completed");
    string validator = Read("CoreV2", "Knowledge", "EdgeValidator.cs");
    Check(validator.Contains("e.ReasonDetail = stagingDetail") && validator.Contains("e.ReasonDetail = settleDetail") && validator.Contains("e.ReasonDetail = OffDetail(entry)"),
        "RC169e: the validator records what it measured for a rejected link");
    string host = Read("CoreV2", "Host", "CoreV2Host.cs");
    Check(host.Contains("chain = e.Chain, detail = published ? null : e.ReasonDetail") && host.Contains("importedChains = r.ImportedChains"),
        "RC169e: link.edges and link.import carry the chain and the validator detail");
    string hint = Method(Read("CoreV2", "TestTools", "TestToolsHost.cs"), "private static void OnLinkKey(GameWorld world)");
    Check(hint.Contains("Vector3 here = cam != null ? cam.transform.position : me.Position;") && hint.Contains("PrivateLinkPublisher.Nearest(here,") &&
          hint.Contains("Vector3.Distance(entry, here)") && !hint.Contains("Distance(entry, me.Position)"),
        "RC169e: the F12 link key measures from the camera (free camera included), not the body");
    string coord = Read("Core", "FollowerCapabilityCoordinationHost.cs");
    Check(coord.Contains("var prefix=CapabilityEnrolmentPrefix(m,step,otherBot,out var chain);") &&
          coord.Contains("RegisterCapabilityLocalMission(otherBot,prefix,CloneCapabilityReplayStep(step),\"portalQueueEnrollment\",chain);") &&
          Method(coord, "private static FollowerRouteMissionStep? CapabilityEnrolmentPrefix(FollowerRouteMission m,FollowerRouteMissionStep step,BotOwner otherBot,out object? chain)")
              .Contains("FollowerCapabilityPassagePolicy.EnrolWithPredecessor("),
        "RC169e: portal-queue enrolment adds the same-chain step the follower has not crossed");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtime.Contains("CapabilityEnrolmentPrefix") && !runtime.Contains("EnrolWithPredecessor") && !runtime.Contains("SlideOutward") && !runtime.Contains("ImportChains"),
        "RC169e: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 13. RC169f (raid 20261113-151137): the Walk executor follows the learned lane (the legacy WalkThrough contract):
//     entry first, gates at sharp vertices, pure pursuit between. #153 failed 7 of 8 on a straight line that led the
//     body up the wrong side of a concrete fence; the legacy follower on the recorded lane crossed 4 of 4.
// =====================================================================================================
{
    // 13.1 the lane kept with a Walk edge (WalkLane.Build)
    V3 E153 = new V3(-152.30f, 1.05f, -47.90f), X153 = new V3(-151.50f, 1.30f, -43.30f);
    V3 RS153 = new V3(-151.91f, 1.02f, -47.80f), RE153 = new V3(-151.64f, 1.27f, -43.88f);
    var S153 = new List<V3> { RS153, new V3(-151.53f, 1.57f, -45.12f), RE153 };
    List<V3> lane153 = WalkLane.Build(E153, X153, RS153, RE153, S153);
    Check(lane153.Count == 5 && Math.Abs(lane153[1].X + 151.91f) < 1e-3f && Math.Abs(lane153[2].Z + 45.12f) < 1e-3f && Math.Abs(lane153[4].Z + 43.30f) < 1e-3f &&
          Math.Abs(WalkLane.PlanarLength(lane153) - 4.95f) < 0.05f && WalkLane.HasShape(lane153),
        "RC169f: #153's lane from the learning record: settled start, raw start (-151.91, -47.80), the corridor sample, raw end, settled end (4.95 m; the straight span is 4.67 m)");
    V3 nan = new V3(float.NaN, float.NaN, float.NaN);
    Check(WalkLane.Build(E153, X153, nan, nan, null).Count == 2 && !WalkLane.HasShape(WalkLane.Build(E153, X153, nan, nan, null)),
        "RC169f: a record without raw ends or samples keeps the straight walk (entry, exit)");
    var junk = new List<V3> { new V3(-148.0f, 1.1f, -46f), new V3(-151.7f, 5.0f, -46f), new V3(-151.6f, 1.3f, -45f), new V3(-151.8f, 1.2f, -46.5f), new V3(-151.6f, 1.3f, -44.95f) };
    List<V3> cleaned = WalkLane.Build(E153, X153, nan, nan, junk);
    Check(cleaned.Count == 3 && Math.Abs(cleaned[1].Z + 45f) < 1e-3f,
        "RC169f: lane samples 2.5 m off the entry-exit line, 2 m off its height, behind the last sample or within 0.15 m of it are dropped");
    var loop = new List<V3>();
    for (int i = 0; i < 5; i++) loop.Add(new V3(-151.9f + (i % 2 == 0 ? 2.0f : -2.0f), 1.1f, -47.5f + i * 1.0f));   // 4 m side to side every metre
    Check(WalkLane.Build(E153, X153, nan, nan, loop).Count == 2, "RC169f: a lane more than twice the straight span (plus 2 m) falls back to the straight walk");
    var many = new List<V3>();
    for (int i = 1; i < 60; i++) many.Add(new V3(0f, 0f, i * 0.2f));
    List<V3> capped = WalkLane.Build(new V3(0f, 0f, 0f), new V3(0f, 0f, 12f), nan, nan, many);
    Check(capped.Count <= WalkLane.MaxPoints && capped[0].Z == 0f && capped[capped.Count - 1].Z == 12f, "RC169f: at most 24 lane points; the ends stay");

    Check(Math.Abs(WalkLane.WalkSpan(5.02f, lane153) - (5.02f + (WalkLane.PlanarLength(lane153) - 4.67f) + 1.5f)) < 0.02f && WalkLane.WalkSpan(3f, null) == 4.5f &&
          AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1.62f, WalkLane.WalkSpan(5.02f, lane153), 0f) > AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1.62f, 5.02f, 0f) + 1.5f,
        "RC169f: the Walk time limit counts the lane's extra length and the walk to its start (#153: " +
        Math.Round(AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1.62f, WalkLane.WalkSpan(5.02f, lane153), 0f), 1) + " s, was " +
        Math.Round(AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Walk, 1.62f, 5.02f, 0f), 1) + " s)");

    // 13.2 importer keeps the lane for Walk-class edges only
    string P(V3 v) => "{\"x\":" + v.X.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"y\":" + v.Y.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"z\":" + v.Z.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
    string RecL(string kind, V3 ss, V3 se, V3 rs, V3 re, List<V3> samples, int natives) =>
        "{\"Kind\":\"" + kind + "\",\"HasSettledStart\":true,\"HasSettledEnd\":true,\"SettledStart\":" + P(ss) + ",\"SettledEnd\":" + P(se) +
        ",\"RawStart\":" + P(rs) + ",\"RawEnd\":" + P(re) + ",\"CorridorSamples\":[" + string.Join(",", samples.Select(P)) + "]" +
        ",\"NativeSuccessCount\":" + natives + ",\"FailedExecutions\":0,\"TraversalDuration\":1.6,\"Disabled\":false}";
    ImportResult ir = LegacyLearningImporter.Import("{\"Links\":[" + string.Join(",", new[]
    {
        RecL("WalkThrough", E153, X153, RS153, RE153, S153, 27),
        RecL("DropDown", new V3(10f, 2f, 0f), new V3(12f, 0f, 0f), new V3(10.2f, 2f, 0f), new V3(11.8f, 0f, 0f), new List<V3> { new V3(11f, 1f, 0.5f) }, 6),
        RecL("WalkThrough", new V3(20f, 0f, 0f), new V3(20f, 0f, 3f), new V3(20f, 0f, 0f), new V3(20f, 0f, 3f), new List<V3> { new V3(20f, 0f, 0f), new V3(20f, 0f, 3f) }, 5),
    }) + "]}");
    Check(ir.Imported == 3 && ir.ImportedLanes == 1 && ir.Edges[0].Lane.Count == 5 && ir.Edges[1].Lane == null && ir.Edges[2].Lane.Count == 2 &&
          Math.Abs(ir.Edges[0].Entry.X - E153.X) < 1e-3f && Math.Abs(ir.Edges[0].Exit.Z - X153.Z) < 1e-3f,
        "RC169f: the importer keeps the lane of Walk-class edges (entry and exit unchanged); Drop edges have none; a two-sample record stays straight");

    // 13.3 lane rules
    float[] F(float x, float y, float z) => new[] { x, y, z };
    var runtime153 = new List<float[]> { F(-152.3f, 1.05f, -47.9f) };                       // staging = settled start in the raid
    foreach (V3 v in lane153) runtime153.Add(F(v.X, v.Y, v.Z));
    runtime153.Add(F(-151.24f, 1.22f, -42.99f));                                            // settle
    Lane L = LanePolicy.Create(runtime153);
    Check(L.Count == 6 && Math.Abs(L.Total - 5.36f) < 0.06f && L.Gate[1] && !L.Gate[2] && !L.Gate[3] && !L.Gate[4] && LanePolicy.NextGate(L, 1) == 1 && LanePolicy.NextGate(L, 2) == -1,
        "RC169f: the walked lane of #153: staging equal to the entry is one point; one gate, at the raw start where the lane turns 68 degrees north (" + Math.Round(LanePolicy.TurnDegrees(L, 1)) + ")");
    Check(Math.Abs(LanePolicy.TurnDegrees(L, 1) - 68f) < 2f && LanePolicy.TurnDegrees(L, 0) == 0f && LanePolicy.TurnDegrees(L, 5) == 0f,
        "RC169f: turn angle at interior vertices only");
    Lane sharpEnd = LanePolicy.Create(new List<float[]> { F(0f, 0f, 0f), F(0f, 0f, 3f), F(0.8f, 0f, 3.2f) });
    Check(LanePolicy.TurnDegrees(sharpEnd, 1) > 60f && !sharpEnd.Gate[1], "RC169f: no gate within 1 m of the lane's end (the completion rule decides there)");
    Lane straight = LanePolicy.Create(new List<float[]> { F(0f, 0f, 0f), F(0.05f, 0f, 0f), F(10f, 1f, 0f) });
    Check(straight.Count == 2 && Math.Abs(straight.Total - 10f) < 1e-3f, "RC169f: points within 0.15 m are one point");
    LanePolicy.Projection pr = LanePolicy.Project(straight, 0, 0, 3f, 2f);
    WalkPolicy.Project(3f, 2f, 0f, 0f, 10f, 0f, out float wAlong, out float wLat, out _);
    Check(Math.Abs(pr.Arc - wAlong) < 1e-3f && Math.Abs(pr.Lateral - wLat) < 1e-3f && pr.Segment == 0 && Math.Abs(pr.Distance - 2f) < 1e-3f,
        "RC169f: on a straight lane the projection equals WalkPolicy.Project (arc, signed lateral)");
    LanePolicy.Projection behind = LanePolicy.Project(straight, 0, 0, -1f, 0.5f), past = LanePolicy.Project(straight, 0, 0, 10.4f, 0f);
    Check(behind.Arc < 0f && Math.Abs(past.Arc - 10.4f) < 1e-3f, "RC169f: the arc runs behind the first allowed segment and up to 0.6 m past the last allowed one");
    LanePolicy.Projection window = LanePolicy.Project(L, 0, 0, -151.6f, -45.5f), free = LanePolicy.Project(L, 0, L.Count - 2, -151.6f, -45.5f);
    Check(window.Segment == 0 && free.Segment == 1 && free.Distance < 0.15f, "RC169f: the projection only uses the allowed segments (up to the next gate)");
    LanePolicy.PointAt(straight, 5f, out float mx, out float my, out float mz);
    LanePolicy.PointAt(straight, 10.3f, out float ex, out float ey, out _);
    Check(Math.Abs(mx - 5f) < 1e-3f && Math.Abs(my - 0.5f) < 1e-3f && mz == 0f && Math.Abs(ex - 10.3f) < 1e-3f && Math.Abs(ey - 1f) < 1e-3f,
        "RC169f: lane point at an arc (height interpolated; past the end it runs on along the last segment)");
    Check(LanePolicy.GatePassed(0.29f, 0f, 1f, 2f) && !LanePolicy.GatePassed(0.5f, 0.9f, 1f, 0.1f) && LanePolicy.GatePassed(0.5f, 1.2f, 1f, 0.4f) && !LanePolicy.GatePassed(0.6f, 1.2f, 1f, 0.5f),
        "RC169f: a gate is passed within 0.3 m of the vertex, or 0.15 m past it along the lane within 0.45 m of the lane");
    Check(LanePolicy.EntryGateNeeded(-0.3f, 0.2f, 0.92f) && LanePolicy.EntryGateNeeded(0.5f, 0.8f, 0.95f) && !LanePolicy.EntryGateNeeded(0.5f, 0.3f, 0.6f) && !LanePolicy.EntryGateNeeded(-0.3f, 0.2f, 0.4f),
        "RC169f: the body walks to the lane's start first unless it is within 0.45 m of it or already in the lane mouth");
    Check(LanePolicy.TargetArc(0.2f, 1f, 0.4f, 5f) == 0.4f && LanePolicy.TargetArc(0.2f, 1f, float.NaN, 5f) == 1.2f && LanePolicy.TargetArc(4.8f, 1f, float.NaN, 5f) == 5.3f && LanePolicy.TargetArc(-1f, 1f, float.NaN, 5f) == 1f,
        "RC169f: pure pursuit target: lookahead, never past the next gate, 0.3 m past the end");

    // 13.4 simulated #153: a fence 0.3 m thick from z -47.35 north along x -152.4, body radius 0.3, takeover 0.9 to 1.1 m from staging
    const float bx0 = -152.85f, bx1 = -151.95f, bz0 = -47.65f, bz1 = -39.7f;   // the fence grown by the body radius
    bool Inside(float x, float z) => x > bx0 && x < bx1 && z > bz0 && z < bz1;
    (bool done, float westmostNorth, float x, float z) Walk(float x, float z, bool useLane)
    {
        float sx = -152.3f, sz = -47.9f, tx = -151.24f, tz = -42.99f;
        var f = new LaneFollower();
        f.Begin(L, x, z);
        float westmost = float.PositiveInfinity;
        for (int i = 0; i < 900; i++)
        {
            float toEnd = (float)Math.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z));
            float gx, gz;
            if (useLane)
            {
                LanePolicy.Projection p = f.Locate(x, z);
                if (toEnd <= WalkPolicy.CompleteMetres || (f.Open && WalkPolicy.IsComplete(toEnd, p.Arc, L.Total, Math.Abs(p.Lateral)))) return (true, westmost, x, z);
                f.Target(p.Arc, WalkPolicy.LookaheadMetres, out gx, out gz);
            }
            else
            {
                WalkPolicy.Project(x, z, sx, sz, tx, tz, out float along, out float lateral, out float length);
                if (WalkPolicy.IsComplete(toEnd, along, length, Math.Abs(lateral))) return (true, westmost, x, z);
                float a = WalkPolicy.PursuitAlong(along, length);
                gx = sx + (tx - sx) / length * a; gz = sz + (tz - sz) / length * a;
            }
            float dx = gx - x, dz = gz - z, dl = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dl < 1e-4f) break;
            dx = dx / dl * 0.05f; dz = dz / dl * 0.05f;
            if (!Inside(x + dx, z + dz)) { x += dx; z += dz; }
            else if (!Inside(x + dx, z)) x += dx;
            else if (!Inside(x, z + dz)) z += dz;
            if (z > -47.3f && (!useLane || !f.EntryPending)) westmost = Math.Min(westmost, x);   // on the lane: once the start is reached
        }
        return (false, westmost, x, z);
    }
    var oldWalk = Walk(-153.0f, -47.3f, false);
    Check(!oldWalk.done && oldWalk.x <= bx0 + 0.01f && oldWalk.z > -46f,
        "RC169f: simulated fence, the RC169e straight line from a takeover 0.92 m north-west of staging: the body ends west of the fence at (" + Math.Round(oldWalk.x, 2) + ", " + Math.Round(oldWalk.z, 2) + ") and never completes (the raid: 7 of 8)");
    var newWalk = Walk(-153.0f, -47.3f, true);
    Check(newWalk.done && newWalk.westmostNorth >= bx1 - 0.01f,
        "RC169f: the same takeover on the lane: reaches the staging point, passes the gate at the raw start, and walks up the east side (never west of x " + Math.Round(newWalk.westmostNorth, 2) + " north of the fence end)");
    int crossed = 0, tried = 0;
    string missed = "";
    for (int k = 0; k < 16; k++)
    {
        double ang = k * Math.PI / 8;
        foreach (float radius in new[] { 0.9f, 1.07f, 1.6f })
        {
            float x0 = -152.3f + radius * (float)Math.Cos(ang), z0 = -47.9f + radius * (float)Math.Sin(ang);
            if (Inside(x0, z0)) continue;
            tried++;
            var w = Walk(x0, z0, true);
            if (w.done && w.westmostNorth >= bx1 - 0.01f) crossed++;
            else missed += " (" + Math.Round(x0, 2) + ", " + Math.Round(z0, 2) + ") -> " + (w.done ? "done" : "stuck") + " at (" + Math.Round(w.x, 2) + ", " + Math.Round(w.z, 2) + ") westmost " + Math.Round(w.westmostNorth, 2) + ";";
        }
    }
    Check(tried >= 30 && crossed == tried, "RC169f: takeovers all around the staging point (0.9 to 1.6 m): " + crossed + " of " + tried + " cross on the east side" + missed);
    // a straight two-point lane behaves as before from the lane mouth, and walks to the start first from the side
    Lane two = LanePolicy.Create(new List<float[]> { F(0f, 0f, 0f), F(0f, 0f, 5f) });
    var mouth = new LaneFollower(); mouth.Begin(two, 0.2f, 0.4f);
    var side = new LaneFollower(); side.Begin(two, 1.0f, 0.5f);
    side.Target(0.5f, 1f, out float stx, out float stz);
    mouth.Target(0.4f, 1f, out float mtx, out float mtz);
    Check(!mouth.EntryPending && mouth.Open && mtx == 0f && Math.Abs(mtz - 1.4f) < 1e-3f && side.EntryPending && stx == 0f && stz == 0f && side.Progress(1.0f, 0.5f, 0.5f) < 0f,
        "RC169f: a straight lane: from the lane mouth pure pursuit as before; from 1 m to the side the body walks to the start first");

    // 13.5 static pins
    string walk = Read("CoreV2", "Agent", "WalkExecutor.cs");
    Check(walk.Contains("follower.Begin(lane, position.x, position.z)") && walk.Contains("follower.Locate(pos.x, pos.z)") && walk.Contains("follower.Target(along, lookahead, out float x, out float z)") &&
          !walk.Contains("WalkPolicy.Project(") && !walk.Contains("WalkPolicy.PursuitAlong("),
        "RC169f: the Walk executor steers by the lane follower only (no straight-line projection left)");
    Check(walk.Contains("follower.Open && WalkPolicy.IsComplete(toEnd, along, length, absLateral)"),
        "RC169f: the end-of-lane completion needs the entry and every gate behind the body");
    string hostText = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(hostText.Contains("WalkLane.WalkSpan(Planar(staging, settle), edge.Lane)"), "RC169f: the agent's Execute time limit uses the lane span");
    Check(hostText.Contains("exec.Begin(staging, settle, edge?.Lane, Bot.Position, now, Bot.GetPlayer);") && hostText.Contains("entryGate = exec.EntryGateAtBegin"),
        "RC169f: the agent hands the edge's lane to the executor and logs it at the takeover (v2.agent.crossing lane)");
    Check(walk.Contains("CheckLane(player);") && hostText.Contains("blockedSegment = exec.LaneBlockedSegment") && !Method(walk, "private void CheckLane(Player player)").Contains("FailureReason"),
        "RC169f: the lane is swept once at the takeover and a blocked segment is logged with its collider (diagnostic only: it does not fail the walk)");
    Check(Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("lane = new { points = exec.LanePoints, segment = exec.LaneSegment"),
        "RC169f: a Walk failure says where on the lane it stopped");
    string graph = Read("CoreV2", "Knowledge", "TraversalGraph.cs");
    Check(Regex.Matches(graph, @"Lane = LaneOf\(link, kind, entry, exit\)").Count == 2 && graph.Contains("\"CorridorSamples\""),
        "RC169f: both import passes (settled and raw-end) keep the lane");
    Check(Read("CoreV2", "Host", "CoreV2Host.cs").Contains("lane = e.Lane != null ? e.Lane.Count : 0") && Read("CoreV2", "Host", "CoreV2Host.cs").Contains("importedLanes = r.ImportedLanes"),
        "RC169f: link.edges and link.import report the lanes");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtime.Contains("LaneFollower") && !runtime.Contains("WalkLane") && !runtime.Contains("LanePolicy"), "RC169f: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 14. RC169g (raid 20261113-163008): #153 crossed 8 of 8 takeovers, but all 4 bots that queued failed before the
//     takeover (approachStalled 1.5 m west of the staging point). Queue / Approach steered one straight line and the
//     wait spot was behind the staging point along the axis, in the pocket west of the wall by the narrow gap.
//     Now: NavMesh corners (NavRoute), wait spots on the arrival route first, every spot reachable without a detour.
// =====================================================================================================
{
    // 14.1 route follower (pure)
    var r = new NavRoute();
    r.Set(new List<V3> { new V3(0f, 0f, 0f), new V3(0.02f, 0f, 0f), new V3(0f, 0f, 3f), new V3(2f, 0f, 3f) }, true);
    Check(r.Count == 3 && r.Valid && r.FromNavMesh && r.Index == 1 && Math.Abs(r.Length - 5.02f) < 0.03f,
        "RC169g: a route keeps its corners (points within 0.05 m are one), starts at the first corner after the body");
    V3 t0 = r.Target(0f, 1f);
    V3 t1 = r.Target(0.1f, 2.8f);
    Check(t0.Z == 3f && t0.X == 0f && t1.X == 2f && r.Index == 2 && Math.Abs(r.Remaining(0.1f, 2.8f) - 1.91f) < 0.02f,
        "RC169g: the target moves to the next corner within 0.35 m; metres left run along the rest of the route");
    V3 tEnd = r.Target(2.0f, 3.0f);
    Check(tEnd.X == 2f && r.Index == 2, "RC169g: the last corner is never skipped");
    var empty = new NavRoute(); empty.Set(null, true);
    Check(!empty.Valid && !empty.FromNavMesh && float.IsNaN(empty.Remaining(0f, 0f)), "RC169g: no points, no route");
    Check(NavRoute.Reachable(4.5f, 3.42f) && NavRoute.Reachable(6.1f, 3.42f) && !NavRoute.Reachable(6.2f, 3.42f) && !NavRoute.Reachable(float.NaN, 3f) && NavRoute.Reachable(1f, 0f) && !NavRoute.Reachable(1.1f, 0f),
        "RC169g: a spot is reachable when the NavMesh path is at most 1.5 x the straight distance + 1 m");
    var poly = new List<V3> { new V3(0f, 0f, 0f), new V3(0f, 0f, 3f), new V3(2f, 1f, 3f) };
    Check(NavRoute.PointBack(poly, 1f, out V3 b1) && Math.Abs(b1.X - 1f) < 1e-3f && Math.Abs(b1.Z - 3f) < 1e-3f && Math.Abs(b1.Y - 0.5f) < 1e-3f &&
          NavRoute.PointBack(poly, 2.5f, out V3 b2) && Math.Abs(b2.X) < 1e-3f && Math.Abs(b2.Z - 2.5f) < 1e-3f && !NavRoute.PointBack(poly, 6f, out _) && !NavRoute.PointBack(null, 1f, out _),
        "RC169g: a point some metres back from the end of a polyline (walking back along it); false past its start");
    Check(WaitSpotPolicy.ArrivalSpot(poly, 0, out V3 a0) && Math.Abs(a0.X - 0.8f) < 1e-3f && WaitSpotPolicy.ArrivalSpot(poly, 1, out V3 a1) && Math.Abs(a1.Z - 2.8f) < 1e-3f && a1.X == 0f,
        "RC169g: arrival-route wait spots are 1.2 + 1.0 k m back along the route, single file (no stagger)");

    // 14.2 simulated #153 line (raid coordinates): staging (-152.3, -47.9), settle (-151.24, -42.99). Obstacles grown by
    //      the body radius: the fence east of the gap (as in 13.4), and the L-shaped wall west of the gap whose inner
    //      corner is where all 4 queued bots stopped, (-153.81, -48.0).
    var S = new V3(-152.3f, 1.05f, -47.9f);
    var X = new V3(-151.24f, 1.22f, -42.99f);
    bool Blocked(float x, float z) =>
        (x > -152.85f && x < -151.95f && z > -47.65f && z < -39.7f) ||      // fence east of the gap
        (x > -153.75f && x < -153.05f && z > -53.0f && z < -47.5f) ||       // wall west of the gap (north-south)
        (x > -156.0f && x <= -153.05f && z > -48.0f && z < -47.5f);         // its east-west arm (the pocket's north side)
    // what the queued bots logged: index 1, the axis spot
    V3 axisRaw = WaitSpotPolicy.Spot(S, X - S, 2);
    var axisSpot = new V3(-153.8f, 1.29f, -50.97f);                                        // logged v2.agent.waitSpot, index 1
    Check((axisSpot - axisRaw).PlanarLength <= 0.6f && !Blocked(axisSpot.X, axisSpot.Z) && axisSpot.X < -153.75f && axisSpot.Z < -48.0f,
        "RC169g: the logged wait spot (-153.80, -50.97) is the RC169 axis candidate k2 (" + Math.Round(axisRaw.X, 2) + ", " + Math.Round(axisRaw.Z, 2) +
        ") snapped onto the NavMesh, inside the pocket west of the wall");
    (bool arrived, float x, float z, bool stalled) Drive(float x, float z, NavRoute? route)
    {
        float best = float.PositiveInfinity; int bestAt = 0; bool stall = false;
        for (int i = 0; i < 1200; i++)
        {
            float dx0 = S.X - x, dz0 = S.Z - z;
            if (Math.Sqrt(dx0 * dx0 + dz0 * dz0) <= AgentStateMachine.ApproachArriveMetres) return (true, x, z, stall);
            V3 g = route != null ? route.Target(x, z) : S;
            float left = route != null ? route.Remaining(x, z) : (float)Math.Sqrt(dx0 * dx0 + dz0 * dz0);
            if (left < best - AgentStateMachine.ApproachProgressMetres) { best = left; bestAt = i; }
            if (i - bestAt > 37) stall = true;                       // 0.75 s at 2.5 m/s in 0.05 m steps
            float dx = g.X - x, dz = g.Z - z, dl = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dl < 1e-4f) break;
            dx = dx / dl * 0.05f; dz = dz / dl * 0.05f;
            Must(!Blocked(x, z), () => "the simulated body never stands inside a wall");
            if (!Blocked(x + dx, z + dz)) { x += dx; z += dz; }
            else if (!Blocked(x + dx, z)) x += dx;
            else if (!Blocked(x, z + dz)) z += dz;
        }
        return (false, x, z, stall);
    }
    var oldApproach = Drive(axisSpot.X, axisSpot.Z, null);
    Check(!oldApproach.arrived && oldApproach.stalled && Math.Abs(oldApproach.x + 153.8f) < 0.1f && Math.Abs(oldApproach.z + 48.0f) < 0.1f,
        "RC169g: simulated, the RC169 straight approach from that spot slides north along the wall and stops in the corner at (" +
        Math.Round(oldApproach.x, 2) + ", " + Math.Round(oldApproach.z, 2) + ") - the raid's (-153.81, -48.0), approachStalled");
    // the NavMesh path from staging to the pocket goes round the wall's south end: a detour
    var around = new List<V3> { S, new V3(-153.0f, 1f, -53.3f), new V3(-153.8f, 1f, -53.3f), axisSpot };
    float aroundLength = WalkLane.PlanarLength(around), straightToAxis = (axisSpot - S).PlanarLength;
    Check(!NavRoute.Reachable(aroundLength, straightToAxis),
        "RC169g: that spot is refused: the path from the staging point is " + Math.Round(aroundLength, 1) + " m for " + Math.Round(straightToAxis, 1) + " m straight (a wall between)");
    // the route the bots arrived by (north-west, through the gap), as BotMover corners ending at the staging point
    var arrival = new List<V3> { new V3(-156.0f, 1.2f, -44.5f), new V3(-153.0f, 1.1f, -47.0f), new V3(-152.95f, 1.1f, -47.75f), S };
    int spotsOk = 0;
    string spotLog = "";
    for (int k = 0; k < 4; k++)
    {
        if (!WaitSpotPolicy.ArrivalSpot(arrival, k, out V3 w)) continue;
        // the NavMesh path from staging back to an arrival spot is the arrival route itself
        var back = new List<V3> { S };
        float need = WaitSpotPolicy.FirstBackMetres + WaitSpotPolicy.SpacingMetres * k, run = 0f;
        for (int i = arrival.Count - 2; i >= 0; i--)
        {
            float seg = (arrival[i] - arrival[i + 1]).PlanarLength;
            if (run + seg >= need) break;
            run += seg; back.Add(arrival[i]);
        }
        back.Add(w);
        if (Blocked(w.X, w.Z) || !NavRoute.Reachable(WalkLane.PlanarLength(back), (w - S).PlanarLength)) continue;
        // walk from the spot to the staging point along the corners NavMesh would give (the arrival route forward)
        var forward = new List<V3>(back); forward.Reverse();
        var route = new NavRoute(); route.Set(forward, true);
        var go = Drive(w.X, w.Z, route);
        if (go.arrived && !go.stalled) spotsOk++;
        spotLog += " k" + k + " (" + Math.Round(w.X, 2) + ", " + Math.Round(w.Z, 2) + ")" + (go.arrived ? "" : " stuck");
    }
    Check(spotsOk == 4,
        "RC169g: simulated, the first four arrival-route spots are reachable from the staging point and each bot walks back through the gap along the corners, arriving within 0.45 m without an approach stall:" + spotLog);
    // a direct route (no wall) behaves as the straight line did
    var direct = new NavRoute(); direct.Set(new List<V3> { new V3(-152.3f, 1f, -50.5f), S }, true);
    var directGo = Drive(-152.3f, -50.5f, direct);
    var straightGo = Drive(-152.3f, -50.5f, null);
    Check(directGo.arrived && straightGo.arrived && Math.Abs(directGo.x - straightGo.x) < 1e-3f && Math.Abs(directGo.z - straightGo.z) < 1e-3f,
        "RC169g: with nothing in between, the two-corner route is the old straight approach");

    // 14.3 static pins
    string crowd = Read("CoreV2", "Agent", "AgentCrowd.cs");
    string approach = Method(crowd, "private void TickApproach(ref AgentStateMachine.Input input, float now)");
    Check(approach.Contains("Vector3 target = RouteTarget(p, approachVia ?? staging);") && approach.Contains("float left = ApproachLeft(p);") &&
          // RC173x migration: the route measure is one of two (ApproachProgressPolicy: route metres left or straight distance)
          // (was: approach.Contains("if (left < approachBest - AgentStateMachine.ApproachProgressMetres)"))
          approach.Contains("var gain = ApproachProgressPolicy.Step(ref approachBest, left, ref approachBestStraight, d);") && approach.Contains("PlanRoute(p, staging);"),
        "RC169g: Approach steers to the next NavMesh corner and measures progress along the route (re-planned after the restage point)");
    Check(Method(crowd, "private void EnterApproach(float now, Vector3? via, float arrive)").Contains("PlanRoute(p, via ?? staging);"),
        "RC169g: every Approach (admitted, retry, restage) plans its route first");
    string wait = Method(crowd, "private void MoveToWaitSpot(float now)");
    // RC173i migration: the call passes the lead-in lane to keep out of (was "TryGetWaitSpot(edge, queueIndex, ArrivalRoute(), out Vector3 spot, ...")
    // RC173n migration: the lane to keep out of comes from WaitAvoid() - also past the own Jump run-up (was "..., ArrivalRoute(), inOtherLane ? avoidLane : null, out Vector3 spot, ...")
    Check(wait.Contains("Vector3 to = RouteTarget(p, waitSpot.Value) - p;") && !wait.Contains("Vector3 to = waitSpot.Value - p;") &&
          wait.Contains("WaitSpotPlanner.TryGetWaitSpot(edge, queueIndex, ArrivalRoute(), WaitAvoid(), out Vector3 spot, out string source, out string refused)") && wait.Contains("PlanRoute(p, spot);"),
        "RC169g: the walk to the wait spot follows the route; the spot comes from the arrival route first");
    string plan = Method(crowd, "private bool PlanRoute(Vector3 from, Vector3 to)");
    Check(plan.Contains("int plain = PlainAreas;") && plan.Contains("NavMeshPathStatus.PathComplete") && plan.Contains("AgentHost.RoutesStraight++"),
        "RC169g: routes use the plain NavMesh (links excluded); a straight fallback is counted");
    string planner = Read("CoreV2", "Crowd", "WaitSpotPlanner.cs");
    // RC173i migration: the lead-in check sits between them (was @"... out Vector3 onMesh\) \?\? Reach\(staging, onMesh\)")
    Check(Regex.Matches(planner, @"Check\(new Vector3\([a-z]\.X, [a-z]\.Y, [a-z]\.Z\), out Vector3 onMesh\) \?\? LeadIn\(onMesh, avoid\) \?\? Reach\(staging, onMesh\)").Count == 2 && planner.Contains("WaitSpotPolicy.ArrivalSpot(arrival, k, out V3 a)"),
        "RC169g: arrival and axis wait spots are both checked for reachability from the staging point");
    string recovery = Read("CoreV2", "Agent", "AgentRecovery.cs");
    Check(Method(recovery, "private bool RestagePoint(out Vector3 point)").Contains("if (WaitSpotPlanner.Reach(staging, hit.position) != null) return false;"),
        "RC169g: a restage point behind a wall is no room to restage");
    Check(recovery.Contains("approach = State == AgentState.Approach || State == AgentState.Queue ? ApproachTrace() : null"),
        "RC169g: a Queue / Approach failure logs its target, route and wait spot source");
    string host = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(host.Contains("waitSpotsArrival = WaitSpotPlanner.FromArrival") && host.Contains("routesNavMesh = RoutesNavMesh, routesStraight = RoutesStraight") &&
          // RC172b3 migration: a Vault / Climb approaches its run-in point first (was: "EnterApproach(now, null, 0f);" before the event)
          // RC173j migration: the Jump run-up approach is counted between the two (was: [\s\S]{0,200})
          Regex.IsMatch(host, @"EnterApproach\(now, runIn, 0f\);[\s\S]{0,320}Runtime\.WriteDiagnosticsV2Event\(""v2\.agent\.admitted""[\s\S]{0,400}route = RouteInfo\(Bot\.Position\)"),
        "RC169g: the summary counts wait spot sources and routes; v2.agent.admitted logs the route back");
    string runtime = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtime.Contains("NavRoute") && !runtime.Contains("ArrivalSpot"), "RC169g: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 15. RC169h: the F12 per-link sweep (G1 needs the result of each link on its own; nine raids of hand-sent targets
//     reached 11 of about 100 published links). Pure rules, a simulated sweep, and static pins.
// =====================================================================================================
{
    // 15.1 which links
    Check(LinkSweepPolicy.ParseFilter("").All && LinkSweepPolicy.ParseFilter("  ALL ").All && LinkSweepPolicy.ParseFilter(null).All, "RC169h: an empty or 'all' filter tests every link");
    var fl = LinkSweepPolicy.ParseFilter("#153, 159;203 150-152 drop");
    Check(!fl.All && fl.Ids.SetEquals(new[] { 153, 159, 203 }) && fl.Ranges.Count == 1 && fl.ClassMask == (1 << 1),
        "RC169h: the filter reads ids (with or without #), ranges and class names separated by commas, semicolons or spaces");
    Check(LinkSweepPolicy.Matches(fl, 153, 0) && LinkSweepPolicy.Matches(fl, 151, 0) && LinkSweepPolicy.Matches(fl, 41, 1) && !LinkSweepPolicy.Matches(fl, 41, 0) && LinkSweepPolicy.Matches(null, 5, 3),
        "RC169h: a link matches by id, range or class");
    var junk = LinkSweepPolicy.ParseFilter("abc,7-x,,climb");
    Check(junk.Ids.Count == 0 && junk.Ranges.Count == 0 && junk.ClassMask == (1 << 2), "RC169h: unreadable filter words are ignored");
    // RC170 migration: Vault/Climb has an executor now (was: !Executable(2)); RC171 migration: Jump too (was: !Executable(3))
    Check(LinkSweepPolicy.Executable(0) && LinkSweepPolicy.Executable(1) && LinkSweepPolicy.Executable(2) && LinkSweepPolicy.Executable(3) && !LinkSweepPolicy.Executable(4),
        "RC169h/RC170/RC171: Walk, Drop, Vault/Climb and Jump are testable; nothing else");

    // 15.2 start and target points
    float Dot(float ax, float az, float bx, float bz) => ax * bx + az * bz;
    LinkSweepPolicy.StartOffset(0, 0f, 2f, out float s0x, out float s0z);
    LinkSweepPolicy.StartOffset(2, 0f, 2f, out float s2x, out float s2z);
    Check(Math.Abs(s0x) < 1e-3f && Math.Abs(s0z + 7f) < 1e-3f && Math.Abs(s2z + 3.5f) < 1e-3f && Math.Abs(s2x) < 1e-3f,
        "RC169h: the first start points are 7, 5 and 3.5 m straight back along the link axis");
    bool allEntrySide = true; var seen = new HashSet<string>();
    for (int k = 0; k < LinkSweepPolicy.StartCandidateCount; k++)
    {
        LinkSweepPolicy.StartOffset(k, 0.6f, 0.8f, out float dx, out float dz);
        if (Dot(dx, dz, 0.6f, 0.8f) > 0.02f) allEntrySide = false;
        seen.Add(Math.Round(dx, 2) + "," + Math.Round(dz, 2));
    }
    // RC170d migration: two more start points close behind the entry (2 and 1.2 m back) - nine, still all on the entry side
    Check(LinkSweepPolicy.StartCandidateCount == 9 && allEntrySide && seen.Count == 9,
        "RC169h (RC170d: nine): distinct start points, every one on the entry side of the link (never past the staging point)");
    LinkSweepPolicy.StartOffset(5, 0f, 1f, out float rx, out float rz);
    Check(Math.Abs(Math.Sqrt(rx * rx + rz * rz) - LinkSweepPolicy.RingMetres) < 1e-3, "RC169h: the ring start points are 5 m from the staging point");
    LinkSweepPolicy.StartOffset(0, 0f, 0f, out float zx, out float zz);
    Check(!float.IsNaN(zx) && !float.IsNaN(zz), "RC169h: a link with no axis still gets a start point");
    LinkSweepPolicy.TargetOffset(0, 1f, 0f, out float t0x, out _); LinkSweepPolicy.TargetOffset(3, 1f, 0f, out float t3x, out _);
    Check(Math.Abs(t0x - 3f) < 1e-3f && Math.Abs(t3x - 0.5f) < 1e-3f && LinkSweepPolicy.TargetCandidateCount == 4, "RC169h: targets are 3, 2, 1 and 0.5 m past the settle point along the axis");

    // 15.3 nearest-first order
    var ox = new float[] { 100f, 1f, 50f, 3f }; var oz = new float[] { 0f, 0f, 0f, 0f };
    int[] ord = LinkSweepPolicy.OrderNearest(ox, oz, 0f, 0f);
    Check(ord.SequenceEqual(new[] { 1, 3, 2, 0 }), "RC169h: links are swept nearest first from the bot, each next one nearest to the last");
    var rnd = new Random(7);
    for (int round = 0; round < 50; round++)
    {
        int n = rnd.Next(1, 40);
        var xs2 = new float[n]; var zs2 = new float[n];
        for (int i = 0; i < n; i++) { xs2[i] = (float)rnd.NextDouble() * 300f; zs2[i] = (float)rnd.NextDouble() * 300f; }
        int[] o = LinkSweepPolicy.OrderNearest(xs2, zs2, 150f, 150f);
        Must(o.Length == n && o.Distinct().Count() == n && o.All(i => i >= 0 && i < n), () => "the order is a permutation of the links");
    }
    Check(true, "RC169h: the order is a permutation of the links (50 random sets)");

    // 15.4 the book
    LinkSweepPolicy.SweepBook MakeBook(int attempts, params int[] ids) => new LinkSweepPolicy.SweepBook(ids, ids.Select(_ => 0).ToArray(), attempts);
    var b1 = MakeBook(3, 10, 11, 12, 13);
    // 10: three crossings -> pass; 11: two crossings and a failure -> fail; 12: crossings and one link-not-used -> unverified; 13: one failure then giveup is not needed
    void Run(LinkSweepPolicy.SweepBook book, params SweepOutcome[] outcomes)
    {
        foreach (var o in outcomes) { Must(book.Next(out _, out _), () => "an attempt is due"); book.Record(o, o == SweepOutcome.Crossed ? null : o.ToString(), 2f); }
    }
    Run(b1, SweepOutcome.Crossed, SweepOutcome.Crossed, SweepOutcome.Crossed);
    Run(b1, SweepOutcome.Crossed, SweepOutcome.Crossed, SweepOutcome.Failed);
    Run(b1, SweepOutcome.Crossed, SweepOutcome.Crossed, SweepOutcome.LinkNotUsed);
    Run(b1, SweepOutcome.Failed, SweepOutcome.Partial, SweepOutcome.Crossed);
    var v1 = b1.Verdicts();
    Check(b1.Edges[0].Verdict() == "pass" && b1.Edges[1].Verdict() == "fail" && b1.Edges[2].Verdict() == "unverified" && b1.Edges[3].Verdict() == "fail" && b1.Complete && b1.Done == 4,
        "RC169h: G1 per link - 3 of 3 passes; 2 of 3 (67 %) fails; 2 counted attempts and a link-not-used is unverified; a failure under 90 % fails (verdicts " + v1["pass"] + "/" + v1["fail"] + "/" + v1["unverified"] + ")");
    var b2 = MakeBook(10, 1);
    Run(b2, Enumerable.Repeat(SweepOutcome.Crossed, 9).Concat(new[] { SweepOutcome.Failed }).ToArray());
    Check(Math.Abs(b2.Edges[0].Rate - 0.9f) < 1e-4f && b2.Edges[0].Verdict() == "pass" && b2.Edges[0].Counted == 10, "RC169h: 9 of 10 meets the 90 % gate exactly");
    var b3 = MakeBook(3, 1);
    Run(b3, SweepOutcome.Crossed, SweepOutcome.Partial);
    Check(b3.Edges[0].Counted == 2 && b3.Edges[0].Verdict() == "unverified" && b3.Edges[0].Partial == 1, "RC169h: a partial counts as a pass but two attempts are still too few for G1");
    var b4 = MakeBook(5, 7, 8);
    Run(b4, SweepOutcome.Unrouted, SweepOutcome.LinkNotUsed, SweepOutcome.Unrouted);
    Check(b4.Edges[0].GivenUp && b4.Edges[0].GiveUpReason == "noRouteUsesLink" && b4.Edges[0].Started == 3 && b4.Next(out var nx, out int na) && nx.Id == 8 && na == 1 && b4.Edges[0].Verdict() == "unverified",
        "RC169h: three attempts in a row that never used the link give the link up (unverified, with the reason) and the sweep moves on");
    var b5 = MakeBook(5, 7);
    Run(b5, SweepOutcome.LinkNotUsed, SweepOutcome.Crossed, SweepOutcome.LinkNotUsed, SweepOutcome.LinkNotUsed);
    Check(!b5.Edges[0].GivenUp && b5.Edges[0].UnusedInARow == 2, "RC169h: a crossing resets the count of attempts that did not use the link");
    var b6 = MakeBook(3, 5, 6);
    b6.Next(out _, out _); b6.GiveUp("revoked");
    Check(b6.Next(out var n6, out int a6) && n6.Id == 6 && a6 == 1 && b6.Edges[0].GiveUpReason == "revoked", "RC169h: a revoked link is skipped at once");
    Check(new LinkSweepPolicy.SweepBook(new[] { 1 }, new[] { 0 }, 99).Edges[0].Wanted == LinkSweepPolicy.MaxAttempts && new LinkSweepPolicy.SweepBook(new[] { 1 }, new[] { 0 }, 0).Edges[0].Wanted == LinkSweepPolicy.MinAttempts,
        "RC169h: attempts per link are bounded to 1..10");

    // 15.5 simulated sweep: 40 links, random outcomes; every link ends, no link gets more attempts than asked
    var bigRnd = new Random(11);
    var ids40 = Enumerable.Range(100, 40).ToArray();
    var big = new LinkSweepPolicy.SweepBook(ids40, ids40.Select(i => i % 2).ToArray(), 3);
    int attemptsMade = 0;
    while (big.Next(out var be, out int bn))
    {
        Must(bn == be.Started + 1 && bn <= be.Wanted && !be.Finished, () => "attempt numbers run 1.." + be.Wanted);
        int roll = bigRnd.Next(100);
        big.Record(roll < 70 ? SweepOutcome.Crossed : roll < 80 ? SweepOutcome.Partial : roll < 90 ? SweepOutcome.Failed : roll < 95 ? SweepOutcome.LinkNotUsed : SweepOutcome.Unrouted, "sim", 3f);
        Must(++attemptsMade <= 40 * 3, () => "no more attempts than links x attempts");
    }
    var vbig = big.Verdicts();
    Check(big.Complete && big.Done == 40 && vbig.Values.Sum() == 40 && big.Edges.All(e => e.Started <= e.Wanted),
        "RC169h: a simulated sweep of 40 links ends with every link finished (" + attemptsMade + " attempts: " + vbig["pass"] + " pass, " + vbig["fail"] + " fail, " + vbig["unverified"] + " unverified)");

    // 15.6 static pins
    string sweep = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    string host = Read("CoreV2", "TestTools", "TestToolsHost.cs");
    string targets = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    string agentHost = Read("CoreV2", "Agent", "AgentHost.cs");
    string plugin = Read("BotTraversalPlugin.cs");
    Check(sweep.Contains("TestBotRoster.IsTest(b)") && sweep.Contains("!TestBotRoster.IsTest(bot)") && Regex.Matches(sweep, @"\.Teleport\(").Count == 2 && Regex.Matches(Method(sweep, "private static void TickPlacing(float now)"), @"\.Teleport\(placedAt\)").Count == 1 &&   // RC170h: the drift re-placement puts the body back on the same point
          Regex.IsMatch(Method(sweep, "private static bool PlanAndPlace(TraversalEdge edge, float now, out string why)"), @"bot\.Mover\.Teleport\(free\)"),   // RC170c: PlaceNext -> PlanAndPlace
        "RC169h: the sweep moves only test bots, and only its own placement teleports (one call, on a point free of other bodies)");
    Check(sweep.Contains("LinkSweepPolicy.Executable((int)e.Class)") && sweep.Contains("notTestable = skipped"),
        "RC169h: links without an executor are listed as not testable, not swept");
    Check(Method(sweep, "private static void TickBetween(float now)").Contains("AgentHost.ResetForSweep(bot);") &&
          Method(agentHost, "internal static bool ResetForSweep(BotOwner bot)").Contains("FailureArbiter.EndEpisode(bot.ProfileId);") &&
          Method(agentHost, "internal static bool ResetForSweep(BotOwner bot)").Contains("a.CooldownUntil[i] = 0f;"),
        "RC169h: every attempt starts without the class cooldown or arbiter ladder of the last one");
    Check(Method(sweep, "private static void TickPlacing(float now)").Contains("RouteScratch.Contains(current.Id)") && Method(sweep, "private static void TickPlacing(float now)").Contains("TestBotTargets.RouteLinks(bot, RouteScratch);"),
        "RC169h: an attempt counts only when the issued route uses the link (RC170c: the start point is chosen by the planned route before the teleport; an issued route that differs is unrouted)");
    Check(targets.Contains("TestLinkSweep.OnCrossing(bot, edgeId, outcome);") && targets.Contains("TestLinkSweep.OnRunFinished(r.Bot, outcome);") && targets.Contains("outcome.StartsWith(\"sweep\""),
        "RC169h: the sweep reads the agent's crossing notes and the run's end; its own run ends make no on-screen line");
    Check(host.Contains("TestLinkSweep.Tick(now);") && host.Contains("TestLinkSweep.Reset();") && host.Contains("TestLinkSweep.Toggle(Selected);") && host.Contains("Options.SweepKey.Value.IsDown()"),
        "RC169h: the hotkey toggles the sweep; the host ticks and resets it");
    Check(plugin.Contains("t.SweepKey = Config.Bind(section") && plugin.Contains("t.SweepAttempts = Config.Bind(section") && plugin.Contains("t.SweepEdges = Config.Bind(section") && plugin.Contains("new AcceptableValueRange<int>(1, 10)"),
        "RC169h: F12 14 (hotkey), 15 (attempts 1..10) and 16 (links) are bound");
    foreach (string ev in new[] { "test.sweep.start", "test.sweep.attempt", "test.sweep.edge", "test.sweep.done" })
        Check(sweep.Contains("\"" + ev + "\""), "RC169h: the sweep writes " + ev);
    Check(!sweep.Contains("MotionDriver") && !sweep.Contains("Bot.Move(") && !sweep.Contains("GoToPoint"), "RC169h: the sweep never drives a body itself: it places, sends the ordinary target and counts");
    string runtimeText = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!runtimeText.Contains("TestLinkSweep") && !runtimeText.Contains("LinkSweepPolicy"), "RC169h: no feature logic in FollowerTraversalTestRuntime");
    Check(Read("CoreV2", "Topology", "PrivateLinkPublisher.cs").Contains("internal static void All(List<TraversalEdge> into)"), "RC169h: the publisher lists every published edge by id");
}

// =====================================================================================================
// 16. RC170: the Vault / Climb executor (one native injection with the learned parameters, legacy entry rules) and
//     the legacy WalkThrough precision gait (raid 20261113-173054: the one #153 failure of 15 took over in sprint at
//     4.07 m/s and ran 2.4 m past the lane mouth). Pure rules at every boundary, simulated entries from every start
//     (G8), the importer on the shape of a real record, and static pins.
// =====================================================================================================
int vaultSims = 0, vaultSimInjected = 0, vaultSimCorrections = 0;
float vaultSimWorst = 0f;
{
    // 16.1 parameters and the lateral tolerance
    Check(VaultClimbPolicy.ParametersValid(1.216f, 0.4f) && !VaultClimbPolicy.ParametersValid(0.01f, 0.4f) && !VaultClimbPolicy.ParametersValid(1f, 0.01f) &&
          !VaultClimbPolicy.ParametersValid(1f, float.NaN) && !VaultClimbPolicy.ParametersValid(float.PositiveInfinity, 1f),
        "RC170: the native parameters need a finite height and length above 0.01 m (legacy 'native vault geometry is invalid')");
    Check(VaultClimbPolicy.MaxHeading(false) == 8f && VaultClimbPolicy.MaxHeading(true) == 12f, "RC170: heading within 8 degrees (Vault) or 12 degrees (Climb)");
    float hw = VaultClimbPolicy.HalfWidth(0.578f, 3.168f, -1f, 0.04f);   // the Interchange sandbags, crossed along -x
    Check(Math.Abs(hw - 1.596f) < 0.01f && VaultClimbPolicy.LateralTolerance(true, hw) == VaultClimbPolicy.MaxLateral,
        "RC170: half width across the travel direction from the obstacle bounds (sandbags 1.60 m), tolerance capped at 0.75 m");
    Check(VaultClimbPolicy.LateralTolerance(false, 0.4f) == 0.16f && VaultClimbPolicy.LateralTolerance(true, 0.4f) == 0.22f &&
          Math.Abs(VaultClimbPolicy.LateralTolerance(false, 0.8f) - 0.48f) < 1e-4f && VaultClimbPolicy.LateralTolerance(false, float.NaN) == 0.16f &&
          VaultClimbPolicy.LateralTolerance(true, float.NaN) == 0.22f,
        "RC170: lateral tolerance = half width - 0.32 m, at least 0.16 (Vault) / 0.22 (Climb); the floor without bounds");
    Check(float.IsNaN(VaultClimbPolicy.HalfWidth(float.NaN, 1f, 1f, 0f)) && float.IsNaN(VaultClimbPolicy.HalfWidth(1f, 1f, 0f, 0f)) &&
          Math.Abs(VaultClimbPolicy.HalfWidth(2f, 4f, 1f, 0f) - 2f) < 1e-4f && Math.Abs(VaultClimbPolicy.HalfWidth(2f, 4f, 0f, 1f) - 1f) < 1e-4f,
        "RC170: half width: NaN without bounds or direction; across +x is the z extent, across +z the x extent");

    // 16.2 entry rules, each at its boundary, in order
    VaultClimbPolicy.Entry Ok(bool climb) => new VaultClimbPolicy.Entry
    { Distance = 0.3f, Forward = -0.1f, Lateral = 0.05f, Heading = 3f, Rise = 0.02f, ForwardGain = 0.5f, Grounded = true, Transition = false, RunState = !climb, Sprinting = false };
    string B(bool climb, Func<VaultClimbPolicy.Entry, VaultClimbPolicy.Entry> f, float tol = 0.16f) => VaultClimbPolicy.Block(climb, f(Ok(climb)), tol);
    Check(B(false, e => e) == null && B(true, e => e, 0.22f) == null, "RC170: a body on the line, aligned and moving acquires the entry");
    Check(B(false, e => { e.Grounded = false; e.Transition = true; e.Distance = 9f; return e; }) == "airborne" &&
          B(false, e => { e.Transition = true; e.Distance = 9f; return e; }) == "transition", "RC170: airborne first, then a transition state");
    Check(B(false, e => { e.Distance = 0.55f; return e; }) == null && B(false, e => { e.Distance = 0.5501f; return e; }) == "distance" && B(false, e => { e.Distance = float.NaN; return e; }) == "distance",
        "RC170: within 0.55 m of the raw start (0.55 passes)");
    Check(B(false, e => { e.Forward = 0.10f; return e; }) == null && B(false, e => { e.Forward = 0.1001f; return e; }) == "overshot" &&
          B(false, e => { e.Forward = -0.24f; return e; }) == null && B(false, e => { e.Forward = -0.2401f; return e; }) == "early",
        "RC170: from 0.24 m before the raw start to 0.10 m past it");
    Check(B(false, e => { e.Lateral = 0.16f; return e; }) == null && B(false, e => { e.Lateral = 0.1601f; return e; }) == "lateral" && B(true, e => { e.Lateral = 0.22f; return e; }, 0.22f) == null,
        "RC170: lateral within the tolerance (equal passes)");
    Check(B(false, e => { e.Heading = 8f; return e; }) == null && B(false, e => { e.Heading = 8.01f; return e; }) == "heading" &&
          B(true, e => { e.Heading = 12f; return e; }, 0.22f) == null && B(true, e => { e.Heading = 12.01f; return e; }, 0.22f) == "heading" && B(true, e => { e.Heading = 10f; return e; }, 0.22f) == null,
        "RC170: heading 8 degrees for Vault, 12 for Climb (equal passes)");
    Check(B(true, e => { e.Sprinting = true; return e; }, 0.22f) == "sprint" && B(true, e => { e.Rise = 0.41f; return e; }, 0.22f) == "rise" && B(true, e => { e.Rise = -0.4f; return e; }, 0.22f) == null,
        "RC170: Climb with sprint released and the body within 0.40 m of the raw start's height");
    Check(B(true, e => { e.ForwardGain = 0f; e.Distance = 0.30f; return e; }, 0.22f) == null && B(true, e => { e.ForwardGain = 0f; e.Distance = 0.31f; return e; }, 0.22f) == "noForwardMotion",
        "RC170: a Climb may stand within 0.30 m; further away it needs forward motion");
    Check(B(false, e => { e.RunState = false; return e; }) == "gait" && B(false, e => { e.Sprinting = true; return e; }) == null &&
          B(false, e => { e.ForwardGain = 0.079f; return e; }) == "noForwardMotion" && B(false, e => { e.ForwardGain = 0.08f; return e; }) == null,
        "RC170: a Vault needs the Run or Sprint state and 0.08 m of forward motion");
    Check(VaultClimbPolicy.Overshot(0.1001f) && !VaultClimbPolicy.Overshot(0.10f) && VaultClimbPolicy.NeedsLeadIn(-0.59f, 0f) && !VaultClimbPolicy.NeedsLeadIn(-0.61f, 0f) &&
          VaultClimbPolicy.NeedsLeadIn(-1.2f, 0.51f) && VaultClimbPolicy.NeedsLeadIn(-1.2f, -0.51f) && !VaultClimbPolicy.NeedsLeadIn(-1.2f, -0.49f),
        "RC170: overshot past 0.10 m; walk back to the run-in point when closer than 0.6 m or more than 0.5 m off the line");
    Check(VaultClimbPolicy.RunInSpeed(24f) == 0.9f && VaultClimbPolicy.RunInSpeed(24.1f) == 0.6f && Math.Abs(VaultClimbPolicy.EntryBudget(1.2f) - 5.2f) < 1e-4f &&
          VaultClimbPolicy.EntryBudget(float.NaN) == 4f && VaultClimbPolicy.EntryBudget(-1f) == 4f,
        "RC170: run-in speed 0.9 aligned (24 degrees), 0.6 otherwise; entry budget 4 s + 1 s per metre to the run-in point");
    Check(VaultClimbPolicy.AfterInjection(0.2f, false, false, 0f) == null && VaultClimbPolicy.AfterInjection(0.36f, false, false, 0f) == "vaultNoState" &&
          VaultClimbPolicy.AfterInjection(0.36f, false, true, 0.5f) == null && VaultClimbPolicy.AfterInjection(2f, false, true, 1.21f) == "vaultNoState" &&
          VaultClimbPolicy.AfterInjection(9f, true, false, 9f) == "state",
        "RC170: after the injection: the action state starts it; no state and no forward motion for 0.35 s is vaultNoState; forward motion keeps it pending up to 1.2 s");
    Check(VaultClimbPolicy.Landed(0.04f, 0f, 0f) == "vaultBackOnEntrySide" && VaultClimbPolicy.Landed(0.5f, -DropPolicy.BelowSettleMetres - 0.01f, 0f) == "landingInvalid" &&
          VaultClimbPolicy.Landed(0.5f, 0f, 0f) == null && VaultClimbPolicy.Settled(0.6f, 1.0f) && !VaultClimbPolicy.Settled(0.61f, 0f) && !VaultClimbPolicy.Settled(0.3f, 1.01f),
        "RC170: landed on the entry side is vaultBackOnEntrySide, below the settle point landingInvalid; settled within 0.6 m and 1 m of height");
    Check(VaultClimbPolicy.IsNoAttempt("vaultEntryNotAcquired") && VaultClimbPolicy.IsNoAttempt("vaultParametersInvalid") && !VaultClimbPolicy.IsNoAttempt("vaultNoState") && !VaultClimbPolicy.IsNoAttempt("vaultBackOnEntrySide"),
        "RC170: nothing injected is no attempt; an injected action that failed is an attempt");
    var vmap = new Dictionary<string, FailureCause>
    {
        ["vaultEntryNotAcquired"] = FailureCause.EntryInvalid, ["vaultParametersInvalid"] = FailureCause.ExecutorRefusedBegin, ["vaultNoState"] = FailureCause.EngineRejected,
        ["vaultInjectFailed"] = FailureCause.EngineRejected, ["vaultBackOnEntrySide"] = FailureCause.FellShort, ["vaultStateTimeout"] = FailureCause.ExecuteStalled,
    };
    foreach (var kv in vmap) Check(FailureLadder.CauseOf(kv.Key) == kv.Value, "RC170 cause: " + kv.Key + " -> " + kv.Value);

    // 16.3 the Walk precision gait
    Check(WalkPolicy.BrakingDistance(0f) == 1.2f && WalkPolicy.BrakingDistance(float.NaN) == 1.2f && Math.Abs(WalkPolicy.BrakingDistance(4.07f) - 2.796f) < 0.01f &&
          Math.Abs(WalkPolicy.BrakingDistance(5.5f) - 4.32f) < 0.01f,
        "RC170: braking distance max(1.2, 0.25 + 0.3 v + 0.08 v^2): 2.80 m at the failed #153 takeover's 4.07 m/s");
    Check(WalkPolicy.Precision(0.23f, 1f, float.PositiveInfinity, 1f, 3f) && !WalkPolicy.Precision(0.22f, 0.94f, float.PositiveInfinity, 1f, 3f) &&
          WalkPolicy.Precision(0f, 0.93f, float.PositiveInfinity, 1f, 3f),
        "RC170: precision gait off the lane by more than 0.22 m or facing more than about 20 degrees away (boundaries do not)");
    Check(WalkPolicy.Precision(0f, 1f, 2.0f, 0.5f, 4.07f) && !WalkPolicy.Precision(0f, 1f, 3.0f, 0.5f, 4.07f) && WalkPolicy.Precision(0f, 1f, 3.0f, 0.5f, 5.5f) &&
          !WalkPolicy.Precision(0f, 1f, -0.2f, 0.5f, 4f) && !WalkPolicy.Precision(0f, 1f, 1.0f, 0.95f, 4f) && !WalkPolicy.Precision(float.NaN, float.NaN, float.NaN, float.NaN, 4f),
        "RC170: a sharp bend within braking distance slows the walk (further at higher speed); gentle bends, passed bends and unknowns do not");
    float[] lx = { 0f, 2f, 2f }, lz = { 0f, 0f, 2f }, la = { 0f, 2f, 4f };
    Check(Math.Abs(WalkPolicy.NextTurn(lx, lz, la, 0.5f, out float td1) - 1.5f) < 1e-4f && Math.Abs(td1) < 1e-4f &&
          Math.Abs(WalkPolicy.NextTurn(lx, lz, la, 2.1f, out float td2) + 0.1f) < 1e-4f &&
          float.IsPositiveInfinity(WalkPolicy.NextTurn(lx, lz, la, 2.5f, out float td3)) && td3 == 1f &&
          float.IsPositiveInfinity(WalkPolicy.NextTurn(new[] { 0f, 1f, 2f }, new[] { 0f, 0f, 0f }, new[] { 0f, 1f, 2f }, 0f, out float td4)) && td4 == 1f &&
          float.IsPositiveInfinity(WalkPolicy.NextTurn(null, null, null, 0f, out _)),
        "RC170: the next sharp lane bend ahead (0.15 m behind still counts); none on a straight lane");

    // 16.4 importer and the publish gate, on the shape of a real record (Interchange sandbags Climb, 3 native walks)
    string vrec(string kind, string extra) =>
        "{\"Kind\":\"" + kind + "\",\"HasSettledStart\":true,\"HasSettledEnd\":true,\"SettledStart\":{\"x\":-175.491928,\"y\":21.335,\"z\":-115.955894}," +
        "\"SettledEnd\":{\"x\":-177.699387,\"y\":21.3417873,\"z\":-115.889038},\"RawStart\":{\"x\":-175.491928,\"y\":21.3255062,\"z\":-115.955894}," +
        "\"RawEnd\":{\"x\":-176.3088,\"y\":22.533926,\"z\":-115.921036},\"ApproachMode\":\"Run\",\"NativeSuccessCount\":3,\"FailedExecutions\":0,\"TraversalDuration\":1.4,\"Disabled\":false" + extra + "}";
    string fp = ",\"ObstacleFingerprint\":{\"Name\":\"SandBags_wall_01_COLLIDER\",\"Layer\":18,\"BoundsSize\":{\"x\":0.578552246,\"y\":1.235836,\"z\":3.16781616}}";
    ImportResult vir = LegacyLearningImporter.Import("{\"Links\":[" + string.Join(",", new[]
    {
        vrec("Climb", ",\"NativeVaultParameters\":{\"Strategy\":\"Climb\",\"VaultingPoint\":{\"x\":-176.164673,\"y\":22.5416031,\"z\":-115.935532},\"VaultingHeight\":1.21609688,\"VaultingLength\":0.399963319,\"DemonstratedVaultingSpeed\":1.1,\"BehindObstacleRatio\":-1.0,\"AbsoluteForwardVelocity\":2.75969386}" + fp),
        vrec("Vault", ""),
        vrec("Vault", ",\"NativeVaultParameters\":{\"VaultingHeight\":0.0,\"VaultingLength\":0.5}"),
    }) + "]}");
    VaultData vd = vir.Edges[0].Vault;
    Check(vir.Imported == 3 && vir.ImportedVaults == 2 && vd != null && vd.Climb && Math.Abs(vd.Height - 1.216f) < 1e-3f && Math.Abs(vd.Length - 0.4f) < 1e-3f &&
          vd.BehindRatio == -1f && Math.Abs(vd.ForwardVelocity - 2.7597f) < 1e-3f && Math.Abs(vd.DemonstratedSpeed - 1.1f) < 1e-4f && Math.Abs(vd.VaultingPoint.X + 176.1647f) < 1e-3f &&
          Math.Abs(vd.RawStart.X + 175.4919f) < 1e-3f && Math.Abs(vd.RawEnd.Y - 22.5339f) < 1e-3f && Math.Abs(vd.ObstacleSize.Z - 3.1678f) < 1e-3f &&
          vd.ObstacleName == "SandBags_wall_01_COLLIDER" && vd.ApproachMode == "Run",
        "RC170: the importer reads RawStart / RawEnd, NativeVaultParameters, the obstacle bounds and the approach mode of a VaultClimb record");
    Check(vir.Edges[1].Vault == null && vir.Edges[2].Vault != null && vir.Edges[2].Vault.Strategy == "Vault" && !vir.Edges[2].Vault.Climb,
        "RC170: no parameters, no vault data; a missing Strategy follows the record's kind");
    Check(PublishPolicy.Eligibility(vir.Edges[0]) == null && PublishPolicy.Eligibility(vir.Edges[1]) == "vaultParametersInvalid" && PublishPolicy.Eligibility(vir.Edges[2]) == "vaultParametersInvalid",
        "RC170: a VaultClimb link is published only with valid learned parameters");
    Check(vir.Edges.All(e => e.Lane == null), "RC170: VaultClimb edges carry no Walk lane");

    // 16.5 simulated entries (G8): every way the executor can start, at 60 / 30 / 20 fps, Vault and Climb.
    // The raw start is the origin, travel +x, the run-in point 1.2 m back. The body moves where it is told at the
    // speed cap x 3.2 m/s (x 0.7 backwards) with a 0.15 s lag, turns toward the travel direction at 360 deg/s
    // (LeadIn and RunIn both face it), is in the Run state above 0.3 m/s, sprint released. The model follows
    // VaultClimbExecutor.Tick LeadIn / RunIn with the policy functions.
    (bool ok, string why, int corr, float secs, VaultClimbPolicy.Entry at) SimEntry(bool climb, float sx, float sz, float faceDeg, float dt, float tol)
    {
        float Hyp(float a, float b) => (float)Math.Sqrt(a * a + b * b);
        float px = sx, pz = sz, face = faceDeg, vx = 0f, vz = 0f, t = 0f;
        float lix = -VaultClimbPolicy.LeadInMetres;
        float budget = VaultClimbPolicy.EntryBudget(Hyp(px - lix, pz));
        bool leadIn = VaultClimbPolicy.NeedsLeadIn(px, pz);
        int corr = 0;
        float best = leadIn ? -Hyp(px - lix, pz) : px, lastProg = 0f, stable = -1f, f0 = px;
        while (t < 30f)
        {
            if (t > budget) return (false, "entryTimeout", corr, t, default);
            float heading = Math.Abs(((face % 360f) + 540f) % 360f - 180f);
            float speed = Hyp(vx, vz);
            float dx, dz, cap;
            if (leadIn)
            {
                float d = Hyp(px - lix, pz);
                if (-d >= best + VaultClimbPolicy.ProgressEpsilon) { best = -d; lastProg = t; }
                if (d <= VaultClimbPolicy.LeadInArriveMetres || (!VaultClimbPolicy.NeedsLeadIn(px, pz) && px <= -VaultClimbPolicy.LeadInMetres + 0.3f))
                { leadIn = false; best = px; f0 = px; lastProg = t; stable = -1f; dx = dz = 0f; cap = 0f; }
                else
                {
                    if (t - lastProg > VaultClimbPolicy.EntryNoProgressSeconds) return (false, "leadInStalled", corr, t, default);
                    dx = lix - px; dz = -pz; cap = VaultClimbPolicy.UnalignedSpeed;
                }
            }
            else
            {
                var e = new VaultClimbPolicy.Entry
                {
                    Distance = Hyp(px, pz), Forward = px, Lateral = Math.Abs(pz), Heading = heading, Rise = 0f, ForwardGain = px - f0,
                    Grounded = true, Transition = false, RunState = speed > 0.3f, Sprinting = false
                };
                string block = VaultClimbPolicy.Block(climb, e, tol);
                if (block == null)
                {
                    if (stable < 0f) stable = t;
                    if (t - stable >= VaultClimbPolicy.StableSeconds - 1e-4f) return (true, null, corr, t, e);
                }
                else stable = -1f;
                if (VaultClimbPolicy.Overshot(px))
                {
                    if (++corr > VaultClimbPolicy.MaxCorrections) return (false, "overshot:" + block, corr, t, e);
                    leadIn = true; best = -Hyp(px - lix, pz); lastProg = t; stable = -1f; dx = dz = 0f; cap = 0f;
                }
                else
                {
                    if (px >= best + VaultClimbPolicy.ProgressEpsilon) { best = px; lastProg = t; }
                    if (t - lastProg > VaultClimbPolicy.EntryNoProgressSeconds) return (false, "runInStalled:" + block, corr, t, e);
                    dx = VaultClimbPolicy.RunInLookahead; dz = -pz; cap = VaultClimbPolicy.RunInSpeed(heading);
                }
            }
            float m = Hyp(dx, dz);
            float cvx = 0f, cvz = 0f;
            if (m > 1e-6f && cap > 0f)
            {
                float fx = (float)Math.Cos(face * Math.PI / 180.0), fz = (float)Math.Sin(face * Math.PI / 180.0);
                float back = (dx * fx + dz * fz) / m < 0f ? 0.7f : 1f;
                cvx = dx / m * cap * 3.2f * back; cvz = dz / m * cap * 3.2f * back;
            }
            float k = Math.Min(1f, dt / 0.15f);
            vx += (cvx - vx) * k; vz += (cvz - vz) * k;
            px += vx * dt; pz += vz * dt;
            float h = ((face % 360f) + 540f) % 360f - 180f;            // signed heading in (-180, 180]
            float turn = 360f * dt;
            face = Math.Abs(h) <= turn ? 0f : h - Math.Sign(h) * turn;
            t += dt;
        }
        return (false, "simulationLimit", corr, t, default);
    }
    var starts = new (float x, float z, float face, string name)[]
    {
        (-3f, 0f, 0f, "on the line 3 m back"), (0f, 0f, 0f, "at the raw start (staging)"), (0.4f, 0.1f, 0f, "past the raw start"),
        (-1.0f, 0.8f, 0f, "off to the side"), (-0.8f, 0.3f, 0f, "close, 0.3 m off the line"), (0f, 0f, 180f, "at the raw start facing back"),
        (-0.7f, -0.45f, 90f, "beside the run-in point, side-on"), (-2f, 0.45f, -30f, "2 m back, 0.45 m off, angled"),
    };
    string simLog = "";
    foreach (float fps in new[] { 60f, 30f, 20f })
        foreach (bool climb in new[] { false, true })
            foreach (var s in starts)
            {
                float tol = climb ? 0.22f : 0.16f;
                var r = SimEntry(climb, s.x, s.z, s.face, 1f / fps, tol);
                vaultSims++;
                if (r.ok) { vaultSimInjected++; vaultSimCorrections += r.corr; vaultSimWorst = Math.Max(vaultSimWorst, r.secs); }
                else simLog += " [" + fps + " fps " + (climb ? "Climb" : "Vault") + " " + s.name + ": " + r.why + "]";
                if (fps >= 30f)
                    Must(r.ok && r.corr == 0 && r.at.Forward >= VaultClimbPolicy.TriggerFrontier && r.at.Forward <= VaultClimbPolicy.MaxOvershoot && r.at.Heading <= VaultClimbPolicy.MaxHeading(climb) && r.at.Lateral <= tol,
                        () => "RC170 sim " + fps + " fps " + (climb ? "Climb" : "Vault") + " " + s.name + ": " + r.why + ", corrections " + r.corr + ", " + r.secs + " s");
            }
    Check(vaultSimInjected >= vaultSims - 16 && vaultSimWorst <= VaultClimbPolicy.EntryBudget(3.5f),
        "RC170: simulated, every start acquires the entry at 60 and 30 fps without a correction, inside the rules and the entry budget (" + vaultSimInjected + " of " + vaultSims +
        " incl. 20 fps, worst " + Math.Round(vaultSimWorst, 2) + " s)" + simLog);
    // a run-in that cannot line up (heading never within 8 degrees) overshoots, walks back twice and fails as no attempt
    var stuck = SimEntryStuckHeading();
    (bool ok, string why, int corr) SimEntryStuckHeading()
    {
        var e = Ok(false); e.Heading = 30f;
        int corr = 0; string why = null;
        for (int pass = 0; pass < 5 && why == null; pass++)
        {
            for (float fwd = -1.2f; fwd <= 0.3f; fwd += 0.05f)
            {
                e.Forward = fwd; e.Distance = Math.Abs(fwd); e.ForwardGain = fwd + 1.2f;
                if (VaultClimbPolicy.Block(false, e, 0.16f) == null) return (true, null, corr);
                if (VaultClimbPolicy.Overshot(fwd)) { if (++corr > VaultClimbPolicy.MaxCorrections) why = "vaultEntryNotAcquired"; break; }
            }
        }
        return (false, why, corr);
    }
    Check(!stuck.ok && stuck.why == "vaultEntryNotAcquired" && stuck.corr == VaultClimbPolicy.MaxCorrections + 1 && FailureLadder.ClassOf(FailureLadder.CauseOf(stuck.why)) == FailureClass.NoAttempt,
        "RC170: an entry never acquired walks back twice, then fails as vaultEntryNotAcquired (no attempt: the arbiter's entry steps)");

    // 16.6 static pins
    string md = Read("CoreV2", "Agent", "MotionDriver.cs");
    string inject = Method(md, "internal static bool InjectVault(in MotionLease lease, in VaultInjection v, out string error)");
    int[] order =
    {
        inject.IndexOf("Stop(lease, StopIntent.NativeAction);"), inject.IndexOf("ReleaseSprint(lease);"), inject.IndexOf("LookToDirection("),
        inject.IndexOf("mc.PlayerAnimatorSetObstacleHeight(v.Height);"), inject.IndexOf("mc.PlayerAnimatorSetObstacleLength(v.Length);"),
        inject.IndexOf("mc.PlayerAnimatorSetBehindObstacleRatio(v.BehindRatio);"), inject.IndexOf("mc.PlayerAnimatorSetAbsoluteForwardVelocity("),
        inject.IndexOf("mc.PlayerAnimatorSetDoClimb(true);"), inject.IndexOf("player.RemoveLeftHandItem(2f);"), inject.IndexOf("FollowerNativeVaultNetworkBridge.Publish(")
    };
    Check(order.All(i => i >= 0) && order.Zip(order.Skip(1), (a, b) => a < b).All(x => x) && inject.Contains("mc.PlayerAnimatorSetDoVault(true);"),
        "RC170: the injection follows the legacy order: input cleared, sprint released, look along the travel, height, length, behind ratio, forward velocity, DoVault / DoClimb, left hand item, network intent");
    Check(Regex.IsMatch(inject, @"catch \(Exception ex\)\s*\{\s*InjectionFaults\+\+;\s*ClearVault\(lease\);") && !inject.Contains("TryVaulting") && !inject.Contains("player.Move(") &&
          !inject.Contains("Mover.Stop") && !inject.Contains("Mover?.Stop"),
        "RC170: no TryVaulting, no second input writer, BotMover not stopped (Rejoin resumes its path); a fault clears both animator bools");
    var srcFiles = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
    Check(srcFiles.Where(f => File.ReadAllText(f).Contains("MotionDriver.InjectVault(")).Select(Path.GetFileName).SequenceEqual(new[] { "AgentVault.cs" }) &&
          srcFiles.Where(f => f.Contains("CoreV2") && Regex.IsMatch(File.ReadAllText(f), @"PlayerAnimatorSetDo(Vault|Climb)\(")).Select(Path.GetFileName).SequenceEqual(new[] { "MotionDriver.cs" }),
        "RC170: one injection call site (the agent), animator writes only in MotionDriver");
    string ah = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(ah.Contains("(1 << LinkRules.AreaWalk) | (1 << LinkRules.AreaDrop) | (1 << LinkRules.AreaVaultClimb)") && ah.Contains("if (now >= CooldownUntil[(int)EdgeClass.VaultClimb]) mask |= 1 << (int)EdgeClass.VaultClimb;"),
        "RC170: VaultClimb links are executor areas and a usable class (unless cooling down)");
    // RC171 migration: the still rule also holds the Jump landing (was: "bool still = edgeClass == EdgeClass.VaultClimb && (...);")
    Check(ah.Contains("!(edgeClass == EdgeClass.VaultClimb && vault.NativeActive)") && ah.Contains("bool still = (edgeClass == EdgeClass.VaultClimb && (vault.NativeActive || dir.sqrMagnitude < 1e-6f)) ||") &&
          // RC172a2 migration: the still branch turns a standing Climb in place (TurnInPlace is false from the tick the entry is
          // acquired, so never while EFT's action owns the body; it writes a stop and a facing, no walk input) (was: "... && still) { }")
          // RC172c2 migration: the still branch also holds the travel look (HoldTravelLook: a look, and a body turn once EFT no
          // longer owns the body; no walk input either) and turns in place only while not native (was the one-line branch above)
          ah.Contains("else if (status == ExecutorStatus.Running && still)") &&
          ah.Contains("if (edgeClass == EdgeClass.VaultClimb && vault.TurnInPlace && !vault.NativeActive) TurnInPlaceTick(now);") &&
          !Method(Read("CoreV2", "Agent", "AgentVault.cs"), "private void HoldTravelLook(float now)").Contains("Move(") &&
          !Method(Read("CoreV2", "Agent", "AgentVault.cs"), "private void TurnInPlaceTick(float now)").Contains("Move("),
        "RC170: while EFT's action may own the body Core v2 writes no input and fires no forced test failure");
    // RC170c migration: the lead-in faces the obstacle only for its last 0.8 m (RC170 walked backwards / sideways the whole lead-in)
    // RC173g migration: the lead-in uses LeadInFacesLink (ApproachFacesLink: the last 0.8 m as before, plus a short walk back faces the link)
    Check(ah.Contains("if (vault.Phase == VaultPhase.RunIn || (vault.Phase == VaultPhase.LeadIn && LeadInFacesLink(vault.LeadInPoint, vault.Direction, vault.ToRunIn)))") &&
          ah.Contains("{ face = vault.Direction; preciseFacing = true; }") && ah.Contains("maxWalk = vault.SpeedCap;"),
        "RC170: the run-in faces the obstacle (RC170c: the lead-in from 0.8 m before the run-in point), at the executor's speed cap");
    Check(ah.Contains("if (lease.Valid && edgeClass == EdgeClass.VaultClimb && vault.Phase == VaultPhase.Injected) MotionDriver.ClearVault(lease);"),
        "RC170: letting go before EFT took the action clears the animator bools");
    Check(ah.Contains("exec.Precision(player, dir, speed)") && ah.Contains("maxWalk = WalkPolicy.PrecisionSpeed;") && ah.Contains("if (MotionDriver.ReleaseSprint(lease)) { exec.SprintReleased = true; AgentHost.WalkPrecisionReleases++; }"),
        "RC170: the Walk executor walks (sprint released, at most 0.65) while the precision rule holds");
    Check(ah.Contains("lane = edgeClass != EdgeClass.Walk ? null : new") && ah.Contains("vault = edgeClass == EdgeClass.VaultClimb ? VaultBegin() : null") &&
          ah.Contains("gait = edgeClass == EdgeClass.Walk ? new { precisionSeconds"),
        "RC170: crossing / result events carry the vault data and the Walk gait (G6)");
    string av = Read("CoreV2", "Agent", "AgentVault.cs");
    Check(av.Contains("\"v2.agent.vault\"") && av.Contains("entry = EntrySample()") && av.Contains("if (vault.Phase == VaultPhase.Injected) { MotionDriver.ClearVault(lease); AgentHost.VaultNoState++; }"),
        "RC170: every injection is logged with its entry sample; a failed injected action clears the bools");
    string vx2 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs");
    Check(vx2.Contains("leadIn.y = hit.position.y;") && !vx2.Contains("leadIn = staging") && !vx2.Contains("leadIn = hit.position"),
        "RC170: the run-in point stays on the travel line (only its height from the NavMesh), never the staging point");
    Check(Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("VaultClimbPolicy.IsNoAttempt("), "RC170: entry failures report as no attempt");
    // RC171 migration: BodyBusy is internal (the Jump executor uses it too; was private)
    string bodyBusy = Method(vx2, "internal static string BodyBusy(BotOwner bot, Player player)");
    Check(bodyBusy.Contains("MotionDriver.IsActionState(player.CurrentStateName)") && bodyBusy.Contains("bot.DoorOpener?.Interacting == true") &&
          bodyBusy.Contains("FirstAid?.Using == true") && bodyBusy.Contains("SurgicalKit?.Using == true") && bodyBusy.Contains("is Player.GrenadeHandsController") &&
          Regex.IsMatch(vx2, @"string busy = BodyBusy\(bot, player\);\s*if \(busy != null\) return Fail\(""vaultBodyBusy"", busy\);\s*AtDistance"),
        "RC170: the legacy pre-start gates (already in an action, door, healing, grenade in hand) refuse the injection as vaultBodyBusy (no attempt)");
    string pl = Read("BotTraversalPlugin.cs");
    // RC171i migration: version marker V2-RC171h-SPT416 -> V2-RC171i-SPT416
    // RC172a migration: version marker V2-RC171i-SPT416 -> V2-RC172a-SPT416
    // RC172a2 migration: version marker V2-RC172a-SPT416 -> V2-RC172a2-SPT416
    // RC172a3 migration: V2-RC172a2-SPT416 -> V2-RC172a3-SPT416
    // RC172b migration: V2-RC172a3-SPT416 -> V2-RC172b-SPT416
    // RC172b2 migration: V2-RC172b-SPT416 -> V2-RC172b2-SPT416
    // RC172b3 migration: V2-RC172b2-SPT416 -> V2-RC172b3-SPT416
    // RC172c migration: the release is RC172c now (was V2-RC172b3-SPT416 / 1.0.1+RC172b3.SPT416); RC172c2 migration: -> V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416
    // RC172c3 migration: V2-RC172c2-SPT416 -> V2-RC172c3-SPT416; RC172c4 migration: -> V2-RC172c4-SPT416; RC172c5 migration: -> V2-RC172c5-SPT416; RC172c6 migration: -> V2-RC172c6-SPT416; RC173 migration: -> V2-RC173-SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(pl.Contains("V2-RC175a-SPT416") && pl.Contains("Vault/Climb links (VaultClimb)") && pl.Contains("class names (walk, drop, vault/climb)"),
        "RC170: version marker and the F12 07 / 14 / 16 descriptions name Vault/Climb");
    string rt = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt.Contains("VaultClimbExecutor") && !rt.Contains("VaultClimbPolicy") && !rt.Contains("InjectVault"), "RC170: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 17. RC170b (raids 20261113-203316 / 204049): F12 sweep bots stood still with a path and full input (IdlePlayerState,
//     2.9 - 17 m from the player) and a Vault entry kept one heading for seconds. Adaptive Bot Culling ("Disable AI",
//     "Only suppress when culled", "Disable body Animator") stops a culled bot's brain, mover, steering and animator,
//     and it loads after Bot Traversal, as do ABPS and ORBIT, whose guards were therefore never installed.
// =====================================================================================================
{
    // 17.1 the rule
    Check(BotTraversal.CoreV2.Host.CullingPolicy.Exempt(true, false) == "test" && BotTraversal.CoreV2.Host.CullingPolicy.Exempt(true, true) == "test" &&
          BotTraversal.CoreV2.Host.CullingPolicy.Exempt(false, true) == "agent" && BotTraversal.CoreV2.Host.CullingPolicy.Exempt(false, false) == null,
        "RC170b: an F12 test bot, or a bot whose traversal agent holds the body, is exempt from ABC culling; every other bot keeps ABC's decision");

    // 17.2 the patch: the three per-bot decisions ABC makes, only ever towards 'keep running'
    string ce = Read("CoreV2", "Host", "CullingExemption.cs");
    Check(ce.Contains("PluginType = \"AdaptiveBotCulling.Plugin\"") && ce.Contains("SuppressTargets = { \"ShouldSuppressAi\" }") &&
          ce.Contains("CulledTarget = \"IsPlayerCulled\"") && ce.Contains("VisibleTarget = \"IsPlayerEffectivelyVisible\""),
        "RC170b: ABC's ShouldSuppressAi (brain / mover), IsPlayerCulled (look sensing) and IsPlayerEffectivelyVisible (animator) are the patched decisions");
    string sup = Method(ce, "private static void SuppressPostfix(object __0, ref bool __result)");
    string cul = Method(ce, "private static void CulledPostfix(object __0, ref bool __result)");
    string vis = Method(ce, "private static void VisiblePostfix(object __0, ref bool __result)");
    Check(sup.Contains("if (!__result) return;") && sup.Contains("__result = false;") && !sup.Contains("__result = true") &&
          cul.Contains("if (!__result) return;") && cul.Contains("__result = false;") && !cul.Contains("__result = true") &&
          vis.Contains("if (__result) return;") && vis.Contains("__result = true;") && !vis.Contains("__result = false"),
        "RC170b: the postfixes only lift a cull (suppress -> false, culled -> false, visible -> true), never cull a bot ABC keeps");
    Check(ce.Contains("CullingPolicy.Exempt(test, agent)") && ce.Contains("Agent.AgentHost.HoldsBody(bot)") && ce.Contains("TestTools.TestBotRoster.IsTest(player.ProfileId)") &&
          !Regex.IsMatch(ce, @"Patch\(plugin, ""(UpdateBotCulling|ApplyBotCullingState|EvaluateBotVisibility)"""),
        "RC170b: exempt = test bot or agent holds the body; renderer culling (UpdateBotCulling / ApplyBotCullingState) is left to ABC");

    // 17.3 late installation: mods that load after Bot Traversal are patched on the first raid frame
    string plugin = Read("BotTraversalPlugin.cs");
    // RC174b migration: the test tools tick takes the hosts' timer for its own parts (was: "TestTools.TestToolsHost.Tick(world);")
    int late = plugin.IndexOf("TestBotHostility.EnsureLateTargets();"), cull = plugin.IndexOf("Host.CullingExemption.EnsureInstalled();"), tick = plugin.IndexOf("TestTools.TestToolsHost.Tick(world, ref hostAt);");
    Check(late > 0 && cull > late && tick > cull && plugin.Contains("Host.CullingExemption.ResetRaid();"),
        "RC170b: ABPS / ORBIT guards and the ABC exemption install on the first raid frame, before the test tools tick; counters reset with the raid");
    string th = Read("CoreV2", "TestTools", "TestBotHostility.cs");
    string install = Method(th, "internal static void Install(Harmony harmony)");
    string lateM = Method(th, "internal static void EnsureLateTargets()");
    Check(!install.Contains("NonWavesSpawnSystemPatch") && !install.Contains("Orbit.Brain.OrbitBrainLayer") &&
          lateM.Contains("NonWavesSpawnSystemPatch:AttemptToDespawnBot") && lateM.Contains("Orbit.Brain.OrbitBrainLayer") && lateM.Contains("if (lateDone || lateHarmony == null) return;"),
        "RC170b: the ABPS despawn guard and the ORBIT exclusion moved out of Awake (their types did not exist yet) into the late, once-only install");
    Check(Method(ce, "internal static void EnsureInstalled()").Contains("if (done) return;"), "RC170b: the ABC exemption installs once");

    // 17.4 telemetry (G6): test.spawn says what is installed, test.stuck / test.result / the vault trace say whether ABC tried
    Check(Read("CoreV2", "TestTools", "TestBotSpawner.cs").Contains("cullingExemption = global::BotTraversal.CoreV2.Host.CullingExemption.Summary()") &&
          Read("CoreV2", "TestTools", "TestBotSpawner.cs").Contains("orbitExclusion = TestBotHostility.OrbitExclusionInstalled") &&
          Regex.Matches(Read("CoreV2", "TestTools", "TestBotTargets.cs"), @"culling = global::BotTraversal\.CoreV2\.Host\.CullingExemption\.Probe\(").Count == 2 &&
          Read("CoreV2", "Agent", "AgentVault.cs").Contains("culling = global::BotTraversal.CoreV2.Host.CullingExemption.Probe(Bot)"),
        "RC170b: test.spawn carries the installed guards; test.stuck, test.result and the vault trace carry the per-bot ABC override counts");
    string rt17 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt17.Contains("CullingExemption") && !rt17.Contains("AdaptiveBotCulling"), "RC170b: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 18. RC170c (raid 20261113-214038, a full num6 sweep): Scavs rarely turned to the entry and walked into it sideways
//     (59 Vault entries blocked on heading 13 - 30 degrees for seconds; SAIN's smooth turn owns the steering), the
//     sweep teleported the bot between up to 7 start points per attempt and 70 of 148 attempts were unrouted, every
//     Climb that ended on top of the obstacle waited out the 3 s landing and was teleported by the arbiter instead of
//     stepping down (13 landingInvalid), #154 was taken over 1.56 m from its entry behind Fence_concrete_01, and bots
//     far from the player were put to sleep by ORBIT Ghost Mode (220 / 250 m).
// =====================================================================================================
{
    // 18.1 facing: the step, when to turn directly, and the lead-in
    Check(FacingPolicy.Step(30f, 9f) == 9f && FacingPolicy.Step(-30f, 9f) == -9f && FacingPolicy.Step(4f, 9f) == 4f && FacingPolicy.Step(-4f, 9f) == -4f &&
          FacingPolicy.Step(0.04f, 9f) == 0f && FacingPolicy.Step(float.NaN, 9f) == 0f && FacingPolicy.Step(10f, 0f) == 0f && FacingPolicy.Step(10f, float.NaN) == 0f,
        "RC170c: a body turn steps toward the error, never past it, at most the frame's step; nothing within 0.05 degrees or on NaN");
    Check(FacingPolicy.Direct(true, 1.6f, 0f) && !FacingPolicy.Direct(true, 1.4f, 0f) && !FacingPolicy.Direct(true, float.NaN, 9f) &&
          !FacingPolicy.Direct(false, 25f, 0.29f) && FacingPolicy.Direct(false, 25f, 0.3f) && !FacingPolicy.Direct(false, 19.9f, 5f),
        "RC170c: a Vault / Climb entry turns at once above 1.5 degrees; Walk / Drop give the steering 0.3 s, then turn above 20 degrees");
    Check(!FacingPolicy.LeadInFacesObstacle(0.81f) && FacingPolicy.LeadInFacesObstacle(0.8f) && FacingPolicy.LeadInFacesObstacle(0.2f) && FacingPolicy.LeadInFacesObstacle(float.NaN),
        "RC170c: the lead-in walks facing where it goes until 0.8 m from the run-in point, then faces the obstacle (unknown distance: face it)");
    // simulated turn: from any error up to 180 degrees, every frame rate reaches the Vault entry (8 degrees) within 0.35 s
    float worstTurn = 0f;
    foreach (float fps in new[] { 20f, 30f, 60f, 144f })
        for (float err0 = -180f; err0 <= 180f; err0 += 7.5f)
        {
            float err = err0, t = 0f;
            int frames = 0;
            while (Math.Abs(err) > VaultClimbPolicy.VaultMaxHeading && frames < 1000)
            {
                if (FacingPolicy.Direct(true, Math.Abs(err), 0f)) err -= FacingPolicy.Step(err, FacingPolicy.TurnRateDegrees / fps);
                t += 1f / fps; frames++;
            }
            Must(frames < 1000, () => "the turn converges from " + err0 + " at " + fps + " fps");
            worstTurn = Math.Max(worstTurn, t);
        }
    Check(worstTurn <= (180f - VaultClimbPolicy.VaultMaxHeading) / FacingPolicy.TurnRateDegrees + 1f / 20f + 1e-4f,
        "RC170c: a precise body turn lines up within the Vault heading (8 degrees) in at most " + Math.Round(worstTurn, 3) + " s from any error at 20 - 144 fps (172 / 540 s + one frame)");

    // 18.2 Climb dismount: up on the obstacle after the action, walk on to the settle point (the drop half of the Climb)
    Check(VaultClimbPolicy.Dismount(0.4f, 0f, 0.3f, 0.4f, 1.7f) && VaultClimbPolicy.Dismount(1.2f, -0.5f, 0.6f, 1.4f, 1.9f),
        "RC170c: the raid's Climb landings (0.4 - 1.4 m above the settle point, 1.7 - 1.9 m short of it, not falling) dismount after 0.4 s");
    Check(!VaultClimbPolicy.Dismount(0.39f, 0f, 0.3f, 0.4f, 1.7f) && !VaultClimbPolicy.Dismount(0.5f, 1.01f, 0.3f, 0.4f, 1.7f) && !VaultClimbPolicy.Dismount(0.5f, -1.01f, 0.3f, 0.4f, 1.7f) &&
          !VaultClimbPolicy.Dismount(0.5f, 0f, 0.04f, 0.4f, 1.7f) && !VaultClimbPolicy.Dismount(0.5f, 0f, 0.3f, 0.24f, 1.7f) && !VaultClimbPolicy.Dismount(0.5f, 0f, 0.3f, 0.4f, 0.6f),
        "RC170c: no dismount before 0.4 s, while falling (> 1 m/s), back on the entry side, less than 0.25 m above the settle point, or already at it");
    Check(VaultClimbPolicy.Landed(0.3f, 0f, 0f) == null && VaultClimbPolicy.Landed(0.04f, 0f, 0f) == "vaultBackOnEntrySide" && VaultClimbPolicy.LandingMaxSeconds == 3f,
        "RC170c: the stable-landing rule and its 3 s limit are unchanged");
    string vx3 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs");
    string landing = vx3.Substring(vx3.IndexOf("case VaultPhase.Landing:"), vx3.IndexOf("default:   // Settling") - vx3.IndexOf("case VaultPhase.Landing:"));
    // RC172c3 migration: the grounded wait is VaultClimbPolicy.Rests (a body resting by the settle point counts; was: "if (!grounded || !slow)")
    Check(landing.IndexOf("LandingMaxSeconds") < landing.IndexOf("VaultClimbPolicy.Dismount(") && landing.IndexOf("VaultClimbPolicy.Dismount(") < landing.IndexOf("if (!rests || !slow)") &&
          Regex.IsMatch(landing, @"Dismounted = true;[^}]*Phase = VaultPhase\.Settling;") && landing.Contains("AgentHost.ClimbDismounts++;"),
        "RC170c: the dismount is checked in Landing before the grounded wait (no NavMesh on top of a wall) and hands over to Settling");

    // 18.3 sweep: deterministic unrouted reasons give the link up at once; any other unrouted keeps the three-in-a-row rule
    Check(LinkSweepPolicy.GivesUpAtOnce("noStartPoint") && LinkSweepPolicy.GivesUpAtOnce("routeDoesNotUseLink") && !LinkSweepPolicy.GivesUpAtOnce("issuedRouteDiffers") &&
          !LinkSweepPolicy.GivesUpAtOnce("issue:noPath") && !LinkSweepPolicy.GivesUpAtOnce("Unrouted") && !LinkSweepPolicy.GivesUpAtOnce(null),
        "RC170c: no start point / no planned route through the link are the same every attempt: given up at once");
    var g1 = new LinkSweepPolicy.SweepBook(new[] { 7, 8 }, new[] { 0, 0 }, 3);
    Must(g1.Next(out _, out _), () => "an attempt is due");
    g1.Record(SweepOutcome.Unrouted, "routeDoesNotUseLink", 0.1f);
    Check(g1.Edges[0].GivenUp && g1.Edges[0].GiveUpReason == "routeDoesNotUseLink" && g1.Edges[0].Started == 1 && g1.Next(out var gn, out int ga) && gn.Id == 8 && ga == 1 && g1.Edges[0].Verdict() == "unverified",
        "RC170c: a link no planned route uses costs one attempt, not three teleports and three attempts");
    var g2 = new LinkSweepPolicy.SweepBook(new[] { 7, 8 }, new[] { 0, 0 }, 3);
    Must(g2.Next(out _, out _), () => "an attempt is due");
    g2.Record(SweepOutcome.Unrouted, "issuedRouteDiffers", 0.1f);
    Check(!g2.Edges[0].GivenUp && g2.Next(out var gn2, out int ga2) && gn2.Id == 7 && ga2 == 2,
        "RC170c: an issued route that differs from the plan is retried (the three-in-a-row rule still bounds it)");

    // 18.4 entry line: inside the takeover radius but behind a wall, BotMover keeps the body; passing the staging point still takes over
    AgentStateMachine.Input T() => new AgentStateMachine.Input
    {
        State = AgentState.Tracking, Now = 10f, StateEnteredAt = 10f, EdgeClass = EdgeClass.VaultClimb, LearnedDuration = 1f, CorridorLength = 2f,
        DistanceAtStateEntry = 6f, DistanceToStaging = 0.8f, TakeoverRadius = 1.0f, HasCrossing = true, PathStillContainsCrossing = true, Grounded = true, GroundedStableFor = 1f
    };
    var e1 = T(); e1.EntryLineBlocked = true;
    Check(AgentStateMachine.Decide(e1).Next == AgentState.Tracking && !AgentStateMachine.Decide(e1).Failure, "RC170c: inside the radius with a wall between body and staging: still Tracking (BotMover walks around)");
    var e2 = T(); e2.EntryLineBlocked = true; e2.MoverPastStaging = true;
    Check(AgentStateMachine.Decide(e2).Next == AgentState.Execute && AgentStateMachine.Decide(e2).Reason == "moverPassedStaging", "RC170c: a mover past the staging point takes over even when the line check says blocked");
    var e3 = T();
    Check(AgentStateMachine.Decide(e3).Next == AgentState.Execute && AgentStateMachine.Decide(e3).Reason == "enteredTakeoverRadius", "RC170c: with a free line the takeover radius works as before");
    var e4 = T(); e4.EntryLineBlocked = true; e4.Now = 10f + 60f;
    Check(AgentStateMachine.Decide(e4).Next == AgentState.Idle && AgentStateMachine.Decide(e4).Reason == "trackingTimeout", "RC170c: a deferred takeover is still bounded by the Tracking budget");

    // 18.5 ORBIT Ghost Mode sleep
    Check(BotTraversal.CoreV2.Host.SleepPolicy.Keep(true, false, false) == "test" && BotTraversal.CoreV2.Host.SleepPolicy.Keep(true, true, true) == "test" &&
          BotTraversal.CoreV2.Host.SleepPolicy.Keep(false, true, false) == "follower" && BotTraversal.CoreV2.Host.SleepPolicy.Keep(false, true, true) == "follower" &&
          BotTraversal.CoreV2.Host.SleepPolicy.Keep(false, false, true) == "agent" && BotTraversal.CoreV2.Host.SleepPolicy.Keep(false, false, false) == null,
        "RC170c: test bots and our followers are kept awake for the raid, any other bot only while its agent holds the body");
    string osg = Read("CoreV2", "Host", "OrbitSleepGuard.cs");
    Check(osg.Contains("ApiType = \"Orbit.Api.OrbitBotControl\"") && osg.Contains("ApiMethod = \"SetBotSleepAllowed\"") &&
          osg.Contains("new[] { typeof(BotOwner), typeof(bool), typeof(string) }") && !osg.Contains(".Patch(") && !osg.Contains("Orbit.Systems"),
        "RC170c: ORBIT sleep is blocked only through its public API SetBotSleepAllowed(BotOwner, bool, string); no ORBIT method is patched");
    string osgTick = Method(osg, "internal static void Tick(GameWorld world)");
    Check(osgTick.Contains("if (now < nextTick) return;") && osgTick.Contains("Call(bot, false)") && osgTick.Contains("Call(bot, true)") && osgTick.Contains("!bot.IsDead && Call(bot, true)") &&
          osgTick.Contains("TestTools.TestBotRoster.IsTest(bot)") && osgTick.Contains("Core.FollowerEnvironment.Owns(bot)") && osgTick.Contains("Agent.AgentHost.HoldsBody(bot)"),
        "RC170c: once a second: block new keepers, give sleep back to living bots that no longer need it (an agent that finished)");
    string pl18 = Read("BotTraversalPlugin.cs");
    int osgAt = pl18.IndexOf("Host.OrbitSleepGuard.Tick(world);");
    // RC174b migration: TestToolsHost.Tick(world, ref hostAt) (was: "TestTools.TestToolsHost.Tick(world);")
    Check(osgAt > pl18.IndexOf("Host.CullingExemption.EnsureInstalled();") && osgAt < pl18.IndexOf("TestTools.TestToolsHost.Tick(world, ref hostAt);") && pl18.Contains("Host.OrbitSleepGuard.ResetRaid();"),
        "RC170c: the sleep guard ticks on raid frames (main thread, as ORBIT requires) and resets with the raid");

    // 18.6 static pins: one teleport per attempt after the planned route, body turns only in MotionDriver, telemetry
    string sw18 = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    string plan = Method(sw18, "private static bool PlanAndPlace(TraversalEdge edge, float now, out string why)");
    Check(plan.IndexOf("using (NavQueryObserver.Scope(areas)) ok = NavMesh.CalculatePath(") > 0 &&
          // RC171b migration: "if (!RouteScratch.Contains(current.Id)) continue;" became a block that first holds the
          // competing link and plans the same target again; the teleport still comes only after a route that uses the link
          plan.IndexOf("if (!RouteScratch.Contains(current.Id))") > plan.IndexOf("NavMesh.CalculatePath(") &&
          plan.IndexOf("bot.Mover.Teleport(free);") > plan.IndexOf("if (!RouteScratch.Contains(current.Id))") &&
          Regex.Matches(plan, @"\.Teleport\(").Count == 1 && plan.Contains("return true;") && Regex.Matches(sw18, @"\.Teleport\(").Count == 2 && LinkSweepPolicy.MaxPlaceRetries == 1,   // RC170h: plus at most one re-placement on the same point
        "RC170c: the sweep teleports once per attempt (RC170h: put back once on the same point if it drifted), only to a start point whose planned route (BT's scoped areas) uses the link");
    string placing = Method(sw18, "private static void TickPlacing(float now)");
    Check(!placing.Contains("PlanAndPlace") && Regex.Matches(placing, @"Teleport\(").Count == 1 && placing.Contains("bot.Mover.Teleport(placedAt);") && placing.Contains("\"issuedRouteDiffers\"") &&   // RC170h: only the drift put-back on the same point
          Method(sw18, "private static void TickBetween(float now)").Contains("if (!PlanAndPlace(edge, now, out string why)) { EndAttempt(SweepOutcome.Unrouted, why, now); return; }"),
        "RC170c: no second placement in the same attempt; an attempt without a planned route ends unrouted with its reason");
    Check(Read("CoreV2", "TestTools", "LinkSweepPolicy.cs").Contains("if (outcome == SweepOutcome.Unrouted && GivesUpAtOnce(reason)) { e.GivenUp = true; e.GiveUpReason = reason; }") &&
          Method(Read("CoreV2", "Agent", "AgentHost.cs"), "internal static bool ResetForSweep(BotOwner bot)").Contains("a.EndSnapWatch();"),
        "RC170c: the book applies the at-once give-up; a sweep placement ends the last crossing's snap-back watch (88 false snap-backs)");
    var coreV2Files = Directory.GetFiles(Path.Combine(src, "CoreV2"), "*.cs", SearchOption.AllDirectories);
    Check(coreV2Files.Count(f => File.ReadAllText(f).Contains("player.Rotate(")) == 1 && Read("CoreV2", "Agent", "MotionDriver.cs").Contains("player.Rotate(new Vector2(step, 0f), true)") &&
          Read("CoreV2", "Agent", "MotionDriver.cs").Contains("float step = FacingPolicy.Step(error, maxStepDegrees);"),
        "RC170c: the body is turned in one place (MotionDriver.TurnBody, the single writer), by FacingPolicy's step");
    string ah18 = Read("CoreV2", "Agent", "AgentHost.cs");
    string av18 = Read("CoreV2", "Agent", "AgentVault.cs");
    Check(ah18.Contains("MotionDriver.Face(lease, face);\n                        TurnFacing(face, preciseFacing, now);") || Regex.IsMatch(ah18, @"MotionDriver\.Face\(lease, face\);\s*TurnFacing\(face, preciseFacing, now\);"),
        "RC170c: after the steering target, the agent turns the body (Execute, running)");
    // RC173g migration: LeadInFacesObstacle -> LeadInFacesLink (a superset: within 0.8 m it still faces the obstacle)
    Check(ah18.Contains("LeadInFacesLink(vault.LeadInPoint, vault.Direction, vault.ToRunIn)") && ah18.Contains("{ face = vault.Direction; preciseFacing = true; }") &&
          Method(av18, "private void TurnFacing(Vector3 face, bool precise, float now)").Contains("FacingPolicy.Direct(precise, abs,") &&
          Method(av18, "private void TurnFacing(Vector3 face, bool precise, float now)").Contains("MotionDriver.TurnBody(lease, face, FacingPolicy.TurnRateDegrees * Time.deltaTime);"),
        "RC170c: the Vault / Climb run-in (and the last 0.8 m of the lead-in) turns precisely toward the obstacle; other walking turns loosely");
    Check(Regex.IsMatch(ah18, @"input\.EntryLineBlocked = !pastStaging && input\.DistanceToStaging <= input\.TakeoverRadius && EntryLineBlocked\(\);") &&
          ah18.Contains("(input.DistanceToStaging <= input.TakeoverRadius && !input.EntryLineBlocked)") &&
          Read("CoreV2", "Agent", "AgentEntryLine.cs").Contains("NavMesh.Raycast(from.position, to.position, out NavMeshHit _, PlainAreas)"),
        "RC170c: the entry line is a NavMesh raycast on plain areas, checked only inside the radius and before the staging point");
    Check(ah18.Contains("takeoversDeferredBlocked = TakeoversDeferredBlocked") && ah18.Contains("climbDismounts = ClimbDismounts") && ah18.Contains("bodyTurns = MotionDriver.BodyTurns") &&
          ah18.Contains("orbitSleep = global::BotTraversal.CoreV2.Host.OrbitSleepGuard.Summary()") &&
          av18.Contains("dismounted = vault.Dismounted") && av18.Contains("facing = FacingTrace()") &&
          sw18.Contains("planQueries = PlanQueries, planTeleports = PlanTeleports") && sw18.Contains("teleported = teleportedThisAttempt") &&
          Read("CoreV2", "TestTools", "TestBotSpawner.cs").Contains("orbitSleep = global::BotTraversal.CoreV2.Host.OrbitSleepGuard.Summary()"),
        "RC170c: telemetry (G6) - summary, vault trace, sweep attempt / done and test.spawn carry the new counters");
    string rt18 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt18.Contains("OrbitSleepGuard") && !rt18.Contains("FacingPolicy") && !rt18.Contains("TurnBody") && !rt18.Contains("PlanAndPlace") && !rt18.Contains("EntryLineBlocked") && !rt18.Contains("SetBotSleepAllowed"),
        "RC170c: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 19. RC170d (raid 20261114-100923, a full vault sweep): 14 idle "LinkNotUsed" - the agent never took the link and
//     BotMover snapped the body across (test.jump 1.0 - 2.4 m). The sweep sends every attempt to the same target and
//     GoToPoint without force keeps the old path (IsSameWay), its corner index already past the link: nothing ahead
//     to scan (crossed / missed / crossed). 7 "LinkNotUsed" while the agent was still crossing (the run's 2 m arrival
//     radius reaches over settle). 17 Vault links given up because every planned route took a neighbouring link of
//     the same fence. #122: a vault through a small gate; after the first crossing the gate stood shut (Door Overhaul
//     physics doors; PIT's FollowerDoorAutoClosePatch only touches PIT followers) and the next vaults bounced off it.
// =====================================================================================================
{
    // 19.1 sweep: forced re-path, the link ahead of the mover's corner, scan memory, closer start points
    string sw19 = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    string placing19 = Method(sw19, "private static void TickPlacing(float now)");
    Check(placing19.Contains("TestBotTargets.SetTarget(bot, target, mode, now, true)") &&
          Method(Read("CoreV2", "TestTools", "TestBotTargets.cs"), "internal static string SetTarget(BotOwner bot, Vector3 target, TestTargetMode mode, float now, bool force = false)")
              .Contains("Issue(bot, target, mode, out string pathStatus, out int areas, force)"),
        "RC170d: every sweep attempt forces a new path (the same target kept the last attempt's path, its index past the link)");
    Check(placing19.IndexOf("if (LinkAhead(current.Id))") > placing19.IndexOf("RouteScratch.Contains(current.Id)") &&
          placing19.Contains("why = \"issuedRouteBehindLink\"; RoutesBehindLink++;") && placing19.Contains("AgentHost.ForgetScan(bot);") &&
          Method(sw19, "private static bool LinkAhead(int id)").Contains("int from = Math.Max(0, index - 1);"),
        "RC170d: a run starts only when the link lies ahead of the mover's corner index; the agent re-reads the new path");
    string ah19 = Read("CoreV2", "Agent", "AgentHost.cs");
    string scan19 = Method(ah19, "private bool Scan(float now)");
    Check(scan19.Contains("ReferenceEquals(p, lastScannedPath) && ReferenceEquals(corners, lastScannedCorners) && index == lastScannedIndex") &&
          scan19.Contains("lastScannedCorners = corners;") && Method(ah19, "private void ClearCrossing()").Contains("lastScannedCorners = null;") &&
          Method(ah19, "internal static bool ResetForSweep(BotOwner bot)").Contains("a.ForgetScan();"),
        "RC170d: the idle scan skips only an unchanged path object, corner list and index; a sweep placement forgets the last scan");
    LinkSweepPolicy.StartOffset(7, 0f, 1f, out float n7x, out float n7z);
    LinkSweepPolicy.StartOffset(8, 0f, 1f, out float n8x, out float n8z);
    LinkSweepPolicy.StartOffset(6, 0f, 1f, out float r6x, out float r6z);
    Check(Math.Abs(n7x) < 1e-3f && Math.Abs(n7z + 2f) < 1e-3f && Math.Abs(n8x) < 1e-3f && Math.Abs(n8z + 1.2f) < 1e-3f &&
          Math.Abs(Math.Sqrt(r6x * r6x + r6z * r6z) - LinkSweepPolicy.RingMetres) < 1e-3,
        "RC170d: the last start points are 2 and 1.2 m straight back (after the 7 / 5 / 3.5 m and ring points, whose order is unchanged)");

    // 19.2 sweep: a run that arrives while the agent crosses the link under test waits for the agent's note
    Check(LinkSweepPolicy.DefersRunEnd("arrived", 132, 132) && !LinkSweepPolicy.DefersRunEnd("arrived", -1, 132) && !LinkSweepPolicy.DefersRunEnd("arrived", 27, 132) &&
          !LinkSweepPolicy.DefersRunEnd("timeout", 132, 132) && !LinkSweepPolicy.DefersRunEnd(null, 132, 132) && !LinkSweepPolicy.DefersRunEnd("arrived", -1, -1),
        "RC170d: only an 'arrived' run while the agent holds the link under test is deferred (idle, another link, a timeout: as before)");
    Check(LinkSweepPolicy.DeferredRunSeconds >= 8f && LinkSweepPolicy.DeferredRunSeconds < LinkSweepPolicy.AttemptTimeoutSeconds,
        "RC170d: the deferred wait is bounded (8 s or more for a landing and settle, well under the attempt timeout)");
    string fin19 = Method(sw19, "internal static void OnRunFinished(BotOwner who, string runOutcome)");
    string run19 = Method(sw19, "private static void TickRunning(float now)");
    Check(fin19.IndexOf("LinkSweepPolicy.DefersRunEnd(runOutcome, AgentHost.BusyEdge(bot), current.Id)") > 0 &&
          fin19.IndexOf("deferredRun = runOutcome;") < fin19.IndexOf("pendingOutcome = runOutcome == \"timeout\"") &&
          run19.IndexOf("if (hasPending)") < run19.IndexOf("if (deferredRun != null)") &&
          run19.Contains("if (AgentHost.BusyEdge(bot) != current.Id)") && run19.Contains("\"agentStillBusy:\"") &&
          Method(sw19, "private static void EndAttempt(SweepOutcome outcome, string reason, float now)").Contains("deferredRun = null;"),
        "RC170d: the agent's crossing note wins over a deferred run end; an idle agent without a note is LinkNotUsed, a stuck one Failed after the wait");
    Check(Method(ah19, "internal static int BusyEdge(BotOwner bot)").Contains("a.State != AgentState.Idle ? a.EdgeId : -1"),
        "RC170d: BusyEdge is the held link of a non-idle agent, -1 otherwise");

    // 19.3 doors on Vault / Climb links
    Check(DoorPolicy.AppliesTo(0, false) && DoorPolicy.AppliesTo(0, true) && DoorPolicy.AppliesTo(2, false) && !DoorPolicy.AppliesTo(2, true) &&
          !DoorPolicy.AppliesTo(1, false) && !DoorPolicy.AppliesTo(3, false),
        "RC170d: doors are looked for on Walk links and on Vault / Climb links until the injection (never on Drop / Jump, never while EFT owns the body)");
    Check(DoorPolicy.Decide(DoorPolicy.Shut, true, 0.2f, 0.5f, float.PositiveInfinity, 0f, 0f) == DoorAction.Open &&
          DoorPolicy.Decide(DoorPolicy.Open, true, 0.2f, 0f, float.PositiveInfinity, 1f, 0f) == DoorAction.WalkOn &&
          DoorPolicy.Decide(DoorPolicy.Locked, false, 0.2f, 0.5f, float.PositiveInfinity, 0f, 0f) == DoorAction.FailLocked,
        "RC170d: the Walk door rule is reused unchanged (a shut gate at the handle is opened, an open one walked on, a locked one fails)");
    string vx19 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs");
    string find19 = Method(vx19, "internal EFT.Interactive.Door FindDoorOnLine(Player player, bool afterInjection = false)");
    Check(find19.Contains("if (Injected && !afterInjection) return null;") && find19.Contains("c.GetComponentInParent<EFT.Interactive.Door>()") &&
          find19.Contains("c.transform.IsChildOf(self)") && find19.Contains("Physics.CapsuleCastNonAlloc("),
        "RC170d: the door is the nearest Door whose collider a capsule along the travel line hits (own body ignored), only before the injection");
    string hold19 = Method(vx19, "internal void HoldForDoor(float now)");
    Check(hold19.Contains("entryStartedAt += dt;") && hold19.Contains("lastProgressAt = now;") && hold19.Contains("stableSince = -1f;"),
        "RC170d: waiting at a door stops the entry clock and the progress clock and restarts the stable-entry timer");
    int execAt = ah19.IndexOf("case AgentState.Execute:");
    int vbranch = ah19.IndexOf("else if (edgeClass == EdgeClass.VaultClimb)", Math.Max(0, execAt));
    int vdoor = vbranch < 0 ? -1 : ah19.IndexOf("DoorAction door = TickDoor(player, now, out string doorFailure);", vbranch);
    int vtick = vbranch < 0 ? -1 : ah19.IndexOf("status = TickVault(player, now, out dir);", vbranch);
    Check(vdoor > 0 && vdoor < vtick && ah19.Contains("else if (DoorPolicy.Holds(door)) { vault.HoldForDoor(now); status = ExecutorStatus.Running; dir = Vector3.zero; doorHolding = true; }"),
        "RC170d: in Execute the Vault / Climb door rule runs before the executor; while it holds, the vault does not tick (no injection at a shut door)");
    string ad19 = Read("CoreV2", "Agent", "AgentDoors.cs");
    Check(Method(ad19, "private DoorAction TickDoor(Player player, float now, out string failure)").Contains("DoorPolicy.AppliesTo((int)edgeClass, vault.Injected)") &&
          Method(ad19, "private void FindDoorAhead(Vector3 body, Player player)").Contains("Door onLine = vault.FindDoorOnLine(player);"),
        "RC170d: the door scan uses the travel line for Vault / Climb and the corridor and door links for Walk");
    string av19 = Read("CoreV2", "Agent", "AgentVault.cs");
    Check(av19.Contains("door = DoorOnLine()") && av19.Contains("doorHeld = Math.Round(vault.DoorHeldSeconds, 2), doorAfter = vault.Injected ? DoorOnLineAfter() : null") &&
          ad19.Contains("cls = edgeClass.ToString(), action") && sw19.Contains("runEndsDeferred = RunEndsDeferred, runEndsDeferredResolved = RunEndsDeferredResolved, routesBehindLink = RoutesBehindLink") &&
          sw19.Contains("runEndDeferred = deferred != null") && Read("CoreV2", "TestTools", "TestBotTargets.cs").Contains("to = V(target), force,"),
        "RC170d: telemetry (G6) - door on the line at the takeover and after the crossing, door events by class, deferred run ends, forced targets");
    string rt19 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt19.Contains("FindDoorOnLine") && !rt19.Contains("HoldForDoor") && !rt19.Contains("DefersRunEnd") && !rt19.Contains("ForgetScan") && !rt19.Contains("LinkAhead"),
        "RC170d: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 20. RC170e (raid 20261114-112235, vault sweep on RC170d: 23 crossed, the skips left were neighbours on the same
//     fence). Learning hygiene: the real legacy failures (skillevidence.json; nativeproven's FailedExecutions is never
//     filled), bot-only Vault / Climb records without an obstacle (#114 by the bridge), origin endpoints (#144), reversed
//     approach (#110), failed demonstrations (never succeeded natively), one Vault / Climb link per crossing, and Core
//     v2's own outcome ledger outside Data/Learning. Doors: EFT's BotDoorOpener closed the #122 gate on the vaulting bot's
//     way (no LastOpenByBotTime stamp on a Vault / Climb door); an open gate was not seen (its frame was hit, not its leaf).
// =====================================================================================================
{
    // 20.1 quarantine rules
    var e20 = new SkillEvidence();
    var v20 = new V2Outcomes();
    V3 a20 = new V3(10f, 0f, 10f), b20 = new V3(12f, 0f, 10f), fwd20 = new V3(1f, 0f, 0f), back20 = new V3(-1f, 0f, 0f), nan20 = new V3(float.NaN, float.NaN, float.NaN);
    Check(LearningHygiene.EndpointValid(a20) && !LearningHygiene.EndpointValid(new V3(0f, 0f, 0f)) && !LearningHygiene.EndpointValid(new V3(0.01f, -0.02f, 0.03f)) &&
          !LearningHygiene.EndpointValid(nan20) && LearningHygiene.EndpointValid(new V3(0f, 3f, 0f)),
        "RC170e: an endpoint at the world origin or not a number is invalid (#144 SettledEnd 0,0,0)");
    Check(LearningHygiene.Quarantine(EdgeClass.Walk, a20, new V3(0f, 0f, 0f), fwd20, true, null, false, e20, false, v20) == "endpointInvalid" &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, false, null, false, e20, false, v20) == "noDemonstratedObstacle" &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, false, "Collider", false, e20, false, v20) == null &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, null, false, e20, false, v20) == null &&
          LearningHygiene.Quarantine(EdgeClass.Drop, a20, b20, fwd20, false, null, false, e20, false, v20) == null,
        "RC170e: a Vault / Climb never shown by the player and without an obstacle is quarantined (#114, #131); a demonstration or a named obstacle is kept");
    Check(LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, back20, true, "x", false, e20, false, v20) == "approachReversed" &&
          LearningHygiene.ApproachReversed(a20, b20, back20) && !LearningHygiene.ApproachReversed(a20, b20, fwd20) &&
          !LearningHygiene.ApproachReversed(a20, new V3(10.3f, 0f, 10f), back20) && !LearningHygiene.ApproachReversed(a20, b20, nan20),
        "RC170e: a Vault / Climb whose learned approach runs against its span (0.6 m or longer) is quarantined (#110)");
    var never20 = new SkillEvidence { Attempts = 2, Successes = 0, Failures = 2 };
    var mostly20 = new SkillEvidence { Attempts = 3, Successes = 1, Failures = 2 };
    var fine20 = new SkillEvidence { Attempts = 31, Successes = 18, Failures = 13 };
    Check(LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", true, never20, false, v20) == "neverSucceeded" &&
          LearningHygiene.Quarantine(EdgeClass.Jump, a20, b20, fwd20, true, null, true, mostly20, false, v20) == "legacyMostlyFailed" &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", true, fine20, false, v20) == null &&
          LearningHygiene.Quarantine(EdgeClass.Walk, a20, b20, fwd20, true, null, true, never20, false, v20) == null &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", true, new SkillEvidence { Attempts = 2, Successes = 1, Failures = 1 }, false, v20) == null,
        "RC170e: legacy evidence quarantines a record that never succeeded natively (failed demonstrations) or failed at least as often as it succeeded (3+ attempts); Walk records are not judged by it");
    var v2bad = new V2Outcomes { Attempts = 4, Crossed = 1, Partial = 1, Failed = 2 };
    var v2good = new V2Outcomes { Attempts = 4, Crossed = 3, Failed = 1 };
    var v2few = new V2Outcomes { Attempts = 3, Crossed = 0, Failed = 3 };
    Check(LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", false, e20, true, v2bad) == "coreV2FailureRate" &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", true, mostly20, true, v2good) == null &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", true, mostly20, true, v2few) == "legacyMostlyFailed" &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, true, "x", false, e20, true, v2few) == null &&
          LearningHygiene.Quarantine(EdgeClass.VaultClimb, a20, b20, fwd20, false, null, true, e20, true, v2good) == "noDemonstratedObstacle",
        "RC170e: with 4+ Core v2 attempts in this release Core v2's own verdict decides (under half crossed: quarantined; else the legacy counts are overruled); fewer: the legacy rules");

    // 20.2 one Vault / Climb link per crossing
    Check(LearningHygiene.SameCrossing(a20, b20, fwd20, new V3(11f, 0.2f, 10.8f), new V3(12.9f, 0f, 9.5f), new V3(0.9f, 0f, 0.3f)) &&
          !LearningHygiene.SameCrossing(a20, b20, fwd20, new V3(11.6f, 0f, 10f), b20, fwd20) &&
          !LearningHygiene.SameCrossing(a20, b20, fwd20, a20, b20, back20) &&
          !LearningHygiene.SameCrossing(a20, b20, fwd20, new V3(10f, 0.8f, 10f), b20, fwd20),
        "RC170e: two records are one crossing when entry and exit lie within 1.5 m (0.6 m height) and they run the same way");
    Check(LearningHygiene.Score(100, 0, false, v20) > LearningHygiene.Score(100, 50, false, v20) &&
          LearningHygiene.Score(160, 1, false, v20) > LearningHygiene.Score(68, 18, false, v20) &&
          Math.Abs(LearningHygiene.Score(10, 0, true, new V2Outcomes { Attempts = 2, Crossed = 1, Partial = 1 }) - 15f) < 1e-3f &&
          LearningHygiene.Score(5, 0, true, new V2Outcomes { Attempts = 1, Crossed = 1 }) > LearningHygiene.Score(20, 0, true, new V2Outcomes { Attempts = 1, Failed = 1 }),
        "RC170e: rank = successes x (1 - failure rate)^2, plus Core v2 crossings (+20) and failures (-30, partial -15) of this release");
    TraversalEdge Mk20(int id, EdgeClass c, V3 entry, V3 exit, int ok, int bad) => new TraversalEdge
    {
        Id = id, Key = "k" + id, Kind = c == EdgeClass.VaultClimb ? EdgeKind.Vault : EdgeKind.WalkThrough, Class = c, Entry = entry, Exit = exit,
        Axis = (exit - entry).PlanarUnit, NativeSuccesses = ok, Failures = bad, Publishable = true, Reason = "published"
    };
    var d20 = new List<TraversalEdge>
    {
        Mk20(9, EdgeClass.VaultClimb, a20, b20, 13, 0), Mk20(10, EdgeClass.VaultClimb, new V3(10.5f, 0f, 10.3f), new V3(12.4f, 0f, 10.2f), 6, 0),
        Mk20(119, EdgeClass.VaultClimb, new V3(10.2f, 0f, 9.6f), new V3(11.8f, 0f, 9.7f), 6, 0), Mk20(30, EdgeClass.Walk, a20, b20, 50, 0),
        Mk20(40, EdgeClass.VaultClimb, new V3(30f, 0f, 30f), new V3(32f, 0f, 30f), 2, 0), Mk20(41, EdgeClass.VaultClimb, new V3(30.2f, 0f, 30f), new V3(32.1f, 0f, 30f), 2, 0)
    };
    d20[2].HasEvidence = true; d20[2].Evidence = new SkillEvidence { Attempts = 8, Successes = 5, Failures = 3 };
    int dropped20 = LearningHygiene.Dedupe(d20);
    Check(dropped20 == 3 && d20[0].Publishable && !d20[1].Publishable && d20[1].DuplicateOf == 9 && d20[1].Reason == "duplicate" &&
          !d20[2].Publishable && d20[2].DuplicateOf == 9 && d20[3].Publishable && d20[3].DuplicateOf == -1 &&
          d20[4].Publishable && !d20[5].Publishable && d20[5].DuplicateOf == 40 && d20[1].ReasonDetail.StartsWith("of #9"),
        "RC170e: per crossing the best-ranked Vault / Climb record stays (a tie keeps the lower id); the others become 'duplicate of #n'; Walk links are not touched");
    var ap20 = new List<TraversalEdge> { Mk20(1, EdgeClass.VaultClimb, a20, b20, 3, 0), Mk20(2, EdgeClass.VaultClimb, a20, b20, 3, 0) };
    ap20[1].PlayerValidated = false;
    int q20 = LearningHygiene.Apply(ap20, new Dictionary<string, SkillEvidence> { ["k1"] = never20 }, new Dictionary<string, V2Outcomes> { ["k2"] = v2good });
    Check(q20 == 2 && ap20[0].HasEvidence && ap20[0].Quarantine == "neverSucceeded" && ap20[1].HasV2 && ap20[1].V2.Crossed == 3 &&
          ap20[1].Quarantine == "noDemonstratedObstacle" && PublishPolicy.Eligibility(ap20[0]) == "neverSucceeded",
        "RC170e: Apply joins the evidence and the ledger by ExperienceKey; the publish gate returns the quarantine reason");

    // 20.3 importer: PlayerValidated, obstacle name, skill evidence
    string np20 = "{\"Links\":[{\"ExperienceKey\":\"q1\",\"Kind\":\"Vault\",\"HasSettledStart\":true,\"HasSettledEnd\":true,\"PlayerValidated\":false," +
                  "\"SettledStart\":{\"x\":5,\"y\":0,\"z\":5},\"SettledEnd\":{\"x\":7,\"y\":0,\"z\":5},\"ApproachDirection\":{\"x\":1,\"y\":0,\"z\":0},\"NativeSuccessCount\":8}," +
                  "{\"ExperienceKey\":\"q2\",\"Kind\":\"Climb\",\"HasSettledStart\":true,\"HasSettledEnd\":true,\"SettledStart\":{\"x\":5,\"y\":0,\"z\":9},\"SettledEnd\":{\"x\":7,\"y\":0,\"z\":9}," +
                  "\"ObstacleFingerprint\":{\"Name\":\"gate_colllider\"},\"NativeSuccessCount\":3}]}";
    ImportResult ir20 = LegacyLearningImporter.Import(np20);
    var ev20 = LegacyLearningImporter.ReadEvidence("{\"Records\":[{\"ExperienceKey\":\"q2\",\"NativeAttempts\":31,\"NativeSuccesses\":18,\"NativeFailures\":13,\"ConsecutiveNativeFailures\":1},{\"NativeAttempts\":4}]}");
    Check(ir20.Edges.Count == 2 && ir20.Edges[0].Id == 1 && !ir20.Edges[0].PlayerValidated && ir20.Edges[0].ObstacleName == null &&
          Math.Abs(ir20.Edges[0].Approach.X - 1f) < 1e-4f && ir20.Edges[1].PlayerValidated && ir20.Edges[1].ObstacleName == "gate_colllider" &&
          ev20.Count == 1 && ev20["q2"].Attempts == 31 && ev20["q2"].Failures == 13 && ev20["q2"].Consecutive == 1 &&
          LegacyLearningImporter.ReadEvidence(null).Count == 0 && LegacyLearningImporter.ReadEvidence("{}").Count == 0,
        "RC170e: the importer keeps PlayerValidated (missing: true), the obstacle name and the approach; the evidence is read by ExperienceKey (records without one skipped)");
    Check(ir20.Edges[0].Failures == 0 && ir20.Edges[1].Failures == 0 && PublishPolicy.Eligibility(ir20.Edges[1]) != "failureRateTooHigh",
        "RC170e: the legacy failure counts do not change the RC166 rate gate or the link cost (only the hygiene rules and the duplicate rank use them)");

    // 20.4 Core v2 outcome ledger
    var led20 = new OutcomeLedger { Map = "bigmap" };
    Check(led20.Note("k\"1", "Vault", "R1", "crossed") && led20.Note("k\"1", "Vault", "R1", "failed") && led20.Note("k\"1", "Vault", "R1", "partial") &&
          !led20.Note("k\"1", "Vault", "R1", "unrouted") && !led20.Note(null, "Vault", "R1", "crossed") && !led20.Note("k2", "Vault", "", "crossed") &&
          led20.Entries["k\"1"].Attempts == 3 && led20.Entries["k\"1"].Crossed == 1 && led20.Entries["k\"1"].Partial == 1 && led20.Entries["k\"1"].Failed == 1 && led20.Dirty,
        "RC170e: the ledger counts crossed / partial / failed per ExperienceKey; other outcomes, no key or no release are ignored");
    var cur20 = led20.Current("R1");
    led20.Note("k\"1", "Vault", "R2", "crossed");
    Check(cur20["k\"1"].Attempts == 3 && led20.Entries["k\"1"].Attempts == 1 && led20.Entries["k\"1"].PriorAttempts == 3 && led20.Entries["k\"1"].PriorCrossed == 1 &&
          led20.Current("R1").Count == 0 && led20.Current("R2")["k\"1"].Crossed == 1,
        "RC170e: a new release starts the counts again (the old ones move to Prior*); only this release's counts reach the hygiene rules");
    var rt20 = OutcomeLedger.Parse(led20.ToJson(), "bigmap");
    Check(rt20.Entries.Count == 1 && rt20.Entries["k\"1"].Release == "R2" && rt20.Entries["k\"1"].PriorAttempts == 3 && rt20.Entries["k\"1"].Kind == "Vault" &&
          rt20.Entries["k\"1"].Last == "crossed" && !rt20.Dirty && OutcomeLedger.Parse("", "m").Entries.Count == 0 && OutcomeLedger.Parse("{\"Entries\":{\"x\":{}}}", "m").Entries.Count == 0 &&
          new OutcomeLedger().ToJson().Contains("\"Entries\": {}"),
        "RC170e: the ledger file round-trips (keys escaped); an empty or partial file reads as empty");

    // 20.5 doors: keep open, closing leaf, line fallback, facing
    Check(DoorPolicy.OnTravelLine(1.5f, 0.5f, 0.3f, 3f) && DoorPolicy.OnTravelLine(-0.2f, -0.8f, -1f, 3f) && !DoorPolicy.OnTravelLine(-0.5f, 0f, 0f, 3f) &&
          !DoorPolicy.OnTravelLine(3.2f, 0f, 0f, 3f) && !DoorPolicy.OnTravelLine(1f, 1.0f, 0f, 3f) && !DoorPolicy.OnTravelLine(1f, 0f, 2.5f, 3f),
        "RC170e: a door link whose closed leaf lies within 0.9 m of the travel line (0.3 m behind the run-in point up to the reach) is the door on the line");
    Check(DoorPolicy.LinkFallbackState(DoorPolicy.Open) && DoorPolicy.LinkFallbackState(DoorPolicy.Interacting) && !DoorPolicy.LinkFallbackState(DoorPolicy.Shut) &&
          !DoorPolicy.LinkFallbackState(DoorPolicy.Locked) && Read("CoreV2", "Agent", "DoorLinkIndex.cs").Contains("if (!DoorPolicy.LinkFallbackState(state)) continue;"),
        "RC170e: the door-link fallback takes only open or swinging doors (a shut leaf across the line is hit by the capsule; a shut one beside it is never walked to)");
    Check(DoorPolicy.Closing(DoorPolicy.Interacting, 0.27f, 0.66f) && !DoorPolicy.Closing(DoorPolicy.Interacting, 0.66f, 0.27f) &&
          !DoorPolicy.Closing(DoorPolicy.Open, 0.27f, 0.66f) && !DoorPolicy.Closing(DoorPolicy.Interacting, 0.5f, float.NaN) && !DoorPolicy.Closing(DoorPolicy.Interacting, 0.659f, 0.66f),
        "RC170e: a leaf is closing while an interaction runs and its swing went down since the last tick");
    Check(DoorPolicy.DecideMoving(DoorPolicy.Interacting, true, 0.2f, 1f, float.PositiveInfinity, 0.66f, 0f, true) == DoorAction.Wait &&
          DoorPolicy.DecideMoving(DoorPolicy.Interacting, true, 0.2f, 1f, float.PositiveInfinity, 0.66f, 0f, false) == DoorAction.WalkOn &&
          DoorPolicy.DecideMoving(DoorPolicy.Interacting, true, 0.2f, 7f, float.PositiveInfinity, 0.3f, 0f, true) == DoorAction.FailTimeout &&
          DoorPolicy.DecideMoving(DoorPolicy.Shut, true, 0.2f, 0.5f, float.PositiveInfinity, 0f, 0f, false) == DoorAction.Open,
        "RC170e: a leaf swinging shut is waited for (never walked into at 0.66), within the door time limit; otherwise the RC169d rule");
    Check(DoorPolicy.FacingReady(20f, 0f) && !DoorPolicy.FacingReady(90f, 0.3f) && DoorPolicy.FacingReady(90f, 0.8f) &&
          DoorPolicy.KeepsOpen(DoorPolicy.Open, false) && DoorPolicy.KeepsOpen(DoorPolicy.Interacting, true) && !DoorPolicy.KeepsOpen(DoorPolicy.Shut, false) &&
          DoorPolicy.KeepOpenStampSeconds < 15f,
        "RC170e: the interaction starts facing the door (35 degrees, at most 0.8 s of turning); an open door or one this agent opens is stamped well within EFT's 15 s");

    // 20.6 static pins
    string ad20 = Read("CoreV2", "Agent", "AgentDoors.cs");
    string tick20 = Method(ad20, "private DoorAction TickDoor(Player player, float now, out string failure)");
    Check(tick20.Contains("DoorPolicy.DecideMoving(state, operatable, distance, waited, sinceRequest, swing, now - doorCloserAt, closing)") &&
          tick20.IndexOf("bool closing = DoorPolicy.Closing(state, swing, doorPrevSwing);") < tick20.IndexOf("doorPrevSwing = swing;") &&
          tick20.Contains("if (DoorPolicy.KeepsOpen(state, DoorRequested) && now >= nextDoorStampAt)") && tick20.Contains("DoorLinkIndex.StampOpen(door, now);") &&
          tick20.IndexOf("MotionDriver.ReleaseSprint(lease);") < tick20.IndexOf("player.CurrentManagedState.StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null);") &&
          tick20.Contains("Bot.Mover?.SprintPause(4f);") && tick20.Contains("if (!DoorPolicy.FacingReady(error, now - doorFaceStartedAt))") &&
          tick20.Contains("ps == EPlayerState.DoorInteraction || ps == EPlayerState.Open"),
        "RC170e: the door rule stamps the door open, waits for a closing leaf, faces the door and stops sprinting before EFT's interaction, and records the player state it reached");
    Check(Regex.IsMatch(Method(ad20, "private void LogDoor(string action, byte state, float distance, float waited, float swing)"), @"\n\s*distance = Math\.Round\(distance, 2\), waited = Math\.Round\(waited, 2\),") &&
          ad20.Contains("stateAtOpen = doorStateAtOpen, interactState = DoorRequested ? (bool?)doorSawInteract : null"),
        "RC170e: door events carry distance and waited again (RC170d commented them out) and the interaction state");
    string li20 = Read("CoreV2", "Agent", "DoorLinkIndex.cs");
    Check(li20.Contains("l.LastOpenByBotTime = now;") && li20.Contains("FindObjectsOfType<NavMeshDoorLink>()") && li20.Contains("DoorPolicy.OnTravelLine(along, lateral, r.y, reach)") &&
          Regex.Matches(string.Join("\n", Directory.GetFiles(Path.Combine(src, "CoreV2"), "*.cs", SearchOption.AllDirectories).Select(File.ReadAllText)), @"FindObjectsOfType<NavMeshDoorLink>").Count == 1,
        "RC170e: the door links are collected in one place (once per raid) and stamped with EFT's own keep-open time");
    string find20 = Method(Read("CoreV2", "Agent", "VaultClimbExecutor.cs"), "internal EFT.Interactive.Door FindDoorOnLine(Player player, bool afterInjection = false)");
    Check(find20.IndexOf("if (best == null) best = DoorLinkIndex.OnLine(from, dir, reach);") > find20.IndexOf("Physics.CapsuleCastNonAlloc("),
        "RC170e: the door links are the fallback when the capsule hit no leaf (an open gate's frame)");
    string ls20 = Read("CoreV2", "Host", "OutcomeLedgerStore.cs");
    string flush20 = Method(ls20, "internal static void Flush(string why)");
    Check(ls20.Contains("internal const string Folder = \"CoreV2\";") && ls20.Contains("internal const string Suffix = \".v2outcomes.json\";") && !ls20.Contains("\"Learning\"") &&
          // RC173z1 migration: the atomic write (temporary file, then replace) moved to StoreWriter, on a worker in play (section 74)
          // (was: flush20.IndexOf("File.WriteAllText(tmp, ledger.ToJson());") < flush20.IndexOf("File.Replace(tmp, path, null);") && flush20.Contains("File.Move(tmp, path);"))
          flush20.Contains("json = l.ToJson();") && flush20.IndexOf("json = l.ToJson();") < flush20.IndexOf("StoreWriter.Write(PathFor(map), json, why,") &&
          Read("CoreV2", "Host", "StoreWriter.cs").IndexOf("File.WriteAllText(tmp, job.Content);") < Read("CoreV2", "Host", "StoreWriter.cs").IndexOf("File.Replace(tmp, job.Path, null);") &&
          Read("CoreV2", "Host", "StoreWriter.cs").Contains("File.Move(tmp, job.Path);"),
        "RC170e: the ledger lives in Data/CoreV2 (never Data/Learning) and is written atomically (temporary file, then replace)");
    var learningWriters = Directory.GetFiles(Path.Combine(src, "CoreV2"), "*.cs", SearchOption.AllDirectories)
        .Where(f => { string t = File.ReadAllText(f); return t.Contains("\"Learning\"") && Regex.IsMatch(t, @"File\.(WriteAllText|WriteAllBytes|Replace|Move|Delete|AppendAllText)\("); }).ToArray();
    Check(learningWriters.Length == 0, "RC170e: no Core v2 file both names Data/Learning and writes files (the learning data stays read only)");
    string host20 = Read("CoreV2", "Host", "CoreV2Host.cs");
    Check(host20.IndexOf("ApplyHygiene(mapId);") > host20.IndexOf("edges = r.Edges;") &&
          // RC174 migration: the NavMesh watch's file is written when validation ends, before the dedupe (was: "{ Deduplicate(); ReportValidation(); ...")
          // RC175a migration: the leg chains are built after the dedupe, before the report (was: "Deduplicate(); ReportValidation();")
          host20.Contains("{ NavMeshWatch.Finish(); Deduplicate(); BuildLegChains(); ReportValidation(); cursor = 0; PrivateLinkPublisher.ArmGate(); phase = Phase.Publishing; }") &&
          host20.Contains("OutcomeLedgerStore.Tick(now);") && Method(host20, "internal static void Shutdown(string reason)").Contains("OutcomeLedgerStore.Flush(\"shutdown:\" + reason);") &&
          host20.Contains("ledger.Current(OutcomeLedgerStore.Release)") && host20.Contains("learningFilesWritten = false"),
        "RC170e: hygiene at import (evidence and this release's ledger), dedupe after validation and before publishing, ledger flushed on tick and shutdown");
    Check(Method(Read("CoreV2", "Knowledge", "TraversalGraph.cs"), "internal static string Eligibility(TraversalEdge e)").Contains("if (e.Quarantine != null) return e.Quarantine;"),
        "RC170e: the publish gate refuses quarantined records with their reason");
    string ah20 = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(Method(ah20, "private void NoteOutcome(string outcome)").Contains("if (forcedEpisode) { AgentHost.LedgerForcedSkipped++; return; }") &&
          Method(ah20, "private void NoteOutcome(string outcome)").Contains("if (edge == null || executeStartedAt < 0f) return;") &&
          Method(ah20, "private void Crossed(string reason, float now)").Contains("NoteOutcome(partial ? \"partial\" : \"crossed\");") &&
          Method(ah20, "private bool Detour(string reason, float now, float cooldownSeconds)").Contains("NoteOutcome(\"failed\");") &&
          ah20.Contains("forcedEpisode = true;") && Method(ah20, "private void ClearCrossing()").Contains("forcedEpisode = false;"),
        "RC170e: every executed crossing result reaches the ledger once; test-forced failures never do");
    Check(ah20.Contains("keptOpen = DoorLinkIndex.Stamps, closingWaits = DoorClosingWaits") && ah20.Contains("hygiene = global::BotTraversal.CoreV2.Host.CoreV2Host.HygieneSummary()") &&
          host20.Contains("dupOf = e.DuplicateOf >= 0 ? (int?)e.DuplicateOf : null") && Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs").Contains("\"link.hygiene\", \"v2.ledger\""),
        "RC170e: telemetry (G6) - link.hygiene (import and dedupe), link.edges key / dupOf / evidence / v2, v2.ledger, summary door and hygiene counters");
    string rt20s = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt20s.Contains("LearningHygiene") && !rt20s.Contains("OutcomeLedger") && !rt20s.Contains("DoorLinkIndex") && !rt20s.Contains("DecideMoving"),
        "RC170e: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 21. RC170f (raid 20261115-135430, vault sweep on RC170e: 88 of 90 Vault / Climb takeovers crossed, 2 partial, 0
//     failed). The 13 unrouted attempts were parallel crossings of one long wall (a link every 1.5 - 4 m): the route
//     planned over the link under test was issued over a neighbour. #31's two partials: Climb onto rubble, body 0.52 m
//     from the settle point, the stable landing never seen within 3 s. F12 hint: filtered records were shown as warnings.
// =====================================================================================================
{
    // 21.1 which neighbours a sweep attempt holds off the NavMesh
    Check(LinkSweepPolicy.HoldsNeighbour(2, 2, 1.5f, 1.4f, 0.99f) && LinkSweepPolicy.HoldsNeighbour(2, 2, 6f, 6f, 0.5f) &&
          !LinkSweepPolicy.HoldsNeighbour(2, 2, 6.1f, 1f, 0.99f) && !LinkSweepPolicy.HoldsNeighbour(2, 2, 1f, 6.1f, 0.99f) && !LinkSweepPolicy.HoldsNeighbour(2, 2, 1f, 1f, 0.49f),
        "RC170f: a Vault / Climb link whose entry and exit both lie within 6 m of the tested link's and that crosses the same way (axes within 60 degrees) is held");
    // RC171 migration: a Jump under test holds the parallel Jump links (was: !HoldsNeighbour(3, 3, ...)); a Jump is never held for another class
    Check(!LinkSweepPolicy.HoldsNeighbour(0, 0, 1f, 1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(1, 1, 1f, 1f, 1f) && LinkSweepPolicy.HoldsNeighbour(3, 3, 1f, 1f, 1f) &&
          !LinkSweepPolicy.HoldsNeighbour(2, 3, 1f, 1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(3, 2, 1f, 1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(0, 3, 1f, 1f, 1f) &&
          !LinkSweepPolicy.HoldsNeighbour(2, 0, 1f, 1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(2, 1, 1f, 1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(0, 2, 1f, 1f, 1f),
        "RC170f/RC171: Walk and Drop links are never held (a route may need them in series: Walk chain #215 -> #214, Walk -> Drop chains); Jump holds only Jump");
    // the wall of raid 20261115-135430 (entry, exit of the published Vault / Climb links)
    var wall21 = new (int id, float ex, float ez, float xx, float xz)[]
    {
        (36, -5.6f, 9.4f, -6.9f, 10.4f), (130, -6.9f, 7.9f, -8.5f, 8.9f), (9, -9.2f, 4.6f, -10.5f, 5.7f), (15, -11.3f, 2.6f, -12.3f, 3.8f),
        (12, -13.1f, 0.9f, -14.1f, 1.9f), (22, -14.2f, -0.1f, -15.1f, 1.0f), (136, -16.2f, -1.7f, -16.6f, 0.1f), (25, -17.9f, -2.9f, -18.3f, -1.2f),
        (115, 163.6f, 30.7f, 164.3f, 34.5f), (142, 159.5f, 30.9f, 159.8f, 32.8f), (108, 10.5f, 5.5f, 8.3f, 6.1f), (117, 10.4f, 5.2f, 6.7f, 6.2f)
    };
    List<int> Held21(int tested)
    {
        var t = wall21.First(w => w.id == tested);
        float ax = t.xx - t.ex, az = t.xz - t.ez, am = MathF.Sqrt(ax * ax + az * az);
        var held = new List<int>();
        foreach (var o in wall21)
        {
            if (o.id == tested) continue;
            float ox = o.xx - o.ex, oz = o.xz - o.ez, om = MathF.Sqrt(ox * ox + oz * oz);
            float dot = (ax * ox + az * oz) / (am * om);
            float de = MathF.Sqrt((o.ex - t.ex) * (o.ex - t.ex) + (o.ez - t.ez) * (o.ez - t.ez));
            float dx = MathF.Sqrt((o.xx - t.xx) * (o.xx - t.xx) + (o.xz - t.xz) * (o.xz - t.xz));
            if (LinkSweepPolicy.HoldsNeighbour(2, 2, de, dx, dot)) held.Add(o.id);
        }
        return held;
    }
    var h22 = Held21(22); var h9 = Held21(9); var h142 = Held21(142); var h108 = Held21(108); var h25 = Held21(25); var h36 = Held21(36);
    Check(h22.Contains(12) && h22.Contains(15) && h22.Contains(136) && h22.Contains(25) && !h22.Contains(9) && !h22.Contains(36) &&
          h9.Contains(130) && h9.Contains(15) && h142.Contains(115) && h108.Contains(117) && h25.Contains(136) && h36.Contains(130) &&
          !h22.Contains(115) && !h142.Contains(22),
        "RC170f: on the raid's wall the neighbours that took the route are held (#22: #12 #15 #136 #25; #9: #130; #142: #115; #108: #117; #25: #136; #36: #130), links elsewhere are not");

    // 21.2 landing window ran out on rubble
    Check(VaultClimbPolicy.LandingTimeoutSettles(0.68f, 0.21f, 0.71f, 0.3f) && VaultClimbPolicy.LandingTimeoutSettles(0.05f, -0.7f, 0.71f, -0.99f),
        "RC170f: the landing window ran out with the body past the raw start, not under the settle window and not falling: it goes on to settle (#31: 0.52 m from the settle point, 0.5 m below)");
    Check(!VaultClimbPolicy.LandingTimeoutSettles(0.04f, 0.21f, 0.71f, 0f) && !VaultClimbPolicy.LandingTimeoutSettles(0.7f, -0.8f, 0.71f, 0f) && !VaultClimbPolicy.LandingTimeoutSettles(0.7f, 0.2f, 0.71f, -1.5f),
        "RC170f: back on the entry side, under the settle window or still falling stays landingInvalid");
    Check(VaultClimbPolicy.Settled(0.52f, 0.21f - 0.71f),
        "RC170f: where #31 stood counts as settled once it gets there (0.52 m planar, 0.5 m below)");
    string vx21 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs");
    string land21 = vx21.Substring(vx21.IndexOf("case VaultPhase.Landing:"), vx21.IndexOf("default:   // Settling") - vx21.IndexOf("case VaultPhase.Landing:"));
    // RC173j migration: the measured vertical speed (VerticalSpeedMeter; was "LandingTimeoutSettles(Forward, pos.y, settle.y, player.Velocity.y)")
    Check(land21.Contains("if (!VaultClimbPolicy.LandingTimeoutSettles(Forward, pos.y, settle.y, float.IsNaN(vy) ? 0f : vy)) return Fail(\"landingInvalid\", null);") &&
          land21.IndexOf("LandingTimeoutSettles") < land21.IndexOf("VaultClimbPolicy.Dismount(") && land21.Contains("Phase = VaultPhase.Settling;") &&
          land21.Contains("LandingUnsteady = true;") && land21.Contains("AgentHost.LandingsUnsteady++;") && !land21.Contains("> VaultClimbPolicy.LandingMaxSeconds) return Fail(\"landingInvalid\""),
        "RC170f: the executor's landing timeout asks LandingTimeoutSettles before failing and settles from where the body stands");
    Check(Method(vx21, "internal bool Begin(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player, float now)").Contains("LandForward = 0f;"),
        "RC170f: landForward starts at 0 for every crossing (it was kept from the last link: #31's 0.86 came from another link)");

    // 21.3 the sweep holds and releases
    string sw21 = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    string between21 = Method(sw21, "private static void TickBetween(float now)");
    Check(between21.IndexOf("HoldNeighbours(edge);") > 0 && between21.IndexOf("HoldNeighbours(edge);") < between21.IndexOf("PlanAndPlace(edge, now, out string why)") &&
          Method(sw21, "private static void EndAttempt(SweepOutcome outcome, string reason, float now)").Contains("ReleaseHolds(\"attemptEnd\");") &&
          Method(sw21, "private static void Finish(string reason)").Contains("ReleaseHolds(\"sweep:\" + reason);") &&
          Method(sw21, "private static void HoldNeighbours(TraversalEdge edge)").Contains("LinkSweepPolicy.HoldsNeighbour((int)edge.Class, (int)o.Class,") &&
          Method(sw21, "private static void HoldNeighbours(TraversalEdge edge)").StartsWith("private static void HoldNeighbours(TraversalEdge edge)\n        {\n            ReleaseHolds(\"nextAttempt\");"),
        "RC170f: the neighbours are held before the route is planned and released when the attempt ends, before the next one and when the sweep stops");
    Check(sw21.Contains("held = HeldNow.ToArray()") && sw21.Contains("attemptsWithHolds = AttemptsWithHolds, heldTotal = HeldTotal, holdReaddFailures = PrivateLinkPublisher.HoldReaddFailures"),
        "RC170f: telemetry - each sweep attempt lists the links it held; the sweep summary counts holds and failed re-adds");
    string pub21 = Read("CoreV2", "Topology", "PrivateLinkPublisher.cs");
    string hold21 = Method(pub21, "internal static bool Hold(int id)");
    string rel21 = Method(pub21, "internal static int ReleaseHeld(string why)");
    Check(hold21.Contains("NavMesh.RemoveLink(p.Instance)") && hold21.Contains("p.Held = true;") && !hold21.Contains("Links.Remove") &&
          rel21.Contains("NavMesh.AddLink(p.Data)") && rel21.Contains("p.Held = false;") && rel21.Contains("HeldIds.Clear();") && rel21.Contains("Forget(id)") &&
          pub21.Contains("Data = data };") && Method(pub21, "internal static void RevokeAll(string reason, bool log = true)").Contains("if (p.Held) continue;") &&
          Method(pub21, "internal static void RevokeAll(string reason, bool log = true)").Contains("HeldIds.Clear();"),
        "RC170f: a held link keeps its id and edge (only its NavMesh instance goes), comes back with the same data, and is revoked if it cannot be added again; revoke-all skips held instances");
    var holders21 = Directory.GetFiles(Path.Combine(src, "CoreV2"), "*.cs", SearchOption.AllDirectories)
        .Where(f => !f.EndsWith("PrivateLinkPublisher.cs") && Regex.IsMatch(File.ReadAllText(f), @"PrivateLinkPublisher\.(Hold|ReleaseHeld)\(")).Select(Path.GetFileName).ToArray();
    Check(holders21.Length == 1 && holders21[0] == "TestLinkSweep.cs",
        "RC170f: only the F12 sweep holds links (" + string.Join(",", holders21) + ")");

    // 21.4 telemetry and the hint
    // RC172c3 migration: the landing trace goes on with ungroundedRest (was: "... unsteady = vault.LandingUnsteady }")
    Check(Read("CoreV2", "Agent", "AgentVault.cs").Contains("landing = new { frames = vault.LandingFrames, grounded = vault.LandingGroundedFrames, maxVy = Math.Round(vault.LandingMaxVerticalSpeed, 2), unsteady = vault.LandingUnsteady,") &&
          Read("CoreV2", "Agent", "AgentHost.cs").Contains("landingsUnsteady = LandingsUnsteady"),
        "RC170f: telemetry (G6) - vault landing frames / grounded frames / fastest vertical speed / unsteady, summary landingsUnsteady");
    string th21 = Read("CoreV2", "TestTools", "TestToolsHost.cs");
    Check(th21.Contains("bool filtered = e.Quarantine != null || e.DuplicateOf >= 0;") && th21.Contains("(filtered ? \"Filtered from learning data: #\" : \"Not usable: #\")") && th21.Contains(", !filtered);"),
        "RC170f: the link hint names records filtered by the learning hygiene as such, not as a warning");
    string rt21 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt21.Contains("HoldsNeighbour") && !rt21.Contains("ReleaseHeld") && !rt21.Contains("LandingTimeoutSettles"),
        "RC170f: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 22. RC170g (raid 20261115-135430 on RC170e: "122" in the F12 sweep range found no link, and Num5 at the gate did not
//     list it). The importer numbers records in file order and the legacy learner inserts records while you play
//     (223 -> 241): the gate Vault was #122 on RC170c / RC170d and #124 on RC170e; #122 had become an unpublished Vault
//     at (-13.4, -0.25, 1.9). Num5 listed Walk and Drop links only.
// =====================================================================================================
{
    List<TraversalEdge> Records22(params string[] keys)
    {
        var l = new List<TraversalEdge>();
        for (int i = 0; i < keys.Length; i++) l.Add(new TraversalEdge { Id = i + 1, Key = keys[i] });
        return l;
    }
    // 22.1 the first raid with the registry numbers in file order (the numbers you saw before stay)
    var reg22 = new LinkIdRegistry { Map = "bigmap" };
    var a22 = Records22("k1", "k2", "gate", "k4");
    var r22a = reg22.Assign(a22);
    Check(a22.Select(e => e.Id).SequenceEqual(new[] { 1, 2, 3, 4 }) && r22a.Added == 4 && r22a.Kept == 0 && r22a.Moved == 0 && reg22.Highest == 4 && reg22.Dirty,
        "RC170g: the first raid with the registry keeps the file-order numbers and registers every key");
    // 22.2 the learner inserted two records before the gate: the gate keeps its number, the new ones get new numbers
    var reg22b = LinkIdRegistry.Parse(reg22.ToJson(), "bigmap");
    var b22 = Records22("k1", "new1", "k2", "new2", "gate", "k4");
    var r22b = reg22b.Assign(b22);
    int Id22(List<TraversalEdge> l, string k) => l.First(e => e.Key == k).Id;
    Check(Id22(b22, "gate") == 3 && Id22(b22, "k4") == 4 && Id22(b22, "k2") == 2 && Id22(b22, "new1") == 5 && Id22(b22, "new2") == 6 &&
          r22b.Kept == 4 && r22b.Added == 2 && reg22b.Highest == 6,
        "RC170g: records inserted before a link do not move its number (the gate Vault stays #3 here, as #122 would have stayed); new keys get the next numbers");
    // 22.3 a record that left the file keeps its number reserved; a new key never takes it
    var reg22c = LinkIdRegistry.Parse(reg22b.ToJson(), "bigmap");
    var c22 = Records22("k1", "gate", "k4", "new3");
    reg22c.Assign(c22);
    Check(Id22(c22, "new3") == 7 && reg22c.Ids["k2"] == 2 && !c22.Any(e => e.Id == 2 || e.Id == 5 || e.Id == 6),
        "RC170g: a number is never given to another key, even when its record left the file");
    // 22.4 no stable key, or a key seen twice: a new number for this raid only
    var reg22d = LinkIdRegistry.Parse(reg22c.ToJson(), "bigmap");
    var d22 = Records22("k1", "legacy-2", "k1", "gate");
    var r22d = reg22d.Assign(d22);
    Check(d22[0].Id == 1 && d22[3].Id == 3 && d22[1].Id == 8 && d22[2].Id == 9 && r22d.Unkeyed == 1 && r22d.Repeated == 1 &&
          !reg22d.Ids.ContainsKey("legacy-2") && reg22d.Ids["k1"] == 1 && d22.Select(e => e.Id).Distinct().Count() == 4,
        "RC170g: a record without a stable key and a second record with the same key get new numbers that are not registered; numbers stay unique");
    var e22 = Records22("k1", "gate");
    var reg22e = LinkIdRegistry.Parse(reg22d.ToJson(), "bigmap");
    reg22e.Assign(e22);
    Check(!reg22e.Dirty && e22[0].Id == 1 && e22[1].Id == 3,
        "RC170g: nothing new, nothing to write");
    // 22.5 the file
    var p22 = LinkIdRegistry.Parse("{\"Format\":1,\"Map\":\"bigmap\",\"Highest\":5,\"Ids\":{\"a\":1,\"b\":1,\"c\":2.5,\"d\":-3,\"legacy-9\":4,\"e\":9,\"f\":\"x\"}}", "bigmap");
    Check(p22.Ids.Count == 2 && p22.Ids.ContainsKey("e") && p22.Ids.Values.Distinct().Count() == 2 && p22.Highest == 9 &&
          LinkIdRegistry.Parse("", "bigmap").Ids.Count == 0 && LinkIdRegistry.Parse(reg22b.ToJson(), "bigmap").Ids.Count == reg22b.Ids.Count,
        "RC170g: the registry file: one key per number, whole positive numbers only, no legacy-N keys, Highest never below a given number; it reads back what it wrote");

    // 22.6 where it runs
    string host22 = Read("CoreV2", "Host", "CoreV2Host.cs");
    Check(host22.IndexOf("LinkIdStore.Apply(mapId, edges);") > host22.IndexOf("edges = r.Edges;") && host22.IndexOf("LinkIdStore.Apply(mapId, edges);") < host22.IndexOf("ApplyHygiene(mapId);   // RC170e"),
        "RC170g: the numbers are given right after the import, before the learning hygiene and the dedupe (which name the kept link by its number)");
    string store22 = Read("CoreV2", "Host", "LinkIdStore.cs");
    Check(store22.Contains("internal const string Folder = \"CoreV2\";") && store22.Contains("internal const string Suffix = \".linkids.json\";") && !store22.Contains("\"Learning\"") &&
          store22.IndexOf("File.WriteAllText(tmp, reg.ToJson());") < store22.IndexOf("File.Replace(tmp, path, null);") && store22.Contains("if (reg.Dirty)") &&
          store22.Contains("numbering = \"fileOrder\"") && store22.Contains("\"link.ids\""),
        "RC170g: Data/CoreV2/{map}.linkids.json, written atomically and only when a key got a number; unreadable: file order, nothing overwritten; link.ids telemetry");

    // 22.7 Num5 and the sweep
    string th22 = Read("CoreV2", "TestTools", "TestToolsHost.cs");
    // RC171h migration: HintClassMask 0xF -> 0x1F (the crouch Walk links too)
    Check(th22.Contains("PrivateLinkPublisher.Nearest(here, HintClassMask, HintLinks, NearLinks);") && th22.Contains("internal const int HintClassMask = 0x1F;") &&
          th22.Contains("internal const int HintLinks = 4;") && th22.Contains("(sweepable ? \"\" : \" (not swept)\")") && !th22.Contains("EdgeClass.Drop), 3, NearLinks"),
        "RC170g: Num5 lists the four nearest links of every class (Vault / Climb at the gate included); Jump is marked as not swept");
    Check(LinkSweepPolicy.NotSweptReason(122, true, false, "Vault", 2, "tooFewNativeSuccesses") == "#122 (Vault) is not published this raid: tooFewNativeSuccesses" &&
          LinkSweepPolicy.NotSweptReason(999, false, false, null, -1, null) == "#999 is no link on this map" &&
          // RC171 migration: Jump is swept now (was: "#5 (Jump) cannot be swept yet"); a class without an executor still says so
          LinkSweepPolicy.NotSweptReason(5, true, true, "Jump", 3, "published") == "#5 (Jump) is published" &&
          LinkSweepPolicy.NotSweptReason(6, true, true, "Other", 4, "published") == "#6 (Other) cannot be swept yet",
        "RC170g: the sweep says why an asked number is not swept (not on this map, not published and why, class not swept)");
    string sw22 = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    // RC171 migration: Jump is named too (was: "(Walk, Drop, Vault and Climb).")
    Check(sw22.Contains("(Walk, Drop, Vault, Climb and Jump).\" + WhyNotSwept(filter)") && !sw22.Contains("(Walk and Drop only)"),
        "RC170g: the no-match message names the swept classes (it said Walk and Drop only) and the reason per asked number");
    string rt22 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt22.Contains("LinkIdRegistry") && !rt22.Contains("LinkIdStore") && !rt22.Contains("NotSweptReason"),
        "RC170g: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 23. RC170h (raid 20261115-192106 on RC170g: 112 of 112 Vault / Climb takeovers crossed; the user saw a bot pass
//     through an obstacle during the sweep, #153 never swept (0 pass), and the Scav open the gate without the
//     animation). After the placement teleport BotMover kept walking the last attempt's path (median 1.9 m in the
//     0.8 s wait; #15 went through the wall and its route then needed no link). #153 shares its crossing with the
//     DropDown #83, which every plan used. The door interaction started in the tick the body was stopped (state Run)
//     and BotMover kept writing movement during it.
// =====================================================================================================
{
    // 23.1 placement
    Check(!LinkSweepPolicy.Drifted(0.75f) && LinkSweepPolicy.Drifted(0.76f) && LinkSweepPolicy.Drifted(2.14f) && LinkSweepPolicy.Drifted(1.73f) && LinkSweepPolicy.MaxPlaceRetries == 1,
        "RC170h: a body more than 0.75 m from its placement when the target is sent has drifted (#15 2.14 m, #109 1.73 m)");
    string sw23 = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    string place23 = Method(sw23, "private static bool PlanAndPlace(TraversalEdge edge, float now, out string why)");
    string stop23 = Method(sw23, "private static void StopOldPath()");
    string tick23 = Method(sw23, "private static void TickPlacing(float now)");
    Check(place23.IndexOf("StopOldPath();") > place23.IndexOf("bot.Mover.Teleport(free);") && stop23.Contains("using (TestBotMotionGuard.Issue()) bot.Mover?.Stop();") &&
          stop23.Contains("AgentHost.ForgetLookBack(bot);"),
        "RC170h: the placement teleport stops BotMover's last path (BotMover.Stop) and drops the look-back watch of the last crossing");
    Check(tick23.IndexOf("LinkSweepPolicy.Drifted(lastDrift)") > 0 && tick23.IndexOf("LinkSweepPolicy.Drifted(lastDrift)") < tick23.IndexOf("TestBotTargets.SetTarget(bot, target, mode, now, true)") &&
          tick23.Contains("if (placeRetries < LinkSweepPolicy.MaxPlaceRetries)") && tick23.Contains("bot.Mover.Teleport(placedAt);") &&
          tick23.Contains("EndAttempt(SweepOutcome.Unrouted, \"placementDrifted\", now);"),
        "RC170h: before the target is sent the body must still stand where it was placed: placed again once, else the attempt is unrouted (placementDrifted)");
    Check(sw23.Contains("drift = Math.Round(lastDrift, 2), placeRetries") && sw23.Contains("placeStops = PlaceStops, placeDrifted = PlaceDrifted, placeRetries = PlaceRetries") && sw23.Contains("\" (\" + (current.Crossed + current.Partial) + \"/\" + current.Counted + \")\"") &&
          !sw23.Contains("current.Crossed + current.Partial + \"/\""),
        "RC170h: telemetry drift / placeRetries per attempt; the sweep message adds crossed and partial (it printed \"20/2\" for 2 + 0 of 2)");
    Check(Read("CoreV2", "Agent", "AgentHost.cs").Contains("internal void ForgetLookBack() { lookWatchUntil = -1f; }"),
        "RC170h: the agent's look-back watch can be dropped (68 look-backs right after a placement, all of the last crossing)");

    // 23.2 the Drop twin of a Vault / Climb
    Check(LinkSweepPolicy.HoldsNeighbour(2, 1, 0.36f, 0.51f, 0.99f) && LinkSweepPolicy.HoldsDropTwin(2, 1, 0.75f, 0.75f, 0.8f) &&
          !LinkSweepPolicy.HoldsDropTwin(2, 1, 0.76f, 0.1f, 1f) && !LinkSweepPolicy.HoldsDropTwin(2, 1, 0.1f, 0.76f, 1f) && !LinkSweepPolicy.HoldsDropTwin(2, 1, 0.1f, 0.1f, 0.79f),
        "RC170h: the DropDown #83 (staging 0.36 m, settle 0.51 m from the gate Vault #153, same way) is held while #153 is swept; a Drop further away or crossing another way is not");
    Check(!LinkSweepPolicy.HoldsNeighbour(2, 1, 1f, 1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(2, 0, 0.1f, 0.1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(2, 3, 0.1f, 0.1f, 1f) &&
          !LinkSweepPolicy.HoldsNeighbour(1, 2, 0.1f, 0.1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(1, 1, 0.1f, 0.1f, 1f) && !LinkSweepPolicy.HoldsNeighbour(2, 1, 0.36f, 0.51f, -0.99f),
        "RC170h: Walk and Jump links, a Drop 1 m away, a Drop crossing the other way (#154 runs back) and anything while a Drop is swept stay published");

    // 23.3 doors
    Check(DoorPolicy.StillForInteraction(true, 2f, 0f) && DoorPolicy.StillForInteraction(false, 0.3f, 0f) && DoorPolicy.StillForInteraction(false, 3f, 0.6f) &&
          !DoorPolicy.StillForInteraction(false, 0.31f, 0.59f),
        "RC170h: the door interaction starts when the body stands (Idle, or planar speed <= 0.3 m/s), or after 0.6 s of waiting for it");
    Check(DoorPolicy.PausesMover(true, false) && !DoorPolicy.PausesMover(true, true) && !DoorPolicy.PausesMover(false, false),
        "RC170h: BotMover is paused from this agent's request until the door is walked through");
    string doors23 = Read("CoreV2", "Agent", "AgentDoors.cs");
    string td23 = Method(doors23, "private DoorAction TickDoor(Player player, float now, out string failure)");
    Check(td23.IndexOf("DoorPolicy.StillForInteraction(IdleState(player), planar, now - doorStillSince)") > 0 &&
          td23.IndexOf("DoorPolicy.StillForInteraction(IdleState(player), planar, now - doorStillSince)") < td23.IndexOf("switch (a)") &&
          td23.IndexOf("Bot.Mover?.MovementPause(DoorPolicy.MoverPauseSeconds, false); AgentHost.DoorMoverPauses++;") < td23.IndexOf("player.CurrentManagedState.StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null);") &&
          td23.Contains("if (DoorPolicy.PausesMover(DoorRequested, doorLogged))") && td23.Contains("SampleDoorInteraction(player, now);") &&
          td23.IndexOf("Bot.Mover?.MovementResume();") > td23.IndexOf("LogDoor(\"opened\", state, distance, waited, swing);"),
        "RC170h: the body stands before EFT's interaction starts, BotMover is paused before the call and while it runs, and resumed when the door is walked through");
    Check(doors23.Contains("interaction = DoorRequested ? new { stillWaited = Math.Round(doorStillWaited, 2), speedAtOpen = Math.Round(doorSpeedAtOpen, 2), trace = doorTrace,") &&
          doors23.Contains("frames = doorFrames, inputFrames = doorInputFrames, moverMovingFrames = doorMoverFrames,") &&   // RC170i: the hand fields follow
          Read("CoreV2", "Agent", "AgentHost.cs").Contains("stillWaits = DoorStillWaits, moverPauses = DoorMoverPauses"),
        "RC170h: telemetry - door events carry the interaction (player states with times, frames with input, frames BotMover wrote), summary stillWaits / moverPauses");
    string rt23 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt23.Contains("StillForInteraction") && !rt23.Contains("HoldsDropTwin") && !rt23.Contains("StopOldPath") && !rt23.Contains("MovementPause"),
        "RC170h: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 24. RC170i (raid 20261115-204700 on RC170h: #154 with the gate shut, 3 opens; "the Scav opens the gate without the
//     hands"). Each interaction went Idle > Approach > DoorInteraction with no input and the gate opened. EFT plays the
//     hands in DoorInteractState's LayHand (StartInteractionAnimation -> MovementContext.SetInteractInHands), which does
//     nothing while Physical.Sprinting is on or the weapon animator is not idling; LayHand then opens the door by its
//     1.6 s fallback. Player.EnableSprint(true) force-stops running animated interactions.
// =====================================================================================================
{
    // 24.1 EFT's hand gate before the request, and LayHand started again once
    Check(DoorPolicy.HandsReady(false, true, 0f) && !DoorPolicy.HandsReady(true, true, 0.99f) && !DoorPolicy.HandsReady(false, false, 0.5f) &&
          DoorPolicy.HandsReady(true, false, 1.0f) && DoorPolicy.HandsReadyMaxSeconds == 1.0f,
        "RC170i: the request waits for EFT's hand gate (sprint off, weapon idling), at most 1 s");
    Check(DoorPolicy.RearmsHands(true, 0f, 0.2f, false, false, true, false) && !DoorPolicy.RearmsHands(true, 0f, 0.2f, true, false, true, false) &&
          !DoorPolicy.RearmsHands(true, 0.02f, 0.5f, false, false, true, false) && !DoorPolicy.RearmsHands(true, 0f, 0.19f, false, false, true, false) &&
          !DoorPolicy.RearmsHands(true, 0f, 0.5f, false, true, true, false) && !DoorPolicy.RearmsHands(true, 0f, 0.5f, false, false, false, false) &&
          !DoorPolicy.RearmsHands(true, 0f, 0.5f, false, false, true, true) && !DoorPolicy.RearmsHands(false, 0f, 0.5f, false, false, true, false),
        "RC170i: LayHand's hands are started again once, 0.2 s in with no hand progress, only when EFT's gate holds and not on the simplified skeleton");
    string doors24 = Read("CoreV2", "Agent", "AgentDoors.cs");
    string td24 = Method(doors24, "private DoorAction TickDoor(Player player, float now, out string failure)");
    string sample24 = Method(doors24, "private void SampleDoorInteraction(Player player, float now)");
    int still24 = td24.IndexOf("DoorPolicy.StillForInteraction(IdleState(player), planar, now - doorStillSince)");
    int hands24 = td24.IndexOf("DoorPolicy.HandsReady(sprintOn, idle, now - doorHandsSince)");
    Check(hands24 > still24 && still24 > 0 && hands24 < td24.IndexOf("switch (a)") &&
          td24.Contains("if (sprintOn) { MotionDriver.ReleaseSprint(lease); try { Bot.Mover?.SprintPause(4f); } catch { } }") &&
          td24.IndexOf("ResetHandWatch();   // RC170i") < td24.IndexOf("player.CurrentManagedState.StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null);"),
        "RC170i: the request goes out after the body stands and EFT's hand gate holds; sprint is released while it is waited for");
    Check(sample24.Contains("MotionDriver.ReleaseSprint(lease);") && sample24.Contains("try { Bot.Mover?.SprintPause(4f); } catch { }") &&
          sample24.Contains("ds = player.MovementContext.CurrentState as DoorInteractState;") && sample24.Contains("layHand = ds._currentState is LayHand;") &&
          sample24.Contains("hand = player.MovementContext.GetHandProgress();") &&
          sample24.IndexOf("doorRearmed = true;") < sample24.IndexOf("ds.StartInteractionAnimation();") && sample24.IndexOf("doorRearmed = true;") > 0,
        "RC170i: while the interaction runs sprint is kept off (and paused), the hand progress is read in LayHand, and EFT's own StartInteractionAnimation is called at most once");
    Check(Method(doors24, "private static bool SprintEnabled(Player player)").Contains("player.MovementContext.IsSprintEnabled") &&
          Method(doors24, "private static bool WeaponIdle(Player player)").Contains("return fa == null || fa.IsIdling();"),
        "RC170i: the gate is read where EFT reads it (MovementContext.IsSprintEnabled = Physical.Sprinting, FirearmsAnimator.IsIdling)");

    // 24.2 telemetry
    Check(doors24.Contains("handsWaited = Math.Round(doorHandsWaited, 2), sprintAtOpen = doorSprintAtOpen, weaponIdleAtOpen = doorIdleAtOpen,") &&
          doors24.Contains("weaponIdleAtLayHand = doorIdleAtLayHand, simplified = doorSimplified, handMax = Math.Round(doorHandMax, 2),") &&
          doors24.Contains("swingAt = Math.Round(doorSwingAt, 2), sprintFrames = doorSprintFrames, rearmed = doorRearmed") &&
          td24.Contains("if (DoorRequested && !doorLogged && doorSwingAt < 0f && swing > 0.05f) doorSwingAt = now - doorRequestedAt;") &&
          Read("CoreV2", "Agent", "AgentHost.cs").Contains("handsWaits = DoorHandsWaits, handRearms = DoorHandRearms, sprintKeptOff = DoorSprintKeptOff"),
        "RC170i: telemetry - the hand gate at the request and in LayHand, hand progress, when the leaf moved (1.6 s = LayHand's fallback), sprint frames, re-armed; summary handsWaits / handRearms / sprintKeptOff");
    string rt24 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt24.Contains("HandsReady") && !rt24.Contains("RearmsHands") && !rt24.Contains("StartInteractionAnimation"),
        "RC170i: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 25. RC170j (raid 20261115-214741 on RC170i: #154, 3 opens, still no hands). Sprint was off throughout; the weapon
//     animator never idled (IsIdling false at the request after 1 s, and in LayHand), so EFT's SetInteractInHands
//     returned before the hands and LayHand's fallback opened the gate (leaf at 2.45 s). EFT's BotDoorOpener and PIT's
//     open-door command (BotDoorOpener.Interact) reach the same StartDoorInteraction on the bot's own MovementState.
// =====================================================================================================
{
    // 25.1 the hand steps without the weapon-idle check, once
    Check(DoorPolicy.ForcesHands(true, 0f, 0.2f, false, false, false, false) && !DoorPolicy.ForcesHands(true, 0f, 0.2f, false, false, true, false) &&
          !DoorPolicy.ForcesHands(true, 0f, 0.2f, true, false, false, false) && !DoorPolicy.ForcesHands(true, 0.02f, 0.5f, false, false, false, false) &&
          !DoorPolicy.ForcesHands(true, 0f, 0.19f, false, false, false, false) && !DoorPolicy.ForcesHands(true, 0f, 0.5f, false, true, false, false) &&
          !DoorPolicy.ForcesHands(true, 0f, 0.5f, false, false, false, true) && !DoorPolicy.ForcesHands(false, 0f, 0.5f, false, false, false, false),
        "RC170j: EFT's hand steps are taken directly once, 0.2 s into LayHand with no hand progress, sprint off, only when the weapon-idle check is what fails, not on the simplified skeleton");
    bool exclusive25 = true;
    foreach (bool idle in new[] { false, true }) foreach (bool spr in new[] { false, true }) foreach (bool simp in new[] { false, true })
        if (DoorPolicy.RearmsHands(true, 0f, 0.5f, false, spr, idle, simp) && DoorPolicy.ForcesHands(true, 0f, 0.5f, false, spr, idle, simp)) exclusive25 = false;
    Check(exclusive25, "RC170j: re-arming EFT's call (weapon idles) and taking its steps directly (weapon does not) never both apply");
    string doors25 = Read("CoreV2", "Agent", "AgentDoors.cs");
    string sample25 = Method(doors25, "private void SampleDoorInteraction(Player player, float now)");
    string force25 = Method(doors25, "private static void ForceDoorHands(Player player, DoorInteractState ds)");
    int fc = force25.IndexOf("mc.CancelInventoryAnimation();"), fr = force25.IndexOf("player.RemoveLeftHandItem(2.5f);"),
        fs = force25.IndexOf("mc.PlayerAnimator.AnimatedInteractions.SetInteraction(id);"), fo = force25.IndexOf("player.OnAnimatedInteraction(id);"),
        fi = force25.IndexOf("mc.SetIKInteraction(ds._grip);");
    Check(fc > 0 && fc < fr && fr < fs && fs < fo && fo < fi && force25.Contains("EInteraction id = (EInteraction)(byte)ds._animationId;") &&
          !force25.Contains("UsedSimplifiedSkeleton") && !force25.Contains("SetDoorInteraction"),
        "RC170j: the steps are EFT's own, in its order (SetInteractInHands after the checks, full skeleton; StartInteractionAnimation's cancel and IK grip)");
    Check(sample25.IndexOf("else if (DoorPolicy.ForcesHands(layHand, hand, now - doorLayHandAt, doorRearmed, SprintEnabled(player), idle, doorSimplified))") >
          sample25.IndexOf("if (DoorPolicy.RearmsHands(") && sample25.IndexOf("doorRearmed = true; doorForced = true;") < sample25.IndexOf("ForceDoorHands(player, ds);") &&
          sample25.Contains("catch (Exception e) { doorForceError = e.GetType().Name; AgentHost.DoorHandForceFaults++; }"),
        "RC170j: one hand attempt per interaction (re-arm or direct), a fault is recorded and leaves EFT's interaction running");
    string ws25 = Method(doors25, "private static string WeaponState(Player player)");
    Check(ws25.Contains("AnimatorStateInfoWrapper info = an.GetCurrentAnimatorStateInfo(1);") && ws25.Contains("name = an.GetStateName(in info);") &&
          ws25.Contains("if (an.IsInTransition(1))"),
        "RC170j: the weapon state is read where FirearmsAnimator.IsIdling reads it (hands animator layer 1), with its name and the state it is going to");

    // 25.2 telemetry
    Check(doors25.Contains("weaponAtOpen = doorWeaponAtOpen, weaponAtLayHand = doorWeaponAtLayHand, weaponTrace = doorWeaponTrace, animationId = doorAnimationId,") &&
          doors25.Contains("forced = doorForced, forceError = doorForceError } : null") &&
          Read("CoreV2", "Agent", "AgentHost.cs").Contains("handForces = DoorHandForces, handForceFaults = DoorHandForceFaults"),
        "RC170j: telemetry - the weapon state at the request, in LayHand and its changes, the door's animation id, hands taken directly / faults");
    string rt25 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt25.Contains("ForcesHands") && !rt25.Contains("ForceDoorHands") && !rt25.Contains("OnAnimatedInteraction"),
        "RC170j: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 26. RC171 Jump executor (docs/CoreV2-JumpContract_zh-TW.md). The legacy native Jump: run along the line into the
//     learned takeoff point (RawStart) in the demonstrated gait, MovementContext.TryJump once inside the takeoff
//     window (forward -clamp(speed x 0.10, 0.10, 0.42) .. +0.16 m, lateral 0.36 m, facing dot 0.955, heading dot
//     0.94, 1.10 m/s, grounded, CanJump, Run / Sprint - Sprint for a Sprint-demonstrated jump), EFT's Jump state within
//     0.65 s. EFT keeps the takeoff direction in the air; the input only keeps its speed (AIR_CONTROL_SAME_DIR).
// =====================================================================================================
{
    // 26.1 the takeoff window, every rule at its boundary
    Check(Math.Abs(JumpPolicy.TakeoffLead(0f) - 0.10f) < Eps && Math.Abs(JumpPolicy.TakeoffLead(2.9f) - 0.29f) < Eps &&
          Math.Abs(JumpPolicy.TakeoffLead(5.4f) - 0.42f) < Eps && Math.Abs(JumpPolicy.TakeoffLead(float.NaN) - 0.10f) < Eps && Math.Abs(JumpPolicy.TakeoffLead(-3f) - 0.10f) < Eps,
        "RC171: the takeoff may come clamp(speed x 0.10 s, 0.10, 0.42) m before the raw start (legacy V4.49 physical trigger horizon)");
    var ok26 = new JumpPolicy.Takeoff { Forward = 0f, Lateral = 0.1f, FacingDot = 0.99f, HeadingDot = 0.99f, Speed = 3f, Grounded = true, CanJump = true, RunState = true };
    JumpPolicy.Takeoff W(Func<JumpPolicy.Takeoff, JumpPolicy.Takeoff> f) => f(ok26);
    Check(JumpPolicy.Block(false, ok26) == null, "RC171: a centred, aligned, moving Run body at the raw start may jump");
    Check(JumpPolicy.Block(false, W(t => { t.Forward = 0.16f; return t; })) == null && JumpPolicy.Block(false, W(t => { t.Forward = 0.161f; return t; })) == "overshot" &&
          JumpPolicy.Block(false, W(t => { t.Forward = -0.30f; return t; })) == null && JumpPolicy.Block(false, W(t => { t.Forward = -0.301f; return t; })) == "early",
        "RC171: forward window: at most 0.16 m past the raw start, not earlier than the speed lead (0.30 m at 3 m/s)");
    Check(JumpPolicy.Block(false, W(t => { t.Lateral = 0.36f; return t; })) == null && JumpPolicy.Block(false, W(t => { t.Lateral = 0.361f; return t; })) == "lateral" &&
          JumpPolicy.Block(false, W(t => { t.Lateral = float.NaN; return t; })) == "lateral",
        "RC171: lateral within 0.36 m of the jump line");
    Check(JumpPolicy.Block(false, W(t => { t.FacingDot = 0.955f; return t; })) == null && JumpPolicy.Block(false, W(t => { t.FacingDot = 0.954f; return t; })) == "facing" &&
          JumpPolicy.Block(false, W(t => { t.HeadingDot = 0.94f; return t; })) == null && JumpPolicy.Block(false, W(t => { t.HeadingDot = 0.939f; return t; })) == "heading",
        "RC171: body facing within dot 0.955 and movement heading within dot 0.94 of the jump direction");
    Check(JumpPolicy.Block(false, W(t => { t.Speed = 1.10f; return t; })) == null && JumpPolicy.Block(false, W(t => { t.Speed = 1.09f; return t; })) == "speed",
        "RC171: at least 1.10 m/s (legacy RollingTraversalMinSpeed; the player's demonstrated speed is no threshold, V4.14)");
    Check(JumpPolicy.Block(false, W(t => { t.Grounded = false; return t; })) == "airborne" && JumpPolicy.Block(false, W(t => { t.Transition = true; return t; })) == "transition" &&
          JumpPolicy.Block(false, W(t => { t.CanJump = false; return t; })) == "canJump",
        "RC171: grounded, not in Transition, CanJump");
    Check(JumpPolicy.Block(false, W(t => { t.RunState = false; t.SprintState = true; return t; })) == null &&
          JumpPolicy.Block(true, W(t => { t.RunState = true; t.SprintState = false; return t; })) == "gait" &&
          JumpPolicy.Block(true, W(t => { t.RunState = false; t.SprintState = true; return t; })) == null &&
          JumpPolicy.Block(false, W(t => { t.RunState = false; t.SprintState = false; return t; })) == "gait",
        "RC171: a Run jump takes off from Run or Sprint; a Sprint-demonstrated jump only from Sprint");

    // 26.2 run-up, lead-in, corrections, after the takeoff
    Check(JumpPolicy.Overshot(0.161f) && !JumpPolicy.Overshot(0.16f), "RC171: past the takeoff point by more than 0.16 m without jumping: missed (back to the run-up point)");
    Check(JumpPolicy.RunUpMetres(false) == 1.6f && JumpPolicy.RunUpMetres(true) == 2.4f &&
          JumpPolicy.NeedsLeadIn(-1.0f, 0f, false) && !JumpPolicy.NeedsLeadIn(-1.2f, 0f, false) && JumpPolicy.NeedsLeadIn(-1.9f, 0f, true) && !JumpPolicy.NeedsLeadIn(-2.0f, 0f, true) &&
          JumpPolicy.NeedsLeadIn(-3f, 0.51f, false) && !JumpPolicy.NeedsLeadIn(-3f, -0.5f, false) && JumpPolicy.NeedsLeadIn(0.5f, 0f, false),
        "RC171: walk back to the run-up point (Run 1.6 m, Sprint 2.4 m) when closer than 0.4 m short of it, past the takeoff point or 0.5 m off the line");
    Check(Math.Abs(JumpPolicy.EntryBudget(2.4f) - 7.4f) < Eps && Math.Abs(JumpPolicy.EntryBudget(float.NaN) - 5f) < Eps && JumpPolicy.MaxCorrections == 2,
        "RC171: the takeoff must come within 5 s plus the walk back; two corrections at most");
    Check(JumpPolicy.AfterTrigger(0.1f, true, true) == "started" && JumpPolicy.AfterTrigger(0.1f, false, false) == "started" &&
          JumpPolicy.AfterTrigger(0.65f, false, true) == null && JumpPolicy.AfterTrigger(0.651f, false, true) == "jumpNoState",
        "RC171: after TryJump, EFT's Jump state or the body off the ground within 0.65 s (legacy ProbeJumpStateEnterTimeout), else jumpNoState");
    Check(JumpPolicy.Landed(2.1f, 4f, 0f, 0f, 0f) == null && JumpPolicy.Landed(1.99f, 4f, 0f, 0f, 0f) == "jumpLandedShort" &&
          JumpPolicy.Landed(3f, 4f, -1.01f, 0f, 0.2f) == "jumpFellShort" && JumpPolicy.Landed(3f, 4f, -0.99f, 0f, 0.2f) == null &&
          JumpPolicy.Landed(3f, 4f, -1.5f, -0.6f, 0.5f) == null && JumpPolicy.Landed(float.NaN, 4f, 0f, 0f, 0f) == "jumpLandedShort",
        "RC171: a stable landing more than 1 m below the landing and settle points fell short; less than half the jump forward did not get across");
    Check(JumpPolicy.Settled(0.6f, 1f) && !JumpPolicy.Settled(0.61f, 0f) && !JumpPolicy.Settled(0.2f, 1.01f), "RC171: settled within 0.6 m and 1 m of height of the settle point");
    Check(JumpPolicy.IsNoAttempt("jumpEntryNotAcquired") && JumpPolicy.IsNoAttempt("jumpTakeoffMissed") && JumpPolicy.IsNoAttempt("jumpCannotSprint") &&
          JumpPolicy.IsNoAttempt("jumpBodyBusy") && JumpPolicy.IsNoAttempt("jumpRefused:stamina") && JumpPolicy.IsNoAttempt("jumpDataMissing") &&
          !JumpPolicy.IsNoAttempt("jumpNoState") && !JumpPolicy.IsNoAttempt("jumpFellShort") && !JumpPolicy.IsNoAttempt("jumpLandedShort") &&
          !JumpPolicy.IsNoAttempt("airborneTimeout") && !JumpPolicy.IsNoAttempt(null),
        "RC171: a jump that never left the ground is no attempt (entry steps); EFT not taking it, falling short and the landing are attempts");

    // 26.3 the arbiter's causes
    Check(FailureLadder.CauseOf("jumpEntryNotAcquired") == FailureCause.EntryInvalid && FailureLadder.CauseOf("jumpTakeoffMissed") == FailureCause.EntryInvalid &&
          FailureLadder.CauseOf("jumpCannotSprint") == FailureCause.ExecutorRefusedBegin && FailureLadder.CauseOf("jumpDataMissing") == FailureCause.ExecutorRefusedBegin &&
          FailureLadder.CauseOf("jumpNoState") == FailureCause.EngineRejected && FailureLadder.CauseOf("jumpRefused:stamina") == FailureCause.EngineRejected &&
          FailureLadder.CauseOf("jumpRefused:condition") == FailureCause.EngineRejected &&
          FailureLadder.CauseOf("jumpFellShort") == FailureCause.FellShort && FailureLadder.CauseOf("jumpLandedShort") == FailureCause.FellShort,
        "RC171: Jump failures map to the arbiter's causes (entry invalid, refused begin, engine rejected - one retry, fell short)");

    // 26.4 simulated run-ups (G8): every takeoff that can be reached is reached before the body overshoots, at 20 / 30
    //      / 60 / 144 fps, Run 2.9 m/s and Sprint 5.4 m/s (the Customs demonstrations), from 3 m back on the line.
    int runs26 = 0;
    foreach (float fps in new[] { 20f, 30f, 60f, 144f })
        foreach (float v in new[] { 1.2f, 2.9f, 5.4f })
            foreach (float start in new[] { -3f, -2.4f, -1.63f })
            {
                float dt = 1f / fps, x = start;
                string first = null;
                int frames = 0;
                while (x < 1f && frames < 1000)
                {
                    var t = new JumpPolicy.Takeoff { Forward = x, Lateral = 0.05f, FacingDot = 0.999f, HeadingDot = 0.999f, Speed = v, Grounded = true, CanJump = true, SprintState = v > 4f, RunState = v <= 4f };
                    string b = JumpPolicy.Block(v > 4f, t);
                    if (b == null) { first = "jump"; break; }
                    if (JumpPolicy.Overshot(x)) { first = "overshot"; break; }
                    x += v * dt; frames++;
                }
                Must(first == "jump", () => "RC171 sim: no takeoff at " + fps + " fps, " + v + " m/s from " + start + " (" + first + ")");
                Must(x >= -JumpPolicy.TakeoffLead(v) - 1e-4f && x <= JumpPolicy.MaxOvershoot + 1e-4f, () => "RC171 sim: takeoff outside the window at " + fps + " fps");
                runs26++;
            }
    Check(runs26 == 36, "RC171: simulated run-ups at 20 / 30 / 60 / 144 fps and 1.2 / 2.9 / 5.4 m/s all take off inside the window (never step over it)");

    // 26.5 importer and publish gate
    string jrec(string mode, string extra) => "{\"Kind\":\"Jump\",\"HasSettledStart\":true,\"HasSettledEnd\":true," +
        "\"SettledStart\":{\"x\":573.54,\"y\":1.35,\"z\":-35.0},\"SettledEnd\":{\"x\":573.03,\"y\":1.13,\"z\":-40.07}," + extra +
        "\"ApproachMode\":\"" + mode + "\",\"ApproachSpeed\":3.579201,\"ApproachDirection\":{\"x\":-0.1,\"y\":0.0,\"z\":-0.99}," +
        "\"NativeSuccessCount\":13,\"FailedExecutions\":0,\"TraversalDuration\":1.4,\"Disabled\":false}";
    string raw26 = "\"RawStart\":{\"x\":573.54,\"y\":1.33,\"z\":-35.03},\"RawEnd\":{\"x\":573.08,\"y\":1.07,\"z\":-39.55},";
    ImportResult jir = LegacyLearningImporter.Import("{\"Links\":[" + string.Join(",", new[] { jrec("Run", raw26), jrec("Sprint", raw26), jrec("Walk", raw26), jrec("Run", "") }) + "]}");
    JumpData jd = jir.Edges[0].Jump;
    Check(jir.Imported == 4 && jir.ImportedJumps == 3 && jd != null && !jd.Sprint && jd.ApproachMode == "Run" && Math.Abs(jd.ApproachSpeed - 3.5792f) < 1e-3f &&
          Math.Abs(jd.RawStart.Z + 35.03f) < 1e-3f && Math.Abs(jd.RawEnd.Z + 39.55f) < 1e-3f && jir.Edges[1].Jump.Sprint && jir.Edges[2].Jump.ApproachMode == "Run" &&
          jir.Edges[3].Jump == null && jir.Edges.All(e => e.Vault == null && e.Lane == null),
        "RC171: the importer reads a Jump record's RawStart / RawEnd and gait (Walk or missing jumps from Run); no raw points, no jump data");
    Check(PublishPolicy.Eligibility(jir.Edges[0]) == null && PublishPolicy.Eligibility(jir.Edges[3]) == "jumpDataMissing",
        "RC171: a Jump link is published only with its takeoff and landing points");

    // 26.6 the agent, the state machine, the sweep
    float jb = AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Jump, 1.4f, 7f, 0f);
    // RC171b migration: upper bound 18 s -> JumpPolicy.MaxExecuteSeconds (24 s): the standing Sprint run-up (4 m) and an
    // entry budget restarted after each correction
    Check(jb >= 8f && jb <= JumpPolicy.MaxExecuteSeconds && JumpPolicy.MaxExecuteSeconds == 24f && AgentStateMachine.Budget(AgentState.Execute, EdgeClass.Jump, 0.3f, 1f, 0f) >= 8f,
        "RC171: Jump Execute budget = the takeoff, the jump, the landing window and the walk to settle, within 8 - 24 s (RC171b)");
    Check(LinkSweepPolicy.Executable(3) && LinkSweepPolicy.ParseFilter("jump").ClassMask == (1 << 3) &&
          LinkSweepPolicy.HoldsNeighbour(3, 3, 3f, 3f, 0.9f) && !LinkSweepPolicy.HoldsNeighbour(3, 3, 3f, 3f, -0.9f) && !LinkSweepPolicy.HoldsNeighbour(3, 3, 6.1f, 3f, 0.9f),
        "RC171: Jump links are swept ('jump' filter); the parallel Jump links crossing the same way within 6 m are held");
    string ah26 = Read("CoreV2", "Agent", "AgentHost.cs");
    string aj26 = Read("CoreV2", "Agent", "AgentJump.cs");
    string md26 = Read("CoreV2", "Agent", "MotionDriver.cs");
    string jx26 = Read("CoreV2", "Agent", "JumpExecutor.cs");
    Check(ah26.Contains("if (now >= CooldownUntil[(int)EdgeClass.Jump]) mask |= 1 << (int)EdgeClass.Jump;") &&
          // RC173s migration: Begin is told whether a stand-in link exists (JumpForwardPolicy rule 2: Run takeoff only with one)
          ah26.Contains("status = TickJump(player, now, out dir);") && ah26.Contains("else if (edgeClass == EdgeClass.Jump) jump.Begin(edge, staging, settle, Bot.GetPlayer, now, jumpHasStandIn);") &&
          ah26.Contains("!(edgeClass == EdgeClass.Jump && jump.Started)"),
        "RC171: Jump is a usable class (unless cooling down), its executor runs in Execute, and no forced test failure fires once the body left the ground");
    string tj = Method(md26, "internal static bool TryJump(in MotionLease lease, out string refused)");
    Check(tj.IndexOf("!player.Physical.CanJump") > 0 && tj.IndexOf("!mc.CanJump") > tj.IndexOf("!player.Physical.CanJump") &&
          tj.IndexOf("mc.TryJump();") > tj.IndexOf("!mc.CanJump") && tj.Contains("JumpRefusals++"),
        "RC171: MotionDriver.TryJump reads EFT's own gates (stamina, body condition) first, so a refusal is reported, then calls MovementContext.TryJump");
    int tryJumps = Directory.GetFiles(Path.Combine(src, "CoreV2"), "*.cs", SearchOption.AllDirectories).Sum(f => Regex.Matches(File.ReadAllText(f), @"\.TryJump\(\)").Count);
    Check(tryJumps == 1 && aj26.Contains("MotionDriver.TryJump(lease, out string refused)") && !jx26.Contains("TryJump()"),
        "RC171: one TryJump call site in Core v2 (MotionDriver), asked for by the agent, never by the executor");
    string tick26 = Method(aj26, "private ExecutorStatus TickJump(Player player, float now, out Vector3 dir)");
    Check(tick26.IndexOf("MotionDriver.Move(lease, jump.Direction, JumpPolicy.RunSpeed, JumpPolicy.RunSpeed);") < tick26.IndexOf("MotionDriver.TryJump(lease") &&
          tick26.Contains("if (jump.WantsSprint) MotionDriver.RequestSprint(lease);") && tick26.Contains("MotionDriver.ReleaseSprint(lease)"),
        "RC171: the run-up input of the takeoff frame is written before TryJump (EFT's Jump state reads the movement at its entry); sprint asked for a Sprint jump, released otherwise");
    string jtick = Method(jx26, "internal ExecutorStatus Tick(BotOwner bot, Player player, float now, bool blockedByBody, out Vector3 direction)");
    Check(jtick.Contains("case JumpPhase.Airborne:") && jtick.Substring(jtick.IndexOf("case JumpPhase.Airborne:")).Contains("direction = dir;") &&
          // RC173s migration: no corrections (walk-backs) - a missed takeoff window fails to the arbiter at once (JumpForwardPolicy rule 4)
          jtick.Contains("string busy = VaultClimbExecutor.BodyBusy(bot, player);") && jtick.Contains("if (JumpForwardPolicy.Missed(Forward)) return Fail(\"jumpTakeoffMissed\", \"overshot:\" + block);") &&
          !jtick.Contains("++Corrections"),
        "RC171: forward input along the jump direction in the air (as the player held forward), the legacy body gates before the takeoff, two corrections (RC173s: none - a miss is the arbiter's)");
    Check(Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("!(edgeClass == EdgeClass.Jump && JumpPolicy.IsNoAttempt(reason))") &&
          Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("jump = inside && edgeClass == EdgeClass.Jump ? JumpTrace() : null,") &&
          ah26.Contains("jump = edgeClass == EdgeClass.Jump ? JumpTrace() : null,") && ah26.Contains("jump = edgeClass == EdgeClass.Jump ? JumpBegin() : null,") &&
          ah26.Contains("jumps = new { crossed = JumpsCrossed, takeoffs = JumpTakeoffs, entryFailures = JumpEntryFailures, noState = JumpNoState, fellShort = JumpFellShort,") &&
          aj26.Contains("\"v2.agent.jump\""),
        "RC171: telemetry (G6) - v2.agent.jump at the takeoff, the jump trace on crossing / result / failure, the summary's jumps");
    string rt26 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!Regex.IsMatch(rt26, @"\bJumpExecutor\b") && !rt26.Contains("JumpPolicy.") && !rt26.Contains("MotionDriver.RequestSprint") && !rt26.Contains("CoreV2.Agent.Jump"),
        "RC171: no feature logic in FollowerTraversalTestRuntime");
    Check(Read("CoreV2", "Knowledge", "TraversalGraph.cs").Contains("if (e.Class == EdgeClass.Jump && e.Jump == null) return \"jumpDataMissing\";") &&
          File.Exists(Path.Combine(src, "..", "..", "docs", "CoreV2-JumpContract_zh-TW.md")),
        "RC171: G4 - the legacy Jump contract table exists before the executor");
}

// =====================================================================================================
// 27. RC171b (raid 20261116-103339, PIT Fireteam 1.1.2): PIT admitted by its follower contract (any plain release
// version), PIT 1.1.2's direct GoToByWay Follow paths guarded, PIT's own gait hysteresis respected; collision yields
// on stairs; Jump standing run-up, takeover before the run-up, raised landings; sweep holds competing links.
// =====================================================================================================
{
    // 27.1 PIT contract admission
    foreach (string v in new[] { "0.9.1", "1.1.1", "1.1.2", "1.2.0", "2.0.0", "10.0.0" })
        Check(BotTraversal.Core.PITCompatibilityPolicy.SupportedStandalone(v), "RC171b: standalone PIT " + v + " goes on to the contract check");
    foreach (string v in new[] { "", "0.9.1.242", "1.1.1-other", "0.9.0", "abc", "1.1", "1.1.1.1", "1234567.0.0" })
        Check(!BotTraversal.Core.PITCompatibilityPolicy.SupportedStandalone(v), "RC171b: embedded, older or malformed PIT identity refused: '" + v + "'");
    Check(BotTraversal.Core.PITCompatibilityPolicy.FollowGaitContractHolds(true, true, true, true, true) &&
          !BotTraversal.Core.PITCompatibilityPolicy.FollowGaitContractHolds(true, true, false, true, true) &&
          !BotTraversal.Core.PITCompatibilityPolicy.FollowGaitContractHolds(false, true, true, true, true),
        "RC171b: the Follow gait handoff needs every FollowAction member (not a reviewed module identity)");
    Check(BotTraversal.Core.PITCompatibilityPolicy.FollowDistanceSane(12f) && !BotTraversal.Core.PITCompatibilityPolicy.FollowDistanceSane(float.PositiveInfinity) &&
          !BotTraversal.Core.PITCompatibilityPolicy.FollowDistanceSane(0.5f) && !BotTraversal.Core.PITCompatibilityPolicy.FollowDistanceSane(101f),
        "RC171b: a follow distance read from PIT is used only when plausible");
    string lpc = Read("LegacyPITCompatibility.cs");
    string gait = Read("Core", "FollowerCapabilityFollowGaitHost.cs");
    string apply27 = Method(gait, "internal static void Apply(Harmony harmony)");
    Check(apply27.IndexOf("FollowGaitContractHolds(") > 0 && apply27.IndexOf("FollowGaitContractHolds(") < apply27.IndexOf("harmony.Patch(") &&
          !Regex.IsMatch(apply27, @"if\s*\(\s*!\s*PITCompatibilityPolicy\.ReviewedFollowBuild") && apply27.Contains("NativeGaitHysteresis=AccessTools.Field(type,\"followSprintRequested\")"),
        "RC171b: the gait patch is admitted by the contract before patching; the reviewed MVID only names the build in the log; PIT's own hysteresis detected");
    Check(Method(gait, "private static void Prefix(CustomLogic __instance,ref bool __0)").Contains("NativeGaitHysteresis"),
        "RC171b: with PIT's own hysteresis (1.1.2 formation sprinting) BT's gait override stands aside");
    Check(lpc.Contains("ContractStatus = \"active\";") && lpc.Contains("ContractStatus = \"contractMissing:\" + missing;") && lpc.Contains("ContractStatus = \"contractMissing:commandReader\";") &&
          lpc.Contains("\"pitTeam.Modules.BossPlayers\"") && lpc.Contains("\"pitTeam.Components.BotFollowerPlayer\""),
        "RC171b: a standalone PIT is attached only with its members present; a refusal names the missing member");
    string mw = Read("Core", "FollowerMovementWriterAuthorityPatch.cs");
    string way = Method(mw, "private static bool PatchBotPathControllerGoToByWay(BotPathController __instance, Vector3[] __0, out long __state)");
    Check(way.IndexOf("IsOriginalPITFollowCall()") > 0 && way.IndexOf("Allow(") > way.IndexOf("IsOriginalPITFollowCall()") &&
          way.Contains("PrepareCapabilityOriginalFollowPath") && way.Contains("PitFollowWaysRefused++") && way.Contains("return false;") &&
          Method(mw, "internal static void Apply(Harmony harmony)").Contains("PatchPathControllerGoToByWay(harmony)") &&
          way.IndexOf("if (goToPointDepth > 0) return true;") > 0 && way.IndexOf("if (goToPointDepth > 0) return true;") < way.IndexOf("IsOriginalPITFollowCall()") &&
          mw.Contains("goToPointDepth++;   // RC171b") && Regex.Matches(mw, @"goToPointDepth\+\+;").Count == 2 && mw.Contains("finalizer:finalizer"),
        "RC171b: PIT 1.1.2's Follow path (BotPathController.GoToByWay, past BotOwner.GoToPoint) passes the same follower writer guard; other callers pass through");
    Check(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs").Contains("standaloneVersion = global::BotTraversal.LegacyPITCompatibility.StandaloneVersion,") &&
          Read("CoreV2", "Diagnostics", "PerfSampler.cs").Contains("pitFollowWays = BotTraversal.Core.FollowerMovementWriterAuthorityPatch.PitFollowWays,"),
        "RC171b: adapter.status reports the standalone PIT version and contract; link.gate.stats counts PIT's GoToByWay Follow paths");

    // 27.2 collision yield on stairs (Chris_Redfield 19 s on the top step: offNavMesh 37 - 48 per search)
    Check(YieldPolicy.StairProbeOffsets.Contains(-0.6f) && YieldPolicy.StairProbeOffsets.Contains(-1.8f) && YieldPolicy.StairProbeOffsets.Contains(1.8f) &&
          YieldPolicy.MaxStairSpotHeight >= 1.8f && YieldPolicy.FlatSpotHeight == 1.0f,
        "RC171b: the ring is probed again 0.6 / 1.2 / 1.8 m down and up (stair steps), within 2.2 m of height");
    Check(YieldPolicy.StairSpotOk(0.5f, 1f, 9f) && YieldPolicy.StairSpotOk(1.5f, 2f, 5.2f) && !YieldPolicy.StairSpotOk(1.5f, 2f, 5.3f) &&
          !YieldPolicy.StairSpotOk(2.3f, 2f, 2.5f) && !YieldPolicy.StairSpotOk(float.NaN, 2f, 2f) && YieldPolicy.StairSpotOk(-1.8f, 1.5f, 3.5f),
        "RC171b: a stair spot only along the flight (path <= 1.6 x planar + height + 0.5 m), not a walk round to another floor");
    string yc = Read("CoreV2", "Crowd", "YieldController.cs");
    Check(Regex.Matches(yc, @"SampleSpot\(center \+ dir \* radius, center\.y,").Count == 2 && yc.Contains("Count(\"stairDetour\")") && yc.Contains("Count(\"leadStairDetour\")") &&
          yc.Contains("stair = option.Stair,") && yc.Contains("if (option.Stair) StairYields++;"),
        "RC171b: the ring and the lead-ahead search both take stair spots; the yield log says when a yield used the stairs");

    // 27.3 Jump: standing run-up, takeover before it, raised landing (#89 Sprint walked back and never sprinted; #104 landed on a ledge)
    Check(JumpPolicy.StandingRunUpMetres(true, 0) == 4f && JumpPolicy.StandingRunUpMetres(true, 1) == 5f && JumpPolicy.StandingRunUpMetres(true, 2) == 6f && JumpPolicy.StandingRunUpMetres(true, 9) == 6f &&
          JumpPolicy.StandingRunUpMetres(false, 0) == 1.6f && Math.Abs(JumpPolicy.StandingRunUpMetres(false, 1) - 2.4f) < Eps && Math.Abs(JumpPolicy.StandingRunUpMetres(false, 2) - 3.2f) < Eps &&
          JumpPolicy.StandingRunUpMetres(false, 9) == 3.2f && JumpPolicy.StandingRunUpMetres(true, -1) == 4f,
        "RC171b: from a standstill a Sprint jump runs up 4 m (one more per correction, 6 m at most); a Run jump 1.6 m (+0.8, 3.2 m at most)");
    Check(JumpPolicy.RunUpFor(true, 0, -3f, 0f, 2.5f) == 2.4f && JumpPolicy.RunUpFor(true, 0, -1.5f, 0f, 2.5f) == 4f && JumpPolicy.RunUpFor(true, 0, -3f, 0f, 1.0f) == 4f &&
          JumpPolicy.RunUpFor(true, 0, -3f, 0f, float.NaN) == 4f && JumpPolicy.RunUpFor(true, 1, -3f, 0f, 3f) == 5f && JumpPolicy.RunUpFor(false, 0, -3f, 0f, 0f) == 1.6f,
        "RC171b: a body already running along the line (>= 2 m/s) far enough back keeps the RC171 run-up; otherwise the standing one");
    Check(!JumpPolicy.NeedsLeadIn(-3.6f, 0f, 4f) && JumpPolicy.NeedsLeadIn(-3.5f, 0f, 4f) && !JumpPolicy.NeedsLeadIn(-6f, 1.0f, 4f) && JumpPolicy.NeedsLeadIn(-6f, 1.2f, 4f) &&
          !JumpPolicy.NeedsLeadIn(-20f, 1.5f, 4f) && JumpPolicy.NeedsLeadIn(-20f, 1.51f, 4f) && JumpPolicy.NeedsLeadIn(float.NaN, 0f, 4f) &&
          !JumpPolicy.NeedsLeadIn(-2.0f, 0f, true) && JumpPolicy.NeedsLeadIn(-1.9f, 0f, true),
        "RC171b: lead-in for a run-up length; further back the lateral slack grows to 1.5 m; the RC171 overload is unchanged");
    Check(Math.Abs(JumpPolicy.TakeoverRadius(1.2f, true, 0.7f) - 3.8f) < Eps && Math.Abs(JumpPolicy.TakeoverRadius(1.2f, false, 0.7f) - 1.4f) < Eps &&
          JumpPolicy.TakeoverRadius(1.6f, false, 2f) == 1.6f && Math.Abs(JumpPolicy.TakeoverRadius(0.9f, true, float.NaN) - 4.5f) < Eps && JumpPolicy.TakeoverRadius(0.9f, true, -3f) <= JumpPolicy.MaxJumpTakeoverMetres &&
          !JumpPolicy.NeedsLeadIn(-(0.7f + JumpPolicy.TakeoverRadius(1.2f, true, 0.7f)), 0f, JumpPolicy.StandingRunUpMetres(true, 0)),
        "RC171b: a Jump is taken over a standing run-up (+0.5 m) before its takeoff point (#89: staging 0.7 m before it -> 3.8 m), so it runs up without walking back");
    Check(JumpPolicy.Landed(1.71f, 4.34f, 0.02f, -1.10f, -1.10f) == "jumpLandedShort" && JumpPolicy.Landed(1.71f, 4.34f, 0.02f, -1.10f, -1.10f, -0.62f) == null &&
          JumpPolicy.RaisedLanding(1.71f, 0.02f, -0.62f) && !JumpPolicy.RaisedLanding(0.5f, 0.02f, -0.62f) && !JumpPolicy.RaisedLanding(1.71f, -0.4f, -0.62f) &&
          JumpPolicy.Landed(1.71f, 4.34f, -0.62f, -1.10f, -1.10f, -0.62f) == "jumpLandedShort" && JumpPolicy.Landed(3f, 4.34f, -2.2f, -1.10f, -1.10f, -0.62f) == "jumpFellShort" &&
          JumpPolicy.Landed(2.31f, 4.34f, -1.1f, -1.10f, -1.10f, -0.62f) == null && JumpPolicy.Landed(1.71f, 4.34f, float.NaN, -1.1f, -1.1f, -0.62f) == "jumpLandedShort",
        "RC171b: #104 came down 1.71 m forward 0.64 m above the takeoff (a ledge between the sides): settle on, no jumpLandedShort; falling short stays a failure");
    string jx27 = Read("CoreV2", "Agent", "JumpExecutor.cs");
    string jt27 = Method(jx27, "internal ExecutorStatus Tick(BotOwner bot, Player player, float now, bool blockedByBody, out Vector3 direction)");
    // RC173s migration: the executor never places a run-up behind the body (JumpForwardPolicy rule 1) - Knight walked back down
    // ramp #197 up to 6 m three times; the run-up is the room ahead, a missed window fails to the arbiter; a raised landing settles
    Check(jx27.Contains("runUp = Mathf.Max(0f, -Forward);") && !jx27.Contains("PlaceLeadIn(") && !jt27.Contains("++Corrections") &&
          jt27.Contains("if (JumpForwardPolicy.Missed(Forward)) return Fail(\"jumpTakeoffMissed\"") &&
          Regex.Matches(jt27, @"JumpPolicy\.Landed\(Forward, span, pos\.y, rawEnd\.y, settle\.y, rawStart\.y\)").Count == 2 &&
          !jt27.Contains("JumpPolicy.NeedsLeadIn(") && !jx27.Contains("NavMesh.Raycast(from, from - dir * metres,"),
        "RC171b: the executor places the run-up for the body's motion (RC173s: the room ahead of it, never behind), no run-up again after an overshoot, settles a raised landing");
    string ah27 = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(ah27.IndexOf("input.TakeoverRadius = JumpPolicy.TakeoverRadius(input.TakeoverRadius, edge.Jump.Sprint,") > ah27.IndexOf("input.TakeoverRadius = WalkPolicy.TakeoverRadius(speed);") &&
          ah27.IndexOf("input.TakeoverRadius = JumpPolicy.TakeoverRadius(") < ah27.IndexOf("input.EntryLineBlocked = !pastStaging"),
        "RC171b: the Jump takeover radius is set before the entry-line wall check reads it");
    string aj27 = Read("CoreV2", "Agent", "AgentJump.cs");
    Check(aj27.Contains("runUp = Math.Round(jump.RunUp, 2)") && aj27.Contains("raisedLanding = jump.RaisedLanding"), "RC171b: the jump trace (G6) carries the run-up and the raised landing");

    // 27.4 sweep: competing links on the planned route are held (#102 over Vault #130, #96 over #142, ...)
    Check(LinkSweepPolicy.HoldsCompetitor(3, 2, 4f, 4f) && LinkSweepPolicy.HoldsCompetitor(2, 3, 8f, 8f) && LinkSweepPolicy.HoldsCompetitor(3, 1, 2f, 2f) &&
          !LinkSweepPolicy.HoldsCompetitor(3, 0, 1f, 1f) && !LinkSweepPolicy.HoldsCompetitor(0, 2, 1f, 1f) && !LinkSweepPolicy.HoldsCompetitor(3, 2, 8.1f, 1f) &&
          !LinkSweepPolicy.HoldsCompetitor(3, 2, 1f, float.NaN) && LinkSweepPolicy.MaxCompetitorRounds == 2,
        "RC171b: a non-Walk link the route takes instead of the tested one, entry and exit within 8 m, is held and the route planned again (twice at most)");
    string sw27 = Read("CoreV2", "TestTools", "TestLinkSweep.cs");
    string plan27 = Method(sw27, "private static bool PlanAndPlace(TraversalEdge edge, float now, out string why)");
    Check(plan27.IndexOf("HoldCompetitors(edge)") > plan27.IndexOf("if (!RouteScratch.Contains(current.Id))") && plan27.Contains("targetCursor--;") &&
          plan27.IndexOf("bot.Mover.Teleport(free);") > plan27.IndexOf("HoldCompetitors(edge)") && Regex.Matches(plan27, @"\.Teleport\(").Count == 1 &&
          Method(sw27, "private static void ReleaseHolds(string why)").Contains("CompetitorsNow.Clear();") && sw27.Contains("competitors = CompetitorsNow.ToArray(),"),
        "RC171b: competitors are held before the single placement teleport, released with the attempt and logged");

    // 27.5 G2: no feature logic in FollowerTraversalTestRuntime
    string rt27 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt27.Contains("StairProbeOffsets") && !rt27.Contains("HoldsCompetitor") && !rt27.Contains("StandingRunUpMetres") && !rt27.Contains("FollowGaitContractHolds") &&
          !rt27.Contains("PatchBotPathControllerGoToByWay") && !rt27.Contains("RC171b"),
        "RC171b: no feature logic in FollowerTraversalTestRuntime");
    Check(File.Exists(Path.Combine(src, "..", "..", "docs", "PIT-Compatibility_zh-TW.md")), "RC171b: the PIT compatibility contract is documented");
}

// =====================================================================================================
// 28. RC171c (raid 20261116-122626): Chris did not yield to the player 12 times ("legacyRecovery": a bare legacy terminal
//     recovery latch set 490 - 991 s while Follow owned the writer); #89 is a ramp (WalkThrough #197) + Sprint jump whose
//     run-up was cut at the NavMesh edge and failed jumpCannotSprint while turning; the pipe #102 landed on the far side
//     1.33 m forward and was judged jumpLandedShort (walked back to the entry); #101 stood still on rubble for 3 s.
// =====================================================================================================
{
    // 28.1 yield: a bare terminal recovery latch under Follow does not hold the bot
    Check(!YieldPolicy.LegacyRecoveryBlocksYield(false, false, false, false, true, true) && YieldPolicy.LegacyRecoveryBlocksYield(false, false, false, false, true, false) &&
          !YieldPolicy.LegacyRecoveryBlocksYield(false, false, false, false, false, true) && !YieldPolicy.LegacyRecoveryBlocksYield(false, false, false, false, false, false) &&
          YieldPolicy.LegacyRecoveryBlocksYield(true, false, false, false, true, true) && YieldPolicy.LegacyRecoveryBlocksYield(false, true, false, false, true, true) &&
          YieldPolicy.LegacyRecoveryBlocksYield(false, false, true, false, false, true) && YieldPolicy.LegacyRecoveryBlocksYield(false, false, false, true, false, true),
        "RC171c: a bare terminal recovery latch while Follow owns the writer does not block a yield (Chris 490 - 991 s); real recovery work and the latch under another writer still do");
    string yb28 = Read("Core", "FollowerYieldBridge.cs");
    string ye28 = Method(yb28, "internal static bool YieldEligibility(BotOwner bot, out bool hold, out string why)");
    Check(ye28.Contains("if (LegacyRecoveryBlocksYield(bot, out _)) { why = \"legacyRecovery\"; return false; }") && !ye28.Contains("IsLivenessLegacyRecoveryActive(bot)") &&
          yb28.Contains("followOwns = owner == FollowerMovementWriterAuthority.WriterDomain.Follow;") && yb28.Contains("YieldPolicy.LegacyRecoveryBlocksYield(strategyOrReturn,"),
        "RC171c: the yield eligibility reads the latch through the pure rule and the movement writer's owner");
    Check(Read("Core", "FollowerLivenessBridge.cs").Contains("return state.LearningV350TerminalRecoveryEligible || state.LifecycleRecoveryMission != null ||"),
        "RC171c: the liveness view of legacy recovery is unchanged (only the yield reads the latch differently)");
    string yc28 = Read("CoreV2", "Crowd", "YieldController.cs");
    Check(yc28.Contains("bool latchIgnored = Runtime.YieldLatchIgnored(self.Bot);") && yc28.Contains("latchIgnored,   // RC171c") && yc28.Contains("if (latchIgnored) LatchIgnoredYields++;"),
        "RC171c: yield.start says when a yield went past a bare latch");

    // 28.2 Jump run-up onto a learned Walk lane (#89: #197 ends at its takeoff point, 8.9 m up the ramp)
    Check(Math.Abs(JumpPolicy.LaneRoom(0f, 0f, 0.999f, -8.91f, 0.12f) - 8.61f) < 1e-3f && JumpPolicy.LaneRoom(0.75f, 0.6f, 0.9f, -3f, 0.6f) > 2.6f &&
          JumpPolicy.LaneRoom(0.76f, 0f, 1f, -8f, 0f) == 0f && JumpPolicy.LaneRoom(0f, 0.61f, 1f, -8f, 0f) == 0f && JumpPolicy.LaneRoom(0f, -0.61f, 1f, -8f, 0f) == 0f &&
          JumpPolicy.LaneRoom(0f, 0f, 0.89f, -8f, 0f) == 0f && JumpPolicy.LaneRoom(0f, 0f, 1f, -8f, 0.61f) == 0f && JumpPolicy.LaneRoom(0f, 0f, 1f, 1f, 0f) == 0f &&
          JumpPolicy.LaneRoom(float.NaN, 0f, 1f, -8f, 0f) == 0f && JumpPolicy.LaneRoom(0f, 0f, 1f, float.NaN, 0f) == 0f && JumpPolicy.LaneRoom(0f, 0f, float.NaN, -8f, 0f) == 0f,
        "RC171c: a Walk lane ending within 0.75 m / 0.6 m of height of the takeoff point, along the jump (dot 0.9), within 0.6 m of the line, is run-up room back to its entry (less 0.3 m)");
    float room89 = 2.89f, lane89 = JumpPolicy.LaneRoom(0f, 0f, 0.999f, -8.91f, 0.12f);
    Check(Math.Max(JumpPolicy.RunUpMetres(true), Math.Max(room89, lane89)) >= JumpPolicy.StandingRunUpMetres(true, 2),
        "RC171c: #89 keeps the full standing Sprint run-up (4 - 6 m) on the ramp instead of 2.89 m at the NavMesh edge");
    string jx28 = Read("CoreV2", "Agent", "JumpExecutor.cs");
    // RC173s migration: PlaceLeadIn and the lane reach are gone (JumpForwardPolicy rule 1: the executor never walks back onto
    // the ramp lane); the published Walk lane lookup stays in PrivateLinkPublisher, the pure LaneRoom rule stays tested above
    Check(!jx28.Contains("private void PlaceLeadIn(") && !jx28.Contains("WalksEndingNear(") && !jx28.Contains("laneScratch") &&
          Read("CoreV2", "Topology", "PrivateLinkPublisher.cs").Contains("if (e == null || e.Class != EdgeClass.Walk) continue;"),
        "RC171c: the executor reaches the run-up back onto the best published Walk lane into the takeoff point (RC173s: no longer - forward only)");

    // 28.3 Sprint run-up: the wait counts from facing the line; not sprinting near the takeoff -> run up again
    Check(JumpPolicy.SprintLate(-0.5f, 3f, 1f, 0.1f, true, 0) == null && JumpPolicy.SprintLate(-0.5f, 3f, -1f, 0f, true, 0) == null &&
          JumpPolicy.SprintLate(-0.5f, 3f, float.NaN, 0f, true, 0) == null &&
          JumpPolicy.SprintLate(-0.5f, 3f, 0.2f, 0f, true, 0) == "correct" && JumpPolicy.SprintLate(-0.5f, 3f, 0.2f, 0f, true, 1) == "correct" &&
          JumpPolicy.SprintLate(-0.5f, 3f, 0.2f, 0f, true, 2) == "noSprintState" &&
          JumpPolicy.SprintLate(-0.79f, 3f, 0.2f, 0f, true, 0) == "correct" && JumpPolicy.SprintLate(-0.81f, 3f, 0.2f, 0f, true, 0) == null &&
          JumpPolicy.SprintLate(-3f, 3f, 4.0f, 0f, true, 0) == null && JumpPolicy.SprintLate(-3f, 3f, 4.01f, 0f, true, 0) == "noSprintState" &&
          JumpPolicy.SprintLate(-3f, 3f, 1.5f, 0f, false, 0) == null && JumpPolicy.SprintLate(-3f, 3f, 1.51f, 0f, false, 0) == "canSprintFalse",
        "RC171c: a Sprint run-up not sprinting within the takeoff lead + 0.5 m runs up again (twice), fails only when out of corrections, after 4 s facing the line or when EFT refuses sprinting");
    Check(JumpPolicy.SprintLate(-2.5f, 1.0f, -1f, 0f, true, 0) == null,
        "RC171c: #89 replay - turning after the walk back (not yet facing the line) is no Sprint failure (RC171b failed it after 1.5 s)");
    int sims28 = 0;
    foreach (float fps in new[] { 20f, 30f, 60f, 144f })
        foreach (float sprintAfter in new[] { 0.3f, 0.55f, 0.8f })
        {
            float dt = 1f / fps, x = -JumpPolicy.StandingRunUpMetres(true, 0), t = 0f, sprintS = 0f;
            string verdict = null;
            while (x < -JumpPolicy.TakeoffLead(5.4f) && verdict == null)
            {
                bool sprinting = t >= sprintAfter;
                if (sprinting) sprintS += dt;
                float v = sprinting ? 5.4f : 2.5f;
                verdict = JumpPolicy.SprintLate(x, v, t, sprintS, true, 0);
                x += v * dt; t += dt;
            }
            Must(verdict == null, () => "RC171c sim: a standing Sprint run-up sprinting after " + sprintAfter + " s at " + fps + " fps was judged late (" + verdict + ")");
            sims28++;
        }
    Check(sims28 == 12, "RC171c: a standing 4 m Sprint run-up that sprints within 0.8 s (2.5 m/s before) is never judged late at 20 - 144 fps");
    string jt28 = Method(jx28, "internal ExecutorStatus Tick(BotOwner bot, Player player, float now, bool blockedByBody, out Vector3 direction)");
    // RC173s migration: no run-up again for a run-up not yet sprinting (Chris at #88 walked back twice, 407 degrees) - sprint is
    // asked for all the way and the takeoff gait decides (JumpForwardPolicy rule 2: Run at RunTakeoffSpeed)
    Check(jt28.Contains("if (sprintAskedAt < 0f && FacingDot >= JumpPolicy.SprintFacingDot) sprintAskedAt = now;") && !jt28.Contains("RunUpAgain(") &&
          !jt28.Contains("JumpPolicy.SprintLate(") && !jt28.Contains("now - sprintAskedAt > JumpPolicy.SprintWaitSeconds") &&
          !jx28.Contains("private void RunUpAgain(") && jt28.Contains("string block = JumpForwardPolicy.Block(sprintJump, t, DemonstratedSpeed, StandIn);"),
        "RC171c: the executor applies the Sprint rule (RC173s: the takeoff gait, no run-up again)");

    // 28.4 landing: across on the far side, judged sooner, the body walks on
    Check(JumpPolicy.Landed(1.33f, 4.54f, 1.06f, 1.05f, 1.05f, 1.07f) == "jumpLandedShort" && JumpPolicy.FarSide(1.33f, 0.05f, true) &&
          !JumpPolicy.FarSide(1.33f, 0.05f, false) && !JumpPolicy.FarSide(0.79f, 0f, true) && JumpPolicy.FarSide(0.8f, -0.6f, true) && !JumpPolicy.FarSide(1.33f, 0.61f, true) &&
          !JumpPolicy.FarSide(float.NaN, 0f, true) && !JumpPolicy.FarSide(1.33f, float.NaN, true),
        "RC171c: the pipe #102 (1.33 of 4.54 m forward at the landing height) is across: on the NavMesh, 0.8 m forward or more, a clear NavMesh line to the settle point");
    Check(JumpPolicy.LandingReady(0.1f, false, true) && !JumpPolicy.LandingReady(0.09f, false, true) && JumpPolicy.LandingReady(0.3f, true, false) &&
          !JumpPolicy.LandingReady(0.29f, true, false) && JumpPolicy.LandingReady(0.6f, false, false) && !JumpPolicy.LandingReady(0.59f, false, false) &&
          !JumpPolicy.LandingReady(float.NaN, true, true) && !JumpPolicy.LandingReady(-1f, true, true) && JumpPolicy.GroundedReadySeconds < JumpPolicy.LandingMaxSeconds,
        "RC171c: a raised landing is judged after 0.1 s grounded, a still one after 0.3 s, any after 0.6 s (#101 waited the whole 3 s)");
    string land28 = jt28.Substring(jt28.IndexOf("case JumpPhase.Landing:"), jt28.IndexOf("default:") - jt28.IndexOf("case JumpPhase.Landing:"));
    Check(land28.IndexOf("direction = settle - pos;") < land28.IndexOf("JumpPolicy.LandingMaxSeconds") && land28.Contains("JumpPolicy.LandingReady(now - groundedStableSince, slow,") &&
          Regex.Matches(land28, @"Across\(JumpPolicy\.Landed\(Forward, span, pos\.y, rawEnd\.y, settle\.y, rawStart\.y\), pos\)").Count == 2 && !land28.Contains("if (!grounded || !slow)") &&
          Method(jx28, "private void Land(Vector3 pos, float now)").Contains("if (!FarSide && JumpPolicy.Landed(") &&
          Method(jx28, "private string Across(string verdict, Vector3 pos)").Contains("bool clear = !NavMesh.Raycast(body.position, to, out NavMeshHit _, mask);"),
        "RC171c: the landing walks on toward the settle point, is judged by LandingReady, and both verdicts accept the far side");
    string aj28 = Read("CoreV2", "Agent", "AgentJump.cs");
    // RC173s migration: JumpBegin carries outOfRange / standIn after the run-up lane (a comma after it)
    Check(aj28.Contains("runUpLane = jump.RunUpLane, farSide = jump.FarSide, sprintCorrections = jump.SprintCorrections") && aj28.Contains("runUpLane = jump.RunUpLane,   // RC171c"),
        "RC171c: the jump trace (G6) carries the run-up lane, the far-side landing and the Sprint run-ups again");

    // 28.5 G2: no feature logic in FollowerTraversalTestRuntime
    string rt28 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt28.Contains("LegacyRecoveryBlocksYield") && !rt28.Contains("LaneRoom") && !rt28.Contains("SprintLate") && !rt28.Contains("JumpPolicy.FarSide(") && !rt28.Contains("RC171c"),
        "RC171c: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 29. RC171d (raid 20261116-135548): the legacy learner turned every crouched step into a WalkThrough candidate with no
//     NavMesh check: #298 (0.44 m crouched in a room, NavMesh path 0.44 m, Chris failed it at 605 / 611 s), #300 (5.2 m
//     crouched down a staircase); the Learning file holds 18 crouch records and stair DropDowns (606, -126: 0.56 - 0.67 m
//     over 0.5 - 0.6 m at a run). Intake gate on RememberLearnedTraversalEdge, raid-start audit, Core v2 not publishing.
// =====================================================================================================
{
    const string W = "WalkThrough", D = "DropDown";
    // 29.1 crouch pose and the audited kinds
    Check(LearningIntakePolicy.Crouched(0f) && LearningIntakePolicy.Crouched(0.6f) && !LearningIntakePolicy.Crouched(0.61f) && !LearningIntakePolicy.Crouched(1f) &&
          !LearningIntakePolicy.Crouched(float.NaN) && !LearningIntakePolicy.Crouched(-0.1f) && !LearningIntakePolicy.Crouched(float.PositiveInfinity),
        "RC171d: crouched is the legacy crouch pose (0 - 0.6, FollowerCapabilityPosturePolicy.Crouched); an invalid pose is standing");
    Check(LearningIntakePolicy.Audited("WalkThrough") && LearningIntakePolicy.Audited("walkthrough") && LearningIntakePolicy.Audited("DropDown") &&
          !LearningIntakePolicy.Audited("Vault") && !LearningIntakePolicy.Audited("Climb") && !LearningIntakePolicy.Audited("Jump") &&
          !LearningIntakePolicy.Audited("PhysicalCorridor") && !LearningIntakePolicy.Audited(null),
        "RC171d: only WalkThrough and DropDown are audited (Vault / Climb / Jump are actions the NavMesh cannot do)");
    foreach (string k in new[] { "Vault", "Climb", "Jump", "PhysicalCorridor" })
        Must(LearningIntakePolicy.Verdict(k, 0f, "Run", 0f, 0.4f, 0f, true, true, 0.4f, false) == null, () => "RC171d: " + k + " is never refused");

    // 29.2 the plain NavMesh walks it: complete, at most 1.6 x planar + |dy| + 0.5 m
    Check(LearningIntakePolicy.PathWalks(true, 2f * 1.6f + 0.5f, 2f, 0f) && !LearningIntakePolicy.PathWalks(true, 2f * 1.6f + 0.5f + 0.01f, 2f, 0f) &&
          LearningIntakePolicy.PathWalks(true, 0.58f * 1.6f + 0.6f + 0.5f, 0.58f, -0.6f) && !LearningIntakePolicy.PathWalks(false, 0.5f, 0.58f, -0.6f) &&
          !LearningIntakePolicy.PathWalks(true, float.PositiveInfinity, 2f, 0f) && !LearningIntakePolicy.PathWalks(true, float.NaN, 2f, 0f) &&
          !LearningIntakePolicy.PathWalks(true, 1f, float.NaN, 0f),
        "RC171d: the NavMesh walks a line when its plain path is complete and at most 1.6 x planar + |dy| + 0.5 m (the RC171b stair rule)");

    // 29.3 crouched WalkThroughs from the raid and the Learning file
    Check(LearningIntakePolicy.Verdict(W, 0f, "Run", 0.82f, 0.44f, 0f, true, true, 0.44f, false) == "crouchTooShort",
        "RC171d: #298 (0.44 m crouched in a room) is a posture change in place, not a passage");
    Check(LearningIntakePolicy.Verdict(W, 0f, "Run", 0.02f, 1.6f, 0f, true, true, 1.6f, false) == "crouchNotMoving" &&
          LearningIntakePolicy.Verdict(W, 0f, "Run", 0f, 2.2f, 0f, false, false, float.PositiveInfinity, true) == "crouchNotMoving",
        "RC171d: a crouch record demonstrated under 0.3 m/s (the file's 0.00 - 0.2 m/s records) is a crouched stance, whatever the NavMesh says");
    Check(LearningIntakePolicy.Verdict(W, 0f, "Run", 1.4f, 5.23f, -0.89f, true, true, 5.3f, false) == "crouchNotNeeded",
        "RC171d: #300 (5.2 m crouched down a staircase, plain NavMesh path complete, a standing body fits) is not needed");
    Check(LearningIntakePolicy.Verdict(W, 0.3f, "Run", 1.1f, 1.5f, 0f, true, true, 1.5f, true) == null &&
          LearningIntakePolicy.Verdict(W, 0.3f, "Run", 1.1f, 1.5f, 0f, true, false, float.PositiveInfinity, false) == null &&
          LearningIntakePolicy.Verdict(W, 0.3f, "Run", 1.1f, 1.5f, 0f, false, false, float.PositiveInfinity, false) == null,
        "RC171d: a crouch passage is kept when a standing body does not fit, the NavMesh path is incomplete or an end is off the NavMesh");
    Check(LearningIntakePolicy.Verdict(W, 0f, null, 0f, 1.5f, 0f, true, false, float.PositiveInfinity, true) == null &&
          LearningIntakePolicy.Verdict(W, 0f, "", float.NaN, 1.5f, 0f, true, false, float.PositiveInfinity, true) == null,
        "RC171d: a record without a demonstrated gait is not judged 'not moving' (speed 0 is then no measurement)");
    Check(LearningIntakePolicy.CoreV2CannotCrouch(W, 0.3f, true) && !LearningIntakePolicy.CoreV2CannotCrouch(W, 0.3f, false) &&
          !LearningIntakePolicy.CoreV2CannotCrouch(W, 1f, true) && !LearningIntakePolicy.CoreV2CannotCrouch(D, 0.3f, true),
        "RC171d: a kept crouch passage a standing body does not fit is left to the legacy follower (Core v2 has no crouch gait)");

    // 29.4 standing WalkThroughs and DropDowns
    Check(LearningIntakePolicy.Verdict(D, 1f, "Sprint", 4.1f, 0.58f, -0.6f, true, true, 0.9f, false) == "navMeshWalks" &&
          LearningIntakePolicy.Verdict(D, 1f, "Sprint", 4.1f, 0.54f, -0.67f, true, true, 1.1f, false) == "navMeshWalks",
        "RC171d: the stair DropDowns at (606, -126) (0.58 - 0.67 m over 0.54 - 0.61 m, run down) are stairs the NavMesh walks");
    Check(LearningIntakePolicy.Verdict(D, 1f, "Walk", 1.2f, 1.2f, -1.2f, true, true, 12f, false) == null &&
          LearningIntakePolicy.Verdict(D, 1f, "Walk", 1.2f, 1.2f, -1.2f, true, false, float.PositiveInfinity, false) == null &&
          LearningIntakePolicy.Verdict(D, 1f, "Walk", 1.2f, 1.2f, -1.2f, false, false, float.PositiveInfinity, false) == null &&
          LearningIntakePolicy.Verdict(D, 1f, "Walk", 1.2f, 0.6f, -0.6f, true, true, 0.9f, true) == null,
        "RC171d: a real ledge (long way round, no path, a top off the NavMesh, or a body that hits the edge) stays a DropDown");
    Check(LearningIntakePolicy.Verdict(W, 1f, "Run", 3f, 2f, 0f, true, true, 2.1f, false) == "navMeshWalks" &&
          LearningIntakePolicy.Verdict(W, 1f, "Run", 3f, 2f, 0f, true, true, 6f, false) == null &&
          LearningIntakePolicy.Verdict(W, 1f, "Run", 3f, 2f, 0f, true, false, float.PositiveInfinity, false) == null,
        "RC171d: a standing WalkThrough is kept only where the plain NavMesh is broken or takes a detour (the legacy candidate rule)");

    // 29.5 the standing body along the line
    Check(LearningIntakePolicy.BodySamples(0f) == 1 && LearningIntakePolicy.BodySamples(float.NaN) == 1 && LearningIntakePolicy.BodySamples(0.44f) == 3 &&
          LearningIntakePolicy.BodySamples(5.23f) == 22 && LearningIntakePolicy.BodySamples(100f) == LearningIntakePolicy.MaxBodySamples &&
          LearningIntakePolicy.BodyBottom - LearningIntakePolicy.BodyRadius >= 0.25f && LearningIntakePolicy.BodyTop + LearningIntakePolicy.BodyRadius >= 1.65f,
        "RC171d: a standing body (0.30 - 1.70 m above the line, radius 0.25 m) is checked every 0.25 m, 40 checks at most");

    // 29.6 pins: the intake gate, the raid-start audit, Core v2 and the files
    string br29 = Read("Core/FollowerLearningIntakeBridge.cs"), la29 = Read("CoreV2/Knowledge/LearningAudit.cs");
    string ev29 = Read("CoreV2/Knowledge/EdgeValidator.cs"), host29 = Read("CoreV2/Host/CoreV2Host.cs"), tg29 = Read("CoreV2/Knowledge/TraversalGraph.cs");
    string pl29 = Read("BotTraversalPlugin.cs");
    Check(br29.Contains("AccessTools.Method(typeof(FollowerTraversalTestRuntime), \"RememberLearnedTraversalEdge\")") && br29.Contains("harmony.Patch(target, prefix: new HarmonyMethod(prefix))") &&
          pl29.Contains("FollowerTraversalTestRuntime.InstallLearningIntakeGate(new HarmonyLib.Harmony(\"bottraversal.learningintake\"))"),
        "RC171d: the intake gate is a Harmony prefix on the legacy learner's single entry (every new and refreshed record)");
    string pre29 = Method(br29, "private static bool LearningIntakePrefix(");
    Check(pre29.Contains("if (!raidActive || runtimeOnlyTraversal || !LearningIntakePolicy.Audited(kind)) return true;") &&
          // migrated in RC171f: the gate also passes the walked lane (corridor samples) for the standing-body check
          pre29.Contains("AuditResult r = LearningAudit.Judge(kind, rawStart, rawEnd, pose, mode, speed, walk ? walkThroughCorridorSamples : null);") &&
          pre29.Contains("WriteEvent(\"learning.intake.refused\"") && pre29.Contains("__result = 0;") && pre29.Contains("return false;") &&
          pre29.Contains("catch (Exception ex)") && pre29.IndexOf("return true;", pre29.IndexOf("catch (Exception ex)")) > 0,
        "RC171d: the prefix refuses only audited, persisted demonstrations with a verdict (returns 0, logs learning.intake.refused) and keeps the record on any error");
    string snap29 = Method(br29, "internal static void SnapshotLearningAuditRecords(");
    Check(snap29.Contains("e.Disabled || e.RuntimeOnlyTraversal || e.SyntheticPhysicalCorridor") && Method(br29, "internal static int SetAsideLearnedWalkThroughs(").Contains("LearningV349CurrentRaidSemanticDisproofEdges.Add(id)") &&
          !br29.Contains("File.") && !br29.Contains("LearnedTraversalEdges.Remove") && !br29.Contains(".Disabled ="),
        "RC171d: the audit reads a copy of the records and sets flagged WalkThroughs aside through the runtime-only disproof set (nothing removed, disabled or saved)");
    Check(la29.Contains("Folder = \"CoreV2\", Suffix = \".learningaudit.json\"") && !la29.Contains("\"Learning\"") && la29.Contains("NavMesh.AllAreas & ~LinkRules.AllAreasMask") &&
          la29.Contains("using (NavQueryObserver.Scope(0))") && la29.Contains("LayersMaskController.HighPolyWithTerrainMask") &&
          la29.Contains("Mathf.Abs(h.position.y - p.y) > LearningIntakePolicy.SampleMaxDy") && la29.Contains("Runtime.WriteDiagnosticsV2Event(\"learning.audit\""),
        "RC171d: the audit measures on the plain NavMesh (BT link areas hidden, a ledge top never snapped to the floor) and writes its list to Data/CoreV2 only");
    Check(host29.Contains("LearningAudit.ResetRaid(mapId, Time.time);") && host29.Contains("LearningAudit.Tick(now);") &&
          host29.IndexOf("LearningAudit.ResetRaid(mapId, Time.time);") < host29.IndexOf("if (!Enabled) { phase = Phase.Off; return; }"),
        "RC171d: the raid-start audit runs every raid, with Core v2 links off too");
    string val29 = Method(ev29, "internal static void Validate(");
    // RC171h migration: a crouch passage a standing body does not fit is no longer refused (crouchRequired) but published
    // as a crouch link (e.Crouch, area 26) and validated on; the audit-flagged records are still not published
    Check(val29.Contains("e.Reason = \"learningAudit\"") && !val29.Contains("e.Reason = \"crouchRequired\"") && val29.Contains("e.Crouch = true;") &&
          val29.IndexOf("learningAudit") < val29.IndexOf("entryOffNavMesh") && val29.IndexOf("e.Crouch = true;") < val29.IndexOf("entryOffNavMesh") &&
          val29.IndexOf("PublishPolicy.Eligibility(e)") < val29.IndexOf("learningAudit") && val29.Contains("e.Chain == null"),
        "RC171d: Core v2 publishes no record the audit flags; RC171h: a crouch passage a standing body does not fit becomes a crouch link");
    Check(tg29.Split("ReadMotion(result.Edges[result.Edges.Count - 1], link);").Length == 3 && tg29.Contains("e.Pose = e.Kind == EdgeKind.WalkThrough"),
        "RC171d: the importer reads the pose, gait, speed and raw ends of both settled and raw-end records");

    // 29.7 G2: no feature logic in FollowerTraversalTestRuntime
    string rt29 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt29.Contains("LearningIntakePolicy") && !rt29.Contains("LearningAudit") && !rt29.Contains("LearningIntakePrefix") && !rt29.Contains("RC171d"),
        "RC171d: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 30. RC171e (raid 20261116-150657): the RC171d gate refused 7 demonstrations (3 crouched walks in the #298 room, the
//     0.44 m #298 line standing twice, 2 Sprint stair drops at (634, -131)) and stored nothing (297 records in and out);
//     the audit flagged 39 of 188 (17 crouch WalkThroughs, 3 stair WalkThroughs, 19 stair DropDowns) and set aside 20
//     WalkThroughs; neither follower got an executable step on #298 / #221. The DropDowns were only reported.
// =====================================================================================================
{
    const string W = "WalkThrough", D = "DropDown";
    // 30.1 a steep NavMesh segment is a baked drop link, not stairs
    Check(LearningIntakePolicy.SteepSegment(0.3f, -1.2f) && LearningIntakePolicy.SteepSegment(0f, 0.6f) && !LearningIntakePolicy.SteepSegment(0.5f, -0.45f) &&
          !LearningIntakePolicy.SteepSegment(2.31f, -1.38f) && !LearningIntakePolicy.SteepSegment(0.61f, -0.67f) && !LearningIntakePolicy.SteepSegment(1f, -1.2f) &&
          LearningIntakePolicy.SteepSegment(1f, -1.21f) && !LearningIntakePolicy.SteepSegment(float.NaN, -2f) && !LearningIntakePolicy.SteepSegment(1f, float.NaN),
        "RC171e: a path segment over 0.5 m of height and steeper than 1.2 : 1 (50 degrees) is a drop link; the raid's stairs (0.67 over 0.61 m, 1.38 over 2.31 m) are not");
    Check(LearningIntakePolicy.Verdict(D, 1f, "Sprint", 5f, 0.61f, -0.67f, true, true, 0.84f, false, true) == null &&
          LearningIntakePolicy.Verdict(D, 1f, "Sprint", 5f, 0.61f, -0.67f, true, true, 0.84f, false, false) == "navMeshWalks" &&
          LearningIntakePolicy.Verdict(W, 0f, "Run", 1f, 1.5f, -1f, true, true, 2f, false, true) == null &&
          LearningIntakePolicy.Verdict(W, 0f, "Run", 0.1f, 1.5f, -1f, true, true, 2f, false, true) == "crouchNotMoving" &&
          LearningIntakePolicy.Verdict(W, 0f, "Run", 1f, 0.44f, 0f, true, true, 0.44f, false, true) == "crouchTooShort",
        "RC171e: a ledge whose NavMesh path drops through a baked link keeps its record; crouched stances and steps are judged without the path");
    foreach (var c in new[] { (W, 0f, "Run", 0.82f, 0.44f, 0f, true, true, 0.44f, false), (W, 0f, "Run", 1.4f, 5.23f, -0.89f, true, true, 5.3f, false),
                              (D, 1f, "Sprint", 4.1f, 0.58f, -0.6f, true, true, 0.9f, false), (D, 1f, "Walk", 1.2f, 1.2f, -1.2f, true, true, 12f, false) })
        Must(LearningIntakePolicy.Verdict(c.Item1, c.Item2, c.Item3, c.Item4, c.Item5, c.Item6, c.Item7, c.Item8, c.Item9, c.Item10) ==
             LearningIntakePolicy.Verdict(c.Item1, c.Item2, c.Item3, c.Item4, c.Item5, c.Item6, c.Item7, c.Item8, c.Item9, c.Item10, false),
             () => "RC171e: the RC171d verdict is the steep-free verdict");

    // 30.2 which flagged DropDowns are held
    Check(LearningIntakePolicy.HoldDropDown(D, "navMeshWalks") && LearningIntakePolicy.HoldDropDown("dropdown", "navMeshWalks") &&
          !LearningIntakePolicy.HoldDropDown(W, "navMeshWalks") && !LearningIntakePolicy.HoldDropDown(D, null) && !LearningIntakePolicy.HoldDropDown(D, "crouchNotNeeded") &&
          !LearningIntakePolicy.HoldDropDown("Jump", "navMeshWalks"),
        "RC171e: a DropDown the plain NavMesh walks (stairs, slopes) is held from the legacy follower this raid; nothing else is");

    // 30.3 pins: the hold, the audit, the files
    string br30 = Read("Core/FollowerLearningIntakeBridge.cs"), la30 = Read("CoreV2/Knowledge/LearningAudit.cs");
    Check(br30.Contains("AccessTools.Method(typeof(FollowerTraversalTestRuntime), \"IsFollowerTraversalEdgeQuarantined\")") &&
          br30.Contains("harmony.Patch(quarantine, postfix: new HarmonyMethod(postfix))") && br30.Contains("learningIntakeInstallAttempted = true;"),
        "RC171e: the DropDown hold is a Harmony postfix on the legacy per-follower quarantine check (route selection and route-mission steps), installed once");
    string post30 = Method(br30, "private static void LearningAuditHoldPostfix(");
    Check(post30.Contains("if (__result || edgeId <= 0 || string.IsNullOrEmpty(profileId) || !LearningAuditHeldDropDowns.Contains(edgeId)) return;") &&
          post30.Contains("__result = true;") && post30.Contains("WriteEvent(\"learning.audit.held\"") && post30.Contains("LearningAuditHeldReported.Add(edgeId)"),
        "RC171e: only a held edge is reported quarantined (an existing quarantine is untouched), logged once per edge");
    Check(Method(br30, "internal static void ClearLearningAuditHolds(").Contains("LearningAuditHeldDropDowns.Clear();") &&
          Method(la30, "internal static void ResetRaid(").Contains("Runtime.ClearLearningAuditHolds();") &&
          Method(la30, "private static void Finish(").Contains("if (LearningIntakePolicy.HoldDropDown(r.Kind, v)) Hold.Add(r.LegacyId);") &&
          Method(la30, "private static void Finish(").Contains("DropDownsHeld = Runtime.HoldLearnedDropDowns(Hold);"),
        "RC171e: each raid holds only what its own audit flagged (cleared at the raid start)");
    Check(la30.Contains("if (LearningIntakePolicy.SteepSegment(Mathf.Sqrt(sx * sx + sz * sz), c[i].y - c[i - 1].y)) r.Steep = true;") &&
          la30.Contains("r.PathLength, r.BodyBlocked, r.Steep);") && !br30.Contains("File.") && !br30.Contains(".Disabled ="),
        "RC171e: the audit checks every NavMesh path segment for a drop link; the hold writes nothing and disables nothing");

    // 30.4 G2: no feature logic in FollowerTraversalTestRuntime
    string rt30 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt30.Contains("LearningAuditHold") && !rt30.Contains("HoldDropDown") && !rt30.Contains("RC171e"),
        "RC171e: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 31. RC171f (raids 20261116-155800 / 160849): the stairs worked (19 DropDowns held; both followers walked the (606, -127)
//     and (634, -131) staircases on the NavMesh in 2 - 5 s; the real 1.5 - 2.2 m drops 119 / 43 were still dropped). But
//     an L-shaped crouched walk in the #298 room (618.6, -125.2) -> (621.2, -125.5) -> (622.5, -127.6), 4.69 m, was learned:
//     the standing body was checked along the straight line, which cuts the room corner ("blocked": kept as a crouch
//     passage); both followers crouched through it (edge 302, 7 - 10 s). The body is now checked along the walked lane.
// =====================================================================================================
{
    // 31.1 the lane rule
    Check(LearningIntakePolicy.UseLane(3, 5.6f, 4.69f) && LearningIntakePolicy.UseLane(2, 4.69f, 4.69f) && !LearningIntakePolicy.UseLane(1, 5f, 4.69f) &&
          !LearningIntakePolicy.UseLane(0, 0f, 4.69f) && !LearningIntakePolicy.UseLane(3, float.NaN, 4.69f) && !LearningIntakePolicy.UseLane(3, 2f, 4.69f) &&
          LearningIntakePolicy.UseLane(3, 2f, float.NaN),
        "RC171f: the body is checked along the walked lane when there is one (two or more points, at least as long as the straight line)");
    Check(LearningIntakePolicy.LaneBodySamples(0f) == 1 && LearningIntakePolicy.LaneBodySamples(float.NaN) == 1 && LearningIntakePolicy.LaneBodySamples(5.6f) == 24 &&
          LearningIntakePolicy.LaneBodySamples(100f) == LearningIntakePolicy.MaxLaneBodySamples && LearningIntakePolicy.MaxLaneBodySamples >= 3 * LearningIntakePolicy.MaxBodySamples,
        "RC171f: one body check every 0.25 m of the lane, 120 at most");
    // the #298 room L walk: lane (618.6,-125.2) (621.2,-125.5) (622.5,-127.6) is about 5.1 m, the straight line 4.69 m
    float l1 = (float)Math.Sqrt(2.62 * 2.62 + 0.32 * 0.32), l2 = (float)Math.Sqrt(1.37 * 1.37 + 2.15 * 2.15);
    Check(LearningIntakePolicy.UseLane(3, l1 + l2, 4.69f) &&
          LearningIntakePolicy.Verdict("WalkThrough", 0f, "Run", 1.03f, 4.69f, 0f, true, true, 4.96f, false, false) == "crouchNotNeeded" &&
          LearningIntakePolicy.Verdict("WalkThrough", 0f, "Run", 1.03f, 4.69f, 0f, true, true, 4.96f, true, false) == null,
        "RC171f: the #298 L walk (path 4.96 m) is crouchNotNeeded once the body along its lane is clear; a lane a standing body hits stays a crouch passage");

    // 31.2 pins: every Judge caller passes the lane
    string br31 = Read("Core/FollowerLearningIntakeBridge.cs"), la31 = Read("CoreV2/Knowledge/LearningAudit.cs"), ev31 = Read("CoreV2/Knowledge/EdgeValidator.cs");
    Check(br31.Contains("PlayerTraversalMotionProfile motion, List<Vector3> walkThroughCorridorSamples, bool runtimeOnlyTraversal, ref int __result)") &&
          br31.Contains("LearningAudit.Judge(kind, rawStart, rawEnd, pose, mode, speed, walk ? walkThroughCorridorSamples : null);") &&
          br31.Contains("new List<Vector3>(e.WalkThroughCorridorSamples)"),
        "RC171f: the intake gate and the raid-start audit read the legacy corridor samples (the walked lane)");
    Check(la31.Contains("r.Result = Judge(r.Kind, r.Start, r.End, r.Pose, r.Mode, r.Speed, r.Lane);") &&
          la31.Contains("r.BodyBlocked = r.AlongLane ? LaneBodyBlocked(laneLength) : BodyBlocked(start, end);") &&
          Method(la31, "private static bool LaneBodyBlocked(").Contains("LearningIntakePolicy.LaneBodySamples(laneLength)") &&
          ev31.Contains("foreach (V3 q in e.Lane) lane.Add(PrivateLinkPublisher.U(q));") && ev31.Contains("e.ApproachSpeed, lane);"),
        "RC171f: the body is checked along the lane in the audit and in Core v2 (its imported WalkLane)");

    // 31.3 G2: no feature logic in FollowerTraversalTestRuntime
    string rt31 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt31.Contains("LaneBodyBlocked") && !rt31.Contains("UseLane(") && !rt31.Contains("RC171f"), "RC171f: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 32. RC171g (raid 20261116-165636): the gate refused 11 crouched demonstrations in the #298 room, but kept one: a 2.35 m
//     crouched walk (623.03, -126.91) -> (622.14, -124.73) through a doorway (legacy 301). The NavMesh walks it (the
//     demonstrations either side, through the same doorway: path = planar, body clear); the walked lane grazed the door
//     frame at standing height, so it was kept as a crouch passage and Chris (208.4 s) / Ghost (212.7 s) crouched through
//     it within 5 s. Crouching is now needed only when a standing body also hits something along the NavMesh path.
// =====================================================================================================
{
    const string W = "WalkThrough", D = "DropDown";
    // 32.1 the standing rule
    Check(!LearningIntakePolicy.StandingBlocked(false, true, true) && !LearningIntakePolicy.StandingBlocked(false, false, false) &&
          !LearningIntakePolicy.StandingBlocked(true, true, false) && LearningIntakePolicy.StandingBlocked(true, true, true) &&
          LearningIntakePolicy.StandingBlocked(true, false, false) && LearningIntakePolicy.StandingBlocked(true, false, true),
        "RC171g: the standing body is blocked only when it hits something along the walked lane and along the NavMesh path (or there is no path)");
    Check(LearningIntakePolicy.PathBodyRadius > 0.1f && LearningIntakePolicy.PathBodyRadius < LearningIntakePolicy.BodyRadius && LearningIntakePolicy.MaxKeptEvents == 60,
        "RC171g: the NavMesh path body is a little thinner (it already keeps the agent radius off the walls); 60 kept lines a raid");

    // 32.2 legacy 301 (raid 165636): lane grazes the door frame, NavMesh path through the doorway is clear
    bool doorway = LearningIntakePolicy.StandingBlocked(true, true, false);
    Check(LearningIntakePolicy.Verdict(W, 0f, "Run", 0.83f, 2.35f, 0f, true, true, 2.8f, doorway, false) == "crouchNotNeeded" &&
          LearningIntakePolicy.KeptReason(W, 0f, "Run", 0.83f, 2.35f, 0f, true, true, 2.8f, doorway, false) == null,
        "RC171g: legacy 301 (lane hits the door frame, the NavMesh path through the doorway is clear) is crouchNotNeeded");
    bool lowCeiling = LearningIntakePolicy.StandingBlocked(true, true, true);
    Check(LearningIntakePolicy.Verdict(W, 0f, "Run", 0.83f, 2.35f, 0f, true, true, 2.8f, lowCeiling, false) == null &&
          LearningIntakePolicy.KeptReason(W, 0f, "Run", 0.83f, 2.35f, 0f, true, true, 2.8f, lowCeiling, false) == "standingBodyBlocked",
        "RC171g: a passage a standing body cannot walk on the NavMesh path either (a low ceiling) stays a crouch passage");
    // the other reasons a record is kept
    Check(LearningIntakePolicy.KeptReason(W, 0f, "Run", 1f, 2f, 0f, false, false, float.PositiveInfinity, true, false) == "endNotOnNavMesh" &&
          LearningIntakePolicy.KeptReason(W, 0f, "Run", 1f, 2f, 0f, true, false, float.PositiveInfinity, true, false) == "noNavMeshPath" &&
          LearningIntakePolicy.KeptReason(D, 1f, "Sprint", 5f, 0.61f, -0.67f, true, true, 0.84f, false, true) == "steepPath" &&
          LearningIntakePolicy.KeptReason(W, 1f, "Run", 3f, 2f, 0f, true, true, 6f, false, false) == "navMeshDetour" &&
          LearningIntakePolicy.KeptReason(D, 1f, "Walk", 1.2f, 1.2f, -1.2f, true, true, 12f, false, false) == "navMeshDetour",
        "RC171g: kept records say why: end off the NavMesh, no NavMesh path, steep path (a drop link), NavMesh detour");
    Check(LearningIntakePolicy.KeptReason(W, 0f, "Run", 0.02f, 1.6f, 0f, true, true, 1.6f, false, false) == null &&
          LearningIntakePolicy.KeptReason(W, 0f, "Run", 0.82f, 0.44f, 0f, true, true, 0.44f, false, false) == null &&
          LearningIntakePolicy.KeptReason(D, 1f, "Sprint", 4.1f, 0.58f, -0.6f, true, true, 0.9f, false, false) == null &&
          LearningIntakePolicy.KeptReason("Vault", 1f, "Run", 2f, 1f, 0.5f, true, true, 1f, false, false) == null &&
          LearningIntakePolicy.KeptReason("Jump", 1f, "Sprint", 4f, 3f, 0f, false, false, float.PositiveInfinity, true, false) == null,
        "RC171g: refused records and the unaudited kinds (Vault / Climb / Jump) have no kept reason");

    // 32.3 pins: the audit, the gate, Core v2
    string la32 = Read("CoreV2/Knowledge/LearningAudit.cs"), br32 = Read("Core/FollowerLearningIntakeBridge.cs"), ev32 = Read("CoreV2/Knowledge/EdgeValidator.cs");
    string judge32 = Method(la32, "internal static AuditResult Judge(string kind, Vector3 start, Vector3 end, float pose, string mode, float speed, IList<Vector3> lane)");
    Check(judge32.Contains("PathCorners.Clear();") && judge32.Contains("PathCorners.AddRange(c);") && judge32.Contains("r.WalkedBlocked = r.BodyBlocked;") &&
          judge32.Contains("if (r.WalkedBlocked && r.Complete && PathCorners.Count >= 2)") &&
          judge32.Contains("r.BodyBlocked = LearningIntakePolicy.StandingBlocked(true, r.Complete, PathBodyBlocked());") &&
          Method(la32, "private static bool PathBodyBlocked(").Contains("LearningIntakePolicy.PathBodyRadius") &&
          Method(la32, "private static bool LaneBodyBlocked(").Contains("LearningIntakePolicy.BodyRadius"),
        "RC171g: a lane a standing body hits is checked again along the NavMesh path corners of the same Judge (0.2 m body)");
    Check(Method(la32, "private static void Finish(").Contains("keptCrouchPassages = crouch") && Method(la32, "private static void WriteReport(").Contains("KeptCrouchPassages") && la32.Contains("// RC171g: the crouch WalkThroughs kept (the legacy follower crouches through them), and why") &&
          la32.Contains("internal string KeptReason() => LearningIntakePolicy.KeptReason(") && la32.Contains("\" hits something)\""),
        "RC171g: the audit event and Data/CoreV2/{map}.learningaudit.json list the crouch passages kept and why");
    Check(br32.Contains("WriteEvent(\"learning.intake.kept\"") && br32.Contains("kept = r.KeptReason(),") &&
          br32.Contains("if (LearningAudit.IntakeKeptLogged < LearningIntakePolicy.MaxKeptEvents)") &&
          Method(la32, "internal static void ResetRaid(").Contains("IntakeKeptLogged = 0;"),
        "RC171g: the gate logs why it kept a demonstration (learning.intake.kept), 60 lines a raid");
    // RC171h migration: the same standing rule now marks the crouch link (was: the crouchRequired refusal)
    Check(ev32.Contains("LearningIntakePolicy.CoreV2CannotCrouch(e.Kind.ToString(), e.Pose, audit.BodyBlocked)") &&
          ev32.Contains("{ e.Crouch = true; e.RequiredPose = Agent.PosturePolicy.Normalize(e.Pose); e.CrouchDetail = audit.Detail(); }"),
        "RC171g: Core v2 decides the crouch passages from the same standing rule (lane and NavMesh path); RC171h: as crouch links");

    // 32.4 G2: no feature logic in FollowerTraversalTestRuntime
    string rt32 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt32.Contains("StandingBlocked") && !rt32.Contains("learning.intake.kept") && !rt32.Contains("PathBodyBlocked") && !rt32.Contains("RC171g"),
        "RC171g: no feature logic in FollowerTraversalTestRuntime");
}

// =====================================================================================================
// 33. RC171h: the crouch gait (docs/CoreV2-Roadmap_zh-TW.md, RC171h). A crouch passage is a Walk link a standing body
//     does not fit (the RC171g rule), published in its own area 26 and walked by the Walk executor holding a pose:
//     crouch on the way, a gate 0.3 m before the lane start (1.5 s, no attempt), lost after 0.5 s up, 0.8 speed cap,
//     stand again at the exit. The pose guard refuses other pose writers during the hold and gives their pose back.
// =====================================================================================================
{
    // 33.1 the pose rules
    Check(PosturePolicy.Normalize(float.NaN) == 1f && PosturePolicy.Normalize(-0.1f) == 1f && PosturePolicy.Normalize(1.2f) == 1f && PosturePolicy.Normalize(0.3f) == 0.3f &&
          PosturePolicy.Crouched(0.6f) && !PosturePolicy.Crouched(0.61f) && !PosturePolicy.Crouched(float.NaN),
        "RC171h: an invalid pose is standing; crouched = at most 0.6 (the legacy rule)");
    Check(PosturePolicy.Required(true, true, 0f, false) == 0f && PosturePolicy.Required(true, true, 0.4f, false) == 0.4f &&
          PosturePolicy.Required(true, false, 1f, true) == PosturePolicy.ForcedPose && PosturePolicy.Required(true, false, 1f, false) == 1f &&
          PosturePolicy.Required(true, true, 1f, false) == 1f && PosturePolicy.Required(false, true, 0f, true) == 1f,
        "RC171h: the pose of a crossing: the crouch edge's pose, else the forced test pose on a Walk; never for Drop / Vault / Climb / Jump");
    Check(PosturePolicy.Holds(0f) && PosturePolicy.Holds(0.6f) && !PosturePolicy.Holds(1f) && !PosturePolicy.Holds(0.7f),
        "RC171h: a hold only for a crouched pose");
    Check(PosturePolicy.Reached(0.05f, 0f) && !PosturePolicy.Reached(0.06f, 0f) && PosturePolicy.Reached(0.4f, 0.4f) && !PosturePolicy.Reached(float.NaN, 0f),
        "RC171h: down = PoseLevel at most the pose + 0.05 (legacy acquisition rule)");
    Check(Math.Abs(PosturePolicy.GateAlong(1f) - 0.7f) < 1e-5f && PosturePolicy.GateAlong(0.2f) == 0f && PosturePolicy.GateAlong(float.NaN) == 0f,
        "RC171h: the gate stands 0.3 m before the lane start (never behind the staging point)");
    Check(PosturePolicy.Gate(true, 5f, 0.7f, 9f) == PostureGate.Go && PosturePolicy.Gate(false, 0.5f, 0.7f, 0f) == PostureGate.Go &&
          PosturePolicy.Gate(false, 0.7f, 0.7f, 0f) == PostureGate.Wait && PosturePolicy.Gate(false, 0.9f, 0.7f, 1.49f) == PostureGate.Wait &&
          PosturePolicy.Gate(false, 0.9f, 0.7f, 1.5f) == PostureGate.NotReached && PosturePolicy.Gate(false, float.NaN, 0.7f, 0f) == PostureGate.Wait,
        "RC171h: the gate: down goes; short of it walks on crouching; at it waits; 1.5 s waited is postureNotReached");
    Check(!PosturePolicy.Lost(false, 9f) && !PosturePolicy.Lost(true, 0.49f) && PosturePolicy.Lost(true, 0.5f) && !PosturePolicy.Lost(true, float.NaN),
        "RC171h: lost = once down, 0.5 s above the pose");
    Check(PosturePolicy.SpeedCap(float.NaN) == 0.8f && PosturePolicy.SpeedCap(0.65f) == 0.65f && PosturePolicy.SpeedCap(1f) == 0.8f,
        "RC171h: crouched walk at most 0.8 (a lower cap, the precision gait 0.65, stays)");
    Check(PosturePolicy.Restore(0.3f, float.NaN) == 0.3f && PosturePolicy.Restore(0.3f, 0.7f) == 0.7f && PosturePolicy.Restore(float.NaN, float.NaN) == 1f &&
          PosturePolicy.Restore(2f, -1f) == 1f && PosturePolicy.Restore(1f, 0f) == 0f,
        "RC171h: the restore: the pose another writer asked for during the hold, else the pose before it, else standing (a deferral, not a drop)");
    Check(PosturePolicy.Bypass(true, 0) && !PosturePolicy.Bypass(true, 3) && !PosturePolicy.Bypass(false, 0),
        "RC171h: a bypass = the pose lost while the guard refused nothing");
    Check(Math.Abs(PosturePolicy.BudgetLength(4f) - 9.5f) < 1e-4f && PosturePolicy.BudgetLength(-1f) == 1.5f && PosturePolicy.BudgetLength(float.NaN) == 1.5f,
        "RC171h: the Execute budget of a crouch walk: at 0.5 m/s plus the gate wait");
    Check(Math.Abs(PosturePolicy.CostDuration(0f, 2f) - 2.5f) < 1e-4f && PosturePolicy.CostDuration(3f, 2f) == 3f && Math.Abs(PosturePolicy.CostDuration(1f, 2f) - 2.5f) < 1e-4f &&
          Math.Abs(PosturePolicy.CostDuration(float.NaN, float.NaN) - 1.25f) < 1e-4f,
        "RC171h: the link cost duration: never shorter than the walk at 0.8");
    Check(PosturePolicy.IsNoAttempt("postureNotReached") && !PosturePolicy.IsNoAttempt("postureLost") && !PosturePolicy.IsNoAttempt(null),
        "RC171h: postureNotReached never walked the passage (no attempt); postureLost did");
    PosturePolicy.SweepCapsule(1.1f, 0.55f, 0.32f, 0.02f, out float cb, out float ct, out float cr);
    Check(Math.Abs(cr - 0.28f) < 1e-4f && Math.Abs(ct - 0.8f) < 1e-4f && Math.Abs(cb - 0.58f) < 1e-4f,
        "RC171h: the crouched sweep capsule from EFT's body (legacy QueryCapsule: radius at most 0.3 less 2 cm skin), bottom above a step");
    PosturePolicy.SweepCapsule(float.NaN, 0.5f, 0.3f, 0.02f, out cb, out ct, out cr);
    Check(cr == 0.3f && ct == 0.8f && Math.Abs(cb - 0.6f) < 1e-4f, "RC171h: an unreadable body: the fixed crouch capsule (top 0.8 m)");
    PosturePolicy.SweepCapsule(0.5f, 0.25f, 0.2f, 0.02f, out cb, out ct, out cr);
    Check(cb <= ct, "RC171h: the capsule bottom never rises above its top (a very low pose)");

    // 33.2 a simulated crouch walk at 20 / 60 / 144 fps: EFT's pose follows the target by a share of the gap per frame
    // (BotMover.method_18); the agent starts crouching on the way to the staging point. Body down before the gate, a stop
    // only while it is not; a body that does not go down at all fails at 1.5 s, never later.
    foreach (int fps in new[] { 20, 60, 144 })
    {
        float dt = 1f / fps, level = 1f, along = -1.5f, t = 0f, gateAlong = PosturePolicy.GateAlong(1f), waited = 0f, firstDown = -1f;
        bool stopped = false, failed = false;
        for (int i = 0; i < fps * 10 && along < 4f; i++)
        {
            level += (0f - level) * Math.Min(1f, 3f * dt);   // about 1 s from standing to 0.05
            bool reached = PosturePolicy.Reached(level, 0f);
            if (reached && firstDown < 0f) firstDown = t;
            var g = along >= 0f ? PosturePolicy.Gate(reached, along, gateAlong, waited) : PostureGate.Go;
            if (g == PostureGate.Wait) { stopped = true; waited += dt; }
            else if (g == PostureGate.NotReached) { failed = true; break; }
            else along += PosturePolicy.SpeedCap(float.NaN) * dt * 1.2f;
            t += dt;
        }
        Check(!failed && firstDown > 0f && firstDown <= 1.5f && waited < PosturePolicy.ReachTimeoutSeconds,
            "RC171h: a simulated crouch walk at " + fps + " fps goes down before the 1.5 s gate limit (stopped " + stopped + ")");
        float w = 0f; PostureGate last = PostureGate.Go;
        for (int i = 0; i < fps * 3; i++) { last = PosturePolicy.Gate(false, 1f, gateAlong, w); if (last != PostureGate.Wait) break; w += dt; }
        Check(last == PostureGate.NotReached && w >= 1.5f - 1e-3f && w <= 1.5f + dt + 1e-3f,
            "RC171h: a body that never goes down fails at the gate after 1.5 s at " + fps + " fps (no attempt)");
    }

    // 33.3 area 26 and the class mask
    Check(BotTraversal.CoreV2.Topology.LinkRules.AreaCrouch == 26 &&
          (BotTraversal.CoreV2.Topology.LinkRules.AllAreasMask & (1 << 26)) != 0 && (BotTraversal.CoreV2.Topology.LinkRules.AllAreasMask & (1 << 30)) != 0 &&
          BotTraversal.CoreV2.Topology.LinkRules.AreaOf(EdgeClass.Walk, true) == 26 && BotTraversal.CoreV2.Topology.LinkRules.AreaOf(EdgeClass.Walk, false) == 30 &&
          BotTraversal.CoreV2.Topology.LinkRules.AreaOf(EdgeClass.Drop, true) == 29,
        "RC171h: crouch Walk links in area 26 (architecture 2.3 reserved 26 - 30); the gate mask covers it");
    Check(BotTraversal.CoreV2.Topology.LinkRules.ClassMask(EdgeClass.Walk) == (1 | 16) && BotTraversal.CoreV2.Topology.LinkRules.ClassMask(EdgeClass.Drop) == 2 &&
          !BotTraversal.CoreV2.Topology.LinkRules.Selectable(1, EdgeClass.Walk, true) && BotTraversal.CoreV2.Topology.LinkRules.Selectable(1 | 16, EdgeClass.Walk, true) &&
          BotTraversal.CoreV2.Topology.LinkRules.Selectable(1, EdgeClass.Walk, false) && !BotTraversal.CoreV2.Topology.LinkRules.Selectable(16, EdgeClass.Walk, true) &&
          BotTraversal.CoreV2.Topology.LinkRules.Selectable(2 | 16, EdgeClass.Drop, false),
        "RC171h: a crouch link needs the Walk and the crouch bit; the Walk class mask carries both");
    Check(BotTraversal.CoreV2.Topology.LinkRules.AreasOfClassMask(1) == (1 << 30) && BotTraversal.CoreV2.Topology.LinkRules.AreasOfClassMask(1 | 16) == ((1 << 30) | (1 << 26)) &&
          BotTraversal.CoreV2.Topology.LinkRules.AreasOfClassMask(16) == 0 &&
          BotTraversal.CoreV2.Topology.LinkRules.AreasOfClassMask(0xF) == ((1 << 30) | (1 << 29) | (1 << 28) | (1 << 27)),
        "RC171h: a bot sees area 26 only when it may pick a crouch link (same rule as the selection)");
    Check(BotTraversal.CoreV2.Topology.LinkRules.CooldownSlot(EdgeClass.Walk, true) == 4 && BotTraversal.CoreV2.Topology.LinkRules.CooldownSlot(EdgeClass.Walk, false) == 0 &&
          BotTraversal.CoreV2.Topology.LinkRules.CooldownSlot(EdgeClass.Jump, true) == 3 && BotTraversal.CoreV2.Topology.LinkRules.CooldownSlots == 5,
        "RC171h: a crouch failure cools down the crouch links only, not the standing Walk links");
    Check(PublishPolicy.CostMetres(EdgeClass.Walk, true, 0f, 2f, 0, 0) > PublishPolicy.CostMetres(EdgeClass.Walk, 0f, 0, 0) &&
          Math.Abs(PublishPolicy.CostMetres(EdgeClass.Walk, true, 0f, 2f, 0, 0) - (2.5f * 4.5f + 2f)) < 1e-3f &&
          PublishPolicy.CostMetres(EdgeClass.Drop, true, 1f, 2f, 1, 1) == PublishPolicy.CostMetres(EdgeClass.Drop, 1f, 1, 1),
        "RC171h: a crouch link costs the walk at 0.8 plus a bonus of 2 (between Walk and Drop); other classes unchanged");
    Check(FailureLadder.CauseOf("postureNotReached") == FailureCause.EntryInvalid && FailureLadder.ClassOf(FailureLadder.CauseOf("postureNotReached")) == FailureClass.NoAttempt &&
          FailureLadder.CauseOf("postureLost") == FailureCause.ExecuteStalled,
        "RC171h: the arbiter causes: postureNotReached (no attempt, restage) and postureLost (ExecuteStalled)");

    // 33.4 pins: publish, validator, guard, agent
    string ev33 = Read("CoreV2", "Knowledge", "EdgeValidator.cs");
    string pub33 = Read("CoreV2", "Topology", "PrivateLinkPublisher.cs");
    string md33 = Read("CoreV2", "Agent", "MotionDriver.cs");
    string mp33 = Read("CoreV2", "Agent", "MotionDriver.Posture.cs");
    string ap33 = Read("CoreV2", "Agent", "AgentPosture.cs");
    string ah33 = Read("CoreV2", "Agent", "AgentHost.cs");
    string ar33 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    string we33 = Read("CoreV2", "Agent", "WalkExecutor.cs");
    string pl33 = Read("BotTraversalPlugin.cs");
    string ch33 = Read("CoreV2", "Host", "CoreV2Host.cs");
    Check(Method(ev33, "internal static void Validate(").Contains("e.Crouch = false; e.RequiredPose = 1f; e.CrouchDetail = null;"),
        "RC171h: every validation starts standing (a re-validated edge never keeps an old crouch mark)");
    Check(pub33.Contains("int area = LinkRules.AreaOf(e.Class, e.Crouch);") && Regex.Matches(pub33, @"LinkRules\.Selectable\(classMask, p\.Edge\.Class, p\.Edge\.Crouch\)").Count == 2 &&
          pub33.Contains("PublishPolicy.CostMetres(e.Class, e.Crouch, e.LearnedDuration,"),
        "RC171h: the publisher puts crouch links in area 26 at their own cost; FindPair and Nearest pick them only with the crouch bit");
    Check(ch33.Contains("string cls = e.Crouch ? \"CrouchWalk\" : e.Class.ToString();") && ch33.Contains("crouch = new { unpublished = crouchUnpublished, zoneCandidates = crouchZone }"),
        "RC171h: link.publish counts CrouchWalk apart, and the crouch passages the plain NavMesh already connects (posture-zone candidates)");
    string rel33 = Method(md33, "internal static void Release(in MotionLease lease, bool carryUntilConsumerWrites)");
    Check(rel33.IndexOf("ReleasePose(lease, \"leaseReleased\");") >= 0 && rel33.IndexOf("ReleasePose(lease, \"leaseReleased\");") < rel33.IndexOf("Leases.Remove(lease.BotInstanceId);") &&
          Method(md33, "internal static void ReleaseAll()").Contains("ReleasePoses(null, \"releaseAll\");") &&
          Method(md33, "internal static void ReleaseAllExcept(HashSet<int> keepBotInstanceIds)").Contains("ReleasePoses(keepBotInstanceIds, \"softReset\");") &&
          Method(md33, "internal static void Tick()").Contains("TickPoses();") && Method(md33, "internal static void ResetRaid()").Contains("ResetPoses();"),
        "RC171h: a held pose never outlives its lease: every release path gives it back (restore 100 %)");
    Check(Method(mp33, "private static void TickPoses()").Contains("if (!leased || dead) { PoseEnded.Add(kv.Key); continue; }") &&
          Method(mp33, "private static float Restore(int id, PoseHold hold, string reason)").Contains("PosturePolicy.Restore(hold.Before, hold.Deferred)"),
        "RC171h: a hold whose lease ended without a release is restored on the next tick; the restore writes the deferred pose back");
    string ins33 = Method(mp33, "internal static void Install(Harmony harmony)");
    Check(ins33.Contains("typeof(BotOwner), \"SetPose\"") && ins33.Contains("typeof(BotMover), \"SetPose\"") && ins33.Contains("AccessTools.PropertySetter(typeof(BotMover), \"TargetPose\")") &&
          ins33.Contains("typeof(BotLay), \"TryLay\"") && mp33.Contains("{ priority = Priority.First }") &&
          pl33.Contains("global::BotTraversal.CoreV2.Agent.PoseGuard.Install(new HarmonyLib.Harmony(\"bottraversal.poseguard\"));"),
        "RC171h: the pose guard patches BotOwner.SetPose, BotMover.SetPose / TargetPose and BotLay.TryLay first, installed with the plugin");
    string allow33 = Method(mp33, "internal static bool AllowPoseWrite(BotMover mover, float value)");
    Check(allow33.Contains("if (poseWriting || PoseHolds.Count == 0 || mover == null) return true;") && allow33.Contains("hold.Deferred = value;") && allow33.Contains("return false;"),
        "RC171h: with no hold the guard lets every write through; during a hold it refuses and keeps the value for the restore");
    Check(Method(mp33, "internal static bool NotePoseLost(in MotionLease lease, float level)").Contains("CrouchHidden = true;") &&
          ah33.Contains("internal static int CrouchOffAreas => MotionDriver.CrouchHidden || !PoseGuard.Installed ? 1 << LinkRules.AreaCrouch : 0;") &&
          ah33.Contains("int cooling = CrouchOffAreas;") && ah33.Contains("mask |= LinkRules.CrouchClassBit;"),
        "RC171h: a bypass (or no guard) hides area 26 from every bot and the agents stop picking crouch links");
    string tick33 = Method(ah33, "internal void Tick(float now)");
    Check(tick33.IndexOf("TickPostureHold(now);") >= 0 && tick33.IndexOf("TickPostureHold(now);") < tick33.IndexOf("var input = new AgentStateMachine.Input") &&
          tick33.Contains("PostureBudget(WalkLane.WalkSpan(") && tick33.Contains("if (TickPostureGate(now, ref status, ref input)) dir = Vector3.zero;") &&
          tick33.Contains("if (edgeClass == EdgeClass.Walk) maxWalk = PostureSpeedCap(maxWalk);") && tick33.Contains("(edgeClass == EdgeClass.Walk && postureWaiting)"),
        "RC171h: the agent holds the pose before the state's work, gates the Walk, caps its speed and stands still while waiting");
    Check(ah33.Contains("EndPostureHold(\"pastExit\");") && ah33.Contains("EndPostureHold(\"rejoin\");") &&
          Method(ah33, "private void ClearCrossing()").Contains("ResetPosture();") &&
          // RC172a3 migration: only a learned link's failure cools the class (was: "if (CooldownUntil[CooldownSlot] < until) CooldownUntil[CooldownSlot] = until;")
          ah33.Contains("CooldownUntil[CooldownSlot] < until) CooldownUntil[CooldownSlot] = until;") && ar33.Contains("now >= CooldownUntil[CooldownSlot]"),
        "RC171h: the pose is given back past the exit; a crossing's posture state ends with it; crouch links cool down in their own slot");
    Check(Method(ar33, "private void Failure(string reason, float now)").Contains("!PosturePolicy.IsNoAttempt(reason)") && ar33.Contains("posture = PostureTrace(),"),
        "RC171h: postureNotReached is no attempt; v2.agent.failure carries the posture trace");
    Check(Method(ap33, "private void TickPostureHold(float now)").Contains("if (State != AgentState.Approach && State != AgentState.Execute && State != AgentState.Recover) return;") &&
          Method(ap33, "private void TickPostureHold(float now)").Contains("MotionDriver.ReleaseSprint(lease);") &&
          Method(ap33, "private void ChoosePosture(float now)").Contains("TestBotRoster.IsTest(Bot) && ForcedCrouchOn()"),
        "RC171h: the hold runs in Approach / Execute / Recover with sprint off; the forced mode is for test bots only");
    Check(we33.Contains("MovementContext.CalculatePoseLevelValues(PosturePolicy.Normalize(Pose), cc.center, cc.skinWidth, false, out height, out Vector3 center);") &&
          we33.Contains("float top = crouchCapsule ? Mathf.Max(radius + 0.35f, capTop) : 1.45f - radius;"),
        "RC171h: a crouch walk's wall checks and lane check use the crouched body");
    Check(pl33.Contains("\"17 以蹲姿走Walk Link\"") && Read("CoreV2", "TestTools", "TestToolsHost.cs").Contains("internal ConfigEntry<bool> CrouchWalk;"),
        "RC171h: F12 17 crouch-walks every Walk link for test bots");
    Check(Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs").Contains("\"v2.agent.pose\", \"v2.pose.bypass\""), "RC171h: v2.agent.pose and v2.pose.bypass are summary events");
    Check(Regex.Matches(ah33 + ap33 + ar33, @"MotionDriver\.Stop\(lease, StopIntent\.PostureChange\)").Count == 1, "RC171h: the crouch gate is the one PostureChange stop");

    // 33.5 G2: no feature logic in FollowerTraversalTestRuntime
    string rt33 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    // (the legacy FollowerCapabilityPosturePolicy is the legacy follower's own; Core v2's is CoreV2.Agent.PosturePolicy)
    Check(!Regex.IsMatch(rt33, @"(?<!FollowerCapability)PosturePolicy") && !rt33.Contains("PoseGuard") && !rt33.Contains("HoldPose") && !rt33.Contains("RC171h"),
        "RC171h: no feature logic in FollowerTraversalTestRuntime");

    // 34. RC171i: the RC171h Interchange raid (the Cargo_Gazel van). (a) Every failed legacy crouch WalkThrough stood at
    // PoseLevel 1.00 (0.59 / 0.67 under the van roof) while BT asked for 0: another pose writer stood the follower up and
    // the legacy crouch gate waited in place until the watchdog failed it. The legacy crouch is now held by the RC171h pose
    // guard. (b) 43 Climb starts refused with automaticProbeRequiresRecordedCommitment: the player's crossing was recorded
    // under a shadow / fresh candidate of the committed native-proven edge. Such an episode is now the commitment's.
    Check(PosturePolicy.FollowerKeep(true, 10f, 0f) && PosturePolicy.FollowerKeep(false, 10f, 10.2f) && !PosturePolicy.FollowerKeep(false, 10.6f, 10.5f) &&
          !PosturePolicy.FollowerKeep(false, float.NaN, 10f) && PosturePolicy.FollowerGraceSeconds == 0.5f,
        "RC171i: a follower hold lives while the legacy follower has a crouch WalkThrough, or 0.5 s after its last request");
    Check(PosturePolicy.FollowerConsistent(0f, 0f) && PosturePolicy.FollowerConsistent(0.05f, 0f) && !PosturePolicy.FollowerConsistent(0.06f, 0f) &&
          !PosturePolicy.FollowerConsistent(1f, 0f) && !PosturePolicy.FollowerConsistent(0.67f, 0.4f) && PosturePolicy.FollowerConsistent(0.3f, 0.4f) &&
          !PosturePolicy.FollowerConsistent(float.NaN, 0f) && !PosturePolicy.FollowerConsistent(-1f, 0f),
        "RC171i: a write that does not raise the held follower (BT's own legacy crouch) is skipped, never kept; 1.00 / 0.67 are refused");
    Check(PosturePolicy.FollowerRestore(float.NaN) == 1f && PosturePolicy.FollowerRestore(0.67f) == 0.67f && PosturePolicy.FollowerRestore(2f) == 1f,
        "RC171i: a follower's restore: the pose another writer asked for during the hold, else standing");
    // 34.1 a simulated follower crouch at 20 / 60 / 144 fps: BT asks for 0 each frame, another writer asks for 1 each frame
    // after it (the raid). Without the guard the last writer wins and the body never goes down; with it the body is down
    // well before the legacy 3 s watchdog.
    foreach (int fps34 in new[] { 20, 60, 144 })
    {
        float dt34 = 1f / fps34;
        float Run34(bool guarded)
        {
            float level = 1f, t = 0f;
            for (int i = 0; i < fps34 * 3; i++)
            {
                float target = 0f;                                             // BT (legacy crouch)
                bool refused = guarded && !PosturePolicy.FollowerConsistent(1f, 0f);
                if (!refused) target = 1f;                                     // the other writer, later in the frame
                level += (target - level) * Math.Min(1f, 3f * dt34);
                t += dt34;
                if (level <= PosturePolicy.Tolerance) return t;
            }
            return float.PositiveInfinity;
        }
        float down34 = Run34(true);
        Check(float.IsPositiveInfinity(Run34(false)) && down34 <= 1.5f,
            "RC171i: at " + fps34 + " fps an unguarded follower never goes down against a standing writer; guarded it is down in " + Math.Round(down34, 2) + " s");
    }
    // 34.2 the commitment alias (the raid's episodes 24 / 26 / 29 against the proven Climbs 4 / 3)
    Check(BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, true, 1.1f, 9f, 9f, 9f, 9f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.ShadowParent &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, false, 1.0f, 0.33f, 0.02f, 0.13f, 0.01f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.Geometry &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, false, 0.5f, 0.22f, 0.04f, 0.55f, -0.14f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.Geometry,
        "RC171i: a shadow candidate of the committed edge, or a candidate at the same two ends, is the committed crossing (raid episodes 24 / 26 / 29)");
    Check(BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(false, false, true, 1f, 0f, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, true, true, 1f, 0f, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, true, 30.5f, 0f, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, true, float.NaN, 0f, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, true, -1f, 0f, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, false, 1f, 1.2f, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, false, 1f, 0f, 0f, 0f, 0.7f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None &&
          BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Match(true, false, false, 1f, float.NaN, 0f, 0f, 0f) == BotTraversal.Core.FollowerCapabilityCommitmentAliasPolicy.Via.None,
        "RC171i: never another kind, the exact edge (the caller's match), an old (> 30 s) or unknown age, or other ends (> 1 m, > 0.6 m height)");
    // 34.3 pins
    string mf34 = Read("CoreV2", "Agent", "MotionDriver.FollowerPosture.cs");
    string mp34 = Read("CoreV2", "Agent", "MotionDriver.Posture.cs");
    string md34 = Read("CoreV2", "Agent", "MotionDriver.cs");
    string pi34 = Read("Core", "FollowerTraversalPhysicalInput.cs");
    string ph34 = Read("Core", "FollowerCapabilityPostureHost.cs");
    string co34 = Read("Core", "FollowerCapabilityCoordinationHost.cs");
    Check(mp34.Contains("MotionDriver.AllowPoseWrite(__instance?.Mover, __0) && MotionDriver.AllowFollowerPoseWrite(__instance?.Mover, __0)") &&
          mp34.Contains("MotionDriver.AllowPoseWrite(__instance, __0) && MotionDriver.AllowFollowerPoseWrite(__instance, __0)") &&
          mp34.Contains("if (MotionDriver.AllowLay(owner) && MotionDriver.AllowFollowerLay(owner)) return true;"),
        "RC171i: the pose guard's prefixes refuse other writers for a follower hold too (BotOwner.SetPose, BotMover.SetPose / TargetPose, TryLay)");
    Check(Method(md34, "internal static void Tick()").Contains("TickFollowerPoses();") && Method(md34, "internal static void ResetRaid()").Contains("ResetFollowerPoses();") &&
          !Method(md34, "internal static void ReleaseAll()").Contains("Follower") && !Method(md34, "internal static void ReleaseAllExcept(HashSet<int> keepBotInstanceIds)").Contains("Follower"),
        "RC171i: follower holds are ticked every frame and reset with the raid; Core v2 agent resets never touch them");
    string hf34 = Method(mf34, "internal static bool HoldFollowerPose(BotOwner bot, float pose, int edge)");
    Check(hf34.Contains("if (mover == null || !PoseGuard.Installed || !PosturePolicy.Crouched(pose) || HoldsPose(bot)) return false;") &&
          hf34.Contains("hold.Until = Time.time + PosturePolicy.FollowerGraceSeconds;") && hf34.Contains("WritePose(mover, pose);") &&
          Method(mp34, "internal static bool HoldPose(in MotionLease lease, float pose)").Contains("FollowerHolds.Remove(lease.BotInstanceId);"),
        "RC171i: a follower hold only for a crouch with the guard installed; an agent hold wins");
    string tf34 = Method(mf34, "private static void TickFollowerPoses()");
    Check(tf34.Contains("want = Runtime.FollowerCrouchPose(hold.Bot);") && tf34.Contains("if (!PosturePolicy.FollowerKeep(wants, now, hold.Until)) { FollowerEnded.Add(kv.Key); continue; }") &&
          tf34.Contains("WritePose(hold.Mover, hold.Pose);") && Method(mf34, "private static void RestoreFollower(int id, FollowerHold hold, string reason)").Contains("PosturePolicy.FollowerRestore(hold.Deferred)"),
        "RC171i: the hold lives while the legacy follower wants the crouch (or its grace) and gives standing / the kept pose back");
    string aw34 = Method(mf34, "internal static bool AllowFollowerPoseWrite(BotMover mover, float value)");
    Check(aw34.Contains("if (PosturePolicy.FollowerConsistent(value, hold.Pose)) return false;") && aw34.Contains("hold.Deferred = value;") && aw34.Contains("hold.Refusals++;"),
        "RC171i: during a follower hold BT's own crouch writes are skipped and the others refused and kept");
    Check(pi34.Contains("global::BotTraversal.CoreV2.Agent.MotionDriver.HoldFollowerPose(bot,pose,GetCapabilityPostureEdge(bot)?.Id??0);") &&
          pi34.Contains("if(!poseGuarded)bot.BotOwnerSetPose(\"R1-F395D83EA4B7\",@bot,Mathf.Clamp01(pose));") &&
          pi34.Contains("guardRefusals=global::BotTraversal.CoreV2.Agent.MotionDriver.FollowerPoseRefusals(bot)") &&
          ph34.Contains("internal static float FollowerCrouchPose(BotOwner bot)"),
        "RC171i: the legacy crouch request goes to the guard (the old write only without it); acquisition telemetry says so");
    string tp34 = Method(co34, "private static bool TryPrepareCapabilityAutomaticProbeMission(BotOwner bot,string source,int edge,out string reason)");
    Check(tp34.Contains("??AliasCapabilityCommitmentEpisode(bot,c,edge);") && tp34.Contains("if(e==null){reason=\"automaticProbeRequiresRecordedCommitment\";return false;}") &&
          tp34.Contains("if(step!=null&&e.EdgeId!=edge)step.EdgeId=edge;") &&
          tp34.IndexOf("??AliasCapabilityCommitmentEpisode(bot,c,edge);") < tp34.LastIndexOf("IsCapabilityDebtResolved(bot,c.EpisodeId,c.EdgeId)"),
        "RC171i: no recorded episode of the committed edge: an aliased crossing (before the resolved check), which then executes the committed edge");
    string al34 = Method(co34, "private static TraversalEpisodeMetadata? AliasCapabilityCommitmentEpisode(BotOwner bot,LearnedTraversalCommitment c,int edge)");
    Check(al34.Contains("FollowerCapabilityCommitmentAliasPolicy.Match(") && al34.Contains("authored!=null&&authored.SupersedesProvenEdgeId==edge") &&
          al34.Contains("IsCapabilityDebtResolved(bot,e.EpisodeId,edge)") && al34.Contains("c.EpisodeId=e.EpisodeId;") && al34.Contains("WriteEvent(\"capabilityCommitmentEpisodeAliased\""),
        "RC171i: the alias re-binds the commitment to the newest matching unresolved episode and says so");
    Check(Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs").Contains("\"v2.follower.pose\""), "RC171i: v2.follower.pose is a summary event");
    // 34.4 G2: no feature logic in FollowerTraversalTestRuntime
    Check(!rt33.Contains("RC171i") && !rt33.Contains("HoldFollowerPose") && !rt33.Contains("AliasCapabilityCommitmentEpisode"),
        "RC171i: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 35. RC172a: trail-first following (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.1 / 3.2). The leader's breadcrumbs (legacy
    // recorder, about 0.55 m apart) and demonstrations are read through a read-only bridge; each follower keeps a cursor;
    // owed demonstrations are crossed in order (published link or a temporary edge), skipped where the plain NavMesh walks,
    // or given up to the links (chase); a chain goes on without handing the bot back. F12 FollowPlayer drives test bots.
    TrailPoint P35(int seq, float x, float y, float z, bool nav = true, bool grounded = true, float pose = 1f)
        => new TrailPoint { Seq = seq, Pos = new V3(x, y, z), OnNavMesh = nav, Grounded = grounded, Pose = pose, At = seq * 0.3f };
    TrailEpisode E35(int id, int start, int end, string kind, V3 a, V3 b)
        => new TrailEpisode { EpisodeId = id, EdgeId = 100 + id, ChainId = 1, StartSeq = start, EndSeq = end, Kind = kind, RawStart = a, RawEnd = b, Entry = a, Exit = b, At = end * 0.3f };
    // a straight trail along +x, 0.55 m apart
    var line35 = new List<TrailPoint>();
    for (int k = 1; k <= 40; k++) line35.Add(P35(k, k * 0.55f, 0f, 0f));
    // 35.1 cursor
    Check(TrailPolicy.AdvanceCursor(line35, 0, new V3(2.75f, 0f, 0.3f), 40) == 7 &&                 // seq 7 at 3.85 m is 1.1 m ahead: within reach
          TrailPolicy.AdvanceCursor(line35, 0, new V3(2.75f, 0f, 0.3f), 4) == 4 &&                  // capped at an owed start
          TrailPolicy.AdvanceCursor(line35, 9, new V3(0.55f, 0f, 0f), 40) == 9 &&                   // never back
          TrailPolicy.AdvanceCursor(line35, 0, new V3(2.75f, 1.5f, 0f), 40) == 0,                   // another level is not reached
        "RC172a: the cursor is the newest breadcrumb within 1.5 m / 1 m of the body, never past an owed start, never back");
    // 35.2 owed demonstrations, first owed, the next one of a chain (the recorder may overlap 2 breadcrumbs)
    var eps35 = new List<TrailEpisode>
    {
        E35(24, 10, 12, "Climb", new V3(5.5f, 0f, 0f), new V3(6.6f, 1.2f, 0f)),
        E35(26, 11, 14, "Climb", new V3(6.6f, 1.2f, 0f), new V3(7.7f, 2.0f, 0f)),
        E35(29, 14, 17, "DropDown", new V3(7.7f, 2.0f, 0f), new V3(9.4f, 0f, 0f)),
        E35(31, 38, 41, "WalkThrough", new V3(20f, 0f, 0f), new V3(22f, 0f, 0f))   // not ended by the newest breadcrumb (40)
    };
    Check(TrailPolicy.FirstOwed(eps35, 0, 40) == 0 && TrailPolicy.FirstOwed(eps35, 12, 40) == 1 && TrailPolicy.FirstOwed(eps35, 17, 40) == -1 &&
          TrailPolicy.CursorCap(eps35, 0, 40) == 10 && TrailPolicy.CursorCap(eps35, 17, 40) == 40 &&
          TrailPolicy.NextOwedAfter(eps35, 12, 40, 24) == 1 && TrailPolicy.NextOwedAfter(eps35, 14, 40, 26) == 2 && TrailPolicy.NextOwedAfter(eps35, 17, 40, 29) == -1,
        "RC172a: owed = ends after the cursor and by the newest breadcrumb; the chain's next step may start 2 breadcrumbs before the last ended");
    // 35.3 skip: the plain NavMesh to the leader walks the owed stretch without a long detour
    // RC173i migration: the rule is trail x 1.2 + 2 m (was x 1.3 + 5 m: "ShouldSkip(true, 10.2f, 4f) && !ShouldSkip(true, 10.3f, 4f)"),
    // raid 20261119-200217 ep 12 - the boundary for a 4 m trail moves from 10.2 / 10.3 m to 6.8 / 6.9 m
    Check(TrailPolicy.ShouldSkip(true, 6.8f, 4f) && !TrailPolicy.ShouldSkip(true, 6.9f, 4f) && !TrailPolicy.ShouldSkip(false, 3f, 4f) &&
          !TrailPolicy.ShouldSkip(true, float.PositiveInfinity, 4f) && !TrailPolicy.ShouldSkip(true, float.NaN, 4f) &&
          TrailPolicy.SkipRatio == 1.2f && TrailPolicy.SkipExtraMetres == 2f,
        "RC172a / RC173i: skip when the plain NavMesh path is complete and <= trail x 1.2 + 2 m");
    // 35.4 the decision table
    TrailAction Act35(bool busy, bool susp, bool owed, bool usable, bool plain, float plainLen, float trail, float leader, float dy)
        => TrailPolicy.Decide(new TrailInput { AgentBusy = busy, Suspended = susp, HasOwed = owed, OwedUsable = usable, PlainComplete = plain,
                                               PlainLength = plainLen, TrailLength = trail, LeaderPlanar = leader, LeaderDy = dy }).Action;
    Check(Act35(true, false, true, true, false, 0, 4, 20, 0) == TrailAction.None && Act35(false, true, true, true, false, 0, 4, 20, 0) == TrailAction.None &&
          Act35(false, false, true, true, true, 8, 6, 20, 0) == TrailAction.Skip && Act35(false, false, true, false, false, 0, 6, 20, 0) == TrailAction.Chase &&
          Act35(false, false, true, true, false, 0, 6, 20, 0) == TrailAction.Cross &&
          Act35(false, false, true, true, false, 0, 6, 4, 0) == TrailAction.Cross &&                // the 36%: the leader stopped 4 m away across the obstacle
          Act35(false, false, false, false, false, 0, 0, 4.9f, 1.7f) == TrailAction.StopNearLeader &&
          Act35(false, false, false, false, false, 0, 0, 4.9f, 1.8f) == TrailAction.FollowLeader && Act35(false, false, false, false, false, 0, 0, 5.1f, 0) == TrailAction.FollowLeader,
        "RC172a: busy / suspended -> nothing; owed -> skip, chase or cross (also with the leader 4 m away across it); else stop within 5 m (1.75 m height) or follow");
    // 35.5 after a crossing
    Check(TrailPolicy.AfterCrossing(true, true, 1.9f, 0.5f) == ChainStep.Next && TrailPolicy.AfterCrossing(false, true, 1.9f, -1.4f) == ChainStep.Next &&
          TrailPolicy.AfterCrossing(false, true, 2.1f, 0f) == ChainStep.LaneBack && TrailPolicy.AfterCrossing(false, false, float.PositiveInfinity, 0f) == ChainStep.LaneBack &&
          TrailPolicy.AfterCrossing(true, true, 2.1f, 0f) == ChainStep.Rejoin && TrailPolicy.AfterCrossing(true, false, float.PositiveInfinity, 0f) == ChainStep.Rejoin &&
          TrailPolicy.AfterCrossing(true, true, 1.0f, 1.6f) == ChainStep.Rejoin,
        "RC172a: the next step within 2 m (1.5 m height) starts held; off the NavMesh otherwise the trail is walked on; else rejoin");
    // 35.6 lane back to the NavMesh (or to the next entry)
    var off35 = new List<TrailPoint> { P35(17, 9.0f, 0.4f, 0f, false), P35(18, 9.6f, 0.2f, 0f, false, false), P35(19, 10.2f, 0f, 0f, true, false), P35(20, 10.8f, 0f, 0f, true, true), P35(21, 11.4f, 0f, 0f) };
    var lane35 = new List<V3>();
    bool lb35 = TrailPolicy.LaneBack(off35, new V3(9.4f, 0.4f, 0f), 17, 0, lane35, out int end35);
    var far35 = new List<TrailPoint>();
    for (int k = 1; k <= 40; k++) far35.Add(P35(k, k * 0.55f, 0f, 0f, false));
    var lane35b = new List<V3>();
    bool lbStop35 = TrailPolicy.LaneBack(far35, new V3(0f, 0f, 0f), 0, 6, lane35b, out int stop35);
    Check(lb35 && end35 == 20 && lane35.Count == 3 && Math.Abs(lane35[0].X - 9.4f) < Eps && Math.Abs(lane35[lane35.Count - 1].X - 10.8f) < Eps &&
          !TrailPolicy.LaneBack(far35, new V3(0f, 0f, 0f), 0, 0, new List<V3>(), out _) && lbStop35 && stop35 == 6,
        "RC172a: the lane back starts at the body and ends at the first grounded breadcrumb on the NavMesh (or the next entry); none within 15 m: none");
    Check(Math.Abs(TrailPolicy.LowestPose(new List<TrailPoint> { P35(1, 0, 0, 0, pose: 1f), P35(2, 1, 0, 0, pose: 0.42f), P35(3, 2, 0, 0, pose: 0.7f), P35(4, 3, 0, 0, pose: 0.1f) }, 1, 3) - 0.42f) < Eps &&
          TrailPolicy.LowestPose(new List<TrailPoint> { P35(1, 0, 0, 0, pose: float.NaN) }, 1, 1) == 1f,
        "RC172a: a demonstration's pose is the lowest along its own breadcrumbs");
    Check(TrailPolicy.DecisionInterval(0f) == 1f && TrailPolicy.DecisionInterval(1f) == 2f && TrailPolicy.DecisionInterval(float.NaN) == 1.5f && TrailPolicy.DecisionInterval(7f) == 2f,
        "RC172a: a decision every 1 - 2 s (PIT 1.1.2 FollowAction)");
    // 35.7 temporary edges
    Dictionary<string, object> J35(V3 v) => new Dictionary<string, object> { ["x"] = (double)v.X, ["y"] = (double)v.Y, ["z"] = (double)v.Z };
    var climbEp35 = eps35[0];
    var rec35 = new Dictionary<string, object>
    {
        ["Kind"] = "Climb", ["RawStart"] = J35(climbEp35.RawStart), ["RawEnd"] = J35(climbEp35.RawEnd), ["TraversalDuration"] = 1.4, ["ApproachMode"] = "Walk",
        ["NativeVaultParameters"] = new Dictionary<string, object> { ["Strategy"] = "Climb", ["VaultingPoint"] = J35(new V3(6f, 1.2f, 0f)), ["VaultingHeight"] = 1.2, ["VaultingLength"] = 0.6 }
    };
    TraversalEdge climb35 = TrailEdges.FromEpisode(climbEp35, rec35, null, 1f, out string why35);
    TraversalEdge climbNo35 = TrailEdges.FromEpisode(climbEp35, null, null, 1f, out string whyNo35);
    var walkEp35 = E35(40, 20, 26, "WalkThrough", new V3(11f, 0f, 0f), new V3(14f, 0f, 0f));
    TraversalEdge walk35 = TrailEdges.FromEpisode(walkEp35, null, new List<V3> { new V3(12f, 0f, 0.2f), new V3(13f, 0f, 0.2f) }, 0.42f, out _);
    TraversalEdge stand35 = TrailEdges.FromEpisode(walkEp35, null, null, 1f, out _);
    var jumpEp35 = E35(41, 30, 33, "Jump", new V3(16f, 0f, 0f), new V3(19f, 0f, 0f));
    TraversalEdge jump35 = TrailEdges.FromEpisode(jumpEp35, new Dictionary<string, object> { ["RawStart"] = J35(jumpEp35.RawStart), ["RawEnd"] = J35(jumpEp35.RawEnd), ["ApproachMode"] = "Sprint" }, null, 1f, out _);
    TraversalEdge longDrop35 = TrailEdges.FromEpisode(E35(42, 1, 2, "DropDown", new V3(0f, 0f, 0f), new V3(20f, -1f, 0f)), null, null, 1f, out string whyLong35);
    Check(climb35 != null && why35 == null && climb35.Class == EdgeClass.VaultClimb && climb35.Vault != null && climb35.Vault.Climb && climb35.Id == TrailEdges.IdOf(24) &&
          TrailEdges.IsTrail(climb35.Id) && !TrailEdges.IsLane(climb35.Id) && climb35.Key == "trail:24" && climb35.Chain == "trail" &&
          Math.Abs(climb35.RawStart.X - 5.5f) < Eps && Math.Abs(climb35.LearnedDuration - 1.4f) < Eps &&
          climbNo35 == null && whyNo35 == "vaultParametersInvalid",
        "RC172a: a Climb demonstration becomes a temporary VaultClimb edge through the importer's VaultOf (no native parameters: refused)");
    Check(walk35 != null && walk35.Class == EdgeClass.Walk && walk35.Crouch && Math.Abs(walk35.RequiredPose - 0.42f) < Eps && walk35.Lane != null && walk35.Lane.Count >= 4 &&
          stand35 != null && !stand35.Crouch && stand35.RequiredPose == 1f &&
          jump35 != null && jump35.Jump != null && jump35.Jump.Sprint && longDrop35 == null && whyLong35 == "spanImplausible" &&
          TrailEdges.FromEpisode(E35(43, 1, 2, "Ladder", new V3(0, 0, 0), new V3(1, 0, 0)), null, null, 1f, out string whyKind35) == null && whyKind35 == "unknownKind",
        "RC172a: a WalkThrough walks its own breadcrumbs as the lane at its lowest pose; Jump keeps its gait; the publish span gate holds; unknown kinds are refused");
    var settled35 = new V3(5.9f, 0f, 0.4f); var raw35 = new V3(5.5f, 0f, 0f); var farSettled35 = new V3(9f, 0f, 0f);
    Check(TrailEdges.End(true, settled35, raw35).X == settled35.X && TrailEdges.End(true, farSettled35, raw35).X == raw35.X && TrailEdges.End(false, settled35, raw35).X == raw35.X &&
          TrailEdges.SameCrossing(EdgeClass.Drop, new V3(0, 2, 0), new V3(2, 0, 0), EdgeClass.Drop, new V3(1.4f, 2.5f, 0), new V3(2, 0, 1.4f)) &&
          !TrailEdges.SameCrossing(EdgeClass.Drop, new V3(2, 0, 0), new V3(0, 2, 0), EdgeClass.Drop, new V3(0, 2, 0), new V3(2, 0, 0)) &&
          !TrailEdges.SameCrossing(EdgeClass.Walk, new V3(0, 2, 0), new V3(2, 0, 0), EdgeClass.Drop, new V3(0, 2, 0), new V3(2, 0, 0)) &&
          TrailEdges.Lane(TrailEdges.LaneIdBase + 1, lane35) is TraversalEdge l35 && l35.Class == EdgeClass.Walk && TrailEdges.IsLane(l35.Id) && l35.Lane.Count == 3 && l35.Axis.PlanarLength > 0.9f &&
          TrailEdges.Lane(TrailEdges.LaneIdBase + 2, new List<V3> { new V3(0, 0, 0) }) == null,
        "RC172a: the settled end of this direction when it is the same crossing; a published link of the same class and direction is reused; lanes are Walk edges");
    // 35.8 simulated follower over the Interchange box chain (Climb + Climb + DropDown, raid 20261116-223134 episodes 24 / 26 / 29):
    // the body crosses each step at its exit and the next step's entry is where the last one landed
    int cursor35 = 0, crosses35 = 0, chained35 = 0, rejoins35 = 0, lanes35 = 0;
    V3 body35 = new V3(4.4f, 0f, 0f);
    cursor35 = TrailPolicy.AdvanceCursor(line35, cursor35, body35, TrailPolicy.CursorCap(eps35, cursor35, 40));
    int i35 = TrailPolicy.FirstOwed(eps35, cursor35, 40);
    var path35 = new List<string>();
    TrailDecision d35 = TrailPolicy.Decide(new TrailInput { HasOwed = i35 >= 0, OwedUsable = true, PlainComplete = false, TrailLength = 8f, LeaderPlanar = 12f });
    while (d35.Action == TrailAction.Cross && i35 >= 0 && crosses35 < 10)
    {
        TrailEpisode e = eps35[i35];
        path35.Add(e.Kind + "#" + e.EpisodeId);
        crosses35++;
        cursor35 = Math.Max(cursor35, e.EndSeq);
        body35 = e.RawEnd;
        bool onNav = Math.Abs(body35.Y) < 0.1f;
        int n = TrailPolicy.NextOwedAfter(eps35, cursor35, 40, e.EpisodeId);
        float np = n >= 0 ? (eps35[n].RawStart - body35).PlanarLength : float.PositiveInfinity;
        float ndy = n >= 0 ? eps35[n].RawStart.Y - body35.Y : 0f;
        ChainStep s = TrailPolicy.AfterCrossing(onNav, n >= 0, np, ndy);
        if (s == ChainStep.Next) { chained35++; i35 = n; continue; }
        if (s == ChainStep.LaneBack) lanes35++;
        rejoins35++;
        break;
    }
    Check(crosses35 == 3 && chained35 == 2 && rejoins35 == 1 && lanes35 == 0 && string.Join(">", path35) == "Climb#24>Climb#26>DropDown#29" &&
          TrailPolicy.FirstOwed(eps35, cursor35, 40) == -1,
        "RC172a: the box chain is crossed Climb > Climb > DropDown held by the agent, one rejoin at the end on the NavMesh, nothing owed after");
    // the van (raid 20261116-223134 #10 + #11 reverse: a crouch WalkThrough whose ends are off the NavMesh): the trail edge is the
    // demonstration itself; the landing off the NavMesh walks the trail on to the first breadcrumb on it
    Check(TrailPolicy.AfterCrossing(false, false, float.PositiveInfinity, 0f) == ChainStep.LaneBack && lb35,
        "RC172a: a crossing that lands off the NavMesh with nothing owed walks the trail back to it before the bot is handed back");
    // 35.9 pins
    string ah35 = Read("CoreV2", "Agent", "AgentHost.cs");
    string at35 = Read("CoreV2", "Agent", "AgentTrail.cs");
    string tb35 = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    string th35 = Read("CoreV2", "Follow", "TrailHost.cs");
    string br35 = Read("Core", "FollowerLeaderTrailBridge.cs");
    string ev35 = Read("CoreV2", "Knowledge", "EdgeValidator.cs");
    Check(Regex.IsMatch(ah35, @"case AgentState\.Rejoin:\s*if \(ContinueTrail\(now, speed\)\) return;") &&
          ah35.Contains("ApplyStrategy(Planned ? ResumeStrategy.ReissueDestination : WalkPolicy.FirstResume(") &&
          ah35.Contains("if (Planned) return TrailHost.StillWanted(Bot, EdgeId);") && ah35.Contains("if (Planned) return !TrailHost.StillWanted(Bot, EdgeId);") &&
          Regex.IsMatch(Method(ah35, "private void ClearCrossing()"), @"TrailFailed\(""cleared"", Time\.time\);[^\n]*\s*plannedEdge = null;") &&
          // RC172c migration: a temporary trail edge still never reaches the ledger; its result goes to the learning store
          // (was: "if (TrailEdges.IsTrail(edge.Id)) return;")
          Method(ah35, "private void NoteOutcome(string outcome)").Contains("if (TrailEdges.IsTrail(edge.Id)) { TrailHost.NoteCandidate(Bot, edge, outcome); return; }") &&
          Method(ah35, "private void Release(string reason, float now, bool carry)").Contains("TrailFailed(\"released:\" + reason, now);") &&
          Read("CoreV2", "Agent", "AgentCrowd.cs").Contains("input.HasCrossing = EdgeId >= 0 && EdgeLive() && !FinishOnly;") &&
          Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("pre.EntryStillValid = !FinishOnly && EdgeId >= 0 && EdgeLive() &&"),
        "RC172a: a trail step is on no path (the trail's current step instead), chains at the Rejoin boundary, resumes by asking the run, and reports every end");
    string ct35 = Method(at35, "private bool ContinueTrail(float now, float speed)");
    Check(ct35.IndexOf("TrailHost.NoteCrossed(Bot, EdgeId, now);") < ct35.IndexOf("TrailHost.NextStep(") &&
          ct35.Contains("if (!lease.Valid || FinishOnly || ticket.Valid || !AgentHost.Alive(Bot) || SuspendNow() != SuspendReason.None) return false;") &&
          ct35.Contains("staging = body;") && ct35.Contains("Next = AgentState.Execute"),
        "RC172a: the cursor moves past a step before the next one is asked for; a chain starts from the body with the lease kept, never during a recovery step");
    Check(Method(at35, "internal bool AssignTrail(TraversalEdge e, float now)").Contains("if (e == null || State != AgentState.Idle || FinishOnly || SuspendNow() != SuspendReason.None) return false;"),
        "RC172a: only an idle agent takes a trail step");
    Check(tb35.Contains("areas = plain ? 0 : global::BotTraversal.CoreV2.Agent.AgentHost.VisibleAreas(bot, mode == TestTargetMode.Orbit);") &&
          tb35.Contains("string error = Issue(r.Bot, order.Target, TestTargetMode.FollowPlayer, out string status, out _, true, true);") &&
          Regex.IsMatch(tb35, @"case TestTargetMode\.Native:\s*case TestTargetMode\.FollowPlayer:") &&
          // RC172a3 migration: with nothing to walk the resume stops the mover (was: "if (r.Mode == TestTargetMode.FollowPlayer) return FollowDecide(r, Time.time, true);")
          tb35.Contains("if (FollowDecide(r, Time.time, true)) return true;") &&
          // RC172a2 migration: a follower at its walk target is not stuck either (was: "if (!waitsNearLeader && !busy) WatchStuck(r, p, now);")
          Method(tb35, "private static string TickFollow(Run r, Vector3 p, float now)").Contains("if (!waitsNearLeader && !waitsAtTarget && !busy) WatchStuck(r, p, now);"),
        "RC172a: a staging route is plain NavMesh, a leader route sees the run's links, GoToPoint like PIT; the agent's resume asks the trail; a bot waiting near you is not stuck");
    Check(Enum.GetNames<TestTargetMode>().SequenceEqual(new[] { "Native", "QuestingBotsSim", "LootingBotsSim", "Orbit", "FollowPlayer" }),
        "RC172a: F12 06 Target Mode gains FollowPlayer last (the other values keep their numbers)");
    Check(!Regex.IsMatch(br35, @"(BreadcrumbRoute|TraversalEpisodeStream|LearnedTraversalEdges|LearningAuditHeldDropDowns|LearningV349CurrentRaidSemanticDisproofEdges)\.(Add|Remove|Clear|Insert)") &&
          !br35.Contains("File.") && !br35.Contains("WriteEvent("),
        "RC172a: the leader trail bridge only reads the legacy recorder (no writes, no files)");
    // RC173h migration: the skip check carries the teammate rule (was: "if (!TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength))")
    Check(th35.Contains("if (!TrailPolicy.ShouldSkip(plainComplete, plainLength, trailLength, teammate))") && th35.Contains("using (NavQueryObserver.Scope(0))") &&
          // RC173f migration: a held record is refused only where the plain NavMesh walks it (was: "if (Runtime.LeaderEpisodeHeld(ep.EdgeId)) { refused = \"learningAuditHeld\"; return null; }")
          th35.Contains("if (Runtime.LeaderEpisodeHeld(ep.EdgeId) && !HeldCrossable(bot, f, ep, chainFrom, plainComplete, plainLength, trailLength)) { refused = \"learningAuditHeld\"; return null; }") &&
          th35.Contains("TrailEdges.SameCrossing(p.Class, p.Entry, p.Exit, cls, entry, exit)") && !th35.Contains("PrivateLinkPublisher.TryPublish"),
        "RC172a: the skip measure is the plain NavMesh; held records are not crossed; a published link of the same crossing is reused; temporary edges are never published");
    Check(Method(ev35, "internal static string PrepareTrail(TraversalEdge e, Vector3? approach, out bool entryOnNavMesh, out bool exitOnNavMesh)").Contains("else return \"entryOffNavMesh\";"),
        "RC172a: a first step whose entry is off the NavMesh needs a breadcrumb on it before the demonstration");
    string dl35 = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs");
    Check(new[] { "v2.trail.cross", "v2.trail.skip", "v2.trail.chase", "v2.trail.result", "v2.trail.chain", "v2.trail.edge", "v2.trail.refused", "v2.trail.decision", "v2.trail.summary", "v2.agent.trail" }.All(e => dl35.Contains("\"" + e + "\"")),
        "RC172a: the trail events are summary events");
    // 35.10 G2: no feature logic in FollowerTraversalTestRuntime
    string rt35 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt35.Contains("RC172a") && !rt35.Contains("TrailHost") && !rt35.Contains("TrailPolicy") && !rt35.Contains("TrailPoint"),
        "RC172a: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 36. RC172a2: the RC172a raid (20261117-104951-443-Interchange-g2). The box chain's second Climb walked back 1.2 m
    // for its run-in from the top of the first box and fell off (0 of 4); the plain path to the player on a box / in
    // the van snapped to the ground or the van's roof (a Climb skipped; followers on the roof); a step staged on the
    // ground below a raised entry; 11.6 s tracking a staging point with no plain path; the new step counted failed by
    // the agent's own clear; followers waiting below the player counted as stuck (5 unsticks).
    // 36.1 the confined start (pure)
    float[] g36(params float[] ys) { var a = new float[10]; for (int k = 0; k < a.Length; k++) a[k] = k < ys.Length ? ys[k] : float.NaN; return a; }
    float roomBox36 = VaultClimbPolicy.RoomBehind(22.40f, g36(22.40f, 22.41f, 22.39f, 21.33f, 21.33f), 10);
    float roomFlat36 = VaultClimbPolicy.RoomBehind(21.37f, g36(21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 21.33f), 10);
    float roomShort36 = VaultClimbPolicy.RoomBehind(21.37f, g36(21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 21.33f, 22.6f, 22.6f), 10);
    Check(Math.Abs(roomBox36 - 0.45f) < Eps && Math.Abs(roomFlat36 - 1.5f) < Eps && Math.Abs(roomShort36 - 0.9f) < Eps &&
          VaultClimbPolicy.RoomBehind(21.37f, g36(), 10) == 0f,
        "RC172a2: the room behind the raw start is the surface at its height (0.3 m), sampled every 0.15 m");
    Check(VaultClimbPolicy.LeadInFor(true, roomFlat36) == VaultClimbPolicy.LeadInMetres && VaultClimbPolicy.LeadInFor(true, float.NaN) == VaultClimbPolicy.LeadInMetres &&
          Math.Abs(VaultClimbPolicy.LeadInFor(true, roomShort36) - 0.75f) < Eps && VaultClimbPolicy.LeadInFor(true, roomBox36) == 0f &&
          VaultClimbPolicy.LeadInFor(false, roomBox36) == VaultClimbPolicy.LeadInMetres && VaultClimbPolicy.LeadInFor(false, roomShort36) == VaultClimbPolicy.LeadInMetres,
        "RC172a2: a Climb's lead-in is 1.2 m with room, room - 0.15 m (>= 0.6) with less, a standing start below; a Vault keeps 1.2 m");
    Check(!VaultClimbPolicy.NeedsLeadIn(-0.23f, 0.02f, 0f) && VaultClimbPolicy.NeedsLeadIn(-0.5f, 0f, 0f) && VaultClimbPolicy.NeedsLeadIn(0.2f, 0f, 0f) && VaultClimbPolicy.NeedsLeadIn(-0.1f, 0.3f, 0f) &&
          VaultClimbPolicy.NeedsLeadIn(-0.4f, 0f, 0.75f) && !VaultClimbPolicy.NeedsLeadIn(-0.5f, 0f, 0.75f) &&
          VaultClimbPolicy.NeedsLeadIn(-0.5f, 0f, 1.2f) == VaultClimbPolicy.NeedsLeadIn(-0.5f, 0f) && VaultClimbPolicy.NeedsLeadIn(-0.7f, 0.6f, 1.2f) == VaultClimbPolicy.NeedsLeadIn(-0.7f, 0.6f),
        "RC172a2: a standing start walks only to its stand point; a short lead-in walks back less; the full lead-in is the RC170 rule");
    Check(VaultClimbPolicy.TurnInPlace(true, 0f, 53.6f) && !VaultClimbPolicy.TurnInPlace(true, 0f, 11f) && !VaultClimbPolicy.TurnInPlace(true, 1.2f, 53.6f) &&
          !VaultClimbPolicy.TurnInPlace(false, 0f, 53.6f) && VaultClimbPolicy.TurnInPlace(true, 0f, float.NaN),
        "RC172a2: a standing Climb more than 12 degrees off turns in place first");
    var stand36 = new VaultClimbPolicy.Entry { Distance = 0.23f, Forward = -0.23f, Lateral = 0.02f, Heading = 10f, Rise = 0.01f, ForwardGain = 0f, Grounded = true };
    var off36 = stand36; off36.Heading = 53.6f;
    Check(VaultClimbPolicy.Block(true, stand36, 0.22f) == null && VaultClimbPolicy.Block(true, off36, 0.22f) == "heading",
        "RC172a2: the box's second Climb (0.23 m before the raw start) only had to turn: turned, the standing entry is acquired without walking");
    // 36.2 the follow target and the skip measure (pure)
    Check(TrailPolicy.Reaches(0.3f, -0.2f) && !TrailPolicy.Reaches(0.2f, -1.1f) && !TrailPolicy.Reaches(1.2f, 0f) && !TrailPolicy.Reaches(float.NaN, 0f),
        "RC172a2: the plain path reaches the player only where it snapped to the player (the player on the box: 1.1 m down, not reached)");
    TrailPoint P36(int seq, bool nav, bool grounded) => new TrailPoint { Seq = seq, Pos = new V3(seq, 21.3f, 0f), OnNavMesh = nav, Grounded = grounded, Pose = 1f };
    var pts36 = new List<TrailPoint> { P36(1, true, true), P36(2, true, true), P36(3, true, false), P36(4, false, true), P36(5, false, false) };
    var far36 = new List<TrailPoint> { P36(1, true, true) };
    for (int k = 2; k <= 45; k++) far36.Add(P36(k, false, true));
    Check(TrailPolicy.LeaderStandIn(pts36) == 1 && TrailPolicy.LeaderStandIn(far36) == -1 && TrailPolicy.LeaderStandIn(new List<TrailPoint>()) == -1,
        "RC172a2: the stand-in is the newest grounded breadcrumb on the NavMesh within the last 40");
    Check(TrailPolicy.Arrived(1.4f, 0.9f) && !TrailPolicy.Arrived(1.6f, 0f) && !TrailPolicy.Arrived(0.5f, 1.2f) && !TrailPolicy.Arrived(float.NaN, 0f),
        "RC172a2: at the walk target within 1.5 m (1 m height) a follower waits");
    // 36.3 the chain head: the box from raid 20261117-104951 (episodes 82 / 83 / 84)
    TrailEpisode E36(int id, int s, int e, string kind, V3 a, V3 b) => new TrailEpisode { EpisodeId = id, StartSeq = s, EndSeq = e, Kind = kind, RawStart = a, RawEnd = b, Entry = a, Exit = b };
    var box36 = new List<TrailEpisode>
    {
        E36(82, 1909, 1912, "Climb", new V3(-165.2f, 21.4f, -117.0f), new V3(-165.2f, 22.4f, -117.5f)),
        E36(83, 1915, 1918, "Climb", new V3(-165.2f, 22.4f, -118.0f), new V3(-165.3f, 23.5f, -119.0f)),
        E36(84, 1922, 1926, "DropDown", new V3(-165.2f, 23.5f, -120.3f), new V3(-164.7f, 21.5f, -121.5f)),
        E36(85, 1930, 1934, "Climb", new V3(-150f, 22.4f, -100f), new V3(-150f, 23.4f, -101f))   // off the NavMesh, nothing ends there
    };
    Func<TrailEpisode, bool> raised36 = e => e.Entry.Y > 22f;
    Check(TrailPolicy.ChainHead(box36, 1, raised36) == 0 && TrailPolicy.ChainHead(box36, 2, raised36) == 0 && TrailPolicy.ChainHead(box36, 0, raised36) == 0 &&
          TrailPolicy.ChainHead(box36, 3, raised36) == 3 && TrailPolicy.ChainHead(box36, 1, e => false) == 1 && TrailPolicy.ChainHead(box36, -1, raised36) == -1,
        "RC172a2: an owed step whose entry is raised starts from the head of its chain (the box's second Climb and DropDown: the first Climb)");
    // the follower at the box after the first Climb was retired (cursor 1913): owed 83, head 82; crossed 82, then 83 and 84 chain on
    int cur36 = 1913;
    int oi36 = TrailPolicy.FirstOwed(box36, cur36, 1930);
    int hd36 = TrailPolicy.ChainHead(box36, oi36, raised36);
    int c36 = Math.Max(cur36, box36[hd36].EndSeq);
    int n1 = TrailPolicy.NextOwedAfter(box36, c36, 1930, box36[hd36].EpisodeId);
    int n2 = n1 >= 0 ? TrailPolicy.NextOwedAfter(box36, Math.Max(c36, box36[n1].EndSeq), 1930, box36[n1].EpisodeId) : -1;
    Check(oi36 == 1 && hd36 == 0 && n1 == 1 && n2 == 2 &&
          TrailPolicy.AfterCrossing(false, true, (box36[1].Entry - box36[0].Exit).PlanarLength, box36[1].Entry.Y - box36[0].Exit.Y) == ChainStep.Next &&
          TrailPolicy.AfterCrossing(false, true, (box36[2].Entry - box36[1].Exit).PlanarLength, box36[2].Entry.Y - box36[1].Exit.Y) == ChainStep.Next,
        "RC172a2: from the head the box is crossed Climb > Climb > DropDown, each next step within 2 m");
    // 36.4 pins
    string ve36 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs");
    string begin36 = Method(ve36, "internal bool Begin(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player, float now)");
    Check(begin36.Contains("RoomBehind = MeasureRoomBehind(player);") && begin36.Contains("LeadInLength = VaultClimbPolicy.LeadInFor(climb, RoomBehind);") &&
          begin36.Contains("VaultClimbPolicy.NeedsLeadIn(Forward, Lateral, LeadInLength)") &&
          ve36.IndexOf("TurnInPlace = VaultClimbPolicy.TurnInPlace(climb, LeadInLength, Heading);") < ve36.IndexOf("var e = new VaultClimbPolicy.Entry") &&
          ve36.Contains("return Fail(\"vaultEntryNotAcquired\", \"turnInPlaceTimeout\");"),
        "RC172a2: the executor measures the room, sizes the lead-in and turns a standing Climb before the entry check");
    string ah36 = Read("CoreV2", "Agent", "AgentHost.cs");
    // RC172c2 migration: the still branch is multi-line now (turn in place while not native, else hold the travel look) (was the one-line branch)
    Check(ah36.Contains("if (edgeClass == EdgeClass.VaultClimb && vault.TurnInPlace && !vault.NativeActive) TurnInPlaceTick(now);") &&
          Regex.IsMatch(Method(Read("CoreV2", "Agent", "AgentVault.cs"), "private void TurnInPlaceTick(float now)"), @"MotionDriver\.Stop\(lease, StopIntent\.TurnInPlace\);\s*MotionDriver\.Face\(lease, vault\.Direction\);\s*TurnFacing\(vault\.Direction, true, now\);"),
        "RC172a2: turning in place writes no walk input (TurnInPlace stop), faces the obstacle and turns the body");
    string th36 = Read("CoreV2", "Follow", "TrailHost.cs");
    Check(th36.Contains("if (!TrailPolicy.Reaches(Planar(b.position, to), b.position.y - to.y)) return;") &&
          th36.Contains("int head = oi >= 0 ? TrailPolicy.ChainHead(Episodes, oi, EntryOffNavMesh) : -1;") &&
          th36.Contains("Vector3 target = LeaderTarget(lp, out bool standIn);") &&
          th36.Contains("order = LeaderOrder(body, target, d.Reason, standIn);") && th36.Contains("Plain(body, lp, out plainComplete, out plainLength);") &&
          th36.Contains("if (Mathf.Abs(p.Pos.Y - entry.y) > TrailPolicy.ReachVertical) continue;"),
        "RC172a2: the skip measures the plain path to the player itself; the follower walks to the stand-in; a raised entry starts from its chain head, never staged on the ground below");
    string tb36 = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    Check(tb36.Contains("if (error == null && status == NavMeshPathStatus.PathPartial.ToString()) error = \"partial\";") &&
          tb36.Contains("if (!waitsNearLeader && !waitsAtTarget && !busy) WatchStuck(r, p, now);"),
        "RC172a2: a staging point without a plain path fails at once; a follower told to stop or at its walk target is not stuck");
    string at36 = Method(Read("CoreV2", "Agent", "AgentTrail.cs"), "internal bool AssignTrail(TraversalEdge e, float now)");
    Check(at36.IndexOf("plannedEdge = null;") >= 0 && at36.IndexOf("plannedEdge = null;") < at36.IndexOf("ClearCrossing();"),
        "RC172a2: assigning a trail step never reports the new step failed (the agent's clear ran with the old planned edge)");
    // 36.5 one release identity (RC172a left DiagnosticsSession at RC171i: the raid log and the ledgers said RC171i)
    string ds36 = Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs");
    var rm36 = Regex.Match(ds36, "ReleaseMarker = \"(V2-[^\"]+)\"");
    var dv36 = Regex.Match(ds36, "DetailedVersion = \"([^\"]+)\"");
    string av36 = Read("AssemblyVersion.cs");
    Check(rm36.Success && dv36.Success && Read("BotTraversalPlugin.cs").Contains("loaded: " + rm36.Groups[1].Value + "\"") &&
          av36.Contains("AssemblyInformationalVersion(\"" + dv36.Groups[1].Value + "\")") && rm36.Groups[1].Value == "V2-RC175a-SPT416",   // RC172a3 migration: V2-RC172a2-SPT416 -> V2-RC172a3-SPT416; RC172b migration: -> V2-RC172b-SPT416; RC172b2 migration: -> V2-RC172b2-SPT416; RC172b3 migration: -> V2-RC172c2-SPT416; RC172c2 migration: -> V2-RC172c2-SPT416; RC172c3 migration: -> V2-RC172c3-SPT416; RC172c4 migration: -> V2-RC172c4-SPT416; RC172c5 migration: -> V2-RC172c5-SPT416; RC172c6 migration: -> V2-RC172c6-SPT416; RC173 migration: -> V2-RC173-SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
        "RC172a2: the startup label, the diagnostics release marker and the assembly version name the same release");
    // 36.6 G2
    string rt36 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt36.Contains("RC172a2") && !rt36.Contains("LeaderStandIn") && !rt36.Contains("ChainHead") && !rt36.Contains("TurnInPlace"),
        "RC172a2: no feature logic in FollowerTraversalTestRuntime");

    // 37. RC172a3: the RC172a2 raid (20261117-125731-460-Interchange-g2). Followers went over the van's roof on the way back
    // (the mover's old staging path pulled one back after the trail said Stop; a lane's failure cooled every Walk link for
    // 120 s and the next van passage was chased over the roof); the trail sent a follower back for a Climb its route had
    // just crossed and it timed out twice on the roof; a failed in-place Jump and an in-and-out-the-same-side pair of
    // WalkThroughs were followed like real demonstrations.
    // 37.1 futile demonstrations (pure; the raid's episodes)
    TrailEpisode E37(int id, int edge, int s, int e, string kind, V3 a, V3 b) => new TrailEpisode { EpisodeId = id, EdgeId = edge, StartSeq = s, EndSeq = e, Kind = kind, RawStart = a, RawEnd = b, Entry = a, Exit = b };
    var van37 = new List<TrailEpisode>
    {
        E37(28, 21, 591, 600, "WalkThrough", new V3(-169.38f, 21.78f, -117.84f), new V3(-169.86f, 22.03f, -120.92f)),
        E37(30, 20, 600, 611, "WalkThrough", new V3(-169.67f, 22.03f, -120.82f), new V3(-171.11f, 21.36f, -122.02f)),
        E37(88, 38, 1584, 1586, "WalkThrough", new V3(-170.52f, 21.87f, -121.07f), new V3(-169.73f, 22.02f, -121.07f)),
        E37(90, 39, 1586, 1594, "WalkThrough", new V3(-169.73f, 22.02f, -121.07f), new V3(-171.04f, 21.37f, -121.02f)),
        E37(116, 40, 1611, 1613, "Jump", new V3(-171.31f, 21.41f, -121.75f), new V3(-171.44f, 21.72f, -121.83f)),
        E37(126, 3, 1737, 1741, "Climb", new V3(-169.86f, 21.37f, -124.22f), new V3(-169.75f, 22.54f, -123.42f)),
        E37(130, 99, 1800, 1803, "Climb", new V3(-150f, 21.4f, -100f), new V3(-150.2f, 21.6f, -101f)),
        E37(131, 98, 1810, 1812, "DropDown", new V3(-140f, 23.4f, -90f), new V3(-140.1f, 21.4f, -90.3f))
    };
    Check(TrailPolicy.Futile(van37, 4) == "inPlace" && TrailPolicy.Futile(van37, 6) == "noRise" &&
          TrailPolicy.Futile(van37, 2) == "roundTrip" && TrailPolicy.Futile(van37, 3) == "roundTrip",
        "RC172a3: a 0.16 m Jump is in place, a Climb that gained 0.2 m did not rise, into the van's side and out the same side is a round trip");
    Check(TrailPolicy.Futile(van37, 0) == null && TrailPolicy.Futile(van37, 1) == null && TrailPolicy.Futile(van37, 5) == null && TrailPolicy.Futile(van37, 7) == null &&
          TrailPolicy.Futile(van37, -1) == null && TrailPolicy.Futile(van37, 8) == null && TrailPolicy.Futile(null, 0) == null,
        "RC172a3: the van passage (in one side, out the other), the rear Climb and a 2 m DropDown stay owed");
    Check(TrailPolicy.RoundTrip(van37[2], van37[3]) && !TrailPolicy.RoundTrip(van37[3], van37[2]) && !TrailPolicy.RoundTrip(van37[0], van37[1]) &&
          !TrailPolicy.RoundTrip(van37[2], van37[2]) && !TrailPolicy.RoundTrip(null, van37[3]),
        "RC172a3: a round trip is the next demonstration (within 2 breadcrumbs, from the exit) ending within 1 m (0.6 m height) of the start");
    // 37.2 a crossing on the route stands for the owed demonstration of the same crossing (the follower over Climb #3 at 617.8 s)
    Func<TrailEpisode, bool> rear37 = e => e.EdgeId == 3;
    Check(TrailPolicy.RouteCredit(van37, 1700, 1800, rear37) == 5 && TrailPolicy.RouteCredit(van37, 1741, 1800, rear37) == -1 &&
          TrailPolicy.RouteCredit(van37, 1700, 1739, rear37) == -1 && TrailPolicy.RouteCredit(van37, 1700, 1800, e => false) == -1 &&
          TrailPolicy.RouteCredit(van37, 0, 2000, e => e.Kind == "WalkThrough") == 0 && TrailPolicy.RouteCredit(null, 0, 1, rear37) == -1,
        "RC172a3: the earliest owed demonstration of the same crossing is credited; nothing past the cursor or not yet complete");
    // 37.3 a trail step's failure is counted per demonstration, not by cooling its class
    Check(!TrailPolicy.FailureCoolsClass(TrailEdges.EpisodeIdBase + 3) && !TrailPolicy.FailureCoolsClass(TrailEdges.LaneIdBase + 7) && TrailPolicy.FailureCoolsClass(3) && TrailPolicy.FailureCoolsClass(40),
        "RC172a3: a lane (2000007 at 405.9 s) or a trail edge failing does not hide the Walk links for 120 s; a learned link still does");
    // 37.4 pins
    string th37 = Read("CoreV2", "Follow", "TrailHost.cs");
    string tb37 = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    string ah37 = Read("CoreV2", "Agent", "AgentHost.cs");
    string ar37 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    Check(th37.Contains("while (oi >= 0 && RetireFutile(bot, f, oi)) oi = TrailPolicy.FirstOwed(Episodes, f.Cursor, leaderSeq);") &&
          th37.Contains("while (ni >= 0 && RetireFutile(bot, f, ni)) ni = TrailPolicy.NextOwedAfter(Episodes, f.Cursor, leaderSeq, previousEpisode);") &&
          Method(th37, "private static bool RetireFutile(BotOwner bot, Follower f, int index)").Contains("\"v2.trail.futile\""),
        "RC172a3: a futile owed demonstration is retired before a decision and before a chain's next step, with v2.trail.futile");
    Check(Method(th37, "internal static void NoteRouteCrossed(BotOwner bot, TraversalEdge edge, float now)").Contains("TrailPolicy.RouteCredit(Episodes, f.Cursor, leaderSeq,") &&
          Method(th37, "internal static void NoteRouteCrossed(BotOwner bot, TraversalEdge edge, float now)").Contains("TrailEdges.SameCrossing(edge.Class, edge.Entry, edge.Exit, PublishPolicy.ClassOf(kind), entry, exit)") &&
          // RC173t migration: a route crossing is still credited first; it then goes on to its hand-over link (ContinueRoute) or rejoins
          // RC175a migration: credited first, then the next leg of a leg chain, then the hand-over link (one line each)
          Read("CoreV2", "Agent", "AgentTrail.cs").Contains("TrailHost.NoteRouteCrossed(Bot, edge, now);   // RC172a3: a crossing on the route can stand for an owed step"),
        "RC172a3: a route crossing (not a trail step) moves the cursor past the owed demonstration of the same crossing");
    Check(th37.Contains("bool crouch = kind == EdgeKind.WalkThrough && PosturePolicy.Crouched(TrailPolicy.LowestPose(Points, ep.StartSeq, ep.EndSeq));") &&
          th37.Contains("if (!LinkRules.Selectable(AgentHost.UsableClassMaskOf(bot), cls, crouch)) { refused = \"classCooling\"; return null; }"),
        "RC172a3: a trail step is refused only when its own cooldown slot (crouch or not) is cooling");
    // RC172b3 migration: never for a PIT follower either (was: "FailureCoolsClass(EdgeId) && ...")
    Check(ah37.Contains("if (TrailPolicy.FailureCoolsClass(EdgeId, Core.BossPlayers.IsPitFollower(Bot)) && CooldownUntil[CooldownSlot] < until) CooldownUntil[CooldownSlot] = until;") &&
          ar37.Contains("TrailPolicy.FailureCoolsClass(EdgeId, Core.BossPlayers.IsPitFollower(Bot)) && CooldownUntil[CooldownSlot] < now + cooldown"),
        "RC172a3: the detour and the route-around cool the class only for learned links");
    Check(tb37.Contains("if (FollowDecide(r, Time.time, true)) return true;") && tb37.Contains("StopMover(r);") &&
          tb37.Contains("if (!fromAgent && r.FollowStaging && r.FollowPending == null && !global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot)) StopMover(r);") &&
          Method(tb37, "private static void StopMover(Run r)").Contains("r.Bot.Mover?.Stop();"),
        "RC172a3: the agent's resume with nothing to walk and the trail's Stop after a staging walk stop the mover (the old path pulled the bot back to the roof)");
    // 37.5 one release identity
    var rm37 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172b migration: the release is RC172b now (was: V2-RC172a3-SPT416 / 1.0.1+RC172a3.SPT416)
    // RC172b2 migration: the release is RC172b2 now (was: V2-RC172b-SPT416 / 1.0.1+RC172b.SPT416)
    // RC172b3 migration: the release is RC172b3 now (was: V2-RC172b2-SPT416 / 1.0.1+RC172b2.SPT416)
    // RC172c migration: the release is RC172c now (was V2-RC172b3-SPT416 / 1.0.1+RC172b3.SPT416); RC172c2 migration: -> V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416
    // RC172c3 migration: V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416 -> V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416; RC172c4 migration: -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm37.Success && rm37.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416"),
        "RC172a3: the release marker and the assembly version name RC172a3");
    // 37.6 G2
    Check(!rt36.Contains("RC172a3") && !rt36.Contains("Futile") && !rt36.Contains("RouteCredit") && !rt36.Contains("StopMover"),
        "RC172a3: no feature logic in FollowerTraversalTestRuntime");

    // 38. RC172b: PIT followers switched to Core v2 (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.2 - 3.4, 4.2). One follower
    // belongs to one core for the raid (decided at registration; F12 11 None / EveryOther / All, from the next raid). The
    // legacy core sees a Core v2 follower as "not a follower"; both cores keep the full list for the eight-second guarantee,
    // the collision yield, the black box, the moving-leader chase, PassThrough and the leader's recorder.
    // 38.1 ownership (pure)
    Check(!BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.None, true, 1) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.EveryOther, true, 0) &&
          BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.EveryOther, true, 1) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.EveryOther, true, 2) &&
          BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.EveryOther, true, 3) && BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.All, true, 0) &&
          !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.All, false, 0) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.V2(BotTraversal.CoreV2.Host.PitFollowerCore.All, true, -1),
        "RC172b: None keeps every follower legacy; EveryOther gives Core v2 the 2nd, 4th ... (one follower: a legacy raid); All gives it every one; Core v2 must be on");
    Check(BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.Owned(true, false) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.Owned(true, true) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.Owned(false, false),
        "RC172b: a follower handed back to the legacy core stays there");
    Check(BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly, true, false, true) && !BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly, true, false, false) &&
          !BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.Off, true, false, true) && BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly, false, true) &&
          !BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly, true, true) && !BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly, false, false, true),
        "RC172b: a PIT follower is Core v2's only when Core v2 owns it; test bots unchanged; Off is off");
    // 38.2 PitFollowerPolicy (pure)
    var calm38 = new PitFollowerState { Alive = true };
    PitFollowerState With38(Func<PitFollowerState, PitFollowerState> f) => f(calm38);
    // RC172b2 migration (the player's request after raid 20261117-150620): a fight is no hold any more - HoldReason is null
    // for it and PitFollowerPolicy.CombatReason names it (was: HoldReason == "combat" / "underFire" / "grenade" / "threat")
    Check(PitFollowerPolicy.HoldReason(calm38, false) == null &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Alive = false; return s; }), false) == "dead" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Enemy = true; return s; }), true) == null && PitFollowerPolicy.CombatReason(With38(s => { s.Enemy = true; return s; })) == "combat" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.UnderFire = true; return s; }), false) == null && PitFollowerPolicy.CombatReason(With38(s => { s.UnderFire = true; return s; })) == "underFire" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Grenade = true; return s; }), false) == null && PitFollowerPolicy.CombatReason(With38(s => { s.Grenade = true; return s; })) == "grenade" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.SurvivalThreat = true; return s; }), false) == null && PitFollowerPolicy.CombatReason(With38(s => { s.SurvivalThreat = true; return s; })) == "threat" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Medical = true; return s; }), true) == "medical" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Command = 1; s.CommandName = "HoldPosition"; return s; }), true) == "command:HoldPosition" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Command = 99; return s; }), false) == "command:99",
        "RC172b: healing and any PIT command (Hold, go to a point, loot) hold BT off, even mid-crossing (RC172b2: a fight, fire, a grenade or a survival threat no longer do)");
    Check(PitFollowerPolicy.HoldReason(With38(s => { s.Overridden = true; return s; }), false) == "overridden" &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Overridden = true; return s; }), true) == null &&
          PitFollowerPolicy.HoldReason(With38(s => { s.Teleporting = true; return s; }), true) == null &&
          PitFollowerPolicy.HoldReason(With38(s => { s.HandsBusy = true; return s; }), false) == "hands" &&
          PitFollowerPolicy.EndsRoute("combat") && !PitFollowerPolicy.EndsRoute(null),
        "RC172b: the agent's own crossing (an EFT animation, its teleport) does not hold it off; idle, busy hands do");
    // RC172b2 migration: the fight is passed apart (combatReason); it still keeps the moving-leader chase off
    // (was: MovingFollowEligible(holdReason, btRoute, agentBusy, grounded) with "combat" as a hold reason)
    Check(PitFollowerPolicy.MovingFollowEligible(null, null, false, false, true) && !PitFollowerPolicy.MovingFollowEligible(null, "combat", false, false, true) &&
          !PitFollowerPolicy.MovingFollowEligible("command:1", null, false, false, true) &&
          !PitFollowerPolicy.MovingFollowEligible(null, null, true, false, true) && !PitFollowerPolicy.MovingFollowEligible(null, null, false, true, true) &&
          !PitFollowerPolicy.MovingFollowEligible(null, null, false, false, false),
        "RC172b: the RC160 moving-leader chase only without a hold, a BT route or the agent, on the ground");
    // RC172b2 migration: the fight is passed apart and stays hard (was: LivenessExemption(holdReason, agentBusy, agentWaits))
    Check(PitFollowerPolicy.LivenessExemption("command:HoldPosition", null, false, false) == 2 && PitFollowerPolicy.LivenessExemption(null, "underFire", false, false) == 2 &&
          PitFollowerPolicy.LivenessExemption(null, null, true, false) == 1 &&
          PitFollowerPolicy.LivenessExemption(null, null, false, true) == 1 && PitFollowerPolicy.LivenessExemption(null, null, false, false) == 0,
        "RC172b: the eight-second guarantee: a hold is hard, the agent at work soft, otherwise none");
    // 38.3 pins: ownership at the call sites (design review 5 risk 4: every call site's class fixed here)
    string sc38 = Read("Core", "StandaloneContracts.cs");
    Check(sc38.Contains("internal static bool IsFollower(BotOwner bot) => FollowerEnvironment.Owns(bot) && !global::BotTraversal.CoreV2.Host.FollowerOwnership.IsV2(bot);") &&
          sc38.Contains("internal static bool IsPitFollower(BotOwner bot) => FollowerEnvironment.Owns(bot);") &&
          sc38.Contains("global::BotTraversal.CoreV2.Host.FollowerOwnership.Note(bot);"),
        "RC172b: BossPlayers.IsFollower is the legacy core's followers, IsPitFollower every PIT follower; registration decides the owner");
    var legacySites38 = new Dictionary<string, int>();
    var pitSites38 = new Dictionary<string, int>();
    foreach (string f in Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
    {
        string t = File.ReadAllText(f), n = Path.GetFileName(f);
        int a = Regex.Matches(t, @"BossPlayers\.IsFollower\(").Count, b = Regex.Matches(t, @"BossPlayers\.IsPitFollower\(").Count;
        if (a > 0) legacySites38[n] = a;
        if (b > 0) pitSites38[n] = b;
    }
    string Sites38(Dictionary<string, int> d) => string.Join(",", d.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
    // RC172b3 migration: + the class cooldown writes (AgentHost.Detour, AgentRecovery ReturnAndRouteAround: no cooldown for a
    // PIT follower) and the leak (CoreV2Host: no follower's leak turns the links off)
    // RC173 migration: + GeneralBots (2: a PIT follower is never a general bot - eligibility and Tracks) (was: "...,CoreV2Host.cs=2")
    // RC173h migration: + CullingExemption (1: followers are exempt from bot culling) and TeleportGuard (2: a follower's
    // teleport is watched, its regroup spot checked) (was: "...,CoreV2Host.cs=2,GeneralBots.cs=2")
    // RC173w migration: + FollowerMovementWriterAuthorityPatch (2: a Core v2 PIT follower keeps the crowd write rules - AllowCore
    // and PIT's GoToByWay follow path) (was: "...,CullingExemption.cs=1,GeneralBots.cs=2,TeleportGuard.cs=2")
    Check(Sites38(pitSites38) == "AgentHost.cs=1,AgentRecovery.cs=2,BotTraversalPlugin.cs=1,CoreSelector.cs=1,CoreV2Host.cs=2,CullingExemption.cs=1,FollowerMovementWriterAuthorityPatch.cs=2,GeneralBots.cs=2,TeleportGuard.cs=2",
        "RC172b: the full PIT follower list is read at: Core v2's rescue teleport, the black box (plugin), the core selector, the leak log (" + Sites38(pitSites38) + ")");
    Check(Sites38(legacySites38) == "BotTraversalPlugin.cs=1,CoreV2Host.cs=2,FollowerCapabilityFollowGaitHost.cs=2,FollowerCapabilityNativeConsumerHost.cs=1,FollowerCapabilityPreparationHost.cs=1,FollowerCapabilityRouteContinuationHost.cs=1,FollowerCapabilityRouteRetryHost.cs=2,FollowerCoreV2OwnershipBridge.cs=1,FollowerMovementWriterAuthority.cs=2,FollowerMovementWriterAuthorityPatch.cs=5,FollowerTraversalTestRuntime.cs=14,MotionDriver.cs=1",
        "RC172b: the legacy core's follower checks (" + Sites38(legacySites38) + "): every one is the legacy core's own work, MotionDriver refuses only its followers, the physical leak scan skips only its followers");
    string pl38 = Read("BotTraversalPlugin.cs");
    Check(pl38.Contains("if(BossPlayers.IsFollower(bot))") && pl38.Contains("BotOwnerUpdateHub.Invoke(bot);") &&
          pl38.Contains("else if(BossPlayers.IsPitFollower(bot))") && pl38.Contains("FollowerTraversalTestRuntime.RecordCoreV2FollowerSnapshot(bot);") &&
          !pl38.Contains("if(FollowerEnvironment.Owns(bot))") &&
          pl38.IndexOf("PitTrailDriver.Tick(followers,world.MainPlayer,Time.time);") < pl38.IndexOf("AgentHost.Tick(Time.time);") &&
          pl38.Contains("LivenessWatchdog.Tick(followers,world.MainPlayer)") && pl38.Contains("YieldController.Tick(followers,world.MainPlayer") &&
          pl38.Contains("FollowerOwnership.ResetRaid();") && pl38.Contains("PitTrailDriver.ResetRaid();") &&
          pl38.Contains("\"11 PIT 隊友核心\", global::BotTraversal.CoreV2.Host.PitFollowerCore.None"),
        "RC172b: the legacy update only for its followers, the black box for Core v2's, the driver before the agents, the watchdog and the yield on the full list; F12 11 defaults to None");
    string ah38 = Read("CoreV2", "Agent", "AgentHost.cs");
    // RC172b2 migration: the links are bound by PitTrailDriver.LinksBound and the trail is asked with the step's kind
    // (was: "... PitTrailDriver.Holds(bot)) return 0;" and "PitTrailDriver.Reissue(Bot)) return true;")
    // RC173 migration: a general bot's own moves are the third binding (was: "...PitTrailDriver.LinksBound(bot)) return 0;")
    Check(ah38.Contains("if (!TestBotTargets.Holds(bot) && !global::BotTraversal.CoreV2.Follow.PitTrailDriver.LinksBound(bot))") && ah38.Contains("if (!GeneralBots.Holds(bot)) return 0;   // RC173") &&
          ah38.Contains("global::BotTraversal.CoreV2.Follow.PitTrailDriver.AddFollowers(Roster);") &&
          ah38.IndexOf("if (TestBotTargets.Reissue(Bot)) return true;") < ah38.IndexOf("if (global::BotTraversal.CoreV2.Follow.PitTrailDriver.Reissue(Bot, Planned)) return true;") &&
          ah38.IndexOf("PitTrailDriver.Reissue(Bot, Planned)) return true;") < ah38.IndexOf("if (!destination.HasValue) return false;"),
        "RC172b: Core v2's PIT followers get agents, see the links only inside a BT chase route, and ask the trail after a crossing");
    string gd38 = Read("CoreV2", "TestTools", "TestBotMotionGuard.cs");
    string rf38 = Method(gd38, "internal static bool Refuses(BotOwner bot)");
    Check(rf38.IndexOf("PitTrailDriver.Tracks(bot)") >= 0 && rf38.IndexOf("PitTrailDriver.Tracks(bot)") < rf38.IndexOf("TestBotRoster.IsTest(bot)") &&
          rf38.Contains("if (!global::BotTraversal.CoreV2.Follow.PitTrailDriver.Guards(bot)) return false;") &&
          Method(gd38, "private static bool PathControllerPrefix(BotPathController __instance)").Contains("LegacyOriginalPITFollowBridge.IsOriginalPITFollowCall()") &&
          gd38.Contains("typeof(BotPathController), \"GoToByWay\""),
        "RC172b: PIT's follow paths (GoToPoint, its BotPathController way) and stops are refused only while BT's route or the agent holds a Core v2 follower");
    string pd38 = Read("CoreV2", "Follow", "PitTrailDriver.cs");
    // RC172b2 migration: the guard lets a fight replace a route the agent only watches; a hold ends only a trail step's agent
    // (a PIT command's own crossing goes on); the staging route is issued while bound (r.Issuing); a release hands the mover
    // back now or once the agent is idle; the stop moved to ApplyHandBack (was: Guards "... || AgentHost.IsBusy(bot)",
    // "if (busy) AgentHost.EndFor(...)", "string error = Issue(bot, order.Target, 0, out string status);",
    // "Release(r, order.Reason ?? \"leader\", now)" and Release(Run r, string why, float now) with "r.Bot.Mover?.Stop();")
    Check(Method(pd38, "internal static bool Guards(BotOwner bot)").Contains("Holds(bot) || MotionDriver.IsLeased(bot) || (AgentHost.IsBusy(bot) && !AgentHost.TracksOwnPath(bot))") &&
          Method(pd38, "private static void TickRun(Run r, Player leader, float now)").Contains("if (busy && AgentHost.OnTrailStep(bot)) AgentHost.EndFor(bot, \"pitHold:\" + hold);") &&
          Method(pd38, "private static void TickRun(Run r, Player leader, float now)").IndexOf("PitFollowerPolicy.EndsRoute(hold)") <
          Method(pd38, "private static void TickRun(Run r, Player leader, float now)").IndexOf("Decide(r, leader, now, false);") &&
          Method(pd38, "private static bool Decide(Run r, Player leader, float now, bool fromAgent)").Contains("try { error = Issue(bot, order.Target, 0, out status); }") &&
          Method(pd38, "private static bool Decide(Run r, Player leader, float now, bool fromAgent)").Contains("if (!chase) { Release(r, order.Reason ?? \"leader\", now, fromAgent); return false; }") &&
          Method(pd38, "private static void ApplyHandBack(Run r, string why, float now)").Contains("bot.Mover?.Stop();") &&
          pd38.Contains("FollowerOwnership.HandBack(bot, \"legacyWork\", legacy)"),
        "RC172b: a hold ends BT's route before any decision (the agent finishes a corridor); a step is staged on the plain NavMesh; only a chase sees the links; otherwise PIT follows; legacy work hands the follower back");
    string lw38 = Read("CoreV2", "Arbitration", "LivenessWatchdog.cs");
    Check(lw38.Contains("v2 ? PitTrailDriver.LivenessKick(bot, step.Reason) : Runtime.LivenessKick(bot, step.Reason)") &&
          lw38.Contains("v2 ? PitTrailDriver.LivenessTeleport(bot, step.Reason) : Runtime.LivenessTeleport(bot, step.Reason)") &&
          lw38.Contains("(v2 ? PitTrailDriver.LivenessExemption(bot, out why) : Runtime.LivenessExemption(bot, out why))") &&
          Method(pd38, "internal static string LivenessKick(BotOwner bot, string reason)").Contains("AgentHost.EndFor(bot, \"livenessKick\");"),
        "RC172b: the eight-second guarantee's stage 1 for a Core v2 follower ends the agent and gives back BT's route; stage 2 teleports it near the player");
    Check(Read("CoreV2", "Follow", "MovingLeaderFollow.cs").Contains("eligible && (v2 ? PitTrailDriver.WorkAhead(bot) : Runtime.IsCapabilityTraversalWorkAhead(bot))") &&
          Method(pd38, "internal static bool WorkAhead(BotOwner bot)").Contains("Holds(bot) || TrailHost.HasOwed(bot)"),
        "RC172b: the moving-leader chase stays off an entry while a Core v2 follower owes a demonstration (RC161)");
    Check(Read("Core", "FollowerCapabilityFollowGaitHost.cs").Contains("if(BossPlayers.IsFollower(__instance.BotOwner))") &&
          Read("Core", "FollowerYieldBridge.cs").Contains("if (global::BotTraversal.CoreV2.Follow.PitTrailDriver.Guards(bot)) { why = \"coreV2Route\"; return false; }") &&
          Read("CoreV2", "Agent", "AgentCrowd.cs").Contains("Runtime.LegacyTraversalOccupies(staging, settle, Bot, LegacyOccupantMetres)") &&
          Read("CoreV2", "Agent", "AgentRecovery.cs").Contains("pre.IsFollower = Core.BossPlayers.IsPitFollower(Bot);"),
        "RC172b: the legacy Follow handoff is the legacy core's; no yield under a BT route; a legacy crossing occupies the entry in a mixed raid; Core v2's followers may be rescued by teleport");
    // 38.4 one release identity
    var rm38 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172b2 migration: the release is RC172b2 now (was: V2-RC172b-SPT416 / 1.0.1+RC172b.SPT416)
    // RC172b3 migration: the release is RC172b3 now (was: V2-RC172b2-SPT416 / 1.0.1+RC172b2.SPT416)
    // RC172c migration: the release is RC172c now (was V2-RC172b3-SPT416 / 1.0.1+RC172b3.SPT416); RC172c2 migration: -> V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416
    // RC172c3 migration: V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416 -> V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416; RC172c4 migration: -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm38.Success && rm38.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416"),
        "RC172b: the release marker and the assembly version name RC172b");
    // 38.5 G2
    Check(!rt36.Contains("RC172b") && !rt36.Contains("PitTrailDriver") && !rt36.Contains("FollowerOwnership") && !rt36.Contains("IsPitFollower"),
        "RC172b: no feature logic in FollowerTraversalTestRuntime");

    // 39. RC172b2 (raid 20261117-150620, All: 19 stuck windows and 15 teleports against 0 / 0 for the legacy raid before it;
    // the player's request: the teammates follow over a crossing in a fight too). The chase was issued before its hold, its
    // own route counted as a leak and turned every link off; the agents stopped with the links; the mover kept BT's old
    // staging target after a crossing (back into the van, snap-back, teleport); a trail step's mover stopped short of its
    // staging point and Tracking waited out 11 s; a fight held BT off.
    // 39.1 hand-back after BT's route (pure)
    Check(PitFollowerPolicy.AfterRoute("livenessTeleport", 20f) == HandBackMode.None && PitFollowerPolicy.AfterRoute("teleport:grace", 20f) == HandBackMode.None &&
          PitFollowerPolicy.AfterRoute("dead", 20f) == HandBackMode.None &&
          PitFollowerPolicy.AfterRoute("hold:medical", 20f) == HandBackMode.Stop && PitFollowerPolicy.AfterRoute("nearLeader", 20f) == HandBackMode.Stop &&
          PitFollowerPolicy.AfterRoute("ownerChanged", 20f) == HandBackMode.Stop && PitFollowerPolicy.AfterRoute("off", 20f) == HandBackMode.Stop &&
          PitFollowerPolicy.AfterRoute("notOwned", 20f) == HandBackMode.Stop && PitFollowerPolicy.AfterRoute("ownerConflict", 20f) == HandBackMode.Stop,
        "RC172b2: a teleport or death leaves the mover alone; a hold, the player close by or Core v2 giving the bot up stops it");
    Check(PitFollowerPolicy.AfterRoute("rejoin", 10f) == HandBackMode.Route && PitFollowerPolicy.AfterRoute("agentIdle", 4.01f) == HandBackMode.Route &&
          PitFollowerPolicy.AfterRoute("rejoin", 4f) == HandBackMode.Stop && PitFollowerPolicy.AfterRoute("leak", 30f) == HandBackMode.Route &&
          PitFollowerPolicy.AfterRoute("chaseDone", float.NaN) == HandBackMode.Stop && PitFollowerPolicy.AfterRoute("chaseDone", float.PositiveInfinity) == HandBackMode.Stop &&
          PitFollowerPolicy.AfterRoute("rejoin", 10f, true) == HandBackMode.Stop && PitFollowerPolicy.AfterRoute(null, 10f) == HandBackMode.Route,
        "RC172b2: after a crossing or a route the mover gets a fresh plain route toward the player (more than 4 m away); in a fight it is stopped (the fight moves it)");
    var pbe39 = TrailPolicy.PointBeforeEnd(new List<V3> { new V3(0, 0, 0), new V3(10, 0, 0) }, 2.5f);
    var pbe39b = TrailPolicy.PointBeforeEnd(new List<V3> { new V3(0, 0, 0), new V3(1, 0, 0), new V3(1, 0, 3) }, 2.5f);
    var pbe39c = TrailPolicy.PointBeforeEnd(new List<V3> { new V3(0, 0, 0), new V3(1, 0, 0), new V3(1, 0, 1) }, 2.5f);
    var pbe39d = TrailPolicy.PointBeforeEnd(new List<V3> { new V3(0, 0, 0), new V3(1, 0, 0), new V3(1, 0, 2) }, 2.5f);
    Check(pbe39.HasValue && Math.Abs(pbe39.Value.X - 7.5f) < 1e-3f && Math.Abs(pbe39.Value.Z) < 1e-3f &&
          pbe39b.HasValue && Math.Abs(pbe39b.Value.X - 1f) < 1e-3f && Math.Abs(pbe39b.Value.Z - 0.5f) < 1e-3f &&
          pbe39c.HasValue && pbe39c.Value.X == 0f && pbe39c.Value.Z == 0f &&
          pbe39d.HasValue && Math.Abs(pbe39d.Value.X - 0.5f) < 1e-3f && Math.Abs(pbe39d.Value.Z) < 1e-3f &&
          !TrailPolicy.PointBeforeEnd(new List<V3>(), 2.5f).HasValue && TrailPolicy.PointBeforeEnd(new List<V3> { new V3(3, 0, 4) }, 2.5f)!.Value.X == 3f,
        "RC172b2: the hand-back target is 2.5 m before the end of the plain path (along its corners; the start when it is shorter)");
    Check(TrailPolicy.NearLeader(4.9f, 0f) && !TrailPolicy.NearLeader(5.1f, 0f) && !TrailPolicy.NearLeader(3f, 2f) && !TrailPolicy.NearLeader(float.NaN, 0f),
        "RC172b2: near the player is the trail's stop distance (5 m, 1.75 m height)");
    // 39.2 a partial plain path with nothing owed is a chase (pure)
    Check(TrailPolicy.Decide(new TrailInput { PlainKnown = true, PlainComplete = false, LeaderPlanar = 20f }).Reason == "plainPartial" &&
          TrailPolicy.Decide(new TrailInput { PlainKnown = true, PlainComplete = false, LeaderPlanar = 20f }).Action == TrailAction.Chase &&
          TrailPolicy.Decide(new TrailInput { PlainKnown = true, PlainComplete = true, LeaderPlanar = 20f }).Action == TrailAction.FollowLeader &&
          TrailPolicy.Decide(new TrailInput { PlainKnown = false, PlainComplete = false, LeaderPlanar = 20f }).Action == TrailAction.FollowLeader &&
          TrailPolicy.Decide(new TrailInput { PlainKnown = true, PlainComplete = false, LeaderPlanar = 3f }).Action == TrailAction.StopNearLeader,
        "RC172b2: with nothing owed and no plain way to the player the links take the follower on (10 of 15 teleports); near the player it stops");
    // 39.3 a fight: no hold; its own moves may use the links (pure)
    var calm39 = new PitFollowerState { Alive = true };
    Check(!PitFollowerPolicy.OwnPathLinks(calm39) && PitFollowerPolicy.OwnPathLinks(new PitFollowerState { Alive = true, Enemy = true }) &&
          PitFollowerPolicy.OwnPathLinks(new PitFollowerState { Alive = true, UnderFire = true }) && PitFollowerPolicy.OwnPathLinks(new PitFollowerState { Alive = true, Command = 2 }) &&
          !PitFollowerPolicy.OwnPathLinks(new PitFollowerState { Alive = true, Enemy = true, Medical = true }) && !PitFollowerPolicy.OwnPathLinks(new PitFollowerState { Alive = false, Enemy = true }) &&
          PitFollowerPolicy.CombatReason(new PitFollowerState { Alive = false, Enemy = true }) == null &&
          !PitFollowerPolicy.EndsRoute(PitFollowerPolicy.HoldReason(new PitFollowerState { Alive = true, Enemy = true, UnderFire = true, Grenade = true, SurvivalThreat = true }, false)),
        "RC172b2: a fight never ends BT's route; in a fight or under a PIT command the follower's own moves may plan over the links (not while healing)");
    // 39.4 a trail step's mover that stopped short of the staging point (pure)
    Check(WalkPolicy.StoppedShort(true, 0.8f, 3f) && WalkPolicy.StoppedShort(true, 0.75f, 4f) && !WalkPolicy.StoppedShort(false, 5f, 1f) &&
          !WalkPolicy.StoppedShort(true, 0.5f, 1f) && !WalkPolicy.StoppedShort(true, 2f, 4.1f) && !WalkPolicy.StoppedShort(true, 2f, float.PositiveInfinity) &&
          !WalkPolicy.StoppedShort(true, 2f, float.NaN),
        "RC172b2: only a planned step, still for 0.75 s, within 4 m on the same floor");
    AgentStateMachine.Decision Track39(bool stoppedShort, bool crossingDenied, bool entryDenied) => AgentStateMachine.Decide(new AgentStateMachine.Input
    {
        State = AgentState.Tracking, Now = 3f, StateEnteredAt = 2f, EdgeClass = EdgeClass.Walk, LearnedDuration = 1f, CorridorLength = 3f,
        DistanceAtStateEntry = 3f, DistanceToStaging = 2f, TakeoverRadius = 1f, HasCrossing = true, PathStillContainsCrossing = true,
        MoverStoppedShort = stoppedShort, CrossingDenied = crossingDenied, EntryDenied = entryDenied
    });
    Check(Track39(true, false, false).Next == AgentState.Approach && Track39(true, false, false).Reason == "moverStoppedShort" &&
          Track39(true, true, false).Next == AgentState.Queue && Track39(true, false, true).Next == AgentState.Queue &&
          Track39(false, false, false).Next == AgentState.Tracking,
        "RC172b2: Tracking walks a stalled trail step to its staging point (Approach), or waits in line when the crossing is taken");
    // 39.5 F12 change in the raid (pure)
    Check(BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.MaySwitch(true, false, true, true) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.MaySwitch(true, true, false, false) &&
          BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.MaySwitch(false, true, false, false) && !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.MaySwitch(false, false, true, false) &&
          !BotTraversal.CoreV2.Host.FollowerOwnershipPolicy.MaySwitch(false, false, false, true),
        "RC172b2: a follower changes core in the raid only with nothing in flight (no legacy work to Core v2; no agent work or BT route back)");
    // 39.6 pins: the links bound to the route being issued, a follower's leak bound to that follower
    string pd39 = Read("CoreV2", "Follow", "PitTrailDriver.cs");
    string dc39 = Method(pd39, "private static bool Decide(Run r, Player leader, float now, bool fromAgent)");
    Check(dc39.IndexOf("r.Issuing = true;") >= 0 && dc39.IndexOf("r.Issuing = true;", dc39.IndexOf("case TrailOrderKind.Leader:")) < dc39.IndexOf("areas = AgentHost.VisibleAreas(bot, false);") &&
          dc39.IndexOf("areas = AgentHost.VisibleAreas(bot, false);") < dc39.IndexOf("error = Issue(bot, order.Target, areas, out status);") &&
          dc39.IndexOf("finally { r.Issuing = false; }", dc39.IndexOf("error = Issue(bot, order.Target, areas, out status);")) > 0 &&
          dc39.IndexOf("error = Issue(bot, order.Target, areas, out status);") < dc39.IndexOf("Hold(r, \"chase\", order.Target, now);") &&
          // RC172b3 migration: no "chase:linksCooling" - a leak never takes a follower's links away (was: the LinksCoolUntil release)
          !dc39.Contains("LinksCoolUntil") && dc39.Contains("// RC172b3: no \"chase:linksCooling\" - a leak never takes the links away") &&
          dc39.Contains("string.Equals(order.Reason, \"plainPartial\", StringComparison.Ordinal)"),
        "RC172b2: a chase is bound to the follower before its GoToPoint (the leak check runs inside it), never while its links cool");
    // RC172b3 migration: LinksBound / OwnPathAreas no longer read a leak cooldown (was: "if (now < r.LinksCoolUntil) return false;")
    Check(!Method(pd39, "internal static bool LinksBound(BotOwner bot)").Contains("LinksCoolUntil") &&
          Method(pd39, "internal static bool LinksBound(BotOwner bot)").Contains("return r.Hold != null || r.Issuing || r.OwnLinks || now < r.OwnLinksUntil || AgentHost.IsBusy(bot);") &&
          Method(pd39, "private static void TickRun(Run r, Player leader, float now)").Contains("if (r.OwnLinks) r.OwnLinksUntil = now + OwnLinksGraceSeconds;") &&
          Method(pd39, "internal static int OwnPathAreas(BotOwner bot)").Contains("if (!r.OwnLinks || r.Hold != null || r.Issuing) return 0;") &&
          Method(pd39, "internal static bool Holds(BotOwner bot)").Contains("(r.Hold != null || r.Issuing)"),
        "RC172b2: the links are a follower's while its BT route is held or issued, or in its own fight moves; a leak cools them a minute");
    string ch39 = Read("CoreV2", "Host", "CoreV2Host.cs");
    string lk39 = Method(ch39, "private static void Leak(string source, BotOwner bot, int edgeId, object detail)");
    // RC172b3 migration: no limit and no cooldown - the follower is logged, put back on the nearest NavMesh and goes on
    // (was: "FollowerLeaks < FollowerLeakLimit", action "endFollowerRoute")
    Check(lk39.Contains("bool v2Follower = !testRun && bot != null && FollowerOwnership.IsV2(bot) &&") && !lk39.Contains("FollowerLeaks < FollowerLeakLimit") &&
          lk39.Contains("global::BotTraversal.CoreV2.Follow.PitTrailDriver.NoteLeak(bot, reason);") &&
          // RC173 migration: a general bot's leak returns too and is logged generalBotCooled (was: "if (v2Follower || pitFollower) return;",
          // "pitFollower ? \"followerLogged\" : \"disableAllLinksForRaid\"")
          lk39.IndexOf("if (v2Follower || pitFollower || general) return;") > 0 && lk39.IndexOf("if (v2Follower || pitFollower || general) return;") < lk39.IndexOf("PrivateLinkPublisher.DisableForRaid(reason);") &&
          lk39.Contains("v2Follower ? \"rescueAndContinue\" : pitFollower ? \"followerLogged\" : general ? \"generalBotCooled\" : \"disableAllLinksForRaid\"") && ch39.Contains("internal const int FollowerLeakLimit = 5;") &&
          Method(pd39, "internal static void NoteLeak(BotOwner bot, string reason)").Contains("if (r.Hold != null) Release(r, \"leak\", now, false, true);"),
        "RC172b2: a Core v2 follower's leak ends its route and cools its links; the raid's links stay on (5 per raid, then the RC166 rule)");
    // 39.7 pins: agents run with the links off; a fight suspends nothing
    string ah39 = Read("CoreV2", "Agent", "AgentHost.cs");
    string tk39 = Method(ah39, "internal static void Tick(float now)");
    Check(tk39.Contains("if (linksWereOn && !linksOn && Agents.Count > 0) { LinksOffResets++; ResetAll(\"linksOff\"); }") &&
          tk39.Contains("lastTickAt = linksOn ? now : -10f;") && tk39.IndexOf("if (!linksOn) TicksWithoutLinks++;") < tk39.IndexOf("TickAgents(now, true);") &&
          !tk39.Contains("if (!linksOn) return;") &&
          Method(ah39, "private SuspendReason SuspendNow()").Contains("if (Bot.IsDead) return SuspendReason.Dead;") && !Method(ah39, "private SuspendReason SuspendNow()").Contains("HaveEnemy") &&
          Method(Read("CoreV2", "Follow", "TrailHost.cs"), "private static bool Suspended(BotOwner bot)").Contains("try { return bot.IsDead; } catch { return false; }") &&
          Method(ah39, "internal static bool MayFollow(BotOwner bot, List<int> linkIds)").Contains("if (CrossedByAgent(bot, id, now)) continue;"),
        "RC172b2: a trail step runs with the links off (no NavMesh link needed); a fight suspends neither the agent nor the trail; the agent's own crossing is no leak at the hand-over");
    // 39.8 pins: the stalled trail step, the hand-back, the agent's resume
    Check(ah39.Contains("WalkPolicy.StoppedShort(Planned, now - trackingStillSince, input.DistanceToStaging);") &&
          // RC172b3 migration: a near trail step asks the line too, and is counted apart (was: "... input.MoverStoppedShort || (..." and
          // "if (stoppedShort) AgentHost.StoppedShortAdmissions++;")
          ah39.Contains("AdmitTracking(ref input, now, pastStaging || input.MoverStoppedShort || input.MoverNearStaging || (input.DistanceToStaging <= input.TakeoverRadius && !input.EntryLineBlocked));") &&
          Read("CoreV2", "Agent", "AgentTrail.cs").Contains("trackingStillSince = -1f;   // RC172b2") &&
          ah39.Contains("else if (stoppedShort) AgentHost.StoppedShortAdmissions++;"),
        "RC172b2: the stalled step asks the line for the crossing like a takeover, then the agent walks the bot to its staging point");
    string ab39 = Method(pd39, "private static void ApplyHandBack(Run r, string why, float now)");
    string hr39 = Method(pd39, "private static bool HandBackRoute(Run r, Player leader, out string status)");
    string rs39 = Method(pd39, "internal static bool Reissue(BotOwner bot, bool planned)");
    Check(ab39.Contains("PitFollowerPolicy.AfterRoute(why, planar, r.Combat != null)") && ab39.Contains("using (TestBotMotionGuard.Issue()) bot.Mover?.Stop();") &&
          hr39.Contains("using (NavQueryObserver.Scope(0))") && hr39.Contains("TrailPolicy.PointBeforeEnd(corners, PitFollowerPolicy.HandBackShortOfLeaderMetres)") &&
          hr39.Contains("HandBackPath.status != NavMeshPathStatus.PathComplete") && hr39.Contains("error = Issue(bot, target, 0, out status);") &&
          Method(pd39, "private static void Release(Run r, string why, float now, bool immediate = false, bool defer = false)").Contains("if (later) r.HandBackPending = why;") &&
          rs39.Contains("if (!planned && r.Hold == null && r.HandBackPending == null) return false;") &&
          rs39.IndexOf("Decide(r, leader, now, true)") < rs39.IndexOf("if (r.Hold != null) Release(r, \"rejoin\", now, true);") &&
          Method(pd39, "private static void TickRun(Run r, Player leader, float now)").Contains("if (r.HandBackPending != null && !busy && r.Hold == null) ApplyHandBack(r, r.HandBackPending, now);") &&
          ah39.Contains("if (global::BotTraversal.CoreV2.Follow.PitTrailDriver.Reissue(Bot, Planned)) return true;"),
        "RC172b2: BotMover never keeps BT's old target - the agent's resume and every release give a plain route 2.5 m short of the player, or a stop");
    Check(Method(pd39, "private static void TickRun(Run r, Player leader, float now)").Contains("TrailHost.NoteFailed(bot, r.Pending.Id, \"agentRefused\", false, now);") &&
          Method(pd39, "private static void TickRun(Run r, Player leader, float now)").Contains("r.OwnLinks = PitFollowerPolicy.OwnPathLinks(st);") &&
          Method(pd39, "private static void TickRun(Run r, Player leader, float now)").Contains("Runtime.WriteDiagnosticsV2Event(\"v2.pit.combat\", bot, new"),
        "RC172b2: a step the agent will not take is given up (not left owed); a fight is logged, not held");
    // 39.9 pins: the follower's own fight moves over the links
    string os39 = Read("CoreV2", "Follow", "PitOwnPathScope.cs");
    // RC173 migration: the same scope also opens for a general bot's own GoToPoint (was: "if (TestBotMotionGuard.Issuing || !PitTrailDriver.Any) return;"
    // and "int areas = PitTrailDriver.OwnPathAreas(__instance);")
    Check(os39.Contains("if (TestBotMotionGuard.Issuing) return;") && os39.Contains("int areas = PitTrailDriver.Any ? PitTrailDriver.OwnPathAreas(__instance) : 0;") &&
          os39.Contains("__state = NavQueryObserver.PushScope(areas);") && os39.Contains("if (__state) NavQueryObserver.PopScope();") &&
          os39.Contains("finalizer: new HarmonyMethod(typeof(PitOwnPathScope), nameof(Finalizer))") &&
          Read("CoreV2", "TestTools", "TestBotHostility.cs").Contains("global::BotTraversal.CoreV2.Follow.PitOwnPathScope.Install(harmony);") &&
          Read("CoreV2", "Topology", "NavQueryObserver.cs").Contains("internal static void PopScope() { if (scopeDepth > 0) scopeDepth--; }") &&
          Method(pd39, "internal static bool Guards(BotOwner bot)").Contains("!AgentHost.TracksOwnPath(bot)") &&
          Method(ah39, "internal static bool TracksOwnPath(BotOwner bot)").Contains("a.State == AgentState.Tracking && !a.Planned"),
        "RC172b2: in a fight its own GoToPoint plans over the links (the scope always closes); the agent watching that link does not freeze the fight");
    // 39.10 pins: the owner log and an F12 change in the raid
    string fo39 = Read("CoreV2", "Host", "FollowerOwnership.cs");
    Check(fo39.Contains("if (Runtime.DiagnosticsV2WriterActive && Unwritten.Count == 0) { Runtime.WriteDiagnosticsV2Event(\"v2.owner\", bot, payload); return; }") &&
          Method(fo39, "internal static void Tick(float now)").Contains("FollowerOwnershipPolicy.MaySwitch(want, legacyWork, busy, route)") &&
          Method(fo39, "internal static void Tick(float now)").Contains("if (!want) global::BotTraversal.CoreV2.Follow.PitTrailDriver.Drop(bot, \"ownerChanged\");") &&
          Method(fo39, "internal static void Tick(float now)").Contains("if (HandedBack.Contains(id)") &&
          Method(pd39, "internal static void Tick(List<BotOwner> followers, Player leader, float now)").Contains("FollowerOwnership.Tick(now);") &&
          Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs").Contains("pitFollowersCore = BotTraversalPlugin.PitFollowersCore?.Value.ToString(),") &&
          Read("BotTraversalPlugin.cs").Contains("RC172b2: a change applies during the raid, to each follower once nothing is in flight."),
        "RC172b2: the owner of every follower reaches the raid log; an F12 change applies in the raid (a handed-back follower stays legacy)");
    // 39.11 one release identity
    var rm39 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172b3 migration: the release is RC172b3 now (was: V2-RC172b2-SPT416 / 1.0.1+RC172b2.SPT416)
    // RC172c migration: the release is RC172c now (was V2-RC172b3-SPT416 / 1.0.1+RC172b3.SPT416); RC172c2 migration: -> V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416
    // RC172c3 migration: V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416 -> V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416; RC172c4 migration: -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm39.Success && rm39.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172b2: the release marker, the startup label and the assembly version name RC172b2");
    // 39.12 G2
    Check(!rt36.Contains("RC172b2") && !rt36.Contains("LinksBound") && !rt36.Contains("OwnPathAreas") && !rt36.Contains("NoteLeak") && !rt36.Contains("HandBackMode"),
        "RC172b2: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 40. RC172b3 (raid 20261117-202849, All): the followers walked a metre back into the van's entry on every chain
    // (both bots), climbs paused ~1 s before every Climb / DropDown and walked back for a run-up, a failed Climb cooled
    // its class 120 s (the box's next Climb refused, a DropDown staged on the box top, a teleport near the player), a
    // queued follower was sent 3-4 m back to a wait spot. The user: no cooldown may stop or break the mod; a problem is
    // logged, the follower is put back on the nearest NavMesh and goes on over the links.
    FailureLadder.Decision N40(FailureLadder.Input li) => FailureLadder.Next(li);
    string rt40 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    // 40.1 the van chain: learned lane points behind the body are dropped (pure)
    var van = new List<float[]>
    {
        new[] { -169.11f, 22.03f, -118.90f },                  // the chain's start = the body (inside the van)
        new[] { -169.26f, 21.78f, -117.57f }, new[] { -169.30f, 22.00f, -118.50f }, new[] { -169.40f, 22.03f, -119.50f },
        new[] { -170.50f, 22.00f, -120.80f }, new[] { -171.16f, 21.38f, -121.75f }
    };
    var kept40 = LanePolicy.SkipBehind(van, -169.11f, 22.03f, -118.90f, out int skipped40);
    bool noneBehind = true;
    for (int k = 1; k < kept40.Count; k++) if (kept40[k][2] > -118.90f + 0.05f) noneBehind = false;
    Check(skipped40 == 2 && kept40[0][2] == -118.90f && noneBehind && kept40[kept40.Count - 1][0] == -171.16f,
        "RC172b3: a chain starting inside the van drops the learned points behind the body (no walk back to -117.57)");
    var laneVan = LanePolicy.Create(kept40);
    var follower40 = new LaneFollower();
    follower40.Begin(laneVan, -169.11f, -118.90f);
    follower40.Target(0f, 1.0f, out float tx40, out float tz40);
    Check(!follower40.EntryPending && tz40 < -118.90f, "RC172b3: the walk's first target lies ahead of the body (z falls), not behind it");
    var outside = LanePolicy.SkipBehind(van, -169.11f, 21.35f, -118.90f, out int skippedOut);   // outside the van floor
    var before = LanePolicy.SkipBehind(new List<float[]> { new[] { -169.26f, 21.78f, -116.90f } }.Concat(van.Skip(1)).ToList(), -169.26f, 21.78f, -116.90f, out int skippedBefore);
    Check(skippedOut == 0 && ReferenceEquals(outside, van) && skippedBefore == 0,
        "RC172b3: a body on another level (outside the van) or before the lane's start keeps every point");
    // 40.2 the line: closer first; the first in line waits where it stands (pure)
    Check(PortalAdmissionPolicy.Ahead(2, 0.12f, 1, 1.16f) && !PortalAdmissionPolicy.Ahead(1, 1.16f, 2, 0.12f) &&
          PortalAdmissionPolicy.Ahead(1, 1.0f, 2, 1.5f) && !PortalAdmissionPolicy.Ahead(2, 1.5f, 1, 1.0f) &&
          PortalAdmissionPolicy.Ahead(1, float.NaN, 2, 0.1f) && !PortalAdmissionPolicy.Ahead(2, 0.1f, 1, float.NaN),
        "RC172b3: a bot 1 m closer to the staging point goes first; otherwise (or unknown) arrival order");
    var occ40 = new List<PortalAdmissionPolicy.Occupant>
    {
        new PortalAdmissionPolicy.Occupant { BotId = "ghost", Zone = PortalZone.Entry, Order = 1, DistanceToStaging = 1.16f },
        new PortalAdmissionPolicy.Occupant { BotId = "chris", Zone = PortalZone.Entry, Order = 2, DistanceToStaging = 0.12f }
    };
    Check(PortalAdmissionPolicy.QueueIndex(occ40, "chris") == 0 && PortalAdmissionPolicy.QueueIndex(occ40, "ghost") == 1,
        "RC172b3: raid 237.5 s - Chris at the staging point goes first, Ghost behind him (no 3.4 m walk back for Chris)");
    Check(WaitSpotPolicy.WaitInPlace(0, 1.16f, true) && WaitSpotPolicy.WaitInPlace(0, 2.5f, false) && !WaitSpotPolicy.WaitInPlace(0, 2.6f, false) &&
          WaitSpotPolicy.WaitInPlace(1, 1.5f, false) && !WaitSpotPolicy.WaitInPlace(1, 1.5f, true) && !WaitSpotPolicy.WaitInPlace(1, 0.5f, false) &&
          !WaitSpotPolicy.WaitInPlace(1, 3.6f, false) && WaitSpotPolicy.WaitInPlace(2, 4.4f, false) && !WaitSpotPolicy.WaitInPlace(0, float.NaN, false),
        "RC172b3: the first in line waits where it is (in a lane too); a later one when clear of the lanes and the staging point");
    // 40.3 a Walk failure inside the lane resumes forward (pure)
    FailureLadder.Input Lane40(BodySide side, FailureCause cause) => new FailureLadder.Input
    {
        Failure = new FailureReport { Class = FailureClass.Attempted, Cause = cause, Side = side }, EdgeClass = EdgeClass.Walk,
        BodyInLane = true, IsFollower = true, MayTeleport = false, EntryStillValid = true, HasAlternateTemplate = true,
        PathExistsWithoutEdge = true, HasRoomToRestage = true, SettleReachableOnNavMesh = true,
        CauseIsTransient = FailureLadder.ResumesInLane(EdgeClass.Walk, cause, true), Now = 0f, FinalDeadline = 8f
    };
    var l40 = Lane40(BodySide.EntrySide, FailureCause.ExecuteStalled);
    var m40 = Lane40(BodySide.Middle, FailureCause.ExecuteStalled);
    var x40 = Lane40(BodySide.ExitSide, FailureCause.ExecuteStalled);
    Check(N40(l40).Step == RecoveryStep.RetryTransient && N40(m40).Step == RecoveryStep.RetryTransient && N40(x40).Step == RecoveryStep.TreatAsPartial,
        "RC172b3: noProgress / postureLost inside the lane resume forward (entry side and middle); the exit side is done");
    l40.Previous = RecoveryStep.RetryTransient; l40.AlreadyRetried = true; l40.Now = 2f;
    var after40 = N40(l40);
    Check(after40.Final && after40.Step == RecoveryStep.Teleport && after40.SkippedBecause.Contains("AlternateTemplate:bodyInLane") &&
          after40.SkippedBecause.Contains("ReturnAndRouteAround:bodyInLane"),
        "RC172b3: a follower whose resume failed is never walked back out (no alternate's staging, no return): onto the NavMesh at the nearer end");
    var t40 = Lane40(BodySide.Middle, FailureCause.ExecuteStalled); t40.IsFollower = false; t40.MayTeleport = true; t40.Previous = RecoveryStep.RetryTransient; t40.AlreadyRetried = true;
    Check(N40(t40).Step == RecoveryStep.ReturnAndRouteAround, "RC172b3: a test bot keeps its RC169 return-and-route-around");
    var notIn40 = Lane40(BodySide.EntrySide, FailureCause.ExecuteStalled); notIn40.BodyInLane = false; notIn40.CauseIsTransient = false;
    Check(N40(notIn40).Step == RecoveryStep.AlternateTemplate, "RC172b3: a body still before the lane keeps the RC169 order");
    Check(FailureLadder.InLane(0.49f, 0.2f, 6.23f) && !FailureLadder.InLane(0.1f, 0.2f, 6f) && !FailureLadder.InLane(1f, 1.2f, 6f) &&
          !FailureLadder.InLane(6.5f, 0f, 6f) && !FailureLadder.InLane(float.NaN, 0f, 6f) &&
          FailureLadder.ResumesInLane(EdgeClass.Walk, FailureCause.ExecuteStalled, true) && !FailureLadder.ResumesInLane(EdgeClass.VaultClimb, FailureCause.ExecuteStalled, true) &&
          !FailureLadder.ResumesInLane(EdgeClass.Walk, FailureCause.FellShort, true) && !FailureLadder.ResumesInLane(EdgeClass.Walk, FailureCause.ExecuteStalled, false),
        "RC172b3: in the lane = past 0.3 m, within 1 m of its line, before its end; only Walk stalls / blocks / refusals resume");
    Check(PosturePolicy.MayRegate(0) && PosturePolicy.MayRegate(1) && !PosturePolicy.MayRegate(2),
        "RC172b3: a pose that rose inside the van is taken down again in place twice before it fails");
    // 40.4 near steps, stranded steps, the run-in point (pure)
    Check(WalkPolicy.PlannedNear(true, 3f) && WalkPolicy.PlannedNear(true, 1.08f) && !WalkPolicy.PlannedNear(false, 1f) &&
          !WalkPolicy.PlannedNear(true, 3.1f) && !WalkPolicy.PlannedNear(true, float.PositiveInfinity) && !WalkPolicy.PlannedNear(true, float.NaN),
        "RC172b3: a trail step within 3 m on the same floor is walked by the agent at once (no BT brake, no 0.75 s wait)");
    Check(WalkPolicy.Stranded(true, 1.5f, 1.9f, -2.16f) && !WalkPolicy.Stranded(true, 1.4f, 1.9f, -2.16f) && !WalkPolicy.Stranded(false, 5f, 1.9f, -2.16f) &&
          !WalkPolicy.Stranded(true, 5f, 1.9f, -1.0f) && !WalkPolicy.Stranded(true, 5f, 6.5f, -2.16f),
        "RC172b3: raid 359 s - a trail step's mover still 2 m below its staging point (another floor) for 1.5 s is stranded");
    AgentStateMachine.Decision Track40(bool near, bool stranded, bool denied) => AgentStateMachine.Decide(new AgentStateMachine.Input
    {
        State = AgentState.Tracking, Now = 3f, StateEnteredAt = 2f, EdgeClass = EdgeClass.VaultClimb, LearnedDuration = 1f, CorridorLength = 3f,
        DistanceAtStateEntry = 3f, DistanceToStaging = 2f, TakeoverRadius = 1f, HasCrossing = true, PathStillContainsCrossing = true,
        MoverNearStaging = near, MoverStranded = stranded, CrossingDenied = denied
    });
    Check(Track40(true, false, false).Next == AgentState.Approach && Track40(true, false, false).Reason == "plannedNear" &&
          Track40(true, false, true).Next == AgentState.Queue && Track40(false, true, false).Next == AgentState.Idle &&
          Track40(false, true, false).Reason == "stagingUnreachable" && Track40(false, false, false).Next == AgentState.Tracking,
        "RC172b3: Tracking walks a near trail step itself, lets a stranded one go at once");
    Check(VaultClimbPolicy.RunInPoint(new V3(-165.19f, 21.35f, -116.93f), new V3(-165.23f, 22.38f, -117.48f), new V3(-165.19f, 21.33f, -116.93f),
              new V3(-165.23f, 22.38f, -117.48f), out V3 runIn40) &&
          Math.Abs(Math.Sqrt((runIn40.X + 165.19f) * (runIn40.X + 165.19f) + (runIn40.Z + 116.93f) * (runIn40.Z + 116.93f)) - VaultClimbPolicy.LeadInMetres) < 0.01 &&
          runIn40.Z > -116.93f &&
          !VaultClimbPolicy.RunInPoint(new V3(-169.76f, 21.37f, -124.10f), new V3(-169.47f, 23.28f, -122.52f), new V3(-169.99f, 21.35f, -125.40f),
              new V3(-169.47f, 23.28f, -122.52f), out _),
        "RC172b3: car roof 340 s - a Climb staged at its raw start is approached 1.2 m before it; the box Climb (staged 1.3 m back) is unchanged");
    // 40.5 no cooldown for a follower; the rescue (pure)
    Check(!TrailPolicy.FailureCoolsClass(3, true) && TrailPolicy.FailureCoolsClass(3, false) && !TrailPolicy.FailureCoolsClass(TrailEdges.EpisodeIdBase + 1, false) &&
          TrailPolicy.StagingUnreachable(true, true, false) && !TrailPolicy.StagingUnreachable(true, true, true) &&
          !TrailPolicy.StagingUnreachable(false, true, false) && !TrailPolicy.StagingUnreachable(true, false, false),
        "RC172b3: a PIT follower's failure never cools a class; a step is unreachable only when both ends are on the NavMesh and unjoined");
    Check(PitFollowerPolicy.Rescue(true, 0.2f, 0.1f) == PitFollowerPolicy.RescueOnNavMesh && PitFollowerPolicy.Rescue(true, 1.2f, 0.1f) == PitFollowerPolicy.RescueTeleport &&
          PitFollowerPolicy.Rescue(true, 0.2f, 1.5f) == PitFollowerPolicy.RescueTeleport && PitFollowerPolicy.Rescue(false, 0f, 0f) == PitFollowerPolicy.RescueNoNavMesh &&
          PitFollowerPolicy.Rescue(true, float.NaN, 0f) == PitFollowerPolicy.RescueNoNavMesh,
        "RC172b3: after a leak a body off the plain NavMesh goes to its nearest point; a body on it stays");
    // 40.6 pins
    string pd40 = Read("CoreV2", "Follow", "PitTrailDriver.cs");
    Check(!pd40.Contains("r.LinksCoolUntil") && !pd40.Contains("float LinksCoolUntil") && !pd40.Contains("LeakCoolSeconds = 60f") &&
          Method(pd40, "internal static void NoteLeak(BotOwner bot, string reason)").Contains("r.RescuePending = reason ?? \"leak\";") &&
          Method(pd40, "internal static void NoteLeak(BotOwner bot, string reason)").Contains("action = \"rescueAndContinue\", coolSeconds = 0") &&
          Method(pd40, "private static void TickRun(Run r, Player leader, float now)").Contains("if (r.RescuePending != null && !AgentHost.HoldsBody(bot)) Rescue(r, now);") &&
          Method(pd40, "private static void Rescue(Run r, float now)").Contains("NavMesh.SamplePosition(from, out NavMeshHit hit, PitFollowerPolicy.RescueSearchMetres, PlainAreas)") &&
          Method(pd40, "internal static string LivenessTeleport(BotOwner bot, string reason)").Contains("return \"teleportedNearestNavMesh\";"),
        "RC172b3: a leak sets no cooldown; the follower is put back on the nearest NavMesh once the agent lets go; the watchdog prefers it too");
    string ch40 = Read("CoreV2", "Host", "CoreV2Host.cs");
    string lk40 = Method(ch40, "private static void Leak(string source, BotOwner bot, int edgeId, object detail)");
    Check(lk40.Contains("global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tracks(bot);   // RC172b2; RC172b3: no limit") &&
          lk40.Contains("bool pitFollower = !testRun && !v2Follower && bot != null && BossPlayers.IsPitFollower(bot);") &&
          lk40.IndexOf("if (v2Follower || pitFollower) return;") < lk40.IndexOf("PrivateLinkPublisher.DisableForRaid(reason);"),
        "RC172b3: no follower's leak (Core v2 or legacy) turns the raid's links off, and there is no per-raid limit");
    string ah40 = Read("CoreV2", "Agent", "AgentHost.cs");
    string rc40 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    Check(ah40.Contains("if (TrailPolicy.FailureCoolsClass(EdgeId, Core.BossPlayers.IsPitFollower(Bot)) && CooldownUntil[CooldownSlot] < until)") &&
          rc40.Contains("TrailPolicy.FailureCoolsClass(EdgeId, Core.BossPlayers.IsPitFollower(Bot)) && CooldownUntil[CooldownSlot] < now + cooldown") &&
          !Regex.IsMatch(ah40 + rc40, @"FailureCoolsClass\(EdgeId\)"),
        "RC172b3: every class cooldown write skips a PIT follower");
    Check(rc40.Contains("if (ticket.Step == RecoveryStep.RetryTransient && BodyInLaneNow())") &&
          rc40.Contains("Transition(new AgentStateMachine.Decision { Next = AgentState.Execute, Reason = \"resumeInLane\" }, now, PlanarSpeed(Bot.GetPlayer));") &&
          rc40.Contains("pre.BodyInLane = BodyInLaneNow();") &&
          Read("CoreV2", "Agent", "WalkExecutor.cs").Contains("points = LanePolicy.SkipBehind(points, position.x, position.y, position.z, out int skipped);") &&
          Read("CoreV2", "Agent", "AgentPosture.cs").Contains("if (PosturePolicy.MayRegate(postureRegates))"),
        "RC172b3: the resume walks on from the body; every Walk lane starts at the body when it stands in it; a lost pose re-gates in place");
    string cr40 = Read("CoreV2", "Agent", "AgentCrowd.cs");
    // RC172c5 migration: never in the own run-in, and the admission line (was: "...IsInsideAnyPortalLane(p)))" and "PortalAdmission.RequestEntry(EdgeId, Id, ...")
    Check(cr40.Contains("if (WaitSpotPolicy.WaitInPlace(queueIndex, mine, queueIndex > 0 && WaitSpotPlanner.IsInsideAnyPortalLane(p), ownRunIn))") &&
          cr40.Contains("PortalAdmission.RequestEntry(Line, Id, now, ToStaging(), out queueIndex)") &&
          cr40.Contains("if (approachVia.HasValue && !approachEndsAtVia && Planar(p, approachVia.Value) <= AgentStateMachine.ApproachArriveMetres)") &&
          // RC173j migration: a Jump is approached at its run-up point too (was "edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : null;")
          ah40.Contains("Vector3? runIn = edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : edgeClass == EdgeClass.Jump ? JumpRunUpPoint() : null;") &&
          ah40.Contains("input.MoverNearStaging = !pastStaging && WalkPolicy.PlannedNear(Planned, input.DistanceToStaging);") &&
          ah40.Contains("WalkPolicy.Stranded(Planned, now - trackingStillSince, Planar(Bot.Position, staging), Bot.Position.y - staging.y);"),
        "RC172b3: the line and the near / stranded / run-in rules are wired into the agent");
    string th40 = Read("CoreV2", "Follow", "TrailHost.cs");
    Check(th40.Contains("if (edge != null && StagingUnreachable(body, PrivateLinkPublisher.U(edge.StagingIn)))") && th40.Contains("refused = \"stagingUnreachable\"; edge = null;"),
        "RC172b3: an owed step whose staging point the body cannot walk to is chased instead of issued");
    // 40.7 one release identity
    var rm40 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172c migration: the release is RC172c now (was V2-RC172b3-SPT416 / 1.0.1+RC172b3.SPT416); RC172c2 migration: -> V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416
    // RC172c3 migration: V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416 -> V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416; RC172c4 migration: -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm40.Success && rm40.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416") && Read("BotTraversalPlugin.cs").Contains("RC172b3: no cooldown for a Core v2 follower"),
        "RC172b3: the release marker, the startup label, the assembly version and the F12 11 note name RC172b3");
    // 40.8 G2
    Check(!rt40.Contains("RC172b3") && !rt40.Contains("SkipBehind") && !rt40.Contains("r.RescuePending") && !rt40.Contains("WaitSpotPolicy.WaitInPlace") &&
          !rt40.Contains("PlannedNear") && !rt40.Contains("VaultRunInPoint") && !rt40.Contains("FailureCoolsClass"),
        "RC172b3: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 41. RC172c Core v2's own learning store (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.5). With every follower on Core
    // v2 nobody legacy crossed a new demonstration, so it never reached nativeproven.json and was gone next raid. A
    // demonstration Core v2 crossed (temporary trail edge) is kept in Data/CoreV2/{map}.candidates.json in nativeproven
    // form, merged at import (same key / same place: proofs onto the legacy record; else an edge of its own through the
    // same importer) and published against the same minimum (legacy natives + Core v2 crossings).
    Dictionary<string, object> P41(double x, double y, double z) => new Dictionary<string, object> { ["x"] = x, ["y"] = y, ["z"] = z };
    Dictionary<string, object> Rec41(string key, string kind, bool vault)
    {
        var d = new Dictionary<string, object>
        {
            ["Kind"] = kind, ["ExperienceKey"] = key, ["RawStart"] = P41(-175.49, 21.33, -115.96), ["RawEnd"] = P41(-176.31, 22.53, -115.92),
            ["TraversalDuration"] = 1.4, ["RequiredPose"] = 1.0, ["ApproachSpeed"] = 3.2, ["ApproachMode"] = "Run", ["Disabled"] = false,
            ["ApproachDirection"] = P41(-1, 0, 0)
        };
        if (vault)
        {
            d["NativeVaultParameters"] = new Dictionary<string, object>
            {
                ["Strategy"] = "Climb", ["VaultingPoint"] = P41(-176.16, 22.54, -115.94), ["VaultingHeight"] = 1.216, ["VaultingLength"] = 0.4,
                ["BehindObstacleRatio"] = -1.0, ["AbsoluteForwardVelocity"] = 2.76, ["DemonstratedVaultingSpeed"] = 1.1
            };
            d["ObstacleFingerprint"] = new Dictionary<string, object> { ["Name"] = "SandBags_wall_01_COLLIDER", ["BoundsSize"] = P41(0.58, 1.24, 3.17) };
        }
        return d;
    }
    V3 en41 = new V3(-175.49f, 21.34f, -115.96f), ex41 = new V3(-177.70f, 22.54f, -115.89f);
    var crossing41 = new List<V3> { new V3(-175.6f, 21.4f, -115.95f), new V3(-176.2f, 22.4f, -115.93f), new V3(-177.0f, 22.5f, -115.9f) };
    var link41 = CandidateBook.LinkOf(Rec41("KEY-CLIMB-1", "Climb", true), en41, ex41, crossing41, 1f);
    Check(link41 != null && MiniJson.Bool(link41, "HasSettledStart") && MiniJson.Bool(link41, "HasSettledEnd") &&
          Math.Abs(MiniJson.Num(MiniJson.Obj(link41, "SettledStart"), "x") + 175.49) < 1e-3 && Math.Abs(MiniJson.Num(MiniJson.Obj(link41, "SettledEnd"), "y") - 22.54) < 1e-3 &&
          MiniJson.Num(link41, "NativeSuccessCount") == 0 && MiniJson.Bool(link41, "PlayerValidated") && !MiniJson.Bool(link41, "Disabled", true) &&
          MiniJson.Arr(link41, "CorridorSamples").Count == 3 && MiniJson.Str(link41, "ExperienceKey") == "KEY-CLIMB-1" &&
          MiniJson.Obj(link41, "NativeVaultParameters") != null && CandidateBook.LinkOf(null, en41, ex41, crossing41, 1f) == null,
        "RC172c: a crossed temporary edge is kept as one nativeproven link: the edge's settled ends, its breadcrumbs, no legacy proof, the record's own data");

    // 41.1 notes
    var b41 = new CandidateBook { Map = "Interchange" };
    string f0 = b41.Note(link41, EdgeClass.VaultClimb, en41, ex41, "failed", "R1");
    string c1 = b41.Note(link41, EdgeClass.VaultClimb, en41, ex41, "crossed", "R1");
    string c2 = b41.Note(link41, EdgeClass.VaultClimb, en41, ex41, "crossed", "R1");
    var other41 = CandidateBook.LinkOf(Rec41("KEY-CLIMB-2", "Climb", true), en41, ex41, crossing41, 1f);
    string c3 = b41.Note(other41, EdgeClass.VaultClimb, new V3(en41.X + 0.5f, en41.Y, en41.Z), new V3(ex41.X - 0.4f, ex41.Y, ex41.Z), "crossed", "R2");
    string f1 = b41.Note(link41, EdgeClass.VaultClimb, en41, ex41, "failed", "R2");
    Check(f0 == "ignored:notCrossedYet" && c1 == "created" && c2 == "counted" && c3 == "counted" && f1 == "counted" &&
          b41.Items.Count == 1 && b41.Items[0].Crossed == 3 && b41.Items[0].Failed == 1 && b41.Items[0].Release == "R2" && b41.Items[0].FirstRelease == "R1" && b41.Dirty,
        "RC172c: a failure before any crossing keeps nothing; the same key or the same place (1.5 m) counts on one candidate");
    var nokey41 = CandidateBook.LinkOf(Rec41(null, "Climb", true), new V3(0, 0, 0), new V3(1, 0, 0), crossing41, 1f);
    Check(b41.Note(null, EdgeClass.Walk, new V3(10, 0, 10), new V3(12, 0, 10), "crossed", "R1") == "ignored:noRecord" &&
          // RC172c2 migration: a record without a key is kept under its place key now (was "ignored:noKey"); a book of its own keeps b41 at one
          new CandidateBook().Note(nokey41, EdgeClass.VaultClimb, new V3(10, 0, 10), new V3(12, 0, 10), "crossed", "R1") == "created:placeKey" &&
          b41.Note(link41, EdgeClass.VaultClimb, en41, ex41, "stalled", "R1") == "ignored:outcome" &&
          b41.Note(link41, EdgeClass.VaultClimb, new V3(float.NaN, 0, 0), ex41, "crossed", "R1") == "ignored:noEnds" && b41.Items.Count == 1,
        "RC172c: no record, no key, an unknown outcome or no ends: nothing is kept");
    var cap41 = new CandidateBook();
    Dictionary<string, object> W41(int i) => CandidateBook.LinkOf(Rec41("K" + i, "WalkThrough", false), new V3(i * 10, 0, 0), new V3(i * 10 + 3, 0, 0), null, 1f);
    for (int i = 0; i < CandidateBook.MaxCandidates + 5; i++)
    {
        cap41.Note(W41(i), EdgeClass.Walk, new V3(i * 10, 0, 0), new V3(i * 10 + 3, 0, 0), "crossed", "R");
        if (i == 1) cap41.Note(W41(0), EdgeClass.Walk, new V3(0, 0, 0), new V3(3, 0, 0), "crossed", "R");   // K0 crossed twice
    }
    Check(cap41.Items.Count == CandidateBook.MaxCandidates && cap41.Find("K0") != null && cap41.Find("K0").Crossed == 2 &&
          cap41.Find("K1") == null && cap41.Find("K5") == null && cap41.Find("K6") != null && cap41.Find("K404") != null,
        "RC172c: the store keeps 400 candidates; the fewest crossings, then the oldest, go first");

    // 41.2 the file
    string json41 = b41.ToJson();
    var back41 = CandidateBook.Parse(json41, "Interchange");
    Check(json41.Contains("\"Links\": [") && json41.Contains("\"CoreV2\": {") && back41.Items.Count == 1 && back41.Items[0].Key == "KEY-CLIMB-1" &&
          back41.Items[0].Crossed == 3 && back41.Items[0].Failed == 1 && back41.Items[0].Class == EdgeClass.VaultClimb && back41.Seq == b41.Seq &&
          !back41.Items[0].Link.ContainsKey("CoreV2") && MiniJson.Obj(back41.Items[0].Link, "NativeVaultParameters") != null &&
          Math.Abs(back41.Items[0].Entry.X - en41.X) < 1e-3f && CandidateBook.Parse("", "x").Items.Count == 0 &&
          CandidateBook.Parse("{\"Links\":[{\"Kind\":\"Nope\",\"ExperienceKey\":\"a\"},{\"Kind\":\"Climb\"}]}", "x").Items.Count == 0,
        "RC172c: the store round-trips through its file (counts under CoreV2, the link as the importer reads it); broken entries are skipped");
    var sb41 = new System.Text.StringBuilder();
    CandidateBook.Write(sb41, new Dictionary<string, object> { ["s"] = "a\"b\\c\n", ["n"] = 1.5, ["b"] = true, ["z"] = null, ["l"] = new List<object> { 1.0, "x" } });
    var rt41 = MiniJson.Parse(sb41.ToString());
    Check(MiniJson.Str(rt41, "s") == "a\"b\\c\n" && MiniJson.Num(rt41, "n") == 1.5 && MiniJson.Bool(rt41, "b") && MiniJson.Arr(rt41, "l").Count == 2,
        "RC172c: the store's writer is read back by MiniJson (escapes, numbers, booleans, null, arrays)");

    // 41.3 merge at import and the publish gate
    string legacy41 = "{\"Links\":[{\"Kind\":\"Climb\",\"ExperienceKey\":\"KEY-CLIMB-1\",\"HasSettledStart\":true,\"HasSettledEnd\":true," +
        "\"SettledStart\":{\"x\":-175.49,\"y\":21.34,\"z\":-115.96},\"SettledEnd\":{\"x\":-177.70,\"y\":22.54,\"z\":-115.89}," +
        "\"RawStart\":{\"x\":-175.49,\"y\":21.33,\"z\":-115.96},\"RawEnd\":{\"x\":-176.31,\"y\":22.53,\"z\":-115.92},\"NativeSuccessCount\":1,\"TraversalDuration\":1.4," +
        "\"ApproachDirection\":{\"x\":-1,\"y\":0,\"z\":0},\"NativeVaultParameters\":{\"Strategy\":\"Climb\",\"VaultingHeight\":1.2,\"VaultingLength\":0.4}," +
        "\"ObstacleFingerprint\":{\"Name\":\"SandBags_wall_01_COLLIDER\",\"BoundsSize\":{\"x\":0.58,\"y\":1.24,\"z\":3.17}}}," +
        "{\"Kind\":\"WalkThrough\",\"ExperienceKey\":\"KEY-WALK-L\",\"HasSettledStart\":true,\"HasSettledEnd\":true,\"SettledStart\":{\"x\":50,\"y\":0,\"z\":50}," +
        "\"SettledEnd\":{\"x\":54,\"y\":0,\"z\":50},\"NativeSuccessCount\":2,\"TraversalDuration\":2}]}";
    ImportResult lr41 = LegacyLearningImporter.Import(legacy41);
    Check(PublishPolicy.Eligibility(lr41.Edges[0]) == "tooFewNativeSuccesses" && PublishPolicy.Eligibility(lr41.Edges[1]) == null && PublishPolicy.Proofs(lr41.Edges[0]) == 1,
        "RC172c: without Core v2 proofs the gate is the legacy one (a Climb with one native success is not published)");
    var store41 = new CandidateBook();
    store41.Note(link41, EdgeClass.VaultClimb, en41, ex41, "crossed", "R");                                 // same key as legacy #1
    var place41 = CandidateBook.LinkOf(Rec41("KEY-WALK-NEW", "WalkThrough", false), new V3(50.4f, 0, 50.2f), new V3(54.3f, 0, 49.8f), null, 1f);
    store41.Note(place41, EdgeClass.Walk, new V3(50.4f, 0, 50.2f), new V3(54.3f, 0, 49.8f), "crossed", "R");   // same place as legacy #2
    var vNew41 = Rec41("KEY-VAULT-NEW", "Climb", true);
    V3 vEn41 = new V3(-150f, 21f, -100f), vEx41 = new V3(-152.2f, 22.2f, -100f);
    var vLink41 = CandidateBook.LinkOf(vNew41, vEn41, vEx41, null, 1f);
    vLink41["RawStart"] = P41(-150, 21, -100); vLink41["RawEnd"] = P41(-150.8, 22.2, -100);
    store41.Note(vLink41, EdgeClass.VaultClimb, vEn41, vEx41, "crossed", "R");
    var wNew41 = CandidateBook.LinkOf(Rec41("KEY-WALK-LANE", "WalkThrough", false), new V3(80, 0, 80), new V3(84, 0, 80),
        new List<V3> { new V3(80.5f, 0, 80.6f), new V3(82f, 0, 81.2f), new V3(83.5f, 0, 80.6f) }, 0.5f);
    wNew41["RawStart"] = P41(80, 0, 80); wNew41["RawEnd"] = P41(84, 0, 80);
    store41.Note(wNew41, EdgeClass.Walk, new V3(80, 0, 80), new V3(84, 0, 80), "crossed", "R");
    var edges41 = new List<TraversalEdge>(lr41.Edges);
    int highest41 = edges41.Max(e => e.Id);
    CandidateBook.MergeResult m41 = store41.Merge(edges41);
    TraversalEdge newV41 = edges41.FirstOrDefault(e => e.Key == "KEY-VAULT-NEW"), newW41 = edges41.FirstOrDefault(e => e.Key == "KEY-WALK-LANE");
    Check(m41.Read == 4 && m41.MatchedKey == 1 && m41.MatchedPlace == 1 && m41.Imported == 2 && m41.Refused == 0 && edges41.Count == 4 &&
          lr41.Edges[0].CoreV2Proofs == 1 && lr41.Edges[1].CoreV2Proofs == 1 && !lr41.Edges[0].FromCandidate,
        "RC172c: a candidate of a legacy record (same key, or the same place) adds its crossings to that record; the others become edges");
    Check(PublishPolicy.Eligibility(lr41.Edges[0]) == null && PublishPolicy.Proofs(lr41.Edges[0]) == 2,
        "RC172c: one legacy native success + one Core v2 crossing publish a Climb (the same minimum of two)");
    Check(newV41 != null && newV41.FromCandidate && newV41.Id > highest41 && newV41.NativeSuccesses == 0 && newV41.CoreV2Proofs == 1 &&
          newV41.Class == EdgeClass.VaultClimb && newV41.Vault != null && newV41.Vault.Climb && Math.Abs(newV41.Vault.Height - 1.216f) < 1e-3f &&
          newV41.ObstacleName == "SandBags_wall_01_COLLIDER" && Math.Abs(newV41.Entry.X + 150f) < 1e-3f && Math.Abs(newV41.Exit.Y - 22.2f) < 1e-3f &&
          PublishPolicy.Eligibility(newV41) == "tooFewNativeSuccesses",
        "RC172c: a new Climb from the store comes through the importer with its native data; one Core v2 crossing is not yet enough");
    store41.Note(vLink41, EdgeClass.VaultClimb, vEn41, vEx41, "crossed", "R");
    var edges41b = new List<TraversalEdge>(LegacyLearningImporter.Import(legacy41).Edges);
    store41.Merge(edges41b);
    TraversalEdge newV41b = edges41b.First(e => e.Key == "KEY-VAULT-NEW");
    Check(newV41b.CoreV2Proofs == 2 && PublishPolicy.Eligibility(newV41b) == null,
        "RC172c: two Core v2 crossings (two followers, or two raids) publish the new Climb next raid without the legacy core");
    Check(newW41 != null && newW41.Class == EdgeClass.Walk && newW41.CoreV2Proofs == 1 && PublishPolicy.Eligibility(newW41) == null &&
          WalkLane.HasShape(newW41.Lane) && Math.Abs(newW41.Pose - 0.5f) < 1e-4f,
        "RC172c: a new Walk from the store keeps the walked lane and its pose (the learning audit and validator judge it like any record)");
    var empty41 = new List<TraversalEdge>();
    var only41 = new CandidateBook();
    only41.Note(vLink41, EdgeClass.VaultClimb, vEn41, vEx41, "crossed", "R");
    Check(only41.Merge(empty41).Imported == 1 && empty41[0].Id == 1 && new CandidateBook().Merge(new List<TraversalEdge>()).Read == 0 && new CandidateBook().Merge(null).Read == 0,
        "RC172c: with no nativeproven file the store alone is imported");
    var v2e41 = LegacyLearningImporter.Import(legacy41).Edges[0];
    v2e41.HasV2 = true; v2e41.V2 = new V2Outcomes { Attempts = 2, Crossed = 1 };
    Check(PublishPolicy.Proofs(v2e41) == 2 && PublishPolicy.Eligibility(v2e41) == null,
        "RC172c: Core v2's crossings of this release in its outcome ledger count as proofs too");
    var fail41 = new CandidateBook();
    fail41.Note(vLink41, EdgeClass.VaultClimb, vEn41, vEx41, "crossed", "R");
    for (int i = 0; i < 5; i++) fail41.Note(vLink41, EdgeClass.VaultClimb, vEn41, vEx41, i < 2 ? "crossed" : "failed", "R");
    var ef41 = new List<TraversalEdge>();
    fail41.Merge(ef41);
    Check(ef41[0].CoreV2Proofs == 3 && ef41[0].Failures == 3 && PublishPolicy.Eligibility(ef41[0]) == "failureRateTooHigh",
        "RC172c: Core v2's own failures of a stored demonstration count against it (the RC166 failure rate)");

    // 41.4 pins
    string ah41 = Read("CoreV2", "Agent", "AgentHost.cs");
    string no41 = Method(ah41, "private void NoteOutcome(string outcome)");
    Check(no41.IndexOf("if (forcedEpisode) { AgentHost.LedgerForcedSkipped++; return; }") >= 0 &&
          no41.IndexOf("if (forcedEpisode)") < no41.IndexOf("if (TrailEdges.IsTrail(edge.Id)) { TrailHost.NoteCandidate(Bot, edge, outcome); return; }"),
        "RC172c: a crossing of a temporary trail edge goes to the learning store; a test-forced failure never does");
    string th41 = Read("CoreV2", "Follow", "TrailHost.cs");
    Check(th41.Contains("Sources[e.Id] = CandidateBook.LinkOf(record as Dictionary<string, object>, e.Entry, e.Exit, new List<V3>(Scratch), e.Crouch ? e.RequiredPose : e.Pose);") &&
          th41.Contains("Temporary.Clear(); Refused.Clear(); Sources.Clear();") &&
          Method(th41, "internal static void NoteCandidate(BotOwner bot, TraversalEdge edge, string outcome)").Contains("TrailEdges.IsLane(edge.Id)"),
        "RC172c: each temporary edge keeps its record for the store; a lane back to the NavMesh is never kept");
    string hh41 = Read("CoreV2", "Host", "CoreV2Host.cs");
    Check(hh41.IndexOf("CandidateStore.Merge(mapId, edges);") > 0 && hh41.IndexOf("CandidateStore.Merge(mapId, edges);") < hh41.IndexOf("LinkIdStore.Apply(mapId, edges);") &&
          hh41.IndexOf("LinkIdStore.Apply(mapId, edges);") < hh41.IndexOf("ApplyHygiene(mapId);   // RC170e") &&
          hh41.Contains("if (!found && candidates.Items.Count == 0)") && hh41.Contains("CandidateStore.Flush(\"shutdown:\" + reason);") && hh41.Contains("CandidateStore.Tick(now);"),
        "RC172c: the store is merged before the link numbers and the hygiene, flushed every 30 s and when the raid ends");
    string cs41 = Read("CoreV2", "Host", "CandidateStore.cs");
    Check(cs41.Contains("internal const string Folder = \"CoreV2\";") && cs41.Contains("internal const string Suffix = \".candidates.json\";") &&
          // RC173z1 migration: the atomic write moved to StoreWriter (section 74) (was: cs41.Contains("File.Replace(tmp, path, null);"))
          !cs41.Contains("\"Learning\"") && cs41.Contains("StoreWriter.Write(PathFor(map), json, why,") && Read("CoreV2", "Host", "StoreWriter.cs").Contains("File.Replace(tmp, job.Path, null);") &&
          !Read("CoreV2", "Knowledge", "CandidateBook.cs").Contains("System.IO"),
        "RC172c: the store is written atomically under Data/CoreV2 (Data/Learning stays read only); the rules do no I/O");
    Check(Read("CoreV2", "Knowledge", "TraversalGraph.cs").Contains("int proofs = Proofs(e);") && Read("CoreV2", "Knowledge", "TraversalGraph.cs").Contains("internal static ImportResult ImportRoot(object root)"),
        "RC172c: one importer and one publish gate for the legacy file and the store");
    Check(!Read("CoreV2", "Host", "FollowerOwnership.cs").Contains("RC172c not done") && Read("BotTraversalPlugin.cs").Contains("RC172c: a new demonstration Core v2 crosses is kept"),
        "RC172c: F12 11 and the owner log no longer say the demonstrations are lost");
    var rm41 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172c2 migration: the release is RC172c2 now (was V2-RC172c-SPT416 / 1.0.1+RC172c.SPT416)
    // RC172c3 migration: V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416 -> V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416; RC172c4 migration: -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm41.Success && rm41.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172c: the release marker, the startup label and the assembly version name RC172c");
    string rt41f = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt41f.Contains("RC172c") && !rt41f.Contains("CandidateBook") && !rt41f.Contains("CandidateStore") && !rt41f.Contains("CoreV2Proofs"),
        "RC172c: no feature logic in FollowerTraversalTestRuntime");

    // 42. RC172c2 (raids 20261117-231236 / 232034, Interchange): the box Climbs ended with the body 47 - 92 degrees off the
    // travel line (no look while EFT's ClimbUp owned the body) and the next Climb of the chain turned in place back
    // (facing trace 82 - 155 degrees); the car roof Climb's waiting bot stood at the obstacle, walked 1.3 m back to the
    // staging point facing away and turned 179 degrees; a Vault with both ends on the NavMesh crossed 4 times was never
    // kept ("ignored:noKey": a legacy record without an ExperienceKey).
    // 42.1 the approach faces the link
    // the car roof: body at the obstacle (-170.39, -123.9), staging (-169.99, -125.4), settle (-169.47, -122.52)
    float rx42 = -169.99f - -170.39f, rz42 = -125.4f - -123.9f, lx42 = -169.47f - -169.99f, lz42 = -122.52f - -125.4f;
    Check(FacingPolicy.ApproachFacesLink(rx42, rz42, lx42, lz42, 1.59f) && !FacingPolicy.ApproachFacesLink(rx42, rz42, lx42, lz42, 3.0f),
        "RC172c2: a short step back to the staging point faces the link (the car roof: 1.6 m back, 165 degrees behind); a long one walks facing its way");
    Check(!FacingPolicy.ApproachFacesLink(lx42, lz42, lx42, lz42, 2.0f) && !FacingPolicy.ApproachFacesLink(lz42, -lx42, lx42, lz42, 1.5f) &&
          !FacingPolicy.ApproachFacesLink(-0.3f * lx42 + lz42, -0.3f * lz42 - lx42, lx42, lz42, 1.5f),
        "RC172c2: an approach along the link, across it or less than 110 degrees behind it walks facing its way");
    Check(FacingPolicy.ApproachFacesLink(lz42, -lx42, lx42, lz42, 0.8f) && FacingPolicy.ApproachFacesLink(-lx42, -lz42, lx42, lz42, 0.3f) &&
          !FacingPolicy.ApproachFacesLink(lz42, -lx42, lx42, lz42, 0.81f),
        "RC172c2: the last 0.8 m of any approach faces the link (the run-in starts lined up, not with a snap turn)");
    Check(!FacingPolicy.ApproachFacesLink(float.NaN, 0f, 1f, 0f, 1f) && !FacingPolicy.ApproachFacesLink(-1f, 0f, 1f, 0f, float.NaN) &&
          !FacingPolicy.ApproachFacesLink(-1f, 0f, 0f, 0f, 1f) && !FacingPolicy.ApproachFacesLink(0f, 0f, 1f, 0f, 1.5f),
        "RC172c2: no link direction, no way or a value that is not a number: the approach walks facing its way");
    // 42.2 the look while the engine owns the body
    Check(FacingPolicy.HoldsTravelLook(true, false) && FacingPolicy.HoldsTravelLook(false, true) && !FacingPolicy.HoldsTravelLook(false, false),
        "RC172c2: a Vault / Climb action and a Jump's flight keep the look on the travel direction; a Walk waiting at its crouch gate does not");
    Check(!FacingPolicy.StillTurnsBody(true, true) && FacingPolicy.StillTurnsBody(true, false) && !FacingPolicy.StillTurnsBody(false, false),
        "RC172c2: the body is turned only once EFT's action no longer owns it (the landing), never a Jump in the air");
    Check(FacingPolicy.SettleKeepsTravel(0.35f) && FacingPolicy.SettleKeepsTravel(1.0f) && !FacingPolicy.SettleKeepsTravel(1.01f) && FacingPolicy.SettleKeepsTravel(float.NaN),
        "RC172c2: settling within 1 m of the settle point faces the travel direction (the way to the point flips about)");
    // a simulated landing: the body 77 degrees off the travel line when ClimbUp ends, loose turns at 20 - 144 fps
    foreach (float fps42 in new[] { 20f, 30f, 60f, 144f })
    {
        float err42 = 77f, wrong42 = 0f, t42 = 0f;
        while (t42 < 0.7f)
        {
            float dt42 = 1f / fps42;
            t42 += dt42;
            wrong42 = Math.Abs(err42) > FacingPolicy.LooseErrorDegrees ? wrong42 + dt42 : 0f;
            if (FacingPolicy.StillTurnsBody(true, false) && FacingPolicy.Direct(false, Math.Abs(err42), wrong42))
                err42 -= FacingPolicy.Step(err42, FacingPolicy.TurnRateDegrees * dt42);
        }
        Check(Math.Abs(err42) <= FacingPolicy.LooseErrorDegrees,
            "RC172c2: a landing 77 degrees off is turned back within 0.7 s at " + fps42 + " fps (the next Climb of the chain starts lined up)");
    }
    // 42.3 a record without a key is kept by its place
    V3 en42 = new V3(-192.4f, 23.55f, 109.69f), ex42 = new V3(-194.38f, 21.33f, 109.78f);
    var noKey42 = CandidateBook.LinkOf(Rec41(null, "Vault", true), en42, ex42, crossing41, 1f);
    var b42 = new CandidateBook { Map = "Interchange" };
    string n42a = b42.Note(noKey42, EdgeClass.VaultClimb, en42, ex42, "crossed", "R1");
    string n42b = b42.Note(noKey42, EdgeClass.VaultClimb, new V3(-192.38f, 23.49f, 110.03f), new V3(-194.42f, 21.33f, 110.05f), "crossed", "R1");
    string key42 = b42.Items.Count == 1 ? b42.Items[0].Key : null;
    Check(n42a == "created:placeKey" && n42b == "counted" && b42.Items.Count == 1 && b42.Items[0].Crossed == 2 &&
          key42 == CandidateBook.PlaceKey("Vault", en42, ex42) && key42 == "v2place:Vault:-1924,235,1097>-1944,213,1098" &&
          MiniJson.Str(b42.Items[0].Link, "ExperienceKey") == key42 && MiniJson.Str(noKey42, "ExperienceKey") == null,
        "RC172c2: a crossed record without a key is kept under a key of its place (the g5 Vault: 4 crossings, \"ignored:noKey\" each time); the next crossing counts on it; the record itself is not changed");
    var p42 = CandidateBook.Parse(b42.ToJson(), "Interchange");
    var edges42 = new List<TraversalEdge>();
    var m42 = p42.Merge(edges42);
    TraversalEdge v42 = edges42.FirstOrDefault(e => e.Key == key42);
    Check(p42.Items.Count == 1 && p42.Items[0].Key == key42 && p42.Items[0].Crossed == 2 && m42.Imported == 1 && v42 != null &&
          v42.FromCandidate && v42.CoreV2Proofs == 2 && v42.Class == EdgeClass.VaultClimb && PublishPolicy.Eligibility(v42) == null,
        "RC172c2: the place-keyed candidate survives its file and is published next raid by its two Core v2 crossings");
    Check(new CandidateBook().Note(CandidateBook.LinkOf(Rec41(null, null, true), en42, ex42, crossing41, 1f), EdgeClass.VaultClimb, en42, ex42, "crossed", "R1") == "ignored:noKind" &&
          new CandidateBook().Note(noKey42, EdgeClass.VaultClimb, en42, ex42, "failed", "R1") == "ignored:notCrossedYet",
        "RC172c2: a record without a kind, or a failure before any crossing, is still not kept");
    // 42.4 pins
    string ah42 = Read("CoreV2", "Agent", "AgentHost.cs"), av42 = Read("CoreV2", "Agent", "AgentVault.cs"), ac42 = Read("CoreV2", "Agent", "AgentCrowd.cs");
    string vx42 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs");
    Check(ac42.Contains("FacingPolicy.ApproachFacesLink(to.x, to.z, link.x, link.z, left)") && ac42.Contains("MotionDriver.Face(lease, facesLink ? link : to);") &&
          ac42.Contains("approachFacedLink = false;") && ah42.Contains("approachFacedLink = from == AgentState.Approach && approachFacedLink"),
        "RC172c2: TickApproach faces the link by FacingPolicy and the crossing trace says so");
    Check(ah42.Contains("else HoldTravelLook(now);") && ah42.Contains("vault.TurnInPlace && !vault.NativeActive) TurnInPlaceTick(now)") &&
          ah42.Contains("vault.Phase == VaultPhase.Settling && FacingPolicy.SettleKeepsTravel(") &&
          av42.Contains("if (!FacingPolicy.HoldsTravelLook(climb, jumping)) return;") && av42.Contains("FacingPolicy.StillTurnsBody(climb, vault.Phase == VaultPhase.Injected || vault.Phase == VaultPhase.InState)"),
        "RC172c2: the still frames of a Vault / Climb / Jump hold the travel look, the landing turns the body loose, the settle keeps the travel direction");
    // RC173f migration: the Enter in Begin also takes the rolling start (was: "Enter(VaultClimbPolicy.NeedsLeadIn(Forward, Lateral, LeadInLength)")
    int begin42 = vx42.IndexOf("internal bool Begin(", StringComparison.Ordinal), enter42 = vx42.IndexOf("Enter(!Rolling && VaultClimbPolicy.NeedsLeadIn(Forward, Lateral, LeadInLength)", StringComparison.Ordinal);
    int head42 = vx42.IndexOf("Heading = HeadingOf(player);   // RC172c2", StringComparison.Ordinal);
    Check(begin42 > 0 && head42 > begin42 && head42 < enter42 && vx42.Contains("ActionEndHeading = Heading;") && av42.Contains("actionEndHeading =") && av42.Contains("stillLookFrames,"),
        "RC172c2: the crossing trace's heading is measured at the start (it showed the last link's), the heading when EFT's action ended is traced");
    string cs42 = Read("CoreV2", "Host", "CandidateStore.cs");
    Check(cs42.Contains("result == \"created:placeKey\"") && cs42.Contains("placeKeys = PlaceKeys") && Read("CoreV2", "Agent", "AgentHost.cs").Contains("approachesFacingLink = ApproachesFacingLink"),
        "RC172c2: the summaries count place-keyed candidates and approaches that faced the link");
    var rm42 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172c3 migration: V2-RC172c2-SPT416 / 1.0.1+RC172c2.SPT416 -> V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416; RC172c4 migration: -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm42.Success && rm42.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172c2: the release marker, the startup label and the assembly version name RC172c2");
    string rt42 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt42.Contains("RC172c2") && !rt42.Contains("ApproachFacesLink") && !rt42.Contains("HoldTravelLook") && !rt42.Contains("PlaceKey"),
        "RC172c2: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 43. RC172c3 (raid 20261118-100447, Interchange): on the second box the Climb landed 0.3 m beyond the player's next
    // breadcrumb, the lane back ran body -> 0.32 m back -> on, and both followers turned around on the box top; on the car
    // roof the second follower rested 0.34 m from the settle point for 3 s, EFT saying not grounded, and the landing waited
    // its whole window with no input (the stop before the sprint up the roof); each Vault of the fence held the next
    // follower 2.0 - 3.5 s until the first was 1 m past the settle point.
    TrailPoint P43(int seq, float x, float y, float z, bool nav = false)
        => new TrailPoint { Seq = seq, Pos = new V3(x, y, z), OnNavMesh = nav, Grounded = true, Pose = 1f, At = seq * 0.3f };
    // 43.1 the lane back drops the breadcrumbs the body already stands past
    V3 body43 = new V3(-165.28f, 23.47f, -118.75f);
    var box43 = new List<V3> { body43, new V3(-165.27f, 23.40f, -118.43f), new V3(-165.28f, 23.46f, -118.99f), new V3(-165.28f, 23.46f, -119.58f) };
    int d43 = TrailPolicy.DropPassed(box43);
    Check(d43 == 1 && box43.Count == 3 && Math.Abs(box43[1].Z - -118.99f) < Eps && Math.Abs(box43[2].Z - -119.58f) < Eps,
        "RC172c3: the box top: the breadcrumb 0.32 m behind the landed body is dropped, the lane goes on forward (it turned both followers around)");
    var fwd43 = new List<V3> { new V3(0f, 0f, 0f), new V3(0.55f, 0f, 0f), new V3(1.1f, 0f, 0f), new V3(1.65f, 0f, 0f) };
    var side43 = new List<V3> { new V3(0f, 0f, 0f), new V3(0f, 0f, 0.55f), new V3(0.55f, 0f, 0.6f) };
    Check(TrailPolicy.DropPassed(fwd43) == 0 && fwd43.Count == 4 && TrailPolicy.DropPassed(side43) == 0 && side43.Count == 3,
        "RC172c3: breadcrumbs ahead of the body (straight on, or round a bend) are all kept");
    var two43 = new List<V3> { new V3(0f, 0f, 0f), new V3(-0.4f, 0f, 0f) };
    var back43 = new List<V3> { new V3(0f, 0f, 0f), new V3(-0.4f, 0f, 0f), new V3(-0.2f, 0f, 0.1f), new V3(-0.1f, 0f, 0.05f) };
    Check(TrailPolicy.DropPassed(two43) == 0 && two43.Count == 2 && TrailPolicy.DropPassed(back43) == 2 && back43.Count == 2 &&
          Math.Abs(back43[1].X - -0.1f) < Eps && TrailPolicy.DropPassed(null) == 0 && TrailPolicy.DropPassed(new List<V3>()) == 0,
        "RC172c3: the body and the lane's end always stay; a trail doubling back over the body keeps only its end");
    var pts43 = new List<TrailPoint>
    {
        P43(404, -165.2f, 23.4f, -117.9f), P43(405, -165.27f, 23.40f, -118.43f), P43(406, -165.28f, 23.46f, -118.99f),
        P43(407, -165.28f, 23.46f, -119.58f), P43(408, -165.28f, 22.3f, -120.2f, true)
    };
    var lane43 = new List<V3>();
    bool lb43 = TrailPolicy.LaneBack(pts43, body43, 404, 0, lane43, out int end43, out int dropped43);
    var laneOld43 = new List<V3>();
    bool lbOld43 = TrailPolicy.LaneBack(pts43, body43, 404, 0, laneOld43, out int endOld43);
    Check(lb43 && end43 == 408 && dropped43 == 1 && lane43.Count == 4 && Math.Abs(lane43[1].Z - -118.99f) < Eps &&
          lbOld43 && endOld43 == 408 && laneOld43.Count == 4,
        "RC172c3: LaneBack from the box top's cursor: the lane starts at the body, skips seq 405 behind it and ends on the NavMesh (seq 408); both overloads agree");
    // 43.2 a landing that rests by the settle point ends
    Check(VaultClimbPolicy.Rests(true, 5f, 3f) && VaultClimbPolicy.Rests(false, 0.34f, 0.1f) && VaultClimbPolicy.Rests(false, 1.0f, -0.5f) &&
          !VaultClimbPolicy.Rests(false, 1.01f, 0f) && !VaultClimbPolicy.Rests(false, 0.3f, 0.51f) && !VaultClimbPolicy.Rests(false, float.NaN, 0f),
        "RC172c3: grounded rests; not grounded rests only within 1 m and 0.5 m height of the settle point (the car roof: 0.34 m, 3 s Idle)");
    // a simulated roof landing: EFT says airborne all the way, the body still by the settle point
    foreach (float fps43 in new[] { 20f, 30f, 60f, 144f })
    {
        float t43 = 0f, since43 = -1f, ended43 = -1f;
        while (t43 < VaultClimbPolicy.LandingMaxSeconds && ended43 < 0f)
        {
            t43 += 1f / fps43;
            if (!VaultClimbPolicy.Rests(false, 0.34f, 0.08f)) { since43 = -1f; continue; }
            if (since43 < 0f) since43 = t43;
            if (t43 - since43 >= DropPolicy.LandingStableSeconds) ended43 = t43;
        }
        Check(ended43 > 0f && ended43 <= DropPolicy.LandingStableSeconds + 2f / fps43,
            "RC172c3: the car roof landing ends after the stable time at " + fps43 + " fps, not at the end of its window");
    }
    // 43.3 a Vault follows one body behind
    Check(PortalAdmissionPolicy.FollowAlong(EdgeClass.VaultClimb, false) == 1.5f && PortalAdmissionPolicy.FollowAlong(EdgeClass.VaultClimb, true) == 0f &&
          PortalAdmissionPolicy.FollowAlong(EdgeClass.Walk, false) == 0f && PortalAdmissionPolicy.FollowAlong(EdgeClass.Drop, false) == 0f &&
          PortalAdmissionPolicy.FollowAlong(EdgeClass.Jump, false) == 0f,
        "RC172c3: only a Vault lets the next go early (1.5 m along); a Climb, a Drop, a Jump and a Walk keep their rules");
    var occ43 = new List<PortalAdmissionPolicy.Occupant>
    {
        new() { BotId = "x", Zone = PortalZone.Crossing, AlongCorridor = 1.4f, Order = 1 },
        new() { BotId = "y", Zone = PortalZone.Entry, Order = 2 },
    };
    var vin43 = new PortalAdmissionPolicy.Input { Class = EdgeClass.VaultClimb, Occupants = occ43, RequesterId = "y", RequestCrossing = true,
        BlockingBodyMetres = float.PositiveInfinity, FollowAlongMetres = PortalAdmissionPolicy.FollowAlong(EdgeClass.VaultClimb, false) };
    var cin43 = new PortalAdmissionPolicy.Input { Class = EdgeClass.VaultClimb, Occupants = occ43, RequesterId = "y", RequestCrossing = true,
        BlockingBodyMetres = float.PositiveInfinity, FollowAlongMetres = PortalAdmissionPolicy.FollowAlong(EdgeClass.VaultClimb, true) };
    bool vWait43 = PortalAdmissionPolicy.Decide(vin43, out _) == AdmissionResult.WaitForExitClear;
    occ43[0] = occ43[0] with { AlongCorridor = 1.6f };
    bool vGo43 = PortalAdmissionPolicy.Decide(vin43, out _) == AdmissionResult.Granted;
    bool cWait43 = PortalAdmissionPolicy.Decide(cin43, out _) == AdmissionResult.WaitForExitClear;
    occ43[0] = occ43[0] with { Zone = PortalZone.Exit, PastSettleMetres = 0.2f };
    bool vExit43 = PortalAdmissionPolicy.Decide(vin43, out _) == AdmissionResult.Granted;
    bool cExit43 = PortalAdmissionPolicy.Decide(cin43, out _) == AdmissionResult.WaitForExitClear;
    Check(vWait43 && vGo43 && cWait43 && vExit43 && cExit43,
        "RC172c3: the next Vault waits while the one crossing is under 1.5 m along and goes after; a Climb still waits until 1 m past the settle point");
    PortalAdmission.Reset();
    bool a43 = PortalAdmission.RequestCrossing(43, "a", EdgeClass.VaultClimb, false, 1.5f, float.PositiveInfinity, 0f, float.NaN, out _) == AdmissionResult.Granted;
    PortalAdmission.RequestEntry(43, "b", 0.1f, 2f, out _);
    PortalAdmission.ReportZone(43, "a", PortalZone.Crossing, 0f, 0.8f, 0.3f);
    bool b43w = PortalAdmission.RequestCrossing(43, "b", EdgeClass.VaultClimb, false, 1.5f, float.PositiveInfinity, 0.4f, 0.3f, out _) == AdmissionResult.WaitForExitClear;
    PortalAdmission.ReportZone(43, "a", PortalZone.Crossing, 0f, 1.7f, 0.9f);
    bool b43g = PortalAdmission.RequestCrossing(43, "b", EdgeClass.VaultClimb, false, 1.5f, float.PositiveInfinity, 1.0f, 0.3f, out _) == AdmissionResult.Granted;
    int grants43 = PortalAdmission.VaultFollowGrants;
    PortalAdmission.Reset();
    Check(a43 && b43w && b43g && grants43 == 1 && PortalAdmission.VaultFollowGrants == 0,
        "RC172c3: through PortalAdmission: the second bot waits at 0.8 m, goes at 1.7 m; the early grant is counted (and reset)");
    // 43.4 pins
    string th43 = Read("CoreV2", "Follow", "TrailHost.cs"), vx43 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs"), ac43 = Read("CoreV2", "Agent", "AgentCrowd.cs");
    string ah43 = Read("CoreV2", "Agent", "AgentHost.cs"), av43 = Read("CoreV2", "Agent", "AgentVault.cs");
    Check(th43.Contains("TrailPolicy.LaneBack(Points, V(body), f.Cursor, next != null ? next.StartSeq : 0, Scratch, out int endSeq, out laneDropped)") &&
          th43.Contains("lanePointsDropped = LanePointsDropped") && th43.Contains("LanePointsDropped = 0;"),
        "RC172c3: the trail host's lane back drops the passed breadcrumbs, the chain trace and the summary count them");
    Check(vx43.Contains("bool rests = VaultClimbPolicy.Rests(grounded, Planar(pos, settle), pos.y - settle.y);") && vx43.Contains("if (!rests || !slow)") &&
          vx43.Contains("AgentHost.LandingsUngrounded++") && av43.Contains("ungroundedRest = vault.LandedUngrounded") && ah43.Contains("landingsUngrounded = LandingsUngrounded"),
        "RC172c3: the Vault / Climb landing ends by VaultClimbPolicy.Rests; the trace and the summary say when EFT said not grounded");
    // RC172c5 migration: the requests go to the admission line (was: RequestCrossing(EdgeId, Id, ...); the old form must stay gone too)
    // RC173i migration: four requests - the chain step asks its line too (AgentCrowd.ChainAdmitted; was ".Count == 3")
    Check(Regex.Matches(ac43, "PortalAdmission\\.RequestCrossing\\(Line, Id, edgeClass, FollowSpacing, FollowAlong, ").Count == 4 &&
          !Regex.IsMatch(ac43, "PortalAdmission\\.RequestCrossing\\((EdgeId|Line), Id, edgeClass, FollowSpacing, (StagingBlocked|float\\.Positive)") &&
          ac43.Contains("PortalAdmissionPolicy.FollowAlong(edgeClass, edge?.Vault != null && edge.Vault.Climb)") && ah43.Contains("vaultFollowGrants = PortalAdmission.VaultFollowGrants"),
        "RC172c3: every crossing request of the agent passes the Vault follow distance; the summary counts early grants");
    var rm43 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC172c4 migration: V2-RC172c3-SPT416 / 1.0.1+RC172c3.SPT416 -> V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416; RC172c5 migration: -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm43.Success && rm43.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172c3: the release marker, the startup label and the assembly version name RC172c3");
    string rt43 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt43.Contains("RC172c3") && !rt43.Contains("DropPassed") && !rt43.Contains("FollowAlong") && !rt43.Contains("Rests("),
        "RC172c3: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 44. RC172c4 (raid 20261118-111031, Interchange): a follower handed to the agent 2.9 m before the box Climb #1000011
    // still sprinted from the BT route (mover.sprinting true for 2 s); sprint runs where the body looks, so it ran past the
    // staging point and the step back facing the link sprinted it on 9 m the wrong way, until the arbiter teleported it.
    // A car roof Climb (#3) began its run-in sprinting and EFT refused the ClimbUp (vaultNoState). The bot waiting for
    // the car roof looked at the staging point beside it and began its run-in 91 degrees off the link.
    // 44.1 the Approach walks its last metres
    Check(FacingPolicy.ApproachReleasesSprint(2.6f, 1f, false) && FacingPolicy.ApproachReleasesSprint(3.0f, 1f, false) &&
          !FacingPolicy.ApproachReleasesSprint(3.01f, 1f, false) && !FacingPolicy.ApproachReleasesSprint(9f, 0.5f, false),
        "RC172c4: an Approach walks its last 3 m (#1000011 was handed over 2.6 m out, sprinting); farther out, ahead of the body, it may sprint");
    Check(FacingPolicy.ApproachReleasesSprint(6.95f, -0.97f, false) && FacingPolicy.ApproachReleasesSprint(9f, 0.49f, false) &&
          FacingPolicy.ApproachReleasesSprint(9f, 1f, true) && FacingPolicy.ApproachReleasesSprint(9f, float.NaN, false) &&
          FacingPolicy.ApproachReleasesSprint(float.NaN, 1f, false),
        "RC172c4: a move behind or more than 60 degrees off the body, a step back facing the link, or no number: no sprint");
    // a simulated hand-over: the body 2.87 m before the staging point at 5 m/s, sprint carrying it where it looks
    foreach (float fps44 in new[] { 20f, 30f, 60f, 144f })
    {
        float RunPast(bool policy)
        {
            float x = -2.87f, v = 5f, past = 0f;   // the staging point at 0, the body moving +x
            bool sprint = true;
            for (float t = 0f; t < 3f; t += 1f / fps44)
            {
                float left = Math.Abs(x), cos = x < 0f ? 1f : -1f;   // the body faces +x; past the point the move is behind it
                if (policy && FacingPolicy.ApproachReleasesSprint(left, cos, false)) sprint = false;
                // sprint: on along the facing at 5 m/s; walking: braked to the point at 2.5 m/s
                if (sprint) v = 5f;
                else v = Math.Sign(-x) * Math.Min(2.5f, Math.Abs(x) * fps44);
                x += v / fps44;
                past = Math.Max(past, x);
                if (!sprint && Math.Abs(x) <= 0.05f) break;
            }
            return past;
        }
        float with44 = RunPast(true), without44 = RunPast(false);
        Check(with44 <= 0.05f && without44 > 9f,
            "RC172c4: a sprinting hand-over stops at the staging point at " + fps44 + " fps (past " + Math.Round(with44, 2) + " m; sprint left on: " + Math.Round(without44, 1) + " m)");
    }
    // 44.2 the waiting bot looks along the link
    float sx44 = -169.99f, sz44 = -125.4f, ex44 = -169.47f, ez44 = -122.52f, wx44 = -168.85f, wz44 = -125.34f;
    float toStaging44 = (float)Math.Sqrt((sx44 - wx44) * (sx44 - wx44) + (sz44 - wz44) * (sz44 - wz44));
    double oldLook44 = Math.Atan2(sz44 - wz44, sx44 - wx44), newLook44 = Math.Atan2(ez44 - sz44, ex44 - sx44);
    double turn44 = Math.Abs((oldLook44 - newLook44) * 180.0 / Math.PI) % 360.0;
    if (turn44 > 180.0) turn44 = 360.0 - turn44;
    Check(FacingPolicy.WaitFacesLink(toStaging44) && turn44 > 80.0 && FacingPolicy.WaitFacesLink(0.85f) && FacingPolicy.WaitFacesLink(2.5f) &&
          !FacingPolicy.WaitFacesLink(2.51f) && !FacingPolicy.WaitFacesLink(float.NaN),
        "RC172c4: the car roof's wait spot 1.1 m beside the staging point looks along the link (" + Math.Round(turn44) + " degrees less to turn at the run-in); farther than 2.5 m it looks at the staging point");
    // 44.3 pins
    string ac44 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah44 = Read("CoreV2", "Agent", "AgentHost.cs");
    string approach44 = Method(ac44, "private void TickApproach(ref AgentStateMachine.Input input, float now)");
    Check(approach44.IndexOf("MotionDriver.Move(lease, to);") > 0 && approach44.IndexOf("MotionDriver.Move(lease, to);") < approach44.IndexOf("WalkTheApproach(to, left, facesLink);") &&
          approach44.IndexOf("WalkTheApproach(to, left, facesLink);") < approach44.IndexOf("MotionDriver.Face(lease, facesLink ? link : to);") &&
          ac44.Contains("WalkTheApproach(to, left, false);") && ac44.Contains("if (!FacingPolicy.ApproachReleasesSprint(left, cos, facesLink)) return;") &&
          ac44.Contains("if (MotionDriver.ReleaseSprint(lease)) { approachSprintReleases++; AgentHost.ApproachSprintReleases++; }"),
        "RC172c4: the Approach and the wait-spot walk release sprint by FacingPolicy.ApproachReleasesSprint (the Approach once it knows whether it faces the link)");
    Check(ac44.Contains("if (FacingPolicy.WaitFacesLink(Planar(p, staging))) { Vector3 along = settle - staging;") &&
          ah44.Contains("approachSprintReleases = ApproachSprintReleases") && ah44.Contains("ApproachSprintReleases = 0;") &&
          ah44.Contains("approachSprintReleases = from == AgentState.Approach || from == AgentState.Queue ? approachSprintReleases : 0"),
        "RC172c4: the wait looks along the link close to the staging point; the crossing trace and the summary count sprint releases");
    Check(Read("CoreV2", "Follow", "PitTrailDriver.cs").Contains("TrailHost.Summary(now);   // RC172c4"),
        "RC172c4: PIT followers write v2.trail.summary too (raid 20261118-111031 had none: only the F12 test bots wrote it)");
    // RC172c5 migration: V2-RC172c4-SPT416 / 1.0.1+RC172c4.SPT416 -> V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416; RC172c6 migration: -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416
    var rm44 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm44.Success && rm44.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172c4: the release marker, the startup label and the assembly version name RC172c4");
    string rt44 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt44.Contains("RC172c4") && !rt44.Contains("ApproachReleasesSprint") && !rt44.Contains("WaitFacesLink") && !rt44.Contains("WalkTheApproach"),
        "RC172c4: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 45. RC172c5 (raid 20261118-115843, Interchange van roof): Jump #20 and Climb #3 are one passage published twice (raw
    // starts 0.16 m apart). Each had its own line: Ghost (on #20) and Chris (on #3) were both admitted, both lead-ins
    // stalled against each other and the arbiter teleported Ghost onto the roof, which the physical scan then counted as a
    // leak of #3 (and rescued him). Later Chris, first in line for #3, waited in place 1.31 m past the staging point on the
    // axis - where Ghost ran in: Ghost's run-in stalled twice and Chris timed out (13 s lost).
    var st3 = new V3(-169.99f, 21.35f, -125.4f); var se3 = new V3(-169.47f, 23.28f, -122.52f);
    var st20 = new V3(-169.13f, 21.33f, -125.23f); var se20 = new V3(-169.96f, 23.18f, -122.57f);
    // 45.1 same-place links share one line
    Check(PortalAdmissionPolicy.SharesLine(st20, se20, st3, se3) && PortalAdmissionPolicy.SharesLine(st3, se3, st20, se20),
        "RC172c5: van roof Jump #20 and Climb #3 (staging 0.88 m, settle 0.49 m apart) share one admission line, either way round");
    Check(!PortalAdmissionPolicy.SharesLine(st3, se3, new V3(st3.X + 1.3f, st3.Y, st3.Z), se3) &&
          // RC173s migration: a settle 1.6 m further along the same way now shares (SameWay, Jump #89 / Vault #126); 1.6 m aside does not
          !PortalAdmissionPolicy.SharesLine(st3, se3, st3, new V3(se3.X + 1.6f, se3.Y, se3.Z)) &&
          !PortalAdmissionPolicy.SharesLine(st3, se3, st3, new V3(se3.X, se3.Y + 0.6f, se3.Z)) &&
          !PortalAdmissionPolicy.SharesLine(st3, se3, new V3(st3.X, st3.Y + 0.6f, st3.Z), se3) &&
          !PortalAdmissionPolicy.SharesLine(st3, se3, se3, st3),
        "RC172c5: a link 1.3 m beside, a settle 1.6 m away or 0.6 m higher, another level, or the reverse direction keeps its own line");
    Check(PortalAdmissionPolicy.ShareStagingMetres == 1.2f && PortalAdmissionPolicy.ShareSettleMetres == 1.5f && PortalAdmissionPolicy.ShareVerticalMetres == 0.5f,
        "RC172c5: share limits 1.2 m staging, 1.5 m settle, 0.5 m level");
    // the incident: separate lines admit both bots at once; one shared line admits one, the other waits
    PortalAdmission.Reset();
    var g45a = PortalAdmission.RequestCrossing(20, "ghost", EdgeClass.Jump, false, 0f, float.PositiveInfinity, 1f, 0.6f, out _);
    var c45a = PortalAdmission.RequestCrossing(3, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1f, 0.5f, out _);
    PortalAdmission.Reset();
    var g45b = PortalAdmission.RequestCrossing(3, "ghost", EdgeClass.Jump, false, 0f, float.PositiveInfinity, 1f, 0.6f, out _);
    var c45b = PortalAdmission.RequestCrossing(3, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1f, 0.5f, out _);
    PortalAdmission.Reset();
    Check(g45a == AdmissionResult.Granted && c45a == AdmissionResult.Granted && g45b == AdmissionResult.Granted && c45b != AdmissionResult.Granted,
        "RC172c5: on separate lines Ghost (#20) and Chris (#3) were both granted; on the shared line Chris waits (" + c45b + ")");
    // 45.2 no waiting in the own run-in
    var chris45 = new V3(-169.8f, 21.4f, -124.1f);
    Check(WaitSpotPolicy.InOwnRunIn(chris45, st3, se3) && !WaitSpotPolicy.WaitInPlace(0, 1.31f, false, true) && WaitSpotPolicy.WaitInPlace(0, 1.31f, false),
        "RC172c5: Chris's wait 1.31 m along Climb #3's axis is in its run-in: no wait in place (before: waited there)");
    float ax45 = se3.X - st3.X, az45 = se3.Z - st3.Z, al45 = (float)Math.Sqrt(ax45 * ax45 + az45 * az45); ax45 /= al45; az45 /= al45;
    V3 At45(float along, float side) => new V3(st3.X + ax45 * along - az45 * side, st3.Y, st3.Z + az45 * along + ax45 * side);
    Check(!WaitSpotPolicy.InOwnRunIn(st3, st3, se3) && !WaitSpotPolicy.InOwnRunIn(At45(0.29f, 0f), st3, se3) && WaitSpotPolicy.InOwnRunIn(At45(0.31f, 0f), st3, se3) &&
          !WaitSpotPolicy.InOwnRunIn(At45(-1f, 0f), st3, se3) && !WaitSpotPolicy.InOwnRunIn(At45(al45 + 0.1f, 0f), st3, se3) &&
          WaitSpotPolicy.InOwnRunIn(At45(1.3f, 0.79f), st3, se3) && !WaitSpotPolicy.InOwnRunIn(At45(1.3f, 0.81f), st3, se3) &&
          !WaitSpotPolicy.InOwnRunIn(new V3(chris45.X, chris45.Y + 5f, chris45.Z), st3, se3) &&
          !WaitSpotPolicy.InOwnRunIn(new V3(float.NaN, 0f, float.NaN), st3, se3) && !WaitSpotPolicy.InOwnRunIn(chris45, st3, st3),
        "RC172c5: the run-in is 0.3 m past the staging point up to the settle point, 0.8 m either side, on its level (the staging point itself, behind it, beside it, NaN: not)");
    V3 spot45 = WaitSpotPolicy.Spot(st3, se3 - st3, 0);
    Check(!WaitSpotPolicy.InOwnRunIn(spot45, st3, se3) && WaitSpotPolicy.WaitInPlace(1, 2.6f, false, false) == WaitSpotPolicy.WaitInPlace(1, 2.6f, false),
        "RC172c5: the first wait spot behind the staging point is out of the run-in; outside the run-in the RC172b3 rule is unchanged");
    // 45.3 pins
    string ac45 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah45 = Read("CoreV2", "Agent", "AgentHost.cs"), pub45 = Read("CoreV2", "Topology", "PrivateLinkPublisher.cs");
    int Count45(string s, string what) { int n = 0, i = 0; while ((i = s.IndexOf(what, i, StringComparison.Ordinal)) >= 0) { n++; i += what.Length; } return n; }
    // RC173i migration: four entry and four crossing requests - the chain step asks its line too (AgentCrowd.ChainAdmitted; was "== 3" each)
    Check(ac45.Contains("int found = PrivateLinkPublisher.AdmissionLine(edge);") && ac45.Contains("lineId = found >= 0 ? found : EdgeId;") &&
          ac45.Contains("int line = Line;") &&
          ac45.Contains("if (portalEdge >= 0 && portalLine != line) PortalAdmission.Leave(portalLine, Id, \"otherLink\");") &&
          Count45(ac45, "PortalAdmission.RequestCrossing(Line, Id,") == 4 && Count45(ac45, "PortalAdmission.RequestEntry(Line, Id,") == 4 &&
          !ac45.Contains("PortalAdmission.RequestCrossing(EdgeId") && !ac45.Contains("PortalAdmission.RequestEntry(EdgeId") && !ac45.Contains("(portalEdge, Id") &&
          ah45.Contains("PortalAdmission.ReportZone(Line, Id, PortalZone.Crossing, -Length, Along, now);") && !ah45.Contains("PortalAdmission.ReportZone(EdgeId") &&
          pub45.Contains("PortalAdmissionPolicy.SharesLine(e.StagingIn, e.SettleOut, o.StagingIn, o.SettleOut)"),
        "RC172c5: every request, report and leave of the agent goes to the link's admission line (lowest id of the same-place links)");
    Check(ac45.Contains("bool ownRunIn = WaitSpotPolicy.InOwnRunIn(K(p), K(staging), K(settle));") &&
          ac45.Contains("if (WaitSpotPolicy.WaitInPlace(queueIndex, mine, queueIndex > 0 && WaitSpotPlanner.IsInsideAnyPortalLane(p), ownRunIn))") &&
          ac45.Contains("if (!waitSpot.HasValue && !waitArrived || ownRunIn || Planar(spot, staging) < mine - 0.3f)"),
        "RC172c5: a waiting bot in its own run-in walks to its wait spot (even back from where it stands)");
    string rec45 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    Check(rec45.Contains("LastTeleportAt = now;   // RC172c5") && rec45.IndexOf("LastTeleportAt = now;") < rec45.IndexOf("AgentHost.Teleports++;") &&
          ah45.Contains("if (a.LastTeleportAt >= since - DroveGraceSeconds) { TeleportScansExempt++; return true; }") &&
          ah45.Contains("sharedLineJoins = SharedLineJoins, waitsOutOfRunIn = WaitsOutOfRunIn, teleportScansExempt = TeleportScansExempt"),
        "RC172c5: the physical scan does not read the agent's own teleport as a leak; the summary counts shared lines, run-in moves and exempt scans");
    // RC172c6 migration: V2-RC172c5-SPT416 / 1.0.1+RC172c5.SPT416 -> V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416; RC173 migration: -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416
    var rm45 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm45.Success && rm45.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172c5: the release marker, the startup label and the assembly version name RC172c5");
    string rt45 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt45.Contains("RC172c5") && !rt45.Contains("SharesLine") && !rt45.Contains("InOwnRunIn") && !rt45.Contains("AdmissionLine") && !rt45.Contains("LastTeleportAt"),
        "RC172c5: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 46. RC172c6 (raid 20261118-174819, Interchange van roof Climb #3, 424.7 s): Ghost was granted the crossing 2.46 m from
    // the staging point; Chris joined 0.1 s later 0.92 m from it and waited in place - in Ghost's way. Ghost's approach
    // timed out against Chris's body, the arbiter teleported it and Chris then timed out in line (10 s lost). The user: the
    // bot closer to the entrance should go first, and the one in front should not be left standing in the way.
    // 46.1 the rule
    Check(PortalAdmissionPolicy.YieldsGrant(true, false, 2.46f, 0.92f) && !PortalAdmissionPolicy.YieldsGrant(false, false, 2.46f, 0.92f) &&
          !PortalAdmissionPolicy.YieldsGrant(true, true, 2.46f, 0.92f),
        "RC172c6: a grant still walking in (2.46 m) goes to the waiting bot at 0.92 m; not once Execute began, not a grant got by a yield");
    Check(!PortalAdmissionPolicy.YieldsGrant(true, false, 1.5f, 1.0f) && PortalAdmissionPolicy.YieldsGrant(true, false, 1.51f, 1.0f) &&
          !PortalAdmissionPolicy.YieldsGrant(true, false, 1.0f, 2.0f) && !PortalAdmissionPolicy.YieldsGrant(true, false, float.NaN, 0.5f) &&
          !PortalAdmissionPolicy.YieldsGrant(true, false, 2f, float.NaN) && PortalAdmissionPolicy.YieldCloserMetres == 0.5f,
        "RC172c6: only a bot closer by more than 0.5 m takes the grant; a farther one, or no distance: no");
    // 46.2 the incident through PortalAdmission
    PortalAdmission.Reset();
    PortalAdmission.RequestEntry(3, "ghost", 424.74f, 2.46f, out _);
    var g46 = PortalAdmission.RequestCrossing(3, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 424.74f, 2.46f, out _);
    var ce46 = PortalAdmission.RequestEntry(3, "chris", 424.84f, 0.92f, out int cIdx46);
    var c46 = PortalAdmission.RequestCrossing(3, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 424.84f, 0.92f, out _);
    bool took46 = PortalAdmission.TakeYielded(3, "ghost"), tookAgain46 = PortalAdmission.TakeYielded(3, "ghost");
    var gBack46 = PortalAdmission.RequestCrossing(3, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 425f, 0.2f, out _);
    int yielded46 = PortalAdmission.GrantsYielded;
    Check(g46 == AdmissionResult.Granted && ce46 == AdmissionResult.Granted && cIdx46 == 0 && c46 == AdmissionResult.Granted && took46 && !tookAgain46 &&
          gBack46 != AdmissionResult.Granted && yielded46 == 1,
        "RC172c6: Chris (0.92 m) takes the grant from Ghost still walking in (2.46 m); Ghost hears it once and waits; it cannot take it back (" + gBack46 + ")");
    // begun crossings keep their grant (Execute began, or the body reports from the crossing)
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(3, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1f, 2.46f, out _);
    PortalAdmission.Start(3, "ghost");
    var cs46 = PortalAdmission.RequestCrossing(3, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1.1f, 0.92f, out _);
    PortalAdmission.Reset();
    PortalAdmission.RequestCrossing(3, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1f, 2.46f, out _);
    PortalAdmission.ReportZone(3, "ghost", PortalZone.Crossing, -3f, 0.1f, 1.05f);
    var cr46 = PortalAdmission.RequestCrossing(3, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1.1f, 0.92f, out _);
    int zero46 = PortalAdmission.GrantsYielded;
    PortalAdmission.Reset();
    Check(cs46 != AdmissionResult.Granted && cr46 != AdmissionResult.Granted && zero46 == 0 && PortalAdmission.GrantsYielded == 0,
        "RC172c6: once Ghost's Execute began (or its body reports from the crossing) Chris waits; the counter resets with the raid");
    // 46.3 the Approach that gave its grant up waits in line
    var i46 = new AgentStateMachine.Input
    {
        State = AgentState.Approach, Now = 10f, StateEnteredAt = 10f, EdgeClass = EdgeClass.VaultClimb, LearnedDuration = 1f, CorridorLength = 2f,
        DistanceAtStateEntry = 2.46f, DistanceToStaging = 1.5f, TakeoverRadius = 1.0f, HasCrossing = true, PathStillContainsCrossing = true,
        Grounded = true, GroundedStableFor = 1f, GrantYielded = true
    };
    var d46 = AgentStateMachine.Decide(i46);
    i46.GrantYielded = false;
    var n46 = AgentStateMachine.Decide(i46);
    Check(d46.Next == AgentState.Queue && d46.Reason == "yielded" && !d46.Failure && n46.Next == AgentState.Approach,
        "RC172c6: an Approach whose grant went to a closer bot goes to Queue (\"yielded\", not a failure); otherwise it walks on");
    // 46.4 pins
    string ac46 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah46 = Read("CoreV2", "Agent", "AgentHost.cs"), pa46 = Read("CoreV2", "Crowd", "PortalAdmission.cs");
    Check(ac46.Contains("if (EdgeId >= 0 && !detourAfterApproach && PortalAdmission.TakeYielded(Line, Id))") && ac46.Contains("input.GrantYielded = true;") &&
          ah46.Contains("if (EdgeId >= 0) PortalAdmission.Start(Line, Id);   // RC172c6") &&
          ah46.IndexOf("PortalAdmission.Start(Line, Id);") < ah46.IndexOf("Runtime.WriteDiagnosticsV2Event(\"v2.agent.crossing\"") &&
          // RC173z migration: the yield rule also reads the line's hand-overs since a crossing began (MaxGrantTransfers)
          // (was: pa46.Contains("if (o.Zone == PortalZone.Crossing && YieldsGrant(o.Pending, o.ByYield, o.DistanceToStaging, myDistance)) continue;"))
          pa46.Contains("if (o.Zone == PortalZone.Crossing && YieldsGrant(o.Pending, o.ByYield, o.DistanceToStaging, myDistance, i.GrantTransfers)) continue;") &&
          pa46.Contains("h.Pending = false;   // RC172c6") && pa46.Contains("Pending = h.Pending, ByYield = h.ByYield") &&
          Read("CoreV2", "Agent", "AgentStateMachine.cs").Contains("if (i.GrantYielded) return Go(AgentState.Queue, \"yielded\");") &&
          ah46.Contains("grantsYielded = PortalAdmission.GrantsYielded, approachesYielded = GrantsYieldedToCloser") &&
          Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs").Contains("\"v2.agent.yield\""),
        "RC172c6: the grant is given up only before Execute begins; the Approach hears it and waits in line; traced and counted");
    // RC173 migration: V2-RC172c6-SPT416 / 1.0.1+RC172c6.SPT416 -> V2-RC173-SPT416 / 1.0.1+RC173.SPT416; RC173b migration: -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173c migration: -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173d migration: -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173e migration: -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173e1 migration: -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173f migration: -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416
    var rm46 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm46.Success && rm46.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC172c6: the release marker, the startup label and the assembly version name RC172c6");
    string rt46 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt46.Contains("RC172c6") && !rt46.Contains("YieldsGrant") && !rt46.Contains("TakeYielded") && !rt46.Contains("GrantYielded"),
        "RC172c6: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 47. RC173: the general bots (F12 07 = AllNonPit) - every bot that is not a PIT follower may cross the links with its own
    // BotMover moves; SAIN / ORBIT are paused while BT holds the body, through hooks found by their shape (the user: as with
    // PIT Fireteam, no version written into BT - after a SAIN / ORBIT update the adapters must still work). Folded in from raid
    // 20261118-184301 (van roof, 283 s): Ghost, waiting first in shared line 3, drifted at a sprint onto Jump #20's staging point
    // while Chris ran in for #20; Chris's lead-in stalled and the arbiter teleported it.
    // 47.1 the selector
    var all47 = BotTraversal.CoreV2.Host.CoreScope.AllNonPit;
    var test47 = BotTraversal.CoreV2.Host.CoreScope.TestBotsOnly;
    Check((int)BotTraversal.CoreV2.Host.CoreScope.Off == 0 && (int)test47 == 1 && (int)all47 == 2,
        "RC173: AllNonPit is appended to the scope (a saved Off / TestBotsOnly keeps its meaning)");
    Check(BotTraversal.CoreV2.Host.CoreSelector.Decide(all47, false, false, false, true) && !BotTraversal.CoreV2.Host.CoreSelector.Decide(all47, false, false, false, false) &&
          BotTraversal.CoreV2.Host.CoreSelector.Decide(all47, false, true) && BotTraversal.CoreV2.Host.CoreSelector.Decide(all47, true, false, true) &&
          !BotTraversal.CoreV2.Host.CoreSelector.Decide(all47, true, false, false, true) &&
          !BotTraversal.CoreV2.Host.CoreSelector.Decide(test47, false, false, false, true) &&
          !BotTraversal.CoreV2.Host.CoreSelector.Decide(BotTraversal.CoreV2.Host.CoreScope.Off, false, false, false, true),
        "RC173: AllNonPit takes an eligible general bot, test bots and Core v2 PIT followers; a PIT follower is never a general bot; TestBotsOnly / Off take no general bot");
    // 47.2 eligibility, link visibility, no teleport, quarantine, idle tick
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, false, false, false, false, 149f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, false, false, false, false, 151f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(false, true, false, false, false, false, 10f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, false, false, false, false, false, 10f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, true, false, false, false, 10f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, false, true, false, false, 10f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, false, false, true, false, 10f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, false, false, false, true, 10f, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(true, true, false, false, false, false, float.NaN, 150f) &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.LegacyMaxBots == 16 && BotTraversal.CoreV2.Host.GeneralBotPolicy.LegacyRangeMetres == 150f,   // RC173e migration: MaxBots / MaxDistanceMetres -> F12 07d / 07c (defaults 40 / whole map); the RC173 values kept as Legacy*
        "RC173: a general bot is alive, active, within 150 m, not a PIT follower, test bot, infected or ORBIT-dormant bot; at most the nearest 16");
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(true, false, false, false, false, true) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(true, true, false, false, false, true) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(true, true, true, false, false, true) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(true, false, false, true, false, true) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(true, false, false, false, true, true) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(true, false, false, false, false, false) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.LinksVisible(false, false, false, false, false, true),
        "RC173: a general bot sees the links out of a fight (07b allows it in one), not while cooling after its leak, not near a quarantined link, not without the pause hooks");
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.DriversReady(false, false, false, false) && BotTraversal.CoreV2.Host.GeneralBotPolicy.DriversReady(true, true, true, true) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.DriversReady(true, false, false, false) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.DriversReady(false, false, true, false) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.DriversReady(true, true, false, false),
        "RC173: every movement mod that is installed needs its pause hook, else no general bot sees a link (BT never fights SAIN / ORBIT for the body)");
    Check(!BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(true, false) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(true, true) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(false, true) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(false, false) &&
          FailureLadder.LastStep(false, false, true) == RecoveryStep.ReleaseUnreachable &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Quarantines(true, true) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.Quarantines(false, true) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.Quarantines(true, false),
        "RC173: a general bot is never teleported (the ladder's last step releases it, off the NavMesh too); its stranding quarantines the link for general bots");
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.NearQuarantine(29f, 0f) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.NearQuarantine(21.3f, 21.3f) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.IdleDue(10.1f, 10f) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.IdleDue(10.05f, 10f) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.LeakCoolSeconds == 60f,
        "RC173: quarantine reaches 30 m; an idle general agent scans every 0.1 s; a general bot's leak cools its own links for 60 s");
    // 47.3 hooks found by shape, no version written into BT
    var sm47 = BotTraversal.CoreV2.Routing.MoverAdapterPolicy.HookKind.SainMove;
    var sl47 = BotTraversal.CoreV2.Routing.MoverAdapterPolicy.HookKind.SainLook;
    var om47 = BotTraversal.CoreV2.Routing.MoverAdapterPolicy.HookKind.OrbitMove;
    Check(BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "PlayerMovementController", "SetTargetMoveDirection", false, true, true) &&
          BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sl47, "PlayerMovementController", "SetTargetLookDirection", false, true, true) &&
          BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(om47, "MovementSystem", "UpdateMovement", false, false, true),
        "RC173: today's SAIN (PlayerMovementController.SetTargetMoveDirection / SetTargetLookDirection) and ORBIT (MovementSystem.UpdateMovement) hooks match");
    Check(BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "BotMoveController", "SetTargetMoveDirectionSmooth", false, true, true) &&
          BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sl47, "MovementDriver", "SetBotLookDirection", false, true, true) &&
          BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(om47, "AgentMovementSystem", "UpdateMovementTick", false, false, true),
        "RC173: a renamed type or a longer method name of the same words still matches (an update of SAIN / ORBIT does not need a new BT)");
    Check(!BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "BotComponent", "SetTargetMoveDirection", false, true, true) &&
          !BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "PlayerMovementController", "SetTargetMoveDirection", true, true, true) &&
          !BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "PlayerMovementController", "SetTargetMoveDirection", false, false, true) &&
          !BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "PlayerMovementController", "SetTargetMoveDirection", false, true, false) &&
          !BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(om47, "MovementSystem", "StartMovement", false, false, true) &&
          !BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Matches(sm47, "PlayerMovementController", "SetTargetLookDirection", false, true, true),
        "RC173: no match outside a movement type, on a static method, without SAIN's direction, without a way to the bot, or for another method");
    Check(BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Status(false, 0) == "notInstalled" && BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Status(true, 2) == "active" &&
          BotTraversal.CoreV2.Routing.MoverAdapterPolicy.Status(true, 0) == "hookNotFound",
        "RC173: adapter.status reads notInstalled / active / hookNotFound");
    string ma47 = Read("CoreV2", "Routing", "MoverAdapters.cs");
    Check(!Regex.IsMatch(ma47, "\"\\d+\\.\\d+(\\.\\d+)*\"") && !ma47.Contains("playerComp") && !ma47.Contains("\"botOwner\"") &&
          ma47.Contains("private static bool Prefix(MethodBase __originalMethod, object[] __args)") &&
          ma47.Contains("typeof(BotOwner).IsAssignableFrom(t)") && ma47.Contains("ReflectionTypeLoadException") &&
          Regex.IsMatch(ma47, @"catch\s*\{\s*ResolveFailures\+\+;\s*return true;\s*\}"),
        "RC173: the adapter pins no version, no parameter name; the bot comes from a BotOwner argument or a BotOwner member; a failure lets the mod's write through");
    // 47.4 the fold-in: a waiter keeps out of another crossing link's lead-in lane (raid 20261118-184301, van roof, 283 s)
    var st20b = new V3(-169.13f, 21.33f, -125.23f); var se20b = new V3(-169.96f, 23.18f, -122.57f);
    var ghost47 = new V3(-169.14f, 21.35f, -125.04f);
    float ux47 = se20b.X - st20b.X, uz47 = se20b.Z - st20b.Z, l47 = (float)Math.Sqrt(ux47 * ux47 + uz47 * uz47); ux47 /= l47; uz47 /= l47;
    V3 At47(float along, float lateral) => new V3(st20b.X + ux47 * along - uz47 * lateral, st20b.Y, st20b.Z + uz47 * along + ux47 * lateral);
    Check(WaitSpotPolicy.InLeadInLane(ghost47, st20b, se20b) && WaitSpotPolicy.InLeadInLane(At47(-1.9f, 0f), st20b, se20b) &&
          !WaitSpotPolicy.InLeadInLane(At47(-2.1f, 0f), st20b, se20b) && !WaitSpotPolicy.InLeadInLane(At47(0.5f, 0.85f), st20b, se20b) &&
          WaitSpotPolicy.InLeadInLane(At47(0.5f, 0.75f), st20b, se20b) && !WaitSpotPolicy.InLeadInLane(At47(l47 + 0.1f, 0f), st20b, se20b) &&
          !WaitSpotPolicy.InLeadInLane(new V3(ghost47.X, ghost47.Y + 5f, ghost47.Z), st20b, se20b) && WaitSpotPolicy.LeadInBackMetres == 2.0f,
        "RC173: Ghost's spot at 283 s is in Jump #20's lead-in lane (2 m before staging to settle, 0.8 m each side, either level)");
    PortalAdmission.Reset();
    var g47 = PortalAdmission.RequestCrossing(3, "chris", EdgeClass.Jump, false, 0f, float.PositiveInfinity, 283f, 0.5f, out _);
    string h47 = PortalAdmission.CrossingHolder(3, "ghost"), self47 = PortalAdmission.CrossingHolder(3, "chris"), none47 = PortalAdmission.CrossingHolder(7, "ghost");
    PortalAdmission.Reset();
    Check(g47 == AdmissionResult.Granted && h47 == "chris" && self47 == null && none47 == null && PortalAdmission.CrossingHolder(3, "ghost") == null,
        "RC173: the line names the other bot that holds the crossing (not the asker, nothing on an empty line or after the reset)");
    // 47.5 wiring pins
    string ac47 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah47 = Read("CoreV2", "Agent", "AgentHost.cs"), ar47 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    string hv47 = Read("CoreV2", "Host", "CoreV2Host.cs"), ps47 = Read("CoreV2", "Follow", "PitOwnPathScope.cs"), pl47 = Read("BotTraversalPlugin.cs");
    string ds47 = Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), dl47 = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs");
    Check(ac47.Contains("bool otherLane = InOtherCrossingLane(p);") && ac47.Contains("ownRunIn |= inOtherLane;") &&
          ac47.Contains("if (MotionDriver.ReleaseSprint(lease)) AgentHost.WaitSprintReleases++;") &&
          ac47.IndexOf("bool otherLane = InOtherCrossingLane(p);") < ac47.IndexOf("if (queueIndex != spotIndex)"),
        "RC173: the waiter re-checks the other crossing link's lane every tick, walks out of it, and stops sprinting while it waits");
    Check(ah47.Contains("if (!GeneralBots.Holds(bot)) return 0;") && !ah47.Contains("if (general) cooling |= 1 << LinkRules.AreaCrouch;") && ah47.Contains("RC173b: general bots see the crouch links too")   /* RC173b migration: RC173 hid the crouch links from general bots; RC173b shows them (the user: crouch must work in the release build) */ &&
          // RC173u migration: the idle throttle is AgentSchedulerPolicy (0.1 s near the player as before, 0.25 / 0.5 s further out, a per-frame budget)
          // RC173v migration: the interval is computed first (the player rule, then the 20 m link rule) and the throttle tests it
          ah47.Contains("GeneralBots.AddTo(Roster);") && ah47.Contains("interval = AgentSchedulerPolicy.IdleInterval(true, toPlayer);") && ah47.Contains("if (!AgentSchedulerPolicy.Due(now, a.LastIdleTickAt, interval))") &&
          ah47.Contains("if (General && GeneralBots.IsQuarantined(id)) { GeneralBots.QuarantineRefusals++; return false; }") &&
          ps47.Contains("areas = global::BotTraversal.CoreV2.Host.GeneralBots.OwnPathAreas(__instance);") &&
          ar47.Contains("pre.MayTeleport = global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MayTeleport(General, TestBotRoster.IsTest(Bot));") &&
          ar47.Contains("\"v2.stranded\"") && hv47.Contains("general ? \"generalBotCooled\" : \"disableAllLinksForRaid\"") &&
          hv47.Contains("if (v2Follower || pitFollower || general) return;") && dl47.Contains("\"v2.stranded\", \"v2.adapter.hooks\""),
        "RC173: links in a general bot's own GoToPoint, no crouch links, roster, idle throttle, quarantine, no teleport, stranding traced, leak bound to the bot");
    Check(pl47.Contains("MoverAdapters.EnsureInstalled();") && pl47.Contains("GeneralBots.Tick(world);") && pl47.Contains("GeneralBots.ResetRaid();") &&
          pl47.Contains("\"07b 一般 Bot 戰鬥中使用 link\", false") && pl47.Contains("RC173 AllNonPit:") &&
          ds47.Contains("MoverAdapters.Status(\"SAIN\")") && ds47.Contains("MoverAdapters.Status(\"ORBIT\")") && ds47.Contains("ViaBotMover(\"QuestingBots\""),
        "RC173: hooks installed on the first raid frame, the general bots ticked and reset per raid, F12 07b off by default, adapter.status from the real hooks");
    var rm47 = Regex.Match(ds47, "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173b migration: V2-RC173-SPT416 / 1.0.1+RC173.SPT416 -> V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm47.Success && rm47.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          pl47.Contains("loaded: V2-RC175a-SPT416"),
        "RC173: the release marker, the startup label and the assembly version name RC173");
    string rt47 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt47.Contains("RC173") && !rt47.Contains("GeneralBots") && !rt47.Contains("MoverAdapters") && !rt47.Contains("InLeadInLane"),
        "RC173: no feature logic in FollowerTraversalTestRuntime");
}

{
    // 48. RC173b: raid 20261118-201457 (Customs, 07 = AllNonPit) - 88 links were live and no general bot ever crossed one:
    // ORBIT walks its bots itself (MovementSystem.ScheduleMoveJob -> NavJobExecutor.Submit(origin, destination), computed later
    // with NavMesh.CalculatePath(job.Origin, job.Target, AllAreas), steered along Movement.Path / CurrentCorner), never through
    // GoToPoint. The job a general bot queued now gets that bot's link areas; the agent reads ORBIT's route and hands back by
    // moving ORBIT's corner past the link. Hooks found by shape (the user: no version written into BT). Also: v2.general.summary
    // every 60 s, the hooks event in the raid's own file, the agent summary under AllNonPit, crouch links for general bots.
    var orp = typeof(BotTraversal.CoreV2.Routing.OrbitRoutePolicy);
    // 48.1 the schedule hook by shape
    Check(BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "ScheduleMoveJob", false, true, true),
        "RC173b: today's ORBIT schedule method (MovementSystem.ScheduleMoveJob(Agent, Vector3, bool)) matches");
    Check(BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("AgentMovementSystem", "QueueMoveJob", false, true, true) &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "ScheduleNavJob", false, true, true) &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MoveScheduler", "ScheduleMoveJobFor", false, true, true),
        "RC173b: a renamed movement type or a schedule name of the same words still matches (an ORBIT update needs no new BT)");
    Check(!BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "ProcessMoveJobs", false, false, false) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "ScheduleMoveJob", true, true, true) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "ScheduleMoveJob", false, false, true) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "ScheduleMoveJob", false, true, false) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("NavJobExecutor", "ScheduleMoveJob", false, true, true) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "MoveToByPath", false, true, true) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.ScheduleMatches("MovementSystem", "UpdateMovement", false, false, true),
        "RC173b: no schedule match for the job loop (no destination, no bot), a static method, a method outside a movement type, or another movement method");
    Check(BotTraversal.CoreV2.Routing.OrbitRoutePolicy.CornerFieldName("CurrentCorner") && BotTraversal.CoreV2.Routing.OrbitRoutePolicy.CornerFieldName("NextCornerIndex") &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.CornerFieldName("PathRevision") && !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.CornerFieldName("Retry") &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.CornerFieldName(null),
        "RC173b: ORBIT's route state is found by its shape (a Vector3[] and an int named ...Corner), not by a type name");
    // 48.2 the CalculatePath of the queued job - target exactly, origin near the bot (ORBIT snaps it to the NavMesh within 1.5 m)
    Check(BotTraversal.CoreV2.Routing.OrbitRoutePolicy.SameJob(10f, 2f, -5f, 10f, 2f, -5f, 0f, 0f, 1.4f, 0.3f) &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.SameJob(10f, 2f, -5f, 10f, 2f, -5f, 0f, 0f, 2.1f, 2.1f),
        "RC173b: the job's query matches its bot: the same destination, the origin within 3 m of the bot");
    Check(!BotTraversal.CoreV2.Routing.OrbitRoutePolicy.SameJob(10f, 2f, -5f, 10.001f, 2f, -5f, 0f, 0f, 0f, 0f) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.SameJob(10f, 2f, -5f, 10f, 2.01f, -5f, 0f, 0f, 0f, 0f) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.SameJob(10f, 2f, -5f, 10f, 2f, -5f, 0f, 0f, 3.1f, 0f),
        "RC173b: another destination (even 1 mm off) or an origin 3.1 m from the bot is not this bot's job (the plain NavMesh)");
    // simulated: 6 general bots and 4 other ORBIT bots queue jobs; only the general bots' own queries are matched, each once
    var rnd48 = new Random(173);
    var pend48 = new List<(int bot, float tx, float ty, float tz, float ox, float oz)>();
    for (int b = 0; b < 6; b++) pend48.Add((b, (float)rnd48.NextDouble() * 400f, (float)rnd48.NextDouble() * 20f, (float)rnd48.NextDouble() * 400f, (float)rnd48.NextDouble() * 400f, (float)rnd48.NextDouble() * 400f));
    int matched48 = 0, wrong48 = 0;
    var queries48 = new List<(int bot, float sx, float sz, float tx, float ty, float tz)>();
    foreach (var j in pend48) queries48.Add((j.bot, j.ox + 1.2f, j.oz - 0.7f, j.tx, j.ty, j.tz));
    for (int b = 6; b < 10; b++) queries48.Add((-1, (float)rnd48.NextDouble() * 400f, (float)rnd48.NextDouble() * 400f, (float)rnd48.NextDouble() * 400f, (float)rnd48.NextDouble() * 20f, (float)rnd48.NextDouble() * 400f));
    queries48.Add((-1, pend48[0].ox + 40f, pend48[0].oz, pend48[0].tx, pend48[0].ty, pend48[0].tz));   // another bot, the same destination, 40 m away
    foreach (var q in queries48.OrderBy(_ => rnd48.Next()))
    {
        int hit = -1;
        for (int i = 0; i < pend48.Count; i++)
            if (BotTraversal.CoreV2.Routing.OrbitRoutePolicy.SameJob(pend48[i].tx, pend48[i].ty, pend48[i].tz, q.tx, q.ty, q.tz, pend48[i].ox, pend48[i].oz, q.sx, q.sz)) { hit = pend48[i].bot; pend48.RemoveAt(i); break; }
        if (hit >= 0 && hit == q.bot) matched48++; else if (hit != q.bot) wrong48++;
    }
    Check(matched48 == 6 && wrong48 == 0 && pend48.Count == 0,
        "RC173b: simulated queue of 11 ORBIT path queries - the 6 general bots' jobs get their links once each, the other 5 (incl. the same destination 40 m away) stay on the plain NavMesh");
    // 48.3 timing and hand-back
    Check(!BotTraversal.CoreV2.Routing.OrbitRoutePolicy.Expired(20f, 10.5f) && BotTraversal.CoreV2.Routing.OrbitRoutePolicy.Expired(20.1f, 10f) &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.Driven(5f, 4.2f) && !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.Driven(5f, 3.9f) &&
          !BotTraversal.CoreV2.Routing.OrbitRoutePolicy.Driven(5f, -1f),
        "RC173b: an unmatched job expires after 10 s; ORBIT drives a bot when its movement update ran with a route within 1 s");
    Check(BotTraversal.CoreV2.Routing.OrbitRoutePolicy.AdvanceIndex(5, 10) == 7 && BotTraversal.CoreV2.Routing.OrbitRoutePolicy.AdvanceIndex(8, 10) == 9 &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.AdvanceIndex(0, 2) == 1 && BotTraversal.CoreV2.Routing.OrbitRoutePolicy.AdvanceIndex(0, 1) == -1 &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.AdvanceIndex(-1, 6) == -1,
        "RC173b: hand-back moves ORBIT's corner to the one after the link's far end (BotMover's startIndex + 2), clamped to the last corner");
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.SummarySeconds == 60f && BotTraversal.CoreV2.Routing.OrbitRoutePolicy.MaxPending == 64 &&
          BotTraversal.CoreV2.Routing.OrbitRoutePolicy.OriginToleranceMetres == 3f,
        "RC173b: v2.general.summary every 60 s, at most 64 queued jobs remembered, origin tolerance 3 m");
    // 48.4 pins: no version, shape only, a failure leaves ORBIT on the plain NavMesh
    string or48 = Read("CoreV2", "Routing", "OrbitRoutes.cs");
    Check(!Regex.IsMatch(or48, "\"\\d+\\.\\d+(\\.\\d+)*\"") && !or48.Contains("\"ScheduleMoveJob\"") && !or48.Contains("\"CurrentCorner\"") &&
          !or48.Contains("\"Movement\"") && !or48.Contains("\"destination\"") && or48.Contains("ReflectionTypeLoadException") &&
          or48.Contains("MoverAdapters.ResolverFor(pt)") && or48.Contains("pt == typeof(Vector3)") && or48.Contains("g.FieldType == typeof(Vector3[])"),
        "RC173b: the ORBIT route adapter pins no version, no method / field / parameter name - the schedule, the bot and the route state are found by shape");
    Check(Regex.IsMatch(or48, @"private static void SchedulePrefix\(MethodBase __originalMethod, object\[\] __args\)\s*\{\s*try") &&
          or48.Contains("catch { }") && or48.Contains("catch { CornerAdvanceMisses++; return false; }"),
        "RC173b: the schedule hook and the hand-back never throw into ORBIT");
    string nq48 = Read("CoreV2", "Topology", "NavQueryObserver.cs");
    Check(nq48.Contains("private static void PrefixMask(ref int areaMask, Vector3 __0, Vector3 __1)") &&
          nq48.Contains("if (scopeDepth == 0 && global::BotTraversal.CoreV2.Routing.OrbitRoutes.PendingCount > 0)") &&
          nq48.Contains("visible = global::BotTraversal.CoreV2.Routing.OrbitRoutes.TakeVisible(__0, __1);") &&
          nq48.Contains("areaMask = GateMask(areaMask, BtAreaMask, visible);"),
        "RC173b: CalculatePath outside BT's scopes gives a general bot's queued ORBIT job its own link areas (the source / target by position)");
    string ma48 = Read("CoreV2", "Routing", "MoverAdapters.cs");
    Check(ma48.Contains("OrbitRoutes.Install(harmony, orbit);") && ma48.Contains("OrbitRoutes.Note(bot, arg, held);") &&
          ma48.Contains("internal static void WriteHooksEvent(string when)") && ma48.Contains("OrbitRoutes.ResetRaid();") &&
          ma48.Contains("route = OrbitRoutes.ScheduleHooks") && !ma48.Contains("notVerified (crouch links stay hidden for general bots)"),
        "RC173b: the route hooks installed with the pause hooks, ORBIT's route state noted from the pause hook, reset per raid, the hooks event reusable, poseHold no longer 'notVerified'");
    string gr48 = Read("CoreV2", "Host", "GeneralBots.cs"), h48 = Read("CoreV2", "Host", "CoreV2Host.cs"), dl48 = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs");
    Check(gr48.Contains("Runtime.WriteDiagnosticsV2Event(\"v2.general.summary\"") && gr48.Contains("drivers = new { orbitRoute = orbit, botMover, other }") &&
          gr48.Contains("takeovers = Takeovers, started = AgentsStarted, crossed = AgentsCrossed, failed = AgentsFailed") &&
          dl48.Contains("\"v2.general.summary\"") && h48.Contains("MoverAdapters.WriteHooksEvent(\"raidStart\");") &&
          !h48.Contains("Vault/Climb links visible to F12 test bots only") && h48.Contains("the general bots' own routes"),
        "RC173b: v2.general.summary (drivers, links visible, ORBIT jobs, general outcomes), the hooks event in every raid file, the publish log names the general bots");
    string ah48 = Read("CoreV2", "Agent", "AgentHost.cs"), at48 = Read("CoreV2", "Agent", "AgentTrail.cs");
    Check(Regex.Matches(ah48, @"AgentRoute\.TryGet\(Bot, General, ").Count == 5 && !ah48.Contains("BotMoverAdapter.TryGetPath(") &&
          at48.Contains("AgentRoute.TryGet(Bot, General, out object p,") && !at48.Contains("BotMoverAdapter.TryGetPath(") &&
          ah48.Contains("private object path;") && ah48.Contains("AgentRoute.AdvanceCorner(Bot, path, pathCorners, startIndex)") &&
          ah48.Contains("AgentRoute.ConsumerWrote(Bot, path, strategyStartedAt)") &&
          ah48.Contains("if (General && AgentRoute.OrbitRoute(path)) { OrbitRoutes.ReissuesLeftToOrbit++; return true; }"),
        "RC173b: scan / still-on-path / route-left / hand-back / look-back read the route through AgentRoute (ORBIT's for a general bot it steers); ORBIT re-plans its own destination");
    Check(ah48.Contains("if (!GeneralBots.On && Started == 0 && Failed == 0") && ah48.Contains("orbitRouteTakeovers = OrbitRouteTakeovers") &&
          ah48.Contains("if (General) GeneralBots.AgentsStarted++;") && ah48.Contains("if (!partial && General) GeneralBots.AgentsCrossed++;") &&
          ah48.Contains("if (General) GeneralBots.AgentsFailed++;") && ah48.Contains("if (General) GeneralBots.Takeovers++;"),
        "RC173b: the agent summary is written under AllNonPit with no crossing; the general agents' takeovers / starts / crossings / failures are counted");
    // 48.5 crouch for general bots (the user: crouch must exist in the release build)
    Check(!ah48.Contains("if (general) cooling |= 1 << LinkRules.AreaCrouch;") && ah48.Contains("int cooling = CrouchOffAreas;   // RC171h") &&
          ah48.Contains("internal static int CrouchOffAreas => MotionDriver.CrouchHidden || !PoseGuard.Installed ? 1 << LinkRules.AreaCrouch : 0;"),
        "RC173b: general bots see the crouch links (area 26); the raid-wide guard still hides them when a pose is lost or the pose guard is not installed");
    // 48.6 test bots and PIT followers keep BotMover's path (AgentRoute takes ORBIT's route only for a general bot)
    Check(or48.Contains("if (general && OrbitRoutes.TryGetRoute(bot, out route, out corners, out index)) return true;") &&
          ma48.Contains("GeneralBots.IsGeneral(bot)) OrbitRoutes.Note(bot, arg, held);") &&
          or48.Contains("if (bot == null || !GeneralBots.IsGeneral(bot)) return;"),
        "RC173b: only general bots' ORBIT jobs and routes are used; test bots and PIT followers read BotMover's path as before");
    var rm48 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173c migration: V2-RC173b-SPT416 / 1.0.1+RC173b.SPT416 -> V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm48.Success && rm48.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") &&
          Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC173b: the release marker, the startup label and the assembly version name RC173b");
    string rt48 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt48.Contains("RC173b") && !rt48.Contains("OrbitRoutes") && !rt48.Contains("AgentRoute"),
        "RC173b: no feature logic in FollowerTraversalTestRuntime");
    _ = orp;
}

{
    // 49. RC173c: raid 20261118-214712 (Customs, 07 = AllNonPit) - the first general bot crossing on ORBIT's own route (#117
    // Vault, 950 - 961 s) crossed at the 3rd attempt: run-ins stalled on heading (64 / 66 blocked frames, facing maxError 179.8):
    // ORBIT's LookSystem.Update turns every agent's BotSteering toward a point 1.5 m ahead on ORBIT's route at 540 deg/s, and
    // it is not the paused movement update. The look guard refuses other look writers while BT holds a general bot. And no
    // general bot was eligible for 8 of 16 minutes with no reason logged: the candidates' reasons are counted now.
    Check(BotTraversal.CoreV2.Agent.LookGuardPolicy.Refuse(false, true) && !BotTraversal.CoreV2.Agent.LookGuardPolicy.Refuse(true, true) &&
          !BotTraversal.CoreV2.Agent.LookGuardPolicy.Refuse(false, false) && !BotTraversal.CoreV2.Agent.LookGuardPolicy.Refuse(true, false),
        "RC173c: a look write is refused only while BT holds a general bot's body and BT itself is not writing it");
    // simulated: 60 fps, BT turns the body toward the link (Face + TurnBody 360 deg/s), ORBIT writes its route look each frame
    // (90 degrees off the link, 540 deg/s); without the guard the steering target alternates, with it BT's target holds
    float SimHeading49(bool guard)
    {
        float heading = 70f, target = 0f, orbitTarget = 90f, dt = 1f / 60f;
        for (int f = 0; f < 90; f++)
        {
            float steer = target;                                                                     // BT's Face (passes the guard)
            if (!BotTraversal.CoreV2.Agent.LookGuardPolicy.Refuse(false, guard)) steer = orbitTarget;  // ORBIT writes after BT
            float err = steer - heading;
            heading += Math.Sign(err) * Math.Min(Math.Abs(err), 540f * dt);                            // BotSteering turns at the last writer's target
            float btErr = target - heading;
            heading += Math.Sign(btErr) * Math.Min(Math.Abs(btErr), 360f * dt);                       // TurnBody toward the link
        }
        return Math.Abs(heading - target);
    }
    float with49 = SimHeading49(true), without49 = SimHeading49(false);
    Check(with49 < 1f && without49 > 20f,
        "RC173c: simulated 1.5 s run-in at 60 fps - with the guard the body faces the link (error " + Math.Round(with49, 1) + " deg), without it ORBIT's route look keeps it off (error " + Math.Round(without49, 1) + " deg)");
    // candidates
    var gp49 = typeof(BotTraversal.CoreV2.Host.GeneralBotPolicy);
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, false, 40f, 150f) == null &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(false, true, false, false, false, false, 40f, 150f) == "dead" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, true, false, false, false, 40f, 150f) == "pitFollower" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, true, false, false, 40f, 150f) == "testBot" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, true, false, 40f, 150f) == "infected" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, false, false, false, false, false, 40f, 150f) == "inactive" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, true, 40f, 150f) == "dormant" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, false, 151f, 150f) == "far" &&   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, false, float.NaN, 150f) == "far",   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
        "RC173c: every bot that is not a general bot has one reason (dead, PIT follower, test bot, infected, inactive, ORBIT dormant, beyond 150 m)");
    bool same49 = true;
    foreach (bool a49 in new[] { true, false }) foreach (bool b49 in new[] { true, false }) foreach (bool c49 in new[] { true, false })
    foreach (bool d49 in new[] { true, false }) foreach (bool e49 in new[] { true, false }) foreach (bool f49 in new[] { true, false })
    foreach (float g49 in new[] { 10f, 150f, 150.1f, float.NaN })
        same49 &= BotTraversal.CoreV2.Host.GeneralBotPolicy.Candidate(a49, b49, c49, d49, e49, f49, g49, 150f) == (BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(a49, b49, c49, d49, e49, f49, g49, 150f) == null);   // RC173e migration: the range is an argument now (F12 07c); 150 m = RC173 - RC173d (GeneralBotPolicy.LegacyRangeMetres)
    Check(same49, "RC173c: Candidate is exactly 'no rejection reason' over all 256 input combinations (RC173's eligibility unchanged)");
    // pins
    string lg49 = Read("CoreV2", "Agent", "LookGuard.cs"), md49 = Read("CoreV2", "Agent", "MotionDriver.cs"), ah49 = Read("CoreV2", "Agent", "AgentHost.cs");
    string gb49 = Read("CoreV2", "Host", "GeneralBots.cs"), pl49 = Read("BotTraversalPlugin.cs");
    Check(lg49.Contains("nameof(BotSteering.LookToDirection), new[] { typeof(Vector3), typeof(float) }") && lg49.Contains("nameof(BotSteering.LookToDirection), new[] { typeof(Vector3) }") &&
          lg49.Contains("nameof(BotSteering.LookToPoint), new[] { typeof(Vector3), typeof(float) }") && lg49.Contains("nameof(BotSteering.LookToMovingDirection)") &&
          lg49.Contains("nameof(BotSteering.LookToPathDestPoint)") && lg49.Contains("priority = Priority.First") &&
          !lg49.Contains("\"Orbit") && !lg49.Contains("\"SAIN") && !System.Text.RegularExpressions.Regex.IsMatch(lg49, "\"\\d+\\.\\d+(\\.\\d+)*\""),
        "RC173c: the look guard patches EFT's BotSteering look entry points (both overloads), no SAIN / ORBIT name or version");
    // RC173i migration: with no agent and no running follower the prefix is two count checks (was "if (AgentHost.Count == 0 || btWriting > 0) return true;")
    Check(lg49.Contains("bool agents = AgentHost.Count > 0, runFacing = Diagnostics.MotionQuality.AnyRunFacing;") && lg49.Contains("if (!agents && !runFacing) return true;") && System.Text.RegularExpressions.Regex.IsMatch(lg49, @"catch\s*\{\s*return true;\s*\}") &&
          md49.Contains("using (LookGuard.Writing())") && ah49.Contains("internal static bool HoldsGeneralBody(BotOwner bot)") &&
          ah49.Contains("a.HoldsBody && a.General") && ah49.Contains("lookGuard = LookGuard.Summary(),") && ah49.Contains("LookGuard.ResetRaid();") &&
          pl49.Contains("LookGuard.Install(new HarmonyLib.Harmony(\"bottraversal.lookguard\"));"),
        "RC173c: no agent - one count check; BT's own Face passes; only a held general bot is guarded; a failure lets the write through; installed at load, reset per raid, in the summary");
    Check(gb49.Contains("string why = GeneralBotPolicy.Rejection(") && gb49.Contains("candidates = new { ai = LastAi, picked = LastPicked, cutBeyondNearest = LastCut, rejected = new Dictionary<string, int>(LastRejected) }") &&
          gb49.Contains("lookGuard = LookGuard.Summary(),"),
        "RC173c: v2.general.summary counts the AI bots, the picked ones, the cut beyond the nearest 16 and the reasons of the others");
    var rm49 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173d migration: V2-RC173c-SPT416 / 1.0.1+RC173c.SPT416 -> V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm49.Success && rm49.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && pl49.Contains("loaded: V2-RC175a-SPT416"),
        "RC173c: the release marker, the startup label and the assembly version name RC173c");
    string rt49 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt49.Contains("RC173c") && !rt49.Contains("LookGuard"), "RC173c: no feature logic in FollowerTraversalTestRuntime");
    _ = gp49;
}
{
    // 50. RC173d: raid 20261118-230254 (Customs) - the PIT followers never took the double-plank WalkThrough (#198 up 181
    // native successes, #199 down 128) in either direction: it climbs 3.5 m over 6.8 m and the Walk span gate allowed 3 m,
    // so the link was never published and the trail refused the player's crossings ("spanImplausible", legacy 266 / 267)
    // and chased the 46 - 59 m way round. And EFT's patrol-status setter (PIT's peace change) stopped the running
    // followers every 1.5 - 2 s after a fight (28 brakes).
    var pp50 = typeof(BotTraversal.CoreV2.Knowledge.PublishPolicy);
    bool Span50(float planar, float dy) => BotTraversal.CoreV2.Knowledge.PublishPolicy.SpanPlausible(BotTraversal.CoreV2.Knowledge.EdgeClass.Walk, planar, dy);
    Check(Span50(6.83f, 3.53f) && Span50(6.83f, -3.57f) && Span50(5.22f, 2.9f),
        "RC173d: the double-plank WalkThrough (6.8 m, up 3.5 m / down 3.6 m) is a plausible Walk span both ways");
    Check(Span50(10f, 3f) && Span50(2f, 3f) && Span50(15f, 0f) && !Span50(15.1f, 0f) && !Span50(4f, 3.5f) && !Span50(10f, 6.1f) &&
          !Span50(3f, -4f) && !Span50(float.NaN, 1f) && !Span50(5f, float.NaN),
        "RC173d: up to 3 m any Walk span up to 15 m stays plausible (as before); above 3 m only a walkable ramp (<= 6 m, <= 0.75 m per metre)");
    bool same50 = true;
    foreach (float pl in new[] { 0.5f, 2f, 4f, 8f, 15f, 16f }) foreach (float dy in new[] { -3f, -1f, 0f, 1f, 2.5f, 3f })
        same50 &= Span50(pl, dy) == (pl <= 15f && Math.Abs(dy) <= 3f);
    same50 &= !Span50(4f, 3.01f) && !Span50(8f, -6.5f) && !Span50(16f, 4f);   // steeper than 0.75, taller than 6 m, longer than 15 m
    foreach (var c in new[] { BotTraversal.CoreV2.Knowledge.EdgeClass.Drop, BotTraversal.CoreV2.Knowledge.EdgeClass.VaultClimb, BotTraversal.CoreV2.Knowledge.EdgeClass.Jump })
        foreach (float pl in new[] { 1f, 4f, 7f, 9f }) foreach (float dy in new[] { -12f, -4f, 0f, 3f, 3.5f })
        {
            bool expect = c == BotTraversal.CoreV2.Knowledge.EdgeClass.Drop ? pl <= 8f && dy <= 0.5f && dy >= -12f
                        : c == BotTraversal.CoreV2.Knowledge.EdgeClass.VaultClimb ? pl <= 4f && dy <= 3f && dy >= -4f
                        : pl <= 9f && Math.Abs(dy) <= 3f;
            same50 &= BotTraversal.CoreV2.Knowledge.PublishPolicy.SpanPlausible(c, pl, dy) == expect;
        }
    Check(same50, "RC173d: every Walk span within 3 m and every Drop / Vault / Climb / Jump span is judged exactly as in RC173c");
    string tp50 = Read("CoreV2", "Follow", "TrailPolicy.cs");
    Check(tp50.Contains("if (!PublishPolicy.SpanPlausible(e.Class, span.PlanarLength, span.Y)) return \"spanImplausible\";"),
        "RC173d: the followers' trail uses the same span rule as the published graph (a crossing the player made on the planks is a trail step)");
    // patrol-status stop
    Check(BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, null, true, 4.5f, 12f, 5f),
        "RC173d: a running Core v2 PIT follower (4.5 m/s, the player 12 m away running) is not stopped by a patrol-status change");
    Check(!BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(false, true, null, null, true, 4.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, false, null, null, true, 4.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, "medical", null, true, 4.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, "command:Hold", null, true, 4.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, "combat", true, 4.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, null, false, 4.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, null, true, 0.5f, 12f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, null, true, 4.5f, 3f, 5f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, null, true, 4.5f, 12f, 0.2f) &&
          !BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, true, null, null, true, float.NaN, 12f, 5f),
        "RC173d: every other stop goes through - not a patrol-status change, not a Core v2 follower, healing / a command, a fight, no path, standing, near the player, the player standing");
    // simulated: the follower runs 10 s at 5 m/s after the player; a patrol-status stop every 1.75 s costs 1.2 s of
    // acceleration each (EFT's run-up) - with the guard it keeps running
    float Run50(bool guard)
    {
        float dist = 0f, speed = 5f, dt = 0.05f, nextStop = 1.75f;
        for (float t = 0f; t < 10f; t += dt)
        {
            if (t >= nextStop) { nextStop += 1.75f; if (!BotTraversal.CoreV2.Follow.PatrolStopPolicy.Refuse(true, guard, null, null, true, speed, 12f, 5f)) speed = 0f; }
            speed = Math.Min(5f, speed + 5f / 1.2f * dt);
            dist += speed * dt;
        }
        return dist;
    }
    float g50 = Run50(true), n50 = Run50(false);
    Check(g50 > 49f && n50 < 40f, "RC173d: simulated 10 s run after the player - " + Math.Round(g50, 1) + " m with the guard, " + Math.Round(n50, 1) + " m stopped by every patrol-status change");
    // pins
    string sg50 = Read("CoreV2", "Follow", "PatrolStopGuard.cs"), pd50 = Read("CoreV2", "Follow", "PitTrailDriver.cs"), pl50 = Read("BotTraversalPlugin.cs");
    string mt50 = Read("CoreV2", "Diagnostics", "MotionTelemetry.cs"), tg50 = Read("CoreV2", "Knowledge", "TraversalGraph.cs");
    Check(sg50.Contains("AccessTools.PropertySetter(typeof(PatrollingData), nameof(PatrollingData.Status))") &&
          sg50.Contains("AccessTools.Method(typeof(BotOwner), nameof(BotOwner.StopMove), Type.EmptyTypes)") &&
          !sg50.Contains("\"pitTeam") && !sg50.Contains("\"SAIN") && !sg50.Contains("\"Orbit") && !Regex.IsMatch(sg50, "\"\\d+\\.\\d+(\\.\\d+)*\"") &&
          Regex.IsMatch(sg50, @"catch\s*\{\s*return true;\s*\}") && sg50.Contains("if (statusDepth == 0 || !PitTrailDriver.Any) return true;"),
        "RC173d: the patrol stop guard hooks EFT's own status setter and StopMove (no PIT / SAIN / ORBIT name or version); outside a status change one check; a failure lets the stop through");
    Check(pd50.Contains("internal static bool PatrolStopRefusable(BotOwner bot)") && pd50.Contains("if (!Tracks(bot)) return false;") &&
          pd50.Contains("PatrolStopGuard.ResetRaid();") && pd50.Contains("patrolStops = PatrolStopGuard.Summary()") &&
          pl50.Contains("PatrolStopGuard.Install(new HarmonyLib.Harmony(\"bottraversal.patrolstop\"));"),
        "RC173d: only Core v2 PIT followers tracked by the trail driver; installed at load, reset per raid, counted in v2.pit.summary");
    Check(mt50.Contains("body = BodyAt(track.Bot)") && mt50.Contains("aiming,") && mt50.Contains("lookVsMoveDeg") && mt50.Contains("nearestBody"),
        "RC173d: a stall records the body (aiming, mover block / no sprint, look against movement, the nearest body)");
    Check(tg50.Contains("WalkRampMaxRise = 6f, WalkRampMaxSlope = 0.75f"), "RC173d: the walked ramp limits (6 m, 0.75 m per metre)");
    var rm50 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173e migration: V2-RC173d-SPT416 / 1.0.1+RC173d.SPT416 -> V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm50.Success && rm50.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && pl50.Contains("loaded: V2-RC175a-SPT416"),
        "RC173d: the release marker, the startup label and the assembly version name RC173d");
    string rt50 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt50.Contains("RC173d") && !rt50.Contains("PatrolStop"), "RC173d: no feature logic in FollowerTraversalTestRuntime");
    _ = pp50;
}
{
    // 51. RC173e: raid 20261119-111236 (Customs, the bridge) - the player's chain there is DropDown #94 onto a narrow
    // ledge (y 4.1 -> 3.6 / 3.75), WalkThrough #258, DropDown #300 / #305 to the ground (y 0.73 / 0.85). Both followers
    // fell past the ledge to that ground, 0.2 - 0.8 m from where the chain ended: "landingInvalid" (3 m under the settle
    // point) - Chris was teleported back to the top (3126.7 s) and chased the 56 - 62 m way round; at 3332 - 3341 s both were
    // sent back up toward the WalkThrough's entry (walls head-on, Ghost teleported). And the user: the general bots should
    // use the links on the whole map, not within 150 m (11 - 19 of 15 - 23 AI bots were "far").
    var dp51 = typeof(DropPolicy);
    // a simulated drop off the ledge's edge: staging y 4.1, settle y 3.6 (the ledge), the ground at y 0.61
    (string failure, ExecutorStatus status, bool below) Drop51(bool lowerOk, float floorY, float lateral)
    {
        var st = DropPolicy.Begin(0f, 4.1f, 0f);
        float t = 0f, x = 0f, y = 4.1f, vy = 0f, dt = 0.02f;
        while (t < 6f)
        {
            t += dt; x += 1.5f * dt;
            float floor = x < 0.3f ? 4.1f : floorY;
            bool grounded;
            if (y > floor + 1e-4f) { vy -= 9.81f * dt; y += vy * dt; grounded = false; if (y <= floor) { y = floor; vy = 0f; grounded = true; } }
            else { y = floor; vy = 0f; grounded = true; }
            bool below = DropPolicy.BelowSettle(y, 3.6f);
            var r = DropPolicy.Step(ref st, new DropPolicy.Input
            {
                Now = t, Along = Math.Min(x, 1.3f), Lateral = lateral, Length = 1.25f, BodyY = y, StagingY = 4.1f, SettleY = 3.6f,
                Grounded = grounded, VerticalSpeed = vy, BlockedByBody = false, LowerLanding = grounded && below && lowerOk
            });
            if (r.Status != ExecutorStatus.Running) return (r.Failure, r.Status, r.LandedBelow);
        }
        return ("none", ExecutorStatus.Running, false);
    }
    var old51 = Drop51(false, 0.61f, 0.3f);
    var new51 = Drop51(true, 0.61f, 0.3f);
    Check(old51.failure == "landingInvalid" && new51.status == ExecutorStatus.Completed && new51.below,
        "RC173e: the drop past the ledge to the ground where the chain ended was landingInvalid (" + old51.failure + "), now a crossing on the floor below");
    var ledge51 = Drop51(true, 3.6f, 0.3f);
    var side51 = Drop51(true, 3.6f, 1.6f);
    Check(ledge51.status == ExecutorStatus.Completed && !ledge51.below && side51.failure == "landingInvalid",
        "RC173e: a landing at the settle point completes as before; one beyond the landing corridor at that height stays landingInvalid");
    Check(DropPolicy.LowerLandingAccepted(true, false, 3f, 0f, 1.2f) &&
          DropPolicy.LowerLandingAccepted(false, true, 3f, 0.5f, 1.2f) && DropPolicy.LowerLandingAccepted(false, true, 5f, 1.25f, 1.2f) &&
          !DropPolicy.LowerLandingAccepted(false, true, 5.1f, 0.5f, 1.2f) && !DropPolicy.LowerLandingAccepted(false, true, 3f, 1.3f, 1.2f) &&
          !DropPolicy.LowerLandingAccepted(false, false, 3f, 0.5f, 1.2f) && !DropPolicy.LowerLandingAccepted(false, true, float.NaN, 0.5f, 1.2f) &&
          DropPolicy.LowerFloorMaxMetres == 5f && DropPolicy.BelowSettle(2.09f, 3.6f) && !DropPolicy.BelowSettle(2.1f, 3.6f),
        "RC173e: a lower landing counts where the chain ended, or on the plain NavMesh in the landing corridor at most 5 m below the settle point - nothing else");
    // the chain at 3327 - 3328 s (episodes 14 - 16, chain 12) and 3119 - 3120 s (episodes 3 - 5, chain 1)
    TrailEpisode Ep51(int id, int chain, int start, int end, float sx, float sy, float sz, float ex, float ey, float ez) => new TrailEpisode
    { EpisodeId = id, ChainId = chain, StartSeq = start, EndSeq = end, Kind = "x", RawStart = new V3(sx, sy, sz), RawEnd = new V3(ex, ey, ez),
      Entry = new V3(sx, sy, sz), Exit = new V3(ex, ey, ez) };
    var chain51 = new List<TrailEpisode>
    {
        Ep51(3, 1, 2687, 2689, 354.52f, 4.13f, -130.59f, 354.59f, 3.75f, -131.59f),
        Ep51(4, 1, 2687, 2694, 354.31f, 3.87f, -131.51f, 354.55f, 3.46f, -132.74f),
        Ep51(5, 1, 2692, 2698, 354.52f, 3.62f, -132.09f, 354.53f, 0.73f, -133.51f),
        Ep51(14, 12, 3538, 3540, 354.32f, 4.12f, -130.49f, 354.47f, 3.6f, -131.72f),
        Ep51(15, 12, 3538, 3542, 354.31f, 3.87f, -131.51f, 354.55f, 3.46f, -132.74f),
        Ep51(16, 12, 3545, 3550, 354.65f, 3.52f, -132.77f, 354.89f, 0.85f, -134.21f),
    };
    Check(TrailPolicy.ChainLandedAt(chain51, 0, new V3(354.5f, 0.71f, -133.67f)) == 2 &&
          TrailPolicy.ChainLandedAt(chain51, 3, new V3(354.32f, 0.61f, -133.71f)) == 5 &&
          TrailPolicy.ChainLandedAt(chain51, 3, new V3(354.38f, 0.64f, -133.84f)) == 5,
        "RC173e: Chris (3124.7 s, 3332.6 s) and Ghost (3336.9 s) landed where the chain's last DropDown ended - the steps in between are done");
    Check(TrailPolicy.ChainLandedAt(chain51, 0, new V3(354.5f, 3.57f, -131.94f)) == 1 &&
          TrailPolicy.ChainLandedAt(chain51, 3, new V3(354.0f, 0.6f, -131.0f)) == -1 &&
          TrailPolicy.ChainLandedAt(chain51, 3, new V3(354.47f, 3.6f, -131.72f)) == 4 &&
          TrailPolicy.ChainLandedAt(chain51, 5, new V3(354.89f, 0.85f, -134.21f)) == -1 &&
          TrailPolicy.ChainLandedAt(chain51, -1, new V3(354.89f, 0.85f, -134.21f)) == -1 &&
          TrailPolicy.ChainLandedAt(chain51, 3, new V3(float.NaN, 0.85f, -134.21f)) == -1,
        "RC173e: on the ledge (Ghost 3122.1 s, and at #94's end in chain 12) only the WalkThrough's end counts; away from every later end, after the last step or with no position: nothing skipped");
    var solo51 = new List<TrailEpisode> { Ep51(7, 0, 100, 110, 0f, 0f, 0f, 5f, 0f, 0f), Ep51(8, 0, 111, 120, 5f, 0f, 0f, 9f, 0f, 0f),
                                          Ep51(9, 2, 130, 140, 20f, 0f, 0f, 25f, 0f, 0f), Ep51(10, 3, 141, 150, 25f, 0f, 0f, 29f, -2f, 0f) };
    Check(TrailPolicy.ChainLandedAt(solo51, 0, new V3(9f, 0f, 0f)) == -1 && TrailPolicy.ChainLandedAt(solo51, 2, new V3(29f, -2f, 0f)) == -1,
        "RC173e: demonstrations without a chain id, or of another chain, are never skipped");
    // the whole map
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultRangeMetres == 0f && BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultMaxBots == 40 &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.InRange(1800f, 0f) && BotTraversal.CoreV2.Host.GeneralBotPolicy.InRange(150f, 150f) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.InRange(150.1f, 150f) && !BotTraversal.CoreV2.Host.GeneralBotPolicy.InRange(float.NaN, 0f) &&
          !BotTraversal.CoreV2.Host.GeneralBotPolicy.InRange(float.PositiveInfinity, 0f) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, false, 900f, 0f) == null &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, false, 900f, 500f) == "far" &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, true, 900f, 0f) == "dormant",
        "RC173e: F12 07c range 0 (default) is the whole map; a set range still cuts; ORBIT-dormant bots stay out");
    Check(BotTraversal.CoreV2.Host.GeneralBotPolicy.BotLimit(40) == 40 && BotTraversal.CoreV2.Host.GeneralBotPolicy.BotLimit(2) == 8 &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.BotLimit(500) == 64 &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.LeakScanRange(false, 0f) == 150f && float.IsPositiveInfinity(BotTraversal.CoreV2.Host.GeneralBotPolicy.LeakScanRange(true, 0f)) &&
          BotTraversal.CoreV2.Host.GeneralBotPolicy.LeakScanRange(true, 100f) == 150f && BotTraversal.CoreV2.Host.GeneralBotPolicy.LeakScanRange(true, 600f) == 600f,
        "RC173e: F12 07d limit within 8 - 64 (default 40); the leak scan watches as far as the general bots (at least 150 m)");
    // simulated Customs refresh: 23 AI bots, 4 within 150 m (the raid's typical 'far' 19 of 23)
    float[] d51 = { 40f, 90f, 120f, 145f, 180f, 220f, 260f, 300f, 340f, 380f, 420f, 470f, 510f, 560f, 600f, 650f, 700f, 760f, 820f, 880f, 940f, 1000f, 1100f };
    int Picked51(float range, int limit) { int n = 0; foreach (float d in d51) if (BotTraversal.CoreV2.Host.GeneralBotPolicy.Rejection(true, true, false, false, false, false, d, range) == null) n++; return Math.Min(n, limit); }
    int was51 = Picked51(150f, 16), now51 = Picked51(BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultRangeMetres, BotTraversal.CoreV2.Host.GeneralBotPolicy.BotLimit(BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultMaxBots));
    Check(was51 == 4 && now51 == 23, "RC173e: simulated Customs refresh - " + was51 + " of 23 AI bots had links (150 m, 16), now " + now51 + " (whole map, 40)");
    // pins
    string th51 = Read("CoreV2", "Follow", "TrailHost.cs"), dx51 = Read("CoreV2", "Agent", "DropExecutor.cs"), ar51 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    string gb51 = Read("CoreV2", "Host", "GeneralBots.cs"), ch51 = Read("CoreV2", "Host", "CoreV2Host.cs"), pl51 = Read("BotTraversalPlugin.cs"), ah51 = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(th51.Contains("SkipLandedSteps(bot, f, body, now);   // RC173e") &&
          th51.IndexOf("SkipLandedSteps(bot, f, body, now);", StringComparison.Ordinal) < th51.IndexOf("int previousEpisode = f.LastCrossedEpisode;", StringComparison.Ordinal) &&
          th51.Contains("Runtime.WriteDiagnosticsV2Event(\"v2.trail.landedAhead\"") && th51.Contains("internal static bool LandedAhead(BotOwner bot, int edgeId, Vector3 body)"),
        "RC173e: after a crossing the trail first moves past the chain steps the body landed beyond (v2.trail.landedAhead)");
    Check(dx51.Contains("LowerLanding = grounded && lowerLanding != null && DropPolicy.BelowSettle(pos.y, end.y) && lowerLanding(pos, lateral, length)") &&
          ar51.Contains("private bool LowerLandingOk(Vector3 body, float lateral, float length)") && ar51.Contains("DropPolicy.LowerLandingAccepted(chainEnd,") &&
          ah51.Contains("drop.Tick(player, now, blockedNow, lowerLanding ?? (lowerLanding = LowerLandingOk), out dir)") && ah51.Contains("landing = edgeClass == EdgeClass.Drop ? drop.Completion : null"),
        "RC173e: the Drop executor asks the lower-floor check only grounded under the settle window (one cached delegate); the result records the landing");
    Check(gb51.Contains("infected, MoverAdapters.IsDormant(b), d, range);") && gb51.Contains("for (int i = 0; i < Scratch.Count && i < limit; i++)") &&
          gb51.Contains("maxDistance = RangeMetres, wholeMap = RangeMetres <= 0f") && ch51.Contains("GeneralBotPolicy.LeakScanRange(GeneralBots.On, GeneralBots.RangeMetres)") &&
          // RC173e1 migration: the key "07c ... 0 = 整張地圖" held '=', which BepInEx refuses (Config.Bind threw in Awake) -> "0 為整張地圖"
          pl51.Contains("\"07c 一般 Bot 範圍（公尺，0 為整張地圖）\", global::BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultRangeMetres") &&
          pl51.Contains("\"07d 一般 Bot 同時上限\", global::BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultMaxBots"),
        "RC173e: the general bots use the F12 range (whole map by default) and limit; v2.general.summary reports them; the leak scan follows");
    var rm51 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173e1 migration: V2-RC173e-SPT416 / 1.0.1+RC173e.SPT416 -> V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm51.Success && rm51.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && pl51.Contains("loaded: V2-RC175a-SPT416"),
        "RC173e: the release marker, the startup label and the assembly version name RC173e");
    string rt51 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(!rt51.Contains("RC173e") && !rt51.Contains("LowerLandingAccepted") && !rt51.Contains("ChainLandedAt") && !rt51.Contains("LeakScanRange"), "RC173e: no feature logic in FollowerTraversalTestRuntime");
    _ = dp51;
}
{
    // 52. RC173e1: RC173e did not start. Its F12 key "07c 一般 Bot 範圍（公尺，0 = 整張地圖）" held '=', which BepInEx refuses
    // in a config key (ConfigDefinition._invalidConfigChars: = \n \t \\ " ' [ ]); Config.Bind threw in Awake, BepInEx logged
    // nothing, and everything after it never ran - 07d - 11, the F12 test tools, every Harmony patch, the diagnostics log.
    // No offline check ran BepInEx's own rule: every config section and key in the plugin is checked here.
    char[] bad52 = { '=', '\n', '\t', '\\', '"', '\'', '[', ']' };
    string pl52 = Read("BotTraversalPlugin.cs");
    var keys52 = new List<string>();
    foreach (Match m in Regex.Matches(pl52, @"Config\.Bind\(\s*(?:""((?:[^""\\]|\\.)*)""|section)\s*,\s*""((?:[^""\\]|\\.)*)"""))
    {
        if (m.Groups[1].Success) keys52.Add(Regex.Unescape(m.Groups[1].Value));
        keys52.Add(Regex.Unescape(m.Groups[2].Value));
    }
    foreach (Match m in Regex.Matches(pl52, @"const string section = ""([^""]*)"";")) keys52.Add(m.Groups[1].Value);
    foreach (Match m in Regex.Matches(pl52, @"new ConfigDefinition\(""([^""]*)"",\s*""([^""]*)""\)")) { keys52.Add(m.Groups[1].Value); keys52.Add(m.Groups[2].Value); }
    var badKeys52 = keys52.Where(k => k.Length == 0 || k.IndexOfAny(bad52) >= 0 || k != k.Trim()).ToList();
    Check(keys52.Count >= 34 && badKeys52.Count == 0,
        "RC173e1: all " + keys52.Count + " F12 config sections / keys pass BepInEx's rule (no = \\n \\t \\\\ \" ' [ ], not empty, no outer spaces)" +
        (badKeys52.Count > 0 ? " - bad: " + string.Join(" | ", badKeys52) : ""));
    Check(!keys52.Contains("07c 一般 Bot 範圍（公尺，0 = 整張地圖）") && keys52.Contains("07c 一般 Bot 範圍（公尺，0 為整張地圖）") && keys52.Contains("07d 一般 Bot 同時上限"),
        "RC173e1: the 07c key no longer holds '='; 07c and 07d are bound");
    Check(pl52.Contains("try { Startup(); }") && pl52.Contains("Logger.LogError(\"[BT] Bot Traversal start-up failed - the mod is not running: \" + e);") &&
          Regex.IsMatch(pl52, @"private void Awake\(\)\s*\{\s*Core\.Logger\.Instance = Logger;\s*try \{ Startup\(\); \}"),
        "RC173e1: a start-up failure is written to LogOutput.log (it was silent)");
    var rm52 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173f migration: V2-RC173e1-SPT416 / 1.0.1+RC173e1.SPT416 -> V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416; RC173g migration: -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm52.Success && rm52.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && pl52.Contains("loaded: V2-RC175a-SPT416"),
        "RC173e1: the release marker, the startup label and the assembly version name RC173e1");
}
{
    // 53. RC173f (raid 20261119-143334-043, bigmap g2). Three general causes, each fixed for every link, not per link:
    //  - the slope WalkThrough -> Vault #126: every follower and general bot arrived running along the line 0.33 - 0.38 m
    //    before the raw start and was sent 1.2 m back for its lead-in (turned round, walked back, turned again);
    //  - the bridge DropDown #94: its legacy record was disabled when the player landed off the NavMesh, the trail treated
    //    that as "held" and both followers ran a 57 m detour instead of the 9 m trail (#303 / #302 the same);
    //  - the detour walked the plain NavMesh away from the link route and the watchdog teleported both for wrongDirection.
    Check(RollingStartPolicy.Vault(-0.38f, 0.07f, 0.2f, 2.53f, 1.2f) && RollingStartPolicy.Vault(-0.33f, 0.25f, 12.6f, 2.75f, 1.2f) &&
          RollingStartPolicy.Vault(-0.34f, 0.0f, 0.3f, 2.79f, 1.2f) && RollingStartPolicy.Vault(-0.38f, 0.05f, 1.6f, 2.61f, 1.2f),
        "RC173f: Vault #126 (Ghost 1151.6 s, Chris 1152.5 s, 675 s; raid 20261118-230254 309 s) runs straight into the run-in - no turn-round walk-back");
    Check(!RollingStartPolicy.Vault(-1.48f, 1.3f, 81.5f, 2.44f, 1.2f) && !RollingStartPolicy.Vault(-0.38f, 0.07f, 30f, 2.5f, 1.2f) &&
          !RollingStartPolicy.Vault(-0.38f, 0.6f, 0.2f, 2.5f, 1.2f) && !RollingStartPolicy.Vault(-0.38f, 0.07f, 0.2f, 0.5f, 1.2f) &&
          !RollingStartPolicy.Vault(-0.2f, 0.07f, 0.2f, 2.5f, 1.2f) && !RollingStartPolicy.Vault(0.05f, 0.0f, 0.2f, 2.5f, 1.2f) &&
          !RollingStartPolicy.Vault(-0.2f, 0.0f, 0.2f, 2.5f, 0f) && !RollingStartPolicy.Vault(-0.8f, 0.0f, 0.2f, 2.5f, 1.2f) &&
          !RollingStartPolicy.Vault(float.NaN, 0.0f, 0.2f, 2.5f, 1.2f) && !RollingStartPolicy.Vault(-0.38f, 0.0f, 0.2f, float.NaN, 1.2f),
        "RC173f: the lead-in stays for what it is for - off the line (#154 at 206 s), turned away, slow, inside / past the trigger window, a standing Climb, no walk-back to save, unknown values");
    float f053 = RollingStartPolicy.VaultRunInForward0(-0.38f);
    var e053 = new VaultClimbPolicy.Entry { Distance = 0.3f, Forward = -0.24f, Lateral = 0.07f, Heading = 0.2f, Rise = 0f, ForwardGain = -0.24f - f053,
                                            Grounded = true, Transition = false, RunState = true, Sprinting = false };
    Check(Math.Abs(f053 - (-0.38f - VaultClimbPolicy.ForwardEvidence)) < 1e-5f && VaultClimbPolicy.Block(false, e053, 0.75f) == null,
        "RC173f: a rolling run-in counts the motion already seen as its forward evidence (the entry is acquired at the trigger frontier)");
    Check(RollingStartPolicy.Jump(true, -1.0f, 0.1f, 0.99f, 0.98f, 3.5f, false, true, 2.4f) && RollingStartPolicy.Jump(false, -1.0f, 0.1f, 0.99f, 0.98f, 2.6f, true, false, 1.6f) &&
          !RollingStartPolicy.Jump(true, -1.0f, 0.1f, 0.99f, 0.98f, 3.5f, true, false, 2.4f) && !RollingStartPolicy.Jump(false, -0.3f, 0.1f, 0.99f, 0.98f, 3.0f, true, false, 1.6f) &&
          !RollingStartPolicy.Jump(false, -1.0f, 0.1f, 0.99f, 0.98f, 1.5f, true, false, 1.6f) && !RollingStartPolicy.Jump(false, -1.0f, 0.1f, 0.9f, 0.98f, 3.0f, true, false, 1.6f) &&
          !RollingStartPolicy.Jump(false, -1.0f, 0.5f, 0.99f, 0.98f, 3.0f, true, false, 1.6f) && !RollingStartPolicy.Jump(false, -2.0f, 0.1f, 0.99f, 0.98f, 3.0f, true, false, 1.6f),
        "RC173f: the same rule for a Jump - running along the line in the jump's gait (Sprint for a Sprint jump), facing it, before the takeoff window");
    Check(RollingStartPolicy.FreeMiss(true, false) && !RollingStartPolicy.FreeMiss(true, true) && !RollingStartPolicy.FreeMiss(false, false),
        "RC173f: a rolling start's first miss walks back as before without using up a correction (never worse than the walk-back)");
    string vx53 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs"), jx53 = Read("CoreV2", "Agent", "JumpExecutor.cs");
    Check(vx53.Contains("Rolling = RollingStartPolicy.Vault(Forward, Lateral, Heading, SpeedAlong, LeadInLength);") &&
          vx53.Contains("Enter(!Rolling && VaultClimbPolicy.NeedsLeadIn(Forward, Lateral, LeadInLength) ? VaultPhase.LeadIn : VaultPhase.RunIn, pos, now);") &&
          vx53.Contains("if (Rolling) runInForward0 = RollingStartPolicy.VaultRunInForward0(Forward);") &&
          vx53.Contains("if (RollingStartPolicy.FreeMiss(Rolling, RollingMissed)) RollingMissed = true;") &&
          jx53.Contains("Rolling = RollingStartPolicy.Jump(sprintJump, Forward, Lateral, FacingDot, HeadingDot, StartSpeedAlong,") &&
          // RC173s migration: a Jump always starts with the run-up from where the body stands and a miss never walks back, so no
          // lead-in and no free miss (JumpForwardPolicy rules 1 and 4); the rolling verdict is still traced
          jx53.Contains("Enter(JumpPhase.RunUp, pos, now);") && !jx53.Contains("? JumpPhase.LeadIn : JumpPhase.RunUp") &&
          !jx53.Contains("RollingStartPolicy.FreeMiss(") &&
          Read("CoreV2", "Agent", "AgentVault.cs").Contains("rolling = vault.Rolling, rollingMissed = vault.RollingMissed, speedAlong = Math.Round(vault.SpeedAlong, 2)") &&
          Read("CoreV2", "Agent", "AgentJump.cs").Contains("rolling = jump.Rolling, rollingMissed = jump.RollingMissed,"),
        "RC173f: both executors start rolling from the pure rule and trace it (rolling, rollingMissed, speedAlong)");
    // held records
    Check(!TrailPolicy.HoldRefuses(true, true, 57.5f, 9.2f) && !TrailPolicy.HoldRefuses(true, true, 58.1f, 9.7f) &&
          !TrailPolicy.HoldRefuses(true, false, float.NaN, 11.3f) && !TrailPolicy.HoldRefuses(true, true, 54.0f, 16.2f) && !TrailPolicy.HoldRefuses(true, true, 57.4f, 16.0f),
        "RC173f: #94 (1171 s, 57.5 / 58.1 m plain vs 9.2 / 9.7 m trail), #303 (1218 s, plain incomplete / 54 m) and #302 (1299 s, 57.4 m) are crossed - the plain NavMesh does not walk them");
    Check(TrailPolicy.HoldRefuses(true, true, 3.0f, 2.5f) && TrailPolicy.HoldRefuses(true, true, 16.2f * 1.3f + 4.9f, 16.2f) &&
          !TrailPolicy.HoldRefuses(false, true, 3.0f, 2.5f),
        "RC173f: a held stair DropDown the plain NavMesh walks stays held (what the audit holds it for); an unheld record is never refused here");
    string th53 = Read("CoreV2", "Follow", "TrailHost.cs");
    Check(th53.Contains("if (Runtime.LeaderEpisodeHeld(ep.EdgeId) && !HeldCrossable(bot, f, ep, chainFrom, plainComplete, plainLength, trailLength)) { refused = \"learningAuditHeld\"; return null; }") &&
          th53.Contains("if (TrailPolicy.HoldRefuses(true, plainComplete, plainLength, trailLength)) { HeldRefusals++; return false; }") &&
          th53.Contains("Plain(chainFrom.Value, exit, out plainComplete, out plainLength);") &&
          th53.Contains("edge = Resolve(bot, f, owed, null, plainComplete, plainLength, trailLength, out source, out refused);") &&
          th53.Contains("\"v2.trail.heldCrossed\"") && th53.Contains("held = new { crossed = HeldCrossings, refused = HeldRefusals },"),
        "RC173f: owed steps use the plain path they measured, chain steps measure the body to the step's exit; each held crossing is logged once and counted");
    // watchdog
    var s53 = new LivenessPolicy.Sample[5];
    var t53 = new LivenessPolicy.Sample[5];
    for (int i = 0; i < 5; i++)
    {
        s53[i] = new LivenessPolicy.Sample(i, 2.5f * i, 0f, -1f, 0f, true);
        t53[i] = s53[i].WithSecond(1f, 0f, true);
    }
    Check(LivenessPolicy.Evaluate(s53, 5, 4f, out float p53a, out _) == LivenessPolicy.Verdict.WrongDirection &&
          LivenessPolicy.Evaluate(t53, 5, 4f, out float p53b, out _) == LivenessPolicy.Verdict.Healthy && p53a < -1.5f && p53b > 1.5f,
        "RC173f: a follower walking the plain path away from the link route (1236 - 1241 s, progress -10 m) is healthy once the plain direction counts");
    Check(LivenessPolicy.PlainDirectionCounts(false, true) && !LivenessPolicy.PlainDirectionCounts(true, true) && !LivenessPolicy.PlainDirectionCounts(false, false),
        "RC173f: the plain direction counts only without a mission target and only for a complete plain path");
    string wd53 = Read("CoreV2", "Arbitration", "LivenessWatchdog.cs");
    Check(wd53.Contains("LivenessPolicy.PlainDirectionCounts(false, plainComplete)") && wd53.Contains("sample = sample.WithSecond(p2x, p2z, true);") &&
          wd53.Contains("private static int PlainAreas => NavMesh.AllAreas & ~global::BotTraversal.CoreV2.Topology.LinkRules.AllAreasMask;") &&
          wd53.Contains("plainDirection,   // RC173f"),
        "RC173f: the watchdog measures the plain NavMesh (BT's link areas excluded) as a second direction and logs it");
    var rm53 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173g migration: V2-RC173f-SPT416 / 1.0.1+RC173f.SPT416 -> V2-RC173g-SPT416 / 1.0.1+RC173g.SPT416; RC173h migration: -> V2-RC173h-SPT416 / 1.0.1+RC173h.SPT416; RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm53.Success && rm53.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC173f: the release marker, the startup label and the assembly version name RC173f");
}

{
    // 54. RC173g (raid 20261119-155349-053, bigmap g2). Three general causes, each fixed for every link, not per link:
    //  - chain steps taken as landed by height alone within 1.0 m: Ghost / Chris (246.7 / 248.6 s) 0.72 m BELOW Climb #4's end
    //    skipped the Climb and DropDown #300 was issued from the ground (noProgress, teleport); Ghost (260.8 s) 0.96 m ABOVE
    //    DropDown #300's landing skipped the DropDown;
    //  - a Walk that ends past (or just before) the start of a run-up link on the same way: Jump #89 after WalkThrough #197
    //    (both followers, 384.8 / 386.0 s, forward +0.21 at 5.3 m/s, 4 m walk-back) and Vault #126 after WalkThrough #200
    //    (Chris 349.6 s: a 0.32 s rejoin carried the body from -0.37 to +0.04, 1.2 m walk-back);
    //  - a short lead-in walk-back turned the body round (facing error 155 - 180 degrees).
    TrailEpisode Ep54(int id, float sx, float sy, float sz, float ex, float ey, float ez) => new TrailEpisode
    { EpisodeId = id, ChainId = 1, StartSeq = 100 + id * 5, EndSeq = 104 + id * 5, Kind = "x", RawStart = new V3(sx, sy, sz), RawEnd = new V3(ex, ey, ez),
      Entry = new V3(sx, sy, sz), Exit = new V3(ex, ey, ez) };
    var chain54 = new List<TrailEpisode>
    {
        Ep54(1, 573.59f, 0.84f, -31.81f, 573.57f, 1.33f, -34.98f),                          // PhysicalCorridor
        Ep54(2, 573.56f, 1.33f, -35.04f, 573.404663f, 2.04741263f, -35.4192238f),           // Climb #4
        Ep54(3, 573.2821f, 1.909946f, -35.9751472f, 573.0536f, 1.07018089f, -36.9071159f),  // DropDown #300
    };
    Check(TrailPolicy.ChainLandedAt(chain54, 0, new V3(573.66f, 1.33f, -34.53f)) == -1 &&
          TrailPolicy.ChainLandedAt(chain54, 0, new V3(573.93f, 1.33f, -34.62f)) == -1,
        "RC173g: Ghost (246.7 s) and Chris (248.6 s) 0.72 m below Climb #4's end have not climbed it - the Climb is not skipped");
    Check(TrailPolicy.ChainLandedAt(chain54, 1, new V3(573.58f, 2.03f, -35.73f)) == -1,
        "RC173g: Ghost (260.8 s) on the pipe top 0.96 m above DropDown #300's landing has not dropped - the DropDown is not skipped");
    Check(TrailPolicy.ChainLandedAt(chain54, 0, new V3(573.42f, 2.03f, -35.45f)) == 1 &&
          TrailPolicy.ChainLandedAt(chain54, 0, new V3(573.1f, 1.07f, -36.85f)) == 2 &&
          TrailPolicy.ChainLandedAt(chain54, 1, new V3(573.1f, 0.75f, -36.85f)) == 2 &&
          TrailPolicy.ChainLandedAt(chain54, 1, new V3(573.1f, 1.5f, -36.85f)) == 2,
        "RC173g: a body at a later step's end (0.4 m below to 0.5 m above it) still skips the steps in between");
    Check(TrailPolicy.ChainLandBelow == 0.4f && TrailPolicy.ChainLandAbove == 0.5f &&
          TrailPolicy.ChainLandedAt(chain54, 1, new V3(573.1f, 0.66f, -36.85f)) == -1 && TrailPolicy.ChainLandedAt(chain54, 1, new V3(573.1f, 1.58f, -36.85f)) == -1,
        "RC173g: the height window of a landed step is -0.4 / +0.5 m (RC173e landings sat 0.02 - 0.21 m off)");

    // the hand-over: forward / lateral of a point from a link's raw start along its raw line
    (float f, float l, float dy) Rel54(V3 s0, V3 e0, float px, float py, float pz)
    {
        float dx = e0.X - s0.X, dz = e0.Z - s0.Z, n = (float)Math.Sqrt(dx * dx + dz * dz); dx /= n; dz /= n;
        float rx = px - s0.X, rz = pz - s0.Z;
        return (rx * dx + rz * dz, rx * -dz + rz * dx, py - s0.Y);
    }
    var j89s = new V3(466.33f, 5.87f, -142.43f); var j89e = new V3(459.41f, 4.22f, -141.86f);
    var v126s = new V3(466.01f, 6.13f, -142.33f); var v126e = new V3(461.03f, 4.3f, -141.84f);   // Vault #126 raw start, settle (direction)
    var w197 = Rel54(j89s, j89e, 465.89f, 6.23f, -142.39f);
    var w200 = Rel54(v126s, v126e, 466.38f, 5.83f, -142.37f);
    float ja = RollingStartPolicy.HandoffAhead(true), va = RollingStartPolicy.HandoffAhead(false);
    // RC173h migration: the Jump hand-over is the standing Sprint run-up + margin, 4.5 m (was: "ja == 1.2f")
    Check(ja == 4.5f && va == 1.0f &&
          RollingStartPolicy.HandoffApplies(w197.f, w197.l, w197.dy, 0.99f, ja) && w197.f > 0.4f &&
          RollingStartPolicy.HandoffApplies(w200.f, w200.l, w200.dy, 0.99f, va) && w200.f < -0.3f,
        "RC173g: WalkThrough #197 ends 0.44 m past Jump #89's takeoff and #200 ends 0.37 m before Vault #126's start - both hand over before it");
    Check(!RollingStartPolicy.HandoffApplies(w197.f, w197.l, w197.dy, 0.5f, ja) &&
          // RC173h migration: "well before it" is now before the 4.5 m Jump hand-over (was: HandoffApplies(-1.3f, 0f, 0f, 1f, ja))
          !RollingStartPolicy.HandoffApplies(-4.6f, 0f, 0f, 1f, ja) && !RollingStartPolicy.HandoffApplies(1.6f, 0f, 0f, 1f, ja) &&
          !RollingStartPolicy.HandoffApplies(0.2f, 0.6f, 0f, 1f, ja) && !RollingStartPolicy.HandoffApplies(0.2f, 0f, 1.1f, 1f, ja) &&
          !RollingStartPolicy.HandoffApplies(float.NaN, 0f, 0f, 1f, ja) && !RollingStartPolicy.HandoffApplies(0.2f, 0f, 0f, 1f, float.NaN),
        "RC173g: no hand-over for a walk across the link, one ending well before it or far past it, off its line, on another floor, or unknown values");
    // RC173h migration: the Jump hand-over point is 4.5 m before the takeoff (was: HandoffReached(-1.2f, ...) && !HandoffReached(-1.21f, ...))
    Check(RollingStartPolicy.HandoffReached(-4.5f, 0.1f, 0.3f, ja) && !RollingStartPolicy.HandoffReached(-4.51f, 0f, 0f, ja) &&
          RollingStartPolicy.HandoffReached(-0.9f, 0f, 0f, va) && !RollingStartPolicy.HandoffReached(-0.9f, 0.6f, 0f, va) &&
          !RollingStartPolicy.HandoffReached(-0.9f, 0f, 1.2f, va) && !RollingStartPolicy.HandoffReached(float.NaN, 0f, 0f, va),
        "RC173g: the walk hands over once the body is on the link's line within 1.2 m (Jump; RC173h: 4.5 m) / 1.0 m (Vault) of its start");
    // after the hand-over the run-up link starts without a walk-back: rolling, or forward enough to need no lead-in
    Check(!VaultClimbPolicy.NeedsLeadIn(-1.0f, 0f, 1.2f) &&
          RollingStartPolicy.Vault(-1.0f + 0.32f * 2.2f, 0f, 10f, 2.2f, 1.2f) &&
          RollingStartPolicy.Jump(true, -1.2f, 0f, 0.99f, 0.99f, 5.28f, true, true, 2.5f),
        "RC173g: from the hand-over point Vault #126 needs no lead-in (or rolls after a 0.32 s rejoin) and Jump #89 rolls at 5.3 m/s");

    // lead-in facing: a short walk back behind the link faces the link (the Approach's RC172c2 rule)
    Check(FacingPolicy.LeadInFacesLink(1.24f, 0f, -1f, 0f, 1.24f) && FacingPolicy.LeadInFacesLink(2.4f, 0.2f, -1f, 0f, 2.4f) &&
          FacingPolicy.LeadInFacesLink(-0.5f, 0f, -1f, 0f, 0.5f) &&
          // RC173h migration: a lead-in walk back up to 4.5 m faces the link now (was: !LeadInFacesLink(4f, 0f, -1f, 0f, 4f))
          !FacingPolicy.LeadInFacesLink(5f, 0f, -1f, 0f, 5f) && !FacingPolicy.LeadInFacesLink(-1.5f, 0f, -1f, 0f, 1.5f) &&
          !FacingPolicy.LeadInFacesLink(float.NaN, 0f, -1f, 0f, 1f),
        "RC173g: Chris's 1.2 m walk back to #126's lead-in backs up facing the link; a long walk back (4 m; RC173h: over 4.5 m) or one forward faces the way it walks");

    string we54 = Read("CoreV2", "Agent", "WalkExecutor.cs"), ah54 = Read("CoreV2", "Agent", "AgentHost.cs"), ho54 = Read("CoreV2", "Agent", "AgentHandoff.cs"),
           th54 = Read("CoreV2", "Follow", "TrailHost.cs"), at54 = Read("CoreV2", "Agent", "AgentTrail.cs");
    Check(we54.Contains("RollingStartPolicy.HandoffReached(hf, hl, pos.y - handoffStart.y, handoffAhead) && (handoffAccept == null || handoffAccept(pos))") &&
          we54.Contains("{ Completion = \"handoff\"; return ExecutorStatus.Completed; }") && we54.Contains("if (handoffArmed && !follower.EntryPending)") &&
          we54.Contains("handoffArmed = false; HandoffEdge = -1; handoffAccept = null;   // RC173g"),
        "RC173g: the Walk executor completes at the hand-over point (after its entry, reset on every Begin)");
    Check(ah54.Contains("handoffScanAt = now + 0.25f; ArmRunUpHandoff();") &&
          ah54.Contains("if (Planned && !exec.HandoffArmed && now >= handoffScanAt) { handoffScanAt = now + 0.25f; ArmRunUpHandoff(); }") &&
          // RC173p migration: PeekRunUp also gives the link the trail step was demonstrated on (out int linkId) for the hand-over gait
          ho54.Contains("TrailHost.PeekRunUp(Bot, EdgeId, out V3 rs, out V3 re, out bool isJump, out int episode, out int linkId)") &&
          ho54.Contains("RollingStartPolicy.HandoffApplies(fwd, lat, end.y - s.y, Vector3.Dot(wdir, d), ahead)") &&
          ho54.Contains("OnPlainNavMesh(p, 0.35f, 0.4f)") &&
          th54.Contains("TrailPolicy.NextOwedAfter(Episodes, Math.Max(f.Cursor, f.ActiveEndSeq), NewestSeq, f.ActiveEpisode)"),
        "RC173g: a trail step looks at the trail's next owed run-up step (again every 0.25 s); a route walk looks at the published run-up links and hands over on plain NavMesh");
    Check(ah54.Contains("LeadInFacesLink(vault.LeadInPoint, vault.Direction, vault.ToRunIn)") && ah54.Contains("LeadInFacesLink(jump.LeadInPoint, jump.Direction, jump.ToRunUp)") &&
          ah54.Contains("runUpHandoffs = new { armed = RunUpHandoffsArmed, handedOver = RunUpHandoffs },") &&
          at54.Contains("if (edgeClass == EdgeClass.Walk && exec.Completion == \"handoff\") AgentHost.RunUpHandoffs++;"),
        "RC173g: the Vault / Climb and Jump lead-ins use the link facing rule; hand-overs are counted in v2.agent.summary");
    var rm54 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm54.Success && rm54.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && Read("BotTraversalPlugin.cs").Contains("loaded: V2-RC175a-SPT416"),
        "RC173g: the release marker, the startup label and the assembly version name RC173g (RC173h migration: -> RC173h; RC173i migration: -> RC173i)");

    // 55. RC173h (raid 20261119-172209-322, bigmap g2). Five general causes, each fixed for every link / follower, not per link:
    //  - F4 rubber band: PIT's Player.Teleport moved a follower, BotMover kept its link at the old place and put the body back
    //    (Ghost 886.7 -> 887.7 s 226.6 m back, Chris 1084.4 -> 1085.4 s 157.4 m back); all three "snapBacks" were F4s;
    //  - teammates split: one follower crossed, the other took a 24 - 34 % longer plain way (inside the 1.3 x + 5 m rule);
    //  - every Jump #89 / #1000027 started 1.1 m before its takeoff (the 1.2 m hand-over) and walked 2.9 m back for its 4 m run-up;
    //  - a temporary DropDown at the wagon door stalled 5.3 s (airborne bumps counted as progress) while Vault #126 crosses
    //    the same way with 161 native successes;
    //  - Adaptive Bot Culling stopped the followers' brain / mover / animator behind the camera (199 brakes, input held).
    Check(TeleportPolicy.IsTeleport(2.01f) && !TeleportPolicy.IsTeleport(2f) && !TeleportPolicy.IsTeleport(float.NaN) &&
          TeleportPolicy.IsBodyJump(226.6f, 0.05f) && !TeleportPolicy.IsBodyJump(5.9f, 0.05f) && !TeleportPolicy.IsBodyJump(30f, 0.6f) &&
          !TeleportPolicy.IsBodyJump(float.NaN, 0.05f),
        "RC173h: a teleport is Player.Teleport over 2 m, or a body jump over 6 m between two ticks at most 0.5 s apart");
    float D55(float ax, float ay, float az, float bx, float by, float bz) => (float)Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by) + (az - bz) * (az - bz));
    float gLen = D55(262.0f, 3.9f, -185.5f, 148.3f, 1.2f, 11.0f), gFrom = D55(261.2f, 4.0f, -185.5f, 262.0f, 3.9f, -185.5f), gTo = D55(261.2f, 4.0f, -185.5f, 148.3f, 1.2f, 11.0f);
    float cLen = D55(0.3f, -1.7f, 6.5f, -159.8f, 0.7f, 4.2f), cFrom = D55(-2.4f, -1.4f, 6.0f, 0.3f, -1.7f, 6.5f), cTo = D55(-2.4f, -1.4f, 6.0f, -159.8f, 0.7f, 4.2f);
    Check(TeleportPolicy.IsPullBack(1.0f, gLen, gFrom, gTo) && TeleportPolicy.IsPullBack(1.0f, cLen, cFrom, cTo),
        "RC173h: Ghost (887.7 s, " + Math.Round(gFrom, 2) + " m from where it left) and Chris (1085.4 s, " + Math.Round(cFrom, 2) + " m) were pulled back after F4");
    Check(!TeleportPolicy.IsPullBack(3.1f, gLen, gFrom, gTo) && !TeleportPolicy.IsPullBack(1.0f, gLen, 40f, 187f) &&
          !TeleportPolicy.IsPullBack(1.0f, 3.5f, 0.2f, 3.4f) && !TeleportPolicy.IsPullBack(1.0f, gLen, gFrom, 3.9f) &&
          !TeleportPolicy.IsPullBack(float.NaN, gLen, gFrom, gTo),
        "RC173h: no pull-back after the 3 s settle window, for a body walking on, for a short teleport, near the target, or unknown values");
    Check(TeleportPolicy.Restore(true, 0) && TeleportPolicy.Restore(true, 1) && !TeleportPolicy.Restore(true, 2) && !TeleportPolicy.Restore(false, 0) &&
          TeleportPolicy.NeedsRelink(0.5f, 1.2f) && !TeleportPolicy.NeedsRelink(0.5f, 0.9f) && !TeleportPolicy.NeedsRelink(3.5f, 50f) && !TeleportPolicy.NeedsRelink(0.5f, float.NaN),
        "RC173h: a pull-back is undone at most twice; for 3 s BotMover's link is re-anchored whenever it drifts over 1 m from the body");
    Check(TeleportPolicy.IsRegroup(true, 2.2f) && !TeleportPolicy.IsRegroup(false, 2.2f) && !TeleportPolicy.IsRegroup(true, 10.5f) &&
          TeleportPolicy.SpotProblem(0.1f, 0.2f, true, 3f, 2.5f) == null && TeleportPolicy.SpotProblem(0.1f, 0.2f, true, 9.9f, 3f) == null &&
          TeleportPolicy.SpotProblem(-1f, 0.2f, true, 3f, 2.5f) == "offNavMesh" && TeleportPolicy.SpotProblem(0.7f, 0.2f, true, 3f, 2.5f) == "offNavMesh" &&
          TeleportPolicy.SpotProblem(0.1f, -2.6f, true, 3f, 2.5f) == "otherFloor" && TeleportPolicy.SpotProblem(0.1f, 0.2f, false, float.NaN, 2.5f) == "noPath" &&
          TeleportPolicy.SpotProblem(0.1f, 0.2f, true, 30f, 3f) == "detour",
        "RC173h: a follower's regroup spot stands on the NavMesh, on the player's floor, with a walkable way to the player that is no detour");

    // teammates
    // RC173i migration: alone, 45.0 / 33.5 m now crosses too (trail x 1.2 + 2 = 42.2 m; was "TrailPolicy.ShouldSkip(true, 45.0f, 33.5f) &&")
    Check(!TrailPolicy.ShouldSkip(true, 45.0f, 33.5f) && TrailPolicy.ShouldSkip(true, 42.0f, 33.5f) && !TrailPolicy.ShouldSkip(true, 45.0f, 33.5f, true) &&
          !TrailPolicy.ShouldSkip(true, 39.0f, 31.4f, true) && !TrailPolicy.ShouldSkip(true, 19.6f, 14.9f, true) && !TrailPolicy.ShouldSkip(true, 15.5f, 11.8f, true),
        "RC173h: ep1 (45.0 / 33.5 m), ep4 (39.0 / 31.4), ep8 (19.6 / 14.9) and Climb ep77 (15.5 / 11.8): crossed by the teammate - now crossed by both");
    Check(TrailPolicy.ShouldSkip(true, 19.3f, 20.9f, true) && TrailPolicy.ShouldSkip(true, 10.5f, 10.7f, true) && TrailPolicy.ShouldSkip(true, 34.4f, 33.5f, true) &&
          // RC173i migration: alone the solo rule stands at 42.0 / 33.5 m (was 45.0 / 33.5, past the RC173i rule's 42.2 m)
          TrailPolicy.ShouldSkip(true, 42.0f, 33.5f, false) && !TrailPolicy.TeammateRefusesSkip(false, 45f, 33.5f) && !TrailPolicy.TeammateRefusesSkip(true, float.NaN, 33.5f),
        "RC173h: a plain way no longer than the trail + 1 m (ep84: 19.3 / 20.9, ep102: 10.5 / 10.7) is still taken; alone the solo rule stands");
    // RC173i migration: PlainLength 40 m (was 45 m, which crosses alone too under trail x 1.2 + 2 m = 42.2 m)
    TrailInput Ti55(bool mate) => new TrailInput { HasOwed = true, OwedUsable = true, PlainComplete = true, PlainKnown = true, PlainLength = 40f, TrailLength = 33.5f, LeaderPlanar = 30f, TeammateCrosses = mate };
    Check(TrailPolicy.Decide(Ti55(true)).Action == TrailAction.Cross && TrailPolicy.Decide(Ti55(false)).Action == TrailAction.Skip,
        "RC173h: the decision table crosses with the teammate and skips alone (" + TrailPolicy.Decide(Ti55(true)).Action + " / " + TrailPolicy.Decide(Ti55(false)).Action + ")");

    // the run-up hand-over (Jump #89: entry 466.3 / 5.86 / -142.4, exit 458.6 / 4.33 / -141.7)
    float ja55 = RollingStartPolicy.HandoffAhead(true);
    Check(ja55 == JumpPolicy.StandingRunUpSprintMetres + JumpPolicy.TakeoverMarginMetres && ja55 == 4.5f && RollingStartPolicy.HandoffAhead(false) == 1.0f,
        "RC173h: a Jump is handed over where its standing Sprint run-up begins (4.0 + 0.5 m); a Vault / Climb at 1.0 m as before");
    Check(JumpPolicy.NeedsLeadIn(-1.12f, -0.03f, JumpPolicy.RunUpFor(true, 0, -1.12f, -0.03f, 2.78f)) &&
          JumpPolicy.RunUpFor(true, 0, -4.5f, 0f, 2.8f) == JumpPolicy.RunUpSprintMetres && !JumpPolicy.NeedsLeadIn(-4.5f, 0f, JumpPolicy.RunUpFor(true, 0, -4.5f, 0f, 2.8f)) &&
          JumpPolicy.RunUpFor(true, 0, -4.5f, 0f, 0f) == JumpPolicy.StandingRunUpSprintMetres && !JumpPolicy.NeedsLeadIn(-4.5f, 0f, JumpPolicy.RunUpFor(true, 0, -4.5f, 0f, 0f)),
        "RC173h: from -1.12 m (778.7 s) the Sprint jump walked back; from the 4.5 m hand-over it runs up at once, moving or standing");
    Check(RollingStartPolicy.HandoffVerticalAt(-0.5f) == 1.0f && Math.Abs(RollingStartPolicy.HandoffVerticalAt(-3f) - 2.0f) < 1e-4f && RollingStartPolicy.HandoffVerticalAt(-6f) == 2.5f &&
          RollingStartPolicy.HandoffReached(-4.5f, 0.1f, -2.2f, ja55) && !RollingStartPolicy.HandoffReached(-2f, 0f, -1.6f, ja55) && !RollingStartPolicy.HandoffReached(-4.5f, 0.6f, 0f, ja55),
        "RC173h: up a ramp the hand-over point may lie lower: 1 m within a metre, 0.5 m per metre on, at most 2.5 m; still on the line");
    Check(RollingStartPolicy.HandoffChains(true, 4.4f, -1.5f) && !RollingStartPolicy.HandoffChains(false, 1f, 0f) && !RollingStartPolicy.HandoffChains(true, 5.1f, 0f) &&
          !RollingStartPolicy.HandoffChains(true, 3f, 2.6f) && TrailPolicy.AfterCrossing(true, true, 4.4f, 0f) != ChainStep.Next,
        "RC173h: the walk that handed over goes on to its run-up step within 5 m (the 2 m chain rule alone would hand the bot back first)");
    Check(FacingPolicy.LeadInFacesLink(4f, 0f, -1f, 0f, 4f) && FacingPolicy.LeadInFacesLink(2.9f, 0.3f, -1f, 0f, 2.9f) &&
          !FacingPolicy.LeadInFacesLink(5f, 0f, -1f, 0f, 5f) && !FacingPolicy.LeadInFacesLink(-4f, 0f, -1f, 0f, 4f) && !FacingPolicy.LeadInFacesLink(4f, 0f, -1f, 0f, float.NaN),
        "RC173h: a lead-in walk back up to 4.5 m (the 2.9 m at #89) backs up facing the link - no turn round and back");

    // the wagon door: the trail DropDown (ep21) and the published Vault #126
    V3 d305In = new V3(465.91f, 6.22f, -142.26f), d305Out = new V3(463.1f, 4.3f, -141.91f);
    Check(TrailEdges.SameWay(EdgeClass.VaultClimb, new V3(466.0f, 6.13f, -142.3f), new V3(462.2f, 4.37f, -141.9f), EdgeClass.Drop, d305In, d305Out) &&
          !TrailEdges.SameCrossing(EdgeClass.VaultClimb, new V3(466.0f, 6.13f, -142.3f), new V3(462.2f, 4.37f, -141.9f), EdgeClass.Drop, d305In, d305Out) &&
          !TrailEdges.SameWay(EdgeClass.Jump, new V3(466.3f, 5.86f, -142.4f), new V3(458.6f, 4.33f, -141.7f), EdgeClass.Drop, d305In, d305Out),
        "RC173h: Vault #126 crosses the wagon door the player dropped through (ep21); Jump #89 lands 4.5 m further - not the same way");
    Check(!TrailEdges.SameWay(EdgeClass.Walk, d305In, d305Out, EdgeClass.Drop, d305In, d305Out) && !TrailEdges.SameWay(EdgeClass.Drop, d305In, d305Out, EdgeClass.Walk, d305In, d305Out) &&
          !TrailEdges.SameWay(EdgeClass.Drop, d305In, d305Out, EdgeClass.Drop, d305In, d305Out) &&
          TrailEdges.BetterSameWay(161, 0.1f, 47, 0.5f) && !TrailEdges.BetterSameWay(47, 0.1f, 161, 0.5f) && TrailEdges.BetterSameWay(10, 0.1f, 10, 0.4f),
        "RC173h: a Walk never stands in for a physical link (nor the reverse), same class stays SameCrossing's; more native successes first, then the nearer entry");
    Check(!DropPolicy.AirborneProgress(6.28f, 6.28f) && !DropPolicy.AirborneProgress(6.28f, 6.275f) && DropPolicy.AirborneProgress(6.28f, 6.26f) && !DropPolicy.AirborneProgress(6.28f, float.NaN),
        "RC173h: an airborne frame is progress only 1 cm lower than the body has been");
    (string? failure, ExecutorStatus status, float t) Bump55()
    {
        var st = DropPolicy.Begin(0.31f, 6.28f, 0f);
        float t = 0f; int frame = 0;
        while (t < 6f)
        {
            t += 0.02f; frame++;
            bool grounded = frame % 3 != 0;            // a frame in the air every 0.06 s: bumping the door
            float y = grounded ? 6.28f : 6.30f;
            var r = DropPolicy.Step(ref st, new DropPolicy.Input
            {
                Now = t, Along = 0.31f, Lateral = -0.04f, Length = 4.32f, BodyY = y, StagingY = 6.22f, SettleY = 4.29f,
                Grounded = grounded, VerticalSpeed = 0f, BlockedByBody = false
            });
            if (r.Status != ExecutorStatus.Running) return (r.Failure, r.Status, t);
        }
        return ("none", ExecutorStatus.Running, t);
    }
    var bump55 = Bump55();
    Check(bump55.status == ExecutorStatus.Failed && bump55.t < 2.5f,
        "RC173h: Ghost bumping the wagon door (along 0.31 m, never lower) gives up after " + Math.Round(bump55.t, 2) + " s (" + bump55.failure + "), not 5.3 s");
    var fall55 = Fall(1.8f, 2f, 1.5f, 0.1f);
    Check(fall55.status == ExecutorStatus.Completed, "RC173h: a real fall still completes (" + Math.Round(fall55.t, 2) + " s)");

    Check(BotTraversal.CoreV2.Host.CullingPolicy.Exempt(false, false, true) == "follower" && BotTraversal.CoreV2.Host.CullingPolicy.Exempt(true, false, true) == "test" &&
          BotTraversal.CoreV2.Host.CullingPolicy.Exempt(false, true, true) == "agent" && BotTraversal.CoreV2.Host.CullingPolicy.Exempt(false, false, false) == null &&
          BotTraversal.CoreV2.Host.CullingPolicy.Follower(false) == null,
        "RC173h: the player's followers are exempt from Adaptive Bot Culling's AI / look / animator culling, as test bots and agents are");

    string tg55 = Read("CoreV2", "Agent", "TeleportGuard.cs"), pl55 = Read("BotTraversalPlugin.cs"), ah55 = Read("CoreV2", "Agent", "AgentHost.cs"),
           ar55 = Read("CoreV2", "Agent", "AgentRecovery.cs"), dp55 = Read("CoreV2", "Agent", "DropPolicy.cs"), ce55 = Read("CoreV2", "Host", "CullingExemption.cs"),
           th55 = Read("CoreV2", "Follow", "TrailHost.cs"), at55 = Read("CoreV2", "Agent", "AgentTrail.cs"), ho55 = Read("CoreV2", "Agent", "AgentHandoff.cs"),
           dl55 = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs");
    string tgCode55 = string.Join("\n", tg55.Split('\n').Where(l => !l.TrimStart().StartsWith("//")));
    Check(tg55.Contains("typeof(Player).GetMethods(") && tg55.Contains("\"Teleport\"") &&
          !tgCode55.Contains("pitFireTeam") && !tgCode55.Contains("_BotTeleport") && !tgCode55.Contains("SAIN") && !tgCode55.Contains("ORBIT") &&
          tg55.Contains("TeleportPolicy.IsBodyJump("),
        "RC173h: the teleport hook is EFT's own Player.Teleport by name plus a body jump watch - no PIT / SAIN / ORBIT type or version is pinned");
    Check(tg55.IndexOf("TrailHost.NoteTeleported(bot);") >= 0 && tg55.IndexOf("TrailHost.NoteTeleported(bot);") < tg55.IndexOf("AgentHost.EndFor(bot, \"teleported\");") &&
          tg55.Contains("PitTrailDriver.NoteTeleported(bot);") && tg55.Contains("if (acting) return;"),
        "RC173h: a teleport moves the trail cursor to the player (what lies behind is passed) before the agent ends; the guard's own restore is not a new teleport");
    Check(pl55.Contains("TeleportGuard.Install(new HarmonyLib.Harmony(\"bottraversal.teleportguard\"));") &&
          pl55.Contains("TeleportGuard.Tick(followers,world.MainPlayer,Time.time);") &&
          ah55.Contains("TeleportGuard.SinceTeleport(Bot, now) <= SnapWatchSeconds") &&
          ar55.Contains("using (TeleportGuard.Own())") && dl55.Contains("\"v2.teleport\"") && dl55.Contains("\"v2.teleport.pullBack\"") && dl55.Contains("\"v2.trail.sameWay\""),
        "RC173h: the guard is installed and ticked every raid frame; an F4 inside the snap watch is no snap-back; Core v2's own teleport is marked");
    Check(dp55.Contains("if (AirborneProgress(lowestBefore, i.BodyY)) s.LastAdvanceAt = i.Now;") &&
          ce55.Contains("CullingPolicy.Exempt(test, agent) ?? CullingPolicy.Follower(bot != null && Core.BossPlayers.IsPitFollower(bot))") &&
          th55.Contains("TrailEdges.SameWay(p.Class, p.Entry, p.Exit, cls, entry, exit)") && // RC173y migration: the teammate check also reports a chase over the links (TrailPolicy.TeammateTookLinks)
          // (was: th55.Contains("teammate = TeammateCrosses(f, owed, out teammateId);"))
          th55.Contains("teammate = TeammateCrosses(f, owed, out teammateId, out bool teammateChased);") &&
          th55.Contains("RollingStartPolicy.HandoffChains(handedOver, nextPlanar, nextDy) ? ChainStep.Next") &&
          at55.Contains("TrailHost.NextStep(Bot, body, onNavMesh, gap, now, out string step, handedOverTo)") && ho55.Contains("RunUpLineOpen(p, s)"),
        "RC173h: drop progress, follower culling, same-way links, the teammate rule and the hand-over chain are wired where the rules say");
    var rm55 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173i migration: -> V2-RC173i-SPT416 / 1.0.1+RC173i.SPT416; RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm55.Success && rm55.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && pl55.Contains("loaded: V2-RC175a-SPT416"),
        "RC173h: the release marker, the startup label and the assembly version name RC173h (RC173i migration: -> RC173i)");
}
{
    // 56. RC173i (raid 20261119-200217-068, bigmap g2). General causes, each fixed for every link / follower, not per link:
    //  - Climb -> Drop: Exit waited for EFT's grounded flag on the box top (0.53 - 0.57 s standing there) - a body resting by
    //    the settle point with no vertical speed is steady too;
    //  - chain steps (trailChain:next / laneBack) never asked the line: 21 went straight in, Ghost into Vault #126 0.2 s after
    //    Chris began it, both bots onto DropDown #72's landing (bodies bounced until both timed out);
    //  - #1000042: Ghost, first in line, waited in place 1.05 m before the staging point on the axis while Chris, holding the
    //    crossing of the same link, ran in from behind it (approachTimeout, then a 31 m detour);
    //  - ep 12: Chris took a 21.8 m plain way past a 15.6 m trail (inside 1.3 x + 5 m);
    //  - "Sprint 動畫但 Run / Walk 速度" and "前後左右來回瞬移": no per-frame record of gait, input, animator or screen existed;
    //    off-movement look writes turn a forward run into a side run.
    Check(AgentStateMachine.ExitSteady(true, false, 5f) && AgentStateMachine.ExitSteady(false, true, 0.1f) && AgentStateMachine.ExitSteady(false, true, -0.39f) &&
          !AgentStateMachine.ExitSteady(false, true, 0.6f) && !AgentStateMachine.ExitSteady(false, false, 0f) && !AgentStateMachine.ExitSteady(false, true, float.NaN) &&
          VaultClimbPolicy.Rests(false, 0.4f, 0.1f) && !VaultClimbPolicy.Rests(false, 1.2f, 0.1f),
        "RC173i: in Exit a body resting by the settle point with |vy| <= 0.4 m/s is steady without EFT's grounded flag (no 0.5 s on the box top)");
    Check(PortalAdmissionPolicy.ChainDenied(true, true) == null && PortalAdmissionPolicy.ChainDenied(false, true) == "entry" &&
          PortalAdmissionPolicy.ChainDenied(false, false) == "entry" && PortalAdmissionPolicy.ChainDenied(true, false) == "crossing",
        "RC173i: a chain step goes on only with both the entry and the crossing of its line granted; otherwise it queues");
    PortalAdmission.Reset();
    var c56 = PortalAdmission.RequestCrossing(5, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 358f, 0.5f, out _);
    var g56 = PortalAdmission.RequestCrossing(5, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 358.2f, 0.5f, out _);
    string h56 = PortalAdmission.CrossingHolder(5, "ghost");
    PortalAdmission.Reset();
    Check(c56 == AdmissionResult.Granted && g56 != AdmissionResult.Granted && h56 == "chris" &&
          PortalAdmissionPolicy.ChainDenied(true, g56 == AdmissionResult.Granted) == "crossing",
        "RC173i: Vault #126 at 358 s - Ghost's chain step 0.2 s after Chris began the crossing is refused (" + g56 + "), Ghost queues");

    // the lead-in lane of the same link (#1000042)
    var st56 = new V3(-5.25f, 0f, 12.34f); var se56 = new V3(-4.72f, 0f, 11.92f); var ghost56 = new V3(-5.95f, 0f, 13.15f);
    float along56 = WaitSpotPolicy.Along(ghost56, st56, se56);
    Check(WaitSpotPolicy.InLeadInLane(ghost56, st56, se56) && WaitSpotPolicy.InLeadInLane(ghost56, st56, se56, WaitSpotPolicy.LeadInBackFor(EdgeClass.VaultClimb)) &&
          Math.Abs(along56 + 1.05f) < 0.05f && !WaitSpotPolicy.InOwnRunIn(ghost56, st56, se56),
        "RC173i: Ghost at #1000042 stood " + Math.Round(along56, 2) + " m along the axis - in the lead-in lane, not in the run-in that RC172c5 guarded");
    Check(WaitSpotPolicy.LeadInMatters(true, -3f) && WaitSpotPolicy.LeadInMatters(true, 0.3f) && !WaitSpotPolicy.LeadInMatters(true, 0.5f) &&
          WaitSpotPolicy.LeadInMatters(false, 5f) && WaitSpotPolicy.LeadInMatters(true, float.NaN),
        "RC173i: the same link's lead-in stays closed until the holder is 0.3 m past its staging point; another link's always");
    Check(WaitSpotPolicy.LeadInBackFor(EdgeClass.Jump) == RollingStartPolicy.HandoffJumpMetres && WaitSpotPolicy.LeadInBackFor(EdgeClass.VaultClimb) == 2.0f &&
          WaitSpotPolicy.LeadInBackFor(EdgeClass.Walk) == 2.0f && WaitSpotPolicy.LeadInBackFor(EdgeClass.Drop) == 2.0f && WaitSpotPolicy.LeadInBackMetres == 2.0f,
        "RC173i: the lead-in is 4.5 m for a Jump (its rolling hand-over point), 2 m for every other class");
    float ux56 = se56.X - st56.X, uz56 = se56.Z - st56.Z, l56 = (float)Math.Sqrt(ux56 * ux56 + uz56 * uz56); ux56 /= l56; uz56 /= l56;
    V3 At56(float along, float lateral) => new V3(st56.X + ux56 * along - uz56 * lateral, 0f, st56.Z + uz56 * along + ux56 * lateral);
    Check(WaitSpotPolicy.InLeadInLane(At56(-4.4f, 0f), st56, se56, 4.5f) && !WaitSpotPolicy.InLeadInLane(At56(-4.6f, 0f), st56, se56, 4.5f) &&
          !WaitSpotPolicy.InLeadInLane(At56(-4.4f, 0f), st56, se56) && !WaitSpotPolicy.InLeadInLane(At56(-1f, 0.9f), st56, se56, 4.5f),
        "RC173i: the back length is a parameter; the three-argument rule keeps 2 m");
    bool spotsOut56 = true;
    foreach (float back in new[] { 2.0f, 4.5f })
    {
        int k = WaitSpotPolicy.CandidatesBeyond(back);
        V3 spot = WaitSpotPolicy.Spot(st56, new V3(ux56, 0f, uz56), k);
        spotsOut56 &= !WaitSpotPolicy.InLeadInLane(spot, st56, se56, back) && WaitSpotPolicy.InLeadInLane(WaitSpotPolicy.Spot(st56, new V3(ux56, 0f, uz56), 0), st56, se56, back);
    }
    Check(spotsOut56 && WaitSpotPolicy.CandidatesBeyond(2.0f) == 2 && WaitSpotPolicy.CandidatesBeyond(4.5f) == 5 && WaitSpotPolicy.CandidatesBeyond(1.0f) == 1,
        "RC173i: the planner tries enough wait spots to reach past the lead-in (the first spot, 1.2 m back, is inside it)");

    // the skip rule against every skip of the raid
    Check(!TrailPolicy.ShouldSkip(true, 21.8f, 15.6f) && TrailPolicy.ShouldSkip(true, 21.7f, 26.1f) &&
          TrailPolicy.ShouldSkip(true, 10.8f, 12.2f) && TrailPolicy.ShouldSkip(true, 10.3f, 21.2f) && TrailPolicy.ShouldSkip(true, 12.4f, 17.5f) &&
          TrailPolicy.ShouldSkip(true, 18.6f, 23.2f) && TrailPolicy.ShouldSkip(true, 19.4f, 24.0f) && TrailPolicy.ShouldSkip(true, 13.2f, 16.2f) &&
          TrailPolicy.ShouldSkip(true, 19.3f, 20.9f, true) && TrailPolicy.ShouldSkip(true, 10.5f, 10.7f, true) &&
          TrailPolicy.HoldRefuses(true, true, 21.8f, 15.6f) && TrailPolicy.HoldSkipRatio == 1.3f && TrailPolicy.HoldSkipExtraMetres == 5f,
        "RC173i: Chris ep 12 (21.8 / 15.6 m) now crosses; Ghost ep 12, ep 25, 26, 28, 33 and RC173h's ep84 / ep102 still take the plain way; a held record keeps x 1.3 + 5 m");

    // run-facing
    Check(BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, false, false, false, 3f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(false, false, false, false, false, 3f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, true, false, false, false, 3f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, true, false, false, 3f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, false, true, false, 3f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, false, false, true, 3f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, false, false, false, 1.4f, 10f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, false, false, false, 3f, 1.9f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.Wanted(true, false, false, false, false, 3f, float.NaN) &&
          BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.OffMovement(61f) && !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.OffMovement(59f) &&
          !BotTraversal.CoreV2.Diagnostics.RunFacingPolicy.OffMovement(float.NaN),
        "RC173i: a running follower (>= 1.5 m/s, >= 2 m of path, no enemy / fire / command, not held) faces where it runs; writes > 60 deg off are turned");

    // movement quality
    Check(BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Gait(true, 3f) == 2 && BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Gait(false, 3f) == 1 &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Gait(false, 1f) == 0 &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.SprintSlow(true, 3.9f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.SprintSlow(true, 4.1f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.SprintSlow(false, 1f) &&
          Math.Abs(BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.InputAngle(1f, 0f) - 90f) < 0.01f &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.InputAngle(0f, 1f) < 0.01f && float.IsNaN(BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.InputAngle(0f, 0f)) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.SideInput(50f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.SideInput(40f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.InputFlip(0f, 90f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.InputFlip(170f, -170f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.InputFlip(float.NaN, 90f),
        "RC173i: gait (sprint flag / run above 2.2 m/s), sprint slower than 4 m/s, sideways input over 45 deg, input flips over 60 deg (across +-180)");
    Check(BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.FrameJump(0.6f, 0.016f) && BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.FrameJump(0.25f, 0.016f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.FrameJump(0.1f, 0.016f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Reversal(3f, 0f, -3f, 0f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Reversal(3f, 0f, 0f, 3f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Reversal(0.5f, 0f, -3f, 0f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Bounce(true, 1.5f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Bounce(false, 5f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.LookOff(0f, 1f, 3f, 0f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.LookOff(1f, 0f, 3f, 0f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.LookOff(0f, 1f, 1f, 0f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Frozen(false, 0.5f, 0.4f) && BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Frozen(true, 0.5f, 0.5f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Frozen(true, 0.6f, 0.5f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Frozen(true, 0.5f, float.NaN),
        "RC173i: frame steps a body cannot walk, reversals, grounded bounce, a look away from the movement, an animator off or not advancing");
    var w56 = new BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Window();
    string Run56(float speed, bool sprint, bool side, bool frozen, bool near)
    {
        w56.Clear();
        float dt = 1f / 60f;
        for (int f = 0; f < 200; f++)
            w56.Add(dt, speed * dt, BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Gait(sprint, speed), BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.SprintSlow(sprint, speed),
                side, false, false, false, false, false, true, 6f, true, 1f, frozen, near);
        return w56.Full ? w56.Verdict() : "notFull";
    }
    string ok56 = Run56(6f, true, false, false, false), side56 = Run56(3f, true, true, false, false), blocked56 = Run56(3f, true, false, false, true),
           slow56 = Run56(3f, true, false, false, false), frozen56 = Run56(6f, true, false, true, false);
    float wSpeed56 = w56.Speed;
    w56.Clear();
    Check(ok56 == "ok" && side56 == "sprintSideways" && blocked56 == "sprintBlocked" && slow56 == "sprintSlow" && frozen56 == "animatorFrozen" &&
          Math.Abs(wSpeed56 - 6f) < 0.01f && w56.Seconds == 0f && w56.Verdict() == "empty",
        "RC173i: a 3 s window names what it saw: " + ok56 + " / " + side56 + " / " + blocked56 + " / " + slow56 + " / " + frozen56);

    // wiring
    string ah56 = Read("CoreV2", "Agent", "AgentHost.cs"), at56 = Read("CoreV2", "Agent", "AgentTrail.cs"), ac56 = Read("CoreV2", "Agent", "AgentCrowd.cs"),
           lg56 = Read("CoreV2", "Agent", "LookGuard.cs"), pl56 = Read("BotTraversalPlugin.cs"), dl56 = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs"),
           ws56 = Read("CoreV2", "Crowd", "WaitSpotPlanner.cs"), mq56 = Read("CoreV2", "Diagnostics", "MotionQuality.cs");
    string rt56 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    // RC173j migration: the measured vertical speed and the planar speed (was "..., player.Velocity.y);")
    Check(ah56.Contains("grounded = AgentStateMachine.ExitSteady(grounded, VaultClimbPolicy.Rests(false, Planar(player.Position, settle), player.Position.y - settle.y), measuredVy, PlanarSpeed(player));") &&
          at56.IndexOf("AgentHost.TrailChained++;") >= 0 && at56.IndexOf("AgentHost.TrailChained++;") < at56.IndexOf("if (!ChainAdmitted(now, out string denied))") &&
          at56.IndexOf("if (!ChainAdmitted(now, out string denied))") < at56.IndexOf("Reason = \"trailChain:\" + step") &&
          at56.Contains("Next = AgentState.Queue, Reason = \"trailChainQueued\""),
        "RC173i: Exit uses the steady rule; every chain step asks its line before it starts and queues when refused");
    Check(!ac56.Contains("the same link: InOwnRunIn covers it") && ac56.Contains("WaitSpotPolicy.LeadInMatters(sameLink,") &&
          ac56.Contains("WaitSpotPolicy.LeadInBackFor(cls)") && ac56.Contains("inOtherLane ? avoidLane : null") &&
          ws56.Contains("LeadIn(onMesh, avoid)") && ws56.Contains("WaitSpotPolicy.CandidatesBeyond(avoid[2].X)"),
        "RC173i: the same link's lead-in counts; the wait spot is planned out of that lane with enough candidates");
    string lgCode56 = string.Join("\n", lg56.Split('\n').Where(l => !l.TrimStart().StartsWith("//")));
    Check(lg56.Contains("using (Writing()) __instance.LookToMovingDirection();") && lg56.Contains("MotionQuality.RunFacing(owner, out Vector3 move)") &&
          !lgCode56.Contains("SAIN") && !lgCode56.Contains("ORBIT") && !lgCode56.Contains("pitFireTeam") &&
          !lgCode56.Contains("__args") && lg56.Contains("private static bool PrefixPoint(BotSteering __instance, Vector3 __0)") &&
          pl56.Contains("MotionQuality.Tick(followers,world.MainPlayer,Time.time,Time.deltaTime);") && pl56.Contains("MotionQuality.ResetRaid();") &&
          dl56.Contains("\"v2.trail.chainQueued\"") && dl56.Contains("\"v2.motion.quality\"") && ah56.Contains("motionQuality = Diagnostics.MotionQuality.Summary()") &&
          mq56.Contains("\"v2.motion.quality\""),
        "RC173i: run-facing rides EFT's own BotSteering patch (no SAIN / ORBIT / PIT type or version pinned, no argument array per call); the quality record is ticked, reset and logged");
    Check(!rt56.Contains("MotionQuality") && !rt56.Contains("ChainAdmitted") && !rt56.Contains("RunFacing") && !rt56.Contains("LeadInMatters") && !rt56.Contains("ExitSteady"),
        "RC173i: no RC173i rule lives in FollowerTraversalTestRuntime.cs");
    var rm56 = Regex.Match(Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"), "ReleaseMarker = \"(V2-[^\"]+)\"");
    // RC173j migration: -> V2-RC173j-SPT416 / 1.0.1+RC173j.SPT416; RC173k migration: -> V2-RC173k-SPT416 / 1.0.1+RC173k.SPT416; RC173l migration: -> V2-RC173l-SPT416 / 1.0.1+RC173l.SPT416; RC173m migration: -> V2-RC173m-SPT416 / 1.0.1+RC173m.SPT416; RC173n migration: -> V2-RC173n-SPT416 / 1.0.1+RC173n.SPT416; RC173o migration: -> V2-RC173o-SPT416 / 1.0.1+RC173o.SPT416; RC173p migration: -> V2-RC173p-SPT416 / 1.0.1+RC173p.SPT416; RC173q migration: -> V2-RC173q-SPT416 / 1.0.1+RC173q.SPT416; RC173r migration: -> V2-RC173r-SPT416 / 1.0.1+RC173r.SPT416; RC173s migration: -> V2-RC173s-SPT416 / 1.0.1+RC173s.SPT416; RC173t migration: -> V2-RC173t-SPT416 / 1.0.1+RC173t.SPT416; RC173u migration: -> V2-RC173u-SPT416 / 1.0.1+RC173u.SPT416; RC173v migration: -> V2-RC173v-SPT416 / 1.0.1+RC173v.SPT416; RC173w migration: -> V2-RC173w-SPT416 / 1.0.1+RC173w.SPT416; RC173x migration: -> V2-RC173x-SPT416 / 1.0.1+RC173x.SPT416; RC173y migration: -> V2-RC173y-SPT416 / 1.0.1+RC173y.SPT416; RC173z migration: -> V2-RC173z-SPT416 / 1.0.1+RC173z.SPT416; RC173z1 migration: -> V2-RC173z1-SPT416 / 1.0.1+RC173z1.SPT416; RC174 migration: -> V2-RC174-SPT416 / 1.0.1+RC174.SPT416; RC174a migration: -> V2-RC174a-SPT416 / 1.0.1+RC174a.SPT416; RC174b migration: -> V2-RC174b-SPT416 / 1.0.1+RC174b.SPT416; RC174c migration: -> V2-RC174c-SPT416 / 1.0.1+RC174c.SPT416; RC175 migration: -> V2-RC175-SPT416 / 1.0.1+RC175.SPT416; RC175a migration: -> V2-RC175a-SPT416 / 1.0.1+RC175a.SPT416
    Check(rm56.Success && rm56.Groups[1].Value == "V2-RC175a-SPT416" && Read("AssemblyVersion.cs").Contains("1.0.1+RC175a.SPT416") && pl56.Contains("loaded: V2-RC175a-SPT416"),
        "RC173i: the release marker, the startup label and the assembly version name RC173i");

    // 57. RC173j (raid 20261119-214635-538, bigmap g2). General causes, each fixed for every link / follower, not per link:
    //  - Climb -> Drop: a Vault / Climb landing waited 0.3 s of a stable landing with no input on the box top (Chris 0.47 -
    //    0.75 s at #1000050); EFT's Velocity.y of a bot reads +4 .. +7 m/s standing, so every vertical rule now uses the body's
    //    measured vertical speed, a landing by the settle point ends at once and a grounded landing needs 0.1 s;
    //  - DropDown #72: the landed body steered back to the settle point it had already passed (circling) and a body walking
    //    over rubble was never "steady" (executeTimeout twice) - the landed body keeps the axis, slopes get 0.7 x planar speed;
    //  - Jump #1000008 / Climb #1000011: the approach arrived inside the run-up / lead-in and the body walked back (turn round) -
    //    the Jump approach ends at its run-up point, a staging point 0.6 m + the arrival radius back is its own run-in point;
    //  - #239: a body already on the drop face approached the staging point above it (approachStalled x2, teleport);
    //  - rough WalkThroughs (#1000056 Ghost 763 degrees, #1000058 / #1000062 Chris 354 degrees): the composed lane doubled back
    //    in legs of about a metre and a gate pulled a body that ran wide back to its vertex - hairpins are dropped when the
    //    shortcut is open, a body on the outgoing leg is past the gate;
    //  - the movement-quality record counted teleports as jumps, Velocity.y noise as bounces and had no circling verdict.
    var vm57 = new VerticalSpeedMeter();
    float v57a = vm57.Update(1f, 10f), v57b = vm57.Update(1.01f, 10.02f), v57c = vm57.Update(1.1f, 10.1f), v57d = vm57.Update(1.05f, 11f);
    Check(float.IsNaN(v57a) && float.IsNaN(v57b) && Math.Abs(v57c - 1f) < 1e-3f && float.IsNaN(v57d) && float.IsNaN(vm57.Update(2f, 10.5f)),
        "RC173j: the measured vertical speed is (dy / dt) over 0.05 s or more, NaN at first, after a 0.5 s gap and when time goes back");
    vm57.Reset();
    Check(float.IsNaN(vm57.Value) && VerticalSpeedPolicy.Steady(0.3f, 0f, 0.4f) && !VerticalSpeedPolicy.Steady(0.5f, 0f, 0.4f) &&
          VerticalSpeedPolicy.Steady(1.3f, 2.2f, 0.4f) && !VerticalSpeedPolicy.Steady(2.0f, 2.2f, 0.4f) && !VerticalSpeedPolicy.Steady(float.NaN, 0f, 0.4f) &&
          !VerticalSpeedPolicy.Steady(0.5f, float.NaN, 0.4f),
        "RC173j: steady is |vy| <= bound + 0.7 x planar speed (DropDown #72 rubble at 2.2 m/s with 1.3 m/s up and down is steady); NaN is not");
    Check(AgentStateMachine.ExitSteady(false, true, 1.2f, 2.2f) && !AgentStateMachine.ExitSteady(false, true, 1.2f, 0f) &&
          AgentStateMachine.ExitSteady(false, true, 0.1f) && !AgentStateMachine.ExitSteady(false, false, 0f, 3f) && AgentStateMachine.ExitSteady(true, false, 9f, 0f),
        "RC173j: Exit's steady rule takes the measured vertical speed and the planar speed (the 3-argument form is planar 0)");

    Check(DropPolicy.LandedSteersAlongAxis(DropPhase.Landed, 3f, 4.32f) && !DropPolicy.LandedSteersAlongAxis(DropPhase.Landed, 2f, 4.32f) &&
          !DropPolicy.LandedSteersAlongAxis(DropPhase.Airborne, 3f, 4.32f) && !DropPolicy.LandedSteersAlongAxis(DropPhase.Landed, 3f, 0f),
        "RC173j: a landed Drop body past the far-side ratio keeps walking along the axis (no turn back to a settle point behind it)");
    Check(DropPolicy.InsideDrop(1.0f, 3f, -0.8f) && !DropPolicy.InsideDrop(0.1f, 3f, -0.8f) && !DropPolicy.InsideDrop(1.0f, 3f, -0.1f) &&
          !DropPolicy.InsideDrop(3.5f, 3f, -1.5f) && DropPolicy.InsideMinAlong == 0.2f && DropPolicy.InsideMinDescent == 0.3f,
        "RC173j: a body 0.2 m or more along the drop and 0.3 m or more below its staging point is inside the drop (#239): it arrived");

    Check(VaultClimbPolicy.LandsAtSettle(0.9f, 0.3f, 0.1f, 0.2f) && !VaultClimbPolicy.LandsAtSettle(0.9f, 0.8f, 0.1f, 0.2f) &&
          !VaultClimbPolicy.LandsAtSettle(0.9f, 0.3f, 0.7f, 0.2f) && !VaultClimbPolicy.LandsAtSettle(0.9f, 0.3f, 0.1f, 1.25f) &&
          !VaultClimbPolicy.LandsAtSettle(0.0f, 0.3f, 0.1f, 0.2f) && !VaultClimbPolicy.LandsAtSettle(0.9f, 0.3f, 0.1f, float.NaN),
        "RC173j: a Vault / Climb landing by the settle point (0.6 m, |dy| 0.5 m, measured |vy| <= 1 m/s, crossed) ends at once (no 0.3 s on the box)");
    Check(VaultClimbPolicy.LandingStableFor(true) == 0.10f && VaultClimbPolicy.LandingStableFor(false) == DropPolicy.LandingStableSeconds,
        "RC173j: a grounded landing needs 0.1 s stable, an ungrounded one the Drop's 0.3 s");
    var rs57 = new V3(0, 0, 0); var re57 = new V3(0, 1.5f, 1f);
    bool ri96 = VaultClimbPolicy.RunInPoint(rs57, re57, new V3(0, 0, -0.96f), new V3(0, 1.5f, 1.6f), out V3 rp96);
    bool ri11 = VaultClimbPolicy.RunInPoint(rs57, re57, new V3(0, 0, -1.1f), new V3(0, 1.5f, 1.6f), out V3 rp11);
    Check(Math.Abs(VaultClimbPolicy.RunInNoWalkBackMetres - 1.05f) < 1e-4f && ri96 && Math.Abs(rp96.Z + VaultClimbPolicy.LeadInMetres) < 1e-3f && !ri11,
        "RC173j: Climb #1000011 - a staging point 0.96 m back gets the 1.2 m run-in point (arriving within 0.45 m it would walk back); 1.1 m back is its own");

    float runUp57 = JumpPolicy.RunUpApproachMetres(false), sprintUp57 = JumpPolicy.RunUpApproachMetres(true);
    Check(Math.Abs(runUp57 - (JumpPolicy.StandingRunUpMetres(false, 0) - 0.4f + AgentStateMachine.ApproachArriveMetres + JumpPolicy.RunUpApproachMargin)) < 1e-4f &&
          sprintUp57 > runUp57 && runUp57 > 1f,
        "RC173j: the Jump approach point is the standing run-up less 0.4 m plus the 0.45 m arrival radius plus 0.1 m back (Run " + Math.Round(runUp57, 2) + " m, Sprint " + Math.Round(sprintUp57, 2) + " m)");
    bool ju57 = JumpPolicy.RunUpApproachPoint(new V3(0, 0, 0), new V3(3, 0, 0), new V3(-0.3f, 0.2f, 0), new V3(3.5f, 0, 0), false, out V3 jp57);
    bool jf57 = JumpPolicy.RunUpApproachPoint(new V3(0, 0, 0), new V3(3, 0, 0), new V3(-runUp57 - 0.2f, 0, 0), new V3(3.5f, 0, 0), false, out _);
    Check(ju57 && Math.Abs(jp57.X + runUp57) < 1e-3f && Math.Abs(jp57.Z) < 1e-4f && jp57.Y == 0.2f && !jf57,
        "RC173j: Jump #1000008 - a staging point 0.3 m back is approached at its run-up point (no walk back and turn); one already that far back is kept");
    Check(JumpPolicy.LandingWalksToSettle(1.2f) && !JumpPolicy.LandingWalksToSettle(0.4f) && !JumpPolicy.LandingWalksToSettle(float.NaN),
        "RC173j: a Jump landing short of the settle point walks to it (not along the takeoff direction past it)");

    float[] F57(float x, float y, float z) => new[] { x, y, z };
    var zig57 = new List<float[]> { F57(0f, 0f, 0f), F57(0.8f, 0f, 1.0f), F57(-0.2f, 0f, 1.4f), F57(0.6f, 0f, 2.4f), F57(0f, 0f, 4.7f) };
    var hz57 = LanePolicy.RemoveHairpins(zig57, null, out int hzn57);
    var sw57 = new List<float[]> { F57(0f, 0f, 0f), F57(0f, 0f, 3f), F57(-2f, 0f, 0f) };
    var hs57 = LanePolicy.RemoveHairpins(sw57, null, out int hsn57);
    var hb57 = LanePolicy.RemoveHairpins(zig57, (a, b) => false, out int hbn57);
    Check(hzn57 >= 1 && hz57.Count == zig57.Count - hzn57 && hz57[0] == zig57[0] && hz57[hz57.Count - 1] == zig57[zig57.Count - 1] &&
          hsn57 == 0 && hs57.Count == 3 && hbn57 == 0 && hb57.Count == zig57.Count && LanePolicy.RemoveHairpins(null, null, out _) == null,
        "RC173j: a lane that doubles back in short legs (#1000056) loses its hairpins (" + hzn57 + "); a switchback of long legs and a blocked shortcut keep theirs");
    var gl57 = LanePolicy.Create(new List<float[]> { F57(0f, 0f, 0f), F57(0f, 0f, 3f), F57(3f, 0f, 3f) });
    Check(LanePolicy.OnOutgoingLeg(gl57, 1, 1.0f, 3.3f) && !LanePolicy.OnOutgoingLeg(gl57, 1, 1.0f, 3.6f) && !LanePolicy.OnOutgoingLeg(gl57, 1, 2.0f, 3.1f) &&
          !LanePolicy.OnOutgoingLeg(gl57, 1, -0.3f, 3.1f) && !LanePolicy.OnOutgoingLeg(gl57, 0, 0f, 1f) && !LanePolicy.OnOutgoingLeg(null, 1, 1f, 3f),
        "RC173j: a body that ran wide of a gate corner onto the outgoing leg (within 0.45 m of it, 1.5 m of the vertex) is past the gate - no turn back to the vertex");

    Check(BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Teleport(2.5f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Teleport(1.5f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.VerticalFlip(true, 0.8f, -0.7f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.VerticalFlip(true, 0.3f, -0.7f) &&
          !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.VerticalFlip(false, 0.8f, -0.7f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.VerticalFlip(true, float.NaN, -0.7f) &&
          BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Circled(354f) && !BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.Circled(200f),
        "RC173j: the quality record counts a 2 m frame step as a teleport (not a jump), bounces from measured vertical reversals, 300 degrees one way as circling");
    var tm57 = new BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.TurnMeter();
    for (int i = 0; i <= 72; i++) { double a = i * 5.0 * Math.PI / 180.0; tm57.Add((float)Math.Sin(a) * 2f, (float)Math.Cos(a) * 2f); }
    float circle57 = tm57.MaxAbs;
    tm57.Reset();
    for (int i = 0; i <= 40; i++) { double a = (i % 2 == 0 ? 20.0 : -20.0) * Math.PI / 180.0; tm57.Add((float)Math.Sin(a) * 2f, (float)Math.Cos(a) * 2f); }
    float weave57 = tm57.MaxAbs;
    tm57.Add(0.1f, 0.1f);
    Check(Math.Abs(circle57 - 360f) < 1f && weave57 <= 40.5f && tm57.MaxAbs == weave57,
        "RC173j: the turn meter reads a full circle as " + Math.Round(circle57) + " degrees and a weave as " + Math.Round(weave57) + " (slow frames ignored)");

    string ah57 = Read("CoreV2", "Agent", "AgentHost.cs"), ac57 = Read("CoreV2", "Agent", "AgentCrowd.cs"), de57 = Read("CoreV2", "Agent", "DropExecutor.cs"),
           ve57 = Read("CoreV2", "Agent", "VaultClimbExecutor.cs"), je57 = Read("CoreV2", "Agent", "JumpExecutor.cs"), we57 = Read("CoreV2", "Agent", "WalkExecutor.cs"),
           lp57 = Read("CoreV2", "Agent", "LanePolicy.cs"), at57 = Read("CoreV2", "Agent", "AgentTrail.cs"), mq57 = Read("CoreV2", "Diagnostics", "MotionQuality.cs"),
           rt57 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(de57.Contains("VerticalSpeed = verticalSpeed.Update(pos.y, now)") && de57.Contains("DropPolicy.LandedSteersAlongAxis(r.Phase, along, length)") &&
          ve57.Contains("VaultClimbPolicy.LandsAtSettle(Forward, Planar(pos, settle), pos.y - settle.y, vy)") && ve57.Contains("VaultClimbPolicy.LandingStableFor(grounded)") &&
          je57.Contains("JumpPolicy.LandingWalksToSettle(Planar(pos, settle))") && je57.Contains("verticalSpeed.Update(pos.y, now)") &&
          ah57.Contains("bodyVerticalSpeed.Update(player.Position.y, now)") && ah57.Contains("edgeClass == EdgeClass.Jump ? JumpRunUpPoint() : null") &&
          ac57.Contains("BodyInsideDrop(p)") && ac57.Contains("DropPolicy.InsideDrop(") && ac57.Contains("JumpPolicy.RunUpApproachPoint(") &&
          we57.Contains("LanePolicy.RemoveHairpins(points, ShortcutOpen, out int hairpins)") && lp57.Contains("LanePolicy.OnOutgoingLeg(Lane, GateVertex, px, pz)") &&
          ah57.Contains("turned = TurnTrace()") && at57.Contains("turned = TurnTrace()") && ah57.Contains("rc173j = new {") &&
          mq57.Contains("\"circling\"") && mq57.Contains("teleports"),
        "RC173j: the executors use the measured vertical speed, the approach / landing / lane rules are wired and the crossings report how far they turned");
    Check(!rt57.Contains("VerticalSpeedMeter") && !rt57.Contains("RemoveHairpins") && !rt57.Contains("RunUpApproach") && !rt57.Contains("LandsAtSettle") && !rt57.Contains("InsideDrop"),
        "RC173j: no RC173j rule lives in FollowerTraversalTestRuntime.cs");

    // 58 RC173k: raid 20261119-230430 (bigmap). Ghost stood on the wagon floor at Vault #126's start (ep28) while the trail still
    // owed the 0.64 m PhysicalCorridor #1000027 up onto it (ep27): down, round and up again, 683 degrees. A Walk step whose later
    // step's start the body already stands at is passed. Climb #1000060 read 546 / 574 degrees from the ClimbUp animation frames.
    TrailEpisode E58(int id, int s, int e, string kind, V3 a, V3 b) => new TrailEpisode { EpisodeId = id, StartSeq = s, EndSeq = e, Kind = kind, RawStart = a, RawEnd = b, Entry = a, Exit = b };
    var wagon58 = new List<TrailEpisode>
    {
        E58(27, 647, 655, "PhysicalCorridor", new V3(466.50f, 5.73f, -142.53f), new V3(466.28f, 5.96f, -141.93f)),
        E58(28, 657, 663, "Vault", new V3(466.0f, 6.18f, -141.92f), new V3(464.31f, 4.22f, -141.83f))
    };
    Func<TrailEpisode, bool> walk58 = e => e.Kind == "PhysicalCorridor" || e.Kind == "WalkThrough";
    V3 ghost58 = new V3(466.16f, 6.01f, -142.4f);
    int later58 = TrailPolicy.StandsAtLaterStart(wagon58, 0, ghost58, 700, walk58, (a, b) => true, out int to58);
    Check(later58 == 1 && to58 == 655,
        "RC173k: Ghost on the wagon floor 0.5 m from Vault #126's start passes the owed 0.64 m PhysicalCorridor up onto it (cursor to its end, 655)");
    Check(TrailPolicy.StandsAtLaterStart(wagon58, 0, ghost58, 700, walk58, null, out _) == 1,
        "RC173k: no clearance check given counts as clear");
    Check(TrailPolicy.StandsAtLaterStart(wagon58, 0, new V3(466.5f, 5.73f, -142.53f), 700, walk58, (a, b) => true, out int none58) == -1 && none58 == -1 &&
          TrailPolicy.StandsAtLaterStart(wagon58, 0, new V3(466.9f, 6.18f, -141.92f), 700, walk58, (a, b) => true, out _) == -1 &&
          TrailPolicy.StandsAtLaterStart(wagon58, 0, new V3(466.0f, 5.68f, -141.92f), 700, walk58, (a, b) => true, out _) == -1,
        "RC173k: a body at the Walk step's own start, 0.9 m from the later start, or 0.5 m below it does not pass the Walk step");
    Check(TrailPolicy.StandsAtLaterStart(wagon58, 0, ghost58, 700, walk58, (a, b) => false, out _) == -1,
        "RC173k: a wall or a gap on the NavMesh between the body and the later start keeps the Walk step");
    Check(TrailPolicy.StandsAtLaterStart(wagon58, 0, ghost58, 656, walk58, (a, b) => true, out _) == -1,
        "RC173k: a later step the player has not started yet is not a reason to pass");
    Check(TrailPolicy.StandsAtLaterStart(wagon58, 1, new V3(464.31f, 4.22f, -141.83f), 700, walk58, (a, b) => true, out _) == -1 &&
          TrailPolicy.StandsAtLaterStart(wagon58, 0, ghost58, 700, e => false, (a, b) => true, out _) == -1,
        "RC173k: only Walk class steps are passed (a Vault / Climb / Drop / Jump is never skipped this way)");
    var gap58 = new List<TrailEpisode>
    {
        E58(1, 10, 15, "WalkThrough", new V3(0f, 0f, 0f), new V3(0f, 0f, 3f)),
        E58(2, 16, 20, "Vault", new V3(0f, 0f, 5.2f), new V3(0f, 0f, 7f))
    };
    Check(TrailPolicy.StandsAtLaterStart(gap58, 0, new V3(0f, 0f, 5.2f), 30, walk58, (a, b) => true, out _) == -1,
        "RC173k: a later step that starts 2.2 m past the Walk step's end is not the next step of the same way");
    var multi58 = new List<TrailEpisode>
    {
        E58(1, 10, 14, "WalkThrough", new V3(0f, 0f, 0f), new V3(0f, 0f, 1.5f)),
        E58(2, 13, 18, "PhysicalCorridor", new V3(0f, 0f, 1.6f), new V3(0f, 0.4f, 3f)),
        E58(3, 19, 24, "Climb", new V3(0f, 0.45f, 3.3f), new V3(0f, 1.6f, 3.8f))
    };
    Check(TrailPolicy.StandsAtLaterStart(multi58, 0, new V3(0.1f, 0.4f, 3.1f), 30, walk58, (a, b) => true, out int to58b) == 2 && to58b == 18 &&
          TrailPolicy.StandsAtLaterStart(multi58, 0, new V3(0f, 0f, 1.7f), 30, walk58, (a, b) => true, out int to58c) == 1 && to58c == 14,
        "RC173k: two Walk steps in a row are passed to the Climb the body stands at (cursor to the second one's end); at the second Walk only the first is passed");
    Check(TrailPolicy.StandsAtLaterStart(null, 0, ghost58, 700, walk58, null, out _) == -1 && TrailPolicy.StandsAtLaterStart(wagon58, 5, ghost58, 700, walk58, null, out _) == -1 &&
          TrailPolicy.StandsAtLaterStart(wagon58, 0, new V3(float.NaN, 0f, 0f), 700, walk58, null, out _) == -1,
        "RC173k: no episodes, an index out of range or an unknown body never passes a step");

    var tm58 = new BotTraversal.CoreV2.Diagnostics.MotionQualityPolicy.TurnMeter();
    float[] climb58 = { 0f, 120f, -120f, 0f, 120f, -120f, 0f, 90f, 0f };   // heading jitter of the ClimbUp frames, then straight on
    void Feed58(bool flag) { tm58.Reset(); for (int i = 0; i < climb58.Length; i++) { double a = climb58[i] * Math.PI / 180.0; tm58.Add((float)Math.Sin(a) * 2f, (float)Math.Cos(a) * 2f, flag && i > 0 && i < climb58.Length - 1); } }
    Feed58(false); float raw58 = tm58.MaxAbs;
    Feed58(true); float gated58 = tm58.MaxAbs;
    Check(raw58 >= 300f && gated58 < 1f,
        "RC173k: Climb animation frames read " + Math.Round(raw58) + " degrees turned; with the action frames left out " + Math.Round(gated58) + " (the heading before the action is not compared with the one after it)");

    Check(BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.Walk, 3f) == 1f &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.VaultClimb, 1.5f) == 2f &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.Jump, 3f) == 2f &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.Drop, 0.6f) == 1f &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.Walk, 0.3f) == 0.5f &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.VaultClimb, float.NaN) == 1.5f &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ExpectedSeconds(BotTraversal.CoreV2.Knowledge.EdgeClass.Walk, -4f) == 0.5f,
        "RC173k: TraversalApi expected seconds = the walk at 3 m/s plus the action (Vault / Climb 1.5, Jump 1.0, Drop 0.8), at least 0.5 s");

    BotTraversal.Api.ApiRegistry.ResetRaid();
    var h58a = BotTraversal.Api.ApiRegistry.Suppress("p58", "cutscene");
    var h58b = BotTraversal.Api.ApiRegistry.Suppress("p58", "climb");
    bool both58 = BotTraversal.Api.ApiRegistry.ReasonOf("p58") == "cutscene" && BotTraversal.Api.ApiRegistry.OpenFor("p58") == 2 && BotTraversal.Api.ApiRegistry.Open == 2;
    h58a.Dispose(); h58a.Dispose();
    bool one58 = BotTraversal.Api.ApiRegistry.ReasonOf("p58") == "climb" && BotTraversal.Api.ApiRegistry.OpenFor("p58") == 1 && BotTraversal.Api.ApiRegistry.SuppressionsClosed == 1;
    h58b.Dispose();
    bool free58 = BotTraversal.Api.ApiRegistry.ReasonOf("p58") == null && BotTraversal.Api.ApiRegistry.Open == 0 && BotTraversal.Api.ApiRegistry.SuppressionsOpened == 2 &&
                  BotTraversal.Api.ApiRegistry.SuppressionsClosed == 2 && BotTraversal.Api.ApiRegistry.ReasonOf(null) == null && BotTraversal.Api.ApiRegistry.OpenFor(null) == 0;
    BotTraversal.Api.ApiRegistry.Nothing.Dispose();
    Check(both58 && one58 && free58 && BotTraversal.Api.ApiRegistry.Open == 0,
        "RC173k: Suppress handles of several callers add up (the oldest reason is shown), a second Dispose does nothing, the bot is free after the last one");
    var h58c = BotTraversal.Api.ApiRegistry.Suppress("p58", "raid");
    BotTraversal.Api.ApiRegistry.ResetRaid();
    h58c.Dispose();
    Check(BotTraversal.Api.ApiRegistry.Open == 0 && BotTraversal.Api.ApiRegistry.ReasonOf("p58") == null && BotTraversal.Api.ApiRegistry.SuppressionsClosed == 0 &&
          BotTraversal.Api.ApiRegistry.SuppressionsOpened == 0,
        "RC173k: a new raid ends every suppression and its counters; an old handle disposed afterwards changes nothing");

    Check(PitFollowerPolicy.ApiHold("cutscene", false) == "api:cutscene" && PitFollowerPolicy.ApiHold("cutscene", true) == null && PitFollowerPolicy.ApiHold(null, false) == null &&
          PitFollowerPolicy.EndsRoute(PitFollowerPolicy.ApiHold("x", false)),
        "RC173k: a suppressed PIT follower is held like a PIT command (BT's route ends) except while BT holds its body (that crossing is finished first)");

    string ta58 = Read("CoreV2", "Api", "TraversalApi.cs"), ah58 = Read("CoreV2", "Agent", "AgentHost.cs"), at58 = Read("CoreV2", "Agent", "AgentTrail.cs"),
           th58 = Read("CoreV2", "Follow", "TrailHost.cs"), pd58 = Read("CoreV2", "Follow", "PitTrailDriver.cs"), gb58 = Read("CoreV2", "Host", "GeneralBots.cs"),
           mq58 = Read("CoreV2", "Diagnostics", "MotionQuality.cs"),
           pl58 = File.ReadAllText(Directory.GetFiles(src, "BotTraversalPlugin.cs", SearchOption.AllDirectories).First()),
           rt58 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    Check(th58.Contains("if (oi >= 0 && PassDoneWalks(bot, f, oi, body, leaderSeq, now)) oi = TrailPolicy.FirstOwed(Episodes, f.Cursor, leaderSeq);") &&
          th58.Contains("if (ni >= 0 && PassDoneWalks(bot, f, ni, body, leaderSeq, now)) ni = TrailPolicy.NextOwedAfter(Episodes, f.Cursor, leaderSeq, previousEpisode);") &&
          th58.Contains("TrailPolicy.StandsAtLaterStart(") && th58.Contains("\"v2.trail.atLaterStart\"") && th58.Contains("NavMesh.Raycast("),
        "RC173k: the trail passes done Walk steps both when it picks the first owed step and when it picks the next one, with an open NavMesh line to the later start");
    Check(mq58.Contains("s.Window.Turn.Add(v.x, v.z, ActionState(player));") && ah58.Contains("crossingTurn.Add(player.Velocity.x, player.Velocity.z, ActionState(player));") &&
          mq58.Contains("MotionDriver.IsActionState(p.CurrentStateName)"),
        "RC173k: both turn meters (movement windows and crossings) leave out EFT action-state frames");
    int start58 = ah58.IndexOf("ApiStart();   // RC173k"), cross58 = ah58.IndexOf("\"v2.agent.crossing\"");
    // RC173y migration: the enter.api section mark sits between ApiStart() and the event (was: cross58 - start58 < 200)
    Check(start58 > 0 && cross58 > start58 && cross58 - start58 < 360 &&
          ah58.Contains("ApiEnd(!partial);") && ah58.Contains("ApiEnd(false);   // RC173k\n") && ah58.Contains("ApiEnd(false);   // RC173k: a crossing that ends without a result") &&
          at58.Contains("ApiEnd(true);   // RC173k") && ah58.Contains("if (apiStarted) return;") &&
          ah58.Contains("ApiPolicy.ExpectedSeconds(edgeClass, planar)") && ah58.Contains("api = global::BotTraversal.Api.ApiRegistry.Summary()"),
        "RC173k: TraversalStarted is raised once per crossing next to v2.agent.crossing; TraversalEnded on Crossed / ChainCrossed (ok), Detour and Reset (not ok)");
    Check(ah58.Contains("if (global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId) != null)") && ah58.Contains("EndFor(bot, \"apiSuppressed\")") &&
          gb58.Contains("if (global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId) != null) return false;") &&
          pd58.Split(new[] { "PitFollowerPolicy.ApiHold(global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId), AgentHost.HoldsBody(bot)) ?? PitFollowerPolicy.HoldReason(st, busy)" }, StringSplitOptions.None).Length == 3 &&
          pl58.Contains("global::BotTraversal.Api.ApiRegistry.ResetRaid();"),
        "RC173k: Suppress reaches the agent roster, general bots' link visibility, both PIT hold sites; every raid starts with no suppression");
    // RC173l migration: ApiVersion is 2 (RegisterSimpleMover / RegisterMover / OpenPathScope added; v1 members unchanged).
    // Was: ta58.Contains("public const int ApiVersion = 1;") and TraversalApi.ApiVersion == 1
    // RC173u migration: ApiVersion is 3 (IsPostureHeld added; v1 / v2 members unchanged). Was: ta58.Contains("public const int ApiVersion = 2;")
    Check(ta58.Contains("public static class TraversalApi") && ta58.Contains("public const int ApiVersion = 3;") && ta58.Contains("public struct TraversalInfo") &&
          ta58.Contains("public const string PluginGuid = \"bottraversal.standalone\";") && pl58.Contains("[BepInPlugin(\"bottraversal.standalone\"") &&
          ta58.Contains("namespace BotTraversal.Api") && ta58.Contains("catch (Exception ex) { Fault(ex); Started.RemoveAt(i); }") &&
          ta58.Contains("catch (Exception ex) { Fault(ex); Ended.RemoveAt(i); }") && BotTraversal.Api.TraversalApi.ApiVersion >= 1 &&
          BotTraversal.Api.TraversalApi.PluginGuid == "bottraversal.standalone",
        "RC173k: TraversalApi v1 is public in BotTraversal.Api, its GUID is the plugin's, a subscriber that throws is removed and counted");
    Check(!rt58.Contains("StandsAtLaterStart") && !rt58.Contains("PassDoneWalks") && !rt58.Contains("ApiRegistry") && !rt58.Contains("TraversalApi") && !rt58.Contains("ActionState("),
        "RC173k: no RC173k rule lives in FollowerTraversalTestRuntime.cs");
    // 59 RC173l: raid 20261120-104816 (bigmap). DropDown #1000017 (settle 1.51 m along the axis) sprinted on, landed 6.06 m along,
    // ran off the next ledge 2.93 m below the settle point and walked back toward the staging point above until it was teleported.
    // After the extraction the game moved the player 500 m up (y 499.56): both followers chased the last breadcrumb and circled.
    Check(DropPolicy.LandedStops(DropPhase.Landed, 6.06f, 1.51f) && DropPolicy.LandedStops(DropPhase.Landed, 2.02f, 1.51f) &&
          !DropPolicy.LandedStops(DropPhase.Landed, 1.9f, 1.51f) && !DropPolicy.LandedStops(DropPhase.Airborne, 6.06f, 1.51f) &&
          !DropPolicy.LandedStops(DropPhase.WalkOff, 6.06f, 1.51f) && !DropPolicy.LandedStops(DropPhase.Landed, float.NaN, 1.51f) &&
          !DropPolicy.LandedStops(DropPhase.Landed, 3f, 0f) && DropPolicy.LandedStopPastSettleMetres == 0.5f,
        "RC173l: a landed Drop body more than 0.5 m past its settle point stands (#1000017: 6.06 m along a 1.51 m axis), never in the air or while walking off");
    Check(DropPolicy.LowerOnTheWay(true, 2.93f, true) && !DropPolicy.LowerOnTheWay(false, 2.93f, true) && !DropPolicy.LowerOnTheWay(true, 2.93f, false) &&
          !DropPolicy.LowerOnTheWay(true, DropPolicy.LowerFloorMaxMetres + 0.1f, true) && !DropPolicy.LowerOnTheWay(true, 0f, true) &&
          !DropPolicy.LowerOnTheWay(true, -1f, true) && !DropPolicy.LowerOnTheWay(true, float.NaN, true),
        "RC173l: a Drop that fell 2.93 m below its settle point onto the plain NavMesh, with the way on open from there, landed on the way (not above 5 m, not without a way on)");
    FailureLadder.Input X59(bool lower, bool settle) => new FailureLadder.Input
    {
        Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.FellShort, Side = BodySide.ExitSide }, EdgeClass = EdgeClass.Drop,
        HasRoomToRestage = true, EntryStillValid = true, PathExistsWithoutEdge = true, IsFollower = true, SettleReachableOnNavMesh = settle,
        LandedLowerOnWay = lower, Now = 0f, FinalDeadline = 8f
    };
    var low59 = FailureLadder.Next(X59(true, false));
    var none59 = FailureLadder.Next(X59(false, false));
    var both59 = FailureLadder.Next(X59(true, true));
    Check(low59.Step == RecoveryStep.TreatAsPartial && !low59.Final && none59.Step == RecoveryStep.UnstickToNearestEnd &&
          none59.SkippedBecause == "TreatAsPartial:settleUnreachable" && both59.Step == RecoveryStep.TreatAsPartial,
        "RC173l: an exit-side Drop that landed lower on the way is finished there (TreatAsPartial), not unstuck back up or teleported; without it the RC169 order stands");
    var mid59 = X59(true, false); mid59.Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.OffCourse, Side = BodySide.Middle };
    Check(FailureLadder.Next(mid59).Step == RecoveryStep.UnstickToNearestEnd,
        "RC173l: only the exit side reads the lower landing (a body in the middle still goes to the nearer end)");

    Check(TrailPolicy.LeaderOffMap(499.56f, -0.42f) && TrailPolicy.LeaderOffMap(-60f, 0f) && !TrailPolicy.LeaderOffMap(49f, 0f) &&
          !TrailPolicy.LeaderOffMap(12f, 3f) && !TrailPolicy.LeaderOffMap(float.NaN, 0f) && !TrailPolicy.LeaderOffMap(499f, float.NaN) &&
          TrailPolicy.LeaderOffMapMetres == 50f,
        "RC173l: a leader 500 m above the ground it last stood on (extracted, y 499.56 over -0.42) is off the map; a roof or a stairwell is not");

    var S59 = BotTraversal.CoreV2.Agent.ApiPolicy.MoverSync.Suspend; var R59 = BotTraversal.CoreV2.Agent.ApiPolicy.MoverSync.Resume;
    var F59 = BotTraversal.CoreV2.Agent.ApiPolicy.MoverSync.Forget; var N59 = BotTraversal.CoreV2.Agent.ApiPolicy.MoverSync.None;
    Func<bool, bool, bool, bool, BotTraversal.CoreV2.Agent.ApiPolicy.MoverSync> sync59 = BotTraversal.CoreV2.Agent.ApiPolicy.Sync;
    Check(sync59(false, true, true, true) == S59 && sync59(false, true, false, true) == N59 && sync59(false, false, true, true) == N59 &&
          sync59(true, true, true, true) == N59 && sync59(true, false, true, true) == R59 && sync59(true, false, false, true) == R59 &&
          sync59(true, true, true, false) == F59 && sync59(true, false, true, false) == F59 && sync59(false, true, true, false) == N59,
        "RC173l: an external mover is told Suspend once when BT takes a body it drives, Resume once when BT lets go; a disabled or removed one is never called again (its bots are forgotten)");
    // the agent's states through a crossing, once a frame: Tracking, Queue, Approach, Execute, Exit, Rejoin, Idle
    bool[] holds59 = { false, false, true, true, true, false, false };
    bool sus59 = false; int s59 = 0, r59 = 0;
    foreach (bool h in holds59)
    {
        var a = sync59(sus59, h, true, true);
        if (a == S59) { s59++; sus59 = true; } else if (a == R59) { r59++; sus59 = false; }
    }
    Check(s59 == 1 && r59 == 1 && !sus59, "RC173l: one crossing (Approach .. Exit held, Rejoin not) suspends the mover once and resumes it once");
    Check(BotTraversal.CoreV2.Agent.ApiPolicy.ValidMoverId("QuestingBots.walk") && BotTraversal.CoreV2.Agent.ApiPolicy.ValidMoverId(new string('a', 64)) &&
          !BotTraversal.CoreV2.Agent.ApiPolicy.ValidMoverId(new string('a', 65)) && !BotTraversal.CoreV2.Agent.ApiPolicy.ValidMoverId("") &&
          !BotTraversal.CoreV2.Agent.ApiPolicy.ValidMoverId(null) && !BotTraversal.CoreV2.Agent.ApiPolicy.ValidMoverId("a\nb"),
        "RC173l: a mover id is 1 - 64 characters with no control characters");
    Func<bool, bool, float, float, float, bool> stale59 = BotTraversal.CoreV2.Agent.ApiPolicy.SimpleRouteStale;
    Check(stale59(false, true, 0f, 0f, 0f) && !stale59(true, true, 10f, 10f, 10f) && !stale59(true, false, 3f, 9f, 0.2f) &&
          stale59(true, false, 1.6f, 0f, 1f) && stale59(true, false, 0f, 4.1f, 1f) && stale59(true, false, 0f, 0f, 5.1f) &&
          !stale59(true, false, 1.5f, 4f, 5f) && stale59(true, false, float.NaN, 0f, 1f) && stale59(true, false, 0f, 0f, float.NaN),
        "RC173l: a simple mover's way is planned again when its destination moved 1.5 m, the body left it by 4 m or it is 5 s old - never while the agent works on it, at most twice a second");
    var c59 = new List<V3> { new V3(0f, 0f, 0f), new V3(0f, 0f, 5f), new V3(5f, 0f, 5f), new V3(5f, 0f, 10f) };
    Func<IList<V3>, V3, int, int> ci59 = BotTraversal.CoreV2.Agent.ApiPolicy.CornerIndex;
    Check(ci59(c59, new V3(0f, 0f, 1f), 1) == 1 && ci59(c59, new V3(0f, 0f, 4.5f), 1) == 2 && ci59(c59, new V3(2f, 0f, 5f), 1) == 2 &&
          ci59(c59, new V3(5.2f, 0f, 6f), 1) == 3 && ci59(c59, new V3(0f, 0f, 1f), 3) == 3 && ci59(null, new V3(0f, 0f, 0f), 1) == -1 &&
          ci59(new List<V3> { new V3(1f, 0f, 1f) }, new V3(0f, 0f, 0f), 1) == 0 && ci59(c59, new V3(0f, 0f, 1f), -1) == 1,
        "RC173l: the corner a body walks to on BT's planned way: past corners within 0.75 m and corners it is already beyond, never back");
    Func<IList<V3>, V3, float> dr59 = BotTraversal.CoreV2.Agent.ApiPolicy.DistanceToRoute;
    Check(Math.Abs(dr59(c59, new V3(1f, 0f, 2f)) - 1f) < 1e-4f && Math.Abs(dr59(c59, new V3(3f, 7f, 5f))) < 1e-4f &&
          float.IsPositiveInfinity(dr59(new List<V3>(), new V3(0f, 0f, 0f))) && Math.Abs(dr59(new List<V3> { new V3(3f, 0f, 4f) }, new V3(0f, 0f, 0f)) - 5f) < 1e-4f,
        "RC173l: the planar distance from the body to the way (its nearest segment; height ignored)");
    Check(BotTraversal.CoreV2.Agent.ApiPolicy.ResumeCorner(3, 10) == 5 && BotTraversal.CoreV2.Agent.ApiPolicy.ResumeCorner(8, 10) == 9 &&
          BotTraversal.CoreV2.Agent.ApiPolicy.ResumeCorner(0, 1) == -1 && BotTraversal.CoreV2.Agent.ApiPolicy.ResumeCorner(-1, 5) == -1,
        "RC173l: a full mover goes on from the corner after the link's far end (start + 2, clamped), as BotMover's AdvanceCorner");

    string de59 = Read("CoreV2", "Agent", "DropExecutor.cs"), ah59 = Read("CoreV2", "Agent", "AgentHost.cs"), ar59 = Read("CoreV2", "Agent", "AgentRecovery.cs"),
           fl59 = Read("CoreV2", "Arbitration", "FailureLadder.cs"), th59 = Read("CoreV2", "Follow", "TrailHost.cs"), or59 = Read("CoreV2", "Routing", "OrbitRoutes.cs"),
           gb59 = Read("CoreV2", "Host", "GeneralBots.cs"), ta59 = Read("CoreV2", "Api", "TraversalApi.cs"), em59 = Read("CoreV2", "Api", "ExternalMovers.cs"),
           ma59 = Read("CoreV2", "Routing", "MoverAdapters.cs"),
           pl59 = File.ReadAllText(Directory.GetFiles(src, "BotTraversalPlugin.cs", SearchOption.AllDirectories).First()),
           rt59 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    int stop59 = de59.IndexOf("if (DropPolicy.LandedStops(r.Phase, along, length)) { LandedStopFrames++; return ExecutorStatus.Running; }"),
        steer59 = de59.IndexOf("DropPolicy.LandedSteersAlongAxis(r.Phase, along, length)"), air59 = de59.IndexOf("if (!grounded && axis.sqrMagnitude > 0f) { direction = axis; return ExecutorStatus.Running; }");
    Check(air59 > 0 && stop59 > air59 && steer59 > stop59 && de59.Contains("LandedStopFrames = SprintReleases = 0;   // RC173l") &&
          ah59.Contains("(edgeClass == EdgeClass.Drop && dir.sqrMagnitude < 1e-6f)") &&
          ah59.Contains("if (edgeClass == EdgeClass.Drop && status == ExecutorStatus.Running && MotionDriver.ReleaseSprint(lease)) { drop.SprintReleases++; AgentHost.DropSprintReleases++; }"),
        "RC173l: the Drop executor keeps the air axis, then stands the landed body past the settle point before it steers on; a Drop never sprints and a zero input is a stop");
    Check(ar59.Contains("DropPolicy.LowerOnTheWay(OnPlainNavMesh(body, 0.35f, 0.4f), settle.y - body.y, WayOnFrom(body, pre.IsFollower, pre.PathExistsWithoutEdge))") &&
          ar59.Contains("TrailHost.LeaderGround(out Vector3 leader)") && fl59.Contains("if (i.LandedLowerOnWay) return Step(RecoveryStep.TreatAsPartial, left, skipped);"),
        "RC173l: the ladder's lower landing is read from the body on the plain NavMesh and a plain path on (a follower: to the player's newest point on the NavMesh)");
    Check(th59.Contains("if (standIn && TrailPolicy.LeaderOffMap(lp.y, target.y)) return LeaderGone(bot, f, lp, target);") &&
          th59.Contains("\"v2.trail.leaderOffMap\"") && th59.Contains("Reason = \"leaderOffMap\""),
        "RC173l: a follower whose leader is off the map stops (one v2.trail.leaderOffMap per stretch)");
    int ext59 = or59.IndexOf("global::BotTraversal.Api.ExternalMovers.TryGetRoute(bot, out route, out corners, out index)"), orb59 = or59.IndexOf("OrbitRoutes.TryGetRoute(bot, out route, out corners, out index)");
    int reiss59 = ah59.IndexOf("return global::BotTraversal.Api.ExternalMovers.Reissue(Bot, er);"), left59 = ah59.IndexOf("OrbitRoutes.ReissuesLeftToOrbit++");
    int tick59 = ah59.IndexOf("TickAgents(now, true);"), etick59 = ah59.IndexOf("global::BotTraversal.Api.ExternalMovers.Tick(Roster);");
    Check(ext59 > 0 && orb59 > ext59 && reiss59 > 0 && left59 > reiss59 && etick59 > tick59 && etick59 - tick59 < 120 &&
          ah59.Contains("global::BotTraversal.Api.ExternalMovers.Tick(null);") && ah59.Contains("global::BotTraversal.Api.ExternalMovers.NoteDetour(Bot);") &&
          or59.Contains("!(route is global::BotTraversal.Api.ExternalRoute)") && or59.Contains("route is global::BotTraversal.Api.ExternalRoute ? true") &&
          gb59.Contains("if (global::BotTraversal.Api.ExternalMovers.SimpleDrives(bot)) return 0;") &&
          pl59.Contains("global::BotTraversal.Api.ExternalMovers.ResetRaid();") && ma59.Contains("external = global::BotTraversal.Api.ExternalMovers.Summary()"),
        "RC173l: an external mover's route is read before ORBIT's and BotMover's, re-issued through the mover, synced right after the agents' tick (and with the scope off); a simple mover's own queries never see a link");
    int catches59 = em59.Split(new[] { "catch (Exception ex) { Disable(r, ex, " }, StringSplitOptions.None).Length - 1;
    Check(catches59 >= 5 && em59.Contains("using (NavQueryObserver.Scope(areas)) ok = NavMesh.CalculatePath(from, to, NavMesh.AllAreas, Scratch);") &&
          em59.Contains("switch (ApiPolicy.Sync(suspended, holdsBody, r != null, r == null || r.Enabled))") &&
          em59.Contains("if (r == null || r.Simple || AgentHost.HoldsBody(bot)) { ScopeRefusals++; return ApiRegistry.Nothing; }") &&
          em59.Contains("using (NavQueryObserver.Scope(AgentHost.VisibleAreas(bot, false)))"),
        "RC173l: every mover callback runs in a try that disables its registration; BT plans a simple mover's way in its own scope; a full mover sees the links only in OpenPathScope and BT's calls into it");
    // RC173u migration: ApiVersion is 3 (IsPostureHeld added; the v2 members below unchanged). Was: "ApiVersion = 2;" and ApiVersion == 2
    Check(ta59.Contains("public const int ApiVersion = 3;") && BotTraversal.Api.TraversalApi.ApiVersion >= 2 && ta59.Contains("public interface ITraversalMover") &&
          ta59.Contains("public static IDisposable RegisterSimpleMover(string moverId, Func<BotOwner, bool> drives, TryGetDestination getDestination,") &&
          ta59.Contains("public static IDisposable RegisterMover(ITraversalMover mover)") && ta59.Contains("public static IDisposable OpenPathScope(BotOwner bot)") &&
          ta59.Contains("public delegate bool TryGetDestination(BotOwner bot, out Vector3 destination);") &&
          ta59.Contains("bool TryGetActivePath(BotOwner bot, out Vector3[] corners, out int currentIndex, out Vector3 destination, out int revision);") &&
          ta59.Contains("bool ResumeAt(BotOwner bot, int revision, int cornerIndexAfter);") && ta59.Contains("bool Repath(BotOwner bot, int areaMask);") &&
          ta59.Contains("public static IDisposable Suppress(BotOwner bot, string reason)") && ta59.Contains("public static bool IsTraversing(BotOwner bot)"),
        "RC173l: TraversalApi v2 adds RegisterSimpleMover / RegisterMover / OpenPathScope and ITraversalMover as in Interfaces section 10; every v1 member is kept");
    Check(!rt59.Contains("ExternalMovers") && !rt59.Contains("LeaderOffMap") && !rt59.Contains("LandedStops") && !rt59.Contains("LowerOnTheWay") && !rt59.Contains("ITraversalMover"),
        "RC173l: no RC173l rule lives in FollowerTraversalTestRuntime.cs");

    // 60 RC173m: raid 20261120-121921 (bigmap g2). General causes, each fixed for every link / bot:
    //  - WalkThrough #222 (5.11 m): Leon came off the previous step 1.41 m into the passage, 0.09 m off the lane; the approach
    //    walked him back to the staging point behind him (turned round, approachStalled, Restage). Knight the same at 1530 s.
    //    A body inside a Walk passage starts there (the lane is cut at the body anyway).
    //  - Knight's RetrySame at #222 gave way to a closer teammate and Ghost's RetrySame at Jump #89 waited 0.08 m from the
    //    staging point behind a crossing teammate: both steps ran out while waiting in line and the ladder teleported them.
    //    A retry that reaches the line ends there ("requeued", twice per crossing at most).
    //  - Ghost's queue at Jump #89 timed out at the 10 s hard limit while Knight was crossing (a 13 s run-up crossing):
    //    the time another bot is crossing does not count toward the hard limit (at most 20 s of it).
    Check(BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(1.41f, 5.11f, 0.09f, 0.05f) &&
          !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(1.41f, 5.11f, 0.65f, 0.05f) &&
          !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(1.41f, 5.11f, 0.30f, 0.95f) &&
          !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(0.20f, 5.11f, 0.09f, 0f) &&
          !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(4.70f, 5.11f, 0.09f, 0f) &&
          BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(4.60f, 5.11f, 0.59f, -0.79f) &&
          !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(0.5f, 0.75f, 0f, 0f) &&
          !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(float.NaN, 5.11f, 0.09f, 0f) && !BotTraversal.CoreV2.Agent.WalkPolicy.InsideWalk(1.41f, 5.11f, float.NaN, 0f),
        "RC173m: a body 1.41 m into a 5.11 m Walk passage, 0.09 m off its lane, is inside it (WalkThrough #222); 0.65 m off the lane, 0.95 m above it, 0.2 m in or within 0.5 m of the end is not");
    var lane60 = new System.Collections.Generic.List<BotTraversal.CoreV2.Knowledge.V3> { new BotTraversal.CoreV2.Knowledge.V3(0f, 0f, 0f), new BotTraversal.CoreV2.Knowledge.V3(5f, 0f, 0f), new BotTraversal.CoreV2.Knowledge.V3(5f, 1f, 5f) };
    float d60a = BotTraversal.CoreV2.Agent.WalkPolicy.LaneDistance(lane60, new BotTraversal.CoreV2.Knowledge.V3(2f, 0.3f, 0.4f), out var q60a);
    float d60b = BotTraversal.CoreV2.Agent.WalkPolicy.LaneDistance(lane60, new BotTraversal.CoreV2.Knowledge.V3(5.5f, 0f, 2.5f), out var q60b);
    Check(Math.Abs(d60a - 0.4f) < 1e-4f && Math.Abs(q60a.X - 2f) < 1e-4f && Math.Abs(q60a.Y) < 1e-4f &&
          Math.Abs(d60b - 0.5f) < 1e-4f && Math.Abs(q60b.Z - 2.5f) < 1e-4f && Math.Abs(q60b.Y - 0.5f) < 1e-4f &&
          float.IsPositiveInfinity(BotTraversal.CoreV2.Agent.WalkPolicy.LaneDistance(new System.Collections.Generic.List<BotTraversal.CoreV2.Knowledge.V3>(), lane60[0])) &&
          Math.Abs(BotTraversal.CoreV2.Agent.ApiPolicy.DistanceToRoute(lane60, new BotTraversal.CoreV2.Knowledge.V3(2f, 0.3f, 0.4f)) - 0.4f) < 1e-4f,
        "RC173m: the lane distance is planar to the nearest segment, its height interpolated there; the API route distance is the same rule");
    var R60 = typeof(BotTraversal.CoreV2.Arbitration.RecoveryStep);
    Check(BotTraversal.CoreV2.Arbitration.FailureLadder.EndsInLine(BotTraversal.CoreV2.Arbitration.RecoveryStep.RetrySame, true, 0) &&
          BotTraversal.CoreV2.Arbitration.FailureLadder.EndsInLine(BotTraversal.CoreV2.Arbitration.RecoveryStep.Restage, true, 1) &&
          BotTraversal.CoreV2.Arbitration.FailureLadder.EndsInLine(BotTraversal.CoreV2.Arbitration.RecoveryStep.RetryTransient, true, 0) &&
          !BotTraversal.CoreV2.Arbitration.FailureLadder.EndsInLine(BotTraversal.CoreV2.Arbitration.RecoveryStep.RetrySame, true, 2) &&
          !BotTraversal.CoreV2.Arbitration.FailureLadder.EndsInLine(BotTraversal.CoreV2.Arbitration.RecoveryStep.RetrySame, false, 0) &&
          // RC173n migration: AlternateTemplate ends in the stand-in link's line too (RunUpPolicy rule 4) - excluded from "no other step"
          Enum.GetValues(R60).Cast<BotTraversal.CoreV2.Arbitration.RecoveryStep>()
              .Where(st => st != BotTraversal.CoreV2.Arbitration.RecoveryStep.Restage && st != BotTraversal.CoreV2.Arbitration.RecoveryStep.RetrySame && st != BotTraversal.CoreV2.Arbitration.RecoveryStep.RetryTransient && st != BotTraversal.CoreV2.Arbitration.RecoveryStep.AlternateTemplate)
              .All(st => !BotTraversal.CoreV2.Arbitration.FailureLadder.EndsInLine(st, true, 0)),
        "RC173m: a Restage / RetrySame / RetryTransient that now waits in the link's line ends there (twice per crossing); no other step, and never out of line");
    Check(BotTraversal.CoreV2.Agent.AgentStateMachine.QueueHardElapsed(10.5f, 10f) == 0.5f &&
          BotTraversal.CoreV2.Agent.AgentStateMachine.QueueHardElapsed(10.5f, 10f) <= BotTraversal.CoreV2.Agent.AgentStateMachine.QueueHardSeconds &&
          BotTraversal.CoreV2.Agent.AgentStateMachine.QueueHardElapsed(45f, 30f) == 25f &&
          BotTraversal.CoreV2.Agent.AgentStateMachine.QueueHardElapsed(11f, float.NaN) == 11f && BotTraversal.CoreV2.Agent.AgentStateMachine.QueueHardElapsed(11f, -3f) == 11f,
        "RC173m: Ghost's 10.5 s wait behind a 10 s crossing reads 0.5 s on the hard limit (Jump #89); at most 20 s is taken off, NaN / negative take nothing");

    string ac60 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ar60 = Read("CoreV2", "Agent", "AgentRecovery.cs"), ah60 = Read("CoreV2", "Agent", "AgentHost.cs"),
           sm60 = Read("CoreV2", "Agent", "AgentStateMachine.cs"),
           rt60 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    int walk60 = ac60.IndexOf("if (edgeClass == EdgeClass.Walk && !detourAfterApproach && EdgeId >= 0 && !approachVia.HasValue && BodyInsideWalk(p))"),
        cross60 = ac60.IndexOf("if (d <= arrive && !detourAfterApproach && EdgeId >= 0)");
    Check(walk60 > 0 && cross60 > walk60 && ac60.Contains("if (!startedInside) { startedInside = true; AgentHost.WalksStartedInside++; }") &&
          ac60.Contains("if (!WalkPolicy.InsideWalk(along, length, lane, p.y - q.Y)) return false;") &&
          ac60.Contains("!Physics.SphereCast(a, 0.2f, dir / len, out _, len, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore)"),
        "RC173m: the Walk approach reads the body inside the passage (staging, lane, settle; no wall between) before asking for the crossing, not on a restage via point");
    int idle60 = ar60.IndexOf("if (State == AgentState.Idle) { FinishTicket(\"idle\", now); return false; }"),
        line60 = ar60.IndexOf("if (FailureLadder.EndsInLine(ticket.Step, State == AgentState.Queue, requeues))"),
        dead60 = ar60.IndexOf("if (now >= ticket.StepDeadline && !FailureLadder.IsImmediate(ticket.Step))");
    Check(idle60 > 0 && line60 > idle60 && dead60 > line60 && ar60.Contains("FinishTicket(\"requeued\", now);") && ar60.Contains("AgentHost.RecoveryRequeues++;") &&
          ah60.Contains("requeues = 0;   // RC173m"),
        "RC173m: the ticket ends \"requeued\" before its step deadline is read; the count is per crossing");
    Check(sm60.Contains("if (QueueHardElapsed(elapsed, i.QueueCrossingWaitSeconds) > QueueHardSeconds + Math.Max(0f, Math.Min(QueueMaxExtraSeconds, i.QueueExtraSeconds))) return Fail(AgentState.Recover, \"queueTimeout\");") &&
          ac60.Contains("input.QueueCrossingWaitSeconds = queueCrossingWait;") && ac60.Contains("queueCrossingWait = 0f; queueTickAt = -1f;   // RC173m") &&
          ah60.Contains("rc173m = new { walksStartedInside = WalksStartedInside, recoveryRequeues = RecoveryRequeues, queueCrossingWaitSeconds = Math.Round(QueueCrossingWaitSeconds, 1) }") &&
          ah60.Contains("WalksStartedInside = RecoveryRequeues = 0; QueueCrossingWaitSeconds = 0f;   // RC173m"),
        "RC173m: the queue's hard limit reads the wait without the crossing time, reset per wait; v2.agent.summary rc173m carries the three counters");
    Check(!rt60.Contains("InsideWalk") && !rt60.Contains("EndsInLine") && !rt60.Contains("QueueHardElapsed") && !rt60.Contains("RecoveryRequeues"),
        "RC173m: no RC173m rule lives in FollowerTraversalTestRuntime.cs");

    // 61 RC173n: raid 20261120-133137 (bigmap g2). Jump 11 / 16 (5 failed, 5 teleports). A Jump runs up from up to 6 m behind its
    // takeoff point; at Jump #89 that run-up is the far end of WalkThrough #197, at #88 the end of PhysicalCorridor #1000075.
    // The followers came out of the passage one after another and every wait spot was refused (inLinkLane / offNavMesh /
    // leadIn), so they waited in place on the staging point and in the run-up: Knight walked back and forth for 14.8 s (971
    // degrees, jumpTakeoffMissed, teleported) while Ghost, first in line, could not start past Knight's body (queueStalled);
    // at #88 Knight could not sprint through the bodies (jumpCannotSprint) and Leon timed out in line - both teleported.
    // Vault #126 beside #89 and Climb #31 beside #88 land in the same place and need no run-up; the ladder never tried them.
    V3 to61 = new V3(466.33f, 5.87f, -142.43f), se61 = new V3(457.38f, 4.3f, -141.56f);   // Jump #89 takeoff, settle
    float zb61 = RunUpPolicy.JumpZoneBack(true);
    // RC173s migration: the zone reaches the run-up approach point (Sprint 4.15 m) plus 1 m - the executor never runs up from further back
    Check(zb61 == JumpPolicy.RunUpApproachMetres(true) + 1f && RunUpPolicy.JumpZoneBack(false) == JumpPolicy.RunUpApproachMetres(false) + 1f &&
          RunUpPolicy.InZone(new V3(465.89f, 6.23f, -142.39f), to61, se61, zb61) &&       // WalkThrough #197's settle point
          RunUpPolicy.InZone(new V3(469.41f, 4.69f, -142.84f), to61, se61, zb61) &&       // Knight waiting in place, 3.1 m back
          !RunUpPolicy.InZone(new V3(478.44f, 4.24f, -142.81f), to61, se61, zb61) &&      // Ghost's wait spot at #197's entry
          !RunUpPolicy.InZone(new V3(466.33f + RunUpPolicy.RetreatBack(zb61, 0), 4.3f, -142.43f), to61, se61, zb61) &&
          !RunUpPolicy.InZone(new V3(469.41f, 4.69f, -144.6f), to61, se61, zb61),
        "RC173n: Jump #89's run-up zone reaches 7 m (RC173s: 5.15 m) behind its takeoff point: #197's exit and Knight's place are in it, the entry of #197, a retreat behind it and a step 1.8 m aside are not");
    Check(!RunUpPolicy.MayWaitHere(true, 1, false) && RunUpPolicy.MayWaitHere(true, 0, false) && !RunUpPolicy.MayWaitHere(true, 0, true) &&
          RunUpPolicy.MayWaitHere(false, 3, true) && RunUpPolicy.RetreatBack(7f, 0) == 8f && RunUpPolicy.RetreatBack(7f, 2) == 10f,
        "RC173n: a waiter that is not next (Knight, second at #89) or any waiter while another bot runs in does not stand in the run-up; the first in line may; retreats start 1 m past the zone");
    Check(RunUpPolicy.HoldForRunUpAhead(false, 1, true) && !RunUpPolicy.HoldForRunUpAhead(true, 1, true) && !RunUpPolicy.HoldForRunUpAhead(false, 0, true) &&
          !RunUpPolicy.HoldForRunUpAhead(false, 2, false) &&
          !RunUpPolicy.FollowSpacing(true, true) && RunUpPolicy.FollowSpacing(true, false) && !RunUpPolicy.FollowSpacing(false, false),
        "RC173n: a link whose exit is in a Jump run-up another bot holds waits at its own entry (Ghost and Leon at #197's entry, not in the run-up); such a Walk is crossed one at a time");
    Check(RunUpPolicy.RunUpFailure(EdgeClass.Jump, "jumpCannotSprint") && RunUpPolicy.RunUpFailure(EdgeClass.Jump, "jumpTakeoffMissed") &&
          RunUpPolicy.RunUpFailure(EdgeClass.Jump, "jumpEntryNotAcquired") && RunUpPolicy.RunUpFailure(EdgeClass.Jump, "queueStalled") &&
          RunUpPolicy.RunUpFailure(EdgeClass.Jump, "queueTimeout") && RunUpPolicy.RunUpFailure(EdgeClass.Jump, "approachStalled") &&
          !RunUpPolicy.RunUpFailure(EdgeClass.Jump, "fellBelowCorridor") && !RunUpPolicy.RunUpFailure(EdgeClass.VaultClimb, "queueStalled") &&
          RunUpPolicy.NeedsNoRunUp(EdgeClass.VaultClimb) && RunUpPolicy.NeedsNoRunUp(EdgeClass.Walk) && RunUpPolicy.NeedsNoRunUp(EdgeClass.Drop) && !RunUpPolicy.NeedsNoRunUp(EdgeClass.Jump),
        "RC173n: Jump failures of the run-up or the crowded line (the five of this raid) are the run-up's; a stand-in needs no run-up");
    float g61a = (float)Math.Sqrt(0.33 * 0.33 + 0.13 * 0.13), s61a = (float)Math.Sqrt(4.82 * 4.82 + 0.34 * 0.34);   // Vault #126 by Jump #89
    float g61b = (float)Math.Sqrt(0.51 * 0.51 + 0.6 * 0.6), s61b = (float)Math.Sqrt(0.8 * 0.8 + 0.5 * 0.5);         // Climb #31 by Jump #88
    Check(!RunUpPolicy.AlternateFits(g61a, s61a, 0.07f, float.NaN) && RunUpPolicy.AlternateFits(g61a, s61a, 0.07f, 5.0f) &&
          RunUpPolicy.AlternateFits(g61b, s61b, -0.71f, float.NaN) && !RunUpPolicy.AlternateFits(3.5f, 0.5f, 0f, 1f) &&
          !RunUpPolicy.AlternateFits(g61b, 2f, 1.5f, float.NaN) && !RunUpPolicy.AlternateFits(g61a, s61a, 0f, 8.5f) && !RunUpPolicy.AlternateFits(float.NaN, 0f, 0f, 0f),
        "RC173n: Vault #126 stands in for Jump #89 (entry 0.35 m from the takeoff, a 5 m plain walk on from its landing), Climb #31 for #88 (0.9 m / 0.9 m); not 3.5 m away, 1.5 m higher or 8.5 m of walk on");
    Check(RunUpPolicy.SplitLine(EdgeClass.Jump, 1, 2.5f, true, 0) && !RunUpPolicy.SplitLine(EdgeClass.Jump, 0, 2.5f, true, 0) &&
          !RunUpPolicy.SplitLine(EdgeClass.Jump, 1, 1.0f, true, 0) && !RunUpPolicy.SplitLine(EdgeClass.Jump, 1, 2.5f, false, 0) &&
          !RunUpPolicy.SplitLine(EdgeClass.Jump, 1, 2.5f, true, 1) && !RunUpPolicy.SplitLine(EdgeClass.VaultClimb, 1, 2.5f, true, 0),
        "RC173n: a Jump waiter behind others for 2 s takes a free stand-in link once per crossing; not the first in line, not into a busy line");
    FailureLadder.Input X61(string detail, bool alt) => new FailureLadder.Input
    {
        Failure = new FailureReport { Class = FailureClass.NoAttempt, Cause = FailureLadder.CauseOf(detail), Side = BodySide.EntrySide, Detail = detail }, EdgeClass = EdgeClass.Jump,
        HasRoomToRestage = true, EntryStillValid = true, PathExistsWithoutEdge = false, IsFollower = true, HasAlternateTemplate = alt,
        RunUpFailed = RunUpPolicy.RunUpFailure(EdgeClass.Jump, detail), Now = 0f, FinalDeadline = 8f
    };
    var a61 = FailureLadder.Next(X61("jumpTakeoffMissed", true));
    var b61 = FailureLadder.Next(X61("jumpTakeoffMissed", false));
    var c61 = FailureLadder.Next(X61("queueStalled", true));
    var d61 = FailureLadder.Next(new FailureLadder.Input
    {
        Failure = new FailureReport { Class = FailureClass.NoAttempt, Cause = FailureCause.EntryInvalid, Side = BodySide.EntrySide, Detail = "jumpTakeoffMissed" }, EdgeClass = EdgeClass.Jump,
        Previous = RecoveryStep.AlternateTemplate, HasRoomToRestage = true, EntryStillValid = true, IsFollower = true, HasAlternateTemplate = true, RunUpFailed = true, Now = 1f, FinalDeadline = 8f
    });
    Check(a61.Step == RecoveryStep.AlternateTemplate && b61.Step == RecoveryStep.Restage && (b61.SkippedBecause ?? "").Contains("AlternateTemplate:noAlternateEdge") &&
          c61.Step == RecoveryStep.AlternateTemplate && d61.Step == RecoveryStep.Restage &&
          FailureLadder.EndsInLine(RecoveryStep.AlternateTemplate, true, 0) && !FailureLadder.EndsInLine(RecoveryStep.AlternateTemplate, false, 0),
        "RC173n: the ladder takes the stand-in link first for a run-up failure (Knight #89 went Teleport at once), then the usual steps; its line is a result");

    string ac61 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ar61 = Read("CoreV2", "Agent", "AgentRecovery.cs"), ah61 = Read("CoreV2", "Agent", "AgentHost.cs"),
           ws61 = Read("CoreV2", "Crowd", "WaitSpotPlanner.cs"), th61 = Read("CoreV2", "Follow", "TrailHost.cs"), fl61 = Read("CoreV2", "Arbitration", "FailureLadder.cs"),
           rt61 = File.ReadAllText(Directory.GetFiles(src, "FollowerTraversalTestRuntime.cs", SearchOption.AllDirectories).First());
    // RC173r migration: the four entry checks ask HoldAtEntry - rule 3 first (RunUpAhead + NoteRunUpHold inside it), then RC173r rule 2
    Check(Regex.Matches(ac61, @"HoldAtEntry\(out int ahead\)").Count == 4 && ac61.Contains("if (RunUpAhead(out aheadEdge)) { NoteRunUpHold(aheadEdge); return true; }") &&
          // RC173o migration: the chain-step hold also marks the line held (PortalAdmission.MarkHeld) for the waiters behind it
          // RC173r migration: HoldAtEntry, denied "exitOccupied" for RC173r rule 2
          ac61.Contains("if (entry == AdmissionResult.Granted && HoldAtEntry(out int ahead)) { PortalAdmission.MarkHeld(Line, now); denied = exitHeldFor == EdgeId ? \"exitOccupied\" : \"runUpAhead\"; return false; }") &&
          ac61.Contains("AdmissionResult crossing = runUpAhead ? AdmissionResult.WaitForExitClear") &&
          ac61.Contains("private bool FollowSpacing => RunUpPolicy.FollowSpacing(edgeClass == EdgeClass.Walk, edgeClass == EdgeClass.Walk && ExitInRunUp());"),
        "RC173n: rule 3 is asked at the takeover, the chain step, the line and the approach's arrival, before the crossing is requested");
    int out61 = ac61.IndexOf("bool leaveRunUp = OwnRunUpLane() && !RunUpPolicy.MayWaitHere("), spot61 = ac61.IndexOf("WaitSpotPlanner.TryGetWaitSpot(edge, queueIndex, ArrivalRoute(), WaitAvoid(),"),
        back61 = ac61.IndexOf("else if ((leavingRunUp || inOtherLane) && WaitSpotPlanner.TryRetreat(p, RetreatLane(), out Vector3 back, out string retreatRefused))"),
        place61 = ac61.IndexOf("if (!waitSpot.HasValue) waitArrived = true; // no good spot: wait where the bot is");
    Check(out61 > 0 && spot61 > out61 && back61 > spot61 && place61 > back61 && ac61.Contains("ownRunIn |= leavingRunUp;") &&
          ws61.Contains("if (WaitSpotPolicy.InLeadInLane(new V3(m.x, m.y, m.z), o, e, back)) { zone++; continue; }") &&
          ws61.Contains("if (!Agent.NavRoute.Reachable(path, Planar(body, m))) { far++; continue; }"),
        "RC173n: rule 2 - a waiter in the run-up walks to a spot past it, else steps back or aside (out of the zone, reachable); it waits in place only when neither exists");
    int tick61 = ah61.IndexOf("if (TickTicket(now)) return;"), split61 = ah61.IndexOf("if (State == AgentState.Queue && TrySplitLine(now, speed)) return;");
    Check(ar61.Contains("if (edgeClass == EdgeClass.Jump) return FindRunUpStandIn();") &&
          ar61.Contains("if (wasPlanned) { plannedEdge = alt; trail = global::BotTraversal.CoreV2.Follow.TrailHost.SwapActive(Bot, from, alt.Id); }") &&
          ar61.Contains("pre.RunUpFailed = RunUpPolicy.RunUpFailure(edgeClass, report.Detail);") &&
          ar61.Contains("Transition(new AgentStateMachine.Decision { Next = AgentState.Approach, Reason = \"lineSplit\" }, now, speed);") &&
          tick61 > 0 && split61 > tick61 && split61 - tick61 < 200 && th61.Contains("f.ActiveEdgeId = toEdgeId;") &&
          fl61.Contains("if (i.Previous == RecoveryStep.None && i.RunUpFailed)") &&
          ah61.Contains("rc173n = new { runUpHolds = RunUpHolds, runUpWaitsOut = RunUpWaitsOut, runUpRetreats = RunUpRetreats"),
        "RC173n: rule 4 - the stand-in link is found by takeoff and landing for a Jump, the trail step moves with it, the line split runs after the ticket; v2.agent.summary rc173n");
    Check(!rt61.Contains("RunUpPolicy") && !rt61.Contains("TryRetreat") && !rt61.Contains("FindRunUpStandIn") && !rt61.Contains("SwapActive"),
        "RC173n: no RC173n rule lives in FollowerTraversalTestRuntime.cs");

    // 62 RC173o: raid 20261120-143844 (bigmap g2). Jump 5 / 5 (RC173n works), but 7 teleports: 4 at Climb #1000041 / #1000046,
    // 1 at PhysicalCorridor #1000065 - all queueStalled - and 1 at DropDown #1000031 back up to the floor the body fell from.
    // #1000041 (442 - 465 s): Chris was granted the crossing at 2.84 m and gave it to Ghost, 2.19 m away (RC172c6). Ghost reached
    // the staging point and found Chris ahead of it in line (1.19 m vs 1.47 m, Chris first by arrival): it went back to the line
    // but its holder kept the crossing zone. Chris, first in line, waited for that "crossing" for 23 s (counted as the line
    // moving) while Ghost, Leon and Knight stalled, restaged, retried and were teleported. #1000046 (498 - 518 s): the same.
    PortalAdmission.Reset();
    var r62a = PortalAdmission.RequestCrossing(41, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 0f, 2.84f, out _);
    var r62b = PortalAdmission.RequestCrossing(41, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 0.1f, 2.19f, out _);
    bool y62 = PortalAdmission.TakeYielded(41, "chris");
    PortalAdmission.RequestEntry(41, "chris", 1.5f, 1.19f, out int ic62);
    var r62c = PortalAdmission.RequestEntry(41, "ghost", 1.8f, 1.47f, out int ig62);           // Ghost at the staging point: second in line
    var r62d = PortalAdmission.RequestCrossing(41, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 2.0f, 1.19f, out _);   // the RC173n deadlock
    bool ret62 = PortalAdmission.ReturnGrant(41, "ghost");                                      // rule 1: Ghost back in line holds no crossing
    var r62e = PortalAdmission.RequestCrossing(41, "chris", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 2.1f, 1.19f, out _);
    bool again62 = PortalAdmission.ReturnGrant(41, "ghost"), chrisKeeps62 = !PortalAdmission.ReturnGrant(41, "nobody");
    var r62f = PortalAdmission.RequestCrossing(41, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 2.2f, 1.47f, out _);   // RC173z: the line moves
    // RC173z migration (rule 1: a grant given up to a closer bot carries the turn): Ghost, given Chris's grant, is first in line
    // at the staging point (no longer "found Chris ahead"); given back, the line still moves - Ghost, first by its turn, crosses
    // (was: ig62 == 1 && r62c == WaitForEntryZone && r62e == Granted && CrossingHolder(41, "ghost") == "chris")
    Check(r62a == AdmissionResult.Granted && r62b == AdmissionResult.Granted && y62 && ic62 == 0 && ig62 == 0 && r62c == AdmissionResult.Granted &&
          r62d == AdmissionResult.WaitForExitClear && ret62 && r62e == AdmissionResult.WaitForEntryZone && !again62 && chrisKeeps62 &&
          r62f == AdmissionResult.Granted && PortalAdmission.CrossingHolder(41, "chris") == "ghost" && PortalAdmission.GrantsReturned == 1,
        "RC173o: Climb #1000041 - Ghost took Chris's grant; given back, the line still moves (RC173z: Ghost holds Chris's turn and crosses, Chris waits second; before RC173o: Chris waited 23 s for a crossing nobody made)");
    Check(QueueGrantPolicy.ReturnsGrant(PortalZone.Crossing) && !QueueGrantPolicy.ReturnsGrant(PortalZone.Entry) && !QueueGrantPolicy.ReturnsGrant(PortalZone.Exit) &&
          !QueueGrantPolicy.ReturnsGrant(PortalZone.None),
        "RC173o: only a crossing grant goes back when a bot enters the line (a body on the exit side keeps its place)");
    // #1000065 (612 - 628 s): Leon, first in line, was held for Jump #88 (RC173n rule 3) - progress for it, none for Knight behind it
    PortalAdmission.MarkHeld(65, 620f);
    Check(QueueGrantPolicy.LineMoving(true, float.NaN) && QueueGrantPolicy.LineMoving(false, PortalAdmission.SinceHeld(65, 620.4f)) &&
          !QueueGrantPolicy.LineMoving(false, PortalAdmission.SinceHeld(65, 621.5f)) && float.IsNaN(PortalAdmission.SinceHeld(66, 620f)) &&
          !QueueGrantPolicy.LineMoving(false, float.NaN) && !QueueGrantPolicy.LineMoving(false, -0.5f),
        "RC173o: a waiter behind others sees the line move while another bot crosses or the first in line is held for a run-up (Knight behind Leon at #1000065); a 1 s old hold no longer counts");
    PortalAdmission.Reset();
    Check(float.IsNaN(PortalAdmission.SinceHeld(65, 620.4f)) && PortalAdmission.GrantsReturned == 0, "RC173o: a new raid forgets the held lines and the returned grants");

    // DropDown #1000031 (373 - 378 s): Leon (staging y 4.1, settle 3.57) fell 3.2 m to the floor its two teammates had landed on
    // ("lowerFloor"), still read airborne on the failing frame (executeTimeout): called Middle, it walked toward the staging point
    // 3 m up, then was teleported back up (the settle point's NavMesh sample snapped to the upper floor, y 4.1).
    Check(FailureLadder.SideOf(EdgeClass.Drop, 3.3f, true, true) == BodySide.ExitSide && FailureLadder.SideOf(EdgeClass.Drop, 0.9f, false, true) == BodySide.Middle &&
          FailureLadder.SideOf(EdgeClass.Drop, 0.9f, true, false) == BodySide.ExitSide &&
          DropPolicy.WentDown(false, 4.1f, 0.9f, 3.57f) && !DropPolicy.WentDown(false, 4.1f, 4.0f, 3.57f) && DropPolicy.WentDown(true, 4.1f, float.NaN, 3.57f) &&
          !DropPolicy.WentDown(false, 4.1f, float.NaN, 3.57f),
        "RC173o: a Drop body below the lip is on the exit side even on an airborne frame (Leon at #1000031, 3.2 m down); one still on the lip and airborne is in the middle");
    FailureLadder.Input X62(BodySide side, bool lower) => new FailureLadder.Input
    {
        Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.ExecuteStalled, Side = side, Detail = "executeTimeout" }, EdgeClass = EdgeClass.Drop,
        HasRoomToRestage = true, EntryStillValid = true, IsFollower = true, LandedLowerOnWay = lower, SettleReachableOnNavMesh = false, Now = 0f, FinalDeadline = 8f
    };
    var a62 = FailureLadder.Next(X62(FailureLadder.SideOf(EdgeClass.Drop, 3.3f, true, true), true));
    var b62 = FailureLadder.Next(X62(BodySide.Middle, true));
    Check(a62.Step == RecoveryStep.TreatAsPartial && b62.Step == RecoveryStep.UnstickToNearestEnd,
        "RC173o: Leon's landing on the floor below is finished where it stands (TreatAsPartial), not walked back toward the staging point 3 m up");
    Check(DropPolicy.TeleportBackUp(true, 4.1f, 0.9f) && !DropPolicy.TeleportBackUp(true, 1.5f, 0.9f) && !DropPolicy.TeleportBackUp(false, 4.1f, 0.9f) &&
          !DropPolicy.TeleportBackUp(true, float.NaN, 0.9f) && DropPolicy.NoClimbBackMetres == 1f,
        "RC173o: a body that went down a drop is never teleported back up (a target 3.2 m above Leon is replaced by the NavMesh where it stands; a step of 0.6 m is fine)");

    string ac62 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ar62 = Read("CoreV2", "Agent", "AgentRecovery.cs"), ah62 = Read("CoreV2", "Agent", "AgentHost.cs");
    int ret62i = ac62.IndexOf("bool returned = PortalAdmission.ReturnGrant(Line, Id);"),
        enter62 = ac62.IndexOf("private void EnterQueue(string reason, float now)");
    Check(enter62 > 0 && ret62i > enter62 && ret62i - enter62 < 400 &&
          Regex.Matches(ac62, @"PortalAdmission\.MarkHeld\(Line, now\)").Count == 4 &&
          ac62.Contains("else if (QueueGrantPolicy.LineMoving(PortalAdmission.CrossingHolder(Line, Id) != null, PortalAdmission.SinceHeld(Line, now)))"),
        "RC173o: entering the line gives the crossing grant back; every run-up hold marks its line; a waiter behind others asks whether the line moves");
    Check(ar62.Contains("FailureLadder.SideOf(edgeClass, Fraction, edgeClass == EdgeClass.Drop && DropWentDown(), edgeClass == EdgeClass.Drop && drop.Airborne);") &&
          ar62.Contains("if (edgeClass == EdgeClass.Drop) return DropWentDown();") &&
          ar62.Contains("DropPolicy.TeleportBackUp(DropWentDown(), to.y, body.y)") &&
          ah62.Contains("rc173o = new { grantsReturned = QueueGrantsReturned, admissionGrantsReturned = PortalAdmission.GrantsReturned, lineMoving = QueueLineMoving"),
        "RC173o: the Drop side, the nearer end and the teleport target use where the body is; v2.agent.summary rc173o");
    Check(!rt61.Contains("QueueGrantPolicy") && !rt61.Contains("ReturnGrant") && !rt61.Contains("TeleportBackUp") && !rt61.Contains("MarkHeld"),
        "RC173o: no RC173o rule lives in FollowerTraversalTestRuntime.cs");

    // 63 RC173p: raid 20261120-153333 (bigmap g2). Both problems are the gait of a passage that hands over to a run-up link (RC173g).
    // WalkThrough #197 -> Vault #126 (290 - 300 s): Leon and Knight left the passage sprinting (5.3 / 3.3 m/s) 1 m before the vault
    // point, ran through the 0.34 m entry window, walked back and ran in again (401 / 398 degrees, 5.3 - 5.5 s); Ghost came out at
    // 2.7 m/s without sprint and vaulted at once (3.1 s, 5 degrees). PhysicalCorridor #1000046 -> Jump #88 (509 - 536 s): Leon and
    // Knight ran the passage sprinting and jumped at once; Chris and Ghost, held at the entry (RC173n rule 3), walked it at a run and
    // reached the takeoff in the Run state - a Sprint jump: Chris ran past and came back (6.5 s, 355 degrees), Ghost missed three
    // times and took Climb #31 (901 degrees).
    var g63 = HandoffGaitPolicy.Gait.None;
    Check(HandoffGaitPolicy.Of(true, false, true, -1.0f, false, false) == HandoffGaitPolicy.Gait.Brake &&      // Leon 1 m before #126's vault point
          HandoffGaitPolicy.Of(true, false, true, -3.5f, false, false) == HandoffGaitPolicy.Gait.Brake &&
          HandoffGaitPolicy.Of(true, false, true, 0.05f, false, false) == HandoffGaitPolicy.Gait.Brake &&
          HandoffGaitPolicy.Of(true, false, true, -5.0f, false, false) == g63 &&                                 // far from the vault point: free gait
          HandoffGaitPolicy.Of(true, false, true, float.NaN, false, false) == g63,
        "RC173p: a passage that hands over to a Vault / Climb brakes from 3.5 m before the vault point (Leon and Knight at #126 came out at 5.3 / 3.3 m/s 1 m before it)");
    Check(HandoffGaitPolicy.Of(true, true, false, -4.0f, false, false) == HandoffGaitPolicy.Gait.Sprint &&     // Chris / Ghost into Jump #88
          HandoffGaitPolicy.Of(true, true, false, float.NaN, false, false) == HandoffGaitPolicy.Gait.Sprint &&
          HandoffGaitPolicy.Of(true, true, false, -4.0f, true, false) == g63 &&                                 // a precision moment keeps its walk
          HandoffGaitPolicy.Of(true, false, false, -4.0f, false, false) == g63,                                 // a Run jump: free gait
        "RC173p: a passage that hands over to a Sprint jump is its run-up and is run at a sprint (Chris and Ghost reached #88's takeoff in the Run state)");
    Check(HandoffGaitPolicy.Of(false, true, false, -1f, false, false) == g63 && HandoffGaitPolicy.Of(false, false, true, -1f, false, false) == g63 &&
          HandoffGaitPolicy.Of(true, true, false, -1f, false, true) == g63 && HandoffGaitPolicy.Of(true, false, true, -1f, false, true) == g63,
        "RC173p: no hand-over gait without an armed hand-over or with a crouch passage");
    Check(HandoffGaitPolicy.RunInBrakeSpeed == WalkPolicy.PrecisionSpeed && HandoffGaitPolicy.RunInBrakeMetres > RollingStartPolicy.HandoffAhead(false) + 2f &&
          HandoffGaitPolicy.RunInBrakeMetres < RollingStartPolicy.HandoffAhead(true),
        "RC173p: the run-in brake starts 2.5 m before the Vault hand-over point (1 m) at the precision speed");

    string ah63 = Read("CoreV2", "Agent", "AgentHost.cs"), ao63 = Read("CoreV2", "Agent", "AgentHandoff.cs"), we63 = Read("CoreV2", "Agent", "WalkExecutor.cs"),
           th63 = Read("CoreV2", "Follow", "TrailHost.cs");
    int gait63 = ah63.IndexOf("var gait = HandoffGaitPolicy.Of(exec.HandoffArmed, exec.HandoffSprintJump, exec.HandoffRunIn, exec.HandoffForward, walkPrecision,"),
        prec63 = ah63.IndexOf("walkPrecision = true;"), cap63 = ah63.IndexOf("if (edgeClass == EdgeClass.Walk) maxWalk = PostureSpeedCap(maxWalk);");
    Check(gait63 > prec63 && prec63 > 0 && cap63 > gait63 && ah63.IndexOf("MotionDriver.RequestSprint(lease);", gait63) < cap63 &&
          ah63.Contains("maxWalk = float.IsNaN(maxWalk) ? HandoffGaitPolicy.RunInBrakeSpeed : Math.Min(maxWalk, HandoffGaitPolicy.RunInBrakeSpeed);") &&
          ah63.Contains("rc173p = new { passageSprints = PassageSprints, runInBrakes = RunInBrakes }"),
        "RC173p: the Walk gait asks HandoffGaitPolicy after the precision gait and before the crouch cap; v2.agent.summary rc173p");
    Check(ao63.Contains("exec.ArmHandoff(target, s, d, ahead, take, isJump && sprintJump, !isJump);") && ao63.Contains("e.Jump.RawStart, e.Jump.RawEnd, true, e.Id, OnHandoffNavMesh, e.Jump.Sprint))") &&
          ao63.Contains("SprintJumpOf(isJump, linkId)") && th63.Contains("linkId = ep.EdgeId;") && we63.Contains("HandoffForward = hf;   // RC173p"),
        "RC173p: the hand-over knows whether the link is a Sprint jump or a run-in (published links and trail steps) and where the body is along it");
    Check(!rt61.Contains("HandoffGaitPolicy") && !rt61.Contains("HandoffSprintJump") && !rt61.Contains("RunInBrake"),
        "RC173p: no RC173p rule lives in FollowerTraversalTestRuntime.cs");

    // 64 RC173q: raid 20261120-170237 (bigmap g2). 100 / 100 crossings, 0 agent teleports, RC173p works (6 Sprint takeoffs, no
    // corrections). Left: 3 queueStalled and 1 watchdog teleport. Vault #1000006 (231.9 - 238.1 s): Leon, first in line, stood
    // 0.71 m from its chain-step staging point; Knight, second, waited 0.47 m from that point (1.2 m before its own staging
    // point) - Leon body-blocked by Knight, Knight waiting for Leon, 6 s, queueStalled. DropDown #1000033 (420.5 - 427.1 s): the
    // same with Chris on the staging point (every wait spot refused), twice. WalkThrough #197 (277.8 - 298.6 s): Chris, fourth,
    // waited while the line moved (three crossings into Jump #89) and the watchdog's 20 s soft-wait cap teleported it.
    PortalAdmission.Reset();
    PortalAdmission.RequestEntry(6, "leon", 231.9f, 0.71f, out int il64);
    PortalAdmission.RequestEntry(6, "knight", 232.0f, 2.0f, out int ik64);
    var b64 = PortalAdmission.RequestCrossing(6, "leon", EdgeClass.VaultClimb, false, 0f, 0f, 233.0f, 0.71f, out _);            // Knight's body on Leon's staging point
    var k64 = PortalAdmission.RequestEntry(6, "knight", 233.0f, 2.0f, out int ik64b);
    bool w64 = PortalAdmission.WaitsInLine(6, "knight"), give64 = PortalAdmission.GiveTurn(6, "leon", "knight");
    PortalAdmission.RequestEntry(6, "knight", 233.8f, 2.0f, out int ik64c);
    PortalAdmission.RequestEntry(6, "leon", 233.8f, 0.71f, out int il64c);
    var g64 = PortalAdmission.RequestCrossing(6, "knight", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 233.9f, 2.0f, out _);
    bool back64 = PortalAdmission.GiveTurn(6, "knight", "leon"), again64 = PortalAdmission.GiveTurn(6, "leon", "knight");
    Check(il64 == 0 && ik64 == 1 && b64 == AdmissionResult.WaitBodyBlocked && k64 == AdmissionResult.WaitForEntryZone && ik64b == 1 && w64 && give64 &&
          ik64c == 0 && il64c == 1 && g64 == AdmissionResult.Granted && !back64 && !again64 && PortalAdmission.TurnGivenBy(6, "leon", "knight") &&
          !PortalAdmission.WaitsInLine(6, "knight") && PortalAdmission.TurnsGiven == 1,
        "RC173q: Vault #1000006 - Leon, body-blocked by Knight waiting behind it, gives Knight its turn; Knight (2 m away, over the 1 m closer-first rule) crosses at once; the turn never goes back (before: 6 s queueStalled)");
    PortalAdmission.Reset();
    Check(PortalAdmission.TurnsGiven == 0 && !PortalAdmission.WaitsInLine(6, "knight") && !PortalAdmission.GiveTurn(6, "leon", "knight") && !PortalAdmission.WaitsInLine(6, null),
        "RC173q: a new raid forgets the turns; no turn without a line or a blocker");
    Check(QueueTurnPolicy.GivesTurn(true, true, false, 0.75f) && !QueueTurnPolicy.GivesTurn(true, true, false, 0.5f) && !QueueTurnPolicy.GivesTurn(true, false, false, 3f) &&
          !QueueTurnPolicy.GivesTurn(true, true, true, 3f) && !QueueTurnPolicy.GivesTurn(false, true, false, 3f) && !QueueTurnPolicy.GivesTurn(true, true, false, float.NaN),
        "RC173q: the turn goes over only to a body waiting in the same line that blocked the staging point 0.75 s (not the player, not a body walking past, never back)");
    Check(QueueTurnPolicy.LineMoving(0f) && QueueTurnPolicy.LineMoving(4f) && !QueueTurnPolicy.LineMoving(4.5f) && !QueueTurnPolicy.LineMoving(float.NaN) && !QueueTurnPolicy.LineMoving(-1f) &&
          PitFollowerPolicy.LivenessExemption(null, null, true, true, 1.2f) == 2 && PitFollowerPolicy.LivenessExemption(null, null, true, true, 6f) == 1 &&
          PitFollowerPolicy.LivenessExemption(null, null, true, true, float.NaN) == 1 && PitFollowerPolicy.LivenessExemption(null, null, true, false, 1.2f) == 1 &&
          PitFollowerPolicy.LivenessExemption(null, null, false, false, 1.2f) == 0 && PitFollowerPolicy.LivenessExemption("command", null, true, true, 9f) == 2 &&
          QueueTurnPolicy.LineMovedSeconds == LivenessPolicy.WindowSeconds,
        "RC173q: the watchdog leaves a waiting bot whose line moved within 4 s to the agent (Chris at #197); a line still for longer is the soft wait again");

    string ac64 = Read("CoreV2", "Agent", "AgentCrowd.cs"), pd64 = Read("CoreV2", "Follow", "PitTrailDriver.cs"), ah64 = Read("CoreV2", "Agent", "AgentHost.cs");
    Check(ac64.Contains("if (crossing == AdmissionResult.WaitBodyBlocked) { if (TryGiveTurn(now)) queueProgressAt = now; }") &&
          // RC173r migration: the blocker is the body on the bot's way (EntryWayPolicy rule 1), never one behind it
          ac64.Contains("AgentHost.BodyOnWay(Bot, staging, StagingBlockMetres, settle - staging, out string blocker, out _);") &&
          ac64.Contains("QueueTurnPolicy.GivesTurn(true, waits, PortalAdmission.TurnGivenBy(Line, blocker, Id), now - bodyBlockedSince)") &&
          ah64.Contains("rc173q = new { turnsGiven = QueueTurnsGiven, admissionTurnsGiven = PortalAdmission.TurnsGiven"),
        "RC173q: a body-blocked first in line asks QueueTurnPolicy for the body at its staging point; v2.agent.summary rc173q");
    Check(pd64.Contains("PitFollowerPolicy.LivenessExemption(hold, combat, busy, waits, AgentHost.SinceLineMoved(bot, Time.time))") &&
          ac64.Contains("internal float SinceLineMoved(float now) => State == AgentState.Queue ? now - queueProgressAt : float.NaN;"),
        "RC173q: the watchdog's exemption asks how long ago the bot's line moved (the agent's own queue progress clock)");
    Check(!rt61.Contains("QueueTurnPolicy") && !rt61.Contains("GiveTurn") && !rt61.Contains("SinceLineMoved"),
        "RC173q: no RC173q rule lives in FollowerTraversalTestRuntime.cs");

    // 65 RC173r: raid 20261120-195407 (bigmap g2). 102 / 102 crossings, 0 agent teleports. WalkThrough #1000030 (a ramp) hands
    // over to DropDown #1000031, the ramp's exit (-141.83, 11.03) 0.49 m from the drop's staging point (-142.32, 10.99). Leon
    // waited on that staging point (326.0 s); Chris walked the ramp onto it (326.6 s) and pushed Leon 0.72 m into the drop's
    // lane; Leon counted Chris (behind it) as a body on its staging point and gave Chris its turn (328.4 s); Chris was blocked
    // by Leon ahead of it, the turn never goes back: 6 s, queueStalled x2 (334.4 s). Vault #126: Knight / Leon came off
    // WalkThrough #197 sprinting (5.2 / 4.9 m/s) although braked from 3.5 m out every frame - 2422 sprint releases found the
    // body sprinting again: another writer turns it back on.
    float ax65 = 1f, az65 = 0f;
    {
        float dx = -137.96f - -142.32f, dz = 10.84f - 10.99f, n = (float)Math.Sqrt(dx * dx + dz * dz);
        ax65 = dx / n; az65 = dz / n;
    }
    float leon65 = EntryWayPolicy.Along(-141.6f, 11.0f, -142.32f, 10.99f, ax65, az65), chris65 = EntryWayPolicy.Along(-142.33f, 10.96f, -142.32f, 10.99f, ax65, az65),
          spot65 = EntryWayPolicy.Along(-143.52f, 11.02f, -142.32f, 10.99f, ax65, az65);
    Check(leon65 > 0.65f && leon65 < 0.8f && Math.Abs(chris65) < 0.05f && !EntryWayPolicy.OnTheWay(chris65, leon65) && EntryWayPolicy.OnTheWay(leon65, chris65) &&
          EntryWayPolicy.OnTheWay(chris65, spot65) && EntryWayPolicy.OnTheWay(0f, -0.25f) && !EntryWayPolicy.OnTheWay(-0.35f, 0f) &&
          EntryWayPolicy.OnTheWay(float.NaN, 0f) && EntryWayPolicy.OnTheWay(0f, float.NaN),
        "RC173r rule 1: Chris on the staging point behind Leon (0.72 m into the drop's lane) is not on Leon's way; Leon is on Chris's; a waiter behind the staging point is still blocked by a body on it");
    PortalAdmission.Reset();
    PortalAdmission.RequestEntry(31, "leon", 326.0f, 0.04f, out int il65);
    PortalAdmission.RequestEntry(31, "chris", 327.5f, 0.02f, out int ic65);
    float blocked65 = EntryWayPolicy.OnTheWay(chris65, leon65) ? 0f : float.PositiveInfinity;
    var before65 = PortalAdmission.RequestCrossing(31, "leon", EdgeClass.Drop, false, 0f, 0f, 328.0f, 0.72f, out _);
    var g65 = PortalAdmission.RequestCrossing(31, "leon", EdgeClass.Drop, false, 0f, blocked65, 328.0f, 0.72f, out int ig65);
    var c65 = PortalAdmission.RequestCrossing(31, "chris", EdgeClass.Drop, false, 0f, 0f, 328.0f, 0.02f, out _);
    Check(il65 == 0 && ic65 == 1 && before65 == AdmissionResult.WaitBodyBlocked && g65 == AdmissionResult.Granted && ig65 == 0 && c65 != AdmissionResult.Granted &&
          !QueueTurnPolicy.GivesTurn(false, true, false, 3f) && PortalAdmission.TurnsGiven == 0,
        "RC173r: DropDown #1000031 - Leon, ahead of Chris, is granted at once (before: WaitBodyBlocked, the turn to Chris, 6 s queueStalled x2); no turn goes over");
    PortalAdmission.Reset();

    float exit65 = (float)Math.Sqrt(Math.Pow(-142.32 - -141.83, 2) + Math.Pow(11.04 - 11.03, 2)), rev65 = (float)Math.Sqrt(Math.Pow(-137.96 - -144.31, 2) + Math.Pow(10.84 - 11.12, 2));
    Check(exit65 < 0.55f && EntryWayPolicy.ExitOccupied(true, false, exit65, -0.04f, rev65) && !EntryWayPolicy.ExitOccupied(false, false, exit65, -0.04f, rev65) &&
          !EntryWayPolicy.ExitOccupied(true, true, exit65, -0.04f, rev65) && !EntryWayPolicy.ExitOccupied(true, false, 1.5f, 0f, rev65) &&
          !EntryWayPolicy.ExitOccupied(true, false, exit65, 2.1f, rev65) && !EntryWayPolicy.ExitOccupied(true, false, exit65, 0f, 0.5f) &&
          EntryWayPolicy.ExitOccupied(true, false, exit65, 0f, float.NaN) && !EntryWayPolicy.ExitOccupied(true, false, float.NaN, 0f, rev65),
        "RC173r rule 2: the ramp #1000030 is held at its entry while Leon waits for the drop on its exit (0.49 m); not for the same line, a body walking, 1.5 m away, a floor below or a reverse link");
    Check(SprintGuardPolicy.Refuse(true, false, 0) && SprintGuardPolicy.Refuse(true, false, 1) && !SprintGuardPolicy.Refuse(true, false, 2) &&
          !SprintGuardPolicy.Refuse(false, false, 0) && !SprintGuardPolicy.Refuse(true, true, 0) && !SprintGuardPolicy.Refuse(true, false, -1),
        "RC173r rule 3: a sprint-on write by anyone else is refused while BT keeps the held body's sprint off (this frame or the last); BT's own sprint and sprint-off go through");

    string ac65 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah65 = Read("CoreV2", "Agent", "AgentHost.cs"), md65 = Read("CoreV2", "Agent", "MotionDriver.cs"),
           sg65 = Read("CoreV2", "Agent", "SprintGuard.cs"), pl65 = File.ReadAllText(Directory.GetFiles(src, "BotTraversalPlugin.cs", SearchOption.AllDirectories).First());
    Check(ac65.Contains("float ahead = AgentHost.BodyOnWay(Bot, staging, StagingBlockMetres, settle - staging, out _, out bool behind);") &&
          ac65.Contains("AgentHost.BodyOnWay(Bot, staging, StagingBlockMetres, settle - staging, out string blocker, out _);") &&
          !ac65.Contains("AgentHost.BodyNear(Bot, staging") && !ac65.Contains("AgentHost.BodyNearId(") &&
          ah65.Contains("if (!EntryWayPolicy.OnTheWay(along, selfAlong)) { behindIgnored = true; continue; }"),
        "RC173r rule 1: the staging check and the turn both see only bodies on the bot's way");
    Check(Regex.Matches(ac65, @"HoldAtEntry\(out int ahead\)").Count == 4 && !Regex.IsMatch(ac65, @"RunUpAhead\(out int ahead\)") &&
          ac65.Contains("if (EntryWayPolicy.ExitOccupied(true, o.Line == line, Planar(p, settle), p.y - settle.y, Planar(o.settle, staging)))") &&
          ac65.Contains("o.State != AgentState.Queue") && ac65.Contains("\"v2.agent.exitHold\""),
        "RC173r rule 2: the takeover, the chain step, the line and the approach's arrival all ask HoldAtEntry (a waiting teammate on the exit)");
    int rel65 = md65.IndexOf("KeepSprintOff(h);"), was65 = md65.IndexOf("bool was = IsSprinting(h.Bot);");
    Check(rel65 > 0 && was65 > rel65 && md65.Contains("using (SprintWriting())") && md65.Contains("ResetSprintGuard();") &&
          sg65.Contains("PatchAll(harmony, typeof(BotMover), \"Sprint\", nameof(MoverPrefix));") && sg65.Contains("PatchAll(harmony, typeof(Player), \"EnableSprint\", nameof(PlayerPrefix));") &&
          sg65.Contains("ps[0].ParameterType != typeof(bool)") && !sg65.Contains("new[] { typeof(bool)") && !sg65.Contains("TypeByName") && !sg65.Contains("Version") &&
          pl65.Contains("SprintGuard.Install(new HarmonyLib.Harmony(\"bottraversal.sprintguard\"));") &&
          ah65.Contains("rc173r = new { behindBodiesIgnored = BehindBodiesIgnored, exitHolds = ExitHolds, sprintGuard = SprintGuard.Summary() }"),
        "RC173r rule 3: every sprint release holds sprint off, BT's own request goes through; the guard finds EFT's sprint entry points by name and shape (no signature, no mod or version named); v2.agent.summary rc173r");
    Check(!rt61.Contains("EntryWayPolicy") && !rt61.Contains("SprintGuard") && !rt61.Contains("HoldAtEntry"),
        "RC173r: no RC173r rule lives in FollowerTraversalTestRuntime.cs");

    // 66 RC173s: raid 20261120-211118 (bigmap g2). Jump #89 (Sprint, span 6.94 m, demonstrated 5.45 m/s) takes off near the top
    // of ramp WalkThrough #197, beside Vault #126 (staging points 0.02 m apart, settle points 3.66 m apart on one roof, the same
    // way). Knight was taken over 0.82 - 1.12 m before the takeoff point three times and each time walked back down the ramp
    // (up to 6 m, 3 corrections, 180-degree turns) through Ghost and Leon waiting for #126 on their own line (held 12.7 s /
    // 23.3 s), then missed. Jump #88 (Sprint, demonstrated 5.39 m/s): Chris came at 4.13 m/s in the Run state, the Sprint-only
    // gait let it run past the window, and it walked back twice. DropDown #1000039 after ramp #1000038: three bots waited 0.43 -
    // 0.65 m past the drop's staging point and were walked back to it before every drop.
    V3 st89 = new V3(467.03f, 5.52f, -142.48f), se89 = new V3(457.38f, 4.3f, -141.56f);
    V3 st126 = new V3(467.03f, 5.46f, -142.5f), se126 = new V3(461.03f, 4.3f, -141.84f);
    // 66.1 rule 2: the takeoff gait
    Check(Math.Abs(JumpForwardPolicy.RunTakeoffSpeed(5.45f) - 3.5f) < Eps && Math.Abs(JumpForwardPolicy.RunTakeoffSpeed(4.0f) - 2.8f) < Eps &&
          JumpForwardPolicy.RunTakeoffSpeed(1.0f) == JumpPolicy.MinSpeed && JumpForwardPolicy.RunTakeoffSpeed(float.NaN) == JumpForwardPolicy.RunTakeoffMaxSpeed &&
          JumpForwardPolicy.RunTakeoffSpeed(-2f) == JumpForwardPolicy.RunTakeoffMaxSpeed && JumpForwardPolicy.RunTakeoffSpeed(float.PositiveInfinity) == JumpForwardPolicy.RunTakeoffMaxSpeed,
        "RC173s rule 2: a Sprint jump may take off in the Run state at 70 % of the demonstrated speed, 1.1 - 3.5 m/s (#89: 3.5 m/s)");
    Check(JumpForwardPolicy.GaitOk(true, false, true, 3.94f, 5.45f, true) && JumpForwardPolicy.GaitOk(true, false, true, 4.13f, 5.39f, true) &&
          !JumpForwardPolicy.GaitOk(true, false, true, 3.4f, 5.45f, true) && JumpForwardPolicy.GaitOk(true, false, true, 1.2f, 5.45f, false) &&
          JumpForwardPolicy.GaitOk(true, true, false, 0f, 5.45f, true) && !JumpForwardPolicy.GaitOk(true, false, false, 5f, 5.45f, false) &&
          !JumpForwardPolicy.GaitOk(true, false, true, float.NaN, 5.45f, true) &&
          JumpForwardPolicy.GaitOk(false, false, true, 0f, 3f, true) && JumpForwardPolicy.GaitOk(false, true, false, 0f, 3f, true) && !JumpForwardPolicy.GaitOk(false, false, false, 3f, 3f, false),
        "RC173s rule 2: #89 (3.94 m/s) and Chris at #88 (4.13 m/s) take off in the Run state; slower only without a stand-in link; Sprint always, Walk never; a Run jump as before");
    var t66 = new JumpPolicy.Takeoff { Forward = -0.2f, Lateral = 0.05f, FacingDot = 1f, HeadingDot = 1f, Speed = 4.13f, Grounded = true, CanJump = true, RunState = true };
    var s66 = t66; s66.RunState = false; s66.SprintState = true;
    var a66 = t66; a66.Grounded = false;
    var o66 = t66; o66.Forward = 0.2f;
    var w66 = t66; w66.Speed = 2.0f; w66.Forward = -0.1f;
    Check(JumpPolicy.Block(true, t66) == "gait" && JumpForwardPolicy.Block(true, t66, 5.39f, true) == null &&
          JumpForwardPolicy.Block(true, s66, 5.39f, true) == JumpPolicy.Block(true, s66) && JumpForwardPolicy.Block(true, s66, 5.39f, true) == null &&
          JumpForwardPolicy.Block(true, a66, 5.39f, true) == "airborne" && JumpForwardPolicy.Block(true, o66, 5.39f, true) == "overshot" &&
          JumpForwardPolicy.Block(true, w66, 5.39f, true) == "gait" && JumpForwardPolicy.Block(true, w66, 5.39f, false) == null &&
          JumpForwardPolicy.Block(false, t66, 3f, true) == JumpPolicy.Block(false, t66),
        "RC173s rule 2: Chris at #88 jumps in the window on the first pass (RC173r: 'gait', ran past, walked back twice); the other blocks keep the legacy order");
    // 66.2 rule 3: out of range
    Check(JumpForwardPolicy.OutOfRange(true, -1.12f, -0.15f, 0.55f, false, 5.45f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(true, -0.82f, -0.28f, -1.32f, false, 5.45f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(true, -1.1f, -0.09f, -0.69f, false, 5.45f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(true, -3.19f, -0.1f, 2.4f, false, 5.45f) == null,
        "RC173s rule 3: Knight's three standing takeovers 0.82 - 1.12 m before #89 are out of range (Vault #126 at once); the first one, 3.19 m back running at 2.4 m/s, runs up");
    Check(JumpForwardPolicy.OutOfRange(true, 0.2f, 0f, 3f, true, 5.45f) == JumpForwardPolicy.PastTakeoff && JumpForwardPolicy.OutOfRange(true, 0.16f, 0f, 0f, false, 5.45f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(true, -1f, 0.9f, 4f, false, 5.45f) == JumpForwardPolicy.OffLine && JumpForwardPolicy.OutOfRange(true, -1f, 0.75f, 4f, false, 5.45f) == null &&
          JumpForwardPolicy.OutOfRange(true, float.NaN, 0f, 0f, false, 5.45f) == JumpForwardPolicy.OffLine && JumpForwardPolicy.OutOfRange(true, -1f, float.NaN, 0f, false, 5.45f) == JumpForwardPolicy.OffLine &&
          JumpForwardPolicy.OutOfRange(true, -0.4f, 0.1f, 3.6f, false, 5.45f) == null && JumpForwardPolicy.OutOfRange(true, -0.3f, 0f, 1.2f, true, 5.45f) == null &&
          JumpForwardPolicy.OutOfRange(true, -3.61f, 0f, 0f, false, 5.45f) == null && JumpForwardPolicy.OutOfRange(true, -3.5f, 0f, 0f, false, 5.45f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(true, -2.05f, 0f, 2.0f, false, 5.45f) == null && JumpForwardPolicy.OutOfRange(true, -1.9f, 0f, 2.0f, false, 5.45f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(false, -0.61f, 0f, 0f, false, 3f) == null && JumpForwardPolicy.OutOfRange(false, -0.3f, 0f, 0f, false, 3f) == JumpForwardPolicy.NoRoom &&
          JumpForwardPolicy.OutOfRange(false, -0.1f, 0f, 1.2f, false, 3f) == null && JumpForwardPolicy.OutOfRange(false, 0.3f, 0f, 3f, false, 3f) == JumpForwardPolicy.PastTakeoff,
        "RC173s rule 3: past the takeoff point, off the line or without the room for the gait (Sprint 3.6 m standing, 2 m at 2 m/s; Run 0.6 m) is out of range; running at the takeoff gait or sprinting is in range");
    Check(JumpForwardPolicy.LateralAllowed(0f) == JumpPolicy.LeadInLateral && Math.Abs(JumpForwardPolicy.LateralAllowed(1f) - 0.8f) < Eps &&
          JumpForwardPolicy.LateralAllowed(10f) == JumpPolicy.MaxLeadInLateral && JumpForwardPolicy.LateralAllowed(float.NaN) == JumpPolicy.LeadInLateral &&
          JumpForwardPolicy.LateralAllowed(-3f) == JumpPolicy.LeadInLateral,
        "RC173s rule 3: the line allows 0.5 m off it at the takeoff point, growing 0.3 m per metre back to 1.5 m (the pure pursuit straightens it)");
    // 66.3 every in-range start reaches its takeoff gait speed before the window closes (offline: a constant 2.5 m/s2, no physics)
    int sims66 = 0, inRange66 = 0;
    foreach (bool sprint in new[] { true, false })
        foreach (float along in new[] { 0f, 0.5f, 1.1f, 2f, 2.5f, 3f, 3.6f })
            for (float f = -6f; f <= 0.2f; f += 0.05f)
            {
                sims66++;
                if (JumpForwardPolicy.OutOfRange(sprint, f, 0f, along, false, 5.45f) != null) continue;
                inRange66++;
                float room = Math.Max(0f, -f) + JumpPolicy.MaxOvershoot, vEnd = (float)Math.Sqrt(along * along + 2f * 2.5f * room);
                float need = sprint ? JumpForwardPolicy.RunTakeoffSpeed(5.45f) : JumpPolicy.MinSpeed;
                Must(vEnd >= need, () => "RC173s sim: " + (sprint ? "Sprint" : "Run") + " jump in range at forward " + f + " moving " + along + " reaches only " + vEnd + " m/s (needs " + need + ")");
            }
    Check(sims66 > 1000 && inRange66 > 400,
        "RC173s rule 3: every body judged in range reaches its takeoff gait speed by the end of the window when it only runs forward (accelerating 2.5 m/s2)");
    // 66.4 rule 4 and rule 5
    Check(JumpForwardPolicy.Missed(0.17f) && !JumpForwardPolicy.Missed(0.16f) && !JumpForwardPolicy.Missed(-1f),
        "RC173s rule 4: past the takeoff window (legacy MissedJumpWindow, 0.16 m) is a miss for the arbiter, never a walk back");
    float back66 = JumpPolicy.RunUpApproachMetres(true);
    Check(Math.Abs(back66 - 4.15f) < Eps && JumpForwardPolicy.StartsInPlace(-1.12f, -0.15f, back66) && JumpForwardPolicy.StartsInPlace(-4.5f, 0f, back66) &&
          JumpForwardPolicy.StartsInPlace(-4.58f, 0.6f, back66) && !JumpForwardPolicy.StartsInPlace(-4.7f, 0f, back66) && !JumpForwardPolicy.StartsInPlace(0.05f, 0f, back66) &&
          JumpForwardPolicy.StartsInPlace(0f, 0f, back66) && !JumpForwardPolicy.StartsInPlace(-1f, 0.61f, back66) && !JumpForwardPolicy.StartsInPlace(float.NaN, 0f, back66) &&
          !JumpForwardPolicy.StartsInPlace(-1f, 0f, float.NaN) && JumpForwardPolicy.StartsInPlace(-0.4f, 0f, -1f) && !JumpForwardPolicy.StartsInPlace(-0.5f, 0f, -1f),
        "RC173s rule 5: on the jump line between the approach point (4.15 m + 0.45 m) and the takeoff point the approach ends where the body stands");
    Check(JumpForwardPolicy.ShortApproachMetres > JumpPolicy.MaxOvershoot && JumpForwardPolicy.ShortApproachMetres < JumpPolicy.RunUpApproachMetres(false) &&
          JumpForwardPolicy.ShortApproachMetres >= JumpForwardPolicy.RunRoomMetres + AgentStateMachine.ApproachArriveMetres,
        "RC173s rule 5: the fallback approach point (1.1 m) is before the takeoff point and leaves a Run jump its 0.6 m of room after the arrival radius");
    // 66.5 rule 6: a Drop starts where the body waits past its staging point
    float a39 = 0f, l39 = 0f, n39 = 0f;
    WalkPolicy.Project(-141.88f, 10.93f, -142.31f, 10.94f, -137.99f, 10.93f, out a39, out l39, out n39);
    Check(Math.Abs(a39 - 0.43f) < 0.02f && Math.Abs(n39 - 4.32f) < 0.02f && ForwardStartPolicy.DropAhead(a39, l39, 2.99f - 2.95f, n39) &&
          ForwardStartPolicy.DropAhead(0.65f, 0.05f, 0.04f, n39) && ForwardStartPolicy.DropAhead(1.5f, 0f, 0f, n39) && !ForwardStartPolicy.DropAhead(1.51f, 0f, 0f, n39) &&
          !ForwardStartPolicy.DropAhead(-0.2f, 0f, 0f, n39) && !ForwardStartPolicy.DropAhead(0f, 0f, 0f, n39) && !ForwardStartPolicy.DropAhead(0.43f, 0.61f, 0f, n39) &&
          !ForwardStartPolicy.DropAhead(0.43f, 0f, -0.41f, n39) && !ForwardStartPolicy.DropAhead(0.43f, 0f, 0.41f, n39) &&
          ForwardStartPolicy.DropAhead(0.9f, 0f, 0f, 2f) && !ForwardStartPolicy.DropAhead(1.01f, 0f, 0f, 2f) &&
          !ForwardStartPolicy.DropAhead(float.NaN, 0f, 0f, n39) && !ForwardStartPolicy.DropAhead(0.4f, 0f, 0f, 0f),
        "RC173s rule 6: the bots waiting 0.43 - 0.65 m past DropDown #1000039's staging point start the drop there (before: walked back 0.25 m); not behind it, aside, off the level or past half the drop");
    // 66.6 one passage, one line
    Check(PortalAdmissionPolicy.SharesLine(st89, se89, st126, se126) && PortalAdmissionPolicy.SharesLine(st126, se126, st89, se89) &&
          PortalAdmissionPolicy.SameWay(st89, se89, st126, se126) && Math.Sqrt((se89.X - se126.X) * (se89.X - se126.X) + (se89.Z - se126.Z) * (se89.Z - se126.Z)) > PortalAdmissionPolicy.ShareSettleMetres,
        "RC173s: Jump #89 and Vault #126 (one staging point, one roof 3.66 m apart, the same way) share one admission line (RC173r: two lines, bots ran into each other)");
    Check(!PortalAdmissionPolicy.SameWay(st89, se89, st89, new V3(se89.X, se89.Y, se89.Z - 3f)) &&
          !PortalAdmissionPolicy.SameWay(st89, se89, st89, new V3(se89.X, se89.Y + 0.6f, se89.Z)) &&
          !PortalAdmissionPolicy.SameWay(st89, se89, st89, new V3(se89.X - 5.1f, se89.Y, se89.Z)) &&
          !PortalAdmissionPolicy.SameWay(st89, se89, se89, st89) &&
          !PortalAdmissionPolicy.SameWay(st89, se89, new V3(se89.X + 0.3f, se89.Y, se89.Z), se89) &&
          !PortalAdmissionPolicy.SharesLine(st89, se89, new V3(st89.X, st89.Y, st89.Z + 1.3f), se126) &&
          PortalAdmissionPolicy.SameWay(st89, se89, st89, new V3(se89.X + 4.9f, se89.Y, se89.Z + 0.4f)),
        "RC173s: not the same way - turned 17 degrees, another level, settle points over 5 m apart, the reverse direction, a link too short to have a way; a staging point 1.3 m aside keeps its own line");
    Check(Math.Abs(RunUpPolicy.JumpZoneBack(true) - (JumpPolicy.RunUpApproachMetres(true) + RunUpPolicy.ZoneMarginMetres)) < Eps &&
          RunUpPolicy.JumpZoneBack(true) < JumpPolicy.MaxRunUpSprintMetres + RunUpPolicy.ZoneMarginMetres,
        "RC173s: the Jump run-up zone ends at the run-up approach point plus 1 m (no run-up from further back exists any more)");
    // 66.7 source: forward only, stand-in first, the route kept, the queue
    string jx66 = Read("CoreV2", "Agent", "JumpExecutor.cs"), aj66 = Read("CoreV2", "Agent", "AgentJump.cs"), ah66 = Read("CoreV2", "Agent", "AgentHost.cs"),
           ac66 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ar66 = Read("CoreV2", "Agent", "AgentRecovery.cs");
    string jt66 = Method(jx66, "internal ExecutorStatus Tick(BotOwner bot, Player player, float now, bool blockedByBody, out Vector3 direction)");
    Check(!jx66.Contains("PlaceLeadIn(") && !jx66.Contains("RunUpAgain(") && !jx66.Contains("++Corrections") && !jx66.Contains("SprintCorrections++") &&
          !jx66.Contains("JumpPolicy.SprintLate(") && !jx66.Contains("JumpPolicy.NeedsLeadIn(") && !jx66.Contains("Enter(JumpPhase.LeadIn") &&
          jx66.Contains("runUp = Mathf.Max(0f, -Forward);") && jx66.Contains("leadIn = pos;") &&
          jt66.Contains("string block = JumpForwardPolicy.Block(sprintJump, t, DemonstratedSpeed, StandIn);") &&
          jt66.Contains("if (JumpForwardPolicy.Missed(Forward)) return Fail(\"jumpTakeoffMissed\", \"overshot:\" + block);") &&
          jt66.Contains("RunTakeoff = sprintJump && state != EPlayerState.Sprint;") &&
          jx66.Contains("if (OutOfRange == JumpForwardPolicy.PastTakeoff) Fail(\"jumpTakeoffMissed\", JumpForwardPolicy.PastTakeoff);") &&
          Method(jx66, "internal string Range(TraversalEdge edge, Vector3 stagingPoint, Vector3 settlePoint, Player player)").Contains("JumpForwardPolicy.OutOfRange("),
        "RC173s rules 1 - 4: the executor has no walk-back left (no lead-in, no run-up again, no corrections), uses the Run takeoff gait, and a miss or a body past the takeoff fails to the arbiter");
    string si66 = Method(aj66, "private bool TakeStandInFirst(float now)");
    int ens66 = ah66.IndexOf("if (edgeClass == EdgeClass.Jump && TakeStandInFirst(now)) return;"), beg66 = ah66.IndexOf("jump.Begin(edge, staging, settle, Bot.GetPlayer, now, jumpHasStandIn);");
    Check(si66.Contains("FindRunUpStandIn()") && si66.Contains("string why = jump.Range(edge, staging, settle, Bot.GetPlayer);") && si66.Contains("if (why == null) return false;") &&
          si66.Contains("SwitchToAlternate(alt, \"outOfRange:\" + why, now)") && si66.Contains("AgentHost.JumpStandInsFirst++;") && si66.Contains("\"v2.agent.jumpStandIn\"") &&
          si66.Contains("alternateSwitches < RunUpPolicy.AlternatesPerCrossing") && ens66 > 0 && beg66 > ens66,
        "RC173s rule 3: a Jump crossing out of range takes the stand-in link before the executor starts (once per crossing allowance), and the executor learns whether one exists");
    Check(ar66.Contains("if (fromClass == EdgeClass.Jump) { AgentHost.RunUpStandIns++; standInFor = from; }") &&
          ah66.Contains("if (at < 0 && standInFor >= 0) at = PrivateLinkPublisher.FindPair(corners, index, EdgeClass.Jump, out id);") &&
          ah66.Contains("if (at >= 0 && id != RouteEdgeId && id == standInFor) {")   /* RC175a migration: was "id != EdgeId" (a leg chain's link id on the route) */ && ah66.Contains("standInFor = -1; jumpHasStandIn = false;   // RC173s"),
        "RC173s: a route that runs over the Jump the stand-in replaced keeps the crossing (RC173r: pathChanged, #89 <-> #126 bounced) and the stand-in is cleared with the crossing");
    Check(ac66.Contains("int others = HoldersOn(line, m.Id, Id);") && Method(ac66, "private static int HoldersOn(int line, int edgeId, string except)").Contains("o.EdgeId == edgeId") &&
          ac66.Contains("BodyAheadOnDrop(p)") && ac66.Contains("BodyInJumpRange(p)") && ac66.Contains("AgentHost.DropAheadStarts++;") && ac66.Contains("AgentHost.JumpInPlaceStarts++;") &&
          ac66.IndexOf("BodyAheadOnDrop(p)") < ac66.IndexOf("BodyInsideWalk(p)") && ac66.Contains("AgentHost.JumpShortApproaches++;") &&
          Method(ac66, "private bool BodyInJumpRange(Vector3 p)").Contains("JumpForwardPolicy.StartsInPlace(forward, lateral, JumpPolicy.RunUpApproachMetres(data.Sprint))") &&
          Method(ac66, "private bool BodyAheadOnDrop(Vector3 p)").Contains("ForwardStartPolicy.DropAhead(along, lateral, p.y - staging.y, length)"),
        "RC173s: the run-up hold counts only the holders running up this Jump (a stand-in's bot on the shared line is no run-up); Jump and Drop approaches end where the body already is");
    Check(ah66.Contains("rc173s = new { jumpStandInsFirst = JumpStandInsFirst, jumpRunTakeoffs = JumpRunTakeoffs, jumpInPlaceStarts = JumpInPlaceStarts, jumpShortApproaches = JumpShortApproaches,") &&
          ah66.Contains("dropAheadStarts = DropAheadStarts, standInRoutesKept = StandInRoutesKept, standInHoldsSkipped = StandInHoldsSkipped }") &&
          aj66.Contains("outOfRange = jump.OutOfRange, standIn = jump.StandIn"),
        "RC173s: v2.agent.summary rc173s and the jump trace (outOfRange, standIn, runTakeoff)");
    Check(!rt61.Contains("JumpForwardPolicy") && !rt61.Contains("ForwardStartPolicy") && !rt61.Contains("TakeStandInFirst") && !rt61.Contains("SameWay"),
        "RC173s: no RC173s rule lives in FollowerTraversalTestRuntime.cs");

    // 67 RC173t: raid 20261120-223650 (bigmap g2). Temporary WalkThrough #1000004 (legacy #215, a stair down to the north): the
    // lane went staging, entry, raw start, then 0.37 m back to the breadcrumb before it (0.23 m behind along the passage), then
    // on north - a 156-degree hairpin the RC173j shortcut check kept (shut over the stair edge); Ghost turned 411 degrees and
    // stalled. WalkThrough #200 handed over to Jump #89 (RC173g) and rejoined for 0.32 s in between: BotMover snapped Leon
    // 1.23 m and Ghost 1.58 m back to its last link point.
    var l67 = new List<float[]>
    {
        new[] { 164.14f, -0.49f, 25.30f }, new[] { 163.93f, -0.84f, 25.86f }, new[] { 163.43f, -0.70f, 26.02f }, new[] { 163.24f, -0.41f, 25.70f },
        new[] { 163.29f, -0.73f, 26.15f }, new[] { 163.37f, -1.25f, 26.82f }, new[] { 163.48f, -1.38f, 27.04f }, new[] { 163.19f, -1.44f, 27.79f }
    };
    List<float[]> k67 = LanePolicy.DropBacktracks(l67, out int r67);
    Check(r67 == 1 && k67.Count == 7 && !k67.Contains(l67[3]) && k67[0] == l67[0] && k67[6] == l67[7] && k67[2] == l67[2] && k67[3] == l67[4],
        "RC173t rule 1: #1000004's lane loses only the breadcrumb behind the raw start (163.24 / 25.70); staging, entry, raw start and the rest kept");
    LanePolicy.RemoveHairpins(l67, (a, b) => false, out int h67);
    LanePolicy.RemoveHairpins(k67, (a, b) => false, out int hk67);
    LanePolicy.DropBacktracks(k67, out int again67);
    Check(h67 == 0 && hk67 == 0 && again67 == 0 && LanePolicy.RemoveHairpins(l67, null, out _).Count == 7,
        "RC173t rule 1: RC173j kept the hairpin when the shortcut check said shut (the raid), would drop it when open; the lane without the step back has none left");
    Check(!LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 1f }, new[] { 0.5f, 0f, 0.1f }, 0f, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0f, 0f, -0.5f }, new[] { 0.3f, 3f, 0.2f }, 0f, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0f, 0f, -0.6f }, new[] { 1.2f, 0f, 0.3f }, 0f, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0.3f, 0f, -0.05f }, new[] { 0.1f, 0f, 0.4f }, 0f, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0f, 0f, -1.6f }, new[] { 0.2f, 0f, 0f }, 0f, 1f) &&
          LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0.2f, 0f, -0.4f }, new[] { 0.1f, 0f, 0.5f }, 0f, 1f) &&
          LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { -0.5f, 0f, -0.3f }, new[] { -0.6f, 0f, 0.6f }, 0f, 1f),
        "RC173t rule 1: a hairpin tip ahead (fence end), a switchback a storey up, a skip over 1 m, a step back of 0.1 m or less and long legs are kept; a short step back is dropped");
    Check(!LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0.2f, float.NaN, -0.4f }, new[] { 0.1f, 0f, 0.5f }, 0f, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0.2f, 0f, -0.4f }, new[] { 0.1f, 0f, 0.5f }, float.NaN, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f, 0f }, new[] { 0.2f, 0f, -0.4f }, new[] { 0.1f, 0f, 0.5f }, 0f, 0f) &&
          !LanePolicy.Backtrack(null, new[] { 0.2f, 0f, -0.4f }, new[] { 0.1f, 0f, 0.5f }, 0f, 1f) &&
          !LanePolicy.Backtrack(new[] { 0f, 0f }, new[] { 0.2f, 0f, -0.4f }, new[] { 0.1f, 0f, 0.5f }, 0f, 1f) &&
          LanePolicy.DropBacktracks(null, out int n67) == null && n67 == 0 &&
          LanePolicy.DropBacktracks(new List<float[]> { new[] { 0f, 0f, 0f }, new[] { 0f, 0f, 0.1f }, new[] { 0f, 0f, 0.2f } }, out int s67).Count == 3 && s67 == 0,
        "RC173t rule 1: NaN, no direction, a short point or a lane shorter than 0.3 m changes nothing");
    // 67.1 every simulated straight passage with one recorded step back loses exactly that point, and no clean lane loses any
    int sims67 = 0;
    for (float back = 0.15f; back <= 0.9f; back += 0.15f)
        for (float side = -0.4f; side <= 0.41f; side += 0.2f)
            for (float heading = 0f; heading < 360f; heading += 30f)
            {
                sims67++;
                float hr = heading * (float)Math.PI / 180f, ux67 = (float)Math.Sin(hr), uz67 = (float)Math.Cos(hr);
                Func<float, float, float[]> at67 = (f, l) => new[] { f * ux67 + l * uz67, 0f, f * uz67 - l * ux67 };
                var clean = new List<float[]> { at67(0f, 0f), at67(1f, 0f), at67(1.6f, side), at67(2.2f, 0f), at67(4f, 0f) };
                var dirty = new List<float[]> { at67(0f, 0f), at67(1f, 0f), at67(1.6f, 0f), at67(1.6f - back, side), at67(2.2f, 0f), at67(4f, 0f) };
                LanePolicy.DropBacktracks(clean, out int c67);
                List<float[]> d67 = LanePolicy.DropBacktracks(dirty, out int x67);
                Must(c67 == 0, () => "RC173t sim: clean lane heading " + heading + " side " + side + " lost " + c67);
                Must(x67 == 1 && !d67.Contains(dirty[3]), () => "RC173t sim: step back " + back + " heading " + heading + " side " + side + " dropped " + x67);
            }
    Check(sims67 >= 300, "RC173t rule 1: one recorded step back (0.15 - 0.9 m, 0.4 m to either side, 12 headings) is dropped and a clean lane is never touched");
    // 67.2 rule 2: a route hand-over chains into its published run-up link
    Check(RollingStartPolicy.RouteChains(true, 89, 7, 89, 3.2f, 0.8f) && RollingStartPolicy.RouteChains(true, 126, 3, 126, 0.4f, -0.1f) &&
          !RollingStartPolicy.RouteChains(true, -4, 7, -4, 3.2f, 0.8f) && !RollingStartPolicy.RouteChains(false, 89, 7, 89, 3.2f, 0.8f) &&
          !RollingStartPolicy.RouteChains(true, 89, -1, -1, 3.2f, 0.8f) && !RollingStartPolicy.RouteChains(true, 89, 7, 126, 3.2f, 0.8f) &&
          !RollingStartPolicy.RouteChains(true, 89, 7, 89, RollingStartPolicy.HandoffChainMetres + 0.1f, 0f) &&
          !RollingStartPolicy.RouteChains(true, 89, 7, 89, 3.2f, RollingStartPolicy.HandoffMaxVertical + 0.1f) &&
          !RollingStartPolicy.RouteChains(true, 89, 7, 89, float.NaN, 0f) && !RollingStartPolicy.RouteChains(true, 89, 7, 89, 3.2f, float.NaN),
        "RC173t rule 2: #200 -> #89 chains (the route's next pair is the hand-over link, its start within 5 m / 2.5 m); a trail episode, no hand-over, another or no next link, too far or NaN rejoins");
    string we67 = Read("CoreV2", "Agent", "WalkExecutor.cs"), ah67 = Read("CoreV2", "Agent", "AgentHost.cs"), at67s = Read("CoreV2", "Agent", "AgentTrail.cs"),
           ao67 = Read("CoreV2", "Agent", "AgentHandoff.cs");
    int sb67 = we67.IndexOf("LanePolicy.SkipBehind(points"), db67 = we67.IndexOf("LanePolicy.DropBacktracks(points, out int backtracks);"), rh67 = we67.IndexOf("LanePolicy.RemoveHairpins(points, ShortcutOpen");
    Check(sb67 > 0 && db67 > sb67 && rh67 > db67 && we67.Contains("if (backtracks > 0) AgentHost.LaneBacktracksDropped += backtracks;") &&
          ah67.Contains("backtracksDropped = exec.BacktracksDropped,"),
        "RC173t rule 1: the Walk executor drops step-backs after the points behind the body and before the hairpin check, counted and traced");
    string cr67 = Method(ao67, "private bool ContinueRoute(float now, float speed)");
    int cc67 = cr67.IndexOf("ChainCrossed(now, \"routeHandoff\", 0f);"), id67 = cr67.IndexOf("EdgeId = next.Id;");
    // RC175a migration: the route crossing goes on to a leg chain's next leg first, then to ContinueRoute (was one line)
    Check(at67s.Contains("if (ContinueLeg(now, speed)) return true;") && at67s.Contains("return ContinueRoute(now, speed);             // RC173t rule 2") &&
          cr67.Contains("RollingStartPolicy.RouteChains(handedOver, exec.HandoffEdge, at, id, planar, dy)") && cc67 > 0 && id67 > cc67 &&
          cr67.Contains("ChainAdmitted(now, out string denied)") && cr67.Contains("startIndex = at;") && cr67.Contains("staging = body;") &&
          cr67.Contains("SuspendNow() != SuspendReason.None") && cr67.Contains("GeneralBots.IsQuarantined(next.Id)") &&
          ah67.IndexOf("if (ContinueTrail(now, speed)) return;") < ah67.IndexOf("relinked = BotMoverAdapter.Relink(Bot, out relinkGap);"),
        "RC173t rule 2: the route chain runs before the rejoin's relink and release, reports the Walk first, asks the link's line and keeps the route's place");
    Check(ah67.Contains("rc173t = new { laneBacktracksDropped = LaneBacktracksDropped, routeChained = RouteChained, routeChainsRefused = RouteChainsRefused }"),
        "RC173t: v2.agent.summary rc173t");
    Check(!rt61.Contains("DropBacktracks") && !rt61.Contains("ContinueRoute") && !rt61.Contains("RouteChains"),
        "RC173t: no RC173t rule lives in FollowerTraversalTestRuntime.cs");

    // 68 RC173u: the remaining roadmap items that need no raid. Rule 1: a mover registered through TraversalApi that keeps
    // writing Player.Move after Suspend is refused and, past the grace, disabled. Rule 2: TraversalApi v3 IsPostureHeld.
    // Rule 3: AgentScheduler (idle general bots on a distance schedule with a per-frame budget, tick-time record). Rule 4:
    // the QuestingBots 1.2.0 / LootingBots 1.8.0 calls the F12 test-bot simulations stand for.
    Check(BotTraversal.Api.MoverWritePolicy.FromMover("MyMover", "MyMover") && !BotTraversal.Api.MoverWritePolicy.FromMover("EFT", "MyMover") &&
          !BotTraversal.Api.MoverWritePolicy.FromMover(null, "MyMover") && !BotTraversal.Api.MoverWritePolicy.FromMover("MyMover", null) &&
          !BotTraversal.Api.MoverWritePolicy.FromMover("mymover", "MyMover") && !BotTraversal.Api.MoverWritePolicy.FromMover("", ""),
        "RC173u rule 1: only a write from the suspended mover's own assembly is its write (EFT's, another mod's and unknown writers pass)");
    Check(!BotTraversal.Api.MoverWritePolicy.Counts(0f) && !BotTraversal.Api.MoverWritePolicy.Counts(0.2f) && BotTraversal.Api.MoverWritePolicy.Counts(0.25f) &&
          BotTraversal.Api.MoverWritePolicy.Counts(3f) && !BotTraversal.Api.MoverWritePolicy.Counts(float.NaN) &&
          !BotTraversal.Api.MoverWritePolicy.Disable(9) && BotTraversal.Api.MoverWritePolicy.Disable(10) && BotTraversal.Api.MoverWritePolicy.Disable(50),
        "RC173u rule 1: writes in the 0.25 s after Suspend are refused but not counted; the tenth counted one disables the registration");
    Func<int, int> lambda68 = x => x + 1;
    string own68 = typeof(Check68).Assembly.GetName().Name!;
    Check(BotTraversal.Api.MoverWritePolicy.AssemblyOf(typeof(Check68), null) == own68 && BotTraversal.Api.MoverWritePolicy.AssemblyOf(null, lambda68.Method) == own68 &&
          BotTraversal.Api.MoverWritePolicy.AssemblyOf(null, null) == null,
        "RC173u rule 1: a full mover is known by its type's assembly, a simple mover by its suspend callback's");
    // 68.1 a simulated suspended mover writing every frame at 60 fps: disabled after 0.25 s + 10 frames, BT's own and EFT's writes never refused
    {
        int refused = 0, counted = 0, disabledAt = -1;
        for (int f = 0; f < 120; f++)
        {
            float since = f / 60f;
            foreach (string writer in new[] { "MyMover", "EFT", "OtherMod" })
            {
                if (!BotTraversal.Api.MoverWritePolicy.FromMover(writer, "MyMover")) continue;
                refused++;
                if (BotTraversal.Api.MoverWritePolicy.Counts(since)) counted++;
                if (disabledAt < 0 && BotTraversal.Api.MoverWritePolicy.Disable(counted)) disabledAt = f;
            }
        }
        Check(refused == 120 && disabledAt == 24,
            "RC173u rule 1: at 60 fps the mover's 120 writes are refused, EFT's and another mod's 240 pass, and it is disabled at frame 24 (0.4 s)");
    }
    string mg68 = Read("CoreV2", "Api", "MoverWriteGuard.cs"), em68 = Read("CoreV2", "Api", "ExternalMovers.cs"), pl68 = Read("BotTraversalPlugin.cs"),
           ta68 = Read("CoreV2", "Api", "TraversalApi.cs"), ah68 = Read("CoreV2", "Agent", "AgentHost.cs"), sc68 = Read("CoreV2", "Host", "AgentScheduler.cs");
    Check(mg68.Contains("if (t == null || !typeof(Player).IsAssignableFrom(t)) continue;") && mg68.Contains("m.Name != \"Move\"") &&
          mg68.Contains("ps[0].ParameterType != typeof(Vector2)") && mg68.Contains("priority = Priority.First") &&
          Method(mg68, "private static bool Prefix(Player __instance)").Contains("if (!ExternalMovers.AnyGuarded) return true;") &&
          !mg68.Contains("\"1.") && !mg68.Contains("SAIN") && !mg68.Contains("ORBIT") &&
          pl68.Contains("global::BotTraversal.Api.MoverWriteGuard.Install(new HarmonyLib.Harmony(\"bottraversal.moveguard\"));"),
        "RC173u rule 1: Player.Move and its overrides found by name and shape (no version, no mod named), one count check when nothing is guarded");
    string amw68 = Method(em68, "internal static bool AllowMoveWrite(Player player)");
    Check(em68.Contains("Guard(bot, r);   // RC173u rule 1") && em68.IndexOf("Guard(bot, r);") > em68.IndexOf("r.Mover.Suspend(bot); }") &&
          amw68.Contains("!AgentHost.HoldsBody(g.Bot)") && amw68.Contains("MoverWritePolicy.FromMover(MotionDriver.WriterSource(), g.Mover.Assembly)") &&
          amw68.Contains("Disable(g.Mover, new InvalidOperationException(") && amw68.Contains("\"movedWhileSuspended\"") && amw68.Contains("\"v2.api.moverWrites\"") &&
          em68.Contains("if (s.Suspender != null && s.Suspender.Enabled) Unguard(s.Bot);") &&
          em68.Contains("r.Assembly = MoverWritePolicy.AssemblyOf(null, suspend.Method);") && em68.Contains("r.Assembly = MoverWritePolicy.AssemblyOf(mover.GetType(), null);") &&
          em68.Contains("moveGuard = MoverWriteGuard.Summary()"),
        "RC173u rule 1: guarded from the Suspend call until Bot Traversal lets go of the body (a disabled mover stays guarded), traced and summed");
    Check(BotTraversal.Api.TraversalApi.ApiVersion == 3 &&
          Method(ta68, "public static bool IsPostureHeld(BotOwner bot)").Contains("MotionDriver.HoldsPose(bot) || global::BotTraversal.CoreV2.Agent.MotionDriver.HoldsFollowerPose(bot)"),
        "RC173u rule 2: TraversalApi v3 IsPostureHeld covers the agent's crouch hold and the legacy follower's");
    // 68.2 rule 3: the schedule
    Check(BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(false, 500f) == 0f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 10f) == 0.1f &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 60f) == 0.1f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 60.5f) == 0.25f &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 150f) == 0.25f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 151f) == 0.5f &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, float.NaN) == 0.1f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, float.PositiveInfinity) == 0.1f &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.NearIdleSeconds == BotTraversal.CoreV2.Host.GeneralBotPolicy.IdleTickSeconds,
        "RC173u rule 3: followers and test bots every frame; general bots 0.1 s within 60 m (RC173), 0.25 s within 150 m, 0.5 s beyond; unknown distance is near");
    Check(BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(10f, 9.9f, 0.1f) && !BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(10f, 9.95f, 0.1f) &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(10f, 10f, 0f) && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(10f, float.NaN, 0.5f) &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.WithinBudget(0, 0.0) && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.WithinBudget(7, 0.59) &&
          !BotTraversal.CoreV2.Host.AgentSchedulerPolicy.WithinBudget(8, 0.0) && !BotTraversal.CoreV2.Host.AgentSchedulerPolicy.WithinBudget(2, 0.6) &&
          BotTraversal.CoreV2.Host.AgentSchedulerPolicy.WithinBudget(0, double.NaN),
        "RC173u rule 3: due by the interval; at most 8 idle scans and 0.6 ms of them a frame");
    // 68.3 simulated: 40 idle general bots at 5 - 400 m, 60 fps, 10 s, each scan 0.05 ms: no frame over budget, nobody starved
    {
        int bots = 40, frames = 600, worstFrame = 0;
        var last = new float[bots]; var gap = new float[bots]; var scansOf = new int[bots];
        for (int b = 0; b < bots; b++) { last[b] = float.NaN; gap[b] = 0f; }
        for (int f = 0; f < frames; f++)
        {
            float now = f / 60f; int scans = 0; double ms = 0.0;
            for (int b = 0; b < bots; b++)
            {
                float d = 5f + b * 10f;
                if (!BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(now, last[b], BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, d))) continue;
                if (!BotTraversal.CoreV2.Host.AgentSchedulerPolicy.WithinBudget(scans, ms)) continue;
                if (!float.IsNaN(last[b])) gap[b] = Math.Max(gap[b], now - last[b]);
                last[b] = now; scans++; ms += 0.05; scansOf[b]++;
            }
            worstFrame = Math.Max(worstFrame, scans);
        }
        bool fair = true;
        for (int b = 0; b < bots; b++)
        {
            float want = BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 5f + b * 10f);
            if (scansOf[b] < 5 || gap[b] > want + 0.1f) { fair = false; Must(false, () => "RC173u sim: bot " + b + " scans " + scansOf[b] + " longest gap " + gap[b]); }
        }
        Check(worstFrame <= 8 && fair,
            "RC173u rule 3: 40 idle general bots at 60 fps - never more than 8 scans a frame, and no bot waits more than 0.1 s past its own interval");
    }
    Check(ah68.Contains("AgentScheduler.BeginFrame();   // RC173u") && ah68.Contains("if (!AgentScheduler.TakeIdleSlot()) continue;") &&
          // RC173v migration: the tick record carries the agent's link (AgentScheduler.Note(..., a.EdgeId))
          ah68.Contains("bool idleScan = a.State == AgentState.Idle && a.General;") && ah68.Contains("AgentScheduler.Note(tickStart, idleScan, a.State, a.EdgeId);") &&
          ah68.Contains("scheduler = AgentScheduler.Summary(),") && ah68.Contains("AgentScheduler.ResetRaid();") &&
          sc68.Contains("ticks = Ticks, idleScans = IdleScans, deferred = Deferred, slowTicks = SlowTicks,"),
        "RC173u rule 3: only an idle general agent is scheduled (every other state ticks every frame); every tick is timed for v2.agent.summary scheduler");
    // 68.4 rule 4: the QuestingBots / LootingBots calls the simulations stand for
    string tt68 = Read("CoreV2", "TestTools", "TestBotTargets.cs");
    const string qbPath68 = "NavMesh.CalculatePath(start, end, -1, navMeshPath);", qbGo68 = "bot.Mover?.GoToByWay(botPath.Corners, botPath.ReachDistance);",
                 qbReach68 = "float reachDistance = 0.5f", lbGo68 = "BotOwner.GoToPoint(_destination, true, -1f, false, false);";
    Check(tt68.Contains("NavMesh.CalculatePath(bot.Position, target, NavMesh.AllAreas, ScratchPath)") &&   /* NavMesh.AllAreas is -1, the area mask QuestingBots passes */
          tt68.Contains("bot.Mover.GoToByWay(ScratchPath.corners, 0.5f);") && tt68.Contains("bot.GoToPoint(target, true, -1f, false, false,"),
        "RC173u rule 4: QuestingBotsSim plans with all areas (-1) and walks GoToByWay at 0.5 m reach; LootingBotsSim calls GoToPoint(dest, true, -1, false, false)");
    string mods68 = Path.GetFullPath(Path.Combine(root!, ".."));
    string ZipText68(string zip, string entryEnd)
    {
        string path = Path.Combine(mods68, zip);
        if (!File.Exists(path)) return "";
        using var z = System.IO.Compression.ZipFile.OpenRead(path);
        var e = z.Entries.FirstOrDefault(x => x.FullName.Replace('\\', '/').EndsWith(entryEnd, StringComparison.Ordinal));
        if (e == null) return "";
        using var r = new StreamReader(e.Open());
        return r.ReadToEnd();
    }
    string qbHelpers68 = ZipText68("SPTQuestingBots-1.2.0.zip", "Client/Helpers/BotPathingHelpers.cs"),
           qbData68 = ZipText68("SPTQuestingBots-1.2.0.zip", "Client/Models/Pathing/BotPathData.cs"),
           lbLogic68 = ZipText68("SPT-LootingBots-1.8.0-spt-4.1.zip", "LootingBots/Logic/LootingLogic.cs");
    bool haveSources68 = qbHelpers68.Length > 0 && qbData68.Length > 0 && lbLogic68.Length > 0;
    Check(!haveSources68 || (qbHelpers68.Contains(qbPath68) && qbHelpers68.Contains(qbGo68) && qbData68.Contains(qbReach68) && lbLogic68.Contains(lbGo68)),
        "RC173u rule 4: QuestingBots 1.2.0 and LootingBots 1.8.0 source (beside the repository" + (haveSources68 ? "" : ", not present here: recorded calls used") + ") still make exactly those calls");
    Check(!sc68.Contains("FollowerTraversalTestRuntime") && !rt61.Contains("AgentSchedulerPolicy") && !rt61.Contains("MoverWritePolicy") && !rt61.Contains("IsPostureHeld"),
        "RC173u: no RC173u rule lives in FollowerTraversalTestRuntime.cs");

    // 69 RC173v (raid 20261121-103534). Rule 1: the watchdog waits softly (20 s) while a follower's own AI runs, not PIT's
    // follow. Rule 2: an idle general bot within 20 m of a link scans every 0.1 s wherever the player is. Rule 3: Core v2
    // code compiled ahead of the first crossing, the slowest tick names its link. Rule 4: a general bot's leak says what
    // its agent knew. Diagnostics: who drove each movement-quality window.
    {
        string ol69 = Read("CoreV2", "Follow", "OwnLogic.cs"), pt69 = Read("CoreV2", "Follow", "PitTrailDriver.cs"),
               sc69 = Read("CoreV2", "Host", "AgentScheduler.cs"), jw69 = Read("CoreV2", "Host", "JitWarmup.cs"),
               ah69 = Read("CoreV2", "Agent", "AgentHost.cs"), hv69 = Read("CoreV2", "Host", "CoreV2Host.cs"),
               mq69 = Read("CoreV2", "Diagnostics", "MotionQuality.cs"), pl69 = Read("BotTraversalPlugin.cs"),
               lp69 = Read("CoreV2", "Topology", "PrivateLinkPublisher.cs");
        // 69.1 rule 1: what drives the follower
        Check(BotTraversal.CoreV2.Follow.OwnLogicPolicy.Classify(false, true, true, false, "X") == "unknown" &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.Classify(true, false, true, false, "X") == "unknown" &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.Classify(true, true, false, false, null) == "native" &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.Classify(true, true, true, true, "FollowAction") == "follow" &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.Classify(true, true, true, false, "CombatPostCombatLingerAction") == "CombatPostCombatLingerAction" &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.Classify(true, true, true, false, "") == "native",
            "RC173v rule 1: the follower's logic is PIT's follow, another logic by its type name, native (no custom logic) or unknown (no API / no PIT follow type)");
        Check(BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(0, "CombatHoldPositionAction") == 1 && BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(0, "native") == 1 &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(0, "follow") == 0 && BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(0, "unknown") == 0 &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(0, null) == 0 && BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(2, "follow") == 2 &&
              BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(1, "follow") == 1 && BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(2, "native") == 2,
            "RC173v rule 1: only a no-exemption follower its own AI drives becomes a soft wait; follow and unknown keep the RC164 watchdog; holds stay hard");
        // 69.2 rule 1 simulated: a follower held still (stalled every tick, 10 Hz) - following: teleported 8 s into the stall; own AI: not
        //      before 20 s (both counted from the start of the 4 s window that first saw it, as LivenessPolicy does)
        {
            float Final(BotTraversal.CoreV2.Arbitration.LivenessPolicy.Exemption ex)
            {
                var st = BotTraversal.CoreV2.Arbitration.LivenessPolicy.State.Fresh;
                for (int i = 0; i <= 600; i++)
                {
                    float now = 100f + i * 0.1f;
                    var step = BotTraversal.CoreV2.Arbitration.LivenessPolicy.Advance(ref st, BotTraversal.CoreV2.Arbitration.LivenessPolicy.Verdict.Stalled, ex, now, true);
                    if (step.Fire == 2) return now - 100f;
                }
                return float.PositiveInfinity;
            }
            float follow = Final(BotTraversal.CoreV2.Arbitration.LivenessPolicy.Exemption.None),
                  own = Final(BotTraversal.CoreV2.Follow.OwnLogicPolicy.WithOwnLogic(0, "CombatPostCombatLingerAction") == 1
                              ? BotTraversal.CoreV2.Arbitration.LivenessPolicy.Exemption.Soft : BotTraversal.CoreV2.Arbitration.LivenessPolicy.Exemption.None);
            Must(follow + BotTraversal.CoreV2.Arbitration.LivenessPolicy.WindowSeconds <= BotTraversal.CoreV2.Arbitration.LivenessPolicy.FinalSeconds + 0.5f && own + BotTraversal.CoreV2.Arbitration.LivenessPolicy.WindowSeconds >= BotTraversal.CoreV2.Arbitration.LivenessPolicy.SoftWaitCapSeconds && !float.IsPositiveInfinity(own), () => "RC173v sim: follow final " + follow + " s, own AI final " + own + " s");
            Check(follow + BotTraversal.CoreV2.Arbitration.LivenessPolicy.WindowSeconds <= BotTraversal.CoreV2.Arbitration.LivenessPolicy.FinalSeconds + 0.5f && own + BotTraversal.CoreV2.Arbitration.LivenessPolicy.WindowSeconds >= BotTraversal.CoreV2.Arbitration.LivenessPolicy.SoftWaitCapSeconds && !float.IsPositiveInfinity(own),
                "RC173v rule 1: a still follower that follows is teleported at the 8 s guarantee; one its own AI holds (raid 20261121-103534: 4 teleports) is left 20 s, still rescued after");
        }
        Check(pt69.Contains("string own = OwnLogic.Of(bot);") && pt69.Contains("ex = OwnLogicPolicy.WithOwnLogic(ex, own);") &&
              pt69.Contains("why = \"ownLogic:\" + own;") && pt69.IndexOf("if (ex == 0)") > pt69.IndexOf("AgentHost.SinceLineMoved(bot, Time.time));"),
            "RC173v rule 1: PitTrailDriver.LivenessExemption asks the own logic only when nothing else exempts the follower, and says why");
        // RC173w migration: the two types are looked up by full name in each assembly (TypeLookup.Find, rule 1), no longer by
        // AccessTools.TypeByName (was: ol69.Contains("AccessTools.TypeByName(\"DrakiaXYZ.BigBrain.Brains.BrainManager\")") / "...FollowAction\")")
        Check(ol69.Contains("TypeLookup.Find(\"DrakiaXYZ.BigBrain.Brains.BrainManager\")") && ol69.Contains("m.Name != \"GetActiveLogic\" || m.ReturnType != typeof(object)") &&
              ol69.Contains("ps.Length != 1 || ps[0].ParameterType != typeof(BotOwner)") && ol69.Contains("TypeLookup.Find(\"pitTeam.BigBrain.Actions.FollowAction\")") &&
              ol69.Contains("followAction.IsInstanceOfType(logic)") && !ol69.Contains("Version") && !ol69.Contains("\"1.") &&
              !ol69.Contains("using DrakiaXYZ"),
            "RC173v rule 1: BigBrain's GetActiveLogic found by name and shape, PIT's follow action by type name - no BigBrain / PIT version pinned, no compile-time BigBrain call");
        // 69.3 rule 2: the link rule of the schedule
        Check(BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 300f, 19f) == 0.1f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 300f, 20f) == 0.1f &&
              BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 300f, 21f) == 0.5f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 100f, 5f) == 0.1f &&
              BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 100f, 50f) == 0.25f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 300f, float.NaN) == 0.5f &&
              BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 300f, float.PositiveInfinity) == 0.5f && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(false, 300f, 1f) == 0f &&
              BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 10f, 500f) == 0.1f,
            "RC173v rule 2: within 20 m of a link an idle general bot scans every 0.1 s at any distance from the player; no link near: the RC173u player rule");
        {
            // a general bot 400 m from the player sprints at 6.5 m/s toward a link from 60 m away, 60 fps, host loop as AgentHost
            float last = float.NaN, prevT69 = float.NaN; int scansIn20 = 0; float worstGapIn20 = 0f;
            for (int f = 0; f < 60 * 10; f++)
            {
                float now = f / 60f, toLink = 60f - 6.5f * now;
                if (toLink < 0f) break;
                float interval = BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 400f);
                if (interval > BotTraversal.CoreV2.Host.AgentSchedulerPolicy.NearIdleSeconds && BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(now, last, BotTraversal.CoreV2.Host.AgentSchedulerPolicy.NearIdleSeconds) &&
                    !BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(now, last, interval))
                    interval = BotTraversal.CoreV2.Host.AgentSchedulerPolicy.IdleInterval(true, 400f, toLink);
                if (!BotTraversal.CoreV2.Host.AgentSchedulerPolicy.Due(now, last, interval)) continue;
                last = now;
                if (toLink <= 20f) { scansIn20++; if (!float.IsNaN(prevT69)) worstGapIn20 = Math.Max(worstGapIn20, now - prevT69); prevT69 = now; }
            }
            Must(scansIn20 >= 25 && worstGapIn20 <= 0.12f, () => "RC173v sim: scans within 20 m " + scansIn20 + ", worst gap " + worstGapIn20);
            Check(scansIn20 >= 25 && worstGapIn20 <= 0.12f,
                "RC173v rule 2: a far general bot sprinting at a link is scanned every 0.1 s over its last 20 m (raid 20261121-103534: every 0.5 s, 3 leaks)");
        }
        Check(ah69.Contains("interval = AgentSchedulerPolicy.IdleInterval(true, toPlayer, AgentScheduler.DistanceToLink(a.Bot));") &&
              ah69.Contains("if (interval <= AgentSchedulerPolicy.NearIdleSeconds) AgentScheduler.NearLinkScans++;") &&
              sc69.Contains("PrivateLinkPublisher.NearestStartPlanar(bot.Position)") && lp69.Contains("internal static float NearestStartPlanar(Vector3 point)") &&
              sc69.Contains("maxEdge = MaxEdge, nearLinkScans = NearLinkScans, jit = JitWarmup.Summary()"),
            "RC173v rule 2: the link distance is looked up only when the player rule would wait longer than 0.1 s; v2.agent.summary scheduler nearLinkScans");
        // 69.4 rule 3: compiled ahead
        Check(BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects("BotTraversal.CoreV2") && BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects("BotTraversal.CoreV2.Agent") &&
              BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects("BotTraversal.Api") && !BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects("BotTraversal.Core") &&
              !BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects("BotTraversal.CoreV2x") && !BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects(null) &&
              !BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects("EFT") &&
              BotTraversal.CoreV2.Host.JitWarmupPolicy.Compiles(false, false, true) && !BotTraversal.CoreV2.Host.JitWarmupPolicy.Compiles(true, false, true) &&
              !BotTraversal.CoreV2.Host.JitWarmupPolicy.Compiles(false, true, true) && !BotTraversal.CoreV2.Host.JitWarmupPolicy.Compiles(false, false, false),
            "RC173v rule 3: only Bot Traversal's Core v2 and TraversalApi code with a compilable body is compiled ahead (not the legacy core, not EFT)");
        {
            int selected = 0, compilable = 0;
            foreach (var t in typeof(BotTraversal.CoreV2.Host.JitWarmup).Assembly.GetTypes())
            {
                if (t.ContainsGenericParameters || !BotTraversal.CoreV2.Host.JitWarmupPolicy.Selects(t.Namespace)) continue;
                selected++;
                foreach (var m in t.GetMethods(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
                    if (BotTraversal.CoreV2.Host.JitWarmupPolicy.Compiles(m.IsAbstract, m.ContainsGenericParameters, true)) compilable++;
            }
            Check(selected >= 100 && compilable >= 1000,
                "RC173v rule 3: the selection covers the Core v2 assembly code (" + selected + " types, " + compilable + " methods here)");
        }
        Check(jw69.Contains("RuntimeHelpers.PrepareMethod(m.MethodHandle);") && jw69.Contains("IsBackground = true") && jw69.Contains("if (m.IsConstructor && m.IsStatic) continue;") &&
              !jw69.Contains("UnityEngine") && !jw69.Contains("Logger") &&
              // RC173w migration: the warm-up is no longer started (raid 20261121-115454: no gain, the first Climb still 77 ms)
              // (was: pl69.IndexOf("global::BotTraversal.CoreV2.Host.JitWarmup.Start();") > pl69.IndexOf("global::BotTraversal.Api.MoverWriteGuard.Install("))
              // RC173z1 migration: started again (RC173z found the 77 ms was the door scan; the first result took 17.2 ms, section 74)
              // (was: !pl69.Contains("global::BotTraversal.CoreV2.Host.JitWarmup.Start();") && pl69.Contains("global::BotTraversal.Api.MoverWriteGuard.Install("))
              pl69.IndexOf("global::BotTraversal.CoreV2.Host.JitWarmup.Start();") > pl69.IndexOf("global::BotTraversal.Api.MoverWriteGuard.Install(") &&
              pl69.IndexOf("global::BotTraversal.Api.MoverWriteGuard.Install(") >= 0 &&
              sc69.Contains("MaxEdge = edgeId >= 0 ? \"#\" + edgeId : null;"),
            "RC173v rule 3: compiled on a background thread after the patches (no Unity call, no static constructor run, no log from the thread); the slowest tick names its link");
        // 69.5 rule 4 and the movement-quality driver
        int lc69 = hv69.IndexOf("object context = general ? global::BotTraversal.CoreV2.Agent.AgentHost.LeakContext(bot, edgeId, UnityEngine.Time.time) : null;");
        Check(lc69 > 0 && lc69 < hv69.IndexOf("GeneralBots.NoteLeak(bot);") && hv69.Contains("context   // RC173v rule 4") &&
              Method(ah69, "internal static object LeakContext(BotOwner bot, int edgeId, float now)").Contains("routeUsesLink = used.Contains(edgeId)") &&
              Method(ah69, "internal static object LeakContext(BotOwner bot, int edgeId, float now)").Contains("sinceScan = a != null ? Math.Round(now - a.LastIdleTickAt, 2) : -1.0"),
            "RC173v rule 4: a general bot's link.leak carries its agent state, seconds since the last scan, metres to the player, its route and whether that route ran over the link (read before the agent ends)");
        Check(mq69.Contains("logic = global::BotTraversal.CoreV2.Follow.OwnLogic.Of(bot), agent = global::BotTraversal.CoreV2.Agent.AgentHost.StateOf(bot),") &&
              ah69.Contains("ownLogic = OwnLogic.Summary(),   // RC173v rule 1") && ah69.Contains("OwnLogic.ResetRaid();   // RC173v"),
            "RC173v: each v2.motion.quality window says which logic and agent state drove it; v2.agent.summary ownLogic");
        Check(!rt61.Contains("OwnLogic") && !rt61.Contains("JitWarmup") && !rt61.Contains("LinkNearMetres") && !rt61.Contains("LeakContext"),
            "RC173v: no RC173v rule lives in FollowerTraversalTestRuntime.cs");
    }

    // 70 RC173w (raid 20261121-115454). Rule 1: other mods' types looked up by full name per assembly, never by a full type
    // scan (the raid-start Core v2 frame: 1365 ms). Rule 2: a trail step is given back while the follower's own AI drives the
    // body (no approachStalled, no ladder, no teleport). Rule 3: a Core v2 PIT follower keeps the crowd write rules (yield /
    // rest), and a rest refuses a way through the standing player. Rule 4: EFT's injection timed, the leak's last-scan route.
    {
        string tl70 = Read("CoreV2", "Host", "TypeLookup.cs"), ah70 = Read("CoreV2", "Agent", "AgentHost.cs"), sm70 = Read("CoreV2", "Agent", "AgentStateMachine.cs"),
               at70 = Read("CoreV2", "Agent", "AgentTrail.cs"), mw70 = Read("Core", "FollowerMovementWriterAuthorityPatch.cs"),
               yc70 = Read("CoreV2", "Crowd", "YieldController.cs"), av70 = Read("CoreV2", "Agent", "AgentVault.cs"),
               sc70 = Read("CoreV2", "Host", "AgentScheduler.cs"), pl70 = Read("BotTraversalPlugin.cs");
        AgentStateMachine.Input B70(AgentState st, float now = 10f, float entered = 10f) => new AgentStateMachine.Input
        {
            State = st, Now = now, StateEnteredAt = entered, EdgeClass = EdgeClass.Drop, LearnedDuration = 1f, CorridorLength = 2f,
            DistanceAtStateEntry = 6f, DistanceToStaging = 6f, TakeoverRadius = 1.0f, HasCrossing = true, PathStillContainsCrossing = true,
            Grounded = true, GroundedStableFor = 1f
        };
        AgentStateMachine.Decision D70(AgentStateMachine.Input x) => AgentStateMachine.Decide(x);
        // 70.1 rule 1
        Check(BotTraversal.CoreV2.Host.TypeLookupPolicy.Accepts("Orbit.Core.OrbitManager") && BotTraversal.CoreV2.Host.TypeLookupPolicy.Accepts("A.B+Nested") &&
              !BotTraversal.CoreV2.Host.TypeLookupPolicy.Accepts("Orbit.Core.OrbitManager, Orbit") && !BotTraversal.CoreV2.Host.TypeLookupPolicy.Accepts(" A.B") &&
              !BotTraversal.CoreV2.Host.TypeLookupPolicy.Accepts("") && !BotTraversal.CoreV2.Host.TypeLookupPolicy.Accepts(null!) &&
              BotTraversal.CoreV2.Host.TypeLookupPolicy.Slowest(2.0, 3.5) == 3.5 && BotTraversal.CoreV2.Host.TypeLookupPolicy.Slowest(2.0, 1.0) == 2.0 &&
              BotTraversal.CoreV2.Host.TypeLookupPolicy.Slowest(2.0, double.NaN) == 2.0,
            "RC173w rule 1: a lookup takes a full type name only (no assembly part: no other mod's assembly or version pinned)");
        {
            var found = BotTraversal.CoreV2.Host.TypeLookup.Find("BotTraversal.CoreV2.Host.TypeLookupPolicy");
            int hits0 = BotTraversal.CoreV2.Host.TypeLookup.Hits;
            var again = BotTraversal.CoreV2.Host.TypeLookup.Find("BotTraversal.CoreV2.Host.TypeLookupPolicy");
            var nested = BotTraversal.CoreV2.Host.TypeLookup.Find("BotTraversal.CoreV2.Agent.AgentStateMachine+Input");
            int misses0 = BotTraversal.CoreV2.Host.TypeLookup.Misses;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var missing = BotTraversal.CoreV2.Host.TypeLookup.Find("DrakiaXYZ.BigBrain.Brains.BrainManager");
            var missing2 = BotTraversal.CoreV2.Host.TypeLookup.Find("DrakiaXYZ.BigBrain.Brains.BrainManager");
            sw.Stop();
            Must(found == typeof(BotTraversal.CoreV2.Host.TypeLookupPolicy) && ReferenceEquals(found, again) && BotTraversal.CoreV2.Host.TypeLookup.Hits == hits0 + 1 &&
                 nested == typeof(BotTraversal.CoreV2.Agent.AgentStateMachine.Input) && missing == null && missing2 == null &&
                 BotTraversal.CoreV2.Host.TypeLookup.Misses == misses0 + 2 && sw.Elapsed.TotalMilliseconds < 50.0,
                () => "RC173w lookup: found " + found + ", nested " + nested + ", misses " + BotTraversal.CoreV2.Host.TypeLookup.Misses + ", two misses " + sw.Elapsed.TotalMilliseconds + " ms");
            Check(true, "RC173w rule 1: a type is found by full name (nested too) and cached; a missing mod is two plain misses, not cached (a later mod is still found), well under 50 ms");
        }
        {
            var sites = new List<string>();
            int finds = 0;
            foreach (string f in Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories))
            {
                foreach (string line in File.ReadAllLines(f))
                    if (line.Contains("TypeByName(") && !line.TrimStart().StartsWith("//")) sites.Add(Path.GetFileName(f));
                finds += Regex.Matches(File.ReadAllText(f), @"TypeLookup\.Find\(").Count;
            }
            Check(sites.Count == 0 && finds >= 8,
                "RC173w rule 1: no AccessTools.TypeByName call left in Bot Traversal (" + string.Join(",", sites) + "); " + finds + " lookups by full name");
        }
        Check(tl70.Contains("assemblies[i].GetType(fullName, false, false)") && !tl70.Contains("GetTypes()") && !tl70.Contains("AllTypes") &&
              !tl70.Contains("Version") && !tl70.Contains("UnityEngine") && ah70.Contains("typeLookup = global::BotTraversal.CoreV2.Host.TypeLookup.Summary()"),
            "RC173w rule 1: TypeLookup asks each assembly for the name (nothing enumerated, no version), v2.agent.summary rc173w.typeLookup times every lookup");
        // RC173z1 migration: the warm-up is started again before any raid (section 74)
        // (was: Check(!pl70.Contains("global::BotTraversal.CoreV2.Host.JitWarmup.Start();") && ..., "RC173w: the RC173v warm-up is not started (no gain measured); its summary says so"))
        Check(pl70.Contains("global::BotTraversal.CoreV2.Host.JitWarmup.Start();") && Read("CoreV2", "Host", "JitWarmup.cs").Contains("started = Started"),
            "RC173w (RC173z1 migration): the RC173v warm-up is started again; its summary says whether it ran");
        // 70.2 rule 2
        Check(BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Tracking) && BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Queue) &&
              BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Approach) && !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Execute) &&
              !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Exit) && !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Recover) &&
              !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(false, AgentState.Approach) && !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Idle) &&
              BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Releases(1.0f) && !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Releases(0.9f) &&
              !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Releases(float.NaN) && BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.RefusesAssign(true) &&
              !BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.RefusesAssign(false),
            "RC173w rule 2: only a trail step not yet taken over (Tracking / Queue / Approach) is given back, after 1 s of the own AI; a route crossing and an Execute never");
        foreach (AgentState st in new[] { AgentState.Tracking, AgentState.Queue, AgentState.Approach })
        {
            var i70 = B70(st); i70.OwnAiTook = true; i70.EntryDenied = st == AgentState.Queue;
            var d70 = D70(i70);
            Check(d70.Next == AgentState.Idle && d70.Reason == "ownAi" && !d70.Failure, "RC173w rule 2: " + st + " -> Idle \"ownAi\", not a failure");
        }
        {
            var e70 = B70(AgentState.Execute); e70.OwnAiTook = true; e70.Executor = ExecutorStatus.Running;
            Check(D70(e70).Next == AgentState.Execute, "RC173w rule 2: an Execute is never given back");
        }
        // 70.3 rule 2 simulated: a trail step in Approach, the body still from 0.0 s (the own AI holds it), 10 Hz
        {
            string Run(bool ownAi)
            {
                float since = -1f;
                for (int k = 0; k <= 50; k++)
                {
                    float now = 10f + k * 0.1f;
                    var a = B70(AgentState.Approach, now, 10f); a.SinceApproachProgress = now - 10f; a.DistanceToStaging = 4f; a.DistanceAtStateEntry = 4f;
                    bool drives = ownAi && BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Watches(true, AgentState.Approach);
                    if (drives && since < 0f) since = now;
                    a.OwnAiTook = drives && BotTraversal.CoreV2.Agent.OwnAiReleasePolicy.Releases(now - since + 1e-4f);
                    a.OwnAiDriving = drives;
                    var d = D70(a);
                    if (d.Failure) return "fail:" + d.FailureReason + "@" + Math.Round(now - 10f, 1);
                    if (d.Next != AgentState.Approach) return d.Next + ":" + d.Reason + "@" + Math.Round(now - 10f, 1);
                }
                return "stay";
            }
            string follow = Run(false), own = Run(true);
            Must(follow.StartsWith("fail:approachStalled") && own == "Idle:ownAi@1", () => "RC173w sim: following " + follow + ", own AI " + own);
            Check(true, "RC173w rule 2: a body held by its own AI is given back at 1.0 s (raid: approachStalled at 0.8 s, ladder to a teleport); a following body still fails approachStalled");
        }
        Check(sm70.Contains("if (i.OwnAiDriving) return Stay(i.State);") &&
              sm70.IndexOf("if (i.OwnAiDriving) return Stay(i.State);") < sm70.IndexOf("return Fail(AgentState.Recover, \"approachStalled\");") &&
              ah70.Contains("input.OwnAiTook = OwnAiTakes(now);") && ah70.IndexOf("input.OwnAiTook = OwnAiTakes(now);") < ah70.IndexOf("AgentStateMachine.Decision d = AgentStateMachine.Decide(input);") &&
              Method(ah70, "private bool OwnAiTakes(float now)").Contains("OwnAiReleasePolicy.Watches(Planned, State)") &&
              Method(ah70, "private bool OwnAiTakes(float now)").Contains("OwnLogicPolicy.OwnAi(logic)") &&
              ah70.Contains("\"v2.agent.ownAi\"") && ah70.Contains("AgentHost.OwnAiReleases++;") &&
              at70.Contains("if (OwnAiReleasePolicy.RefusesAssign(OwnLogicPolicy.OwnAi(OwnLogic.Of(Bot)))) { AgentHost.OwnAiAssignRefused++; return false; }") &&
              ah70.Contains("OwnAiReleases = OwnAiAssignRefused = 0;   // RC173w"),
            "RC173w rule 2: the agent asks the own logic before each decision on a trail step, logs v2.agent.ownAi, and the trail hands no step while the own AI drives");
        // 70.4 rule 3
        Check(BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(true, false, true, false) && !BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(true, true, true, true) &&
              !BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(false, false, true, false) && BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(false, false, false, true) &&
              !BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(true, false, false, false),
            "RC173w rule 3: an unscoped destination write is refused while yielding, any refused rest write while resting; Bot Traversal's own writes never");
        Check(BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(0f, 0f, 6f, 0.13f, 3f, 0f) &&
              !BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(0f, 0f, 6f, 3f, 3f, 0f) &&
              !BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(0f, 0f, 2f, 0f, 3f, 0f) &&
              !BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(0f, 0f, -3f, 0f, 3f, 0f) &&
              !BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(0f, 0f, 0f, 6f, 3f, 0f) &&
              !BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(1f, 1f, 1f, 1f, 3f, 0f) &&
              BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathClearance == 1.0f,
            "RC173w rule 3: a way runs through the player when he stands between its ends within 1 m of its line (not short of him, not away from him, not to his side)");
        {
            // Knight (raid 20261121-115454, 489 - 552 s): rested 3 m from the standing player; PIT's slot 3 m beyond him, asked every 3 s for 60 s
            float fx = 0f, fz = 0f, px = 3f, pz = 0.2f, dx = 6f, dz = 0.1f;
            int oldWalks = 0, newWalks = 0;
            for (float t = 0f; t < 60f; t += 3f)
            {
                float toPlayer = (float)Math.Sqrt((px - fx) * (px - fx) + (pz - fz) * (pz - fz)), destToPlayer = (float)Math.Sqrt((px - dx) * (px - dx) + (pz - dz) * (pz - dz));
                bool restOld = BotTraversal.CoreV2.Crowd.YieldPolicy.RestRefuses(toPlayer, destToPlayer);
                bool restNew = restOld || BotTraversal.CoreV2.Crowd.YieldPolicy.RestPathThroughPlayer(fx, fz, dx, dz, px, pz);
                if (!restOld) oldWalks++;   // RC173v: and a Core v2 follower was not judged at all
                if (!BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(true, false, false, restNew)) newWalks++;
            }
            Must(oldWalks == 20 && newWalks == 0, () => "RC173w sim: walks through the player before " + oldWalks + ", now " + newWalks);
            Check(true, "RC173w rule 3: Knight's 20 walks through the standing player in 60 s (8 circles) are all refused; he stays where he stepped to");
        }
        string core70 = Method(mw70, "private static bool AllowCore(BotOwner bot, string writeKind,Vector3? candidate)");
        Check(core70.IndexOf("if (bot == null || !BossPlayers.IsPitFollower(bot)) return true;") > 0 &&
              core70.IndexOf("CrowdWritePolicy.Refuses(") > core70.IndexOf("if (bot == null || !BossPlayers.IsPitFollower(bot)) return true;") &&
              core70.Contains("TestBotMotionGuard.Issuing || FollowerMovementWriterAuthority.HasExplicitControlScope ||") &&
              core70.Contains("global::BotTraversal.CoreV2.Follow.PitTrailDriver.Holds(bot) || global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(bot),") &&
              core70.IndexOf("CrowdWritePolicy.Refuses(") < core70.IndexOf("PermitOriginalManualRegroup") &&
              Method(mw70, "private static bool PatchBotPathControllerGoToByWay(BotPathController __instance, Vector3[] __0, out long __state)").Contains("if (Allow(bot, \"BotOwner.GoToPoint\", target)) return true;"),
            "RC173w rule 3: the guard judges a Core v2 PIT follower's PIT / EFT writes by the crowd rules only (none of the legacy authority), PIT's GoToByWay follow path too");
        Check(Method(yc70, "internal static bool RefuseApproachWhileResting(BotOwner bot, Vector3 destination)").Contains("YieldPolicy.RestPathThroughPlayer(b.x, b.z, destination.x, destination.z, p.x, p.z)") &&
              yc70.Contains("internal static int CoreV2CrowdRefusals, RestThroughPlayerRefusals;"),
            "RC173w rule 3: the rest refuses a way through the standing player, counted apart");
        // 70.5 rule 4
        Check(av70.Contains("double injectMs = (System.Diagnostics.Stopwatch.GetTimestamp() - injectStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;") &&
              av70.IndexOf("long injectStart") < av70.IndexOf("bool ok = MotionDriver.InjectVault(lease, v, out string error);") &&
              av70.Contains("injectMs = Math.Round(injectMs, 3),") && sc70.Contains("maxInjectMs = Math.Round(MaxInjectMs, 3), maxInjectEdge = MaxInjectEdge") &&
              Method(ah70, "internal static object LeakContext(BotOwner bot, int edgeId, float now)").Contains("lastScanUsedLink = LastScanUsed(a, edgeId)") &&
              Method(ah70, "private static bool? LastScanUsed(TraversalAgent a, int edgeId)").Contains("PrivateLinkPublisher.LinksUsed(c, used);"),
            "RC173w rule 4: EFT's Vault / Climb injection is timed (v2.agent.vault injectMs, scheduler maxInjectMs); a leak says whether the last idle scan's route ran over the link");
        Check(!rt61.Contains("TypeLookup") && !rt61.Contains("OwnAiRelease") && !rt61.Contains("CrowdWritePolicy") && !rt61.Contains("RestPathThroughPlayer") && !rt61.Contains("injectMs"),
            "RC173w: no RC173w rule lives in FollowerTraversalTestRuntime.cs");
    }

    // 71 RC173x (raid 20261121-131021). Rule 1: Approach progress on either measure (route metres left or straight distance; a
    // corner overshot by the sprint stop is no stall). Rule 2: a group-yield path that starts on top of a staying body only has
    // to walk away from it (four followers spawned on one point stayed 3 s). Rule 3: the plugin update's hosts, follower scan
    // and raid start measured, the worst frame split. Rule 4: the slowest Core v2 tick names its longest section.
    {
        string cr71 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah71 = Read("CoreV2", "Agent", "AgentHost.cs"), gp71 = Read("CoreV2", "Crowd", "GroupYieldPlanner.cs"),
               yc71 = Read("CoreV2", "Crowd", "YieldController.cs"), ps71 = Read("CoreV2", "Diagnostics", "PerfSampler.cs"),
               sc71 = Read("CoreV2", "Host", "AgentScheduler.cs"), pl71 = Read("BotTraversalPlugin.cs"), ap71 = Read("CoreV2", "Agent", "ApproachProgressPolicy.cs");
        // 71.1 rule 1
        {
            float bl = float.NaN, bs = float.NaN;
            var g0 = BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Step(ref bl, 3.01f, ref bs, 2.94f);
            var g1 = BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Step(ref bl, 3.06f, ref bs, 2.60f);
            float rl = 5f, rs = 3f;
            var g2 = BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Step(ref rl, 4.5f, ref rs, 3.4f);
            float nl = 2f, ns = 2f;
            var g3 = BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Step(ref nl, float.NaN, ref ns, float.NaN);
            float el = 2f, es = 2f;
            var g4 = BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Step(ref el, 1.75f, ref es, 1.75f);
            Check(g0 == BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Gain.None &&
                  g1 == BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Gain.Straight && bl == 3.01f && bs == 2.60f &&
                  BotTraversal.CoreV2.Agent.ApproachProgressPolicy.StraightOnly(g1) &&
                  g2 == BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Gain.Route && rl == 4.5f && rs == 3f &&
                  g3 == BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Gain.None && nl == 2f && ns == 2f &&
                  g4 == BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Gain.None && el == 2f &&
                  BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Metres == 0.3f,
                "RC173x rule 1: a 0.3 m new best on the route (round a wall) or on the straight line (a corner cut) is progress; less, or NaN, is not");
        }
        {
            // 10 Hz from admission; returns where the Approach went (straight / route per tick) under the old and the new rule
            string Run(Func<int, float> left, Func<int, float> straight, bool both)
            {
                float bl = left(0), bs = straight(0), at = 10f;
                for (int k = 1; k <= 40; k++)
                {
                    float now = 10f + k * 0.1f;
                    if (both) { if (BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Step(ref bl, left(k), ref bs, straight(k)) != BotTraversal.CoreV2.Agent.ApproachProgressPolicy.Gain.None) at = now; }
                    else if (left(k) < bl - AgentStateMachine.ApproachProgressMetres) { bl = left(k); at = now; }
                    var a = new AgentStateMachine.Input
                    {
                        State = AgentState.Approach, Now = now, StateEnteredAt = 10f, EdgeClass = EdgeClass.Walk, LearnedDuration = 1f, CorridorLength = 3f,
                        DistanceAtStateEntry = straight(0), DistanceToStaging = straight(k), SinceApproachProgress = now - at, HasCrossing = true, PathStillContainsCrossing = true,
                        Grounded = true, GroundedStableFor = 1f
                    };
                    var d = AgentStateMachine.Decide(a);
                    if (d.Failure) return "fail:" + d.FailureReason + "@" + Math.Round(now - 10f, 1);
                    if (d.Next != AgentState.Approach) return d.Next + "@" + Math.Round(now - 10f, 1);
                }
                return "walking";
            }
            // Chris #170: the route measure rose 3.01 -> 3.06 m (corner overshot) while the body came in 2.94 -> 2.28 m over 0.8 s, then on in
            Func<int, float> chrisLeft = k => k <= 8 ? 3.01f + 0.05f * k / 8f : 3.06f - 0.25f * (k - 8);
            Func<int, float> chrisStraight = k => k <= 8 ? 2.94f - 0.66f * k / 8f : Math.Max(0f, 2.28f - 0.25f * (k - 8));
            string chrisOld = Run(chrisLeft, chrisStraight, false), chrisNew = Run(chrisLeft, chrisStraight, true);
            // stopped against a wall after sliding along it 0.5 s (straight 3.0 -> 2.4, then still): still a stall
            Func<int, float> wallLeft = k => 3.2f, wallStraight = k => Math.Max(2.4f, 3.0f - 0.12f * k);
            string wall = Run(wallLeft, wallStraight, true);
            // back and forth: no new best on either measure
            Func<int, float> pace = k => 2.2f + ((k % 4) < 2 ? 0f : 0.25f);
            string paced = Run(pace, pace, true);
            Must(chrisOld == "fail:approachStalled@0.8" && !chrisNew.StartsWith("fail") && wall == "fail:approachStalled@1.1" && paced == "fail:approachStalled@0.8",
                () => "RC173x sim: Chris old " + chrisOld + ", new " + chrisNew + "; wall " + wall + "; back and forth " + paced);
            Check(true, "RC173x rule 1: Chris's #170 (0.66 m closer, route measure up 0.05 m) was approachStalled at 0.8 s and now walks in; a body stopped at a wall or pacing still stalls");
        }
        Check(Method(cr71, "private void TickApproach(ref AgentStateMachine.Input input, float now)").Contains("var gain = ApproachProgressPolicy.Step(ref approachBest, left, ref approachBestStraight, d);") &&
              Method(cr71, "private void TickApproach(ref AgentStateMachine.Input input, float now)").Contains("if (gain != ApproachProgressPolicy.Gain.None) approachProgressAt = now;") &&
              Method(cr71, "private void EnterApproach(float now, Vector3? via, float arrive)").Contains("approachBestStraight = ApproachDistance(p);") &&
              ah71.Contains("approachStraightProgress = ApproachStraightProgress") && ah71.Contains("ApproachStraightProgress = 0;   // RC173x") &&
              !ap71.Contains("UnityEngine"),
            "RC173x rule 1: Approach keeps both bests (reset with the route), counts straight-only progress (v2.agent.summary rc173x); the policy is pure");
        // 71.2 rule 2
        {
            float[] px = { 0.1f, 0.3f, 0.5f, 0.7f, 0.9f }, pz = { 0f, 0f, 0f, 0f, 0f };
            float[] bx = { 0.2f, 0.0f, -0.3f }, bz = { 0f, 0f, 0f };
            float[] wx = { 0.3f, 0.6f, 0.52f }, wz = { 0f, 0f, 0f };
            Check(BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(px, pz, 0, 5, 0f, 0f, 0f, 0f) &&
                  !BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(bx, bz, 0, 3, 0.3f, 0f, 0.2f, 0f) &&
                  !BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(px, pz, 0, 5, -1.0f, 0f, 0.5f, 0.3f) &&
                  BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(px, pz, 0, 5, 0f, 1.0f, 0f, -0.6f) &&
                  BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(wx, wz, 0, 3, 0f, 0f, 0f, 0f) &&
                  !BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(new[] { 0.3f, 0.6f, 0.44f }, wz, 0, 3, 0f, 0f, 0f, 0f) &&
                  !BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathClearOf(px, pz, 0, 5, float.NaN, 0f, 0f, 0f) &&
                  BotTraversal.CoreV2.Crowd.GroupYieldPlanner.PathBodyClear == 0.55f && BotTraversal.CoreV2.Crowd.GroupYieldPlanner.OverlapSlack == 0.05f,
                "RC173x rule 2: a path that starts on a body walks away from it (never closer than it started, clear once clear); a path that starts clear keeps 0.55 m");
        }
        {
            // the raid-start spawn: four followers on one point, the same 6 spots each (1.8 m at 0 / +-35 deg, 2.5 m at 0 / +-20 deg), only 3 of them 0.9 m apart
            var spots = new List<(float x, float z)>();
            foreach (var (r, deg) in new[] { (1.8f, 0f), (1.8f, 35f), (1.8f, -35f), (2.5f, 0f), (2.5f, 20f), (2.5f, -20f) })
                spots.Add((r * (float)Math.Cos(deg * Math.PI / 180.0), r * (float)Math.Sin(deg * Math.PI / 180.0)));
            var agents = new BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Agent[4];
            for (int k = 0; k < 4; k++) agents[k] = new BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Agent { X = 0f, Z = 0f, Need = true, Movable = true, PlayerDistance = 0.47f };
            var xs = new List<float>(); var zs = new List<float>();
            var options = new List<BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Option>();
            for (int k = 0; k < 4; k++)
                foreach (var s in spots)
                {
                    float len = (float)Math.Sqrt(s.x * s.x + s.z * s.z);
                    int start = xs.Count;
                    for (float d = 0.3f; d < len; d += 0.2f) { xs.Add(s.x * d / len); zs.Add(s.z * d / len); }
                    xs.Add(s.x); zs.Add(s.z);
                    options.Add(new BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Option { Agent = k, X = s.x, Z = s.z, Cost = len, PathStart = start, PathCount = xs.Count - start });
                }
            var plan = BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Assign(agents, 4, options.ToArray(), options.Count, xs.ToArray(), zs.ToArray());
            int movers = plan.Chosen.Count(o => o >= 0), stays = plan.Chosen.Count(o => o < 0);
            bool apart = true;
            for (int a = 0; a < 4; a++) for (int b = a + 1; b < 4; b++)
                if (plan.Chosen[a] >= 0 && plan.Chosen[b] >= 0)
                {
                    var oa = options[plan.Chosen[a]]; var ob = options[plan.Chosen[b]];
                    if (Math.Sqrt((oa.X - ob.X) * (oa.X - ob.X) + (oa.Z - ob.Z) * (oa.Z - ob.Z)) < BotTraversal.CoreV2.Crowd.GroupYieldPlanner.SpotSeparation) apart = false;
                }
            Must(movers == 3 && stays == 1 && plan.OverlapStarts == 3 && apart && plan.Why.Count(w => w != null) == 1,
                () => "RC173x plan: movers " + movers + ", stays " + stays + ", overlap starts " + plan.OverlapStarts + ", apart " + apart + ", why " + string.Join(",", plan.Why.Where(w => w != null)));
            Check(true, "RC173x rule 2: the four stacked followers: three walk off to spots 0.9 m apart (raid: all four stayed 3 s, 36 groupNoSpot), the fourth has room next tick");
            // a teammate that cannot move, standing on the mover: walked away from (RC166f: pathThroughFixed)
            var fixedAgents = new[]
            {
                new BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Agent { X = 0f, Z = 0f, Need = true, Movable = true, PlayerDistance = 0.5f },
                new BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Agent { X = 0.1f, Z = 0f, Need = false, Movable = false, PlayerDistance = 0.6f }
            };
            var one = options.Where(o => o.Agent == 0).Select(o => o).ToArray();
            var fixedPlan = BotTraversal.CoreV2.Crowd.GroupYieldPlanner.Assign(fixedAgents, 2, one, one.Length, xs.ToArray(), zs.ToArray());
            Check(fixedPlan.Chosen[0] >= 0 && fixedPlan.OverlapStarts == 1,
                "RC173x rule 2: a follower standing on a teammate that cannot move walks away from it (was pathThroughFixed)");
        }
        Check(Method(gp71, "private static bool PathPastStayer(Ctx c, int o, int stayer)").Contains("return PathClearOf(c.Px, c.Pz, opt.PathStart, opt.PathCount, mover.X, mover.Z, c.Agents[stayer].X, c.Agents[stayer].Z);") &&
              gp71.Contains("if (!PathClearOf(c.Px, c.Pz, opt.PathStart, opt.PathCount, c.Agents[a].X, c.Agents[a].Z, ag.X, ag.Z)) { why = \"pathThroughFixed\"; return false; }") &&
              gp71.Contains("plan.OverlapStarts = CountOverlapStarts(c);") && yc71.Contains("GroupOverlapMoves += plan.OverlapStarts;") &&
              yc71.Contains("overlapStarts = plan.OverlapStarts,") && yc71.Contains("GroupOverlapMoves = 0;   // RC173x") &&
              ah71.Contains("groupOverlapMoves = YieldController.GroupOverlapMoves"),
            "RC173x rule 2: both path checks of the planner (a staying mover, a fixed body) use the rule; yield.group overlapStarts, rc173x.groupOverlapMoves");
        // 71.3 rule 3
        Check(BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Unmeasured(477.8, 100.0) > 377.79 && BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Unmeasured(477.8, 100.0) < 377.81 &&
              BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Unmeasured(10.0, 12.0) == 0.0 && BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Unmeasured(double.NaN, 1.0) == 0.0,
            "RC173x rule 3: the worst frame's unmeasured time is what no subsystem held (never negative)");
        {
            int hostsAt = pl71.IndexOf("using(PerfSampler.Measure(PerfSampler.Hosts))"), lateAt = pl71.IndexOf("TestBotHostility.EnsureLateTargets();");
            int scanAt = pl71.IndexOf("using(PerfSampler.Measure(PerfSampler.Scan))"), findAt = pl71.IndexOf("followers=FollowerEnvironment.FindFollowers();");
            int startAt = pl71.IndexOf("using(PerfSampler.Measure(PerfSampler.RaidStart))"), raidAt = pl71.IndexOf("FollowerTraversalTestRuntime.StartRaid(map);"), v2At = pl71.IndexOf("CoreV2Host.RaidStarted(map);");
            Check(hostsAt > 0 && hostsAt < lateAt && scanAt > 0 && scanAt < findAt && startAt > 0 && startAt < raidAt && raidAt < v2At &&
                  pl71.IndexOf("PerfSampler.BeginFrame();") < hostsAt &&
                  ps71.Contains("\"coreV2\", \"hosts\", \"scan\", \"raidStart\" }") && ps71.Contains("internal const int Hosts = 7, Scan = 8, RaidStart = 9;") &&
                  // RC174a migration: the worst-frame copy is a block now (it also keeps the frame's GC flag and host part)
                  // (was: ps71.Contains("if (total > worstMs) { worstMs = total; Array.Copy(subTicks, worstTicks, subTicks.Length); }"))
                  ps71.Contains("worst = Worst()") && ps71.Contains("if (total > worstMs)") && ps71.Contains("worstMs = total; Array.Copy(subTicks, worstTicks, subTicks.Length);   // RC173x rule 3") &&
                  ps71.Contains("unmeasuredMs = Math.Round(PerfSplitPolicy.Unmeasured(worstMs, measured), 3)"),
                "RC173x rule 3: the hosts block, the follower scan and the raid start are measured (perf.frame hosts / scan / raidStart); each window's worst frame is split (worst.top, unmeasuredMs)");
        }
        // 71.4 rule 4
        {
            BotTraversal.CoreV2.Host.AgentScheduler.ResetRaid();
            long t0 = BotTraversal.CoreV2.Host.AgentScheduler.Start();
            BotTraversal.CoreV2.Host.AgentScheduler.Section("watch");
            var spin = System.Diagnostics.Stopwatch.StartNew(); while (spin.Elapsed.TotalMilliseconds < 4.0) { }
            BotTraversal.CoreV2.Host.AgentScheduler.Section("executor");
            BotTraversal.CoreV2.Host.AgentScheduler.Note(t0, false, AgentState.Execute, 1000004);
            string slow = BotTraversal.CoreV2.Host.AgentScheduler.MaxSection; double slowMs = BotTraversal.CoreV2.Host.AgentScheduler.MaxSectionMs;
            long t1 = BotTraversal.CoreV2.Host.AgentScheduler.Start();
            BotTraversal.CoreV2.Host.AgentScheduler.Section("watch");
            BotTraversal.CoreV2.Host.AgentScheduler.Note(t1, false, AgentState.Idle, -1);
            bool kept = BotTraversal.CoreV2.Host.AgentScheduler.MaxSection == "executor" && BotTraversal.CoreV2.Host.AgentScheduler.MaxEdge == "#1000004";
            BotTraversal.CoreV2.Host.AgentScheduler.ResetRaid();
            Must(slow == "executor" && slowMs >= 3.9 && kept && BotTraversal.CoreV2.Host.AgentScheduler.MaxSection == null,
                () => "RC173x sections: slowest " + slow + " " + slowMs + " ms, kept " + kept);
            Check(true, "RC173x rule 4: the slowest tick keeps its longest section (a faster tick does not replace it; a raid reset clears it)");
        }
        {
            string tick71 = Method(ah71, "internal void Tick(float now)");
            int w = tick71.IndexOf("AgentScheduler.Section(\"watch\");"), bo = tick71.IndexOf("AgentScheduler.Section(\"body\");"), po = tick71.IndexOf("AgentScheduler.Section(\"portal\");"),
                ex = tick71.IndexOf("AgentScheduler.Section(\"executor\");"), st = tick71.IndexOf("AgentScheduler.Section(\"state\");"), de = tick71.IndexOf("AgentStateMachine.Decision d = AgentStateMachine.Decide(input);");
            Check(w > 0 && w < bo && bo < po && po < ex && ex < st && st < de && tick71.IndexOf("status = TickVault(player, now, out dir);") < ex &&
                  sc71.Contains("Section(\"decide\");   // RC173x rule 4") && sc71.Contains("maxSection = MaxSection, maxSectionMs = Math.Round(MaxSectionMs, 3)") &&
                  Method(sc71, "internal static long Start()").Contains("sectionAt = t; tickSectionMs = 0.0; tickSection = null;"),
                "RC173x rule 4: a tick marks watch, body, portal, executor (EFT's action calls inside), state and decide; v2.agent.summary scheduler.maxSection");
        }
        Check(!rt61.Contains("ApproachProgressPolicy") && !rt61.Contains("PathClearOf") && !rt61.Contains("PerfSplitPolicy") && !rt61.Contains("AgentScheduler.Section") && !rt61.Contains("OverlapStarts"),
            "RC173x: no RC173x rule lives in FollowerTraversalTestRuntime.cs");
    }
    // 72 RC173y (raid 20261121-141132). Rule 1: a waiter behind a Walk / Drop holder is not in its lead-in (no step back
    // before the ramp WalkThrough -> DropDown). Rule 2: a teammate that chased an owed demonstration over the links counts for
    // the teammate rule (the last one in line no longer takes the plain round). Rule 3: the Execute entry's parts timed and
    // the first Execute of a class flagged. Rule 4: the raid start split into its parts (perf.raidStart).
    {
        string cr72 = Read("CoreV2", "Agent", "AgentCrowd.cs"), ah72 = Read("CoreV2", "Agent", "AgentHost.cs"), pa72 = Read("CoreV2", "Crowd", "PortalAdmission.cs"),
               th72 = Read("CoreV2", "Follow", "TrailHost.cs"), tp72 = Read("CoreV2", "Follow", "TrailPolicy.cs"), ps72 = Read("CoreV2", "Diagnostics", "PerfSampler.cs"),
               sc72 = Read("CoreV2", "Host", "AgentScheduler.cs"), pl72 = Read("BotTraversalPlugin.cs"), ch72 = Read("CoreV2", "Host", "CoreV2Host.cs");
        // 72.1 rule 1
        Check(WaitSpotPolicy.BehindHolder(-1.3f, 0.2f) && !WaitSpotPolicy.BehindHolder(-0.2f, 0.2f) && !WaitSpotPolicy.BehindHolder(float.NaN, 0.2f) &&
              !WaitSpotPolicy.BehindHolder(-1.3f, float.NaN) && !WaitSpotPolicy.BehindHolder(float.NegativeInfinity, 0f) && WaitSpotPolicy.BehindHolderMetres == 0.6f &&
              WaitSpotPolicy.HolderOnlyForward(EdgeClass.Walk) && WaitSpotPolicy.HolderOnlyForward(EdgeClass.Drop) &&
              !WaitSpotPolicy.HolderOnlyForward(EdgeClass.VaultClimb) && !WaitSpotPolicy.HolderOnlyForward(EdgeClass.Jump),
            "RC173y rule 1: a waiter is behind the holder when it is more than 0.6 m further back on the axis (NaN / infinite: not); only Walk and Drop move forward only");
        Check(!WaitSpotPolicy.LeadInMatters(true, 0.2f, -1.3f, EdgeClass.Walk) && !WaitSpotPolicy.LeadInMatters(false, -0.4f, -2.0f, EdgeClass.Drop) &&
              WaitSpotPolicy.LeadInMatters(true, 0.2f, -1.3f, EdgeClass.VaultClimb) && WaitSpotPolicy.LeadInMatters(true, 0.2f, -1.3f, EdgeClass.Jump) &&
              WaitSpotPolicy.LeadInMatters(true, 0.2f, -0.2f, EdgeClass.Walk) && WaitSpotPolicy.LeadInMatters(true, -3.0f, -1.05f, EdgeClass.Walk) &&
              !WaitSpotPolicy.LeadInMatters(true, 0.5f, 0.0f, EdgeClass.Walk) && WaitSpotPolicy.LeadInMatters(true, 0.2f, float.NaN, EdgeClass.Walk),
            "RC173y rule 1: the lane stops mattering behind a Walk / Drop holder; a Vault's lead-in or a Jump's run-up, a waiter beside or ahead of the holder (RC173i: the holder running in from behind) and a holder past the staging point (as before) keep their rule");
        {
            // raid 20261121-141132, WalkThrough #1000025 (staging -> settle), the waiters sent out of the lane and the holder each time
            V3 st = new V3(-144.04f, 2.84f, 11.11f), se = new V3(-141.83f, 2.99f, 11.03f);
            float back = WaitSpotPolicy.LeadInBackFor(EdgeClass.Walk);
            (V3 waiter, V3 holder)[] cases =
            {
                (new V3(-146.03f, 2.3f, 11.0f), new V3(-144.46f, 2.75f, 11.04f)),    // 514.80 Knight, Chris crossing
                (new V3(-146.02f, 2.3f, 10.98f), new V3(-144.90f, 2.7f, 11.10f)),    // 515.68 Leon, Knight walking in
                (new V3(-145.32f, 2.45f, 11.0f), new V3(-143.85f, 2.8f, 11.10f)),    // 518.24 Ghost, Leon started inside (0.9 m back)
            };
            int oldOut = 0, newOut = 0;
            foreach (var c in cases)
            {
                float h = WaitSpotPolicy.Along(c.holder, st, se), w = WaitSpotPolicy.Along(c.waiter, st, se);
                bool inside = WaitSpotPolicy.InLeadInLane(c.waiter, st, se, back);
                if (inside && WaitSpotPolicy.LeadInMatters(true, h)) oldOut++;
                if (inside && WaitSpotPolicy.LeadInMatters(true, h, w, EdgeClass.Walk)) newOut++;
            }
            // RC173i (#1000042): the holder ran in from behind the waiter - the waiter still leaves the lane
            V3 rc173iWaiter = new V3(-145.09f, 2.6f, 11.07f), rc173iHolder = new V3(-148.5f, 1.9f, 11.0f);
            bool rc173i = WaitSpotPolicy.InLeadInLane(rc173iWaiter, st, se, back) &&
                          WaitSpotPolicy.LeadInMatters(true, WaitSpotPolicy.Along(rc173iHolder, st, se), WaitSpotPolicy.Along(rc173iWaiter, st, se), EdgeClass.Walk);
            Must(oldOut == 3 && newOut == 0 && rc173i, () => "RC173y ramp queue: old " + oldOut + ", new " + newOut + ", RC173i " + rc173i);
            Check(true, "RC173y rule 1: the ramp queue of #1000025 - old rule sent all 3 waiters back out of the lane (0.2 / 0.2 / 0.9 m), new rule none; a holder running in from behind still clears the lane");
        }
        {
            string lane72 = Method(cr72, "private bool InOtherCrossingLane(Vector3 p)");
            Check(lane72.Contains("float holderAlong = WaitSpotPolicy.Along(K(holder), K(s), K(e));") &&
                  lane72.Contains("if (!WaitSpotPolicy.LeadInMatters(sameLink, holderAlong)) { behindHolder = false; return false; }") &&
                  lane72.Contains("bool behind = inside && !WaitSpotPolicy.LeadInMatters(sameLink, holderAlong, WaitSpotPolicy.Along(K(p), K(s), K(e)), cls);") &&
                  lane72.IndexOf("if (behind) return false;") < lane72.IndexOf("inOwnLeadIn = inside && sameLink;") &&
                  lane72.IndexOf("holderRunningIn = true;") < lane72.IndexOf("if (behind) return false;") &&
                  lane72.Contains("if (behind && !behindHolder) AgentHost.WaitsBehindHolder++;") &&
                  ah72.Contains("waitsBehindHolder = WaitsBehindHolder") && ah72.Contains("WaitsBehindHolder = 0;   // RC173y") &&
                  pa72.Contains("=> LeadInMatters(sameLink, holderAlong) && !(HolderOnlyForward(holderClass) && BehindHolder(waiterAlong, holderAlong));"),
                "RC173y rule 1: the waiter's lane check (re-run every tick) uses the rule; the holder still counts as running in (RC173n); rc173y.waitsBehindHolder");
        }
        // 72.2 rule 2
        Check(TrailPolicy.TeammateTookLinks(false, false, true) && TrailPolicy.TeammateTookLinks(true, false, false) && TrailPolicy.TeammateTookLinks(false, true, false) &&
              !TrailPolicy.TeammateTookLinks(false, false, false),
            "RC173y rule 2: a teammate holding, having crossed, or having chased a demonstration over the links took the links");
        {
            // ep 20 (#217) at 454 - 457 s, in the order they came out of #1000016 (plain round / trail; #217's staging unreachable)
            (string who, float plain, float trail)[] team = { ("Ghost", 31.1f, 17.5f), ("Knight", 29.9f, 18.8f), ("Leon", 28.0f, 21.3f), ("Chris", 27.6f, 21.8f) };
            string Run(bool chaseCounts)
            {
                bool chased = false;
                var acts = new List<string>();
                foreach (var m in team)
                {
                    bool mate = chaseCounts && TrailPolicy.TeammateTookLinks(false, false, chased);
                    TrailDecision d = TrailPolicy.Decide(new TrailInput { HasOwed = true, OwedUsable = false, PlainComplete = true, PlainKnown = true, PlainLength = m.plain, TrailLength = m.trail, LeaderPlanar = 12f, TeammateCrosses = mate });
                    if (d.Action == TrailAction.Chase) chased = true;
                    acts.Add(d.Action.ToString());
                }
                return string.Join(",", acts);
            }
            string old72 = Run(false), new72 = Run(true);
            bool alone = TrailPolicy.Decide(new TrailInput { HasOwed = true, OwedUsable = false, PlainComplete = true, PlainKnown = true, PlainLength = 27.6f, TrailLength = 21.8f, LeaderPlanar = 12f }).Action == TrailAction.Skip;
            bool shortPlain = TrailPolicy.Decide(new TrailInput { HasOwed = true, OwedUsable = false, PlainComplete = true, PlainKnown = true, PlainLength = 21.0f, TrailLength = 21.8f, LeaderPlanar = 12f, TeammateCrosses = true }).Action == TrailAction.Skip;
            bool usable = TrailPolicy.Decide(new TrailInput { HasOwed = true, OwedUsable = true, PlainComplete = true, PlainKnown = true, PlainLength = 27.6f, TrailLength = 21.8f, LeaderPlanar = 12f, TeammateCrosses = true }).Action == TrailAction.Cross;
            Must(old72 == "Chase,Chase,Chase,Skip" && new72 == "Chase,Chase,Chase,Chase" && alone && shortPlain && usable,
                () => "RC173y ep 20: old " + old72 + ", new " + new72 + ", alone " + alone + ", short " + shortPlain + ", usable " + usable);
            Check(true, "RC173y rule 2: ep 20 - Chris, last out of #1000016, took the plain 27.6 m round (old) and now chases over the links like the three before it; alone it still skips, a really short plain way is still taken, a usable step is crossed");
        }
        Check(th72.Contains("internal readonly HashSet<int> ChasedEpisodes = new HashSet<int>();") &&
              th72.Contains("if (d.Action == TrailAction.Chase && owed != null) f.ChasedEpisodes.Add(owed.EpisodeId);") &&
              th72.IndexOf("f.ChasedEpisodes.Add(owed.EpisodeId);") < th72.IndexOf("f.Cursor = Math.Max(f.Cursor, leaderSeq);   // the owed stretch is retired") &&
              Method(th72, "private static bool TeammateCrosses(Follower f, TrailEpisode ep, out string who, out bool chased)").Contains("if (!TrailPolicy.TeammateTookLinks(holds, crossed, chasedIt)) continue;") &&
              th72.Contains("teammate = TeammateCrosses(f, owed, out teammateId, out bool teammateChased);") && th72.Contains("if (teammateChased) TeammateChaseHolds++;") &&
              th72.Contains("teammateChaseHolds = TeammateChaseHolds,") && th72.Contains("TeammateChaseHolds = 0;   // RC173y") &&
              ah72.Contains("teammateChaseHolds = global::BotTraversal.CoreV2.Follow.TrailHost.TeammateChaseHolds"),
            "RC173y rule 2: a Chase of an owed step marks it for the teammates; the teammate check counts it; v2.trail.teammate chased, rc173y.teammateChaseHolds");
        // 72.3 rule 3
        {
            BotTraversal.CoreV2.Host.AgentScheduler.ResetRaid();
            long t0 = BotTraversal.CoreV2.Host.AgentScheduler.Start();
            BotTraversal.CoreV2.Host.AgentScheduler.NoteFirstUse();
            var spin = System.Diagnostics.Stopwatch.StartNew(); while (spin.Elapsed.TotalMilliseconds < 3.0) { }
            BotTraversal.CoreV2.Host.AgentScheduler.Section("enter.begin");
            BotTraversal.CoreV2.Host.AgentScheduler.Note(t0, false, AgentState.Execute, 1000002);
            bool first = BotTraversal.CoreV2.Host.AgentScheduler.MaxFirstUse && BotTraversal.CoreV2.Host.AgentScheduler.MaxSection == "enter.begin";
            long t1 = BotTraversal.CoreV2.Host.AgentScheduler.Start();
            BotTraversal.CoreV2.Host.AgentScheduler.Note(t1, false, AgentState.Idle, -1);
            bool kept = BotTraversal.CoreV2.Host.AgentScheduler.MaxFirstUse;
            long t2 = BotTraversal.CoreV2.Host.AgentScheduler.Start();
            bool cleared = true;
            BotTraversal.CoreV2.Host.AgentScheduler.ResetRaid();
            long t3 = BotTraversal.CoreV2.Host.AgentScheduler.Start();
            var spin2 = System.Diagnostics.Stopwatch.StartNew(); while (spin2.Elapsed.TotalMilliseconds < 1.0) { }
            BotTraversal.CoreV2.Host.AgentScheduler.Note(t3, false, AgentState.Execute, 1000003);
            cleared = !BotTraversal.CoreV2.Host.AgentScheduler.MaxFirstUse;   // a new tick without the mark: not a first use
            BotTraversal.CoreV2.Host.AgentScheduler.ResetRaid();
            Must(first && kept && cleared && !BotTraversal.CoreV2.Host.AgentScheduler.MaxFirstUse && t2 > 0,
                () => "RC173y first use: first " + first + ", kept " + kept + ", cleared " + cleared);
            Check(true, "RC173y rule 3: the slowest tick records whether it entered the first Execute of a class (a later tick starts unmarked; a raid reset clears it)");
        }
        {
            string tick72 = Method(ah72, "internal void Tick(float now)");
            string tr72 = Method(ah72, "private void Transition(AgentStateMachine.Decision d, float now, float speed)");
            int le = tr72.IndexOf("AgentScheduler.Section(\"enter.lease\");"), fu = tr72.IndexOf("if (AgentHost.FirstExecuteOf(edgeClass)) AgentScheduler.NoteFirstUse();"),
                vb = tr72.IndexOf("vault.Begin(edge, staging, settle, Bot.GetPlayer, now);"), bg = tr72.IndexOf("AgentScheduler.Section(\"enter.begin\");"),
                api = tr72.IndexOf("ApiStart();   // RC173k"), sa = tr72.IndexOf("AgentScheduler.Section(\"enter.api\");"),
                ev = tr72.IndexOf("\"v2.agent.crossing\""), se = tr72.IndexOf("AgentScheduler.Section(\"enter.event\");"), en = tr72.IndexOf("Enter(AgentState.Execute, now, Planar(Bot.Position, staging));");
            Check(tr72.IndexOf("TakeStandInFirst(now)) return;") < le && le < fu && fu < vb && vb < bg && bg < tr72.IndexOf("ResetDoor();   // RC169c") &&
                  api < sa && sa < ev && ev < se && se < en &&
                  tick72.IndexOf("AgentScheduler.Section(\"decision\");") > tick72.IndexOf("AgentStateMachine.Decision d = AgentStateMachine.Decide(input);") &&
                  tick72.IndexOf("AgentScheduler.Section(\"decision\");") < tick72.IndexOf("Transition(d, now, speed);") &&
                  ah72.Contains("internal static bool FirstExecuteOf(EdgeClass cls) => executedClasses.Add(cls);") &&
                  !Method(ah72, "internal static void ResetRaid()").Contains("executedClasses") &&
                  sc72.Contains("maxFirstUse = MaxFirstUse") && Method(sc72, "internal static long Start()").Contains("tickFirstUse = false;"),
                "RC173y rule 3: the Execute entry marks lease, begin (the executor), api (other mods' listeners), event (the payload); the decision is its own section; the first Execute per class for the game session (not per raid)");
        }
        // 72.4 rule 4
        Check(BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Longest(new List<double> { 1.0, double.NaN, 339.5, 2.0 }) == 2 &&
              BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Longest(new List<double> { 5.0, 5.0 }) == 0 &&
              BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Longest(new List<double> { double.NaN }) == -1 &&
              BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Longest(new List<double>()) == -1 && BotTraversal.CoreV2.Diagnostics.PerfSplitPolicy.Longest(null) == -1,
            "RC173y rule 4: the longest raid-start part (NaN skipped, ties keep the first, none: -1)");
        {
            int b = pl72.IndexOf("RaidStartSplit.Begin();"), sr = pl72.IndexOf("FollowerTraversalTestRuntime.StartRaid(map);"), m1 = pl72.IndexOf("RaidStartSplit.Mark(\"startRaid\");"),
                rr = pl72.IndexOf("ResetRc164RaidState();", sr > 0 ? sr : 0), m2 = pl72.IndexOf("RaidStartSplit.Mark(\"resetRc164\");"), v2 = pl72.IndexOf("CoreV2Host.RaidStarted(map);"),
                m3 = pl72.IndexOf("RaidStartSplit.Mark(\"coreV2.rest\");"), e = pl72.IndexOf("RaidStartSplit.End(map);"), act = pl72.IndexOf("active=true;", e > 0 ? e : 0);
            string rs72 = Method(ch72, "internal static void RaidStarted(string mapId)");
            string[] steps = { "coreV2.shutdown", "coreV2.unpublish", "coreV2.agents", "coreV2.hooks", "coreV2.audit", "coreV2.candidates", "coreV2.import", "coreV2.merge", "coreV2.hygiene" };
            bool ordered = true; int last = -1;
            foreach (string s72 in steps) { int at = rs72.IndexOf("RaidStartSplit.Mark(\"" + s72 + "\")"); if (at <= last) ordered = false; last = at; }
            Check(b > 0 && b < sr && sr < m1 && m1 < rr && rr < m2 && m2 < v2 && v2 < m3 && m3 < e && e < act && ordered &&
                  rs72.IndexOf("RaidStartSplit.Mark(\"coreV2.import\")") > rs72.IndexOf("edges = r.Edges;") &&
                  rs72.IndexOf("RaidStartSplit.Mark(\"coreV2.hygiene\")") > rs72.IndexOf("ApplyHygiene(mapId);") &&
                  ps72.Contains("Runtime.WriteDiagnosticsV2Event(\"perf.raidStart\", null, new") && ps72.Contains("int top = PerfSplitPolicy.Longest(parts);") &&
                  Method(ps72, "internal static void Mark(string name)").Contains("if (!on) return;"),
                "RC173y rule 4: the raid start marks StartRaid, the RC164 reset and Core v2's steps in order; perf.raidStart names the longest (marks outside a raid start do nothing)");
        }
        Check(!rt61.Contains("BehindHolder") && !rt61.Contains("TeammateTookLinks") && !rt61.Contains("ChasedEpisodes") && !rt61.Contains("RaidStartSplit") &&
              !rt61.Contains("NoteFirstUse") && !rt61.Contains("FirstExecuteOf"),
            "RC173y: no RC173y rule lives in FollowerTraversalTestRuntime.cs");
    }
    // 73 RC173z (raid 20261121-163411). Rule 1: a grant given up to a closer bot carries the turn (the line order and the
    // hand-over agree; Climb #1000009: Ghost and Knight handed the grant over 35 times in 30 s, nobody climbed). Rule 2: a
    // line whose grant changed hands 4 times without a crossing beginning gives no more grants up. Rule 3: the scene's door
    // links are found at the raid start, a destroyed one is dropped (the first Vault's 77.6 ms enter.event).
    {
        string pa73 = Read("CoreV2", "Crowd", "PortalAdmission.cs"), dl73 = Read("CoreV2", "Agent", "DoorLinkIndex.cs"), ch73 = Read("CoreV2", "Host", "CoreV2Host.cs"),
               ah73 = Read("CoreV2", "Agent", "AgentHost.cs");
        // 73.1 rule 1
        {
            string taker = PortalAdmissionPolicy.TurnAfterYield("knight", null, "ghost", out string giverAfter);
            string taker2 = PortalAdmissionPolicy.TurnAfterYield("knight", "ghost", "ghost", out string giverAfter2);
            string taker3 = PortalAdmissionPolicy.TurnAfterYield("knight", "leon", "ghost", out string giverAfter3);
            Check(taker == "knight" && giverAfter == null && taker2 == "knight" && giverAfter2 == null && taker3 == "knight" && giverAfter3 == "leon",
                "RC173z rule 1: the taker holds the giver's turn; a turn the giver had from the taker goes back, another stays");
        }
        {
            // #1000009 at 254.85 s: Knight (joined first) 1.27 m, Ghost 0.75 m from the staging point, Ghost holds the grant Knight gave up
            var oldLine = new List<PortalAdmissionPolicy.Occupant>
            {
                new PortalAdmissionPolicy.Occupant { BotId = "knight", Zone = PortalZone.Entry, Order = 0, DistanceToStaging = 1.27f },
                new PortalAdmissionPolicy.Occupant { BotId = "ghost", Zone = PortalZone.Entry, Order = 1, DistanceToStaging = 0.75f },
            };
            var newLine = new List<PortalAdmissionPolicy.Occupant>
            {
                new PortalAdmissionPolicy.Occupant { BotId = "knight", Zone = PortalZone.Entry, Order = 0, DistanceToStaging = 1.27f },
                new PortalAdmissionPolicy.Occupant { BotId = "ghost", Zone = PortalZone.Entry, Order = 1, DistanceToStaging = 0.75f, TurnFrom = "knight" },
            };
            int oldGhost = PortalAdmissionPolicy.QueueIndex(oldLine, "ghost"), newGhost = PortalAdmissionPolicy.QueueIndex(newLine, "ghost"), newKnight = PortalAdmissionPolicy.QueueIndex(newLine, "knight");
            bool yields = PortalAdmissionPolicy.YieldsGrant(true, false, 1.27f, 0.75f);
            Must(yields && oldGhost == 1 && newGhost == 0 && newKnight == 1,
                () => "RC173z #1000009 order: yields " + yields + ", old ghost " + oldGhost + ", new ghost " + newGhost + ", knight " + newKnight);
            Check(true, "RC173z rule 1: #1000009 - closer by 0.52 m the grant went to Ghost (RC172c6) but the line still put Knight first (RC172b3, 1 m); with the turn carried Ghost is first, Knight second");
        }
        {
            // the replay through PortalAdmission: Knight granted, Ghost closer takes it, Ghost at the staging point asks again
            const int L73 = 1000009;
            PortalAdmission.Reset();
            int q;
            PortalAdmission.RequestEntry(L73, "knight", 0f, 1.27f, out q);
            var k1 = PortalAdmission.RequestCrossing(L73, "knight", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 0f, 1.27f, out q);
            PortalAdmission.RequestEntry(L73, "ghost", 0.2f, 0.75f, out q);
            var g1 = PortalAdmission.RequestCrossing(L73, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 0.2f, 0.75f, out q);
            bool knightYielded = PortalAdmission.TakeYielded(L73, "knight");
            var g2 = PortalAdmission.RequestCrossing(L73, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 0.6f, 0.6f, out int gi);
            var k2 = PortalAdmission.RequestCrossing(L73, "knight", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 0.6f, 1.13f, out int ki);   // the grant got by a yield is not taken back
            // Ghost is held at the entry and gives the grant back (RC173o): Knight stays second, no new hand-over
            bool returned = PortalAdmission.ReturnGrant(L73, "ghost");
            var k3 = PortalAdmission.RequestEntry(L73, "knight", 0.8f, 1.07f, out int ki3);
            var g3 = PortalAdmission.RequestCrossing(L73, "ghost", EdgeClass.VaultClimb, false, 0f, float.PositiveInfinity, 1.0f, 0.55f, out int gi3);
            int carried = PortalAdmission.TurnsCarried, yielded = PortalAdmission.GrantsYielded;
            PortalAdmission.Start(L73, "ghost");
            PortalAdmission.Reset();
            Must(k1 == AdmissionResult.Granted && g1 == AdmissionResult.Granted && knightYielded && g2 == AdmissionResult.Granted && gi == 0 &&
                 k2 != AdmissionResult.Granted && returned && k3 != AdmissionResult.Granted && ki3 == 1 && g3 == AdmissionResult.Granted && gi3 == 0 &&
                 carried == 1 && yielded == 1,
                () => "RC173z #1000009 replay: k1 " + k1 + ", g1 " + g1 + ", yielded " + knightYielded + ", g2 " + g2 + "/" + gi + ", k2 " + k2 + "/" + ki +
                      ", returned " + returned + ", k3 " + k3 + "/" + ki3 + ", g3 " + g3 + "/" + gi3 + ", carried " + carried + ", yields " + yielded);
            Check(true, "RC173z rule 1: the #1000009 replay - Ghost, given Knight's grant, is granted again at the staging point (was: second in line, gave it back, 35 hand-overs); Knight waits second, also after Ghost gave the grant back");
        }
        // 73.2 rule 2
        Check(PortalAdmissionPolicy.MaxGrantTransfers == 4 && PortalAdmissionPolicy.YieldsGrant(true, false, 1.27f, 0.75f, 3) &&
              !PortalAdmissionPolicy.YieldsGrant(true, false, 1.27f, 0.75f, 4) && !PortalAdmissionPolicy.YieldsGrant(true, false, 1.0f, 0.75f, 0) &&
              !PortalAdmissionPolicy.YieldsGrant(false, false, 3.0f, 0.5f, 0) && !PortalAdmissionPolicy.YieldsGrant(true, true, 3.0f, 0.5f, 0),
            "RC173z rule 2: after 4 hand-overs without a crossing the line gives no more grants up; below it the RC172c6 rule as before");
        {
            var holderPending = new List<PortalAdmissionPolicy.Occupant>
            {
                new PortalAdmissionPolicy.Occupant { BotId = "knight", Zone = PortalZone.Crossing, Order = 0, DistanceToStaging = 1.27f, Pending = true },
                new PortalAdmissionPolicy.Occupant { BotId = "ghost", Zone = PortalZone.Entry, Order = 1, DistanceToStaging = 0.75f },
            };
            AdmissionResult Ask(int transfers) => PortalAdmissionPolicy.Decide(new PortalAdmissionPolicy.Input
            {
                Class = EdgeClass.VaultClimb, Occupants = holderPending, RequesterId = "ghost", RequestCrossing = true, BlockingBodyMetres = float.PositiveInfinity, GrantTransfers = transfers
            }, out _);
            AdmissionResult a0 = Ask(0), a4 = Ask(4);
            Must(a0 == AdmissionResult.Granted && a4 == AdmissionResult.WaitForExitClear, () => "RC173z rule 2 Decide: 0 -> " + a0 + ", 4 -> " + a4);
            Check(true, "RC173z rule 2: the policy's own decision agrees - the closer bot is granted over a pending holder, not after 4 hand-overs (it waits for the holder's crossing)");
        }
        {
            string rc73 = Method(pa73, "internal static AdmissionResult RequestCrossing(int edgeId, string botId, EdgeClass edgeClass, bool followSpacing, float followAlongMetres, float blockingBodyMetres, float now, float distanceToStaging, out int queueIndex)");
            Check(rc73.Contains("PortalAdmissionPolicy.YieldsGrant(o.Pending, o.ByYield, o.Distance, h.Distance, transfers)") &&
                  rc73.Contains("h.TurnFrom = PortalAdmissionPolicy.TurnAfterYield(o.BotId, o.TurnFrom, h.BotId, out o.TurnFrom);") &&
                  rc73.IndexOf("NoteTransfer(edgeId);") > rc73.IndexOf("GrantsYielded++;") && rc73.Contains("FlipHolds++;") &&
                  Method(pa73, "internal static bool ReturnGrant(int edgeId, string botId)").Contains("NoteTransfer(edgeId);") &&
                  Method(pa73, "internal static void Start(int edgeId, string botId)").Contains("Transfers.Remove(edgeId);") &&
                  pa73.Contains("GrantTransfers = TransfersOf(edgeId)") && Method(pa73, "internal static void Reset()").Contains("Transfers.Clear();") &&
                  pa73.Contains("if (o.Zone == PortalZone.Crossing && YieldsGrant(o.Pending, o.ByYield, o.DistanceToStaging, myDistance, i.GrantTransfers)) continue;") &&
                  ah73.Contains("turnsCarried = PortalAdmission.TurnsCarried, flipHolds = PortalAdmission.FlipHolds, maxTransfers = PortalAdmission.MaxTransfers"),
                "RC173z rules 1 / 2: the yield carries the turn and counts a hand-over, a grant given back counts one, a crossing begun clears them; the policy and the line ask the same rule; rc173z summary");
        }
        // 73.3 rule 3
        Check(DoorLinkIndexPolicy.ScansScene(false) && !DoorLinkIndexPolicy.ScansScene(true) && DoorLinkIndexPolicy.Prunes(1) && !DoorLinkIndexPolicy.Prunes(0),
            "RC173z rule 3: the scene is scanned only for a raid without a list; destroyed links are dropped");
        {
            string all73 = Method(dl73, "private static List<NavMeshDoorLink> All()"), rs73 = Method(ch73, "internal static void RaidStarted(string mapId)");
            int au = rs73.IndexOf("RaidStartSplit.Mark(\"coreV2.audit\")"), bd = rs73.IndexOf("DoorLinkIndex.Build();"), dm = rs73.IndexOf("RaidStartSplit.Mark(\"coreV2.doors\")"),
                off = rs73.IndexOf("if (!Enabled) { phase = Phase.Off; return; }"), ag = rs73.IndexOf("AgentHost.ResetRaid();");
            Check(ag < au && au < bd && bd < dm && dm < off && rs73.Contains("if (Enabled)") &&
                  !all73.Contains("FindObjectsOfType") && all73.Contains("if (DoorLinkIndexPolicy.ScansScene(built)) { LazyScans++; Scan(); return links; }") &&
                  all73.Contains("if (DoorLinkIndexPolicy.Prunes(destroyed)) Pruned += links.RemoveAll(l => l == null);") &&
                  Method(dl73, "private static void Scan()").Contains("FindObjectsOfType<NavMeshDoorLink>()") &&
                  Method(dl73, "internal static void ResetRaid()").Contains("built = false;") &&
                  ah73.Contains("doorIndex = new { builtAtStart = DoorLinkIndex.BuiltAtStart, builds = DoorLinkIndex.Builds, lazyScans = DoorLinkIndex.LazyScans"),
                "RC173z rule 3: Core v2's raid start finds the door links (after the agents' reset, a RaidStartSplit part); the first Vault / door crossing only reads the list; rc173z.doorIndex");
        }
        Check(!rt61.Contains("TurnAfterYield") && !rt61.Contains("MaxGrantTransfers") && !rt61.Contains("GrantTransfers") && !rt61.Contains("DoorLinkIndexPolicy") &&
              !rt61.Contains("DoorLinkIndex.Build"),
            "RC173z: no RC173z rule lives in FollowerTraversalTestRuntime.cs");
    }
    // 74 RC173z1 (raid 20261121-174655). Rule 1: Core v2's own files are written on a worker thread in play (every 30 s
    // interval write of candidates 68 KB / outcomes took a 10 - 15 ms frame: 1034.9, 1065.0, 1145.1 ... 1320.4 s), on the
    // caller's thread when the raid ends; an older content never replaces a newer one. Rule 2: the first crossing result of
    // a class is marked first use and its parts are named (Rejoin #170: decide 17.2 ms); the JIT warm-up runs again before
    // any raid (RC173w had stopped it for the 77 ms that RC173z found was the door scan).
    {
        string ol74 = Read("CoreV2", "Host", "OutcomeLedgerStore.cs"), cs74 = Read("CoreV2", "Host", "CandidateStore.cs"), sw74 = Read("CoreV2", "Host", "StoreWriter.cs"),
               la74 = Read("CoreV2", "Knowledge", "LearningAudit.cs"), ch74 = Read("CoreV2", "Host", "CoreV2Host.cs"), ah74 = Read("CoreV2", "Agent", "AgentHost.cs"),
               pl74 = Read("BotTraversalPlugin.cs");
        // 74.1 rule 1: the policy
        Check(BotTraversal.CoreV2.Host.StoreWritePolicy.InBackground("interval", true) && BotTraversal.CoreV2.Host.StoreWritePolicy.InBackground("report", true) &&
              !BotTraversal.CoreV2.Host.StoreWritePolicy.InBackground("shutdown:raidStart", true) && !BotTraversal.CoreV2.Host.StoreWritePolicy.InBackground("shutdown:raidEnd", true) &&
              !BotTraversal.CoreV2.Host.StoreWritePolicy.InBackground("interval", false) && BotTraversal.CoreV2.Host.StoreWritePolicy.InBackground(null, true),
            "RC173z1 rule 1: in play a store file is written on the worker; when the raid ends (shutdown) or without a worker, on the caller's thread");
        Check(BotTraversal.CoreV2.Host.StoreWritePolicy.Stale(1, 1) && BotTraversal.CoreV2.Host.StoreWritePolicy.Stale(1, 2) && !BotTraversal.CoreV2.Host.StoreWritePolicy.Stale(3, 2) &&
              !BotTraversal.CoreV2.Host.StoreWritePolicy.Stale(1, 0),
            "RC173z1 rule 1: a queued write older than the file's last written content is dropped");
        // 74.2 rule 1: real files in a temporary folder
        {
            string dir74 = Path.Combine(Path.GetTempPath(), "bt-rc173z1-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir74);
            try
            {
                string f74 = Path.Combine(dir74, "bigmap.candidates.json");
                var results = new List<string>();
                BotTraversal.CoreV2.Host.StoreWriter.ResetRaid();
                BotTraversal.CoreV2.Host.StoreWriter.WorkerAvailable = true;
                BotTraversal.CoreV2.Host.StoreWriter.Write(f74, "a", "interval", (ok, err, ms, bg) => results.Add("a:" + ok + ":" + bg));
                BotTraversal.CoreV2.Host.StoreWriter.Write(f74, "b", "interval", (ok, err, ms, bg) => results.Add("b:" + ok + ":" + bg));
                bool idle1 = BotTraversal.CoreV2.Host.StoreWriter.WaitIdle(5000);
                BotTraversal.CoreV2.Host.StoreWriter.Drain();
                string c1 = File.ReadAllText(f74);
                Must(idle1 && c1 == "b" && results.Contains("b:True:True") && BotTraversal.CoreV2.Host.StoreWriter.Background == 2 && !File.Exists(f74 + ".tmp"),
                    () => "RC173z1 worker: idle " + idle1 + ", content " + c1 + ", results " + string.Join(",", results) + ", background " + BotTraversal.CoreV2.Host.StoreWriter.Background);
                Check(true, "RC173z1 rule 1: two interval writes of one file on the worker - the file holds the newer content, the result reaches the store on Drain (the main thread), no temporary file left");
                results.Clear();
                BotTraversal.CoreV2.Host.StoreWriter.Write(f74, "d", "interval", (ok, err, ms, bg) => results.Add("d:" + ok));
                BotTraversal.CoreV2.Host.StoreWriter.Write(f74, "e", "shutdown:raidEnd", (ok, err, ms, bg) => results.Add("e:" + ok + ":" + bg));
                string c2 = File.ReadAllText(f74);
                bool idle2 = BotTraversal.CoreV2.Host.StoreWriter.WaitIdle(5000);
                BotTraversal.CoreV2.Host.StoreWriter.Drain();
                string c3 = File.ReadAllText(f74);
                Must(c2 == "e" && idle2 && c3 == "e" && results.Contains("e:True:False"),
                    () => "RC173z1 raid end: right after " + c2 + ", after the worker " + c3 + ", results " + string.Join(",", results));
                Check(true, "RC173z1 rule 1: the raid-end write is on the caller's thread and whole when it returns; the queued older interval write never lands over it");
                string blocker = Path.Combine(dir74, "blocker");
                File.WriteAllText(blocker, "x");
                bool failedOk = true; string? failedErr = null;
                BotTraversal.CoreV2.Host.StoreWriter.Write(Path.Combine(blocker, "x.json"), "z", "interval", (ok, err, ms, bg) => { failedOk = ok; failedErr = err; });
                BotTraversal.CoreV2.Host.StoreWriter.WaitIdle(5000);
                BotTraversal.CoreV2.Host.StoreWriter.Drain();
                Must(!failedOk && failedErr != null && BotTraversal.CoreV2.Host.StoreWriter.Failed == 1,
                    () => "RC173z1 failure: ok " + failedOk + ", error " + failedErr + ", failed " + BotTraversal.CoreV2.Host.StoreWriter.Failed);
                Check(true, "RC173z1 rule 1: a write that fails reaches the store as failed (the store marks itself dirty and writes again at the next interval)");
            }
            finally
            {
                BotTraversal.CoreV2.Host.StoreWriter.ResetRaid();
                try { Directory.Delete(dir74, true); } catch { }
            }
        }
        // 74.3 rule 1: the stores use it
        {
            string olf = Method(ol74, "internal static void Flush(string why)"), csf = Method(cs74, "internal static void Flush(string why)"),
                   tick74 = Method(ch74, "internal static void Tick(List<BotOwner> followers, Player leader)"), rs74 = Method(ch74, "internal static void RaidStarted(string mapId)");
            Check(olf.Contains("StoreWriter.Write(PathFor(map), json, why,") && !olf.Contains("File.WriteAllText") && olf.Contains("l.Dirty = false;") && olf.Contains("if (ReferenceEquals(l, ledger)) l.Dirty = true;") &&
                  csf.Contains("StoreWriter.Write(PathFor(map), json, why,") && !csf.Contains("File.WriteAllText") && csf.Contains("b.Dirty = false;") && csf.Contains("if (ReferenceEquals(b, book)) b.Dirty = true;") &&
                  la74.Contains("Host.StoreWriter.Write(System.IO.Path.Combine(dir, map + Suffix), sb.ToString(), \"report\",") && !la74.Contains("File.WriteAllText") &&
                  tick74.IndexOf("StoreWriter.Drain();") >= 0 && tick74.IndexOf("StoreWriter.Drain();") < tick74.IndexOf("OutcomeLedgerStore.Tick(now);") &&
                  rs74.IndexOf("StoreWriter.ResetRaid();") > rs74.IndexOf("RaidStartSplit.Mark(\"coreV2.shutdown\")") &&
                  sw74.Contains("ThreadPool.QueueUserWorkItem") && sw74.Contains("File.Replace(tmp, job.Path, null);") &&
                  ah74.Contains("stores = global::BotTraversal.CoreV2.Host.StoreWriter.Summary()"),
                "RC173z1 rule 1: outcomes, candidates and the learning audit report go through StoreWriter (the content made on the main thread, a failed write marks the store dirty again); its results drained at Core v2's tick; rc173z1.stores");
        }
        // 74.4 rule 2
        {
            bool first = AgentHost.FirstResultOf(EdgeClass.Jump), again = AgentHost.FirstResultOf(EdgeClass.Jump), other = AgentHost.FirstResultOf(EdgeClass.Drop);
            Check(first && !again && other, "RC173z1 rule 2: the first crossing result of each class (for the game session) is first use");
            string cr74 = Method(ah74, "private void Crossed(string reason, float now)");
            int fr = cr74.IndexOf("if (AgentHost.FirstResultOf(edgeClass)) AgentScheduler.NoteFirstUse();"), tr = cr74.IndexOf("AgentScheduler.Section(\"transition\");"),
                api = cr74.IndexOf("ApiEnd(!partial);"), sa = cr74.IndexOf("AgentScheduler.Section(\"result.api\");"), ev = cr74.IndexOf("\"v2.agent.result\""),
                se = cr74.IndexOf("AgentScheduler.Section(\"result.event\");"), no = cr74.IndexOf("NoteOutcome(partial ? \"partial\" : \"crossed\");"),
                sl = cr74.IndexOf("AgentScheduler.Section(\"result.ledger\");");
            Check(fr >= 0 && fr < tr && tr < api && api < sa && sa < ev && ev < se && se < no && no < sl,
                "RC173z1 rule 2: Crossed marks the first result and names its parts (transition, result.api, result.event, result.ledger)");
            int jw = pl74.IndexOf("global::BotTraversal.CoreV2.Host.JitWarmup.Start();");
            int ls74 = jw >= 0 ? pl74.LastIndexOf('\n', jw) + 1 : 0;
            string jwLead = jw >= 0 ? pl74.Substring(ls74, jw - ls74) : "x";
            Check(jw >= 0 && jwLead.Trim().Length == 0 && jw < pl74.IndexOf("FollowerTraversalTestRuntime.Initialize();") &&
                  ah74.Contains("jit = global::BotTraversal.CoreV2.Host.JitWarmup.Summary()"),
                "RC173z1 rule 2: the JIT warm-up is started at plugin load (before any raid, in the background); rc173z1.jit");
        }
        Check(!rt61.Contains("StoreWriter") && !rt61.Contains("StoreWritePolicy") && !rt61.Contains("FirstResultOf") && !rt61.Contains("JitWarmup"),
            "RC173z1: no RC173z1 rule lives in FollowerTraversalTestRuntime.cs");
    }
    // 75 RC174 (roadmap: rescue and generalization v2). Zero-shot rescue for PIT followers and test bots: the obstacle in front
    // of a stuck body is measured (ObstacleProbe, EFT's own collision layers), the generalizer plans the native action its shape
    // calls for from a template library built from every map's learned edges (the legacy global.traversalprofiles.json read
    // only, as the prior: its weight halves every 20 new attempts), score = estimate x similarity x feasibility >= 0.6, and the
    // plan becomes a temporary edge the agent alone crosses; one native success makes only a candidate. Edge confidence
    // (Hypothesis / Candidate / Proven / Trusted / Quarantined / Disabled): a trusted link costs 15 % less. The NavMesh
    // fingerprint: when it changed (or F12 12 says so) every edge's ends are compared with the last raid's - kept, realigned and
    // downgraded until crossed again, or quarantined; no link is published with an end off the NavMesh.
    {
        string os75 = Read("CoreV2", "Knowledge", "ObstacleSignature.cs"), tl75 = Read("CoreV2", "Knowledge", "TemplateLibrary.cs"), gz75 = Read("CoreV2", "Knowledge", "Generalizer.cs"),
               ec75 = Read("CoreV2", "Knowledge", "EdgeConfidence.cs"), ks75 = Read("CoreV2", "Host", "KnowledgeStores.cs"), ar75 = Read("CoreV2", "Agent", "AgentRescue.cs"),
               rc75 = Read("CoreV2", "Agent", "AgentRecovery.cs"), ah75 = Read("CoreV2", "Agent", "AgentHost.cs"), at75 = Read("CoreV2", "Agent", "AgentTrail.cs"),
               ch75 = Read("CoreV2", "Host", "CoreV2Host.cs"), pp75 = Read("CoreV2", "Topology", "PrivateLinkPublisher.cs"), tg75 = Read("CoreV2", "Knowledge", "TraversalGraph.cs"),
               ev75 = Read("CoreV2", "Knowledge", "EdgeValidator.cs"), cb75 = Read("CoreV2", "Knowledge", "CandidateBook.cs"), pl75 = Read("BotTraversalPlugin.cs");
        V3 nan75 = new V3(float.NaN, float.NaN, float.NaN);
        // 75.1 the obstacle signature
        {
            var a = ObstacleSignature.Of(0.9f, 0.1f, 0f, float.NaN);
            Check(ObstacleSignature.Bin(0.55f, 0.2f) == 2 && ObstacleSignature.Bin(float.NaN, 0.2f) == int.MinValue && a.HeightBin == 4 && a.LandingBin == 0 && a.ThicknessBin == 0,
                "RC174 signature: an obstacle in bins (height 0.2 m, thickness 0.3 m, landing 0.3 m); not measured -> no bin");
            float same = ObstacleSignature.Similarity(in a, in a);
            var higher = ObstacleSignature.Of(1.5f, 0.1f, 0f, float.NaN);
            float far = ObstacleSignature.Similarity(in a, in higher);
            var noThickness = ObstacleSignature.Of(0.9f, float.NaN, 0f, float.NaN);
            float skip = ObstacleSignature.Similarity(in a, in noThickness);
            Check(Math.Abs(same - 1f) < Eps && Math.Abs(far - 0.5f) < Eps && Math.Abs(skip - 1f) < Eps,
                "RC174 signature: similarity 1 for the same shape, a 0.6 m higher top leaves only landing and thickness (0.5), a dimension not measured is left out");
            var v = new TraversalEdge { Class = EdgeClass.VaultClimb, Kind = EdgeKind.Vault, Entry = new V3(0, 0, 0), Exit = new V3(2, 0, 0),
                                        Vault = new VaultData { Height = 0.9f, Length = 0.1f, RawStart = new V3(0, 0, 0), RawEnd = new V3(2, 0.1f, 0), Strategy = "Vault" } };
            var dr = new TraversalEdge { Class = EdgeClass.Drop, Kind = EdgeKind.DropDown, Entry = new V3(0, 2, 0), Exit = new V3(1, 0, 0) };
            var sv = ObstacleSignature.OfEdge(v); var sd = ObstacleSignature.OfEdge(dr);
            Check(Math.Abs(sv.Height - 0.9f) < Eps && Math.Abs(sv.Thickness - 0.1f) < Eps && Math.Abs(sv.LandingDy - 0.1f) < Eps &&
                  sd.Height == 0f && Math.Abs(sd.LandingDy + 2f) < Eps && Math.Abs(sd.Thickness - 1f) < Eps,
                "RC174 signature of a learned edge: Vault / Climb from the native action's height and length, the landing from the raw ends; Walk / Drop / Jump no top, the span");
        }
        // 75.2 the template library and the legacy prior
        {
            Check(TemplateLibrary.StrategyOfLegacyKind("Climb") == "Climb" && TemplateLibrary.StrategyOfLegacyKind("Vault") == "Vault" && TemplateLibrary.StrategyOfLegacyKind("DropDown") == "Drop" &&
                  TemplateLibrary.StrategyOfLegacyKind("Jump") == "Jump" && TemplateLibrary.StrategyOfLegacyKind("WalkThrough") == "Walk" && TemplateLibrary.StrategyOfLegacyKind("PhysicalCorridor") == "Walk" &&
                  TemplateLibrary.StrategyOfLegacyKind("Crouch") == "Walk" && TemplateLibrary.StrategyOfLegacyKind("Swim") == null,
                "RC174 library: the legacy profile kinds onto this release's actions (Crouch a Walk passage)");
            var priors = TemplateLibrary.ParseLegacyProfiles("{\"SchemaVersion\":1,\"Actions\":[{\"Kind\":\"Vault\",\"Attempts\":794,\"Successes\":729,\"Failures\":65,\"RecoveryTeleports\":23}," +
                "{\"Kind\":\"WalkThrough\",\"Attempts\":10,\"Successes\":8,\"RecoveryTeleports\":1},{\"Kind\":\"PhysicalCorridor\",\"Attempts\":5,\"Successes\":5,\"RecoveryTeleports\":0},{\"Kind\":\"Crouch\",\"Attempts\":0,\"Successes\":0}]}");
            Check(priors["Vault"].Attempts == 794 && priors["Vault"].Successes == 706 && priors["Walk"].Attempts == 15 && priors["Walk"].Successes == 12 && !priors.ContainsKey("Climb"),
                "RC174 library: the legacy follower's totals are the prior - its recovery teleports are no native successes; WalkThrough, PhysicalCorridor and Crouch summed as Walk");
            LegacyPrior pv = priors["Vault"];
            float e0 = TemplateLibrary.Estimate(0, 0, pv), e20 = TemplateLibrary.Estimate(20, 20, pv), f20 = TemplateLibrary.Estimate(20, 0, pv), n0 = TemplateLibrary.Estimate(0, 0, default(LegacyPrior));
            float r = 706f / 794f;
            Check(Math.Abs(e0 - (r * 20f + 1f) / 22f) < Eps && Math.Abs(e20 - (20f + r * 10f + 1f) / 32f) < Eps && Math.Abs(f20 - (r * 10f + 1f) / 32f) < Eps && Math.Abs(n0 - 0.5f) < Eps,
                "RC174 library: estimate (s + 1) / (n + 2) with the prior counted as 20 attempts at its rate, its weight halved after 20 new attempts (architecture 8.3)");
            Check(TemplateLibrary.Estimate(40, 0, pv) < TemplateLibrary.Estimate(20, 0, pv) && TemplateLibrary.Estimate(-3, 9, pv) == TemplateLibrary.Estimate(0, 0, pv),
                "RC174 library: failures of the template itself outweigh the prior as they come; nonsense counts are clamped");
            var edges = new List<TraversalEdge>
            {
                new TraversalEdge { Class = EdgeClass.VaultClimb, Kind = EdgeKind.Vault, Entry = new V3(0, 0, 0), Exit = new V3(2, 0, 0), NativeSuccesses = 5, Failures = 1, LearnedDuration = 0.7f,
                    Vault = new VaultData { Height = 0.85f, Length = 0.1f, RawStart = new V3(0, 0, 0), RawEnd = new V3(2, 0, 0), Strategy = "Vault", DemonstratedSpeed = 1.25f, BehindRatio = -1f } },
                new TraversalEdge { Class = EdgeClass.VaultClimb, Kind = EdgeKind.Vault, Entry = new V3(5, 0, 0), Exit = new V3(7, 0, 0), NativeSuccesses = 3, LearnedDuration = 0.9f,
                    HasV2 = true, V2 = new V2Outcomes { Attempts = 4, Crossed = 2, Partial = 1, Failed = 1 },
                    Vault = new VaultData { Height = 0.95f, Length = 0.2f, RawStart = new V3(5, 0, 0), RawEnd = new V3(7, 0, 0), Strategy = "Vault", DemonstratedSpeed = 1.15f, BehindRatio = -1f } },
                new TraversalEdge { Class = EdgeClass.VaultClimb, Kind = EdgeKind.Vault, Entry = new V3(9, 0, 0), Exit = new V3(11, 0, 0), NativeSuccesses = 50, Quarantine = "neverSucceeded",
                    Vault = new VaultData { Height = 0.9f, Length = 0.1f, RawStart = new V3(9, 0, 0), RawEnd = new V3(11, 0, 0), Strategy = "Vault" } },
                new TraversalEdge { Class = EdgeClass.VaultClimb, Kind = EdgeKind.Climb, Entry = new V3(0, 0, 5), Exit = new V3(0.5f, 1.1f, 5), NativeSuccesses = 4, Disabled = true,
                    Vault = new VaultData { Height = 1.1f, Length = 0.4f, RawStart = new V3(0, 0, 5), RawEnd = new V3(0.5f, 1.1f, 5), Strategy = "Climb" } },
                new TraversalEdge { Class = EdgeClass.Drop, Kind = EdgeKind.DropDown, Entry = new V3(0, 2, 9), Exit = new V3(1, 0, 9), NativeSuccesses = 7, CoreV2Proofs = 2 }
            };
            List<TemplateGroup> map1 = TemplateLibrary.Build(edges);
            TemplateGroup vg = map1.FirstOrDefault(g => g.Key == "Vault/h4/l0"), dg = map1.FirstOrDefault(g => g.Strategy == "Drop");
            Check(map1.Count == 2 && vg != null && vg.Edges == 2 && vg.Successes == 5 + 3 + 2 && vg.Attempts == 6 + 3 + 4 && vg.Assisted == 1 &&
                  Math.Abs(vg.Height - 0.9f) < Eps && Math.Abs(vg.Length - 0.15f) < Eps && Math.Abs(vg.DemonstratedSpeed - 1.2f) < Eps && Math.Abs(vg.Duration - 0.8f) < Eps &&
                  dg != null && dg.Successes == 9 && dg.Key == "Drop/h0/l-7",
                "RC174 library: one template per action and shape (height and landing bins), native successes only (a partial crossing an attempt), parameter medians; quarantined and disabled records left out");
            var map2 = new List<TemplateGroup> { new TemplateGroup { Key = "Vault/h4/l0", Strategy = "Vault", Class = EdgeClass.VaultClimb, HeightBin = 4, LandingBin = 0, Edges = 6, Attempts = 20, Successes = 19, Height = 0.82f, Length = 0.1f } };
            List<TemplateGroup> merged = TemplateLibrary.Merge(new[] { map1, map2 });
            TemplateGroup mg = merged.First(g => g.Key == "Vault/h4/l0");
            Check(merged.Count == 2 && mg.Edges == 8 && mg.Attempts == 33 && mg.Successes == 29 && Math.Abs(mg.Height - (0.9f * 2 + 0.82f * 6) / 8f) < Eps,
                "RC174 library: every map's templates of one shape summed, their parameters weighted by edges");
            var file = new Dictionary<string, List<TemplateGroup>> { ["bigmap"] = map1, ["Interchange"] = map2 };
            var back = TemplateLibrary.ParseFile(TemplateLibrary.ToJson(file, "V2-test"));
            TemplateGroup bg = back["bigmap"].First(g => g.Key == "Vault/h4/l0");
            Check(back.Count == 2 && back["bigmap"].Count == 2 && bg.Successes == vg.Successes && bg.Attempts == vg.Attempts && Math.Abs(bg.Height - vg.Height) < Eps && bg.Class == EdgeClass.VaultClimb &&
                  TemplateLibrary.ParseFile("{\"Maps\":{}}").Count == 0 && TemplateLibrary.ParseFile("").Count == 0,
                "RC174 library: global.templates.v2.json written and read back per map (a raid replaces its map's entry)");
        }
        // 75.3 the generalizer
        ObstacleMeasure Obs75(bool hit, float face, float height, float thickness, float landingDy, float headroom, float behind, bool landOn, bool topOn) => new ObstacleMeasure
        {
            Hit = hit, FaceDistance = face, Height = height, Thickness = thickness, LandingDy = landingDy, Headroom = headroom, RoomBehind = behind,
            LandingOnNavMesh = landOn, TopOnNavMesh = topOn, Body = new V3(10, 0, 10), Axis = new V3(1, 0, 0),
            FacePoint = new V3(11, 0, 10), TopPoint = new V3(11.05f, height, 10), Landing = new V3(12.2f, landingDy, 10), Collider = "Fence_Metal_01"
        };
        var lib75 = new List<TemplateGroup>
        {
            new TemplateGroup { Key = "Vault/h4/l0", Strategy = "Vault", Class = EdgeClass.VaultClimb, HeightBin = 4, LandingBin = 0, Edges = 12, Attempts = 40, Successes = 38,
                                Height = 0.9f, Thickness = 0.1f, LandingDy = 0f, Length = 0.1f, BehindRatio = -1f, ForwardVelocity = 1.4f, DemonstratedSpeed = 1.25f, Duration = 0.7f },
            new TemplateGroup { Key = "Climb/h5/l3", Strategy = "Climb", Class = EdgeClass.VaultClimb, HeightBin = 5, LandingBin = 3, Edges = 9, Attempts = 30, Successes = 29,
                                Height = 1.05f, Thickness = 0.5f, LandingDy = 1.0f, Length = 0.5f, DemonstratedSpeed = 1.1f, Duration = 1.2f },
            new TemplateGroup { Key = "Walk/h0/l0", Strategy = "Walk", Class = EdgeClass.Walk, Edges = 50, Attempts = 300, Successes = 296, Height = 0f, Thickness = 4f, LandingDy = 0.1f }
        };
        var pri75 = new Dictionary<string, LegacyPrior> { ["Vault"] = new LegacyPrior { Attempts = 794, Successes = 706 }, ["Climb"] = new LegacyPrior { Attempts = 864, Successes = 804 } };
        {
            string why;
            var vault = Obs75(true, 0.8f, 0.9f, 0.15f, 0f, 2.5f, 1.5f, true, false);
            var climb = Obs75(true, 0.6f, 1.0f, 0.6f, 0.95f, 2.5f, 1.5f, false, true);
            var step = Obs75(true, 0.5f, 0.3f, 0.5f, 0.1f, 2.5f, 1.5f, true, true);
            var high = Obs75(true, 0.5f, 1.8f, 0.3f, 0f, 2.5f, 1.5f, true, false);
            var open = Obs75(false, float.NaN, 0f, float.NaN, 0.2f, 2.5f, 1.5f, true, false);
            var cliff = Obs75(false, float.NaN, 0f, float.NaN, -1.5f, 2.5f, 1.5f, false, false);
            // RC174a migration: no face is no rescue - level ground ahead was a Walk plan, a far landing "noFaceLandingTooFar"
            // (was: Generalizer.StrategyFor(in open, out _) == "Walk" && ... why == "noFaceLandingTooFar"; raid 20261121-201741: 13 such plans for Vault links)
            Check(Generalizer.StrategyFor(in vault, out _) == "Vault" && Generalizer.StrategyFor(in climb, out _) == "Climb" && Generalizer.StrategyFor(in step, out _) == "Walk" &&
                  Generalizer.StrategyFor(in high, out why) == null && why == "tooHigh" && Generalizer.StrategyFor(in open, out why) == null && why == "noObstacle" &&
                  Generalizer.StrategyFor(in cliff, out why) == null && why == "noObstacle",
                "RC174 generalizer: the action from the shape - a step walked, a top up to 1.5 m vaulted or (landing near the top) climbed, higher refused; no face: no rescue (RC174a)");
            Check(Generalizer.Feasibility(in vault, "Vault", out _) == 1f &&
                  Generalizer.Feasibility(Obs75(true, 0.8f, 0.9f, 0.15f, 0f, 0.5f, 1.5f, true, false), "Vault", out why) == 0f && why == "headroomLow" &&
                  Generalizer.Feasibility(Obs75(true, 0.8f, 0.9f, 0.15f, 0f, 2.5f, 0.3f, true, false), "Vault", out why) == 0f && why == "noRoomBehind" &&
                  Generalizer.Feasibility(Obs75(true, 0.8f, 0.9f, 0.15f, 0f, 2.5f, 1.5f, false, false), "Vault", out why) == 0f && why == "landingOffNavMesh" &&
                  // RC174a migration: the face limit is the probe's reach from the edge's entry, 4 m (was: a face at 1.8 m out of reach, limit 1.5 m from the body)
                  Generalizer.Feasibility(Obs75(true, 1.8f, 0.9f, 0.15f, 0f, 2.5f, 1.5f, true, false), "Vault", out _) == 1f &&
                  Generalizer.Feasibility(Obs75(true, 4.2f, 0.9f, 0.15f, 0f, 2.5f, 1.5f, true, false), "Vault", out why) == 0f && why == "faceOutOfReach" &&
                  Generalizer.Feasibility(Obs75(true, 0.6f, 1.0f, 0.6f, 0.95f, 1.2f, 1.5f, false, true), "Climb", out why) == 0f && why == "headroomLow" &&
                  Generalizer.Feasibility(in climb, "Climb", out _) == 1f,
                "RC174 generalizer: feasibility 0 / 1 - a landing (or a Climb's top) on the NavMesh, headroom 0.9 m for a Vault and 1.5 m for a Climb, 0.6 m to run in, the face within the probe's reach (RC174a: 4 m from the entry)");
            RescuePlan pv = Generalizer.Plan(in vault, lib75, pri75), pc = Generalizer.Plan(in climb, lib75, pri75), ph = Generalizer.Plan(in high, lib75, pri75);
            RescuePlan pn = Generalizer.Plan(in vault, new List<TemplateGroup>(), pri75);
            var weak = new List<TemplateGroup> { new TemplateGroup { Key = "Vault/h4/l0", Strategy = "Vault", Class = EdgeClass.VaultClimb, Edges = 3, Attempts = 30, Successes = 6, Height = 0.9f, Thickness = 0.1f, LandingDy = 0f } };
            RescuePlan pw = Generalizer.Plan(in vault, weak, pri75);
            RescuePlan pf = Generalizer.Plan(Obs75(true, 0.8f, 0.9f, 0.15f, 0f, 0.5f, 1.5f, true, false), lib75, pri75);
            Must(pv.Ok && pv.TemplateKey == "Vault/h4/l0" && pv.Score >= Generalizer.MinScore && Math.Abs(pv.Score - pv.Estimate * pv.Similarity * pv.Feasibility) < Eps && pv.Similarity > 0.95f,
                () => "RC174 vault plan " + pv.Ok + " " + pv.Refused + " " + pv.Score + " " + pv.Similarity + " " + pv.Estimate);
            Check(pc.Ok && pc.TemplateKey == "Climb/h5/l3" && pc.Class == EdgeClass.VaultClimb &&
                  !ph.Ok && ph.Refused == "tooHigh" && !pn.Ok && pn.Refused == "noTemplate" && pn.Score < Generalizer.MinScore &&
                  !pw.Ok && pw.Refused == "scoreLow" && !pf.Ok && pf.Refused == "headroomLow" && pf.Score == 0f,
                "RC174 generalizer: score = estimate x similarity x feasibility; a plan at 0.6 or more (the best template of the action), refused without a template (the prior alone stays under 0.6), for a template that mostly failed, where the body cannot do it");
            Check(Generalizer.MinScore == FailureLadder.RescueMinSuccessEstimate,
                "RC174 generalizer: its minimum is the ladder's ZeroShotRescue minimum (0.6)");
            // the rescue edge
            TraversalEdge rv = RescueEdges.Build(in vault, in pv, RescueEdges.IdBase + 1, out string rr);
            TraversalEdge rcl = RescueEdges.Build(in climb, in pc, RescueEdges.IdBase + 2, out _);
            RescuePlan pwk = Generalizer.Plan(in step, lib75, pri75);
            TraversalEdge rw = RescueEdges.Build(in step, in pwk, RescueEdges.IdBase + 3, out _);
            TraversalEdge rn = RescueEdges.Build(in high, in ph, RescueEdges.IdBase + 4, out string rnWhy);
            Must(rv != null && rr == null, () => "RC174 rescue edge: " + rr);
            Check(rv.Class == EdgeClass.VaultClimb && rv.Kind == EdgeKind.Vault && rv.FromRescue && rv.Chain == "rescue" && Math.Abs(rv.Entry.X - 10.5f) < Eps && rv.Entry.Y == 0f &&
                  Math.Abs(rv.Exit.X - 12.2f) < Eps && rv.Vault != null && Math.Abs(rv.Vault.Height - 0.9f) < Eps && Math.Abs(rv.Vault.Length - 0.1f) < Eps &&
                  Math.Abs(rv.Vault.DemonstratedSpeed - 1.25f) < Eps && Math.Abs(rv.LearnedDuration - 0.7f) < Eps && rv.ObstacleName == "Fence_Metal_01" &&
                  TrailEdges.IsTrail(rv.Id) && !TrailEdges.IsLane(rv.Id) && RescueEdges.IsRescue(rv.Id) && !RescueEdges.IsRescue(TrailEdges.IdOf(5)) && TrailEdges.Eligibility(rv) == null,
                "RC174 rescue edge: 0.5 m before the face to the measured landing, the native Vault parameters from the obstacle and the template's medians; a temporary edge (never published)");
            Check(rcl != null && rcl.Kind == EdgeKind.Climb && rcl.Vault.Strategy == "Climb" && Math.Abs(rcl.Exit.X - (11.05f + 0.3f)) < Eps && Math.Abs(rcl.Exit.Y - 1.0f) < Eps &&
                  rw != null && rw.Class == EdgeClass.Walk && rw.Lane != null && rw.Lane.Count >= 2 && rn == null && rnWhy == "tooHigh",
                "RC174 rescue edge: a Climb ends on the top, a step is a Walk lane; no edge without a plan");
            // one success makes only a candidate
            Dictionary<string, object> rec = RescueEdges.Record(rv);
            ImportResult ir = LegacyLearningImporter.ImportRoot(new Dictionary<string, object> { ["Links"] = new List<object> { rec } });
            TraversalEdge back = ir.Edges.Count == 1 ? ir.Edges[0] : null;
            Check(back != null && back.Kind == EdgeKind.Vault && back.Vault != null && Math.Abs(back.Vault.Height - 0.9f) < Eps && !back.PlayerValidated && back.ObstacleName == "Fence_Metal_01" &&
                  LearningHygiene.Quarantine(back.Class, back.Entry, back.Exit, back.Approach, back.PlayerValidated, back.ObstacleName, false, default(SkillEvidence), false, default(V2Outcomes)) == null,
                "RC174 rescue record: the legacy nativeproven.json form the importer reads back, the probed obstacle named (not quarantined as an undemonstrated vault)");
            var book = new CandidateBook { Map = "test" };
            string n1 = book.Note(rec, rv.Class, rv.Entry, rv.Exit, "crossed", "R174");
            var imported = new List<TraversalEdge>();
            book.Merge(imported);
            TraversalEdge c1 = imported.FirstOrDefault();
            string g1 = c1 != null ? PublishPolicy.Eligibility(c1) : "none";
            string n2 = book.Note(rec, rv.Class, rv.Entry, rv.Exit, "crossed", "R174");
            var imported2 = new List<TraversalEdge>();
            book.Merge(imported2);
            TraversalEdge c2 = imported2.FirstOrDefault();
            Must(n1 == "created:placeKey" && c1 != null && c1.FromRescue && c1.CoreV2Proofs == 1 && g1 == "tooFewNativeSuccesses" && n2 == "counted" && c2 != null && PublishPolicy.Eligibility(c2) == null,
                () => "RC174 candidate: " + n1 + " " + c1?.FromRescue + " " + c1?.CoreV2Proofs + " " + g1 + " " + n2 + " " + (c2 != null ? PublishPolicy.Eligibility(c2) : "none"));
            Check(true, "RC174 rescue: one native success is a candidate in Core v2's learning store (CoreV2Rescue), published only after the class's crossings");
            var wrec = RescueEdges.Record(rw);
            var wbook = new CandidateBook { Map = "test" };
            wbook.Note(wrec, rw.Class, rw.Entry, rw.Exit, "crossed", "R174");
            var wimp = new List<TraversalEdge>();
            wbook.Merge(wimp);
            Check(wimp.Count == 1 && wimp[0].FromRescue && PublishPolicy.Proofs(wimp[0]) == 1 && PublishPolicy.Eligibility(wimp[0]) == "rescueCandidate" &&
                  EdgeConfidencePolicy.RescueMinProofs(EdgeClass.Walk) == 2 && EdgeConfidencePolicy.RescueMinProofs(EdgeClass.Jump) == 3,
                "RC174 rescue: a Walk rescue too needs two crossings (one success makes only a candidate edge, roadmap RC174)");
            // the ladder takes the rescue
            var li = new FailureLadder.Input
            {
                Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.ExecuteStalled, Side = BodySide.EntrySide, At = 0f },
                Now = 0f, FinalDeadline = 8f, IsFollower = true, RescueAllowed = true, HasRescueCandidate = pv.Ok, RescueSuccessEstimate = pv.Score,
                EdgeClass = EdgeClass.VaultClimb, PathExistsWithoutEdge = true, EntryStillValid = true
            };
            var d1 = FailureLadder.Next(in li);
            li.Previous = RecoveryStep.ZeroShotRescue; li.PreviousSucceeded = false; li.HasRescueCandidate = false;
            var d2 = FailureLadder.Next(in li);
            var ln = new FailureLadder.Input { Failure = new FailureReport { Class = FailureClass.NoAttempt, Cause = FailureCause.ApproachStalled, At = 0f }, FinalDeadline = 8f,
                                               IsFollower = true, RescueAllowed = true, HasRescueCandidate = true, RescueSuccessEstimate = 0.8f, AlreadyRestaged = true, AlreadyRetried = true, EdgeClass = EdgeClass.Walk };
            var d3 = FailureLadder.Next(in ln);
            Check(d1.Step == RecoveryStep.ZeroShotRescue && d2.Step == RecoveryStep.ReturnAndRouteAround && d3.Step == RecoveryStep.RescueSearch,
                "RC174 ladder: an attempted Vault failure with a plan takes ZeroShotRescue (then return and route around); a stalled approach the RescueSearch");
        }
        // 75.4 confidence
        {
            TraversalEdge Ed75(int natives, int failures) => new TraversalEdge { Class = EdgeClass.VaultClimb, Kind = EdgeKind.Vault, NativeSuccesses = natives, Failures = failures,
                Entry = new V3(0, 0, 0), Exit = new V3(2, 0, 0), Vault = new VaultData { Height = 0.9f, Length = 0.1f, Strategy = "Vault" } };
            var hyp = Ed75(0, 0); var cand = Ed75(1, 0); var prov = Ed75(2, 0); var trus = Ed75(6, 0); var flaky = Ed75(6, 1);
            var dis = Ed75(9, 0); dis.Disabled = true; var quar = Ed75(9, 0); quar.Quarantine = "approachReversed";
            Check(EdgeConfidencePolicy.Of(hyp) == EdgeConfidence.Hypothesis && EdgeConfidencePolicy.Of(cand) == EdgeConfidence.Candidate && EdgeConfidencePolicy.Of(prov) == EdgeConfidence.Proven &&
                  EdgeConfidencePolicy.Of(trus) == EdgeConfidence.Trusted && EdgeConfidencePolicy.Of(flaky) == EdgeConfidence.Proven &&
                  EdgeConfidencePolicy.Of(dis) == EdgeConfidence.Disabled && EdgeConfidencePolicy.Of(quar) == EdgeConfidence.Quarantined,
                "RC174 confidence: hypothesis (never crossed), candidate (under the publish minimum), proven, trusted (5+ proofs, at most 1 in 10 failed), quarantined, disabled");
            Check(EdgeConfidencePolicy.CostFactor(EdgeConfidence.Trusted) == 0.85f && EdgeConfidencePolicy.CostFactor(EdgeConfidence.Proven) == 1f && EdgeConfidencePolicy.CostFactor(EdgeConfidence.Candidate) == 1f,
                "RC174 confidence: a trusted link costs 15 % less, the others as before");
            var down = Ed75(4, 0); down.ReproofBaseline = 4;
            string gd = PublishPolicy.Eligibility(down); EdgeConfidence cd = EdgeConfidencePolicy.Of(down);
            down.CoreV2Proofs = 2;
            Check(gd == "navMeshReproof" && cd == EdgeConfidence.Candidate && PublishPolicy.Eligibility(down) == null && EdgeConfidencePolicy.Of(down) == EdgeConfidence.Trusted,
                "RC174 confidence: an edge downgraded by a NavMesh change is a candidate until it crossed natively the class's minimum again");
        }
        // 75.5 the NavMesh fingerprint and the change rules
        {
            NavMeshFingerprint Fp75(Action<List<(float, float, float)>> change)
            {
                var v = new List<(float, float, float)>();
                for (int i = 0; i < 500; i++) v.Add((i * 0.37f % 50f, i % 7 * 0.5f, i * 0.91f % 80f));
                change?.Invoke(v);
                var b = new NavMeshFingerprint.Builder();
                foreach (var p in v) b.Add(p.Item1, p.Item2, p.Item3);
                return b.Finish(v.Count * 3);
            }
            NavMeshFingerprint f0 = Fp75(null), f1 = Fp75(null), fMoved = Fp75(v => v[97] = (v[97].Item1 + 0.3f, v[97].Item2, v[97].Item3)), fMore = Fp75(v => v.Add((1f, 1f, 1f)));
            Check(f0.Known && f0.SameAs(in f1) && !f0.SameAs(in fMoved) && !f0.SameAs(in fMore) && !default(NavMeshFingerprint).Known,
                "RC174 fingerprint: the same NavMesh the same; a sampled vertex moved or a vertex more - changed");
            Check(NavMeshChangePolicy.Decide(0.1f) == NavMeshEdgeDecision.Keep && NavMeshChangePolicy.Decide(0.3f) == NavMeshEdgeDecision.Realign &&
                  NavMeshChangePolicy.Decide(0.8f) == NavMeshEdgeDecision.Quarantine && NavMeshChangePolicy.Decide(float.NaN) == NavMeshEdgeDecision.Keep &&
                  Math.Abs(NavMeshChangePolicy.EdgeShift(new V3(0, 0, 0), new V3(5, 0, 0), new V3(0.1f, 0, 0), new V3(5.4f, 0, 0)) - 0.4f) < Eps &&
                  float.IsNaN(NavMeshChangePolicy.EdgeShift(nan75, nan75, new V3(0, 0, 0), new V3(1, 0, 0))),
                "RC174 NavMesh change: an end moved up to 0.15 m kept, up to 0.5 m realigned and downgraded, further quarantined; the larger end decides; a new edge has nothing to compare");
            Check(NavMeshChangePolicy.Reproven(6, 4, EdgeClass.VaultClimb) && !NavMeshChangePolicy.Reproven(5, 4, EdgeClass.VaultClimb) && NavMeshChangePolicy.Reproven(0, -1, EdgeClass.Jump) &&
                  !NavMeshChangePolicy.Reproven(5, 3, EdgeClass.Jump),
                "RC174 NavMesh change: a downgraded edge is back after the class's minimum of new native crossings");
            var wb = new NavMeshWatchBook { Map = "bigmap", Fingerprint = f0 };
            wb.Ends["k1"] = new[] { new V3(1.25f, 2.5f, -3.125f), new V3(4, 5, 6) };
            wb.Downgraded["k2"] = 7;
            var wb2 = NavMeshWatchBook.Parse(wb.ToJson("V2-test"), "bigmap");
            Check(wb2.Fingerprint.SameAs(in f0) && wb2.Ends.Count == 1 && Math.Abs(wb2.Ends["k1"][0].Z + 3.125f) < Eps && wb2.Ends["k1"][1].Y == 5f && wb2.Downgraded["k2"] == 7 &&
                  !NavMeshWatchBook.Parse("", "x").Fingerprint.Known,
                "RC174 NavMesh watch file: the fingerprint, each edge's ends and the downgraded edges written and read back");
        }
        // 75.6 wiring pins
        {
            string pre75 = Method(rc75, "private FailureLadder.Input Preconditions(FailureReport report, float now)"), apply75 = Method(rc75, "private void ApplyStep(float now)");
            Check(pre75.Contains("pre.RescueAllowed = pre.IsFollower || pre.MayTeleport;") && pre75.Contains("RescuePreconditions(ref pre, report, body);") &&
                  pre75.IndexOf("pre.RescueAllowed =") < pre75.IndexOf("RescuePreconditions(") && !pre75.Contains("pre.HasRescueCandidate = false;") &&
                  apply75.Contains("case RecoveryStep.ZeroShotRescue:") && apply75.Contains("case RecoveryStep.RescueSearch:") && apply75.Contains("StartRescue(now, out string why)") && !apply75.Contains("notImplemented"),
                "RC174 wiring: the ladder's rescue preconditions are measured (followers and test bots only) and its ZeroShotRescue / RescueSearch steps run");
            string rp75 = Method(ar75, "private void RescuePreconditions(ref FailureLadder.Input pre, FailureReport report, Vector3 body)"), sr75 = Method(ar75, "private bool StartRescue(float now, out string why)");
            // RC174a migration: measured from the failed edge's entry (was: rp75.Contains("ObstacleProbe.Measure(body, way)"))
            Check(rp75.Contains("if (!pre.RescueAllowed || FinishOnly || Rescuing || edge == null) return;") && rp75.Contains("ObstacleProbe.Measure(staging, way, reach)") && !rp75.Contains("ObstacleProbe.Measure(body, way)") &&
                  rp75.Contains("Generalizer.Plan(in rescueMeasure, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors)") &&
                  rp75.Contains("rescueProbedFor == report.At") && rp75.Contains("pre.RescueSuccessEstimate = rescuePlan.Ok ? rescuePlan.Score : 0f;") &&
                  sr75.Contains("RescueEdges.Build(in rescueMeasure, in rescuePlan,") && sr75.Contains("EdgeValidator.PrepareTrail(e, null,") && sr75.Contains("SwitchToAlternate(e, \"zeroShot:\" + ticket.Step, now)") &&
                  sr75.Contains("rescuePlan.Ok = false;") && ar75.Contains("LayersMaskController.HighPolyWithTerrainMask") && ar75.Contains("QueryTriggerInteraction.Ignore"),
                "RC174 wiring: one probe and plan per failure, never for a failing rescue; the plan's edge is prepared like a trail edge and taken over SwitchToAlternate; EFT's own collision layers");
            string no75 = Method(ah75, "private void NoteOutcome(string outcome)");
            int fo = no75.IndexOf("if (forcedEpisode)"), re = no75.IndexOf("if (RescueEdges.IsRescue(edge.Id)) { NoteRescueCandidate(outcome); return; }"), tr = no75.IndexOf("if (TrailEdges.IsTrail(edge.Id))");
            Check(no75.IndexOf("RescueResult(outcome, Time.time);") >= 0 && no75.IndexOf("RescueResult(outcome, Time.time);") < no75.IndexOf("if (edge == null || executeStartedAt < 0f) return;") && fo >= 0 && fo < re && re < tr &&
                  ar75.Contains("global::BotTraversal.CoreV2.Host.CandidateStore.Note(Bot, RescueEdges.Record(edge), edge, outcome);"),
                "RC174 wiring: a rescue's result counted once; its crossing noted in the learning store under its own record (never a test-forced episode), before the trail rule");
            // RC175a migration: a leg chain's link is the live one while its leg is crossed (was: "PrivateLinkPublisher.TryGetEdge(EdgeId, out _);")
            Check(at75.Contains("private bool EdgeLive() => Planned ? TrailHost.StillWanted(Bot, EdgeId) : Rescuing || PrivateLinkPublisher.TryGetEdge(RouteEdgeId, out _);") &&
                  Method(ah75, "private bool StillOnPath(out bool pastStaging)").Contains("if (Rescuing) return true;") && Method(ah75, "private bool RouteLeftLink()").Contains("if (Rescuing) return false;") &&
                  Method(ah75, "private void ClearCrossing()").Contains("ClearRescue();") && Method(rc75, "private bool SwitchToAlternate(TraversalEdge alt, string reason, float now)").Contains("if (Rescuing) RescueResult(\"failed\", now);") &&
                  Method(rc75, "private void FinishTicket(string outcome, float now)").Contains("RescueTicketEnded(outcome);") && apply75.IndexOf("RescueTeleportCheck();") >= 0 && apply75.IndexOf("RescueTeleportCheck();") < apply75.IndexOf("TeleportToNearerEnd(out Vector3 to)"),
                "RC174 wiring: the rescue's edge is the agent's own (live, on no path, kept by a route change); a teleport after a rescue is counted");
            string rs75 = Method(ch75, "internal static void RaidStarted(string mapId)"), tk75 = Method(ch75, "internal static void Tick(List<BotOwner> followers, Player leader)");
            Check(rs75.IndexOf("ApplyHygiene(mapId);") < rs75.IndexOf("TemplateStore.Build(mapId, edges);") && rs75.IndexOf("TemplateStore.Build(mapId, edges);") < rs75.IndexOf("NavMeshWatch.Begin(mapId, edges);") &&
                  rs75.Contains("RaidStartSplit.Mark(\"coreV2.templates\")") && rs75.Contains("RaidStartSplit.Mark(\"coreV2.navmesh\")") &&
                  tk75.Contains("EdgeValidator.Validate(edges[cursor]); NavMeshWatch.Check(edges[cursor]); cursor++;") &&
                  tk75.IndexOf("NavMeshWatch.Finish();") >= 0 && tk75.IndexOf("NavMeshWatch.Finish();") < tk75.IndexOf("Deduplicate();") &&
                  Method(ch75, "private static void PublishSome()").Contains("NavMeshWatch.Published(edges);"),
                "RC174 wiring: the template library after the hygiene, the NavMesh watch before validation, each edge checked after it is validated, the file once validation ends, the published links counted");
            string vd75 = Method(ev75, "internal static void Validate(TraversalEdge e)");
            Check(vd75.IndexOf("e.EntrySnap = e.ExitSnap = new V3(float.NaN, float.NaN, float.NaN);") < vd75.IndexOf("PublishPolicy.Eligibility(e)") &&
                  vd75.IndexOf("e.EntrySnap = new V3(entryHit.position.x") > vd75.IndexOf("\"exitOffNavMesh\"") &&
                  Method(tg75, "internal static string Eligibility(TraversalEdge e)").IndexOf("EdgeConfidencePolicy.PublishGate(e)") > Method(tg75, "internal static string Eligibility(TraversalEdge e)").IndexOf("e.Quarantine != null") &&
                  pp75.Contains("costMetres *= EdgeConfidencePolicy.CostFactor(EdgeConfidencePolicy.Of(e));") && cb75.Contains("e.FromRescue = MiniJson.Bool(c.Link, \"CoreV2Rescue\");"),
                "RC174 wiring: the validator keeps where both ends stood on the NavMesh (only after both were found), the publish gate's confidence part, the trusted cost, a rescue record read back");
            string tsb = Method(ks75, "internal static void Build(string mapId, List<TraversalEdge> edges)");
            Check(tsb.Contains("TemplateLibrary.ParseLegacyProfiles(File.ReadAllText(legacy))") && tsb.Contains("StoreWriter.Write(path, json, \"raidStart\",") && !ks75.Contains("File.Write") &&
                  ks75.Contains("Path.Combine(BotTraversalPlugin.DataRoot ?? string.Empty, CandidateStore.Folder, FileName)") && ks75.Contains("CandidateStore.Folder, m + Suffix") &&
                  ks75.Contains("learningFilesWritten = false") && ks75.Contains("NavMesh.CalculateTriangulation()"),
                "RC174 stores: the templates and the NavMesh watch under Data/CoreV2 through StoreWriter; global.traversalprofiles.json only read (Data/Learning stays read only)");
            Check(pl75.Contains("DebugNavMeshChanged = Config.Bind(\"Bot Traversal\", \"12 除錯：視為 NavMesh 已改變\", false,") && ks75.Contains("BotTraversalPlugin.DebugNavMeshChanged.Value") &&
                  ah75.Contains("rc174 = new") && ah75.Contains("navMesh = global::BotTraversal.CoreV2.Host.NavMeshWatch.Summary()") && ah75.Contains("templates = global::BotTraversal.CoreV2.Host.TemplateStore.Summary()"),
                "RC174: F12 12 treats the NavMesh as changed (default off); v2.agent.summary rc174 (rescue, templates, NavMesh)");
            string lv75 = Read("CoreV2", "Diagnostics", "DiagnosticLevels.cs");
            Check(lv75.Contains("\"v2.rescue\", \"v2.templates\", \"v2.navmesh\""), "RC174: v2.rescue, v2.templates and v2.navmesh are summary events (kept at every log detail)");
            Check(!gz75.Contains("bigmap") && !gz75.Contains("Interchange") && !tl75.Contains("bigmap") && !ar75.Contains("bigmap") && !ar75.Contains("\"SAIN") && !ar75.Contains("ORBIT"),
                "RC174: the rules are not fixed to a map, a place or another mod's version");
        }
        Check(!rt61.Contains("Generalizer") && !rt61.Contains("TemplateLibrary") && !rt61.Contains("ObstacleProbe") && !rt61.Contains("NavMeshWatch") &&
              !rt61.Contains("EdgeConfidencePolicy") && !rt61.Contains("RescueEdges") && !rt61.Contains("NavMeshChangePolicy"),
            "RC174: no RC174 rule lives in FollowerTraversalTestRuntime.cs");
        _ = os75;
    }
    // 76 RC174a (raid 20261121-201741: 18 rescue probes, 15 plans, 0 rescues). The rays started at the body: 13 plans saw no
    // face (the body stood past the obstacle or short of it) and became "walk on level ground" plans for Vault links, and 2 real
    // faces were 1.57 / 1.60 m away, over the 1.5 m limit. The obstacle of a failed edge is now measured from that edge's own
    // entry, along it, past its far end (2 - 4 m); no face is no rescue. F12 test tools 18 sends a test bot's forced failure to
    // the rescue first (the acceptance needs 20+). The first probe's 16.4 ms is paid at the raid start; the perf log names a
    // garbage collection inside a frame and the host call that held the hosts' time (71.7 ms and 207 ms frames had no event).
    {
        string gz76 = Read("CoreV2", "Knowledge", "Generalizer.cs"), ar76 = Read("CoreV2", "Agent", "AgentRescue.cs"), rc76 = Read("CoreV2", "Agent", "AgentRecovery.cs"),
               fl76 = Read("CoreV2", "Arbitration", "FailureLadder.cs"), th76 = Read("CoreV2", "TestTools", "TestToolsHost.cs"), pl76 = Read("BotTraversalPlugin.cs"),
               ch76 = Read("CoreV2", "Host", "CoreV2Host.cs"), ps76 = Read("CoreV2", "Diagnostics", "PerfSampler.cs"), ah76 = Read("CoreV2", "Agent", "AgentHost.cs");
        // 76.1 where the probe looks
        Check(Math.Abs(RescueProbePolicy.Reach(0.5f) - 2f) < Eps && Math.Abs(RescueProbePolicy.Reach(2.2f) - 2.7f) < Eps && Math.Abs(RescueProbePolicy.Reach(10f) - 4f) < Eps &&
              Math.Abs(RescueProbePolicy.Reach(float.NaN) - 2f) < Eps && Generalizer.MaxFaceDistance == RescueProbePolicy.MaxReach,
            "RC174a probe: from the edge's entry past its far end (+0.5 m), at least 2 m, at most 4 m; a face in reach of the probe is in reach of the plan");
        {
            string rp76 = Method(ar76, "private void RescuePreconditions(ref FailureLadder.Input pre, FailureReport report, Vector3 body)");
            Check(rp76.Contains("Vector3 way = settle - staging;") && rp76.Contains("float reach = RescueProbePolicy.Reach(span.magnitude);") &&
                  rp76.Contains("rescueMeasure = ObstacleProbe.Measure(staging, way, reach);") && rp76.Contains("origin = \"entry\"") &&
                  // RC174b migration: the face rays also run 0.2 m either side of the edge's line (was: "feet + Vector3.up * h")
                  ar76.Contains("if (!Physics.Raycast(feet + side * lat + Vector3.up * h, way, out RaycastHit r, reach, mask, QueryTriggerInteraction.Ignore)) continue;"),
                "RC174a probe: the failed edge's obstacle measured from its staging point along the edge (not from where the body stood), the rays as long as the reach");
        }
        // 76.2 no face, no rescue
        {
            var flat = new ObstacleMeasure { Hit = false, Height = 0f, LandingDy = 0.05f, LandingOnNavMesh = true, Headroom = 2.5f, RoomBehind = 1.5f, FaceDistance = float.NaN };
            RescuePlan pf = Generalizer.Plan(in flat, new List<TemplateGroup> { new TemplateGroup { Key = "Walk/h0/l0", Strategy = "Walk", Class = EdgeClass.Walk, Attempts = 900, Successes = 899 } },
                                             new Dictionary<string, LegacyPrior>());
            Check(Generalizer.StrategyFor(in flat, out string why) == null && why == "noObstacle" && !pf.Ok && pf.Refused == "noObstacle" &&
                  gz76.Contains("if (!m.Hit) { refused = \"noObstacle\"; return null; }"),
                "RC174a generalizer: no face along the edge is no rescue (raid 20261121-201741: 13 'walk on level ground' plans for Vault links) - only a measured step is walked");
        }
        // 76.3 the forced failure goes to the rescue first (F12 test tools 18)
        Check(RescueProbePolicy.RescueFirst(true, true, "forced:ExecuteStalled") && !RescueProbePolicy.RescueFirst(false, true, "forced:ExecuteStalled") &&
              !RescueProbePolicy.RescueFirst(true, false, "forced:ExecuteStalled") && !RescueProbePolicy.RescueFirst(true, true, "vaultStateTimeout") && !RescueProbePolicy.RescueFirst(true, true, null),
            "RC174a rescue first: only a test bot's test-forced failure with F12 test tools 18 on (never a real failure, a follower or a general bot)");
        {
            FailureLadder.Input At(bool first, BodySide side, bool plan) => new FailureLadder.Input
            {
                Failure = new FailureReport { Class = FailureClass.Attempted, Cause = FailureCause.EngineRejected, Side = side, At = 0f },
                Now = 0f, FinalDeadline = 8f, MayTeleport = true, RescueAllowed = true, HasRescueCandidate = plan, RescueSuccessEstimate = plan ? 0.9f : 0f,
                EdgeClass = EdgeClass.VaultClimb, PathExistsWithoutEdge = true, EntryStillValid = true, CauseIsTransient = true, HasAlternateTemplate = true, RescueFirst = first,
                SettleReachableOnNavMesh = true
            };
            var normal = FailureLadder.Next(At(false, BodySide.EntrySide, true));
            var first = FailureLadder.Next(At(true, BodySide.EntrySide, true));
            var after = At(true, BodySide.EntrySide, true); after.Previous = RecoveryStep.ZeroShotRescue; after.PreviousSucceeded = false; after.HasRescueCandidate = false;
            var then = FailureLadder.Next(in after);
            var exit = FailureLadder.Next(At(true, BodySide.ExitSide, true));
            var noPlan = FailureLadder.Next(At(true, BodySide.EntrySide, false));
            Check(normal.Step == RecoveryStep.RetryTransient && first.Step == RecoveryStep.ZeroShotRescue && then.Step == RecoveryStep.ReturnAndRouteAround &&
                  exit.Step == RecoveryStep.TreatAsPartial && noPlan.Step == RecoveryStep.RetryTransient && noPlan.SkippedBecause != null && noPlan.SkippedBecause.Contains("ZeroShotRescue:noRescueCandidate"),
                "RC174a rescue first: an attempted forced failure on the entry side takes ZeroShotRescue before the retries (then on down the ladder); a body across still settles; without a plan the ladder is unchanged");
            FailureLadder.Input Na(bool first) => new FailureLadder.Input
            {
                Failure = new FailureReport { Class = FailureClass.NoAttempt, Cause = FailureCause.ApproachStalled, At = 0f }, Now = 0f, FinalDeadline = 8f,
                MayTeleport = true, RescueAllowed = true, HasRescueCandidate = true, RescueSuccessEstimate = 0.9f, HasRoomToRestage = true, EntryStillValid = true,
                EdgeClass = EdgeClass.VaultClimb, RescueFirst = first
            };
            var naNormal = FailureLadder.Next(Na(false));
            var naFirst = FailureLadder.Next(Na(true));
            Check(naNormal.Step == RecoveryStep.Restage && naFirst.Step == RecoveryStep.RescueSearch,
                "RC174a rescue first: a forced failure without an attempt takes RescueSearch before Restage / RetrySame");
        }
        {
            string pre76 = Method(rc76, "private FailureLadder.Input Preconditions(FailureReport report, float now)");
            int firstAt = pre76.IndexOf("pre.RescueFirst = RescueProbePolicy.RescueFirst(TestToolsHost.RescueFirstOn, TestBotRoster.IsTest(Bot), report.Detail);"),
                probeAt = pre76.IndexOf("RescuePreconditions(ref pre, report, body);");
            Check(firstAt > 0 && firstAt < probeAt && fl76.Contains("public bool RescueFirst;") &&
                  th76.Contains("internal ConfigEntry<bool> ForceFailureRescueFirst;") && th76.Contains("internal static bool RescueFirstOn => Options?.ForceFailureRescueFirst != null && Options.ForceFailureRescueFirst.Value;") &&
                  pl76.Contains("t.ForceFailureRescueFirst = Config.Bind(section, \"18 強制失敗後直接自救\", false,"),
                "RC174a rescue first: F12 test tools 18 (default off) read by the ladder's preconditions before the rescue is measured");
        }
        // 76.4 the first probe at the raid start; where the slow frames went
        {
            int navAt = ch76.IndexOf("RaidStartSplit.Mark(\"coreV2.navmesh\");"), warmAt = ch76.IndexOf("global::BotTraversal.CoreV2.Agent.ObstacleProbe.Warm();"),
                markAt = ch76.IndexOf("RaidStartSplit.Mark(\"coreV2.rescueWarm\");");
            string rp76 = Method(ar76, "private void RescuePreconditions(ref FailureLadder.Input pre, FailureReport report, Vector3 body)");
            Check(navAt > 0 && navAt < warmAt && warmAt < markAt && ar76.Contains("internal static void Warm()") && ar76.Contains("Generalizer.Plan(in m, global::BotTraversal.CoreV2.Host.TemplateStore.Library") &&
                  rp76.IndexOf("AgentScheduler.Section(\"failure\")") < rp76.IndexOf("AgentScheduler.Section(\"rescue.probe\")") &&
                  rp76.IndexOf("AgentScheduler.Section(\"rescue.probe\")") < rp76.IndexOf("AgentScheduler.Section(\"rescue.plan\")") &&
                  rp76.IndexOf("AgentScheduler.Section(\"rescue.plan\")") < rp76.IndexOf("AgentScheduler.Section(\"rescue.event\")"),
                "RC174a first use: one probe and plan at the raid start (after the templates and the NavMesh watch); a probe's tick split into failure / rescue.probe / rescue.plan / rescue.event");
            string[] parts = { "lateTargets", "culling", "orbitSleep", "moverAdapters", "generalBots", "testTools" };
            int last = pl76.IndexOf("long hostAt = System.Diagnostics.Stopwatch.GetTimestamp();");
            bool inOrder = last > 0;
            foreach (string part in parts)
            {
                int at = pl76.IndexOf("PerfSampler.HostPart(\"" + part + "\", ref hostAt);");
                inOrder &= at > last; last = at;
            }
            // RC174c migration: the warm-up's summary also says the heading a face was seen at (was: "...detail = ObstacleProbe.WarmDetail }")
            Check(inOrder && ps76.Contains("internal static void HostPart(string name, ref long since)") && ps76.Contains("gc = gcAtFrameStart >= 0 && GC.CollectionCount(0) != gcAtFrameStart;") &&
                  ps76.Contains("gcFrames,") && ps76.Contains("hostsTop = windowHostPart == null ? null :") && ps76.Contains("gc = worstGc, hostPart = worstHostPart") &&
                  ah76.Contains("rc174a = new") && ah76.Contains("warm = new { ms = Math.Round(ObstacleProbe.WarmMs, 2), detail = ObstacleProbe.WarmDetail, heading = ObstacleProbe.WarmHeading }"),
                "RC174a perf: each host call timed (the hosts' largest part per frame and window), a garbage collection inside a frame flagged (gcFrames, worst.gc); v2.agent.summary rc174a");
        }
        Check(!gz76.Contains("bigmap") && !ar76.Contains("bigmap") && !rt61.Contains("RescueProbePolicy") && !rt61.Contains("RescueFirst"),
            "RC174a: the rules are not fixed to a map or a place and none lives in FollowerTraversalTestRuntime.cs");
    }
    // 77 RC174b (raid 20261121-214917: RC174a acceptance - 21 rescues, 18 crossed, 0 teleported). Vault #133 / #278 (a 5 cm
    // metal sheet on falling ground) were measured as a step 0.18 / 0.13 m below the entry and walked; #133 failed 3 times the
    // same way. The first down-ray 5 cm past the face went over the sheet to the ground behind: the top is now looked for from
    // 1 cm, and a top below where a face ray hit is taken from the rays rising up the face. Vault #146 showed no face with 3
    // rays: 7 heights on the edge's line and 0.2 m either side. A plan that failed twice on a link is not offered again there.
    // The last summary was 50 s before the raid end (18 rescues said, 21 in the events): one more when the file closes. One
    // 74.2 ms frame was "testTools": its own parts are named.
    {
        string ar77 = Read("CoreV2", "Agent", "AgentRescue.cs"), ah77 = Read("CoreV2", "Agent", "AgentHost.cs"), ds77 = Read("CoreV2", "Diagnostics", "DiagnosticsSession.cs"),
               th77 = Read("CoreV2", "TestTools", "TestToolsHost.cs"), pl77 = Read("BotTraversalPlugin.cs"), ps77 = Read("CoreV2", "Diagnostics", "PerfSampler.cs"),
               gz77 = Read("CoreV2", "Knowledge", "Generalizer.cs");
        // 77.1 the face and its top
        Check(Math.Abs(ObstacleTopPolicy.TopStep(0) - 0.01f) < Eps && Math.Abs(ObstacleTopPolicy.TopStep(1) - 0.03f) < Eps && Math.Abs(ObstacleTopPolicy.TopStep(2) - 0.06f) < Eps &&
              Math.Abs(ObstacleTopPolicy.TopStep(3) - 0.16f) < Eps && ObstacleTopPolicy.TopStep(2) < 0.1f &&
              ObstacleTopPolicy.FaceHeights.Length == 7 && Array.IndexOf(ObstacleTopPolicy.FaceHeights, 0.15f) >= 0 && Array.IndexOf(ObstacleTopPolicy.FaceHeights, 1.2f) >= 0 &&
              ObstacleTopPolicy.Laterals.Length == 3 && Array.IndexOf(ObstacleTopPolicy.Laterals, 0f) >= 0 && Array.IndexOf(ObstacleTopPolicy.Laterals, -0.2f) >= 0 && Array.IndexOf(ObstacleTopPolicy.Laterals, 0.2f) >= 0,
            "RC174b face: 7 ray heights (0.15 - 1.2 m) on the edge's line and 0.2 m either side; the top's down-rays from 1 cm, 3 cm, 6 cm past the face (a 5 cm sheet's top is hit)");
        Check(ObstacleTopPolicy.TopMissed(-1.05f, -0.55f) && ObstacleTopPolicy.TopMissed(float.NaN, -0.55f) && !ObstacleTopPolicy.TopMissed(-0.52f, -0.55f) &&
              !ObstacleTopPolicy.TopMissed(-0.30f, -0.55f) && !ObstacleTopPolicy.TopMissed(-1.05f, float.NaN),
            "RC174b top: a top below where a face ray hit (5 cm slack) is the ground behind a thin face - a miss (raid 20261121-214917: #133 'top' 0.18 m below the entry)");
        {
            string me77 = Method(ar77, "internal static ObstacleMeasure Measure(Vector3 feet, Vector3 way, float reach)");
            int down = me77.IndexOf("float d = ObstacleTopPolicy.TopStep(i);"), miss = me77.IndexOf("if (ObstacleTopPolicy.TopMissed(topY, faceTopY))"), noTop = me77.IndexOf("m.Detail = \"noTop\"");
            Check(down > 0 && down < miss && miss < noTop && !me77.Contains("for (float d = 0.05f;") && me77.Contains("foreach (float lat in ObstacleTopPolicy.Laterals)") &&
                  me77.Contains("if (r.distance <= face.distance + ObstacleTopPolicy.SameFace && (float.IsNaN(faceTopY) || r.point.y > faceTopY)) faceTopY = r.point.y;") &&
                  me77.Contains("m.Detail = \"topFromFace\";") && me77.Contains("rise.normal.y <= 0.7f) top = rise.point.y;") && me77.Contains("Vector3 origin = feet + side * faceLat;"),
                "RC174b probe: the highest face hit kept; the down-rays first, a miss then measured by the rays rising up the face from where it was hit (counted, detail topFromFace)");
        }
        // 77.2 a plan that failed twice on a link
        {
            var mem = new RescueMemory();
            bool none = !mem.Refuses(133, "Walk");
            mem.Note(133, "Walk", "failed"); bool once = mem.Refuses(133, "Walk");
            mem.Note(133, "Walk", "failed"); bool twice = mem.Refuses(133, "Walk");
            bool otherAction = mem.Refuses(133, "Vault"), otherLink = mem.Refuses(278, "Walk");
            mem.Note(133, "Walk", "crossed"); bool cleared = !mem.Refuses(133, "Walk");
            mem.Note(145, "Vault", "failed"); mem.Note(145, "Vault", "partial"); mem.Note(145, "Vault", "failed"); bool partialClears = !mem.Refuses(145, "Vault");
            int count = mem.Count; mem.Clear();
            Check(none && !once && twice && !otherAction && !otherLink && cleared && partialClears && count == 1 && mem.Count == 0 && RescueMemory.MaxFailures == 2,
                "RC174b rescue memory: two failures of one plan on one link, no success between, and that plan is not offered there again this raid; another action or link is not affected");
            string rp77 = Method(ar77, "private void RescuePreconditions(ref FailureLadder.Input pre, FailureReport report, Vector3 body)");
            int planAt = rp77.IndexOf("rescuePlan = Generalizer.Plan("), refAt = rp77.IndexOf("if (rescuePlan.Ok && AgentHost.RescueFailures.Refuses(report.EdgeId, rescuePlan.Strategy))"),
                countAt = rp77.IndexOf("if (rescuePlan.Ok) AgentHost.RescuePlanned++;");
            string res77 = Method(ar77, "private void RescueResult(string outcome, float now)");
            Check(planAt > 0 && planAt < refAt && refAt < countAt && rp77.Contains("rescuePlan.Ok = false; rescuePlan.Refused = \"failedBefore\";") &&
                  ar77.Contains("rescueFrom = from; rescueStrategy = rescuePlan.Strategy;") && res77.Contains("AgentHost.RescueFailures.Note(rescueFrom, rescueStrategy, outcome);") &&
                  ah77.Contains("RescueFailures.Clear(); RescueRepeatsRefused = 0; ObstacleProbe.TopFromFace = 0;"),
                "RC174b rescue memory: checked after the plan and before it is counted (refused failedBefore); each rescue's result noted for its failed edge and action; reset with the raid");
        }
        // 77.3 the last summary when the file closes
        {
            string cd77 = Method(rt61, "private static void CloseDiagnostics(string reason)");
            int flush = cd77.IndexOf("MotionTelemetry.FlushAll("), stop = cd77.IndexOf("DiagnosticsSession.OnDiagnosticsStopping(reason);"), ev = cd77.IndexOf("WriteEvent(\"diagnosticStop\"");
            Check(flush > 0 && flush < stop && stop < ev && ds77.Contains("try { global::BotTraversal.CoreV2.Agent.AgentHost.FinalSummary(); } catch { }") &&
                  ah77.Contains("internal static void FinalSummary()") && ah77.Contains("rc174b = new { final = finalSummary, topFromFace = ObstacleProbe.TopFromFace, repeatsRefused = RescueRepeatsRefused, failedPlans = RescueFailures.Count }") &&
                  !rt61.Contains("RescueMemory") && !rt61.Contains("ObstacleTopPolicy") && !rt61.Contains("FinalSummary"),
                "RC174b final summary: one more v2.agent.summary (final true) when the diagnostics file closes, before diagnosticStop; the runtime only calls the session's hook");
        }
        // 77.4 the test tools' own parts; when the worst frame was
        {
            string tk77 = Method(th77, "internal static void Tick(GameWorld world, ref long hostAt)");
            string[] parts = { "testTools.keys", "testTools.sweep", "testTools.spawner", "testTools.targets", "testTools.hostility" };
            int last = tk77.IndexOf("if (Options.SweepKey != null && Options.SweepKey.Value.IsDown()) OnSweepKey();");
            bool inOrder = last > 0;
            foreach (string part in parts)
            {
                int at = tk77.IndexOf("PerfSampler.HostPart(\"" + part + "\", ref hostAt);");
                inOrder &= at > last; last = at;
            }
            Check(inOrder && pl77.Contains("global::BotTraversal.CoreV2.TestTools.TestToolsHost.Tick(world, ref hostAt);") && pl77.Contains("PerfSampler.HostPart(\"testTools\", ref hostAt);") &&
                  ps77.Contains("worstAt = Time.time;   // RC174b") && ps77.Contains("ago = Math.Round(Math.Max(0f, Time.time - worstAt), 2)"),
                "RC174b perf: the test tools' keys, sweep, spawner, targets and hostility timed as host parts; the worst frame says how long before its window's event it was");
        }
        Check(!gz77.Contains("bigmap") && !ar77.Contains("bigmap") && !ar77.Contains("Ballistic_MetalThin") && !gz77.Contains("Ballistic_MetalThin"),
            "RC174b: the rules name no map, place or material");
    }
    // 78 RC174c (raid 20261121-224954: RC174b - #133 / #278 now Vault, 14 rescues, 14 crossed, 0 teleported). The first rescue's
    // tick took 18.53 ms, all of it "decide": the rescue start's parts are now named. The raid-start warm-up looked ahead of the
    // player, saw no face and warmed only the rays: it turns until a face is seen and builds the temporary edge too. One 72.7 ms
    // frame (74.2 ms the raid before) was the test tools' spawner: a test bot's profile and its spawn are no longer one frame,
    // at most one bot spawns in a frame, and each stage's time is written.
    {
        string ar78 = Read("CoreV2", "Agent", "AgentRescue.cs"), ah78 = Read("CoreV2", "Agent", "AgentHost.cs"), sp78 = Read("CoreV2", "TestTools", "TestBotSpawner.cs"),
               gz78 = Read("CoreV2", "Knowledge", "Generalizer.cs");
        // 78.1 the warm-up turns until a face is seen
        Check(RescueWarmPolicy.Headings == 8 && Math.Abs(RescueWarmPolicy.Yaw(0)) < Eps && Math.Abs(RescueWarmPolicy.Yaw(1) - 45f) < Eps &&
              Math.Abs(RescueWarmPolicy.Yaw(7) - 315f) < Eps && Math.Abs(RescueWarmPolicy.Yaw(8)) < Eps && Math.Abs(RescueWarmPolicy.Yaw(-1) - 315f) < Eps,
            "RC174c warm-up: 8 headings, the player's forward first, then every 45 degrees");
        {
            string wm78 = Method(ar78, "internal static void Warm()");
            // RC175 migration: the warm-up turns on until a face has a plan (was: "for (; heading < RescueWarmPolicy.Headings; heading++)" / "if (m.Hit) break;")
            int loop = wm78.IndexOf("for (int h = 0; h < RescueWarmPolicy.Headings && heading < 0; h++)"), hit = wm78.IndexOf("if (!last.Hit) continue;"),
                plan = wm78.IndexOf("RescuePlan tried = Generalizer.Plan("), build = wm78.IndexOf("RescueEdges.Build(in m, in plan, RescueEdges.IdBase, out string why)"),
                prep = wm78.IndexOf("EdgeValidator.PrepareTrail(e, null, out _, out _)");
            Check(loop > 0 && loop < hit && hit < plan && plan < build && build < prep && wm78.Contains("Quaternion.Euler(0f, RescueWarmPolicy.Yaw(h), 0f) * forward") &&   // RC175 migration: Yaw(h) (was: Yaw(heading))
                  wm78.Contains("WarmHeading = m.Hit ? heading : -1;") && !wm78.Contains("SwitchToAlternate") && !wm78.Contains("Publish") &&
                  ah78.Contains("heading = ObstacleProbe.WarmHeading"),
                "RC174c warm-up: a face looked for at each heading; with a plan the temporary edge and its trail points made once (never switched to, never published); the heading in the summary");
        }
        // 78.2 the rescue start's parts
        {
            string sr78 = Method(ar78, "private bool StartRescue(float now, out string why)");
            string[] parts = { "rescue.before", "rescue.build", "rescue.prepare", "rescue.switch", "rescue.event", "rescue.approach" };
            int last = -1; bool inOrder = true;
            foreach (string part in parts)
            {
                int at = sr78.IndexOf("AgentScheduler.Section(\"" + part + "\")");
                inOrder &= at > last; last = at;
            }
            int build = sr78.IndexOf("RescueEdges.Build("), buildMark = sr78.IndexOf("Section(\"rescue.build\")"), prep = sr78.IndexOf("EdgeValidator.PrepareTrail(e, null,"),
                prepMark = sr78.IndexOf("Section(\"rescue.prepare\")"), sw = sr78.IndexOf("bool switched = SwitchToAlternate(e,"), swMark = sr78.IndexOf("Section(\"rescue.switch\")"),
                ap = sr78.IndexOf("EnterApproach(now, runIn, 0f);"), apMark = sr78.IndexOf("Section(\"rescue.approach\")");
            Check(inOrder && build < buildMark && buildMark < prep && prep < prepMark && prepMark < sw && sw < swMark && swMark < ap && ap < apMark &&
                  sr78.Contains("if (!switched) { why = \"switchRefused\"; return false; }"),
                "RC174c rescue start: the edge's build, its trail points, the switch, the start event and the approach each a scheduler section (raid 20261121-224954: 18.53 ms all 'decide')");
        }
        // 78.3 the test bot's stages
        Check(!SpawnStagePolicy.MaySpawn(true, 0) && SpawnStagePolicy.MaySpawn(false, 0) && !SpawnStagePolicy.MaySpawn(false, 1) && SpawnStagePolicy.SpawnsPerFrame == 1,
            "RC174c spawner: a bot whose load started this frame spawns in a later one; at most one spawn in a frame");
        {
            string tk78 = Method(sp78, "internal static void Tick(float now)");
            int started = tk78.IndexOf("loadStartedThisFrame = true;"), wait = tk78.IndexOf("if (!p.Load.IsCompleted)"),
                may = tk78.IndexOf("SpawnStagePolicy.MaySpawn(loadStartedThisFrame, spawnedThisFrame)) { StagesDeferred++; continue; }"),
                remove = tk78.IndexOf("Queue.RemoveAt(i);\n                if (p.Load.IsFaulted"), spawn = tk78.IndexOf("Spawn(p, p.Profile);"), cost = tk78.IndexOf("\"test.spawn.cost\"");
            if (remove < 0) remove = tk78.IndexOf("Queue.RemoveAt(i);\r\n                if (p.Load.IsFaulted");
            Check(started > 0 && started < wait && wait < may && may < remove && remove < spawn && spawn < cost && tk78.Contains("spawnedThisFrame++;") &&
                  tk78.Contains("p.ProfileMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * TicksToMs;") &&
                  tk78.Contains("profileMs = Math.Round(p.ProfileMs, 2), spawnMs = Math.Round(spawnMs, 2)") &&
                  ah78.Contains("rc174c = new { spawnStages = global::BotTraversal.CoreV2.TestTools.TestBotSpawner.StageSummary() }") &&
                  ah78.Contains("global::BotTraversal.CoreV2.TestTools.TestBotSpawner.ResetStages();   // RC174c"),
                "RC174c spawner: the profile and the load's start timed, the spawn waits for a later frame and its own time is written (test.spawn.cost); the largest of each in the summary");
        }
        Check(!rt61.Contains("RescueWarmPolicy") && !rt61.Contains("SpawnStagePolicy") && !rt61.Contains("rescue.build") &&
              !gz78.Contains("bigmap") && !ar78.Contains("bigmap") && !sp78.Contains("bigmap"),
            "RC174c: the rules name no map or place and none lives in FollowerTraversalTestRuntime.cs");
    }
    // 79 RC175 (raid 20261121-233414: RC174c - 42 rescues, 42 crossed, 0 teleported; every handoff 1.2 target met). Roadmap
    // RC175: automatic discovery (experimental, F12 test tools 19, off) keeps hypotheses near the player and never publishes
    // or walks them; the acceptance matrix joins the reports; a test bot spawn that never called back says where it stopped
    // (raid 20261121-201741: four boss / lead roles); the warm-up turns on until a face has a plan; the arbiter's parts.
    {
        string ds79 = Read("CoreV2", "TestTools", "DiscoveryScanner.cs"), th79 = Read("CoreV2", "TestTools", "TestToolsHost.cs"), pl79 = Read("BotTraversalPlugin.cs"),
               sp79 = Read("CoreV2", "TestTools", "TestBotSpawner.cs"), ar79 = Read("CoreV2", "Agent", "AgentRescue.cs"), ac79 = Read("CoreV2", "Agent", "AgentRecovery.cs"),
               ah79 = Read("CoreV2", "Agent", "AgentHost.cs"), do79 = Read("CoreV2", "Diagnostics", "DebugOverlay.cs"), gz79 = Read("CoreV2", "Knowledge", "Generalizer.cs");
        // 79.1 the discovery rules
        Check(DiscoveryPolicy.Heading(0) == 0 && DiscoveryPolicy.Heading(9) == 1 && DiscoveryPolicy.Heading(-1) == 7 &&
              Math.Abs(DiscoveryPolicy.Ring(0) - 1f) < Eps && Math.Abs(DiscoveryPolicy.Ring(7) - 1f) < Eps && Math.Abs(DiscoveryPolicy.Ring(8) - 3.5f) < Eps &&
              Math.Abs(DiscoveryPolicy.Ring(16) - 1f) < Eps && DiscoveryPolicy.IntervalSeconds >= 0.5f,
            "RC175 discovery: one probe every 0.5 s, the 8 headings at 1 m, then at 3.5 m");
        Check(DiscoveryPolicy.Judge(true, "Vault", 0.9f, 0.95f, false, false, 0) == null && DiscoveryPolicy.Judge(true, "Climb", 0.8f, 0.9f, false, false, 63) == null &&
              DiscoveryPolicy.Judge(false, "Vault", 0.9f, 0.95f, false, false, 0) == "notPlanned" && DiscoveryPolicy.Judge(true, "Walk", 0.99f, 0.99f, false, false, 0) == "notAnObstacle" &&
              DiscoveryPolicy.Judge(true, "Vault", 0.79f, 0.95f, false, false, 0) == "weakTemplate" && DiscoveryPolicy.Judge(true, "Vault", 0.9f, 0.89f, false, false, 0) == "weakTemplate" &&
              DiscoveryPolicy.Judge(true, "Vault", 0.9f, 0.95f, true, false, 0) == "nearKnownLink" && DiscoveryPolicy.Judge(true, "Vault", 0.9f, 0.95f, false, true, 0) == "cellSeen" &&
              DiscoveryPolicy.Judge(true, "Vault", 0.9f, 0.95f, false, false, 64) == "full",
            "RC175 discovery: a hypothesis is a Vault / Climb plan of a strong template (similarity 0.8+, estimate 0.9+), away from the known links, one per cell, 64 a raid");
        Check(DiscoveryPolicy.Cell(0.5f, 0.5f) == DiscoveryPolicy.Cell(1.9f, 1.9f) && DiscoveryPolicy.Cell(0.5f, 0.5f) != DiscoveryPolicy.Cell(2.1f, 0.5f) &&
              DiscoveryPolicy.Cell(-0.5f, 0.5f) != DiscoveryPolicy.Cell(0.5f, 0.5f) && DiscoveryPolicy.Cell(0.5f, -0.5f) != DiscoveryPolicy.Cell(0.5f, 0.5f) &&
              DiscoveryPolicy.SavesWay(false, 0f, 1.2f) && DiscoveryPolicy.SavesWay(true, 8f, 1.2f) && !DiscoveryPolicy.SavesWay(true, 2.4f, 1.2f) && !DiscoveryPolicy.SavesWay(true, 5.9f, 1.2f),
            "RC175 discovery: 2 m cells; a hypothesis saves a way with no plain path between its ends, or one twice and 5 m longer than straight");
        // 79.2 the scanner records, never publishes or walks
        {
            string po79 = Method(ds79, "private static void ProbeOnce(Player player)");
            int probe = po79.IndexOf("ObstacleProbe.Measure(nav.position, way, RescueProbePolicy.MaxReach)"), plan = po79.IndexOf("Generalizer.Plan("),
                judge = po79.IndexOf("DiscoveryPolicy.Judge("), build = po79.IndexOf("RescueEdges.Build("), path = po79.IndexOf("NavMesh.CalculatePath(entry, exit, PlainAreas, Path)"),
                ev = po79.IndexOf("\"v2.discovery\"");
            Check(probe > 0 && probe < plan && plan < judge && judge < build && build < path && path < ev && po79.Contains("Hypotheses.Add(h);") &&
                  !ds79.Contains("Publish") && !ds79.Contains("SwitchToAlternate") && !ds79.Contains("CandidateStore") && !ds79.Contains("GoToPoint") && !ds79.Contains("NavMeshLink") &&
                  ds79.Contains("internal static bool On => TestToolsHost.DiscoveryOn;") &&
                  th79.Contains("internal static bool DiscoveryOn => Options?.Discovery != null && Options.Discovery.Value && Options.Enabled != null && Options.Enabled.Value;") &&
                  pl79.Contains("t.Discovery = Config.Bind(section, \"19 自動發現（實驗）\", false,"),
                "RC175 discovery: measured and planned as a rescue, judged, its ends and the plain way found, written - never published, stored, switched to or walked; F12 19 off by default, needs 01");
            int hostility = th79.IndexOf("PerfSampler.HostPart(\"testTools.hostility\", ref hostAt);"), tick = th79.IndexOf("DiscoveryScanner.Tick(world?.MainPlayer, now);"),
                part = th79.IndexOf("PerfSampler.HostPart(\"testTools.discovery\", ref hostAt);");
            Check(hostility > 0 && hostility < tick && tick < part && ah79.Contains("rc175 = new { discovery = global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Summary()") &&
                  ah79.Contains("global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Reset();   // RC175") &&
                  do79.Contains("foreach (var h in global::BotTraversal.CoreV2.TestTools.DiscoveryScanner.Hypotheses)") && do79.Contains("(h.Face - eye).sqrMagnitude > 40f * 40f"),
                "RC175 discovery: ticked with the test tools and timed as their part; counted in the summary, reset with the raid, drawn by the debug overlay within 40 m");
        }
        // 79.3 a spawn that never called back
        {
            string tt79 = Method(sp79, "private static object TimeoutTrace(Awaiting a)");
            Check(tt79.Contains("var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;") && tt79.Contains("owner = player?.AIData?.BotOwner; state = owner != null ? owner.BotState.ToString() : null;") &&
                  tt79.Contains("t.IsFaulted ? \"faulted:\"") && sp79.Contains("stopped = TimeoutTrace(a)   // RC175") && sp79.Contains("activate = task;   // RC175") &&
                  sp79.Contains("out string startError, out waiting.Activate))") && ah79.Contains("spawnTimeouts = global::BotTraversal.CoreV2.TestTools.TestBotSpawner.TimeoutSummary()"),
                "RC175 spawn: a test bot that never called back - its activation task (running / faulted / completed), whether it is in the world, its BotOwner and BotState; counted by where it stopped");
        }
        // 79.4 the warm-up and the arbiter's parts
        Check(RescueWarmPolicy.Done(true, true) && !RescueWarmPolicy.Done(true, false) && !RescueWarmPolicy.Done(false, true),
            "RC175 warm-up: the turn ends at a face that has a plan (raid 20261121-233414: the first face was too high, nothing was built)");
        {
            string wm79 = Method(ar79, "internal static void Warm()");
            int loop = wm79.IndexOf("for (int h = 0; h < RescueWarmPolicy.Headings && heading < 0; h++)"), done = wm79.IndexOf("if (RescueWarmPolicy.Done(last.Hit, tried.Ok)) { m = last; plan = tried; heading = h; }"),
                fallback = wm79.IndexOf("m = firstHeading >= 0 ? first : last; heading = firstHeading;"), build = wm79.IndexOf("RescueEdges.Build(in m, in plan, RescueEdges.IdBase, out string why)");
            string of79 = ac79.Substring(Math.Max(0, ac79.IndexOf("FailureLadder.Input pre = Preconditions(report, now);")), 900);
            int pre = of79.IndexOf("Section(\"arbiter.pre\")"), report = of79.IndexOf("ticket = FailureArbiter.Report("), rep = of79.IndexOf("Section(\"arbiter.report\")"),
                log = of79.IndexOf("LogDecision(RecoveryStep.None, false, reason, now);"), evt = of79.IndexOf("Section(\"arbiter.event\")"), apply = of79.IndexOf("ApplyStep(now);");
            Check(loop > 0 && loop < done && done < fallback && fallback < build && pre > 0 && pre < report && report < rep && rep < log && log < evt && evt < apply,
                "RC175: the warm-up keeps the first face when none has a plan; a failure tick names the arbiter's preconditions, report and decision event");
        }
        Check(!rt61.Contains("DiscoveryPolicy") && !rt61.Contains("DiscoveryScanner") && !rt61.Contains("TimeoutTrace") &&
              !gz79.Contains("bigmap") && !ds79.Contains("bigmap") && !ds79.Contains("Ballistic"),
            "RC175: the rules name no map, place or material and none lives in FollowerTraversalTestRuntime.cs");
    }
    // 80 RC175a (raids 20261122-093801 bigmap / -094808 Interchange): discovery marked obstacles no body goes over (a tank
    // wagon's under-frame, a bin under a rail, a barrier with a fence behind it, a box pile, a forklift wheel, sandbags under a
    // leaning shield, a pallet tank with no plain query between its ends); every non-Scav test bot stayed NonActive (SPT's
    // FixPmcSpawnParamsNullErrorPatch threw on a BotOwner without SpawnProfileData); the followers never took Climb #4 + Climb #19
    // onto the stacked crates (each refused for an end off the NavMesh, 43 and 49 proofs, the trail crossed both in a row).
    {
        string lc80 = Read("CoreV2", "Knowledge", "LegChainPolicy.cs"), hs80 = Read("CoreV2", "Host", "CoreV2Host.cs"), ah80 = Read("CoreV2", "Agent", "AgentHost.cs"),
               at80 = Read("CoreV2", "Agent", "AgentTrail.cs"), ao80 = Read("CoreV2", "Agent", "AgentHandoff.cs"), ac80 = Read("CoreV2", "Agent", "AgentRecovery.cs"),
               sp80 = Read("CoreV2", "TestTools", "TestBotSpawner.cs"), ds80 = Read("CoreV2", "TestTools", "DiscoveryScanner.cs"), ar80 = Read("CoreV2", "Agent", "AgentRescue.cs"),
               tg80 = Read("CoreV2", "Knowledge", "TraversalGraph.cs"), gz80 = Read("CoreV2", "Knowledge", "Generalizer.cs");
        // 80.1 leg chains (pure)
        VaultData Climb80(float h) => new VaultData { Height = h, Length = 0.2f, RawStart = new V3(0, 0, 0), RawEnd = new V3(0, 0, -1), Strategy = "Climb" };
        TraversalEdge Leg80(int id, string key, V3 a, V3 b, string reason, int proofs) => new TraversalEdge
        {
            Id = id, Key = key, Kind = EdgeKind.Climb, Class = EdgeClass.VaultClimb, Entry = a, Exit = b, Axis = (b - a).PlanarUnit,
            NativeSuccesses = proofs, LearnedDuration = 1.2f, Vault = Climb80(1.05f), Reason = reason
        };
        {
            var a = Leg80(4, "aaaa", new V3(0, 0, 0), new V3(0.2f, 1.1f, -1f), "exitOffNavMesh", 29);
            var b = Leg80(19, "bbbb", new V3(0.1f, 1.1f, -1f), new V3(0.1f, 2.2f, -2f), "entryOffNavMesh", 49);
            var weak = Leg80(20, "cccc", new V3(0.3f, 1.05f, -1.1f), new V3(0.4f, 2.2f, -2.1f), "entryOffNavMesh", 3);
            var back = Leg80(21, "dddd", new V3(0.2f, 1.1f, -1f), new V3(0f, 0f, 0.1f), "entryOffNavMesh", 90);
            var far = Leg80(22, "eeee", new V3(3f, 1.1f, -1f), new V3(3f, 2.2f, -2f), "entryOffNavMesh", 99);
            var dup = Leg80(23, "ffff", new V3(0.1f, 1.1f, -1f), new V3(0.1f, 2.2f, -2f), "entryOffNavMesh", 200); dup.DuplicateOf = 19;
            var lone = Leg80(30, "gggg", new V3(10f, 0, 0), new V3(10f, 1.1f, -1f), "exitOffNavMesh", 9);
            var edges80 = new List<TraversalEdge> { a, b, weak, back, far, dup, lone };
            var chains = LegChainPolicy.Build(edges80, x80 => x80.Exit.Y > 2f, out var refused80);
            var c = chains.Count == 1 ? chains[0] : null;
            Check(c != null && c.Legs.Count == 2 && ReferenceEquals(c.Legs[0], a) && ReferenceEquals(c.Legs[1], b) && c.Id == LegChainPolicy.IdBase + 1 && LegChainPolicy.IsLegChain(c.Id) &&
                  c.Key == "aaaa+bbbb" && c.Chain == "legs:Climb+Climb" && c.Class == EdgeClass.VaultClimb && c.Kind == EdgeKind.Climb &&
                  Math.Abs(c.Entry.Y) < Eps && Math.Abs(c.Exit.Y - 2.2f) < Eps && ReferenceEquals(c.Vault, a.Vault) && PublishPolicy.Proofs(c) == 29 &&
                  Math.Abs(c.LearnedDuration - 2.4f) < Eps && refused80.TryGetValue("noNextLeg", out int nn) && nn == 1 && !LegChainPolicy.IsLegChain(19),
                "RC175a leg chain: a record refused for its exit off the NavMesh joins the record that starts where it ends (most proofs, never the way back, a duplicate or one 3 m off) until an exit on the NavMesh; one link from the first entry to the last exit, the first leg's class and Vault, the fewest proofs");
            Check(LegChainPolicy.Joins(new V3(0, 1, 0), new V3(0.99f, 1.49f, 0)) && !LegChainPolicy.Joins(new V3(0, 1, 0), new V3(1.01f, 1, 0)) && !LegChainPolicy.Joins(new V3(0, 1, 0), new V3(0, 1.51f, 0)) &&
                  LegChainPolicy.StartLeg(a) && !LegChainPolicy.StartLeg(b) && LegChainPolicy.NextLeg(b) && !LegChainPolicy.NextLeg(dup) && !LegChainPolicy.NextLeg(c) && LegChainPolicy.MaxLegs == 4,
                "RC175a leg chain: legs join within 1 m and 0.5 m; only a record refused for an end off the NavMesh (every gate before it passed) is a leg, never a duplicate or a chain");
            Check(PublishPolicy.Eligibility(c) == null, "RC175a leg chain: the link passes the publish gate of its first leg's class");
        }
        {
            // three Climbs up 3.3 m: the link rises more than one Climb may, each leg does not
            var l1 = Leg80(1, "k1", new V3(0, 0, 0), new V3(0, 1.1f, -1f), "exitOffNavMesh", 5);
            var l2 = Leg80(2, "k2", new V3(0, 1.1f, -1f), new V3(0, 2.2f, -2f), "entryOffNavMesh", 6);
            var l3 = Leg80(3, "k3", new V3(0, 2.2f, -2f), new V3(0, 3.3f, -3f), "entryOffNavMesh", 7);
            var tall = LegChainPolicy.Build(new List<TraversalEdge> { l1, l2, l3 }, x80 => x80.Exit.Y > 3f, out _);
            var single = new TraversalEdge { Id = 9, Kind = EdgeKind.Climb, Class = EdgeClass.VaultClimb, Entry = new V3(0, 0, 0), Exit = new V3(0, 3.3f, -3f), NativeSuccesses = 5, Vault = Climb80(1.05f) };
            Check(tall.Count == 1 && tall[0].Legs.Count == 3 && PublishPolicy.Eligibility(tall[0]) == null && PublishPolicy.Eligibility(single) == "spanImplausible" &&
                  tall[0].Key == "k1+k2+k3",
                "RC175a leg chain: a chain is as plausible as each of its legs (three 1.1 m Climbs; one 3.3 m Climb is not)");
            var m1 = Leg80(1, "m1", new V3(0, 0, 0), new V3(0, 1, -1f), "exitOffNavMesh", 5);
            var m2 = Leg80(2, "m2", new V3(0, 1, -1f), new V3(0, 1.4f, -2f), "entryOffNavMesh", 5);
            var m3 = Leg80(3, "m3", new V3(0, 1.4f, -2f), new V3(0, 1.8f, -3f), "entryOffNavMesh", 5);
            var m4 = Leg80(4, "m4", new V3(0, 1.8f, -3f), new V3(0, 2.2f, -4f), "entryOffNavMesh", 5);
            var m5 = Leg80(5, "m5", new V3(0, 2.2f, -4f), new V3(0, 2.6f, -5f), "entryOffNavMesh", 5);
            var none = LegChainPolicy.Build(new List<TraversalEdge> { m1, m2, m3, m4, m5 }, x80 => x80.Exit.Y > 2.5f, out var r80);
            Check(none.Count == 0 && r80.TryGetValue("tooManyLegs", out int tm) && tm == 1,
                "RC175a leg chain: no chain without an exit on the NavMesh within 4 legs");
        }
        // 80.2 the host builds, validates and prepares them
        {
            string vt80 = hs80.Substring(Math.Max(0, hs80.IndexOf("case Phase.Validating:")), 500);
            string bl80 = Method(hs80, "private static void BuildLegChains()");
            int build = bl80.IndexOf("LegChainPolicy.Build(edges, ExitOnNavMesh, out LegChainRefusals)"), val = bl80.IndexOf("EdgeValidator.Validate(c);"),
                prep = bl80.IndexOf("legsWhy = EdgeValidator.PrepareTrail(leg, approach, out _, out _);"), next = bl80.IndexOf("approach = PrivateLinkPublisher.U(leg.Exit);"),
                add = bl80.IndexOf("edges.Add(c);"), ev = bl80.IndexOf("\"link.legChains\"");
            Check(vt80.Contains("Deduplicate(); BuildLegChains(); ReportValidation();") && build > 0 && build < val && val < prep && prep < next && next < add && add < ev &&
                  bl80.Contains("c.Legs[i].Reason = \"chainLeg\";") && bl80.Contains("c.Legs[i].Reason = reasons[i].Key;") && bl80.Contains("c.Reason = \"legNotReady\";") &&
                  Method(hs80, "private static bool ExitOnNavMesh(TraversalEdge e)").Contains("SamplePosition(exit, out UnityEngine.AI.NavMeshHit hit, 0.6f, UnityEngine.AI.NavMesh.AllAreas) && Mathf.Abs(hit.position.y - exit.y) <= 0.6f") &&
                  ah80.Contains("legChains = global::BotTraversal.CoreV2.Host.CoreV2Host.LegChainSummary()") && tg80.Contains("if (e.Legs != null)"),
                "RC175a leg chain: built after the dedupe, validated as one link, each leg prepared from the previous leg's exit, then published and reported with the edges (link.legChains, summary rc175a)");
        }
        // 80.3 the agent crosses it leg by leg
        {
            string sc80 = Method(ah80, "private bool Scan(float now)"), ct80 = Method(at80, "private bool ContinueTrail(float now, float speed)"), cl80 = Method(at80, "private bool ContinueLeg(float now, float speed)"),
                   bg80 = Method(at80, "private void BeginLegChain(TraversalEdge link)"), cc80 = Method(ah80, "private void ClearCrossing()");
            int credit = ct80.IndexOf("TrailHost.NoteRouteCrossed(Bot, edge, now);"), leg = ct80.IndexOf("if (ContinueLeg(now, speed)) return true;"), route = ct80.IndexOf("return ContinueRoute(now, speed);");
            int crossed = cl80.IndexOf("ChainCrossed(now, \"leg\" + (chainLeg + 1), gap);"), moved = cl80.IndexOf("EdgeId = next.Id; edge = next; edgeClass = next.Class;"), adm = cl80.IndexOf("ChainAdmitted(now, out string denied)");
            Check(sc80.Contains("BeginLegChain(e);") && credit > 0 && credit < leg && leg < route && crossed > 0 && crossed < moved && moved < adm &&
                  cl80.Contains("staging = body; settle = PrivateLinkPublisher.U(next.SettleOut);") && cl80.Contains("if (chainLink == null || chainLeg < 0 || chainLeg + 1 >= chainLink.Legs.Count) return false;") &&
                  bg80.Contains("EdgeId = first.Id; edge = first; edgeClass = first.Class;") && bg80.Contains("settle = PrivateLinkPublisher.U(first.SettleOut);") &&
                  cc80.Contains("EndLegChain();   // RC175a") && ao80.Contains("BeginLegChain(next);   // RC175a"),
                "RC175a leg chain: taken from the route like any link, its first leg runs; at each leg's end the next starts from the body, the bot held; the last rejoins as usual; cleared with the crossing");
            Check(Method(ah80, "private bool StillOnPath(out bool pastStaging)").Contains("id != RouteEdgeId") && Method(ah80, "private bool RouteLeftLink()").Contains("if (at < 0 || id != RouteEdgeId) return true;") &&
                  at80.Contains("PrivateLinkPublisher.TryGetEdge(RouteEdgeId, out _)") && ah80.Contains("(a.EdgeId == edgeId || a.ChainLinkId == edgeId)") &&
                  ah80.Contains("(a.LastCrossedEdge == edgeId || a.LastCrossedChain == edgeId)") && ac80.Contains("GeneralBots.Quarantine(RouteEdgeId, staging);") &&
                  ao80.Contains("edgeClass != EdgeClass.Walk || ChainLinkId >= 0) return;") && ac80.Contains("alt.Legs != null || ChainLinkId >= 0"),
                "RC175a leg chain: the route, the leak exemption and a quarantine know the chain's link; no run-up hand-over or alternate inside a chain");
        }
        // 80.4 a test bot's spawn data
        {
            string ps80 = Method(sp80, "private static bool ProfileSpawn(");
            int set = ps80.IndexOf("bot.SpawnProfileData = profileData;"), group = ps80.IndexOf("return spawner.GetGroupAndSetEnemies(bot, z);"), act = ps80.IndexOf("creator.ActivateBot(profile,");
            Check(set > 0 && set < group && group < act && ps80.Contains("bot.SpawnProfileData == null && profileData != null") && ps80.Contains("group,") &&
                  sp80.Contains("ProfileSpawn(spawner, profile, data, profileData, zone, point,") && sp80.Contains("spawnProfileData = spawnData,   // RC175a") &&
                  !ps80.Contains("WildSpawnType.") && !ps80.Contains("IsBoss"),
                "RC175a spawn: the profile overload's missing BotOwner.SpawnProfileData is set before the group call (SPT reads it for a boss or PMC) - every role, no role list; the timeout trace says whether it was set");
        }
        // 80.5 discovery shape
        Check(DiscoveryShapePolicy.Judge(false, 2, 0, 0.05f, 0) == null && DiscoveryShapePolicy.Judge(true, 2, 0, 0.05f, 0) == "movable" &&
              DiscoveryShapePolicy.Judge(false, 1, 0, 0.05f, 0) == "narrow" && DiscoveryShapePolicy.Judge(false, 2, 1, 0.05f, 0) == "higherBeside" &&
              DiscoveryShapePolicy.Judge(false, 2, 0, 0.13f, 0) == "unevenTop" && DiscoveryShapePolicy.Judge(false, 2, 0, float.NaN, 0) == "unevenTop" &&
              DiscoveryShapePolicy.Judge(false, 2, 0, 0.12f, 1) == "bodyBlocked" &&
              DiscoveryShapePolicy.Clearance("Climb")[2] > DiscoveryShapePolicy.Clearance("Vault")[2] && DiscoveryShapePolicy.ClearancePast("Vault") > DiscoveryShapePolicy.ClearancePast("Climb") &&
              DiscoveryShapePolicy.SideMetres * 2f >= 0.6f - Eps,
            "RC175a discovery: a way over is no loose body, as wide as a body (face 0.3 m to either side), nothing higher beside it, a level top, and room for the body over it (a Climb stands up on it)");
        Check(DiscoveryShapePolicy.PlainUsable(true, 2, 0.4f) && !DiscoveryShapePolicy.PlainUsable(false, 0, 0f) && !DiscoveryShapePolicy.PlainUsable(true, 1, 0f) && !DiscoveryShapePolicy.PlainUsable(true, 2, 0f),
            "RC175a discovery: no plain query between the ends (no segment) is no hypothesis (raid 20261122-094808: complete false, length 0)");
        {
            string po80 = Method(ds80, "private static void ProbeOnce(Player player)");
            int judge = po80.IndexOf("DiscoveryPolicy.Judge("), shape = po80.IndexOf("ObstacleProbe.MeasureShape(in m, plan.Strategy)"), sj = po80.IndexOf("DiscoveryShapePolicy.Judge("),
                build = po80.IndexOf("RescueEdges.Build("), path = po80.IndexOf("NavMesh.CalculatePath(entry, exit, PlainAreas, Path)"), plain = po80.IndexOf("DiscoveryShapePolicy.PlainUsable("),
                cell = po80.IndexOf("Cells.Add(cell);"), add = po80.IndexOf("Hypotheses.Add(h);");
            string ms80 = Method(ar80, "internal static Shape MeasureShape(in ObstacleMeasure m, string strategy)");
            Check(judge > 0 && judge < shape && shape < sj && sj < build && build < path && path < plain && plain < cell && cell < add &&
                  po80.Contains("if (ShapeRefused.Contains(shapeKey)) { Note(\"shapeSeen\"); return; }") && po80.Contains("Note(\"shape:\" + shapeWhy)") &&
                  ms80.Contains("s.Movable = rb != null && !rb.isKinematic;") && ms80.Contains("LayersMaskController.HighPolyWithTerrainMask") &&
                  ms80.Contains("DiscoveryShapePolicy.Clearance(strategy)") && ms80.Contains("DiscoveryShapePolicy.ClearanceLaterals") &&
                  ds80.Contains("shapeChecks = ShapeChecks, shapeRefusals = ShapeRefusals, plainInvalid = PlainInvalid") &&
                  !Method(ar80, "internal static ObstacleMeasure Measure(Vector3 feet, Vector3 way, float reach)").Contains("MeasureShape"),
                "RC175a discovery: the shape is measured only for a probe that passed the judge, before the edge is built; a refused cell and heading is not measured again; the rescue's probe does not use it");
        }
        Check(!rt61.Contains("LegChainPolicy") && !rt61.Contains("DiscoveryShapePolicy") && !rt61.Contains("SpawnProfileData") &&
              !lc80.Contains("Interchange") && !lc80.Contains("bigmap") && !gz80.Contains("Interchange") && !ds80.Contains("Vagon") && !ds80.Contains("sandbag") && !lc80.Contains("crate"),
            "RC175a: the rules name no map, place or object and none lives in FollowerTraversalTestRuntime.cs");
    }
}

Console.WriteLine("RC169 arbiter/admission/drop: " + checks.Count + " checks, " + sequences + " ladder sequences, worst " + Math.Round(worst, 3) + " s");
File.WriteAllText(args.Length > 0 ? args[0] : "rc169.json", JsonSerializer.Serialize(new
{
    passed = true, checks = checks.Count, ladderSequences = sequences, ladderWorstSeconds = Math.Round(worst, 3), ladderWorstPath = worstPath,
    ladderFinals = finals, ladderResolved = resolvedRuns, ladderRoutedAround = immediateEnds, ladderAtDeadline = deadlineEnds,
    cases = checks.Distinct().Take(400).ToArray(), physicsSimulated = false,
    vaultEntrySimulations = vaultSims, vaultEntryInjected = vaultSimInjected, vaultEntryCorrections = vaultSimCorrections, vaultEntryWorstSeconds = Math.Round(vaultSimWorst, 2),
    scope = "RC169 + RC169b (lane clearance, Recover holds the link, path change in line, per-place queue allowance, handoff gap, test-tool body spacing) + RC169c (forced re-path, look-back guard, entry-level admission, Walk doors) + RC169d (door approach and hands-off, door timeout retried, raw-end WalkThrough import, per-edge link log) + RC169e (Walk slides bounded to the line, exit-side completion, Walk -> Drop chain links, queue enrolment with the same-chain step, link hint from the camera, validator details, Walk failure trace) + RC169f (Walk executor follows the learned lane: entry first, gates at sharp vertices) + RC169g (Queue / Approach walk NavMesh corners, wait spots on the arrival route, reachable without a detour) + RC169h (F12 per-link sweep: filter, start and target points, per-link G1 book, simulated sweep, pins) + RC170 (Vault / Climb executor: entry rules at every boundary, lateral tolerance from the obstacle bounds, injection outcome, landing, importer and publish gate, simulated entries from 8 starts at 60 / 30 / 20 fps, injection order and single call site pins; Walk precision gait: braking distance, precision rule, next lane bend) + RC170b (Adaptive Bot Culling exemption for test bots and bots in a traversal, late install of the ABPS / ORBIT guards, culling telemetry) + RC170c (direct body turns with a simulated turn at 20 - 144 fps, lead-in facing, Climb dismount, sweep plan-first single placement and at-once give-up, entry line behind a wall, ORBIT Ghost Mode sleep through its API) + RC170d (sweep forces a new path and starts only with the link ahead, idle scan memory, closer start points, deferred run end while the agent crosses, doors on Vault / Climb links before the injection) + RC170e (learning hygiene: skill evidence, quarantine rules, one Vault / Climb link per crossing, Core v2 outcome ledger outside Data/Learning; doors kept open with EFT's LastOpenByBotTime, closing leaf waited for, open gate found by its door link, facing and sprint off before the interaction) + RC170f (sweep holds the parallel Vault / Climb neighbours of the link under test, landing timeout on rubble settles, filtered records in the hint) + RC170g (link numbers kept from raid to raid by ExperienceKey, link hint lists every class, sweep says why an asked number is not swept): failure ladder (exhaustive, simulated clock), arbiter tickets and episodes, portal admission with 2-6 simulated bots, wait spots, Drop executor rules, Queue/Approach/Recover, forced-failure tool, static pins + RC170h (sweep placement stops the last path and checks drift, Drop twin held, door interaction from a standing body with BotMover paused) + RC170i (door hands: EFT's hand gate before the request, sprint kept off, LayHand started again once) + RC170j (door hands: weapon animator state logged, EFT's hand steps taken directly when only its weapon-idle check fails) + RC171 (Jump executor: takeoff window at every boundary, gait rules, lead-in and corrections, landing verdicts, arbiter causes, simulated run-ups at 20 - 144 fps, importer and publish gate, sweep and neighbour hold, single TryJump call site, telemetry) + RC171b (PIT admitted by its follower contract for any plain release version, PIT 1.1.2 GoToByWay Follow paths guarded, PIT's own gait hysteresis respected, collision yields on stairs, Jump standing run-up / takeover before it / raised landing, sweep competitor holds) + RC171c (yield past a bare legacy terminal recovery latch under Follow, Jump run-up onto a learned Walk lane, Sprint wait from facing and run-up again, far-side and sooner landings with the body walking on) + RC171d (learning intake gate on the legacy learner: crouch records that are not passages, stairs and floor the NavMesh walks; raid-start audit setting flagged WalkThroughs aside, report under Data/CoreV2, Core v2 not publishing them) + RC171e (stair DropDowns held from the legacy follower for the raid through its quarantine check, a steep NavMesh segment keeps a ledge record) + RC171f (the standing body checked along the walked lane, not the straight line) + RC171g (a crouch passage only where a standing body also hits something along the NavMesh path; kept demonstrations and kept crouch passages say why) + RC171h (crouch gait: pose rules, gate and lost-pose limits, simulated crouch walks at 20 - 144 fps, area 26 and the crouch class bit, cost and cooldown slot, pose guard and restore on every release path, F12 forced crouch mode) + RC171i (the legacy follower crouch held by the pose guard with a simulated standing writer at 20 - 144 fps; a Climb commitment takes the player's crossing recorded under a shadow / fresh candidate of its proven edge) + RC172a (trail-first following: the cursor, owed demonstrations, the skip rule, the decision table, chain steps and the lane back to the NavMesh, temporary edges through the importer, a simulated follower over the Interchange box chain, F12 FollowPlayer, read-only trail bridge) + RC172a2 (confined Climb start, turn in place, stand-in follow target, skip reaches the player, chain head, staging partial, waits at target, one release identity) + RC172a3 (futile demonstrations retired, route crossings credited, trail failures do not cool the class, mover stopped after staging) + RC172b (PIT followers on Core v2: ownership per raid, call-site classes, PIT follower policy, BT route guard, watchdog / moving chase / yield / entry wiring) + RC172b2 (links bound to the route being issued, a follower's leak bound to that follower, agents with the links off, hand-back after a route, the stalled trail step, a fight no hold and its own moves over the links, partial plain path chase, owner log and in-raid F12 change) + RC172b3 (no cooldown for a follower, nearest-NavMesh rescue, Walk lanes start at the body, in-lane resume, pose re-gate, near and stranded staging, Vault / Climb run-in approach, the line: closer first and waits in place) + RC172c (Core v2 learning store: kept crossings, merge at import, the publish gate with Core v2 proofs) + RC172c2 (approach facing the link, travel look held while the engine owns the body, landing and settle facing, place-keyed candidates) + RC172c3 (lane back drops the trail points the body already passed, a landing that rests by the settle point ends, a Vault follows one body behind) + RC172c4 (Approach and wait-spot walks release sprint, the waiting bot looks along the link) + RC172c5 (same-place links share one admission line, no wait in the own run-in, the agent's teleport is not a leak) + RC172c6 (a grant still walking in goes to the waiting bot closer to the staging point) + RC173 (general bots: AllNonPit scope, eligibility, link visibility, SAIN / ORBIT hooks found by shape with no version pinned, no teleport, stranding quarantine, leak bound to the bot; a waiter keeps out of another crossing link's lead-in lane and stops sprinting) + RC173b (ORBIT's own routes for the general bots: the schedule hook and the route state found by shape, the queued job's CalculatePath given the bot's links, a simulated queue of 11 ORBIT queries, hand-back past the link on ORBIT's route, v2.general.summary, the hooks event per raid, crouch links for general bots) + RC173c (look guard for a held general bot with a simulated ORBIT route look at 60 fps, the reasons a bot is not a general bot) + RC173g (chain steps landed only at their end's height, a Walk hands over before the run-up link it ends past, lead-in walk-backs face the link) + RC173h (teleport guard: BotMover re-anchored, pull-backs undone, regroup spots checked, trail cursor to the player; teammates take one way; Jump hand-over at the run-up; drop progress only when falling; same-way published links; followers exempt from bot culling) + RC173i (Exit steady by the settle point, chain steps ask their line, the same link's lead-in kept clear with a class length and wait spots past it, the 1.2 x + 2 m skip rule, run-facing for running followers, the per-frame movement-quality record) + RC173j (measured vertical speed for landings and Exit, landing by the settle point ends at once, landed Drop keeps the axis, inside-drop arrival, Jump run-up approach point, run-in point when staging is short of 1.05 m, lane hairpins dropped and gates passed on the outgoing leg, turn meter and circling / teleport / bounce quality verdicts) + RC173k (a Walk step passed when the body already stands at the later step's start, action-state frames left out of the turn meters, public TraversalApi v1: queries, events once per crossing, Suppress through the roster / PIT holds / general bots) + RC173l (a Drop never sprints and stands once landed past its settle point, a lower landing on the way is finished there, a leader off the map stops the followers, TraversalApi v2: simple and full external movers with Suspend / Resume once per crossing, routes read before ORBIT and BotMover, faults disable the registration) + RC173m (a body inside a Walk passage starts there, a recovery retry that reaches the line ends there, the time another bot crosses is not counted toward the queue hard limit) + RC173n (Jump run-up clearance: the run-up zone, waiters past it or stepped back / aside, a passage held at its entry while the Jump at its exit is busy and crossed one at a time, a Vault / Climb stand-in from the ladder and from the line, the trail step moved to the stand-in) + RC173o (a bot back in line gives its crossing grant back, the line behind a crossing or a run-up hold moves, a Drop body below the lip is on the exit side and never teleported back up) + RC173p (a passage into a Sprint jump is run at a sprint, a passage into a Vault / Climb brakes for the run-in, the hand-over knows the link's gait) + RC173q (a first in line blocked by a teammate waiting behind gives it the turn, the watchdog leaves a waiting bot whose line moves to the agent) + RC173r (a body behind never blocks the staging point, a link waits while a teammate waits on its exit, the sprint guard) + RC173s (forward-only Jump: no walk-back, Run takeoff, stand-in first when out of range, in-place Jump / Drop starts, one line for one passage) + RC173t (no step back inside a composed Walk lane, a route hand-over chains into its run-up link) + RC173u (a suspended API mover's own Player.Move writes refused and the mover disabled, TraversalApi v3 IsPostureHeld, the agent scheduler, QuestingBots / LootingBots call shapes) + RC173v (the watchdog waits while a follower's own AI drives it, the scheduler scans near a link every 0.1 s, Core v2 compiled ahead of the first crossing, a general bot's leak context) + RC173w (other mods' types by full name without a type scan, a trail step given back while the follower's own AI drives it, the crowd write rules for Core v2 PIT followers and no way through a standing player, EFT's injection timed, the leak's last-scan route) + RC173x (Approach progress on the route or the straight line, a group-yield path walks off a body it starts on, the plugin update's hosts / scan / raid start measured with the worst frame split, the slowest tick's section) + RC173y (a waiter behind a Walk / Drop holder stays out of the lead-in rule, a teammate's chase over the links counts for the teammate rule, the Execute entry's parts and first use timed, the raid start split) + RC173z (a grant given up to a closer bot carries the turn, a line stops handing its grant over after 4 hand-overs without a crossing, the door links found at the raid start) + RC173z1 (Core v2's own files written on a worker thread in play, the first crossing result named and the JIT warm-up started before any raid) + RC174 (zero-shot rescue: obstacle signature, template library with the legacy prior, generalizer score and refusals, the rescue edge and its candidate, the ladder's rescue steps; edge confidence and the trusted cost; the NavMesh fingerprint, change rules and watch file) + RC174a (the rescue probe from the failed edge's entry, no face no rescue, F12 test tools 18 rescue first, the first probe at the raid start, GC and host parts in the perf log) + RC174b (a thin face's top from the rising rays, 21 face rays, a plan that failed twice not offered again, the last summary at the file's close, the test tools' own parts) + RC174c (the warm-up turns until a face is seen, the rescue start's parts named, a test bot's profile and spawn in different frames) + RC175 (automatic discovery kept as hypotheses, a spawn that never called back traced, the warm-up on to a planned face, the arbiter's parts) + RC175a (leg-chain links crossed leg by leg, discovery shape rules and no-plain-query refusal, a test bot's missing spawn data set before the group call)"
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC169 checks");

sealed class Check68 { }
sealed class Check69 { }
sealed class Check70 { }
sealed class Check71 { }
sealed class Check72 { }
sealed class Check73 { }
sealed class Check74 { }
sealed class Check75 { }
sealed class Check76 { }
sealed class Check77 { }
sealed class Check78 { }
sealed class Check79 { }
sealed class Check80 { }
