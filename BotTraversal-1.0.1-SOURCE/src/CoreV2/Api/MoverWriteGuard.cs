#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace BotTraversal.Api
{
    /// <summary>
    /// RC173u rule 1: a mover registered through TraversalApi promises to stop writing movement between Suspend and Resume
    /// (Bot Traversal moves the body then). A Player.Move write from the registering mod's own assembly while the bot is
    /// suspended is refused; after a grace of 0.25 s (writes already in flight when Suspend was called) each one counts,
    /// and the tenth one disables the registration for the session, like a callback that throws. Writers are told apart
    /// by assembly only (the frames of Bot Traversal, EFT, Harmony, MonoMod, Unity and mscorlib are skipped), so no mod
    /// or version is written down. Pure, offline-tested.
    /// </summary>
    internal static class MoverWritePolicy
    {
        internal const float GraceSeconds = 0.25f;
        internal const int DisableAfter = 10;

        /// <summary>The write comes from the suspended mover's own assembly.</summary>
        internal static bool FromMover(string writer, string moverAssembly)
            => !string.IsNullOrEmpty(writer) && !string.IsNullOrEmpty(moverAssembly) && string.Equals(writer, moverAssembly, StringComparison.Ordinal);

        /// <summary>A refused write counts toward disabling once the grace after Suspend is over.</summary>
        internal static bool Counts(float sinceSuspend) => !float.IsNaN(sinceSuspend) && sinceSuspend >= GraceSeconds;

        internal static bool Disable(int violations) => violations >= DisableAfter;

        /// <summary>The assembly a registration's code lives in: the mover object's type, or the suspend callback's method.</summary>
        internal static string AssemblyOf(Type moverType, MethodInfo callback)
        {
            Type t = moverType ?? callback?.DeclaringType;
            try { return t?.Assembly?.GetName()?.Name; } catch { return null; }
        }
    }

    /// <summary>
    /// RC173u rule 1: Harmony prefixes (Priority.First) on every non-static method named Move whose first argument is a
    /// Vector2, declared by EFT's Player or a type derived from it in the same assembly (found by name and shape, no
    /// version). With no suspended mover the prefix is one count check.
    /// </summary>
    internal static class MoverWriteGuard
    {
        internal static bool Installed;
        internal static int Patched;

        internal static void Install(Harmony harmony)
        {
            Patched = 0;
            Type[] types;
            try { types = typeof(Player).Assembly.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][MoveGuard] types not read: " + e.Message); return; }
            foreach (Type t in types)
            {
                if (t == null || !typeof(Player).IsAssignableFrom(t)) continue;
                List<MethodInfo> methods;
                try { methods = AccessTools.GetDeclaredMethods(t); } catch { continue; }
                foreach (MethodInfo m in methods)
                {
                    if (m == null || m.IsStatic || m.IsAbstract || m.Name != "Move") continue;
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length < 1 || ps[0].ParameterType != typeof(Vector2)) continue;
                    try
                    {
                        harmony.Patch(m, prefix: new HarmonyMethod(typeof(MoverWriteGuard), nameof(Prefix)) { priority = Priority.First });
                        Patched++;
                    }
                    catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][MoveGuard] patch failed for " + t.Name + ".Move: " + e.Message); }
                }
            }
            Installed = Patched > 0;
            if (!Installed) Core.Logger.Instance?.LogWarning("[BT][MoveGuard] no Player.Move(Vector2, ...) found");
        }

        private static bool Prefix(Player __instance)
        {
            if (!ExternalMovers.AnyGuarded) return true;
            try { return ExternalMovers.AllowMoveWrite(__instance); }
            catch { return true; }
        }

        internal static object Summary() => new { installed = Installed, patches = Patched, refused = ExternalMovers.MoveWritesRefused, violations = ExternalMovers.MoveViolations, disabled = ExternalMovers.MoveDisables };
    }
}
