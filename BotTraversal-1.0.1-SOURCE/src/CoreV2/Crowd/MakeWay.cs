#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC250 host of <see cref="MakeWayPolicy"/>. A waiting agent reports the teammate that occupies its staging point
    /// (<see cref="Note"/>); each frame the teammates the trail driver ticks are checked and one is walked a short step
    /// aside with Bot Traversal's own movement lease. During the step the body counts as held (<see cref="Holds"/>): the
    /// other movers' writes to it are skipped as for a crossing, so its own logic cannot pull it back mid-step.
    /// </summary>
    internal static class MakeWay
    {
        private sealed class Need
        {
            internal BotOwner Waiter;
            internal int EdgeId;
            internal string Kind;
            internal Vector3 Staging, Settle, WaiterAt;
            internal float OccupiedSeconds, At;
        }

        private sealed class Step
        {
            internal BotOwner Bot;
            internal MotionLease Lease;
            internal Vector3 From, To, Staging;
            internal int EdgeId;
            internal string Kind, Logic, Waiter;
            internal float Since, ProgressAt, Best;
        }

        private sealed class Watch
        {
            internal BotOwner Bot;
            internal Vector3 Staging;
            internal int EdgeId;
            internal float EndedAt;
        }

        private static readonly object Owner = new object();
        private static readonly Dictionary<string, Need> Needs = new Dictionary<string, Need>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Step> Steps = new Dictionary<string, Step>(StringComparer.Ordinal);
        private static readonly Dictionary<string, float> LastMoveAt = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly List<Watch> Watches = new List<Watch>();
        private static readonly List<string> Done = new List<string>();
        private static readonly Dictionary<string, int> Ends = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static int Moves, NoSpot, LeaseRefused, Returned, NotReturned;

        private static int PlainAreas => NavMesh.AllAreas & ~LinkRules.AllAreasMask;

        /// <summary>A make-way step holds this body now (the other movers' writes are skipped).</summary>
        internal static bool Holds(BotOwner bot) => Steps.Count > 0 && bot?.ProfileId != null && Steps.ContainsKey(bot.ProfileId);

        /// <summary>Any make-way step is under way.</summary>
        internal static bool Active => Steps.Count > 0;

        internal static void ResetRaid()
        {
            foreach (var kv in Steps) { try { AgentHost.Suppress(kv.Value.Bot, false); } catch { } }
            Needs.Clear(); Steps.Clear(); LastMoveAt.Clear(); Watches.Clear(); Ends.Clear();
            Moves = NoSpot = LeaseRefused = Returned = NotReturned = 0;
        }

        /// <summary>A waiting agent: the body <paramref name="occupierId"/> stands on its staging point.</summary>
        internal static void Note(string occupierId, BotOwner waiter, int edgeId, string kind, Vector3 staging, Vector3 settle, float occupiedSeconds, float now)
        {
            if (string.IsNullOrEmpty(occupierId) || waiter == null) return;
            if (!Needs.TryGetValue(occupierId, out Need n)) { n = new Need(); Needs[occupierId] = n; }
            n.Waiter = waiter; n.EdgeId = edgeId; n.Kind = kind; n.Staging = staging; n.Settle = settle;
            n.WaiterAt = waiter.Position; n.OccupiedSeconds = occupiedSeconds; n.At = now;
        }

        internal static void Tick(List<BotOwner> followers, float now)
        {
            try
            {
                if (Steps.Count > 0) TickSteps(now);
                if (Watches.Count > 0) TickWatches(now);
                if (Needs.Count == 0 || followers == null) return;
                for (int i = 0; i < followers.Count; i++)
                {
                    BotOwner bot = followers[i];
                    string id = bot?.ProfileId;
                    if (id == null || bot.IsDead || !Needs.TryGetValue(id, out Need need) || now - need.At > MakeWayPolicy.NeedFreshSeconds || Steps.ContainsKey(id)) continue;
                    float since = LastMoveAt.TryGetValue(id, out float last) ? now - last : float.PositiveInfinity;
                    bool held = AgentHost.HoldsBody(bot) || MotionDriver.IsLeased(bot);   // a BT staging route alone holds no body (the own logic may drive it)
                    if (!MakeWayPolicy.Moves(PitTrailDriver.Tracks(bot), PitTrailDriver.Fighting(bot, now), held, need.OccupiedSeconds, since)) continue;
                    Begin(bot, need, now);
                }
                Done.Clear();
                foreach (var kv in Needs) if (now - kv.Value.At > 2f) Done.Add(kv.Key);
                foreach (string id in Done) Needs.Remove(id);
            }
            catch (Exception ex) { V2Log.Warning("[BT] make way: " + ex.Message); }
        }

        private static void Begin(BotOwner bot, Need need, float now)
        {
            LastMoveAt[bot.ProfileId] = now;   // one try per cooldown, a refused one too
            Vector3 body = bot.Position;
            string logic = OwnLogic.Of(bot);
            if (!Spot(body, need, out Vector3 to, out float room))
            {
                NoSpot++;
                V2Log.Event("v2.pit.makeWay", bot, new { phase = "noSpot", edgeId = need.EdgeId, kind = need.Kind, waiter = need.Waiter?.Profile?.Info?.Nickname, logic, occupied = Math.Round(need.OccupiedSeconds, 1) });
                return;
            }
            if (!MotionDriver.TryAcquire(bot, Owner, out MotionLease lease))
            {
                LeaseRefused++;
                V2Log.Event("v2.pit.makeWay", bot, new { phase = "leaseRefused", edgeId = need.EdgeId, kind = need.Kind, logic });
                return;
            }
            AgentHost.Suppress(bot, true);   // the mover's own output paused for the step
            var s = new Step
            {
                Bot = bot, Lease = lease, From = body, To = to, Staging = need.Staging, EdgeId = need.EdgeId, Kind = need.Kind, Logic = logic,
                Waiter = need.Waiter?.Profile?.Info?.Nickname, Since = now, ProgressAt = now, Best = Planar(body, to)
            };
            Steps[bot.ProfileId] = s;
            Moves++;
            V2Log.Event("v2.pit.makeWay", bot, new
            {
                phase = "start", edgeId = need.EdgeId, kind = need.Kind, waiter = s.Waiter, logic, occupied = Math.Round(need.OccupiedSeconds, 1),
                toStaging = Math.Round(Planar(body, need.Staging), 2), step = Math.Round(Planar(body, to), 2), room = Math.Round(room, 2), to = V(to)
            });
        }

        /// <summary>The reachable plain NavMesh spot beside the link with the most room (MakeWayPolicy.Clearance).</summary>
        private static bool Spot(Vector3 body, Need need, out Vector3 best, out float bestRoom)
        {
            best = body; bestRoom = -1f;
            if (!NavMesh.SamplePosition(body, out NavMeshHit from, 0.6f, PlainAreas)) return false;
            Vector3 axis = need.Settle - need.Staging; axis.y = 0f;
            if (axis.sqrMagnitude < 1e-4f) { axis = need.Staging - need.WaiterAt; axis.y = 0f; }
            if (axis.sqrMagnitude < 1e-4f) axis = Vector3.forward;
            axis.Normalize();
            Vector3 side = new Vector3(-axis.z, 0f, axis.x);
            for (int i = 0; i < MakeWayPolicy.SideOffsets.Length; i++)
            {
                Vector3 c = body + (side * MakeWayPolicy.SideOffsets[i] + axis * MakeWayPolicy.AlongOffsets[i]) * MakeWayPolicy.StepMetres;
                if (!NavMesh.SamplePosition(c, out NavMeshHit hit, 0.6f, PlainAreas)) continue;
                if (Mathf.Abs(hit.position.y - from.position.y) > MakeWayPolicy.MaxRiseMetres) continue;
                if (NavMesh.Raycast(from.position, hit.position, out _, PlainAreas)) continue;   // a wall or an edge on the way
                Vector3 p = hit.position;
                float room = MakeWayPolicy.Clearance(p.x, p.z, need.Staging.x, need.Staging.z, need.Settle.x, need.Settle.z, need.WaiterAt.x, need.WaiterAt.z);
                if (room >= 0f && room > bestRoom) { bestRoom = room; best = p; }
            }
            return bestRoom >= 0f;
        }

        private static void TickSteps(float now)
        {
            Done.Clear();
            foreach (var kv in Steps)
            {
                Step s = kv.Value;
                BotOwner bot = s.Bot;
                bool alive = bot != null && !bot.IsDead && bot.GetPlayer != null;
                Vector3 p = alive ? bot.Position : s.To;
                float left = Planar(p, s.To);
                if (left < s.Best - MakeWayPolicy.StallMetres) { s.Best = left; s.ProgressAt = now; }
                string end = MakeWayPolicy.StepEnd(alive, alive && PitTrailDriver.Fighting(bot, now), left, now - s.Since, now - s.ProgressAt);
                if (end == null)
                {
                    Vector3 to = s.To - p; to.y = 0f;
                    if (to.sqrMagnitude > 1e-4f) MotionDriver.Move(s.Lease, to, 0.5f, 0.7f);
                    continue;
                }
                End(s, end, now);
                Done.Add(kv.Key);
            }
            foreach (string id in Done) Steps.Remove(id);
        }

        private static void End(Step s, string end, float now)
        {
            try { MotionDriver.Stop(s.Lease, StopIntent.ArrivedAtWaitSpot); } catch { }
            MotionDriver.Release(s.Lease, false);
            try { AgentHost.Suppress(s.Bot, false); } catch { }
            Ends.TryGetValue(end, out int n); Ends[end] = n + 1;
            bool alive = s.Bot != null && !s.Bot.IsDead;
            Vector3 p = alive ? s.Bot.Position : s.To;
            V2Log.Event("v2.pit.makeWay", s.Bot, new
            {
                phase = "end", end, edgeId = s.EdgeId, kind = s.Kind, seconds = Math.Round(now - s.Since, 2), moved = Math.Round(Planar(p, s.From), 2),
                toStaging = Math.Round(Planar(p, s.Staging), 2), logic = alive ? OwnLogic.Of(s.Bot) : null
            });
            if (alive) Watches.Add(new Watch { Bot = s.Bot, Staging = s.Staging, EdgeId = s.EdgeId, EndedAt = now });
        }

        private static void TickWatches(float now)
        {
            for (int i = Watches.Count - 1; i >= 0; i--)
            {
                Watch w = Watches[i];
                float since = now - w.EndedAt;
                bool alive = w.Bot != null && !w.Bot.IsDead;
                if (alive && Mathf.Abs(w.Bot.Position.y - w.Staging.y) <= 1.5f && MakeWayPolicy.Returned(Planar(w.Bot.Position, w.Staging), since))
                {
                    Returned++;
                    V2Log.Event("v2.pit.makeWay", w.Bot, new { phase = "returned", edgeId = w.EdgeId, seconds = Math.Round(since, 2), logic = OwnLogic.Of(w.Bot) });
                    Watches.RemoveAt(i);
                }
                else if (!alive || since > MakeWayPolicy.WatchSeconds) { if (alive) NotReturned++; Watches.RemoveAt(i); }
            }
        }

        internal static object Summary()
            => new { moves = Moves, noSpot = NoSpot, leaseRefused = LeaseRefused, returned = Returned, notReturned = NotReturned, ends = Ends };

        private static float Planar(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
