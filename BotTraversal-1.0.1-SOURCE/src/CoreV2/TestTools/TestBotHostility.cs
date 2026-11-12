#nullable disable
using System;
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
    /// </summary>
    internal static class TestBotHostility
    {
        private static FieldInfo initialBot;
        private static bool installed;
        internal static bool InfectedFriendly = true;
        internal static int Overrides;

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            installed = true;
            initialBot = AccessTools.Field(typeof(BotsGroup), "_initialBot");
            Patch(harmony, AccessTools.Method(typeof(BotsGroup), "IsPlayerEnemy", new[] { typeof(IPlayer) }), nameof(IsPlayerEnemyPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotsGroup), "AddEnemy", new[] { typeof(IPlayer), typeof(EBotEnemyCause) }), nameof(AddEnemyPrefix));
            Patch(harmony, AccessTools.Method(typeof(BotsGroup), "CheckAndAddEnemy", new[] { typeof(IPlayer), typeof(bool) }), nameof(CheckAndAddEnemyPrefix));
            MethodBase despawn = AccessTools.Method("BotPlacementSystemClient.Patches.NonWavesSpawnSystemPatch:AttemptToDespawnBot");
            if (despawn != null) Patch(harmony, despawn, nameof(AbpsDespawnPrefix));
            // RC168: ORBIT takes over every bot its role settings allow, test bots included (RC167b raid: every
            // test bot had an ORBIT agent and walked away from Native / QB targets). Only a test bot spawned with
            // "04 ORBIT Takeover" on stays eligible.
            Type orbitLayer = AccessTools.TypeByName("Orbit.Brain.OrbitBrainLayer");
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
            TestBotMotionGuard.Install(harmony);
        }

        internal static bool OrbitExclusionInstalled;

        private static void OrbitExcludedPostfix(BotOwner botOwner, ref bool __result)
        {
            if (__result || botOwner == null || !TestBotRoster.IsTest(botOwner.ProfileId)) return;
            if (!TestBotRoster.OrbitMayTakeOver(botOwner.ProfileId)) __result = true;
        }

        private static void Patch(Harmony harmony, MethodBase target, string prefixName)
        {
            if (target == null) { Core.Logger.Instance?.LogWarning("[BT][TestTools] patch target missing for " + prefixName); return; }
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(TestBotHostility), prefixName) { priority = Priority.First });
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][TestTools] patch failed for " + prefixName + ": " + e.Message); }
        }

        private static bool Friendly(BotsGroup group, IPlayer other)
        {
            if (!TestBotRoster.Any || other == null) return false;
            BotOwner owner = initialBot?.GetValue(group) as BotOwner;
            bool groupTest = TestBotRoster.IsTest(owner);
            bool otherTest = TestBotRoster.IsTest(other);
            if (!groupTest && !otherTest) return false;
            bool groupInfected = TestToolsPolicy.IsInfectedRole(owner?.Profile?.Info?.Settings?.Role.ToString());
            bool otherInfected = TestToolsPolicy.IsInfectedRole(other.Profile?.Info?.Settings?.Role.ToString());
            return TestToolsPolicy.ForceFriendly(groupTest, otherTest, groupInfected, otherInfected, InfectedFriendly);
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

        /// <summary>ABPS "despawn furthest": never remove a test bot.</summary>
        private static bool AbpsDespawnPrefix(object[] __args)
        {
            if (!TestBotRoster.Any || __args == null) return true;
            foreach (object a in __args)
                if (a is BotOwner bot && TestBotRoster.IsTest(bot)) return false;
            return true;
        }
    }
}
