#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC214: the player who leads the followers is up (alive) or down (dead, the game world still there). Up to RC213 Bot
    /// Traversal's raid ended the moment the player died ("worldGone"): every agent was reset, the links went away for every
    /// bot, and the followers were left mid-step. The raid now lasts as long as the game world: while the leader is down a
    /// follower of the player is no longer led, so it is a general bot like any other (F12 07 and 07b - 07d decide whether
    /// it uses the links), its trail, moving-leader follow, collision yield and follower snapshots stop, a crossing it is
    /// in the middle of is finished first (its agent then ends and a general agent takes over), and the player's recording
    /// pauses (a demonstration still open is dropped). The rules are pure (<see cref="LeaderPresencePolicy"/>).
    /// </summary>
    internal static class LeaderPresencePolicy
    {
        internal const string Up = "up", Down = "down";
        internal const string Finish = "finish", End = "end", Finishing = "finishing";

        /// <summary>The game world is gone (no world or no local player in it): Bot Traversal's raid ends and everything resets.</summary>
        internal static bool WorldGone(bool worldExists, bool mainPlayerExists) => !worldExists || !mainPlayerExists;

        /// <summary>
        /// RC236: the same where the world may have no local player at all (a Fika headless host: MainPlayer stays null for the whole
        /// raid) - without one needed, the raid lasts as long as the world.
        /// </summary>
        internal static bool WorldGone(bool worldExists, bool mainPlayerExists, bool mainNeeded) => !worldExists || (mainNeeded && !mainPlayerExists);

        /// <summary>A bot is led by the player: it follows a leader, the leader is the local player, and the player is alive.</summary>
        internal static bool Led(bool follows, bool leaderIsLocal, bool localAlive) => follows && leaderIsLocal && localAlive;

        /// <summary>The leader changed state this frame: "down", "up" or null (no change).</summary>
        internal static string Transition(bool wasUp, bool isUp) => wasUp == isUp ? null : isUp ? Up : Down;

        /// <summary>An agent was made for a led follower and the bot is no longer led (or the other way round).</summary>
        internal static bool RoleChanged(bool ledAtStart, bool ledNow) => ledAtStart != ledNow;

        /// <summary>What a changed role does to the agent: one holding the body finishes its crossing, any other ends now.</summary>
        internal static string OnRoleChange(bool holdsBody, bool finishOnly) => finishOnly ? Finishing : holdsBody ? Finish : End;

        /// <summary>The player the follower systems and the recorder use this frame: the local player while alive, else none.</summary>
        internal static bool Leads(bool mainPlayerExists, bool alive) => mainPlayerExists && alive;
    }

    /// <summary>RC214: the leader's state through the raid, the transitions and the agents whose role changed (diagnostics).</summary>
    internal static class LeaderPresence
    {
        private static bool known, up = true;
        internal static int Downs, Ups, FollowersAtDown, RoleFinished, RoleEnded;
        private static float downAt = float.NaN;

        /// <summary>The leader is up (alive). True until the first read of the raid.</summary>
        internal static bool IsUp => up;

        internal static bool Alive(Player player) => player != null && player.HealthController != null && player.HealthController.IsAlive;

        /// <summary>The local player while alive, else null (the follower systems and the recorder take null as "no leader").</summary>
        internal static Player Leader(Player main) => LeaderPresencePolicy.Leads(main != null, Alive(main)) ? main : null;

        /// <summary>Every frame of the raid, before the follower scan; the followers are the last scan's.</summary>
        internal static void Tick(Player main, List<BotOwner> followers, float now)
        {
            bool isUp = Alive(main);
            if (!known) { known = true; up = isUp; if (!isUp) downAt = now; return; }
            string t = LeaderPresencePolicy.Transition(up, isUp);
            up = isUp;
            if (t == null) return;
            int count = followers != null ? followers.Count : 0;
            if (t == LeaderPresencePolicy.Down)
            {
                Downs++; FollowersAtDown += count; downAt = now;
                global::BotTraversal.CoreV2.Follow.LeaderRecorder.LeaderDown(now);
            }
            else Ups++;
            V2Log.Event("v2.leader", null, new
            {
                state = t, followers = count, generalScope = CoreSelector.Scope.ToString(), generalOn = GeneralBots.On,
                position = main != null ? (object)new { x = Math.Round(main.Position.x, 2), y = Math.Round(main.Position.y, 2), z = Math.Round(main.Position.z, 2) } : null
            });
        }

        /// <summary>An agent made for a led follower saw its bot is no longer led.</summary>
        internal static void NoteRoleChange(BotOwner bot, string action, int edgeId, string state)
        {
            if (action == LeaderPresencePolicy.Finish) RoleFinished++; else if (action == LeaderPresencePolicy.End) RoleEnded++;
            V2Log.Event("v2.leader.follower", bot, new { action, edgeId, state, leaderUp = up });
        }

        internal static void ResetRaid()
        {
            known = false; up = true; downAt = float.NaN;
            Downs = Ups = FollowersAtDown = RoleFinished = RoleEnded = 0;
        }

        internal static object Summary() => new
        {
            leaderUp = up, downs = Downs, ups = Ups, followersAtDown = FollowersAtDown, finished = RoleFinished, ended = RoleEnded,
            downFor = up || float.IsNaN(downAt) ? (double?)null : Math.Round(Time.time - downAt, 1)
        };
    }
}
