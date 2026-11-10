# Bot Traversal 1.0.1 / RC159：觀測能力（第 0 階段）

適用 SPT AKI 4.1.6、PIT Fireteam 1.1.1。**本版不改任何移動行為和學習資料**，只增加觀測能力，讓之後「只看 log 就能定位不順的原因」。

## 為什麼要做這一版

用 RC158 的 log 分析時，停頓和急煞的原因只能靠交叉比對好幾種事件推測，因為：

- `followerSnapshot` 只有 1Hz，看不到 0.1–0.5 秒的急煞；
- 零輸入寫入沒有記錄是誰寫的、因為哪條規則；
- 沒有實際速度、交接前後的速度、每次動作的分段計時。

## 新增記錄

| 事件 | 內容 |
|---|---|
| `session.header` | 版本、DLL 雜湊、全部設定、已載入模組、PIT 跟隨距離、Fika host、ABPS 殭屍模式 |
| `adapter.status` | 每個 AI 來源轉接器的狀態（目前只有 PIT 啟用，其他標記為第 4 階段） |
| `motion.stall` | 20Hz 黑盒子偵測到急煞（`brake`），或玩家移動中隊友卻站著（`stuckWhileLeaderMoves`）時，寫出前 4 秒、後 2 秒的欄位資料，並附上歸因：零輸入寫入者（呼叫點與方法堆疊）、最後一次 Stop／Pause（包含 PIT 和 EFT 自己發出的）、擁有者與交接、Probe 階段、路線步驟、是否戰鬥或玩家指令 |
| `motion.stallEnd` | 該次停頓持續多久、怎麼結束、期間的主要寫入者 |
| `motion.zeroInput` | BT 寫入零輸入 0.15 秒以上的每一段（呼叫點、堆疊、持續時間、當時階段） |
| `motion.zeroInputSummary` | 每 30 秒一次的零輸入寫入者排行 |
| `motion.handoff` | 擁有權交接（例如 Traversal → Follow）前後 0.3 秒的平均速度 |
| `traversal.timeline` | 每次動作各階段的耗時、接近時間、零輸入秒數、急煞與停頓次數 |
| `traversal.rejoin` | 動作結束到重新移動的延遲，以及當時的寫入者 |
| `motion.trace` | 只在 Trace 等級：每秒輸出一次 20Hz 樣本 |

堆疊只在零輸入或停止「開始」時擷取（每隻 Bot 每 0.1 秒最多一次），平常不寫高頻資料。

## F12 新選項

- **04 Debug Log 詳細度**：Summary（只有結果和 KPI）、Decision（預設，所有決策，但去掉 28 種每幀確認事件）、Trace（全部，加上 20Hz 軌跡）。用 RC158 的 bigmap 記錄估算，Decision 等級會讓檔案小約 25%。
- **05 除錯疊加層**：在隊友頭上顯示擁有者與世代、階段與 edge、速度、與玩家距離、正在寫零輸入的呼叫點；並標出 mover 目的地與目前步驟的入口和出口。
- 單一 JSONL 超過 48MB 會自動接續成 `-part2.jsonl`、`-part3.jsonl`……

## 分析腳本

```
python -I QA/Analyze-RaidLog.py "<Logs 資料夾或某局 .jsonl>"
```

會在 log 旁邊產生 `<局>.report.md` 和 `.report.json`，內容包括：

- 動作結果表；
- 跟隨 KPI（玩家移動中隊友卻站著的比例、靜止窗口）；
- 停頓與急煞依歸因排行；
- 重新跟上延遲；
- 各階段耗時、交接降速、零輸入寫入者排行（對照原始碼的檔案、行號和方法）；
- 舊版計數。

新舊格式都能讀。用 RC158 的 `20261109-223628-426-bigmap-g5.jsonl` 驗證時，重現了先前分析的數字：

- Ghost：133 次「玩家移動中隊友站著」，34 個窗口共 344.6 秒；
- Knight：146 次，48 個窗口共 448.5 秒；
- WT 目標被裁成 0 共 21 次。

## 修改範圍（全部是觀測）

- 新增 `src/CoreV2/Diagnostics/`：`MotionTelemetry`、`DiagnosticLevels`、`DiagnosticsSession`、`DebugOverlay`；以及唯讀橋接 `src/Core/FollowerDiagnosticsV2Bridge.cs`。
- 既有檔案只加入觀測呼叫：
  - `FollowerControlBackend.Generated.cs`：寫入後回報方向；
  - `FollowerMovementWriterAuthorityPatch.Allow`：回報 Stop／Pause 的結果，判斷邏輯原封不動移到 `AllowCore`；
  - `BeginTransaction`：回報擁有者變更；
  - 嘗試結算：回報給 timeline；
  - `WriteEvent`：等級過濾；
  - 寫入執行緒：檔案輪替；
  - 外掛：設定、Tick、疊加層。
- 沒有新增移動寫入者、擁有權、計時器，也沒有改學習資料。所有觀測呼叫都有 try/catch，失敗不影響遊戲。

## 離線驗證

正式程式 0 錯誤，87 個既有警告，與 RC158 相同。完整 `QA/Run-CorridorQA.ps1` 全部通過：

- 21 組行為套件；
- 7,184 項正式 DLL 決策與回放；
- 850 項實際 DLL 接線；
- 原生避讓 IL 轉換；
- 37 項 SPT 4.1.6／PIT 1.1.1 介面；
- 545 項 IL 故障偵測；
- 921 個 catalog 呼叫點與 RC158 相同。

QA 只更新了版本標記（RC158 → RC159）。沒有執行遊戲方法或實機測試。

## 安裝與測試

1. 關閉遊戲，用 `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll` 覆蓋 `BepInEx/plugins/BotTraversal/BotTraversal.dll`，保留設定與 `Data/Learning`。
2. F12 開啟「03 Debug Logging」（「04 詳細度」維持 Decision）。想在畫面上看狀態，可以開「05 除錯疊加層」。
3. 照平常方式玩一局，有感覺不順的地方不用記時間。
4. 結束後把 log 給我，或自己執行分析腳本。

公開版本 **1.0.1**；組件／檔案版本 `1.0.1.0`；啟動標記 `V2-RC159-SPT416`；詳細版本 `1.0.1+RC159.SPT416`。
