#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173s pure forward-only Jump rules (raid 20261120-211118, bigmap g2; offline-tested, no Unity types).
    /// Jump #89 (Sprint, span 6.94 m, demonstrated 5.45 m/s) takes off at the top of ramp WalkThrough #197 beside Vault #126
    /// (same staging point, same landing level). Knight was taken over 0.8 - 1.1 m before the takeoff point three times and
    /// each time walked back down the ramp up to 6 m (a 180-degree turn, 3 corrections, 10 - 13 s), through Ghost and Leon
    /// waiting on the ramp for Vault #126 (held 12.7 s and 23.3 s), missed the takeoff window and failed. Jump #88 (Sprint,
    /// span 1.87 m): Chris arrived at 4.13 m/s in the Run state, the gait rule (Sprint state only) let it run past the window,
    /// and it walked back twice (407 degrees turned). The rules, for every Jump and every bot:
    ///  1. The executor never moves the body back: no lead-in behind it, no run-up again after a miss or a run-up without
    ///     the Sprint state. It runs forward from where it stands and jumps in the legacy takeoff window.
    ///  2. A Sprint jump takes off in the Run state at RunTakeoffSpeed (70 % of the demonstrated speed, at most 3.5 m/s;
    ///     #89 crossed at 3.94 m/s and came down at 90 % of its span), or at any run speed when no stand-in link exists -
    ///     forward and jump is then the only way on.
    ///  3. A body out of range - past the takeoff point, too far off the line, or without the room ahead to reach its
    ///     takeoff gait - goes over the stand-in link at once when there is one (Vault #126 by Jump #89); without one it runs
    ///     forward and jumps (rule 2), and past the takeoff point it hands the jump to the arbiter (a stand-in first).
    ///  4. A passed takeoff window is a miss for the arbiter (a stand-in first), never a walk back.
    ///  5. The admitted approach ends where the body stands when it is already on the jump line between its approach point
    ///     and the takeoff point; where the run-up approach point is not usable, the approach ends 1.1 m before the takeoff
    ///     point (never on or past it).
    /// </summary>
    internal static class JumpForwardPolicy
    {
        internal const float RunTakeoffFraction = 0.7f, RunTakeoffMaxSpeed = 3.5f;
        internal const float RunRoomMetres = 0.6f;          // a Run jump reaches the Run state and 1.1 m/s within this from a standstill
        internal const float InPlaceLateral = 0.6f;         // rule 5: on the jump line
        internal const float ShortApproachMetres = 1.1f;    // rule 5: the fallback approach point before the takeoff point
        internal const string LandingLateral = "landingLateral";   // RC232
        internal const string PastTakeoff = "pastTakeoff", OffLine = "offLine", NoRoom = "noRoom";

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Rule 2: the speed at which a Sprint jump may take off in the Run state.</summary>
        internal static float RunTakeoffSpeed(float demonstratedSpeed)
        {
            float d = Finite(demonstratedSpeed) && demonstratedSpeed > 0f ? demonstratedSpeed * RunTakeoffFraction : RunTakeoffMaxSpeed;
            return Math.Max(JumpPolicy.MinSpeed, Math.Min(RunTakeoffMaxSpeed, d));
        }

        /// <summary>
        /// Rule 2: the takeoff gait. A Run jump: Run or Sprint (RC171). A Sprint jump: the Sprint state, or the Run state at
        /// RunTakeoffSpeed - at any speed when no stand-in link exists.
        /// </summary>
        internal static bool GaitOk(bool sprintJump, bool sprintState, bool runState, float speed, float demonstratedSpeed, bool standIn)
        {
            if (!sprintJump) return runState || sprintState;
            if (sprintState) return true;
            if (!runState) return false;
            return !standIn || (Finite(speed) && speed >= RunTakeoffSpeed(demonstratedSpeed));
        }

        /// <summary>
        /// JumpPolicy.Block with rule 2 for the gait (the order and the other rules are the legacy ones). Null: jump now.
        /// </summary>
        internal static string Block(bool sprintJump, in JumpPolicy.Takeoff t, float demonstratedSpeed, bool standIn)
        {
            if (!t.Grounded) return "airborne";
            if (t.Transition) return "transition";
            if (t.Forward > JumpPolicy.MaxOvershoot) return "overshot";
            if (t.Forward < -JumpPolicy.TakeoffLead(t.Speed)) return "early";
            if (!(t.Lateral <= JumpPolicy.MaxLateral)) return "lateral";
            if (!(t.FacingDot >= JumpPolicy.MinFacingDot)) return "facing";
            if (!(t.HeadingDot >= JumpPolicy.MinHeadingDot)) return "heading";
            if (!JumpPolicy.LandsOnLine(t)) return LandingLateral;   // RC232: the heading carries the body off the landing
            if (!(t.Speed >= JumpPolicy.MinSpeed)) return "speed";
            if (!GaitOk(sprintJump, t.SprintState, t.RunState, t.Speed, demonstratedSpeed, standIn)) return "gait";
            if (!t.CanJump) return "canJump";
            return null;
        }

        /// <summary>Rule 3: how far off the jump line the body may stand for this much room ahead (0.5 m, up to 1.5 m far back).</summary>
        internal static float LateralAllowed(float room)
        {
            float r = Finite(room) ? Math.Max(0f, room) : 0f;
            return JumpPolicy.LeadInLateral + Math.Min(JumpPolicy.MaxLeadInLateral - JumpPolicy.LeadInLateral, r * JumpPolicy.FarBackLateralSlope);
        }

        /// <summary>
        /// Rule 3: null when the body can run forward from where it stands and take off in the jump's gait, else why not:
        /// "pastTakeoff", "offLine" or "noRoom". A Sprint jump: already sprinting or running at RunTakeoffSpeed along the line,
        /// or the RC171b run-up room ahead (2.4 m moving at 2 m/s, else 4 m, less RC171's 0.4 m slack). A Run jump: 0.6 m of
        /// room or 1.1 m/s along the line.
        /// </summary>
        internal static string OutOfRange(bool sprintJump, float forward, float lateral, float speedAlong, bool sprinting, float demonstratedSpeed)
        {
            if (!Finite(forward) || !Finite(lateral)) return OffLine;
            if (forward > JumpPolicy.MaxOvershoot) return PastTakeoff;
            float room = Math.Max(0f, -forward);
            if (Math.Abs(lateral) > LateralAllowed(room)) return OffLine;
            float along = Finite(speedAlong) ? speedAlong : 0f;
            if (!sprintJump) return room >= RunRoomMetres || along >= JumpPolicy.MinSpeed ? null : NoRoom;
            if ((sprinting && along >= JumpPolicy.MinSpeed) || along >= RunTakeoffSpeed(demonstratedSpeed)) return null;
            float runUp = JumpPolicy.RunUpFor(true, 0, forward, lateral, along);
            return room >= runUp - 0.4f ? null : NoRoom;
        }

        /// <summary>
        /// RC203 (bigmap raid 20261127-113512, #89): 70 ticks "early", then one tick 0.33 m past the takeoff point - the whole
        /// takeoff window (TakeoffLead before .. MaxOvershoot past the raw start) passed between two ticks, so no rule but
        /// "overshot" was ever seen there. Logged (jump.takeoffSkipped, the forward a tick before and the tick's time) to tell
        /// a body moved on in one tick from one that ran through the window blocked by another rule.
        /// </summary>
        internal static bool TakeoffSkipped(float previousForward, float forward, float speed)
        {
            if (!Finite(previousForward) || !Finite(forward)) return false;
            return previousForward < -JumpPolicy.TakeoffLead(speed) && forward > JumpPolicy.MaxOvershoot;
        }

        /// <summary>Rule 4: a body past the takeoff window without jumping is a miss handed to the arbiter (no walk back).</summary>
        internal static bool Missed(float forward) => JumpPolicy.Overshot(forward);

        /// <summary>
        /// Rule 5: the admitted approach ends where the body stands - on the jump line (0.6 m) behind the takeoff point and no
        /// further back than the approach point (approachBack metres before the takeoff point) plus the arrival radius.
        /// </summary>
        internal static bool StartsInPlace(float forward, float lateral, float approachBack)
        {
            if (!Finite(forward) || !Finite(lateral) || !Finite(approachBack)) return false;
            return forward <= 0f && forward >= -(Math.Max(0f, approachBack) + AgentStateMachine.ApproachArriveMetres) && Math.Abs(lateral) <= InPlaceLateral;
        }
    }

    /// <summary>
    /// RC173s rule 6 (raid 20261120-211118, ramp WalkThrough #1000038 -> DropDown #1000039): Chris, Leon and Knight each waited
    /// in line on the drop's staging point straight off the ramp at 2.5 m/s and slid 0.65 m on, past the drop's lip entry
    /// (still on top). Admitted, each was walked back 0.25 m to the staging point (turning round) and then forward over the
    /// lip: the step back before every queued drop. Ghost, chained without a wait, dropped at once. A body standing past the
    /// staging point on the drop's own line, on the staging level, starts the drop where it is.
    /// </summary>
    internal static class ForwardStartPolicy
    {
        internal const float AheadMaxMetres = 1.5f, AheadLengthFraction = 0.5f, AheadLateral = 0.6f, AheadMaxDy = 0.4f;

        /// <summary>
        /// along / lateral: the body along and across staging -> settle (positive along: past the staging point); dy: body
        /// height above the staging point; length: staging -> settle. True: a Drop starts in place (at most half the drop, 1.5 m).
        /// </summary>
        internal static bool DropAhead(float along, float lateral, float dy, float length)
        {
            if (float.IsNaN(along) || float.IsNaN(lateral) || float.IsNaN(dy) || float.IsNaN(length) || length <= 1e-3f) return false;
            if (!(along > 0f)) return false;
            float max = Math.Min(AheadMaxMetres, AheadLengthFraction * length);
            return along <= max && Math.Abs(lateral) <= AheadLateral && Math.Abs(dy) <= AheadMaxDy;
        }

        /// <summary>
        /// RC232 rule C (raid 20261206-223711, a temporary DropDown off a top the NavMesh does not cover): the staging point sat on
        /// the NavMesh 0.44 m below and 0.48 m behind the lip the player stepped off. Three queued followers stood on the lip,
        /// 0.42 - 0.72 m past the staging point and 0.41 - 0.51 m above it - over AheadMaxDy - and were walked back to the staging
        /// point at 2.2 m/s, carried on past it and turned round (175 - 185 degrees) before every drop. The body's height is
        /// measured against the staging point or the drop's lip (its entry), whichever it is nearer to.
        /// </summary>
        internal static bool DropAhead(float along, float lateral, float dyStaging, float dyLip, float length)
            => DropAhead(along, lateral, NearerDy(dyStaging, dyLip), length);

        /// <summary>RC232 rule C: the height difference nearer to zero (NaN: the other one).</summary>
        internal static float NearerDy(float dyStaging, float dyLip)
        {
            if (float.IsNaN(dyLip) || float.IsInfinity(dyLip)) return dyStaging;
            if (float.IsNaN(dyStaging) || float.IsInfinity(dyStaging)) return dyLip;
            return Math.Abs(dyLip) < Math.Abs(dyStaging) ? dyLip : dyStaging;
        }
    }
}
