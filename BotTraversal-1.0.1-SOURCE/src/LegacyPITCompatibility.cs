using EFT;
using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Host;

namespace BotTraversal
{
    /// <summary>
    /// Candidate interop for legacy PIT V475 (0.9.1.242) only. Never claim a bot until
    /// old traversal lifecycle hooks are suspended and the old subscriber is removed.
    /// Do not disable PIT combat, Follow, grenade, Marksman, or team creation.
    /// RC184 (retirement plan, item 13 C): the standalone PIT's contract (its types, the command reader, the F4 hook and
    /// release fallback, the follow-way check) is Core v2's own PitContract, read by members and never by a version. This
    /// class keeps only the embedded V475 handoff and forwards the rest for the legacy core. RC192: the legacy core is deleted;
    /// only the embedded V475 handoff (its own traversal runtime suspended, so Core v2 is the one traversal owner) and the
    /// collision owner check are left.
    /// </summary>
    internal static class LegacyPITCompatibility
    {
        private const string LegacyVersion = "0.9.1.242";
        private const string PatchId = "bottraversal.legacypit.v475";
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private static bool attached;
        private static bool manualTeleportPreparation;
        private static readonly Dictionary<string, float> ManualTeleportCooldown = new Dictionary<string, float>(StringComparer.Ordinal);
        // RC184: forwarded to Core v2's PitContract
        internal static bool IsOriginalManualRegroupInProgress => PitContract.ManualRegroupInProgress;
        internal static bool SupportsOriginalFollowBridge => PitContract.FollowBridgeSupported;
        internal static bool OriginalPITWithoutTraversal => PitContract.Standalone;
        internal static string StandaloneVersion => PitContract.Version;
        internal static string ContractStatus => PitContract.Status;
        private static bool warned;
        private static float nextAttempt;
        private static Type collisionType;
        internal static bool Attached => attached;

        private static bool BlockLegacyRuntime() => false;

        /// <summary>RC184: the embedded V475 handoff only (the standalone PIT is PitContract's).</summary>
        internal static void TryAttach()
        {
            if (attached || PitContract.Standalone || Time.unscaledTime < nextAttempt) return;
            nextAttempt = Time.unscaledTime + 1.0f;
            Assembly legacy = PitContract.FindPitAssembly(out _, out _);
            if (legacy == null) return;
            Type runtime = legacy.GetType(PitContract.EmbeddedRuntimeType, false);
            if (runtime == null) return;   // RC184: the standalone PIT (no embedded runtime) is Core v2's PitContract
            // PIT V475 deliberately sets AssemblyVersion=0.9.1.0; the actual build
            // identity is the BepInPlugin attribute, not the CLR assembly version.
            Type plugin = legacy.GetType("pitTeam.pitFireTeam", false);
            bool exactV475 = HasPluginIdentity(plugin, LegacyVersion);
            if (!exactV475)
            {
                WarnOnce("Legacy PIT plugin identity is not V475/0.9.1.242; original PIT remains its own Traversal owner.");
                return;
            }
            Type hub = legacy.GetType("pitTeam.Modules.BotOwnerUpdateHub", false);
            collisionType = legacy.GetType("pitTeam.Components.FireteamSoftCollision", false);
            MethodInfo unsubscribe = hub?.GetMethod("Unregister", Flags, null, new[] { typeof(string) }, null);
            MethodInfo shutdown = runtime.GetMethod("Shutdown", Flags, null, Type.EmptyTypes, null);
            MethodInfo prefix = typeof(LegacyPITCompatibility).GetMethod(nameof(BlockLegacyRuntime), Flags);
            string[] lifecycle = { "Initialize", "EnsureRaidStarted", "StartRaid", "TickMainThread", "OnBotOwnerUpdate" };
            MethodInfo[] target = lifecycle.Select(name => runtime.GetMethods(Flags).SingleOrDefault(method => method.Name == name)).ToArray();
            if (unsubscribe == null || shutdown == null || prefix == null || collisionType == null || target.Any(x => x == null))
            {
                WarnOnce("Legacy PIT V475 interop contract incomplete; preserving original owner and blocking BT takeover.");
                return;
            }
            // Strict preflight completed before any side effects. The legacy source is known
            // to register one UpdateHub callback and to restart via these lifecycle methods.
            var harmony = new Harmony(PatchId);
            var patched = new List<MethodInfo>();
            try
            {
                foreach (MethodInfo method in target)
                {
                    harmony.Patch(method, prefix: new HarmonyMethod(prefix));
                    patched.Add(method);
                }
                shutdown.Invoke(null,null); // safely close old raid and unsubscribe legacy callback
                unsubscribe.Invoke(null,new object[] { "pitTeam.FollowerTraversalTestRuntime" });
                attached = true;
                PitContract.NoteEmbeddedHandoff(true);   // RC184: Core v2 may claim the followers (PitFollowers.IsPit)
                PitContract.InstallCommandReader(legacy);
                global::BotTraversal.CoreV2.Diagnostics.V2Log.Info("Legacy PIT V475 Traversal suspended; Bot Traversal is now the sole Traversal lifecycle owner (candidate; runtime validation required).");
                EnforceCollisionSingleOwner();
            }
            catch (Exception ex)
            {
                // Roll back all interception patches if any step fails. Never leave
                // a half-installed legacy bridge silently controlling movement.
                foreach (MethodInfo method in patched)
                {
                    try { harmony.Unpatch(method, HarmonyPatchType.Prefix, PatchId); }
                    catch (Exception rollbackError) { global::BotTraversal.CoreV2.Diagnostics.V2Log.Error("Legacy PIT rollback failed: " + rollbackError); }
                }
                global::BotTraversal.CoreV2.Diagnostics.V2Log.Error("Legacy PIT takeover failed; refusing dual Traversal ownership. Restart the game before trying again: " + ex);
                attached = false;
                PitContract.NoteEmbeddedHandoff(false);
                warned = true;
            }
        }

        private static bool HasPluginIdentity(Type plugin, string version)
        {
            return plugin != null && plugin.GetCustomAttributesData().Any(attribute =>
                attribute.AttributeType.FullName == "BepInEx.BepInPlugin" &&
                attribute.ConstructorArguments.Count >= 3 &&
                string.Equals(attribute.ConstructorArguments[0].Value as string,
                    "xyz.pit.fireteam", StringComparison.Ordinal) &&
                string.Equals(attribute.ConstructorArguments[2].Value as string,
                    version, StringComparison.Ordinal));
        }

        internal static void EnforceCollisionSingleOwner()
        {
            if (!attached) return;
            try
            {
                GameObject oldHelpers = GameObject.Find("PitFireTeam_RuntimeHelpers");
                if (oldHelpers == null) return;
                foreach (MonoBehaviour component in oldHelpers.GetComponents<MonoBehaviour>())
                    if (component != null && component.enabled && collisionType.IsInstanceOfType(component))
                        component.enabled = false; // original OnDisable restores its own collider pairs
            }
            catch (Exception ex) { WarnOnce("Legacy collision handoff could not be verified: " + ex.Message); }
        }

        private static void WarnOnce(string message)
        {
            if (warned) return;
            warned = true;
            global::BotTraversal.CoreV2.Diagnostics.V2Log.Warning(message);
        }
    }
}
