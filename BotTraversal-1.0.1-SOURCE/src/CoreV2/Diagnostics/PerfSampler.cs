#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC164 main-thread cost of BotTraversalPlugin.Update, split by subsystem, flushed every 5 s as
    /// perf.frame. Harmony prefixes that run inside other systems' updates are not included. Also flushes
    /// the NavMesh.CalculatePath observer counters as link.gate.stats every 10 s.
    /// </summary>
    internal static class PerfSampler
    {
        internal const int Legacy = 0, Watchdog = 1, Telemetry = 2, Probe = 3, Other = 4, Yield = 5, CoreV2 = 6;
        // RC173x rule 3: raid 20261121-131021's worst frame was 477.8 ms and the subsystems held about 100 ms of it - the hosts
        // (late patches, ORBIT, general bots, test tools), the follower scan and the raid start were not measured.
        internal const int Hosts = 7, Scan = 8, RaidStart = 9;
        private static readonly string[] Names = { "legacy", "watchdog", "telemetry", "probe", "other", "yield", "coreV2", "hosts", "scan", "raidStart" };
        private static readonly long[] worstTicks = new long[10];
        private static double worstMs;
        private const float FlushSeconds = 5f;
        private const float GateFlushSeconds = 10f;
        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

        private static long frameStart;
        private static readonly long[] subTicks = new long[Names.Length];
        private static readonly double[] subSum = new double[Names.Length];
        private static readonly double[] subMax = new double[Names.Length];
        private static readonly List<float> frameMs = new List<float>(1024);
        private static float nextFlushAt = -1f, nextGateFlushAt = -1f;
        private static long gateCallsAtFlush, filterCallsAtFlush;
        private static int maxBots;

        internal struct Scope : IDisposable
        {
            private readonly int index;
            private readonly long start;
            internal Scope(int index) { this.index = index; start = Stopwatch.GetTimestamp(); }
            public void Dispose() { subTicks[index] += Stopwatch.GetTimestamp() - start; }
        }

        internal static Scope Measure(int subsystem) => new Scope(subsystem);

        internal static void BeginFrame()
        {
            frameStart = Stopwatch.GetTimestamp();
            Array.Clear(subTicks, 0, subTicks.Length);
        }

        internal static void EndFrame(int bots, bool raidActive)
        {
            if (!raidActive) return;
            double total = (Stopwatch.GetTimestamp() - frameStart) * TicksToMs;
            frameMs.Add((float)total);
            if (total > worstMs) { worstMs = total; Array.Copy(subTicks, worstTicks, subTicks.Length); }   // RC173x rule 3
            for (int i = 0; i < Names.Length; i++)
            {
                double ms = subTicks[i] * TicksToMs;
                subSum[i] += ms;
                if (ms > subMax[i]) subMax[i] = ms;
            }
            if (bots > maxBots) maxBots = bots;
            float now = Time.time;
            if (nextFlushAt < 0f) { nextFlushAt = now + FlushSeconds; nextGateFlushAt = now + GateFlushSeconds; }
            if (now >= nextFlushAt) Flush(now);
            if (now >= nextGateFlushAt) FlushGate(now);
        }

        private static void Flush(float now)
        {
            nextFlushAt = now + FlushSeconds;
            int n = frameMs.Count;
            if (n == 0) return;
            if (Runtime.DiagnosticsV2WriterActive)
            {
                frameMs.Sort();
                double sum = 0;
                for (int i = 0; i < n; i++) sum += frameMs[i];
                var subs = new Dictionary<string, object>(StringComparer.Ordinal);
                for (int i = 0; i < Names.Length; i++)
                    subs[Names[i]] = new { avgMs = Math.Round(subSum[i] / n, 4), maxMs = Math.Round(subMax[i], 3) };
                Runtime.WriteDiagnosticsV2Event("perf.frame", null, new
                {
                    scope = "BotTraversalPlugin.Update",
                    frames = n,
                    avgMs = Math.Round(sum / n, 4),
                    p50Ms = Math.Round(frameMs[n / 2], 4),
                    p99Ms = Math.Round(frameMs[Math.Min(n - 1, (int)(n * 0.99))], 4),
                    maxMs = Math.Round(frameMs[n - 1], 3),
                    bots = maxBots,
                    subsystems = subs,
                    worst = Worst()   // RC173x rule 3: the worst frame's own split
                });
            }
            frameMs.Clear();
            Array.Clear(subSum, 0, subSum.Length);
            Array.Clear(subMax, 0, subMax.Length);
            maxBots = 0;
            worstMs = 0.0; Array.Clear(worstTicks, 0, worstTicks.Length);
        }

        /// <summary>RC173x rule 3: the worst frame of the window - its largest subsystem and the time no subsystem held.</summary>
        private static object Worst()
        {
            double measured = 0.0, topMs = 0.0;
            string top = null;
            for (int i = 0; i < Names.Length; i++)
            {
                double ms = worstTicks[i] * TicksToMs;
                measured += ms;
                if (ms > topMs) { topMs = ms; top = Names[i]; }
            }
            return new { ms = Math.Round(worstMs, 3), top, topMs = Math.Round(topMs, 3), unmeasuredMs = Math.Round(PerfSplitPolicy.Unmeasured(worstMs, measured), 3) };
        }

        private static void FlushGate(float now)
        {
            nextGateFlushAt = now + GateFlushSeconds;
            long calls = NavQueryObserver.Calls, filterCalls = NavQueryObserver.FilterCalls;
            var callers = NavQueryObserver.TakeCallerSamples();
            if (Runtime.DiagnosticsV2WriterActive)
            {
                Runtime.WriteDiagnosticsV2Event("link.gate.stats", null, new
                {
                    observerInstalled = NavQueryObserver.Installed,
                    calculatePathCalls = calls - gateCallsAtFlush,
                    filterOverloadCalls = filterCalls - filterCallsAtFlush,
                    perSecond = Math.Round((calls - gateCallsAtFlush) / GateFlushSeconds, 1),
                    sampledCallers = callers,
                    sampleEvery = 64,
                    publishedLinks = BotTraversal.CoreV2.Topology.PrivateLinkPublisher.Count,
                    gateMask = NavQueryObserver.BtAreaMask,
                    strippedQueries = NavQueryObserver.StrippedQueries,
                    scopedQueries = NavQueryObserver.ScopedQueries,
                    mode = NavQueryObserver.BtAreaMask != 0 ? "gate:observation" : "observeOnly",
                    // RC171b: PIT 1.1.2 Follow paths committed through BotPathController.GoToByWay (cumulative this session)
                    pitFollowWays = BotTraversal.Core.FollowerMovementWriterAuthorityPatch.PitFollowWays,
                    pitFollowWaysRefused = BotTraversal.Core.FollowerMovementWriterAuthorityPatch.PitFollowWaysRefused
                });
            }
            gateCallsAtFlush = calls;
            filterCallsAtFlush = filterCalls;
        }

        internal static void ResetRaid()
        {
            frameMs.Clear();
            Array.Clear(subSum, 0, subSum.Length);
            Array.Clear(subMax, 0, subMax.Length);
            nextFlushAt = -1f;
            nextGateFlushAt = -1f;
            worstMs = 0.0; Array.Clear(worstTicks, 0, worstTicks.Length);   // RC173x
            gateCallsAtFlush = NavQueryObserver.Calls;
            filterCallsAtFlush = NavQueryObserver.FilterCalls;
            maxBots = 0;
        }
    }
}

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>RC173x rule 3: pure arithmetic of the frame split (offline-tested).</summary>
    internal static class PerfSplitPolicy
    {
        /// <summary>Frame time no subsystem held (never below 0; NaN in gives 0).</summary>
        internal static double Unmeasured(double frameMs, double measuredMs)
        {
            if (double.IsNaN(frameMs) || double.IsNaN(measuredMs)) return 0.0;
            return Math.Max(0.0, frameMs - measuredMs);
        }
    }
}
