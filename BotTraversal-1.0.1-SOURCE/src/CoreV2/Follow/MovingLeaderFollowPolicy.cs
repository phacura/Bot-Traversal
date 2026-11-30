#nullable disable
using System;
namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC160 (Phase 1 F1+F3) pure decision: when should the existing PIT FollowAction be asked to
    /// make its chase decision now, instead of settling/stopping because the bot is inside PIT's
    /// in-range radius (followDistance, default 12 m) while the leader keeps moving?
    ///
    /// Primitive inputs only (no Unity types) so QA can exercise it without a game process.
    /// The output never writes movement; the caller only adjusts the arguments of PIT's own
    /// Follow(forceFollow, forcedDistance) call, so PIT remains the only path writer.
    /// </summary>
    internal static class MovingLeaderFollowPolicy
    {
        internal const float LeaderMovingSpeed = 1.0f;
        internal const float PostTraversalLeaderMovingSpeed = 0.6f;
        internal const float ReleaseHysteresisMeters = 1.0f;
        // RC162: while the leader keeps moving, an active chase holds down to this distance instead of
        // releasing 1 m inside the setting (which produced a 4 m <-> 5 m stop-go sawtooth).
        internal const float MovingReleaseMeters = 2.5f;
        internal const float LeaderStopGraceSeconds = 0.75f;
        internal const float StaleTargetMeters = 3.0f;
        // RC208 (was 0.5 s). Raids 20261129-203803 (factory, 1619 - 1628 s) and 20261129-202507 (Interchange): with the player
        // running at 4 - 5 m/s the mover's destination was 3 m stale every half second, so PIT's Follow was forced every 0.45 s
        // (Ghost 20 forced decisions in 8.9 s, Leon 17 in 8.5 s). Every forced call gave the body a new path: about 0.2 s Idle,
        // then a turn toward the new first corner - Ghost turned 479 degrees in 3 s, moved 0.2 - 0.3 m a second and both were
        // teleported by the watchdog. A path that is at most 1.5 s old is followed; PIT's own cadence (ForceDecisionDue) and a
        // pathless mover (ForceIdleMover) still force at once.
        internal const float StaleRefreshSeconds = 1.5f;
        internal const float MinForceIntervalSeconds = 0.25f;
        internal const float LeaderSprintSpeed = 4.5f;
        internal const float RunMargin = 0.25f;
        internal const float SprintMargin = 3.5f;

        internal enum Reason
        {
            Disabled,
            Ineligible,
            TraversalWorkAhead,
            PitAlreadyForcing,
            Inactive,
            PitChasesNatively,
            PathFresh,
            ForceIdleMover,
            ForceDecisionDue,
            ForceStaleTarget,
            Airborne            // RC209: off the ground for a moment - the chase state is kept, nothing forced
        }

        internal readonly struct Input
        {
            internal readonly float MovingFollowDistance;   // F12 setting; <= 0 disables
            internal readonly bool Eligible;                // ordinary Follow owner, no probe/mission/command/combat
            internal readonly bool PitAlreadyForcing;       // PIT itself called Follow(true, d)
            internal readonly float Distance;               // bot to leader (3D, as PIT measures)
            internal readonly float PitFollowDistance;      // PIT GetEffectiveFollowDistance()
            internal readonly float LeaderSpeed;            // planar m/s (smoothed)
            internal readonly float LeaderStoppedSeconds;   // time since leader fell below moving speed
            internal readonly bool PostTraversalRecent;     // a traversal attempt completed within the window
            internal readonly bool WasActive;               // hysteresis state
            internal readonly bool DecisionDue;             // PIT's private cadence has elapsed
            internal readonly bool MoverHasPath;
            internal readonly float TargetStaleness;        // mover destination to leader (m); < 0 unknown
            internal readonly float SinceLastForce;         // seconds; large when never forced
            internal readonly bool TraversalWorkAhead;      // RC161: unconsumed leader traversal / BT route delivery owns approach
            internal readonly bool Airborne;                // RC209: the body is off the ground (Eligible then ignores the ground)

            internal Input(float movingFollowDistance, bool eligible, bool pitAlreadyForcing, float distance,
                float pitFollowDistance, float leaderSpeed, float leaderStoppedSeconds, bool postTraversalRecent,
                bool wasActive, bool decisionDue, bool moverHasPath, float targetStaleness, float sinceLastForce,
                bool traversalWorkAhead = false, bool airborne = false)
            {
                Airborne = airborne;
                MovingFollowDistance = movingFollowDistance; Eligible = eligible; PitAlreadyForcing = pitAlreadyForcing;
                Distance = distance; PitFollowDistance = pitFollowDistance; LeaderSpeed = leaderSpeed;
                LeaderStoppedSeconds = leaderStoppedSeconds; PostTraversalRecent = postTraversalRecent;
                WasActive = wasActive; DecisionDue = decisionDue; MoverHasPath = moverHasPath;
                TargetStaleness = targetStaleness; SinceLastForce = sinceLastForce;
                TraversalWorkAhead = traversalWorkAhead;
            }
        }

        internal readonly struct Output
        {
            internal readonly bool Active;
            internal readonly bool Force;
            internal readonly float SuppliedDistance;
            internal readonly Reason Reason;

            internal Output(bool active, bool force, float suppliedDistance, Reason reason)
            {
                Active = active; Force = force; SuppliedDistance = suppliedDistance; Reason = reason;
            }
        }

        internal static Output Decide(in Input input)
        {
            if (input.MovingFollowDistance <= 0f)
                return new Output(false, false, 0f, Reason.Disabled);
            if (!input.Eligible || float.IsNaN(input.Distance) || float.IsInfinity(input.Distance) || input.PitFollowDistance <= 0f)
                return new Output(false, false, 0f, Reason.Ineligible);
            // RC209 (raid 20261129-220202, factory, Ghost 1080 - 1092 s): a body bumping over a low obstacle left the ground
            // every second or so; each time the chase ended as Ineligible and started again 0.1 - 0.5 s later (9 start/end pairs
            // in 11 s), and every new start could force PIT's Follow again. Off the ground the chase keeps its state and forces
            // nothing; eligibility itself no longer depends on the ground.
            if (input.Airborne)
                return new Output(input.WasActive, false, 0f, Reason.Airborne);
            // RC161: while the leader has a recorded traversal this follower has not consumed (or BT is
            // delivering a route/portal approach), BT's breadcrumb route owns the approach and run-up.
            // A direct PIT path to the leader would carry the follower onto the entry without run-up.
            if (input.TraversalWorkAhead)
                return new Output(false, false, 0f, Reason.TraversalWorkAhead);
            if (input.PitAlreadyForcing)
                return new Output(input.WasActive, false, 0f, Reason.PitAlreadyForcing);

            float movingThreshold = input.PostTraversalRecent ? PostTraversalLeaderMovingSpeed : LeaderMovingSpeed;
            bool leaderMoving = input.LeaderSpeed >= movingThreshold;
            bool active;
            if (!input.WasActive)
                active = leaderMoving && input.Distance > input.MovingFollowDistance;
            else if (leaderMoving)
                active = input.Distance > Math.Min(MovingReleaseMeters, input.MovingFollowDistance - ReleaseHysteresisMeters);
            else
                active = input.Distance > input.MovingFollowDistance - ReleaseHysteresisMeters &&
                         input.LeaderStoppedSeconds < LeaderStopGraceSeconds;
            if (!active)
                return new Output(false, false, 0f, Reason.Inactive);

            // Outside PIT's own radius PIT already chases (and sprints) by itself.
            if (input.Distance >= input.PitFollowDistance)
                return new Output(true, false, 0f, Reason.PitChasesNatively);

            if (input.SinceLastForce < MinForceIntervalSeconds)
                return new Output(true, false, 0f, Reason.PathFresh);

            Reason reason;
            if (!input.MoverHasPath)
                reason = Reason.ForceIdleMover;
            else if (input.DecisionDue)
                reason = Reason.ForceDecisionDue;
            else if (input.TargetStaleness > StaleTargetMeters && input.SinceLastForce >= StaleRefreshSeconds)
                reason = Reason.ForceStaleTarget;
            else
                return new Output(true, false, 0f, Reason.PathFresh);

            // PIT treats forcedDistance >= followDistance as out of range (chase). Its sprint rule is
            // distance > min(followDistance + 3, 16): stay just past the radius to run, or past the
            // sprint threshold when the leader itself is sprinting.
            float supplied = input.LeaderSpeed >= LeaderSprintSpeed
                ? input.PitFollowDistance + SprintMargin
                : input.PitFollowDistance + RunMargin;
            return new Output(true, true, supplied, reason);
        }
    }
}
