#nullable disable
using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.Core
{
    // RC171d learning intake bridge. The decisions live in CoreV2.Knowledge.LearningIntakePolicy (pure) and the
    // measurements in LearningAudit; this partial only reaches the legacy learner's private types:
    // - a Harmony prefix on RememberLearnedTraversalEdge (every new and refreshed demonstration passes it) refuses
    //   WalkThrough / DropDown demonstrations that teach nothing (crouched in place, crouched where a standing body
    //   walks, stairs and floor the plain NavMesh already walks);
    // - a read-only snapshot of the learned records for the raid-start audit;
    // - flagged WalkThroughs join the legacy follower's own runtime-only disproof set for this raid;
    // - RC171e: flagged stair DropDowns are held: a Harmony postfix on the per-follower quarantine check
    //   (IsFollowerTraversalEdgeQuarantined: route selection and route-mission steps) reports them quarantined for
    //   every follower this raid. The legacy follower has no DropDown disproof set.
    // Data/Learning is never written from here.
    internal static partial class FollowerTraversalTestRuntime
    {
        private static bool learningIntakeGateInstalled, learningAuditHoldInstalled, learningIntakeInstallAttempted;
        private static readonly HashSet<int> LearningAuditHeldDropDowns = new HashSet<int>();
        private static readonly HashSet<int> LearningAuditHeldReported = new HashSet<int>();
        internal static int LearningAuditHeldChecks;

        internal static void InstallLearningIntakeGate(Harmony harmony)
        {
            if (learningIntakeInstallAttempted || harmony == null) return;
            learningIntakeInstallAttempted = true;
            try
            {
                var target = AccessTools.Method(typeof(FollowerTraversalTestRuntime), "RememberLearnedTraversalEdge");
                var prefix = AccessTools.Method(typeof(FollowerTraversalTestRuntime), nameof(LearningIntakePrefix));
                if (target == null || prefix == null)
                    Logger.LogWarning("[BT] RC171d learning intake gate not installed: method not found");
                else
                {
                    harmony.Patch(target, prefix: new HarmonyMethod(prefix));
                    learningIntakeGateInstalled = true;
                }
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[BT] RC171d learning intake gate not installed: " + ex.Message);
            }
            try
            {
                var quarantine = AccessTools.Method(typeof(FollowerTraversalTestRuntime), "IsFollowerTraversalEdgeQuarantined");
                var postfix = AccessTools.Method(typeof(FollowerTraversalTestRuntime), nameof(LearningAuditHoldPostfix));
                if (quarantine == null || postfix == null)
                {
                    Logger.LogWarning("[BT] RC171e learning audit DropDown hold not installed: method not found");
                    return;
                }
                harmony.Patch(quarantine, postfix: new HarmonyMethod(postfix));
                learningAuditHoldInstalled = true;
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[BT] RC171e learning audit DropDown hold not installed: " + ex.Message);
            }
        }

        internal static bool LearningAuditHoldInstalled => learningAuditHoldInstalled;

        // RC171e Harmony postfix: a held DropDown is quarantined for every follower this raid (runtime only).
        private static void LearningAuditHoldPostfix(string profileId, int edgeId, ref bool __result)
        {
            if (__result || edgeId <= 0 || string.IsNullOrEmpty(profileId) || !LearningAuditHeldDropDowns.Contains(edgeId)) return;
            __result = true;
            LearningAuditHeldChecks++;
            if (LearningAuditHeldReported.Add(edgeId))
                WriteEvent("learning.audit.held", null, new { edgeId, kind = "DropDown", verdict = "navMeshWalks", profileId, firstAtRaidTime = Math.Round(Time.time, 1) });
        }

        internal static bool LearningIntakeGateInstalled => learningIntakeGateInstalled;

        // Harmony prefix: false skips the learner (returns 0, "not learned"). Runtime-only alternatives are never
        // persisted and stay untouched; Vault / Climb / Jump are actions the NavMesh cannot do and pass.
        private static bool LearningIntakePrefix(Vector3 rawStart, Vector3 rawEnd, string kind,
            PlayerTraversalMotionProfile motion, List<Vector3> walkThroughCorridorSamples, bool runtimeOnlyTraversal, ref int __result)
        {
            try
            {
                if (!raidActive || runtimeOnlyTraversal || !LearningIntakePolicy.Audited(kind)) return true;
                if (!IsFinite(rawStart) || !IsFinite(rawEnd)) return true;
                bool walk = LearningIntakePolicy.IsWalk(kind);
                float pose = walk ? FollowerCapabilityPosturePolicy.Normalize(motion?.RequiredPose ?? 1f) : 1f;
                string mode = motion?.ApproachMode;
                float speed = motion != null ? motion.ApproachSpeed : float.NaN;
                AuditResult r = LearningAudit.Judge(kind, rawStart, rawEnd, pose, mode, speed, walk ? walkThroughCorridorSamples : null);   // RC171f
                LearningAudit.NoteIntake(r.Verdict);
                if (r.Verdict == null)
                {
                    // RC171g: say why a demonstration was kept (raid 165636 had to infer it), 60 lines a raid at most
                    if (LearningAudit.IntakeKeptLogged < LearningIntakePolicy.MaxKeptEvents)
                    {
                        LearningAudit.IntakeKeptLogged++;
                        WriteEvent("learning.intake.kept", null, new
                        {
                            kind,
                            kept = r.KeptReason(),
                            detail = r.Detail(),
                            pose = Math.Round(pose, 2),
                            mode,
                            speed = float.IsNaN(speed) ? (double?)null : Math.Round(speed, 2),
                            start = new { x = Math.Round(rawStart.x, 2), y = Math.Round(rawStart.y, 2), z = Math.Round(rawStart.z, 2) },
                            end = new { x = Math.Round(rawEnd.x, 2), y = Math.Round(rawEnd.y, 2), z = Math.Round(rawEnd.z, 2) }
                        });
                    }
                    return true;
                }
                WriteEvent("learning.intake.refused", null, new
                {
                    kind,
                    verdict = r.Verdict,
                    detail = r.Detail(),
                    pose = Math.Round(pose, 2),
                    mode,
                    speed = float.IsNaN(speed) ? (double?)null : Math.Round(speed, 2),
                    start = new { x = Math.Round(rawStart.x, 2), y = Math.Round(rawStart.y, 2), z = Math.Round(rawStart.z, 2) },
                    end = new { x = Math.Round(rawEnd.x, 2), y = Math.Round(rawEnd.y, 2), z = Math.Round(rawEnd.z, 2) },
                    refusedThisRaid = LearningAudit.IntakeRefused
                });
                __result = 0;
                return false;
            }
            catch (Exception ex)
            {
                Logger.LogWarning("[BT] RC171d learning intake check failed (record kept): " + ex.Message);
                return true;
            }
        }

        /// <summary>Read-only copy of the learned WalkThrough / DropDown records for the raid-start audit.</summary>
        internal static void SnapshotLearningAuditRecords(List<AuditRecord> into)
        {
            into.Clear();
            foreach (LearnedTraversalEdge e in LearnedTraversalEdges)
            {
                if (e == null || e.Disabled || e.RuntimeOnlyTraversal || e.SyntheticPhysicalCorridor) continue;
                if (!LearningIntakePolicy.Audited(e.Kind) || !IsFinite(e.RawStart) || !IsFinite(e.RawEnd)) continue;
                bool walk = LearningIntakePolicy.IsWalk(e.Kind);
                into.Add(new AuditRecord
                {
                    LegacyId = e.Id,
                    Key = e.ExperienceKey,
                    Kind = walk ? "WalkThrough" : "DropDown",
                    Mode = e.ApproachMode,
                    Speed = e.ApproachSpeed,
                    Pose = walk ? FollowerCapabilityPosturePolicy.Normalize(e.RequiredPose) : 1f,
                    Start = e.RawStart,
                    End = e.RawEnd,
                    Lane = walk && e.WalkThroughCorridorSamples != null && e.WalkThroughCorridorSamples.Count > 0
                        ? new List<Vector3>(e.WalkThroughCorridorSamples) : null,   // RC171f
                    NativeSuccesses = e.NativeSuccessCount
                });
            }
        }

        /// <summary>RC171e: flagged stair DropDowns are quarantined for every follower this raid (runtime only, never saved).</summary>
        internal static int HoldLearnedDropDowns(List<int> legacyIds)
        {
            int added = 0;
            if (legacyIds == null) return 0;
            foreach (int id in legacyIds)
                if (id > 0 && LearningAuditHeldDropDowns.Add(id)) added++;
            return added;
        }

        internal static void ClearLearningAuditHolds()
        {
            LearningAuditHeldDropDowns.Clear();
            LearningAuditHeldReported.Clear();
            LearningAuditHeldChecks = 0;
        }

        /// <summary>Flagged WalkThroughs are unusable for the legacy follower this raid (runtime only, never saved).</summary>
        internal static int SetAsideLearnedWalkThroughs(List<int> legacyIds)
        {
            int added = 0;
            if (legacyIds == null) return 0;
            foreach (int id in legacyIds)
                if (id > 0 && LearningV349CurrentRaidSemanticDisproofEdges.Add(id)) added++;
            return added;
        }
    }
}
