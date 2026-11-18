#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>
    /// RC164 prefix on UnityEngine.AI.NavMesh.CalculatePath (both overloads); RC166 makes it the private
    /// link gate. While BT links are published (<see cref="BtAreaMask"/> non-zero) every query has the BT
    /// areas removed from its areaMask, except BT's own scoped queries (<see cref="Scope"/>), which keep only
    /// the areas the scope names. RC166 runs in observation mode: no bot query is ever given a BT area.
    /// It also counts calls and samples the calling assembly of 1 in 64 calls.
    /// </summary>
    internal static class NavQueryObserver
    {
        private const int CallerSampleEvery = 64;
        private const int MaxCallerSamplesPerFlush = 200;

        internal static bool Installed { get; private set; }
        internal static bool FilterOverloadInstalled { get; private set; }
        internal static string InstallError { get; private set; } = string.Empty;

        /// <summary>Non-zero only inside NavLinkProbe's single-frame check.</summary>
        internal static int ForceStripMask;
        internal static int ForcedStrips;

        internal static long Calls;
        internal static long FilterCalls;

        /// <summary>RC166: union of the NavMesh areas that carry BT private links (0 = nothing published).</summary>
        internal static int BtAreaMask;
        internal static long StrippedQueries, ScopedQueries;
        private static readonly int[] scopeStack = new int[8];
        private static int scopeDepth;

        /// <summary>Pure gate rule: keep non-BT areas as requested, keep a BT area only if visible.</summary>
        internal static int GateMask(int requested, int btMask, int visible) => (requested & ~btMask) | (requested & btMask & visible);

        internal struct ScopeToken : IDisposable
        {
            private readonly bool active;
            internal ScopeToken(bool active) { this.active = active; }
            public void Dispose() { if (active && scopeDepth > 0) scopeDepth--; }
        }

        /// <summary>BT's own query scope: inside it the named BT areas are visible. Main thread only.</summary>
        internal static ScopeToken Scope(int visibleAreas)
        {
            if (scopeDepth >= scopeStack.Length) return new ScopeToken(false);
            scopeStack[scopeDepth++] = visibleAreas;
            return new ScopeToken(true);
        }

        /// <summary>RC172b2: a scope opened in a Harmony prefix and closed in its finalizer (PitOwnPathScope). False: not opened.</summary>
        internal static bool PushScope(int visibleAreas)
        {
            if (scopeDepth >= scopeStack.Length) return false;
            scopeStack[scopeDepth++] = visibleAreas;
            return true;
        }

        internal static void PopScope() { if (scopeDepth > 0) scopeDepth--; }

        private static int CurrentVisible => scopeDepth > 0 ? scopeStack[scopeDepth - 1] : 0;
        private static int callerSamplesThisFlush;
        internal static readonly Dictionary<string, int> CallerSamples = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static void Install(Harmony harmony)
        {
            try
            {
                var target = AccessTools.Method(typeof(NavMesh), nameof(NavMesh.CalculatePath),
                    new[] { typeof(Vector3), typeof(Vector3), typeof(int), typeof(NavMeshPath) });
                if (target == null) { InstallError = "CalculatePath(Vector3,Vector3,int,NavMeshPath) not found"; return; }
                harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(NavQueryObserver), nameof(PrefixMask))) { priority = Priority.First });
                Installed = true;
                var filtered = AccessTools.Method(typeof(NavMesh), nameof(NavMesh.CalculatePath),
                    new[] { typeof(Vector3), typeof(Vector3), typeof(NavMeshQueryFilter), typeof(NavMeshPath) });
                if (filtered != null)
                {
                    harmony.Patch(filtered, prefix: new HarmonyMethod(AccessTools.Method(typeof(NavQueryObserver), nameof(PrefixFilter))));
                    FilterOverloadInstalled = true;
                }
                // RC166: a NavMeshAgent pathfinds natively with its own areaMask; strip BT areas right before
                // it plans (the host also rescans all agents every 2 s, in case a short wrapper was inlined).
                var agentPrefix = new HarmonyMethod(AccessTools.Method(typeof(NavQueryObserver), nameof(PrefixAgent)));
                foreach (var m in new[]
                {
                    AccessTools.Method(typeof(NavMeshAgent), nameof(NavMeshAgent.SetDestination), new[] { typeof(Vector3) }),
                    AccessTools.PropertySetter(typeof(NavMeshAgent), nameof(NavMeshAgent.destination)),
                    AccessTools.Method(typeof(NavMeshAgent), nameof(NavMeshAgent.CalculatePath), new[] { typeof(Vector3), typeof(NavMeshPath) })
                })
                {
                    if (m == null) continue;
                    harmony.Patch(m, prefix: agentPrefix);
                    AgentPrefixesInstalled++;
                }
            }
            catch (Exception ex)
            {
                InstallError = ex.GetType().Name + ": " + ex.Message;
                Installed = false;
            }
        }

        /// <summary>RC173b: CalculatePath queries of ORBIT path jobs given a general bot's link areas.</summary>
        internal static long OrbitJobQueries;

        // RC173b: __0 / __1 are CalculatePath's source and target (by position, no parameter name)
        private static void PrefixMask(ref int areaMask, Vector3 __0, Vector3 __1)
        {
            Calls++;
            if (BtAreaMask != 0)
            {
                int before = areaMask;
                int visible = CurrentVisible;
                // RC173b: outside BT's scopes, the path job ORBIT queued for a general bot gets that bot's own link areas
                if (scopeDepth == 0 && global::BotTraversal.CoreV2.Routing.OrbitRoutes.PendingCount > 0)
                {
                    visible = global::BotTraversal.CoreV2.Routing.OrbitRoutes.TakeVisible(__0, __1);
                    if (visible != 0) OrbitJobQueries++;
                }
                areaMask = GateMask(areaMask, BtAreaMask, visible);
                if (scopeDepth > 0 || visible != 0) ScopedQueries++;
                else if (before != areaMask) StrippedQueries++;
            }
            if (ForceStripMask != 0)
            {
                areaMask &= ~ForceStripMask;
                ForcedStrips++;
            }
            if ((Calls & (CallerSampleEvery - 1)) == 0 && callerSamplesThisFlush < MaxCallerSamplesPerFlush)
                SampleCaller();
        }

        private static void PrefixFilter(ref NavMeshQueryFilter filter)
        {
            FilterCalls++;
            if (BtAreaMask != 0) filter.areaMask = GateMask(filter.areaMask, BtAreaMask, CurrentVisible);
        }

        internal static int AgentPrefixesInstalled { get; private set; }

        private static void PrefixAgent(NavMeshAgent __instance)
        {
            if (BtAreaMask == 0 || __instance == null) return;
            int mask = __instance.areaMask;
            if ((mask & BtAreaMask) != 0) __instance.areaMask = mask & ~BtAreaMask;
        }

        private static void SampleCaller()
        {
            try
            {
                callerSamplesThisFlush++;
                var trace = new StackTrace(2, false);
                string caller = "unknown";
                for (int i = 0; i < trace.FrameCount && i < 12; i++)
                {
                    var type = trace.GetFrame(i)?.GetMethod()?.DeclaringType;
                    if (type == null) continue; // Harmony replacement (dynamic) frames
                    string asm = type.Assembly.GetName().Name;
                    if (asm == "0Harmony" || asm == "UnityEngine.AIModule" || asm.StartsWith("MonoMod", StringComparison.Ordinal)) continue;
                    caller = asm;
                    break;
                }
                CallerSamples.TryGetValue(caller, out int n);
                CallerSamples[caller] = n + 1;
            }
            catch
            {
                // observation only
            }
        }

        internal static Dictionary<string, int> TakeCallerSamples()
        {
            var copy = new Dictionary<string, int>(CallerSamples, StringComparer.Ordinal);
            CallerSamples.Clear();
            callerSamplesThisFlush = 0;
            return copy;
        }

        internal static void ResetRaid()
        {
            Calls = 0;
            FilterCalls = 0;
            ForcedStrips = 0;
            ForceStripMask = 0;
            StrippedQueries = 0;
            ScopedQueries = 0;
            OrbitJobQueries = 0;
            scopeDepth = 0;
            CallerSamples.Clear();
            callerSamplesThisFlush = 0;
        }
    }
}
