#nullable disable
using System;
using EFT;
using UnityEngine;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC169 Drop executor (DropDown): steer from the staging point over the edge toward the settle point with pure
    /// pursuit, keep the input forward while airborne, and confirm the landing (DropPolicy). BotMover is paused by the
    /// anti-snap patches while the agent holds the bot, so nothing pulls the body back onto the upper NavMesh. Like
    /// the Walk executor it only reports a direction; the agent writes it through MotionDriver.
    /// </summary>
    internal sealed class DropExecutor
    {
        private Vector3 start, end;
        private float length;
        private DropPolicy.State state;
        internal float Along, Lateral, Fall;
        internal DropPhase Phase;
        internal bool Descended, Airborne;
        internal string FailureReason;
        internal float AirborneSeconds;
        /// <summary>RC173l: frames the landed body stood past the settle point (no input).</summary>
        internal int LandedStopFrames;
        /// <summary>RC173l: sprint released during this Drop (it was on).</summary>
        internal int SprintReleases;
        /// <summary>RC173e: "lowerFloor" when the crossing ended on the floor below the settle point, else null.</summary>
        internal string Completion;

        internal float Length => length;
        internal float Fraction => length > 1e-3f ? Mathf.Clamp01(Along / length) : 1f;

        internal void Begin(Vector3 staging, Vector3 settle, Vector3 position, float now)
        {
            start = staging; end = settle;
            WalkPolicy.Project(position.x, position.z, start.x, start.z, end.x, end.z, out float along, out _, out length);
            state = DropPolicy.Begin(along, position.y, now);
            FailureReason = null;
            Phase = DropPhase.WalkOff;
            Descended = Airborne = false;
            Fall = 0f; AirborneSeconds = 0f;
            Completion = null;
            LandedStopFrames = SprintReleases = 0;   // RC173l
            verticalSpeed.Reset();   // RC173j
        }

        /// <summary>RC173j: the body's vertical speed from its height (EFT's Velocity.y is not it for a bot).</summary>
        private readonly VerticalSpeedMeter verticalSpeed = new VerticalSpeedMeter();

        /// <param name="lowerLanding">RC173e: asked only while grounded under the settle window - the body stands on the floor further down.</param>
        internal ExecutorStatus Tick(Player player, float now, bool blockedByBody, Func<Vector3, float, float, bool> lowerLanding, out Vector3 direction)
        {
            direction = Vector3.zero;
            Vector3 pos = player.Position;
            WalkPolicy.Project(pos.x, pos.z, start.x, start.z, end.x, end.z, out float along, out float lateral, out length);
            Along = along; Lateral = lateral;
            bool grounded = player.MovementContext != null && player.MovementContext.IsGrounded;
            var input = new DropPolicy.Input
            {
                Now = now, Along = along, Lateral = lateral, Length = length,
                BodyY = pos.y, StagingY = start.y, SettleY = end.y,
                Grounded = grounded, VerticalSpeed = verticalSpeed.Update(pos.y, now), PlanarSpeed = new Vector2(player.Velocity.x, player.Velocity.z).magnitude,   // RC173j
                BlockedByBody = blockedByBody,
                LowerLanding = grounded && lowerLanding != null && DropPolicy.BelowSettle(pos.y, end.y) && lowerLanding(pos, lateral, length)   // RC173e
            };
            DropPolicy.Result r = DropPolicy.Step(ref state, input);
            Phase = r.Phase; Descended = r.Descended; Airborne = !grounded;
            Fall = start.y - state.LowestY;
            if (state.AirborneSince >= 0f) AirborneSeconds = now - state.AirborneSince;
            if (r.Status == ExecutorStatus.Failed) { FailureReason = r.Failure; return r.Status; }
            if (r.Status == ExecutorStatus.Completed) { if (r.LandedBelow) Completion = "lowerFloor"; return r.Status; }

            Vector3 axis = length > 1e-3f ? new Vector3((end.x - start.x) / length, 0f, (end.z - start.z) / length) : Vector3.zero;
            if (!grounded && axis.sqrMagnitude > 0f) { direction = axis; return ExecutorStatus.Running; }
            // RC173l: landed more than 0.5 m past the settle point: stand while the landing settles (DropDown #1000017 ran off the next ledge)
            if (DropPolicy.LandedStops(r.Phase, along, length)) { LandedStopFrames++; return ExecutorStatus.Running; }
            // RC173j: landed on the far side: walk on along the axis, never back round the settle point (DropDown #72)
            if (axis.sqrMagnitude > 0f && DropPolicy.LandedSteersAlongAxis(r.Phase, along, length)) { direction = axis; return ExecutorStatus.Running; }
            float pursuit = WalkPolicy.PursuitAlong(along, length);
            Vector3 target = length > 1e-3f ? start + axis * pursuit : end;
            Vector3 delta = target - pos;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-4f) delta = axis.sqrMagnitude > 0f ? axis : (end - pos);
            delta.y = 0f;
            direction = delta.sqrMagnitude > 1e-6f ? delta.normalized : axis;
            return ExecutorStatus.Running;
        }
    }
}
