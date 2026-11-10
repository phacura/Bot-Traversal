# Bot Traversal 1.0.1 / RC161

適用 SPT AKI 4.1.6 + PIT Fireteam 1.1.1。

**RC161：** 修正 RC160 退步：你剛做過、隊友還沒消化的 Traversal，改由 BT 負責接近和助跑，移動中跟隨不介入。「還沒嘗試就失敗」（排隊第一位不動、對位逾時）改成退到入口後方再用原本的動作重試，返回沒有進展時交還一般跟隨，不傳送。WT 貼牆時忽略 initial overlap，並沿著牆面滑動。詳見 `START_HERE_RC161_1.0.1_zh-TW.md`。

**RC160：** F12 新增「06 移動中跟隨距離」（預設 5m，0 = 原本行為）。玩家移動中時，PIT 半徑（12m）內的隊友會持續跟上，不會停在原地等距離拉開；動作完成後也不再先急停。實作上只調整 PIT 自己 `Follow` 呼叫的參數，不新增移動寫入者。

**RC159（同時包含）：** 觀測能力，不改移動行為。新增內容如下：

- 每隻隊友 20Hz 的記憶體黑盒子。偵測到急煞，或玩家移動中隊友卻站著時，寫出前 4 秒、後 2 秒的資料，並附上歸因：最後寫入零輸入或停止的是誰（呼叫點與方法堆疊）、當時的移動擁有者、交接紀錄、Probe 階段、路線步驟。
- 每次動作的分段計時（`traversal.timeline`），以及動作結束到重新移動的延遲（`traversal.rejoin`）。
- 擁有權交接前後的速度（`motion.handoff`）、零輸入寫入者統計（`motion.zeroInput*`）。
- 每局標頭（`session.header`）：版本、DLL 雜湊、全部設定、已載入模組、PIT 跟隨距離、Fika host、ABPS 殭屍模式；以及轉接器狀態（`adapter.status`）。
- F12「04 Debug Log 詳細度」：Summary / Decision（預設）/ Trace。超過 48MB 自動分成 `-partN.jsonl`。
- F12「05 除錯疊加層」：在隊友頭上顯示擁有者、階段、速度、與玩家距離、正在寫零輸入的呼叫點，並標出目的地和入口／出口。
- `QA/Analyze-RaidLog.py`：每局自動產出報告（停頓排行與歸因、重新跟上延遲、交接、零輸入寫入者、舊版計數），新舊格式都能讀。

安裝：關閉遊戲，將 `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll` 覆蓋至 `BepInEx/plugins/BotTraversal/`，保留設定與 `Data/Learning`。

公開版本 1.0.1；組件／檔案版本 1.0.1.0；標記 V2-RC161-SPT416；詳細版本 1.0.1+RC161.SPT416。
