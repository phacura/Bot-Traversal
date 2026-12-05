#nullable disable
using System;

namespace BotTraversal.CoreV2.Arbitration
{
    /// <summary>
    /// RC164 eight-second guarantee: pure decision functions (no Unity objects, offline-testable).
    ///
    /// A bot that has a goal (the leader is moving and beyond the moving-follow distance, or idle and
    /// beyond PIT's settle radius) must keep making progress along the direction it should be moving
    /// (next NavMesh path corner toward the goal; straight line when there is no path). Progress is the
    /// sum of each sample-to-sample displacement projected on the previous sample's direction, so a bot
    /// legitimately following a detour or a leader that keeps walking away still counts as progressing.
    ///
    ///  - Stalled:        progress over the trailing 4 s window below 1 m.
    ///  - WrongDirection: progress over the window at or below -1.5 m (moving against the path).
    /// When the bot has an active route-mission step, moving toward that step's entry also counts.
    ///
    /// Unhealthy time counts from the later of the window start and the end of the last exemption.
    /// Unhealthy for 4 s fires stage 1 (observe; re-arm Follow only when no legacy work owns the bot);
    /// still unhealthy at 8 s fires stage 2 (abandon the stuck work and recovery-teleport). Soft waits (an active traversal probe or a
    /// portal queue wait) suppress firing for at most 20 s of no progress, so no wait is unbounded.
    /// </summary>
    internal static class LivenessPolicy
    {
        internal const float WindowSeconds = 4f;
        internal const float FinalSeconds = 8f;
        internal const float MinWindowCoverage = 3.5f;
        internal const float StallProgressMetres = 1.0f;
        internal const float WrongDirectionMetres = -1.5f;
        internal const float SoftWaitCapSeconds = 20f;
        /// <summary>
        /// RC228: the soft-wait cap once the same own logic of a follower (its own AI: a fight's search, another mod's layer, an EFT node)
        /// has already been ended by a soft-cap teleport within <see cref="RepeatOwnLogicWindowSeconds"/>. Raid
        /// 20261205-220149 (bigmap, 1083 - 1239 s): a follower's own AI searched for an enemy 60 m from the standing player;
        /// the 20 s cap teleported it back four times and each time its own AI walked it back to the search. A second
        /// teleport for the same own logic only breaks that logic again, so the wait is longer - and still bounded.
        /// </summary>
        internal const float RepeatSoftWaitCapSeconds = 120f;
        /// <summary>RC228: how long after a soft-cap teleport for an own logic a new soft wait of the same logic counts as a repeat.</summary>
        internal const float RepeatOwnLogicWindowSeconds = 120f;
        /// <summary>RC228: the exemption detail of a follower's own AI ("ownLogic:" + the logic's type name).</summary>
        internal const string OwnLogicPrefix = "ownLogic:";
        internal const string SoftCapReason = ":softWaitCapExceeded";
        internal const float PitSettleDistance = 12.5f;
        internal const float MinEngageDistance = 5f;
        internal const float FinalMinLeaderDistance = 6f;
        internal const float RekickIntervalSeconds = 4f;
        internal const float FinalRetryIntervalSeconds = 3f;
        /// <summary>
        /// RC165: an open episode is cleared only after the verdict stays healthy this long. One burst of
        /// progress keeps every overlapping 4 s window healthy for up to 4 s, so a shorter hold let a
        /// single step forward reset the clock (RC164 raid: Leon 365-375 s was counted as two 5 s episodes).
        /// </summary>
        internal const float ClearHoldSeconds = 4f;
        /// <summary>Beyond this the leader is not being followed on foot (extract, transit, PIT teleport).</summary>
        internal const float MaxFollowDistance = 120f;

        internal struct Sample
        {
            public float T;
            public float X, Z;
            /// <summary>Planar unit direction the bot should be moving at this sample.</summary>
            public float DirX, DirZ;
            public bool HasDir;
            /// <summary>
            /// Optional second legitimate direction: toward the entry of the bot's active route-mission
            /// step. A bot replaying the leader's traversal route may walk away from the NavMesh path to
            /// the leader (the leader went over an obstacle the NavMesh detours around); that is progress.
            /// </summary>
            public float Dir2X, Dir2Z;
            public bool HasDir2;

            public Sample(float t, float x, float z, float dirX, float dirZ, bool hasDir)
            {
                T = t; X = x; Z = z; DirX = dirX; DirZ = dirZ; HasDir = hasDir; Dir2X = 0f; Dir2Z = 0f; HasDir2 = false;
            }

            public Sample WithSecond(float dir2X, float dir2Z, bool hasDir2)
            {
                Sample s = this; s.Dir2X = dir2X; s.Dir2Z = dir2Z; s.HasDir2 = hasDir2; return s;
            }
        }

        internal enum Verdict { Insufficient, Healthy, Stalled, WrongDirection }

        internal enum Exemption { None, Soft, Hard }

        /// <summary>Does the bot currently have somewhere it should be going?</summary>
        internal static bool HasGoal(float leaderDistance, float leaderSpeed, float leaderMovingSpeed, float movingFollowDistance)
        {
            if (float.IsNaN(leaderDistance) || float.IsInfinity(leaderDistance) || leaderDistance > MaxFollowDistance) return false;
            bool leaderMoving = leaderSpeed >= leaderMovingSpeed;
            float engage = leaderMoving && movingFollowDistance > 0f
                ? Math.Max(movingFollowDistance + 2f, MinEngageDistance)
                : PitSettleDistance;
            return leaderDistance > engage;
        }

        /// <summary>
        /// Planar unit direction from (x,z) toward (tx,tz). Returns false for a degenerate (under 5 cm) target.
        /// </summary>
        internal static bool TryDirection(float x, float z, float tx, float tz, out float dx, out float dz)
        {
            dx = tx - x; dz = tz - z;
            float m = (float)Math.Sqrt(dx * dx + dz * dz);
            if (m < 0.05f || float.IsNaN(m)) { dx = 0f; dz = 0f; return false; }
            dx /= m; dz /= m;
            return true;
        }

        /// <summary>
        /// Evaluate the trailing window ending at <paramref name="now"/>. Samples are ordered oldest first;
        /// only the first <paramref name="count"/> entries are read.
        /// </summary>
        /// <summary>
        /// RC173f: the second direction of a sample when no mission target gives one: the complete plain NavMesh path to the
        /// player (BT's link areas excluded). The first direction follows NavMesh.AllAreas, so it runs through BT's links;
        /// PIT's follow and the trail's chase walk the plain NavMesh. Raid 20261119-143334 (1236 - 1241 s): both followers
        /// walked the complete 54 m plain detour round the bridge - away from the 16 m link route - and were teleported for
        /// "wrongDirection" (progress -10 m). A partial plain path is no direction (it may end anywhere).
        /// </summary>
        internal static bool PlainDirectionCounts(bool hasMissionDirection, bool plainComplete) => !hasMissionDirection && plainComplete;

        internal static Verdict Evaluate(Sample[] samples, int count, float now, out float progress, out float span)
        {
            progress = 0f; span = 0f;
            if (samples == null || count < 2) return Verdict.Insufficient;
            float from = now - WindowSeconds - 0.01f;
            int first = -1;
            for (int i = 0; i < count; i++)
                if (samples[i].T >= from) { first = i; break; }
            if (first < 0) return Verdict.Insufficient;
            // Include the sample immediately before the window as the starting point when it is close,
            // so a 4 s window sampled at 1 Hz still spans 4 s.
            if (first > 0 && samples[first].T - samples[first - 1].T <= 1.5f && now - samples[first - 1].T <= WindowSeconds + 1.01f)
                first--;
            int last = count - 1;
            span = samples[last].T - samples[first].T;
            if (span < MinWindowCoverage) return Verdict.Insufficient;
            for (int i = first + 1; i <= last; i++)
            {
                Sample a = samples[i - 1], b = samples[i];
                float mx = b.X - a.X, mz = b.Z - a.Z;
                if (a.HasDir && a.HasDir2)
                    progress += Math.Max(mx * a.DirX + mz * a.DirZ, mx * a.Dir2X + mz * a.Dir2Z);
                else if (a.HasDir)
                    progress += mx * a.DirX + mz * a.DirZ;
                else if (a.HasDir2)
                    progress += mx * a.Dir2X + mz * a.Dir2Z;
            }
            if (progress <= WrongDirectionMetres) return Verdict.WrongDirection;
            if (progress < StallProgressMetres) return Verdict.Stalled;
            return Verdict.Healthy;
        }

        /// <summary>RC228: the own logic named by an exemption detail ("ownLogic:X" -> X), null for any other exemption.</summary>
        internal static string OwnLogicOf(string exemptionDetail)
        {
            if (exemptionDetail == null || !exemptionDetail.StartsWith(OwnLogicPrefix, StringComparison.Ordinal)) return null;
            string own = exemptionDetail.Substring(OwnLogicPrefix.Length);
            return own.Length == 0 ? null : own;
        }

        /// <summary>
        /// RC228: the same own logic was already ended by a soft-cap teleport shortly before this soft wait began:
        /// <paramref name="ownLogic"/> equals <paramref name="lastOwnLogic"/> (the own logic of the last soft-cap teleport, at
        /// <paramref name="lastAt"/>) and the wait began (<paramref name="waitFrom"/>) within the window after it. Measured
        /// from the wait's start, so a long wait keeps its long cap to the end instead of dropping back to 20 s mid-wait.
        /// </summary>
        internal static bool RepeatOwnLogic(string lastOwnLogic, float lastAt, string ownLogic, float waitFrom)
        {
            if (string.IsNullOrEmpty(ownLogic) || !string.Equals(lastOwnLogic, ownLogic, StringComparison.Ordinal)) return false;
            if (float.IsNaN(lastAt) || float.IsNaN(waitFrom)) return false;
            float since = waitFrom - lastAt;
            return since >= 0f && since <= RepeatOwnLogicWindowSeconds;
        }

        /// <summary>RC228: the soft-wait cap - the long one for a repeated own logic, the 20 s one otherwise.</summary>
        internal static float SoftWaitCap(bool repeatOwnLogic) => repeatOwnLogic ? RepeatSoftWaitCapSeconds : SoftWaitCapSeconds;

        /// <summary>RC228: a stage-2 step that ended a soft wait at its cap (the teleport the repeat rule remembers).</summary>
        internal static bool SoftCapFinal(Step step) => step.Fire == 2 && step.Reason != null && step.Reason.EndsWith(SoftCapReason, StringComparison.Ordinal);

        internal struct State
        {
            public float UnhealthySince;
            public float SoftWaitSince;
            public float LastActionAt;
            public int Stage;
            /// <summary>
            /// End of the last exemption (no goal, combat, command, teleport, or a soft wait). Unhealthy
            /// time is never counted from before this moment, so a bot is not judged for the seconds it
            /// was legitimately idle or busy (for example right after a climb that barely moved it).
            /// </summary>
            public float CountFrom;
            /// <summary>RC165: start of the current healthy run inside an open episode (-1 when none).</summary>
            public float HealthySince;

            public static State Fresh => new State { UnhealthySince = -1f, SoftWaitSince = -1f, LastActionAt = -100f, Stage = 0, CountFrom = -100f, HealthySince = -1f };

            /// <summary>True while an unhealthy episode is open (possibly in a healthy run that has not cleared it yet).</summary>
            public bool EpisodeOpen => UnhealthySince >= 0f;
        }

        internal struct Step
        {
            /// <summary>0 = nothing, 1 = stage-1 kick, 2 = stage-2 final.</summary>
            public int Fire;
            public float UnhealthyFor;
            public string Reason;
            /// <summary>RC228: how long the current soft wait has lasted (0 when none).</summary>
            public float SoftWaitFor;
        }

        /// <summary>
        /// Advance the per-bot watchdog state. <paramref name="canFinal"/> is false when stage 2 must not
        /// run yet (for example the leader is close); the watchdog then keeps re-kicking every 4 s.
        /// </summary>
        internal static Step Advance(ref State state, Verdict verdict, Exemption exemption, float now, bool canFinal) =>
            Advance(ref state, verdict, exemption, now, canFinal, SoftWaitCapSeconds);

        /// <summary>RC228: <see cref="Advance(ref State, Verdict, Exemption, float, bool)"/> with the soft-wait cap given (<see cref="SoftWaitCap"/>).</summary>
        internal static Step Advance(ref State state, Verdict verdict, Exemption exemption, float now, bool canFinal, float softWaitCap)
        {
            var step = new Step { Fire = 0, UnhealthyFor = 0f, Reason = "healthy" };
            if (exemption == Exemption.Hard)
            {
                state = State.Fresh;
                state.CountFrom = now;
                step.Reason = "exempt";
                return step;
            }
            if (verdict == Verdict.Insufficient)
            {
                step.Reason = "insufficient";
                step.UnhealthyFor = state.UnhealthySince < 0f ? 0f : now - state.UnhealthySince;
                return step;
            }
            if (verdict == Verdict.Healthy)
            {
                if (!state.EpisodeOpen)
                {
                    float countFrom = state.CountFrom;
                    state = State.Fresh;
                    state.CountFrom = countFrom;
                    return step;
                }
                if (state.HealthySince < 0f) state.HealthySince = now;
                if (now - state.HealthySince >= ClearHoldSeconds)
                {
                    state = State.Fresh;
                    step.Reason = "cleared";
                    return step;
                }
                step.Reason = "recovering";
                step.UnhealthyFor = now - state.UnhealthySince;
                return step;
            }
            state.HealthySince = -1f;

            string reason = verdict == Verdict.WrongDirection ? "wrongDirection" : "stalled";
            if (exemption == Exemption.Soft)
            {
                if (state.SoftWaitSince < 0f) state.SoftWaitSince = Math.Max(now - WindowSeconds, state.CountFrom);
                step.SoftWaitFor = now - state.SoftWaitSince;
                if (now - state.SoftWaitSince < softWaitCap)
                {
                    state.UnhealthySince = -1f;
                    state.Stage = 0;
                    state.CountFrom = now;
                    step.Reason = "softWait";
                    return step;
                }
                reason += SoftCapReason;
                // The whole soft wait made no progress: count it, so stage 2 follows immediately.
                if (state.UnhealthySince < 0f) state.UnhealthySince = state.SoftWaitSince;
            }
            else
            {
                state.SoftWaitSince = -1f;
            }

            if (state.UnhealthySince < 0f) state.UnhealthySince = Math.Max(now - WindowSeconds, state.CountFrom);
            float unhealthyFor = now - state.UnhealthySince;
            step.UnhealthyFor = unhealthyFor;
            step.Reason = reason;

            if (unhealthyFor >= FinalSeconds && canFinal)
            {
                if (state.Stage < 2 || now - state.LastActionAt >= FinalRetryIntervalSeconds)
                {
                    state.Stage = 2;
                    state.LastActionAt = now;
                    step.Fire = 2;
                }
                return step;
            }
            if (unhealthyFor >= WindowSeconds)
            {
                if (state.Stage < 1 || now - state.LastActionAt >= RekickIntervalSeconds)
                {
                    if (state.Stage < 1) state.Stage = 1;
                    state.LastActionAt = now;
                    step.Fire = 1;
                    if (unhealthyFor >= FinalSeconds) step.Reason = reason + ":finalDeferredLeaderNear";
                }
            }
            return step;
        }
    }
}
