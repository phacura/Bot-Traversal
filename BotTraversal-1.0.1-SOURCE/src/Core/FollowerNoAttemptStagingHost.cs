#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using S=BotTraversal.Core.FollowerCapabilityFailureSequence.Stage;
using Policy=BotTraversal.CoreV2.Traversal.TraversalRecoveryPolicy;

namespace BotTraversal.Core
{
    // RC161: a failure where nothing physical was attempted (queue head never reached its entry, or a
    // probe timed out in Aligning/entry acquisition before the native actuator fired) is staged once per
    // bot+edge per 30 s: return behind the entry with the existing return driver, then replay the ORIGINAL
    // native step. It skips alternate-template/self-rescue substitution, and a return without progress
    // hands the bot back to ordinary Follow instead of a recovery teleport. Attempted failures keep the
    // existing ladder unchanged. No new writer, owner or learning data.
    internal static partial class FollowerTraversalTestRuntime
    {
        private static readonly Dictionary<string,float> Rc161NoAttemptStagingAt=new Dictionary<string,float>(StringComparer.Ordinal);

        private static bool TrySeedCapabilityNoAttemptStaging(BotOwner bot,FollowerRouteMission m,ProbeRuntime probe,string reason)
        {
            if(bot==null||m==null||m.Lifecycle.Retired||m.CurrentStepIndex<0||m.CurrentStepIndex>=m.Steps.Count)return false;
            var step=m.Steps[m.CurrentStepIndex];if(step==null)return false;
            if(FollowerCapabilityFailureSequence.IsCancellation(reason))return false;
            string key=bot.ProfileId+":"+step.EdgeId;
            float since=Rc161NoAttemptStagingAt.TryGetValue(key,out float at)?Time.time-at:float.MaxValue;
            if(probe!=null&&(!IsProbeLifecycleCurrent(probe)||!ReferenceEquals(probe.LifecycleMission,m)))return false;
            if(probe==null&&TryGetActiveProbe(bot,out _))return false; // queue path: only when no probe is running
            bool probeActive=probe!=null;
            string stage=probeActive?probe.Stage.ToString():null;
            if(!Policy.QualifiesForNoAttemptStaging(m.FailureSequence!=null,probeActive,stage,
                probeActive&&WasLearningV330NativeActuatorActuallyAttempted(probe),since))return false;
            Rc161NoAttemptStagingAt[key]=Time.time;
            // Seeded one stage before ReturnToEntry: the existing ladder advances exactly once into the
            // existing scoped return driver, with no alternate/self-rescue selection on the way.
            m.FailureSequence=new CapabilityFailureTransaction{Stage=S.SelfRescue,Episode=step.EpisodeId,Edge=step.EdgeId,
                Step=m.CurrentStepIndex,Original=CapabilitySemanticCommitment(m,step),NoAttemptStaging=true};
            WriteEvent("capabilityNoAttemptStaging",bot,new{missionId=m.MissionId,stepIndex=m.CurrentStepIndex,step.EdgeId,step.Kind,
                reason=reason??string.Empty,probeStage=stage??"none",
                action="returnBehindEntryThenReplayOriginalNativeNoAlternateNoTeleport",nativeSuccessRecorded=false});
            return true;
        }

        private static bool RequestCapabilityRetryOrNoAttemptStaging(BotOwner bot,FollowerRouteMission m,string reason)
        {
            bool seeded=TrySeedCapabilityNoAttemptStaging(bot,m,null,reason);
            bool accepted=TryRequestCapabilityFullRouteRetry(bot,m,seeded?"noAttemptStaging:"+reason:reason);
            if(seeded&&!accepted&&m.FailureSequence!=null&&m.FailureSequence.NoAttemptStaging&&!IsCapabilityRouteRetryReturning(m))
                m.FailureSequence=null; // no return plan could be built; leave the mission exactly as before
            return accepted;
        }

        private static bool PrepareCapabilityNoAttemptReplay(FollowerRouteMission fresh)
        {
            if(fresh?.FailureSequence==null||!fresh.FailureSequence.NoAttemptStaging)return false;
            fresh.FailureSequence=null; // replay the original native step, not an alternate template
            return true;
        }

        private static bool TryReleaseCapabilityNoAttemptReturn(BotOwner bot,FollowerRouteMission m,CapabilityFailureTransaction state)
        {
            if(bot==null||m==null||state==null||!state.NoAttemptStaging)return false;
            m.Lifecycle.CancelFullRetry();
            WriteEvent("capabilityNoAttemptReleasedToFollow",bot,new{missionId=m.MissionId,stepIndex=m.CurrentStepIndex,edgeId=state.Edge,
                reason="noAttemptStagingReturnNoProgress",teleport=false,nativeSuccessRecorded=false});
            // Same route-work cleanup the recovery teleport uses, without relocating the body.
            ClearCapabilityRouteWorkForTeleport(bot,"noAttemptStagingReleasedToFollow");
            ArmCapabilityReleasedFollowStuckGuard(bot,state.Edge); // RC163
            return true;
        }
    }
}
