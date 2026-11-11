# Bot Traversal 1.0.1 / RC166：Core v2 骨架（觀察模式）

適用 SPT AKI 4.1.6、PIT Fireteam 1.1.1。包含 RC159～RC165f 的全部內容（碰撞讓位的完整說明在 git 歷史的 `START_HERE_RC165_1.0.1_zh-TW.md`）。

## 這一版做什麼

建立 Core v2 的「知識層」和「拓樸層」，把學到的 Traversal edge 發布成 NavMesh 上的**私有 link**。

**這一版沒有任何 Bot 看得到這些 link**，隊友和所有 Bot 的行為與 RC165f 完全相同。BT 只做兩件事：

- 量測：如果隊友能使用 link，通往你的路徑會怎麼變。
- 監看：有沒有任何 Bot 意外用到 link（外洩）。

這些數字決定之後 RC168 讓測試 Bot 開始使用 link 時的基準。

## 每局的流程

1. **匯入（唯讀）：**
   - 讀取 `Data/Learning/{地圖}.nativeproven.json`，只採用起點和終點都有「站穩位置」的 edge。這是 Core v2 設計的要求。
   - 舊檔不會被寫入或修改。
2. **先處理 NavMeshAgent：**
   - RC164 探針發現場景裡有 7 個 NavMeshAgent，它們不經過 BT 的查詢閘門，而是用自己的設定直接尋路。
   - 發布任何 link 之前，先把所有 Agent 的 BT 專用 area 移除，之後每 2 秒重新掃描一次。
   - 另外攔截 Agent 的 `SetDestination`、`destination` 和 `CalculatePath`，在它們尋路前再移除一次。
   - 這些 Agent 的名字會記錄下來（`navmesh.agents`）。
3. **驗證每條 edge**（每幀 6 條）：
   - **學習品質：** 原生成功次數要夠（WalkThrough 1 次、DropDown／Vault／Climb 2 次、Jump 3 次）；動作類失敗率不能超過 20%；跨距要合理。舊資料裡有少數幾百公尺長、首尾相連或損毀的紀錄，一律不發布。
   - **幾何：** 入口和出口要在 NavMesh 上；入口後方要有「助跑點」、出口前方要有「站穩點」，兩者都在 NavMesh 上，而且直線走得到。
   - **基準：** 計算一般 NavMesh 從助跑點到站穩點的路徑。如果一般 NavMesh 本來就差不多一樣短，就不發布（`nativeAlreadyConnected`），因為沒有好處。
4. **發布：**
   - 先啟動查詢閘門，再發布 link。
   - 每條 link 是從助跑點到站穩點的單向 link，依種類放在 area 27～30。
   - 發布後立刻用 BT 自己的查詢檢查「路徑真的會經過這條 link」，檢查失敗就撤銷。
5. **持續監看：**
   - **路徑外洩：** 任何 Bot 拿到的移動路徑如果經過 BT 的 link，立刻撤銷全部 link，本局不再發布。
   - **實體外洩：** 不是 PIT 隊友的 Bot，如果在短時間內先經過某條 link 的助跑點、再出現在站穩點，而且快到一般 NavMesh 不可能做到，同樣立刻撤銷全部 link。
   - **影子查詢：** 每秒輪流替一隻隊友計算兩條通往你的路徑（一般 NavMesh、加上 link），比較是否完整、長度差多少、會經過哪些 edge。

## 安全設計

| 層 | 做法 |
|---|---|
| 查詢閘門 | 所有 `NavMesh.CalculatePath`（兩種多載）都會被移除 BT area。只有 BT 自己的影子查詢和發布檢查可以看到 link。RC164 探針已經實機證實這個攔截有效。 |
| NavMeshAgent | 發布前先移除 BT area，每 2 秒重掃，並在尋路前攔截。 |
| 外洩偵測 | 路徑檢查加實體檢查，任何一個觸發就撤銷全部 link。 |
| 開關 | F12「08 私有 NavMesh Link」（預設開啟），關閉時立即撤銷全部 link。 |
| 結構檢查 | QA 確認整個 DLL 只有發布器和 RC164 的一幀探針會呼叫 `NavMesh.AddLink`。 |
| area 編號 | link 用 27～30；RC164 探針改用 31（或 25、24），兩者不會重疊。 |

## 記錄與報告

新增事件：

| 事件 | 內容 |
|---|---|
| `link.import` | 匯入統計 |
| `link.validate` | 每個種類「可發布／不可發布」的數量與原因 |
| `link.publish` | 發布數量、種類、失敗原因；`visibleToBots = 0` |
| `navmesh.agents` | Agent 數量與名字 |
| `link.leak`、`link.revoke` | 外洩與撤銷 |
| `link.shadow` | 有差異的影子查詢樣本 |
| `link.shadow.summary` | 每 30 秒彙總：一般 NavMesh 不完整幾次、其中加上 link 就完整幾次、加上 link 更短幾次、省下幾公尺、閘門移除和範圍查詢的次數 |

分析報告新增「Private NavMesh links」一段。`perf.frame` 新增 `coreV2` 子系統的耗時。

## 離線驗證

- 正式程式 0 錯誤，87 個既有警告。
- 新增 `QA/RC166/Tests`，共 37 項：
  - JSON 解析；
  - 用 repo 裡的真實 bigmap 學習檔測試匯入：每筆紀錄都有歸類、只匯入有站穩位置的 edge、檔案不會被改動；
  - 發布規則：成功次數門檻、失敗率、跨距合理性、成本換算、軸線；
  - 閘門遮罩：一般查詢會移除全部 BT area；範圍查詢只保留指定的 area；閘門不會加入呼叫端沒要求的 area；
  - 觀察模式下沒有 Bot 看得到任何 area；
  - link 比對：單向、必須是相鄰轉角、不同樓層不算；
  - 實體外洩規則。
- 以 repo 裡較舊的學習檔測試：240 筆紀錄中匯入 181 筆，其中 109 筆通過學習品質門檻。實際能發布的數量要等實機的幾何驗證。
- QA 新增結構檢查：`NavMesh.AddLink` 只能出現在發布器和探針中。
- 完整 `QA/Run-CorridorQA.ps1` 的結果見提交訊息。
- 沒有執行遊戲方法或實機測試。

## 這一版沒做（之後的 RC）

- **疊加層：** 畫出 link、助跑點和站穩點。
- **SAIN／ORBIT 自己移動器的路徑外洩檢查：** 目前靠查詢閘門（它們都經過 `NavMesh.CalculatePath`）加上實體外洩偵測涵蓋，專用檢查在 RC173 加入轉接器時一起做。
- **NavMesh 指紋與 NavMesh 變更時的自動降級：** RC174。

## 實機驗收重點

1. **行為和 RC165f 相同：** 跟隨、Traversal、讓位都沒有變化。
2. **`link.leak` 必須是 0。** 如果出現，代表有東西繞過了閘門，link 會被自動撤銷，請把 log 給我。
3. `LogOutput.log` 會有一行 `[BT] Core v2 private links published: N`。
4. 開「03 Debug Logging」跑一局，把 JSONL 和 `LogOutput.log` 給我。報告會列出可發布數量、影子查詢結果和 Agent 名字。

## 安裝

關閉遊戲，用 `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll` 覆蓋 `BepInEx/plugins/BotTraversal/BotTraversal.dll`，保留設定與 `Data/Learning`。

公開版本 **1.0.1**；組件／檔案版本 `1.0.1.0`；啟動標記 `V2-RC166-SPT416`；詳細版本 `1.0.1+RC166.SPT416`。
