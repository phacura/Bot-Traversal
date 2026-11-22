#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC173c pure rule for the look guard: a look write on a bot's BotSteering is refused while a Core v2 agent holds a
    /// general bot's body (Approach .. Rejoin), unless BT itself writes it. Raid 20261118-214712 (Customs): a general Scav on
    /// ORBIT's route vaulted #117 only at the 3rd attempt - entries blocked on heading (64 / 66 frames), facing maxError
    /// 179.8 degrees: ORBIT's LookSystem.Update turns every agent's BotSteering toward a point 1.5 m ahead on ORBIT's own
    /// route at 540 deg/s every frame, and that look system is not part of the paused movement update.
    /// </summary>
    internal static class LookGuardPolicy
    {
        internal static bool Refuse(bool btWriting, bool heldGeneral) => !btWriting && heldGeneral;
    }

    /// <summary>
    /// RC173c: Harmony prefixes on EFT's BotSteering look entry points (Priority.First). The writer is not looked up by
    /// name (ORBIT's LookSystem, SAIN's, EFT's own layers are all refused alike while BT holds a general bot), so a SAIN /
    /// ORBIT update needs nothing new. With no agent anywhere the prefix is one count check. Both the one-argument and the
    /// two-argument overloads are patched (the small ones may be inlined into their callers).
    /// </summary>
    internal static class LookGuard
    {
        private const int SampleEvery = 32;
        internal static bool Installed;
        internal static int Patched;
        internal static long Refused;
        private static long sampled;
        [ThreadStatic] private static int btWriting;
        private static AccessTools.FieldRef<BotData, BotOwner> ownerRef;
        internal static readonly Dictionary<string, int> RefusedBy = new Dictionary<string, int>(StringComparer.Ordinal);

        internal struct Scope : IDisposable
        {
            public void Dispose() { if (btWriting > 0) btWriting--; }
        }

        /// <summary>BT's own look write (MotionDriver.Face) goes through.</summary>
        internal static Scope Writing() { btWriting++; return new Scope(); }

        internal static void Install(Harmony harmony)
        {
            Patched = 0;
            try { ownerRef = AccessTools.FieldRefAccess<BotData, BotOwner>("_owner"); }
            catch (Exception e) { V2Log.Warning("[BT][LookGuard] BotData owner not found: " + e.Message); return; }
            Type s = typeof(BotSteering);
            // RC173i: the direction / point writes get the typed prefix (their Vector3 for the run-facing rule, no argument array)
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToDirection), new[] { typeof(Vector3), typeof(float) }), nameof(PrefixDirection));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToDirection), new[] { typeof(Vector3) }), nameof(PrefixDirection));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPoint), new[] { typeof(Vector3), typeof(float) }), nameof(PrefixPoint));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPoint), new[] { typeof(Vector3) }), nameof(PrefixPoint));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToMovingDirection), new[] { typeof(float) }), nameof(Prefix));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToMovingDirection), Type.EmptyTypes), nameof(Prefix));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPathDestPoint), new[] { typeof(float) }), nameof(Prefix));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPathDestPoint), Type.EmptyTypes), nameof(Prefix));
            Installed = Patched > 0;
        }

        private static void Patch(Harmony harmony, MethodBase target, string prefix)
        {
            if (target == null) return;
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(LookGuard), prefix) { priority = Priority.First });
                Patched++;
            }
            catch (Exception e) { V2Log.Warning("[BT][LookGuard] patch failed for " + target.Name + ": " + e.Message); }
        }

        /// <summary>The movement-aligned writes (LookToMovingDirection, LookToPathDestPoint): the general-bot guard only.</summary>
        private static bool Prefix(BotSteering __instance) => Guard(__instance, false, default(Vector3), false);

        private static bool PrefixDirection(BotSteering __instance, Vector3 __0) => Guard(__instance, true, __0, false);

        private static bool PrefixPoint(BotSteering __instance, Vector3 __0) => Guard(__instance, true, __0, true);

        private static bool Guard(BotSteering __instance, bool aimed, Vector3 target, bool isPoint)
        {
            if (btWriting > 0) return true;
            bool agents = AgentHost.Count > 0, runFacing = Diagnostics.MotionQuality.AnyRunFacing;
            if (!agents && !runFacing) return true;
            try
            {
                BotOwner owner = ownerRef != null && __instance != null ? ownerRef(__instance) : null;
                if (agents && LookGuardPolicy.Refuse(false, AgentHost.HoldsGeneralBody(owner)))
                {
                    Refused++;
                    if ((sampled++ % SampleEvery) == 0) { string src = Source(); RefusedBy.TryGetValue(src, out int n); RefusedBy[src] = n + 1; }
                    return false;
                }
                // RC173i: a running follower faces where it runs (RunFacingPolicy) - an off-movement look write becomes EFT's own
                // LookToMovingDirection; the writer is not looked up by name, so a SAIN / ORBIT update needs nothing new
                if (aimed && runFacing && Diagnostics.MotionQuality.RunFacing(owner, out Vector3 move) && OffMovement(owner, target, isPoint, move))
                {
                    bool sample = (offSampled++ % SampleEvery) == 0;
                    Diagnostics.MotionQuality.NoteOffMovement(owner, true, sample ? Source() : null);
                    using (Writing()) __instance.LookToMovingDirection();
                    return false;
                }
                return true;
            }
            catch { return true; }
        }

        private static long offSampled;

        /// <summary>RC173i: the write points more than RunFacingPolicy.OffDegrees away from the movement (direction / point writes only).</summary>
        private static bool OffMovement(BotOwner owner, Vector3 target, bool isPoint, Vector3 move)
        {
            if (owner == null) return false;
            Vector3 dir = isPoint ? target - owner.Position : target;
            return Diagnostics.RunFacingPolicy.OffMovement(Diagnostics.MotionQualityPolicy.PlanarAngle(dir.x, dir.z, move.x, move.z));
        }

        private static string Source()
        {
            try
            {
                var trace = new StackTrace(2, false);
                string source = "unknown";
                for (int i = 0; i < trace.FrameCount && i < 10; i++)
                {
                    Type t = trace.GetFrame(i)?.GetMethod()?.DeclaringType;
                    if (t == null) continue;
                    string name = t.Assembly.GetName().Name;
                    if (name == "0Harmony" || name == "Assembly-CSharp" && t == typeof(BotSteering) || name.StartsWith("MonoMod", StringComparison.Ordinal) ||
                        name.StartsWith("HarmonySharedState", StringComparison.Ordinal)) continue;
                    source = name;
                    break;
                }
                return source;
            }
            catch { return "unknown"; }
        }

        internal static void ResetRaid()
        {
            Refused = 0; sampled = 0; offSampled = 0; RefusedBy.Clear();
        }

        internal static object Summary() => new { installed = Installed, patches = Patched, refused = Refused, refusedBy = new Dictionary<string, int>(RefusedBy) };
    }
}
