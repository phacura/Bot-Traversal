#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173f rolling start (pure, offline-tested; no Unity types). One rule for every crossing that needs a run-in /
    /// run-up (Vault, Climb, Jump): a body that already runs along the travel line, on it and before the trigger window,
    /// goes straight into the run-in / run-up. It does not walk back to the lead-in point first.
    ///
    /// Raid 20261119-143334 (slope WalkThrough -> Vault #126; the same shape as the earlier box Climb): every follower
    /// and general bot arrived running along the line (2.5 - 2.8 m/s, heading 0 - 13 degrees, lateral 0.0 - 0.25 m,
    /// 0.33 - 0.38 m before the raw start). NeedsLeadIn (forward > -0.6 m) sent each one 1.2 m back: it turned round
    /// (facing error 175 - 180 degrees), walked back, turned again and only then vaulted - every #126 start: 5 in that raid,
    /// 1 in raid 20261118-230254. Lead-in walk-backs are kept for what they are for: a body off the line, turned away,
    /// standing, or already inside / past the trigger window.
    ///
    /// The run-in counts the motion it already saw as its forward evidence; the first miss of a rolling start walks back
    /// as before without using up a correction, so a rolling start is never worse than the walk-back it replaces.
    /// </summary>
    internal static class RollingStartPolicy
    {
        // Vault / Climb: moving along the line at least this fast (a walking body at the run-in speed qualifies)
        internal const float VaultMinSpeedAlong = 1.0f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>
        /// Vault / Climb: start the run-in rolling. <paramref name="forward"/> / <paramref name="lateral"/> relative to the
        /// raw start and the travel line, <paramref name="headingDegrees"/> body forward vs the line, <paramref name="speedAlong"/>
        /// the planar velocity along the line, <paramref name="leadInMetres"/> the lead-in this start would walk back for.
        /// A standing start (a confined Climb) keeps its own stand point and turn in place.
        /// </summary>
        internal static bool Vault(float forward, float lateral, float headingDegrees, float speedAlong, float leadInMetres)
        {
            if (!Finite(forward) || !Finite(lateral) || !Finite(headingDegrees) || !Finite(speedAlong)) return false;
            if (VaultClimbPolicy.StandingStart(leadInMetres)) return false;
            if (!VaultClimbPolicy.NeedsLeadIn(forward, lateral, leadInMetres)) return false;   // no walk-back to save
            if (forward > VaultClimbPolicy.TriggerFrontier) return false;                       // already in the trigger window: too late to settle in
            if (forward < -leadInMetres) return false;                                          // behind the lead-in point: the lead-in walks forward anyway
            if (Math.Abs(lateral) > VaultClimbPolicy.LeadInLateral) return false;
            if (headingDegrees > VaultClimbPolicy.AlignedDegrees) return false;
            return speedAlong >= VaultMinSpeedAlong;
        }

        /// <summary>The run-in's starting forward for a rolling start: the motion already seen is its forward evidence.</summary>
        internal static float VaultRunInForward0(float forward) => forward - VaultClimbPolicy.ForwardEvidence;

        /// <summary>
        /// Jump: start the run-up rolling - running along the line at the moving-along speed in the gait the jump needs
        /// (Sprint for a Sprint jump), facing and heading along it, on it, and before the takeoff window.
        /// </summary>
        internal static bool Jump(bool sprintJump, float forward, float lateral, float facingDot, float headingDot, float speedAlong,
                                  bool runState, bool sprintState, float runUpMetres)
        {
            if (!Finite(forward) || !Finite(lateral) || !Finite(facingDot) || !Finite(headingDot) || !Finite(speedAlong)) return false;
            if (!JumpPolicy.NeedsLeadIn(forward, lateral, runUpMetres)) return false;   // no walk-back to save
            if (forward > -JumpPolicy.HorizonMaxMetres) return false;                     // inside / past the takeoff window
            if (forward < -runUpMetres) return false;
            if (Math.Abs(lateral) > JumpPolicy.MaxLateral) return false;
            if (facingDot < JumpPolicy.MinFacingDot || headingDot < JumpPolicy.MinHeadingDot) return false;
            if (sprintJump ? !sprintState : !(runState || sprintState)) return false;
            return speedAlong >= JumpPolicy.MovingAlongSpeed;
        }

        /// <summary>A rolling start that overshot: walk back without using up a correction (once).</summary>
        internal static bool FreeMiss(bool rolling, bool missedBefore) => rolling && !missedBefore;

        // ---------------- RC173g: a Walk hands over before the run-up link it ends past ----------------
        // Raid 20261119-155349 (Customs, the ramp): WalkThrough #197 / #200 up the ramp end at x 465.89 / 466.38, past the
        // takeoff of Jump #89 (466.33) and the raw start of Vault #126 (466.01). The walk ran to its end, so the next step
        // began 0.04 - 0.21 m past its start at 2.2 - 5.3 m/s and walked 1.2 - 4 m back (facing error 155 - 180 degrees):
        // both followers on #89 (trail chain), Chris on #126 (route). A Walk whose end lies past the start of a run-up link
        // along the same way now completes just before that start, so the run-up link begins rolling.

        // 1.0 / 1.2 m before the start: the next step's start may come 0.3 s later (Chris, 349.6 s: a route rejoin of 0.32 s at
        // 2.2 m/s carried the body from -0.37 to +0.04); from there the body is still before the trigger / takeoff window,
        // so it either needs no walk-back (Vault forward <= -0.6, Jump beyond the run-up) or starts rolling.
        // RC173h (raid 20261119-172209): the 1.2 m hand-over still left every Jump #89 / #1000027 start 1.1 m before the takeoff
        // (778.7, 801.0, 803.1 s: forward -1.12 / -1.14 / -1.16 at 2.5 - 2.8 m/s, Run, not Sprint), so the Sprint jump took its
        // 4 m standing run-up: a 2.9 m walk back and a turn. A Jump is now handed over where its run-up begins - the standing
        // Sprint run-up plus the takeover margin (JumpPolicy 4.0 + 0.5 m) - so the run-up is the walk's own forward motion.
        // Ramps up to the takeoff (WalkThrough #197 rises 0.5 m per metre) need more height room further back: 1 m within the
        // first metre, then 0.5 m per metre, at most 2.5 m (the run-up line must also be open on the NavMesh, AgentHandoff).
        internal const float HandoffJumpMetres = 4.5f, HandoffVaultMetres = 1.0f;   // RC173h: Jump was 1.2 m
        internal const float HandoffMaxPastMetres = 1.5f, HandoffMinDot = 0.9f, HandoffLateral = 0.5f, HandoffVertical = 1.0f;
        internal const float HandoffFlatMetres = 1f, HandoffSlope = 0.5f, HandoffMaxVertical = 2.5f;   // RC173h
        internal const float HandoffChainMetres = HandoffJumpMetres + 0.5f;                           // RC173h

        /// <summary>How far before the run-up link's start the Walk hands over.</summary>
        internal static float HandoffAhead(bool jump) => jump ? HandoffJumpMetres : HandoffVaultMetres;

        /// <summary>
        /// The Walk ends past the hand-over point of a run-up link on the same way: its end lies more than <paramref name="ahead"/>
        /// forward of the link's start (at most 1.5 m past it), on the link's line, and the Walk's last direction runs along the link.
        /// </summary>
        internal static bool HandoffApplies(float endForward, float endLateral, float endDy, float dirDot, float ahead)
        {
            if (!Finite(endForward) || !Finite(endLateral) || !Finite(endDy) || !Finite(dirDot) || !Finite(ahead)) return false;
            return dirDot >= HandoffMinDot && endForward > -ahead && endForward <= HandoffMaxPastMetres &&
                   Math.Abs(endLateral) <= HandoffLateral && Math.Abs(endDy) <= HandoffVertical;
        }

        /// <summary>The walking body reached the hand-over point: on the link's line, at most <paramref name="ahead"/> before its start.</summary>
        internal static bool HandoffReached(float forward, float lateral, float dy, float ahead)
        {
            if (!Finite(forward) || !Finite(lateral) || !Finite(dy) || !Finite(ahead)) return false;
            return forward >= -ahead && Math.Abs(lateral) <= HandoffLateral && Math.Abs(dy) <= HandoffVerticalAt(forward);
        }

        /// <summary>RC173h: the height room of the hand-over point: 1 m within a metre of the start, then 0.5 m per metre, at most 2.5 m.</summary>
        internal static float HandoffVerticalAt(float forward)
            => !Finite(forward) ? HandoffVertical : Math.Min(HandoffMaxVertical, HandoffVertical + HandoffSlope * Math.Max(0f, -forward - HandoffFlatMetres));

        /// <summary>
        /// RC173h: a Walk that handed over to the run-up step goes straight on to it (the chain's 2 m rule would hand the bot
        /// back first, and the next approach would stop at the staging point 0.7 m before the takeoff again).
        /// </summary>
        internal static bool HandoffChains(bool handedOver, float nextPlanar, float nextDy)
            => handedOver && Finite(nextPlanar) && Finite(nextDy) && nextPlanar <= HandoffChainMetres && Math.Abs(nextDy) <= HandoffMaxVertical;

        /// <summary>
        /// RC173t rule 2: a Walk on the bot's own route that handed over to a published run-up link goes on to that link at once,
        /// the body still held, when the route's next link pair (past the Walk's) is that link and its start is within the chain
        /// reach. Raid 20261120-223650, 135.1 s / 142.9 s: WalkThrough #200 handed over to Jump #89 (RC173g); the agent rejoined
        /// in between, gave the body back to BotMover for 0.32 s while it sprinted on up the wagon ramp off the NavMesh, and
        /// BotMover snapped it 1.23 m / 1.58 m back to its last link point before #89 took it 0.03 s later.
        /// <paramref name="handoffEdge"/>: the published link the Walk handed over to (negative: a trail episode, not this rule).
        /// </summary>
        internal static bool RouteChains(bool handedOver, int handoffEdge, int nextPairAt, int nextPairEdge, float nextPlanar, float nextDy)
            => handoffEdge >= 0 && nextPairAt >= 0 && nextPairEdge == handoffEdge && HandoffChains(handedOver, nextPlanar, nextDy);
    }
}
