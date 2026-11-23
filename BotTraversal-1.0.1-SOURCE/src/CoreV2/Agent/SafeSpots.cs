#nullable disable
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.AI;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC178 (retirement plan, item 3): where a follower may be teleported to is Core v2's. A spot is a sampled NavMesh
    /// point within a height allowance, a clear standing capsule (the bot itself, the player, the registered PIT
    /// followers and AI-only helper colliders do not count) and, for a spot near a destination, a complete NavMesh path
    /// on to it. The ring geometry is SafeSpotPolicy's (pure). The legacy teleport helper (FollowerSafeTeleport) forwards
    /// its spot search and checks here; its own teleport transaction stays legacy. Behaviour unchanged.
    /// </summary>
    internal static class SafeSpots
    {
        /// <summary>A spot on the outer rings around a destination, with a complete path on to it.</summary>
        internal static bool TryFindNearDestination(BotOwner bot, Vector3 destination, out Vector3 result)
        {
            result = default;
            if (bot == null || !IsFinite(destination)) return false;
            float seed = SafeSpotPolicy.DestinationSeed(bot.ProfileId);
            for (int r = 0; r < SafeSpotPolicy.DestinationRadii.Length; r++)
            {
                float radius = SafeSpotPolicy.DestinationRadii[r];
                for (int i = 0; i < SafeSpotPolicy.DestinationAngles; i++)
                {
                    float radians = SafeSpotPolicy.DestinationAngle(seed, i) * Mathf.Deg2Rad;
                    Vector3 requested = destination + new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * radius;
                    if (TryValidateCandidate(bot, requested, destination, SafeSpotPolicy.DestinationSample, out result)) return true;
                }
            }
            return false;
        }

        /// <summary>A regroup spot around the player, apart from the player and from the spots already given out.</summary>
        internal static bool TryFindRegroupSpot(BotOwner bot, Vector3 playerPosition, IReadOnlyList<Vector3> reserved, int index, out Vector3 result)
        {
            result = default;
            if (bot == null || !IsFinite(playerPosition)) return false;
            float seed = UnityEngine.Random.Range(0f, 360f) + SafeSpotPolicy.RegroupSeedOffset(index);
            for (int attempt = 0; attempt < SafeSpotPolicy.RegroupAttempts; attempt++)
            {
                float radius = SafeSpotPolicy.RegroupRadius(attempt);
                float radians = SafeSpotPolicy.RegroupAngle(seed, attempt) * Mathf.Deg2Rad;
                Vector3 requested = playerPosition + new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * radius;
                if (!TrySampleStandingSpot(bot, requested, playerPosition.y, SafeSpotPolicy.RegroupSample, out Vector3 candidate)) continue;
                if (Vector3.Distance(candidate, playerPosition) < SafeSpotPolicy.RegroupMinFromPlayer) continue;
                bool overlaps = false;
                if (reserved != null)
                    for (int i = 0; i < reserved.Count; i++)
                        if (Vector3.Distance(candidate, reserved[i]) < SafeSpotPolicy.MinDistanceBetweenFollowers) { overlaps = true; break; }
                if (!overlaps) { result = candidate; return true; }
            }
            return false;
        }

        /// <summary>A recovery anchor: a standing spot with a complete path on to the destination.</summary>
        internal static bool TryValidateRecoveryAnchor(BotOwner bot, Vector3 requested, Vector3 destination, out Vector3 result)
            => TryValidateCandidate(bot, requested, destination, SafeSpotPolicy.RecoverySample, out result);

        /// <summary>The near-side entry of the next crossing: local standing safety only (an onward path would refuse the very seam).</summary>
        internal static bool TryValidateLocalEntryAnchor(BotOwner bot, Vector3 requested, out Vector3 result)
        {
            result = default;
            return bot != null && IsFinite(requested) && TrySampleStandingSpot(bot, requested, requested.y, SafeSpotPolicy.LocalEntrySample, out result);
        }

        /// <summary>A recent grounded anchor for a body falling out of the world: NavMesh nearby and a clear capsule only.</summary>
        internal static bool TryValidateEmergencyAnchor(BotOwner bot, Vector3 requested, out Vector3 result)
        {
            result = default;
            return bot != null && IsFinite(requested) && TrySampleStandingSpot(bot, requested, requested.y, SafeSpotPolicy.EmergencySample, out result);
        }

        internal static bool TryValidateCandidate(BotOwner bot, Vector3 requested, Vector3 destination, float sampleRadius, out Vector3 result)
        {
            result = default;
            if (!TrySampleStandingSpot(bot, requested, requested.y, sampleRadius, out Vector3 candidate)) return false;
            if (Vector3.Distance(candidate, destination) < SafeSpotPolicy.MinDistanceFromDestination) return false;
            if (Vector3.Distance(candidate, bot.Position) < SafeSpotPolicy.MinDistanceFromBot) return false;
            if (!HasCompletePath(candidate, destination)) return false;
            result = candidate;
            return true;
        }

        internal static bool TrySampleStandingSpot(BotOwner bot, Vector3 requested, float referenceY, float sampleRadius, out Vector3 candidate)
        {
            candidate = default;
            if (!NavMesh.SamplePosition(requested, out NavMeshHit hit, sampleRadius, NavMesh.AllAreas)) return false;
            if (Mathf.Abs(hit.position.y - referenceY) > SafeSpotPolicy.MaxVerticalSampleOffset) return false;
            Vector3 bottom = hit.position + Vector3.up * SafeSpotPolicy.CapsuleBottom;
            Vector3 top = hit.position + Vector3.up * SafeSpotPolicy.CapsuleTop;
            Collider[] overlaps = Physics.OverlapCapsule(bottom, top, SafeSpotPolicy.CapsuleRadius, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < overlaps.Length; i++)
            {
                Collider collider = overlaps[i];
                if (collider == null || IsFireteamCollider(bot, collider) || IsAiOnlyHelperCollider(collider)) continue;
                V2Log.Info(
                    $"[NavRecovery][TeleportCandidateRejected] follower='{bot?.Profile?.Nickname ?? bot?.ProfileId}' " +
                    $"blocker='{collider.name}' layer={collider.gameObject.layer} " +
                    $"candidate=({hit.position.x:0.00},{hit.position.y:0.00},{hit.position.z:0.00}).");
                return false;
            }
            candidate = hit.position;
            return true;
        }

        /// <summary>A helper collider on the AI navigation layer (told by its name prefix), not solid player geometry.</summary>
        internal static bool IsAiOnlyHelperCollider(Collider collider)
        {
            if (collider?.gameObject == null) return false;
            return SafeSpotPolicy.IsAiOnlyHelperName(collider.name) || SafeSpotPolicy.IsAiOnlyHelperName(collider.gameObject.name);
        }

        /// <summary>The bot itself, the player or a registered PIT follower (any part of their body or kit).</summary>
        internal static bool IsFireteamCollider(BotOwner bot, Collider collider)
        {
            if (collider == null) return false;
            // EFT.Player.Transform is a BifacialTransform, not a UnityEngine.Transform: the collider hierarchy gives the owner.
            Player botPlayer = bot?.GetPlayer;
            Player otherPlayer = collider.GetComponentInParent<Player>();
            if (otherPlayer == null) return false;
            if (botPlayer != null && ReferenceEquals(otherPlayer, botPlayer)) return true;
            Player mainPlayer = Singleton<GameWorld>.Instance?.MainPlayer;
            if (mainPlayer != null && ReferenceEquals(otherPlayer, mainPlayer)) return true;
            return !string.IsNullOrEmpty(otherPlayer.ProfileId) && PitEnvironment.Lookup(otherPlayer.ProfileId) != null;
        }

        internal static bool HasCompletePath(Vector3 start, Vector3 target)
        {
            if (!NavMesh.SamplePosition(start, out NavMeshHit startHit, 0.75f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(target, out NavMeshHit targetHit, 1.5f, NavMesh.AllAreas)) return false;
            NavMeshPath path = new NavMeshPath();
            if (!NavMesh.CalculatePath(startHit.position, targetHit.position, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete || path.corners == null || path.corners.Length < 1) return false;
            return Vector3.Distance(path.corners[path.corners.Length - 1], targetHit.position) <= SafeSpotPolicy.DestinationTerminalTolerance;
        }

        internal static bool IsFinite(Vector3 value) => SafeSpotPolicy.IsFinite(value.x, value.y, value.z);
    }

    /// <summary>RC178 (item 3, pure): the safe spot rings, distances and names. No engine call; offline-testable.</summary>
    internal static class SafeSpotPolicy
    {
        internal const float CapsuleRadius = 0.30f;
        internal const float CapsuleBottom = 0.38f;
        internal const float CapsuleTop = 1.55f;
        internal const float MaxVerticalSampleOffset = 1.10f;
        internal const float DestinationTerminalTolerance = 1.25f;
        internal const float MinDistanceFromDestination = 2.75f;
        internal const float MinDistanceBetweenFollowers = 1.50f;
        internal const float MinDistanceFromBot = 1.25f;

        // Near a destination: the outer ring first, so a follower still walks the last metres into the destination itself.
        internal static readonly float[] DestinationRadii = { 6.5f, 5.0f, 8.0f, 4.5f };
        internal const int DestinationAngles = 12;
        internal const float DestinationSample = 1.6f;

        // Around the player: three rings of eight, 45 degrees apart, each follower from its own start angle.
        internal const int RegroupAttempts = 24;
        internal const float RegroupSample = 1.4f;
        internal const float RegroupMinFromPlayer = 2f;

        internal const float RecoverySample = 1.15f;
        internal const float LocalEntrySample = 0.80f;
        internal const float EmergencySample = 0.90f;

        /// <summary>The follower's own start angle on the destination rings, 0 to 359 degrees, the same for the same profile.</summary>
        internal static float DestinationSeed(string profileId) => Math.Abs((profileId ?? string.Empty).GetHashCode() % 360);

        internal static float DestinationAngle(float seed, int i) => seed + i * 30f;
        internal static float RegroupSeedOffset(int index) => index * 67f;
        internal static float RegroupRadius(int attempt) => 2.25f + (attempt / 8) * 1.40f;
        internal static float RegroupAngle(float seed, int attempt) => seed + attempt * 45f;

        /// <summary>An AI-only helper collider by its name prefix (any map exposes these on the AI navigation layer).</summary>
        internal static bool IsAiOnlyHelperName(string name) => (name ?? string.Empty).StartsWith("AITerrain", StringComparison.OrdinalIgnoreCase);

        internal static bool IsFinite(float x, float y, float z) =>
            !float.IsNaN(x) && !float.IsInfinity(x) && !float.IsNaN(y) && !float.IsInfinity(y) && !float.IsNaN(z) && !float.IsInfinity(z);
    }
}
