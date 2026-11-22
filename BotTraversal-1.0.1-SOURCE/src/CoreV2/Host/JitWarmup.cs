#nullable disable
using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC173v rule 3 (raids 20261120-211118 / -223650 / 20261121-103534: the worst Core v2 frames, 74.8 / 79.8 / 74.1 ms,
    /// each in the 5 s window of that raid's first Vault or first door crossing - the first call of a code path the JIT
    /// compiles then). Every method of Bot Traversal's own Core v2 and TraversalApi types is compiled once on a background
    /// thread at start-up (RuntimeHelpers.PrepareMethod; nothing runs, no static constructor), so a first crossing costs what
    /// any later one does. Only this assembly's code: EFT's own vault code is compiled by EFT when a body first vaults. Pure
    /// selection rule; the worker never touches Unity.
    /// </summary>
    internal static class JitWarmupPolicy
    {
        internal static readonly string[] Namespaces = { "BotTraversal.CoreV2", "BotTraversal.Api" };

        internal static bool Selects(string ns)
        {
            if (string.IsNullOrEmpty(ns)) return false;
            foreach (string n in Namespaces)
                if (ns == n || ns.StartsWith(n + ".", StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>A method with a body the JIT can compile without type arguments.</summary>
        internal static bool Compiles(bool isAbstract, bool genericParameters, bool hasBody)
            => !isAbstract && !genericParameters && hasBody;
    }

    internal static class JitWarmup
    {
        internal static int Prepared, Failed, Types;
        internal static double Ms;
        internal static volatile bool Done, Started;

        internal static void Start()
        {
            if (Started) return;
            Started = true;
            try
            {
                var t = new Thread(Run) { IsBackground = true, Name = "BotTraversal JIT warm-up", Priority = ThreadPriority.BelowNormal };
                t.Start();
            }
            catch { Done = true; }
        }

        private static void Run()
        {
            var sw = Stopwatch.StartNew();
            try
            {
                Type[] types;
                try { types = typeof(JitWarmup).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                const BindingFlags all = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                foreach (Type t in types)
                {
                    if (t == null || t.ContainsGenericParameters || !JitWarmupPolicy.Selects(t.Namespace)) continue;
                    Types++;
                    MethodBase[] methods;
                    try { methods = t.GetMethods(all); } catch { continue; }
                    Prepare(methods);
                    try { Prepare(t.GetConstructors(all)); } catch { }
                }
            }
            catch { }
            Ms = sw.Elapsed.TotalMilliseconds;
            Done = true;
            // RC176: the game settings' type for the native move limits, found before any raid (NativeMoveLimitsReader)
            try { NativeMoveLimitsReader.FindTypeAhead(); } catch { }
        }

        private static void Prepare(MethodBase[] methods)
        {
            foreach (MethodBase m in methods)
            {
                try
                {
                    if (m.IsConstructor && m.IsStatic) continue;   // a static constructor is never run ahead
                    bool body = (m.MethodImplementationFlags & (MethodImplAttributes.InternalCall | MethodImplAttributes.Runtime)) == 0 &&
                                (m.Attributes & MethodAttributes.PinvokeImpl) == 0;
                    if (!JitWarmupPolicy.Compiles(m.IsAbstract, m.ContainsGenericParameters, body)) continue;
                    RuntimeHelpers.PrepareMethod(m.MethodHandle);
                    Prepared++;
                }
                catch { Failed++; }
            }
        }

        internal static object Summary() => new { started = Started, done = Done, types = Types, prepared = Prepared, failed = Failed, ms = Math.Round(Ms, 1) };   // RC173w: started false (not started)
    }
}
