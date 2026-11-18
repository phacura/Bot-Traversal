#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;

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
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][LookGuard] BotData owner not found: " + e.Message); return; }
            Type s = typeof(BotSteering);
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToDirection), new[] { typeof(Vector3), typeof(float) }));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToDirection), new[] { typeof(Vector3) }));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPoint), new[] { typeof(Vector3), typeof(float) }));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPoint), new[] { typeof(Vector3) }));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToMovingDirection), new[] { typeof(float) }));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToMovingDirection), Type.EmptyTypes));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPathDestPoint), new[] { typeof(float) }));
            Patch(harmony, AccessTools.Method(s, nameof(BotSteering.LookToPathDestPoint), Type.EmptyTypes));
            Installed = Patched > 0;
        }

        private static void Patch(Harmony harmony, MethodBase target)
        {
            if (target == null) return;
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(LookGuard), nameof(Prefix)) { priority = Priority.First });
                Patched++;
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][LookGuard] patch failed for " + target.Name + ": " + e.Message); }
        }

        private static bool Prefix(BotSteering __instance)
        {
            if (AgentHost.Count == 0 || btWriting > 0) return true;
            try
            {
                BotOwner owner = ownerRef != null && __instance != null ? ownerRef(__instance) : null;
                if (!LookGuardPolicy.Refuse(false, AgentHost.HoldsGeneralBody(owner))) return true;
                Refused++;
                if ((sampled++ % SampleEvery) == 0) NoteSource();
                return false;
            }
            catch { return true; }
        }

        private static void NoteSource()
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
                RefusedBy.TryGetValue(source, out int n);
                RefusedBy[source] = n + 1;
            }
            catch { }
        }

        internal static void ResetRaid()
        {
            Refused = 0; sampled = 0; RefusedBy.Clear();
        }

        internal static object Summary() => new { installed = Installed, patches = Patched, refused = Refused, refusedBy = new Dictionary<string, int>(RefusedBy) };
    }
}
