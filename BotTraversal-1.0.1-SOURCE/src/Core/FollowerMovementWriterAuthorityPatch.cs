using EFT;
using HarmonyLib;


using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.Core;

namespace BotTraversal.Core
{
    /// <summary>
    /// CompileFix44 narrowed entry guards for known follower movement writers. The authority coordinator
    /// owns the generation; these hooks only reject a stale writer before it mutates destination,
    /// stop/pause/sprint state, or programmatic teleport position.
    /// </summary>
    internal static class FollowerMovementWriterAuthorityPatch
    {
        private static bool _applied;
        private static readonly FieldInfo BotMoverOwnerField =
            AccessTools.Field(typeof(BotMover), "_owner") ??
            AccessTools.Field(typeof(BotMover), "_botOwner") ??
            AccessTools.Field(typeof(BotMover), "botOwner");
        private static readonly PropertyInfo BotMoverOwnerProperty =
            typeof(BotMover).GetProperty("BotOwner", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ??
            typeof(BotMover).GetProperty("Owner", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        internal static void Apply(Harmony harmony)
        {
            if (_applied || harmony == null)
            {
                return;
            }
            _applied = true;

            FollowerControlPhasePatch.Apply(harmony);
            FollowerCapabilityAdjacentLandingPatch.Apply(harmony);
            FollowerCapabilityFrontierPatch.Apply(harmony);
            FollowerCapabilityNativeConsumerPatch.Apply(harmony);
            FollowerCapabilityFollowGaitPatch.Apply(harmony);
            int patched = 0;
            patched += PatchBotOwnerGoToPointOverloads(harmony);
            patched += PatchAll(harmony, typeof(BotOwner), "StopMove", nameof(PatchBotOwnerStopMove));
            patched += PatchAll(harmony, typeof(BotOwner), "SetTargetMoveSpeed", nameof(PatchBotOwnerIngressSpeed));
            patched += PatchAll(harmony, typeof(BotOwner), "Sprint", nameof(PatchBotOwnerSprint));

            patched += PatchAll(harmony, typeof(BotMover), "GoToPointNoWay", nameof(PatchBotMoverDestination));
            patched += PatchAll(harmony, typeof(BotMover), "SetPointOnWay", nameof(PatchBotMoverDestination));
            patched += PatchAll(harmony, typeof(BotGoToPointData), "SetPoint", nameof(PatchPointDataDestination));
            patched += PatchAll(harmony, typeof(BotGoToPointData), "UpdateToGo", nameof(PatchPointDataDestination));
            patched += PatchAll(harmony, typeof(BotSteering), "LookToDirection", nameof(PatchBotSteeringIntent));
            patched += PatchAll(harmony, typeof(BotSteering), "LookToPoint", nameof(PatchBotSteeringIntent));
            patched += PatchAll(harmony, typeof(BotSteering), "LookToMovingDirection", nameof(PatchBotSteeringIntent));
            patched += PatchAll(harmony, typeof(BotMover), "Stop", nameof(PatchBotMoverStop));
            patched += PatchAll(harmony, typeof(BotMover), "Sprint", nameof(PatchBotMoverSprint));
            patched += PatchAll(harmony, typeof(BotMover), "Teleport", nameof(PatchBotMoverTeleport));
            patched += PatchAll(harmony, typeof(BotMover), "SetPose", nameof(PatchBotMoverSoftMovement));
            patched += PatchAll(harmony, typeof(BotMover), "SetTargetPose", nameof(PatchBotMoverSoftMovement));
            patched += PatchAll(harmony, typeof(BotMover), "SetTargetMoveSpeed", nameof(PatchBotMoverIngressSpeed));

            MethodInfo pauseSetter = typeof(BotMover).GetProperty(
                "Pause", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetSetMethod(true);
            if (pauseSetter != null)
            {
                patched += PatchOne(harmony, pauseSetter, nameof(PatchBotMoverPause));
            }

            patched += PatchPathControllerGoToByWay(harmony);   // RC171b: PIT 1.1.2 Follow writes its path here directly
            patched += PatchAll(harmony, typeof(Player), "Teleport", nameof(PatchPlayerTeleport));
            patched += PatchAll(harmony, typeof(Player), "EnableSprint", nameof(PatchPlayerEnableSprint));

            Logger.LogRuntimeInfo($"[MovementWriterAuthority V2-RC114-FailureOnly] Central control backend, shared probe-frame orchestration and shared current-step Climb ingress and input ownership loaded; guardedTargets={patched}; EFT/SAIN unscoped compatibility remains audited.");
        }

        private static int PatchBotOwnerGoToPointOverloads(Harmony harmony)
        {
            int count = 0;
            try
            {
                foreach (MethodInfo method in typeof(BotOwner).GetMethods(
                             BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                         .Where(method => string.Equals(method.Name, "GoToPoint", StringComparison.Ordinal)))
                {
                    if (method.ReturnType == typeof(void))
                    {
                        count += PatchOne(harmony, method, nameof(PatchBotOwnerGoToPointVoid));
                    }
                    else if (method.ReturnType == typeof(NavMeshPathStatus))
                    {
                        count += PatchOne(harmony, method, nameof(PatchBotOwnerGoToPointStatus));
                    }
                    else
                    {
                        Logger.LogRuntimeInfo(
                            $"[MovementWriterAuthority] Skip unsupported GoToPoint return type {method.ReturnType?.FullName ?? "<null>"}.");
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"[MovementWriterAuthority] Could not inspect EFT.BotOwner.GoToPoint: {ex.Message}");
            }
            return count;
        }

        private static int PatchAll(Harmony harmony, Type type, string methodName, string prefixName)
        {
            int count = 0;
            try
            {
                IEnumerable<MethodInfo> methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(method => string.Equals(method.Name, methodName, StringComparison.Ordinal));
                foreach (MethodInfo method in methods)
                {
                    count += PatchOne(harmony, method, prefixName);
                }
            }
            catch (Exception ex)
            {
                Logger.LogError($"[MovementWriterAuthority] Could not inspect {type.FullName}.{methodName}: {ex.Message}");
            }
            return count;
        }

        private static int PatchOne(Harmony harmony, MethodInfo target, string prefixName)
        {
            if (target == null)
            {
                return 0;
            }

            try
            {
                MethodInfo prefix = AccessTools.Method(typeof(FollowerMovementWriterAuthorityPatch), prefixName);
                if (prefix == null)
                {
                    return 0;
                }
                var postfix=prefixName==nameof(PatchBotOwnerGoToPointStatus)
                    ?new HarmonyMethod(AccessTools.Method(typeof(FollowerMovementWriterAuthorityPatch),nameof(ObserveNativeFollowPathResult))){priority=Priority.Last}:null;
                // RC171b: BotOwner.GoToPoint reaches BotPathController.GoToByWay itself (Mover.GoToPoint -> PathFinder.GoToPosition);
                // the depth tells the GoToByWay guard that this way was already judged as a GoToPoint
                bool goToPoint=prefixName==nameof(PatchBotOwnerGoToPointStatus)||prefixName==nameof(PatchBotOwnerGoToPointVoid);
                var finalizer=goToPoint?new HarmonyMethod(AccessTools.Method(typeof(FollowerMovementWriterAuthorityPatch),nameof(LeaveGoToPoint))){priority=Priority.Last}:null;
                harmony.Patch(target, prefix: new HarmonyMethod(prefix) { priority = Priority.First },postfix:postfix,finalizer:finalizer);
                return 1;
            }
            catch (Exception ex)
            {
                // A single SPT signature mismatch must not disable the whole authority layer.
                Logger.LogError($"[MovementWriterAuthority] Failed patch {target.DeclaringType?.FullName}.{target.Name}: {ex.Message}");
                return 0;
            }
        }

        private static Vector3? ReadCapabilityDestination(object[] arguments)
        {
            if(arguments==null)return null;
            foreach(var value in arguments)
            {
                if(value is Vector3 vector)return vector;
                if(value is CustomNavigationPoint point)return point.Position;
            }
            return null;
        }
        // RC171b: BotOwner.GoToPoint frames on this thread (entered in its first prefix, left in its finalizer)
        [ThreadStatic] private static int goToPointDepth;
        private static void LeaveGoToPoint() { if (goToPointDepth > 0) goToPointDepth--; }
        private static bool PatchBotOwnerGoToPointStatus(BotOwner __instance, ref NavMeshPathStatus __result,object[] __args,out long __state)
        {
            goToPointDepth++;   // RC171b
            __state=0;
            var target=ReadCapabilityDestination(__args);
            if (Allow(__instance, "BotOwner.GoToPoint",target))
            {
                __state=FollowerTraversalTestRuntime.PrepareCapabilityOriginalFollowPath(__instance,target);
                return true;
            }
            __result = NavMeshPathStatus.PathInvalid;
            return false;
        }
        private static void ObserveNativeFollowPathResult(BotOwner __instance,NavMeshPathStatus __result,object[] __args,long __state,bool __runOriginal)
        {
            if(__runOriginal&&__state>0)
                FollowerTraversalTestRuntime.CompleteCapabilityOriginalFollowPath(__instance,ReadCapabilityDestination(__args),__result,__state);
        }

        // RC171b: PIT 1.1.2 FollowAction.SetFollowPath (route continuation and its new formation slots) prepares the
        // path itself and commits it with BotPathController.GoToByWay, not BotOwner.GoToPoint. That bypassed every
        // BotOwner.GoToPoint rule for PIT's Follow: the BT route lease (CF12), the collision-yield and rest refusals
        // (RC165e / RC166f) and the original-Follow epoch receipt. A PIT FollowAction way to a follower is now judged
        // exactly as that GoToPoint (its last corner is the destination). Other callers (BT, EFT, other mods) keep
        // their own guards; refused, the follower keeps the path it has (PreStartWay only stood the body up).
        private static readonly FieldInfo BotDataOwnerField = AccessTools.Field(typeof(BotData), "_owner");
        internal static int PitFollowWays, PitFollowWaysRefused;
        private static int PatchPathControllerGoToByWay(Harmony harmony)
        {
            MethodInfo target = AccessTools.Method(typeof(BotPathController), "GoToByWay", new[] { typeof(Vector3[]), typeof(float) });
            if (target == null || BotDataOwnerField == null)
            {
                Logger.LogRuntimeInfo("[MovementWriterAuthority] BotPathController.GoToByWay guard unavailable (EFT signature changed).");
                return 0;
            }
            try
            {
                harmony.Patch(target,
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(FollowerMovementWriterAuthorityPatch), nameof(PatchBotPathControllerGoToByWay))) { priority = Priority.First },
                    postfix: new HarmonyMethod(AccessTools.Method(typeof(FollowerMovementWriterAuthorityPatch), nameof(ObservePitFollowWayResult))) { priority = Priority.Last });
                return 1;
            }
            catch (Exception ex)
            {
                Logger.LogError($"[MovementWriterAuthority] Failed patch BotPathController.GoToByWay: {ex.Message}");
                return 0;
            }
        }
        private static bool PatchBotPathControllerGoToByWay(BotPathController __instance, Vector3[] __0, out long __state)
        {
            __state = 0;
            if (__0 == null || __0.Length == 0) return true;
            if (goToPointDepth > 0) return true;   // inside a BotOwner.GoToPoint: already judged (and prepared) there
            BotOwner bot;
            try { bot = BotDataOwnerField.GetValue(__instance) as BotOwner; } catch { return true; }
            if (bot == null || !BossPlayers.IsPitFollower(bot)) return true;   // RC173w rule 3: Core v2 followers too (crowd rules only)
            if (!global::BotTraversal.LegacyOriginalPITFollowBridge.IsOriginalPITFollowCall()) return true;
            PitFollowWays++;
            Vector3 target = __0[__0.Length - 1];
            if (!BossPlayers.IsFollower(bot))
            {
                if (Allow(bot, "BotOwner.GoToPoint", target)) return true;   // RC173w: judged by the crowd rules, no legacy follow path
                PitFollowWaysRefused++;
                return false;
            }
            if (Allow(bot, "BotOwner.GoToPoint", target))
            {
                __state = FollowerTraversalTestRuntime.PrepareCapabilityOriginalFollowPath(bot, target);
                return true;
            }
            PitFollowWaysRefused++;
            return false;
        }
        private static void ObservePitFollowWayResult(BotPathController __instance, Vector3[] __0, long __state, bool __runOriginal)
        {
            if (!__runOriginal || __state <= 0 || __0 == null || __0.Length == 0) return;
            BotOwner bot;
            try { bot = BotDataOwnerField.GetValue(__instance) as BotOwner; } catch { return; }
            if (bot != null) FollowerTraversalTestRuntime.CompleteCapabilityOriginalFollowPath(bot, __0[__0.Length - 1], NavMeshPathStatus.PathComplete, __state);
        }

        private static bool PatchBotOwnerGoToPointVoid(BotOwner __instance,object[] __args)
        {
            goToPointDepth++;   // RC171b
            return Allow(__instance, "BotOwner.GoToPoint",ReadCapabilityDestination(__args));
        }

        private static bool PatchBotOwnerStopMove(BotOwner __instance)
        {
            return Allow(__instance, "BotOwner.StopMove");
        }

        private static bool PatchBotOwnerIngressSpeed(BotOwner __instance,ref float __0)
        {__0=FollowerTraversalTestRuntime.LimitCapabilityIngressSpeed(__instance,__0);return Allow(__instance,"BotOwner.SoftMovement");}
        private static bool PatchBotMoverIngressSpeed(BotMover __instance,ref float __0)
        {var bot=ResolveBotOwner(__instance);__0=FollowerTraversalTestRuntime.LimitCapabilityIngressSpeed(bot,__0);return Allow(bot,"BotMover.SoftMovement");}
        private static bool PatchBotOwnerSoftMovement(BotOwner __instance)
        {
            return Allow(__instance, "BotOwner.SoftMovement");
        }

        private static bool PatchBotOwnerSprint(BotOwner __instance, bool __0)
        {
            if (__instance == null || !BossPlayers.IsFollower(__instance))
            {
                return true;
            }

            // The same return/retry policy applies to native/PIT callbacks too.
            // Deny re-arm, but a disable still requires the existing authority check.
            if (FollowerTraversalTestRuntime.IsCapabilityRetryWalking(__instance))
                return !__0 && Allow(__instance, "BotOwner.Sprint");

            // Climb-specific deny is scoped to the current, existing Follow-owned
            // pre-Native RouteStep. Combat, medical, expired and other kinds fail open.
            if (__0 && FollowerTraversalTestRuntime.IsV2ClimbEntryWalkPoseOwned(__instance))
            {
                FollowerTraversalTestRuntime.ReportV2RC67ClimbSprintRearmRejected(
                    __instance, "BotOwner.Sprint");
                return false;
            }

            if (!__0 && FollowerMovementWriterAuthority.ShouldHardBlockSprintDisable(__instance, out string leaseReason))
            {
                FollowerTraversalTestRuntime.ReportPostTraversalSprintWriter(
                    __instance,
                    false,
                    __instance.Mover?.Sprinting == true,
                    __instance.GetPlayer?.MovementContext?.IsSprintEnabled == true,
                    "BotOwner.Sprint",
                    "hardGate:" + leaseReason);
                return false;
            }

            return Allow(__instance, "BotOwner.Sprint");
        }

        private static bool PatchBotMoverStop(BotMover __instance)
        {
            return Allow(ResolveBotOwner(__instance), "BotMover.Stop");
        }

        private static bool PatchBotMoverTeleport(BotMover __instance, object[] __args)
        {
            BotOwner owner = ResolveBotOwner(__instance);
            bool accepted = Allow(owner, "BotMover.Teleport");
            // CF11: a rejected native BotMover.Teleport immediately preceded an
            // 8m body-epoch discontinuity in the bridge-side WT trace. Capture
            // the rejected callsite/target ONLY when rejected and rate limited;
            // never guess it caused the relocation and never whitelist it blind.
            if (!accepted && owner != null)
            {
                FollowerTraversalTestRuntime.ReportCF11RejectedNativeTeleport(owner, __args);
            }
            return accepted;
        }

        private static bool PatchBotMoverSoftMovement(BotMover __instance)
        {
            return Allow(ResolveBotOwner(__instance), "BotMover.SoftMovement");
        }

        private static bool PatchBotMoverPause(BotMover __instance, bool __0)
        {
            return Allow(ResolveBotOwner(__instance), "BotMover.Pause=" + __0);
        }

        private static bool PatchBotMoverSprint(BotMover __instance, bool __0)
        {
            BotOwner bot = ResolveBotOwner(__instance);
            if (bot == null || !BossPlayers.IsFollower(bot))
            {
                return true;
            }

            // The same return/retry policy applies to native/PIT callbacks too.
            // Deny re-arm, but a disable still requires the existing authority check.
            if (FollowerTraversalTestRuntime.IsCapabilityRetryWalking(bot))
                return !__0 && Allow(bot, "BotMover.Sprint");

            if (__0 && FollowerTraversalTestRuntime.IsV2ClimbEntryWalkPoseOwned(bot))
            {
                FollowerTraversalTestRuntime.ReportV2RC67ClimbSprintRearmRejected(
                    bot, "BotMover.Sprint");
                return false;
            }

            if (!__0 && FollowerMovementWriterAuthority.ShouldHardBlockSprintDisable(bot, out string leaseReason))
            {
                bool playerSprintEnabled = bot.GetPlayer?.MovementContext?.IsSprintEnabled == true;
                FollowerTraversalTestRuntime.ReportPostTraversalSprintWriter(
                    bot,
                    false,
                    __instance.Sprinting,
                    playerSprintEnabled,
                    "BotMover.Sprint",
                    "hardGate:" + leaseReason);
                using (FollowerMovementWriterAuthority.EnterInternalBypass(bot))
                {
                    __instance.SetBotMoverSprinting("R1-3A6799909F06",@bot,true);
                    if (bot.GetPlayer != null && !playerSprintEnabled)
                    {
                        bot.GetPlayer.PlayerEnableSprint("R1-D7DB705E692B",@bot,true);
                    }
                }
                return false;
            }

            return Allow(bot, "BotMover.Sprint");
        }

        private static bool PatchPlayerTeleport(Player __instance)
        {
            BotOwner bot = __instance?.AIData?.BotOwner;
            return Allow(bot, "Player.Teleport");
        }

        private static bool PatchPlayerEnableSprint(Player __instance, bool __0)
        {
            BotOwner bot = __instance?.AIData?.BotOwner;
            if (bot == null || !BossPlayers.IsFollower(bot))
            {
                return true;
            }

            // The same return/retry policy applies to native/PIT callbacks too.
            // Deny re-arm, but a disable still requires the existing authority check.
            if (FollowerTraversalTestRuntime.IsCapabilityRetryWalking(bot))
                return !__0 && Allow(bot, "Player.EnableSprint");

            if (__0 && FollowerTraversalTestRuntime.IsV2ClimbEntryWalkPoseOwned(bot))
            {
                FollowerTraversalTestRuntime.ReportV2RC67ClimbSprintRearmRejected(
                    bot, "Player.EnableSprint");
                return false;
            }

            if (!__0 && FollowerMovementWriterAuthority.ShouldHardBlockSprintDisable(bot, out string leaseReason))
            {
                FollowerTraversalTestRuntime.ReportPostTraversalSprintWriter(
                    bot,
                    false,
                    bot.Mover?.Sprinting == true,
                    __instance.MovementContext?.IsSprintEnabled == true,
                    "Player.EnableSprint",
                    "hardGate:" + leaseReason);
                return false;
            }

            return Allow(bot, "Player.EnableSprint");
        }

        private static bool PatchBotSteeringIntent(BotSteering __instance,MethodBase __originalMethod)
        {
            foreach(var bot in FollowerEnvironment.RegisteredFollowers)
                if(bot!=null&&ReferenceEquals(bot.Steering,__instance))
                    return !global::BotTraversal.LegacyOriginalPITFollowBridge.TryRejectOriginalPITFollowWrite(bot,"BotSteering."+__originalMethod.Name);
            return true;
        }
        private static bool PatchBotMoverDestination(BotMover __instance, MethodBase __originalMethod,object[] __args)
            => !global::BotTraversal.LegacyOriginalPITFollowBridge.TryRejectOriginalPITFollowWrite(ResolveBotOwner(__instance),"BotMover."+__originalMethod.Name,ReadCapabilityDestination(__args));
        private static bool PatchPointDataDestination(BotGoToPointData __instance,object[] __args)
        {
            foreach(var bot in FollowerEnvironment.RegisteredFollowers)
                if(bot!=null&&ReferenceEquals(bot.GoToSomePointData,__instance))
                    return !global::BotTraversal.LegacyOriginalPITFollowBridge.TryRejectOriginalPITFollowWrite(bot,"BotGoToPointData.Destination",ReadCapabilityDestination(__args));
            return true;
        }

        internal static BotOwner ResolveBotOwner(BotMover mover)
        {
            if (mover == null)
            {
                return null;
            }

            try
            {
                if (BotMoverOwnerField?.GetValue(mover) is BotOwner fieldOwner)
                {
                    return fieldOwner;
                }
                if (BotMoverOwnerProperty?.GetValue(mover, null) is BotOwner propertyOwner)
                {
                    return propertyOwner;
                }
            }
            catch
            {
            }

            return null;
        }

        private static bool Allow(BotOwner bot, string writeKind,Vector3? candidate=null)
        {
            bool admitted = AllowCore(bot, writeKind, candidate);
            // RC159: observation only; records stop/pause writers (BT, PIT, EFT, SAIN) with a call stack.
            global::BotTraversal.CoreV2.Diagnostics.MotionTelemetry.OnGuardedWrite(bot, writeKind, admitted);
            return admitted;
        }

        private static bool AllowCore(BotOwner bot, string writeKind,Vector3? candidate)
        {
            if (bot == null || !BossPlayers.IsFollower(bot))
            {
                // RC173w rule 3 (raid 20261121-115454: Knight circled 8 times in 60 s, stepping out of the standing player's way
                // and walked straight back by PIT's follow; no refusal since RC172b2 - a Core v2 follower is not "IsFollower"): a
                // Core v2 PIT follower keeps the core-independent crowd rules - no unscoped walk back while it yields or rests -
                // and nothing of the legacy authority. Bot Traversal's own Core v2 writes are never refused here.
                if (bot == null || !BossPlayers.IsPitFollower(bot)) return true;
                bool refused = global::BotTraversal.CoreV2.Crowd.CrowdWritePolicy.Refuses(
                    string.Equals(writeKind, "BotOwner.GoToPoint", StringComparison.Ordinal),
                    global::BotTraversal.CoreV2.TestTools.TestBotMotionGuard.Issuing || FollowerMovementWriterAuthority.HasExplicitControlScope ||
                    global::BotTraversal.CoreV2.Follow.PitTrailDriver.Holds(bot) || global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(bot),   // BT's own routes and crossings
                    global::BotTraversal.CoreV2.Crowd.YieldController.IsYielding(bot),
                    candidate.HasValue && global::BotTraversal.CoreV2.Crowd.YieldController.RefuseApproachWhileResting(bot, candidate.Value));
                if (refused) global::BotTraversal.CoreV2.Crowd.YieldController.CoreV2CrowdRefusals++;
                return !refused;
            }

            if (global::BotTraversal.LegacyPITCompatibility.PermitOriginalManualRegroup(bot, writeKind))
                return true;
            // RC165e: while a follower steps out of the player's way, an unscoped PIT/EFT destination write
            // would send it straight back through the player. Scoped BT writers (traversal, recovery) are
            // unaffected; the yield itself ends as soon as the follower becomes busy.
            if (string.Equals(writeKind, "BotOwner.GoToPoint", StringComparison.Ordinal) &&
                !FollowerMovementWriterAuthority.HasExplicitControlScope &&
                global::BotTraversal.CoreV2.Crowd.YieldController.IsYielding(bot))
                return false;
            // RC166f: after a yield the follower rests; PIT's formation target (1-2 m from the player) would
            // pull it straight back into the player or a teammate.
            if (string.Equals(writeKind, "BotOwner.GoToPoint", StringComparison.Ordinal) &&
                !FollowerMovementWriterAuthority.HasExplicitControlScope && candidate.HasValue &&
                global::BotTraversal.CoreV2.Crowd.YieldController.RefuseApproachWhileResting(bot, candidate.Value))
                return false;
            // CF12: Before BT reaches the physical probe, the owner's domain may
            // still be Follow. The old fail-open rule otherwise lets beta PIT's
            // FollowAction silently replace an already accepted BT route. Gate
            // only that original action and only for a live, progressing BT lease.
            if (global::BotTraversal.LegacyOriginalPITFollowBridge.TryRejectOriginalPITFollowWrite(bot, writeKind,candidate))
                return false;
            return FollowerMovementWriterAuthority.CanWrite(bot, writeKind, out _);
        }
    }
}
