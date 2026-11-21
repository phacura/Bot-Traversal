#nullable disable
using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.TestTools
{
    /// <summary>F12 "Test Tools" options (bound by the plugin).</summary>
    internal sealed class TestToolsOptions
    {
        internal ConfigEntry<bool> Enabled;
        internal ConfigEntry<string> Role;
        internal ConfigEntry<BotDifficulty> Difficulty;
        internal ConfigEntry<bool> OrbitTakeover;
        internal ConfigEntry<KeyboardShortcut> SpawnKey, TargetKey, ClearKey;
        internal ConfigEntry<TestTargetMode> TargetMode;
        internal ConfigEntry<TestApplyTo> ApplyTo;
        internal ConfigEntry<bool> InfectedFriendly;
        internal ConfigEntry<KeyboardShortcut> LinkKey;   // RC168
        internal ConfigEntry<ForcedFailureType> ForceFailureType;   // RC169
        internal ConfigEntry<KeyboardShortcut> ForceFailureKey;     // RC169
        internal ConfigEntry<KeyboardShortcut> SweepKey;            // RC169h
        internal ConfigEntry<int> SweepAttempts;                    // RC169h
        internal ConfigEntry<string> SweepEdges;                    // RC169h
        internal ConfigEntry<bool> CrouchWalk;                      // RC171h
        internal ConfigEntry<bool> ForceFailureRescueFirst;         // RC174a
        internal ConfigEntry<bool> Discovery;                       // RC175
    }

    /// <summary>
    /// RC167: F12 test tools. Spawn a friendly-neutral test bot of any WildSpawnType under the crosshair, send test
    /// bots to a target (native / QuestingBots simulation / LootingBots simulation / ORBIT), clear them.
    /// Host or single player only; nothing runs unless "01 Enable" is on. Every failure is reported on screen and
    /// as a test.spawn / test.target / test.result event; the tools never touch PIT followers.
    /// </summary>
    internal static class TestToolsHost
    {
        internal static TestToolsOptions Options;

        /// <summary>RC174a: F12 test tools "18" - a forced failure goes to the zero-shot rescue first.</summary>
        internal static bool RescueFirstOn => Options?.ForceFailureRescueFirst != null && Options.ForceFailureRescueFirst.Value;

        /// <summary>RC175: F12 test tools "19" - automatic discovery (experimental), with "01" on.</summary>
        internal static bool DiscoveryOn => Options?.Discovery != null && Options.Discovery.Value && Options.Enabled != null && Options.Enabled.Value;
        private static bool hostChecked, isHost;
        private static float nextHostCheck;
        private static bool clientNoticeShown;
        private static readonly List<BotOwner> Scratch = new List<BotOwner>();
        private static readonly List<BotOwner> Selected = new List<BotOwner>();
        private const long LastVanillaRole = 999;

        // ---------------- options ----------------

        /// <summary>Dropdown labels for every WildSpawnType (custom roles of BlackDiv, RUAF, UNTAR... included).</summary>
        internal static List<string> RoleLabels()
        {
            var labels = new List<string>();
            try
            {
                foreach (WildSpawnType value in Enum.GetValues(typeof(WildSpawnType)))
                {
                    string name = value.ToString();
                    if (int.TryParse(name, out _)) continue; // unnamed value
                    labels.Add(TestToolsPolicy.RoleDisplayName(name, (long)(int)value, LastVanillaRole));
                }
            }
            catch { }
            labels.Sort(StringComparer.OrdinalIgnoreCase);
            if (labels.Count == 0) labels.Add(TestToolsPolicy.RoleDisplayName("assault", 0, LastVanillaRole));
            return labels;
        }

        /// <summary>"Scav (assault)" -> assault.</summary>
        internal static bool TryParseRole(string label, out WildSpawnType role)
        {
            role = WildSpawnType.assault;
            if (string.IsNullOrEmpty(label)) return false;
            int open = label.LastIndexOf('('), close = label.LastIndexOf(')');
            if (open < 0 || close <= open) return Enum.TryParse(label, true, out role);
            string name = label.Substring(open + 1, close - open - 1);
            int comma = name.IndexOf(',');
            if (comma >= 0) name = name.Substring(0, comma);
            return Enum.TryParse(name.Trim(), true, out role);
        }

        internal static string DefaultRoleLabel() => TestToolsPolicy.RoleDisplayName("assault", (long)(int)WildSpawnType.assault, LastVanillaRole);

        // ---------------- gating ----------------

        /// <summary>Fika host, or no Fika at all (single player). Re-read every 5 s.</summary>
        private static bool IsHostOrSingle()
        {
            float now = Time.unscaledTime;
            if (hostChecked && now < nextHostCheck) return isHost;
            hostChecked = true;
            nextHostCheck = now + 5f;
            object fika = global::BotTraversal.CoreV2.Diagnostics.DiagnosticsSession.FikaIsServer();
            isHost = fika == null || (fika is bool b && b);
            return isHost;
        }

        // ---------------- per-frame ----------------

        internal static void Reset()
        {
            TestBotRoster.Clear();
            TestBotSpawner.Reset();
            TestBotTargets.Reset();
            TestBotHostility.ResetRaid();
            TestLinkSweep.Reset();     // RC169h
            TestFailureInjector.Reset();
            TestBodySpacing.Reset();   // RC169b
            clientNoticeShown = false;
        }

        internal static void Tick(GameWorld world, ref long hostAt)
        {
            if (Options == null) return;
            bool enabled = Options.Enabled.Value;
            TestBotHostility.InfectedFriendly = Options.InfectedFriendly.Value;
            if (!enabled)
            {
                if (TestBotRoster.Any || TestBotSpawner.Busy) Reset();
                return;
            }
            if (!IsHostOrSingle())
            {
                if (!clientNoticeShown)
                {
                    clientNoticeShown = true;
                    Notify("Bot Traversal test tools work only for the Fika host (or single player).", true);
                }
                return;
            }
            float now = Time.time;
            try
            {
                if (Options.SpawnKey.Value.IsDown()) OnSpawnKey(world);
                if (Options.TargetKey.Value.IsDown()) OnTargetKey(world);
                if (Options.ClearKey.Value.IsDown()) OnClearKey();
                if (Options.LinkKey != null && Options.LinkKey.Value.IsDown()) OnLinkKey(world);
                if (Options.ForceFailureKey != null && Options.ForceFailureKey.Value.IsDown()) OnForceFailureKey();
                if (Options.SweepKey != null && Options.SweepKey.Value.IsDown()) OnSweepKey();
                // RC174b: the test tools' own parts (raid 20261121-214917: one 74.2 ms frame was "testTools" - spawn, sweep or a key)
                global::BotTraversal.CoreV2.Diagnostics.PerfSampler.HostPart("testTools.keys", ref hostAt);
                TestLinkSweep.Tick(now);   // RC169h
                global::BotTraversal.CoreV2.Diagnostics.PerfSampler.HostPart("testTools.sweep", ref hostAt);
                TestBotSpawner.Tick(Time.unscaledTime);
                global::BotTraversal.CoreV2.Diagnostics.PerfSampler.HostPart("testTools.spawner", ref hostAt);
                TestBotTargets.Tick(now);
                global::BotTraversal.CoreV2.Diagnostics.PerfSampler.HostPart("testTools.targets", ref hostAt);
                TestBotHostility.Sweep(world, now);   // RC168b: PIT writes enemy records around AddEnemy
                global::BotTraversal.CoreV2.Diagnostics.PerfSampler.HostPart("testTools.hostility", ref hostAt);
                DiscoveryScanner.Tick(world?.MainPlayer, now);   // RC175: automatic discovery (experimental)
                global::BotTraversal.CoreV2.Diagnostics.PerfSampler.HostPart("testTools.discovery", ref hostAt);
            }
            catch (Exception e) { Core.Logger.Instance?.LogError("[BT][TestTools] tick: " + e); }
        }

        // ---------------- keys ----------------

        private static void OnSpawnKey(GameWorld world)
        {
            if (!TryParseRole(Options.Role.Value, out WildSpawnType role)) { Notify("Test bot: unknown role '" + Options.Role.Value + "'", true); return; }
            Vector3? point = TestBotSpawner.PickSpawnPoint(CurrentCamera(), out string error);
            if (point == null) { Notify("Test bot: no spawn point (" + error + "). Aim at the ground.", true); return; }
            string source = Options.OrbitTakeover.Value ? "orbit" : "native";
            string failed = TestBotSpawner.Request(role, Options.Difficulty.Value, point.Value, source);
            if (failed != null) { Notify("Test bot request failed: " + failed, true); return; }
            Notify("Requesting test bot: " + role + " ...", false);
        }

        private static void OnTargetKey(GameWorld world)
        {
            Camera camera = CurrentCamera();
            if (camera == null) return;
            if (Options.TargetMode.Value == TestTargetMode.FollowPlayer) { OnFollowKey(camera); return; }   // RC172a
            Ray ray = camera.ScreenPointToRay(AimScreenPoint());
            if (!Physics.Raycast(ray, out RaycastHit hit, 400f, LayersMaskController.HighPolyWithTerrainMask)) { Notify("Target: aim at the ground.", true); return; }
            TestBotTargets.Select(Options.ApplyTo.Value, camera, Selected);
            if (Selected.Count == 0) { Notify("Target: no test bot selected (" + Options.ApplyTo.Value + ").", true); return; }
            int sent = 0; string firstError = null;
            float now = Time.time;
            BotOwner firstSent = null;
            // RC169b: bots sent together get their own spots around the point (one point froze overlapping bodies).
            var taken = new List<Vector3>(Selected.Count);
            int place = 0;
            foreach (BotOwner bot in Selected)
            {
                Vector3 target = TestBodySpacing.SpreadTarget(hit.point, place++, Selected.Count, taken);
                string error = TestBotTargets.SetTarget(bot, target, Options.TargetMode.Value, now);
                if (error == null) { sent++; if (firstSent == null) firstSent = bot; } else if (firstError == null) firstError = error;
            }
            // RC168f: the target key also says which links the route uses (the num5 hint is no longer needed; RC169: Drop too).
            string route = sent > 0 && Options.TargetMode.Value != TestTargetMode.Orbit ? RouteText(firstSent) : null;
            Notify("Target (" + Options.TargetMode.Value + "): " + sent + "/" + Selected.Count + " sent" + (firstError != null ? " - " + firstError : "") +
                   (route != null ? "; " + route : ""), sent == 0);
        }

        /// <summary>RC172a: the selected test bots follow you along your trail (no target point).</summary>
        private static void OnFollowKey(Camera camera)
        {
            TestBotTargets.Select(Options.ApplyTo.Value, camera, Selected);
            if (Selected.Count == 0) { Notify("Follow: no test bot selected (" + Options.ApplyTo.Value + ").", true); return; }
            int sent = 0; string firstError = null;
            float now = Time.time;
            foreach (BotOwner bot in Selected)
            {
                string error = TestBotTargets.SetTarget(bot, bot.Position, TestTargetMode.FollowPlayer, now);
                if (error == null) sent++; else if (firstError == null) firstError = error;
            }
            string off = LinksOffReason();
            Notify("Follow the player: " + sent + "/" + Selected.Count + (firstError != null ? " - " + firstError : "") +
                   (off != null ? "; links off (" + off + ")" : ""), sent == 0 || off != null);
        }

        private static readonly List<int> RouteScratch = new List<int>();

        /// <summary>RC168f: "route: link #166 (WalkThrough) > #48 (DropDown)", "route: no link", or why links are off (RC169: Drop links too).</summary>
        internal static string RouteText(BotOwner bot)
        {
            string off = LinksOffReason();
            if (off != null) return "links off (" + off + ")";
            TestBotTargets.RouteLinks(bot, RouteScratch);
            if (RouteScratch.Count == 0) return "route: no link";
            var parts = new List<string>();
            foreach (int id in RouteScratch)
                parts.Add(global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.TryGetEdge(id, out var e) ? "#" + id + " (" + e.Kind + ")" : "#" + id);
            return "route: link " + string.Join(" > ", parts.ToArray());
        }

        /// <summary>Null while test bots may see the links, otherwise the reason.</summary>
        internal static string LinksOffReason()
        {
            if (global::BotTraversal.CoreV2.Host.CoreSelector.Scope == global::BotTraversal.CoreV2.Host.CoreScope.Off)
                return "F12 Bot Traversal '07 Core v2 Scope' is Off";
            if (global::BotTraversal.CoreV2.Agent.AgentHost.LinksLive) return null;
            return global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.Disabled
                ? "disabled: " + global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.DisabledReason
                : "Core v2 links need PIT followers in the raid";
        }

        /// <summary>RC169h: start or stop the per-link sweep with the test bot the 07 Apply To option picks.</summary>
        private static void OnSweepKey()
        {
            TestBotTargets.Select(Options.ApplyTo.Value, CurrentCamera(), Selected);
            TestLinkSweep.Toggle(Selected);
        }

        private static void OnClearKey()
        {
            TestBotRoster.Snapshot(Scratch);
            int removed = 0;
            BotsController controller = (Singleton<IBotGame>.Instance)?.BotsController;
            foreach (BotOwner bot in Scratch)
            {
                TestBotTargets.Cancel(bot.ProfileId, "cleared");
                if (Despawn(controller, bot)) removed++;
                TestBotRoster.Remove(bot.ProfileId);
            }
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.clear", null, new { removed, listed = Scratch.Count });
            Notify("Test bots removed: " + removed, false);
        }

        private static readonly List<KeyValuePair<float, global::BotTraversal.CoreV2.Knowledge.TraversalEdge>> NearLinks =
            new List<KeyValuePair<float, global::BotTraversal.CoreV2.Knowledge.TraversalEdge>>();

        /// <summary>
        /// RC168: where are the links a test bot can use? The nearest ones, relative to your view. RC170g: every class
        /// (it listed Walk and Drop only, as in RC169: raid 20261115-135430, at the gate the Vault #124 was never listed,
        /// so its number could not be read there), the four nearest; a class without an executor is marked as not swept
        /// (RC171: none left, Jump has one).
        /// </summary>
        private static void OnLinkKey(GameWorld world)
        {
            Player me = world?.MainPlayer;
            if (me == null) return;
            string off = LinksOffReason();
            if (off != null) { Notify("Links: not available (" + off + ").", true); return; }
            // RC169e: measured from the camera (free camera included; raid 20261113-134318: the body stood 27 m from the slope
            // while the user looked at the slope through the free camera, so no unusable link was listed)
            Camera cam = CurrentCamera();
            Vector3 here = cam != null ? cam.transform.position : me.Position;
            string from = cam != null ? "camera" : "body";
            global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.Nearest(here, HintClassMask, HintLinks, NearLinks);
            if (NearLinks.Count == 0) Notify("Links: none published on this map.", true);
            Vector3 fwd = cam != null ? cam.transform.forward : me.LookDirection;
            fwd.y = 0f;
            var listed = new List<object>();
            foreach (var kv in NearLinks)
            {
                var e = kv.Value;
                Vector3 start = global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.U(e.StagingIn);
                Vector3 end = global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.U(e.SettleOut);
                string where = Relative(fwd, start - here);
                string heads = Relative(fwd, end - start);
                bool sweepable = LinkSweepPolicy.Executable((int)e.Class);
                Notify("Link #" + e.Id + " (" + e.Kind + "): " + Math.Round(kv.Key, 0) + " m " + where +
                       ", height " + Math.Round(start.y - here.y, 1) + " m; runs " + heads + " for " +
                       Math.Round(Vector3.Distance(start, end), 1) + " m" + (sweepable ? "" : " (not swept)"), false);
                listed.Add(new { id = e.Id, kind = e.Kind.ToString(), distance = Math.Round(kv.Key, 1), where, heads, sweepable,
                    start = new { x = Math.Round(start.x, 1), y = Math.Round(start.y, 1), z = Math.Round(start.z, 1) },
                    end = new { x = Math.Round(end.x, 1), y = Math.Round(end.y, 1), z = Math.Round(end.z, 1) } });
            }
            // RC169d: learned links near you that bots cannot use, and why (raid 20261113-124940: nearer slope and
            // rugged passages were not used and the log could not say why)
            var unused = new List<object>();
            var near = new List<KeyValuePair<float, global::BotTraversal.CoreV2.Knowledge.TraversalEdge>>();
            foreach (var e in global::BotTraversal.CoreV2.Host.CoreV2Host.ImportedEdges)
            {
                if (global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.TryGetEdge(e.Id, out _)) continue;
                Vector3 entry = global::BotTraversal.CoreV2.Topology.PrivateLinkPublisher.U(e.Entry);
                float d = Vector3.Distance(entry, here);
                if (d <= UnusedHintMetres) near.Add(new KeyValuePair<float, global::BotTraversal.CoreV2.Knowledge.TraversalEdge>(d, e));
            }
            near.Sort((a, b) => a.Key.CompareTo(b.Key));
            for (int i = 0; i < near.Count && i < 4; i++)
            {
                var e = near[i].Value;
                // RC170f: a record the learning hygiene filtered out (quarantine, duplicate of a better link) is meant
                // to be unused: said as such, not as a warning (raid 20261115-135430: "#146 endpointInvalid" in red 24 times)
                bool filtered = e.Quarantine != null || e.DuplicateOf >= 0;
                Notify((filtered ? "Filtered from learning data: #" : "Not usable: #") + e.Id + " (" + e.Kind + (e.Chain != null ? " " + e.Chain : "") + ") " + Math.Round(near[i].Key, 0) + " m: " + e.Reason +
                       (e.ReasonDetail != null ? " [" + e.ReasonDetail + "]" : "") + (e.RawEndpoints ? " (raw end)" : ""), !filtered);
                unused.Add(new { id = e.Id, kind = e.Kind.ToString(), distance = Math.Round(near[i].Key, 1), reason = e.Reason,
                    detail = e.ReasonDetail, native = e.NativeSuccesses, raw = e.RawEndpoints, chain = e.Chain, filtered });
            }
            if (near.Count == 0) Notify("Not usable: none within " + UnusedHintMetres + " m of the " + from + ".", false);
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.linkHint", null, new
            {
                from, at = new { x = Math.Round(here.x, 1), y = Math.Round(here.y, 1), z = Math.Round(here.z, 1) }, links = listed, unused
            });
        }

        private const float UnusedHintMetres = 15f;
        internal const int HintLinks = 4;            // RC170g: was 3
        internal const int HintClassMask = 0x1F;     // RC170g: Walk, Drop, VaultClimb, Jump (was Walk | Drop); RC171h: + the crouch Walk links

        /// <summary>
        /// RC169: arm one forced failure for the next Core v2 test-bot attempt (F12 "12" type; Cycle walks through all
        /// of them). The arbiter handles it like a real failure: v2.arbiter.decision for every step, v2.arbiter.result
        /// with the seconds to a definite result.
        /// </summary>
        private static void OnForceFailureKey()
        {
            ForcedFailureType type = Options.ForceFailureType != null ? Options.ForceFailureType.Value : ForcedFailureType.Cycle;
            var cause = TestFailureInjector.Arm(type);
            bool noAttempt = global::BotTraversal.CoreV2.Arbitration.FailureLadder.ClassOf(cause) == global::BotTraversal.CoreV2.Arbitration.FailureClass.NoAttempt;
            Core.FollowerTraversalTestRuntime.WriteDiagnosticsV2Event("test.forceFailure", null,
                new { type = type.ToString(), cause = cause.ToString(), noAttempt, pending = TestFailureInjector.Pending, armed = TestFailureInjector.ArmedTotal });
            Notify("Forced failure armed: " + cause + " (" + (noAttempt ? "at the next takeover" : "during the next crossing") + "; " +
                   TestFailureInjector.Pending + " pending)", false);
        }

        /// <summary>"ahead", "right", "behind-left"... of a direction relative to the view.</summary>
        internal static string Relative(Vector3 forward, Vector3 to)
        {
            to.y = 0f;
            if (to.sqrMagnitude < 0.25f || forward.sqrMagnitude < 1e-4f) return "here";
            float angle = Vector3.SignedAngle(forward, to, Vector3.up);
            return TestToolsPolicy.Bearing(angle);
        }

        /// <summary>The same sequence ABPS uses to despawn a bot.</summary>
        private static bool Despawn(BotsController controller, BotOwner bot)
        {
            try
            {
                var gameWorld = Singleton<GameWorld>.Instance;
                var effects = Singleton<Systems.Effects.Effects>.Instance?.EffectsCommutator;
                Player player = bot.GetPlayer;
                if (gameWorld == null || player == null) return false;
                effects?.StopBleedingForPlayer(player);
                gameWorld.UnregisterPlayer(bot);
                gameWorld.UnregisterPlayer(player);
                bot.Deactivate();
                bot.Dispose();
                controller?.BotDied(bot);
                controller?.DestroyInfo(player);
                UnityEngine.Object.DestroyImmediate(bot.gameObject);
                UnityEngine.Object.Destroy(bot);
                return true;
            }
            catch (Exception e)
            {
                Core.Logger.Instance?.LogWarning("[BT][TestTools] despawn failed: " + e.Message);
                return false;
            }
        }

        // ---------------- helpers ----------------

        internal static Camera CurrentCamera()
        {
            Camera main = Camera.main;
            if (main != null && main.enabled) return main;
            foreach (Camera c in Camera.allCameras)
                if (c != null && c.enabled && c.name.IndexOf("FPS", StringComparison.OrdinalIgnoreCase) >= 0) return c;
            return main;
        }

        /// <summary>Screen centre while the cursor is locked (in raid), the mouse position otherwise.</summary>
        internal static Vector3 AimScreenPoint()
            => Cursor.lockState == CursorLockMode.Locked ? new Vector3(Screen.width * 0.5f, Screen.height * 0.5f, 0f) : (Vector3)Input.mousePosition;

        internal static void Notify(string message, bool warning)
        {
            try
            {
                Core.Logger.Instance?.LogInfo("[BT][TestTools] " + message);
                if (warning) EFT.Communications.NotificationManager.DisplayWarningNotification("[BT] " + message);
                else EFT.Communications.NotificationManager.DisplayMessageNotification("[BT] " + message);
            }
            catch { /* the log line above is enough when the notification UI is not available */ }
        }
    }
}
