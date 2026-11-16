#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC169h: F12 "link sweep". One test bot is placed on the entry side of every published Walk / Drop link in turn
    /// (several attempts each, nearest link first), sent to a point just past the link's end with the ordinary
    /// Native target call, and the result of each attempt is read from the agent's own crossing notes. The result of
    /// every link stands on its own (event test.sweep.edge) so the G1 gate can be filled from one session. Test bots
    /// only (they are the only bots the tools may teleport); PIT followers and other bots are never touched.
    /// No agent rule changes here: the sweep places, sends, waits and counts.
    /// </summary>
    internal static class TestLinkSweep
    {
        private enum Phase { Idle, Between, Placing, Running }

        private static Phase phase = Phase.Idle;
        private static BotOwner bot;
        private static LinkSweepPolicy.SweepBook book;
        private static LinkSweepPolicy.EdgeStats current;
        private static int attempt, startCursor, targetCursor;
        private static float phaseAt, runStartedAt, attemptStartedAt;
        private static Vector3 placedAt, target;
        private static readonly List<int> RouteScratch = new List<int>();
        private static readonly List<TraversalEdge> Scratch = new List<TraversalEdge>();
        private static bool cancelling;
        private static bool hasPending;
        private static SweepOutcome pendingOutcome;
        private static string pendingReason;
        private static int ended;
        private static float sweepStartedAt;
        // RC170d: a run that "arrived" while the agent was still crossing the link under test
        private static string deferredRun;
        private static float deferredAt;
        internal static int RunEndsDeferred, RunEndsDeferredResolved, RoutesBehindLink;
        internal static bool Active => phase != Phase.Idle;
        internal static string BotId => bot?.ProfileId;

        internal static void Reset()
        {
            if (phase != Phase.Idle) Stop("raidReset");
            book = null; current = null; bot = null;
        }

        // ---------------- start / stop ----------------

        /// <summary>The key: stop a running sweep, otherwise start one with the F12 options.</summary>
        internal static void Toggle(List<BotOwner> selected)
        {
            if (Active) { Stop("keyStop"); return; }
            string off = TestToolsHost.LinksOffReason();
            if (off != null) { TestToolsHost.Notify("Sweep: links are off (" + off + ").", true); return; }
            BotOwner pick = null;
            foreach (BotOwner b in selected) if (b != null && !b.IsDead && TestBotRoster.IsTest(b)) { pick = b; break; }
            if (pick == null) { TestToolsHost.Notify("Sweep: no test bot (spawn one first; 07 Apply To picks it).", true); return; }
            if (!BotMoverAdapter.TryPosition(pick, out Vector3 at)) { TestToolsHost.Notify("Sweep: the test bot has no position yet.", true); return; }

            var options = TestToolsHost.Options;
            int attempts = options.SweepAttempts != null ? options.SweepAttempts.Value : LinkSweepPolicy.DefaultAttempts;
            LinkSweepPolicy.Filter filter = LinkSweepPolicy.ParseFilter(options.SweepEdges != null ? options.SweepEdges.Value : "");
            PrivateLinkPublisher.All(Scratch);
            var ids = new List<TraversalEdge>();
            var skipped = new Dictionary<string, int>();
            foreach (TraversalEdge e in Scratch)
            {
                if (!LinkSweepPolicy.Matches(filter, e.Id, (int)e.Class)) continue;
                if (!LinkSweepPolicy.Executable((int)e.Class)) { string k = e.Class.ToString(); skipped[k] = skipped.TryGetValue(k, out int n) ? n + 1 : 1; continue; }
                ids.Add(e);
            }
            if (ids.Count == 0) { TestToolsHost.Notify("Sweep: no testable link matches '" + filter.Text + "' (Walk, Drop, Vault, Climb and Jump)." + WhyNotSwept(filter), true); return; }
            var xs = new float[ids.Count]; var zs = new float[ids.Count];
            for (int i = 0; i < ids.Count; i++) { xs[i] = ids[i].StagingIn.X; zs[i] = ids[i].StagingIn.Z; }
            int[] order = LinkSweepPolicy.OrderNearest(xs, zs, at.x, at.z);
            var orderedIds = new List<int>(); var orderedClasses = new List<int>();
            foreach (int i in order) { orderedIds.Add(ids[i].Id); orderedClasses.Add((int)ids[i].Class); }
            book = new LinkSweepPolicy.SweepBook(orderedIds, orderedClasses, attempts);
            bot = pick; current = null; attempt = 0; ended = 0; hasPending = false; cancelling = false;
            PlanQueries = PlanTeleports = 0;   // RC170c
            RunEndsDeferred = RunEndsDeferredResolved = RoutesBehindLink = 0; deferredRun = null;   // RC170d
            AttemptsWithHolds = HeldTotal = 0; HeldNow.Clear();   // RC170f
            CompetitorHolds = AttemptsWithCompetitors = RoutedAfterCompetitorHold = 0; CompetitorsNow.Clear();   // RC171b
            PlaceStops = PlaceDrifted = PlaceRetries = 0;          // RC170h
            sweepStartedAt = Time.time;
            phase = Phase.Between; phaseAt = Time.time;
            TestBotTargets.Cancel(pick.ProfileId, "sweepStart");
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.sweep.start", pick, new
            {
                attempts, filter = filter.Text, planned = orderedIds.Count, perAttempt = "place on the entry side, Native target past the end",
                notTestable = skipped, ids = orderedIds, estimateMinutes = Math.Round(orderedIds.Count * attempts * 18f / 60f, 0)
            });
            TestToolsHost.Notify("Sweep started: " + orderedIds.Count + " links x " + attempts + " attempts (about " + Math.Round(orderedIds.Count * attempts * 18f / 60f, 0) +
                                 " min). Press the key again to stop.", false);
        }

        /// <summary>
        /// RC170g: why the numbers asked for are not swept (raid 20261115-135430: "122" found nothing and did not say
        /// that #122 was an unpublished record there, "tooFewNativeSuccesses"). Asked numbers only, at most four.
        /// </summary>
        private static string WhyNotSwept(LinkSweepPolicy.Filter filter)
        {
            var parts = new List<string>();
            foreach (int id in filter.Ids)
            {
                if (parts.Count >= 4) break;
                TraversalEdge found = null;
                foreach (TraversalEdge e in global::BotTraversal.CoreV2.Host.CoreV2Host.ImportedEdges) if (e.Id == id) { found = e; break; }
                parts.Add(LinkSweepPolicy.NotSweptReason(id, found != null, found != null && PrivateLinkPublisher.TryGetEdge(id, out _),
                    found?.Kind.ToString(), found != null ? (int)found.Class : -1, found?.Reason));
            }
            return parts.Count == 0 ? "" : " " + string.Join("; ", parts.ToArray());
        }

        internal static void Stop(string reason)
        {
            if (phase == Phase.Idle) return;
            cancelling = true;
            if (bot != null) TestBotTargets.Cancel(bot.ProfileId, "sweepStop");
            cancelling = false;
            Finish(reason);
        }

        private static void Finish(string reason)
        {
            ReleaseHolds("sweep:" + reason);   // RC170f
            if (book != null)
            {
                var verdicts = book.Verdicts();
                var perClass = new Dictionary<string, Dictionary<string, int>>();
                var failing = new List<object>();
                var unverified = new List<object>();
                foreach (var e in book.Edges)
                {
                    string cls = ((EdgeClass)e.Class).ToString();
                    if (!perClass.TryGetValue(cls, out var d)) perClass[cls] = d = new Dictionary<string, int> { { "pass", 0 }, { "fail", 0 }, { "unverified", 0 } };
                    d[e.Verdict()]++;
                    if (e.Verdict() == "fail") failing.Add(new { id = e.Id, crossed = e.Crossed, partial = e.Partial, failed = e.Failed, reasons = e.Reasons });
                    else if (e.Verdict() == "unverified") unverified.Add(new { id = e.Id, counted = e.Counted, notUsed = e.LinkNotUsed, unrouted = e.Unrouted, giveUp = e.GiveUpReason });
                }
                Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.sweep.done", bot, new
                {
                    reason, links = book.Total, finished = book.Done, pass = verdicts["pass"], fail = verdicts["fail"], unverified = verdicts["unverified"],
                    attempts = ended, seconds = Math.Round(Time.time - sweepStartedAt, 0), perClass, failing, unverifiedLinks = unverified,
                    planQueries = PlanQueries, planTeleports = PlanTeleports,   // RC170c: at most one teleport per attempt
                    runEndsDeferred = RunEndsDeferred, runEndsDeferredResolved = RunEndsDeferredResolved, routesBehindLink = RoutesBehindLink,   // RC170d
                    attemptsWithHolds = AttemptsWithHolds, heldTotal = HeldTotal, holdReaddFailures = PrivateLinkPublisher.HoldReaddFailures,   // RC170f
                    competitorHolds = CompetitorHolds, attemptsWithCompetitors = AttemptsWithCompetitors, routedAfterCompetitorHold = RoutedAfterCompetitorHold,   // RC171b
                    placeStops = PlaceStops, placeDrifted = PlaceDrifted, placeRetries = PlaceRetries   // RC170h
                });
                TestToolsHost.Notify("Sweep " + reason + ": " + verdicts["pass"] + " pass, " + verdicts["fail"] + " fail, " + verdicts["unverified"] + " unverified of " + book.Total + " links.", verdicts["fail"] > 0);
            }
            phase = Phase.Idle; current = null;
        }

        // ---------------- the loop ----------------

        internal static void Tick(float now)
        {
            if (phase == Phase.Idle) return;
            if (bot == null || bot.IsDead || !TestBotRoster.IsTest(bot)) { Stop("botGone"); return; }
            string off = TestToolsHost.LinksOffReason();
            if (off != null) { Stop("linksOff:" + off); return; }
            switch (phase)
            {
                case Phase.Between: TickBetween(now); break;
                case Phase.Placing: TickPlacing(now); break;
                case Phase.Running: TickRunning(now); break;
            }
        }

        private static void TickBetween(float now)
        {
            if (now < phaseAt + LinkSweepPolicy.BetweenSeconds) return;
            if (AgentHost.IsBusy(bot) && now < phaseAt + LinkSweepPolicy.BetweenSeconds + LinkSweepPolicy.BusyWaitSeconds) return;   // the agent finishes its last crossing
            if (!book.Next(out current, out attempt)) { Finish("complete"); return; }
            if (!PrivateLinkPublisher.TryGetEdge(current.Id, out TraversalEdge edge))
            {
                book.GiveUp("revoked");
                Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.sweep.edge", bot, EdgeSummary(current));
                return;
            }
            AgentHost.ResetForSweep(bot);          // cooldowns and the arbiter's ladder of the last attempt do not carry over
            startCursor = 0; targetCursor = 0;
            attemptStartedAt = now;
            RouteScratch.Clear();
            teleportedThisAttempt = false;
            placeRetries = 0; lastDrift = 0f;   // RC170h
            attemptSerial++;                    // RC171b
            HoldNeighbours(edge);   // RC170f: the route can only use the link under test
            if (!PlanAndPlace(edge, now, out string why)) { EndAttempt(SweepOutcome.Unrouted, why, now); return; }
            phase = Phase.Placing; phaseAt = now;
        }

        // RC170f: the neighbours held off the NavMesh for the current attempt
        private static readonly List<int> HeldNow = new List<int>();
        private static readonly List<TraversalEdge> HoldScratch = new List<TraversalEdge>();
        internal static int AttemptsWithHolds, HeldTotal;

        /// <summary>RC170f: hold the parallel Vault / Climb neighbours of the link under test (RC171: Jump too; LinkSweepPolicy.HoldsNeighbour).</summary>
        private static void HoldNeighbours(TraversalEdge edge)
        {
            ReleaseHolds("nextAttempt");
            Vector3 s = PrivateLinkPublisher.U(edge.StagingIn), e = PrivateLinkPublisher.U(edge.SettleOut);
            Vector3 axis = e - s; axis.y = 0f;
            if (axis.sqrMagnitude < 1e-4f) return;
            axis.Normalize();
            PrivateLinkPublisher.All(HoldScratch);
            foreach (TraversalEdge o in HoldScratch)
            {
                if (o.Id == edge.Id) continue;
                Vector3 os = PrivateLinkPublisher.U(o.StagingIn), oe = PrivateLinkPublisher.U(o.SettleOut);
                Vector3 oa = oe - os; oa.y = 0f;
                float dot = oa.sqrMagnitude < 1e-4f ? 0f : Vector3.Dot(axis, oa.normalized);
                if (!LinkSweepPolicy.HoldsNeighbour((int)edge.Class, (int)o.Class, Vector3.Distance(s, os), Vector3.Distance(e, oe), dot)) continue;
                if (PrivateLinkPublisher.Hold(o.Id)) HeldNow.Add(o.Id);
            }
            if (HeldNow.Count > 0) { AttemptsWithHolds++; HeldTotal += HeldNow.Count; }
        }

        private static void ReleaseHolds(string why)
        {
            CompetitorsNow.Clear();
            if (HeldNow.Count == 0 && PrivateLinkPublisher.HeldCount == 0) return;
            PrivateLinkPublisher.ReleaseHeld(why);
            HeldNow.Clear();
        }

        // RC171b: links the planned route took instead of the one under test, held for this attempt
        private static readonly List<int> CompetitorsNow = new List<int>();
        internal static int CompetitorHolds, AttemptsWithCompetitors, RoutedAfterCompetitorHold;

        /// <summary>
        /// RC171b: hold the links of the planned route that compete with the link under test (LinkSweepPolicy.HoldsCompetitor).
        /// True when at least one was held (the caller plans the same route again).
        /// </summary>
        private static bool HoldCompetitors(TraversalEdge edge)
        {
            Vector3 s = PrivateLinkPublisher.U(edge.StagingIn), e = PrivateLinkPublisher.U(edge.SettleOut);
            bool any = false;
            foreach (int id in RouteScratch)
            {
                if (id == edge.Id || HeldNow.Contains(id)) continue;
                if (!PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge o)) continue;
                float entry = Vector3.Distance(s, PrivateLinkPublisher.U(o.StagingIn)), exit = Vector3.Distance(e, PrivateLinkPublisher.U(o.SettleOut));
                if (!LinkSweepPolicy.HoldsCompetitor((int)edge.Class, (int)o.Class, entry, exit)) continue;
                if (!PrivateLinkPublisher.Hold(id)) continue;
                HeldNow.Add(id); CompetitorsNow.Add(id); CompetitorHolds++; HeldTotal++;
                any = true;
            }
            if (any && competitorAttemptMark != attemptSerial) { competitorAttemptMark = attemptSerial; AttemptsWithCompetitors++; }
            return any;
        }

        private static int attemptSerial, competitorAttemptMark = -1;

        private static readonly NavMeshPath PlanPath = new NavMeshPath();
        internal static int PlanQueries, PlanTeleports;
        private static bool teleportedThisAttempt;
        // RC170h: the placement holds still (the last path stopped) and is checked before the target is sent
        private static int placeRetries;
        private static float lastDrift;
        internal static int PlaceStops, PlaceDrifted, PlaceRetries;

        /// <summary>
        /// RC170c: choose the start point (entry side, reachable without a detour, not on another body) and the target
        /// whose route uses the link BEFORE moving the bot - BT's scoped query with the areas the run will see. One
        /// teleport per attempt. Until RC170c the bot was teleported to each start candidate in turn and the route was
        /// checked after each (raid 20261113-214038: 148 attempts, 70 unrouted, the bot jumping between up to 7 points).
        /// </summary>
        private static bool PlanAndPlace(TraversalEdge edge, float now, out string why)
        {
            why = "noStartPoint";
            Vector3 staging = PrivateLinkPublisher.U(edge.StagingIn), settle = PrivateLinkPublisher.U(edge.SettleOut);
            placedAt = staging; target = settle;   // RC170d: an unplaced attempt reports this link, not the last placement
            Vector3 axis = settle - staging; axis.y = 0f;
            int plain = NavMesh.AllAreas & ~LinkRules.AllAreasMask;
            int areas = AgentHost.SweepPlanAreas();
            if (areas == 0) { why = "linksOff"; return false; }
            for (startCursor = 0; startCursor < LinkSweepPolicy.StartCandidateCount; startCursor++)
            {
                LinkSweepPolicy.StartOffset(startCursor, axis.x, axis.z, out float dx, out float dz);
                Vector3 want = new Vector3(staging.x + dx, staging.y, staging.z + dz);
                if (!NavMesh.SamplePosition(want, out NavMeshHit hit, 0.6f, plain) || Mathf.Abs(hit.position.y - staging.y) > 1.5f) continue;
                if (WaitSpotPlanner.Reach(staging, hit.position) != null) continue;    // a wall or a gap between: not "behind the entry"
                if (!TestBodySpacing.TryFreePoint(bot, hit.position, TestToolsPolicy.TeleportClearanceMetres, now, out Vector3 free)) continue;
                why = "routeDoesNotUseLink";
                int competitorRounds = 0;   // RC171b
                for (targetCursor = 0; targetCursor < LinkSweepPolicy.TargetCandidateCount; targetCursor++)
                {
                    LinkSweepPolicy.TargetOffset(targetCursor, axis.x, axis.z, out float tx, out float tz);
                    Vector3 wantTarget = new Vector3(settle.x + tx, settle.y, settle.z + tz);
                    if (!NavMesh.SamplePosition(wantTarget, out NavMeshHit th, 1.0f, plain) || Mathf.Abs(th.position.y - settle.y) > 1.5f) continue;
                    bool ok;
                    PlanQueries++;
                    using (NavQueryObserver.Scope(areas)) ok = NavMesh.CalculatePath(free, th.position, NavMesh.AllAreas, PlanPath);
                    if (!ok || PlanPath.status == NavMeshPathStatus.PathInvalid) continue;
                    PrivateLinkPublisher.LinksUsed(PlanPath.corners, RouteScratch);
                    if (!RouteScratch.Contains(current.Id))
                    {
                        // RC171b: the route crosses by another link: hold it and plan the same target again
                        if (competitorRounds < LinkSweepPolicy.MaxCompetitorRounds && HoldCompetitors(edge)) { competitorRounds++; targetCursor--; }
                        continue;
                    }
                    if (CompetitorsNow.Count > 0) RoutedAfterCompetitorHold++;
                    try
                    {
                        TestBotTargets.Cancel(bot.ProfileId, "sweepPlace");
                        bot.Mover.Teleport(free);
                        BotMoverAdapter.Relink(bot, out _);
                        BotMoverAdapter.MarkNotMoving(bot);
                        StopOldPath();   // RC170h: the last attempt's path would walk the body on from here
                    }
                    catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][Sweep] teleport failed: " + e.GetType().Name); why = "teleportFailed"; return false; }
                    PlanTeleports++; teleportedThisAttempt = true;
                    TestBodySpacing.NotePending(free, now, 3f);
                    placedAt = free; target = th.position;
                    startCursor++;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// RC170h: stop BotMover's path after the placement teleport, as EFT's own BotMover.Stop does (IsMoving off, the
        /// path controller stopped). Without it the body walked the last attempt's corners for the whole 0.8 s wait
        /// (raid 20261115-192106: median 1.9 m, #15 through the wall). The agent's look-back watch belongs to the last
        /// crossing and is dropped (68 look-backs right after a placement, all false).
        /// </summary>
        private static void StopOldPath()
        {
            try { using (TestBotMotionGuard.Issue()) bot.Mover?.Stop(); PlaceStops++; } catch { }
            AgentHost.ForgetLookBack(bot);
        }

        private static void TickPlacing(float now)
        {
            if (now < phaseAt + LinkSweepPolicy.PlaceWaitSeconds) return;
            if (!PrivateLinkPublisher.TryGetEdge(current.Id, out TraversalEdge edge)) { EndAttempt(SweepOutcome.Unrouted, "revoked", now); return; }
            // RC170h: the route is computed from where the body is: it must still be where it was placed
            if (BotMoverAdapter.TryPosition(bot, out Vector3 at))
            {
                Vector3 d = at - placedAt; d.y = 0f;
                lastDrift = d.magnitude;
                if (LinkSweepPolicy.Drifted(lastDrift))
                {
                    PlaceDrifted++;
                    if (placeRetries < LinkSweepPolicy.MaxPlaceRetries)
                    {
                        placeRetries++; PlaceRetries++;
                        try { bot.Mover.Teleport(placedAt); BotMoverAdapter.Relink(bot, out _); BotMoverAdapter.MarkNotMoving(bot); } catch { }
                        StopOldPath();
                        phaseAt = now;
                        return;
                    }
                    EndAttempt(SweepOutcome.Unrouted, "placementDrifted", now);
                    return;
                }
            }
            var mode = TestToolsHost.Options.TargetMode.Value == TestTargetMode.Orbit ? TestTargetMode.Native : TestToolsHost.Options.TargetMode.Value;
            cancelling = true;
            // RC170d: force - every attempt goes to the same target; without it BotMover kept the last attempt's path
            // (BotPathController.IsSameWay) with its corner index already past the link: the agent's scan found no
            // link ahead and BotMover snapped the body across (raid 20261114-100923: 14 idle "LinkNotUsed")
            string error = TestBotTargets.SetTarget(bot, target, mode, now, true);
            cancelling = false;
            string why = error != null ? "issue:" + error : "issuedRouteDiffers";
            if (error == null)
            {
                TestBotTargets.RouteLinks(bot, RouteScratch);
                if (RouteScratch.Contains(current.Id))
                {
                    if (LinkAhead(current.Id))
                    {
                        phase = Phase.Running; runStartedAt = now; hasPending = false; deferredRun = null;
                        AgentHost.ForgetScan(bot);   // RC170d: the new path is scanned even if it looks like the last one
                        return;
                    }
                    why = "issuedRouteBehindLink"; RoutesBehindLink++;
                }
                cancelling = true; TestBotTargets.Cancel(bot.ProfileId, "sweepRouteMissing"); cancelling = false;
            }
            // the planned route was not the one BotMover took: no second teleport, the attempt is unrouted
            EndAttempt(SweepOutcome.Unrouted, why, now);
        }

        /// <summary>RC170d: the link lies ahead of the mover's current corner (not only somewhere on its corner list).</summary>
        private static bool LinkAhead(int id)
        {
            if (!BotMoverAdapter.TryGetPath(bot, out _, out Vector3[] corners, out int index) || corners == null) return true;   // no path to read: as before
            int from = Math.Max(0, index - 1);
            if (from >= corners.Length - 1) return false;
            var ahead = new Vector3[corners.Length - from];
            Array.Copy(corners, from, ahead, 0, ahead.Length);
            var ids = new List<int>(4);
            PrivateLinkPublisher.LinksUsed(ahead, ids);
            return ids.Contains(id);
        }

        private static void TickRunning(float now)
        {
            if (hasPending)
            {
                cancelling = true; TestBotTargets.Cancel(bot.ProfileId, "sweep:" + pendingOutcome); cancelling = false;
                if (deferredRun != null) RunEndsDeferredResolved++;   // RC170d: the agent's note came after the run's end
                EndAttempt(pendingOutcome, pendingReason, now);
                return;
            }
            if (deferredRun != null)
            {
                // RC170d: the run arrived while the agent crossed the link; its own note decides (OnCrossing above)
                if (AgentHost.BusyEdge(bot) != current.Id)
                {
                    pendingOutcome = SweepOutcome.LinkNotUsed; pendingReason = "run:" + deferredRun + ":afterAgent";
                    EndAttempt(pendingOutcome, pendingReason, now);
                    return;
                }
                if (now - deferredAt > LinkSweepPolicy.DeferredRunSeconds)
                {
                    cancelling = true; TestBotTargets.Cancel(bot.ProfileId, "sweepAgentStillBusy"); cancelling = false;
                    EndAttempt(SweepOutcome.Failed, "agentStillBusy:" + (AgentHost.StateOf(bot) ?? "noAgent"), now);
                    return;
                }
                return;
            }
            if (now - runStartedAt > LinkSweepPolicy.AttemptTimeoutSeconds)
            {
                cancelling = true; TestBotTargets.Cancel(bot.ProfileId, "sweepTimeout"); cancelling = false;
                EndAttempt(SweepOutcome.Failed, "sweepTimeout:" + (AgentHost.StateOf(bot) ?? "noAgent"), now);
            }
        }

        private static void EndAttempt(SweepOutcome outcome, string reason, float now)
        {
            float seconds = now - attemptStartedAt;
            ended++;
            string deferred = deferredRun;
            deferredRun = null;   // RC170d
            Vector3 p = BotMoverAdapter.TryPosition(bot, out Vector3 body) ? body : placedAt;
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.sweep.attempt", bot, new
            {
                edgeId = current.Id, cls = ((EdgeClass)current.Class).ToString(), attempt, outcome = outcome.ToString(), reason,
                seconds = Math.Round(seconds, 1), startCandidate = startCursor - 1, start = V(placedAt), target = V(target), end = V(p),
                route = RouteScratch.ToArray(), agent = AgentHost.StateOf(bot),
                teleported = teleportedThisAttempt,   // RC170c: false = the attempt ended before any placement
                runEndDeferred = deferred != null,     // RC170d: the run arrived first, the agent's note decided
                held = HeldNow.ToArray(),              // RC170f: neighbours held off the NavMesh for this attempt
                competitors = CompetitorsNow.ToArray(),   // RC171b: links the route took instead, held and re-planned
                drift = Math.Round(lastDrift, 2), placeRetries   // RC170h: body moved between placement and target
            });
            ReleaseHolds("attemptEnd");
            bool last = book.Record(outcome, reason, seconds);
            if (last) Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.sweep.edge", bot, EdgeSummary(current));
            if (outcome == SweepOutcome.Failed || last)
                TestToolsHost.Notify("Sweep " + book.Done + "/" + book.Total + ": #" + current.Id + " " + (last ? current.Verdict() + " (" + (current.Crossed + current.Partial) + "/" + current.Counted + ")" : "attempt " + attempt + " " + outcome), outcome == SweepOutcome.Failed);
            phase = Phase.Between; phaseAt = now;
        }

        private static object EdgeSummary(LinkSweepPolicy.EdgeStats e) => new
        {
            id = e.Id, cls = ((EdgeClass)e.Class).ToString(), verdict = e.Verdict(), crossed = e.Crossed, partial = e.Partial, failed = e.Failed,
            notUsed = e.LinkNotUsed, unrouted = e.Unrouted, counted = e.Counted, rate = Math.Round(e.Rate, 2), giveUp = e.GiveUpReason,
            seconds = Math.Round(e.SecondsTotal, 0), reasons = e.Reasons
        };

        // ---------------- notes from the target runs ----------------

        /// <summary>The Core v2 agent crossed or failed a link for this bot (TestBotTargets.NoteCrossing).</summary>
        internal static void OnCrossing(BotOwner who, int edgeId, string outcome)
        {
            if (phase != Phase.Running || who == null || bot == null || who.ProfileId != bot.ProfileId || current == null || edgeId != current.Id || hasPending) return;
            if (outcome == "crossed") { pendingOutcome = SweepOutcome.Crossed; pendingReason = null; }
            else if (outcome == "partial") { pendingOutcome = SweepOutcome.Partial; pendingReason = "partial"; }
            else { pendingOutcome = SweepOutcome.Failed; pendingReason = outcome; }
            hasPending = true;
        }

        /// <summary>A target run of this bot ended on its own (arrived, timed out, bot gone), not by the sweep.</summary>
        internal static void OnRunFinished(BotOwner who, string runOutcome)
        {
            if (cancelling || phase != Phase.Running || who == null || bot == null || who.ProfileId != bot.ProfileId || hasPending || deferredRun != null) return;
            if (current != null && LinkSweepPolicy.DefersRunEnd(runOutcome, AgentHost.BusyEdge(bot), current.Id))
            {
                deferredRun = runOutcome; deferredAt = Time.time; RunEndsDeferred++;   // RC170d
                return;
            }
            pendingOutcome = runOutcome == "timeout" ? SweepOutcome.Failed : SweepOutcome.LinkNotUsed;
            pendingReason = "run:" + runOutcome;
            hasPending = true;
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
