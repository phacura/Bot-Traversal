#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Follow;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Arbitration
{
    /// <summary>
    /// RC164 eight-second guarantee host. Samples every follower at 2 Hz (position plus the direction it
    /// should be moving: the next NavMesh corner toward the leader, or the straight line when no path
    /// exists), runs <see cref="LivenessPolicy"/>, and on stage 1 / stage 2 calls the legacy bridge.
    /// It writes no movement itself.
    /// </summary>
    internal static class LivenessWatchdog
    {
        private const float SampleInterval = 0.5f;
        private const int Capacity = 24;          // 12 s of history at 2 Hz
        private const float CornerSkipMetres = 0.3f;

        private sealed class Track
        {
            internal readonly LivenessPolicy.Sample[] Samples = new LivenessPolicy.Sample[Capacity];
            internal int Count;
            internal float NextSampleAt;
            internal LivenessPolicy.State State = LivenessPolicy.State.Fresh;
            internal int Kicks, Finals;
            internal float EpisodeStartedAt = -1f;
            internal string LastPathStatus = "none";
            internal float LastProgress;
        }

        private static readonly Dictionary<string, Track> Tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        private static readonly NavMeshPath Path = new NavMeshPath();

        internal static int TotalKicks { get; private set; }
        internal static int TotalFinals { get; private set; }

        internal static void Reset()
        {
            Tracks.Clear();
            TotalKicks = 0;
            TotalFinals = 0;
        }

        internal static void Tick(List<BotOwner> followers, Player leader)
        {
            if (followers == null || leader == null || leader.HealthController?.IsAlive != true) return;
            float now = Time.time;
            for (int i = 0; i < followers.Count; i++)
            {
                BotOwner bot = followers[i];
                if (bot?.GetPlayer == null || string.IsNullOrEmpty(bot.ProfileId)) continue;
                if (!Tracks.TryGetValue(bot.ProfileId, out Track track))
                {
                    track = new Track();
                    Tracks[bot.ProfileId] = track;
                }
                if (now < track.NextSampleAt) continue;
                track.NextSampleAt = now + SampleInterval;
                try { TickBot(bot, leader, track, now); }
                catch (Exception ex) { Core.Logger.LogWarning("[BT] liveness watchdog: " + ex.Message); }
            }
        }

        private static void TickBot(BotOwner bot, Player leader, Track track, float now)
        {
            Vector3 botPos = bot.Position;
            Vector3 leaderPos = leader.Position;
            float leaderDistance = Vector3.Distance(botPos, leaderPos);
            bool hasDir = TryGetDesiredDirection(botPos, leaderPos, out float dirX, out float dirZ, out string pathStatus);
            var sample = new LivenessPolicy.Sample(now, botPos.x, botPos.z, dirX, dirZ, hasDir);
            bool v2 = global::BotTraversal.CoreV2.Host.FollowerOwnership.IsV2(bot);   // RC172b: Core v2's PIT follower
            Vector3 missionTarget;
            float m2x = 0f, m2z = 0f;
            bool mission = (v2 ? PitTrailDriver.TryGetLivenessTarget(bot, out missionTarget) : Runtime.TryGetLivenessMissionTarget(bot, out missionTarget)) &&
                LivenessPolicy.TryDirection(botPos.x, botPos.z, missionTarget.x, missionTarget.z, out m2x, out m2z);
            bool plainDirection = false;
            if (mission) sample = sample.WithSecond(m2x, m2z, true);
            else if (TryGetPlainDirection(botPos, leaderPos, out float p2x, out float p2z, out bool plainComplete) &&
                     LivenessPolicy.PlainDirectionCounts(false, plainComplete))
            {
                sample = sample.WithSecond(p2x, p2z, true);   // RC173f: walking the plain NavMesh (PIT's follow, the chase) is progress too
                plainDirection = true;
            }
            Append(track, sample);
            track.LastPathStatus = pathStatus;

            float leaderSpeed = MovingLeaderFollow.LeaderSpeed;
            bool goal = LivenessPolicy.HasGoal(leaderDistance, leaderSpeed,
                MovingLeaderFollowPolicy.LeaderMovingSpeed, MovingLeaderFollow.MovingFollowDistance);
            string why = "noGoal";
            LivenessPolicy.Exemption exemption = goal
                ? (v2 ? PitTrailDriver.LivenessExemption(bot, out why) : Runtime.LivenessExemption(bot, out why))
                : LivenessPolicy.Exemption.Hard;

            LivenessPolicy.Verdict verdict = LivenessPolicy.Evaluate(track.Samples, track.Count, now, out float progress, out float span);
            track.LastProgress = progress;
            int stageBefore = track.State.Stage;
            LivenessPolicy.Step step = LivenessPolicy.Advance(ref track.State, verdict, exemption, now,
                leaderDistance > LivenessPolicy.FinalMinLeaderDistance);

            if (stageBefore > 0 && track.State.Stage == 0 && !track.State.EpisodeOpen)
            {
                Runtime.WriteDiagnosticsV2Event("v2.watchdog.cleared", bot, new
                {
                    episodeSeconds = track.EpisodeStartedAt < 0f ? 0f : now - track.EpisodeStartedAt,
                    stageReached = stageBefore,
                    kicks = track.Kicks,
                    finals = track.Finals,
                    clearedBy = verdict == LivenessPolicy.Verdict.Healthy ? "progress" : why,
                    leaderDistance
                });
                track.EpisodeStartedAt = -1f;
                track.Kicks = 0;
                track.Finals = 0;
            }

            if (step.Fire == 0) return;
            if (track.EpisodeStartedAt < 0f) track.EpisodeStartedAt = now - step.UnhealthyFor;
            string action;
            if (step.Fire == 1)
            {
                track.Kicks++;
                TotalKicks++;
                action = v2 ? PitTrailDriver.LivenessKick(bot, step.Reason) : Runtime.LivenessKick(bot, step.Reason);
            }
            else
            {
                track.Finals++;
                TotalFinals++;
                action = v2 ? PitTrailDriver.LivenessTeleport(bot, step.Reason) : Runtime.LivenessTeleport(bot, step.Reason);
            }
            Runtime.WriteDiagnosticsV2Event("v2.watchdog", bot, new
            {
                stage = step.Fire,
                verdict = verdict.ToString(),
                reason = step.Reason,
                unhealthyFor = step.UnhealthyFor,
                progress,
                windowSpan = span,
                leaderDistance,
                leaderSpeed,
                pathStatus,
                plainDirection,   // RC173f: the plain NavMesh path also counted as a direction
                exemption = exemption.ToString(),
                exemptionDetail = why,
                action,
                legacy = v2 ? PitTrailDriver.Describe(bot) : Runtime.LivenessDescribe(bot),
                core = v2 ? "coreV2" : "legacy",
                nativeSuccessRecorded = false
            });
        }

        private static void Append(Track track, LivenessPolicy.Sample sample)
        {
            if (track.Count == Capacity)
            {
                Array.Copy(track.Samples, 1, track.Samples, 0, Capacity - 1);
                track.Count--;
            }
            track.Samples[track.Count++] = sample;
        }

        private static bool TryGetDesiredDirection(Vector3 botPos, Vector3 leaderPos, out float dx, out float dz, out string status)
        {
            status = "noPath";
            if (NavMesh.SamplePosition(botPos, out NavMeshHit start, 1.5f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(leaderPos, out NavMeshHit end, 2.5f, NavMesh.AllAreas) &&
                NavMesh.CalculatePath(start.position, end.position, NavMesh.AllAreas, Path))
            {
                status = Path.status.ToString();
                Vector3[] corners = Path.corners;
                if (corners != null && Path.status != NavMeshPathStatus.PathInvalid)
                {
                    for (int i = 1; i < corners.Length; i++)
                    {
                        if (LivenessPolicy.TryDirection(botPos.x, botPos.z, corners[i].x, corners[i].z, out dx, out dz) &&
                            Mathf.Sqrt((corners[i].x - botPos.x) * (corners[i].x - botPos.x) + (corners[i].z - botPos.z) * (corners[i].z - botPos.z)) >= CornerSkipMetres)
                            return true;
                    }
                }
            }
            // No usable path: the bot should still be closing the straight-line distance.
            return LivenessPolicy.TryDirection(botPos.x, botPos.z, leaderPos.x, leaderPos.z, out dx, out dz);
        }

        private static int PlainAreas => NavMesh.AllAreas & ~global::BotTraversal.CoreV2.Topology.LinkRules.AllAreasMask;

        /// <summary>RC173f: the direction of the plain NavMesh path (BT's link areas excluded) to the player; complete or not.</summary>
        private static bool TryGetPlainDirection(Vector3 botPos, Vector3 leaderPos, out float dx, out float dz, out bool complete)
        {
            dx = dz = 0f; complete = false;
            int mask = PlainAreas;
            if (!NavMesh.SamplePosition(botPos, out NavMeshHit start, 1.5f, mask) || !NavMesh.SamplePosition(leaderPos, out NavMeshHit end, 2.5f, mask) ||
                !NavMesh.CalculatePath(start.position, end.position, mask, Path))
                return false;
            complete = Path.status == NavMeshPathStatus.PathComplete;
            Vector3[] corners = Path.corners;
            if (corners == null) return false;
            for (int i = 1; i < corners.Length; i++)
            {
                if (LivenessPolicy.TryDirection(botPos.x, botPos.z, corners[i].x, corners[i].z, out dx, out dz) &&
                    Mathf.Sqrt((corners[i].x - botPos.x) * (corners[i].x - botPos.x) + (corners[i].z - botPos.z) * (corners[i].z - botPos.z)) >= CornerSkipMetres)
                    return true;
            }
            return false;
        }
    }
}
