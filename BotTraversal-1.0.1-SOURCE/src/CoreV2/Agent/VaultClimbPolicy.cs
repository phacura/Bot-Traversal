#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC170 phases of one Vault / Climb crossing. LeadIn: walk back to the run-in point (the body is too close, past
    /// the raw start or off the line). RunIn: walk along the line into the raw start until the entry is acquired.
    /// Injected: the learned parameters are in the animator, waiting for EFT's action state. InState: EFT moves the
    /// body (Core v2 writes nothing). Landing: the action ended, waiting for a stable landing. Settling: walk on to the
    /// settle point.
    /// </summary>
    internal enum VaultPhase { LeadIn, RunIn, Injected, InState, Landing, Settling }

    /// <summary>
    /// RC170 pure rules of the Vault / Climb executor (offline-tested). The numbers are the legacy follower's
    /// (docs/CoreV2-VaultClimbContract_zh-TW.md sections 3 and 4): entry acquired at the raw start within 0.55 m,
    /// heading within 8 degrees (Vault) or 12 degrees (Climb), lateral within the obstacle's half width - 0.32 m
    /// (0.16 / 0.22 .. 0.75 m), at most 0.10 m past the raw start and not earlier than 0.24 m before it, forward
    /// motion of 0.08 m since the run-in began (a Climb within 0.30 m may stand), stable for 0.06 s; Vault in the Run
    /// or Sprint state, Climb with sprint released. Then the learned parameters are injected once (no TryVaulting).
    /// No Unity types.
    /// </summary>
    internal static class VaultClimbPolicy
    {
        // entry acquisition (legacy InjectedNativeVault* / LearningV32Entry* constants)
        internal const float TriggerDistance = 0.55f;
        internal const float VaultMaxHeading = 8f, ClimbMaxHeading = 12f;
        internal const float VaultMinLateral = 0.16f, ClimbMinLateral = 0.22f, MaxLateral = 0.75f, ObstacleMargin = 0.32f;
        internal const float MaxOvershoot = 0.10f;
        internal const float TriggerFrontier = -0.24f;
        internal const float ForwardEvidence = 0.08f, ProgressEpsilon = 0.04f, ClimbStandMetres = 0.30f;
        internal const float StableSeconds = 0.06f;
        internal const float ClimbMaxRise = 0.40f;
        internal const float EntryNoProgressSeconds = 1.2f, EntryTimeoutSeconds = 4.0f;
        internal const int MaxCorrections = 2;
        // run-in: the legacy staging rules (start at 0.95 m, 24 degrees aligned) and approach speeds (EFT move speed 0..1)
        internal const float LeadInMetres = 1.2f, LeadInArriveMetres = 0.25f, LeadInLateral = 0.5f;
        internal const float AlignedDegrees = 24f, AlignedSpeed = 0.9f, UnalignedSpeed = 0.6f;
        internal const float RunInLookahead = 0.6f;
        // after the injection
        internal const float StateWaitSeconds = 0.35f;           // no action state and no forward body motion: not started
        internal const float PendingNoProgressSeconds = 1.2f;    // body moves forward without the state: still pending (legacy V3.82)
        internal const float InStateMaxSeconds = 4f;
        internal const float LandingMaxSeconds = 3f;
        internal const float BackOnEntryMetres = 0.05f;         // forward of the raw start after the action: it did not cross
        internal const float SettleMetres = 0.6f, SettleMaxRise = 1.0f, SettleNoProgressSeconds = 1.2f;

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        /// <summary>Legacy pre-start check: finite height and length above 0.01 m (else "native vault geometry is invalid").</summary>
        internal static bool ParametersValid(float height, float length) => Finite(height) && Finite(length) && height > 0.01f && length > 0.01f;

        internal static float MaxHeading(bool climb) => climb ? ClimbMaxHeading : VaultMaxHeading;

        /// <summary>Half the obstacle's extent across the travel direction (axis-aligned bounds); NaN when unknown.</summary>
        internal static float HalfWidth(float sizeX, float sizeZ, float dirX, float dirZ)
        {
            if (!Finite(sizeX) || !Finite(sizeZ)) return float.NaN;
            float m = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
            if (m < 1e-4f) return float.NaN;
            float lx = -dirZ / m, lz = dirX / m;      // across the travel direction
            return 0.5f * (Math.Abs(lx) * Math.Abs(sizeX) + Math.Abs(lz) * Math.Abs(sizeZ));
        }

        /// <summary>Lateral entry tolerance: half width - 0.32 m within [0.16 (Vault) / 0.22 (Climb), 0.75]; the floor when unknown.</summary>
        internal static float LateralTolerance(bool climb, float halfWidth)
        {
            float floor = climb ? ClimbMinLateral : VaultMinLateral;
            if (!Finite(halfWidth)) return floor;
            float t = halfWidth - ObstacleMargin;
            return t < floor ? floor : t > MaxLateral ? MaxLateral : t;
        }

        /// <summary>One frame of the body at the entry, relative to the raw start and the travel direction.</summary>
        internal struct Entry
        {
            public float Distance;      // planar, to the raw start
            public float Forward;       // along the travel direction (negative: before the raw start)
            public float Lateral;       // across it (absolute)
            public float Heading;       // degrees between the body's forward and the travel direction
            public float Rise;          // body height above the raw start
            public float ForwardGain;   // forward gained since the run-in began
            public bool Grounded, Transition, RunState, Sprinting;
        }

        /// <summary>Null when the entry is acquired this frame; else the first rule it fails (logged as "entryBlock").</summary>
        internal static string Block(bool climb, in Entry e, float lateralTolerance)
        {
            if (!e.Grounded) return "airborne";
            if (e.Transition) return "transition";
            if (!(e.Distance <= TriggerDistance)) return "distance";
            if (e.Forward > MaxOvershoot) return "overshot";
            if (e.Forward < TriggerFrontier) return "early";
            if (!(e.Lateral <= lateralTolerance)) return "lateral";
            if (!(e.Heading <= MaxHeading(climb))) return "heading";
            if (climb)
            {
                if (e.Sprinting) return "sprint";
                if (Math.Abs(e.Rise) > ClimbMaxRise) return "rise";
                if (e.ForwardGain < ForwardEvidence && e.Distance > ClimbStandMetres) return "noForwardMotion";
            }
            else
            {
                if (!e.RunState) return "gait";
                if (e.ForwardGain < ForwardEvidence) return "noForwardMotion";
            }
            return null;
        }

        /// <summary>The body went past the raw start without acquiring the entry: walk back and try again (a correction).</summary>
        internal static bool Overshot(float forward) => forward > MaxOvershoot;

        /// <summary>Walk back to the run-in point first: past or too close to the raw start, or well off the line.</summary>
        /// <summary>
        /// RC172b3: the run-in point of a Vault / Climb (LeadInMetres before the raw start, along raw start -> raw end, else
        /// staging -> settle), or false when the staging point already lies that far back (it is the run-in point itself).
        /// </summary>
        internal static bool RunInPoint(V3 rawStart, V3 rawEnd, V3 staging, V3 settle, out V3 point)
        {
            point = staging;
            float dx = rawEnd.X - rawStart.X, dz = rawEnd.Z - rawStart.Z;
            if (dx * dx + dz * dz < 0.09f) { dx = settle.X - staging.X; dz = settle.Z - staging.Z; }
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1e-3f) return false;
            dx /= len; dz /= len;
            float stagingForward = (staging.X - rawStart.X) * dx + (staging.Z - rawStart.Z) * dz;
            // RC173j: only a staging point so far back that an approach arrival within its 0.45 m radius still needs no lead-in
            // (raid 20261119-214635, Chris Climb #1000011: staging 0.96 m back, arrived 0.5 m back, walked back and turned round)
            if (stagingForward <= -RunInNoWalkBackMetres) return false;
            point = new V3(rawStart.X - dx * LeadInMetres, staging.Y, rawStart.Z - dz * LeadInMetres);
            return true;
        }

        internal static bool NeedsLeadIn(float forward, float lateral) => forward > -0.6f || Math.Abs(lateral) > LeadInLateral;

        /// <summary>RC173j: a staging point at least this far before the raw start is its own run-in point (0.6 m + the 0.45 m approach arrival).</summary>
        internal const float RunInNoWalkBackMetres = 0.6f + AgentStateMachine.ApproachArriveMetres;

        // ---------------- RC172a2: a confined start (raid 20261117-104951, the box chain's second Climb) ----------------
        // The chained Climb from the top of the first box walked back 1.2 m for its run-in, fell off the box (airborne 21,
        // runInStalled) and tried the second box from the ground. It stood 0.23 m before the raw start, 54 degrees off:
        // a Climb within 0.30 m may stand (legacy), so it only had to turn. The lead-in now ends where the surface behind
        // the raw start ends; a Climb without room for a short lead-in stands, turns in place and climbs.

        internal const float RoomStepMetres = 0.15f, RoomSurfaceDy = 0.3f, RoomMargin = 0.15f, ShortLeadInMinMetres = 0.6f;
        internal const float StandPointMetres = 0.1f, StandForwardMin = -0.35f, TurnInPlaceMaxSeconds = 2.5f;

        /// <summary>
        /// The lead-in length for the room behind the raw start on its own surface (NaN: not measured): the full 1.2 m
        /// with room for it; a Climb with less gets room - 0.15 m (at least 0.6 m), or 0 - a standing start - below that.
        /// RC230 (raid 20261206-215858): a Vault taken from a narrow top (room 0.9 m) walked back its full 1.2 m, stepped
        /// off the top's side (airborne, runInStalled) and was teleported. A Vault with less room now gets room - 0.15 m too,
        /// at least <see cref="VaultLeadInMinMetres"/> - never a standing start (it still runs in); with room it keeps 1.2 m
        /// (was: a Vault kept 1.2 m whatever the room).
        /// </summary>
        internal const float VaultLeadInMinMetres = 0.3f;

        internal static float LeadInFor(bool climb, float roomBehind)
        {
            if (!Finite(roomBehind) || roomBehind >= LeadInMetres + RoomMargin) return LeadInMetres;
            float shortLeadIn = roomBehind - RoomMargin;
            if (!climb) return Math.Max(VaultLeadInMinMetres, shortLeadIn);   // RC230: a Vault runs in from what room there is
            return shortLeadIn >= ShortLeadInMinMetres ? shortLeadIn : 0f;
        }

        internal static bool StandingStart(float leadInMetres) => !(leadInMetres > 0f);

        /// <summary>RC172a2: NeedsLeadIn for a given lead-in; a standing start walks only to its stand point (just before the raw start).</summary>
        internal static bool NeedsLeadIn(float forward, float lateral, float leadInMetres)
        {
            if (StandingStart(leadInMetres)) return !(forward >= StandForwardMin && forward <= MaxOvershoot && Math.Abs(lateral) <= ClimbMinLateral);
            if (leadInMetres >= LeadInMetres) return NeedsLeadIn(forward, lateral);
            return forward > -Math.Min(0.6f, leadInMetres - 0.3f) || Math.Abs(lateral) > LeadInLateral;
        }

        /// <summary>RC172a2: a standing Climb at its stand point turns in place (no input) until the heading is within the Climb's 12 degrees.</summary>
        internal static bool TurnInPlace(bool climb, float leadInMetres, float headingDegrees)
            => climb && StandingStart(leadInMetres) && !(headingDegrees <= ClimbMaxHeading);

        /// <summary>RC172a2: how far back the surface goes, from ground heights sampled every 0.15 m behind the raw start (NaN: no ground).</summary>
        internal static float RoomBehind(float rawStartY, float[] groundY, int count)
        {
            float room = 0f;
            for (int i = 0; i < count; i++)
            {
                if (!Finite(groundY[i]) || Math.Abs(groundY[i] - rawStartY) > RoomSurfaceDy) break;
                room = (i + 1) * RoomStepMetres;
            }
            return room;
        }

        internal static float RunInSpeed(float headingDegrees) => headingDegrees <= AlignedDegrees ? AlignedSpeed : UnalignedSpeed;

        /// <summary>Time allowed to acquire the entry: 4 s plus the walk back to the run-in point at 1 m/s.</summary>
        internal static float EntryBudget(float leadInMetres) => EntryTimeoutSeconds + (Finite(leadInMetres) ? Math.Max(0f, leadInMetres) : 0f);

        /// <summary>After the injection: is the action still pending, started, or did EFT not take it?</summary>
        internal static string AfterInjection(float sinceInjection, bool actionState, bool bodyMovedForward, float sinceBodyProgress)
        {
            if (actionState) return "state";
            if (bodyMovedForward) return sinceBodyProgress > PendingNoProgressSeconds ? "vaultNoState" : null;
            return sinceInjection > StateWaitSeconds ? "vaultNoState" : null;
        }

        /// <summary>Where the body stands once the action ended and it landed: null (go on to settle) or the failure.</summary>
        internal static string Landed(float forwardOfRawStart, float bodyY, float settleY)
        {
            if (forwardOfRawStart < BackOnEntryMetres) return "vaultBackOnEntrySide";
            if (bodyY < settleY - DropPolicy.BelowSettleMetres) return "landingInvalid";
            return null;
        }

        internal static bool Settled(float planarToSettle, float dy) => planarToSettle <= SettleMetres && Math.Abs(dy) <= SettleMaxRise;

        // RC172c3 (raid 20261118-100447, car roof Climb #3): after ClimbUp the second follower stood on the cab roof 0.34 m
        // from the settle point, Idle, for 3 s while EFT reported it not grounded; the landing waited for "grounded" until its
        // 3 s window ran out, with no input - the stop the user saw before the sprint up the roof.
        internal const float RestMetres = 1.0f, RestDy = 0.5f;

        /// <summary>
        /// RC172c3: the body rests for the landing rule: grounded, or (EFT says airborne on a roof / a slope) by the settle
        /// point - within <see cref="RestMetres"/> and <see cref="RestDy"/> of it. The caller still wants it slow for
        /// DropPolicy.LandingStableSeconds.
        /// </summary>
        internal static bool Rests(bool grounded, float planarToSettle, float dySettle)
            => grounded || (planarToSettle <= RestMetres && Math.Abs(dySettle) <= RestDy);

        // RC170c: a Climb over a wall or rail ends on top of it; the settle point is on the far side, below.
        internal const float DismountAfterSeconds = 0.4f, DismountRiseMetres = 0.25f, DismountMaxVerticalSpeed = 1.0f;

        /// <summary>
        /// RC170c: the action ended with the body up on the obstacle (above the settle point, past the raw start, not
        /// falling) and no stable landing yet: walk on toward the settle point and step down (the "drop" half of the
        /// learned Climb). Raid 20261113-214038: 13 of 13 Climb landingInvalid stood 0.4 - 1.4 m above the settle
        /// point, 1.7 - 1.9 m short of it, for the whole 3 s landing window, then the arbiter teleported them to the exit.
        /// </summary>
        internal static bool Dismount(float sinceActionEnd, float verticalSpeed, float forwardOfRawStart, float riseAboveSettle, float planarToSettle)
            => sinceActionEnd >= DismountAfterSeconds && Math.Abs(verticalSpeed) <= DismountMaxVerticalSpeed && forwardOfRawStart >= BackOnEntryMetres &&
               riseAboveSettle >= DismountRiseMetres && planarToSettle > SettleMetres;

        /// <summary>
        /// RC170f: the 3 s landing window ran out without 0.3 s of grounded, slow body. On rubble (raid 20261115-135430,
        /// #31 Climb onto heap_plit_frag_3: twice "landingInvalid" with the body 0.52 m from the settle point, 0.5 m
        /// below it) the grounded flag or the vertical speed flickers and the stable landing is never seen, while the
        /// body stands where a stable landing would have been accepted. Past the raw start, not below the settle
        /// window and not falling: go on to settle (Settled / walk to the settle point) instead of failing.
        /// </summary>
        internal static bool LandingTimeoutSettles(float forwardOfRawStart, float bodyY, float settleY, float verticalSpeed)
            => forwardOfRawStart >= BackOnEntryMetres && bodyY >= settleY - DropPolicy.BelowSettleMetres && Math.Abs(verticalSpeed) <= DismountMaxVerticalSpeed;

        // ---------------- RC173j: the landing at the settle point, the grounded landing window ----------------
        // Raid 20261119-214635, Climb #1000050 (the box, then the drop down): ClimbUp ended with the body 0.23 m from the settle
        // point; the landing waited for EFT's grounded flag and Velocity.y (flickering, up to 0.96 / 1.25 m/s) to hold still
        // for 0.3 s: 45 / 54 frames, Chris and Ghost stood 0.75 - 0.85 s on the box before the next step. Every Vault landing
        // also stood the full 0.3 s (20 frames, grounded throughout, 0.16 m/s at most).

        internal const float GroundedLandingStableSeconds = 0.10f;

        /// <summary>
        /// RC173j: the action ended with the body already at the settle point - past the raw start, within the settle radius,
        /// within RestDy of its height, not falling (measured, at most 1 m/s): the crossing is done; the Exit state's own
        /// steadiness rule takes it from there.
        /// </summary>
        internal static bool LandsAtSettle(float forwardOfRawStart, float planarToSettle, float dySettle, float measuredVerticalSpeed)
            => forwardOfRawStart >= BackOnEntryMetres && planarToSettle <= SettleMetres && Math.Abs(dySettle) <= RestDy &&
               Finite(measuredVerticalSpeed) && Math.Abs(measuredVerticalSpeed) <= DismountMaxVerticalSpeed;

        /// <summary>RC173j: how long a landing must hold: 0.1 s on EFT's grounded flag, the old 0.3 s for a body only resting by the settle point.</summary>
        internal static float LandingStableFor(bool grounded) => grounded ? GroundedLandingStableSeconds : DropPolicy.LandingStableSeconds;

        /// <summary>The failures that are no attempt (nothing was injected): the arbiter's entry steps.</summary>
        internal static bool IsNoAttempt(string reason) => reason == "vaultEntryNotAcquired" || reason == "vaultParametersInvalid" || reason == "vaultBodyBusy";
    }
}
