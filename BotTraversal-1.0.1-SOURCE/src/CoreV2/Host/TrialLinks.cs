#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC181 trial links (<see cref="TrialLinkPolicy"/>): the ledger's counts onto the edges at import, the crossings of
    /// trial links as they happen (v2.trial), and a trial link a bot failed taken off the NavMesh for the rest of the raid.
    /// </summary>
    internal static class TrialLinks
    {
        internal static int Published, Crossed, Failed, Withdrawn, Attached;

        internal static void ResetRaid() { Published = Crossed = Failed = Withdrawn = Attached = 0; }

        /// <summary>At import: per key, the older releases' crossings and every attempt that did not cross.</summary>
        internal static void Attach(List<TraversalEdge> edges, Dictionary<string, int[]> counts)
        {
            Attached = 0;
            if (edges == null) return;
            foreach (TraversalEdge e in edges)
            {
                e.PriorCrossed = 0; e.LedgerFailures = 0;
                if (e?.Key == null || counts == null || !counts.TryGetValue(e.Key, out int[] c) || c == null || c.Length < 2) continue;
                e.PriorCrossed = c[0]; e.LedgerFailures = c[1];
                Attached++;
            }
        }

        /// <summary>One finished crossing of a published link (TraversalAgent.NoteOutcome); only trial links are counted here.</summary>
        internal static void NoteOutcome(TraversalEdge e, BotOwner bot, string outcome, bool general)
        {
            if (e == null || !e.Trial) return;
            if (string.Equals(outcome, "crossed", StringComparison.Ordinal)) Crossed++;
            else Failed++;
            bool withdraw = TrialLinkPolicy.Withdraws(true, outcome);
            bool withdrawn = withdraw && PrivateLinkPublisher.Withdraw(e.Id, "trialFailed");
            if (withdrawn) Withdrawn++;
            V2Log.Event("v2.trial", bot, new
            {
                edgeId = e.Id, kind = e.Kind.ToString(), outcome, general, withdrawn,
                proofsBefore = TrialLinkPolicy.Proofs(PublishPolicy.Proofs(e), e.PriorCrossed),
                minimum = PublishPolicy.MinNativeSuccesses(e.Class), failuresBefore = e.Failures + e.LedgerFailures
            });
        }

        internal static object Summary() => new { published = Published, crossed = Crossed, failed = Failed, withdrawn = Withdrawn, ledgerKeys = Attached };
    }
}
