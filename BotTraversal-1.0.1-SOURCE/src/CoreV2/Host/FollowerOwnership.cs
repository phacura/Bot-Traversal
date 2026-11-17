#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>F12 "11 PIT Followers Core" (RC172b): which PIT followers Core v2 drives. Read once per raid.</summary>
    internal enum PitFollowerCore { None, EveryOther, All }

    /// <summary>RC172b ownership rule (pure, offline-tested).</summary>
    internal static class FollowerOwnershipPolicy
    {
        /// <summary>
        /// Core v2 owns the follower registered as number <paramref name="ordinal"/> (0, 1, 2 ... in the order BT first saw
        /// them this raid): none; every other one (the second, fourth ...: the first stays with the legacy core, so a raid
        /// with one follower is a legacy raid); all. Core v2 must be on (F12 07 not Off).
        /// </summary>
        internal static bool V2(PitFollowerCore mode, bool coreV2On, int ordinal)
            => coreV2On && ordinal >= 0 && (mode == PitFollowerCore.All || (mode == PitFollowerCore.EveryOther && ordinal % 2 == 1));

        /// <summary>A follower handed back to the legacy core stays there for the rest of the raid.</summary>
        internal static bool Owned(bool assignedV2, bool handedBack) => assignedV2 && !handedBack;
    }

    /// <summary>
    /// RC172b (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.3): one PIT follower belongs to one core for the whole raid. The
    /// owner is decided when BT first registers the follower (FollowerEnvironment.FindFollowers), with the F12 mode read at
    /// the first registration of the raid: a change applies from the next raid. The legacy core sees a Core v2 follower as
    /// "not a follower" (BossPlayers.IsFollower); both cores see it in BossPlayers.IsPitFollower.
    /// </summary>
    internal static class FollowerOwnership
    {
        private static readonly Dictionary<string, bool> Owners = new Dictionary<string, bool>(StringComparer.Ordinal);
        private static readonly HashSet<string> HandedBack = new HashSet<string>(StringComparer.Ordinal);
        private static bool armed;
        private static PitFollowerCore raidMode;
        private static bool raidCoreOn;
        private static int registered;
        internal static int V2Count, LegacyCount, Conflicts;

        internal static PitFollowerCore Setting =>
            BotTraversalPlugin.PitFollowersCore != null ? BotTraversalPlugin.PitFollowersCore.Value : PitFollowerCore.None;

        /// <summary>This raid's mode (the setting at the first registration).</summary>
        internal static PitFollowerCore RaidMode => armed ? raidMode : Setting;

        /// <summary>Both cores have followers this raid (the entry admission reads the legacy core's crossings).</summary>
        internal static bool Mixed => V2Count > 0 && LegacyCount > 0;

        internal static bool AnyV2 => V2Count > HandedBack.Count;

        internal static void ResetRaid()
        {
            Owners.Clear(); HandedBack.Clear();
            armed = false; registered = 0; V2Count = LegacyCount = Conflicts = 0;
        }

        /// <summary>Every registered follower, every scan: the first sight decides its owner.</summary>
        internal static void Note(BotOwner bot)
        {
            string id = bot?.ProfileId;
            if (string.IsNullOrEmpty(id) || Owners.ContainsKey(id)) return;
            if (!armed)
            {
                armed = true;
                raidMode = Setting;
                raidCoreOn = CoreSelector.Scope != CoreScope.Off;
            }
            int ordinal = registered++;
            bool v2 = FollowerOwnershipPolicy.V2(raidMode, raidCoreOn, ordinal);
            Owners[id] = v2;
            if (v2) V2Count++; else LegacyCount++;
            Runtime.WriteDiagnosticsV2Event("v2.owner", bot, new
            {
                owner = v2 ? "coreV2" : "legacy", mode = raidMode.ToString(), coreV2On = raidCoreOn, ordinal,
                role = bot.Profile?.Info?.Settings?.Role.ToString(),
                note = v2 && raidMode == PitFollowerCore.All ? "RC172c not done: this raid's new demonstrations are not kept for the next raid" : null
            });
        }

        internal static bool IsV2(BotOwner bot)
        {
            string id = bot?.ProfileId;
            return id != null && Owners.Count > 0 && Owners.TryGetValue(id, out bool v2) && FollowerOwnershipPolicy.Owned(v2, HandedBack.Contains(id));
        }

        /// <summary>
        /// Design review 5 risk 4: a Core v2 follower that the legacy core started work on (a route mission or a traversal
        /// probe) goes back to the legacy core for the rest of the raid; its agent finishes a corridor first.
        /// </summary>
        internal static void HandBack(BotOwner bot, string reason, object detail)
        {
            string id = bot?.ProfileId;
            if (!IsV2(bot)) return;
            HandedBack.Add(id);
            Conflicts++;
            global::BotTraversal.CoreV2.Agent.AgentHost.EndFor(bot, "ownerConflict");
            global::BotTraversal.CoreV2.Follow.PitTrailDriver.Drop(bot, "ownerConflict");
            Runtime.WriteDiagnosticsV2Event("v2.owner.conflict", bot, new { reason, detail, action = "handedBackToLegacy", conflicts = Conflicts });
        }
    }
}
