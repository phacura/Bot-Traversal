#nullable disable
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using UnityEngine;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC159 per-raid header and adapter inventory. Read-only reflection over loaded plugins;
    /// never changes another mod's configuration or state.
    /// </summary>
    internal static class DiagnosticsSession
    {
        internal const string ReleaseMarker = "V2-RC261-SPT416";
        internal const string DetailedVersion = "2.1.0+RC261.SPT416";
        internal const int TelemetrySchema = 2;

        private static string dllSha256 = "pending";
        private static Type fikaBackendUtils;
        private static bool fikaResolved;

        internal static void BeginHashDllInBackground()
        {
            try
            {
                string path = typeof(DiagnosticsSession).Assembly.Location;
                var thread = new Thread(() =>
                {
                    try
                    {
                        using (var sha = SHA256.Create())
                        using (var stream = File.OpenRead(path))
                        {
                            byte[] hash = sha.ComputeHash(stream);
                            dllSha256 = BitConverter.ToString(hash).Replace("-", string.Empty);
                        }
                    }
                    catch (Exception ex)
                    {
                        dllSha256 = "unavailable:" + ex.GetType().Name;
                    }
                })
                { IsBackground = true, Name = "BotTraversal DLL hash" };
                thread.Start();
            }
            catch
            {
                dllSha256 = "unavailable";
            }
        }

        /// <summary>RC174b: the diagnostics file is closing (the raid end, F12 off): Core v2 writes its last summary into it.</summary>
        internal static void OnDiagnosticsStopping(string reason)
        {
            try { global::BotTraversal.CoreV2.Agent.AgentHost.FinalSummary(); } catch { }
            try { global::BotTraversal.CoreV2.Host.CoreV2Host.DemoSummary("diagnosticsStopping:" + reason); } catch { }   // RC184
        }

        internal static void OnDiagnosticsStarted()
        {
            try
            {
                var plugins = new List<object>();
                foreach (var kv in Chainloader.PluginInfos)
                {
                    var meta = kv.Value?.Metadata;
                    if (meta == null) continue;
                    plugins.Add(new { guid = meta.GUID, name = meta.Name, version = meta.Version?.ToString() });
                }

                V2Log.Event("session.header", null, new
                {
                    telemetrySchema = TelemetrySchema,
                    botTraversal = new
                    {
                        version = "2.1.0",
                        marker = ReleaseMarker,
                        detailedVersion = DetailedVersion,
                        dllSha256,
                        dllPath = typeof(DiagnosticsSession).Assembly.Location
                    },
                    options = new
                    {
                        traversal = BotTraversalPlugin.TraversalEnabled?.Value,
                        passThrough = BotTraversalPlugin.PassThroughEnabled?.Value,
                        debugLog = BotTraversalPlugin.DebugLogEnabled?.Value,
                        debugLogDetail = DiagnosticLevels.Current.ToString(),
                        debugOverlay = BotTraversalPlugin.DebugOverlayEnabled?.Value,
                        movingFollowDistance = BotTraversalPlugin.MovingFollowDistance?.Value,
                        pitLinkShortcuts = BotTraversalPlugin.PitLinkShortcuts?.Value,   // RC246
                        walkLinkNavMesh = BotTraversalPlugin.WalkLinkNavMesh?.Value,   // RC260
                        collisionYield = BotTraversalPlugin.CollisionYield?.Value.ToString(),
                        collisionYieldDistance = BotTraversalPlugin.CollisionYieldDistance?.Value,
                        privateNavMeshLinks = BotTraversalPlugin.PrivateNavMeshLinks?.Value,
                        pitFollowersCore = global::BotTraversal.CoreV2.Host.FollowerOwnership.Setting.ToString(),   // RC172b2; RC191: always All (F12 "11" removed)
                        pitFollowersCoreIs = global::BotTraversal.CoreV2.Host.PitFollowerCoreDefaults.Only,   // RC176; RC191: "only" - the legacy core no longer runs
                        blackBoxHz = 20,
                        stallWindowSeconds = new[] { -4, 2 }
                    },
                    game = new { unity = Application.unityVersion, version = Application.version },
                    map = RaidLog.LocationId,   // RC191 (item 13 D): Core v2's own raid log
                    raidGeneration = RaidLog.RaidGeneration,
                    pit = new
                    {
                        installed = IsInstalled("xyz.pit.fireteam"),
                        version = VersionOf("xyz.pit.fireteam"),
                        followDistance = ReadConfigValue("xyz.pit.fireteam", "02 FollowDistance"),
                        followDistanceNote = "PIT FollowAction treats distance < followDistance (same level) as in range and settles/stops"
                    },
                    fika = new { installed = IsInstalled("com.fika.core"), isServer = ReadFikaIsServer(), isHeadless = ReadFikaFlag("IsHeadless"),   // RC215
                                 role = global::BotTraversal.CoreV2.Host.FikaRole.Current.ToString(), transport = global::BotTraversal.Api.LearningNetworkBridge.Transport },
                    abps = new
                    {
                        installed = IsInstalled("com.acidphantasm.botplacementsystem"),
                        version = VersionOf("com.acidphantasm.botplacementsystem")
                    },
                    spawnSuppression = global::BotTraversal.CoreV2.TestTools.SpawnSuppression.Summary(),   // RC205: F12 01b
                    spawnEntries = global::BotTraversal.CoreV2.TestTools.SpawnEntryGuard.Summary(),   // RC261: the game's spawn calls skipped by 01b
                    plugins
                });

                WriteAdapterStatus();
            }
            catch (Exception ex)
            {
                V2Log.Warning("[RC159 telemetry] session header failed: " + ex.Message);
            }
        }

        internal static void WriteAdapterStatus()
        {
            var adapters = new List<object>
            {
                new
                {
                    name = "PIT Fireteam (legacy follower bridge)",
                    installed = IsInstalled("xyz.pit.fireteam"),
                    version = VersionOf("xyz.pit.fireteam"),
                    // RC171b: the standalone PIT's bridge is the real state (RC171 read only the V475 handoff and wrote
                    // "notAttached" for every standalone build, also when its bridge was active)
                    // RC184 (item 13 C): Core v2's own PIT contract (PitContract), read by members, never by a version
                    status = global::BotTraversal.CoreV2.Host.PitContract.EmbeddedHandoffAttached ? "active (V475 handoff)" :
                        global::BotTraversal.CoreV2.Host.PitContract.FollowBridgeSupported ? "active" :
                        global::BotTraversal.CoreV2.Host.PitContract.Status ?? (IsInstalled("xyz.pit.fireteam") ? "notAttached" : "notInstalled"),
                    originalFollowBridge = global::BotTraversal.CoreV2.Host.PitContract.FollowBridgeSupported,
                    standaloneVersion = global::BotTraversal.CoreV2.Host.PitContract.Version,
                    contract = global::BotTraversal.CoreV2.Host.PitContract.Status,
                    manualRegroup = global::BotTraversal.CoreV2.Host.PitContract.ManualRegroupHooked ? "hooked" : "notHooked",
                    gait = PitFollowers.NativeGaitHysteresis ? "PIT's own hysteresis" : "BT hysteresis",
                    movingFollowDistance = global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.MovingFollowDistance,
                    movingFollow = global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.MovingFollowDistance > 0f ? "active (RC160, yields to traversal work ahead since RC161)" : "disabled"
                },
                // RC173: the general bots (07 = AllNonPit) - their own BotMover moves, SAIN / ORBIT paused while BT holds the body
                new
                {
                    name = "Native EFT BotMover", installed = true,
                    status = global::BotTraversal.CoreV2.Host.CoreSelector.Scope == global::BotTraversal.CoreV2.Host.CoreScope.AllNonPit ? "active (general bots' own GoToPoint)" : "available (07 = AllNonPit)",
                    generalBotsReady = global::BotTraversal.CoreV2.Routing.MoverAdapters.DriversReady
                },
                global::BotTraversal.CoreV2.Routing.MoverAdapters.Status("SAIN"),
                global::BotTraversal.CoreV2.Routing.MoverAdapters.Status("ORBIT"),
                ViaBotMover("QuestingBots", "com.DanW.QuestingBots"),
                ViaBotMover("LootingBots", "me.skwizzy.lootingbots")
            };
            V2Log.Event("adapter.status", null, new { adapters });
        }

        /// <summary>RC173: a brain that walks its bot through BotMover is covered by the native path; its offline stub QA is RC173b.</summary>
        private static object ViaBotMover(string name, string guid) => new
        {
            name, installed = IsInstalled(guid), version = VersionOf(guid),
            status = IsInstalled(guid) ? "viaNativeBotMover" : "notInstalled", offlineStubs = "RC173b"
        };

        private static object Planned(string name, string guid, string phase)
        {
            return new
            {
                name,
                installed = guid == null ? true : IsInstalled(guid),
                version = guid == null ? null : VersionOf(guid),
                status = "notImplemented",
                plannedIn = phase
            };
        }

        private static bool TryGetPlugin(string guid, out PluginInfo info)
        {
            info = null;
            if (string.IsNullOrEmpty(guid)) return false;
            foreach (var kv in Chainloader.PluginInfos)
            {
                if (string.Equals(kv.Key, guid, StringComparison.OrdinalIgnoreCase))
                {
                    info = kv.Value;
                    return info != null;
                }
            }
            return false;
        }

        private static bool IsInstalled(string guid) => TryGetPlugin(guid, out _);

        private static string VersionOf(string guid) =>
            TryGetPlugin(guid, out PluginInfo info) ? info.Metadata?.Version?.ToString() : null;

        private static object ReadConfigValue(string guid, string key)
        {
            try
            {
                if (!TryGetPlugin(guid, out PluginInfo info) || !(info.Instance is BaseUnityPlugin plugin)) return null;
                foreach (ConfigDefinition definition in plugin.Config.Keys)
                {
                    if (string.Equals(definition.Key, key, StringComparison.Ordinal))
                        return plugin.Config[definition].BoxedValue;
                }
            }
            catch
            {
            }
            return null;
        }

        /// <summary>RC167: Fika's IsServer (null when Fika is not installed or not resolvable).</summary>
        internal static object FikaIsServer() => ReadFikaIsServer();

        /// <summary>RC215: Fika's IsHeadless - this game is a headless host (null when Fika is not installed or not resolvable).</summary>
        internal static object FikaIsHeadless() => ReadFikaFlag("IsHeadless");

        private static object ReadFikaIsServer() => ReadFikaFlag("IsServer");

        /// <summary>RC215: a static flag of Fika's FikaBackendUtils, found by type and member name (no version).</summary>
        private static object ReadFikaFlag(string name)
        {
            try
            {
                if (!fikaResolved)
                {
                    fikaResolved = true;
                    foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (!assembly.GetName().Name.StartsWith("Fika", StringComparison.OrdinalIgnoreCase)) continue;
                        Type[] types;
                        try { types = assembly.GetTypes(); }
                        catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                        foreach (Type type in types)
                        {
                            if (type != null && type.Name == "FikaBackendUtils")
                            {
                                fikaBackendUtils = type;
                                break;
                            }
                        }
                        if (fikaBackendUtils != null) break;
                    }
                }
                if (fikaBackendUtils == null) return null;
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                PropertyInfo property = fikaBackendUtils.GetProperty(name, flags);
                if (property != null) return property.GetValue(null, null);
                FieldInfo field = fikaBackendUtils.GetField(name, flags);
                return field?.GetValue(null);
            }
            catch
            {
                return null;
            }
        }
    }
}
