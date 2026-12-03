#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Diagnostics
{
    internal enum DiagnosticDetail
    {
        Summary = 0,
        Decision = 1,
        Trace = 2
    }

    /// <summary>
    /// RC159 JSONL detail filter. Summary keeps outcome/KPI events only. Decision (default)
    /// keeps every legacy decision event except a short list of very high-volume per-frame
    /// confirmations whose content is now covered by the 20Hz black box. Trace keeps everything
    /// and additionally streams motion.trace once per second per bot.
    /// </summary>
    internal static class DiagnosticLevels
    {
        internal static DiagnosticDetail Current =>
            BotTraversalPlugin.DebugLogDetail != null ? BotTraversalPlugin.DebugLogDetail.Value : DiagnosticDetail.Decision;

        private static readonly HashSet<string> SummaryEvents = new HashSet<string>(StringComparer.Ordinal)
        {
            "diagnosticStart", "diagnosticStop", "session.header", "adapter.status",
            "learningV322TraversalAttemptSummary", "traversal.timeline", "traversal.rejoin",
            "motion.stall", "motion.stallEnd", "motion.handoff", "motion.zeroInputSummary",
            "followerSnapshot", "playerBreadcrumb", "playerTraversalEpisodeRegistered",
            "capabilityFailureSequenceAdvanced", "capabilityFullRouteRetryRequested",
            "capabilitySequenceSelectionFailed", "followTraversalCommitCleared", "traversalPerfSpike",
            "learningV343TraversalFrameLoadSample", "follow.movingLeader.start", "follow.movingLeader.end",
            "capabilityNoAttemptStaging", "capabilityNoAttemptReleasedToFollow", "capabilityWalkThroughWallSlide", "capabilityWalkThroughInitialOverlapIgnored",
            "capabilityPortalQueueHeadClearedEarly", "capabilityPortalQueueHeadBodyBlocked", "capabilityReleasedFollowStuckTeleport", "capabilityReleasedFollowRecovered", "motion.carry",
            "v2.watchdog", "v2.watchdog.cleared", "navlink.probe", "perf.frame", "link.gate.stats",
            "yield.start", "yield.end", "yield.noSpot", "yield.playerBlocked", "yield.contact", "yield.contactFollowers", "yield.group", "yield.rest", "test.spawn", "test.target", "test.result", "test.clear", "test.linkHint", "test.hostility", "test.jump", "test.stuck",
            "link.import", "link.validate", "link.publish", "link.edges", "link.hygiene", "v2.ledger", "link.revoke", "link.leak", "link.shadow", "link.shadow.summary", "navmesh.agents",
            "v2.agent.crossing", "v2.agent.result", "v2.agent.failure", "v2.agent.release", "v2.agent.finishing", "v2.agent.snapBack", "v2.agent.summary", "v2.agent.door", "v2.agent.lookBack", "v2.zeroInput.violation",
            // RC169
            "v2.arbiter.decision", "v2.arbiter.result", "v2.arbiter.refresh", "v2.agent.queue", "v2.agent.admitted", "v2.agent.waitSpot",
            "v2.agent.alternate", "v2.agent.teleport", "test.forceFailure",
            // RC171h: the crouch gait (a few lines per crossing) and the pose guard bypass
            "v2.agent.pose", "v2.pose.bypass",
            // RC171i: the legacy follower crouch hold (two lines per passage)
            "v2.follower.pose",
            // RC172c6: an Approach that gave its grant to a bot closer to the staging point
            "v2.agent.yield",
            // RC173: general bots - a stranded general bot (the link is quarantined for them) and the SAIN / ORBIT hooks found
            "v2.stranded", "v2.adapter.hooks",
            // RC173b: the general bots every 60 s under AllNonPit (drivers, ORBIT route jobs given links, takeovers)
            "v2.general.summary",
            // RC172a: trail-first following (a few lines per demonstration and follower)
            "v2.trail.cross", "v2.trail.skip", "v2.trail.chase", "v2.trail.result", "v2.trail.chain", "v2.trail.edge", "v2.trail.refused",
            "v2.trail.decision", "v2.trail.summary", "v2.agent.trail",
            // RC173h: teleports of followers (F4 and others), pull-backs undone, regroup spots replaced; trail cursor moved
            "v2.teleport", "v2.teleport.pullBack", "v2.teleport.respot", "v2.trail.teleported", "v2.trail.teammate", "v2.trail.sameWay",
            // RC173i: a chain step that waited for its line; a follower's movement quality every ~3 s while it moves
            "v2.trail.chainQueued", "v2.motion.quality",
            // RC174: zero-shot rescues (a few lines per failure), the template library and the NavMesh watch (a few per raid)
            "v2.rescue", "v2.templates", "v2.navmesh",
            // RC196: a stall before the far side walked again from the staging point (one line per restart)
            "v2.agent.restart",
            // RC197: the first in line walked up to the staging point behind a Walk / Drop holder (one line per stretch in line)
            "v2.agent.moveUp",
            // RC215: Fika multiplayer learning (the role once a raid, a client's demonstrations sent, the host's refusals, the census)
            "v2.fika.role", "v2.fika.summary", "v2.fika.followers", "v2.demo.sent", "v2.demo.remote"
        };

        // Measured in RC158 raids (bigmap g5 / Interchange g2) as the highest-volume
        // confirmations that carry no information the black box does not already hold.
        private static readonly HashSet<string> TraceOnlyEvents = new HashSet<string>(StringComparer.Ordinal)
        {
            "motion.trace",
            "learningV372RouteMissionUsesCurrentEpisodeWalkThroughGeometry",
            "learningV372CurrentEpisodeWalkThroughExecutionGeometryBound",
            "learningV378CurrentRaidWalkThroughDisproofRejectedByLocalTopology",
            "learningV420CanonicalPhysicalRouteNavMeshRelinkSuppressed",
            "learningV409MeasuredNativeLocomotionProgress",
            "learningV409NativeLocomotionIntentPublished",
            "learningV347CurrentRaidTraversalAuthorityGranted",
            "learningV347CurrentRaidAuthoritySelectorAccepted",
            "learningV31NativeProvenEdgeLoaded",
            "learningV414NativeInputLeasePublished",
            "learningV410ExactActiveProbeOwnsPhysicalProducer",
            "learningV375ContinuousRouteProducerBridged",
            "learningV365ContinuousPhysicalRouteProducer",
            "learningV430ActiveActuatorDebtRetained",
            "learningV414WalkThroughVirtualCorridorMotionPublished",
            "learningV385WalkThroughPreEntryProbeOwnsTranslation",
            "learningV411ExactWalkThroughFullLifecycleProducerOwnership",
            "learningV380ActiveActuatorLifecycleOwnership",
            "learningV31ShadowRouteSubstitutedProvenParent",
            "learningV317KnownPortalPreemptionDeferredToRouteMission",
            "learningV416WalkThroughNativeSprintEnvelopeApplied",
            "learningV432StationaryVisualLocomotionNeutralized",
            "cf75ShadowFreshFollowPhysicalAckWindow",
            "capabilityWalkingTurnPrecision",
            "v2rc52WorldLockedIngressInput",
            "capabilityNativeInputMaintained",
            "movementWriterObservedUnscoped"
        };

        internal static bool Allows(string eventType)
        {
            DiagnosticDetail level = Current;
            if (level >= DiagnosticDetail.Trace) return true;
            if (string.IsNullOrEmpty(eventType)) return true;
            if (level == DiagnosticDetail.Summary) return SummaryEvents.Contains(eventType);
            return !TraceOnlyEvents.Contains(eventType);
        }
    }
}
