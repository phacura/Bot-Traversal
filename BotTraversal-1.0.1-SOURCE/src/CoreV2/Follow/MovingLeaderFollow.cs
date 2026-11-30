#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC160 (Phase 1 F1 Rejoin + F3 immediate PIT follow). Runtime adapter around
    /// MovingLeaderFollowPolicy. Called only from the existing PIT FollowAction.Follow prefix,
    /// where it may set PIT's own (forceFollow, forcedDistance) arguments. It never issues a
    /// path, Player.Move, Stop or Teleport itself and never changes ownership or learning data.
    /// </summary>
    internal static class MovingLeaderFollow
    {
        private const float PostTraversalWindowSeconds = 6f;
        private const float LeaderSampleInterval = 0.05f;

        private sealed class BotState
        {
            internal bool Active;
            internal float LastForceAt = -100f;
            internal float ActivatedAt;
            internal int Forces;
            internal float LastAttemptAt = -100f;
            internal MovingLeaderFollowPolicy.Reason LastReason;
        }

        private static readonly Dictionary<string, BotState> States = new Dictionary<string, BotState>(StringComparer.Ordinal);
        private static FieldInfo nextFollowUpdateAtField;
        private static bool fieldResolved;
        private static Vector3 leaderLastPos;
        private static float leaderLastAt = -1f;
        private static float leaderSpeed;
        private static float leaderStoppedSince = -1f;

        internal static float LeaderSpeed => leaderSpeed;
        internal static int AirborneHolds;   // RC209: Follow calls with the body off the ground (chase state kept, nothing forced)

        internal static float MovingFollowDistance =>
            BotTraversalPlugin.MovingFollowDistance != null ? BotTraversalPlugin.MovingFollowDistance.Value : 0f;

        internal static void Reset()
        {
            States.Clear();
            AirborneHolds = 0;   // RC209
            leaderLastAt = -1f;
            leaderSpeed = 0f;
            leaderStoppedSince = -1f;
        }

        /// <summary>Main-thread leader speed tracker (planar, smoothed). Called once per frame.</summary>
        internal static void TickLeader(Player leader)
        {
            if (leader == null) return;
            float now = Time.time;
            Vector3 pos = leader.Position;
            if (leaderLastAt < 0f)
            {
                leaderLastPos = pos;
                leaderLastAt = now;
                return;
            }
            float dt = now - leaderLastAt;
            if (dt < LeaderSampleInterval) return;
            float dx = pos.x - leaderLastPos.x, dz = pos.z - leaderLastPos.z;
            float instant = Mathf.Sqrt(dx * dx + dz * dz) / dt;
            if (instant > 15f || dt > 1f) instant = 0f; // teleport, hitch or pause
            leaderSpeed = Mathf.Lerp(leaderSpeed, instant, 0.5f);
            leaderLastPos = pos;
            leaderLastAt = now;
            if (leaderSpeed < MovingLeaderFollowPolicy.LeaderMovingSpeed)
            {
                if (leaderStoppedSince < 0f) leaderStoppedSince = now;
            }
            else
            {
                leaderStoppedSince = -1f;
            }
        }

        internal static void NotifyAttemptCompleted(BotOwner bot, bool success)
        {
            if (bot == null || string.IsNullOrEmpty(bot.ProfileId) || !success) return;
            Get(bot.ProfileId).LastAttemptAt = Time.time;
        }

        /// <summary>
        /// Prefix hook for PIT FollowAction.Follow(bool forceFollow, float forcedDistance).
        /// Returns true when it changed PIT's arguments.
        /// </summary>
        internal static bool Apply(object followAction, BotOwner bot, float pitFollowDistance,
            ref bool forceFollow, ref float forcedDistance)
        {
            try
            {
                if (!PitFollowers.TraversalEnabled) return false;
                if (bot == null || string.IsNullOrEmpty(bot.ProfileId) || bot.GetPlayer == null) return false;
                var boss = bot.BotFollower?.BossToFollow;
                if (boss == null) return false;
                Vector3 leaderPosition = boss.Position;
                float now = Time.time;
                BotState state = Get(bot.ProfileId);
                bool v2 = global::BotTraversal.CoreV2.Host.FollowerOwnership.IsV2(bot);   // RC172b: Core v2's PIT follower
                bool eligible = v2 && PitTrailDriver.MovingFollowEligible(bot, true);   // RC191: a follower Core v2 does not drive is PIT's own; RC209: the ground apart
                bool airborne = eligible && bot.GetPlayer?.MovementContext?.IsGrounded != true;   // RC209
                float distance = Vector3.Distance(bot.Position, leaderPosition);
                BotMover mover = bot.Mover;
                bool moverHasPath = mover != null && mover.HasPathAndNoComplete;
                float staleness = moverHasPath ? Vector3.Distance(mover.RealDestPoint, leaderPosition) : -1f;
                var input = new MovingLeaderFollowPolicy.Input(
                    MovingFollowDistance, eligible, forceFollow, distance, pitFollowDistance, leaderSpeed,
                    leaderStoppedSince < 0f ? 0f : now - leaderStoppedSince,
                    now - state.LastAttemptAt <= PostTraversalWindowSeconds,
                    state.Active, IsDecisionDue(followAction, now), moverHasPath, staleness, now - state.LastForceAt,
                    eligible && PitTrailDriver.WorkAhead(bot), airborne);
                if (airborne) AirborneHolds++;   // RC209
                MovingLeaderFollowPolicy.Output output = MovingLeaderFollowPolicy.Decide(input);

                if (output.Active != state.Active)
                    Transition(bot, state, output, distance, pitFollowDistance, now);
                if (!output.Force) return false;

                forceFollow = true;
                forcedDistance = output.SuppliedDistance;
                state.LastForceAt = now;
                state.Forces++;
                state.LastReason = output.Reason;
                return true;
            }
            catch
            {
                return false; // never disturb PIT's own decision on a diagnostic/adapter failure
            }
        }

        private static void Transition(BotOwner bot, BotState state, MovingLeaderFollowPolicy.Output output,
            float distance, float pitFollowDistance, float now)
        {
            if (output.Active)
            {
                state.Active = true;
                state.ActivatedAt = now;
                state.Forces = 0;
                V2Log.Event("follow.movingLeader.start", bot, new
                {
                    distance = Math.Round(distance, 2),
                    pitFollowDistance,
                    movingFollowDistance = MovingFollowDistance,
                    leaderSpeed = Math.Round(leaderSpeed, 2),
                    postTraversal = now - state.LastAttemptAt <= PostTraversalWindowSeconds,
                    action = "askPitFollowActionToChaseInsideItsRadiusWhileLeaderMoves"
                });
            }
            else
            {
                V2Log.Event("follow.movingLeader.end", bot, new
                {
                    distance = Math.Round(distance, 2),
                    leaderSpeed = Math.Round(leaderSpeed, 2),
                    activeSeconds = Math.Round(now - state.ActivatedAt, 2),
                    forcedDecisions = state.Forces,
                    lastForceReason = state.LastReason.ToString(),
                    endReason = output.Reason.ToString(),
                    ineligible = output.Reason == MovingLeaderFollowPolicy.Reason.Ineligible ? PitTrailDriver.MovingFollowIneligibleWhy(bot) : null   // RC209
                });
                state.Active = false;
            }
        }

        private static bool IsDecisionDue(object followAction, float now)
        {
            if (followAction == null) return false;
            if (!fieldResolved)
            {
                fieldResolved = true;
                nextFollowUpdateAtField = followAction.GetType().GetField("nextFollowUpdateAt",
                    BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (nextFollowUpdateAtField != null && nextFollowUpdateAtField.FieldType != typeof(float))
                    nextFollowUpdateAtField = null;
            }
            if (nextFollowUpdateAtField == null || !nextFollowUpdateAtField.DeclaringType.IsInstanceOfType(followAction))
                return false;
            return (float)nextFollowUpdateAtField.GetValue(followAction) <= now;
        }

        private static BotState Get(string profileId)
        {
            if (!States.TryGetValue(profileId, out BotState state))
                States[profileId] = state = new BotState();
            return state;
        }
    }
}
