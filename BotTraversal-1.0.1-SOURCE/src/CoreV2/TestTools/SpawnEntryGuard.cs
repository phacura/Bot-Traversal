#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using EFT;
using HarmonyLib;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>
    /// RC261: the client half of F12 "Suppress All Bot Spawns" (rules in SpawnEntryPolicy). While the setting is on, the
    /// game's own spawn calls (waves, bosses, spawns without a wave, forced spawns) return at once and ask the server for
    /// no profile, so the raid loads with no bot. Raid 2026-12-12: the server's empty answer reached the raid-start wave and
    /// the load stopped at 80 %. The server half stays: it empties what spawn mods ask the server for directly.
    /// </summary>
    internal static class SpawnEntryGuard
    {
        private static bool installed;
        internal static int Hooked;
        internal static long InstallMs;
        internal static readonly List<string> Names = new List<string>();
        private static readonly Dictionary<string, int> Skipped = new Dictionary<string, int>(StringComparer.Ordinal);
        private static int skippedTotal;

        internal static void Install(Harmony harmony)
        {
            if (installed) return;
            installed = true;
            var watch = Stopwatch.StartNew();
            try
            {
                Type spawner = typeof(BotSpawner), data = typeof(BotCreationData), creator = typeof(IBotCreator);
                var factories = new HashSet<MethodBase>(data
                    .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(m => SpawnEntryPolicy.IsFactory(m.IsStatic, ReturnsTaskOf(m, data), m.GetParameters().Any(p => p.ParameterType == creator))));
                if (factories.Count == 0)
                {
                    V2Log.Warning("[BT] " + SpawnEntryPolicy.Describe(0));
                    return;
                }
                var taskPrefix = new HarmonyMethod(typeof(SpawnEntryGuard).GetMethod(nameof(TaskPrefix), BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.First };
                var voidPrefix = new HarmonyMethod(typeof(SpawnEntryGuard).GetMethod(nameof(VoidPrefix), BindingFlags.Static | BindingFlags.NonPublic)) { priority = Priority.First };
                foreach (MethodInfo m in spawner.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    bool returnsVoid = m.ReturnType == typeof(void), returnsTask = m.ReturnType == typeof(Task);
                    if (!SpawnEntryPolicy.IsEntry(m.IsStatic, m.IsAbstract, m.ContainsGenericParameters, m.IsConstructor, returnsVoid, returnsTask, true)) continue;
                    if (!Reaches(m, 0, factories, spawner.Assembly, new HashSet<MethodBase>())) continue;
                    harmony.Patch(m, prefix: returnsTask ? taskPrefix : voidPrefix);
                    Hooked++;
                    Names.Add(m.Name + "(" + string.Join(",", m.GetParameters().Select(p => p.ParameterType.Name)) + ")");
                }
            }
            catch (Exception e)
            {
                V2Log.Warning("[BT] Suppress All Bot Spawns: guarding the game's spawn calls failed: " + e.Message);
            }
            finally { InstallMs = watch.ElapsedMilliseconds; }
            V2Log.Info("[BT] " + SpawnEntryPolicy.Describe(Hooked) + (Hooked > 0 ? " (" + string.Join(", ", Names) + "; " + InstallMs + " ms)" : ""));
        }

        private static bool ReturnsTaskOf(MethodInfo m, Type data) =>
            m.ReturnType.IsGenericType && m.ReturnType.GetGenericTypeDefinition() == typeof(Task<>) && m.ReturnType.GetGenericArguments()[0] == data;

        /// <summary>The method's own body and, for an async method, its state machine's MoveNext.</summary>
        private static IEnumerable<MethodBase> Bodies(MethodBase m)
        {
            yield return m;
            Type machine = m.GetCustomAttribute<AsyncStateMachineAttribute>()?.StateMachineType;
            MethodInfo moveNext = machine?.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (moveNext != null) yield return moveNext;
        }

        private static bool Reaches(MethodBase m, int depth, HashSet<MethodBase> factories, Assembly home, HashSet<MethodBase> seen)
        {
            if (!seen.Add(m)) return false;
            foreach (MethodBase body in Bodies(m))
            {
                if (body.GetMethodBody() == null) continue;
                List<CodeInstruction> code;
                try { code = PatchProcessor.GetOriginalInstructions(body); }
                catch { continue; }
                foreach (CodeInstruction i in code)
                {
                    if (!(i.operand is MethodBase callee)) continue;
                    if (factories.Contains(callee)) return true;
                    if (callee.IsSpecialName || callee.IsAbstract) continue;   // property accessors and interface calls lead to no factory call of the game's own
                    if (SpawnEntryPolicy.Follow(depth, callee.DeclaringType?.Assembly == home) && Reaches(callee, depth + 1, factories, home, seen)) return true;
                }
            }
            return false;
        }

        private static bool Skip() => SpawnEntryPolicy.Skip(TestToolsHost.Options?.SuppressSpawns?.Value == true, Hooked > 0);

        private static void Note(MethodBase original)
        {
            string name = original?.Name ?? "?";
            Skipped.TryGetValue(name, out int n);
            Skipped[name] = n + 1;
            skippedTotal++;
            if (n == 0) V2Log.Info("[BT] Suppress All Bot Spawns: skipped the game's " + name + " - no bot asked for");
        }

        private static bool TaskPrefix(MethodBase __originalMethod, ref Task __result)
        {
            if (!Skip()) return true;
            Note(__originalMethod);
            __result = Task.CompletedTask;
            return false;
        }

        private static bool VoidPrefix(MethodBase __originalMethod)
        {
            if (!Skip()) return true;
            Note(__originalMethod);
            return false;
        }

        /// <summary>Session header / raid summary.</summary>
        internal static object Summary() => new
        {
            hooked = Hooked,
            calls = Names.ToArray(),
            installMs = InstallMs,
            skipped = skippedTotal,
            skippedBy = Skipped.ToDictionary(kv => kv.Key, kv => kv.Value)
        };
    }
}
