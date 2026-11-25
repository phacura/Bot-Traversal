#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Arbitration
{
    internal struct RecoveryTicket
    {
        public long Generation;
        public RecoveryStep Step;
        public float FailedAt, IssuedAt, StepDeadline, FinalDeadline;   // FinalDeadline = failure + 8 s
        public V3 GoalAtIssue;
        public int EdgeId;
        public FailureReport Failure;
        public string SkippedBecause;
        public bool Final;
        public bool Valid => Generation > 0;
    }

    /// <summary>
    /// RC169 the only decision maker for recovery (architecture 5.2). Agents report failures here and get a ticket;
    /// they report the step's outcome and get the next ticket. One ticket per bot: a new one voids the old one.
    /// Failures of the same bot on the same edge within <see cref="EpisodeSeconds"/> continue the same ladder (the
    /// steps already used stay used), so repeated failures cannot loop forever; each failure still gets its own
    /// 8-second guarantee. Pure (no Unity types): the host measures preconditions and writes v2.arbiter.decision.
    /// </summary>
    internal static class FailureArbiter
    {
        internal const float EpisodeSeconds = 20f;

        private sealed class Episode
        {
            internal int EdgeId;
            internal float LastAt;
            internal RecoveryStep LastStep;
            internal bool Restaged, Retried;
            internal bool Restarted;   // RC196: RestartFromStart
            internal string Steps = string.Empty;
        }

        private static readonly Dictionary<string, RecoveryTicket> Tickets = new Dictionary<string, RecoveryTicket>(StringComparer.Ordinal);
        private static readonly Dictionary<string, Episode> Episodes = new Dictionary<string, Episode>(StringComparer.Ordinal);
        private static long generation;
        internal static int Reports, Decisions, Finals, Resolved, StaleReissues, DeadlineHits;

        internal static void Reset()
        {
            Tickets.Clear();
            Episodes.Clear();
            Reports = Decisions = Finals = Resolved = StaleReissues = DeadlineHits = 0;
        }

        /// <summary>The ladder path of the bot's current episode ("Restage>RetrySame>RouteAround").</summary>
        internal static string StepsOf(string botId) => botId != null && Episodes.TryGetValue(botId, out Episode e) ? e.Steps : string.Empty;

        internal static bool AlreadyRestaged(string botId, int edgeId, float now) => Same(botId, edgeId, now, out Episode e) && e.Restaged;
        internal static bool AlreadyRetried(string botId, int edgeId, float now) => Same(botId, edgeId, now, out Episode e) && e.Retried;
        internal static bool AlreadyRestarted(string botId, int edgeId, float now) => Same(botId, edgeId, now, out Episode e) && e.Restarted;   // RC196

        /// <summary>A failure: the first ticket of a new episode, or the next step of the running one.</summary>
        internal static RecoveryTicket Report(string botId, in FailureReport report, FailureLadder.Input preconditions, V3 goal)
        {
            Reports++;
            float now = report.At;
            var input = preconditions;
            input.Failure = report;
            input.Now = now;
            input.FinalDeadline = now + FailureLadder.GuaranteeSeconds;
            input.PreviousSucceeded = false;
            if (Same(botId, report.EdgeId, now, out Episode e))
            {
                input.Previous = e.LastStep;
                input.AlreadyRestaged |= e.Restaged;
                input.AlreadyRetried |= e.Retried;
                input.AlreadyRestarted |= e.Restarted;   // RC196
                // A new failure after a retry that started executing: a final previous step does not end this one.
                if (FailureLadder.IsFinal(input.Previous)) input.Previous = RecoveryStep.None;
                // An attempted failure after a no-attempt ladder (or the other way) starts that class's ladder.
                if (!SameClass(input.Previous, report.Class)) input.Previous = RecoveryStep.None;
            }
            else
            {
                e = new Episode { EdgeId = report.EdgeId };
                Episodes[botId ?? string.Empty] = e;
                input.Previous = RecoveryStep.None;
            }
            return Issue(botId, e, input, goal, report, now);
        }

        /// <summary>The current step ended. Succeeded: the ticket closes (Step None). Failed: the next step.</summary>
        internal static RecoveryTicket Advance(string botId, in RecoveryTicket current, bool stepSucceeded, FailureLadder.Input preconditions, V3 goal, float now)
        {
            if (!IsCurrent(botId, current)) return default(RecoveryTicket);
            Episodes.TryGetValue(botId ?? string.Empty, out Episode e);
            if (e == null) { e = new Episode { EdgeId = current.EdgeId }; Episodes[botId ?? string.Empty] = e; }
            var input = preconditions;
            input.Failure = current.Failure;
            input.Previous = current.Step;
            input.PreviousSucceeded = stepSucceeded;
            input.Now = now;
            input.FinalDeadline = current.FinalDeadline;
            input.AlreadyRestaged |= e.Restaged;
            input.AlreadyRetried |= e.Retried;
            input.AlreadyRestarted |= e.Restarted;   // RC196
            if (!stepSucceeded && now >= current.FinalDeadline) DeadlineHits++;
            return Issue(botId, e, input, goal, current.Failure, now, current.FailedAt);
        }

        /// <summary>The ticket expired (5 s) or its goal moved 5 m: the same step again, computed from the current goal.</summary>
        internal static RecoveryTicket Refresh(string botId, in RecoveryTicket current, V3 goalNow, float now)
        {
            if (!IsCurrent(botId, current) || !TicketPolicy.IsStale(current.IssuedAt, now, current.GoalAtIssue, goalNow)) return current;
            StaleReissues++;
            var t = current;
            t.Generation = ++generation;
            t.IssuedAt = now;
            t.GoalAtIssue = goalNow;
            Tickets[botId ?? string.Empty] = t;
            return t;
        }

        internal static bool IsCurrent(string botId, in RecoveryTicket ticket)
            => ticket.Valid && Tickets.TryGetValue(botId ?? string.Empty, out RecoveryTicket t) && t.Generation == ticket.Generation;

        internal static bool TryGet(string botId, out RecoveryTicket ticket) => Tickets.TryGetValue(botId ?? string.Empty, out ticket);

        internal static void Cancel(string botId, string reason)
        {
            if (botId == null) return;
            Tickets.Remove(botId);
        }

        /// <summary>The bot crossed the edge (or its episode aged out): forget the ladder so the next failure starts fresh.</summary>
        internal static void EndEpisode(string botId)
        {
            if (botId == null) return;
            Tickets.Remove(botId);
            Episodes.Remove(botId);
        }

        private static RecoveryTicket Issue(string botId, Episode e, FailureLadder.Input input, V3 goal, FailureReport report, float now, float failedAt = float.NaN)
        {
            FailureLadder.Decision d = FailureLadder.Next(input);
            Decisions++;
            e.LastAt = now;
            if (d.Resolved || d.Step == RecoveryStep.None)
            {
                Resolved++;
                Tickets.Remove(botId ?? string.Empty);
                return new RecoveryTicket { Step = RecoveryStep.None, EdgeId = report.EdgeId, Failure = report, FinalDeadline = input.FinalDeadline, IssuedAt = now };
            }
            if (d.Final) Finals++;
            e.LastStep = d.Step;
            if (d.Step == RecoveryStep.Restage) e.Restaged = true;
            if (d.Step == RecoveryStep.RetrySame || d.Step == RecoveryStep.RetryTransient) e.Retried = true;
            if (d.Step == RecoveryStep.RestartFromStart) e.Restarted = true;   // RC196
            e.Steps += (e.Steps.Length > 0 ? ">" : "") + d.Step;
            var t = new RecoveryTicket
            {
                Generation = ++generation,
                Step = d.Step,
                FailedAt = float.IsNaN(failedAt) ? report.At : failedAt,
                IssuedAt = now,
                StepDeadline = now + d.BudgetSeconds,
                FinalDeadline = input.FinalDeadline,
                GoalAtIssue = goal,
                EdgeId = report.EdgeId,
                Failure = report,
                SkippedBecause = d.SkippedBecause,
                Final = d.Final
            };
            Tickets[botId ?? string.Empty] = t;
            return t;
        }

        private static bool Same(string botId, int edgeId, float now, out Episode e)
        {
            e = null;
            if (botId == null || !Episodes.TryGetValue(botId, out e)) return false;
            if (e.EdgeId != edgeId || now - e.LastAt > EpisodeSeconds) { Episodes.Remove(botId); e = null; return false; }
            return true;
        }

        private static bool SameClass(RecoveryStep previous, FailureClass c)
        {
            switch (previous)
            {
                case RecoveryStep.None: return true;
                case RecoveryStep.Restage:
                case RecoveryStep.RetrySame:
                case RecoveryStep.RouteAround:
                case RecoveryStep.RescueSearch: return c == FailureClass.NoAttempt;
                default: return c == FailureClass.Attempted;
            }
        }
    }
}
