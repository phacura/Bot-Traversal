#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC175b (raid 20261122-110641): an F12 test Scav spawned with ORBIT's role exclusion forced (RC168
    /// IsExcludedRole postfix, "orbitAgent": false at spawn) still got an ORBIT agent later ("orbitAgent": true at its
    /// next target) and walked 117 - 195 m away from every Native and Follow-the-player order. The role postfix only
    /// covers the brain layer's registration; ORBIT publishes the switch for the whole control itself:
    /// Orbit.Api.OrbitBotControl.ExcludeBot(BotOwner, string) / EnableBot(BotOwner, string). A test bot is excluded for
    /// as long as it is a test bot, unless it was spawned with "04 ORBIT Takeover" or an ORBIT-mode run drives it
    /// (OrbitControlPolicy.Exclude); when that ends, the living bot is enabled again. No ORBIT method is patched,
    /// ORBIT is resolved by name and shape with no version pinned; without ORBIT this is a no-op.
    /// </summary>
    internal static class OrbitControlGuard
    {
        internal const string ApiType = "Orbit.Api.OrbitBotControl";
        internal const string ExcludeMethod = "ExcludeBot", EnableMethod = "EnableBot";
        internal const float TickSeconds = 1f;

        private static bool resolved;
        private static MethodInfo exclude, enable;
        private static float nextTick;
        internal static bool Present;
        internal static int Excludes, Enables, Refusals, Errors;

        private static readonly Dictionary<string, BotOwner> Excluded = new Dictionary<string, BotOwner>(StringComparer.Ordinal);
        private static readonly HashSet<string> Wanted = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<string> Scratch = new List<string>();

        private static MethodInfo Find(Type api, string name)
        {
            MethodInfo m = AccessTools.Method(api, name, new[] { typeof(BotOwner), typeof(string) });
            return m != null && m.IsStatic && m.ReturnType == typeof(bool) ? m : null;
        }

        private static void Resolve()
        {
            if (resolved) return;
            resolved = true;
            try
            {
                Type api = TypeLookup.Find(ApiType);   // RC173w rule 1: no type scan
                if (api == null) return;
                exclude = Find(api, ExcludeMethod); enable = Find(api, EnableMethod);
                if (exclude == null || enable == null)
                {
                    Core.Logger.Instance?.LogWarning("[BT] ORBIT present but " + ApiType + "." + ExcludeMethod + " / " + EnableMethod + "(BotOwner, string) not found; test bots rely on the role exclusion only.");
                    exclude = enable = null;
                    return;
                }
                Present = true;
                Core.Logger.Instance?.LogInfo("[BT] ORBIT control API present: test bots are excluded from ORBIT through " + ApiType + "." + ExcludeMethod + " (no ORBIT patch).");
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT] ORBIT control guard unavailable: " + e.Message); }
        }

        /// <summary>Called every raid frame (main thread, ORBIT asks for it); does its work once a second.</summary>
        internal static void Tick(GameWorld world)
        {
            if (!TestTools.TestBotRoster.Any && Excluded.Count == 0) return;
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
                    string id = bot.ProfileId;
                    if (!OrbitControlPolicy.Exclude(TestTools.TestBotRoster.IsTest(id), TestTools.TestBotRoster.OrbitMayTakeOver(id), TestTools.TestBotTargets.OrbitRun(id))) continue;
                    Wanted.Add(id);
                    if (Excluded.ContainsKey(id)) continue;
                    if (Call(exclude, bot)) { Excluded[id] = bot; Excludes++; }
                }
            }

            Scratch.Clear();
            foreach (var kv in Excluded) if (!Wanted.Contains(kv.Key)) Scratch.Add(kv.Key);
            foreach (string id in Scratch)
            {
                BotOwner bot = Excluded[id];
                Excluded.Remove(id);
                // A dead or despawned bot is forgotten by ORBIT itself; only a living one gets ORBIT's control back.
                if (bot != null && !bot.IsDead && Call(enable, bot)) Enables++;
            }
        }

        private static bool Call(MethodInfo m, BotOwner bot)
        {
            try
            {
                bool ok = (bool)m.Invoke(null, new object[] { bot, OrbitSleepGuard.Source });
                if (!ok) Refusals++;
                return ok;
            }
            catch (Exception e)
            {
                if (Errors++ < 3) Core.Logger.Instance?.LogWarning("[BT] ORBIT " + m.Name + " failed: " + (e.InnerException ?? e).Message);
                return false;
            }
        }

        internal static bool IsExcluded(BotOwner bot) => bot?.ProfileId != null && Excluded.ContainsKey(bot.ProfileId);

        internal static void ResetRaid()
        {
            Excluded.Clear(); Wanted.Clear();
            Excludes = Enables = Refusals = Errors = 0;
            nextTick = 0f;
        }

        internal static object Summary()
            => Present ? new { excludes = Excludes, enables = Enables, refusals = Refusals, errors = Errors, excludedNow = Excluded.Count } : null;
    }

    /// <summary>RC175b: which bots ORBIT must not drive at all (pure).</summary>
    internal static class OrbitControlPolicy
    {
        /// <summary>A test bot, unless it was spawned for ORBIT ("04 ORBIT Takeover") or an ORBIT-mode run drives it.</summary>
        internal static bool Exclude(bool testBot, bool orbitTakeover, bool orbitRun) => testBot && !orbitTakeover && !orbitRun;
    }
}
