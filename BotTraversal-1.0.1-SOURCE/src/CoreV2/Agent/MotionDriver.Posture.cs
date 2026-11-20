#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using EFT;
using HarmonyLib;
using UnityEngine;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC171h: the posture channel of the motion driver (docs/CoreV2-Roadmap_zh-TW.md, RC171h section 4). An agent that
    /// walks a crouch passage holds a pose (HoldPose) for the bot of its lease; while the hold is on, the pose guard
    /// (<see cref="PoseGuard"/>) refuses every other pose writer at the EFT layer (BotOwner.SetPose, BotMover.SetPose,
    /// BotMover.TargetPose, BotLay.TryLay - SAIN, ORBIT, PIT and EFT's own brain alike) and keeps the last pose they asked
    /// for. The hold ends with the crossing (ReleasePose) or with the lease (Release / ReleaseAll / a dead bot), and then
    /// that deferred pose - or the pose before the hold - is written back (PosturePolicy.Restore): a deferral, not a drop.
    /// BotMover.ManualUpdate turns the TargetPose into Player.ChangePose every frame (also while the agent pauses the mover),
    /// and EFT refuses to stand a body into a ceiling (MovementContext.SetPoseLevel / CanStandAt).
    /// A pose that rises although the guard refused nothing was written past the guard: a bypass. The crouch links are
    /// then hidden for the rest of the raid (CrouchHidden, v2.pose.bypass).
    /// </summary>
    internal static partial class MotionDriver
    {
        private sealed class PoseHold
        {
            internal BotOwner Bot;
            internal BotMover Mover;
            internal long Generation;
            internal float Pose, Before, Deferred = float.NaN;
            internal int Refusals;
            internal float Since;
        }

        private static readonly Dictionary<int, PoseHold> PoseHolds = new Dictionary<int, PoseHold>();
        private static readonly Dictionary<string, int> RefusalSources = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly List<int> PoseEnded = new List<int>();
        private static bool poseWriting;
        internal static int PoseHoldsStarted, PoseRestores, PoseGuardRefusals, PoseBypasses, PoseLayRefusals, PoseHoldsDropped;
        /// <summary>RC171h: a pose writer went past the guard this raid; crouch links and the forced crouch mode are off.</summary>
        internal static bool CrouchHidden;

        internal static bool AnyPoseHold => PoseHolds.Count > 0;

        internal static bool HoldsPose(BotOwner bot) => bot != null && PoseHolds.Count > 0 && PoseHolds.ContainsKey(bot.GetInstanceID());

        /// <summary>The guard refusals since this bot's hold began (-1: no hold).</summary>
        internal static int PoseRefusals(in MotionLease lease) => lease.Valid && PoseHolds.TryGetValue(lease.BotInstanceId, out PoseHold h) ? h.Refusals : -1;

        internal static float PoseLevel(BotOwner bot)
        {
            try { return bot?.GetPlayer?.MovementContext != null ? bot.GetPlayer.MovementContext.PoseLevel : float.NaN; }
            catch { return float.NaN; }
        }

        /// <summary>
        /// Hold the bot of this lease at a pose (0 lowest .. 1 standing). Idempotent: called every frame of the crossing.
        /// The first call records the pose to restore and gets a lying bot up. Refused for a lease that is not current.
        /// </summary>
        internal static bool HoldPose(in MotionLease lease, float pose)
        {
            Held h = Current(lease);
            BotMover mover = h?.Bot?.Mover;
            if (mover == null || CrouchHidden) return false;
            pose = PosturePolicy.Normalize(pose);
            if (!PoseHolds.TryGetValue(lease.BotInstanceId, out PoseHold hold) || hold.Generation != lease.Generation)
            {
                if (hold != null) Restore(lease.BotInstanceId, hold, "superseded");
                float before;
                try { before = mover.TargetPose; } catch { before = PosturePolicy.Standing; }
                FollowerHolds.Remove(lease.BotInstanceId);   // RC171i: an agent hold wins over a legacy follower hold
                hold = new PoseHold { Bot = h.Bot, Mover = mover, Generation = lease.Generation, Pose = pose, Before = before, Since = Time.time };
                PoseHolds[lease.BotInstanceId] = hold;
                PoseHoldsStarted++;
                try { if (h.Bot.BotLay != null && h.Bot.BotLay.IsLay) h.Bot.BotLay.GetUp(true); } catch { }
            }
            hold.Pose = pose;
            WritePose(mover, pose);
            return true;
        }

        /// <summary>End the hold of this lease's bot and write back the deferred / earlier pose. Returns the pose written (NaN: no hold).</summary>
        internal static float ReleasePose(in MotionLease lease, string reason)
        {
            if (!lease.Valid || !PoseHolds.TryGetValue(lease.BotInstanceId, out PoseHold hold)) return float.NaN;
            return Restore(lease.BotInstanceId, hold, reason);
        }

        private static float Restore(int id, PoseHold hold, string reason)
        {
            PoseHolds.Remove(id);
            float to = PosturePolicy.Restore(hold.Before, hold.Deferred);
            bool alive = false;
            try { alive = hold.Bot != null && !hold.Bot.IsDead && hold.Mover != null; } catch { }
            if (alive) { WritePose(hold.Mover, to); PoseRestores++; } else PoseHoldsDropped++;
            try
            {
                Runtime.WriteDiagnosticsV2Event("v2.agent.pose", alive ? hold.Bot : null, new
                {
                    phase = "restored", reason, held = Math.Round(hold.Pose, 2), restoredTo = Math.Round(to, 2),
                    before = Math.Round(hold.Before, 2), deferred = float.IsNaN(hold.Deferred) ? (double?)null : Math.Round(hold.Deferred, 2),
                    refusals = hold.Refusals, seconds = Math.Round(Time.time - hold.Since, 2), alive
                });
            }
            catch { }
            return to;
        }

        private static void WritePose(BotMover mover, float pose)
        {
            poseWriting = true;
            try { mover.SetPose(pose); }
            catch { }
            finally { poseWriting = false; }
        }

        /// <summary>
        /// A held pose lost while the guard refused nothing: someone wrote the body past the guard. Hides the crouch
        /// links for the raid. Returns whether it was a bypass.
        /// </summary>
        internal static bool NotePoseLost(in MotionLease lease, float level)
        {
            int refusals = PoseRefusals(lease);
            if (!PosturePolicy.Bypass(true, refusals < 0 ? 0 : refusals)) return false;
            PoseBypasses++;
            bool first = !CrouchHidden;
            CrouchHidden = true;
            Held h = Current(lease);
            Runtime.WriteDiagnosticsV2Event("v2.pose.bypass", h?.Bot, new
            {
                level = Math.Round(level, 2), held = PoseHolds.TryGetValue(lease.BotInstanceId, out PoseHold hold) ? Math.Round(hold.Pose, 2) : -1,
                crouchHidden = true, first, guardInstalled = PoseGuard.Installed
            });
            return true;
        }

        /// <summary>Holds whose lease ended without ReleasePose (the agent dropped, a reset) are restored here; held poses are re-written.</summary>
        private static void TickPoses()
        {
            if (PoseHolds.Count == 0) return;
            PoseEnded.Clear();
            foreach (var kv in PoseHolds)
            {
                PoseHold hold = kv.Value;
                bool leased = Leases.TryGetValue(kv.Key, out Held h) && h.Generation == hold.Generation;
                bool dead = true;
                try { dead = hold.Bot == null || hold.Bot.IsDead || hold.Mover == null; } catch { }
                if (!leased || dead) { PoseEnded.Add(kv.Key); continue; }
                WritePose(hold.Mover, hold.Pose);
            }
            foreach (int id in PoseEnded) if (PoseHolds.TryGetValue(id, out PoseHold hold)) Restore(id, hold, "leaseEnded");
            PoseEnded.Clear();
        }

        private static void ReleasePoses(HashSet<int> keep, string reason)
        {
            if (PoseHolds.Count == 0) return;
            PoseEnded.Clear();
            foreach (int id in PoseHolds.Keys) if (keep == null || !keep.Contains(id)) PoseEnded.Add(id);
            foreach (int id in PoseEnded) if (PoseHolds.TryGetValue(id, out PoseHold hold)) Restore(id, hold, reason);
            PoseEnded.Clear();
        }

        private static void ResetPoses()
        {
            ReleasePoses(null, "raidReset");
            PoseHoldsStarted = PoseRestores = PoseGuardRefusals = PoseBypasses = PoseLayRefusals = PoseHoldsDropped = 0;
            RefusalSources.Clear();
            CrouchHidden = false;
        }

        /// <summary>The pose writers the guard refused this raid, by assembly (v2.agent.summary posture.refusedBy).</summary>
        internal static Dictionary<string, int> PoseRefusalSources() => new Dictionary<string, int>(RefusalSources, StringComparer.Ordinal);

        // ---------------- the guard (called by PoseGuard's prefixes) ----------------

        /// <summary>A pose write to this mover: false (skip it) while an agent holds the bot's pose; the value is kept for the restore.</summary>
        internal static bool AllowPoseWrite(BotMover mover, float value)
        {
            if (poseWriting || PoseHolds.Count == 0 || mover == null) return true;
            foreach (var kv in PoseHolds)
            {
                PoseHold hold = kv.Value;
                if (!ReferenceEquals(hold.Mover, mover)) continue;
                if (PosturePolicy.Finite(value) && value >= 0f && value <= 1f) hold.Deferred = value;
                hold.Refusals++;
                PoseGuardRefusals++;
                if (hold.Refusals == 1 || hold.Refusals % 200 == 0) NoteSource();
                return false;
            }
            return true;
        }

        /// <summary>BotLay.TryLay for a held bot: refused (a lying body cannot crouch-walk).</summary>
        internal static bool AllowLay(BotOwner bot)
        {
            if (PoseHolds.Count == 0 || bot == null || !PoseHolds.TryGetValue(bot.GetInstanceID(), out PoseHold hold)) return true;
            hold.Refusals++;
            PoseLayRefusals++;
            PoseGuardRefusals++;
            if (hold.Refusals == 1) NoteSource();
            return false;
        }

        /// <summary>The first frame on the stack outside EFT, Harmony and this plugin: the writer's assembly.</summary>
        private static void NoteSource()
        {
            string source = WriterSource();
            RefusalSources.TryGetValue(source, out int n);
            RefusalSources[source] = n + 1;
        }

        /// <summary>RC171i: the writer's assembly (shared by agent and follower holds).</summary>
        internal static string WriterSource()
        {
            string source = "EFT";
            try
            {
                Assembly self = typeof(MotionDriver).Assembly, eft = typeof(BotMover).Assembly;
                var trace = new StackTrace(2, false);
                for (int i = 0; i < trace.FrameCount; i++)
                {
                    MethodBase m = trace.GetFrame(i)?.GetMethod();
                    Assembly a = m?.DeclaringType?.Assembly;
                    if (a == null || a == self || a == eft) continue;
                    string name = a.GetName().Name;
                    if (name.StartsWith("0Harmony", StringComparison.Ordinal) || name.StartsWith("MonoMod", StringComparison.Ordinal) ||
                        name.StartsWith("HarmonySharedState", StringComparison.Ordinal) || name.StartsWith("mscorlib", StringComparison.Ordinal) ||
                        name.StartsWith("UnityEngine", StringComparison.Ordinal)) continue;
                    source = name;
                    break;
                }
            }
            catch { source = "unknown"; }
            return source;
        }
    }

    /// <summary>
    /// RC171h: the pose guard's Harmony prefixes (Priority.First). Each one asks MotionDriver whether the write may go
    /// through; with no hold anywhere that is one dictionary count, nothing else. Three pose entry points are patched
    /// because the small ones may be inlined into their callers by the JIT; a write that slips past all three shows up
    /// as a bypass (MotionDriver.NotePoseLost).
    /// </summary>
    internal static class PoseGuard
    {
        internal static bool Installed;
        internal static int Patched;

        internal static void Install(Harmony harmony)
        {
            Patched = 0;
            Patch(harmony, AccessTools.Method(typeof(BotOwner), "SetPose", new[] { typeof(float) }), nameof(OwnerSetPosePrefix));
            Patch(harmony, AccessTools.Method(typeof(BotMover), "SetPose", new[] { typeof(float) }), nameof(MoverSetPosePrefix));
            Patch(harmony, AccessTools.PropertySetter(typeof(BotMover), "TargetPose"), nameof(MoverSetPosePrefix));
            Patch(harmony, AccessTools.Method(typeof(BotLay), "TryLay"), nameof(TryLayPrefix));
            Installed = Patched > 0;
        }

        private static void Patch(Harmony harmony, MethodBase target, string prefix)
        {
            if (target == null) { Core.Logger.Instance?.LogWarning("[BT][PoseGuard] patch target missing for " + prefix); return; }
            try
            {
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(PoseGuard), prefix) { priority = Priority.First });
                Patched++;
            }
            catch (Exception e) { Core.Logger.Instance?.LogWarning("[BT][PoseGuard] patch failed for " + prefix + ": " + e.Message); }
        }

        // RC171i: the legacy follower holds (MotionDriver.FollowerPosture) go through the same prefixes
        private static bool OwnerSetPosePrefix(BotOwner __instance, float __0)
        {
            try { return MotionDriver.AllowPoseWrite(__instance?.Mover, __0) && MotionDriver.AllowFollowerPoseWrite(__instance?.Mover, __0); }
            catch { return true; }
        }

        private static bool MoverSetPosePrefix(BotMover __instance, float __0)
        {
            try { return MotionDriver.AllowPoseWrite(__instance, __0) && MotionDriver.AllowFollowerPoseWrite(__instance, __0); }
            catch { return true; }
        }

        private static bool TryLayPrefix(BotLay __instance, ref bool __result)
        {
            if (!MotionDriver.AnyPoseHold && !MotionDriver.AnyFollowerPoseHold) return true;
            try
            {
                BotOwner owner = Traverse.Create(__instance).Field("_owner").GetValue<BotOwner>();
                if (MotionDriver.AllowLay(owner) && MotionDriver.AllowFollowerLay(owner)) return true;
                __result = false;
                return false;
            }
            catch { return true; }
        }
    }
}
