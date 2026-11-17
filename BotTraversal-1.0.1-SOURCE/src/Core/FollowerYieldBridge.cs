#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Crowd;

namespace BotTraversal.Core
{
    // RC165 read-only bridge for CoreV2.Crowd.YieldController. Answers "may this follower step aside
    // now", "how much right of way does it have" and "is this point inside a traversal lane". No
    // owner, mission, queue or learning state is changed here.
    internal static partial class FollowerTraversalTestRuntime
    {
        private static readonly List<FollowerPortalAdmission.Ticket> YieldPortalScratch = new List<FollowerPortalAdmission.Ticket>();

        /// <summary>
        /// RC166d: MovementContext.IsGrounded drops for single frames while a bot walks over small steps or
        /// is nudged (RC166c raid: 35 of 198 yields ended "busy:airborne", 15 of them in their first frame,
        /// and briefly ungrounded teammates became immovable obstacles for the group planner). A bot counts
        /// as airborne only after 0.6 s without ground.
        /// </summary>
        private const float YieldAirborneGraceSeconds = 0.6f;
        private static readonly Dictionary<string, float> YieldLastGroundedAt = new Dictionary<string, float>(StringComparer.Ordinal);

        /// <summary>
        /// A follower may step aside only while idle under ordinary Follow: no traversal probe, route
        /// mission, portal wait, legacy recovery, teleport, combat, medical, hands interaction or
        /// player command other than Hold (Hold allows a 0.5 m shuffle).
        /// </summary>
        internal static bool YieldEligibility(BotOwner bot, out bool hold, out string why)
        {
            hold = false;
            why = "ok";
            Player player = bot?.GetPlayer;
            MovementContext context = player?.MovementContext;
            if (!IsLiveBot(bot) || context == null) { why = "notAlive"; return false; }
            float now = Time.time;
            if (context.IsGrounded) YieldLastGroundedAt[bot.ProfileId] = now;
            else if (!YieldLastGroundedAt.TryGetValue(bot.ProfileId, out float groundedAt) || now - groundedAt > YieldAirborneGraceSeconds)
            { why = "airborne"; return false; }
            if (HasActiveTraversalProbe(bot)) { why = "traversalProbe"; return false; }
            if (global::BotTraversal.CoreV2.Follow.PitTrailDriver.Guards(bot)) { why = "coreV2Route"; return false; }   // RC172b
            if (TryGetActiveFollowerRouteMission(bot, out _)) { why = "routeMission"; return false; }
            if (IsCapabilityPortalWaiting(bot)) { why = "portalQueue"; return false; }
            if (LegacyRecoveryBlocksYield(bot, out _)) { why = "legacyRecovery"; return false; }   // RC171c: a bare latch under Follow does not
            if (IsTeleportTransactionActive(bot)) { why = "teleport"; return false; }
            if (bot.Memory?.HaveEnemy == true || FollowerStateAuthorityCoordinator.HasCombatMovementClaim(bot, out _)) { why = "combat"; return false; }
            if (FollowerMedical.IsUsingMedical(bot) || FollowerMedical.IsHandsInteractionActiveForAuthority(player)) { why = "medicalOrHands"; return false; }
            if (context.OverridenState != null || context.OverridenControlsState != null || context.IgnoreDeltaMovement) { why = "overriddenState"; return false; }
            var follower = BossPlayers.GetFollowerByProfileId(bot.ProfileId);
            if (follower == null) { why = "notRegistered"; return false; }
            if (follower.TryPeekActiveCommand(out FollowerCommandType command, out _, out _) && command != FollowerCommandType.None)
            {
                if (command != FollowerCommandType.HoldPosition) { why = "command:" + command; return false; }
                hold = true;
            }
            return true;
        }

        /// <summary>
        /// RC171c: legacy recovery as the yield sees it (YieldPolicy.LegacyRecoveryBlocksYield). latchIgnored: the terminal
        /// recovery latch is set but ordinary Follow owns the movement writer, so it does not hold the bot.
        /// </summary>
        internal static bool LegacyRecoveryBlocksYield(BotOwner bot, out bool latchIgnored)
        {
            latchIgnored = false;
            string id = bot?.ProfileId ?? string.Empty;
            bool strategyOrReturn = HasCapabilityFailureStrategy(bot) || IsCapabilityReturnInProgress(bot);
            FollowerMovementRecoveryStates.TryGetValue(id, out var state);
            bool latched = state != null && state.LearningV350TerminalRecoveryEligible;
            bool followOwns = false;
            if (latched)
            {
                FollowerMovementWriterAuthority.GetCurrentGeneration(bot, out FollowerMovementWriterAuthority.WriterDomain owner);
                followOwns = owner == FollowerMovementWriterAuthority.WriterDomain.Follow;
            }
            bool blocks = YieldPolicy.LegacyRecoveryBlocksYield(strategyOrReturn, state != null && state.LifecycleRecoveryMission != null,
                state != null && state.LowStepActive, state != null && state.JumpLandingSince >= 0f, latched, followOwns);
            latchIgnored = latched && !blocks;
            return blocks;
        }

        /// <summary>RC171c: yield.start says when the bot yielded past a bare terminal recovery latch.</summary>
        internal static bool YieldLatchIgnored(BotOwner bot) { LegacyRecoveryBlocksYield(bot, out bool ignored); return ignored; }

        internal static YieldPriority YieldPriorityOf(BotOwner bot, float planarSpeed)
        {
            if (HasActiveTraversalProbe(bot)) return YieldPriority.Executing;
            if (TryGetActiveFollowerRouteMission(bot, out _) || IsCapabilityPortalWaiting(bot)) return YieldPriority.PortalHolder;
            if (planarSpeed >= 0.6f || bot?.Mover?.IsMoving == true) return YieldPriority.Moving;
            return YieldPriority.Stationary;
        }

        /// <summary>
        /// Inside the approach/crossing lane of a traversal that any follower is queued for or replaying:
        /// 2.5 m behind the entry to 1 m past the exit, 0.9 m either side.
        /// </summary>
        internal static bool IsInsideTraversalLane(Vector3 point)
        {
            YieldPortalScratch.Clear();
            CapabilityPortalQueue.CopyActive(YieldPortalScratch);
            foreach (var t in YieldPortalScratch)
            {
                var anchor = new Vector3((float)t.X, (float)t.Y, (float)t.Z);
                var axis = new Vector3((float)t.DX, 0f, (float)t.DZ);
                if (InLane(point, anchor, anchor + axis.normalized * 2.0f, axis)) return true;
            }
            foreach (var m in FollowerRouteMissions.Values)
            {
                if (m == null || m.Lifecycle.Retired) continue;
                int i = m.CurrentStepIndex;
                if (i < 0 || i >= m.Steps.Count || m.Steps[i] == null) continue;
                var s = m.Steps[i];
                Vector3 axis = s.Exit - s.Entry;
                axis.y = 0f;
                if (InLane(point, s.Entry, s.Exit, axis)) return true;
            }
            return false;
        }

        private static bool InLane(Vector3 p, Vector3 entry, Vector3 exit, Vector3 axis)
            => YieldPolicy.InLane(p.x, p.y, p.z, entry.x, entry.y, entry.z, exit.x, exit.y, exit.z, axis.x, axis.z);
    }
}
