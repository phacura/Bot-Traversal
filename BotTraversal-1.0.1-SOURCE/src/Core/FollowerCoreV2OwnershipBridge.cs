#nullable disable
using EFT;
using UnityEngine;

namespace BotTraversal.Core
{
    // RC172b read bridge for Core v2's PIT followers (CoreV2.Host.FollowerOwnership / CoreV2.Follow.PitTrailDriver).
    // Reads legacy state only; adds no movement writer and no rule. The decisions are Core v2's.
    internal static partial class FollowerTraversalTestRuntime
    {
        /// <summary>Legacy work on a Core v2 follower (a traversal probe or a route mission): an ownership conflict.</summary>
        internal static bool CoreV2FollowerHasLegacyWork(BotOwner bot, out string what)
        {
            what = null;
            if (bot == null) return false;
            if (HasActiveTraversalProbe(bot)) { what = "traversalProbe"; return true; }
            if (TryGetActiveFollowerRouteMission(bot, out FollowerRouteMission m) && m != null) { what = "routeMission:" + m.MissionId; return true; }
            return false;
        }

        /// <summary>
        /// The black box (followerSnapshot) for a Core v2 follower: the legacy per-follower update does not run for it, so its
        /// one-second snapshot is taken here, with the same state and cadence.
        /// </summary>
        internal static void RecordCoreV2FollowerSnapshot(BotOwner bot)
        {
            if (!raidActive || !diagnosticsEnabled || bot == null || !IsLiveBot(bot)) return;
            string profileId = bot.ProfileId;
            if (string.IsNullOrEmpty(profileId)) return;
            if (!DiagnosticFollowers.TryGetValue(profileId, out DiagnosticFollowerState state))
            {
                state = new DiagnosticFollowerState { LastPosition = bot.Position, LastProgressAt = Time.time, LastLeaderDistance = -1f };
                DiagnosticFollowers[profileId] = state;
            }
            if (Time.time < state.NextSnapshotAt) return;
            state.NextSnapshotAt = Time.time + DiagnosticSnapshotInterval;
            RecordFollowerSnapshot(bot, state);
        }

        /// <summary>
        /// Design review 3.3: a legacy follower crossing (an active traversal probe) with its body within
        /// <paramref name="radius"/> of the entry - exit line occupies that passage for Core v2's admission.
        /// </summary>
        internal static bool LegacyTraversalOccupies(Vector3 entry, Vector3 exit, BotOwner self, float radius)
        {
            foreach (BotOwner other in FollowerEnvironment.RegisteredFollowers)
            {
                if (other == null || ReferenceEquals(other, self) || !IsLiveBot(other) || !BossPlayers.IsFollower(other) || !HasActiveTraversalProbe(other)) continue;
                Vector3 p = other.Position;
                if (Mathf.Abs(p.y - entry.y) > 2.5f && Mathf.Abs(p.y - exit.y) > 2.5f) continue;
                if (PlanarSegmentDistance(p, entry, exit) <= radius) return true;
            }
            return false;
        }

        private static float PlanarSegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            Vector2 P = new Vector2(p.x, p.z), A = new Vector2(a.x, a.z), B = new Vector2(b.x, b.z), ab = B - A;
            float len = ab.sqrMagnitude;
            float t = len < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(P - A, ab) / len);
            return Vector2.Distance(P, A + ab * t);
        }
    }
}
