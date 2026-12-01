#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>What the crouch entry gate tells the Walk executor this frame.</summary>
    internal enum PostureGate { Go, Wait, NotReached }

    /// <summary>
    /// RC171h pure posture rules (docs/CoreV2-Roadmap_zh-TW.md, RC171h), offline-tested. A crouch passage is a posture
    /// condition of the Walk executor, not another executor (the legacy FollowerCapabilityPosturePolicy: "posture is a
    /// constraint on the existing walking capability, never another movement owner").
    /// - Which pose: the learned RequiredPose of a crouch WalkThrough a standing body does not fit (RC171g rule), or the
    ///   F12 forced-crouch test mode on any Walk link (test bots only). 1 = standing = no posture hold.
    /// - The legacy numbers: crouched = PoseLevel at most 0.6, no sprint, target speed at most 0.8, wait in place until the
    ///   body is down (FollowerTraversalPhysicalInput: PoseLevel above the request + 0.05 writes a zero input).
    /// - New in v2: the wait is a gate 0.3 m before the lane start with a 1.5 s limit (a no-attempt failure after it), the
    ///   pose must stay down while walking (0.5 s above it is a failure), and the hold is given back on the exit.
    /// </summary>
    internal static class PosturePolicy
    {
        internal const float Standing = 1f;
        internal const float CrouchedPose = 0.6f;          // FollowerCapabilityPosturePolicy.Crouched
        internal const float Tolerance = 0.05f;            // legacy: PoseLevel > pose + 0.05 still acquiring
        internal const float MaxSpeed = 0.8f;              // legacy: targetMoveSpeed = min(.., 0.8) while crouched
        internal const float GateMetres = 0.3f;            // the body is down before it is this close to the lane start
        internal const float ReachTimeoutSeconds = 1.5f;   // waited at the gate this long: postureNotReached (no attempt)
        internal const float LostSeconds = 0.5f;           // above the pose this long while walking: postureLost
        internal const float ForcedPose = 0f;              // the F12 forced-crouch mode (every learned crouch record has 0)
        // Execute time budget: AgentStateMachine reads CorridorLength as seconds at 1 m/s; a crouch walk is slower
        internal const float BudgetSpeed = 0.5f;
        // Link cost: a crouch link is walked at the bots' crouch pace (RC175c: was MaxSpeed), plus a class bonus between Walk (1) and Drop (3)
        internal const float CostBonus = 2f;

        /// <summary>
        /// RC175c (raid 20261122-123724: from one side the bots went over a parked vehicle's roof - a Climb and a DropDown - and
        /// never through it, a 4.45 m crouch passage with 18 native successes): the cost read MaxSpeed (0.8, an EFT move-speed
        /// fraction, not metres per second) as the pace and took the player's own slower crossing time over it, so a 4.45 m
        /// crouch walk cost as much as 5.6 s of walking. The bots' crouch crossings in that raid went at 1.15 - 1.55 m/s
        /// (v2.agent.crossing): the cost now uses 1.25 m/s over the planar length, and the player's pace no longer counts.
        /// </summary>
        internal const float CrouchMetresPerSecond = 1.25f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>An invalid pose is standing (FollowerCapabilityPosturePolicy.Normalize).</summary>
        internal static float Normalize(float pose) => !Finite(pose) || pose < 0f || pose > 1f ? Standing : pose;

        internal static bool Crouched(float pose) => Normalize(pose) <= CrouchedPose;

        /// <summary>
        /// The pose this crossing holds: the edge's crouch pose, or the forced test pose on a Walk link; Standing (no
        /// hold) for anything else. Only the Walk class has a posture (Drop / Vault / Climb / Jump never crouch).
        /// </summary>
        internal static float Required(bool walkClass, bool edgeCrouch, float edgePose, bool forcedCrouch)
            => Required(walkClass, false, edgeCrouch, edgePose, forcedCrouch);

        /// <summary>
        /// RC193a: a Drop holds its edge's crouch pose too (the player crouched to its ledge under a low ceiling and dropped
        /// from there, raid 20261125-150550): the body walks to the ledge and off it crouched, as the player did. The F12
        /// forced-crouch test mode stays a Walk mode; Vault / Climb / Jump never crouch.
        /// </summary>
        internal static float Required(bool walkClass, bool dropClass, bool edgeCrouch, float edgePose, bool forcedCrouch)
        {
            if (dropClass && !walkClass) return edgeCrouch && Crouched(edgePose) ? Normalize(edgePose) : Standing;
            if (!walkClass) return Standing;
            if (edgeCrouch && Crouched(edgePose)) return Normalize(edgePose);
            if (forcedCrouch) return ForcedPose;
            return Standing;
        }

        internal static bool Holds(float required) => Crouched(required);

        /// <summary>RC193a: the classes a crossing may hold a crouch pose for (Walk, and Drop since RC193a).</summary>
        internal static bool Holdable(EdgeClass c) => c == EdgeClass.Walk || c == EdgeClass.Drop;

        /// <summary>The body is down: PoseLevel at most the request + 0.05.</summary>
        internal static bool Reached(float level, float required) => Finite(level) && level <= Normalize(required) + Tolerance;

        /// <summary>Lane arc (from the staging point) where the gate stands: 0.3 m before the lane's start.</summary>
        internal static float GateAlong(float stagingToLaneStart) => Math.Max(0f, (Finite(stagingToLaneStart) ? stagingToLaneStart : 0f) - GateMetres);

        /// <summary>
        /// The crouch entry gate. Down: go. Not down and short of the gate: walk on (crouching on the way). Not down at the
        /// gate: wait (a stop with StopIntent.PostureChange) until ReachTimeoutSeconds, then postureNotReached.
        /// </summary>
        internal static PostureGate Gate(bool reached, float along, float gateAlong, float waitedSeconds)
        {
            if (reached) return PostureGate.Go;
            if (Finite(along) && along < gateAlong) return PostureGate.Go;
            return Finite(waitedSeconds) && waitedSeconds >= ReachTimeoutSeconds ? PostureGate.NotReached : PostureGate.Wait;
        }

        /// <summary>
        /// RC213: lane arc where a walk with a crouch point goes down - GateMetres before the point (the stop at the gate gives
        /// the body the time to get down); NaN (no point): at once.
        /// </summary>
        internal static float CrouchLeadArc(float crouchArc) => Finite(crouchArc) ? Math.Max(0f, crouchArc - GateMetres) : float.NaN;

        internal const int RegateLimit = 2;   // RC172b3

        /// <summary>RC172b3: a pose that rose while walking is taken down again in place this many times per crossing.</summary>
        internal static bool MayRegate(int regatesSoFar) => regatesSoFar < RegateLimit;

        /// <summary>Lost while walking: once down, above the pose for LostSeconds.</summary>
        internal static bool Lost(bool everReached, float aboveSeconds) => everReached && Finite(aboveSeconds) && aboveSeconds >= LostSeconds;

        /// <summary>The walk speed cap while the hold is on (EFT move speed 0..1); NaN (no cap) stays MaxSpeed.</summary>
        internal static float SpeedCap(float otherCap) => Finite(otherCap) ? Math.Min(otherCap, MaxSpeed) : MaxSpeed;

        /// <summary>The body may stand again: the walk is past the exit (Exit / Rejoin), or nothing holds the crossing.</summary>
        internal static bool Release(bool pastExit, bool crossingHeld) => pastExit || !crossingHeld;

        /// <summary>
        /// What the guard gives back when the hold ends: the last pose another writer asked for during the hold, else
        /// the pose before the hold, else standing. EFT itself keeps the body down under a ceiling (MovementContext
        /// .SetPoseLevel refuses a level CanStandAt says no to), so no overhead check is needed here.
        /// </summary>
        internal static float Restore(float before, float deferred)
        {
            if (Finite(deferred) && deferred >= 0f && deferred <= 1f) return deferred;
            if (Finite(before) && before >= 0f && before <= 1f) return before;
            return Standing;
        }

        /// <summary>A bypass: the pose rose although the guard refused nothing (someone wrote the body, not BotMover).</summary>
        internal static bool Bypass(bool lost, int guardRefusalsDuringHold) => lost && guardRefusalsDuringHold == 0;

        /// <summary>Execute budget input (CorridorLength, read as seconds at 1 m/s) for a crouch walk: slower, plus the gate wait.</summary>
        internal static float BudgetLength(float corridorLength) =>
            (Finite(corridorLength) && corridorLength > 0f ? corridorLength : 0f) / BudgetSpeed + ReachTimeoutSeconds;

        /// <summary>
        /// The duration a crouch link costs: its planar length (1 m when unknown) at the bots' crouch pace. RC175c: the learned
        /// duration (the player's crossing) is no longer taken over it - the parameter stays for the callers.
        /// </summary>
        internal static float CostDuration(float learned, float planarLength)
            => (Finite(planarLength) && planarLength > 0f ? planarLength : 1f) / CrouchMetresPerSecond;

        // The crouched sweep capsule when EFT's own cannot be read (a crouched body is about 1.1 m)
        internal const float FallbackCapsuleTop = 0.8f, FallbackCapsuleRadius = 0.3f, StepClearance = 0.3f;

        /// <summary>
        /// The crouched body for the Walk executor's sweeps (heights above the feet): EFT's crouched capsule (the legacy
        /// FollowerCapabilityPosturePolicy.QueryCapsule of height / centre / radius / skin), its bottom raised to clear a
        /// step (radius + 0.3, as the standing sweep) but never above its top. Unreadable values: the fixed crouch capsule.
        /// </summary>
        internal static void SweepCapsule(float height, float centerY, float bodyRadius, float skin, out float bottom, out float top, out float radius)
        {
            bool ok = Finite(height) && Finite(centerY) && Finite(bodyRadius) && Finite(skin) && height >= 0.2f && height <= 3f &&
                      bodyRadius >= 0.05f && bodyRadius <= height * 0.5f && skin >= 0f && skin <= 0.5f;
            if (ok)
            {
                radius = Math.Max(0.03f, Math.Min(0.30f, bodyRadius) - Math.Min(0.02f, skin));
                top = centerY + height * 0.5f - Math.Min(0.30f, bodyRadius);
                ok = top > radius && top < 2f;
            }
            else { radius = 0f; top = 0f; }
            if (!ok) { radius = FallbackCapsuleRadius; top = FallbackCapsuleTop; }
            bottom = Math.Min(top, radius + StepClearance);
        }

        /// <summary>Crouch failures that never started the walk (no attempt: the arbiter restages).</summary>
        internal static bool IsNoAttempt(string reason) => reason == "postureNotReached";

        // ---------------- RC171i: the legacy follower's crouch through the same guard ----------------
        // RC171h raid (Interchange g2, the Cargo_Gazel van): every failed legacy crouch WalkThrough stood at PoseLevel 1.00 (or
        // 0.59 / 0.67 under the van roof) while BT asked for 0 every frame - another pose writer stood the follower up, and
        // the legacy crouch gate (PoseLevel above the request + 0.05: zero input) waited until the 3 s watchdog failed it.
        // Until RC172 moves PIT teammates to Core v2, the legacy follower's crouch is held by the pose guard too.

        /// <summary>A follower hold the legacy runtime stopped refreshing lives this long (a frame or two of other writers).</summary>
        internal const float FollowerGraceSeconds = 0.5f;

        /// <summary>Keep a follower hold: the legacy follower still has a crouch WalkThrough, or it asked within the grace.</summary>
        internal static bool FollowerKeep(bool legacyWantsCrouch, float now, float refreshedUntil) =>
            legacyWantsCrouch || (Finite(now) && Finite(refreshedUntil) && now <= refreshedUntil);

        /// <summary>
        /// A pose write during a follower hold that does not raise the body (BT's own legacy crouch writes, a lower pose):
        /// the hold writes the pose itself, so it is skipped without a refusal and never kept for the restore.
        /// </summary>
        internal static bool FollowerConsistent(float value, float held) => Finite(value) && value >= 0f && value <= Normalize(held) + Tolerance;

        /// <summary>A follower's restore: the pose another writer asked for during the hold, else standing (BT made the crouch).</summary>
        internal static float FollowerRestore(float deferred) => Restore(Standing, deferred);
    }
}
