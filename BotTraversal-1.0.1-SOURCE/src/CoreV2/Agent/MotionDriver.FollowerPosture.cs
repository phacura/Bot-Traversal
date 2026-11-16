#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using UnityEngine;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC171i: the legacy follower's crouch (RC171f) held by the RC171h pose guard until RC172 moves PIT teammates to
    /// Core v2. The legacy runtime asks for its crouch pose every frame (FollowerTraversalPhysicalInput); without a guard
    /// another writer stood the follower up again and the legacy crouch gate waited in place until its watchdog failed
    /// the attempt (RC171h Interchange raid: every failed van crouch WalkThrough). A follower hold has no Core v2 lease: it
    /// lives while the legacy follower still has a crouch WalkThrough (Runtime.FollowerCrouchPose) or asked within
    /// PosturePolicy.FollowerGraceSeconds, refuses the other writers like an agent hold (their last value is kept), and
    /// gives standing - or that kept value - back when it ends. Core v2 resets never touch it; an agent hold wins.
    /// </summary>
    internal static partial class MotionDriver
    {
        private sealed class FollowerHold
        {
            internal BotOwner Bot;
            internal BotMover Mover;
            internal float Pose, Deferred = float.NaN, Since, Until;
            internal int Refusals, Edge;
            internal Dictionary<string, int> Sources;
        }

        private static readonly Dictionary<int, FollowerHold> FollowerHolds = new Dictionary<int, FollowerHold>();
        private static readonly List<int> FollowerEnded = new List<int>();
        internal static int FollowerHoldsStarted, FollowerRestores, FollowerRefusals, FollowerHoldsDropped;

        internal static bool AnyFollowerPoseHold => FollowerHolds.Count > 0;

        internal static bool HoldsFollowerPose(BotOwner bot) => bot != null && FollowerHolds.Count > 0 && FollowerHolds.ContainsKey(bot.GetInstanceID());

        /// <summary>Guard refusals of this follower's hold (-1: no hold).</summary>
        internal static int FollowerPoseRefusals(BotOwner bot) =>
            bot != null && FollowerHolds.TryGetValue(bot.GetInstanceID(), out FollowerHold h) ? h.Refusals : -1;

        /// <summary>
        /// The legacy follower asks for a crouch pose this frame. Starts or refreshes the hold and writes the pose; false
        /// (the caller writes the pose itself, as before) when the guard is not installed, the pose is not a crouch or a
        /// Core v2 agent holds this bot.
        /// </summary>
        internal static bool HoldFollowerPose(BotOwner bot, float pose, int edge)
        {
            BotMover mover = bot?.Mover;
            if (mover == null || !PoseGuard.Installed || !PosturePolicy.Crouched(pose) || HoldsPose(bot)) return false;
            pose = PosturePolicy.Normalize(pose);
            int id = bot.GetInstanceID();
            if (!FollowerHolds.TryGetValue(id, out FollowerHold hold))
            {
                hold = new FollowerHold { Bot = bot, Mover = mover, Since = Time.time, Edge = edge };
                FollowerHolds[id] = hold;
                FollowerHoldsStarted++;
                try { if (bot.BotLay != null && bot.BotLay.IsLay) bot.BotLay.GetUp(true); } catch { }
                try { Runtime.WriteDiagnosticsV2Event("v2.follower.pose", bot, new { phase = "held", pose = Math.Round(pose, 2), edge }); } catch { }
            }
            hold.Pose = pose;
            if (edge > 0) hold.Edge = edge;
            hold.Until = Time.time + PosturePolicy.FollowerGraceSeconds;
            WritePose(mover, pose);
            return true;
        }

        /// <summary>Every frame (MotionDriver.Tick): keep the held pose written, end the holds the legacy follower no longer needs.</summary>
        private static void TickFollowerPoses()
        {
            if (FollowerHolds.Count == 0) return;
            FollowerEnded.Clear();
            float now = Time.time;
            foreach (var kv in FollowerHolds)
            {
                FollowerHold hold = kv.Value;
                bool dead = true;
                try { dead = hold.Bot == null || hold.Bot.IsDead || hold.Mover == null; } catch { }
                if (dead || HoldsPose(hold.Bot)) { FollowerEnded.Add(kv.Key); continue; }
                float want = float.NaN;
                try { want = Runtime.FollowerCrouchPose(hold.Bot); } catch { }
                bool wants = PosturePolicy.Crouched(want);
                if (!PosturePolicy.FollowerKeep(wants, now, hold.Until)) { FollowerEnded.Add(kv.Key); continue; }
                if (wants) hold.Pose = Math.Min(hold.Pose, PosturePolicy.Normalize(want));
                WritePose(hold.Mover, hold.Pose);
            }
            foreach (int id in FollowerEnded) if (FollowerHolds.TryGetValue(id, out FollowerHold hold)) RestoreFollower(id, hold, "ended");
            FollowerEnded.Clear();
        }

        private static void RestoreFollower(int id, FollowerHold hold, string reason)
        {
            FollowerHolds.Remove(id);
            float to = PosturePolicy.FollowerRestore(hold.Deferred);
            bool alive = false, agent = false;
            try { alive = hold.Bot != null && !hold.Bot.IsDead && hold.Mover != null; agent = alive && HoldsPose(hold.Bot); } catch { }
            if (alive && !agent) { WritePose(hold.Mover, to); FollowerRestores++; } else FollowerHoldsDropped++;
            try
            {
                Runtime.WriteDiagnosticsV2Event("v2.follower.pose", alive ? hold.Bot : null, new
                {
                    phase = "restored", reason = agent ? "agentHold" : reason, held = Math.Round(hold.Pose, 2), restoredTo = Math.Round(to, 2),
                    deferred = float.IsNaN(hold.Deferred) ? (double?)null : Math.Round(hold.Deferred, 2), edge = hold.Edge,
                    refusals = hold.Refusals, refusedBy = hold.Sources, seconds = Math.Round(Time.time - hold.Since, 2), alive
                });
            }
            catch { }
        }

        private static void ReleaseFollowerPoses(string reason)
        {
            if (FollowerHolds.Count == 0) return;
            foreach (int id in FollowerHolds.Keys.ToList()) if (FollowerHolds.TryGetValue(id, out FollowerHold hold)) RestoreFollower(id, hold, reason);
        }

        private static void ResetFollowerPoses()
        {
            ReleaseFollowerPoses("raidReset");
            FollowerHoldsStarted = FollowerRestores = FollowerRefusals = FollowerHoldsDropped = 0;
        }

        /// <summary>A pose write to a held follower's mover: a write that would raise it is refused and kept for the restore.</summary>
        internal static bool AllowFollowerPoseWrite(BotMover mover, float value)
        {
            if (poseWriting || FollowerHolds.Count == 0 || mover == null) return true;
            foreach (var kv in FollowerHolds)
            {
                FollowerHold hold = kv.Value;
                if (!ReferenceEquals(hold.Mover, mover)) continue;
                if (PosturePolicy.FollowerConsistent(value, hold.Pose)) return false;   // BT's own crouch: the hold writes it
                if (PosturePolicy.Finite(value) && value >= 0f && value <= 1f) hold.Deferred = value;
                hold.Refusals++;
                FollowerRefusals++;
                if (hold.Refusals == 1 || hold.Refusals % 200 == 0) NoteFollowerSource(hold);
                return false;
            }
            return true;
        }

        /// <summary>BotLay.TryLay for a held follower: refused.</summary>
        internal static bool AllowFollowerLay(BotOwner bot)
        {
            if (FollowerHolds.Count == 0 || bot == null || !FollowerHolds.TryGetValue(bot.GetInstanceID(), out FollowerHold hold)) return true;
            hold.Refusals++;
            FollowerRefusals++;
            if (hold.Refusals == 1) NoteFollowerSource(hold);
            return false;
        }

        private static void NoteFollowerSource(FollowerHold hold)
        {
            string source = WriterSource();
            if (hold.Sources == null) hold.Sources = new Dictionary<string, int>(StringComparer.Ordinal);
            hold.Sources.TryGetValue(source, out int n);
            hold.Sources[source] = n + 1;
        }
    }
}
