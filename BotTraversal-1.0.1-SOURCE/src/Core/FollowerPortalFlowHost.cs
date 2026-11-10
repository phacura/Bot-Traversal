#nullable disable
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.Core
{
    // RC162 (F9): PassThrough-off portal queue flow.
    //  - The ticket passes to the next bot once the head's BODY has physically cleared the entry along
    //    the canonical passage axis; the head keeps permission for its own step until it completes.
    //  - A waiting bot standing inside the entry lane backs off once along its approach lane.
    // No new owner/writer: the back-off uses the existing scoped Follow path commit inside the hold scope.
    internal static partial class FollowerTraversalTestRuntime
    {
        private const float PortalBackoffZoneMeters=1.6f;
        private const float PortalBackoffLaneLateral=1.2f;
        private const float PortalBackoffBehindMeters=2.6f;
        private const float PortalBackoffMaxPath=5f;
        private const float PortalBackoffTimeout=3f;

        private static bool TryReleaseCapabilityClearedPortalHead(BotOwner bot,FollowerPortalAdmission.Ticket ticket,Vector3 anchor,Vector3 axis)
        {
            if(bot==null||ticket==null||string.IsNullOrEmpty(ticket.Bot)||ticket.Bot==bot.ProfileId||axis.sqrMagnitude<.5f)return false;
            var head=BossPlayers.GetFollowerByProfileId(ticket.Bot)?.GetBot();
            if(!IsLiveBot(head)||!FollowerRouteMissions.TryGetValue(ticket.Bot,out var hm)||hm==null||hm.Lifecycle.Retired||
                hm.MissionId!=ticket.Mission||hm.CurrentStepIndex!=ticket.Step||ticket.Step<0||ticket.Step>=hm.Steps.Count)return false;
            var hs=hm.Steps[ticket.Step];if(hs==null)return false;
            var flatAxis=GetFlatDirection(axis);
            var delta=GetFlatDelta(anchor,head.Position);
            float forward=Vector3.Dot(delta,flatAxis);float lateral=(delta-flatAxis*forward).magnitude;
            double clearance=FollowerPortalAdmission.ClearanceFor(hs.Kind,GetPlanarDistance(hs.RawEntry,hs.RawExit));
            bool returning=IsCapabilityRouteRetryReturning(hm)||hm.FailureSequence!=null;
            if(!FollowerPortalAdmission.HeadPhysicallyCleared(forward,lateral,clearance,returning))return false;
            if(!CapabilityPortalQueue.ReleaseClearedHead(anchor.x,anchor.y,anchor.z,axis.x,axis.z,Time.time))return false;
            WriteEvent("capabilityPortalQueueHeadClearedEarly",bot,new{head=ticket.Bot,headMission=ticket.Mission,headStep=ticket.Step,
                headKind=hs.Kind,forwardPastEntry=forward,lateral,clearance,spacingSeconds=FollowerPortalAdmission.CompletionSpacingSeconds,
                headKeepsOwnStep=true,nativeSuccessRecorded=false});
            return true;
        }

        private static bool TryDriveCapabilityPortalBackoff(BotOwner bot,FollowerRouteMission m)
        {
            if(bot?.GetPlayer==null||m==null||m.CurrentStepIndex<0||m.CurrentStepIndex>=m.Steps.Count)return false;
            if(m.Rc162BackoffWaitStart!=m.PortalQueueWaitStartedAt)
            {m.Rc162BackoffWaitStart=m.PortalQueueWaitStartedAt;m.Rc162BackoffIssuedAt=-1f;m.Rc162BackoffDone=false;}
            if(m.Rc162BackoffDone)return false;
            var player=bot.GetPlayer;
            if(m.Rc162BackoffIssuedAt>=0f)
            {
                bool arrived=GetPlanarDistance(player.Position,m.Rc162BackoffTarget)<.35f;
                bool expired=Time.time-m.Rc162BackoffIssuedAt>PortalBackoffTimeout;
                bool moving=bot.Mover!=null&&bot.Mover.HasPathAndNoComplete;
                if(arrived||expired||!moving)
                {
                    m.Rc162BackoffDone=true;
                    WriteEvent("capabilityPortalQueueBackoffEnded",bot,new{missionId=m.MissionId,arrived,expired,
                        remaining=GetPlanarDistance(player.Position,m.Rc162BackoffTarget),nativeSuccessRecorded=false});
                    return false;
                }
                return true;
            }
            m.Rc162BackoffDone=true; // evaluated once per wait episode
            var step=m.Steps[m.CurrentStepIndex];if(step==null)return false;
            var axis=GetFlatDirection(step.RawExit-step.RawEntry);if(axis.sqrMagnitude<.5f||!player.MovementContext.IsGrounded)return false;
            var delta=GetFlatDelta(step.RawEntry,player.Position);
            float forward=Vector3.Dot(delta,axis);var side=delta-axis*forward;float lateral=side.magnitude;
            if(delta.magnitude>PortalBackoffZoneMeters||forward<-PortalBackoffZoneMeters||lateral>PortalBackoffLaneLateral)return false;
            long generation=FollowerMovementWriterAuthority.PeekExactGeneration(bot,out var owner);
            if(owner!=FollowerMovementWriterAuthority.WriterDomain.Follow||generation<=0)return false;
            var wanted=step.RawEntry-axis*PortalBackoffBehindMeters+Vector3.ClampMagnitude(side,.8f);
            if(!NavMesh.SamplePosition(wanted,out var hit,.8f,NavMesh.AllAreas))return false;
            var path=CalculateStrictPath(player.Position,hit.position);
            if(path?.StrictComplete!=true||path.PathLength>PortalBackoffMaxPath)return false;
            if(!FollowerMovementWriterAuthority.TryCommitScopedFollowPath(bot,hit.position,out var status)||status!=NavMeshPathStatus.PathComplete)return false;
            m.Rc162BackoffDone=false;m.Rc162BackoffIssuedAt=Time.time;m.Rc162BackoffTarget=hit.position;
            WriteEvent("capabilityPortalQueueBackoffStarted",bot,new{missionId=m.MissionId,stepIndex=m.CurrentStepIndex,step.EdgeId,
                forward,lateral,target=Vec(hit.position),pathLength=path.PathLength,nativeSuccessRecorded=false,bodyRelocated=false});
            return true;
        }
    }
}
