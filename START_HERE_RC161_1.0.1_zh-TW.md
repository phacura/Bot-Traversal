# Bot Traversal 1.0.1 / RC161：修正 RC160 退步、沒嘗試就傳送、WT 貼牆

適用 SPT AKI 4.1.6、PIT Fireteam 1.1.1。包含 RC159 的觀測能力與 RC160 的移動中跟隨。

## RC160 實機 log 分析（`20261110-120438-586-bigmap-g2`，13 分鐘）

| | RC158（24 分鐘） | RC160（13 分鐘） |
|---|---|---|
| 你做的 Traversal | 3.5 次／分 | 9.4 次／分（路線比上一局密） |
| 隊友嘗試 | 2.2 次／分 | 5.2 次／分 |
| 嘗試失敗率 | 2% | 12% |
| 自動 Recovery 傳送 | 7 次 | 8 次 |
| 你移動中、隊友卻站著的比例 | 9.2%／10.1% | 7.5%／5.2% |

8 次自動傳送的原因都是 `capabilityFailureSequenceExhausted`。另外 F4 手動傳送有 12 次（每隻 6 次）。

### 1. 最後的 Jump + DropDown + DropDown（RC160 造成）

1. RC160 讓 Ghost 沿著 PIT 的 NavMesh 路徑，以 5.5 m/s 朝你衝刺了 14.7 秒。BT 的路線任務還沒啟動，Ghost 已經跑到 Jump 125 的邊界，距離只剩 0.09m。
2. 原生 Jump 需要助跑，但已經沒有空間，Ghost 在邊緣站了 4 秒，被排隊判定為「沒有進展」。
3. 失敗流程接手：返回入口後，原本的 Jump 被換成 Climb 樣板。
4. 落地點因此改變，DropDown 59 從錯誤方向進入而逾時；返回入口又走不到，最後傳送。

RC158 時，隊友會停在後面，由 BT 的 breadcrumb 路線負責接近和助跑。

### 2. 還沒嘗試就傳送（RC158 就有）

8 次自動傳送中有 4 次發生在隊友被排到第一位之後：沒有任何東西發出走到入口的路徑，它停在入口外 4～10m，被判定「遠離中」或「沒有進展」。

另外，有 3 次失敗是 WT 停在對位階段（入口資源不健康），原生動作完全沒有啟動，watchdog 就宣告失敗。

這些失敗都直接進入完整的失敗流程：Alternate → SelfRescue → 返回入口 → 換樣板重試 → 傳送。

### 3. WT 貼著垃圾堆整段零輸入（RC158 就有）

`heap_junk_1_BALLISTIC_metal_thin` 讓防撞把目標裁成 0，共 51 次（edge 254、258），全程零輸入，直到 watchdog 觸發。

原因：隊友的膠囊本來就貼著這個薄鐵皮。Unity 的膠囊掃描從碰撞體內部開始時，會回報距離 0、法線與掃描方向相反（initial overlap），所以每一幀都被當成「正前方是牆」。

## RC161 修改

1. **移動中跟隨會讓路給 Traversal：** 以下情況 RC160 的追隨不介入，交給 BT 的 breadcrumb 路線負責接近和助跑：
   - 你剛做過、而這隻隊友還沒消化的 Traversal（`HasCapabilityNewRecordedWork`）；
   - 路線任務尚有未完成的步驟；
   - BT 已經在發出接近路徑。

   這些情況下結束原因會記成 `TraversalWorkAhead`。

2. **沒有嘗試過的失敗，改成退回重來（`capabilityNoAttemptStaging`）：** 判定條件是：
   - 排隊第一位「遠離中」或「沒有進展」；或
   - Probe 在 Aligning、Approaching、RollingApproach、NativeEntryAcquisition 階段逾時，且原生動作從未觸發。

   這類情況每隻隊友、每個 edge 在 30 秒內最多一次，處理方式是：
   - 用現有的返回驅動退到入口後方，再**以原本的原生動作重試**，不換成 Alternate 或 Climb 樣板，也不做自救；
   - 如果返回本身沒有進展，**交還給一般跟隨，不傳送**（`capabilityNoAttemptReleasedToFollow`）；
   - 真正做過動作而失敗的情況，仍走原本的完整流程。

3. **WT 貼牆：**
   - 遇到 initial overlap 時，改用縮小 30% 的膠囊重新掃描，只有正前方真的有牆才限制目標（`capabilityWalkThroughInitialOverlapIgnored`）；
   - 斜向碰到牆時沿著牆面切線滑動，最多 0.6m，不再把目標裁成 0（`capabilityWalkThroughWallSlide`）；
   - 正面撞牆維持原本的處理；
   - 實際碰撞仍由原生 CharacterController 負責。

4. **記錄修正：** 同一個寫入者在同一幀用兩個呼叫點寫入零輸入（`Player.Move` 加 `MovementDirection`）時，零輸入統計原本會被切成很多一幀的片段，`motion.zeroInput` 因此沒有輸出。現在會合併為同一段（`partnerSite`）。

5. **分析腳本：** 新增 no-attempt staging、貼牆滑動、自動傳送原因，以及移動中跟隨結束原因的統計。

## 離線驗證

- 正式程式 0 錯誤，87 個既有警告。
- 新增 `QA/RC161/Tests`：38 項檢查，加上 5,184 組方向與法線掃描。已確認：
  - 有 Traversal 工作在前時一定讓路；
  - 只有「沒嘗試」的階段才會退回重來，30 秒冷卻正確；
  - 執行中或已觸發原生動作的失敗，維持原本流程；
  - initial overlap 判定正確；
  - 滑動方向一定是切線、單位長度、不會往回走，正面撞牆不滑動。
- RC160 的 1,367 項檢查仍然通過。
- 完整 `QA/Run-CorridorQA.ps1` 的結果見提交訊息。
- 沒有執行遊戲方法或實機測試。

## 實機驗收重點

1. 同一段 Jump + DropDown + DropDown：隊友應該從後方助跑起跳，不再被帶到邊緣上原地站著。
2. 排隊第一位停住時，應該看到它退回入口後方再做一次原本的動作，而不是直接傳送。
3. 垃圾堆旁的 WT（edge 254、258）應該能沿著邊緣走過去。
4. 你在空曠地移動時，RC160 的跟隨改善應該還在。
5. 開「03 Debug Logging」跑一局，把 log 給我。報告的「Legacy decision counters」會列出 RC161 各項的觸發次數和自動傳送原因。

## 安裝

關閉遊戲，用 `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll` 覆蓋 `BepInEx/plugins/BotTraversal/BotTraversal.dll`，保留設定與 `Data/Learning`。如果之前把「06 移動中跟隨距離」改成 0，可以改回 5。

公開版本 **1.0.1**；組件／檔案版本 `1.0.1.0`；啟動標記 `V2-RC161-SPT416`；詳細版本 `1.0.1+RC161.SPT416`。
