# Bot Traversal 2.0.2

讓 Bot 會翻越、攀爬、跳躍、跳下、鑽過窄處，跟你走同一條路。Bot Traversal 從你自己的移動學會地圖上的這些地方，把它們變成只有 Bot Traversal 看得到的導航連結（link），讓你的 PIT 隊友和其他 Bot 使用。

適用 SPT 4.1.6。版本標記 `2.0.2+RC238.SPT416`（`V2-RC238-SPT416`）。

## 它會做什麼

- **跟著你學：** 你翻過圍欄、爬上箱子、跳下平台、從窄縫走過去，Bot Traversal 會記下來。通過檢查的動作在同一場 raid 就能用，不用等到下一場。
- **連續動作也學得會：** 爬上去、在上面走幾步再跳下，這種中間不在 NavMesh 上的組合，會接成一條連續的 link。中間那段路只走你測試過的線，需要蹲下的地方才蹲。
- **隊友跟上你：** PIT Fireteam 的隊友會在你走過的地方照著做，依序排隊，一個過了下一個再過，不會擠在同一處。走不過去時會換方法、繞近路，最後才傳送。
- **你倒下後隊友照樣會用：** 你死亡後 raid 還沒結束時，隊友改當一般 Bot，學到的地方照樣能用；正在跨越的那一步會先走完。
- **其他 Bot 也會用（預設開啟）：** 一般 Bot 會在自己的移動中使用學到的地方，但不會被傳送。
- **越用越準：** 每次跨越的成功與失敗都會記錄。試用中的 link 失敗一次，這場 raid 就不再用；累積失敗的會被隔離。
- **不需要 PIT：** 沒裝 PIT Fireteam 時，其他 Bot 仍然會學習、發佈並使用這些地方。
- **Fika 多人：** 每位玩家都能示範。client 的示範會送到 host，由 host 驗證後發佈給所有 Bot。

## 需求與相容性

| 項目 | 說明 |
|---|---|
| SPT | 4.1.6（必要） |
| PIT Fireteam | 選用。用 1.1.2 到 1.1.4 測試過。Bot Traversal 用 plugin id 與成員名稱找 PIT，不看版本號 |
| SAIN、ORBIT | 選用。偵測到時，一般 Bot 的移動會透過它們自己的路線使用學到的地方。ORBIT 3.4.0、3.5.0 都實測過 |
| Fika | 支援，有沒有 Headless 都可以。見下方「Fika 多人」 |
| Adaptive Bot Culling | 相容。你的隊友、測試 Bot、正在跨越的 Bot 不會被它停掉 AI 或動畫 |
| Smoothie | **已知問題**，見下方 |

## 安裝

1. **客戶端（必要）：** 把 `BotTraversal.dll` 放到 `BepInEx/plugins/BotTraversal/`。第一次啟動時會在同一個資料夾建立 `Data/`。
2. **Fika 附加元件（只有用 Fika 時）：** 把 `BotTraversal.FikaSync.dll` 放在 `BotTraversal.dll` 旁邊。host、每個 client、Headless 都要放。單機遊玩不用放；放了也只會因為沒有 Fika 而不載入。
3. **server 元件（選用）：** 只有要用 F12「Bot Traversal Test Tools」的「01b Suppress All Bot Spawns」或測試 Bot 時才需要。把 `BotTraversalServer` 整個資料夾複製到 SPT 的 `user/mods/`，然後重新啟動 SPT server。server 元件目前是 1.0.1，可以和客戶端 2.0.2 一起用。
4. 確認安裝：BepInEx 的 `LogOutput.log` 裡有 `Bot Traversal 2.0.2 loaded: V2-RC238-SPT416`。有放 Fika 附加元件時還有 `Bot Traversal Fika Sync 2.0.2 loaded`（附加元件要和 Bot Traversal 同一版）。

從舊版升級：直接覆蓋 DLL。學到的資料會保留並沿用。

## Fika 多人

- 所有 Bot 都在 host 上跑，所以 link 只由 host 驗證、發佈，存在 host 的 `Data/`。
- 每位玩家都在自己的遊戲裡錄製示範。client 錄好的示範透過 `BotTraversal.FikaSync.dll` 送到 host，host 用自己的檢查與 Bot 身體測試驗證後才發佈。每位玩家的示範分開計算。
- 有 Headless 時，Headless 的遊戲世界裡沒有本機玩家：它不錄製、不帶隊友、不參與讓路；一般 Bot 的範圍改從最近的真人玩家算起。
- Headless 上 Bot Traversal 的 raid 只要遊戲世界在、遊戲開始了就會跑。RC235 以前 Headless 上的 raid 從來沒有開始（沒有記錄、沒有發佈 link、一般 Bot 沒有用 link，client 送來的示範也被清掉），請 host、每個 client、Headless 都換新版。
- raid 沒有開始時，BepInEx 的 `LogOutput.log` 會寫 `[BT] raid not running: 原因`（例如 `noMainPlayer`、`gameNotStarted`、`fikaClient`、`traversalOff`），附上 Fika 角色、IsServer、IsHeadless、有沒有本機玩家、遊戲狀態；開始時寫 `[BT] raid running`。Fika client 上看到 `fikaClient` 是正常的（raid 由 host 跑）。
- Bot 在 host 上翻越、攀爬時，其他玩家的畫面也會看到翻越動作。RC237 以前 client 只看到 Bot 的位置移過障礙物，像是直接穿過窗戶。要 host（或 Headless）換新版才有效。
- client 示範的跳下（以及往上跳），host 會用自己的 NavMesh 重新判斷。以前 client 沒有可用的 NavMesh，送來的跳下全被當成「只是一段」，當局不會發佈，要等下一局才變成 link；現在當局就會發佈。
- Headless 沒有 F12 選單。要 Headless 的除錯記錄，請改 Headless 自己的 `BepInEx/config/bottraversal.standalone.cfg`，把 `[Bot Traversal]` 下的 `03 Debug Log寫入` 設成 `true`。記錄寫在 Headless 自己的 `BepInEx/plugins/BotTraversal/Data/Logs`，不在 client 那邊。Fika 預設每局結束後會重開 Headless，`LogOutput.log` 會被覆蓋，上一局的在 `LogOutput_prev.log`。
- 跟著你的隊友由你帶領；跟著別的玩家的隊友，在 host 上照一般 Bot 的規則使用 link。

## F12 設定

預設值就是一般遊玩用的設定，通常不用改。開發者選項要在 Configuration Manager 勾選「Advanced settings」才會出現。

| 設定 | 預設 | 用途 |
|---|---|---|
| 01 Enable Bot Traversal | 開 | 總開關。關掉後 Bot 的移動和原版一樣 |
| 02 Friendly Pass-Through | 關 | 開：隊友可以穿過你和彼此。關：輪流通過，閒著的隊友被碰到會讓開 |
| 03 Debug Logging | 關 | 寫出詳細記錄，回報問題時用。檔案很大，平常請關 |
| 06 Moving Follow Distance | 5 m | 你一直移動時，PIT 隊友持續靠近到這個距離，不會停在 PIT 的跟隨半徑外。0 = PIT 原本的行為 |
| 07 Bots Using Learned Routes | AllNonPit | 除了你的 PIT 隊友，還有哪些 Bot 使用學到的地方：Off（沒有）／TestBotsOnly（只有測試 Bot）／AllNonPit（其他所有 Bot） |
| 07b Other Bots In Combat | 開 | 戰鬥中的 Bot 也可以使用 |
| 07c Other Bots Range | 0（整張地圖） | 只讓玩家這個距離內的 Bot 使用（多人時從最近的玩家算） |
| 07d Other Bots Limit | 40 | 同時使用的 Bot 上限，近的優先。遊戲變慢時調低 |
| 09 Collision Yield／10 Distance | 你和隊友／1.0 m | 02 關閉時，閒著的隊友被碰到或快被撞到時讓開多遠 |

「Bot Traversal Test Tools」一節是給測試用的，預設全部關閉。

## 資料與記錄

- `Data/CoreV2/`：每張地圖學到的地方與成功、失敗紀錄。請不要手動修改。
- `Data/Learning/`：舊版的資料，只會讀取，不再寫入。
- `Data/Logs/`：只有開啟「03 Debug Logging」才會寫入，每場 raid 一個 `.jsonl` 檔。一場 30 分鐘的 raid 可能有 20 MB 以上，記得定期清理。

**回報問題時**，請開啟 03、重現問題後附上：
- 那一場的 `Data/Logs/*.jsonl`（Fika 多人時，host 和相關 client 的都要）
- `BepInEx/LogOutput.log`
- 發生的大約時間與地點，以及你裝了哪些 mod

## 已知問題與限制

- **Smoothie（1.1.0）會讓隊友變慢、卡住：** Smoothie 會暫停它判斷為看不到的動畫器，並改動障礙物與人群（crowd）的更新。實測裝著它時，隊友動畫凍結和看門狗介入明顯變多，工廠出現傳送；拿掉後恢復正常。建議關掉 Smoothie 裡和動畫暫停、障礙物和人群更新有關的選項，或不要一起使用。
- **隊友會跟你跳一樣高：** 你跳下很高的地方時，隊友也會跟著跳，可能和你一樣受摔傷。
- **Fika 多人與 Headless 還在實機驗收：** 規則都有離線測試；Headless 上的 raid 從 RC236 起才會開始，還沒有完整跑過。遇到問題請附上 host（或 Headless）和 client 的記錄回報。
- **別的玩家的隊友不會沿那位玩家的足跡走：** 在 host 上它們是一般 Bot，只在自己的路線上使用 link。
- **還沒完整測過的情境：** 戰鬥中的跨越、Sandbox（Ground Zero）、只帶一個隊友、沒裝 PIT 時一般 Bot 實際跨越。如果遇到問題，請照上面的方式回報。
- **學習需要示範：** 地圖上沒人示範過的地方，Bot 不會自己發明走法。新地圖剛開始時，隊友可能要靠繞路或傳送跟上，你多走幾次就會改善。
- 少數使用者回報進 raid 的讀取時間變長，以及 PIT 在主選單的選項消失。開發端沒有重現；Bot Traversal 在你出生之後才做 raid 初始化（約 0.05 - 0.3 秒，只做一次），也沒有修改任何選單或設定介面。若你遇到，請附上 `LogOutput.log` 回報。

## 給其他 mod 作者

- 公開 API（`TraversalApi`，ApiVersion 3）：查詢 Bot 是否正在跨越、事件、暫停 Bot Traversal 對某隻 Bot 的控制、登記你自己的移動模組。
- 多人學習的傳輸（`LearningNetworkBridge`，版本 1）：讓網路模組把玩家的示範送到 host。
- 說明見 `docs/Api-ForModAuthors_en.md`（英文）與 `docs/Api-ForModAuthors.md`（中文）。

## 2.0.2 的主要改變

- **跨越中不被其他 mod 打斷：** Bot 走 link 的期間，其他 mod 直接讓它移動、停下、跳躍或傳送的指令會被擋下，例如戰鬥 mod 的原地停下，以及 ORBIT 3.5.0 的隊伍讓位和「失去支撐就拉回」。你帶的隊友被你的指令傳送（例如集合）時照舊有效。
- **掉出地圖的 Bot 拉回來：** Bot 走到地圖沒有地板的地方往下掉（在空中 1.5 秒、腳下 100 m 內都沒有地面），或掉到比最後站過的 NavMesh 低 10 m 以上、附近又沒有 NavMesh 時，BT 會把它傳送回最後站過的位置或最近的 NavMesh。其他 mod 的救援會先處理，BT 是最後一道；同一個 Bot 60 秒內最多救 3 次。被其他 mod 休眠的 Bot（例如 ORBIT 的 Ghost 模式）BT 不會接手跨越。
- **把掉出地圖的洞從 NavMesh 挖掉：** 只拉回來的話，Bot 的路線還是會走回同一個洞。BT 會記下每個 Bot 走出 NavMesh 的位置（每張地圖一個檔案 `Data/CoreV2/<地圖>.fallspots.json`），幾公尺內的算同一個點，用 Unity 的 NavMesh 挖洞（carving）把那一圈從 NavMesh 挖掉，所以遊戲和每個移動 mod 算路線時都會繞開。挖洞會避開 BT 跨越連結的兩端；挖完半秒會檢查周圍的路有沒有被切斷，切斷了就復原、這個點以後不再挖。同一個點掉過 2 次以上，之後每場一開始就先挖好。
- **SAIN 自己的路線也會走學到的地方：** SAIN 戰鬥時不經過遊戲的 GoToPoint，而是自己問 NavMesh（自己的移動、到敵人的路、找掩體、側移）再沿自己的轉角清單走，所以以前 SAIN 的路線從來不會經過學到的窗戶。現在這些查詢會看到一般 Bot 的連結：敵人追玩家時可以翻窗、跳下；BT 在連結前接手跨越，過去之後把 SAIN 的轉角往前推一格，或讓 SAIN 自己重新算路。這些查詢是看程式碼裡呼叫了什麼找到的，沒有寫死 SAIN 的版本或類別名稱。
- **BT 接手時連 SAIN 的轉身也暫停：** SAIN 有自己的平滑轉向，每一幀會把身體轉回它最後瞄的目標（通常是玩家）。以前 BT 只暫停 SAIN 的移動和「視線目標」，翻窗前要對準窗戶時身體會被 SAIN 一直轉回去。現在 BT 抓著身體時 SAIN 的轉身也停住，交還後 SAIN 再接著轉。
- **睡著的 Bot 不算偷跑：** 有些 mod 會把離玩家很遠的 Bot 收起來（身體關掉、在背景模擬），醒來時再把身體放回去。以前 BT 看到這種身體一下子到了連結另一端，會以為 Bot 沒經過 BT 自己跨過去，把那個 Bot 的連結暫停一陣子。現在 BT 會記下哪些身體睡過，睡著或剛醒的身體這樣移動不算。
- **別的 mod 先救回來的掉落也記下來：** 移動 mod（例如 ORBIT）通常在 Bot 掉下去零點幾秒內就把它拉回來，比 BT 的 1.5 秒早，所以以前 BT 從來沒看到這些掉落，那個洞也沒被挖掉。現在 BT 看到 Bot 離開地面往下掉、腳下 100 m 內沒有地面，而且 3 秒內被別人放回比掉落最低點高的 NavMesh 上時，就記下它走出 NavMesh 的位置，跟 BT 自己拉回來的一樣挖洞。不認是哪個 mod 拉的，也不看版本。
- **被別的 mod 移出地圖的 Bot 不算掉下去：** 有些 mod 會把 Bot 直接移到地圖外（例如你離開 raid 時把隊友一起帶走）。以前 BT 把這當成掉出地圖，一直把它們拉回來，還把它們站過的地方當成洞挖掉。現在 BT 看得出身體是被移過去的：一下子移動的距離比掉落或跑步能走的還遠，或被別人傳送過。這種身體留給移動它的 mod 處理，BT 不拉回、也不記成掉落點。挖洞後周圍找不到能檢查的路時，那個洞會復原，不會留著。舊版留下的掉落點檔案可能有這種誤判，讀檔時會丟掉、重新開始記。
- **隊友自己的 AI 在做事時不會被一直傳送回來：** 隊友自己的 AI 接手時（例如打完後去找敵人），BT 會等它 20 秒，超過才把隊友傳送回你身邊。如果同一種行為剛被這樣打斷過，隊友又馬上回去做，BT 就不再傳送，讓它做完；最多等 120 秒，還是不會無限等下去。
- **每種示範最多 20 筆：** 每局最多處理 60 筆示範。以前同一種示範可以把 60 筆用光：曾有 Fika client 開局 50 秒內就被短短的走過用完，之後的跳躍、翻越、攀爬都沒送到 host。現在每種示範（走過、跳下、跳躍、翻越、攀爬）每局最多佔 20 筆，超過的略過、不算進 60 筆。你自己、送到 host 的、host 收每位玩家的，都照這個規則。
- **新地圖也會開始學：** 以前一張地圖還沒學過任何東西（沒有學習檔，也沒有候選），或這一局沒有任何 link 能用時，BT 整局關掉 Core v2，你和 Fika 其他玩家在這張地圖的示範都不會被記下來，新地圖就永遠學不起來。現在沒有 link 時 BT 會留在「學習」狀態：照樣記下你的示範、存進 `Data/CoreV2/`，能用的馬上發佈；有了第一條 link 就照平常運作。
- **跳上 NavMesh 外的頂面後原地等：** 隊友跟著你跳上一個沒有 NavMesh 的頂面，而你還站在上面時，以前會被交還給一般的移動，被拉到最近的地面（可能往下掉）。現在它會停在頂面上等，你離開後再照你的路線走下來；最多等 20 秒，打起來或要治療時照常放手。
- **起跳方向偏就先等：** 跳過小縫前，除了站的位置和面向，現在也會預測落地時離中線多遠；方向偏得會落到旁邊時先修正方向再跳，不會掉進縫裡。
- **排隊後的 Drop 不再先退一步：** 隊友排隊等前一個跳完時，常常已經站在邊緣上；以前放行後會先走回後面的起跳點、轉身再跳。現在站在 Drop 的線上、邊緣高度的隊友直接從原地跳下。
- **Jump 的替代連結要真的跨過去：** 隊友跳不過去時，會改走附近不用助跑的連結（翻、爬、走、跳下）。以前只看替代連結的起點和終點離 Jump 近不近，結果曾經挑到「爬上 Jump 起跳的那個箱子」：它停在起跳點，根本沒跨過去，隊友接下來只好繞遠路或被傳送。現在停在 Jump 起跳點的連結不算替代；Jump 落在 NavMesh 外時，替代連結也要落在同一個地方。
- **示範中間走的一段可以更長：** 你在兩段動作之間走過的一段（例如爬上去後沿著頂面走到另一頭再跳下），以前最多 3 m 才會接成一條連續的路線，現在最多 4.5 m；一樣要整段測試過身體過得去、每一步腳下有地面。
- **在窄的頂面上翻越時不再退太遠：** 翻越（Vault）前隊友會先往後退一點助跑。以前不管後面有多少空間都退 1.2 m，站在窄的頂面上時會從旁邊掉下去。現在會先量後面還有多少地面，空間不夠就只退那麼多（至少 0.3 m），不會整個站著不動。

## 2.0.1 的主要改變

- **連續動作接成一條 link：** 爬上去、在上面走一小段（最多 3 m，可以跨過窄縫）再跳下，會接成一條 link，隊友和一般 Bot 都會走。
- **中間那段走得更穩：** 中間那段用角色身體真正會碰到的碰撞層檢查地面與空間，只沿測試過的線走；需要蹲的地方，接近障礙才蹲下。
- **你倒下後 raid 繼續：** 隊友改當一般 Bot，正在跨越的那一步先走完；離開 raid 時才結束。
- **Fika 多人學習：** client 的示範送到 host 驗證、發佈；支援 Headless。新增 `BotTraversal.FikaSync.dll`。
- **記錄更完整：** 每次中間路段的測試結果、隊友交接與多人學習都會寫進記錄，方便回報問題。

## 2.0.0 的主要改變

- 已經走得通的「跳下再爬上」組合不再另外發佈，隊友不再跳到 NavMesh 外的平台上、不再繞遠路。
- 隊友跳到 NavMesh 外的中途點時，下一個隊友先在入口等。
- 身體不在 NavMesh 上時不會退到凹處；站在走不上去的起點下方時，改走附近的短路線。
- 追趕你的隊友不再互相讓路；跳躍時追趕不會中斷。
- 隊友身邊開著的門保持開著，不會被關上、不會在門前慢走；卡在關著的門前時會先開門再考慮傳送。

每一版的詳細修正與測試方式見 `START_HERE_RC169_1.0.1_zh-TW.md`，開發路線圖見 `docs/CoreV2-Roadmap_zh-TW.md`。
