# 舊核心退役計畫（RC176；RC177 完成第一步）

這份文件是路線圖 RC176 的第二項：「列出舊核心中仍被 v2 使用的部分，規劃搬移」。RC176 已經讓 PIT 隊友預設改用 Core v2；舊核心還在，隨時可以切回。

## 1. 現況

- **預設值**：F12「11 PIT 隊友核心」的預設改為 `All`，所有 PIT 隊友都由 Core v2 控制。
- **切回舊核心**：把這一項改成 `None`。不必重開遊戲，每個隊友手上的事做完就會換回去（RC172b2 起就是這樣）。
- **已經存過的設定不會被改**：BepInEx 只在設定檔裡還沒有這一項時才套用預設值。你的設定檔原本就是 `All`，所以沒有變化；新安裝的人才會用到這個預設。
- **紀錄**：開局的 options 多了 `pitFollowersCoreIs`，值是 `default`（預設的 All）、`legacy`（None）或 `custom`（EveryOther）。
- **切換條件**：分析器的驗收矩陣（`QA/Build-AcceptanceMatrix.py`）新增「RC176 default switch gate」一節，自動檢查以下條件。
  - 最近連續 3 局、每局 3 分鐘以上，PIT 隊友全部用 Core v2，交接文件 1.2 的指標全部達標。
  - 這 3 局涵蓋 2 張以上的地圖。
  - 沒有任何一項指標比舊核心差。比較方式：舊核心局的平均值，加 10 % 再加 0.01，超過就算比較差。
  - 2026-11-22 的結果：Interchange 連續 3 局達標；bigmap 最近一局夠長的（RC175）沒有達標。所以這一節目前是「not met」，還差一局 3 分鐘以上的 bigmap。紀錄裡也沒有全用舊核心的局，目前只看指標本身。

## 2. 舊核心中 Core v2 還在用的部分

以下是 RC176 時，`src/CoreV2` 與 `BotTraversalPlugin.cs` 對 `src/Core`（舊核心，124 個檔案、約 11 萬行）的依賴。「次數」是程式碼中出現的次數。

| # | 舊核心的部分 | Core v2 用來做什麼 | 次數 | 搬移難度 |
|---|---|---|---:|---|
| 1 | `FollowerTraversalTestRuntime.WriteDiagnosticsV2Event`、`Logger`（`Instance`／`LogWarning`／`LogInfo`／`LogRuntimeInfo`） | 寫 JSONL 診斷事件與 BepInEx log | 約 23 + 73 | 低：純粹是輸出 |
| 2 | `BossPlayers.IsPitFollower`／`IsFollower`／`GetFollowerByProfileId` | 判斷誰是 PIT 隊友、用 profile id 找隊友 | 約 24 | 低：只讀 PIT 的名單 |
| 3 | `FollowerSafeTeleport.TryFindSafeSpotNearDestination`／`TryFindManualRegroupSpot` | 自救最後一步的傳送、檢查 F4 集合點 | 2 | 中 |
| 4 | `FollowerMovementWriterAuthority`（`TryCommitNativePlayerMove`、`TryEnterFollowPhysicalMotion`、`TryEnterBoundPhysicalMotion`、`PeekExactGeneration`、`WriterDomain`）與 `FollowerMovementWriterAuthorityPatch`（`ResolveBotOwner`、`PitFollowWays`／`PitFollowWaysRefused`） | 移動寫入權限：同一個身體同時只有一個人在寫移動 | 約 15 | 高：所有控制呼叫點都經過這裡 |
| 5 | 防止被拉回 NavMesh 的 patch：`FollowerTraversalTestBotMoverPatch`、`...BotMoverRelinkPatch`、`...MotionRelinkPatch`、`...SetPlayerToNavMeshPatch`、`...BotMoverBodyRelinkPatch` | Vault／Climb／Jump／Drop 途中，身體不在 NavMesh 上時，不讓遊戲把它拉回去 | 5 個 patch | 高：時序敏感 |
| 6 | `FollowerEnvironment`（`Owns`、`GetExternalCommand`、`TryGetImmediateSurvivalThreat`、`FindFollowers`）、`FollowerMedical.IsUsingMedical`、`FollowerCommandType` | 判斷 PIT 指令、治療、戰鬥威脅，決定要不要暫停 BT 路線 | 約 8 | 中 |
| 7 | `FollowerNativeVaultNetworkBridge.Publish`／`VaultEvent` | 把原生 Vault 動作同步給 Fika 的其他玩家 | 2 | 中 |
| 8 | `FollowerCapabilityPosturePolicy`（`Normalize`、`Crouched`、`QueryCapsule`、`Capture`）、`FollowerCapabilityIngressMotionPolicy`（`WallBlocks`、`WalkingLanePrecision`） | 姿勢與身體膠囊的量測、入口前有沒有牆 | 約 10 | 低：都是純規則，可以直接搬 |
| 9 | `FollowerCapabilityFollowGaitPatch.NativeGaitHysteresis`、`BotTraversalSharedSettings.TraversalEnabled` | 診斷時讀 PIT 的步態門檻；總開關 | 3 | 低 |
| 10 | `FollowerTraversalTestRuntime.LeaderTrailNewestSequence`、`ShouldSkipManualFixedUpdate`、`RecordCoreV2FollowerSnapshot`、`Initialize`／`Shutdown`，以及 `BotOwnerUpdateHub` | 玩家足跡的序號、每幀的更新順序、黑盒快照、開局與結束 | 約 6 | 中 |
| 11 | 資料型別：`NativeVaultParameters`、`PlayerBreadcrumbNode`、`TraversalEpisodeMetadata`、`VaultEvent` | 學到的 edge 的原生參數、玩家足跡、示範的中繼資料 | 約 9 | 低：只是資料結構 |
| 12 | **玩家示範的學習**：舊核心的學習器（LearningV3）把你的每一次跨越寫進 `Data/Learning/{map}.nativeproven.json`；`InstallLearningIntakeGate`（RC171d） | Core v2 每局從 `nativeproven.json` 匯入學過的 edge（`CoreV2Host`），臨時 edge 也照它的格式（`TrailPolicy`、`TrailHost`） | 3 個檔案 | **最高**：沒有它就學不到新的路 |

舊核心自己用的部分（`FollowerCapability*Host`、`*Policy`、`*.Generated.cs` 等，跟隨、入口、交接、失敗處理）沒有被 Core v2 用到，退役時可以整批移除。

## 3. 搬移順序

每一步都是獨立的 RC，搬完行為不變，QA 的結構檢查改指向新的位置，舊的檢查照規則加註「RC17x migration」，不刪除。

| RC | 搬什麼（第 2 節的編號） | 怎麼確認沒壞 |
|---|---|---|
| RC177（已完成） | 1、2、8、9、11：輸出、隊友名單、純規則、資料型別。複製到 `CoreV2`，Core v2 改用自己的那一份；舊核心在退役前繼續用它自己的。 | 完整 QA；實機一局的 log 跟之前一樣能被分析器讀 |
| RC178 | 3、6、7、10：傳送、PIT 環境、Fika 同步、更新順序。改成 Core v2 的 host，舊核心改呼叫 Core v2 的那一份。 | 實機：F4 集合、治療中、PIT 指令、Fika 兩人同局各一局 |
| RC179 | 4、5：移動寫入權限與防拉回 patch。這兩項兩個核心都要用，搬到 Core v2 後，舊核心反過來依賴 Core v2。 | 實機：每種動作（Walk、Drop、Vault、Climb、Jump、蹲姿）各跨過一次以上，`Movement writer rejected` 不增加 |
| RC180 | 12：玩家示範的學習由 Core v2 自己記錄，寫同樣的 `nativeproven.json` 格式（`Data/Learning` 仍然只讀，新的寫在 `Data/CoreV2`），匯入時兩邊都讀。 | 實機：新示範一條 Vault 與一條 WalkThrough，下一局 Core v2 會發佈 |

## 3.1 RC177 做了什麼（2026-11-22）

- **第 1 項 輸出**：`CoreV2/Diagnostics/V2Log.cs`。Core v2 的 BepInEx log（81 處）與 JSONL 事件（179 處）都走這裡。log 來源由 plugin 給，跟舊核心的 `Logger` 是同一個。
  - 一局只有一個 JSONL 檔，兩個核心都寫進去，所以事件仍交給同一個 session 寫。`V2Log` 是 Core v2 唯一碰到它的地方。
  - session 的開檔與關檔屬於第 10 項（開局與結束），RC178 搬過來時只要改 `V2Log` 的兩行。
- **第 2 項 隊友名單**：`CoreV2/Host/PitFollowers.cs`。`IsPit` 對應 `IsPitFollower`，`LegacyManages` 對應 `IsFollower`，判斷逐行照抄 `FollowerEnvironment.Owns`。plugin 的每幀分派也改用它。
  - `GetFollowerByProfileId` 拿到的是舊核心的隊友紀錄，用途只有傳送緩衝期與 PIT 指令（第 3、6 項）。現在只在 `PitFollowers` 裡用，RC178 換掉這三個方法即可。
- **第 8 項 純規則**：`WallBlocks` 複製到 `WalkPolicy.WallBlocks`。`WalkingLanePrecision` 與姿勢的 `Normalize`／`Crouched`／`QueryCapsule`／`Capture` 從 RC170 起就已經是 Core v2 自己的常數與規則，Core v2 只在註解裡提到舊的名稱。
- **第 9 項**：總開關 `PitFollowers.TraversalEnabled`。PIT 步態事實 `PitFollowers.NativeGaitHysteresis` 由 Core v2 自己照成員名稱檢查，不看版本，也不在編譯時參照 BigBrain。
- **第 11 項 資料型別**：`PlayerBreadcrumbNode`、`TraversalEpisodeMetadata` 從 RC172a 起就有 Core v2 自己的版本（`TrailPolicy`）。`NativeVaultParameters` 是直接讀 JSON。`VaultEvent` 屬於 Fika 橋接（第 7 項），RC178 一起搬。
- **QA 第 88 節**：
  - 除了 `V2Log` 與 `PitFollowers`，Core v2 不能再直接用舊核心的 Logger、事件寫入、`BossPlayers`、`BotTraversalSharedSettings`、入口與姿勢的純規則、步態 patch。
  - 兩份的牆判斷（864 組輸入）與步態契約（32 種組合）答案要相同，隊友判斷要逐行相同。
- **第 2 節的次數**：本文件原本寫第 1 項約 23 + 73 處，實際是 179 + 81 處（第一個數字原本算成了檔案數）。

## 4. 移除舊核心

- **條件**：RC180 完成後，再連續 2 個 RC 都沒有「需要切回舊核心」的回報。
- **做法**：移除本身是獨立的 RC。
  - 刪除 `src/Core` 中只屬於舊核心的部分（第 2 節以外的部分），以及只測舊核心的 QA 套件。
  - F12「11」只保留 `All`，或者整項拿掉。`EveryOther`／`None` 在這之前一直可用。
- **之後**：`Data/Learning` 的舊檔案只在匯入時讀，不再寫入。
