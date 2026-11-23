#nullable disable
using System;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>
    /// RC181 trial links (PIT optional; the user's choice of 2026-11-23). Without PIT followers no bot proves a new
    /// demonstration, so an edge below its class minimum of proofs (Walk 1, Drop / Vault / Climb 2, Jump 3) that passes
    /// every other gate is published as a trial link: the bots may take it, and each natural crossing by any bot is a proof
    /// (the outcome ledger). Crossings of older releases count too (a new release used to start the proofs again), so a
    /// trial link becomes a full one once its proofs reach the minimum. A trial link that a bot fails (or only half crosses)
    /// is taken off the NavMesh for the rest of the raid; two failures over all raids and it is no longer tried
    /// ("trialFailedTwice") until the player's demonstrations or a bot's success make it a full link. Pure.
    /// </summary>
    internal static class TrialLinkPolicy
    {
        internal const int MaxFailures = 2;
        internal const string FailedTwice = "trialFailedTwice";

        /// <summary>The proofs a link is judged by: this release's (PublishPolicy.Proofs) and the crossings of older releases.</summary>
        internal static int Proofs(int proofs, int priorCrossed) => Math.Max(0, proofs) + Math.Max(0, priorCrossed);

        /// <summary>Below the class minimum: a trial link (when the gate lets it).</summary>
        internal static bool IsTrial(int proofs, int minimum) => proofs < minimum;

        /// <summary>The gate of a link below its minimum: null publishes it as a trial link; otherwise the reason it is not.</summary>
        internal static string Gate(int failures) => Math.Max(0, failures) >= MaxFailures ? FailedTwice : null;

        /// <summary>A trial link's crossing that was not a full success takes it off the NavMesh for the raid.</summary>
        internal static bool Withdraws(bool trial, string outcome)
            => trial && (string.Equals(outcome, "failed", StringComparison.Ordinal) || string.Equals(outcome, "partial", StringComparison.Ordinal));

        /// <summary>From the ledger's counts: the crossings of older releases, and every attempt of any release that did not cross.</summary>
        internal static void FromLedger(int attempts, int crossed, int priorAttempts, int priorCrossed, out int prior, out int failures)
        {
            prior = Math.Max(0, priorCrossed);
            failures = Math.Max(0, priorAttempts - priorCrossed) + Math.Max(0, attempts - crossed);
        }
    }
}
