#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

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
                managerType = AccessTools.TypeByName("Orbit.Core.OrbitManager");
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
        }

        /// <summary>RC168d: a test bot moved more than this in one tick (under JumpMaxTickSeconds): BotMover snapped it.</summary>
        internal const float JumpMetres = 1f;
        internal const float JumpMaxTickSeconds = 0.25f;
        private const int JumpEventsPerRun = 8;
        internal static int JumpsTotal;

        /// <summary>RC168: a run in this mode is driven by BT's own call, so the bot's other writers are refused.</summary>
        internal static bool GuardsRun(string profileId)
            => profileId != null && Runs.Count > 0 && Runs.TryGetValue(profileId, out Run r) && r.Mode != TestTargetMode.Orbit;

        private static string issuingId;
        private static readonly List<KeyValuePair<string, string>> PendingEnds = new List<KeyValuePair<string, string>>();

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
            string error = Issue(bot, r.Target, r.Mode, out _, out int areas);
            if (error != null) return false;
            r.LinkAreas = areas;
            return true;
        }

        /// <summary>RC168: links the agent crossed (or failed) during the run, for test.result.</summary>
        internal static void NoteCrossing(BotOwner bot, int edgeId, string kind, string outcome)
        {
            if (bot == null || !Runs.TryGetValue(bot.ProfileId ?? string.Empty, out Run r)) return;
            if (r.Edges.Count < 32) r.Edges.Add(new { edgeId, kind, outcome, at = Math.Round(Time.time - r.Tracker.StartedAt, 1) });
        }

        private const float ResendSeconds = 3f;
        private static readonly Dictionary<string, Run> Runs = new Dictionary<string, Run>(StringComparer.Ordinal);
        private static readonly List<KeyValuePair<string, string>> Finished = new List<KeyValuePair<string, string>>();
        private static readonly NavMeshPath ScratchPath = new NavMeshPath();
        internal static int Started, Arrived, TimedOut;

        internal static int Active => Runs.Count;

        internal static void Reset() { Runs.Clear(); PendingEnds.Clear(); issuingId = null; Started = 0; Arrived = 0; TimedOut = 0; JumpsTotal = 0; }

        internal static void Cancel(string profileId, string reason)
        {
            if (profileId == null || !Runs.TryGetValue(profileId, out Run r)) return;
            Finish(profileId, r, reason, Time.time);
            Runs.Remove(profileId);
        }

        /// <summary>Send a bot to the target. Null when sent, otherwise the reason it was not.</summary>
        internal static string SetTarget(BotOwner bot, Vector3 target, TestTargetMode mode, float now)
        {
            if (bot == null || bot.IsDead) return "botUnavailable";
            if (NavMesh.SamplePosition(target, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) target = hit.position;
            else return "targetNotOnNavMesh";
            string status = Issue(bot, target, mode, out string pathStatus, out int areas);
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.target", bot, new
            {
                mode = mode.ToString(), ok = status == null, error = status, pathStatus,
                from = V(bot.Position), to = V(target),
                straight = Math.Round(Vector3.Distance(bot.Position, target), 1), orbitAgent = OrbitBridge.HasAgent(bot),
                coreV2 = global::BotTraversal.CoreV2.Host.CoreSelector.IsV2(bot), linkAreas = areas
            });
            if (status != null) return status;
            string id = bot.ProfileId;
            if (Runs.TryGetValue(id, out Run old)) Finish(id, old, "replaced", now);
            Vector3 p = bot.Position;
            Runs[id] = new Run
            {
                Bot = bot, Mode = mode, Target = target, NextResend = now + ResendSeconds, PathStatus = pathStatus, LinkAreas = areas,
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
        private static string Issue(BotOwner bot, Vector3 target, TestTargetMode mode, out string pathStatus, out int areas)
        {
            string outer = issuingId;
            issuingId = bot?.ProfileId; // RC168e: the run being issued holds its links
            try
            {
                areas = global::BotTraversal.CoreV2.Agent.AgentHost.VisibleAreas(bot, mode == TestTargetMode.Orbit);
                using (TestBotMotionGuard.Issue())
                using (global::BotTraversal.CoreV2.Topology.NavQueryObserver.Scope(areas))
                    return IssueCore(bot, target, mode, out pathStatus);
            }
            finally { issuingId = outer; }
        }

        private static string IssueCore(BotOwner bot, Vector3 target, TestTargetMode mode, out string pathStatus)
        {
            pathStatus = null;
            try
            {
                switch (mode)
                {
                    case TestTargetMode.Native:
                        pathStatus = bot.GoToPoint(target, true, -1f, false, true, true, false, false).ToString();
                        return pathStatus == NavMeshPathStatus.PathInvalid.ToString() ? "pathInvalid" : null;
                    case TestTargetMode.LootingBotsSim:
                        pathStatus = bot.GoToPoint(target, true, -1f, false, false, true, false, false).ToString();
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
                if (stack != lastIssueStack) { lastIssueStack = stack; Core.Logger.Instance?.LogWarning("[BT][TestTools] issue " + mode + " failed: " + stack); }
                return "issueException:" + e.GetType().Name;
            }
        }

        internal static void Tick(float now)
        {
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
                string end = r.Tracker.Update(now, p.x, p.y, p.z);
                if (end != null) { Finished.Add(new KeyValuePair<string, string>(kv.Key, end)); continue; }
                if (now >= r.NextResend)
                {
                    r.NextResend = now + ResendSeconds;
                    bool moving = r.Bot.Mover != null && r.Bot.Mover.IsMoving;
                    // RC168: never re-issue while a Core v2 agent holds the bot (it re-issues itself when done).
                    if (!moving && !global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(r.Bot))
                    {
                        string again = Issue(r.Bot, r.Target, r.Mode, out _, out int areas);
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
                        Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.jump", r.Bot, new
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

        private static void Finish(string id, Run r, string outcome, float now)
        {
            if (outcome == "arrived") Arrived++; else if (outcome == "timeout") TimedOut++;
            Vector3 p = global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryPosition(r.Bot, out Vector3 body) ? body : r.Target;
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.result", r.Bot, new
            {
                mode = r.Mode.ToString(), outcome,
                seconds = Math.Round(now - r.Tracker.StartedAt, 1),
                straight = Math.Round(r.Tracker.InitialDistance, 1), walked = Math.Round(r.Tracker.Walked, 1),
                stalls = r.Tracker.Stalls, longestStall = Math.Round(r.Tracker.LongestStallAt(now), 1),
                resends = r.Resends, endDistance = Math.Round(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(r.Target.x, r.Target.z)), 1),
                timeoutSeconds = Math.Round(r.Tracker.TimeoutSeconds, 0), pathStatus = r.PathStatus,
                linkAreas = r.LinkAreas, edges = r.Edges, // RC168: Walk links crossed or failed by the Core v2 agent
                jumps = r.Jumps                           // RC168d: one-tick jumps over JumpMetres (BotMover snaps)
            });
            TestToolsHost.Notify("Test run " + outcome + ": " + r.Mode + ", " + Math.Round(now - r.Tracker.StartedAt, 0) + " s", outcome != "arrived");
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
