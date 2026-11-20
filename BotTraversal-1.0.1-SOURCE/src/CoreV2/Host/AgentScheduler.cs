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

        internal static long Ticks, IdleScans, Deferred, SlowTicks;
        internal static double TotalMs, MaxMs;
        internal static string MaxState;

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

        internal static long Start() => Stopwatch.GetTimestamp();

        internal static void Note(long start, bool idleScan, AgentState state)
        {
            double ms = (Stopwatch.GetTimestamp() - start) * TicksToMs;
            Ticks++;
            TotalMs += ms;
            if (idleScan) idleMs += ms;
            if (ms >= AgentSchedulerPolicy.SlowTickMs) SlowTicks++;
            if (ms > MaxMs) { MaxMs = ms; MaxState = state.ToString(); }
        }

        internal static void ResetRaid()
        {
            Ticks = IdleScans = Deferred = SlowTicks = 0; TotalMs = MaxMs = 0.0; MaxState = null;
            frame = -1; scans = 0; idleMs = 0.0;
        }

        internal static object Summary() => new
        {
            ticks = Ticks, idleScans = IdleScans, deferred = Deferred, slowTicks = SlowTicks,
            avgMs = Ticks > 0 ? Math.Round(TotalMs / Ticks, 4) : 0.0, maxMs = Math.Round(MaxMs, 3), maxState = MaxState
        };
    }
}
