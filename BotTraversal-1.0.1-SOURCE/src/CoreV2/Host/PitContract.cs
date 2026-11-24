#nullable disable
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT;
using HarmonyLib;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC184 (retirement plan, item 13 C): Core v2's own PIT compatibility layer. Up to RC183 Core v2 asked the legacy
    /// LegacyPITCompatibility whether PIT is attached, which version, whether F4 (PIT's manual regroup) is under way and
    /// whether a path write is PIT's own follow way. Now Core v2 reads PIT itself:
    /// - PIT is found by its BepInEx plugin id; its types and members are found by name; its version is read for the log
    ///   only and never admits or refuses anything (the user, 2026-11-24: hooks must keep working after PIT / SAIN / ORBIT
    ///   updates). A missing member is named in the status ("contractMissing:...").
    /// - the PIT command reader (PitEnvironment's command provider), the F4 hook (PIT's own manual regroup method, entry and
    ///   finalizer), the F4 release fallback and the "is this PIT's follow way" stack check live here.
    /// The legacy core reads this state (LegacyPITCompatibility forwards); only the old embedded-traversal PIT build's
    /// handoff stays there, and it tells this layer when it is attached (<see cref="NoteEmbeddedHandoff"/>).
    /// </summary>
    internal static class PitContract
    {
        internal const string PluginGuid = "xyz.pit.fireteam";
        internal const string RegistryType = "pitTeam.Modules.BossPlayers";
        internal const string FollowerType = "pitTeam.Components.BotFollowerPlayer";
        internal const string EmbeddedRuntimeType = "pitTeam.Modules.FollowerTraversalTestRuntime";
        internal const string FollowActionPrefix = "pitTeam.BigBrain.Actions.FollowAction";
        internal const string ManualRegroupMethod = "_BotTeleport";
        internal const string TeleportKeyField = "teleportKey";
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        private static Assembly pit;
        private static Type pluginType;
        private static float nextAttempt;
        private static bool warned;

        /// <summary>The standalone PIT (no embedded traversal runtime) is admitted: its follower types and command reader hold.</summary>
        internal static bool Standalone { get; private set; }
        internal static bool CommandReaderReady { get; private set; }
        internal static bool EmbeddedRuntime { get; private set; }
        internal static bool EmbeddedHandoffAttached { get; private set; }
        /// <summary>PIT's version (BepInPlugin), for the log only.</summary>
        internal static string Version { get; private set; }
        /// <summary>"active", "contractMissing:...", or null before PIT is found.</summary>
        internal static string Status { get; private set; }
        internal static int Attempts;

        /// <summary>The learned-route Follow bridge for the standalone PIT may run (was LegacyPITCompatibility.SupportsOriginalFollowBridge).</summary>
        internal static bool FollowBridgeSupported => Standalone && CommandReaderReady;

        internal static Assembly PitAssembly => pit;

        /// <summary>Once a second until PIT is found and read (BotTraversalPlugin, while traversal is on).</summary>
        internal static void TryAttach()
        {
            if (Status != null || Time.unscaledTime < nextAttempt) return;
            nextAttempt = Time.unscaledTime + 1.0f;
            Attempts++;
            Assembly found = FindPitAssembly(out Type plugin, out string version);
            if (found == null) return;
            pit = found;
            pluginType = plugin;
            Version = version;
            EmbeddedRuntime = found.GetType(EmbeddedRuntimeType, false) != null;
            if (EmbeddedRuntime) { Status = PitContractPolicy.EmbeddedStatus; return; }   // the legacy handoff's case
            string missing = !HasPluginIdentity(plugin) ? "pluginIdentity:" + (version ?? "none") :
                found.GetType(RegistryType, false) == null ? RegistryType :
                found.GetType(FollowerType, false) == null ? FollowerType : null;
            if (missing != null)
            {
                Status = PitContractPolicy.StatusOf(true, false, missing, false);
                WarnOnce("[PIT compatibility] Standalone PIT " + (version ?? "?") + " not admitted: " + missing +
                    ". Bot Traversal leaves PIT's teammates to PIT (no learned-route Follow integration).");
                return;
            }
            InstallCommandReader(found);
            Standalone = CommandReaderReady;
            Status = PitContractPolicy.StatusOf(true, false, null, CommandReaderReady);
            if (!CommandReaderReady) return;
            InstallManualRegroupHook();
            V2Log.Info("[PIT compatibility] Standalone PIT " + version + " detected; follower contract verified (types, command reader, " +
                "manual regroup " + (ManualRegroupHooked ? "hooked" : "not hooked") + "); learned-route Follow integration ready. PIT retains combat, explicit commands and manual regroup.");
        }

        /// <summary>PIT's assembly, found by its plugin id (BepInEx), else by its follower registry type's name - never by a version.</summary>
        internal static Assembly FindPitAssembly(out Type plugin, out string version)
        {
            plugin = null; version = null;
            try
            {
                if (Chainloader.PluginInfos != null && Chainloader.PluginInfos.TryGetValue(PluginGuid, out var info) && info != null)
                {
                    version = info.Metadata?.Version?.ToString();
                    plugin = info.Instance != null ? info.Instance.GetType() : null;
                    if (plugin != null) return plugin.Assembly;
                }
            }
            catch { }
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t;
                try { t = a.GetType(RegistryType, false); } catch { continue; }
                if (t == null) continue;
                try { plugin = a.GetTypes().FirstOrDefault(x => HasPluginIdentity(x)); } catch { plugin = null; }
                if (version == null) version = PluginVersion(plugin);
                return a;
            }
            return null;
        }

        /// <summary>The type carries PIT's BepInPlugin attribute (by its plugin id; any version).</summary>
        internal static bool HasPluginIdentity(Type plugin)
            => plugin != null && plugin.GetCustomAttributesData().Any(attribute =>
                attribute.AttributeType.FullName == "BepInEx.BepInPlugin" && attribute.ConstructorArguments.Count >= 3 &&
                PitContractPolicy.IsPitGuid(attribute.ConstructorArguments[0].Value as string));

        private static string PluginVersion(Type plugin)
        {
            try
            {
                var attribute = plugin?.GetCustomAttributesData().FirstOrDefault(a => a.AttributeType.FullName == "BepInEx.BepInPlugin" && a.ConstructorArguments.Count >= 3);
                return attribute?.ConstructorArguments[2].Value as string;
            }
            catch { return null; }
        }

        /// <summary>
        /// PIT's explicit commands (Hold / Move / combat) for Core v2 and the legacy core (PitEnvironment's provider). The enum
        /// is PIT's own: never cast to Bot Traversal's or assume its numbers - a present command reads as Hold (PitContractPolicy).
        /// </summary>
        internal static void InstallCommandReader(Assembly assembly)
        {
            if (CommandReaderReady || assembly == null) return;
            try
            {
                Type bossPlayers = assembly.GetType(RegistryType, false);
                Type followerType = assembly.GetType(FollowerType, false);
                MethodInfo lookup = bossPlayers?.GetMethod("GetFollowerByProfileId", Flags, null, new[] { typeof(string) }, null);
                MethodInfo peek = followerType?.GetMethod("TryPeekActiveCommand", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                var parameters = peek?.GetParameters();
                if (lookup == null || followerType == null || !followerType.IsAssignableFrom(lookup.ReturnType) ||
                    peek == null || peek.ReturnType != typeof(bool) || parameters.Length != 3 ||
                    !parameters[0].ParameterType.IsByRef || !parameters[0].ParameterType.GetElementType().IsEnum ||
                    parameters[1].ParameterType != typeof(Vector3).MakeByRefType() ||
                    parameters[2].ParameterType != typeof(float).MakeByRefType())
                {
                    V2Log.Warning("[PIT compatibility] No command-reader contract; BT's independent Follow bridge will remain disabled to protect Hold/Move orders.");
                    return;
                }
                PitEnvironment.RegisterCommandProvider(id =>
                {
                    try
                    {
                        object follower = lookup.Invoke(null, new object[] { id });
                        if (follower == null) return 0;
                        object[] args = { null, Vector3.zero, 0f };
                        bool present = peek.Invoke(follower, args) is bool result && result;
                        return PitContractPolicy.CommandClaim(true, present);
                    }
                    catch { return PitContractPolicy.CommandClaim(false, false); }
                });
                CommandReaderReady = true;
            }
            catch (Exception ex)
            {
                V2Log.Warning("[PIT compatibility] Command reader unavailable; refusing independent Follow takeover: " + ex.Message);
            }
        }

        /// <summary>The legacy core attached the old embedded-traversal PIT's handoff (its followers may then be claimed).</summary>
        internal static void NoteEmbeddedHandoff(bool attached) { EmbeddedHandoffAttached = attached; }

        // ---- F4: PIT's own manual regroup -------------------------------------------------------------------------------
        [ThreadStatic] private static bool manualRegroupScope;
        private static float manualRegroupGraceUntil;
        private static ConfigEntry<KeyboardShortcut> teleportShortcut;
        private static MethodInfo teleportMethod;
        private static UnityEngine.Object pluginComponent;
        private static int lastManualRegroupFallbackFrame = -1;
        private static float nextManualRegroupDiagnostic;

        internal static bool ManualRegroupHooked { get; private set; }
        /// <summary>PIT's manual regroup method is running on this thread right now.</summary>
        internal static bool ManualRegroupScope => manualRegroupScope;
        internal static int LastManualRegroupFrame { get; private set; } = -1;
        internal static int ManualRegroups;

        /// <summary>F4 is under way: PIT's manual regroup method runs, or ran less than 2 s ago.</summary>
        internal static bool ManualRegroupInProgress => manualRegroupScope || Time.unscaledTime < manualRegroupGraceUntil;

        // Intercept PIT's actual command boundary (by its method's name and shape) rather than guessing from F4 input.
        private static void InstallManualRegroupHook()
        {
            if (ManualRegroupHooked || pluginType == null) return;
            try
            {
                MethodInfo command = pluginType.GetMethod(ManualRegroupMethod, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance);
                MethodInfo prefix = typeof(PitContract).GetMethod(nameof(ManualRegroupPrefix), Flags);
                MethodInfo finalizer = typeof(PitContract).GetMethod(nameof(ManualRegroupFinalizer), Flags);
                if (command == null || prefix == null || finalizer == null || command.ReturnType != typeof(void) || command.GetParameters().Length != 0)
                {
                    V2Log.Warning("[PIT F4] PIT's " + ManualRegroupMethod + "(void) contract unavailable; no unsafe key-based takeover.");
                    return;
                }
                new Harmony("bottraversal.pit.manualregroup").Patch(command, prefix: new HarmonyMethod(prefix), finalizer: new HarmonyMethod(finalizer));
                ManualRegroupHooked = true;
                teleportMethod = command;
                // one lookup now: never a whole-scene component search on the F4 release frame
                pluginComponent = UnityEngine.Object.FindObjectOfType(pluginType);
                teleportShortcut = pluginType.GetField(TeleportKeyField, Flags)?.GetValue(null) as ConfigEntry<KeyboardShortcut>;
                V2Log.Info("[PIT F4] PIT's " + ManualRegroupMethod + " entry/finalizer instrumentation installed.");
            }
            catch (Exception ex)
            {
                V2Log.Error("[PIT F4] Could not instrument PIT's manual regroup: " + ex);
            }
        }

        private static void ManualRegroupPrefix()
        {
            LastManualRegroupFrame = Time.frameCount;
            manualRegroupScope = true;
            manualRegroupGraceUntil = Time.unscaledTime + PitContractPolicy.ManualRegroupGraceSeconds;
            ManualRegroups++;
            V2Log.Info("[PIT F4] PIT's " + ManualRegroupMethod + " ENTER: explicit PIT manual command owns movement.");
        }

        private static Exception ManualRegroupFinalizer(Exception __exception)
        {
            manualRegroupScope = false;
            if (__exception != null) V2Log.Error("[PIT F4] PIT's " + ManualRegroupMethod + " THREW: " + __exception);
            else V2Log.Info("[PIT F4] PIT's " + ManualRegroupMethod + " RETURNED; check bot displacement (not proof of teleport success).");
            return __exception;   // PIT's own error semantics: never swallowed
        }

        /// <summary>Logs a physical F4 press with PIT's configured shortcut (diagnostics).</summary>
        internal static void DiagnosePhysicalF4()
        {
            if (!Input.GetKeyDown(KeyCode.F4)) return;
            try
            {
                Type plugin = pluginType;
                if (plugin == null) FindPitAssembly(out plugin, out _);
                object entry = plugin?.GetField(TeleportKeyField, Flags)?.GetValue(null);
                object shortcut = entry?.GetType().GetProperty("Value", BindingFlags.Instance | BindingFlags.Public)?.GetValue(entry, null);
                V2Log.Info("[PIT F4] Physical F4 detected; PIT configured BotTeleport shortcut=" + (shortcut?.ToString() ?? "<unavailable>") +
                    "; BT standalone Follow bridge=" + Standalone + "; embedded handoff=" + EmbeddedHandoffAttached);
            }
            catch (Exception ex) { V2Log.Warning("[PIT F4] Key diagnostic failed: " + ex.Message); }
        }

        /// <summary>
        /// PIT reads its F4 only as an exact KeyboardShortcut release in its Update, which a held sprint key can swallow. At
        /// the end of the frame, when PIT did not run its own manual regroup this frame, PIT's own method is called (its
        /// spacing, health, Fika and grace guards stay PIT's). Plain F4 tolerates Shift; explicit modifiers are respected.
        /// </summary>
        internal static void DeliverMissingF4OnRelease()
        {
            if (!Standalone || !ManualRegroupHooked || teleportMethod == null || pluginType == null || teleportShortcut == null) return;
            int frame = Time.frameCount;
            if (frame == lastManualRegroupFallbackFrame || frame == LastManualRegroupFrame) return;
            KeyboardShortcut shortcut = teleportShortcut.Value;
            if (shortcut.MainKey != KeyCode.F4 || !Input.GetKeyUp(KeyCode.F4)) return;
            bool exact = shortcut.IsUp();
            bool loose = GameplayChord(shortcut);
            if (!exact && !loose) return;
            GameWorld world = Comfort.Common.Singleton<GameWorld>.Instance;
            Player player = GamePlayerOwner.MyPlayer;
            if (world?.MainPlayer == null || player == null || player.HealthController?.IsAlive != true || player.ProfileId != world.MainPlayer.ProfileId) return;
            UnityEngine.Object original = pluginComponent;
            if (original == null) { TraceManualRegroup("PIT's plugin component not found; no fallback"); return; }
            lastManualRegroupFallbackFrame = frame;
            try
            {
                V2Log.Info("[PIT F4] dispatching PIT's " + ManualRegroupMethod + " on a verified F4 release (PIT did not enter this frame; exactShortcut=" + exact + "; gameplayChord=" + loose + ").");
                teleportMethod.Invoke(original, null);
            }
            catch (TargetInvocationException ex) { V2Log.Error("[PIT F4] PIT's command threw: " + (ex.InnerException ?? ex)); }
            catch (Exception ex) { V2Log.Error("[PIT F4] fallback dispatch failed: " + ex); }
        }

        private static bool GameplayChord(KeyboardShortcut shortcut)
        {
            if (shortcut.MainKey != KeyCode.F4) return false;
            KeyCode[] required = shortcut.Modifiers.ToArray();
            foreach (KeyCode key in required) if (!Input.GetKey(key)) return false;
            KeyCode[] ctrlAlt = { KeyCode.LeftControl, KeyCode.RightControl, KeyCode.LeftAlt, KeyCode.RightAlt };
            foreach (KeyCode key in ctrlAlt) if (Input.GetKey(key) && !required.Contains(key)) return false;
            return true;
        }

        private static void TraceManualRegroup(string reason)
        {
            if (Time.unscaledTime < nextManualRegroupDiagnostic) return;
            nextManualRegroupDiagnostic = Time.unscaledTime + 3f;
            V2Log.Warning("[PIT F4] " + reason);
        }

        // ---- PIT's follow way ---------------------------------------------------------------------------------------------
        /// <summary>
        /// The current call comes from PIT's follow action (a stack walk, so callers check it last): a frame whose type's name
        /// starts with PIT's follow action and whose assembly is PIT's own. Other PIT writers (combat, medical, commands) are not.
        /// </summary>
        internal static bool IsPitFollowCall(int skipFrames = 2)
        {
            var frames = new StackTrace(skipFrames, false).GetFrames();
            if (frames == null) return false;
            for (int i = 0; i < frames.Length && i < PitContractPolicy.FollowCallFrames; i++)
            {
                Type declaringType = frames[i].GetMethod()?.DeclaringType;
                if (declaringType == null) continue;
                if (!PitContractPolicy.IsFollowActionType(declaringType.FullName)) continue;
                if (IsPitAssembly(declaringType.Assembly)) return true;
            }
            return false;
        }

        private static bool IsPitAssembly(Assembly a)
        {
            if (a == null) return false;
            if (pit != null) return a == pit;
            try { return a.GetType(RegistryType, false) != null; } catch { return false; }
        }

        private static void WarnOnce(string message)
        {
            if (warned) return;
            warned = true;
            V2Log.Warning(message);
        }
    }

    /// <summary>RC184 (item 13 C): Core v2's PIT contract rules (pure, offline-tested). No version is read here.</summary>
    internal static class PitContractPolicy
    {
        internal const string EmbeddedStatus = "embeddedRuntime";
        internal const float ManualRegroupGraceSeconds = 2f;
        internal const int FollowCallFrames = 24;

        internal static bool IsPitGuid(string guid) => string.Equals(guid, PitContract.PluginGuid, StringComparison.Ordinal);

        /// <summary>The contract's state: null before PIT is found; the embedded build; a missing member; no command reader; active.</summary>
        internal static string StatusOf(bool found, bool embedded, string missing, bool commandReader)
        {
            if (!found) return null;
            if (embedded) return EmbeddedStatus;
            if (!string.IsNullOrEmpty(missing)) return "contractMissing:" + missing;
            return commandReader ? "active" : "contractMissing:commandReader";
        }

        /// <summary>A present PIT command - or a read that failed - holds the follower like Hold (never a guessed command number).</summary>
        internal static int CommandClaim(bool readSucceeded, bool present) => !readSucceeded || present ? (int)PitCommand.HoldPosition : 0;

        internal static bool IsFollowActionType(string fullName)
            => !string.IsNullOrEmpty(fullName) && fullName.StartsWith(PitContract.FollowActionPrefix, StringComparison.Ordinal);

        /// <summary>Core v2 may claim a PIT follower: PIT runs no traversal of its own, or its embedded one was handed off.</summary>
        internal static bool MayClaim(bool embedsOwnTraversal, bool handoffAttached) => !embedsOwnTraversal || handoffAttached;
    }
}
