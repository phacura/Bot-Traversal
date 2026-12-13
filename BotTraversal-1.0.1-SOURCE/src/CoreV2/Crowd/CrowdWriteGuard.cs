#nullable disable
using System;
using System.Linq;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC191 (retirement items 4 and 13 A): the crowd rules on PIT's own movement writes, Core v2's own. Until RC190 they
    /// lived inside the legacy movement writer authority patch, which judged every PIT follower's BotOwner.GoToPoint and
    /// PIT's Follow way (BotPathController.GoToByWay): a Core v2 follower kept only the core-independent crowd rules
    /// (RC173w rule 3, raid 20261121-115454) - no unscoped walk back while it steps aside or rests after a yield
    /// (<see cref="CrowdWritePolicy"/>). The legacy authority no longer runs, so these two guards moved here with the same
    /// targets, the same rule and the same refusal (GoToPoint answers PathInvalid, the way is kept). The stop writers
    /// (BotOwner.StopMove, BotMover.Stop, BotMover.Pause = true) are only observed for the black box's stop attribution
    /// (<see cref="MotionTelemetry.OnGuardedWrite"/>), as before. Targets are found by name and signature, never a version;
    /// a missing target is reported once and left alone. Bot Traversal's own writes are never refused here.
    /// </summary>
    internal static class CrowdWriteGuard
    {
        private static bool installed;
        [ThreadStatic] private static int goToPointDepth;   // inside BotOwner.GoToPoint (it reaches GoToByWay itself)
        private static readonly FieldInfo BotDataOwnerField = AccessTools.Field(typeof(BotData), "_owner");

        internal static int Targets, PitFollowWays, PitFollowWaysRefused, GoToPointRefusals;

        internal static void Install(Harmony harmony)
        {
            if (installed || harmony == null) return;
            installed = true;
            int patched = 0;
            try
            {
                foreach (MethodInfo m in typeof(BotOwner).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                             .Where(m => string.Equals(m.Name, "GoToPoint", StringComparison.Ordinal)))
                {
                    string prefix = m.ReturnType == typeof(void) ? nameof(GoToPointVoid) : m.ReturnType == typeof(NavMeshPathStatus) ? nameof(GoToPointStatus) : null;
                    if (prefix == null) continue;
                    patched += Patch(harmony, m, prefix, nameof(LeaveGoToPoint));
                }
            }
            catch (Exception ex) { V2Log.Warning("[BT] crowd write guard: BotOwner.GoToPoint not inspected: " + ex.Message); }

            MethodInfo way = AccessTools.Method(typeof(BotPathController), "GoToByWay", new[] { typeof(Vector3[]), typeof(float) });
            if (way != null && BotDataOwnerField != null) patched += Patch(harmony, way, nameof(GoToByWay), null);
            else V2Log.Warning("[BT] crowd write guard: BotPathController.GoToByWay guard unavailable (member not found)");

            patched += PatchAll(harmony, typeof(BotOwner), "StopMove", nameof(ObserveOwnerStop));
            patched += PatchAll(harmony, typeof(BotMover), "Stop", nameof(ObserveMoverStop));
            MethodInfo pause = typeof(BotMover).GetProperty("Pause", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetSetMethod(true);
            if (pause != null) patched += Patch(harmony, pause, nameof(ObservePause), null);
            Targets = patched;
            V2Log.Info("[BT] crowd write guard (RC191): " + patched + " targets");
        }

        private static int PatchAll(Harmony harmony, Type type, string name, string prefix)
        {
            int n = 0;
            try
            {
                foreach (MethodInfo m in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                             .Where(m => string.Equals(m.Name, name, StringComparison.Ordinal)))
                    n += Patch(harmony, m, prefix, null);
            }
            catch (Exception ex) { V2Log.Warning("[BT] crowd write guard: " + type.Name + "." + name + " not inspected: " + ex.Message); }
            return n;
        }

        private static int Patch(Harmony harmony, MethodInfo target, string prefix, string finalizer)
        {
            try
            {
                harmony.Patch(target,
                    prefix: new HarmonyMethod(AccessTools.Method(typeof(CrowdWriteGuard), prefix)) { priority = Priority.First },
                    finalizer: finalizer == null ? null : new HarmonyMethod(AccessTools.Method(typeof(CrowdWriteGuard), finalizer)) { priority = Priority.Last });
                return 1;
            }
            catch (Exception ex)
            {
                V2Log.Warning("[BT] crowd write guard: " + target.DeclaringType?.Name + "." + target.Name + " not patched: " + ex.Message);
                return 0;
            }
        }

        /// <summary>
        /// PIT's write to a PIT follower is refused only by the crowd rules: a destination while it yields, or a destination
        /// back toward the player while it rests. Other bots, and Bot Traversal's own writes, are never refused.
        /// </summary>
        internal static bool Admits(BotOwner bot, string writeKind, Vector3? candidate, Vector3[] way = null)
        {
            bool admitted = true;
            try
            {
                if (bot != null && PitFollowers.IsPit(bot))
                {
                    bool destinationWrite = string.Equals(writeKind, "BotOwner.GoToPoint", StringComparison.Ordinal);
                    bool own = global::BotTraversal.CoreV2.TestTools.TestBotMotionGuard.Issuing || MovementWriters.OwnWrite ||
                               global::BotTraversal.CoreV2.Follow.PitTrailDriver.Holds(bot) || global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(bot);   // BT's own routes and crossings
                    bool yielding = YieldController.IsYielding(bot);
                    bool rest = candidate.HasValue && YieldController.RefuseApproachWhileResting(bot, candidate.Value, way);   // RC267: the way walked too
                    // RC265: asked only when nothing else decides (it may start a wait behind a teammate)
                    bool column = destinationWrite && !own && !yielding && !rest && ColumnHold.RefusesWrite(bot, candidate, way);
                    bool refused = CrowdWritePolicy.Refuses(destinationWrite, own, yielding, rest, column);
                    if (refused) { YieldController.CoreV2CrowdRefusals++; admitted = false; }
                }
            }
            catch { admitted = true; }   // fail open: a guard error never stops a bot
            MotionTelemetry.OnGuardedWrite(bot, writeKind, admitted);   // RC159: observation of the stop writers
            return admitted;
        }

        private static Vector3? Destination(object[] args)
        {
            if (args == null) return null;
            foreach (object value in args)
            {
                if (value is Vector3 v) return v;
                if (value is CustomNavigationPoint p) return p.Position;
            }
            return null;
        }

        private static void LeaveGoToPoint() { if (goToPointDepth > 0) goToPointDepth--; }

        private static bool GoToPointStatus(BotOwner __instance, ref NavMeshPathStatus __result, object[] __args)
        {
            goToPointDepth++;
            if (Admits(__instance, "BotOwner.GoToPoint", Destination(__args))) return true;
            GoToPointRefusals++;
            __result = NavMeshPathStatus.PathInvalid;
            return false;
        }

        private static bool GoToPointVoid(BotOwner __instance, object[] __args)
        {
            goToPointDepth++;
            if (Admits(__instance, "BotOwner.GoToPoint", Destination(__args))) return true;
            GoToPointRefusals++;
            return false;
        }

        // PIT's FollowAction commits its own way here, not through BotOwner.GoToPoint: judged exactly as that GoToPoint (its
        // last corner is the destination), only when PIT's follow action is on the stack. Refused, the follower keeps its path.
        private static bool GoToByWay(BotPathController __instance, Vector3[] __0)
        {
            if (__0 == null || __0.Length == 0 || goToPointDepth > 0) return true;
            BotOwner bot;
            try { bot = BotDataOwnerField.GetValue(__instance) as BotOwner; } catch { return true; }
            if (bot == null || !PitFollowers.IsPit(bot)) return true;
            if (!PitContract.IsPitFollowCall(2)) return true;   // 2 frames: IsPitFollowCall and this prefix
            PitFollowWays++;
            if (Admits(bot, "BotOwner.GoToPoint", __0[__0.Length - 1], __0)) return true;   // RC265: the way itself is looked at
            PitFollowWaysRefused++;
            return false;
        }

        private static void ObserveOwnerStop(BotOwner __instance) => MotionTelemetry.OnGuardedWrite(__instance, "BotOwner.StopMove", true);

        private static void ObserveMoverStop(BotMover __instance) => MotionTelemetry.OnGuardedWrite(MovementWriters.ResolveBotOwner(__instance), "BotMover.Stop", true);

        private static void ObservePause(BotMover __instance, bool __0) => MotionTelemetry.OnGuardedWrite(MovementWriters.ResolveBotOwner(__instance), "BotMover.Pause=" + __0, true);
    }
}
