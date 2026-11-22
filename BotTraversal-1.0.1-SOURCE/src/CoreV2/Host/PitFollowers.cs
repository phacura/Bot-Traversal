#nullable disable
using System;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC177 (retirement plan, items 2 and 9): the PIT followers of the player, Core v2's own copy of the legacy core's
    /// follower check (FollowerEnvironment.Owns behind BossPlayers.IsPitFollower / IsFollower), the traversal master
    /// switch, and the fact whether the installed PIT keeps its own follow gait hysteresis. The legacy core keeps its
    /// own copy until it is retired; the QA checks that the two stay the same.
    /// The teleport grace and the PIT command still live in the legacy follower record (items 3 and 6, RC178). Core v2
    /// reaches them only here, so RC178 changes these bodies and no call site.
    /// </summary>
    internal static class PitFollowers
    {
        internal static Player LocalPlayer => Singleton<GameWorld>.Instance?.MainPlayer;

        /// <summary>Any PIT follower of the player, whichever core manages it.</summary>
        internal static bool IsPit(BotOwner bot)
        {
            Player local = LocalPlayer;
            if (local == null || bot == null || bot.IsDead || bot.GetPlayer == null || bot.BotFollower == null ||
                !bot.BotFollower.HaveBoss || bot.BotFollower.BossToFollow == null) return false;
            try { return (!EmbedsOwnTraversal(bot) || LegacyPITCompatibility.Attached) && bot.BotFollower.BossToFollow.IsMe(local); }
            catch { return false; }
        }

        /// <summary>A PIT follower the legacy core manages; Core v2's own PIT followers are not (FollowerOwnership).</summary>
        internal static bool LegacyManages(BotOwner bot) => IsPit(bot) && !FollowerOwnership.IsV2(bot);

        // A PIT build that embeds its own full traversal runtime: its followers are never claimed (that would be a second
        // movement writer) unless its handoff is attached. Told by the assembly's and the type's names, never a version.
        private static bool EmbedsOwnTraversal(BotOwner bot)
        {
            try
            {
                object boss = bot?.BotFollower?.BossToFollow;
                if (boss == null) return false;
                var assembly = boss.GetType().Assembly;
                if (!string.Equals(assembly.GetName().Name, "pitFireTeam", StringComparison.OrdinalIgnoreCase)) return false;
                return assembly.GetType("pitTeam.Modules.FollowerTraversalTestRuntime", false) != null;
            }
            catch { return false; }
        }

        /// <summary>F12 "01" traversal master switch.</summary>
        internal static bool TraversalEnabled => BotTraversalPlugin.TraversalEnabled?.Value == true;

        // ---- RC178 (items 3 and 6): the legacy follower record's teleport grace and PIT command -------------------------
        // A follower the legacy roster has not registered has no record: no grace, no command (as before).

        /// <summary>The follower is inside its teleport grace.</summary>
        internal static bool TeleportStabilizing(BotOwner bot) => Core.BossPlayers.GetFollowerByProfileId(bot.ProfileId)?.IsTeleportStabilizing == true;

        /// <summary>Starts the follower's teleport grace (PIT hears of the teleport).</summary>
        internal static void BeginTeleportGrace(BotOwner bot, Vector3 spot) => Core.BossPlayers.GetFollowerByProfileId(bot.ProfileId)?.BeginTeleportGrace(spot);

        /// <summary>The follower has a PIT command right now.</summary>
        internal static bool HasCommand(string profileId)
        {
            var follower = Core.BossPlayers.GetFollowerByProfileId(profileId);
            return follower != null && follower.TryPeekActiveCommand(out var command, out _, out _) && command != Core.FollowerCommandType.None;
        }

        // ---- the installed PIT's own follow gait (diagnostics) ----------------------------------------------------------
        private static int nativeGait = -1;

        /// <summary>
        /// The installed PIT's follow action meets the follow gait contract (the members decide, by name, no version) and
        /// keeps its own sprint hysteresis (a bool field followSprintRequested): BT then leaves the gait to PIT. Read once.
        /// </summary>
        internal static bool NativeGaitHysteresis
        {
            get
            {
                if (nativeGait < 0) nativeGait = DetectNativeGait() ? 1 : 0;
                return nativeGait == 1;
            }
        }

        private static bool DetectNativeGait()
        {
            try
            {
                Type type = TypeLookup.Find("pitTeam.BigBrain.Actions.FollowAction");
                if (type == null) return false;
                var gait = AccessTools.DeclaredMethod(type, "ApplyFollowChaseMovementState", new[] { typeof(bool) });
                var distance = AccessTools.DeclaredMethod(type, "GetEffectiveFollowDistance", Type.EmptyTypes);
                var follow = AccessTools.DeclaredMethod(type, "Follow", new[] { typeof(bool), typeof(float) });
                return FollowGaitContractHolds(string.Equals(type.Assembly.GetName().Name, "pitFireTeam", StringComparison.OrdinalIgnoreCase),
                           DerivesFrom(type, "DrakiaXYZ.BigBrain.Brains.CustomLogic"), distance != null && distance.ReturnType == typeof(float) && !distance.IsStatic,
                           gait != null && gait.ReturnType == typeof(void), follow != null && follow.ReturnType == typeof(void)) &&
                       AccessTools.Field(type, "followSprintRequested")?.FieldType == typeof(bool);
            }
            catch { return false; }
        }

        /// <summary>The follow gait contract (pure): PIT's assembly, a custom logic, a float distance getter, the gait and Follow signatures.</summary>
        internal static bool FollowGaitContractHolds(bool pitAssembly, bool customLogic, bool distanceGetterFloat, bool gaitSignature, bool followSignature)
            => pitAssembly && customLogic && distanceGetterFloat && gaitSignature && followSignature;

        private static bool DerivesFrom(Type type, string baseName)
        {
            for (Type t = type; t != null; t = t.BaseType)
                if (string.Equals(t.FullName, baseName, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
