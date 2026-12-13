using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC179 (docs/CoreV2-LegacyRetirement_zh-TW.md item 5): the legacy core's own reasons to keep BotMover off a body it moves
    /// (its probes and epochs) and its body-writer diagnostics, registered here while it runs. Removed with the legacy core.
    /// </summary>
    internal interface IPullBackSource
    {
        bool SkipFixedUpdate(BotMover mover);
        bool SkipRelink(BotMover mover);
        bool SkipMotionApplied(BotMover mover);
        bool SuppressNavMeshProjection(BotMover mover);
        bool SuppressBodyRelink(BotMover mover, Vector3 candidate, bool withExtra);
        Vector3 CaptureBody(BotMover mover);
        void ReportBody(BotMover mover, Vector3 before, string writer);
    }

    /// <summary>
    /// RC179 (item 5): while a body crosses a link (Vault, Climb, Jump, Drop: off the NavMesh), BotMover must not pull it back.
    /// Five BotMover writers are gated: the fixed update, the periodic relink, the motion callback's relink, the NavMesh
    /// projection and the body write of a native link correction. A Core v2 agent that owns the mover (AgentHost.OwnsMover)
    /// skips them; otherwise the legacy core decides for its own probes (<see cref="IPullBackSource"/>). An error fails open
    /// (the original runs). The targets are found by name; a missing one is reported once and left alone (no version pinned).
    /// Moved from the legacy FollowerTraversalTest*Patch classes (the same order, rules and messages).
    /// </summary>
    internal static class MoverPullBackGuard
    {
        private static IPullBackSource source;
        private static float nextFailureLogAt;
        internal static int Installed { get; private set; }

        internal static void Install(Harmony harmony, IPullBackSource legacy)
        {
            source = legacy;
            Installed = 0;
            Patch(harmony, AccessTools.Method(typeof(BotMover), nameof(BotMover.ManualFixedUpdate)), "BotMover.ManualFixedUpdate", nameof(FixedUpdatePrefix), nameof(FixedUpdatePostfix));
            Patch(harmony, AccessTools.Method(typeof(BotMover), "method_12"), "BotMover relink pass", nameof(RelinkPrefix), null);
            Patch(harmony, AccessTools.Method(typeof(BotMoverImpostor), "OnMotionApplied"), "BotMoverImpostor.OnMotionApplied", nameof(MotionAppliedPrefix), nameof(MotionAppliedPostfix));
            Patch(harmony, AccessTools.Method(typeof(BotMover), nameof(BotMover.SetPlayerToNavMesh)), "BotMover.SetPlayerToNavMesh", nameof(NavMeshPrefix), nameof(NavMeshPostfix));
            Patch(harmony, AccessTools.Method(typeof(BotMover), "CastFromPos"), "BotMover body relink", nameof(BodyRelinkPrefix), nameof(BodyRelinkPostfix));
        }

        private static void Patch(Harmony harmony, MethodInfo target, string what, string prefix, string postfix)
        {
            if (target == null) { V2Log.Warning("[MoverPullBackGuard] " + what + " not found; that writer is not gated."); return; }
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(MoverPullBackGuard), prefix)),
                    postfix: postfix != null ? new HarmonyMethod(AccessTools.Method(typeof(MoverPullBackGuard), postfix)) : null);
                Installed++;
            }
            catch (Exception ex) { V2Log.Error("[MoverPullBackGuard] " + what + " patch failed: " + ex.Message); }
        }

        /// <summary>The legacy core's answer for the fixed update (the test-bot stuck probe reads it).</summary>
        internal static bool ShouldSkipManualFixedUpdate(BotMover mover) => source != null && source.SkipFixedUpdate(mover);

        private static Vector3 Capture(BotMover mover) => source != null ? source.CaptureBody(mover) : new Vector3(float.NaN, float.NaN, float.NaN);

        private static void Report(BotMover mover, Vector3 before, string writer) => source?.ReportBody(mover, before, writer);

        private static bool FailOpen(string message, Exception ex)
        {
            // an instrumentation error never freezes unrelated AI
            if (Time.realtimeSinceStartup >= nextFailureLogAt)
            {
                nextFailureLogAt = Time.realtimeSinceStartup + 10f;
                V2Log.Error(message);
                V2Log.Error(ex);
            }
            return true;
        }

        private static bool FixedUpdatePrefix(BotMover __instance, out Vector3 __state)
        {
            __state = new Vector3(float.NaN, float.NaN, float.NaN);
            try
            {
                __state = Capture(__instance);
                return MoverPullBackPolicy.Runs(AgentHost.OwnsMover(__instance), !AgentHost.OwnsMover(__instance) && source != null && source.SkipFixedUpdate(__instance));
            }
            catch (Exception ex) { return FailOpen("Traversal test BotMover gate failed; running the original mover update.", ex); }
        }

        private static void FixedUpdatePostfix(BotMover __instance, Vector3 __state) => Report(__instance, __state, "BotMover.ManualFixedUpdate");

        private static bool RelinkPrefix(BotMover __instance)
        {
            try { return MoverPullBackPolicy.Runs(AgentHost.OwnsMover(__instance), !AgentHost.OwnsMover(__instance) && source != null && source.SkipRelink(__instance)); }
            catch (Exception ex) { return FailOpen("Traversal BotMover relink gate failed; running the original relink pass.", ex); }
        }

        private static bool MotionAppliedPrefix(BotMoverImpostor __instance, out Vector3 __state)
        {
            __state = new Vector3(float.NaN, float.NaN, float.NaN);
            try
            {
                __state = Capture(__instance);
                return MoverPullBackPolicy.Runs(AgentHost.OwnsMover(__instance), !AgentHost.OwnsMover(__instance) && source != null && source.SkipMotionApplied(__instance));
            }
            catch (Exception ex) { return FailOpen("Traversal motion relink gate failed; running the original OnMotionApplied relink pass.", ex); }
        }

        private static void MotionAppliedPostfix(BotMoverImpostor __instance, Vector3 __state) => Report(__instance, __state, "BotMoverImpostor.OnMotionApplied");

        private static bool NavMeshPrefix(BotMover __instance, ref EBotLinkResult __result, out Vector3 __state)
        {
            __state = new Vector3(float.NaN, float.NaN, float.NaN);
            try
            {
                __state = Capture(__instance);
                TeleportGuard.SnapBegin(__instance);   // RC264: a teleport now is the game's mover putting the body on the NavMesh
                if (MoverPullBackPolicy.Runs(AgentHost.OwnsMover(__instance), !AgentHost.OwnsMover(__instance) && source != null && source.SuppressNavMeshProjection(__instance))) return true;
                __result = EBotLinkResult.complete;   // the caller goes on as if linked; the body stays where the crossing put it
                return false;
            }
            catch (Exception ex) { return FailOpen("Traversal SetPlayerToNavMesh gate failed; running the original NavMesh projection.", ex); }
        }

        private static void NavMeshPostfix(BotMover __instance, Vector3 __state, EBotLinkResult __result)
        {
            TeleportGuard.SnapEnd(__instance);   // RC264
            Report(__instance, __state, "BotMover.SetPlayerToNavMesh");
            // RC168f: test runs count BotMover's NavMesh link results (a failing link pins or teleports the bot).
            try { global::BotTraversal.CoreV2.TestTools.TestBotTargets.NoteNavLink(__instance, __result); } catch { }
        }

        private static bool BodyRelinkPrefix(BotMover __instance, Vector3 __0, bool __1, ref EBotLinkResult __result, out Vector3 __state)
        {
            __state = new Vector3(float.NaN, float.NaN, float.NaN);
            try
            {
                __state = Capture(__instance);
                if (MoverPullBackPolicy.Runs(AgentHost.OwnsMover(__instance), !AgentHost.OwnsMover(__instance) && source != null && source.SuppressBodyRelink(__instance, __0, __1))) return true;
                __result = EBotLinkResult.complete;
                return false;
            }
            catch (Exception ex) { return FailOpen("Traversal BotMover body relink gate failed; running the native body writer.", ex); }
        }

        private static void BodyRelinkPostfix(BotMover __instance, Vector3 __state) => Report(__instance, __state, "BotMover.method_10");
    }

    /// <summary>RC179 (item 5): the gate's rule. Pure.</summary>
    internal static class MoverPullBackPolicy
    {
        /// <summary>
        /// BotMover's writer runs unless a Core v2 agent owns the mover (it moves the body itself) or the legacy core holds the
        /// body for its own crossing. Core v2 is asked first: the legacy answer is read only when Core v2 does not own it.
        /// </summary>
        internal static bool Runs(bool coreV2OwnsMover, bool legacyHolds) => !coreV2OwnsMover && !legacyHolds;
    }
}
