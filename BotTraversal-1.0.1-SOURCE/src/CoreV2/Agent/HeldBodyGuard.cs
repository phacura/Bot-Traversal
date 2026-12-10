#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC217 pure rules of the held-body guard. While a Core v2 agent holds a bot's body (Approach .. Rejoin) Bot
    /// Traversal is the only one that moves it, but up to RC216 only the writers BT knew were paused (BotMover's output,
    /// the move / look writes and movement updates of the movers it hooks by shape, an API mover's own writes). Another mod could still write the
    /// body straight through EFT: a combat mod's stop (a zero Player.Move) or its jump, a squad-spacing step that pushes the
    /// bot aside, a fall-recovery teleport back to where the bot stood before the drop. Each one breaks the crossing (a
    /// stall, a fall off the lane, a body put back on the top) and the link takes the failure.
    /// The rule: a write to a held body is refused when the code that wrote it (the first caller outside the hooked
    /// method's own wrappers) lives in another mod's assembly - neither Bot Traversal nor the game. Writers are told apart
    /// by assembly only, so no mod, type or version is written down. A teleport of a follower the player leads keeps its
    /// RC173h meaning (the player's own regroup ends the crossing). A jump another mod asks for comes the same way: its
    /// mover calls the game's MovementContext.TryJump itself, so that mod is the caller.
    /// </summary>
    internal static class HeldBodyPolicy
    {
        internal enum Write { Move, Teleport, Jump }

        /// <summary>Frames that only carry a call along (patch wrappers, the runtime, the engine): never the writer.</summary>
        internal static bool CarrierAssembly(string name)
            => string.IsNullOrEmpty(name) ||
               name.StartsWith("0Harmony", StringComparison.Ordinal) || name.StartsWith("HarmonySharedState", StringComparison.Ordinal) ||
               name.StartsWith("MonoMod", StringComparison.Ordinal) || name.StartsWith("mscorlib", StringComparison.Ordinal) ||
               name.StartsWith("netstandard", StringComparison.Ordinal) || name.StartsWith("System", StringComparison.Ordinal) ||
               name.StartsWith("UnityEngine", StringComparison.Ordinal);

        /// <summary>The writer is another mod: known (not "unknown"), neither Bot Traversal nor the game.</summary>
        internal static bool Foreign(string writer, string self, string game)
            => !string.IsNullOrEmpty(writer) && writer != Unknown &&
               !string.Equals(writer, self, StringComparison.Ordinal) && !string.Equals(writer, game, StringComparison.Ordinal);

        internal const string Unknown = "unknown";

        /// <summary>
        /// Refuse this write: the body is held, the write is not Bot Traversal's own and another mod wrote it. The game's
        /// own writes go through (its state machine during a vault or a jump), and so does a teleport of a follower the
        /// player leads.
        /// </summary>
        internal static bool Refuse(Write kind, bool held, bool ownWrite, bool foreign, bool ledFollower)
            => held && !ownWrite && foreign && !(kind == Write.Teleport && ledFollower);

        /// <summary>A refusal is logged the first time for its write kind and writer, then every 500th.</summary>
        internal static bool Report(long count) => count == 1 || count % 500 == 0;
    }

    /// <summary>
    /// RC217 host of <see cref="HeldBodyPolicy"/>: Harmony prefixes (Priority.First) on EFT's own body writes, found by name
    /// and shape - every non-static Player.Move whose first argument is a Vector2 and every Player.Teleport whose first
    /// argument is a Vector3 (Player and its subclasses in the game's assembly), and MovementContext.TryJump. With no agent
    /// holding a body the prefix is one count check; Bot Traversal's own moves and jumps run inside <see cref="Own"/>, so
    /// the call stack is read only for another writer of a held body.
    /// </summary>
    internal static class HeldBodyGuard
    {
        private static bool installed;
        private static int own;
        private static Assembly self, game;
        private static string selfName, gameName;
        private static readonly Dictionary<Type, Func<object, Player>> ContextPlayer = new Dictionary<Type, Func<object, Player>>();
        internal static int MoveHooks, TeleportHooks, JumpHooks;
        internal static long MovesRefused, TeleportsRefused, JumpsRefused, LedTeleportsLet;
        internal static readonly Dictionary<string, long> RefusedBy = new Dictionary<string, long>(StringComparer.Ordinal);
        private static int refusedTeleportPlayer, refusedTeleportFrame = -1;

        /// <summary>This call's teleport of this body was refused (the teleport watch must not read the asked point as reached).</summary>
        internal static bool TeleportRefused(Player player)
            => player != null && refusedTeleportFrame == Time.frameCount && refusedTeleportPlayer == player.GetInstanceID();

        internal struct OwnScope : IDisposable { public void Dispose() { if (own > 0) own--; } }

        /// <summary>Bot Traversal's own write of a held body (a move, a stop, a jump) runs inside this scope.</summary>
        internal static OwnScope Own() { own++; return new OwnScope(); }

        internal static bool Installed => installed && (MoveHooks > 0 || TeleportHooks > 0 || JumpHooks > 0);

        internal static void Install(Harmony harmony)
        {
            if (installed || harmony == null) return;
            installed = true;
            self = typeof(HeldBodyGuard).Assembly; game = typeof(Player).Assembly;
            selfName = self.GetName().Name; gameName = game.GetName().Name;
            Type[] types;
            try { types = game.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types; }
            catch (Exception e) { V2Log.Warning("[BT][HeldBody] types not read: " + e.Message); return; }
            var move = new HarmonyMethod(typeof(HeldBodyGuard), nameof(MovePrefix)) { priority = Priority.First };
            var teleport = new HarmonyMethod(typeof(HeldBodyGuard), nameof(TeleportPrefix)) { priority = Priority.First };
            var jump = new HarmonyMethod(typeof(HeldBodyGuard), nameof(JumpPrefix)) { priority = Priority.First };
            foreach (Type t in types)
            {
                if (t == null || t.ContainsGenericParameters) continue;
                bool player = typeof(Player).IsAssignableFrom(t), context = typeof(MovementContext).IsAssignableFrom(t);
                if (!player && !context) continue;
                List<MethodInfo> methods;
                try { methods = AccessTools.GetDeclaredMethods(t); } catch { continue; }
                foreach (MethodInfo m in methods)
                {
                    if (m == null || m.IsStatic || m.IsAbstract || m.ContainsGenericParameters) continue;
                    ParameterInfo[] ps;
                    try { ps = m.GetParameters(); } catch { continue; }
                    HarmonyMethod prefix = null;
                    if (player && m.Name == "Move" && ps.Length >= 1 && ps[0].ParameterType == typeof(Vector2)) prefix = move;
                    else if (player && m.Name == "Teleport" && ps.Length >= 1 && ps[0].ParameterType == typeof(Vector3)) prefix = teleport;
                    else if (context && m.Name == "TryJump" && ps.Length == 0 && PlayerOf(t) != null) prefix = jump;
                    if (prefix == null) continue;
                    try
                    {
                        harmony.Patch(m, prefix: prefix);
                        if (prefix == move) MoveHooks++; else if (prefix == teleport) TeleportHooks++; else JumpHooks++;
                    }
                    catch (Exception e) { V2Log.Warning("[BT][HeldBody] " + t.Name + "." + m.Name + " not hooked: " + e.Message); }
                }
            }
            V2Log.Info("[BT] RC217 held-body guard: Player.Move " + MoveHooks + ", Player.Teleport " + TeleportHooks + ", MovementContext.TryJump " + JumpHooks +
                       " hook(s); other mods' writes to a body Bot Traversal holds are refused.");
        }

        internal static void ResetRaid()
        {
            MovesRefused = TeleportsRefused = JumpsRefused = LedTeleportsLet = 0;
            RefusedBy.Clear();
            own = 0;
        }

        private static bool MovePrefix(Player __instance)
        {
            if (own > 0 || AgentHost.Count == 0 && !global::BotTraversal.CoreV2.Crowd.MakeWay.Active) return true;   // RC250
            try { return !Refused(HeldBodyPolicy.Write.Move, __instance); }
            catch { return true; }
        }

        private static bool TeleportPrefix(Player __instance)
        {
            if (own > 0 || AgentHost.Count == 0 && !global::BotTraversal.CoreV2.Crowd.MakeWay.Active) return true;   // RC250
            try { return !Refused(HeldBodyPolicy.Write.Teleport, __instance); }
            catch { return true; }
        }

        private static bool JumpPrefix(object __instance)
        {
            if (own > 0 || AgentHost.Count == 0 && !global::BotTraversal.CoreV2.Crowd.MakeWay.Active || __instance == null) return true;   // RC250
            try
            {
                Func<object, Player> player = PlayerOf(__instance.GetType());
                return player == null || !Refused(HeldBodyPolicy.Write.Jump, player(__instance));
            }
            catch { return true; }
        }

        private static bool Refused(HeldBodyPolicy.Write kind, Player player)
        {
            if (player == null || !player.IsAI) return false;
            BotOwner bot = player.AIData?.BotOwner;
            if (bot == null || !(AgentHost.HoldsBody(bot) || global::BotTraversal.CoreV2.Crowd.MakeWay.Holds(bot))) return false;   // RC250: a make-way step too
            string writer = Writer();
            bool foreign = HeldBodyPolicy.Foreign(writer, selfName, gameName);
            bool led = kind == HeldBodyPolicy.Write.Teleport && PitFollowers.IsPit(bot);
            if (!HeldBodyPolicy.Refuse(kind, true, false, foreign, led))
            {
                if (led && foreign) LedTeleportsLet++;
                return false;
            }
            long n;
            switch (kind)
            {
                case HeldBodyPolicy.Write.Teleport:
                    n = ++TeleportsRefused;
                    refusedTeleportPlayer = player.GetInstanceID(); refusedTeleportFrame = Time.frameCount;
                    break;
                case HeldBodyPolicy.Write.Jump: n = ++JumpsRefused; break;
                default: n = ++MovesRefused; break;
            }
            string key = kind + ":" + writer;
            RefusedBy.TryGetValue(key, out long byWriter);
            RefusedBy[key] = ++byWriter;
            if (HeldBodyPolicy.Report(byWriter))
                V2Log.Event("v2.heldBody.refused", bot, new { kind = kind.ToString(), writer, count = byWriter, total = n });
            return true;
        }

        /// <summary>
        /// The first caller outside the hooked method's own carriers: this guard, the patch wrappers, the runtime and the
        /// engine, and the body's own classes (an override of Move or TryJump calling the base one). Its assembly's name.
        /// </summary>
        private static string Writer()
        {
            try
            {
                var trace = new StackTrace(1, false);
                for (int i = 0; i < trace.FrameCount; i++)
                {
                    MethodBase m = trace.GetFrame(i)?.GetMethod();
                    Type t = m?.DeclaringType;
                    if (t == null || t == typeof(HeldBodyGuard)) continue;
                    if (typeof(Player).IsAssignableFrom(t) || typeof(MovementContext).IsAssignableFrom(t)) continue;
                    string name = t.Assembly.GetName().Name;
                    if (HeldBodyPolicy.CarrierAssembly(name)) continue;
                    return name;
                }
            }
            catch { }
            return HeldBodyPolicy.Unknown;
        }

        /// <summary>The body a MovementContext moves: its first Player field (by type, never by name).</summary>
        private static Func<object, Player> PlayerOf(Type contextType)
        {
            if (contextType == null) return null;
            if (ContextPlayer.TryGetValue(contextType, out var r)) return r;
            r = null;
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (Type t = contextType; t != null && r == null; t = t.BaseType)
            {
                foreach (FieldInfo f in t.GetFields(all | BindingFlags.DeclaredOnly))
                    if (typeof(Player).IsAssignableFrom(f.FieldType)) { FieldInfo field = f; r = o => field.GetValue(o) as Player; break; }
            }
            ContextPlayer[contextType] = r;
            return r;
        }

        internal static object Summary() => new
        {
            installed = Installed, moveHooks = MoveHooks, teleportHooks = TeleportHooks, jumpHooks = JumpHooks,
            movesRefused = MovesRefused, teleportsRefused = TeleportsRefused, jumpsRefused = JumpsRefused, ledTeleportsLet = LedTeleportsLet,
            refusedBy = RefusedBy,
            orbitSupportHooks = global::BotTraversal.CoreV2.Routing.MoverAdapters.OrbitSupportHooks,
            orbitSupportSkips = global::BotTraversal.CoreV2.Routing.MoverAdapters.OrbitSupportSkips
        };
    }
}
