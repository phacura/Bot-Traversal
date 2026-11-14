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
        // RC170e: leaf motion, keep-open stamps, facing before the interaction, the player state the interaction reached
        private float doorPrevSwing = float.NaN, nextDoorStampAt, doorFaceStartedAt = -1f;
        private bool doorClosingLogged, doorSawInteract, doorFaceLogged;
        private string doorStateAtOpen;
        private DoorAction doorAction;
        private Vector3 doorInteraction;

        private void ResetDoor()
        {
            door = null; doorLink = null; doorStoppedAt = -1f; doorRequestedAt = float.NegativeInfinity;
            nextDoorScanAt = 0f; doorHoldSeconds = 0f; doorLastTick = -1f; doorStopAt = 0f; doorLogged = false;
            doorBestDistance = float.PositiveInfinity; doorCloserAt = 0f; doorApproachLogged = false;
            doorAction = DoorAction.None; doorInteraction = Vector3.zero;
            ResetDoorMotion();
        }

        /// <summary>RC170e: per-door motion and interaction memory (a new door starts it again).</summary>
        private void ResetDoorMotion()
        {
            doorPrevSwing = float.NaN; nextDoorStampAt = 0f; doorFaceStartedAt = -1f;
            doorClosingLogged = false; doorSawInteract = false; doorFaceLogged = false; doorStateAtOpen = null;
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
            // RC170e: a leaf swinging shut is waited for; a door this agent passes is stamped as opened by a bot (EFT's
            // BotDoorOpener then leaves it open for 15 s instead of closing it on the bot's way, the vaulting bot's own included)
            bool closing = DoorPolicy.Closing(state, swing, doorPrevSwing);
            doorPrevSwing = swing;
            if (DoorPolicy.KeepsOpen(state, DoorRequested) && now >= nextDoorStampAt)
            {
                nextDoorStampAt = now + DoorPolicy.KeepOpenStampSeconds;
                DoorLinkIndex.StampOpen(door, now);
            }
            if (DoorRequested && !doorLogged && !doorSawInteract)
            {
                try { EPlayerState ps = player.CurrentStateName; if (ps == EPlayerState.DoorInteraction || ps == EPlayerState.Open) doorSawInteract = true; } catch { }
            }
            DoorAction a = DoorPolicy.DecideMoving(state, operatable, distance, waited, sinceRequest, swing, now - doorCloserAt, closing);
            if (closing && a == DoorAction.Wait && !doorClosingLogged)
            {
                doorClosingLogged = true;
                AgentHost.DoorClosingWaits++;
                LogDoor("closing", state, distance, waited, swing);
            }
            // RC170e: like EFT bots, look at the door before the interaction starts (BotDoorOpener.LookPoint)
            if (a == DoorAction.Open)
            {
                Vector3 look = DoorLook(body);
                float error = FaceError(player, look);
                if (doorFaceStartedAt < 0f) doorFaceStartedAt = now;
                if (!DoorPolicy.FacingReady(error, now - doorFaceStartedAt))
                {
                    if (!doorFaceLogged) { doorFaceLogged = true; LogDoor("face:" + Math.Round(error, 0), state, distance, waited, swing); }
                    MotionDriver.Face(lease, look);
                    TurnFacing(look, true, now);
                    a = DoorAction.Wait;
                }
                else if (doorFaceLogged) { if (error > DoorPolicy.FaceWithinDegrees) AgentHost.DoorFaceTimeouts++; else AgentHost.DoorFaced++; }
            }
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
                    // RC170e: sprint off and paused like BotDoorOpener (SprintPause 4 s) so the interaction animation can run
                    MotionDriver.ReleaseSprint(lease);
                    try { Bot.Mover?.SprintPause(4f); } catch { }
                    StopAtDoor(now, true);   // stand still, then let EFT's interaction take the body
                    doorRequestedAt = now;
                    doorFaceStartedAt = -1f; doorFaceLogged = false; doorSawInteract = false;
                    try { doorStateAtOpen = player.CurrentStateName.ToString(); } catch { doorStateAtOpen = null; }
                    try
                    {
                        player.CurrentManagedState.StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null);
                        if (doorLink != null) { doorLink.LastOpenByBotTime = now; doorLink.LastInteractByBotTime = now; }
                        DoorLinkIndex.StampOpen(door, now); nextDoorStampAt = now + DoorPolicy.KeepOpenStampSeconds;   // RC170e: every link of the door
                        AgentHost.DoorOpens++;
                    }
                    catch (Exception e) { failure = "doorInteractFailed"; LogDoor("interactFailed:" + e.GetType().Name, state, distance, waited, swing); return DoorAction.FailLocked; }
                    LogDoor("open", state, distance, waited, swing);
                    break;
                case DoorAction.WalkOn:
                    if (doorStoppedAt >= 0f && !doorLogged)
                    {
                        doorLogged = true;
                        if (doorSawInteract) AgentHost.DoorInteractStates++;   // RC170e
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
                    ResetDoorMotion();   // RC170e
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
                ResetDoorMotion();   // RC170e
            }
            door = best; doorLink = bestLink;
        }

        private void LogDoor(string action, byte state, float distance, float waited, float swing)
        {
            Runtime.WriteDiagnosticsV2Event("v2.agent.door", Bot, new
            {
                edgeId = EdgeId, cls = edgeClass.ToString(), action, state = ((EDoorState)state).ToString(),   // RC170d: cls
                distance = Math.Round(distance, 2), waited = Math.Round(waited, 2),   // RC170e: RC170d had commented these out by mistake
                held = Math.Round(doorHoldSeconds, 2), swing = Math.Round(swing, 2), door = SafeDoorId(), fromLink = doorLink != null,
                stateAtOpen = doorStateAtOpen, interactState = DoorRequested ? (bool?)doorSawInteract : null, keptOpen = DoorLinkIndex.Stamps   // RC170e
            });
        }

        /// <summary>RC170e: where the body looks before the interaction: the door (EFT: BotDoorOpener.LookPoint), else along the link.</summary>
        private Vector3 DoorLook(Vector3 body)
        {
            Vector3 to = Vector3.zero;
            try { to = door.transform.position - body; } catch { }
            to.y = 0f;
            if (to.sqrMagnitude < 0.04f) { to = settle - staging; to.y = 0f; }
            return to;
        }

        private static float FaceError(Player player, Vector3 look)
        {
            Vector3 fwd = Vector3.zero;
            try { if (player?.MovementContext != null) fwd = player.MovementContext.PlayerRealForward; } catch { }
            fwd.y = 0f; look.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f || look.sqrMagnitude < 1e-6f) return 0f;
            return Vector3.Angle(fwd, look);
        }

        private string SafeDoorId()
        {
            try { return door?.Id; } catch { return null; }
        }
    }
}
