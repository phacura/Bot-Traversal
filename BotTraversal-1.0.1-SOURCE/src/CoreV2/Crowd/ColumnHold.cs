#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC265: a follower waits behind a teammate standing on its way in a narrow place (<see cref="ColumnPolicy"/>). Runs with the
    /// collision yield's evaluation (every 0.1 s per follower, before the yields are decided): the way is the mover's remaining path; while a follower waits its
    /// way is the one it had when it stopped. Starting to wait stops the mover; while it waits, a destination write of its own
    /// follow that ends nearer the player is refused (<see cref="CrowdWriteGuard"/>), and a follow way that runs through a
    /// teammate in a narrow place is refused before it starts. A teammate never yields to a follower waiting behind it.
    /// RC266 (raid 20261213-171742: the player stood on a stairwell's top landing by the door; a follower walked up the flight
    /// into him every 1 - 2 s, was pushed back by a yield and sent up again by his own follow): the player is the front of the
    /// line too - a follower waits 1.6 m before him in a narrow place, never walks through him (no 4 s limit: the player is
    /// the one the line follows).
    /// </summary>
    internal static class ColumnHold
    {
        private sealed class State
        {
            internal BotOwner Bot;
            internal bool Held, StopPending;
            internal string Behind, BehindName;
            internal bool BehindPlayer;   // RC266
            internal float Since, Gap, NextCheckAt;
            internal float[] Xs = new float[0], Ys = new float[0], Zs = new float[0];
            internal int Count;
            internal readonly Dictionary<string, float> PairPausedUntil = new Dictionary<string, float>(StringComparer.Ordinal);
        }

        private static readonly Dictionary<string, State> States = new Dictionary<string, State>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> ReleaseReasons = new Dictionary<string, int>(StringComparer.Ordinal);
        private static List<BotOwner> team;
        private static Player leader;
        private static readonly List<Vector3> WayBuffer = new List<Vector3>(16);

        internal static int Holds, FromWays, WaysRefused, WritesRefused, YieldsSkipped, Stops, OpenSkips;
        internal static int PlayerHolds;   // RC266: waits before the player
        internal static float HeldSeconds, LongestHold;

        internal static void ResetRaid()
        {
            States.Clear();
            ReleaseReasons.Clear();
            team = null; leader = null;
            Holds = FromWays = WaysRefused = WritesRefused = YieldsSkipped = Stops = OpenSkips = PlayerHolds = 0;
            HeldSeconds = LongestHold = 0f;
        }

        internal static object Summary() => new
        {
            holds = Holds, playerHolds = PlayerHolds, fromWays = FromWays, waysRefused = WaysRefused, writesRefused = WritesRefused, yieldsSkipped = YieldsSkipped,
            stops = Stops, openSkips = OpenSkips, heldSeconds = Math.Round(HeldSeconds, 1), longest = Math.Round(LongestHold, 1),
            releases = new Dictionary<string, int>(ReleaseReasons), holding = HoldingCount()
        };

        private static int HoldingCount()
        {
            int n = 0;
            foreach (var s in States.Values) if (s.Held) n++;
            return n;
        }

        internal static bool IsHeld(BotOwner bot)
            => bot != null && States.Count > 0 && States.TryGetValue(bot.ProfileId ?? string.Empty, out State s) && s.Held;

        /// <summary>The follower <paramref name="waiting"/> waits behind <paramref name="ahead"/>.</summary>
        internal static bool WaitsBehind(BotOwner waiting, BotOwner ahead)
            => waiting != null && ahead != null && States.Count > 0 && States.TryGetValue(waiting.ProfileId ?? string.Empty, out State s) &&
               s.Held && string.Equals(s.Behind, ahead.ProfileId, StringComparison.Ordinal);

        /// <summary>A teammate does not yield to a follower that waits behind it (YieldController).</summary>
        internal static bool SkipsYield(BotOwner self, BotOwner other)
        {
            if (!WaitsBehind(other, self)) return false;
            YieldsSkipped++;
            return true;
        }

        /// <summary>Something else moves the follower now (a yield, a crossing): it no longer waits.</summary>
        internal static void End(BotOwner bot, string reason)
        {
            if (bot == null || !States.TryGetValue(bot.ProfileId ?? string.Empty, out State s) || !s.Held) return;
            Release(s, reason, Time.time);
        }

        internal static void EndAll(string reason)
        {
            if (States.Count == 0) return;
            float now = Time.time;
            foreach (State s in States.Values) if (s.Held) Release(s, reason, now);
        }

        internal static void Tick(List<BotOwner> followers, Player player, float now)
        {
            team = followers;
            leader = player;
            if (followers == null || player == null) return;
            for (int i = 0; i < followers.Count; i++)
            {
                BotOwner bot = followers[i];
                if (bot == null || string.IsNullOrEmpty(bot.ProfileId)) continue;
                State s = Get(bot);
                if (s.StopPending) StopNow(s);
                if (now < s.NextCheckAt) continue;
                s.NextCheckAt = now + ColumnPolicy.CheckSeconds;
                try { Check(s, now); } catch (Exception ex) { V2Log.Warning("[BT] column hold: " + ex.Message); if (s.Held) Release(s, "error", now); }
            }
        }

        private static State Get(BotOwner bot)
        {
            if (!States.TryGetValue(bot.ProfileId, out State s)) { s = new State(); States[bot.ProfileId] = s; }
            s.Bot = bot;
            return s;
        }

        private static void Check(State s, float now)
        {
            BotOwner bot = s.Bot;
            string why = "dead";
            if (bot.IsDead || !YieldReadiness.Eligibility(bot, out _, out why) || YieldController.IsYielding(bot))
            {
                if (s.Held) Release(s, bot.IsDead ? "dead" : YieldController.IsYielding(bot) ? "yield" : "busy:" + why, now);
                return;
            }
            Vector3 body = bot.Position;
            bool moving = bot.Mover != null && bot.Mover.HasPathAndNoComplete;
            if (moving && global::BotTraversal.CoreV2.Routing.BotMoverAdapter.TryGetPath(bot, out _, out Vector3[] corners, out int index))
            {
                WayBuffer.Clear();
                WayBuffer.Add(body);
                for (int c = Mathf.Clamp(index, 0, corners.Length - 1); c < corners.Length; c++) WayBuffer.Add(corners[c]);
                Keep(s, WayBuffer);
            }
            else if (!s.Held) return;   // standing and not waiting: nothing walks it into anyone
            else if (s.Count > 0) { s.Xs[0] = body.x; s.Ys[0] = body.y; s.Zs[0] = body.z; }
            Player self = bot.GetPlayer;
            Vector3 v = self != null ? self.Velocity : Vector3.zero;
            float selfSpeed = new Vector2(v.x, v.z).magnitude;
            string decision = Evaluate(s, bot, selfSpeed, now, out Ahead ahead, out float gap, out bool narrow);
            if (decision == null || decision == ColumnPolicy.Keep) { if (s.Held) s.Gap = gap; return; }
            if (decision == ColumnPolicy.Hold) { Begin(s, ahead, gap, narrow, "path", now, stop: moving); return; }
            Release(s, decision, now);
            if (decision == ColumnPolicy.ReleaseTimeout && s.Behind != null) s.PairPausedUntil[s.Behind] = now + ColumnPolicy.PairPauseSeconds;
        }

        private static void Keep(State s, List<Vector3> way)
        {
            if (s.Xs.Length < way.Count) { s.Xs = new float[way.Count]; s.Ys = new float[way.Count]; s.Zs = new float[way.Count]; }
            for (int i = 0; i < way.Count; i++) { s.Xs[i] = way[i].x; s.Ys[i] = way[i].y; s.Zs[i] = way[i].z; }
            s.Count = way.Count;
        }

        /// <summary>RC266: who stands ahead on the way - a teammate or the player.</summary>
        private struct Ahead
        {
            internal string Id, Name;
            internal bool Player;
            internal Vector3 Position;
            internal bool Found => Id != null;
        }

        /// <summary>The nearest teammate (or the player, RC266) on the way ahead and what the rule says about it.</summary>
        private static string Evaluate(State s, BotOwner bot, float selfSpeed, float now, out Ahead ahead, out float gap, out bool narrow)
        {
            ahead = default(Ahead); gap = float.NaN; narrow = false;
            float awaySpeed = float.NaN, dirX = 0f, dirZ = 0f, slope = 0f;
            if (team != null)
            {
                for (int i = 0; i < team.Count; i++)
                {
                    BotOwner other = team[i];
                    if (other == null || ReferenceEquals(other, bot) || other.IsDead || string.IsNullOrEmpty(other.ProfileId)) continue;
                    if (s.PairPausedUntil.TryGetValue(other.ProfileId, out float until) && now < until) continue;
                    // a teammate that itself waits behind this follower: a meeting, never two waiting for each other
                    if (States.TryGetValue(other.ProfileId, out State os) && os.Held && string.Equals(os.Behind, bot.ProfileId, StringComparison.Ordinal)) continue;
                    Vector3 p = other.Position;
                    if (!ColumnPolicy.Project(s.Xs, s.Ys, s.Zs, s.Count, p.x, p.y, p.z, out float along, out float lateral, out float dx, out float dz, out float sl)) continue;
                    if (!ColumnPolicy.OnWayAhead(along, lateral)) continue;
                    if (ahead.Found && along >= gap) continue;
                    ahead = new Ahead { Id = other.ProfileId, Name = other.Profile?.Nickname, Player = false, Position = p };
                    gap = along; dirX = dx; dirZ = dz; slope = sl;
                    Vector3 ov = other.GetPlayer != null ? other.GetPlayer.Velocity : Vector3.zero;
                    awaySpeed = ov.x * dx + ov.z * dz;
                }
            }
            // RC266: the player is the front of the line - a follower's way that runs into or through him waits before him
            if (leader != null && !string.IsNullOrEmpty(leader.ProfileId))
            {
                Vector3 p = leader.Position;
                if (ColumnPolicy.Project(s.Xs, s.Ys, s.Zs, s.Count, p.x, p.y, p.z, out float along, out float lateral, out float dx, out float dz, out float sl) &&
                    ColumnPolicy.OnWayAhead(along, lateral) && (!ahead.Found || along < gap))
                {
                    ahead = new Ahead { Id = leader.ProfileId, Name = ColumnPolicy.PlayerName, Player = true, Position = p };
                    gap = along; dirX = dx; dirZ = dz; slope = sl;
                    Vector3 pv = leader.Velocity;
                    awaySpeed = pv.x * dx + pv.z * dz;
                }
            }
            if (s.Held && ahead.Found && !string.Equals(ahead.Id, s.Behind, StringComparison.Ordinal))
            {
                s.Behind = ahead.Id; s.BehindName = ahead.Name; s.BehindPlayer = ahead.Player;   // the line in front changed: wait behind the nearer one
            }
            if (ahead.Found)
            {
                Vector3 p = ahead.Position;
                float edge = NavMesh.FindClosestEdge(p, out NavMeshHit hit, NavMesh.AllAreas) ? hit.distance : float.NaN;
                bool flight = YieldStepPolicy.Flight(slope, 1f) ||
                              YieldController.OnFlightAt(p, new Vector3(dirX, 0f, dirZ));
                narrow = ColumnPolicy.Narrow(edge, flight);
            }
            bool leaderMoving = global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.LeaderSpeed >= global::BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy.LeaderMovingSpeed;
            // RC266: no time limit behind the player (he is the one the line follows, nobody needs past him)
            string decision = ColumnPolicy.Decide(s.Held, ahead.Found, gap, awaySpeed, narrow, selfSpeed, s.Held ? now - s.Since : 0f, leaderMoving && !ahead.Player);
            if (!s.Held && ahead.Found && !narrow && gap <= ColumnPolicy.HoldGapFor(selfSpeed)) OpenSkips++;
            return decision;
        }

        private static void Begin(State s, Ahead ahead, float gap, bool narrow, string from, float now, bool stop)
        {
            s.Held = true; s.Since = now; s.Gap = gap;
            s.Behind = ahead.Id; s.BehindName = ahead.Name; s.BehindPlayer = ahead.Player;
            Holds++;
            if (ahead.Player) PlayerHolds++;
            if (from == "way") FromWays++;
            s.StopPending = stop;
            if (stop) StopNow(s);
            Vector3 b = s.Bot.Position;
            V2Log.Event("v2.column.hold", s.Bot, new
            {
                behind = s.BehindName, gap = Math.Round(gap, 2), narrow, from,
                at = new[] { Math.Round(b.x, 2), Math.Round(b.y, 2), Math.Round(b.z, 2) },
                leader = leader != null ? Math.Round(Vector3.Distance(b, leader.Position), 1) : -1.0,
                way = s.Count
            });
        }

        private static void StopNow(State s)
        {
            s.StopPending = false;
            BotOwner bot = s.Bot;
            if (bot?.Mover == null || !bot.Mover.HasPathAndNoComplete) return;
            if (!MovementWriters.TryEnterFollow(bot, ColumnPolicy.HoldReason, out IDisposable scope, out _)) return;
            using (scope) MovementWriters.StopMover(bot);
            Stops++;
        }

        private static void Release(State s, string reason, float now)
        {
            if (!s.Held) return;
            float seconds = now - s.Since;
            s.Held = false; s.StopPending = false;
            HeldSeconds += seconds;
            if (seconds > LongestHold) LongestHold = seconds;
            string head = reason != null && reason.IndexOf(':') > 0 ? reason.Substring(0, reason.IndexOf(':')) : reason ?? "unknown";
            ReleaseReasons[head] = ReleaseReasons.TryGetValue(head, out int n) ? n + 1 : 1;
            V2Log.Event("v2.column.release", s.Bot, new { reason, behind = s.BehindName, seconds = Math.Round(seconds, 2), gap = Math.Round(s.Gap, 2) });
        }

        /// <summary>
        /// CrowdWriteGuard: a destination write (or a follow way) of a follower's own follow. Refused while it waits when it ends
        /// nearer the player; else refused (and the follower starts to wait) when the way runs through a teammate standing within
        /// the gap in a narrow place.
        /// </summary>
        internal static bool RefusesWrite(BotOwner bot, Vector3? destination, Vector3[] way)
        {
            if (bot == null || leader == null || team == null || string.IsNullOrEmpty(bot.ProfileId)) return false;
            State s = Get(bot);
            Vector3 body = bot.Position, p = leader.Position;
            if (s.Held)
            {
                if (!destination.HasValue) return false;
                Vector3 d = destination.Value;
                if (!ColumnPolicy.RefusesApproach(new Vector2(p.x - body.x, p.z - body.z).magnitude, new Vector2(p.x - d.x, p.z - d.z).magnitude)) return false;
                WritesRefused++;
                return true;
            }
            WayBuffer.Clear();
            WayBuffer.Add(body);
            if (way != null && way.Length > 0) WayBuffer.AddRange(way);
            else if (destination.HasValue) WayBuffer.Add(destination.Value);
            else return false;
            Keep(s, WayBuffer);
            float now = Time.time;
            if (!YieldReadiness.Eligibility(bot, out _, out _) || YieldController.IsYielding(bot)) return false;
            Player self = bot.GetPlayer;
            Vector3 v = self != null ? self.Velocity : Vector3.zero;
            string decision = Evaluate(s, bot, new Vector2(v.x, v.z).magnitude, now, out Ahead ahead, out float gap, out bool narrow);
            if (decision != ColumnPolicy.Hold) return false;
            Begin(s, ahead, gap, narrow, "way", now, stop: false);
            s.StopPending = bot.Mover != null && bot.Mover.HasPathAndNoComplete;   // an older path: stopped on the next tick, not inside this write
            WaysRefused++;
            return true;
        }
    }
}
