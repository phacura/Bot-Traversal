using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC179 (docs/CoreV2-LegacyRetirement_zh-TW.md item 4): who writes a follower's movement (the same numbers as the legacy
    /// writer domains, so a log line reads the same).
    /// </summary>
    internal enum MoverWriter { Unknown = 0, Follow = 10, Recovery = 20, PostTraversal = 30, Traversal = 40, Combat = 50, Teleport = 60, Medical = 70 }

    /// <summary>
    /// RC179 (item 4): the movement writer authority Core v2 asks. While the legacy core runs, it registers its authority here
    /// (one body, one writer at a time: the generations, the leases, the reviewed control sites); Core v2 never names it.
    /// Without a source (the legacy core removed) Core v2 writes as it does in its own agent: directly.
    /// </summary>
    internal interface IMovementWriterSource
    {
        bool TryEnterFollow(BotOwner bot, string reason, out IDisposable scope, out string block);
        bool TryEnterBound(BotOwner bot, MoverWriter owner, long generation, out IDisposable scope, out string block);
        bool TryCommitMove(BotOwner bot, Player player, Vector2 input);
        long PeekGeneration(BotOwner bot, out MoverWriter owner);
        void StopMover(BotOwner bot);
        void SetTargetMoveSpeed(BotOwner bot, float speed);
        void ReleaseMoverPause(BotMover mover);
        int PitFollowWays { get; }
        int PitFollowWaysRefused { get; }
    }

    /// <summary>RC179 (item 4): Core v2's one door to the movement writer authority.</summary>
    internal static class MovementWriters
    {
        private static IMovementWriterSource source;

        // RC191: without a source, Core v2's own follow / bound writes are marked for the write guard (the legacy authority's
        // explicit control scope did that): a guarded PIT destination write inside one is Bot Traversal's own, never refused.
        [ThreadStatic] private static int ownDepth;
        internal static bool OwnWrite => ownDepth > 0;

        private sealed class OwnScope : IDisposable
        {
            private bool done;
            internal OwnScope() { ownDepth++; }
            public void Dispose() { if (done) return; done = true; if (ownDepth > 0) ownDepth--; }
        }

        internal static void Register(IMovementWriterSource writerSource) => source = writerSource;
        internal static bool Registered => source != null;

        /// <summary>A follow write (collision yield): the writer is the follower's own follow.</summary>
        internal static bool TryEnterFollow(BotOwner bot, string reason, out IDisposable scope, out string block)
        {
            if (source != null) return source.TryEnterFollow(bot, reason, out scope, out block);
            scope = null; block = string.Empty;
            if (bot == null) return false;
            scope = new OwnScope();   // RC191
            return true;
        }

        /// <summary>A write bound to the writer and generation read just before (the locomotion carry).</summary>
        internal static bool TryEnterBound(BotOwner bot, MoverWriter owner, long generation, out IDisposable scope, out string block)
        {
            if (source != null) return source.TryEnterBound(bot, owner, generation, out scope, out block);
            scope = null; block = string.Empty;
            if (!MovementWriterPolicy.CarryMayWrite(owner, generation)) return false;
            scope = new OwnScope();   // RC191
            return true;
        }

        /// <summary>EFT's Player.Move inside an entered scope.</summary>
        internal static bool TryCommitMove(BotOwner bot, Player player, Vector2 input)
        {
            if (player == null) return false;
            if (source != null) return source.TryCommitMove(bot, player, input);
            using (global::BotTraversal.CoreV2.Agent.HeldBodyGuard.Own()) player.Move(input);   // RC217: Bot Traversal's own write
            return true;
        }

        /// <summary>The current writer and its generation (Unknown / 0 without an authority).</summary>
        internal static long PeekGeneration(BotOwner bot, out MoverWriter owner)
        {
            owner = MoverWriter.Unknown;
            return source != null ? source.PeekGeneration(bot, out owner) : 0L;
        }

        internal static void StopMover(BotOwner bot)
        {
            if (bot?.Mover == null) return;
            if (source != null) source.StopMover(bot); else bot.Mover.Stop();
        }

        internal static void SetTargetMoveSpeed(BotOwner bot, float speed)
        {
            if (bot == null) return;
            if (source != null) source.SetTargetMoveSpeed(bot, speed); else bot.SetTargetMoveSpeed(speed);
        }

        /// <summary>The teleport grace's BotMover pause, released once the grace ends.</summary>
        internal static void ReleaseMoverPause(BotMover mover)
        {
            if (mover == null) return;
            if (source != null) source.ReleaseMoverPause(mover); else mover.Pause = false;
        }

        /// <summary>PIT Follow paths committed through BotPathController.GoToByWay (and refused), this session.</summary>
        internal static int PitFollowWays => source?.PitFollowWays ?? global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.PitFollowWays;   // RC191: Core v2's guard
        internal static int PitFollowWaysRefused => source?.PitFollowWaysRefused ?? global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.PitFollowWaysRefused;

        // The mover's bot, found by name (no version): the first field, then the first property that exists.
        private static readonly FieldInfo OwnerField =
            AccessTools.Field(typeof(BotMover), "_owner") ?? AccessTools.Field(typeof(BotMover), "_botOwner") ?? AccessTools.Field(typeof(BotMover), "botOwner");
        private static readonly PropertyInfo OwnerProperty =
            typeof(BotMover).GetProperty("BotOwner", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ??
            typeof(BotMover).GetProperty("Owner", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>The bot a BotMover moves, or null.</summary>
        internal static BotOwner ResolveBotOwner(BotMover mover)
        {
            if (mover == null) return null;
            try
            {
                if (OwnerField?.GetValue(mover) is BotOwner fieldOwner) return fieldOwner;
                if (OwnerProperty?.GetValue(mover, null) is BotOwner propertyOwner) return propertyOwner;
            }
            catch { }
            return null;
        }
    }

    /// <summary>RC179 (item 4): the movement writer rules Core v2 decides itself. Pure.</summary>
    internal static class MovementWriterPolicy
    {
        /// <summary>
        /// The locomotion carry (a follower's last input kept for a few frames) writes only under its own follow-side writer:
        /// never during a teleport, healing or a fight, nor with no known writer.
        /// </summary>
        internal static bool CarryMayWrite(MoverWriter owner, long generation)
            => generation > 0 && owner != MoverWriter.Unknown && owner != MoverWriter.Teleport && owner != MoverWriter.Medical && owner != MoverWriter.Combat;

        /// <summary>The legacy domain number is the same writer (the two enums share their values).</summary>
        internal static MoverWriter FromLegacy(int domain)
            => Enum.IsDefined(typeof(MoverWriter), domain) ? (MoverWriter)domain : MoverWriter.Unknown;
    }
}
