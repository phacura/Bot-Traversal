#nullable disable
using System;
using BotTraversal.CoreV2.Agent;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC240 (raid 20261209-200853, 869.4 - 877.3 s, the player's request: a teammate in a fight must still cross like a
    /// general bot, not break off because it saw an enemy). Two followers were on a chain the player had just walked: one
    /// stood on the ledge between the walk-through and the drop, queued for the drop; the other was 2.4 m from the
    /// walk-through's start. The fight began, the followers' own logic switched to a search, and one second later both steps
    /// were given back to the own logic (RC173w rule 2). The trail counted the give-back as the step's first failure and the
    /// next staging route, issued at once in the fight (the path came back invalid), as the second - the step was given up and
    /// both followers chased the player over the plain NavMesh: 71 m against 25 m along the trail.
    ///
    /// A fight keeps a step that is already near: a step queued for or approached within <see cref="KeepMetres"/> of its
    /// staging point is finished by the agent (the agent holds the body, as for a general bot's crossing), and the middle of a
    /// chain - a body handed on from one step to the next, or standing off the NavMesh - is never given back to an own logic
    /// that cannot walk it. Both at most <see cref="KeepMaxSeconds"/>; after that the RC173w give-back applies. While the
    /// follower fights (and <see cref="FightGraceSeconds"/> after it), a step given back to the own logic, a staging route that
    /// fails, or a step the agent refuses is set aside, not counted: it stays owed and is taken again when the fight lets it.
    /// Pure, offline-testable.
    /// </summary>
    internal static class FightTraversalPolicy
    {
        internal const float KeepMetres = 6f;
        internal const float KeepMaxSeconds = 12f;
        internal const float FightGraceSeconds = 5f;
        internal const float RetrySeconds = 2f;
        internal const float FightRefusalWaitSeconds = 60f;

        internal const string KeptNear = "near", KeptChain = "chain", KeptOffNavMesh = "offNavMesh";

        /// <summary>The follower fights now, or its fight ended less than <see cref="FightGraceSeconds"/> ago (fights flicker).</summary>
        internal static bool Fighting(string combat, float sinceFightEnded)
            => combat != null || (!float.IsNaN(sinceFightEnded) && sinceFightEnded >= 0f && sinceFightEnded < FightGraceSeconds);

        /// <summary>
        /// Why the agent keeps a trail step the own logic would take (null: give it back as before). Only queued or approached
        /// steps; <paramref name="ownFor"/> is how long the own logic has driven the body.
        /// </summary>
        internal static string Keeps(bool fighting, AgentState state, float distanceToStaging, bool chainStep, bool bodyOffNavMesh, float ownFor)
        {
            if (state != AgentState.Queue && state != AgentState.Approach) return null;
            if (float.IsNaN(ownFor) || ownFor < 0f || ownFor >= KeepMaxSeconds) return null;
            if (chainStep) return KeptChain;
            if (bodyOffNavMesh) return KeptOffNavMesh;
            if (!fighting) return null;
            return !float.IsNaN(distanceToStaging) && distanceToStaging >= 0f && distanceToStaging <= KeepMetres ? KeptNear : null;
        }

        /// <summary>The reasons a fight sets a step aside instead of failing it (the own logic took it, its route, a refusal).</summary>
        internal static bool FightReason(string reason)
            => reason != null && (string.Equals(reason, "released:" + OwnAiReleasePolicy.Reason, StringComparison.Ordinal) ||
                                  reason.StartsWith("stagingRoute:", StringComparison.Ordinal) ||
                                  string.Equals(reason, "agentRefused", StringComparison.Ordinal));

        /// <summary>
        /// A trail step's failure counts toward giving it up (false: set aside in a fight, it stays owed). RC250: a route the
        /// own logic refused and a staging point another body stood on are set aside in a fight or not.
        /// </summary>
        internal static bool Counts(string reason, bool attempted, bool fighting) => attempted || !SetAside(reason) && (!fighting || !FightReason(reason));

        /// <summary>RC250: never a failure of the step (RouteRefusalPolicy, StagingOccupiedPolicy). RC252: nor a route the own logic threw away (RouteLostPolicy).</summary>
        internal static bool SetAside(string reason) => RouteRefusalPolicy.IsRefusal(reason) || StagingOccupiedPolicy.IsOccupied(reason) || RouteLostPolicy.IsLost(reason);

        /// <summary>RC181's wait for the own logic, longer in a fight (the step is waited for, not given up).</summary>
        internal static float RefusalWaitSeconds(bool fighting) => fighting ? FightRefusalWaitSeconds : PitFollowerPolicy.OwnAiWaitSeconds;

        // RC241 (raid 20261209-205606, 441 - 445 s and 577 - 581 s): the player stood on a structure the followers below could
        // not walk onto; a fight began. The owed step's staging point was out of the plain NavMesh's reach, so the trail gave
        // each follower its one approach lane along the player's breadcrumbs (RC200); every lane's route failed at once in the
        // fight (pathInvalid, 0 s), and the next decision chased the step (owedUnusable / stagingUnreachable): the step was
        // retired and after the fight all four followers walked 160 - 200 m of plain NavMesh instead of the 22 - 55 m trail.
        // In a fight the trail now never gives an owed step up: no approach lane or step-before is spent, and a step it cannot
        // use is held (still owed, the follower fights where it stands); once the fight is over (FightGraceSeconds after) the
        // step is decided again from where the body is. An approach lane given back in a fight is a lane not yet tried.

        internal const string HoldReason = "fightHold";

        /// <summary>RC241: an unreachable owed step's one approach lane (and its step-before) is tried only outside a fight.</summary>
        internal static bool TriesLane(bool fighting) => !fighting;

        /// <summary>RC241: a chase past an owed step is held in a fight (the step stays owed); other decisions go on.</summary>
        internal static bool HoldsChase(bool fighting, bool chase, bool owes) => fighting && chase && owes;

        /// <summary>RC241: an approach lane given back for a fight's reason is not spent (the step gets its lane after the fight).</summary>
        internal static bool KeepsLane(string reason, bool attempted, bool fighting, int approachOf) => approachOf > 0 && !Counts(reason, attempted, fighting);

        // RC242 (raid 20261209-213412, RC241 live): a follower's own fight moves never used a link (own-path scopes 0 over 69
        // fights) and it chased enemies the long way round. In a fight its moves are planned and steered by the bot's own
        // combat logic, which asks the NavMesh itself and walks its own route - not through the game's GoToPoint the follower's
        // own-path scope watches. The scope that opens the link areas for those queries, the reading of that route and the
        // takeover of a link on it served the general bots only. A follower whose own moves may cross links (a fight or a
        // command, not healing, no BT route) is now treated the same: its own queries see the links, the agent reads the route
        // it follows and crosses a link on it, and the re-plan after the crossing is left to that logic.

        /// <summary>RC242: the bot's own path queries see the links (general bots, or a follower whose own moves may cross them).</summary>
        internal static bool ScopesOwnQueries(bool general, bool follower, bool followerOwnLinks) => general || (follower && followerOwnLinks);

        /// <summary>
        /// RC242: the agent reads the route the bot's own logic follows - a general bot always; a follower while its own moves
        /// may cross links, or while the crossing it took over lies on such a route (to its end).
        /// </summary>
        internal static bool ReadsOwnRoute(bool general, bool followerOwnLinks, bool onOwnRoute) => general || followerOwnLinks || onOwnRoute;

        /// <summary>
        /// RC252: the whole of a follower's own thinking (the game's brain update) sees the links while its own moves may cross
        /// them - whatever logic thinks for it chooses its cover and its way knowing the links, not only the logic RC242 named.
        /// </summary>
        internal static bool ScopesOwnThinking(bool follower, bool followerOwnLinks) => follower && followerOwnLinks;

        /// <summary>
        /// RC244 (live raids 20261209: after a fight the player walked off while a teammate stood 3 - 10 s with its own logic
        /// still running and fell 25 - 50 m behind; the team's 'still while the player moves' target was missed by those seconds).
        /// Measured only, nothing is changed: from the end of a fight the follower is watched until its own following runs
        /// again (the follow logic, or BT routes it), a new fight or a hold starts, it leaves, or the watch ends. Where the
        /// active logic is not known, a body that moved counts as following again.
        /// </summary>
        internal const float AfterFightWatchSeconds = 30f, AfterFightMovedMeters = 1f, AfterFightSampleSeconds = 0.5f;
        internal const float AfterFightHeldSeconds = 2f, AfterFightLeaderAwayMeters = 3f;

        /// <summary>RC244: why the after-fight watch ends now, or null while it goes on.</summary>
        internal static string AfterFightEnd(float seconds, bool gone, bool fightAgain, string hold, bool logicKnown, bool logicFollows,
            bool btDrives, float bodyMoved)
        {
            if (gone) return "gone";
            if (fightAgain) return "fightAgain";
            if (hold != null) return "hold";
            if (btDrives) return "btRoute";
            if (logicKnown ? logicFollows : bodyMoved >= AfterFightMovedMeters) return logicKnown ? "follows" : "moved";
            return seconds >= AfterFightWatchSeconds ? "watchEnded" : null;
        }

        /// <summary>RC244: the follower was held after the fight while the player walked away beyond the follow distance.</summary>
        /// <summary>RC246: a half-second sample in which the body moved under <see cref="AfterFightStillMetres"/> (it stood).</summary>
        internal const float AfterFightStillMetres = 0.25f;
        internal static bool StoodStill(float movedMetres) => !float.IsNaN(movedMetres) && movedMetres < AfterFightStillMetres;

        internal static bool HeldWhileLeaderLeft(float seconds, float leaderMoved, float leaderDistanceMax, float followDistance)
            => seconds >= AfterFightHeldSeconds && leaderMoved >= AfterFightLeaderAwayMeters && leaderDistanceMax > followDistance;
    }
}
