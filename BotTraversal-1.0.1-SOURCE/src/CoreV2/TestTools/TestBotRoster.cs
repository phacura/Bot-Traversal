#nullable disable
using System;
using System.Collections.Generic;
using EFT;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC167: the F12 test bots of this raid. A profile id is reserved before the bot exists (hostility checks
    /// run while the bot is created) and attached to its BotOwner once it has spawned. Test bots are never
    /// PIT followers and are exempt from ABPS despawning.
    /// </summary>
    internal static class TestBotRoster
    {
        private static readonly HashSet<string> Ids = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, BotOwner> Bots = new Dictionary<string, BotOwner>(StringComparer.Ordinal);
        private static readonly List<string> Order = new List<string>();
        private static readonly List<string> Gone = new List<string>();

        internal static string LastSpawnedId { get; private set; }
        internal static int Count => Bots.Count;
        internal static bool Any => Ids.Count > 0;

        internal static bool IsTest(string profileId) => Ids.Count > 0 && profileId != null && Ids.Contains(profileId);
        internal static bool IsTest(IPlayer player) => Ids.Count > 0 && player != null && IsTest(player.ProfileId);
        internal static bool IsTest(BotOwner bot) => Ids.Count > 0 && bot != null && IsTest(bot.ProfileId);

        // RC168: test bots ORBIT may take over (F12 "04 ORBIT Takeover" at spawn time). The others are excluded
        // from ORBIT's brain layer so a native / QB / LB test run is not driven by ORBIT's own mover.
        private static readonly HashSet<string> OrbitAllowed = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Called when the spawn is requested, before the bot exists.</summary>
        internal static void Reserve(string profileId, bool orbitTakeover = false)
        {
            if (string.IsNullOrEmpty(profileId)) return;
            Ids.Add(profileId);
            if (orbitTakeover) OrbitAllowed.Add(profileId); else OrbitAllowed.Remove(profileId);
        }

        internal static bool OrbitMayTakeOver(string profileId) => profileId != null && OrbitAllowed.Contains(profileId);

        internal static void Attach(BotOwner bot)
        {
            if (bot == null || string.IsNullOrEmpty(bot.ProfileId)) return;
            Ids.Add(bot.ProfileId);
            if (!Bots.ContainsKey(bot.ProfileId)) Order.Add(bot.ProfileId);
            Bots[bot.ProfileId] = bot;
            LastSpawnedId = bot.ProfileId;
            TryRegisterAbpsExemption(bot.ProfileId);
        }

        internal static BotOwner Get(string profileId) => profileId != null && Bots.TryGetValue(profileId, out BotOwner b) ? b : null;

        /// <summary>Live test bots (dead or destroyed ones are dropped), oldest first.</summary>
        internal static void Snapshot(List<BotOwner> into)
        {
            into.Clear();
            if (Bots.Count == 0) return;
            Gone.Clear();
            foreach (string id in Order)
            {
                if (!Bots.TryGetValue(id, out BotOwner b) || b == null || b.IsDead || b.GetPlayer == null) Gone.Add(id);
                else into.Add(b);
            }
            foreach (string id in Gone) { Bots.Remove(id); Order.Remove(id); }
        }

        internal static void Remove(string profileId)
        {
            if (profileId == null) return;
            Bots.Remove(profileId);
            Order.Remove(profileId);
        }

        internal static void Clear()
        {
            Ids.Clear(); Bots.Clear(); Order.Clear(); OrbitAllowed.Clear();
            LastSpawnedId = null;
        }

        // ---- ABPS exemption (R5 API when present; BotTraversal's own despawn patch otherwise) ----

        private static System.Reflection.MethodInfo abpsRegister;
        private static bool abpsResolved;

        private static void TryRegisterAbpsExemption(string profileId)
        {
            try
            {
                if (!abpsResolved)
                {
                    abpsResolved = true;
                    Type api = global::BotTraversal.CoreV2.Host.TypeLookup.Find("BotPlacementSystemClient.AbpsExternalExemptions");   // RC173w rule 1: no type scan
                    abpsRegister = api?.GetMethod("Register", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new[] { typeof(string) }, null);
                }
                abpsRegister?.Invoke(null, new object[] { profileId });
            }
            catch { /* exemption is best effort; the despawn patch below is the fallback */ }
        }

        internal static bool AbpsApiPresent => abpsRegister != null;
    }
}
