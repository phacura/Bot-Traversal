#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.Core
{
    // RC172a leader trail read bridge (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.1). Core v2 has no recorder of its own:
    // it reads the legacy recorder's breadcrumbs (BreadcrumbRoute, 60 s / 256 points, about 0.55 m apart) and the
    // demonstrations registered on them (TraversalEpisodeStream), copied into plain values. The decisions are
    // CoreV2.Follow.TrailPolicy's; this partial only reaches the legacy recorder's private types. Read only: nothing
    // here writes the recorder, the learned records or Data/Learning.
    internal static partial class FollowerTraversalTestRuntime
    {
        /// <summary>RC172a: the newest breadcrumb's sequence (0 before the first one this raid).</summary>
        internal static int LeaderTrailNewestSequence => BreadcrumbRoute.Count > 0 ? BreadcrumbRoute[BreadcrumbRoute.Count - 1].Sequence : 0;

        /// <summary>RC172a: copy of the leader's breadcrumbs, oldest first.</summary>
        internal static void SnapshotLeaderTrail(List<TrailPoint> into)
        {
            into.Clear();
            foreach (PlayerBreadcrumbNode n in BreadcrumbRoute)
            {
                if (n == null || !IsFinite(n.Position)) continue;
                into.Add(new TrailPoint
                {
                    Seq = n.Sequence, Pos = new V3(n.Position.x, n.Position.y, n.Position.z),
                    OnNavMesh = n.NavMeshSampled, Grounded = n.Grounded, Pose = n.Pose, At = n.CreatedAt
                });
            }
        }

        /// <summary>RC172a: copy of the leader's demonstrations registered in the last <paramref name="keepSeconds"/>, oldest first.</summary>
        internal static void SnapshotLeaderEpisodes(List<TrailEpisode> into, float keepSeconds)
        {
            into.Clear();
            float since = Time.time - keepSeconds;
            foreach (TraversalEpisodeMetadata m in TraversalEpisodeStream)
            {
                if (m == null || m.CreatedAt < since || m.EpisodeId <= 0 || !IsFinite(m.RawStart) || !IsFinite(m.RawEnd)) continue;
                into.Add(new TrailEpisode
                {
                    EpisodeId = m.EpisodeId, EdgeId = m.EdgeId, ChainId = m.ChainId,
                    StartSeq = m.StartBreadcrumbSequence, EndSeq = m.EndBreadcrumbSequence, Kind = m.Kind,
                    RawStart = TrailV(m.RawStart), RawEnd = TrailV(m.RawEnd), Entry = TrailV(m.Entry), Exit = TrailV(m.Exit),
                    HasSettledStart = m.HasSettledStart && IsFinite(m.SettledStart), HasSettledEnd = m.HasSettledEnd && IsFinite(m.SettledEnd),
                    At = m.CreatedAt
                });
                // the settled points of this crossing's direction are the episode's Entry / Exit when settled
                TrailEpisode e = into[into.Count - 1];
                if (e.HasSettledStart) e.Entry = TrailV(m.SettledStart);
                if (e.HasSettledEnd) e.Exit = TrailV(m.SettledEnd);
            }
        }

        /// <summary>
        /// RC172a: the legacy record of a demonstration in nativeproven.json form, for the Core v2 importer's own readers
        /// (VaultOf / JumpOf / ReadMotion). RawStart / RawEnd are this demonstration's. Null when the record is gone.
        /// </summary>
        internal static Dictionary<string, object> LeaderEpisodeRecord(int edgeId, V3 rawStart, V3 rawEnd)
        {
            LearnedTraversalEdge e = null;
            foreach (LearnedTraversalEdge c in LearnedTraversalEdges) if (c != null && c.Id == edgeId) { e = c; break; }
            if (e == null) return null;
            var d = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Kind"] = e.Kind,
                ["ExperienceKey"] = e.ExperienceKey,
                ["RawStart"] = TrailJ(rawStart),
                ["RawEnd"] = TrailJ(rawEnd),
                ["TraversalDuration"] = (double)(e.TraversalDuration > 0f ? e.TraversalDuration : 1f),
                ["RequiredPose"] = (double)e.RequiredPose,
                ["ApproachSpeed"] = (double)e.ApproachSpeed,
                ["ApproachMode"] = e.ApproachMode,
                ["Disabled"] = e.Disabled
            };
            if (IsFinite(e.ApproachDirection) && e.ApproachDirection.sqrMagnitude > 0.01f) d["ApproachDirection"] = TrailJ(TrailV(e.ApproachDirection));
            NativeVaultParameters p = e.NativeVaultParameters;
            if (p != null)
                d["NativeVaultParameters"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["Strategy"] = p.Strategy,
                    ["VaultingPoint"] = TrailJ(TrailV(p.VaultingPoint)),
                    ["VaultingHeight"] = (double)p.VaultingHeight,
                    ["VaultingLength"] = (double)p.VaultingLength,
                    ["BehindObstacleRatio"] = (double)p.BehindObstacleRatio,
                    ["AbsoluteForwardVelocity"] = (double)p.AbsoluteForwardVelocity,
                    ["DemonstratedVaultingSpeed"] = (double)p.DemonstratedVaultingSpeed
                };
            TraversalObstacleFingerprint f = e.ObstacleFingerprint;
            if (f != null)
                d["ObstacleFingerprint"] = new Dictionary<string, object>(StringComparer.Ordinal) { ["Name"] = f.Name, ["BoundsSize"] = TrailJ(TrailV(f.BoundsSize)) };
            return d;
        }

        /// <summary>
        /// RC172a: the learning audit holds this record for the raid (a flagged stair DropDown, or a WalkThrough set aside as
        /// teaching nothing), or the record is disabled: the trail does not cross it.
        /// </summary>
        internal static bool LeaderEpisodeHeld(int edgeId) => LeaderEpisodeHoldReason(edgeId) != null;

        /// <summary>
        /// RC184: why <see cref="LeaderEpisodeHeld"/> holds the record - "audit" (the learning audit's flagged stair DropDown),
        /// "disproof" (a WalkThrough the raid showed the NavMesh walks) or "disabled" (the learner disabled the record itself,
        /// e.g. a drop whose top is off the NavMesh) - null when it is not held.
        /// </summary>
        internal static string LeaderEpisodeHoldReason(int edgeId)
        {
            if (edgeId <= 0) return null;
            if (LearningAuditHeldDropDowns.Contains(edgeId)) return "audit";
            if (LearningV349CurrentRaidSemanticDisproofEdges.Contains(edgeId)) return "disproof";
            foreach (LearnedTraversalEdge c in LearnedTraversalEdges) if (c != null && c.Id == edgeId) return c.Disabled ? "disabled" : null;
            return null;
        }

        private static V3 TrailV(Vector3 v) => new V3(v.x, v.y, v.z);

        private static Dictionary<string, object> TrailJ(V3 v) => float.IsNaN(v.X) ? null :
            new Dictionary<string, object>(StringComparer.Ordinal) { ["x"] = (double)v.X, ["y"] = (double)v.Y, ["z"] = (double)v.Z };
    }
}
