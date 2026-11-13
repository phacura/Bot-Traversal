#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Traversal;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC168 Walk executor (WalkThrough and PhysicalCorridor): steer along the published link from its staging
    /// point to its settle point with pure pursuit, sliding along walls the body grazes. Ported from the RC161
    /// legacy WalkThrough rules (TryConstrainCapabilityWalkThroughTarget): a sweep that starts inside a thin
    /// collider is re-swept with a narrower capsule (initial overlap), an oblique wall turns the step into a
    /// slide along the wall tangent. It only reports a direction; the agent writes it through MotionDriver.
    /// </summary>
    internal sealed class WalkExecutor
    {
        private Vector3 start, end;
        private float bestAlong, lastAdvanceAt, length;
        internal int Slides, OverlapsIgnored, WallClips;
        internal float Along, Lateral;
        internal bool BlockedByBody;      // RC169: set by the agent each tick (another bot in front)
        internal string FailureReason;
        internal EFT.Interactive.Door HitDoor;   // RC169c: the door whose collider the last blocked sweep hit

        internal float Length => length;
        internal float Fraction => length > 1e-3f ? Mathf.Clamp01(Along / length) : 1f;

        internal void Begin(Vector3 staging, Vector3 settle, Vector3 position, float now)
        {
            start = staging; end = settle;
            WalkPolicy.Project(position.x, position.z, start.x, start.z, end.x, end.z, out float along, out _, out length);
            bestAlong = along;
            lastAdvanceAt = now;
            Slides = OverlapsIgnored = WallClips = 0;
            FailureReason = null;
            HitDoor = null;
        }

        /// <summary>RC169c: the body stands at a door on purpose; this is not a lack of progress.</summary>
        internal void HoldProgress(float now) => lastAdvanceAt = now;

        /// <summary>Direction to walk this frame. Completed / Failed end the walk.</summary>
        internal ExecutorStatus Tick(Player player, float now, out Vector3 direction)
        {
            direction = Vector3.zero;
            Vector3 pos = player.Position;
            WalkPolicy.Project(pos.x, pos.z, start.x, start.z, end.x, end.z, out float along, out float lateral, out length);
            Along = along; Lateral = lateral;
            float toEnd = new Vector2(end.x - pos.x, end.z - pos.z).magnitude;
            if (WalkPolicy.IsComplete(toEnd, along, length, Mathf.Abs(lateral))) return ExecutorStatus.Completed;
            if (WalkPolicy.Advanced(bestAlong, along)) { bestAlong = along; lastAdvanceAt = now; }
            float t = length > 1e-3f ? Mathf.Clamp01(along / length) : 1f;
            float corridorY = Mathf.Lerp(start.y, end.y, t);
            string failure = WalkPolicy.Failure(now, lastAdvanceAt, Mathf.Abs(lateral), corridorY - pos.y,
                BlockedByBody ? WalkPolicy.BlockedNoProgressSeconds : WalkPolicy.NoProgressSeconds);
            if (failure != null) { FailureReason = failure; return ExecutorStatus.Failed; }

            float pursuit = WalkPolicy.PursuitAlong(along, length);
            Vector3 axis = length > 1e-3f ? new Vector3((end.x - start.x) / length, 0f, (end.z - start.z) / length) : Vector3.zero;
            Vector3 target = length > 1e-3f ? start + axis * pursuit : end;
            target.y = pos.y;
            Vector3 delta = target - pos;
            delta.y = 0f;
            if (delta.sqrMagnitude < 1e-4f) delta = axis.sqrMagnitude > 0f ? axis : (end - pos);
            delta.y = 0f;
            direction = Constrain(player, pos, delta);
            return ExecutorStatus.Running;
        }

        /// <summary>Wall check of the next step; returns the planar direction to walk.</summary>
        private Vector3 Constrain(Player player, Vector3 pos, Vector3 delta)
        {
            float distance = Mathf.Min(1.0f, delta.magnitude);
            Vector3 dir = delta.normalized;
            Capsule(pos, out Vector3 bottom, out Vector3 top, out float radius);
            if (!Sweep(player, bottom, top, radius, dir, distance, out RaycastHit hit)) return dir;
            float facing = Vector3.Dot(dir, hit.normal);
            bool blocked = Core.FollowerCapabilityIngressMotionPolicy.WallBlocks(true, hit.normal.y, -facing, hit.distance);
            if (blocked && TraversalRecoveryPolicy.IsInitialOverlap(hit.distance, facing))
            {
                float narrow = Mathf.Max(0.18f, radius * 0.7f);
                bool narrowHit = Sweep(player, bottom, top, narrow, dir, distance, out RaycastHit n);
                bool narrowOverlap = narrowHit && TraversalRecoveryPolicy.IsInitialOverlap(n.distance, Vector3.Dot(dir, n.normal));
                bool narrowBlocked = narrowHit && !narrowOverlap &&
                    Core.FollowerCapabilityIngressMotionPolicy.WallBlocks(true, n.normal.y, -Vector3.Dot(dir, n.normal), n.distance);
                OverlapsIgnored++;
                if (narrowOverlap || !narrowBlocked) return dir;
                hit = n;
            }
            else if (!blocked) return dir;
            NoteDoor(hit.collider);
            float available = Mathf.Max(0f, hit.distance - 0.03f);
            if (available > TraversalRecoveryPolicy.MinUsefulSlideMeters) return dir; // the wall is still ahead; walk on
            if (TraversalRecoveryPolicy.TrySlideDirection(dir.x, dir.z, hit.normal.x, hit.normal.z, out float sx, out float sz, out float tangent))
            {
                var slide = new Vector3(sx, 0f, sz);
                float budget = TraversalRecoveryPolicy.SlideBudget(distance, tangent);
                bool slideHit = Sweep(player, bottom, top, Mathf.Max(0.18f, radius * 0.7f), slide, budget, out RaycastHit s);
                bool slideBlocked = slideHit && Core.FollowerCapabilityIngressMotionPolicy.WallBlocks(true, s.normal.y, -Vector3.Dot(slide, s.normal), s.distance);
                float slideAvailable = slideBlocked ? Mathf.Max(0f, s.distance - 0.03f) : budget;
                if (slideAvailable > TraversalRecoveryPolicy.MinUsefulSlideMeters) { Slides++; return slide; }
            }
            // Head-on contact: keep pushing along the corridor; the CharacterController owns real collision and
            // the no-progress rule ends a walk that cannot pass.
            WallClips++;
            return dir;
        }

        private void NoteDoor(Collider c)
        {
            try { if (c != null) { var d = c.GetComponentInParent<EFT.Interactive.Door>(); if (d != null) HitDoor = d; } } catch { }
        }

        private static void Capsule(Vector3 pos, out Vector3 bottom, out Vector3 top, out float radius)
        {
            radius = 0.3f;
            bottom = pos + Vector3.up * (radius + 0.3f);   // above a step
            top = pos + Vector3.up * (1.55f - radius);
        }

        private static readonly RaycastHit[] Hits = new RaycastHit[16];

        /// <summary>Nearest non-self hit of a capsule sweep against level geometry.</summary>
        private static bool Sweep(Player player, Vector3 bottom, Vector3 top, float radius, Vector3 dir, float distance, out RaycastHit nearest)
        {
            nearest = default(RaycastHit);
            if (distance <= 0f) return false;
            int n = Physics.CapsuleCastNonAlloc(bottom, top, radius, dir, Hits, distance, LayersMaskController.HighPolyWithTerrainMask, QueryTriggerInteraction.Ignore);
            bool found = false;
            float best = float.MaxValue;
            Transform self = player.Transform?.Original;
            for (int i = 0; i < n; i++)
            {
                Collider c = Hits[i].collider;
                if (c == null) continue;
                if (self != null && c.transform.IsChildOf(self)) continue;
                if (Hits[i].distance < best) { best = Hits[i].distance; nearest = Hits[i]; found = true; }
            }
            return found;
        }
    }
}
