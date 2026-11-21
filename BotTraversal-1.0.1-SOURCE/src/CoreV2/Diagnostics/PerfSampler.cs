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
        // RC174a (raid 20261121-201741: 207 ms and 71.7 ms frames with no event to explain them): whether a garbage collection
        // ran inside the frame, and which host call held the hosts' time
        private static int gcAtFrameStart, gcFrames;
        private static bool worstGc;
        private static float worstAt;   // RC174b: when the worst frame was
        private static string hostPart, worstHostPart, windowHostPart;
        private static double hostPartMs, worstHostPartMs, windowHostPartMs;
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

        /// <summary>RC174a: one host call ended (its time since <paramref name="since"/>); the frame keeps its largest.</summary>
        internal static void HostPart(string name, ref long since)
        {
            long t = Stopwatch.GetTimestamp();
            double ms = (t - since) * TicksToMs;
            since = t;
            if (ms > hostPartMs) { hostPartMs = ms; hostPart = name; }
        }

        internal static void BeginFrame()
        {
            frameStart = Stopwatch.GetTimestamp();
            try { gcAtFrameStart = GC.CollectionCount(0); } catch { gcAtFrameStart = -1; }   // RC174a
            hostPart = null; hostPartMs = 0.0;
            Array.Clear(subTicks, 0, subTicks.Length);
        }

        internal static void EndFrame(int bots, bool raidActive)
        {
            if (!raidActive) return;
            double total = (Stopwatch.GetTimestamp() - frameStart) * TicksToMs;
            frameMs.Add((float)total);
            bool gc = false;
            try { gc = gcAtFrameStart >= 0 && GC.CollectionCount(0) != gcAtFrameStart; } catch { }   // RC174a
            if (gc) gcFrames++;
            if (hostPartMs > windowHostPartMs) { windowHostPartMs = hostPartMs; windowHostPart = hostPart; }
            if (total > worstMs)
            {
                worstMs = total; Array.Copy(subTicks, worstTicks, subTicks.Length);   // RC173x rule 3
                worstGc = gc; worstHostPart = hostPart; worstHostPartMs = hostPartMs;   // RC174a
                worstAt = Time.time;   // RC174b
            }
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
                    worst = Worst(),   // RC173x rule 3: the worst frame's own split
                    gcFrames,          // RC174a: frames with a garbage collection inside
                    hostsTop = windowHostPart == null ? null : new { part = windowHostPart, ms = Math.Round(windowHostPartMs, 3) }   // RC174a
                });
            }
            frameMs.Clear();
            Array.Clear(subSum, 0, subSum.Length);
            Array.Clear(subMax, 0, subMax.Length);
            maxBots = 0;
            worstMs = 0.0; Array.Clear(worstTicks, 0, worstTicks.Length);
            gcFrames = 0; worstGc = false; worstHostPart = windowHostPart = null; worstHostPartMs = windowHostPartMs = 0.0;   // RC174a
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
            return new { ms = Math.Round(worstMs, 3), top, topMs = Math.Round(topMs, 3), unmeasuredMs = Math.Round(PerfSplitPolicy.Unmeasured(worstMs, measured), 3),
                         gc = worstGc, hostPart = worstHostPart, hostPartMs = Math.Round(worstHostPartMs, 3),   // RC174a
                         ago = Math.Round(Math.Max(0f, Time.time - worstAt), 2) };   // RC174b: seconds before this window's event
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

        /// <summary>RC173y rule 4: the index of the longest part (NaN skipped; ties keep the first), -1 without one.</summary>
        internal static int Longest(IList<double> ms)
        {
            int best = -1;
            if (ms == null) return best;
            for (int i = 0; i < ms.Count; i++)
                if (!double.IsNaN(ms[i]) && (best < 0 || ms[i] > ms[best])) best = i;
            return best;
        }
    }

    /// <summary>
    /// RC173y rule 4 (raid 20261121-141132: the worst frame, 454.0 ms, was the raid start - raidStart 339.5 ms of it, all in
    /// one measured block of three calls). The raid start marks its parts (the legacy runtime's StartRaid, the RC164 reset and
    /// Core v2's RaidStarted with its own steps) and writes them once as perf.raidStart (top, topMs, unmeasuredMs, parts).
    /// </summary>
    internal static class RaidStartSplit
    {
        private static readonly List<string> names = new List<string>(16);
        private static readonly List<double> parts = new List<double>(16);
        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;
        private static long at, startedAt;
        private static bool on;

        internal static void Begin()
        {
            names.Clear(); parts.Clear();
            at = startedAt = Stopwatch.GetTimestamp();
            on = true;
        }

        /// <summary>The time since the previous mark, under this name (no-op outside a raid start).</summary>
        internal static void Mark(string name)
        {
            if (!on) return;
            long t = Stopwatch.GetTimestamp();
            names.Add(name); parts.Add((t - at) * TicksToMs);
            at = t;
        }

        internal static void End(string map)
        {
            if (!on) return;
            on = false;
            try
            {
                double total = (Stopwatch.GetTimestamp() - startedAt) * TicksToMs, sum = 0.0;
                var byName = new Dictionary<string, double>(StringComparer.Ordinal);
                for (int i = 0; i < names.Count; i++)
                {
                    sum += parts[i];
                    byName[names[i]] = byName.TryGetValue(names[i], out double was) ? was + parts[i] : parts[i];
                }
                var rounded = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, double> kv in byName) rounded[kv.Key] = Math.Round(kv.Value, 3);
                int top = PerfSplitPolicy.Longest(parts);
                Runtime.WriteDiagnosticsV2Event("perf.raidStart", null, new
                {
                    map, totalMs = Math.Round(total, 3), top = top >= 0 ? names[top] : null, topMs = top >= 0 ? Math.Round(parts[top], 3) : 0.0,
                    unmeasuredMs = Math.Round(PerfSplitPolicy.Unmeasured(total, sum), 3), parts = rounded
                });
            }
            catch { }
        }
    }
}
