#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Arbitration;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.TestTools;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC171h: the crouch gait of a Walk crossing (docs/CoreV2-Roadmap_zh-TW.md, RC171h section 5). The decisions are
    /// PosturePolicy's; this wires them to the lease's pose channel (MotionDriver.HoldPose):
    /// - Approach / Execute / Recover: the pose is held (the body starts going down on the way to the staging point),
    ///   sprint released, the walk capped at PosturePolicy.MaxSpeed.
    /// - Execute: a gate 0.3 m before the lane start - not down yet there: a stop (StopIntent.PostureChange), and after
    ///   1.5 s postureNotReached (no attempt). Once down, 0.5 s above the pose is postureLost (ExecuteStalled).
    /// - Exit: the hold is given back (the deferred / earlier pose is written back). Releasing the lease always does
    ///   that too, so no path out of a crossing keeps a bot crouched.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private float postureRequired = PosturePolicy.Standing;
        private int postureEdge = -1;
        private bool postureForced, postureEdgeCrouch, postureEverReached, postureWaiting, postureDone, postureLostNoted, postureBypass;
        private float postureBeganAt = -1f, postureReachFrom = -1f, postureReachSeconds = -1f, postureAboveSince = -1f, postureGateFrom = -1f, postureGateWaited;
        private float postureGateAlong, postureMaxLevel = float.NaN, postureRestoredTo = float.NaN;
        private int postureRefusals = -1;
        private int postureRegates;   // RC172b3

        /// <summary>RC171h: this crossing's cooldown slot (a crouch link cools down apart from the standing Walk links).</summary>
        private int CooldownSlot => LinkRules.CooldownSlot(edgeClass, edge != null && edge.Crouch);

        private bool PostureHolds => PosturePolicy.Holds(postureRequired);

        private static bool ForcedCrouchOn()
        {
            try { return TestToolsHost.Options?.CrouchWalk?.Value == true; }
            catch { return false; }
        }

        /// <summary>Pick the pose of this crossing once (the F12 forced mode: test bots on any Walk link).</summary>
        private void ChoosePosture(float now)
        {
            ResetPosture();
            postureEdge = EdgeId;
            if (MotionDriver.CrouchHidden) return;   // a pose writer went past the guard this raid: no crouching at all
            postureEdgeCrouch = edge != null && edge.Crouch;
            bool forced = TestBotRoster.IsTest(Bot) && ForcedCrouchOn();
            postureRequired = PosturePolicy.Required(edgeClass == EdgeClass.Walk, edgeClass == EdgeClass.Drop, postureEdgeCrouch, edge != null ? edge.RequiredPose : 1f, forced);   // RC193a: a Drop too
            postureForced = forced && !postureEdgeCrouch && PostureHolds;
        }

        private void ResetPosture()
        {
            postureRequired = PosturePolicy.Standing;
            postureEdge = -1;
            postureForced = postureEdgeCrouch = postureEverReached = postureWaiting = postureDone = postureLostNoted = postureBypass = false;
            postureRegates = 0;   // RC172b3
            postureBeganAt = postureReachFrom = postureReachSeconds = postureAboveSince = postureGateFrom = -1f;
            postureGateWaited = 0f; postureGateAlong = 0f;
            postureMaxLevel = float.NaN; postureRestoredTo = float.NaN;
            postureRefusals = -1;
        }

        /// <summary>Every tick of the crossing (before the state's own work): keep the pose held and sprint off.</summary>
        private void TickPostureHold(float now)
        {
            if (!lease.Valid || EdgeId < 0) return;
            if (State != AgentState.Approach && State != AgentState.Execute && State != AgentState.Recover) return;
            if (postureEdge != EdgeId) ChoosePosture(now);
            if (!PostureHolds || postureDone) return;
            // RC195: a crouched Drop's run-in goes down where the player went down on it (standing before, over what the
            // player stepped over standing); once down it stays down for the crossing
            if (postureBeganAt < 0f && DropCrouchDeferred()) return;
            if (postureBeganAt < 0f && WalkCrouchDeferred()) return;   // RC213: a gap walk goes down near its crouch point, standing before
            if (!MotionDriver.HoldPose(lease, postureRequired)) return;
            if (postureBeganAt < 0f)
            {
                postureBeganAt = now; postureReachFrom = now;
                AgentHost.PostureHolds++;
                if (WalkCrouchLate()) AgentHost.GapCrouchLate++;   // RC213
                if (postureForced) AgentHost.PostureForcedHolds++;
                V2Log.Event("v2.agent.pose", Bot, new
                {
                    phase = "hold", edgeId = EdgeId, kind = edge?.Kind.ToString(), pose = Math.Round(postureRequired, 2), forced = postureForced,
                    edgeCrouch = postureEdgeCrouch, state = State.ToString(), level = Math.Round(MotionDriver.PoseLevel(Bot), 2),
                    distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2), crouchDetail = edge?.CrouchDetail,
                    crouchAlong = WalkCrouchLate() ? (double?)Math.Round(exec.Along, 2) : null   // RC213: where the gap walk went down
                });
            }
            MotionDriver.ReleaseSprint(lease);
        }

        /// <summary>RC195: the crouch of this Drop waits for its run-in's crouch point (the Approach too: standing to the staging point).</summary>
        private bool DropCrouchDeferred()
        {
            if (edgeClass != EdgeClass.Drop || !dropHasCrouch || dropRunIn == null) return false;
            if (State != AgentState.Execute) return true;
            return !drop.CrouchDue;
        }

        /// <summary>
        /// RC213: the crouch hold of a walk with a crouch point (a gap leg, LegChainPolicy.CrouchFromIndex) waits for the body
        /// to near it on the lane (WalkExecutor.CrouchDue; standing on the way to the staging point and across what lies before
        /// it); once down it stays down for the crossing. The gate then stops the body where it is until it is down.
        /// </summary>
        private bool WalkCrouchDeferred()
        {
            if (!WalkCrouchLate()) return false;
            if (State != AgentState.Execute) return true;
            return !exec.CrouchDue;
        }

        private bool WalkCrouchLate() => edgeClass == EdgeClass.Walk && edge != null && edge.HasCrouchFrom;

        /// <summary>The Execute budget input: a crouch walk is slower and may wait at the gate.</summary>
        private float PostureBudget(float corridorLength) => PostureHolds && !postureDone ? PosturePolicy.BudgetLength(corridorLength) : corridorLength;

        /// <summary>At the Execute begin: where the gate stands on the lane.</summary>
        private void BeginPostureGate()
        {
            postureGateAlong = PosturePolicy.GateAlong(exec.LaneStartArc);
            postureGateFrom = -1f;
            postureWaiting = false;
            if (postureEverReached)
            {
                // a retry over the same link: the gate holds again (the pose may have risen during the recovery)
                postureEverReached = false; postureAboveSince = -1f; postureReachFrom = Time.time;
            }
        }

        /// <summary>
        /// The crouch gate and the lost-pose check of a running Walk. Returns true when the body waits at the gate this
        /// frame (the stop is written here); may turn the status into a failure.
        /// </summary>
        private bool TickPostureGate(float now, ref ExecutorStatus status, ref AgentStateMachine.Input input)
        {
            postureWaiting = false;
            if (!PostureHolds || postureDone || postureBeganAt < 0f || status != ExecutorStatus.Running) return false;
            float level = MotionDriver.PoseLevel(Bot);
            bool reached = PosturePolicy.Reached(level, postureRequired);
            if (postureEverReached && PosturePolicy.Finite(level) && (float.IsNaN(postureMaxLevel) || level > postureMaxLevel)) postureMaxLevel = level;
            if (reached)
            {
                if (!postureEverReached)
                {
                    postureEverReached = true;
                    postureReachSeconds = now - postureReachFrom;
                    AgentHost.PostureReached++;
                    AgentHost.PostureReachSeconds.Add(postureReachSeconds);
                    if (postureGateFrom >= 0f) postureGateWaited = now - postureGateFrom;
                    V2Log.Event("v2.agent.pose", Bot, new
                    {
                        phase = "reached", edgeId = EdgeId, seconds = Math.Round(postureReachSeconds, 2), level = Math.Round(level, 2),
                        along = Math.Round(exec.Along, 2), gateAlong = Math.Round(postureGateAlong, 2), gateWaited = Math.Round(postureGateWaited, 2)
                    });
                }
                postureAboveSince = -1f;
                return false;
            }
            if (postureEverReached)
            {
                if (postureAboveSince < 0f) postureAboveSince = now;
                if (!PosturePolicy.Lost(true, now - postureAboveSince)) return false;
                if (PosturePolicy.MayRegate(postureRegates))
                {
                    // RC172b3 (raid 20261117-202849, 326.9 s): the pose rose inside the van; failing sent the bot back to the
                    // entry. Instead it stops where it is and goes down again (the gate at the current place on the lane).
                    postureRegates++;
                    AgentHost.PostureRegates++;
                    postureEverReached = false; postureAboveSince = -1f; postureReachFrom = now;
                    postureGateAlong = Math.Min(postureGateAlong, exec.Along);
                    postureGateFrom = -1f;
                    V2Log.Event("v2.agent.pose", Bot, new
                    {
                        phase = "regate", edgeId = EdgeId, level = Math.Round(level, 2), pose = Math.Round(postureRequired, 2),
                        along = Math.Round(exec.Along, 2), regates = postureRegates
                    });
                    return false;
                }
                postureLostNoted = true;
                postureRefusals = MotionDriver.PoseRefusals(lease);
                postureBypass = MotionDriver.NotePoseLost(lease, level);
                AgentHost.PostureLost++;
                V2Log.Event("v2.agent.pose", Bot, new
                {
                    phase = "lost", edgeId = EdgeId, level = Math.Round(level, 2), pose = Math.Round(postureRequired, 2),
                    above = Math.Round(now - postureAboveSince, 2), along = Math.Round(exec.Along, 2), refusals = postureRefusals, bypass = postureBypass
                });
                status = ExecutorStatus.Failed;
                input.ExecutorFailure = "postureLost";
                return false;
            }
            float waited = postureGateFrom < 0f ? 0f : now - postureGateFrom;
            switch (PosturePolicy.Gate(false, exec.Along, postureGateAlong, waited))
            {
                case PostureGate.Wait:
                    if (postureGateFrom < 0f) postureGateFrom = now;
                    exec.HoldProgress(now);
                    MotionDriver.Stop(lease, StopIntent.PostureChange);
                    postureWaiting = true;
                    return true;
                case PostureGate.NotReached:
                    postureGateWaited = waited;
                    AgentHost.PostureNotReached++;
                    V2Log.Event("v2.agent.pose", Bot, new
                    {
                        phase = "notReached", edgeId = EdgeId, level = Math.Round(level, 2), pose = Math.Round(postureRequired, 2),
                        waited = Math.Round(waited, 2), along = Math.Round(exec.Along, 2), refusals = MotionDriver.PoseRefusals(lease)
                    });
                    status = ExecutorStatus.Failed;
                    // RC172b3: a body already inside the lane (a regate, a resume) failed while walking it: attempted, so the
                    // ladder resumes it in place instead of restaging it behind the entry
                    input.ExecutorFailure = postureRegates > 0 || exec.Along >= FailureLadder.LaneResumeMinAlong ? "postureLost" : "postureNotReached";
                    return false;
                default:
                    return false;
            }
        }

        /// <summary>The walk speed cap while the pose is held (NaN: no cap of its own).</summary>
        private float PostureSpeedCap(float otherCap) => PostureHolds && !postureDone && postureBeganAt >= 0f ? PosturePolicy.SpeedCap(otherCap) : otherCap;

        /// <summary>The walk is past the exit: stand again (the deferred / earlier pose is written back).</summary>
        private void EndPostureHold(string reason)
        {
            if (postureDone || postureBeganAt < 0f) return;
            postureDone = true;
            if (postureRefusals < 0) postureRefusals = MotionDriver.PoseRefusals(lease);
            postureRestoredTo = MotionDriver.ReleasePose(lease, reason);
            if (!float.IsNaN(postureRestoredTo)) AgentHost.PostureReleased++;
        }

        /// <summary>v2.agent.crossing / result / failure "posture" (null without a hold).</summary>
        private object PostureTrace()
        {
            if (!PostureHolds && postureBeganAt < 0f) return null;
            return new
            {
                pose = Math.Round(postureRequired, 2), forced = postureForced, edgeCrouch = postureEdgeCrouch,
                held = postureBeganAt >= 0f, reached = postureEverReached, reachSeconds = Math.Round(postureReachSeconds, 2),
                gateAlong = Math.Round(postureGateAlong, 2), gateWaited = Math.Round(postureGateWaited, 2), waiting = postureWaiting,
                level = Math.Round(MotionDriver.PoseLevel(Bot), 2), maxLevelAfterReach = float.IsNaN(postureMaxLevel) ? (double?)null : Math.Round(postureMaxLevel, 2),
                lost = postureLostNoted, bypass = postureBypass,
                refusals = postureRefusals >= 0 ? postureRefusals : MotionDriver.PoseRefusals(lease),
                released = postureDone, restoredTo = float.IsNaN(postureRestoredTo) ? (double?)null : Math.Round(postureRestoredTo, 2)
            };
        }
    }
}
