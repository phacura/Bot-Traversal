#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC171: the agent's side of a Jump crossing. The executor decides; this keeps the gait (sprint asked for during a
    /// Sprint-demonstrated run-up, released otherwise), calls EFT's TryJump once through MotionDriver when the executor
    /// asks for it, and writes the G6 trace (v2.agent.jump, and the "jump" field of v2.agent.crossing / result / failure).
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private readonly JumpExecutor jump = new JumpExecutor();
        private int standInFor = -1;        // RC173s: the Jump the current stand-in link replaced (RouteLeftLink keeps it)
        private bool jumpHasStandIn;        // RC173s: a stand-in link exists for the Jump being started (JumpForwardPolicy rule 2)

        /// <summary>
        /// RC173s rule 3 (JumpForwardPolicy): at the start of a Jump crossing, a body that cannot run forward into the takeoff
        /// (past it, off the line, or without the room for its gait) goes over the stand-in link at once - Vault #126 for Knight
        /// 1 m before Jump #89 (before: 6 m back down the ramp, three times). True when the crossing moved to the stand-in.
        /// </summary>
        private bool TakeStandInFirst(float now)
        {
            jumpHasStandIn = false;
            if (FinishOnly || edge?.Jump == null) return false;
            TraversalEdge alt = alternateSwitches < RunUpPolicy.AlternatesPerCrossing ? FindRunUpStandIn() : null;
            jumpHasStandIn = alt != null;
            if (alt == null) return false;
            string why = jump.Range(edge, staging, settle, Bot.GetPlayer);
            if (why == null) return false;
            int from = EdgeId;
            float forward = jump.Forward, lateral = jump.Lateral, along = jump.StartSpeedAlong;
            if (!SwitchToAlternate(alt, "outOfRange:" + why, now)) return false;
            jumpHasStandIn = false;
            AgentHost.JumpStandInsFirst++;
            V2Log.Event("v2.agent.jumpStandIn", Bot, new
            {
                from, to = alt.Id, kind = alt.Kind.ToString(), why, forward = Math.Round(forward, 2), lateral = Math.Round(lateral, 2),
                speedAlong = Math.Round(along, 2), body = Body()
            });
            Vector3? runIn = edgeClass == EdgeClass.VaultClimb ? VaultRunInPoint() : null;
            EnterApproach(now, runIn, 0f);
            approachEndsAtVia = runIn.HasValue;
            return true;
        }

        private ExecutorStatus TickJump(Player player, float now, out Vector3 dir)
        {
            ExecutorStatus status = jump.Tick(Bot, player, now, blockedNow, out dir);
            if (status != ExecutorStatus.Running) return status;
            // contract: a Sprint jump runs up sprinting; a Run jump (and the walk back to the run-up point) does not
            if (jump.WantsSprint) MotionDriver.RequestSprint(lease);
            else if (jump.Phase == JumpPhase.LeadIn || jump.Phase == JumpPhase.RunUp) MotionDriver.ReleaseSprint(lease);
            if (jump.JumpNow)
            {
                // the run-up input of this frame goes first: EFT's Jump state reads the movement at its entry
                MotionDriver.Move(lease, jump.Direction, JumpPolicy.RunSpeed, JumpPolicy.RunSpeed);
                bool called = MotionDriver.TryJump(lease, out string refused);
                jump.Takeoff(called, refused, now);
                if (called) AgentHost.JumpTakeoffs++;
                if (called && jump.RunTakeoff) AgentHost.JumpRunTakeoffs++;   // RC173s rule 2
                V2Log.Event("v2.agent.jump", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), ok = called, refused,
                    gait = jump.Sprint ? "Sprint" : "Run", takeoff = TakeoffSample(), corrections = jump.Corrections, blocks = jump.Blocks,
                    runTakeoff = jump.RunTakeoff, standIn = jump.StandIn,   // RC173s
                    demonstrated = edge?.Jump == null ? null : new { mode = edge.Jump.ApproachMode, speed = Math.Round(edge.Jump.ApproachSpeed, 2) },
                    span = Math.Round(jump.Span, 2), body = Body()
                });
                if (!called) return ExecutorStatus.Failed;
            }
            return status;
        }

        private object TakeoffSample() => new
        {
            distance = Math.Round(jump.AtDistance, 2), forward = Math.Round(jump.AtForward, 2), lateral = Math.Round(jump.AtLateral, 2),
            facing = Math.Round(jump.AtFacing, 3), heading = Math.Round(jump.AtHeading, 3), landing = Math.Round(jump.AtLanding, 2), speed = Math.Round(jump.AtSpeed, 2),
            lead = Math.Round(jump.AtLead, 2), state = jump.AtState, sprinting = jump.AtSprinting
        };

        /// <summary>RC171: v2.agent.crossing "jump": the data the executor starts from.</summary>
        private object JumpBegin()
        {
            var d = edge?.Jump;
            return new
            {
                gait = d?.ApproachMode, demonstratedSpeed = d == null ? 0 : Math.Round(d.ApproachSpeed, 2), phase = jump.Phase.ToString(), refused = jump.FailureReason,
                rawStart = d == null ? null : V(new Vector3(d.RawStart.X, d.RawStart.Y, d.RawStart.Z)),
                rawEnd = d == null ? null : V(new Vector3(d.RawEnd.X, d.RawEnd.Y, d.RawEnd.Z)),
                span = Math.Round(jump.Span, 2), forward = Math.Round(jump.Forward, 2), lateral = Math.Round(jump.Lateral, 2),
                runUp = Math.Round(jump.RunUp, 2), runUpShortened = jump.RunUpShortened, speedAlong = Math.Round(jump.StartSpeedAlong, 2),   // RC171b
                rolling = jump.Rolling,   // RC173f
                runUpLane = jump.RunUpLane,   // RC171c
                outOfRange = jump.OutOfRange, standIn = jump.StandIn   // RC173s
            };
        }

        /// <summary>RC171: v2.agent.result / failure "jump" (G6: where it stopped and why).</summary>
        private object JumpTrace() => new
        {
            gait = jump.Sprint ? "Sprint" : "Run", phase = jump.Phase.ToString(), triggered = jump.Triggered, started = jump.Started, sawState = jump.SawJumpState,
            stateLatency = Math.Round(jump.StateLatency, 2), corrections = jump.Corrections, takeoffBlock = jump.TakeoffBlock, blocks = jump.Blocks,
            forward = Math.Round(jump.Forward, 2), lateral = Math.Round(jump.Lateral, 2), refused = jump.Refused,
            takeoff = jump.Triggered ? TakeoffSample() : null, sprintSeconds = Math.Round(jump.SprintSeconds, 2),
            air = Math.Round(jump.AirSeconds, 2), maxHeight = Math.Round(jump.MaxHeight, 2), span = Math.Round(jump.Span, 2),
            landForward = Math.Round(jump.LandForward, 2), landDrop = Math.Round(jump.LandDrop, 2), toSettle = Math.Round(jump.LandToSettle, 2),
            unsteady = jump.LandingUnsteady, completion = jump.Completion, facing = FacingTrace(),
            runUp = Math.Round(jump.RunUp, 2), runUpShortened = jump.RunUpShortened, speedAlong = Math.Round(jump.StartSpeedAlong, 2),   // RC171b
            rolling = jump.Rolling, rollingMissed = jump.RollingMissed,   // RC173f
            raisedLanding = jump.RaisedLanding,
            runUpLane = jump.RunUpLane, farSide = jump.FarSide, sprintCorrections = jump.SprintCorrections,   // RC171c
            outOfRange = jump.OutOfRange, standIn = jump.StandIn, runTakeoff = jump.RunTakeoff,   // RC173s
            takeoffSkipped = jump.TakeoffSkipped, missedFrom = float.IsNaN(jump.MissedFrom) ? (double?)null : Math.Round(jump.MissedFrom, 2),   // RC203
            missedTick = float.IsNaN(jump.MissedTick) ? (double?)null : Math.Round(jump.MissedTick, 3)
        };
    }
}
