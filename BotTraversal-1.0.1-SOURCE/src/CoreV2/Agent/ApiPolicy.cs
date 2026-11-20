using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>RC173k: pure rules behind the public TraversalApi (BotTraversal.Api).</summary>
    internal static class ApiPolicy
    {
        // A rough expectation for another mod's own timeout: the walk at a run (3 m/s) plus the action of the class
        // (the medians of the raids since RC170: Vault / Climb 1.5 s, Jump 1.0 s, Drop 0.8 s in the air and landing).
        internal const float WalkMetresPerSecond = 3f;
        internal const float VaultClimbSeconds = 1.5f, JumpSeconds = 1.0f, DropSeconds = 0.8f;
        internal const float MinSeconds = 0.5f;

        internal static float ExpectedSeconds(EdgeClass cls, float planarMetres)
        {
            float walk = float.IsNaN(planarMetres) || float.IsInfinity(planarMetres) || planarMetres < 0f ? 0f : planarMetres / WalkMetresPerSecond;
            float action = cls == EdgeClass.VaultClimb ? VaultClimbSeconds : cls == EdgeClass.Jump ? JumpSeconds : cls == EdgeClass.Drop ? DropSeconds : 0f;
            return (float)Math.Round(Math.Max(MinSeconds, walk + action), 2);
        }

        // ---------------- RC173l: external movers (TraversalApi.RegisterSimpleMover / RegisterMover) ----------------

        internal enum MoverSync { None, Suspend, Resume, Forget }

        /// <summary>
        /// RC173l: what an external mover is told this frame. BT takes the body (Approach .. Exit / Recover) of a bot the mover
        /// drives: Suspend once. BT lets go: Resume once. A registration that was disabled (it threw) or removed meanwhile is
        /// not called again: its bots are forgotten.
        /// </summary>
        internal static MoverSync Sync(bool suspended, bool holdsBody, bool drives, bool enabled)
        {
            if (!enabled) return suspended ? MoverSync.Forget : MoverSync.None;
            if (!suspended) return holdsBody && drives ? MoverSync.Suspend : MoverSync.None;
            return holdsBody ? MoverSync.None : MoverSync.Resume;
        }

        /// <summary>A mover id: 1 - 64 characters, no control characters.</summary>
        internal static bool ValidMoverId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 64) return false;
            foreach (char c in id) if (char.IsControl(c)) return false;
            return true;
        }

        // A simple mover gives only its destination: BT plans the way with the links itself. The way is planned again
        // only while the agent is idle (a new array would read as a path change in line) and only when the destination
        // moved, the body left the way, or the way is old.
        internal const float SimpleDestinationMovedMetres = 1.5f;
        internal const float SimpleOffRouteMetres = 4f;
        internal const float SimpleRouteMaxAgeSeconds = 5f;
        internal const float CornerReachedMetres = 0.75f;
        internal const float SimpleReplanMinSeconds = 0.5f;   // a destination that moves every frame (a chase) is planned twice a second at most

        /// <summary>RC173l: plan a simple mover's way again (never while the agent works on it).</summary>
        internal static bool SimpleRouteStale(bool haveRoute, bool agentBusy, float destinationMoved, float offRoute, float age)
        {
            if (!haveRoute) return true;
            if (agentBusy) return false;
            if (age < SimpleReplanMinSeconds) return false;
            return !(destinationMoved <= SimpleDestinationMovedMetres) || !(offRoute <= SimpleOffRouteMetres) || !(age <= SimpleRouteMaxAgeSeconds);
        }

        /// <summary>
        /// RC173l: the corner a body walks to on a planned way: from the last one, on past every corner within 0.75 m of the
        /// body and every one the body is already beyond (its projection on the segment toward the next corner is past it).
        /// </summary>
        internal static int CornerIndex(IList<V3> corners, V3 body, int last)
        {
            if (corners == null || corners.Count == 0) return -1;
            int i = Math.Max(1, Math.Min(last < 0 ? 1 : last, corners.Count - 1));
            if (corners.Count == 1) return 0;
            while (i < corners.Count - 1)
            {
                V3 a = corners[i - 1], b = corners[i];
                float dx = b.X - a.X, dz = b.Z - a.Z, len2 = dx * dx + dz * dz;
                float t = len2 > 1e-6f ? ((body.X - a.X) * dx + (body.Z - a.Z) * dz) / len2 : 1f;
                float bx = body.X - b.X, bz = body.Z - b.Z;
                if (t >= 1f || bx * bx + bz * bz <= CornerReachedMetres * CornerReachedMetres) i++;
                else break;
            }
            return i;
        }

        /// <summary>RC173l: the planar distance from the body to a way (its nearest segment).</summary>
        internal static float DistanceToRoute(IList<V3> corners, V3 body)
        {
            if (corners == null || corners.Count == 0) return float.PositiveInfinity;
            if (corners.Count == 1) return Planar(corners[0], body);
            float best = float.PositiveInfinity;
            for (int i = 1; i < corners.Count; i++)
            {
                V3 a = corners[i - 1], b = corners[i];
                float dx = b.X - a.X, dz = b.Z - a.Z, len2 = dx * dx + dz * dz;
                float t = len2 > 1e-6f ? ((body.X - a.X) * dx + (body.Z - a.Z) * dz) / len2 : 0f;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                float px = a.X + dx * t - body.X, pz = a.Z + dz * t - body.Z;
                float d = (float)Math.Sqrt(px * px + pz * pz);
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>RC173l: the corner a full mover walks on from after the crossing: the one after the link's far end (clamped), -1 for none.</summary>
        internal static int ResumeCorner(int startIndex, int corners)
        {
            if (corners < 2 || startIndex < 0) return -1;
            return Math.Min(startIndex + 2, corners - 1);
        }

        private static float Planar(V3 a, V3 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dz * dz); }
    }
}
