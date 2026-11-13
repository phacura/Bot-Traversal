# Bot Traversal 1.0.1 / RC169d：DropDown、失敗仲裁、排隊、門（測試 Bot）

適用 SPT AKI 4.1.6、PIT Fireteam 1.1.1（ORBIT 3.1.1 相容性檢查已更新）。包含 RC159～RC169 的全部內容（RC168 Agent 與 Walk 執行器、RC167 測試工具、RC166 以前的碰撞讓位與私有 NavMesh Link 說明保留在本檔後半）。

## RC169d：RC169c 實測修正（`20261113-124940-018-bigmap-g2`）

**RC169c 實測結果：** 沒有 BT 例外。DropDown 4/4 通過；Walk 10 次通過、2 次失敗（都是 #161 開門）。仲裁者 3 次決策，最長 1.15 秒。重新下達與回頭保護沒有再出問題（回頭 0 次），排隊交接間隔 p90 0.47 秒（目標 ≤ 3 秒）。

**1. #161 開門後沒有通過，反而繞遠路**
- 第一隻 Bot（Санька）在離門把 0.99 m 處就送出開門。EFT 的開門動作會先把身體帶到門把位置、播放手部動畫，然後門才開始轉。BT 等門時每 0.5 秒送一次「停住」和「轉向」，門因此一直停在「開門中（Interacting）」4 秒，判定逾時。
- 逾時後仲裁者選了「退回並繞路」，而且把這隻 Bot 的**整類 Walk link 隱藏 120 秒**（log 中 linkAreas 從 1610612736 變成 536870912），所以它改走一般路徑，直線 25 m 的目標走了 190 m。
- 它一離開，門在約 2.5 秒內就打開了，下一隻 Bot 正常通過。這表示是 BT 干擾了 EFT 的開門動作，不是門打不開。

**修正（照 EFT 原生 Bot 的開門方式）：**
- 先走到門把位置 0.3 m 內（或 1 秒沒有更靠近），停一下，再送出開門。
- 開門動作進行中，BT 完全不寫入移動和轉向，讓 EFT 自己完成。
- 門板轉開 60% 就可以通過（不用等 EFT 回報「已開」）。
- 從開始處理門算起最多等 6 秒（原本 4 秒），Execute 時間上限最多延長 7 秒。
- 開門逾時改為「可重試」：先在同一條 link 重試一次（門通常已經開了），不會一失敗就隱藏整類 link。上鎖的門仍然直接繞路。

**2. 為什麼不走附近較近的斜坡／崎嶇 WalkThrough**

這次的 log **只能看出一部分**：
- 看得到：第 220 秒那組目標直線只有 15～25 m，路線卻選了 60 m 外的 #161，實際走了約 128 m。
- 看不到：每條 link 為什麼沒有發布。舊版 log 只有各類的數量統計，沒有逐條原因。

所以我直接讀了學習資料（唯讀）來比對：
- **崎嶇 WalkThrough（約 -151, -43～-48）：** 往南的方向有 38、82、112 次走過的紀錄，但終點都沒有「停穩」紀錄。舊的匯入規則要求起點和終點都停穩，所以這些全部被略過。唯一有匯入的 #153 是往北的方向，而 link 是單向的。結果就是往南沒有 link 可用，只能繞到 #161。
- **斜坡 WalkThrough＋DropDown（約 -146, -18）：** 這是一連串很短的動作。開頭那段 WalkThrough（13 次）也因為沒有停穩紀錄被略過；DropDown 中有 4 條只成功過 1 次，未達發布門檻（至少 2 次）。其餘幾條（#49、#51、#72、#177）符合資格，但舊 log 看不出有沒有發布成功。這種幾乎沒有平地間隔的連續動作，本來就屬於 RC171「連續動作」。

**修正：**
- 玩家至少走過 3 次、但起點或終點沒有停穩紀錄的 WalkThrough，改用原始位置匯入（只限 WalkThrough）。和已匯入的 link 重複的不再匯入；仍要通過一樣的 NavMesh 幾何檢查。
- 這類新 link 的編號接在原本的後面，原有編號（例如 #161、#41）不會變。
- 以這張地圖的資料估算，會多 17 條，其中 9 條在崎嶇路段、1 條在斜坡。
- 記錄檔新增 `link.edges`：每條 link 的編號、類型、是否發布、沒發布的原因、成功次數、是否用原始位置。
- F12 的 link 按鍵現在除了最近 3 條可用的 link，也會列出你附近 15 m 內**不能用的 link 和原因**（格式：`Not usable: #編號 (類型) 距離 m: 原因`）。

**仍未處理：**
- 整類 link 隱藏 120 秒（逐條 link 隔離）在 RC171。
- 斜坡那種連續短動作在 RC171。

**重測重點：**
1. **#161 開門：** 第一隻 Bot 應該先走到門把旁、開門、不被打斷，門轉開後直接通過。`v2.agent.door` 應該依序出現 `approach` → `open` → `opened`；不應出現 `timeout`。
2. **崎嶇路段：** 從北邊（z 約 -25）下目標到南邊（z 約 -46），看是否改走崎嶇路段。
3. **F12 link 按鍵：** 站在斜坡和崎嶇路段旁邊各按一次，回報畫面上的「Not usable」原因給我。
4. **分析：** `python QA/Analyze-RaidLog.py <log>`，看「RC169d link.edges」和「F12 link key, unusable nearby」兩行。

## RC169c：RC169b 實測修正（`20261113-110528-306-bigmap-g2`）

**RC169b 實測結果：** 沒有 BT 例外。DropDown 13/13 通過；Walk 3 次通過、4 次失敗（#153 三次、#161 一次）。仲裁者 8 次決策、5 個結果，最長 2.01 秒，沒有超過 8 秒。強制失敗按了 1 次（ExecuteStalled），由「換一條 link」解決。交接間隔 p90 5.49 秒（9 筆），超過 3 秒的目標，原因見下面第 1 點。

**1. 根因：重新下達同一個目標時，EFT 會沿用舊路徑。**
EFT 的 `GoToPoint` 只在「目標不同」或「強制（force）」時才重算路徑；目標一樣（0.2 m 內）就直接保留舊路徑。BT 的「重新下達目的地」、繞路、脫困後重新下達、測試工具的重送，全部都是同一個目標、沒有 force，所以實際上都沒有效果。這次看到的兩個現象都是它造成的：
- **DropDown 通過後回頭看入口、被系統 reanchor：** Руслан 在 #44 強制失敗後改走 #41 並成功落下，但重新下達沒有生效，mover 還拿著「走到 #44 上方起點」的舊路徑，於是轉頭走回落差下方、卡住，BotMover 每幀重新接上（reanchor）。它在下方又排進 #44 的隊伍第一位，擋住 Андрей 11.64 秒，交接間隔 p90 因此變成 5.49 秒。
- **撞門後把門打開但沒有繼續走：** Андрей 在 #161 撞到門（通道 1.06 m 處），脫困回入口後「繞路」重新下達也沒生效；之後是 EFT 原生的 BotMover 開了門，但 BT 沒有給它新路徑，所以停在原地。後面的 Bot 因為門已經開著，正常通過。

**這版修正：**
1. **重新下達一定重算路徑（force）：** Agent 的重新下達、測試工具的重送與卡住重送都帶 force。第一次下達目標不變。
2. **通過後的回頭保護：** 通過 link 後 2 秒內，如果 mover 的下一個轉角在剛通過的 link 後方，而且靠近入口或比身體高 1 m 以上（例如落差上方），立刻重算路徑。記錄 `v2.agent.lookBack`。
3. **只有入口同一層的 Bot 才加入隊伍：** 在落差下方的 Bot 不會再排進上方 link 的隊伍、擋住真正要通過的 Bot。
4. **Walk 走廊的門（新功能，所有使用 Walk link 的 Bot 都適用）：**
   - Bot 會自己判斷門的狀態：門來自 Bot 自己的「路上的門」清單（EFT Bot 原本就會開的門），或 Walk 執行器撞到的碰撞體。
   - 門開著 → 直接走過。
   - 門關著 → 走到門前 1 m 內停下，用 EFT Bot 自己的開門動作開門（1.5 秒沒開始轉就再按一次），門開了再繼續走完通道。
   - 門正在轉動 → 原地等。
   - 門上鎖或不能操作 → 這次通過失敗（`doorLocked`），交給仲裁者繞路。停下 4 秒門仍沒開 → `doorTimeout`。
   - 等門時身體停住（第二種允許的零輸入 `StopIntent.DoorInteraction`），不算「沒有前進」，Execute 時間上限最多延長 5 秒。
   - 記錄 `v2.agent.door`（open／opened／locked／timeout），摘要 `doors`。

**#153（WalkThrough）：** 3 隻 Bot 都在通道 4.2～5.0 m 處往旁邊滑了約 1.5 m、爬上較高的地方後失敗。這是學習到的路線本身的幾何問題（路線不直或中間有障礙），不是邏輯錯誤；仲裁者 8 秒內都有處理（傳送或放手）。逐條 edge 的隔離（自動停用一直失敗的 link）在 RC171。之後 Bot 在兩點間來回跳，也是舊路徑問題，這版的 force 應一併改善。

**關於複雜組合（你的問題）：**
- **一條路線上有多個 Traversal 動作（例如 WalkThrough 之後再 DropDown）：現在就支援，** 依序執行：通過第一個 link 後交還 BotMover，Tracking 掃描路徑找到下一個 link 再接手。這次的回頭問題就是在這個交接點上被舊路徑破壞，RC169c 已修。
- **兩個動作中間沒有可站立的地面、必須連續做（真正的連續動作／combo）：** 尚未支援，排在 RC171「連續動作」。
- **Vault／Climb：** RC170。

**重測重點：**
1. 讓 Bot 走 #161（有門）：第一隻應該在門前停下、開門、繼續走完；摘要 `doors.opens` ≥ 1，`v2.agent.door` 有 `open` 和 `opened`。之後把門關上再測一次；也找一扇上鎖的門測 `doorLocked` → 繞路。
2. DropDown 後再下達另一個目標、或用強制失敗讓它換 link：通過後不應回頭看入口；若 `v2.agent.lookBack` 出現，下一秒路徑應已改正。
3. 4 隻排隊走同一個 DropDown：交接間隔 p90 ≤ 3 秒，落差下方的 Bot 不應出現在隊伍裡。
4. 分析：`python QA/Analyze-RaidLog.py <log.jsonl>`，看「RC169c doors」與「look-backs」兩行。

## RC169b：RC169 實測修正（`20261113-095714-054-bigmap-g2`）

**RC169 實測結果：** 沒有 BT 例外。DropDown 自然通過 12/12，交還 p90 0.021 秒、12/12 重新接上路徑，沒有被拉回、沒有外洩、沒有違規的零輸入。仲裁者 10 次決策、8 個結果，最長 1.65 秒，沒有超過 8 秒。強制失敗只按了 4 次（ExecuteStalled、ApproachStalled、OffCourse、LandingInvalid），全部 8 秒內有結果。

**但找到 5 個 RC169 的邏輯錯誤和 1 個測試工具問題，這版修正：**
1. **走開的 Bot 一直佔住 link：** 原本只看「沿通道方向越過出口幾公尺」，往旁邊走開的 Bot 永遠不算越過，要等 6 秒持有上限才放行下一隻（例：一隻 174.6 秒走完，下一隻 180.6 秒才放行）。現在身體離開通道範圍（左右 0.8 m）就立刻算清空。
2. **Walk 走廊放行到卡住的 Bot 身上：** 卡在通道中間、正在脫困（Recover）的 Bot 原本回報「出口區」，而 Walk 跟隨不看出口區，所以 #161 放行了下一隻撞上去。現在脫困中的 Bot 佔住整條 link；還在通道中間的身體算「通過中」。
3. **排隊中換目標仍然走 link：** 排隊或已放行往起點走的 Bot，若新目標的路線不再經過這條 link（例：176.6 秒換目標後仍在 181.2 秒走了 #41），現在會離開隊伍、交還 BotMover（`pathChanged`）。
4. **脫困到出口後沒有正常交還：** 脫困走到出口端時，同一幀又用過期的 Recover 狀態判斷，直接放手（`ladderApplied`），沒有經過 Exit → Rejoin，BotMover 沿舊路線走回同一條 link 又排一次隊（例：之後連續 queueTimeout → approachStalled ×2 → 繞路）。現在會正常經過 Exit → Rejoin（重新接上路徑）。
5. **排第 3、4 的 Bot 排隊逾時：** 排隊上限固定 10 秒，但排第 3 的要等前面 2 隻各走完一次（DropDown 一輪約 3～4 秒）。現在上限依加入時的名次增加：每多 1 隻在前面加 4 秒，最多加 20 秒。隊伍 6 秒沒前進仍然交給仲裁者。
6. **測試工具：Bot 疊在一起就凍住：** 40 次卡住偵測、19 次傳送，原因是身體重疊（3 隻產生在 0.1 m 內、4 隻送到同一點、卡住傳送把多隻移到同一點），BotMover 每幀重新接路徑而不動（遊戲原生行為，不是 RC169 邏輯）。現在：num7 產生點會避開 0.9 m 內的其他身體（包括剛要求、還沒出現的）；num8 一次送多隻時，第一隻到準心點，其他排在周圍 1.2 m 的圈上（彼此至少 1 m）；卡住傳送不會落在其他身體 0.8 m 內。

**驗收指標修正（坦白說明）：** RC169 寫的「4 隻排隊等待 p90 ≤ 3 秒」做不到，也不該做到：DropDown 一次只能一隻，第 4 隻本來就要等前面 3 輪（約 9～10 秒，這次 p90 9.9 秒就是這個）。真正能衡量排隊邏輯的是**交接間隔**：link 空出來到下一隻等待中的 Bot 被放行的時間。RC169b 新增這個量測（`v2.agent.summary` 的 `admission.gapP90`），驗收改成**交接間隔 p90 ≤ 3 秒**（離線模擬是 0.05 秒以內）。總等待時間仍會列出，只作參考。

**#161（Walk）請幫忙看一下：** 兩隻 Bot 都在通道約 1.04 m 處正面撞牆（座標約 -208.75, 0.1, -29.15），很可能是那裡有一扇關著的門，或學到的直線剛好擦到牆角。仲裁者處理正確（脫困、繞路、120 秒冷卻），但這條 link 本身可能不能用。逐條 link 隔離在 RC171。

**重新測試：**
1. **4 隻排隊（DropDown 與 Walk 各幾輪）：** 產生 4 隻（現在會自動錯開），F12「07 套用對象」= AllTestBots，按一次 num8。預期：依序通過，走開的 Bot 不再佔住 link，沒有 queueTimeout。
2. **排隊中換目標：** 4 隻排隊時，對其中一隻（NearestToCrosshair）按 num8 設一個不經過這條 link 的目標。預期：它離開隊伍直接走新路線（`v2.agent.release` reason `pathChanged`），後面的往前遞補。
3. **強制失敗 10 次：** 這次請按滿 10 次（Cycle 輪到全部 8 種），特別是 OffCourse（中段）會走「脫困到出口」這條修正過的路徑：預期 Exit → Rejoin 後正常繼續，不會回頭再排同一條 link。
4. **DropDown 再累積到 ≥ 20 次。**

`QA/Analyze-RaidLog.py` 的 RC169 段新增一行「RC169b handoff gap」：交接間隔 p90、樣本數、排隊中換路線的次數。

**離線測試：** QA/RC169 增加到 442 項（新增 52 項）：通道範圍清空與脫困佔住（含 #161 的回歸形狀）、交接間隔的量測規則（Walk 跟隨不算交接、晚到的不算、持有者失聯時從移除時間起算）、Queue／Approach 換路線、名次加時（排第 4 的 Bot 在每輪 3.6 秒的模擬中不逾時，舊的固定 10 秒會逾時）、2～12 隻送到同一點彼此至少 1 m，以及靜態釘選（脫困結束後不再用過期狀態判斷等）。RC169 原本「出口區回報」的釘選因設計變更而遷移。

## RC169：DropDown 執行器、失敗仲裁、入口排隊

**這版做了什麼（只影響 F12 測試 Bot，PIT 隊友、ORBIT 與其他 Bot 不受影響）：**
1. **DropDown：** 測試 Bot 現在也會走學到的 DropDown link。Agent 在起點接手，全速走出邊緣、落下，落地穩定 0.3 秒後確認位置（不能比終點低 1.5 m、不能偏離通道太遠），再交還給 BotMover。數值沿用舊核心 DropDown（學習資料錄製時的值）。
2. **失敗仲裁（8 秒保證）：** 每一次失敗都交給仲裁者決定下一步，每一步都寫 `v2.arbiter.decision`（哪一階、預算幾秒、哪些階被跳過以及原因），結束寫 `v2.arbiter.result`（幾秒後有結果、是否在 8 秒內）。
   - 沒開始動作就失敗（走不到起點、排隊太久、被擋）：退後 1 m 重走 → 再試一次 → 改走一般路徑（30 秒內不再用這一類 link）→ 放手。
   - 動作中失敗：身體已經在出口側就當作走完；在中間就先走到較近的一端；還在入口側則再試一次（只有暫時性原因）→ 3 m 內同方向的另一條 link → 走回起點改走一般路徑（120 秒冷卻）→ 放手。
   - 最後一階：測試 Bot 身體卡在 NavMesh 外時傳送回較近的一端（算「輔助」，不算原生通過）；否則以 unreachable 放手（120 秒冷卻）。
   - 同一隻 Bot 在同一條 link 20 秒內又失敗，會接著上次的階梯走（用過的不再用），不會無限重試。
3. **入口排隊：** 多隻 Bot 要走同一條 link 時依到達順序排隊。後面的 Bot 走到起點後方的等待位置（每隔 1 m、左右交錯）停下，前一隻越過出口 1 m 才放行下一隻（DropDown 一次一隻；Walk 走廊可以間隔 1.5 m 跟著走）。前方有身體擋住只會延長等待，不算失敗。排隊超過 10 秒、或隊伍 6 秒沒前進，交給仲裁者改走一般路徑。
4. **測試工具：** F12「12 強制失敗類型」（預設 Cycle，輪流 8 種）與「13 強制失敗快捷鍵」（num4）。每按一次，下一次嘗試就會以該類型失敗：ApproachStalled／QueueTimeout／BodyBlocked 在接手時觸發；ExecuteStalled／EngineRejected 在動作開始 0.4 秒；OffCourse 在中段；FellShort／LandingInvalid 在出口側。畫面會顯示「Forced failure armed: …」。
5. num8 的路線提示與 num5 的 link 提示都包含 DropDown，例如「route: link #166 (WalkThrough) > #48 (DropDown)」。排隊中的 Bot 不會被「卡住偵測」誤判。

**實測（目標模式用 Native；ORBIT 模式的 Bot 還不會用 link）：**
1. **DropDown ≥ 20 次：** 按 num5 找附近的 DropDown，在上方產生測試 Bot（num7），目標設在下方、而且繞路明顯較遠的位置（num8）。確認畫面的 route 有 DropDown。重複 20 次以上。
2. **4 隻排隊：** 在同一條 link 起點附近產生 4 隻測試 Bot，F12「07 套用對象」改成 AllTestBots，按一次 num8 讓 4 隻去同一個目標。預期：依序通過、後面的在起點後方停下等，不會來回走。DropDown 和 Walk 各測幾輪。
3. **強制失敗 10 次：** 「12 強制失敗類型」維持 Cycle。每次先按 num4，再按 num8 讓 Bot 走有 link 的路線，共 10 次（Cycle 會輪到全部 8 種）。預期每次都在 8 秒內：重新走成功、改走一般路徑、或放手／傳送，Bot 不會一直卡在原地。

把 LogOutput.log 和 jsonl 給我。`QA/Analyze-RaidLog.py` 的「RC169: Drop, failure arbiter, admission」段會列出：Drop 成功率、仲裁結果秒數（late 目標 0）、每條階梯、被跳過的階與原因、強制失敗次數與 8 秒內比例、排隊等待 p90。

**驗收：** DropDown ≥ 20 次、成功率 ≥ 95%；4 隻排隊等待 p90 ≤ 3 秒、沒有來回走動；強制失敗 10 次每次 8 秒內有結果，`v2.arbiter.decision` 完整。

**已知限制：** 救援搜尋（零樣本救援）不在這版，這兩階一定被跳過並記錄原因；等待位置與重新接近是直線移動；失敗冷卻以 link 類別為單位（NavMesh 只能整類隱藏），一條 DropDown 失敗會讓這隻 Bot 30～120 秒內不走任何 DropDown。

**離線測試：** QA/RC169 新增 390 項：以模擬時鐘窮舉 258,048 條失敗序列，全部 8 秒內有確定結果（最壞剛好 8 秒），每個被跳過的階都有原因；2～6 隻模擬 Bot 在 DropDown 上從未同時佔用通過區、放行順序等於到達順序、排隊名次只會前進；DropDown 落下模擬（乾淨落地、半空中誤報著地、卡在中間平台、偏離通道、被擋住）。RC168 的 5 個釘選測試因設計變更而遷移（Queue 開始使用、冷卻改為類別、Detour 新簽名、路線文字）。

## RC168f：下坡後卡死、不能再下目標；num8 合併 num5

**RC168e 實機（`20261112-220104-822-bigmap-g2`）：**
- 正反向都正常：6 次 crossing 全部成功（#157、#187、#166、#154），交還都重新貼合（6/6），拉回 0 次、瞬移 0 次、外洩 0 次、例外 0 次。
- 最後一趟下坡走完 #166、#154（487.4 秒交還正常），再走約 1.5 m 就停在 (-40.41, -6.28, -13.87)。之後 60 秒裡你又下了 6 次目標，每次路徑都是 PathComplete，但身體一公分都沒動（每次記錄的起點完全相同），BotMover 也一直認為自己「正在移動」，所以 3 秒重送也沒觸發。
- 這局的記錄不足以確定是哪一層擋住：可能是 BotMover 的 NavMesh 貼合在那個陡坡上一直失敗（`method_12` 每幀把身體放回上一次貼合的位置），也可能是身體卡在碎石的碰撞體裡。這版先讓測試能繼續，並把能擋住身體的每一層都記下來。

**修正：**
1. **卡住偵測（只限測試 Bot）：** 測試目標執行中，身體 3 秒內移動不到 0.3 m（而且 Agent 沒有抓著身體）就算卡住，記錄 `test.stuck`：BotMover 的貼合狀態、是否被暫停（OwnsMover / 舊版閘門）、動作租約、Agent 狀態、路徑索引與下一個轉角、是否著地、移動狀態、腳下碰撞體、與 NavMesh 的距離，以及這段時間 BotMover `SetPlayerToNavMesh` 的成功／失敗／superFail 次數。
2. **自動脫困：** 第 1 段（3 秒）把 BotMover 重新貼合到身體並重新送出目標；第 2 段（6 秒）沿路徑往前移到 1.5 m 內的 NavMesh 點（會看到小跳一下，畫面提示「moved 1.5 m along its path」），再重新送出。每趟最多 4 次，`test.result` 加上 `unsticks` 和 `navLinkFails`。這是測試工具的保底，不是正式修正；下一局的 `test.stuck` 會告訴我們真正的原因。
3. **num8 合併 num5：** num8 本來就不需要先按 num5（num5 只是顯示你附近的 link）。現在 num8 送出目標後，畫面直接顯示這條路線會走哪些 Walk link，例如「route: Walk link #166 (WalkThrough) > #154 (WalkThrough)」，沒有就顯示「route: no Walk link」，link 被關閉時顯示原因。num5 保留為選用。`test.target` 加上 `routeLinks`。
4. `Analyze-RaidLog.py` 列出卡住與脫困次數、各目標路線用到的 link。

**實測：** 同一條路線上下坡各 10 次以上，只用 num7（產生）和 num8（目標），看畫面上的 route 提示。如果出現「Test bot stuck」，記下位置，等它自己脫困後繼續測。把 LogOutput.log 和 jsonl 給我，主要看 `test.stuck` 的 probe。

## RC168e：第一次成功後就變成 physical leak；Link 綁定到 Target

**RC168d 實機（`20261112-211018-662-bigmap-g2`）：**
- 第一趟（坡下 → 坡頂後方）Agent 走了 #166 和 #154，兩次都 crossed，交還都重新貼合（2/2），拉回 0 次，瞬移 0 次，沒有任何例外。RC168d 的修正有效。
- 但走 #154 的出口時，身體在 0.5 秒內經過了 DropDown #48 的兩端。#48 兩端之間沒有 NavMesh 路徑（baseline 無限大），physical 掃描就判定「沒經過 BT 執行器卻穿過了 link」，`link.leak physical`，全部 97 條 link 被撤銷。之後再按 Target，畫面只會顯示「Walk links: not published (disabled: leak:physical)」，無法繼續測。
- RC168c 只豁免了 Walk 類 link，#48 是 DropDown，所以沒被豁免。

**修正：**
1. **Agent 自己帶著走的身體不算外洩：** physical 掃描在兩端之間的時間窗內，只要這隻 Bot 的 Agent 正在接手（Idle、Tracking 以外的狀態），或在窗開始前 2 秒內才走完 link，就不算外洩，不管經過的是哪一類 link 的端點（`AgentHost.DroveSince`）。
2. **Link 綁定到 Target：** 測試 Bot 只有在自己的 F12 Target 執行期間看得到 Walk link：按下 Target 送出的那一次，到抵達、逾時、被新 Target 取代或結束為止。沒有 Target 時完全看不到 link（自己亂走不會碰到）。
3. **測試 Bot 的外洩只結束那一趟：** 外洩如果是測試 Bot 造成的（不是 PIT 隊友），只結束那隻 Bot 的這一趟（`test.result` outcome `leak:physical` 或 `leak:moverPath`），它的 Agent 若正在通道裡會先走完再交還，其他 Agent 不受影響，link 保持開啟，直接再按 Target 就能繼續測。畫面會顯示「Link leak by test bot (#… ): this run ended, links stay on (n/5)」。
4. **保險：** 同一局測試 Bot 外洩超過 5 次，或外洩的是其他 Bot，仍然照舊撤銷全部 link。`link.leak` 加上 `action`（`endTestRun` / `disableAllLinksForRaid`）和次數。
5. `Analyze-RaidLog.py`：外洩列出採取的動作；修正 Agent 段的百分位數在 crossing 少時會當掉。

**實測：** 同 RC168d 的路線，坡下 → 坡頂後方、坡頂 → 坡下各 10 次以上，連續測、不重開 raid。看到「this run ended, links stay on」就直接再按 Target。把 LogOutput.log 和 jsonl 給我，看 `link.leak`（目標 0，有的話看 action）、`v2.agent.snapBack`（目標 0）和 `test.jump`。

## RC168d：上坡走完又被拉回坡底；移除 Bot 後每幀例外

**RC168c 實機（`20261112-163934-158-bigmap-g2`）：**
- 上坡（#157，碎石坡）：Agent 接手並走完（`v2.agent.result` crossed，AdvanceCorner，交還 0.02 秒）。但同一筆記錄裡，身體已經在 (-39.04, -5.91, -14.47)，比起點還低、還後面，離終點 3.7 m。之後 Bot 在坡底來回 35 秒（走了 165 m，直線只有 10 m），也就是你看到的「一直鬼拉腳上不去」。
- 原因：BotMover 會記住「上一次成功貼合 NavMesh 的位置」（`_prevSuccessLinkedFrom`）。Agent 走 link 時，BT 讓 BotMover 暫停，所以這個位置停在接手前的坡底。交還後的第一幀，`BotMover.method_12` 看到身體離那個位置超過 0.3 m，就把 Bot 放回那裡；貼合失敗時的傳送（`FindBetterPosition`）也以那個位置為準。之後 Bot 每次往坡上走，都又被拉回去。
- 下坡：這幾次的路線都沒有經過 link（`test.result` 的 `edges` 是空的），全程是 BotMover 原生移動，Agent 沒有參與。最後的瞬移是原生移動器把身體貼回 NavMesh（`CastFromPos` 直接設定位置，或貼合失敗時傳送）。這版先加記錄量化，還沒有改原生移動。
- 第一隻測試 Bot 被清除後，Agent 放手時讀了已經被銷毀的身體位置（RC168c 新增的記錄），丟出 NullReferenceException；例外處理的重設又讀同一個位置，Agent 永遠移除不掉，每幀重複 19,750 次，link 也被撤銷（`exception:NullReferenceException`）。

**修正：**
1. **交還前重新貼合（`BotMoverAdapter.Relink`）：** 交還的那一刻，把 BotMover 的「上一次成功貼合位置」設成身體旁最近的 NavMesh 點（2 m 內），同時更新貼合時間、`_linkedToNavmeshInitially`、`_lastGoodCastPoint`、`PositionOnWayInner`，清掉避讓偏移。寫入的欄位和 BotMover 自己成功貼合後寫的一樣。抓著身體時放手（`Release`）、從起點改走一般路徑（`Detour`）時也一樣做。
2. **拉回偵測：** 交還後 2 秒內，身體一幀移動超過 1 m 就記錄 `v2.agent.snapBack`（從哪裡、到哪裡、是否往起點方向、有沒有重新貼合、BotMover 的貼合狀態）。目標 0。
3. **所有測試 Bot 的瞬移記錄：** 測試目標執行期間，身體一幀移動超過 1 m 就記錄 `test.jump`（最多 8 筆，含高度差、BotMover 貼合狀態、與 NavMesh 的距離），`test.result` 加上 `jumps` 次數。沒有 Agent 的下坡也會記錄，下一局可以確認瞬移的來源。
4. **例外不再擴散：** 記錄只透過安全讀取取得身體位置（Bot 或身體已銷毀就略過）。每個 Agent 的更新和重設各自包在 try 中，出錯只移除那一個 Agent（`v2.agent.release` dropped=true），其他照常；重設一定清空 Agent 表；同一個例外只記錄一次。`v2.agent.summary` 加上 `relinks`、`snapBacks`、`faults`、`agentFaults`。
5. `Analyze-RaidLog.py` 會列出重新貼合比例、拉回次數、Agent 例外次數、一幀瞬移。

**實測：** 同 RC168c 的位置。#157 上坡（坡下產生 Bot，目標設在坡頂後方）10 次以上，確認 Bot 走完後留在坡頂並繼續往目標走；再測反方向下坡 10 次。中途用清除鍵移除 Bot 一次，確認 LogOutput 沒有連續的例外。把 LogOutput.log 和 jsonl 給我，看 `v2.agent.snapBack`（目標 0）和 `test.jump` 的位置。

## RC168c：Bot 走 link 時停在通道中間、卡進地面

**RC168b 實機（`20261112-155559-259-bigmap-g2`）：**
- 友好保護有效：4 隻測試 Bot 沒有被隊友攻擊（`test.hostility` 攔下 PIT 的 `MakeEnemy` 8 次、寫入 42 次，清掉群組敵人紀錄 17 次）。
- 第一次真的走 link：Agent 在 #157（WalkThrough，碎石坡，2.5 m 上升 2.1 m）起點接手。1.1 秒後，外洩偵測認為 Bot「走過」旁邊的 #155（起訖點與 #157 幾乎重疊），判定外洩，撤銷全部 97 條 link。
- Agent 因此在通道中間放手（`v2.agent.release` held=true，state=Execute）。Bot 停在 NavMesh 外，被移動器拉進地面，卡了 41.6 秒，直到你清除它。之後這局沒有 link 可測。

**修正：**
1. **外洩判定：** Core v2 測試 Bot 本來就看得到所有 Walk link，它的身體走過任何 Walk link 都不算外洩。其他所有 Bot 照舊檢查。
2. **不在通道中間放手：** 撤銷 link、外洩、範圍關閉、沒有隊友、BT Traversal 關閉時，正在通道裡（Execute、Exit、Approach）的 Agent 會先把 Bot 走到通道端點再交還（`v2.agent.finishing`）。交還時重新送出的路徑不使用 link，也不會再走同一條 link。只有離開 raid 或程式例外才立刻放手。
3. **戰鬥：** 在通道裡遇到敵人時，等走出通道才交還（每個狀態仍有時間上限）；只有死亡會立刻放手。追蹤中（Bot 還在 NavMesh 上）遇到敵人則照舊立刻交還。
4. **記錄：** `v2.agent.release`、`v2.agent.result`、`v2.agent.finishing` 加上身體位置與最近 NavMesh 的高度差（`navMesh.dy`，正值表示身體在 NavMesh 上方）。`Analyze-RaidLog.py` 會列出「抓著身體時放手」（目標 0）、「重設後走完」與外洩次數。

**實測：** 方法同下面的 RC168。你這局的位置正好可以測：#157 起點 (-39.8, -5.3, -13.2) → 終點 (-38.9, -3.2, -10.8)，以及 #155（起點 (-39.5, -5.5, -13.6)）。#154 是 #155 的反向。請在碎石坡下方產生 Bot，目標設在坡頂後方，正反方向各測 10 次以上，並看 Bot 走完後是否站在地面上。

## RC168b：測試 Bot 一產生就被 PIT 隊友射殺

**RC168 實機（`20261112-150329-344-bigmap-g2`）：** 測試 Scav 產生後 2～6 秒就被 PIT 隊友打死（ORBIT 記錄 `SPAWN DEATH`，兇手是 Ghost、Leon），雙方互相敵對。Bot 產生在離隊友較遠的地方，又沒辦法測試 link。這一局沒有任何一次 Walk link 測試。

**原因：** RC167 的友好中立只攔遊戲的三個入口（`BotsGroup.IsPlayerEnemy`、`AddEnemy`、`CheckAndAddEnemy`）。PIT 的 `Enemy.MakeEnemy` 在 `AddEnemy` 拒絕後不會停：它自己建立群組敵人紀錄、呼叫 `BotMemory.AddEnemy`，最後還直接寫入 `BotEnemiesController`。PIT 的感知、被擊中、聲音、指揮推進等十幾個地方都經過它。

**修正：** 再加三層保護，規則不變（`TestToolsPolicy.ForceFriendly`：測試 Bot 與任何非感染者互不為敵；「10 對感染者友好」關閉時，感染者可以攻擊測試 Bot）。
1. 攔截 `BotMemory.AddEnemy`：遊戲、SAIN、PIT 寫入單一 Bot 的敵人紀錄都會經過這裡。
2. 有 PIT 時攔截 `pitTeam.Utils.Enemy.MakeEnemy`，回傳 null（這本來就是它自己的一種結果，呼叫端都會處理）。
3. 有測試 Bot 時，每 0.25 秒檢查一次所有 Bot：測試 Bot 與其他 Bot 之間的敵人紀錄，用遊戲自己的移除方式清掉（`BotsGroup.RemoveEnemy` 會通知 SAIN；`DeleteInfoAboutEnemy` 會清掉目前的攻擊目標）。這和敵人死亡時遊戲移除紀錄的方式相同。

新事件 `test.hostility`：最多每 2 秒一筆，記錄清掉與攔下的次數，以及最後一組名字。`Analyze-RaidLog.py` 的測試 Bot 一節會顯示總數。

**另外：** 這一局的兩次目標都用了「06 目標模式」ORBIT，但 Bot 產生時「04 ORBIT接管」是關的，所以 ORBIT 沒有接手（`orbitNoAgentForBot`）。現在畫面會直接寫出原因：`orbitNotEnabledAtSpawn`。測 Walk link 請用 **Native**（或 QB 模擬、LB 模擬）。

**實機確認：**
- 測試 Bot 產生在隊友旁邊，雙方都不開火，並維持至少 2 分鐘。
- 隊友照常攻擊真正的敵人。
- 有 `test.hostility` 事件時，表示保護確實攔下了 PIT 的敵人紀錄。
- 確認後依下面 RC168 的方式測 Walk link。

## RC167b 實機結果（`20261112-125423-215-bigmap-g2`）

| 項目 | 結果 |
|---|---|
| 產生測試 Bot | 6 次全部成功 |
| ORBIT 目標 | 4 次送出，1 次抵達，其餘你按了清除或換目標 |
| QB 模擬目標 | 2 次送出，都在抵達前清除 |
| Native、LB 模擬目標 | 25 次**全部失敗**：`issueException:NullReferenceException` |

**Native／LB 失敗的原因：** 測試 Bot 產生時，AI core point 是 -1（沒有指定）。遊戲的 `BotOwner.GoToPoint` 會讀 `StartCorePoint.ConnectionGroupId`，所以每次都丟出 NullReferenceException。QB 模擬和 ORBIT 不經過這段，所以正常。

**另一個問題：** 每一隻測試 Bot 都被 ORBIT 接管了（即使「04 ORBIT接管」是關閉的），Bot 自己的大腦也會一直改寫目的地。例如第二次 QB 模擬走了 40.7 m，結束時卻離目標 79.6 m。

**修正（併入 RC168）：**

1. 產生時選一個 core point，和遊戲相同：先找 NavMesh 雙向可到達的，找不到就用最近的。`test.spawn` 會記錄 `corePointId`。
2. 「04 ORBIT接管」關閉時，ORBIT 不會接管測試 Bot（BT 修補 ORBIT 自己的角色排除判斷）。開啟時才交給 ORBIT。
3. Native／QB／LB 測試進行中，測試工具和 Core v2 以外的來源（Bot 自己的大腦、巡邏、SAIN 等）給的目的地與 `StopMove` 一律丟棄。ORBIT 模式不攔。
4. 測試 Bot 關閉 StandBy，離你很遠也會繼續動。
5. 送出目標失敗時，`LogOutput.log` 會記錄完整的例外堆疊。

## RC168：Core v2 Agent、Walk 執行器

**目的：** 第一次讓 Bot 真的使用私有 link。這一版只有 F12 測試 Bot 會用，種類只有 Walk 類（WalkThrough、PhysicalCorridor）。**PIT 隊友、ORBIT 接管的 Bot、其他所有 Bot 都不受影響**，它們仍然看不到任何 link。

### F12 新增

| 位置 | 選項 | 預設 | 說明 |
|---|---|---|---|
| Bot Traversal | 07 Core v2 範圍 | TestBotsOnly | Off：沒有 Bot 使用 link（回到 RC166 觀察模式）。TestBotsOnly：F12 測試 Bot 可以使用 Walk link。 |
| Bot Traversal Test Tools | 11 Walk Link提示快捷鍵 | 小鍵盤 5 | 在畫面上顯示離你最近的 3 條 Walk link：距離、相對你視線的方向、高度差、link 往哪個方向走。 |

### 運作方式

1. 你用目標快捷鍵送出 Native、QB 模擬或 LB 模擬目標時，BT 在這次路徑查詢中讓這隻測試 Bot 看得到 Walk link。
2. 如果 Bot 的路徑經過 link，它的 Agent 開始追蹤。Bot 走到 link 起點（助跑點）約 1 m 內時，Agent 接手。
3. 接手後，BotMover 暫停輸出，也暫停把 Bot 拉回 NavMesh（舊核心既有的 5 個 patch 多一個條件）。Agent 沿 link 走到終點（站穩點），碰到牆時沿牆滑動（RC161 的規則移植過來）。
4. 到達後交還給 BotMover：
   - 優先把 BotMover 原本路徑的轉角推進到 link 之後，不重算路徑；
   - 不行就重新送出原本的目標；
   - 都不行才放手。
   交還時最多延續最後的移動輸入 0.25 秒，避免急煞。
5. 失敗時：第一次回到助跑點重走一次；第二次先走回助跑點（在 NavMesh 上），再讓這隻 Bot 60 秒內看不到 Walk link，改走一般路徑。先走回去，是因為從 link 中間（NavMesh 外）要求路徑時，遊戲的 `GoToPoint` 可能直接把 Bot 傳送走。所有狀態都有時間上限，Agent 不會一直卡住 Bot。

**外洩偵測：** Core v2 測試 Bot 拿到經過它看得到的 link 的路徑，不算外洩。它的 Agent 自己走過的 link，也不算實體外洩。其他任何 Bot 只要碰到 link，仍然立刻全域停用。

### 實機測試方式

**需要：**
- 這局有 PIT 隊友。Core v2 只在有隊友時發布 link。
- F12：「Test Tools 01 啟用」開、「04 ORBIT接管」關、「06 目標模式」Native（之後也可以試 QB 模擬、LB 模擬）、「Bot Traversal 07 Core v2 範圍」TestBotsOnly。

**步驟：**
1. 按 **小鍵盤 5** 找最近的 Walk link。
2. 在 link 起點前幾公尺產生測試 Bot（小鍵盤 7）。
3. 把目標設在 link 終點之後、繞路明顯較遠的位置（小鍵盤 8）。
4. 重複 20 次以上，正反方向都要測（有反向 link 的地方）。

**bigmap 上適合測試的位置（取自學習資料）：**
- 你上次測試的位置旁邊就有一條：起點約 (471.0, 4.3, -142.3)，往西到 (465.9, 6.2, -142.2)，上升約 1.9 m，學習資料記錄 518 次成功。附近還有 4 條起點不同、終點相同的 link。
- 雙向都有的：(350.8, 0.8, -104.3) ↔ (352.9, 4.3, -110.8)；(-39.8, -5.1, -12.8) ↔ (-39.1, -3.5, -11.2)。

**驗收：**
- Walk 類通過 ≥ 20 次，成功率 ≥ 95%。
- 動作結束到 BotMover 重新移動：p90 ≤ 0.3 秒；交接急煞 ≤ 5%；沒有原因的零輸入：0 次。
- 外洩 0 次；PIT 隊友的行為與 KPI 和 RC167 相同。

`QA/Analyze-RaidLog.py` 新增「Test bots and Core v2 agents」一節，會直接算出上面這些數字。

**JSONL 事件：**
- `v2.agent.crossing`：接手，含觸發原因、距離、速度。
- `v2.agent.result`：結果。`crossed` 會附交還策略、延遲與是否急煞；`failed` 會附原因。
- `v2.agent.failure`、`v2.agent.release`：失敗階梯與沒有走完的放手。
- `v2.agent.summary`：每 60 秒一筆統計。
- `test.result` 的 `edges`：這次測試經過的 link。

### 已知限制

- **只有 BT 替測試 Bot 發出的路徑查詢看得到 link：** 送出目標時，以及 Agent 交還時重新送出目標時。遊戲之後自己重算路徑（例如卡住後重算）看不到 link，會改走一般路徑；這是安全的方向。讓其他移動器自己的查詢也看得到 link，是 RC173 轉接器的工作。
- link 是從助跑點到站穩點的直線通道。學習資料裡彎曲的 WalkThrough 只能靠沿牆滑動。
- 寫入權限 patch 的 4 處 `IsFollower` 判斷沒有改：RC168 的 v2 Bot 都不是隊友，這些判斷本來就直接放行。測試 Bot 改由新的 `TestBotMotionGuard` 處理；RC172 切換 PIT 隊友時再改這 4 處。
- `MotionDriver` 直接呼叫遊戲的 `Player.Move`，沒有登記進 control catalog（和 RC167 的測試工具相同）：backend 的授權只認 PIT 隊友的寫入範圍。
- 沒有實機確認。離線只有編譯、90 項狀態機與政策測試，以及完整 QA。

---

## RC167b：測試 Bot 產生後沒有身體、不能動

你回報（`20261112-110740-479-bigmap-g2`）：測試 Bot 產生後沒有正確的實體，不能移動也不能做任何事。截圖只看到一件背心掛在牆上，沒有身體。

**log 顯示：** 兩次「Requesting test bot」都送出了，但沒有任何「Test bot spawned」，也沒有失敗訊息：產生流程在中途就消失了，而且沒有被偵測到。

**原因：** 遊戲的 `BotSpawner.SpawnBotsInZoneOnPositions` 最後會呼叫 `IBotCreator.ActivateBot(BotCreationData, ...)`，它會**忽略**我放進 `BotCreationData` 的 profile：它從客戶端共用的 profile 池挑一個，池裡沒有就向 backend 另外要（殭屍模式下正好被 ABPS 濾掉）。我的 profile 沒有被使用，也沒有載入它的外觀與裝備資源，Bot 就產生不完整。

**修正：**

1. 改用遊戲本來就有的「指定 profile」產生方式：`IBotCreator.ActivateBot(profile, position, zone, ...)`，只產生我指定的那個 profile；`BotSpawner` 自己的登記（Bot 清單、數量、區域）由 `ActivateBotCallback` 照原本流程完成。
2. 產生前先載入這個 profile 的所有外觀與裝備資源（和遊戲正常流程一樣的 `LoadBundlesAndCreatePools`），載入完成才建立 Bot。
3. 產生流程分三個階段，每個階段都有時間上限，失敗一定會出現在畫面和 `test.spawn` 事件：
   - 向 server 要 profile（30 秒，`timeout`／`serverError`）；
   - 載入資源（90 秒，`bundleLoadTimeout`／`bundleLoadFailed`）；
   - 建立 Bot 後等它回報完成（25 秒，`spawnCallbackTimeout`）。

**沒有實機確認。** 離線只能確認編譯通過；要看實機是否產生出完整的 Bot。如果還是失敗，請把 `LogOutput.log` 和 JSONL 給我，這一版會有明確的失敗原因。

## RC166f 實機結果（`20261111-223007-091-bigmap-g2`）

你回報沒有太大問題。log 確認：

| 項目 | RC166e | RC166f |
|---|---:|---:|
| 8 秒以上卡住 | 0 | 0 |
| 找不到位置 | 71 | 20 |
| 和你接觸最長 | 3.9 秒 | 1.8 秒 |
| 外洩 | 0 | 0 |

- 讓位後停留 53 次，拒絕了 128 次 PIT 把隊友拉回你身邊的指令；BT 自己的跟隨路徑在停留中朝你走的次數是 **0**，所以不需要攔截 BT 自己的路徑。
- 隊友之間最長的一次接觸是 5.1 秒（Ghost 和 Knight，168 秒），發生在你手動集合傳送之後，兩隻都不在讓位狀態，屬於傳送後落點重疊，沒有再追查。
- 這一版沒有改動隊友的行為。

## RC167：F12 測試工具

**目的：** 讓不是 PIT 隊友的 Bot 可以在可控的情況下測試。之後 RC168 起的每一個 Traversal 動作都要靠它驗收。這一版**沒有改變任何 Bot 的行為**，所有工具預設關閉。

### 安裝（三個東西，後兩個選用）

1. **客戶端：** 關閉遊戲，用 `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll` 覆蓋 `BepInEx/plugins/BotTraversal/BotTraversal.dll`。
2. **BT server 元件（產生測試 Bot 需要）：** 把整個 `BotTraversalServer/dist/BotTraversalServer` 資料夾複製到 `SPT_Runtime/user/mods/`，重新啟動 SPT server。啟動時 server 視窗會出現 `[Bot Traversal] Test bot route ready: /bottraversal/testbot/generate`。沒有看到這一行，產生測試 Bot 會失敗並顯示原因。
3. **ABPS R5（選用）：** 用 `ABPS-2.1.0-SPT4.1.6-Source-Port-R5-BAT.zip` 重新建置並安裝 ABPS 客戶端。只新增一個公開的豁免 API，其他和 R4 相同；沒有安裝也可以用（見下方）。

### F12「Bot Traversal Test Tools」

| 選項 | 預設 | 說明 |
|---|---|---|
| 01 啟用測試工具 | 關 | 關閉時所有快捷鍵都不動作，也不會產生任何開銷。 |
| 02 測試Bot種類 | Scav (assault) | 下拉列出遊戲內所有 `WildSpawnType`，附易讀名稱；BlackDiv、RUAF、UNTAR 等自訂角色會標示 `custom`。 |
| 03 測試Bot難度 | normal | 產生的 profile 難度。 |
| 04 ORBIT接管 | 關 | 開啟時這次產生記為 ORBIT 測試；ORBIT 是否接管這隻 Bot 由 ORBIT 自己的角色設定決定，`test.target` 事件的 `orbitAgent` 欄位會記錄結果。 |
| 05 產生快捷鍵 | 小鍵盤 7 | 在準星所指的地面（移到 2m 內的 NavMesh 點）產生一隻測試 Bot。 |
| 06 目標模式 | Native | Native：`BotOwner.GoToPoint`。QuestingBotsSim：`NavMesh.CalculatePath` 後呼叫 `Mover.GoToByWay(corners, 0.5)`（QuestingBots 的呼叫方式，只是模擬）。LootingBotsSim：`GoToPoint(目的地, true, -1, false, false)`（LootingBots 的呼叫方式，只是模擬）。Orbit：ORBIT 自己的 `MovementSystem.MoveToByPath`。 |
| 07 套用對象 | 準星最近的 | 準星最近的測試 Bot／最後產生的／全部測試 Bot。 |
| 08 目標快捷鍵 | 小鍵盤 8 | 把準星所指的地面設為選定測試 Bot 的目標。 |
| 09 清除快捷鍵 | 小鍵盤 9 | 移除全部測試 Bot。 |
| 10 對感染者友好 | 開 | 測試 Bot 和 ABPS 殭屍（infected）互不視為敵人；關閉後殭屍會攻擊測試 Bot。 |

- 只在 Fika host（或沒有 Fika 的單機）啟用。Fika client 按快捷鍵只會看到一則提示。
- 每個失敗都會顯示畫面通知，並寫成事件，不會靜默失敗。

### 測試 Bot 怎麼產生（為什麼要 server 元件）

- ABPS 殭屍模式在 server 端攔截 `BotController.Generate`，只留下 infected 角色；一般的產生請求會被濾掉。
- BT server 元件另外提供 `/bottraversal/testbot/generate`，直接呼叫 `BotController.GenerateBotWaves`（`Generate` 裡真正產生 Bot 的那個受保護方法），ABPS 的攔截碰不到它。回傳格式和 `/client/game/bot/generate` 相同。
- 客戶端先載入這個 profile 的外觀與裝備資源，再用 `IBotCreator.ActivateBot(profile, position, zone, ...)` 在你指定的點位產生（RC167 用的 `SpawnBotsInZoneOnPositions` 會忽略指定的 profile，RC167b 起不再使用）。所以殭屍模式開或關都一樣。
- 這個產生路徑直接指定點位，不經過 ABPS 的 `TryToSpawnInZone` 上限判斷；遊戲本身的 Bot 總數上限是否還會擋住，要實機確認。
- `test.spawn` 的失敗原因：`serverError`、`timeout`、`serverReturnedNoBot`、`bundleLoadTimeout`、`bundleLoadFailed`、`noBotSpawner`、`noBotZone`、`noBotCreator`、`activateException`、`spawnCallbackTimeout`。

### 友好中立

- 測試 Bot 的 profile id 在產生當下就登記（敵我判斷在建立 Bot 的過程中就會執行）。
- 對 `BotsGroup.IsPlayerEnemy`、`AddEnemy`、`CheckAndAddEnemy` 加上最高優先權的 prefix：只要任一方是測試 Bot，就回報「不是敵人」，也不加入敵人名單。雙向，對象包含你、PIT 隊友、其他測試 Bot 與一般 Bot。沒有測試 Bot 時，這些檢查完全不變。
- 測試 Bot 不加入 PIT 小隊。

### 防止被 ABPS 清掉

- ABPS 的「遠距離清除」（Enable Despawning）會清掉距離玩家太遠的 Scav／PMC。
- 有 R5：BT 呼叫 `AbpsExternalExemptions.Register(profileId)`（反射，沒有建置時相依）。
- 沒有 R5：BT 自己在 ABPS 的 `AttemptToDespawnBot` 前加一個 prefix，同樣不清掉測試 Bot。
- `test.spawn` 事件的 `abpsExemptionApi` 欄位記錄是哪一種。

### 觀測事件

| 事件 | 內容 |
|---|---|
| `test.spawn` | 是否成功、角色、位置、所在 zone、暱稱、失敗原因 |
| `test.target` | 目標模式、起點、終點、直線距離、路徑狀態、ORBIT 是否有 agent、失敗原因 |
| `test.result` | 是否抵達（arrived／timeout／botGone／replaced／cleared）、耗時、直線距離、實際走的距離、停頓次數與最長停頓（8 秒內不到 1m 算一次）、重新下達次數 |
| `test.clear` | 移除數量 |

- 抵達的判定：水平距離 2m 內、高度差 2.5m 內。逾時：每公尺 4 秒，最少 45 秒、最多 600 秒。
- 測試 Bot 停下時，每 3 秒重新下達一次同樣的目標（任務或拾取邏輯會做的事），次數記在 `resends`。
- 8 秒保證（看門狗）和傳送救援目前只套用在 PIT 隊友。測試 Bot 只記錄停頓，不會被傳送。
- `edges` 欄位目前是空的：這一版沒有任何 Bot 看得到私有 link，RC168 才開始。

### 離線驗證

- 正式程式 0 錯誤。
- 新增 `QA/RC167/Tests`，共 38 項：敵我規則的真值表（含感染者開關）、生成點接受條件、準星選取（射線距離、背後與過遠的排除、平手）、角色名稱（含自訂角色）、抵達／逾時／停頓的追蹤。
- BT server 元件 `BotTraversalServer` 在這台機器上用 SPT 4.1.6 的 server DLL 編譯通過（0 錯誤）。
- ABPS R5 客戶端用 SPT 4.1.6 的遊戲 DLL 編譯通過（0 錯誤）。
- 完整 `QA/Run-CorridorQA.ps1` 的結果見提交訊息。
- **沒有在遊戲或 server 中執行。**

### 還沒有實機確認的項目

1. server 元件的路由是否正常回應，以及 `GenerateBotWaves` 這個受保護方法在 SPT 4.1.6 上以反射呼叫的結果。
2. 客戶端用 `ClientBackendSession.Send` 讀取回應、並用 `SpawnBotsInZoneOnPositions` 產生 Bot 的流程。
3. SAIN 對測試 Bot 的敵人判斷是否被上面的三個 prefix 完全擋住（驗收：測試 Bot 10 分鐘內沒有攻擊你或隊友，也沒有被攻擊）。
4. ORBIT 是否會接管測試 Bot（由 ORBIT 的角色設定決定）。
5. Adaptive Bot Culling 會不會在遠距離時停用測試 Bot 的 AI（這個沒有豁免機制）。

### 實機驗收

1. 啟用後，在準星對準的地面按小鍵盤 7：畫面出現「Test bot spawned」，並有 `test.spawn ok=true`。
2. 殭屍模式開與關，都能產生原生角色、BlackDiv、RUAF、UNTAR 各至少一種。
3. 測試 Bot 10 分鐘內沒有攻擊你或隊友，也沒有被攻擊；離你很遠時沒有被 ABPS 清掉。
4. 四種目標模式（Native、QuestingBotsSim、LootingBotsSim、Orbit）都能讓測試 Bot 走到 100m 外的目標（`test.result outcome=arrived`）。Orbit 需要 ORBIT 接管的 Bot，否則 `test.target` 會記錄 `orbitNoAgentForBot`。
5. Fika client 按快捷鍵只會看到提示，沒有任何動作。
6. 小鍵盤 9 能清除全部測試 Bot。
7. 開「03 Debug Logging」跑一局，把 JSONL 和 `LogOutput.log` 給我。

### 下一版

**RC168：Agent、移動寫入、Walk 執行器。** 第一次讓測試 Bot 真的使用私有 link（只有測試 Bot、只有 WalkThrough 與 PhysicalCorridor）。建議使用 Opus 5.5、effort high。

# 以下是 RC166 以前仍然有效的內容

## RC166f：整排同時後退，讓位後不再靠近

你回報（`20261111-214231-303-bigmap-g2`）：

- 第一隻 Bot 後面還有 Bot 時，讓位仍會卡住。
- 4 隻都在狹窄處時，你碰到第一隻，應該 4 隻同時往後退，不要等待。
- 讓位後不應該再試圖接近你，這看起來就是互相推擠、穿越、撞到你的來源。

**log 證實了兩件事：**

1. **讓位後會走回來。**
   - 90 次完成的讓位中，有 22 次在你站著不動時，隊友 4 秒內自己走回你身邊 0.4～3.2m。
   - 原因是 PIT 的跟隨隊形把每隻隊友的位置設在你身邊 1～2m（`nativeFormationOwnsTarget`）。讓位一結束，PIT 就把它拉回去，再撞到你或其他隊友，再讓位，一直循環。
2. **一隻一隻分配位置，在窄處行不通。**
   - RC166b～e 的規劃器從離你最遠的開始，一隻一隻挑位置。前面的拿走最近的位置，後面的就沒位置，只能等。
   - 還在讓位的隊友也被當成障礙，其他隊友要等它走完。
   - 這局的拒絕原因中，`pathThroughActive` 24 次、`pathThroughStuck` 18 次。
   - 用 4 隻排成一列的情況離線重現：舊規劃器只有後面兩隻拿到位置，前面兩隻卡住。

**修正：**

1. **整體同時規劃。**
   - 所有需要或可以移動的隊友，連同「留在原地」一起列出所有選項，找出代價最低、而且沒有人相撞的組合。
   - 每隻最後的位置相距至少 0.9m。
   - 移動中的路線離留在原地的隊友至少 0.55m。
   - 兩隻同時移動的隊友，會模擬它們同一時間出發、用同樣速度走各自的路線，全程保持 0.5m 以上。所以同方向往後退的一排隊友可以同時走；迎面互換位置、走進別人已經站好的位置則不行。
   - 找不到位置的隊友每隻 +100 代價，所以只要有解，一定讓每隻都有位置。
   - 搜尋上限 2 萬步。最壞情況（6 隻、每隻 9 個選項）離線測試只用了 816 步、1.3ms。
   - 4 隻排成一列的離線重現：4 隻同時後退到 -1.0、-2.0、-3.4、-4.9m。
2. **還在讓位中的隊友一起重新規劃。**
   - 新衝突附近還在讓位的隊友會加入這次規劃：可以繼續原本的讓位（代價 0）、改去新位置，或停下。
   - 不再讓別的隊友等它走完。
3. **讓位後停留。**
   - 讓位結束後，隊友進入停留狀態。只要你還在附近，PIT 要它走去「比現在更靠近你，而且在你 3m 內」的位置都會被拒絕。
   - 以下任一情況就恢復一般跟隨：
     - 你從停留開始時的位置移動超過 2m；
     - 隊友離你超過 7m；
     - 隊友有其他事要做（Traversal、指令、戰鬥等）；
     - 停留超過 60 秒。
   - 停留中你再走向它，它仍然會讓位。
   - BT 自己的跟隨路徑目前只記錄、不攔截（報告中的 `BT follow paths toward the player while resting`），用來確認是否也需要攔截。

**新增記錄：**

- `yield.rest`：停留時間、拒絕了幾次靠近、結束原因。
- `yield.group`：新增 `activeKept`、`activeRegrouped`、`activeStopped` 三個欄位。

**離線測試新增 7 項（RC166 共 74 項）：**

- 停留時拒絕靠近你的目的地，比較遠的目的地可以；
- 停留的結束條件；
- 4 隻排成一列（其中兩隻正在讓位）在同一次規劃中同時後退，彼此相距 0.9m 以上；
- 迎面互換位置被拒絕；
- 最壞情況在搜尋上限內完成。

既有的 RC166b～e 規劃測試全部照舊通過。

**實機驗收重點：**

1. 4 隻在櫃檯或走廊排成一列時碰第一隻：應該整排同時往後退，不會有一隻停著等。
2. 讓位後你站著不動：隊友應該停在讓開的位置，不會再走回來貼著你。你走開 2m 以上，它們才會恢復跟隨。
3. 報告中新增「Rest after yield」一行（停留次數、拒絕靠近次數）和「Yields re-planned with the group」一行。

## RC166e：讓位時穿過隊友和你

你回報（`20261111-210155-050-bigmap-g2`）：改善了一點，但還是會卡住，Bot 也會穿過其他 Bot 和你。

**和 RC166c 相比：**

| 項目 | RC166c | RC166d |
|---|---:|---:|
| 8 秒以上卡住 | 2 | 0 |
| 找不到位置 | 150 | 51 |
| 和你接觸最長 | 5.1 秒 | 0.8 秒 |
| 隊友互相接觸最長 | 14 秒 | 0.9 秒 |
| 讓位因離地中斷 | 35 | 0 |

剩下的接觸都很短，但都是「穿過去」。看 297～300 秒的走廊（你往北走，Chris、Leon 在你前方排成一列）：

1. **路線穿過別人最後要站的位置。**
   - 前面的 Leon 分到往前 0.9m 的位置，後面的 Chris 分到往前走 8.65m 的路線。
   - 這條路線正好經過 Leon 的新位置，Chris 就直接穿過 Leon。
   - 規劃器原本只檢查路線會不會經過隊友「現在」站的地方，沒檢查「之後」要站的地方。
2. **讓位被打斷的隊友停在別人的路線上。**
   - Leon 的讓位因為你靠近而中斷重排。
   - Chris 的路線佔滿整條走廊，Leon 找不到新位置（`spotOnActivePath`），就停在 Chris 的路線上被穿過。
3. **從你身邊擠過去。**
   - 原本的規則是：起點離你不到 0.9m 時，路線只要「不比起點更靠近你」就算合格。
   - 在窄走廊裡，Leon 因此往回貼著你的肩膀擠到你身後，最近只有 0.16m。

**修正：**

1. **路線不能穿過其他隊友最後要站的位置。**
   - 如果唯一的路線被擋住，會請那隻隊友再往前一點（它的新位置不能在這條路線上），再重新分配。
   - 如果那隻隊友沒有更遠的位置可去，就撤回這個請求，讓它保留原位置，不會兩隻都沒位置。
2. **往前走的選項一直保留。**
   - 你在移動時，每隻隊友都會多兩個「沿通道往前走」的候選位置（代價較高，平常不會優先選）。
   - 這樣規劃器才有辦法請前面的隊友多走一段，讓出空間給後面的隊友。
3. **不能從你身邊擠過去。**
   - 隊友在你 2.5m 內時，讓位路線上每一點都必須留在它自己這一側，至少離你 0.25m。
   - 不能走到和你並排，也不能繞到你身後。
4. **讓位途中正前方有人就停下。**
   - 正前方 0.8m 內有隊友（你的話是 0.95m），而且對方沒有往同方向離開，就停下等待。
   - 等超過 0.6 秒還沒讓開，就結束這次讓位（`bodyAhead`）、重新規劃，不會硬穿過去。

**離線測試新增 9 項（RC166 共 67 項）：**

- 用這局走廊的情況重現：前面的隊友被請往前，後面的不會穿過它。
- 前面的隊友沒地方可去時，後面的不會穿過它的位置。
- 路線不能擠到你的另一側；在自己這一側往旁邊移動可以；2.5m 外不受限制。
- 正前方站著的隊友會擋住；往同方向離開的不會；旁邊和後方的不會；你的距離比隊友稍大。

**其他：**

- 這局 `movementWriterRejected` 有 953 次，全部發生在你手動集合傳送（`manualRegroup`）的 2 秒內，是正常的保護。
- 進場那一刻 4 隻隊友疊在你身上，是生成位置造成的，0.5 秒內就會分開。

**實機驗收重點：**

- 帶 3～4 隻在走廊和櫃檯來回走。
- 報告中「Follower-follower body contacts」和「Body contacts with the player」的最近距離應該大於 0.4m（RC166d 有 0.16m 和 0m）。
- 新增「Yields that paused for a body in front」一行，記錄讓位時停下等待的次數。

## RC166d：3～4 隻隊友時的卡住與推擠

你回報（`20261111-201719-380-bigmap-g2`）：1～2 隻沒問題，3～4 隻時常卡住不動、互相推擠穿越，有時會撞上或穿越你。

**和 RC166c 相比已改善的部分：** 「找不到位置」從 379 次降到 150 次；團體規劃每次移動人數的中位數從 0 變成 1；有 43 次隊友被請去讓路；往前走（`leadAhead`）用了 20 次。

**剩下的三個原因：**

1. **正在走路的隊友被當成搬不動的障礙。**
   - RC166c 只會請「站著不動」的隊友讓路。
   - 3～4 隻時，後面幾乎總有一隻正在跟上來（PIT 跟隨）。只要候選位置或路線碰到它，就整個不用。
   - 這局規劃器的拒絕原因中，`pathThroughFixed` 80 次、`spotNearFixed` 25 次。
2. **「離地」判定閃爍。**
   - 遊戲的 `IsGrounded` 在 Bot 走過小台階或被碰到時會短暫變成 false。
   - 這局 198 次讓位中有 35 次因此中斷（`busy:airborne`），其中 15 次是在第一幀，還沒開始走就中斷了。
   - 同時，短暫離地的隊友也會被規劃器當成搬不動的障礙。
3. **新的讓位會走進其他隊友還在走的讓位路線。**
   - 規劃器只看「還在讓位的隊友」的目的地，看不到它正在走的路線和它現在站的位置。
   - 這局有 7 次接觸是兩隻都在讓位時撞在一起。
   - 262～277 秒的櫃檯：讓位不斷中斷、重排，Ghost 和 Chris 重疊了 14 秒，Leon 被你頂了 5 秒。

**修正：**

1. 在衝突範圍 3m 內、正在一般跟隨中走路的隊友，也可以被請去讓路，開始讓位時會先停下它原本的路線。
2. 離地要持續 **0.6 秒** 才算，短暫離地不再中斷讓位，也不會讓隊友變成障礙。
3. 規劃新的讓位時，會考慮還在讓位的隊友：
   - 新的位置不能落在它剩下的路線上（`spotOnActivePath`）；
   - 新的路線不能穿過它現在站的位置（`pathThroughActive`）；
   - 和它的路線靠得太近的選項會被扣分。

**離線測試新增 2 項（RC166 共 58 項）：** 新的讓位不會停在隊友還在走的路線上；新的路線不會穿過還在讓位的隊友。

**8 秒以上的卡住：** 這局 2 次（Chris 172 秒、Knight 188 秒，各約 8～9 秒），都是 Traversal 和跟隨本身的問題，和讓位無關，由 RC164 看門狗處理。

**實機驗收重點：** 帶 3～4 隻隊友在櫃檯這類窄處來回走。報告的「Ended」中 `busy:airborne` 應該接近 0；「Follower-follower body contacts」中 `yielding+yielding` 應該下降；規劃器原因中 `pathThroughFixed` 應該大幅下降。

## RC166c：修正團體讓位在狹窄通道沒有作用

你回報（`20261111-134426-806-bigmap-g2`）：感覺不到團體讓位；櫃檯狹窄處隊友仍互相推擠、穿越；你撞到隊友，隊友卻不動。

**log 證實了：**

- 團體規劃有執行（64 次），但每次實際移動的隊友中位數是 **0**。「找不到位置」379 次，全部是團體規劃拒絕的（`groupNoSpot`）。
- **161～173 秒：** 你站在櫃檯，Chris 在你前方 0.75m，Ghost 在 Chris 後方 0.74m，排成單行。
  - Chris 每 0.3 秒評估一次，連續 11 秒都「找不到位置」，一直被你頂著。
  - Chris 其實有可用的候選位置，但都在通道後方，也就是 Ghost 站的地方。
- **250～259 秒：** Leon 和 Chris 重疊（相距 0.39m），兩隻都閒置，持續 10 秒沒有分開。原因相同：Chris 能退的位置上站著 Knight。
- **根本原因：** RC166b 的規劃器遇到「讓位點上站著一隻閒置隊友」時，直接放棄這個位置。
  - 正確的做法是請那隻隊友一起移開。原本只有「路徑經過閒置隊友」才會這樣處理，「位置上站著閒置隊友」沒有。
  - 單行通道裡，每隻隊友身後的位置都站著下一隻，所以整排都不動。
- 另外兩個原因：
  - 候選位置只取最近的 4 個，全部擠在下一隻隊友身上，2.5m、3.5m 的位置根本沒被考慮。
  - 你沿著通道走向隊友時，側邊不在 NavMesh 上，通道前方又都在你的行進範圍內，所以沒有任何合法位置。

**修正：**

1. **位置上的閒置隊友會被一起移開。**
   - 只要那隻隊友自己有地方可去，就會被加入這次移動，從離你最遠的開始依序讓開。
   - 單行通道會由尾端先往後退，前面的再跟上。
   - 那隻隊友如果自己沒有地方可去，就不會被要求移開，報告會記錄原因（`spotNearFixed`）。
2. **最終位置保證一致。**
   - 規劃時如果某隻隊友最後沒拿到位置，它會留在原地。
   - 這時整個分配會重算，確保沒有任何人的位置或路徑壓在它身上。
   - 最後一輪不再加入新的隊友。
3. **候選位置分散。** 每隻隊友最多 6 個候選位置，每圈最多 2 個，所以 2.5m、3.5m 的位置也會被考慮。路徑計算上限從 8 提高到 12，這局的讓位耗時平均每幀 0.005ms，增加的負擔可以忽略。
4. **單行通道往前走。**
   - 一般位置全部不可用、而且對象是你時，隊友會沿著通道往遠離你的方向走，走到你的行進範圍外 0.8m 處，最遠路徑 9m。
   - 這條路徑不能回頭靠近你。
   - 記錄中的 `side` 會顯示 `leadAhead`。
5. **移動中的隊友碰到另一隻隊友也會讓。** 原本移動中的隊友只會讓你，這局有 4 次兩隻都在移動的推擠。現在只有真的碰到時才讓，一般跟隨不受影響。
6. **記錄改進：**
   - RC166b 的 `yield.noSpot` 記錄的是最後一隻被搜尋的隊友的拒絕原因，不一定是它自己的；現在改成每隻隊友自己的原因。
   - 另外新增候選位置數量（`options`）和規劃器拒絕的原因（`planner`）。

**離線測試新增 11 項（RC166 共 56 項）：**

- 用這局櫃檯的實際距離重現單行通道：後面的隊友被加入、先往後退，兩隻都拿到位置，彼此相距 0.9m 以上。
- 重疊的兩隻隊友：後方隊友先退一步，另一隻不動。
- 沒有地方可去的隊友不會被要求移開，報告會記錄原因。
- 6 隻排成一列時，最後的位置不會有任何兩個相距小於 0.9m。
- 往前走的路徑規則：直接往通道前方走可以；回頭經過你不行；停在你的行進範圍內不行。

**實機驗收重點：**

1. 在櫃檯這類單行通道走向隊友，隊友應該整排往後退或往前走，不再被你頂著不動。
2. 隊友之間不應該長時間重疊。
3. 跑完把 JSONL 和 `LogOutput.log` 給我。報告的「Group plans」中位數應該大於 0，「找不到位置」應該大幅下降。

## RC166 實機結果（`20261111-121802-016-bigmap-g2`）

**私有 link（觀察模式）：**

- 匯入 202 條 edge，發布 97 條：VaultClimb 47、Drop 19、Jump 12、Walk 19。另有 7 條自我檢查失敗而撤銷。
- **外洩 0 次，撤銷 0 次。**
- 閘門移除了 34,825 次查詢裡的 BT area；BT 自己的範圍查詢 1,218 次。
- **影子查詢（隊友→你，557 次）：**
  - 一般 NavMesh 走不到你 34 次，其中有 29 次加上 link 就走得到（85%）。
  - 加上 link 路徑變短 84 次，總共省下 4,958m。
  - 加上 link 反而變差：0 次。
- **NavMeshAgent 共 7 個：** Bot1～4、殭屍 `PlayerZombie_Superior` 兩個、玩家模型上一個。全部已移除 BT area。
- **耗時：** Core v2 每幀平均 0.004ms。

**不能發布的主要原因：** 原生成功次數不足（67 條）。之後隊友成功越多次，可發布的就越多。

## RC166b：團體讓位

你回報的問題：讓位時還是會撞到，大多是隊友互相推擠、互相卡住。

**log 證實了：**

- 172 次讓位中，有 124 次是在另一隻隊友讓位的 0.6 秒內同時開始的。
- 原本每隻隊友各自決定讓位點和路徑，結果是：路徑互相交叉、讓位點選在別的隊友站的地方、一隻擋住另一隻，然後互相推擠。
- 也有隊友明明碰到你卻沒有讓：附近的位置都被其他隊友佔了，這局「找不到位置」共 70 次。

**改成團體規劃（`GroupYieldPlanner`）。** 每次評估時一起考慮所有隊友：

1. **找出這次必須移動的隊友：** 碰到或快碰到你、在你要走的範圍內，或和其他隊友重疊的。
2. **把擋路的隊友也算進來：** 這些隊友 3m 內閒置的隊友也列入考慮。
3. **產生候選位置：** 每隻最多 4 個沿 NavMesh 的候選位置，都不穿過你、不在你要走的範圍內。
4. **一起分配：**
   - 每隻隊友最後的位置，和其他所有隊友最後的位置至少相距 0.9m。
   - 路徑經過一隻**可以移動**的閒置隊友時，那隻隊友會被加入這次的移動，先讓開，而不是被推。
   - 路徑經過一隻**不能移動**的隊友（正在 Traversal、排隊等），或一隻找不到位置的隊友時，這個選項直接不用，不會硬推過去。
   - 互相交叉的路徑會被扣分，盡量選不交叉的。
   - 從離你最遠的開始分配，所以單行隊伍會由尾端先讓出空間，前面的再跟上。
5. **同時出發：** 分配到位置的隊友同一時間開始移動。

**新增記錄：**

- `yield.group`：每次團體規劃的人數、為了讓路被加入的隊友數、找不到位置的隊友數。
- `yield.contactFollowers`：隊友之間的身體接觸，包括持續時間、最近距離、雙方狀態。

分析報告會統計這兩項，用來確認推擠是否消失。

**離線測試新增 8 項：**

- 兩隻搶同一個位置時，會分到相距 0.9m 以上的不同位置；
- 單行通道中，擋路的閒置隊友會被加入並先往後移，前面的再補上；
- 不能移動的隊友不會被推，會改走側邊；
- 會避開交叉路徑；
- 找不到位置的隊友不會被輾過去；
- 沒有衝突時誰都不動。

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
- 新增 `QA/RC166/Tests`，共 45 項（RC166b 新增團體規劃 8 項）：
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

公開版本 **1.0.1**；組件／檔案版本 `1.0.1.0`；啟動標記 `V2-RC168-SPT416`；詳細版本 `1.0.1+RC168.SPT416`。
