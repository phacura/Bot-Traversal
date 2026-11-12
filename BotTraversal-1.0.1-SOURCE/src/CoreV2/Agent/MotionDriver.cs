#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    internal struct MotionLease
    {
        public int BotInstanceId;
        public long Generation;
        public bool Valid;
    }

    /// <summary>
    /// RC168: the only movement writer of Core v2 agents (interfaces doc 5, IMotionDriver). One lease per bot;
    /// Move turns a world direction into the bot's Player.Move input every frame; <see cref="Stop"/> is the one
    /// place that may write a zero input and refuses without a reason (v2.zeroInput.violation). Releasing with
    /// carry keeps re-publishing the last input for at most 0.25 s until the bot's own mover writes again
    /// (RC162 LocomotionCarry, folded in for v2 agents), so a handoff does not brake the bot.
    /// RC168 drives F12 test bots only and refuses PIT followers (the legacy core owns them until RC172).
    /// </summary>
    internal static class MotionDriver
    {
        private sealed class Held
        {
            internal BotOwner Bot;
            internal object Owner;
            internal long Generation;
            internal Vector2 LastInput;
            internal float LastSpeed;
        }

        private sealed class Carry
        {
            internal BotOwner Bot;
            internal Vector2 Input;
            internal float Until;
            internal int Frames;
        }

        private static readonly Dictionary<int, Held> Leases = new Dictionary<int, Held>();
        private static readonly Dictionary<int, Carry> Carries = new Dictionary<int, Carry>();
        private static readonly List<int> Ended = new List<int>();
        private static long generation;
        internal static int ZeroInputViolations, CarryFrames, CarriesEndedByMover;

        internal static bool IsLeased(BotOwner bot) => bot != null && Leases.Count > 0 && Leases.ContainsKey(bot.GetInstanceID());

        internal static bool TryAcquire(BotOwner bot, object owner, out MotionLease lease)
        {
            lease = default(MotionLease);
            if (bot == null || bot.IsDead || bot.GetPlayer == null || owner == null) return false;
            if (Core.BossPlayers.IsFollower(bot)) return false;
            int id = bot.GetInstanceID();
            if (Leases.TryGetValue(id, out Held held) && !ReferenceEquals(held.Owner, owner)) return false;
            Carries.Remove(id);
            held = new Held { Bot = bot, Owner = owner, Generation = ++generation };
            Leases[id] = held;
            lease = new MotionLease { BotInstanceId = id, Generation = held.Generation, Valid = true };
            return true;
        }

        private static Held Current(in MotionLease lease)
            => lease.Valid && Leases.TryGetValue(lease.BotInstanceId, out Held h) && h.Generation == lease.Generation ? h : null;

        /// <summary>Move toward a planar world direction (must not be zero). Keeps a walking speed.</summary>
        internal static bool Move(in MotionLease lease, Vector3 worldDirection, float minSpeed = 0.7f)
        {
            Held h = Current(lease);
            Player player = h?.Bot?.GetPlayer;
            if (player?.MovementContext == null) return false;
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 1e-6f) return false;
            Vector3 dir = worldDirection.normalized;
            Vector2 input = ToInput(player, dir);
            if (input.sqrMagnitude < 1e-6f) return false;
            input.Normalize();
            if (player.Speed < minSpeed) player.ChangeSpeed(minSpeed - player.Speed);
            player.CharacterController?.SetSteerDirection(dir);
            player.Move(input);
            h.LastInput = input;
            h.LastSpeed = player.Speed;
            return true;
        }

        internal static void Face(in MotionLease lease, Vector3 worldDirection)
        {
            Held h = Current(lease);
            worldDirection.y = 0f;
            if (h?.Bot?.Steering == null || worldDirection.sqrMagnitude < 1e-6f) return;
            h.Bot.Steering.LookToDirection(worldDirection.normalized);
        }

        /// <summary>The only zero-input write of Core v2 agents. Refused (and logged) without a reason.</summary>
        internal static bool Stop(in MotionLease lease, StopIntent intent)
        {
            Held h = Current(lease);
            if (h == null) return false;
            if (intent == StopIntent.None)
            {
                ZeroInputViolations++;
                Runtime.WriteDiagnosticsV2Event("v2.zeroInput.violation", h.Bot, new { owner = h.Owner?.GetType().Name, refused = true });
                return false;
            }
            Player player = h.Bot?.GetPlayer;
            if (player == null) return false;
            player.Move(Vector2.zero);
            h.LastInput = Vector2.zero;
            return true;
        }

        /// <summary>Give the bot back. With carry the last input continues until the mover writes (max 0.25 s).</summary>
        internal static void Release(in MotionLease lease, bool carryUntilConsumerWrites)
        {
            Held h = Current(lease);
            if (h == null) return;
            Leases.Remove(lease.BotInstanceId);
            if (carryUntilConsumerWrites && h.LastInput.sqrMagnitude > 0.25f && h.Bot != null)
                Carries[lease.BotInstanceId] = new Carry { Bot = h.Bot, Input = h.LastInput, Until = Time.time + WalkPolicy.CarrySeconds };
        }

        /// <summary>Carries: re-publish the last input while the mover has not written yet.</summary>
        internal static void Tick()
        {
            if (Carries.Count == 0) return;
            Ended.Clear();
            float now = Time.time;
            foreach (var kv in Carries)
            {
                Carry c = kv.Value;
                Player player = c.Bot?.GetPlayer;
                if (player?.MovementContext == null || c.Bot.IsDead || now > c.Until || Leases.ContainsKey(kv.Key)) { Ended.Add(kv.Key); continue; }
                if (c.Bot.Mover != null && c.Bot.Mover.IsMoving) { CarriesEndedByMover++; Ended.Add(kv.Key); continue; }
                if (!player.MovementContext.IsGrounded) { Ended.Add(kv.Key); continue; }
                player.Move(c.Input);
                c.Frames++;
                CarryFrames++;
            }
            foreach (int id in Ended) Carries.Remove(id);
        }

        internal static void ReleaseAll()
        {
            Leases.Clear();
            Carries.Clear();
        }

        /// <summary>RC168b: a soft reset keeps the leases of agents that still finish their crossing.</summary>
        internal static void ReleaseAllExcept(HashSet<int> keepBotInstanceIds)
        {
            if (keepBotInstanceIds == null || keepBotInstanceIds.Count == 0) { ReleaseAll(); return; }
            Ended.Clear();
            foreach (int id in Leases.Keys) if (!keepBotInstanceIds.Contains(id)) Ended.Add(id);
            foreach (int id in Ended) Leases.Remove(id);
            Ended.Clear();
            foreach (int id in Carries.Keys) if (!keepBotInstanceIds.Contains(id)) Ended.Add(id);
            foreach (int id in Ended) Carries.Remove(id);
            Ended.Clear();
        }

        internal static void ResetRaid()
        {
            ReleaseAll();
            ZeroInputViolations = 0; CarryFrames = 0; CarriesEndedByMover = 0;
        }

        /// <summary>World direction to Player.Move input (same conversion as BT's collision yield).</summary>
        private static Vector2 ToInput(Player player, Vector3 dir)
        {
            Vector3 local = Quaternion.Euler(0f, 0f, player.Rotation.x) * new Vector3(dir.x, dir.z, 0f);
            return new Vector2(local.x, local.y);
        }
    }
}
