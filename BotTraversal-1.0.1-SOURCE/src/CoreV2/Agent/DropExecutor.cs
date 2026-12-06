#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using BotTraversal.CoreV2.Knowledge;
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
        /// <summary>RC199: the landing completed where the body stopped on the far side (DropPolicy.StalledLanding).</summary>
        internal bool StalledLanding;
        /// <summary>RC208: completed with nothing to fall, on the settle floor (DropPolicy.LevelArrival).</summary>
        internal bool Level;

        internal float Length => length;
        internal float Fraction => length > 1e-3f ? Mathf.Clamp01(Along / length) : 1f;

        // RC195: a temporary Drop's run-in (the player's breadcrumbs): staging, run-in, settle, followed with the Walk lane's
        // rules (LaneFollower: the start is reached first by a body off the line, pure pursuit between the gates). Without a
        // run-in the straight line from the staging point to the settle point, as before.
        private Lane lane;
        private readonly LaneFollower follower = new LaneFollower();
        private float crouchArc = float.NaN;
        internal int LanePoints => lane != null ? lane.Count : 0;
        internal bool EntryGateAtBegin => lane != null && follower.EntryGateAtBegin;
        internal bool EntryPending => lane != null && follower.EntryPending;
        internal float EntryDistanceAtBegin => lane != null ? follower.EntryDistanceAtBegin : 0f;
        internal int BacktracksDropped;
        /// <summary>RC195: lane arc where a crouched run-in goes down (NaN: no such point - the hold is not deferred).</summary>
        internal float CrouchArc => crouchArc;
        /// <summary>RC195: the body has reached the crouch point of the run-in (stays true for the attempt).</summary>
        internal bool CrouchDue;

        /// <summary>
        /// RC232 rule C: how far the body went back along the drop, while still on top, from where the drop began (the step back
        /// before a drop; 0 when the walk-to-start of a run-in is pending at the beginning).
        /// </summary>
        internal float BackStep;
        private float beginAlong = float.NaN;

        internal void Begin(Vector3 staging, Vector3 settle, Vector3 position, float now) => Begin(staging, settle, null, false, default(V3), position, now);

        /// <param name="runIn">RC195: the run-in points after the staging point (TraversalEdge.RunIn), or null.</param>
        /// <param name="crouchAt">RC195: where a crouched run-in goes down (with <paramref name="hasCrouch"/>).</param>
        internal void Begin(Vector3 staging, Vector3 settle, List<V3> runIn, bool hasCrouch, V3 crouchAt, Vector3 position, float now)
        {
            start = staging; end = settle;
            lane = null; crouchArc = float.NaN; CrouchDue = !hasCrouch; BacktracksDropped = 0;
            float along;
            if (runIn != null && runIn.Count > 0)
            {
                var pts = new List<float[]>(runIn.Count + 2) { new[] { staging.x, staging.y, staging.z } };
                foreach (V3 p in runIn) pts.Add(new[] { p.X, p.Y, p.Z });
                pts.Add(new[] { settle.x, settle.y, settle.z });
                pts = LanePolicy.DropBacktracks(pts, out BacktracksDropped);
                lane = LanePolicy.Create(pts);
                LanePolicy.Projection p0 = follower.Begin(lane, position.x, position.z);
                along = follower.Progress(position.x, position.z, p0.Arc);
                length = lane.Total;
                if (hasCrouch) crouchArc = DropRunInPolicy.CrouchArc(lane, crouchAt.X, crouchAt.Z);
            }
            else WalkPolicy.Project(position.x, position.z, start.x, start.z, end.x, end.z, out along, out _, out length);
            if (!CrouchDue && float.IsNaN(crouchArc)) CrouchDue = true;
            state = DropPolicy.Begin(along, position.y, now);
            BackStep = 0f;   // RC232 rule C
            beginAlong = lane != null && follower.EntryPending ? float.NaN : along;
            FailureReason = null;
            Phase = DropPhase.WalkOff;
            Descended = Airborne = false;
            Fall = 0f; AirborneSeconds = 0f;
            Completion = null;
            StalledLanding = false;   // RC199
            Level = false;   // RC208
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
            float along, lateral, progress;
            Vector3 axis;
            if (lane != null)
            {
                // RC195: along the run-in; while the body still walks to the start, progress is nearing it (LaneFollower.Progress)
                LanePolicy.Projection proj = follower.Locate(pos.x, pos.z);
                along = proj.Arc; length = lane.Total;
                lateral = follower.EntryPending ? 0f : proj.Lateral;
                progress = follower.Progress(pos.x, pos.z, along);
                if (!CrouchDue && DropRunInPolicy.CrouchDue(follower.EntryPending, along, crouchArc)) CrouchDue = true;
                axis = !follower.EntryPending && (proj.AxisX != 0f || proj.AxisZ != 0f) ? new Vector3(proj.AxisX, 0f, proj.AxisZ)
                     : DropRunInPolicy.LastAxis(lane, out float ax, out float az) ? new Vector3(ax, 0f, az) : Vector3.zero;
            }
            else
            {
                WalkPolicy.Project(pos.x, pos.z, start.x, start.z, end.x, end.z, out along, out lateral, out length);
                progress = along;
                axis = length > 1e-3f ? new Vector3((end.x - start.x) / length, 0f, (end.z - start.z) / length) : Vector3.zero;
            }
            Along = progress; Lateral = lateral;
            if (!float.IsNaN(beginAlong) && !state.SawAirborne && !DropPolicy.HasDescended(start.y, pos.y, end.y))
                BackStep = DropPolicy.BackStep(BackStep, beginAlong, progress);   // RC232 rule C
            bool grounded = player.MovementContext != null && player.MovementContext.IsGrounded;
            var input = new DropPolicy.Input
            {
                Now = now, Along = progress, Lateral = lateral, Length = length,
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
            if (r.Status == ExecutorStatus.Completed) { if (r.LandedBelow) Completion = "lowerFloor"; if (r.StalledLanding) StalledLanding = true; if (r.Level) Level = true; return r.Status; }

            if (!grounded && axis.sqrMagnitude > 0f) { direction = axis; return ExecutorStatus.Running; }
            // RC173l: landed more than 0.5 m past the settle point: stand while the landing settles (DropDown #1000017 ran off the next ledge)
            if (DropPolicy.LandedStops(r.Phase, along, length)) { LandedStopFrames++; return ExecutorStatus.Running; }
            // RC173j: landed on the far side: walk on along the axis, never back round the settle point (DropDown #72)
            if (axis.sqrMagnitude > 0f && DropPolicy.LandedSteersAlongAxis(r.Phase, along, length)) { direction = axis; return ExecutorStatus.Running; }
            Vector3 target;
            if (lane != null)
            {
                follower.Target(along, DropRunInPolicy.LookaheadMetres, out float tx, out float tz);   // RC195: the run-in (its start first), close to the line
                target = new Vector3(tx, pos.y, tz);
            }
            else
            {
                float pursuit = WalkPolicy.PursuitAlong(along, length);
                target = length > 1e-3f ? start + axis * pursuit : end;
            }
            Vector3 delta = target - pos;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-4f) delta = axis.sqrMagnitude > 0f ? axis : (end - pos);
            delta.y = 0f;
            direction = delta.sqrMagnitude > 1e-6f ? delta.normalized : axis;
            return ExecutorStatus.Running;
        }
    }
}
