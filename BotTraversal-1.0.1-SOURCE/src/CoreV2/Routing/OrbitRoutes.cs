#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Routing
{
    /// <summary>
    /// RC173b pure rules for ORBIT's own routes. Raid 20261118-201457 (Customs, 07 = AllNonPit): 88 links were live, yet no
    /// general bot ever planned over one - ORBIT does not walk its bots with BotOwner.GoToPoint. It queues a path job
    /// (MovementSystem.ScheduleMoveJob(agent, destination) -&gt; NavJobExecutor.Submit(origin, destination)), computes it a few
    /// frames later with NavMesh.CalculatePath(job.Origin, job.Target, AllAreas) and steers the body itself along
    /// Movement.Path / Movement.CurrentCorner. So BT matches that query back to the bot: the destination the schedule
    /// method was given is the job's target unchanged, and its origin is the bot's own position (snapped to the NavMesh).
    /// As for the pause hooks, every hook is found by shape (no ORBIT version, no parameter name).
    /// </summary>
    internal static class OrbitRoutePolicy
    {
        /// <summary>The job's origin is the bot's position snapped to the NavMesh (SamplePosition, 1.5 m) - this close.</summary>
        internal const float OriginToleranceMetres = 3f;
        /// <summary>ORBIT computes a queued job within a few frames; an entry older than this is dropped unmatched.</summary>
        internal const float PendingSeconds = 10f;
        internal const int MaxPending = 64;
        /// <summary>ORBIT steered this bot along its own route this recently (its per-bot movement update ran with a route).</summary>
        internal const float DrivenSeconds = 1f;

        /// <summary>The schedule method: Schedule...Job, or a name with Move and Job (ScheduleMoveJob, a renamed QueueMoveJob).</summary>
        internal static bool ScheduleNameMatches(string method)
            => !string.IsNullOrEmpty(method) && Has(method, "Job") &&
               (method.StartsWith("Schedule", StringComparison.Ordinal) || Has(method, "Move"));

        /// <summary>The whole schedule shape: a movement type, an instance method, a Vector3 destination, a parameter that leads to the bot.</summary>
        internal static bool ScheduleMatches(string typeName, string method, bool isStatic, bool hasVector3, bool botResolvable)
            => !isStatic && hasVector3 && botResolvable && MoverAdapterPolicy.MovementType(typeName) && ScheduleNameMatches(method);

        /// <summary>The route state of an ORBIT agent: a field whose type holds the corners (Vector3[]) and an int named ...Corner.</summary>
        internal static bool CornerFieldName(string name) => !string.IsNullOrEmpty(name) && Has(name, "Corner");

        /// <summary>This CalculatePath is the job a general bot's schedule queued: the same target exactly, the origin near the bot.</summary>
        internal static bool SameJob(float tx, float ty, float tz, float qx, float qy, float qz, float ox, float oz, float sx, float sz)
        {
            if (tx != qx || ty != qy || tz != qz) return false;
            float dx = ox - sx, dz = oz - sz;
            return dx * dx + dz * dz <= OriginToleranceMetres * OriginToleranceMetres;
        }

        internal static bool Expired(float now, float at) => now - at > PendingSeconds;

        internal static bool Driven(float now, float lastActive) => lastActive >= 0f && now - lastActive <= DrivenSeconds;

        /// <summary>The corner ORBIT walks to after the hand-back: the one after the link's far end (clamped), -1 for no route.</summary>
        internal static int AdvanceIndex(int startIndex, int corners)
        {
            if (corners < 2 || startIndex < 0) return -1;
            return Math.Min(startIndex + 2, corners - 1);
        }

        private static bool Has(string s, string part) => s.IndexOf(part, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// RC173b: ORBIT's own routes for the general bots. (1) The schedule hook remembers which general bot asked for a path to
    /// which destination; (2) NavQueryObserver gives that one CalculatePath the bot's link areas (GeneralBots.OwnPathAreas -
    /// the same rule as its own GoToPoint); (3) the agent reads the route ORBIT follows (<see cref="AgentRoute"/>), takes the
    /// crossing over, and hands back by moving ORBIT's current corner past the link. Any missing hook only leaves ORBIT's
    /// routes on the plain NavMesh, as before.
    /// </summary>
    internal static class OrbitRoutes
    {
        private sealed class ScheduleHook
        {
            internal int BotArg, TargetArg;
            internal Func<object, BotOwner> Bot;
        }

        private struct PendingJob
        {
            internal BotOwner Bot;
            internal Vector3 Target, Origin;
            internal float At;
        }

        private sealed class RouteAccess
        {
            internal FieldInfo Move, Path, Corner;
        }

        private sealed class Driven
        {
            internal object Agent;
            internal RouteAccess Access;
            internal float LastActive = -1f, LastWrote = -1f;
        }

        private static readonly Dictionary<MethodBase, ScheduleHook> Schedules = new Dictionary<MethodBase, ScheduleHook>();
        private static readonly List<PendingJob> Pending = new List<PendingJob>();
        private static readonly Dictionary<Type, RouteAccess> Access = new Dictionary<Type, RouteAccess>();
        private static readonly Dictionary<string, Driven> ByBot = new Dictionary<string, Driven>(StringComparer.Ordinal);

        internal static int ScheduleHooks;
        internal static string Error;
        internal static long JobsRecorded, JobsMatched, JobsGivenLinks, JobsExpired, RoutesRead, CornerAdvances, CornerAdvanceMisses, ReissuesLeftToOrbit, RouteStateMissing;

        internal static int PendingCount => Pending.Count;

        /// <summary>From MoverAdapters.EnsureInstalled: the schedule methods of ORBIT, found by shape.</summary>
        internal static void Install(Harmony harmony, Assembly orbit)
        {
            if (orbit == null) return;
            try
            {
                Type[] types;
                try { types = orbit.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                var prefix = new HarmonyMethod(typeof(OrbitRoutes), nameof(SchedulePrefix)) { priority = Priority.First };
                foreach (Type t in types)
                {
                    if (t == null || t.IsInterface || t.ContainsGenericParameters || !MoverAdapterPolicy.MovementType(t.Name)) continue;
                    MethodInfo[] methods;
                    try { methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                    catch { continue; }
                    foreach (MethodInfo m in methods)
                    {
                        if (m.IsAbstract || m.ContainsGenericParameters || !OrbitRoutePolicy.ScheduleNameMatches(m.Name)) continue;
                        ParameterInfo[] ps;
                        try { ps = m.GetParameters(); } catch { continue; }
                        int target = -1, botArg = -1; Func<object, BotOwner> resolve = null;
                        for (int i = 0; i < ps.Length; i++)
                        {
                            Type pt = ps[i].ParameterType;
                            if (target < 0 && pt == typeof(Vector3)) target = i;
                            if (botArg < 0 && !pt.IsValueType && !pt.IsByRef && (resolve = MoverAdapters.ResolverFor(pt)) != null) botArg = i;
                        }
                        if (!OrbitRoutePolicy.ScheduleMatches(t.Name, m.Name, m.IsStatic, target >= 0, botArg >= 0) || Schedules.ContainsKey(m)) continue;
                        try
                        {
                            Schedules[m] = new ScheduleHook { BotArg = botArg, TargetArg = target, Bot = resolve };
                            harmony.Patch(m, prefix: prefix);
                            MoverAdapters.HookNames.Add("OrbitRoute:" + t.FullName + "." + m.Name);
                            ScheduleHooks++;
                        }
                        catch (Exception ex)
                        {
                            Schedules.Remove(m);
                            V2Log.Warning("[BT][CoreV2] ORBIT route hook " + t.FullName + "." + m.Name + ": " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex) { Error = ex.GetType().Name + ": " + ex.Message; }
        }

        /// <summary>A general bot asks ORBIT for a path: remember its destination (the job's target) and its position.</summary>
        private static void SchedulePrefix(MethodBase __originalMethod, object[] __args)
        {
            try
            {
                if (!GeneralBots.On || !GeneralBots.Any || NavQueryObserver.BtAreaMask == 0 || __originalMethod == null || __args == null) return;
                if (!Schedules.TryGetValue(__originalMethod, out ScheduleHook h) || h.BotArg >= __args.Length || h.TargetArg >= __args.Length) return;
                object arg = __args[h.BotArg];
                if (arg == null || !(__args[h.TargetArg] is Vector3 target)) return;
                BotOwner bot = h.Bot(arg);
                if (bot == null || !GeneralBots.IsGeneral(bot)) return;
                float now = Time.time;
                Prune(now);
                if (Pending.Count >= OrbitRoutePolicy.MaxPending) Pending.RemoveAt(0);
                Pending.Add(new PendingJob { Bot = bot, Target = target, Origin = bot.Position, At = now });
                JobsRecorded++;
            }
            catch { }
        }

        /// <summary>
        /// From NavQueryObserver (outside any BT scope): the link areas this CalculatePath may use - the general bot's own
        /// areas when it is the job that bot's schedule queued, else 0 (the plain NavMesh).
        /// </summary>
        internal static int TakeVisible(Vector3 source, Vector3 target)
        {
            try
            {
                float now = Time.time;
                for (int i = 0; i < Pending.Count; i++)
                {
                    PendingJob p = Pending[i];
                    if (!OrbitRoutePolicy.SameJob(p.Target.x, p.Target.y, p.Target.z, target.x, target.y, target.z, p.Origin.x, p.Origin.z, source.x, source.z)) continue;
                    Pending.RemoveAt(i);
                    JobsMatched++;
                    if (OrbitRoutePolicy.Expired(now, p.At) || p.Bot == null || p.Bot.IsDead) return 0;
                    int areas = GeneralBots.OwnPathAreas(p.Bot);
                    if (areas != 0) { JobsGivenLinks++; GeneralBots.PathScopes++; }
                    return areas;
                }
            }
            catch { }
            return 0;
        }

        private static void Prune(float now)
        {
            for (int i = Pending.Count - 1; i >= 0; i--)
                if (OrbitRoutePolicy.Expired(now, Pending[i].At)) { Pending.RemoveAt(i); JobsExpired++; }
        }

        /// <summary>
        /// From the ORBIT per-bot movement update (MoverAdapters' pause hook), for a general bot: the agent object (its route
        /// state), when ORBIT last steered it along a route, and whether this update writes (it is not paused).
        /// </summary>
        internal static void Note(BotOwner bot, object agent, bool paused)
        {
            if (bot?.ProfileId == null || agent == null) return;
            if (!ByBot.TryGetValue(bot.ProfileId, out Driven d)) ByBot[bot.ProfileId] = d = new Driven();
            if (!ReferenceEquals(d.Agent, agent)) { d.Agent = agent; d.Access = AccessFor(agent.GetType()); }
            if (d.Access == null) return;
            float now = Time.time;
            bool route = Corners(d, out _, out _) != null;
            if (paused || route) d.LastActive = now;
            if (!paused && route) d.LastWrote = now;
        }

        /// <summary>The route state on an ORBIT agent: a field whose type holds the corners (Vector3[]) and a ...Corner int.</summary>
        private static RouteAccess AccessFor(Type agentType)
        {
            if (Access.TryGetValue(agentType, out RouteAccess a)) return a;
            a = null;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                foreach (FieldInfo f in agentType.GetFields(all))
                {
                    Type ft = f.FieldType;
                    if (ft.IsValueType || ft == typeof(string)) continue;
                    FieldInfo path = null, corner = null;
                    foreach (FieldInfo g in ft.GetFields(all))
                    {
                        if (path == null && g.FieldType == typeof(Vector3[])) path = g;
                        else if (corner == null && g.FieldType == typeof(int) && OrbitRoutePolicy.CornerFieldName(g.Name)) corner = g;
                    }
                    if (path != null && corner != null) { a = new RouteAccess { Move = f, Path = path, Corner = corner }; break; }
                }
            }
            catch { a = null; }
            if (a == null) RouteStateMissing++;
            Access[agentType] = a;
            return a;
        }

        private static Vector3[] Corners(Driven d, out object move, out int index)
        {
            move = null; index = -1;
            move = d.Access.Move.GetValue(d.Agent);
            if (move == null) return null;
            var corners = d.Access.Path.GetValue(move) as Vector3[];
            if (corners == null || corners.Length < 2) return null;
            index = (int)d.Access.Corner.GetValue(move);
            return corners;
        }

        /// <summary>ORBIT steers this general bot along its own route (recently, or the agent holds it now).</summary>
        internal static bool Drives(BotOwner bot)
            => bot?.ProfileId != null && ByBot.Count > 0 && ByBot.TryGetValue(bot.ProfileId, out Driven d) && d.Access != null &&
               OrbitRoutePolicy.Driven(Time.time, d.LastActive);

        /// <summary>The route ORBIT follows: the movement state (constant per bot), its corners (a new array per re-path), the corner it walks to.</summary>
        internal static bool TryGetRoute(BotOwner bot, out object route, out Vector3[] corners, out int index)
        {
            route = null; corners = null; index = -1;
            try
            {
                if (!Drives(bot) || !ByBot.TryGetValue(bot.ProfileId, out Driven d)) return false;
                corners = Corners(d, out route, out index);
                if (corners == null) { route = null; return false; }
                RoutesRead++;
                return true;
            }
            catch { route = null; corners = null; index = -1; return false; }
        }

        /// <summary>Hand-back: ORBIT keeps the route it had at takeover and walks on from the corner after the link.</summary>
        internal static bool AdvanceCorner(BotOwner bot, object route, Vector3[] expected, int startIndex)
        {
            try
            {
                if (route == null || expected == null || bot?.ProfileId == null || !ByBot.TryGetValue(bot.ProfileId, out Driven d) || d.Access == null) { CornerAdvanceMisses++; return false; }
                object move = d.Access.Move.GetValue(d.Agent);
                if (!ReferenceEquals(move, route) || !ReferenceEquals(d.Access.Path.GetValue(move), expected)) { CornerAdvanceMisses++; return false; }
                int next = OrbitRoutePolicy.AdvanceIndex(startIndex, expected.Length);
                if (next < 0) { CornerAdvanceMisses++; return false; }
                d.Access.Corner.SetValue(move, next);
                CornerAdvances++;
                return true;
            }
            catch { CornerAdvanceMisses++; return false; }
        }

        /// <summary>The hand-back: ORBIT's movement update ran (not paused) at or after this time.</summary>
        internal static bool WroteSince(BotOwner bot, float since)
            => bot?.ProfileId != null && ByBot.TryGetValue(bot.ProfileId, out Driven d) && d.LastWrote >= since;

        internal static void ResetRaid()
        {
            Pending.Clear();
            ByBot.Clear();
            JobsRecorded = JobsMatched = JobsGivenLinks = JobsExpired = RoutesRead = CornerAdvances = CornerAdvanceMisses = ReissuesLeftToOrbit = 0;
        }

        internal static object Summary() => new
        {
            scheduleHooks = ScheduleHooks, routeState = Access.Count == 0 ? "notSeenYet" : RouteStateMissing > 0 ? "missing" : "found",
            orbitDriven = ByBot.Count, jobsRecorded = JobsRecorded, jobsMatched = JobsMatched, jobsGivenLinks = JobsGivenLinks,
            jobsExpired = JobsExpired, cornerAdvances = CornerAdvances, cornerAdvanceMisses = CornerAdvanceMisses,
            reissuesLeftToOrbit = ReissuesLeftToOrbit, error = Error
        };
    }

    /// <summary>
    /// RC173b: the route an agent reads - ORBIT's own route for a general bot ORBIT steers, else BotMover's path (every
    /// other brain, PIT followers and F12 test bots as before). RC221: SAIN's own route for a general bot SAIN steers, after ORBIT's.
    /// </summary>
    internal static class AgentRoute
    {
        internal static bool TryGet(BotOwner bot, bool general, out object route, out Vector3[] corners, out int index)
            => TryGet(bot, general, general, out route, out corners, out index);

        /// <summary>RC242: <paramref name="ownRoute"/> - the route the bot's own combat logic follows is read too (a follower in a fight).</summary>
        internal static bool TryGet(BotOwner bot, bool general, bool ownRoute, out object route, out Vector3[] corners, out int index)
        {
            // RC173l: a mover registered through TraversalApi first (it usually pauses BotMover), then ORBIT, then BotMover
            if (general && global::BotTraversal.Api.ExternalMovers.Any && global::BotTraversal.Api.ExternalMovers.TryGetRoute(bot, out route, out corners, out index)) return true;
            if (general && OrbitRoutes.TryGetRoute(bot, out route, out corners, out index)) return true;
            if ((general || ownRoute) && SainRoutes.TryGetRoute(bot, out route, out corners, out index)) return true;   // RC221: SAIN's own route; RC242: a follower's too
            bool ok = BotMoverAdapter.TryGetPath(bot, out AbstractBotPath p, out corners, out index);
            route = ok ? p : null;
            return ok;
        }

        /// <summary>The route's destination: BotMover's target, or the last corner of ORBIT's route.</summary>
        internal static Vector3? Destination(BotOwner bot, object route, Vector3[] corners)
            => route is global::BotTraversal.Api.ExternalRoute er ? global::BotTraversal.Api.ExternalMovers.Destination(er)   // RC173l
               : route is AbstractBotPath || route == null ? BotMoverAdapter.Destination(bot)
               : corners != null && corners.Length > 0 ? corners[corners.Length - 1] : (Vector3?)null;

        internal static bool AdvanceCorner(BotOwner bot, object route, Vector3[] corners, int startIndex)
            => route is AbstractBotPath p ? BotMoverAdapter.AdvanceCorner(bot, p, startIndex + 2)
               : route is global::BotTraversal.Api.ExternalRoute er ? global::BotTraversal.Api.ExternalMovers.AdvanceCorner(bot, er, corners, startIndex)   // RC173l
               : SainRoutes.IsRoute(route) ? SainRoutes.AdvanceCorner(bot, route, corners, startIndex)   // RC221
               : OrbitRoutes.AdvanceCorner(bot, route, corners, startIndex);

        /// <summary>The consumer writes again after the hand-back (BotMover moving, or ORBIT's movement update ran).</summary>
        internal static bool ConsumerWrote(BotOwner bot, object route, float since)
            => route is global::BotTraversal.Api.ExternalRoute ? true   // RC173l: the external mover is resumed after the agent's tick (ExternalMovers.Tick)
               : route is AbstractBotPath || route == null ? BotMoverAdapter.IsWriting(bot)
               : SainRoutes.IsRoute(route) ? SainRoutes.WroteSince(bot, since) || BotMoverAdapter.IsWriting(bot)   // RC221
               : OrbitRoutes.WroteSince(bot, since) || BotMoverAdapter.IsWriting(bot);

        internal static bool OrbitRoute(object route) => route != null && !(route is AbstractBotPath) && !(route is global::BotTraversal.Api.ExternalRoute) && !SainRoutes.IsRoute(route);   // RC173l, RC221

        /// <summary>RC221: a route of SAIN's own mover.</summary>
        internal static bool SainRoute(object route) => SainRoutes.IsRoute(route);

        /// <summary>RC173l: a route of a mover registered through TraversalApi.</summary>
        internal static bool ExternalRoute(object route) => route is global::BotTraversal.Api.ExternalRoute;
    }
}
