#nullable disable
using System;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>What the Walk executor does about a door in its corridor this tick.</summary>
    internal enum DoorAction { None, WalkOn, Open, Wait, FailLocked, FailTimeout }

    /// <summary>
    /// RC169c pure door rule for Walk links (offline-tested). Raid 20261113-110528, #161: a closed door stood in
    /// the corridor; the executor walked into it until no progress, and only the next bots (after the native
    /// BotMover had opened it) crossed. Now: a shut door in the corridor ahead is opened the way EFT bots open
    /// doors (StartDoorInteraction, EInteractionType.Open) once the body is near it; the body stands still while
    /// the door swings; a locked or inoperable door, or one that does not open in time, fails the crossing (the
    /// arbiter routes around). Door state values are EFT's EDoorState: Locked 1, Shut 2, Open 4, Interacting 8,
    /// Breaching 16.
    /// </summary>
    internal static class DoorPolicy
    {
        internal const byte Locked = 1, Shut = 2, Open = 4, Interacting = 8, Breaching = 16;
        internal const float AheadMetres = 2.5f;           // doors further ahead are ignored until the body gets there
        internal const float BehindMetres = 0.3f;
        internal const float LaneHalfWidth = 1.0f;
        internal const float OpenWithinMetres = 1.0f;      // planar distance to the door's interaction point
        internal const float RequestAgainSeconds = 1.5f;   // the open request did not start the interaction: ask again
        internal const float MaxWaitSeconds = 4.0f;        // from the first stop at the door to an open door
        internal const float MaxHoldSeconds = 5.0f;        // added to the Execute budget at most

        /// <summary>Is a door (its closed-leaf centre projected on the corridor) in the part of the corridor ahead?</summary>
        internal static bool InCorridorAhead(float doorAlong, float doorLateral, float bodyAlong, float corridorLength)
            => Math.Abs(doorLateral) <= LaneHalfWidth &&
               doorAlong >= bodyAlong - BehindMetres && doorAlong - bodyAlong <= AheadMetres &&
               doorAlong <= corridorLength + BehindMetres && doorAlong >= -BehindMetres;

        /// <summary>The door rule for one tick.</summary>
        /// <param name="state">EDoorState of the door</param>
        /// <param name="operatable">Door.Operatable</param>
        /// <param name="distanceToInteraction">planar body to the door's interaction point</param>
        /// <param name="waited">seconds since the body first stopped for this door (0 before)</param>
        /// <param name="sinceRequest">seconds since the last open request (+inf: none yet)</param>
        internal static DoorAction Decide(byte state, bool operatable, float distanceToInteraction, float waited, float sinceRequest)
        {
            if ((state & Open) != 0) return DoorAction.WalkOn;
            if (waited > MaxWaitSeconds) return DoorAction.FailTimeout;
            if ((state & (Interacting | Breaching)) != 0) return DoorAction.Wait;
            if ((state & Locked) != 0 || !operatable) return DoorAction.FailLocked;
            if ((state & Shut) != 0)
            {
                if (!(distanceToInteraction <= OpenWithinMetres) && !(waited > 0f)) return DoorAction.WalkOn;  // walk up to it first
                return sinceRequest >= RequestAgainSeconds ? DoorAction.Open : DoorAction.Wait;
            }
            return DoorAction.WalkOn;
        }

        /// <summary>Is the action one that stops the body (a zero input with StopIntent.DoorInteraction)?</summary>
        internal static bool Holds(DoorAction a) => a == DoorAction.Open || a == DoorAction.Wait;
    }
}
