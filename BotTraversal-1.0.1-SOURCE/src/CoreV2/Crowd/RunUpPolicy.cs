#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC173n pure run-up clearance rules (raid 20261120-133137, bigmap). A Jump runs up from up to 6 m behind its takeoff
    /// point (JumpPolicy.MaxRunUpSprintMetres after corrections). At Jump #89 that run-up is the far end of WalkThrough #197
    /// and at Jump #88 the end of PhysicalCorridor #1000075: the followers came out of the passage one after another and
    /// stood in it - every wait spot was refused (inLinkLane / offNavMesh / leadIn), so they waited in place on the staging
    /// point and in the run-up. Knight walked back and forth for 14.8 s (971 degrees, jumpTakeoffMissed, teleported); Ghost,
    /// first in line, could not start while Knight's body stood on the staging point (queueStalled); at #88 Knight could not
    /// sprint through the bodies (jumpCannotSprint) and was teleported, Leon timed out in line and was teleported.
    /// The rules, for every Jump and every bot:
    ///  1. The run-up zone: from JumpZoneBack metres behind the takeoff point to the settle point, within the lane width.
    ///  2. A waiter that does not go next (or while another bot runs in) never waits in it: its wait spots start past it, and
    ///     with no spot there it steps back or aside (WaitSpotPlanner.TryRetreat) instead of standing where it is.
    ///  3. A link whose exit lies in a Jump's run-up zone is not entered while that Jump's line holds another bot (the
    ///     passage is waited for at its own entry, where there is room), and it is crossed one at a time.
    ///  4. A Jump that cannot run up (crowded, no sprint, missed takeoff, a stalled line) takes a nearby link that needs no
    ///     run-up (Vault / Climb / Walk / Drop from the same takeoff area to the same landing area) - first in the ladder, and
    ///     once per crossing already from the line when the bot waits behind others and that link's line is empty.
    /// </summary>
    internal static class RunUpPolicy
    {
        internal const float ZoneMarginMetres = 1.0f;
        internal const float AheadSearchMetres = 10f;
        internal const float RetreatPastZoneMetres = 1.0f, RetreatStepMetres = 1.0f;
        internal const int RetreatSteps = 5;
        internal const float SideStepMetres = 1.3f, SideStepFarMetres = 2.0f;
        internal const float AlternateEntryMetres = 3f, AlternateSettleMetres = 3f, AlternateSettleDy = 1.2f, AlternateWalkOnMetres = 8f;
        internal const float LineSplitWaitSeconds = 2.0f;
        internal const int AlternatesPerCrossing = 1;

        /// <summary>
        /// Metres behind the takeoff point a Jump's run-up may reach. RC173s: the Jump executor never walks back (JumpForwardPolicy)
        /// - the run-up starts at the run-up approach point at the furthest (Sprint 4.15 m, Run 1.75 m), plus the margin (was the
        /// longest run-up after corrections, 6 m / 3.2 m).
        /// </summary>
        internal static float JumpZoneBack(bool sprint)
            => Agent.JumpPolicy.RunUpApproachMetres(sprint) + ZoneMarginMetres;

        /// <summary>Is a point in the run-up zone (takeoff - back ... settle, LaneHalfWidth either side, on either end's level)?</summary>
        internal static bool InZone(V3 p, V3 takeoff, V3 settle, float back) => WaitSpotPolicy.InLeadInLane(p, takeoff, settle, back);

        /// <summary>
        /// Rule 2: may this waiter stand where it is? Not in the run-up zone when it is not next (index >= 1) or while
        /// another bot runs in. The first in line, with nobody running in, may (it runs up from there).
        /// </summary>
        internal static bool MayWaitHere(bool inZone, int queueIndex, bool otherRunningIn)
            => !inZone || (queueIndex <= 0 && !otherRunningIn);

        /// <summary>
        /// RC209 (raid 20261129-214646, Interchange, 769.8 s): leg 2 of chain #700007 (Climb #43) starts on a trailer bed
        /// that is off the NavMesh. The bot that landed there from leg 1 and had to leave the other leg's lane got a "retreat"
        /// spot 0.66 m below, in a ground pocket beside the bed (the plain path from there leads 194 m round), walked off the
        /// bed into it and the trail then went the long way. A body that does not stand on the plain NavMesh (no plain NavMesh
        /// within <see cref="RetreatBodyFloorMetres"/> of its feet) has no floor to step back along: it waits where it is.
        /// </summary>
        internal const float RetreatBodyFloorMetres = 0.5f;

        internal static bool MayRetreat(bool bodyOnPlainNavMesh) => bodyOnPlainNavMesh;

        /// <summary>Rule 2: the k-th retreat distance behind the takeoff point (past the zone, 1 m apart).</summary>
        internal static float RetreatBack(float zoneBack, int k) => zoneBack + RetreatPastZoneMetres + RetreatStepMetres * Math.Max(0, k);

        /// <summary>
        /// Rule 3: hold this link at its entry - its exit lies in another line's Jump run-up zone and that line holds a bot
        /// other than this one.
        /// </summary>
        internal static bool HoldForRunUpAhead(bool sameLine, int othersInLine, bool exitInZone)
            => !sameLine && othersInLine > 0 && exitInZone;

        /// <summary>Rule 3: a Walk link whose exit is in a Jump's run-up zone is crossed one body at a time (no follow spacing).</summary>
        internal static bool FollowSpacing(bool walk, bool exitInRunUp) => walk && !exitInRunUp;

        /// <summary>Rule 4: the failure is the run-up's (or the crowded line's) - a link without a run-up is tried first.</summary>
        internal static bool RunUpFailure(EdgeClass cls, string detail)
            => cls == EdgeClass.Jump && (detail == "jumpCannotSprint" || detail == "jumpTakeoffMissed" || detail == "jumpEntryNotAcquired" ||
                                         detail == "queueStalled" || detail == "queueTimeout" || detail == "approachStalled");

        /// <summary>Rule 4: a class that needs no run-up.</summary>
        internal static bool NeedsNoRunUp(EdgeClass c) => c == EdgeClass.VaultClimb || c == EdgeClass.Walk || c == EdgeClass.Drop;

        /// <summary>
        /// Rule 4: does a link fit as the Jump's stand-in - its entry within 3 m of the takeoff point, and its settle point
        /// within 3 m (1.2 m of height) of the Jump's, or a plain NavMesh walk of at most 8 m from it (NaN: no path).
        /// </summary>
        internal static bool AlternateFits(float entryGap, float settleGap, float settleDy, float walkOn)
        {
            if (float.IsNaN(entryGap) || entryGap > AlternateEntryMetres) return false;
            if (!float.IsNaN(settleGap) && settleGap <= AlternateSettleMetres && !float.IsNaN(settleDy) && Math.Abs(settleDy) <= AlternateSettleDy) return true;
            return !float.IsNaN(walkOn) && walkOn <= AlternateWalkOnMetres;
        }

        /// <summary>Rule 4 from the line: a Jump waiter behind others for 2 s takes a free stand-in link (once per crossing).</summary>
        internal static bool SplitLine(EdgeClass cls, int queueIndex, float waitedSeconds, bool alternateLineEmpty, int alternatesThisCrossing)
            => cls == EdgeClass.Jump && queueIndex >= 1 && !float.IsNaN(waitedSeconds) && waitedSeconds >= LineSplitWaitSeconds &&
               alternateLineEmpty && alternatesThisCrossing < AlternatesPerCrossing;
    }
}
