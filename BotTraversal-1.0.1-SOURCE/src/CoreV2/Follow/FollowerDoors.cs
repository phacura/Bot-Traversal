#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using UnityEngine;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>
    /// RC209 (raid 20261129-220202, factory): under PIT's own follow the followers' doors are EFT's (BotDoorOpener, called by
    /// PIT's FollowAction through UpdateDoorInteractionStatus). Two things went wrong there, neither of them BT's own work:
    ///
    /// - Keep open. BotDoorOpener closes an open door on a bot's way (WantPassTheDoor: the line to the mover's destination
    ///   crosses the door's close segment) unless a bot opened it within 15 s (ForcedNotClose). The follower then turns to the
    ///   door's interaction point, walks at 0.5 m/s while NearDoor (BotMover forces DestMoveSpeed 0.5), closes the door, and
    ///   the next teammate has to open it again. Knight's mover destination swung between the corridor and door 33's point
    ///   for 8 s (1080 - 1088 s) and the watchdog teleported him. An open door at a Core v2 follower's hand (its door opener's
    ///   current link, the close point within <see cref="KeepOpenMetres"/>) is stamped as opened by a bot every
    ///   <see cref="StampSeconds"/> (DoorLinkIndex.StampOpen, every link of the door - the same stamp BotDoorOpener writes
    ///   when it opens a door): the team leaves it open.
    ///
    /// - Open. Ghost stood at door 8 (Shut, operatable) for 20 s with BotDoorOpener holding it as the door to open and never
    ///   interacting (1076 - 1096 s); the watchdog's first stage had nothing to give back ("nothingHeld") and its second
    ///   teleported him. The first stage now opens such a door the way PIT's own open-door command does
    ///   (BotDoorOpener.Interact(door, Open)): shut, operatable, not already interacting, the open point within
    ///   <see cref="AssistMetres"/>.
    ///
    /// Nothing here names a map, a door or a bot; it reads EFT's own door opener only.
    /// </summary>
    internal static class FollowerDoorPolicy
    {
        internal const float KeepOpenMetres = 4f;      // BotDoorOpener looks at doors within 2 m of its close point (MidClose) to close them
        internal const float StampSeconds = 5f;        // ForcedNotClose holds a stamp 15 s
        internal const float TickSeconds = 0.5f;
        internal const float AssistMetres = 2.5f;

        internal static bool KeepsOpen(bool doorOpen, float distanceToClosePoint, float sinceStamp)
            => doorOpen && !float.IsNaN(distanceToClosePoint) && distanceToClosePoint <= KeepOpenMetres && sinceStamp >= StampSeconds;

        internal static bool Assists(bool doorShut, bool operatable, bool interacting, float distanceToOpenPoint)
            => doorShut && operatable && !interacting && !float.IsNaN(distanceToOpenPoint) && distanceToOpenPoint <= AssistMetres;
    }

    internal static class FollowerDoors
    {
        private static readonly Dictionary<int, float> StampedAt = new Dictionary<int, float>();   // door instance id -> last stamp
        private static readonly Dictionary<string, float> NextAt = new Dictionary<string, float>(StringComparer.Ordinal);
        internal static int KeptOpen, Assisted, AssistRefused;

        internal static void ResetRaid()
        {
            StampedAt.Clear();
            NextAt.Clear();
            KeptOpen = Assisted = AssistRefused = 0;
        }

        /// <summary>Per Core v2 follower, every frame (rate-limited here): keep the open door at its hand open.</summary>
        internal static void Tick(BotOwner bot, float now)
        {
            try
            {
                if (bot?.ProfileId == null) return;
                if (NextAt.TryGetValue(bot.ProfileId, out float next) && now < next) return;
                NextAt[bot.ProfileId] = now + FollowerDoorPolicy.TickSeconds;
                NavMeshDoorLink link = bot.DoorOpener?._currentDoorLink;
                Door door = link != null ? link.Door : null;
                if (door == null) return;
                int key = door.GetInstanceID();
                float since = StampedAt.TryGetValue(key, out float at) ? now - at : float.PositiveInfinity;
                float d = Vector3.Distance(bot.Position, link.MidClose);
                if (!FollowerDoorPolicy.KeepsOpen(door.DoorState == EDoorState.Open, d, since)) return;
                if (DoorLinkIndex.StampOpen(door, now) <= 0) link.LastOpenByBotTime = now;
                StampedAt[key] = now;
                KeptOpen++;
            }
            catch { }
        }

        /// <summary>The watchdog's first stage with nothing of BT's to give back: open the shut door at the follower's hand.</summary>
        internal static string Assist(BotOwner bot)
        {
            try
            {
                BotDoorOpener opener = bot?.DoorOpener;
                NavMeshDoorLink link = opener?._currentDoorLink;
                Door door = link != null ? link.Door : null;
                if (door == null) return null;
                float d = Vector3.Distance(bot.Position, link.MidOpen);
                if (!FollowerDoorPolicy.Assists(door.DoorState == EDoorState.Shut, door.Operatable, opener.Interacting, d))
                {
                    if (door.DoorState == EDoorState.Shut) AssistRefused++;
                    return null;
                }
                opener.Interact(door, EInteractionType.Open);
                Assisted++;
                V2Log.Event("v2.follow.doorAssist", bot, new { linkId = link.Id, distance = Math.Round(d, 2), state = door.DoorState.ToString() });
                return "doorOpened";
            }
            catch (Exception ex) { V2Log.Warning("[BT] follower door: " + ex.Message); return null; }
        }
    }
}
