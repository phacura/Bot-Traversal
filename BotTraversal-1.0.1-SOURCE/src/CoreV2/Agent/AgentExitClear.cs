#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Crowd;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC259 (ExitClearPolicy): a trail step waits while a body stands still at the link's far end (a teammate there is asked
    /// to step clear), and a waiting trail step the player touched goes back to its place in line until the player is clear.
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private float exitSeconds, exitTickAt = -1f, exitWaitTotal, exitHeldAt = -1f;
        private bool exitNoted, exitWentOn;
        private int exitEdge = -1;
        private float playerWayAt = -100f;
        private int playerWayEdge = -1;

        private void ResetExitClear() { exitSeconds = 0f; exitTickAt = -1f; exitWaitTotal = 0f; exitHeldAt = -1f; exitNoted = false; exitWentOn = false; exitEdge = -1; }

        /// <summary>Before the decision: the far end and the player (a trail step before its crossing only).</summary>
        private void TickExitClear(ref AgentStateMachine.Input input, float now)
        {
            try
            {
                bool before = State == AgentState.Queue || State == AgentState.Approach ||
                              (State == AgentState.Tracking && input.DistanceToStaging <= input.TakeoverRadius + 1f);
                if (!Planned || EdgeId < 0 || !before) { ResetExitClear(); return; }
                if (exitEdge != EdgeId) { ResetExitClear(); exitEdge = EdgeId; }

                // the far end
                float d = AgentHost.StillBodyOnWay(Bot, settle, ExitClearPolicy.ExitMetres, settle - staging, out string by, out float speed, out _);
                bool occupied = ExitClearPolicy.ExitOccupied(d, speed);
                if (occupied && exitTickAt >= 0f && now > exitTickAt) exitSeconds += Math.Min(0.5f, now - exitTickAt);
                exitTickAt = now;
                input.ExitOccupied = ExitClearPolicy.Waits(occupied, exitSeconds);
                if (input.ExitOccupied)
                {
                    if (!exitNoted)
                    {
                        exitNoted = true;
                        AgentHost.ExitOccupiedWaits++;
                        V2Log.Event("v2.agent.exitOccupied", Bot, new
                        {
                            edgeId = EdgeId, kind = edge?.Kind.ToString(), state = State.ToString(), by = AgentHost.NicknameOf(by),
                            byPlayer = IsMainPlayer(by), bodyMetres = Math.Round(d, 2), distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2)
                        });
                    }
                    YieldController.RequestClear(by, now);   // a teammate steps clear; the player and anyone else are waited for
                }
                else if (occupied && exitNoted && !exitWentOn)
                {
                    exitWentOn = true;   // waited the longest: the crossing goes on
                    AgentHost.ExitOccupiedWentOn++;
                    V2Log.Event("v2.agent.exitOccupied", Bot, new { edgeId = EdgeId, phase = "wentOn", seconds = Math.Round(exitSeconds, 1) });
                }

                // the player touching a waiting step
                if (State != AgentState.Queue && State != AgentState.Approach) { HoldQueueClock(ref input, now); return; }
                float contact = YieldController.PlayerContactSeconds(Bot, now);
                bool fresh = !(playerWayEdge == EdgeId && now - playerWayAt <= ExitClearPolicy.PlayerWaySeconds);
                if (fresh && ExitClearPolicy.GivesWay(true, contact))
                {
                    playerWayAt = now; playerWayEdge = EdgeId;
                    AgentHost.PlayerWayBacks++;
                    V2Log.Event("v2.agent.playerInWay", Bot, new
                    {
                        edgeId = EdgeId, kind = edge?.Kind.ToString(), state = State.ToString(), contact = Math.Round(contact, 2),
                        distanceToStaging = Math.Round(Planar(Bot.Position, staging), 2)
                    });
                }
                if (playerWayEdge != EdgeId) return;
                Player main = MainPlayer();
                float toStaging = main != null ? Planar(main.Position, staging) : float.NaN;
                float toBot = main != null ? Planar(main.Position, Bot.Position) : float.NaN;
                input.PlayerInWay = ExitClearPolicy.HoldsForPlayer(now - playerWayAt, Math.Min(toStaging, toBot));
                if (input.PlayerInWay && State == AgentState.Queue && !input.EntryDenied && !input.CrossingDenied) MoveToWaitSpot(now);
                HoldQueueClock(ref input, now);
            }
            catch (Exception ex) { V2Log.Warning("[BT] exit clear: " + ex.Message); }
        }

        /// <summary>A wait for the far end or the player is no stalled line: the queue's clocks wait with it.</summary>
        private void HoldQueueClock(ref AgentStateMachine.Input input, float now)
        {
            bool held = input.ExitOccupied || input.PlayerInWay;
            if (held && State == AgentState.Queue)
            {
                if (exitHeldAt >= 0f && now > exitHeldAt) exitWaitTotal += Math.Min(0.5f, now - exitHeldAt);
                exitHeldAt = now;
                queueProgressAt = now;
                input.SinceQueueProgress = 0f;
            }
            else exitHeldAt = -1f;
            input.ExitWaitSeconds = exitWaitTotal;
        }

        private static Player MainPlayer()
        {
            try { return Comfort.Common.Singleton<GameWorld>.Instance?.MainPlayer; } catch { return null; }
        }

        private static bool IsMainPlayer(string profileId)
        {
            Player p = MainPlayer();
            return p != null && profileId != null && string.Equals(p.ProfileId, profileId, StringComparison.Ordinal);
        }
    }
}
