# Vault／Climb 舊核心契約對照表（G4，RC170 的前置條件）

撰寫於 RC169g 之後，模型 Sonnet 5.5。依 `CoreV2-QualityReview-RC169f_zh-TW.md` 的關卡 G4：新的執行器動工前，先列出舊核心對應的契約項目，逐項標明「移植／取代／刻意不做」和理由。這份文件只描述舊核心**現在實際在做什麼**，以及 Core v2 的 `VaultClimbExecutor` 該怎麼對應；RC170 實作時以它為準。

**資料來源：**
- 舊核心程式：`src/Core/FollowerCapabilityNativeObstacleHost.cs`（`TryBeginInjectedNativeVault`、`TryBeginLearningV32NativeEntryAcquisition`、`UpdateSharedNativeEntryAcquisition`、`TriggerNativeVaultScan`）、`FollowerCapabilityClimbIngressPolicy.cs`、`FollowerCapabilityIngressMotionPolicy.cs`、`FollowerCapabilityObstacleIngressPolicy.cs`，常數在 `FollowerTraversalTestRuntime.cs`。
- 學習資料（唯讀）：`Data/Learning/bigmap.nativeproven.json`（Customs，271 筆）。
- **讀過的範圍：** 上述函式完整讀過。沒有逐行讀的部分：輔助重播（`TryBeginAssistedTraversalReplay`）、受控 Vault 銜接橋（`TryBeginControlledVaultCrossingBridge`）、部分完成（`TryBeginPartialNativeVaultCompletion`）、完成後的著陸判定。這些在下面標為「未逐行確認」，RC170 動工前要補讀（見第 7 節）。

---

## 1. 結論

1. 舊核心執行 Vault／Climb 的核心做法有三步，**不是**重播示範動作：
   1. **取得入口：** 走到學習到的原始起點（`RawStart`）0.55 m 內，對準路線方向，速度和姿勢合格，並且穩定一小段時間。
   2. **注入學習到的參數：** 把 `NativeVaultParameters` 的高度、長度、後方比例、前進速度直接寫進動畫器，再設定 `DoVault` 或 `DoClimb`。**不經過引擎的偵測**（`TryVaulting`）。只能觸發一次（`NativeExecutorConsumed`）。
   3. **等引擎動作播完：** 觀察到 Vault／Climb 狀態，身體過到遠側。
2. 引擎的偵測函式 `MovementContext.TryVaulting` 只在**沒有學習參數時**使用，而且回傳 true 就代表**動作已經開始**，不是無副作用的檢查。路線圖 RC170 原本寫的「開始前用引擎自己的偵測確認可行」做不到無副作用，要改成下面第 5 節的做法。
3. 舊核心失敗後的三個後備動作（輔助重播、原生跳躍、前跳）都不適合搬進 Core v2（理由見第 4 節）。Core v2 失敗後走自己的仲裁者。
4. **`MotionSamples` 不是執行參數。** 它只是「這筆紀錄有被玩家實際示範過」的證明（至少 2 筆取樣加原生成功次數 > 0），以及輔助重播的資料。原生執行本身不使用它。

---

## 2. 學習資料欄位對照（Customs，`bigmap.nativeproven.json`）

| 類別 | 筆數 | 原生成功 ≥ 3 | `NativeVaultParameters` | `MotionSamples` | `ObstacleFingerprint` | `EgressSamples` | `ApproachMode` |
|---|---:|---:|---:|---:|---:|---:|---|
| Vault | 47 | 23 | 47 | 47 | 44 | 3 | Run 24、Walk 16、Sprint 7 |
| Climb | 40 | 29 | 40 | 40 | 40 | 40（1～4 個點） | Run 32、Walk 8 |
| Jump（RC171 再看） | 19 | 13 | 0 | 0 | 0 | 19 | Run 11、Sprint 8 |

- Vault：高度 0.37～1.10 m，長度 0.1～0.4 m，`AbsoluteForwardVelocity` 0～5.59；`MotionSamples` 每筆 14～48 個（中位數 18）；`TraversalDuration` 中位數 0.71 s（0.5～1.4）。
- Climb：高度 0.61～1.29 m，長度 0.1～0.8 m，`AbsoluteForwardVelocity` 0～3.2；`MotionSamples` 每筆 16～34 個（中位數 25）；`TraversalDuration` 中位數 1.24 s（0.72～1.5）。
- 兩類都沒有停穩端點以外的缺漏：`HasSettledStart`／`HasSettledEnd` 全部為真，`Disabled` 0、`FailedExecutions` 0。`Corridor`（`CorridorSamples`）都是 0，不像 WalkThrough；Vault／Climb 沒有路線，只有起點、終點、參數。
- 發布情況（`20261113-163008` 的 `link.edges`）：VaultClimb 47 條發布；沒發布的原因主要是原生成功不足 ≥ 3（Climb 9、Vault 15）、終點不在 NavMesh 上（Climb 8）。

| 欄位 | 舊核心怎麼用 | 決定 | Core v2 的做法與理由 |
|---|---|---|---|
| `NativeVaultParameters.Strategy` | 解析成 `EVaultingStrategy`；解析失敗時依 `Kind` 決定 Vault 或 Climb | **移植** | 決定設 `DoVault` 還是 `DoClimb`。 |
| `VaultingHeight`、`VaultingLength` | 寫進動畫器 `SetObstacleHeight`／`SetObstacleLength`；任何一個 ≤ 0.01 就拒絕（`native vault geometry is invalid`） | **移植** | 同樣的檢查，失敗屬於「沒嘗試的失敗」。 |
| `BehindObstacleRatio` | 寫進動畫器（不是有限值時用 0） | **移植** | 同上。 |
| `AbsoluteForwardVelocity` | 寫進動畫器（取 ≥ 0，不是有限值時用 0） | **移植** | 同上。 |
| `DemonstratedVaultingSpeed` | **刻意不複製**：引擎進入動作時依這隻 Bot 自己的負重與狀態重新計算 | **不做** | 沿用舊核心的決定；只記錄在事件裡。 |
| `VaultingPoint` | 只放進網路事件（讓其他客戶端看到動作） | **移植** | Fika 主機端需要發布同樣的事件，否則連線的玩家看不到動作。實作時要確認 `FollowerNativeVaultNetworkBridge` 是否可直接呼叫（見第 7 節）。 |
| `MotionSamples` | 證明用（≥ 2 筆＋原生成功 > 0 才算「學到的觸發邊界」）；輔助重播用；**不**用於原生執行的位置或時間 | **取代** | 不重播。Core v2 的 link 要發布本來就要求原生成功 ≥ 3，等於已涵蓋證明。只在記錄裡保留筆數。 |
| `ObstacleFingerprint`（名稱、圖層、邊界中心與大小） | **只用來放寬入口橫向容許值**：`障礙物沿垂直路線方向的半寬 − 0.32 m`，取下限（Vault 0.16、Climb 0.22）到上限 0.75 之間。`ObstacleFingerprint` 為空就用下限 | **移植（只有這一項）** | 同樣的公式。**沒有**「起步前確認障礙物還在」的檢查，那是 Core v2 的新增項目，不是舊核心的契約（第 5 節標明）。 |
| `EgressSamples`／`EgressSemanticSamples` | Climb 40／40 有；Vault 只有 3／47。用在落點與遠側判定（`VaultClimbFarSideEgressSlack` 0.24 m、`ClimbUpperLandingCaptureMaxPlanarDistance` 1.10 m）。**具體判定未逐行確認** | **取代，待實機確認** | Core v2 以 `SettledEnd`（停穩終點）加 NavMesh 落地檢查判定完成，和 Drop 一樣。Climb 的 `EgressSamples` 只當額外的出口候選點，不是必要條件。 |
| `ApproachSpeed`、`ApproachMode` | 示範時的接近速度與步態；Run／Sprint 會預設 `PreviousRunning`／`PreviousSprinting`；入口判定要求 Run／Sprint 狀態（Vault）或「已鬆開衝刺」（Climb）。**入口判定本身沒有看 `ApproachMode`** | **取代** | 入口只看第 3 節的動畫狀態規則，不看 `ApproachMode`；`ApproachMode` 只決定接近時是否先加速（Run／Sprint 的紀錄）。Walk 紀錄的 Vault 如何在 Run 狀態進入，待實測（第 7 節）。 |
| `ApproachDirection` | 取不到時的方向後備 | **移植** | 方向用 `RawEnd − RawStart` 的平面方向；太短（< 0.5）時用 `ApproachDirection`（Core v2 的 `PublishPolicy.AxisFor` 已經這樣做）。 |
| `RawStart`、`RawEnd` | 入口與出口的實際位置；入口判定都以 `RawStart` 為準 | **移植** | 目前匯入只保留 `Entry`／`Exit`（停穩端點）。**RC170 匯入要另外保留 `RawStart` 與 `RawEnd`**（Walk 類已經有，Vault／Climb 沒有，見第 6 節）。 |
| `TraversalDuration` | 作為預期時間 | **移植** | 已經是 `LearnedDuration`，進入 Execute 的時間上限（見第 5 節）。 |
| `SettledStart`、`SettledEnd` | 接近點與落點 | **移植** | 和 Walk／Drop 一樣：助跑點用 `SettledStart`，完成用 `SettledEnd`。 |

---

## 3. 入口容許值（舊核心實際的數字）

以 `RawStart` 為原點、`RawEnd − RawStart` 為前進方向。「前向投影」是身體相對入口沿前進方向的位置（負值在入口前面）。

| 項目 | Vault | Climb | 說明 |
|---|---|---|---|
| 離 `RawStart` 平面距離 | ≤ 0.55 m | ≤ 0.55 m | `InjectedNativeVaultEntryTriggerDistance` |
| 橫向偏離 | ≤ 學習到的容許值（下限 0.16，上限 0.75） | ≤ 學習到的容許值（下限 0.22，上限 0.75） | 公式見上表 `ObstacleFingerprint` |
| 朝向和路線方向的夾角 | ≤ **8°** | ≤ **12°** | `InjectedNativeVaultRollingMaxAlignmentAngle`／`EntryMaxAlignmentAngle` |
| 前向超過入口 | ≤ 0.10 m | ≤ 0.10 m | 超過就不算入口（已經太晚） |
| 步態 | 動畫狀態必須是 **Run 或 Sprint**（`runState`；走路狀態不行） | **已經鬆開衝刺**：不是 Sprint、不是 Transition、`IsSprintEnabled` 為假；**沒有**要求 Run | 兩者都要在地面（`IsGrounded`）、不在 Transition 狀態 |
| 前進動作證據 | 前向投影比起點多走 ≥ 0.08 m | 同左，**或**離入口 ≤ 0.30 m | `LearningV32EntryForwardMotionEvidence` |
| 學到的觸發邊界 | 前向投影 ≥ −0.24 m | 同左 | 有 `NativeVaultParameters`＋`MotionSamples ≥ 2`＋原生成功 > 0 才有（`TryGetLearningV374LearnedActuatorTriggerFrontier`，固定值 −`InjectedNativeVaultEntryStagingReleaseDistance`） |
| 穩定時間 | 達標後維持 `LearningV32EntryReadyStableSeconds`（要求「選定的路線步驟」時當場接受） | 同左 | |
| 高度 | — | 離 `RawEntry.y` 的高度差 ≤ 0.40 m | `ClimbIngressPolicy.Capture` |

**接近階段（走到入口前）：**
- 開始整理入口的距離 0.95 m（`StagingDistance`），整理角度 24°，整理完成釋放距離 0.24 m。
- 入口取得逾時 1.10 m 基礎值，依離入口距離延長（最多 4.25 s）；0.55 s 沒有任何進展就放棄；整個入口收斂最多 4.0 s、無進展 1.2 s、最多 2 次修正循環。
- 入口接近的速度上限（通用的 `ApproachSpeed`，跳躍／Vault／Climb 共用）：已對準時 0.85～1.0 m/s，沒對準時 0.35～0.80 m/s；有「精準」旗標時改用 `RouteRetryPolicy.ReturnSpeed`。**這是否適用於 Vault 的 Run 狀態要求，我沒有逐行確認**：Vault 要求 Run／Sprint 狀態，卻有速度上限，兩者如何同時成立（引擎的 Run 狀態在低速輸入時仍然成立？）要在實機用測試 Bot 量（第 7 節第 4 項）。
- Climb 的路線檢查（`ClimbIngressPolicy.Target`）：入口前方路徑有淨空射線、路徑長度 ≤ 直線距離 × 1.25 + 0.10 m、高度差 ≤ 0.40 m。

**Core v2 的對應：**
- 助跑與走進入口用 `NavRoute`（RC169g）沿 NavMesh 轉角走；入口整理的速度規則用上面的數字。
- **Vault：** 入口時動畫狀態要是 Run 或 Sprint（舊核心的判定），即使這筆紀錄的 `ApproachMode` 是 Walk（Customs 的 Vault 有 16 筆）。Core v2 照舊核心，但這一條最可能和 Core v2 的 `MotionDriver` 不相容（它的移動速度、步態寫入方式和 PIT 不同），所以 RC170 第一步先用測試 Bot 量「MotionDriver 以多少輸入會進入 Run 狀態」。**Climb：** 入口前（約 1.2 m，舊核心的減速距離）鬆開衝刺，入口時不是 Sprint。
- 達標判定**以 `RawStart` 為準**，不是 `Entry`（停穩起點）。這正是 RC169f 在 Walk 學到的教訓（接近點和實際入口不同）。

---

## 4. 起步前、執行中、失敗後

| 階段 | 舊核心 | 決定 | Core v2 |
|---|---|---|---|
| 起步前：參數合法 | 高度、長度 > 0.01，有限值；否則 `native vault geometry is invalid` | **移植** | 失敗屬「沒嘗試」，交仲裁者；不進入嘗試。 |
| 起步前：只能一次 | `NativeExecutorConsumed`：同一個嘗試只觸發一次，重複觸發被擋下並記錄 | **移植** | 每個 Execute 只注入一次；重試是新的嘗試。 |
| 起步前：路線身份 | 必須仍是同一個學習步驟（`EdgeId`、`RawEntry`、`RawExit` 沒變） | **移植** | 租約（`MotionLease`）加 edge 身份檢查。 |
| 起步前：身體 | `ValidateProbePreconditions`（未逐行確認內容） | **待確認** | RC170 動工時補讀。 |
| 起步前：障礙物還在 | **沒有** | **新增（非舊核心）** | 入口前以膠囊／射線朝前進方向掃描，結果碰到的物件名稱記錄下來，和 `ObstacleFingerprint.Name` 比對只做記錄（比照 RC169f 的路線檢查：先記錄，之後視資料決定要不要強制）。 |
| 觸發 | 先停掉 BotMover、清除輸入、關掉衝刺、看向路線方向，再注入參數並設定 `DoVault`／`DoClimb`；同時移除左手持物（`PlayerRemoveLeftHandItem`）並發布網路事件 | **移植** | 這些全部是引擎要求的前置動作，順序照舊核心。 |
| 執行中 | 進入 `WaitingForState`，等引擎動作狀態出現；出現後等完成 | **移植** | 狀態逾時與整體逾時見下。 |
| 逾時 | 狀態進入 0.35 s（玩家驗證路線）；執行 2.25 s；`NativeExpired`：超過 max(12 s, 跨度 × 2 + 6) 或 4 s 沒進展 | **取代** | Core v2 用 `AgentStateMachine.Budget`（已經有 `LearnedDuration`＋緩衝）。Vault 0.5～1.4 s、Climb 0.7～1.5 s，所以上限用 `LearnedDuration` 的倍數加固定緩衝，並在動作狀態出現前以 0.35 s 為「沒有進入狀態」的失敗。 |
| 完成 | 身體過到遠側（出口前後 0.24 m 內）、地面穩定；出口附近容許 0.72 m；`NativeTraversalRunOut`（動作後仍向前滑行） | **取代** | 完成＝`SettledEnd` 平面 ≤ 0.6 m 且落地穩定且在 NavMesh 上（和 Drop 的 `Landed` 同一套規則）。 |
| 失敗：引擎拒絕（`TryVaulting` 回 false） | 轉成「輔助重播」→「原生跳躍」→「前跳」，最後才放棄 | **不做** | Core v2 不用 `TryVaulting`。 |
| 失敗：輔助重播 | 用玩家示範的 `MotionSamples` 驅動身體；最後的失敗才用精確出口傳送 | **不做** | 不重播、一般 Bot 不傳送（測試 Bot 才有傳送，走仲裁者的既有步驟）。 |
| 失敗：原生跳躍 | 有些矮圍籬引擎的 Jump 可以過 | **之後再看** | RC171 的 `JumpExecutor` 做好後，可以當作仲裁者的一個「換類別」步驟，不屬於 RC170。 |
| 失敗：前跳（`SafeForwardHop`） | 合成的碰撞前跳 | **不做** | 合成動作，沒有原生證據。 |
| 失敗後處置 | 連續失敗 ≥ 4 次、嘗試 ≥ 8 次且原生成功率 < 0.45 時，永久抑制這條 link（`LearningV322PersistentSuppression`）；Vault／Climb 跨越中恢復最多 1 次 | **取代** | 逐條隔離在 RC171 做；RC170 先走仲裁者（重試一次 → 繞路 → 測試 Bot 才傳送）。 |

---

## 5. RC170 `VaultClimbExecutor` 的規格（由這份對照表得出）

1. **匯入：** Vault／Climb edge 新增 `RawStart`、`RawEnd`、`NativeVaultParameters`（策略、高度、長度、後方比例、前進速度、`VaultingPoint`）、`ApproachMode`、`ApproachSpeed`、`ObstacleBounds`（半寬）。`Entry`／`Exit` 仍是停穩端點。參數缺漏或不合法的 edge 不發布，並在 `link.edges` 寫明原因（`vaultParametersInvalid`）。
2. **狀態：** 沿用 Walk／Drop 的狀態機：`Tracking → Queue → Approach → Execute → Exit → Rejoin`。Approach 走到助跑點（`SettledStart`）後，Execute 內部分兩段：
   1. **入口取得（`EntryAcquire`）：** 沿 NavMesh 轉角走到 `RawStart`，按第 3 節的速度與容許值，達標後穩定（比照舊核心）。
   2. **注入（`Inject`）：** 單次。注入後身體完全交給引擎動作，Core v2 不寫任何輸入（符合零輸入規則：這是引擎動作期間，不算停止）。
3. **入口取得失敗：** `NoAttempt`（入口對位不達標、0.55 s 無進展、4.0 s 逾時、2 次修正用完），交給仲裁者；仲裁者的「重新接近」就是舊核心的修正循環。
4. **失敗記錄（G6，第一版就要有）：** `v2.agent.failure` 的 `vault` 欄位：階段（`EntryAcquire`／`Inject`／`InState`／`Landing`）、離 `RawStart` 距離、橫向、前向投影、夾角、步態、`grounded`、動畫狀態、是否注入過、動作狀態是否出現、落點離 `SettledEnd` 的距離。`v2.agent.crossing` 記錄注入當下的入口樣本（舊核心也有同樣的 `learningV365ActuatorExecutionAlignmentSample`）。
5. **模擬（G8）：** 每一種進入 Execute 的路徑都要有：直接接手、排隊放行、重試／重新接近；對位容許值要有邊界案例（剛好 8°／12°、剛好 0.55 m、超過 0.10 m 的前向、Sprint 中進入 Climb）。
6. **逐條驗收：** F12 逐條測試工具（RC169h 已完成：`LinkSweepPolicy`／`TestLinkSweep`）目前只測 Walk、Drop。RC170 要把 `LinkSweepPolicy.Executable` 納入 Vault／Climb，起點改為 `RawStart` 前方的接近點（舊核心的助跑點，約 3～5 m），RC170 的驗收直接用它的結果。

**驗收（沿用路線圖）：** Vault、Climb 各通過 ≥ 15 次，成功率 ≥ 95%，且**每一條 link 各自**嘗試 ≥ 3 次時 ≥ 90%（G1）。

---

## 6. 目前 Core v2 的缺口（以程式為準）

- `TraversalGraph.cs` 匯入 Vault／Climb 時只保留 `Entry`／`Exit`／`Axis`／`LearnedDuration` 與原生成功數；沒有 `RawStart`／`RawEnd`、`NativeVaultParameters`、`ApproachMode`、`ObstacleFingerprint`。
- `AgentHost.UsableClassMask` 目前只有 Walk 與 Drop；`VaultClimb` 與 `Jump` 發布了 link 但沒有執行器，所以只有 F12 測試 Bot 的查詢看得到，一般 Bot 看不到。
- 已經可以重用：`NavRoute`（入口整理）、`LanePolicy` 的入口判斷概念（`EntryGateNeeded`）、`AgentStateMachine` 與仲裁者（`FailureLadder` 的 `VaultClimb` 可救援）、`PortalAdmission`（排隊）、`WalkPolicy.StagingDistance`。

---

## 7. 動工前還要確認的事（RC170 第一步）

1. 補讀舊核心的 `ValidateProbePreconditions`、`TryBeginPartialNativeVaultCompletion`、`TryBeginControlledVaultCrossingBridge` 以及完成後的著陸判定，補上第 4 節標「待確認」的項目。
2. 確認 Core v2 寫動畫器參數的方式：舊核心透過「控制點目錄」（`R1-…` 編號的包裝函式）寫入，Core v2 的 `MotionDriver` 是單一寫入者；要決定動畫器參數是經過 `MotionDriver` 還是直接呼叫，並維持「Core v2 只有一個寫入者」的規則。
3. 確認網路事件（`FollowerNativeVaultNetworkBridge.Publish`）可以從 Core v2 呼叫；Fika 主機端若沒發布，連線玩家看不到 Bot 做動作。
4. 以測試 Bot 實測 **Run 狀態與入口對位的實際分布**（`MotionDriver` 以哪個輸入速度進入 Run；離 `RawStart` 距離、夾角），再決定 8°／12° 是否要照搬；舊核心的數字是針對 PIT 隊友的跟隨路徑調出來的，Core v2 的 NavMesh 轉角路徑到入口時的夾角分布可能不同。

**RC170 的處理結果：**
1. **`ValidateProbePreconditions`：** 已讀。舊核心檢查五件事：不在 traversal 動作中、不在戰鬥、不在開門、不在治療、手上沒有手榴彈。
   - 戰鬥：Core v2 的 Agent 本來就會暫停（`SuspendReason.Combat`）。
   - 其餘四項：由 `VaultClimbExecutor.BodyBusy` 在注入前檢查，任一成立就記為 `vaultBodyBusy`，算作沒有嘗試。
   - 入口條件另外檢查 `Transition` 狀態與 `grounded`。
2. **動畫器寫入：** 經過 `MotionDriver.InjectVault`，維持「只有一個寫入者」：
   - 動畫器的寫入只出現在 `MotionDriver.cs`；
   - 注入的呼叫點只有 `AgentVault.cs`；
   - QA 第 16 節有釘點。
3. **網路事件：** `FollowerNativeVaultNetworkBridge.Publish` 可以在 assembly 內呼叫，目前沒有訂閱者，和舊核心相同。Fika 連線玩家能否看到動作，仍要實機確認。
4. **Run 狀態分布：** 先照搬 8°／12°。每次注入都由 `v2.agent.vault` 記錄入口取樣（距離、前後、橫向、面向、身體狀態、是否衝刺、速度），第一局之後再決定要不要調整。

---

## 8. RC170 的設計決定（和第 5 節規格不同的地方）

- **助跑點：** 規格寫「Approach 走到 `SettledStart` 為助跑點」，但實際資料的 `SettledStart` 幾乎等於 `RawStart`，站在那裡就沒有距離可以助跑。改成在 Execute 內部增加 LeadIn：
  - 倒退到 `RawStart` 後方 1.2 m，倒退時面向障礙物，進 RunIn 時不必原地轉身；
  - 只從 NavMesh 取高度，不讓取樣點離開行進線，也不退回 staging。
- **注入前不停 BotMover：** Agent 接手時 BotMover 已經暫停，Rejoin 要接續它的路徑，所以注入時只清輸入（`StopIntent.NativeAction`）、放開衝刺。
- **衝刺：** Vault 也在 LeadIn／RunIn 放開衝刺。舊核心 Vault 要求 Run 或 Sprint 狀態；放開衝刺後仍然是 Run 狀態，可以滿足這個條件。
- **注入後的等待：**
  - 0.35 s 內沒有動作狀態、身體也沒有往前動，就算 `vaultNoState`；
  - 身體有往前動時，最多等 1.2 s（舊核心 V3.82 的「pending」規則）；
  - 判定失敗時清掉 `DoVault`／`DoClimb`。
- **強制失敗測試工具：** 引擎動作可能控制身體期間（Injected、InState、Landing）不觸發，避免在動作中搶回控制。
- **Execute 時間預算：** `EntryBudget(1.2 + 1.5) + learned × 2 + 1 + 3`，限制在 8～18 s。
