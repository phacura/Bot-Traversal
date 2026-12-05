#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Diagnostics;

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
            /// <summary>RC228: the own logic the last soft-cap teleport ended, and when (NaN: none).</summary>
            internal string LastSoftCapOwn;
            internal float LastSoftCapAt = float.NaN;
            /// <summary>RC228: the current soft wait passed the 20 s cap under the repeat rule (noted once per wait).</summary>
            internal bool RepeatNoted;
        }

        private static readonly Dictionary<string, Track> Tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        private static readonly NavMeshPath Path = new NavMeshPath();

        internal static int TotalKicks { get; private set; }
        internal static int TotalFinals { get; private set; }
        /// <summary>
        /// RC228: soft-cap teleports that ended a follower's own logic (first time), soft waits of the same own logic that
        /// went past 20 s without a teleport (the repeat rule), and teleports at the long cap.
        /// </summary>
        internal static int OwnSoftCapFinals, RepeatWaits, RepeatFinals, RepeatEvents;
        internal const int MaxRepeatEvents = 40;

        internal static void Reset()
        {
            Tracks.Clear();
            TotalKicks = 0;
            TotalFinals = 0;
            OwnSoftCapFinals = RepeatWaits = RepeatFinals = RepeatEvents = 0;
        }

        internal static object Rc228Summary() => new
        {
            ownSoftCapFinals = OwnSoftCapFinals,
            repeatWaits = RepeatWaits,
            repeatFinals = RepeatFinals,
            events = RepeatEvents,
            cap = LivenessPolicy.SoftWaitCapSeconds,
            repeatCap = LivenessPolicy.RepeatSoftWaitCapSeconds,
            window = LivenessPolicy.RepeatOwnLogicWindowSeconds
        };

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
                catch (Exception ex) { V2Log.Warning("[BT] liveness watchdog: " + ex.Message); }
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
            // RC191: the legacy core no longer runs - a follower Core v2 does not drive (F12 07 = Off) is PIT's own, not BT's
            if (!v2) return;
            Vector3 missionTarget;
            float m2x = 0f, m2z = 0f;
            bool mission = PitTrailDriver.TryGetLivenessTarget(bot, out missionTarget) &&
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
                ? PitTrailDriver.LivenessExemption(bot, out why)
                : LivenessPolicy.Exemption.Hard;

            LivenessPolicy.Verdict verdict = LivenessPolicy.Evaluate(track.Samples, track.Count, now, out float progress, out float span);
            track.LastProgress = progress;
            int stageBefore = track.State.Stage;
            // RC228: the same own logic already ended by a soft-cap teleport just before this wait: the long cap, no teleport loop
            string own = exemption == LivenessPolicy.Exemption.Soft ? LivenessPolicy.OwnLogicOf(why) : null;
            float waitFrom = track.State.SoftWaitSince >= 0f ? track.State.SoftWaitSince : now;
            bool repeat = LivenessPolicy.RepeatOwnLogic(track.LastSoftCapOwn, track.LastSoftCapAt, own, waitFrom);
            LivenessPolicy.Step step = LivenessPolicy.Advance(ref track.State, verdict, exemption, now,
                leaderDistance > LivenessPolicy.FinalMinLeaderDistance, LivenessPolicy.SoftWaitCap(repeat));
            if (track.State.SoftWaitSince < 0f) track.RepeatNoted = false;
            else if (repeat && step.Fire == 0 && step.SoftWaitFor >= LivenessPolicy.SoftWaitCapSeconds && !track.RepeatNoted)
                NoteRepeat(bot, track, own, step.SoftWaitFor, leaderDistance, now);

            if (stageBefore > 0 && track.State.Stage == 0 && !track.State.EpisodeOpen)
            {
                V2Log.Event("v2.watchdog.cleared", bot, new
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
                action = PitTrailDriver.LivenessKick(bot, step.Reason);
            }
            else
            {
                track.Finals++;
                TotalFinals++;
                action = PitTrailDriver.LivenessTeleport(bot, step.Reason);
                if (own != null && LivenessPolicy.SoftCapFinal(step))
                {
                    if (repeat) RepeatFinals++; else OwnSoftCapFinals++;
                    track.LastSoftCapOwn = own;   // RC228: remembered, so the same own logic is not ended again within the window
                    track.LastSoftCapAt = now;
                }
            }
            V2Log.Event("v2.watchdog", bot, new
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
                repeatOwnLogic = repeat,   // RC228: the long cap of a repeated own logic
                exemption = exemption.ToString(),
                exemptionDetail = why,
                action,
                legacy = PitTrailDriver.Describe(bot),
                core = "coreV2",
                nativeSuccessRecorded = false
            });
        }

        /// <summary>RC228: a soft wait of a repeated own logic passed the 20 s cap: left to the follower's own AI (once per wait).</summary>
        private static void NoteRepeat(BotOwner bot, Track track, string own, float softWaitFor, float leaderDistance, float now)
        {
            track.RepeatNoted = true;
            RepeatWaits++;
            if (RepeatEvents >= MaxRepeatEvents) return;
            RepeatEvents++;
            V2Log.Event("v2.watchdog.ownLogicRepeat", bot, new
            {
                ownLogic = own,
                sinceTeleport = now - track.LastSoftCapAt,
                softWaitFor,
                cap = LivenessPolicy.RepeatSoftWaitCapSeconds,
                leaderDistance
            });
            V2Log.Info("[BT] RC228 " + bot.GetPlayer?.Profile?.Nickname + ": own logic " + own + " again " +
                       (now - track.LastSoftCapAt).ToString("0") + " s after its teleport; left to it for up to " +
                       LivenessPolicy.RepeatSoftWaitCapSeconds.ToString("0") + " s, no teleport loop.");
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
