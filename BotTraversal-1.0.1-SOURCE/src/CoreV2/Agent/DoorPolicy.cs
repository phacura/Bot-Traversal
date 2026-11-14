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

        /// <summary>Does the action hold the executor (its no-progress clock, its steering)?</summary>
        internal static bool Holds(DoorAction a) => a == DoorAction.Approach || a == DoorAction.Open || a == DoorAction.Wait;

        /// <summary>Must the body be left alone (no input, no steering)? While EFT's own interaction this agent
        /// started is running: the interaction moves and turns the body itself.</summary>
        internal static bool HandsOff(DoorAction a, bool requestedByThisAgent) => requestedByThisAgent && (a == DoorAction.Wait || a == DoorAction.Open);
    }
}
