#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>
    /// RC265: teammates keep their distance in a narrow way (a line, not a crowd). Pure (offline-testable).
    ///
    /// Raid 20261213-161936 (a large map, RC264): the player stood on the dormitory stairs' upper landing for 20 s. A follower stops
    /// once it is within 5 m of the player (1.75 m of height), and on those stairs the only place that near is the small middle
    /// landing and the flight above it, so all four walked up into it, pushed into each other and swapped places by yields for
    /// 20 s (78 of 79 yields to a teammate in that stairwell, 20 teammate contacts, one 5.2 s long). When the player came down,
    /// every way out ran through a teammate (pathThroughFixed) and the first yield came 1.5 - 5 s late.
    ///
    /// A follower now looks along the way it walks: a teammate standing on it (within 0.7 m beside it, 1 m of height) within
    /// 1.6 m (more while the follower still moves, to brake) holds it there, behind the teammate, and its own follow does not
    /// walk it on toward the player through the teammate. It walks on once the teammate has moved on (more than 2.2 m ahead, or
    /// 1.5 m while that teammate walks on). Behind a teammate that walks the same way more slowly it never closes in under 1 m.
    /// Only in a narrow way: the NavMesh edge within 0.8 m of the teammate, or a stair flight. In the open the follow goes round.
    /// A teammate coming at the follower (0.5 m/s or more), or one that itself waits behind this follower, is a meeting, not a
    /// line: the collision yield decides it, so two followers never wait for each other.
    /// While the player walks on, a hold lasts at most 4 s (the teammate ahead may be held by something else); the same pair is
    /// then left alone for 8 s.
    ///
    /// RC267: the player stands on the way when the way passes within 1 m of him (a body brushing past him is a
    /// contact); a teammate still within 0.7 m. While a follower waits, a destination whose path runs through the one
    /// it waits behind is refused, and a mover walked on through it is stopped again. A write's path is the way it
    /// gives, else the NavMesh path to a destination within 12 m (a straight line misses a way that bends round the
    /// player at a door).
    /// </summary>
    internal static class ColumnPolicy
    {
        internal const float Lateral = 0.7f, Vertical = 1.0f, MinAhead = 0.2f;
        /// <summary>RC267: how far beside the way the player may stand and still be on it.</summary>
        internal const float PlayerLateral = 1.0f;
        /// <summary>RC267: a destination this near has its NavMesh path looked at, not the straight line.</summary>
        internal const float PathQueryMetres = 12f;
        /// <summary>RC267: a follower's last NavMesh path is reused this long for the same destination from about the same place.</summary>
        internal const float PathCacheSeconds = 0.5f;
        internal const float HoldGap = 1.6f, ReleaseGap = 2.2f;
        internal const float BrakeSecondsPerSpeed = 0.25f, MaxBrakeMetres = 0.6f;
        internal const float FollowGap = 1.0f, FollowReleaseGap = 1.5f;
        /// <summary>A teammate walking on along the way at this speed or more is followed, not waited for.</summary>
        internal const float WalkingOnSpeed = 0.5f;
        /// <summary>A teammate coming at the follower this fast is a head-on meeting (the collision yield's), never a line.</summary>
        internal const float HeadOnSpeed = 0.5f;
        internal const float NarrowEdgeMetres = 0.8f;
        internal const float LeaderMovingHoldSeconds = 4f, PairPauseSeconds = 8f;
        internal const float CheckSeconds = 0.1f;
        /// <summary>Only this much of the way ahead is looked at.</summary>
        internal const float WayMetres = 8f;
        /// <summary>A held follower's own follow may still step back or aside: only a write that ends nearer the player is refused.</summary>
        internal const float ApproachSlack = 0.3f;

        internal const string Hold = "hold", Keep = "keep";
        /// <summary>RC266: the name a wait before the player is logged with.</summary>
        internal const string PlayerName = "player";

        internal const string ReleaseClear = "clear", ReleaseOpen = "open", ReleaseGapReason = "gap", ReleaseTimeout = "timeout", ReleaseHeadOn = "headOn";
        internal const string HoldReason = "columnHold";

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// Where a point lies along a way (xs/ys/zs, the body first): the distance walked to the nearest point of the way to it
        /// (<paramref name="along"/>), how far beside the way it is (planar) and the way's direction there. Only pieces whose
        /// height there is within <see cref="Vertical"/> of the point count (a flight above or below is another way).
        /// False when no piece is near (or the way is too short).
        /// </summary>
        internal static bool Project(float[] xs, float[] ys, float[] zs, int count, float px, float py, float pz,
            out float along, out float lateral, out float dirX, out float dirZ, out float slope)
        {
            along = lateral = dirX = dirZ = slope = float.NaN;
            if (xs == null || ys == null || zs == null || count < 2 || count > xs.Length || count > ys.Length || count > zs.Length) return false;
            float best = float.MaxValue, walked = 0f;
            for (int i = 0; i + 1 < count; i++)
            {
                float ax = xs[i], ay = ys[i], az = zs[i], bx = xs[i + 1], by = ys[i + 1], bz = zs[i + 1];
                float dx = bx - ax, dz = bz - az;
                float len2 = dx * dx + dz * dz, len = (float)Math.Sqrt(len2);
                float t = len2 > 1e-6f ? ((px - ax) * dx + (pz - az) * dz) / len2 : 0f;
                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                float qx = ax + dx * t, qy = ay + (by - ay) * t, qz = az + dz * t;
                if (Math.Abs(py - qy) <= Vertical)
                {
                    float ex = px - qx, ez = pz - qz, d = (float)Math.Sqrt(ex * ex + ez * ez);
                    if (d < best)
                    {
                        best = d; along = walked + len * t; lateral = d;
                        if (len > 1e-3f) { dirX = dx / len; dirZ = dz / len; slope = Math.Abs(by - ay) / len; }
                        else { dirX = dirZ = 0f; slope = 0f; }
                    }
                }
                walked += len;
                if (walked > WayMetres) break;
            }
            return best < float.MaxValue;
        }

        /// <summary>A teammate on the way ahead: near the way (beside and in height) and past the body's first 0.2 m.</summary>
        internal static bool OnWayAhead(float along, float lateral) => OnWayAhead(along, lateral, false);

        /// <summary>RC267: the player is on the way within <see cref="PlayerLateral"/> of it, a teammate within <see cref="Lateral"/>.</summary>
        internal static bool OnWayAhead(float along, float lateral, bool player)
            => Finite(along) && Finite(lateral) && along > MinAhead && along <= WayMetres && lateral <= (player ? PlayerLateral : Lateral);

        /// <summary>A narrow way: the NavMesh edge within 0.8 m of the teammate, or a stair flight.</summary>
        internal static bool Narrow(float edgeMetres, bool flight) => flight || (Finite(edgeMetres) && edgeMetres < NarrowEdgeMetres);

        /// <summary>The gap at which a follower still moving at <paramref name="selfSpeed"/> stops behind a standing teammate.</summary>
        internal static float HoldGapFor(float selfSpeed)
            => HoldGap + (Finite(selfSpeed) && selfSpeed > 0f ? Math.Min(MaxBrakeMetres, selfSpeed * BrakeSecondsPerSpeed) : 0f);

        /// <summary>
        /// Hold (start waiting), Keep (go on waiting), a release reason (stop waiting), or null (nothing to do).
        /// <paramref name="awaySpeed"/>: the teammate's speed along the way, away from the follower.
        /// </summary>
        internal static string Decide(bool held, bool ahead, float gap, float awaySpeed, bool narrow, float selfSpeed, float heldFor, bool leaderMoving)
        {
            if (!ahead || !Finite(gap)) return held ? ReleaseClear : null;
            if (!narrow) return held ? ReleaseOpen : null;
            if (Finite(awaySpeed) && awaySpeed <= -HeadOnSpeed) return held ? ReleaseHeadOn : null;
            bool walkingOn = Finite(awaySpeed) && awaySpeed >= WalkingOnSpeed;
            if (held)
            {
                if (leaderMoving && Finite(heldFor) && heldFor > LeaderMovingHoldSeconds) return ReleaseTimeout;
                return gap > (walkingOn ? FollowReleaseGap : ReleaseGap) ? ReleaseGapReason : Keep;
            }
            return gap <= (walkingOn ? FollowGap : HoldGapFor(selfSpeed)) ? Hold : null;
        }

        /// <summary>A destination write for a waiting follower is refused when it ends nearer the player than the body stands.</summary>
        internal static bool RefusesApproach(float bodyToPlayer, float destinationToPlayer)
            => Finite(bodyToPlayer) && Finite(destinationToPlayer) && destinationToPlayer < bodyToPlayer - ApproachSlack;
    }
}
