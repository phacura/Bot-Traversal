#nullable disable
using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC191 (retirement item 13 C): the hook on PIT's FollowAction.Follow(bool forceFollow, float forcedDistance) that lets
    /// <see cref="MovingLeaderFollow"/> (RC160, F12 "06 Moving Follow Distance") keep a follower chasing a moving player
    /// inside PIT's own follow radius. Until RC190 it sat in the legacy core's gait patch next to the legacy Follow handoff
    /// (which only ever served the legacy core's followers); the legacy core no longer runs, so the hook is Core v2's own.
    /// PIT's type is found by its full name and accepted by its members (the same contract as the gait detection,
    /// <see cref="PitFollowers.FollowGaitContractHolds"/>), never by a version; without PIT, or with a different contract,
    /// nothing is patched and PIT's Follow stays as it is. Only PIT's own arguments are changed.
    /// </summary>
    internal static class PitFollowHook
    {
        internal const string FollowActionType = "pitTeam.BigBrain.Actions.FollowAction";
        private static MethodInfo followDistance;
        private static Func<object, BotOwner> ownerOf;
        private static bool installed;
        internal static bool Active { get; private set; }
        internal static int Calls, Applied, Errors;

        internal static void Install(Harmony harmony)
        {
            if (installed || harmony == null) return;
            installed = true;
            try
            {
                Type type = TypeLookup.Find(FollowActionType);
                if (type == null) { V2Log.Info("[BT] PIT Follow hook: PIT's FollowAction not found (PIT not installed); not patched"); return; }
                MethodInfo gait = AccessTools.DeclaredMethod(type, "ApplyFollowChaseMovementState", new[] { typeof(bool) });
                MethodInfo distance = AccessTools.DeclaredMethod(type, "GetEffectiveFollowDistance", Type.EmptyTypes);
                MethodInfo follow = AccessTools.DeclaredMethod(type, "Follow", new[] { typeof(bool), typeof(float) });
                if (!PitFollowers.FollowGaitContractHolds(string.Equals(type.Assembly.GetName().Name, "pitFireTeam", StringComparison.OrdinalIgnoreCase),
                        PitFollowers.DerivesFrom(type, "DrakiaXYZ.BigBrain.Brains.CustomLogic"),
                        distance != null && distance.ReturnType == typeof(float) && !distance.IsStatic,
                        gait != null && gait.ReturnType == typeof(void), follow != null && follow.ReturnType == typeof(void)))
                {
                    V2Log.Info("[BT] PIT Follow hook: FollowAction contract incomplete (distance getter " + (distance != null) + ", gait " + (gait != null) +
                               ", Follow " + (follow != null) + "); PIT's own Follow retained");
                    return;
                }
                ownerOf = ResolveOwner(type);
                if (ownerOf == null) { V2Log.Info("[BT] PIT Follow hook: FollowAction has no BotOwner member; PIT's own Follow retained"); return; }
                followDistance = distance;
                harmony.Patch(follow, prefix: new HarmonyMethod(AccessTools.Method(typeof(PitFollowHook), nameof(FollowPrefix))) { priority = Priority.Last });
                Active = true;
                V2Log.Info("[BT] PIT Follow hook (RC191): FollowAction contract verified (" + type.Assembly.GetName().Version + "); moving-leader chase active");
            }
            catch (Exception ex) { V2Log.Warning("[BT] PIT Follow hook not installed: " + ex.Message); }
        }

        // The FollowAction's bot: the first property, then the first field named BotOwner, up the type's bases (by name).
        private static Func<object, BotOwner> ResolveOwner(Type type)
        {
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
            for (Type t = type; t != null; t = t.BaseType)
            {
                PropertyInfo p = t.GetProperty("BotOwner", all);
                if (p != null && p.PropertyType == typeof(BotOwner) && p.GetIndexParameters().Length == 0 && p.GetGetMethod(true) != null)
                    return o => (BotOwner)p.GetValue(o, null);
                FieldInfo f = t.GetField("BotOwner", all);
                if (f != null && f.FieldType == typeof(BotOwner)) return o => (BotOwner)f.GetValue(o);
            }
            return null;
        }

        private static void FollowPrefix(object __instance, ref bool __0, ref float __1)
        {
            if (__instance == null || followDistance == null || ownerOf == null) return;
            try
            {
                Calls++;
                BotOwner owner = ownerOf(__instance);
                if (owner == null) return;
                float distance = (float)followDistance.Invoke(__instance, null);
                if (!PitFollowHookPolicy.DistanceSane(distance)) return;   // an implausible getter leaves PIT's arguments alone
                if (MovingLeaderFollow.Apply(__instance, owner, distance, ref __0, ref __1)) Applied++;
            }
            catch (Exception ex)
            {
                Errors++;
                if (Errors <= 3) V2Log.Warning("[BT] PIT Follow hook: " + ex.Message);
            }
        }
    }

    /// <summary>RC191: the Follow hook's rule (pure; the legacy PITCompatibilityPolicy.FollowDistanceSane, unchanged).</summary>
    internal static class PitFollowHookPolicy
    {
        /// <summary>A follow distance read from PIT is used only when plausible (PIT clamps 8 - 30 m).</summary>
        internal static bool DistanceSane(float metres) => !float.IsNaN(metres) && !float.IsInfinity(metres) && metres >= 1f && metres <= 100f;
    }
}
