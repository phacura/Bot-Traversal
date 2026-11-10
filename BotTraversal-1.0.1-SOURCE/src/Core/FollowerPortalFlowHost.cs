#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace BotTraversal.Core
{
    // RC162/RC163 (F9): PassThrough-off portal queue flow and released-follow safety.
    //  - The ticket passes to the next bot once the head's BODY is past the passage EXIT (+1 m) along the
    //    canonical axis; the head keeps permission for its own step until it completes (RC163: was entry-based).
    //  - A head blocked by another follower's body waits (bounded) instead of being staged as "no progress".
    //  - A bot handed back to Follow after a failed no-attempt return is watched; if it cannot follow
    //    (leader far, body not moving) it receives the existing recovery teleport (RC163 stuck guard).
    // No new owner/writer: the teleport uses the existing automatic-recovery teleport transaction.
    internal static partial class FollowerTraversalTestRuntime
    {
        private const float HeadBodyBlockMeters=1.2f;
        private const float ReleasedFollowGuardSeconds=8f;
        private const float ReleasedFollowGuardMaxSeconds=20f;
        private const float ReleasedFollowProgressMeters=3f;
        private const float ReleasedFollowLeaderMeters=8f;

        private sealed class ReleasedFollowGuard
        {
            internal Vector3 Start;internal float ArmedAt;internal int Edge;internal float LeaderStart;
        }
        private static readonly Dictionary<string,ReleasedFollowGuard> ReleasedFollowGuards=new Dictionary<string,ReleasedFollowGuard>(StringComparer.Ordinal);

        private static bool TryReleaseCapabilityClearedPortalHead(BotOwner bot,FollowerPortalAdmission.Ticket ticket,Vector3 anchor,Vector3 axis)
        {
            if(bot==null||ticket==null||string.IsNullOrEmpty(ticket.Bot)||ticket.Bot==bot.ProfileId||axis.sqrMagnitude<.5f)return false;
            string headId=ticket.Bot;int headMission=ticket.Mission,headStep=ticket.Step;
            var head=BossPlayers.GetFollowerByProfileId(headId)?.GetBot();
            if(!IsLiveBot(head)||!FollowerRouteMissions.TryGetValue(headId,out var hm)||hm==null||hm.Lifecycle.Retired||
                hm.MissionId!=headMission||hm.CurrentStepIndex!=headStep||headStep<0||headStep>=hm.Steps.Count)return false;
            var hs=hm.Steps[headStep];if(hs==null)return false;
            var flatAxis=GetFlatDirection(axis);
            var delta=GetFlatDelta(anchor,head.Position);
            float forward=Vector3.Dot(delta,flatAxis);float lateral=(delta-flatAxis*forward).magnitude;
            double clearance=FollowerPortalAdmission.ClearanceFor(hs.Kind,GetPlanarDistance(hs.RawEntry,hs.RawExit));
            bool returning=IsCapabilityRouteRetryReturning(hm)||hm.FailureSequence!=null;
            if(!FollowerPortalAdmission.HeadPhysicallyCleared(forward,lateral,clearance,returning))return false;
            if(!CapabilityPortalQueue.ReleaseClearedHead(anchor.x,anchor.y,anchor.z,axis.x,axis.z,Time.time))return false;
            WriteEvent("capabilityPortalQueueHeadClearedEarly",bot,new{head=headId,headMission,headStep,
                headKind=hs.Kind,forwardPastEntry=forward,lateral,clearance,spacingSeconds=FollowerPortalAdmission.CompletionSpacingSeconds,
                headKeepsOwnStep=true,nativeSuccessRecorded=false});
            return true;
        }

        // RC163: another registered follower's body within 1.2 m of this queue head (same level), alongside
        // or ahead toward the entry. A follower waiting BEHIND the head does not block it.
        private static bool IsCapabilityHeadBodyBlocked(BotOwner bot,Vector3 entry,out string blocker,out float distance)
        {
            blocker=null;distance=float.MaxValue;
            if(bot?.GetPlayer==null)return false;
            Vector3 body=bot.Position;
            Vector3 toEntry=GetFlatDirection(entry-body);
            foreach(var other in FollowerEnvironment.RegisteredFollowers)
            {
                if(other==null||other.ProfileId==bot.ProfileId||!IsLiveBot(other))continue;
                Vector3 p=other.Position;
                if(Mathf.Abs(p.y-body.y)>1.5f)continue;
                if(toEntry.sqrMagnitude>.5f&&Vector3.Dot(GetFlatDelta(body,p),toEntry)<-.3f)continue;
                float d=GetPlanarDistance(body,p);
                if(d<distance){distance=d;blocker=other.Profile?.Nickname??other.ProfileId;}
            }
            return distance<=HeadBodyBlockMeters;
        }

        private static void ArmCapabilityReleasedFollowStuckGuard(BotOwner bot,int edge)
        {
            if(bot?.GetPlayer==null||string.IsNullOrEmpty(bot.ProfileId))return;
            var leader=FollowerEnvironment.LocalPlayer;
            ReleasedFollowGuards[bot.ProfileId]=new ReleasedFollowGuard{Start=bot.Position,ArmedAt=Time.time,Edge=edge,
                LeaderStart=IsLivePlayer(leader)?Vector3.Distance(bot.Position,leader.Position):-1f};
        }

        internal static void TickCapabilityReleasedFollowStuckGuard(BotOwner bot)
        {
            if(bot==null||ReleasedFollowGuards.Count==0||!ReleasedFollowGuards.TryGetValue(bot.ProfileId??string.Empty,out var guard))return;
            try
            {
                float age=Time.time-guard.ArmedAt;
                float moved=GetPlanarDistance(bot.Position,guard.Start);
                if(!IsLiveBot(bot)||age>ReleasedFollowGuardMaxSeconds){ReleasedFollowGuards.Remove(bot.ProfileId);return;}
                // Working again (new probe / route mission) or genuinely following: the guard is done.
                if(HasActiveTraversalProbe(bot)||TryGetActiveFollowerRouteMission(bot,out _)||moved>=ReleasedFollowProgressMeters)
                {
                    ReleasedFollowGuards.Remove(bot.ProfileId);
                    WriteEvent("capabilityReleasedFollowRecovered",bot,new{edgeId=guard.Edge,age,moved,nativeSuccessRecorded=false});
                    return;
                }
                if(age<ReleasedFollowGuardSeconds)return;
                var leader=FollowerEnvironment.LocalPlayer;
                if(!IsLivePlayer(leader))return;
                float leaderDistance=Vector3.Distance(bot.Position,leader.Position);
                if(leaderDistance<=ReleasedFollowLeaderMeters||!IsCapabilityRouteRetrySafe(bot)||IsTeleportTransactionActive(bot))return;
                ReleasedFollowGuards.Remove(bot.ProfileId);
                WriteEvent("capabilityReleasedFollowStuckTeleport",bot,new{edgeId=guard.Edge,age,moved,leaderDistance,
                    leaderDistanceAtRelease=guard.LeaderStart,reason="releasedToFollowButCannotFollow",nativeSuccessRecorded=false});
                if(FollowerSafeTeleport.TryFindSafeSpotNearDestination(bot,leader.Position,out var spot))
                {
                    long origin=PrepareForAutomaticRecoveryTeleport(bot,"releasedFollowStuckGuard");
                    if(origin>0&&FollowerSafeTeleport.TryTeleport(bot,spot,"releasedFollowStuckGuard",out _,issuedTeleportGeneration:origin))
                    {
                        if(FollowerMovementWriterAuthority.TryEnterBoundPhysicalMotion(bot,
                            FollowerMovementWriterAuthority.WriterDomain.Teleport,origin,out var postTeleportScope,out _))
                            using(postTeleportScope)NotifyAutomaticRecoveryTeleportCompleted(bot,"releasedFollowStuckGuard");
                    }
                }
            }
            catch(Exception ex)
            {
                ReleasedFollowGuards.Remove(bot.ProfileId);
                LogError("released-follow stuck guard failed: "+ex.Message);
            }
        }

        internal static void ResetCapabilityReleasedFollowGuards()=>ReleasedFollowGuards.Clear();
    }
}
