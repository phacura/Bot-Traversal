#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173f rolling start (pure, offline-tested; no Unity types). One rule for every crossing that needs a run-in /
    /// run-up (Vault, Climb, Jump): a body that already runs along the travel line, on it and before the trigger window,
    /// goes straight into the run-in / run-up. It does not walk back to the lead-in point first.
    ///
    /// Raid 20261119-143334 (slope WalkThrough -> Vault #126; the same shape as the earlier box Climb): every follower
    /// and general bot arrived running along the line (2.5 - 2.8 m/s, heading 0 - 13 degrees, lateral 0.0 - 0.25 m,
    /// 0.33 - 0.38 m before the raw start). NeedsLeadIn (forward > -0.6 m) sent each one 1.2 m back: it turned round
    /// (facing error 175 - 180 degrees), walked back, turned again and only then vaulted - every #126 start: 5 in that raid,
    /// 1 in raid 20261118-230254. Lead-in walk-backs are kept for what they are for: a body off the line, turned away,
    /// standing, or already inside / past the trigger window.
    ///
    /// The run-in counts the motion it already saw as its forward evidence; the first miss of a rolling start walks back
    /// as before without using up a correction, so a rolling start is never worse than the walk-back it replaces.
    /// </summary>
    internal static class RollingStartPolicy
    {
        // Vault / Climb: moving along the line at least this fast (a walking body at the run-in speed qualifies)
        internal const float VaultMinSpeedAlong = 1.0f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// Vault / Climb: start the run-in rolling. <paramref name="forward"/> / <paramref name="lateral"/> relative to the
        /// raw start and the travel line, <paramref name="headingDegrees"/> body forward vs the line, <paramref name="speedAlong"/>
        /// the planar velocity along the line, <paramref name="leadInMetres"/> the lead-in this start would walk back for.
        /// A standing start (a confined Climb) keeps its own stand point and turn in place.
        /// </summary>
        internal static bool Vault(float forward, float lateral, float headingDegrees, float speedAlong, float leadInMetres)
        {
            if (!Finite(forward) || !Finite(lateral) || !Finite(headingDegrees) || !Finite(speedAlong)) return false;
            if (VaultClimbPolicy.StandingStart(leadInMetres)) return false;
            if (!VaultClimbPolicy.NeedsLeadIn(forward, lateral, leadInMetres)) return false;   // no walk-back to save
            if (forward > VaultClimbPolicy.TriggerFrontier) return false;                       // already in the trigger window: too late to settle in
            if (forward < -leadInMetres) return false;                                          // behind the lead-in point: the lead-in walks forward anyway
            if (Math.Abs(lateral) > VaultClimbPolicy.LeadInLateral) return false;
            if (headingDegrees > VaultClimbPolicy.AlignedDegrees) return false;
            return speedAlong >= VaultMinSpeedAlong;
        }

        /// <summary>The run-in's starting forward for a rolling start: the motion already seen is its forward evidence.</summary>
        internal static float VaultRunInForward0(float forward) => forward - VaultClimbPolicy.ForwardEvidence;

        /// <summary>
        /// Jump: start the run-up rolling - running along the line at the moving-along speed in the gait the jump needs
        /// (Sprint for a Sprint jump), facing and heading along it, on it, and before the takeoff window.
        /// </summary>
        internal static bool Jump(bool sprintJump, float forward, float lateral, float facingDot, float headingDot, float speedAlong,
                                  bool runState, bool sprintState, float runUpMetres)
        {
            if (!Finite(forward) || !Finite(lateral) || !Finite(facingDot) || !Finite(headingDot) || !Finite(speedAlong)) return false;
            if (!JumpPolicy.NeedsLeadIn(forward, lateral, runUpMetres)) return false;   // no walk-back to save
            if (forward > -JumpPolicy.HorizonMaxMetres) return false;                     // inside / past the takeoff window
            if (forward < -runUpMetres) return false;
            if (Math.Abs(lateral) > JumpPolicy.MaxLateral) return false;
            if (facingDot < JumpPolicy.MinFacingDot || headingDot < JumpPolicy.MinHeadingDot) return false;
            if (sprintJump ? !sprintState : !(runState || sprintState)) return false;
            return speedAlong >= JumpPolicy.MovingAlongSpeed;
        }

        /// <summary>A rolling start that overshot: walk back without using up a correction (once).</summary>
        internal static bool FreeMiss(bool rolling, bool missedBefore) => rolling && !missedBefore;
    }
}
