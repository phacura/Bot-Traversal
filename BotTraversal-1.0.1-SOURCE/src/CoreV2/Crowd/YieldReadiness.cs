#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Host;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC184 (retirement plan, item 13 A): the yield's questions - may this follower step aside now, how much right of way
    /// does it have, did it yield past a recovery latch, is this point inside a traversal lane - answered by Core v2 itself
    /// for the followers Core v2 manages. Up to RC183 every answer came from the legacy runtime (FollowerYieldBridge), half
    /// of whose conditions (its traversal probe, route mission, portal queue and recovery) belong only to the legacy
    /// core's own followers. A follower the legacy core manages (F12 "11" None / EveryOther) is still asked there, until the
    /// legacy core is retired. Read-only: no owner, route or agent state is changed here.
    /// </summary>
    internal static class YieldReadiness
    {
        private static readonly Dictionary<string, float> LastGroundedAt = new Dictionary<string, float>(StringComparer.Ordinal);
        private static readonly List<TraversalEdge> LaneScratch = new List<TraversalEdge>();
        private static readonly Dictionary<string, VerticalSpeedMeter> Meters = new Dictionary<string, VerticalSpeedMeter>(StringComparer.Ordinal);   // RC266

        /// <summary>RC266: times a body EFT called airborne stood on the NavMesh and could yield (it would have been "airborne").</summary>
        internal static int PerchSaves;

        /// <summary>How often the legacy runtime was still asked (its own followers only).</summary>
        internal static int LegacyAsked, OwnAnswered;

        internal static void ResetRaid()
        {
            LastGroundedAt.Clear();
            LaneScratch.Clear();
            Meters.Clear(); PerchSaves = 0;   // RC266
            LegacyAsked = OwnAnswered = 0;
        }

        /// <summary>
        /// Core v2 answers for every follower except the legacy core's own (PitFollowers.PitDrivesItself, RC192: was LegacyManages). RC185 (raid
        /// 20261124-144058: the one legacy question of the raid was a PIT follower that had just died - IsPit is false for a
        /// dead bot, so CoreSelector.IsV2 was too): a bot that is not the legacy core's is Core v2's, dead or alive.
        /// RC191: the legacy core no longer runs - Core v2 answers for every bot (LegacyAsked stays 0).
        /// </summary>
        private static bool Own(BotOwner bot) => bot != null;

        /// <summary>May the follower step aside now (hold: under a PIT Hold command, a 0.5 m shuffle only).</summary>
        internal static bool Eligibility(BotOwner bot, out bool hold, out string why)
        {
            if (!Own(bot)) { LegacyAsked++; hold = false; why = "noBot"; return false; }
            OwnAnswered++;
            hold = false;
            Player player = bot.GetPlayer;
            MovementContext context = player?.MovementContext;
            bool alive = AgentHost.Alive(bot) && context != null;
            bool airborne = false;
            if (alive)
            {
                float now = Time.time;
                bool perched = !context.IsGrounded && Perched(bot, now);   // RC266
                if (context.IsGrounded || perched)
                {
                    if (perched && (!LastGroundedAt.TryGetValue(bot.ProfileId, out float was) || YieldReadinessPolicy.Airborne(now - was))) PerchSaves++;
                    LastGroundedAt[bot.ProfileId] = now;
                }
                else airborne = !LastGroundedAt.TryGetValue(bot.ProfileId, out float at) || YieldReadinessPolicy.Airborne(now - at);
            }
            PitFollowerRecord follower = alive ? PitEnvironment.Lookup(bot.ProfileId) : null;
            int command = 0;
            if (follower != null && follower.TryPeekActiveCommand(out PitCommand c, out _, out _)) command = (int)c;
            why = YieldReadinessPolicy.Why(
                alive,
                airborne,
                alive && PitTrailDriver.Guards(bot),
                alive && (AgentHost.IsBusy(bot) && !AgentHost.TracksOwnPath(bot)),
                alive && PitFollowers.TeleportStabilizing(bot),
                alive && (bot.Memory?.HaveEnemy == true || PitEnvironment.TryGetImmediateSurvivalThreat(bot, out _)),
                alive && (PitMedical.IsUsingMedical(bot) || PitMedical.IsHandsInteractionActive(player)),
                alive && (context.OverridenState != null || context.OverridenControlsState != null || context.IgnoreDeltaMovement),
                follower != null,
                command,
                out hold);
            return why == YieldReadinessPolicy.Ok;
        }

        /// <summary>
        /// RC266 (raid 20261213-171742: Ghost stood 11 s on the dormitory stairs' upper flight with EFT's IsGrounded false - every
        /// teammate on those stairs read "airborne" in 170 of its still 1 Hz snapshots - so the player walked into him twice, 1.7 s
        /// and 2.3 s, and he never yielded; 18 rests and 18 yield walks ended "airborne" the same way): a body EFT calls airborne
        /// stands on the ground when its measured height holds still and its feet are on the NavMesh right under it.
        /// </summary>
        internal static bool Perched(BotOwner bot, float now)
        {
            try
            {
                if (bot == null || string.IsNullOrEmpty(bot.ProfileId)) return false;
                Vector3 body = bot.Position;
                if (!Meters.TryGetValue(bot.ProfileId, out VerticalSpeedMeter meter)) { meter = new VerticalSpeedMeter(); Meters[bot.ProfileId] = meter; }
                float vy = meter.Update(body.y, now);   // measured: EFT's Velocity.y is not a bot's vertical speed (RC173j)
                if (!YieldReadinessPolicy.PerchSteady(vy)) return false;
                if (!NavMesh.SamplePosition(body, out NavMeshHit hit, YieldReadinessPolicy.PerchSampleMetres, NavMesh.AllAreas)) return false;
                return YieldReadinessPolicy.Perched(vy, body.y - hit.position.y, new Vector2(hit.position.x - body.x, hit.position.z - body.z).magnitude);
            }
            catch { return false; }
        }

        /// <summary>RC266: grounded for a yield walk - EFT says so, or the body stands on the NavMesh (<see cref="Perched"/>).</summary>
        internal static bool Supported(BotOwner bot, MovementContext context, float now)
            => context != null && (context.IsGrounded || Perched(bot, now));

        /// <summary>The follower's right of way.</summary>
        internal static YieldPriority PriorityOf(BotOwner bot, float planarSpeed)
        {
            return YieldReadinessPolicy.Priority(AgentHost.IsBusy(bot) && !AgentHost.Waits(bot) && !AgentHost.TracksOwnPath(bot),
                AgentHost.Waits(bot) || PitTrailDriver.Guards(bot), planarSpeed, bot?.Mover?.IsMoving == true);
        }

        /// <summary>The yield went past a bare legacy recovery latch (RC171c). A Core v2 follower has no legacy latch.</summary>
        internal static bool LatchIgnored(BotOwner bot) => false;   // RC191: no legacy latch exists any more

        /// <summary>
        /// The point is inside the lane of a crossing a Core v2 agent holds (its link, 2.5 m before the entry to 1 m past the
        /// exit) - until RC190 also, while the legacy core managed a follower, inside one of its own lanes.
        /// </summary>
        internal static bool InsideTraversalLane(Vector3 point, List<BotOwner> followers)
        {
            if (followers != null)
                foreach (BotOwner bot in followers)
                {
                    if (bot == null) continue;
                    int id = AgentHost.BusyEdge(bot);
                    if (id < 0 || !PrivateLinkPublisher.TryGetEdge(id, out TraversalEdge e) || e == null) continue;
                    if (YieldReadinessPolicy.InLinkLane(point.x, point.y, point.z, e.Entry, e.Exit)) return true;
                }
            return false;
        }
    }

    /// <summary>RC184 (item 13 A): Core v2's yield readiness rules (pure, offline-tested).</summary>
    internal static class YieldReadinessPolicy
    {
        internal const string Ok = "ok";

        /// <summary>RC166d: a bot counts as airborne only after this long without ground (single-frame IsGrounded drops on steps).</summary>
        internal const float AirborneGraceSeconds = 0.6f;

        internal static bool Airborne(float sinceGrounded) => float.IsNaN(sinceGrounded) || sinceGrounded > AirborneGraceSeconds;

        /// <summary>RC266: a body EFT calls airborne stands when it moves up or down no faster than this (measured)...</summary>
        internal const float PerchMaxVerticalSpeed = 0.5f;
        /// <summary>...its feet are at most this far above the NavMesh under it...</summary>
        internal const float PerchMaxAbove = 0.45f;
        /// <summary>...or this far below it (a step's lip)...</summary>
        internal const float PerchMaxBelow = 0.2f;
        /// <summary>...and that NavMesh point is right under it, not beside a ledge it stepped over.</summary>
        internal const float PerchMaxPlanar = 0.35f;
        internal const float PerchSampleMetres = 0.6f;

        internal static bool PerchSteady(float vy) => !float.IsNaN(vy) && !float.IsInfinity(vy) && Math.Abs(vy) <= PerchMaxVerticalSpeed;

        internal static bool Perched(float vy, float aboveNavMesh, float planar)
            => PerchSteady(vy) && !float.IsNaN(aboveNavMesh) && !float.IsInfinity(aboveNavMesh) && aboveNavMesh <= PerchMaxAbove &&
               aboveNavMesh >= -PerchMaxBelow && !float.IsNaN(planar) && planar <= PerchMaxPlanar;

        /// <summary>The PIT command number of Hold (PitCommand.HoldPosition): the follower may shuffle 0.5 m.</summary>
        internal const int HoldCommand = 1;

        /// <summary>
        /// Why the follower may not step aside now ("ok" when it may), in the legacy order without its legacy-only
        /// conditions: alive, grounded, not on a Core v2 route or crossing, not teleporting, not in a fight, not healing or
        /// busy with its hands, no overridden state, registered, and no PIT command but Hold.
        /// </summary>
        internal static string Why(bool alive, bool airborne, bool coreV2Route, bool agentCrossing, bool teleport, bool combat,
            bool medicalOrHands, bool overriddenState, bool registered, int command, out bool hold)
        {
            hold = false;
            if (!alive) return "notAlive";
            if (airborne) return "airborne";
            if (coreV2Route) return "coreV2Route";
            if (agentCrossing) return "agentCrossing";
            if (teleport) return "teleport";
            if (combat) return "combat";
            if (medicalOrHands) return "medicalOrHands";
            if (overriddenState) return "overriddenState";
            if (!registered) return "notRegistered";
            if (command != 0)
            {
                if (command != HoldCommand) return "command:" + command;
                hold = true;
            }
            return Ok;
        }

        /// <summary>Right of way: a crossing first, then a holder (waiting at a link or on its route), then moving, then standing.</summary>
        internal static YieldPriority Priority(bool executing, bool holder, float planarSpeed, bool moverMoving)
        {
            if (executing) return YieldPriority.Executing;
            if (holder) return YieldPriority.PortalHolder;
            if (planarSpeed >= 0.6f || moverMoving) return YieldPriority.Moving;
            return YieldPriority.Stationary;
        }

        /// <summary>
        /// Lane of a link, as the legacy lanes (YieldPolicy.InLane): 2.5 m behind the entry to 1 m past the exit, 0.9 m either
        /// side (rounded ends); a link without a planar axis (a straight drop) is a 1.5 m circle around its entry.
        /// </summary>
        internal static bool InLinkLane(float px, float py, float pz, V3 entry, V3 exit)
            => YieldPolicy.InLane(px, py, pz, entry.X, entry.Y, entry.Z, exit.X, exit.Y, exit.Z, exit.X - entry.X, exit.Z - entry.Z);
    }
}
