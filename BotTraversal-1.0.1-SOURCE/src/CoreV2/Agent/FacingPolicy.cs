#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC170c: when the agent turns the body itself (MotionDriver.TurnBody) instead of only asking BotSteering.
    /// Raid 20261113-214038: the Vault entry was blocked on "heading" 59 times (13 - 30 degrees off for seconds) and
    /// the bodies walked sideways into the obstacles; SAIN's smooth-turn patch and other look writers own the
    /// steering of many bots, so the target set through LookToDirection is often not where the body turns.
    ///   precise (Vault / Climb run-in, and the last metres of the lead-in): turn at once, at TurnRateDegrees, down
    ///     to PreciseDeadband - the entry needs 8 / 12 degrees;
    ///   loose (Walk, Drop, a long lead-in): give the steering LooseStuckSeconds, then turn if the body is still
    ///     more than LooseErrorDegrees off the way it walks.
    /// No Unity types.
    /// </summary>
    internal static class FacingPolicy
    {
        internal const float TurnRateDegrees = 540f;
        internal const float PreciseDeadband = 1.5f;
        internal const float LooseErrorDegrees = 20f, LooseStuckSeconds = 0.3f;
        internal const float LeadInFaceObstacleMetres = 0.8f;

        /// <summary>The signed step toward the error this frame: the error itself, clamped to the step; 0 within 0.05 degrees.</summary>
        internal static float Step(float errorDegrees, float maxStepDegrees)
        {
            if (float.IsNaN(errorDegrees) || float.IsNaN(maxStepDegrees) || maxStepDegrees <= 0f) return 0f;
            if (Math.Abs(errorDegrees) < 0.05f) return 0f;
            return Math.Max(-maxStepDegrees, Math.Min(maxStepDegrees, errorDegrees));
        }

        /// <summary>Turn the body directly this frame?</summary>
        internal static bool Direct(bool precise, float absErrorDegrees, float wrongForSeconds)
        {
            if (float.IsNaN(absErrorDegrees)) return false;
            return precise ? absErrorDegrees > PreciseDeadband : absErrorDegrees > LooseErrorDegrees && wrongForSeconds >= LooseStuckSeconds;
        }

        /// <summary>
        /// Lead-in: walk facing where it goes while the run-in point is farther than LeadInFaceObstacleMetres (RC170
        /// faced the obstacle the whole way: the bot walked backwards or sideways for metres), then face the obstacle.
        /// </summary>
        internal static bool LeadInFacesObstacle(float toRunInPointMetres) => !(toRunInPointMetres > LeadInFaceObstacleMetres);
    }
}
