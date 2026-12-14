using BepInEx;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal
{
    [BepInPlugin("bottraversal.standalone", "Bot Traversal", "2.1.1")]
    [BepInDependency("xyz.pit.fireteam", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class BotTraversalPlugin : BaseUnityPlugin
    {
        internal static ConfigEntry<bool> TraversalEnabled;
        internal static ConfigEntry<bool> PassThroughEnabled;
        internal static ConfigEntry<bool> DebugLogEnabled;
        internal static ConfigEntry<DiagnosticDetail> DebugLogDetail;
        internal static ConfigEntry<bool> DebugOverlayEnabled;
        internal static ConfigEntry<float> MovingFollowDistance;
        internal static ConfigEntry<bool> PitLinkShortcuts;   // RC246
        internal static ConfigEntry<bool> WalkLinkNavMesh;   // RC260
        internal static ConfigEntry<global::BotTraversal.CoreV2.Crowd.YieldMode> CollisionYield;
        internal static ConfigEntry<float> CollisionYieldDistance;
        internal static ConfigEntry<bool> PrivateNavMeshLinks;
        internal static ConfigEntry<global::BotTraversal.CoreV2.Host.CoreScope> CoreV2Scope;
        internal static ConfigEntry<bool> GeneralCombatLinks;   // RC173
        internal static ConfigEntry<float> GeneralRange;        // RC173e
        internal static ConfigEntry<int> GeneralMaxBots;        // RC173e
        internal static ConfigEntry<bool> DebugNavMeshChanged;   // RC174: NavMeshWatch treats the NavMesh as changed (testing)
        internal static readonly global::BotTraversal.CoreV2.TestTools.TestToolsOptions TestTools = new global::BotTraversal.CoreV2.TestTools.TestToolsOptions();
        internal static bool LegacyPITCompatibilityEnabled => true;
        internal static string DataRoot;
        private GenericSoftCollision collisions;
        private string map;
        private bool active;
        private float nextScan;
        private List<BotOwner> followers = new List<BotOwner>();
        private static ConfigDescription F12(string description, string label, int order, bool advanced = false) =>
            new ConfigDescription(description, null, Shown(label, order, advanced));
        /// <summary>RC205: the F12 display of a setting; advanced = only with ConfigurationManager's "Advanced settings" ticked.</summary>
        private static ConfigurationManagerAttributes Shown(string label, int order, bool advanced = false) =>
            new ConfigurationManagerAttributes { DispName = label, Order = order, IsAdvanced = advanced };
        /// <summary>
        /// RC173e1: RC173e's F12 key "07c ... 0 = ..." held '=', which BepInEx refuses in a config key (ConfigDefinition:
        /// = \n \t \\ " ' [ ]). Config.Bind threw in Awake and BepInEx logged nothing: the rest of the start-up (07d - 11,
        /// the test tools section, every Harmony patch, the data folders, the diagnostics) never ran - the mod was dead, the F12
        /// test tools were gone and no log was written. A start-up failure is logged now, and QA checks every key.
        /// </summary>
        private void Awake()
        {
            global::BotTraversal.CoreV2.Diagnostics.V2Log.Instance = Logger;   // RC177: Core v2's own output, the same source
            try { Startup(); }
            catch (Exception e) { Logger.LogError("[BT] Bot Traversal start-up failed - the mod is not running: " + e); }
        }

        private void Startup()
        {
            Logger.LogInfo("Bot Traversal 2.1.1 loaded: V2-RC270-SPT416");
            // RC205: F12 for players - plain descriptions; developer options only with "Advanced settings" ticked
            TraversalEnabled = Config.Bind("Bot Traversal", "01 Traversal功能", true,
                F12("Main switch. Bots vault, climb, jump, drop down and squeeze through the places Bot Traversal has learned - from the way you move and from bots that crossed them. Off: bots move as in the unmodded game.", "01 Enable Bot Traversal", -1));
            PassThroughEnabled = Config.Bind("Bot Traversal", "02 友軍互相穿透", false,
                F12("On: your followers walk through you and through each other, so nobody blocks a doorway or a narrow path. Off (default): they take turns at shared spots, and idle followers step aside when bumped (09 / 10).", "02 Friendly Pass-Through", -2));
            DebugLogEnabled = Config.Bind("Bot Traversal", "03 Debug Log寫入", false,
                F12("Writes a detailed log of every traversal for bug reports (BepInEx/plugins/BotTraversal/Data/Logs). Leave off for normal play: the files get large.", "03 Debug Logging", -3));
            DebugLogDetail = Config.Bind("Bot Traversal", "04 Debug Log詳細度", DiagnosticDetail.Decision,
                F12("How much 03 writes. Summary: results only. Decision (default): every decision. Trace: everything plus a 20 Hz movement trace (very large files).", "04 Debug Log Detail", -4, true));
            DebugOverlayEnabled = Config.Bind("Bot Traversal", "05 除錯疊加層", false,
                F12("Draws a label above each follower: who moves it, its traversal stage, speed, distance to you and where it is heading.", "05 Debug Overlay", -5, true));
            MovingFollowDistance = Config.Bind("Bot Traversal", "06 移動中跟隨距離", 5f,
                new ConfigDescription("With PIT Fireteam: while you keep moving, followers keep closing in until they are this close (metres) instead of stopping at PIT's follow radius, and they do not pause after a traversal. 0 = PIT's own behaviour.",
                    new AcceptableValueRange<float>(0f, 12f), Shown("06 Moving Follow Distance", -6)));
            PitLinkShortcuts = Config.Bind("Bot Traversal", "06b 隊友 Link 捷徑", true,
                F12("With PIT Fireteam: a follower that fell behind takes a learned place (vault, climb, jump, drop, squeeze) when it is clearly shorter than walking round to you - only places already proven, never in a fight, and never instead of a place you just crossed (those are always followed). Off: followers take learned places only where you crossed them or where no walk reaches you.", "06b Follower Link Shortcuts", -6));
            CollisionYield = Config.Bind("Bot Traversal", "09 碰撞讓位", global::BotTraversal.CoreV2.Crowd.YieldMode.PlayerAndFollowers,
                F12("Only when 02 is off (the default). An idle follower that you (PlayerOnly) or you and other followers (PlayerAndFollowers) bump into, or are about to walk into, steps aside. Followers that are crossing, waiting their turn, recovering, fighting or under a command other than Hold never step aside.", "09 Collision Yield", -9));
            PrivateNavMeshLinks = Config.Bind("Bot Traversal", "08 私有 NavMesh Link", true,
                F12("Developer option. The learned places are published as private navigation links that only Bot Traversal's own movement uses (other bots never path over them unless 07 lets them). Turning this off removes every link at once, for troubleshooting.", "08 Private NavMesh Links", -8, true));
            WalkLinkNavMesh = Config.Bind("Bot Traversal", "08b 走過去連結併入 NavMesh", true,
                F12("Developer option. A proven walk-through place (for example a staircase whose flights the map's navigation does not join) is built into the navigation itself at raid start, so every bot walks it like normal ground, nobody is pulled back off it and followers do not queue to cross it one at a time. A place that fails its own check stays a learned place as before. Takes effect at the next raid.", "08b Walk Links As NavMesh", -8, true));
            CoreV2Scope = Config.Bind("Bot Traversal", "07 Core v2 範圍", global::BotTraversal.CoreV2.Host.CoreScope.AllNonPit,
                F12("Which bots besides your PIT followers (who always do) use the learned places - every published Walk, Drop and Vault/Climb route. Off: none. TestBotsOnly: only the F12 test bots. AllNonPit (default): every other bot within 07c, at most 07d at once, on its own moves; it is never teleported (a bot that gets stuck is released and that place is avoided for the raid) and not in a fight unless 07b is on. If SAIN or ORBIT is installed and its pause hook is not found, no other bot uses them.", "07 Bots Using Learned Routes", -7));
            GeneralCombatLinks = Config.Bind("Bot Traversal", "07b 一般 Bot 戰鬥中使用 link", true,
                F12("With 07 = AllNonPit: bots in a fight may use the learned places too (on, the default). Off: a bot with an enemy moves on the normal navigation mesh.", "07b Other Bots In Combat", -7));
            GeneralRange = Config.Bind("Bot Traversal", "07c 一般 Bot 範圍（公尺，0 為整張地圖）", global::BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultRangeMetres,
                new ConfigDescription("With 07 = AllNonPit: only bots within this distance of you (metres) use the learned places. 0 (default) = the whole map.",
                    new AcceptableValueRange<float>(0f, global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MaxRangeSettingMetres), Shown("07c Other Bots Range", -7)));
            GeneralMaxBots = Config.Bind("Bot Traversal", "07d 一般 Bot 同時上限", global::BotTraversal.CoreV2.Host.GeneralBotPolicy.DefaultMaxBots,
                new ConfigDescription("With 07 = AllNonPit: at most this many bots use the learned places at once, the nearest first (8 - 64, default 40). Lower it if the game slows down.",
                    new AcceptableValueRange<int>(global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MinMaxBots, global::BotTraversal.CoreV2.Host.GeneralBotPolicy.MaxMaxBots), Shown("07d Other Bots Limit", -7)));
            CollisionYieldDistance = Config.Bind("Bot Traversal", "10 讓位距離", 1.0f,
                new ConfigDescription("How far an idle follower steps aside (metres). Under a Hold command at most 0.5 m.",
                    new AcceptableValueRange<float>(0.8f, 1.5f), Shown("10 Collision Yield Distance", -10)));
            DebugNavMeshChanged = Config.Bind("Bot Traversal", "12 除錯：視為 NavMesh 已改變", false,
                F12("Developer test (default off): at the next raid start every learned place is checked again as if the map's navigation mesh had changed - places that moved a little are realigned, places that moved more are set aside for the raid.", "12 Debug: NavMesh Changed", -12, true));
            BindTestTools();
            Config.Remove(new ConfigDefinition("Bot Traversal", "04 Legacy PIT Compatibility"));
            // RC191 (retirement plan section 4): the legacy core no longer runs - F12 "11 PIT Followers Core" (every PIT follower
            // is Core v2's) and "13 Demonstration Capture" (Core v2's own recorder) are gone with it
            Config.Remove(new ConfigDefinition("Bot Traversal", "11 PIT 隊友核心"));
            Config.Remove(new ConfigDefinition("Bot Traversal", "13 示範擷取"));
            DataRoot=Path.Combine(BepInEx.Paths.PluginPath,"BotTraversal","Data");
            Directory.CreateDirectory(Path.Combine(DataRoot,"Learning"));
            Directory.CreateDirectory(Path.Combine(DataRoot,"Logs"));
            collisions=gameObject.AddComponent<GenericSoftCollision>();
            gameObject.AddComponent<DebugOverlay>();
            DiagnosticsSession.BeginHashDllInBackground();
            // Patches belong to this assembly; PIT must not also apply them.
            try
            {
                // RC179 (retirement items 4 and 5): Core v2 owns the five anti-pull-back BotMover patches and the writer door.
                // RC191 (section 4): the legacy core no longer runs - nothing registers into them (Core v2 writes directly), the
                // legacy writer authority, its learner's doors and its intake gate are not installed; the crowd rules on PIT's
                // own writes (RC173w rule 3) and the PIT Follow hook of the moving-leader chase (RC160) are Core v2's own now
                global::BotTraversal.CoreV2.Agent.MoverPullBackGuard.Install(new HarmonyLib.Harmony("bottraversal.pullback"), null);
                global::BotTraversal.CoreV2.Crowd.CrowdWriteGuard.Install(new HarmonyLib.Harmony("bottraversal.crowdwrites"));
                global::BotTraversal.CoreV2.Follow.PitFollowHook.Install(new HarmonyLib.Harmony("bottraversal.pitfollow"));
                FollowerFriendlyAvoidancePatch.Apply(new HarmonyLib.Harmony("bottraversal.friendlyAvoidance"));
                // RC164: observation-only CalculatePath prefix (counts calls; rewrites nothing outside the probe).
                global::BotTraversal.CoreV2.Topology.NavQueryObserver.Install(new HarmonyLib.Harmony("bottraversal.navquery"));
                // RC166: leak check on every BotMover path (no bot may receive a path over a BT link).
                global::BotTraversal.CoreV2.Host.CoreV2Host.InstallLeakPatch(new HarmonyLib.Harmony("bottraversal.linkleak"));
                // RC167: friendly-neutral test bots (BotsGroup enemy checks) and the despawn guard.
                global::BotTraversal.CoreV2.TestTools.TestBotHostility.Install(new HarmonyLib.Harmony("bottraversal.testbots"));
                // RC261: F12 01b also skips the game's own spawn calls (the server's empty answer stopped the raid load at 80 %)
                global::BotTraversal.CoreV2.TestTools.SpawnEntryGuard.Install(new HarmonyLib.Harmony("bottraversal.spawnentries"));
                // RC171h: the pose guard (refuses other pose writers only while a Core v2 agent holds a crouch)
                global::BotTraversal.CoreV2.Agent.PoseGuard.Install(new HarmonyLib.Harmony("bottraversal.poseguard"));
                global::BotTraversal.CoreV2.Agent.LookGuard.Install(new HarmonyLib.Harmony("bottraversal.lookguard"));   // RC173c
                global::BotTraversal.CoreV2.Agent.TeleportGuard.Install(new HarmonyLib.Harmony("bottraversal.teleportguard"));   // RC173h
                global::BotTraversal.CoreV2.Host.ClipSpots.Install(new HarmonyLib.Harmony("bottraversal.cliplift"));   // RC270: bodies lifted onto a threshold the NavMesh runs through
                global::BotTraversal.CoreV2.Follow.PatrolStopGuard.Install(new HarmonyLib.Harmony("bottraversal.patrolstop"));   // RC173d
                global::BotTraversal.CoreV2.Agent.SprintGuard.Install(new HarmonyLib.Harmony("bottraversal.sprintguard"));   // RC173r
                global::BotTraversal.Api.MoverWriteGuard.Install(new HarmonyLib.Harmony("bottraversal.moveguard"));   // RC173u: a suspended API mover's own Player.Move writes
                global::BotTraversal.CoreV2.Agent.HeldBodyGuard.Install(new HarmonyLib.Harmony("bottraversal.heldbody"));   // RC217: other mods' writes to a held body
                // RC173w stopped the RC173v warm-up: the first Climb still took 77 ms. RC173z found that was the scene scan for doors
                // (DoorLinkIndex, now at the raid start), not the JIT. RC173z1 rule 2: started again - raid 20261121-174655's first
                // crossing result took 17.2 ms in one tick (Crossed, compiled at its first call). In the background, before any raid.
                global::BotTraversal.CoreV2.Host.JitWarmup.Start();
            }
            catch(Exception e) { Logger.LogError("BotTraversal patches failed: "+e); }
            TraversalEnabled.SettingChanged+=SettingsChanged;
            DebugLogEnabled.SettingChanged+=SettingsChanged;
            DebugLogDetail.SettingChanged+=SettingsChanged;
            DebugOverlayEnabled.SettingChanged+=SettingsChanged;
            PassThroughEnabled.SettingChanged+=SettingsChanged;
            CollisionYield.SettingChanged+=SettingsChanged;
            PrivateNavMeshLinks.SettingChanged+=(s,e)=>global::BotTraversal.CoreV2.Host.CoreV2Host.SettingChanged();
            CoreV2Scope.SettingChanged+=(s,e)=>global::BotTraversal.CoreV2.Agent.AgentHost.ResetAll("scopeChanged");
            WriteOptions();
        }
        // RC167: F12 "Bot Traversal Test Tools" section (host or single player only).
        private void BindTestTools()
        {
            const string section = "Bot Traversal Test Tools";
            var t = TestTools;
            // RC205: the whole section is a test tool - shown only with "Advanced settings" ticked
            const bool Adv = true;
            t.Enabled = Config.Bind(section, "01 啟用測試工具", false,
                F12("Turns on the test hotkeys below (single player or Fika host only; nothing runs while this is off). Test bots are neutral to you, your followers and other bots, are not PIT followers and are not despawned by ABPS.", "01 Enable Test Tools", -1, Adv));
            t.SuppressSpawns = Config.Bind(section, "01b 抑制所有Bot生成", false,
                F12("No bot spawns in your raids: scavs, PMCs, bosses, waves and the bots of spawn mods that use the game's spawner. F12 test bots and PIT Fireteam followers still spawn. The game's own spawn calls are skipped in the game; the Bot Traversal server component (user/mods/BotTraversalServer) also stops spawn mods that ask the server directly. Turn it on in the menu before the raid; bots that already spawned stay. Works without 01.", "01b Suppress All Bot Spawns", -1, Adv));
            var labels = global::BotTraversal.CoreV2.TestTools.TestToolsHost.RoleLabels();
            t.Role = Config.Bind(section, "02 測試Bot種類", global::BotTraversal.CoreV2.TestTools.TestToolsHost.DefaultRoleLabel(),
                new ConfigDescription("Which kind of bot the 05 hotkey spawns, including the roles of BlackDiv, RUAF and UNTAR when they are installed.",
                    new AcceptableValueList<string>(labels.ToArray()), Shown("02 Test Bot Role", -2, Adv)));
            t.Difficulty = Config.Bind(section, "03 測試Bot難度", BotDifficulty.normal,
                F12("Difficulty of the spawned test bot.", "03 Test Bot Difficulty", -3, Adv));
            t.OrbitTakeover = Config.Bind(section, "04 ORBIT接管", false,
                F12("Off: the test bot uses the game's own AI. On: ORBIT may take control of it (ORBIT decides by its own role settings) and the log records whether it did.", "04 ORBIT Takeover", -4, Adv));
            t.SpawnKey = Config.Bind(section, "05 產生快捷鍵", new KeyboardShortcut(KeyCode.Keypad7),
                F12("Spawns one test bot where you are aiming.", "05 Spawn Hotkey", -5, Adv));
            t.TargetMode = Config.Bind(section, "06 目標模式", global::BotTraversal.CoreV2.TestTools.TestTargetMode.Native,
                F12("How the 08 hotkey sends the test bots. Native: the game's own move order. QuestingBotsSim / LootingBotsSim: the calls those mods make (simulated; the mods need not be installed). Orbit: ORBIT's move (only for a bot ORBIT controls). FollowPlayer: the bots follow you along the way you walked and cross the same obstacles you did, stopping within 5 m of you - works with or without PIT Fireteam.", "06 Target Mode", -6, Adv));
            t.ApplyTo = Config.Bind(section, "07 套用對象", global::BotTraversal.CoreV2.TestTools.TestApplyTo.NearestToCrosshair,
                F12("Which test bots the 08 hotkey sends: the one nearest your crosshair, the last one spawned, or all of them.", "07 Apply To", -7, Adv));
            t.TargetKey = Config.Bind(section, "08 目標快捷鍵", new KeyboardShortcut(KeyCode.Keypad8),
                F12("Sends the selected test bots to where you are aiming and shows which learned places their path uses (or why it uses none).", "08 Target Hotkey", -8, Adv));
            t.ClearKey = Config.Bind(section, "09 清除快捷鍵", new KeyboardShortcut(KeyCode.Keypad9),
                F12("Removes every test bot.", "09 Clear Hotkey", -9, Adv));
            t.InfectedFriendly = Config.Bind(section, "10 對感染者友好", true,
                F12("Test bots and infected (the game's seasonal-event bots) do not attack each other. Off: infected may attack test bots.", "10 Friendly To Infected", -10, Adv));
            t.LinkKey = Config.Bind(section, "11 Walk Link提示快捷鍵", new KeyboardShortcut(KeyCode.Keypad5),
                F12("Shows the three nearest Walk and Drop places a test bot can use: distance, direction, height and which way each one runs. Optional - 08 already reports the places on the path.", "11 Walk Link Hint Hotkey", -11, Adv));
            t.ForceFailureType = Config.Bind(section, "12 強制失敗類型", global::BotTraversal.CoreV2.TestTools.ForcedFailureType.Cycle,
                F12("Which failure the 13 hotkey injects; Cycle goes through every type in turn. Used to check that each kind of failure recovers within 8 s.", "12 Forced Failure Type", -12, Adv));
            t.ForceFailureKey = Config.Bind(section, "13 強制失敗快捷鍵", new KeyboardShortcut(KeyCode.Keypad4),
                F12("Each press arms one forced failure (12) for the next test-bot crossing.", "13 Forced Failure Hotkey", -13, Adv));
            t.SweepKey = Config.Bind(section, "14 逐條Link測試快捷鍵", new KeyboardShortcut(KeyCode.Keypad6),
                F12("Starts or stops the link sweep: the test bot picked by 07 is placed before each published place in turn (nearest first) and sent across it, and each result is logged. Only the test bot is teleported. Jump places cannot be swept yet.", "14 Link Sweep Hotkey", -14, Adv));
            t.SweepAttempts = Config.Bind(section, "15 逐條Link測試次數", 3,
                new ConfigDescription("How many times the sweep crosses each place.", new AcceptableValueRange<int>(1, 10),
                    Shown("15 Link Sweep Attempts", -15, Adv)));
            t.SweepEdges = Config.Bind(section, "16 逐條Link測試範圍", "",
                F12("Which places the sweep tests. Empty or 'all': every published Walk, Drop and Vault/Climb place. Otherwise ids ('153,159'), ranges ('150-160') or class names (walk, drop, vault/climb), separated by commas.", "16 Link Sweep Links", -16, Adv));
            t.CrouchWalk = Config.Bind(section, "17 以蹲姿走Walk Link", false,
                F12("Test bots crouch through every Walk place. Off: only the places learned as crouch passages are crouched.", "17 Crouch-Walk Walk Links", -17, Adv));
            t.ForceFailureRescueFirst = Config.Bind(section, "18 強制失敗後直接自救", false,
                F12("A forced failure (12 / 13) goes straight to the rescue step instead of the normal retries.", "18 Forced Failure Rescue First", -18, Adv));
            t.Discovery = Config.Bind(section, "19 自動發現（實驗）", false,
                F12("Experimental: looks around you for obstacles a learned move could vault or climb and marks them with '?' in the debug overlay (05). Nothing is saved and no bot uses them. Needs 01.", "19 Automatic Discovery (Experimental)", -19, Adv));
            t.SuppressSpawns.SettingChanged += (s, e) => global::BotTraversal.CoreV2.TestTools.SpawnSuppression.SettingChanged();   // RC205
            global::BotTraversal.CoreV2.TestTools.TestToolsHost.Options = t;
        }
        private void SettingsChanged(object sender,EventArgs e)
        {
            WriteOptions();
            if(!TraversalEnabled.Value && active) { RaidLog.EndRaid("toggleOff");global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown("toggleOff");active=false; }   // RC191: Core v2's raid log
            // Runtime diagnostic logging must be independently gated by the migrated diagnostics code.
        }
        private void WriteOptions()
        {
            try
            {
                string path=Path.Combine(DataRoot,"bottraversal.options.json");
                string tmp=path+".tmp";
                File.WriteAllText(tmp,"{\"Traversal\":"+TraversalEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"PassThrough\":"+PassThroughEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"DebugLog\":"+DebugLogEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"DebugLogDetail\":\""+DebugLogDetail.Value+"\""+
                    ",\"DebugOverlay\":"+DebugOverlayEnabled.Value.ToString().ToLowerInvariant()+
                    ",\"CollisionYield\":\""+CollisionYield.Value+"\""+"}");
                if(File.Exists(path)) File.Delete(path);
                File.Move(tmp,path);
            }
            catch(Exception e) { Logger.LogWarning("Options write failed: "+e.Message); }
        }
        private void Update()
        {
            PerfSampler.BeginFrame(); // RC164
            try
            {
                // Attach only to the source-verified V475 legacy runtime. Unknown versions
                // remain untouched, avoiding two simultaneous movement producers.
                if (TraversalEnabled.Value && LegacyPITCompatibilityEnabled)
                {
                    global::BotTraversal.CoreV2.Host.PitContract.TryAttach();   // RC184 (item 13 C): the standalone PIT is Core v2's
                    LegacyPITCompatibility.TryAttach();                         // the embedded V475 handoff only
                }
                global::BotTraversal.CoreV2.Host.PitContract.DiagnosePhysicalF4();
                var world=Singleton<GameWorld>.Instance;
                // RC167: F12 test tools run with or without followers (inert until "01 Enable" is on).
                // RC214: and the hosts run for the whole game world, the player alive or down (LeaderPresence)
                // RC236: a Fika headless host's world has no local player at all - its raid runs with the world alone
                bool worldGone=global::BotTraversal.CoreV2.Host.LeaderPresencePolicy.WorldGone(world!=null,world?.MainPlayer!=null,global::BotTraversal.CoreV2.Host.RaidWait.MainNeeded(world));
                global::BotTraversal.CoreV2.TestTools.SpawnSuppression.Tick(!worldGone);   // RC205: F12 01b, told to the server component (RC236: was world?.MainPlayer!=null)
                if(!worldGone)
                using(PerfSampler.Measure(PerfSampler.Hosts)) // RC173x rule 3
                {
                    long hostAt = System.Diagnostics.Stopwatch.GetTimestamp();   // RC174a: which host held the frame (raid 20261121-201741: 71.7 ms, unnamed)
                    // RC170b: patches on mods that load after Bot Traversal (ABPS, ORBIT, Adaptive Bot Culling).
                    global::BotTraversal.CoreV2.TestTools.TestBotHostility.EnsureLateTargets();
                    PerfSampler.HostPart("lateTargets", ref hostAt);
                    global::BotTraversal.CoreV2.Host.CullingExemption.EnsureInstalled();
                    PerfSampler.HostPart("culling", ref hostAt);
                    global::BotTraversal.CoreV2.Host.OrbitSleepGuard.Tick(world); // RC170c: ORBIT Ghost Mode sleep
                    PerfSampler.HostPart("orbitSleep", ref hostAt);
                    global::BotTraversal.CoreV2.Host.OrbitControlGuard.Tick(world); // RC175b: test bots excluded from ORBIT's control
                    PerfSampler.HostPart("orbitControl", ref hostAt);
                    global::BotTraversal.CoreV2.Routing.MoverAdapters.EnsureInstalled();   // RC173: SAIN / ORBIT pause hooks (found by shape)
                    PerfSampler.HostPart("moverAdapters", ref hostAt);
                    global::BotTraversal.CoreV2.Host.GeneralBots.Tick(world);             // RC173: the general bots (07 = AllNonPit)
                    PerfSampler.HostPart("generalBots", ref hostAt);
                    global::BotTraversal.CoreV2.Host.OutOfMapRescue.Tick(world);          // RC219: bot bodies that fell out of the map
                    PerfSampler.HostPart("outOfMap", ref hostAt);
                    global::BotTraversal.CoreV2.TestTools.TestToolsHost.Tick(world, ref hostAt);   // RC174b: its own parts
                    PerfSampler.HostPart("testTools", ref hostAt);
                }
                if(worldGone)   // RC214: was "the player is not alive" - the raid now ends with the game world only
                {
                    if(active) RaidLog.EndRaid("worldGone");   // RC191
                    active=false;map=null;followers.Clear();
                    collisions.SetParticipants(null,null);
                    global::BotTraversal.CoreV2.Host.PitEnvironment.Clear();
                    MotionTelemetry.Reset();DebugOverlay.SetFollowers(null);
                    global::BotTraversal.CoreV2.Diagnostics.MotionQuality.ResetRaid();   // RC173i
                    global::BotTraversal.Api.ApiRegistry.ResetRaid();   // RC173k
                    global::BotTraversal.Api.ExternalMovers.ResetRaid();   // RC173l
                    global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.Reset();
                    global::BotTraversal.CoreV2.Follow.LocomotionCarry.Reset();
                    global::BotTraversal.CoreV2.Agent.AgentHost.ResetRaid(); // RC168
                    global::BotTraversal.CoreV2.Host.FollowerOwnership.ResetRaid(); // RC172b
                    global::BotTraversal.CoreV2.Follow.PitTrailDriver.ResetRaid(); // RC172b
                    global::BotTraversal.CoreV2.Host.CullingExemption.ResetRaid(); // RC170b
                    global::BotTraversal.CoreV2.Host.OrbitSleepGuard.ResetRaid();  // RC170c
                    global::BotTraversal.CoreV2.Host.OrbitControlGuard.ResetRaid(); // RC175b
                    ResetRc164RaidState();
                    // RC167: test bots belong to the raid, not to the follower session; only a gone world clears them.
                    global::BotTraversal.CoreV2.TestTools.TestToolsHost.Reset();
                    global::BotTraversal.CoreV2.Host.LeaderPresence.ResetRaid();   // RC214
                    global::BotTraversal.CoreV2.Host.RemoteLearning.ResetRaid("worldGone");   // RC215: a Fika client's recording, the host's queue
                    global::BotTraversal.CoreV2.Host.RaidWait.Note(world==null?global::BotTraversal.CoreV2.Host.RaidWaitPolicy.NoWorld:global::BotTraversal.CoreV2.Host.RaidWaitPolicy.NoMainPlayer,
                        world,TraversalEnabled.Value,map);   // RC236: why the raid waits, to the BepInEx log
                    FollowerSnapshots.ResetRaid();return;   // RC191
                }
                // RC214: the player while alive, else none - a follower whose leader is down is a general bot, the recorder pauses
                // RC215: nobody plays a headless host's MainPlayer - it is never recorded, leads no follower and never yields
                Player local=global::BotTraversal.CoreV2.Host.FikaRole.LocalHuman(world.MainPlayer);
                global::BotTraversal.CoreV2.Host.LeaderPresence.Tick(local,followers,Time.time);
                Player leader=global::BotTraversal.CoreV2.Host.LeaderPresence.Leader(local);
                if(leader==null&&followers.Count>0)nextScan=0f;   // RC214: the followers are re-read now (none is led while the leader is down)
                if(Time.unscaledTime>=nextScan)
                using(PerfSampler.Measure(PerfSampler.Scan)) // RC173x rule 3
                {
                    nextScan=Time.unscaledTime+0.12f;
                    LegacyPITCompatibility.EnforceCollisionSingleOwner();
                    LegacyPITF12English.Refresh();
                    followers=global::BotTraversal.CoreV2.Host.PitEnvironment.FindFollowers();
                    collisions.SetParticipants(PassThroughEnabled.Value?leader:null,
                        PassThroughEnabled.Value?followers:null);
                    DebugOverlay.SetFollowers(followers);
                }
                // RC180 (PIT optional): the raid is the local player's, not the first PIT follower's - it runs while the player is
                // alive, traversal is on and this game is the Fika host or single player; followers come and go inside it
                bool hostOrSingle=global::BotTraversal.CoreV2.Host.RaidLifecycle.HostOrSingle();
                if(!global::BotTraversal.CoreV2.Host.RaidLifecyclePolicy.Runs(true,TraversalEnabled.Value,hostOrSingle))
                {
                    global::BotTraversal.CoreV2.Agent.AgentHost.TickDetached(Time.time); // RC168b: finish a held crossing
                    string ends=global::BotTraversal.CoreV2.Host.RaidLifecyclePolicy.EndReason(active,true,TraversalEnabled.Value,hostOrSingle);
                    if(ends!=null){RaidLog.EndRaid(ends);global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown(ends);active=false;}
                    global::BotTraversal.CoreV2.Host.RemoteLearning.ClientTick(world,local,TraversalEnabled.Value,Time.time);   // RC215: a Fika client records its player for the host
                    global::BotTraversal.CoreV2.Host.RaidWait.Note(global::BotTraversal.CoreV2.Host.RaidWaitPolicy.NotRunning(TraversalEnabled.Value),world,TraversalEnabled.Value,map);   // RC236
                    return;
                }
                if(global::BotTraversal.CoreV2.Host.RaidLifecyclePolicy.Starts(true,active,map,world.LocationId,global::BotTraversal.CoreV2.Host.RaidLifecycle.GameStarted()))   // RC181: once the game itself has started
                using(PerfSampler.Measure(PerfSampler.RaidStart)) // RC173x rule 3
                {
                    map=world.LocationId;
                    RaidStartSplit.Begin(); // RC173y rule 4: which part of the raid start holds the frame
                    RaidLog.StartRaid(map);   // RC191 (retirement items 10 and 13 D): Core v2's own raid and JSONL file
                    FollowerSnapshots.ResetRaid();
                    RaidStartSplit.Mark("startRaid");
                    ResetRc164RaidState();
                    RaidStartSplit.Mark("resetRc164");
                    global::BotTraversal.CoreV2.Host.CoreV2Host.RaidStarted(map); // RC166
                    RaidStartSplit.Mark("coreV2.rest");
                    RaidStartSplit.End(map);
                    active=true;
                    global::BotTraversal.CoreV2.Host.RemoteLearning.HostRaidStarted();   // RC215: the role, once a raid
                }
                // RC236: running, or waiting for the game itself to start (logged with the role, the local player and the game state)
                global::BotTraversal.CoreV2.Host.RaidWait.Note(active?null:global::BotTraversal.CoreV2.Host.RaidWaitPolicy.GameNotStarted,world,TraversalEnabled.Value,map);
                using(PerfSampler.Measure(PerfSampler.Legacy))
                {
                    // RC191 (retirement plan section 4): the legacy runtime no longer runs. The raid log follows F12 "03" every
                    // frame and every PIT follower keeps its one-second black box snapshot (Core v2's own, as before for Core v2's).
                    RaidLog.Tick();
                    global::BotTraversal.CoreV2.Host.RemoteLearning.CensusTick(world,Time.time);   // RC215: the players' followers by their leader
                    global::BotTraversal.CoreV2.Follow.MovingLeaderFollow.TickLeader(leader);   // RC214: none while the leader is down
                    foreach(BotOwner bot in followers)
                        if(global::BotTraversal.CoreV2.Host.PitFollowers.IsPit(bot))
                            FollowerSnapshots.Tick(bot);
                    global::BotTraversal.CoreV2.Follow.LocomotionCarry.Tick(); // RC162
                }
                // RC164: eight-second guarantee (stage 1 cancel legacy work, stage 2 recovery teleport).
                using(PerfSampler.Measure(PerfSampler.Watchdog))
                    global::BotTraversal.CoreV2.Arbitration.LivenessWatchdog.Tick(followers,world.MainPlayer);
                // RC165: idle followers step aside when bumped (PassThrough OFF only).
                using(PerfSampler.Measure(PerfSampler.Yield))
                    global::BotTraversal.CoreV2.Crowd.YieldController.Tick(followers,local,CollisionYield.Value,   // RC215: local (none on a headless host)
                        CollisionYieldDistance.Value,PassThroughEnabled.Value);
                // RC164: one-frame private NavMesh link feasibility probe (once per raid, observation only).
                // RC166: Core v2 skeleton (observation mode: links hidden from every bot).
                using(PerfSampler.Measure(PerfSampler.CoreV2))
                {
                    // RC185: Core v2's own recording of the player's footprint and demonstrations (before the trail and live links read it)
                    if(active)global::BotTraversal.CoreV2.Follow.LeaderCapture.Tick(leader,Time.time);   // RC214: paused while the leader is down
                    global::BotTraversal.CoreV2.Host.CoreV2Host.Tick(followers,global::BotTraversal.CoreV2.Host.HumanPlayers.Anchor);   // RC215: the leak scan from a player who plays
                    // RC173h: a teleported follower keeps where it was put (BotMover re-anchored, pull-back undone, spot checked)
                    global::BotTraversal.CoreV2.Agent.TeleportGuard.Tick(followers,world.MainPlayer,Time.time);
                    // RC172b: Core v2's PIT followers follow the player's trail (before their agents tick)
                    global::BotTraversal.CoreV2.Follow.PitTrailDriver.Tick(followers,world.MainPlayer,Time.time);
                    // RC168: Core v2 agents (F12 test bots, RC172b Core v2 PIT followers) cross the links and trail steps.
                    global::BotTraversal.CoreV2.Agent.AgentHost.Tick(Time.time);
                }
                using(PerfSampler.Measure(PerfSampler.Probe))
                    global::BotTraversal.CoreV2.Topology.NavLinkProbe.Tick(world.MainPlayer);
                // RC159: observation-only 20Hz black box (no movement writes).
                using(PerfSampler.Measure(PerfSampler.Telemetry))
                    MotionTelemetry.Tick(followers,world.MainPlayer,DebugOverlay.Enabled);
                // RC173i: per-frame movement quality of the followers (gait vs speed, input, animator, screen) and the
                // run-facing state the look guard uses (a running follower faces where it runs)
                using(PerfSampler.Measure(PerfSampler.Telemetry))
                    global::BotTraversal.CoreV2.Diagnostics.MotionQuality.Tick(followers,world.MainPlayer,Time.time,Time.deltaTime);
                // RC269: followers walking on the NavMesh inside something solid (a threshold, a wall) - those spots are cut out of it
                using(PerfSampler.Measure(PerfSampler.CoreV2))
                    global::BotTraversal.CoreV2.Host.ClipSpots.Watch(followers,world.MainPlayer,Time.time);
            }
            catch(Exception e) { Logger.LogError("BotTraversal main update: "+e); }
            finally { try { PerfSampler.EndFrame(followers.Count,active); } catch { } }
        }

        // RC164: per-raid state of the watchdog, link probe, query observer counters and perf sampler.
        private static void ResetRc164RaidState()
        {
            global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown("raidReset");
            global::BotTraversal.CoreV2.Arbitration.LivenessWatchdog.Reset();
            global::BotTraversal.CoreV2.Crowd.YieldController.Reset();
            global::BotTraversal.CoreV2.Topology.NavLinkProbe.ResetRaid();
            global::BotTraversal.CoreV2.Topology.NavQueryObserver.ResetRaid();
            global::BotTraversal.CoreV2.Host.GeneralBots.ResetRaid();      // RC173
            global::BotTraversal.CoreV2.Routing.MoverAdapters.ResetRaid();  // RC173
            global::BotTraversal.CoreV2.Agent.HeldBodyGuard.ResetRaid();  // RC217
            global::BotTraversal.CoreV2.Host.OutOfMapRescue.ResetRaid();  // RC219
            PerfSampler.ResetRaid();
        }
        // PIT's own Update has already had a chance to process this frame's
        // key-up. The fallback is restricted to the legacy beta and the exact
        // original PIT private command, and never touches Traversal's writer.
        private void LateUpdate()
        {
            try
            {
                if (LegacyPITCompatibilityEnabled)
                    global::BotTraversal.CoreV2.Host.PitContract.DeliverMissingF4OnRelease();   // RC184 (item 13 C)
            }
            catch (Exception e) { Logger.LogError("Original PIT F4 release bridge: " + e); }
        }

        private void OnDestroy()
        {
            try { if(active)RaidLog.EndRaid("pluginDestroyed");
                global::BotTraversal.CoreV2.Host.CoreV2Host.Shutdown("pluginDestroyed");
                RaidLog.Shutdown();global::BotTraversal.CoreV2.Host.BotUpdateHub.Clear();   // RC191
                collisions?.SetParticipants(null,null); }
            catch(Exception e) { Logger.LogError(e); }
        }
    }
}
