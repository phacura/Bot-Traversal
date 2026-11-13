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
    /// it is opened with the same call EFT bots use (StartDoorInteraction, Open). While the door swings the body
    /// stands still (StopIntent.DoorInteraction) and the executor's no-progress clock is held.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private Door door;
        private NavMeshDoorLink doorLink;
        private float doorStoppedAt = -1f, doorRequestedAt = float.NegativeInfinity, nextDoorScanAt, doorHoldSeconds, doorLastTick = -1f, doorStopAt;
        private bool doorLogged;

        private void ResetDoor()
        {
            door = null; doorLink = null; doorStoppedAt = -1f; doorRequestedAt = float.NegativeInfinity;
            nextDoorScanAt = 0f; doorHoldSeconds = 0f; doorLastTick = -1f; doorStopAt = 0f; doorLogged = false;
        }

        /// <summary>The door rule for this Execute tick (Walk only). A failure reason ends the crossing.</summary>
        private DoorAction TickDoor(Player player, float now, out string failure)
        {
            failure = null;
            if (edgeClass != EdgeClass.Walk || player == null) return DoorAction.None;
            Vector3 body = player.Position;
            if (now >= nextDoorScanAt)
            {
                nextDoorScanAt = now + 0.2f;
                FindDoorAhead(body);
            }
            if (door == null) { doorLastTick = now; return DoorAction.None; }
            byte state;
            bool operatable;
            Vector3 interaction;
            try
            {
                state = (byte)door.DoorState;
                operatable = door.Operatable;
                interaction = door.GetInteractionPosition(body);
            }
            catch { door = null; return DoorAction.None; }
            float distance = Planar(body, interaction);
            float waited = doorStoppedAt >= 0f ? now - doorStoppedAt : 0f;
            DoorAction a = DoorPolicy.Decide(state, operatable, distance, waited, now - doorRequestedAt);
            if (DoorPolicy.Holds(a))
            {
                if (doorStoppedAt < 0f) doorStoppedAt = now;
                if (doorLastTick >= 0f) doorHoldSeconds += Math.Max(0f, now - doorLastTick);
            }
            doorLastTick = now;
            switch (a)
            {
                case DoorAction.Open:
                    doorRequestedAt = now;
                    try
                    {
                        player.CurrentManagedState.StartDoorInteraction(door, new InteractionResult(EInteractionType.Open), null);
                        if (doorLink != null) { doorLink.LastOpenByBotTime = now; doorLink.LastInteractByBotTime = now; }
                        AgentHost.DoorOpens++;
                    }
                    catch (Exception e) { failure = "doorInteractFailed"; LogDoor("interactFailed:" + e.GetType().Name, state, distance, waited); return DoorAction.FailLocked; }
                    LogDoor("open", state, distance, waited);
                    break;
                case DoorAction.WalkOn:
                    if (doorStoppedAt >= 0f && (state & DoorPolicy.Open) != 0 && !doorLogged)
                    {
                        doorLogged = true;
                        LogDoor("opened", state, distance, waited);
                    }
                    break;
                case DoorAction.FailLocked:
                    failure = "doorLocked";
                    AgentHost.DoorLocked++;
                    LogDoor("locked", state, distance, waited);
                    break;
                case DoorAction.FailTimeout:
                    failure = "doorTimeout";
                    AgentHost.DoorTimeouts++;
                    LogDoor("timeout", state, distance, waited);
                    break;
            }
            return a;
        }

        /// <summary>The body stands still at the door (the second allowed zero input), re-sent every 0.5 s.</summary>
        private void HoldAtDoor(float now)
        {
            if (now < doorStopAt) return;
            doorStopAt = now + 0.5f;
            MotionDriver.Stop(lease, StopIntent.DoorInteraction);
            if (door != null)
            {
                Vector3 look = door.transform.position - Bot.Position;
                look.y = 0f;
                if (look.sqrMagnitude > 1e-4f) MotionDriver.Face(lease, look);
            }
        }

        private void FindDoorAhead(Vector3 body)
        {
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
            if (!ReferenceEquals(best, door)) { doorStoppedAt = -1f; doorRequestedAt = float.NegativeInfinity; doorLogged = false; }
            door = best; doorLink = bestLink;
        }

        private void LogDoor(string action, byte state, float distance, float waited)
        {
            Runtime.WriteDiagnosticsV2Event("v2.agent.door", Bot, new
            {
                edgeId = EdgeId, action, state = ((EDoorState)state).ToString(), distance = Math.Round(distance, 2), waited = Math.Round(waited, 2),
                held = Math.Round(doorHoldSeconds, 2), door = SafeDoorId(), fromLink = doorLink != null
            });
        }

        private string SafeDoorId()
        {
            try { return door?.Id; } catch { return null; }
        }
    }
}
