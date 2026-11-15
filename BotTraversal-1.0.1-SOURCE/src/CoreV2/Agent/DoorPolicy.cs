#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>What the Walk executor does about a door in its corridor this tick.</summary>
    internal enum DoorAction { None, WalkOn, Approach, Open, Wait, FailLocked, FailTimeout }

    /// <summary>
    /// RC169c pure door rule for Walk links (offline-tested). Raid 20261113-110528, #161: a closed door stood in
    /// the corridor; the executor walked into it until no progress, and only the next bots (after the native
    /// BotMover had opened it) crossed. A shut door in the corridor ahead is opened the way EFT bots open doors
    /// (StartDoorInteraction, EInteractionType.Open); a locked or inoperable door fails the crossing (the arbiter
    /// routes around). Door state values are EFT's EDoorState: Locked 1, Shut 2, Open 4, Interacting 8,
    /// Breaching 16.
    ///
    /// RC169d (raid 20261113-124940, #161): the open request at 0.99 m left the door "Interacting" for 4 s and
    /// the crossing timed out, though the door opened soon after the body was taken away. EFT bots
    /// (BotDoorOpener) first walk to the door's interaction point (within 0.3 m, or until they stop getting
    /// closer for 1 s) and only then start the interaction, and they leave the body to the interaction while it
    /// runs. Now the same: Approach, then Open, then Wait without writing to the body; a door that has swung
    /// 60 % of the way open is walked through even while EFT still reports "Interacting".
    /// </summary>
    internal static class DoorPolicy
    {
        internal const byte Locked = 1, Shut = 2, Open = 4, Interacting = 8, Breaching = 16;
        internal const float AheadMetres = 2.5f;           // doors further ahead are ignored until the body gets there
        internal const float BehindMetres = 0.3f;
        internal const float LaneHalfWidth = 1.0f;
        internal const float ApproachWithinMetres = 2.0f;  // planar distance to the interaction point: start walking to it
        internal const float InteractWithinMetres = 0.3f;  // EFT bots: sqr distance <= 0.09
        internal const float ApproachStallSeconds = 1.0f;  // EFT bots: no closer for 1 s -> interact from where you are
        internal const float ApproachImproveMetres = 0.05f;
        internal const float RequestAgainSeconds = 2.0f;   // the request did not start the interaction (door still Shut)
        internal const float PassableSwing = 0.6f;         // fraction of the way from shut to open
        internal const float MaxWaitSeconds = 6.0f;        // from the first approach / stop for the door to a passable door
        internal const float MaxHoldSeconds = 7.0f;        // added to the Execute budget at most

        /// <summary>Is a door (its closed-leaf centre projected on the corridor) in the part of the corridor ahead?</summary>
        internal static bool InCorridorAhead(float doorAlong, float doorLateral, float bodyAlong, float corridorLength)
            => Math.Abs(doorLateral) <= LaneHalfWidth &&
               doorAlong >= bodyAlong - BehindMetres && doorAlong - bodyAlong <= AheadMetres &&
               doorAlong <= corridorLength + BehindMetres && doorAlong >= -BehindMetres;

        /// <summary>Signed smallest difference between two angles in degrees (Mathf.DeltaAngle).</summary>
        internal static float DeltaAngle(float current, float target)
        {
            float d = (target - current) % 360f;
            if (d > 180f) d -= 360f;
            if (d < -180f) d += 360f;
            return d;
        }

        /// <summary>How far the leaf has swung from shut toward open: 0 shut, 1 open (clamped).</summary>
        internal static float SwingFraction(float currentAngle, float shutAngle, float openAngle)
        {
            if (float.IsNaN(currentAngle) || float.IsNaN(shutAngle) || float.IsNaN(openAngle)) return 0f;
            float full = Math.Abs(DeltaAngle(shutAngle, openAngle));
            if (full < 1f) return 0f;
            float swung = Math.Abs(DeltaAngle(shutAngle, currentAngle));
            return Math.Min(1f, swung / full);
        }

        /// <summary>The door rule for one tick.</summary>
        /// <param name="state">EDoorState of the door</param>
        /// <param name="operatable">Door.Operatable</param>
        /// <param name="distanceToInteraction">planar body to the door's interaction point</param>
        /// <param name="waited">seconds since the body first engaged this door (approach or stop; 0 before)</param>
        /// <param name="sinceRequest">seconds since this agent's last open request (+inf: none yet)</param>
        /// <param name="swing">SwingFraction of the leaf</param>
        /// <param name="noCloserFor">seconds since the distance to the interaction point last shrank</param>
        internal static DoorAction Decide(byte state, bool operatable, float distanceToInteraction, float waited, float sinceRequest, float swing, float noCloserFor)
        {
            if ((state & Open) != 0) return DoorAction.WalkOn;
            bool swinging = (state & (Interacting | Breaching)) != 0;
            if (swinging && swing >= PassableSwing) return DoorAction.WalkOn;
            if (waited > MaxWaitSeconds) return DoorAction.FailTimeout;
            if (swinging) return DoorAction.Wait;
            if ((state & Locked) != 0 || !operatable) return DoorAction.FailLocked;
            if ((state & Shut) != 0)
            {
                bool requested = !float.IsInfinity(sinceRequest);
                if (!requested && !(distanceToInteraction <= ApproachWithinMetres) && !(waited > 0f)) return DoorAction.WalkOn;  // walk up to it first
                if (requested && sinceRequest < RequestAgainSeconds) return DoorAction.Wait;
                if (distanceToInteraction > InteractWithinMetres && !(noCloserFor >= ApproachStallSeconds)) return DoorAction.Approach;
                return DoorAction.Open;
            }
            return DoorAction.WalkOn;
        }

        /// <summary>
        /// RC170d: which crossings look for doors. Walk (RC169c) and, new, Vault / Climb until EFT's action is injected:
        /// raid 20261114-100923, #122 vaulted through a small gate, the gate stood shut afterwards and the next vaults
        /// bounced off its leaf. Drop links never pass a door; once the vault is injected EFT owns the body.
        /// EdgeClass values: Walk 0, Drop 1, VaultClimb 2.
        /// </summary>
        internal static bool AppliesTo(int edgeClass, bool vaultInjected) => edgeClass == 0 || (edgeClass == 2 && !vaultInjected);

        // ---------------- RC170e ----------------

        internal const float KeepOpenStampSeconds = 1.0f;  // re-stamp LastOpenByBotTime (EFT keeps a bot-opened door open 15 s)
        internal const float LineLateralMetres = 0.9f;     // a door link's closed-leaf middle this close to the travel line
        internal const float LineBehindMetres = 0.3f;
        internal const float LineVerticalMetres = 2.0f;
        internal const float ClosingSwingStep = 0.002f;    // the leaf swung back by more than this since the last tick
        internal const float FaceWithinDegrees = 35f;      // EFT bots look at the door (BotDoorOpener.LookPoint) before the interaction
        internal const float FaceMaxSeconds = 0.8f;

        /// <summary>RC170e: a door link's closed-leaf middle (relative to the run-in point) lies on the travel line.</summary>
        internal static bool OnTravelLine(float along, float lateral, float dy, float reach)
            => along >= -LineBehindMetres && along <= reach && Math.Abs(lateral) <= LineLateralMetres && Math.Abs(dy) <= LineVerticalMetres;

        /// <summary>RC170e: a door found by its door link (not by the capsule) counts only while open or swinging.</summary>
        internal static bool LinkFallbackState(byte state) => (state & (Open | Interacting | Breaching)) != 0;

        /// <summary>RC170e: the leaf is swinging shut (an interaction is running and the swing went down since the last tick).</summary>
        internal static bool Closing(byte state, float swing, float previousSwing)
            => (state & (Interacting | Breaching)) != 0 && !float.IsNaN(previousSwing) && swing < previousSwing - ClosingSwingStep;

        /// <summary>
        /// RC170e: <see cref="Decide"/> with the leaf's motion. Raid 20261114-112235, #122: a gate open at the takeover
        /// was being swung shut (EFT's BotDoorOpener, the vaulting bot's own brain) while the vault ran into it; at 0.66
        /// of its swing the old rule even called it passable. A closing leaf is waited for (then opened again once shut).
        /// </summary>
        internal static DoorAction DecideMoving(byte state, bool operatable, float distanceToInteraction, float waited, float sinceRequest, float swing, float noCloserFor, bool closing)
        {
            if (closing && !(waited > MaxWaitSeconds)) return DoorAction.Wait;
            return Decide(state, operatable, distanceToInteraction, waited, sinceRequest, swing, noCloserFor);
        }

        /// <summary>RC170e: the body faces the door well enough to start the interaction (or has tried long enough).</summary>
        internal static bool FacingReady(float errorDegrees, float facingSeconds) => errorDegrees <= FaceWithinDegrees || facingSeconds >= FaceMaxSeconds;

        /// <summary>RC170e: stamp the door as opened by a bot: it is open, or this agent asked for it to open.</summary>
        internal static bool KeepsOpen(byte state, bool requestedByThisAgent) => (state & Open) != 0 || requestedByThisAgent;

        /// <summary>Does the action hold the executor (its no-progress clock, its steering)?</summary>
        internal static bool Holds(DoorAction a) => a == DoorAction.Approach || a == DoorAction.Open || a == DoorAction.Wait;

        /// <summary>Must the body be left alone (no input, no steering)? While EFT's own interaction this agent
        /// started is running: the interaction moves and turns the body itself.</summary>
        internal static bool HandsOff(DoorAction a, bool requestedByThisAgent) => requestedByThisAgent && (a == DoorAction.Wait || a == DoorAction.Open);

        // RC170h: raid 20261115-192106, "the Scav opens the door without the animation" (gate of #154, 2 opens). The
        // agent started the interaction in the tick it stopped the body (the second open in state Run), and BotMover
        // kept its path and wrote movement during the interaction (MovePlayer writes unless Pause). EFT's player
        // interaction (MovementContext.StartInteraction -> PlayerAnimatorSetInteraction) starts the animation; a
        // moving body cancels it. Now: the body stands still first, and BotMover is paused while the interaction runs.
        internal const float StillSpeed = 0.3f;          // planar m/s: standing
        internal const float StillMaxSeconds = 0.6f;     // waited at most this long for the body to stand
        internal const float MoverPauseSeconds = 0.5f;   // BotMover.MovementPause, renewed every tick of the interaction

        /// <summary>RC170h: may the interaction start? The body stands (Idle, or slower than <see cref="StillSpeed"/>), or it was waited for long enough.</summary>
        internal static bool StillForInteraction(bool idleState, float planarSpeed, float stillWaitedSeconds)
            => idleState || planarSpeed <= StillSpeed || stillWaitedSeconds >= StillMaxSeconds;

        /// <summary>RC170h: BotMover stays paused from the request until the door is passable (walked on).</summary>
        internal static bool PausesMover(bool requestedByThisAgent, bool walkedOn) => requestedByThisAgent && !walkedOn;

        // RC170i: raid 20261115-204700 (#154, gate shut, 3 opens): every interaction went Idle > Approach >
        // DoorInteraction with no input and the gate opened, yet no hands. EFT plays the hands in DoorInteractState's
        // first sub-state LayHand (StartInteractionAnimation -> MovementContext.SetInteractInHands), and that call does
        // nothing while Physical.Sprinting is on or while the weapon animator is not idling (FirearmsAnimator.IsIdling);
        // LayHand then opens the door by its 1.6 s fallback without any hand. Player.EnableSprint(true) also force-stops
        // running animated interactions. EFT's BotDoorOpener pauses sprint (SprintPause 4 s) before every interaction.
        internal const float HandsReadyMaxSeconds = 1.0f;   // waited at most this long for sprint off and an idling weapon
        internal const float RearmAfterSeconds = 0.2f;      // in LayHand this long with no hand progress: start the hands again
        internal const float HandProgressStarted = 0.01f;   // FLOAT_LEFTHANDPROGRESS above this: the hand moves

        /// <summary>RC170i: may the request go out? EFT's hand gate holds (no sprint, weapon idling), or it was waited for long enough.</summary>
        internal static bool HandsReady(bool sprintEnabled, bool weaponIdle, float waitedSeconds)
            => (!sprintEnabled && weaponIdle) || waitedSeconds >= HandsReadyMaxSeconds;

        /// <summary>RC170i: start LayHand's hand animation again (once): EFT's gate holds now, but the hand never moved. Not on the
        /// simplified skeleton (there SetInteractInHands drives the body animator and the hand progress stays 0).</summary>
        internal static bool RearmsHands(bool inLayHand, float handProgress, float layHandSeconds, bool alreadyRearmed, bool sprintEnabled, bool weaponIdle, bool simplifiedSkeleton)
            => inLayHand && !alreadyRearmed && !simplifiedSkeleton && handProgress <= HandProgressStarted && layHandSeconds >= RearmAfterSeconds && !sprintEnabled && weaponIdle;

        // RC170j: raid 20261115-214741 (#154, 3 opens): sprint was off throughout, but the weapon animator never idled
        // (FirearmsAnimator.IsIdling false at the request, after 1 s of waiting, and in LayHand), so SetInteractInHands
        // returned before the hands; the gate leaf moved at 2.45 s by LayHand's fallback. EFT's BotDoorOpener (and PIT's
        // open-door command, which calls BotDoorOpener.Interact) reach the same StartDoorInteraction and the same gate.
        // When only the weapon gate fails, the steps SetInteractInHands takes after its checks are taken directly, once:
        // CancelInventoryAnimation, RemoveLeftHandItem(2.5), AnimatedInteractions.SetInteraction(id), OnAnimatedInteraction(id),
        // SetIKInteraction(grip) (StartInteractionAnimation's own IK step).

        /// <summary>RC170j: take EFT's hand steps without its weapon-idle check (once): in LayHand, no hand progress, sprint off, weapon not idling.</summary>
        internal static bool ForcesHands(bool inLayHand, float handProgress, float layHandSeconds, bool alreadyRearmed, bool sprintEnabled, bool weaponIdle, bool simplifiedSkeleton)
            => inLayHand && !alreadyRearmed && !simplifiedSkeleton && handProgress <= HandProgressStarted && layHandSeconds >= RearmAfterSeconds && !sprintEnabled && !weaponIdle;
    }
}
