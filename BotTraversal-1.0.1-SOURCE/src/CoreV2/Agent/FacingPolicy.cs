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

        /// <summary>
        /// RC173g: the Vault / Climb / Jump executors' own walk back to the run-in / run-up point follows the Approach's rule
        /// (RC172c2): a step back of at most 2.5 m behind the link backs up facing the link, it does not turn round and back.
        /// Raid 20261119-155349: Chris (#126, 349.6 s) walked 1.2 m back facing away (facing error 155 degrees) and turned again.
        /// </summary>
        internal static bool LeadInFacesLink(float toX, float toZ, float linkX, float linkZ, float leftMetres)
            => ApproachFacesLink(toX, toZ, linkX, linkZ, leftMetres) ||
               // RC173h: a lead-in walk back up to the Jump's standing run-up (4.5 m) backs up facing the link - turning round
               // to walk back and round again to run ("回頭轉一圈") cost 1.3 - 2.8 s at #89
               !float.IsNaN(leftMetres) && leftMetres > BackpedalMaxMetres && leftMetres <= LeadInBackpedalMaxMetres &&
               BehindLink(toX, toZ, linkX, linkZ);

        internal const float LeadInBackpedalMaxMetres = 4.5f;   // RC173h: RollingStartPolicy.HandoffJumpMetres

        private static bool BehindLink(float toX, float toZ, float linkX, float linkZ)
        {
            if (float.IsNaN(toX) || float.IsNaN(toZ) || float.IsNaN(linkX) || float.IsNaN(linkZ)) return false;
            double lt = Math.Sqrt(toX * toX + toZ * toZ), ll = Math.Sqrt(linkX * linkX + linkZ * linkZ);
            return lt >= 1e-3 && ll >= 1e-3 && (toX * linkX + toZ * linkZ) / (lt * ll) <= BackpedalCos;
        }

        internal static bool StillTurnsBody(bool vaultClimb, bool engineOwnsBody) => vaultClimb && !engineOwnsBody;

        /// <summary>RC172c2: settling this close to the settle point faces the travel direction (the way to the point flips about).</summary>
        internal const float SettleKeepsTravelMetres = 1.0f;

        internal static bool SettleKeepsTravel(float toSettleMetres) => !(toSettleMetres > SettleKeepsTravelMetres);

        // ---------------- RC172c4 ----------------
        // Raid 20261118-111031 (Interchange): a follower handed to the agent 2.9 m before a box Climb's staging point still
        // sprinted (BotMover's sprint from the BT route); sprint keeps the body going where it looks, so it ran past the
        // staging point, and the step back facing the link (a backward input) sprinted it on 9 m the wrong way until the
        // arbiter teleported it. A car roof Climb's run-in started sprinting and EFT refused the ClimbUp (vaultNoState).
        // The waiting bot looked at the staging point beside it and started its run-in 91 degrees off the link.

        /// <summary>RC172c4: the last metres of an Approach (or a walk to a wait spot) are walked.</summary>
        internal const float ApproachWalkMetres = 3.0f;

        /// <summary>RC172c4: a move more than 60 degrees off the body's forward direction is walked (sprint runs where the body looks).</summary>
        internal const float ApproachSprintCos = 0.5f;

        /// <summary>
        /// RC172c4: release sprint in an Approach / wait-spot walk: when it backs up facing the link, within
        /// <see cref="ApproachWalkMetres"/> of its end, or when the move is not ahead of the body (NaN: release).
        /// </summary>
        internal static bool ApproachReleasesSprint(float leftMetres, float moveForwardCos, bool facesLink)
            => facesLink || !(leftMetres > ApproachWalkMetres) || !(moveForwardCos >= ApproachSprintCos);

        /// <summary>RC172c4: a bot waiting this close to the staging point looks along the link (it runs in from there), farther away at the staging point.</summary>
        internal static bool WaitFacesLink(float toStagingMetres) => toStagingMetres <= BackpedalMaxMetres;
    }
}
