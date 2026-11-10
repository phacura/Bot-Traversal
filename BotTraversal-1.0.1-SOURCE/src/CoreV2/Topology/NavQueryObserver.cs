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
    /// RC164 observation-only prefix on UnityEngine.AI.NavMesh.CalculatePath. It proves (live) that a
    /// prefix on this Unity entry point sees the path queries of EFT, SAIN, ORBIT and PIT, and that it
    /// can rewrite areaMask. Outside the one-frame link probe it never changes anything: it counts calls
    /// and samples the calling assembly of 1 in 64 calls.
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
            }
            catch (Exception ex)
            {
                InstallError = ex.GetType().Name + ": " + ex.Message;
                Installed = false;
            }
        }

        private static void PrefixMask(ref int areaMask)
        {
            Calls++;
            if (ForceStripMask != 0)
            {
                areaMask &= ~ForceStripMask;
                ForcedStrips++;
            }
            if ((Calls & (CallerSampleEvery - 1)) == 0 && callerSamplesThisFlush < MaxCallerSamplesPerFlush)
                SampleCaller();
        }

        private static void PrefixFilter()
        {
            FilterCalls++;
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
            CallerSamples.Clear();
            callerSamplesThisFlush = 0;
        }
    }
}
