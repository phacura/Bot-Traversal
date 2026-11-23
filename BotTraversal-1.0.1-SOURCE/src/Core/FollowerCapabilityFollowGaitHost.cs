using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace BotTraversal.Core
{
    internal static partial class FollowerTraversalTestRuntime
    {
        internal static bool SelectCapabilityOrdinaryFollowGait(BotOwner bot,bool requested,float followDistance)
        {
            var player=bot?.GetPlayer;var context=player?.MovementContext;
            var leader=bot?.BotFollower?.BossToFollow;
            if(bot==null||context==null||leader==null||bot.Mover==null||!IsLiveBot(bot))return requested;
            var follower=BossPlayers.GetFollowerByProfileId(bot.ProfileId);
            long generation=FollowerMovementWriterAuthority.PeekExactGeneration(bot,out var owner);
            bool eligible=generation>0&&owner==FollowerMovementWriterAuthority.WriterDomain.Follow&&follower!=null&&
                !(follower.TryPeekActiveCommand(out var command,out _,out _)&&command!=FollowerCommandType.None)&&
                !HasActiveTraversalProbe(bot)&&!TryGetActiveFollowerRouteMission(bot,out _)&&
                !IsLearningV350TerminalPhysicalRecoveryEligible(bot)&&!IsTeleportTransactionActive(bot)&&
                context.OverridenState==null&&context.OverridenControlsState==null&&!context.IgnoreDeltaMovement&&
                !FollowerMedical.IsUsingMedical(bot)&&!FollowerMedical.IsHandsInteractionActiveForAuthority(player)&&
                !FollowerEnvironment.TryGetImmediateSurvivalThreat(bot,out _)&&
                !FollowerStateAuthorityCoordinator.HasCombatMovementClaim(bot,out _);
            float distance=Vector3.Distance(player.Position,leader.Position);
            bool selected=FollowerCapabilityFollowGaitPolicy.Select(requested,bot.Mover.Sprinting,eligible,
                context.CanWalk&&context.CanSprint,distance,followDistance);
            if(eligible&&selected!=requested&&ShouldEmitDiagnostic("capabilityFollowGaitHysteresis",bot,.5f))
                WriteEvent("capabilityFollowGaitHysteresis",bot,new{generation,distance,followDistance,requested,
                    selected,currentSprint=bot.Mover.Sprinting,source="originalPITFollowAction",newOwner=false});
            return selected;
        }
    }
    internal static class FollowerCapabilityFollowGaitPatch
    {
        private static MethodInfo FollowDistance;
        internal static bool NativeGaitHysteresis;
        // RC180 (PIT optional): BigBrain's CustomLogic and its bot are found by name - Bot Traversal no longer references
        // BigBrain, so it loads and runs in a raid without PIT Fireteam (and without BigBrain)
        private static Func<object,BotOwner>? OwnerOf;
        private static BotOwner? Owner(object? logic){ if(logic==null||OwnerOf==null)return null; try{return OwnerOf(logic);}catch{return null;} }
        private static bool DerivesFrom(Type? type,string baseName)
        {
            for(Type? t=type;t!=null;t=t.BaseType) if(string.Equals(t.FullName,baseName,StringComparison.Ordinal))return true;
            return false;
        }
        private static Func<object,BotOwner>? ResolveOwner(Type type)
        {
            const BindingFlags all=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.FlattenHierarchy;
            for(Type? t=type;t!=null;t=t.BaseType)
            {
                PropertyInfo? p=t.GetProperty("BotOwner",all);
                if(p!=null&&p.PropertyType==typeof(BotOwner)&&p.GetIndexParameters().Length==0&&p.GetGetMethod(true)!=null)return o=>(BotOwner)p.GetValue(o,null);
                FieldInfo? fi=t.GetField("BotOwner",all);
                if(fi!=null&&fi.FieldType==typeof(BotOwner))return o=>(BotOwner)fi.GetValue(o);
            }
            return null;
        }
        internal static void Apply(Harmony harmony)
        {
            var type=global::BotTraversal.CoreV2.Host.TypeLookup.Find("pitTeam.BigBrain.Actions.FollowAction");   // RC173w rule 1: no type scan
            if(type==null)return; // Optional compatibility with the installed PIT assembly.
            // RC171b: the members decide, not the module identity of two reviewed builds (PIT 1.1.2 was refused by
            // identity in RC171 although every member below was unchanged: Follow handoff, RC160 moving-leader chase
            // and the gait hysteresis were all off for PIT's teammates)
            var method=AccessTools.DeclaredMethod(type,"ApplyFollowChaseMovementState",new[]{typeof(bool)});
            var distance=AccessTools.DeclaredMethod(type,"GetEffectiveFollowDistance",Type.EmptyTypes);
            var follow=AccessTools.DeclaredMethod(type,"Follow",new[]{typeof(bool),typeof(float)});
            bool reviewed=PITCompatibilityPolicy.ReviewedFollowBuild(type.Module.ModuleVersionId);
            if(!PITCompatibilityPolicy.FollowGaitContractHolds(string.Equals(type.Assembly.GetName().Name,"pitFireTeam",StringComparison.OrdinalIgnoreCase),
                DerivesFrom(type,"DrakiaXYZ.BigBrain.Brains.CustomLogic"),distance!=null&&distance.ReturnType==typeof(float)&&!distance.IsStatic,
                method!=null&&method.ReturnType==typeof(void),follow!=null&&follow.ReturnType==typeof(void)))
            {
                Logger.LogRuntimeInfo("[RC171b Follow gait] PIT FollowAction contract incomplete (distance getter "+(distance!=null)+", gait "+(method!=null)+
                    ", Follow "+(follow!=null)+"); PIT's own Follow and gait retained.");
                return;
            }
            OwnerOf=ResolveOwner(type);
            if(OwnerOf==null)
            {
                Logger.LogRuntimeInfo("[RC171b Follow gait] PIT FollowAction has no BotOwner member; PIT's own Follow and gait retained.");
                return;
            }
            FollowDistance=distance;
            // RC171b: PIT 1.1.2 keeps its own sprint hysteresis (followSprintRequested, the same +1 / -2 m margins as
            // RC105) and sprints toward its new formation slots; BT's leader-distance override would cancel those
            NativeGaitHysteresis=AccessTools.Field(type,"followSprintRequested")?.FieldType==typeof(bool);
            Logger.LogRuntimeInfo("[RC171b Follow gait] PIT FollowAction contract verified ("+type.Assembly.GetName().Version+(reviewed?", reviewed build":", not a reviewed build: contract only")+
                "); Follow handoff and moving-leader chase active; gait "+(NativeGaitHysteresis?"left to PIT's own hysteresis":"hysteresis by BT")+".");
            harmony.Patch(method,prefix:new HarmonyMethod(AccessTools.Method(typeof(FollowerCapabilityFollowGaitPatch),nameof(Prefix))){priority=Priority.Last});
            harmony.Patch(follow,prefix:new HarmonyMethod(AccessTools.Method(typeof(FollowerCapabilityFollowGaitPatch),nameof(FollowPrefix))){priority=Priority.Last},
                postfix:new HarmonyMethod(AccessTools.Method(typeof(FollowerCapabilityFollowGaitPatch),nameof(FollowPostfix))){priority=Priority.Last},
                finalizer:new HarmonyMethod(AccessTools.Method(typeof(FollowerCapabilityFollowGaitPatch),nameof(FollowFinalizer))){priority=Priority.Last});
        }
        private static void FollowPrefix(object __instance,ref bool __0,ref float __1,out object? __state)
        {
            __state=null;if(__instance==null||FollowDistance==null)return;
            BotOwner? owner=Owner(__instance);if(owner==null)return;
            float distance;try{distance=(float)FollowDistance.Invoke(__instance,null);}catch{return;}
            if(!PITCompatibilityPolicy.FollowDistanceSane(distance))return;   // RC171b: an implausible getter leaves PIT's arguments alone
            // RC172b: the legacy Follow handoff is for the legacy core's followers; Core v2's get the moving-leader chase only
            if(BossPlayers.IsFollower(owner))
                __state=FollowerTraversalTestRuntime.PrepareCapabilityGenericFollowHandoff(owner,distance,ref __0,ref __1);
            // RC160: when the generic handoff did not apply, let PIT chase inside its radius
            // while the leader is moving (only adjusts PIT's own Follow arguments).
            if(__state==null)global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.Apply(__instance,owner,distance,ref __0,ref __1);
        }
        private static void FollowPostfix(object __instance,object? __state,bool __runOriginal)
        {
            BotOwner? owner=Owner(__instance);
            if(owner==null||!BossPlayers.IsFollower(owner))return;   // RC172b
            FollowerTraversalTestRuntime.CompleteCapabilityGenericFollowHandoff(owner,__state,__runOriginal);
            FollowerTraversalTestRuntime.QuiesceCapabilityOriginalFollowIdle(owner);
        }
        private static Exception? FollowFinalizer(object __instance,object? __state,Exception? __exception)
        {
            BotOwner? owner=__exception!=null?Owner(__instance):null;
            if(owner!=null)FollowerTraversalTestRuntime.CompleteCapabilityGenericFollowHandoff(owner,__state,false);
            return __exception;
        }
        private static void Prefix(object __instance,ref bool __0)
        {
            // The verified getter only reads/clamps the existing ConfigEntry<int>.
            if(__instance==null||FollowDistance==null||NativeGaitHysteresis||!FollowDistance.DeclaringType.IsInstanceOfType(__instance))return;
            float distance;
            try { distance=(float)FollowDistance.Invoke(__instance,null); }
            catch { return; }
            if(!PITCompatibilityPolicy.FollowDistanceSane(distance))return;
            BotOwner? owner=Owner(__instance);if(owner==null)return;
            __0=FollowerTraversalTestRuntime.SelectCapabilityOrdinaryFollowGait(owner,__0,distance);
        }
    }
}
