# 舊核心退役計畫（RC176；RC177、RC178、RC179 完成第一～三步；RC180 起 PIT Fireteam 不再是必要條件）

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
- **2026-11-23 的決定（Keep All）**：RC177 之後切換條件仍是「not met」（bigmap 沒過的只有兩項排隊效率：靜止比例與排隊 p90）。使用者決定預設**維持 `All`**，不改回 `None`。切換條件照常在驗收矩陣裡計算，只是不再用它決定預設。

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
| RC178（已完成） | 3、6、7、10：傳送、PIT 環境、Fika 同步、更新順序。改成 Core v2 的 host，舊核心改呼叫 Core v2 的那一份。 | 實機：F4 集合、治療中、PIT 指令、Fika 兩人同局各一局 |
| RC179（已完成） | 4、5：移動寫入權限與防拉回 patch。這兩項兩個核心都要用，搬到 Core v2 後，舊核心反過來依賴 Core v2。 | 實機：每種動作（Walk、Drop、Vault、Climb、Jump、蹲姿）各跨過一次以上，`Movement writer rejected` 不增加 |
| RC180（已完成） | PIT 非必要的基礎（RC180 起的新目標，見 3.6）：這一局從玩家活著進入 raid 開始，不再等第一隻 PIT 隊友；Fika 只有主機學習與發佈；不再參照 BigBrain。 | 實機：拿掉 PIT 的一局，有 JSONL、有發佈 link、一般 Bot 跨過 link、F12 測試 Bot 的 FollowPlayer 跨過新示範後記進 candidates |
| RC181（已完成，見 3.8） | 試用 link：玩家示範並通過驗證器的邊先以「試用」發佈給一般 Bot；任何 Bot 自然跨成功一次就算一次證明，次數到了（Walk 1、Drop／Vault／Climb 2、Jump 3）轉成正式。試用中失敗一次這局就不再走；跨局累積失敗就隔離。也決定沒有 PIT 時 F12「07」的預設。 | 實機：沒有 PIT 的一局示範一條新的 Vault，一般 Bot 自然跨過並計入證明 |
| RC182（已完成，見 3.10） | 12：玩家的示範由 Core v2 自己記錄（`Data/CoreV2` 的 candidates，`Data/Learning` 仍然只讀），而且示範的當下就驗證、以試用 link 發佈給一般 Bot。13 B（擷取）改到 RC184。 | 實機：新示範一條 Vault，這一局就有 `v2.demo.live` published，一般 Bot 跨過記 `v2.trial` |
| RC183（已完成，見 3.12） | 修正：示範的「爬上去、再跳下來」（頂端不在 NavMesh 上）當下就合成一條 link 發佈。 | 實機：示範一次爬上牆頂再跳下，同一局 F12 測試 Bot 走這條 link |
| RC184（已完成，見 3.14） | 13 A、13 C：讓路的判斷與 PIT 相容層改成 Core v2 自己的版本（`YieldReadiness`、`PitContract`）。另外修正：學習器自己停用的跳下也能當下接成 leg chain；局末的示範總結寫進這一局的檔案。 | 實機：讓路、PIT 指令、F4 集合各一次 |
| RC185（已完成，見 3.16） | 13 B 與第 12 項的擷取：玩家的足跡與示範的偵測（Vault／Climb／Jump／Drop／WalkThrough 的登記、原生參數、學習把關的保留）改由 Core v2 自己做，舊核心的學習器不再需要。 | 實機：關掉舊核心的學習器（或移除前的最後一版），新示範照樣當下發佈、下一局照樣匯入 |

## 3.1 RC177 做了什麼（2026-11-22）

- **第 1 項 輸出**：`CoreV2/Diagnostics/V2Log.cs`。Core v2 的 BepInEx log（81 處）與 JSONL 事件（179 處）都走這裡。log 來源由 plugin 給，跟舊核心的 `Logger` 是同一個。
  - 一局只有一個 JSONL 檔，兩個核心都寫進去，所以事件仍交給同一個 session 寫。`V2Log` 是 Core v2 唯一碰到它的地方。
  - session 的開檔與關檔屬於第 10 項（開局與結束），RC178 搬過來時只要改 `V2Log` 的兩行。（RC178 更正：session 沒有搬，原因見 3.2。）
- **第 2 項 隊友名單**：`CoreV2/Host/PitFollowers.cs`。`IsPit` 對應 `IsPitFollower`，`LegacyManages` 對應 `IsFollower`，判斷逐行照抄 `FollowerEnvironment.Owns`。plugin 的每幀分派也改用它。
  - `GetFollowerByProfileId` 拿到的是舊核心的隊友紀錄，用途只有傳送緩衝期與 PIT 指令（第 3、6 項）。現在只在 `PitFollowers` 裡用，RC178 換掉這三個方法即可。
- **第 8 項 純規則**：`WallBlocks` 複製到 `WalkPolicy.WallBlocks`。`WalkingLanePrecision` 與姿勢的 `Normalize`／`Crouched`／`QueryCapsule`／`Capture` 從 RC170 起就已經是 Core v2 自己的常數與規則，Core v2 只在註解裡提到舊的名稱。
- **第 9 項**：總開關 `PitFollowers.TraversalEnabled`。PIT 步態事實 `PitFollowers.NativeGaitHysteresis` 由 Core v2 自己照成員名稱檢查，不看版本，也不在編譯時參照 BigBrain。
- **第 11 項 資料型別**：`PlayerBreadcrumbNode`、`TraversalEpisodeMetadata` 從 RC172a 起就有 Core v2 自己的版本（`TrailPolicy`）。`NativeVaultParameters` 是直接讀 JSON。`VaultEvent` 屬於 Fika 橋接（第 7 項），RC178 一起搬。
- **QA 第 88 節**：
  - 除了 `V2Log` 與 `PitFollowers`，Core v2 不能再直接用舊核心的 Logger、事件寫入、`BossPlayers`、`BotTraversalSharedSettings`、入口與姿勢的純規則、步態 patch。
  - 兩份的牆判斷（864 組輸入）與步態契約（32 種組合）答案要相同，隊友判斷要逐行相同。
- **第 2 節的次數**：本文件原本寫第 1 項約 23 + 73 處，實際是 179 + 81 處（第一個數字原本算成了檔案數）。

## 3.2 RC178 做了什麼（2026-11-23）

這一步改成「Core v2 擁有，舊核心改呼叫 Core v2」：程式本體搬到 `CoreV2`，舊核心原本的類別名稱留下來當轉接（一行一個方法），所以舊核心約 250 個呼叫點一個都沒改。行為不變。

- **第 6 項 PIT 環境**：`CoreV2/Host/PitEnvironment.cs`。
  - `PitEnvironment`：外掛登記的提供者（PIT 指令、F12 穿越許可、傳送通知、手榴彈、生存威脅）、每局的隊友登記表（`FindFollowers`／`Lookup`／`GetAll`／`Clear`）。警告訊息與原本一字不差。
  - `PitFollowerRecord`（原 `BotFollowerPlayer`）：傳送緩衝期 1.25 秒、PIT 指令 0.20 秒的有效期。
  - `PitCommand`（原 `FollowerCommandType`，14 個指令，名稱與數字不變）；`PitCommandPolicy.IsKnown`（1～13 才算指令）。
  - `PitMedical`（原 `FollowerMedical`）；名稱規則在 `PitMedicalPolicy`，先看手上的東西、再看身體狀態，跟原本的順序一樣。
  - 舊核心：`FollowerEnvironment`、`BossPlayers`、`FollowerMedical` 改成轉接；`BotFollowerPlayer`、`FollowerCommandType` 改成兩個別名（`Core/LegacyAliases.cs`），移除舊核心時一起刪。
  - 留在舊核心的一行：傳送緩衝期結束時解除 BotMover 暫停，仍經過舊核心的移動寫入權限（已審核的呼叫點 `R1-5C974F062F72`，全專案只用一次）。寫入權限是第 4 項，RC179 搬，到時只改這一行。
- **第 3 項 傳送位置**：`CoreV2/Agent/SafeSpots.cs`。
  - `SafeSpots`：目的地附近的安全點、F4 集合點、自救錨點與緊急錨點、站立膠囊檢查、隊友與 AI 輔助碰撞體的排除、完整路徑檢查。拒絕時的 log 行跟原本一樣。
  - `SafeSpotPolicy`（純規則）：環的半徑與角度、膠囊尺寸、各種距離與取樣半徑。AI 輔助碰撞體只看名稱前綴，所有地圖通用（原本的註解寫了地圖名稱，已改成通用說法）。
  - 舊核心的 `FollowerSafeTeleport` 把 9 個找點與檢查的方法轉給 Core v2；它自己的傳送流程（`TryTeleportAtOrigin` 等）是舊核心專用的，留著。
- **第 7 項 Fika 同步**：`FollowerNativeVaultNetworkBridge.cs` 搬到 `CoreV2/Api`。公開的類別名稱、命名空間（`BotTraversal.Core`）、`VaultInjected` 事件與 `VaultEvent` 的 11 個欄位都不變，所以已經寫好的 Fika 轉接外掛不必改。錯誤訊息改走 `V2Log`。
- **第 10 項 更新順序**：`CoreV2/Host/BotUpdateHub.cs`。
  - plugin 每幀的隊友掃描改用 `PitEnvironment.FindFollowers`，逐個 Bot 的更新分派改用 `BotUpdateHub`；舊核心用原本的名稱 `BotOwnerUpdateHub` 訂閱（轉接）。
  - **沒有搬、而且到移除舊核心前都不搬的部分**（RC177 的文件說 RC178 會搬 session，這是錯的，在此更正）：
    - **JSONL session**（開檔、關檔、寫入執行緒）：一局一個檔，舊核心從幾百個地方寫進同一個 session。Core v2 只透過 `V2Log` 的兩行碰到它。舊核心移除時才搬，到時只改那兩行。
    - **黑盒快照** `RecordCoreV2FollowerSnapshot`：寫進同一個 session 的隊友快照序列，跟 session 一起留著。
    - **舊核心的生命週期** `Initialize`／`StartRaid`／`EndRaid`／`TickMainThread`／`Shutdown`：只要舊核心還在，plugin 就要呼叫它。
    - **`LeaderTrailNewestSequence`**：玩家足跡的序號由舊核心的學習器記錄，屬於第 12 項，RC180 搬。
    - **`ShouldSkipManualFixedUpdate`**：只在 F12 測試工具的診斷裡讀；它是防拉回 patch 的一部分，屬於第 5 項，RC179 搬。
- **QA 第 89 節**：
  - Core v2 不能再有任何檔案直接用 `FollowerEnvironment`、`FollowerMedical`、`FollowerSafeTeleport`、`BossPlayers`、`BotOwnerUpdateHub`，或提到舊的紀錄與指令型別。
  - 舊名稱的每個方法都要轉給 Core v2；搬過去的程式要保有原本的警告、時間與數字。
  - 指令 24 個數字、治療判斷 63 組輸入、集合點與目的地環 144 個角度、5 個種子，答案都要跟原本的規則相同。
  - Fika 橋接的公開介面不變；搬過去的程式裡沒有地圖名稱；`FollowerTraversalTestRuntime.cs` 沒有新增任何東西。
  - 指向舊位置的結構檢查照規則加註「RC178 migration」，沒有刪除。

## 3.3 目前進度（RC178 完成時）

- **第 2 節的 12 項**：完成 8 項（1、2、3、6、7、8、9、11）。第 10 項能搬的都搬了，剩下的部分跟第 5、12 項與移除舊核心綁在一起（見 3.2）。
- **還剩的搬移**：2 個 RC。
  - RC179：第 4、5 項，移動寫入權限與防拉回 patch。難度高，所有控制呼叫點都經過這裡，而且時序敏感。
  - RC180：第 12 項，玩家示範的學習。難度最高，沒有它就學不到新的路。
- **新發現、清單原本沒列的（第 13 項）**：Core v2 還有約 20 處在混合模式下詢問舊核心的狀態。例如：
  - 讓路資格與優先順序（`YieldEligibility`、`YieldPriorityOf`、`YieldLatchIgnored`、`IsInsideTraversalLane`）。
  - 看門狗與移動跟隨對舊核心隊友的處理（`Liveness*`、`IsCapability*`）。
  - 舊核心的探針與任務（`HasActiveTraversalProbe`、`ReadDiagnosticsV2Probe`／`Mission`、`CoreV2FollowerHasLegacyWork`、`LegacyTraversalOccupies`、`FollowerCrouchPose`）。

  大部分是「`v2 ? Core v2 自己的 : 問舊核心`」這種只在舊核心管隊友時才用的分支，移除舊核心時一起刪。RC179 會先逐一核對，哪些連 Core v2 自己的隊友也會用到，那些要先有 Core v2 的版本。
- **之後**：RC180 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC183）。

## 3.4 RC179 做了什麼（2026-11-23）

這一步跟 RC178 一樣是「Core v2 擁有，舊核心登記進來」，但方向更徹底：Core v2 定義介面，舊核心寫一個實作登記進去。Core v2 的程式裡不再出現舊的寫入權限、控制後端、控制點編號或防拉回規則的名稱。行為不變。

- **第 4 項 移動寫入權限**：`CoreV2/Host/MovementWriters.cs`。
  - `MovementWriters` 是 Core v2 唯一的一道門：讓路時的跟隨寫入（`TryEnterFollow`）、慣性延續的綁定寫入（`TryEnterBound`）、`Player.Move`（`TryCommitMove`）、目前的寫入者與世代（`PeekGeneration`）、停下 BotMover、設定移動速度、傳送緩衝期結束時解除 BotMover 暫停、PIT Follow 路徑的計數、由 BotMover 找到 Bot（照欄位與屬性名稱找，跟原本一樣）。
  - `MoverWriter`：8 種寫入者，數字跟舊的 `WriterDomain` 一樣，所以 log 讀起來不變。
  - `MovementWriterPolicy`（純規則）：慣性延續只在跟隨這一側寫（傳送、治療、戰鬥、不明時都不寫），原本寫在 `LocomotionCarry` 裡的條件，32 種組合答案相同。
  - 舊核心：`Core/LegacyMovementWriterSource.cs` 實作 Core v2 的介面，每個方法就是 Core v2 原本自己呼叫的那一行（同樣的世代、範圍與已審核的控制點 `R165-165A00000001`、`R165-165A00000002`、`R1-5C974F062F72`，每個仍只用一次）。plugin 在舊的寫入權限裝好之後把它登記進去。
  - 舊的寫入權限本體（`FollowerMovementWriterAuthority`，約 1150 行，與它的 patch）只服務舊核心自己的隊友，留在舊核心，移除時一起刪。到時 `MovementWriters` 沒有登記者，Core v2 就直接寫（跟 Core v2 自己的 agent 現在一樣）。
- **第 5 項 防拉回 patch**：`CoreV2/Agent/MoverPullBackGuard.cs`。
  - 五個 BotMover 的寫入點（每幀更新、定期重新貼回 NavMesh、移動回呼裡的貼回、NavMesh 投影、連結修正時直接寫身體）改由 Core v2 patch。目標照名稱找；找不到的那一個記一行警告、不攔，不看版本。
  - 規則（`MoverPullBackPolicy.Runs`）：Core v2 的 agent 擁有這個 mover 時不讓 BotMover 寫；否則才問舊核心（它自己的探針、交接期與傳送緩衝期）。舊核心的判斷會寫診斷事件，所以 Core v2 擁有時根本不問它，跟原本的順序一樣。
  - 出錯時照常放行，錯誤訊息與 10 秒一次的節流都跟原本一字不差；兩個連結寫入點回 `complete`；身體寫入的診斷與測試 Bot 的 NavMesh 連結計數都保留。
  - 舊核心：`Core/LegacyPullBackSource.cs` 把七個判斷與診斷轉給舊的 runtime；舊的五個 `FollowerTraversalTest*Patch` 類別刪除。F12 測試工具讀的 `ShouldSkipManualFixedUpdate` 改經過 `MoverPullBackGuard`。
- **第 13 項 盤點**（Core v2 程式裡還直接問舊核心 runtime 或 PIT 相容層的地方，RC179 時共 39 處）：

| 群組 | 呼叫 | Core v2 自己的隊友會用到嗎 | 處理 |
|---|---|---|---|
| A 讓路 | `YieldEligibility`（3）、`YieldPriorityOf`、`YieldLatchIgnored`、`IsInsideTraversalLane`（2） | **會**。每個隊友讓路前都問；裡面一半是 Core v2 的判斷（路線、PIT 指令、治療、戰鬥），一半是舊核心的探針、任務與恢復 | RC181：Core v2 自己的版本（純規則，只留 Core v2 會用到的條件） |
| B 玩家足跡與學習把關 | `LeaderTrailNewestSequence`（3）、`SnapshotLeaderTrail`、`SnapshotLeaderEpisodes`、`LeaderEpisodeHeld`、`LeaderEpisodeRecord`、`ClearLearningAuditHolds`、`SnapshotLearningAuditRecords`、`SetAsideLearnedWalkThroughs`、`HoldLearnedDropDowns` | **會**。Core v2 的跟隨就是沿這條足跡走 | RC180，跟第 12 項一起 |
| C PIT 相容層 | `LegacyPITCompatibility.Attached`／`SupportsOriginalFollowBridge`／`ContractStatus`／`StandaloneVersion`／`IsOriginalManualRegroupInProgress`、`LegacyOriginalPITFollowBridge.IsOriginalPITFollowCall` | **會**。判斷 PIT 有沒有掛上、F4 集合是否正在進行、是不是 PIT 自己的跟隨路徑 | RC181：照成員名稱找，不看版本（跟 PIT 指令的讀法一樣） |
| D 輸出 session | `WriteDiagnosticsV2Event`、`DiagnosticsV2WriterActive`、`DiagnosticsV2LocationId`、`DiagnosticsV2RaidGeneration` | **會** | 移除舊核心時（見 3.2，一局一個檔） |
| E 只給舊核心的隊友 | `TryGetLivenessMissionTarget`、`LivenessExemption`、`LivenessKick`、`LivenessTeleport`、`LivenessDescribe`、`IsCapabilityOrdinaryFollowEligible`、`IsCapabilityTraversalWorkAhead`（都是 `v2 ? Core v2 的 : 舊核心的`）、`LegacyTraversalOccupies`（只在混合模式）、`CoreV2FollowerHasLegacyWork`（2，切換時舊核心手上還有事）、`FollowerCrouchPose`（舊核心隊友的蹲姿保持）、`HasActiveTraversalProbe`（2）、`ReadDiagnosticsV2Probe`／`ReadDiagnosticsV2Mission`（3）與它們的兩個型別 | **不會**。Core v2 的隊友走另一個分支，或答案永遠是空的 | 移除舊核心時連同分支一起刪 |

- **QA 第 90 節**：
  - Core v2 的程式不能再出現舊的寫入權限、它的 patch、控制後端、`WriterDomain`、控制點編號或舊的防拉回規則。
  - 8 種寫入者的數字跟舊的相同；慣性延續的規則 32 種組合跟原本的條件相同。
  - 舊核心的兩個實作逐一轉給原本的呼叫；三個控制點各只用一次；plugin 裝 patch 與登記的順序。
  - 五個目標、找不到時不攔、出錯時的五句訊息、兩個 `complete`、診斷與測試計數都保留；`FollowerTraversalTest*Patch` 已刪除。
  - 這份盤點在文件裡；新程式沒有地圖名稱；`FollowerTraversalTestRuntime.cs` 沒有新增東西。

## 3.5 目前進度（RC179 完成時）

- **第 2 節的 12 項**：完成 10 項（1～9、11；第 10 項能搬的都搬了）。
- **還剩**：
  - **RC180**：第 12 項玩家示範的學習，加上第 13 項 B 群（足跡與學習把關）。難度最高，沒有它就學不到新的路。
  - **RC181**：第 13 項 A 群（讓路）與 C 群（PIT 相容層）改成 Core v2 自己的版本。
  - 第 13 項 D、E 群與第 10 項剩下的部分（session、黑盒快照、舊核心的生命週期）：在移除舊核心的那個 RC 一起處理。
- **之後**：RC181 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC184，比 RC178 時估的 RC183 晚一個，因為第 13 項 A、C 群要先有 Core v2 的版本）。

## 3.6 RC180 做了什麼（2026-11-23）

**新目標（使用者 2026-11-23）**：PIT Fireteam 不是必要條件。沒有安裝 PIT 時，其他 Bot 一樣要能學習、發佈與使用 link。新示範在沒有隊友時怎麼證明：選了「試用 link」（RC181）。

**分析：沒有 PIT 時卡在哪裡**

| 地方 | RC179 的行為 | 影響 |
|---|---|---|
| `BotTraversalPlugin.Update` | `followers.Count==0` 就 return，3 秒沒有隊友就結束這一局 | 沒有 PIT：舊錄製器、JSONL、Core v2 的發佈、所有代理都不會跑 |
| BigBrain | `FollowerCapabilityFollowGaitHost` 直接用 `CustomLogic` 型別，專案參照 `DrakiaXYZ-BigBrain.dll` | 沒有 BigBrain 時這個類別載入會失敗 |
| 學習的證明 | 舊核心的 nativeproven 要隊友原生成功；Core v2 的 candidates 只從隊友的足跡來 | 沒有隊友就沒有新的證明（RC181 的試用 link 處理） |
| F12 文字 | 測試工具說 link 與 FollowPlayer「需要 PIT 隊友」 | 已改 |

已經沒問題的：PIT 是軟相依（`BepInDependency` SoftDependency）、PIT 的成員都照名稱找、Core v2 在 0 隊友時可以 tick、救援邊本來就會寫進 candidates。

**RC180 改了什麼**

1. **這一局怎麼開始和結束**（`CoreV2/Host/RaidLifecycle.cs`，純規則 `RaidLifecyclePolicy`）：玩家活著、Traversal 開著、這台是 Fika 主機或沒裝 Fika，這一局就開始。玩家死掉或離開（`worldGone`）、關掉 Traversal、變成 Fika 用戶端時結束；換地圖就開始新的一局。隊友出現或消失都不會結束這一局（`noFollowersSustained` 拿掉了）。
2. **Fika 只有主機學習與發佈**：用戶端不跑這一局（以前因為用戶端看不到 BotOwner 隊友，所以也沒跑，現在改成明確的規則）。`IsServer` 照名稱讀，每 5 秒讀一次。
3. **不再參照 BigBrain**：PIT 的 `FollowAction` 是不是 BigBrain 的 logic，改成照基底型別的名稱判斷；它的 Bot 照成員名稱與型別找（`BotOwner` 屬性或欄位）。專案拿掉 `DrakiaXYZ-BigBrain` 參照；QA 檢查建好的 DLL 沒有參照任何其他 mod。
4. **F12 文字**：測試工具不再說需要 PIT 隊友。

**這一局實測的兩個問題也一起修了**（raid 20261123-214610）

- **一開始的 Climb 有 Bot 繞遠路**：玩家走上箱子（走、Climb、跳下）。Chris 在後面，之前抄近路切過玩家繞的一段，所以它的足跡游標還停在 50 個點之前，從游標量的足跡有 54.6 m，平地繞過去（44.2 m）比較短，就把它交回 PIT 一般跟隨，繞了 44 m。實際上它離這一步只有 8.6 m。現在足跡長度取兩者較短的：從游標量的、或從身體用 NavMesh 走到這一步的起點再加上這一步之後的足跡（`TrailPolicy.TrailWay`）。真的比較短的平地路（13.7／19.3 m）還是會走。
- **受傷的 Bot 補血時動畫卡住，之後所有 Traversal 都不執行**：Chris 雙腿中彈，拿出醫療品後，治療 mod 的急救每次都失敗（物品已經在手上），手上一直是醫療控制器到這一局結束；PIT 照樣帶著它跑了好幾分鐘（100 m 以上，還被傳送），但 BT 一直當它「治療中」，從 189 s 到結束沒有再跑任何足跡步驟。動畫卡住是治療 mod 那邊的問題（LogOutput 有 24 次 `Failed to set in hands med item`），不是 BT。BT 這邊的修正：手上的醫療控制器維持 12 秒以上、而且身體從開始的地方被移動 3 m 以上，就不再當作治療中（`PitFollowerPolicy.MedicalStale`，記一次 `v2.pit.medicalStale`）。站著治療多久都還是治療中；手上換過新的醫療品就重新計算。

**PIT Fireteam 1.1.3**：只改了隊友生成（不再 8 秒逾時，會一直等到隊友真的生成；上一局 Knight 的 `Follower registration timed out` 就是這個）和手勢選單的位置。BT 用到的成員都沒有變，不用改。隊友可能比較晚才註冊，BT 本來就每 0.12 秒重找一次隊友，RC180 之後這一局也不用等隊友才開始。

## 3.7 目前進度（RC180 完成時）

- **第 2 節的 12 項**：完成 10 項（1～9、11；第 10 項能搬的都搬了）。
- **PIT 非必要**：RC180 完成基礎（這一局、Fika 主機、BigBrain）。新示範沒有隊友時的證明在 RC181（試用 link）。
- **還剩**：RC181 試用 link；RC182 第 12 項與 13 B；RC183 第 13 A、13 C；第 13 項 D、E 群與第 10 項剩下的部分在移除舊核心的 RC 一起處理。
- **之後**：RC183 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC186）。

## 3.8 RC181 做了什麼（2026-11-23）

**這一局實測的兩個問題**（raid 20261123-225612，RC180、PIT 1.1.3、4 隻隊友、Fika 主機）

- **0 條 link 發佈（RC180 造成的）**：82 條全部 `selfCheckFailed`。RC180 讓這一局在玩家一活著就開始，那時候遊戲本身還沒開始，NavMesh 也還沒載完：指紋 241735 個頂點，上一局（從第一隻 PIT 隊友出現才開始，那時遊戲已經開始）是 280753。驗證器對著不完整的 NavMesh 檢查，37 條端點不在 NavMesh 上、3 條重新對齊、7 條降級，發佈時的自我檢查全部失敗。這一局 Bot 還是有跨過去，靠的是足跡的臨時 link（Walk 34、Drop 10、Vault／Climb 7）。
  - 修正 1：遊戲本身開始（EFT 的 `AbstractGame.Status == Started`）才開始這一局（`RaidLifecyclePolicy.Starts` 多一個 `gameStarted`；狀態讀不到時當作已開始，保持 RC180 的行為）。照型別名稱讀，不寫死版本。
  - 修正 2：第一次掃描代理之後先進 `Settling`，每 3 秒重讀一次 NavMesh 指紋，跟上一次一樣才開始驗證；30 秒還在變就照現在的狀態驗證（`RaidLifecyclePolicy.NavMeshSettle`、`NavMeshWatch.Retake`，log `v2.navmesh` phase `settle`）。
  - 留下的影響：這一局已經把不完整的指紋寫進 `bigmap.navmesh.json`，有 3 條被重新對齊或降級。下一局完整的 NavMesh 會被當成「改變了」，重新驗證這些邊；被降級的邊要重新證明（試用 link 會讓這件事變快）。資料檔不用手動改。
- **Bot 補血後沒有繼續走 link，繞遠路**：Chris 在 347.6 s 開始治療，359.6 s 治療中的判斷因為 `medicalStale` 結束（握著醫療控制器 12 秒、身體移動 4.9 m；LogOutput 有 2 次 `Failed to set in hands med item`）。接著它該走的足跡步驟在 359.6 s 和 361.1 s 各被代理拒絕一次，拒絕的原因都是它自己的 AI 還在控制（`ownAiAssignRefused` 增加），兩次之間只隔幾十毫秒的判斷就用完了「兩次」，BT 放棄這一步，PIT 一般跟隨走了 233 m 的平地路（足跡只要 46 m）。472.4 s 的 Knight 也一樣（正常治療 10.6 s 之後馬上被拒絕）。
  - 修正：代理拒絕時記下原因（`LastAssignRefusal`：`ownAi`、`notIdle`、`finishing`、`suspended`、`noStep`）。只有「自己的 AI 還在控制」這個原因，這一步會繼續保留最多 20 秒，等 AI 放手再交給代理（`PitFollowerPolicy.RefusalWaits`），不算失敗次數；log `v2.pit.ownAiWait`（start 時記 AI logic 的名稱，end 記 taken／givenUp／hold／released）。其他原因照舊。

**RC181 試用 link（PIT 非必要的第二步）**

- 低於該類最低證明次數（Walk 1、Drop／Vault／Climb 2、Jump 3）、但其他把關都通過的邊，以「試用 link」發佈（`TrialLinkPolicy`、`TrialLinks`）。任何 Bot 自然跨成功就是一次證明（outcome ledger）。
- 舊版本記下的成功跨越也算證明（以前換版本就重新算）。證明次數到了就是正式 link。
- 試用 link 被 Bot 跨失敗或只跨一半：這一局馬上從 NavMesh 拿掉（只拿掉這一條，`PrivateLinkPublisher.Withdraw`，log `link.revoke` scope `one`），記 `v2.trial`。
- 跨局累積失敗 2 次（舊核心的失敗 + ledger 裡所有沒成功的嘗試）就不再試用（`trialFailedTwice`），等玩家示範或 Bot 成功讓它變成正式 link。
- 救援邊（代理自己的零次嘗試）不會變成試用 link，仍然是 `tooFewNativeSuccesses`。
- 試用 link 跟正式 link 用同一個 NavMesh 區域，所以 PIT 隊友也可以走（原本計畫只給一般 Bot）。隊友失敗一樣會把它拿掉，所以風險跟一般 Bot 一樣。
- F12「07」沒有 PIT 時的預設：維持 `AllNonPit`。
- log：`link.publish` 多 `trial`（published、crossed、failed、withdrawn、ledgerKeys），每條邊的報告多 `trial`、`prior`。

**驗收（下一局）**：`v2.navmesh` phase `settle` 出現且 verdict `settled`；`link.publish` 的 published 回到正常（不是 0）；有 `trial.published`；有 `v2.trial` 的 crossed；治療後如果有 `v2.pit.ownAiWait`，多數是 `taken`。另外請測一局**沒有 PIT** 的 raid（RC180 起的目標，還沒實測）。

## 3.9 目前進度（RC181 完成時）

- **第 2 節的 12 項**：完成 10 項（1～9、11；第 10 項能搬的都搬了）。
- **PIT 非必要**：RC180 基礎、RC181 試用 link 完成。還沒有實測沒有 PIT 的一局。
- **還剩**：RC182 第 12 項與 13 B（Core v2 自己記錄玩家示範）；RC183 第 13 A、13 C；第 13 項 D、E 群與第 10 項剩下的部分在移除舊核心的 RC 一起處理。
- **之後**：RC183 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC186）。

## 3.10 RC182 做了什麼（2026-11-24）

**這一版之前的實測**（RC181，bigmap，各一局）

- **有 PIT**（raid 20261124-101708，7.4 分鐘，4 隻隊友）：
  - 132 條 link 發佈，自我檢查失敗 0；其中 28 條是試用 link。NavMesh 3 秒就穩定（`settled`）。
  - 102 次跨越全部成功，其中試用 link 5 次。卡住 0 次，看門狗 0 次。
  - Chris 在 466 s 被自己的 AI（找掩體）拒絕，RC181 的等待保留這一步，7.9 秒後交給代理並跨過。
  - Chris 靜止 5.7 %，大多是 450～459 s 治療中站著。
- **沒有 PIT**（raid 20261124-103519，2.5 分鐘）：
  - 這一局照常開始，132 條 link 發佈，其中 26 條試用。
  - F12 測試 Bot 跟隨玩家跨越 7 次全部成功，Core v2 的 candidates 從 89 增加到 92。
  - 一般 Bot 這局沒有走到 link 附近，所以沒有跨越。
- **兩局都多一個 30 秒的 JSONL（`-g2`）**：
  - 原因：舊核心 runtime 每幀都在跑，它的自我修復在玩家一活著（遊戲還沒開始）時就開了一局自己的。RC181 的「遊戲開始」規則再開真正的一局時，用 `newRaid` 把它結束。
  - 修正：舊核心 runtime 只在 BT 的這一局裡才跑（`if(active)`）。

**使用者的問題：示範的 link 要到下一局才發佈嗎？**

RC181 以前是：玩家的示範由舊核心的學習器寫進 `Data/Learning`，Core v2 在下一局開始時匯入、驗證、發佈。這一局裡只有跟著玩家足跡的隊友（PIT 隊友、F12 測試 Bot）會用臨時 edge 跟過去，一般 Bot 要等下一局。

**RC182 改了什麼**

1. **示範的當下就發佈**（`CoreV2/Host/LiveDemonstrations.cs`，純規則 `LiveDemoPolicy`）：
   - 每秒讀一次玩家的新示範。
   - 登記 3 秒後讀取，等學習器的紀錄和學習把關。被把關擋下的不發佈（`held`）；15 秒還沒有紀錄就放棄（`noRecord`）。
   - 建 edge 的步驟跟開局匯入時一樣：紀錄、兩端、這次跨越的足跡與姿勢，經過同一個匯入器、`EdgeValidator`（學習把關、兩端在 NavMesh 上、起跑點與落地點、NavMesh 本來就走得過去）與發佈把關。
   - 通過就馬上發佈成私有 link。還沒有 Bot 跨過，所以是試用 link（RC181）：一般 Bot 跨失敗就拿掉。
   - 同一個地方已經有發佈的 link 就不重複發佈（`alreadyPublished`）。
   - 編號從 800001 開始，一局最多 60 條。log `v2.demo.live`，結束時 `v2.demo.summary`。
2. **第 12 項：Core v2 自己記下玩家的示範**：
   - 同一個示範寫進 Core v2 自己的 candidates（`Data/CoreV2/{map}.candidates.json`，`Demonstrated` 次數，不算證明）。
   - 下一局就算沒有舊核心寫的 `Data/Learning`，也會從這裡匯入，以試用 link 發佈。Bot 跨成功才算證明。
   - `Data/Learning` 仍然只讀。
3. **舊核心 runtime 只在這一局裡跑**（上面的 `-g2` 問題）。

**還沒搬的：第 13 項 B 群（擷取）改到 RC184**

- 示範本身的偵測（玩家的足跡、每次 Vault／Climb／Jump／Drop／WalkThrough 的登記與原生參數、學習把關的保留）還是舊核心的學習器在做，Core v2 透過唯讀的橋讀取（`SnapshotLeaderTrail`、`SnapshotLeaderEpisodes`、`LeaderEpisodeRecord`、`LeaderEpisodeHeld`）。
- 這部分在舊核心 7.5 萬行的 runtime 裡有 4 個登記點，要搬就要整組一起換，所以另外做一個 RC（RC184）。
- 移除舊核心最快 RC187。

**驗收（下一局，有沒有 PIT 都可以）**：
- 示範一條以前沒走過的 Vault 或 WalkThrough：幾秒後有 `v2.demo.live` outcome `published`、`trial` true。
- 附近的一般 Bot 走它時有 `v2.trial` crossed。
- 結束時 `v2.demo.summary` 的 stored > 0。
- 下一局開始時它從 candidates 匯入。
- 沒有 `-g2` 的 30 秒 JSONL。

## 3.11 目前進度（RC182 完成時）

- **第 2 節的 12 項**：完成 10 項，第 12 項的「寫入」完成（Core v2 自己記錄、當下發佈），「擷取」跟第 13 項 B 群一起在 RC184。
- **PIT 非必要**：RC180 基礎、RC181 試用 link、RC182 示範當下發佈完成；沒有 PIT 的一局已實測（RC181）。
- **還剩**：
  - RC183：第 13 項 A、C 群。
  - RC184：第 13 項 B 群與第 12 項的擷取（Core v2 自己的足跡與示範偵測）。
  - 第 13 項 D、E 群與第 10 項剩下的部分，在移除舊核心的 RC 一起處理。
- **之後**：RC184 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC187）。

## 3.12 RC183 做了什麼（2026-11-24）

**起因**：raid 20261124-114345（bigmap，3.8 分鐘，沒有 PIT 隊友，1 隻 F12 測試 Bot）。使用者回報：「Tagilla 還是只走舊的 link，沒有走我剛示範的。」

**分析結果**
- **遊戲裡裝的是 RC181 的 DLL**（log 的 session.header：1.0.1+RC181.SPT416，SHA `3C02B52E…`，11-23 23:21）。RC182 的「示範當下發佈」根本沒有執行；這一局也還有 30 秒的 `-g2` JSONL（20261124-114248），也是 RC181 才有的問題。
- **示範的內容**：3 次「爬上一道約 1.2 m 的牆、再從牆頂跳下」（303.7 秒、360.5 秒、399.1 秒；第 3 次是第 2 次的反方向）。牆頂不在 NavMesh 上。
- **舊核心的學習器已經滿了**：每次示範都記一筆 `capabilityLearningCapacityDeferred`（294 筆，超過上限 256，剩下的都受保護），`persistentLearningChanged:false`；結束時存檔仍是 294 筆。
  - 所以這些示範**從來沒有寫進 `Data/Learning`**，RC181 的下一局也不會發佈。
  - 從 11-22 起每一局 bigmap 都是這樣。這段時間能留下來的示範，只有隊友或 F12 測試 Bot 跟著跨過、記進 Core v2 candidates 的那些。
  - RC182 起 Core v2 自己記錄每一條示範（`demonstrated`），不受舊核心上限影響。
- **就算裝了 RC182 也只會發佈一部分**：
  - 第 1、3 次的 Climb 落地點記成牆後的地面，兩端都在 NavMesh 上，可以單獨進驗證器。
  - 第 2 次的 Climb 終點在牆頂（`exitOffNavMesh`），接著的跳下起點也在牆頂（`entryOffNavMesh`），兩條都被拒絕。
  - 開局時的 leg chain（RC175a）會把這種「爬上 + 跳下」合成一條 link，但 RC182 的當下發佈是一條一條處理，所以要等下一局。
- **Tagilla 走的 #35、#26** 是同一道牆上、以前示範過的 Climb（牆的兩邊都在 NavMesh 上）。這一局能用的只有它們，所以它只走這兩條。

**修正**
- `LiveDemonstrations`：沒通過驗證的示範先留著當「腿」（一局最多 60 條）。之後每來一條，就用 `LegChainPolicy.Build` 找出新的 leg chain，用跟開局相同的 `CoreV2Host.ReadyLegChain` 驗證並準備每一條腿的起跑點與落地點，然後馬上發佈（試用 link）。
- `CoreV2Host.BuildLegChains` 的準備步驟抽成 `ReadyLegChain`，開局跟當下共用同一份。
- log：`v2.demo.live` 多了 `chain` 和 `legs`；`v2.demo.summary` 多了 `chains` 和 `legsKept`。分析器的 RC183 段落會指出「舊核心學習器已滿」與「DLL 比 RC182 舊」。
- QA 第 94 節。

**計畫調整**
- 第 13 項 A、C 群移到 RC184，B 群與第 12 項的擷取移到 RC185。

## 3.13 目前進度（RC183 完成時）

- **第 2 節的 12 項**：完成 10 項，第 12 項的「寫入」完成，「擷取」跟第 13 項 B 群一起在 RC185。
- **還剩**：
  - RC184：第 13 項 A、C 群。
  - RC185：第 13 項 B 群與第 12 項的擷取。
  - 第 13 項 D、E 群與第 10 項剩下的部分在移除舊核心的 RC 一起處理。
- **之後**：RC185 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC188）。

## 3.14 RC184 做了什麼（2026-11-24）

**起因**：raid 20261124-130754（bigmap，6.8 分鐘，裝了 RC183，PIT 1.1.3 有裝但沒有帶隊友，1 隻 F12 測試 Bot）。使用者說「看起來都正常」，要求完整分析後接著做 RC184。

**分析結果**
- 正常的部分：
  - 133 條 link 發佈（試用 29），NavMesh 3 秒就穩定。
  - 每局只有一個 JSONL。
  - 14 條示範全部在當下讀到；2 條 Vault 當下發佈成試用 link（#800006、#800008），測試 Bot 都跨過了（`v2.trial` crossed）。
  - LogOutput.log 沒有 Bot Traversal 的錯誤。
- **問題 1：當下的 leg chain 是 0 條。**
  - 3 次「爬上箱頂再跳下」，Climb 都因為終點在箱頂被拒（`exitOffNavMesh`），這是預期的。
  - 但接著的跳下全部是 `held`，所以沒有成為腿，也就合不成 chain。
  - 原因：舊核心的學習器在跳下的頂端不在 NavMesh 上時，會把這筆 DropDown 設成 `Disabled`（`credibleTop` 為 false）。`LeaderEpisodeHeld` 把「學習把關擱置」「本局反證」「學習器自己 Disabled」三種都當成擱置。
  - 但「頂端不在 NavMesh 上」正是它能當 chain 第二條腿的原因。
- **問題 2：這一局自己的 `v2.demo.summary` 全是 0。**
  - 檔案裡只有開局的兩筆（`raidReset`、`raidStart`）。
  - 局末的那一筆寫在 `CoreV2Host.Shutdown`，但那時診斷檔已經關了，所以沒寫進去。分析器因此讀到開局的 0。
- 其他：
  - 1 條 Vault `selfCheckFailed`：發佈後的自我檢查路徑沒走這條 link。同一處反方向的示範是 `nativeAlreadyConnected`（原生路 5.9 m ≤ 5.9 m），所以這是剛好在原生路長度邊界上的情況，不是錯誤。
  - 舊核心學習器仍然是滿的（7 次 `capabilityLearningCapacityDeferred`）。Core v2 的 candidates 照常記下（stored created）。

**修正**
- **當下的 leg chain**
  - 新增 `LeaderEpisodeHoldReason`，回傳 `audit`、`disproof` 或 `disabled`；`LeaderEpisodeHeld` 改成它不是 null 時為真。TrailHost 的跟隨不受影響。
  - `LiveDemonstrations` 改看擱置的原因：
    - `disabled`（學習器自己停用的）不再擋下示範，而是當腿讀進來（`LiveDemoPolicy.LegOnly`）。就算它單獨能通過驗證，也不會單獨發佈，原因記成 `legOnly`。
    - 學習把關（`audit`）和本局反證（`disproof`）照舊擋下（`held`）。
  - log：`v2.demo.live` 多了 `hold`；`v2.demo.summary` 多了 `legOnly`。
- **局末的示範總結**：`CoreV2Host.DemoSummary` 在診斷檔關閉前（`DiagnosticsSession.OnDiagnosticsStopping`）也寫一次 `v2.demo.summary`，原因是 `diagnosticsStopping:…`。分析器讀最後一筆。
- **第 13 項 A 群：讓路的判斷**（`CoreV2/Crowd/YieldReadiness.cs`）
  - `YieldController` 改問 `YieldReadiness`。
  - 對 Core v2 自己的隊友，`YieldReadiness` 自己回答四個問題：可不可以讓路、路權多高、是不是越過了舊核心的恢復鎖、這個點在不在 link 的通道裡。
  - 純規則 `YieldReadinessPolicy`：
    - 順序照舊核心，只拿掉只屬於舊核心隊友的條件（探針、路線任務、入口排隊、舊的恢復）。
    - 檢查依序是：活著、著地（0.6 秒寬限）、不在 Core v2 的路線或 agent 跨越中、不在傳送、不在戰鬥、沒在治療或用手、狀態沒被覆寫、已登記、沒有 Hold 以外的 PIT 指令（Hold 可以挪 0.5 m）。
    - 路權依序是：跨越中、守著 link 或路線、移動中、靜止。
    - 通道的範圍是 agent 手上那條 link 的入口前 2.5 m 到出口後 1 m，左右 0.9 m（跟舊的一樣）。
  - 由舊核心管的隊友（F12「11」None／EveryOther）仍然問舊核心，直到舊核心移除。
  - `v2.agent.summary` 的 `rc184` 記下兩邊各回答了幾次。
- **第 13 項 C 群：PIT 相容層**（`CoreV2/Host/PitContract.cs`）
  - 找 PIT 的方式：用 BepInEx 的 plugin id（`xyz.pit.fireteam`）。找不到 instance 時，改找有 PIT 隊友登錄型別的 assembly。**不看版本，也不看 assembly 名稱。**
  - 版本只寫進 log。缺少的成員會寫在狀態裡（`contractMissing:…`）。
  - 搬到 Core v2 的部分：
    - PIT 指令讀取（`PitEnvironment` 的 command provider）
    - F4 掛勾（PIT 自己的 manual regroup 方法的進入與 finalizer）
    - F4 放開時的補送
    - F4 的按鍵診斷
    - 「這是不是 PIT 自己的跟隨路徑」的堆疊檢查
  - `LegacyPITCompatibility` 只保留內建 traversal 的 PIT V475 交接。V475 接上時會通知 Core v2（`NoteEmbeddedHandoff`），其餘屬性轉給 `PitContract`，舊核心的呼叫點不變。
  - `LegacyOriginalPITFollowBridge.IsOriginalPITFollowCall` 轉給 `PitContract.IsPitFollowCall(3)`。
  - Core v2 的 `PitFollowers`、`TeleportGuard`、`TestBotMotionGuard`、`DiagnosticsSession` 改讀 `PitContract`。`adapter.status` 多了 `manualRegroup`。
- QA 第 95 節。舊的 pin 以「RC184 migration」註記改寫，沒有刪除：
  - RC169 的 7 處
  - CorridorIntegrity 的 Test-Ingress 3 處、Test-FaultDetection 3 處

## 3.15 目前進度（RC184 完成時）

- **第 2 節的 12 項**：完成 10 項，第 12 項的「寫入」完成，「擷取」跟第 13 項 B 群一起在 RC185。
- **第 13 項**：A、C 群完成。Core v2 只在舊核心自己的隊友身上才問舊核心，這部分跟 E 群一樣，移除舊核心時一起刪。
- **還剩**：
  - RC185：第 13 項 B 群與第 12 項的擷取。
  - 第 13 項 D、E 群與第 10 項剩下的部分，在移除舊核心的 RC 一起處理。
- **之後**：RC185 完成後，連續 2 個 RC 沒有「需要切回舊核心」的回報，再做移除舊核心的 RC（最快 RC188）。

## 3.16 RC185 做了什麼（2026-11-24）

**起因**：raid 20261124-144058（bigmap，4.4 分鐘，裝了 RC184，PIT 1.1.3 帶 4 隻隊友，Fika 主機）。使用者要求完整分析後看看有沒有問題，然後接著做 RC185。

**分析結果**
- 正常的部分：
  - 135 條 link 發佈。隊友在 link 上 21 次跨越全部成功，卡住 0、看門狗傳送 0。
  - 7 條示範都在當下讀到：3 條當下發佈成試用 link（#800001 WalkThrough、#800002 Vault、#800005 爬上去再跳下的 chain），2 條本來就發佈了。
  - RC184 的 `legOnly` 有作用：學習器停用的跳下當成腿讀進來，合成 #800005。
  - 讓路由 Core v2 回答 16610 次；PIT 契約是 `active`，4 次 F4 集合都接到。
  - 局末的 `v2.demo.summary` 有寫進這一局的檔案（`diagnosticsStopping`）。
  - LogOutput.log 沒有 Bot Traversal 的錯誤。
- **問題 1：舊核心被問了 1 次讓路。**
  - RC184 的 `YieldReadiness` 用「是不是 Core v2 的隊友」決定由誰回答。PIT 隊友死掉後就不在 Core v2 的隊友名單裡，於是改問舊核心。
  - 這次答案沒有錯，但舊核心移除後這條路就斷了。
  - 修正：舊核心沒有在管的 Bot 一律由 Core v2 回答（`!PitFollowers.LegacyManages(bot)`）。
- **問題 2：分析器報了 1 次 0.54 m 的回退。**
  - 那是一次從 LeadIn 階段開始的 Vault，照設計先走回助跑起點。
  - 分析器改成跟 Jump 的助跑一樣另外計（「Vault / Climb lead-ins walked back (by design)」），不算回退。
- 其他：
  - Follow KPI 最高 9.7%，開局約 500 ms 的一幀：都是長期已知、已接受的。
  - 舊核心的學習器仍然是滿的（3 次）。Core v2 的 candidates 照常記下。

**Core v2 自己記錄玩家（第 13 項 B 群與第 12 項的擷取）**
- **`LeaderRecorder`**（`src/CoreV2/Follow`）是 Core v2 自己的記錄器：
  - **足跡**：
    - 每幀讀玩家的狀態名稱（`CurrentStateName`），不掛勾，也不看版本。
    - 足跡點照舊學習器的規則記：距離、時間、轉向、姿勢改變。
    - 一幀移動超過 6 m 當成傳送，正在記的示範取消。
  - **示範的偵測**：
    - 涵蓋 Vault、Climb（遊戲自己的 ClimbOver／ClimbUp 狀態）、Jump、從高處掉下（DropDown），以及走在 NavMesh 外的 WalkThrough（含蹲姿段）。
    - 每一種依序檢查：
      1. 動作合不合理。
      2. NavMesh 自己走不走得到：走得到就是捷徑，不收。
      3. 學習把關（`LearningAudit.Judge`）。
  - **Vault 的原生參數**：
    - 直接讀遊戲自己的 vault API（`IVaultingParameters`、`GetVaultingStrategy`、障礙物高度與長度等），全部包在 try/catch 裡。
    - 障礙物用 raycast 量。
  - **登記**：
    - chain：2.25 s、5.5 m 內接著的動作算同一串。
    - 入口與出口錨點。
    - 等落地站穩：一般 1.5 s；Climb 與往上 0.55 m 以上的 Jump 是 2.25 s。
    - `Disabled`：頂端不在 NavMesh 上的跳下，以及沒站穩的往上跳。
  - **記錄的欄位**跟舊學習器一樣（Kind、RawStart、RawEnd、TraversalDuration、RequiredPose、ApproachSpeed／Mode、Disabled、PlayerValidated、ApproachDirection、CorridorSamples）。所以 TrailHost、LiveDemonstrations、CandidateBook 都不用改。
  - **純規則**在 `CapturePolicy`，數值跟舊學習器相同，QA 逐一比對。
- **`LeaderCapture`** 是 Core v2 讀玩家示範的唯一入口。
  - TrailHost、LiveDemonstrations、PitTrailDriver 和測試 Bot 都改讀它。
  - 它們不再直接呼叫舊核心的 `LeaderTrailNewestSequence`、`SnapshotLeaderTrail`、`SnapshotLeaderEpisodes`、`LeaderEpisodeRecord`、`LeaderEpisodeHoldReason`。
- **F12「13 示範擷取」**（每局開始時讀一次）：
  - `CoreV2`（預設）：用 Core v2 自己的記錄。
  - `Legacy`：改讀舊核心的學習器，跟 RC184 一樣。
  - 沒有舊核心時一律用 Core v2。
- **`v2.capture.parity`**：舊學習器還在時，每條示範 4 秒後跟舊學習器的記錄比對（同一類動作、起點與終點相近），記成 matched、coreOnly 或 legacyOnly。這是移除前的對照，用來確認兩邊記到的一樣。
- **log**：
  - 新事件：`v2.capture.source`、`v2.capture.episode`、`v2.capture.settle`、`v2.capture.rejected`、`v2.capture.parity`。
  - `v2.demo.summary` 多了 `capture`。
  - 分析器多了「RC185 Demonstration capture」一節。
- **學習把關（`LearningAudit`）**：
  - 開局時同一份 `nativeproven.json` 只讀一次，匯入和把關共用（`learning.audit` 的 `recordsFrom: import`）。匯入沒讀到時，把關自己讀檔（`file`）。`Data/Learning` 仍然只讀。
  - 擱置的地方由 Core v2 自己記下（`HoldAt`）：
    - 同一處的 DropDown 回 `audit`。
    - 同一處的 WalkThrough（任一方向）回 `disproof`。
    - 用位置比對，不需要舊學習器的編號。
  - 舊核心自己的隊友要的擱置經過 `LearningHolds`（介面 `ILegacyLearningHolds`）。
- **轉接器**（跟 RC179 的移動寫入同一種做法）：
  - `LegacyLeaderSource`、`LegacyLearningHoldSource` 放在 `src/Core`，由 plugin 註冊。
  - Core v2 的程式不再直接叫舊核心的這幾個方法。
- **驗證：QA 第 96 節**：
  - 規則，以及數值跟舊學習器一致。
  - Core v2 沒有任何檔案再叫第 13 項 B 群的方法。
  - 各個讀取點、轉接器、plugin 的註冊與每幀呼叫、F12。
  - 匯入與把關、記錄的欄位、讓路的修正。
  - 分析器、文件、沒有地圖名稱。
- 舊的 pin 以「RC185 migration」註記改寫，沒有刪除：
  - RC169 的 6 處，加上舊核心呼叫點的普查。
  - Test-Ingress 的版本字串 2 處。

## 3.17 目前進度（RC185 完成時）

- **第 2 節的 12 項**：完成 11 項，第 12 項的「擷取」也完成了。
  - 第 10 項的足跡序號已經改讀 `LeaderCapture`。
  - 第 10 項剩下的部分（session、黑盒快照、舊核心的生命週期）在移除舊核心時處理。
- **第 13 項**：A、B、C 群完成。
  - 舊學習器只在兩種情況被讀：F12「13」選 `Legacy`，以及 `v2.capture.parity` 的比對。
  - 舊核心自己的隊友要的擱置經過 `LearningHolds`。
  - 這些都跟 E 群一樣，移除舊核心時一起刪。
- **還剩**：第 13 項 D、E 群與第 10 項剩下的部分，在移除舊核心的 RC 一起處理。
- **之後**：
  - RC186、RC187 是觀察期，看實機有沒有「需要切回舊核心」的回報。F12「11」切回舊核心、F12「13」切回 `Legacy` 都算。
  - 連續 2 個 RC 沒有這種回報，就做移除舊核心的 RC（最快 RC188）。

## 3.18 RC186 做了什麼（2026-11-24）

**起因**：raid 20261124-163528（bigmap，10.9 分鐘，裝了 RC185，PIT 帶 4 隻隊友，Fika 主機）。使用者回報兩件事：
- 雙木板的 WalkThrough：某一個方向，隊友會繞遠路到它的入口才走。
- 小門的 WalkThrough：兩個方向隊友都不走，但 Tagilla 會正常走。

**分析結果**
- 正常的部分：Follow KPI 1.2～2.3%，卡住 0；3 條示範當下發佈成試用 link；讓路由 Core v2 回答 31446 次，舊核心 0 次。
- **問題 1（小門）：RC185 的記錄器沒有「走過已知 WalkThrough」的偵測。**
  - 小門兩邊都在 NavMesh 上，穿過去只有 0.4 m，所以不會開始新的 walk 示範。
  - 舊學習器會把每次穿過登記成「已知 WalkThrough 的路線事實」（這局約 8 次）；RC185 改由 Core v2 自己記錄後，這部分沒有搬過來。
  - 隊友的足跡上因此沒有欠著的步驟，只能走一般 NavMesh 繞路（`v2.trail.onMeshDetour`：一般路徑 97 m，對上 0.4 m 的一步）。
  - Tagilla 是一般 Bot，直接用已發佈的 link 規劃路徑，不靠玩家的示範，所以不受影響。
  - 這是 RC185 造成的退步：F12「13」選 `Legacy` 就不會發生。
- **問題 2（雙木板）：chain 頭沒有檢查玩家有沒有離開。**
  - 玩家在 354 s 走木板上去（episode 8）。90 個足跡點之前，玩家才從木板走下來（episode 7），終點剛好是 episode 8 的起點。
  - `ChainHead` 只看位置相接，就把 episode 7 當成 episode 8 的 chain 頭。
  - 隊友於是先繞約 60 m 到木板上面，再從上面走下來（#199），而不是直接從下面走上去（#198）。
- **比對的雜訊**：parity 是 matched 19、Core v2 only 1、legacy only 41。
  - legacy only 裡 37 條是 WalkThrough：小門的已知穿越，加上舊學習器對同一段木板同時登記的好幾條重疊紀錄。
  - 另外 3 條 PhysicalCorridor 是舊核心的隊友自己補足跡缺口產生的，不是玩家的示範。

**修正（都是一般規則，不寫地圖或物件名稱）**
- **已知 Walk link 的穿越**（`LeaderRecorder.KnownWalk`／`KnownEntry`／`RegisterKnown`，規則在 `CapturePolicy.KnownCrossing`）：
  - 沒有 walk、vault、jump、drop 正在進行時，每個足跡點都檢查玩家是不是剛穿過 Core v2 自己已發佈的 WalkThrough link（啟用中、不是腿 chain）。
  - 兩個方向都檢查。先用 link 的兩端，再用原始示範的兩端（舊學習器用的是這個；小門 8 次裡只看 link 兩端只抓到 6 次）。
  - 數字沿用舊學習器：入口 1.55 m、出口 1.85 m（反方向對調）、超過出口 0.45 m、離線 1.25 m、高差 0.85 m、0.7 s 內。
  - 通過同一個學習把關（`Intake`），保留走過的路線，登記在 link 自己的兩端，所以足跡找得到已發佈的 link。
  - 同一段已經登記過就不再登記。事件 `v2.capture.episode` 多了 `known`（link 編號）與 `knownWay`（forward／reverse）。
- **chain 頭**（`TrailPolicy.LeftBetween`，`TrailHost` 傳入足跡）：
  - 前一步只有在玩家一直留在那裡時才是 chain 頭。
  - 兩步之間有任何一個足跡點落在一般 NavMesh 上、著地、離兩步都超過 2 m，或者那一段足跡已經不在了，就不是。
  - 箱子上兩次 Climb 之間玩家站在 NavMesh 外，所以箱子照舊保留 chain 頭（RC172a2 的測試不變）。
- **比對**（`LeaderCapture`）：
  - 舊的 PhysicalCorridor 另外計成 `legacyBackfill`，不算進比對。
  - 同一類、5 s 內、有一端相距 1.5 m 內的舊紀錄算 `covered`，不算 legacy only。
- **分析器**：新增「RC186 Known Walk links crossed by the player, chain heads」一節；parity 一行加上 covered 與 backfill。
- **測試**：RC169 第 97 節。

## 3.19 目前進度（RC186 完成時）

- 第 2 節的 12 項與第 13 項的狀態跟 3.17 一樣，沒有新增項目。
- **觀察期重新開始**：
  - 這一局的小門問題，F12「13」切回 `Legacy` 就不會發生，照 3.17 的規則算是「需要切回舊核心」的回報。
  - RC186 修好之後重新計：RC187、RC188 是觀察期，連續 2 個 RC 沒有這種回報，才做移除舊核心的 RC（最快 RC189）。
- RC187 要確認：小門兩個方向隊友都會跟、木板不再繞路，以及 parity 的 legacy only 只剩少數真的漏掉的示範。

## 3.20 RC187 做了什麼（2026-11-24）

**起因**：raid 20261124-181020（bigmap，6.9 分鐘，裝了 RC186，PIT 帶 4 隻隊友，Fika 主機）。使用者回報：
- 小門和雙木板看起來正常。
- 橋旁的 WalkThrough + DropDown 變成不執行。

**分析結果**
- 正常的部分：
  - 小門兩個方向都記到（`known` #162 forward 與 reverse、#164 reverse），木板沒有再把走下來當成 chain 頭（chain 頭 0 次）。
  - Follow KPI 1.9～2.9%。parity 是 matched 16、legacy only 19、covered 5、backfill 2，legacy only 比 RC185 的 41 少很多。
- **問題：橋旁的地方 Core v2 什麼都沒記到。**
  - 玩家從橋上踩到旁邊低 0.549 m 的平台，沿平台走到底，再跳下 3.02～3.2 m 到地面（這一局 3 次）。
  - 踩到平台那一步：比示範的最低高度 0.55 m 少一點點，所以不算一次 DropDown（`notADrop`）。
  - 跳到地面那一步：超過舊學習器的 3.0 m，被拒（`implausible`）。
  - 隊友的足跡上什麼都沒有，只能繞一般 NavMesh 約 60 m（`v2.trail.onMeshDetour` 4 隻都有）。
  - 以前會走是因為舊學習器的兩個規則：
    - 不到 0.55 m、但兩端跟一條已證明的 DropDown 一樣的落地，記成那條 link 的一次跨越（V417）。
    - 超過 3.0 m 的跳下合併進前面那段 WalkThrough（隊友照著走下去）。
  - 這是 RC185 改由 Core v2 記錄造成的退步：F12「13」選 `Legacy` 就不會發生。
  - 那幾條 link（#231 WalkThrough、#251 DropDown、#252 walk+drop）一直都沒有發佈，因為端點不在 NavMesh 上；隊友一直都是靠玩家的示範（足跡上的臨時 link）過去的。

**修正（都是一般規則，不寫地圖或物件名稱）**
- **已知 drop link 的跨越**（`LeaderRecorder.KnownDrop`，規則在 `CapturePolicy.KnownDropCandidate`／`KnownDropLink`／`SameDropPortal`）：
  - 落地只低 0.08～0.55 m（不夠算一次 DropDown）時，看兩端是不是跟 Core v2 匯入的某一條 DropDown 一樣：同方向，兩端都在 0.85 m、高差 1.25 m 內（舊學習器 V417 的數字）。
  - 比對所有匯入的 DropDown，不只已發佈的：這裡 Core v2 自己的 #251 沒有發佈，本身只低 0.38 m，但 Bot 跨過 84 次。條件是啟用、不是腿 chain、本身低 0.08～3.5 m。
  - 一般 NavMesh 走得到的不算。通過同一個學習把關。
  - 已發佈的 link 登記在 link 自己的兩端（足跡找得到已發佈的 link），沒發佈的登記在玩家自己的兩端（足跡做成臨時 link）。
  - 事件 `v2.capture.episode` 帶 `known`，跟 RC186 的已知 WalkThrough 一起算在 `known`。
- **跳下的高度上限 3.0 → 3.5 m**（`CapturePolicy.DropMaxDrop`）：
  - 舊學習器的 3.0 m 擋不住這種地方，因為更高的會合併進 walk，隊友照樣走。
  - Bot 跨過 store 裡 3.2 m 的 DropDown 與往下 3.6 m 的 Walk，沒有失敗；Core v2 的 Drop 執行器本身沒有高度上限。
- **分析器**：新增「RC187 Known drop links, drops of 3 - 3.5 m」一節；RC186 一節的 known 也列出種類。
- **測試**：RC169 第 98 節。

## 3.21 目前進度（RC187 完成時）

- 第 2 節的 12 項與第 13 項的狀態跟 3.17 一樣。
- **觀察期再重新計**：
  - 橋旁的問題用 F12「13」切回 `Legacy` 就不會發生，跟 RC186 的小門一樣算是「需要切回舊核心」的回報。
  - RC187 修好之後重新計：RC188、RC189 是觀察期，最快 RC190 移除舊核心。
- RC188 要確認：橋旁那段隊友會跟著跳下去（`v2.capture.episode` 有 `known` 的 DropDown 與一條 3 m 以上的 DropDown），以及其他 RC185 以前會走的地方。

## 3.22 RC188 做了什麼（2026-11-24）

**起因**：raid 20261124-211634（bigmap，7 分鐘，裝了 RC187，PIT 帶隊友，Fika 主機）。使用者回報：
- 小門 WT、雙木板 WT、橋旁 WT + DropDown 都正常。
- 水管的 Climb + DropDown，隊友有時候會往後跳下去。
- 問題：是不是每個動作都像 DropDown 一樣有大小的限制？希望玩家示範成功的都盡量學、盡量執行；只放寬條件，以後是不是還會遇到不符合條件而不執行的地方？只有示範失敗或不必要的才要避免。

**分析結果：水管往後跳下**
- 玩家先爬上水管（episode 4，Climb），再從另一邊跳下去（episode 5，DropDown）。
- 隊友找「同方向、已發佈」的 link 代替 episode 5 時（`v2.trail.sameWay`），找到的是一條腿 chain：Climb + DropDown #700001（Bot 跨過 38 次），入口差 0.9 m、出口差 0.6 m，算是「同方向」。
- 但腿 chain 的入口是第一條腿（Climb）的起點，在水管前面的地上。隊友已經爬上水管了，再去走那條 link，就要先回到 0.9 m 後面的入口：從水管上往回跳下來，再爬一次。Knight、Leon、Ghost 都這樣，Ghost 卡在那裡被傳送。
- 這不是舊核心開關造成的：觀察的計數不變。

**分析結果：示範的限制**
- RC185 起 Core v2 自己記錄示範，數字照抄舊學習器：Jump 最遠 5.5 m（往下才能到 8.5 m）、DropDown 最高 3.5 m（RC187）、最遠 3.25 m、落地至少低 0.55 m、WalkThrough 至少 0.85 m（蹲走 0.45 m）。
- 這些是「大小的窗」，不是「示範有沒有成功」。每遇到一個比窗大一點或小一點的地方就要再放寬一次（RC187 的 3.0 → 3.5 m 就是這樣），永遠會有下一個。
- 這一局 5 次被拒的 DropDown（`implausible`）都是傳送的落地（水平 0 m），不是真的示範。

**修正 1：示範只用「成功」與「需要」判斷（`CapturePolicy.AirReach`）**
- 不再有大小的窗。只拒絕這三種：
  - **示範失敗**：逾時（`timeout`／`airborneTimeout`）、走不到（`unreachable`）、傳送、取消、Jump 跳得比能跳到的高度還高（`aboveReach`，1.35 m）。
  - **不需要**：一般 NavMesh 走得到（`navMeshWalks`）、學習把關（`intake`：重複、舊的已經連上等）。
  - **沒有移動**：沒有往下（`notADrop`）、原地（`inPlace`）、太短（`tooShort`）、不是跳（`notAJump`）。
- 「走不到」用物理判斷，不用固定數字：在空中 t 秒，水平最多 8·t + 1 m，往下最多 1.25 ×（½·9.81·t²）+ 1 m（`CapturePolicy.MaxAirPlanar`／`MaxFall`）。在空中的時間解釋得了的距離與高度都算。
  - 例：在空中 0.79 s 的跳下，最多可以低 4.8 m；0.4 s 水平最多 4.2 m。
- 太小的也看需要：
  - 落地只低 0.15～0.55 m、在空中 0.16 s 以上、一般 NavMesh 走不到的，記成自己的一次 DropDown（`smallDrop`）。走得到的照舊算不平的地面。
  - 不到 0.85 m 的 WalkThrough，一般 NavMesh 走不到它的兩端（需要那段路）就記（`shortWalk`）。
  - 超過舊的 3 m 的跳下記成 `longDrop`（只是計數）。
- 拒絕的原因用名稱記（`JumpRefusal`／`DropRefusal`），`v2.capture.episode` 帶 `rule`，局末總結多 `kept`。
- **發佈與足跡的範圍跟著一樣**（`PublishPolicy.SpanPlausible(..., captured)`）：Core v2 自己記錄的示範，Drop／Jump 用同一個物理範圍，Walk 最長 25 m，不會記到了卻在發佈或足跡被當成太大（`spanImplausible`）。舊核心的紀錄照舊用原本的範圍。

**修正 2：同方向的代替要從示範這裡開始（`TrailEdges.StandIn`）**
- 只有單一的 link 能代替一次示範：腿 chain 從第一條腿開始，不能代替其中一步。
- link 的入口不能在示範入口後面超過 0.5 m（沿示範的方向量，`StartsBehind`）。
- 都不符合時，隊友用玩家這次的示範做成的臨時 link，從他現在的位置往前。

**還留著的限制（都不是大小的窗）**
- 示範失敗、不需要、沒有移動（上面三種）。
- 執行的安全檢查：Vault 的參數、單獨一條腿的出口不在 NavMesh 上（由腿 chain 處理）、準備或落地的位置被擋（`stagingBlocked`／`settleBlocked`）、學習把關的判定。
- **注意**：高的跳下現在也會學，隊友會跟玩家一樣跳下去，也可能一樣受摔傷。

- **分析器**：新增「RC188 What the player finished is learned」一節：拒絕依意義分組、大小的窗被拒的次數（應該是 0）、`rule` 的計數、腿 chain 的代替（應該是 0）。
- **測試**：RC169 第 99 節。

## 3.23 目前進度（RC188 完成時）

- 第 2 節的 12 項與第 13 項的狀態跟 3.17 一樣。
- 水管的問題不是 RC185 改由 Core v2 擷取造成的（同方向代替是 RC173 起足跡的規則），不算「需要切回舊核心」，觀察的計數不變：RC188 是第一個觀察 RC，RC189 是第二個，最快 RC190 移除舊核心。
- RC189 要確認：分析器 RC188 一節的大小的窗 0、腿 chain 的代替 0，水管不再往後跳下；其他以前因為「太大／太小」沒學到的地方。

## 3.24 RC189 做了什麼（2026-11-24）

**起因**：raid 20261124-222449（bigmap，7.4 分鐘，裝了 RC188，PIT 帶 4 隻隊友，Fika 主機）。使用者回報：目前測試沒有看到問題。要求完整分析後繼續做 RC189。

**分析結果：沒有需要切回舊核心的問題**
- Core v2 的跨越 98 次全部成功，卡住 0，自動傳送 0。
- 2 次沒有開始的失敗（`approachStalled`、`jumpTakeoffMissed`）：同一個時間、同一個地方（跳上去再爬的那一段，4 隻隊友同時到），裁決器 1 秒內排回隊伍，之後都跨過。
- RC188 要確認的都正常：
  - 大小的窗造成的拒絕 0。
  - 腿 chain 的代替 0；水管 4 隻都往前爬上再跳下。
  - 學到的：`shortWalk` 5、`smallDrop` 1、`longDrop` 1（橋旁 3 m 的跳下）。
- Follow KPI 2.7～3.7%。
- parity：matched 23、Core v2 only 2、legacy only 12、covered 2。

**legacy only 的 12 筆逐一對照**（舊學習器記到、Core v2 沒記到的）
- 都不是隊友漏掉的地方：
  - 4 筆是 Core v2 不需要的：學習把關判定一般 NavMesh 走得到（1 筆）、NavMesh 本來就連通（1 筆）、重新驗證時 NavMesh 走得到（2 筆）。
  - 2 筆是重複：同一個通道已經有發佈的 link。
  - 6 筆是 Core v2 在同一個時間、同一個地方記了自己的示範（通道裡的一小段、橋旁的跳下、樓梯的一小段、小門 3 筆）。
- **小門**：玩家穿過小門時低了 0.23 m。RC188 把它記成一次自己的小落差（`smallDrop`）：
  - 隊友 4 隻用臨時的 drop link 都過了。
  - 但同時多建了一個候選。小門本來就有發佈的 WalkThrough（#162、#171），舊學習器把這一步記成那兩條的跨越。
  - 這是「不必要的學習」。

**修正 1：短的示範是已發佈的 WalkThrough，就記成那條的跨越**（`LeaderRecorder.KnownShort`，規則 `CapturePolicy.KnownShortCrossing`）
- 對象是 RC188 新學的兩種：0.15～0.55 m 的小落差、不到 0.85 m 的 WalkThrough（一般 NavMesh 走不到的）。
- 比對 Core v2 已發佈、啟用、不是腿 chain 的 WalkThrough：
  - 起點在 link 入口的半徑內，終點在出口的半徑內（舊學習器的 1.55 m／1.85 m，反方向對調），高差各 0.85 m 內。
  - 兩點都在 link 的線 1.25 m 內，而且沿著 link 的方向往前。
  - 先用 link 兩端，再用原始兩端，兩個方向都看，取最近的。
- RC186 的已知 WalkThrough 要求最後一個足跡點超過出口 0.45 m；短的示範停在落地或停下的地方，所以另外用這個規則。
- 符合就記在 link 自己的兩端，跟 RC186 一樣通過學習把關；足跡找得到已發佈的 link，不會建新的候選。
- 事件 `v2.capture.episode` 的 `rule` 是 `knownShort`，`known` 是 link 編號；局末總結多 `knownShort`。
- 一段長通道中間的一小段（例如 5 m 通道裡的 0.8 m）不算，照舊是自己的示範。

**修正 2：legacy only 說明原因——移除舊核心的關卡**（`LeaderCapture.NoteLegacyOnly`，規則 `CapturePolicy.LegacyOnlyVerdict`）
- 每一筆 legacy only 用舊紀錄的 ExperienceKey 找 Core v2 的同一條 link，再看 Core v2 有沒有在 5 s、2.5 m 內記了自己的示範。
- 判定：
  - `notNeeded`：學習把關排除、NavMesh 已連通、或重新驗證時 NavMesh 走得到。
  - `duplicate`：重複，或同方向已發佈的 link 代替。
  - `nearOwn`：Core v2 在那裡記了自己的示範。
  - `gap`：以上都不是（Core v2 沒有那條 link 也算）。
- `v2.capture.parity` 多 `verdict`、`link`、`linkReason`、`nearOwn`、`gaps`；局末總結多 `legacyOnlyBy`、`legacyGaps`。
- 這一局用這個規則判定：12 筆全部不是 `gap`。

- **分析器**：新增「RC189 Short known crossings, legacy-only verdicts」一節。RC188 以前的 log 沒有判定，列為 `unjudged`。
- **測試**：RC169 第 100 節。

## 3.25 目前進度（RC189 完成時）

- 第 2 節的 12 項與第 13 項的狀態跟 3.17 一樣。
- RC188、RC189 兩個觀察 RC 都沒有「需要切回舊核心」的回報（RC189 這一局使用者沒有看到問題）。
- **RC190 開始移除舊核心的條件**：
  - RC189 的實測也沒有需要切回的回報。
  - 分析器 RC189 一節的 gap 是 0。
- 不符合時，先修，再觀察一個 RC。

## 3.26 RC190 做了什麼（2026-11-25）

**起因**：raid 20261125-103438（bigmap，7.9 分鐘，裝了 RC189，PIT 帶 4 隻隊友，Fika 主機）。使用者回報：崎嶇 WalkThrough 那邊第一次有回頭轉圈。要求完整分析、修好後繼續做 RC190。

**分析結果**
- Core v2 的跨越 131 次：130 次成功，1 次只完成一部分（DropDown 落地停在半途，算 partial），沒有失敗；卡住 0，自動傳送 0。
- 5 次沒有開始或執行逾時的失敗（崎嶇 1、同一個 Climb 排隊 3、DropDown 1），裁決器都在 2 秒內處理完，之後都跨過。
- 轉 300° 以上的跨越 2 次，都在崎嶇 WalkThrough：Chris 438°、Ghost 381°。
- 分析器 RC189 一節：knownShort 4、legacy only 20 筆（notNeeded 8、duplicate 2、nearOwn 10），**gap 0**。

**問題：崎嶇 WalkThrough 的回頭轉圈（RC189 的退步）**
- 玩家沿崎嶇坡的西側往下衝。坡中間一個小跳把這一段切開，留下一次 0.31 m 的小落差：
  - 起點在坡頂下方 1.5 m，終點離坡底還有 1.3 m。
- RC189 的 `KnownShortCrossing` 用的是舊學習器給「走過出口」用的半徑（1.55 m／1.85 m）。結果這段小落差被當成東側已發佈 WalkThrough（#159，3.3 m）的反方向跨越，記在 #159 的兩端。
  - 隊友被送往東邊 1.1 m、而且比玩家實際到的位置更前面。
  - 玩家的下一段示範又從坡的中間開始，比那個終點往回 1.85 m。
  - Chris 走到終點後再回頭往上走，轉了 438°。Ghost 在那條斜著穿過坡面的 link 上轉了 381°。
- 這是 RC189 擷取規則造成的，不是要切回舊核心才能解決的問題。

**修正**（`CapturePolicy.KnownShortCrossing`，常數 `KnownShortEndRadius`）
- 短的示範要算成已發佈 link 的跨越，兩端都必須就是 link 的兩端：各在 0.85 m 內（跟 RC187 已知 DropDown 用的規則一樣，舊學習器 V417）。
- 長 link 中間的一段照 RC188 當成自己的示範。
- 小門那一步不受影響（兩端都在 0.5 m 內）。

**分析器**：新增「RC190 Chain steps that start behind the step before」一節。
- 同一串示範裡，下一段的起點比上一段的終點往回超過 0.5 m 的次數，目標 0。
- 這一局 1 次（就是崎嶇這次）；RC188 那一局（20261124-222449）0 次。
- 同一個跨越連續記兩次（自己的示範之後緊接著已知 link，兩端都在 1 m 內）另外列出，不算在內：隊友會在落地處直接跳過第二次（`v2.trail.landedAhead`）。

**測試**：RC169 第 101 節。

## 3.27 目前進度（RC190 完成時）

- 第 2 節的 12 項與第 13 項的狀態跟 3.17 一樣。
- RC189 的實測有擷取的退步（崎嶇 WalkThrough），照 3.25「不符合時，先修，再觀察一個 RC」，RC190 修好後再觀察一個 RC。
- **RC191 開始移除舊核心的條件**：
  - RC190 的實測沒有需要切回舊核心的回報，也沒有新的擷取退步。
  - 分析器 RC189 一節的 gap 是 0、RC190 一節往回的起點是 0。
- 不符合時，同樣先修，再觀察一個 RC。

## 3.28 RC191 做了什麼（2026-11-25）

**起因**：raid 20261125-113318（bigmap，10.7 分鐘，裝了 RC190，PIT 帶 4 隻隊友，Fika 主機）。使用者回報：測試沒有看到問題。要求完整分析後繼續做 RC191。

**分析結果（移除條件，3.27）**
- 卡住或走錯方向超過 8 秒：0。轉 300° 以上的跨越：0。
- 跨越全部成功：Drop 27、Jump 4、Vault／Climb 17、Walk 67，沒有失敗。
- 分析器 RC189 一節：legacy only 15 筆（notNeeded 6、duplicate 2、nearOwn 7），**gap 0**。RC190 一節：往回的起點 **0**。
- 沒有需要切回舊核心的回報。條件符合，RC191 開始移除舊核心。
- 品質門檻有兩項稍微超過，都跟舊核心無關，不影響移除：
  - 排隊等待 p90 3.13 秒（目標 3 秒）。驗收用的是交接間隔（Roadmap RC169），總等待只作參考。
  - 玩家移動時隊友沒動的比例，最差的一隻 3.1%（目標 3%）。卡住超過 8 秒是 0。

**移除分成兩步**
- RC191：舊核心**不再執行**。Core v2 還從舊核心拿的東西先搬過來，再停掉舊核心。
- RC192：刪除 `src/Core` 裡只屬於舊核心的程式碼，以及只測舊核心的 QA 套件（第 4 節）。
- 分兩步的原因：盤點時發現 Core v2 還有兩個沒列在第 2 節的依賴（下面的 3、4），而且停掉舊核心這一步可以先在實測裡單獨確認。

**搬到 Core v2 的部分**
1. **這一局的 JSONL 記錄**（`CoreV2/Diagnostics/RaidLog.cs`，第 13 項 D）：舊執行期的記錄 session 原樣搬過來。
   - 同一個資料夾（Data/Logs）、同樣的檔名（`{時間}-{地圖}-g{第幾局}.jsonl`）、同樣的事件外框（schema 1）、同一條寫入執行緒、48 MB 分檔。
   - 佇列滿時的規則不變：超過 3072 筆只丟週期性的事件，到 4096 筆時其他事件取代最舊的。
   - 一樣跟著 F12「03」開關；只在 Bot Traversal 的 raid 裡開檔。
2. **黑盒子**（`FollowerSnapshots`，第 10 項）：每隻 PIT 隊友每秒一筆 `followerSnapshot`，payload 的 key 跟舊的一樣（分析器的跟隨 KPI、卡住視窗、走錯方向都讀它）。玩家的 `playerBreadcrumb` 事件改由 Core v2 的足跡記錄器寫（`LeaderRecorder`）。
3. **PIT 自己移動指令的人群規則**（`CoreV2/Crowd/CrowdWriteGuard.cs`）：之前在舊核心的移動寫入授權 patch 裡（RC173w 規則 3）。
   - PIT 對 PIT 隊友下的 `BotOwner.GoToPoint` 和 Follow 路徑（`BotPathController.GoToByWay`）：讓路中、或讓路後休息時往玩家方向走，就拒絕；GoToPoint 回 PathInvalid，路徑保留原樣。
   - Bot Traversal 自己的寫入一律不拒絕（`MovementWriters.OwnWrite`）。出錯時放行。
   - 停止類的寫入（StopMove、Stop、Pause）只觀察，給黑盒子記是誰停的。
4. **移動中玩家的追趕**（`CoreV2/Follow/PitFollowHook.cs`，RC160 的 F12「06」）：之前掛在舊核心的 gait patch 上。現在 Core v2 自己掛在 PIT 的 `FollowAction.Follow`。
5. 黑盒子裡舊核心才有的欄位（probe、mission）在 `MotionTelemetry` 裡改成 Core v2 自己的空值。

**掛勾點**：都照 PIT Fireteam 的方式，不寫死版本。
- 用型別全名找（`TypeLookup.Find`），用成員確認合約（`PitFollowers.FollowGaitContractHolds`）。
- 找不到或合約不符就不掛，PIT 照它自己的方式跑。SAIN、ORBIT、PIT 更新後還是能正常運作。

**停掉的部分**
- 外掛不再呼叫舊執行期的 Initialize、StartRaid、TickMainThread、EndRaid、Shutdown。
- 不再安裝舊的移動寫入授權和學習寫入閘門；`LeaderCapture`、`LearningHolds`、`MovementWriters`、`MoverPullBackGuard` 都沒有舊核心註冊進來。
- 舊學習器不再執行，**`Data/Learning` 不再被寫入**。Core v2 只在 raid 開始時讀它（匯入）。
- F12「11 PIT 隊友核心」、「13 示範擷取」拿掉（設定檔裡的舊值也清掉）。每隻 PIT 隊友都由 Core v2 帶；F12「07」關掉時，PIT 隊友完全交給 PIT 自己。
- 原本「舊核心管的隊友」的分支都拿掉了：讓路的問題、存活監看、追趕、姿勢、人群、交還。
  - `PitFollowers.LegacyManages` 現在的意思是「Core v2 沒在帶的 PIT 隊友」（PIT 自己的），RC192 改名。
- 版本資訊的 options 寫 `pitFollowersCoreIs: "only"`。

**還留著的（RC192 處理）**
- `src/Core` 的程式碼本身：還會編譯，但不再執行。
- 外掛裡內嵌 PIT runtime 的交接（`LegacyPITCompatibility`、`LegacyOriginalPITFollowBridge`）：只給內嵌自己 traversal 的 PIT 版本用；RC192 決定留或刪。
- 只測舊核心的 QA 行為套件（Round4C）。

**分析器**：新增「RC191 The legacy core retired」一節（RC191 以後的版本才出現）。
- 隊友核心要是 `only`。
- 舊核心的事件（learningV*、capability*、playerTraversal* 等）目標 0。
- 黑盒子的筆數。
- `v2.agent.summary` 的 `rc191`：人群規則的掛勾數和拒絕數、Follow 掛勾是否啟用與次數、snapshot 錯誤數。

**測試**：RC169 第 102 節，以及 RC191 migration 的 pin。

## 3.29 目前進度（RC191 完成時）

- 第 2 節的 12 項與第 13 項全部搬到 Core v2；舊核心不再執行。
- **RC192 刪除舊核心程式碼的條件**：RC191 的實測裡，
  - 跟隨、跨越、讓路沒有退步；
  - 分析器 RC191 一節的舊事件是 0，Follow 掛勾 active、人群規則的掛勾數大於 0，snapshot 錯誤 0。
- 不符合時，先修，再觀察一個 RC。

## 3.30 RC192 做了什麼（2026-11-25）

**起因**：raid 20261125-132612（bigmap，裝了 RC191）。使用者回報：小門的 WalkThrough 第一次隊友全部繞遠路，後面幾次正常。要求完整分析後修好，並繼續做 RC192。

**分析結果（小門第一次）**
- 第一次通過時玩家用跑的（2.7 m/s），在門檻上跳了一下，在空中 0.47 秒。這一跳兩邊一樣高，跳下的偵測不留（notADrop）。
- 認已發佈 Walk link 的跨越（RC186，`KnownEntry`）要入口的足跡在出口前 0.7 秒內。在空中的足跡不能當入口，所以入口是門前最後一個在地上的足跡：出口前 **1.11 秒**，超過 0.7 秒，沒有記下跨越。
- 沒有示範可跟，隊友走一般 NavMesh 的路：繞 97 m。
- 後面幾次是衝刺（0.56 秒）和一次跳下，都在窗內，所以正常。
- 用這一局的足跡重放：舊規則在 413.9 秒什麼都沒記；新規則記下 link #171（forward）。後面幾次的結果不變。
- 581 次 PIT GoToPoint 被人群規則拒絕：都是 PIT 對 Core v2 帶的隊友下的指令，是預期的，跟小門無關。

**修正（通用，不看地圖、位置或物件）**
- `CapturePolicy.KnownWithinGap(秒數, 在空中的秒數)`：跨越的時間扣掉在空中的時間（最多扣 1 秒，`KnownMaxAirborneSeconds`，也不超過跨越本身）後不超過 0.7 秒，就算在窗內。
  - 意思是「在地上走的時間 0.7 秒」，不管用走的、跑的、跳一下還是蹲著過。
  - 時間短一點、或同一段在空中多一點，結果不會從「在窗內」變成「不在」。
- `LeaderRecorder.KnownEntry` 從出口往回找入口時，把在空中那幾段的時間加起來，再用 `KnownWithinGap` 判斷。在空中的足跡一樣不能當入口；中間有明確的 traversal 一樣不算。
- 有跳一下的已知跨越，`v2.capture.episode` 的 rule 寫 `knownAirborne`（只是記錄）。

**刪除舊核心（第 4 節）**
- `src/Core` 整個刪除（`FollowerTraversalTestRuntime`、舊學習器、portal 排隊、舊的 capability 與 gait host 等）。`BotTraversal.csproj` 只編 `src/*.cs` 和 `src/CoreV2/**`。外掛裡不再有任何 `BotTraversal.Core` 的型別。
- `LegacyOriginalPITFollowBridge` 刪除：它只把原版 PIT 的 Follow 交給舊核心，RC191 起已經不用。
- `LegacyPITCompatibility` **保留**：給內嵌自己 traversal runtime 的舊 PIT（V475）用——把它自己的 runtime 停掉、取消訂閱，讓 Core v2 是唯一的 traversal 擁有者；以及碰撞擁有者的檢查。
  - 它認的是那一個內嵌版本的 plugin identity。對不上時什麼都不做，PIT 照它自己的方式跑（不會誤停）。
  - 原版 PIT 的手動集合許可（`PermitOriginalManualRegroup`）等只給舊核心的部分拿掉；記錄改用 `V2Log`。
- `PitFollowers.LegacyManages` 改名 `PitDrivesItself`（Core v2 沒在帶、PIT 自己帶的隊友）。`MotionDriver`、`CoreV2Host`、`YieldReadiness` 跟著改。
- 外掛不再設定舊的 Logger、不再進舊的 phase、不再 reset bridge；`GenericSoftCollision`、`FollowerFriendlyAvoidancePatch`、`LegacyPITF12English` 改用 Core v2 的 `PitEnvironment` 與 `V2Log`。

**退役的 QA（只測舊核心）**
- 行為套件：Regression Round2–Round3R（17 個）、Continuity、RouteRegression、Round3Y、Round3Z、RC163。
- Round4B Oracle、Round4C Tests 與 Compatibility、CorridorIntegrity 的 Replay，以及讀 `FollowerTraversalTestRuntime` IL 的 `Test-Ingress.ps1`、`Test-FaultDetection.ps1`（和它們的結果檔）。
- 留下：RC160–RC169（RC163 除外）、原生避讓 IL 轉換、SPT416／PIT／ORBIT 的 metadata 相容、IL fingerprint、ScopeAudit。
- 留下的套件裡讀到舊核心的 pin，以「RC192 migration」改寫並保留舊的期望值（was: …）。

**分析器**：新增「RC192 Known crossings with a hop」一節（RC192 以後的版本）：已發佈 link 的跨越數、其中 `knownAirborne` 與 `knownShort` 的數量。

**測試**：RC169 第 103 節（窗的數字與單調性、KnownEntry 的順序、舊核心型別 0、改名、QA 清單、分析器、文件、沒有地名），以及 RC192 migration 的 pin。

## 3.31 目前進度（RC192 完成時）

- 舊核心的程式碼已刪除。第 2 節的 12 項與第 13 項都由 Core v2 自己擁有。
- 留下的舊相容只有 `LegacyPITCompatibility`（內嵌 V475 的交接）。
- 實測要確認：小門第一次用跑的、跳過門檻時隊友也跟過去（RC192 一節 `knownAirborne` 大於 0 的那一局），沒有任何 `BotTraversal.Core` 的錯誤。

## 4. 移除舊核心

- **條件**：RC187（已完成）之後（RC183 先修示範的發佈，第 13 項 A、C 群在 RC184 完成、B 群在 RC185；RC186、RC187 修了 RC185 擷取的退步，觀察期各重新計一次），再連續 2 個 RC 都沒有「需要切回舊核心」的回報。RC188 是第一個（水管的問題是 RC173 起足跡的規則，不是擷取的退步，不算），RC189 是第二個。RC189 起還要分析器 RC189 一節的 gap 是 0（3.25）。RC189 的實測有擷取的退步（崎嶇 WalkThrough，3.26），RC190 修好後再觀察一個 RC：最快 RC191（3.27）。
- RC191 確認條件符合（3.28）。
- **做法**：移除分兩個 RC。
  - **RC191（已完成）**：舊核心不再執行。Core v2 還從它拿的部分先搬過來（記錄 session、黑盒子、人群規則、Follow 掛勾）。F12「11」、「13」拿掉。
  - **RC192（已完成）**：刪除 `src/Core` 與 `LegacyOriginalPITFollowBridge`，以及只測舊核心的 QA 套件。內嵌 PIT runtime 的交接（`LegacyPITCompatibility`）保留。`LegacyManages` 改名 `PitDrivesItself`（3.30）。
- **之後**：`Data/Learning` 的舊檔案只在匯入時讀，不再寫入（RC191 起）。
