#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Routing;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC219: what counts as a bot body that left the map (pure). A body falls out when it walks off the NavMesh where the map
    /// has no floor: it is in the air with nothing below it, or it ends up far under the last place it stood on the NavMesh
    /// with no NavMesh near. Other mods may have their own fall rescue (a return within a fraction of a second); this is the
    /// last one, so it waits longer than such a rescue takes, and gives up on a bot after a few rescues in a short time.
    /// </summary>
    internal static class OutOfMapPolicy
    {
        internal const float TickSeconds = 0.1f;
        internal const float GoodEverySeconds = 0.5f;
        internal const float GoodNavMeshMetres = 0.5f;   // a grounded body this close to the NavMesh stands in a good place
        internal const float NoFloorSeconds = 1.5f;      // in the air this long with nothing below: the faster rescues had their turn
        internal const float FloorProbeMetres = 100f;
        internal const float BelowGoodMetres = 10f;
        internal const float BelowGoodSeconds = 2f;
        internal const float NearNavMeshMetres = 3f;
        internal const float GoodMaxAgeSeconds = 120f;
        internal const float GoodSnapMetres = 2f;
        internal const float NearSnapMetres = 20f;
        internal const int WindowMax = 3;
        internal const float WindowSeconds = 60f;

        internal const string NoFloor = "noFloor";
        internal const string BelowWorld = "belowWorld";
        internal const string FromGood = "lastGood";
        internal const string FromNear = "nearest";
        internal const string ReturnedWhy = "returned";   // RC225: a fall another mover put back before this rescue's turn

        // RC225: a fall someone else put back. A faster rescue returns a falling body within a fraction of a second, well
        // before NoFloorSeconds, so this rescue never saw those falls and their holes were never cut (raid 20261205-170032:
        // the fall spots stayed empty in every raid since they were added). A fall starts when a body that stopped standing
        // goes down with no ground below it; it was put back when, within ReturnWindowSeconds, it is higher again by
        // ReturnRiseMetres on the NavMesh - a falling body cannot rise, whoever moved it.
        internal const float FallStartSeconds = 0.1f;
        internal const float DescendMetres = 0.01f;
        internal const float ReturnWindowSeconds = 3f;
        internal const float ReturnRiseMetres = 0.15f;
        internal const float ReturnNavMeshMetres = 1f;
        internal const int MaxReturnedEvents = 40;

        /// <summary>A body is watched while it is a living bot, awake (a body put to sleep is moved by whoever put it to sleep) and not held by a crossing.</summary>
        internal static bool Watched(bool ai, bool dead, bool bodyActive, bool held) => ai && !dead && bodyActive && !held;

        /// <summary>
        /// Why the body left the map, or null. <paramref name="airborne"/>: seconds since it last stood on something;
        /// <paramref name="floorBelow"/>: the game's ground layers below it within <see cref="FloorProbeMetres"/>;
        /// <paramref name="belowGood"/>: metres under its last good place (NaN without one); <paramref name="belowFor"/>: seconds it
        /// has been that far under; <paramref name="navMeshNear"/>: NavMesh within <see cref="NearNavMeshMetres"/>.
        /// </summary>
        internal static string Why(bool grounded, float airborne, bool floorBelow, float belowGood, float belowFor, bool navMeshNear)
        {
            if (!grounded && airborne >= NoFloorSeconds && !floorBelow) return NoFloor;
            if (!float.IsNaN(belowGood) && belowGood >= BelowGoodMetres && belowFor >= BelowGoodSeconds && !navMeshNear) return BelowWorld;
            return null;
        }

        /// <summary>Another rescue is allowed while the bot had fewer than <see cref="WindowMax"/> in the last <see cref="WindowSeconds"/>.</summary>
        internal static bool Allowed(IList<float> rescueTimes, float now)
        {
            int n = 0;
            if (rescueTimes != null)
                foreach (float t in rescueTimes) if (now - t <= WindowSeconds) n++;
            return n < WindowMax;
        }

        /// <summary>RC225: a fall begins: off the ground a little while and going down (the floor below is probed after this).</summary>
        internal static bool FallStart(bool grounded, float airborne, float prevY, float y)
            => !grounded && airborne >= FallStartSeconds && !float.IsNaN(prevY) && y < prevY - DescendMetres;

        /// <summary>
        /// RC225: a body that began to fall was put back by someone: within the window, higher than the lowest point of the fall
        /// by <see cref="ReturnRiseMetres"/>, with NavMesh within <see cref="ReturnNavMeshMetres"/>.
        /// </summary>
        internal static bool Returned(float sinceFall, float rise, bool navMeshNear)
            => sinceFall >= 0f && sinceFall <= ReturnWindowSeconds && rise >= ReturnRiseMetres && navMeshNear;

        /// <summary>RC225: a fall is over without a return: it landed (standing, not higher) or the window passed.</summary>
        internal static bool FallOver(bool grounded, float sinceFall, float rise)
            => sinceFall > ReturnWindowSeconds || grounded && rise < ReturnRiseMetres;

        internal static bool WriteReturned(int written) => written < MaxReturnedEvents;

        /// <summary>The last good place is the target while it is recent enough.</summary>
        internal static bool UseGood(bool hasGood, float age) => hasGood && age >= 0f && age <= GoodMaxAgeSeconds;
    }

    /// <summary>
    /// RC219: the last rescue for a bot body that fell out of the map. Every awake AI body is watched ten times a second: its last
    /// good place (grounded, on the NavMesh) is kept every half second; a body that left the map (<see cref="OutOfMapPolicy.Why"/>)
    /// is teleported back to that place, or to the nearest NavMesh, the way Bot Traversal's own teleports go (BotMover, then
    /// re-anchored). Only the game's own data is read (ground state, its ground layers, the NavMesh), so it does not depend on
    /// any movement mod. A body Bot Traversal holds is its crossing's business; a sleeping body is left to whoever moves it.
    /// </summary>
    internal static class OutOfMapRescue
    {
        private sealed class Body
        {
            public Vector3 Good;
            public bool HasGood;
            public float GoodAt = float.NegativeInfinity;
            public float NextGood;
            public float LastGrounded = float.NaN;
            public float BelowSince = float.NaN;
            public readonly List<float> Rescues = new List<float>();
            public bool GaveUpLogged;
            public float PrevY = float.NaN;                 // RC225
            public bool Falling;
            public float FallAt, FallLowY;
            public Vector3 FallFrom, FallGood;
            public bool FallGoodKnown;
        }

        private static readonly Dictionary<string, Body> Bodies = new Dictionary<string, Body>(StringComparer.Ordinal);
        private static float nextTick;
        internal static int Rescues, FromGood, FromNear, Misses, GaveUps, Errors, Candidates;
        internal static int FallStarts, Returned, ReturnedExits, ReturnedEvents;   // RC225
        internal static readonly Dictionary<string, int> ByWhy = new Dictionary<string, int>(StringComparer.Ordinal);

        private static int PlainAreas => NavMesh.AllAreas & ~global::BotTraversal.CoreV2.Topology.LinkRules.AllAreasMask;

        /// <summary>Called every raid frame on the side that drives the bots; works ten times a second.</summary>
        internal static void Tick(GameWorld world)
        {
            if (world == null) return;
            float now = Time.time;
            FallSpots.Tick(now);   // RC220: the start cuts and the checks after each cut
            if (now < nextTick) return;
            nextTick = now + OutOfMapPolicy.TickSeconds;
            var players = world.AllAlivePlayersList;
            if (players == null) return;
            foreach (Player player in players)
            {
                try { Watch(player, now); }
                catch (Exception e) { if (Errors++ < 3) V2Log.Warning("[BT] RC219 out-of-map watch: " + e.Message); }
            }
        }

        private static void Watch(Player player, float now)
        {
            if (player == null || !player.IsAI) return;
            BotOwner bot = player.AIData?.BotOwner;
            if (bot == null || string.IsNullOrEmpty(bot.ProfileId)) return;
            if (!Bodies.TryGetValue(bot.ProfileId, out Body b)) Bodies[bot.ProfileId] = b = new Body();
            bool active = player.gameObject != null && player.gameObject.activeInHierarchy;
            if (!OutOfMapPolicy.Watched(true, bot.IsDead, active, AgentHost.HoldsBody(bot)))
            {
                b.LastGrounded = float.NaN; b.BelowSince = float.NaN;   // a watch starts afresh after a crossing or a sleep
                b.PrevY = float.NaN; b.Falling = false;   // RC225
                return;
            }
            MovementContext mc = player.MovementContext;
            if (mc == null) return;
            Vector3 pos = player.Position;
            if (!Finite(pos)) return;

            bool grounded = mc.IsGrounded;
            if (grounded || float.IsNaN(b.LastGrounded)) b.LastGrounded = now;
            if (grounded && now >= b.NextGood)
            {
                b.NextGood = now + OutOfMapPolicy.GoodEverySeconds;
                if (NavMesh.SamplePosition(pos, out NavMeshHit h, OutOfMapPolicy.GoodNavMeshMetres, PlainAreas)) { b.Good = h.position; b.HasGood = true; b.GoodAt = now; }
            }
            float airborne = now - b.LastGrounded;
            float prevY = b.PrevY;
            b.PrevY = pos.y;
            WatchFall(bot, b, mc, pos, grounded, airborne, prevY, now);   // RC225: falls someone else put back
            float belowGood = b.HasGood ? b.Good.y - pos.y : float.NaN;
            if (!float.IsNaN(belowGood) && belowGood >= OutOfMapPolicy.BelowGoodMetres) { if (float.IsNaN(b.BelowSince)) b.BelowSince = now; }
            else b.BelowSince = float.NaN;
            float belowFor = float.IsNaN(b.BelowSince) ? 0f : now - b.BelowSince;

            bool airLong = !grounded && airborne >= OutOfMapPolicy.NoFloorSeconds;
            bool deep = belowFor >= OutOfMapPolicy.BelowGoodSeconds;
            if (!airLong && !deep) return;   // the probes below only for a candidate
            Candidates++;
            bool floorBelow = !airLong || FloorBelow(mc, pos);
            bool navMeshNear = !deep || NavMesh.SamplePosition(pos, out _, OutOfMapPolicy.NearNavMeshMetres, PlainAreas);
            string why = OutOfMapPolicy.Why(grounded, airborne, floorBelow, belowGood, belowFor, navMeshNear);
            if (why == null) return;
            Rescue(bot, b, pos, why, airborne, belowGood, now);
        }

        /// <summary>
        /// RC225: a fall that another mover put back before this rescue's turn still marks a hole: its exit (from the last good
        /// place before the fall toward where the fall began) goes to the fall spots like a rescue's own.
        /// </summary>
        private static void WatchFall(BotOwner bot, Body b, MovementContext mc, Vector3 pos, bool grounded, float airborne, float prevY, float now)
        {
            if (b.Falling)
            {
                float since = now - b.FallAt;
                float rise = pos.y - b.FallLowY;
                if (rise >= OutOfMapPolicy.ReturnRiseMetres && since <= OutOfMapPolicy.ReturnWindowSeconds)
                {
                    bool near = NavMesh.SamplePosition(pos, out _, OutOfMapPolicy.ReturnNavMeshMetres, PlainAreas);
                    if (OutOfMapPolicy.Returned(since, rise, near)) { NoteReturned(bot, b, pos, since, rise); return; }
                }
                if (OutOfMapPolicy.FallOver(grounded, since, rise)) { b.Falling = false; return; }
                if (pos.y < b.FallLowY) b.FallLowY = pos.y;
                return;
            }
            if (!OutOfMapPolicy.FallStart(grounded, airborne, prevY, pos.y)) return;
            if (FloorBelow(mc, pos)) return;
            b.Falling = true; b.FallAt = now; b.FallLowY = pos.y; b.FallFrom = pos;
            b.FallGoodKnown = OutOfMapPolicy.UseGood(b.HasGood, now - b.GoodAt);
            b.FallGood = b.Good;
            FallStarts++;
        }

        private static void NoteReturned(BotOwner bot, Body b, Vector3 pos, float since, float rise)
        {
            b.Falling = false;
            Returned++;
            ByWhy[OutOfMapPolicy.ReturnedWhy] = (ByWhy.TryGetValue(OutOfMapPolicy.ReturnedWhy, out int k) ? k : 0) + 1;
            Vector3 exit = default;
            if (b.FallGoodKnown)
            {
                exit = ExitPoint(b.FallGood, b.FallFrom);
                FallSpots.NoteExit(bot, exit, OutOfMapPolicy.ReturnedWhy);
                ReturnedExits++;
            }
            if (!OutOfMapPolicy.WriteReturned(ReturnedEvents)) return;
            ReturnedEvents++;
            V2Log.Info("[BT] RC225 fall put back by another mover: " + Name(bot) + " fell at " + b.FallFrom.ToString("F1") + ", back at " + pos.ToString("F1") +
                       " after " + since.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " s" + (b.FallGoodKnown ? "; exit " + exit.ToString("F1") + " noted" : "; no recent good place, no exit"));
            V2Log.Event("v2.outOfMap.returned", bot, new
            {
                from = V(b.FallFrom), to = V(pos), seconds = Math.Round(since, 2), rise = Math.Round(rise, 2),
                exit = b.FallGoodKnown ? V(exit) : null, good = b.FallGoodKnown ? V(b.FallGood) : null
            });
        }

        /// <summary>
        /// RC220: the NavMesh point where the body left it: the edge met going from its last good place toward the point above
        /// where it is now; with no edge in between (the NavMesh goes on over the hole) that point itself on the NavMesh.
        /// </summary>
        private static Vector3 ExitPoint(Vector3 good, Vector3 pos)
        {
            Vector3 target = new Vector3(pos.x, good.y, pos.z);
            if (NavMesh.Raycast(good, target, out NavMeshHit hit, NavMesh.AllAreas)) return hit.position;
            if (NavMesh.SamplePosition(target, out hit, 1f, NavMesh.AllAreas)) return hit.position;
            return good;
        }

        private static bool FloorBelow(MovementContext mc, Vector3 pos)
        {
            int mask = mc.GroundMask;
            if (mask == 0) return true;   // nothing can be judged without the game's ground layers
            return Physics.Raycast(pos + Vector3.up * 0.2f, Vector3.down, OutOfMapPolicy.FloorProbeMetres + 0.2f, mask, QueryTriggerInteraction.Ignore);
        }

        private static void Rescue(BotOwner bot, Body b, Vector3 pos, string why, float airborne, float belowGood, float now)
        {
            if (!OutOfMapPolicy.Allowed(b.Rescues, now))
            {
                if (!b.GaveUpLogged)
                {
                    b.GaveUpLogged = true; GaveUps++;
                    V2Log.Warning("[BT] RC219 out-of-map rescue: " + Name(bot) + " left the map again (" + why + ") after " + OutOfMapPolicy.WindowMax + " rescues within " + OutOfMapPolicy.WindowSeconds + " s; left alone until the oldest is " + OutOfMapPolicy.WindowSeconds + " s old.");
                    V2Log.Event("v2.outOfMap.gaveUp", bot, new { why, at = V(pos), rescues = b.Rescues.Count });
                }
                return;
            }
            // RC220: where the body left the NavMesh (from its last good place toward where it is now), before it is moved
            bool exitKnown = OutOfMapPolicy.UseGood(b.HasGood, now - b.GoodAt);
            Vector3 exit = exitKnown ? ExitPoint(b.Good, pos) : default;
            Vector3 to; string source;
            if (OutOfMapPolicy.UseGood(b.HasGood, now - b.GoodAt) && NavMesh.SamplePosition(b.Good, out NavMeshHit g, OutOfMapPolicy.GoodSnapMetres, PlainAreas)) { to = g.position; source = OutOfMapPolicy.FromGood; }
            else if (NavMesh.SamplePosition(pos, out NavMeshHit n, OutOfMapPolicy.NearSnapMetres, PlainAreas)) { to = n.position; source = OutOfMapPolicy.FromNear; }
            else
            {
                b.Rescues.Add(now); Misses++;   // counted like a rescue, so a body with no NavMesh in reach is not probed every tick
                V2Log.Event("v2.outOfMap.miss", bot, new { why, at = V(pos), hasGood = b.HasGood });
                return;
            }
            using (TeleportGuard.Own())   // Bot Traversal's own teleport, the way AgentRecovery's goes
            using (HeldBodyGuard.Own())
            {
                PitFollowers.BeginTeleportGrace(bot, to);
                bot.Mover.Teleport(to);
            }
            BotMoverAdapter.Relink(bot, out _);
            if (exitKnown) FallSpots.NoteExit(bot, exit, why);   // RC220: the hole is cut out of the NavMesh, so no route leads there again
            b.Rescues.Add(now); b.LastGrounded = now; b.BelowSince = float.NaN; b.GaveUpLogged = false;
            b.Falling = false; b.PrevY = float.NaN;   // RC225: this rescue's own teleport is not someone else's return
            Rescues++;
            if (source == OutOfMapPolicy.FromGood) FromGood++; else FromNear++;
            ByWhy[why] = (ByWhy.TryGetValue(why, out int k) ? k : 0) + 1;
            V2Log.Info("[BT] RC219 out-of-map rescue: " + Name(bot) + " " + why + " at " + pos.ToString("F1") + " -> " + source + " " + to.ToString("F1"));
            V2Log.Event("v2.outOfMap.rescue", bot, new
            {
                why, source, from = V(pos), to = V(to), airborne = Math.Round(airborne, 2),
                belowGood = float.IsNaN(belowGood) ? (double?)null : Math.Round(belowGood, 2), count = b.Rescues.Count
            });
        }

        internal static void ResetRaid()
        {
            Bodies.Clear(); ByWhy.Clear();
            Rescues = FromGood = FromNear = Misses = GaveUps = Errors = Candidates = 0;
            FallStarts = Returned = ReturnedExits = ReturnedEvents = 0;   // RC225
            nextTick = 0f;
        }

        internal static object Summary() => new
        {
            watched = Bodies.Count, candidates = Candidates, rescues = Rescues, fromGood = FromGood, fromNear = FromNear,
            misses = Misses, gaveUps = GaveUps, errors = Errors, byWhy = new Dictionary<string, int>(ByWhy)
        };

        /// <summary>RC225: falls begun, those another mover put back, the exits they gave the fall spots.</summary>
        internal static object ReturnedSummary() => new { fallStarts = FallStarts, returned = Returned, exits = ReturnedExits, events = ReturnedEvents };

        private static string Name(BotOwner bot) { try { return bot.Profile?.Nickname ?? bot.ProfileId; } catch { return bot?.ProfileId; } }
        private static bool Finite(Vector3 p) => !(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.x) || float.IsInfinity(p.y) || float.IsInfinity(p.z));
        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
