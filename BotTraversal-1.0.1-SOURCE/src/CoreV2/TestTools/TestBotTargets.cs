#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>ORBIT's own mover, reached by reflection (no hard dependency).</summary>
    internal static class OrbitBridge
    {
        private static bool resolved;
        private static Type managerType, urgencyType;
        private static FieldInfo rosterField, movementField;
        private static MethodInfo getAgent, moveToByPath;
        private static PropertyInfo instanceProperty;
        internal static string Status = "notResolved";

        private static bool Resolve()
        {
            if (resolved) return Status == "ok";
            resolved = true;
            try
            {
                managerType = global::BotTraversal.CoreV2.Host.TypeLookup.Find("Orbit.Core.OrbitManager");   // RC173w rule 1: no type scan
                if (managerType == null) { Status = "orbitNotInstalled"; return false; }
                instanceProperty = typeof(Singleton<>).MakeGenericType(managerType).GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                rosterField = managerType.GetField("_botRoster", all);
                movementField = managerType.GetField("MovementSystem", all);
                if (instanceProperty == null || rosterField == null || movementField == null) { Status = "orbitMembersMissing"; return false; }
                getAgent = rosterField.FieldType.GetMethod("GetAgent", all, null, new[] { typeof(BotOwner) }, null);
                moveToByPath = movementField.FieldType.GetMethod("MoveToByPath", all);
                urgencyType = moveToByPath?.GetParameters().Length >= 7 ? moveToByPath.GetParameters()[6].ParameterType : null;
                if (getAgent == null || moveToByPath == null || urgencyType == null) { Status = "orbitSignatureMismatch"; return false; }
                Status = "ok";
                return true;
            }
            catch (Exception e) { Status = "orbitResolveError:" + e.GetType().Name; return false; }
        }

        /// <summary>ORBIT has an agent for this bot (it controls the bot's movement).</summary>
        internal static bool HasAgent(BotOwner bot)
        {
            if (!Resolve()) return false;
            try
            {
                object manager = instanceProperty.GetValue(null, null);
                return manager != null && getAgent.Invoke(rosterField.GetValue(manager), new object[] { bot }) != null;
            }
            catch { return false; }
        }

        /// <summary>The real MovementSystem.MoveToByPath(agent, destination, ...). Null when sent, else the reason.</summary>
        internal static string MoveTo(BotOwner bot, Vector3 destination)
        {
            if (!Resolve()) return Status;
            try
            {
                object manager = instanceProperty.GetValue(null, null);
                if (manager == null) return "orbitManagerNull";
                object agent = getAgent.Invoke(rosterField.GetValue(manager), new object[] { bot });
                // RC168b: a bot spawned with "04 ORBIT Takeover" off is excluded from ORBIT on purpose.
                if (agent == null) return TestBotRoster.OrbitMayTakeOver(bot.ProfileId) ? "orbitNoAgentForBot" : "orbitNotEnabledAtSpawn (04 ORBIT Takeover was off; use 06 Target Mode Native/QB/LB)";
                object movement = movementField.GetValue(manager);
                // (agent, destination, pose = 1, speed = 1, prone = false, sprint = false, urgency = Medium, styledTravel = false)
                moveToByPath.Invoke(movement, new object[] { agent, destination, 1f, 1f, false, false, Enum.Parse(urgencyType, "Medium"), false });
                return null;
            }
            catch (Exception e) { return "orbitInvokeError:" + (e.InnerException ?? e).GetType().Name; }
        }
    }

    /// <summary>
    /// RC167: sends test bots to a target the way the movers of other mods do, and records the outcome.
    ///  - Native: BotOwner.GoToPoint(target) (the vanilla path request).
    ///  - QB simulation: NavMesh.CalculatePath, then BotMover.GoToByWay(corners, reach) (SPTQuestingBots'
    ///    BotPathingHelpers). QuestingBots is not installed: this reproduces the call, it is not QuestingBots.
    ///  - LB simulation: BotOwner.GoToPoint(target, true, -1, false, false) (LootingBots' LootingLogic).
    ///  - ORBIT: MovementSystem.MoveToByPath through ORBIT's own agent (only when ORBIT controls the bot).
    /// A run that stops moving is re-issued every 3 s (what a quest or loot task would do) and counted.
    /// </summary>
    internal static class TestBotTargets
    {
        private sealed class Run
        {
            internal BotOwner Bot;
            internal TestTargetMode Mode;
            internal Vector3 Target;
            internal TestToolsPolicy.RunTracker Tracker;
            internal float NextResend;
            internal int Resends;
            internal string PathStatus;
            internal int LinkAreas;                              // RC168: link areas visible when issued
            internal readonly List<object> Edges = new List<object>(2);
            internal bool HasLast;                               // RC168d: one-tick jump watch
            internal Vector3 LastPos;
            internal float LastAt;
            internal int Jumps;
            internal Vector3 StillAnchor;                        // RC168f: stuck watch
            internal float StillSince;
            internal int UnstickStage, Unsticks;
            internal float DoorSince = float.NaN;                // RC262: the body's door interaction began (NaN: none)
            internal int DoorWaits;                              // RC262: door interactions during the run (the stuck watch waits through each)
            internal int NavComplete, NavExtra, NavFail, NavSuperFail; // since the body last moved
            internal int NavFailTotal, NavSuperFailTotal;
            internal string LastNav;
            // RC172a FollowPlayer: the trail decides every 1 - 2 s; a crossing waits here until the agent is idle
            internal float FollowNextAt;
            internal global::BotTraversal.CoreV2.Knowledge.TraversalEdge FollowPending;
            internal string FollowOrder;
            internal int FollowIssues, FollowStops;
            internal int FollowMoverStops;   // RC172a3: the mover's path stopped (nothing to send after a crossing, or a stop over a staging route)
            internal bool FollowStaging;     // RC172a3: the mover's path leads to a trail step's staging point
            internal float ReissueAt;        // RC175c: ORBIT let the bot go at the issue: issue again then, moving or not (0: none)
        }

        /// <summary>RC168f: a run whose body moved less than this ...</summary>
        internal const float StuckMoveMetres = 0.3f;
        /// <summary>... for this long (the agent not holding it) is stuck: stage 1 at 1x, stage 2 at 2x.</summary>
        internal const float StuckSeconds = 3f;
        internal const int UnsticksPerRun = 4;
        internal static int StuckTotal, TeleportUnsticks, DoorWaitsTotal;

        /// <summary>
        /// RC168f: BotMover's SetPlayerToNavMesh results for a bot in a test run (patch postfix). Raid
        /// 20261112-220104 bigmap: after #154 downhill the body never moved again (same position to 1 cm for 60 s,
        /// every new target PathComplete, mover "moving"). A link that keeps failing pins the body (method_12 puts it
        /// back on _prevSuccessLinkedFrom) or teleports it (superFail, FindBetterPosition).
        /// </summary>
        internal static void NoteNavLink(BotMover mover, EBotLinkResult result)
        {
            if (Runs.Count == 0 || mover == null) return;
            string id = mover._owner?.ProfileId;
            if (id == null || !Runs.TryGetValue(id, out Run r)) return;
            switch (result)
            {
                case EBotLinkResult.complete: r.NavComplete++; break;
                case EBotLinkResult.extraConnect: r.NavExtra++; break;
                case EBotLinkResult.superFail: r.NavSuperFail++; r.NavSuperFailTotal++; break;
                default: r.NavFail++; r.NavFailTotal++; break;
            }
            r.LastNav = result.ToString();
        }

        /// <summary>RC168f: the Walk links on the bot's current mover path, in order.</summary>
        internal static void RouteLinks(BotOwner bot, List<int> into)
        {
            into.Clear();
            if (global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryGetPath(bot, out _, out Vector3[] corners, out _))
                global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.LinksUsed(corners, into);
        }

        /// <summary>RC168d: a test bot moved more than this in one tick (under JumpMaxTickSeconds): BotMover snapped it.</summary>
        internal const float JumpMetres = 1f;
        internal const float JumpMaxTickSeconds = 0.25f;
        private const int JumpEventsPerRun = 8;
        internal static int JumpsTotal;

        /// <summary>RC168: a run in this mode is driven by BT's own call, so the bot's other writers are refused.</summary>
        internal static bool GuardsRun(string profileId)
            => profileId != null && Runs.Count > 0 && Runs.TryGetValue(profileId, out Run r) && r.Mode != TestTargetMode.Orbit;

        /// <summary>RC175b: a run in the ORBIT mode drives this bot (ORBIT's control is not excluded for it).</summary>
        internal static bool OrbitRun(string profileId)
            => profileId != null && Runs.Count > 0 && Runs.TryGetValue(profileId, out Run r) && r.Mode == TestTargetMode.Orbit;

        private static string issuingId;
        private static readonly List<KeyValuePair<string, string>> PendingEnds = new List<KeyValuePair<string, string>>();

        // RC198: targets waiting for the agent to leave the link (TestToolsPolicy.DeferTarget)
        private sealed class DeferredTarget { internal BotOwner Bot; internal Vector3 Target; internal TestTargetMode Mode; internal bool Force; internal float At; }
        private static readonly Dictionary<string, DeferredTarget> Deferred = new Dictionary<string, DeferredTarget>();
        private static readonly List<string> DeferredDue = new List<string>(4);
        internal static int TargetsDeferred, DeferredSent;

        /// <summary>
        /// RC168e: a test bot sees the links only for its own F12 target run (while the run is issued, and until it
        /// arrives, times out, is replaced or ends). Outside a run it sees none, so a leak can only belong to a run.
        /// </summary>
        internal static bool Holds(BotOwner bot)
        {
            string id = bot?.ProfileId;
            if (id == null) return false;
            if (id == issuingId) return true;
            if (!GuardsRun(id)) return false;
            foreach (var kv in PendingEnds) if (kv.Key == id) return false;
            return true;
        }

        /// <summary>RC168e: end this bot's run at the next tick (safe inside the run's own issue or the tick loop).</summary>
        internal static bool End(string profileId, string outcome)
        {
            if (profileId == null || (profileId != issuingId && !Runs.ContainsKey(profileId))) return false;
            PendingEnds.Add(new KeyValuePair<string, string>(profileId, outcome));
            return true;
        }

        /// <summary>RC168: the Core v2 agent asks for the run's destination again after a link (rejoin / detour).</summary>
        internal static bool Reissue(BotOwner bot)
        {
            if (bot == null || !Runs.TryGetValue(bot.ProfileId ?? string.Empty, out Run r) || r.Mode == TestTargetMode.Orbit) return false;
            if (r.Mode == TestTargetMode.FollowPlayer)
            {
                // RC172a: the trail picks the next target. RC172a3: with nothing to send (stop near the player, a staging point
                // without a plain path) the mover's old path is stopped: in raid 20261117-125731 it led back to the van's side
                // (the last staging point), BotMover snapped the bot into the pocket beside the van and the way out was its roof.
                if (FollowDecide(r, Time.time, true)) return true;
                StopMover(r);
                r.FollowNextAt = Mathf.Min(r.FollowNextAt, Time.time + FollowRetrySeconds);
                return true;
            }
            string error = Issue(bot, r.Target, r.Mode, out _, out int areas, true);   // RC169c: re-path even for the same target
            if (error != null) return false;
            r.LinkAreas = areas;
            return true;
        }

        private const float FollowRetrySeconds = 0.5f;
        internal static int FollowMoverStops;

        /// <summary>RC172a3: the follow run has nothing to send: BotMover's path (a staging route, the last target) is dropped.</summary>
        private static void StopMover(Run r)
        {
            r.FollowStaging = false;
            try { using (TestBotMotionGuard.Issue()) r.Bot.Mover?.Stop(); } catch { return; }
            r.FollowMoverStops++; FollowMoverStops++;
        }

        /// <summary>RC168: links the agent crossed (or failed) during the run, for test.result.</summary>
        internal static void NoteCrossing(BotOwner bot, int edgeId, string kind, string outcome)
        {
            TestLinkSweep.OnCrossing(bot, edgeId, outcome);   // RC169h
            if (bot == null || !Runs.TryGetValue(bot.ProfileId ?? string.Empty, out Run r)) return;
            if (r.Edges.Count < 32) r.Edges.Add(new { edgeId, kind, outcome, at = Math.Round(Time.time - r.Tracker.StartedAt, 1) });
        }

        private const float ResendSeconds = 3f;
        private static readonly Dictionary<string, Run> Runs = new Dictionary<string, Run>(StringComparer.Ordinal);
        private static readonly List<KeyValuePair<string, string>> Finished = new List<KeyValuePair<string, string>>();
        private static readonly NavMeshPath ScratchPath = new NavMeshPath();
        internal static int Started, Arrived, TimedOut;
        internal static int OrbitReissues;   // RC175c

        internal static int Active => Runs.Count;

        internal static void Reset() { global::BotTraversal.CoreV2.Follow.TrailHost.ResetRaid(); Runs.Clear(); PendingEnds.Clear(); Deferred.Clear(); TargetsDeferred = 0; DeferredSent = 0; issuingId = null; Started = 0; Arrived = 0; TimedOut = 0; JumpsTotal = 0; StuckTotal = 0; TeleportUnsticks = 0; DoorWaitsTotal = 0; FollowMoverStops = 0; OrbitReissues = 0; }

        internal static void Cancel(string profileId, string reason)
        {
            if (profileId == null || !Runs.TryGetValue(profileId, out Run r)) return;
            Finish(profileId, r, reason, Time.time);
            Runs.Remove(profileId);
        }

        /// <summary>Send a bot to the target. Null when sent, otherwise the reason it was not.</summary>
        /// <param name="force">RC170d: a new path even for the same target (the sweep sends every attempt to the same
        /// point; without it BotMover kept the last attempt's path, its corner index already past the link)</param>
        internal static string SetTarget(BotOwner bot, Vector3 target, TestTargetMode mode, float now, bool force = false)
        {
            if (bot == null || bot.IsDead) return "botUnavailable";
            if (mode == TestTargetMode.FollowPlayer) return StartFollow(bot, now);   // RC172a: the target is the player, not the point
            if (NavMesh.SamplePosition(target, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) target = hit.position;
            else return "targetNotOnNavMesh";
            // RC198: never while the agent is on the link (its body may be off the NavMesh): the target waits for it
            if (TestToolsPolicy.DeferTarget(global::BotTraversal.CoreV2.Agent.AgentHost.OnLink(bot), 0f))
            {
                bool again = Deferred.ContainsKey(bot.ProfileId);
                Deferred[bot.ProfileId] = new DeferredTarget { Bot = bot, Target = target, Mode = mode, Force = force, At = again ? Deferred[bot.ProfileId].At : now };
                if (!again) TargetsDeferred++;
                V2Log.Event("test.target", bot, new { mode = mode.ToString(), ok = true, deferred = "agentOnLink", from = V(bot.Position), to = V(target), force });
                return null;
            }
            Deferred.Remove(bot.ProfileId);
            // RC175c: a BT run takes the bot from ORBIT now (a bot spawned with "04 ORBIT Takeover" too)
            bool orbitLetGo = mode != TestTargetMode.Orbit && global::BotTraversal.CoreV2.Host.OrbitControlGuard.ExcludeNow(bot);
            string status = Issue(bot, target, mode, out string pathStatus, out int areas, force);
            var route = new List<int>();
            if (status == null && mode != TestTargetMode.Orbit) RouteLinks(bot, route);
            V2Log.Event("test.target", bot, new
            {
                mode = mode.ToString(), ok = status == null, error = status, pathStatus,
                from = V(bot.Position), to = V(target), force,   // RC170d
                straight = Math.Round(Vector3.Distance(bot.Position, target), 1), orbitAgent = OrbitBridge.HasAgent(bot),
                orbitExcludedNow = orbitLetGo,   // RC175c
                coreV2 = global::BotTraversal.CoreV2.Host.CoreSelector.IsV2(bot), linkAreas = areas,
                routeLinks = route // RC168f: the Walk links on the issued path (what the num5 hint used to be needed for)
            });
            if (status != null) return status;
            string id = bot.ProfileId;
            if (Runs.TryGetValue(id, out Run old)) Finish(id, old, "replaced", now);
            Vector3 p = bot.Position;
            Runs[id] = new Run
            {
                Bot = bot, Mode = mode, Target = target, NextResend = now + ResendSeconds, PathStatus = pathStatus, LinkAreas = areas,
                StillAnchor = p, StillSince = now, ReissueAt = orbitLetGo ? now + global::BotTraversal.CoreV2.Host.OrbitControlPolicy.ReleaseSeconds : 0f,   // RC175c
                Tracker = new TestToolsPolicy.RunTracker(now, p.x, p.y, p.z, target.x, target.y, target.z)
            };
            Started++;
            return null;
        }

        private static string lastIssueStack;

        /// <summary>
        /// The mode's own call, inside the motion guard's issue scope (never refused) and, for Core v2 test bots,
        /// inside a query scope where the bot's link areas are visible (RC168: Walk links).
        /// </summary>
        /// <param name="plain">RC172a: the plain NavMesh only (a trail step's staging point: the agent takes the crossing over there)</param>
        private static string Issue(BotOwner bot, Vector3 target, TestTargetMode mode, out string pathStatus, out int areas, bool force = false, bool plain = false)
        {
            string outer = issuingId;
            issuingId = bot?.ProfileId; // RC168e: the run being issued holds its links
            try
            {
                areas = plain ? 0 : global::BotTraversal.CoreV2.Agent.AgentHost.VisibleAreas(bot, mode == TestTargetMode.Orbit);
                using (TestBotMotionGuard.Issue())
                using (global::BotTraversal.CoreV2.Topology.NavQueryObserver.Scope(areas))
                    return IssueCore(bot, target, mode, force, out pathStatus);
            }
            finally { issuingId = outer; }
        }

        /// <summary>
        /// RC169c: <paramref name="force"/> makes BotMover compute a new path. Without it GoToPosition returns at once
        /// when the target is the same (BotPathController.IsSameWay), so a re-issue kept the old path (raid
        /// 20261113-110528: after an alternate link the bot walked back toward the first link's top).
        /// </summary>
        private static string IssueCore(BotOwner bot, Vector3 target, TestTargetMode mode, bool force, out string pathStatus)
        {
            pathStatus = null;
            try
            {
                switch (mode)
                {
                    case TestTargetMode.Native:
                    case TestTargetMode.FollowPlayer:   // RC172a: PIT 1.1.2 follows with BotOwner.GoToPoint too
                        pathStatus = bot.GoToPoint(target, true, -1f, false, true, true, false, force).ToString();
                        return pathStatus == NavMeshPathStatus.PathInvalid.ToString() ? "pathInvalid" : null;
                    case TestTargetMode.LootingBotsSim:
                        pathStatus = bot.GoToPoint(target, true, -1f, false, false, true, false, force).ToString();
                        return pathStatus == NavMeshPathStatus.PathInvalid.ToString() ? "pathInvalid" : null;
                    case TestTargetMode.QuestingBotsSim:
                        if (!NavMesh.CalculatePath(bot.Position, target, NavMesh.AllAreas, ScratchPath)) { pathStatus = "calculateFailed"; return "calculateFailed"; }
                        pathStatus = ScratchPath.status.ToString();
                        if (ScratchPath.status == NavMeshPathStatus.PathInvalid || ScratchPath.corners.Length < 2) return "pathInvalid";
                        bot.Mover.GoToByWay(ScratchPath.corners, 0.5f);
                        return null;
                    case TestTargetMode.Orbit:
                        pathStatus = "orbit";
                        return OrbitBridge.MoveTo(bot, target);
                }
                return "unknownMode";
            }
            catch (Exception e)
            {
                // RC168: the RC167b raid only showed "NullReferenceException"; log the stack once per distinct one.
                string stack = e.ToString();
                if (stack != lastIssueStack) { lastIssueStack = stack; V2Log.Warning("[BT][TestTools] issue " + mode + " failed: " + stack); }
                return "issueException:" + e.GetType().Name;
            }
        }

        internal static void Tick(float now)
        {
            if (Deferred.Count > 0)   // RC198: targets sent once the agent is off the link
            {
                DeferredDue.Clear();
                foreach (var kv in Deferred)
                {
                    DeferredTarget d = kv.Value;
                    if (d.Bot == null || d.Bot.IsDead || !TestToolsPolicy.DeferTarget(global::BotTraversal.CoreV2.Agent.AgentHost.OnLink(d.Bot), now - d.At)) DeferredDue.Add(kv.Key);
                }
                foreach (string id in DeferredDue)
                {
                    DeferredTarget d = Deferred[id];
                    Deferred.Remove(id);
                    if (d.Bot == null || d.Bot.IsDead) continue;
                    DeferredSent++;
                    SetTarget(d.Bot, d.Target, d.Mode, now, d.Force);
                }
            }
            if (PendingEnds.Count > 0) // RC168e: runs ended by a leak of their own bot
            {
                foreach (var kv in PendingEnds)
                    if (Runs.TryGetValue(kv.Key, out Run ended)) { Finish(kv.Key, ended, kv.Value, now); Runs.Remove(kv.Key); }
                PendingEnds.Clear();
            }
            if (Runs.Count == 0) return;
            Finished.Clear();
            foreach (var kv in Runs)
            {
                Run r = kv.Value;
                if (r.Bot == null || r.Bot.IsDead || !global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryPosition(r.Bot, out Vector3 p))
                {
                    Finished.Add(new KeyValuePair<string, string>(kv.Key, "botGone"));
                    continue;
                }
                WatchJump(r, p, now);
                if (r.Mode == TestTargetMode.FollowPlayer) { string ended = TickFollow(r, p, now); if (ended != null) Finished.Add(new KeyValuePair<string, string>(kv.Key, ended)); continue; }   // RC172a
                string end = r.Tracker.Update(now, p.x, p.y, p.z);
                if (end != null) { Finished.Add(new KeyValuePair<string, string>(kv.Key, end)); continue; }
                if (r.Mode != TestTargetMode.Orbit) WatchStuck(r, p, now); // RC168f
                if (r.ReissueAt > 0f && now >= r.ReissueAt && !global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot))
                {
                    // RC175c: ORBIT held the bot when the run was issued; now that it let go, the run's own path again
                    r.ReissueAt = 0f;
                    string again = Issue(r.Bot, r.Target, r.Mode, out _, out int areas, true);
                    if (again == null) { r.Resends++; r.LinkAreas = areas; OrbitReissues++; }
                }
                if (now >= r.NextResend)
                {
                    r.NextResend = now + ResendSeconds;
                    bool moving = r.Bot.Mover != null && r.Bot.Mover.IsMoving;
                    // RC168: never re-issue while a Core v2 agent holds the bot (it re-issues itself when done).
                    if (!moving && !global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot))
                    {
                        string again = Issue(r.Bot, r.Target, r.Mode, out _, out int areas, true);
                        if (again == null) { r.Resends++; r.LinkAreas = areas; }
                    }
                }
            }
            foreach (var done in Finished)
            {
                Run r = Runs[done.Key];
                Finish(done.Key, r, done.Value, now);
                Runs.Remove(done.Key);
            }
        }

        private static void WatchJump(Run r, Vector3 p, float now)
        {
            if (r.HasLast && now - r.LastAt <= JumpMaxTickSeconds)
            {
                float jump = Vector3.Distance(p, r.LastPos);
                if (jump > JumpMetres)
                {
                    r.Jumps++;
                    JumpsTotal++;
                    if (r.Jumps <= JumpEventsPerRun)
                    {
                        object gap = null;
                        if (NavMesh.SamplePosition(p, out NavMeshHit hit, 3f, NavMesh.AllAreas))
                            gap = new { dy = Math.Round(p.y - hit.position.y, 2), planar = Math.Round(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(hit.position.x, hit.position.z)), 2) };
                        V2Log.Event("test.jump", r.Bot, new
                        {
                            mode = r.Mode.ToString(), from = V(r.LastPos), to = V(p), jump = Math.Round(jump, 2), dy = Math.Round(p.y - r.LastPos.y, 2),
                            dt = Math.Round(now - r.LastAt, 3), at = Math.Round(now - r.Tracker.StartedAt, 1),
                            agentBusy = global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot),
                            mover = global::BotTraversal.CoreV2.Routing.BotMoverAdapter.LinkState(r.Bot), navMesh = gap
                        });
                    }
                }
            }
            r.HasLast = true; r.LastPos = p; r.LastAt = now;
        }

        /// <summary>
        /// RC168f: a run whose body has not moved StuckMoveMetres for StuckSeconds (and no agent holds it) is logged
        /// as test.stuck with BotMover's state, then unstuck - test bots only:
        ///  stage 1: re-anchor BotMover at the body (Relink) and issue the target again (a stale link or path);
        ///  stage 2: teleport to the NavMesh 1.5 m along the path (a body wedged where BotMover's link keeps failing).
        /// At most UnsticksPerRun per run; the run otherwise ends by its own timeout.
        /// </summary>
        private static void WatchStuck(Run r, Vector3 p, float now)
        {
            // RC262: a body opening a door stands still for a moment; the still clock waits (at most DoorHoldMaxSeconds)
            bool door = InDoorInteraction(r.Bot);
            if (!door) r.DoorSince = float.NaN;
            else if (float.IsNaN(r.DoorSince)) { r.DoorSince = now; r.DoorWaits++; DoorWaitsTotal++; }
            bool doorHold = TestToolsPolicy.DoorHolds(door, door ? now - r.DoorSince : 0f);
            if (Vector3.Distance(p, r.StillAnchor) >= StuckMoveMetres || global::BotTraversal.CoreV2.Agent.AgentHost.HoldsBody(r.Bot) ||
                global::BotTraversal.CoreV2.Agent.AgentHost.Waits(r.Bot) || doorHold) // RC169: waiting in line or in a recovery step is not stuck
            {
                r.StillAnchor = p; r.StillSince = now; r.UnstickStage = 0;
                r.NavComplete = r.NavExtra = r.NavFail = r.NavSuperFail = 0;
                return;
            }
            float still = now - r.StillSince;
            if (r.Unsticks >= UnsticksPerRun || still < StuckSeconds * (r.UnstickStage + 1)) return;
            int stage = Math.Min(r.UnstickStage + 1, 2);
            object probe = Probe(r, p);
            bool relinked = false, teleported = false;
            Vector3? to = null;
            if (stage == 2 && TeleportPoint(r, p, out Vector3 point))
            {
                try { r.Bot.Mover.Teleport(point); teleported = true; to = point; TeleportUnsticks++; } catch { }
            }
            relinked = global::BotTraversal.CoreV2.Routing.BotMoverAdapter.Relink(r.Bot, out _);
            global::BotTraversal.CoreV2.Routing.BotMoverAdapter.MarkNotMoving(r.Bot);
            string again = Issue(r.Bot, r.Target, r.Mode, out _, out int areas, true);
            if (again == null) r.LinkAreas = areas;
            r.Unsticks++; StuckTotal++;
            r.UnstickStage = stage;
            V2Log.Event("test.stuck", r.Bot, new
            {
                mode = r.Mode.ToString(), stage, stillSeconds = Math.Round(still, 1), at = Math.Round(now - r.Tracker.StartedAt, 1),
                body = V(p), action = teleported ? "teleport" : "relinkReissue", teleportTo = to.HasValue ? V(to.Value) : null,
                relinked, reissue = again ?? "ok", probe
            });
            if (stage == 2 || r.Unsticks == 1)
                TestToolsHost.Notify("Test bot stuck " + Math.Round(still, 0) + " s: " + (teleported ? "moved 1.5 m along its path" : "re-anchored and re-sent"), true);
        }

        /// <summary>RC262: is the body in a door interaction (the game's own door state, by its type)?</summary>
        private static bool InDoorInteraction(BotOwner bot)
        {
            try { return bot?.GetPlayer?.MovementContext?.CurrentState is DoorInteractState; }
            catch { return false; }
        }

        /// <summary>RC168f: a NavMesh point about 1.5 m along the bot's path (or toward the target).</summary>
        private static bool TeleportPoint(Run r, Vector3 p, out Vector3 point)
        {
            point = default(Vector3);
            Vector3 toward = r.Target;
            if (global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryGetPath(r.Bot, out _, out Vector3[] corners, out int index))
            {
                for (int i = Math.Max(index, 0); i < corners.Length; i++)
                    if (Vector2.Distance(new Vector2(corners[i].x, corners[i].z), new Vector2(p.x, p.z)) > 1f) { toward = corners[i]; break; }
            }
            Vector3 dir = toward - p;
            if (dir.magnitude < 0.5f) return false;
            Vector3 probe = p + dir.normalized * Math.Min(1.5f, dir.magnitude);
            if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 1f, NavMesh.AllAreas)) return false;
            // RC169b: never onto another body (raid 20261113-095714: several stuck bots were moved to one point).
            float now = Time.time;
            if (!TestBodySpacing.TryFreePoint(r.Bot, hit.position, TestToolsPolicy.TeleportClearanceMetres, now, out Vector3 free)) return false;
            if (Vector3.Distance(free, p) < 0.5f) return false;
            TestBodySpacing.NotePending(free, now, 2f);
            point = free;
            return true;
        }

        /// <summary>RC168f: everything that can hold a test bot still, for test.stuck.</summary>
        private static object Probe(Run r, Vector3 p)
        {
            BotOwner b = r.Bot;
            object path = null, player = null, ground = null, gap = null;
            bool? moving = null, owns = null, legacySkip = null;
            try
            {
                BotMover m = b.Mover;
                moving = m?.IsMoving;
                owns = global::BotTraversal.CoreV2.Agent.AgentHost.OwnsMover(m);
                legacySkip = global::BotTraversal.CoreV2.Agent.MoverPullBackGuard.ShouldSkipManualFixedUpdate(m);   // RC179 (item 5)
            }
            catch { }
            try
            {
                if (global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryGetPath(b, out _, out Vector3[] corners, out int index))
                {
                    Vector3? next = index >= 0 && index < corners.Length ? corners[index] : (Vector3?)null;
                    path = new { index, corners = corners.Length, next = next.HasValue ? V(next.Value) : null,
                                 nextDistance = next.HasValue ? Math.Round(Vector3.Distance(next.Value, p), 2) : -1 };
                }
            }
            catch { }
            try
            {
                Player pl = b.GetPlayer;
                var mc = pl?.MovementContext;
                player = new { grounded = mc?.IsGrounded, state = mc?.CurrentState?.GetType().Name, speed = Math.Round(pl.Speed, 2),
                               input = Math.Round(pl.InputDirection.magnitude, 2), controller = pl.CharacterController != null };
            }
            catch { }
            try
            {
                if (Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 3f, LayersMaskController.HighPolyWithTerrainMask))
                    ground = new { below = Math.Round(hit.distance - 0.5f, 2), collider = hit.collider != null ? hit.collider.name : null };
                if (NavMesh.SamplePosition(p, out NavMeshHit nav, 3f, NavMesh.AllAreas))
                    gap = new { dy = Math.Round(p.y - nav.position.y, 2), planar = Math.Round(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(nav.position.x, nav.position.z)), 2) };
            }
            catch { }
            return new
            {
                mover = global::BotTraversal.CoreV2.Routing.BotMoverAdapter.LinkState(b), moving, ownsMover = owns, legacySkip,
                leased = global::BotTraversal.CoreV2.Agent.MotionDriver.IsLeased(b), agent = global::BotTraversal.CoreV2.Agent.AgentHost.StateOf(b),
                navLinks = new { complete = r.NavComplete, extraConnect = r.NavExtra, fail = r.NavFail, superFail = r.NavSuperFail, last = r.LastNav },
                path, player, ground, navMesh = gap,
                culling = global::BotTraversal.CoreV2.Host.CullingExemption.Probe(b) // RC170b: how often ABC wanted this bot culled
            };
        }

        private static void Finish(string id, Run r, string outcome, float now)
        {
            if (outcome == "arrived") Arrived++; else if (outcome == "timeout") TimedOut++;
            if (r.Mode == TestTargetMode.FollowPlayer) global::BotTraversal.CoreV2.Follow.TrailHost.End(id);   // RC172a
            Vector3 p = global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryPosition(r.Bot, out Vector3 body) ? body : r.Target;
            V2Log.Event("test.result", r.Bot, new
            {
                mode = r.Mode.ToString(), outcome,
                seconds = Math.Round(now - r.Tracker.StartedAt, 1),
                straight = Math.Round(r.Tracker.InitialDistance, 1), walked = Math.Round(r.Tracker.Walked, 1),
                stalls = r.Tracker.Stalls, longestStall = Math.Round(r.Tracker.LongestStallAt(now), 1),
                resends = r.Resends, endDistance = Math.Round(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(r.Target.x, r.Target.z)), 1),
                timeoutSeconds = Math.Round(r.Tracker.TimeoutSeconds, 0), pathStatus = r.PathStatus,
                linkAreas = r.LinkAreas, edges = r.Edges, // RC168: Walk links crossed or failed by the Core v2 agent
                follow = r.Mode == TestTargetMode.FollowPlayer ? new { issues = r.FollowIssues, stops = r.FollowStops, moverStops = r.FollowMoverStops } : null,   // RC172a; RC172a3 moverStops
                jumps = r.Jumps,                          // RC168d: one-tick jumps over JumpMetres (BotMover snaps)
                unsticks = r.Unsticks,                    // RC168f: stuck watch
                doorWaits = r.DoorWaits,                  // RC262: still spells kept from the stuck watch by a door interaction
                navLinkFails = new { fail = r.NavFailTotal, superFail = r.NavSuperFailTotal },
                culling = global::BotTraversal.CoreV2.Host.CullingExemption.Probe(r.Bot)   // RC170b
            });
            TestLinkSweep.OnRunFinished(r.Bot, outcome);   // RC169h
            if (!outcome.StartsWith("sweep", StringComparison.Ordinal))   // the sweep ends its own runs: one line per link instead
                TestToolsHost.Notify("Test run " + outcome + ": " + r.Mode + ", " + Math.Round(now - r.Tracker.StartedAt, 0) + " s", outcome != "arrived");
        }

        // ---------------- RC172a: follow the player ----------------

        /// <summary>A bot this close to the player (and on about its level) is not watched for being stuck: it waits on purpose.</summary>
        internal const float FollowStillMetres = 6f;

        private static Player Leader() => Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;

        /// <summary>RC172a: a run that follows the player along its trail (F12 06 Target Mode = FollowPlayer). Never arrives.</summary>
        private static string StartFollow(BotOwner bot, float now)
        {
            Player leader = Leader();
            if (leader == null || !leader.HealthController.IsAlive) return "noPlayer";
            string id = bot.ProfileId;
            if (Runs.TryGetValue(id, out Run old)) Finish(id, old, "replaced", now);
            Vector3 p = bot.Position, t = leader.Position;
            // RC175c: a BT run takes the bot from ORBIT now; the trail's first order waits until ORBIT let go
            bool orbitLetGo = global::BotTraversal.CoreV2.Host.OrbitControlGuard.ExcludeNow(bot);
            global::BotTraversal.CoreV2.Follow.TrailHost.Begin(bot);
            var r = new Run
            {
                Bot = bot, Mode = TestTargetMode.FollowPlayer, Target = t, NextResend = float.MaxValue, PathStatus = "follow",
                StillAnchor = p, StillSince = now, FollowNextAt = orbitLetGo ? now + global::BotTraversal.CoreV2.Host.OrbitControlPolicy.ReleaseSeconds : now,   // RC175c
                Tracker = new TestToolsPolicy.RunTracker(now, p.x, p.y, p.z, t.x, t.y, t.z)
            };
            Runs[id] = r;
            Started++;
            V2Log.Event("test.target", bot, new
            {
                mode = TestTargetMode.FollowPlayer.ToString(), ok = true, from = V(p), to = V(t), straight = Math.Round(Vector3.Distance(p, t), 1),
                coreV2 = global::BotTraversal.CoreV2.Host.CoreSelector.IsV2(bot), trailNewest = global::BotTraversal.CoreV2.Follow.LeaderCapture.NewestSequence,
                orbitAgent = OrbitBridge.HasAgent(bot), orbitExcludedNow = orbitLetGo   // RC175c
            });
            return null;
        }

        /// <summary>RC172a: one tick of a follow run; the end reason, or null while it goes on.</summary>
        private static string TickFollow(Run r, Vector3 p, float now)
        {
            Player leader = Leader();
            if (leader == null || !leader.HealthController.IsAlive) return "leaderGone";
            r.Tracker.Update(now, p.x, p.y, p.z);   // walked / stalls only: a follow run never arrives
            bool busy = global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot);
            if (r.FollowPending != null && !busy)
            {
                global::BotTraversal.CoreV2.Agent.AgentHost.AssignTrail(r.Bot, r.FollowPending, now);
                r.FollowPending = null;
                busy = global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot);
            }
            Vector3 lp = leader.Position;
            bool waitsNearLeader = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(lp.x, lp.z)) <= FollowStillMetres && Mathf.Abs(lp.y - p.y) <= 1.75f;
            // RC172a2: told to stop, or at its walk target (the stand-in below the player on a box / in the van): waiting, not stuck
            bool waitsAtTarget = r.FollowOrder == "Stop" ||
                (r.FollowOrder == "Leader" && global::BotTraversal.CoreV2.Follow.TrailPolicy.Arrived(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(r.Target.x, r.Target.z)), r.Target.y - p.y));
            if (!waitsNearLeader && !waitsAtTarget && !busy) WatchStuck(r, p, now);
            else { r.StillAnchor = p; r.StillSince = now; r.UnstickStage = 0; }
            if (now >= r.FollowNextAt && !busy)
            {
                r.FollowNextAt = now + global::BotTraversal.CoreV2.Follow.TrailPolicy.DecisionInterval(UnityEngine.Random.value);
                FollowDecide(r, now, false);
            }
            global::BotTraversal.CoreV2.Follow.TrailHost.Summary(now);
            return null;
        }

        /// <summary>
        /// RC172a: the trail's order for a follow run. <paramref name="fromAgent"/>: the agent asks for the next target right
        /// after a crossing (Rejoin); false then means nothing to send.
        /// </summary>
        private static bool FollowDecide(Run r, float now, bool fromAgent)
        {
            Player leader = Leader();
            if (leader == null) return false;
            var order = global::BotTraversal.CoreV2.Follow.TrailHost.Decide(r.Bot, leader, now, fromAgent);
            r.FollowOrder = order.Kind.ToString();
            switch (order.Kind)
            {
                case global::BotTraversal.CoreV2.Follow.TrailOrderKind.Staging:
                {
                    r.Target = order.Target;
                    string error = Issue(r.Bot, order.Target, TestTargetMode.FollowPlayer, out string status, out _, true, true);
                    r.PathStatus = status;
                    // RC172a2: no plain path to the staging point (the bot on the van's roof): failed at once, not after 11.6 s of tracking
                    if (error == null && status == NavMeshPathStatus.PathPartial.ToString()) error = "partial";
                    if (error != null)
                    {
                        global::BotTraversal.CoreV2.Follow.TrailHost.NoteFailed(r.Bot, order.Edge.Id, "stagingRoute:" + error, false, now);
                        return false;
                    }
                    r.FollowIssues++; r.FollowStaging = true;
                    if (fromAgent || !global::BotTraversal.CoreV2.Agent.AgentHost.AssignTrail(r.Bot, order.Edge, now)) r.FollowPending = order.Edge;
                    return true;
                }
                case global::BotTraversal.CoreV2.Follow.TrailOrderKind.Leader:
                {
                    // a new path only when the player moved on (PIT re-paths a moving target too) or the agent asks
                    bool moving = r.Bot.Mover != null && r.Bot.Mover.IsMoving;
                    if (!fromAgent && moving && Vector3.Distance(order.Target, r.Target) < 1.5f) return true;
                    r.Target = order.Target;
                    string error = Issue(r.Bot, order.Target, TestTargetMode.FollowPlayer, out string status, out int areas, true);
                    r.PathStatus = status;
                    if (error != null) return false;
                    r.LinkAreas = areas; r.FollowIssues++; r.FollowStaging = false;
                    return true;
                }
                case global::BotTraversal.CoreV2.Follow.TrailOrderKind.Stop:
                    r.FollowStops++;
                    // RC172a3: a stop while the mover still walks to a staging point (the step was skipped or given up) ends that walk
                    if (!fromAgent && r.FollowStaging && r.FollowPending == null && !global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot)) StopMover(r);
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>Test bots nearest to the camera ray, or the last spawned one, or all.</summary>
        internal static void Select(TestApplyTo apply, Camera camera, List<BotOwner> into)
        {
            into.Clear();
            var all = new List<BotOwner>();
            TestBotRoster.Snapshot(all);
            if (all.Count == 0) return;
            switch (apply)
            {
                case TestApplyTo.AllTestBots: into.AddRange(all); return;
                case TestApplyTo.LastSpawned:
                    BotOwner last = TestBotRoster.Get(TestBotRoster.LastSpawnedId);
                    if (last != null && !last.IsDead) into.Add(last);
                    return;
                default:
                    if (camera == null) return;
                    Ray ray = camera.ScreenPointToRay(TestToolsHost.AimScreenPoint());
                    var xs = new float[all.Count]; var ys = new float[all.Count]; var zs = new float[all.Count];
                    for (int i = 0; i < all.Count; i++) { Vector3 p = all[i].Position + Vector3.up; xs[i] = p.x; ys[i] = p.y; zs[i] = p.z; }
                    int pick = TestToolsPolicy.PickNearestToRay(xs, ys, zs, all.Count, ray.origin.x, ray.origin.y, ray.origin.z, ray.direction.x, ray.direction.y, ray.direction.z);
                    if (pick >= 0) into.Add(all[pick]);
                    return;
            }
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
