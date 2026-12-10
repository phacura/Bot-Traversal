#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Routing
{
    /// <summary>
    /// RC173 pure hook-matching rules. The user: as with PIT Fireteam, no SAIN / ORBIT version is written into BT - after
    /// an update of either mod the adapters must still find their hooks. A hook is found by its shape, not by a version:
    /// a movement type (its name has "Move"), a method with a known name or the same words in its name, a Vector3 for the
    /// direction (SAIN) and a parameter that leads to the bot (a BotOwner, or an object with a BotOwner field or property).
    /// Nothing is matched by parameter name, offset or assembly version.
    /// </summary>
    internal static class MoverAdapterPolicy
    {
        internal enum HookKind { SainMove, SainLook, OrbitMove, OrbitSupport, SainTurn }

        internal static readonly string[] SainMoveNames = { "SetTargetMoveDirection" };
        internal static readonly string[] SainLookNames = { "SetTargetLookDirection" };
        internal static readonly string[] OrbitMoveNames = { "UpdateMovement" };
        /// <summary>
        /// RC217: ORBIT's per-bot body-support watch (ORBIT 3.5.0 MovementSystem.ObserveAwakeRecovery). It runs in ORBIT's
        /// per-bot loop before the movement update, so pausing that update did not pause it: a bot in the air longer than
        /// its limit (a drop of a link) was put back where it stood. Found by the words Observe ... Recovery, no version.
        /// </summary>
        internal static readonly string[] OrbitSupportNames = { "ObserveAwakeRecovery" };
        /// <summary>
        /// RC222: SAIN's own body turn (today PlayerMovementController.RotatePlayer, run every frame from SAIN's smooth-turn
        /// patch on BotSteering). It turns the body toward SAIN's last look target, so pausing SetTargetLookDirection did not stop
        /// it: raid 20261205-140439, a vault entry held 3 s at 29.8 degrees while BT turned the body 1611 degrees and SAIN turned
        /// it back. Found by the word Rotate at the start of the name, no version.
        /// </summary>
        internal static readonly string[] SainTurnNames = { "RotatePlayer" };

        /// <summary>The declaring type is a movement type (SAIN PlayerMovementController, ORBIT MovementSystem, a renamed one).</summary>
        internal static bool MovementType(string typeName)
            => !string.IsNullOrEmpty(typeName) && typeName.IndexOf("Move", StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The method name: a known name, or a name with the same words (SetTarget...Move...Direction, Update...Movement).</summary>
        internal static bool NameMatches(HookKind kind, string method)
        {
            if (string.IsNullOrEmpty(method)) return false;
            switch (kind)
            {
                case HookKind.SainMove:
                    return Array.IndexOf(SainMoveNames, method) >= 0 || (method.StartsWith("Set", StringComparison.Ordinal) && Has(method, "Move") && Has(method, "Direction"));
                case HookKind.SainLook:
                    return Array.IndexOf(SainLookNames, method) >= 0 || (method.StartsWith("Set", StringComparison.Ordinal) && Has(method, "Look") && Has(method, "Direction"));
                case HookKind.OrbitSupport:
                    return Array.IndexOf(OrbitSupportNames, method) >= 0 || (method.StartsWith("Observe", StringComparison.Ordinal) && Has(method, "Recovery"));
                case HookKind.SainTurn:   // RC222
                    return Array.IndexOf(SainTurnNames, method) >= 0 || method.StartsWith("Rotate", StringComparison.Ordinal);
                default:
                    return Array.IndexOf(OrbitMoveNames, method) >= 0 || (method.StartsWith("Update", StringComparison.Ordinal) && Has(method, "Movement"));
            }
        }

        /// <summary>The whole shape: movement type, name, a Vector3 for SAIN's direction, a parameter that leads to the bot.</summary>
        internal static bool Matches(HookKind kind, string typeName, string method, bool isStatic, bool hasVector3, bool botResolvable)
            => !isStatic && botResolvable && MovementType(typeName) && NameMatches(kind, method) &&
               (kind == HookKind.OrbitMove || kind == HookKind.OrbitSupport || kind == HookKind.SainTurn || hasVector3);   // RC222: SainTurn

        /// <summary>adapter.status: notInstalled / active / hookNotFound (the mod is there, no hook of that shape: general bots off).</summary>
        internal static string Status(bool installed, int hooks) => !installed ? "notInstalled" : hooks > 0 ? "active" : "hookNotFound";

        private static bool Has(string s, string part) => s.IndexOf(part, StringComparison.Ordinal) >= 0;
    }

    /// <summary>
    /// RC173: SAIN and ORBIT adapters. While a Core v2 agent holds a bot's body (Approach .. Rejoin), SAIN's movement and look
    /// writes and ORBIT's per-agent movement update are skipped for that bot, as BotMover's output already is (the anti-snap
    /// patches). Installed on the first raid frame (both load after Bot Traversal); every hook is found by its shape
    /// (<see cref="MoverAdapterPolicy"/>), and each failure only turns the general bots off (GeneralBotPolicy.DriversReady),
    /// never the mod or the raid. QuestingBots and LootingBots walk through BotMover: the native path covers them.
    /// </summary>
    internal static class MoverAdapters
    {
        internal const string SainGuid = "me.sol.sain";
        internal const string OrbitGuid = "com.chazut.orbit";

        private sealed class Hook
        {
            internal MoverAdapterPolicy.HookKind Kind;
            internal int ArgIndex;
            internal Func<object, BotOwner> Bot;
            internal FieldInfo Dormant;
        }

        private static readonly Dictionary<MethodBase, Hook> Hooks = new Dictionary<MethodBase, Hook>();
        private static readonly Dictionary<Type, Func<object, BotOwner>> Resolvers = new Dictionary<Type, Func<object, BotOwner>>();
        private static readonly Dictionary<string, bool> DormantById = new Dictionary<string, bool>(StringComparer.Ordinal);
        private static bool done;

        internal static bool SainInstalled, OrbitInstalled;
        internal static int SainMoveHooks, SainLookHooks, OrbitMoveHooks, OrbitSupportHooks, SainTurnHooks;   // RC217: OrbitSupportHooks, RC222: SainTurnHooks
        internal static string SainVersion, OrbitVersion, SainError, OrbitError;
        internal static readonly List<string> HookNames = new List<string>();
        internal static long SainMoveSkips, SainLookSkips, OrbitMoveSkips, OrbitSupportSkips, SainTurnSkips, ResolveFailures;

        internal static bool DriversReady =>
            done && GeneralBotPolicy.DriversReady(SainInstalled, SainMoveHooks > 0, OrbitInstalled, OrbitMoveHooks > 0);

        internal static bool IsDormant(BotOwner bot)
            => bot?.ProfileId != null && DormantById.Count > 0 && DormantById.TryGetValue(bot.ProfileId, out bool d) && d;

        /// <summary>First raid frame: find the hooks (once per game session; the patches stay for later raids).</summary>
        internal static void EnsureInstalled()
        {
            if (done) return;
            done = true;
            var harmony = new Harmony("bottraversal.moveradapters");
            Assembly sain = FindAssembly(SainGuid, "SAIN", out SainVersion);
            Assembly orbit = FindAssembly(OrbitGuid, "ORBIT", out OrbitVersion);
            SainInstalled = sain != null;
            OrbitInstalled = orbit != null;
            if (sain != null)
            {
                try
                {
                    SainMoveHooks = PatchAll(harmony, sain, MoverAdapterPolicy.HookKind.SainMove);
                    SainLookHooks = PatchAll(harmony, sain, MoverAdapterPolicy.HookKind.SainLook);
                }
                catch (Exception ex) { SainError = ex.GetType().Name + ": " + ex.Message; }
                // RC222: SAIN's own body turn (none in a SAIN without one: nothing to pause, not an error)
                try { SainTurnHooks = PatchAll(harmony, sain, MoverAdapterPolicy.HookKind.SainTurn); }
                catch (Exception ex) { SainError = SainError ?? ex.GetType().Name + ": " + ex.Message; }
                SainRoutes.Install(harmony, sain);   // RC221: SAIN's own path queries (found by their IL) and the route it follows
            }
            if (orbit != null)
            {
                try { OrbitMoveHooks = PatchAll(harmony, orbit, MoverAdapterPolicy.HookKind.OrbitMove); }
                catch (Exception ex) { OrbitError = ex.GetType().Name + ": " + ex.Message; }
                // RC217: ORBIT's body-support watch, when this ORBIT has one (none before 3.5.0: nothing to pause, not an error)
                try { OrbitSupportHooks = PatchAll(harmony, orbit, MoverAdapterPolicy.HookKind.OrbitSupport); }
                catch (Exception ex) { OrbitError = OrbitError ?? ex.GetType().Name + ": " + ex.Message; }
                OrbitRoutes.Install(harmony, orbit);   // RC173b: ORBIT's own path jobs (found by shape too)
            }
            V2Log.Info("[BT][CoreV2] mover adapters: SAIN " + MoverAdapterPolicy.Status(SainInstalled, SainMoveHooks) +
                " (move " + SainMoveHooks + ", look " + SainLookHooks + ", turn " + SainTurnHooks + ", route " + SainRoutes.ScopeHooks + ")" + ", ORBIT " + MoverAdapterPolicy.Status(OrbitInstalled, OrbitMoveHooks) +
                " (move " + OrbitMoveHooks + ", route " + OrbitRoutes.ScheduleHooks + ", support " + OrbitSupportHooks + "), general bots " + (DriversReady ? "ready" : "off (a pause hook is missing)"));
            WriteHooksEvent("installed");
        }

        /// <summary>
        /// RC173b: v2.adapter.hooks. Raid 20261118-201457: the hooks were found on the first raid frame, before the raid's
        /// diagnostics file was open, so neither raid file had the event - it is written again at every raid start.
        /// </summary>
        internal static void WriteHooksEvent(string when)
        {
            if (!done) return;
            V2Log.Event("v2.adapter.hooks", null, new
            {
                when,
                sain = new { installed = SainInstalled, version = SainVersion, status = MoverAdapterPolicy.Status(SainInstalled, SainMoveHooks), move = SainMoveHooks, look = SainLookHooks, turn = SainTurnHooks, route = SainRoutes.ScopeHooks, error = SainError ?? SainRoutes.Error },   // RC221: route, RC222: turn
                orbit = new { installed = OrbitInstalled, version = OrbitVersion, status = MoverAdapterPolicy.Status(OrbitInstalled, OrbitMoveHooks), move = OrbitMoveHooks, route = OrbitRoutes.ScheduleHooks, support = OrbitSupportHooks, error = OrbitError ?? OrbitRoutes.Error },
                hooks = HookNames, driversReady = DriversReady
            });
            try { global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.WriteAdapterStatus(); } catch { }
        }

        /// <summary>The plugin by its GUID, else a loaded assembly of that name (a changed GUID is still found).</summary>
        private static Assembly FindAssembly(string guid, string name, out string version)
        {
            version = null;
            try
            {
                foreach (var kv in Chainloader.PluginInfos)
                {
                    if (!string.Equals(kv.Key, guid, StringComparison.OrdinalIgnoreCase) || kv.Value == null) continue;
                    version = kv.Value.Metadata?.Version?.ToString();
                    if (kv.Value.Instance != null) return kv.Value.Instance.GetType().Assembly;
                }
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                    if (string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase)) return a;
            }
            catch { }
            return null;
        }

        private static int PatchAll(Harmony harmony, Assembly asm, MoverAdapterPolicy.HookKind kind)
        {
            int n = 0;
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { types = ex.Types; }
            var prefix = new HarmonyMethod(typeof(MoverAdapters), nameof(Prefix)) { priority = Priority.First };
            foreach (Type t in types)
            {
                if (t == null || t.IsInterface || t.ContainsGenericParameters || !MoverAdapterPolicy.MovementType(t.Name)) continue;
                MethodInfo[] methods;
                try { methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                catch { continue; }
                foreach (MethodInfo m in methods)
                {
                    if (m.IsAbstract || m.ContainsGenericParameters || !MoverAdapterPolicy.NameMatches(kind, m.Name)) continue;
                    ParameterInfo[] ps;
                    try { ps = m.GetParameters(); } catch { continue; }
                    bool hasVector3 = false; int argIndex = -1; Func<object, BotOwner> resolve = null;
                    for (int i = 0; i < ps.Length; i++)
                    {
                        Type pt = ps[i].ParameterType;
                        if (pt == typeof(Vector3)) hasVector3 = true;
                        if (argIndex < 0 && !pt.IsValueType && !pt.IsByRef && (resolve = ResolverFor(pt)) != null) argIndex = i;
                    }
                    if (!MoverAdapterPolicy.Matches(kind, t.Name, m.Name, m.IsStatic, hasVector3, argIndex >= 0)) continue;
                    if (Hooks.ContainsKey(m)) continue;
                    var hook = new Hook { Kind = kind, ArgIndex = argIndex, Bot = resolve };
                    if (kind == MoverAdapterPolicy.HookKind.OrbitMove)
                        hook.Dormant = AccessTools.Field(ps[argIndex].ParameterType, "IsDormant") is FieldInfo f && f.FieldType == typeof(bool) ? f : null;
                    try
                    {
                        Hooks[m] = hook;
                        harmony.Patch(m, prefix: prefix);
                        HookNames.Add(kind + ":" + t.FullName + "." + m.Name);
                        n++;
                    }
                    catch (Exception ex)
                    {
                        Hooks.Remove(m);
                        V2Log.Warning("[BT][CoreV2] mover adapter " + t.FullName + "." + m.Name + ": " + ex.Message);
                    }
                }
            }
            return n;
        }

        /// <summary>BotOwner itself, or the first BotOwner field / property of that type (SAIN PlayerComponent.BotOwner, ORBIT Agent.Bot).</summary>
        internal static Func<object, BotOwner> ResolverFor(Type t)
        {
            if (Resolvers.TryGetValue(t, out var r)) return r;
            r = null;
            if (typeof(BotOwner).IsAssignableFrom(t)) r = o => o as BotOwner;
            else
            {
                const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                FieldInfo field = null;
                foreach (FieldInfo f in t.GetFields(all)) if (f.FieldType == typeof(BotOwner)) { field = f; break; }
                if (field != null) r = o => field.GetValue(o) as BotOwner;
                else
                {
                    foreach (PropertyInfo p in t.GetProperties(all))
                    {
                        if (p.PropertyType != typeof(BotOwner) || p.GetIndexParameters().Length != 0) continue;
                        MethodInfo get = p.GetGetMethod(true);
                        if (get == null) continue;
                        r = o => get.Invoke(o, null) as BotOwner;
                        break;
                    }
                }
            }
            Resolvers[t] = r;
            return r;
        }

        /// <summary>Skip the mod's movement write for a bot whose body a Core v2 agent holds. Never throws (the write goes on).</summary>
        private static bool Prefix(MethodBase __originalMethod, object[] __args)
        {
            try
            {
                if (__originalMethod == null || __args == null || !Hooks.TryGetValue(__originalMethod, out Hook h)) return true;
                bool agents = AgentHost.Count > 0 || global::BotTraversal.CoreV2.Crowd.MakeWay.Active;   // RC250: a make-way step holds a body too
                bool sainRoute = h.Kind == MoverAdapterPolicy.HookKind.SainMove && SainRoutes.Active;   // RC221: SAIN's movement writes show when it drives
                if (!agents && !sainRoute && (h.Dormant == null || !GeneralBots.On)) return true;
                object arg = h.ArgIndex < __args.Length ? __args[h.ArgIndex] : null;
                if (arg == null) return true;
                BotOwner bot = h.Bot(arg);
                if (bot == null) { ResolveFailures++; return true; }
                if (h.Dormant != null && bot.ProfileId != null && GeneralBots.On)
                    DormantById[bot.ProfileId] = h.Dormant.GetValue(arg) is bool d && d;
                bool held = agents && (AgentHost.HoldsBody(bot) || global::BotTraversal.CoreV2.Crowd.MakeWay.Holds(bot));   // RC250
                // RC173b: ORBIT's route state and when it last steered this general bot (AgentRoute reads ORBIT's own route)
                if (h.Kind == MoverAdapterPolicy.HookKind.OrbitMove && GeneralBots.Any && GeneralBots.IsGeneral(bot)) OrbitRoutes.Note(bot, arg, held);
                // RC221: SAIN steers this general bot along its own route now (AgentRoute reads SAIN's route)
                // RC242: and a Core v2 follower (its own fight moves; the agent reads that route while they may cross links)
                if (sainRoute && ((GeneralBots.Any && GeneralBots.IsGeneral(bot)) || global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tracks(bot))) SainRoutes.Note(bot, held);
                if (!held) return true;
                switch (h.Kind)
                {
                    case MoverAdapterPolicy.HookKind.SainMove: SainMoveSkips++; break;
                    case MoverAdapterPolicy.HookKind.SainLook: SainLookSkips++; break;
                    case MoverAdapterPolicy.HookKind.OrbitSupport: OrbitSupportSkips++; break;   // RC217
                    case MoverAdapterPolicy.HookKind.SainTurn: SainTurnSkips++; break;   // RC222: the body turns only as BT turns it
                    default: OrbitMoveSkips++; break;
                }
                return false;
            }
            catch
            {
                ResolveFailures++;
                return true;
            }
        }

        internal static void ResetRaid()
        {
            DormantById.Clear();
            SainMoveSkips = SainLookSkips = OrbitMoveSkips = OrbitSupportSkips = SainTurnSkips = ResolveFailures = 0;
            OrbitRoutes.ResetRaid();
            SainRoutes.ResetRaid();   // RC221
        }

        internal static object Status(string which)
        {
            bool sain = which == "SAIN";
            bool installed = sain ? SainInstalled : OrbitInstalled;
            int move = sain ? SainMoveHooks : OrbitMoveHooks;
            return new
            {
                name = which,
                installed,
                version = sain ? SainVersion : OrbitVersion,
                status = !done ? "notYetChecked (first raid frame)" : MoverAdapterPolicy.Status(installed, move),
                pauseHooks = sain ? new { move = SainMoveHooks, look = SainLookHooks, turn = SainTurnHooks, route = SainRoutes.ScopeHooks } : (object)new { move = OrbitMoveHooks, route = OrbitRoutes.ScheduleHooks, support = OrbitSupportHooks },
                skips = sain ? new { move = SainMoveSkips, look = SainLookSkips, turn = SainTurnSkips } : (object)new { move = OrbitMoveSkips, support = OrbitSupportSkips },
                error = sain ? SainError : OrbitError,
                versionPinned = false,
                // RC173b: crouch links for general bots - the pose guard refuses BotOwner / BotMover pose writes while BT holds a
                // crouch, SAIN's movement and ORBIT's movement update are paused, and a lost pose hides the crouch links for the raid
                poseHold = sain ? "guarded (BotOwner/BotMover SetPose refused while held; movement writes paused)"
                                : "guarded (movement update paused while held; BotOwner/BotMover SetPose refused)"
            };
        }

        internal static object Summary() => new
        {
            checkedHooks = done, driversReady = DriversReady, sain = MoverAdapterPolicy.Status(SainInstalled, SainMoveHooks),
            orbit = MoverAdapterPolicy.Status(OrbitInstalled, OrbitMoveHooks), sainMoveSkips = SainMoveSkips, sainLookSkips = SainLookSkips,
            orbitMoveSkips = OrbitMoveSkips, orbitSupportSkips = OrbitSupportSkips, sainTurnSkips = SainTurnSkips, resolveFailures = ResolveFailures,   // RC222: sainTurnSkips
            orbitRoutes = OrbitRoutes.Summary(),   // RC173b
            sainRoutes = SainRoutes.Summary(),   // RC221
            external = global::BotTraversal.Api.ExternalMovers.Summary()   // RC173l: movers registered through TraversalApi
        };
    }
}
