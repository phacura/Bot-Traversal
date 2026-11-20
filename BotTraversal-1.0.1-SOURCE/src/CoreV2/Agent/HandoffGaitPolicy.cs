#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173p pure gait rules for a passage that hands over to a run-up link (RC173g hand-over). Raid 20261120-153333, bigmap:
    ///  - WalkThrough #197 -> Vault #126 (290 - 300 s): Leon and Knight came out of the passage at 5.3 / 3.3 m/s (sprinting),
    ///    1 m before the vault point. The entry window is 0.34 m deep and must hold for 0.06 s: they ran through it, walked
    ///    back and ran in again (Leon 401 degrees, Knight 398, circling, 5.3 - 5.5 s). Ghost came out at 2.7 m/s without
    ///    sprint and vaulted at once (3.1 s, 5 degrees).
    ///  - PhysicalCorridor #1000046 -> Jump #88 (509 - 536 s): Leon and Knight ran the passage sprinting and jumped at once
    ///    (1.4 - 1.5 s). Chris and Ghost had been held at the passage entry (RC173n rule 3), walked it at a run (2.6 m/s) and
    ///    reached the takeoff in the Run state - a Sprint jump: Chris ran past, walked 4 m back and ran up again (6.5 s, 355
    ///    degrees); Ghost missed three times and took Climb #31 beside it (10 + 13.8 s, 901 degrees).
    /// The rules, for every passage and every run-up link:
    ///  1. A passage that hands over to a Sprint jump is the jump's run-up: it is run at a sprint (outside its precision
    ///     moments, never crouched), so the body reaches the takeoff already sprinting.
    ///  2. A passage that hands over to a Vault / Climb brakes for the run-in: from RunInBrakeMetres before the vault point,
    ///     sprint off and at most the precision speed, so the body enters the 0.34 m window slowly enough to be taken.
    /// </summary>
    internal static class HandoffGaitPolicy
    {
        internal const float RunInBrakeMetres = 3.5f;
        internal const float RunInBrakeSpeed = WalkPolicy.PrecisionSpeed;

        internal enum Gait { None, Sprint, Brake }

        /// <summary>
        /// The gait of this frame. forwardToStart: the body along the run-up link's direction from its raw start (negative:
        /// before it; NaN: unknown).
        /// </summary>
        internal static Gait Of(bool armed, bool sprintJump, bool runIn, float forwardToStart, bool precision, bool crouched)
        {
            if (!armed || crouched) return Gait.None;
            if (runIn) return !float.IsNaN(forwardToStart) && forwardToStart >= -RunInBrakeMetres ? Gait.Brake : Gait.None;
            if (sprintJump && !precision) return Gait.Sprint;
            return Gait.None;
        }
    }
}
