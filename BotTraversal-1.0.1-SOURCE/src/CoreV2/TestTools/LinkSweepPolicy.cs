#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>How one sweep attempt ended.</summary>
    internal enum SweepOutcome
    {
        Crossed,        // the agent crossed the link by itself
        Partial,        // finished by the arbiter's unstick (counts as a pass, listed apart)
        Failed,         // the agent tried and failed, or the attempt timed out
        LinkNotUsed,    // the bot reached its target (or the run ended) without crossing the link: unverified
        Unrouted        // no start point whose route uses the link: unverified
    }

    /// <summary>
    /// RC169h: the per-link sweep of the F12 test tools (pure rules, offline-tested). The sweep sends one test bot
    /// through every published link in turn, several times each, and reports the result of each link on its own: the
    /// G1 quality gate (docs/CoreV2-QualityReview-RC169f_zh-TW.md) needs per-link numbers, and nine raids of hand-sent
    /// targets reached 11 of about 100 published links.
    /// </summary>
    internal static class LinkSweepPolicy
    {
        internal const int DefaultAttempts = 3, MinAttempts = 1, MaxAttempts = 10;
        internal const int GateMinAttempts = 3;              // G1: attempts a link needs before it can pass
        internal const float GateMinRate = 0.90f;            // G1: success rate
        internal const float AttemptTimeoutSeconds = 75f;    // queue + walk + crossing + rejoin
        internal const float PlaceWaitSeconds = 0.8f;        // after the teleport, before the target is sent
        internal const float BetweenSeconds = 1.0f;          // after an attempt, before the next placement
        internal const float BusyWaitSeconds = 15f;          // the agent must be idle again before the next placement
        internal const int MaxUnusedInARow = 3;              // LinkNotUsed / Unrouted attempts before the link is given up
        internal const float RingMetres = 5f;

        private static readonly float[] BackMetres = { 7f, 5f, 3.5f };
        private static readonly float[] RingDegrees = { 45f, -45f, 90f, -90f };
        // RC170d: last, close behind the entry. Raid 20261114-100923: 17 of 48 Vault links were given up because the
        // route from every start 3.5 - 7 m back ran over a neighbouring link of the same fence (#26, #138, #36 -> #128;
        // #15 -> #22; #16, #12 -> #134). From 2 and 1.2 m back the link under test is the short way.
        private static readonly float[] NearMetres = { 2f, 1.2f };
        private static readonly float[] PastMetres = { 3f, 2f, 1f, 0.5f };

        /// <summary>RC170d: how long a target run that "arrived" while the agent is still crossing the link under
        /// test waits for the agent's own note (the run's arrival radius reaches over the settle point).</summary>
        internal const float DeferredRunSeconds = 12f;

        /// <summary>
        /// RC170d: a run that ended on its own is read only once the agent is done with the link under test. Raid
        /// 20261114-100923: 7 attempts (#132 x3, #27 x3, #109) were counted "LinkNotUsed" while the agent was in the
        /// middle of crossing that link (landing / settling inside the run's 2 m arrival radius).
        /// </summary>
        internal static bool DefersRunEnd(string runOutcome, int agentEdge, int currentEdge)
            => runOutcome == "arrived" && currentEdge >= 0 && agentEdge == currentEdge;

        /// <summary>Walk, Drop and (RC170) Vault/Climb have executors; RC171: Jump too.</summary>
        internal static bool Executable(int edgeClass) => edgeClass == 0 || edgeClass == 1 || edgeClass == 2 || edgeClass == 3;

        /// <summary>
        /// RC170c: the route is planned from every start candidate before the bot moves, so "no start point" and "no
        /// route from any start uses the link" do not change on the next attempt: the link is given up at once
        /// (unverified), without the two more attempts that only moved the bot around.
        /// </summary>
        internal static bool GivesUpAtOnce(string reason) => reason == "noStartPoint" || reason == "routeDoesNotUseLink";

        /// <summary>
        /// RC170h: a Drop link that is the same crossing as the Vault / Climb under test (entry and exit both within this,
        /// axes within about 37 degrees) is held too. Raid 20261115-192106: the gate Vault #153 (285.0, 3.7, -172.0) ->
        /// (286.9, 3.38, -172.0) shares its entry with the DropDown #83 (exit 0.42 m away); every plan went over #83 and
        /// #153 was never swept ("routeDoesNotUseLink", 0 of 1). A Drop further away may be a step of the route and stays.
        /// </summary>
        internal const float DropTwinMetres = 0.75f;
        internal const float DropTwinMinAxisDot = 0.8f;

        /// <summary>
        /// RC170h: how far the body may have moved between the placement teleport and the target (the route is
        /// computed from where the body is). Raid 20261115-192106: median 1.9 m, up to 4.4 m - BotMover kept walking the
        /// last attempt's path after the teleport; #15 went from the entry side through the wall to the exit side in
        /// the 0.8 s wait and the route then needed no link ("issuedRouteDiffers", the user saw it pass through).
        /// </summary>
        internal const float PlaceDriftMetres = 0.75f;
        internal const int MaxPlaceRetries = 1;

        internal static bool Drifted(float metres) => metres > PlaceDriftMetres;

        /// <summary>
        /// RC171b: a link the planned route takes INSTEAD of the one under test (raid 20261116-103339: Jump #102 routed over
        /// Vault #130, #96 over #142, #97 over #133, #101 over #111, #99 over #146 - all "routeDoesNotUseLink"). Held and the
        /// route planned again, at most twice per start point: a non-Walk link (Walk chains may be needed in series) whose
        /// entry and exit both lie within 8 m of the tested link's, in the same direction. Any class (Vault for a Jump).
        /// </summary>
        internal const float CompetitorMetres = 8f;
        internal const int MaxCompetitorRounds = 2;

        internal static bool HoldsCompetitor(int testedClass, int otherClass, float entryMetres, float exitMetres)
            => testedClass != 0 && otherClass != 0 &&
               !float.IsNaN(entryMetres) && !float.IsNaN(exitMetres) &&
               entryMetres <= CompetitorMetres && exitMetres <= CompetitorMetres;

        /// <summary>RC170f: a neighbour whose entry and exit both lie this close to the tested link's is held off the NavMesh for the attempt.</summary>
        internal const float HoldNeighbourMetres = 6f;
        /// <summary>RC170f: ... and that crosses the same way (cosine of the angle between the two link axes).</summary>
        internal const float HoldMinAxisDot = 0.5f;

        /// <summary>
        /// RC170f: hold this published link while the tested one is swept? Only Vault / Climb links crossing the same
        /// obstacle the same way (a long wall with a link every few metres, raid 20261115-135430: #22 issued over #12 /
        /// #15, #9 over #130, #142 over #115). Walk, Drop and Jump links stay: a route may need them in series (a Walk
        /// chain such as #215 -> #214, a Walk -> Drop chain) to reach the link under test.
        /// RC171: a Jump under test holds the Jump links crossing the same gap the same way (Customs #96 - #104: eight
        /// parallel jumps 1.5 - 3 m apart over the same ditch), as Vault / Climb does.
        /// </summary>
        internal static bool HoldsNeighbour(int testedClass, int otherClass, float entryMetres, float exitMetres, float axisDot)
            => (testedClass == 2 || testedClass == 3) && otherClass == testedClass && entryMetres <= HoldNeighbourMetres && exitMetres <= HoldNeighbourMetres && axisDot >= HoldMinAxisDot
               || HoldsDropTwin(testedClass, otherClass, entryMetres, exitMetres, axisDot);   // RC170h

        /// <summary>RC170h: the Drop link that is the same crossing as the Vault / Climb under test.</summary>
        internal static bool HoldsDropTwin(int testedClass, int otherClass, float entryMetres, float exitMetres, float axisDot)
            => testedClass == 2 && otherClass == 1 && entryMetres <= DropTwinMetres && exitMetres <= DropTwinMetres && axisDot >= DropTwinMinAxisDot;

        internal static int StartCandidateCount => BackMetres.Length + RingDegrees.Length + NearMetres.Length;
        internal static int TargetCandidateCount => PastMetres.Length;

        /// <summary>
        /// The k-th place to start from, relative to the staging point: first straight back along the link axis
        /// (7, 5, 3.5 m), then 5 m away at 45 and 90 degrees either side of "back" (entry side only), then (RC170d)
        /// 2 and 1.2 m straight back.
        /// </summary>
        internal static void StartOffset(int k, float axisX, float axisZ, out float dx, out float dz)
        {
            Unit(ref axisX, ref axisZ);
            float bx = -axisX, bz = -axisZ;
            if (k < 0) k = 0;
            if (k < BackMetres.Length) { dx = bx * BackMetres[k]; dz = bz * BackMetres[k]; return; }
            int near = k - BackMetres.Length - RingDegrees.Length;
            if (near >= 0) { float m = NearMetres[Math.Min(near, NearMetres.Length - 1)]; dx = bx * m; dz = bz * m; return; }
            float deg = RingDegrees[Math.Min(k - BackMetres.Length, RingDegrees.Length - 1)];
            double r = deg * Math.PI / 180.0;
            double c = Math.Cos(r), s = Math.Sin(r);
            dx = (float)((bx * c - bz * s) * RingMetres);
            dz = (float)((bx * s + bz * c) * RingMetres);
        }

        /// <summary>The k-th target, relative to the settle point: along the axis, 3, 2, 1, 0.5 m past it.</summary>
        internal static void TargetOffset(int k, float axisX, float axisZ, out float dx, out float dz)
        {
            Unit(ref axisX, ref axisZ);
            float past = PastMetres[Math.Max(0, Math.Min(k, PastMetres.Length - 1))];
            dx = axisX * past; dz = axisZ * past;
        }

        private static void Unit(ref float x, ref float z)
        {
            float m = (float)Math.Sqrt(x * x + z * z);
            if (m < 1e-4f || float.IsNaN(m)) { x = 0f; z = 1f; return; }
            x /= m; z /= m;
        }

        // ---------------- which links ----------------

        internal sealed class Filter
        {
            internal readonly HashSet<int> Ids = new HashSet<int>();
            internal readonly List<int[]> Ranges = new List<int[]>();
            internal int ClassMask;                    // 0 = every class
            internal bool All => Ids.Count == 0 && Ranges.Count == 0 && ClassMask == 0;
            internal string Text = "";
        }

        /// <summary>"" or "all": every link. Else a list of ids ("153,159"), ranges ("150-160") and class names (walk, drop, vault, climb, jump).</summary>
        internal static Filter ParseFilter(string text)
        {
            var f = new Filter { Text = (text ?? "").Trim() };
            if (f.Text.Length == 0 || string.Equals(f.Text, "all", StringComparison.OrdinalIgnoreCase)) return f;
            foreach (string raw in f.Text.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string t = raw.Trim().TrimStart('#');
                int dash = t.IndexOf('-');
                if (dash > 0 && int.TryParse(t.Substring(0, dash), out int a) && int.TryParse(t.Substring(dash + 1), out int b)) f.Ranges.Add(new[] { Math.Min(a, b), Math.Max(a, b) });
                else if (int.TryParse(t, out int id)) f.Ids.Add(id);
                else
                {
                    switch (t.ToLowerInvariant())
                    {
                        case "walk": f.ClassMask |= 1 << 0; break;
                        case "drop": f.ClassMask |= 1 << 1; break;
                        case "vault": case "climb": case "vaultclimb": f.ClassMask |= 1 << 2; break;
                        case "jump": f.ClassMask |= 1 << 3; break;
                    }
                }
            }
            return f;
        }

        /// <summary>RC170g: one asked number that is not swept, said plainly.</summary>
        internal static string NotSweptReason(int id, bool imported, bool published, string kind, int edgeClass, string reason)
        {
            if (!imported) return "#" + id + " is no link on this map";
            if (!published) return "#" + id + " (" + kind + ") is not published this raid: " + (reason ?? "unknown");
            if (!Executable(edgeClass)) return "#" + id + " (" + kind + ") cannot be swept yet";
            return "#" + id + " (" + kind + ") is published";
        }

        internal static bool Matches(Filter f, int id, int edgeClass)
        {
            if (f == null || f.All) return true;
            if (f.Ids.Contains(id)) return true;
            foreach (int[] r in f.Ranges) if (id >= r[0] && id <= r[1]) return true;
            return f.ClassMask != 0 && (f.ClassMask & (1 << edgeClass)) != 0;
        }

        /// <summary>Indices in nearest-neighbour order from a start point (the bot does not cross the map between links).</summary>
        internal static int[] OrderNearest(float[] xs, float[] zs, float startX, float startZ)
        {
            int n = xs.Length;
            var order = new int[n];
            var used = new bool[n];
            float cx = startX, cz = startZ;
            for (int i = 0; i < n; i++)
            {
                int best = -1; float bd = float.MaxValue;
                for (int j = 0; j < n; j++)
                {
                    if (used[j]) continue;
                    float d = (xs[j] - cx) * (xs[j] - cx) + (zs[j] - cz) * (zs[j] - cz);
                    if (d < bd) { bd = d; best = j; }
                }
                used[best] = true; order[i] = best; cx = xs[best]; cz = zs[best];
            }
            return order;
        }

        // ---------------- the book ----------------

        internal sealed class EdgeStats
        {
            internal int Id, Class;
            internal int Crossed, Partial, Failed, LinkNotUsed, Unrouted, UnusedInARow;
            internal int Wanted, Started;
            internal bool GivenUp;
            internal string GiveUpReason;
            internal float SecondsTotal;
            internal readonly List<string> Reasons = new List<string>();

            internal int Counted => Crossed + Partial + Failed;
            internal float Rate => Counted == 0 ? 0f : (float)(Crossed + Partial) / Counted;
            internal bool Finished => GivenUp || Started >= Wanted;

            /// <summary>"pass": G1 met; "fail": the rate is under G1 with a failure; "unverified": too few counted attempts.</summary>
            internal string Verdict()
            {
                if (Counted >= GateMinAttempts && Rate >= GateMinRate) return "pass";
                if (Failed > 0 && Rate < GateMinRate) return "fail";
                return "unverified";
            }
        }

        internal sealed class SweepBook
        {
            private readonly List<EdgeStats> edges = new List<EdgeStats>();
            private int cursor;

            internal SweepBook(IList<int> ids, IList<int> classes, int attempts)
            {
                attempts = Math.Max(MinAttempts, Math.Min(MaxAttempts, attempts));
                for (int i = 0; i < ids.Count; i++) edges.Add(new EdgeStats { Id = ids[i], Class = classes[i], Wanted = attempts });
            }

            internal IList<EdgeStats> Edges => edges;
            internal int Total => edges.Count;
            internal int Done { get { int n = 0; foreach (var e in edges) if (e.Finished) n++; return n; } }
            internal bool Complete => Done == edges.Count;

            /// <summary>The edge being worked on and its attempt number (1-based), or false when the sweep is complete.</summary>
            internal bool Next(out EdgeStats edge, out int attempt)
            {
                edge = null; attempt = 0;
                while (cursor < edges.Count && edges[cursor].Finished) cursor++;
                if (cursor >= edges.Count) return false;
                edge = edges[cursor];
                attempt = edge.Started + 1;
                return true;
            }

            /// <summary>Count the attempt just made on the current edge. Returns true when this was the edge's last.</summary>
            internal bool Record(SweepOutcome outcome, string reason, float seconds)
            {
                EdgeStats e = edges[Math.Min(cursor, edges.Count - 1)];
                e.Started++;
                e.SecondsTotal += Math.Max(0f, seconds);
                switch (outcome)
                {
                    case SweepOutcome.Crossed: e.Crossed++; e.UnusedInARow = 0; break;
                    case SweepOutcome.Partial: e.Partial++; e.UnusedInARow = 0; break;
                    case SweepOutcome.Failed: e.Failed++; e.UnusedInARow = 0; break;
                    case SweepOutcome.LinkNotUsed: e.LinkNotUsed++; e.UnusedInARow++; break;
                    default: e.Unrouted++; e.UnusedInARow++; break;
                }
                if (!string.IsNullOrEmpty(reason) && outcome != SweepOutcome.Crossed && e.Reasons.Count < 6) e.Reasons.Add(reason);
                if (e.UnusedInARow >= MaxUnusedInARow) { e.GivenUp = true; e.GiveUpReason = outcome == SweepOutcome.Unrouted ? "noRouteUsesLink" : "linkNotUsed"; }
                if (outcome == SweepOutcome.Unrouted && GivesUpAtOnce(reason)) { e.GivenUp = true; e.GiveUpReason = reason; }
                return e.Finished;
            }

            /// <summary>Give up the current edge at once (the link was revoked, or its start cannot be reached).</summary>
            internal void GiveUp(string reason)
            {
                if (cursor >= edges.Count) return;
                edges[cursor].GivenUp = true;
                edges[cursor].GiveUpReason = reason;
            }

            internal Dictionary<string, int> Verdicts()
            {
                var d = new Dictionary<string, int> { { "pass", 0 }, { "fail", 0 }, { "unverified", 0 } };
                foreach (var e in edges) d[e.Verdict()]++;
                return d;
            }
        }
    }
}
