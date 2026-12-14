# Bot Traversal Core v2：RC 路線圖

> 對應 `CoreV2-Architecture_zh-TW.md` 與 `CoreV2-Interfaces.md`。基準：RC163。
> 每個 RC 的共同規則：
> - 完整 `QA/Run-CorridorQA.ps1` 全部通過；結構檢查因設計改變而失敗時明確遷移，不刪除。
> - 新的決策邏輯寫成純函式，並新增 `QA/RC16x/Tests` 離線測試。
> - 只做本機 commit，不 push；DLL 由使用者自己複製。
> - 使用者跑一局並提供 `LogOutput.log` 與 JSONL；用 `QA/Analyze-RaidLog.py` 的報告驗收。
> - 完成時告知下一個 RC 的內容、模型與 effort。
> - **品質關卡（RC169f 起，見 `CoreV2-QualityReview-RC169f_zh-TW.md` 第 5 節）：**
>   - G1 逐條驗收：每條 link 嘗試 ≥ 3 次時成功率 ≥ 90%（不用整類平均）。
>   - G2 不比隊友差：分析報告的對照表沒有 **WORSE**。
>   - G3 同一條 link 連續兩局未達 G1：修正前先對照舊核心的執行紀錄與遊戲原始碼。
>   - G4 新執行器動工前先完成舊核心的契約對照表。
>   - G5 報告涵蓋率；G6 執行器第一版就有失敗紀錄。
>   - G7 G1、G2 沒通過時，下一個 RC 是修正版，不是新功能。

---

## 0. 總覽

| RC | 主題 | 誰會感受到改變 | 模型／effort |
|---|---|---|---|
| RC164 | 8 秒保證、NavMesh Link 探針、效能量測 | PIT 隊友：不再卡死或一直往反方向跑 | Opus 5.5／high |
| RC165 | 碰撞讓位 | PIT 隊友：被擋住時會讓開 | Opus 5.5／high |
| RC166 | Core v2 骨架（觀察模式） | 沒有行為改變，只有記錄 | Opus 5.5／high |
| RC167 | F12 測試工具：產生測試 Bot、指定目標 | 新工具 | Sonnet 5.5／high |
| RC168 | Agent、移動寫入、Walk 執行器 | 測試 Bot 會走 WalkThrough 捷徑 | Opus 5.5／high |
| RC169 | Drop 執行器、失敗仲裁、入口許可與等待位置 | 測試 Bot：DropDown、多隻排隊 | Opus 5.5／high |
| RC170 | Vault／Climb 執行器 | 測試 Bot：翻越與攀爬 | Opus 5.5／high |
| RC171 | Jump 執行器、連續動作 | 測試 Bot：跳躍與動作鏈 | Opus 5.5／high |
| RC171h | 蹲姿步態與 Crouch link（2026-11-16 新增；已實作，待實機驗收） | 測試 Bot：蹲著通過站著過不去的通道 | Opus 5.5／high |
| RC172a | 足跡來源：跟著玩家示範走（測試 Bot 的「跟隨玩家」模式；2026-11-16 設計複審後新增；2026-11-17 已實作；RC172a 實機箱子鏈 0／4、箱型車反向前幾次失敗，RC172a2 修正（Climb 原地起爬、跟隨目標的替代點、鏈的第一步）；RC172a2 實機大致成功，RC172a3 修正（白做的示範不跟、路線經過的通道算數、足跡步驟失敗不冷卻整類、準備後停住），待實機驗收） | 測試 Bot：新示範、端點不在 NavMesh 上的通道、連續動作 | Opus 5.5／high |
| RC172b | PIT 隊友切換到 Core v2（實驗開關，可只切一半；2026-11-17 已實作：F12 `11 PIT 隊友核心` None／EveryOther／All，預設 None；實機 All 一局卡住 19、傳送 15，RC172b2 修正） | PIT 隊友：由 Core v2 執行動作 | Opus 5.5／high |
| RC172b2 | RC172b 實機修正與戰鬥中跟隨（2026-11-17 已實作：leak 只影響那一隻隊友、link 關閉時足跡照樣執行、交還時給新路線、停在準備點前由 Agent 走過去、戰鬥不再暫停而且戰鬥路線看得到 link、到不了玩家就追趕、歸屬記錄與 F12 局內切換；待實機驗收） | Core v2 隊友的傳送次數接近舊核心、整局關閉 link 0 次、戰鬥中跟過障礙 | Opus 5.5／high |
| RC172b3 | RC172b2 實機修正：連續性（2026-11-17 已實作：Core v2 隊友沒有冷卻、leak 只記錄並放回最近的 NavMesh 繼續跟、箱型車鏈不再往回走、卡一下原地繼續、蹲姿原地重蹲、近的準備點立刻走過去、Climb 從助跑點起跑、排隊近的先過與原地等候；待實機驗收） | 跨越途中往回 0、冷卻 0、隊友不被傳送到遠處 | Opus 5.5／high |
| RC172c | Core v2 學習存檔與發佈門檻（2026-11-17 已實作：Core v2 走成功的新示範存進 `Data/CoreV2/{map}.candidates.json`，下一局用同一個匯入器合併，發佈門檻 = 舊核心實證 + Core v2 成功次數，下限不變；待實機驗收） | 全部隊友歸 Core v2 時新示範仍會保留 | Opus 5.5／high |
| RC172c2 | RC172c 實機修正：朝向（2026-11-17 已實作：Vault／Climb 動作與落地、Jump 在空中時保持行進方向的視線，落地後身體轉回，settle 點附近保持行進方向；短距離走回準備點時面向 link 倒退、最後 0.8 m 面向 link；沒有 ExperienceKey 的示範用地點 key 存檔；待實機驗收） | 爬箱子不再轉一圈、車頂不再轉身走開再轉回 | Opus 5.5／high |
| RC172c3 | RC172c2 實機修正（2026-11-18 已實作：回 NavMesh 的路線拿掉身體已越過的足跡點；EFT 說沒著地但已在 settle 點旁站穩也算落地；Vault 前一隻過 1.5 m 下一隻就翻；待實機驗收） | 第二個箱子不再回頭、車頂 Sprint 前不再急停、Vault 不再久等 | Opus 5.5／high |
| RC172c4 | RC172c3 實機修正（2026-11-18 已實作：Approach 與走去等候點時，最後 3 m、方向偏離或倒退時關掉 Sprint；離準備點 2.5 m 內等候時面向 link；PIT 隊友也寫 trail summary；待實機驗收） | 不再衝過起跑點被傳送、Climb 起跑不再被 EFT 拒絕、等候後直接起跑 | Opus 5.5／high |
| RC172c5 | RC172c4 實機修正（2026-11-18 已實作：同一個位置的 link（準備點 1.2 m、落點 1.5 m 內）共用一條隊伍；第一個等候的不站在自己 link 的通道裡；Core v2 自己的傳送不算 physical leak；待實機驗收） | 車頂不再兩隻同時放行而被傳送、等候的不擋住正在助跑的、傳送不再觸發 rescue | Opus 5.5／high |
| RC172c6 | RC172c5 實機修正，RC172 系列最後一次調整（2026-11-18 已實作：拿到放行但還在走向準備點的 Bot，把放行讓給離準備點近 0.5 m 以上的排隊 Bot；開始執行後不再讓；因讓位得到的不會被搶回；待實機驗收，之後直接進 RC173） | 車頂離入口近的先走，不再被前面等候的 Bot 擋住而傳送 | Opus 5.5／high |
| RC173 | SAIN、ORBIT 轉接器；所有非 PIT 的 Bot（2026-11-18 已實作：F12 範圍 `AllNonPit`，最近 16 隻、150 m 內的一般 Bot 在自己的 GoToPoint 看得到 link；SAIN／ORBIT 暫停掛勾以形狀尋找、不寫死版本，裝了但找不到就不開放；一般 Bot 不傳送，受困時隔離該 link；leak 只冷卻該 Bot；戰鬥中預設不用（F12 07b）；一般 Bot 不用蹲姿 link；等候的 Bot 讓開別人的助跑線並關衝刺；待實機驗收） | 一般 Bot 都會用捷徑 | Opus 5.5／high |
| RC173b | ORBIT 自己的路線看得到 link（2026-11-18 已實作：排程掛勾與路線狀態以形狀尋找，ORBIT 排的路徑工作在 CalculatePath 時給該一般 Bot 的 link 範圍，Agent 讀 ORBIT 路線接手、交還時推進 ORBIT 轉角；一般 Bot 開放蹲姿 link；`v2.general.summary`、每局重寫 `v2.adapter.hooks`、`AllNonPit` 下必寫 Agent 摘要；待實機驗收） | ORBIT 帶的一般 Bot 也會用捷徑、蹲姿通過 | Opus 5.5／high |
| RC173c | 一般 Bot 翻越的轉向守衛與候選原因（2026-11-18 已實作：Customs 實測一般 Bot 第一次在 ORBIT 路線上翻過 #117，但 ORBIT 的 LookSystem 每幀轉頭，兩次助跑卡在朝向；BotSteering 轉向守衛只保護 BT 握著的一般 Bot；`v2.general.summary` 記錄不合格原因；分析器把 PIT medical／command hold 算進豁免；待實機驗收） | 一般 Bot 翻越一次就過 | Opus 5.5／high |
| RC173d | 雙木板斜坡與跟隨急停（2026-11-18 已實作：Customs 實測雙木板 WT #198／#199 高低差 3.5 m，超過 Walk 跨度上限 3 m，從未發布，隊友兩個方向都繞遠路；走得上去的斜坡放寬到 6 m、坡度 ≤ 0.75；EFT 巡邏狀態切換的急停在隊友追跑時拒絕；減速時記錄身體狀態；待實機驗收） | 隊友走雙木板，跟跑不急停 | Opus 5.5／high |
| RC173e | 一般 Bot 整張地圖與橋邊 DropDown（2026-11-19 已實作：一般 Bot 原本只在 150 m 內、最近 16 隻，Customs 15–23 隻 AI 中 11–19 隻因太遠不合格，改成 F12 07c／07d，預設整張地圖、40 隻；隊友跳下橋邊窄平台時直接落到整串終點，被判落地無效而傳送回去、之後又回頭找 WT 入口；現在落在串接終點或下方 NavMesh 算成功，已站在串接後段終點時跳過中間步驟；待實機驗收；RC173e 本身因 F12 設定名稱含 `=` 無法啟動，RC173e1 修正並加上設定名稱檢查） | 一般 Bot 整張地圖都能用 link，隊友跳下橋邊不再傳回 | Opus 5.5／high |
| RC173f | 滾動起步、held 紀錄放行、看門狗一般路線方向（2026-11-19 已實作：斜坡 WT 接 Vault #126 每隻 Bot 都在跑步中被送回 1.2 m 起跑而轉一圈，Vault／Climb／Jump 共用 `RollingStartPolicy`，沿線跑來就直接助跑；橋邊 DropDown #94 的舊紀錄被停用而被當成 `learningAuditHeld`，隊友繞 57 m，現在只有一般路線走得到時才擋，串接步驟也一樣判斷；看門狗把走一般路線繞路當成 `wrongDirection` 傳送，現在完整的一般路線也算方向；待實機驗收） | 翻越不再回頭轉圈，隊友第一次就跟著跳下橋邊，不再被誤傳送 | Opus 5.5／high |
| RC173g | 串接步驟高度判斷、Walk 在助跑 link 前提前交接、起跑前回頭面向 link（2026-11-19 已實作：raid 20261119-155349 箱子鏈隊友站在 Climb #4 終點下方 0.72 m 被當成已爬上去，DropDown #300 從地面發出而被傳送 2 次，現在高度只容許低 0.4 m／高 0.5 m；斜坡 WT #197／#200 走到 Jump #89、Vault #126 起點之後才結束，回頭走 1.2–4 m 並轉 180 度，現在 Walk 在起點前 1.0／1.2 m 交接，足跡和一般路線共用 `RollingStartPolicy`；短距離回頭面向 link 倒退；原本排在這裡的項目移到 RC173h；待實機驗收） | 箱子鏈不再被傳送，斜坡跑上來直接跳／翻 | Opus 5.5／high |
| RC173h | F4 傳送守衛、隊友走同一條路、Jump 在助跑起點交接、Drop 空中進展、隊友不被 Bot 剔除（2026-11-19 已實作：raid 20261119-172209 F4 後 BotMover 留著舊 link 把身體拉回 157–227 m，現在掛 EFT 自己的 `Player.Teleport`（不寫死 PIT／SAIN／ORBIT 版本）加一 tick 跳動偵測，3 s 內重定 link、拉回就放回、檢查集合落點、足跡游標移到玩家；兩隻隊友一隻過一隻繞路 4 次，現在隊友過了就平路要短於足跡 + 1 m 才繞；Jump #89 交接在 1.2 m 只好回頭 2.9 m，現在在 4.5 m 交接直接助跑、斜坡容許高度、交接後直接串接；貨車門口 DropDown 卡 5.3 s，現在空中要更低才算進展，並可用同一條路的已發布 link；ABC 剔除隊友造成減速抖動，現在隊友豁免；原本排在這裡的項目移到 RC173i；待實機驗收） | F4 按一次就到、兩隻隊友一起過、跳躍不回頭 | Opus 5.5／high |
| RC173i | Climb 後立刻接下一步、鏈的下一步也排隊、同一個 link 的起跑線不站人、繞路規則收緊、跑步面向與移動品質紀錄（2026-11-19 已實作：raid 20261119-200217 Climb 接 Drop 在箱頂等 EFT 著地旗標 0.53–0.64 s，現在停在終點旁邊、垂直速度 0.4 m/s 內就算站穩；鏈的下一步 21 次沒問隊伍直接進去，Vault #126 兩隻撞在一起、DropDown #72 兩隻落在同一點彈開，現在鏈的下一步也要拿入場與過 link 許可；#1000042 Ghost 站在 Chris 要跑的同一個 link 起點前 1.05 m，RC173 排除了同一個 link，現在同一個 link 也算、Jump 的起跑線 4.5 m、等候位置會避開；Chris ep12 平路 21.8 m／足跡 15.6 m 仍繞路，現在 1.2 倍 + 2 m（擱置紀錄維持 1.3 倍 + 5 m）；「Sprint 動畫但速度慢、前後瞬移」這局資料不足，新增每幀量測的 `v2.motion.quality` 與跑步面向（不寫死 SAIN／ORBIT／PIT 版本）；原本排在這裡的項目移到 RC173j；待實機驗收） | 爬上去立刻跳、不再撞在一起、不再被擋住 | Opus 5.5／high |
| RC173j | 實測垂直速度、Climb 後立刻接下一步、不再回頭轉一圈（含崎嶇 WalkThrough）、DropDown 不再繞圈逾時（2026-11-19 已實作：raid 20261119-214635 EFT 給 Bot 的 Velocity.y 站著也讀到 +4～+7 m/s，Landing／Exit／移動品質改用身體高度變化自己算，坡面另加水平速度 × 0.7；Vault／Climb 落地要穩 0.3 s，Chris 在 #1000050 箱頂停 0.47～0.75 s，現在終點旁落地立刻完成、著地只要 0.1 s；Jump #1000008 接近停在起點、往回走去助跑，現在接近直接到助跑點；Climb #1000011 staging 後 0.96 m 沒有 run-in 點，現在門檻 1.05 m；DropDown #72 落地後被拉回終點繞圈、碎石上判斷不穩，兩隻 executeTimeout，現在落地後沿 link 走；#239 已經在坡面上還要回 staging，現在算抵達；崎嶇 WalkThrough #1000056 Ghost 轉 763°、#1000058／#1000062 Chris 354°，組合路線一來一回的短髮夾彎在捷徑走得通時拿掉、繞到轉角外面在下一段上就算過閘門；移動品質不再把傳送算成跳動、雜訊算成彈跳，新增繞圈判定與每次通過的 turned；跑步沒有變慢（Sprint 中位 5.10 m/s）；ORBIT 3.2.1 不用改；原本排在這裡的項目移到 RC173k；待實機驗收） | 爬上去立刻跳、不再轉圈 | Opus 5.5／high |
| RC173k | 已經站在下一步起點時不再回頭補走、動畫幀不算轉角、公開 `TraversalApi` v1（2026-11-19 已實作：raid 20261119-230430 63 次通過全成功、Drop executeTimeout 0、Climb 鏈等待 0；Ghost 站在車廂上離 Vault #126 起點 0.5 m，卻被要求先補走 0.64 m 的 PhysicalCorridor #1000027，往下繞一圈 683°，現在 Walk 類步驟在身體已經站在同一條路下一步起點旁（0.6 m／0.35 m、NavMesh 直線通）時算走完；Climb #1000060 的 546°／574° 是 ClimbUp 動畫，EFT 動作狀態的幀不再算轉角；分析器拿掉 Walk 跟隨間距與 lane 後重新跟上的兩個誤報；RC173 的公開 API：查詢、每次通過一次的事件、`Suppress` 接到 agent、PIT hold 和一般 Bot，文件 `docs/Api-ForModAuthors.md`；原本排在這裡的其他項目移到 RC173l；待實機驗收） | 不回頭補走、其他模組能查詢與暫停 | Opus 5.5／high |
| RC173l | Drop 落地與移動模組登記 `RegisterSimpleMover`／`RegisterMover`（2026-11-20 已實作：raid 20261120-104816 52 次通過 51 成功；DropDown #1000017 跑著跳下、落地後衝到軸上 6.06 m 從下一層掉下 2.93 m、被傳送，現在 Drop 期間放開 Sprint、落地超過落點 0.5 m 就站住、落在更低處且往前的路走得通就地完成；玩家撤離（上移 500 m）後隊友停下不追；分析器的卡住 KPI 豁免 Core v2 agent 處理中的時段；TraversalApi v2：簡易／完整登記、`OpenPathScope`、Suspend／Resume 每次通過各一次、例外即停用；其餘項目移到 RC173m；待實機驗收） | 跳下不再被傳送、其他移動模組能登記 | Opus 5.5／high |
| RC173m | 通道內起步、重試排隊、排隊硬上限（2026-11-20 已實作：raid 20261120-121921 129 次結果 127 通過，2 次傳送；WalkThrough #222 已經走進通道 1.4～2.6 m 的隊友被帶回起點，現在身體在 Walk 通道內（沿通道 0.3 m 起、終點前 0.5 m、離 lane 0.6 m、高差 0.8 m、中間沒有牆）就地起步；Restage／RetrySame／RetryTransient 已經排進隊伍就以 `requeued` 結束，每次通過最多 2 次；別的 Bot 正在通過的時間不算進排隊硬上限（最多扣 20 s）；原 RC173m 的其餘項目移到 RC173n；待實機驗收） | 已經在通道裡、正常排隊的隊友不再被傳送 | Opus 5.5／high |
| RC173n | Jump 助跑空間、通道入口等候、助跑失敗改用其他 link（2026-11-20 已實作：raid 20261120-133137 Jump 16 次 11 次通過，整局 5 次傳送，集中在 #89／#88，兩者的助跑區都是前一段通道的出口；規則 1 助跑區＝起跳點後 7 m 到落地點；規則 2 不是下一個的隊友不在助跑區等，找不到等候點就往後退或往旁邊讓（`WaitSpotPlanner.TryRetreat`）；規則 3 出口在別人助跑區的 link 在自己入口等、一次過一個；規則 4 助跑失敗先換 3 m 內不需要助跑的 Vault／Climb／Walk／Drop，排隊 2 s 且那條隊伍空著就直接換，足跡同步換；原 RC173n 的其餘項目移到 RC173o；待實機驗收） | 隊友不再擠在 Jump 助跑區、跳不過去會自救 | Opus 5.5／high |
| RC173o | 隊伍通過權、排在後面的進展、Drop 不再送回上面（2026-11-20 已實作：raid 20261120-143844 Jump 5／5 沒有傳送；7 次傳送裡 5 次 queueStalled（Climb #1000041、#1000046、PhysicalCorridor #1000065）、1 次 DropDown #1000031 被送回上面；規則 1 回到隊伍就交出通過權（退回隊伍的 Ghost 握著通過權，第一個的 Chris 等了 23 s）；規則 2 隊伍裡有人在通過或第一個在等助跑時，排在後面也算有進展；規則 3 掉到邊緣以下的 Drop 身體算出口側，就地完成，傳送不會往上送超過 1 m；原 RC173o 的其餘項目移到 RC173p；待實機驗收） | 隊伍不再卡死、跳下去的隊友留在下層 | Opus 5.5／high |
| RC173p | 通道接助跑動作時的步伐（2026-11-20 已實作：raid 20261120-153333 queueStalled 0、傳送 1，RC173o 有效；WalkThrough #197 → Vault #126 的 Leon／Knight 衝刺出通道、衝過入口窗口再回頭（401°／398°）；PhysicalCorridor #1000046 → 衝刺 Jump #88 的 Chris／Ghost 在入口等過，用一般跑步到起跳點而被擋下，回頭找助跑（355°、Ghost 失敗 3 次改走 Climb #31）；規則 1 通道接衝刺 Jump 時用衝刺跑完；規則 2 通道接 Vault／Climb 時在翻越點前 3.5 m 收掉衝刺、速度最多 0.65（`HandoffGaitPolicy`）；原 RC173p 的其餘項目移到 RC173q；待實機驗收） | 通道接 Vault／Jump 不再回頭 | Opus 5.5／high |
| RC173q | 隊伍裡互擋與看門狗（2026-11-20 已實作：raid 20261120-170237 通過 100／100、agent 傳送 0，RC173p 有效（衝刺 Jump 6 次不用修正、Vault／Climb 不用修正）；3 次 queueStalled（Vault #1000006、DropDown #1000033）是隊伍第一個被排在後面的隊友擋住起點、兩個互等；1 次看門狗在隊伍有在動時把排第 4 的 Chris 傳送走（#197）；規則 1 第一個被同隊伍在等的隊友擋住起點時讓它先走（`QueueTurnPolicy`、`PortalAdmission.GiveTurn`）；規則 2 隊伍 4 秒內有在動時看門狗交給 agent；原 RC173q 的其餘項目移到 RC173r；待實機驗收） | 隊伍不再互等、排隊不被傳送 | Opus 5.5／high |
| RC173r | 入口的身體與衝刺（2026-11-20 已實作：raid 20261120-195407 通過 102／102、agent 傳送 0、看門狗傳送 0，RC173q 有效；2 次 queueStalled 在斜坡 WalkThrough #1000030 → DropDown #1000031：Chris 走斜坡撞上在 DropDown 起點等的 Leon、把它推進入口，Leon 把順序讓給後面的 Chris 後又擋住 Chris；Vault #126 的 Knight／Leon 衝刺出 #197，煞車被別的模組每幀打開衝刺抵銷（2422 次）；規則 1 後面的身體不算擋住起點；規則 2 出口有隊友在等時在入口等（`EntryWayPolicy`）；規則 3 衝刺守衛（`SprintGuard`，用名稱和參數形狀找掛勾點）；原 RC173r 的其餘項目移到 RC173s；待實機驗收） | 入口不再互擋、通道接 Vault 不衝過頭 | Opus 5.5／high |
| RC173s | Jump 只往前、同一個通道一條隊（2026-11-20 已實作：raid 20261120-211118 通過 104／104、agent 傳送 0、看門狗傳送 0、queueStalled 0，RC173r 有效；Jump #89 的 Knight 三次走回斜坡 #197 下面重跑（最多 6 m）並穿過等 Vault #126 的隊友，#89／#126 起點相同卻各自一條隊；Jump #88 的 Chris 跑步到達被判不能起跳、回頭兩次；DropDown #1000039 排隊的隊友每次先退回起點；規則 1～4 執行時絕不往後走、跑步達示範速度 70% 可起跳、範圍外立刻改走替代 link、錯過交給失敗階梯（`JumpForwardPolicy`）；規則 5 已在跳線上時原地開始；規則 6 Drop 過了起點時原地開始（`ForwardStartPolicy`）；同起點同方向的 link 共用一條隊、替代 link 的路線不算路線變了；原 RC173s 的其餘項目移到 RC173t；待實機驗收） | Jump／Drop 不回頭、隊伍不互卡 | Opus 5.5／high |
| RC173t | Walk 路線不往回折、交棒不放手（2026-11-20 已實作：raid 20261120-223650 通過 76／76、agent 傳送 0、看門狗傳送 0、queueStalled 0、Jump 回頭 0、pathChanged 0，RC173s 有效；臨時 WalkThrough #1000004 的路線含通道開始前的麵包屑，形成 156° 折返，Ghost 轉 411° 卡住；WalkThrough #200 交棒給 Jump #89 時先 rejoin 0.32 s，被 BotMover 拉回 1.23 m／1.58 m；規則 1 沿通道方向往後退的短折返點直接拿掉（`LanePolicy.DropBacktracks`）；規則 2 路線上的交棒直接接著做助跑 link（`RollingStartPolicy.RouteChains`）；其餘項目移到 RC173u；待實機驗收） | 不轉圈、交棒不被拉回 | Opus 5.5／high |
| RC173u | 收尾（2026-11-20 已實作）：登記的移動模組在 Suspend 後仍寫 `Player.Move` 會被擋下、第 10 次停用（`MoverWritePolicy`、`MoverWriteGuard`，以名稱與形狀找掛勾）；公開 API v3 `IsPostureHeld`；`AgentScheduler` 閒置一般 Bot 依距離 0.1／0.25／0.5 秒、每幀 8 次／0.6 ms 預算、每次更新計時；QuestingBots 1.2.0／LootingBots 1.8.0 呼叫離線比對；分析器把轉圈依原因分開。用 raid 20261120-223650 查清：PIT 附近轉圈是開局疊生與碰撞讓位、`stuckWhileLeaderMoves` 是 PIT 自己的 1.5 秒停頓（BT 沒有寫入）、Climb／#239 轉向與 #199 這局沒有再發生。敵人追擊、SAIN 戰鬥移動／ORBIT 風格化行進只剩實機驗收（Smoothie 比較已依使用者指示取消） | RC173 系列沒有剩下要寫的程式 | Opus 5.5／high |
| RC173v | 實機修正（2026-11-21 已實作，raid 20261121-103534）：看門狗在隊友由自己的 AI（BigBrain 目前的動作不是 PIT Follow）控制時改成軟性等待 20 秒（`OwnLogicPolicy`，以名稱與形狀找 `GetActiveLogic`），這局 4 次戰鬥後傳送不再發生；閒置一般 Bot 離 link 20 m 內一律每 0.1 秒掃描（3 次遠處外洩）；Core v2／TraversalApi 啟動時背景預先編譯（第一次 Vault／開門 74～80 ms 尖峰）；外洩記錄 `context`、轉圈記錄 `logic`／`agent` | 實機確認看門狗、外洩、尖峰都改善 | Opus 5.5／high |
| RC173w | 實機修正（2026-11-21 已實作，raid 20261121-115454：RC173v 的看門狗傳送 0、外洩 3→1）：別的模組的類型改用完整名稱逐一問組件（`TypeLookup`），不再用會列舉全部類型的 `AccessTools.TypeByName`（開局 Core v2 一幀 1365 ms）；預先編譯不再啟動（第一次 Climb 仍 77 ms），改量 EFT 翻越呼叫 `injectMs`；足跡步驟在隊友自己的 AI 控制 1 秒後交還、不算失敗（`OwnAiReleasePolicy`，Ghost 被 SAIN 控制時 approachStalled→傳送）；Core v2 隊友也套用讓路／休息的寫入規則，休息時擋下穿過站著玩家的路線（`CrowdWritePolicy`、`RestPathThroughPlayer`，Knight 繞 8 次）；外洩記錄 `lastScanUsedLink`、轉圈記錄 `crowd` | 實機確認開局卡頓、交還、繞圈都改善 | Opus 5.5／high |
| RC173x | 實機修正（2026-11-21 已實作，raid 20261121-131021：RC173w 的開局 Core v2 一幀 1365→42 ms、轉圈 15→1、傳送 0）：走向起點時沿路線或直線距離任一創新低 0.3 m 都算進度（`ApproachProgressPolicy`，Chris 衝刺煞車走過轉角被當成 approachStalled）；群體讓路時起點跟某個身體重疊的路線只要一路離開它（`GroupYieldPlanner.PathClearOf`，開局四隻疊在一起 3 秒 36 次 groupNoSpot）；量 `hosts`／`scan`／`raidStart` 並拆開每段最慢一幀（478 ms 有約 370 ms 沒量到）；最慢一次更新記下最長的一段（第一次 Vault 76 ms，EFT 呼叫只 0.88 ms）；分析器「較遠的先過」只算排第 1 的 | 實機確認走向起點不再誤判、開局讓得開，並找出開局與第一次翻越卡頓的位置 | Opus 5.5／high |
| RC173y | 實機修正（2026-11-21 已實作，raid 20261121-141132：RC173x 的 approachStalled 0、開局 groupNoSpot 0、傳送 0）：排在 Walk／Drop 通過者後面 0.6 m 以上的等待者不必離開起跑區（`WaitSpotPolicy.LeadInMatters`，斜坡 WT #1000025 → Drop #1000026 三隻各退 0.2～0.9 m 再往前）；隊友經過 link 追過的示範也算隊友規則（`TrailPolicy.TeammateTookLinks`，排最後的 Chris 走 27.6 m 一般路繞遠）；進入 Execute 拆成 lease／begin／api／event 並記錄是否第一次使用（第一次 Vault 91 ms）；`perf.raidStart` 拆開局各步（raidStart 340 ms） | 實機確認排隊不退步、最後一隻跟著大家走，並找出第一次翻越與開局卡頓是哪一段 | Opus 5.5／high |
| RC173z | 實機修正（2026-11-21 已實作，raid 20261121-163411：RC173y 的 waitsBehindHolder 15、隊友追過後繞遠 0、傳送 0）：通行權讓給近的那隻時，排隊順位也一起給（`PortalAdmissionPolicy.TurnAfterYield`，Climb #1000009 Ghost／Knight 換手 35 次、30 秒沒人爬）；同一條 line 沒人開始通過時換手 4 次就不再讓（`MaxGrantTransfers`）；門的清單在開局建好、被破壞的只拿掉（`DoorLinkIndexPolicy`，第一次 Vault 的 enter.event 77.6 ms 是掃描場景） | 實機確認排隊不再讓來讓去、第一次翻越不再卡頓 | Opus 5.5／high |
| RC173z1 | 實機修正（2026-11-21 已實作，raid 20261121-174655：RC173z 換手 4 次以上的 line 0、門清單開局建好 214 個、遊戲中掃描 0、通過全成功）：Core v2 的存檔在遊戲中改到背景執行緒寫、局結束時當下寫完、舊內容不蓋新內容（`StoreWritePolicy`／`StoreWriter`，每 30 秒寫 candidates 68 KB 卡 10～15 ms）；每一類第一次的通過結果標成第一次使用並拆四段、外掛載入時重新啟動 JIT 預熱（Rejoin #170 第一次結果 decide 17.2 ms） | 實機確認存檔不再卡頓、第一次通過結束不再卡頓 | Opus 5.5／high |
| RC174 | 自救與泛化 v2（2026-11-21 已實作）：通過失敗時 PIT 隊友與測試 Bot 量前面的障礙物（`ObstacleProbe`），照樣板庫（`global.templates.v2.json`，舊系統經驗只讀匯入當先驗）與 `Generalizer` 評分 0.6 以上才建臨時 edge 自救，原生成功一次只記成候選；edge 信心六種狀態、可信 link 成本打 85 折；NavMesh 指紋改變時逐條比對兩端（0.15 m 保留、0.5 m 降級、更遠隔離），F12 12 可強制 | 實機確認自救 20 次以上、不靠傳送 50 % 以上；NavMesh 改變後沒有端點失效的 link；連同 RC173z1 的存檔與第一次通過結束不再卡頓 | Opus 5.5／high |
| RC174a | 實機修正（2026-11-21 已實作，raid 20261121-201741：RC173z1 存檔全在背景寫、寫檔那 5 秒最慢一幀中位數 2.6 ms、JIT 預熱完成；RC174 量了 18 次、自救 0 次）：自救改從失敗那條 edge 的入口沿 edge 量（2～4 m，`RescueProbePolicy`；原本從身體量，13 個方案沒量到正面而變成走過去、2 個正面超過 1.5 m）；沒有障礙物不自救（`noObstacle`）；F12 測試工具 18 讓測試 Bot 的強制失敗先自救；第一次量測移到開局；`perf.frame` 記錄垃圾回收與 hosts 分段 | 實機確認自救 20 次以上、不靠傳送 50 % 以上；開局之後第一次量測不再卡頓 | Opus 5.5／high |
| RC174b | 實機修正（2026-11-21 已實作，raid 20261121-214917：RC174 自救驗收通過，21 次、成功 18、不靠傳送 100 %；開局第一次量測 0.08 ms）：薄障礙物量到後面地面時，改用沿正面往上的射線量頂端（`ObstacleTopPolicy`，Vault #133／#278 的 5 cm 鐵板被量成台階而走過去）；正面射線 3 條改 21 條（#146 量不到正面）；同一條 link 同一種自救失敗兩次就不再用（`RescueMemory`）；診斷檔關閉時寫最後一筆統計；測試工具分段計時 | 實機確認薄鐵板的 Vault 自救用 Vault、量不到正面的方案變少 | Opus 5.5／high |
| RC174c | 實機修正（2026-11-21 已實作，raid 20261121-224954：薄鐵板 #133／#278 改用 Vault 全部成功，自救 14 次成功 14、不靠傳送 100 %）：開局預熱從玩家正前方每 45 度轉一次找障礙物，並建一次暫時 link、找一次路點（`RescueWarmPolicy`，原本正前方沒有障礙物，只預熱到射線）；開始自救拆成六段計時（第一次自救那個 tick 18.53 ms 只看得到 decide）；測試 Bot 讀設定檔和生成不在同一幀、一幀最多生一個，兩段各自計時（`SpawnStagePolicy`，72.7／74.2 ms 那一幀是生 Bot） | 實機確認自救 20 次以上、第一次自救的 tick 變短、生測試 Bot 不再有 70 ms 以上的幀 | Opus 5.5／high |
| RC175 | 已實作（2026-11-21；raid 20261121-233414：RC174 自救驗收通過，42 次全部成功、0 傳送，交接文件 1.2 節指標全部達標）：自動發現（實驗，F12 測試工具 19，預設關閉）：玩家周圍符合強樣板的 Vault／Climb 記為假設，有事件、統計與疊加層，不發布、不走（`DiscoveryPolicy`、`DiscoveryScanner`）；分析器每局寫驗收矩陣的一格，`QA/Build-AcceptanceMatrix.py` 把多局彙整成一張表；測試 Bot 生成逾時時記下 ActivateBot 與 BotState（Boss／Lead 角色）；預熱轉到有方案為止；仲裁分段計時 | 實機確認假設的品質與每次量測的耗時；用矩陣把各地圖、各情境跑一輪；Boss 生成逾時的記錄 | Opus 5.5／high |
| RC175a | 實機修正（2026-11-22 已實作，raid 20261122-093801 bigmap、20261122-094808 Interchange）：自動發現量障礙物的形狀，會動的、太窄的、旁邊有更高的、頂端不平的、身體過不去的都不記，一般 NavMesh 算路失敗不當成省路（`DiscoveryShapePolicy`）；用設定檔生成的測試 Bot 補上 `SpawnProfileData`，SPT 的生成 patch 不再丟例外，所有種類都生得出來；只因為端點不在 NavMesh 而被拒絕、首尾相接的紀錄接成腿鏈發布，隊友一段一段走（Climb + Climb + DropDown，`LegChainPolicy`） | 實機確認標記正確、各種類的測試 Bot 都會動、腿鏈有發布且隊友會走 | Opus 5.5／high |
| RC175b | 實機修正（2026-11-22 已實作，raid 20261122-110641 Interchange）：自動發現只被「同一個方向」的假設或 link 擋住，同一個障礙物 2 m、旁邊的障礙物 0.6 m，格子按世界方向與障礙物分，左右射線打過整個頂端（`DiscoveryPolicy.HoldsBack`、`DiscoveryShapePolicy.SideReach`）；沒有槍的設定檔再要最多 2 次，生出來 10 秒還不是 Active 就回報（`SpawnReadinessPolicy`）；腿看兩端在不在 NavMesh，每一段各自通過門檻，卡住時記 `legRefused:*`（`LegChainPolicy`）；測試 Bot 透過 ORBIT 公開 API 排除控制（`OrbitControlGuard`，不寫死版本、不 patch）；BT 測試指令帶的 Bot 不套用「自己的 AI 在動就不交步驟」（`OwnAiReleasePolicy`） | 實機確認兩個方向都標、Black Div／PMC 會動或說出原因、Scav 照指令走、Tagilla 不卡、Climb + Climb + DropDown 腿鏈發布且隊友會走 | Opus 5.5／high |
| RC175c | 實機修正（2026-11-22 已實作，raid 20261122-123724 Interchange）：自動發現找到一個就正對它的正面追加探測——另一面（出口再過去 0.6 m 往回看）與左右 2.5 m（一排的下一個），追加優先每 0.1 秒、一圈每 0.25 秒，側面射線依夾角加長（`DiscoveryPolicy.FollowUps`、`FaceWay`、`DiscoveryShapePolicy.SideReach`）；勾了 ORBIT Takeover 的測試 Bot 在 BT 指令帶它時排除 ORBIT，下指令當下排除、ORBIT 放手後重下（`OrbitControlPolicy`、`OrbitControlGuard.ExcludeNow`）；link 成本改用 Bot 自己通過的時間（3 次以上），之前用玩家時間但 Vault／Climb 至少 1.45 秒、DropDown 至少 1.85 秒，蹲姿通道改用每秒 1.25 m（`BotPacePolicy`、`OutcomeLedger` 的 `Timed`／`Seconds`） | 實機確認一排障礙物幾秒內兩面都標、ORBIT Takeover 的測試 Bot 照 Native／跟隨玩家走、廂型車南往北從車內穿過 | Opus 5.5／high |
| RC175d | 實機修正（2026-11-22 已實作，raid 20261122-144956 Interchange）：自動發現的形狀判斷改成在打到的點附近找一段 0.6 m 寬的正面（五條側面射線中連續三條，`DiscoveryShapePolicy.WindowCentre`），頂端與身體空間在這一段上量；形狀拒絕只封住 0.5 m 格子（`DiscoveryPolicy.ShapeCell`）；斜超過 20 度的探測改成正對正面再量（`Squares`）；每局有上限的單次紀錄 `v2.discovery.shape`／`.plan`／`.followUp` | 實機確認一排障礙物兩側各走一次就每一個兩面都標；沒標到的由紀錄看出是哪條規則擋下 | Opus 5.5／high |
| RC175e | 實機修正（2026-11-22 已實作，raid 20261122-154702 Interchange）：Vault 或 Climb 改照遊戲自己的移動限制（開局用成員名稱讀取，`NativeMovePolicy`），爬過去再下來的 Climb 終點在落地點、比對模板時不看落地高度；落地點依序找 0.6／0.3／0.9／1.2 m（`ObstacleTopPolicy.PickLanding`）；擋下探測的已知 link 也畫出來並記錄（`v2.discovery.known`） | 實機確認截圖那面出現已知的 Climb 標籤、1.15～1.2 m 的變成 Climb；`rc175e.nativeLimits.source` 是 `game` | Opus 5.5／high |
| RC175f | 實機修正（2026-11-22 已實作，raid 20261122-192804 Interchange）：自動發現在分數最高的模板不夠強時，改用同動作中夠強的模板（`Generalizer.PreferStrong`）；Climb 比對時不看頂端深度，因為遊戲的 Climb 不限深度（`NativeMovePolicy.LengthMatters`，Climb 深度上限開局讀取）；太高改照遊戲自己的攀爬高度，不低於原本的 1.5 m（`NativeMovePolicy.TooHigh`） | 實機確認沙袋牆、歐式桶、停著的車出現 `? Climb`，`strongerTemplates` 大於 0，1.5～1.7 m 的不再判 `tooHigh` | Opus 5.5／high |
| RC176 | 已實作（2026-11-22；raid 20261122-203015 Interchange：RC175f 沒有問題、驗收矩陣全部達標）：F12「11 PIT 隊友核心」預設改為 `All`（`PitFollowerCoreDefaults`），`None` 保留可切回；驗收矩陣加上 `core` 欄與切換條件（`QA/Build-AcceptanceMatrix.py` 的 RC176 gate，目前只差一局 bigmap）；舊核心退役計畫（`docs/CoreV2-LegacyRetirement_zh-TW.md`，搬移 RC177～RC180）；遊戲設定型別改在背景預熱時找；與已發佈 link 同路的 link 記成 `sameWayPublished` | 4 個隊友的 bigmap 一局 3 分鐘以上，切換條件變成 met | Opus 5.5／high |
| RC176a | 實機修正（2026-11-22 已實作，raid 20261122-213046 bigmap：切換條件沒過，0 條 link 發佈）：私有 link 的 agent type 改從實際載入的 NavMesh 找（另一個 mod 開局換掉了地圖的 NavMesh，agent type 0 的 link 接不上；`LinkAgentTypePolicy`），依序試到自我檢查有走 link 為止；「來回」要第二筆方向相反（`TrailPolicy.PointsBack`），同一次短穿越被記兩次不再被當成白走；玩家走在 NavMesh 上但一般 NavMesh 繞遠路時記下第一個接不起來的位置（`v2.trail.onMeshDetour`，只記錄） | bigmap 一局 link 發佈數大於 0、切換條件 met；火車雙木板的斷點資料 | Opus 5.5／high |
| RC177 | 已實作（2026-11-22；raid 20261122-224327 bigmap：101 條 link 全部發佈，卡住 0、傳送 0、跨越 126 次自然失敗 0；沒達標：靜止 4.8 %、排隊 p90 3.66 s）：舊核心退役第一步，Core v2 改用自己的輸出（`V2Log`）、隊友名單（`PitFollowers`）、入口牆判斷（`WalkPolicy.WallBlocks`）、總開關與 PIT 步態；舊核心保留自己的一份，QA 比對兩份相同。撤回只為 FumsCustoms 做的 link agent type（使用者已移除該 mod）。分析器把玩家自己傳送的樣本另外列出。行為不變。 | 完整 QA；實機一局的 log 照樣能分析 | Opus 5.5／high |
| RC178 | 已實作（2026-11-23；raid 20261123-102406 bigmap，RC177：113 次跨越自然失敗 0、卡住 0、自動傳送 0，101 條 link 全部發佈；沒達標：靜止 4.0 %、排隊 p90 3.62 s）：舊核心退役第二步，傳送位置（`SafeSpots`／`SafeSpotPolicy`）、PIT 環境與隊友紀錄（`PitEnvironment`、`PitFollowerRecord`、`PitCommand`、`PitMedical`）、Fika Vault 橋接的檔案（公開介面不變）、每幀的隊友掃描與逐 Bot 分派（`BotUpdateHub`）改由 Core v2 擁有，舊核心的舊名稱改成轉接。JSONL session、黑盒快照、舊核心生命週期留到移除舊核心；足跡序號屬於 RC180、測試工具讀的防拉回判斷屬於 RC179。預設維持 `All`（使用者 2026-11-23 決定）。行為不變。 | 實機：F4 集合、治療中、PIT 指令各一次；有 Fika 時兩人同局一局 | Opus 5.5／high |
| RC179 | 已實作（2026-11-23；raid 20261123-113711 bigmap，RC178：94 次跨越全部成功、卡住 0、自動傳送 0，100 條 link 全部發佈；排隊 p90 2.59 s 達標；沒達標：靜止 Leon 4.3 %）：治療、API 暫停這類不讓 Bot 自己的路走 link 的暫停，結束 agent 手上所有沒在進行中的工作與 5 秒寬限（`PitFollowerPolicy.HoldEndsAgentWork`／`KeepsOwnLinkGrace`；PIT 指令照舊只結束足跡那一步）。舊核心退役第三步：移動寫入權限（`MovementWriters`／`MovementWriterPolicy`）與五個防拉回 patch（`MoverPullBackGuard`）改由 Core v2 擁有，舊核心寫實作登記進來；第 13 項盤點（39 處，A 讓路與 C PIT 相容層 RC181、B 足跡 RC180、D session 與 E 舊核心分支到移除）。Knight 掉出地圖是 PIT 生成登記逾時，不是 BT。 | 實機：治療時不再走 link；每種動作各跨一次，不被拉回 | Opus 5.5／high |
| RC180 | 已實作（2026-11-23；raid 20261123-214610 bigmap，RC179：28 次跨越全部成功、卡住 0、自動傳送 0，102 條 link 全部發佈，排隊 p90 1.85 s 達標；沒達標：靜止 Chris 4.5 %，幾乎都是治療卡住那段）：PIT Fireteam 改成非必要。這一局改由玩家決定（`RaidLifecyclePolicy`：玩家活著、Traversal 開著、Fika 主機或沒裝 Fika；隊友出現或消失不再開始或結束這一局），Fika 用戶端不學習不發佈；不再參照 BigBrain（`FollowAction` 照基底型別名稱判斷、Bot 照成員找），QA 檢查 DLL 不參照任何其他 mod；F12 文字不再說需要 PIT。實機兩個問題：足跡長度取「從游標量」與「走到這一步的起點再加上之後的足跡」較短的（`TrailPolicy.TrailWay`），落後的隊友不再繞 44 m 平地去追一步 Climb；手上的醫療控制器 12 秒以上、身體被移動 3 m 以上就不再當作治療中（`PitFollowerPolicy.MedicalStale`），治療 mod 卡住時不再整局不 Traversal。PIT 1.1.3 只改生成與手勢選單，BT 不用改。 | 實機：有 PIT 時落後的隊友直接走那一步、治療卡住會恢復；沒有 PIT 時這一局照樣開始、link 發佈、一般 Bot 與 F12 測試 Bot 照常跨越 | Opus 5.5／high |
| RC181 | 已實作（2026-11-23；raid 20261123-225612 bigmap，RC180：51 次跨越全部成功（都走臨時 link）、卡住 0、自動傳送 0、靜止全部達標；0 條 link 發佈（RC180 開局太早，NavMesh 還沒載完）；排隊 p90 2.83 s 沒達標）：這一局等遊戲本身開始才開始（`RaidLifecyclePolicy.Starts` 的 `gameStarted`），NavMesh 指紋兩次一樣才驗證（`NavMeshSettle`，最多 30 s）；補血後自己的 AI 拒絕足跡步驟時保留最多 20 s（`PitFollowerPolicy.RefusalWaits`，Chris 233 m 對 46 m）；試用 link：證明不夠但其他把關通過的邊以試用發佈，舊版本的成功跨越也算證明，試用失敗這局拿掉、累積 2 次不再試（`trialFailedTwice`），PIT 隊友也會走。QA 第 92 節。 | 實機：有 PIT 時 link 正常發佈（有 `v2.navmesh` settle）、有試用 link 與 `v2.trial`、治療後 `v2.pit.ownAiWait` 多數 taken；沒有 PIT 的一局照常開始與發佈，新示範的 Vault 下一局以試用 link 發佈、一般 Bot 跨過記 crossed | Opus 5.5／high |
| RC182 | 已實作（2026-11-24；RC181 實測：有 PIT 一局 102 次跨越全部成功、132 條 link 發佈（試用 28）、卡住 0；沒有 PIT 一局照常開始、132 條發佈、F12 測試 Bot 7 次跨越全部成功）：示範的當下就驗證並以試用 link 發佈給一般 Bot（`LiveDemonstrations`／`LiveDemoPolicy`，800001 起，一局最多 60 條）；第 12 項：Core v2 自己記下玩家的示範（candidates 的 `demonstrated`，下一局不需要 `Data/Learning`）；舊核心 runtime 只在這一局裡跑（每局多出的 30 s `-g2` JSONL）。第 13 項 B 群另排 RC184。QA 第 93 節。 | 實機：示範一條新的 Vault 或 WalkThrough，幾秒後有 `v2.demo.live` published（trial），一般 Bot 跨過記 `v2.trial`；沒有 `-g2` 的 JSONL | Opus 5.5／high |
| RC183 | 已實作（2026-11-24；raid 20261124-114345 的分析：遊戲裡還是 RC181 的 DLL；舊核心學習器已滿，示範從 11-22 起都沒寫進 `Data/Learning`）：示範的「爬上牆頂、再跳下」（頂端不在 NavMesh 上）當下就合成一條 leg chain link 發佈（試用）；開局與當下共用 `CoreV2Host.ReadyLegChain`；分析器 RC183 段落指出學習器已滿與 DLL 太舊。第 13 項 A、C 群移到 RC184，B 群移到 RC185，移除舊核心最快 RC188。QA 第 94 節。 | 實機：示範一次爬上牆頂再跳下，幾秒後 `v2.demo.live` 有 `chain` `legs:Climb+DropDown` published；F12 測試 Bot 的目標放在牆的另一邊，它走這條 link | Opus 5.5／high |
| RC184 | 已實作（2026-11-24；raid 20261124-130754 bigmap，RC183：14 條示範全部當下讀到，2 條 Vault 當下發佈並被 F12 測試 Bot 跨過；當下的 leg chain 0 條，因為跳下都被當成擱置；這一局的 `v2.demo.summary` 全是 0）：學習器自己停用的跳下（頂端不在 NavMesh 上）改成當腿讀進來、不單獨發佈（`legOnly`）；局末的示範總結在診斷檔關閉前寫入。退役第 13 項 A 群（`YieldReadiness`：Core v2 自己的讓路判斷）與 C 群（`PitContract`：用 plugin id 與成員名稱找 PIT，不看版本；指令讀取、F4 掛勾與補送、跟隨路徑檢查都搬到 Core v2，舊的只留 V475 交接）。QA 第 95 節。 | 實機：讓路、PIT 指令（Hold）、F4 集合各一次；示範一次爬上箱頂再跳下，`v2.demo.live` 有 `legs:Climb+DropDown` published | Opus 5.5／high |
| RC185 | 已實作（2026-11-24；raid 20261124-144058 bigmap，RC184，4 隻 PIT 隊友：21 次跨越全部成功、卡住 0、135 條 link 發佈，3 條示範當下發佈（含一條 `legOnly` 合成的 chain）；舊核心被問了 1 次讓路（死掉的 PIT 隊友），0.54 m 的「回退」其實是 Vault 照設計走回助跑起點）：讓路改成舊核心沒在管的 Bot 一律由 Core v2 回答；分析器另外計 Vault／Climb 的 LeadIn。退役第 13 項 B 群與第 12 項的擷取：`LeaderRecorder` 自己記玩家的足跡與每次 Vault／Climb／Jump／DropDown／WalkThrough（讀遊戲的玩家狀態與 vault API，不掛勾、不看版本），記錄格式跟舊學習器一樣；`LeaderCapture` 是 Core v2 讀示範的唯一入口；F12「13 示範擷取」（`CoreV2` 預設／`Legacy`）；`v2.capture.parity` 跟舊學習器對照；學習把關與匯入共用一次讀檔，擱置用位置記；舊核心的部分經過轉接器（`LegacyLeaderSource`、`LegacyLearningHoldSource`）。QA 第 96 節。 | 實機：各示範一次 Vault／Climb／Jump／跳下／WalkThrough，`v2.capture.episode` 都有、`v2.capture.parity` 大多 matched；新示範照樣當下發佈、下一局照樣匯入 | Opus 5.5／high |
| RC186 | 已實作（2026-11-24；raid 20261124-163528 bigmap，RC185，4 隻 PIT 隊友：Follow KPI 1.2～2.3%、卡住 0，3 條示範當下發佈；使用者回報小門 WalkThrough 兩個方向隊友都不走、雙木板某個方向繞遠路）：修正 RC185 擷取的退步。記錄器偵測玩家穿過 Core v2 自己已發佈的 WalkThrough link（兩個方向、link 兩端與原始兩端，數字沿用舊學習器的已知 WalkThrough），登記成示範（`known`／`knownWay`）；chain 頭只在玩家兩步之間一直留在那裡時成立（`TrailPolicy.LeftBetween`）；parity 不算舊隊友補的 PhysicalCorridor（`legacyBackfill`），重疊的舊紀錄算 `covered`。觀察期重新計，移除舊核心最快 RC189。QA 第 97 節。 | 實機：小門兩個方向各走一次，隊友跟著走（`v2.capture.episode` 有 `known`、門口沒有 `v2.trail.onMeshDetour`）；木板走下來、繞一圈再走上去，隊友直接走上去 | Opus 5.5／high |
| RC187 | 已實作（2026-11-24；raid 20261124-181020 bigmap，RC186，4 隻 PIT 隊友：小門兩個方向與木板都正常，Follow KPI 1.9～2.9%，parity legacy only 從 41 降到 19；使用者回報橋旁的 WalkThrough + DropDown 變成不執行）：又一個 RC185 擷取的退步。從橋上踩到旁邊低 0.549 m 的平台不夠算 DropDown，再跳下 3.02～3.2 m 超過 3.0 m 被拒，隊友沒有欠著的步驟而繞 60 m。修正：落地低 0.08～0.55 m、兩端跟 Core v2 匯入的某條 DropDown 一樣時記成那條 link 的跨越（`KnownDrop`，舊學習器 V417 的規則），跳下的上限改成 3.5 m（舊學習器把更高的合併進 walk）。觀察期再重新計，最快 RC190 移除舊核心。QA 第 98 節。 | 實機：從橋上踩到旁邊的平台、走到底跳下，隊友跟著跳下去（`v2.capture.episode` 有 `known` 的 DropDown 與 3 m 以上的 DropDown，沒有 `v2.trail.onMeshDetour`） | Opus 5.5／high |
| RC188 | 已實作（2026-11-24；raid 20261124-211634 bigmap，RC187：小門 WT、雙木板 WT、橋旁 WT + DropDown 都正常；使用者回報水管的 Climb + DropDown 隊友有時往後跳下，並希望玩家示範成功的都盡量學）：示範不再用大小的窗，只拒絕失敗、不需要、沒有移動的；距離與高度用在空中的時間判斷（`CapturePolicy.AirReach`）；0.15～0.55 m 的小落差與不到 0.85 m 的 WalkThrough 在一般 NavMesh 走不到時也學；Core v2 自己的示範在發佈與足跡用同樣的範圍；同方向的代替不能是腿 chain、入口不能在示範後面（`TrailEdges.StandIn`）。觀察期第一個 RC | Opus 5.5／high |
| RC189 | 已實作（2026-11-24；raid 20261124-222449 bigmap，RC188，4 隻 PIT 隊友：使用者沒有看到問題；Core v2 跨越 98 次全部成功、卡住 0、自動傳送 0；大小的窗 0、腿 chain 的代替 0；legacy only 12 筆都不是隊友漏掉的地方）：短的示範（小落差、短 WalkThrough）是已發佈的 WalkThrough 時記成那條的跨越，不再多建候選（小門，`CapturePolicy.KnownShortCrossing`）；parity 的 legacy only 每一筆判定原因（`notNeeded`／`duplicate`／`nearOwn`／`gap`，`CapturePolicy.LegacyOnlyVerdict`），gap 0 是 RC190 移除舊核心的關卡。觀察期第二個 RC | Opus 5.5／high |
| RC190 | 已實作（2026-11-25；raid 20261125-103438 bigmap，RC189，4 隻 PIT 隊友：使用者回報崎嶇 WalkThrough 第一次回頭轉圈；Core v2 跨越 131 次（失敗 0、partial 1）、卡住 0、自動傳送 0；gap 0）：RC189 的 knownShort 把坡中間 0.31 m 的小落差記成 3.3 m 的 #159 反向跨越（舊學習器「走過出口」的半徑 1.55／1.85 m），隊友被送過頭、下一段又往回 1.85 m，Chris 轉 438°、Ghost 381°；短的示範兩端都要在 link 兩端 0.85 m 內才算它的跨越（`CapturePolicy.KnownShortEndRadius`，同 RC187 已知 DropDown）；分析器 RC190 一節計算往回的起點。擷取退步，舊核心移除順延到 RC191 | Opus 5.5／high |
| RC191 | 已實作（2026-11-25；raid 20261125-113318 bigmap，RC190，4 隻 PIT 隊友：使用者沒有看到問題；卡住 0、轉 300° 以上 0、跨越全部成功（Drop 27、Jump 4、Vault／Climb 17、Walk 67）；gap 0、往回的起點 0，移除條件符合）：舊核心不再執行。Core v2 還從它拿的先搬過來：這一局的 JSONL 記錄（`RaidLog`）、每秒的黑盒子（`FollowerSnapshots`）與玩家的 `playerBreadcrumb`、PIT 自己移動指令的人群規則（`CrowdWriteGuard`）、移動中玩家的追趕掛勾（`PitFollowHook`，不看 PIT 版本）。F12「11」「13」拿掉，`Data/Learning` 不再寫入。程式碼刪除在 RC192 | Opus 5.5／high |
| RC174 | 自救與泛化 v2 | 失敗時更常自己解決，少傳送 | Opus 5.5／high |
| RC175 | 自動發現（實驗）、完整驗收 | 不必逐一示範的候選 edge | Opus 5.5／high |
| RC176 | 預設改用 Core v2、舊核心退役計畫 | 全部 | Opus 5.5／high |

**三個決策點：**

1. **RC164 之後：** 探針結果決定 NavMesh Link 走「私有 link」還是退回「私有規劃器」。
2. **RC168 之後：** 第一個完整的 Agent 實機結果。接回延遲或交接急煞不達標時，先調整 `MotionDriver` 與接回策略，再往下做其他執行器。
3. **RC172 之前（已完成，2026-11-16）：** 設計複審的結論在 `CoreV2-RC172-DesignReview_zh-TW.md`，RC172 拆成 a／b／c 三段。以下是原本的說明。PIT 切換是風險最高的一步。蹲姿步態（RC171h）要先在測試 Bot 上完成，理由見 RC171h 一節。建議先用一個設計檢查 session，依 RC168～RC171 的實機數據複審 PIT 專屬的部分（候選 link、後備路線、跟隨整合）。模型：Fable 5.2／high（仍可使用時），否則 Opus 5.5／xhigh。

---

## RC164：8 秒保證、NavMesh Link 探針、效能量測

**目的：** 立刻解決 RC163 局的兩個問題（Leon 原地卡 10 秒、Chris 往反方向跑），並取得 NavMesh Link 決策需要的實機數據。

| 項目 | 內容 |
|---|---|
| 新增 | `CoreV2/Arbitration/LivenessPolicy`（純函式）、`LivenessWatchdog`；`Core/FollowerLivenessBridge.cs`（包裝既有的取消與傳送函式）。 |
| 行為 | PIT 隊友有目標卻沒有朝目標前進時：第 4 秒取消舊核心在這隻 Bot 上的所有路線與恢復工作，強制 PIT 重新評估跟隨；第 8 秒仍沒有進展就 Recovery 傳送。合理的等待（排隊有進展、戰鬥、醫療、Hold、玩家靜止且在跟隨距離內）不觸發。 |
| 和 RC163 的關係 | RC163 的「交還跟隨後的卡住保護」保留為第二道，判定條件改由看門狗統一提供。對應的 QA 檢查明確遷移。 |
| NavMesh Link 探針（只記錄，不改行為） | 開局後在玩家附近建立一條暫時的 link，在**同一幀內**完成查詢並移除，其他程式觀察不到它。記錄 `navlink.probe`：閘門的 prefix 是否套用；帶範圍與不帶範圍的查詢結果是否不同；轉角是否包含 link 端點；NavMesh 使用中的 area 編號；`agentTypeID`；場景中的 `NavMeshAgent` 數量。另外整局抽樣記錄經過閘門的呼叫端組件（預期看到 Assembly-CSharp、SAIN、ORBIT、pitFireTeam）。 |
| 效能量測 | `IPerfSampler` 與 `perf.frame`。先量測現有每幀耗時作為基準。 |
| 分析報告 | 新增「走錯方向的窗口」「看門狗觸發與結果」「每幀耗時」「Link 探針結果」。 |
| 離線測試 | `QA/RC164/Tests`：用 RC163 局的實機片段（Leon 233～243 秒、Chris 499～510 秒）作為案例，兩段都必須在 8 秒內觸發；合理繞路、排隊、玩家靜止不得觸發。 |

**驗收（4 隻 Bot、PassThrough OFF、bigmap）：**
- 玩家移動中，Bot 不動或走錯方向超過 8 秒：0 次。
- 每次看門狗觸發都有記錄，而且在第 8 秒前有結果。
- 嘗試失敗率、玩家移動中靜止比例不比 RC163 差。
- 自動傳送次數可能比 RC163 略增（原本會卡死的情況現在改成傳送）。這是預期的；「每 10 分鐘 ≤ 1 次」是 Core v2 完成時的目標，不是這一版的門檻。
- 探針：四項檢查都有明確的是或否。

**探針不通過時：** NavMesh Link 改用「私有規劃器」（架構文件 2.1 的方案 C）。RC166 的發布層換成規劃器，其餘 RC 不變。

---

## RC165：碰撞讓位

**目的：** 完成原始需求第 2 項。PassThrough OFF 時，玩家與隊友、隊友與隊友碰撞或即將碰撞，Bot 自動讓開。

| 項目 | 內容 |
|---|---|
| 新增 | `CoreV2/Crowd/YieldPolicy`（純函式）、`YieldController`、`WaitSpotPlanner` 的候選點檢查（NavMesh、落差、入口通道）。 |
| 接到舊核心的方式 | 只在 Bot 沒有被舊核心的 Traversal、恢復或傳送佔用時動作。透過既有的寫入權限層，以最低優先權發出短程移動。舊核心只新增一個薄橋接檔。 |
| F12 | 「09 碰撞讓位」（關閉／只讓玩家／也讓隊友）、「10 讓位距離」。 |
| 觀測 | `yield.*` 事件；新增「玩家被擋住」的偵測（玩家有移動輸入但速度低於 0.3 m/s，而且前方 0.9m 內有隊友）。 |
| 離線測試 | 優先權順序、不會兩邊同時讓、冷卻與方向記憶、不讓進入口通道、Hold 時只讓 0.5m。 |

**驗收：**
- 玩家被隊友擋住超過 1 秒：10 分鐘內 0 次。
- 同一隻 Bot 在 3 秒內左右來回讓位：0 次。
- 讓位沒有把 Bot 送下落差或送進正在使用的入口通道：0 次。
- 4 隻 Bot 排隊的等待時間不比 RC164 差。

---

## RC166：Core v2 骨架（觀察模式）

**目的：** 建立知識層與拓樸層，在不改變任何 Bot 行為的情況下，量出 link 的實際效果與安全性。

| 項目 | 內容 |
|---|---|
| 新增 | `Knowledge`：`TraversalGraph`、`LegacyLearningImporter`（唯讀）、`EdgeValidator`（端點檢查、助跑點與站穩點計算、NavMesh 指紋）。`Topology`：`PrivateLinkPublisher`、`NavQueryGate`、`LeakDetector`、`LinkVisibilityPolicy`。`Routing`：BotMover 轉接器（這一版只讀取路徑）、`RouteWatcher`。`Host`：`AgentScheduler`（只做分類與 LOD）、`CoreSelector`。 |
| 觀察模式 | Link 會發布到 NavMesh，但**所有 Bot 看得到的 area 都是空的**，行為和 RC165 完全相同。BT 每隔數秒替每隻 PIT 隊友做一次「影子查詢」：比較有 link 與沒有 link 時通往領隊的路徑，記錄 `link.shadow`（是否完整、長度差、會經過哪些 edge）。 |
| 安全 | 三種移動器（BotMover、SAIN、ORBIT）的外洩檢查這一版就做（只讀路徑、有問題就換掉）。另外加一個不依賴轉接器的實體偵測：任何沒有租約的 Bot 在短時間內先後經過某條 link 的起點與終點，就記為外洩並全域停用。 |
| F12 | 「08 私有 NavMesh Link」開關；疊加層顯示 link、助跑點、站穩點與影子路徑。 |
| 離線測試 | 匯入（只採用有 `HasSettledStart/End` 的 edge）、可見範圍政策、遮罩計算、端點比對、成本換算。靜態檢查：除了 `PrivateLinkPublisher` 以外沒有 `NavMesh.AddLink`。 |

**驗收：**
- 外洩 0 次；全域停用 0 次。
- 報告列出每個種類「可發布／不可發布（原因）」的數量。
- 影子查詢：RC163 局那種「沒有 link 時路徑不完整」的時刻，有 link 時路徑完整的比例（預期明顯大於 0，數字作為後續基準）。
- 閘門每幀耗時 ≤ 0.05ms；PIT 隊友的各項 KPI 與 RC165 相同。

---

## RC167：F12 測試工具

**目的：** 讓非 PIT 的 Bot 可以在可控的情況下測試。這是原始需求 3a、3b，提前到這裡做，因為後面每一個 RC 都要靠它驗收。

| 項目 | 內容 |
|---|---|
| 產生 Bot（3a） | F12「Test Tools」：Bot 種類下拉（執行時列出所有 `WildSpawnType`，包含 BlackDiv、RUAF、UNTAR 的自訂值，附易讀名稱）、控制來源下拉（原生／ORBIT 接管）、可自訂快捷鍵。位置：滑鼠射線 → 物理命中點 → 2m 內的 NavMesh 點。用 `BotCreationData.Create` 與 `BotSpawner.SpawnBotsInZoneOnPositions` 以明確點位產生。 |
| 友好中立 | 測試 Bot 名冊（ProfileId）。對玩家、PIT 隊友、其他測試 Bot、一般 Bot 預設互不敵對（雙向）；不加入 PIT 小隊。以 `Priority.First` 修補 `BotsGroup.IsPlayerEnemy`、`AddEnemy`、`CheckAndAddEnemy`，優先於 ABPS 的敵對覆寫。對感染者預設互不列為敵人（F12 可改）。 |
| 產生 | BT server 元件（SPT 4.1.6 C# server mod）提供 `/bottraversal/testbot/generate`，直接呼叫 SPT 的 Bot 產生服務，不經過 `BotController.Generate`（其他模組可能在那裡過濾生成請求）。ABPS 的 despawn 由 BT 自己的 prefix 擋下測試 Bot。 |
| 指定目標（3b） | 目標模式下拉：原生 `GoToPoint`／QB 模擬／LB 模擬／ORBIT（已安裝時呼叫真正的 `MoveToByPath`）。套用對象下拉：準星最近的 Bot／最後產生的 Bot／全部測試 Bot。快捷鍵把滑鼠指向的位置設為目標。另有「清除全部測試 Bot」快捷鍵。 |
| 限制 | 只在 Fika host 或單機啟用；client 端選項顯示為灰色並標明原因。 |
| 觀測 | `test.spawn`、`test.target`、`test.result`（是否抵達、耗時、停頓、經過的 edge）；8 秒保證也追蹤有目標的測試 Bot。 |
| 需要先確認 | SPT 4.1.6 server 的 Bot 產生服務實際的類別與方法名稱（這次設計沒有讀 server 原始碼）；SAIN 的敵人判斷是否需要額外處理（實機確認）。 |

**驗收：**
- 都能產生原生、BlackDiv、RUAF、UNTAR 各至少一種。
- 測試 Bot 10 分鐘內沒有攻擊玩家或 PIT 隊友，也沒有被它們攻擊；遠距離時沒有被 ABPS 清掉。
- 四種目標模式都能讓測試 Bot 走到 100m 外的目標（這一版還不會用捷徑）。
- client 端無法使用這些工具。

**模型：** Sonnet 5.5／high。敵我關係在實機上出現問題時，那一部分改用 Opus 5.5／high。

**實作備註（RC167 完成後補記）：**

- server 讀過原始碼後確認：`BotController.Generate` 只是 `GetPmcProfile` 加上受保護的 `GenerateBotWaves`；其他模組的生成過濾只攔得到 `Generate`。BT server 元件（`BotTraversalServer/`，路由 `/bottraversal/testbot/generate`）以反射直接呼叫 `GenerateBotWaves`，不需要修改 ABPS server。
- 客戶端（RC167b 修正）：RC167 用 `BotCreationData.AddProfile` + `SpawnBotsInZoneOnPositions`，實機證實 `ActivateBot(BotCreationData)` 會忽略加進去的 profile（從共用池挑或向 backend 另外要），Bot 沒有身體。改為先 `ObjectsFactory.LoadBundlesAndCreatePools` 載入該 profile 的資源，再用 `IBotCreator.ActivateBot(profile, PositionNote, zone, ...)` 加上 `BotSpawner.ActivateBotCallback`。profile 由 `ClientBackendSession.Send<ProfileDescriptor[]>` 取得，在主執行緒輪詢，不跨執行緒碰 Unity；三個階段都有逾時並回報 `test.spawn`。
- 自訂角色（BlackDiv 848420～、RUAF 848400～、UNTAR 1170～）是 SPT prepatcher 加進 `WildSpawnType` 的具名值，下拉直接用 `Enum.GetValues`。
- 「控制來源：ORBIT 接管」無法強制 ORBIT 接管，只能記錄 ORBIT 有沒有該 Bot 的 agent（由 ORBIT 的角色設定決定）；目標模式 Orbit 以反射呼叫 `OrbitManager.MovementSystem.MoveToByPath`。
- ABPS：BT 用自己的 prefix 擋 `AttemptToDespawnBot`，不清掉測試 Bot。
- 8 秒保證與傳送救援沒有套用到測試 Bot（只記錄停頓）；RC168 讓測試 Bot 使用 link 時再評估。
- 沒有豁免機制的已知風險：Adaptive Bot Culling 可能在遠距離停用測試 Bot 的 AI。

---

## RC168：Agent、移動寫入、Walk 執行器

**目的：** 第一次讓 Bot 真的使用私有 link。範圍只有測試 Bot，種類只有 WalkThrough 與 PhysicalCorridor。

| 項目 | 內容 |
|---|---|
| 新增 | `Agent`：`AgentStateMachine`（純函式）、`TraversalAgent`、`MotionDriver`（租約、速度延續、唯一的零輸入寫入點、`Player.Move` 守衛）、`WalkExecutor`。BotMover 轉接器補上暫停與接回（推進轉角索引 → 重新發出目的地 → 放手）。 |
| 舊核心的小修改 | 寫入權限 patch 的 4 處判斷式、5 個防止拉回 NavMesh 的 patch 的生效條件、新呼叫點登記進 catalog（見介面文件 9.3）。 |
| 併入 | RC162 的 `LocomotionCarry` 併入 `MotionDriver`；RC161 的 WalkThrough 貼牆滑動與 initial overlap 處理移植到 `WalkExecutor`。 |
| F12 | 「07 Core v2 範圍」設為「只有測試 Bot」。 |
| 失敗處理 | 這一版只有最簡單的階梯：重新接近一次 → 繞路並冷卻 → 放手。完整仲裁在 RC169。 |
| 離線測試 | 狀態轉移表與時間上限；接手半徑；接回策略的選擇；靜態檢查「只有一個零輸入寫入點」。 |

**實機測試方式：** 在已知的 WalkThrough edge 一側產生測試 Bot，把目標設在另一側且繞路明顯較遠的位置。重複 20 次以上，包含正向與反向。

**實作備註（RC168 完成後補記）：**

- 可見範圍：只在 BT 替測試 Bot 發出的查詢中可見（測試工具送出目標、Agent 交還與繞路時重新送出），以 `NavQueryObserver.Scope` 實作。`IQueryOriginResolver`（以查詢起點判斷是哪一隻 Bot）延到 RC173，屆時其他移動器自己的查詢才需要它。
- `AgentStateMachine` 用到 Idle、Tracking、Execute、Exit、Rejoin，以及失敗階梯的 Approach、Recover；Queue、Align 在 RC169／RC170。Approach（Bot 走到助跑點）由 BotMover 自己完成，Agent 在接手半徑（0.9～1.6 m，依速度）內，或 BotMover 已經轉向 link 終點時接手。
- BotMover 的暫停：5 個防止拉回 NavMesh 的 patch 加上 `AgentHost.OwnsMover`（`ManualFixedUpdate` 整個跳過，所以 BotMover 不寫 `Player.Move`），不呼叫 Stop、不清路徑。接回：`AdvanceCorner`（`_curIndex` 推到 link 之後、`PositionOnWayInner` 設為目前位置）→ `ReissueDestination` → 放手。
- `MotionDriver` 直接呼叫遊戲方法，沒有登記進 control catalog；`LocomotionCarry` 的延續邏輯在 `MotionDriver.Release(carry)` 重寫給 v2 使用，舊的 `LocomotionCarry` 仍服務舊核心的隊友。
- 失敗階梯：第一次失敗回到助跑點重走；第二次先走回助跑點，再隱藏 Walk link 60 秒並重新送出目標（從 NavMesh 外要求路徑時，遊戲的 `GoToPoint` 可能傳送 Bot）。最壞情況約 19 秒內有結果；8 秒保證由 RC169 的仲裁者處理。
- 寫入權限 patch 的 4 處 `IsFollower` 沒有改（v2 Bot 都不是隊友）；測試 Bot 的保護改由 `TestBotMotionGuard`（RC172 再改這 4 處）。
- 測試工具修正（RC167b 實機）：產生時指定 AI core point（否則 `GoToPoint` 丟 NullReferenceException）、ORBIT 不接管未選「ORBIT接管」的測試 Bot、測試進行中丟棄其他來源的目的地、關閉 StandBy。

**驗收：**
- Walk 類通過 ≥ 20 次，成功率 ≥ 95%。
- 動作結束到重新移動 p90 ≤ 0.3 秒；交接急煞 ≤ 5%；沒有原因的零輸入 0 次。
- 外洩 0 次；PIT 隊友的行為與 KPI 和 RC167 相同。

---

## RC169：Drop 執行器、失敗仲裁、入口許可與等待位置

| 項目 | 內容 |
|---|---|
| 新增 | `DropExecutor`（走出邊緣、空中、落地確認）。`Arbitration`：`FailureLadder`（純函式）、`FailureArbiter`、恢復票。`Crowd`：`PortalAdmissionPolicy`（純函式）、`PortalAdmission`、`WaitSpotPlanner` 的排隊位置。 |
| 併入 | RC161 的「沒嘗試的失敗」政策、RC163 的「越過出口 1m 才放行」與「被擋住時延長等待」，都以 v2 的形式重寫並沿用同樣的數值。 |
| 測試工具 | 新增「下一次嘗試強制失敗」（可選失敗類型），用來驗證仲裁階梯。 |
| 離線測試 | 階梯：以模擬時鐘窮舉失敗序列，全部在 8 秒內到達確定結果；每一階前置條件不成立時會被跳過。入口許可：模擬 2～6 隻 Bot，不會同時佔用通過區，放行順序正確。 |

**驗收：**
- DropDown 通過 ≥ 20 次，成功率 ≥ 95%。
- 4 隻測試 Bot 同時前往同一個目標：依序通過，等待 p90 ≤ 3 秒，沒有來回走動。
- 強制失敗 10 次（各種類型）：每一次都在 8 秒內有確定結果，`v2.arbiter.decision` 完整記錄每一階。

**實作備註（RC169 完成後補記）：**

- 可見範圍：測試 Bot 現在看得到 Walk 與 Drop 兩類 link（有執行器的類別，`AgentHost.ExecutorAreasMask`）。NavMesh area 只能整類隱藏，所以失敗後的冷卻以「類別」為單位（`TraversalAgent.CooldownUntil[類別]`），不是單一 edge。RC168 的 `WalkCooldownUntil` 與每個 Agent 自己的失敗計數已移除，仲裁者是唯一的決策者。
- `DropExecutor`／`DropPolicy`：走出邊緣（全速輸入）→ 空中 → 落地確認。數值沿用舊核心 DropDown（學習資料錄製時的值）：最小下降 0.14 m、最短空中 0.06 秒、落地穩定 0.30 秒且 |vy| ≤ 0.4、沒有前進 1.2 秒（被身體擋住時 3 秒）、空中最長 3 秒、遠側 58%、落點橫向 max(1.25, 0.9×跨距)。Execute 時間上限 clamp(max(2×學到的時間, 長度+1, 2.5), 2.5, 12)。
- 失敗階梯（`FailureLadder`）：沒嘗試的失敗為 Restage（退 1 m 重走，2 秒）→ RetrySame（3 秒）→ RouteAround（立即，冷卻 30 秒）→ RescueSearch；有嘗試的失敗先看身體位置：出口側 → TreatAsPartial（1.5 秒），中間 → UnstickToNearestEnd（2 秒），兩者再失敗直接最後一階；入口側 → RetryTransient → AlternateTemplate（3 m 內同方向的另一條 link）→ ZeroShotRescue → ReturnAndRouteAround（冷卻 120 秒）。最後一階：PIT 隊友傳送；測試 Bot 身體離開 NavMesh 時傳送回較近的一端（輔助，不算原生通過），否則以 unreachable 放手（冷卻 120 秒）。每一階的預算都截到「失敗 + 8 秒」，時間到直接選最後一階。
- 仲裁票（`FailureArbiter`）：每隻 Bot 一張票，新票作廢舊票（generation）；同一 Bot 在同一 edge 20 秒內再失敗時延續同一條階梯（用過的階不再用），所以重複失敗不會無限循環；票 5 秒或目標移動 5 m 後重新簽發（同一階、同一個 8 秒期限）。
- 入口許可（`PortalAdmission`）：以身體位置決定，不用計時器。排隊順序 = 到達順序；有 Bot 正在通過時不放行（Walk 走廊允許間隔 1.5 m 跟隨）；前一隻越過出口 1 m 才放行下一隻（RC163 值，Walk 走廊例外）；前方 1.2 m 內有身體時延長等待（被擋不是失敗）。持有者 2 秒沒有回報就移除。
- 等待位置（`WaitSpotPlanner`）：第 k 個位置在助跑點後方 1.2 + 1.0k m，左右交錯 0.45 m；必須在一般 NavMesh 上、不在任何 link 通道內、不靠近落差。排第一且已在助跑點 2.5 m 內時原地等。只往前移動，不會來回走。抵達後寫入唯一允許的零輸入 `StopIntent.ArrivedAtWaitSpot`。
- `AgentStateMachine`：Queue 開始使用（排隊 10 秒、隊伍 6 秒沒前進 → 交給仲裁者繞路）；Approach 0.75 秒沒有前進 0.3 m 視為卡住；Recover 在仲裁者驅動身體時最多 8 秒。Align 與 Suspended 仍未使用（RC170）。
- 測試工具：F12「12 強制失敗類型」（預設 Cycle 輪流）與「13 強制失敗快捷鍵」（Keypad4）。沒嘗試的類型在接手時觸發，有嘗試的類型在 Execute 中觸發（ExecuteStalled／EngineRejected 0.4 秒、OffCourse 中段、FellShort／LandingInvalid 出口側）。
- 尚未實作（文件化的缺口）：救援搜尋（架構 8，RescueSearch／ZeroShotRescue）前置條件固定為不成立，所以這兩階一定被跳過並記錄原因；等待位置與 Approach 的移動是直線，沒有 NavMesh 路徑。
- 離線測試 QA/RC169：258,048 條失敗序列（11 種原因 × 身體位置 × Walk/Drop × 1024 組前置條件 × 6 種結果模式）全部在 8 秒內有確定結果，最壞剛好 8 秒；2～6 隻模擬 Bot 在 Drop 上從未同時佔用通過區、放行順序等於到達順序、排隊名次只會前進。

**RC169b（實測 `20261113-095714` 後的修正）：**

- 驗收指標變更：「4 隻排隊等待 p90 ≤ 3 秒」改為「**交接間隔 p90 ≤ 3 秒**」。DropDown 一次一隻，第 4 隻的總等待本來就包含前 3 輪通過（實測 p90 9.9 秒），這是 link 的容量，不是排隊邏輯的延遲。交接間隔 = link 空出來（持有者清空、離開或失聯被移除）到「當時已在等待」的下一隻被放行的時間，記在 `PortalAdmission.GapSeconds`，摘要為 `admission.gapP90`。總等待 p90 仍列出作參考。
- 清空規則：身體離開通道範圍（`WaitSpotPolicy.InsideLane`，左右 0.8 m、高度 2.5 m）就算清空（`PortalAdmissionPolicy.ClearancePast`）；仍在通道內、還沒到終點的身體算 Crossing（`BodyZone`）；Recover 中的身體回報 Crossing、位置 0，佔住整條 link（Walk 跟隨也不放行）。
- `AgentStateMachine` 新輸入 `PathChanged`（Queue、Approach：新路線不再經過這條 link → Idle `pathChanged`；恢復步驟進行中不檢查）與 `QueueExtraSeconds`（排隊上限 = 10 秒 + 4 秒 × 加入時名次，最多 +20 秒；`Budget(Queue)` 表不變）。
- `TraversalAgent.Tick`：Recover 的脫困步驟到達一端後已經切換狀態（Exit 或繞路），同一幀不再用過期的 Recover 輸入判斷，脫困到出口因此會經過 Exit → Rejoin。
- 測試工具（`TestBodySpacing`）：產生點、多隻目標、卡住傳送都避開其他身體。
- 逐條 edge 的隔離（例：#161 疑似關著的門）仍在 RC171。

**RC169c（實測 `20261113-110528` 後的修正）：**

- 根因：`BotMover.GoToPoint` → `PathFinder.GoToPosition` 在 `force = false` 且目標相同（0.2 m 內，`IsSameWay`）時直接返回，保留舊路徑。Rejoin 的 ReissueDestination、Detour／RouteAround、脫困後重新下達、測試工具的重送／卡住重送全部是這種「同目標重新下達」，所以都沒有效果。現在 Agent 的 `Reissue()` 與測試工具的重新下達都帶 `force = true`；第一次下達目標不變。
- 回頭保護（`WalkPolicy.IsLookBack`）：通過後 2 秒內（Idle／Tracking），mover 的下一個轉角在剛通過的 link 後方 ≥ 0.5 m，且靠近入口（1.5 m 內）或高出身體 ≥ 1 m → 強制重算路徑，記錄 `v2.agent.lookBack`，摘要 `lookBacks`。
- 入口同層才加入隊伍：`AdmitTracking` 在非接手時要求身體與助跑點水平距離與高度差都符合（`StagingMatchVertical`），落差下方的 Bot 不會再排進上方 link 的隊伍。
- Walk 走廊的門（`DoorPolicy`、`AgentDoors`）：門來自 Bot 自己的 `NearDoorData.CurrentDoorLinks()`（EFT Bot 路上會開的門）或 Walk 執行器碰到的碰撞體。通道內前方 2.5 m 的門：開著 → 繼續；關著且 1 m 內 → `StartDoorInteraction(Open)`，每 1.5 秒重送；轉動中 → 等；上鎖或不可操作 → `doorLocked`；停下 4 秒仍沒開 → `doorTimeout`（兩者都是 ExecuteStalled，交給仲裁者）。等門時寫入第二種允許的零輸入 `StopIntent.DoorInteraction`，執行器的「沒有前進」計時暫停，Execute 時間上限最多延長 5 秒。記錄 `v2.agent.door`，摘要 `doors`。
- #153（WalkThrough）3 次失敗是幾何問題（通道中段往旁邊滑 1.5 m 爬到較高的地方），仲裁者 8 秒內都有處理；逐條 edge 的隔離仍在 RC171。

**RC169d（實測 `20261113-124940` 後的修正）：**

- 開門順序比照 EFT 原生 `BotDoorOpener`。`DoorPolicy.Decide` 新增輸入 swing、noCloserFor，新增動作 Approach：
  - 先走到門把 0.3 m 內（或 1 秒沒有更靠近）。
  - 停一次（`StopIntent.DoorInteraction`），然後 `StartDoorInteraction`。
  - 開門動作進行中不寫入任何移動或轉向（`DoorPolicy.HandsOff`）。
  - 門板轉開 60%（`SwingFraction`，依 `CurrentAngle`／`GetAngle(Shut/Open)`）就通過。
  - 最多等 6 秒；Execute 時間上限最多延長 7 秒。
- `doorTimeout`、`doorInteractFailed` 改為 EngineRejected（可重試）：RetryTransient 先在同一條 link 再走一次，不再直接 ReturnAndRouteAround（整類 120 秒冷卻）。`doorLocked` 不變。
- 匯入：WalkThrough 起點或終點沒有停穩紀錄、但成功 ≥ 3 次時，改用原始位置（`TraversalEdge.RawEndpoints`）。
  - 與已匯入的 Walk edge 兩端都在 0.75 m 內的不匯入。
  - 編號接在停穩的 edge 之後，原有編號不變。
  - `ImportResult.ImportedRawEndpoints` 為 `Imported` 的一部分。
- 診斷：`link.edges`（每條 edge 的結果）；`test.linkHint.unused`（F12 link 按鍵列出 15 m 內不能用的 edge 與原因）。

**RC169e（實測 `20261113-134318` 後的修正）：**

- Walk 執行器（#153 反向崎嶇，1/6）：
  - `WalkPolicy.SlideOutward`：偏離 ≥ 0.6 m 後，向外的牆面滑動改為 `Recentre`（朝中線前方 0.5 m）。
  - `WalkPolicy.ExitSideReached`：`noProgress`／`lateralDrift` 發生在 ≥ 75% 處，且一般 NavMesh（隱藏 BT link 區域）到 settle 的路徑 ≤ max(3, 1.5 × 距離 + 1) m 時，記為完成（`completion = exitSide`）。
  - 失敗事件加上 `walk` 追蹤：偏離、最大偏離、左／右滑動、被擋下的向外滑動、最後撞到的點／法線／碰撞體、出口側路徑。
- 匯入第三輪（`ImportChains`）：WalkThrough 終點接 DropDown 起點（0.75 m、0.5 m 內）、銜接點在直線 0.6 m 內、至少一端沒停穩、兩段各 ≥ 3 次時，合成一條 Drop edge（`Chain = "walk+drop"`），從 Walk 起點到 Drop 終點。
  - 每段 Walk 只接成功次數最多的 Drop；與已匯入 Drop edge 重複的不匯入。
  - 編號接在原始位置 edge 之後；`ImportResult.ImportedChains` 為 `Imported` 的一部分，不消耗紀錄數。
- 驗證細節（`TraversalEdge.ReasonDetail`）：端點離 NavMesh 的距離和高度差、`TryStand` 每個距離的失敗原因、原生路徑長度與門檻。寫入 `link.edges.detail` 與 F12 提示。
- F12 link 按鍵改從攝影機位置計算（`test.linkHint.from/at`）。
- 舊版跟隨的排隊加入（`FollowerCapabilityCoordinationHost`）：`FollowerCapabilityPassagePolicy.EnrolWithPredecessor` 判斷 Bot 還沒走過同一串動作的前一段（在其出口之前、入口 5 m 內、高度差 0.65 m 內，且這隻 Bot 還沒完成）時，路線先放前一段再放排隊的這段。原本只放 #117，導致 3 隻隊友卡在 #198 前面 8 秒後被傳送。

**RC169f（實測 `20261113-151137` 後的根因修正）：**

- 根因：`WalkExecutor` 走助跑點到離開點的直線，並在接手半徑（0.9～1.6 m）內從任何方向開始。#153 的通道先往東繞過 `Fence_concrete_01` 的南端才轉北，直線把身體帶到圍籬西側（7 次失敗的最後撞擊點都在圍籬西面）。舊核心同一筆紀錄（legacy #195）以實際入口、示範路線與起步前掃掠執行。
- 匯入：Walk 類 edge 新增 `TraversalEdge.Lane`（`WalkLane.Build`：entry、`RawStart`、`CorridorSamples`、`RawEnd`、exit；過濾離線 2.5 m、高差 2 m、回頭 0.3 m、間距 0.15 m；總長超過 2 × 直線 + 2 m 退回兩點；最多 24 點）。`ImportResult.ImportedLanes`。
- 執行：`LanePolicy`／`LaneFollower`（純函式）。
  - 執行路線 = 助跑點 + `Lane` + 離開點。
  - 入口：離路線起點 > 0.45 m 且不在路線口（弧長 ≤ 0 或橫向 > 0.45 m）時，先走到起點。
  - 關卡：轉角 ≥ 35° 且離終點 > 1 m 的頂點。0.3 m 內，或沿路線超過 0.15 m 且橫向 ≤ 0.45 m 才算通過；投影只用到下一個關卡為止的線段。
  - 目標點：弧長 + 1 m，不超過下一個關卡。
  - 完成：離終點 0.55 m 內，或入口與關卡全部通過後的末段規則。
- 路線檢查（`CheckLane`，只記錄）：接手時以半徑 0.22 m 的膠囊掃過每一段，記錄第一個被實心物件擋住的段。
- 分析：`Quality gates (RC169f)`（涵蓋率、逐條關卡、舊核心對照表）。

**RC169g（實測 `20261113-163008` 後的修正）：**

- 根因：RC169f 後 #153 接手後 8/8 通過，但 4 隻要排隊的 Bot 在接手前 `approachStalled`。`MoveToWaitSpot`／`TickApproach` 以直線朝等待點／助跑點走；等待點（`WaitSpotPolicy.Spot`，沿 link 軸線往後）落在窄縫西側牆後的凹處，直線走回時貼牆停在 (-153.81, -48.0)，離助跑點 1.5 m。舊核心排隊時停在自己來的路上（`CommitCapabilityPortalHold`）。
- `NavRoute`（純函式）：lane 外的移動（往等待點、回助跑點、Restage 點）沿 plain NavMesh 路徑轉角走（0.35 m 換下一個轉角），進展以路徑剩餘長度計算；沒有完整路徑才退回直線（`routesStraight` 計數）。
- 等待點：先取 Bot 自己路徑（BotMover 轉角，到 link 起點為止）往回 1.2 + 1.0 k m（`WaitSpotPolicy.ArrivalSpot`，不左右錯開），再取原本的軸線候選；兩者都要通過 `WaitSpotPlanner.Reach`（從助跑點的 NavMesh 路徑 ≤ 直線 × 1.5 + 1 m）。Restage 點同樣檢查。
- 記錄：`v2.agent.waitSpot` 的 `source`／`refused`／`route`、`v2.agent.admitted` 的 `route`、`v2.agent.failure` 的 `approach`、`v2.agent.summary` 的等待點來源與路徑計數；分析報告 `RC169g wait spots`。
- 品質：契約對照表補上「排隊與接近」；新增 G8（lane 外的移動一律沿 NavMesh 轉角）；模擬要涵蓋每一種進入 Execute 的路徑。

**RC169h（測試工具版，Core v2 走法不變）：**

- F12 逐條 Link 測試（`LinkSweepPolicy` 純規則、`TestLinkSweep` 主機端；選項 14 快捷鍵、15 次數、16 範圍）：一隻測試 Bot 傳送到入口側的起點（沿軸線後方 7／5／3.5 m 或入口周圍 5 m 的四點；須 `WaitSpotPlanner.Reach`、不壓別的身體），以原生目標送到出口後方 3 m，確認路徑經過該 link，由 `NoteCrossing` 讀結果；每次嘗試前 `AgentHost.ResetForSweep`。只測 Walk、Drop。事件 `test.sweep.start／attempt／edge／done`，分析報告 `Link sweep`。
- Vault／Climb 舊核心契約對照表（G4）完成：`CoreV2-VaultClimbContract_zh-TW.md`。

---

## RC170：Vault／Climb 執行器

**前置條件（RC169f 品質檢驗新增）：**
1. RC169g 實機通過 G1、G2（#153 含排隊 ≥ 90%，對照表沒有 WORSE）；未通過先出 RC169i。（RC169f 實測：#153 8/12，G1 未通過，所以出了 RC169g。）
2. ~~動工前完成 Vault／Climb 的舊核心契約對照表（G4）~~ **RC169h 已完成：** `CoreV2-VaultClimbContract_zh-TW.md`。RC170 第一步要補讀表中標「待確認」的函式，並以測試 Bot 量 `MotionDriver` 進入 Run 狀態的輸入。
3. ~~「逐條驗收」測試工具~~ **RC169h 已完成**（F12 14／15／16，見上）。RC170 完成後把 `LinkSweepPolicy.Executable` 納入 Vault／Climb 類別（入口起點改為 `RawStart` 前方的接近點），RC170 的驗收直接用它的結果。
4. 對照表出現 Drop 類較差時，`DropExecutor` 比照 Walk 補上入口關卡。

| 項目 | 內容 |
|---|---|
| 新增 | `VaultClimbExecutor`：先走到 `RawStart` 並對位（Vault ≤ 8°、Climb ≤ 12°、0.55 m 內），再把學到的 `NativeVaultParameters`（高度、長度、後方比例、前進速度）寫進動畫器並設定 `DoVault`／`DoClimb`，一次性，之後把身體交給引擎動作。規格見 `CoreV2-VaultClimbContract_zh-TW.md` 第 5 節。 |
| 參考 | 舊核心已驗證的呼叫順序（寫動畫器參數 → `DoVault`／`DoClimb` → 發布網路事件；**不**經過 `TryVaulting`，它回傳 true 就代表動作已開始，不能當無副作用的檢查）。輔助重播、原生跳躍後備、前跳後備不搬。 |
| 風險 | 這一類動作最依賴接近速度與對位。對位不達標時回報「沒嘗試的失敗」，由仲裁者重新接近，不硬做。 |

**驗收：** Vault、Climb 各通過 ≥ 15 次，成功率 ≥ 95%；其餘同 RC168。

**RC170 實作狀態（已完成，尚未實機驗證）：**
- **前置條件 1：** RC169g 實測（`20261113-173054-615-bigmap-g2`）通過。#153 15 次中成功 14 次（93%）；Walk 52／0、Drop 11／0；G2 沒有變差。
- **前置條件 2：** 第 7 節「待確認」已逐項讀程式解決，見對照表第 7、8 節。Run 狀態的實際分布由 `v2.agent.vault` 的入口取樣在第一局量測。
- **前置條件 3：** `LinkSweepPolicy.Executable` 已納入 Vault／Climb。起點沿用逐條測試的入口側起點；Bot 接手後由 LeadIn 自己退到 `RawStart` 後方 1.2 m 的助跑點，所以不需要另外的起點規則。
- **前置條件 4：** 不需要。Drop 11／0，沒有變差。
- **另外修正：** Walk 補上舊核心的精準步態。RC169g 那一次 #153 失敗，是衝刺接手後在入口沒有轉進通道。
- **下一步：**
  - 實測通過 G1／G2 → RC171（Jump、連續動作）。
  - `vaultNoState` 多、或入口一直取不到 → RC170b（調整注入方式或入口條件）。

---

## RC171：Jump 執行器、連續動作

| 項目 | 內容 |
|---|---|
| 新增 | `JumpExecutor`：依學到的起跳速度（Run 或 Sprint）、助跑距離與落點執行。連續動作：下一個預定經過點在 6m 內時，`Exit` 直接接 `Approach`，不交還控制權。 |
| 重點案例 | RC160 的退步案例「Jump＋DropDown＋DropDown」必須流暢通過。 |
| 政策 | Jump 預設對所有合格 Bot 開放（F12 可對一般 Bot 關閉）。這一版同時加入受困偵測 `v2.stranded` 與「受困一次就對一般 Bot 隔離該 edge」。 |

**RC169f 品質檢驗新增：**
- 路線檢查由「只記錄」轉為「強制」：起步前掃到實心物件就不嘗試，並和這一版的逐條隔離一起生效（隔離這條 edge，不是整類冷卻）。
- 沒有停穩端點的 DropDown（Customs 43 筆）和連續動作一起處理。

**驗收：**
- Jump 通過 ≥ 15 次，成功率 ≥ 90%。
- 連續動作鏈 ≥ 10 次，中間沒有交還再接手造成的停頓（鏈內每段的接續延遲 p90 ≤ 0.2 秒）。
- 到這一版為止，四類執行器的整體嘗試失敗率 ≤ 3%。

---

## RC171h：蹲姿步態與 Crouch link（測試 Bot）

> 2026-11-16 規劃（Fable 5.2／high）。依據：RC171d～g 的四局實機、舊核心的蹲姿程式、PIT 1.1.1 與 ORBIT 3.1.1 的原始碼。
> SAIN 沒有原始碼，只看了組件裡的型別與方法名稱，相關項目列在「動工前要確認」。

**目的：** Core v2 的 Bot 能蹲著通過「站著過不去」的通道。這一版只給測試 Bot；PIT 隊友在 RC172、其他 Bot 在 RC173 取得。

### 1. 排程：排在 RC172 之前，不併入 RC172

- RC172 的驗收是「不比舊核心差」（G2）。舊核心的隊友會蹲，Core v2 不會，PIT 一切換過去就少一種能力，對照表會直接出現 WORSE。
- RC172 已經是風險最高的一步，不在同一版加入新的身體控制。出問題時也分不清是切換造成的，還是蹲姿造成的。
- 每個執行器都是先在測試 Bot 上用逐條測試量到 G1，才交給 PIT。蹲姿照同樣的順序。
- 工作量比一個執行器小：蹲姿不是新的執行器，是 Walk 執行器的姿勢條件（舊核心的設計也是這樣：姿勢是走路的限制，不是另一個移動擁有者）。

### 2. 現況（RC171g）

- bigmap 經審核的 191 筆紀錄裡，蹲姿 WalkThrough 有 20 筆，全部被判成不需要蹲。`KeptCrouchPassages` 是 0。**目前沒有任何一條真的蹲姿通道可以拿來驗收。**
- Core v2：站著過不去的蹲姿紀錄標成 `crouchRequired`，不發佈。`MotionDriver` 不寫姿勢。
- 舊核心：只有 PIT 隊友會蹲。
- `global.traversalprofiles.json` 已經有 `Crouch` 種類的保守種子（嘗試 0 次）。RC174 匯入樣板時把它對應到這一版的類別。

### 3. 舊核心的蹲姿契約（G4 對照表）

| 項目 | 舊核心的做法 | Core v2 |
|---|---|---|
| 什麼算蹲 | `PoseLevel` ≤ 0.6；`RequiredPose` 取示範兩端較低的值 | 沿用（`LearningIntakePolicy.Crouched`） |
| 何時套用 | Bot 目前的 probe 或路線步驟是這條 WalkThrough 時，姿勢 = min(原本要求, `RequiredPose`) | 改寫：身體在通道範圍內（含接近段）就持有，不看 Agent 狀態 |
| 怎麼寫 | 每幀 `BotOwner.SetPose` | 移植到 `MotionDriver.HoldPose` |
| 先蹲好才走 | 實際 `PoseLevel` 比要求高 0.05 以上時寫零輸入等待 | 移植：通道入口前的關卡，加上新的停止原因 |
| 步態 | 不衝刺；目標速度 ≤ 0.8 | 移植（`Move` 的 `maxSpeed`、`ReleaseSprint`） |
| 掃掠用的膠囊 | 用該姿勢的身體膠囊（`MovementContext.CalculatePoseLevelValues`） | 移植到 `WalkExecutor` 的路線檢查與貼牆滑動。不移植的話，RC171 的「路線檢查強制」會拒絕每一條蹲姿通道 |
| 出口 | 示範的終點是第一個站起來的點，蹲到那裡為止 | 沿用，另外加上「頭頂淨空才站起來」 |
| 站回去 | 舊核心不處理，靠 PIT Follow 自己 `Mover.SetPose(1)` | 改寫：`MotionDriver` 交還時還原 |
| 擋掉其他寫入者 | 寫入權限 patch 擋 `BotMover.SetPose`／`SetTargetPose`，只認 PIT 隊友 | 改寫：姿勢守衛，對象是持有姿勢的 Bot |
| 反向 edge | 沿用同一個 `RequiredPose` | 沿用（匯入時已經有） |
| 蹲姿 edge 不受最短距離與便宜繞路檢查 | 有 | 不搬。RC171d～g 的錄製閘門已經取代它 |

### 4. `MotionDriver`：姿勢持有

- **`HoldPose(lease, pose)`**
  - 第一次呼叫時記下接手前的 `Mover.TargetPose`。
  - 每幀寫 `BotOwner.SetPose(pose)`，回報目前的 `PoseLevel`。
- **還原（`ReleasePose`，`Release` 時也會自動做）**
  - 還原成「持有期間別的模組最後要求的值」；沒有人要求過就還原成接手前的值。
  - 只有身體上方的站姿膠囊淨空才寫。不淨空就維持蹲姿交還，記錄 `restore = blockedOverhead`，由原本的移動器接手之後自己處理。
- **姿勢守衛**（和 `Player.Move` 守衛同一個想法，不依賴個別轉接器）
  - 持有期間，其他來源對 `BotMover.SetPose`、`BotMover.SetTargetPose` 的寫入不生效，但值會記下來，交還時套用。
  - 趴下（`BotLay.TryLay`）在持有期間同樣擋下。
  - 依來源組件計數 `poseWritesDeferred`。
- **零輸入**
  - 新增第三種允許的停止原因 `StopIntent.PostureChange`（前兩種是抵達等待位置、開門）。只用在入口前等身體蹲到位。
- **純函式 `PosturePolicy`**（離線測試）
  - 這條 edge 要不要蹲、蹲到位了沒（`PoseLevel` ≤ 要求 + 0.05）、速度上限 0.8、什麼時候可以還原、各個逾時。
- **介面文件：** `IMotionDriver.Move(..., gait, pose)` 的 `pose` 參數實作時沒有採用（現在是 `minSpeed`／`maxSpeed`）。這一版以 `HoldPose`／`ReleasePose` 補上，並同步修改 `CoreV2-Interfaces.md`。

### 5. Agent 與 `WalkExecutor` 的流程

| 階段 | 行為 |
|---|---|
| 接手（Approach） | 開始蹲，邊走邊蹲，不停下來。放掉衝刺。 |
| 入口關卡 | 到通道起點前 0.3 m 還沒蹲到位：`Stop(PostureChange)` 原地等。等超過 1.5 秒：沒嘗試的失敗 `postureNotReached`，交給仲裁者（Restage）。 |
| 通過（Execute） | 速度上限 0.8。每幀讀 `PoseLevel`；被拉高就重寫並記 `poseLost`；連續 0.5 秒守不住：`ExecuteStalled`。路線檢查與貼牆滑動用蹲姿膠囊。 |
| 離開（Exit） | 過了示範終點，而且頭頂淨空，才還原姿勢。 |
| 脫困（Recover） | 身體還在通道範圍內就繼續持有姿勢。傳送救援之前釋放。 |
| 中途被打斷 | 戰鬥暫停或玩家指令在通道中途到來：先走到比較近的一端再交還。不在低矮處放手。 |

- 入口許可比照 Walk 走廊（間隔 1.5 m 跟隨）。等待位置的規則不變（本來就不會排在通道內）。

### 6. 發佈：新類別 `CrouchWalk`，NavMesh area 26

- **類別：** `EdgeClass.CrouchWalk`。執行器仍是 `WalkExecutor`。
- **Area：** 26。架構文件 2.3 本來就預留 26～30（現用 Walk 30、Drop 29、Vault／Climb 28、Jump 27）。閘門遮罩擴成 26～30。開局照舊檢查 NavMesh 沒有用到 26（RC164 探針在 bigmap 只看到 area 0）。
- **為什麼不和 Walk 共用 area 30：** area 只能整類隱藏。蹲姿需要單獨的開關，而且不能連累一般的 Walk link：
  - F12 對一般 Bot 個別關閉；
  - 某個移動器守不住姿勢時，只對它隱藏蹲姿；
  - 失敗後的冷卻是以類別為單位。
- **發佈條件**
  - 蹲姿示範，而且 RC171g 的站姿規則判定站著過不去（現在的 `crouchRequired`）。
  - 兩端都在 NavMesh 上；助跑點與站穩點用站姿檢查（它們在通道外）。
  - 原生成功次數門檻 1，和 Walk 相同。
  - 成本加成 2（Walk 1、Drop 3）；預估耗時用速度 0.8 計算。
- **逐條測試：** `LinkSweepPolicy.Executable` 納入 `CrouchWalk`。
- **暫不處理的情況：** NavMesh 本來就接通，但站著會撞到（`nativeAlreadyConnected` 加上站姿被擋）。這種 link 不會被路徑選用，Bot 會照一般路徑站著走進去。
  - 這一版只統計 `crouchZoneCandidates`。
  - 實機出現這種紀錄，才做「姿勢區」（路徑經過通道就接手，不靠 link）。預期很少見：NavMesh 烘焙時通常已經排除站不下的地方。

### 7. 哪些 Bot 看得到 Crouch link

| Bot | 預設 | 從哪一版開始 |
|---|---|---|
| 測試 Bot | 看得到 | RC171h |
| PIT 隊友 | 看得到，包含剛示範的候選 link | RC172 |
| 一般 Bot，由 BotMover 驅動（原生、BlackDiv、RUAF、UNTAR、QB、LB） | 開啟；F12 可以單獨關閉 Crouch | RC173 |
| SAIN 或 ORBIT 正在驅動的 Bot | 該轉接器的姿勢檢查通過才看得到；沒通過只隱藏 area 26，其他 link 不受影響 | RC173 |
| 感染者、ORBIT Ghost、休眠、LOD 範圍外 | 看不到 | — |

- 戰鬥中暫停，和其他類別相同。
- 一般 Bot 沒有傳送當保險，所以沿用 Jump 的做法：`v2.stranded` 受困偵測，受困一次就對一般 Bot 隔離該 edge。這兩項是 RC171 原訂的項目，目前還沒做，**RC173 開放給一般 Bot 之前必須完成**。
- 不做趴姿通道。趴下是另一種狀態（`BotLay`），錄製端也不會錄到。

### 8. 和 SAIN、ORBIT、PIT 的姿勢控制怎麼協調

**查到的事實**

| 模組 | 怎麼寫姿勢 | 來源 |
|---|---|---|
| PIT 1.1.1 | 跟隨時只要 `Mover.TargetPose` 不是 1 就 `Mover.SetPose(1)`；戰鬥動作裡多處 `BotOwner.SetPose` | 原始碼（安裝的是 1.1.2，動工時用組件再對一次） |
| ORBIT 3.1.1 | `MovementSystem.UpdateMovement` 每個 tick 把 `agent.Movement.Pose` 寫回（`bot.SetPose`），並處理趴下（`BotLay.TryLay`）；搜刮與撤離時 `SetPose(0～0.25)` | 原始碼 |
| SAIN | 有自己的姿勢控制（`PoseClass`、`SetPoseToCover`、`SetTargetPose`、`FindCrouchFromCover`、`GetIndoorsSpeedPose`）和 patch（`PlayerSetPosePatch`、`PoseStaminaPatch`） | 只有組件裡的名稱，沒有讀邏輯 |
| 原生腦 | 姿勢由腦的邏輯節點寫，不是 BotMover 的每幀更新寫的。所以暫停 BotMover 擋不住姿勢寫入 | 推論，動工時確認 |

**規則**

1. **BT 不改任何模組的姿勢邏輯，只在 EFT 這一層守住。** 姿勢守衛對所有模組一視同仁，包含 BT 不認識的模組。
2. **延後，不丟棄。** 持有期間被擋下的姿勢要求會記住，交還時套用。其他模組的意圖只晚幾秒生效。
3. **ORBIT：** 轉接器暫停該 agent 的 `UpdateMovement` 時，姿勢和趴下本來就不會寫。交還後它下一個 tick 會自己把 `Movement.Pose` 寫回去。BT 不改 `agent.Movement.Pose`。
4. **SAIN：** 預設戰鬥中不接手，所以要處理的主要是非戰鬥時的姿勢（潛行、室內）。守衛擋得住就照規則 2 處理；擋不住（見下面的偵測）就不給 SAIN 驅動中的 Bot 看 area 26。
5. **PIT：** RC172 把寫入權限 patch 的 `SetPose`／`SetTargetPose` 判斷式擴充成「PIT 隊友或持有 Core v2 租約」，PIT Follow 的 `SetPose(1)` 在持有期間就寫不進去。
6. **繞過守衛的偵測：** 持有期間 `PoseLevel` 被拉高超過 0.05，而守衛沒有擋到任何寫入，表示有人走別的路徑寫姿勢。
   - 記錄 `v2.pose.bypass`，附呼叫端組件的抽樣。
   - 該移動器本局不再看得到 area 26。
   - `adapter.status` 新增 `poseHold` 欄位，寫入第一次持有的結果。開局不做自我測試（不能平白讓 Bot 蹲一下）。
7. **公開 API（RC173）：** 新增唯讀的 `IsPostureHeld(bot)` 與開始、結束事件，讓其他模組知道這段時間不要改姿勢。

### 9. 測試工具

- F12「以蹲姿走 Walk link」（只影響測試 Bot）：把任何一條 Walk link 當成 Crouch link 來走。
  - 沒有低矮通道也能量到：蹲到位的時間、速度、還原、守衛擋下的寫入。
  - 搭配「ORBIT 接管」的測試 Bot，可以提前看到 ORBIT 的互動，不用等 RC173。

### 10. 觀測與離線測試

- 事件 `v2.agent.pose`：要求的姿勢、蹲到位花的時間、`poseLost` 次數、還原結果、被延後的寫入（依來源）。摘要與分析報告新增「Crouch links」一節。
- `link.edges` 的不發佈原因 `crouchRequired` 在這一版之後應該消失；改列在 `CrouchWalk` 的可發佈數量裡。
- 離線測試：
  - `PosturePolicy` 的每一種輸入組合；
  - 守衛的延後與還原順序；
  - area 遮罩與可見範圍（測試 Bot 看得到 26，PIT 與一般 Bot 這一版看不到）；
  - 靜態檢查：Core v2 只有 `MotionDriver` 寫姿勢；零輸入寫入點仍然只有一個。

### 11. 動工前要確認（第一步，讀組件或原始碼）

1. `BotOwner.SetPose` 是不是一定經過 `BotMover.SetPose`。不是的話，守衛要多掛一個點。
2. EFT 把姿勢調高時，自己會不會檢查頭頂（玩家在低矮處站不起來）。會的話，「頭頂淨空才還原」可以簡化。
3. 蹲到位需要多久（決定入口關卡的 1.5 秒夠不夠）。用測試 Bot 實測。
4. PIT 1.1.2 的 Follow 姿勢寫入和 1.1.1 是否相同。
5. SAIN（RC173 之前）：`Pause` 會不會同時停掉姿勢；`PlayerSetPosePatch` 會不會改寫或擋掉 BT 的寫入；有沒有直接寫 `MovementContext.SetPoseLevel`。

### 12. 驗收

- **強制蹲姿模式（一定要做）**
  - 通過 ≥ 20 次，蹲到位 p90 ≤ 1.0 秒。
  - 頭頂淨空時，通過後 1 秒內回到接手前的姿勢：100%。
  - `poseLost` 0 次；`v2.pose.bypass` 0 次。
  - Walk、Drop、Vault／Climb、Jump 的逐條結果不比 RC171g 差。
- **真的蹲姿通道（需要使用者示範至少一處站著過不去的通道）**
  - 示範後 `KeptCrouchPassages` 會列出它和保留原因。
  - 逐條測試 ≥ 10 次，成功率 ≥ 90%（G1）。
  - 在低矮處站起來：0 次。
- **找不到真的蹲姿通道時：** 這一版只用強制蹲姿模式驗收。area 26 維持只給測試 Bot。RC172 的蹲姿項目標成「未驗證」，不擋 RC172。
- PIT 隊友的行為與 KPI 不變（仍由舊核心蹲）。

### 13. 實作說明（2026-11-16，Opus 5.5／high）

和上面規劃不同、或規劃沒寫到的地方：

- **類別：** 蹲姿通道仍然是 `EdgeClass.Walk`，在 `TraversalEdge` 加 `Crouch`、`RequiredPose`、`CrouchDetail`。不新增 EdgeClass，所以 Walk 的 25 處判斷都不用改。
  - 發佈與統計用的類別名稱是 `CrouchWalk`（`link.publish.byClass`）。
  - 類別遮罩多一個 bit（`LinkRules.CrouchClassBit` = 1<<4）。蹲姿 link 要同時有 Walk bit 和這個 bit 才會被選到（`LinkRules.Selectable`）；看得到 area 26 的規則相同（`AreasOfClassMask`），不會發生「看得到但 Agent 不接手、BotMover 站著走過去」。
  - 冷卻多一格（`CooldownSlot` 4）：蹲姿失敗只冷卻蹲姿 link，不影響一般 Walk。
- **頭頂檢查：** 沒有另外做。EFT 的 `MovementContext.SetPoseLevel` 遇到 `CanStandAt` 不允許時本來就不會站起來，所以恢復姿勢時不會把頭撞進天花板。
- **閘門位置：** 車道上第一個學到的點（入口）往回 0.3 m；沒有學到車道時是 staging 往前 1 m 再往回 0.3 m。
- **失敗原因：** `postureNotReached` → `EntryInvalid`（沒有嘗試，仲裁者重新排位）；`postureLost` → `ExecuteStalled`。
- **重試：** 同一條 link 再次 Execute 時，閘門重新判定（恢復期間姿勢可能升高）。
- **速度上限：** 只在 Execute 套用 0.8。Approach 已經蹲著，但不額外限速（EFT 蹲姿本身就慢）。
- **守衛：** `PoseGuard` patch `BotOwner.SetPose`、`BotMover.SetPose`、`BotMover.TargetPose` setter、`BotLay.TryLay`（三個姿勢入口都 patch，因為很小的方法可能被 JIT 內聯）。
  - 擋下的寫入者依組件名稱統計（`v2.agent.summary.posture.refusedBy`）。
  - 守衛沒裝上，或本局偵測到繞過：所有 Bot 都看不到 area 26，強制蹲姿模式也停用。
- **恢復：** `MotionDriver.Release`、`ReleaseAll`、`ReleaseAllExcept` 都先恢復姿勢；租約失效但沒釋放的持有，下一幀由 `MotionDriver.Tick` 恢復。Bot 死亡時只計數（`droppedDead`），不寫入。
- **area 26 檢查：** 程式裡沒有開局檢查 NavMesh 是否用到 26（27～30 也沒有）。RC164 探針在 bigmap 只看到 area 0。之後如果在其他地圖看到原生區域使用 26～30，要補這個檢查。
- **姿勢區候選：** `link.publish.crouch.zoneCandidates` 只計數（平面 NavMesh 已經連通、蹲姿 link 不會被選到的通道）。
- **逐條測試：** 沒有新增 `crouch` 關鍵字。蹲姿 link 算在 `walk` 裡，也可以直接填編號。
- **觀測：** `v2.agent.pose`（hold、reached、notReached、lost、restored）、`v2.pose.bypass`；`v2.agent.crossing／result／failure` 多一個 `posture` 欄位；`v2.agent.summary.posture`；分析報告「RC171h: crouch gait」一節直接列出驗收數字。
- **還沒做：** SAIN／ORBIT 轉接器的 `poseHold` 檢查與 `IsPostureHeld` API（RC173）、姿勢區、PIT 隊友使用 area 26（RC172）。

**模型：** Opus 5.5／high。

---

### RC171i（已完成）：舊版隊友蹲姿由守衛保住、Climb 承諾對應本局示範

**實機根因（Interchange g2，箱型車）**
- 舊版隊友的每次蹲姿 WalkThrough 失敗，都是因為 PoseLevel 停在 1.00 或 0.59／0.67：另一個寫入者把姿勢寫回站姿。舊核心的蹲姿閘門因此一直原地等，直到看門狗判失敗。
- Climb 鏈失敗是因為 gap 鎖定的承諾指向已實證的邊（#4／#3），但本局示範被記成影子候選或同位置的新候選。舊核心因此拒絕 43 次（`automaticProbeRequiresRecordedCommitment`），隊友最後被傳送。

**做法（RC172 之前的過渡；RC172 會由 Core v2 接手）**
- **`MotionDriver.FollowerPosture`：** 沒有租約的「隊友持有」。
  - 舊核心每幀要求蹲下時，由 `HoldFollowerPose` 建立或刷新持有。
  - 持有一直維持到 `FollowerCrouchPose` 不再要求蹲下，之後再寬限 0.5 秒（`PosturePolicy.FollowerKeep`）。
  - 守衛 prefix 同時檢查 Agent 持有和隊友持有。BT 自己的蹲姿寫入會跳過（`FollowerConsistent`），不算擋下。
  - 恢復時用 `FollowerRestore`：被擋下的最後一個值，沒有就站起來。
  - Agent 持有優先。`ReleaseAll`／`ReleaseAllExcept` 不會動到隊友持有，`ResetRaid` 才會清掉。
- **`FollowerCapabilityCommitmentAliasPolicy`：** 承諾的邊本局沒有示範時，在最近 12 筆示範裡找同一次跨越，條件是：
  - 同種類，30 秒內；
  - 是承諾邊的影子候選，或兩端在 1 m、高度差 0.6 m 以內；
  - 還沒被處理過。
  - 找到後承諾改綁該示範，執行的仍然是已實證的邊。
- **觀測：**
  - `v2.follower.pose`：held、restored，帶 `refusedBy`。
  - `capabilityCrouchPostureAcquisition.poseGuarded`／`guardRefusals`。
  - `capabilityCommitmentEpisodeAliased`。
  - 分析報告「RC171i」一節，每一局都會出現。
- **G2：** `FollowerTraversalTestRuntime.cs` 沒有改動；呼叫點在 partial 檔（`FollowerTraversalPhysicalInput`、`FollowerCapabilityCoordinationHost`、`FollowerCapabilityPostureHost`），規則在 pure policy。

**模型：** Opus 5.5／high。

---

## RC172：PIT 隊友切換到 Core v2（實驗開關）

> **設計複審（2026-11-16）：這一節和 `CoreV2-RC172-DesignReview_zh-TW.md` 有出入的地方，以複審文件為準。** 主要修正：
> - 領隊足跡（`TrailRouteSource`）是 PIT 隊友的主要來源，不是後備。隊友的動作有 76% 是跟著玩家剛示範的那一次；已發佈的 link 只接得住三分之一。
> - 由 BT 決定「該過去了」並發出那一段路線。PIT 自己的查詢在 RC172 不看 link（下表「路徑由 PIT 自己算（已包含 link）」作廢）。
> - 不做立刻發佈的候選 link（`BT_CANDIDATE`），也不做 Core v2 自己的示範記錄器；改用暫時 edge 和舊記錄器的讀取橋接。
> - 拆成三段：RC172a（足跡來源，先在測試 Bot 上驗收，不碰 PIT）、RC172b（歸屬切換，可只切一半）、RC172c（Core v2 學習存檔）。

**目的：** 讓使用者的主要體驗（PIT 隊友）改由 Core v2 處理。預設仍是舊核心，由 F12 切換以便對照。

| 項目 | 內容 |
|---|---|
| 新增 | `PitFollowerPolicy`（領隊、指令、戰鬥暫停）。候選 link：玩家示範完成後立刻以 `BT_CANDIDATE` 發布，只有該玩家的隊友看得到。`LeaderTrail` 與 `TrailRouteSource`（端點不在 NavMesh 上的 edge、領隊在 NavMesh 以外時的後備）。v2 自己的示範記錄器（或先橋接舊記錄器的事件）。 |
| 整合 | RC160～RC162 的移動中跟隨：在 v2 之下只負責「強制 PIT 立刻重新評估」；路徑由 PIT 自己算（已包含 link）。8 秒保證改接 v2 的仲裁者。碰撞讓位改用 v2 的入口通道資訊。 |
| 並存 | `CoreSelector`：範圍設為「包含 PIT 隊友」時，舊核心的所有入口跳過這些 Bot。 |
| 事前 | 建議先做一次設計檢查（見總覽的決策點 3）。 |

**RC169f 品質檢驗新增：**
- 候選 link 必須帶著這一次示範的路線，隊友優先走它（等同舊核心的 `moveOnExactCurrentEpisodePhysicalLane`）。
- v2 的示範記錄器以 ≤ 0.5 m 間距保存路線（現有學習檔的 WalkThrough 77 筆中只有 8 筆超過 2 個取樣）。
- 「不比舊核心差」直接使用 G2 的對照表。

**蹲姿（RC171h 規劃新增）：**
- PIT 隊友看得到 area 26。候選 link 帶著示範的姿勢。
- v2 的示範記錄器每個取樣都存 `PoseLevel`；`RequiredPose` 取通道內的最低值。錄製閘門沿用 RC171d～g 的規則（原地蹲、太短、站著過得去都不學）。
- 寫入權限 patch 的 `SetPose`／`SetTargetPose` 判斷式和其他 4 處一起擴充（RC171h 第 8 節規則 5）。
- 後備路線 `TrailRouteSource` 的足跡帶著姿勢。
- G2 對照表新增「蹲姿通道」一列。RC171h 沒有實機驗證過真的蹲姿通道時，這一列標「未驗證」。

**RC171i 實機結論（`20261116-223134-918-Interchange-g2`，設計 RC172 時要用）：**
- 擋下的姿勢寫入者是 **PIT 本身**：舊版隊友 6 次蹲姿持有的 `refusedBy` 都是 `pitFireTeam`；Core v2 測試 Bot 的 `refusedBy` 是 `DrakiaXYZ-BigBrain`。
  - 所以 PIT 隊友切到 Core v2 時，PIT 一定會跟蹲姿持有搶姿勢，守衛必須擋住 PIT 的 SetPose。
  - 6 次持有全部恢復，PIT 隊友全部通過；Core v2 測試 Bot #3／#5／#7 各 3／3，對照表三列都 ok。
- Core v2 還不能走、要由 RC172 的 `TrailRouteSource`／候選 link 補上的兩處（都是中間點不在 NavMesh 上）：
  - **箱型車反方向（側門 → 車尾）：** 舊版 #10（進車廂）+ #11（從車尾出去）。車廂地板不在 NavMesh 上，兩段都發佈不了（`exitOffNavMesh`／`entryOffNavMesh`）。
  - **箱子 Climb + Climb + DropDown：** 第一段 Climb #4 的出口在箱頂，最近的 NavMesh 在 1.33 m 外；第二段 Climb 沒有起點的穩定落點，沒有匯入。
- 舊版 Climb 承諾這局沒有被拒（`automaticProbeRequiresRecordedCommitment` 0），也沒有需要對應的情況（`capabilityCommitmentEpisodeAliased` 0）。

**實機測試方式：** 同一張地圖、同一條路線，各跑一局舊核心與 Core v2（4 隻 Bot、PassThrough OFF）。

**驗收（Core v2 那一局）：**
- 交接文件 1.2 節的全部指標都有數字。
- 卡死 0 次；走錯方向 0 次。
- 自動傳送：每 10 分鐘 ≤ 1 次。
- 其餘指標不比舊核心那一局差；玩家移動中靜止比例、動作後重新移動、排隊等待三項要更好。
- 未達標時不切換預設，列出差距並在下一版修正後重測。

---

## RC173：SAIN、ORBIT 轉接器；QB、LB 驗證；所有非 PIT 的 Bot

> **2026-11-18 RC173b：** Customs 實測（`20261118-201457`）發現 ORBIT 不經過 GoToPoint，而是自己排路徑工作、自己沿路線推 Bot，所以 RC173 的一般 Bot 一次都沒看到 link。RC173b 以形狀尋找 ORBIT 的排程方法與路線狀態，讓該 Bot 的路徑工作看得到 link；Agent 讀 ORBIT 路線接手，交還時推進 ORBIT 的轉角。一般 Bot 也開放蹲姿 link（姿勢守衛、移動暫停、`CrouchHidden` 全局保護）。公開 API、QB／LB stub、LOD、SAIN 戰鬥路線移到 RC173c。

> **2026-11-18 實作狀態：** 範圍 `AllNonPit`、SAIN／ORBIT 暫停轉接器（以形狀尋找掛勾，不寫死版本）、一般 Bot 不傳送與受困隔離、leak 綁定在該 Bot 已完成。公開 API、QB／LB 離線 stub、完整 LOD、轉接器姿勢檢查與敵人追擊移到 RC173b。和下表的差異：一般 Bot 目前看不到 Crouch link（姿勢檢查還沒做，依第 8 節規則隱藏 area 26）；路徑讀取與交還沿用 BotMover（SAIN、ORBIT 自己算的路線不會看到 link）。

| 項目 | 內容 |
|---|---|
| 新增 | SAIN 轉接器、ORBIT 轉接器（讀取路徑、暫停、接回，全部以反射連結，開局驗證每個成員）。QA 專案：以 QB 1.2.0、LB 1.8.0 的原始碼建立 stub，離線驗證 BT 依賴的簽名。`adapter.status` 列出每個轉接器的狀態。 |
| 公開橋接 API | `BotTraversal.Api.TraversalApi`（介面文件第 10 節）：簡易登記、完整登記、唯讀查詢與事件、暫時抑制。附 `docs/Api-ForModAuthors.md` 與一個範例。內建的 SAIN、ORBIT 轉接器也改成透過同一條內部路徑登記，確保 API 真的夠用。 |
| 範圍 | F12「Core v2 範圍」可設為「所有非 PIT 的 Bot」。各類 Bot 的預設政策見架構文件 7.3。 |
| LOD 與效能 | `AgentScheduler` 的分級更新與每幀預算全部啟用。 |
| 蹲姿（RC171h 規劃新增） | 一般 Bot 預設看得到 Crouch link（area 26），F12 可以單獨關閉。SAIN 與 ORBIT 轉接器各自通過姿勢檢查才開放（RC171h 第 8 節）。`adapter.status` 新增 `poseHold`。公開 API 新增 `IsPostureHeld`。前置條件：`v2.stranded` 與受困隔離已經完成。 |

**驗收：**
- 蹲姿：ORBIT 接管與 SAIN 驅動的測試 Bot 各以強制蹲姿模式通過 ≥ 10 次，`v2.pose.bypass` 0 次；交還後 2 秒內姿勢回到該模組要求的值。沒通過的移動器維持隱藏 area 26，並在交付說明標明。
- ORBIT 接管的測試 Bot：> 100m、至少經過 2 條 edge 的路線，10 次中 ≥ 9 次抵達。
- SAIN：開啟「戰鬥中允許」做一次專門測試，轉接器能接手與接回；預設關閉時戰鬥中的 Bot 不受影響。
- QB、LB：離線簽名驗證報告全部通過；模擬模式的測試 Bot 走同樣的路線 ≥ 9/10 抵達。交付說明標明這兩者沒有在實際安裝下測試。
- 20 隻以上合格 Bot 時，BT 每幀耗時 ≤ 1ms（平均），p99 ≤ 2ms。
- 外洩 0 次；ORBIT Ghost 與休眠 Bot 沒有任何 `v2.*` 事件。
- 公開 API：用一個 QA 內的假移動器分別以簡易與完整方式登記，離線測試通過；回呼丟出例外時該登記被停用。
- **敵人追擊（2026-11-17 玩家要求，RC172b2 記入）：** 玩家躲到需要翻越的地方（箱型車後、箱子上）時，追擊的敵方 Bot（SAIN、原生）能沿 link 翻過來，不會停在障礙前。RC172b2 已讓 PIT 隊友在戰鬥中自己的路線看得到 link（`PitOwnPathScope`），RC173 把同樣的做法經轉接器開放給一般 Bot；先在 F12 測試 Bot 上驗收：10 次追擊中 ≥ 8 次翻過來，外洩 0 次。

---

## RC174：自救與泛化 v2

| 項目 | 內容 |
|---|---|
| 新增 | `ObstacleProbe` 與 `ObstacleSignature`；樣板庫（`global.templates.v2.json`，唯讀匯入舊的 `global.traversalprofiles.json`）；`Generalizer`；仲裁階梯的替代樣板與零樣本自救接上實作。信心狀態（假設／候選／已驗證／可信／隔離／停用）與成本連動。NavMesh 指紋改變時的分批重新驗證與自動降級。 |
| 限制 | 零樣本嘗試只由 PIT 隊友與測試 Bot 執行；成功一次只產生候選 edge。 |

**驗收：**
- 強制失敗後進入自救的案例 ≥ 20 次：其中最後不靠傳送完成通過的比例 ≥ 50%。
- PIT 隊友的自動傳送次數不高於 RC172。
- 手動改變 NavMesh 指紋（除錯選項）後：所有 edge 重新驗證完成，沒有發布端點失效的 link。
- 只有原生成功被記為成功（報告列出輔助與傳送的次數，確認沒有被計入）。

---

## RC175：自動發現（實驗）、完整驗收

| 項目 | 內容 |
|---|---|
| 新增 | 掃描器（F12「自動發現（實驗）」，預設關閉）：在玩家周圍尋找符合強樣板的障礙物，記為假設並顯示在疊加層；只由 PIT 隊友在自救或明顯省路時嘗試。 |
| 驗收矩陣 | 地圖：bigmap、Interchange、Sandbox。情境：1 隻與 4 隻 Bot、PassThrough 開與關、正向與反向、中途停下再走、戰鬥中斷、F4 重新集合、Fika host。來源：原生、ORBIT、QB 模擬、LB 模擬、BlackDiv、RUAF、UNTAR，各一條 > 100m 且經過至少 2 條 edge 的路線。 |
| 工具 | 驗收矩陣的批次分析腳本（多局報告彙整成一張表）。這一部分可用 Sonnet 5.5／medium。 |

**驗收：** 交接文件 1.2 節的全部指標在矩陣的每一格都達標，未達標的列出原因與對策。

**實作備註（RC175 完成後補記）：**

- 自動發現先只做到「記錄假設」：放在 F12 測試工具 19（要先開 01），每 0.5 秒量一次，假設不發布、不存、不走。讓 PIT 隊友試用假設，留到實機確認假設的品質之後（RC175a）。
- 驗收矩陣：分析器的 `matrix` 區塊（`.report.json`）＋ `QA/Build-AcceptanceMatrix.py`。log 看不出來的情境（同一條 link 正反向、中途停下再走）列在報告最後，由人工確認。
- Boss 測試 Bot：先記錄生成逾時時 EFT 的 `ActivateBot` 與 BotState，等實機資料再決定怎麼修。

---

## RC176：預設改用 Core v2、舊核心退役計畫

| 項目 | 內容 |
|---|---|
| 條件 | PIT 隊友使用 Core v2 的 KPI 連續 3 局、2 張地圖都不低於舊核心。RC176 起由 `QA/Build-AcceptanceMatrix.py` 的「RC176 default switch gate」自動檢查。 |
| 內容 | F12 預設值改為 Core v2（包含 PIT 隊友）；舊核心保留為可切回的選項。列出舊核心中仍被 v2 使用的部分（傳送、防止拉回 NavMesh 的 patch、控制呼叫點），規劃搬移。 |
| 之後 | 再過 2 個 RC 沒有回報需要切回，才移除舊核心的程式與只屬於它的 QA 套件。移除本身是獨立的 RC。 |
| 實作（2026-11-22） | 預設值已改；搬移清單與順序見 `docs/CoreV2-LegacyRetirement_zh-TW.md`：RC177 輸出、隊友名單、純規則與資料型別；RC178 傳送、PIT 環境、Fika 同步、更新順序；RC179 移動寫入權限與防拉回 patch；RC180 玩家示範的學習。 |

---

## RC176a：私有 link 的 agent type、來回要看方向（實機修正）

| 項目 | 內容 |
|---|---|
| 起因 | RC176 的 bigmap 實機（raid 20261122-213046）：切換條件沒過（卡住 5 次、傳送 6 次），101 條 link 全部 `selfCheckFailed`。 |
| 原因 1 | 另一個 mod 開局換掉了地圖的 NavMesh，新的 NavMesh 不是 agent type 0 烘焙的。link 只接到同一個 agent type 的表面，所以 agent type 0 的 link 全部沒接上。 |
| 修正 1 | `LinkAgentTypePolicy`（純規則）＋`LinkAgentTypes`：這局成功過的 → NavMeshAgent 用的（多的先）→ 設定裡其他的，只試兩端都有表面的，自我檢查有走 link 就留下並記住。只用 Unity 公開 API。 |
| 原因 2 | 「來回」只看位置，同一次短穿越被記兩次（方向相同）也符合，兩筆都被丟掉，隊友改走不通的一般 NavMesh。 |
| 修正 2 | `TrailPolicy.PointsBack`：第二筆方向要相反（餘弦 −0.5 以下）；短於 0.1 m 看不出方向時照舊。 |
| 待查 | 玩家走在 NavMesh 上、一般 NavMesh 卻繞遠路（木板與車頂）。`v2.trail.onMeshDetour` 記下第一個接不起來的位置、各 agent type 的表面與區域成本；確定原因後再做通用修正。 |
| 切換條件 | 原訂「沒過就改回 `None`」。沒過的原因已修正，預設先維持 `All`；RC176a 的 bigmap 還沒過就改回。 |

---

## RC177：舊核心退役第一步（輸出、隊友名單、純規則）

| 項目 | 內容 |
|---|---|
| 起因 | RC176a 的 bigmap 實機（raid 20261122-224327，7.3 分鐘，FumsCustoms 已移除）沒有 BT 錯誤：101 條 link 全部發佈，卡住 0、傳送 0，126 次跨越自然失敗 0。使用者要求撤回只為該 mod 做的修改，並照計畫做 RC177。 |
| 撤回 | RC176a 修正 1（`LinkAgentTypePolicy`、`LinkAgentTypes` 刪除；`PrivateLinkPublisher`、`NavLinkProbe` 回到 RC176，agent type 0）。保留：`TrailPolicy.PointsBack`、`v2.trail.onMeshDetour`（去掉 agent type 表面兩欄）。 |
| 搬移 | 退役計畫第 1、2、8、9、11 項：`V2Log`（Core v2 的 BepInEx log 與 JSONL 事件的唯一入口，一局一個檔，session 本身 RC178 搬）、`PitFollowers`（隊友判斷逐行照抄；傳送緩衝期與 PIT 指令只經過這裡，RC178 換掉）、`WalkPolicy.WallBlocks`、總開關與 PIT 步態事實（照成員名稱，不看版本）。資料型別早已是 Core v2 自己的，只剩 Fika 的 Vault 事件（RC178）。 |
| 驗證 | QA 第 88 節：除了 `V2Log`／`PitFollowers`，Core v2 不再直接用舊核心的 Logger、事件寫入、BossPlayers、設定與純規則；牆判斷 864 組輸入、步態契約 32 種組合與舊核心相同；隊友判斷逐行相同。指向舊位置的結構檢查照規則加註「RC177 migration」。 |
| 沒達標 | 靜止（玩家在動、隊友沒動）最差 4.8 %，扣掉玩家自己傳送的樣本 4.1 %；排隊 p90 3.66 s（WalkThrough #197 出口在 Jump 助跑區，一次放一個）。都是排隊效率。分析器多兩欄（玩家傳送的樣本、扣掉後的 %），驗收矩陣仍用原本的 %。 |
| 切換條件 | RC176a 寫「bigmap 再沒過就改回 `None`」。這局沒過，但沒過的是排隊效率、可靠度是最好的一局，而且沒有舊核心的局可比，所以這版沒改預設，交給使用者決定。 |

---

## RC178：舊核心退役第二步（傳送位置、PIT 環境、Fika 同步、更新順序）

| 項目 | 內容 |
|---|---|
| 起因 | RC177 的 bigmap 實機（raid 20261123-102406，5.5 分鐘，4 個 PIT 隊友全用 Core v2）沒有 BT 錯誤：113 次跨越自然失敗 0，卡住 0、自動傳送 0，101 條 link 全部發佈。RC177 搬過的輸出與步態事實在 log 裡跟 JSONL 一致。照計畫做 RC178。 |
| 決定 | RC177 後切換條件仍是 not met，使用者決定預設維持 `All`（Keep All）。 |
| 搬移 | 退役計畫第 3、6、7、10 項：`SafeSpots`／`SafeSpotPolicy`（找點與檢查，環的幾何是純規則）、`PitEnvironment`（提供者與隊友登記表）、`PitFollowerRecord`／`PitCommand`／`PitMedical`、Fika 橋接檔案搬到 `CoreV2/Api`（類別名稱與命名空間不變）、`BotUpdateHub` 與每幀的隊友掃描。舊核心的 `FollowerEnvironment`／`BossPlayers`／`FollowerMedical`／`BotOwnerUpdateHub`／`FollowerSafeTeleport` 的找點方法改成轉接，舊的紀錄與指令型別改成別名，舊核心的呼叫點都沒改。 |
| 沒搬（有理由） | JSONL session 與黑盒快照（舊核心從幾百處寫同一個檔）、舊核心的生命週期：到移除舊核心。足跡序號：RC180。測試工具讀的防拉回判斷與緩衝期結束時解除 BotMover 暫停（經過舊的寫入權限）：RC179。RC177 文件說 session 在 RC178 搬，已更正。 |
| 驗證 | QA 第 89 節：Core v2 不再直接用這幾項的舊名稱；舊名稱的每個方法都轉給 Core v2；指令 24 個數字、治療判斷 63 組、環的 144 個角度與原本規則相同；Fika 公開介面不變；沒有地圖名稱；`FollowerTraversalTestRuntime.cs` 沒有新增東西。 |
| 沒達標 | 靜止最差 4.0 %（Chris，扣掉玩家傳送也是 4.0 %）；排隊 p90 3.62 s。跟 RC177 一樣是排隊效率。 |
| 進度 | 12 項完成 8 項；剩 RC179（第 4、5 項）、RC180（第 12 項），新增第 13 項（混合模式下詢問舊核心的約 20 處，RC179 先盤點）。之後連續 2 個 RC 沒有切回的回報，再做移除舊核心。 |

---

## RC179：治療中不再被 BT 帶過 link；舊核心退役第三步（移動寫入權限、防拉回 patch）

| 項目 | 內容 |
|---|---|
| 起因 | RC178 的 bigmap 實機（raid 20261123-113711，5.8 分鐘，3 個 PIT 隊友用 Core v2）：94 次跨越全部成功，卡住 0、自動傳送 0，100 條 link 全部發佈，排隊 p90 2.59 s 達標。使用者回報兩件事：一隻 Bot 好像掉出地圖外、PIT 下指令與補血時看起來還在執行 BT。 |
| 掉出地圖 | Knight：PIT 開局前的 `Setup failed for Knight: System.TimeoutException: Follower registration timed out`，沒有成為隊友，BT 沒看到它。不是 BT 的問題。 |
| PIT 指令 | 正在跨越的做完才交還（故意）；排隊的被放掉後，PIT 指令讓它走的路經過同一條 link 又跨一次，這是 RC172b2 的設計（指令走到點時不卡在障礙物前）。不改。 |
| 補血（修正） | Chris 治療時 agent 正看著 BT chase 路線上的 link（Tracking），暫停只結束足跡那一步，交還又等 agent 空下來，所以它邊治療邊走過 #195、排隊 #89。通用規則 `PitFollowerPolicy.HoldEndsAgentWork`：PIT 指令只結束足跡那一步；其他暫停（治療、API 暫停、死亡）結束所有沒在進行中的工作，已在跨越中的照樣做完。`KeepsOwnLinkGrace`：治療一開始就結束自己路線走 link 的 5 秒寬限。 |
| 搬移 | 第 4 項：`MovementWriters`（Core v2 唯一的寫入門）、`MoverWriter`（數字同舊的 `WriterDomain`）、`MovementWriterPolicy.CarryMayWrite`；舊核心的 `LegacyMovementWriterSource` 登記進來，三個已審核控制點各用一次。第 5 項：`MoverPullBackGuard` 的五個 BotMover patch（照名稱找，找不到不攔），`MoverPullBackPolicy.Runs`；舊核心的 `LegacyPullBackSource` 登記進來，`FollowerTraversalTest*Patch` 刪除。 |
| 盤點 | 第 13 項 39 處：A 讓路與 C PIT 相容層 Core v2 的隊友也要用（RC181）；B 足跡與學習把關跟第 12 項一起（RC180）；D 輸出 session 與 E 只給舊核心隊友的分支到移除舊核心。 |
| 驗證 | QA 第 90 節：治療規則與這局的重播；Core v2 不再提到舊的寫入權限、控制點與防拉回規則；寫入者數字、慣性規則 32 種組合與原本相同；兩個實作逐一轉給原本的呼叫；五個目標與錯誤訊息不變。 |
| 進度 | 12 項完成 10 項；剩 RC180（第 12 項 + 13B）、RC181（13A、13C）。RC181 後連續 2 個 RC 沒有切回的回報，再移除舊核心（最快 RC184）。 |

## RC180：PIT Fireteam 改成非必要；落後的隊友不再繞遠路追一步 Climb；治療卡住後不再整局不 Traversal

| 項目 | 內容 |
|---|---|
| 起因 | 使用者 2026-11-23 的新目標：PIT Fireteam 不是必要條件，沒裝 PIT 時其他 Bot 一樣要能學習、發佈與使用 link。新示範沒有隊友時怎麼證明，選了「試用 link」（RC181）。原本 RC180 的第 12 項與 13 B 移到 RC182，13 A、13 C 移到 RC183。同時根據 RC179 的 bigmap 實機（raid 20261123-214610，5.2 分鐘，3 個 PIT 隊友用 Core v2，Fika 主機）：28 次跨越全部成功、卡住 0、自動傳送 0，102 條 link 全部發佈，排隊 p90 1.85 s。使用者回報：一開始的 Climb 有 Bot 繞遠路；受傷的 Bot 補血時動畫卡住，之後所有 Traversal 都不執行；PIT 1.1.3 的影響。 |
| 沒有 PIT 時卡在哪裡 | `BotTraversalPlugin.Update` 在 `followers.Count==0` 時 return，3 秒沒有隊友就結束這一局，所以舊錄製器、JSONL、Core v2 的發佈與所有代理都不跑；`FollowerCapabilityFollowGaitHost` 直接用 BigBrain 的 `CustomLogic`，專案參照 `DrakiaXYZ-BigBrain.dll`；新示範的證明只來自隊友（RC181）；F12 文字說需要 PIT 隊友。已經沒問題的：PIT 是軟相依、成員照名稱找、Core v2 在 0 隊友時可以 tick。 |
| 這一局（修正） | `CoreV2/Host/RaidLifecycle.cs`：純規則 `RaidLifecyclePolicy.Runs`／`Starts`／`EndReason`／`HostOrSingle`。玩家活著、Traversal 開著、Fika 主機或沒裝 Fika 就開始；`worldGone`、`traversalDisabled`、`fikaClient` 結束；換地圖開始新的一局。`noFollowersSustained` 拿掉。Fika 的 `IsServer` 照名稱讀，每 5 秒一次。 |
| BigBrain（修正） | `FollowerCapabilityFollowGaitHost` 照基底型別名稱判斷是不是 BigBrain 的 logic，Bot 照 `BotOwner` 屬性或欄位找；四個 patch 方法收 `object __instance`。專案拿掉 BigBrain 參照，QA 讀建好的 DLL，確認不參照 BigBrain、PIT、SAIN、ORBIT、Fika、QuestingBots、LootingBots、ABPS。 |
| 繞遠路（修正） | Chris 的足跡游標落後 50 個點（之前抄近路切過玩家繞的一段），從游標量 54.6 m，平地 44.2 m 比較短，就交回 PIT 一般跟隨，繞了 44 m；實際離這一步起點 8.6 m。通用規則 `TrailPolicy.TrailWay`：取「從游標量」與「身體用 NavMesh 走到這一步的起點再加上之後的足跡」（`TrailHost.ViaStep`，路不完整算無限長）較短的。重播：17.5 m，不再交回；真的比較短的平地路（13.7 對 19.3 m）照樣走平地。summary 多 `viaStepChecks`／`viaStepShorter`。 |
| 治療卡住（修正） | Chris 雙腿中彈，治療 mod 的急救每次失敗（LogOutput 24 次 `Failed to set in hands med item`），手上一直是醫療控制器；BT 從 189 s 到結束都當它治療中，PIT 帶著它跑了 100 m 以上。動畫卡住不是 BT 造成的。通用規則 `PitFollowerPolicy.MedicalStale`：醫療控制器在手上 12 s 以上、而且身體離開始的位置 3 m 以上，就不再當作治療中（`PitTrailDriver.MedicalHolds`，記一次 `v2.pit.medicalStale`）。站著治療多久都算；手上不是醫療控制器就重新計算。 |
| PIT 1.1.3 | 比對 1.1.2／1.1.3 原始碼：只改隊友生成（不再 8 秒逾時，RC179 那局 Knight 的登記逾時就是這個）與手勢選單的位置。BT 用到的成員都沒變，不用改。 |
| 驗證 | QA 第 91 節：這一局的 32 種組合與模擬幾幀、plugin 的接線；DLL 不參照其他 mod；gait 的四個 patch 方法；F12 文字；`MedicalStale` 的邊界與 1 Hz 重播；`TrailWay`／`ShouldSkip` 用這局的數字；規則程式沒有地圖或地點名稱；舊 runtime 沒有新的功能。 |
| 進度 | 退役 12 項完成 10 項；PIT 非必要完成基礎。剩 RC181 試用 link、RC182（第 12 項 + 13 B）、RC183（13 A、13 C）。RC183 後連續 2 個 RC 沒有切回的回報，再移除舊核心（最快 RC186）。 |

## RC181：開局等遊戲開始、NavMesh 穩定才驗證；補血後自己的 AI 拒絕時保留這一步；試用 link

| 項目 | 內容 |
|---|---|
| 起因 | raid 20261123-225612 bigmap（RC180，PIT 1.1.3，4 隻隊友，Fika 主機）：使用者回報補血後 Bot 沒有繼續用 link 跟過來而是繞遠路；分析時另外發現 82 條 link 全部 `selfCheckFailed`，0 條發佈。然後接著做原本的 RC181（試用 link）。 |
| 0 條 link（修正） | RC180 讓這一局在玩家一活著就開始，遊戲本身還沒開始、NavMesh 還沒載完（指紋 241735 頂點；上一局 280753），驗證器對著不完整的 NavMesh 檢查（37 條端點不在 NavMesh 上、3 條重新對齊、7 條降級），發佈的自我檢查全部失敗。`RaidLifecyclePolicy.Starts` 多一個 `gameStarted`（`RaidLifecycle.GameStarted` 每 0.5 s 讀 `Singleton<AbstractGame>.Instance.Status`，讀不到當作已開始）；`CoreV2Host` 第一次掃描代理後進 `Settling`，每 3 s `NavMeshWatch.Retake` 重讀指紋，兩次一樣（`NavMeshSettle` = settled）才驗證，30 s 還在變就照當下驗證。log `v2.navmesh` phase `settle`。 |
| 補血後繞遠路（修正） | Chris 347.6 s 治療、359.6 s `medicalStale` 結束（12 s、4.9 m）；該走的足跡步驟在 359.6 s 與 361.1 s 被代理拒絕，原因都是自己的 AI 還在控制（`ownAiAssignRefused` 0 → 6），兩次機會用完、放棄，PIT 一般跟隨走 233 m（足跡 46 m）。Knight 472.4 s 一樣。代理拒絕時記原因（`TraversalAgent.LastAssignRefusal`、`AgentHost.AssignRefusalOf`）；`PitFollowerPolicy.RefusalWaits`：只有 `ownAi` 這個原因，這一步保留最多 20 s，不算嘗試次數。log `v2.pit.ownAiWait`（start 記 logic 名稱；end 記 taken／givenUp／hold／released），`v2.trail.summary` 多 `ownAiWaits`。 |
| 試用 link | `Knowledge/TrialLinkPolicy.cs`（純規則）、`Host/TrialLinks.cs`。`PublishPolicy.Eligibility`：證明 = 這個版本的證明 + 舊版本的成功跨越（`PriorCrossed`）；低於該類最低次數時，救援邊仍是 `tooFewNativeSuccesses`，累積失敗（舊核心 + ledger 所有沒成功的嘗試）2 次是 `trialFailedTwice`，其他標成 `Trial` 照常發佈。`TraversalAgent.NoteOutcome` 後 `TrialLinks.NoteOutcome`：試用 link 跨失敗或只跨一半 → `PrivateLinkPublisher.Withdraw` 只拿掉這一條（`link.revoke` scope `one`），記 `v2.trial`。`link.publish` 多 `trial`，每條邊的報告多 `trial`、`prior`。 |
| 跟計畫不一樣的地方 | 試用 link 跟正式 link 用同一個 NavMesh 區域，所以 PIT 隊友也會走（計畫是只給一般 Bot）；失敗一樣會拿掉。F12「07」沒有 PIT 時的預設維持 `AllNonPit`。 |
| 留下的影響 | 這一局把不完整的指紋寫進 `bigmap.navmesh.json`，3 條邊被重新對齊或降級；下一局完整的 NavMesh 會被當成改變、重新驗證，被降級的要重新證明。資料檔不用改。 |
| 驗證 | QA 第 92 節：`Starts` 16 種組合、`GameStarted`、`NavMeshSettle` 與這局的重播（241735 → 280753 在 6 s 穩定、一直變在 30 s 用當下）；plugin、`Settling` 與 `Retake` 的接線；`RefusalWaits` 的邊界與 Chris 的重播；`TrialLinkPolicy`、`FromLedger`；合成邊的把關（試用、一次失敗、兩次失敗、救援、舊版本的證明轉正式、停用的邊）；`TrialLinks.Attach`；ledger、host、outcome、`Withdraw` 的接線；規則程式沒有地圖名稱；舊 runtime 沒有新東西。RC172a、RC172c、RC173w、RC175b、RC180 的舊檢查照規則加 RC181 migration。 |
| 進度 | 退役 12 項完成 10 項；PIT 非必要：RC180 基礎與 RC181 試用 link 完成（還沒實測沒有 PIT 的一局）。剩 RC182（第 12 項 + 13 B）、RC183（13 A、13 C）。RC183 後連續 2 個 RC 沒有切回的回報，再移除舊核心（最快 RC186）。 |

## RC182：示範的當下就發佈；Core v2 自己記下玩家的示範（第 12 項）；舊核心 runtime 只在這一局裡跑

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）：RC181 有 PIT 與沒有 PIT 各一局都正常；問示範的 link 是不是要到下一局才發佈給一般 Bot、能不能示範的當下就發佈。然後接著做 RC182。 |
| 實測（有 PIT） | raid 20261124-101708 bigmap，7.4 分鐘，4 隻隊友：132 條 link 發佈（自我檢查失敗 0，試用 28），NavMesh 3 s 穩定；102 次跨越全部成功（試用 link 5 次）；卡住 0、看門狗 0；Chris 466 s 被自己的 AI（`CombatRunToCoverAction`）拒絕，RC181 的等待 7.9 s 後交給代理並跨過；排隊 p90 4.61 s 沒達標；靜止 Chris 5.7 %（大多是 450～459 s 治療中）。 |
| 實測（沒有 PIT） | raid 20261124-103519，2.5 分鐘：這一局照常開始，132 條發佈（試用 26）；F12 測試 Bot 跟隨跨越 7 次全部成功，candidates 89 → 92；一般 Bot 沒有走到 link 附近。 |
| 兩局都多一個 30 s 的 JSONL（修正） | `-g2`：舊核心 runtime 每幀都 tick，它的自我修復在玩家活著、遊戲還沒開始時開了一局自己的，RC181 的遊戲開始規則再開真正的一局時用 `newRaid` 結束它。plugin 改成 `if(active)FollowerTraversalTestRuntime.TickMainThread();`。 |
| 示範當下發佈 | `Host/LiveDemonstrations.cs` 與純規則 `Knowledge/LiveDemoPolicy.cs`：`CoreV2Host` 在 Running 時每秒讀一次玩家的示範（足跡的 episode），登記 3 s 後讀（`held` 不發佈，15 s 沒紀錄 `noRecord`）；`TrailEdges.FromEpisode` 取兩端，已有同一處發佈的 link 就跳過（`alreadyPublished`）；`CandidateBook.LinkOf` → `CandidateStore.NoteDemonstration` → `LegacyLearningImporter.ImportRoot` → `EdgeValidator.Validate` → `PrivateLinkPublisher.TryPublish`。編號 800001 起，一局最多 60 條；證明不夠所以是試用 link，失敗就拿掉。log `v2.demo.live`、`v2.demo.summary`。 |
| 第 12 項 | `CandidateBook` 多一個結果 `demonstrated`：建立 candidate 或再記一次，不算證明（檔案多 `Demonstrated`，舊檔讀成 0）。下一局不需要 `Data/Learning` 也從這裡匯入成試用 link。 |
| 計畫調整 | 第 13 項 B 群（玩家足跡與示範的偵測、原生參數、學習把關的保留）在舊核心 runtime 有 4 個登記點，要整組換，另排 RC184；移除舊核心最快 RC187。 |
| 驗證 | QA 第 93 節：`LiveDemoPolicy`（讀取時機、上限、編號範圍不跟 leg chain／足跡／救援／lane 重疊、key）與 1 Hz 重播；`demonstrated` 的建立、再記、存檔來回、舊檔、下一局匯入成試用 link、之後的跨越算證明；host、store、plugin 的接線；舊 runtime 沒有新東西；新程式沒有地圖名稱。 |
| 進度 | 第 12 項的寫入完成；剩 RC183（13 A、13 C）、RC184（13 B 與第 12 項的擷取）。RC184 後連續 2 個 RC 沒有切回的回報，再移除舊核心（最快 RC187）。 |

## RC183：示範的「爬上去再跳下」當下合成一條 link；舊核心學習器已滿

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）：「Tagilla（F12 測試 Bot）還是只走舊的 link，沒有走我剛示範的。」要求完整分析後決定修復，或修復後接著做 RC183。 |
| 實測 | raid 20261124-114345 bigmap，3.8 分鐘，沒有隊友，1 隻 F12 測試 Bot（bossTagilla）：133 條 link 發佈（試用 27）；測試 Bot 5 個目標全部到達，跨 Climb #35 兩次、#26 一次，全部成功。 |
| 原因 1：DLL 還是 RC181 | session.header 是 1.0.1+RC181.SPT416（SHA `3C02B52E…`，11-23 23:21），RC182 的當下發佈沒有執行；也還有 30 s 的 `-g2` JSONL。 |
| 原因 2：舊核心學習器已滿 | 每次示範都記 `capabilityLearningCapacityDeferred`（294 筆 > 上限 256，剩下的都受保護，`persistentLearningChanged:false`），結束時存檔仍是 294 筆：示範沒有寫進 `Data/Learning`，下一局也不會發佈。從 11-22 起每一局 bigmap 都是這樣。RC182 起 Core v2 自己記錄示範（candidates `demonstrated`），不受這個上限影響。 |
| 原因 3：「爬上去再跳下」要合成 | 3 次示範都是爬上約 1.2 m 的牆再跳下，牆頂不在 NavMesh 上。第 2 次的 Climb 終點在牆頂（`exitOffNavMesh`），跳下起點也在牆頂（`entryOffNavMesh`），單獨都不能發佈；開局的 leg chain（RC175a）才會合成一條，所以 RC182 也要等下一局。 |
| 修正 | `LiveDemonstrations`：沒通過驗證的示範留著當腿（一局最多 60 條）；每來一條就 `LegChainPolicy.Build`，新的 chain 用 `CoreV2Host.ReadyLegChain`（從 `BuildLegChains` 抽出，開局與當下共用：驗證、每條腿的起跑與落地點、`chainLeg`）準備好，馬上 `TryPublish`（試用）。同一處已發佈的不重複。log：`v2.demo.live` 的 `chain`／`legs`，`v2.demo.summary` 的 `chains`／`legsKept`。分析器 RC183 段落：學習器已滿、DLL 比 RC182 舊、當下的 chain。 |
| 計畫調整 | 第 13 項 A、C 群 → RC184；B 群與第 12 項的擷取 → RC185；移除舊核心最快 RC188。 |
| 驗證 | QA 第 94 節：這一局的 Climb + 跳下合成一條從地面到地面的試用 link；只有其中一條時不合成；腿的上限；`Handle`／`PublishChains`／`ReadyLegChain` 的接線與順序；每局清空；文件；舊 runtime 沒有新東西；新程式沒有地圖名稱。RC175a／RC175b／RC182 的 3 個 pin 以「RC183 migration」註記改寫。 |
| 進度 | 剩 RC184（13 A、13 C）、RC185（13 B 與第 12 項的擷取）。RC185 後連續 2 個 RC 沒有切回的回報，再移除舊核心（最快 RC188）。 |

## RC184：學習器停用的跳下也能接成 chain；局末總結；Core v2 自己的讓路判斷與 PIT 相容層

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）：「看起來都正常」，要求完整分析後看看有沒有問題，然後接著做 RC184。 |
| 實測 | raid 20261124-130754 bigmap，6.8 分鐘，RC183，PIT 1.1.3 有裝但沒帶隊友，1 隻 F12 測試 Bot：133 條 link 發佈（試用 29），NavMesh 3 秒穩定，只有一個 JSONL。14 條示範全部當下讀到；Vault #800006、#800008 當下發佈，測試 Bot 都跨過（`v2.trial` crossed）。LogOutput.log 沒有 BT 錯誤。 |
| 問題 1：當下的 leg chain 0 條 | 3 次爬上箱頂再跳下：Climb 因終點在箱頂被拒（預期），但接著的跳下都是 `held`。舊核心的學習器在跳下的頂端不在 NavMesh 上時把它設成 `Disabled`，而 `LeaderEpisodeHeld` 把 Disabled 也當擱置；這正是它能當第二條腿的原因。 |
| 問題 2：這一局的示範總結全是 0 | 局末的 `v2.demo.summary` 寫在 `CoreV2Host.Shutdown`，那時診斷檔已經關了；檔案裡只剩開局的兩筆 0。 |
| 其他 | 1 條 Vault `selfCheckFailed`：同一處反方向是 `nativeAlreadyConnected`（5.9 m ≤ 5.9 m），剛好在原生路長度的邊界上，不是錯誤。舊核心學習器仍滿（7 次）。 |
| 修正 | `LeaderEpisodeHoldReason`（`audit`／`disproof`／`disabled`）；`LiveDemonstrations` 把 `disabled` 當腿讀進來，不單獨發佈（`legOnly`），`audit`／`disproof` 照舊 `held`；`v2.demo.live` 的 `hold`、`v2.demo.summary` 的 `legOnly`。`CoreV2Host.DemoSummary` 在 `OnDiagnosticsStopping` 也寫一次。 |
| 13 A | `YieldReadiness`／`YieldReadinessPolicy`：Core v2 的隊友由 Core v2 自己回答可不可以讓路、路權、恢復鎖、通道（照舊的順序，拿掉只屬於舊核心隊友的條件；通道是 agent 手上那條 link 的範圍）。舊核心管的隊友（F12「11」None／EveryOther）仍問舊核心。`v2.agent.summary` 的 `rc184` 記兩邊各回答幾次。 |
| 13 C | `PitContract`／`PitContractPolicy`：用 BepInEx plugin id 找 PIT，成員用名稱找，版本只寫 log；PIT 指令讀取、F4 掛勾與放開補送、F4 診斷、跟隨路徑的堆疊檢查都在 Core v2。`LegacyPITCompatibility` 只留 V475 交接並通知 Core v2，其他轉給 `PitContract`。 |
| 驗證 | QA 第 95 節：擱置原因與 `legOnly`、這一局的 Climb + 停用的跳下合成一條 chain、局末總結的接線、讓路規則（每個原因、Hold、空中寬限、路權、通道）、YieldController 只問 `YieldReadiness`、PIT 契約（狀態、指令、plugin id、跟隨型別、V475 才能接管、沒有版本字串與 assembly 名稱）、舊的轉接、Core v2 沒有任何地方再問舊 PIT 層或舊讓路橋、文件、沒有地圖名稱。舊 pin 以「RC184 migration」改寫：RC169 7 處、CorridorIntegrity 6 處。 |
| 進度 | 第 13 項 A、C 群完成。剩 RC185（13 B 與第 12 項的擷取）。RC185 後連續 2 個 RC 沒有切回的回報，再移除舊核心（最快 RC188）。 |

## RC185：Core v2 自己記錄玩家的足跡與示範；死掉的隊友不再問舊核心讓路

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）附上 raid 20261124-144058 的 log 與資料檔，要求完整分析後看看有沒有問題，然後接著做 RC185。 |
| 實測 | raid 20261124-144058 bigmap，4.4 分鐘，RC184，PIT 1.1.3 帶 4 隻隊友，Fika 主機：135 條 link 發佈；隊友在 link 上 21 次跨越全部成功，卡住 0、看門狗傳送 0。7 條示範當下讀到，3 條當下發佈成試用 link（#800001 WalkThrough、#800002 Vault、#800005 Climb + 停用的跳下合成的 chain）。讓路由 Core v2 回答 16610 次；PIT 契約 `active`，F4 集合 4 次。局末的 `v2.demo.summary` 有寫進檔案。LogOutput.log 沒有 BT 錯誤。 |
| 問題 1：舊核心被問了 1 次讓路 | `YieldReadiness.Own` 用 `CoreSelector.IsV2(bot)`；PIT 隊友死掉後不在 Core v2 的名單裡，就改問舊核心。答案沒錯，但舊核心移除後會斷。修正：`!PitFollowers.LegacyManages(bot)`，舊核心沒在管的 Bot 一律由 Core v2 回答。 |
| 問題 2：0.54 m 的回退 | 一次從 LeadIn 階段開始的 Vault 照設計走回助跑起點。分析器跟 Jump 的助跑一樣另外計（`leadInWalkBacks`），不算回退。 |
| 其他 | Follow KPI 最高 9.7%、開局約 500 ms 的一幀：長期已知、已接受。舊核心學習器仍滿（3 次），Core v2 的 candidates 照常記下。 |
| 13 B：記錄器 | `LeaderRecorder` 每幀讀玩家的 `CurrentStateName`（不掛勾、不看版本），照舊學習器的規則記足跡點；一幀超過 6 m 當成傳送。偵測 Vault／Climb（ClimbOver／ClimbUp）、Jump、DropDown、WalkThrough（含蹲姿段），依序看合不合理、NavMesh 走不走得到、學習把關。Vault 的原生參數讀遊戲自己的 vault API（try/catch），障礙物用 raycast 量。登記 chain（2.25 s、5.5 m）、錨點、站穩（1.5 s；Climb 與上跳 0.55 m 以上 2.25 s）、`Disabled`。記錄欄位跟舊學習器一樣。純規則在 `CapturePolicy`，數值跟舊學習器相同。 |
| 13 B：入口與切換 | `LeaderCapture` 是 Core v2 讀示範的唯一入口；TrailHost、LiveDemonstrations、PitTrailDriver、測試 Bot 都改讀它。F12「13 示範擷取」：`CoreV2`（預設）或 `Legacy`（舊學習器，跟 RC184 一樣），每局開始時讀。`v2.capture.parity`：舊學習器還在時每條示範 4 秒後比對（matched／coreOnly／legacyOnly）。 |
| 13 B：學習把關 | 開局同一份 `nativeproven.json` 只讀一次，匯入與把關共用（`recordsFrom`）。擱置由 Core v2 用位置記（`HoldAt`：DropDown `audit`、WalkThrough `disproof`）。舊核心自己的隊友要的擱置經過 `LearningHolds`。轉接器 `LegacyLeaderSource`、`LegacyLearningHoldSource` 在 `src/Core`，plugin 註冊。 |
| 驗證 | QA 第 96 節：規則與舊學習器的常數一致、Core v2 沒有檔案再叫第 13 項 B 群的方法、各讀取點與轉接器、plugin 的註冊與每幀呼叫、F12（英文說明）、匯入與把關、記錄欄位、讓路的修正、分析器、文件、沒有地圖名稱。舊 pin 以「RC185 migration」改寫：RC169 6 處與舊核心呼叫點的普查、Test-Ingress 版本 2 處。 |
| 進度 | 第 13 項 A、B、C 群完成，第 2 節 12 項完成 11 項（第 10 項剩下的部分在移除時處理）。RC186、RC187 是觀察期；連續 2 個 RC 沒有切回（F12「11」或「13」）的回報，再移除舊核心（最快 RC188）。 |

## RC186：玩家穿過已知的 Walk link 也算示範；chain 頭只在玩家留著時成立

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）附上 raid 20261124-163528 的 log 與資料檔：雙木板的 WalkThrough 某一個方向隊友會繞遠路到入口才走；小門的 WalkThrough 兩個方向隊友都不走，但 Tagilla 會正常走。要求完整分析後決定先修或修完再繼續。RC185 已完成，所以修正就是 RC186。 |
| 實測 | raid 20261124-163528 bigmap，10.9 分鐘，RC185，PIT 帶 4 隻隊友，Fika 主機：Follow KPI 1.2～2.3%，卡住 0。Core v2 記了 20 條示範、舊學習器 74 條；parity matched 19、Core v2 only 1、legacy only 41（WalkThrough 37、PhysicalCorridor 3、DropDown 1）。3 條示範當下發佈成試用 link。讓路由 Core v2 回答 31446 次，舊核心 0 次。 |
| 問題 1：小門 | 小門兩邊都在 NavMesh 上，穿過只有 0.4 m，不會開始新的 walk 示範。舊學習器把每次穿過登記成已知 WalkThrough 的路線事實（約 8 次），RC185 的記錄器沒有這部分，所以隊友的足跡上沒有欠著的步驟，只能繞一般 NavMesh（`v2.trail.onMeshDetour`：97 m 對 0.4 m）。Tagilla 是一般 Bot，直接用已發佈的 link，不受影響。 |
| 問題 2：雙木板 | 354 s 玩家走上木板（episode 8）；90 個足跡點前玩家才走下來（episode 7），終點剛好在 episode 8 的起點。`ChainHead` 只看位置相接，把 episode 7 當成 chain 頭，隊友繞約 60 m 到上面再走下來（#199）。 |
| 修正 1 | `LeaderRecorder.KnownWalk`：沒有其他示範進行時，檢查玩家是不是剛穿過 Core v2 已發佈、啟用、不是腿 chain 的 WalkThrough。兩個方向；先用 link 兩端再用原始兩端。規則 `CapturePolicy.KnownCrossing`，數字沿用舊學習器（入口 1.55 m、出口 1.85 m、反方向對調、超過出口 0.45 m、離線 1.25 m、高差 0.85 m、0.7 s）。通過 `Intake`，登記在 link 自己的兩端；事件多 `known`、`knownWay`，局末總結多 `known`。 |
| 修正 2 | `TrailPolicy.LeftBetween`：兩步之間有足跡點在一般 NavMesh 上、著地、離兩步都超過 2 m，或者那段足跡已經不在，前一步就不是 chain 頭。`TrailHost` 把足跡傳給 `ChainHead`。箱子上的兩次 Climb 照舊相連。 |
| 修正 3 | `LeaderCapture` 的 parity：舊的 PhysicalCorridor（舊核心的隊友自己補的）另外計 `legacyBackfill`；同一類、5 s 內、有一端 1.5 m 內的舊紀錄算 `covered`。分析器新增 RC186 一節。 |
| 驗證 | QA 第 97 節：用這一局小門 #162 的兩端測兩個方向的穿越與各個門檻、只配 WalkThrough；用木板 episode 7／8 測離開過就沒有 chain 頭、留著或沒有足跡就照舊；箱子照舊；parity 的 backfill 與 covered；記錄器、parity、TrailHost 的程式碼；分析器、文件、沒有地圖名稱。舊 pin 以「RC186 migration」改寫：TrailHost 的 chain 頭 1 處、Test-Ingress 版本 2 處。 |
| 進度 | 小門的問題用 F12「13」切回 `Legacy` 就不會發生，算是需要切回的回報，所以觀察期重新計：RC187、RC188 觀察，最快 RC189 移除舊核心。 |

## RC187：落地不到 0.55 m 的已知 drop link 也算跨越；跳下的上限 3.5 m

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）附上 raid 20261124-181020 的 log 與資料檔：小門跟雙木板看起來正常，橋旁 WT + Dropdown 變成不執行。要求完整分析後決定先修或修完再繼續做 RC187。修正就是 RC187。 |
| 實測 | raid 20261124-181020 bigmap，6.9 分鐘，RC186，PIT 帶 4 隻隊友，Fika 主機：RC186 的已知 WalkThrough 記到 5 次（小門 #162 兩個方向、#164、#157、#307），chain 頭 0 次；parity matched 16、Core v2 only 1、legacy only 19、covered 5、backfill 2。Follow KPI 1.9～2.9%。 |
| 問題 | 橋旁：玩家從橋上踩到低 0.549 m 的平台（不到 0.55 m，`notADrop`），走到底再跳下 3.02～3.2 m（超過 3.0 m，`implausible`），3 次都沒記到；三次都有隊友繞一般 NavMesh（約 60 m）。舊學習器把那一步記成已知 DropDown 的跨越（V417），超過 3.0 m 的跳下合併進 walk，所以以前會走。那裡的 link（#231、#251、#252）一直沒有發佈（端點不在 NavMesh 上），隊友一直是靠示範做成的臨時 link。 |
| 修正 1 | `LeaderRecorder.KnownDrop`：落地低 0.08～0.55 m、兩端跟 Core v2 匯入的某條 DropDown（啟用、不是腿 chain、本身低 0.08～3.5 m，包括沒發佈的）同方向、都在 0.85 m／高差 1.25 m 內，而且一般 NavMesh 走不到，就記成那條 link 的跨越。已發佈的登記在 link 的兩端，沒發佈的登記在玩家自己的兩端。規則在 `CapturePolicy.KnownDropCandidate`／`KnownDropLink`／`SameDropPortal`。 |
| 修正 2 | `CapturePolicy.DropMaxDrop` 3.0 → 3.5 m。Bot 跨過 store 裡 3.2 m 的 DropDown 與往下 3.6 m 的 Walk 都沒有失敗；Drop 執行器本身沒有高度上限。 |
| 驗證 | QA 第 98 節：這一局的三次跳下（3.03／3.20／3.02 m）都算、3.6 m 與原地掉落不算；踩到平台那一步（0.549 m）是候選；#251 的原始兩端比對成立，反方向、端點差 1 m、高差 1.3 m 都不成立；`UpdateDrop`／`KnownDrop` 的程式碼；分析器、文件、沒有地圖名稱。舊 pin 以「RC187 migration」改寫：跳下高度 1 處、Test-Ingress 版本 2 處。 |
| 進度 | 這個問題用 F12「13」切回 `Legacy` 就不會發生，觀察期再重新計：RC188、RC189 觀察，最快 RC190 移除舊核心。 |

## RC188：示範用「在空中的時間」判斷，不用大小的窗；腿 chain 不代替其中一步

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）附上 raid 20261124-211634 的 log 與資料檔：小門 WT、雙木板 WT、橋旁 WT + DropDown 都正常；水管的 Climb + DropDown 隊友有時往後跳下。問所有動作是不是都像 DropDown 一樣有限制，希望玩家示範成功的都盡量學、盡量執行，只避免示範失敗與不必要的；只放寬條件以後是不是還會遇到。要求完整分析後繼續做 RC188。 |
| 實測 | raid 20261124-211634 bigmap，7 分鐘，RC187。水管：episode 4 Climb (573.61, 1.33, -34.71) → (573.46, 2.05, -35.44)，episode 5 DropDown (573.37, 1.95, -35.92) → (573.17, 1.08, -36.97)。139.5 s 起 `v2.trail.sameWay` 用腿 chain #700001（Climb + DropDown，native 38）代替 episode 5，入口差 0.9 m、出口差 0.6 m。這一局 5 次 `implausible` 的 DropDown 都是傳送的落地（水平 0 m）。 |
| 問題 1：水管 | 腿 chain 的入口是第一條腿的起點，在水管前面的地上。已經爬上水管的隊友（Knight、Leon、Ghost）回到 0.9 m 後面的入口：往回跳下、再爬一次；Ghost 卡住被傳送。 |
| 問題 2：大小的窗 | RC185 起的記錄器照抄舊學習器的數字：Jump 最遠 5.5 m（往下 8.5 m）、DropDown 最高 3.5 m、最遠 3.25 m、至少低 0.55 m、WalkThrough 至少 0.85 m。這些不是「成功與否」，只放寬就一定還有下一個剛好超過的地方。 |
| 修正 1 | `CapturePolicy`：Jump／DropDown 只拒絕失敗（逾時、走不到、傳送、取消、跳得比 1.35 m 高）、不需要（一般 NavMesh 走得到、學習把關）、沒有移動（`notADrop`／`inPlace`／`tooShort`／`notAJump`）。走不到用物理判斷：在空中 t 秒，水平最多 8·t + 1 m，往下最多 1.25 ×（½·9.81·t²）+ 1 m（`AirReach`／`MaxAirPlanar`／`MaxFall`）。原因用名稱記（`JumpRefusal`／`DropRefusal`）。 |
| 修正 2 | 太小的也看需要：0.15～0.55 m 的落差在空中 0.16 s 以上、一般 NavMesh 走不到就記（`SmallDrop`，rule `smallDrop`）；不到 0.85 m 的 WalkThrough 一般 NavMesh 走不到它的兩端就記（`WalkKept(crouch, direct, needed)`，rule `shortWalk`）；超過舊的 3 m 的跳下記 `longDrop`。`KnownDropCandidate`／`KnownDropLink` 也不再有上限。 |
| 修正 3 | 範圍一致：`PublishPolicy.SpanPlausible(class, planar, dy, captured)`，Core v2 自己記錄的示範（`TrailEpisode.Captured`）的 Drop／Jump 用同一個物理範圍（`AirSpan`），Walk 最長 25 m；TraversalGraph 的發佈與 `TrailEdges.Eligibility` 都用它。舊核心的紀錄照舊。 |
| 修正 4 | `TrailEdges.StandIn`：同方向的 link 只有在不是腿 chain、入口不在示範入口後面超過 0.5 m（`StartsBehind`）時才代替；`TrailHost` 的代替改用它。`NoteRouteCrossed` 照舊用 `SameWay`。 |
| 修正 5 | 記錄器的 `v2.capture.episode` 帶 `rule`，局末總結多 `kept`（smallDrops／shortWalks／longDrops）。分析器新增 RC188 一節：拒絕依意義分組、大小的窗被拒的次數、rule、腿 chain 的代替。 |
| 還留著的限制 | 示範失敗、不需要、沒有移動；執行的安全檢查（Vault 參數、單獨一條腿的出口不在 NavMesh 上、`stagingBlocked`／`settleBlocked`、學習把關）。高的跳下現在也會學，隊友可能跟玩家一樣受摔傷。 |
| 驗證 | QA 第 99 節：水管 episode 5 不被 #700001 代替、#126 照舊可以；DropRefusal／JumpRefusal 的各個原因、SmallDrop、WalkKept 的需要、SpanPlausible 的 captured 與舊紀錄、20 m 的 Walk；記錄器、TrailPolicy、TraversalGraph、TrailHost、LeaderCapture 的程式碼；分析器、文件、沒有地圖名稱。舊 pin 以「RC188 migration」改寫：足跡的範圍 1 處、同方向代替 1 處、Jump／DropDown 的範圍、常數與 navMeshWalks 共 8 處、Test-Ingress 版本 2 處。 |
| 進度 | 水管的問題是 RC173 起足跡的規則，不是 RC185 擷取的退步，觀察的計數不變：RC188、RC189 觀察，最快 RC190 移除舊核心。 |

## RC189：短的示範是已發佈的 WalkThrough 就記成它的跨越；legacy only 說明原因

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-24）附上 raid 20261124-222449 的 log 與資料檔：目前測試沒有看到問題，要求完整分析後繼續做 RC189。 |
| 實測 | raid 20261124-222449 bigmap，7.4 分鐘，RC188，PIT 帶 4 隻隊友，Fika 主機：Core v2 跨越 98 次全部成功（Drop 24、Jump 2、Vault／Climb 22、Walk 50），卡住 0，自動傳送 0；2 次沒有開始的失敗在同一處同時發生（4 隻隊友擠在跳上去再爬的地方），1 秒內排回隊伍後都跨過。RC188：大小的窗 0、腿 chain 的代替 0，水管 4 隻都往前；學到 `shortWalk` 5、`smallDrop` 1、`longDrop` 1。Follow KPI 2.7～3.7%。parity matched 23、Core v2 only 2、legacy only 12、covered 2。 |
| legacy only | 12 筆逐一對照，都不是隊友漏掉的地方：4 筆 Core v2 不需要（學習把關、NavMesh 已連通、重新驗證時走得到）、2 筆重複（同方向已發佈）、6 筆 Core v2 同時在那裡記了自己的示範。 |
| 問題：小門 | 穿過小門時低 0.23 m，RC188 記成自己的 `smallDrop`：隊友用臨時 drop link 都過了，但多建了一個候選。小門本來就有發佈的 WalkThrough #162、#171（舊學習器記成它們的跨越）。這是不必要的學習。 |
| 修正 1 | `LeaderRecorder.KnownShort`：RC188 新學的短示範（0.15～0.55 m 的小落差、不到 0.85 m 的 WalkThrough）先比對 Core v2 已發佈、啟用、不是腿 chain 的 WalkThrough。規則 `CapturePolicy.KnownShortCrossing`：起點在入口半徑內、終點在出口半徑內（1.55／1.85 m，反方向對調），高差 0.85 m 內，兩點在線的 1.25 m 內且沿 link 方向往前；不要求超過出口（短的示範停在落地或停下的地方）。符合就記在 link 自己的兩端（rule `knownShort`），通過學習把關，不建新的候選。長通道中間的一小段不算。 |
| 修正 2 | `LeaderCapture.NoteLegacyOnly`：每一筆 legacy only 用 ExperienceKey 找 Core v2 的同一條 link，看是否發佈或為什麼沒有，再看 Core v2 是否在 5 s、2.5 m 內記了自己的示範。`CapturePolicy.LegacyOnlyVerdict`：`notNeeded`、`duplicate`、`nearOwn`、`gap`。事件與局末總結帶判定與 `legacyGaps`。分析器新增 RC189 一節。 |
| 驗證 | QA 第 100 節：小門的落地是 #162、#171 的跨越（RC186 的規則不算），反方向、超過出口 2 m、高 1.1 m、沒有長度的 link 都不算，長通道裡 0.8 m 的一段不算；這一局 legacy only 的判定與 `NearOwn`；記錄器、parity 的程式碼；分析器、文件、沒有地圖名稱。舊 pin 以「RC189 migration」改寫：版本（Program.cs 與 Test-Ingress 2 處）。 |
| 進度 | RC188、RC189 都沒有需要切回舊核心的回報。RC189 的實測也沒有、而且分析器 RC189 一節的 gap 是 0，RC190 就開始移除舊核心。 |

## RC190：短的示範兩端都要是 link 的兩端；崎嶇 WalkThrough 不再回頭轉圈

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-103438 的 log 與資料檔：崎嶇 WalkThrough 那邊第一次有回頭轉圈；要求完整分析修復後繼續做 RC190。 |
| 實測 | raid 20261125-103438 bigmap，7.9 分鐘，RC189，PIT 帶 4 隻隊友，Fika 主機：Core v2 跨越 131 次（130 成功、1 partial、失敗 0），卡住 0，自動傳送 0；5 次沒有開始或逾時的失敗（崎嶇 1、Climb 排隊 3、DropDown 1）裁決器 2 秒內處理完。轉 300° 以上 2 次，都在崎嶇：Chris 438°（#1000021）、Ghost 381°（#1000020）。RC189：knownShort 4、legacy only 20 筆、gap 0。 |
| 問題 | 玩家沿坡的西側往下衝，一個小跳切出 0.31 m 的小落差（坡頂下 1.5 m 到坡底前 1.3 m）。RC189 用舊學習器「走過出口」的半徑（1.55／1.85 m），把它當成東側 #159（3.3 m）的反向跨越，記在 #159 的兩端：隊友被送往東 1.1 m、比玩家更前面，下一段示範又往回 1.85 m。 |
| 修正 | `CapturePolicy.KnownShortCrossing`：兩端各在 link 兩端 0.85 m 內（`KnownShortEndRadius`，同 RC187 的 `KnownDropPlanar`、舊學習器 V417）才算那條 link 的跨越；長 link 中間的一段照 RC188 是自己的示範。小門照舊（兩端 0.5 m 內）。 |
| 分析器 | RC190 一節：同一串示範下一段的起點比上一段終點往回超過 0.5 m 的次數（目標 0；這局 1、RC188 那局 0）；同一個跨越連續記兩次另外列出。 |
| 驗證 | QA 第 101 節：崎嶇的那段小落差不是 #159／#222 的跨越；不管要求的半徑多大都只到 0.85 m；小門兩個方向照舊；程式碼、分析器、文件、沒有地圖名稱。舊 pin 以「RC190 migration」改寫：版本（Program.cs 與 Test-Ingress 2 處）。 |
| 進度 | 擷取的退步，照 LegacyRetirement 3.25 先修再觀察一個 RC：舊核心移除最快 RC191（RC190 實測沒有回報、gap 0、往回的起點 0）。 |

## RC191：舊核心不再執行；Core v2 還在用的部分先搬過來

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-113318 的 log 與資料檔：目前測試沒有看到問題；要求完整分析後繼續做 RC191（LegacyRetirement 第 4 節）。 |
| 實測 | raid 20261125-113318 bigmap，10.7 分鐘，RC190，PIT 帶 4 隻隊友，Fika 主機：卡住或走錯方向超過 8 秒 0；轉 300° 以上 0；Drop 27、Jump 4、Vault／Climb 17、Walk 67 全部成功。RC189 一節 legacy only 15 筆（notNeeded 6、duplicate 2、nearOwn 7），gap 0；RC190 一節往回的起點 0。品質門檻稍微超過的兩項（排隊等待 p90 3.13 秒、最差一隻 3.1%）跟舊核心無關。 |
| 盤點 | 第 2 節列的之外，Core v2 還有兩個依賴：PIT 對 PIT 隊友下的 GoToPoint／Follow 路徑的人群規則（RC173w 規則 3）在舊的移動寫入授權 patch 裡；移動中玩家的追趕（RC160）掛在舊核心的 gait patch 上。另外記錄 session 與黑盒子 snapshot 也還在舊執行期。 |
| 做法 | 移除分兩步。RC191：搬過來再停掉——`RaidLog`（同資料夾、檔名、schema、寫入執行緒、佇列規則）、`FollowerSnapshots`（同樣的 key）、`LeaderRecorder` 寫 `playerBreadcrumb`、`CrowdWriteGuard`（同樣的目標與規則，Bot Traversal 自己的寫入不拒絕，出錯放行）、`PitFollowHook`（用型別全名與成員合約找，不看版本）。外掛不再初始化、開始、tick、結束舊執行期，不裝舊的寫入授權與學習閘門，沒有舊核心註冊進 Core v2。F12「11」「13」拿掉並清掉設定檔的舊值；F12「07」關掉時 PIT 隊友完全交給 PIT。RC192：刪除 `src/Core` 只屬於舊核心的程式碼與只測舊核心的 QA 套件。 |
| 分析器 | RC191 一節（RC191 以後的版本）：隊友核心 `only`、舊核心的事件數（目標 0）、黑盒子筆數、`v2.agent.summary` 的 `rc191`（人群規則掛勾數與拒絕數、Follow 掛勾是否啟用與次數、snapshot 錯誤）。 |
| 驗證 | QA 第 102 節：記錄的數字與佇列規則、檔名與寫入執行緒跟舊的一樣；snapshot 的進度規則與 key；Follow 掛勾的距離規則與不看版本；人群規則的目標與規則；外掛沒有任何舊執行期的呼叫；Core v2 沒有一個檔案呼叫舊執行期；分析器、文件、沒有地圖名稱。舊 pin 以「RC191 migration」改寫（舊核心的分支、F12「11」「13」、外掛的開局與每幀、V2Log、YieldReadiness、看門狗、追趕、姿勢、人群），以及版本（Program.cs 與 Test-Ingress）。 |
| 進度 | RC192 刪除舊核心程式碼的條件見 LegacyRetirement 3.29：RC191 實測跟隨、跨越、讓路沒有退步；RC191 一節舊事件 0、Follow 掛勾 active、人群規則掛勾數大於 0、snapshot 錯誤 0。 |

## RC192：小門第一次也跟過去（在空中的時間不算進窗）；刪除舊核心的程式碼

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-132612 的 log 與資料檔：小門 WT 第一次隊友全部繞遠路，後面再試正常；要求完整分析後修好，並繼續做 RC192。 |
| 分析 | 第一次玩家跑過（2.7 m/s）並在門檻上跳了一下（在空中 0.47 秒）。在空中的足跡不能當入口，門前最後一個在地上的足跡在出口前 1.11 秒，超過 RC186 的 0.7 秒窗，沒記下跨越；隊友走一般 NavMesh 繞 97 m。後面是衝刺 0.56 秒和跳下，都在窗內。用足跡重放：新規則記下 link #171 forward，其他次不變。 |
| 修正 | `CapturePolicy.KnownWithinGap`：扣掉在空中的時間（最多 1 秒，不超過跨越本身）後 0.7 秒以內就算；`KnownEntry` 往回找時累計在空中的時間。在空中的足跡仍不當入口。有跳一下的跨越 rule 記 `knownAirborne`。不看地圖、位置或物件。 |
| 刪除 | `src/Core` 與 `LegacyOriginalPITFollowBridge` 刪除；`LegacyPITCompatibility` 只留內嵌 V475 的交接；`PitFollowers.LegacyManages` 改名 `PitDrivesItself`。只測舊核心的 QA 退役（Regression Round2–3R、Continuity、RouteRegression、Round3Y／3Z、RC163、Round4B Oracle、Round4C、Replay、Test-Ingress、Test-FaultDetection）。 |
| 分析器 | RC192 一節：已發佈 link 的跨越數，`knownAirborne`、`knownShort` 各幾次。 |
| 驗證 | QA 第 103 節與 RC192 migration 的 pin（RC162、RC165、RC168、RC169）。 |
| 進度 | 舊核心移除完成（LegacyRetirement 3.31）。下一步：排隊效率（等待 p90 約 3.1 秒，RC191 的品質門檻）。 |

## RC193：蹲著過去再跳下的地方隊友也蹲；小坑爬得出來

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-150550 的 log 與資料檔（bigmap，29.6 分鐘，RC192，大量一般遊玩的示範）：小門 WT 正常；一次 Climb 之後接 Crouch，隊友卡在那邊不執行；一次非常小的 DropDown，離開後隊友不跟出來，要回去重新示範 Vault（Climb）才出來。要求完整分析後修好，並繼續做 RC193。 |
| 分析一（Climb 接 Crouch） | 1818 s 玩家 Climb 上去（ep29），1819.4～1822.0 s 一路蹲著（pose 0）走過低矮的地方，在蹲姿下分兩段跳下（ep30、ep31 DropDown，足跡全是 pose 0）。隊友過了 Climb，接著 Drop 1000030：它的助跑段從 NavMesh 上的 staging 經過低矮處走到跳下點，但 Drop 從來不蹲（`PosturePolicy.Required` 只給 Walk 蹲），站著撞到天花板，在 1.04 / 3.66 m 被判 fellShort，救援量到「太高」，傳送回 staging；其他隊友排在後面 queueStalled；最後看門狗在 1860、1868 s 把隊友傳送走。 |
| 分析二（小 DropDown） | 2098 s 玩家跳下 0.36 m 進一個小坑（ep35，smallDrop），隊友跟著跳下。2101 s 玩家走上 0.34 m 回去（ep36，shortWalk），2128 s 又用原生 Climb 上去（ep38）。兩個都被 `TrailPolicy.Futile` 當成 "inPlace"（水平 0.3～0.4 m、高度 0.34 m）丟掉，可是一般 NavMesh 從坑裡出不去（PathPartial），隊友就在坑裡追。試用 link 800025（WalkThrough）Bot 走不上 0.34 m 的台階（noProgress 兩次）；救援量到 0.36 m、可行度 1.0、估計 0.99，但最矮的 Climb 模板 0.69 m，相似度 0.455，分數 0.45 < 0.6，被拒（scoreLow）；最後傳送回坑裡的 staging。隊友是等 ep38 的試用 Climb 800026 出現在路線上才出來。 |
| 修正 RC193a | Drop 也照邊的蹲姿保持（`PosturePolicy.Required(walk, drop, …)`、`Holdable`；F12 強制蹲仍只給 Walk；Vault／Climb／Jump 不蹲）；速度上限同 Walk。暫時 Drop 邊的姿勢 `TrailPolicy.DemoPose`：Drop 取示範足跡加上「走進來的那段 NavMesh 外足跡」（`RunInStartSeq`，最多 5 m，含最後一個 NavMesh 上的點）中最低的 pose。已發佈但站姿的 Drop 在示範是蹲姿時改用蹲姿的暫時邊。沿足跡退回的 lane（`TrailEdges.Lane`）帶那段足跡最低的 pose。蹲姿 Drop 仍在 Drop 的 area 與冷卻欄。 |
| 修正 RC193b | `TrailPolicy.Futile(…, plainJoins)`：只有一般 NavMesh 接得起示範兩端時，"inPlace"／"noRise" 才丟掉；接不起（路徑不完整或比直線長 3 倍 + 5 m，`OnMeshGap`）就照跟；兩端不在 NavMesh 上（不知道）照舊丟掉。`PlainJoins` 每個示範量一次（`TrailHost.PlainJoin`）；留下的記 `v2.trail.futileKept`。"roundTrip" 不變。 |
| 修正 RC193c | `Generalizer.LiftToLibrary`：比所有 Climb 模板都矮的台階，當成最矮的那個模板一樣高來比（落在頂上的落點一起抬高）。遊戲會爬比走路台階（0.35 m）高的東西，比已證明的 Climb 矮不會比較難。模板高度範圍內的、Vault、沒有模板的都不變。救援（`Plan`）與自動發現（`PreferStrong`）都用。 |
| 分析器 | RC193 一節：留下的短步驟、還丟掉的原因、蹲姿的暫時 Drop、各種姿勢保持、Drop 結果、0.7 m 以下的 Climb 救援。 |
| 驗證 | QA 第 104 節；RC193 migration 的 pin（RC169 的 RC171h、RC173p 速度上限那一行）。 |
| 沒有處理 | 2037～2046 s Knight 在玩家走過的 NavMesh 上 plainPartial 追趕、沒有示範可跟，看門狗傳送（RC176a 那類 NavMesh 斷開）；ep32／ep33 的暫時邊等了 17～20 秒才過（排隊效率）。已發佈的 Drop link 不帶蹲姿（匯入時只有 WalkThrough 讀 RequiredPose）。 |
| 進度 | 下一步：排隊效率（等待 p90 約 3.1 秒）。 |

## RC194：蹲著跳下那段失敗的隊友會再試

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-161451 的 log 與資料檔（bigmap，14.4 分鐘，RC193）：目前看起來正常，只有一隻隊友蹲下 DropDown 失敗後沒有重試。要求完整分析後繼續做 RC194。 |
| 分析 | 761 s 玩家 Climb 上水管（ep28），蹲著走過去，在 764 s 蹲姿跳下（ep30，暫時 Drop 1000030，蹲姿）。四隻隊友都過了 Climb，接著沿足跡的蹲姿 lane 走到跳下點。三隻順利蹲著走過去再跳下（crouched crossed 3）。Ghost 的 lane 2000032 在 1.22 / 2.51 m 卡住（noProgress，前面 0.31 m 的管子；救援以 landingOffNavMesh 拒絕），RetryTransient 再卡一次，最後一步 Teleport 把牠放回管子頂上（lane 起點那端的 NavMesh）。之後 trail 還欠 ep30，但 ep30 入口不在 NavMesh 上，`ChainHead` 回到鏈頭 ep28（Climb，staging 在地面）；牠已經在管子上，地面的 staging 走不到（stagingUnreachable），trail 就改成追玩家（owedUnusable），游標跳到玩家那裡，ep30 再也沒試。23 秒後看門狗把牠傳送走（795.6 s）。原本「鏈頭不能用就改用欠的那一步本身」只在鏈頭沒有邊時才發生，staging 走不到的鏈頭不會讓位。 |
| 修正 RC194 | `TrailPolicy.HeadGivesWay(fromHead, headUsable)`：鏈頭不能用（沒有邊，或 staging 從身體這裡走不到）時，改用欠的那一步本身（它自己的 staging 再檢查一次）。`TrailHost.Decide` 先檢查鏈頭的 staging，再決定是否讓位。讓位的記 `v2.trail.headGaveWay`（每隻隊友每一步一次），`v2.trail.summary` 的 `headsGaveWay` 計數。通用規則，不看地圖、位置或物件。 |
| 分析器 | RC194 一節：讓位的鏈頭；每次失敗的 trail lane 之後隊友做了什麼（下一個決定、30 秒內有沒有過下一步）。RC193 的 log 也會列出 lane 失敗。 |
| 驗證 | QA 第 105 節（raid 的三個示範：ep30 仍欠、鏈頭是 ep28；`HeadGivesWay` 真值表；`Decide` 的順序）。 |
| 沒有處理 | Ghost 為什麼在 lane 上卡住（別的三隻同一段都過了；0.31 m 的管子，救援因落點不在 NavMesh 上拒絕）。225 s 一個已發佈的站姿 DropDown 81 卡住後直接傳送回 staging（RetryTransient notTransient），之後正常。 |
| 進度 | 下一步：排隊效率（等待 p90 約 3.1 秒）。 |


## RC195：跳下的助跑沿玩家的路線走，並在玩家蹲下的地方才蹲

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-164829 的 log 與資料檔（bigmap，5.3 分鐘，RC194）：斜坡 WT + Vault 那邊第一隻隊友看起來有卡住，後來成功；玩家做了幾次 Climb 上水管、蹲著走過去再跳下到窗台，水管與窗台之間有高低落差，所以還是有失敗，最後一次換了角度和路徑才全部成功。要求完整分析後繼續做 RC195。 |
| 分析（水管） | 四次示範（ep8–10、12–14、15–19、20–23）。7 次失敗都在同一個位置：身體停在約 (263.24, 9.25, z -21.35～-21.45)，是水管上一段 0.15–0.3 m 深的凹槽。玩家前三次都是**站著**沿 z≈-21.8 的同一條線跨過凹槽（足跡 549–553、430–431、792–793），跨過之後才蹲下；有一次玩家蹲著走也掉進凹槽（413–423）。Drop 執行器原本從 staging 到 settle 走直線，而且從 staging 就開始蹲：從旁邊 0.4–0.6 m 開始的隊友（startedInside、distanceToStaging 0.44–0.63）斜切過凹槽，蹲著的身體掉進去，下降 0.23 m 被當成落地，之後不前進就判 fellShort／executeTimeout。成功的大多是從線上開始的隊友。最後一次玩家從南邊另一條路（z -23 → -21.7）避開了凹槽，四隻都過了。 |
| 分析（ep16） | 玩家從水管往回退了一步，記錄器把它記成小落差（smallDrop），但 settle 過的兩端一樣高（9.45 → 9.45，相距 0.14 m）。不往下的 Drop 永遠不會落地：Knight 在上面轉了 802° 後 executeTimeout 被傳送。平面 NavMesh 本來就接得通（2.3 m）。 |
| 分析（斜坡 WT + Vault） | 第一隻 Knight 過了 WT 195 之後，自己的路線走已發佈的 DropDown 81（車門那裡，需要 Vault）。81 是試行連結（proofsBefore 1、minimum 2），stall 後被傳送回 staging、當局撤下（trialFailed），之後走 Vault 126。81 已累計兩次失敗（RC193 一次、這局一次），下一局 `trialFailedTwice` 不會再試，所以不需要新規則。 |
| 修正 RC195 | (1) `TrailPolicy.DropRunIn`：暫時 Drop 的助跑是玩家的足跡，從 staging 接上足跡的那一點（往回 5 m 內，距 staging 0.6 m、高差 0.6 m 內離 staging 最近的一個）走到入口；`RunInLane` 去掉玩家繞回來的那段（`CutLoops`：離開一點又回到它 0.4 m 內、同一層、多走了 0.6 m 以上，就從那點直接接到回來的地方；鏈的下一步從 Climb 頂上的身體開始時，會接到玩家第一次掉進凹槽又退出來的足跡 412–429）和回頭點（`LanePolicy.DropBacktracks`）。`TrailHost.AttachRunIn` 在 staging 決定後附上；隊友接下這一步時複製一份（邊是共用的）。(2) `DropExecutor` 有助跑時用 Walk lane 的規則跟著走（`LaneFollower`：身體離線太遠先走到起點，再純追蹤；前視 0.5 m（`DropRunInPolicy.LookaheadMetres`），Walk lane 的 1 m 會在凹槽那裡把玩家路線的彎切掉 0.13 m）；進度、側向、長度都量在助跑上；空中和落地後沿最後一段的方向。沒有助跑時照舊走直線。(3) 蹲姿的 Drop 在玩家最後一段蹲姿開始的足跡才蹲（`TrailPolicy.CrouchFrom`、`DropRunInPolicy.CrouchArc`／`CrouchDue`）；之前站著，蹲下後整段維持。整段都蹲的，照舊從 staging 開始蹲。(4) `TrailEdges.DropDescends`：暫時 Drop 的出口沒有比入口低 0.05 m 以上就拒絕（`noDescent`），隊友沿足跡繼續走。都是通用規則，不看地圖、位置或物件。 |
| 記錄 | `v2.trail.edge` 加 `runIn`（點數）、`crouchAt`；`v2.agent.crossing` 加 `runIn`（點數、長度、entryGate、crouchArc）；`v2.agent.result` 的 `drop` 加 `runIn`、`crouchDue`；`v2.trail.summary` 加 `dropRunIns`、`dropCrouchesDeferred`。 |
| 分析器 | RC195 一節：暫時 Drop 有幾個走玩家的助跑、幾個有蹲下點、拒絕的 `noDescent`；每次暫時 Drop 失敗的起點（startedInside、距 staging）、助跑與蹲下狀態。RC194 的 log 也會列出暫時 Drop 的結果。 |
| 驗證 | QA 第 106 節（raid 的足跡 543–560：助跑接在 548、走 549–556；凹槽上的點都在 z -21.76 以下，直線在 -21.62；蹲下點是 552；旁邊 0.5 m 的身體先走到起點；從 Climb 頂上開始的鏈步驟跳過玩家第一次掉進凹槽的那段（412 直接接 429）；ep16 的平 Drop 被拒、跳到窗台的不被拒）。 |
| 沒有處理 | 凹槽本身（掉進去之後的救援）；已發佈的 Drop（沒有玩家足跡）照舊走直線。 |
| 進度 | 下一步：排隊效率（等待 p90 約 3.1 秒）。 |


## RC196：從走到的地方接回路線、同一次失敗只算一次、卡在中途先從起點再走一次、隊友最後傳送到對面

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-212139 的 log 與資料檔（bigmap，8.8 分鐘，RC195）：只有少部分隊友被卡住需要傳送。要求完整分析後繼續做 RC196。 |
| 分析（傳送） | 三次傳送都在同一個地方：水管頂上、窗台邊緣前一段短短的凹處（身體停在約 y 9.25，邊緣 9.40）。Ghost（466.4 s，lane #2000016）、Chris（516.1 s，DropDown #1000031）、Chris 又一次（537.1 s，看門狗）。 |
| 原因 1（Ghost） | Climb 上水管（ep24，cursor 1623）之後，水管上一個 0.2 m 的小 DropDown（ep25，起點 1632、終點 1633，"inPlace"）被當成白做的步驟退掉（RetireFutile），cursor 跳到 1633。接著的 lane back 從 cursor 開始，玩家走過凹處的足跡（1624–1632，1629 蹲下）全被跳過，lane 變成從身體（261.88, 9.17）直線接到 1634（264.65），而且是蹲姿。Ghost 以 1.1 m/s 掉進凹處停住，lane 內續走又停，然後傳送。從 1623 開始的話，lane 走到 1626（262.55, 9.40, 站在 NavMesh 上），下一個 Drop 接著用玩家的助跑（1627–1633）。 |
| 原因 2（Chris 的 DropDown） | 助跑 8 點、2.62 m，走到 1.32 m 時停在凹處（noProgress，fall 0.01，入口側）。Drop 停住不是暫時性原因，所以階梯跳過 RetryTransient，其他（AlternateTemplate、ZeroShot、ReturnAndRouteAround）也都不成立，直接傳送。Knight 幾秒前從同一個 staging 走同一段助跑過去了（2.74 m/s，在 263.25 有一次 vy 2.23 的跳起），同樣的直線 lane 8 次過了 7 次：凹處是偶爾卡人，不是每次都卡。 |
| 原因 3（Chris 被留在水管上） | 傳送選了近的那一端：Drop 沒有往下，所以是 staging（262.56, 9.45, -21.71，還在水管上）。同一秒 trail 又把這一步給他（ep31），傳送的 PIT hold 立刻清掉（"cleared"，沒有嘗試），算成第二次失敗，`givesUp`。水管上沒有普通的路可以下去，Chris 站了 21 秒，看門狗把他傳送走。 |
| 修正 RC196 | (1) `TrailPolicy.WalkedFrom`：鏈的 lane back 從身體走到的地方（剛過完那一步的終點，`NoteCrossed` 記下）開始，不從被退掉的白做步驟後面開始；身體落在更後面（SkipLandedSteps）或跳過已完成的 Walk（PassDoneWalks）時用新的 cursor。lane 的姿勢也從那裡量（`LowestPose(walked + 1, …)`）。(2) `TrailPolicy.RepeatOfFailure`：失敗後 1 秒內（`RepeatFailureSeconds`）同一步又被放棄、沒有嘗試，是同一次失敗，不再算第二次。(3) `FailureLadder.RecoveryStep.RestartFromStart`：Walk／Drop 嘗試後在到達對面之前停住（`StalledBeforeFar`：ExecuteStalled、不在出口側、Drop 沒有往下），先回 staging 從頭再走一次（每次失敗事件一次，`AlreadyRestarted`），排在 RetryTransient 之後、AlternateTemplate 之前；預算 3 秒，排到隊伍也算結束。(4) `TeleportPolicy.ToFarEnd`：PIT 隊友的 trail 步驟最後的傳送放到對面（settle），也就是玩家走的方向；傳回 staging 只會把隊友留在原地。已發佈的 link 和測試 Bot 照舊放到近的一端。都是通用規則，不看地圖、位置、物件或 Bot。 |
| 記錄 | `v2.trail.chain` 加 `laneFrom`；`v2.trail.result` 加 `repeat`；新事件 `v2.agent.restart`（edgeId、kind、cause、side、along、corridor、toStaging、trail）；`v2.agent.teleport` 加 `end`（farEnd／settle／staging）；`v2.trail.summary` 加 `lanesFromWalked`、`repeatFailures`；`v2.agent.summary` 加 `rc196`（restarts、trailTeleportsAcross）。 |
| 分析器 | RC196 一節：從走到的地方開始的 lane back、同一次失敗沒有重複算的次數、放棄的步驟、從起點重走的次數與下一個結果、最後傳送去了哪一端。RC195 的 log 也會列出傳送。 |
| 驗證 | QA 第 107 節（raid 的足跡 1620–1636：從 1623 開始的 lane 走到 1626、站姿；從 1633 開始是直線到 1634、蹲姿；Chris 的 Drop 停住 → RestartFromStart、再失敗 → Teleport；Ghost 的 lane 在 lane 內續走之後 → RestartFromStart → Teleport；失敗後 1 秒內放棄算同一次；隊友的 trail 步驟傳送到對面）。舊的釘選照 RC196 migration 更新。 |
| 沒有處理 | 凹處本身（從起點重走仍可能偶爾停住，之後還是傳送，但這次是傳到對面）；排隊效率（等待 p90 5.09 s，大部分是 4 隻排成一列本來就要等，交接空檔 p90 0.54 s）留到 RC197。 |
| 進度 | 下一步：RC197 排隊效率。 |


## RC197：排隊時第一隻先走到起點後面、交接到起步分開計時、驗收矩陣用文件裡的指標

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上 raid 20261125-220446 的 log 與資料檔（bigmap，6.9 分鐘，RC196）：測試沒有問題。要求完整分析後繼續做 RC197（排隊效率），並說明還剩多少要做、是否達到可以釋出的標準。 |
| 分析（整局） | 跨越 128 次（Drop 40、Jump 6、Vault／Climb 22、Walk 60），失敗 0；自動傳送 0、卡住 8 秒以上 0、外洩 0、看門狗傳送 0；RC196：從走到的地方接回路線 15 次、重複失敗 0、從起點重走 0、最後傳送 0；交接間隔 p90 0.52 s；BT 主執行緒每幀 0.228 ms。 |
| 分析（排隊） | 驗收矩陣有 3 項 NOT MET，都是量法的問題：(1) 排隊等待 p90 4.33 s：一次只能一隻過，每次約 2 秒，第 4 隻本來就要等前面 3 次；RC169b 起文件的指標是交接間隔（0.52 s），矩陣還在用總等待。(2) 玩家移動時隊友不動 7.1 %（Leon）：把排隊與跨越中的秒數算進去了；交接文件 1.2 的目標是「排除合理的排隊等待」，排除玩家傳送、排隊與跨越後最差 1.7 %。(3) 沒有嘗試的失敗每 10 分鐘 1.46：只有 1 次（jumpTakeoffMissed，重新排隊後過了），但這局不到 10 分鐘，換算放大。真正可以省的是放行之後從等待點走進 link 的時間：等過的 58 次交接中位數 0.53 s（Walk 0.69、Drop 0.37、Vault／Climb 0.46），整局 29 秒。 |
| 修正 RC197 | (1) `WaitSpotPolicy.MoveUp`：排第一的隊友，前面同一條 Walk／Drop 的隊友已經過起點 1.2 m（`BlockedMetres`）時，先走到起點前 0.5 m（`MoveUpSpot`，在 link 的水平軸上、起點的高度）；只在它離起點比那裡遠 0.3 m 以上、不在自己的助跑裡時（`RunInPastStagingMetres`）。Vault／Climb 保留助跑、Jump 保留助跑區，不前進。每次排隊一次（`movedUp`），在別條 link 的路線裡或正在離開助跑區時不做。(2) `WaitSpotPlanner.TryMoveUp`：那個點要在一般 NavMesh 上（0.3 m 內）、和起點同一層（高差 0.5 m 內）、從起點走得到，否則記拒絕原因（offNavMesh／otherFloor／Reach 的原因）。(3) `PortalAdmission.StartGapSeconds`：link 空出來到下一隻真的開始跨越的時間（放行時記下空出的時間，`Start` 時取一次），和交接間隔分開，`StartGapP90`。都是通用規則，不看地圖、位置、物件或 Bot。 |
| 驗收矩陣 | 分析器與 `QA/Build-AcceptanceMatrix.py` 改用文件裡的指標：交接間隔 p90 ≤ 3 s（RC169b）是門檻，排隊等待 p90 留作參考列；玩家移動時隊友不動用排除玩家傳送、排隊與跨越後的值（`playerMovingBotStillPercentNoLine`），原本的值留作參考列（可以和舊局比較）；參考列不會讓一局不達標，表上用括號。每 10 分鐘的次數，不到 10 分鐘的局當 10 分鐘算（一局一次不再被放大，多局的比率看矩陣）。舊的報告會重新分析（`gates` 不是 rc197）。 |
| 記錄 | 新事件 `v2.agent.moveUp`（edgeId、cls、from、spot、toStaging、holderAlong、holderClass；拒絕時 refused）；`v2.agent.summary` 加 `rc197`（moveUps、moveUpsRefused、moveUpSpots、moveUpSpotsRefused、startGapP90、startGapSamples）。 |
| 分析器 | RC197 一節：等過的隊友從放行到開始跨越的時間（依類別，任何版本都列）、前進次數與拒絕原因、計數。Follow KPI 表下列出排除排隊後的值。 |
| 驗證 | QA 第 108 節（MoveUp 的真值表：只有排第一、同一條、Walk／Drop、持有者 1.2 m 以上、等待者夠遠且不在助跑裡；MoveUpSpot 的幾何；放行到起步的計時只算等過的隊友一次，和交接間隔分開；接線、計數、事件、分析器與矩陣的釘選；新規則沒有名稱）。 |
| 預期 | 這局的走法，第 2～4 隻每次交接約省 0.3～0.5 s（Walk／Drop），第 4 隻的總等待約少 1～1.5 s。Vault／Climb、Jump 不變。 |
| 沒有處理 | WT 接 Jump 的連續 hold（RC173n 的助跑區規則）；Jump #89 落地偏短、要再走約 4.5 m 到 settle，跨越 2.7～4.45 s。 |
| 釋出評估 | 這局交接文件 1.2 的指標全部達標（新的量法）。Logs 裡 5 局（RC192～RC196，都是 bigmap、4 隻 PIT 隊友、Fika host）只有這一局全部達標，前 4 局主要是嘗試失敗率與傳送，RC193～RC196 已處理。還沒有涵蓋：Interchange／Sandbox（最近沒有跑；RC176 曾有 Interchange 全部達標的一局）、1 隻隊友、PassThrough 開、戰鬥中斷、沒有 PIT 的一般 Bot 與各來源（ORBIT、QB、LB、BlackDiv 等）。RC176 的切換條件要連續 3 局、2 張地圖以上。 |
| 進度 | 下一步：RC198 驗收（另一張地圖，PIT 與沒有 PIT 各一局），依結果修正。 |


## RC198：前進要等前面每一隻都過去、短的 link 到出口就算、測試 Bot 在 link 上時目標先等

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-25）附上兩局 Interchange 的 log 與資料檔（RC197）：raid 20261125-225250（4 隻 PIT 隊友，2.4 分鐘）與 raid 20261125-225756（沒有 PIT 隊友，F12 生成 8 隻測試 Bot，5.0 分鐘）。要求完整分析後繼續做 RC198。 |
| 分析（PIT 局） | 跨越 36 次全部成功（Drop 12、Climb 12、Walk 12）；自動傳送 0、卡住 0、外洩 0；交接間隔 p90 2.91 s（目標 3 s，比 bigmap 的 0.52 s 高很多）；排除排隊後的不動比例最差 2.1 %。驗收矩陣全部達標，但這局不到 3 分鐘，不算進 RC176 的切換條件。 |
| 原因 1（WalkThrough #1000001，224–232 s） | RC197 的前進只看第一隻正在跨越的隊友（`CrossingHolder`）。Knight 已經過起點 1.51 m，Leon 剛被放行、還在 1.85 m 外往起點走；Ghost 看到 Knight 就前進到起點前 0.5 m，正好擋在 Leon 的進場路線上，被「不能待在自己 link 的進場路線」規則送回原來的等待點；下一次放行時 Ghost 比 Chris 遠，把順序讓給 Chris，又前進、又被送回。整局 4 次（`waitsOutOfOwnLeadIn` 4），Ghost 分別等了 6.1 s 和 3.8 s。 |
| 原因 2（蹲姿 WalkThrough #1000004，1.42 m） | 走道比 1.2 m 長一點而已：持有者過了 1.2 m 之後幾乎馬上進入出口區，而 RC197 只看「跨越中」的持有者，所以從來沒有前進；排第一的隊友從 2.2～3.1 m 外蹲著走進來，每次約 2 s，Ghost 等了 11 s。 |
| 原因 3（沒有 PIT 的局，Climb #3，679.2 s） | F12 重新下目標時，有一隻測試 Bot 正站在貨車頂上（Climb 的落地，NavMesh 外）。EFT 的 GoToPoint 把身體移到 74 m 外，Climb 判成落地失敗、算進嘗試失敗率（2.13 %，目標 2 %）。這是測試工具造成的，不是跨越本身。 |
| 修正 RC198 | (1) `WaitSpotPolicy.AheadAlong`：前進看這條線上每一隻持有跨越的隊友（`PortalAdmission.OtherHolders`），取最少的進度；被放行還沒開始（pending）或位置不在這條 link 上，就不前進；已經過了 settle 的（出口區）算在走道盡頭。共用一條線的另一條 link 的持有者也擋住前進。(2) `WaitSpotPolicy.MoveUpHolderAlong`：持有者要到的進度是 1.2 m，走道比較短時是走道的盡頭（不低於 0.3 m）。(3) `TestToolsPolicy.DeferTarget`：測試 Bot 的代理在 link 上（`AgentHost.OnLink`：Align、Execute、Exit）時，新的目標先保留，等它離開 link 再送出，最多 15 秒。都是通用規則，不看地圖、位置、物件或 Bot。 |
| 記錄 | `test.target` 加 `deferred`（agentOnLink）；`v2.agent.summary` 加 `rc198`（targetsDeferred、deferredSent）；`v2.agent.moveUp` 的 holderAlong 改為所有持有者裡最少的進度。 |
| 分析器 | RC198 一節（任何版本）：前進之後 3 秒內被送出進場路線的次數（目標 0）、同一隻 Bot 傳送後 2 秒內的失敗、保留的測試目標。RC196 一節的「Trail failures」改為「Trail results（failed n）」：`v2.trail.result` 也包含成功。 |
| 驗證 | QA 第 109 節（持有者進度的門檻：1.2 m 或較短走道的盡頭；#1000001：一隻 pending 就不前進、只剩 Knight 時前進；#1000004：出口區的持有者算在 1.42 m 的盡頭；空的或不一致的清單不前進；`OtherHolders` 的 pending／crossing／exit；測試目標在 link 上保留、15 秒上限；接線、計數、分析器、沒有名稱）。 |
| 其他觀察（不改） | 沒有 PIT 的局裡測試 Bot 卡住 20 次（測試工具自己的解卡，2 次傳送）：兩隻 Bot 從幾乎同一點出發、身體互相卡住，是測試工具的 Native 移動，不是 link。Interchange 的新示範 6 次都是貨箱頂上（入口或出口不在 NavMesh），按規則不發佈為 link，隊友照足跡走過去。沒有一般 Bot（只有測試 Bot，那局地圖上沒有其他 AI）。 |
| 釋出評估 | 驗收矩陣：bigmap（RC196）與 Interchange 的 PIT 局全部達標；沒有 PIT 的局只差測試工具造成的那一次失敗（修正後不會再發生）。還沒涵蓋：Sandbox、1 隻隊友、PassThrough 開、戰鬥、一般 Bot 與各來源（ORBIT、QB、LB、BlackDiv 等）；RC176 的切換條件要連續 3 局、每局 3 分鐘以上、2 張地圖。 |
| 進度 | 下一步：RC199 驗收（Interchange 或 Sandbox 3 分鐘以上的 PIT 局；地圖上有一般 Bot 的一局）。 |


## RC199：跳下後停在終點前就算落地完成、「已經在 Drop 裡」要在 Drop 自己的路線上

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-26）附上 Interchange 的 raid 20261126-220839（RC198，4 隻 PIT 隊友，6.2 分鐘，PassThrough 開，地圖上有一般 Bot）與資料檔，要求完整分析後繼續做 RC199。使用者也說明：Sandbox 是藏身處，不是一般的遊玩地圖，驗收不用它。 |
| 分析 | 跨越 52 次，失敗 4 次，嘗試失敗率 7.69 %（目標 2 %），四次全部在同一條臨時 DropDown #1000001（起點在貨箱邊，沿你的路線走過貨箱頂 5.19 m，再跳下 0.45 m）。其他指標都達標：交接間隔 p90 0.71 s、排除排隊後的不動比例最差 2.5 %、自動傳送 1（就是這條 Drop 的一次）、卡住 0、外洩 0、主執行緒 0.277 ms。RC198 的兩個檢查都是 0（前進被送回、傳送後的失敗）。一般 Bot 這局沒有走到 link（沒有需要）。 |
| 原因 1（Knight 220.2 s、Leon 228.4 s、Ghost 242.7 s） | 三隻都從貨箱頂跳下、落在對面（along 4.56–4.64 / 5.19，高度就是終點的高度），但離終點還差 0.55 m 就被東西擋住。身體一直往前頂，`DropPolicy` 從來沒有讀到 0.3 s 的「站穩」，所以每次都跑滿 5 s 才 executeTimeout，再由仲裁器當作 partial 結束。其實它們早就落地在你走過的地方。 |
| 原因 2（Chris 229.5 s） | Chris 在貨箱旁邊的地面等，離起點 2.41 m、離 Drop 的直線 2.4 m，比起點低 0.46 m。RC173j 的 `InsideDrop` 只看「沿線多遠」與「比起點低多少」，把它當成「已經滑過邊緣、在 Drop 裡」，放行後直接從那裡開始；它一開始就算「落地」，又走不到貨箱另一邊的終點，fellShort，最後被傳送到對面。 |
| 修正 RC199 | (1) `DropPolicy.StalledLanding`：落地後在後半段（along ≥ 58 %）、1.2 s 沒有前進（被身體擋住是 3 s）、高度在終點下方 1.5 m 到上方 1 m 之間、橫向在落地範圍內 → 落地完成，不再等「站穩」。在 `Step` 裡排在「落到下一層」之後、站穩判斷之前；`DropExecutor.StalledLanding` 回報，`v2.agent.result` 的 drop 物件多了 `stalledLanding`。 (2) `DropPolicy.InsideDrop(along, length, dy, laneDistance)`：另外要求身體離 Drop 自己的路線（起點、run-in、終點；就是 Drop 執行器實際走的那條）在 `InsideMaxLaneMetres` 0.6 m 以內，在旁邊地面的不算。`AgentCrowd.BodyInsideDrop` 用 `dropRunIn` 量距離，被這條規則擋下時每次進場記一次 `DropInsideOffLine`。 |
| 計數 | 摘要 `rc199`：`dropStalledLandings`、`dropInsideOffLine`。分析器新增「RC199」一節：後半段落地後的 Drop executeTimeout（目標 0）、從 Drop 裡開始的跨越與結果、停住即完成的落地次數。 |
| 測試 | RC169 測試第 110 節：`StalledLanding` 的邊界（58 %、1.2 s／3 s、高度、橫向、NaN）；模擬落地後被擋住、垂直速度一直抖動的身體在停下後約 1.2 s 完成（不是跑到 Execute 時限）；穩定落地仍由原本的規則完成；停在前半段仍是 fellShort；`InsideDrop` 四個參數版用這局 Chris 的數字（along 0.33 / 4.02、低 0.46 m、離路線 2.3 m）是 false、RC173j 的滑過邊緣仍是 true；程式碼位置、計數、摘要、分析器、roadmap 的釘選；新規則不含地圖、位置、物件或 Bot 名稱。 |
| 實機要確認 | 1. 分析報告開頭是 1.0.1+RC199.SPT416。 2. RC199 一節：「Drop executeTimeouts after a landing on the far side」是 0；同一類 Drop 的「Landings completed where the body stopped」有次數。 3. 「Drop crossings that started inside the drop」裡沒有離起點 2 m 以上、結果是 failed 的。 4. 驗收矩陣的嘗試失敗率回到 2 % 以下。 |
| 下一步 | RC200：驗收。RC176 的切換條件要連續 3 局、每局 3 分鐘以上、跨 2 張以上地圖都達標。建議 Interchange 一局、bigmap（Customs）或其他一般地圖一局（不用 Sandbox，它是藏身處），各 5 分鐘以上，其中至少一局地圖上有一般 Bot。 |

## RC200：走不到的下一步，沿著你走過的路（麵包屑）走過去，不再改成追你

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-26）附上三局 RC199 的 log 與資料檔：bigmap 20261126-223825（8.2 分鐘）、bigmap 20261126-225916（10.2 分鐘）、Interchange 20261126-231248（12.8 分鐘），都是 1 隻 PIT 隊友（Ghost）、PassThrough 開。使用者說 Interchange 那局 Ghost 有一次沒有跟著跳下去，而是卡住後被傳送，要求完整分析後繼續做 RC200。 |
| 分析 | 兩局 bigmap：跨越 15 + 19 次，0 失敗、0 自動傳送，驗收矩陣全部達標。Interchange：跨越 17 次、0 失敗，但 1 次自動傳送（換算 3.12 / 4 隻 / 10 分鐘，目標 1）、排除排隊後的不動比例 4.5 %（目標 3 %）。RC199 的兩個檢查都是 0（後半段落地的 executeTimeout、從 Drop 裡開始）。RC176 切換條件：最新一局沒有達標，連續達標局數歸零。 |
| 原因（2581 – 2596 s） | 你從一個平台往下跑過一段碎石斜坡（中間兩次很短的騰空，錄製器不當成跳下，也不當成步行），再從斜坡尾端跳下 2.4 m（DropDown 第 20 段）。這段斜坡在 NavMesh 上和上方不相連。Ghost 在斜坡上方，`StagingUnreachable` 判斷走不到這個 Drop 的起點，就改成「追你」；追的路線是 PathPartial，只能走到斷開的邊緣就停下（2588 s 起不動），4 秒後看門狗先放掉路線，8 秒後把 Ghost 傳送到你旁邊。之前的反向 WalkThrough（第 19 段）也同樣被判走不到起點、改成追你。 |
| 修正 RC200 | 下一步的起點走不到時，先不追你，而是沿著你自己的麵包屑走過去：`TrailPolicy.ApproachLane` 從這一步的起點往回找（最多 15 m、麵包屑之間不超過 3 m、不越過前一段示範的終點），每 0.75 m 用 NavMesh 檢查一次（最多 10 次）身體能不能走到那個麵包屑；第一個走得到的，就從那裡沿著麵包屑到這一步的起點，當成一條 lane（Walk 執行器走，蹲的地方照蹲）。`TrailHost` 用 `ActivateApproach` 把這條 lane 當作目前的一步（沒有自己的示範，失敗時這一步仍然欠著），lane 走完後 `NextStep` 直接接這一步（`ApproachEpisode`，即使游標已經在這一步的起點之後）。每一步最多一條 lane；找不到走得到的麵包屑就照舊追你。 |
| 計數 | 新事件 `v2.trail.approachLane`（outcome：lane / noReachableBreadcrumb / laneRefused）；`v2.trail.chain` 多了 `approach`；`v2.trail.summary` 多了 `approach`（lanes、misses、repeats、chained）。分析器新增「RC200」一節：因起點走不到而改追的次數、之後 20 秒內同一隻被看門狗傳送的次數（目標 0）、lane 的次數與結果、接到下一步的次數與那一步的結果。 |
| 測試 | RC169 測試第 111 節：用這局的麵包屑 1541 – 1561 與第 20 段的起點，lane 從 1547 附近開始、終點就是起點；全部走不到、越過前一段示範、麵包屑斷開超過 3 m、超過 15 m 都沒有 lane；游標已過起點時這一步仍欠著但 `NextOwedAfter` 找不到（所以要記住 `ApproachEpisode`）；程式碼位置、計數、摘要、分析器、roadmap 的釘選；新規則不含地圖、位置、物件或 Bot 名稱。 |
| 不動比例 4.5 % | 36 個不動的快照裡，6 個是這次卡住；其餘幾乎都是你在 3 – 5 m 內開始走、PIT 自己的跟隨還沒啟動（movingFollowDistance 5 m）的時候，Bot Traversal 沒有接手。這部分 RC200 沒有改，列為下一步的題目。 |
| 實機要確認 | 1. 分析報告開頭是 1.0.1+RC200.SPT416。 2. RC200 一節：「followed by a watchdog teleport of the same bot within 20 s」是 0；如果有走不到的下一步，「Approach lanes」有次數，結果是 crossed，之後那一步也是 crossed。 3. 同樣的地方（從斜坡跑下去再跳下）隊友會跟著走下斜坡再跳。 4. 自動傳送回到每 4 隻每 10 分鐘 1 次以下。 |
| 下一步 | RC201：驗收（RC176 要連續 3 局、每局 3 分鐘以上、跨 2 張以上地圖都達標；不用 Sandbox）。同時看不動比例：如果仍主要是 PIT 在 5 m 內的停頓，再決定是讓 Bot Traversal 在你開始走時更早接手，還是讓驗收矩陣只算離你超過跟隨距離的不動。 |

## RC201：反方向走過一條很短的已發佈 link，不再被當成那條 link；驗收矩陣的不動只算離你超過跟隨距離的

| 項目 | 內容 |
|---|---|
| 起因 | 使用者（2026-11-27）附上 RC200 的 Interchange 20261127-094913（16.2 分鐘，1 隻 PIT 隊友 Ghost）的 log 與資料檔，說第一次 Ghost 仍然沒有跟著跳下去，而是卡住後被傳送；並要求驗收矩陣只算離玩家超過跟隨距離的不動。 |
| 分析 | 跨越 21 次、1 次 Attempted 失敗（4.76 %）、1 次自動傳送（2.47 / 4 隻 / 10 分鐘）、1 次卡住超過 8 秒、交棒煞車 3 次（14.29 %）、每幀 0.13 ms。舊的不動比例（排除排隊）3.8 %；改成只算超過跟隨距離（5 m）後是 1.1 %，達標。 |
| 原因（1665 – 1680 s） | 你從上層走下一條很短的已發佈 WalkThrough #33（0.69 m 長、高差 0.31 m；錄製器記成第 17 段，knownWay reverse）。`TrailEdges.SameCrossing` 只看兩端是否都在 1.5 m / 0.6 m 內，比 1.5 m 還短的 link 兩端對調也一樣成立，所以 trail 把「往上的 #33」當成這一步。#33 的起點在你走下去的那一側，Ghost 走不到（stagingUnreachable），RC200 的 approach lane 沿你的足跡把 Ghost 帶下去，接著 chain 又照 #33 往上走回去。Ghost 回到上層，下一步的 DropDown（第 18 段）下方沒有它走得到的足跡（noReachableBreadcrumb，10 次檢查），追你的路線 PathPartial 停在 NavMesh 邊緣，8 秒後被看門狗傳送。所有舊 log 中，RC200 那一局（20261126-231248）的第 7 段與第 19 段也是同一個錯誤（同一條 link、同一個方向，被判成 stagingUnreachable）；RC200 當時看到的是結果（走不到），不是原因。 |
| 修正 RC201 | `TrailEdges.SameCrossing` 加上方向：兩端對調後更吻合（平面 + 高差的距離和，差距超過 0.3 m，`Reversed`）就不是同一個跨越。兩端幾乎在同一點的 link 兩個方向一樣吻合，照舊；NaN 照舊。trail（`Resolve`）、路線抵扣（`NoteRouteCrossed`）、同路替代（`SameWay` / `StandIn`）與當下示範（`LiveDemonstrations`）都經過這個規則。已發佈的 link 本來就是單向（`bidirectional = false`），所以反方向的那一次會照你走的方向用自己的暫時 edge，當下示範也會把反方向記成新的一條。trail 在同一個位置跳過反方向的 link 時記一次 `v2.trail.reversed`（`SamePlaceReversed`），摘要多了 `reversed`（skipped、steps）。 |
| 驗收矩陣 | 使用者要求：不動只算 Bot 離你超過跟隨距離（session header 的 `movingFollowDistance`，預設 5 m）。分析器的 Follow KPI 多了 `playerMovingBotStillPercentBeyondFollow`（仍排除你的傳送與排隊），矩陣的門檻改成 `stillBeyondFollowPct` ≤ 3 %；排除排隊的比例（RC197 – RC200 的門檻）改為參考列。`gates` 改成 rc201，舊報告會重新分析。 |
| 其他項目（這版未改） | 失敗 1 次：1552 s 廂型車內的蹲姿 WalkThrough #16（6.23 m，學習稽核標為 body blocked along the lane），第 1 次從靜止開始蹲下後 1.6 秒沒有前進（noProgress），第 2 次從起點重來就過去了（在 8 秒保證內）。煞車 3 次全部是過完後在你 3.4 / 4.5 / 4.8 m 內交還為 Stop（nearLeader），都在跟隨距離內。 |
| 分析器 | 新增「RC201」一節：錄製器看到反方向走過已知 link 的示範數、其中被 trail 當成那條 link（含舊版被判 stagingUnreachable）的次數（目標 0）、跳過的反方向 link 與那一步的結果。 |
| 測試 | RC169 測試第 112 節：這局 #33 的兩端與第 15 段（往上）、第 17 段（往下）；兩端幾乎同點、NaN、偏 0.5 m 同方向、幾乎對調；同路替代；程式碼位置、事件、摘要、分析器、矩陣、roadmap 的釘選；新規則不含地圖、位置、物件或 Bot 名稱。RC197 的兩個釘選改為 RC201 migration。 |
| 實機要確認 | 1. 分析報告開頭是 1.0.1+RC201.SPT416。 2. RC201 一節：「taken by the trail as that link, the other way」是 0；如果你反方向走過短的已知 link，「passed over as reversed」有次數、那一步是 crossed。 3. Interchange 同一個地方（走下短的 WalkThrough、跑下斜坡再跳下），Ghost 第一次就跟著下來，不被傳送。 4. 驗收矩陣的 still % (beyond follow distance) ≤ 3 %。 |
| 下一步 | RC202：驗收（RC176 要連續 3 局、每局 3 分鐘以上、跨 2 張以上地圖都達標；不用 Sandbox）。煞車：交還時若你在 4 – 5 m 而且還在走，是否改成短路線而不是 Stop，或煞車只算跟隨距離外的；廂型車內蹲姿通道第一次從靜止開始的 noProgress。 |

## RC202：跨越後交還時，你在 4 – 5 m 而且還在走，改成一條短路線，不再原地停下

| 項目 | 內容 |
|---|---|
| 起因 | RC201 的分析：Interchange 20261127-094913 的交棒煞車 3 / 21（14.29 %，目標 5 %），三次都是跨越後以 nearLeader 交還為 Stop（你在 3.4 / 4.5 / 4.8 m）。使用者（2026-11-27）選擇：你在 4 – 5 m 而且還在走時，交還改成一條短路線。 |
| 修正 RC202 | `PitFollowerPolicy.AfterRoute(why, planar, combat, leaderSpeed)`：nearLeader、沒有在戰鬥、你在 4 m（`HandBackStopMetres`）以外、速度至少 1 m/s（`MovingLeaderFollowPolicy.LeaderMovingSpeed`，`NearLeaderRoutes`）時是 Route，也就是到你前方 2.5 m 的 plain 路線（`HandBackRoute`）；plain 路線不完整時照舊 Stop。4 m 以內、你站著、戰鬥中或不知道時照舊 Stop；其他原因不變。你的速度來自 `MovingLeaderFollow.LeaderSpeed`（每幀平滑過的平面速度）。 |
| 計數 | `v2.pit.handback` 多了 `leaderSpeed`、`nearRoute`；`v2.pit.summary` 多了 `nearLeaderRoutes`、`nearLeaderRoutesFailed`。分析器新增「RC202」一節：nearLeader 交還的方式、其中你在 4 – 5 m 且在走的次數與方式（舊版用足跡算你的速度）、Stop 之後 1 秒內的煞車。 |
| 預期 | 這一局三次裡，只有 1715.7 s（4.8 m、2.3 m/s）符合；那一次之後的判斷是 plainPartial，plain 路線可能不完整，會照舊 Stop。1615.4 s 你正在爬上去（平面速度低於 1 m/s），1547.4 s 是 3.4 m。bigmap 20261125-150550 有 3 次符合（Leon 4.8 / 4.1 / 4.8 m）。少量跨越的局，1 次煞車就是 4 – 5 %。 |
| 測試 | RC169 測試第 113 節：4.8 m / 2.3 m/s 是 Route；站著、3.4 m、戰鬥、NaN、無限遠是 Stop；邊界 4 m 與 1 m/s；其他原因不變；程式碼位置、計數、事件、分析器、roadmap 的釘選；新規則不含地圖、位置、物件或 Bot 名稱。 |
| 實機要確認 | 1. 分析報告開頭是 1.0.1+RC202.SPT416。 2. RC202 一節：「4 - 5 m away and moving」的次數大多是 Route；「Brakes within 1 s after a nearLeader Stop」變少。 3. 隊友過完 link 後，你還在走時不會先停一下再追。 |
| 下一步 | RC203：驗收（RC176 要連續 3 局、每局 3 分鐘以上、跨 2 張以上地圖都達標；不用 Sandbox）。 |

## RC203：站著的你身旁停下不算煞車；失敗以一次經過計；往上爬的 Walk 算有進展；起跳區間在一個 tick 內跳過會記錄

| 項目 | 內容 |
|---|---|
| 起因 | RC202 的三局（PIT、1 名隊友）：Interchange 20261127-112122 嘗試失敗 1 / 18（5.56 %）、bigmap 20261127-113512 未嘗試 4.0 / 10 分鐘、factory4_day 20261127-114828 交棒煞車 2 / 5（40 %），其餘指標都達標。 |
| factory | 兩次「煞車」都是過完 Vault 後 nearLeader 交還為 Stop，你站著（0.0 / 0.02 m/s），距離 3.2 / 4.8 m：隊友落地後在站著的你身旁停下，就是跟隨要它做的事。修正：`PitFollowerPolicy.IntendedStop(why, mode, leaderSpeed)`（nearLeader、Stop、速度已知且低於 1 m/s、不在戰鬥）時，`PitTrailDriver` 記下時間；1 秒內（`IntendedStopSeconds`）的跨越結果 `rejoin.intendedStop = true`、`brake = false`，另計 `IntendedStops`。行為不變，是量法修正。 |
| bigmap | 4 次都是同一個一般 Bot 在同一處：Jump #89 從 routeChain 接手，起跳區間（起點前 0.21 m 到過點 0.16 m）在一個 tick 內被跳過（70 tick 都是 early，下一 tick 已過點 0.33 m）→ jumpTakeoffMissed；梯子換成同處的 Vault #126，接近時掉到下層，Restage / RetrySame 都 approachStalled，3 秒內繞路（在 8 秒保證內）。修正：(1) 分析器的未嘗試 / 嘗試失敗以一次經過計（恢復步驟進行中的失敗，`step` 不是 null，屬於同一次），每一步的次數變成參考列 `noAttemptStepsPer10Min`；(2) `JumpForwardPolicy.TakeoffSkipped` 只記錄（`jump.takeoffSkipped`、`missedFrom`、`missedTick`），下一局才知道是身體一個 tick 內被推過去，還是別的原因。 |
| Interchange | 蹲姿 WalkThrough #1000010（往上 0.69 m、水平 0.77 m）：身體頂著台階的面，1.5 秒內上升 0.14 m，但沿 lane 沒有前進（-0.11 → -0.12），noProgress 失敗；同一點重來 0.7 秒就過了（上一局 #16 也一樣）。修正：`WalkPolicy.Climbed(bestY, y, laneTop)`：lane 往上時，身體比目前最高點再高 4 cm（`ClimbStepMetres`）、而且還在 lane 最高點 10 cm（`ClimbBelowTopMetres`）以下，也算進展，重設 noProgress 計時。最多 (最高點 − 起點) / 4 cm 次，身體不再上升就照舊失敗。失敗事件多了 `walk.climbs`、`walk.rise`。 |
| 計數 | `v2.agent.summary` 多了 `rc203 { intendedStops, walkClimbs, jumpTakeoffsSkipped }`；`v2.pit.summary` 多了 `intendedStops`；`v2.pit.handback` 多了 `intendedStop`；`v2.agent.result` 的 `walls.climbs`。分析器新增「RC203」一節；矩陣 gate 改成 rc203，舊報告會重新分析。 |
| 預期 | 用新量法重算這三局：bigmap 未嘗試 1.0 / 10 分鐘（達標）、factory 煞車 0 %（達標）；Interchange 的嘗試失敗是真的，要看實機：往上爬算進展後，第一次就過的機會應該提高，但沒有逐幀資料，不能保證。 |
| 測試 | RC169 測試第 114 節：IntendedStop 的各種情況與 1 秒窗；LaneTop；Climbed（這一局的上升 3 次、平的 lane、接近最高點、不到 4 cm、NaN、次數上限）；TakeoffSkipped；程式碼位置、計數、事件、分析器、矩陣、roadmap 的釘選；新規則不含地圖、位置、物件或 Bot 名稱。 |
| 實機要確認 | 1. 分析報告開頭是 1.0.1+RC203.SPT416。 2. RC203 一節：intended stops 與 brakes left；Walk climb progress 的次數；Walk noProgress stalls 的 rise / climbs；Jump 的 takeoffSkipped。 3. 蹲著爬上車斗那種 WalkThrough，第一次就過。 |
| 下一步 | RC204：驗收（RC176 要連續 3 局、每局 3 分鐘以上、跨 2 張以上地圖都達標；不用 Sandbox）。 |

## RC204：從 Walk lane 掉到下層時，從所在的那層繼續走；備用連結只用同一層的；搆不到的步驟改從前一步走過去

| 項目 | 內容 |
|---|---|
| 起因 | RC203 的兩局（PIT、4 名隊友）：Interchange 20261129-134933（19 分鐘）嘗試失敗 5.68 %、未嘗試 5.8 / 10 分鐘、teleport 6.33、卡住超過 8 秒 3 次，未達標；bigmap 20261129-141214（8 分鐘）只有卡住超過 8 秒 1 次未達標。Interchange 的失敗全在同一處（一個高台，旁邊有窄邊；西側地面要 Climb 或 Jump 上去，從西側走 NavMesh 到東側要繞 188 - 196 m）。 |
| 退後重來（6 次） | 軌跡鏈從 Jump（地面 → 窄邊，落點在窄邊邊緣）直接接一段折返的 Walk（窄邊 → 台面）。身體帶著 Jump 的 2.5 - 2.7 m/s 滑出窄邊，落回下方地面（比 lane 低 1.08 - 1.11 m）。原本的「掉出走廊」門檻是 1.5 m，所以沒有觸發；Walk 對著上方的面推了約 2.5 秒才 noProgress，梯子接著 RestartFromStart：走回在窄邊上的 staging（approachStalled），換同樣在上面的備用連結，最後 teleport。這就是你看到的「執行到一半退後重新執行」。修正：`WalkPolicy.FellOffLane`：身體著地、比所在處的 lane 低 0.8 m 以上（`FellOffBelowCorridorMetres`），而且比 lane 最低點和自己的起點都低 0.5 m 以上（`FellOffBelowLaneMetres`），立即判定 `fellOffLane`（原因 LandingInvalid）。梯子的第一個決定（在 lane 內續走與身體側別之前）：從身體到你（一般 Bot 是到目的地）的 NavMesh 路徑短（`FailureLadder.ShortWayOn`：不超過直線 × 2.5 + 10 m），就 RouteAround 從所在的那層繼續；否則直接最後一步（隊友 teleport 到遠端，一般 Bot 釋放）。絕不 RestartFromStart、AlternateTemplate、RetryTransient、Restage、Unstick。 |
| 排隊的隊友繞遠路（8 次） | 梯子的 AlternateTemplate 和 Jump 的替代連結（jumpStandIn `outOfRange`）選到 staging 在上一層的 WalkThrough（高 0.64 - 1.21 m，NavMesh 要繞 190 m）。結果是接近卡住後 teleport，或真的去走那 196 m。修正：`FailureLadder.AlternateOnFoot(plainPath, planar, dy)`：備用連結的 staging 必須走得到。有 NavMesh 路徑時，長度不超過直線 × 2 + 8 m（`AlternateDetourScale` / `AlternateDetourSlackMetres`）；身體不在 NavMesh 上（在連結裡）時，要在高低差 0.5 m、距離 4 m 以內（`AlternateLevelDy` / `AlternateNearMetres`）。`FindAlternate` 與 `FindRunUpStandIn` 都套用，拒絕的次數計入 `alternatesOffFloor`。 |
| 游標跳過剛記下的步驟（1 次，188 m） | 隊友 Chase（plainPartial）把游標移到你最新的麵包屑（2100）；60 ms 後才記下那一步（WalkThrough 2099 - 2100，台面 → 窄邊），所以它在游標後面。被欠的是下一步（從窄邊 DropDown），staging 在窄邊上，搆不到，於是 Chase，走 NavMesh 繞了 188 m。修正：`TrailPolicy.StepBefore`：被欠的步驟 staging 搆不到，而且 RC200 的接近 lane 也不成時，找通往它的那一步（終點離它的入口 2 m、高差 1.5 m 以內，最多晚 2 個麵包屑開始，中間你沒有離開，`LeftBetween`）。那一步的 staging 走得到，就先欠那一步（每個被欠步驟只試一次，記 `v2.trail.stepBefore`）。 |
| 計數 | `v2.agent.summary` 多了 `rc204 { alternatesOffFloor, fellOffLane, fellOffRoutedOn, fellOffTeleported, stepBeforeOwed }`；`v2.trail.summary` 多了 `stepBeforeOwed`；新事件 `v2.trail.stepBefore`。分析器新增「RC204」一節（掉出 lane 與後續、備用連結 4 秒內接近卡住、改欠前一步）；矩陣 gate 改成 rc204，舊報告會重新分析。 |
| 預期（誠實說） | 這三種情況以後不會再退後重來，也不會再去繞 190 m，但 teleport 不一定會變少：掉下去而你在另一側時，最後一步仍是 teleport（只是 0.1 秒就決定，不再先繞 5 - 8 秒）。滑出窄邊本身（EFT 的慣性）這版沒有處理；要看實機的 `fellOffLane` 次數，決定下一版要不要在 Jump 接 Walk 時先煞車。bigmap 那一次卡住超過 8 秒不在這版範圍。 |
| 測試 | RC169 測試第 115 節：LaneLow；FellOffLane（這局的掉落、在空中、走向 lane 起點、不到 0.8 m、往下的 lane、起點一樣低、NaN）；梯子（短路 → RouteAround、長路 → Teleport / 釋放、RouteAround 失敗 → 最後一步、絕不 Restart / Alternate / 續走）；ShortWayOn；AlternateOnFoot（這局的 4 個 staging、同層保留）；StepBefore（這局的兩步、你中途離開、太遠、另一層）；程式碼位置、計數、事件、分析器、矩陣、roadmap 的釘選；新規則不含地圖、位置、物件或 Bot 名稱。第 114 節的 gate 釘選依規則遷移到 rc204。 |
| 實機要確認 | 1. 分析報告開頭是 1.0.1+RC204.SPT416。 2. RC204 一節：Walk falls off the lane 與後續（routedAround / teleported）、alternates 接近卡住應該是 0、steps before。 3. 立交橋那個高台：隊友不再走回上面再 teleport，排隊的隊友不再繞一大圈。 |
| 下一步 | RC205：驗收（RC176 要連續 3 局、每局 3 分鐘以上、跨 2 張以上地圖都達標）。Sandbox 是中心區（Ground Zero），可以用來測試。 |

## RC205：釋出準備：F12 改寫給一般玩家、測試工具改為進階設定、BT 自己的「抑制所有 Bot 生成」

| 項目 | 內容 |
|---|---|
| 起因 | RC204 的三局（PIT）：Interchange 20261129-152349、bigmap 20261129-153948、bigmap 20261129-154716。Interchange 與第二局 bigmap 全部達標；第一局 bigmap 未達標，原因是一條試用 DropDown（玩家示範，證據少於 Drop 的 2 次門檻，以試用 link 發佈）：隊友執行逾時 → 從起點重來 → noProgress → teleport。使用者準備釋出模組，要求 F12 改成適合一般玩家閱讀的格式、測試工具只在進階設定顯示、加入抑制所有 Bot 生成。 |
| 失敗的試用 link 會怎樣 | 失敗當下 `TrialLinkPolicy.Withdraws` 就把它從 NavMesh 撤下（v2.trial withdrawn），這局之後沒有 Bot 再用它；它在前一局已失敗 1 次，合計 2 次，下一局（bigmap 20261129-154716）發佈時被 `trialFailedTwice` 擋下。它沒有被刪除，仍留在候選裡；只有 Bot 成功穿越或原生成功累積到門檻才會再變成正式 link。排在它後面的兩名隊友那局各等了 20 - 24 秒（卡住超過 8 秒 2 次），之後不會再發生。 |
| F12 改寫 | `ConfigurationManagerAttributes` 新增 `IsAdvanced`（ConfigurationManager 勾選「Advanced settings」才顯示）。「Bot Traversal Test Tools」整段 20 個設定全部是進階設定。主區段：01 Traversal、02 友軍互相穿透、03 Debug Log、06 移動中跟隨距離、07 / 07b - 07d 其他 Bot、09 / 10 碰撞讓位維持顯示；04 Log 詳細度、05 除錯疊加層、08 私有 NavMesh Link、12 視為 NavMesh 已改變改為進階。所有說明改寫成玩家看得懂的句子，不再出現 RC 版號、事件名稱或程式呼叫。設定的鍵名不變，玩家原本的設定值保留。 |
| 抑制所有 Bot 生成 | F12 Test Tools「01b 抑制所有Bot生成」（預設關，不需要開 01）。BT server 元件新增 `/bottraversal/spawns/suppress` 與一個 prefix：`BotController` 上所有公開、接收 `GenerateBotsRequestData` 的方法（依形狀找，不寫方法名稱、不寫版本；SPT 4.1.6 只找到 `Generate`），開啟時清空請求的條件，server 回傳沒有 Bot。設定依遊戲 session 保存，只影響發出請求的 session（Fika host 或單機），Fika client 的設定不會改到 host 的 raid。F12 測試 Bot 走 `/bottraversal/testbot/generate`（直接呼叫受保護的 `GenerateBotWaves`），PIT 隊友走 PIT 自己的路由（`BotGenerator`），兩者都不受影響。客戶端（`SpawnSuppression` / `SpawnSuppressionPolicy`）：設定改變時立刻送出；失敗後每 15 秒重送；開啟時在 raid 外每 30 秒重送一次（server 重啟後也會知道）；關閉而且 server 從沒回應過（沒有安裝 server 元件）就不再送。session header 記錄 `spawnSuppression`（設定、server 狀態、hook 數）；找不到生成呼叫時 log 會說明這個 SPT 版本無法抑制。 |
| 釋出清理 | 移除所有對其他模組非公開版本的參照：原始碼、註解、session header 欄位、分析器與驗收矩陣的欄位、QA 證據 log 的相關行（同時更新各 overview / contract 釘住的 SHA-256）、文件；刪除只供非公開版本使用的豁免資料夾與它的反射呼叫。測試 Bot 不被 ABPS 清掉改為只靠 BT 自己的 `AttemptToDespawnBot` prefix。驗收矩陣的那一欄改成「no spawns」（這局是否抑制生成），不列入必須涵蓋的格子。 |
| 驗證 | 測試新增第 116 節（送出規則的真值表、server 依形狀 hook 與依 session 套用、20 個測試工具設定全為進階、34 段 F12 說明沒有開發用字、全部原始碼 / server / QA 腳本 / 證據 log / 文件的清理掃描、不含地圖或角色名稱）；遷移 4 個矩陣 gate pin 與 2 個 F12 說明 pin。 |
| 注意 | git 歷史（先前的 commit）仍保有被移除的內容。公開原始碼時請用不含 `.git` 的匯出，或另開新的 repository。BT server 元件這版有更新，需要重新安裝 `BotTraversalServer/dist/BotTraversalServer`。 |
| 下一步 | RC206：釋出前驗收。確認 F12 一般 / 進階顯示、01b 開啟後只有測試 Bot 與 PIT 隊友出現、關閉後恢復；再跑 RC176 的連續 3 局達標。 |

## RC206：追趕不再越過你還在走的那一步、已知 link 旁邊走一步不再當成跨越、要繞遠路才到得了的起點當成搆不到；F12 預設改成一般遊玩用

| 項目 | 內容 |
|---|---|
| 起因 | RC205 的三局（PIT）：Interchange 20261129-165216、bigmap 20261129-170302、factory4_day 20261129-171030。BT 自己的抑制生成正常。使用者回報海關的小門 WalkThrough 與崎嶇 WalkThrough 都有隊友繞遠路，並要求 F12 預設符合一般遊玩：測試工具全關，BT、隊友讓位、全 Bot 使用 link 預設開啟。 |
| 小門（bigmap 1084.1 s） | 一名隊友在沒有欠的步驟、沒有 plain 路可到你身邊時做了 Chase（plainPartial），游標從 921 直接退休到最新足跡 1080。這時你正在穿過小門：門的 WalkThrough（足跡 1077 - 1078）和門後的 DropDown（1078 - 1080）在這個決定之後 0.0 - 0.1 s 才登記，兩段的終點都已經不大於游標，所以誰也不欠它們。看門狗放掉追趕後，下一個決定是在 plain NavMesh 上跟你（onMeshDetour：plain 220.6 m，足跡 50.9 m），隊友繞了遠路。另外三名隊友都走了臨時 edge 1000019 / 1000018。 |
| 修正 A | `LeaderRecorder.OpenFromSequence`：你還在進行中的示範（WalkThrough 的 walk run、DropDown、Jump、Vault / Climb，還沒登記）最早的足跡編號，沒有時是 int.MaxValue；經 `LeaderCapture.OpenFromSequence` 讀取（讀舊學習器時是 int.MaxValue）。`TrailPolicy.RetireTo(leaderSeq, openFrom)`：Skip / Chase 只把游標退休到最新足跡，或進行中示範的前一個足跡。那一段登記後就會被欠。`v2.trail.skip` / `chase` 的 `cursorTo` 是實際值，多了 `heldOpen`（少退休幾個足跡）；`v2.trail.summary` 多了 `retiresHeldOpen`。只改退休，`AdvanceCursor` 不變（身體還是依足跡前進）。 |
| 崎嶇 WalkThrough（bigmap 1084 - 1134 s） | 你站在已發佈 WalkThrough #164 的出口那一側，從 (-208.13, -30.26) 走了 1 m 到 (-208.0, -31.25)。`KnownWalk` 把它配對成 #164 的正向跨越：較舊的足跡離 link 起點 1.32 m，在 1.55 m 的半徑內。三名隊友直接 Skip（plain NavMesh 就走得到）；Knight 之後決定 Cross #164，staging 在 link 起點（下方那一側），直線 7.6 m，plain NavMesh 卻要繞約 100 m。它跑完那一圈，1134.4 s 以 trackingTimeout 放掉。 |
| 修正 B | `KnownWalk` 找到入口足跡之後，若 link 不是蹲姿 link，先查 plain NavMesh 從入口足跡到這個足跡的路：`CapturePolicy.KnownWalkedShort(complete, length, direct)`（完整而且不是捷徑，`Shortcut` 的 1.6 倍 / +3 m）就不算跨越，記 `KnownWalkedPlain`，看下一條 link。蹲姿 link 例外，因為它存在的原因就是姿勢。`v2.demo.summary` 的 capture 多了 `knownWalkedPlain`。 |
| 修正 C（保險） | 要繞遠路才到得了的 staging 也算搆不到：`TrailPolicy.StagingDetour(complete, pathLength, straight, trail)`：plain 路比直線與足跡路線兩者較長者的 3 倍再加 10 m 還長。`TrailHost.StagingUnreachable` 新的三參數版本用 `PlainPath.corners` 算長度，足跡路線由 `TrailTo(body, cursor, owed.StartSeq)` 算；只用在被欠那一步的兩個檢查（含 chain head 讓位後的那一步），RC204 的前一步維持原本規則。被拒之後交給 RC200 的 approach lane、RC204 的前一步或 Chase。`v2.trail.summary` 多了 `stagingDetours`。 |
| F12 預設 | 02 友軍互相穿透：開 → **關**（09 碰撞讓位與 10 才會作用，排隊與讓路是正常遊玩的行為）。07 Core v2 範圍：TestBotsOnly → **AllNonPit**（所有 Bot 都用學到的 link，07c 0 = 整張地圖、07d 最多 40 隻）。07b 一般 Bot 戰鬥中使用 link：關 → **開**。01 Traversal 原本就開。Test Tools 全部原本就關（01、01b、04、17、18、19）；10 對感染者友好維持開：它是保護，01 關閉時不做任何事。說明文字的「(default)」一起改。BepInEx 只在建立新設定檔時套用預設值：已經有設定檔的玩家保留自己的值，要用新預設請在 F12 手動改，或刪掉 `BepInEx/config` 裡 Bot Traversal 的設定檔。 |
| 觀察，未修 | Interchange：蹲姿臨時 Drop 1000001 executeTimeout 兩次（姿勢沒到），Chris 在隊伍裡等了 15 - 21 s；Climb 1000010 queueStalled 2 次、approachStalled 1 次。factory：PIT 自己的跟隨中，隊友多次卡在 EFT 的 DoorInteraction（BT 這邊是 nothingHeld），看門狗傳送 2 次。bigmap：無嘗試失敗 4 次 / 10 分鐘（#88 jumpTakeoffMissed 2 次、approachStalled、vaultEntryNotAcquired）。 |
| 驗證 | 測試新增第 117 節（`RetireTo` 真值表、小門的重播：舊的游標 1080 誰也不欠，新的 1076 欠 WalkThrough 與 DropDown；`KnownWalkedShort` 與 `StagingDetour` 的邊界、接線 pin、F12 預設 pin、分析器與矩陣、不含地圖或角色名稱）；遷移 StagingUnreachable 呼叫、游標退休、07b 預設、07 說明與 6 個矩陣 gate pin。 |
| 下一步 | RC207：實機驗收 RC206（小門與崎嶇 WalkThrough 不再繞遠路、`heldOpen` / `knownWalkedPlain` / `stagingDetours` 的數字合理），再看蹲姿臨時 Drop 的 executeTimeout 與 factory 門的 DoorInteraction。 |

## RC207：Drop 落在你之後走過的足跡上算落地完成；短跳穿過已發佈的 WalkThrough 記成它的跨越

| 項目 | 內容 |
|---|---|
| 起因 | RC206 的一局（PIT）：bigmap 20261129-192123。BT 自己的抑制生成正常。使用者回報雙木板 WalkThrough 第一次所有隊友都往後回頭幾步才繼續走，小門 WalkThrough 有一次隊友撞牆找不到入口。RC206 的 heldOpen 在 337 s 的 #198 Cross 正常作用。 |
| 雙木板（310 - 327 s） | 你從上層衝下木板，第 6 個示範是 DropDown，臨時 edge #1000006：staging (352.52, 4.29, -111.09)，settle (351.82, 2.87, -108.62) 在斜坡中間，出口不在 NavMesh 上。四名隊友都沒有離地，沿斜坡走過 settle 到木板底 (350.9, 0.85, -104.73)，離你的足跡 617 只有 0.25 m。`DropPolicy` 看到比 settle 低 2 m（超過 1.5 m 的 settle 窗）、`LowerLandingAccepted` 的兩個條件都不成立（不是 chain 後面一步的終點、0.35 m 內沒有 NavMesh），判 landingInvalid；arbiter 的 UnstickToNearestEnd 把每個人送回 2.5 m 上面的 settle，laneBack #2000001 再帶下來。分析器的 back-step 在 314.5 / 318.9 / 323.0 / 327.1 s 都對得上。 |
| 修正 A | `TrailPolicy.WalkedOnAt(points, fromSeq, stopSeq, body)`：這一步之後（Seq > fromSeq）、你下一個示範之前（`NextStartAfter`）、12 m 足跡以內，平面 0.6 m 內、身體比足跡高不超過 0.5 m、低不超過 0.4 m 的最新足跡，沒有時 -1。`TrailHost.LandedAhead`（`AgentRecovery.LowerLandingOk` 用它當 chain-end 條件）在 `ChainLandedAt` 之後也問 `WalkedOnAt`：落在你自己走過的路上就是落地完成（LandedBelow）。`TrailHost.NextStep` 在 `SkipLandedSteps` 之後呼叫 `SkipWalkedOn`：游標移到那個足跡，lane back 從那裡開始，不再走回 settle。記 `v2.trail.walkedOn`，`v2.trail.summary` 多了 `walkedOn`。 |
| 小門（594 s） | 第 29 個示範是 DropDown：(-208.33, 0.19, -29.82) → (-209.55, 0.08, -28.6)，dy -0.11，配到匯入的 DropDown #311（同一位置，沒有發佈）。隊友拿到臨時 Drop #1000029，staging (-208.3, 0.14, -29.9)、settle (-210.91, -0.13, -28.4)，直線斜著約 30° 穿過門口：Chris、Leon、Ghost 都 fellShort（側向 0.6 - 0.85，Fence_concrete），Chris 再走 AlternateTemplate #800018 noProgress，之後傳送；Leon、Ghost 直接傳送。已發佈的 WalkThrough #171：entry (-208.223, 0.158, -30.038) → exit (-208.7, 0.133, -29.072)。你的起點離 entry 0.24 m，終點離 exit 0.97 m 而且在 exit 之後（沿 link 1.878 / 長 1.077、側向 0.55），RC190 的 0.85 m 兩端規則不收。 |
| 修正 B | `LeaderRecorder.UpdateDrop`：短落地（`KnownDropCandidate` 或 `SmallDrop`）先試 `KnownHop`：plain NavMesh 從起點到終點不完整或是捷徑（`CapturePolicy.Shortcut`）時，問 `KnownShort`（已發佈的 WalkThrough），配到就記成那條 link 的跨越，並抑制接著的 walk 記錄；再輪到 `KnownDrop`（匯入的 DropDown）。`v2.demo.summary` 的 capture 多了 `knownHops`。 |
| 修正 C | `CapturePolicy.KnownShortCrossing`：終點在 exit 的 0.85 m 內，或在 link 出口之後（沿 link 超過長度）而且在那個方向原本的走路半徑內（正向 1.85、反向 1.55）。起點仍要在 entry 0.85 m 內，側向、高度規則不變，從 link 中間開始或在中間結束仍不算（RC190）。 |
| 驗證 | 測試新增第 118 節（`WalkedOnAt` / `NextStartAfter` 的木板重播與界限、`DropPolicy` 沿斜坡的模擬：舊 landingInvalid、新 LandedBelow 完成；小門 #171 的重播：新的是正向跨越、反向不是；RC190 的回歸：中間開始、短 1.3 m、超出 2 m、側向 1.3 m、高 1 m 都不算；接線 pin、分析器與矩陣、不含地圖或角色名稱）。版本 pin 與矩陣 gate 遷移到 RC207。 |
| 下一步 | RC208：實機驗收 RC207（雙木板不再回頭、小門走 #171、`walkedOn` / `knownHops` 的數字合理、Drop landingInvalid 接近 0），再看蹲姿臨時 Drop 的 executeTimeout 與 factory 門的 DoorInteraction。 |

## RC208：沒有落差的 Drop 走到對面就完成；一起追你的隊友不互相讓路；過時路線最快 1.5 s 重算；animatorFrozen 只看畫面上的

| 項目 | 內容 |
|---|---|
| 起因 | RC207 的三局（PIT 1.1.3、4 名隊友、Fika host、PassThrough 關、抑制生成）：bigmap 20261129-201415（7.8 min）、Interchange 20261129-202507（10.2 min）、factory4_day 20261129-203803（4.6 min）。使用者回報測試沒看到問題，要求英文 API 文件與釋出評估。RC207 的修正有作用：walkedOn 58 / 25 / 7、Drop landingInvalid 0。LogOutput 沒有 BT 例外。 |
| 試用 DropDown（Interchange 886 - 902 s） | 試用 link #800005 `v2place:DropDown:-1383,278,1678>-1395,271,1691`：示範落差 0.66 m，入口離最近的 NavMesh 0.89 m（dy -0.66，entryOffNavMesh）。agent 的 staging (-140.09, 27.11, 169.41) 與 settle (-140.32, 27.11, 170.02) 都在下層，長 0.65 m。Chris 從 staging 出發沿著走，fall 0.0、along 0.77 → noProgress → RestartFromStart → ReturnAndRouteAround → Teleport；Ghost 走到 along 1.85（超過終點 1 m）→ fellShort → 繞路。`DropPolicy` 的 HasDescended 要 staging 以下至少 0.14 m，永遠成立不了。 |
| 修正 A | `DropPolicy.LevelArrival(stagingY, settleY, bodyY, along, length, lateral)`：staging 比 settle 高不到 `MinDescentMetres`（0.14 m）、along ≥ 58 %、身體在 settle 上方 0.14 m 內／下方 1.5 m 內、側向在落地範圍內 → 完成（`Result.Level`）。在 walk-off 階段、走過終點的 fellShort 之前判斷。真的有落差的 Drop 不會被判成 level（下降過的身體走 Landed 規則）。`DropExecutor.Level`、結果的 `drop.level`、`AgentHost.DropLevelArrivals`。 |
| 衝刺時讓路（Interchange 1086.9 - 1096.8 s） | 你以 4 - 5 m/s 衝刺離開；Ghost 在 1086.9、1090.3、1092.8、1094.4 s 為 Knight／Chris 讓路（reason contact、雙方都是 Moving，每次 1.3 - 1.7 s，都從 `YieldController.StartYield` 的 BotMover.Stop 開始）。看門狗第一階段時你已在 24 m 外（nothingHeld），第二階段 27 m 傳送。 |
| 修正 B | `YieldPolicy.ChaseTogether(self, other, player)`：雙方都是 Moving、都至少 `MovingSpeed`、方向在 60° 內（`ChaseSameWayCos` 0.5），你至少 1 m/s（`ChaseLeaderSpeed` = `MovingLeaderFollowPolicy.LeaderMovingSpeed`）、離 self 至少 3 m、行進方向離開 self → 不讓路。`YieldController.EvaluateNew` 在 `YieldPolicy.Decide` 之前判斷，計數 `ChaseContactsSkipped`。 |
| 原地打轉（factory 1619 - 1628 s） | 你從二樓跑下樓梯（4.5 - 5 m/s）；Ghost、Leon（還有 Chris）留在二樓的房間，mover 有路線、狀態 Run，但每秒只前進 0.2 - 0.3 m。`MovingLeaderFollowPolicy` 的 ForceStaleTarget 每 0.45 s 強制 PIT Follow 一次（Ghost 8.9 s 20 次、Leon 8.5 s 17 次）；樣本裡每次之後約 0.2 s Idle，輸入方向轉一圈，3 s 轉 479°。讓路在 1618.75 s 就結束了。看門狗第一階段 nothingHeld，第二階段兩人都傳送到樓下。 |
| 修正 C | `MovingLeaderFollowPolicy.StaleRefreshSeconds` 0.5 → 1.5 s：目標過時（>3 m）的路線最快 1.5 s 才再強制重算。沒有路線（ForceIdleMover）、PIT 自己的節奏（ForceDecisionDue）仍然立刻強制，最短間隔 0.25 s 不變。 |
| 診斷 | RC207 三局的 motion 視窗有 288 / 509 / 308 個 animatorFrozen（55 - 85 %）；畫面外的凍結比例 34 - 61 %、畫面上 15 - 31 %（RC203 - RC206 的局在畫面上是 0.2 - 13 %）。RC207 沒有改動畫相關的程式。這個判斷排在最前面，蓋掉了 circling 等其他訊號。`MotionQualityPolicy.FrozenVerdict(frozenOnScreen, onScreen)`：至少看到 0.5 s、凍結超過四分之一才是 animatorFrozen；視窗多記 `animatorFrozenOnScreen`。 |
| 其他 | 英文 API 文件 `docs/Api-ForModAuthors_en.md`（ApiVersion 3：查詢、事件、Suppress、簡易／完整移動模組登記、OpenPathScope、v3 寫入守衛、Fika 的 `VaultInjected`、版本歷史）。RC207 的 commit 誤收的 `QA/CorridorIntegrity/Mutants/`（906 個檔）移出版本控制並加進 `.gitignore`。 |
| 驗證 | 測試新增第 119 節（#800005 的 level 重播、`LevelArrival` 的界限、真正的 Drop 不受影響；`ChaseTogether` 的正例與 10 個反例；1.5 s 的重算間隔與仍會立刻強制的兩種情況；畫面外凍結不算、畫面上凍結算；接線 pin、summary 的 rc208、分析器與矩陣、文件、不含地圖或角色名稱）。RC160 的重算間隔 pin、第 5 節「從沒掉下去」的 pin、第 118 節 START_HERE pin 遷移；矩陣 gate 遷移到 RC208。 |
| 下一步 | RC209：實機驗收 RC208（衝刺與下樓時看門狗傳送變少、`chaseContactsSkipped` 合理、`level` 的 Drop 沒有失敗、animatorFrozen 變少），再看 Jump #88／#20 起跳失敗、Climb #31 走不到起點，以及戰鬥、Sandbox、單一隊友、沒裝 PIT 的一般 Bot 這些還沒測過的情境。 |

## RC209（2.0.0）：已接通的 leg chain 不發佈；chain 中途保留通道；NavMesh 外不退後；起點下方不重試；一起追趕不讓路；空中不中斷追趕；隊友的門

| 項目 | 內容 |
|---|---|
| 起因 | RC208 的兩局（PIT、4 名隊友）：Interchange 20261129-214646、factory4_day 20261129-220202。使用者回報：Interchange 隊友執行後沒跟上、回退、繞遠路；工廠隊友有時卡住、緩慢移動、亂傳送，而使用者只走在 NavMesh 到得了的地方。要求檢查是否學到錯誤資料、找出沒提到的問題，並把版本升到 2.0.0。 |
| leg chain（Interchange） | 當局合成的 #700007 = DropDown #46（落到不在 NavMesh 上的貨車平台）+ Climb #43（再爬上去），兩端已由 #50 接通。隊友依序跳到平台上；第二個為讓出 #43 的通道，`WaitSpotPlanner.TryRetreat` 給了平台旁低 0.66 m 的凹處（769.8 s），從那裡 plain 路線長 194 m；Ghost／Leon 在 763.96／773.5 s 的 NoAttempt 失敗走 RetrySame 撞進台階，再 RouteAround 194 m（你只在 20 m 外）。最後一步的傳送會傳回 NavMesh 外的 staging。 |
| 修正 A0 | `LegChainPolicy.AlreadyJoined(isChain, pathComplete, pathLength, straight)`：`PrivateLinkPublisher.TryPublish` 在 `NavMesh.AddLink` 之前，在 `NavQueryObserver.Scope(LinkRules.AllAreasMask)` 內用已發佈的 link 算兩端的路；完整且 ≤ 直線 × 1.25 + 1 m → 不發佈（`linksAlreadyConnect`），計數 `ChainsAlreadyJoined`（`link.publish` 與 summary）。chain 在所有單一 link 之後發佈，所以這時單一 link 都已經在 NavMesh 上。 |
| 修正 A1 | chain 中途保留：`AgentTrail.ContinueLeg` 在 `LeavePortal("legChain")` 之前記下這一段的 line；身體不在 plain NavMesh（0.5 m）上時 `PortalAdmission.HoldMiddle(line, id, now)`（`PortalAdmissionPolicy.HoldsMiddle`），8 s（`MiddleHoldSeconds`）內別的 bot 的 `RequestCrossing` 被授予時改成 WaitForExitClear（`MiddleWaits`）。`EndLegChain` 與 `LeaveAll` 會 `ReleaseMiddle`。事件 `v2.trail.middleHold`。 |
| 修正 A2 | `RunUpPolicy.MayRetreat(bodyOnPlainNavMesh)`：身體 0.5 m 內沒有 plain NavMesh 就不退後（`bodyOffNavMesh`，`RetreatsOffNavMesh`）。 |
| 修正 A3 | `FailureLadder.BelowStagingPoint(above, planar, walkable)`：NoAttempt 失敗、身體比 staging 低 0.4 m 以上、2.5 m 內、staging 不在 plain NavMesh 上或沒有短路線 → `Input.BelowStaging`。第一步跳過 Restage／RetrySame（`bodyBelowStaging`），way on 短就 RouteAround，否則直接最後一步（`RouteAround:wayOnLong`）。`TeleportPolicy.ToFarEnd(pit, trailStep, stagingOffNavMesh)`：PIT 隊友的 staging 不在 NavMesh 上時傳到遠端。 |
| 修正 A4 | 互相讓路（615 - 627 s）：Ghost 與 Chris 在 12 - 16 m 外追走得慢（0.6 - 1.2 m/s）的你，7 s 內互讓 4 次，626 - 627 s 都被傳送。`YieldPolicy.ChaseTogether` 新增追趕分支：雙方都離你至少 `CatchUpLeaderMetres`（8 m）、行進方向朝你（60° 內）→ 不讓路，不看你的速度。 |
| 修正 F1（factory） | 追你的跟隨在每次跳躍時 Ineligible（`IsGrounded` 為 false）→ end → 重新開始。`PitTrailDriver.MovingFollowEligible(bot, groundAgnostic: true)`；空中時 `MovingLeaderFollowPolicy.Reason.Airborne` 維持原狀態、不強制（`AirborneHolds`）。Ineligible 的 end 事件記 `MovingFollowIneligibleWhy`。 |
| 修正 D1／D2 | `FollowerDoors`（PIT 自己的跟隨下門由 EFT 的 `BotDoorOpener` 處理）：D1 隊友 `_currentDoorLink` 的門開著且 `MidClose` 在 4 m 內 → 每 5 s 由 `DoorLinkIndex.StampOpen` 蓋上 `LastOpenByBotTime`（EFT 的 15 s ForcedNotClose），隊伍經過時門不被關、不會因 `NearDoor` 被壓到 0.5 m/s（Knight 1080 - 1088 s）。D2 看門狗第一階段沒有 BT 的東西可放（`nothingHeld`）時，門關著、可操作、沒在互動、`MidOpen` 在 2.5 m 內 → `BotDoorOpener.Interact(door, Open)`（Ghost 1076 - 1096 s）。只讀 EFT 自己的開門程式，不寫死 SAIN／PIT 版本。 |
| 學到的資料 | 沒有壞掉的紀錄；失敗兩次的 DropDown 沒有發佈。問題在當局的 chain 合成方式。 |
| 其他 | 版本 2.0.0（`AssemblyVersion`、`BepInPlugin`、`DiagnosticsSession`、csproj）；server 仍是 1.0.1。跟隨快照的門多記 `operatable`、`nearDoor`、`moverState`。 |
| 驗證 | 測試新增第 120 節（`AlreadyJoined` 的界限與 TryPublish 的順序；`MayRetreat`；middle hold 的模擬：保留、釋放、8 s 到期；BelowStaging 的三種決定與 `BelowStagingPoint` 的界限；`ToFarEnd` 三參數；`ChaseTogether` 追趕的正反例；Airborne；`FollowerDoorPolicy` 的界限與接線；summary 的 rc209、版本 2.0.0、分析器與矩陣、文件、不含地圖或角色名稱）。RC208 的兩個慢速／回頭玩家反例改到 6 m（追趕範圍內），RC204 的 WayOnShort pin、版本 pin、gate pin 依規則遷移。 |
| 下一步 | RC210：實機驗收 RC209 / 2.0.0（Interchange 同一處 `chainsAlreadyJoined`、沒有凹處與 194 m 遠路；`middleHold` 時下一個在入口等；工廠 `doorsKeptOpen`／`doorAssist`、門前不再慢走、看門狗傳送變少；`airborneHolds`），再看戰鬥、Sandbox、單一隊友、沒裝 PIT 的一般 Bot。 |

## RC210（2.0.0）：leg chain 跨過一段短走路（gap leg）、第一段可以結束在 NavMesh 上（island）、gap chain 的蹲姿段

| 項目 | 內容 |
|---|---|
| 起因 | bigmap 20261201-104641（RC209，F12 測試 Bot）。使用者回報：Tagilla 測試 Bot 不會走「水管 Climb + 窗台蹲下 DropDown」，而隊友走得過去。要求列出隊友能走但一般 Bot 不會用的 link，盡量都給一般 Bot 用，版本維持 2.0.0。 |
| 原因 | Climb #330 的終點在水管頂上一小塊 NavMesh 上；DropDown #318（30 次示範）的起點在 2.6 m 外、不在 NavMesh 上（`entryOffNavMesh`）。`LegChainPolicy.Build` 要求 `Joins`（1.0 m／0.5 m）且第一段 `StartLeg`（起點在、終點不在 NavMesh 上），兩個都不符合，所以沒有 chain。隊友用 TrailHost 的足跡重播不需要發佈的 link，一般 Bot 只走 `PrivateLinkPublisher` 發佈的 link。 |
| 修正 G1 | `LegChainPolicy.Bridges(exit, entry)`：不是 Join、平面 ≤ `GapPlanar` 3.0 m、高低差 ≤ `GapVertical` 0.6 m。`Build` 新增五參數版本（`Func<V3, V3, bool> gapWalkable`）：直接 Join 的下一段優先；沒有時找 Bridges、不往回走（Join 或 Bridges 回到這一段起點的都不算）、`NextLeg` 且 `LegGate == null`、證明最多的一段，只對這些候選呼叫 `gapWalkable`；接上時先插入 `GapLeg(cur, next, GapIdBase + n)`（WalkThrough／Walk，起點 = 前一段終點、終點 = 下一段起點，`LearnedDuration = max(0.5, 距離 / 1.2)`，證明取兩段較少的，Key `gap:前>後`，Reason `gapLeg`）。四參數版本傳 null，行為與 RC209 相同。 |
| 修正 G2 | `IslandStart(e, entryOn, exitOn)`：有 gap 測試時，兩端都在 NavMesh 上的第一段也可以開始 chain；沒有下一段時不是 chain、也不算 refusal（`islandNoNext`），閘門沒過也不算 chain 的 refusal。 |
| 修正 G3 | `CoreV2Host.GapWalkable(a, b)`：沿直線每 `LearningIntakePolicy.BodyStep`（0.25 m）一點，站姿（`BodyTop` 1.45 m）與蹲姿（`CrouchBodyTop` 0.95 m）的 capsule 都撞到 → `bodyBlocked`；從 0.4 m 上往下 1.0 m 沒打到地面 → `noGround`；mask 是 `HighPolyWithTerrainMask`。`LiveDemonstrations` 的當局合成也用同一個測試。 |
| 修正 G4 | `ReadyLegChain`：island 第一段保留自己的 reason、`StagingIn`、`SettleOut`（它本身也是單獨發佈的 link）；gap chain 在 `PrepareTrail` 之後跑 `ChainLegPostures`：Walk／Drop 段從起點到 RawEnd（沒有就到終點）掃一次，`LegChainPolicy.LegCrouches(standingHits, crouchedHits)`（站著撞、蹲著不撞）→ `Crouch = true`、`RequiredPose = CrouchPose`（0）。 |
| 修正 G5 | Agent：`NoteOutcome` 遇到 gap leg 直接返回（gap 沒有自己的記錄）；`AgentTrail.ChainCrossed` 計 `GapLegsCrossed`。 |
| 隊友能走、一般 Bot 不走的類別 | (1) 起點或終點不在 NavMesh 上、前後隔幾步有別的 link → RC210 接成 chain。(2) NavMesh 本來就走得通（`nativeAlreadyConnected`、學習稽核）→ 刻意不發佈。(3) 已發佈 link 已接通的 chain（`linksAlreadyConnect`）→ 刻意不發佈。(4) 失敗率太高、試用失敗兩次、從沒成功、舊核心多半失敗、隔離 → 安全閘門，不發佈。(5) 前後沒有 link 可接、`stagingBlocked`／`settleBlocked` 的單獨記錄 → 仍只有隊友能走（足跡重播）。 |
| 診斷 | `link.legChains.gaps`（tested、walkable、bodyBlocked、noGround、gapChains、islandChains、crouchLegs）；每條 chain 的 `island`、`crouchLegs`；summary `rc210`（`gaps`、`gapLegsCrossed`）；分析器 `rc210_section`。 |
| 驗證 | 測試新增第 121 節（Bridges 的界限；IslandStart 與 StartLeg；GapLeg 欄位；LegCrouches 真值表；Build：舊版 0 條、gap 可走 = Climb + WalkThrough + DropDown 且只測一次、gap 不可走 0 條且沒有 refusal、StartLeg 仍是 noNextLeg、超過 3 m、直接 Join 優先、往回走、閘門沒過的不測；chain 的 Eligibility；host／Agent／LiveDemonstrations 的接線；分析器；文件；不含地圖、物件或角色名稱）。RC175a／RC175b 的 Build 呼叫 pin、RC209 的 START_HERE pin 與版本 pin 依規則遷移。 |
| 下一步 | RC211：實機驗收 RC210（同一處 `gaps.walkable`、`legs:Climb+WalkThrough+DropDown` 發佈、測試 Bot 走水管進窗台、`gapLegsCrossed`、蹲姿段），再看其他地圖上 gap chain 有沒有接錯（`gapChains` 的每一條實際走一次）。 |

## RC211（2.0.0）：gap 測試照實際地面、跨窄縫、沿示範點彎過去；island chain 從頂上開始；每次 gap 測試的紀錄

| 項目 | 內容 |
|---|---|
| 起因 | bigmap 20261201-113546（RC210，F12 測試 Bot）。使用者回報：Tagilla 一樣完全不走水管 Climb + 窗台蹲下 DropDown。 |
| 原因 | #330 已發佈，166.8 s 測試 Bot 爬上去；#330 → #318（2.64 m、dy -0.08）的 `GapWalkable` 沒過，沒有 chain（`gaps`：測 17、可走 7、bodyBlocked 6、noGround 4，沒有逐段紀錄）。測試 Bot 停在水管頂上的 NavMesh 小塊（只有 #330 一條路上去），174.7 / 177.7 s `test.stuck`，傳送到房間。RC195：水管與窗台之間有 0.15 - 0.3 m 的縫，玩家沿一條線跨過；RC210 的直線測試每 0.25 m 從 0.4 m 上往下 1.0 m 找地面，掉進縫就 noGround；capsule 放在直線高度，不是地面上。 |
| 修正 S1 | `LegChainPolicy.GapSamples(ground, blocked, step, out at, out stride)`：第一個 standing 與 crouched 都撞到的點 → `bodyBlocked`；頭尾沒地面，或連續沒地面超過 `GapStride` 0.6 m → `noGround`；其餘可走，`stride` 是跨過的最長縫。`CoreV2Host.GapSegment` 每點先 Raycast 地面，capsule 站在 `g.point`（沒地面時在直線上），失敗時用 `OverlapCapsuleNonAlloc` 記撞到的 collider。 |
| 修正 S2 | `LegChainPolicy.Waypoints(a, b, points)`：玩家站過的點（`GapPoints`：每筆紀錄的 Entry、Exit、RawStart、RawEnd，gap 自己的兩段除外），離兩端各 ≥ 0.3 m、高低差 ≤ 0.6 m、多走 ≤ `GapBend` 1.0 m，0.2 m 內算同一點，最多 6 個。`CoreV2Host.GapLane(from, to)`：直線不乾淨（失敗或要跨縫）時逐一試 a → w → b，`LegChainPolicy.RouteRank(walkable, stride, added)` 取最好的（不跨縫優先，再比多走的距離）。`GapLeg(from, to, id, lane)` 帶 `Lane`（WalkLane 的 entry - 點 - exit），Walk 執行器沿它走；`LearnedDuration` 用 lane 長度。 |
| 修正 S3 | `LegChainPolicy.BuildLanes(edges, entryOn, exitOn, gapLane, out refused)`（gap 測試回傳 lane）；RC210 的 `Build(..., Func<V3, V3, bool>, ...)` 包成直線 lane 呼叫它。island 的第一段本身可發佈（`TailOnly`）、第二段是 gap 時，chain 去掉第一段，從 island 的終點（NavMesh 上）開始：gap + 後面各段（tail，`legs:WalkThrough+DropDown`）。一般 Bot 走 island 自己的 link 上去，再走 tail；已經站在頂上的 Bot 也有路。 |
| 修正 S4 | `ChainLegPostures` 沿 gap 的 lane 掃身體。`ReadyLegChain` 計 `TailChains`。 |
| 診斷 | `link.gapTest`（每次 gap 測試：from、to、result = walkable／bent／bodyBlocked／noGround、直線的結果、`at` 公尺、`hit` collider、`stride`、`via`、試過幾個點、兩端、平面距離、dy；每局最多 `GapTestsLogMax` 60 筆）；`link.legChains` 每條 chain 的 `tail`、`gapLanes`；`gaps` 多 `bent`、`strides`、`tailChains`；summary `rc211`；分析器 `rc211_section`。 |
| 驗證 | 測試新增第 122 節（GapSamples 的縫寬、頭尾、身體；Waypoints 的範圍、排序、去重；RouteRank；GapLeg 的 lane；BuildLanes：island 可發佈 → tail `legs:WalkThrough+DropDown` 從頂上開始且通過 Eligibility、不可發佈 → 整條、lane 為 null → 沒有 chain；host、LiveDemonstrations、Agent summary 的接線；分析器；文件；不含地圖、物件或角色名稱）。RC175a／RC175b／RC183 的 Build 呼叫 pin、RC210 的 GapWalkable 內容 pin、START_HERE pin 與版本 pin 依規則遷移。 |
| 下一步 | RC212：實機驗收 RC211（`link.gapTest` 裡 #330 → #318 是 walkable 或 bent、tail chain 發佈、測試 Bot 爬水管進窗台；若仍失敗，照 `at`／`hit` 修）。 |

## RC212（2.0.0）：gap 測試的地面與身體用玩家碰撞層；gap 兩端是玩家站過的點

| 項目 | 內容 |
|---|---|
| 起因 | bigmap 20261201-120243（RC211，F12 測試 Bot）。使用者回報：Tagilla 一樣完全不走水管 Climb + 窗台蹲下 DropDown。 |
| 原因 | RC211 的 `link.gapTest`：#330 → #318 直線 bodyBlocked at 1.48 m，hit 窗戶玻璃的 ballistic collider，彎路 4 點都失敗；#317 → #318、#329 → #318 都是 noGround at 最後一點（#318 的 entry，玩家蹲在窗台上的位置）。每條路的終點都沒有地面，所以沒有 chain。gap 測試的 Raycast／CheckCapsule 用 `LayersMaskController.HighPolyWithTerrainMask`（子彈層 + 地形），不是角色站立與碰撞的層。 |
| 修正 S1 | `LegChainPolicy.GapMasks(highPolyWithTerrain, playerStatic, out body)`：地面 = 兩組的聯集；身體 = `PlayerStaticCollisionsMask`（遊戲依物理碰撞矩陣算出的玩家碰撞層，去掉玩家自己），為 0 時才用子彈層。`CoreV2Host.GapSegment` 與 `ChainLegPostures` 都用它；兩個 mask 都在執行時從遊戲讀，沒有層編號或名稱。 |
| 修正 S2 | `LegChainPolicy.GapSamples(ground, blocked, step, endsStood, out at, out stride)`：`endsStood` 時第一點與最後一點算有地面（紀錄的落點、waypoint 都是玩家站過的位置）；中間點照舊要地面、縫最多 `GapStride`；端點的身體碰撞照舊擋。RC211 的 overload 等於 `endsStood = false`。`GapSegment` 一律以 `true` 呼叫，並回報 `endStood`（某一端射線沒找到地面）。 |
| 診斷 | `link.gapTest` 多 `endsStood`；`hit` 變成 `collider@層名`；`link.legChains` 多 `gapMasks`（ground／body 的層名）；`gaps` 多 `endsStood`；summary `rc212`；分析器 `rc212_section`（層、靠站過端點的測試、island 頂上 chain 的結果、Bot 走了哪條）。 |
| 驗證 | 測試新增第 123 節（GapSamples 的站過端點、中間的縫、端點身體、舊 overload；GapMasks 的聯集與退回；host 與 Agent summary 的接線；沒有寫死的層；分析器；文件；不含地圖、物件或角色名稱）。RC210／RC211 的 GapSegment 簽名、GapSamples 呼叫、身體 mask、summary、legChains 事件、START_HERE pin 與版本 pin 依規則遷移。 |
| 下一步 | RC213：實機驗收 RC212（#330 → #318 walkable／bent、tail chain published、測試 Bot 爬水管進窗台）；若仍失敗，照 `gapTest` 的 at／hit（含層名）或 chain 的拒絕原因修。 |

## RC213（2.0.0）：gap 腿沿測試過的線走（起點是 gate）；蹲下只從站著會撞到的點開始

| 項目 | 內容 |
|---|---|
| 起因 | bigmap 20261201-130037（RC212，F12 測試 Bot）。使用者回報：這次有用上，但 Tagilla 很容易卡在縫隙裡，不像隊友一次就成功。 |
| 原因 | chain #700024（#317 Climb + gap #800000010 + #318 DropDown）的 gap：8 次中 5 次 `failed teleport:noProgress`，卡在 along ≈ 1.18／2.48 m，身體在水管頂下 0.2 m，rescue 量到前面一個 0.31 m 高的面。(1) 直線 gap 的 `Lane` 是 null，`ContinueLeg` 讓 staging = 身體位置，Walk 走「身體 → settle」的直線（`lane points 2, learned 0`）。Climb 的 settle 完成點比 gap 測試的起點短 0.5 m、低 0.34 m、偏 0.25 m，所以走的是沒測試過的線。從測試線上起步（z ≈ −21.67）的都成功；chain #700026 的 gap 5／5 成功。(2) `ChainLegPostures` 讓整條 gap 腿從起點就蹲（`gateAlong 0.7`、reached at 0.3 m）。隊友（RC195）站著跨縫，之後才蹲。 |
| 修正 S1 | `LegChainPolicy.WalkLine(e)`：gap 腿回傳測試過的線（有 lane 用 lane，直線用 Entry→Exit）；其他 edge 回傳原本的 `Lane`。`WalkExecutor.Begin(..., gateStart, hasCrouch, crouchAt, ...)`：lane = 身體、測試線、settle；`LanePolicy.GateStart(lane, skippedBehind)` 在 follower 讀 gate 之前把 vertex 1（測試起點）設成 gate。身體在 `GateReachMetres` 內、或 SkipBehind 已略過（身體已在線上）時不設。原本的 6 參數 overload 等於不設 gate、不延後蹲下。 |
| 修正 S2 | `ChainLegPostures` 記錄每個樣本的站姿碰撞；gap 腿用 `LegChainPolicy.CrouchFromIndex` 取第一個站著會撞到的點，寫入 `TraversalEdge.HasCrouchFrom／CrouchFrom`，`CrouchDetail` 加「from x m」。`WalkExecutor` 把它投影到 lane（`DropRunInPolicy.CrouchArc`），往前 `PosturePolicy.GateMetres`（`PosturePolicy.CrouchLeadArc`），到了才 `CrouchDue`。`TraversalAgent.WalkCrouchDeferred` 在那之前不開始 pose hold（Approach 一律站著）；hold 開始後由原本的 posture gate 停下等蹲好，之後整段保持。 |
| 診斷 | `v2.agent.crossing` lane 多 `startGate`、`crouchArc`；`v2.agent.pose` hold 多 `crouchAlong`；summary `rc213`（`startGates`、`crouchLate`、`crouchFromLegs`）；分析器 `rc213_section`（每次 gap 起步、gate、蹲下位置、失敗位置與身體、結果統計）。 |
| 驗證 | 測試新增第 124 節（GateStart：轉角太小時照樣設 gate、先指向起點、到了才往前；已在線上／已在起點／沒有測試線時不設；WalkLine；CrouchFromIndex；CrouchLeadArc；縫上不蹲、接近才蹲；host、executor、agent 的接線；分析器；文件；不含地圖、物件或角色名稱）。RC169f 的 `exec.Begin` pin、RC212 的 START_HERE pin 與版本 pin 依規則遷移。 |
| 下一步 | RC214：實機驗收 RC213（#800000010 每次 `startGate`、蹲下位置在縫之後、noProgress 傳送大幅減少）；若仍卡住，照「Walk-gap failures」的位置與 climbs 修。 |

## RC214（2.0.0）：raid 跟著遊戲世界，不跟著玩家生死；leader 不在時隊友改當一般 Bot

| 項目 | 內容 |
|---|---|
| 起因 | 使用者要求：玩家死亡後 BT 要把隊友視為一般 Bot，讓他們繼續使用 Link。原本玩家死亡時 `BotTraversalPlugin.Update` 以 `MainPlayer.IsAlive` 為條件，直接結束 raid（`worldGone`）並重設全部狀態，所有 Bot 都失去 Link。這也是之後 Fika Headless（主機上沒有真正的玩家）的前提。 |
| 修正 S1 | `LeaderPresencePolicy.WorldGone(world, mainPlayer)`：只有遊戲世界或本機玩家物件消失才結束 raid；hosts（一般 Bot、測試工具、adapters）在世界存在時都繼續跑。`LeaderPresence.Leader(main)`：玩家活著時是 leader，倒下時是 null，pass-through、`MovingLeaderFollow.TickLeader`、`LeaderCapture.Tick` 都拿它。 |
| 修正 S2 | `PitFollowers.IsPit`：`LeaderPresencePolicy.Led(..., localAlive)`，玩家倒下時沒有任何 Bot 算被帶領 → `FindFollowers` 為空、`GeneralBots` 不再以 `pitFollower` 排除，照 07、07b–07d 收進一般 Bot。倒下當幀強制重掃（`nextScan = 0`）。 |
| 修正 S3 | `TraversalAgent.LedAtStart`（建立時是否被帶領）；`AgentHost.TickAgents` 在角色檢查前：被帶領的 agent 發現 bot 已不被帶領 → `LeaderPresencePolicy.OnRoleChange`：拿著身體就 `BeginFinish("leaderDown")` 走完，否則 `Reset("leaderDown")`；之後由一般 Bot 的 agent 接手。`PitTrailDriver` 的 run 以 `leaderDown` 結束。`LeaderRecorder.LeaderDown` 丟掉還沒錄完的示範。 |
| 診斷 | `v2.leader`（state、followers、generalScope）、`v2.leader.follower`（action finish／end、edge、state）；summary `rc214`（leaderUp、downs、followersAtDown、finished、ended、downFor）；分析器 `rc214_section`。 |
| 驗證 | 測試新增第 125 節（WorldGone／Led／Transition／RoleChanged／OnRoleChange／Leads；plugin 的接線順序；IsPit 的條件；TickAgents 的角色檢查在 IsV2 之前；trail run 的 leaderDown；錄製丟棄與紀錄；分析器；文件；不含地圖、物件或角色名稱）。RC185 的 LeaderCapture pin、RC205 的 hosts 條件 pin、RC213 的 START_HERE pin 與版本 pin 依規則遷移。 |
| 下一步 | RC215：Fika 多人學習（辨識 Headless、Host 依玩家分開錄、Client 只錄並送出、Fika 網路 DLL、Fika 下隊友對應自己的 leader）。RC214／RC213 的實機驗收可以一起做。 |

## RC215（2.0.0）：Fika 多人學習——每位玩家各自錄製，host 驗證後發佈；Headless 的玩家不錄製、不帶隊友

| 項目 | 內容 |
|---|---|
| 起因 | RC214 的下一步。Fika 下所有 Bot 都在 host 上跑，link 只有 host 需要；但只有 host 的玩家能示範，client 玩家走過的地方學不到。Headless 的 MainPlayer 沒有人在玩，卻被當成 leader、一般 Bot 的範圍起點與碰撞讓路的對象。 |
| 角色 S1 | `FikaRolePolicy`（純）：`Role(IsServer, IsHeadless)` → Single／Host／Headless／Client；`LocalPlays`（Headless 以外）、`TakesRemote`（Host、Headless）、`ClientRecords`（Client＋transport＋traversal＋遊戲已開始）、`FollowerLeader`（led／otherPlayer／nobodyPlays／leaderDown）、`Origin`。`FikaRole` 每 5 秒以名稱讀 Fika 的 `FikaBackendUtils`（不看版本）。`HumanPlayers`：每幀的範圍起點（本機在玩的玩家，活著或倒下；其他活著的玩家）。 |
| 角色 S2 | plugin 以 `FikaRole.LocalHuman(MainPlayer)` 取得 leader、碰撞讓路與錄製的對象（Headless 為 null）；`PitFollowers.IsPit` 在 Headless 上不帶任何隊友；`GeneralBots` 的範圍與 `AgentScheduler` 的距離改量最近的玩家；`CoreV2Host.Tick` 的 leak 掃描從 `HumanPlayers.Anchor` 開始。 |
| 學習 S3 | client：`RemoteLearning.ClientTick` 在 host 的 raid 不跑的分支裡錄製本機玩家（同一個 `LeaderCapture`、同樣的 hold 與 `LiveDemoPolicy.Ready`），每秒把完成的示範以 `RemoteDemoCodec`（MiniJson；episode、record、hold、最多 240 點的 crossing、lowest pose；上限 60000 bytes）交給 `LearningNetworkBridge.Raise`。host：`LearningNetworkBridge.Submit` → `RemoteLearning.Receive`（`Intake`：host、非空、大小、佇列 32）；`LiveDemonstrations.Tick` 先 `ReadLocal` 再 `ReadRemote`：`TakeQueued`（`Accept`：看得懂、版本、同地圖、不重複、每位玩家的上限），host 自己的 `LearningAudit.HoldAt` 先擋，之後同一個 `Handle`（匯入、`EdgeValidator`、發佈把關）。來源以 p1、p2…標示，不記 profile id。 |
| 傳輸 S4 | 新專案 `FikaSync/BotTraversal.FikaSync.csproj`（netstandard2.1，GUID `bottraversal.fikasync`，硬相依 `bottraversal.standalone` 與 `com.fika.core`）：`FikaNetworkManagerCreatedEvent` → `RegisterPacket<DemonstrationPacket, NetPeer>`、`AttachTransport("Fika")`；`FikaGameEndedEvent` → `DetachTransport`；client 以 `SendData(ReliableOrdered)` 送出，host 收到後 `Submit`。BT 本體不引用 Fika，主專案不編譯 FikaSync。 |
| 診斷 | `v2.fika.role`、`v2.demo.sent`、`v2.demo.remote`、`v2.fika.followers`、`v2.fika.summary`（皆為 Summary 等級）；`v2.demo.live` 的 `source`、summary 的 `live.bySource`；session header 的 `fika.isHeadless／role／transport`；summary `rc215`；分析器 `rc215_section`。 |
| 驗證 | 測試新增第 126 節（角色與各規則的完整表、Intake／Accept／Thin／Label、MiniJson 寫入往返、codec 往返與拒收、bridge 的 attach／detach／Raise、plugin 接線、IsPit／GeneralBots／AgentScheduler、client 與 host 的流程、log 不含 id、FikaSync 只用 Fika 公開 API 且不寫死版本、主專案無 Fika 參照、分析器、文件、不含地圖、物件或角色名稱）。RC172b／RC180／RC182／RC184／RC185／RC214 的 pin 與版本 pin 依規則遷移。 |
| 限制 | 別的玩家的隊友在 host 上是一般 Bot，不會沿那位玩家的足跡跟隨（需要 host 為每位玩家各記一條足跡，另開 RC）。 |
| 下一步 | RC216：實機驗收（單人、host＋client、Headless＋client）；RC215／RC214 一起看。 |

## RC216（2.0.1）：版本 2.0.1 與 README

| 項目 | 內容 |
|---|---|
| 起因 | 使用者要求把版本號改成 2.0.1，並更新 `README_zh-TW.md`（原本停在 2.0.0／RC209）。 |
| 內容 | `BotTraversal.csproj`、`AssemblyVersion.cs`（2.0.1.0、`2.0.1+RC216.SPT416`）、`BepInPlugin`、載入訊息、`DiagnosticsSession`（ReleaseMarker、DetailedVersion、session header version）；FikaSync 的 csproj 與 `BepInPlugin`。程式行為不變。README 改寫：Fika 附加元件、Fika 多人與 Headless、2.0.1 的改變（RC210～RC215）、已知問題。 |
| 驗證 | 測試新增第 127 節（所有版本位置都是 2.0.1、README 內容、文件）。RC209 的 2.0.0 檢查、RC215 的 FikaSync 版本與 START_HERE pin、版本 pin 依規則遷移。 |
| 下一步 | RC217：實機驗收（單人帶隊友死亡、PIT r9.6 一起看）；Fika／Headless 等使用者回報記錄。 |

## RC217（2.0.1）：跨越中擋下其他 mod 對 Bot 身體的寫入

| 項目 | 內容 |
|---|---|
| 起因 | ORBIT 3.5.0 新增的身體支撐檢查（離地太久就傳送回原處）和隊伍讓位（直接 `Player.Move`）跑在 BT 暫停的 `UpdateMovement` 之外；COMET 的戰鬥戰術直接 `Player.Move(zero)`，跳躍經 SAIN 直接呼叫 `MovementContext.TryJump`。都會打斷一般 Bot 的跨越，失敗記在 link 上。 |
| 內容 | `HeldBodyPolicy`／`HeldBodyGuard`：BT 握住身體時，呼叫者是其他 mod（看 assembly，不寫名稱或版本）的 `Player.Move`、`Player.Teleport`、`MovementContext.TryJump` 被擋下；BT 自己的寫入在 `Own()` 範圍內，遊戲自己的寫入照常；玩家帶的隊友被傳送照舊放行（RC173h）。`MoverAdapterPolicy.HookKind.OrbitSupport`：ORBIT 的 Observe…Recovery 在握住身體時暫停（不是一般 Bot 的必要掛勾）。summary `rc217`、事件 `v2.heldBody.refused`、分析器 RC217。 |
| 驗證 | 測試第 128 節（寫入者判斷、擋下規則、60 fps 模擬跨越、ORBIT 形狀比對、沒有 mod 名稱和版本、BT 每個 Move／TryJump 都在自己的範圍內、安裝與文件）。版本 pin 依規則遷移。 |
| 下一步 | RC218：實機驗收（ORBIT 3.5.0 一般 Bot 走高 DropDown、COMET 戰鬥中走 link、單人帶隊友死亡、PIT r9.6）。 |

## RC218：實機驗收（第 1 場）

| 項目 | 內容 |
|---|---|
| 結果 | bigmap，Fika 主機，ORBIT 3.5.0、SAIN 4.5.1、COMET 1.3.0。RC217 擋下 322 次 ORBIT 讓位移動（一次開門跨越中），ORBIT 支撐檢查暫停 2103 次；跨越全部成功（Drop 9、Vault 6、Walk 5、Jump 1）；玩家死亡後隊友交給一般 Bot 照常跨越；沒有 BT 錯誤。沒有程式變更。 |
| 還沒看到 | COMET 的寫入被擋、被擋的傳送、ORBIT 下 2 m 以上的 DropDown。 |

## RC219（2.0.1）：掉出地圖的 Bot 拉回 NavMesh、不接手休眠中的 Bot

| 項目 | 內容 |
|---|---|
| 起因 | RC218 那場一個一般 Bot 在同一個地下位置 4 次走出 NavMesh、腳下沒有地面，移動 mod 拉回 3 次後停止救援。ORBIT 的 Ghost 模式會關掉遠處 Bot 的 GameObject、直接改座標，BT 開始接手前沒檢查。 |
| 內容 | `OutOfMapPolicy`／`OutOfMapRescue`：醒著、沒被握住的 AI Bot，在空中 1.5 秒且下方 100 m 沒有地面圖層，或低於最後好位置 10 m 達 2 秒且 3 m 內沒有 NavMesh，就傳送回最後好位置（120 秒內）或最近 NavMesh；60 秒內最多 3 次。`SuspendReason.Asleep`／`AgentStateMachine.SuspendFor`：GameObject 關掉的身體不開始跨越。summary `rc219`、事件 `v2.outOfMap.*`、分析器 RC219。 |
| 驗證 | 測試第 129 節（監看條件、兩種判斷、次數上限、目標選擇、10 Hz 模擬下墜、睡著的暫停、沒有 mod／版本／地圖名稱、接線、文件）。版本 pin 依規則遷移。 |
| 下一步 | RC220：實機驗收（掉出地圖的 Bot 被拉回、落地有沒有摔傷、沒有誤救；RC218 還沒看到的項目）。 |

## RC220（2.0.1）：把掉出地圖的洞從 NavMesh 挖掉

| 項目 | 內容 |
|---|---|
| 起因 | RC219 只拉回身體，路線還是會走回同一個洞（RC218 那場同一個位置 4 次走出 NavMesh）。 |
| 內容 | `FallSpotPolicy`／`FallSpots`：RC219 拉回時找出走出 NavMesh 的出口，5 m 內合成一個掉落點（半徑 1.5～4 m），存在 `Data/CoreV2/<地圖>.fallspots.json`（最多 24 個），用 carving 的 `NavMeshObstacle` 從 NavMesh 挖掉；避開連結端點 0.75 m；挖完檢查外圍 8 點兩兩連通，切斷就復原並拒絕；掉過 2 次的點下一場在連結發布後先挖。summary `rc220`、事件 `v2.fallSpot.*`、分析器 RC220。 |
| 驗證 | 測試第 130 節（合併、半徑、避開連結端點、開場挖洞條件、切斷判斷、上限、檔案來回、RC218 那 4 個出口的模擬、沒有 mod／版本／地圖名稱、接線、文件）。版本 pin 依規則遷移。 |
| 下一步 | RC221：實機驗收（挖洞有沒有生效、有沒有切斷路線、同一個 Bot 不再從同一處掉出；落地摔傷；RC218 還沒看到的項目）。 |

## RC221（2.0.1）：SAIN 自己的路線也走學到的地方

| 項目 | 內容 |
|---|---|
| 起因 | 工廠測試敵人從不翻窗追出來：SAIN 戰鬥時自己呼叫 `NavMesh.CalculatePath` 並沿自己的轉角走，看不到 BT 的連結。 |
| 內容 | `SainRoutePolicy`／`SainRoutes`：掃 SAIN 的 IL 找出呼叫 `NavMesh.CalculatePath` 的方法（靜態小工具往上一層），物件能找到 Bot 的掛 prefix + finalizer，一般 Bot 在這些查詢裡看得到自己的連結；依形狀找 mover 和正在走的路線（轉角清單 + Index），`AgentRoute` 在 ORBIT 之後讀 SAIN 的路線；交還時把轉角 index 推過連結（不往回），路線換了就交給 SAIN 重算。summary `rc221`、drivers `sainRoute`、分析器 RC221。 |
| 驗證 | 測試第 131 節（查詢的形狀、哪些呼叫者掛、編譯器產生的程式碼、第二跳只經過 SAIN 自己的類別、Index／清單／路線成員的選法、交還的 index、沒有 SAIN 版本／類別／成員名稱、接線順序、文件）。離線用真正的 SAIN.dll（4.5.1）確認找到的 mover 和路線欄位。版本 pin 依規則遷移。 |
| 下一步 | RC222：實機發現接手後 SAIN 的轉身把身體轉回去、13 次接手提早結束沒有紀錄（見 RC222）。 |

## RC222（2.0.1）：接手時暫停 SAIN 的轉身、記下接手提早結束的原因

| 項目 | 內容 |
|---|---|
| 起因 | 工廠 RC221 實測：SAIN 路線上接手 14 次，只有 1 次開始翻，在翻窗入口因為 SAIN 的平滑轉向（`RotatePlayer`）每幀把身體轉回去而失敗；其餘 13 次提早結束沒有紀錄。 |
| 內容 | `HookKind.SainTurn`：SAIN 移動類別裡以 Rotate 開頭、參數能找到 Bot 的方法，BT 抓著身體時跳過。`TakeoverEndPolicy`／`TakeoverEnds`：一般 Bot 接手在開始翻之前結束時照原因和路線計數，前 40 次寫 `v2.general.takeoverEnd`。summary `rc222`、分析器 RC222。 |
| 驗證 | 測試第 132 節（轉身掛勾的名稱和形狀、移動／視線掛勾不變、計數條件、原因、路線、事件上限、沒有版本、接線、文件）。離線確認 SAIN 只有 `RotatePlayer` 符合。版本 pin 依規則遷移。 |
| 下一步 | 實機：工廠翻窗追擊 6／6 成功；海關三場 31／31 成功。第三場一筆睡著的身體被算成洩漏（見 RC223）。 |

## RC223（2.0.1）：睡著的 Bot 不算偷跑

| 項目 | 內容 |
|---|---|
| 起因 | 海關 RC222 實測（開了把遠處 Bot 收起來的模式）：一個 Idle、離玩家 378 m 的 Bot 1.5 秒內通過攀爬連結 #37 的兩端，實體洩漏掃描冷卻了它的連結；睡著的身體是別的 mod 在搬。 |
| 內容 | `SleepLeakPolicy`／`SleepingBodies`：洩漏掃描記下每個身體睡著（GameObject 關掉）的時間；照規則算洩漏時，現在睡著或追蹤開始前 3 秒起睡過就不算，寫 `v2.leak.asleep`（每場前 20 次）。summary `rc223`、分析器 RC223。 |
| 驗證 | 測試第 133 節（解釋規則、睡著的定義、事件上限、洩漏規則不變、接線順序、沒有版本和 mod／地圖名稱、文件）。版本 pin 依規則遷移。 |
| 下一步 | RC224 實機（海關，開了把遠處 Bot 收起來的模式）：64 個睡著的身體、4 筆洩漏被睡著解釋、0 筆仍算；19 次跨越 16 次成功（3 次是同一個 Bot 卡在 #166）；沒有 Bot 掉出地圖，但 BT 的救援在移動 mod 之後，看不到被救回的掉落（見 RC225）。 |

## RC225（2.0.2）：別的 mod 先救回來的掉落也記成掉落點

| 項目 | 內容 |
|---|---|
| 起因 | RC219 之後 BT 的掉出地圖救援每場都是 0 次、掉落點一直是空的：移動 mod 約 0.3 秒就把掉下去的 Bot 拉回，BT 等 1.5 秒，只看得到移動 mod 放棄之後的掉落。 |
| 內容 | `OutOfMapPolicy.FallStart`（離地 0.1 秒、往下、腳下 100 m 沒有地面）、`Returned`（3 秒內比最低點高 0.15 m、1 m 內有 NavMesh）、`FallOver`；出口交給 `FallSpots.NoteExit`（原因 `returned`）。`v2.outOfMap.returned`（前 40 次）、summary `rc225`、分析器 RC225。版本 2.0.2（Fika 附加元件一起）。 |
| 驗證 | 測試第 134 節（開始、放回、結束的規則；0.3 秒被放回的模擬掉落只算一次且在 1.5 秒前；落到下面不算；接線順序；沒有 mod／版本／地圖名稱；版本 2.0.2；分析器；文件）。版本 pin 依規則遷移到 2.0.2。 |
| 下一步 | RC226 實機（海關 20261205-210429）：跨越全部成功、沒有真正的掉落（RC225 0 次、沒有誤判）；但玩家離開 raid 時隊員被別的 mod 移到 -500 m，RC219 當成掉落拉回 3 次，RC220 把站的地方挖成 3.35 m 的洞並存檔，挖完的檢查「0 of 0 pairs」也算通過（見 RC226）。 |

## RC226（2.0.2）：被別的 mod 移出地圖的 Bot 不算掉下去、檢查不了的挖洞復原

| 項目 | 內容 |
|---|---|
| 起因 | 玩家離開 raid 時有 mod 把隊員一幀移下 500 m；RC219 當成掉出地圖拉回、RC220 在他們站的地方挖了洞並存檔；「0 of 0 pairs」的檢查讓洞留著。 |
| 內容 | `OutOfMapPolicy.Reach`／`Jumped`（兩次監看之間走得比掉落加跑步還遠）、`TeleportGuard` 把每個 AI 身體的傳送告訴 `OutOfMapRescue.NoteTeleport`（BT 自己的不算）、`MovedSinceGood`：被移動後還沒站回 NavMesh 的身體不拉回、不記掉落點、不開始算掉落（`v2.outOfMap.moved`）。`FallSpotPolicy.Checkable`：檢查不了的挖洞復原、標 `unchecked`。掉落點檔案格式 2（`Format`、`Current`），舊格式的點讀檔時丟掉並重寫。summary `rc226`、分析器 RC226。 |
| 驗證 | 測試第 135 節（能走的距離、一幀 500 m 是移動、10 秒的真實掉落不是、模擬的離開 raid 不救也不記點、BT 自己的傳送不算、被放回的掉落仍是 RC225、檢查不了的挖洞、舊格式丟掉、接線、沒有 mod／版本／地圖名稱、文件）。版本 pin 依規則遷移。 |
| 下一步 | RC227 實機（海關 20261205-220149）：RC226 通過（舊點丟掉、離開 raid 的 4 人判為被移動、拉回 0、跨越 30/30）；但一個隊員自己的 AI 去找敵人時，看門狗的 20 秒上限把它傳送回來 4 次，每次它都走回去（見 RC228）。 |

## RC228（2.0.2）：隊友自己的 AI 不再被看門狗一直傳送回來

| 項目 | 內容 |
|---|---|
| 起因 | 隊友自己的 AI（打完後找敵人）把它帶到 60 m 外；看門狗 20 秒上限傳送 4 次，每次它自己的 AI 又帶回去；自動傳送每 10 分鐘 1.99 次。 |
| 內容 | `LivenessPolicy.RepeatOwnLogic`／`SoftWaitCap`：同一個隊友的同一種自己的 AI 在 20 秒上限傳送後 120 秒內又開始等待，上限改成 120 秒（仍有上限）；`LivenessWatchdog` 記下最後一次上限傳送的 AI 類型和時間，`v2.watchdog.ownLogicRepeat`、`repeatOwnLogic`。summary `rc228`、分析器 RC228。 |
| 驗證 | 測試第 136 節（AI 類型解析、同一種才算、窗口從等待開始量、長上限不中途掉回 20 秒、模擬 RC227 的 Chris：傳送 4 次變 1 次、不同的 AI 照 20 秒、接線、沒有名稱、文件）。版本 pin 依規則遷移。 |
| 下一步 | RC229 實機（海關 20261206-215858，單人 Fika host、4 個隊員）：RC228 的循環沒有再發生；新的箱子 → 頂面路線找到 3 個問題——Jump 的替代選了停在起跳點的 Vault、頂面上走的 3.5 - 4.0 m 超過 gap 上限、窄頂面翻越退 1.2 m 掉下去（見 RC230）。 |

## RC230（2.0.2）：Jump 的替代連結要真的跨過去、gap 4.5 m、窄頂面翻越縮短助跑

| 項目 | 內容 |
|---|---|
| 起因 | Jump 的替代 Vault #800001 終點離起跳點 0.7 m（符合 RC173n 的 3 m 條件但沒跨過去），換過去後被當成走完，隊員追不完整的路、被傳送或繞 60 m；頂面上走 3.5 - 4.0 m 沒接成路線（`noNextLeg`）；窄頂面（0.9 m）翻越退 1.2 m 掉下去。 |
| 內容 | `RunUpPolicy.StandInMovesOn`（終點在起跳點 1 m／0.5 m 內不算；Jump 落在 NavMesh 外時要落在同一處，`LegChainPolicy.JoinPlanar`／`JoinVertical`），`AgentRecovery.StandInCrosses` 在 `FindRunUpStandIn` 裡檢查；`LegChainPolicy.GapPlanar` 3 → 4.5 m（≤ `CapturePolicy.ChainMaxMetres`）；`VaultClimbPolicy.LeadInFor`：Vault 空間不夠時助跑 = 空間 - 0.15 m、至少 0.3 m，不站著起步。summary `rc230`、分析器 RC230。 |
| 驗證 | 測試第 137 節（這局的替代被擋、往前的替代照用、NavMesh 外的落點、NaN、接線在 AlternateFits 之前；gap 4.5 m 的邊界與 3.5 - 4.0 m 的走法；Vault 0.9 m → 0.75 m、0.45 m → 0.3 m、從不站著起步、Climb 不變；計數、summary、分析器、沒有名稱、文件）。舊 pin 依規則遷移。 |
| 下一步 | RC231 實機（海關 20261206-223711，單人 Fika host、4 個隊員）：RC230 通過（替代被拒 13 次、gap 超過 3 m 的測試 22/23 可走、短助跑 4 次都過、跨越 86/86）；找到 3 個問題——跳上 NavMesh 外的頂面後被交還、拉下 1.86 m；起跳方向偏 0.941 的隊員掉進縫；排隊後的 Drop 全都先退一步再轉身（見 RC232）。 |

## RC232（2.0.2）：NavMesh 外原地等、起跳看落點、Drop 不先退一步

| 項目 | 內容 |
|---|---|
| 起因 | 臨時 Jump 跳上 NavMesh 外的頂面、玩家還在上面：沒有下一步也沒有回 NavMesh 的路，交還後 relink 拉下 1.86 m；1.1 m 的臨時 Jump 以方向 0.941、偏 0.12 m 往外起跳掉進縫（1.71 m）；7 次 reapproached 的隊員 Drop 全部先退回 staging、轉身 120 - 206°（邊緣比 NavMesh 上的 staging 高 0.41 - 0.51 m，超過 `AheadMaxDy` 0.4；原地開始那一刻仍朝 staging 走一步）。 |
| 內容 | `OffMeshHoldPolicy`（20 s、每 1 s 再問路線；回到 NavMesh、逾時、死亡／戰鬥／治療才交還），`AgentTrail.HoldOffMesh` 在 Rejoin 的 relink 之前，Exit 中 `StopIntent.ArrivedAtWaitSpot`；`JumpPolicy.LandingLateral`／`LandsOnLine`（偏移 + 跨距 × 橫向／縱向速度分量 ≤ `MaxLateral`），`JumpForwardPolicy.Block` 的 `landingLateral`；`ForwardStartPolicy.DropAhead` 加邊緣高度（`NearerDy`），`TickApproach` 原地開始的 Drop 只轉向不走，`DropExecutor.BackStep`／`DropPolicy.BackStep`。summary `rc232`、分析器 RC232。 |
| 驗證 | 測試第 138 節（停住／交還的各種結束、Rejoin 裡在 relink 之前；這局的偏 0.12 m 往外預測 0.52 m 被擋、往內與直線照跳、沒有跨距時不變；這局的邊緣等待原地開始、後面／偏線／兩個高度都不對時不開始；backStep；計數、summary、分析器、沒有名稱、文件）。舊 pin 依規則遷移（零輸入的寫入點 4 → 5、Rejoin 的 regex、版本）。 |
| 下一步 | RC233 實機（海關 20261207-113940，單人 Fika host、4 個隊員）：RC232 通過（原地等 1 次、1.01 秒後接上下一步；因落點等待的起跳 1 次、Jump 6/6；Drop 24/24、backStep 最大 0.02 m、轉身超過 90° 從 7/7 降到 1 次（從旁邊的等候位置走過去）；跨越 71/71、漏失 0）。另外處理回答多地圖問題時找到的學習缺口（見 RC234）。 |

## RC234（2.0.2）：沒有 link 時進入學習狀態

| 項目 | 內容 |
|---|---|
| 起因 | 地圖沒有學習檔也沒有候選時，`CoreV2Host.RaidStarted` 直接 `phase = Phase.Off`；發佈完一條都沒有，或 link 全部被撤掉時也是 Off。`LiveDemonstrations.Tick` 只在 Running 裡跑，所以這些局玩家與 Fika client 的示範都不讀、不存，新地圖永遠學不起來。 |
| 內容 | 沒學過的地圖以空清單走完匯入、NavMesh 指紋、驗證、發佈（`link.import` 的 `records`）；`LearningPhasePolicy.After`（停用 → Off；有 link → Running；觀察模式 → Off；否則 Learning）與 `Why`（noRecords／noLinks／linksRevoked）；`Phase.Learning` 每秒（`LiveDemonstrations.Due`）先 `ArmGate` 再讀示範，沒有發佈就把 `BtAreaMask` 歸零，第一條發佈時 `LearnedFirstLink`（同一幀 `ScanAgents`、排好漏失掃描與 shadow 查詢）切成 Running；Running 中 link 歸零回到 Learning；F12 再打開時學習中的地圖也重新發佈。事件 `v2.learning`、`v2.demo.summary` 的 `learning`、分析器 RC234。 |
| 驗證 | 測試第 139 節（政策的四種結果與三種原因；RaidStarted 不再 Off、指紋在 AgentsFirstScan 之前；發佈結束與撤掉後用政策；學習狀態的順序：停用 → Due → ArmGate → Tick → 第一條 link／歸零；LearnedFirstLink 先掃 agent；記錄、summary、F12；規則沒有名稱；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC235 改成先處理每種示範的份額（見 RC235）；RC234 的實機驗收併到 RC236。 |

## RC235（2.0.2）：每種示範各有份額

| 項目 | 內容 |
|---|---|
| 起因 | 一位玩家的 Fika client raid（`V2-RC215-SPT416`，工廠，Headless host）：248 段短的走過在開局約 50 秒內用光 client 每局 60 筆的送出額度（59 走過、1 跳下），之後的跳躍 3、翻越 5、攀爬 1 都沒送出。`LiveDemonstrations.ReadLocal` 和 host 的 `TakeQueued`（每位玩家 60 筆）是同一個上限。Headless 沒有 jsonl 是設定（`03 Debug Log寫入` 預設關、Headless 沒有 F12），README 補上說明。 |
| 內容 | `LiveDemoPolicy.MaxPerKind` = 20 與 `KindRoom`／`KindOf`／`Of`／`Note`；本機（`ReadLocal`，`SkipKind` 記 `v2.demo.live` kindCap，summary `kinds`／`kindCapped`）、client（`SendFinished`，`v2.demo.sent` kindCap）、host（`TakeQueued`，每位玩家每種，`v2.demo.remote` kindCap）。略過的不算進 60 筆。分析器 RC235。 |
| 驗證 | 測試第 140 節（份額與計數；重播那一局：走過 20、略過 228、跳下／跳躍／翻越／攀爬全部處理；三處的檢查順序與記錄；raid 結束清掉；規則沒有名稱；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC236 改成先修 Headless 上 raid 不會開始的問題（見 RC236）；RC234、RC235 的實機驗收併到 RC237。 |

## RC236（2.0.2）：Fika Headless 上的 raid 會開始了

| 項目 | 內容 |
|---|---|
| 起因 | 使用者架的 Fika Headless（`V2-RC235-SPT416`，工廠）：BT 載入、FikaSync 收到 26 筆，但沒有 raid 開始、沒有 jsonl、沒有 mover adapters。Headless 的 `GameWorld.MainPlayer` 整局是 null，RC214 的 `WorldGone(world, MainPlayer)` 把它當成世界不在，每一幀重設 raid，`RemoteLearning.ResetRaid("worldGone")` 每一幀清掉 client 的示範。RC215 假設 Headless 有沒人玩的 MainPlayer，是錯的。 |
| 內容 | `LeaderPresencePolicy.WorldGone(world, main, mainNeeded)`；`RaidWaitPolicy.MainNeeded(role)`（只有 Headless 不需要）；`RaidWait.MainNeeded(world)`；F12 01b 跟著 `!worldGone`；`GeneralBots.Refresh` 不再要求 MainPlayer。`RaidWait.Note`：raid 沒在跑的原因（noWorld／noMainPlayer／traversalOff／fikaClient／gameNotStarted）寫到 BepInEx log，改變時一次、noMainPlayer／gameNotStarted 每 30 秒；開始時 `[BT] raid running` 與 `v2.raid.running`。`RaidLifecycle.GameStatus()`。分析器 RC236。 |
| 驗證 | 測試第 141 節（WorldGone 三參數、只有 Headless 不需要本機玩家、重播那一局：以前每幀都算世界不在，現在遊戲開始就開始；原因與重複規則；client 等十分鐘只一行；Update 裡的順序；GeneralBots；log 內容；規則沒有名稱；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC237 實機（2026-12-08）：Headless 的 raid 開始、6 條 link 發佈、client 的 24 筆示範全部讀進；RC235 份額正常。發現 client 看不到 Bot 翻越 → RC237 修。 |

## RC237（2.0.2）：多人遊戲時其他玩家也看得到 Bot 翻越、攀爬

| 項目 | 內容 |
|---|---|
| 起因 | RC236 實機（Headless + client）：一般 Bot 在 host 上用 Vault link 翻窗（遊戲自己的 Vault 狀態，3.7 秒完成），client 看到的是穿過窗戶。遊戲的 `TryVaulting` 最後呼叫 `Player.OnVaulting()`，Fika 在這裡送翻越封包；BT 直接寫動畫器、不走 `TryVaulting`，所以沒送。其他動作逐項對照：位置／轉向／衝刺／蹲姿／`TryJump` 靠狀態封包，開門和遊戲自己的 Bot 開門器同一條路並經 `ExecuteInteraction` 送出，傳送就是位置——只有翻越／攀爬要補。 |
| 內容 | `VaultNotice.Tell`（開始翻越後呼叫 `Player.OnVaulting()`，呼叫時暫換成 `LearnedVaultParameters`，finally 換回；欄位照型別找）、`VaultNoticePolicy`、`MotionDriver.LastVaultNotice`、`v2.agent.vault` 的 notice／noticePlayer、summary `rc237`。相容性 QA 新增 `IVaultingParameters` 七成員、唯一欄位、`OnVaulting` public virtual、`TryVaulting` 呼叫 `OnVaulting` 四項合約。分析器 RC237；RC236 一節改讀 `v2.agent.summary`。 |
| 驗證 | 測試第 142 節（策略數字、欄位選擇、位置、結果字串；注入裡的順序；換參數→通知→finally 換回；照型別找欄位；參數對應；記錄與 summary；規則沒有名稱；相容性合約；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC237 實機（2026-12-08）：notice told 給 FikaBot，但 client 仍看到穿過窗戶——Fika 的 Bot 類別把 `OnVaulting` 改寫成空的；client 的示範全部傳到 Headless，但跳下當局都被當成「只是一段」→ RC238 修。 |

## RC238（2.0.2）：Bot 的翻越通知真的送出去了、client 的跳下當局就發佈

| 項目 | 內容 |
|---|---|
| 起因 | RC237 實機：`notice told`／`FikaBot`，client 仍看到穿過窗戶。Fika 2.4.6 的 Bot 類別 `OnVaulting()` 只有 `ret`，送封包的父類別版本沒執行；封包速度是通知當下的 `VaultingSpeed`（第一次翻越是 0）。client 的 47 筆示範全部傳到 Headless，但 client 沒有可用的 NavMesh（四場 273 筆錄製 0 筆找到），跳下全被標 `disabled`、當局只當一段；跳下 #37 到下一局才從候選庫發佈。 |
| 內容 | `VaultNoticePolicy.Sender／EmptyBody／Outcome／SetsSpeed`；`VaultNotice` 從實際類別往上找第一個有做事的 `OnVaulting`（上層版本用 DynamicMethod 直接呼叫），通知前用遊戲的 `SetVaultingSpeed` 設速度；`v2.agent.vault` 的 noticeSender／noticeSpeed，summary `rc238`。`LiveDemoPolicy.RemoteHold／Cleared`、`LeaderRecorder.DisabledHere`：host 用自己的 NavMesh 重新判斷 client 的 `disabled`；`v2.demo.live` 的 sentHold、summary 的 sentHolds。相容性 QA 共 57 項合約；分析器 RC238。 |
| 驗證 | 測試第 143 節（版本選擇、空方法判斷、結果字串、速度條件；Tell 的順序；照類別往上找、不用名稱；遠端標記的決定；記錄；規則沒有名稱；相容性合約；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC239 實機（2026-12-08／09）通過：client 上看得到翻越、client 示範的跳下當局發佈；大地圖單機 Vault／Drop／Walk 都走過。但 PIT 隊友遇敵 1 秒就把正要走的兩步還給自己的 AI，算成兩次失敗後繞 71 m 遠路（路線只有 25 m）→ RC240 修。 |

## RC240（2.0.2）：PIT 隊友在戰鬥中也照樣跨越

| 項目 | 內容 |
|---|---|
| 起因 | RC238 實機（大地圖單機，869.4 s）：戰鬥開始時兩個隊友在連續路線上（一個在走過去與跳下之間的平台排隊，一個離起點 2.4 m）。1 秒後自己的 AI（搜索）接手，RC173w 把兩步還回去，軌跡算第一次失敗；戰鬥中馬上重發的走位路線 `pathInvalid` 算第二次 → `failedTwice`，兩人沿一般 NavMesh 追 71 m（路線 25 m）。 |
| 內容 | `FightTraversalPolicy.Fighting／Keeps／FightReason／Counts／RefusalWaitSeconds`：戰鬥中（含結束後 5 s）Queue／Approach、離走位點 ≤ 6 m 的步驟由 agent 走完；鏈的中段或身體不在 NavMesh 上時不交出；最多 12 s，之後照 RC173w。`AgentHost.OwnAiTakes` 先問保留規則，保留中 `OwnAiDriving` 為 false（卡住與逾時照常）；`chainStep` 由 ContinueTrail 設定、AssignTrail／ClearCrossing 清掉。`TrailHost.NoteFailed`：戰鬥中的 released:ownAi／stagingRoute:*／agentRefused 不計數（`fightSetAside`），步驟仍欠著；`PitTrailDriver` 戰鬥中走位路線失敗 2 s 後重問，RC181 的等待在戰鬥中 60 s。記錄 `v2.agent.fightKeep`、summary `rc240`；分析器 RC240。 |
| 驗證 | 測試第 144 節（戰鬥判斷與 5 s 緩衝；raid 的兩步重播都保留；鏈中段／不在 NavMesh 上；6 m 與 12 s 邊界；只限 Queue／Approach；戰鬥原因；raid 的兩次失敗都不計；60 s 等待；接線順序；規則沒有名稱；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC240 實機（2026-12-09，大地圖）：保留 0 次（戰鬥開始時沒有隊友在排隊或接近）。兩次戰鬥中，接近路線在戰鬥裡當場失敗（pathInvalid），下一次判斷就以 stagingUnreachable 放棄步驟改追趕（8 次），戰鬥後繞 160–200 m（路線 22–55 m）→ RC241 修。 |

## RC241（2.0.2）：戰鬥結束後隊友接著走你的路線

| 項目 | 內容 |
|---|---|
| 起因 | RC240 實機（441–445 s、577–581 s）：你站在隊友走不上去的結構上時遇敵。欠著的步驟起點一般 NavMesh 走不到，RC200 給每人一次接近路線；戰鬥中路線當場 `pathInvalid`，下一次判斷 `owedUnusable／stagingUnreachable` → chase，步驟不再欠著；戰鬥後四人繞 160–200 m（路線 22–55 m）。 |
| 內容 | `FightTraversalPolicy.TriesLane／HoldsChase／KeepsLane`：戰鬥中（含結束後 5 s）不用接近路線與前一步（`lanesDeferred`）；判斷是 Chase 而有欠著的步驟時保留（`v2.trail.fightHold`，回傳 `fightHold`，PitTrailDriver 不交還）；戰鬥原因造成的接近路線失敗從已試清單移除（`laneKept`）。trail summary `fight`；分析器 RC241（戰鬥中放棄欠著的步驟，目標 0）。 |
| 驗證 | 測試第 145 節（只在戰鬥外試接近路線；raid 的 8 次追趕都保留；戰鬥中失敗的接近路線不算用過；戰鬥後 5 s 照常判斷；接線順序；不交還；規則沒有名稱；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC241 實機（2026-12-09，大地圖）：戰鬥後接著走路線正常（戰鬥中放棄欠著的步驟 0）。另找到：69 次戰鬥中隊友自己的移動經過連結 0 次（它的戰鬥邏輯自己算路線，連結只對一般 Bot 開放）→ RC242 修。 |

## RC242（2.0.2）：戰鬥中隊友自己的移動也能走已學會的連結

| 項目 | 內容 |
|---|---|
| 起因 | RC241 實機：69 次戰鬥，隊友自己的戰鬥移動經過連結 0 次（ownPathScopes 0），追敵人繞遠路。它的戰鬥邏輯自己查 NavMesh、自己沿路線走；RC221 的查詢範圍、讀路線、接手跨越都只給一般 Bot，隊友的 RC172b2 範圍只掛在 GoToPoint。BT 戰鬥中發的路線 79 次 pathInvalid。 |
| 內容 | `FightTraversalPolicy.ScopesOwnQueries／ReadsOwnRoute`：隊友 OwnLinks（戰鬥或指令、不補血、沒有 BT 路線，`PitTrailDriver.OwnRouteLinks`）時，同一批由 IL 找到的查詢掛勾開放連結區域；代理讀它的路線（`AgentRoute.TryGet(..., ownRoute)`），接手跨越（`v2.pit.fightLink`），跨完交回它的邏輯重算。PIT summary `rc242`；分析器 RC242。 |
| 驗證 | 測試第 146 節（查詢範圍規則、讀路線規則、掛勾接線、移動寫入記錄、讀路線不改一般 Bot、代理 6 處讀路線、交回、只在沒 BT 路線時、規則沒有名稱、分析器、文件）。舊 pin 依規則遷移。 |
| 下一步 | RC243 實機（2026-12-09，大地圖）：沒有退步（69 次跨越 0 失敗、0 傳送、0 漏出）；戰鬥中查詢看得到連結 3018 次，接手 1 次（戰鬥結束時交回），20 場戰鬥都離連結 10–28 m，跨越尚未證實。「隊友不動」5.6% 未達標，主要是戰鬥後被自己的邏輯留住 → RC244 先記錄。 |

## RC244（2.0.2）：記錄戰鬥結束後隊友被自己的邏輯留在原地多久（只記錄）

| 項目 | 內容 |
|---|---|
| 起因 | RC243 實機：「玩家移動、隊友不動且超出跟隨距離」5.6%（目標 3%）。戰鬥結束後隊友站 4–6 s、被拉開 25–52 m（RC241 局 3.5–9.5 s）；log 只有叫停的寫入者，沒有當時在跑的邏輯。戰鬥路線的接手在跨越前結束，沒有原因。 |
| 內容 | `PitTrailDriver` 在每次戰鬥結束時開始觀察（每 0.5 s：`OwnLogic.Of` 與玩家距離），直到 `FightTraversalPolicy.AfterFightEnd`（follows／btRoute／fightAgain／hold／gone／moved／watchEnded）；寫 `v2.pit.afterFight`，`HeldWhileLeaderLeft`（≥ 2 s、玩家走開 ≥ 3 m、超出跟隨距離）計入 summary `rc244`。`AgentHost.NoteTakeoverEnd` 對戰鬥路線寫 `v2.pit.fightLinkEnd`，`rc242.endedBefore`。分析器 RC244（舊 log 用快照估算）。行為不變。 |
| 驗證 | 測試第 147 節（結束規則、邏輯未知時以移動判斷、被留下的條件、接線順序、觀察不會發路線／停止／傳送、戰鬥接手結束記錄、規則沒有名稱、分析器）。舊 pin 依規則遷移。舊 log 估算：RC243 局 4 次共 18.3 s，RC241 局 8 次共 41.5 s。 |
| 下一步 | RC245 實機（2026-12-09，大地圖）：沒有退步（47 次跨越 0 失敗、0 傳送、0 漏出）。戰鬥結束 204 次，你走開時被留下 11 次共 152.7 s（最長 28.4 s），主要是找掩護 53 s、停留 32 s、搜索 30.5 s、原地不動 19 s、補血 13.5 s。`fightSeconds` 記錯（0.0）、「被留下」未分站立 → RC246 修正；你要求一般跟隨也用連結 → RC246。 |

## RC246（2.0.2）：隊友一般跟隨時走已驗證的連結抄近路

| 項目 | 內容 |
|---|---|
| 起因 | RC245 實機：跳下平台後隊友照普通路線反方向繞，16 s 內拉開到 71 m；影子查詢顯示落後隊友走連結常只要 30%。你要求一般跟隨也用連結，且學習、示範功能不能被破壞。RC244 的 `fightSeconds` 記成 0.0。 |
| 內容 | `TrailHost.Decide` 在 trail 自己的決定之後、只在「沒有欠步、普通路線走得到、原本要普通跟隨」時問 `LinkShortcuts.Wants`；條件在 `LinkShortcutPolicy`（狀態：沒有戰鬥／hold／BT 路線／agent 忙、自己的邏輯是跟隨或沒有、離你 8 m 以上、冷卻 5 s；路線：省 15 m 且 ≤ 70%、第一條連結在 40 m 內，維持時省 8 m 且 ≤ 85%；連結：只限 registry 已發佈、非試用、這局沒失敗過）。成立時成為既有的 chase（`linksShorter`），不動 trail 的 cursor；`PitTrailDriver.Release` 一併結束捷徑。`AgentHost.NoteOutcome` 把失敗的連結從捷徑移除（ledger、試用驗證照舊）。F12 `06b`（預設開）。記錄 `v2.pit.shortcut`、`v2.pit.shortcutLink`、summary `rc246`；分析器 RC246。RC244 修正 `fightSeconds`、新增 `stillSeconds`。 |
| 驗證 | 測試第 148 節（狀態順序：欠步永遠優先、邏輯、路線門檻與維持、連結過濾、決策表不變、cursor 不動、釋放時結束、不寫學習／ledger／試用／示範、失敗連結移除、規則沒有名稱、RC244 修正、F12、分析器、文件）。舊 pin 依規則遷移。舊 log 估算：RC245 局戰鬥外符合條件 4 次。 |
| 下一步 | RC247 實機（2026-12-10，大地圖兩局）：沒有退步（0 卡住、0 傳送、0 漏出），示範照常；捷徑 2 次（#198，省 94 m，0 失敗）。戰鬥中示範的跳下在 35 s 後被跳過（普通 52–60 m 對沿足跡 62–69 m，從跳下點直接只要 25–36 m）→ RC248。 |

## RC248（2.0.2）：經過欠步的長度改用 NavMesh 從終點量

| 項目 | 內容 |
|---|---|
| 起因 | RC247 實機：戰鬥中玩家跳下（DropDown），隊友被戰鬥／補血留住，玩家在下面走開。35 s 後 `plainNavMeshWalks` 把欠步跳過：普通路線 60.0／52.6 m 對經過欠步 62.4／68.6 m（沿足跡），從跳下點沿 NavMesh 直接只要約 25／36 m（影子查詢）。 |
| 內容 | `TrailHost.Decide` 只在 `ShouldSkip` 原本成立時，用 `ViaStepEnd` 重算：走到欠步起點 + 欠步足跡 + `TrailPolicy.RestPastStep`（沿足跡到玩家 或 從欠步終點之後最多 4 個足跡點沿 NavMesh 到玩家，取短）。因此不跳過時寫 `v2.trail.stepWay`，summary `stepWay {checks, kept}`。分析器 RC248（舊 log 用影子查詢估算）。 |
| 驗證 | 測試第 149 節（`RestPastStep` 規則、只在原本會跳過時重算、接線順序、事件、規則沒有名稱、分析器、文件）。舊 pin 依規則遷移。RC247 局估算：跳過 5 次中 4 次當時走連結明顯較短。 |
| 下一步 | RC249 實機（2026-12-10，大地圖）：沒有退步（RC248 檢查 1、合理跳過 1；捷徑 4 次省 672 m、0 失敗；照路線過 44 次）。Chris 自己的邏輯找掩護＋補血，停在 WalkThrough #156 起步點旁 0.86 m 共 18 s，Leon 兩次 approachTimeout 後放棄這一步；戰鬥中 staging 路線 10 次 pathInvalid（普通 NavMesh 走得到，隊友自己的戰鬥邏輯拒絕路線開始）→ RC250。 |

## RC250（2.0.2）：被拒絕的路線不算失敗、起步點被佔住是等待、把停在入口的隊友挪開

| 項目 | 內容 |
|---|---|
| 起因 | RC249 實機：(1) 戰鬥中 `stagingRoute:pathInvalid` 10 次，普通 NavMesh 走得到（隊友自己的戰鬥邏輯在戰鬥中拒絕路線開始），每 2 s 重試；(2) BT 的 `GoToPoint` 開著 mustHaveWay，找不到路時遊戲會把 Bot 傳送到最近的掩護點；(3) Chris（自己的邏輯找掩護後補血）停在 #156 起步點旁 0.86 m 共 18 s，Leon 排第一、被放行後 `approachTimeout` 兩次（各一次階梯傳送）後放棄這一步。 |
| 內容 | `RouteRefusalPolicy`：路線 invalid 且普通 NavMesh 由身體到目標完整 → `stagingRoute:refused`，永遠不計（`FightTraversalPolicy.SetAside`），退避 2／4／8 s，戰鬥結束或自己的邏輯改變時立刻重問，`v2.pit.routeRefused`。`PitTrailDriver.Issue` 改 mustHaveWay=false。`StagingOccupiedPolicy`（只限 trail 步驟，Bot 自己的路線維持原時限）：1 m 內站著不動（< 0.3 m/s）且不在身後的身體佔住起步點 → Queue／Approach 只等待（不 stall、時限加上佔住時間，最多 12 s），停在 1.2 m 外面向連結，12 s 後以 `stagingOccupied` 交回（不計），`v2.agent.stagingOccupied`。`MakeWayPolicy` + `Crowd/MakeWay`：佔住 ≥ 3 s、不在戰鬥、沒被 BT 握住的隊友，用 BT 自己的移動租約往兩側平移約 1.8 m（NavMesh 可直達、離起步點 ≥ 1.3 m、離連結線與等待者進路 ≥ 1 m），最多 2.5 s，期間其他移動者的寫入照穿越時一樣跳過；每人 20 s 一次；10 s 內走回記 `returned`。summary `rc250`、agent `stagingOccupied`。分析器 RC250。 |
| 驗證 | 測試第 150 節（三個規則、RC249 接近的 10 Hz 模擬：舊規則 approachTimeout、新規則等到空出來後過去、一直被佔住 12 s 交回不算失敗；排隊時限延長；mustHaveWay 關閉；接線順序；移動租約與其他移動者跳過；規則沒有名稱；分析器；文件）。舊 pin 依規則遷移。 |
| 下一步 | RC251 實機（2026-12-10，大地圖）：被拒絕的路線 32 次、0 次算失敗（OK），但 30 次重試裡 24 次來自自己的邏輯約每秒一換；起步點被佔住、挪開都沒觸發。Ghost 的 staging 路線被自己的等補血邏輯 `BotMover.Stop` 清掉，代理在 Tracking 等不存在的路線，站 13 s 後被看門狗傳送；戰鬥後 3 個隊友被自己的邏輯留住 20 s 後被傳送；PIT 原本個性的戰鬥移動走連結，但挑掩護點用原始 CalculatePath（看不到連結）→ RC252。 |

## RC252（2.0.2）：被停掉的路線重新出發、戰鬥後帶回、隊友自己的思考看得到連結

| 項目 | 內容 |
|---|---|
| 起因 | RC251 實機：(1) Ghost 的 staging 路線（DropDown，23 m）被自己的等補血邏輯直接 `BotMover.Stop` 清掉（移動守衛不擋直接的 Stop），代理在 Tracking、沒有移動路線、`MoverStoppedShort` 只看 4 m 內，站 13 s 後 softWaitCapExceeded 傳送；(2) 戰鬥後 Ghost／Knight／Leon 被 PostCombat／PatrolCombatWait 留住，玩家在 15.9–23.4 m 外，20 s 後被看門狗傳送（全局 4 次傳送中的 3 次）；(3) 拒絕的重試 24/30 次來自邏輯約每秒一換；(4) PIT 原本個性的戰鬥移動經 `BotOwner.GoToPoint`（已開範圍），但掩護、推進、後退的選點用原始 `NavMesh.CalculatePath`，連結被剝掉。 |
| 內容 | `RouteLostPolicy`：BT 握著路線、移動沒路線、身體不動、離目標 > 2 m、代理沒在控制／排隊、沒在等自己的邏輯、沒有政策停住，1.5 s 後重下（staging 走普通 NavMesh，chase 走連結），20 s 內最多 2 次，之後交還（Tracking 中以 `released:routeLost` 結束，`FightTraversalPolicy.SetAside` 不計），6 s 後再問；`v2.pit.routeLost`。`AfterFightChasePolicy`：戰後觀察 ≥ 8 s、不在戰鬥、沒有停住、BT 沒在帶、自己的邏輯不是跟隨、站著 ≥ 4 s、玩家走了 ≥ 3 m 且距離 > 跟隨距離 + 5 m → 下一個 Leader 決策以 chase 帶回（每次戰鬥結束一次，觀察以 btRoute 結束）；`v2.pit.afterFightChase`。`OwnBrainScope`：前綴（最先）／finalizer 掛在 `BotOwner.Brain.Agent` 型別的 `Update` 上，該 agent 屬於 OwnLinks 開著、沒有 BT 路線的隊友時，以 `OwnPathAreas` 開連結範圍（`FightTraversalPolicy.ScopesOwnThinking`）。`RouteRefusalPolicy.RetryNow(..., sinceLastTry)`：邏輯改變只在上次嘗試 ≥ 2 s 後馬上重問。summary `rc252`；分析器 RC252，逐 Bot 路線結果分開 setAside／abandoned。 |
| 驗證 | 測試第 151 節（三個規則、RC251 的 10 Hz 模擬：停一次 1.5 s 後重下、一直被停 2 次後交還都在 20 s 軟上限內、24 次邏輯改變重試 ≤ 12 次、RC251 三個戰後案例 8 s 追上；接線順序、掛勾找法、summary、規則沒有名稱、分析器、文件）。舊 pin 依規則遷移。 |
| 下一步 | RC253 實機（2026-12-10，大地圖，兩局）：看門狗傳送 0（RC251 為 4）、路線遺失重下 1+1 都接回、自己思考範圍 1863／8671 次、戰後帶回沒觸發（沒有「被留住、玩家走開」的情況）。發現：一般 Bot 的 Jump 跳不夠高掉到下層，救援只比水平距離 → unstuckToExit 記成跨過，分段連結的下一段從下層開始 0.03 s 失敗；兩個隊友補血時還沒跨就交還、各算 1 次失敗 → RC254。 |

## RC254（2.0.2）：終點連高度判斷、不從下層接下一段、交還第一次擱著

| 項目 | 內容 |
|---|---|
| 起因 | RC253 實機：(1) 一般 Bot 在 Jump（分段連結第 1 段，終點在 NavMesh 外的箱頂）兩次 jumpFellShort（最高 0.71–0.74 m，往前 3.5–3.8 m，落差 1.75 m），仲裁 UnstickToNearestEnd 選 settle，`TickRecover` 只比水平距離 → `unstuckToExit` → partial → Exit → `ContinueLeg` 記 leg1 crossed（ledger 3/3，實際 1/3），下一段 gap Walk 以身體為 staging（y -0.68）開始，0.03 s `fellBelowCorridor`；(2) 兩局各一次隊友在 Queue／Tracking 時自己的補血邏輯接手，RC173w 交還 `released:ownAi`，非戰鬥照算失敗。 |
| 內容 | `RecoveryEndPolicy`：`Below`（終點高於身體 > 1 m）、`UnderSettle`（非 Drop）、`Arrived`（往 settle 時要在同一層）、`NextLegFromBelow`。`TickRecover`：往 settle 水平到達但在下方 → `v2.agent.belowExit`，`Detour("belowExit:…")`，ticket 以 `belowExitRoutedAround` 結束（失敗）。`ContinueLeg`：身體在剛走完那段 settle 下方 > 1 m → `v2.agent.legFromBelow`，結束分段，不接下一段。`OwnAiGiveBackPolicy`：未嘗試的 `released:ownAi` 每一步第 1 次擱著（`TrailHost` 記 `ownAiSetAside`），之後照算；戰鬥規則不變。summary `rc254`；分析器 RC254（含舊 log：unstuckToExit、分段開始 0.5 s 內失敗）。 |
| 驗證 | 測試第 152 節（RC253 的身體高度：箱頂 1.07、地面 -0.68；Drop 例外；入口側維持水平判斷；交還第一次擱著、一直不放手仍會走到放棄；接線順序、summary、規則沒有名稱、分析器、文件）。舊 pin 依規則遷移。 |
| 下一步 | RC255 實機（2026-12-10，大地圖）：RC254 的情況沒有發生、0 傳送。戰鬥後 Leon／Knight 的腳還走向戰鬥中自己的掩護點（107／101 m），BT 的路線還握著；Knight 81.6 m 外決定照路線走，走到一半直接走只要 11.8 m 仍繞 75 m；橋上跳下 #251 走過 175 次但終點在邊緣上、不在 NavMesh，分段連結貪心挑 #231 走進死路（#252 才接得完）、另一條繞回起點 → RC256。 |

## RC256（2.1.0）：被換掉的路線重下、路上重新比較、分段連結回溯、用實際落腳點驗證

| 項目 | 內容 |
|---|---|
| 起因 | RC255 實機（raid 160536，大地圖）：(A) 戰後移動的終點不是 BT 的目標（掩護點），RC252 的路線遺失要等身體停下（11–14 s 後）；(B) 欠步只在交派時決定一次；(C) `BuildLanes` 貪心選證明最多的下一段、不回溯，700022 繞回起點；(D) #251 等紀錄的終點在 NavMesh 外，Bot 實際落腳一致在 NavMesh 上。 |
| 內容 | `RouteReplacedPolicy`：BT 握著路線、移動有路線、`RealDestPoint` 離目標 > 3 m、身體離目標 > 2 m、沒戰鬥、自己的邏輯是跟隨、代理沒控制、沒在等 → 1 s 後重下（共用 `RouteLostPolicy` 的額度與交還），`v2.pit.routeLost` `cause`、`moverTo`、`moverOff`。`StepRecheckPolicy` + `TrailHost.RecheckActive`：`AgentHost.TrailStepAhead`（Tracking／Queue／Approach、沒握身體）離起步點 > 4 m、沒戰鬥，每 2 s 用 `ShouldSkip`（含 `ViaStepEnd`、隊友規則）重算，跳過則退休欠步、清掉 active、`AgentHost.EndFor(stepRecheck)`，`v2.trail.stepRecheck`。`LegChainPolicy` `Extend`／`Try`：`LegOrder`（終點在 NavMesh 優先、再證明數）、深度優先回溯（每個第一段最多 2000 步）、`RoundTrip`（0.5 m／0.5 m）；`LastBacktracks` 等寫進 `link.legChains.rc256`。`LandingBook` + `LandingStore`：每次 crossed 記起點／落點（離紀錄兩端 4 m／6 m 內，每筆最多 8 點），`Consistent`（≥ 2 且 ≥ 一半在 1 m／0.5 m 內，取平均）；驗證時 entry／exitOffNavMesh 的紀錄用一致點重驗，能發佈才保留，`v2.landing`；發佈後 `v2.unpublishedCrossed`。summary `rc256`；分析器 RC256。版本 2.1.0。 |
| 驗證 | 測試第 153 節（四個規則；RC255 的數字：#251 的 175 次落點、#251→#231／#252 的分段、700022 的繞回；接線順序、summary、檔案只在 Data/CoreV2、規則沒有名稱、分析器、文件）。舊 pin 依規則遷移（版本 2.1.0）。 |
| 下一步 | RC257 實機前的一局（raid 170507，2026-12-10，大地圖）：沒有錯誤；(B) 2 次合理、(C) 可用分段連結 24 → 30、橋上 #700023 被走 2 次；(A)、(D) 還沒觸發。橋上繞遠路的原因：RC246 捷徑拒絕分段連結（`link:notRegistry`）→ RC257。 |

## RC257（2.1.0）：一般跟隨的捷徑也走已發佈的分段連結

| 項目 | 內容 |
|---|---|
| 起因 | raid 170507：橋上 WT + DropDown 只以分段連結 #700023 發佈；`LinkShortcutPolicy.LinkRefusal` 只收 registry id，6 次 `link:notRegistry`；Chris／Ghost 離跳下處 1 m 仍繞 35 m，追趕的 Knight／Leon 走 #251 + #252 成功。 |
| 內容 | `LinkShortcutPolicy.ChainLink`（`LegChainPolicy.IsLegChain`）；`LinkRefusal` 多一個 `legFailedThisRaid`：分段連結要已發佈、不是試用（證明數取最弱一段）、這局沒有任何一段失敗。`LinkShortcuts`：捷徑的邊加上分段連結的每一段（每段結果都算），`LegFailed`、summary `chainsAllowed`。分析器 RC257。Fika 附加元件重建（2.1.0）。標記 `V2-RC257-SPT416`。 |
| 驗證 | 測試第 154 節（分段連結接受與拒絕、gap／暫時／示範 id 仍拒絕、接線、summary、規則沒有名稱、分析器、文件）。RC246 的 pin 依規則遷移。 |
| 下一步 | RC258：實機，在橋上讓隊友跟著、你跳下，看 RC257 一節的分段連結捷徑；同地圖再一局看 RC256 (D)。 |

## RC258（2.1.0）：讓路可以經過已發佈的走過去連結、門的狀態記錄

| 項目 | 內容 |
|---|---|
| 起因 | raid 20261212-143125（大地圖，RC257）：宿舍外樓梯每一段只靠已發佈的 WalkThrough（#340、#341）接起來，中間平台是 NavMesh 孤島。讓路找不到位置 72 次（其他地方整局 1 次）：每次約 40 點 offNavMesh、約 20 點 traversalLane、約 12 點 noPath（下一段樓梯普通 NavMesh 走不到）；你碰到的隊友多是 eligible 卻沒地方讓。另外你看到門「看起來開著，走過去瞬間變關上」，log 只有 BT 自己的保持開門次數；三次隊友在門前 4–5 s，門一直是 Interacting。 |
| 內容 | `YieldPolicy.LinkYieldRefusal`：普通 NavMesh 走不到的讓路點，可以改走一條連結：已發佈、不是試用、不是分段連結、Walk 類、不蹲、這局沒失敗（`LinkShortcuts.FailedThisRaid`）、沒有別的隊友正在跨越或經過它讓路、連結平面長度 ≤ 3 m、整條路 ≤ 5 m；每次搜尋最多 4 次連結路線查詢。`YieldController.TryLinkPath`（`NavQueryObserver.Scope` 只開 Walk 區域，`AgentHost.ShortcutAreas`），環狀搜尋與往前讓的 noPath 都會試；身體照讓路原本的方式沿轉角走過去（Walk 連結就是你走過的地面）。`yield.start` 多 `link`，`yield.end` 多 `link`、`dyAtEnd`；summary `rc258.linkYields`。`Diagnostics.DoorWatch`：開局把有導航連結的門掛上遊戲的 `OnDoorStateChanged`，你或隊友 10 m 內的狀態改變記 `v2.door.state`（誰在用門、設定狀態的呼叫鏈、這次開關由誰開始），Interacting 超過 2 s 記 `v2.door.stuck`；summary `rc258.doors`。只記錄，不改門。 |
| 驗證 | 測試第 155 節（連結讓路的規則與 raid 的數字、搜尋接線、門記錄的規則與接線、沒有名稱、分析器、文件）。START_HERE 標題 pin 依規則遷移。 |
| 下一步 | RC259：實機，帶隊友上下宿舍外樓梯、在中間平台停一下，看 RC258 一節的「over a link」讓路與 noSpot；遇到門被關上時記下大約時間，看 `v2.door.state` 的呼叫鏈。 |

## RC259（2.1.0）：連結出口保持淨空、排隊的隊友讓你先過、放寬連結讓路、門板角度記錄

| 項目 | 內容 |
|---|---|
| 起因 | raid 20261212-155036（大地圖，RC258）：你走上宿舍外樓梯（#340、#341），四名隊友每人間隔約 1 s 跨過兩條連結（走過去連結允許 1.5 m 跟隨間距，從不等出口淨空），跨完發現你在 5 m 內就停在落地處（StopNearLeader），離你 0.9–1.3 m，正好是下一個人的落腳處。Chris 跨完停在你 0.9 m 處、在 coreV2Route 中與你接觸 2.9 s 沒有讓路；兩名跨越中的隊友互相接觸達 11 s。連結讓路只有 2 次，兩次都以 busy 結束；拒絕 linkPathLong 447、linkTrial 400、linkNoPath 259。門：你從外面走進一扇往內開的門，門顯示開著、走到時門板擋在關的位置，互動顯示「關門」（狀態仍是 Open）——RC258 的狀態記錄沒有任何改變：門板動了但狀態沒變。 |
| 內容 | `Crowd.ExitClearPolicy`：(A) 跟隨步驟（trail step）在 Tracking／Queue／Approach 時，連結出口 1.2 m 內有人站著不動（< 0.3 m/s）就等，最多 6 s 後照走（等待，不算失敗；`v2.agent.exitOccupied`），站在那裡的隊友會被要求讓開（`YieldController.RequestClear`，讓路原因 `exitClear`）；跨完 4 s 內停在你 1.4 m（垂直 1.75 m）內的隊友同樣被要求讓開（`TrailHost`，`v2.trail.stepClear`）。(B) 排隊或走向起步點的跟隨步驟被你碰到 0.8 s，退回排隊位置（Approach → Queue，原因 `playerInWay`，`v2.agent.playerInWay`），等你離起步點或它 1.5 m 以上、或 6 s 後再走；同一步不重複觸發。(C) `YieldPolicy.LinkYieldRefusal` 多一個 `crossedThisRaid`：試用連結這局被走過 ≥ 2 次且沒失敗就可以讓路（`LinkShortcuts.CrossedThisRaid`）；整條路上限 5 → 8 m；連結讓路被自己的跨越接手（`busy:coreV2Route`／`busy:agentCrossing`）算 `handedToCrossing`。(D) `Diagnostics.DoorLeafWatch`（只記錄）：Harmony prefix／postfix 掛在遊戲 `WorldInteractiveObject.CurrentAngle` 的 setter（以屬性名稱找，沒有版本），你 10 m 內的門一次寫入跳超過 20°、或 Open 狀態的門板被寫到關閉角 10° 內，記 `v2.door.leaf`（含呼叫鏈）；每 0.25 s 檢查你 5 m 內的門，門板實際旋轉與角度算出的旋轉差超過 15° 記 `v2.door.leafDesync`。每局最多 600 筆。summary `rc259`。 |
| 驗證 | 測試第 156 節（出口、讓開、讓你先過、連結讓路放寬、門板記錄的規則與接線、沒有名稱、分析器、文件）。第 155 節 `linkPathLong` 改用 8.5 m；版本標記與 START_HERE 標題 pin 依規則遷移。 |
| 下一步 | RC260：實機，在宿舍外樓梯走過 WT 後停在出口附近，看 RC259 一節的 exitOccupied／stepClear／playerInWay 與 RC258 一節的接觸；遇到門板擋路時記下大約時間，看 `v2.door.leaf`／`v2.door.leafDesync` 的呼叫鏈。（RC260 改為：走過去連結變成 NavMesh；門記錄撤回。） |

## RC260（2.1.0）：已證明的走過去連結變成 NavMesh、撤回門的記錄

| 項目 | 內容 |
|---|---|
| 起因 | raid 20261212-165731（大地圖，RC259）：宿舍外樓梯每一段沒有 NavMesh，只有平台是 NavMesh 孤島，靠 WalkThrough #340、#341 接起來。隊友在連結以外的時間站在樓梯上（被推上去、讓路），身邊 0.4 m 內沒有 NavMesh，遊戲自己的 BotMover 就把身體拉回最後站過的 NavMesh 點（同一幀 1.3–1.7 m，就是看到的「瞬移」：Ghost 680–686 s、Chris 771–780 s，跟隨快照 `strict.startSampled` 為 false）。每個要跨連結的隊友都被逐一接手排隊，樓梯上互推；讓路找不到位置 64 次全在樓梯。門的問題由使用者移除造成的模組解決，RC258／RC259 的門記錄撤回。 |
| 內容 | `Topology.WalkPatchPolicy`（規則）＋ `Topology.WalkPatches`（建置）：開局發佈連結前，已證明（不是試用）、站著走、不是分段連結、路線上沒有門的 Walk 連結先試著做成 NavMesh。沿路線每 0.15 m 用 `NavMesh.SamplePosition` 找烘焙 NavMesh 沒蓋到的「洞」（兩端都要在 NavMesh 上，相距 < 0.6 m 的洞合併，> 12 m 不做）；洞的路線用 Douglas-Peucker（15 cm）簡化成幾段，每段一個沿坡度擺放的薄 Box（`NavMeshBuildSource`，area 0 Walkable），寬度用射線量兩側（地面要在路線高度 0.35 m 內、離牆 5 cm，每側最多 1.25 m）；設定取 `NavMesh.GetSettingsByID(0)`，半徑最多 0.3 m、坡度上限為最陡一段 + 5°（不低於烘焙值，超過 50° 不做）、voxel 2–5 cm、`minRegionArea` 0；`NavMeshBuilder.BuildNavMeshData` → `NavMesh.AddNavMeshData`。每個洞兩端各一條雙向短連結（area 0，洞外 0.35 m 接到洞內 0.35 m，寬度為可走寬度 − 10 cm，最多 1 m；仍由 `PrivateLinkPublisher.AddSeam` 加，永遠不在 BT 的 area）。自我檢查：每個洞的中點在 NavMesh 上、不經 BT link 的一般路徑 staging → settle 與反方向都完整且不超過路線 × 1.5 + 1.5 m；失敗就移除，照舊發佈 link。做成 NavMesh 的連結不再發佈（`navPatched`）；反方向的連結已被前一個 patch 蓋到時記 `navPatchCovered`。一幀最多建一個。跟隨：欠的一步落在 patch 上（站著的 Walk，兩個方向）就直接跳過（`v2.trail.navPatched`），不建臨時 edge；示範落在 patch 上不再學成 link。所有 patch 隨 link 一起移除（raid 結束、F12 關 link、新的一局）。F12 08b（進階，預設開）。log `v2.navPatch`（built／covered／failed／refused／removed），`link.publish.navPatches` 與 summary `rc260`。撤回：`Diagnostics.DoorWatch`、`Diagnostics.DoorLeafWatch`、Harmony 角度掛勾、`DoorLinkIndex.Doors`、summary 的 `rc258.doors`／`rc259.doorLeaf`、分析器與測試的門部分。 |
| 驗證 | 測試第 157 節（資格、洞、簡化、坡度與半徑、兩側寬度、接縫、自我檢查、建置接線、跟隨與示範、門記錄已移除、沒有名稱、分析器、文件）。第 155、156 節的門檢查移除；版本標記與 START_HERE 標題 pin 依規則遷移。 |
| 下一步 | RC261：實機，宿舍外樓梯。分析器 RC260 一節：#340／#341 應為 built（或 failed 的原因），#800005 為 covered；樓梯上的隊友不再被拉回（跟隨快照 off-NavMesh 次數應明顯少於 RC259 的 52 次）、沒有隊友被逐一接手跨樓梯、讓路 noSpot 減少。 |

## RC261（2.1.0）：開啟「抑制所有Bot生成」時進圖不再卡在 80%

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-12 兩局（大地圖，RC260，F12 01b 開著）讀到 80% 回主選單：server 端把 Bot 請求清空、回空清單，開局第一波 `BotProfileClient.CreateProfile` 拿到空的丟出 `NullReferenceException`，經 Fika `StartBotsSystem` 中斷讀取（Unity `Player.log`）。 |
| 內容 | `TestTools.SpawnEntryPolicy`（規則）＋ `TestTools.SpawnEntryGuard`（Harmony prefix，Priority.First）：01b 開著時跳過遊戲自己的生成呼叫，Task 回傳 `Task.CompletedTask`。目標用形狀找：Bot spawner 上宣告的實例方法、回傳 void 或 Task，本體或 async 狀態機（`AsyncStateMachineAttribute` 的 MoveNext）直接或經同組件一層呼叫到 profile 工廠（建立資料型別的 static 方法，回傳該型別的 Task、參數含 bot creator）；用 `PatchProcessor.GetOriginalInstructions` 讀 IL。SPT 4.1.6 找到 8 個（兩種 ActivateBotsByWave、ActivateBotsWithoutWave、SpawnBotByTypeForce、SpawnBotBTR、三個除錯生成）。測試 Bot 與 PIT 隊友用 `CreateWithoutProfile` ＋ `ActivateBot`，不經工廠。server 元件不變（仍擋其他 mod 直接向 server 要的 Bot）。log：開機一行、每種呼叫第一次跳過一行、session 標頭 `spawnEntries`、summary `rc261`。F12 01b 說明改寫。 |
| 驗證 | 測試第 158 節（工廠與入口的形狀、追蹤深度、跳過條件、說明文字、掛勾接線、沒有寫死方法名稱、F12 說明、log、沒有名稱、文件）。版本標記與 START_HERE 標題 pin 依規則遷移。離線用 dnlib 依同一規則掃 SPT 4.1.6 的 Assembly-CSharp：8 個目標，不含測試 Bot 用的 `SpawnBotsInZoneOnPositions`。 |
| 下一步 | RC262：實機。01b 開著進一局應正常讀完、沒有一般 Bot，log 有 8 個目標與第一次跳過；測試 Bot、PIT 隊友照常生成；01b 關掉時 Bot 照常。RC260 的宿舍外樓梯實機照原計畫。 |

## RC262（2.1.0）：樓梯的縫接上 NavMesh、窄樓梯也做成 NavMesh、測試 Bot 開門不再被當成卡住

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC261，01b 開著）：RC261 通過（8 個生成呼叫、開局波次跳過、測試 Bot 照常）。宿舍外樓梯 #340 因「太窄」被拒（兩側 0.40 + 0.37 m，扣兩邊 0.3 m 半徑剩 0.17 m），#341 判定「沒有洞」沒試：斷點是每段樓梯最下面一階幾十公分的縫，取樣點都離 NavMesh 不到 0.2 m。BT 關掉時一般 Bot 不走這座樓梯（實機）。測試 Bot 兩次在 `DoorInteractState` 停 3 秒被重新定位。 |
| 內容 | `WalkPatchPolicy`：`Joined`（NavMesh 直線可達，或一般路徑完整且不超過 1 m）、`Cracks`、`BridgeEnds`（縫前後最多 2 個同側取樣點）、`CrackInHole`、`FitRadius`（讓中間留 0.2 m，最小 0.1 m）。`WalkPatches`：取樣時記 NavMesh 點、相鄰點連通檢查（不算 BT 連結區域）；只有縫的路線用 `Bridge` 接縫（雙向 Walkable 短連結，經 `PrivateLinkPublisher.AddSeam`）並做同樣的雙向路徑檢查；有洞的路線先量完所有段再決定半徑，補片範圍外的縫另外接；走路類連結沒試時記 `notTried`。`TestBotTargets.WatchStuck`：身體在 `DoorInteractState`（型別判斷）時卡住計時暫停，最多 10 秒（`TestToolsPolicy.DoorHolds`）。summary `rc262`、`test.result.doorWaits`、分析器 RC262 一節。 |
| 驗證 | 測試第 159 節（連通、縫、接縫兩端、洞內的縫、半徑、窄路線的 1 mm 容差、開門規則、接線、log、沒有名稱、文件）；第 157 節逐幀建置計數的 pin 依規則遷移。用這局 log 跑分析器：舊版下「開門時被當成卡住」為 2，作為 RC263 的對照。 |
| 下一步 | RC263：實機。#340、#341 應為 `bridged` 或 `built`（較小半徑）；隊友直接走上樓梯不再接手；F12 07 設 Off 時一般 Bot 也走這座樓梯；測試 Bot 開門時不再被重新定位。 |

## RC263（2.1.0）：旁邊有門的樓梯也做成 NavMesh

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC262）：測試 Bot 開門等了 2 次、被當成卡住 0 次，RC262 開門部分通過。宿舍外樓梯下段 #340 做成 NavMesh（半徑 0.28）；上段 #341 因 `doorOnLane` 沒試：頂端平台旁邊的門，門板中心在路線 1.2 m 內。#162、#164、#171、#249、#250 同樣原因。 |
| 內容 | `WalkPatchPolicy.CrossesDoor`（路線段在平面上跨過門板線 `Close1`→`Close2_Normal`，兩端各加長 0.25 m，跨點高度與門差 1.5 m 內；平行不算）、`HasLeaf`（門板至少 5 cm）。`DoorLinkIndex.NearLane`：1.2 m 內的門，各附是否穿過；讀不到門板的門照舊算穿過。`WalkPatches.DoorOnLane` 只在路線穿過門口時拒絕，每扇門記一次 `v2.navPatch` `doorBeside` / `doorCrossed`。summary `rc263`、分析器 RC263 一節。 |
| 驗證 | 測試第 160 節（穿過兩個方向、門軸與門板端的 0.25 m、旁邊、平行、沒走到、另一層、沒有門板、常數、接線、log、沒有名稱、文件）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC264：實機。#341 的門為 `doorBeside`，#341 為 `built` 或 `bridged`；隊友直接走完整座樓梯。 |

## RC264（2.1.0）：讓路不再從窄樓梯掉下去

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC263）：#341 `doorBeside` + `built`，RC263 通過。191 次讓路中 163 次在宿舍樓梯間（1 m 一跳）；Ghost 讓路時從中段樓梯掉到走廊（讓路逐格輸入直衝下一個轉角，轉角只看平面 0.3 m，NavMesh 只有 0.2 m 寬），log 記成 `arrived`（dy -2.05）。遊戲 `BotMover.SetPlayerToNavMesh` 把離開 NavMesh 的身體拉回 2 - 3 m，teleport guard 再以 `otherFloor` 把 Chris 搬 2.1 m。 |
| 內容 | `YieldStepPolicy`：`Steer`（身體在線上的投影再往前 0.6 m，只看前 2 段、同高度 1 m 內的段）、`IsOffPath` 0.55 m、`ArriveEnd`（高度 0.8 m 內才 `arrived`，否則 `otherFloor`）、`StopAirborne` 0.2 s、`StopOffNavMesh` 0.3 s、`Recenter`（離線 0.15 m 以上且前方 0.35 m 有 NavMesh 邊緣才回線上）、`Flight`（每公尺 0.3 - 1.2 m）、`LeadOnly`。`YieldController`：讓路的路線存成陣列逐格沿線走；樓梯段上讓玩家只留往前走的點。`TeleportPolicy.RespotAfter`（不到 5 m 且非 PIT 集合，只有 `offNavMesh` 才補）；`TeleportGuard` 在 `SetPlayerToNavMesh` 期間的 teleport 記 `writer: moverSnap`、略過的補傳送記 `v2.teleport.respotSkipped`。summary `rc264`、分析器 RC264 一節。 |
| 驗證 | 測試第 161 節（直線、轉彎、上下重疊兩段、終點、邊界、偏離、到點高度、騰空、離開 NavMesh、樓梯坡度、只留往前、補傳送規則、接線、summary、沒有名稱、分析器、文件）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC265：實機。樓梯間來回走；'arrived' 掉落 0、樓梯讓路次數下降、肉眼不見二段瞬移。 |

## RC265（2.1.0）：窄路排隊，不擠不穿過隊友

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC264）：RC264 通過（掉落 0、移動器拉回 0）。玩家在宿舍樓梯上平台停 20 s，4 個隊友都走到「5 m、1.75 m 內」唯一的地方（中間小平台），互相讓路換位置：讓給隊友 67 次、隊友接觸 20 次（最長 5.18 s）。玩家往下時退路都穿過不在讓路名單裡的隊友（`pathThroughFixed`），讓路晚 1.5 - 5 s。 |
| 內容 | `ColumnPolicy`：`Project`（路線上的位置、旁偏、方向、坡度，只看同高度 1 m 內的路段，往前 8 m）、`OnWayAhead`（旁偏 0.7 m、0.2 m 以後）、`Narrow`（NavMesh 邊緣 0.8 m 內或樓梯段）、`HoldGapFor`（1.6 m + 速度 × 0.25 s，最多 +0.6）、`Decide`（排隊 / 繼續 / 放開：`clear`、`open`、`gap` 2.2 m 或往前走時 1.5 m、`timeout` 玩家在走時 4 s、`headOn` 迎面 0.5 m/s）、`RefusesApproach`（0.3 m）。`ColumnHold`：每 0.1 s 在讓路判斷之前，用移動器路徑判斷；開始排隊時停下移動器；不會兩個互等；`RefusesWrite` 擋下 PIT 跟隨的靠近寫入與穿過窄路隊友的路線。`CrowdWritePolicy.Refuses` 多一個參數；`YieldController`：不讓路給排在自己後面的隊友、`ChainRecruit`（3 m 內一個傳一個）、讓路時結束排隊；`PitTrailDriver` 排隊中的交還路線改成停下。summary `rc265`、分析器 RC265 一節。 |
| 驗證 | 測試第 162 節（路線位置、上下兩段樓梯、窄路、煞車距離、排隊 / 繼續 / 放開各種情況、靠近寫入、接線、summary、沒有名稱、分析器、文件）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC266：實機。樓梯上排成一排、讓給隊友的次數與接觸大幅下降、玩家往下時整排一起退；開闊地方跟隨不變慢。 |

## RC266（2.1.0）：樓梯上站著也能讓路，不穿過玩家

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC265）：排隊 138 次，隊友接觸最長 1.61 s。Ghost 在樓梯上段站 11 s，遊戲的 IsGrounded 一直是 false，讓路判定 airborne，被玩家撞到 1.7 s、2.3 s 都不動；讓路走到一半和休息各 18 次因 airborne 結束。玩家站在頂端平台門旁時，Chris 每 1 - 2 s 被自己的跟隨帶上來撞玩家。 |
| 內容 | `YieldReadiness.Perched`：IsGrounded 為 false 時，用 `VerticalSpeedMeter` 量的垂直速度（0.5 m/s 內）加上 `NavMesh.SamplePosition`（腳下 0.45 m 到 -0.2 m、水平 0.35 m 內）判定站著；`Eligibility` 與讓路行走（`YieldController.Drive`，`Supported`）都採用。`ColumnHold.Evaluate` 把玩家當成路線上的候選（`Ahead` 結構，`ColumnPolicy.PlayerName`），在玩家後面等沒有時間限制。summary `rc266`、分析器 RC266 一節。 |
| 驗證 | 測試第 163 節（站著的判定、接線、玩家候選、沒有時間限制、summary、沒有名稱、分析器、文件）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC267：實機。樓梯上被撞的隊友會讓開；頂端平台不再一直被撞；沒有新的掉落。 |

## RC267（2.1.0）：隊友不再繞過玩家穿門，長樓梯也能讓路

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC266）：airborne 沒讓路的接觸 0 次（原 4 次）。玩家站在頂端平台門旁時，Chris 的跟隨目的地在門後 4 m，NavMesh 路線離玩家 0.75 m（超過 `Lateral` 0.7），休息只看直線（2.5 m），36 s 內 0 次拒絕，每 2 s 撞一次玩家。下段長樓梯的讓路位置高度差都超過 2.2 m，noOptions 32 次。 |
| 內容 | `ColumnPolicy.PlayerLateral` 1.0 與 `OnWayAhead(along, lateral, player)`；`ColumnHold.Check` 等待中被帶走就再停（`Restops`）；`RefusesWrite` 等待中拒絕穿過前面那個人的路（`AheadOf`、`FillWay`：12 m 內用 `NavMesh.CalculatePath`、`OnWrittenWay`，`ThroughRefused`）；`YieldPolicy.RestWayThroughPlayer` 與 `ColumnHold.WayPassesPlayer`，`CrowdWriteGuard` 把路線交給休息規則（`RestWayRefusals`）；`YieldPolicy.FlightLeadHeight`（每 m 1 m + 0.6 m，2.2 - 4 m）與 `StairSpotOk(..., maxHeight)`，`YieldController.SampleFlightSpot`（`DeepFlightLeads`）。summary `rc267`、分析器 RC267 一節。 |
| 驗證 | 測試第 164 節（玩家 1 m、這局的門口路線、休息看路線、長樓梯高度、接線、summary、沒有名稱、分析器、文件）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC268：實機。頂端平台不再被繞過穿門；長樓梯讓路找得到位置；沒有新的掉落或一直停著不跟。 |

## RC268（2.1.0）：隊友不再被拉去繞遠路，NavMesh 補丁不穿牆、不蓋在翻越點上

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC267）：never-yielded 0（原 4），noOptions 8（原 32）。Leon 的翻越起點在箱子上，移動路線終點正確，但 `RealDestPoint`（下一個路點）離目標 4.2 - 4.7 m，`RouteReplacedPolicy` 誤判 replaced（全局 reissue 23、giveBack 7），交還後自己的跟隨走 220 m 繞路，第 8 段示範被派 6 次。舊加油站有高低差的小門，兩條走路路線（#249/#250）跟翻越 #153/#154 同位置，做成 NavMesh 後路線直接走上高低差，Ghost/Knight 卡 9 - 11 s。崎嶇路線旁小門的補丁 walkable 1.8 m、接縫 1 m，小門的橋 1 m 寬，motion.quality maxStep 0.7 - 1.25 m 集中在那裡。 |
| 內容 | `RouteReplacedPolicy.JudgedDistance`：`PitTrailDriver.TickRouteLost` 用 `ActualPathController.TargetPoint`（路線終點）判斷，拿不到才用 `RealDestPoint`；`RouteEndKept`。`WalkPatchPolicy.SharesObstacle`／`ObstacleClass`／`Refusal(..., obstacle)`（`obstacleLink`，1 m／0.75 m）與 `WalkPatches.ObstacleAt`（`CoreV2Host.ImportedEdges` 中已發佈或可發佈的 Vault/Climb、Jump）。`WalkPatchPolicy.ProvenSide` 0.6 與 `ProvenRoom`：`WalkPatches.Side` 的結果每邊最多 0.6 m（`SidesCapped`）。summary `rc268`；分析器 `rc268_section`。 |
| 驗證 | 測試第 165 節（這局的路線終點、小門兩條路線對兩條翻越、refusal 順序、0.6 m 寬度、接線、summary、沒有名稱、分析器、文件）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC269：實機。舊加油站小門走連結；兩個小門不穿牆；爬箱子再翻下的地方不來回跑；宿舍樓梯讓路沒有變差。 |

## RC269（2.1.1）：隊友踩上門檻，不再從門檻裡穿過去

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-13（大地圖，RC268）：obstacleLink 4、補丁最寬 0.60/0.50/0.50、補丁旁 snap 9（原 19），玩家看起來大致正常。崎嶇路線旁有門檻的小門：門檻頂 NavMesh 1.3 - 1.47 m、門外 0.9 - 1.0 m、門內 1.2 - 1.3 m；隊友常用的 NavMesh 路線（約 100 個轉角）在門檻東邊 0.6 - 1.0 m 斜升，比門檻低 0.25 - 0.5 m，身體穿過門檻；玩家與一次讓路（目標在門檻頂）都踩門檻。#175/#203 一直 `navMeshReproof`（且 #175 的 Downgraded 基準 82 讓它幾乎不可能再發佈），所以只能從 NavMesh 本身處理。 |
| 內容 | `ClipSpotPolicy`（純規則）：`IsSunk`（腳上 0.2 - 1.2 m 有表面）、`OnNavMesh` 0.25、`SamePassage` 2 s/1.5 m、`Find`/`Add`（0.6 m/0.6 m 合併，最多 8 點）、`ObstacleRadius` 0.05 - 0.35、`HoleRadius`、`Cuttable`（3 次）、`Grown` 0.05、`ClearOfLinkEnds` 0.2、`PlayerWalks` 0.35/0.4、`Detour`（1.5 倍 + 3 m）、`Check`（cutsOff/detour/unchecked）、`Parse`/`ToJson`（Format 1）。`ClipSpots`：`Watch` 每 0.2 s 探測隊友（射線 + 小球，玩家靜態碰撞層，排除地形、`WorldInteractiveObject`、`Player`），`NavMeshObstacle` 挖洞（同 RC220 掉落點），8 點環檢查，`Data/CoreV2/{map}.clipspots.json`；接在 `CoreV2Host` 開局、`OutOfMapRescue.Tick`、外掛主迴圈（MotionQuality 之後）。summary `rc269`；分析器 `rc269_section`。版本 2.1.1（Fika 附加元件與 server 元件未改，仍 2.1.0）。 |
| 驗證 | 測試第 166 節（這局的門檻高度、正常路線不算、合併與半徑、三次才挖、連結端點、繞路判斷、檔案來回、接線、summary、沒有名稱、分析器、文件、版本）；前面各節的版本 pin 依規則遷移。 |
| 下一步 | RC270：實機。有門檻的小門三次後踩門檻、下一局開局就挖好；沒有 undone；其他地方沒有變差。 |

## RC270（2.1.1）：門檻橫跨整個門口時，隊友也會踩上去

| 項目 | 內容 |
|---|---|
| 起因 | 2026-12-14（大地圖，RC269）：水泥圍牆小門（約 -208.7, -29.5），玩家過門高度 0.43 m，隊友 0.05 - 0.10 m；RC269 偵測到 2 次（`Fence_concrete_01_A_COLLIDER` sunk 0.21、門框 wall），之後玩家踩在門檻上（+0.36 m）被舊的 `PlayerWalks`（0.4 m）誤判，點被拒絕。門檻橫跨整個門口，挖洞只會斷開。IL 確認 `BotMover.CastFromPos`：`NavMesh.SamplePosition` 0.2 m 後往下 `Physics.Raycast` 0.2 m（`PlayerCollisionsMask`）設 `BotOwner.Transform.position`，打不到就用導航點，所以 Bot 身體高度跟著導航。雪人點挖洞 kept，有效。 |
| 內容 | `ClipSpotPolicy`：`PlayerSameLevel` 0.15（取代 `PlayerDy` 0.4）、`PlayerOnTop`（高 0.15 - 0.6 m，範圍 +0.2 m）、`StepPassages` 2、`LiftsByPlayer`、`LiftsAfterCut`（cutsOff/detour 且 3 次）、`InLiftReach`（半徑 + 0.6、高差 0.6）、`Liftable`（0.15 - 0.5）、`Cuttable` 排除 Lift/PlayerOnTop、`SampleSeconds` 0、Format 2（Format 1 的 playerWalks 拒絕重開）。`ClipSpot.PlayerOnTop/Lift/LiftWhy`。`ClipSpots.Install`：`BotMover.CastFromPos` postfix（`AccessTools`、`BotData._owner`，失敗不動），`SphereCast` 0.2 m 從 +0.6 m 往下，`Counts` 排除地形/門/人；`MakeLift`、`RebuildLifts`；事件 `playerOnTop`/`lift`/`lifted`；summary 新欄位；分析器 `rc270_section`。版本仍 2.1.1，標記 RC270。 |
| 驗證 | 測試第 167 節（這局的玩家高度與隊友高度、台階判斷、抬升高度、抬升範圍、挖洞失敗轉抬升、Format 1 重開、檔案來回、接線、summary、沒有名稱、分析器、文件）；前面各節的標記 pin 依規則遷移。 |
| 下一步 | RC271：實機。hook 有裝上；圍牆小門兩次後隊友踩門檻，下一局開局生效；其他地方沒有被誤抬升。 |

## 附錄 A：每個 RC 給實作 session 的起始指示

每個 RC 開新 session 時，第一句話建議是：

> 請讀 `docs/CoreV2-Architecture_zh-TW.md`、`docs/CoreV2-Interfaces.md`、`docs/CoreV2-Roadmap_zh-TW.md` 的 RC16x 一節，以及上一個 RC 的 `START_HERE` 文件，然後實作 RC16x。完成後跑完整 QA、做本機 commit，並告訴我下一個 RC 的內容與建議的模型和 effort。

實機 log 回來後，在同一個 session 或新 session 說「這是 RC16x 的 log」，由它跑 `QA/Analyze-RaidLog.py` 並對照該 RC 的驗收條件。

## 附錄 B：模型與 effort 的選擇理由

- **Opus 5.5／high（大部分 RC）：** 需要在既有的寫入權限層、控制呼叫點與 QA 結構檢查之間精確接線，也要處理幾何與時序的邊界條件。
- **Sonnet 5.5／high（RC167）：** 以 BepInEx 設定、EFT 產生 API、SPT server 路由為主，規格明確。
- **Sonnet 5.5／medium（RC175 的彙整腳本、日常 log 統計）：** 腳本化之後成本很低。
- **Fable 5.2／high（決策點的設計複審）：** 只在需要重新審視整體設計時使用，不用在逐 RC 的實作上。RC171h 的蹲姿規劃（2026-11-16）屬於這一類；RC171h 的實作用 Opus 5.5／high。
