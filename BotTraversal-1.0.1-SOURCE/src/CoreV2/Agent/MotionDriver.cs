#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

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
    internal static partial class MotionDriver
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
            if (PitFollowers.PitDrivesItself(bot)) return false;   // RC172b: a follower Core v2 does not drive (Core v2's are leased); RC192: renamed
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
        internal static bool Move(in MotionLease lease, Vector3 worldDirection, float minSpeed = 0.7f) => Move(lease, worldDirection, minSpeed, float.NaN);

        /// <summary>RC170: as <see cref="Move(in MotionLease, Vector3, float)"/>, with the move speed (EFT 0..1) held at or below maxSpeed.</summary>
        internal static bool Move(in MotionLease lease, Vector3 worldDirection, float minSpeed, float maxSpeed)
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
            if (!float.IsNaN(maxSpeed) && minSpeed > maxSpeed) minSpeed = maxSpeed;
            if (player.Speed < minSpeed) player.ChangeSpeed(minSpeed - player.Speed);
            else if (!float.IsNaN(maxSpeed) && player.Speed > maxSpeed) player.ChangeSpeed(maxSpeed - player.Speed);
            player.CharacterController?.SetSteerDirection(dir);
            using (HeldBodyGuard.Own()) player.Move(input);   // RC217: Bot Traversal's own write
            h.LastInput = input;
            h.LastSpeed = player.Speed;
            return true;
        }

        /// <summary>
        /// RC170: release sprint (legacy: BotMover.Sprint(false) clears both native sprint flags; Player.EnableSprint(false)
        /// as well). Sprint keeps the body going where it looks; the legacy WalkThrough and Climb entries walk instead.
        /// Returns whether the body was sprinting.
        /// </summary>
        internal static bool ReleaseSprint(in MotionLease lease)
        {
            Held h = Current(lease);
            Player player = h?.Bot?.GetPlayer;
            if (player?.MovementContext == null) return false;
            KeepSprintOff(h);   // RC173r rule 3: nobody else turns it back on (SprintGuard)
            bool was = IsSprinting(h.Bot);
            if (!was) return false;
            try { h.Bot.Mover?.Sprint(false, false); } catch { }
            try { player.EnableSprint(false); } catch { }
            SprintReleases++;
            return true;
        }

        /// <summary>
        /// RC171: ask for sprint (a Sprint-demonstrated Jump run-up). BotMover.Sprint(true) sets the mover's flag, the full
        /// target speed and Player.EnableSprint(true) (unless the mover forbids sprint); BotMover itself is paused while the
        /// agent holds the body, so nothing turns it back off. Nothing when the body cannot sprint or already does.
        /// </summary>
        internal static bool RequestSprint(in MotionLease lease)
        {
            Held h = Current(lease);
            Player player = h?.Bot?.GetPlayer;
            MovementContext mc = player?.MovementContext;
            if (mc == null) return false;
            try
            {
                if (!mc.CanSprint) return false;
                if (h.Bot.Mover?.Sprinting == true && mc.IsSprintEnabled) return false;
                SprintOffFrame.Remove(h.Bot.GetInstanceID());   // RC173r: BT's own sprint ends its sprint-off hold
                using (SprintWriting())
                {
                    h.Bot.Mover?.Sprint(true, false);
                    if (!mc.IsSprintEnabled) player.EnableSprint(true);
                }
            }
            catch { return false; }
            SprintRequests++;
            return true;
        }

        internal static int SprintRequests, JumpCalls, JumpRefusals;   // RC171

        /// <summary>
        /// RC171: EFT's own jump, once (legacy MovementContextTryJump): MovementContext.TryJump checks the stamina
        /// (Physical.CanJump) and the body condition (CanJump) and does nothing when either says no, so both are read first
        /// and a refusal is reported ("stamina" / "condition"). The run-up input is not cleared: EFT's Jump state takes its
        /// direction and speed from the movement at its entry.
        /// </summary>
        internal static bool TryJump(in MotionLease lease, out string refused)
        {
            refused = null;
            Held h = Current(lease);
            Player player = h?.Bot?.GetPlayer;
            MovementContext mc = player?.MovementContext;
            if (mc == null) { refused = "noMovementContext"; return false; }
            try
            {
                if (player.Physical != null && !player.Physical.CanJump) refused = "stamina";
                else if (!mc.CanJump) refused = "condition";
                else if (!mc.IsGrounded) refused = "airborne";
                if (refused != null) { JumpRefusals++; return false; }
                using (HeldBodyGuard.Own()) mc.TryJump();   // RC217
                JumpCalls++;
                return true;
            }
            catch (Exception ex)
            {
                refused = ex.GetType().Name;
                JumpRefusals++;
                return false;
            }
        }

        internal static bool IsSprinting(BotOwner bot)
        {
            try
            {
                Player p = bot?.GetPlayer;
                if (p?.MovementContext == null) return false;
                return bot.Mover?.Sprinting == true || p.MovementContext.IsSprintEnabled || p.CurrentStateName == EPlayerState.Sprint;
            }
            catch { return false; }
        }

        /// <summary>RC170: EFT's Vault / Climb action states (the legacy IsVaultState).</summary>
        internal static bool IsActionState(EPlayerState s)
            => s == EPlayerState.ClimbOver || s == EPlayerState.ClimbUp || s == EPlayerState.VaultingFallDown || s == EPlayerState.VaultingLanding;

        internal static int SprintReleases, Injections, InjectionFaults;

        /// <summary>RC170: the learned NativeVaultParameters for one injection.</summary>
        internal struct VaultInjection
        {
            public bool Climb;
            public Vector3 Direction, VaultingPoint;
            public float Height, Length, BehindRatio, ForwardVelocity, DemonstratedSpeed;
            public int EdgeId;
        }

        /// <summary>
        /// RC170: start EFT's native Vault / Climb with the learned parameters, once (legacy TryBeginInjectedNativeVault,
        /// same order): clear the input, release sprint, look along the travel direction, write height, length,
        /// behind-obstacle ratio and forward velocity to the animator, set DoVault or DoClimb (the other false), take the
        /// left-hand item away (TryVaulting does that before the bool; the injection skips TryVaulting) and publish the
        /// network intent. DemonstratedVaultingSpeed is not written: EFT recomputes it from this body. BotMover is
        /// already paused by the agent (AgentHost.Suppress), so it is not stopped here: its path is what Rejoin resumes.
        /// On an exception both animator bools are cleared again.
        /// </summary>
        /// <summary>RC237: the outcome of the last injection's vault notice ("told", "noPlayer", "noField", "fault"; null before one).</summary>
        internal static string LastVaultNotice;

        internal static bool InjectVault(in MotionLease lease, in VaultInjection v, out string error)
        {
            error = null;
            LastVaultNotice = null;
            Held h = Current(lease);
            Player player = h?.Bot?.GetPlayer;
            MovementContext mc = player?.MovementContext;
            if (mc == null) { error = "noMovementContext"; return false; }
            try
            {
                Stop(lease, StopIntent.NativeAction);   // the engine action owns the body from here
                ReleaseSprint(lease);
                Vector3 dir = new Vector3(v.Direction.x, 0f, v.Direction.z);
                if (dir.sqrMagnitude > 1e-4f) h.Bot.Steering?.LookToDirection(dir.normalized);
                mc.PlayerAnimatorSetObstacleHeight(v.Height);
                mc.PlayerAnimatorSetObstacleLength(v.Length);
                mc.PlayerAnimatorSetBehindObstacleRatio(v.BehindRatio);
                mc.PlayerAnimatorSetAbsoluteForwardVelocity(Mathf.Max(0f, v.ForwardVelocity));
                if (v.Climb) { mc.PlayerAnimatorSetDoVault(false); mc.PlayerAnimatorSetDoClimb(true); }
                else { mc.PlayerAnimatorSetDoClimb(false); mc.PlayerAnimatorSetDoVault(true); }
                player.RemoveLeftHandItem(2f);
                Core.FollowerNativeVaultNetworkBridge.Publish(new Core.FollowerNativeVaultNetworkBridge.VaultEvent
                {
                    Player = player, ProfileId = player.ProfileId,
                    Strategy = v.Climb ? EFT.Vaulting.EVaultingStrategy.Climb : EFT.Vaulting.EVaultingStrategy.Vault,
                    VaultingPoint = float.IsNaN(v.VaultingPoint.x) ? player.Position : v.VaultingPoint,
                    VaultingHeight = v.Height, VaultingLength = v.Length, DemonstratedVaultingSpeed = v.DemonstratedSpeed,
                    BehindObstacleRatio = v.BehindRatio, AbsoluteForwardVelocity = Mathf.Max(0f, v.ForwardVelocity),
                    EdgeId = v.EdgeId, TriggeredAt = Time.time
                });
                // RC237: the game's own vault notice (the game's own vault start ends with it; the multiplayer mod tells the observers there)
                LastVaultNotice = VaultNotice.Tell(player, v.Climb, v.VaultingPoint, v.Height, v.Length, v.BehindRatio, v.ForwardVelocity);
                Injections++;
                return true;
            }
            catch (Exception ex)
            {
                InjectionFaults++;
                ClearVault(lease);
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        /// <summary>RC170: clear both animator bools (after a failed injection, or when the agent lets go mid-action).</summary>
        internal static void ClearVault(in MotionLease lease)
        {
            Held h = Current(lease);
            MovementContext mc = h?.Bot?.GetPlayer?.MovementContext;
            if (mc == null) return;
            try { mc.PlayerAnimatorSetDoVault(false); } catch { }
            try { mc.PlayerAnimatorSetDoClimb(false); } catch { }
        }

        internal static void Face(in MotionLease lease, Vector3 worldDirection)
        {
            Held h = Current(lease);
            worldDirection.y = 0f;
            if (h?.Bot?.Steering == null || worldDirection.sqrMagnitude < 1e-6f) return;
            using (LookGuard.Writing())   // RC173c: BT's own look write passes the look guard
                h.Bot.Steering.LookToDirection(worldDirection.normalized);
        }

        internal static int BodyTurns;
        internal static float BodyTurnDegrees;

        /// <summary>
        /// RC170c: turn the body itself toward a direction by at most <paramref name="maxStepDegrees"/> this frame
        /// (Player.Rotate, the same channel BotSteering turns with). For when the steering target set by Face is not
        /// what the body does: SAIN's smooth-turn patch and other look writers own BotSteering's rotation for many bots
        /// (raid 20261113-214038: Vault entries blocked on heading for seconds at 13 - 30 degrees, bodies walking
        /// sideways into the obstacle). Returns the heading error left (signed degrees), NaN when nothing could be read.
        /// </summary>
        internal static float TurnBody(in MotionLease lease, Vector3 worldDirection, float maxStepDegrees)
        {
            Held h = Current(lease);
            Player player = h?.Bot?.GetPlayer;
            MovementContext mc = player?.MovementContext;
            worldDirection.y = 0f;
            if (mc == null || worldDirection.sqrMagnitude < 1e-6f) return float.NaN;
            Vector3 fwd = mc.PlayerRealForward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) return float.NaN;
            float error = Vector3.SignedAngle(fwd, worldDirection, Vector3.up);
            float step = FacingPolicy.Step(error, maxStepDegrees);
            if (step == 0f) return error;
            try { player.Rotate(new Vector2(step, 0f), true); }
            catch { return error; }
            BodyTurns++;
            BodyTurnDegrees += Mathf.Abs(step);
            return error - step;
        }

        /// <summary>The only zero-input write of Core v2 agents. Refused (and logged) without a reason.</summary>
        internal static bool Stop(in MotionLease lease, StopIntent intent)
        {
            Held h = Current(lease);
            if (h == null) return false;
            if (intent == StopIntent.None)
            {
                ZeroInputViolations++;
                V2Log.Event("v2.zeroInput.violation", h.Bot, new { owner = h.Owner?.GetType().Name, refused = true });
                return false;
            }
            Player player = h.Bot?.GetPlayer;
            if (player == null) return false;
            using (HeldBodyGuard.Own()) player.Move(Vector2.zero);   // RC217
            h.LastInput = Vector2.zero;
            return true;
        }

        /// <summary>Give the bot back. With carry the last input continues until the mover writes (max 0.25 s).</summary>
        internal static void Release(in MotionLease lease, bool carryUntilConsumerWrites)
        {
            Held h = Current(lease);
            if (h == null) return;
            ReleasePose(lease, "leaseReleased");   // RC171h: a held pose never outlives its lease
            Leases.Remove(lease.BotInstanceId);
            if (carryUntilConsumerWrites && h.LastInput.sqrMagnitude > 0.25f && h.Bot != null)
                Carries[lease.BotInstanceId] = new Carry { Bot = h.Bot, Input = h.LastInput, Until = Time.time + WalkPolicy.CarrySeconds };
        }

        /// <summary>Carries: re-publish the last input while the mover has not written yet.</summary>
        internal static void Tick()
        {
            TickPoses();   // RC171h
            TickFollowerPoses();   // RC171i: the legacy follower's crouch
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
                using (HeldBodyGuard.Own()) player.Move(c.Input);   // RC217: Bot Traversal's own write (the hand-back carry)
                c.Frames++;
                CarryFrames++;
            }
            foreach (int id in Ended) Carries.Remove(id);
        }

        internal static void ReleaseAll()
        {
            ReleasePoses(null, "releaseAll");   // RC171h
            Leases.Clear();
            Carries.Clear();
        }

        /// <summary>RC168b: a soft reset keeps the leases of agents that still finish their crossing.</summary>
        internal static void ReleaseAllExcept(HashSet<int> keepBotInstanceIds)
        {
            if (keepBotInstanceIds == null || keepBotInstanceIds.Count == 0) { ReleaseAll(); return; }
            ReleasePoses(keepBotInstanceIds, "softReset");   // RC171h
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
            SprintReleases = 0; Injections = 0; InjectionFaults = 0;   // RC170
            SprintRequests = 0; JumpCalls = 0; JumpRefusals = 0;        // RC171
            ResetSprintGuard();   // RC173r
            BodyTurns = 0; BodyTurnDegrees = 0f;                       // RC170c
            ResetPoses();                                              // RC171h
            ResetFollowerPoses();                                      // RC171i
        }

        /// <summary>World direction to Player.Move input (same conversion as BT's collision yield).</summary>
        private static Vector2 ToInput(Player player, Vector3 dir)
        {
            Vector3 local = Quaternion.Euler(0f, 0f, player.Rotation.x) * new Vector3(dir.x, dir.z, 0f);
            return new Vector2(local.x, local.y);
        }
    }
}
