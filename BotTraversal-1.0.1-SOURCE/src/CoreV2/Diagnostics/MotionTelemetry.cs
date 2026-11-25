#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using BotTraversal.Core;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC159 observation-only motion recorder ("black box").
    ///
    /// Samples every registered follower at 20Hz into an in-memory ring (8s). Nothing is
    /// written per-sample unless the Trace detail level is selected. Anomalies (sudden brake,
    /// standing still while the leader moves) dump a 4s-before / 2s-after window together with
    /// an attribution snapshot: the last zero-input writer (call-site + method stack), the last
    /// stop/pause writer, current/previous movement owner, probe stage and route-mission step.
    ///
    /// This class never writes movement, never acquires/changes ownership and never touches
    /// learning data. Every hook is wrapped so a diagnostic failure cannot affect gameplay.
    /// </summary>
    internal static class MotionTelemetry
    {
        // RC191 (retirement item 13 E): the legacy probe and route mission the black box showed (the legacy runtime's
        // views, copied as they were). The legacy core no longer runs, so both stay inactive; the columns stay in the trace.
        internal readonly struct ProbeView
        {
            internal readonly bool Active;
            internal readonly int AttemptId;
            internal readonly int EdgeId;
            internal readonly string Kind;
            internal readonly string Stage;
            internal readonly float StageAge;
            internal readonly float RequestedAt;
        }

        internal readonly struct MissionView
        {
            internal readonly bool Active;
            internal readonly int MissionId;
            internal readonly int StepIndex;
            internal readonly int StepCount;
            internal readonly int EdgeId;
            internal readonly string Kind;
            internal readonly Vector3 Entry;
            internal readonly Vector3 Exit;
            internal readonly bool PortalWaiting;
        }

        private const float SampleInterval = 0.05f;
        private const int RingSize = 160;               // 8 s at 20 Hz
        private const float StallPreWindow = 4.0f;
        private const float StallPostWindow = 2.0f;
        private const float ZeroStreakGap = 0.30f;
        private const float ZeroStreakMinEmitSeconds = 0.15f;
        private const float StackCaptureMinInterval = 0.10f;
        private const float ZeroSummaryInterval = 30f;
        private const float HandoffMeasureWindow = 0.30f;
        private const float RejoinTimeout = 10f;
        private const float BrakeCooldown = 1.5f;

        internal static bool Enabled { get; private set; }

        private sealed class Ring
        {
            internal readonly float[] T = new float[RingSize];
            internal readonly float[] X = new float[RingSize], Y = new float[RingSize], Z = new float[RingSize];
            internal readonly float[] Spd = new float[RingSize], Vy = new float[RingSize];
            internal readonly float[] InX = new float[RingSize], InY = new float[RingSize];
            internal readonly float[] LeadDist = new float[RingSize], LeadSpd = new float[RingSize];
            internal readonly float[] Pose = new float[RingSize];
            internal readonly string[] Flags = new string[RingSize];
            internal readonly string[] Owner = new string[RingSize];
            internal readonly long[] Gen = new long[RingSize];
            internal readonly string[] Stage = new string[RingSize];
            internal readonly string[] State = new string[RingSize];
            internal readonly int[] Edge = new int[RingSize];
            internal int Head;   // next write index
            internal int Count;

            internal int IndexAgo(int ago) => (Head - 1 - ago + RingSize * 2) % RingSize;
        }

        private sealed class Handoff
        {
            internal string From, To, Reason;
            internal long FromGen, ToGen;
            internal float At, SpeedBefore, LeaderDistance, LeaderSpeed;
            internal bool Emitted;
            internal float SpeedAfter = -1f;
        }

        private sealed class PendingDump
        {
            internal string Kind;
            internal float DetectAt;
            internal int EpisodeId;
            internal object Attribution;
        }

        private sealed class AttemptRecord
        {
            internal int AttemptId, EdgeId;
            internal string Kind;
            internal float StartAt, LastSampleAt;
            internal float PreProbeApproachSeconds = -1f;
            internal float ZeroInputSeconds;
            internal int Brakes, Stalls;
            internal readonly Dictionary<string, float> StageSeconds = new Dictionary<string, float>(StringComparer.Ordinal);
            internal readonly List<string> StageOrder = new List<string>();
            internal string LastStage;
        }

        private sealed class RejoinWatch
        {
            internal int AttemptId, EdgeId;
            internal string Kind;
            internal bool Success;
            internal float StartAt, LeaderDistanceStart, MinSpeed = float.MaxValue, LeaderSpeedSum;
            internal int Samples;
            internal readonly Dictionary<string, float> ZeroWriters = new Dictionary<string, float>(StringComparer.Ordinal);
            internal readonly Dictionary<string, int> StopWriters = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        private sealed class Track
        {
            internal string ProfileId;
            internal BotOwner Bot;
            internal readonly Ring Ring = new Ring();
            internal float NextSampleAt;
            internal Vector3 LastPos;
            internal float LastPosAt = -1f;
            internal float LastSeenAt;

            // Zero-input streak (BT-originated MovementDirection / Player.Move writes).
            internal bool ZeroActive;
            internal string ZeroSite, ZeroSiteAlt, ZeroStack, ZeroOperation;
            internal int ZeroLastFrame = -1;
            internal float ZeroStart, ZeroLast;
            internal int ZeroFrames;
            internal string LastNonZeroSite;
            internal float LastNonZeroAt = -1f, LastNonZeroMagnitude;
            internal float NextStackAt;
            internal string LastStack = string.Empty;

            // Last stop/pause writer (any source: BT backend, PIT, EFT, SAIN) seen by the Harmony guard.
            internal string LastStopKind, LastStopStack;
            internal bool LastStopAdmitted;
            internal float LastStopAt = -1f;

            // Ownership.
            internal string Owner = "Unknown";
            internal long Generation;
            internal float OwnerSince;
            internal Handoff LastHandoff;
            internal Handoff PendingHandoff;

            // Stall / brake detection.
            internal float StuckSince = -1f;
            internal bool StuckEpisode;
            internal int StuckEpisodeId;
            internal float StuckEpisodeStart;
            internal float MovingSince = -1f;
            internal float LastBrakeAt = -10f;
            internal readonly Dictionary<string, float> EpisodeZeroWriters = new Dictionary<string, float>(StringComparer.Ordinal);
            internal readonly Dictionary<string, int> EpisodeStopWriters = new Dictionary<string, int>(StringComparer.Ordinal);
            internal readonly List<PendingDump> Dumps = new List<PendingDump>();

            // Attempt timeline and rejoin.
            internal AttemptRecord Attempt;
            internal int LastMissionEdge;
            internal float MissionEdgeSince = -1f;
            internal RejoinWatch Rejoin;

            // Zero-input summary.
            internal readonly Dictionary<string, float> ZeroSummarySeconds = new Dictionary<string, float>(StringComparer.Ordinal);
            internal readonly Dictionary<string, int> ZeroSummaryCount = new Dictionary<string, int>(StringComparer.Ordinal);
            internal float NextZeroSummaryAt;
            internal float NextTraceAt;

            // Overlay view (latest).
            internal ProbeView Probe;
            internal MissionView Mission;
            internal Vector3 MoverDestination;
            internal bool MoverHasPath, MoverMoving, MoverPause;
        }

        internal readonly struct OverlayView
        {
            internal readonly string Name, Owner, Stage, State, ZeroSite;
            internal readonly long Generation;
            internal readonly Vector3 Position, MoverDestination, StepEntry, StepExit;
            internal readonly float Speed, LeaderDistance, ZeroAge;
            internal readonly int EdgeId, MissionId, StepIndex;
            internal readonly bool HasStep, MoverHasPath, PortalWaiting;

            internal OverlayView(string name, string owner, long generation, string stage, string state, int edgeId,
                int missionId, int stepIndex, Vector3 position, Vector3 moverDestination, bool moverHasPath,
                bool hasStep, Vector3 stepEntry, Vector3 stepExit, float speed, float leaderDistance,
                string zeroSite, float zeroAge, bool portalWaiting)
            {
                Name = name; Owner = owner; Generation = generation; Stage = stage; State = state; EdgeId = edgeId;
                MissionId = missionId; StepIndex = stepIndex; Position = position; MoverDestination = moverDestination;
                MoverHasPath = moverHasPath; HasStep = hasStep; StepEntry = stepEntry; StepExit = stepExit;
                Speed = speed; LeaderDistance = leaderDistance; ZeroSite = zeroSite; ZeroAge = zeroAge;
                PortalWaiting = portalWaiting;
            }
        }

        private static readonly Dictionary<string, Track> Tracks = new Dictionary<string, Track>(StringComparer.Ordinal);
        private static readonly List<string> StaleKeys = new List<string>();
        private static readonly Dictionary<int, string> StateNames = new Dictionary<int, string>();
        private static Vector3 leaderLastPos;
        private static float leaderLastAt = -1f;
        private static float leaderSpeed;
        private static int stallEpisodeSerial;

        private static bool WriterActive => V2Log.EventsActive;

        // ------------------------------------------------------------------ hooks

        /// <summary>Called by the BT control backend after a MovementDirection / Player.Move write.</summary>
        internal static void OnDirectionWrite(BotOwner bot, string site, string operation, Vector2 direction)
        {
            if (!Enabled || bot == null) return;
            try
            {
                if (!Tracks.TryGetValue(bot.ProfileId ?? string.Empty, out Track track)) return;
                float now = Time.time;
                if (direction.sqrMagnitude < 1e-6f)
                {
                    int frame = Time.frameCount;
                    bool sameSite = string.Equals(track.ZeroSite, site, StringComparison.Ordinal) ||
                                    string.Equals(track.ZeroSiteAlt, site, StringComparison.Ordinal);
                    // RC161: one producer often writes Player.Move and MovementDirection in the same
                    // frame from two sites; treat the same-frame partner as the same streak.
                    if (track.ZeroActive && !sameSite && frame == track.ZeroLastFrame && track.ZeroSiteAlt == null)
                    {
                        track.ZeroSiteAlt = site;
                        sameSite = true;
                    }
                    bool continues = track.ZeroActive && now - track.ZeroLast <= ZeroStreakGap && sameSite;
                    if (!continues)
                    {
                        CloseZeroStreak(track, now);
                        track.ZeroActive = true;
                        track.ZeroSite = site ?? string.Empty;
                        track.ZeroSiteAlt = null;
                        track.ZeroOperation = operation ?? string.Empty;
                        track.ZeroStart = now;
                        track.ZeroFrames = 0;
                        track.ZeroStack = CaptureStackThrottled(track, now);
                    }
                    if (frame != track.ZeroLastFrame) track.ZeroFrames++;
                    track.ZeroLast = now;
                    track.ZeroLastFrame = frame;
                }
                else
                {
                    CloseZeroStreak(track, now);
                    track.LastNonZeroSite = site;
                    track.LastNonZeroAt = now;
                    track.LastNonZeroMagnitude = direction.magnitude;
                }
            }
            catch
            {
                // Observation must never break the producer.
            }
        }

        /// <summary>Called by the Harmony movement-writer guard for every guarded native write.</summary>
        internal static void OnGuardedWrite(BotOwner bot, string writeKind, bool admitted)
        {
            if (!Enabled || bot == null || writeKind == null) return;
            if (!IsStopKind(writeKind)) return;
            try
            {
                if (!Tracks.TryGetValue(bot.ProfileId ?? string.Empty, out Track track)) return;
                float now = Time.time;
                // Collapse repeated identical stops in consecutive frames; keep the first stack.
                bool repeat = track.LastStopAt >= 0f && now - track.LastStopAt < 0.25f &&
                              string.Equals(track.LastStopKind, writeKind, StringComparison.Ordinal) &&
                              track.LastStopAdmitted == admitted;
                if (!repeat)
                {
                    track.LastStopKind = writeKind;
                    track.LastStopAdmitted = admitted;
                    track.LastStopStack = CaptureStackThrottled(track, now);
                    if (admitted)
                    {
                        string key = writeKind + " | " + Top(track.LastStopStack);
                        Increment(track.EpisodeStopWriters, key);
                        if (track.Rejoin != null) Increment(track.Rejoin.StopWriters, key);
                    }
                }
                track.LastStopAt = now;
            }
            catch
            {
            }
        }

        /// <summary>Called by FollowerMovementWriterAuthority whenever owner or generation changes.</summary>
        internal static void OnOwnerChanged(string profileId, string fromOwner, long fromGeneration,
            string toOwner, long toGeneration, string reason)
        {
            if (!Enabled || string.IsNullOrEmpty(profileId)) return;
            try
            {
                if (!Tracks.TryGetValue(profileId, out Track track)) return;
                float now = Time.time;
                var handoff = new Handoff
                {
                    From = fromOwner, To = toOwner, FromGen = fromGeneration, ToGen = toGeneration,
                    Reason = reason ?? string.Empty, At = now,
                    SpeedBefore = AverageSpeed(track, now - HandoffMeasureWindow, now),
                    LeaderDistance = Latest(track.Ring, track.Ring.LeadDist),
                    LeaderSpeed = leaderSpeed
                };
                track.LastHandoff = handoff;
                // Only cross-domain transitions are measured as handoffs; generation renewals
                // inside one owner are still visible as Owner/Gen columns in the black box.
                if (!string.Equals(fromOwner, toOwner, StringComparison.Ordinal))
                    track.PendingHandoff = handoff;
                track.Owner = toOwner;
                track.Generation = toGeneration;
                track.OwnerSince = now;
            }
            catch
            {
            }
        }

        /// <summary>Called when the runtime emits learningV322TraversalAttemptSummary.</summary>
        internal static void OnAttemptSummary(BotOwner bot, int attemptId, int edgeId, string kind, bool success,
            string failureStage, string reason, float elapsed)
        {
            if (!Enabled || bot == null) return;
            try
            {
                if (!Tracks.TryGetValue(bot.ProfileId ?? string.Empty, out Track track)) return;
                float now = Time.time;
                AttemptRecord record = track.Attempt;
                if (record == null || record.AttemptId != attemptId)
                {
                    record = new AttemptRecord { AttemptId = attemptId, EdgeId = edgeId, Kind = kind, StartAt = now - elapsed };
                }
                if (WriterActive)
                {
                    var stages = new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (var kv in record.StageSeconds) stages[kv.Key] = Round(kv.Value, 2);
                    V2Log.Event("traversal.timeline", bot, new
                    {
                        attemptId,
                        edgeId,
                        kind = kind ?? string.Empty,
                        success,
                        failureStage = failureStage ?? string.Empty,
                        reason = reason ?? string.Empty,
                        elapsed = Round(elapsed, 2),
                        preProbeApproachSeconds = Round(record.PreProbeApproachSeconds, 2),
                        stageOrder = record.StageOrder.ToArray(),
                        stageSeconds = stages,
                        zeroInputSeconds = Round(record.ZeroInputSeconds, 2),
                        brakes = record.Brakes,
                        stalls = record.Stalls,
                        exitSpeed = Round(Latest(track.Ring, track.Ring.Spd), 2),
                        leaderDistance = Round(Latest(track.Ring, track.Ring.LeadDist), 2),
                        leaderSpeed = Round(leaderSpeed, 2),
                        ownerAtEnd = track.Owner
                    });
                }
                track.Attempt = null;
                track.Rejoin = new RejoinWatch
                {
                    AttemptId = attemptId, EdgeId = edgeId, Kind = kind ?? string.Empty, Success = success,
                    StartAt = now, LeaderDistanceStart = Latest(track.Ring, track.Ring.LeadDist)
                };
            }
            catch
            {
            }
        }

        // ------------------------------------------------------------------ main tick

        internal static void Tick(List<BotOwner> bots, Player leader, bool overlayEnabled)
        {
            Enabled = WriterActive || overlayEnabled;
            if (!Enabled)
            {
                if (Tracks.Count > 0) Tracks.Clear();
                return;
            }
            try
            {
                float now = Time.time;
                UpdateLeader(leader, now);
                if (bots != null)
                {
                    foreach (BotOwner bot in bots)
                    {
                        if (bot == null || string.IsNullOrEmpty(bot.ProfileId) || bot.GetPlayer == null) continue;
                        if (!Tracks.TryGetValue(bot.ProfileId, out Track track))
                        {
                            track = new Track { ProfileId = bot.ProfileId, Bot = bot, OwnerSince = now, NextZeroSummaryAt = now + ZeroSummaryInterval };
                            long gen = MovementWriters.PeekGeneration(bot, out var owner);   // RC179 (item 4)
                            track.Owner = owner.ToString();
                            track.Generation = gen;
                            Tracks[bot.ProfileId] = track;
                        }
                        track.Bot = bot;
                        track.LastSeenAt = now;
                        if (now >= track.NextSampleAt)
                        {
                            track.NextSampleAt = now + SampleInterval;
                            try
                            {
                                Sample(track, leader, now);
                            }
                            catch (Exception ex)
                            {
                                WarnOnce("sample", ex);
                            }
                        }
                    }
                }
                StaleKeys.Clear();
                foreach (var kv in Tracks)
                    if (now - kv.Value.LastSeenAt > 5f) StaleKeys.Add(kv.Key);
                foreach (string key in StaleKeys)
                {
                    FlushTrack(Tracks[key], "trackStale");
                    Tracks.Remove(key);
                }
            }
            catch (Exception ex)
            {
                WarnOnce("tick", ex);
            }
        }

        private static readonly HashSet<string> Warned = new HashSet<string>(StringComparer.Ordinal);

        private static void WarnOnce(string where, Exception ex)
        {
            string key = where + ":" + ex.GetType().Name;
            if (!Warned.Add(key)) return;
            V2Log.Warning("[RC159 telemetry] " + where + " failed (reported once): " + ex);
        }

        internal static void FlushAll(string reason)
        {
            try
            {
                foreach (var kv in Tracks) FlushTrack(kv.Value, reason);
            }
            catch
            {
            }
        }

        internal static void Reset()
        {
            Tracks.Clear();
            leaderLastAt = -1f;
            leaderSpeed = 0f;
        }

        internal static bool TryGetOverlay(BotOwner bot, out OverlayView view)
        {
            view = default;
            if (bot == null || !Tracks.TryGetValue(bot.ProfileId ?? string.Empty, out Track track) || track.Ring.Count == 0)
                return false;
            Ring r = track.Ring;
            int i = r.IndexAgo(0);
            bool hasStep = track.Mission.Active;
            view = new OverlayView(bot.Profile?.Nickname ?? bot.ProfileId, track.Owner, track.Generation,
                track.Probe.Active ? track.Probe.Stage : (track.Mission.Active ? "route:" + track.Mission.Kind : "-"),
                r.State[i], track.Probe.Active ? track.Probe.EdgeId : track.Mission.EdgeId,
                track.Mission.MissionId, track.Mission.StepIndex,
                new Vector3(r.X[i], r.Y[i], r.Z[i]), track.MoverDestination, track.MoverHasPath,
                hasStep, track.Mission.Entry, track.Mission.Exit, r.Spd[i], r.LeadDist[i],
                track.ZeroActive ? track.ZeroSite : null,
                track.ZeroActive ? Time.time - track.ZeroStart : -1f, track.Mission.PortalWaiting);
            return true;
        }

        // ------------------------------------------------------------------ sampling

        private static void UpdateLeader(Player leader, float now)
        {
            if (leader == null) return;
            Vector3 pos = leader.Position;
            if (leaderLastAt >= 0f && now > leaderLastAt)
            {
                float dt = now - leaderLastAt;
                if (dt >= SampleInterval * 0.5f)
                {
                    float d = PlanarDistance(pos, leaderLastPos);
                    float instant = dt > 0f ? d / dt : 0f;
                    if (instant > 15f) instant = leaderSpeed; // teleport / hitch
                    leaderSpeed = Mathf.Lerp(leaderSpeed, instant, 0.5f);
                    leaderLastPos = pos;
                    leaderLastAt = now;
                }
            }
            else
            {
                leaderLastPos = pos;
                leaderLastAt = now;
            }
        }

        private static void Sample(Track track, Player leader, float now)
        {
            BotOwner bot = track.Bot;
            Player player = bot.GetPlayer;
            Vector3 pos = player.Position;
            float speed = 0f;
            if (track.LastPosAt >= 0f && now > track.LastPosAt)
            {
                speed = PlanarDistance(pos, track.LastPos) / (now - track.LastPosAt);
                if (speed > 15f) speed = 0f; // teleport
            }
            track.LastPos = pos;
            track.LastPosAt = now;

            Vector3 velocity = player.Velocity;
            Vector2 input = player.InputDirection;
            MovementContext context = player.MovementContext;
            float pose = context != null ? context.PoseLevel : 1f;
            bool grounded = context != null && context.IsGrounded;
            bool sprint = context != null && context.IsSprintEnabled;
            BotMover mover = bot.Mover;
            track.MoverHasPath = mover != null && mover.HasPathAndNoComplete;
            track.MoverMoving = mover != null && mover.IsMoving;
            track.MoverPause = mover != null && mover.Pause;
            if (mover != null) track.MoverDestination = mover.RealDestPoint;

            long generation = MovementWriters.PeekGeneration(bot, out var ownerDomain);   // RC179 (item 4)
            string owner = ownerDomain.ToString();
            if (!string.Equals(owner, track.Owner, StringComparison.Ordinal) || generation != track.Generation)
            {
                // Soft-lease expiry and other silent transitions are detected here.
                OnOwnerChanged(track.ProfileId, track.Owner, track.Generation, owner, generation, "observedBySampler");
            }

            track.Probe = default;     // RC191: no legacy probe
            track.Mission = default;   // RC191: no legacy route mission
            if (track.ZeroActive && now - track.ZeroLast > ZeroStreakGap) CloseZeroStreak(track, now);

            float leaderDistance = leader != null ? Vector3.Distance(pos, leader.Position) : -1f;
            bool combat = bot.Memory?.GoalEnemy != null;
            bool command = false;
            try
            {
                command = PitFollowers.HasCommand(track.ProfileId);
            }
            catch
            {
            }

            var sb = new StringBuilder(8);
            if (grounded) sb.Append('G');
            if (sprint) sb.Append('S');
            if (track.MoverHasPath) sb.Append('P');
            if (track.MoverMoving) sb.Append('M');
            if (track.MoverPause) sb.Append('H');
            if (track.ZeroActive) sb.Append('Z');
            if (track.Mission.PortalWaiting) sb.Append('W');
            if (combat) sb.Append('C');
            if (command) sb.Append('K');

            Ring r = track.Ring;
            int i = r.Head;
            r.T[i] = now;
            r.X[i] = pos.x; r.Y[i] = pos.y; r.Z[i] = pos.z;
            r.Spd[i] = speed;
            r.Vy[i] = velocity.y;
            r.InX[i] = input.x; r.InY[i] = input.y;
            r.LeadDist[i] = leaderDistance;
            r.LeadSpd[i] = leaderSpeed;
            r.Pose[i] = pose;
            r.Flags[i] = sb.ToString();
            r.Owner[i] = owner;
            r.Gen[i] = generation;
            r.Stage[i] = track.Probe.Active ? track.Probe.Stage : (track.Mission.Active ? "route" : string.Empty);
            r.State[i] = StateName(player);
            r.Edge[i] = track.Probe.Active ? track.Probe.EdgeId : track.Mission.EdgeId;
            r.Head = (r.Head + 1) % RingSize;
            if (r.Count < RingSize) r.Count++;

            UpdateAttempt(track, now, speed);
            UpdateHandoff(track, now);
            DetectAnomalies(track, now, speed, leaderDistance, combat, command);
            UpdateRejoin(track, now, leaderDistance);
            ProcessDumps(track, now);
            if (now >= track.NextZeroSummaryAt)
            {
                EmitZeroSummary(track, ZeroSummaryInterval);
                track.NextZeroSummaryAt = now + ZeroSummaryInterval;
            }
            if (DiagnosticLevels.Current >= DiagnosticDetail.Trace && now >= track.NextTraceAt)
            {
                track.NextTraceAt = now + 1f;
                if (WriterActive)
                    V2Log.Event("motion.trace", bot, new { samples = Columns(track, now - 1f, now, now) });
            }
        }

        private static void UpdateAttempt(Track track, float now, float speed)
        {
            var probe = track.Probe;
            var mission = track.Mission;
            // Pre-probe approach time: the route mission already targets an edge, but no probe yet.
            if (mission.Active && !probe.Active)
            {
                if (mission.EdgeId != track.LastMissionEdge)
                {
                    track.LastMissionEdge = mission.EdgeId;
                    track.MissionEdgeSince = now;
                }
            }
            if (!probe.Active || probe.AttemptId <= 0)
                return;
            AttemptRecord record = track.Attempt;
            if (record == null || record.AttemptId != probe.AttemptId)
            {
                record = new AttemptRecord
                {
                    AttemptId = probe.AttemptId, EdgeId = probe.EdgeId, Kind = probe.Kind,
                    StartAt = probe.RequestedAt > 0f ? probe.RequestedAt : now, LastSampleAt = now
                };
                if (track.MissionEdgeSince >= 0f && track.LastMissionEdge == probe.EdgeId)
                    record.PreProbeApproachSeconds = Mathf.Max(0f, record.StartAt - track.MissionEdgeSince);
                track.Attempt = record;
                if (track.Rejoin != null) EndRejoin(track, now, "nextAttempt", Latest(track.Ring, track.Ring.LeadDist));
            }
            float dt = Mathf.Clamp(now - record.LastSampleAt, 0f, 0.25f);
            record.LastSampleAt = now;
            string stage = probe.Stage ?? string.Empty;
            record.StageSeconds.TryGetValue(stage, out float seconds);
            record.StageSeconds[stage] = seconds + dt;
            if (!string.Equals(stage, record.LastStage, StringComparison.Ordinal))
            {
                record.StageOrder.Add(stage);
                record.LastStage = stage;
            }
            if (track.ZeroActive) record.ZeroInputSeconds += dt;
        }

        private static void UpdateHandoff(Track track, float now)
        {
            Handoff h = track.PendingHandoff;
            if (h == null || h.Emitted || now < h.At + HandoffMeasureWindow) return;
            h.Emitted = true;
            track.PendingHandoff = null;
            h.SpeedAfter = AverageSpeed(track, h.At, h.At + HandoffMeasureWindow);
            if (!WriterActive) return;
            V2Log.Event("motion.handoff", track.Bot, new
            {
                from = h.From,
                to = h.To,
                fromGeneration = h.FromGen,
                toGeneration = h.ToGen,
                reason = h.Reason,
                speedBefore = Round(h.SpeedBefore, 2),
                speedAfter = Round(h.SpeedAfter, 2),
                speedDropRatio = h.SpeedBefore > 0.3f ? Round(1f - h.SpeedAfter / h.SpeedBefore, 2) : 0d,
                leaderDistance = Round(h.LeaderDistance, 2),
                leaderSpeed = Round(h.LeaderSpeed, 2)
            });
        }

        private static void DetectAnomalies(Track track, float now, float speed, float leaderDistance, bool combat, bool command)
        {
            // A) Sudden brake: fast 0.2-0.45s ago, now much slower, and not simply arriving at an idle leader.
            float before = MaxSpeed(track, now - 0.45f, now - 0.2f);
            // RC162: settling near a stopped leader (inside PIT's 12 m radius) is an arrival, not a brake.
            bool arriving = leaderDistance >= 0f && (leaderDistance < 3f || (leaderDistance < 12f && leaderSpeed < 0.3f));
            if (before >= 1.6f && speed < before * 0.35f && speed < 1.0f && !arriving &&
                now - track.LastBrakeAt > BrakeCooldown)
            {
                track.LastBrakeAt = now;
                if (track.Attempt != null) track.Attempt.Brakes++;
                QueueDump(track, "brake", now, 0, combat, command, before, speed);
            }

            // B) Standing still while the leader keeps moving away.
            float leadAvg = AverageLeaderSpeed(track, now - 0.5f, now);
            float botAvg = AverageSpeed(track, now - 0.5f, now);
            bool stuckNow = leadAvg > 1.0f && leaderDistance > 3f && botAvg < 0.2f;
            if (stuckNow)
            {
                if (track.StuckSince < 0f) track.StuckSince = now;
                track.MovingSince = -1f;
                if (!track.StuckEpisode && now - track.StuckSince >= 0.5f)
                {
                    track.StuckEpisode = true;
                    track.StuckEpisodeId = ++stallEpisodeSerial;
                    track.StuckEpisodeStart = track.StuckSince;
                    track.EpisodeZeroWriters.Clear();
                    track.EpisodeStopWriters.Clear();
                    if (track.Attempt != null) track.Attempt.Stalls++;
                    QueueDump(track, "stuckWhileLeaderMoves", now, track.StuckEpisodeId, combat, command, botAvg, speed);
                }
            }
            else
            {
                track.StuckSince = -1f;
                if (track.StuckEpisode)
                {
                    bool moving = botAvg > 0.6f;
                    if (moving)
                    {
                        if (track.MovingSince < 0f) track.MovingSince = now;
                    }
                    bool leaderStopped = leadAvg < 0.3f;
                    if ((moving && now - track.MovingSince >= 0.3f) || leaderStopped || leaderDistance <= 3f)
                        EndStuckEpisode(track, now, moving ? "botMoving" : (leaderStopped ? "leaderStopped" : "caughtUp"));
                }
            }
        }

        private static void EndStuckEpisode(Track track, float now, string endReason)
        {
            track.StuckEpisode = false;
            track.MovingSince = -1f;
            if (!WriterActive) return;
            V2Log.Event("motion.stallEnd", track.Bot, new
            {
                episodeId = track.StuckEpisodeId,
                durationSeconds = Round(now - track.StuckEpisodeStart, 2),
                endReason,
                zeroInputWriters = TopN(track.EpisodeZeroWriters, 4),
                stopWriters = TopN(track.EpisodeStopWriters, 4),
                ownerAtEnd = track.Owner
            });
        }

        private static void QueueDump(Track track, string kind, float now, int episodeId, bool combat, bool command,
            float referenceSpeed, float speed)
        {
            if (!WriterActive) return;
            track.Dumps.Add(new PendingDump
            {
                Kind = kind,
                DetectAt = now,
                EpisodeId = episodeId,
                Attribution = BuildAttribution(track, now, combat, command, referenceSpeed, speed)
            });
        }

        private static void ProcessDumps(Track track, float now)
        {
            if (track.Dumps.Count == 0) return;
            for (int k = track.Dumps.Count - 1; k >= 0; k--)
            {
                PendingDump dump = track.Dumps[k];
                if (now < dump.DetectAt + StallPostWindow) continue;
                track.Dumps.RemoveAt(k);
                if (!WriterActive) continue;
                V2Log.Event("motion.stall", track.Bot, new
                {
                    kind = dump.Kind,
                    episodeId = dump.EpisodeId,
                    detectedAt = Round(dump.DetectAt, 3),
                    attribution = dump.Attribution,
                    samples = Columns(track, dump.DetectAt - StallPreWindow, dump.DetectAt + StallPostWindow, dump.DetectAt)
                });
            }
        }

        private static void UpdateRejoin(Track track, float now, float leaderDistance)
        {
            RejoinWatch w = track.Rejoin;
            if (w == null) return;
            float speed = AverageSpeed(track, now - 0.3f, now);
            w.MinSpeed = Mathf.Min(w.MinSpeed, speed);
            w.LeaderSpeedSum += leaderSpeed;
            w.Samples++;
            if (track.ZeroActive)
                Increment(w.ZeroWriters, ZeroKey(track), SampleInterval);
            if (speed >= 1.0f)
                EndRejoin(track, now, "moving", leaderDistance);
            else if (leaderDistance >= 0f && leaderDistance < 3f && leaderSpeed < 0.5f)
                EndRejoin(track, now, "arrivedNearLeader", leaderDistance);
            else if (now - w.StartAt > RejoinTimeout)
                EndRejoin(track, now, "timeout", leaderDistance);
        }

        private static void EndRejoin(Track track, float now, string outcome, float leaderDistance)
        {
            RejoinWatch w = track.Rejoin;
            track.Rejoin = null;
            if (w == null || !WriterActive) return;
            V2Log.Event("traversal.rejoin", track.Bot, new
            {
                attemptId = w.AttemptId,
                edgeId = w.EdgeId,
                kind = w.Kind,
                attemptSuccess = w.Success,
                outcome,
                latencySeconds = Round(now - w.StartAt, 2),
                minSpeed = Round(w.MinSpeed == float.MaxValue ? 0f : w.MinSpeed, 2),
                leaderDistanceStart = Round(w.LeaderDistanceStart, 2),
                leaderDistanceEnd = Round(leaderDistance, 2),
                leaderSpeedAvg = Round(w.Samples > 0 ? w.LeaderSpeedSum / w.Samples : 0f, 2),
                ownerAtEnd = track.Owner,
                zeroInputWriters = TopN(w.ZeroWriters, 3),
                stopWriters = TopN(w.StopWriters, 3)
            });
        }

        private static void FlushTrack(Track track, string reason)
        {
            float now = Time.time;
            CloseZeroStreak(track, now);
            if (track.StuckEpisode) EndStuckEpisode(track, now, reason);
            if (track.Rejoin != null) EndRejoin(track, now, reason, Latest(track.Ring, track.Ring.LeadDist));
            EmitZeroSummary(track, -1f);
        }

        // ------------------------------------------------------------------ zero input

        private static void CloseZeroStreak(Track track, float now)
        {
            if (!track.ZeroActive) return;
            track.ZeroActive = false;
            float duration = Mathf.Max(track.ZeroLast - track.ZeroStart, Time.deltaTime);
            string key = ZeroKey(track);
            Increment(track.ZeroSummarySeconds, key, duration);
            Increment(track.ZeroSummaryCount, key);
            if (track.StuckEpisode) Increment(track.EpisodeZeroWriters, key, duration);
            if (duration < ZeroStreakMinEmitSeconds || !WriterActive) return;
            V2Log.Event("motion.zeroInput", track.Bot, new
            {
                site = track.ZeroSite,
                partnerSite = track.ZeroSiteAlt,
                operation = track.ZeroOperation,
                stack = track.ZeroStack,
                startedAt = Round(track.ZeroStart, 3),
                durationSeconds = Round(duration, 3),
                frames = track.ZeroFrames,
                owner = track.Owner,
                generation = track.Generation,
                stage = track.Probe.Active ? track.Probe.Stage : (track.Mission.Active ? "route" : string.Empty),
                edgeId = track.Probe.Active ? track.Probe.EdgeId : track.Mission.EdgeId,
                leaderDistance = Round(Latest(track.Ring, track.Ring.LeadDist), 2),
                leaderSpeed = Round(leaderSpeed, 2)
            });
        }

        private static void EmitZeroSummary(Track track, float window)
        {
            if (track.ZeroSummarySeconds.Count == 0) return;
            if (WriterActive)
            {
                var entries = new List<object>();
                var ordered = new List<KeyValuePair<string, float>>(track.ZeroSummarySeconds);
                ordered.Sort((a, b) => b.Value.CompareTo(a.Value));
                for (int i = 0; i < ordered.Count && i < 10; i++)
                {
                    track.ZeroSummaryCount.TryGetValue(ordered[i].Key, out int count);
                    entries.Add(new { writer = ordered[i].Key, seconds = Round(ordered[i].Value, 2), streaks = count });
                }
                V2Log.Event("motion.zeroInputSummary", track.Bot, new
                {
                    windowSeconds = window,
                    entries
                });
            }
            track.ZeroSummarySeconds.Clear();
            track.ZeroSummaryCount.Clear();
        }

        private static string ZeroKey(Track track) => (track.ZeroSite ?? "?") + " | " + Top(track.ZeroStack);

        // ------------------------------------------------------------------ attribution

        private static object BuildAttribution(Track track, float now, bool combat, bool command, float referenceSpeed, float speed)
        {
            Handoff h = track.LastHandoff;
            var probe = track.Probe;
            var mission = track.Mission;
            int i = track.Ring.Count > 0 ? track.Ring.IndexAgo(0) : 0;
            return new
            {
                owner = track.Owner,
                generation = track.Generation,
                ownerAgeSeconds = Round(now - track.OwnerSince, 2),
                lastHandoff = h == null ? null : new
                {
                    from = h.From, to = h.To, reason = h.Reason,
                    ageSeconds = Round(now - h.At, 2),
                    speedBefore = Round(h.SpeedBefore, 2),
                    speedAfter = Round(h.SpeedAfter, 2)
                },
                probe = probe.Active ? new
                {
                    attemptId = probe.AttemptId, edgeId = probe.EdgeId, kind = probe.Kind,
                    stage = probe.Stage, stageAgeSeconds = Round(probe.StageAge, 2)
                } : null,
                mission = mission.Active ? new
                {
                    missionId = mission.MissionId, step = mission.StepIndex, steps = mission.StepCount,
                    edgeId = mission.EdgeId, kind = mission.Kind, portalWaiting = mission.PortalWaiting
                } : null,
                zeroInput = track.ZeroActive ? new
                {
                    site = track.ZeroSite, operation = track.ZeroOperation, stack = track.ZeroStack,
                    streakSeconds = Round(now - track.ZeroStart, 2)
                } : null,
                lastNonZeroInput = track.LastNonZeroAt < 0f ? null : new
                {
                    site = track.LastNonZeroSite, magnitude = Round(track.LastNonZeroMagnitude, 2),
                    ageSeconds = Round(now - track.LastNonZeroAt, 2)
                },
                lastStop = track.LastStopAt < 0f ? null : new
                {
                    writeKind = track.LastStopKind, admitted = track.LastStopAdmitted, stack = track.LastStopStack,
                    ageSeconds = Round(now - track.LastStopAt, 2)
                },
                mover = new { hasPath = track.MoverHasPath, moving = track.MoverMoving, pause = track.MoverPause },
                combat,
                playerCommand = command,
                referenceSpeed = Round(referenceSpeed, 2),
                speed = Round(speed, 2),
                leaderDistance = Round(track.Ring.LeadDist[i], 2),
                leaderSpeed = Round(leaderSpeed, 2),
                pose = Round(track.Ring.Pose[i], 2),
                state = track.Ring.State[i],
                body = BodyAt(track.Bot)   // RC173d
            };
        }

        /// <summary>
        /// RC173d: what the body was doing at a stall (raid 20261118-230254: followers in Sprint at 0.3 - 0.9 m/s for 12 s
        /// with no stop and no BT write; the log could not say why): aiming, the mover's own block / no-sprint, the angle
        /// between the look and the planar velocity, and the nearest other living body. Read only; null on any failure.
        /// </summary>
        internal static object BodyAt(BotOwner bot)
        {
            try
            {
                Player p = bot?.GetPlayer;
                if (p == null) return null;
                bool aiming = p.HandsController is Player.FirearmController fc && fc.IsAiming;
                Vector3 v = p.Velocity; v.y = 0f;
                Vector3 look = bot.LookDirection; look.y = 0f;
                float lookVsMove = v.sqrMagnitude > 0.04f && look.sqrMagnitude > 1e-4f ? Vector3.Angle(look, v) : -1f;
                float nearest = -1f;
                var players = Comfort.Common.Singleton<GameWorld>.Instance?.AllAlivePlayersList;
                if (players != null)
                    foreach (Player o in players)
                    {
                        if (o == null || o == p) continue;
                        float d = Vector3.Distance(o.Position, p.Position);
                        if (nearest < 0f || d < nearest) nearest = d;
                    }
                return new
                {
                    aiming,
                    moverBlocked = bot.Mover != null && bot.Mover.Blocked,
                    noSprint = bot.Mover != null && bot.Mover.NoSprint,
                    lookVsMoveDeg = Round(lookVsMove, 0),
                    nearestBody = Round(nearest, 2)
                };
            }
            catch { return null; }
        }

        private static string CaptureStackThrottled(Track track, float now)
        {
            if (now < track.NextStackAt) return track.LastStack;
            track.NextStackAt = now + StackCaptureMinInterval;
            track.LastStack = CaptureStack();
            return track.LastStack;
        }

        // Compact "Type.Method < Caller < ..." chain of mod/EFT frames, skipping telemetry,
        // backend adapters and Harmony plumbing. BT method names encode their rule, so the
        // first frames identify which decision wrote the zero input or stop.
        private static string CaptureStack()
        {
            try
            {
                var trace = new StackTrace(2, false);
                var sb = new StringBuilder(160);
                int kept = 0, eftKept = 0;
                for (int f = 0; f < trace.FrameCount && kept < 6; f++)
                {
                    var method = trace.GetFrame(f)?.GetMethod();
                    Type type = method?.DeclaringType;
                    if (method == null || type == null) continue;
                    while (type.DeclaringType != null && type.Name.IndexOf('<') >= 0) type = type.DeclaringType;
                    string ns = type.Namespace ?? string.Empty;
                    string name = type.Name;
                    if (name == "MotionTelemetry" || name == "FollowerControlBackend" || name == "CrowdWriteGuard" ||   // RC191
                        name == "FollowerMovementWriterAuthorityPatch" ||
                        (name == "FollowerMovementWriterAuthority" && method.Name.StartsWith("TryCommit", StringComparison.Ordinal)))
                        continue;
                    bool mod = ns.StartsWith("BotTraversal", StringComparison.Ordinal) ||
                               ns.StartsWith("pitTeam", StringComparison.Ordinal) ||
                               ns.StartsWith("SAIN", StringComparison.Ordinal) ||
                               ns.StartsWith("Orbit", StringComparison.Ordinal) ||
                               ns.StartsWith("DrakiaXYZ", StringComparison.Ordinal);
                    bool eft = !mod && (ns.StartsWith("EFT", StringComparison.Ordinal) || ns.Length == 0) &&
                               !name.StartsWith("DMD", StringComparison.Ordinal) && eftKept < 2;
                    if (!mod && !eft) continue;
                    if (eft) eftKept++;
                    if (kept > 0) sb.Append(" < ");
                    string methodName = method.Name;
                    int lt = methodName.IndexOf('<');
                    int gt = methodName.IndexOf('>');
                    if (lt >= 0 && gt > lt) methodName = methodName.Substring(lt + 1, gt - lt - 1) + "~lambda";
                    sb.Append(name).Append('.').Append(methodName);
                    kept++;
                }
                return sb.ToString();
            }
            catch
            {
                return "stackUnavailable";
            }
        }

        private static string Top(string stack)
        {
            if (string.IsNullOrEmpty(stack)) return "?";
            int cut = stack.IndexOf(" < ", StringComparison.Ordinal);
            if (cut < 0) return stack;
            int second = stack.IndexOf(" < ", cut + 3, StringComparison.Ordinal);
            return second < 0 ? stack : stack.Substring(0, second);
        }

        private static bool IsStopKind(string writeKind)
        {
            return string.Equals(writeKind, "BotOwner.StopMove", StringComparison.Ordinal) ||
                   string.Equals(writeKind, "BotMover.Stop", StringComparison.Ordinal) ||
                   string.Equals(writeKind, "BotMover.Pause=True", StringComparison.Ordinal);
        }

        // ------------------------------------------------------------------ ring helpers

        private static object Columns(Track track, float from, float to, float origin)
        {
            Ring r = track.Ring;
            var t = new List<double>(); var x = new List<double>(); var y = new List<double>(); var z = new List<double>();
            var spd = new List<double>(); var vy = new List<double>(); var ix = new List<double>(); var iy = new List<double>();
            var ld = new List<double>(); var ls = new List<double>(); var pose = new List<double>();
            var flags = new List<string>(); var owner = new List<string>(); var gen = new List<long>();
            var stage = new List<string>(); var state = new List<string>(); var edge = new List<int>();
            for (int ago = r.Count - 1; ago >= 0; ago--)
            {
                int i = r.IndexAgo(ago);
                if (r.T[i] < from || r.T[i] > to) continue;
                t.Add(Round(r.T[i] - origin, 2));
                x.Add(Round(r.X[i], 2)); y.Add(Round(r.Y[i], 2)); z.Add(Round(r.Z[i], 2));
                spd.Add(Round(r.Spd[i], 2)); vy.Add(Round(r.Vy[i], 2));
                ix.Add(Round(r.InX[i], 2)); iy.Add(Round(r.InY[i], 2));
                ld.Add(Round(r.LeadDist[i], 2)); ls.Add(Round(r.LeadSpd[i], 2)); pose.Add(Round(r.Pose[i], 2));
                flags.Add(r.Flags[i]); owner.Add(r.Owner[i]); gen.Add(r.Gen[i]);
                stage.Add(r.Stage[i]); state.Add(r.State[i]); edge.Add(r.Edge[i]);
            }
            return new
            {
                origin = Round(origin, 3),
                hz = 1f / SampleInterval,
                flagLegend = "G=grounded S=sprint P=moverPath M=moverMoving H=moverPaused Z=btZeroInput W=portalWait C=combat K=playerCommand",
                t, x, y, z, spd, vy, ix, iy, leaderDist = ld, leaderSpd = ls, pose, flags, owner, gen, stage, state, edge
            };
        }

        private static float AverageSpeed(Track track, float from, float to)
        {
            Ring r = track.Ring;
            float sum = 0f; int n = 0;
            for (int ago = 0; ago < r.Count; ago++)
            {
                int i = r.IndexAgo(ago);
                if (r.T[i] > to) continue;
                if (r.T[i] < from) break;
                sum += r.Spd[i]; n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        private static float AverageLeaderSpeed(Track track, float from, float to)
        {
            Ring r = track.Ring;
            float sum = 0f; int n = 0;
            for (int ago = 0; ago < r.Count; ago++)
            {
                int i = r.IndexAgo(ago);
                if (r.T[i] > to) continue;
                if (r.T[i] < from) break;
                sum += r.LeadSpd[i]; n++;
            }
            return n > 0 ? sum / n : 0f;
        }

        private static float MaxSpeed(Track track, float from, float to)
        {
            Ring r = track.Ring;
            float max = 0f;
            for (int ago = 0; ago < r.Count; ago++)
            {
                int i = r.IndexAgo(ago);
                if (r.T[i] > to) continue;
                if (r.T[i] < from) break;
                if (r.Spd[i] > max) max = r.Spd[i];
            }
            return max;
        }

        private static float Latest(Ring r, float[] column) => r.Count > 0 ? column[r.IndexAgo(0)] : 0f;

        private static string StateName(Player player)
        {
            try
            {
                int key = (int)player.CurrentStateName;
                if (!StateNames.TryGetValue(key, out string name))
                {
                    name = player.CurrentStateName.ToString();
                    StateNames[key] = name;
                }
                return name;
            }
            catch
            {
                return "?";
            }
        }

        private static float PlanarDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static double Round(float value, int digits)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return -1d;
            return Math.Round(value, digits);
        }

        private static void Increment(Dictionary<string, float> map, string key, float amount)
        {
            map.TryGetValue(key, out float value);
            map[key] = value + amount;
        }

        private static void Increment(Dictionary<string, int> map, string key)
        {
            map.TryGetValue(key, out int value);
            map[key] = value + 1;
        }

        private static object TopN(Dictionary<string, float> map, int n)
        {
            var list = new List<KeyValuePair<string, float>>(map);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var result = new List<object>();
            for (int i = 0; i < list.Count && i < n; i++)
                result.Add(new { writer = list[i].Key, seconds = Round(list[i].Value, 2) });
            return result;
        }

        private static object TopN(Dictionary<string, int> map, int n)
        {
            var list = new List<KeyValuePair<string, int>>(map);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            var result = new List<object>();
            for (int i = 0; i < list.Count && i < n; i++)
                result.Add(new { writer = list[i].Key, count = list[i].Value });
            return result;
        }
    }
}
