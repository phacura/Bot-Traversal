#nullable disable
using System;
using System.Diagnostics;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Agent;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC173u: the agent scheduler's rules (roadmap RC173 "LOD and performance"). An agent that holds a body, waits in line,
    /// walks to a link or watches one on its route (any state but Idle) ticks every frame, and so does every PIT follower
    /// and test bot (their trail steps start from Idle). Only an idle general bot (F12 07 = AllNonPit) scans its route on a
    /// schedule: every 0.1 s within 60 m of the player (RC173), 0.25 s within 150 m, 0.5 s further out (a bot at a sprint
    /// covers 2.5 m in 0.5 s; its route is scanned for every link ahead, not only the next one). At most 8 idle scans and
    /// 0.6 ms of them run in one frame; the others are still due the next frame (the ones that ran are not), so the
    /// scans go round. Pure, offline-tested.
    /// </summary>
    internal static class AgentSchedulerPolicy
    {
        internal const float NearMetres = 60f, FarMetres = 150f;
        /// <summary>
        /// RC173v rule 2 (raid 20261121-103534: three general bots 228 - 800 m from the player, scanned every 0.5 s, crossed
        /// links #257 / #34 / #72 on their own - leaks; 0 in every earlier AllNonPit raid at 0.1 s): within 20 m of a published
        /// link's start an idle bot scans every 0.1 s wherever the player is (a sprint covers 20 m in about 3 s: 30 scans).
        /// </summary>
        internal const float LinkNearMetres = 20f;
        internal const float NearIdleSeconds = GeneralBotPolicy.IdleTickSeconds, MidIdleSeconds = 0.25f, FarIdleSeconds = 0.5f;
        internal const int IdleScansPerFrame = 8;
        internal const double IdleBudgetMs = 0.6;
        internal const double SlowTickMs = 2.0;

        /// <summary>How often an idle agent scans (0: every frame). Unknown distance: near.</summary>
        internal static float IdleInterval(bool general, float distanceToPlayer)
        {
            if (!general) return 0f;
            if (float.IsNaN(distanceToPlayer) || float.IsInfinity(distanceToPlayer) || distanceToPlayer <= NearMetres) return NearIdleSeconds;
            return distanceToPlayer <= FarMetres ? MidIdleSeconds : FarIdleSeconds;
        }

        /// <summary>RC173v rule 2: the interval with the distance to the nearest published link start (unknown: the player rule).</summary>
        internal static float IdleInterval(bool general, float distanceToPlayer, float distanceToLink)
        {
            float i = IdleInterval(general, distanceToPlayer);
            return i > NearIdleSeconds && !float.IsNaN(distanceToLink) && distanceToLink <= LinkNearMetres ? NearIdleSeconds : i;
        }

        internal static bool Due(float now, float last, float interval)
            => interval <= 0f || float.IsNaN(last) || float.IsNaN(now) || now - last >= interval;

        /// <summary>One more idle scan may run this frame.</summary>
        internal static bool WithinBudget(int scansThisFrame, double idleMsThisFrame)
            => scansThisFrame < IdleScansPerFrame && !(idleMsThisFrame >= IdleBudgetMs);
    }

    /// <summary>RC173u: the per-frame state of the schedule and the tick-time record (v2.agent.summary scheduler).</summary>
    internal static class AgentScheduler
    {
        private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;
        private static int frame = -1, scans;
        private static double idleMs;
        private static Vector3 player;
        private static bool hasPlayer;

        internal static long Ticks, IdleScans, Deferred, SlowTicks, NearLinkScans;
        internal static double TotalMs, MaxMs, MaxInjectMs;
        internal static string MaxState, MaxEdge, MaxInjectEdge;
        internal static double MaxSectionMs;   // RC173x rule 4
        internal static string MaxSection;
        private static long sectionAt;
        private static double tickSectionMs;
        private static string tickSection;
        internal static bool MaxFirstUse;   // RC173y rule 3: the slowest tick was the first Execute of its class this game session
        private static bool tickFirstUse;

        /// <summary>RC173y rule 3: this tick entered the first Execute of a class since the game started.</summary>
        internal static void NoteFirstUse() { tickFirstUse = true; }

        /// <summary>
        /// RC173x rule 4: raid 20261121-131021's slowest Core v2 tick was 76.2 ms (Execute, the first Vault #1000004) with EFT's
        /// own vault call only 0.88 ms of it - the rest was not attributed. A tick now marks its sections (watch, body, portal,
        /// executor, state, decide); the slowest tick records its longest section (v2.agent.summary scheduler.maxSection).
        /// </summary>
        internal static void Section(string name)
        {
            long t = Stopwatch.GetTimestamp();
            double ms = (t - sectionAt) * TicksToMs;
            sectionAt = t;
            if (ms > tickSectionMs) { tickSectionMs = ms; tickSection = name; }
        }

        /// <summary>RC173w rule 4: the slowest EFT Vault / Climb injection call (the first-crossing spike: EFT's code or BT's).</summary>
        internal static void NoteInject(double ms, int edgeId)
        {
            if (double.IsNaN(ms) || ms <= MaxInjectMs) return;
            MaxInjectMs = ms; MaxInjectEdge = "#" + edgeId;
        }

        internal static void BeginFrame()
        {
            int f = Time.frameCount;
            if (f == frame) return;
            frame = f; scans = 0; idleMs = 0.0;
            hasPlayer = false;
            try
            {
                Player p = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
                if (p != null) { player = p.Position; hasPlayer = true; }
            }
            catch { hasPlayer = false; }
        }

        internal static float DistanceToPlayer(BotOwner bot)
        {
            if (!hasPlayer || bot == null) return float.NaN;
            try { Vector3 d = bot.Position - player; d.y = 0f; return d.magnitude; } catch { return float.NaN; }
        }

        /// <summary>An idle scan may run now (counted when it does; the others are deferred to the next frame).</summary>
        internal static bool TakeIdleSlot()
        {
            if (!AgentSchedulerPolicy.WithinBudget(scans, idleMs)) { Deferred++; return false; }
            scans++;
            IdleScans++;
            return true;
        }

        /// <summary>RC173v rule 2: planar metres to the nearest published link start (infinity without links).</summary>
        internal static float DistanceToLink(BotOwner bot)
        {
            if (bot == null) return float.NaN;
            try { return global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.NearestStartPlanar(bot.Position); } catch { return float.NaN; }
        }

        internal static long Start()
        {
            long t = Stopwatch.GetTimestamp();
            sectionAt = t; tickSectionMs = 0.0; tickSection = null;   // RC173x rule 4
            tickFirstUse = false;   // RC173y rule 3
            return t;
        }

        internal static void Note(long start, bool idleScan, AgentState state) => Note(start, idleScan, state, -1);

        /// <summary>RC173v rule 3: the slowest tick's link too (a first-use spike names its crossing).</summary>
        internal static void Note(long start, bool idleScan, AgentState state, int edgeId)
        {
            double ms = (Stopwatch.GetTimestamp() - start) * TicksToMs;
            Section("decide");   // RC173x rule 4: after the state's work - the decision and its transition
            Ticks++;
            TotalMs += ms;
            if (idleScan) idleMs += ms;
            if (ms >= AgentSchedulerPolicy.SlowTickMs) SlowTicks++;
            if (ms > MaxMs) { MaxMs = ms; MaxState = state.ToString(); MaxEdge = edgeId >= 0 ? "#" + edgeId : null; MaxSection = tickSection; MaxSectionMs = tickSectionMs; MaxFirstUse = tickFirstUse; }
        }

        internal static void ResetRaid()
        {
            Ticks = IdleScans = Deferred = SlowTicks = NearLinkScans = 0; TotalMs = MaxMs = MaxInjectMs = MaxSectionMs = 0.0; MaxState = MaxEdge = MaxInjectEdge = MaxSection = null;
            MaxFirstUse = false; tickFirstUse = false;   // RC173y
            frame = -1; scans = 0; idleMs = 0.0;
        }

        internal static object Summary() => new
        {
            ticks = Ticks, idleScans = IdleScans, deferred = Deferred, slowTicks = SlowTicks,
            avgMs = Ticks > 0 ? Math.Round(TotalMs / Ticks, 4) : 0.0, maxMs = Math.Round(MaxMs, 3), maxState = MaxState,
            maxEdge = MaxEdge, nearLinkScans = NearLinkScans, jit = JitWarmup.Summary(),   // RC173v
            maxInjectMs = Math.Round(MaxInjectMs, 3), maxInjectEdge = MaxInjectEdge,   // RC173w rule 4
            maxSection = MaxSection, maxSectionMs = Math.Round(MaxSectionMs, 3),   // RC173x rule 4
            maxFirstUse = MaxFirstUse   // RC173y rule 3
        };
    }
}
