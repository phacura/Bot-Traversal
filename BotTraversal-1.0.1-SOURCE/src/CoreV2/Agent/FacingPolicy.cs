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

        // ---------------- RC172c2 ----------------
        // Raid 20261117-231236 (Interchange box and car roof): every box Climb ended with the body 47 - 92 degrees off the
        // travel line (nobody set the look while EFT's ClimbUp owned the body), so the next Climb of the chain turned in
        // place back (82 - 155 degrees in the facing trace); the car roof Climb's waiting bot stood at the obstacle, walked
        // 1.3 m back to the staging point facing away and turned 179 degrees to run in.

        /// <summary>RC172c2: an approach this short whose target lies this far behind the link backs up facing the link.</summary>
        internal const float BackpedalMaxMetres = 2.5f, BackpedalCos = -0.34f;   // about 110 degrees

        /// <summary>
        /// RC172c2: the Approach faces the link direction instead of where it walks - when the target is behind the link
        /// direction and close (a step back for the run-up, not a turn around and back), or in its last
        /// <see cref="LeadInFaceObstacleMetres"/> (the run-in starts lined up, not with a snap turn).
        /// </summary>
        internal static bool ApproachFacesLink(float toX, float toZ, float linkX, float linkZ, float leftMetres)
        {
            if (float.IsNaN(leftMetres) || float.IsNaN(toX) || float.IsNaN(toZ) || float.IsNaN(linkX) || float.IsNaN(linkZ)) return false;
            double lt = Math.Sqrt(toX * toX + toZ * toZ), ll = Math.Sqrt(linkX * linkX + linkZ * linkZ);
            if (ll < 1e-3) return false;
            if (!(leftMetres > LeadInFaceObstacleMetres)) return true;
            if (lt < 1e-3 || leftMetres > BackpedalMaxMetres) return false;
            return (toX * linkX + toZ * linkZ) / (lt * ll) <= BackpedalCos;
        }

        /// <summary>
        /// RC172c2: while a Vault / Climb or a Jump has no input of its own (EFT's action, the flight, the landing) the look
        /// stays on the travel direction; the body itself is turned (loose) only once the engine no longer owns it.
        /// </summary>
        internal static bool HoldsTravelLook(bool vaultClimb, bool jump) => vaultClimb || jump;

        internal static bool StillTurnsBody(bool vaultClimb, bool engineOwnsBody) => vaultClimb && !engineOwnsBody;

        /// <summary>RC172c2: settling this close to the settle point faces the travel direction (the way to the point flips about).</summary>
        internal const float SettleKeepsTravelMetres = 1.0f;

        internal static bool SettleKeepsTravel(float toSettleMetres) => !(toSettleMetres > SettleKeepsTravelMetres);
    }
}
