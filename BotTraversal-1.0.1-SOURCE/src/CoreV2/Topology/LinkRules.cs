#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>RC166 pure rules for private links (offline-tested).</summary>
    internal static class LinkRules
    {
        internal const int AreaWalk = 30, AreaDrop = 29, AreaVaultClimb = 28, AreaJump = 27;
        internal const float MatchXZ = 0.35f, MatchY = 0.8f;
        internal const float ImpossibleSpeed = 7f;        // faster than any sprint along the NavMesh
        internal const float PhysicalNearMetres = 1.0f;

        internal static int AreaOf(EdgeClass c)
        {
            switch (c)
            {
                case EdgeClass.Drop: return AreaDrop;
                case EdgeClass.VaultClimb: return AreaVaultClimb;
                case EdgeClass.Jump: return AreaJump;
                default: return AreaWalk;
            }
        }

        internal static int AllAreasMask => (1 << AreaWalk) | (1 << AreaDrop) | (1 << AreaVaultClimb) | (1 << AreaJump);

        internal static bool Near(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz <= MatchXZ * MatchXZ && Math.Abs(ay - by) <= MatchY;
        }

        /// <summary>Does a path use the link start -> end (two consecutive corners at its endpoints)?</summary>
        internal static bool PathUsesLink(float[] xs, float[] ys, float[] zs, int count, V3 start, V3 end)
        {
            for (int i = 0; i + 1 < count; i++)
                if (Near(xs[i], ys[i], zs[i], start.X, start.Y, start.Z) && Near(xs[i + 1], ys[i + 1], zs[i + 1], end.X, end.Y, end.Z))
                    return true;
            return false;
        }

        /// <summary>
        /// Who may see BT areas. RC166 is observation mode: nobody (0). Later RCs pass the executor-ready
        /// classes for eligible bots.
        /// </summary>
        internal static int VisibleAreas(bool observationMode, bool eligible, int executorsReadyMask, int categoryAllowedMask, int coolingDownMask)
        {
            if (observationMode || !eligible) return 0;
            return executorsReadyMask & categoryAllowedMask & ~coolingDownMask & AllAreasMask;
        }

        /// <summary>
        /// Physical leak rule: a bot without a BT executor reached the link's settle point after passing its
        /// staging point faster than the plain NavMesh allows (baseline path / 7 m/s), or - when the plain
        /// NavMesh does not connect the two at all - faster than straight distance / 1.5 m/s + 1.5 s.
        /// </summary>
        internal static bool IsPhysicalLeak(float elapsedSeconds, float straight, float baselinePathLength)
        {
            if (float.IsNaN(elapsedSeconds) || elapsedSeconds < 0f) return false;
            if (float.IsInfinity(baselinePathLength) || float.IsNaN(baselinePathLength))
                return elapsedSeconds < Math.Max(2f, straight / 1.5f + 1.5f);
            if (baselinePathLength < straight + 3f) return false; // plain NavMesh is nearly as short: no evidence
            return elapsedSeconds < baselinePathLength / ImpossibleSpeed;
        }
    }
}
