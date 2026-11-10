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
    /// player and (optionally) the other followers with <see cref="YieldPolicy"/>; a follower that must
    /// give way gets a validated spot 0.8-1.5 m aside and walks there for at most 1.2 s.
    ///
    /// Movement: the same mechanism as RC162 LocomotionCarry - per-frame Player.Move input under the
    /// ordinary Follow writer scope (TryEnterFollowPhysicalMotion + TryCommitNativePlayerMove). No new
    /// owner, path, stop, zero input or control site. It ends on arrival, timeout, no progress, the native
    /// mover starting, or the follower becoming busy (traversal, mission, queue, recovery, combat...).
    /// Moving followers are left to EFT's own BotLocalAvoidance, which stays active when PassThrough is off.
    /// </summary>
    internal static class YieldController
    {
        private const float EvaluateInterval = 0.1f;
        private const float MaxYieldSeconds = 1.2f;
        private const float ArriveMetres = 0.2f;
        private const float ProgressCheckSeconds = 0.4f;
        private const float MinProgressMetres = 0.05f;
        private const float BodyRadius = 0.35f;
        private const float OccupiedMetres = 0.7f;
        private const float MaxStepHeight = 0.4f;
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
        }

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
            }
        }

        // ---------------- evaluation ----------------

        private static void CollectBodies(List<BotOwner> followers, Player player)
        {
            Bodies.Clear();
            Vector3 pv = player.Velocity;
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
                        CanYield = eligible && priority == YieldPriority.Stationary && bot.Mover?.IsMoving != true,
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
                    if (Mathf.Abs(other.Position.y - self.Position.y) > 1.5f) continue;
                    var decision = YieldPolicy.Decide(new YieldPolicy.Input
                    {
                        Self = self.Body, Other = other.Body, Now = now,
                        LastYieldAt = memory.LastYieldAt, LastDirX = memory.LastDirX, LastDirZ = memory.LastDirZ, LastDirAt = memory.LastDirAt,
                        HoldCommand = self.Hold, Distance = distance
                    });
                    if (!decision.Yield) continue;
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
            string lastRejection = "none";
            for (int c = 0; c < decision.Count; c++)
            {
                var candidate = decision.Get(c);
                Vector3 raw = from + new Vector3(candidate.X, 0f, candidate.Z) * decision.Distance;
                if (!NavMesh.SamplePosition(raw, out NavMeshHit hit, 0.4f, NavMesh.AllAreas)) { lastRejection = "offNavMesh"; continue; }
                if (Mathf.Abs(hit.position.y - selfHit.position.y) > MaxStepHeight) { lastRejection = "heightChange"; continue; }
                if (NavMesh.Raycast(selfHit.position, hit.position, out _, NavMesh.AllAreas)) { lastRejection = "navMeshBlocked"; continue; }
                if (Runtime.IsInsideTraversalLane(hit.position)) { lastRejection = "traversalLane"; continue; }
                if (Occupied(hit.position, self.Bot)) { lastRejection = "occupied"; continue; }
                var active = new Active
                {
                    Bot = self.Bot, Start = from, Target = hit.position, LastPos = from, StartedAt = now, LastProgressAt = now,
                    Other = other.Body.IsPlayer ? "player" : other.Bot?.Profile?.Nickname ?? "follower",
                    Reason = decision.Reason, Side = candidate.Side, Distance = decision.Distance,
                    SpeedAtStart = self.Player != null ? self.Player.Speed : -1f,
                    DestSpeedAtStart = self.Bot.Mover != null ? self.Bot.Mover.DestMoveSpeed : -1f
                };
                Yielding[self.Bot.ProfileId] = active;
                memory.LastYieldAt = now;
                memory.LastDirX = candidate.X;
                memory.LastDirZ = candidate.Z;
                memory.LastDirAt = now;
                Starts++;
                if (other.Body.IsPlayer && playerBlockedSince >= 0f) playerBlockerYielded = true;
                Runtime.WriteDiagnosticsV2Event("yield.start", self.Bot, new
                {
                    other = active.Other,
                    otherPriority = other.Body.Priority.ToString(),
                    reason = decision.Reason,
                    side = candidate.Side == YieldPolicy.SideLeft ? "left" : candidate.Side == YieldPolicy.SideRight ? "right" : "back",
                    candidateIndex = c,
                    distance = decision.Distance,
                    dir = new { x = Math.Round(candidate.X, 2), z = Math.Round(candidate.Z, 2) },
                    playerSpeed = Math.Round(active.SpeedAtStart, 2),
                    moverDestSpeed = Math.Round(active.DestSpeedAtStart, 2),
                    hold = self.Hold,
                    separation = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(other.Position.x, other.Position.z)),
                    target = V(hit.position)
                });
                return true;
            }
            Skip(self, other, decision, lastRejection, now, memory);
            return false;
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
                distance = decision.Distance
            });
        }

        private static bool Occupied(Vector3 point, BotOwner self)
        {
            for (int i = 0; i < Bodies.Count; i++)
            {
                if (Bodies[i].Bot != null && ReferenceEquals(Bodies[i].Bot, self)) continue;
                Vector3 p = Bodies[i].Position;
                if (Mathf.Abs(p.y - point.y) > 1.5f) continue;
                if (new Vector2(p.x - point.x, p.z - point.z).sqrMagnitude < OccupiedMetres * OccupiedMetres) return true;
            }
            return false;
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
                Vector3 to = a.Target - pos;
                to.y = 0f;
                if (to.magnitude <= ArriveMetres) return "arrived";
                if (now - a.StartedAt > MaxYieldSeconds) return "timeout";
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
