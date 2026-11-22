#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Agent;
using BotTraversal.CoreV2.Knowledge;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>RC175: an obstacle near the player that a strong template would cross - a hypothesis, never published or walked.</summary>
    internal sealed class DiscoveryHypothesis
    {
        internal int Id;
        internal string Strategy, Template;
        internal Vector3 Entry, Exit, Face;
        internal Vector3 Axis;        // RC175b: the way it crosses
        internal int ColliderId;      // RC175b: the obstacle
        internal int Kind;            // RC175c: the probe that found it (DiscoveryPolicy.Seed / Reverse / Left / Right)
        internal float Height, Score;
        internal bool PlainComplete, SavesWay;
        internal float PlainLength, Straight;
    }

    /// <summary>
    /// RC175 (roadmap: automatic discovery, experimental): with F12 test tools "19" on, one probe every 0.5 s from a NavMesh
    /// point around the player (8 headings, 1 m and 3.5 m out), measured and planned the way a rescue is
    /// (ObstacleProbe / Generalizer). A Vault or Climb of a strong template, away from the known links, is kept as a hypothesis
    /// for this raid with the plain NavMesh way between its ends (does it save a detour?). Nothing is published, saved or
    /// walked: the hypotheses are written (v2.discovery), counted in the summary and drawn by the debug overlay. Rules in
    /// DiscoveryPolicy (pure).
    /// RC175c: a find queues follow-up probes straight at its face - its far side and the next one along it on either side -
    /// which run before the player's round (DiscoveryPolicy.FollowUps); the player's round is one probe every 0.25 s.
    /// </summary>
    internal static class DiscoveryScanner
    {
        private struct FollowUpProbe { internal int Kind, Step; internal V3 Entry, Exit, Way; }
        private static readonly Queue<FollowUpProbe> FollowUps = new Queue<FollowUpProbe>();
        internal static int FollowUpProbes, FollowUpFinds, FollowUpDropped;   // RC175c
        internal static int Squared, OffCentre;   // RC175d: measured again straight at the face; a find off the hit's centre
        private static int traces;                // RC175d: shape refusals and follow-ups written this raid
        internal const int MaxTraces = 160;
        private static string lastWhy;
        private static readonly HashSet<long> PlanTraced = new HashSet<long>();   // RC175d: one plan-refusal trace per 2 m cell, way and reason
        internal const int MaxPlanTraces = 200;   // RC175e: was 120 (raid 20261122-154702 reached it at 302 s of 495)
        internal static readonly List<TraversalEdge> KnownShown = new List<TraversalEdge>();   // RC175e: known links that held a probe back
        private static readonly HashSet<int> KnownShownIds = new HashSet<int>();
        internal static int ClimbsOver;   // RC175e: finds that climb over and down (Generalizer.ClimbsOver)
        internal static int StrongerTemplates;   // RC175f: plans kept by a strong template other than the highest-score one

        internal static readonly List<DiscoveryHypothesis> Hypotheses = new List<DiscoveryHypothesis>();
        private static readonly HashSet<long> Cells = new HashSet<long>();
        private static readonly HashSet<long> ShapeRefused = new HashSet<long>();   // RC175a: a cell and heading whose shape was refused
        internal static int ShapeChecks, ShapeRefusals, PlainInvalid;              // RC175a
        private static readonly Dictionary<string, int> Refused = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly NavMeshPath Path = new NavMeshPath();
        internal static int Probes, Hits, Plans, Shortcuts;
        internal static double MaxMs;
        private static float nextAt;
        private static int probe;
        private static readonly double TicksToMs = 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        internal static bool On => TestToolsHost.DiscoveryOn;

        private static int PlainAreas => NavMesh.AllAreas & ~global::BotTraversal.CoreV2.Topology.LinkRules.AllAreasMask;

        internal static void Reset()
        {
            Hypotheses.Clear(); Cells.Clear(); Refused.Clear(); ShapeRefused.Clear();
            Probes = Hits = Plans = Shortcuts = 0; MaxMs = 0.0; nextAt = 0f; probe = 0;
            ShapeChecks = ShapeRefusals = PlainInvalid = 0;   // RC175a
            FollowUps.Clear(); FollowUpProbes = FollowUpFinds = FollowUpDropped = 0;   // RC175c
            Squared = OffCentre = traces = 0; lastWhy = null; PlanTraced.Clear();   // RC175d
            KnownShown.Clear(); KnownShownIds.Clear(); ClimbsOver = 0;   // RC175e
            StrongerTemplates = 0;   // RC175f
        }

        internal static object Summary() => new
        {
            on = On, probes = Probes, hits = Hits, plans = Plans, hypotheses = Hypotheses.Count, shortcuts = Shortcuts,
            shapeChecks = ShapeChecks, shapeRefusals = ShapeRefusals, plainInvalid = PlainInvalid,   // RC175a
            followUps = new { probes = FollowUpProbes, finds = FollowUpFinds, dropped = FollowUpDropped, queued = FollowUps.Count },   // RC175c
            squared = Squared, offCentre = OffCentre, traces,   // RC175d
            knownShown = KnownShown.Count, climbsOver = ClimbsOver, landingsFurther = ObstacleProbe.LandingsFurther,   // RC175e
            strongerTemplates = StrongerTemplates,   // RC175f
            refused = new Dictionary<string, int>(Refused), maxMs = Math.Round(MaxMs, 2)
        };

        internal static void Tick(Player player, float now)
        {
            if (!On || player == null || now < nextAt) return;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { if (FollowUps.Count > 0) ProbeFollowUp(player); else ProbeOnce(player); }   // RC175c: the follow-ups first
            catch (Exception e) { Note("exception:" + e.GetType().Name); }
            nextAt = now + DiscoveryPolicy.Interval(FollowUps.Count > 0);   // RC175c
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * TicksToMs;
            if (ms > MaxMs) MaxMs = ms;
        }

        private static void Note(string why) { Refused.TryGetValue(why, out int n); Refused[why] = n + 1; lastWhy = why; }

        /// <summary>RC175d: a bounded trace of what the discovery saw (the next raid's analysis needs the single probes).</summary>
        private static void Trace(string what, object payload)
        {
            if (traces >= MaxTraces) return;
            traces++;
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event(what, null, payload);
        }

        private static void ProbeOnce(Player player)
        {
            int i = probe++;
            Vector3 forward = player.MovementContext?.PlayerRealForward ?? player.LookDirection;
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            forward.Normalize();
            Vector3 way = Quaternion.Euler(0f, RescueWarmPolicy.Yaw(DiscoveryPolicy.Heading(i)), 0f) * forward;
            Vector3 start = player.Position + way * DiscoveryPolicy.Ring(i);
            Probe(player, start, way, DiscoveryPolicy.Seed);
        }

        /// <summary>RC175c: the oldest follow-up; a side one that finds nothing new goes on once more along the face.</summary>
        private static void ProbeFollowUp(Player player)
        {
            FollowUpProbe f = FollowUps.Dequeue();
            FollowUpProbes++;
            DiscoveryPolicy.FollowUp(f.Kind, f.Entry, f.Exit, f.Way, f.Step, out V3 s, out V3 look);
            lastWhy = null;
            bool found = Probe(player, new Vector3(s.X, s.Y, s.Z), new Vector3(look.X, 0f, look.Z), f.Kind);
            Trace("v2.discovery.followUp", new { kind = KindName(f.Kind), step = f.Step, start = P(new Vector3(s.X, s.Y, s.Z)), look = P(new Vector3(look.X, 0f, look.Z)), found, why = found ? null : lastWhy });   // RC175d
            if (found) { FollowUpFinds++; return; }
            if (DiscoveryPolicy.GoesOn(f.Kind, f.Step - 1)) Queue(player, f.Kind, f.Step + 1, f.Entry, f.Exit, f.Way);
        }

        private static void Queue(Player player, int kind, int step, V3 entry, V3 exit, V3 way)
        {
            DiscoveryPolicy.FollowUp(kind, entry, exit, way, step, out V3 s, out _);
            float fromPlayer = (new Vector3(s.X, s.Y, s.Z) - player.Position).magnitude;
            if (!DiscoveryPolicy.Queues(FollowUps.Count, fromPlayer)) { FollowUpDropped++; return; }
            FollowUps.Enqueue(new FollowUpProbe { Kind = kind, Step = step, Entry = entry, Exit = exit, Way = way });
        }

        /// <summary>One probe from a point near start looking along way; true when it made a find (RC175c: was ProbeOnce's body).</summary>
        private static bool Probe(Player player, Vector3 start, Vector3 way, int kind)
        {
            string pre = kind == DiscoveryPolicy.Seed ? "" : "followUp:";   // RC175c: a follow-up's refusals apart
            if (!NavMesh.SamplePosition(start, out NavMeshHit nav, 1f, PlainAreas)) { Note(pre + "offNavMesh"); return false; }
            Probes++;
            ObstacleMeasure m = ObstacleProbe.Measure(nav.position, way, RescueProbePolicy.MaxReach);
            if (!m.Hit) { Note(pre + "noObstacle"); return false; }
            // RC175d: met at an angle - measured again straight at the face from the same point (DiscoveryPolicy.Squares)
            if (DiscoveryPolicy.Squares(DiscoveryShapePolicy.FaceCos(way.x, way.z, m.FaceNormal.X, m.FaceNormal.Z)))
            {
                V3 fw = DiscoveryPolicy.FaceWay(m.Axis, m.FaceNormal);
                Vector3 sq = new Vector3(fw.X, 0f, fw.Z);
                if (sq.sqrMagnitude > 0.25f)
                {
                    ObstacleMeasure m2 = ObstacleProbe.Measure(nav.position, sq, RescueProbePolicy.MaxReach);
                    if (m2.Hit) { m = m2; way = sq; Squared++; }
                }
            }
            Hits++;
            RescuePlan plan = Generalizer.Plan(in m, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors);
            if (plan.Ok) Plans++;
            // RC175f: any strong template of the action keeps it (the plan's own is the highest score, maybe a weak one)
            bool switched = Generalizer.PreferStrong(ref plan, in m, global::BotTraversal.CoreV2.Host.TemplateStore.Library, global::BotTraversal.CoreV2.Host.TemplateStore.Priors,
                                                     DiscoveryPolicy.MinSimilarity, DiscoveryPolicy.MinEstimate);
            if (switched) StrongerTemplates++;
            Vector3 face = new Vector3(m.FacePoint.X, m.FacePoint.Y, m.FacePoint.Z);
            Vector3 axis = new Vector3(m.Axis.X, 0f, m.Axis.Z);
            // RC175b: one cell per way and obstacle, so the other side of the same obstacle is a find of its own
            long cell = DiscoveryPolicy.CellKey(DiscoveryPolicy.Cell(face.x, face.z), DiscoveryPolicy.Sector(axis.x, axis.z), m.ColliderId);
            string why = DiscoveryPolicy.Judge(plan.Ok, plan.Strategy, plan.Similarity, plan.Estimate, NearKnown(face, axis, m.ColliderId, out TraversalEdge heldBy), Cells.Contains(cell), Hypotheses.Count);
            if (why == "nearKnownLink" && heldBy != null) ShowKnown(heldBy, face, m.Collider);   // RC175e
            if (why != null)
            {
                string reason = why == "notPlanned" ? "plan:" + plan.Refused : why;
                Note(pre + reason);
                // RC175d: which obstacle a plan was refused at, once per cell, way and reason (the held-back and seen ones are not)
                if (DiscoveryPolicy.TracesRefusal(why) && PlanTraced.Count < MaxPlanTraces && PlanTraced.Add(cell * 31L + reason.GetHashCode()))
                    Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("v2.discovery.plan", null, new
                    {
                        why = reason, kind = KindName(kind), collider = m.Collider, sector = DiscoveryPolicy.Sector(axis.x, axis.z), face = P(face), height = Math.Round(m.Height, 2),
                        thickness = float.IsNaN(m.Thickness) ? (double?)null : Math.Round(m.Thickness, 2), landingDy = float.IsNaN(m.LandingDy) ? (double?)null : Math.Round(m.LandingDy, 2),
                        strategy = plan.Strategy, template = plan.TemplateKey, similarity = Math.Round(plan.Similarity, 2), estimate = Math.Round(plan.Estimate, 2), detail = m.Detail,
                        headroom = float.IsNaN(m.Headroom) ? (double?)null : Math.Round(m.Headroom, 2), topOnNavMesh = m.TopOnNavMesh, landingOnNavMesh = m.LandingOnNavMesh,
                        landingTry = m.LandingTry   // RC175e
                    });
                return false;
            }
            // RC175a: the shape must let a body over (DiscoveryShapePolicy); a refused cell and heading is not measured again
            // RC175b: one per world way and obstacle; RC175d: in a 0.5 m cell (was the find's 2 m cell), the rest of the obstacle is measured
            long shapeKey = DiscoveryPolicy.CellKey(DiscoveryPolicy.ShapeCell(face.x, face.z), DiscoveryPolicy.Sector(axis.x, axis.z), m.ColliderId);
            if (ShapeRefused.Contains(shapeKey)) { Note(pre + "shapeSeen"); return false; }
            ShapeChecks++;
            ObstacleProbe.Shape shape = ObstacleProbe.MeasureShape(in m, plan.Strategy);
            string shapeWhy = DiscoveryShapePolicy.Judge(shape.Movable, shape.SidesHit, shape.SidesHigher, shape.TopSpread, shape.BodyBlocked);
            if (shapeWhy != null)
            {
                ShapeRefused.Add(shapeKey); ShapeRefusals++; Note(pre + "shape:" + shapeWhy);
                Trace("v2.discovery.shape", new { why = shapeWhy, kind = KindName(kind), collider = m.Collider, sector = DiscoveryPolicy.Sector(axis.x, axis.z), face = P(face), height = Math.Round(m.Height, 2),
                    rays = shape.Rays, higher = shape.SidesHigher, topSpread = float.IsNaN(shape.TopSpread) ? (double?)null : Math.Round(shape.TopSpread, 2), blocked = shape.BodyBlocked, blockedBy = shape.BlockedBy,
                    cos = Math.Round(DiscoveryShapePolicy.FaceCos(way.x, way.z, m.FaceNormal.X, m.FaceNormal.Z), 2) });   // RC175d
                return false;
            }
            if (!float.IsNaN(shape.Centre) && shape.Centre != 0f) OffCentre++;   // RC175d
            TraversalEdge e = RescueEdges.Build(in m, in plan, RescueEdges.IdBase, out string buildWhy);
            if (e == null) { Note(pre + "build:" + buildWhy); return false; }
            bool over = plan.Strategy == "Climb" && Generalizer.ClimbsOver(in m);   // RC175e
            Vector3 entry = new Vector3(e.Entry.X, e.Entry.Y, e.Entry.Z), exit = new Vector3(e.Exit.X, e.Exit.Y, e.Exit.Z);
            bool complete = false, calculated = false;
            float length = 0f;
            int cornerCount = 0;
            if (NavMesh.CalculatePath(entry, exit, PlainAreas, Path))
            {
                calculated = true;
                complete = Path.status == NavMeshPathStatus.PathComplete;
                Vector3[] corners = Path.corners;
                cornerCount = corners.Length;
                for (int c = 1; c < corners.Length; c++) length += Vector3.Distance(corners[c - 1], corners[c]);
            }
            // RC175a: no plain query between the ends (raid 20261122-094808: "complete": false, length 0 at a pallet tank) - the
            // ends are not on usable NavMesh, so nothing is learned from them
            if (!DiscoveryShapePolicy.PlainUsable(calculated, cornerCount, length)) { ShapeRefused.Add(shapeKey); PlainInvalid++; Note(pre + "plainInvalid"); return false; }
            Cells.Add(cell);
            float straight = Vector3.Distance(entry, exit);
            bool saves = DiscoveryPolicy.SavesWay(complete, length, straight);
            if (saves) Shortcuts++;
            var h = new DiscoveryHypothesis
            {
                Id = Hypotheses.Count + 1, Strategy = plan.Strategy, Template = plan.TemplateKey, Entry = entry, Exit = exit, Face = face, Axis = axis, ColliderId = m.ColliderId, Kind = kind,
                Height = m.Height, Score = plan.Score, PlainComplete = complete, PlainLength = length, Straight = straight, SavesWay = saves
            };
            Hypotheses.Add(h);
            if (over) ClimbsOver++;   // RC175e
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("v2.discovery", null, new
            {
                id = h.Id, strategy = h.Strategy, template = h.Template, score = Math.Round(plan.Score, 3), estimate = Math.Round(plan.Estimate, 3),
                similarity = Math.Round(plan.Similarity, 3), height = Math.Round(m.Height, 2), thickness = float.IsNaN(m.Thickness) ? (double?)null : Math.Round(m.Thickness, 2),
                landingDy = float.IsNaN(m.LandingDy) ? (double?)null : Math.Round(m.LandingDy, 2), collider = m.Collider, sector = DiscoveryPolicy.Sector(axis.x, axis.z),   // RC175b
                kind = KindName(kind),   // RC175c
                over, landingTry = m.LandingTry, headroom = float.IsNaN(m.Headroom) ? (double?)null : Math.Round(m.Headroom, 2),   // RC175e
                switched,   // RC175f: a strong template other than the highest-score one
                entry = P(entry), exit = P(exit), face = P(face), plain = new { complete, length = Math.Round(length, 1), straight = Math.Round(straight, 1) }, savesWay = saves,
                shape = new { sides = shape.SidesHit, higher = shape.SidesHigher, topSpread = float.IsNaN(shape.TopSpread) ? (double?)null : Math.Round(shape.TopSpread, 2), bodyRays = shape.BodyRays,
                              rays = shape.Rays, centre = float.IsNaN(shape.Centre) ? (double?)null : Math.Round(shape.Centre, 1) },   // RC175a; RC175d rays, centre
                player = P(player.Position)
            });
            // RC175c: straight at the face from here on - its far side, and the next one along it
            V3 faceWay = DiscoveryPolicy.FaceWay(m.Axis, m.FaceNormal);
            foreach (int k in DiscoveryPolicy.FollowUps(kind)) Queue(player, k, 1, e.Entry, e.Exit, faceWay);
            return true;
        }

        /// <summary>RC175e: a known link that held a probe back is drawn (DebugOverlay) and written once.</summary>
        private static void ShowKnown(TraversalEdge k, Vector3 face, string collider)
        {
            if (KnownShown.Count >= DiscoveryPolicy.MaxKnownShown || !KnownShownIds.Add(k.Id)) return;
            KnownShown.Add(k);
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("v2.discovery.known", null, new
            {
                id = k.Id, kind = k.Kind.ToString(), height = KnownHeight(k) is float hk && !float.IsNaN(hk) ? Math.Round(hk, 2) : (double?)null,
                entry = P(new Vector3(k.Entry.X, k.Entry.Y, k.Entry.Z)), exit = P(new Vector3(k.Exit.X, k.Exit.Y, k.Exit.Z)), face = P(face), collider
            });
        }

        /// <summary>RC175e: a known Vault / Climb's top above its entry (its native height); NaN for the other kinds.</summary>
        internal static float KnownHeight(TraversalEdge k) => k != null && k.Vault != null ? k.Vault.Height : float.NaN;

        private static string KindName(int kind)
            => kind == DiscoveryPolicy.Reverse ? "reverse" : kind == DiscoveryPolicy.Left ? "left" : kind == DiscoveryPolicy.Right ? "right" : "seed";

        /// <summary>
        /// Within 2 m of a known link's entry or exit (imported or published this raid), or of another find - RC175b: only one
        /// that crosses the same way, and a find on another obstacle only within 0.6 m (DiscoveryPolicy.HoldsBack).
        /// </summary>
        private static bool NearKnown(Vector3 face, Vector3 axis, int colliderId, out TraversalEdge heldBy)
        {
            heldBy = null;   // RC175e: the known link that held it back (null: none, or a find)
            List<TraversalEdge> known = global::BotTraversal.CoreV2.Host.CoreV2Host.ImportedEdges;
            if (known != null)
                foreach (TraversalEdge k in known)
                {
                    if (k == null) continue;
                    float d = (float)Math.Sqrt(Math.Min(Sq(face, k.Entry), Sq(face, k.Exit)));
                    if (DiscoveryPolicy.HoldsBack(d, DiscoveryPolicy.SameWay(k.Axis.X, k.Axis.Z, axis.x, axis.z), true)) { heldBy = k; return true; }
                }
            foreach (DiscoveryHypothesis h in Hypotheses)
                if (DiscoveryPolicy.HoldsBack((h.Face - face).magnitude, DiscoveryPolicy.SameWay(h.Axis.x, h.Axis.z, axis.x, axis.z), colliderId == 0 || h.ColliderId == colliderId)) return true;
            return false;
        }

        private static float Sq(Vector3 a, V3 b) { float x = a.x - b.X, y = a.y - b.Y, z = a.z - b.Z; return x * x + y * y + z * z; }

        private static object P(Vector3 v) => new[] { Math.Round(v.x, 2), Math.Round(v.y, 2), Math.Round(v.z, 2) };
    }
}
