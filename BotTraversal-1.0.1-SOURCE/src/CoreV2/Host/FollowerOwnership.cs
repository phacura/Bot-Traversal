#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>F12 "11 PIT Followers Core" (RC172b): which PIT followers Core v2 drives. Read once per raid.</summary>
    internal enum PitFollowerCore { None, EveryOther, All }

    /// <summary>
    /// RC176 (roadmap: Core v2 the default; acceptance matrix 20261122: the last three Interchange raids with every PIT
    /// follower on Core v2 met every target of the handoff document 1.2, the last full bigmap raids RC174b / RC174c too):
    /// a new install drives its PIT followers with Core v2. The legacy core stays one setting away (None) until the
    /// retirement plan's own RC removes it (docs/CoreV2-LegacyRetirement_zh-TW.md). A value already saved in the
    /// configuration file is kept as it is: BepInEx applies a default only to a setting it has not stored. Pure.
    /// </summary>
    internal static class PitFollowerCoreDefaults
    {
        internal const PitFollowerCore Default = PitFollowerCore.All;
        internal const PitFollowerCore Legacy = PitFollowerCore.None;   // the way back

        /// <summary>
        /// RC191 (retirement plan section 4): the legacy core no longer runs and F12 "11" is gone; the raid's options say "only"
        /// (Core v2 is the only core). A PIT follower Core v2 does not drive (F12 07 = Off) is left to PIT itself.
        /// </summary>
        internal const string Only = "only";

        /// <summary>"default", "legacy" (every follower on the legacy core) or "custom" - written with the raid's options until RC190.</summary>
        internal static string Describe(PitFollowerCore value)
            => value == Default ? "default" : value == Legacy ? "legacy" : "custom";
    }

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

        /// <summary>
        /// RC172b2: an F12 change during the raid moves a follower to its new core only when nothing is in flight - to Core v2
        /// with no legacy work (a route mission, a traversal probe), back to the legacy core with no agent work and no BT route.
        /// </summary>
        internal static bool MaySwitch(bool toV2, bool legacyWork, bool agentBusy, bool btRoute)
            => toV2 ? !legacyWork : !agentBusy && !btRoute;
    }

    /// <summary>
    /// RC172b (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.3): one PIT follower belongs to one core. The owner is decided when
    /// BT first registers the follower (FollowerEnvironment.FindFollowers). The legacy core sees a Core v2 follower as
    /// "not a follower" (BossPlayers.IsFollower); both cores see it in BossPlayers.IsPitFollower.
    /// RC172b2 (raid 20261117-150620): an F12 change applies during the raid (<see cref="Tick"/>, one follower at a time when
    /// it is safe); a follower handed back after a conflict stays with the legacy core. The owner events of followers seen
    /// before the raid's log opened were lost (no v2.owner in either raid): they wait for the log now.
    /// </summary>
    internal static class FollowerOwnership
    {
        private static readonly Dictionary<string, bool> Owners = new Dictionary<string, bool>(StringComparer.Ordinal);
        private static readonly HashSet<string> HandedBack = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> Ordinals = new Dictionary<string, int>(StringComparer.Ordinal);       // RC172b2
        private static readonly Dictionary<string, BotOwner> Bots = new Dictionary<string, BotOwner>(StringComparer.Ordinal);   // RC172b2
        private static readonly List<KeyValuePair<BotOwner, object>> Unwritten = new List<KeyValuePair<BotOwner, object>>();  // RC172b2
        private static readonly List<string> Ids = new List<string>();
        private static float nextLiveCheckAt;
        internal static int Switches, SwitchesWaiting;
        private static bool armed;
        private static PitFollowerCore raidMode;
        private static bool raidCoreOn;
        private static int registered;
        internal static int V2Count, LegacyCount, Conflicts;

        // RC191: F12 "11" removed with the legacy core - every PIT follower is Core v2's while Core v2 is on (07 not Off)
        internal static PitFollowerCore Setting => PitFollowerCoreDefaults.Default;   // RC176: was None

        /// <summary>This raid's mode (the setting at the first registration; RC172b2: or the last change applied in the raid).</summary>
        internal static PitFollowerCore RaidMode => armed ? raidMode : Setting;

        /// <summary>Both cores have followers this raid (the entry admission reads the legacy core's crossings).</summary>
        internal static bool Mixed => V2Count > 0 && LegacyCount > 0;

        internal static bool AnyV2 => V2Count > HandedBack.Count;

        internal static void ResetRaid()
        {
            Owners.Clear(); HandedBack.Clear(); Ordinals.Clear(); Bots.Clear(); Unwritten.Clear();
            armed = false; registered = 0; V2Count = LegacyCount = Conflicts = 0;
            Switches = SwitchesWaiting = 0; nextLiveCheckAt = 0f;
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
            Ordinals[id] = ordinal; Bots[id] = bot;   // RC172b2
            if (v2) V2Count++; else LegacyCount++;
            Emit(bot, new
            {
                owner = v2 ? "coreV2" : "legacy", mode = raidMode.ToString(), coreV2On = raidCoreOn, ordinal,
                role = bot.Profile?.Info?.Settings?.Role.ToString(), reason = "registered", seenAt = Math.Round(Time.time, 1),
                note = v2 && raidMode == PitFollowerCore.All ? "RC172c (RC172c2: a record without a key is kept by its place): this raid's new demonstrations are kept once Core v2 crosses them (Data/CoreV2/{map}.candidates.json)" : null
            });
        }

        /// <summary>RC172b2: an owner event waits for the raid's log (the first followers are registered before it opens).</summary>
        private static void Emit(BotOwner bot, object payload)
        {
            if (V2Log.EventsActive && Unwritten.Count == 0) { V2Log.Event("v2.owner", bot, payload); return; }
            if (Unwritten.Count < 64) Unwritten.Add(new KeyValuePair<BotOwner, object>(bot, payload));
        }

        /// <summary>
        /// RC172b2 (PitTrailDriver.Tick, every frame): the waiting owner events are written once the log is open, and an F12
        /// change of "11 PIT Followers Core" (or of 07) is applied in the raid - each follower switches when nothing is in
        /// flight (<see cref="FollowerOwnershipPolicy.MaySwitch"/>); the others are tried again every second.
        /// </summary>
        internal static void Tick(float now)
        {
            if (Unwritten.Count > 0 && V2Log.EventsActive)
            {
                foreach (var kv in Unwritten) V2Log.Event("v2.owner", kv.Key, kv.Value);
                Unwritten.Clear();
            }
            if (!armed || now < nextLiveCheckAt) return;
            nextLiveCheckAt = now + 1f;
            PitFollowerCore mode = Setting;
            bool coreOn = CoreSelector.Scope != CoreScope.Off;
            if (mode == raidMode && coreOn == raidCoreOn) { SwitchesWaiting = 0; return; }
            Ids.Clear();
            Ids.AddRange(Owners.Keys);
            int waiting = 0;
            foreach (string id in Ids)
            {
                if (HandedBack.Contains(id) || !Bots.TryGetValue(id, out BotOwner bot) || bot == null || bot.IsDead) continue;
                bool current = Owners[id];
                bool want = FollowerOwnershipPolicy.V2(mode, coreOn, Ordinals.TryGetValue(id, out int ordinal) ? ordinal : -1);
                if (want == current) continue;
                bool legacyWork = false;   // RC191: the legacy core no longer runs, so it never has work on a follower
                bool busy = !want && global::BotTraversal.CoreV2.Agent.AgentHost.IsBusy(bot);
                bool route = !want && global::BotTraversal.CoreV2.Follow.PitTrailDriver.Holds(bot);
                if (!FollowerOwnershipPolicy.MaySwitch(want, legacyWork, busy, route)) { waiting++; continue; }
                if (!want) global::BotTraversal.CoreV2.Follow.PitTrailDriver.Drop(bot, "ownerChanged");
                Owners[id] = want;
                if (want) { V2Count++; LegacyCount--; } else { V2Count--; LegacyCount++; }
                Switches++;
                Emit(bot, new
                {
                    owner = want ? "coreV2" : "legacy", mode = mode.ToString(), coreV2On = coreOn, ordinal,
                    role = bot.Profile?.Info?.Settings?.Role.ToString(), reason = "settingChanged", from = raidMode.ToString(), seenAt = Math.Round(now, 1),
                    note = want && mode == PitFollowerCore.All ? "RC172c (RC172c2: a record without a key is kept by its place): this raid's new demonstrations are kept once Core v2 crosses them (Data/CoreV2/{map}.candidates.json)" : null
                });
            }
            SwitchesWaiting = waiting;
            if (waiting == 0) { raidMode = mode; raidCoreOn = coreOn; }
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
            V2Log.Event("v2.owner.conflict", bot, new { reason, detail, action = "handedBackToLegacy", conflicts = Conflicts });
        }
    }
}
