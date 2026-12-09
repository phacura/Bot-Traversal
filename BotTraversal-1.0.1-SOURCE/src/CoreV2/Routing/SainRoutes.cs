#nullable disable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Routing
{
    /// <summary>
    /// RC221 pure rules for SAIN's own routes. Raids 20261204 g5 / g8: the enemies never vaulted the learned windows
    /// to chase the player outside. In combat SAIN does not walk its bots with BotOwner.GoToPoint: it asks the NavMesh itself
    /// (NavMesh.CalculatePath in its own mover, its path-to-enemy check, cover and strafe searches) and steers the body along
    /// its own corner list. Those queries never saw BT's links, so no SAIN route ever ran over a window. As for ORBIT, every
    /// hook is found by shape: a method of the mod that calls NavMesh.CalculatePath, on an object that leads to the bot; the
    /// route state is a member whose type holds a list of corners and an int named ...Index. No SAIN version, no member name
    /// of SAIN's is written here.
    /// </summary>
    internal static class SainRoutePolicy
    {
        /// <summary>SAIN steered this bot along its own route this recently (its movement write ran).</summary>
        internal const float DrivenSeconds = 1f;

        /// <summary>The path query a caller is found by: UnityEngine.AI.NavMesh.CalculatePath (every overload).</summary>
        internal static bool PathQuery(string declaringType, string method)
            => declaringType == "UnityEngine.AI.NavMesh" && method == "CalculatePath";

        /// <summary>Compiler-made code (lambdas, iterators, state machines): its object does not lead to the bot.</summary>
        internal static bool Generated(string typeName, string method)
            => (typeName != null && typeName.IndexOf('<') >= 0) || (method != null && method.IndexOf('<') >= 0);

        /// <summary>A caller BT scopes: an instance method of a class, not compiler-made, whose object leads to the bot.</summary>
        internal static bool ScopeCaller(bool isStatic, bool valueType, bool generated, bool botResolvable)
            => !isStatic && !valueType && !generated && botResolvable;

        /// <summary>A second hop to the bot only through the mod's own types (its bot component), never another player's.</summary>
        internal static bool DeepHop(bool sameAssembly, bool valueType) => sameAssembly && !valueType;

        /// <summary>The route's corner index: an int whose name has Index.</summary>
        internal static bool IndexName(string name) => !string.IsNullOrEmpty(name) && name.IndexOf("Index", StringComparison.Ordinal) >= 0;

        /// <summary>Corner lists are read in this order: a name with Corner first, then the rest.</summary>
        internal static int ListRank(string name) => !string.IsNullOrEmpty(name) && name.IndexOf("Corner", StringComparison.Ordinal) >= 0 ? 0 : 1;

        /// <summary>The member of the mover that holds the route it follows: a property before a field, Active / Current (any case) first.</summary>
        internal static int RouteMemberRank(bool property, string name)
        {
            bool active = !string.IsNullOrEmpty(name) && (name.IndexOf("Active", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("Current", StringComparison.OrdinalIgnoreCase) >= 0);
            return (property ? 0 : 2) + (active ? 0 : 1);
        }

        internal static bool Driven(float now, float lastActive) => lastActive >= 0f && now - lastActive <= DrivenSeconds;

        /// <summary>The corner SAIN walks to after the hand-back: the one after the link's far end, never back behind where SAIN already is.</summary>
        internal static int AdvanceIndex(int startIndex, int corners, int current)
        {
            int next = OrbitRoutePolicy.AdvanceIndex(startIndex, corners);
            if (next < 0) return -1;
            return Math.Max(next, Math.Min(current, corners - 1));
        }

        /// <summary>The same corners, in order (a re-read of an unchanged route gives the array read before).</summary>
        internal static bool SameCorners(Vector3[] a, IList<Vector3> b)
        {
            if (a == null || b == null || a.Length != b.Count) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }

    /// <summary>
    /// RC221: SAIN's own routes for the general bots. (1) Every method of SAIN that calls NavMesh.CalculatePath, on an object
    /// that leads to the bot (or that calls a static helper of SAIN's that does - its cover moves), opens the bot's link areas (GeneralBots.OwnPathAreas, the rule of its own GoToPoint) for its
    /// queries - SAIN's moves, its path-to-enemy check and its cover and strafe searches see the windows; (2) the agent reads
    /// the route SAIN follows (<see cref="AgentRoute"/>), takes the crossing over (SAIN's movement writes are paused, as
    /// before), and hands back by moving SAIN's corner index past the link, or leaves the re-plan to SAIN. Any missing hook
    /// only leaves SAIN on the plain NavMesh, as before.
    /// </summary>
    internal static class SainRoutes
    {
        private sealed class Caller
        {
            internal Func<object, BotOwner> Bot;
        }

        private sealed class MoverAccess
        {
            internal FieldInfo Field;
            internal MethodInfo Getter;
            internal string Name;
        }

        private sealed class RouteAccess
        {
            internal FieldInfo Index;
            internal FieldInfo[] Lists;
            internal FieldInfo[] Positions;   // null: a List<Vector3>; else the Vector3 field of the list's element
        }

        private sealed class Driven
        {
            internal object Mover;
            internal float LastActive = -1f, LastWrote = -1f;
            internal object CachedRoute;
            internal Vector3[] Cached;
        }

        private static readonly Dictionary<MethodBase, Caller> Callers = new Dictionary<MethodBase, Caller>();
        private static readonly Dictionary<Type, Func<object, BotOwner>> Resolvers = new Dictionary<Type, Func<object, BotOwner>>();
        private static readonly Dictionary<Type, MoverAccess> Movers = new Dictionary<Type, MoverAccess>();
        private static readonly Dictionary<Type, RouteAccess> Access = new Dictionary<Type, RouteAccess>();
        private static readonly Dictionary<string, Driven> ByBot = new Dictionary<string, Driven>(StringComparer.Ordinal);
        private static readonly List<Vector3> Scratch = new List<Vector3>(32);
        private static Type moverType;

        internal static int ScopeHooks, CallersFound, CallersSkipped, RelayCallers;
        internal static string Error;
        internal static long ScopedCalls, MoversNoted, RoutesRead, CornerAdvances, CornerAdvanceMisses, ReissuesLeftToSain, RouteStateMissing;

        /// <summary>The path scope is live (SAIN's queries are patched) - MoverAdapters notes SAIN's movement writes for it.</summary>
        internal static bool Active => ScopeHooks > 0 && (GeneralBots.On || global::BotTraversal.CoreV2.Follow.PitTrailDriver.Any);   // RC242: or followers

        /// <summary>From MoverAdapters.EnsureInstalled: SAIN's callers of NavMesh.CalculatePath, found by their IL.</summary>
        internal static void Install(Harmony harmony, Assembly sain)
        {
            if (sain == null) return;
            try
            {
                Type[] types;
                try { types = sain.GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                var methods = new List<MethodInfo>();
                foreach (Type t in types)
                {
                    if (t == null || t.IsInterface || t.ContainsGenericParameters) continue;
                    try
                    {
                        foreach (MethodInfo m in t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                            if (!m.IsAbstract && !m.ContainsGenericParameters) methods.Add(m);
                    }
                    catch { }
                }
                // the methods that ask the NavMesh themselves; one whose object does not lead to the bot (a static helper, a
                // value) relays the query: the mod's methods that call it are scoped in its place (one step up, no further)
                var relays = new HashSet<MethodBase>();
                var tokens = new Dictionary<int, bool>();
                foreach (MethodInfo m in methods)
                {
                    if (!Calls(m, tokens, c => SainRoutePolicy.PathQuery(c.DeclaringType?.FullName, c.Name))) continue;
                    CallersFound++;
                    if (!Scope(harmony, m)) relays.Add(m);
                }
                if (relays.Count == 0) return;
                var relayTokens = new Dictionary<int, bool>();
                foreach (MethodInfo m in methods)
                {
                    if (relays.Contains(m) || Callers.ContainsKey(m) || !Calls(m, relayTokens, c => relays.Contains(c))) continue;
                    RelayCallers++;
                    Scope(harmony, m);
                }
            }
            catch (Exception ex) { Error = ex.GetType().Name + ": " + ex.Message; }
        }

        private static HarmonyMethod prefix, finalizer;

        /// <summary>Scope one caller when its object leads to the bot; false: it is left as it is (a relay when it asks the NavMesh).</summary>
        private static bool Scope(Harmony harmony, MethodInfo m)
        {
            Type t = m.DeclaringType;
            Func<object, BotOwner> resolve = m.IsStatic || t == null || t.IsValueType ? null : ResolverFor(t);
            if (t == null || !SainRoutePolicy.ScopeCaller(m.IsStatic, t.IsValueType, SainRoutePolicy.Generated(t.Name, m.Name), resolve != null))
            {
                CallersSkipped++;
                return false;
            }
            if (Callers.ContainsKey(m)) return true;
            prefix = prefix ?? new HarmonyMethod(typeof(SainRoutes), nameof(ScopePrefix)) { priority = Priority.First };
            finalizer = finalizer ?? new HarmonyMethod(typeof(SainRoutes), nameof(ScopeFinalizer));
            try
            {
                Callers[m] = new Caller { Bot = resolve };
                harmony.Patch(m, prefix: prefix, finalizer: finalizer);
                MoverAdapters.HookNames.Add("SainRoute:" + t.FullName + "." + m.Name);
                ScopeHooks++;
                return true;
            }
            catch (Exception ex)
            {
                Callers.Remove(m);
                CallersSkipped++;
                V2Log.Warning("[BT][CoreV2] SAIN route hook " + t.FullName + "." + m.Name + ": " + ex.Message);
                return true;   // patching failed: not a relay either
            }
        }

        // ---- IL: does this method call a method that matches (NavMesh.CalculatePath, or a relay) ----

        private static Dictionary<int, OpCode> oneByte, twoByte;

        private static void BuildOpCodes()
        {
            if (oneByte != null) return;
            oneByte = new Dictionary<int, OpCode>();
            twoByte = new Dictionary<int, OpCode>();
            foreach (FieldInfo f in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (!(f.GetValue(null) is OpCode o)) continue;
                int v = (ushort)o.Value;
                if (o.Size == 1) oneByte[v & 0xFF] = o;
                else twoByte[v & 0xFF] = o;
            }
        }

        private static bool Calls(MethodInfo m, Dictionary<int, bool> tokens, Func<MethodBase, bool> match)
        {
            byte[] il;
            try { il = m.GetMethodBody()?.GetILAsByteArray(); }
            catch { return false; }
            if (il == null || il.Length == 0) return false;
            BuildOpCodes();
            Module module = m.Module;
            int i = 0;
            while (i < il.Length)
            {
                OpCode op;
                int b = il[i++];
                if (b == 0xFE)
                {
                    if (i >= il.Length || !twoByte.TryGetValue(il[i++], out op)) return false;
                }
                else if (!oneByte.TryGetValue(b, out op)) return false;
                switch (op.OperandType)
                {
                    case OperandType.InlineNone: break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar: i += 1; break;
                    case OperandType.InlineVar: i += 2; break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR: i += 8; break;
                    case OperandType.InlineSwitch:
                        if (i + 4 > il.Length) return false;
                        i += 4 + 4 * BitConverter.ToInt32(il, i);
                        break;
                    case OperandType.InlineMethod:
                        if (i + 4 > il.Length) return false;
                        int token = BitConverter.ToInt32(il, i);
                        i += 4;
                        if (op.Value != OpCodes.Call.Value && op.Value != OpCodes.Callvirt.Value) break;
                        if (!tokens.TryGetValue(token, out bool hit))
                        {
                            hit = false;
                            try
                            {
                                MethodBase callee = module.ResolveMethod(token,
                                    m.DeclaringType != null && m.DeclaringType.IsGenericType ? m.DeclaringType.GetGenericArguments() : null,
                                    m.IsGenericMethod ? m.GetGenericArguments() : null);
                                hit = callee != null && match(callee);
                            }
                            catch { hit = false; }
                            tokens[token] = hit;
                        }
                        if (hit) return true;
                        break;
                    default: i += 4; break;
                }
            }
            return false;
        }

        // ---- the bot behind a caller's object ----

        /// <summary>The object leads to the bot: MoverAdapters' rule (itself, a BotOwner field / property), or one more hop through the mod's own type.</summary>
        internal static Func<object, BotOwner> ResolverFor(Type t)
        {
            if (Resolvers.TryGetValue(t, out var r)) return r;
            r = MoverAdapters.ResolverFor(t);
            if (r == null)
            {
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                try
                {
                    for (Type k = t; k != null && k != typeof(object) && r == null; k = k.BaseType)
                    {
                        foreach (FieldInfo f in k.GetFields(all | BindingFlags.DeclaredOnly))
                        {
                            Type ft = f.FieldType;
                            if (ft == typeof(string) || !SainRoutePolicy.DeepHop(ft.Assembly == t.Assembly, ft.IsValueType)) continue;
                            Func<object, BotOwner> inner = MoverAdapters.ResolverFor(ft);
                            if (inner == null) continue;
                            FieldInfo hop = f;
                            r = o => hop.GetValue(o) is object v ? inner(v) : null;
                            break;
                        }
                    }
                }
                catch { r = null; }
            }
            Resolvers[t] = r;
            return r;
        }

        // ---- the scope ----

        private static void ScopePrefix(MethodBase __originalMethod, object __instance, out bool __state)
        {
            __state = false;
            try
            {
                // RC242: a Core v2 follower's own fight moves too (FightTraversalPolicy.ScopesOwnQueries)
                bool generals = GeneralBots.On && GeneralBots.Any, followers = global::BotTraversal.CoreV2.Follow.PitTrailDriver.Any;
                if (__instance == null || __originalMethod == null || (!generals && !followers) || NavQueryObserver.BtAreaMask == 0) return;
                if (!Callers.TryGetValue(__originalMethod, out Caller c)) return;
                BotOwner bot = c.Bot(__instance);
                if (bot == null || bot.IsDead) return;
                bool general = generals && GeneralBots.IsGeneral(bot);
                bool follower = !general && followers && global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tracks(bot);
                if (!general && !follower) return;
                NoteMover(bot, __instance);
                if (!global::BotTraversal.CoreV2.Follow.FightTraversalPolicy.ScopesOwnQueries(general, follower, follower && global::BotTraversal.CoreV2.Follow.PitTrailDriver.OwnRouteLinks(bot))) return;
                int areas = general ? GeneralBots.OwnPathAreas(bot) : global::BotTraversal.CoreV2.Follow.PitTrailDriver.OwnPathAreas(bot);
                if (areas == 0) return;
                __state = NavQueryObserver.PushScope(areas);
                if (!__state) return;
                ScopedCalls++;
                if (general) GeneralBots.PathScopes++;
                else { global::BotTraversal.CoreV2.Follow.PitTrailDriver.FightRouteScopes++; global::BotTraversal.CoreV2.Follow.PitTrailDriver.OwnPathScopes++; }
            }
            catch { __state = false; }
        }

        private static void ScopeFinalizer(bool __state)
        {
            if (__state) NavQueryObserver.PopScope();
        }

        // ---- the route SAIN follows ----

        /// <summary>The caller's object is SAIN's mover (it holds a route) - kept per bot; the first such type is the mover type.</summary>
        private static void NoteMover(BotOwner bot, object instance)
        {
            Type t = instance.GetType();
            if (moverType != null && t != moverType) return;
            MoverAccess a = MoverAccessFor(t);
            if (a == null || bot.ProfileId == null) return;
            moverType = t;
            if (!ByBot.TryGetValue(bot.ProfileId, out Driven d)) ByBot[bot.ProfileId] = d = new Driven();
            if (!ReferenceEquals(d.Mover, instance)) { d.Mover = instance; d.CachedRoute = null; d.Cached = null; MoversNoted++; }
        }

        /// <summary>The member of the mover that holds the route it follows, found by shape (<see cref="SainRoutePolicy.RouteMemberRank"/>).</summary>
        private static MoverAccess MoverAccessFor(Type t)
        {
            if (Movers.TryGetValue(t, out MoverAccess a)) return a;
            a = null;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                var routeTypes = new List<Type>();
                var fields = new List<FieldInfo>();
                for (Type k = t; k != null && k != typeof(object); k = k.BaseType)
                    foreach (FieldInfo f in k.GetFields(all | BindingFlags.DeclaredOnly))
                    {
                        Type ft = f.FieldType;
                        if (ft.IsValueType || ft == typeof(string)) continue;
                        fields.Add(f);
                        if (!ft.IsInterface && !ft.IsAbstract && AccessFor(ft, false) != null && !routeTypes.Contains(ft)) routeTypes.Add(ft);
                    }
                if (routeTypes.Count > 0)
                {
                    int best = int.MaxValue;
                    foreach (PropertyInfo p in t.GetProperties(all))
                    {
                        if (p.GetIndexParameters().Length != 0 || !Leads(p.PropertyType, routeTypes)) continue;
                        MethodInfo get = p.GetGetMethod(true);
                        int rank = SainRoutePolicy.RouteMemberRank(true, p.Name);
                        if (get != null && !get.IsStatic && rank < best) { best = rank; a = new MoverAccess { Getter = get, Name = p.Name }; }
                    }
                    foreach (FieldInfo f in fields)
                    {
                        if (!Leads(f.FieldType, routeTypes)) continue;
                        int rank = SainRoutePolicy.RouteMemberRank(false, f.Name);
                        if (rank < best) { best = rank; a = new MoverAccess { Field = f, Name = f.Name }; }
                    }
                }
            }
            catch { a = null; }
            Movers[t] = a;
            return a;
        }

        private static bool Leads(Type declared, List<Type> routeTypes)
        {
            if (declared == null || declared.IsValueType || declared == typeof(string)) return false;
            foreach (Type r in routeTypes) if (declared.IsAssignableFrom(r)) return true;
            return false;
        }

        /// <summary>A route object: an int ...Index and a list of corners (Vector3, or a struct with a Vector3 in it), or a Vector3[].</summary>
        private static RouteAccess AccessFor(Type routeType, bool count)
        {
            if (Access.TryGetValue(routeType, out RouteAccess a)) return a;
            a = null;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            try
            {
                FieldInfo index = null;
                var lists = new List<KeyValuePair<FieldInfo, FieldInfo>>();
                for (Type k = routeType; k != null && k != typeof(object); k = k.BaseType)
                    foreach (FieldInfo f in k.GetFields(all | BindingFlags.DeclaredOnly))
                    {
                        Type ft = f.FieldType;
                        if (index == null && ft == typeof(int) && SainRoutePolicy.IndexName(f.Name)) { index = f; continue; }
                        if (ft == typeof(Vector3[]) || ft == typeof(List<Vector3>)) { lists.Add(new KeyValuePair<FieldInfo, FieldInfo>(f, null)); continue; }
                        if (!ft.IsGenericType || ft.GetGenericTypeDefinition() != typeof(List<>)) continue;
                        Type e = ft.GetGenericArguments()[0];
                        if (!e.IsValueType || e.IsPrimitive) continue;
                        FieldInfo pos = null;
                        foreach (FieldInfo g in e.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                            if (g.FieldType == typeof(Vector3)) { pos = g; break; }
                        if (pos != null) lists.Add(new KeyValuePair<FieldInfo, FieldInfo>(f, pos));
                    }
                if (index != null && lists.Count > 0)
                {
                    lists.Sort((x, y) => SainRoutePolicy.ListRank(x.Key.Name).CompareTo(SainRoutePolicy.ListRank(y.Key.Name)));
                    a = new RouteAccess { Index = index, Lists = new FieldInfo[lists.Count], Positions = new FieldInfo[lists.Count] };
                    for (int i = 0; i < lists.Count; i++) { a.Lists[i] = lists[i].Key; a.Positions[i] = lists[i].Value; }
                }
            }
            catch { a = null; }
            if (a == null && count) RouteStateMissing++;
            Access[routeType] = a;
            return a;
        }

        private static object RouteOf(Driven d)
        {
            if (d?.Mover == null || moverType == null || !Movers.TryGetValue(moverType, out MoverAccess m) || m == null) return null;
            return m.Getter != null ? m.Getter.Invoke(d.Mover, null) : m.Field.GetValue(d.Mover);
        }

        /// <summary>The corners of the route (the first list with two or more), as one array per unchanged route.</summary>
        private static Vector3[] Corners(Driven d, object route, RouteAccess a, out int index)
        {
            index = (int)a.Index.GetValue(route);
            Scratch.Clear();
            for (int i = 0; i < a.Lists.Length && Scratch.Count < 2; i++)
            {
                Scratch.Clear();
                object v = a.Lists[i].GetValue(route);
                if (v is Vector3[] arr) { Scratch.AddRange(arr); continue; }
                if (v is List<Vector3> lv) { Scratch.AddRange(lv); continue; }
                if (!(v is IList list) || a.Positions[i] == null) continue;
                for (int j = 0; j < list.Count; j++) if (list[j] is object item) Scratch.Add((Vector3)a.Positions[i].GetValue(item));
            }
            if (Scratch.Count < 2) return null;
            if (ReferenceEquals(d.CachedRoute, route) && SainRoutePolicy.SameCorners(d.Cached, Scratch)) return d.Cached;
            d.CachedRoute = route;
            d.Cached = Scratch.ToArray();
            return d.Cached;
        }

        /// <summary>From MoverAdapters (SAIN's movement write, for a general bot): SAIN moves it now; it writes when the agent does not hold it.</summary>
        internal static void Note(BotOwner bot, bool held)
        {
            if (bot?.ProfileId == null || !ByBot.TryGetValue(bot.ProfileId, out Driven d)) return;
            float now = Time.time;
            d.LastActive = now;
            if (!held) d.LastWrote = now;
        }

        /// <summary>SAIN steers this general bot along its own route (its movement write ran within a second).</summary>
        internal static bool Drives(BotOwner bot)
            => bot?.ProfileId != null && ByBot.Count > 0 && ByBot.TryGetValue(bot.ProfileId, out Driven d) && d.Mover != null &&
               SainRoutePolicy.Driven(Time.time, d.LastActive);

        /// <summary>The route SAIN follows: the route object (SAIN re-uses a few), its corners (one array per unchanged route), the corner it walks to.</summary>
        internal static bool TryGetRoute(BotOwner bot, out object route, out Vector3[] corners, out int index)
        {
            route = null; corners = null; index = -1;
            try
            {
                if (!Drives(bot) || !ByBot.TryGetValue(bot.ProfileId, out Driven d)) return false;
                route = RouteOf(d);
                RouteAccess a = route != null ? AccessFor(route.GetType(), true) : null;
                if (a == null) { route = null; return false; }
                corners = Corners(d, route, a, out index);
                if (corners == null || index < 0 || index >= corners.Length) { route = null; corners = null; index = -1; return false; }
                RoutesRead++;
                return true;
            }
            catch { route = null; corners = null; index = -1; return false; }
        }

        /// <summary>A route object of SAIN's (its type has the route shape and a mover holds it).</summary>
        internal static bool IsRoute(object route)
            => route != null && moverType != null && Access.TryGetValue(route.GetType(), out RouteAccess a) && a != null;

        /// <summary>Hand-back: SAIN keeps the route it had at takeover and walks on from the corner after the link.</summary>
        internal static bool AdvanceCorner(BotOwner bot, object route, Vector3[] expected, int startIndex)
        {
            try
            {
                if (route == null || expected == null || bot?.ProfileId == null || !ByBot.TryGetValue(bot.ProfileId, out Driven d)) { CornerAdvanceMisses++; return false; }
                RouteAccess a = AccessFor(route.GetType(), false);
                if (a == null || !ReferenceEquals(RouteOf(d), route) || !ReferenceEquals(Corners(d, route, a, out int current), expected)) { CornerAdvanceMisses++; return false; }
                int next = SainRoutePolicy.AdvanceIndex(startIndex, expected.Length, current);
                if (next < 0) { CornerAdvanceMisses++; return false; }
                a.Index.SetValue(route, next);
                CornerAdvances++;
                return true;
            }
            catch { CornerAdvanceMisses++; return false; }
        }

        /// <summary>The hand-back: SAIN's movement write ran (not paused) at or after this time.</summary>
        internal static bool WroteSince(BotOwner bot, float since)
            => bot?.ProfileId != null && ByBot.TryGetValue(bot.ProfileId, out Driven d) && d.LastWrote >= since;

        internal static int DrivenNow(IEnumerable<BotOwner> bots)
        {
            int n = 0;
            if (ByBot.Count == 0 || bots == null) return 0;
            foreach (BotOwner b in bots) if (b != null && !b.IsDead && Drives(b)) n++;
            return n;
        }

        internal static void ResetRaid()
        {
            ByBot.Clear();
            ScopedCalls = MoversNoted = RoutesRead = CornerAdvances = CornerAdvanceMisses = ReissuesLeftToSain = 0;
        }

        internal static object Summary() => new
        {
            scopeHooks = ScopeHooks, callersFound = CallersFound, relayCallers = RelayCallers, callersSkipped = CallersSkipped,
            mover = moverType == null ? "notSeenYet" : moverType.Name + "." + (Movers.TryGetValue(moverType, out MoverAccess m) && m != null ? m.Name : "?"),
            routeState = Access.Count == 0 ? "notSeenYet" : RouteStateMissing > 0 ? "missing" : "found",
            sainKnown = ByBot.Count, scopedCalls = ScopedCalls, moversNoted = MoversNoted, routesRead = RoutesRead,
            cornerAdvances = CornerAdvances, cornerAdvanceMisses = CornerAdvanceMisses, reissuesLeftToSain = ReissuesLeftToSain, error = Error
        };
    }
}
