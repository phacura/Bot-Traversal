#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.Core;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Crowd
{
    internal enum YieldMode { Off = 0, PlayerOnly = 1, PlayerAndFollowers = 2 }

    /// <summary>
    /// RC165 collision yield host (PassThrough OFF). Every 0.1 s it checks idle followers against the
    /// player and (optionally) the other followers with <see cref="YieldPolicy"/>. A follower that must
    /// give way searches the NavMesh around it (RC165d): rings at the configured distance, 1.2, 1.8, 2.5
    /// and 3.5 m, 16 directions each; a spot needs a NavMesh path of at most 5 m and is scored by
    /// <see cref="YieldPolicy.ScoreSpot"/> (outside the threat's path, away from it, unoccupied and not
    /// reserved by another yielding follower). The nearest ring with a valid spot wins.
    ///
    /// Movement: per-frame Player.Move input toward the next corner of that NavMesh path, under the
    /// ordinary Follow writer scope (TryEnterFollowPhysicalMotion + TryCommitNativePlayerMove). No new
    /// owner, stop or zero input. A follower walking its yield path counts as a moving body, so a teammate
    /// standing in its way is asked to yield in turn (a queue in a narrow lane shuffles back from the end).
    /// It ends on arrival, timeout, no progress, the native mover starting, or the follower becoming busy.
    /// Moving followers are left to EFT's own BotLocalAvoidance, which stays active when PassThrough is off.
    /// </summary>
    internal static class YieldController
    {
        private const float EvaluateInterval = 0.1f;
        private const float BaseYieldSeconds = 1.2f;
        private const float YieldSecondsPerMetre = 0.9f;
        private const float MaxYieldSecondsCap = 6f;
        private const float CornerReachedMetres = 0.3f;
        private const int MaxPathCalculationsPerSearch = 24;
        private const int MaxPathCalculationsPerRing = 8;
        private const float ArriveMetres = 0.2f;
        private const float ProgressCheckSeconds = 1.0f;   // RC165d: a teammate ahead may still be stepping away
        private const float MinProgressMetres = 0.05f;
        private const float BodyRadius = 0.35f;
        private const float OccupiedMetres = 0.7f;
        private const float MaxSpotHeight = 1.0f;
        private const float PlayerBlockedSpeed = 0.3f;
        private const float PlayerBlockedReportSeconds = 1.0f;
        /// <summary>
        /// RC165b safeguard: if the mover target speed is below walking speed (legacy entry alignment can
        /// leave it at 0), raise it while yielding. RC165c showed the post-traversal yield failure was not
        /// speed (target stayed 1.0) but the legacy idle-input closer; this guard stays as a cheap safety.
        /// </summary>
        private const float YieldMoveSpeed = 0.6f;
        private const float NoProgressBackoffSeconds = 6f;

        private sealed class Active
        {
            internal BotOwner Bot;
            internal Vector3 Start, Target, LastPos;
            internal float StartedAt, LastProgressAt;
            internal string Other, Reason;
            internal int Side, Frames;
            internal float Distance;
            internal float SpeedAtStart, DestSpeedAtStart;
            internal bool SpeedRaised;
            internal Vector3[] Corners;
            internal int CornerIndex;
            internal float PathLength, MaxSeconds;
            internal bool FromPlayer, StoppedMover;
            internal float NextReplanCheckAt;
        }

        private struct Candidate
        {
            public Vector3 Point;
            public float PreCost;
        }

        private static readonly NavMeshPath SearchPath = new NavMeshPath();
        private static float[] pathXs = new float[32], pathZs = new float[32];
        private const float ReplanCheckSeconds = 0.25f;
        private static readonly List<Candidate> RingCandidates = new List<Candidate>(32);
        private static readonly Dictionary<string, int> RejectCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        private sealed class Memory
        {
            internal float LastYieldAt = -100f, LastDirAt = -100f, BlockedUntil = -100f;
            internal float LastDirX, LastDirZ;
        }

        private struct Participant
        {
            public BotOwner Bot;
            public Player Player;
            public YieldPolicy.Body Body;
            public bool Hold;
            public string Why;
            public Vector3 Position;
        }

        private static readonly Dictionary<string, Active> Yielding = new Dictionary<string, Active>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Memory> Memories = new Dictionary<string, Memory>(StringComparer.Ordinal);
        private static readonly List<string> Ended = new List<string>();
        private static readonly List<Participant> Bodies = new List<Participant>();
        private static float nextEvaluateAt;
        private static float playerBlockedSince = -1f;

        // RC165f: every body contact between a follower and the player is recorded with the reason the
        // follower did not (or could not) yield, so each remaining bump has a cause in the log.
        private const float ContactEnterMetres = 0.75f, ContactExitMetres = 0.85f, ContactReportSeconds = 0.2f;
        private sealed class Contact
        {
            internal float Since, MinDistance = float.MaxValue, PlayerSpeedMax;
            internal bool Yielded;
            internal string FirstState, FirstPriority;
            internal BotOwner Bot;
        }
        private static readonly Dictionary<string, Contact> Contacts = new Dictionary<string, Contact>(StringComparer.Ordinal);
        private static readonly List<string> ContactEnded = new List<string>();
        private static string playerBlocker;
        private static bool playerBlockerYielded;
        private static string playerBlockerWhy;

        internal static int Starts { get; private set; }

        internal static bool IsYielding(BotOwner bot) =>
            bot != null && Yielding.Count > 0 && Yielding.ContainsKey(bot.ProfileId ?? string.Empty);

        internal static void Reset()
        {
            Yielding.Clear();
            Memories.Clear();
            Bodies.Clear();
            Contacts.Clear();
            nextEvaluateAt = 0f;
            playerBlockedSince = -1f;
            Starts = 0;
        }

        internal static void Tick(List<BotOwner> followers, Player player, YieldMode mode, float distance, bool passThrough)
        {
            if (mode == YieldMode.Off || passThrough || player == null || player.HealthController?.IsAlive != true)
            {
                EndAll(passThrough ? "passThroughOn" : "disabled");
                playerBlockedSince = -1f;
                return;
            }
            float now = Time.time;
            DriveActive(now);
            if (now >= nextEvaluateAt)
            {
                nextEvaluateAt = now + EvaluateInterval;
                CollectBodies(followers, player);
                EvaluateNew(now, mode, distance);
                TrackPlayerBlocked(player, now);
                TrackContacts(now);
            }
        }

        // ---------------- evaluation ----------------

        private static void CollectBodies(List<BotOwner> followers, Player player)
        {
            Bodies.Clear();
            Vector3 pv = player.Velocity;
            // RC165d: a player pressing into a blocked lane barely moves, so use the intended direction.
            if (new Vector2(pv.x, pv.z).magnitude < PlayerBlockedSpeed && TryGetPlayerIntent(player, out Vector3 intent))
                pv = intent * 1.2f;
            Bodies.Add(new Participant
            {
                Player = player,
                Position = player.Position,
                Body = new YieldPolicy.Body
                {
                    Id = int.MinValue, X = player.Position.x, Z = player.Position.z, VX = pv.x, VZ = pv.z,
                    Radius = BodyRadius, Priority = YieldPriority.Player, CanYield = false, IsPlayer = true
                }
            });
            if (followers == null) return;
            for (int i = 0; i < followers.Count; i++)
            {
                BotOwner bot = followers[i];
                Player p = bot?.GetPlayer;
                if (p == null || string.IsNullOrEmpty(bot.ProfileId)) continue;
                Vector3 v = p.Velocity;
                float speed = new Vector2(v.x, v.z).magnitude;
                YieldPriority priority = Runtime.YieldPriorityOf(bot, speed);
                // RC165d: a follower walking its yield path has right of way along it, and while a
                // teammate blocks it its intended direction stands in for velocity, so the teammate in
                // the way is asked to yield in turn (chain yield in a narrow lane).
                if (Yielding.TryGetValue(bot.ProfileId, out Active walking))
                {
                    if ((int)priority > (int)YieldPriority.Moving) priority = YieldPriority.Moving;
                    if (speed < YieldPolicy.MovingSpeed)
                    {
                        Vector3 corner = walking.Corners != null && walking.Corners.Length > 0
                            ? walking.Corners[Mathf.Clamp(walking.CornerIndex, 0, walking.Corners.Length - 1)] : walking.Target;
                        Vector3 want = corner - bot.Position;
                        want.y = 0f;
                        if (want.sqrMagnitude > 1e-4f) v = want.normalized * 1.2f;
                    }
                }
                bool eligible = Runtime.YieldEligibility(bot, out bool hold, out string why);
                Bodies.Add(new Participant
                {
                    Bot = bot,
                    Player = p,
                    Position = bot.Position,
                    Hold = hold,
                    Why = why,
                    Body = new YieldPolicy.Body
                    {
                        Id = StableId(bot.ProfileId), X = bot.Position.x, Z = bot.Position.z, VX = v.x, VZ = v.z,
                        Radius = BodyRadius, Priority = priority,
                        // RC165e: a follower moving under ordinary Follow may also yield (to the player only,
                        // see EvaluateNew); EFT's BotLocalAvoidance never considers the player.
                        CanYield = eligible && !Yielding.ContainsKey(bot.ProfileId) &&
                                   (priority == YieldPriority.Stationary || priority == YieldPriority.Moving),
                        IsPlayer = false
                    }
                });
            }
        }

        private static void EvaluateNew(float now, YieldMode mode, float distance)
        {
            for (int i = 1; i < Bodies.Count; i++)
            {
                Participant self = Bodies[i];
                if (!self.Body.CanYield || IsYielding(self.Bot)) continue;
                Memory memory = GetMemory(self.Bot.ProfileId);
                if (now < memory.BlockedUntil) continue;
                for (int j = 0; j < Bodies.Count; j++)
                {
                    if (j == i) continue;
                    Participant other = Bodies[j];
                    if (mode == YieldMode.PlayerOnly && !other.Body.IsPlayer) continue;
                    if (self.Body.Priority == YieldPriority.Moving && !other.Body.IsPlayer) continue;
                    if (Mathf.Abs(other.Position.y - self.Position.y) > 1.5f) continue;
                    var decision = YieldPolicy.Decide(new YieldPolicy.Input
                    {
                        Self = self.Body, Other = other.Body, Now = now,
                        LastYieldAt = memory.LastYieldAt, LastDirX = memory.LastDirX, LastDirZ = memory.LastDirZ, LastDirAt = memory.LastDirAt,
                        HoldCommand = self.Hold, Distance = distance
                    });
                    if (!decision.Yield) continue;
                    // RC165e: a follower that is itself moving (PIT catching up) yields only when it actually
                    // touches the player or the player is coming at it; its own approach to a standing player
                    // ends at PIT's follow distance and must not turn every catch-up into a stop-and-yield.
                    if (self.Body.Priority == YieldPriority.Moving && decision.Reason != "contact" &&
                        !PlayerComingAt(self.Body, other.Body) && !YieldPolicy.AboutToBump(self.Body, other.Body)) continue;
                    if (TryStart(self, other, decision, memory, now)) break;
                }
            }
        }

        private static bool TryStart(Participant self, Participant other, YieldPolicy.Decision decision, Memory memory, float now)
        {
            Vector3 from = self.Position;
            if (!NavMesh.SamplePosition(from, out NavMeshHit selfHit, 0.6f, NavMesh.AllAreas))
            {
                Skip(self, other, decision, "selfOffNavMesh", now, memory);
                return false;
            }
            Vector3 center = selfHit.position;
            Vector3 threat = other.Position;
            float tvx = other.Body.VX, tvz = other.Body.VZ;
            float tSpeed = Mathf.Sqrt(tvx * tvx + tvz * tvz);
            bool threatMoving = tSpeed >= YieldPolicy.MovingSpeed;
            float tdx = threatMoving ? tvx / tSpeed : 0f, tdz = threatMoving ? tvz / tSpeed : 0f;
            Vector3 away = new Vector3(from.x - threat.x, 0f, from.z - threat.z);
            if (away.sqrMagnitude < 1e-4f) away = threatMoving ? new Vector3(tdx, 0f, tdz) : Vector3.forward;
            away.Normalize();
            bool hasLastDir = now - memory.LastDirAt < YieldPolicy.SideMemorySeconds;

            RejectCounts.Clear();
            int pathCalcs = 0;
            bool found = false;
            Vector3 bestPoint = default;
            Vector3[] bestCorners = null;
            float bestCost = float.MaxValue, bestLength = 0f;
            int rings = self.Hold ? 1 : 1 + YieldPolicy.OuterRings.Length;
            for (int ring = 0; ring < rings && !found; ring++)
            {
                float radius = ring == 0 ? decision.Distance : YieldPolicy.OuterRings[ring - 1];
                if (ring > 0 && radius <= decision.Distance + 0.05f) continue;
                RingCandidates.Clear();
                for (int k = 0; k < YieldPolicy.RingDirections; k++)
                {
                    Vector3 dir = Quaternion.Euler(0f, k * (360f / YieldPolicy.RingDirections), 0f) * away;
                    if (!NavMesh.SamplePosition(center + dir * radius, out NavMeshHit hit, 0.5f, NavMesh.AllAreas)) { Count("offNavMesh"); continue; }
                    Vector3 point = hit.position;
                    if (Mathf.Abs(point.y - center.y) > MaxSpotHeight) { Count("heightChange"); continue; }
                    if (new Vector2(point.x - center.x, point.z - center.z).magnitude < 0.4f) { Count("tooNear"); continue; }
                    if (Runtime.IsInsideTraversalLane(point)) { Count("traversalLane"); continue; }
                    float straight = Vector3.Distance(center, point);
                    var spot = Spot(from, threat, tdx, tdz, threatMoving, tSpeed, other.Body.IsPlayer, point, straight, NearestOther(point, self.Bot), memory, hasLastDir);
                    if (!YieldPolicy.ScoreSpot(spot, out float preCost, out string reject)) { Count(reject); continue; }
                    RingCandidates.Add(new Candidate { Point = point, PreCost = preCost });
                }
                RingCandidates.Sort((a, b) => a.PreCost.CompareTo(b.PreCost));
                int tried = 0;
                foreach (var c in RingCandidates)
                {
                    if (tried >= MaxPathCalculationsPerRing || pathCalcs >= MaxPathCalculationsPerSearch) break;
                    if (c.PreCost >= bestCost) break;
                    tried++; pathCalcs++;
                    if (!NavMesh.CalculatePath(center, c.Point, NavMesh.AllAreas, SearchPath) || SearchPath.status != NavMeshPathStatus.PathComplete)
                    { Count("noPath"); continue; }
                    Vector3[] corners = SearchPath.corners;
                    float length = PathLength(corners);
                    // RC165e: the whole path, not only the spot, must keep clear of the player (and the threat).
                    if (!PathClear(corners, PlayerPosition())) { Count("pathCrossesPlayer"); continue; }
                    if (!other.Body.IsPlayer && !PathClear(corners, threat)) { Count("pathCrossesThreat"); continue; }
                    var spot = Spot(from, threat, tdx, tdz, threatMoving, tSpeed, other.Body.IsPlayer, c.Point, length, NearestOther(c.Point, self.Bot), memory, hasLastDir);
                    if (!YieldPolicy.ScoreSpot(spot, out float cost, out string reject)) { Count(reject); continue; }
                    if (cost < bestCost)
                    {
                        bestCost = cost; bestPoint = c.Point; bestCorners = (Vector3[])corners.Clone(); bestLength = length; found = true;
                    }
                }
                if (pathCalcs >= MaxPathCalculationsPerSearch) break;
            }
            if (!found)
            {
                Skip(self, other, decision, TopReject(), now, memory);
                return false;
            }

            Vector3 step = bestPoint - from;
            step.y = 0f;
            Vector3 stepDir = step.sqrMagnitude > 1e-4f ? step.normalized : away;
            var active = new Active
            {
                Bot = self.Bot, Start = from, Target = bestPoint, LastPos = from, StartedAt = now, LastProgressAt = now,
                Other = other.Body.IsPlayer ? "player" : other.Bot?.Profile?.Nickname ?? "follower",
                Reason = decision.Reason, Side = 0, Distance = decision.Distance,
                SpeedAtStart = self.Player != null ? self.Player.Speed : -1f,
                DestSpeedAtStart = self.Bot.Mover != null ? self.Bot.Mover.DestMoveSpeed : -1f,
                Corners = bestCorners, CornerIndex = bestCorners.Length > 1 ? 1 : 0, PathLength = bestLength,
                FromPlayer = other.Body.IsPlayer, NextReplanCheckAt = now + ReplanCheckSeconds,
                MaxSeconds = Mathf.Min(MaxYieldSecondsCap, BaseYieldSeconds + bestLength * YieldSecondsPerMetre)
            };
            // RC165e: a follower that was walking its own (PIT) path stops it first so the two do not fight.
            if (self.Body.Priority == YieldPriority.Moving && self.Bot.Mover != null && self.Bot.Mover.HasPathAndNoComplete &&
                FollowerMovementWriterAuthority.TryEnterFollowPhysicalMotion(self.Bot, "collisionYieldStop", out var stopScope, out _))
            {
                using (stopScope) self.Bot.Mover.BotMoverStop("R165-165A00000002", self.Bot);
                active.StoppedMover = true;
            }
            Yielding[self.Bot.ProfileId] = active;
            memory.LastYieldAt = now;
            memory.LastDirX = stepDir.x;
            memory.LastDirZ = stepDir.z;
            memory.LastDirAt = now;
            Starts++;
            if (other.Body.IsPlayer && playerBlockedSince >= 0f) playerBlockerYielded = true;
            Runtime.WriteDiagnosticsV2Event("yield.start", self.Bot, new
            {
                other = active.Other,
                otherPriority = other.Body.Priority.ToString(),
                reason = decision.Reason,
                side = "navMesh",
                distance = decision.Distance,
                dir = new { x = Math.Round(stepDir.x, 2), z = Math.Round(stepDir.z, 2) },
                pathLength = Math.Round(bestLength, 2),
                corners = bestCorners.Length,
                pathCalculations = pathCalcs,
                threatMoving,
                threatSpeed = Math.Round(tSpeed, 2),
                selfMoving = self.Body.Priority == YieldPriority.Moving,
                stoppedMover = active.StoppedMover,
                rejected = new Dictionary<string, int>(RejectCounts),
                playerSpeed = Math.Round(active.SpeedAtStart, 2),
                moverDestSpeed = Math.Round(active.DestSpeedAtStart, 2),
                hold = self.Hold,
                separation = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(other.Position.x, other.Position.z)),
                target = V(bestPoint)
            });
            return true;
        }

        private static YieldPolicy.SpotInput Spot(Vector3 self, Vector3 threat, float tdx, float tdz, bool threatMoving,
            float threatSpeed, bool threatIsPlayer, Vector3 point, float pathLength, float nearestOther, Memory memory, bool hasLastDir)
            => new YieldPolicy.SpotInput
        {
            SelfX = self.x, SelfZ = self.z, ThreatX = threat.x, ThreatZ = threat.z, ThreatDirX = tdx, ThreatDirZ = tdz,
            ThreatMoving = threatMoving, ThreatSpeed = threatSpeed, ThreatIsPlayer = threatIsPlayer,
            SpotX = point.x, SpotZ = point.z, PathLength = pathLength, NearestOther = nearestOther,
            LastDirX = memory.LastDirX, LastDirZ = memory.LastDirZ, HasLastDir = hasLastDir
        };

        private static void Count(string reason)
        {
            RejectCounts.TryGetValue(reason, out int n);
            RejectCounts[reason] = n + 1;
        }

        private static string TopReject()
        {
            string top = "none"; int best = 0;
            foreach (var kv in RejectCounts) if (kv.Value > best) { best = kv.Value; top = kv.Key; }
            return top;
        }

        private static float PathLength(Vector3[] corners)
        {
            float length = 0f;
            for (int i = 1; i < corners.Length; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
            return length;
        }

        private static bool PlayerComingAt(YieldPolicy.Body self, YieldPolicy.Body player)
        {
            float speed = Mathf.Sqrt(player.VX * player.VX + player.VZ * player.VZ);
            if (speed < YieldPolicy.MovingSpeed) return false;
            float dx = self.X - player.X, dz = self.Z - player.Z;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            return d > 1e-3f && (player.VX * dx + player.VZ * dz) / (speed * d) > 0.5f;
        }

        private static Vector3 PlayerPosition() => Bodies.Count > 0 ? Bodies[0].Position : new Vector3(float.MaxValue, 0f, float.MaxValue);

        private static bool PathClear(Vector3[] corners, Vector3 body)
        {
            if (corners == null || corners.Length < 2) return true;
            if (pathXs.Length < corners.Length) { pathXs = new float[corners.Length * 2]; pathZs = new float[corners.Length * 2]; }
            for (int i = 0; i < corners.Length; i++) { pathXs[i] = corners[i].x; pathZs[i] = corners[i].z; }
            return YieldPolicy.PathKeepsClear(pathXs, pathZs, corners.Length, body.x, body.z, out _);
        }

        /// <summary>The player now stands near the yield target or is heading straight for it.</summary>
        private static bool TargetThreatenedByPlayer(Vector3 target)
        {
            if (Bodies.Count == 0) return false;
            var pl = Bodies[0].Body;
            float rx = target.x - pl.X, rz = target.z - pl.Z;
            float d = Mathf.Sqrt(rx * rx + rz * rz);
            if (d < YieldPolicy.PlayerClearance - 0.3f) return true;
            float speed = Mathf.Sqrt(pl.VX * pl.VX + pl.VZ * pl.VZ);
            if (speed < YieldPolicy.MovingSpeed) return false;
            float ux = pl.VX / speed, uz = pl.VZ / speed;
            float along = rx * ux + rz * uz, lateral = Mathf.Abs(rx * uz - rz * ux);
            return along > 0f && along <= YieldPolicy.SweepAheadFor(speed) && lateral < YieldPolicy.SweepHalfWidth * 0.8f;
        }

        /// <summary>Distance to the nearest other body or another yielding follower's reserved spot.</summary>
        private static float NearestOther(Vector3 point, BotOwner self)
        {
            float best = float.MaxValue;
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Bot != null && ReferenceEquals(Bodies[i].Bot, self)) continue;
                Vector3 p = Bodies[i].Position;
                if (Mathf.Abs(p.y - point.y) > 1.5f) continue;
                float d = new Vector2(p.x - point.x, p.z - point.z).magnitude;
                if (d < best) best = d;
            }
            foreach (var a in Yielding.Values)
            {
                if (ReferenceEquals(a.Bot, self)) continue;
                if (Mathf.Abs(a.Target.y - point.y) > 1.5f) continue;
                float d = new Vector2(a.Target.x - point.x, a.Target.z - point.z).magnitude;
                if (d < best) best = d;
            }
            return best;
        }

        private static void Skip(Participant self, Participant other, YieldPolicy.Decision decision, string why, float now, Memory memory)
        {
            // Rate-limit through the cooldown so an unresolvable contact is reported once per 1.5 s.
            memory.LastYieldAt = now;
            Runtime.WriteDiagnosticsV2Event("yield.noSpot", self.Bot, new
            {
                other = other.Body.IsPlayer ? "player" : other.Bot?.Profile?.Nickname ?? "follower",
                reason = decision.Reason,
                lastRejection = why,
                rejected = new Dictionary<string, int>(RejectCounts),
                distance = decision.Distance
            });
        }

        // ---------------- execution ----------------

        private static void DriveActive(float now)
        {
            if (Yielding.Count == 0) return;
            Ended.Clear();
            foreach (var kv in Yielding)
            {
                string end = Drive(kv.Value, now);
                if (end != null)
                {
                    if (end == "noProgress" || end == "commitRejected" || end.StartsWith("scopeRejected", StringComparison.Ordinal))
                        GetMemory(kv.Key).BlockedUntil = now + NoProgressBackoffSeconds;
                    if (end == "replan") GetMemory(kv.Key).LastYieldAt = -100f; // search again on the next evaluation
                    EmitEnd(kv.Value, end, now);
                    Ended.Add(kv.Key);
                }
            }
            foreach (string key in Ended) Yielding.Remove(key);
        }

        private static string Drive(Active a, float now)
        {
            try
            {
                BotOwner bot = a.Bot;
                Player player = bot?.GetPlayer;
                if (player?.MovementContext == null || bot.IsDead) return "botUnavailable";
                if (!Runtime.YieldEligibility(bot, out _, out string why)) return "busy:" + why;
                if (bot.Mover != null && bot.Mover.IsMoving) return "moverResumed";
                Vector3 pos = bot.Position;
                Vector3 toTarget = a.Target - pos;
                toTarget.y = 0f;
                if (toTarget.magnitude <= ArriveMetres) return "arrived";
                if (now - a.StartedAt > a.MaxSeconds) return "timeout";
                if (a.FromPlayer && now >= a.NextReplanCheckAt)
                {
                    a.NextReplanCheckAt = now + ReplanCheckSeconds;
                    if (TargetThreatenedByPlayer(a.Target)) return "replan";
                }
                Vector3 corner = a.Target;
                if (a.Corners != null && a.Corners.Length > 1)
                {
                    while (a.CornerIndex < a.Corners.Length - 1 &&
                           new Vector2(a.Corners[a.CornerIndex].x - pos.x, a.Corners[a.CornerIndex].z - pos.z).magnitude <= CornerReachedMetres)
                        a.CornerIndex++;
                    corner = a.Corners[Mathf.Clamp(a.CornerIndex, 0, a.Corners.Length - 1)];
                }
                Vector3 to = corner - pos;
                to.y = 0f;
                if (to.sqrMagnitude < 1e-4f) to = toTarget;
                if ((pos - a.LastPos).sqrMagnitude >= MinProgressMetres * MinProgressMetres)
                {
                    a.LastPos = pos;
                    a.LastProgressAt = now;
                }
                else if (now - a.LastProgressAt > ProgressCheckSeconds && now - a.StartedAt > ProgressCheckSeconds)
                {
                    return "noProgress";
                }
                if (!FollowerMovementWriterAuthority.TryEnterFollowPhysicalMotion(bot, "collisionYield", out var scope, out string block))
                    return "scopeRejected:" + block;
                using (scope)
                {
                    if (bot.Mover != null && bot.Mover.DestMoveSpeed < YieldMoveSpeed)
                    {
                        bot.BotOwnerSetTargetMoveSpeed("R165-165A00000001", bot, YieldMoveSpeed);
                        a.SpeedRaised = true;
                    }
                    Vector3 dir = to.normalized;
                    Vector3 local = Quaternion.Euler(0f, 0f, player.Rotation.x) * new Vector3(dir.x, dir.z, 0f);
                    Vector2 input = new Vector2(local.x, local.y);
                    if (input.sqrMagnitude < 1e-4f) return "degenerateInput";
                    if (!FollowerMovementWriterAuthority.TryCommitNativePlayerMove(bot, player, input.normalized))
                        return "commitRejected";
                }
                a.Frames++;
                return null;
            }
            catch (Exception ex)
            {
                return "error:" + ex.GetType().Name;
            }
        }

        private static void EndAll(string reason)
        {
            if (Yielding.Count == 0) return;
            float now = Time.time;
            foreach (var a in Yielding.Values) EmitEnd(a, reason, now);
            Yielding.Clear();
        }

        private static void EmitEnd(Active a, string reason, float now)
        {
            Vector3 pos = a.Bot != null ? a.Bot.Position : a.Start;
            Runtime.WriteDiagnosticsV2Event("yield.end", a.Bot, new
            {
                other = a.Other,
                endReason = reason,
                seconds = Math.Round(now - a.StartedAt, 2),
                frames = a.Frames,
                moved = Math.Round(Vector2.Distance(new Vector2(a.Start.x, a.Start.z), new Vector2(pos.x, pos.z)), 2),
                remaining = Math.Round(Vector2.Distance(new Vector2(a.Target.x, a.Target.z), new Vector2(pos.x, pos.z)), 2),
                pathLength = Math.Round(a.PathLength, 2),
                cornerReached = a.CornerIndex,
                side = a.Side,
                speedRaised = a.SpeedRaised,
                playerSpeedAtEnd = a.Bot?.GetPlayer != null ? Math.Round(a.Bot.GetPlayer.Speed, 2) : -1,
                stateAtEnd = a.Bot?.GetPlayer != null ? a.Bot.GetPlayer.CurrentStateName.ToString() : "none",
                inputAtEnd = a.Bot?.GetPlayer != null ? Math.Round(a.Bot.GetPlayer.InputDirection.magnitude, 2) : -1,
                canWalkAtEnd = a.Bot?.GetPlayer?.MovementContext != null && a.Bot.GetPlayer.MovementContext.CanWalk
            });
        }

        // ---------------- player blocked ----------------

        private static void TrackPlayerBlocked(Player player, float now)
        {
            Vector2 input = player.InputDirection;
            if (input.sqrMagnitude < 0.01f && player.MovementContext != null) input = player.MovementContext.MovementDirection;
            Vector3 v = player.Velocity;
            bool wantsToMove = input.sqrMagnitude >= 0.01f;
            bool slow = new Vector2(v.x, v.z).magnitude < PlayerBlockedSpeed;
            Participant blocker = default;
            bool found = false;
            if (wantsToMove && slow)
            {
                // Inverse of BotMover.TurnMove: local input rotated back by the body yaw.
                Vector3 w = Quaternion.Euler(0f, 0f, -player.Rotation.x) * new Vector3(input.x, input.y, 0f);
                Vector3 want = new Vector3(w.x, 0f, w.y);
                if (want.sqrMagnitude > 1e-4f)
                {
                    want.Normalize();
                    float best = float.MaxValue;
                    for (int i = 1; i < Bodies.Count; i++)
                    {
                        Vector3 d = Bodies[i].Position - player.Position;
                        if (Mathf.Abs(d.y) > 1.5f) continue;
                        d.y = 0f;
                        float m = d.magnitude;
                        if (m > PlayerApproachLimit || m < 1e-3f || Vector3.Dot(d / m, want) < 0.5f) continue;
                        if (m < best) { best = m; blocker = Bodies[i]; found = true; }
                    }
                }
            }
            if (found)
            {
                if (playerBlockedSince < 0f)
                {
                    playerBlockedSince = now;
                    playerBlocker = blocker.Bot?.Profile?.Nickname ?? "follower";
                    playerBlockerYielded = IsYielding(blocker.Bot);
                    playerBlockerWhy = blocker.Body.CanYield ? "eligible" : blocker.Why + "/" + blocker.Body.Priority;
                }
                else if (IsYielding(blocker.Bot))
                {
                    playerBlockerYielded = true;
                }
                return;
            }
            if (playerBlockedSince >= 0f)
            {
                float seconds = now - playerBlockedSince;
                if (seconds >= PlayerBlockedReportSeconds)
                    Runtime.WriteDiagnosticsV2Event("yield.playerBlocked", null, new
                    {
                        seconds = Math.Round(seconds, 2),
                        blocker = playerBlocker,
                        blockerYielded = playerBlockerYielded,
                        blockerState = playerBlockerWhy
                    });
                playerBlockedSince = -1f;
            }
        }

        private const float PlayerApproachLimit = 0.9f;

        private static void TrackContacts(float now)
        {
            if (Bodies.Count == 0) return;
            Participant player = Bodies[0];
            float playerSpeed = Mathf.Sqrt(player.Body.VX * player.Body.VX + player.Body.VZ * player.Body.VZ);
            for (int i = 1; i < Bodies.Count; i++)
            {
                Participant f = Bodies[i];
                string id = f.Bot.ProfileId;
                bool level = Mathf.Abs(f.Position.y - player.Position.y) <= 1.5f;
                float d = new Vector2(f.Position.x - player.Position.x, f.Position.z - player.Position.z).magnitude;
                Contacts.TryGetValue(id, out Contact c);
                if (c == null)
                {
                    if (!level || d >= ContactEnterMetres) continue;
                    c = new Contact
                    {
                        Since = now, Bot = f.Bot,
                        FirstState = IsYielding(f.Bot) ? "yielding" : f.Body.CanYield ? "eligible" : f.Why,
                        FirstPriority = f.Body.Priority.ToString()
                    };
                    Contacts[id] = c;
                }
                if (d < c.MinDistance) c.MinDistance = d;
                if (playerSpeed > c.PlayerSpeedMax) c.PlayerSpeedMax = playerSpeed;
                if (IsYielding(f.Bot)) c.Yielded = true;
                if (level && d < ContactExitMetres) continue;
                Contacts.Remove(id);
                float seconds = now - c.Since;
                if (seconds >= ContactReportSeconds)
                    Runtime.WriteDiagnosticsV2Event("yield.contact", f.Bot, new
                    {
                        seconds = Math.Round(seconds, 2),
                        minDistance = Math.Round(c.MinDistance, 2),
                        followerState = c.FirstState,
                        followerPriority = c.FirstPriority,
                        yieldedDuringContact = c.Yielded,
                        playerSpeedMax = Math.Round(c.PlayerSpeedMax, 2)
                    });
            }
        }

        /// <summary>World direction the player is pressing (inverse of BotMover.TurnMove).</summary>
        private static bool TryGetPlayerIntent(Player player, out Vector3 dir)
        {
            dir = default;
            Vector2 input = player.InputDirection;
            if (input.sqrMagnitude < 0.01f && player.MovementContext != null) input = player.MovementContext.MovementDirection;
            if (input.sqrMagnitude < 0.01f) return false;
            Vector3 w = Quaternion.Euler(0f, 0f, -player.Rotation.x) * new Vector3(input.x, input.y, 0f);
            dir = new Vector3(w.x, 0f, w.y);
            if (dir.sqrMagnitude < 1e-4f) return false;
            dir.Normalize();
            return true;
        }

        private static Memory GetMemory(string id)
        {
            if (!Memories.TryGetValue(id, out Memory m))
            {
                m = new Memory();
                Memories[id] = m;
            }
            return m;
        }

        private static int StableId(string profileId)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in profileId) h = h * 31 + c;
                return h == int.MinValue ? int.MinValue + 1 : h;
            }
        }

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
