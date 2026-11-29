#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    internal enum ResumeStrategy { None, AdvanceCorner, ReissueDestination, ConsumerRepath }

    internal enum LadderStep { Reapproach, Detour }

    /// <summary>
    /// RC168 pure rules of the Walk executor and the agent around it (offline-tested): corridor geometry,
    /// takeover radius, completion, progress and drift, resume (rejoin) strategy order, the simple failure
    /// ladder and the handoff-brake measure. No Unity types.
    /// </summary>
    internal static class WalkPolicy
    {
        internal const float LookaheadMetres = 1.0f;
        internal const float CompleteMetres = 0.55f;
        internal const float CompleteLateral = 0.9f;
        internal const float ProgressStepMetres = 0.1f;
        internal const float NoProgressSeconds = 1.5f;
        internal const float MaxLateralMetres = 2.0f;
        internal const float MaxDropBelowMetres = 1.5f;
        internal const float StagingMatchVertical = 1.2f;
        internal const float CooldownSeconds = 60f;
        internal const float ReleaseCooldownSeconds = 600f;
        internal const float AdvanceCornerWaitSeconds = 0.3f;
        internal const float CarrySeconds = 0.25f;

        // RC169c: after a crossing the mover must not head back over the link (raid 20261113-110528: its old path
        // still ran to the first link's top and the bot walked back under the ledge).
        internal const float LookBackWatchSeconds = 2.0f;
        internal const float LookBackBehindMetres = 0.5f;
        internal const float LookBackStagingMetres = 1.5f;
        internal const float LookBackRiseMetres = 1.0f;

        /// <summary>
        /// RC169c: is the mover's next corner back across the link just crossed - behind the exit along the link axis
        /// and either at the entry (staging) or clearly above the body (the top of a drop)?
        /// </summary>
        internal static bool IsLookBack(float nextX, float nextY, float nextZ, float bodyY,
                                        float stagingX, float stagingZ, float settleX, float settleZ)
        {
            float ax = settleX - stagingX, az = settleZ - stagingZ;
            float len = (float)Math.Sqrt(ax * ax + az * az);
            if (len < 1e-3f) return false;
            ax /= len; az /= len;
            float behind = (nextX - settleX) * ax + (nextZ - settleZ) * az;
            if (behind > -LookBackBehindMetres) return false;
            float dx = nextX - stagingX, dz = nextZ - stagingZ;
            return Math.Sqrt(dx * dx + dz * dz) <= LookBackStagingMetres || nextY - bodyY >= LookBackRiseMetres;
        }

        /// <summary>Planar projection of (px,pz) on the corridor start -> end.</summary>
        // ---------------- RC173m: a body already inside a Walk lane ----------------
        // Raid 20261120-121921, WalkThrough #222 (5.1 m): four followers came off the previous chain step and their own moves
        // 1.4 - 2.6 m into the passage before the line admitted them. The approach then walked each one back to the staging
        // point behind it: turned round, stalled (approachStalled x4), Restage walked it out again and Knight was teleported.
        // A body inside the lane is where the walk would take it anyway: it starts there (the lane is cut at the body).
        internal const float InsideWalkMinAlong = 0.3f, InsideWalkEndMargin = 0.5f, InsideWalkLaneMetres = 0.6f, InsideWalkHeight = 0.8f;

        /// <summary>
        /// RC173m: the body is inside the Walk passage - at least 0.3 m past the staging point along it and 0.5 m short of
        /// its end, within 0.6 m of the lane (planar) and 0.8 m of its height there.
        /// </summary>
        internal static bool InsideWalk(float along, float length, float laneDistance, float dyFromLane)
            => !float.IsNaN(along) && !float.IsNaN(length) && !float.IsNaN(laneDistance) && !float.IsNaN(dyFromLane) &&
               length > InsideWalkMinAlong + InsideWalkEndMargin && along >= InsideWalkMinAlong && along <= length - InsideWalkEndMargin &&
               laneDistance <= InsideWalkLaneMetres && Math.Abs(dyFromLane) <= InsideWalkHeight;

        /// <summary>RC173m: the planar distance from a point to a polyline (its nearest segment) and the nearest point on it (height interpolated).</summary>
        internal static float LaneDistance(IList<V3> lane, V3 p, out V3 nearest)
        {
            nearest = p;
            if (lane == null || lane.Count == 0) return float.PositiveInfinity;
            if (lane.Count == 1) { nearest = lane[0]; return PlanarV(lane[0], p); }
            float best = float.PositiveInfinity;
            for (int i = 1; i < lane.Count; i++)
            {
                V3 a = lane[i - 1], b = lane[i];
                float dx = b.X - a.X, dz = b.Z - a.Z, len2 = dx * dx + dz * dz;
                float t = len2 > 1e-6f ? ((p.X - a.X) * dx + (p.Z - a.Z) * dz) / len2 : 0f;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                var q = new V3(a.X + dx * t, a.Y + (b.Y - a.Y) * t, a.Z + dz * t);
                float d = PlanarV(q, p);
                if (d < best) { best = d; nearest = q; }
            }
            return best;
        }

        internal static float LaneDistance(IList<V3> lane, V3 p) => LaneDistance(lane, p, out _);

        private static float PlanarV(V3 a, V3 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dz * dz); }

        internal static void Project(float px, float pz, float sx, float sz, float ex, float ez, out float along, out float lateral, out float length)
        {
            float dx = ex - sx, dz = ez - sz;
            length = (float)Math.Sqrt(dx * dx + dz * dz);
            if (length < 1e-4f) { along = 0f; lateral = (float)Math.Sqrt((px - sx) * (px - sx) + (pz - sz) * (pz - sz)); return; }
            float ux = dx / length, uz = dz / length;
            float rx = px - sx, rz = pz - sz;
            along = rx * ux + rz * uz;
            lateral = rx * -uz + rz * ux;                // signed: left of the corridor is positive
        }

        /// <summary>Distance along the corridor to steer toward (pure pursuit), past the end by a little.</summary>
        internal static float PursuitAlong(float along, float length, float lookahead = LookaheadMetres)
        {
            if (float.IsNaN(along)) along = 0f;
            float target = Math.Max(0f, along) + lookahead;
            return Math.Min(target, length + 0.3f);
        }

        internal static bool IsComplete(float distanceToEnd, float along, float length, float absLateral)
            => distanceToEnd <= CompleteMetres || (along >= length - 0.2f && absLateral <= CompleteLateral);

        /// <summary>Take over this far from the staging point (faster bots a little earlier).</summary>
        internal static float TakeoverRadius(float planarSpeed)
        {
            if (float.IsNaN(planarSpeed) || planarSpeed < 0f) planarSpeed = 0f;
            float r = 0.7f + 0.3f * planarSpeed;
            return r < 0.9f ? 0.9f : r > 1.6f ? 1.6f : r;
        }

        internal const float StoppedShortSeconds = 0.75f, StoppedShortMetres = 4f;

        /// <summary>
        /// RC172b2 (raid 20261117-150620): a trail step (planned by BT, not the mover's own route) whose mover stopped short of
        /// the staging point is walked there by the agent. BotMover stood 1-1.8 m before the van's entry with no path (the
        /// route ended there) and Tracking waited out its 11 s budget, then the trail failed the step and teleported the bot.
        /// Only a planned step (a bot standing near a link its own route merely passes is not taken over), only on the same floor.
        /// </summary>
        internal static bool StoppedShort(bool planned, float stillSeconds, float distanceToStaging)
            => planned && stillSeconds >= StoppedShortSeconds && !float.IsNaN(distanceToStaging) && distanceToStaging <= StoppedShortMetres;

        internal const float StrandedSeconds = 1.5f, StrandedMetres = 6f;   // RC172b3
        internal const float PlannedApproachMetres = 3f;                     // RC172b3

        /// <summary>
        /// RC172b3 (raid 20261117-202849: box 313-316 s, box top 319-321 s, car roof 339-340 s): BT's staging route brakes
        /// about 2 m before its end and stops 1 m short; the agent then waited 0.75 s still (StoppedShort) - the pause and the
        /// hard stop the user saw before every Climb / DropDown. A trail step (planned) whose staging point is this near, on
        /// the same floor (StagingDistance), is walked there by the agent at once.
        /// </summary>
        internal static bool PlannedNear(bool planned, float distanceToStaging)
            => planned && !float.IsNaN(distanceToStaging) && distanceToStaging <= PlannedApproachMetres;

        /// <summary>
        /// RC172b3 (raid 20261117-202849, 359-381 s): a trail step's mover stands still below (or above) its staging point -
        /// another floor, so StoppedShort never fires and Tracking waited its whole budget twice. The step is let go at once
        /// (the trail then chases over the links); a bot standing near a link its own route merely passes is not affected.
        /// </summary>
        internal static bool Stranded(bool planned, float stillSeconds, float planar, float dy)
            => planned && stillSeconds >= StrandedSeconds && !float.IsNaN(planar) && planar <= StrandedMetres && !float.IsNaN(dy) && Math.Abs(dy) > StagingMatchVertical;

        /// <summary>Staging is "reached" only on about the same floor.</summary>
        internal static float StagingDistance(float planar, float dy) => Math.Abs(dy) <= StagingMatchVertical ? planar : float.PositiveInfinity;

        /// <summary>Why the walk failed, or null while it may continue.</summary>
        internal static string Failure(float now, float lastAdvanceAt, float absLateral, float belowCorridor)
            => Failure(now, lastAdvanceAt, absLateral, belowCorridor, NoProgressSeconds);

        /// <summary>RC169: a body blocked by another bot waits up to BlockedNoProgressSeconds (RC163: blocked is not a failure).</summary>
        internal static string Failure(float now, float lastAdvanceAt, float absLateral, float belowCorridor, float noProgressSeconds)
        {
            if (absLateral > MaxLateralMetres) return "lateralDrift";
            if (belowCorridor > MaxDropBelowMetres) return "fellBelowCorridor";
            if (now - lastAdvanceAt > noProgressSeconds) return "noProgress";
            return null;
        }

        internal const float BlockedNoProgressSeconds = 3.0f;

        // RC169e: raid 20261113-134318, the reverse rugged WalkThrough (#153): 43 to 58 wall slides per attempt carried
        // the body 1.3 to 1.6 m off the line onto higher ground 0.8 m before the end, where it stuck (noProgress, then
        // a teleport). Past SlideLateralMetres a slide that leads further out is refused and the body steers back to
        // the line instead.
        internal const float SlideLateralMetres = 0.6f;
        internal const float RecentreLookaheadMetres = 0.5f;
        internal const float SlideOutwardRate = 0.1f;

        /// <summary>Lateral rate of a planar direction (left of the corridor positive, as in <see cref="Project"/>).</summary>
        internal static float LateralRate(float axisX, float axisZ, float dirX, float dirZ) => dirX * -axisZ + dirZ * axisX;

        /// <summary>RC169e: the slide (dirX, dirZ) moves a body already SlideLateralMetres off the line further out.</summary>
        internal static bool SlideOutward(float lateral, float axisX, float axisZ, float dirX, float dirZ)
        {
            if (float.IsNaN(lateral) || Math.Abs(lateral) < SlideLateralMetres) return false;
            return LateralRate(axisX, axisZ, dirX, dirZ) * Math.Sign(lateral) > SlideOutwardRate;
        }

        // RC169e: a walk that stalls in its last quarter on plain NavMesh that reaches the settle point by a short path
        // has crossed (the far side of the rugged passage); it completes instead of failing into a teleport.
        internal const float ExitSideFraction = 0.75f;
        internal const float ExitSideMinPathMetres = 3f;

        /// <summary>RC169e: may a stalled walk complete on the exit side? pathLength is the plain NavMesh path to the settle point.</summary>
        internal static bool ExitSideReached(float along, float length, float pathLength, float planarToEnd)
        {
            if (length < 1e-3f || float.IsNaN(along) || along / length < ExitSideFraction) return false;
            if (float.IsNaN(pathLength) || float.IsInfinity(pathLength)) return false;
            return pathLength <= Math.Max(ExitSideMinPathMetres, 1.5f * planarToEnd + 1f);
        }

        /// <summary>
        /// RC177 (retirement plan, item 8): a hit is a wall the body walks into, Core v2's copy of the legacy ingress rule
        /// (FollowerCapabilityIngressMotionPolicy.WallBlocks): steeper than 0.65 of the up axis, facing the move by more than
        /// 0.10, at a real distance. Pure.
        /// </summary>
        internal static bool WallBlocks(bool hit, double normalY, double opposition, double distance)
            => hit && Finite(normalY) && normalY < .65 && Finite(opposition) && opposition > .10 && Finite(distance) && distance >= 0;
        private static bool Finite(double x) => !double.IsNaN(x) && !double.IsInfinity(x);

        // RC170: the legacy WalkThrough precision gait (FollowerCapabilityIngressMotionPolicy.WalkingLanePrecision,
        // WalkingTurnPrecision, WalkingTurnSpeed, BrakingDistance; NeedsCapabilityWalkThroughPrecision). Off the lane,
        // facing away from the next step, or a lane bend within braking distance: walk (sprint released) at most 0.65.
        // Raid 20261113-173054 #153: the one failure of 15 took over at 4.07 m/s in sprint at the lane mouth, ran 2.4 m
        // past the staging point instead of turning into the lane and ended in lateralDrift; Core v2 had no gait rule.
        internal const float PrecisionSide = 0.22f;
        internal const float PrecisionHeadingDot = 0.94f;     // about 20 degrees
        internal const float PrecisionTurnDot = 0.94f;
        internal const float PrecisionSpeed = 0.65f;          // EFT move speed (0..1)

        /// <summary>Legacy braking distance for a planar speed (m/s): max(1.2, 0.25 + 0.30 v + 0.08 v^2).</summary>
        internal static float BrakingDistance(float speed)
        {
            if (float.IsNaN(speed) || speed < 0f) speed = 0f;
            return Math.Max(1.2f, 0.25f + 0.30f * speed + 0.08f * speed * speed);
        }

        /// <summary>
        /// Should the walk be in precision gait this frame? absSide: distance off the lane (0 while walking to its start);
        /// headingDot: body forward . direction to walk; distanceToTurn / turnDot: the next bend ahead (+inf / 1 for none).
        /// </summary>
        internal static bool Precision(float absSide, float headingDot, float distanceToTurn, float turnDot, float speed)
        {
            if (!float.IsNaN(absSide) && absSide > PrecisionSide) return true;
            if (!float.IsNaN(headingDot) && headingDot < PrecisionHeadingDot) return true;
            return !float.IsNaN(turnDot) && turnDot < PrecisionTurnDot && !float.IsNaN(distanceToTurn) &&
                   distanceToTurn >= -0.15f && distanceToTurn <= BrakingDistance(speed);
        }

        /// <summary>
        /// The next lane vertex ahead of arc position <paramref name="along"/> that bends by more than the precision turn
        /// (pure, over the lane arrays): its distance along the lane and the bend's dot product; +inf / 1 when none.
        /// </summary>
        internal static float NextTurn(float[] xs, float[] zs, float[] arcs, float along, out float turnDot)
        {
            turnDot = 1f;
            if (xs == null || zs == null || arcs == null || xs.Length < 3) return float.PositiveInfinity;
            for (int i = 1; i < xs.Length - 1; i++)
            {
                if (arcs[i] < along - 0.15f) continue;
                float ax = xs[i] - xs[i - 1], az = zs[i] - zs[i - 1], bx = xs[i + 1] - xs[i], bz = zs[i + 1] - zs[i];
                float am = (float)Math.Sqrt(ax * ax + az * az), bm = (float)Math.Sqrt(bx * bx + bz * bz);
                if (am < 1e-3f || bm < 1e-3f) continue;
                float dot = (ax * bx + az * bz) / (am * bm);
                if (dot < PrecisionTurnDot) { turnDot = dot; return arcs[i] - along; }
            }
            return float.PositiveInfinity;
        }

        /// <summary>RC169e: failures a walk may turn into an exit-side completion.</summary>
        internal static bool ExitSideCandidate(string failure) => failure == "noProgress" || failure == "lateralDrift";

        // RC203 (Interchange raid 20261127-112122, the crouched WalkThrough #1000010 up 0.69 m over 0.77 m): the body pushed at
        // the step's face and rose 0.14 m in 1.5 s without gaining along the lane (-0.11 -> -0.12), so noProgress ended the
        // walk; the restart from the same spot crossed in 0.7 s (the same in the raid before, #16). On a lane that rises, a
        // body climbing toward the lane's height is making progress too: each new height ClimbStepMetres above the best one
        // so far restarts the no-progress clock, until the body is within ClimbBelowTopMetres of the lane's top. The clock
        // can be restarted only (top - start) / ClimbStepMetres times, so a body that stops rising still fails as before.
        internal const float ClimbStepMetres = 0.04f, ClimbBelowTopMetres = 0.1f;

        // RC204 (Interchange raid 20261129-134933, 834 - 1053 s, six times): a trail chain went straight from a Jump onto a
        // narrow ledge into a Walk that turned back across it. The body kept the Jump's 2.5 m/s, slid off the ledge and landed
        // 1.1 m below the lane on the ground beside it; the Walk pushed into the face above for 2.5 s (noProgress), then the
        // ladder walked it back to a staging point up on the ledge (approachStalled), took another link up there and teleported
        // it. The fall was under MaxDropBelowMetres (1.5 m), so the walk never said it fell. A grounded body more than
        // FellOffBelowCorridorMetres under the lane where it is, and more than FellOffBelowLaneMetres under both the lane's
        // lowest point and its own start, is off the lane on a floor below: "fellOffLane", at once.
        internal const float FellOffBelowCorridorMetres = 0.8f, FellOffBelowLaneMetres = 0.5f;
        internal const string FellOffLaneReason = "fellOffLane";

        /// <summary>RC204: the lowest lane point, or NaN for no lane.</summary>
        internal static float LaneLow(float[] ys)
        {
            if (ys == null || ys.Length == 0) return float.NaN;
            float low = float.PositiveInfinity;
            foreach (float y in ys) if (!float.IsNaN(y) && y < low) low = y;
            return float.IsPositiveInfinity(low) ? float.NaN : low;
        }

        /// <summary>RC204: a grounded body on a floor below the whole lane and below where it started (not while walking to the lane's start).</summary>
        internal static bool FellOffLane(bool grounded, bool entryPending, float belowCorridor, float laneLow, float startY, float y)
        {
            if (!grounded || entryPending) return false;
            if (float.IsNaN(belowCorridor) || float.IsNaN(laneLow) || float.IsNaN(startY) || float.IsNaN(y) ||
                float.IsInfinity(belowCorridor) || float.IsInfinity(laneLow) || float.IsInfinity(startY) || float.IsInfinity(y)) return false;
            return belowCorridor > FellOffBelowCorridorMetres && laneLow - y > FellOffBelowLaneMetres && startY - y > FellOffBelowLaneMetres;
        }

        /// <summary>RC203: the highest lane point (the lane's top), or NaN for no lane.</summary>
        internal static float LaneTop(float[] ys)
        {
            if (ys == null || ys.Length == 0) return float.NaN;
            float top = float.NegativeInfinity;
            foreach (float y in ys) if (!float.IsNaN(y) && y > top) top = y;
            return float.IsNegativeInfinity(top) ? float.NaN : top;
        }

        /// <summary>RC203: the body rose a step above its best height while still below the lane's top (the caller stores the new best).</summary>
        internal static bool Climbed(float bestY, float y, float laneTop)
        {
            if (float.IsNaN(bestY) || float.IsNaN(y) || float.IsNaN(laneTop) || float.IsInfinity(bestY) || float.IsInfinity(y) || float.IsInfinity(laneTop)) return false;
            return bestY < laneTop - ClimbBelowTopMetres && y >= bestY + ClimbStepMetres;
        }

        /// <summary>Progress bookkeeping: true when "along" improved by a step (the caller stores the new best).</summary>
        internal static bool Advanced(float bestAlong, float along) => along >= bestAlong + ProgressStepMetres;

        /// <summary>
        /// First resume strategy after a crossing: keep the mover's own path (advance its corner index past the
        /// link) when it is the same path the agent took over and something follows the link; otherwise ask the
        /// consumer for the destination again.
        /// </summary>
        internal static ResumeStrategy FirstResume(bool samePath, bool moverHasPath, int cornerCount, int linkEndIndex)
        {
            if (samePath && moverHasPath && linkEndIndex >= 0 && linkEndIndex + 1 < cornerCount) return ResumeStrategy.AdvanceCorner;
            return ResumeStrategy.ReissueDestination;
        }

        internal static ResumeStrategy NextResume(ResumeStrategy current)
        {
            switch (current)
            {
                case ResumeStrategy.AdvanceCorner: return ResumeStrategy.ReissueDestination;
                default: return ResumeStrategy.None;
            }
        }

        /// <summary>RC168 ladder: the first failure on an edge re-approaches it once, the next one detours.
        /// Superseded in RC169 by Arbitration.FailureLadder (kept for the RC168 offline pins).</summary>
        internal static LadderStep Ladder(int failuresOnEdge) => failuresOnEdge <= 1 ? LadderStep.Reapproach : LadderStep.Detour;

        /// <summary>Handoff brake: the bot lost more than half its speed while control went back to its mover.</summary>
        internal static bool IsBrake(float speedBefore, float minSpeedDuringRejoin)
            => speedBefore >= 1.0f && minSpeedDuringRejoin < 0.5f * speedBefore;

        /// <summary>Corner index pair (i, i+1) at or after fromIndex - 1 matching the link, or -1.</summary>
        internal static int FindLinkPair(float[] xs, float[] ys, float[] zs, int count, int fromIndex,
            float sx, float sy, float sz, float ex, float ey, float ez, float matchXZ, float matchY)
        {
            if (xs == null || count < 2) return -1;
            int start = Math.Max(0, fromIndex - 1);
            for (int i = start; i + 1 < count; i++)
                if (Near(xs[i], ys[i], zs[i], sx, sy, sz, matchXZ, matchY) && Near(xs[i + 1], ys[i + 1], zs[i + 1], ex, ey, ez, matchXZ, matchY))
                    return i;
            return -1;
        }

        private static bool Near(float ax, float ay, float az, float bx, float by, float bz, float xz, float y)
        {
            float dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz <= xz * xz && Math.Abs(ay - by) <= y;
        }
    }
}
