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
    /// RC173r rule 3, the sprint guard. Raid 20261120-195407, WalkThrough #197 -> Vault #126: Knight and Leon (leader 12 -
    /// 20 m away) came out of the passage sprinting at 5.2 / 4.9 m/s, 1 m before the vault point, ran through the entry
    /// window and walked back (365 / 367 degrees) - although RC173p braked them from 3.5 m out (sprint released, 0.65) every
    /// frame. Ghost and Chris (leader 8 m) came at 2.7 m/s and vaulted at once. Sprint releases that found the body
    /// sprinting again: 2422 in the raid (Walk precision 615, Drop 234): another writer turns sprint back on.
    /// The rule: while BT keeps a held body's sprint off (it released it this frame or the last), a sprint-on write from
    /// anyone else is refused. BT's own sprint request (a Sprint jump's run-up) goes through.
    /// </summary>
    internal static class SprintGuardPolicy
    {
        internal const int HoldFrames = 1;

        internal static bool Refuse(bool sprintOn, bool btWriting, int framesSinceBtReleased)
            => sprintOn && !btWriting && framesSinceBtReleased >= 0 && framesSinceBtReleased <= HoldFrames;
    }

    internal static partial class MotionDriver
    {
        [ThreadStatic] private static int sprintWriting;
        private static readonly Dictionary<int, int> SprintOffFrame = new Dictionary<int, int>();   // bot instance id -> frame BT kept sprint off
        internal static long SprintGuardRefusals;
        private static long sprintSampled;
        internal static readonly Dictionary<string, int> SprintRefusedBy = new Dictionary<string, int>(StringComparer.Ordinal);

        private struct SprintScope : IDisposable
        {
            public void Dispose() { if (sprintWriting > 0) sprintWriting--; }
        }

        private static SprintScope SprintWriting() { sprintWriting++; return new SprintScope(); }

        /// <summary>BT keeps this held body's sprint off this frame (called by ReleaseSprint, sprinting or not).</summary>
        private static void KeepSprintOff(Held h)
        {
            if (h?.Bot == null) return;
            SprintOffFrame[h.Bot.GetInstanceID()] = Time.frameCount;
        }

        /// <summary>A sprint write to a bot (by its mover or its player): false (skip it) while BT keeps that held body's sprint off.</summary>
        internal static bool AllowSprintWrite(BotMover mover, Player player, bool on)
        {
            if (!on || sprintWriting > 0 || SprintOffFrame.Count == 0 || Leases.Count == 0) return true;
            foreach (Held h in Leases.Values)
            {
                BotOwner bot = h?.Bot;
                if (bot == null) continue;
                if (mover != null ? !ReferenceEquals(bot.Mover, mover) : !ReferenceEquals(bot.GetPlayer, player)) continue;
                if (!SprintOffFrame.TryGetValue(bot.GetInstanceID(), out int frame)) return true;
                if (!SprintGuardPolicy.Refuse(true, false, Time.frameCount - frame)) return true;
                SprintGuardRefusals++;
                if ((sprintSampled++ % 32) == 0) { string src = WriterSource(); SprintRefusedBy.TryGetValue(src, out int n); SprintRefusedBy[src] = n + 1; }
                return false;
            }
            return true;
        }

        private static void ResetSprintGuard()
        {
            SprintOffFrame.Clear(); SprintGuardRefusals = 0; sprintSampled = 0; SprintRefusedBy.Clear();
        }
    }

    /// <summary>
    /// RC173r: Harmony prefixes (Priority.First) on EFT's sprint entry points: every BotMover method named Sprint and every
    /// Player method named EnableSprint whose first argument is the bool on / off, found by name and shape (no signature or
    /// version is written down, so an EFT / SAIN / ORBIT / PIT update needs nothing new). The writer is not looked up by
    /// name: PIT's, SAIN's, ORBIT's and EFT's own layers are all refused alike. With no held body the prefix is one count check.
    /// </summary>
    internal static class SprintGuard
    {
        internal static bool Installed;
        internal static int Patched;

        internal static void Install(Harmony harmony)
        {
            Patched = 0;
            PatchAll(harmony, typeof(BotMover), "Sprint", nameof(MoverPrefix));
            PatchAll(harmony, typeof(Player), "EnableSprint", nameof(PlayerPrefix));
            Installed = Patched > 0;
        }

        private static void PatchAll(Harmony harmony, Type type, string name, string prefix)
        {
            List<MethodInfo> methods;
            try { methods = AccessTools.GetDeclaredMethods(type); }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][SprintGuard] " + type.Name + " methods not read: " + e.Message); return; }
            int found = 0;
            foreach (MethodInfo m in methods)
            {
                if (m == null || m.IsStatic || m.IsAbstract || m.Name != name) continue;
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length < 1 || ps[0].ParameterType != typeof(bool)) continue;
                found++;
                try
                {
                    harmony.Patch(m, prefix: new HarmonyMethod(typeof(SprintGuard), prefix) { priority = Priority.First });
                    Patched++;
                }
                catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][SprintGuard] patch failed for " + type.Name + "." + name + ": " + e.Message); }
            }
            if (found == 0) Core.Logger.Instance?.LogWarning("[BT][SprintGuard] no " + type.Name + "." + name + "(bool, ...) found");
        }

        private static bool MoverPrefix(BotMover __instance, bool __0)
        {
            try { return MotionDriver.AllowSprintWrite(__instance, null, __0); }
            catch { return true; }
        }

        private static bool PlayerPrefix(Player __instance, bool __0)
        {
            try { return MotionDriver.AllowSprintWrite(null, __instance, __0); }
            catch { return true; }
        }

        internal static object Summary() => new
        {
            installed = Installed, patches = Patched, refused = MotionDriver.SprintGuardRefusals,
            refusedBy = new Dictionary<string, int>(MotionDriver.SprintRefusedBy)
        };
    }
}
