# Jump 舊核心契約對照表（G4，RC171 的前置條件）

撰寫於 RC171 動工前，模型 Opus 5.5。依 `CoreV2-QualityReview-RC169f_zh-TW.md` 的關卡 G4：新的執行器動工前，先列出舊核心對應的契約項目，逐項標明「移植／取代／刻意不做」。格式比照 `CoreV2-VaultClimbContract_zh-TW.md`。

**資料來源：**
- 舊核心程式：
  - `src/Core/FollowerTraversalTestRuntime.cs`：觸發 `TryJump` 的地方（`MovementContextTryJump`）、起跳常數（`LearningV350JumpTakeoffHorizon*`、`LearningV352JumpTakeoffCorridor*`、`LearningV354JumpActuatorLead*`、`ProbeJump*`、`JumpLanding*`）、`GetLearningV329RequiredJumpTakeoffSpeed`、`IsLearningV329JumpTakeoffMomentumReady`、`IsLearningV449JumpInsidePhysicalTriggerHorizon`、`TryTriggerLearningV354RollingJumpActuatorLead`。
  - `src/Core/FollowerCapabilityActuationHost.cs`／`FollowerCapabilityActuationPolicy.cs`（`CanDispatchNativeJump`、`JumpWindow`、`PrepareJump`）。
  - `src/Core/FollowerCapabilityApproachHost.cs`（`GetCapabilityJumpApproachPlan`）、`FollowerCapabilityProbeLocomotionHost.cs`（步態）、`FollowerCapabilityFrontierPolicy.PreparationLead`。
- EFT（dnlib 讀 `Assembly-CSharp.dll`）：`MovementContext.TryJump`、`MovementContext.CanJump`、`JumpPlayerState.Enter`／`ProcessJumpMovement`／`EnableSprint`。
- 學習資料（唯讀）：`Data/Learning/bigmap.nativeproven.json`（Customs）的 19 筆 Jump。
- **讀過的範圍：** 上述函式與常數。沒有逐行讀的部分：V4.29 的原子預約（`TryConsumeLearningV429AtomicJumpAdmission`）、冷啟動 Run 試跳（`TryConsumeCapabilityColdRunJumpTrial`）、`JumpLanding` 卡住修復（`FollowerCapabilityGeneralRecoveryHost`）。這三個都屬於舊核心「寫入者授權」與「卡住修復」的結構，Core v2 已經有自己的租約與仲裁者，所以不搬。

---

## 1. 結論

1. 舊核心執行 Jump 的做法只有一個原生動作：**用學到的步態（Run 或 Sprint）沿路線跑向起跳點，在起跳窗口內呼叫一次 `MovementContext.TryJump()`**，之後讓 EFT 的跳躍狀態帶著身體飛過去。
   - 沒有學到的動畫參數可注入（`NativeVaultParameters` 全部是 null），也沒有示範軌跡（`MotionSamples` 全部是空的）。
2. **EFT 的跳躍不會自己往前跳。** `JumpPlayerState.Enter` 讀進入當下的移動輸入與移動方向，記下「起跳方向」和「起跳速度」；空中只能沿起跳方向調整速度大小：
   - 輸入和起跳方向相同：維持 `max(AIR_MIN_SPEED, 起跳速度 × AIR_CONTROL_SAME_DIR)`；
   - 沒有輸入或側向：`起跳速度 × AIR_CONTROL_NONE_OR_ORT_DIR`；
   - 反向：`起跳速度 × AIR_CONTROL_BACK_DIR`。
   - 前一個狀態不是移動狀態時，起跳方向的速度是 0（原地跳）。
   所以**起跳前的助跑速度與方向決定跳多遠**，這就是舊核心所有起跳門檻的原因。
3. `TryJump()` 本身沒有回傳值：體力（`Physical.CanJump`）或身體狀況（`CanJump`：沒有骨折等 128／256／512 狀況）不允許時，什麼都不做。要靠「之後有沒有進入 `Jump` 狀態」判斷。
4. 舊核心後來（V4.14）確認：**玩家示範的接近速度（`ApproachSpeed`，例如 Sprint 5.4 m/s）不能當成 Bot 的速度門檻**，只保留「起跳時要有 ≥ 1.10 m/s 的滾動速度」和「Sprint 示範的 edge 要在 Sprint 狀態起跳」。
5. 舊核心失敗後的「改成 Vault」後備（`FallbackJumpToVault`）不搬：Core v2 失敗後走自己的仲裁者。

---

## 2. 學習資料欄位對照（Customs，`bigmap.nativeproven.json`）

| 項目 | 數值 |
|---|---|
| 筆數 | 19（`HasSettledStart`／`HasSettledEnd` 全部為真，`Disabled` 0） |
| 原生成功 ≥ 3 | 13 |
| `ApproachMode` | Run 11（速度 2.5～3.6 m/s）、Sprint 8（4.7～5.5 m/s） |
| `RawStart` → `RawEnd` 平面距離 | 1.05～6.94 m；Run 的多半 3.9～4.6 m，Sprint 的 1.1～6.9 m |
| `TraversalDuration` | 0.33～1.42 s |
| `NativeVaultParameters`／`MotionSamples`／`ObstacleFingerprint`／`CorridorSamples` | 全部沒有 |
| `EgressSamples` | 19 筆都有（1～8 個點）；多數只有落點 1 個 |
| `PlayerValidated` | 19 筆都是 |

- **`RawStart` 是玩家按下跳躍的位置，`RawEnd` 是落地接觸點。** `SettledStart` 幾乎等於 `RawStart`；`SettledEnd` 多數在 `RawEnd` 0.2～0.8 m 內，但有 3 筆差很多（例如 (-6.63, 0.73, 8.96) 落地後又往下走到 (-3.33, -1.12, 7.10)）：那是「跳上去再下來」的串接，屬於連鎖動作（RC171b）。
- 發布情況（RC170j 的 `link.edges`）：Jump 發布 10 條（#88、89、90、96、97、99、100、101、102、104），但執行器遮罩沒有 Jump，所以從來沒有 Bot 走過。沒發布的原因：原生成功不足、舊核心多半失敗、停穩點被擋、從未成功。

| 欄位 | 舊核心怎麼用 | 決定 | Core v2 的做法與理由 |
|---|---|---|---|
| `RawStart` | 起跳點；前向投影、橫向偏離都以它為原點 | **移植** | 匯入時保留（新的 `JumpData.RawStart`）。起跳窗口以它為準，不是停穩點。 |
| `RawEnd` | 跳躍方向（`RawEnd − RawStart`）與落地判定 | **移植** | 方向用 `RawEnd − RawStart` 的平面方向，太短（< 0.3 m）時用 edge 的軸。落地判定用它的投影距離。 |
| `ApproachMode` | Sprint 示範：起跳時要在 Sprint 狀態（除非這隻 Bot 已經用 Run 成功過）；Run：Run 或 Sprint 都可以 | **移植** | Sprint 的 edge 助跑時開衝刺、起跳要 Sprint 狀態；Run 的 edge 助跑不開衝刺、Run／Sprint 狀態都可以起跳。「Bot 自己用 Run 成功過」的學習不搬（Core v2 不寫學習資料）。 |
| `ApproachSpeed` | V4.14 之前當速度門檻；之後只記錄 | **不當門檻** | 只記錄在事件裡，方便比對 Bot 的起跳速度。 |
| `ApproachDirection` | 方向後備 | **移植** | 已經是 `PublishPolicy.AxisFor` 的後備。 |
| `TraversalDuration` | 預期時間 | **移植** | `LearnedDuration`，用在 Execute 時間上限。 |
| `SettledStart`、`SettledEnd` | 接近點與落點 | **移植** | 和其他類別一樣：助跑點（staging）由 `SettledStart` 往回 2.0 m，完成點（settle）由 `SettledEnd` 往前 1.2 m。 |
| `EgressSamples` | 落點／遠側判定的輔助 | **不做** | 多數只有 1 個點（就是 `SettledEnd` 附近），落地判定用 `RawEnd` 投影與 settle 就夠。 |

---

## 3. 起跳窗口（舊核心實際的數字）

以 `RawStart` 為原點、跳躍方向為前進方向。「前向投影」是身體相對起跳點的位置（負值在起跳點前面）。

| 項目 | 數值 | 舊核心常數 |
|---|---|---|
| 前向投影下限（起跳提前量） | ≥ −clamp(速度 × 0.10 s, 0.10, 0.42) m | `LearningV350JumpTakeoffHorizon*`（V4.49 的實體起跳窗口） |
| 前向投影上限（超過起跳點） | ≤ +0.16 m；超過就是「錯過起跳點」 | `LearningV352JumpTakeoffCorridorMaxForwardOvershoot` |
| 橫向偏離 | ≤ 0.36 m | `LearningV352JumpTakeoffCorridorMaxLateral` |
| 身體朝向和跳躍方向 | dot ≥ 0.955（約 17°） | `LearningV352JumpTakeoffCorridorMinFacingDot` |
| 移動方向和跳躍方向 | dot ≥ 0.94（約 20°） | `LearningV352JumpTakeoffCorridorMinMovementHeadingDot` |
| 平面速度 | ≥ 1.10 m/s | `RollingTraversalMinSpeed` |
| 狀態 | 在地面、`CanJump`、Run 或 Sprint（Sprint 示範要 Sprint）；不是 Transition | `CanDispatchNativeJump` |
| 呼叫 `TryJump` 後等跳躍狀態 | 0.65 s | `ProbeJumpStateEnterTimeout` |

**助跑（起跳窗口之前）：**
- 舊核心在離起跳點 `max(0.95, 速度 × 0.27)` m 內開始「起跳準備」（`PreparationLead`），之前只是一般的路線移動，速度沿用 BotMover 的步態。
- 起跳時**不凍結 BotMover**，讓它的水平移動延續到起跳與空中（`ExclusiveMoverGate = false`）。
- V1.3.3 曾在起跳與空中強制寫 `InputDirection = Vector2.up`，結果出現好幾公尺的「空中滑行」，之後改成**不寫輸入**、只靠 BotMover 原本的移動。

**Core v2 的對應：**
- 助跑由 Core v2 自己驅動（BotMover 在代理接手期間是暫停的）：沿 `RawStart` 的路線用純追蹤（pure pursuit）跑，Sprint 的 edge 開衝刺，Run 的 edge 關衝刺、速度 1.0。
- 太靠近起跳點（不夠助跑）、已經超過、或離路線太遠時，先走回助跑起點（`RawStart` 往回 Run 1.6 m／Sprint 2.4 m），比照 Vault 的 LeadIn。
- **空中的輸入：** EFT 的跳躍只用輸入調整「沿起跳方向的速度大小」，方向不會被輸入改變。玩家示範時是按住前進鍵跳的，所以 Core v2 在空中**維持沿跳躍方向的前進輸入**（和示範一致，`AIR_CONTROL_SAME_DIR`）。V1.3.3 的空中滑行發生在起跳速度很低時（`AIR_MIN_SPEED` 把速度撐上去）；Core v2 起跳一定要 ≥ 1.10 m/s 的滾動速度，所以不會出現。這一條和舊核心不同，記錄為 **取代**。

---

## 4. 起步前、執行中、失敗後

| 階段 | 舊核心 | 決定 | Core v2 |
|---|---|---|---|
| 起步前：資料 | 有 `RawStart`、`RawEnd` | **移植** | 匯入時沒有就不發布（`jumpDataMissing`）。 |
| 起步前：只能一次 | `JumpAttempted`／`NativeExecutorConsumed`：同一個嘗試只呼叫一次 `TryJump` | **移植** | 每個 Execute 只呼叫一次；重試是新的嘗試。 |
| 起步前：身體 | 不是 Vault／Climb 動作中、沒在開門、沒在治療、手上不是手榴彈 | **移植** | 和 Vault 相同的 `BodyBusy`。 |
| 起步前：能衝刺 | Sprint 示範但身體不能衝刺（`CanSprint` 假、蹲姿） | **移植** | Sprint 的 edge 助跑 1.5 s 內進不了 Sprint 狀態就算「沒嘗試」（`jumpCannotSprint`），交仲裁者。 |
| 觸發 | 看向跳躍方向，`MovementContext.TryJump()`，不凍結移動 | **移植** | `MotionDriver.TryJump`：先確認 `Physical.CanJump` 與 `CanJump`，不允許時記錄原因（`jumpRefused:stamina`／`jumpRefused:condition`），屬於「沒嘗試」。 |
| 執行中 | 等 `Jump` 狀態（0.65 s）；空中；落地 | **移植** | `Triggered`（0.65 s 內要看到 `Jump` 狀態或離地，否則 `jumpNoState`）→ `Airborne` → `Landing` → `Settling`。 |
| 錯過起跳點 | `MissedJumpWindow`：超過起跳點 +0.16 m 還沒起跳，不再重新解讀成可跳 | **移植** | 回到助跑起點重跑（修正），最多 2 次，之後 `jumpTakeoffMissed`（沒嘗試）。 |
| 落地 | `JumpLanding` 自然放手 0.85 s、0.65 s 無進展就修復、2.25 s 強制恢復 | **取代** | 空中最多 3 s（`airborneTimeout`）；落地穩定（比照 Drop 的 `LandingStableSeconds`）後檢查：落點低於 `RawEnd`／settle 1.0 m 以上＝掉下去（`jumpFellShort`）；前向投影不到跳躍距離一半＝沒跳過去（`jumpLandedShort`）；否則走到 settle 點完成。 |
| 失敗：改成 Vault | `FallbackJumpToVault` | **不做** | 交仲裁者。 |
| 失敗後處置 | 永久抑制（`LearningV322PersistentSuppression`） | **取代** | 仲裁者與類別冷卻（每條 edge 的隔離屬於 RC171b 的「被困偵測」）。 |

---

## 5. RC171 `JumpExecutor` 的規格（由這份對照表得出）

1. **匯入：** Jump edge 新增 `JumpData`：`RawStart`、`RawEnd`、`ApproachMode`、`ApproachSpeed`。沒有就不發布（`jumpDataMissing`）。
2. **狀態：** 沿用狀態機 `Tracking → Queue → Approach → Execute → Exit → Rejoin`。Execute 內部：
   1. `LeadIn`：太近／超過／偏離路線時，走回助跑起點（速度 0.6）。
   2. `RunUp`：沿路線跑向 `RawStart`（Sprint 的 edge 開衝刺），身體轉向跳躍方向。
   3. 起跳窗口達標（第 3 節）→ `TryJump` 一次 → `Triggered`。
   4. `Airborne`：維持沿跳躍方向的前進輸入。
   5. `Landing`：落地穩定後檢查落點。
   6. `Settling`：走到 settle 點（或確認已在出口側）。
3. **沒嘗試（`NoAttempt`）：** 助跑失敗（逾時、無進展、修正用完）、不能衝刺、身體忙、EFT 拒絕跳躍。交仲裁者，仲裁者的「重新接近」就是舊核心的修正循環。
4. **失敗記錄（G6）：** `v2.agent.jump`（起跳當下的前向、橫向、朝向、移動方向、速度、狀態、是否衝刺、提前量）；`v2.agent.result`／`v2.agent.failure` 的 `jump` 欄位：階段、修正次數、被哪條門檻擋住（`blocks`）、起跳樣本、空中時間、落點前向、離 settle 距離。
5. **模擬（G8）：** QA 第 26 節：起跳窗口每一條門檻的邊界、Sprint／Run 的步態規則、錯過起跳點、落地判定（掉下去／沒跳過去／完成）、時間上限、執行器遮罩、逐條測試納入 Jump。
6. **逐條驗收：** `LinkSweepPolicy.Executable` 納入 Jump；F12 的 Link 提示不再標「不測」。

**這版不做（RC171b）：**
- 連鎖動作（下一個 link 在 6 m 內時，Exit 直接接到下一個 Approach）。
- 被困偵測 `v2.stranded` 與「被困一次就隔離那條 edge」。
- 路線檢查強制化（前方有實體就不嘗試）。
- 一般 Bot 的 Jump 開關：目前只有 F12 測試 Bot 看得到 link（`TestBotTargets.Holds`），一般 Bot 的開關要等 RC172 的範圍切換。

**驗收（沿用路線圖）：** Jump 通過 ≥ 15 次，成功率 ≥ 90%（G1：每一條 link 嘗試 ≥ 3 次時各自 ≥ 90%）。
