#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.Core;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC162 (Phase 1 F2, scoped): after a "preserve locomotion" native-path retire calls
    /// BotMover.Stop(), EFT's MovePlayer stops calling Player.Move until the replacement producer's
    /// first input, and bot input lasts one frame -> a ~50-100 ms speed dip at handoffs (RC161 raid:
    /// 11 brakes). For at most 0.25 s this re-publishes the bot's last input, under the CURRENT owner
    /// scope, only while nothing else writes. It ends on the first native mover move, any BT write
    /// (a deliberate zero ends it immediately), airborne, an exclusive owner, or proximity to a
    /// traversal entry / NavMesh edge. It never creates an owner, path, stop or teleport.
    /// </summary>
    internal static class LocomotionCarry
    {
        internal const float WindowSeconds = 0.25f;
        internal const float MinPlanarSpeed = 1.5f;
        internal const float MinInput = 0.5f;
        internal const float EdgeProbeMeters = 1.2f;
        internal const float EntryKeepOutMeters = 2.5f;

        private sealed class Carry
        {
            internal BotOwner Bot;
            internal Vector2 Input;
            internal float StartedAt, Until;
            internal int Frames;
            internal string Reason;
        }

        private static readonly Dictionary<string, Carry> Active = new Dictionary<string, Carry>(StringComparer.Ordinal);
        private static readonly List<string> Ended = new List<string>();
        private static bool writing;

        /// <summary>Pure admission rule (QA-tested).</summary>
        internal static bool Qualifies(bool traversalEnabled, bool grounded, bool runningState, float inputMagnitude,
            float planarSpeed, bool probeActive, float entryDistance, bool navMeshEdgeAhead)
            => traversalEnabled && grounded && runningState && inputMagnitude >= MinInput && planarSpeed >= MinPlanarSpeed &&
               !probeActive && entryDistance > EntryKeepOutMeters && !navMeshEdgeAhead;

        internal static void Register(BotOwner bot, string reason)
        {
            try
            {
                Player player = bot?.GetPlayer;
                if (player?.MovementContext == null || string.IsNullOrEmpty(bot.ProfileId)) return;
                Vector2 input = player.InputDirection;
                Vector3 velocity = player.Velocity;
                velocity.y = 0f;
                var state = player.CurrentStateName;
                bool running = state == EPlayerState.Run || state == EPlayerState.Sprint;
                var mission = Runtime.ReadDiagnosticsV2Mission(bot);
                float entryDistance = mission.Active ? Vector3.Distance(player.Position, mission.Entry) : float.MaxValue;
                bool edge = velocity.sqrMagnitude > 0.01f &&
                            NavMesh.Raycast(player.Position, player.Position + velocity.normalized * EdgeProbeMeters, out _, NavMesh.AllAreas);
                if (!Qualifies(PitFollowers.TraversalEnabled, player.MovementContext.IsGrounded, running,
                    input.magnitude, velocity.magnitude, Runtime.HasActiveTraversalProbe(bot), entryDistance, edge))
                    return;
                Active[bot.ProfileId] = new Carry
                {
                    Bot = bot, Input = input, StartedAt = Time.time, Until = Time.time + WindowSeconds, Reason = reason ?? string.Empty
                };
            }
            catch
            {
                // Never disturb the retire that called us.
            }
        }

        /// <summary>Any BT producer write for this bot ends its carry (non-zero: resumed; zero: deliberate stop).</summary>
        internal static void OnDirectionWrite(BotOwner bot, Vector2 direction)
        {
            if (writing || Active.Count == 0 || bot == null) return;
            if (Active.TryGetValue(bot.ProfileId ?? string.Empty, out Carry carry))
            {
                EmitEnd(carry, direction.sqrMagnitude < 1e-6f ? "deliberateZeroInput" : "producerResumed");
                Active.Remove(bot.ProfileId);
            }
        }

        internal static void Tick()
        {
            if (Active.Count == 0) return;
            Ended.Clear();
            foreach (var kv in Active)
            {
                string end = Evaluate(kv.Value);
                if (end != null)
                {
                    EmitEnd(kv.Value, end);
                    Ended.Add(kv.Key);
                }
            }
            foreach (string key in Ended) Active.Remove(key);
        }

        internal static void Reset() => Active.Clear();

        private static string Evaluate(Carry carry)
        {
            try
            {
                BotOwner bot = carry.Bot;
                Player player = bot?.GetPlayer;
                if (player?.MovementContext == null || bot.IsDead) return "botUnavailable";
                if (Time.time > carry.Until) return "window";
                if (bot.Mover != null && bot.Mover.IsMoving) return "moverResumed";
                if (!player.MovementContext.IsGrounded) return "airborne";
                if (Runtime.HasActiveTraversalProbe(bot)) return "probeStarted";
                long generation = FollowerMovementWriterAuthority.PeekExactGeneration(bot, out var owner);
                if (owner == FollowerMovementWriterAuthority.WriterDomain.Teleport ||
                    owner == FollowerMovementWriterAuthority.WriterDomain.Medical ||
                    owner == FollowerMovementWriterAuthority.WriterDomain.Combat ||
                    owner == FollowerMovementWriterAuthority.WriterDomain.Unknown || generation <= 0)
                    return "exclusiveOwner";
                if (!FollowerMovementWriterAuthority.TryEnterBoundPhysicalMotion(bot, owner, generation, out var scope, out _))
                    return "scopeRejected";
                using (scope)
                {
                    writing = true;
                    try
                    {
                        FollowerMovementWriterAuthority.TryCommitNativePlayerMove(bot, player, carry.Input);
                    }
                    finally
                    {
                        writing = false;
                    }
                }
                carry.Frames++;
                return null;
            }
            catch
            {
                writing = false;
                return "error";
            }
        }

        private static void EmitEnd(Carry carry, string reason)
        {
            if (!V2Log.EventsActive || carry.Frames <= 0) return; // RC163: skip no-op carries
            V2Log.Event("motion.carry", carry.Bot, new
            {
                source = carry.Reason,
                frames = carry.Frames,
                seconds = Math.Round(Time.time - carry.StartedAt, 3),
                endReason = reason,
                input = new { x = Math.Round(carry.Input.x, 2), y = Math.Round(carry.Input.y, 2) }
            });
        }
    }
}
