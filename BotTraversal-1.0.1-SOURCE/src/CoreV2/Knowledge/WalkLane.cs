#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC169f: the lane the player walked through a WalkThrough / PhysicalCorridor, kept with the imported edge.
    /// Raid 20261113-151137: #153 (the reverse rugged passage) failed 7 of 8 times because the Walk executor steered
    /// along one straight line from the staging point to the settle point, starting up to 1.6 m from the staging point
    /// on any side. The passage starts by going east around the end of a concrete fence and only then turns north; the
    /// straight line led the body up the wrong (west) side of the fence. The legacy follower crossed the same record
    /// 4 of 4 times in that raid: it treats the settled start only as the approach point, takes the raw start as the
    /// physical entry and follows the recorded corridor points. The same data is kept here: settled start, raw start,
    /// corridor samples, raw end, settled end. Pure (no Unity types), offline-tested.
    /// </summary>
    internal static class WalkLane
    {
        internal const float MinSpacingMetres = 0.15f;   // nearer points are the same point
        internal const float MaxOffsetMetres = 2.5f;     // a sample further from the entry-exit line is not part of this passage
        internal const float MaxVerticalMetres = 2.0f;
        internal const float BackstepMetres = 0.3f;      // a sample this far behind the last one (along entry-exit) is dropped
        internal const float EndSlackMetres = 0.5f;
        internal const int MaxPoints = 24;

        /// <summary>
        /// Entry, then the raw start, the corridor samples and the raw end that belong to the passage, then the exit.
        /// Always at least entry and exit; a lane more than twice the straight span (plus 2 m) falls back to those two.
        /// </summary>
        internal static List<V3> Build(V3 entry, V3 exit, V3 rawStart, V3 rawEnd, List<V3> samples)
        {
            var lane = new List<V3> { entry };
            V3 span = exit - entry;
            float length = span.PlanarLength;
            if (length < 1e-3f || float.IsNaN(length)) { lane.Add(exit); return lane; }
            V3 u = span.PlanarUnit;
            float lastT = 0f;
            Offer(lane, entry, exit, u, length, rawStart, ref lastT);
            if (samples != null) foreach (V3 s in samples) Offer(lane, entry, exit, u, length, s, ref lastT);
            Offer(lane, entry, exit, u, length, rawEnd, ref lastT);
            if (lane.Count > 1 && (exit - lane[lane.Count - 1]).PlanarLength < MinSpacingMetres) lane[lane.Count - 1] = exit;
            else lane.Add(exit);
            if (PlanarLength(lane) > 2f * length + 2f) return new List<V3> { entry, exit };
            while (lane.Count > MaxPoints)
                for (int i = lane.Count - 2; i > 0 && lane.Count > MaxPoints; i -= 2) lane.RemoveAt(i);
            return lane;
        }

        private static void Offer(List<V3> lane, V3 entry, V3 exit, V3 u, float length, V3 p, ref float lastT)
        {
            if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z)) return;
            V3 r = p - entry;
            float t = r.X * u.X + r.Z * u.Z;
            float lateral = Math.Abs(r.X * -u.Z + r.Z * u.X);
            if (t < -EndSlackMetres || t > length + EndSlackMetres || lateral > MaxOffsetMetres) return;
            float f = t / length;
            f = f < 0f ? 0f : f > 1f ? 1f : f;
            if (Math.Abs(p.Y - (entry.Y + (exit.Y - entry.Y) * f)) > MaxVerticalMetres) return;
            if (t < lastT - BackstepMetres) return;
            if ((p - lane[lane.Count - 1]).PlanarLength < MinSpacingMetres) return;
            lane.Add(p);
            if (t > lastT) lastT = t;
        }

        internal static float PlanarLength(List<V3> lane)
        {
            float total = 0f;
            if (lane == null) return 0f;
            for (int i = 1; i < lane.Count; i++) total += (lane[i] - lane[i - 1]).PlanarLength;
            return total;
        }

        internal const float EntryWalkMetres = 1.5f;     // the body may first walk to the lane's start (takeover radius up to 1.6 m)

        /// <summary>
        /// Length the Execute time limit is computed from: the straight staging-to-settle span, plus what the lane adds
        /// over its own entry-exit chord, plus the walk to the lane's start.
        /// </summary>
        internal static float WalkSpan(float straight, List<V3> lane)
        {
            if (float.IsNaN(straight) || straight < 0f) straight = 0f;
            float extra = 0f;
            if (lane != null && lane.Count >= 2)
            {
                float chord = (lane[lane.Count - 1] - lane[0]).PlanarLength;
                extra = Math.Max(0f, PlanarLength(lane) - chord);
            }
            return straight + extra + EntryWalkMetres;
        }

        /// <summary>More than the two ends: the executor has a learned lane to follow.</summary>
        internal static bool HasShape(List<V3> lane) => lane != null && lane.Count > 2;
    }
}
