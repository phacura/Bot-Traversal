#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC250 (raid 20261210-120430, a walk-through on a large map): a teammate whose own logic ran to cover and then healed
    /// stood 0.86 m from the walk-through's staging point for 18 s. The next teammate, first in line 2.1 m behind it, was
    /// admitted (the body was just outside the 0.8 m body-blocked radius), could not reach the staging point, failed its
    /// approach twice by the time limit and gave the step up.
    ///
    /// The rule: a body standing still (planar speed below <see cref="StillSpeed"/>) within <see cref="Metres"/> of the
    /// staging point, not behind the waiting bot along the link, occupies it. While it does, the waiting bot's queue and
    /// approach never fail by a stall or the time limit; the time occupied (at most <see cref="MaxWaitSeconds"/>) is added to
    /// the limit. Only for a trail step (a teammate on the player's way); a bot's own route keeps its limits. After that the step is given back with <see cref="Reason"/>, which is set aside, never counted: the step
    /// stays owed. Pure, offline-testable.
    /// </summary>
    internal static class StagingOccupiedPolicy
    {
        internal const float Metres = 1.0f;
        internal const float StillSpeed = 0.3f;
        internal const float MaxWaitSeconds = 12f;
        internal const float HoldBackMetres = 1.2f;   // the waiting bot stops this far from the occupying body
        internal const string Reason = "stagingOccupied";

        /// <summary>A body this close to the staging point and standing still occupies it.</summary>
        internal static bool Occupied(float bodyMetres, float bodySpeed)
            => !float.IsNaN(bodyMetres) && bodyMetres <= Metres && !float.IsNaN(bodySpeed) && bodySpeed < StillSpeed;

        /// <summary>The waiting bot still waits for the occupied staging point.</summary>
        internal static bool Waits(bool occupied, float occupiedSeconds) => occupied && !(occupiedSeconds > MaxWaitSeconds);

        /// <summary>The waiting bot gives the step back (not counted): the staging point stayed occupied too long.</summary>
        internal static bool GivesUp(bool occupied, float occupiedSeconds) => occupied && occupiedSeconds > MaxWaitSeconds;

        /// <summary>Seconds added to the queue / approach limit: the time the staging point was occupied, at most the wait.</summary>
        internal static float ExtraSeconds(float occupiedSeconds)
            => float.IsNaN(occupiedSeconds) || occupiedSeconds <= 0f ? 0f : Math.Min(MaxWaitSeconds, occupiedSeconds);

        /// <summary>The waiting bot walks on toward the staging point (false: it stands, the occupying body is near).</summary>
        internal static bool WalksOn(bool occupied, float toBodyMetres) => !occupied || float.IsNaN(toBodyMetres) || toBodyMetres > HoldBackMetres;

        /// <summary>A trail result reason that is an occupied staging point (never counted toward giving the step up).</summary>
        internal static bool IsOccupied(string reason) => reason != null && reason.EndsWith(Reason, StringComparison.Ordinal);
    }
}
