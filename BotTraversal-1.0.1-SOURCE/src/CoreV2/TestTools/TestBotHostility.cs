#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC167: test bots are friendly-neutral. Prefixes (Priority.First, ahead of ABPS' hostility overrides) on
    /// BotsGroup.IsPlayerEnemy, AddEnemy and CheckAndAddEnemy report "not an enemy" and add nothing when either
    /// side is a test bot. The rule is TestToolsPolicy.ForceFriendly. A second prefix keeps ABPS from
    /// despawning test bots when the installed ABPS has no exemption API.
    ///
    /// RC168b: PIT followers shot test bots 2-6 s after they spawned (raid 20261112-150329 bigmap). PIT's
    /// pitTeam.Utils.Enemy.MakeEnemy does not stop when BotsGroup.AddEnemy refuses: it builds the group record
    /// itself, calls BotMemory.AddEnemy, and as a last resort writes BotEnemiesController.AddNew/SetInfo
    /// directly. Three more layers now hold the rule:
    ///   1. BotMemory.AddEnemy prefix (every per-bot enemy record of the game, SAIN and PIT goes through it);
    ///   2. MakeEnemy prefix (returns null, which is one of MakeEnemy's own outcomes) when PIT is installed;
    ///   3. a sweep every 0.25 s while test bots live: any enemy record between a forced-friendly pair is
    ///      removed with BotsGroup.RemoveEnemy (fires OnEnemyRemove, which SAIN follows) and
    ///      BotMemory.DeleteInfoAboutEnemy (clears GoalEnemy / LastEnemy) - the same path as an enemy dying.
    /// </summary>
    internal static class TestBotHostility
    {
        private static FieldInfo initialBot;
        private static bool installed;
        internal static bool InfectedFriendly = true;
        internal static int Overrides;
        internal static bool MemoryGuardInstalled, PitGuardInstalled;
        internal static int MemoryAddsBlocked, PitMakeEnemyBlocked, GroupPurges, MemoryPurges;

        internal const float SweepInterval = 0.25f;
        internal const float ReportInterval = 2f;

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            installed = true;
            initialBot = AccessTools.Field(typeof(BotsGroup), "_initialBot");
            Patch(harmony, AccessTools.Method(typeof(BotsGroup), "IsPlayerEnemy", new[] { typeof(IPlayer) }), nameof(IsPlayerEnemyPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotsGroup), "AddEnemy", new[] { typeof(IPlayer), typeof(EBotEnemyCause) }), nameof(AddEnemyPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotsGroup), "CheckAndAddEnemy", new[] { typeof(IPlayer), typeof(bool) }), nameof(CheckAndAddEnemyPrefix));
            MemoryGuardInstalled = Patch(harmony, AccessTools.Method(typeof(BotMemory), "AddEnemy", new[] { typeof(IPlayer), typeof(BotGroupEnemyInfo), typeof(bool) }), nameof(MemoryAddEnemyPrefix));
            MethodBase makeEnemy = AccessTools.Method("pitTeam.Utils.Enemy:MakeEnemy", new[] { typeof(BotOwner), typeof(Player), typeof(EBotEnemyCause), typeof(bool) });
            if (makeEnemy != null) PitGuardInstalled = Patch(harmony, makeEnemy, nameof(PitMakeEnemyPrefix));
            lateHarmony = harmony;
            Core.Logger.Instance?.LogInfo("[BT][TestTools] test bot hostility guards: memory=" + MemoryGuardInstalled + " pitMakeEnemy=" + PitGuardInstalled + " (PIT " + (makeEnemy != null ? "present" : "absent") + ")");
            TestBotMotionGuard.Install(harmony);
            global::BotTraversal.CoreV2.Follow.PitOwnPathScope.Install(harmony);   // RC172b2: a follower's own moves in a fight may use the links
        }

        internal static bool OrbitExclusionInstalled, AbpsDespawnGuardInstalled;
        private static Harmony lateHarmony;
        private static bool lateDone;

        /// <summary>
        /// RC170b: ABPS (acidphantasm-botplacementsystem) and ORBIT load after Bot Traversal, so in Awake their
        /// types were not there yet and these two patches were never installed (LogOutput: Bot Traversal loads at
        /// line 747, ABPS at 807, ORBIT at 850). They are installed on the first raid frame instead.
        /// </summary>
        internal static void EnsureLateTargets()
        {
            if (lateDone || lateHarmony == null) return;
            lateDone = true;
            Harmony harmony = lateHarmony;
            MethodBase despawn = AccessTools.Method("BotPlacementSystemClient.Patches.NonWavesSpawnSystemPatch:AttemptToDespawnBot");
            if (despawn != null) AbpsDespawnGuardInstalled = Patch(harmony, despawn, nameof(AbpsDespawnPrefix));
            // RC168: ORBIT takes over every bot its role settings allow, test bots included (RC167b raid: every
            // test bot had an ORBIT agent and walked away from Native / QB targets). Only a test bot spawned with
            // "04 ORBIT Takeover" on stays eligible.
            Type orbitLayer = global::BotTraversal.CoreV2.Host.TypeLookup.Find("Orbit.Brain.OrbitBrainLayer");   // RC173w rule 1: no type scan
            MethodBase excluded = orbitLayer != null ? AccessTools.Method(orbitLayer, "IsExcludedRole", new[] { typeof(BotOwner) }) : null;
            if (excluded != null)
            {
                try
                {
                    harmony.Patch(excluded, postfix: new HarmonyMethod(typeof(TestBotHostility), nameof(OrbitExcludedPostfix)));
                    OrbitExclusionInstalled = true;
                }
                catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] ORBIT exclusion patch failed: " + e.Message); }
            }
            Core.Logger.Instance?.LogInfo("[BT][TestTools] late guards: abpsDespawn=" + AbpsDespawnGuardInstalled + " (ABPS " + (despawn != null ? "present" : "absent") +
                                          ") orbitExclusion=" + OrbitExclusionInstalled + " (ORBIT " + (orbitLayer != null ? "present" : "absent") + ")");
        }

        private static void OrbitExcludedPostfix(BotOwner botOwner, ref bool __result)
        {
            if (__result || botOwner == null || !TestBotRoster.IsTest(botOwner.ProfileId)) return;
            if (!TestBotRoster.OrbitMayTakeOver(botOwner.ProfileId)) __result = true;
        }

        private static bool Patch(Harmony harmony, MethodBase target, string prefixName)
        {
            if (target == null) { Core.Logger.Instance?.LogWarning("[BT][TestTools] patch target missing for " + prefixName); return false; }
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(TestBotHostility), prefixName) { priority = Priority.First });
                return true;
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] patch failed for " + prefixName + ": " + e.Message); return false; }
        }

        /// <summary>
        /// The rule for one side (a bot, or a group seen through its initial bot - may be null) and another
        /// player. Never friendly with itself; otherwise TestToolsPolicy.ForceFriendly.
        /// </summary>
        internal static bool FriendlyPair(BotOwner owner, IPlayer other)
        {
            if (!TestBotRoster.Any || other == null) return false;
            if (owner != null && owner.ProfileId != null && owner.ProfileId == other.ProfileId) return false;
            bool ownerTest = TestBotRoster.IsTest(owner);
            bool otherTest = TestBotRoster.IsTest(other);
            if (!ownerTest && !otherTest) return false;
            bool ownerInfected = TestToolsPolicy.IsInfectedRole(owner?.Profile?.Info?.Settings?.Role.ToString());
            bool otherInfected = TestToolsPolicy.IsInfectedRole(other.Profile?.Info?.Settings?.Role.ToString());
            return TestToolsPolicy.ForceFriendly(ownerTest, otherTest, ownerInfected, otherInfected, InfectedFriendly);
        }

        private static bool Friendly(BotsGroup group, IPlayer other)
        {
            if (!TestBotRoster.Any || other == null) return false;
            return FriendlyPair(initialBot?.GetValue(group) as BotOwner, other);
        }

        private static bool IsPlayerEnemyPrefix(BotsGroup __instance, IPlayer player, ref bool __result)
        {
            if (!Friendly(__instance, player)) return true;
            __result = false; Overrides++;
            return false;
        }

        private static bool AddEnemyPrefix(BotsGroup __instance, IPlayer person, ref bool __result)
        {
            if (!Friendly(__instance, person)) return true;
            __result = false; Overrides++;
            return false;
        }

        private static bool CheckAndAddEnemyPrefix(BotsGroup __instance, IPlayer player, ref bool __result)
        {
            if (!Friendly(__instance, player)) return true;
            __result = false; Overrides++;
            return false;
        }

        /// <summary>BotMemory.AddEnemy(enemy, groupInfo, onActivation) is void and already returns early for
        /// a teammate or a known enemy; refusing a forced-friendly pair is the same kind of no-op.</summary>
        private static bool MemoryAddEnemyPrefix(IPlayer __0, BotOwner ____owner)
        {
            if (!TestBotRoster.Any || !FriendlyPair(____owner, __0)) return true;
            MemoryAddsBlocked++;
            return false;
        }

        /// <summary>PIT MakeEnemy(bot, player, cause, ...) returns null for its own refusals (boss, follower,
        /// friendly type); callers handle null.</summary>
        private static bool PitMakeEnemyPrefix(BotOwner __0, Player __1, ref EnemyInfo __result)
        {
            if (!TestBotRoster.Any || !FriendlyPair(__0, __1)) return true;
            __result = null; PitMakeEnemyBlocked++;
            return false;
        }

        /// <summary>ABPS "despawn furthest": never remove a test bot.</summary>
        private static bool AbpsDespawnPrefix(object[] __args)
        {
            if (!TestBotRoster.Any || __args == null) return true;
            foreach (object a in __args)
                if (a is BotOwner bot && TestBotRoster.IsTest(bot)) return false;
            return true;
        }

        // ---------------- RC168b sweep ----------------

        private static readonly List<BotOwner> LiveTests = new List<BotOwner>();
        private static readonly List<IPlayer> PurgeKeys = new List<IPlayer>();
        private static float nextSweep, nextReport;
        private static int reportedGroup, reportedMemory, reportedMemAdd, reportedPit;
        private static string lastPurged;
        private static bool sweepErrorLogged;

        internal static void ResetRaid()
        {
            nextSweep = nextReport = 0f;
            MemoryAddsBlocked = PitMakeEnemyBlocked = GroupPurges = MemoryPurges = 0;
            reportedGroup = reportedMemory = reportedMemAdd = reportedPit = 0;
            lastPurged = null;
        }

        /// <summary>Removes every enemy record between a forced-friendly pair, whoever wrote it.</summary>
        internal static void Sweep(GameWorld world, float now)
        {
            if (!TestBotRoster.Any || world == null || now < nextSweep) return;
            nextSweep = now + SweepInterval;
            TestBotRoster.Snapshot(LiveTests);
            if (LiveTests.Count == 0) return;
            List<Player> players = world.AllAlivePlayersList;
            if (players == null) return;
            for (int i = 0; i < players.Count; i++)
            {
                Player p = players[i];
                BotOwner bot = p != null && p.IsAI ? p.AIData?.BotOwner : null;
                if (bot == null || bot.IsDead || bot.BotsGroup == null) continue;
                if (TestBotRoster.IsTest(bot)) { PurgeAll(bot); continue; }
                for (int t = 0; t < LiveTests.Count; t++)
                {
                    Player tp = LiveTests[t].GetPlayer;
                    if (tp != null && FriendlyPair(bot, tp)) Purge(bot, tp);
                }
            }
            Report(now);
        }

        private static void PurgeAll(BotOwner bot)
        {
            PurgeKeys.Clear();
            foreach (IPlayer k in bot.BotsGroup.Enemies.Keys) if (FriendlyPair(bot, k)) PurgeKeys.Add(k);
            Dictionary<IPlayer, EnemyInfo> infos = bot.EnemiesController?.EnemyInfos;
            if (infos != null)
                foreach (IPlayer k in infos.Keys) if (!PurgeKeys.Contains(k) && FriendlyPair(bot, k)) PurgeKeys.Add(k);
            for (int i = 0; i < PurgeKeys.Count; i++) Purge(bot, PurgeKeys[i]);
        }

        private static void Purge(BotOwner bot, IPlayer other)
        {
            try
            {
                if (bot.BotsGroup.Enemies.ContainsKey(other))
                {
                    bot.BotsGroup.RemoveEnemy(other);
                    GroupPurges++;
                    lastPurged = bot.Profile?.Nickname + " -> " + other.Profile?.Nickname;
                }
                Dictionary<IPlayer, EnemyInfo> infos = bot.EnemiesController?.EnemyInfos;
                if (infos != null && infos.ContainsKey(other))
                {
                    bot.Memory?.DeleteInfoAboutEnemy(other);
                    MemoryPurges++;
                    lastPurged = bot.Profile?.Nickname + " -> " + other.Profile?.Nickname;
                }
            }
            catch (Exception e)
            {
                if (sweepErrorLogged) return;
                sweepErrorLogged = true;
                Core.Logger.Instance?.LogWarning("[BT][TestTools] hostility sweep: " + e);
            }
        }

        private static void Report(float now)
        {
            if (now < nextReport) return;
            int g = GroupPurges - reportedGroup, m = MemoryPurges - reportedMemory, a = MemoryAddsBlocked - reportedMemAdd, k = PitMakeEnemyBlocked - reportedPit;
            if (g == 0 && m == 0 && a == 0 && k == 0) return;
            nextReport = now + ReportInterval;
            reportedGroup = GroupPurges; reportedMemory = MemoryPurges; reportedMemAdd = MemoryAddsBlocked; reportedPit = PitMakeEnemyBlocked;
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.hostility", null, new
            {
                groupPurged = g, memoryPurged = m, memoryAddBlocked = a, pitMakeEnemyBlocked = k,
                totals = new { groupPurged = GroupPurges, memoryPurged = MemoryPurges, memoryAddBlocked = MemoryAddsBlocked, pitMakeEnemyBlocked = PitMakeEnemyBlocked, groupChecksOverridden = Overrides },
                last = lastPurged, memoryGuard = MemoryGuardInstalled, pitGuard = PitGuardInstalled
            });
        }
    }
}
