#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC254 (raid 20261210-154126, 727 - 745 s): a general bot jumped onto a raised top twice and both times rose too little
    /// (0.71 - 0.74 m against 1.16 m on the jump that crossed); the body slid past the landing and fell 1.75 m to the floor
    /// beside the top. The executor reported jumpFellShort, and the arbiter's unstick step walked the body to the nearer end -
    /// the settle point on the top. Its arrival test was planar only, so the body standing on the floor under the top
    /// "arrived": the failure became a crossing (unstuckToExit), the outcome ledger counted it, and the leg chain started its
    /// next leg (the walk along the top) from the floor, which failed at once (fellBelowCorridor).
    ///
    /// An end is reached only at its height: a body more than <see cref="BelowEndMetres"/> under the settle point stands on
    /// another floor (a Drop excepted - it lands below its lip by design and has its own lower-landing rules). Such a body is
    /// not walked on to the end it cannot climb to: it routes on from the floor it stands on, and the crossing stays a
    /// failure. A leg chain likewise never starts its next leg from under the leg just finished. Pure, offline-testable.
    /// </summary>
    internal static class RecoveryEndPolicy
    {
        internal const float BelowEndMetres = 1.0f;
        internal const string BelowExit = "belowExit";

        /// <summary>The body stands more than <see cref="BelowEndMetres"/> under an end (NaN heights: not known as below).</summary>
        internal static bool Below(float bodyY, float endY)
            => !float.IsNaN(bodyY) && !float.IsNaN(endY) && endY - bodyY > BelowEndMetres;

        /// <summary>
        /// The unstick step toward the settle point: the body is under it on another floor (not a Drop). The step ends there -
        /// the crossing is a failure routed around from where the body stands.
        /// </summary>
        internal static bool UnderSettle(EdgeClass cls, float bodyY, float settleY) => cls != EdgeClass.Drop && Below(bodyY, settleY);

        /// <summary>The unstick step reached its end: planar within <paramref name="arriveMetres"/>, grounded, and (toward the settle point) at its floor.</summary>
        internal static bool Arrived(float planar, float arriveMetres, bool grounded, bool toSettle, EdgeClass cls, float bodyY, float endY)
            => planar <= arriveMetres && grounded && !(toSettle && UnderSettle(cls, bodyY, endY));

        /// <summary>A leg chain's next leg starts only from the end of the leg just finished, not from a floor under it.</summary>
        internal static bool NextLegFromBelow(EdgeClass finished, float bodyY, float legEndY) => finished != EdgeClass.Drop && Below(bodyY, legEndY);
    }
}
