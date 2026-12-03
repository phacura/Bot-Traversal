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
    /// RC178 (items 3 and 6): the teleport grace and the PIT command are read from Core v2's own follower record
    /// (PitEnvironment / PitFollowerRecord); the call sites did not change.
    /// </summary>
    internal static class PitFollowers
    {
        internal static Player LocalPlayer => Singleton<GameWorld>.Instance?.MainPlayer;

        /// <summary>
        /// Any PIT follower of the player, whichever core manages it. RC214: only while the player is alive - a follower whose
        /// leader is down is not led, so it is a general bot (<see cref="LeaderPresencePolicy.Led"/>). RC215: only the local player
        /// who plays leads (FikaRolePolicy.FollowerLeader): another player's follower on a Fika host is a general bot here.
        /// </summary>
        internal static bool IsPit(BotOwner bot)
        {
            Player local = LocalPlayer;
            if (local == null || bot == null || bot.IsDead || bot.GetPlayer == null || bot.BotFollower == null ||
                !bot.BotFollower.HaveBoss || bot.BotFollower.BossToFollow == null) return false;
            if (!LeaderPresencePolicy.Led(true, true, LeaderPresence.Alive(local))) return false;   // RC214
            if (!FikaRole.LocalPlays) return false;   // RC215: nobody plays a headless host's MainPlayer - it leads no follower
            try { return PitContractPolicy.MayClaim(EmbedsOwnTraversal(bot), PitContract.EmbeddedHandoffAttached) && bot.BotFollower.BossToFollow.IsMe(local); }   // RC184 (item 13 C)
            catch { return false; }
        }

        /// <summary>
        /// A PIT follower Core v2 does not drive (FollowerOwnership): PIT drives it itself (F12 07 Off) - Core v2 leaves it alone
        /// (no lease, no leak scan). Until RC190 the legacy core managed it; RC192 (the legacy core deleted): renamed from
        /// LegacyManages.
        /// </summary>
        internal static bool PitDrivesItself(BotOwner bot) => IsPit(bot) && !FollowerOwnership.IsV2(bot);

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

        // ---- RC178 (items 3 and 6): the follower record's teleport grace and PIT command ---------------------------------
        // A follower the registry has not registered has no record: no grace, no command (as before).

        /// <summary>The follower is inside its teleport grace.</summary>
        internal static bool TeleportStabilizing(BotOwner bot) => PitEnvironment.Lookup(bot.ProfileId)?.IsTeleportStabilizing == true;

        /// <summary>Starts the follower's teleport grace (PIT hears of the teleport).</summary>
        internal static void BeginTeleportGrace(BotOwner bot, Vector3 spot) => PitEnvironment.Lookup(bot.ProfileId)?.BeginTeleportGrace(spot);

        /// <summary>The follower has a PIT command right now.</summary>
        internal static bool HasCommand(string profileId)
        {
            var follower = PitEnvironment.Lookup(profileId);
            return follower != null && follower.TryPeekActiveCommand(out var command, out _, out _) && command != PitCommand.None;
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

        internal static bool DerivesFrom(Type type, string baseName)   // RC191: also the Follow hook's contract
        {
            for (Type t = type; t != null; t = t.BaseType)
                if (string.Equals(t.FullName, baseName, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
