#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC170c: ORBIT 3.1.1 Ghost Mode puts a bot to sleep past 220 - 250 m from the player ("sleep>250m
    /// (default-dormant>220m) wake&lt;200m", dormantTypes scav=on ... other=on). A sleeping bot is simulated by
    /// ORBIT, not by its brain and mover: a PIT follower left behind, or an F12 test bot / sweep Scav placed on a
    /// far link, stood "completely disabled" until the player came back within 200 m (raid 20261113-214038).
    ///
    /// ORBIT publishes the switch for this itself: Orbit.Api.OrbitBotControl.SetBotSleepAllowed(BotOwner, bool,
    /// string) ("BOT SLEEP: blocked bot=... control=unchanged"). A blocked bot keeps ORBIT's normal awake control
    /// and is woken if it already sleeps (BotExclusions.TickSleepRestrictions -> DormancySystem
    /// .WakeForSleepRestriction). No ORBIT method is patched. Who is kept awake is SleepPolicy.Keep: test bots and
    /// our followers for the whole raid, any other bot only while its traversal agent holds its body.
    /// ORBIT is optional and resolved by name; when it is absent this is a no-op.
    /// </summary>
    internal static class OrbitSleepGuard
    {
        internal const string ApiType = "Orbit.Api.OrbitBotControl";
        internal const string ApiMethod = "SetBotSleepAllowed";
        internal const string Source = "BotTraversal";
        internal const float TickSeconds = 1f;

        private static bool resolved;
        private static MethodInfo setSleepAllowed;
        private static float nextTick;
        internal static bool Present;
        internal static int Blocks, Releases, Refusals, Errors;

        private static readonly Dictionary<string, BotOwner> Blocked = new Dictionary<string, BotOwner>(StringComparer.Ordinal);
        private static readonly Dictionary<string, string> BlockedWhy = new Dictionary<string, string>(StringComparer.Ordinal);
        private static readonly HashSet<string> Wanted = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> Scratch = new List<string>();

        private static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            try
            {
                Type api = TypeLookup.Find(ApiType);   // RC173w rule 1: no type scan
                if (api == null) return;
                MethodInfo m = AccessTools.Method(api, ApiMethod, new[] { typeof(BotOwner), typeof(bool), typeof(string) });
                if (m == null || !m.IsStatic || m.ReturnType != typeof(bool))
                {
                    Core.Logger.Instance?.LogWarning("[BT] ORBIT present but " + ApiType + "." + ApiMethod + "(BotOwner, bool, string) not found; Ghost Mode sleep is not blocked for test bots / followers.");
                    return;
                }
                setSleepAllowed = m;
                Present = true;
                Core.Logger.Instance?.LogInfo("[BT] ORBIT Ghost Mode present: test bots, followers and bots in a traversal are kept awake through " + ApiType + "." + ApiMethod + " (no ORBIT patch).");
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT] ORBIT sleep guard unavailable: " + e.Message); }
        }

        /// <summary>Called every raid frame (main thread, ORBIT checks it); does its work once a second.</summary>
        internal static void Tick(GameWorld world)
        {
            Resolve();
            if (!Present || world == null) return;
            float now = UnityEngine.Time.time;
            if (now < nextTick) return;
            nextTick = now + TickSeconds;

            Wanted.Clear();
            var players = world.AllAlivePlayersList;
            if (players != null)
            {
                foreach (Player player in players)
                {
                    if (player == null || !player.IsAI) continue;
                    BotOwner bot = player.AIData?.BotOwner;
                    if (bot == null || bot.IsDead || string.IsNullOrEmpty(bot.ProfileId)) continue;
                    string why = SleepPolicy.Keep(
                        TestTools.TestBotRoster.IsTest(bot),
                        Core.FollowerEnvironment.Owns(bot),
                        Agent.AgentHost.HoldsBody(bot));
                    if (why == null) continue;
                    Wanted.Add(bot.ProfileId);
                    if (Blocked.ContainsKey(bot.ProfileId)) { BlockedWhy[bot.ProfileId] = why; continue; }
                    if (Call(bot, false)) { Blocked[bot.ProfileId] = bot; BlockedWhy[bot.ProfileId] = why; Blocks++; }
                }
            }

            Scratch.Clear();
            foreach (var kv in Blocked) if (!Wanted.Contains(kv.Key)) Scratch.Add(kv.Key);
            foreach (string id in Scratch)
            {
                BotOwner bot = Blocked[id];
                Blocked.Remove(id); BlockedWhy.Remove(id);
                // A dead or despawned bot is forgotten by ORBIT itself; only a living one gets its sleep back.
                if (bot != null && !bot.IsDead && Call(bot, true)) Releases++;
            }
        }

        private static bool Call(BotOwner bot, bool allowed)
        {
            try
            {
                bool ok = (bool)setSleepAllowed.Invoke(null, new object[] { bot, allowed, Source });
                if (!ok) Refusals++;
                return ok;
            }
            catch (Exception e)
            {
                if (Errors++ < 3) Core.Logger.Instance?.LogWarning("[BT] ORBIT SetBotSleepAllowed failed: " + (e.InnerException ?? e).Message);
                return false;
            }
        }

        internal static bool IsBlocked(BotOwner bot) => bot?.ProfileId != null && Blocked.ContainsKey(bot.ProfileId);

        internal static void ResetRaid()
        {
            Blocked.Clear(); BlockedWhy.Clear(); Wanted.Clear();
            Blocks = Releases = Refusals = Errors = 0;
            nextTick = 0f;
        }

        internal static object Summary()
        {
            if (!Present) return null;
            int test = 0, follower = 0, agent = 0;
            foreach (string why in BlockedWhy.Values)
            {
                if (why == SleepPolicy.ReasonTest) test++;
                else if (why == SleepPolicy.ReasonFollower) follower++;
                else agent++;
            }
            return new { blocks = Blocks, releases = Releases, refusals = Refusals, errors = Errors, awakeNow = new { test, follower, agent } };
        }
    }

    /// <summary>RC170c: who ORBIT Ghost Mode must not put to sleep (pure).</summary>
    internal static class SleepPolicy
    {
        internal const string ReasonTest = "test";
        internal const string ReasonFollower = "follower";
        internal const string ReasonAgent = "agent";

        /// <summary>Test bots and our followers stay awake for the raid; any other bot while its agent holds the body.</summary>
        internal static string Keep(bool testBot, bool follower, bool agentHoldsBody)
            => testBot ? ReasonTest : follower ? ReasonFollower : agentHoldsBody ? ReasonAgent : null;
    }
}
