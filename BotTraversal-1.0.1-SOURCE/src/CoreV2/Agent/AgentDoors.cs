#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using UnityEngine;
using BotTraversal.CoreV2.Knowledge;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC169c: doors in a Walk corridor (<see cref="DoorPolicy"/>). The door is found among the bot's own door links
    /// (BotOwner.NearDoorData, the doors EFT bots open on their paths) or as the collider the executor's sweep hit;
    /// it is opened with the same call EFT bots use (StartDoorInteraction, Open).
    /// RC169d: like EFT bots (BotDoorOpener) the body first walks to the door's interaction point, stops once, starts
    /// the interaction and is then left alone (no input, no steering) while EFT's interaction runs; the door is
    /// walked through once it has swung far enough. The executor's no-progress clock is held meanwhile.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private Door door;
        private NavMeshDoorLink doorLink;
        private float doorStoppedAt = -1f, doorRequestedAt = float.NegativeInfinity, nextDoorScanAt, doorHoldSeconds, doorLastTick = -1f, doorStopAt;
        private float doorBestDistance = float.PositiveInfinity, doorCloserAt;
        private bool doorLogged, doorApproachLogged;
        private DoorAction doorAction;
        private Vector3 doorInteraction;

        private void ResetDoor()
        {
            door = null; doorLink = null; doorStoppedAt = -1f; doorRequestedAt = float.NegativeInfinity;
            nextDoorScanAt = 0f; doorHoldSeconds = 0f; doorLastTick = -1f; doorStopAt = 0f; doorLogged = false;
            doorBestDistance = float.PositiveInfinity; doorCloserAt = 0f; doorApproachLogged = false;
            doorAction = DoorAction.None; doorInteraction = Vector3.zero;
        }

        private bool DoorRequested => !float.IsNegativeInfinity(doorRequestedAt);

        /// <summary>The door rule for this Execute tick (Walk only). A failure reason ends the crossing.</summary>
        private DoorAction TickDoor(Player player, float now, out string failure)
        {
            failure = null;
            doorAction = DoorAction.None;
            if (player == null || !DoorPolicy.AppliesTo((int)edgeClass, vault.Injected)) return DoorAction.None;   // RC170d: Vault / Climb before the injection
            Vector3 body = player.Position;
            if (now >= nextDoorScanAt)
            {
                nextDoorScanAt = now + 0.2f;
                FindDoorAhead(body, player);
            }
            if (door == null) { doorLastTick = now; return DoorAction.None; }
            byte state;
            bool operatable;
            float swing;
            try
            {
                state = (byte)door.DoorState;
                operatable = door.Operatable;
                doorInteraction = door.GetInteractionPosition(body);
                swing = DoorPolicy.SwingFraction(door.CurrentAngle, door.GetAngle(EDoorState.Shut), door.GetAngle(EDoorState.Open));
            }
            catch { door = null; return DoorAction.None; }
            float distance = Planar(body, doorInteraction);
            if (distance < doorBestDistance - DoorPolicy.ApproachImproveMetres || float.IsPositiveInfinity(doorBestDistance)) { doorBestDistance = distance; doorCloserAt = now; }
            float waited = doorStoppedAt >= 0f ? now - doorStoppedAt : 0f;
            float sinceRequest = DoorRequested ? now - doorRequestedAt : float.PositiveInfinity;
            DoorAction a = DoorPolicy.Decide(state, operatable, distance, waited, sinceRequest, swing, now - doorCloserAt);
            if (DoorPolicy.Holds(a))
            {
                if (doorStoppedAt < 0f) doorStoppedAt = now;
                if (doorLastTick >= 0f) doorHoldSeconds += Math.Max(0f, now - doorLastTick);
            }
            doorLastTick = now;
            switch (a)
            {
                case DoorAction.Approach:
                    if (!doorApproachLogged) { doorApproachLogged = true; LogDoor("approach", state, distance, waited, swing); }
                    break;
                case DoorAction.Open:
                    StopAtDoor(now, true);   // stand still, then let EFT's interaction take the body
                    doorRequestedAt = now;
                    try
                    {
                        player.CurrentManagedState.StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null);
                        if (doorLink != null) { doorLink.LastOpenByBotTime = now; doorLink.LastInteractByBotTime = now; }
                        AgentHost.DoorOpens++;
                    }
                    catch (Exception e) { failure = "doorInteractFailed"; LogDoor("interactFailed:" + e.GetType().Name, state, distance, waited, swing); return DoorAction.FailLocked; }
                    LogDoor("open", state, distance, waited, swing);
                    break;
                case DoorAction.WalkOn:
                    if (doorStoppedAt >= 0f && !doorLogged)
                    {
                        doorLogged = true;
                        LogDoor("opened", state, distance, waited, swing);
                    }
                    break;
                case DoorAction.FailLocked:
                    failure = "doorLocked";
                    AgentHost.DoorLocked++;
                    LogDoor("locked", state, distance, waited, swing);
                    break;
                case DoorAction.FailTimeout:
                    failure = "doorTimeout";
                    AgentHost.DoorTimeouts++;
                    LogDoor("timeout", state, distance, waited, swing);
                    break;
            }
            doorAction = a;
            return a;
        }

        /// <summary>
        /// The body at a door this tick: walk to the interaction point (Approach); nothing at all while EFT's
        /// interaction this agent started runs; otherwise stand still (someone else is opening the door).
        /// </summary>
        private void DriveAtDoor(float now)
        {
            if (DoorPolicy.HandsOff(doorAction, DoorRequested)) return;
            if (doorAction == DoorAction.Approach)
            {
                Vector3 to = doorInteraction - Bot.Position;
                to.y = 0f;
                if (to.sqrMagnitude > 1e-4f && MotionDriver.Move(lease, to, 0.7f)) { MotionDriver.Face(lease, to); return; }
            }
            StopAtDoor(now, false);
        }

        /// <summary>The body stands still at the door (the second allowed zero input), re-sent every 0.5 s.</summary>
        private void StopAtDoor(float now, bool force)
        {
            if (!force && now < doorStopAt) return;
            doorStopAt = now + 0.5f;
            MotionDriver.Stop(lease, StopIntent.DoorInteraction);
        }

        private void FindDoorAhead(Vector3 body, Player player)
        {
            if (edgeClass == EdgeClass.VaultClimb)
            {
                // RC170d: the door a sweep along the travel line hits; the door links are not needed (the line is the corridor)
                Door onLine = vault.FindDoorOnLine(player);
                if (onLine == null && door != null && DoorRequested && !doorLogged) return;   // the door being opened stays the door
                if (!ReferenceEquals(onLine, door))
                {
                    doorStoppedAt = -1f; doorRequestedAt = float.NegativeInfinity; doorLogged = false;
                    doorBestDistance = float.PositiveInfinity; doorCloserAt = 0f; doorApproachLogged = false;
                }
                door = onLine; doorLink = null;
                return;
            }
            Door best = null; NavMeshDoorLink bestLink = null;
            float bestAlong = float.PositiveInfinity;
            WalkPolicy.Project(body.x, body.z, staging.x, staging.z, settle.x, settle.z, out float bodyAlong, out _, out float length);
            List<NavMeshDoorLink> links = null;
            try { links = Bot.NearDoorData?.CurrentDoorLinks(); } catch { }
            if (links != null)
                foreach (NavMeshDoorLink l in links)
                {
                    Door d;
                    Vector3 mid;
                    try { if (l == null || (d = l.Door) == null) continue; mid = l.MidClose; } catch { continue; }
                    if (Mathf.Abs(mid.y - Mathf.Lerp(staging.y, settle.y, 0.5f)) > 2.5f) continue;
                    WalkPolicy.Project(mid.x, mid.z, staging.x, staging.z, settle.x, settle.z, out float along, out float lateral, out _);
                    if (!DoorPolicy.InCorridorAhead(along, lateral, bodyAlong, length) || along >= bestAlong) continue;
                    best = d; bestLink = l; bestAlong = along;
                }
            // the collider the executor ran into
            Door hit = exec.HitDoor;
            if (hit != null)
            {
                try
                {
                    Vector3 c = hit.transform.position;
                    WalkPolicy.Project(c.x, c.z, staging.x, staging.z, settle.x, settle.z, out float along, out float lateral, out _);
                    if (DoorPolicy.InCorridorAhead(along, lateral, bodyAlong, length) && along < bestAlong) { best = hit; bestLink = null; bestAlong = along; }
                }
                catch { }
            }
            // RC169d: a door this agent is opening stays the door until it is passable (the body may stand beside it)
            if (best == null && door != null && DoorRequested && !doorLogged) return;
            if (!ReferenceEquals(best, door))
            {
                doorStoppedAt = -1f; doorRequestedAt = float.NegativeInfinity; doorLogged = false;
                doorBestDistance = float.PositiveInfinity; doorCloserAt = 0f; doorApproachLogged = false;
            }
            door = best; doorLink = bestLink;
        }

        private void LogDoor(string action, byte state, float distance, float waited, float swing)
        {
            Runtime.WriteDiagnosticsV2Event("v2.agent.door", Bot, new
            {
                edgeId = EdgeId, cls = edgeClass.ToString(), action, state = ((EDoorState)state).ToString(),   // RC170d: cls distance = Math.Round(distance, 2), waited = Math.Round(waited, 2),
                held = Math.Round(doorHoldSeconds, 2), swing = Math.Round(swing, 2), door = SafeDoorId(), fromLink = doorLink != null
            });
        }

        private string SafeDoorId()
        {
            try { return door?.Id; } catch { return null; }
        }
    }
}
