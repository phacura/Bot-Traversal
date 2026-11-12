#nullable disable
using System.Collections.Generic;
using BotTraversal.CoreV2.Arbitration;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>F12 "12 強制失敗類型": which failure the next forced attempt reports. Cycle walks through all of them.</summary>
    internal enum ForcedFailureType
    {
        Cycle,
        ExecuteStalled, EngineRejected, OffCourse, FellShort, LandingInvalid,     // attempted (inside Execute)
        ApproachStalled, QueueTimeout, BodyBlocked                               // no attempt (at the takeover)
    }

    /// <summary>
    /// RC169 test tool "force the next attempt to fail" (roadmap RC169). Each press of the hotkey arms one failure; the
    /// next Core v2 test-bot agent that reaches the trigger point consumes it and reports it to the FailureArbiter
    /// exactly like a real one (reason "forced:&lt;cause&gt;"), so the whole ladder runs and is logged:
    ///  - no-attempt causes fire at the takeover, before Execute;
    ///  - ExecuteStalled / EngineRejected fire 0.4 s into Execute (body on the entry side);
    ///  - OffCourse fires halfway (Walk: the middle; Drop: after the descent);
    ///  - FellShort / LandingInvalid fire at the far end (Walk: 90 %, Drop: after landing), so the body is on the
    ///    exit side; when the crossing ends first they fire at completion instead.
    /// Nothing is armed unless the hotkey is pressed; arming never touches PIT followers (Core v2 drives test bots only).
    /// </summary>
    internal static class TestFailureInjector
    {
        private static readonly Queue<FailureCause> Armed = new Queue<FailureCause>();
        private static int cycle;
        internal static int ArmedTotal, Consumed;

        internal static readonly FailureCause[] CycleOrder =
        {
            FailureCause.ExecuteStalled, FailureCause.ApproachStalled, FailureCause.OffCourse, FailureCause.LandingInvalid,
            FailureCause.EngineRejected, FailureCause.QueueTimeout, FailureCause.FellShort, FailureCause.BodyBlocked
        };

        internal static int Pending => Armed.Count;

        internal static FailureCause Arm(ForcedFailureType type)
        {
            FailureCause cause = type == ForcedFailureType.Cycle ? CycleOrder[cycle++ % CycleOrder.Length] : ToCause(type);
            if (Armed.Count < 16) Armed.Enqueue(cause);
            ArmedTotal++;
            return cause;
        }

        internal static FailureCause ToCause(ForcedFailureType t)
        {
            switch (t)
            {
                case ForcedFailureType.EngineRejected: return FailureCause.EngineRejected;
                case ForcedFailureType.OffCourse: return FailureCause.OffCourse;
                case ForcedFailureType.FellShort: return FailureCause.FellShort;
                case ForcedFailureType.LandingInvalid: return FailureCause.LandingInvalid;
                case ForcedFailureType.ApproachStalled: return FailureCause.ApproachStalled;
                case ForcedFailureType.QueueTimeout: return FailureCause.QueueTimeout;
                case ForcedFailureType.BodyBlocked: return FailureCause.BodyBlocked;
                default: return FailureCause.ExecuteStalled;
            }
        }

        /// <summary>At the takeover: the next armed failure, whatever its class (attempted ones are kept for Execute).</summary>
        internal static bool TryTake(out FailureCause cause)
        {
            cause = default(FailureCause);
            if (Armed.Count == 0) return false;
            cause = Armed.Dequeue();
            Consumed++;
            return true;
        }

        /// <summary>When an attempted failure fires (pure, offline-tested).</summary>
        internal static bool ShouldFire(FailureCause cause, bool drop, float executeSeconds, float fraction, bool descended, bool landed, bool completed)
        {
            if (completed) return true;
            switch (cause)
            {
                case FailureCause.OffCourse: return drop ? descended : fraction >= 0.5f;
                case FailureCause.FellShort:
                case FailureCause.LandingInvalid: return drop ? landed : fraction >= 0.9f;
                default: return executeSeconds >= 0.4f;
            }
        }

        internal static void Reset() { Armed.Clear(); cycle = 0; ArmedTotal = 0; Consumed = 0; }
    }
}
