#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC175c: how long Core v2's own bots took to cross a link (OutcomeLedger, crossed only), per ExperienceKey.</summary>
    internal struct BotPace
    {
        public int Timed;        // crossings timed
        public float Seconds;    // their mean (the last MeanWindow weigh the most)
    }

    /// <summary>
    /// RC175c (raid 20261122-123724: from one side the bots went over a parked vehicle's roof - a Climb and a DropDown - and
    /// never through its 4.45 m crouch passage): a link's cost read the player's own crossing time, and the bots take far
    /// longer than the player over a Climb or a DropDown (the run-in, the action and the landing: 2.5 - 3.3 s against the
    /// player's 1.43 s on the Climb, 2.2 - 2.5 s against 0.67 s on the DropDown) while their crouch walks went at the
    /// player's pace or faster. A link's cost now reads the bots' own mean crossing time once 3 are timed; before that,
    /// the player's time, but never under the bots' usual time for the class (the lower quartile of their crossings in
    /// that raid: 1.45 s for a Vault or Climb, 1.85 s for a DropDown). Pure (offline-tested).
    /// </summary>
    internal static class BotPacePolicy
    {
        internal const int MinTimed = 3, MeanWindow = 20;
        internal const float MinSeconds = 0.2f, MaxSeconds = 30f;
        internal const float VaultClimbFloor = 1.45f, DropFloor = 1.85f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>A crossing time worth keeping (not a zero, a missing start, or a crossing that waited minutes).</summary>
        internal static bool Usable(float seconds) => Finite(seconds) && seconds >= MinSeconds && seconds <= MaxSeconds;

        /// <summary>The mean with one more crossing (a running mean, then a moving one over the last MeanWindow).</summary>
        internal static float Mean(float mean, int timed, float seconds)
            => timed <= 0 || !Finite(mean) ? seconds : mean + (seconds - mean) / Math.Min(timed + 1, MeanWindow);

        /// <summary>Enough of the bots' own crossings to cost the link by them.</summary>
        internal static bool Timed(BotPace p) => p.Timed >= MinTimed && Usable(p.Seconds);

        /// <summary>The bots' usual least time for the class (0: none).</summary>
        internal static float Floor(EdgeClass c) => c == EdgeClass.VaultClimb ? VaultClimbFloor : c == EdgeClass.Drop ? DropFloor : 0f;

        /// <summary>The player's learned time, never under the class floor (a missing time stays as it is).</summary>
        internal static float Prior(EdgeClass c, float learned) => Finite(learned) && learned > 0f ? Math.Max(learned, Floor(c)) : learned;

        /// <summary>Each edge with a key gets its bots' pace; a chain (its key is its first leg's) never does.</summary>
        internal static int Attach(List<TraversalEdge> edges, Dictionary<string, BotPace> paces)
        {
            int n = 0;
            if (edges == null || paces == null) return 0;
            foreach (TraversalEdge e in edges)
            {
                if (e == null || e.Key == null || e.Chain != null || e.Legs != null) continue;
                if (paces.TryGetValue(e.Key, out BotPace p)) { e.Pace = p; n++; }
            }
            return n;
        }
    }
}
