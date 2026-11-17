#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC172b (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.2 - 3.4): Core v2's PIT followers follow the player's trail. PIT
    /// keeps following its own way; BT routes the follower only for a step of the trail (to its staging point, then the
    /// agent crosses) or a chase over the links, and while that BT route or the agent holds the bot, PIT's follow paths
    /// are refused (TestBotMotionGuard). Combat, healing, a PIT command, busy hands: no BT route (PitFollowerPolicy).
    /// The trail rules are RC172a's (TrailHost / TrailPolicy), the same as the F12 test bots' FollowPlayer mode.
    /// </summary>
    internal static class PitTrailDriver
    {
        private sealed class Run
        {
            internal BotOwner Bot;
            internal string Hold;              // null: PIT follows; "staging": to a trail step; "chase": to the player over the links
            internal float HoldSince;
            internal TraversalEdge Pending;    // a step the agent could not take yet
            internal Vector3 Target;
            internal float NextAt;
            internal string PolicyHold;        // why BT holds off now (PitFollowerPolicy), or null
            internal float PolicySince;
            internal int Issues, Releases, Refused;
        }

        internal const float StagingIdleSeconds = 1f;    // a staging walk the agent is not on (it took the step at once, or refused it)
        internal const float ChaseHoldSeconds = 12f;

        private static readonly Dictionary<string, Run> Runs = new Dictionary<string, Run>(StringComparer.Ordinal);
        private static readonly List<string> Gone = new List<string>();
        private static float nextSummaryAt;

        internal static int Begun, Issues, StagingIssues, ChaseIssues, Releases, MoverStops, GuardRefused, PolicyHolds, RoutesEndedByHold;
        internal static int LivenessKicks, LivenessTeleports;
        internal static readonly Dictionary<string, int> HoldReasons = new Dictionary<string, int>(StringComparer.Ordinal);

        internal static bool Any => Runs.Count > 0;

        internal static void ResetRaid()
        {
            Runs.Clear(); HoldReasons.Clear(); nextSummaryAt = 0f;
            Begun = Issues = StagingIssues = ChaseIssues = Releases = MoverStops = GuardRefused = PolicyHolds = RoutesEndedByHold = 0;
            LivenessKicks = LivenessTeleports = 0;
        }

        /// <summary>This Core v2 follower is driven here (its trail and BT route).</summary>
        internal static bool Tracks(BotOwner bot) => bot?.ProfileId != null && Runs.Count > 0 && Runs.ContainsKey(bot.ProfileId);

        /// <summary>A BT route holds this follower (a trail step's staging walk, or a chase over the links).</summary>
        internal static bool Holds(BotOwner bot) => bot?.ProfileId != null && Runs.Count > 0 && Runs.TryGetValue(bot.ProfileId, out Run r) && r.Hold != null;

        /// <summary>PIT's follow paths and stops are refused: a BT route, or the agent holds the bot.</summary>
        internal static bool Guards(BotOwner bot) => Tracks(bot) && (Holds(bot) || MotionDriver.IsLeased(bot) || AgentHost.IsBusy(bot));

        internal static void NoteRefused(BotOwner bot)
        {
            GuardRefused++;
            if (bot?.ProfileId != null && Runs.TryGetValue(bot.ProfileId, out Run r)) r.Refused++;
        }

        /// <summary>The Core v2 followers (AgentHost gives each one an agent).</summary>
        internal static void AddFollowers(List<BotOwner> into)
        {
            foreach (Run r in Runs.Values) if (r.Bot != null && !r.Bot.IsDead) into.Add(r.Bot);
        }

        internal static void Tick(List<BotOwner> followers, Player leader, float now)
        {
            try
            {
                if (followers == null) return;
                bool on = CoreSelector.Scope != CoreScope.Off && FollowerOwnership.AnyV2 && leader != null && leader.HealthController?.IsAlive == true;
                Gone.Clear();
                foreach (var kv in Runs)
                    if (!on || kv.Value.Bot == null || kv.Value.Bot.IsDead || !FollowerOwnership.IsV2(kv.Value.Bot)) Gone.Add(kv.Key);
                foreach (string id in Gone) if (Runs.TryGetValue(id, out Run g)) Drop(g.Bot, on ? "notOwned" : "off");
                if (!on) return;
                for (int i = 0; i < followers.Count; i++)
                {
                    BotOwner bot = followers[i];
                    if (bot == null || bot.IsDead || string.IsNullOrEmpty(bot.ProfileId) || !FollowerOwnership.IsV2(bot)) continue;
                    if (!Runs.TryGetValue(bot.ProfileId, out Run r)) r = Begin(bot, now);
                    // design review 5 risk 4: legacy work on a Core v2 follower hands it back for the raid
                    if (Runtime.CoreV2FollowerHasLegacyWork(bot, out string legacy)) { FollowerOwnership.HandBack(bot, "legacyWork", legacy); continue; }
                    TickRun(r, leader, now);
                }
                Summary(now);
            }
            catch (Exception ex) { Core.Logger.LogWarning("[BT] Core v2 PIT followers: " + ex.Message); }
        }

        private static Run Begin(BotOwner bot, float now)
        {
            var r = new Run { Bot = bot, NextAt = now };
            Runs[bot.ProfileId] = r;
            TrailHost.Begin(bot);
            Begun++;
            Runtime.WriteDiagnosticsV2Event("v2.pit.begin", bot, new { trailNewest = Runtime.LeaderTrailNewestSequence, mode = FollowerOwnership.RaidMode.ToString() });
            return r;
        }

        /// <summary>The follower leaves Core v2's driving (owner change, death, Core v2 off): BT's route is given back.</summary>
        internal static void Drop(BotOwner bot, string why)
        {
            string id = bot?.ProfileId;
            if (id == null || !Runs.TryGetValue(id, out Run r)) return;
            Release(r, why, Time.time);
            Runs.Remove(id);
            TrailHost.End(id);
        }

        private static void TickRun(Run r, Player leader, float now)
        {
            BotOwner bot = r.Bot;
            bool busy = AgentHost.IsBusy(bot);
            string hold = PitFollowerPolicy.HoldReason(Read(bot), busy);
            if (hold != r.PolicyHold)
            {
                if (hold != null)
                {
                    PolicyHolds++;
                    HoldReasons.TryGetValue(Head(hold), out int n); HoldReasons[Head(hold)] = n + 1;
                }
                Runtime.WriteDiagnosticsV2Event("v2.pit.hold", bot, new
                {
                    reason = hold ?? r.PolicyHold, phase = hold != null ? "start" : "end",
                    seconds = r.PolicyHold != null ? Math.Round(now - r.PolicySince, 1) : 0.0,
                    btRoute = r.Hold, agent = AgentHost.StateOf(bot)
                });
                r.PolicyHold = hold; r.PolicySince = now;
            }
            if (PitFollowerPolicy.EndsRoute(hold))
            {
                // no new BT route; a corridor in progress is finished by the agent (FinishOnly), the rest is PIT's
                if (r.Hold != null) { RoutesEndedByHold++; Release(r, "hold:" + hold, now); }
                if (busy) AgentHost.EndFor(bot, "pitHold:" + hold);
                r.Pending = null;
                return;
            }
            if (r.Pending != null && !busy)
            {
                AgentHost.AssignTrail(bot, r.Pending, now);
                r.Pending = null;
                busy = AgentHost.IsBusy(bot);
            }
            if (busy) return;
            // the agent took the step at once (Approach): idle again without asking for the next one, it is over
            if (r.Hold == "staging" && now - r.HoldSince > StagingIdleSeconds) Release(r, "agentIdle", now);
            else if (r.Hold == "chase" && now - r.HoldSince > ChaseHoldSeconds) Release(r, "chaseDone", now);
            if (now < r.NextAt) return;
            r.NextAt = now + TrailPolicy.DecisionInterval(UnityEngine.Random.value);
            Decide(r, leader, now, false);
        }

        /// <summary>RC172b: the trail's order for a Core v2 PIT follower; true when BT routes it.</summary>
        private static bool Decide(Run r, Player leader, float now, bool fromAgent)
        {
            if (leader == null) return false;
            BotOwner bot = r.Bot;
            TrailOrder order = TrailHost.Decide(bot, leader, now, fromAgent);
            switch (order.Kind)
            {
                case TrailOrderKind.Staging:
                {
                    string error = Issue(bot, order.Target, 0, out string status);
                    if (error == null && status == NavMeshPathStatus.PathPartial.ToString()) error = "partial";
                    if (error != null)
                    {
                        TrailHost.NoteFailed(bot, order.Edge.Id, "stagingRoute:" + error, false, now);
                        Release(r, "stagingRoute:" + error, now);
                        return false;
                    }
                    Hold(r, "staging", order.Target, now);
                    StagingIssues++;
                    if (fromAgent || !AgentHost.AssignTrail(bot, order.Edge, now)) r.Pending = order.Edge;
                    return true;
                }
                case TrailOrderKind.Leader:
                {
                    // the plain way to the player is PIT's own follow; a chase (the owed step unusable) goes over the links
                    bool chase = string.Equals(order.Reason, "chase", StringComparison.Ordinal) || r.Hold == "chase";
                    if (!chase) { Release(r, order.Reason ?? "leader", now); return false; }
                    string prior = r.Hold;
                    r.Hold = "chase";   // VisibleAreas: the links are bound to a BT route
                    int areas = AgentHost.VisibleAreas(bot, false);
                    r.Hold = prior;
                    if (areas == 0) { Release(r, "chase:noLinks", now); return false; }
                    string error = Issue(bot, order.Target, areas, out string status);
                    if (error != null) { Release(r, "chase:" + error, now); return false; }
                    if (r.Hold != "chase") { Hold(r, "chase", order.Target, now); ChaseIssues++; }
                    else { r.Target = order.Target; r.Issues++; Issues++; }
                    return true;
                }
                default:
                    Release(r, order.Reason ?? order.Kind.ToString(), now);
                    return false;
            }
        }

        private static void Hold(Run r, string kind, Vector3 target, float now)
        {
            r.Hold = kind; r.HoldSince = now; r.Target = target;
            r.Issues++; Issues++;
            Runtime.WriteDiagnosticsV2Event("v2.pit.route", r.Bot, new
            {
                kind, target = V(target), distance = Math.Round(Vector3.Distance(r.Bot.Position, target), 1)
            });
        }

        /// <summary>BT's route ends: PIT follows again. A staging walk the agent did not take is stopped (RC172a3).</summary>
        private static void Release(Run r, string why, float now)
        {
            if (r == null || r.Hold == null) return;
            string kind = r.Hold;
            r.Hold = null; r.Pending = null;
            r.Releases++; Releases++;
            bool stopped = false;
            if (!AgentHost.IsBusy(r.Bot))
            {
                try { using (TestBotMotionGuard.Issue()) r.Bot.Mover?.Stop(); stopped = true; MoverStops++; } catch { }
            }
            Runtime.WriteDiagnosticsV2Event("v2.pit.release", r.Bot, new
            {
                kind, why, held = Math.Round(now - r.HoldSince, 1), moverStopped = stopped, refused = r.Refused
            });
        }

        /// <summary>The agent asks for the next target after a crossing: the trail's next step, else PIT follows.</summary>
        internal static bool Reissue(BotOwner bot)
        {
            if (bot?.ProfileId == null || !Runs.TryGetValue(bot.ProfileId, out Run r)) return false;
            Player leader = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
            float now = Time.time;
            if (r.PolicyHold == null && Decide(r, leader, now, true)) return true;
            Release(r, "rejoin", now);
            r.NextAt = Mathf.Min(r.NextAt, now + 0.5f);
            return true;
        }

        private static string Issue(BotOwner bot, Vector3 target, int areas, out string status)
        {
            status = null;
            try
            {
                using (TestBotMotionGuard.Issue())
                using (NavQueryObserver.Scope(areas))
                    status = bot.GoToPoint(target, true, -1f, false, true, true, false, true).ToString();   // PIT 1.1.2 follows with GoToPoint too
                return status == NavMeshPathStatus.PathInvalid.ToString() ? "pathInvalid" : null;
            }
            catch (Exception e) { return "issueException:" + e.GetType().Name; }
        }

        private static PitFollowerState Read(BotOwner bot)
        {
            var s = new PitFollowerState();
            try
            {
                Player p = bot.GetPlayer;
                s.Alive = !bot.IsDead && p != null && p.HealthController != null && p.HealthController.IsAlive;
                s.Enemy = bot.Memory != null && bot.Memory.HaveEnemy;
                s.UnderFire = bot.Memory != null && bot.Memory.IsUnderFire;
                var g = bot.WeaponManager?.Grenades;
                s.Grenade = g != null && (g.ThrowindNow || g.ReadyToThrow);
                s.SurvivalThreat = Core.FollowerEnvironment.TryGetImmediateSurvivalThreat(bot, out _);
                s.Medical = Core.FollowerMedical.IsUsingMedical(bot);
                var mc = p?.MovementContext;
                s.Overridden = mc != null && (mc.OverridenState != null || mc.OverridenControlsState != null);
                s.Teleporting = Core.BossPlayers.GetFollowerByProfileId(bot.ProfileId)?.IsTeleportStabilizing == true;
                s.Command = Core.FollowerEnvironment.GetExternalCommand(bot.ProfileId);
                if (s.Command > 0 && s.Command <= (int)Core.FollowerCommandType.TakeContainerLoot) s.CommandName = ((Core.FollowerCommandType)s.Command).ToString();
            }
            catch { }
            return s;
        }

        private static string Head(string reason)
        {
            int c = reason.IndexOf(':');
            return c > 0 ? reason.Substring(0, c) : reason;
        }

        // ---------------- RC160 moving-leader chase and RC164 eight-second guarantee for Core v2 followers ----------------

        internal static bool MovingFollowEligible(BotOwner bot)
        {
            if (!Tracks(bot)) return false;
            Runs.TryGetValue(bot.ProfileId, out Run r);
            bool grounded = bot.GetPlayer?.MovementContext?.IsGrounded == true;
            return PitFollowerPolicy.MovingFollowEligible(PitFollowerPolicy.HoldReason(Read(bot), false), r?.Hold != null, AgentHost.IsBusy(bot), grounded);
        }

        /// <summary>RC161's work-ahead for a Core v2 follower: a BT route, or a demonstration it still owes.</summary>
        internal static bool WorkAhead(BotOwner bot) => Holds(bot) || TrailHost.HasOwed(bot);

        internal static LivenessPolicy.Exemption LivenessExemption(BotOwner bot, out string why)
        {
            bool busy = AgentHost.IsBusy(bot);
            string hold = PitFollowerPolicy.HoldReason(Read(bot), busy);
            why = hold ?? (busy ? "coreV2Agent:" + AgentHost.StateOf(bot) : "none");
            switch (PitFollowerPolicy.LivenessExemption(hold, busy, AgentHost.Waits(bot)))
            {
                case 2: return LivenessPolicy.Exemption.Hard;
                case 1: return LivenessPolicy.Exemption.Soft;
                default: return LivenessPolicy.Exemption.None;
            }
        }

        internal static bool TryGetLivenessTarget(BotOwner bot, out Vector3 target)
        {
            target = default(Vector3);
            if (bot?.ProfileId == null || !Runs.TryGetValue(bot.ProfileId, out Run r) || r.Hold == null) return false;
            target = r.Target;
            return true;
        }

        /// <summary>Stage 1 for a Core v2 follower: the agent is ended (a corridor is finished first) and BT's route given back.</summary>
        internal static string LivenessKick(BotOwner bot, string reason)
        {
            LivenessKicks++;
            bool busy = AgentHost.IsBusy(bot);
            if (busy) AgentHost.EndFor(bot, "livenessKick");
            bool held = Holds(bot);
            if (held && Runs.TryGetValue(bot.ProfileId, out Run r)) Release(r, "livenessKick", Time.time);
            return busy ? (held ? "agentEndedRouteReleased" : "agentEnded") : held ? "routeReleased" : "nothingHeld";
        }

        /// <summary>Stage 2 for a Core v2 follower: the agent ended, BT's route given back, a safe spot near the player.</summary>
        internal static string LivenessTeleport(BotOwner bot, string reason)
        {
            try
            {
                Player leader = Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer;
                if (bot == null || bot.IsDead) return "notAlive";
                if (leader == null) return "noLeader";
                if (Core.BossPlayers.GetFollowerByProfileId(bot.ProfileId)?.IsTeleportStabilizing == true) return "teleportActive";
                if (bot.Mover == null) return "noMover";
                if (AgentHost.HoldsBody(bot)) { AgentHost.EndFor(bot, "livenessTeleport"); return "agentFinishing"; }
                if (!Core.FollowerSafeTeleport.TryFindSafeSpotNearDestination(bot, leader.Position, out Vector3 spot)) return "noSafeSpot";
                AgentHost.EndFor(bot, "livenessTeleport");
                if (Runs.TryGetValue(bot.ProfileId, out Run r)) Release(r, "livenessTeleport", Time.time);
                using (TestBotMotionGuard.Issue())
                {
                    bot.Mover?.Stop();
                    Core.BossPlayers.GetFollowerByProfileId(bot.ProfileId)?.BeginTeleportGrace(spot);
                    bot.Mover.Teleport(spot);
                }
                LivenessTeleports++;
                return "teleported";
            }
            catch (Exception ex) { return "exception:" + ex.GetType().Name; }
        }

        internal static object Describe(BotOwner bot)
        {
            Runs.TryGetValue(bot?.ProfileId ?? string.Empty, out Run r);
            return new { core = "coreV2", btRoute = r?.Hold, policyHold = r?.PolicyHold, agent = AgentHost.StateOf(bot), owed = TrailHost.HasOwed(bot) };
        }

        internal static void Summary(float now)
        {
            if (now < nextSummaryAt || Runs.Count == 0) return;
            nextSummaryAt = now + 60f;
            Runtime.WriteDiagnosticsV2Event("v2.pit.summary", null, new
            {
                followers = Runs.Count, mode = FollowerOwnership.RaidMode.ToString(), v2 = FollowerOwnership.V2Count, legacy = FollowerOwnership.LegacyCount,
                conflicts = FollowerOwnership.Conflicts, issues = Issues, staging = StagingIssues, chase = ChaseIssues, releases = Releases,
                moverStops = MoverStops, guardRefused = GuardRefused, policyHolds = PolicyHolds, routesEndedByHold = RoutesEndedByHold,
                holdReasons = HoldReasons, livenessKicks = LivenessKicks, livenessTeleports = LivenessTeleports,
                legacyOccupied = AgentHost.LegacyOccupied
            });
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
