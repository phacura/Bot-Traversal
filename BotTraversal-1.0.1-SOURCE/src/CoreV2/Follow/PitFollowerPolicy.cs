#nullable disable
using System;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>RC172b: what a PIT follower is doing besides following (read by PitTrailDriver).</summary>
    internal struct PitFollowerState
    {
        public bool Alive;
        public bool Enemy;            // EFT memory: an enemy
        public bool UnderFire;
        public bool Grenade;          // throwing or ready to throw
        public bool SurvivalThreat;   // PIT's immediate survival threat
        public bool Medical;          // a med / heal / surgery hands controller
        public bool HandsBusy;        // another hands interaction (loot, inventory)
        public bool Overridden;       // MovementContext overridden state or controls (an EFT animation owns the body)
        public bool Teleporting;      // PIT / BT teleport grace
        public int Command;           // PIT's published command (0: none)
        public string CommandName;
    }

    /// <summary>RC172b2: what BT does with a Core v2 follower's mover when its route ends.</summary>
    internal enum HandBackMode { None, Stop, Route }

    /// <summary>
    /// RC172b (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.4): when BT must not route a Core v2 PIT follower. Healing, a PIT
    /// command (Hold, go to a point, loot), busy hands or an EFT animation: no new BT route; a crossing already in its
    /// corridor is finished (the agent's FinishOnly, as for F12 test bots). Pure.
    /// RC172b2 (raid 20261117-150620, the player's request): combat is no longer a hold. Under fire, with an enemy, a grenade
    /// or a survival threat the follower still follows the player's trail over a crossing (the player hides behind a van:
    /// the teammates come along), and its own combat moves may run over the links too (<see cref="OwnPathLinks"/>).
    /// Combat still keeps the moving-leader chase off and exempts the eight-second guarantee (the fight moves the bot).
    /// </summary>
    internal static class PitFollowerPolicy
    {
        /// <summary>
        /// Why BT holds off this follower, or null when it may route it. While the agent crosses, its own EFT animation
        /// (overridden state), hands and teleport grace are the crossing's, not a reason to stop it.
        /// </summary>
        internal static string HoldReason(in PitFollowerState s, bool agentBusy)
        {
            if (!s.Alive) return "dead";
            if (s.Medical) return "medical";
            if (s.Command != 0) return "command:" + (string.IsNullOrEmpty(s.CommandName) ? s.Command.ToString() : s.CommandName);
            if (agentBusy) return null;
            if (s.HandsBusy) return "hands";
            if (s.Overridden) return "overridden";
            if (s.Teleporting) return "teleport";
            return null;
        }

        /// <summary>RC172b2: the follower is fighting (not a hold: its trail and crossings go on).</summary>
        internal static string CombatReason(in PitFollowerState s)
        {
            if (!s.Alive) return null;
            if (s.Enemy) return "combat";
            if (s.UnderFire) return "underFire";
            if (s.Grenade) return "grenade";
            if (s.SurvivalThreat) return "threat";
            return null;
        }

        /// <summary>
        /// RC172b2: the follower's own moves (EFT's combat layers, a PIT command's walk) may plan over the links, and its agent
        /// crosses them: in combat or under a PIT command, alive and not healing. Plain PIT following never does (the trail).
        /// </summary>
        internal static bool OwnPathLinks(in PitFollowerState s)
            => s.Alive && !s.Medical && (CombatReason(s) != null || s.Command != 0);

        /// <summary>
        /// RC180 (raid 20261123-214610, 189 - 419 s): a follower hit in both legs drew its medical item; the healing mod's
        /// first aid then failed every try (the item was already in its hands), the hands kept the medical controller to the
        /// raid end and PIT walked the bot after the player for minutes - over 100 m and through teleports - while BT held it
        /// as "healing": none of its trail steps ran again. A heal stops the body (PIT stops the mover for its heal decision);
        /// a medical hands controller still held after <see cref="MedicalStaleSeconds"/> on a body that has been walked
        /// <see cref="MedicalStaleMetres"/> or more from where it began no longer holds the follower. Only a new medical hands
        /// controller (the hands changed in between) holds it again.
        /// </summary>
        /// <summary>
        /// RC181 (raid 20261123-225612: Chris at 359.6 s and Knight at 472.4 s, a heal just over): the agent refuses a trail
        /// step while the follower's own AI still drives the body (RC173w rule 2). Two refusals 0.03 s apart gave the step up
        /// as failed twice, and Chris was handed to the plain NavMesh: 233 m round against 46 m along the trail. A refusal for
        /// the own AI is waited out instead: the step stays owed and is offered again, up to 20 s (the liveness soft wait);
        /// then it is given up as before. Any other refusal is counted as before.
        /// </summary>
        internal const string OwnAiRefusal = "ownAi";
        internal const float OwnAiWaitSeconds = 20f;

        internal static bool RefusalWaits(string refusal, float waitedSeconds) => RefusalWaits(refusal, waitedSeconds, OwnAiWaitSeconds);

        /// <summary>RC240: the same wait with its own limit (FightTraversalPolicy.RefusalWaitSeconds: longer in a fight).</summary>
        internal static bool RefusalWaits(string refusal, float waitedSeconds, float limitSeconds)
            => string.Equals(refusal, OwnAiRefusal, StringComparison.Ordinal) && !float.IsNaN(waitedSeconds) && waitedSeconds >= 0f && waitedSeconds < limitSeconds;

        internal const float MedicalStaleSeconds = 12f, MedicalStaleMetres = 3f;

        /// <summary>RC180: the medical hands no longer hold the follower (held that long, walked that far).</summary>
        internal static bool MedicalStale(float heldSeconds, float movedMetres)
            => !float.IsNaN(heldSeconds) && !float.IsNaN(movedMetres) && heldSeconds >= MedicalStaleSeconds && movedMetres >= MedicalStaleMetres;

        /// <summary>A hold ends the BT route (the agent finishes a corridor it is in, then hands the bot back to PIT).</summary>
        internal static bool EndsRoute(string holdReason) => holdReason != null;

        /// <summary>
        /// RC179 (raid 20261123-113711: healing began while the agent watched a link of BT's chase; the agent kept it, the
        /// hand-back waited for it and the healing bot walked BT's old destination over two links): which agent work a hold
        /// ends. A crossing whose body is committed is finished in every case (the agent's FinishOnly). Under a PIT command the
        /// bot's own walk may cross links (<see cref="OwnPathLinks"/>): only BT's trail step ends. Any other hold (healing,
        /// death, an API suppress) ends all agent work: the link watched or waited at lay on a route BT no longer gives.
        /// </summary>
        internal static bool HoldEndsAgentWork(string holdReason, bool ownPathLinks, bool onTrailStep)
            => holdReason != null && (onTrailStep || !ownPathLinks);

        /// <summary>
        /// RC179: the own-path grace (BotMover may re-set a fight's path just after it) is kept only while the bot's own moves
        /// may cross links: a hold that does not let them (healing) ends it at once.
        /// </summary>
        internal static bool KeepsOwnLinkGrace(string holdReason, bool ownPathLinks) => holdReason == null || ownPathLinks;

        /// <summary>
        /// RC173k: a TraversalApi.Suppress handle holds a Core v2 follower as "api:reason" - except while the agent holds the
        /// body (the crossing under way is finished first; the hold applies right after it).
        /// </summary>
        internal static string ApiHold(string suppressReason, bool agentHoldsBody)
            => suppressReason == null || agentHoldsBody ? null : "api:" + suppressReason;

        /// <summary>
        /// RC160 moving-leader chase for a Core v2 follower: no hold, not fighting, no BT route or agent, on the ground. Work
        /// ahead (an owed demonstration, or a BT route) keeps PIT's direct chase off the entry, as RC161 does for the legacy core.
        /// </summary>
        internal static bool MovingFollowEligible(string holdReason, string combatReason, bool btRoute, bool agentBusy, bool grounded)
            => holdReason == null && combatReason == null && !btRoute && !agentBusy && grounded;

        /// <summary>The eight-second guarantee's exemption for a Core v2 follower (2 hard, 1 soft, 0 none). Combat is hard.</summary>
        /// <summary>
        /// RC173q rule 2 (WalkThrough #197, Chris teleported after 20 s in a moving line): a Core v2 bot waiting in a line that
        /// moved within QueueTurnPolicy.LineMovedSeconds is held hard - the agent's own queue limits bound that wait.
        /// </summary>
        internal static int LivenessExemption(string holdReason, string combatReason, bool agentBusy, bool agentWaits, float sinceLineMoved)
        {
            int e = LivenessExemption(holdReason, combatReason, agentBusy, agentWaits);
            return e == 1 && agentWaits && global::BotTraversal.CoreV2.Crowd.QueueTurnPolicy.LineMoving(sinceLineMoved) ? 2 : e;
        }

        internal static int LivenessExemption(string holdReason, string combatReason, bool agentBusy, bool agentWaits)
        {
            if (holdReason != null || combatReason != null) return 2;
            if (agentBusy || agentWaits) return 1;
            return 0;
        }

        internal const float RescueSearchMetres = 4f;       // RC172b3: how far the nearest plain NavMesh point may be
        internal const float RescueOnMeshPlanar = 0.35f, RescueOnMeshVertical = 0.6f;
        internal const string RescueTeleport = "teleport", RescueOnNavMesh = "onNavMesh", RescueNoNavMesh = "noNavMesh";

        /// <summary>
        /// RC172b3: after a leak (or for a stuck body), what the follower needs: nothing on the plain NavMesh, a teleport to
        /// the nearest plain NavMesh point when the body left it, nothing when no NavMesh is near (the watchdog stays the net).
        /// </summary>
        internal static string Rescue(bool sampled, float planarGap, float verticalGap)
        {
            if (!sampled || float.IsNaN(planarGap) || float.IsNaN(verticalGap)) return RescueNoNavMesh;
            return planarGap <= RescueOnMeshPlanar && verticalGap <= RescueOnMeshVertical ? RescueOnNavMesh : RescueTeleport;
        }

        internal const float HandBackStopMetres = 4f;      // TrailPolicy.StopNearLeaderMetres less a step: near the player PIT's formation takes over
        internal const float HandBackShortOfLeaderMetres = 2.5f;

        /// <summary>
        /// RC172b2 (raid 20261117-150620): when BT's route ends, the mover must not keep BT's old target. The mover kept the
        /// staging route of the first van step after the agent crossed the whole chain; the bot walked back into the van,
        /// BotMover snapped it to the staging side and it stood there until the watchdog teleported it (3 snap-backs). PIT
        /// only re-paths on its own rhythm (a stop left the bot still for 46 s in that raid while the player walked on).
        /// None: the bot is teleported or dead; Stop: a hold (PIT's command, healing), Core v2 giving the bot up (as before
        /// RC172b2), the player within 4 m, or a fight (the fight's own moves follow at once; a route toward the player could
        /// lead it into the open); Route: a fresh plain route to 2.5 m short of the player (PIT may replace it at once).
        /// </summary>
        internal static HandBackMode AfterRoute(string why, float leaderPlanar, bool combat)
        {
            string head = Head(why);
            switch (head)
            {
                case "livenessTeleport":
                case "teleport":
                case "dead":
                    return HandBackMode.None;
                case "hold":
                case "nearLeader":
                case "stop":
                case "off":
                case "notOwned":
                case "ownerConflict":
                case "ownerChanged":
                    return HandBackMode.Stop;
            }
            if (combat) return HandBackMode.Stop;
            if (float.IsNaN(leaderPlanar) || float.IsInfinity(leaderPlanar)) return HandBackMode.Stop;
            return leaderPlanar <= HandBackStopMetres ? HandBackMode.Stop : HandBackMode.Route;
        }

        internal static HandBackMode AfterRoute(string why, float leaderPlanar) => AfterRoute(why, leaderPlanar, false);

        /// <summary>
        /// RC202 (raid 20261127-094913: 3 of 21 crossings braked, all three a nearLeader hand-back to Stop with the player
        /// 3.4 / 4.5 / 4.8 m away and still running; the bot stopped dead and was sent after the player again 0.3 - 3 s later).
        /// The user chose (2026-11-27): with the player 4 - 5 m away and moving, the hand-back is a short plain route to 2.5 m
        /// short of the player (PitTrailDriver.HandBackRoute; it falls back to Stop when the plain path is not complete).
        /// Within 4 m, or with the player standing, it stops as before. Every other reason as AfterRoute.
        /// </summary>
        internal static HandBackMode AfterRoute(string why, float leaderPlanar, bool combat, float leaderSpeed)
        {
            if (!combat && Head(why) == "nearLeader" && NearLeaderRoutes(leaderPlanar, leaderSpeed)) return HandBackMode.Route;
            return AfterRoute(why, leaderPlanar, combat);
        }

        /// <summary>RC202: the player beyond 4 m (HandBackStopMetres) and moving (MovingLeaderFollowPolicy.LeaderMovingSpeed, 1 m/s).</summary>
        internal static bool NearLeaderRoutes(float leaderPlanar, float leaderSpeed)
            => !float.IsNaN(leaderPlanar) && !float.IsInfinity(leaderPlanar) && leaderPlanar > HandBackStopMetres &&
               !float.IsNaN(leaderSpeed) && leaderSpeed >= MovingLeaderFollowPolicy.LeaderMovingSpeed;

        /// <summary>
        /// RC203 (factory raid 20261127-114828: hand-over brakes 2 of 5 crossings, 40 %). Both were a nearLeader hand-back to
        /// Stop with the player standing (0.0 / 0.02 m/s) 3.2 / 4.8 m away: the bot landed beside a still player and stopped,
        /// as the follow asks. A Stop next to a still player is the hand-back's own result, not a brake in the hand-over; the
        /// agent logs it as an intended stop (rejoin.intendedStop) and does not count it as a brake. A moving player, a fight
        /// stop, a hold or an unknown speed: a brake as before.
        /// </summary>
        internal static bool IntendedStop(string why, HandBackMode mode, float leaderSpeed)
            => mode == HandBackMode.Stop && Head(why) == "nearLeader" &&
               !float.IsNaN(leaderSpeed) && !float.IsInfinity(leaderSpeed) && leaderSpeed >= 0f && leaderSpeed < MovingLeaderFollowPolicy.LeaderMovingSpeed;

        internal const float IntendedStopSeconds = 1.0f;   // RC203: the crossing's result follows its hand-back within this

        /// <summary>RC203: the intended stop was logged for this crossing (stopAt: its time, negative: none).</summary>
        internal static bool WithinIntendedStop(float stopAt, float now)
            => stopAt >= 0f && !float.IsNaN(now) && now >= stopAt && now - stopAt <= IntendedStopSeconds;

        private static string Head(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return string.Empty;
            int c = reason.IndexOf(':');
            return c > 0 ? reason.Substring(0, c) : reason;
        }
    }
}
