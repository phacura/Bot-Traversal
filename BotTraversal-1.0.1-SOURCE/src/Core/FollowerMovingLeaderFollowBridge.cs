#nullable disable
using EFT;

namespace BotTraversal.Core
{
    // RC160: read-only eligibility for the CoreV2 moving-leader follow adapter. Mirrors the
    // existing ordinary-Follow gait eligibility (SelectCapabilityOrdinaryFollowGait) and adds
    // the grounded / native-actor guards. It acquires nothing and writes nothing.
    internal static partial class FollowerTraversalTestRuntime
    {
        internal static bool IsCapabilityOrdinaryFollowEligible(BotOwner bot)
        {
            var player = bot?.GetPlayer;
            var context = player?.MovementContext;
            if (bot == null || context == null || bot.Mover == null || !IsLiveBot(bot)) return false;
            var follower = BossPlayers.GetFollowerByProfileId(bot.ProfileId);
            long generation = FollowerMovementWriterAuthority.PeekExactGeneration(bot, out var owner);
            return generation > 0 && owner == FollowerMovementWriterAuthority.WriterDomain.Follow && follower != null &&
                !(follower.TryPeekActiveCommand(out var command, out _, out _) && command != FollowerCommandType.None) &&
                !HasActiveTraversalProbe(bot) && !TryGetActiveFollowerRouteMission(bot, out _) &&
                !IsLearningV350TerminalPhysicalRecoveryEligible(bot) && !IsTeleportTransactionActive(bot) &&
                !IsCapabilityPortalWaiting(bot) && !IsCapabilityReturnInProgress(bot) && !HasCapabilityFailureStrategy(bot) &&
                context.IsGrounded && !IsProbeTraversalState(player.CurrentStateName) &&
                context.OverridenState == null && context.OverridenControlsState == null && !context.IgnoreDeltaMovement &&
                !FollowerMedical.IsUsingMedical(bot) && !FollowerMedical.IsHandsInteractionActiveForAuthority(player) &&
                !FollowerEnvironment.TryGetImmediateSurvivalThreat(bot, out _) &&
                !FollowerStateAuthorityCoordinator.HasCombatMovementClaim(bot, out _) &&
                bot.Memory?.HaveEnemy != true && bot.Memory?.IsUnderFire != true;
        }

        // RC161: the leader made a traversal this follower has not consumed, or BT already owns an
        // approach (route mission debt / BT route-delivery lease). BT's breadcrumb route then owns
        // the approach and run-up; RC160's direct chase must not carry the follower onto the entry.
        internal static bool IsCapabilityTraversalWorkAhead(BotOwner bot)
        {
            if (bot == null) return false;
            return HasCapabilityNewRecordedWork(bot) || HasCapabilityUnresolvedRouteWork(bot) ||
                   global::BotTraversal.LegacyOriginalPITFollowBridge.HasActiveDelivery(bot);
        }
    }
}
