#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC173w rule 1 (raid 20261121-115454: the raid-start Core v2 frame took 1365 ms, 36 - 51 ms in the three raids before;
    /// RC173v's own-AI lookup ran there for the first time). HarmonyX 2.9's AccessTools.TypeByName("Namespace.Type") without
    /// an assembly name falls back to enumerating every type of every loaded assembly (offline: 80 ms the first time for 25
    /// assemblies / 15 715 types; the game loads far more, and each assembly whose types do not all load throws again on every
    /// scan). Bot Traversal looks other mods' types up by their full name in each loaded assembly instead - a hash lookup per
    /// assembly, nothing enumerated, nothing thrown - so a lookup costs well under a millisecond wherever it runs. Still by
    /// name only: no assembly name and no version of the other mod is pinned. Found types are cached, misses are not (a mod
    /// that loads later is still found).
    /// </summary>
    internal static class TypeLookupPolicy
    {
        /// <summary>A name this lookup takes: a full type name (namespace and type, nested types with '+'), no assembly part.</summary>
        internal static bool Accepts(string fullName)
            => !string.IsNullOrEmpty(fullName) && fullName.IndexOf(',') < 0 && fullName.Trim() == fullName;

        /// <summary>The slowest lookup so far (ms) after one more of <paramref name="ms"/>.</summary>
        internal static double Slowest(double slowest, double ms) => double.IsNaN(ms) || ms < slowest ? slowest : ms;
    }

    internal static class TypeLookup
    {
        private static readonly Dictionary<string, Type> Found = new Dictionary<string, Type>(StringComparer.Ordinal);
        private static readonly object Gate = new object();
        internal static int Lookups, Hits, Misses;
        internal static double TotalMs, MaxMs;
        internal static string MaxName;

        /// <summary>The type with this full name in any loaded assembly, or null.</summary>
        internal static Type Find(string fullName)
        {
            if (!TypeLookupPolicy.Accepts(fullName)) return null;
            lock (Gate)
            {
                if (Found.TryGetValue(fullName, out Type cached)) { Hits++; return cached; }
            }
            long start = Stopwatch.GetTimestamp();
            Type t = null;
            Assembly[] assemblies;
            try { assemblies = AppDomain.CurrentDomain.GetAssemblies(); } catch { assemblies = new Assembly[0]; }
            for (int i = assemblies.Length - 1; i >= 0 && t == null; i--)   // mods load after the game: newest first
            {
                try { t = assemblies[i].GetType(fullName, false, false); } catch { t = null; }
            }
            double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
            lock (Gate)
            {
                Lookups++;
                TotalMs += ms;
                if (TypeLookupPolicy.Slowest(MaxMs, ms) > MaxMs) { MaxMs = ms; MaxName = fullName; }
                if (t != null) Found[fullName] = t; else Misses++;
            }
            return t;
        }

        internal static object Summary()
        {
            lock (Gate)
                return new { lookups = Lookups, cached = Hits, misses = Misses, totalMs = Math.Round(TotalMs, 3), maxMs = Math.Round(MaxMs, 3), slowest = MaxName };
        }
    }
}
