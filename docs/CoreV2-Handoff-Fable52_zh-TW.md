# Bot Traversal Core v2：交接文件（給 Fable 5.2 架構設計與規劃審核）

> 使用方式：本文件是新 session 的起點。請先完整讀完，再讀「參考資料」列出的檔案與 log，最後產出第 9 節要求的交付物。
> 建議設定：Claude Fable 5.2，effort `high`。若某個關鍵決策在 high 下明顯想不透，再針對那一段提高。
> 使用者偏好：繁體中文溝通；每個 RC 只做本機 commit，由使用者自行 push；使用者會實機測試，並提供 BepInEx `LogOutput.log` 與 BotTraversal JSONL log。

---

## 1. 目標（使用者原意 + 可驗收的定義）

### 1.1 使用者原意
1. **所有 Bot 都能穩定、流暢地使用 Traversal**，盡量不要發生不執行或執行失敗。範圍包括：原生 EFT Bot、SAIN、ORBIT、QuestingBots、LootingBots，以及其他模組新增的 Bot（BlackDiv、RUAF、UNTAR 等自訂 WildSpawnType）。
2. **評估 WalkThrough 及其他 Traversal 動作是否應該重新使用 NavMesh Link**，目標是讓所有 Bot 跨越障礙時像走原生 NavMesh 一樣流暢、沒有問題。
3. **自救與泛化功能、架構繼續強化**。
4. 原始需求中尚未完成的部分（見 1.3）。

### 1.2 可驗收的定義（Core v2 的完成標準）
| 項目 | 目標 |
|---|---|
| 嘗試失敗率（真的嘗試過、引擎或幾何原因失敗） | ≤ 2% |
| 「沒嘗試就失敗」（對位、入口、排隊卡住後放棄） | 每 10 分鐘 ≤ 1 次 |
| 自動 Recovery 傳送 | 每 4 隻 Bot、每 10 分鐘 ≤ 1 次 |
| 卡死（玩家移動中、Bot 不動或走錯方向超過 8 秒） | 0 次；任何卡住都必須在 8 秒內有確定的處置 |
| 玩家移動中 Bot 站著不動（排除合理的排隊等待） | ≤ 3% 的時間 |
| 動作結束到重新移動 | p90 ≤ 0.3 秒 |
| 4 隻 Bot、PassThrough OFF 通過同一個入口 | 依序通過，等待 p90 ≤ 3 秒，不來回亂走 |
| 交接急煞（`motion.handoff` 降速超過 50%） | ≤ 5% |
| 效能 | 20 隻以上 Bot 同時有效時，BT 每幀主執行緒耗時 ≤ 1ms（需要新增量測） |

這些指標都可以從現有的 `QA/Analyze-RaidLog.py` 報告算出；尚未涵蓋的（效能、走錯方向）需要擴充報告。

### 1.3 原始需求中尚未完成的部分（要納入規劃）
- **PassThrough OFF 時的碰撞讓位：** 玩家與隊友、隊友與隊友碰撞或即將碰撞時，自動往後或往旁邊讓開（原規劃第 2 階段，尚未實作）。
- **F12 測試工具：**
  - 下拉選單加可自訂快捷鍵：選擇原生或模組 Bot 種類，在滑鼠指向的位置產生。
    - 產生的 Bot 是「友好的中立 Bot」：對玩家、PIT 隊友、其他測試 Bot、一般 Bot 預設都不敵對；不加入 PIT 小隊；PIT 也對它友好。
    - 不能被 ABPS R4 的殭屍模式擋住（詳見第 3 節）。
  - 下拉選單加快捷鍵：以原生，或模擬 QuestingBots／ORBIT／LootingBots 的目標路徑，在滑鼠指向的位置設定目標，用來測試遠距離路徑上的 Traversal。
  - 只在 Fika host 端啟用。
  - QB 與 LootingBots 沒有安裝，只需要做到「確認轉接成功（離線簽名驗證）」加上「用模擬測試」；ORBIT 有安裝，要實機測試。

---

## 2. 現況（RC159～RC163，repo `phacura/Bot-Traversal` 分支 `4.1.6`）

| RC | 內容 | 結果 |
|---|---|---|
| RC159 | 觀測能力：20Hz 黑盒子、停頓歸因（零輸入寫入者呼叫點加方法堆疊、Stop／Pause 來源包含 PIT 與 EFT）、`traversal.timeline`、`traversal.rejoin`、`motion.handoff`、`session.header`、`adapter.status`、F12 詳細度與疊加層、`QA/Analyze-RaidLog.py` | 之後每局都靠它定位問題 |
| RC160 | 移動中跟隨（強制 PIT `Follow(force,distance)` 立刻追） | 改善跟隨，但把隊友直接帶到跳躍邊緣、沒有助跑空間，造成退步 |
| RC161 | 有未消化的 Traversal 時，移動中跟隨讓路；「沒嘗試過的失敗」退回入口後用原本的動作重試；WT 忽略 initial overlap 並沿牆滑動 | 2 隻 Bot 時大幅改善 |
| RC162 | 排隊提早放行、入口退開、移動中 2.5m 才結束追隨、交接時延續輸入 | 4 隻 Bot 時出現新問題（入口退開互相拉扯、放行太早） |
| RC163 | 放行改成越過出口 1m、移除入口退開、被擋住時延長等待、交還跟隨後的卡住保護 | 見下表 |

### 2.1 實機數據（bigmap，PassThrough OFF）
| 局 | Bot 數 | 嘗試失敗率 | 自動傳送 | 玩家移動中 Bot 站著 |
|---|---|---|---|---|
| RC158 | 2 | 2%（1/53） | 7（24 分鐘） | 9.2%／10.1% |
| RC160 | 2 | 12%（8/67） | 8（13 分鐘） | 7.5%／5.2% |
| RC161 | 2 | 3%（2/61，兩次都自己恢復） | 0（12 分鐘） | 2.9%／3.8% |
| RC162 | 4 | 8%（10/123） | 5 | 5.8～8.0% |
| RC162 重跑 | 4 | 3%（3/97） | 3 | 6.3～8.1% |
| RC163 | 4 | 2%（2/114，其中 1 次是 F4 取消） | 1 | 8.6～13.8%（大多是排隊等待） |

**結論：** Traversal 動作本身已經相當可靠，剩下的問題大多不在動作裡，而在動作之外的**跟隨層、恢復層與多 Bot 擁擠**。

### 2.2 RC163 局仍存在的問題（使用者回報「卡死、往其他方向跑」）
1. **沒有 NavMesh 路徑通往玩家 → 原地卡住（Leon，233～243 秒）：**
   - 玩家走了一條 NavMesh 不連通的路線，Bot 到玩家的路徑是 `PathInvalid`（長度 0.9m、沒有轉角）。
   - BT 的 `followPathSanityRejected` 和 `followRejectLeaseArmed` 拒絕了這條路徑，Bot 停在原地 10 秒，期間玩家從 6.6m 跑到 28m 外。
   - 本質：Bot 不知道「可以靠 Traversal 過去」。這正是 NavMesh Link 要回答的問題。
2. **往其他方向跑（Chris，501～509 秒）：**
   - 舊的路線任務（mission 90、edge 275）卡在 `followerTraversalRecoveryFollowAlreadyOwnerNoHandoff` 長達 20 秒以上。
   - 接著舊核心的 terminal recovery authority（`learningV402...YieldedToTerminalRecoveryAuthority`）接手，帶著 Bot 往舊的恢復目標跑，離玩家從 11m 拉到 27m。
   - 本質：舊核心有好幾套恢復機制互相疊加（V349／V350 terminal recovery、cf63 dormant、route retry、RC161 staging），沒有一個單一的仲裁者。
3. **4 隻 Bot 排隊等待 5～7 秒：** 現有排隊設計（RC121 的入場許可表）能正確運作，但多個身體擠在一起本身就慢。需要碰撞讓位，以及更好的等待位置。

---

## 3. 環境與硬性限制
- **遊戲與模組：** SPT AKI 4.1.6、PIT Fireteam 1.1.1（含 SAIN addon、Going Rogue）、SAIN 4.5.1、BigBrain 1.5.0、DrakiaXYZ-Waypoints 1.9.0（**會修改 NavMesh**）、ORBIT 3.1.0（Ghost Mode：遠距 Bot 不跑物理）、Fika 2.4.6（只做 host）、ABPS 2.1.0 SPT4.1.6 Port R4（使用者自行維護，含殭屍模式）、BlackDiv 1.3.1、RUAFComeHome 1.2.1、TacticalToaster UNTARGH 3.2.1、LootNet。QuestingBots 與 LootingBots **沒有安裝**。
- **ABPS R4 殭屍模式：**
  - server 端的 `ZombieSurvivalBotGenerateFilter_Patch`（`BotController.Generate` 的 prefix，`Priority.First`）會刪掉所有非 `infected*` 的生成請求；client 端有 despawn 和上限守衛。
  - 已和使用者確認：在 ABPS R4 新增小型豁免 API（`AbpsExternalExemptions.Register(profileId)`），讓 despawn 和上限跳過測試 Bot；生成則走 BT 自己的 server 路由（直接呼叫 SPT bot 產生服務，不經過 `BotController.Generate`）。
- **技術：** net472、C#（LangVersion latest）、Harmony、BepInEx 5。原始碼在 `BotTraversal-1.0.1-SOURCE/src`；`src/CoreV2/` 已有 Diagnostics、Follow、Traversal 三個子資料夾（RC159～RC163 的新元件）。
- **QA：** `QA/Run-CorridorQA.ps1`（行為套件、7,185 項回放、852 項 DLL 接線、545 項 IL 故障偵測、921 個控制呼叫點 catalog），每版都必須全部通過。結構檢查若因設計改變而失敗，要**明確遷移**，不能刪除。
- **控制呼叫點：** 所有原生移動寫入都必須經過 `FollowerControlBackend`（site ID 加 catalog）與 `FollowerMovementWriterAuthority`（擁有者／世代）。

---

## 4. 已驗證的教訓（請直接採用，不要重新踩坑）
1. **零輸入是急煞和停頓的主因。** 舊核心有約 25 個零輸入寫入點，大多是「守門條件不成立就零輸入」。Core v2 只有在明確的停止意圖（抵達、玩家指令、戰鬥、醫療）下才能寫零輸入。
2. **EFT `BotMover.Stop()` 之後，在新路徑接手前 Bot 沒有輸入**（Bot 的輸入只維持一幀），會造成約 50～100ms 的掉速；剛發出的新路徑在衝刺時，還要等 Bot 轉到 45° 以內才會移動。交接要有速度延續（RC162 的 `LocomotionCarry` 是過渡版本）。
3. **PIT `FollowAction`：** 在 12m（followDistance）內而且同層就 Settle 或 `StopMove()`，每 1～2 秒才重新判斷一次，超過 15m 才衝刺。直接驅動 PIT 走 NavMesh 路徑去追玩家，會把隊友帶到 Traversal 入口上卻沒有助跑空間（RC160 的退步）。
4. **「沒嘗試過的失敗」和「真的失敗」要分開處理。** 前者（對位、入口、排隊卡住）不應該進入「換樣板 → 自救 → 傳送」流程，應該修正接近方式後重試原本的動作。
5. **任何「交還一般跟隨」都需要卡住保護**，否則 Bot 會停在障礙物另一側。
6. **多 Bot 加上關閉穿透：** 一隻 Bot 還在通道或落地點上，就會擋住下一隻；被別人擋住不等於自己失敗。
7. **WT 膠囊在一開始就和碰撞體重疊**（initial overlap，距離 0，法線和掃描方向相反）時，會被誤判成牆。
8. **R8.3 的教訓：** 曾經把學到的 WT 發布成全域 `NavMesh.AddLink`，結果沒有 Traversal 執行器的 Bot 也走這些 link，從高台掉出世界，所以後來全部停用。重新評估 NavMesh Link 時必須正面處理這個問題（見第 5 節）。
9. **觀測先行。** 每個修改都要有對應的事件和報告欄位；每版用實機 log 和 KPI 驗收。
10. **新功能不要做在舊核心的 7.5 萬行檔案裡。** RC160 和 RC162 都證明，在高度耦合的規則上加功能很容易帶出新的退步。

---

## 5. 關鍵決策：是否重新使用 NavMesh Link（請 Fable 深入評估並給結論）

### 5.1 為什麼值得重新評估
- 「所有 Bot 都能用 Traversal」最自然的做法，就是讓原生尋路**本身就知道**這些捷徑：任何 AI（原生、SAIN、QB、LootingBots、ORBIT 的 `CalculatePath`）算出來的路徑都會經過學到的 edge，不需要為每個模組攔截目的地再重新規劃。
- RC163 局 Leon 的卡死（`PathInvalid`），就是「跟隨層不知道可以靠 Traversal 過去」。有 link，PIT 的跟隨路徑本身就會經過它。
- 也能取代舊核心的大部分「breadcrumb 路線任務重播」：Bot 走自己的 NavMesh 路徑，只在路徑經過 link 時交給 Traversal 執行器。

### 5.2 必須解決的風險（R8.3）
- **沒有執行器的 Bot 走 link：** 原生 `BotMover` 沿著 link 直線移動，會掉落、穿牆或卡住。
- **link 是全域的：** Unity NavMesh link 對所有 agent 有效，除非用 area 或 agent type 隔離。
- **Waypoints 會修改 NavMesh：** link 的端點必須落在實際存在的 NavMesh 多邊形上，地圖或 NavMesh 改變時要重新驗證。
- **ORBIT Ghost Mode：** 遠距 Bot 不跑物理；這種 Bot 走到 link 時應該怎麼處理？（直接位移到出口、跳過，或避開 link？）

### 5.3 請 Fable 查證並回答的問題（用 `Assembly-CSharp` 反編譯碼與各模組原始碼，路徑見第 8 節）
1. EFT 的 `BotMover`／`BotPathFinder`／`NavMesh.CalculatePath` 用什麼 areaMask 或 `NavMeshQueryFilter`？能不能把 link 放在專用的 area 上，只讓「有 Traversal 執行器」的 Bot 的路徑查詢納入？
2. SAIN、ORBIT（`MovementSystem`／`NavJobExecutor`，45 處 `NavMesh.CalculatePath`）、QB（`BotPathData`）、LootingBots 各自用什麼 mask？
3. Unity 版本的 `NavMesh.AddLink` 與 `NavMeshLinkData` 能否設定 `area`、`costModifier`、`bidirectional`、`width`、`agentTypeID`？DropDown 和 Jump 是單向的。
4. 路徑經過 link 時，執行器怎麼偵測？例如路徑轉角對應到 link 端點，或 `ActualPathController` 的目前轉角索引。
5. 偵測到之後如何交接給 Traversal 執行器，再接回原本 AI 的路徑，而且不會急停？
6. 失敗時怎麼處理：每個 link 的動態成本或暫時停用、每隻 Bot 的黑名單、全域停用？
7. 哪些 edge 可以發布成 link？例如 Native 成功次數 ≥ N、幾何驗證通過、WT 通道寬度足夠。WT、PhysicalCorridor、DropDown、Jump、Vault、Climb 是否應該用不同策略（例如 WT 走 link，Vault 和 Climb 走 link 加執行器）？
8. 最後給出**混合方案**的取捨，例如：
   - A. 全部 link 加通用執行器；
   - B. 只有 WT／PhysicalCorridor 和 DropDown 走 link，動作類用私有圖規劃；
   - C. 維持私有圖（原規劃的 HybridPlanner），只在「沒有原生路徑」時才介入。

   說明每個方案在第 1.2 節指標上的預期表現、實作成本與風險。

---

## 6. Core v2 的設計要求（請據此設計，有更好的方案可以提出）
1. **每隻 Bot 一個 TraversalAgent 狀態機：** Idle → Approach → Align → Execute → Exit → Rejoin → 交還原本的 AI。每個狀態都要有進入、離開條件與**時間上限**；任何狀態都不能無限等待。
2. **單一移動寫入者加速度延續層：** 交接時不急停；只有明確的停止意圖能寫零輸入。
3. **單一失敗仲裁者**，取代舊核心多套恢復機制互相疊加的情況：
   - 沒嘗試的失敗 → 修正接近方式後重試原本動作；
   - 真的失敗 → 替代樣板 → 泛化自救 → 返回入口 → Recovery 傳送；
   - 每一階都要有前置條件檢查（做不到就跳過）；
   - 保證 8 秒內有確定的處置，不會卡死，也不會往錯誤方向跑。
4. **擁擠與排隊：**
   - 入口許可表；
   - 前一隻越過出口才放行；
   - 被擋住時等待；
   - 等待位置不擋通道；
   - 和碰撞讓位（第 2 階段）一起設計在移動層。
5. **自救與泛化（使用者要求繼續強化）：**
   - 學到的 edge 依照障礙物特徵（高度、跨距、表面）泛化到沒示範過的地點；
   - 自救依成功率、評價與相似度排序；
   - 原生 Vault／Climb 掃描器自動發現候選 edge，候選 edge 必須先由實機 Bot 成功驗證，才能放進共用圖；
   - edge 信心分數（成功次數、最近失敗、地圖／NavMesh 版本雜湊），NavMesh 改變時自動降級。
6. **AI 來源轉接器：**
   - 原生 BotMover（`GoToPoint`／`GoToByWay`）、SAIN、ORBIT（`MovementSystem.StartMovement`／`AssignPath`／`UpdateMovement` 用 `player.Move`；Ghost 與 Dormant Bot 跳過）、QB（`BotPathingHelpers.FollowPath` → `GoToByWay`）、LootingBots（`GoToPoint`）；
   - 如果採用 NavMesh Link，轉接器的角色會大幅縮小，請在第 5 節一起評估。
7. **效能分級（LOD）：** 只處理清醒、在玩家附近，或被標記為測試的 Bot；規劃與偵測有每幀預算。
8. **與舊核心並存：** F12 開關「Core v2（實驗）」；先讓 PIT 隊友在部分 edge 上使用，KPI 達到同等或更好後再取代；舊核心凍結在 RC163，只修阻擋問題。
9. **沿用 RC159 的觀測**，並擴充：狀態機轉移、仲裁決策、link 使用與失敗、效能量測。

---

## 7. 不要做的事
- 不要在 `FollowerTraversalTestRuntime.cs`（7.5 萬行）裡新增功能邏輯；需要讀取舊狀態時用唯讀橋接（參考 `FollowerDiagnosticsV2Bridge.cs`）。
- 不要在沒有執行器保護的情況下發布全域 NavMesh link（R8.3）。
- 不要用位移或傳送假裝成功；學習資料只記錄真實的原生成功。
- 不要刪除或改寫 `Data/Learning` 的既有學習資料。
- 不要 push，也不要自動安裝到遊戲資料夾。

---

## 8. 參考資料
- **Repo：** `D:\Games\SIT_DIR\mod or addon builds\Claude\Bot-Traversal`（分支 `4.1.6`，RC163 = commit `38f2e0e`）
  - `START_HERE_RC163_1.0.1_zh-TW.md`、`README_zh-TW.md`；RC159～RC162 的說明在 git 歷史中（`git show <commit>:START_HERE_RC16x_...`）
  - `QA/Analyze-RaidLog.py`：每局報告；`python -I QA/Analyze-RaidLog.py <log.jsonl>`
  - `src/CoreV2/`：MotionTelemetry、DiagnosticLevels、DiagnosticsSession、DebugOverlay、MovingLeaderFollow(Policy)、LocomotionCarry、TraversalRecoveryPolicy
- **原始總體規劃：** `D:\Games\SIT_DIR\mod or addon builds\Claude\BotTraversal-RC159-分析與總體規劃_zh-TW.md`（第 6 節是修訂版；請審核並更新）
- **第三方原始碼（zip）：** `D:\Games\SIT_DIR\mod or addon builds\Claude\`：`Assembly.zip`（Assembly-CSharp 反編譯碼）、`SPT-PitFireTeam-1.1.1.zip`、`ORBIT-3.1.0.zip`、`SPTQuestingBots-1.2.0.zip`、`SPT-LootingBots-1.8.0-spt-4.1.zip`、`botplacementsystem-csharp-2.1.0.zip`、`BlackDiv-1.3.1.zip`、`RUAFComeHome-1.2.1.zip`、`TacticalToasterUNTARGH-3.2.1.zip`、`spt-reflection.zip`；ABPS R4：`D:\Games\SIT_DIR\mod or addon builds\原檔\ABPS-2.1.0-SPT4.1.6-Source-Port-R4-BAT.zip`。解壓到暫存資料夾後再讀，不要在 repo 內解壓。
- **實機 log：** `D:\Games\SIT_DIR\SPT AKI 4.1.6\BepInEx\plugins\BotTraversal\Data\Logs\`（RC163 局：`20261110-161227-926-bigmap-g2.jsonl`），以及 `BepInEx\LogOutput.log`
- **學習資料：** 同資料夾下的 `Data\Learning\`（`bigmap.nativeproven.json` 等）

---

## 9. 請 Fable 5.2 產出的交付物（寫進 repo 的 `docs/`）
1. **`docs/CoreV2-Architecture_zh-TW.md`**：
   - 架構圖（模組、資料流、擁有權）；
   - 第 5 節 NavMesh Link 的查證結果與結論；
   - 狀態機定義（狀態、轉移條件、時間上限）；
   - 失敗仲裁表；擁擠、排隊與碰撞讓位設計；自救與泛化設計；轉接器設計；LOD 與效能預算；
   - 與舊核心並存及遷移的方式。
2. **`docs/CoreV2-Interfaces.md`**：主要 C# 介面與資料結構（命名空間 `BotTraversal.CoreV2.*`），以及和舊核心的唯讀橋接點。
3. **`docs/CoreV2-Roadmap_zh-TW.md`**：
   - RC 序列，每個 RC 都要可以獨立實機測試，並寫明驗收 KPI；
   - 涵蓋碰撞讓位、Core v2 執行、NavMesh Link（如果採用）、轉接器、F12 測試工具（含 BT server 元件與 ABPS 豁免 API）；
   - 每個 RC 建議的模型與 effort。
4. **原始總體規劃的審核意見：** 哪些保留、修改或刪除，以及理由。
5. **風險清單與待使用者確認的問題**（盡量少，只列真的需要使用者決定的事）。

設計完成後，實作建議改用 Opus 5.5 + high，依 Roadmap 逐 RC 進行，每個 RC 都要通過完整 QA 並做本機 commit。
