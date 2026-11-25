#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC195 pure rules of a temporary Drop's run-in (the player's breadcrumbs from the staging point to the entry, then the
    /// settle point; TrailPolicy.DropRunIn): where on the lane a crouched run-in goes down, when the body has got there, and
    /// the direction kept in the air or on the far side. Offline-tested; DropExecutor runs the same code.
    /// </summary>
    internal static class DropRunInPolicy
    {
        /// <summary>
        /// Pure pursuit lookahead on a run-in: half the Walk lane's (WalkPolicy.LookaheadMetres). The run-in exists where the
        /// player's line matters (raid 20261125-164829: with 1 m the pursuit point cut its bend at the gap by 0.13 m); a
        /// Walk lane between walls keeps the longer one.
        /// </summary>
        internal const float LookaheadMetres = 0.5f;

        /// <summary>The lane arc nearest the crouch point (NaN without a lane or a finite point).</summary>
        internal static float CrouchArc(Lane lane, float x, float z)
        {
            if (lane == null || lane.Count < 2 || !Finite(x) || !Finite(z)) return float.NaN;
            LanePolicy.Projection p = LanePolicy.Project(lane, 0, lane.Count - 2, x, z);
            return float.IsInfinity(p.Distance) ? float.NaN : Math.Max(0f, Math.Min(p.Arc, lane.Total));
        }

        /// <summary>The body is on the run-in (its start reached) at or past the crouch arc; NaN arc: at once.</summary>
        internal static bool CrouchDue(bool entryPending, float along, float crouchArc)
        {
            if (!Finite(crouchArc)) return true;
            return !entryPending && Finite(along) && along >= crouchArc;
        }

        /// <summary>The lane's last segment direction (planar unit); false when it has none.</summary>
        internal static bool LastAxis(Lane lane, out float ax, out float az)
        {
            ax = az = 0f;
            if (lane == null || lane.Count < 2) return false;
            int n = lane.Count;
            float dx = lane.X[n - 1] - lane.X[n - 2], dz = lane.Z[n - 1] - lane.Z[n - 2];
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (!Finite(len) || len < 1e-4f) return false;
            ax = dx / len; az = dz / len;
            return true;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
