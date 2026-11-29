# Bot Traversal Core v2：架構設計

> 依據 `docs/CoreV2-Handoff-Fable52_zh-TW.md` 產出。基準：RC163（commit `38f2e0e`）。
> 相關文件：`CoreV2-Interfaces.md`（介面）、`CoreV2-Roadmap_zh-TW.md`（RC 序列）、`CoreV2-PlanReview-Risks_zh-TW.md`（原規劃審核、風險、待確認事項）。
> 本文件只做設計，沒有修改任何程式。第 2 節的查證結果都來自實際讀取的反編譯碼、模組原始碼與已安裝的 DLL，每一項都標明出處。

---

## 0. 一頁結論

1. **採用 NavMesh Link，但做成「私有 link」。** Link 仍然用 Unity 的 `NavMesh.AddLink` 發布，但放在 BT 專用的 NavMesh area 上，並在 `NavMesh.CalculatePath` 的入口加一道閘門：預設把這些 area 從所有尋路查詢中拿掉，只有「BT 確認有執行器可以接手」的 Bot，在自己腳下發出的查詢才看得到。
   - 沒有執行器的 Bot 完全看不到 link，行為和現在一模一樣。這正面解決了 R8.3（link 被不相干的 Bot 走到，掉出世界）。
   - 看得到 link 的 Bot，尋路由 Unity 自己完成，路徑會自然經過學到的捷徑。PIT、SAIN、ORBIT、QuestingBots、LootingBots 都不需要各自重新規劃路線。
2. **Core v2 的重心從「重播玩家路線」改成「在 Bot 自己的路徑上接手一小段」。** Bot 照原本的 AI 走自己的 NavMesh 路徑；路徑經過 link 時，Core v2 在 link 起點前接手，執行動作，再把控制權還回去。
3. **單一失敗仲裁者加上「8 秒保證」。** 所有恢復動作只有一個決策者，每一階都有前置條件和時間上限。另外有一個獨立的看門狗：任何 Bot 只要 8 秒內沒有朝目標前進（不動或走反方向），就強制進入確定的處置。
4. **先在不屬於 PIT 的 Bot 上建立 Core v2，PIT 隊友最後才切換。** 舊核心完全不碰非 PIT 的 Bot，所以兩套核心不會搶同一隻 Bot。PIT 隊友在切換前，先靠「8 秒保證」和碰撞讓位這兩個獨立元件改善體感。
5. **F12 測試工具提前做。** 沒有它就沒辦法在可控的情況下測試非 PIT 的 Bot。

---

## 1. 架構總覽

### 1.1 模組與資料流

```
┌────────────────────────────── 既有 AI（不修改它們的決策）──────────────────────────────┐
│  EFT 原生腦 / PIT / LootingBots / QuestingBots     SAIN 自己的移動器     ORBIT 自己的移動器 │
│  （都透過 BotMover 走路徑）                                                              │
└───────────┬───────────────────────────────────────────┬──────────────────┬───────────┘
            │ 尋路查詢 NavMesh.CalculatePath(mask = -1)   │                  │
            ▼                                            ▼                  ▼
┌────────────────────────── 拓樸層（CoreV2.Topology）──────────────────────────────────┐
│ NavQueryGate：查詢閘門。預設拿掉 BT area；查詢起點是「合格 Bot」時才保留它看得到的 area   │
│ PrivateLinkPublisher：把合格的 edge 發布成 link（起點＝助跑點，終點＝落地後的站穩點）     │
│ LeakDetector：任何不合格的 Bot 拿到含 link 的路徑 → 立刻換掉路徑並記錄；超過門檻全域停用   │
└───────────▲──────────────────────────────────────────┬───────────────────────────────┘
            │ 發布／撤銷／調整成本                        │ 路徑（含 link 的轉角）
┌───────────┴─────────── 知識層（CoreV2.Knowledge）┐    ▼
│ TraversalGraph：edge、幾何、信心分數              │  ┌────── 路徑感知層（CoreV2.Routing）──────┐
│ LegacyLearningImporter：唯讀匯入舊學習資料        │  │ IMovementConsumerAdapter × 3            │
│ EdgeValidator：端點是否在 NavMesh 上、通道淨空    │  │   BotMover／SAIN／ORBIT                  │
│ CandidateRecorder：玩家示範 → 候選 edge          │  │ RouteWatcher：路徑變更時找出「即將經過的   │
│ Generalizer／ObstacleProbe／Scanner              │  │   link」→ PlannedCrossing               │
└───────────▲──────────────────────────────────────┘  │ TrailRouteSource：PIT 隊友的後備路線      │
            │ 成功／失敗回報                            └───────────────┬─────────────────────┘
            │                                                          ▼
┌───────────┴──────────────────── 代理層（CoreV2.Agent）──────────────────────────────────┐
│ TraversalAgent（每隻 Bot 一個狀態機）                                                     │
│   Idle → Tracking → Queue → Approach → Align → Execute → Exit → Rejoin → 交還原本的 AI    │
│ MotionDriver：唯一的移動寫入者，含速度延續                                                 │
│ IEdgeExecutor：Walk／Drop／VaultClimb／Jump                                              │
└──────┬────────────────────────────┬────────────────────────────────┬───────────────────┘
       ▼                            ▼                                ▼
┌─ 協調層（CoreV2.Crowd）─┐  ┌─ 仲裁層（CoreV2.Arbitration）─┐  ┌─ 主機層（CoreV2.Host）────────┐
│ PortalAdmission：入口許可 │  │ FailureArbiter：唯一的失敗決策者│  │ AgentScheduler：合格判定、LOD、│
│ WaitSpotPlanner：等待位置 │  │ LivenessWatchdog：8 秒保證      │  │   每幀預算                    │
│ YieldController：碰撞讓位 │  │ RecoveryTeleport（橋接舊實作）  │  │ CoreSelector：一隻 Bot 只屬於  │
└──────────────────────────┘  └────────────────────────────────┘  │   一個核心                    │
                                                                   │ Diagnostics（沿用 RC159）     │
                                                                   └──────────────────────────────┘
```

### 1.2 擁有權規則

| 資源 | 唯一擁有者 | 說明 |
|---|---|---|
| 一隻 Bot 由哪個核心管 | `CoreSelector` | PIT 隊友在切換前歸舊核心；其他 Bot 歸 Core v2 或沒有人管。不會同時被兩邊管。 |
| Bot 的移動輸入 | `MotionDriver` 的租約（lease） | Agent 進入 Approach 時取得，Rejoin 結束時歸還。租約期間其他寫入者一律被擋下。 |
| 入口與通道 | `PortalAdmission` | 以 edge 為單位，依身體實際位置放行。 |
| 恢復動作 | `FailureArbiter` 的恢復票（`RecoveryTicket`） | 每隻 Bot 同時只有一張有效的票；舊票的任何目標立刻失效。 |
| Link 的發布與可見範圍 | `PrivateLinkPublisher`、`NavQueryGate` | 其他模組不能直接呼叫 `NavMesh.AddLink`。 |
| 學習資料 | `TraversalGraph` | v2 寫自己的檔案，舊檔只讀不寫。 |

---

## 2. NavMesh Link：查證結果與結論

### 2.1 查證結果（對應交接文件 5.3 的八個問題）

**問題 1：EFT 用什麼 areaMask？能不能用專用 area 隔離？**

- EFT 的 `Assembly-CSharp` 中有 62 處 `NavMesh.CalculatePath`，**全部都傳 `-1`（所有 area）**，沒有任何一處使用 `NavMeshQueryFilter`、`GetAreaFromName` 或 `SetAreaCost`。
  出處：`BotMover.cs:721`、`BotPathFinderCorePoints.cs:461, 568`、`BotGoToPointData.cs:37`、`BotPathController.cs:512–567` 等。
- 所以**單靠「把 link 放在專用 area」隔離不了任何人**，`-1` 一定會包含它。
- 但是 `NavMesh.CalculatePath(Vector3, Vector3, int, NavMeshPath)` 在這個 Unity 版本是一般的 managed 函式（IL 22 bytes，內部再呼叫 `CalculatePathInternal`），可以用 Harmony 加 prefix 改寫 `areaMask` 參數。出處：已安裝的 `EscapeFromTarkov_Data/Managed/UnityEngine.AIModule.dll`。
  - 22 bytes 超過 Mono 預設的 20 bytes 內聯上限，呼叫端不會把它內聯，所以 prefix 對所有呼叫端都有效。這一點會在 RC164 的實機探針中再確認一次。
- EFT 的 Bot 不使用 `NavMeshAgent` 移動（只有 `PlayerSpiritBase` 與 `UnityUtils` 提到它），所以不存在繞過 managed 函式的原生尋路。

**結論：** 「專用 area」加上「在 `CalculatePath` 入口加閘門」可以做到完全隔離。

**問題 2：其他模組用什麼 mask？**

| 模組 | 尋路呼叫 | 實際移動方式 | 出處 |
|---|---|---|---|
| PIT 1.1.1 | `NavMesh.AllAreas`／`-1` | `BotOwner.GoToPoint`、`Mover.GoToByWay`（BotMover） | `FollowAction.cs:880, 1021`、`FollowerWireMoveAction.cs:33` |
| SAIN 4.5.1 | 13 處，全部是 `int` 版本 | **自己的移動器**：`BotPathDataManual` 逐轉角前進，`PlayerMovementController.SetTargetMoveDirection` 直接呼叫 `Player.Move`；只對 `BotMover` 呼叫 `Stop()` | 已安裝的 `SAIN.dll`（以 Mono.Cecil 掃描呼叫關係） |
| ORBIT 3.1.1 | 45 處，全部 `NavMesh.AllAreas` | **自己的移動器**：`NavJobExecutor.Update` 在主執行緒批次算路徑 → `AssignPath` → `UpdateMovement` 用 `player.Move`；開始移動時 `Mover.Stop()` 並 `Pause = true` | `NavJobExecutor.cs:56`、`MovementSystem.cs:312, 1470` |
| QuestingBots 1.2.0 | `-1`／`AllAreas` | 自己算路徑後 `Mover.GoToByWay(corners, reach)`（BotMover） | `BotPathingHelpers.cs:33, 62` |
| LootingBots 1.8.0 | 不自己算 | `BotOwner.GoToPoint`（BotMover） | `LootingLogic.cs:178` |
| BlackDiv／RUAF／UNTAR | 不自己算 | 原生腦加 BigBrain layer（BotMover） | 原始碼中沒有任何尋路呼叫 |
| Waypoints 1.9.0 | `-1` | 開局 `RemoveAllNavMeshData` 後 `AddNavMeshData`（整張換掉）；另外把 `BotPathFinderCorePoints.FindPath` 改成直接呼叫 `CalculatePath` | 已安裝的 `DrakiaXYZ-Waypoints.dll` |

- 沒有任何模組使用 `NavMeshQueryFilter` 版本或 `NavMeshQuery`（job 版）。所有查詢都經過同一個 managed 函式。
- 所以「實際移動的方式」只有三種：**BotMover、SAIN 移動器、ORBIT 移動器**。這決定了轉接器只需要三個。
- 另外發現已安裝但交接文件沒列的模組：`K9Companion`（自己呼叫 `CalculatePath`，移動方式未知）、`tarkin-ladders`、`Hysocs-AdaptiveBotCulling`、`MoreBotsPlugin`、`DoorOverhaul`。處理方式見風險清單。

**問題 3：`NavMeshLinkData` 能設定什麼？**

已安裝的 Unity 版本提供 `startPosition`、`endPosition`、`costModifier`、`bidirectional`、`width`、`area`、`agentTypeID`，以及 `NavMesh.AddLink`／`RemoveLink`／`NavMeshLinkInstance.valid`。
- DropDown、Jump、Vault、Climb 用 `bidirectional = false`。
- `width = 0`，讓 link 的兩端是固定的點，路徑轉角會精確落在端點上，方便辨識。
- `costModifier ≥ 0` 時，link 的成本＝直線長度 × `costModifier`，可以每條 link 個別設定。

**問題 4：怎麼偵測路徑經過 link？**

- `NavMeshPath.corners` 經過 off-mesh link 時，link 的起點和終點會成為相鄰的兩個轉角。
- 所有經過 BotMover 的路徑最後都進到 `BotPathController.SetCurPath`（`GoToByWay`、`SetPath` 都呼叫它），目前走到第幾個轉角在 `AbstractBotPath._curIndex`。出處：`BotPathController.cs:223–282, 396`、`AbstractBotPath.cs`。
- SAIN：`BotPathDataManual.PathCorners`、`CurrentIndex`、`Destination`、`Id`。ORBIT：`Movement.Path`、`CurrentCorner`、`Target`、`PathRevision`。
- 做法：**只在路徑變更時掃描一次**。把相鄰轉角對照 link 端點的空間索引（XZ 0.35m、Y 0.8m 內算符合），結果存成「預定經過點」（`PlannedCrossing`）。之後每幀只比較 Bot 的轉角索引和距離，不再掃描。
- 「轉角確實包含 link 端點」這件事需要實機確認，列在 RC164 探針的檢查項目。

**問題 5：怎麼交接而不急停？**

- Link 的起點不放在障礙物入口，而是放在**入口後方的助跑點**；終點放在**落地後往前的站穩點**。
  - Bot 自己的路徑會把它帶到助跑點，下一個轉角的方向正好就是動作軸線，助跑空間內建在路徑裡。這直接避免了 RC160 的問題（被帶到入口上卻沒有助跑空間）。
- Bot 距離助跑點小於接手半徑（`max(1.5m, 速度 × 0.4 秒)`）時，Agent 取得移動租約。此時**不呼叫 `Stop()`**：轉接器只是讓原本的移動器暫停輸出，`MotionDriver` 用當下的速度向量接著走。
- 完成後的接回順序：
  1. **沿用原路徑**：把原路徑的轉角索引推進到 link 終點之後，原本的移動器直接繼續（不需要重新尋路，最快）。
  2. 路徑已經失效時：對原本的目的地重新發出移動請求。
  3. 都不行：放手，讓原本的 AI 自己重新規劃。
- 交接時 `MotionDriver` 持續輸出，直到原本的移動器寫出第一個非零輸入為止（上限 0.4 秒）。Exit 階段就先把身體轉向下一個轉角，避免 BotMover 衝刺時要先等轉到 45° 以內。

**問題 6：失敗時怎麼處理？**

| 層級 | 觸發 | 處置 |
|---|---|---|
| 單一 Bot 對單一 edge | 該 Bot 在這條 edge 失敗 | 冷卻 30 秒，再失敗 120 秒。冷卻期間該 Bot 的查詢看不到這一類 area，改走其他路。 |
| 單一 edge 的成本 | 任何失敗 | 最近失敗率換算成額外成本，重新發布 link（移除再新增）。 |
| 單一 edge 隔離 | 連續 3 次失敗，或 2 隻不同的 Bot 失敗 | 本局撤銷這條 link，信心分數下降並寫入檔案。 |
| 全域停用 | 出現無法換掉的外洩，或 Bot 掉出世界 | 本局撤銷所有 link，記錄原因，退回沒有 link 的行為。 |

**問題 7：哪些 edge 可以發布？**

共同條件：兩個端點都在 NavMesh 上（取樣距離 ≤ 0.3m）；助跑點到入口、出口到站穩點在 NavMesh 上是直線可達；沒有被停用；幾何合理（舊資料要看 `HasSettledStart/End`，沒有的不用）。

| Edge 種類 | 專用 area | 發布門檻 | 方向 | 看得到的 Bot |
|---|---|---|---|---|
| WalkThrough、PhysicalCorridor | `BT_WALK` | Bot 原生成功 ≥ 1 次，發布時通道膠囊掃描淨空 | 可雙向 | 所有合格 Bot |
| DropDown | `BT_DROP` | 原生成功 ≥ 2 次，落差在上限內，落點在 NavMesh 上 | 單向 | 所有合格 Bot |
| Vault、Climb | `BT_VAULTCLIMB` | 原生成功 ≥ 2 次，最近 5 次失敗率 ≤ 20% | 單向 | 所有合格 Bot |
| Jump | `BT_JUMP` | 原生成功 ≥ 3 次，最近 5 次失敗率 ≤ 20% | 單向 | 所有合格 Bot（F12 可對一般 Bot 關閉） |
| 玩家示範過、Bot 還沒驗證 | `BT_CANDIDATE` | 玩家完成示範且端點合格 | 依種類 | **只有示範者的 PIT 隊友**（由它們負責驗證） |

- 以 bigmap 現有的 265 條 edge 估算：DropDown 87、WalkThrough 75、Vault 47、Climb 39、Jump 17，全部都有 Bot 驗證紀錄。實際能發布的比例要看端點是否在 NavMesh 上，RC166 會量出來。
- 端點不在 NavMesh 上的 edge（例如車頂）不能發布成 link，只能由 PIT 隊友的後備路線使用（見第 7.4 節）。

**問題 8：方案比較**

| | A：全域 link 加通用執行器 | B：只有 Walk／Drop 走 link | C：私有圖規劃器，不用 link | **D：私有 link（採用）** |
|---|---|---|---|---|
| 做法 | Link 對所有 Bot 可見，每一種移動器都要有執行器 | 低風險的種類全域發布，其他用私有圖 | 攔截每個 AI 的目的地，自己算「NavMesh 段＋edge＋NavMesh 段」 | Link 加閘門，只有合格 Bot 看得到 |
| 所有 Bot 都能用 | 是 | 部分 | 要為每個模組寫攔截與重新規劃 | 是 |
| R8.3 風險 | 高：任何沒涵蓋到的移動器都會出事 | 中：Drop 仍會讓沒有執行器的 Bot 走下去 | 無 | 低：預設看不到，另有外洩偵測與全域停用 |
| 路徑品質 | Unity 原生 | 混合 | 自製規劃器，要自己處理成本與多段組合 | Unity 原生 |
| 解決「到不了玩家就卡住」 | 是 | 部分 | 是 | 是 |
| 交接流暢度 | 高 | 中 | 中：要取代原 AI 的路徑 | 高：沿用原 AI 的路徑 |
| 轉接器工作量 | 大而且必須做到滴水不漏 | 中 | 大 | 小：三個移動器各一個薄轉接器 |
| 依賴 | 無 | 無 | 無 | 對 Unity 函式的 Harmony prefix（RC164 實機確認） |

**結論：採用 D。** 如果 RC164 的探針顯示 D 的前提不成立（prefix 攔不到，或轉角不含 link 端點），退回 C；Core v2 的其他部分不受影響，因為 Agent 只認「預定經過點」，不在乎它來自 link 還是私有規劃器（見 `IRouteSource`）。

### 2.2 查詢閘門（`NavQueryGate`）的規則

```
Prefix(sourcePosition, ref areaMask):
    if 目前沒有任何已發布的 link: return            # 快速路徑，幾乎零成本
    if 有明確範圍（BT 自己的查詢）:
        allowed = 範圍指定的 area
    else:
        bot = 距離 sourcePosition 最近的 Bot（XZ ≤ 0.75m 且 |Δy| ≤ 1.2m，否則沒有）
        allowed = bot 是合格 Bot ? bot 看得到的 area : 0
    areaMask &= ~(所有 BT area 中不在 allowed 內的)
```

- **以查詢起點認 Bot。** 幾乎所有 Bot 的尋路都從自己腳下出發（包含事前的可達性檢查），所以不需要逐一 patch 每個模組的呼叫點。
- 比對的是**所有** Bot 中最近的那一隻，再看它是否合格。不合格的 Bot 即使站在合格 Bot 旁邊，也拿不到 link。
- ORBIT 的路徑是排隊後才計算，所以位置比對會保留每隻 Bot 最近 0.5 秒內的位置。
- **合格 Bot** 的定義：有對應的轉接器、在 LOD 範圍內、不是休眠或 Ghost、沒有被暫停（戰鬥、醫療等），而且對應種類的執行器已經啟用。
- 另外處理 `NavMeshQueryFilter` 版本的 `CalculatePath`（目前沒有人用，預防未來有人用）。
- 開局檢查場景中的 `NavMeshAgent`：有的話把它的 `areaMask` 去掉 BT area。

### 2.3 Link 的幾何與成本

- **起點（助跑點）：** 入口沿動作軸線往後退。距離依種類：WalkThrough 0.8～1.2m、DropDown 1.0m、Vault／Climb 1.2～1.5m、Jump 用學到的助跑距離。放不下時逐步縮短到最少 0.3m；入口本身不在 NavMesh 上就不發布。
- **終點（站穩點）：** 出口沿離開方向往前 0.8～1.5m。
- **成本：** `等效公尺 = 預估耗時 × 4.5 + 種類加成 + 10 × 最近失敗率`，再換算成 `costModifier`。種類加成：Walk 1、Drop 3、Vault／Climb 4、Jump 8。效果是：只有捷徑確實省下這麼多路程時才會被選用。
- **發布時機：** 開局後等 Waypoints 換完 NavMesh 再發布。每條 link 發布後用一次明確範圍的查詢確認「起點到終點的路徑就是這條 link」，不符合就撤銷。每幀最多處理 20 條。
- **Area 編號：** 預設用 26～30。開局先檢查 NavMesh 沒有用到這些編號，有衝突就換其他空的；不夠用就停用 link 功能並記錄。現用：Walk 30、Drop 29、Vault／Climb 28、Jump 27。26 留給蹲姿通道 `CrouchWalk`（路線圖 RC171h）。

### 2.4 三道防線（對應 R8.3）

1. **閘門：** 不合格的 Bot 看不到 link。
2. **外洩偵測：** 三個轉接器在「路徑交給移動器」的那一刻檢查。不合格的 Bot 拿到含 link 的路徑時，立刻用不含 BT area 的查詢重新計算並換掉，記錄 `link.leak`。
3. **全域停用：** 外洩無法換掉，或偵測到 Bot 掉出世界時，本局撤銷所有 link。

另外，F12 提供總開關「私有 NavMesh Link」，關掉就完全回到沒有 link 的行為。

---

## 3. TraversalAgent 狀態機

每隻合格 Bot 一個 Agent。沒有預定經過點時是 `Idle`，不做任何事。

### 3.1 狀態、離開條件與時間上限

| 狀態 | 做什麼 | 正常離開 | 時間上限 | 超時或沒有進展 |
|---|---|---|---|---|
| `Idle` | 不控制 Bot | 路徑變更後發現預定經過點 → `Tracking` | 無 | — |
| `Tracking` | 不控制 Bot，只看距離 | 進入接手半徑 → `Queue` 或 `Approach`；路徑變更 → 重新掃描 | 無（不持有任何資源） | — |
| `Queue` | 入口被佔用時走到等待位置 | 取得入口許可 → `Approach` | 軟上限 6 秒，硬上限 10 秒 | 軟上限：改走不含這條 link 的路；硬上限：交給仲裁者 |
| `Approach` | 取得移動租約，延續原速度走向助跑點 | 抵達助跑點附近 → `Align` | 2 秒＋距離 ÷ 1.5 | 每 0.75 秒至少要靠近 0.3m，否則回報「沒嘗試的失敗」 |
| `Align` | 對準軸線（邊走邊對，不停下；只有 Jump 要求精準） | 側偏與朝向在容許範圍內 → `Execute` | 1.5 秒 | 往後退 1m 重新接近一次；再失敗回報「沒嘗試的失敗」 |
| `Execute` | 由對應種類的執行器控制 | 身體越過出口 → `Exit` | `max(2 × 學到的耗時, 種類下限)` | 1 秒沒有進展就失敗。被其他 Bot 擋住時延長到最多 3 秒，同時要求對方讓位 |
| `Exit` | 走到站穩點，確認落地並接回 NavMesh | 落地穩定 ≥ 0.1 秒 → `Rejoin`；下一個預定經過點在 6m 內 → 直接 `Approach`（連續動作不中斷） | 1.5 秒 | 交給仲裁者（落地失敗） |
| `Rejoin` | 把控制權還給原本的移動器，期間延續輸入 | 原本的移動器寫出非零輸入 → `Idle` | 0.4 秒 | 直接放手，由看門狗繼續觀察 8 秒 |
| `Recover` | 由仲裁者指定的恢復步驟 | 見第 4 節 | 從失敗起算 8 秒內必須結束 | 直接跳到最後一階 |
| `Suspended` | 戰鬥、醫療、玩家指令、Hold | 條件解除 → `Idle` | 無 | — |

種類下限：Walk＝通道長度 ÷ 1.2＋1.5 秒；Drop 2.5 秒；Vault 2.5 秒；Climb 3.5 秒；Jump 3.0 秒。

### 3.2 規則

- **任何狀態都不會無限等待。** 持有資源的狀態（Queue 之後）都有時間上限和進展檢查。
- **進入 `Suspended` 時立刻放手**，不由 Core v2 寫零輸入，交給接手的系統決定。唯一例外是正在 `Execute` 的空中或攀爬階段：先完成到落地再放手。
- **入口許可在身體越過站穩點 1m 後釋放**（沿用 RC163 驗證過的規則），和狀態無關。
- **成功的定義：** 只有 `Execute` 由原生動作完成、`Exit` 正常落地，才記為原生成功。任何位移輔助或傳送都不計入。

---

## 4. 移動寫入：`MotionDriver`

- **租約：** 一隻 Bot 同時只有一個租約。租約期間：
  - 轉接器讓原本的移動器暫停輸出（BotMover：跳過 `ManualFixedUpdate`；SAIN：`Pause`；ORBIT：跳過該 agent 的 `UpdateMovement`）。
  - 另外在 `Player.Move` 加一道守衛：有租約的 Bot 只接受 `MotionDriver` 的寫入。這是最後一道保險，不依賴個別轉接器是否完整。
- **所有寫入仍經過 `FollowerControlBackend`**（新的呼叫點 ID 要登記進 catalog）。舊的寫入權限檢查只認 PIT 隊友，要把判斷式擴充成「PIT 隊友，或持有 Core v2 租約」；這是 `FollowerMovementWriterAuthorityPatch.cs` 中 4 處判斷式的小修改。
- **速度延續：** 接手時從 Bot 當下的水平速度方向開始，以每秒最多 360° 轉向目標方向；步態（走、跑、衝刺）和姿勢沿用接手當下的值。
- **姿勢持有（路線圖 RC171h 規劃）：** 蹲姿通道由 `MotionDriver.HoldPose` 寫姿勢。持有期間其他來源的姿勢寫入被守衛擋下並記住，交還時套用；頭頂淨空才站起來。新增停止原因 `PostureChange`（入口前等身體蹲到位）。和 SAIN、ORBIT、PIT 的協調規則見路線圖 RC171h 第 8 節。
- **零輸入只有一個寫入點，而且必須帶停止原因：** 抵達等待位置、玩家指令、戰鬥、醫療、死亡。其他情況一律不能寫零。QA 會以靜態檢查確認 CoreV2 只有這一個零輸入寫入點；執行期若出現沒有原因的零輸入，記錄 `v2.zeroInput.violation`。
- **離開 NavMesh 時的保護：** 舊核心有 5 個 patch 防止 EFT 把離開 NavMesh 的 Bot 拉回去（`BotMover.ManualFixedUpdate`、`method_12`、`SetPlayerToNavMesh`、`CastFromPos`、`BotMoverImpostor.OnMotionApplied`）。Core v2 沿用這些 patch，只把生效條件擴充成「舊核心的動作進行中，或 Core v2 在 Execute／Exit」。

---

## 5. 失敗仲裁（`FailureArbiter`）與 8 秒保證

### 5.1 失敗分類與處置階梯

每一階先檢查前置條件，不成立就直接跳到下一階。

**A. 沒嘗試的失敗**（還沒進入 `Execute`：接近停滯、對位逾時、排隊逾時、入口失效、被身體擋住）

| 階 | 處置 | 前置條件 | 上限 |
|---|---|---|---|
| N1 | 退後 1m 重新接近，容許範圍放寬 1.5 倍 | 後方有 NavMesh 空間；這次嘗試還沒用過 | 2 秒 |
| N2 | 重新排隊，用原本的動作再試一次 | 入口仍然有效 | 3 秒 |
| N3 | 繞路：該 Bot 對這條 edge 冷卻 30 秒，重新尋路 | 不含這條 link 仍有完整路徑 | 立即 |
| N4 | 找替代 edge 或泛化自救（見第 8 節） | PIT 隊友或測試 Bot；附近有候選 | 2 秒 |
| N5 | PIT 隊友：Recovery 傳送。其他 Bot：放手，回報「到不了」，冷卻 120 秒 | — | 立即 |

**B. 真的失敗**（進入過 `Execute`：執行停滯、引擎拒絕、沒跳過去、偏離、落地無效）

先判斷身體在哪裡：

| 身體位置 | 處置 |
|---|---|
| 已經在出口側，而且走得到站穩點 | 當作部分完成，進 `Exit`。不記原生成功，標記「沒到位」。 |
| 卡在中間（障礙物上、通道內、不在 NavMesh 上） | 沿軸線往較近的一端走 2 秒；仍不行就傳送到較近的一端（PIT 隊友），其他 Bot 用 EFT 自己的接回 NavMesh 機制。記為輔助。 |
| 還在入口側 | 進入下表的階梯 |

| 階 | 處置 | 前置條件 | 上限 |
|---|---|---|---|
| A1 | 用原本的動作再試一次 | 失敗原因是暫時性的（被擋、速度不足）；還沒重試過 | 3 秒 |
| A2 | 替代樣板：同一個障礙物、入口在 3m 內的其他已驗證 edge | 存在這樣的 edge | 3 秒 |
| A3 | 泛化自救：依障礙物特徵找最相近的樣板試一次 | PIT 隊友或測試 Bot；種類是 Walk／Vault／Climb；成功率估計 ≥ 0.6 | 3 秒 |
| A4 | 回到助跑點後繞路，該 edge 冷卻 120 秒 | 不含這條 link 仍有完整路徑 | 2 秒 |
| A5 | PIT 隊友：Recovery 傳送。其他 Bot：放手並回報 | — | 立即 |

### 5.2 仲裁者的保證

- **單一決策者：** 只有仲裁者能開始恢復動作。每隻 Bot 同時只有一張恢復票，新票發出時舊票立刻作廢。
- **目標不會過期還在用：** 恢復目標一律從**當下**的領隊位置或目的地重新推算，不儲存舊目標。票的有效期 5 秒；領隊離開發票時的位置超過 5m，票就作廢重算。這直接針對 RC163 局 Chris 被帶往舊目標的情況。
- **期限：** 從失敗那一刻起 8 秒內必須到達確定的結果（重新在有效路徑上移動、已傳送、或已放手並設定冷卻）。到期時直接跳到最後一階。

### 5.3 8 秒保證（`LivenessWatchdog`）

獨立於狀態機，也**適用於舊核心管理的 PIT 隊友**（RC164 先在舊核心上啟用）。

- **觀察對象：** 有目標的 Bot（PIT 隊友：領隊在移動，或距離超過跟隨距離；測試 Bot：有指定目標）。
- **排除：** 合理的等待（排隊中而且隊伍有進展、戰鬥、醫療、Hold 指令、玩家靜止而且在跟隨距離內）。
- **判定：**
  - 停滯：4 秒內朝目標的剩餘路程沒有減少 1m 以上。
  - 走錯方向：和目標的直線距離持續增加，而且（沒有通往目標的完整路徑，或剩餘路程沒有在減少）。有完整路徑而且剩餘路程在減少時，算合理繞路，不觸發。
- **處置：**
  - 第 4 秒：取消這隻 Bot 身上所有恢復與路線工作（舊核心透過橋接呼叫既有的取消流程），強制重新評估跟隨。
  - 第 8 秒仍沒有進展：PIT 隊友 Recovery 傳送；測試 Bot 標記失敗並回報。
- 每次觸發都寫入事件，包含當時的擁有者、狀態、路徑狀態，供分析報告統計。

---

## 6. 擁擠、排隊與碰撞讓位

### 6.1 入口許可（`PortalAdmission`）

- 以 edge 為單位，把空間分成三區：入口區（助跑點到入口）、通過區、出口區（出口到站穩點後 1m）。
- **依身體實際位置放行，不用計時器：**
  - 前一隻離開入口區，下一隻就可以進入口區開始助跑和對位。
  - 前一隻越過出口 1m，下一隻才可以開始 `Execute`（沿用 RC163 的規則）。
  - 寬度足夠的 WalkThrough 通道允許前後間隔 1.5m 連續通過。
- **被擋住不算失敗：** 排在最前面的 Bot 在 1.2m 內被其他 Bot 的身體擋住時，延長等待並要求對方讓位（沿用 RC163 的規則）。
- 預期效果：4 隻 Bot 的間隔接近單次動作的時間（1～1.5 秒），不再是「動作＋接近」的 3 秒以上。

### 6.2 等待位置（`WaitSpotPlanner`）

- 等待位置排在助跑點後方：第 k 個位置在 `助跑點 − 軸線 × (1.2 + 1.0k)`，左右交錯偏移 0.9m。
- 每個位置都要通過檢查：在 NavMesh 上、不在任何 edge 的入口區或出口區內、不靠近落差。
- 等待的 Bot 走到位置後停下。這是唯一允許寫零輸入的「抵達」情況。
- 不使用入口退開（RC162 的教訓）；等待位置從一開始就不在通道上。

### 6.3 碰撞讓位（`YieldController`，原始需求第 2 項）

- **觸發（10Hz）：** 兩者距離小於半徑和＋0.25m；或依速度預測 0.6 秒內會接觸；或玩家正朝靜止的 Bot 走來而且距離小於 0.9m。
- **誰讓（優先權由高到低）：** 玩家 → 正在 Execute／Exit 的 Bot → 持有入口許可或正在 Approach 的 Bot → 移動中的 Bot → 靜止的 Bot。同級時依 ProfileId 決定，避免兩邊同時讓。
- **往哪裡讓：** 優先讓到對方行進方向的側邊，兩側都不行才後退，距離 0.8～1.5m。候選點必須在 NavMesh 上、直線可達、不靠近落差、不在任何入口區或出口區內。
- **執行：** 用走路速度發出短程移動，最長 1.2 秒，淨空後取消。冷卻 1.5 秒，並記住上次讓的方向，避免左右來回。
- **不讓的情況：** 持有移動租約（Approach 到 Rejoin）、戰鬥、醫療、傳送後的穩定期。Hold 指令下只允許 0.5m 的小幅讓位（F12 可關）。
- F12 選項：讓位開關、只讓玩家或也讓隊友、讓位距離。
- 這個元件不依賴 Core v2 的其他部分，RC165 會先接在舊核心的 PIT 隊友上。

---

## 7. AI 來源轉接器

### 7.1 三個轉接器

| | BotMover 轉接器 | SAIN 轉接器 | ORBIT 轉接器 |
|---|---|---|---|
| 涵蓋 | 原生腦、PIT、LootingBots、QuestingBots、BlackDiv、RUAF、UNTAR | SAIN 接管移動時（多為戰鬥中） | ORBIT 接管的 Bot |
| 判定「現在由它驅動」 | `Mover` 沒有被暫停而且有路徑 | SAIN 的 `ActivePath` 存在而且 `Moving` | ORBIT 有這隻 Bot 的 agent，狀態是 Moving，不是休眠或 Ghost |
| 讀取路徑 | `BotPathController.CurPath`：`_path`、`_curIndex`、`TargetPoint` | `BotPathDataManual`：`PathCorners`、`CurrentIndex`、`Destination`、`Id` | `Movement`：`Path`、`CurrentCorner`、`Target`、`PathRevision` |
| 路徑變更通知 | `BotPathController.SetCurPath` 的 postfix | `OnPathCornerSet` 事件，或 `Id` 改變 | `AssignPath` 的 postfix，或 `PathRevision` 改變 |
| 暫停輸出 | 跳過 `ManualFixedUpdate` | `Pause(時間)` | 跳過該 agent 的 `UpdateMovement` |
| 接回 | 推進 `_curIndex`；不行就 `GoToPoint(原目的地)` | `UnPause()`；不行就要求重算路徑 | 推進 `CurrentCorner`；不行就 `MoveToByPath(原目標)` |
| 連結方式 | 直接參考 | 反射（不建立硬相依） | 反射 |

- 每個轉接器在開局寫入 `adapter.status`：是否安裝、每個目標成員是否解析成功、patch 是否套用。任何一項失敗，該轉接器停用，對應的 Bot 就不是合格 Bot（看不到 link）。
- **沒有轉接器的移動方式**（例如 K9Companion）：不是合格 Bot。疊加層顯示「沒有轉接器」。
- **公開橋接 API（RC173）：** 其他模組如果有自己的移動器，可以向 BT 登記自己的轉接器，不需要 BT 為它寫程式。分成兩個等級：
  - **簡易：** 模組只告訴 BT「這隻 Bot 由我驅動」，並提供暫停與接回兩個回呼。它的路徑由 BT 用它的目的地自己算。適合大多數模組。
  - **完整：** 模組實作和內建三個轉接器相同的介面（讀取路徑、暫停、接回、重新尋路），接手與接回最流暢。
  - 登記的轉接器和內建的受同樣的保護：開局驗證、外洩偵測、任何回呼丟出例外就停用該轉接器。
  - 另外提供唯讀查詢與事件（某隻 Bot 是否正在執行動作、動作開始與結束），讓其他模組在 BT 接手期間不要搶控制。

### 7.2 QuestingBots 與 LootingBots

- 兩者都走 BotMover，不需要專用的執行期轉接器。
- 離線驗證：QA 專案以它們的原始碼建立 stub，確認 BT 依賴的簽名存在而且一致（`BotPathingHelpers.FollowPath`、`Mover.GoToByWay`、`BotOwner.GoToPoint` 的參數）。
- 遊戲中：`adapter.status` 顯示「未安裝；離線簽名驗證通過；可用模擬模式」。F12 的目標工具提供 QB 模擬（自己 `CalculatePath` 後 `GoToByWay(corners, reach)`）與 LB 模擬（`GoToPoint(dest, true, -1f, false, false)`），呼叫方式和它們的原始碼相同。
- 交付時明確標示：QB 與 LB 只經過離線驗證與模擬測試，沒有在實際安裝下測試。

### 7.3 各類 Bot 的預設政策

| Bot 類別 | 預設 | F12 可調 |
|---|---|---|
| PIT 隊友 | 所有種類加候選 edge；戰鬥中暫停 | 戰鬥中是否允許 |
| 測試 Bot | 所有種類 | — |
| 一般 Bot（原生、SAIN、ORBIT、BlackDiv、RUAF、UNTAR） | Walk、Drop、Vault、Climb、Jump、Crouch（RC173 起；SAIN、ORBIT 驅動中的 Bot 要先通過姿勢檢查，見路線圖 RC171h）；不含候選 edge；戰鬥中也使用（RC206 起預設：F12 07 = AllNonPit、07b 開） | 各種類個別開關；戰鬥中是否允許；整類開關 |
| 感染者（季節活動角色） | 不使用 | 可開啟 |
| ORBIT Ghost、休眠 Bot、LOD 範圍外 | 不使用（看不到 link） | — |

**一般 Bot 的 Jump 預設開啟（2026-11-10 使用者決定）。** 目標是所有動作都穩定，而且失敗要盡早被看見，所以不用關閉來迴避。一般 Bot 沒有傳送作為保險，因此補上兩項：

- **受困偵測：** 一般 Bot 在任何動作失敗後，如果 3 秒內回不到 NavMesh，或回到 NavMesh 但通往原目的地與入口側都沒有路徑，記錄 `v2.stranded`（edge、失敗原因、落點、起跳速度與對位誤差）。分析報告新增「受困排行」，依 edge 列出。
- **受困的 edge 立即隔離：** 發生一次受困，該 edge 本局就對一般 Bot 撤銷，信心分數下降；之後由 PIT 隊友或測試 Bot 重新驗證後才恢復。

ORBIT Ghost 不跑物理，看不到 link 就會走一般 NavMesh 路徑，不需要特別處理。它醒來之後成為合格 Bot，下一次尋路才會看到 link。

### 7.4 PIT 隊友專屬：後備路線（`TrailRouteSource`）

Link 無法涵蓋兩種情況：edge 的端點不在 NavMesh 上（例如車頂）；領隊站在 NavMesh 以外的地方。這時 PIT 隊友改用領隊的足跡：

- `LeaderTrail` 保存領隊最近的位置與動作紀錄（超過 60 秒或 80m 的丟棄）。
- 觸發條件：隊友通往領隊的路徑（已包含 link）仍然不完整，而且足跡上有 NavMesh 可達的接入點。
- Agent 沿足跡前進，依序執行足跡上記錄的動作，產生的預定經過點和 link 來源的格式相同。
- 這是舊核心「路線任務」在 v2 的對應功能，但只是後備，而且受仲裁者與 8 秒保證約束。

---

## 8. 自救與泛化

### 8.1 障礙物特徵（`ObstacleSignature`）

以膠囊與射線量測，並量化成區間：障礙物頂端相對腳底的高度、沿軸線的厚度、落地高差、上方淨空、接近側的可用長度、表面法線、碰撞體層級。
- 學習時：每條 edge 存一份特徵。
- 自救時：對 Bot 面前的障礙物量一次。

### 8.2 樣板庫

- 依「種類＋特徵區間」分組，彙整已驗證 edge 的參數（接近速度、姿勢、Vault 參數、耗時）與成敗次數。
- 跨地圖共用，存成 `global.templates.v2.json`（舊的 `global.traversalprofiles.json` 唯讀匯入）。

### 8.3 候選排序

`分數 = 成功率估計 × 特徵相似度 × 幾何可行性`
- 成功率估計：`(成功 + 1) / (嘗試 + 2)`，舊紀錄的權重隨新嘗試遞減（半衰期 20 次）。
- 幾何可行性：引擎自己的 Vault 偵測結果、落點在 NavMesh 上、通道膠囊掃描淨空。任何一項不成立就是 0。

### 8.4 Edge 的信心狀態

| 狀態 | 進入條件 | 誰可以用 |
|---|---|---|
| 假設（Hypothesis） | 掃描器發現，特徵符合強樣板 | 只有自救，或 PIT 隊友在明顯省路時嘗試 |
| 候選（Candidate） | 玩家示範，或零樣本成功 1 次 | 示範者的 PIT 隊友 |
| 已驗證（Proven） | Bot 原生成功達到該種類的門檻 | 所有合格 Bot |
| 可信（Trusted） | 成功 ≥ 5 次而且失敗率 ≤ 10% | 所有合格 Bot，成本較低 |
| 隔離（Quarantined） | 連續失敗或多隻 Bot 失敗 | 沒有人；之後由 PIT 隊友重新驗證 |
| 停用（Disabled） | 使用者手動，或舊資料標記 | 沒有人 |

- **只有真正的原生成功會增加成功次數。** 輔助、位移、傳送都不算。
- **NavMesh 改變時自動降級：** 每個地圖檔記錄 NavMesh 指紋（三角化的頂點數與範圍雜湊）。指紋不同時，分批重新驗證所有 edge 的端點；端點偏移就在 0.5m 內重新對齊並降為候選，對不上就隔離。

### 8.5 零樣本自救與自動發現

- **零樣本嘗試只由 PIT 隊友與測試 Bot 執行**（它們有傳送作為保險）。一般 Bot 不做。
- 成功一次產生候選 edge，要再成功到門檻才會發布給所有 Bot。
- **掃描器（F12 實驗選項，預設關閉）：** 在玩家周圍 25m 內，以每幀 0.2ms 的預算尋找「直線距離 3m 內、但 NavMesh 繞路超過 4 倍」的邊界點對，量測特徵後和強樣板比對（成功率 ≥ 0.8、樣本 ≥ 5），符合的記為假設並顯示在疊加層。

---

## 9. LOD 與效能預算

| 等級 | 對象 | 更新頻率 |
|---|---|---|
| T0 | 持有移動租約的 Bot | 每幀 |
| T1 | 有預定經過點、距離 15m 內 | 10Hz |
| T2 | 合格但沒有預定經過點 | 只在路徑變更時處理，另加 1Hz 的例行檢查 |
| T3 | 不合格（LOD 範圍外、休眠、Ghost、沒有轉接器、被停用的類別） | 不處理 |

- LOD 範圍：距離任一人類玩家 150m 內（F12 可調），或被標記為測試 Bot。
- 預算：
  - 閘門：沒有 link 時直接返回；有 link 時一次查詢多一次最多 40 隻 Bot 的位置比對。
  - 路徑掃描：每幀最多 8 條路徑，超過的排到下一幀。
  - Link 發布與重新驗證：每幀最多 20 條。
  - 自救與掃描器：每幀 0.2ms。
- **量測：** 每個子系統以 `Stopwatch` 累計，每 5 秒寫一筆 `perf.frame`（平均、最大、p99）。分析報告新增「BT 每幀耗時」，對應目標：20 隻以上合格 Bot 時每幀 ≤ 1ms。

---

## 10. 與舊核心並存及遷移

### 10.1 並存規則

- F12「Core v2 範圍」：關閉／只有測試 Bot／所有非 PIT 的 Bot／包含 PIT 隊友（實驗）。
- `CoreSelector` 決定每隻 Bot 的歸屬。舊核心只在少數入口加一行判斷（外掛的 `Update` 迴圈、寫入權限 patch、跟隨 patch）：歸 v2 的 Bot 直接跳過。
- 舊核心凍結在 RC163，只接受三種修改：阻擋問題的修正、上述的歸屬判斷、以及 8 秒保證與碰撞讓位這兩個 CoreV2 元件的薄橋接。不在 `FollowerTraversalTestRuntime.cs` 新增功能邏輯。

### 10.2 共用與橋接

| 項目 | 方式 |
|---|---|
| 觀測（黑盒子、事件、疊加層、分析腳本） | 直接沿用，新增 v2 事件 |
| 控制呼叫點與 catalog | 沿用；v2 的新呼叫點登記進 catalog，QA 檢查同步遷移 |
| Recovery 傳送 | 橋接舊的 `PrepareForAutomaticRecoveryTeleport` 與 `FollowerSafeTeleport` |
| 取消舊核心的所有工作（8 秒保證用） | 橋接舊的 `ClearCapabilityRouteWorkForTeleport` 與手動重新集合的取消流程 |
| 防止被拉回 NavMesh 的 5 個 patch | 沿用，擴充生效條件 |
| 學習資料 | v2 唯讀匯入舊檔，寫入 `Data/LearningV2/`；舊檔不動 |
| 玩家示範的記錄 | PIT 切換前由舊核心記錄，v2 唯讀取得；切換時改成 v2 自己的記錄器 |

### 10.3 遷移順序

1. 舊核心加上 8 秒保證與碰撞讓位（PIT 隊友立刻受益）。
2. Core v2 以觀察模式上線：發布 link，但沒有任何 Bot 看得到；只記錄「如果啟用會怎麼走」。
3. 測試 Bot 使用 Core v2，逐一加入執行器。
4. 所有非 PIT 的 Bot 使用 Core v2（加入 SAIN、ORBIT 轉接器）。
5. PIT 隊友切換到 Core v2（實驗開關），和舊核心在同一張地圖上比較 KPI。
6. KPI 連續 3 局、2 張地圖都不低於舊核心後，預設改成 v2。再過 2 個 RC 移除舊核心的程式與只屬於它的 QA 套件。

### 10.4 Core v2 的離線驗證方式

沿用 RC160～RC163 的做法：決策邏輯寫成不依賴 Unity 的純函式（輸入結構 → 決定），離線測試。

- 狀態機轉移表、每個狀態的時間上限。
- 仲裁階梯：用模擬時鐘驗證「任何失敗序列都在 8 秒內到達確定結果」。
- 入口許可：模擬 N 隻 Bot 的位置序列，驗證放行順序與不會同時佔用。
- 閘門的遮罩計算、link 端點比對、成本換算。
- 看門狗：直接用 RC163 局的實機記錄（Leon 233～243 秒、Chris 499～510 秒）作為回歸案例，確認兩段都會在 8 秒內觸發。
- 靜態檢查：CoreV2 只有一個零輸入寫入點；除了 `PrivateLinkPublisher` 以外沒有任何 `NavMesh.AddLink` 呼叫。

---

## 11. 觀測擴充

沿用 RC159 的事件與分級，新增：

| 事件 | 觸發 | 內容 |
|---|---|---|
| `v2.agent.transition` | 狀態改變 | 從哪到哪、原因、edge、在上一個狀態停留多久 |
| `v2.crossing.summary` | 一次通過結束 | 各狀態耗時、結果、執行器、是否輔助、零輸入時間、重試次數 |
| `v2.arbiter.decision` | 仲裁者每次決定 | 失敗分類、選了哪一階、跳過哪些階與原因、剩餘期限 |
| `v2.watchdog` | 8 秒保證觸發 | 階段（第 4 秒或第 8 秒）、判定類型、當時的擁有者與路徑狀態 |
| `link.publish`／`link.revoke`／`link.cost` | Link 變動 | edge、area、成本、原因 |
| `link.leak` | 外洩偵測 | Bot、移動器、edge、是否成功換掉 |
| `link.gate.stats` | 每 10 秒 | 查詢數、保留 link 的查詢數、依呼叫端組件統計的抽樣 |
| `portal.*` | 許可變動 | 取得、等待、放行、等待位置 |
| `yield.*` | 碰撞讓位 | 觸發原因、方向、距離、結果 |
| `perf.frame` | 每 5 秒 | 各子系統耗時 |
| `test.*` | 測試工具 | 產生、目標、結果、經過的 edge、耗時 |

分析報告新增：走錯方向的窗口、看門狗觸發次數、link 使用與失敗排行、外洩次數、排隊等待分布、每幀耗時。
