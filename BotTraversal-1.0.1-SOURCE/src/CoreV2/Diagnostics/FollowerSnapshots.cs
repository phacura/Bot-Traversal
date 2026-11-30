#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC191 (retirement item 10, the black box): the one-second followerSnapshot of every PIT follower. Until RC190 the
    /// legacy runtime took it (RecordCoreV2FollowerSnapshot for Core v2's followers); it moved here as it was - the same
    /// cadence (<see cref="RaidLog.SnapshotInterval"/>), the same progress rule (0.1 m of movement or of distance gained) and
    /// the same payload keys (the analyzer's follow KPI, stuck windows and wrong-direction test read them). Observation only:
    /// it reads the bot, its BotMover and the NavMesh, and writes nothing but the log.
    /// </summary>
    internal static class FollowerSnapshots
    {
        internal const float SampleRadius = 0.5f;          // the legacy NavMeshSampleRadius
        internal const float StrictTerminalTolerance = 0.75f;

        private sealed class State
        {
            public Vector3 LastPosition;
            public float LastProgressAt;
            public float LastLeaderDistance = -1f;
            public float NextSnapshotAt;
        }

        private static readonly Dictionary<string, State> States = new Dictionary<string, State>(StringComparer.Ordinal);
        internal static int Written, Errors;

        internal static void ResetRaid()
        {
            States.Clear();
            Written = Errors = 0;
        }

        /// <summary>Every frame, for each PIT follower: one snapshot a second while the raid's log is open.</summary>
        internal static void Tick(BotOwner bot)
        {
            if (!RaidLog.RaidActive || !V2Log.EventsActive || !Live(bot)) return;
            string id = bot.ProfileId;
            if (string.IsNullOrEmpty(id)) return;
            float now = Time.time;
            if (!States.TryGetValue(id, out State state))
            {
                state = new State { LastPosition = bot.Position, LastProgressAt = now };
                States[id] = state;
            }
            if (now < state.NextSnapshotAt) return;
            state.NextSnapshotAt = now + RaidLog.SnapshotInterval;
            Record(bot, state, now);
        }

        private static bool Live(BotOwner bot)
        {
            try
            {
                return bot != null && !bot.IsDead && bot.BotState == EBotState.Active &&
                       bot.GetPlayer?.HealthController != null && bot.GetPlayer.HealthController.IsAlive;
            }
            catch { return false; }
        }

        /// <summary>Progress since the last snapshot: 0.1 m moved, or 0.1 m closer to the leader (the legacy rule).</summary>
        internal static bool Progressed(float displacement, float distanceProgress) => displacement >= 0.1f || distanceProgress >= 0.1f;

        private static void Record(BotOwner bot, State state, float now)
        {
            try
            {
                Player leader = PitFollowers.LocalPlayer;
                if (leader?.HealthController == null || !leader.HealthController.IsAlive) return;
                Vector3 botPosition = bot.Position;
                Vector3 leaderPosition = leader.Position;
                if (!Finite(botPosition) || !Finite(leaderPosition)) return;
                float leaderDistance = Vector3.Distance(botPosition, leaderPosition);
                float displacement = Vector3.Distance(botPosition, state.LastPosition);
                float distanceProgress = state.LastLeaderDistance < 0f ? 0f : state.LastLeaderDistance - leaderDistance;
                if (Progressed(displacement, distanceProgress)) state.LastProgressAt = now;
                state.LastPosition = botPosition;
                state.LastLeaderDistance = leaderDistance;

                BotPathController pathController = bot.Mover?.ActualPathController;
                Vector3? moverTarget = pathController?.TargetPoint;
                Vector3[] moverWaypoints = Array.Empty<Vector3>();
                if (pathController?.HavePath == true)
                {
                    try { moverWaypoints = pathController.GetWayPoints(16) ?? Array.Empty<Vector3>(); }
                    catch { moverWaypoints = Array.Empty<Vector3>(); }
                }
                PitFollowerRecord follower = PitEnvironment.Lookup(bot.ProfileId);
                string activeCommand = follower != null && follower.TryPeekActiveCommand(out PitCommand command, out _, out _)
                    ? command.ToString()
                    : PitCommand.None.ToString();
                NavMeshDoorLink currentDoorLink = bot.DoorOpener?._currentDoorLink;
                V2Log.Event("followerSnapshot", bot, new
                {
                    breadcrumbSequence = global::BotTraversal.CoreV2.Follow.LeaderRecorder.NewestSequence,
                    botPosition = Vec(botPosition),
                    leaderPosition = Vec(leaderPosition),
                    leaderDistance,
                    displacement,
                    distanceProgress,
                    noProgressSeconds = Mathf.Max(0f, now - state.LastProgressAt),
                    playerState = bot.GetPlayer.CurrentStateName.ToString(),
                    grounded = bot.GetPlayer.MovementContext?.IsGrounded == true,
                    inputDirection = new { x = bot.GetPlayer.InputDirection.x, y = bot.GetPlayer.InputDirection.y },
                    activeCommand,
                    combat = bot.Memory?.HaveEnemy == true,
                    strict = StrictPath(botPosition, leaderPosition),
                    mover = new
                    {
                        hasPath = pathController?.HavePath == true,
                        hasPathAndNoComplete = bot.Mover?.HasPathAndNoComplete == true,
                        blocked = bot.Mover?.Blocked == true,
                        isMoving = bot.Mover?.IsMoving == true,
                        pause = bot.Mover?.Pause == true,
                        sprinting = bot.Mover?.Sprinting == true,
                        realDestination = bot.Mover != null ? Vec(bot.Mover.RealDestPoint) : null,
                        currentCorner = pathController?.HavePath == true ? Vec(pathController.CurrentCornerPoint) : null,
                        target = moverTarget.HasValue ? Vec(moverTarget.Value) : null,
                        remainingDistance = pathController?.PlayerRemainingDist ?? 0f,
                        waypoints = moverWaypoints.Select(Vec).ToArray()
                    },
                    door = new
                    {
                        interacting = bot.DoorOpener?.Interacting == true,
                        haveDoorToOpen = bot.DoorOpener?.HaveDoorToOpen == true,
                        linkId = currentDoorLink?.Id,
                        state = currentDoorLink?.Door?.DoorState.ToString(),
                        operatable = currentDoorLink?.Door != null ? (bool?)currentDoorLink.Door.Operatable : null,   // RC209
                        nearDoor = bot.DoorOpener?.NearDoor == true,                                                    // RC209: BotMover walks at 0.5 m/s
                        moverState = bot.Mover != null ? bot.Mover.CurrentState.ToString() : null                       // RC209: NearDoor = walking to the door's point
                    }
                });
                Written++;
            }
            catch (Exception ex)
            {
                Errors++;
                if (Errors <= 3) V2Log.Warning("[BT] follower snapshot: " + ex.Message);
            }
        }

        /// <summary>The strict NavMesh path from the follower to the player (both ends sampled within 0.5 m), as the legacy payload.</summary>
        private static object StrictPath(Vector3 rawStart, Vector3 rawTarget)
        {
            bool startSampled = NavMesh.SamplePosition(rawStart, out NavMeshHit startHit, SampleRadius, NavMesh.AllAreas);
            bool targetSampled = NavMesh.SamplePosition(rawTarget, out NavMeshHit targetHit, SampleRadius, NavMesh.AllAreas);
            bool returned = false;
            NavMeshPathStatus status = NavMeshPathStatus.PathInvalid;
            Vector3[] corners = Array.Empty<Vector3>();
            if (startSampled && targetSampled)
            {
                var path = new NavMeshPath();
                returned = NavMesh.CalculatePath(startHit.position, targetHit.position, NavMesh.AllAreas, path);
                status = path.status;
                corners = path.corners ?? Array.Empty<Vector3>();
            }
            float length = 0f;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            float toSampled = -1f, toRaw = -1f;
            if (corners.Length > 0)
            {
                Vector3 terminal = corners[corners.Length - 1];
                toSampled = Vector3.Distance(terminal, targetHit.position);
                toRaw = Vector3.Distance(terminal, rawTarget);
            }
            float direct = Vector3.Distance(rawStart, rawTarget);
            return new
            {
                rawStart = Vec(rawStart),
                rawTarget = Vec(rawTarget),
                startSampled,
                targetSampled,
                sampledStart = startSampled ? Vec(startHit.position) : null,
                sampledTarget = targetSampled ? Vec(targetHit.position) : null,
                startSampleOffset = startSampled ? Vector3.Distance(rawStart, startHit.position) : 0f,
                targetSampleOffset = targetSampled ? Vector3.Distance(rawTarget, targetHit.position) : 0f,
                targetVerticalSampleOffset = targetSampled ? Mathf.Abs(rawTarget.y - targetHit.position.y) : -1f,
                calculateReturned = returned,
                status = status.ToString(),
                cornerCount = corners.Length,
                corners = corners.Select(Vec).ToArray(),
                pathLength = length,
                directDistance = direct,
                detourRatio = direct > 0.1f ? length / direct : 0f,
                terminalToSampledTarget = toSampled,
                terminalToRawTarget = toRaw,
                strictComplete = returned && status == NavMeshPathStatus.PathComplete && corners.Length > 0 && toSampled <= StrictTerminalTolerance
            };
        }

        private static object Vec(Vector3 v) => new { x = v.x, y = v.y, z = v.z };

        private static bool Finite(Vector3 v) => !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                                                   float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
    }
}
