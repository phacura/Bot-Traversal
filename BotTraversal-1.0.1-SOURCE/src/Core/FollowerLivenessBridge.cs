#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Arbitration;

namespace BotTraversal.Core
{
    // RC164 bridge for the eight-second guarantee (CoreV2.Arbitration.LivenessWatchdog).
    // Wraps existing, live-proven legacy procedures only; adds no new movement writer or rule:
    //  - stage 1 (kick): never cancels legacy work. In the RC163 raid replay 22 of 33 stalls cleared on
    //    their own within the next 4 s; cancelling route work there would drop a traversal that was about
    //    to run (the RC160 class of regression). When no legacy work owns the bot, the existing Follow
    //    reacquire is re-armed; otherwise stage 1 only records the episode.
    //  - stage 2 (final): the same automatic recovery teleport transaction RC163's released-follow stuck
    //    guard uses (PrepareForAutomaticRecoveryTeleport -> FollowerSafeTeleport -> completion notice).
    internal static partial class FollowerTraversalTestRuntime
    {
        internal static LivenessPolicy.Exemption LivenessExemption(BotOwner bot, out string why)
        {
            why = "none";
            if (!IsLiveBot(bot)) { why = "notAlive"; return LivenessPolicy.Exemption.Hard; }
            if (IsTeleportTransactionActive(bot)) { why = "teleportActive"; return LivenessPolicy.Exemption.Hard; }
            if (bot.Memory?.HaveEnemy == true) { why = "combat"; return LivenessPolicy.Exemption.Hard; }
            if (!IsCapabilityRouteRetrySafe(bot)) { why = "commandMedicalCombatOrOverride"; return LivenessPolicy.Exemption.Hard; }
            if (HasActiveTraversalProbe(bot)) { why = "traversalProbe"; return LivenessPolicy.Exemption.Soft; }
            if (IsCapabilityPortalWaiting(bot)) { why = "portalQueue"; return LivenessPolicy.Exemption.Soft; }
            return LivenessPolicy.Exemption.None;
        }

        /// <summary>Entry of the active route-mission step, when the bot is replaying the leader's route.</summary>
        internal static bool TryGetLivenessMissionTarget(BotOwner bot, out Vector3 target)
        {
            target = default;
            if (!TryGetActiveFollowerRouteMission(bot, out var m) || m == null) return false;
            int i = m.CurrentStepIndex;
            if (i < 0 || i >= m.Steps.Count || m.Steps[i] == null) return false;
            target = m.Steps[i].Entry;
            return target.sqrMagnitude > 0.0001f;
        }

        /// <summary>
        /// RC165: true only while legacy recovery is actually running. FollowerMovementRecoveryStates holds
        /// a state object for every follower once it has been updated, so its mere presence (RC164) made
        /// every stage-1 kick report "observedLegacyWorkOwnsBot" and never re-arm Follow.
        /// </summary>
        internal static bool IsLivenessLegacyRecoveryActive(BotOwner bot)
        {
            string id = bot?.ProfileId ?? string.Empty;
            if (HasCapabilityFailureStrategy(bot) || IsCapabilityReturnInProgress(bot)) return true;
            if (!FollowerMovementRecoveryStates.TryGetValue(id, out var state) || state == null) return false;
            return state.LearningV350TerminalRecoveryEligible || state.LifecycleRecoveryMission != null ||
                   state.LowStepActive || state.JumpLandingSince >= 0f;
        }

        internal static object LivenessDescribe(BotOwner bot)
        {
            string id = bot?.ProfileId ?? string.Empty;
            bool mission = TryGetActiveFollowerRouteMission(bot, out var m);
            return new
            {
                hasProbe = HasActiveTraversalProbe(bot),
                hasMission = mission,
                missionId = mission ? m.MissionId : -1,
                missionStep = mission ? m.CurrentStepIndex : -1,
                activeRecovery = IsLivenessLegacyRecoveryActive(bot),
                portalWaiting = IsCapabilityPortalWaiting(bot),
                releasedFollowGuard = ReleasedFollowGuards.ContainsKey(id)
            };
        }

        internal static string LivenessKick(BotOwner bot, string reason)
        {
            try
            {
                if (!IsLiveBot(bot)) return "notAlive";
                if (HasActiveTraversalProbe(bot)) return "probeActiveNotTouched";
                string id = bot.ProfileId ?? string.Empty;
                bool legacyWork = TryGetActiveFollowerRouteMission(bot, out _) ||
                    IsLivenessLegacyRecoveryActive(bot) || IsCapabilityPortalWaiting(bot);
                if (legacyWork) return "observedLegacyWorkOwnsBot";
                ArmFollowReacquireAfterAuthorityReset(bot, "livenessKick");
                return "followRearmed";
            }
            catch (Exception ex)
            {
                LogError("liveness kick failed: " + ex.Message);
                return "exception:" + ex.GetType().Name;
            }
        }

        internal static string LivenessTeleport(BotOwner bot, string reason)
        {
            try
            {
                if (!IsLiveBot(bot)) return "notAlive";
                var leader = FollowerEnvironment.LocalPlayer;
                if (!IsLivePlayer(leader)) return "noLeader";
                if (IsTeleportTransactionActive(bot)) return "teleportActive";
                if (!IsCapabilityRouteRetrySafe(bot)) return "notSafe";
                if (!FollowerSafeTeleport.TryFindSafeSpotNearDestination(bot, leader.Position, out var spot)) return "noSafeSpot";
                bool probeActive = HasActiveTraversalProbe(bot);
                long origin = PrepareForAutomaticRecoveryTeleport(bot, "livenessWatchdog");
                if (origin <= 0) return "prepareFailed";
                // The stuck/wrong-way work is abandoned like F4 does, unless a probe is mid-flight: the
                // standard recovery transaction then keeps owning and reconciling that probe.
                if (!probeActive) ClearCapabilityRouteWorkForTeleport(bot, "livenessWatchdog:" + (reason ?? string.Empty));
                ReleasedFollowGuards.Remove(bot.ProfileId ?? string.Empty);
                if (!FollowerSafeTeleport.TryTeleport(bot, spot, "livenessWatchdog", out _, issuedTeleportGeneration: origin))
                    return "teleportRefused";
                if (FollowerMovementWriterAuthority.TryEnterBoundPhysicalMotion(bot,
                    FollowerMovementWriterAuthority.WriterDomain.Teleport, origin, out var postTeleportScope, out _))
                    using (postTeleportScope) NotifyAutomaticRecoveryTeleportCompleted(bot, "livenessWatchdog");
                return probeActive ? "teleportedProbeReconciled" : "teleportedRouteWorkCleared";
            }
            catch (Exception ex)
            {
                LogError("liveness teleport failed: " + ex.Message);
                return "exception:" + ex.GetType().Name;
            }
        }
    }
}
