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
    /// RC175c (in-game, "04 ORBIT Takeover" on: a test Scav kept doing ORBIT's own thing under Native and Follow-the-player
    /// orders, "orbitAgent": true on its targets; with the takeover off it obeyed): a bot spawned for ORBIT is ORBIT's only
    /// while no BT run (Native, QB, LB, Follow the player) drives it. Such a run excludes it at once when it is issued
    /// (ExcludeNow), the run is issued again once ORBIT has let go, and when the run ends ORBIT gets the bot back.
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
        internal static int ImmediateExcludes;   // RC175c: excluded when a BT run was issued (not at the next tick)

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
                    if (!OrbitControlPolicy.Exclude(TestTools.TestBotRoster.IsTest(id), TestTools.TestBotRoster.OrbitMayTakeOver(id), TestTools.TestBotTargets.OrbitRun(id), TestTools.TestBotTargets.GuardsRun(id))) continue;   // RC175c: btRun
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

        /// <summary>
        /// RC175c: a BT run (not the ORBIT mode) is being issued for this test bot: exclude it from ORBIT now rather than at the
        /// next tick. True when it was newly excluded (ORBIT held it until now: the caller issues the run again once ORBIT let go).
        /// </summary>
        internal static bool ExcludeNow(BotOwner bot)
        {
            string id = bot?.ProfileId;
            if (string.IsNullOrEmpty(id) || bot.IsDead) return false;
            Resolve();
            if (!Present || Excluded.ContainsKey(id)) return false;
            if (!OrbitControlPolicy.Exclude(TestTools.TestBotRoster.IsTest(id), TestTools.TestBotRoster.OrbitMayTakeOver(id), false, true)) return false;
            if (!Call(exclude, bot)) return false;
            Excluded[id] = bot; Excludes++; ImmediateExcludes++;
            return true;
        }

        internal static void ResetRaid()
        {
            Excluded.Clear(); Wanted.Clear();
            Excludes = Enables = Refusals = Errors = ImmediateExcludes = 0;
            nextTick = 0f;
        }

        internal static object Summary()
            => Present ? new { excludes = Excludes, enables = Enables, refusals = Refusals, errors = Errors, excludedNow = Excluded.Count, immediate = ImmediateExcludes } : null;   // RC175c immediate
    }

    /// <summary>RC175b: which bots ORBIT must not drive at all (pure).</summary>
    internal static class OrbitControlPolicy
    {
        /// <summary>A test bot, unless it was spawned for ORBIT ("04 ORBIT Takeover") or an ORBIT-mode run drives it.</summary>
        internal static bool Exclude(bool testBot, bool orbitTakeover, bool orbitRun) => Exclude(testBot, orbitTakeover, orbitRun, false);

        /// <summary>
        /// RC175c: and a bot spawned for ORBIT is excluded while a BT run (btRun: Native, QB, LB, Follow the player) drives it;
        /// an ORBIT-mode run always leaves it to ORBIT.
        /// </summary>
        internal static bool Exclude(bool testBot, bool orbitTakeover, bool orbitRun, bool btRun) => testBot && !orbitRun && (!orbitTakeover || btRun);

        /// <summary>RC175c: ORBIT lets a newly excluded bot go at its next update; the run is issued again after this, moving or not.</summary>
        internal const float ReleaseSeconds = 1f;
    }
}
