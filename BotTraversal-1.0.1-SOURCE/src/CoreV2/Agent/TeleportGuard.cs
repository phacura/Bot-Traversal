#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Routing;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173h host of TeleportPolicy: a follower that was teleported (PIT's F4, a liveness teleport, any mod) keeps where it
    /// was put. The hook is EFT's own Player.Teleport (every overload, found by name, a prefix / postfix that never changes
    /// the call) plus a one-tick body jump watch - nothing in PIT, SAIN or ORBIT is pinned, so a new version of any of them
    /// keeps working. On a teleport BotMover's link is re-anchored at the body (RC168d Relink); for 3 s it is again whenever
    /// it drifts; a pull-back to the old place is undone; a follower's regroup spot off the NavMesh, on another floor or
    /// without a walkable way to the player is replaced by a ring spot round the player. A teleport that is not Core v2's
    /// own ends the follower's agent and its held trail step, and its trail cursor moves to the player (what lies behind is
    /// passed, never walked back to).
    /// </summary>
    internal static class TeleportGuard
    {
        private sealed class Record
        {
            internal Vector3 From, To;
            internal float At, Length;
            internal int Restores;
            internal bool Own, Checked;
            internal string Source;
            internal string Writer;   // RC264
        }

        private sealed class Seen { internal Vector3 Pos; internal float At; }

        private static readonly Dictionary<string, Record> Records = new Dictionary<string, Record>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Seen> Last = new Dictionary<string, Seen>(StringComparer.Ordinal);
        private static readonly List<Vector3> Reserved = new List<Vector3>(4);
        private static readonly NavMeshPath SpotPath = new NavMeshPath();
        private static bool installed, acting;
        private static int own;
        internal static int Hooked;
        internal static int Teleports, OwnTeleports, BodyJumps, Relinks, SettleRelinks, PullBacks, Restored, Respotted, RespotMisses, AgentsEnded;
        internal static readonly Dictionary<string, int> SpotProblems = new Dictionary<string, int>(StringComparer.Ordinal);

        internal struct OwnScope : IDisposable { public void Dispose() { if (own > 0) own--; } }

        /// <summary>Core v2's own teleports (a recovery step, a liveness teleport) run inside this scope.</summary>
        internal static OwnScope Own() { own++; return new OwnScope(); }

        internal static void Install(Harmony harmony)
        {
            if (installed || harmony == null) return;
            installed = true;
            try
            {
                var prefix = new HarmonyMethod(AccessTools.Method(typeof(TeleportGuard), nameof(TeleportPrefix)));
                var postfix = new HarmonyMethod(AccessTools.Method(typeof(TeleportGuard), nameof(TeleportPostfix)));
                foreach (MethodInfo m in typeof(Player).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (m.Name != "Teleport" || m.IsAbstract || m.ContainsGenericParameters) continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 0 || ps[0].ParameterType != typeof(Vector3)) continue;
                    harmony.Patch(m, prefix: prefix, postfix: postfix);
                    Hooked++;
                }
                V2Log.Info("[BT] RC173h teleport guard: Player.Teleport hooked (" + Hooked + " overload(s)); body jump watch on.");
            }
            catch (Exception ex) { V2Log.Warning("[BT] RC173h teleport guard: Player.Teleport not hooked (" + ex.Message + "); body jump watch only."); }
        }

        internal static void ResetRaid()
        {
            Records.Clear(); Last.Clear(); SpotProblems.Clear();
            Teleports = OwnTeleports = BodyJumps = Relinks = SettleRelinks = PullBacks = Restored = Respotted = RespotMisses = AgentsEnded = 0;
            MoverSnaps = RespotsSkipped = 0; snapMover = null;   // RC264
            acting = false; own = 0;
        }

        /// <summary>Seconds since this bot's last teleport (large when none).</summary>
        internal static float SinceTeleport(BotOwner bot, float now)
            => bot?.ProfileId != null && Records.TryGetValue(bot.ProfileId, out Record r) ? now - r.At : float.PositiveInfinity;

        private static bool Watched(BotOwner bot)
            => bot != null && (PitFollowers.IsPit(bot) || AgentHost.IsBusy(bot));

        private static void TeleportPrefix(Player __instance, Vector3 __0, out KeyValuePair<Vector3, Vector3> __state)
        {
            __state = default(KeyValuePair<Vector3, Vector3>);
            try { if (__instance != null && __instance.IsAI) __state = new KeyValuePair<Vector3, Vector3>(__instance.Position, __0); } catch { }
        }

        private static void TeleportPostfix(Player __instance, KeyValuePair<Vector3, Vector3> __state)
        {
            if (acting) { TellOutOfMapWatch(__instance, __state, true); return; }   // the guard's own restore / respot
            if (HeldBodyGuard.TeleportRefused(__instance)) return;   // RC217: refused for a held body - nothing moved
            TellOutOfMapWatch(__instance, __state, TestBotMotionGuard.Issuing || own > 0);   // RC226: every AI body, before the filter below
            try
            {
                if (__instance == null || !__instance.IsAI) return;
                BotOwner bot = __instance.AIData?.BotOwner;
                if (!Watched(bot)) return;
                Vector3 from = __state.Key, body = __instance.Position;
                // the body is moved at once, or (some EFT paths) on its next update: the asked point is where it goes
                Vector3 to = TeleportPolicy.IsTeleport(Vector3.Distance(from, body)) ? body : __state.Value;
                if (!TeleportPolicy.IsTeleport(Vector3.Distance(from, to))) return;
                Noted(bot, from, to, "playerTeleport", TestBotMotionGuard.Issuing || own > 0, Time.time,
                      ReferenceEquals(snapMover, bot.Mover) ? MoverSnapWriter : "other");   // RC264
            }
            catch { /* observation must never break a teleport */ }
        }

        /// <summary>
        /// RC226: the out-of-map watch hears of every AI body's teleport (a body moved out of the map by someone did not fall);
        /// Bot Traversal's own teleports are told as its own.
        /// </summary>
        private static void TellOutOfMapWatch(Player player, KeyValuePair<Vector3, Vector3> state, bool isOwn)
        {
            try
            {
                if (player == null || !player.IsAI) return;
                BotOwner bot = player.AIData?.BotOwner;
                if (bot == null) return;
                Vector3 from = state.Key, body = player.Position;
                Vector3 to = TeleportPolicy.IsTeleport(Vector3.Distance(from, body)) ? body : state.Value;
                global::BotTraversal.CoreV2.Host.OutOfMapRescue.NoteTeleport(bot, isOwn, from, Vector3.Distance(from, to), Time.time);
            }
            catch { /* observation must never break a teleport */ }
        }

        /// <summary>RC264: the game's mover is putting this mover's body on the NavMesh (BotMover.SetPlayerToNavMesh runs).</summary>
        private static object snapMover;
        internal const string MoverSnapWriter = "moverSnap";
        internal static int MoverSnaps, RespotsSkipped;

        internal static void SnapBegin(object mover) => snapMover = mover;

        internal static void SnapEnd(object mover) { if (ReferenceEquals(snapMover, mover)) snapMover = null; }

        private static void Noted(BotOwner bot, Vector3 from, Vector3 to, string source, bool isOwn, float now, string writer = null)
        {
            var r = new Record { From = from, To = to, At = now, Length = Vector3.Distance(from, to), Own = isOwn, Source = source, Writer = writer };
            if (writer == MoverSnapWriter) MoverSnaps++;
            Records[bot.ProfileId] = r;
            Last[bot.ProfileId] = new Seen { Pos = to, At = now };
            Teleports++;
            if (isOwn) OwnTeleports++;
            if (source == "bodyJump") BodyJumps++;
            // re-anchor now when the body is already there; otherwise the settle window does it once it arrives
            float gap = -1f;
            bool relinked = BotMoverAdapter.TryPosition(bot, out Vector3 body) && Vector3.Distance(body, to) <= TeleportPolicy.RelinkDriftMetres &&
                            BotMoverAdapter.Relink(bot, out gap);
            if (relinked) Relinks++;
            bool ended = false;
            if (!isOwn && FollowerOwnershipIsV2(bot))
            {
                // the follower is somewhere else now: its crossing, its held trail step and the trail behind it are over
                // the trail first: the agent's reset then finds no held step to count as a failed demonstration
                TrailHost.NoteTeleported(bot);
                PitTrailDriver.NoteTeleported(bot);
                ended = AgentHost.IsBusy(bot);
                AgentHost.EndFor(bot, "teleported");
                if (ended) AgentsEnded++;
            }
            V2Log.Event("v2.teleport", bot, new
            {
                source, writer, own = isOwn, from = V(from), to = V(to), length = Math.Round(r.Length, 2), relinked, relinkGap = Math.Round(gap, 2),
                agentEnded = ended, pitF4 = global::BotTraversal.CoreV2.Host.PitContract.ManualRegroupInProgress   // RC184 (item 13 C)
            });
        }

        private static bool FollowerOwnershipIsV2(BotOwner bot)
        {
            try { return global::BotTraversal.CoreV2.Host.FollowerOwnership.IsV2(bot); } catch { return false; }
        }

        /// <summary>Every raid frame, for the player's followers (and any bot with a fresh teleport record).</summary>
        internal static void Tick(List<BotOwner> followers, Player leader, float now)
        {
            if (followers == null) return;
            for (int i = 0; i < followers.Count; i++)
            {
                BotOwner bot = followers[i];
                if (bot == null || bot.IsDead || string.IsNullOrEmpty(bot.ProfileId)) continue;
                try { TickBot(bot, followers, leader, now); }
                catch (Exception ex) { V2Log.Warning("[BT] RC173h teleport guard: " + ex.Message); }
            }
        }

        private static void TickBot(BotOwner bot, List<BotOwner> followers, Player leader, float now)
        {
            if (!BotMoverAdapter.TryPosition(bot, out Vector3 pos)) return;
            string id = bot.ProfileId;
            Records.TryGetValue(id, out Record r);
            bool settling = r != null && TeleportPolicy.Settling(now - r.At);
            if (settling)
            {
                float toFrom = Vector3.Distance(pos, r.From), toTarget = Vector3.Distance(pos, r.To);
                if (TeleportPolicy.IsPullBack(now - r.At, r.Length, toFrom, toTarget))
                {
                    PullBacks++;
                    Vector3 back = pos;
                    bool restore = TeleportPolicy.Restore(true, r.Restores);
                    if (restore && Put(bot, r.To)) { r.Restores++; Restored++; pos = r.To; }
                    V2Log.Event("v2.teleport.pullBack", bot, new
                    {
                        source = r.Source, from = V(r.From), to = V(r.To), back = V(back), toFrom = Math.Round(toFrom, 2),
                        sinceTeleport = Math.Round(now - r.At, 2), restored = restore, restores = r.Restores, mover = BotMoverAdapter.LinkState(bot)
                    });
                    Last[id] = new Seen { Pos = pos, At = now };
                    return;
                }
                if (!r.Own && !r.Checked && leader != null)
                {
                    r.Checked = true;
                    CheckRegroupSpot(bot, r, pos, followers, leader);
                    if (!BotMoverAdapter.TryPosition(bot, out pos)) return;
                }
                if (TeleportPolicy.NeedsRelink(now - r.At, LinkToBody(bot, pos)) && BotMoverAdapter.Relink(bot, out _)) SettleRelinks++;
            }
            // a jump nobody announced (no Player.Teleport seen) is a teleport too
            if (Last.TryGetValue(id, out Seen s) && TeleportPolicy.IsBodyJump(Vector3.Distance(pos, s.Pos), now - s.At) &&
                !AgentHost.HoldsBody(bot) && (r == null || now - r.At > 0.25f))
            {
                Noted(bot, s.Pos, pos, "bodyJump", TestBotMotionGuard.Issuing || own > 0, now);
                return;
            }
            if (s == null) Last[id] = s = new Seen();
            s.Pos = pos; s.At = now;
        }

        private static float LinkToBody(BotOwner bot, Vector3 body)
        {
            try { return bot.Mover != null ? Vector3.Distance(bot.Mover._prevSuccessLinkedFrom, body) : float.NaN; }
            catch { return float.NaN; }
        }

        private static void CheckRegroupSpot(BotOwner bot, Record r, Vector3 pos, List<BotOwner> followers, Player leader)
        {
            Vector3 lp = leader.Position;
            if (!TeleportPolicy.IsRegroup(PitFollowers.IsPit(bot), Planar(pos, lp))) return;
            string problem = SpotProblem(pos, lp);
            if (problem == null) return;
            SpotProblems.TryGetValue(problem, out int n); SpotProblems[problem] = n + 1;
            // RC264: a short move by someone else that left the body on the NavMesh is no regroup: left where it is
            bool pitRegroup = global::BotTraversal.CoreV2.Host.PitContract.ManualRegroupInProgress;
            if (!TeleportPolicy.RespotAfter(r.Length, pitRegroup, problem))
            {
                RespotsSkipped++;
                V2Log.Event("v2.teleport.respotSkipped", bot, new
                {
                    problem, writer = r.Writer, length = Math.Round(r.Length, 2), at = V(pos), leader = V(lp), dy = Math.Round(pos.y - lp.y, 2)
                });
                return;
            }
            Reserved.Clear();
            foreach (BotOwner o in followers)
                if (o != null && o != bot && BotMoverAdapter.TryPosition(o, out Vector3 op)) Reserved.Add(op);
            Vector3 spot = default(Vector3);
            bool found = false;
            for (int k = 0; k < 4 && !found; k++)
            {
                if (!SafeSpots.TryFindRegroupSpot(bot, lp, Reserved, k, out spot)) continue;
                found = SpotProblem(spot, lp) == null;
            }
            bool moved = found && Put(bot, spot);
            if (moved) { Respotted++; r.To = spot; r.Length = Vector3.Distance(r.From, spot); } else RespotMisses++;
            V2Log.Event("v2.teleport.respot", bot, new
            {
                problem, at = V(pos), leader = V(lp), dy = Math.Round(pos.y - lp.y, 2), moved, spot = moved ? V(spot) : null
            });
        }

        private static string SpotProblem(Vector3 spot, Vector3 leader)
        {
            float gap = -1f;
            Vector3 onMesh = spot;
            if (NavMesh.SamplePosition(spot, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) { gap = Vector3.Distance(hit.position, spot); onMesh = hit.position; }
            bool complete = false;
            float length = float.NaN;
            if (gap >= 0f && NavMesh.SamplePosition(leader, out NavMeshHit lh, 2f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(onMesh, lh.position, NavMesh.AllAreas, SpotPath))
            {
                complete = SpotPath.status == NavMeshPathStatus.PathComplete;
                Vector3[] c = SpotPath.corners;
                length = 0f;
                for (int i = 1; i < c.Length; i++) length += Vector3.Distance(c[i - 1], c[i]);
            }
            return TeleportPolicy.SpotProblem(gap, spot.y - leader.y, complete, length, Vector3.Distance(spot, leader));
        }

        /// <summary>Put the body at <paramref name="spot"/> (PIT's grace first, then BotMover), then re-anchor BotMover there.</summary>
        private static bool Put(BotOwner bot, Vector3 spot)
        {
            if (bot?.Mover == null) return false;
            acting = true;
            try
            {
                using (TestBotMotionGuard.Issue())
                {
                    // like AgentRecovery's teleport, the mover is not stopped (RC168: agent code never stops it); the Relink below
                    // re-anchors BotMover's link at the spot
                    PitFollowers.BeginTeleportGrace(bot, spot);
                    bot.Mover.Teleport(spot);
                }
                if (BotMoverAdapter.Relink(bot, out _)) Relinks++;
                if (Last.TryGetValue(bot.ProfileId, out Seen s)) { s.Pos = spot; s.At = Time.time; }
                return true;
            }
            catch { return false; }
            finally { acting = false; }
        }

        internal static object Summary() => new
        {
            hooked = Hooked, teleports = Teleports, own = OwnTeleports, bodyJumps = BodyJumps, relinks = Relinks, settleRelinks = SettleRelinks,
            pullBacks = PullBacks, restored = Restored, respotted = Respotted, respotMisses = RespotMisses, agentsEnded = AgentsEnded, spotProblems = SpotProblems,
            moverSnaps = MoverSnaps, respotsSkipped = RespotsSkipped   // RC264
        };

        private static float Planar(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }
        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
