#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC170e: the legacy skill evidence of one record ({map}.skillevidence.json "Records", read only).</summary>
    internal struct SkillEvidence
    {
        public int Attempts, Successes, Failures, Consecutive;
    }

    /// <summary>RC170e: Core v2's own outcomes for one link in the running release (<see cref="OutcomeLedger"/>).</summary>
    internal struct V2Outcomes
    {
        public int Attempts, Crossed, Partial, Failed;
    }

    /// <summary>
    /// RC170e pure learning hygiene (offline-tested). Raid 20261114-112235 (vault sweep on RC170d): the links the sweep
    /// still skipped were neighbours on the same fence (#9 / #10 / #119, #117 / #125, #6 / #128 ...): the planned route
    /// took the other record of the same crossing. The import also used only FailedExecutions of nativeproven.json, which
    /// the legacy writer never fills (0 everywhere); the real counts are in skillevidence.json (#25 13 of 31 failed, #110
    /// 2 of 3, #117 18 of 86). Bot-only records without an obstacle (#114, the vault at the end of the WalkThrough by
    /// the bridge, #131, #144) and a record ending at the world origin (#144) were imported like demonstrations.
    ///
    /// The legacy files stay untouched (Data/Learning is read only): a record is quarantined at import, and the links
    /// Core v2 itself crosses are counted in its own ledger (Data/CoreV2/{map}.v2outcomes.json). Rules, in order:
    /// endpointInvalid, noDemonstratedObstacle (Vault / Climb never shown by the player and without an obstacle),
    /// approachReversed (Vault / Climb whose learned approach runs against its span), coreV2FailureRate (4+ Core v2
    /// attempts in this release, under half crossed), then, only while Core v2 has no verdict of its own for the link,
    /// neverSucceeded and legacyMostlyFailed (3+ legacy attempts, failures at least the successes). Walk records keep
    /// only the first rule (the walk backbone; their legacy counts describe the old follower, not the lane).
    /// After validation the Vault / Climb links that remain are deduplicated: of the records of one crossing (entry and
    /// exit within 1.5 m, same direction) the best scored stays, the others are "duplicate".
    /// </summary>
    internal static class LearningHygiene
    {
        internal const float OriginMetres = 0.05f;
        internal const int LegacyMinAttempts = 3;
        internal const int V2MinAttempts = 4;
        internal const float V2MinCrossedRate = 0.5f;
        internal const float DuplicateMetres = 1.5f;
        internal const float DuplicateVertical = 0.6f;
        internal const float DuplicateAxisDot = 0.7f;
        internal const float ReversedApproachDot = -0.5f;
        internal const float ReversedMinSpan = 0.6f;

        /// <summary>A usable recorded point: a number, and not the world origin (an unset vector written as zero).</summary>
        internal static bool EndpointValid(V3 p)
        {
            if (float.IsNaN(p.X) || float.IsNaN(p.Y) || float.IsNaN(p.Z) || float.IsInfinity(p.X) || float.IsInfinity(p.Y) || float.IsInfinity(p.Z)) return false;
            return !(Math.Abs(p.X) < OriginMetres && Math.Abs(p.Y) < OriginMetres && Math.Abs(p.Z) < OriginMetres);
        }

        /// <summary>The learned approach runs against the span from entry to exit (both long enough to tell).</summary>
        internal static bool ApproachReversed(V3 entry, V3 exit, V3 approach)
        {
            V3 span = exit - entry;
            if (span.PlanarLength < ReversedMinSpan) return false;
            if (float.IsNaN(approach.X) || float.IsNaN(approach.Z) || approach.PlanarLength < 0.5f) return false;
            V3 s = span.PlanarUnit, a = approach.PlanarUnit;
            return s.X * a.X + s.Z * a.Z < ReversedApproachDot;
        }

        /// <summary>Has Core v2 a verdict of its own for the link in this release (enough attempts)?</summary>
        internal static bool V2Decides(bool hasV2, V2Outcomes v2) => hasV2 && v2.Attempts >= V2MinAttempts;

        /// <summary>The quarantine reason of one record, or null.</summary>
        internal static string Quarantine(EdgeClass cls, V3 entry, V3 exit, V3 approach, bool playerValidated, string obstacleName,
            bool hasEvidence, SkillEvidence ev, bool hasV2, V2Outcomes v2)
        {
            if (!EndpointValid(entry) || !EndpointValid(exit)) return "endpointInvalid";
            if (cls == EdgeClass.Walk) return null;
            if (cls == EdgeClass.VaultClimb && !playerValidated && string.IsNullOrEmpty(obstacleName)) return "noDemonstratedObstacle";
            if (cls == EdgeClass.VaultClimb && ApproachReversed(entry, exit, approach)) return "approachReversed";
            if (V2Decides(hasV2, v2)) return v2.Crossed < V2MinCrossedRate * v2.Attempts ? "coreV2FailureRate" : null;
            if (hasEvidence)
            {
                if (ev.Attempts >= 1 && ev.Successes == 0 && ev.Failures > 0) return "neverSucceeded";
                if (ev.Attempts >= LegacyMinAttempts && ev.Failures >= ev.Successes) return "legacyMostlyFailed";
            }
            return null;
        }

        /// <summary>
        /// Rank of a record among the records of one crossing: legacy successes discounted by the squared failure rate,
        /// then Core v2's own crossings (+20 each) and failures (-30 each, a partial -15) in this release.
        /// </summary>
        internal static float Score(int successes, int failures, bool hasV2, V2Outcomes v2)
        {
            int attempts = Math.Max(0, successes) + Math.Max(0, failures);
            float rate = attempts > 0 ? (float)Math.Max(0, failures) / attempts : 0f;
            float score = Math.Max(0, successes) * (1f - rate) * (1f - rate);
            if (hasV2) score += 20f * v2.Crossed - 30f * v2.Failed - 15f * v2.Partial;
            return score;
        }

        /// <summary>Two records describe the same crossing: entry and exit within 1.5 m (0.6 m height), same direction.</summary>
        internal static bool SameCrossing(V3 aEntry, V3 aExit, V3 aAxis, V3 bEntry, V3 bExit, V3 bAxis)
        {
            if ((aEntry - bEntry).PlanarLength > DuplicateMetres || Math.Abs(aEntry.Y - bEntry.Y) > DuplicateVertical) return false;
            if ((aExit - bExit).PlanarLength > DuplicateMetres || Math.Abs(aExit.Y - bExit.Y) > DuplicateVertical) return false;
            V3 a = aAxis.PlanarUnit, b = bAxis.PlanarUnit;
            return a.X * b.X + a.Z * b.Z >= DuplicateAxisDot;
        }

        /// <summary>The successes and failures a record is ranked by: the skill evidence when there is any.</summary>
        internal static void Counts(TraversalEdge e, out int successes, out int failures)
        {
            if (e.HasEvidence && e.Evidence.Attempts > 0) { successes = e.Evidence.Successes; failures = e.Evidence.Failures; }
            else { successes = e.NativeSuccesses; failures = e.Failures; }
        }

        internal static float ScoreOf(TraversalEdge e)
        {
            Counts(e, out int s, out int f);
            return Score(s, f, e.HasV2, e.V2);
        }

        /// <summary>Import step: evidence and Core v2 counts onto each edge, and its quarantine reason. Returns the count.</summary>
        internal static int Apply(List<TraversalEdge> edges, Dictionary<string, SkillEvidence> evidence, Dictionary<string, V2Outcomes> v2)
        {
            int quarantined = 0;
            if (edges == null) return 0;
            foreach (TraversalEdge e in edges)
            {
                e.HasEvidence = evidence != null && e.Key != null && evidence.TryGetValue(e.Key, out e.Evidence);
                e.HasV2 = v2 != null && e.Key != null && v2.TryGetValue(e.Key, out e.V2);
                e.Quarantine = Quarantine(e.Class, e.Entry, e.Exit, e.Approach, e.PlayerValidated, e.ObstacleName, e.HasEvidence, e.Evidence, e.HasV2, e.V2);
                if (e.Quarantine != null) quarantined++;
            }
            return quarantined;
        }

        /// <summary>
        /// After validation: among the publishable Vault / Climb edges, the records of one crossing keep only the best
        /// (score, then the lower id); the others stop being publishable with reason "duplicate". Returns the count.
        /// </summary>
        internal static int Dedupe(List<TraversalEdge> edges)
        {
            if (edges == null) return 0;
            var candidates = new List<TraversalEdge>();
            foreach (TraversalEdge e in edges)
                if (e.Publishable && e.Class == EdgeClass.VaultClimb) candidates.Add(e);
            candidates.Sort((a, b) =>
            {
                int c = ScoreOf(b).CompareTo(ScoreOf(a));
                return c != 0 ? c : a.Id.CompareTo(b.Id);
            });
            var kept = new List<TraversalEdge>();
            int dropped = 0;
            foreach (TraversalEdge e in candidates)
            {
                TraversalEdge keeper = null;
                foreach (TraversalEdge k in kept)
                    if (SameCrossing(k.Entry, k.Exit, k.Axis, e.Entry, e.Exit, e.Axis)) { keeper = k; break; }
                if (keeper == null) { kept.Add(e); continue; }
                e.Publishable = false;
                e.Reason = "duplicate";
                e.DuplicateOf = keeper.Id;
                e.ReasonDetail = "of #" + keeper.Id + " score " + ScoreOf(e).ToString("0.0") + " < " + ScoreOf(keeper).ToString("0.0");
                dropped++;
            }
            return dropped;
        }
    }
}
