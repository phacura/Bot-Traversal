#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC173 pure rules for the general bots (F12 "07 Core v2 Scope" = AllNonPit): every bot that is not a PIT follower and
    /// not an F12 test bot. Offline-tested; the host (<see cref="GeneralBots"/>) only gathers the inputs.
    /// </summary>
    internal static class GeneralBotPolicy
    {
        /// <summary>
        /// RC173e (the user: "does it have to be 150 m? I want the mod to work on the whole map"): F12 "07c" range in metres,
        /// 0 = the whole map (default). RC173 - RC173d had a fixed 150 m: on Customs 11 - 19 of 15 - 23 AI bots were "far".
        /// </summary>
        internal const float DefaultRangeMetres = 0f, MaxRangeSettingMetres = 2000f;
        /// <summary>RC173 - RC173d fixed range (the F12 07c value that restores it).</summary>
        internal const float LegacyRangeMetres = 150f;
        /// <summary>RC173e: F12 "07d" - at most this many general agents at once, the nearest first (was a fixed 16).</summary>
        internal const int DefaultMaxBots = 40, MinMaxBots = 8, MaxMaxBots = 64;
        internal const int LegacyMaxBots = 16;

        /// <summary>RC173e: within the F12 range (0 or less: the whole map); a distance that is not a number never is.</summary>
        internal static bool InRange(float distance, float rangeMetres)
            => !float.IsNaN(distance) && !float.IsInfinity(distance) && (float.IsNaN(rangeMetres) || rangeMetres <= 0f || distance <= rangeMetres);

        /// <summary>
        /// RC173e: the physical leak scan (CoreV2Host) watches at least 150 m around the player, and every general bot that may
        /// see a link: the F12 range under AllNonPit (0: the whole map, +inf).
        /// </summary>
        internal static float LeakScanRange(bool allNonPit, float rangeMetres)
            => !allNonPit ? LegacyRangeMetres : (float.IsNaN(rangeMetres) || rangeMetres <= 0f) ? float.PositiveInfinity : Math.Max(LegacyRangeMetres, rangeMetres);

        /// <summary>RC173e: the F12 limit, kept within 8 - 64 agents.</summary>
        internal static int BotLimit(int configured) => Math.Max(MinMaxBots, Math.Min(MaxMaxBots, configured));
        internal const float RefreshSeconds = 1f;
        /// <summary>A general bot's leak hides the links from that bot (only) for this long; the raid's links stay on.</summary>
        internal const float LeakCoolSeconds = 60f;
        /// <summary>A link that stranded a general bot is hidden from general bots planning within this radius, for the raid.</summary>
        internal const float QuarantineRadiusMetres = 30f;
        /// <summary>An idle general agent scans its bot's route this often (a busy one ticks every frame).</summary>
        internal const float IdleTickSeconds = 0.1f;

        /// <summary>A bot that may get a general agent (before the nearest-<see cref="BotLimit"/> cut).</summary>
        internal static bool Candidate(bool alive, bool active, bool pitFollower, bool testBot, bool infected, bool dormant, float distance, float rangeMetres)
            => Rejection(alive, active, pitFollower, testBot, infected, dormant, distance, rangeMetres) == null;

        /// <summary>
        /// RC173c: why a bot is not a candidate (null: it is one). Raid 20261118-214712: no general bot was eligible for 8 of
        /// 16 minutes and the log could not say why - the reasons are counted in v2.general.summary now.
        /// </summary>
        internal static string Rejection(bool alive, bool active, bool pitFollower, bool testBot, bool infected, bool dormant, float distance, float rangeMetres)
        {
            if (!alive) return "dead";
            if (pitFollower) return "pitFollower";
            if (testBot) return "testBot";
            if (infected) return "infected";
            if (!active) return "inactive";
            if (dormant) return "dormant";
            if (!InRange(distance, rangeMetres)) return "far";   // RC173e: the F12 range, the whole map by default
            return null;
        }

        /// <summary>
        /// The links are visible in this general bot's own path queries: it is eligible, every movement mod installed has its
        /// pause hook (<see cref="DriversReady"/>), not in a fight (unless F12 allows it), not cooling after its own leak and
        /// not planning near a quarantined link.
        /// </summary>
        internal static bool LinksVisible(bool eligible, bool inCombat, bool combatAllowed, bool leakCooling, bool nearQuarantine, bool driversReady)
            => eligible && driversReady && (!inCombat || combatAllowed) && !leakCooling && !nearQuarantine;

        /// <summary>
        /// The user (RC173): the hooks must keep working when SAIN / ORBIT update - and if a hook is not found, nothing may break.
        /// Every movement mod that is installed must have its pause hook, or no general bot sees a link (BT would fight that mod
        /// for the body). A mod that is not installed needs nothing.
        /// </summary>
        internal static bool DriversReady(bool sainInstalled, bool sainHooked, bool orbitInstalled, bool orbitHooked)
            => (!sainInstalled || sainHooked) && (!orbitInstalled || orbitHooked);

        /// <summary>A general bot is never teleported: it is released (and the link quarantined when it was left stranded).</summary>
        internal static bool MayTeleport(bool general, bool testBot) => testBot && !general;

        /// <summary>The link is quarantined for the general bots when one of them was released from it unreachable.</summary>
        internal static bool Quarantines(bool general, bool releasedUnreachable) => general && releasedUnreachable;

        internal static bool IdleDue(float now, float lastIdleTickAt) => now - lastIdleTickAt >= IdleTickSeconds;

        /// <summary>RC173b: v2.general.summary this often under AllNonPit (crossings or not).</summary>
        internal const float SummarySeconds = 60f;

        internal static bool NearQuarantine(float dx, float dz) => dx * dx + dz * dz <= QuarantineRadiusMetres * QuarantineRadiusMetres;
    }

    /// <summary>
    /// RC173: the general bots (F12 "07 Core v2 Scope" = AllNonPit). Once a second the nearest eligible bots get a Core v2 agent
    /// (RC173e: F12 07c range, the whole map by default; 07d limit, 40 by default). The links are visible only in a
    /// general bot's own GoToPoint (PitOwnPathScope, the same scope as a PIT follower's own moves), so any brain that walks the bot
    /// through BotMover (EFT's layers, QuestingBots, LootingBots, ORBIT's native mover) plans over the links. ORBIT's own path jobs
    /// (RC173b, <see cref="OrbitRoutes"/>) and SAIN's own path queries (RC221, <see cref="SainRoutes"/>) are given the same link
    /// areas. The agent then finds the link on the mover's route and crosses it as for a test bot.
    /// While the agent holds the body, SAIN and ORBIT movement is paused (<see cref="MoverAdapters"/>).
    /// </summary>
    internal static class GeneralBots
    {
        private static readonly HashSet<string> Eligible = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<BotOwner> Bots = new List<BotOwner>();
        private static readonly List<KeyValuePair<float, BotOwner>> Scratch = new List<KeyValuePair<float, BotOwner>>();
        private static readonly Dictionary<string, float> LeakCoolUntil = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly Dictionary<int, Vector3> Quarantined = new Dictionary<int, Vector3>();
        private static float nextRefreshAt;

        internal static int Peak, PathScopes, Leaks, Stranded, Refreshes, IdleTicksSkipped, QuarantineRefusals;
        /// <summary>RC173b: the general agents' own outcomes (links found on a route, crossings started / done / failed).</summary>
        internal static int Takeovers, AgentsStarted, AgentsCrossed, AgentsFailed;
        /// <summary>RC173c: the last refresh - AI bots seen, picked, and why the others were not (GeneralBotPolicy.Rejection).</summary>
        internal static int LastAi, LastPicked, LastCut;
        private static readonly Dictionary<string, int> LastRejected = new Dictionary<string, int>(StringComparer.Ordinal);
        private static float nextSummaryAt;

        internal static bool On => CoreSelector.Scope == CoreScope.AllNonPit;
        internal static bool Any => Eligible.Count > 0;
        internal static int Count => Eligible.Count;

        /// <summary>F12 "07b": general bots in a fight may plan over the links too (default on since RC206).</summary>
        internal static bool CombatLinks => BotTraversalPlugin.GeneralCombatLinks != null && BotTraversalPlugin.GeneralCombatLinks.Value;

        /// <summary>RC173e: F12 "07c" range in metres (0 = the whole map).</summary>
        internal static float RangeMetres => BotTraversalPlugin.GeneralRange != null ? BotTraversalPlugin.GeneralRange.Value : GeneralBotPolicy.DefaultRangeMetres;
        /// <summary>RC173e: F12 "07d" agent limit.</summary>
        internal static int BotLimit => GeneralBotPolicy.BotLimit(BotTraversalPlugin.GeneralMaxBots != null ? BotTraversalPlugin.GeneralMaxBots.Value : GeneralBotPolicy.DefaultMaxBots);

        internal static void Tick(GameWorld world)
        {
            if (!On)
            {
                if (Eligible.Count > 0) { Eligible.Clear(); Bots.Clear(); }
                return;
            }
            float now = Time.time;
            if (now >= nextSummaryAt) { bool first = nextSummaryAt == 0f; nextSummaryAt = now + GeneralBotPolicy.SummarySeconds; if (!first) WriteSummary(); }   // RC173b
            if (now < nextRefreshAt) return;
            nextRefreshAt = now + GeneralBotPolicy.RefreshSeconds;
            try { Refresh(world); }
            catch (Exception ex) { Eligible.Clear(); Bots.Clear(); V2Log.Warning("[BT][CoreV2] general bots: " + ex.Message); }
        }

        private static void Refresh(GameWorld world)
        {
            Refreshes++;
            Eligible.Clear();
            Bots.Clear();
            Scratch.Clear();
            LastRejected.Clear(); LastAi = LastPicked = LastCut = 0;   // RC173c
            // RC215: the range from the nearest player who plays (a headless host's own MainPlayer is nobody's; RC214: the local
            // player also while down), so on a Fika host each client's player has the general bots around it
            // RC236: a headless host's world has no MainPlayer at all - the general bots no longer need one (up to RC235: none without a local player)
            if (world == null || world.AllAlivePlayersList == null || HumanPlayers.Count == 0) return;
            float range = RangeMetres;   // RC173e
            int limit = BotLimit;
            foreach (Player p in world.AllAlivePlayersList)
            {
                if (p == null || !p.IsAI) continue;
                BotOwner b = p.AIData?.BotOwner;
                if (b == null || string.IsNullOrEmpty(b.ProfileId)) continue;
                bool alive = !b.IsDead && p.HealthController != null && p.HealthController.IsAlive;
                bool infected = TestToolsPolicy.IsInfectedRole(b.Profile?.Info?.Settings?.Role.ToString());
                float d = HumanPlayers.NearestDistance(b.Position);   // RC215
                LastAi++;
                string why = GeneralBotPolicy.Rejection(alive, b.BotState == EBotState.Active, PitFollowers.IsPit(b), TestBotRoster.IsTest(b),
                                                        infected, MoverAdapters.IsDormant(b), d, range);
                if (why != null) { LastRejected.TryGetValue(why, out int n); LastRejected[why] = n + 1; continue; }   // RC173c
                Scratch.Add(new KeyValuePair<float, BotOwner>(d, b));
            }
            Scratch.Sort((x, y) => x.Key.CompareTo(y.Key));
            for (int i = 0; i < Scratch.Count && i < limit; i++)
            {
                BotOwner b = Scratch[i].Value;
                Bots.Add(b);
                Eligible.Add(b.ProfileId);
                Seen.Add(b.ProfileId);
            }
            LastCut = Math.Max(0, Scratch.Count - limit);   // RC173c: candidates beyond the nearest (RC173e: the F12 07d limit)
            Scratch.Clear();
            LastPicked = Bots.Count;
            if (Bots.Count > Peak) Peak = Bots.Count;
        }

        /// <summary>A general bot of Core v2 now: eligible, or its agent is still busy (it keeps the bot until the crossing ends).</summary>
        internal static bool IsGeneral(BotOwner bot)
        {
            if (!On || bot?.ProfileId == null) return false;
            if (Eligible.Contains(bot.ProfileId)) return true;
            return Seen.Contains(bot.ProfileId) && AgentHost.IsBusy(bot);
        }

        /// <summary>This bot was a general bot of Core v2 this raid (its leak and its strandings are bound to it).</summary>
        internal static bool Tracks(BotOwner bot)
            => bot?.ProfileId != null && Seen.Contains(bot.ProfileId) && !PitFollowers.IsPit(bot) && !TestBotRoster.IsTest(bot);

        /// <summary>The links may be visible in this general bot's own path queries (AgentHost.VisibleAreas adds the class rules).</summary>
        internal static bool Holds(BotOwner bot)
        {
            if (!IsGeneral(bot)) return false;
            float now = Time.time;
            bool combat = bot.Memory != null && bot.Memory.HaveEnemy;
            bool cooling = LeakCoolUntil.TryGetValue(bot.ProfileId, out float until) && now < until;
            if (global::BotTraversal.Api.ApiRegistry.ReasonOf(bot.ProfileId) != null) return false;   // RC173k: TraversalApi.Suppress
            return GeneralBotPolicy.LinksVisible(true, combat, CombatLinks, cooling, NearQuarantine(bot.Position), MoverAdapters.DriversReady);
        }

        /// <summary>The link areas a general bot's own GoToPoint may plan over (0: plain NavMesh). Not while its agent drives it.</summary>
        internal static int OwnPathAreas(BotOwner bot)
        {
            if (Eligible.Count == 0 || bot == null || AgentHost.HoldsBody(bot) || !Holds(bot)) return 0;
            // RC173l: a simple mover registered through TraversalApi never sees a link in its own queries (BT plans its way)
            if (global::BotTraversal.Api.ExternalMovers.SimpleDrives(bot)) return 0;
            return AgentHost.VisibleAreas(bot, false);
        }

        internal static void AddTo(List<BotOwner> roster)
        {
            if (!On) return;
            foreach (BotOwner b in Bots) if (b != null && !b.IsDead && !roster.Contains(b)) roster.Add(b);
        }

        internal static void NoteLeak(BotOwner bot)
        {
            Leaks++;
            if (bot?.ProfileId != null) LeakCoolUntil[bot.ProfileId] = Time.time + GeneralBotPolicy.LeakCoolSeconds;
        }

        internal static void Quarantine(int edgeId, Vector3 at)
        {
            Stranded++;
            if (edgeId >= 0 && !Quarantined.ContainsKey(edgeId)) Quarantined[edgeId] = at;
        }

        internal static bool IsQuarantined(int edgeId) => Quarantined.Count > 0 && Quarantined.ContainsKey(edgeId);

        private static bool NearQuarantine(Vector3 p)
        {
            if (Quarantined.Count == 0) return false;
            foreach (Vector3 q in Quarantined.Values)
                if (GeneralBotPolicy.NearQuarantine(p.x - q.x, p.z - q.z)) return true;
            return false;
        }

        internal static void ResetRaid()
        {
            Eligible.Clear(); Seen.Clear(); Bots.Clear(); Scratch.Clear(); LeakCoolUntil.Clear(); Quarantined.Clear();
            nextRefreshAt = 0f;
            nextSummaryAt = 0f;
            Peak = PathScopes = Leaks = Stranded = Refreshes = IdleTicksSkipped = QuarantineRefusals = 0;
            Takeovers = AgentsStarted = AgentsCrossed = AgentsFailed = 0;   // RC173b
        }

        internal static object Summary() => new
        {
            on = On, eligible = Eligible.Count, peak = Peak, seen = Seen.Count, maxBots = BotLimit,
            maxDistance = RangeMetres, wholeMap = RangeMetres <= 0f, combatLinks = CombatLinks, driversReady = MoverAdapters.DriversReady,
            ownPathScopes = PathScopes, leaks = Leaks, stranded = Stranded, quarantined = Quarantined.Count,
            quarantineRefusals = QuarantineRefusals, idleTicksSkipped = IdleTicksSkipped,
            takeovers = Takeovers, started = AgentsStarted, crossed = AgentsCrossed, failed = AgentsFailed   // RC173b
        };

        /// <summary>
        /// RC173b: v2.general.summary every <see cref="GeneralBotPolicy.SummarySeconds"/> s under AllNonPit, crossings or not.
        /// Raid 20261118-201457 (Customs) had no crossing, so nothing showed whether the general bots were picked, who drove
        /// them, or whether their routes ever saw a link. The drivers are counted now: ORBIT's own route, BotMover moving,
        /// or neither (SAIN's own movement, standing, fighting).
        /// </summary>
        private static void WriteSummary()
        {
            int orbit = 0, sain = 0, botMover = 0, other = 0, combat = 0, visible = 0;
            foreach (BotOwner b in Bots)
            {
                if (b == null || b.IsDead) continue;
                if (OrbitRoutes.Drives(b)) orbit++;
                else if (SainRoutes.Drives(b)) sain++;   // RC221
                else if (b.Mover != null && b.Mover.IsMoving) botMover++;
                else other++;
                if (b.Memory != null && b.Memory.HaveEnemy) combat++;
                if (Holds(b)) visible++;
            }
            V2Log.Event("v2.general.summary", null, new
            {
                general = Summary(),
                candidates = new { ai = LastAi, picked = LastPicked, cutBeyondNearest = LastCut, rejected = new Dictionary<string, int>(LastRejected) },   // RC173c
                lookGuard = LookGuard.Summary(),   // RC173c
                drivers = new { orbitRoute = orbit, sainRoute = sain, botMover, other },   // RC221: sainRoute
                inCombat = combat, linksVisibleNow = visible,
                linksLive = NavQueryObserver.BtAreaMask != 0, orbitJobQueries = NavQueryObserver.OrbitJobQueries,
                orbitRoutes = OrbitRoutes.Summary(), orbitRouteTakeovers = AgentHost.OrbitRouteTakeovers,
                sainRoutes = SainRoutes.Summary(), sainRouteTakeovers = AgentHost.SainRouteTakeovers,   // RC221
                adapters = MoverAdapters.Summary()
            });
        }
    }
}
