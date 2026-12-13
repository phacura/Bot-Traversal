# Bot Traversal 2.1.0 / RC264：讓路不再從窄樓梯掉下去（含 RC263：旁邊有門的樓梯也做成 NavMesh；RC262：樓梯的縫接上 NavMesh、窄樓梯也做成 NavMesh、測試 Bot 開門不再被當成卡住（含 RC261：開啟「抑制所有Bot生成」時進圖不再卡在 80%（含 RC260：已證明的走過去連結變成 NavMesh、撤回門的記錄（含 RC259：跨過連結後隊友不再擋在出口、排隊的隊友讓你先過、記錄門板角度（含 RC258：樓梯平台上的隊友可以經過已發佈的連結讓路、記錄門被誰打開或關上（含 RC257：隊友一般跟隨時也走分段連結（例如橋上的走過去再跳下）（含 RC256：打完架不再被舊掩護點帶走、走去起步點的路上重新比較、連續動作找完整接法、用 Bot 實際落腳的地方發佈（含 RC254：跳上去失敗掉到下層不再被當成跨過，隊友補血交還的那一步不再算失敗（含 RC252：隊友的路線被自己的邏輯停掉會重新出發，戰鬥後站著不動會被帶回你身邊（含 RC250：隊友停在入口擋路時會被挪開，戰鬥中被拒絕的路線不再算失敗（含 RC248：戰鬥後隊友不再因為你走遠繞了一圈就放棄你示範的捷徑（含 RC246：隊友一般跟隨時也會走已驗證的連結抄近路（含 RC244：記錄戰鬥結束後隊友被它自己的邏輯留在原地多久（含 RC242：戰鬥中隊友自己的移動也能走已學會的連結（含 RC241：戰鬥結束後隊友接著走你的路線，不再繞遠路（含 RC240：PIT 隊友在戰鬥中也照樣跨越，不會看到敵人就放棄（含 RC238：Bot 的翻越通知真的送出去了、client 的跳下當局就發佈（含 RC237：多人遊戲時其他玩家也看得到 Bot 翻越、攀爬——補上遊戲自己的翻越通知（含 RC236：Fika Headless 上的 raid 會開始了——沒有本機玩家也照樣跑，並在 BepInEx log 說明 raid 為什麼還沒開始（含 RC235：每種示範各有份額——同一種示範每局最多 20 筆，跳躍、翻越、攀爬不再被短步行擠掉（含 RC234：新地圖也會開始學——沒有 link 時進入學習狀態，照樣記下示範（含 RC233：實機驗收（含 RC232：跳上 NavMesh 外的頂面後原地等、起跳方向偏就先等、排隊後的 Drop 不再先退一步（含 RC231：實機驗收（含 RC230：Jump 的替代連結要真的跨過去、示範中間走的一段可到 4.5 m、窄頂面上的翻越縮短助跑（含 RC229：實機驗收（含 RC228：隊友自己的 AI 不再被看門狗一直傳送回來（含 RC227：實機驗收（含 RC226：被別的 mod 移出地圖的 Bot 不算掉下去、檢查不了的挖洞復原（含 RC225：別的 mod 先救回來的掉落也記成掉落點，版本 2.0.2（含 RC224：實機驗收（含 RC223：睡著的 Bot 不算偷跑（含 RC222：接手時暫停 SAIN 的轉身、記下接手提早結束的原因（含 RC221：SAIN 自己的路線也走學到的地方（含 RC220：把掉出地圖的洞從 NavMesh 挖掉（含 RC219：掉出地圖的 Bot 拉回 NavMesh、不接手休眠中的 Bot（含 RC217：跨越中擋下其他 mod 對 Bot 身體的寫入、ORBIT 3.5.0 的支撐檢查暫停（含 RC216：版本 2.0.1、README 更新（含 RC215：Fika 多人學習——每位玩家在自己的遊戲錄製示範，client 透過 Fika 附加元件送給 host，host 用自己的 Bot 身體測試驗證後發佈；Headless 的玩家不錄製、不帶隊友（含 RC214：玩家死亡後 BT 繼續運作：隊友改當一般 Bot 使用 Link，正在走的 crossing 先走完（含 RC213：水管與窗台之間的那一步改從測試過的起點、沿測試過的線走；跨過窄縫時站著走，接近窗台才蹲下（含 RC212：gap 測試改用角色身體真正會碰到的碰撞層找地面、檢查身體；gap 兩端是你站過的點，算有地面（含 RC211：水管與窗台之間的那一步改沿你走過的點、可以跨過窄縫，Climb 上去的頂上直接接下一段；每一次 gap 測試都記下失敗在哪裡（含 RC210：Climb 上去走幾步再跳下也接成一條 link，一般 Bot 也會走；隊友走得了、一般 Bot 不會走的 link 逐類說明（含 RC209：版本 2.0.0、已走得通的跳下再爬上不再發佈、隊友不再退到凹處或繞遠路、追趕時不互相讓路、工廠隊友身邊的門保持開著（含 RC208：沒有落差的跳下走到對面就算完成、追著你跑的隊友不再互相讓路、路線重算放慢；英文 API 文件（含 RC207：下雙木板時隊友不再往回走幾步、小門的短跳記成門的跨越（含 RC206：追趕不再越過你還在走的那一步、已知 link 旁邊走一步不再當成跨越、F12 預設改成一般遊玩用（含 RC205：F12 改寫給一般玩家、測試工具改為進階設定、抑制所有 Bot 生成（含 RC204：從 lane 掉到下層時不再退後重來、備用連結只用同一層的（含 RC203：在站著的你身旁停下不算煞車、往上爬的 Walk 不再被當成卡住（含 RC202：跨越後你還在走時隊友不再原地停一下（含 RC201：反方向走過很短的已知 link 不再被當成那條 link、不動只算跟隨距離外（含 RC200：走不到的下一步，沿著你走過的路走過去（含 RC199：跳下後停在終點前就算落地完成、「已經在 Drop 裡」要在自己的路線上（含 RC198：前進要等前面每一隻都過去、測試 Bot 在 link 上時目標先等（含 RC197：排第一的隊友先走到起點後面等，驗收矩陣用文件裡的指標（含 RC196：卡在中途的隊友先從起點再走一次，最後才傳送，而且傳到對面（含 RC195：跳下的助跑沿你的路線走，在你蹲下的地方才蹲（含 RC194：蹲著跳下那段失敗的隊友會再試（含 RC193：蹲著過去再跳下的地方隊友也蹲；小坑爬得出來（含 RC192：小門第一次也跟過去——跑過門檻時在空中的時間不算進 0.7 秒；舊核心的程式碼刪除（含 RC191：舊核心不再執行——Core v2 還在用的記錄、黑盒子、人群規則與追趕掛勾搬過來，F12「11」「13」拿掉（含 RC190：崎嶇 WalkThrough 不再回頭轉圈——短的示範兩端都要是 link 的兩端（含 RC189：小門那一步記成已發佈 WalkThrough 的跨越；舊學習器有、Core v2 沒有的逐筆說明原因（含 RC188：玩家示範成功的都學——用在空中的時間判斷，不用大小的窗；水管不再往後跳下（含 RC187：橋旁「踩到平台再跳下」的隊友跟隨修正——踩下一小步到已知的 DropDown 也算示範，跳下的上限 3.5 m（含 RC186：小門與雙木板的隊友跟隨修正——你走過已知的 WalkThrough 也算示範，走開過就不再當成同一串（含 RC185：你的示範改由 Core v2 自己記錄，舊核心的學習器不再需要（含 RC184：學習器停用的跳下也能當下接成 link；Core v2 自己的讓路判斷與 PIT 相容層（不看 PIT 版本）（含 RC183：示範的「爬上去再跳下」當下合成一條 link 發佈、RC182：示範的當下就以試用 link 發佈給一般 Bot；Core v2 自己記下你的示範；每局多出的 30 秒 JSONL 修正（含 RC181：開局等遊戲開始、NavMesh 穩定才驗證 link（修 RC180 的 0 條 link）；補血後不再放棄 link 繞遠路；試用 link——證明不夠的新 link 先給 Bot 試走（含 RC180：PIT Fireteam 改成非必要——沒裝 PIT 時這一局照樣開始，學習、發佈與一般 Bot 的 link 照常；隊友繞遠路去追一步 Climb、治療卡住後所有 Traversal 都不執行兩個問題修正（含 RC179：治療中的隊友不再沿 BT 已放掉的路線走過 link；舊核心退役第三步——移動寫入權限與防拉回 patch 改由 Core v2 擁有（含 RC178：舊核心退役第二步——傳送位置、PIT 環境、Fika 同步與每幀分派改由 Core v2 擁有、RC177：舊核心退役第一步——Core v2 改用自己的輸出、隊友名單與純規則；撤回只為 FumsCustoms 做的 link agent type、RC176a：同方向重複的示範不再當成來回、玩家走在 NavMesh 上但隊友繞遠路時記下斷在哪裡、RC176：PIT 隊友預設改用 Core v2（舊核心保留可切回）、舊核心退役計畫、驗收矩陣的切換條件（含 RC175f 自動發現改成只要同動作有夠強的模板就收下、Climb 比對時不看頂端深度、太高改照遊戲自己的攀爬高度、RC175e Vault 還是 Climb 改照遊戲自己的限制判斷、已經學過的 link 也標出來、落地點多找幾個位置、RC175d 自動發現在障礙物邊緣與接縫也量得到、被拒一次不再封住整個障礙物、斜著探到時改成正對著量、RC175c 自動發現順著找到的障礙物往另一面與兩旁補探、兩面都標而且標得快，開了 ORBIT Takeover 的測試 Bot 也照 BT 指令走，link 成本改看 Bot 自己過的時間、隊友會從廂型車另一邊穿過車內、RC175b 自動發現兩個方向都標、一排障礙物每一個都標，沒有槍的測試 Bot 會換一個設定檔，測試 Scav 不再被 ORBIT 帶走，Boss 測試 Bot 跟隨時不再卡在 link 前，Climb + Climb + DropDown 每一段各自把關、RC175a 自動發現不再標在不能翻的東西上、所有種類的測試 Bot 都生得出來、隊友會走 Climb + Climb + DropDown、RC175 自動發現（實驗）、驗收矩陣彙整、Boss 測試 Bot 生不出來時記下卡在哪裡、RC174c 開局預熱會轉向找到障礙物，第一次自救那一個 tick 分段計時，測試 Bot 不再在同一幀讀設定檔又生出來、RC174b 薄鐵板這類很薄的障礙物量得出真正的高度，同一個自救方法在同一條 link 失敗兩次就不再用、RC174a 自救改從失敗那條 link 的入口量障礙物，沒有障礙物就不自救，F12 測試工具可以讓強制失敗直接自救、RC174 通過失敗時隊友先量前面的障礙物、照學過的樣板自己想辦法過去，NavMesh 改變時舊的 link 自動重新驗證、RC173z1 存檔卡頓移到背景執行緒、第一次翻越結束的卡頓在開局前先編譯好、RC173z 兩隻隊友在同一個入口互相讓來讓去、誰都不過的情況不會再發生，第一次翻越的卡頓移到開局、RC173y 排隊的隊友不再先退一步才往前，排最後的隊友跟著大家走同一條路，第一次翻越與開局的卡頓拆成更細的段落記錄、RC173x 衝刺煞車時走過轉角不再被當成卡住，開局四隻疊在一起時能各自讓開，開局與第一次翻越的卡頓會記錄是哪一段、RC173w 開局不再卡 1.4 秒，隊友自己的 AI 在動時不再被當成過不去而傳送，讓路後不再被 PIT 拉回玩家身上繞圈、RC173v 看門狗不再把剛打完仗、還在自己 AI 裡的隊友傳送走，遠處一般 Bot 靠近 link 時照樣每 0.1 秒掃路線、RC173u 把剩下的項目做完——一般 Bot 的分級更新與每幀預算、公開 API v3（`IsPostureHeld`、暫停中仍寫移動的模組會被停用）、QuestingBots／LootingBots 呼叫的離線驗證（含 RC173t Walk 路線不再往回折，WalkThrough 交棒給 Jump／Vault 時不再先放手、RC173s Jump 只往前跑、不再回頭助跑，跳不了就立刻改走旁邊的 Vault，DropDown／Jump 從原地開始，同一個通道只排一條隊、RC173r 已經過了起點的隊友不再讓給後面的人、出口有隊友在等時在入口等、別的模組不能在煞車時把隊友切回衝刺、RC173q 擋住隊伍第一個的隊友先走、隊伍有在動時看門狗不傳送、RC173p 通道交給 Jump 時用衝刺跑完、交給 Vault／Climb 時先減速、RC173o 退回隊伍的隊友交出通過權、前面在等時後面不算卡住、跳下去的隊友不再被傳送回上面、RC173n 排隊的隊友讓出 Jump 的助跑空間、通道出口是助跑區時在入口等、跳不過去改用 Vault／Climb、RC173m 已經走進通道的隊友不再被帶回起點、重試排到隊伍就算結束、等別人通過的時間不算排隊超時、RC173l Dropdown 落地後不再衝下一層、落在更低處就地完成、玩家撤離後隊友停下、移動模組登記 API、RC173k 已經站在下一步起點時不再回頭補走、Climb 動畫不再算成轉圈、公開 TraversalApi v1、RC173j Climb 後立刻接 Dropdown、不再回頭轉一圈（含崎嶇 WalkThrough）、DropDown 不再繞圈逾時、RC173i 爬上箱子立刻跳下、排隊不再同時衝、不擋住正要過的隊友、少繞遠路、記錄隊友跑步的實際狀態、RC173h F4 傳送不再被拉回、隊友走同一條路、跳躍提前助跑不回頭、隊友不再被 Bot 剔除拖慢、RC173g 箱子鏈不再跳過還沒爬的那一步、斜坡跑上來直接跳過去或翻過去、RC173f 翻越與跳躍不再回頭轉一圈、隊友第一次就跟著跳下橋邊、RC173e1 修正 RC173e 無法啟動、RC173e 一般 Bot 整張地圖都能用 link、隊友跳下橋邊不再被傳送回去、RC173d 隊友會走雙木板、跟隨時不再被巡邏狀態急停、RC173c 一般 Bot 翻越時不再被 ORBIT 轉頭、記錄一般 Bot 為何不合格、RC173b ORBIT 帶的一般 Bot 也看得到捷徑、一般 Bot 也會蹲姿通過、RC173 一般 Bot 也會用捷徑、SAIN／ORBIT 轉接器、RC172c6 離入口近的先走、RC172c5 同一個位置的 link 共用一條隊伍、不在別人的起跑線上等候、RC172c4 走向起跑點不再衝過頭、等候時面向 link、RC172c3 第二個箱子不再回頭、車頂不再急停、Vault 隊友緊跟著翻、RC172c2 爬箱子與車頂不再原地轉圈、沒有 key 的示範也會保留、RC172c Core v2 自己的學習存檔、RC172b3 沒有冷卻、出問題放回最近的 NavMesh 繼續跟、走箱型車與爬箱子不再回頭或急停、RC172b2 leak 不再關掉整局 link、過完不再被拉回、戰鬥中也照樣跟過去、RC172b PIT 隊友切換到 Core v2（實驗開關，混合模式）、RC172a3 白做的示範不跟、箱型車反向不再繞車頂、RC172a2 箱子鏈原地起爬、跟隨目標不再落到地面或車頂、RC172a Core v2 沿玩家足跡跟隨（F12 測試 Bot「跟隨玩家」）、RC171i 舊版隊友的蹲姿由姿勢守衛保住、Climb 承諾接上本局示範、RC171h Core v2 測試 Bot 的蹲姿步態、RC171g 只有站著真的過不去才算蹲姿通道、RC171f 蹲姿檢查沿實際路線、RC171e 樓梯 DropDown 本局擱置、RC171d 學習資料把關與自動清理、RC171c 隊友讓路與斜坡助跑、RC171b PIT 契約與樓梯讓路、RC171 Jump 執行器、RC170j 開門直接補手部動作、RC170i 開門前關衝刺、RC170h 逐條測試放置後不再滑走、RC170g link 編號每局固定、RC170f 逐條測試隱藏同一道牆的鄰居與碎石堆落地、RC170e 學習資料自動清理與門保持開著、RC170d 逐條測試重算路、RC170c 主動轉身、RC170b ABC 豁免、RC170 Vault／Climb）））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））））

適用 SPT AKI 4.1.6、PIT Fireteam 1.1.2 與 1.1.3（RC180 起 PIT 不是必要的，RC181 起證明不夠的 link 以試用 link 發佈，RC182 起示範的當下就發佈，RC183 起「爬上去再跳下」也當下合成一條，RC184 起 PIT 改由 Core v2 用 plugin id 與成員名稱找、不看版本，RC185 起你的示範由 Core v2 自己記錄，RC186 起走過已知的 WalkThrough 也算示範，RC187 起踩下一小步到已知的 DropDown 也算，RC188 起示範只看成功與需要、不看大小，RC189 起短的示範是已發佈的 WalkThrough 就記成它的跨越（RC190 起兩端都要在 link 兩端 0.85 m 內），RC191 起舊核心不再執行、移動中追趕的 Follow 掛勾由 Core v2 用型別全名與成員找；以及之後 BT 需要的成員沒變的版本；見 `docs/PIT-Compatibility_zh-TW.md`）、ORBIT 3.1.1 以後（RC173i 確認 3.2.0、RC173j～RC176 確認 3.2.1 的成員都還在）。包含 RC159～RC186 的全部內容（RC168 Agent 與 Walk 執行器、RC167 測試工具、RC166 以前的碰撞讓位與私有 NavMesh Link 說明保留在本檔後半）。


## RC264：讓路不再從窄樓梯掉下去

**起因（2026-12-13，大地圖，`V2-RC263-SPT416`）**
- 宿舍外樓梯整座都是 NavMesh 了：#341 那扇門判成 `doorBeside`，#341 做成 NavMesh（`built`）。RC263 通過。
- 但這局 191 次碰撞讓路有 163 次在這個樓梯間，隊友在樓梯上一次只讓 1 m，玩家一直往前走就一直跳。
- 355 s：Ghost 在中段樓梯讓玩家時從樓梯邊掉到下面的走廊（約 4 m）。讓路是逐格送移動輸入，直接朝下一個轉角走，轉角在平面上 0.3 m 內就算到，沒看高度；窄樓梯的 NavMesh 只有 0.2 m 寬，身體偏出去就掉了。log 上這次讓路還記成 `arrived`（其實人在目標底下 2.05 m）。
- 你看到的「瞬移」：遊戲自己的移動器（`BotMover.SetPlayerToNavMesh`）把離開 NavMesh 的身體拉回上一個 NavMesh 點，2 - 3 m（355.15 s Chris、355.83 s Ghost、392.10 s Chris）。之後 Bot Traversal 的 teleport guard 又把 Chris 往上搬 2.1 m（`otherFloor`：同一座樓梯上比玩家低 2.3 m）。所以一次是兩段瞬移。

**這版做了什麼**
- 讓路沿著路線的線走：瞄準身體在線上的位置再往前 0.6 m（偏了會被拉回線上，轉彎不會抄近路）；只跟同高度的路段（上下重疊的兩段樓梯不會認錯）。
- 偏離路線超過 0.55 m 就停（`offPath`）；離開 NavMesh 0.3 s 就停（`offNavMesh`）；騰空 0.2 s 就停（`airborne`）；身體在線旁邊超過 0.15 m 而前面 0.35 m 是 NavMesh 邊緣時，先回到線上。
- 到點要連高度一起到（差 0.8 m 內）；人在目標底下會記成 `otherFloor`，不再是 `arrived`。
- 站在樓梯段上（周圍 NavMesh 每公尺升降 0.3 - 1.2 m）讓玩家時，只用「往前走」的點：一次走到玩家走不到的地方，不再一格一格跳。
- 別人造成的短距離移動（不到 5 m、不是 PIT 集合）之後，只要身體還在 NavMesh 上就不再補傳送（log `v2.teleport.respotSkipped`）；身體不在 NavMesh 上才照舊搬到玩家旁邊的點。
- `v2.teleport` 多一個 `writer`：`moverSnap` 表示是遊戲移動器拉回 NavMesh。summary `rc264`、分析器新增 RC264 一節。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC264-SPT416`）。
2. Fika 附加元件與 server 元件沒有改。

**實機要做的事（RC265）**
1. 帶 4 個隊友在宿舍外樓梯上下來回走幾趟，故意往隊友身上走。
2. 分析器 RC264 一節：「'arrived' over 1 m below the spot」應該是 0；`offPath` / `offNavMesh` / `airborne` 有數字代表規則擋下了可能掉下去的讓路。
3. 「Teleports by writer」裡 `moverSnap` 的次數、`respotSkipped` 的筆數；看看是否還有肉眼可見的瞬移。
4. 「along a stair flight」大於 0，樓梯間讓路的次數應該比 163 少。

## RC263：旁邊有門的樓梯也做成 NavMesh

**起因（2026-12-13，大地圖，`V2-RC262-SPT416`）**
- 測試 Bot 開門：等了 2 次，開門時被當成卡住 0 次。RC262 這部分通過（你實機也確認開門不再被重新定位）。
- 宿舍外樓梯下段 #340 這次做成 NavMesh 了（半徑 0.28 m）。
- 上段 #341（樓梯頂端那一段）沒有試，原因是 `doorOnLane`：RC260 的規則是「門關上時門板中心離路線 1.2 m 以內就不做」。頂端平台旁邊有一扇門，所以這段一直留著 WalkThrough 連結，和你看到的一樣。
- 同樣原因沒試的還有 #162、#164、#171、#249、#250。

**這版做了什麼**
- 遊戲的門連結（`NavMeshDoorLink`）裡，`Close1` 是門軸、`Close2_Normal` 是門關上時門板的另一端（遊戲自己的 gizmo 就是這樣畫的）。
- 現在只有路線真的穿過門口才不做 NavMesh：路線（平面上）跨過這條門板線，門板線兩端各再加長 0.25 m，而且跨過那一點的高度和門差不到 1.5 m。
- 路線和門板平行、在門旁邊、還沒走到門、或在另一層樓，都不算穿過，照樣做成 NavMesh。
- 讀不到門板（長度不到 5 cm）的門照舊用 RC260 的規則（中心 1.2 m 以內就不做）。
- log：離路線 1.2 m 以內的每一扇門記一筆 `v2.navPatch`，result `doorBeside`（在旁邊）或 `doorCrossed`（穿過），附門的 id、中心、門軸、門板端點；summary `rc263`（doorsBeside、doorsCrossed）。分析器新增 RC263 一節。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC263-SPT416`）。
2. Fika 附加元件與 server 元件沒有改。

**實機要做的事（RC264）**
1. Customs 宿舍外樓梯：分析器 RC263 一節裡 #341 那扇門應該是 `doorBeside`；RC262 一節裡 #341 應該是 `built` 或 `bridged`，不再是 `doorOnLane`。
2. 帶隊友上下整座樓梯（包含頂端那段）：隊友應該直接走上去，不再接手跨越。
3. 如果 #341 那扇門被判成 `doorCrossed`：把分析器 RC263 一節貼給我，我用門軸和門板端點的座標再看。

## RC262：樓梯的縫接上 NavMesh、窄樓梯也做成 NavMesh、測試 Bot 開門不再被當成卡住

**起因（2026-12-13，大地圖，`V2-RC261-SPT416`，F12 01b 開著）**
- 01b 這局正常讀完：開機 8 個生成呼叫掛上，開局第一波被跳過，測試 Bot 照常生成。RC261 通過。
- 宿舍外樓梯沒有做成 NavMesh：
  - #340（下段）被拒絕，原因是「太窄」：兩側空間 0.40 + 0.37 m，扣掉兩邊各 0.3 m 半徑只剩 0.17 m，低於 0.2 m。
  - #341（上段）根本沒試：這段的斷點是每段樓梯最下面一階的縫，只有幾十公分，沿路線每 0.15 m 取樣時每個點都離 NavMesh 不到 0.2 m，RC260 判定「沒有洞」。
- BT 關掉時一般 Bot 不走這座樓梯（你實機確認），和 NavMesh 斷開的判斷一致。
- F12 測試 Bot（Tagilla）兩次在開門時停下 3 秒，被當成卡住而重新定位（`test.stuck`，身體狀態 `DoorInteractState`）。

**這版做了什麼**
- **找縫：** 相鄰兩個取樣點都在 NavMesh 上時，檢查兩者之間走不走得通：NavMesh 上直線可達，或一般路徑完整且不超過 1 m（不算 BT 的連結區域）。走不通就是一道縫。
- **接縫（bridge）：** 每道縫加一條雙向的一般區域（Walkable）短連結，兩端各在縫前後最多 2 個取樣點（0.3 m）、同一側的 NavMesh 點上，寬度取縫那裡兩側的空間（太窄就是點連結）。所有 Bot 都看得到，和 RC260 的補片一樣在 raid 結束或 F12 關掉連結時移除。
- 只有縫、沒有洞的路線：只接縫，再做同樣的自我檢查（一般路徑兩個方向都通、不超過路線 × 1.5 + 1.5 m），沒通過就拿掉、照舊發佈連結。有洞的路線：照 RC260 建補片，補片範圍外的縫另外接上。
- **窄樓梯：** 不再因為太窄就拒絕。補片半徑改成「讓中間至少留 0.2 m」的大小，最小 0.1 m；更窄才拒絕。走過的 Bot 已經證明身體過得去。
- **沒試的原因：** 走路類連結沒有試著做成 NavMesh 時，記一筆 `v2.navPatch`（result `notTried`，附原因）。
- **測試 Bot 開門：** 身體在開門狀態（遊戲自己的 `DoorInteractState`，用型別判斷）時，卡住計時暫停，從開門開始最多 10 秒；更久（門卡住、身體頂著門）照舊算卡住。
- log：`v2.navPatch` 新增 result `bridged`、`notTried`，`built`/`failed` 多了 `cracks`、`bridges`、`radius`；summary `rc262`（bridged、bridges、narrowed、notTried、testDoorWaits）；`test.result` 多了 `doorWaits`。分析器新增 RC262 一節。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC262-SPT416`）。
2. Fika 附加元件與 server 元件沒有改。

**實機要做的事（RC263）**
1. Customs 宿舍外樓梯：分析器 RC262 一節裡 #340、#341 應該是 `bridged` 或 `built`（radius 小於 0.3），不是 `notTried` 或 narrow。
2. 帶隊友上下樓梯幾次：隊友應該直接走上去，不再一個一個接手跨越。
3. 開著 BT、把 F12「07」設成 Off（一般 Bot 看不到 BT 的私有連結），看一般 Bot 會不會走這座樓梯：接縫是一般區域，應該會走。
4. 測試 Bot 開門：分析器 RC262 一節「stuck while in a door interaction」應該是 0。

## RC261：開啟「抑制所有Bot生成」時進圖不再卡在 80%

**起因（2026-12-12，大地圖，`V2-RC260-SPT416`，F12 01b 開著）**
- 兩次進圖都讀到 80% 跳出錯誤、回到主選單。BepInEx 的 log 看不到原因，Unity 的 `Player.log` 有：開局第一波 `BotSpawner.ActivateBotsByWave` → `BotCreationData.Create` → `BotProfileClient.CreateProfile` 丟出 `NullReferenceException`，經 Fika 的 `HostGameController.StartBotsSystem` 往上，讀取中斷。
- 01b 原本只在 server 端做：把遊戲要 Bot 的請求清空，server 回空清單（server log 有 `Spawn suppression on` 與之後的 `/client/game/bot/generate`）。遊戲本體不處理「要了 Bot 拿到空的」。
- 同一份 log 裡的 HarmonyX `LoadScenesFromPresetOperation::Execute (__runOriginal)` 是關遊戲時其他 mod 解除掛勾出的錯，Fika 的 `non-main thread` 在主選單就出現，兩者都和這次無關。

**這版做了什麼**
- `TestTools.SpawnEntryPolicy`（規則）＋ `TestTools.SpawnEntryGuard`（掛勾）：01b 開著時，遊戲自己的生成呼叫直接結束（回傳已完成的 Task），不去要 Bot。
- 用形狀找，不寫死版本或方法名稱：遊戲 Bot spawner 上宣告的實例方法、回傳 void 或 Task，本體或 async 狀態機直接呼叫、或經同一組件的一層呼叫到「profile 工廠」（建立資料型別上的 static 方法，回傳該型別的 Task、參數有 bot creator）。目前找到 8 個：兩種 `ActivateBotsByWave`（一般波次、Boss）、`ActivateBotsWithoutWave`、`SpawnBotByTypeForce`、`SpawnBotBTR`（BTR 駕駛，遊戲本來就不等它）與三個除錯用生成。
- 自帶 profile 的生成不經過工廠，不受影響：F12 測試 Bot（`CreateWithoutProfile` ＋ `ActivateBot`）、PIT 隊友。
- server 元件不變，繼續清空其他 mod 直接向 server 要的 Bot；沒裝 server 元件時遊戲自己的生成也會擋。
- log：開機一行 `Suppress All Bot Spawns: N of the game's spawn call(s) are skipped while it is on (...)`；每種呼叫第一次跳過時一行 `skipped the game's ...`；session 標頭 `spawnEntries`、summary `rc261.spawnEntries`（hooked、calls、installMs、skipped、skippedBy）。
- F12 01b 的說明改寫；規則沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC261-SPT416`）。
2. Fika 附加元件與 server 元件沒有改。

**實機要做的事（RC262）**
1. 開 F12 01b，進一局（Customs 即可）：應該正常讀完、沒有一般 Bot；BepInEx log 有 `8 of the game's spawn call(s)` 與 `skipped the game's ActivateBotsByWave`。
2. 同一局按 F12 05 生成測試 Bot、帶 PIT 隊友，確認照常生成。
3. 關掉 01b 再進一局，Bot 照常生成。
4. RC260 的宿舍外樓梯實機照原計畫做（分析器 RC260 一節）。

## RC260：已證明的走過去連結變成 NavMesh、撤回門的記錄

**起因（RC259 實機，2026-12-12，大地圖，`V2-RC259-SPT416`）**
- 宿舍外樓梯：平台是 NavMesh 孤島，樓梯本身沒有 NavMesh，只靠 WalkThrough #340、#341 接起來。
- 隊友在連結以外的時間站在樓梯上（被推上去、讓路時），0.4 m 內沒有 NavMesh，遊戲自己的移動會把身體拉回最後站過的 NavMesh 點：同一幀 1.3–1.7 m，就是看到的「瞬移」（BT 自己的傳送是 0 次）。
- 每個要跨連結的隊友都被逐一接手、排隊，在樓梯上互推；讓路找不到位置 64 次全在樓梯。
- 門：造成門板問題的模組已移除，RC258／RC259 為門加的記錄全部撤回。

**這版做了什麼**
- 開局發佈連結前，已證明（不是試用）、站著走、不是分段連結、路線上沒有門的走過去連結，會先試著做成 NavMesh：找出路線上烘焙 NavMesh 沒蓋到的一段，沿路線坡度放薄的方塊建一小片 NavMesh（Walkable，所有 Bot 都看得到），兩端各用一條雙向短連結接回原本的 NavMesh。寬度用射線量兩側的地面與牆。
- 自我檢查：洞的中點要在 NavMesh 上、一般路徑兩個方向都走得通、長度不超過路線 × 1.5 + 1.5 m。不通過就拿掉，照舊發佈連結。
- 做成 NavMesh 的連結不再發佈：隊友、一般 Bot 都當一般地面走，沒有接手、沒有排隊；反方向的連結被同一片蓋到時也不發佈。跟隨時欠的那一步落在上面就直接跳過（`v2.trail.navPatched`）；你在上面走也不再學成新的連結。
- raid 結束、F12 關掉連結時一起移除。F12 進階設定「08b 走過去連結併入 NavMesh」（預設開，下一局生效）。
- log：`v2.navPatch`（built／covered／failed／refused／removed）、`link.publish` 的 `navPatches`、summary 的 `rc260`。分析器新增 RC260 一節（含跟隨快照不在 NavMesh 上的次數；RC259 那局是 2968 筆中 52 筆）。
- 撤回：`v2.door.state`／`v2.door.stuck`／`v2.door.leaf`／`v2.door.leafDesync` 與門板角度掛勾、summary 的門欄位。
- 規則沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC260-SPT416`）。
2. Fika 附加元件與 server 元件沒有改（`BotTraversal.FikaSync.dll` 用 RC257 的即可）。

**實機要做的事（RC261）**
1. 進 Customs，帶隊友上下宿舍外樓梯幾次，在樓梯中間停一下讓隊友擠過來。
2. 分析器 RC260 一節：#340、#341 應該是 built（failed 會寫原因），反方向的 #800005 應該是 covered；跟隨快照不在 NavMesh 上的次數應該明顯少於 52。
3. 看隊友在樓梯上是否還會被拉回、是否還排隊一個一個跨；有異狀記下大約的 raid 時間。

## RC259：跨過連結後隊友不再擋在出口、排隊的隊友讓你先過、記錄門板角度

**起因（RC258 實機，2026-12-12，大地圖，`V2-RC258-SPT416`）**
- 你走上宿舍外樓梯（WalkThrough #340、#341）。四名隊友每人間隔約 1 秒跨過兩條連結：走過去連結允許跟在前一人 1.5 m 後面，從不等出口淨空。
- 跨完發現你在 5 m 內就停在落地處，離你 0.9–1.3 m，正好是下一個人的落腳處。Chris 停在你 0.9 m 處，跨越途中與你接觸 2.9 秒卻不能讓路；兩名跨越中的隊友互相接觸 11 秒。
- 連結讓路只發生 2 次（都被跨越或跳躍打斷）；被拒絕的原因多是整條路超過 5 m（447 次）或是試用連結（400 次），而這些連結隊友整局都在走。
- 門：你從外面走進一扇往內開的門，門看起來開著，走到時門板卻擋在關的位置，互動顯示「關門」。RC258 的狀態記錄在那裡沒有任何改變——門板動了，狀態沒變。

**這版做了什麼**
- 出口：隊友要跟著你跨一條連結時，另一端 1.2 m 內有人站著不動就先等（最多 6 秒，之後照走；只是等待，不算失敗），站在那裡的是隊友就請它讓開。記 `v2.agent.exitOccupied`。
- 跨完：跨過後 4 秒內停在你 1.4 m 內的隊友會往旁邊讓開（讓路原因 `exitClear`），不再站在落地處。記 `v2.trail.stepClear`。
- 讓你先過：排隊或正走向起步點的隊友被你碰到 0.8 秒，退回排隊的位置；你離開起步點 1.5 m 以上、或 6 秒後再走（`playerInWay`，記 `v2.agent.playerInWay`）。
- 連結讓路：試用連結這局已被走過 2 次以上、沒失敗，也可以拿來讓路；整條路上限 5 → 8 m；讓路途中被隊友自己的跨越接手，算「交給跨越」而不是被打斷。
- 門板角度（只記錄，不改門）：掛在遊戲門物件的角度 setter（以屬性名稱找，不寫死版本）。你 10 m 內的門一次轉超過 20°、或狀態是 Open 但門板被轉到關閉位置，記 `v2.door.leaf`（含呼叫鏈）；每 0.25 秒檢查你 5 m 內的門，門板實際方向和角度不符超過 15° 記 `v2.door.leafDesync`。summary 的 `rc259`。
- 分析器新增 RC259 一節。規則沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC259-SPT416`）。
2. Fika 附加元件與 server 元件沒有改（`BotTraversal.FikaSync.dll` 用 RC257 的即可）。

**實機要做的事（RC260）**
1. 在 Customs 宿舍外樓梯走過 WT 後，停在出口附近：RC259 一節應該有 exitOccupied（下一個隊友在等）、stepClear（跨完的隊友讓開），RC258 一節隊友之間、隊友和你的接觸應該變少。
2. 排隊的隊友擋在樓梯口時，直接走向它：應該看到 playerInWay，它退回去讓你先過。
3. 遇到門板擋路時記下大約的 raid 時間，RC259 一節會列出 `v2.door.leaf`／`v2.door.leafDesync` 與呼叫鏈。

## RC258：樓梯平台上的隊友可以經過已發佈的連結讓路、記錄門被誰打開或關上

**起因（RC257 實機，2026-12-12，大地圖，`V2-RC257-SPT416`）**
- 宿舍外樓梯每一段在 NavMesh 上沒有連起來，只靠已發佈的 WalkThrough #340、#341 接在一起，中間平台是一小塊孤島。
- 讓路找不到位置 72 次（其他地方整局只有 1 次）。每次約 40 個點不在 NavMesh 上、約 20 個點在別的隊友正在走的連結範圍內、約 12 個點在上一段或下一段樓梯上但普通 NavMesh 走不到；被你碰到的隊友只能站著被撞。
- 你看到門「看起來開著，走過去瞬間變關上」。log 只有 BT 自己讓門保持開著的次數（104 次），看不出是誰關的；三次隊友在門前站 4–5 秒，門一直是 Interacting。

**這版做了什麼**
- 讓路：一般的位置都找不到、普通 NavMesh 走不到時，可以經過一條已發佈的走過去連結（不是試用、不是分段連結、不蹲、這局沒失敗、沒有別的隊友正在跨越或經過它讓路、連結 ≤ 3 m、整條路 ≤ 5 m）往上一段或下一段樓梯讓開。規則在 `YieldPolicy.LinkYieldRefusal`。
- `yield.start` 多了 `link`（經過哪條連結），`yield.end` 多了 `link`、`dyAtEnd`；summary 的 `rc258.linkYields`。
- 門的記錄（只記錄，不改門）：你或隊友 10 m 內有導航連結的門狀態一改變就記 `v2.door.state`：從什麼變成什麼、誰在用這扇門、設定狀態的呼叫鏈（組件與方法名稱，由執行環境提供，不寫死任何模組）、這次開關由誰開始。門停在 Interacting 超過 2 秒記 `v2.door.stuck`。summary 的 `rc258.doors`。
- 分析器新增 RC258 一節。規則沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC258-SPT416`）。
2. Fika 附加元件與 server 元件沒有改（`BotTraversal.FikaSync.dll` 用 RC257 的即可）。

**實機要做的事（RC259）**
1. 在 Customs 宿舍外樓梯帶隊友上下，在中間平台停一下讓隊友擠過來：分析器 RC258 一節應該有「over a link」的讓路，宿舍附近的 noSpot 明顯變少。
2. 遇到門「看起來開著，走過去卻關上」時，記下大約的 raid 時間，RC258 一節會列出你附近被關上的門與呼叫鏈。

## RC257：隊友一般跟隨時也走分段連結（例如橋上的走過去再跳下）

**起因（RC256 實機，2026-12-10，大地圖，`V2-RC256-SPT416`）**
- 橋上的 WT + DropDown（#251 + #252）只以分段連結 #700023 發佈（#252 自己不是一條 link）。
- 隊友一般跟隨時的捷徑（RC246）只接受單一 link，分段連結一律拒絕（`link:notRegistry` 6 次）。
- 408 秒時你被傳送到橋下：用追趕的 Knight、Leon 走 #251 + #252 下橋（兩段都成功）；Chris、Ghost 離跳下處只有 1 m，卻沿坡道繞了約 35 m、12 秒（走連結約 25 m）。

**這版做了什麼**
- 已發佈、不是試用、而且這局沒有任何一段失敗過的分段連結，也可以當一般跟隨的捷徑。分段連結的證明數是它最弱那一段的，所以和單一 link 一樣嚴格。
- 捷徑走分段連結時，每一段的結果都算進這次捷徑（任一段失敗，整條這局不再當捷徑）。學習紀錄的算法不變（追趕本來就會走分段連結）。
- summary 的 `rc246` 多了 `chainsAllowed`；分析器新增 RC257 一節。規則放在 `LinkShortcutPolicy`；沒有任何模組、地圖、Bot 或版本名稱。
- Fika 附加元件重新建置，載入時顯示 `Bot Traversal Fika Sync 2.1.0 loaded`（RC256 只改了原始碼的版本號，沒有重建）。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC257-SPT416`）。
2. 有用 Fika：`BotTraversal-1.0.1-SOURCE/FikaSync/bin/Release/netstandard2.1/BotTraversal.FikaSync.dll` 一起換掉。server 元件沒有改。

**實機要做的事（RC258）**
1. 在橋上讓隊友跟著，你從橋上走過去再跳下（或用其他方法到橋下）：分析器 RC257 一節應該有「over a leg chain」的捷徑，隊友直接跳下，不繞坡道；失敗應該是 0。
2. 同一張地圖再玩一局，順便看 RC256 一節的 (D)（落腳點）是否開始用上。

## RC256：打完架不再被舊掩護點帶走、走去起步點的路上重新比較、連續動作找完整接法、用 Bot 實際落腳的地方發佈

**起因（RC254 實機，2026-12-10，大地圖，`V2-RC254-SPT416`）**
- 戰鬥時隊友在橋上。戰鬥結束後 BT 還握著要它們去的起步點，但它們的腳還在走向戰鬥中自己挑的掩護點，Leon 跑了 107 m、Knight 101 m 才停；RC252 的「路線遺失」要等身體停下來才會發現。
- Knight 另一次在 81.6 m 外決定照你的路線走一步，走到一半時直接走向你只要 11.8 m，它還是繞了 75 m。
- 從橋上跳下的 #251（DropDown）走過 175 次，但它的終點停在 3.76 m 高的邊緣上、不在 NavMesh，從來沒有發佈；Bot 每次都落到地上同一個地方（約 0.8 m）。接下去的分段連結挑了證明最多的 #231（25 次），走進死路就放棄，沒試終點在地上的 #252。另一條四段的連結繞回起點，最後才被驗證擋下。
- 所以戰鬥中要接近敵人時，從橋上跳下只要 21 m，路線卻從後面的坡道繞 60 m。

**這版做了什麼**
1. **路線被換掉就重下（A）**：BT 握著路線、隊友的移動有路線，但終點離 BT 的目標超過 3 m 持續 1 秒（沒在戰鬥、隊友的邏輯只是跟隨、BT 沒在控制身體、沒在等它的邏輯、身體離目標 > 2 m）→ 重下路線，和「路線遺失」共用 20 秒 2 次的額度，之後交還。記在 `v2.pit.routeLost`（`cause = replaced`）。
2. **路上重新比較（B）**：去起步點的路上（Tracking／Queue／Approach、還沒開始跨、離起步點 > 4 m、沒在戰鬥），每 2 秒用決定時同一套跳過規則（含隊友規則、經過那一步的 NavMesh 長度）再算一次；直接走比較短就跳過、不算失敗。記 `v2.trail.stepRecheck`。
3. **分段連結找完整接法（C）**：下一段先挑終點在 NavMesh 上的、再挑證明多的；走不通會退回去試別的（最多 4 段）；最後終點回到第一段起點 0.5 m 內的不要（`roundTrip`）。`link.legChains` 多了 `rc256`（退回次數、繞回起點、退回後才找到的條數）。
4. **用實際落腳點（D）**：每次跨過後記下 Bot 開始和結束的位置（每張地圖 `Data/CoreV2/<地圖>.landings.json`，每筆最多 8 個點）。驗證時，終點（或起點）不在 NavMesh 的紀錄，若至少 2 次、而且一半以上落在同一處（1 m、0.5 m 內）且那裡在 NavMesh 上，就用那裡重新驗證；能發佈才換，不能就恢復原樣。記 `v2.landing`。發佈完記 `v2.unpublishedCrossed`：示範過、也被走過但還沒發佈的紀錄和原因。
- 分析器新增 RC256 一節。規則放在 `RouteReplacedPolicy`、`StepRecheckPolicy`、`LegChainPolicy`、`LandingBook`；沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本 2.1.0，標記 `V2-RC256-SPT416`）。
2. Fika 附加元件版本號改成 2.1.0（程式沒有改；要和本體同一版請一起重建、換掉）。server 元件沒有改。

**實機要做的事（RC257）**
1. 第一局：照平常玩，多走幾次需要跳下的地方（讓 Bot 跨過、記下落腳點）。`.landings.json` 第一局才開始有資料，所以第一局的發佈不會變。
2. 第二局同一張地圖：看分析器 RC256 一節的 (D)，應該會有用落腳點發佈的紀錄（例如橋上跳下那條）；`v2.unpublishedCrossed` 的數量應該比第一局少。
3. 有交戰最好：看 (A) 重下次數、(B) 路上跳過次數，以及戰鬥中是否改走跳下。

## RC254：跳上去失敗掉到下層不再被當成跨過，隊友補血交還的那一步不再算失敗

**起因（RC252 實機 RC253，2026-12-10，大地圖，`V2-RC252-SPT416`）**
- 一般 Bot 跳一個 Jump 連結上箱頂，兩次都跳不夠高（0.71–0.74 m，成功那次 1.16 m），往前滑過落點，掉到旁邊 1.75 m 下的地上。
- BT 有判成「跳不夠遠」，但救援步驟走回終點時只比水平距離：人站在箱頂正下方，就被當成「到終點了」。
- 結果這次失敗被記成跨過（學習紀錄寫 3/3，實際 1/3），而且這條連結的下一段（在箱頂上走過去）直接從地上開始，0.03 秒就失敗。
- 另外兩局各有一個隊友：在排隊或去起步點的路上開始補血，1 秒後這一步交還給它自己的邏輯，還沒開始跨就被記了 1 次失敗。

**這版做了什麼**
1. **終點要連高度一起判斷**：救援步驟走向終點時，人在終點下面超過 1 m 就不算到達（Drop 除外，它本來就是往下落）。這時直接從站的地方繞路，這次跨越記成失敗。記一筆 `v2.agent.belowExit`。
2. **不從下層接下一段**：一條分好幾段的連結，人已經在上一段終點下面超過 1 m 時，不接著走下一段，從站的地方回到一般移動。記一筆 `v2.agent.legFromBelow`。
3. **還沒開始跨就交還，第一次不算失敗**：一步還沒開始跨就交還給隊友自己的邏輯（例如補血），這一步的第一次交還先擱著（還欠著，之後再走）；同一步再交還就照舊算失敗，所以一直不放手的邏輯最後仍會放棄這一步。戰鬥中的規則不變。路線結果記 `ownAiSetAside`。
- 分析器新增 RC254 一節：終點下方繞路、不從下層接下一段、分段連結開始 0.5 秒內就失敗（舊 log 會看到 RC253 那兩次）、交還時擱著／算失敗的次數。
- 規則放在 `RecoveryEndPolicy`、`OwnAiGiveBackPolicy`；沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC254-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要做的事（RC255）**
1. 照平常玩；有交戰最好。打完直接往前走，不要等隊友（RC252 的戰後帶回還沒驗證到）。
2. 把 log 給我：分析器 RC254 一節會列出掉到終點下方後繞路的次數、分段連結很快失敗的次數（目標 0），以及交還時擱著的次數。

## RC252：隊友的路線被自己的邏輯停掉會重新出發，戰鬥後站著不動會被帶回你身邊

**起因（RC250 實機 RC251，2026-12-10，大地圖，四個隊友，`V2-RC250-SPT416`）**
- RC250 的修正有效：戰鬥中被拒絕的路線 32 次，0 次算成失敗。
- 但重試有 24 次是因為隊友自己的邏輯大約每秒換一次，2／4／8 秒的退避等於沒用。
- Ghost：BT 要它走 23 m 去 DropDown 起步點，它自己的「等補血」邏輯把移動停了一次，BT 的路線就沒了。之後沒人再下指令，它站了 13 秒，最後被看門狗傳送。
- 戰鬥剛結束時，Ghost、Knight、Leon 被它們自己的邏輯留在原地，你已經走到 16–23 m 外，三個都站了 20 秒才被看門狗傳送。
- 你問的問題：用 PIT 原本個性的隊友在戰鬥中，**移動**會走連結，但「挑掩護點、算路線遠近」是自己直接問 NavMesh，看不到連結。所以只有走連結才到得了的掩護點會被當成到不了。

**這版做了什麼**
1. **路線被停掉會重新出發**：BT 正在帶隊友走（去起步點或追你）時，如果移動沒有路線、身體沒在動、離目標還超過 2 m，持續 1.5 秒，就重新下同一條路線。20 秒內最多重下 2 次；第 3 次就把這一步交還給隊友自己的邏輯，這一步繼續欠著（不算失敗），約 6 秒後再問。BT 自己的代理在控制、在排隊或正在等隊友自己的邏輯時不會觸發。記一筆 `v2.pit.routeLost`（reissue／giveBack）。
2. **戰鬥後站著不動會被帶回你身邊**：戰鬥結束 8 秒後（已過戰鬥寬限），如果隊友沒被要求停住（補血、指令）、BT 沒在帶它、它自己的邏輯也不是在跟隨你，觀察期間站著不動至少 4 秒，而你走了至少 3 m、現在離它超過「移動中跟隨距離 + 5 m」，BT 就帶它追向你（可以走連結）。每次戰鬥結束最多一次，比看門狗 20 秒的傳送早很多。記一筆 `v2.pit.afterFightChase`（want／start／end）。
3. **隊友自己的思考也看得到連結**：隊友自己的移動可以走連結時（戰鬥或指令中、BT 沒在帶它），它整個思考過程（挑掩護點、算路線）問 NavMesh 都看得到連結，不管是哪種個性的邏輯在想。掛在遊戲自己的 Bot 大腦更新上，從 `BotOwner.Brain.Agent` 找到型別，沒有寫死任何模組或版本。summary 的 `rc252.brainScopes`／`brainQueries` 會顯示用到幾次。
4. **重試不再被邏輯閃動帶著跑**：隊友自己的邏輯換了，要距離上次嘗試至少 2 秒才馬上重問；戰鬥結束仍然馬上重問。
- 分析器新增 RC252 一節；每個隊友的路線結果把「暫時擱置」（`setAside`）和真的「放棄」（`abandoned`）分開列。舊 log 會列出 Tracking 中被看門狗傳送、戰鬥後被看門狗傳送的次數（RC251 那局：1 次、3 次）。
- 規則放在 `RouteLostPolicy`、`AfterFightChasePolicy`、`RouteRefusalPolicy`，掛勾在 `OwnBrainScope`；沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC252-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要做的事（RC253）**
1. 照平常玩；有交戰最好。打完後直接往前走，不要等隊友。
2. 留意隊友有沒有在戰鬥後 8 秒左右自己跟上來（不是被傳送過來）。
3. 把 log 給我：分析器 RC252 一節會列出路線被停掉後重新出發／交還的次數、戰鬥後被帶回的次數，以及看門狗傳送還剩幾次。

## RC250：隊友停在入口擋路時會被挪開，戰鬥中被拒絕的路線不再算失敗

**起因（RC248 實機 RC249，2026-12-10，大地圖，四個隊友，`V2-RC248-SPT416`）**
- 沒有退步：RC248 檢查 1 次、跳過 1 次（傳送後普通路線只剩 3.9 m，合理）；捷徑 4 次省 672 m、0 失敗；跟著你的路線過了 44 次。
- 你看到的問題：Chris 自己的邏輯先跑去找掩護、接著要補血，就停在 WalkThrough 入口旁 0.86 m 站了 18 秒。排在後面的 Leon 走不到入口，兩次「接近逾時」被拉回去，最後放棄這一步，改走自己的路；Chris 最後被看門狗傳送走。
- 戰鬥中 BT 要隊友走去入口的路線 10 次都馬上被打回「找不到路」，但普通 NavMesh 明明走得到。原因是隊友自己的戰鬥邏輯在戰鬥中會拒絕其他模組要求的路線；BT 每 2 秒重問一次。
- 另外 BT 問路時開著遊戲的「找不到路就把 Bot 傳送到最近的掩護點」選項。

**這版做了什麼**
1. **戰鬥中被拒絕的路線**：路線被打回、但普通 NavMesh 走得到時，當成隊友自己的邏輯拒絕，不是失敗（不管 BT 判斷是不是在戰鬥）。這一步繼續欠著；下一次改成 2、4、8 秒後再問（最多 8 秒），戰鬥一結束或隊友自己的邏輯一換就馬上再問。記一筆 `v2.pit.routeRefused`（開始／結束）。
2. **關掉傳送到掩護點**：BT 問路時不再開那個選項，找不到路只會回報失敗，不會把隊友瞬移走。
3. **入口被站著的人佔住**（只限隊友照你路線走的步驟）：有人站著不動、離起步點 1 m 內時，排隊和接近都只是等，不算逾時也不算卡住；等的時間加到時限上，最多等 12 秒。等的人停在離那個人 1.2 m 處看著連結。12 秒後還被佔住，就把這一步交回（不算失敗，這一步繼續欠著）。記一筆 `v2.agent.stagingOccupied`。
4. **把停在入口的隊友挪開**：站在別人要用的起步點上 3 秒以上、不在戰鬥中、沒有被 BT 控制的隊友，會被往旁邊挪約 1.8 m（找連結兩側 NavMesh 上走得過去、離起步點、連結本身和等的人走進來的路都夠遠的點）。最多走 2.5 秒；挪的時候它自己的邏輯和其他模組暫時不能拉它回去。每個隊友 20 秒內最多挪一次。之後 10 秒內它自己的邏輯有沒有又走回去也會記下來。記 `v2.pit.makeWay`（start／end／returned／noSpot）。
- follower summary 加 `rc250`（拒絕次數、等待、挪開次數）；agent summary 加 `stagingOccupied`。
- 分析器新增 RC250 一節；舊 log 會列出「路線被打回」和「接近／排隊逾時」的次數（RC249 那局：10 次、2 次）。
- 規則放在 `RouteRefusalPolicy`、`StagingOccupiedPolicy`、`MakeWayPolicy`，沒有任何模組、地圖、Bot 或版本名稱；只用路線結果、身體位置和速度判斷。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC250-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要做的事（RC251）**
1. 照平常玩；有交戰最好，戰鬥中或剛結束時經過一個你示範過的 WalkThrough／翻越點。
2. 留意有沒有隊友停在入口擋住別人；有的話看它是不是被往旁邊挪開、後面的人有沒有接著過去。
3. 把 log 給我：分析器 RC250 一節會列出被拒絕的路線、被佔住的起步點、挪開的隊友和它們有沒有走回去。

## RC248：戰鬥後隊友不再因為你走遠繞了一圈就放棄你示範的捷徑

**起因（RC246 實機 RC247，2026-12-10，大地圖兩局，四個隊友，`V2-RC246-SPT416`）**
- 整局正常：沒有卡住超過 8 秒、0 傳送、0 漏出；示範照常記錄，第一局照你路線跟 8/8。
- RC246 的捷徑用了 2 次（WalkThrough #198），省 94 m，連結 0 失敗。
- 但戰鬥中你跳下平台後，隊友被戰鬥和補血留住；35 秒後戰鬥結束，Knight 和 Leon 把這一步「跳過」，改走 52–60 m 的普通路線，從跳下點過去其實只要 25–36 m。
- 原因：判斷要不要跳過時，經過那一步的長度是沿著你之後走過的每一步算到你身邊。你在下面繞來繞去，這段被拉長到 62–69 m，普通路線看起來就不比較長。

**這版做了什麼**
- 經過那一步的長度改成：走到起點 + 那一步 + 取較短的「你之後走過的路」或「從那一步的終點沿 NavMesh 直接走到你身邊」。
- 終點不在 NavMesh 上時（例如落在箱子上），就從終點之後的幾個足跡點試，最多 4 個；都走不到時照舊用你走過的路。
- 只在原本會跳過時才多算這一次，所以平常不會多花時間。普通路線真的比較短時照舊跳過。
- 因此保留這一步時寫一筆 `v2.trail.stepWay`（普通路線、沿足跡、經過那一步各多長）；trail summary 加 `stepWay`。
- 分析器新增 RC248 一節；舊 log 會列出「被跳過、但當時走連結明顯比較短」的情況（RC247 那局 4 次）。
- 規則放在 `TrailPolicy.RestPastStep`，沒有任何模組、地圖、Bot 或版本名稱；捷徑、學習、示範的規則都沒有動。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC248-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要做的事（RC249）**
1. 照平常玩；有機會的話在交戰時（或交戰剛結束）做一次跳下或翻越，之後走開一段。
2. 把 log 給我：分析器 RC248 一節會列出保留下來的步，以及還有沒有「被跳過、但走連結比較短」的情況。

## RC246：隊友一般跟隨時也會走已驗證的連結抄近路

**起因（RC244 實機 RC245，2026-12-09，大地圖單機，四個隊友，`V2-RC244-SPT416`）**
- 整局正常：47 次跨越 0 失敗，0 傳送、0 漏出、BT 沒有錯誤；你的 12 次示範都記到，2 條當局發佈。
- 跳下平台後，有隊友照普通路線往反方向繞，16 秒內被拉開到 71 m；同一時間走連結只要原本的 30% 左右。
- 你要求：一般跟隨也要能用連結，但學習、示範這些既有功能不能被破壞。
- RC244 的記錄有兩個小錯：`fightSeconds` 都記成 0.0；「被留下」算的是跑自己邏輯的時間，不是站著不動的時間。

**這版做了什麼**
- 隊友沒有欠你的步（你剛跨過的地方都跨完了）、普通路線走得到你，但走連結的路線比普通路線短 15 m 以上、而且不到 70%，就改走連結。走法就是原本的「追人路線」：BT 給它一條經過連結的路，走到連結時由 BT 接手跨過去。
- 只在隊友自己在「跟隨」時才這樣做：戰鬥中、戰鬥剛結束、補血、PIT 指令、API 暫停、它自己在找掩護／搜索時都不碰；離你 8 m 以內也不用。
- 只用已驗證的連結：不用這局的即時示範、你剛示範出的暫時連結、腿鏈、走廊、還在試用的連結，也不用這局有人失敗過的連結。所以學習檔、候選連結的成功失敗數、試用連結的驗證、你的示範記錄都不受影響。
- 你跨過的地方照舊一律先照你的路線跟（判斷順序在捷徑之前，測試固定檢查）。
- 開始後用較寬的條件維持（省 8 m、85% 以內），最多 12 秒，結束後同一個隊友等 5 秒才會再找下一條，不會來回切換。
- F12 新增 `06b Follower Link Shortcuts`（預設開），有問題可以直接關掉。
- 記錄：`v2.pit.shortcut`（開始：普通路線、連結路線、省多少、用哪些連結；結束：原因、跨了幾條）、`v2.pit.shortcutLink`（每條連結的結果），PIT summary 加 `rc246`；分析器新增 RC246 一節，旁邊列出照你路線跟的結果。
- RC244 修正：`v2.pit.afterFight` 的 `fightSeconds` 是真的戰鬥長度；新增 `stillSeconds`（身體站著不動的秒數）。
- 規則放在 `LinkShortcutPolicy`，沒有任何模組、地圖、Bot 或版本名稱；沒有新增掛勾點。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC246-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要做的事（RC247）**
1. 照平常玩，也做一兩次示範（跳下、翻越），確認隊友照舊跟著你跨。
2. 讓隊友落後一些（例如戰鬥後走開、跳下後往另一邊走）。
3. 把 log 給我：分析器 RC246 一節會列出捷徑次數、省了多少、連結成功失敗，以及照你路線跟的結果。

## RC244：記錄戰鬥結束後隊友被它自己的邏輯留在原地多久

**起因（RC242 實機 RC243，2026-12-09，大地圖單機，四個隊友，`V2-RC242-SPT416`）**
- 整局正常：69 次跨越 0 失敗，沒有被傳送、漏出地圖或卡住超過 8 秒。
- 唯一沒達標的是「你在移動、隊友站著不動且超出跟隨距離」：最差 5.6%（目標 3% 以下）。
- 主要原因：戰鬥結束後你已經走開，有隊友還站 4–6 秒，被拉開到 25–52 m（RC241 那局是 3.5–9.5 秒）。當時讓它停住的是它自己的戰鬥／收尾邏輯，不是 BT。但 log 只記得到「誰叫停」，記不到「當時是哪個邏輯在跑」，所以還不能決定要不要讓 BT 提早把它帶回來。
- 戰鬥中唯一一次接手連結，在戰鬥結束後就交回了，但沒記下原因。

**這版做了什麼（只記錄，行為沒有改）**
- 每次戰鬥結束，開始觀察每個隊友：每 0.5 秒記下當時在跑的邏輯和離你多遠，直到它重新跟隨（跟隨邏輯在跑，或 BT 在帶路）、又開始戰鬥、開始補血或指令、離開，或滿 30 秒。
- 結束時寫一筆 `v2.pit.afterFight`：停了幾秒、剛才那場戰鬥多久、你走了多遠、最遠拉開多少、期間跑過哪些邏輯各幾秒、怎麼結束的。
- 「停至少 2 秒，且你走開 3 m 以上、距離超出跟隨距離」才算「被留在原地」。PIT summary 加上 `rc244`（觀察次數、被留下次數、總秒數、各邏輯秒數、結束方式）。
- 戰鬥中接手的連結如果在跨越前就結束，寫一筆 `v2.pit.fightLinkEnd`（原因、當時是否還在戰鬥、還能不能用連結、當時的邏輯）。
- 分析器新增 RC244 一節；舊 log 沒有這些事件時，從每秒快照估算（停幾秒、你離多遠）。
- 規則放在 `FightTraversalPolicy.AfterFightEnd／HeldWhileLeaderLeft`，沒有任何模組、地圖、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC244-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要做的事（RC245）**
1. 照平常玩，有交戰、戰鬥後你直接走開的情況就好。
2. 把 log 給我：分析器 RC244 一節會列出每次被留下幾秒、當時是哪個邏輯。依結果再決定要不要讓 BT 在你走遠時提早把隊友帶回來。

## RC242：戰鬥中隊友自己的移動也能走已學會的連結

**起因（RC241 實機，2026-12-09，大地圖單機，四個隊友，`V2-RC241-SPT416`）**
- 戰鬥結束後接著走你的路線已經正常。
- 但整場 69 次戰鬥裡，隊友自己的戰鬥移動一次都沒經過連結（分析器「own fight moves over the links 0」）。追敵人、找掩護時都只走一般 NavMesh，遇到要翻越或跳下的地方就繞遠路。
- 原因：戰鬥中移動隊友的是 Bot 自己的戰鬥邏輯（SAIN），它自己算路線、自己沿路線走，不經過遊戲本身的移動指令。RC221 讓「它算路線時能用連結、BT 讀它的路線並接手跨越」，但只對一般 Bot 生效；隊友原本的設定只掛在遊戲本身的移動指令上，所以戰鬥中從來沒觸發。
- 同一場戰鬥中，BT 發給隊友的路線也有 79 次當場失敗（`pathInvalid`），身體一直在它自己的戰鬥邏輯手上，所以只能讓那套邏輯自己能用連結。

**這版做了什麼**
- 隊友「自己的移動可以用連結」時（戰鬥中或在 PIT 指令下、沒在補血、BT 沒在帶路，沿用 RC172b2 的規則），它戰鬥邏輯自己算路線時也能用連結。用的是 RC221 執行時從程式碼找到的同一批掛勾點，不寫死版本。
- BT 的代理會讀這條路線，路線經過連結時照樣接手跨越，跨完把路線交回它的戰鬥邏輯（往下一個轉角走，或讓它自己重算）。
- 一般跟隨（沒有戰鬥）不變：仍由你的路線（trail）決定要不要走連結。補血時也不變：補血中自己的移動不用連結。
- 記錄：新事件 `v2.pit.fightLink`（哪個連結、離入口多遠、當時的戰鬥動作）；PIT summary 加上 `rc242`（ownRouteScopes、takeovers、crossed、failed）。
- 規則放在 `FightTraversalPolicy.ScopesOwnQueries／ReadsOwnRoute`，沒有任何模組、地圖、Bot 或版本名稱。
- 分析器新增 RC242 一節。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC242-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要確認的事（RC243）**
1. 在有翻越、跳下、高低差的地方帶 PIT 隊友交戰：分析器 RC242 一節的「own fight queries that saw the links」大於 0。
2. 有 `v2.pit.fightLink` 的話，看 crossed／failed；隊友追敵人時不再明顯繞遠路。
3. 戰鬥結束後照常走你的路線（RC241）；補血照常（補血中不走連結）。

## RC241：戰鬥結束後隊友接著走你的路線，不再繞遠路

**起因（RC240 實機，2026-12-09，大地圖單機，四個隊友，`V2-RC240-SPT416`）**
- 隊友遇敵時留在原地交戰，這是原本的設計（PIT／SAIN 自己的戰鬥邏輯）。
- 兩次戰鬥（441–445 s、577–581 s）都發生在你站上一個結構時，隊友在下面 10–27 m。隊友欠著你走上去的那一步，但從隊友的位置用一般 NavMesh 走不到那一步的起點。
- RC200 的規則是：這種情況給一次「沿著你的足跡走過去」的接近路線。四個隊友都拿到了，但戰鬥中發出的路線全部當場失敗（`pathInvalid`，0 秒）。
- 下一次判斷時已經沒有接近路線可用，就以 `stagingUnreachable` 放棄這一步改成追你（chase），這一步不再欠著。平常跟隨不使用 link，所以戰鬥後四個隊友都走一般 NavMesh 繞了 160–200 m，你的路線只有 22–55 m。分析器共找到 8 次「戰鬥中放棄欠著的步驟」。

**這版做了什麼**
- 戰鬥中（以及戰鬥結束後 5 秒內）不放棄欠著的步驟：判斷結果是「追你」而且有欠著的步驟時，改成先保留（`fightHold`），隊友照樣在原地交戰，BT 不交還也不發路線。
- 戰鬥中不用掉唯一一次的接近路線（以及 RC204 的前一步），留到戰鬥結束再試。
- 如果接近路線在戰鬥剛開始時失敗（被自己的 AI 接手、路線失敗、被拒絕），這次不算用過，戰鬥後還能再試。
- 戰鬥結束 5 秒後，從隊友當下的位置重新判斷：走到那一步、或沿你的足跡接近；真的到不了才照舊追你。
- 記錄：新事件 `v2.trail.fightHold`（哪一步、原本的原因、一般 NavMesh 與路線長度、接近路線是否已用過）；`v2.trail.result` 加上 `laneKept`；trail summary 加上 `fight`（holds、lanesKept、lanesDeferred）。
- 規則放在 `FightTraversalPolicy`，沒有任何模組、地圖、Bot 或版本名稱；戰鬥判斷沿用 RC240。
- 分析器新增 RC241 一節，其中「戰鬥中放棄欠著的步驟」目標是 0。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC241-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要確認的事（RC242）**
1. 帶 PIT 隊友走一段需要翻越／跳下／走上高處的路線，在隊友還沒跟上時遇敵：隊友原地交戰，戰鬥結束後接著走你的路線。
2. 分析器 RC241 一節：「戰鬥中放棄欠著的步驟」是 0；有 `fightHold` 的話，戰鬥後同一步有 `v2.trail.cross` 或接近路線。
3. 沒有戰鬥時照舊。

## RC240：PIT 隊友在戰鬥中也照樣跨越，不會看到敵人就放棄

**起因（RC238 實機，2026-12-09，大地圖單機，四個隊友，`V2-RC238-SPT416`）**
- 這場本身沒有回歸：Vault、Drop、Walk 都走過，link 的成功與失敗照常記錄。
- 869.4 s 遇敵進入戰鬥時，有兩個隊友正在走你剛走過的一條連續路線：一個站在「走過去 → 跳下」中間的平台上排隊等跳下，另一個離起點 2.4 m。
- 約 1 秒後，兩個隊友自己的 AI 切到搜索。RC173w 的規則是「自己的 AI 接手 1 秒就把這一步還給它」，所以兩步都被放掉。
- 軌跡把「被還回去」算成這一步的第一次失敗。接著在戰鬥中馬上重發的走位路線拿到 `pathInvalid`，算成第二次。兩次就放棄這一步（`failedTwice`），兩人改走一般 NavMesh 追你：繞了 71 m，原本的路線只有 25 m。站在平台上的那一個本來就不在 NavMesh 上，自己的 AI 根本走不了。
- 一般 Bot 戰鬥中照樣能跨越，PIT 隊友不該因為看到敵人就中斷。

**這版做了什麼**
- 戰鬥中保留已經接近的那一步：排隊中或接近中、離走位點 6 m 內的那一步，戰鬥時由 BT 走完，不交給自己的 AI。連續動作的中間一步（從上一步直接接過來的），或身體不在 NavMesh 上時，不管有沒有戰鬥都不交出去。每次最多保留 12 秒，超過就照 RC173w 還給自己的 AI。保留期間照樣套用 BT 自己的卡住與逾時判斷。
- 戰鬥中的中斷不算失敗：戰鬥中（以及戰鬥結束後 5 秒內，戰鬥狀態常常一開一關）「被自己的 AI 接手」、「走位路線失敗」、「被拒絕指派」都只是先放著，不計入兩次失敗，這一步仍然欠著，戰鬥允許時再接著走。真的跨越失敗照樣計算。
- 戰鬥中走位路線失敗時，2 秒後才再問一次，不會每次判斷都重發（遊戲在路線失敗時可能會傳送 Bot）。
- RC181 等自己的 AI 讓出身體：一般 20 秒，戰鬥中 60 秒。
- 記錄：新事件 `v2.agent.fightKeep`（start：why = near／chain／offNavMesh、距離、自己的 AI 是什麼；end：how = ended／givenBack／ownLogicGone、保留幾秒）；`v2.trail.result` 加上 `fightSetAside`；summary 加上 `rc240`（保留次數、原因、結束方式、先放著的次數、戰鬥中重問路線的次數）；trail summary 的 results 加上 `fightSetAside`。
- 規則全部在 `FightTraversalPolicy`，沒有任何模組、地圖、Bot 或版本名稱；戰鬥狀態用的是 PIT 隊友既有的戰鬥判斷（combat／underFire／grenade／threat），沒有新的掛勾點。
- 分析器新增 RC240 一節。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC240-SPT416`）。
2. Fika 附加元件、server 元件都沒有改。

**實機要確認的事（RC241）**
1. 帶 PIT 隊友走一段需要翻越／跳下的路線，在隊友正要跨越時遇敵：隊友要先跨過去，不是轉身繞遠路。
2. 分析器 RC240 一節：有 `fightKeep` 的 start／end，`failedTwice` 的追趕變少；`fightSetAside` 的原因是 `released:ownAi`、`stagingRoute:*` 或 `agentRefused`。
3. 保留的那一步最後要嘛跨過去（ended），要嘛 12 秒後還給自己的 AI（givenBack），不會卡著不動。
4. 沒有戰鬥時照舊。

## RC238：Bot 的翻越通知真的送出去了、client 的跳下當局就發佈

**起因（RC237 實機，2026-12-08，Headless + client，`V2-RC237-SPT416`）**
- 一個 PMC 在 Headless 上用 Vault link #1 翻窗，log 是 `notice told`、`noticePlayer FikaBot`，主機上翻越成功。client 看到的還是直接穿過窗戶。
- 讀 Fika 2.4.6 的 IL：Fika 的 Bot 類別把 `OnVaulting()` 改寫成空的方法（只有 `ret`）。送翻越封包的是它的父類別（玩家類別）的版本，Bot 永遠不會執行到。RC237 的「told」只代表 BT 呼叫了，其實沒有送出任何東西。
- 封包裡的翻越速度取自 `MovementContext.VaultingSpeed`。這個值要等下一幀 Bot 進入 Vault／Climb 狀態時，遊戲才會算（`VaultState.Enter → OnVault → SetVaultingSpeed`）。通知當下還是上一次的值，第一次翻越是 0，動畫可能定住。
- 另外，client 的示範都有傳到 Headless（第 1 場 25 筆、第 2 場 22 筆，全部讀進，0 拒收），但當局一條都沒發佈。其中一個約 2.8 m 的跳下，到第 2 場開場才從候選庫發佈成 link #37。
- 原因是 Fika client 不跑 AI，NavMesh 查不到東西：四場 client 共 273 筆錄製，起點、落點沒有一筆找到 NavMesh。所以 client 的錄製器把每個跳下都標成 `disabled`（頂端不在 NavMesh 上，只能當鏈的第二段），host 當局照這個標記只當成一段。下一局的候選庫不帶這個標記，改用 host 自己的 NavMesh 檢查，結果通過。

**這版做了什麼**
- 翻越通知：從 Bot 的實際類別往上找 `OnVaulting`，用第一個「有做事」的版本（IL 不是只有 no-op 加 return）。是 Bot 自己的版本就照平常呼叫；是上層的版本，就對這個 Bot 直接呼叫那一層（不經過空的改寫）；全部都是空的（單機）就是 `silent`，什麼都不送。以後 Fika 如果補上 Bot 自己的版本，會自動改用它。不寫死任何模組名稱或版本。
- 翻越速度：通知前先用遊戲自己的 `SetVaultingSpeed`（Vault 或 Climb 各自的 SpeedRange，搭配 link 學到的高度、Bot 的姿勢和負重）算好。Bot 下一幀進入狀態時，遊戲會用同樣的規則再算一次。只在有版本會送出時才設定，所以單機不變。
- client 的跳下：client 送來的 `disabled` 不再直接採用。host 用自己的 NavMesh、同一條規則（半徑 1.05 m、高度差 ≤ 0.5 m、排除 BT 自己的 link 區域）重新判斷起點和落點，再決定是不是「只是一段」。host 自己學習檢查的標記仍然優先；會擋下示範的標記（audit、disproof）照樣保留。
- 記錄：`v2.agent.vault` 加上 `noticeSender`（哪一層送的）、`noticeSpeed`；notice 多了 `toldBase`、`silent`。summary 加上 `rc238`。`v2.demo.live` 加上 `sentHold`（client 原本給的標記）；`v2.demo.summary` 的 live 加上 `sentHolds`（清掉、保留各幾筆）。
- 相容性 QA 新增 5 項合約（共 57）：`SetVaultingSpeed(Vector2, EVaultingStrategy)` public、`VaultingSpeed` public、Vault／Climb 的 SpeedRange、Vault 狀態開始時會設定速度。另外記下多人模組裡哪些類別的 `OnVaulting` 是空的（目前是 FikaBot、ObservedPlayer），只是記錄，不是合約。
- 分析器新增 RC238 一節。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC238-SPT416`）。翻越通知和示範判斷都在 host 上跑，所以 host 或 Headless 一定要換；client 也換成同一版。
2. Fika 附加元件、server 元件都沒有改。

**實機要確認的事（RC239）**
1. 在 client 上看一個用 Vault／Climb link 的 Bot：要看到翻越或攀爬動作，不是穿過去。
2. Headless 的 jsonl：分析器 RC238 一節每次翻越是 `toldBase via FikaPlayer`，速度大於 0；summary 的 speedFaults 0。
3. 在 client 上示範一個從高處跳下：Headless 的 `v2.demo.live` 是 `sentHold disabled → hold none`，當局就發佈（或給出 host 自己的理由）。
4. 單機照舊（`silent`，沒有其他變化）。

## RC237：多人遊戲時其他玩家也看得到 Bot 翻越、攀爬

**起因**
- RC236 的實機（Fika Headless + 一個 client，`V2-RC236-SPT416`）：Headless 上的 raid 正常開始，一個一般 Bot 在 host 上用 Vault link 翻窗追玩家——遊戲自己的 Vault 狀態（`VaultingLanding`），3.7 秒完成。但 client 的玩家看到的是他直接穿過窗戶。
- 遊戲自己的翻越 `MovementContext.TryVaulting` 最後一步是 `Player.OnVaulting()`。Fika 改寫了它，在這裡送出翻越封包（策略 Vault／Climb、高度、長度、位置……），client 依封包播同樣的翻越或攀爬動畫。
- BT 為了讓 Bot 可靠地翻越，不走 `TryVaulting`，直接把學到的參數寫進動畫器，所以 `OnVaulting` 從沒被呼叫，client 只收到位置。

**逐項檢查其他動作（對照遊戲本體與 Fika 2.4.6）**
- 位置、轉向、衝刺、蹲姿、跳躍（BT 呼叫遊戲自己的 `TryJump`）：Fika 每個 tick 用狀態封包同步，client 照狀態播放。沒有問題。
- 開門：BT 和遊戲自己的 Bot 開門器（`BotDoorOpener`）一樣直接開始門互動；門真正打開時經過 `Player.ExecuteInteraction`，Fika 會送出。沒有問題。
- 傳送：就是位置。沒有問題。
- 只有翻越／攀爬需要補。

**這版做了什麼**
- `VaultNotice.Tell`：BT 開始翻越後，馬上呼叫遊戲自己的 `Player.OnVaulting()`。呼叫的那一刻，把這個 Bot 的翻越參數換成 link 學到的值（`LearnedVaultParameters`：Vault／Climb、位置、高度、長度、後方比例、前進速度），呼叫完在 finally 裡換回原本的。遊戲自己的參數只描述它的偵測器上次看到的東西，不一定是這條 link。
- 參數欄位照型別找（`IVaultingParameters`，只有一個時才用），不靠名稱；單機時遊戲的 `OnVaulting` 是空的，沒有影響；任何錯誤都不會影響翻越本身。
- `VaultNoticePolicy`：Vault 1、Climb 2（不會送「無」）、欄位只用唯一的一個、位置用學到的點，沒有就用身體位置。
- `v2.agent.vault` 多了 `notice`（told／noPlayer／noField／fault）和 `noticePlayer`（Fika 下應該是 FikaBot）；`v2.agent.summary` 多了 `rc237`。
- 相容性 QA 新增遊戲本體的合約：`IVaultingParameters` 的七個成員、玩家只有一個該型別欄位、`OnVaulting` 是 public virtual、`TryVaulting` 最後呼叫 `OnVaulting`；有裝多人模組時記下它是否改寫 `OnVaulting`（不鎖版本）。
- 分析器新增 RC237 一節；RC236 一節的「收到的示範」改讀 `v2.agent.summary`（原本讀錯事件，顯示成「-」）。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC237-SPT416`）。翻越是在 host 上跑的，所以 host 或 Headless 一定要換；client 也換成同一版。
2. Fika 附加元件、server 元件都沒有改。

**實機要確認的事（RC238）**
1. 在 client 上看一個用 Vault／Climb link 的 Bot：要看到翻越或攀爬動作，不是穿過去。
2. Headless 的 jsonl：分析器 RC237 一節每次翻越 `notice told`，`noticePlayer` 是 Fika 的 Bot 型別；summary 的 faults 0、noField 0。
3. 單機照舊（`notice told`，玩家型別是單機的 Bot 型別，沒有其他變化）。

## RC236：Fika Headless 上的 raid 會開始了——沒有本機玩家也照樣跑

**起因**
- 使用者自己架的 Fika Headless（`V2-RC235-SPT416`，工廠）：Headless 上 Bot Traversal 有載入、FikaSync 收到 client 的 26 筆示範，但 Headless 沒有 jsonl、沒有 `[BT] raid generation … started`、沒有 mover adapters。client 的 raid 正常。
- Headless 的遊戲世界裡沒有本機玩家：`GameWorld.MainPlayer` 整局都是 null（同一份 log 裡別的 mod 也寫了 MainPlayer is null）。RC215 以為 Headless 有一個沒人玩的 MainPlayer，這是錯的。
- RC214 的 `LeaderPresencePolicy.WorldGone(world, MainPlayer)` 把「沒有本機玩家」當成世界不在，所以 Headless 每一幀都走 raid 重設：所有 host（一般 Bot、mover adapters、出界救援）都沒跑、raid 從來沒開始，`RemoteLearning.ResetRaid("worldGone")` 每一幀清掉 client 送來的示範。log 裡什麼都沒說。

**這版做了什麼**
- `LeaderPresencePolicy.WorldGone(world, main, mainNeeded)`：不需要本機玩家時，raid 跟著遊戲世界走。`RaidWaitPolicy.MainNeeded(role)` 只有 Headless 不需要（單機、會玩的 host、client 照舊）；`RaidWait.MainNeeded(world)` 只在世界裡沒有本機玩家時才讀 Fika 角色。
- F12 01b 的抑制生成改成跟著同一個判斷（Headless 上也算在 raid 裡）。
- `GeneralBots.Refresh` 不再要求 MainPlayer，只要世界和至少一位真人玩家（Headless 上就是各個 client 的玩家）。
- 其他讀 MainPlayer 的地方（看門狗、傳送保護、隊友足跡、link 探測、遙測、動作品質、測試工具、自動探索）都已確認 null 安全，沒有改。
- `RaidWait`：raid 沒在跑時，在 BepInEx log 寫 `[BT] raid not running: 原因 - map、role、isServer、isHeadless、mainPlayer、mainNeeded、game、traversal`。原因有 `noWorld`、`noMainPlayer`、`traversalOff`、`fikaClient`、`gameNotStarted`；原因改變時寫一次，`noMainPlayer`、`gameNotStarted` 持續時每 30 秒再寫一次，主選單一開始的 `noWorld` 不寫。raid 開始時寫 `[BT] raid running (waited … s: 原因)`，raid 檔多一筆 `v2.raid.running`。`RaidLifecycle.GameStatus()` 給遊戲狀態文字。
- 分析器新增 RC236 一節（角色、本機玩家、等了什麼；Headless 時列出收到的示範）。規則裡沒有地圖、mod、Bot 或版本名稱。

**安裝**
1. `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC236-SPT416`）。host、每個 client、Headless 都要換。
2. Fika 附加元件、server 元件都沒有改，不用換。
3. Headless 要除錯記錄：Headless 自己的 `BepInEx/config/bottraversal.standalone.cfg` 裡 `03 Debug Log寫入` 設 `true`。Headless 每局後會重開，`LogOutput.log` 會被覆蓋，上一局看 `LogOutput_prev.log`（或把 Headless 的 `BepInEx.cfg` 的 `AppendLog` 設 `true`）。

**實機要確認的事（RC237）**
1. Headless 的 BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC236-SPT416`，開局後有 `[BT] raid running`（role=Headless、mainPlayer=none）和 `[BT] raid generation … started`、`[BT][CoreV2] mover adapters`。
2. Headless 的 `Data/Logs` 有這局的 jsonl；分析器 RC236 一節顯示 role Headless；host 收到 client 的示範並讀進來（不再被清掉）。
3. client 的 log 有一行 `[BT] raid not running: fikaClient`，之後不會每 30 秒重複。
4. 單機遊玩照舊（`[BT] raid running`，role=Single、mainPlayer=yes）。

## RC235：每種示範各有份額——同一種示範每局最多 20 筆

**起因**
- 一位玩家的 Fika client raid（工廠，`V2-RC215-SPT416`，Headless host；只有 client 的 jsonl）：client 五分鐘內錄到 248 段「走過」（多半是 0.4 m 左右的 shortWalk），每局 60 筆的送出額度在開局約 50 秒內用光（59 段走過、1 段跳下）。之後的跳躍 3、翻越 5、攀爬 1 一筆都沒送到 host。
- 本機玩家的即時示範（`LiveDemonstrations`）和 host 收每位玩家的示範用的是同一個 60 筆上限，地形和 NavMesh 對不上的地圖也會這樣。
- Headless 沒有 jsonl：`03 Debug Log寫入` 預設是關的，Headless 沒有 F12 選單，要改 Headless 自己的設定檔；記錄寫在 Headless 自己的 `Data/Logs`。不是程式問題，README 的 Fika 一節補上說明。

**這版做了什麼**
- `LiveDemoPolicy.MaxPerKind`（20）、`KindRoom`、`KindOf`、`Of`、`Note`：每種示範每局最多佔 60 筆裡的 20 筆。超過的略過（`kindCap`），不算進 60 筆，也不會再讀。
- 本機玩家（`LiveDemonstrations.ReadLocal`）：超過份額的記一次 `v2.demo.live` kindCap；`v2.demo.summary` 的 `live` 多了 `kinds`、`kindCapped`。
- Fika client（`RemoteLearning.SendFinished`）：超過份額的記 `v2.demo.sent` kindCap，不送。
- host（`RemoteLearning.TakeQueued`）：每位玩家每種最多讀 20 筆，超過的記 `v2.demo.remote` kindCap。舊版 client 一樣適用。
- 分析器新增 RC235 一節。規則裡沒有地圖、mod、Bot 或版本名稱。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC235-SPT416`）。用 Fika 時 host、每個 client、Headless 都要換。
2. Fika 附加元件沒有改（2.0.2），不用換。server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC235-SPT416`。
2. 一般遊玩：分析器 RC235 一節列出每種示範的筆數，正常不會有 kindCap。
3. RC234 的項目照舊：學過的地圖 records True、學習狀態 0 次；沒學過的地圖進入學習狀態、示範存進 candidates.json、第一條發佈後轉成運作。

## RC234：新地圖也會開始學——沒有 link 時進入學習狀態，照樣記下示範

**起因**
- RC233 實機驗收（raid 20261207-113940，海關，`V2-RC232-SPT416`，單人 Fika host、4 個隊員）：RC232 通過。
  - 原地等 1 次：Ghost 跳上 NavMesh 外的頂面（臨時 Jump #1000004 之後），停 1.01 秒就接上下一步（chained），沒有被拉下去。
  - 因落點等待的起跳 1 次（Ghost，#1000004，等 4 幀，預測落點 0.34 m），起跳成功；Jump 6/6 成功，沒有 `jumpFellShort`。
  - Drop 24 次全部成功，backStep 最大 0.02 m，`dropBackSteps` 0；轉身超過 90° 只剩 1 次（105°：Ghost 從起跳點旁 1.35 m 的等候位置走過去，不是退一步），RC231 是 7/7。
  - 跨越 71/71 成功、link 漏失 0、卡住超過 8 秒 0。`jumpTakeoffMissed` 2 次是起跳前方向／偏移先擋住、到起跳點時已經跑過頭（不是新的落點規則擋的），仲裁 1.4 秒內重來成功。
- 回答 RC215 多地圖支援時找到的缺口：一張地圖沒有學習檔也沒有候選時，或一局下來沒有任何 link 能發佈時，Core v2 整局關掉（phase Off）。示範只在 link 運作中才讀，所以這種地圖你和 Fika 其他玩家的示範都不會記下，新地圖永遠學不起來。

**這版做了什麼**
- 沒學過的地圖照一般流程讀（空的清單，照樣取 NavMesh 指紋、驗證、發佈），不再直接關掉；`link.import` 多了 `records`。
- 新的學習狀態（`LearningPhasePolicy`，`CoreV2Host` 的 `Phase.Learning`）：沒有 link 時每秒照樣讀你和 Fika client 的示範，存進 `Data/CoreV2/<地圖>.candidates.json`，能用的當下發佈。讀的時候才打開 gate，沒發佈就關回去，不增加 Bot 算路的成本。第一條 link 發佈的那一幀就掃 NavMeshAgent，切到平常的運作（漏失掃描、shadow 查詢）。
- link 全部被撤掉（例如試用 link 失敗）時也回到學習狀態，不再整局關掉。只有 link 被停用、或觀察模式（不讀示範）時才關。F12 關掉再打開時，學習中的地圖也會重新開始。
- 事件 `v2.learning`（進入學習狀態與原因 noRecords／noLinks／linksRevoked、轉成運作 demonstrated），`v2.demo.summary` 的 `learning`；分析器新增 RC234 一節。規則裡沒有地圖、mod、Bot 或版本名稱。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC234-SPT416`）。
2. Fika 附加元件沒有改（2.0.2），不用換。server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC234-SPT416`。
2. 學過的地圖（例如海關）：和平常一樣，分析器 RC234 一節 records True、學習狀態 0 次。
3. 沒學過的地圖（`Data/CoreV2` 沒有它的 candidates.json，`Data/Learning` 也沒有它的 nativeproven.json）：分析器 RC234 一節 records False、學習狀態 1 次（noRecords）；你示範幾個翻越或跳下後出現 `Data/CoreV2/<地圖>.candidates.json`，第一條發佈後有 `v2.learning` running（demonstrated）。

## RC232：跳上 NavMesh 外的頂面後原地等、起跳方向偏就先等、排隊後的 Drop 不再先退一步

**起因**（RC231 實機驗收，raid 20261206-223711，海關，`V2-RC230-SPT416`，單人 Fika host、4 個隊員）
- RC230 通過：替代連結因為停在起跳點被拒絕 13 次、沒有被選上；超過 3 m 的 gap 測試 23 次（22 次可走），頂面那段接成一條路線，Knight 和 Leon 都照著走過去；窄頂面的短助跑 4 次都翻過去；跨越 86/86 成功、link 漏失 0。
- 找到 3 個問題：
  1. 隊員跳上 NavMesh 外的頂面（臨時 Jump #1000004）時，你還站在頂面上。路線沒有下一步，也找不到走回 NavMesh 的路（你的足跡還沒離開頂面），BT 就把隊員交還給 mover；mover 把它拉到最近的 NavMesh，往下掉了 1.86 m。
  2. 臨時 Jump #1000009（1.1 m）：3 個隊員起跳時的方向分數都差不多（0.941，剛好過門檻），其中一個離中線 0.12 m 而且還往外偏，掉進縫裡（往下 1.71 m）。
  3. 排隊後才放行的隊員 Drop，7 次全部先退回 staging 點、轉身 120 - 206° 才跳；其他 13 次都在 49° 以內。原因有兩個：起跳點被貼到下面的 NavMesh 上，隊員站在真正的邊緣，比 staging 高 0.41 - 0.51 m，超過「在前面就原地開始」的 0.4 m；放行那一刻也還朝 staging 走了一步。

**這版做了什麼**
- 原地等（`OffMeshHoldPolicy`，`AgentTrail.HoldOffMesh`）：一段路線走完時身體在 NavMesh 外、又沒有下一步，就不交還，停在原地（零輸入）每秒再問一次路線；等到下一步或走回 NavMesh 的路出現就接著走。身體回到 NavMesh、等超過 20 秒、死亡、戰鬥或治療時才照以前交還。
- 起跳看落點（`JumpPolicy.LandingLateral`，`JumpForwardPolicy` 的 `landingLateral`）：預測落地時離中線多遠 = 目前偏移 + 跨距 × tan(方向夾角)，要在 0.36 m 內才起跳；往中線修正中的照跳。
- Drop 從站的地方開始（`ForwardStartPolicy.DropAhead` 的高度改跟 staging 或邊緣兩者中較近的比、`NearerDy`）；原地開始時不再朝 staging 走那一步，只轉向 Drop 的方向。每次 Drop 的結果多了 `backStep`（起跳前往回走了多少），0.25 m 以上會計數。
- summary `rc232`（原地等的次數與怎麼結束、因落點等待的起跳、原地開始的 Drop、退一步的 Drop），分析器新增 RC232 一節（每次 Drop 的 backStep 和轉身角度）。規則裡沒有地圖、地點、物件、Bot 或版本名稱。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC232-SPT416`）。
2. Fika 附加元件沒有改（2.0.2），不用換。server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC232-SPT416`。
2. 你跳上 NavMesh 外的頂面再站著不動：隊員跟上來後停在頂面上等（`v2.agent.offMeshHold`），你離開後它接著走，不會被拉到下面；分析器 RC232 一節的結束原因大多是 chained。
3. 小縫的 Jump：分析器列出因落點等待的起跳（landing），沒有 `jumpFellShort`。
4. 排隊後的 Drop：分析器 RC232 一節每次 Drop 的轉身角度在 90° 以下、backStep 接近 0；`dropBackSteps` 是 0 或很少。

## RC230：Jump 的替代連結要真的跨過去、示範中間走的一段可到 4.5 m、窄頂面上的翻越縮短助跑

**起因**（RC229 實機驗收，raid 20261206-215858，海關，`V2-RC228-SPT416`，單人 Fika host、4 個隊員）
- RC228 那種「自己的 AI 被一直傳送」這局沒有再發生；自動傳送 0 次來自看門狗的循環。
- 這局走了新的路線：先翻上箱子，在箱子頂上走一段，跳到另一個頂面。找到 3 個問題：
  1. Jump 的替代連結選錯：隊員跳不過去時，BT 改走 Vault #800001（翻上箱子）當替代。它的起點在 Jump 起跳點旁邊、終點離 Jump 落點 2.5 m，所以符合以前的條件；但它的終點離 Jump 的起跳點只有約 0.7 m——只是把隊員帶回起跳點，沒有跨過去。換過去後路線的那一步被當成走完，下一步（起點在 NavMesh 外）被拒絕，隊員追著不完整的路，有的被傳送（513／514 s），有的繞 60 m。
  2. 你在頂面上走了 3.5 - 4.0 m 才做下一個動作，超過以前的 3 m，兩段動作沒有接成一條路線（`noNextLeg`）。
  3. 一個隊員從窄的頂面（後面只有 0.9 m 地面）翻越時照樣往後退 1.2 m 助跑，從旁邊掉下去（`runInStalled`），之後被傳送。

**這版做了什麼**
- 替代連結要跨過 Jump 跨的東西（`RunUpPolicy.StandInMovesOn`，`AgentRecovery.StandInCrosses`）：終點在 Jump 起跳點 1 m 內（高低 0.5 m 內）的連結不算替代；Jump 落在 NavMesh 外時，替代連結的終點（或出口）要在 Jump 的終點（或出口）1 m／0.5 m 內。Ladder 的替代、跳之前先換、排隊時換線都用同一個檢查。
- 示範中間走的一段（gap leg）最長 4.5 m（`LegChainPolicy.GapPlanar`，原本 3 m），仍在示範串接的 5.5 m 以內；一樣要主機測試整段身體過得去、每一步腳下有地面。
- 翻越的助跑依後面的地面縮短（`VaultClimbPolicy.LeadInFor`）：後面不到 1.35 m 時，助跑是空間減 0.15 m、至少 0.3 m（`VaultLeadInMinMetres`），不會變成站著起步；空間夠時一樣 1.2 m。攀爬（Climb）的規則不變。
- summary `rc230`（被拒絕的替代：停在起跳點／落點不對；翻越縮短助跑次數；gap 上限），分析器新增 RC230 一節（替代、超過 3 m 的 gap 測試、短助跑）。規則裡沒有地圖、地點、物件、Bot 或版本名稱。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC230-SPT416`）。
2. Fika 附加元件沒有改（2.0.2），不用換。server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC230-SPT416`。
2. 再走一次箱子 → 頂面的路線：隊員跳不過去時不會再換成「翻上起跳的箱子」；分析器 RC230 一節的「Stand-ins refused: ending at the Jump takeoff」大於 0、替代清單裡沒有那種。
3. 頂面上走的那段：`link.gapTest` 有超過 3 m 的測試，能走時接成一條路線，隊員照著走過去。
4. 從窄頂面翻越：分析器列出的短助跑（room／run-in），隊員不再從旁邊掉下去。

## RC228：隊友自己的 AI 不再被看門狗一直傳送回來

**起因**（RC227 實機驗收，raid 20261205-220149，海關，`V2-RC226-SPT416`）
- RC226 通過：舊掉落點被丟掉（`RC226 fall spots of an older file dropped: 1`），`bigmap.fallspots.json` 是格式 2、沒有點；玩家離開 raid 時 4 個隊員被移到 -500 m，4 筆 `RC226 out of the map but moved there, not fallen:`，拉回 0 次、沒有新點。跨越 30/30 成功，link 漏失 0、例外 0。
- 問題：1083 - 1239 s，一個隊員自己的 AI（`SearchAction`，打完後去找敵人；PIT 的戰鬥旗標是關的）跑到離站著的玩家約 60 m 的地方。看門狗把隊友自己的 AI 當成可以等的事，最多 20 秒，之後傳送回玩家身邊；它自己的 AI 又馬上把它帶回去，20 秒後再傳送，一共 4 次（1104、1135、1163、1209 s）。1238 s 真的又開打，敵人是真的。驗收表的自動傳送是每 10 分鐘 1.99 次（目標 ≤ 1）。

**這版做了什麼**
- 同一種自己的 AI 不重複傳送（`LivenessPolicy.RepeatOwnLogic`、`SoftWaitCap`）：看門狗因為 20 秒上限傳送隊友、結束它自己的 AI 時，記下那個 AI 的類型和時間。之後 120 秒內，同一個隊友的同一種 AI 又開始一段等待，這段等待的上限改成 120 秒（`RepeatSoftWaitCapSeconds`），不是 20 秒。在長上限傳送後也會重新記下，所以一直循環的隊友最多每 2 分鐘傳送一次。
- 判斷用的是隊友正在跑的 AI 類型名稱（RC173v 由 BigBrain 讀到），規則本身不寫任何 mod、版本或行為名稱；不同的 AI、或超過 120 秒才又出現，照原本 20 秒。
- 等待超過 20 秒、因為這條規則沒傳送時，寫 `v2.watchdog.ownLogicRepeat`（每段等待一筆，每場前 40 筆），LogOutput `RC228 ... own logic ... again ... no teleport loop.`；`v2.watchdog` 事件多了 `repeatOwnLogic`。
- summary `rc228`（第一次傳送、長上限的傳送、留給自己 AI 的等待），分析器新增 RC228 一節，並列出被這種等待解釋的「卡住超過 8 秒」窗口（KPI 本身照算，不隱藏）。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC228-SPT416`）。
2. Fika 附加元件沒有改（2.0.2），不用換。server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC228-SPT416`。
2. 隊友打完後自己去找敵人、離你很遠時：第一次 20 秒後仍會被傳送回來；它又回去找時，LogOutput 有 `RC228 ... no teleport loop.`，不會每 20 秒傳送一次。
3. 分析器 RC228 一節：「at the long cap」很少；驗收表的自動傳送應該比 RC227 的 1.99 低。

## RC226：被別的 mod 移出地圖的 Bot 不算掉下去、檢查不了的挖洞復原

**起因**（RC225 的實機驗收，raid 20261205-210429，海關，`V2-RC225-SPT416`）
- 跨越全部成功（Drop 25、Jump 4、Vault/Climb 13、Walk 22），link 漏失 0、Agent 例外 0。這場沒有真正的掉落（移動 mod 的 `SUPPORT LOST` 0），RC225 的偵測是 0，也沒有誤判。
- 玩家離開 raid 時，有 mod 在同一幀把玩家往上移 500 m、把 4 個隊員往下移 500 m 帶走（BT 的 `v2.teleport` 也記到了，`length 500`）。1.5 秒後 RC219 看到 4 個身體懸空、腳下沒有地面，當成掉出地圖：拉回 3 次（跟那個 mod 拉扯），RC220 把他們站的地方當成掉落點，4 個出口合成一個 3.35 m 的洞，當場挖掉並存檔（滿 2 個出口，下一場一開局就會挖）。
- 挖完的檢查是「0 of 0 pairs」：周圍一個能測的點都沒有，卻算通過，洞就留著。

**這版做了什麼**
- 被移動不是掉落（`OutOfMapPolicy.Reach`／`Jumped`）：每 0.1 秒看一次身體，兩次之間走得比自己能走的還遠就是被移動了。能走的距離 =（重力給的速度：9.81 ×（在空中的秒數 + 間隔 + 0.5）+ 跑步 10 m/s）× 間隔 + 2 m；真的往下掉 10 秒也還在範圍內，一幀移 500 m 遠遠超出。
- 傳送也告訴掉落監看（`TeleportGuard` → `OutOfMapRescue.NoteTeleport`）：每個 AI 身體的傳送（2 m 以上）都算被移動，不只隊友；BT 自己的傳送（救援、自己的傳送守衛）不算。正在掉落的身體被傳送回來，仍然是 RC225 的「被放回來」。
- 被移動過、之後還沒站回 NavMesh（`MovedSinceGood`）的身體：掉出地圖時不拉回、不記掉落點，也不從被放的地方開始算掉落；寫 `v2.outOfMap.moved`（每次移動一筆，每場前 40 筆）、LogOutput `RC226 out of the map but moved there, not fallen:`。站回 NavMesh、記下新的好位置後，就照常看。
- 檢查不了的挖洞復原（`FallSpotPolicy.Checkable`）：挖之前周圍沒有任何一對能互相走到的點，就不能證明沒切斷路，挖洞會復原、這個點標成 `unchecked` 不再挖。
- 掉落點檔案改成格式 2（`FallSpotPolicy.Format`、`Current`）：舊格式的點可能是被移動的身體造成的，讀檔時丟掉並把檔案重寫成空的，LogOutput `RC226 fall spots of an older file dropped:`。
- summary `rc226`（被移動的次數、留給移動者的身體、丟掉的舊點、復原的挖洞），分析器新增 RC226 一節。程式碼裡沒有 mod、版本或地圖名稱。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（版本號還是 2.0.2，標記 `V2-RC226-SPT416`）。
2. Fika 附加元件沒有改（2.0.2），不用換。server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC226-SPT416`。
2. 第一場海關：LogOutput 有 `RC226 fall spots of an older file dropped: 1`，`bigmap.fallspots.json` 改成 `"Format": 2`、沒有點；開局不挖洞。
3. 帶隊友離開 raid 時：LogOutput 有 `RC226 out of the map but moved there, not fallen:`，沒有 `RC219 out-of-map rescue`，也沒有新的掉落點。
4. 分析器 RC226 一節：「rescues」只有真的掉落才有；RC220 一節的 undone 是 0。

## RC225：別的 mod 先救回來的掉落也記成掉落點，版本 2.0.2

**起因**（RC224 的實機驗收，見下一節）
- RC219 之後每一場 BT 的掉出地圖救援都是 0 次，RC220 的掉落點檔案也一直是空的。
- 讀 RC219 的起因那場（raid 20261204-213040）：移動 mod 在 Bot 失去支撐約 0.3 秒時就把它拉回來；BT 刻意等 1.5 秒，當最後一道。所以只有移動 mod 60 秒內救了 3 次、暫停救援之後，BT 才看得到掉落。其他被救回來的掉落都沒有記下出口，洞也就沒挖。
- 「BT 救了 0 次」因此不能證明沒有 Bot 掉下去。

**這版做了什麼**
- 版本號 **2.0.2**（`2.0.2+RC225.SPT416`，標記 `V2-RC225-SPT416`）：csproj、AssemblyVersion、BepInPlugin、載入那一行、記錄的 session header；Fika 附加元件也改成 2.0.2（要一起換）。server 元件沒有改（還是 1.0.1）。
- 掉落的開始（`OutOfMapPolicy.FallStart`）：醒著、BT 沒握住的 Bot，離開地面 0.1 秒以上、正在往下（比上一次看到低 1 cm 以上），而且腳下 100 m 內沒有遊戲的地面圖層。只有這時才打射線，平常不多花。
- 被放回來（`OutOfMapPolicy.Returned`）：掉落開始後 3 秒內，身體比掉落時的最低點高 0.15 m 以上，1 m 內有 NavMesh。往下掉的身體不可能自己變高，所以是被人移回來的；不管是哪個 mod。
- 掉落結束（`FallOver`）：落地但沒有變高（掉到下面有東西的地方），或過了 3 秒，就不算。
- 被放回來時，從掉落前最後的好位置往掉落開始的位置沿 NavMesh 找邊緣，就是出口，交給 RC220 的掉落點（`FallSpots.NoteExit`，原因 `returned`），跟 BT 自己拉回時一樣：同一個點長大、挖洞、檢查有沒有切斷路、存檔，下一場掉過 2 次以上的先挖好。
- BT 自己的拉回（1.5 秒）會清掉這次掉落，不會被當成別人放回來；睡著的、BT 握住的身體照舊不看。
- 記錄：`v2.outOfMap.returned`（每場前 40 次）、LogOutput 的 `RC225 fall put back by another mover:`，summary `rc225`（掉落開始、被放回、交出的出口），分析器新增 RC225 一節。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. 有用 Fika 時：Fika 附加元件也要換成 2.0.2（`BotTraversal-1.0.1-SOURCE/FikaSync/bin/Release/netstandard2.1/BotTraversal.FikaSync.dll`）。
3. server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.2 loaded: V2-RC225-SPT416`；有 Fika 附加元件時還有 `Bot Traversal Fika Sync 2.0.2 loaded`。
2. 有 Bot 掉出地圖又被移動 mod 拉回來時（ORBIT 的 log 會有 `SUPPORT LOST`），LogOutput 有 `RC225 fall put back by another mover:`，接著 `RC220 fall spot N cut out of the NavMesh (live)`，`Data/CoreV2/<地圖>.fallspots.json` 出現。
3. 分析器 RC225 一節：「put back」的次數應該和移動 mod 的拉回次數差不多；正常從高處跳下（下面有地板）的 Bot 不該出現。RC220 一節的「undone」是 0。
4. 挖洞之後，同一個地方不再有人掉下去；附近的 Bot 還能正常走。

## RC224：實機驗收（海關，開了把遠處 Bot 收起來的模式）

沒有程式變更。raid 20261205-170032（bigmap g2，`V2-RC223-SPT416`）：
- RC223 通過：洩漏掃描看到 64 個睡著的身體，4 筆照規則算洩漏的都被「睡著」解釋，仍然算的實體洩漏 0。
- 跨越 19 次、16 次成功；3 次失敗是同一件事：一個 Bot 在 WalkThrough #166 卡在水泥圍欄上，3 次沒有前進後改繞路。
- SAIN 路線上接手 60 次，交還時把轉角往前推 4 次；睡著的身體 132 次沒被接手。
- 沒有 Bot 掉出地圖：BT 救援 0 次，移動 mod 的 log 也沒有 `SUPPORT LOST`。但前幾場的 LogOutput 已經被覆寫，看不到移動 mod 有沒有默默救回來——這就是 RC225 的起因。

## RC223：睡著的 Bot 不算偷跑

**起因**（RC222 在海關的實機驗收，2026-12-05）
- 三場、31 次跨越全部成功；SAIN 路線上接手 2／6／16 次，交還時把轉角往前推第一次出現（0／1／2）。
- 第三場開了會把遠處 Bot 收起來的模式：BT 78 次因為身體睡著不接手（RC219 的規則）。但有一筆「洩漏」：一個 Idle、離玩家 378 m 的 Bot 1.5 秒內從攀爬連結 #37 的一端到了另一端（照 NavMesh 要繞 44 m），BT 把它當成沒經過 BT 自己跨過去，冷卻了它的連結。身體睡著時是別的 mod 在搬，它不是走過去的；洩漏掃描沒有像接手一樣看身體睡著沒。

**這版做了什麼**
- 版本號維持 **2.0.1**（`2.0.1+RC223.SPT416`，標記 `V2-RC223-SPT416`）。server 元件和 Fika 附加元件沒有改。
- `SleepLeakPolicy`／`SleepingBodies`（`CoreV2/Host/SleepingBodies.cs`）：洩漏掃描（每 0.5 秒）記下每個身體是否睡著（GameObject 關掉，不管是哪個 mod 關的）。照規則算是洩漏時，如果身體現在睡著，或從追蹤開始前 3 秒起曾被看到睡著，就不算洩漏，改寫 `v2.leak.asleep` 事件（每場前 20 次）。洩漏規則本身沒有改。
- 記錄：summary `rc223`（看到睡著的身體數、被睡著解釋掉的洩漏數）；分析器新增 RC223 一節（也列出仍然算的實體洩漏）。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. Fika 附加元件和 server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC223-SPT416`。
2. 開著會把遠處 Bot 收起來的模式打一場：分析器 RC223 一節「Bodies seen asleep」大於 0；實體洩漏不再出現離玩家很遠、Idle 的 Bot（如果有 `v2.leak.asleep` 就是被擋下的那種）。
3. 其他照 RC222 的確認項目（SAIN 路線接手、跨越都成功）。

## RC222：接手時暫停 SAIN 的轉身、記下接手提早結束的原因

**起因**（工廠 raid 20261205-140439，RC221）
- SAIN 的路線已經會經過窗戶，BT 在 SAIN 路線上接手 14 次，但只有 1 次（Tagilla）開始翻，而且在翻窗入口失敗：身體 3 秒都差 29.8°，BT 轉了 1611° 還是被轉回去。SAIN 有自己的平滑轉向 patch（掛在 BotSteering 上），每一幀用 `RotatePlayer` 把身體轉向 SAIN 最後的視線目標；BT 只暫停了設定視線目標，沒暫停這個轉身。失敗後那扇窗這場就不再給一般 Bot 用。
- 另外 13 次在開始翻之前就結束，log 沒有任何紀錄，看不出原因。

**這版做了什麼**
- 版本號維持 **2.0.1**（`2.0.1+RC222.SPT416`，標記 `V2-RC222-SPT416`）。server 元件和 Fika 附加元件沒有改。
- `MoverAdapterPolicy.HookKind.SainTurn`：SAIN 移動類別裡名稱是 `RotatePlayer` 或以 Rotate 開頭、參數能找到 Bot 的方法（不需要 Vector3）；BT 抓著身體時跳過，身體只聽 BT 轉。依形狀找，沒有版本。找不到就不暫停（不算錯誤）。
- `TakeoverEndPolicy`／`TakeoverEnds`（`CoreV2/Agent/TakeoverEnds.cs`）：一般 Bot 的接手在開始翻之前（Tracking、Queue、Approach）結束時，照原因、路線（external／sain／orbit／botMover）計數；每場前 40 次寫成 `v2.general.takeoverEnd` 事件（原因、從哪個狀態、接手多久、離起跑點幾公尺、SAIN 還有沒有在帶、當下有沒有路線、連結還在不在路線上）。
- 記錄：LogOutput 的 mover adapters 一行 SAIN 多了 `turn N`；`v2.adapter.hooks` 的 sain 多了 `turn`；summary `rc222`；分析器新增 RC222 一節。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. Fika 附加元件和 server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC222-SPT416`，mover adapters 一行 SAIN 有 `turn 1` 和 `route` 大於 0。
2. 工廠：躲到窗外，敵人翻窗追出來；分析器 RC222 一節 turn writes skipped 大於 0，翻窗入口不再因為 heading 卡住。
3. RC222 一節列出的「接手提早結束」原因：看 SAIN 路線上最多的是哪一種（pathChanged、trackingTimeout、ownAi…），下一版照它修。
4. 其他照 RC221／RC220 的確認項目。

## RC221：SAIN 自己的路線也走學到的地方

**起因**
- 工廠兩場測試（20261204 g5、g8）：敵人從來不會翻窗出來追玩家。SAIN 戰鬥時不經過 `BotOwner.GoToPoint`：它自己呼叫 `NavMesh.CalculatePath`（自己的移動、到敵人的路、找掩體、側移），再沿自己的轉角清單推身體。BT 的連結只在 GoToPoint 和 ORBIT 的路線工作裡看得到，所以 SAIN 的路線從來不會經過窗戶，「到敵人的路」也算不通。

**這版做了什麼**
- 版本號維持 **2.0.1**（`2.0.1+RC221.SPT416`，標記 `V2-RC221-SPT416`）。server 元件和 Fika 附加元件沒有改。
- 新的 `CoreV2/Routing/SainRoutes.cs`：
  - 第一個 raid 畫面時掃 SAIN 組件每個方法的 IL，找出呼叫 `UnityEngine.AI.NavMesh.CalculatePath` 的方法；物件能找到 Bot 的（本身、BotOwner 欄位／屬性，或再經過一個 SAIN 自己的類別）就掛 prefix + finalizer。靜態的小工具（例如找掩體路線的）往上一層，掛在呼叫它的方法上。
  - prefix：一般 Bot（07 範圍內）在 SAIN 這些查詢裡打開它自己的連結區域（`GeneralBots.OwnPathAreas`，跟它自己的 GoToPoint 同一條規則）；finalizer 一定關掉。BT 抓著身體時不打開。
  - 讀路線：掛到的物件裡，有成員的型別帶「轉角清單（Vector3 或含 Vector3 的 struct 的 List／陣列）+ 名稱含 Index 的 int」的，就是 SAIN 的 mover；取它的屬性（Active／Current 優先）當作正在走的路線。SAIN 的移動寫入（`SetTargetMoveDirection`，原本的暫停掛勾）一秒內有跑，就算 SAIN 在帶這個 Bot。
  - `AgentRoute` 讀路線的順序：外部 mover → ORBIT → **SAIN** → BotMover。接手和 ORBIT 一樣（SAIN 的移動和視線寫入暫停）；交還時同一條路線就把 SAIN 的轉角 index 推到連結另一端的下一個（不會往回推），路線換了就讓 SAIN 自己重算（`reissuesLeftToSain`）。
  - 全部依形狀找：沒有 SAIN 版本、類別或成員名稱。找不到就跟以前一樣，SAIN 走一般 NavMesh。
- 記錄：`v2.adapter.hooks` 的 sain 多了 `route` 和 `SainRoute:` 掛勾名單；summary `rc221`、`sainRouteTakeovers`；`v2.general.summary` 的 drivers 多了 `sainRoute`；LogOutput 的 mover adapters 一行有 `route N`；分析器新增 RC221 一節。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. Fika 附加元件和 server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC221-SPT416`，mover adapters 一行 SAIN 有 `route` 大於 0（SAIN 4.5.1 預期約 8）。
2. 分析器 RC221 一節：mover 是 SAIN 的移動類別加上它的路線屬性，route state 是 `found`；打過仗後 scoped queries、routes read 大於 0。
3. 工廠：躲到窗外，敵人會翻窗追出來；RC221 一節 takeovers on SAIN routes 大於 0，hand-backs 的 missed 不要比 corner moved 多很多。
4. 被 SAIN 帶著翻窗的 Bot 跨過去後會繼續追，不會卡在窗邊來回。
5. 其他照 RC220／RC219 的確認項目。

## RC220：把掉出地圖的洞從 NavMesh 挖掉

**起因**
- RC219 只把掉出去的 Bot 拉回來，跟 ORBIT 一樣，Bot 的路線還是會走回同一個洞（raid 20261204-213040：同一個地下位置 4 次走出 NavMesh，每次只避開那一個點，下一次從旁邊再走出去）。

**這版做了什麼**
- 版本號維持 **2.0.1**（`2.0.1+RC220.SPT416`，標記 `V2-RC220-SPT416`）。server 元件和 Fika 附加元件沒有改。
- 新的掉落點（`CoreV2/Host/FallSpots.cs`）：
  - RC219 拉回時，從最後的好位置往掉出去的方向沿 NavMesh 找到邊緣，那就是「出口」。
  - 出口在 5 m、高低差 2 m 內的算同一個掉落點（`FallSpotPolicy.Find`）；中心是最近 8 個出口的平均，半徑蓋住它們再加 1.25 m，介於 1.5～4 m。
  - 每張地圖一個檔案 `Data/CoreV2/<地圖>.fallspots.json`，有新出口就寫（先寫暫存檔再取代）；讀不了的檔案不會被覆寫；每張地圖最多 24 個點。
  - 挖洞：在掉落點放一個 `NavMeshObstacle`（膠囊、carving），Unity 直接改 NavMesh，遊戲和每個 mod 算路線時都會繞開。半徑會縮到離最近的 BT 跨越連結端點 0.75 m 以外，小於 1 m 就不挖（這場不挖，下一場連結不同時再試）。
  - 檢查：挖之前在外圍一圈取 8 個 NavMesh 點，記下兩兩之間通不通；挖完 0.5 秒再算一次，原本通、現在不通就復原，這個點記為拒絕（`cutsOff`），以後不再挖。
  - 掉過 2 次以上、沒被拒絕的點，下一場在 NavMesh 讀完、連結發布後（`CoreV2Host.NavMeshValidated`；Core v2 關閉時開場 30 秒後）先挖好。NavMesh 指紋在挖之前就取了，不影響學習資料。
- 記錄：`v2.fallSpot.store`、`.exit`、`.carve`、`.verified`、`.refused`、`.full`，summary `rc220`，LogOutput 有 `RC220 fall spot N cut out of the NavMesh` 一行（復原時有 `cut undone`）；分析器新增 RC220 一節。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. Fika 附加元件和 server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC220-SPT416`。
2. 有 Bot 掉出地圖時，log 依序有 `RC219 out-of-map rescue:` 和 `RC220 fall spot N cut out of the NavMesh`，`Data/CoreV2/<地圖>.fallspots.json` 出現；同一個 Bot 不再從同一個地方掉出去。
3. 分析器 RC220 一節的「undone」是 0；如果有復原，看那個位置附近的 Bot 是不是還能正常走過去。
4. 下一場同一張地圖開場時，log 有 `fall spot N cut out of the NavMesh (raidStart)`。
5. 被拉回落地時有沒有摔傷；其他照 RC219／RC217 的確認項目。

## RC219：掉出地圖的 Bot 拉回 NavMesh、不接手休眠中的 Bot

（RC218 是實機驗收，沒有程式變更：第 1 場 bigmap 通過，ORBIT 3.5.0 在一次開門跨越中被擋下 322 次讓位移動，全部跨越成功。）

**起因**
- 同一場（raid 20261204-213040）有一個一般 Bot 在地下區域 4 次走出 NavMesh 邊緣、腳下 2.2 m 內沒有地面；移動 mod 把它拉回 3 次後就暫停救援，第 4 次沒人管。那時 BT 沒有握住它（BT 30 秒前在 70 m 外處理過它的一次 DropDown，順利交還）。
- 讀 ORBIT 3.5.0 的 Ghost 模式：遠處小隊的 GameObject 被關掉，ORBIT 直接改身體座標沿 NavMesh 滑行。BT 已經用 `SetBotSleepAllowed` 讓隊友、測試 Bot 和跨越中的 Bot 不睡（RC170c），但開始接手前沒檢查 Bot 是不是睡著的。

**這版做了什麼**
- 版本號維持 **2.0.1**（`2.0.1+RC219.SPT416`，標記 `V2-RC219-SPT416`）。server 元件和 Fika 附加元件沒有改。
- 新的掉出地圖救援（`CoreV2/Host/OutOfMapRescue.cs`），每秒 10 次看每個醒著的 AI Bot：
  - 站在 NavMesh 上（著地、0.5 m 內有 NavMesh）時，每 0.5 秒記下「最後的好位置」。
  - 判斷掉出地圖（`OutOfMapPolicy.Why`）：在空中 1.5 秒以上、往下 100 m 內沒有遊戲的地面圖層（`noFloor`）；或比最後的好位置低 10 m 以上持續 2 秒、3 m 內沒有 NavMesh（`belowWorld`）。
  - 拉回：最後的好位置（120 秒內）附近 2 m 的 NavMesh，否則目前位置 20 m 內最近的 NavMesh；用 BT 自己傳送的方式（`Bot.Mover.Teleport` 後重新接上 BotMover）。
  - 其他 mod 的救援比較快（ORBIT 0.3 秒），BT 等 1.5 秒才動手，所以是最後一道。同一個 Bot 60 秒內最多 3 次，超過就記一筆放棄。
  - 不看：死掉的、玩家、BT 正握住的（跨越自己處理）、睡著的。只讀遊戲本身的資料，不依賴任何 mod 或版本。
- 休眠中的 Bot 不接手：Bot 的 GameObject 關掉時，agent 的暫停原因是新的 `Asleep`：不開始跨越，還沒握住身體的（Tracking、Queue）交還；已經握住的照原本的時間上限（睡眠防護會叫醒它）。
- 記錄：`v2.outOfMap.rescue`、`v2.outOfMap.gaveUp`、`v2.outOfMap.miss`，summary `rc219`（`outOfMap`、`asleepSuspends`），LogOutput 有 `RC219 out-of-map rescue:` 一行；分析器新增 RC219 一節。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. Fika 附加元件和 server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC219-SPT416`。
2. 有 Bot 掉出地圖時，log 有 `RC219 out-of-map rescue:`，Bot 回到地圖上繼續行動；分析器 RC219 一節列出位置和原因。被拉回後落地時有沒有摔傷要看一下（傳送前的下墜速度）。
3. 沒有誤救：正常從高處跳下（下面有地板）的 Bot 不該出現在 RC219 一節。
4. 其他照 RC217／RC216 的確認項目（RC218 還沒看到的：COMET 的寫入被擋、被擋的傳送、ORBIT 下 2 m 以上的 DropDown）。

## RC217：跨越中擋下其他 mod 對 Bot 身體的寫入

**起因**
- ORBIT 3.5.0 新增兩個每隻 Bot 的動作，跑在 BT 暫停的 `UpdateMovement` 之前，BT 擋不到：
  - 失去支撐就拉回：離地 0.3 秒以上且腳下 2.2 m 內沒有地面，或自由落下 0.65 秒以上，就把身體傳送回上一個確認過的位置。一般 Bot 走約 2 m 以上的 DropDown 時會在半空被拉回。
  - 隊伍讓位：同隊靠太近時直接 `Player.Move` 把 Bot 推開，排隊或跨越中都可能發生。
- 先前檢查 COMET 時發現：它有 5 個戰鬥戰術直接呼叫 `Player.Move(Vector2.zero)` 讓 Bot 原地停下，也會透過 SAIN 的 mover 直接呼叫遊戲的 `MovementContext.TryJump`。這些都不經過 BT 已經暫停的 SAIN 寫入。

**這版做了什麼**
- 版本號維持 **2.0.1**（`2.0.1+RC217.SPT416`，標記 `V2-RC217-SPT416`）。server 元件和 Fika 附加元件沒有改。
- 新的 held-body guard（`CoreV2/Agent/HeldBodyGuard.cs`）：BT 握住 Bot 身體（Approach 到 Rejoin）的期間，**其他 mod** 寫進遊戲的 `Player.Move`、`Player.Teleport`、`MovementContext.TryJump` 會被擋下。
  - 誰寫的只看呼叫者的 assembly（略過 Harmony、MonoMod、runtime、Unity 和 Player／MovementContext 自己的類別），不寫任何 mod 名稱或版本。
  - BT 自己和遊戲本身的寫入照常通過；BT 自己的 `Player.Move`／`TryJump` 都包在 `HeldBodyGuard.Own()` 裡，所以只有別人寫入握住的身體時才讀呼叫堆疊。
  - 你帶的隊友被其他 mod 傳送（例如 PIT 的集合）時照舊放行，維持 RC173h 的行為：這次跨越結束。
  - 出錯時一律放行。
  - 被擋下的傳送沒有真的發生，RC173h 的傳送監看（TeleportGuard）不會把它記成一次傳送。
- ORBIT 的「身體支撐檢查」（3.5.0 的 `ObserveAwakeRecovery`）跟它的移動更新一樣，在 BT 握住身體時暫停。用形狀找（Move 類別、名稱 Observe…Recovery、找得到 Bot 的參數），舊版 ORBIT 沒有這個方法時就是 0 個掛勾，不影響其他功能。
- 記錄：`v2.heldBody.refused`（每種寫入、每個寫入者第一次和每 500 次）、summary `rc217`、`v2.adapter.hooks` 的 `orbit.support`；分析器新增 RC217 一節。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. Fika 附加元件和 server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC217-SPT416` 和 `RC217 held-body guard: Player.Move N, Player.Teleport N, MovementContext.TryJump N hook(s)`（三個數字都大於 0）。
2. 裝 ORBIT 3.5.0 時，mover adapters 那行有 `support 1`。
3. 一般 Bot 走 2 m 以上的 DropDown 時不再被拉回上面；分析器 RC217 一節列出擋下的寫入和寫入者。
4. 裝 COMET 時，戰鬥中 PMC 走 link 不再卡一下（RC217 一節可能出現 COMET 的 Move 被擋）。
5. 其他照 RC216／RC215／RC214 的確認項目。

## RC216：版本 2.0.1、README 更新

**這版做了什麼**
- 版本號改成 **2.0.1**（`2.0.1+RC216.SPT416`，標記 `V2-RC216-SPT416`）；Fika 附加元件 `BotTraversal.FikaSync.dll` 也是 2.0.1。server 元件沒有改（仍是 1.0.1）。
- 程式行為沒有改，跟 RC215 相同。
- `README_zh-TW.md` 改寫成 2.0.1：Fika 附加元件的安裝、Fika 多人與 Headless、2.0.1 的主要改變（RC210～RC215）、已知問題（多人與 Headless 還沒實機驗證、別的玩家的隊友不沿那位玩家的足跡走）。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. 有用 Fika 時再放 `BotTraversal-1.0.1-SOURCE/FikaSync/bin/Release/netstandard2.1/BotTraversal.FikaSync.dll`；單機不用。
3. server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.1 loaded: V2-RC216-SPT416`；JSONL 的 session header 版本是 `2.0.1`。
2. 其他照 RC215／RC214 的確認項目。

## RC215：Fika 多人學習（有沒有 Headless 都能用）

**這版做了什麼**
- 版本號維持 **2.0.0**（`2.0.0+RC215.SPT416`，標記 `V2-RC215-SPT416`）。server 元件沒有改。
- Fika 裡所有 Bot 都在 host 上跑，所以 link 只有 host 需要：由 host 驗證、發佈，存在 host 自己的 Data。
- 每位玩家在自己的遊戲錄製示範：
  - host 上有玩家（沒有 Headless）：host 的玩家照舊在本機錄製，跟單人遊戲一樣。
  - client：只錄自己的玩家。每完成一個示範，就透過新的附加元件 `BotTraversal.FikaSync.dll` 送給 host。client 上的 BT 不發佈 link、不跑 agent（Bot 都在 host 上）。
  - host 收到後，先用自己的學習稽核，再走同一套匯入、驗證（Bot 身體測試）與發佈把關，跟 host 自己玩家的示範一樣。每位玩家的示範分開計算，各有自己的每局上限（跟本機玩家相同）。
  - 單人遊戲不變。
- Headless：
  - Headless 的 MainPlayer 沒有人在玩：不錄製、不當一般 Bot 範圍的起點、不參加碰撞讓路、不帶隊友。
  - 一般 Bot 的範圍（F12 07c）與 agent 排程改從「最近的玩家」量起：host 的玩家與每位 client 的玩家都算。本機玩家倒下時照 RC214，從倒下的位置量。
- 隊友：只有「本機有人在玩的玩家」的隊友算被帶領。別的玩家的隊友、Headless 的隊友，在 host 上都是一般 Bot（照 F12 07、07b–07d 使用 Link）。
- BT 本體沒有引用 Fika。附加元件透過公開的 `BotTraversal.Api.LearningNetworkBridge`（版本 1）送出與收取，只用 Fika 公開的 modding API（`FikaNetworkManagerCreatedEvent`、`RegisterPacket`、`SendData`），不寫死 Fika 版本，也沒有 Harmony patch。
- 紀錄：
  - `v2.fika.role`：角色（Single／Host／Headless／Client）與 transport。
  - `v2.demo.sent`：client 送出，或沒送出的原因。
  - `v2.demo.remote`：host 拒收的原因（不同地圖、重複、超過上限、看不懂）。
  - `v2.fika.followers`：玩家們的隊友依帶領者分類（`led`／`otherPlayer`／`nobodyPlays`／`leaderDown`）。
  - `v2.fika.summary`：client 這局的總結。
  - `v2.demo.live` 多了 `source`：`local`，或 `p1`、`p2`……（依 host 第一次收到的順序；log 不記 profile id）。
  - session header 的 fika 多了 `isHeadless`、`role`、`transport`；summary 多了 `rc215`；分析報告新增「RC215」一節。
- 還沒做：別的玩家的隊友在 host 上不會沿那位玩家的足跡跟隨（host 要替每位玩家各記一條足跡），目前是一般 Bot。
- 通用規則：不看地圖、位置、物件、Bot 或版本號；沒有新的 SAIN／ORBIT／PIT 掛勾。

**安裝**
1. 每一台（host、每個 client、Headless）：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（DLL 版本仍是 2.0.0）。
2. 有用 Fika 時，每一台再放 `BotTraversal-1.0.1-SOURCE/FikaSync/bin/Release/netstandard2.1/BotTraversal.FikaSync.dll`，跟 `BotTraversal.dll` 放在同一個資料夾。沒裝 Fika 的單人遊戲不用放（放了也只是因為少了 Fika 而不載入）。
3. server 元件沒有改。

**實機要確認的事**
1. BepInEx log 有 `Bot Traversal 2.0.0 loaded: V2-RC215-SPT416`。有 Fika 時還有 `Bot Traversal Fika Sync 2.0.0 loaded (bridge v1)`，進 raid 時有 `[BT] learning transport attached: Fika`。
2. host 上有玩家、加一個 client：client 示範翻越／攀爬／跳下後，client 的 JSONL 有 `v2.demo.sent`（outcome `sent`）；host 的 JSONL 有 `v2.demo.live`（source `p1`）。
3. Headless：Headless 的 JSONL 裡 `v2.fika.role` 是 `Headless`；`v2.fika.followers` 只有 `otherPlayer`、`nobodyPlays` 或 `leaderDown`；沒有 source `local` 的示範。
4. 單人遊戲：行為跟 RC214 一樣，分析報告「RC215」一節的 role 是 `Single`。
5. 分析報告「RC215」一節：client 送出幾個；host 收到、讀了、拒收幾個；依來源分的結果。

## RC214：玩家死亡後 BT 繼續運作；隊友改當一般 Bot

**這版做了什麼**
- 版本號維持 **2.0.0**（`2.0.0+RC214.SPT416`，標記 `V2-RC214-SPT416`）。server 元件沒有改。
- 以前：玩家一死，BT 的 raid 就結束（`worldGone`），所有 agent 重設，所有 Bot 都不能用 Link，隊友停在半路。
- 現在：BT 的 raid 跟著遊戲世界走，世界還在就繼續跑；離開 raid（世界消失）才結束。
- 玩家死亡（leader 不在）時：
  - 隊友不再算「被玩家帶領」，改當一般 Bot：照 F12 07、07b–07d 的規則用 Link（範圍從玩家倒下的位置量）。
  - 正在走 crossing 的隊友先把這一步走完，再換成一般 Bot 的 agent；沒在走的直接換。
  - 沿足跡走、移動中靠近、碰撞讓路、pass-through、跟隨快照都停止。
  - 錄製暫停；死亡當下還沒錄完的動作丟掉（倒下不是要學的動作）。
- 紀錄：`v2.leader`（down／up、當時隊友數）、`v2.leader.follower`（每個隊友是先走完或直接換）、summary `rc214`；分析報告新增「RC214」一節。
- 通用規則：不看地圖、位置、物件、Bot 或版本號；沒有新的 SAIN／ORBIT／PIT 掛勾。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（DLL 版本仍是 2.0.0）。server 元件這版沒有改。

**實機要確認的事**
1. BepInEx log 顯示 `Bot Traversal 2.0.0 loaded: V2-RC214-SPT416`。
2. 帶隊友玩到死亡：JSONL 有 `v2.leader` state `down`，之後不再有 `diagnosticStop worldGone`，要到離開 raid 才結束。
3. 分析報告「RC214」一節：列出交出去的隊友（finish／end）、死亡後的 crossing（標 follower 的是原本的隊友）與結果。
4. 死亡後觀戰時，隊友遇到學過的位置照樣會翻越、攀爬、跳下。
5. 順便驗收 RC213：Tagilla 那段 gap 的「RC213」一節。

## RC213：gap 那一步從測試過的起點、沿測試過的線走；站著跨過窄縫，接近窗台才蹲下

**這版做了什麼**
- 版本號維持 **2.0.0**（`2.0.0+RC213.SPT416`，標記 `V2-RC213-SPT416`）。server 元件沒有改。
- 你這局（bigmap 20261201-130037，RC212，F12 測試 Bot）：RC212 的 chain 有用上，`#317 Climb → 水管上走一段 → #318 DropDown`、`#329 → … → #318` 都有 Bot 走。但 Climb #317 後面那段 gap（`#800000010`）8 次裡有 5 次卡住，最後被傳送；另一條 chain 的 gap（`#800000012`）5 次都成功。
- 卡住的原因（從 log 比對）：
  1. gap 那一步沒有走「測試過的那條線」。直線的 gap 沒有自己的 lane，所以 Walk 從 Climb 結束時身體所在的位置，直接走直線到終點。Climb 結束的位置比 gap 測試的起點短了 0.5 m、低了 0.3 m、偏了 0.25 m，走的是沒人測試過的另一條線，正好掉進兩根水管間的縫，前面是一個 0.3 m 高的面。卡住的身體都停在同一點（走了約 1.2 m，比水管頂低 0.2 m）。從測試線上起步的那幾次都成功。
  2. 整段 gap 從起點就蹲著走。蹲下時走得慢，跨縫時容易陷進去。隊友是站著跨過縫，接近窗台才蹲（RC195 的規則），所以一次就過。
- 修正（通用規則）：
  - gap 那一步一律沿「測試過的線」走：lane = 身體位置 → 測試線（起點、彎路點、終點）→ 落腳點。測試線的起點是一道門檻（gate）：身體要先走到那一點（0.3 m 內），才轉上測試線，不管轉角多小（`LanePolicy.GateStart`、`LegChainPolicy.WalkLine`）。身體已經站在起點或已經在線上時不加 gate。
  - 需要蹲的 gap：host 記下測試線上「站著第一次會撞到」的那一點（`LegChainPolicy.CrouchFromIndex`）。Walk 在那一點前 0.3 m 才蹲下（停一下等蹲好，約 0.2 秒），之前站著走，跨縫照你的走法。蹲下後照舊整段保持。
  - 其他 Walk link 不變。
  - 紀錄：`v2.agent.crossing` 的 lane 多 `startGate`、`crouchArc`；`v2.agent.pose` 的 hold 多 `crouchAlong`（在 lane 上第幾公尺蹲下）；chain 的 `crouchDetail` 多「from x m」；summary `rc213`；分析報告新增「RC213」一節，列出每次 gap 的起步、gate、在哪裡蹲下、失敗位置與結果。
- 通用規則：不看地圖、位置、物件、Bot 或版本號；沒有新的 SAIN／ORBIT／PIT 掛勾。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（DLL 版本仍是 2.0.0）。server 元件這版沒有改。

**實機要確認的事**
1. BepInEx log 顯示 `Bot Traversal 2.0.0 loaded: V2-RC213-SPT416`；分析報告有「RC213」一節。
2. 「RC213」一節裡 `#800000010` 的每次起步都是 `start gate True`（lane 3 點以上），`crouch arc` 有數字；蹲下的位置（`down at x m`）在縫之後、接近窗台。
3. 看 Tagilla 爬上 #317 之後先走回水管上的起點、站著跨過縫、接近窗台才蹲下跳進去；「Walk-gap results」裡 `failed teleport:noProgress` 應該很少或沒有。
4. 如果還是卡住：把 log 給我。「Walk-gap failures」會寫卡在第幾公尺、身體位置、爬升次數。
5. 隊友照舊沿你的足跡走，行為沒有變。

## RC212：gap 測試用角色真正站立與碰撞的層；gap 兩端是你站過的點，算有地面

**這版做了什麼**
- 版本號維持 **2.0.0**（`2.0.0+RC212.SPT416`，標記 `V2-RC212-SPT416`）。server 元件沒有改。
- 你這局（bigmap 20261201-120243，RC211，F12 測試 Bot），RC211 新加的 `link.gapTest` 記下了失敗的位置：
  - `#330 -> #318`：直線在 1.48 m 撞到窗戶玻璃的子彈碰撞體（`Window_glass_block_chunk_01_BALLISTIC_glass`），彎路試了 4 個點都沒過。
  - `#317 -> #318`、`#329 -> #318`：都是 `noGround`，失敗在最後一點，也就是窗台上你蹲下的那一點（#318 的起點）。
  - 所以不管怎麼彎，終點都「找不到地面」，chain 建不起來；測試 Bot 一樣沒有路可走。
- 原因：gap 測試的射線用的是「子彈」碰撞層（high-poly collider + 地形）。角色實際站立與被擋住的是另一組碰撞層（遊戲自己為玩家設的碰撞層）。窗台在子彈層上不一定有面，窗戶玻璃在子彈層上卻有一塊。
- 修正：
  - 找地面：子彈層「或」玩家碰撞層，任一層有地面就算。
  - 檢查身體：用玩家碰撞層（遊戲沒給時才用子彈層）。兩組都是執行時從遊戲讀，不寫死任何層的編號或名稱。
  - gap 的兩端（紀錄的落點、彎路經過的點）都是你實際站過的位置：射線在那裡找不到地面時，也算有地面（你站過就是證據）。中間各點照舊要有地面，窄縫照舊最多 0.6 m。
  - 蹲下判斷（chain 的 Walk／Drop 段）也改用玩家碰撞層。
  - 紀錄：`link.legChains` 多 `gapMasks`（地面與身體用了哪些層）；`link.gapTest` 多 `endsStood`（靠「站過的端點」才過）；撞到的物件後面加 `@層名`；summary `rc212`；分析報告新增「RC212」一節，列出 island 頂上 chain 的結果與 Bot 有沒有走。
- 通用規則：不看地圖、位置、物件、Bot 或版本號；沒有新的 SAIN／ORBIT／PIT 掛勾。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（DLL 版本仍是 2.0.0）。server 元件這版沒有改。

**實機要確認的事**
1. BepInEx log 顯示 `Bot Traversal 2.0.0 loaded: V2-RC212-SPT416`；分析報告有「RC212」一節，列出地面層與身體層。
2. 「RC211」一節裡 `#330 -> #318` 應該是 `walkable` 或 `bent`；「RC212」一節的 island 頂上 chain 有一條 `legs:WalkThrough+DropDown`，結果是 `published`。
3. 把測試 Bot 的目標放在房間裡，看它會不會爬 #330、沿水管走過去、蹲下跳進窗台；「RC212」一節會列出 Bot 走了哪條 chain。
4. 如果還是失敗：把 log 給我。`link.gapTest` 會寫失敗在第幾公尺、撞到哪個物件與它的層；chain 若建出來但沒發佈，「RC212」一節會寫原因。
5. 隊友照舊沿你的足跡走，行為沒有變。

## RC211：gap 測試站在實際地面上、跨得過窄縫、沿你站過的點彎過去；第一段已發佈時 chain 從頂上開始；每次測試都記錄

**這版做了什麼**
- 版本號維持 **2.0.0**（`2.0.0+RC211.SPT416`，標記 `V2-RC211-SPT416`）。server 元件沒有改。
- 你這局（bigmap 20261201-113546，RC210，F12 測試 Bot）：
  - 水管 Climb #330 有發佈，一隻 Tagilla 也爬上去了（166.8 s）。
  - 但 #330 終點到窗台 DropDown #318 起點那 2.6 m 的 gap 測試沒過，所以沒有 chain：`gaps` 測了 17 段，可走 7、身體被擋 6、腳下沒地面 4。RC210 沒有記哪一段、在哪一點失敗。
  - 那隻 Tagilla 之後困在水管頂上（那塊 NavMesh 只有 #330 這條路上去，沒有路下來），站 6 秒後被測試工具傳送進房間。
  - RC195 的紀錄：水管跟窗台之間有一道 0.15 - 0.3 m 的縫，你是沿著一條線跨過去的。RC210 的直線測試每 0.25 m 往下找地面，掉進縫裡就算「腳下沒地面」；身體也是放在直線的高度，不是實際地面上。
- 修正：
  - 每一點先找腳下的地面，身體站在那個地面上檢查。
  - 兩邊都有地面時，最多 **0.6 m** 的縫算跨得過去（`stride`）。起點與終點本身一定要有地面。
  - 直線不乾淨（要跨縫或過不去）時，改沿你站過的點彎過去：其他紀錄的起點、終點（像窗台前那一小步 #325 的起點）。高低差 0.6 m 內、最多多走 1 m。不用跨縫的路線優先，再來是比較短的。gap 那一段照這條線走。
  - 第一段（像 #330）本身已經是發佈的 link 時，chain 改成從它的終點（水管頂上）開始：gap + #318。一般 Bot 先走 #330 上去，再接這條；已經站在頂上的 Bot 也有路下去。第一段沒有單獨發佈時，照 RC210 從地面開始整條。
  - 每一次 gap 測試都寫 `link.gapTest`（前後兩段的編號、結果、失敗在第幾公尺、身體撞到什麼、彎過去的點、跨過的縫），一局最多 60 筆。
- 通用規則：不看地圖、位置、物件、Bot 或版本號；只用遊戲自己的碰撞與 NavMesh，沒有新的 SAIN／ORBIT／PIT 掛勾。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（DLL 版本仍是 2.0.0）。server 元件這版沒有改。

**實機要確認的事**
1. BepInEx log 顯示 `Bot Traversal 2.0.0 loaded: V2-RC211-SPT416`；分析報告有「RC211」一節。
2. 「RC211」一節裡找 `#330 -> #318`（或 `#317 -> #318`）那一行：
   - `walkable` 或 `bent`：chain 建出來了，應該有一條 `tail` 的 `legs:WalkThrough+DropDown`。把測試 Bot 的目標放在房間裡，看它會不會爬 #330、沿水管走過去、蹲下跳進窗台。
   - 還是 `bodyBlocked`／`noGround`：把這份 log 給我，那一行會寫失敗在第幾公尺、撞到哪個物件，下一版照那個修。
3. 隊友照舊沿你的足跡走，行為沒有變。

## RC210：Climb 上去、在上面走幾步、再跳下，接成一條給一般 Bot 走的 link；那一段太矮時蹲著走

**這版做了什麼**
- 版本號維持 **2.0.0**（`2.0.0+RC210.SPT416`，標記 `V2-RC210-SPT416`）。server 元件沒有改。
- 你這局（bigmap 20261201-104641，F12 測試 Bot）爬上水管（Climb #330），沿著水管走 2.6 m，再從窗台蹲下跳進去（DropDown #318，30 次示範）。隊友照你的足跡走得過去，但一般 Bot／測試 Bot 一直繞遠路，原因：
  - #318 的起點不在 NavMesh 上（`entryOffNavMesh`），自己不能發佈成 link。
  - 能把它串起來的 leg chain 有兩個條件都不符合：每一段要在前一段終點 1 m 內開始（這裡差 2.6 m），第一段要結束在 NavMesh 外（#330 的終點落在水管上一小塊 NavMesh 上）。
- 修正：
  - leg chain 兩段之間可以有一段**最多 3 m、高低差 0.6 m 內**的走路（gap leg）。發佈前沿直線每 0.25 m 檢查一次：站著或蹲著的身體過得去，腳下 0.6 m 內有地面，才接起來。
  - 第一段可以結束在 NavMesh 上，只要下一段從 NavMesh 外開始（island）。這一段本來就是自己的 link，照樣單獨發佈、保留自己的起點與落地點。
  - 有 gap 的 chain 裡，Walk 與 Drop 那幾段在「站著會撞到、蹲著過得去」的地方標成蹲姿，一般 Bot 走那一段時蹲下。
  - 已經能直接接上的照舊優先；往回走的、太遠的、自己被擋（失敗太多、試用失敗兩次）的那一段不會被接上。
- 隊友能走、一般 Bot 不會走的 link（本局的分類）：
  - **這版會接起來的**：起點或終點不在 NavMesh 上、但前後各有一段 link、中間只隔幾步路的記錄（像這次的水管 + 窗台）。
  - **刻意不給一般 Bot 的**：NavMesh 本來就走得通的（`nativeAlreadyConnected`、學習稽核判定平地就能走）；已發佈的 link 本來就接通的 chain（`linksAlreadyConnect`）；失敗率太高、試用失敗兩次、從沒成功過、被隔離的。這些給一般 Bot 只會讓它們走更慢或卡住。
  - **還是接不起來的**：前後沒有任何一段 link 可以接、站立點或落地點本身就站不住（`stagingBlocked`／`settleBlocked`）的單獨記錄。隊友是沿你的足跡走，所以走得過去；一般 Bot 只能走 NavMesh 上的 link。
- 診斷：`link.legChains` 多了 `gaps`（測了幾段、幾段可走、幾段被身體擋住、幾段腳下沒地面、幾條有 gap、幾條 island、幾段蹲姿）；每條 chain 標 `island` 與 `crouchLegs`；summary 新增 `rc210`（含一般 Bot 走過的 gap 段數 `gapLegsCrossed`）；分析報告新增「RC210」一節。
- 通用規則：不看地圖、位置、物件、Bot 或版本號；只用遊戲自己的碰撞與 NavMesh 查詢，沒有新的 SAIN／ORBIT／PIT 掛勾。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（DLL 版本仍是 2.0.0）。server 元件這版沒有改。

**實機要確認的事**
1. BepInEx log 顯示 `Bot Traversal 2.0.0 loaded: V2-RC210-SPT416`；分析報告有「RC210」一節。
2. 同一處（水管 + 窗台）：`link.legChains` 的 `gaps.walkable` 有數字，有一條 `legs:Climb+WalkThrough+DropDown` 被發佈；F12 測試 Bot 把目標放在房間裡時，會爬水管、走過去、蹲下跳進窗台，不再繞遠路。
3. `gapLegsCrossed` 有數字；走 gap 那一段時沒有卡住或掉下水管（掉下來的話看 `gaps.noGround`／`bodyBlocked`）。
4. 隊友照舊沿你的足跡走，行為沒有變。

## RC209：版本 2.0.0；已經走得通的跳下再爬上不再另外發佈；跳到 NavMesh 外的中途點時下一個隊友先等；失敗後不再繞遠路；追你的隊友不再互相讓路；工廠隊友身邊的門保持開著、關著的門會打開

**這版做了什麼**
- 版本號升到 **2.0.0**（`2.0.0+RC209.SPT416`，標記 `V2-RC209-SPT416`）。server 元件沒有改，仍是 1.0.1。
- Interchange 隊友執行跨越後沒跟上、往回走、繞遠路：問題出在一條當局合成的「跳下再爬上」（leg chain #700007：DropDown #46 跳到一個不在 NavMesh 上的貨車平台，再 Climb #43 爬上去）。它接起來的兩點，已發佈的 link（#50）本來就走得通。隊友一個接一個跳到平台上；其中一個為了讓出下一段的通道，被安排「退後」到平台旁 0.66 m 低的凹處，從那裡平常的路要繞 194 m；之後重試走進台階，再改走 194 m 的遠路。修正如下：
  - 當局合成的 leg chain 在發佈前，先用已發佈的 link 算一次兩端之間的路；路長不超過直線的 1.25 倍加 1 m，就不發佈（`linksAlreadyConnect`）。
  - leg chain 的前一段結束在 NavMesh 外時，這一段的通道會替這個隊友保留到它繼續下一段、chain 結束或 8 秒過去；下一個隊友在入口等，不會跟著跳上去。
  - 身體不在 NavMesh 上時不再「退後讓路」，原地等。
  - 身體站在一個走不上去的起點下方（高 0.4 m 以上、2.5 m 內）時，不再重試同一條、不再走回起點；附近有短路線就沿短路線走，沒有就直接走最後一步。PIT 隊友的最後一步傳送，在起點不在 NavMesh 上時傳到終點那一端。
- Interchange 615 - 627 s：兩個隊友在 12 - 16 m 外追趕走得很慢的你，7 秒內互相讓路 4 次，最後都被傳送。現在兩個都離你 8 m 以上、都朝你走（60° 內）的隊友碰到彼此時，一起繼續走，不管你走多慢。
- 工廠隊友卡住、走得很慢、亂傳送：
  - 追你的跟隨在隊友跳起來的瞬間被判成「不符合條件」，結束後又重新開始，一直切換。現在判斷條件時不看是否著地；在空中時維持原本的狀態、不強制重算。
  - 在 PIT 自己的跟隨下，門是 EFT 的開門程式在處理：它會關上路上開著的門，靠近門時把隊友的速度壓到 0.5 m/s，下一個隊友又得再開一次（Knight 在門前來回 8 秒後被傳送）。現在隊友身邊 4 m 內開著的門，每 5 秒標記一次「Bot 剛開過」（EFT 自己的 15 秒不關門規則），整隊經過時門保持開著。
  - Ghost 在一扇關著、可以開的門前站了 20 秒，EFT 一直沒有開門，看門狗第一階段沒事可做、第二階段就傳送。現在看門狗第一階段會用 EFT 自己的開門動作（`BotDoorOpener.Interact(door, Open)`）打開這扇門（門要關著、可以操作、沒在開、離開門點 2.5 m 內）。
- 學到的資料：沒有壞掉的紀錄。失敗兩次的 DropDown 沒有被發佈。問題出在當局把 link 組成 chain 的方式，不在存檔的資料。
- 診斷：跟隨快照多記門是否可操作、`nearDoor`、mover 狀態；`follow.movingLeader.end` 在不符合條件時記原因；summary 新增 `rc209`。
- 通用規則，不看地圖、位置、物件、Bot 或版本號；門的部分只讀 EFT 自己的開門程式，不寫死 SAIN／PIT 的版本。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`（資料夾名稱沒改，DLL 版本是 2.0.0）。server 元件這版沒有改。

**實機要確認的事**
1. BepInEx log 顯示 `Bot Traversal 2.0.0 loaded: V2-RC209-SPT416`；分析報告開頭是 2.0.0+RC209.SPT416，有「RC209」一節。
2. Interchange 同一處：`chainsAlreadyJoined` 有數字時，隊友不再跳到平台上，直接走已發佈的 link；沒有隊友退到凹處，也沒有 194 m 的遠路。
3. 有 `middleHold` 時，下一個隊友在入口等，前一個繼續下一段之後才跳。
4. 隊友追趕走得慢的你時不再互相讓路、不被傳送。
5. 工廠：隊友經過門時不再把門關上、不再在門前慢慢走；`doorsKeptOpen` 有數字。卡在關著的門前時，看門狗先開門（`v2.follow.doorAssist`），不直接傳送。
6. 跳躍時追趕不再中斷又開始（`airborneHolds` 有數字，`follow.movingLeader.end` 少很多）。

## RC208：沒有落差的跳下走到對面就算完成；追著你跑的隊友不再互相讓路；路線重算放慢；英文 API 文件

**這版做了什麼**
- Interchange 試用的 DropDown 失敗兩次、傳送一次：這條 link 的入口懸在 NavMesh 上方 0.66 m，起點被放到下層、和落點同一層（都在 y 27.11），隊友走到對面也等不到「掉下去」，被判成沒有前進／掉得不夠。現在起點和落點的高度差不到 0.14 m（沒有東西可掉）時，走到對側（58 % 以後）、站在落點那一層、在落地範圍內就算完成。真的有落差的跳下規則不變。
- Interchange 你衝刺時 Ghost 被甩到 27 m 外而傳送：8 秒內它為同樣在跑的隊友讓路 4 次，每次都先停下。現在兩個隊友往同一個方向（60° 內）追著正在離開的你（至少 1 m/s、至少 3 m 遠）時，碰到彼此不再讓路，各自繼續跑。站著的隊友、迎面來的、你走得慢、你就在旁邊或你往回走時，照舊讓路。
- factory 你跑下樓時兩名隊友留在二樓被傳送：你跑得快時，BT 每 0.45 秒就要 PIT 重算一次追你的路線，每次重算隊友都停約 0.2 秒、再轉向新路線，原地打轉（3 秒轉 479°）。現在目標過時的路線最快 1.5 秒才重算一次（原本 0.5 秒）；沒有路線、或 PIT 自己的節奏到了，仍然立刻重算。
- 診斷：`animatorFrozen` 只看畫面上看得到的 Bot（至少看到 0.5 秒、其中超過四分之一的時間動畫不動）。畫面外的 Bot 本來就會被 EFT 降低動畫更新，之前三局有 55 - 85 % 的視窗被誤標成 animatorFrozen，蓋掉了打轉之類的真正訊號。
- 新增英文版的 API 說明 `docs/Api-ForModAuthors_en.md`。
- RC207 的 commit 誤把 `QA/CorridorIntegrity/Mutants/` 的 906 個 QA 產物加進版本控制；這版把它們移出版本控制（檔案留在硬碟上），並加進 `.gitignore`。
- 通用規則，不看地圖、位置、物件或 Bot。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。server 元件這版沒有改。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC208.SPT416，有「RC208」一節。
2. 你衝刺或跑下樓梯時，隊友不再停下讓路、不再原地打轉；看門狗的傳送比 RC207 少。`chaseContactsSkipped` 有數字。
3. 起點已經在下層的跳下：Drop results 裡 `level` 有數字時，那幾次是走到對面完成的，沒有失敗或傳送。
4. `animatorFrozen` 的視窗比 RC207 少很多；有的話是畫面上看得到的。

## RC207：下雙木板時隊友不再往回走幾步；小門的短跳記成門的 WalkThrough

**這版做了什麼**
- 雙木板第一次往下：你從上層跑下木板（記成一段臨時 DropDown，落點在斜坡中間），隊友沒有離地、一路沿斜坡走到木板底，正好是你 0.6 s 後跑過的地方。舊規則看它比落點低 2 m、又不在 NavMesh 上，判成 landingInvalid，把每個隊友送回 2.5 m 上面的落點再走下來。現在落在你這一步之後自己走過的足跡上（0.6 m 內、上下 0.5 / 0.4 m、12 m 足跡內、你下一個示範之前）就算落地完成，游標直接從那個足跡繼續。
- 小門撞牆：你穿過小門時是往前低 0.11 m 跳了 1 m，先被配成同一位置一條匯入的（沒有發佈的）DropDown，隊友的臨時 Drop 直線斜著穿過門口，撞到門旁的牆。現在落地很短、plain NavMesh 又走不過去時，先問已發佈的 WalkThrough，配到就記成那條 link 的跨越；終點可以在 link 出口之後（出口方向的走路半徑內），起點或終點在 link 中間仍然不算。
- 通用規則，不看地圖、位置、物件或 Bot。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。server 元件這版沒有改。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC207.SPT416，有「RC207」一節。
2. 雙木板往下：隊友不再往回走；`walkedOn` 有數字、Drop 的 `landingInvalid` 是 0 或很少。
3. 小門：隊友走門的 WalkThrough，不再撞牆或被傳送；`knownHops` 有數字時看一下是在哪裡。

## RC206：追趕不再越過你還在走的那一步、已知 link 旁邊走一步不再當成跨越；F12 預設改成一般遊玩用

**這版做了什麼**
- 小門繞遠路：隊友在你正要穿過小門時做了「追趕」，把你的足跡一路標成已走過，0.1 秒後才記下的「穿過小門」和「門後跳下」就沒有人要跟，它只好走 plain NavMesh 繞了 220 m。現在追趕不會越過你還在進行中的那一步，那一步記下後照樣要跟。
- 崎嶇 WalkThrough 繞遠路：你在 link 出口那一側走了 1 m，被當成跨越了這條 link，隊友被派去 link 起點（直線 7.6 m，NavMesh 要繞 100 m）。現在 plain NavMesh 本來就走得到的那一步不算跨越（蹲姿 link 例外）；另外要繞遠路才到得了的起點也當成搆不到，改沿你的足跡走過去或直接追。
- F12 預設改成一般遊玩用：02 友軍互相穿透 **關**（09 碰撞讓位才會作用）、07 **AllNonPit**（所有 Bot 都用學到的 link）、07b 戰鬥中使用 link **開**。Test Tools 全部預設關閉（原本就是）。
- 通用規則，不看地圖、位置、物件或 Bot。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。server 元件這版沒有改。
2. **新預設只套用在新的設定檔。** 已經有 Bot Traversal 設定檔的話，F12 裡的值會保留你原本的。要用新預設：在 F12 把 02 改成關、07 改成 AllNonPit、07b 改成開；或關閉遊戲後刪掉 `BepInEx/config` 裡 Bot Traversal 的 .cfg 讓它重建。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC206.SPT416，有「RC206 Chases held before a crossing in progress」一節。
2. 小門與崎嶇 WalkThrough：隊友不再繞遠路；`heldOpen`、`knownWalkedPlain`、`stagingDetours` 有數字時看一下是在哪裡。
3. 02 關閉後，隊友在門口與窄路會排隊與讓路；被你撞到的閒置隊友會讓開。

## RC205：F12 改寫給一般玩家、測試工具改為進階設定、新增「抑制所有 Bot 生成」

**這版做了什麼**
- 你問的試用 link（bigmap 斜坡那條 DropDown）：失敗當下就撤下，下一局因為累計失敗 2 次（`trialFailedTwice`）不再發佈，Bot 不會再選它。
- F12：所有說明改寫成一般玩家看得懂的句子；「Bot Traversal Test Tools」整段和開發用的選項（04、05、08、12）只有勾選 ConfigurationManager 的「Advanced settings」才看得到。設定值不會重置。
- 新增 F12 Test Tools「01b 抑制所有Bot生成」：開啟後 raid 不生成任何 Bot（Scav、PMC、Boss、波次、其他生成模組），F12 測試 Bot 和 PIT 隊友照常。要在選單裡開，進 raid 前生效；已經生成的 Bot 不會消失。
- 釋出清理：移除對其他模組非公開版本的所有參照（程式、註解、log 欄位、QA 證據、文件、資料夾）。

**安裝**
1. 客戶端：`BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll`。
2. **server 元件這版也要更新**：把 `BotTraversalServer/dist/BotTraversalServer` 整個資料夾複製到 `SPT_Runtime/user/mods/`，重新啟動 SPT server。啟動時 server log 會有 `Spawn suppression ready: /bottraversal/spawns/suppress (1 generation call(s) hooked)`。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC205.SPT416；header 有一行 `Suppress All Bot Spawns: setting ..., server ..., generation calls hooked 1`。
2. F12：沒勾 Advanced settings 時看不到 Test Tools 與 04 / 05 / 08 / 12；勾了才出現。
3. 01b 開啟、在選單等幾秒再進 raid：地圖上沒有一般 Bot；測試 Bot（小鍵盤 7）與 PIT 隊友照常出現。關閉後下一局恢復。
4. 注意：先前的 git commit 仍有被移除的內容；公開原始碼時請用不含 `.git` 的匯出或新的 repository。

## RC204：從 lane 掉到下層時不再退後重來，備用連結只用同一層的，搆不到的步驟改從前一步走過去

**這版做了什麼**
- 立交橋「執行到一半退後重新執行」：隊友從 Jump 直接接折返的 Walk 時滑出窄邊，掉到下面。現在一著地就判定「掉出 lane」，從所在的那層繼續走（路短的話），否則立刻 teleport 到你走的那一側，不再走回上面的起點。
- 「排隊的隊友直接繞遠路」：備用連結（包括 Jump 的替代連結）的起點在上一層、要繞 190 m 時，不再選它。
- 游標跳過剛記下的那一步時，被欠的下一步搆不到，就先走通往它的那一步，不再繞 188 m。
- 通用規則，不看地圖、位置、物件或 Bot。

**預期**
- 這三種情況不會再退後重來或繞 190 m；但掉下去而你在另一側時，仍會 teleport（只是立刻決定）。滑出窄邊本身這版沒處理。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC204.SPT416。
2. RC204 一節：Walk falls off the lane、alternates 接近卡住（應該是 0）、steps before。
3. 驗收：Interchange 加上另一張地圖（Sandbox / 中心區也可以），各 5 分鐘以上。

## RC203：在站著的你身旁停下不算煞車，往上爬的 Walk 不再被當成卡住

**這版做了什麼**
- factory 那兩次「煞車」：隊友過完 Vault 後，在站著的你身旁停下。這是正常的跟隨，不再算交棒煞車（行為不變，只改量法）。
- 蹲著爬上台階的 WalkThrough：身體在往上爬時也算有進展，不會 1.5 秒就判定卡住。
- 同一處的連續失敗（Jump 失敗後換 Vault，再重試兩次）算一次，不算四次；每一步的次數另列參考。
- Jump 起跳區間在一個 tick 內被跳過時會記錄，下一局才能判斷原因。
- 通用規則，不看地圖、位置、物件或 Bot。

**預期**
- 用新量法重算：bigmap 與 factory 這兩局會達標；Interchange 的那次失敗是真的，要看實機。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC203.SPT416。
2. RC203 一節：brakes left、Walk climb progress、Walk noProgress stalls、takeoffSkipped。
3. 驗收：不用 Sandbox。請跑 Interchange 與另一張一般地圖，各 5 分鐘以上。

## RC202：跨越後你還在走時，隊友不再原地停一下

**這版做了什麼**
- 隊友過完 link 交還給 PIT 時，如果你在 4 – 5 m 而且還在走，它會接著走一小段（到你前方 2.5 m），不再先停下來。
- 4 m 以內、你站著、或在戰鬥中，照舊停下。導航網格走不到你那裡時也照舊停下。
- 分析器新增「RC202」一節。
- 通用規則，不看地圖、位置、物件或 Bot。

**預期**
- 上一局三次煞車，只有一次符合這個條件（另外兩次：一次你正在爬上去、一次你在 3.4 m）。所以這個指標會改善，但不一定一局就降到 5 % 以下。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC202.SPT416。
2. RC202 一節：「4 - 5 m away and moving」大多是 Route。
3. 驗收：不用 Sandbox。請跑 Interchange 與另一張一般地圖，各 5 分鐘以上。

## RC201：反方向走過一條很短的已知 link，不再被當成那條 link；不動只算離你超過跟隨距離的

**你這一局（RC200，Interchange 16.2 分鐘，1 隻隊友 Ghost）**
- 跨越 21 次、1 次失敗（第 2 次就過了）、1 次自動傳送，就是你說的那次。
- 真正的原因：你先從上層走下一條很短（0.69 m）的已知 WalkThrough，它只記了往上的方向。比對時只看兩端距離，這條太短，兩端對調也算對上，所以 Ghost 被當成要「往上」走它：先被帶下去，又走回上層。回到上層後，下一個跳下點它走不到，最後被傳送。
- 上一局（RC200 修的那次）其實也是同一條 link、同一個原因。

**這版做了什麼**
- 比對已知 link 時會看方向：兩端對調更吻合，就不是同一個跨越。Ghost 會照你走的方向走，反方向也會記成一條新的。
- 驗收矩陣的不動，只算 Bot 離你超過跟隨距離（5 m）的時候。這一局重算是 1.1 %（達標，目標 3 %）。
- 分析器新增「RC201」一節。
- 通用規則，不看地圖、位置、物件或 Bot。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC201.SPT416。
2. RC201 一節：「taken by the trail as that link, the other way」是 0。
3. 在 Interchange 同樣的地方，Ghost 第一次就跟著下來。
4. 驗收：不用 Sandbox。請跑 Interchange 與另一張一般地圖，各 5 分鐘以上。

## RC200：走不到的下一步，沿著你走過的路走過去，不再改成追你

**你這三局（RC199，1 隻隊友 Ghost）**
- 兩局 bigmap（8.2 + 10.2 分鐘）：跨越 34 次，0 失敗、0 自動傳送，驗收全部達標。
- Interchange（12.8 分鐘）：跨越 17 次、0 失敗，但有 1 次自動傳送，就是你說的那次。
- 那次的原因：你從平台跑下一段碎石斜坡、再從尾端跳下。這段斜坡在導航網格上和上面不相連，Ghost 判斷走不到跳下點，就改成「直接追你」；但追的路線只能走到斷開的邊緣，它就停在那裡，8 秒後被傳送。

**這版做了什麼**
- 下一步的起點走不到時，Ghost 會沿著你剛剛走過的路（你的足跡）走過去：從最近一個它走得到的足跡開始，一路走到跳下點，再接著跳下。
- 每一步只試一次；找不到走得到的足跡才照舊追你。
- 分析器新增「RC200」一節。
- 通用規則，不看地圖、位置、物件或 Bot。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC200.SPT416。
2. RC200 一節：「followed by a watchdog teleport ... within 20 s」是 0。
3. 在 Interchange 同樣的地方（跑下斜坡再跳下），Ghost 會跟著下來。
4. 驗收：不用 Sandbox。請跑 Interchange 與另一張一般地圖，各 5 分鐘以上。

## RC199：跳下後停在終點前就算落地完成、「已經在 Drop 裡」要在 Drop 自己的路線上

**你這局（Interchange，raid 20261126-220839，RC198，4 隻隊友，6.2 分鐘）**
- 跨越 52 次，失敗 4 次（7.69 %），四次全部在同一條「走過貨箱頂再跳下」的臨時 Drop。其他指標都達標。
- 三隻隊友跳下後落在對面，但離終點還差半公尺就被東西擋住；身體一直往前頂，系統一直等不到「站穩」，每次都等滿 5 秒才結束，被算成失敗。
- Chris 在貨箱旁邊的地面等，系統誤以為它「已經在 Drop 裡」，直接從那裡開始，走不到貨箱另一邊，最後被傳送。
- RC198 的兩個修正這局都正常（前進被送回 0 次）。

**這版做了什麼**
- 跳下後已經落在後半段，1.2 秒沒有再前進、高度也對，就當作落地完成，不再等「站穩」。
- 「已經在 Drop 裡」要離 Drop 自己的路線 0.6 m 以內，在旁邊地面等的不算，會照常先走到起點。
- 分析器新增「RC199」一節。
- 通用規則，不看地圖、位置、物件或 Bot。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC199.SPT416。
2. RC199 一節：「Drop executeTimeouts after a landing on the far side」是 0。
3. 驗收矩陣的嘗試失敗率在 2 % 以下。
4. 驗收：Sandbox 是藏身處，不用它。請跑 Interchange 與另一張一般地圖（例如 Customs），各 5 分鐘以上，其中一局地圖上有一般 Bot。

## RC198：前進要等前面每一隻都過去、短的 link 到出口就算、測試 Bot 在 link 上時目標先等

這版根據兩局 Interchange 做（RC197）：raid 20261125-225250（4 隻 PIT 隊友，2.4 分鐘）、raid 20261125-225756（沒有 PIT，8 隻測試 Bot，5 分鐘）。

**分析結果**
- PIT 局：跨越 36 次全部成功，傳送 0、卡住 0，驗收矩陣全部達標。
- 但 RC197 的「排第一的先往前站」有一個問題：它只看正在過的那一隻，沒有看剛輪到、還在走過去的那一隻。結果等的隊友站到別人要走的路上，被趕回去，又把順序讓掉（整局 4 次，Ghost 等了 6 秒）。
- 蹲著過的短走道（1.42 m）從來沒有往前站：前一隻很快就到出口，系統沒把出口那隻算進去，後面的人每次都從 2～3 m 外蹲著走過來，Ghost 等了 11 秒。
- 沒有 PIT 的局：唯一一次失敗是 F12 重新下目標時，有一隻測試 Bot 正站在貨車頂上，遊戲把它移到 74 m 外，那次 Climb 被算成失敗。是測試工具造成的。

**這版做了什麼**
- 往前站之前，看這條線上每一隻正在過或剛輪到的隊友；有一隻還在走過去，就先不動。
- 前一隻已經到出口，也算過去了；短的走道只要到盡頭就可以往前站。
- 測試 Bot 正在 link 上（翻越、攀爬、跳下、走過）時，F12 的新目標先保留，等它過完再送出（最多 15 秒）。
- 分析器新增「RC198」一節。
- 通用規則，不看地圖、位置、物件或 Bot。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC198.SPT416。
2. RC198 一節：「Move-ups sent back out of the lead-in」是 0；RC197 一節的「Moved up」在短的走道也有次數。
3. 同樣的地方（貨箱上的蹲姿走道）隊友排隊比這局順，不會站到別人的路上又走回去。
4. 測試 Bot 正在過 link 時按 F12 下目標：它先過完再走，「Failures within 2 s of a teleport」是 0。
5. 驗收矩陣：建議跑一局 3 分鐘以上的 PIT 局（Interchange 或 Sandbox），再跑一局地圖上有一般 Bot 的局。

## RC197：排第一的隊友先走到起點後面等，驗收矩陣用文件裡的指標

這版根據 raid 20261125-220446 做：bigmap，6.9 分鐘，RC196。你說測試沒有問題。

**分析結果**
- 跨越 128 次全部成功；自動傳送 0、卡住 0、外洩 0；RC196 的最後傳送 0、從起點重走 0。
- 驗收矩陣有 3 項沒達標，但都是量法：排隊總等待包含前面每一隻的跨越（一次只能一隻）；「玩家移動時隊友不動」把排隊和跨越的秒數也算進去（排除後最差 1.7 %）；沒有嘗試的失敗只有 1 次，但這局不到 10 分鐘被放大。
- 排隊真正可以省的是：輪到之後才從等待點走進去，每次中位數約 0.5 秒，整局 29 秒。

**這版做了什麼**
- 排第一的隊友，前面的隊友走路或跳下、已經過起點 1.2 m 時，先走到起點前 0.5 m 等。輪到時幾乎不用再走。翻越、攀爬、跳躍保留助跑，不變。
- 那個點要在一般 NavMesh 上、和起點同一層、走得到，否則不前進（記原因）。
- 新記錄：link 空出來到下一隻真的開始跨越的時間。
- 驗收矩陣改用文件裡的指標：交接間隔 p90（不是總等待）、排除排隊後的不動比例；原本的值留作參考。不到 10 分鐘的局，每 10 分鐘的次數當 10 分鐘算。
- 通用規則，不看地圖、位置、物件或 Bot。

**實機要確認的事**
1. 分析報告開頭是 1.0.1+RC197.SPT416。
2. RC197 一節：「Moved up」有次數；「Grant -> crossing start」的 Walk、Drop 中位數比這局低（這局 Walk 0.69、Drop 0.37）。
3. 隊友在起點後面等的時候沒有擋到正在過的隊友、沒有轉圈或來回走；翻越、攀爬、跳躍照舊。
4. 驗收矩陣全部 OK；卡住 0、自動傳送 0。
5. 建議換一張地圖（Interchange 或 Sandbox）跑一局，再跑一局沒有 PIT 的（一般 Bot），補上驗收矩陣還沒涵蓋的部分。

## RC196：卡在中途的隊友先從起點再走一次，最後才傳送，而且傳到對面

這版根據 raid 20261125-212139 做：bigmap，8.8 分鐘，RC195。你說只有少部分隊友卡住需要傳送。

**分析結果**
- 三次傳送都在同一個地方：水管頂上、窗台邊緣前一段短短的凹處。
- Ghost：爬上水管後，水管上有一個 0.2 m 的小跳下被當成白做的步驟跳過，結果隊友回到路線時也跳過了你走過凹處的那段足跡，直接斜著走向窗台，掉進凹處停住，然後被傳送。
- Chris：跳下的助跑走到一半停在凹處。系統把「停住」當成不能重試的失敗，直接傳送，而且傳回起點（還在水管上）。同一秒內這一步又被派給他、又被清掉，算成第二次失敗，這一步就放棄了。水管上沒有路可以下去，他站了 21 秒，最後看門狗才把他傳走。
- Knight 幾秒前從同一個起點走同一段過去了；同樣的路線 8 次過了 7 次。凹處是偶爾卡人，不是每次都卡。

**這版做了什麼**
- 隊友回到路線時，從自己剛走到的地方接上你的足跡，不會因為後面有一步被跳過就跳過你走過的路。
- 失敗後 1 秒內同一步又被放棄（沒有真的嘗試），算同一次失敗，不會因此放棄這一步。
- 走路或跳下在到對面之前停住的隊友，先回起點從頭再走一次（每次失敗一次），還不行才傳送。
- PIT 隊友沿你的路線走時，最後的傳送放到對面（你走的方向），不會再傳回起點把它留在原地。已發佈的 link 和測試 Bot 照舊。
- 通用規則，不看地圖、位置、物件或 Bot。
- 分析器新增「RC196」一節：從走到的地方接回路線幾次、同一次失敗沒重複算幾次、從起點重走幾次與結果、傳送去了哪一端。

**實機要確認的事（bigmap，帶 PIT 隊友）**
1. 分析報告開頭是 1.0.1+RC196.SPT416。
2. 照這局的走法（Climb 上水管、走過凹處、跳下窗台）：RC196 一節的「Last-step teleports」比這局少（這局 2 次加 1 次看門狗）；有傳送的話，那一行是 `farEnd`，隊友落在窗台那一側。
3. 「Restarts from the staging point」有的話，看「next result」：大多是 crossed。
4. 不再有隊友在水管上站 20 秒以上才被看門狗傳走。
5. RC195 的事照常：跳下的助跑沿你的路線走。小門、崎嶇、橋旁、雙木板照常，卡住 0。

## RC195：跳下的助跑沿你的路線走，在你蹲下的地方才蹲

這版根據 raid 20261125-164829 做：bigmap，5.3 分鐘，RC194。你說斜坡 WT + Vault 那邊第一隻隊友看起來有卡住，後來成功；你做了幾次 Climb 上水管、蹲著走過去再跳下到窗台，水管和窗台之間有高低落差，還是有失敗；最後一次換了角度和路徑才全部成功。

**分析結果：水管到窗台**
- 7 次失敗都在同一個地方：水管上一段 0.15–0.3 m 深的凹槽。
- 你前三次都是**站著**沿同一條線跨過凹槽，過了才蹲下；有一次你蹲著走也掉進去。
- 隊友的跳下原本從起點直線走到落點，而且從起點就蹲。從旁邊 0.4–0.6 m 開始的隊友斜切過凹槽，蹲著的身體掉進去，被判成「掉落不足」。從你那條線上開始的隊友大多成功。
- 最後一次你從南邊另一條路過去，避開了凹槽，所以四隻都過了。
- 另外一次你從水管往後退一步，被記成「跳下」，但兩端一樣高。隊友不可能在那裡落地，Knight 在上面轉圈後被傳送。

**分析結果：斜坡 WT + Vault**
- Knight 過了 WT 之後，自己的路線選了車門那裡一個試行中的 DropDown（81，還沒有足夠的成功紀錄）。它卡住被傳送回起點，系統當局就把 81 撤下，Knight 改走 Vault 過去。
- 81 已經累計失敗兩次（上一版一次、這局一次），下一局起不會再試，所以這部分不用改。

**這版做了什麼**
- 隊友的跳下助跑改成沿你的足跡走，從起點接上你的路線一路走到跳下點。站得離路線太遠時，先走到起點再沿路線走，不會斜切。
- 你在路線上繞回來的那段（例如第一次掉進凹槽又退出來）會跳過，隊友只走你最後跨過去的那條線。
- 蹲著的跳下改成在你開始蹲的那個點才蹲，之前站著（像你一樣站著跨過凹槽）。如果你整段都蹲著，就照舊從起點蹲。
- 兩端一樣高的「跳下」不再讓隊友重播，隊友沿你的足跡繼續走。
- 已發佈的 Drop（沒有你的足跡）照舊走直線。
- 通用規則，不看地圖、位置或物件。
- 分析器新增「RC195」一節：有幾個跳下走了你的路線、幾個有蹲下點、拒絕了幾個平的跳下，以及每次失敗是從哪裡開始的。

**實機要確認的事（bigmap，帶 PIT 隊友）**
1. 分析報告開頭是 1.0.1+RC195.SPT416。
2. 照你前三次的走法（Climb 上水管、站著跨過凹槽再蹲著走、跳下窗台）：全部隊友都過去。RC195 一節「Temporary Drop crossings」沒有失敗，或失敗那一行的 run-in 有點數。
3. 「on the player's run-in」大於 0；蹲著的那幾次「crouch point on the run-in」大於 0。
4. 你往回退一步的時候，隊友不會在原地轉圈（如果出現「Level Drops refused (noDescent)」，那一步被拒、隊友繼續跟）。
5. RC194 的事照常：蹲著跳下失敗的隊友會再試。小門、崎嶇、橋旁、雙木板照常，卡住 0。

## RC194：蹲著跳下那段失敗的隊友會再試

這版根據 raid 20261125-161451 做：bigmap，14.4 分鐘，RC193。你說目前看起來正常，只有一隻隊友蹲下 DropDown 失敗後沒有重試。

**分析結果**
- 你 Climb 上水管，蹲著走過去再蹲著跳下。四隻隊友都過了 Climb，接著蹲著沿你的足跡走到跳下點。
- 三隻順利蹲著過去跳下。Ghost 走到一半卡住（前面有一根 0.31 m 的管子），重試一次又卡住，最後被傳送回管子頂上。
- 這時 Ghost 還欠那次跳下，但跳下點不在 NavMesh 上，系統就從這串動作的開頭找起，也就是 Climb。Climb 的起點在地面，Ghost 已經在管子上走不過去，系統就放棄那次跳下、改成追你。
- 23 秒後看門狗把 Ghost 傳送走。

**這版做了什麼**
- 一串動作的開頭走不到時（例如隊友已經在上面），改從欠的那一步本身開始。Ghost 這種情況會回到跳下點再試一次。
- 通用規則，不看地圖、位置或物件。
- 分析器新增「RC194」一節：列出讓位的開頭，以及每次 lane 失敗後隊友有沒有過下一步。

**實機要確認的事（bigmap，帶 PIT 隊友）**
1. 分析報告開頭是 1.0.1+RC194.SPT416。
2. Climb 上去、蹲著走過去再跳下：全部隊友都過去。如果有一隻中途失敗，RC194 一節「Trail lanes failed」那一行的「next step crossed」是 `#… after … s`，不是 `none within 30 s`。
3. 「Chain heads that gave way」出現時，那隻隊友接著過了那一步。
4. RC193 的事照常：蹲著過去再跳下隊友也蹲；小坑走得出來。
5. 小門、崎嶇、水管、橋旁、雙木板照常，卡住 0。

## RC193：蹲著過去再跳下的地方隊友也蹲；小坑爬得出來

這版根據 raid 20261125-150550 做：bigmap，29.6 分鐘，RC192，大量一般遊玩的示範。你說小門 WT 正常；一次 Climb 之後接 Crouch 隊友卡住不執行；一次很小的 DropDown，離開後隊友不跟出來，要回去重新示範 Vault 才出來。

**分析結果：Climb 接 Crouch**
- 你 Climb 上去之後一路蹲著走過低矮的地方，再蹲著分兩段跳下。足跡在那段全是蹲姿。
- 隊友過了 Climb，接著要做那段跳下（DropDown）。跳下的助跑段要先走過低矮的地方，但 Drop 從來不蹲，隊友站著撞到天花板。
- 系統把這次判成「掉落不足」，把隊友傳送回起點；後面的隊友排在後面等不到。最後看門狗把隊友傳送走。

**分析結果：小 DropDown**
- 你跳下 0.36 m 進一個小坑，隊友跟著跳下。
- 你走上 0.34 m 出去、後來又用 Climb 上去，這兩個都因為「水平不到 0.5 m、高度不到 0.5 m」被當成原地沒動，直接丟掉。
- 可是一般 NavMesh 從坑裡出不去，隊友就在坑裡追。
- Bot 走不上 0.34 m 的台階；救援量到台階可以爬，但模板裡最矮的 Climb 是 0.69 m，比對分數 0.45 不夠 0.6，被拒。
- 隊友是等你重新示範的 Climb 出現在路線上才出來。

**這版做了什麼**
- Drop 也會蹲：你走到跳下點的那段或跳下時是蹲著的，隊友也蹲著走過去跳下。沿足跡退回的那段如果你是蹲著的，隊友也蹲著走。
- 很短的一步只有在「一般 NavMesh 本來就接得起來」時才丟掉。接不起來的一小步就是唯一的路，照樣跟。
- 救援遇到比所有 Climb 模板都矮的台階，當成最矮的模板一樣高來比，不會因為「太矮、不像」被拒。
- 三個都是通用規則，不看地圖、位置或物件。
- 分析器新增「RC193」一節。

**實機要確認的事（bigmap，帶 PIT 隊友）**
1. 分析報告開頭是 1.0.1+RC193.SPT416。
2. Climb 上去、蹲著走過低矮處再跳下：隊友蹲著跟過去，不卡住、不被傳送。RC193 一節「Temporary Drops built crouched」大於 0，Drop 結果有 `crouched crossed`。
3. 跳下小坑再走出來（不要回去示範 Climb）：隊友跟出來。RC193 一節「Short steps kept」大於 0；Bot 走不上去時「Climb rescues … planned ok」大於 0。
4. 一般站著的跳下照常，不會變成蹲著（posture holds 只出現在你蹲過的地方）。
5. 小門、崎嶇、水管、橋旁、雙木板照常，卡住 0。

## RC192：小門第一次也跟過去；舊核心的程式碼刪除

這版根據 raid 20261125-132612 做：bigmap，RC191。你說小門的 WalkThrough 第一次隊友全部繞遠路，後面再試就正常。

**分析結果**
- 第一次你是用跑的（2.7 m/s），而且在門檻上跳了一下，在空中 0.47 秒。
- 隊友「跟你走過已知的 WalkThrough」（RC186）要你在 0.7 秒內從入口走到出口。在空中的那幾步不能當入口，所以從門前最後一步算起是 1.11 秒，超過了，這次沒記下來。
- 沒有示範可以跟，隊友就走一般 NavMesh 的路，繞了 97 m。
- 後面幾次是衝刺過去（0.56 秒）和跳下，都在 0.7 秒內，所以正常。
- 581 次 PIT 叫隊友走的指令被擋下：是 Core v2 在帶隊友時擋掉 PIT 自己的移動指令，正常，跟小門無關。

**這版做了什麼**
- 0.7 秒改成只算「在地上的時間」：在空中的時間不算（最多扣 1 秒）。不管你是走的、跑的、跳一下還是蹲著過，第一次就會記下來。
  - 這是通用的規則，不是只修這扇門。
- 舊核心的程式碼（`src/Core`）刪除，原版 PIT 的舊 Follow 交接也刪除。
- 內嵌舊 PIT（V475）的交接保留：只在那個版本才動作，對不上就什麼都不做。
- 只測舊核心的 QA 套件退役。
- 分析器新增「RC192」一節：已知 link 的跨越數，其中有跳一下的（`knownAirborne`）。

**實機要確認的事（bigmap，帶 PIT 隊友）**
1. 分析報告開頭是 1.0.1+RC192.SPT416。
2. 小門第一次就用跑的、在門檻上跳一下：隊友跟著穿過門，不繞遠路。分析器 RC192 一節的 `knownAirborne` 大於 0。
3. 用走的、衝刺的照常跟過去。
4. LogOutput.log 沒有 `BotTraversal.Core`、`FollowerTraversalTestRuntime` 相關的錯誤。
5. RC191 一節照常：舊事件 0、PIT Follow hook active、crowd guard targets 大於 0、snapshot errors 0。
6. 崎嶇、水管、橋旁、雙木板照常，卡住 0。

## RC191：舊核心不再執行

這版根據 raid 20261125-113318 做：bigmap，10.7 分鐘，RC190，PIT 帶 4 隻隊友，Fika 主機。你說目前測試沒有看到問題。

**分析結果**
- 卡住或走錯方向超過 8 秒：0。轉 300° 以上的跨越：0。
- 跨越全部成功：DropDown 27、Jump 4、Vault／Climb 17、WalkThrough 67。
- 舊學習器有、Core v2 沒有的 15 筆都有原因，**gap 0**；RC190 一節往回的起點 **0**。
- 移除舊核心的條件符合。
- 兩項品質門檻稍微超過，跟舊核心無關，這版不處理：
  - 排隊等待 p90 3.13 秒（目標 3 秒）。
  - 你移動時最差的一隻隊友沒動的比例 3.1%（目標 3%）。

**這版做了什麼**
- 舊核心**不再執行**。程式碼還在，下一版（RC192）刪除。
- 舊核心裡 Core v2 還在用的部分，先搬到 Core v2：
  - 每一局的 JSONL 記錄：同一個資料夾、同樣的檔名與格式，分析器照常讀。
  - 每隻隊友每秒一筆的黑盒子記錄，以及你的足跡記錄。
  - PIT 自己叫隊友走的指令，在隊友讓路、讓路後休息時不會把隊友拉回你身上（RC173w 的規則）。
  - 你移動中時隊友縮短跟隨距離追上來（F12「06」）。現在 Core v2 自己掛在 PIT 的 Follow 上，用名稱和成員找，不看 PIT 版本。
- F12「11 PIT 隊友核心」和「13 示範擷取」拿掉了。每隻 PIT 隊友都由 Core v2 帶，你的示範由 Core v2 自己記錄。
- F12「07」關掉時，PIT 隊友完全照 PIT 自己的方式跟隨。
- `Data/Learning` 不再被寫入，只在開局時讀。
- 分析器新增「RC191」一節：舊核心的事件數（目標 0）、黑盒子筆數、人群規則與 Follow 掛勾是否在運作。

**實機要確認的事（bigmap，帶 PIT 隊友）**
1. 分析報告開頭是 1.0.1+RC191.SPT416，options 的 `pitFollowersCoreIs` 是 `only`。
2. F12 裡沒有「11」和「13」。
3. 分析器 RC191 一節：
   - 舊事件 0；
   - PIT Follow hook 是 active；
   - crowd guard 的 targets 大於 0；
   - snapshot errors 0。
4. 你跑動時隊友照常追上來（F12「06」）。讓路之後不會被拉回你身上。
5. 崎嶇、小門、水管、橋旁、雙木板照常跟過來，卡住 0。
6. Data/Logs 照常有這一局的 JSONL。Data/Learning 的檔案時間不再變。

## RC190：崎嶇 WalkThrough 不再回頭轉圈

這版根據 raid 20261125-103438 做：bigmap，7.9 分鐘，RC189，PIT 帶 4 隻隊友，Fika 主機。你回報崎嶇 WalkThrough 那邊第一次有回頭轉圈。

**分析結果**
- 隊友用 Core v2 跨越 131 次，沒有失敗（1 次 DropDown 落地停在半途，算部分完成）；卡住 0、自動傳送 0。
- 5 次沒有開始或逾時的失敗（崎嶇 1 次、同一個 Climb 排隊 3 次、DropDown 1 次），都在 2 秒內重新排好，之後都跨過。
- 轉 300° 以上的只有 2 次，都在崎嶇 WalkThrough：Chris 438°、Ghost 381°。
- 舊學習器有、Core v2 沒有的 20 筆都有原因，**gap 0**。

**轉圈的原因（RC189 造成的）**
- 你沿著坡的西側往下衝，途中一個小跳把這一段切開，留下坡中間一次 0.31 m 的小落差。
- RC189 判斷「短的示範是不是已發佈 link 的跨越」時，兩端允許的距離太大（1.55～1.85 m）。這段小落差被當成東側那條 3.3 m WalkThrough 的反方向跨越。
- 隊友被送到比你實際到的位置更前面、也更偏東的地方，接著你的下一段示範又從坡的中間開始。Chris 走到那裡後再回頭往上走，Ghost 在那條斜穿坡面的路線上，各轉了一圈。

**修正**
- 短的示範要算成已發佈 link 的跨越，兩端都必須在 link 的兩端 0.85 m 內，跟已知 DropDown 的規則一樣。
- 長 link 中間的一小段照 RC188 當成你自己的示範，隊友照你實際走的路跟。
- 小門照舊算成已發佈 WalkThrough 的跨越。
- 分析器新增「RC190」一節：同一串示範裡，下一段比上一段的終點往回走的次數，目標 0（這一局 1 次，就是崎嶇這次；上一局 0 次）。

**舊核心的移除**
- 這次是 RC189 擷取規則的退步，照計畫先修，再觀察一個 RC。
- 這一版實測沒有需要切回舊核心的回報、Gaps 是 0、RC190 一節也是 0，RC191 就開始移除舊核心。

**實機要確認的事（bigmap，帶 PIT 隊友；F12「13」保持預設 `CoreV2`）**
1. 分析報告開頭是 1.0.1+RC190.SPT416。
2. **崎嶇 WalkThrough**：兩個方向各跑一次，包括衝下去途中有小跳的走法。隊友不回頭轉圈；分析器 RC190 一節是 0，RC173j 一節沒有崎嶇的轉圈。
3. **小門**：照舊跟過來；RC189 一節的 known short 至少 1。
4. RC189 一節的 **Gaps 是 0**。
5. 水管、橋旁、雙木板照舊正常。
6. 有任何需要切回舊核心（F12「13」選 `Legacy`）才正常的地方，請告訴我位置。

## RC189：小門那一步記成已發佈 WalkThrough 的跨越；移除舊核心前的檢查

這版根據 raid 20261124-222449 做：bigmap，7.4 分鐘，RC188，PIT 帶 4 隻隊友，Fika 主機。你說目前沒有看到問題。

**分析結果：這一局很乾淨**
- 隊友用 Core v2 跨越 98 次，全部成功；卡住 0、自動傳送 0。
- 2 次「沒有開始就失敗」都在同一個地方、同一個時間（4 隻隊友一起擠到跳上去再爬的那一段），1 秒內重新排隊，之後都跨過。
- RC188 的部分都正常：
  - 沒有因為太大或太小被拒的示範。
  - 水管：4 隻都往前爬上去再跳下，沒有往後。
  - 新學到：短的 WalkThrough 5 次、小落差 1 次、橋旁 3 m 的跳下 1 次。

**舊學習器記到、Core v2 沒記到的 12 筆**
- 逐一對照，都不是隊友漏掉的地方：
  - 4 筆 Core v2 本來就不需要（一般 NavMesh 走得到）。
  - 2 筆是重複，同一個通道已經有別條 link。
  - 6 筆 Core v2 同一時間在同一個地方記了自己的示範。
- **小門**是其中一筆：你穿過小門時低了 0.23 m，RC188 把它當成一次新的小落差學起來。隊友都有過，但小門本來就有已發佈的 WalkThrough，等於多學了一次。

**修正**
- 短的示範（小落差、短的 WalkThrough）如果剛好是已發佈的 WalkThrough，就記成那條的跨越：隊友走那條已驗證的 link，不再多建新的候選。
- 一段長通道中間的一小段不算，照舊是自己的示範。
- 舊學習器有、Core v2 沒有的，每一筆都自動判定原因：不需要、重複、Core v2 在那裡有自己的示範，或是真的漏掉（gap）。

**舊核心的移除**
- RC188、RC189 兩個觀察 RC 都沒有需要切回舊核心的回報。
- 這一版實測也沒有，而且分析器 RC189 一節的 gap 是 0，RC190 就開始移除舊核心。

**實機要確認的事（bigmap，帶 PIT 隊友；F12「13」保持預設 `CoreV2`）**
1. 分析報告開頭是 1.0.1+RC189.SPT416。
2. **小門**：穿過小門，隊友照常跟過來。分析器的「RC189」一節：Short demonstrations registered as a published WalkThrough's crossing 至少 1。
3. 同一節的 **Gaps 是 0**。不是 0 的話，列出來的那幾筆請告訴我當時你在做什麼。
4. 水管、橋旁、雙木板照舊正常。
5. 有任何需要切回舊核心（F12「13」選 `Legacy`）才正常的地方，請告訴我位置。

## RC188：玩家示範成功的都學；水管不再往後跳下

這版根據 raid 20261124-211634 做：bigmap，7 分鐘，RC187，PIT 帶隊友，Fika 主機。小門 WT、雙木板 WT、橋旁 WT + DropDown 都正常。

**你問的：所有動作都有像 DropDown 那樣的限制嗎？**
- 有。RC185 起 Core v2 自己記錄示範，數字照抄舊學習器：
  - Jump 最遠 5.5 m（往下才能到 8.5 m）。
  - DropDown 最高 3.5 m、最遠 3.25 m、至少低 0.55 m。
  - WalkThrough 至少 0.85 m（蹲走 0.45 m）。
- 只放寬數字，以後一定還會遇到剛好超過的地方（RC187 的 3.0 → 3.5 m 就是這樣）。
- **RC188 拿掉這些窗**，只拒絕三種：
  - **示範失敗**：逾時、落地的地方走不到、傳送、被取消、跳得比能跳到的 1.35 m 還高。
  - **不需要**：一般 NavMesh 本來就走得到、學習把關判定重複等。
  - **沒有移動**：沒有往下、原地、太短。
- 距離與高度用在空中的時間判斷：在空中越久，能跳越遠、掉越深，時間解釋得了的都算（例：在空中 0.79 s 的跳下最多可以低 4.8 m）。
- 太小的也看需要：0.15～0.55 m 的小落差、不到 0.85 m 的 WalkThrough，一般 NavMesh 走不到就學。
- 發佈與隊友的足跡用同一個範圍，不會記到了卻在後面被當成太大。

**你回報的問題：水管 Climb + DropDown 隊友往後跳下（已修正）**
- 隊友要跟你的跳下時，會先找一條同方向、Bot 跨過的 link 代替。這裡找到的是「爬上去再跳下」整串的 link（跨過 38 次）。
- 那條 link 的入口在水管前面的地上。已經爬上水管的隊友為了走它，先回到入口：往後跳下，再爬一次。Ghost 卡住被傳送。
- **修正**：只有單一的 link 能代替；入口不能在你的起點後面超過 0.5 m。不符合時隊友直接照你這次的示範往前跳。

**要注意**
- 高的跳下現在也會學，隊友會跟你一樣跳下去，也可能一樣受摔傷。
- 還留著的是執行的安全檢查（Vault 的參數、落地或準備的位置被擋等），不是大小。

**舊核心的移除**
- 水管是隊友足跡的規則（RC173 起），不是 RC185 擷取的退步，觀察的計數不變：RC188 是第一個觀察 RC，RC189 是第二個，最快 RC190 移除舊核心。

**實機要確認的事（bigmap，帶 PIT 隊友；F12「13」保持預設 `CoreV2`）**
1. 分析報告開頭是 1.0.1+RC188.SPT416。
2. **水管**：爬上去再從另一邊跳下，隊友不再往後跳下。分析器的「RC188」一節：leg chain 的 stand-in 是 0。
3. 「RC188」一節的 Size-window refusals 是 0；Kept past the old windows 列出學到的 `smallDrop`／`shortWalk`／`longDrop`。
4. 小門、雙木板、橋旁照舊正常。
5. 其他以前因為太遠、太高、太短沒學到的地方，請告訴我位置。

## RC187：橋旁「踩到平台再跳下」的隊友跟隨修正

這版根據 raid 20261124-181020 做：bigmap，6.9 分鐘，RC186，PIT 帶 4 隻隊友，Fika 主機。

**分析結果：RC186 的修正有作用**
- 小門兩個方向都記到了（#162 forward 與 reverse、#164），木板沒有再繞到上面。
- 兩邊對照的「只有舊學習器」從 41 條降到 19 條。
- Follow KPI 1.9～2.9%。

**你回報的問題：橋旁的 WalkThrough + DropDown 變成不執行（已修正）**
- 你從橋上踩到旁邊的平台：只低 0.549 m，比算成一次 DropDown 的最低高度 0.55 m 少一點點，所以沒記到。
- 你從平台的盡頭跳到地面：這一局 3 次都是 3.02～3.2 m，超過舊學習器的上限 3.0 m，被拒。
- 兩步都沒記到，隊友的足跡上就沒有東西可以跟，只能照一般 NavMesh 繞約 60 m。
- 以前會走是因為舊學習器有兩個規則，RC185 改由 Core v2 自己記錄時沒有搬過來：
  - 不到 0.55 m、但跟一條已知的 DropDown 一樣的落地，記成那條的一次跨越。
  - 超過 3.0 m 的跳下合併進前面那段 WalkThrough，隊友照樣跟著走下去。
- **修正**：
  - 落地只低 0.08～0.55 m、兩端跟 Core v2 已知的某一條 DropDown 一樣（同方向、兩端都在 0.85 m 內），就記成那條的跨越。沒發佈的 link 也算（這裡那條就沒發佈，但 Bot 已經跨過 84 次）。
  - 跳下的上限改成 3.5 m。Bot 跨過 3.2 m 的 DropDown 和往下 3.6 m 的 Walk 都沒有失敗過。

**舊核心的移除再往後延**
- 這個問題 F12「13」切回 `Legacy` 就不會發生，跟上次的小門一樣算是「需要切回舊核心」。
- 觀察期重新計：RC188、RC189 都沒有這種回報，最快 RC190 移除舊核心。

**實機要確認的事（bigmap，帶 PIT 隊友；F12「13」保持預設 `CoreV2`）**
1. 分析報告開頭是 1.0.1+RC187.SPT416。
2. **橋旁**：從橋上踩到旁邊的平台、走到底跳下去，隊友跟著跳下去。分析器的「RC187」一節：
   - crossings of a known drop link 至少 1。
   - drops over 3 m kept 至少 1、Drops refused over 3 m 是 0。
   - 那個時間點附近沒有 `v2.trail.onMeshDetour`。
3. 小門、木板照舊正常。
4. 其他你記得 RC184 以前隊友會走、現在不走的地方，請告訴我位置，我會對照。

## RC186：小門與雙木板的隊友跟隨修正

這版根據 raid 20261124-163528 做：bigmap，10.9 分鐘，RC185，PIT 帶 4 隻隊友，Fika 主機。

**分析結果：大部分正常**
- Follow KPI 1.2～2.3%，卡住 0。
- 3 條示範當下發佈成試用 link（#800001、#800002 Vault，#800003 WalkThrough）。
- 讓路全部由 Core v2 回答（31446 次），舊核心 0 次。

**你回報的兩個問題，原因都找到了（都已修正）**
- **小門：兩個方向隊友都不走，Tagilla 會走。**
  - 小門兩邊都在 NavMesh 上，穿過去只有 0.4 m，所以不會被當成一條「新的」WalkThrough 示範。
  - 舊核心的學習器會把「走過一條已經知道的 WalkThrough」也記成一次示範（這一局約 8 次）。RC185 改由 Core v2 自己記錄時，這部分沒有搬過來。
  - 隊友的足跡上因此沒有那一步，只能照一般 NavMesh 繞路（log 裡的 `v2.trail.onMeshDetour`：一般路徑 97 m，對上 0.4 m 的一步）。
  - Tagilla 是一般 Bot，直接用已發佈的 link 規劃路線，不靠你的示範，所以不受影響。
  - **修正**：Core v2 檢查你是不是剛走過一條它自己已發佈的 WalkThrough link，兩個方向都算。判斷的距離跟舊學習器一樣。
- **雙木板：某一個方向隊友繞遠路到入口才走。**
  - 你在 354 秒走上木板。不久前你才從木板走下來，走下來的終點剛好是走上去的起點。
  - 系統只看位置相接，就把「走下來」當成「走上去」的前一步（同一串）。隊友於是先繞約 60 m 到木板上面，從上面走下來，而不是直接從下面走上去。
  - **修正**：前一步只有在你兩步之間一直留在那裡時才算同一串。你中間走開過（在一般 NavMesh 上、離兩步都超過 2 m），就各自分開。箱子上連續兩次 Climb 這種你一直站在箱頂的，照舊算同一串。

**順便修正：兩邊對照的雜訊**
- 對照是 matched 19、只有 Core v2 1、只有舊學習器 41。
- 41 條裡大部分是小門（上面修了），以及舊學習器對同一段木板同時記的好幾條重疊紀錄；另外 3 條 PhysicalCorridor 是舊核心的隊友自己補的，不是你的示範。
- 現在 PhysicalCorridor 另外計（`legacyBackfill`），重疊的舊紀錄算 `covered`，不再算成「只有舊學習器」。

**舊核心的移除往後延一個 RC**
- 小門這個問題，F12「13」切回 `Legacy` 就不會發生，所以算是「需要切回舊核心」的情況。
- 觀察期從 RC186 修好之後重新計：RC187、RC188 都沒有這種回報，最快 RC189 才移除舊核心。

**實機要確認的事（bigmap，帶 PIT 隊友；F12「13」保持預設 `CoreV2`）**
1. 分析報告開頭是 1.0.1+RC186.SPT416。
2. **小門**：兩個方向各走一次，隊友跟著從門穿過去。分析器的「RC186」一節：
   - Crossings of Core v2's published Walk links registered 有 forward 與 reverse。
   - 門口附近沒有 `v2.trail.onMeshDetour`（整局的數字應該比這一局的 10 少）。
3. **雙木板**：從上面走下來，在地面繞一圈，再從下面走上去。隊友直接從下面走上去，不先繞到上面。
4. **對照**：RC185 一節的 Parity 一行，legacy only 應該只剩少數。有的話請附上，我會對照。
5. 其他照舊：新示範當下發佈、下一局照樣匯入。

## RC185：你的示範改由 Core v2 自己記錄；死掉的隊友不再問舊核心讓路

這版根據 raid 20261124-144058 做：bigmap，4.4 分鐘，RC184，PIT 1.1.3 帶 4 隻隊友，Fika 主機。

**分析結果：正常**
- 135 條 link 發佈。隊友在 link 上 21 次跨越全部成功，卡住 0、看門狗傳送 0。
- 你的 7 條示範都在當下讀到：
  - 3 條當下發佈成試用 link：#800001 WalkThrough、#800002 Vault、#800005「爬上去再跳下」的 chain。
  - RC184 修的 `legOnly` 有作用：跳下那條當腿讀進來，合成 #800005。
- 讓路由 Core v2 回答 16610 次；PIT 契約 `active`，4 次 F4 集合都接到。
- 局末的示範總結有寫進這一局的檔案。
- LogOutput.log 沒有 Bot Traversal 的錯誤。

**找到的兩個小問題（都已修正）**
- **舊核心被問了 1 次讓路。**
  - 隊友死掉之後就不在 Core v2 的隊友名單裡，於是改問舊核心。答案沒錯，但舊核心移除後這條路就斷了。
  - **修正**：舊核心沒在管的 Bot 一律由 Core v2 回答。
- **分析器報了 1 次 0.54 m 的回退。**
  - 那是 Vault 照設計先走回助跑起點（LeadIn），不是回退。
  - **修正**：分析器把它另外計成「Vault / Climb lead-ins walked back (by design)」。

Follow KPI 最高 9.7% 與開局約 500 ms 的一幀是長期已知的，這次不處理。

**RC185 本來要做的：舊核心退役第 13 項 B 群與第 12 項的擷取**
- **Core v2 自己記錄你**（`LeaderRecorder`）：
  - 你的足跡。
  - 每一次 Vault、Climb、Jump、跳下（DropDown）、走在 NavMesh 外（WalkThrough，含蹲著走）。
  - Vault 時遊戲自己的參數。
  - 讀的是遊戲自己的玩家狀態與 vault API，不掛勾、不看版本。
- **記錄的格式跟舊學習器一樣**，隊友的跟隨、當下發佈、candidates 都照舊。
- **F12「13 示範擷取」**（每局開始時讀一次）：
  - `CoreV2`（預設）：Core v2 自己記。
  - `Legacy`：改回舊核心的學習器，跟 RC184 一樣。覺得新的記錄有問題時可以切回去。
- **兩邊對照**（`v2.capture.parity`）：舊學習器還在時，每條示範都跟它比一次，記成 matched（兩邊都記到）、coreOnly（只有 Core v2 記到）或 legacyOnly（只有舊學習器記到）。
- **學習把關**：開局時 `Data/Learning` 的檔案只讀一次，匯入與把關共用。擱置的地方改由 Core v2 自己用位置記下。`Data/Learning` 仍然只讀。
- **log**：
  - 新事件：`v2.capture.source`、`v2.capture.episode`、`v2.capture.settle`、`v2.capture.rejected`、`v2.capture.parity`。
  - `v2.demo.summary` 多了 `capture`。
  - 分析器多了「RC185 Demonstration capture」一節。

**實機要確認的事（bigmap 最好，帶不帶 PIT 隊友都可以；F12「13」保持預設 `CoreV2`）**
1. 分析報告開頭是 1.0.1+RC185.SPT416，「RC185 Demonstration capture」的 Source 是 `CoreV2`。
2. **各示範一次**：Vault、Climb、Jump、從高處跳下、走過一段 NavMesh 外的地方（例如車廂裡或木板）。分析器的「RC185」一節：
   - 每一次都有一筆 Demonstrations registered by Core v2。
   - Parity 大多是 matched。coreOnly 或 legacyOnly 請附上，我會對照。
3. **當下發佈照舊**：一條以前沒示範過的 Vault，分析器的 RC182 一節是 published（trial），F12 測試 Bot 或一般 Bot 跨得過。
4. **隊友照舊跟著你過**：帶 PIT 隊友時，隊友沿你的足跡跨過剛示範的地方。
5. **下一局照樣匯入**：再開一局同一張地圖，上一局的新示範在 candidates 裡（RC172c 一節的 Store edges），照樣發佈。
6. `learning.audit` 的 `recordsFrom` 是 `import`。
7. （可選）F12「13」改成 `Legacy` 再開一局：Source 是 `Legacy`，示範照樣當下發佈。測完請改回 `CoreV2`。

## RC184：學習器停用的跳下也能當下接成 link；局末的示範總結；Core v2 自己的讓路判斷與 PIT 相容層

這版根據 raid 20261124-130754 做：bigmap，6.8 分鐘，RC183，PIT 1.1.3 有裝但沒帶隊友，1 隻 F12 測試 Bot。

**分析結果：大部分正常**
- 133 條 link 發佈（試用 29），NavMesh 3 秒就穩定，每局只有一個 JSONL。
- 你的 14 條示範全部在當下讀到。
- 2 條 Vault 當下發佈成試用 link（#800006、#800008），Tagilla 都跨過了（`v2.trial` crossed）。
- LogOutput.log 沒有 Bot Traversal 的錯誤。

**找到的兩個問題（都已修正）**
- **「爬上箱頂再跳下」這一局沒有合成 link**（當下的 leg chain 是 0 條）。
  - Climb 的終點在箱頂，所以單獨被拒，這是預期的。
  - 但接著的跳下都被當成「擱置」（`held`），沒有成為第二條腿。
  - 原因是舊核心的學習器看到跳下的頂端不在 NavMesh 上，就把它設成停用。偏偏這正是它能當第二條腿的原因。
  - **修正**：學習器自己停用的跳下，改成當腿讀進來，但不會單獨發佈（`legOnly`）。學習把關與本局反證的擱置照舊。
- **分析報告裡這一局的示範總結全是 0。**
  - 局末的總結在診斷檔關閉之後才寫，所以沒寫進去。
  - **修正**：關檔前也寫一次。

**另外一條 `selfCheckFailed`**：同一處反方向的示範是 `nativeAlreadyConnected`（原生路 5.9 m ≤ 5.9 m），剛好在原生路長度的邊界上，不是錯誤。

**RC184 本來要做的：舊核心退役第 13 項 A、C 群**
- **讓路的判斷**（`YieldReadiness`）
  - Core v2 的隊友要不要讓路、誰的路權高、讓路的點能不能放在 link 的通道上，都由 Core v2 自己判斷。
  - 判斷的順序跟以前一樣，只拿掉只屬於舊核心隊友的條件。
  - 舊核心管的隊友（F12「11」設成 None／EveryOther）照舊問舊核心。
- **PIT 相容層**（`PitContract`）
  - 用 BepInEx 的 plugin id 找 PIT，成員用名稱找，**不看版本**，所以 PIT 更新後只要成員還在就照常運作。
  - 搬到 Core v2 的有：PIT 指令的讀取、F4 集合的掛勾與放開時的補送、F4 的按鍵診斷、「這是不是 PIT 自己的跟隨路徑」的檢查。
  - 舊的 `LegacyPITCompatibility` 只留內建 traversal 的舊版 PIT（V475）交接。
- **log**
  - `adapter.status` 多了 `manualRegroup`（hooked／notHooked）。
  - `v2.agent.summary` 多了 `rc184`：讓路由 Core v2 回答的次數、問舊核心的次數、PIT 契約狀態、F4 次數。

**實機要確認的事（這次請帶 PIT 隊友，bigmap 最好）**
1. 分析報告開頭是 1.0.1+RC184.SPT416。
2. PIT 的狀態是 `active`，`manualRegroup` 是 `hooked`。
3. **讓路**：站在隊友身上或往隊友走過去，隊友會讓開。`v2.agent.summary` 的 `yieldOwn` 大於 0、`yieldLegacyAsked` 是 0。
4. **PIT 指令**：下一次 Hold，再下一次跟隨。Hold 時隊友原地不動（讓路只挪一點），解除後照常跟上。
5. **F4 集合**：按一次 F4，隊友被 PIT 集合過來，之後照常跟隨，不會被拉回原處。LogOutput.log 有 `[PIT F4] PIT's _BotTeleport ENTER`。
6. **示範一次爬上箱頂（頂端不能走）再跳下**。幾秒後，分析器的 RC183 段落應該有一條 `legs:Climb+DropDown` published（trial），跳下那條是 `legOnly`。
7. 分析器的 RC182 段落的 Summary 不再是 0。

## RC183：示範的「爬上去再跳下」當下合成一條 link；舊核心學習器已滿

這版根據 raid 20261124-114345（bigmap，3.8 分鐘，沒有隊友，1 隻 F12 測試 Bot）做。

**你回報的事：「Tagilla 還是只走舊的 link，沒有走我剛示範的」**
- **遊戲裡裝的還是 RC181 的 DLL**（log：1.0.1+RC181.SPT416，檔案時間 11-23 23:21）。RC182 的「示範當下發佈」沒有執行，所以這一局你的示範不會給任何 Bot 用。這一局也還有 30 秒的 `-g2` JSONL，同樣是 RC181 才有的問題。**請安裝這一版的 DLL。**
- **舊核心的學習器在 bigmap 已經滿了**：
  - 294 筆，超過上限 256，剩下的都受保護。
  - 每次示範都記 `capabilityLearningCapacityDeferred`，結束時存檔仍是 294 筆。
  - 所以你的示範沒有寫進 `Data/Learning`，下一局也不會出現。從 11-22 起每一局 bigmap 都是這樣。這段時間能留下來的，只有隊友或 F12 測試 Bot 跟著你跨過、記進 Core v2 candidates 的那些。
  - RC182 起 Core v2 自己記錄每一條示範（`Data/CoreV2/{map}.candidates.json` 的 `Demonstrated`），不受這個上限影響。`Data/Learning` 仍然只讀。
- **你的 3 次示範都是「爬上約 1.2 m 的牆，再從牆頂跳下」**，牆頂不在 NavMesh 上。
  - 第 2 次的 Climb 終點在牆頂，跳下起點也在牆頂，各自都不能發佈。
  - 開局時會把這種「爬上 + 跳下」合成一條 link，但 RC182 的當下發佈是一條一條處理，所以要等下一局。
- **Tagilla 走的 #35、#26** 是同一道牆上以前示範過的 Climb。這一局可以用的只有它們。

**RC183 改了什麼**
- 沒通過驗證的示範先留著當「腿」。之後每來一條，就看能不能跟前面的腿接成一條從地面到地面的 link。可以的話，用跟開局相同的步驟（`CoreV2Host.ReadyLegChain`）準備好，馬上發佈成試用 link。
- log：`v2.demo.live` 多了 `chain` 和 `legs`；`v2.demo.summary` 多了 `chains`。
- 分析器的 RC183 段落會直接寫出「舊核心學習器已滿」和「DLL 比 RC182 舊」。
- **計畫調整**：先修這個，所以讓路與 PIT 相容層（第 13 項 A、C 群）移到 RC184，足跡與示範的偵測（B 群）移到 RC185，移除舊核心最快 RC188。

**實機要確認的事（bigmap 最好，有沒有 PIT 都可以）**
1. 先確認 `BepInEx/plugins/BotTraversal/BotTraversal.dll` 是這一版：分析報告開頭寫的是 1.0.1+RC183.SPT416。
2. 示範一次爬上牆頂（頂端不能走）再跳下。幾秒後，分析器的 RC183 段落應該有一條 `legs:Climb+DropDown` published（trial）。
3. 叫出 F12 測試 Bot，把目標放在牆的另一邊、離你示範的地方比離舊 link 近。它應該走你的新 link，跨過時有 `v2.trial` `crossed`。
4. 也示範一條一般的 Vault，確認 RC182 的 `v2.demo.live` published。
5. `Diagnostics` 每局只有一個 JSONL。

## RC182：示範的當下就發佈給一般 Bot；Core v2 自己記下你的示範；每局多出的 30 秒 JSONL 修正

這版根據 RC181 的兩局 bigmap 實機做（有 PIT：raid 20261124-101708，7.4 分鐘，4 隻隊友；沒有 PIT：raid 20261124-103519，2.5 分鐘），然後接著做 RC182。

**你問的事**
- **「示範的 Vault 要到下一局才會發佈給一般 Bot 嗎？不能示範的當下就發佈嗎？」**
  - RC181 以前是：你的示範由舊核心的學習器寫進 `Data/Learning`，Core v2 下一局開始時才匯入、驗證、發佈。這一局裡只有跟著你足跡的隊友（PIT 隊友、F12 測試 Bot）會用臨時 edge 跟過去，一般 Bot 要等下一局。
  - **RC182 起可以當下發佈**（`LiveDemonstrations`）。做法如下：
    - 你示範後約 3 秒，Core v2 用跟開局一樣的匯入器、驗證器和把關檢查這條示範：學習把關、兩端在 NavMesh 上、起跑點與落地點、NavMesh 本來就走得過去的不發佈。
    - 通過就馬上發佈成 link。
    - 還沒有 Bot 跨過，所以是試用 link：一般 Bot 跨失敗就拿掉，跨成功就算一次證明。
    - 同一個地方已經有 link 的不重複發佈。一局最多 60 條。

**這兩局的事實**
- **有 PIT**：
  - 132 條 link 發佈，自我檢查失敗 0（RC181 修好了），其中 28 條是試用 link。NavMesh 3 秒就穩定。
  - 102 次跨越全部成功，其中 5 次走試用 link。卡住 0 次，看門狗 0 次。
  - Chris 在 466 秒被自己的 AI（找掩體）拒絕。RC181 的等待保留了這一步，7.9 秒後交給 BT，跨過去了，沒有繞遠路。
  - 「玩家在動、隊友沒動」：Ghost 3.4 %、Chris 5.7 %、Leon 2.3 %、Knight 3.2 %。Chris 大多是 450～459 秒治療中站著，不是 BT 的問題。
  - 排隊等待 p90 4.61 秒，沒達標。
- **沒有 PIT**：
  - 這一局照常開始，132 條 link 發佈（試用 26）。
  - F12 測試 Bot 跟隨跨越 7 次全部成功，Core v2 的 candidates 從 89 變 92。
  - 一般 Bot 這局沒有走到 link 附近，所以沒有跨越紀錄。
  - LogOutput.log 沒有 BT 的錯誤。
- **兩局都多一個 30 秒的 JSONL（`-g2`）**：
  - 原因：舊核心 runtime 每幀都在跑，它的自我修復在你一活著（遊戲還沒開始）時就開了一局自己的，遊戲開始時 BT 再開真正的一局，就把它結束（`newRaid`）。
  - 修正：舊核心 runtime 只在 BT 的這一局裡才跑。

**RC182 改了什麼**
- **示範當下發佈**：
  - 程式在 `CoreV2/Host/LiveDemonstrations.cs`，純規則在 `CoreV2/Knowledge/LiveDemoPolicy.cs`。
  - log：每一條示範一筆 `v2.demo.live`（結果：`published`、`alreadyPublished`、`nativeAlreadyConnected`、`learningAudit`、`held`、`noRecord` 等），結束時一筆 `v2.demo.summary`。
- **第 12 項：Core v2 自己記下你的示範**：
  - 同一條示範寫進 `Data/CoreV2/{map}.candidates.json`，記成 `Demonstrated`，不算證明。
  - 下一局就算沒有舊核心寫的 `Data/Learning` 也會匯入。`Data/Learning` 仍然只讀。
- **計畫調整**：示範本身的偵測（你的足跡、每次 Vault／Climb／Jump／Drop／WalkThrough 的登記與原生參數）還是舊核心的學習器在做，Core v2 唯讀地接過來。它在舊核心 7.5 萬行裡有 4 個登記點，要整組換，所以另外排一個 RC（RC184）。移除舊核心最快 RC187。
- **QA 第 93 節**：
  - 讀取時機、上限與編號範圍。
  - 1 Hz 重播。
  - `demonstrated` 的建立、存檔來回，以及下一局匯入成試用 link。
  - 程式接線與 `-g2` 的修正。

**目前進度與還剩多少**
- 退役清單 12 項：完成 10 項，第 12 項的「寫入」完成。PIT 非必要：RC180～RC182 完成，沒有 PIT 的一局已實測。
- **RC183**：讓路與 PIT 相容層改成 Core v2 自己的版本（第 13 項 A、C 群）。
- **RC184**：你的足跡與示範的偵測改由 Core v2 自己做（第 13 項 B 群與第 12 項的擷取）。
- 移除舊核心：RC184 之後連續 2 個 RC 沒有「需要切回舊核心」的回報，最快 RC187。

**實機要確認的事（有沒有 PIT 都可以，bigmap 最好）**
- 示範一條以前沒走過的 Vault 或 WalkThrough。幾秒後分析器的 RC182 段落有 `v2.demo.live` `published`（trial）。如果沒發佈，會寫原因（例如 `nativeAlreadyConnected`：NavMesh 本來就走得過去）。
- 把附近的一般 Bot 引過去（或用 F12 測試 Bot）。跨過時有 `v2.trial` `crossed`。
- 結束時 `v2.demo.summary` 的 stored > 0；下一局開始時這條從 candidates 匯入。
- `Diagnostics` 每局只有一個 JSONL，沒有 30 秒的 `-g2`。

## RC181：開局等遊戲開始、NavMesh 穩定才驗證 link；補血後不再放棄 link 繞遠路；試用 link

這版根據 RC180 的 bigmap 實機（raid 20261123-225612，7.1 分鐘，4 個 PIT 隊友用 Core v2，PIT 1.1.3，Fika 主機）做，然後接著做 RC181。

**你說的事**
- **「Bot 補血後沒有繼續使用 Link 跟過來，而是繞遠路」**：是 Chris（472 秒的 Knight 也一樣）。Chris 347.6 秒開始治療，359.6 秒 RC180 的 `medicalStale` 判斷它不是在治療了（握著醫療控制器 12 秒、被帶著走了 4.9 m；LogOutput.log 有 2 次 `Failed to set in hands med item`）。接著 BT 把它該走的足跡步驟交給代理，359.6 秒和 361.1 秒各被拒絕一次——原因是**它自己的 AI 還在控制身體**（治療剛結束，AI 還沒放手）。BT 每一步只給兩次機會，兩次一下子就用完，放棄這一步，交回 PIT 一般跟隨，走了 233 m 的平地路（照足跡只要 46 m）。
  - **修正（通用規則，`PitFollowerPolicy.RefusalWaits`）**：代理拒絕時會說原因（`LastAssignRefusal`）。如果原因是「自己的 AI 還在控制」，這一步會保留最多 20 秒，等 AI 放手就交給代理，不算失敗次數；其他原因（忙著、正在收尾、暫停中）照舊。log 會記 `v2.pit.ownAiWait`（開始時記是哪個 AI logic，結束記 `taken`／`givenUp`／`hold`／`released`）。用這局的時間重播：Chris 會在 AI 放手後走這一步，不會再繞 233 m。
- **「我還沒有測試移除 PIT」**：了解。RC181 的試用 link 就是為了沒有 PIT 時用的，下面「實機要確認的事」有沒有 PIT 那一局要看什麼。

**分析時找到的另一個問題：這局 0 條 link 發佈（RC180 造成的）**
- 82 條 link 全部 `selfCheckFailed`。原因：RC180 讓這一局在你一活著就開始，那時候遊戲本身還沒開始，NavMesh 還沒載完——指紋只有 241735 個頂點，上一局是 280753。驗證器對著不完整的 NavMesh 檢查，37 條端點不在 NavMesh 上，發佈時的自我檢查全部失敗。這局 Bot 能跨過去，是靠足跡的臨時 link（Walk 34、Drop 10、Vault／Climb 7，全部成功）。
- **修正 1**：遊戲本身開始（EFT 的 `AbstractGame.Status` 是 `Started`）才開始這一局（`RaidLifecyclePolicy.Starts`、`RaidLifecycle.GameStarted`）。照型別名稱讀，不寫死版本；讀不到時當作已開始，保持 RC180 的行為，所以遊戲更新後最多只是回到 RC180 的時機。
- **修正 2**：第一次掃描代理之後，每 3 秒重讀一次 NavMesh 指紋，跟上一次一樣才開始驗證；30 秒還在變就照當下的狀態驗證（`RaidLifecyclePolicy.NavMeshSettle`、`NavMeshWatch.Retake`；log `v2.navmesh` phase `settle`）。
- **留下的影響**：這局已經把不完整的指紋寫進 `Data/CoreV2/bigmap.navmesh.json`，有 3 條邊被重新對齊或降級。下一局 NavMesh 完整，會被當成「改變了」，重新驗證這些邊；被降級的要重新證明（試用 link 會讓這件事變快）。**資料檔不用手動改。**

**這局的事實**
- 跨越 51 次全部成功（Walk 34、Drop 10、Vault／Climb 7），全部走臨時 link。卡住超過 8 秒 0 次，自動傳送 0 次，看門狗 0 次，leak 0 次。
- 「玩家在動、隊友沒動」：Ghost 0.8 %、Chris 2.6 %、Leon 2.8 %、Knight 3.6 %（全部達標）。排隊等待 p90 2.83 秒（沒達標，正式 link 0 條時都擠在臨時 link）。
- 主執行緒平均 0.251 ms；最慢的一幀 766 ms 在開局。LogOutput.log 沒有 BT 的錯誤。

**RC181：試用 link（PIT 非必要的第二步）**
- 證明次數還不夠（Walk 1、Drop／Vault／Climb 2、Jump 3）、但其他把關都通過的邊，以**試用 link** 發佈（`TrialLinkPolicy`、`TrialLinks`）。任何 Bot 自然跨成功就算一次證明，次數到了就變成正式 link。
- 舊版本記下的成功跨越也算證明（以前每次換版本都重新算）。
- 試用 link 被跨失敗或只跨一半：這一局馬上拿掉這一條（`link.revoke` scope `one`），記 `v2.trial`。跨局累積失敗 2 次就不再試用（`trialFailedTwice`），等你再示範或 Bot 成功。
- 救援邊（代理自己臨時想出來的）不會變成試用 link。
- 試用 link 跟正式 link 用同一個 NavMesh 區域，所以 PIT 隊友也會走（原本計畫只給一般 Bot）。隊友失敗一樣會拿掉，風險跟一般 Bot 一樣。
- F12「07」沒有 PIT 時的預設：維持 `AllNonPit`。
- **QA 第 92 節**：開局等遊戲開始的 16 種組合、NavMesh 穩定的規則與這局的重播、自己的 AI 拒絕時等 20 秒與 Chris 的重播、試用 link 的把關（試用、救援、失敗兩次、舊版本的證明讓它轉正式）、規則程式裡沒有地圖或地點名稱。

**目前進度與還剩多少**
- 退役清單 12 項，完成 10 項。PIT 非必要：RC180 基礎、RC181 試用 link 完成；還沒實測沒有 PIT 的一局。
- **RC182**：玩家示範的學習由 Core v2 自己記錄（第 12 項）與足跡（第 13 項 B 群）。
- **RC183**：讓路與 PIT 相容層改成 Core v2 自己的版本（第 13 項 A、C 群）。
- 移除舊核心：RC183 之後連續 2 個 RC 沒有「需要切回舊核心」的回報，最快 RC186。

**實機要確認的事**
- **有 PIT（bigmap 最好，3 分鐘以上）**：
  - 分析器的 `link.publish`：published 回到正常（不是 0），`selfCheckFailed` 只有少數；有 `v2.navmesh` phase `settle`，verdict `settled`。
  - 有 `trial` 的 published；跨過試用 link 時有 `v2.trial`（大多 `crossed`）。
  - 讓一個隊友受傷治療：治療後如果出現 `v2.pit.ownAiWait`，結束大多是 `taken`，隊友照足跡走 link，不繞遠路。
- **沒有 PIT（把 PIT Fireteam 的 DLL 移出 plugins，再開一局）**：
  - 遊戲照常載入，LogOutput.log 沒有 BT 的錯誤；`Diagnostics` 有新的 JSONL，分析器顯示 PIT 沒裝、link 有發佈。
  - 一般 Bot（SAIN／ORBIT 帶的）照常用 link；F12 測試 Bot 的「跟隨玩家」照常跨越。
  - 示範一條新的 Vault（以前沒走過的地方），下一局它會以試用 link 發佈；一般 Bot 自然跨過後 `v2.trial` 記 `crossed`。

## RC180：PIT Fireteam 改成非必要；繞遠路追 Climb、治療卡住後不再 Traversal 兩個問題修正

這版根據 RC179 的 bigmap 實機（raid 20261123-214610，5.2 分鐘，3 個 PIT 隊友用 Core v2，Fika 主機）做，然後接著做 RC180。

**你問的三件事**
- **「一開始的 Climb 有 Bot 繞遠路」**：是 Chris。你走上箱子（走、Climb、跳下），Chris 在後面，之前抄近路切過你繞的一段，所以它在你足跡上的位置（游標）還停在 50 個點之前。BT 從游標量你的足跡有 54.6 m，平地繞過去 44.2 m 比較短，就把這一步交回 PIT 一般跟隨，結果繞了 44 m。其實它離這一步的起點只有 8.6 m。
  - **修正（通用規則，`TrailPolicy.TrailWay`）**：足跡長度取兩者較短的——從游標量的，或是從身體用 NavMesh 走到這一步的起點、再加上這一步之後的足跡（`TrailHost.ViaStep`）。用這局的數字重播：Chris 會走這一步（約 17.5 m），不再繞 44 m。真的比較短的平地路（例如 13.7 m 對 19.3 m）照樣走平地。
- **「受傷的那隻 Bot 補血時動畫卡住，後續所有 Traversal 都不執行」**：也是 Chris。雙腿中彈後拿出醫療品，但治療 mod 的急救每次都失敗（LogOutput.log 有 24 次 `Failed to set in hands med item`），手上一直是醫療控制器到這局結束。動畫卡住是那邊的問題，不是 BT 造成的。BT 的問題是：RC179 起「治療中」BT 就放手，而這個「治療中」從 189 秒一直持續到結束，所以 Chris 再也沒有跑過任何一步；PIT 照樣帶著它跑了好幾分鐘（100 m 以上，還被傳送）。
  - **修正（通用規則，`PitFollowerPolicy.MedicalStale`）**：手上的醫療控制器維持 12 秒以上、而且身體從開始的地方被移動 3 m 以上，就不再當作治療中，記一次 `v2.pit.medicalStale`。站著治療多久都還是治療中；換過新的醫療品就重新計算。這局 Chris 從 189 秒開始「治療中」、228 秒起被 PIT 帶著走；照新規則它在 230 秒左右恢復，不是等到結束。
- **「PIT Fireteam 1.1.3」**：比對了 1.1.2 與 1.1.3 的原始碼。只改了隊友生成（不再 8 秒逾時，會一直等到隊友真的生成——上一局 Knight 的 `Follower registration timed out` 就是這個，1.1.3 修好了）和手勢選單的位置。BT 用到的成員（隊友名單、指令、治療、F4 集合、FollowAction、設定）都沒有變，**不用改**。隊友可能比較晚才註冊，BT 本來就每 0.12 秒重找一次。

**這局的事實**
- 跨越 28 次，全部成功：Walk 16、Vault／Climb 10、Drop 2。卡住超過 8 秒 0 次，自動傳送 0 次，看門狗 0 次。
- 私有 link：102 條全部發佈，leak 0 次。排隊等待 p90 1.85 秒（達標）。
- 「玩家在動、隊友沒動」：Ghost 1.9 %、Chris 4.5 %、Leon 3.2 %（扣掉你傳送的那秒 2.9 %）。Chris 沒達標，幾乎都是上面治療卡住那段。
- 主執行緒平均 0.237 ms；最慢的一幀 621 ms 在開局，跟之前一樣。LogOutput.log 沒有 BT 的錯誤。

**RC180：PIT Fireteam 改成非必要（你 2026-11-23 的新目標）**

分析結果：RC179 以前，BT 的「這一局」是從第一個 PIT 隊友出現開始、最後一個隊友消失 3 秒後結束。沒裝 PIT 時這一局根本不會開始：不錄你的示範、沒有 JSONL、不發佈 link、一般 Bot 也沒有代理。另外有一個類別直接用到 BigBrain 的型別。
- **這一局怎麼開始和結束**（`CoreV2/Host/RaidLifecycle.cs`，純規則 `RaidLifecyclePolicy`）：你活著、Traversal 開著、這台是 Fika 主機或沒裝 Fika，這一局就開始。你死掉或離開、關掉 Traversal、變成 Fika 用戶端時結束；換地圖就開始新的一局。隊友出現或消失都不會結束這一局。
- **Fika 只有主機學習與發佈**：用戶端不跑（以前也沒跑，只是沒寫成規則）。`IsServer` 照名稱讀，每 5 秒讀一次。
- **不再參照 BigBrain**：PIT 的 `FollowAction` 是不是 BigBrain 的 logic，改成照基底型別的名稱判斷；它的 Bot 照成員名稱與型別找。QA 檢查建好的 DLL 沒有參照任何其他 mod（BigBrain、PIT、SAIN、ORBIT、Fika、QuestingBots、LootingBots、ABPS），所以這些 mod 更新或沒裝都不影響載入。
- **F12 文字**：測試工具不再說 link 與「跟隨玩家」需要 PIT 隊友。
- **還沒做的**：沒有隊友時，你的新示範要怎麼證明一般 Bot 走得過——選了「試用 link」，在 RC181 做。在那之前，沒裝 PIT 時已經學過、證明過的 link 照常發佈給一般 Bot 用，你的示範照常錄下來。
- **QA 第 91 節**：這一局的 32 種組合與模擬幾幀、DLL 不參照其他 mod、治療卡住的規則與這局的重播、繞遠路的規則與這局的數字、規則程式裡沒有地圖或地點名稱。

**目前進度與還剩多少**
- 退役清單 12 項，完成 10 項。PIT 非必要：RC180 完成基礎。
- **RC181**：試用 link（沒有隊友時，新示範在一般 Bot 身上試用、成功夠多次才轉成正式的）。
- **RC182**：玩家示範的學習（第 12 項）與足跡（第 13 項 B 群）。
- **RC183**：讓路與 PIT 相容層改成 Core v2 自己的版本（第 13 項 A、C 群）。
- 移除舊核心：RC183 之後連續 2 個 RC 沒有「需要切回舊核心」的回報，最快 RC186。

**實機要確認的事**
- **有 PIT（任一張地圖，3 分鐘以上）**：
  - 走一段上箱子、跳下的路，讓隊友落後一點再跟：不應繞平地去追（log 的 `v2.trail.summary` 會有 `viaStepShorter`）。
  - 讓一個隊友受傷治療：正常治療時照 RC179 不走 link；如果又遇到治療 mod 卡住，它被 PIT 帶著走 3 m、12 秒後會有 `v2.pit.medicalStale`，之後照常跨越。
  - 其餘跟 RC179 一樣（Walk、Drop、Vault、Climb、Jump、F4）。
- **沒有 PIT（把 PIT Fireteam 的 DLL 移出 plugins，再開一局）**：
  - 遊戲照常載入，LogOutput.log 沒有 BT 的錯誤。
  - 這一局照樣開始：`BepInEx/plugins/BotTraversal/Diagnostics` 有新的 JSONL；分析器顯示 PIT 沒裝、link 有發佈。
  - 一般 Bot（SAIN／ORBIT 帶的）照常用 link；F12 測試 Bot 的「跟隨玩家」照常跨越。
  - 你走過的 Vault／Climb 照常記錄（JSONL 有你的示範）。新示範要到 RC181 才會在沒有隊友時被證明，這局不用看。

## RC179：治療中不再被 BT 帶過 link；移動寫入權限與防拉回 patch 改由 Core v2 擁有

這版根據 RC178 的 bigmap 實機（raid 20261123-113711，5.8 分鐘，3 個 PIT 隊友用 Core v2）做。

**你問的兩件事**
- **「有一隻 Bot 好像掉出地圖外」**：是 Knight。LogOutput.log 在開局前（BT 的診斷開始之前）有一行 PIT 自己的錯誤：`[FollowerSpawn] Setup failed for Knight: System.TimeoutException: Follower registration timed out`。PIT 生成 Knight 時登記逾時，Knight 沒有成為隊友，BT 從頭到尾沒看到它（這局 BT 只管 Ghost、Chris、Leon 三個）。所以這不是 BT 造成的；如果再發生，建議回報給 PIT。BT 管的三個隊友沒有任何掉出地圖的紀錄，唯一的大落差是你按 F4 集合時的傳送，每次都重新接上 NavMesh。
- **「PIT 下指令跟補血時看起來還是會執行 BT」**：
  - **下指令（原地待命）**：234.5 秒那次，三個隊友正在跨越或排隊。正在跨越的（Ghost、Chris）照規則把這次跨越做完才交還，這是故意的（半路停在障礙物上更糟）。Leon 原本排在 BT 的隊伍裡，指令一來就被放掉；之後它自己的路線（PIT 指令讓它走的那段）經過同一條 link，所以又跨了一次。PIT 指令期間 Bot 自己的路可以走 link 是 RC172b2 起的設計，不然下指令走到點時會卡在障礙物前。這部分不改。
  - **補血**：這是真的問題。263.9 秒 Chris 開始治療時，BT 正讓它追你（chase），agent 正在看這條路上的一條 link（Tracking #195）。BT 放掉了 chase，但只結束「足跡上的那一步」，這種看著路線上 link 的工作沒被結束；交還 BotMover 又要等 agent 空下來，所以 Chris 一邊治療一邊沿 BT 已經放掉的目的地走，跨過 #195，還排隊等 #89。
  - **修正（通用規則，`PitFollowerPolicy.HoldEndsAgentWork`）**：PIT 的暫停分兩種。
    - PIT 指令：Bot 自己的路可以走 link，所以只結束 BT 足跡上的那一步（不變）。
    - 其他（治療、API 暫停、死亡）：Bot 自己的路不能走 link，所以 agent 手上所有沒在進行中的工作（看著的 link、排的隊）都結束；已經在跨越中的照樣做完。
    - 治療一開始，戰鬥後保留的那 5 秒「自己路線可以走 link」的寬限也一起結束（`KeepsOwnLinkGrace`）。
    - 用這局的情況重播：Chris 的治療會立刻結束 #195 的工作，交還 BotMover 讓 PIT 停下它；Leon 的待命指令不受影響。

**這局的事實**
- 跨越 94 次，全部成功：Walk 71、Drop 9、Jump 1、Vault／Climb 13。
- 卡住超過 8 秒 0 次，自動傳送 0 次，看門狗第一階段 1 次。
- 私有 link：100 條全部發佈，leak 0 次。
- 排隊等待 p90 2.59 秒，**這次達標**（目標 3 秒以下，RC178 是 3.62 秒）。
- 「玩家在動、隊友沒動」：Ghost 2.6 %、Chris 3.2 %、Leon 4.3 %（扣掉你自己傳送的那幾秒 3.7 %）。Leon 這項還沒達標。
- 主執行緒平均 0.260 ms；最慢的一幀 608 ms 在開局，跟之前一樣。
- 你按了 9 次 F4 集合，三個隊友每次都重新接上。LogOutput.log 沒有 BT 的錯誤。
- RC178 搬過的部分（PIT 環境、傳送位置、每幀分派）在實機上沒有問題：PIT 指令、治療、F4 都有記錄。

**舊核心退役第三步（`docs/CoreV2-LegacyRetirement_zh-TW.md` 第 4、5 項）**

這一步是「Core v2 定義介面，舊核心登記進來」。Core v2 的程式裡不再出現舊的寫入權限、控制點編號或防拉回規則。
- **移動寫入權限（第 4 項，`MovementWriters`）**：
  - Core v2 寫移動只經過這一道門：讓路、慣性延續、`Player.Move`、停下 BotMover、設定速度、傳送緩衝期結束時解除暫停。
  - 舊核心寫一個實作（`LegacyMovementWriterSource`）登記進來，每個方法就是 Core v2 原本自己呼叫的那一行，已審核的控制點每個仍只用一次。
  - 寫入者的 8 種名稱與數字不變，log 讀起來一樣。慣性延續什麼時候能寫，改成純規則，32 種組合跟原本相同。
- **防拉回 patch（第 5 項，`MoverPullBackGuard`）**：
  - 跨越途中身體不在 NavMesh 上時，不讓 BotMover 把它拉回去。五個寫入點改由 Core v2 patch，目標照名稱找，找不到就記一行、不攔，不看版本。
  - Core v2 的 agent 擁有這個 mover 時直接擋；否則才問舊核心自己的判斷（`LegacyPullBackSource`）。出錯時照常放行，訊息跟原本一字不差。
  - 舊的五個 `FollowerTraversalTest*Patch` 類別刪除。
- **第 13 項盤點**：Core v2 還直接問舊核心的地方共 39 處，分成五群：
  - 讓路的資格與優先順序：Core v2 的隊友也會用到 → RC181 做 Core v2 的版本。
  - 玩家足跡與學習把關：Core v2 的跟隨就靠它 → RC180 跟學習一起搬。
  - PIT 相容層（PIT 有沒有掛上、F4 集合是否在進行）：會用到 → RC181。
  - 輸出 session：移除舊核心時。
  - 其餘（看門狗、移動跟隨、探針等的舊核心分支）：只給舊核心的隊友，移除時一起刪。
- **QA 第 90 節**：上面的治療規則（含這局的重播）、Core v2 不再提到舊的寫入權限與防拉回規則、寫入者數字與慣性規則跟原本相同、兩個實作逐一轉給原本的呼叫、五個 patch 的目標與訊息不變。

**目前進度與還剩多少**
- 退役清單 12 項，完成 10 項（RC177 五項、RC178 三項、RC179 兩項）。
- 還剩：
  - **RC180**：玩家示範的學習（第 12 項）與足跡（第 13 項 B 群）。難度最高。
  - **RC181**：讓路與 PIT 相容層改成 Core v2 自己的版本（第 13 項 A、C 群）。
  - 移除舊核心：RC181 之後連續 2 個 RC 沒有「需要切回舊核心」的回報，最快 RC184（比上次估的晚一個 RC，因為盤點發現 A、C 兩群 Core v2 的隊友也要用）。

**實機要確認的事（任一張地圖，3 分鐘以上，PIT 隊友）**
- **治療**：讓一個隊友受傷、自己治療，最好是在它追你、前面有 link 的時候。治療那幾秒它不應再走過 link，也不應排隊；log 裡 `v2.pit.hold` 的 `medical` 開始後，`v2.agent.release` 或 `v2.agent.finishing` 的原因會是 `pitHold:medical`。
- **跨越**：Walk、Drop、Vault、Climb、Jump、蹲姿各跨過一次以上；過程中不應被拉回起點，`Movement writer rejected` 不應變多。
- **讓路**：隊友擠在一起時會互相讓開（讓路的寫入現在經過 `MovementWriters`）。
- **F4 集合**：按一次以上，隊友落在你附近，之後照常跟。
- 其餘應該跟 RC178 一樣，分析器各節都要有數字。LogOutput.log 不應出現 `[MoverPullBackGuard]` 的警告。

## RC178：傳送位置、PIT 環境、Fika 同步與每幀分派改由 Core v2 擁有

這版根據 RC177 的 bigmap 實機（raid 20261123-102406，5.5 分鐘，4 個 PIT 隊友全用 Core v2）做。這局沒有 BT 的錯誤，RC177 搬過的部分在實機上跟之前一樣，所以照計畫做舊核心退役的第二步。隊友的行為不變。

**這局的事實**
- 跨越 113 次，自然失敗 0 次：Drop 23、Jump 5、Vault／Climb 13、Walk 72。
- 卡住超過 8 秒 0 次，自動傳送 0 次。看門狗第一階段 3 次，都是 `nothingHeld`，之後自己恢復。
- 私有 link：101 條全部發佈，開局探針是 `privateLinkFeasible`。一般 NavMesh 接不起來的 18 次中，15 次靠 link 接起來。leak 0 次。
- RC177 的搬移在實機上沒有問題：
  - JSONL 裡的步態是「PIT's own hysteresis」，跟 LogOutput.log 那一行一致。
  - 事件種類 154 種，分析器每一節都有數字。
- 主執行緒平均 0.300 ms。最慢的一幀 649.9 ms 在開局，跟之前一樣，主要是舊核心的 `startRaid` 308.8 ms，其次是門 71 ms、NavMesh 44.9 ms。
- LogOutput.log 沒有 BT 的錯誤，只有另一個 mod 的。你按了 6 次 F4 集合，都有記錄。

**沒達標的兩項（驗收矩陣，跟 RC177 一樣是排隊效率）**
- 「玩家在動、隊友沒動」最差的是 Chris，4.0 %（目標 3 % 以下）。扣掉你自己傳送的那幾秒還是 4.0 %。其他三人：Ghost 3.4 %（扣掉後 3.1 %）、Leon 3.1 %、Knight 2.5 %。
- 排隊等待的 p90 是 3.62 秒（目標 3 秒以下）。
- 切換條件仍是 `not met`。照你 2026-11-23 的決定（Keep All），預設維持 `All`，這個決定也記在退役計畫裡。

**舊核心退役第二步（`docs/CoreV2-LegacyRetirement_zh-TW.md` 第 3、6、7、10 項）**

這一步改成「Core v2 擁有，舊核心改呼叫 Core v2」。程式本體搬到 `CoreV2`，舊核心原本的類別名稱留下來當轉接，所以舊核心約 250 個呼叫點一個都沒改。
- **PIT 環境（第 6 項，`PitEnvironment`）**：
  - 包括：外掛登記的提供者（PIT 指令、F12 穿越許可、傳送通知、手榴彈、生存威脅）、每局的隊友登記表、隊友紀錄（傳送緩衝期 1.25 秒、PIT 指令）、PIT 指令的 14 種名稱、治療中的判斷。
  - 警告訊息、時間、數字都跟原本一樣。
  - 只剩一行還經過舊核心：傳送緩衝期結束時解除 BotMover 暫停，走的是舊的移動寫入權限，RC179 搬。
- **傳送位置（第 3 項，`SafeSpots`／`SafeSpotPolicy`）**：
  - 包括：F4 集合點、自救最後一步的安全點、各種錨點的檢查。環的半徑與角度、膠囊尺寸、距離都改成純規則，可以離線測試。
  - 拒絕時的 log 行跟原本一樣。
  - AI 輔助碰撞體只看名稱前綴，所有地圖通用。
- **Fika 同步（第 7 項）**：Vault 橋接的檔案搬到 `CoreV2/Api`。公開的類別名稱、命名空間、事件與欄位都沒變，已經寫好的 Fika 轉接外掛不必改。
- **更新順序（第 10 項，`BotUpdateHub`）**：plugin 每幀的隊友掃描與逐個 Bot 的更新分派改由 Core v2 負責，舊核心用原本的名稱訂閱。
- **沒搬的部分與原因**：
  - JSONL session 與黑盒快照：一局只有一個檔，舊核心從幾百個地方寫進去，留到移除舊核心時一起搬。Core v2 只透過 `V2Log` 的兩行碰到它。RC177 寫的「RC178 搬 session」是錯的，已在文件中更正。
  - 舊核心的開局、結束與每幀：只要舊核心還在就要呼叫。
  - 玩家足跡的序號：屬於學習（RC180）。
  - 測試工具讀的防拉回判斷：屬於 RC179。
- **QA 第 89 節**：
  - Core v2 不再直接用這幾項的舊名稱，舊名稱的每個方法都要轉給 Core v2。
  - 跟原本的規則比對：指令 24 個數字、治療判斷 63 組輸入、集合點與目的地環的 144 個角度，答案都要相同。
  - Fika 公開介面不變；搬過去的程式沒有地圖名稱；舊核心的 runtime 沒有新增東西。

**目前進度與還剩多少**
- 退役清單 12 項，完成 8 項（RC177 五項、RC178 三項）。第 10 項能搬的都搬了，剩下的部分跟後面幾項綁在一起。
- 還剩 2 個搬移 RC：
  - **RC179**：移動寫入權限與防拉回 patch（第 4、5 項）。難度高。
  - **RC180**：玩家示範的學習（第 12 項）。難度最高。
- 新發現、清單原本沒列的第 13 項：混合模式下詢問舊核心狀態的約 20 處（讓路資格、看門狗、移動跟隨對舊核心隊友的處理等）。大多是只在舊核心管隊友時才走的分支。RC179 先逐一核對。
- 之後：連續 2 個 RC 沒有「需要切回舊核心」的回報，就做移除舊核心的 RC（最快 RC183）。

**實機要確認的事（任一張地圖，3 分鐘以上，4 個 PIT 隊友）**
- **F4 集合**：按一次以上，隊友都落在你附近、彼此不重疊。LogOutput.log 不應出現 BT 的錯誤。`[NavRecovery][TeleportCandidateRejected]` 是正常的資訊行，意思是某個候選點被擋住、改試下一個。
- **治療中**：讓一個隊友受傷、自己治療。治療那幾秒不應被 BT 帶去跨越。
- **PIT 指令**：下一次「原地待命」或「移動到點」，隊友照 PIT 的指令做、不被 BT 拉走；取消後照常跟。
- **Fika（如果你有玩）**：兩人同局一局，對方看到的隊友 Vault 動作要正常。
- 其餘行為應該跟 RC177 完全一樣，分析器各節都要有數字。

## RC177：Core v2 改用自己的輸出、隊友名單與純規則；撤回 link agent type

這版根據 RC176a 的 bigmap 實機（raid 20261122-224327，7.3 分鐘，4 個 PIT 隊友，已移除 FumsCustoms）做。這局沒有 BT 的錯誤，跨越與 link 都正常，所以這版照路線圖做舊核心退役的第一步，並撤回只為 FumsCustoms 做的修改。隊友的行為不變。

**這局的事實**
- 私有 link：101 條全部發佈，0 條失敗；7 條因為一般 NavMesh 本來就走同一條路而省略。開局探針是 `privateLinkFeasible`，用的是 agent type 0。
- 一般 NavMesh 找不到完整路徑的 23 次中，22 次靠 link 接起來。
- 卡住 0 次，看門狗傳送 0 次。跨越 126 次，自然失敗 0 次。
- RC176a 的兩個修正都有效：被當成來回丟掉的示範 0 筆；`v2.trail.onMeshDetour` 0 筆，也就是沒有再出現「玩家走在 NavMesh 上、隊友繞遠路」。
- 20 次傳送都是你自己隊伍的傳送（153～403 秒之間，每次 100～350 m）。
- LogOutput.log 沒有 BT 的錯誤，只有 Fika 與另一個 mod 的。

**沒達標的兩項（驗收矩陣）**
- 「玩家在動、隊友沒動」最差的是 Ghost，4.8 %（目標 3 % 以下）。
  - 其中 3 個樣本是你自己傳送的那一秒，隊友不可能跟上。分析器現在把它另外列出（見下面）。扣掉後是 4.1 %，還是沒達標。
  - 其餘大多是排隊：隊友在 link 前等前面的人，每次 2 秒左右。
- 排隊等待的 p90 是 3.66 秒（目標 3 秒以下）。
  - 最長的是 WalkThrough #197（10.35 m 的通道），4 個隊友依序等了 0／4.7／8.5／12.6 秒。它的出口在 Jump #89 的助跑區裡，所以照 RC173n 的規則一次只放一個人過。
  - 其他較長的：Climb 1000038 最長 6.85 秒、DropDown 1000017 6.01 秒、PhysicalCorridor 1000061 4.71 秒。
- 這兩項都是排隊效率，不是可靠度。RC178 之後的實機會繼續看。

**撤回只為 FumsCustoms 做的修改（RC176a 第一項）**
- 撤回：link 的 agent type 解析（`LinkAgentTypePolicy`、`LinkAgentTypes`，兩個檔案已刪除）。`PrivateLinkPublisher` 與 `NavLinkProbe` 回到 RC176 的版本：link 用 agent type 0 發佈，探針只試第一個 agent type。`link.publish` 的 `agentTypes`、`v2.trail.onMeshDetour` 的 `surfacesFrom`／`surfacesTo` 也拿掉了。
- 保留（通用，跟那個 mod 無關）：
  - 「來回」要第二筆方向相反（`TrailPolicy.PointsBack`）。
  - 玩家走在 NavMesh 上、隊友卻繞遠路時的診斷 `v2.trail.onMeshDetour`（記錄區域與區域成本）。

**舊核心退役第一步（`docs/CoreV2-LegacyRetirement_zh-TW.md` 第 1、2、8、9、11 項）**
- **輸出（`V2Log`）**：Core v2 的 179 個 JSONL 事件與 81 行 BepInEx log 改走自己的 `V2Log`。log 來源跟舊核心是同一個，所以寫到同一個地方。
  - 一局只有一個 JSONL 檔，兩個核心都寫在裡面。所以事件還是交給同一個 session 寫，但 Core v2 只有 `V2Log` 這一個地方碰到它。
  - session 本身（開檔、關檔）跟開局／結束一起在 RC178 搬。
  - 事件種類與內容不變，舊的 log 照樣能分析。
- **隊友名單（`PitFollowers`）**：「誰是玩家的 PIT 隊友」「哪些歸舊核心管」改成 Core v2 自己的一份，逐行照抄舊核心的判斷。plugin 分派每幀更新時也改用這一份。
  - 傳送的緩衝期與 PIT 指令還在舊核心的隊友紀錄裡（RC178 的第 3、6 項）。Core v2 只透過 `PitFollowers` 碰到它們，RC178 只要改這幾行。
- **純規則**：入口前「有沒有牆」的判斷複製到 `WalkPolicy.WallBlocks`。姿勢的常數 RC170 起就已經是 Core v2 自己的。
- **設定與 PIT 步態**：總開關與「PIT 是否用自己的步態」改由 Core v2 自己讀。照成員名稱判斷，不看版本，也不需要編譯時參照 BigBrain。
- **資料型別**：玩家足跡與示範 RC172a 起就已經是 Core v2 自己的，學到的原生參數也是直接讀 JSON。只剩 Fika 的 Vault 事件，跟著它的橋接在 RC178 搬。
- 舊核心在退役前繼續用它自己的那一份。QA 會檢查兩份是不是一樣：
  - 牆的判斷：864 組輸入（含 NaN、無限大、每個門檻的兩側）答案都要相同。
  - 步態契約：32 種組合都要相同。
  - 隊友判斷：程式碼逐行比對。
  - 除了 `V2Log` 與 `PitFollowers`，Core v2 不能再有任何檔案直接用舊核心的這幾樣東西。

**分析器**
- Follow KPI 表多了兩欄：
  - 「of them the player teleported」：那一秒玩家移動超過 15 m（跑步不可能這麼快），也就是你自己傳送的那一秒。
  - 「% without」：扣掉這些樣本後的比例。
- 驗收矩陣仍用原本的 %，跟以前的局比較時口徑一致。

**關於切換條件（請你決定）**
- RC176a 寫的是：「如果 RC176a 的 bigmap 還是沒過，下一版就把預設改回 `None`」。這局沒過（只差上面兩項），驗收矩陣的「RC176 default switch gate」是 `not met`。
- 這版**沒有**改預設，原因：
  - 沒過的兩項是排隊效率。可靠度的指標（卡住、傳送、失敗）這局是 RC172 以來最好的。
  - 紀錄裡也沒有全用舊核心的局，比不出舊核心是不是比較好。
- 預設只影響新安裝的人，你自己的設定是 `All`，改不改都不影響你。要照原本的約定改回 `None`，告訴我即可。

**實機要確認的事**
- 在任一張地圖玩一局 3 分鐘以上（4 個 PIT 隊友）。
  - LogOutput.log 裡 `[BT]` 的訊息要跟之前一樣。
  - 分析器要能完整分析這局的 log，各節都要有數字。
- 這版的行為應該跟 RC176a 完全一樣：link 照樣全部發佈，探針是 `privateLinkFeasible`。

## RC176a：私有 link 的 agent type、來回要看方向、在 NavMesh 上繞遠路的診斷

> RC177：FumsCustoms 移除後，這一節的第一項（link 的 agent type）已撤回，見上面 RC177 一節。第二、三項保留。

這版根據 RC176 的 bigmap 實機（raid 20261122-213046，10.5 分鐘，4 個 PIT 隊友）做。你回報三件事：橋旁的 WalkThrough 正反向各卡住一次後被傳送、火車雙木板兩個方向隊友都繞遠路、小門只有 1 個隊友跟過去。分析後找到三個原因，前兩個已修正，第三個這版先記錄資料。所有規則都是通用的，不針對某張地圖、某個位置或某一條 link。

**這局的事實**
- 驗收矩陣的切換條件沒過：卡住 5 次（4 個隊友都有），看門狗傳送 6 次。
- **這局一條私有 link 都沒發佈**：101 條全部 `selfCheckFailed`。開局 30 秒的探針也一樣，link 加上去了，算路卻不走它。
- 隊友找不到一般 NavMesh 的路、只好追著玩家走的次數有 79 次。

**私有 link 一條都沒發佈（`LinkAgentTypePolicy`、`LinkAgentTypes`、`PrivateLinkPublisher`、`NavLinkProbe`）**
- 原因：這局有另一個 mod 在開局把地圖的 NavMesh 換成自己的。新的 NavMesh 不是用 agent type 0 烘焙的，設定裡有 5 個 agent type。BT 一直用 agent type 0 發佈 link，而 link 只會接到同一個 agent type 的表面上，所以每一條都沒接上。
- 修正：link 的 agent type 改成從實際載入的 NavMesh 找。順序是：
  1. 這局已經成功過的 agent type。
  2. 場景裡 NavMeshAgent 用的 agent type，用的多的先。
  3. NavMesh 設定裡其他的 agent type。
- 只試兩端都有該 agent type 表面的。每個候選都加上 link 跑一次自我檢查（跟 bot 自己一樣，用不指定 agent type 的算路），檢查路徑有走這條 link 就留下，並記住這個 agent type。全部都沒有表面時只試 0，跟以前一樣。
- 只用 Unity 公開的 NavMesh API，不讀其他 mod 或遊戲的任何成員。
- `link.publish` 多了 `agentTypes`：設定裡的、NavMeshAgent 用的、每個 agent type 發佈幾條、要試第二個以上才成功的次數、兩端都沒表面的次數。`navlink.probe` 多了試過哪些、最後用哪一個、起點與終點各 agent type 有沒有表面。

**同方向重複的示範被當成「來回」（`TrailPolicy.RoundTrip`／`PointsBack`）**
- 這局的事實：橋旁的 WalkThrough 去程被記成 #22、#23 兩筆，回程也是兩筆（#24、#25），小門是 #72、#73。每一組都是同一次穿越被記兩次，方向相同、起點差幾個麵包屑。
- 原因：「進去又從同一邊出來」的判斷只看位置：第二筆從第一筆的終點附近開始、在第一筆的起點附近結束。很短的穿越（1～1.6 m）被記兩次時剛好也符合，兩筆都被當成白走，隊友改走一般 NavMesh。一般 NavMesh 不通的地方，隊友就卡在原地，直到看門狗傳送；小門那裡則有 3 個隊友直接繞遠路。
- 修正：第二筆的方向要跟第一筆相反（平面方向的夾角餘弦 −0.5 以下）才算來回。任一筆短於 0.1 m 時看不出方向，照舊只看位置。原本「進去又從同一邊出來」的測試照樣通過。

**火車雙木板：玩家走在 NavMesh 上，隊友卻繞遠路（診斷：`v2.trail.onMeshDetour`）**
- 這局的事實：玩家走上木板、跨過車頂、從另一塊木板下來，每個麵包屑都在 NavMesh 上，所以沒有記成示範。一般 NavMesh 到玩家的路卻有 120～133 m，直線只有 6～15 m，兩個方向的隊友都繞了一大圈。
- 可能的原因有兩個，這局的資料分不出來：
  1. 木板只在某個 agent type 的 NavMesh 表面上，bot 算路用的表面在那裡沒有接起來。
  2. 木板那段的區域成本很高，算路寧可繞遠。
- 這版先記錄：沒有欠的示範、一般 NavMesh 的路比玩家走過的路長 3 倍又多 10 m 時（每個隊友 15 秒最多一次），把玩家走過的麵包屑一對一對算，找出第一對一般 NavMesh 接不起來的位置。記下兩端的座標、各 agent type 有沒有表面、所在區域與區域成本。只記錄，不改變隊友的決定。
- 下一局的資料確定是哪一個原因後，下一版再做通用的修正（例如把這種接不起來的一段當成示範讓隊友照走）。

**關於切換條件**
- RC176 寫的是「沒過就把預設改回 `None`」。這局沒過的原因是上面兩個 Core v2 的錯誤，這版已經修正，所以**預設先維持 `All`**。如果 RC176a 的 bigmap 還是沒過，下一版就改回 `None`。

**實機要確認的事**
- 用 4 個 PIT 隊友在 bigmap 玩一局 3 分鐘以上。
- 分析器 RC176a 一節：
  - `Links published` 要大於 0，`published by type` 會列出用了哪個 agent type。
  - `Probe:` 應該是 `privateLinkFeasible`。
- 橋旁與小門的 WalkThrough：隊友應該跟著穿過去，不再卡住被傳送，也不再繞遠路。分析器的 `Round trips retired` 應該明顯變少。
- 走一次火車雙木板（兩個方向都走）。分析器的 `Detours past an on-mesh trail` 會列出斷在哪裡，請把這局的 log 給我。
- 驗收矩陣的「RC176 default switch gate」應該變成 `met`。

## RC176：PIT 隊友預設改用 Core v2；舊核心退役計畫；驗收矩陣的切換條件

這版是路線圖的 RC176。RC175f 實機（raid 20261122-203015 Interchange，10.3 分鐘）沒有問題：沒有 BT 錯誤，6 次跨越全部成功，驗收矩陣這一格全部達標。唯一一次 `NoAttempt`（Vault #21 走到起點前停住）由 Restage 在 0.57 秒內解決，之後跨過去了。LogOutput.log 裡的錯誤都來自另一個畫面 mod（AmandsGraphics），跟 BT 無關。自動發現的 `tooHigh` 都高於遊戲的 1.72 m；`weakTemplate` 剩下的多半是 1.39～1.47 m 的 Climb，比學過的所有 Climb 都高（最高 1.27 m），沒有經驗可以比，被擋下是對的。

**PIT 隊友預設改用 Core v2（`PitFollowerCoreDefaults`、F12「11 PIT 隊友核心」）**
- 預設值從 `None`（舊核心）改成 `All`（全部 Core v2）。
- 舊核心保留：把「11」改成 `None` 就回到舊核心，不必重開遊戲。
- **你現在的設定不會變**：BepInEx 只在設定檔還沒有這一項時才用預設值。你原本就是 `All`；新安裝的人才會用到新預設。
- 開局的 options 多了 `pitFollowersCoreIs`：`default`（All）、`legacy`（None）或 `custom`（EveryOther）。

**切換條件（`QA/Build-AcceptanceMatrix.py`）**
- 驗收矩陣多了 `core` 欄（v2／legacy／mixed）和「RC176 default switch gate」一節。條件是路線圖寫的：最近連續 3 局（每局 3 分鐘以上）全部達標、涵蓋 2 張地圖、沒有一項比舊核心差。
- 用目前 22 局紀錄算出來的結果：**還沒有達成**。Interchange 連續 3 局都達標，但 bigmap 最近一局夠長的是 RC175 那局，傳送與煞車兩項沒過；之後的 bigmap 只有 1.1 分鐘。紀錄裡也沒有全用舊核心的局可以比。
- 因為預設值不會改掉已經存的設定，這版先切換。**RC176 的驗收就是補一局 bigmap**：如果沒過，下一版把預設改回 `None`，只要改一行。

**舊核心退役計畫（`docs/CoreV2-LegacyRetirement_zh-TW.md`）**
- 列出 Core v2 還在用的 12 項舊核心功能：診斷輸出、隊友名單、傳送、移動寫入權限、防止拉回 NavMesh 的 5 個 patch、PIT 指令與治療判斷、Fika 的 Vault 同步、姿勢規則、玩家示範的學習等。
- 搬移分 4 個 RC（RC177～RC180）：先搬純輸出與純規則，最後才搬學習。
- 全部搬完後，再過 2 個 RC 沒有人需要切回舊核心，才用獨立的 RC 移除舊核心。

**兩個小修正**
- **開局慢 70 ms（`NativeMoveLimitsReader.FindTypeAhead`）**
  - 這局的事實：開局 507 ms，其中 78 ms 是在所有型別裡找遊戲設定的型別。這是 RC175e 加上的，每次開遊戲後的第一局才會發生，之後的局只要 1.4 ms。
  - 修正：改在背景的 JIT 預熱執行緒先找好（只用反射，不讀遊戲的任何值），開局只讀設定的值。找到的型別如果開局時讀不到，就照原本的方式全部找一次。一樣只用成員名稱找，不寫死版本。
- **重複的 DropDown 被當成失敗（`PrivateLinkPublisher`、`LinkRules.SameWayReason`）**
  - 這局的事實：DropDown #12 被記成 `selfCheckFailed`。它跟先發佈的 DropDown #5 幾乎是同一條路（兩端只差 0.25 m），檢查路徑走了 #5。
  - 修正：檢查路徑走的是另一條已發佈的 link 時，記成 `sameWayPublished`（內容寫出是哪一條），不算失敗。`link.publish` 多了 `sameWay` 的數量。

**實機要確認的事**
- 隊友照常跟隨，跟 RC175f 一樣。
- 這版的驗收：用 4 個 PIT 隊友在 bigmap 玩一局 3 分鐘以上，然後跑一次驗收矩陣：

```powershell
python -I QA/Build-AcceptanceMatrix.py "D:\Games\SIT_DIR\SPT AKI 4.1.6\BepInEx\plugins\BotTraversal\Data\Logs" --out QA/AcceptanceMatrix.md
```

  「RC176 default switch gate」一節應該變成 `met`。
- 開遊戲後的第一局：分析器 RC176 一節的 `Game settings type: found ahead True`，`scans left to the raid start 0`，開局的 template 部分應該在 15 ms 以下。
- 分析器 RC176 一節的 `PIT followers core` 應該是 `All (default)`。

## RC175f：自動發現只要同動作有夠強的模板就收下；Climb 比對時不看頂端深度；太高改照遊戲自己的攀爬高度

這版根據 RC175e 實機（raid 20261122-192804 Interchange）做。RC175e 實機確認正常：沙袋正前方出現綠色的 `= Climb … (known) ->`，兩端變成 `? Climb`。這局沒有 BT 錯誤，所有跨越都成功，中途的傳送都是你自己按 PIT 的 F4。這版處理的是同一局裡探測被拒的原因。所有規則都是通用的：不針對某張地圖、某個位置、某個物件或某一條 link。

**「模板不夠強」被拒（`Generalizer.PreferStrong`、`DiscoveryScanner`）**
- 這局的事實：`weakTemplate` 被拒 24 次。記錄下來的 19 筆大多是 Climb，而且差一點點：最接近的模板是一個只有 13 次紀錄的小模板（12 次成功，估計 0.896，門檻 0.9），旁邊明明有一個 284 次全成功的 Climb 模板，相似度也夠（0.8 以上）。被拒的有沙袋牆（1.05～1.2 m）、歐式桶（1.04～1.07 m）、停著的車（0.78～1.06 m）、棧板上的桶子（0.96 m），還有 1.21 m、1.34 m 的障礙物等。
- 原因：方案只挑分數最高的那一個模板，自動發現再要求「這一個」模板相似度和估計都過門檻。分數最高的剛好是一個小模板時，就算有別的強模板也會被拒。
- 修正：分數最高的模板不夠強時，再看同一個動作的其他模板；有相似度和估計都過門檻的，就用其中分數最高的那個，這個發現就收下。只影響自動發現；卡住時的救援方案照舊用分數最高的模板。

**Climb 比對時不看頂端深度（`NativeMovePolicy.LengthMatters`、`Generalizer.SignatureFor`）**
- 這局的事實：上面那 19 筆裡，有 15 筆是頂端比模板深很多或淺很多的 Climb（例如深 0.46 m 對上 0.1 m 的模板）。
- 原因：比對模板時，頂端沿行進方向的深度佔 15% 權重。可是遊戲的 Climb 允許的深度是 10 m，探測最多只量到 1.5 m。對 Climb 來說，深度跟這個動作做不做得到無關，卻會把相似度拉低。
- 修正：只有遊戲會用深度限制的動作才比深度：Vault（0.41 m）照舊比，Climb 不比。Climb 的深度上限開局時也從遊戲讀（`ClimbSettings` → `MoveRestrictions` → `MaxLength`，用成員名稱找，不寫死版本）。如果讀到的上限比探測能量的 1.5 m 還短，Climb 也會比深度。
- 模擬這局的 19 筆：只改模板挑選能救回 4 筆，兩項一起改能救回 15 筆。

**太高（`NativeMovePolicy.TooHigh`／`ClimbCeiling`、`Generalizer.StrategyFor`）**
- 這局的事實：`tooHigh` 被拒 108 次，其中 19 筆高 1.5～1.72 m。這局開局從遊戲讀到的攀爬高度上限是 1.72 m（`rc175e.nativeLimits.climbMaxHeight`）。
- 原因：「太高」原本寫死 1.5 m，沒有照遊戲自己的上限。
- 修正：超過遊戲自己的攀爬高度才算太高。為了保險，這個門檻不會低於原本的 1.5 m：如果沒讀到遊戲的值（出廠預設 1.31 m），也不會拒絕以前收得下的障礙物。救援方案也一起用這條規則。

**新的紀錄**
- `v2.discovery` 多了 `switched`（用的是分數最高以外的強模板）；`rc175.discovery` 多了 `strongerTemplates`；`rc175e.nativeLimits` 多了 `climbMaxLength`。
- 分析器新增「RC175f Strong template of the action, Climb without the top length, the game's climb height」一節。

**實機要確認的事**
- F12 測試工具 19 開著，到這局被拒的那幾種障礙物前走一圈：沙袋牆、歐式桶、停著的車、1.2～1.35 m 的障礙物。應該會出現 `? Climb` 標籤；分析器 RC175f 一節的 `Finds kept by a strong template` 應該大於 0。
- 1.5～1.7 m 的障礙物：頂端能站的話，應該會出現 `? Climb`，不再被判 `tooHigh`。分析器那一節的 `tooHigh at or under the climb height` 應該沒有。
- 分析器 RC175f 一節的 `Climb limits` 應該寫 `source game`。

## RC175e：Vault 還是 Climb 改照遊戲自己的限制判斷；已經學過的 link 也標出來；落地點多找幾個位置

這版修 RC175d 實機（raid 20261122-154702 Interchange）回報的兩個問題：「截圖中的沙袋只有邊邊的兩面有 Vault，我正前方的卻沒有」「這個高度應該要是 Climb 才對」。RC175d 的「兩面都標」實機確認正常；ORBIT Takeover、廂型車、立交橋這版沒有動。所有規則都是通用的：不針對某張地圖、某個位置、某個物件或某一條 link。

**正前方沒有標（`DiscoveryScanner.ShowKnown`、`DiscoveryPolicy.KnownLabel`、`DebugOverlay`）**
- 這局的事實：截圖那一刻（07:49:48）你站在 (-178.85, -115.3) 面向東。正前方那一面早就有兩條學過的 **Climb** link，一條往東、一條往西（`641b…`、`d263…`，是你在 RC175c 那局自己爬過留下的）。這一局在那附近的探測有 82 次被判 `nearKnownLink`（離已知 link 2 m 內、同方向，不再重複標）。
- 原因：「已經有 link 就不重複標」本身沒錯，但畫面只畫 `?` 開頭的新發現，已知的 link 不畫，看起來就像漏標。
- 修正：擋下探測的已知 link 也畫出來，綠色的 `= Climb 1.16 m (known) ->`，畫在跨過去的那一側，所以兩個方向是兩個標籤。每條只記一次 `v2.discovery.known`（編號、動作、高度、兩端、障礙物）。

**這個高度應該是 Climb（`NativeMovePolicy`、`NativeMoveLimitsReader`、`Generalizer.StrategyFor`／`ClimbsOver`／`SignatureFor`、`RescueEdges.Build`）**
- 這局的事實：兩個 `?` 標籤量到高 1.15／1.20 m、深 0.46 m，判成 Vault（模板 `Vault/h5/l-1`）。
- 原因：原本只看落地點：落地點跟頂端差不多高才算 Climb，其他一律 Vault。遊戲自己不是這樣判斷的。它的全域設定（SPT 的 `globals.json`）寫著：Vault 最多 1.10 m 高、頂端最多 0.41 m 深；超過就是 Climb（最高 1.31 m）。學過的資料也一樣：所有 Vault 模板都在 1.08 m 以下、深 0.2 m 以下；1.14～1.27 m 的全是 Climb。
- 修正：
  - 量到的障礙物照遊戲自己的限制判斷：超過 Vault 的高度或深度就是 Climb。這局的 0.9 m 道路護欄（深 0.26 m）仍是 Vault，1.15～1.2 m 的就變成 Climb。
  - 這些限制在開局時從遊戲讀，用成員名稱找（`VaultingSettings` → `MovesSettings` → `VaultSettings`／`ClimbSettings` → `MoveRestrictions` → `MaxHeight`／`MaxLength`），不寫死類別名稱或遊戲版本。找不到的那一項用遊戲出廠的值，summary 會寫出來源（`rc175e.nativeLimits.source`：`game`、`game+default` 或 `default`）。
  - 爬過去再下來的 Climb（落地點比頂端低、在 NavMesh 上，頂端不在 NavMesh 上）：比對模板時不看落地高度。原因：Climb 這個動作停在頂端，下來是動作之後的事；不這樣做，相似度會掉到 0.6 左右（模板的 Climb 都落在頂端），又被判 `weakTemplate`。這種 Climb 的終點設在落地點，跟你自己爬過這個沙袋學到的 Climb link 一樣，兩端都在地面。
  - 爬上去站在頂端的 Climb 跟原本一樣，終點在頂端。

**落地點只看一個位置（`ObstacleTopPolicy.LandingPasts`／`Landable`／`PickLanding`、`ObstacleProbe.Measure`）**
- 這局的事實：`plan:landingOffNavMesh` 74 次、`plan:topOffNavMesh` 16 次。例如有一面的落地點量到 2.13 m 高：那是後面 1 m 處一個更高的障礙物的頂端，不是地面。
- 修正：落地點依序找頂端後 0.6 m（跟原本一樣）、0.3、0.9、1.2 m。取第一個在 NavMesh 上、而且沒有比頂端高出 0.5 m 以上的點；都不符合就跟原本一樣用 0.6 m 那一個，被拒的原因照舊寫出來。這條規則救援（卡住時的現場方案）也一起用。
- 新的紀錄：`v2.discovery.plan` 多了 `headroom`、`topOnNavMesh`、`landingOnNavMesh`、`landingTry`（第幾個位置找到落地點）；`v2.discovery` 多了 `over`（爬過去再下來）、`landingTry`、`headroom`。`rc175.discovery` 多了 `knownShown`、`climbsOver`、`landingsFurther`。`v2.discovery.plan` 的上限從 120 提高到 200（這局在 302 秒就用完了）。
- 分析器新增「RC175e Vault or Climb by the game's limits, landing tries, known links shown」一節。

**實機要確認的事**
- F12 測試工具 19 開著，走到這次截圖的沙袋前：正前方會出現綠色的 `= Climb … (known) ->`（已經學過的），兩端原本的 `? Vault` 變成 `? Climb`。
- 分析器 RC175e 一節的 `Game limits` 應該是 `source game, read`。如果是 `default`，代表遊戲裡沒找到那些成員名稱，請把 log 給我。
- 其他障礙物：1.1 m 以下、薄的照樣是 Vault；比較高或比較深的變成 Climb。

## RC175d：自動發現在障礙物的邊緣、兩個障礙物的接縫也量得到；被拒過一次不再封住整個障礙物；斜著探到時改成正對著量

這版修 RC175c 實機（raid 20261122-144956 Interchange）回報的問題：「很多障礙物都沒標到，而且一樣只有單面會標到」。RC175c 的另外三項（ORBIT Takeover 的測試 Bot 照 BT 指令走、廂型車南往北從車內穿過、立交橋 Climb + Climb + DropDown）實機確認正常，這版沒有動。所有規則都是通用的：不針對某張地圖、某個位置、某個物件或某一條 link。

**自動發現漏標、只標一面（`DiscoveryShapePolicy.WindowCentre`、`DiscoveryPolicy.ShapeCell`／`Squares`、`ObstacleProbe.MeasureShape`、`DiscoveryScanner`）**
- 這局的事實：你在 188～300 秒沿著第一排障礙物的兩側都走過（西側 x≈-197.8、東側 x≈-195），整排只標到 1 個。整局 3461 次探測只找到 6 個；能形成方案的 812 次裡，有 331 次是 `shapeSeen`（沒量就拒絕），形狀規則拒絕 61 次（`narrow` 45）。
- 原因：
  1. 形狀規則要求「打到的那一點左右各 0.3 m 都還是正面」。探測打在障礙物的尾端、或兩個障礙物的接縫附近，就有一邊打空，整個被當成太窄。
  2. 被拒的結果記在「2 m 格子 × 世界方向 × 障礙物」上，之後同一個障礙物、同一個方向在那 2 m 內的探測全部不量就拒絕。第一次碰巧打在尾端，這一面就再也標不到——這就是「只有單面」的主要原因。
  3. 玩家身邊那一圈的探測方向是相對玩家的，常常斜著打到正面；側面射線沿著斜的方向打，更容易打空。
- 修正：
  - 側面改成在 −0.6、−0.3、+0.3、+0.6 m 各打一條（加上打到的那一點共五條）。只要有連續三條在正面上（0.6 m，一個身體寬）就夠寬：能以打到的點為中心就用中心，不能就往有正面的那一邊挪 0.3 m。頂端是否平整、旁邊有沒有更高的、身體過不過得去，都改成在這一段上量。
  - 被形狀規則拒絕後，只封住 0.5 m 的小格子（原本是找到結果用的 2 m 格子），同一個障礙物的其他位置照樣會量。
  - 探測方向和正面法線差超過 20 度時，從同一個起點正對著正面再量一次，用正對的結果判斷。
  - 每側射線的角度補償，改成依它自己離中心的距離計算。
- 新的紀錄（每局有上限，給下一次分析用）：
  - `v2.discovery.shape`：每次形狀拒絕的原因、障礙物、方向，以及五條側面射線的結果（例如 `..ooo`）；
  - `v2.discovery.plan`：方案被拒的原因（模板太弱、太高、頂端不在 NavMesh……），每個 2 m 格子、方向、原因只記一次；
  - `v2.discovery.followUp`：每次追加探測（另一面、左右）的結果。
- `rc175.discovery` 多了 `squared`（改成正對著量的次數）、`offCentre`（往旁邊挪 0.3 m 才夠寬的結果數）、`traces`；`v2.discovery` 的 `shape` 多了 `rays`、`centre`。
- 分析器新增「RC175d Discovery shape window and single-probe traces」一節。

**還沒解決、要看下一局紀錄才能判斷的**
- 這局還有 `weakTemplate` 183 次、`plan:tooHigh` 176 次、`plan:topOffNavMesh` 162 次。這些是「量到了，但跟學過的模板不夠像」「太高」「爬上去的頂端不能站」，不一定是錯的。這局的紀錄沒有記是哪些障礙物，所以這版先加上 `v2.discovery.plan`；下一局有了紀錄，才能判斷哪些應該要標。

**實機要確認的事**
- F12 測試工具 19 開著，沿著一排障礙物兩側各走一次：整排每一個都標到，而且兩面都有。
- 如果還是有漏的：把 log 給我。分析器的 RC175d 一節會列出漏的是被哪條規則擋下（`v2.discovery.shape` 的 `rays`、`v2.discovery.plan` 的 `why`）。
- 其餘（ORBIT Takeover、廂型車、立交橋）照舊正常。

## RC175c：自動發現順著找到的障礙物往另一面與兩旁補探，兩面都標而且標得快；開了 ORBIT Takeover 的測試 Bot 也照 BT 指令走；link 的成本改看 Bot 自己過的時間，隊友會從廂型車另一邊穿過車內

這版修 RC175b 實機（raid 20261122-123724 Interchange）回報的三個問題。所有規則都是通用的：不針對某張地圖、某個位置、某個物件、某個角色或某一條 link；ORBIT 一樣只用它公開的 API（用名稱與成員的形狀查找，不寫死版本，不 patch ORBIT）。

**1. 自動發現標得很慢，而且仍然只有一邊有標（`DiscoveryPolicy.FollowUps`／`FollowUp`／`FaceWay`、`DiscoveryShapePolicy.SideReach`、`DiscoveryScanner`）**
- 原因：這局 4 分鐘只找到 7 個，每一個都是從玩家站的那一側翻過去的方向（同一排的 4 個全是 sector 6，另一排的 2 個全是 sector 2）。探測點是「玩家旁邊 1 m／3.5 m、8 個方向」，而且一律「往遠離玩家的方向看」，所以障礙物另一面的正面，只有玩家走到另一側時才看得到；一排的下一個障礙物，也要玩家走到它旁邊才會被探到。另外形狀規則仍拒絕了 42 次，其中 35 次是 `narrow`：探測方向和正面最多差 22.5 度（環上旁邊的點更多），正面左右 0.3 m 處就往後多縮了 0.3 × tan(角度)，側面射線打不到。
- 修正：
  - 找到一個之後，排入「追加探測」，而且都正對著這個正面（方向取正面的法線，差太多才退回原本的方向）：
    - 一個從出口再過去 0.6 m 往回看（另一面）；
    - 兩個從入口沿著正面往左、往右 2.5 m（同一排的下一個）。
  - 從旁邊追加找到的，再排它自己的另一面，以及同一邊的下一個，所以一排會一路往兩邊延伸，每一個都兩面都標。另一面找到的不再往外排。旁邊追加沒找到（或找到的是已經有的），會再往外一格試一次。
  - 追加探測優先，每 0.1 秒一個；玩家身邊那一圈改成每 0.25 秒一個（原本 0.5 秒；這局一次探測最多 1.9 ms）。佇列最多 24 個，起點離玩家 40 m 以內才排。
  - 側面射線依探測方向與正面的夾角多打 0.3 × tan(角度)（角度上限 60 度）。
- `v2.discovery` 多了 `kind`（`seed`／`reverse`／`left`／`right`）；`rc175.discovery.followUps`：追加探測次數、找到、丟掉、還在排的數量；追加探測的拒絕原因前面加 `followUp:`。

**2. 開了「04 ORBIT Takeover」的測試 Bot 不照「跟隨玩家」「Native」走（`OrbitControlPolicy`、`OrbitControlGuard.ExcludeNow`、`TestBotTargets`）**
- 原因：RC175b 的規則是「生成時勾了 ORBIT Takeover，ORBIT 就一直可以控制它」，所以 BT 下 Native 或跟隨玩家時，ORBIT 還是在帶它（`orbitAgent: true`），BT 的路線被 ORBIT 自己的行為蓋掉。你關掉 Takeover 就正常，正是這個原因。
- 修正：
  - 勾了 Takeover 的測試 Bot，只有在沒有 BT 測試指令（Native、QB、LB、跟隨玩家）帶它時才交給 ORBIT；ORBIT 模式的指令照舊交給 ORBIT。
  - 下 BT 指令的那一刻就請 ORBIT 放手（`ExcludeNow`，不等下一秒的檢查）。1 秒後 ORBIT 已經放手，再把同一個指令重下一次（不管它看起來在不在動）；跟隨玩家則是第一個足跡步驟延後 1 秒。
  - 指令結束後，活著的 Bot 交還給 ORBIT。
- `test.target` 多了 `orbitExcludedNow`（跟隨玩家的 `test.target` 也多了 `orbitAgent`）；`rc175b.orbitControl.immediate`：下指令時立即排除的次數；`rc175c.orbitReissues`：ORBIT 放手後重下的次數。

**3. 廂型車反向（從南往北）仍然不走車內，直接走車頂（`BotPacePolicy`、`OutcomeLedger`、`PublishPolicy.CostMetres`、`PosturePolicy.CostDuration`）**
- 原因：NavMesh 選路是比成本。成本用的是「玩家自己過那條 link 的時間」：
  - 玩家爬上車頂的 Climb #3 是 1.43 秒、跳下的 DropDown #17 是 0.67 秒，但這局 Bot 自己過的時間是 Climb 2.5～3.3 秒、DropDown 2.2～2.5 秒（助跑、動作、落地站穩）。
  - 蹲姿通道的成本把 `MaxSpeed` 0.8（EFT 的移動速度比例，不是每秒公尺）當成每秒 0.8 m，再跟玩家蹲著走的 5.17 秒取大的，4.45 m 的車內通道被算成走 5.6 秒；實際 Bot 蹲著走是每秒 1.15～1.55 m。
  - 結果：用玩家的時間算，車頂約 17.7、車內約 27；所以從南邊永遠選車頂。
- 修正：
  - Core v2 的結果記錄（`{map}.v2outcomes.json`）多記 Bot 自己成功通過的時間（`Timed`、`Seconds`，平均值，最近 20 次權重最大；跨版本保留，因為這是速度、不是成敗判定）。
  - link 的成本：同一條 link 有 3 次以上 Bot 自己的時間，就用 Bot 的平均時間；還沒有的話，用玩家的時間，但 Vault／Climb 至少 1.45 秒、DropDown 至少 1.85 秒（這局 Bot 實際時間的下四分位）。
  - 蹲姿通道沒有 Bot 時間時，用平面長度 ÷ 每秒 1.25 m（這局 Bot 蹲著走的實測），不再跟玩家的時間取大。
  - 腿鏈（它的 key 跟第一段一樣）不套用 Bot 時間，避免把第一段的時間當成整條鏈的時間。
  - 換算後：車內約 19.5、車頂約 22.3（下一局就成立）；之後記到 Bot 自己的時間，車頂約 30，差距更大。
- `rc175c.pacedEdges`：開局時有 Bot 時間的 link 數；`rc175c.crouchPace`：1.25。

**其他**
- Black Div：伺服器給的 blackDivLead 設定檔沒有槍，BT 再要 2 次還是沒有，所以顯示 `noFirearm:retries=2`。這是 Black Div 伺服器資料的問題，BT 不會自己幫它生槍。
- 分析器新增「RC175c Discovery follow-ups, ORBIT under BT runs, cost by the bots' pace」一節（追加探測、兩面都有標的障礙物數、下指令時從 ORBIT 拿回的次數、用 Bot 時間算成本的 link 數）。

**實機要確認的事**
- F12 測試工具 19 開著，走到一排障礙物旁邊：幾秒內整排都標起來，而且兩面都有（`v2.discovery` 有 `reverse`／`left`／`right`）；`rc175.discovery.followUps.finds` 有數字，`shape:narrow` 比上一局少。
- 開著「04 ORBIT Takeover」叫 Scav（或其他 Bot），對它下「跟隨玩家」「Native」：會照做；`test.target` 的 `orbitExcludedNow: true`，指令結束後 `rc175b.orbitControl.enables` 有數字。
- 廂型車：從南邊叫隊友／測試 Bot 走到北邊，會從車內蹲著穿過去（#16 或 #14），不再上車頂；第二局以後 `rc175c.pacedEdges` 有數字。
- 立交橋的 Climb + Climb + DropDown、北往南穿過車內：照舊會走。

## RC175b：自動發現兩個方向都標、一排障礙物每一個都標，沒有槍的測試 Bot 換設定檔，測試 Scav 不再被 ORBIT 帶走，Boss 測試 Bot 跟隨時不再卡住，腿鏈每一段各自把關

這版修 RC175a 實機（raid 20261122-110641 Interchange）回報的五個問題。所有規則都是通用的：不針對某張地圖、某個位置、某個物件、某個角色或某一條 link；ORBIT 的 API 用名稱與成員的形狀查找，不寫死版本，也不 patch ORBIT 的任何方法。

**1. 自動發現：有些能翻的地方沒標，而且只標一個方向（`DiscoveryPolicy`、`DiscoveryShapePolicy.SideReach`、`DiscoveryScanner`）**
- 沒標的原因：這局形狀規則拒絕了 28 次，其中 24 次是 `narrow`。判斷「左右 0.3 m 也有正面」的那兩條射線打在接近頂端的高度，但只往前打到正面底部再過去 0.3 m。水泥護欄這類斜面障礙物，越靠近頂端越往後縮，探測方向又常常是斜的，射線就碰不到，被當成太窄。
- 修正：左右射線改成打過整個頂端（助跑距離 + 頂端厚度 + 同一面的容許值）。
- 只標一個方向的原因：舊規則下，已經有假設或已知 link 的 2 m 內，任何方向的探測都不收（這局 `nearKnownLink` 149 次），每個 2 m 格子也只收一個。護欄只有約 0.6 m 厚，另一面一定在 2 m 內，所以永遠只有先量到的那一面。
- 修正：
  - 只有「同一個方向」（相差 60 度以內）的假設或 link 才會擋住新的探測；
  - 同一個障礙物（碰撞體）2 m 內擋，旁邊的另一個障礙物只在 0.6 m（一個身體寬）內擋，所以一排護欄每一個都會標；
  - 格子改成「2 m 格子 × 世界方向（8 個方向）× 障礙物」，不再用「相對玩家的探測方向」；
  - 畫面上的標記改畫在「從哪一邊翻過去」的那一側，並加上 `->`，兩個方向是兩個標記。
- `v2.discovery` 多了 `sector`（世界方向 0～7）。

**2. Black Div 叫出來沒有裝備也不會動、PMC USEC 叫出來有裝備但不會動（`SpawnReadinessPolicy`、`TestBotSpawner`）**
- 原因：查 EFT 的程式，Bot 要等 `WeaponManager.IsReady` 才會從 PreActive 變成 Active，而 `IsReady` 只有在手上拿到槍時才會設定。這局伺服器給的 blackDivLead 設定檔整個沒有裝備，pmcUSEC 的設定檔有裝備但伺服器資料庫少了 4 個物品 ID，槍沒生出來；兩個都永遠停在 PreActive。Tagilla 有槍，所以正常。
- 修正：
  - 拿到設定檔、還沒載入資源前，先看主武器、副武器、手槍欄有沒有槍；沒有槍就再跟伺服器要一個同角色的設定檔，最多再要 2 次，還是沒有就放棄並顯示原因（`noFirearm`）。
  - 生出來之後持續看 10 秒，還不是 Active 就寫 `test.spawn.inactive`（狀態、武器準備好沒、有沒有槍、生成資料），並在畫面上提示。
- 這是伺服器資料（Black Div 模組的資料庫）的問題，BT 只能換設定檔或告訴你原因；如果 Black Div 的設定檔永遠沒有槍，會看到「Test bot failed: blackDivLead (noFirearm:retries=2)」。
- `rc175b.spawnReadiness`：再要設定檔、放棄、變成 Active、一直沒 Active 的次數。

**3. Climb + Climb + DropDown 一樣不會選（`LegChainPolicy`、`CoreV2Host.EntryOnNavMesh`）**
- 原因：RC175a 用「驗證器第一個拒絕的原因」判斷一條紀錄能不能當腿：出口不在 NavMesh 的才能當第一段，入口不在 NavMesh 的才能當後面的段。從高箱跳下的 DropDown（#22）證據只有 1 次，驗證器第一個就因為證據不夠拒絕它，原因不是 `entryOffNavMesh`，所以根本不算腿，腿鏈接到第二段 Climb 就斷了，只記成 `noNextLeg`。
- 修正：
  - 腿改成看「兩端在不在 NavMesh 上」（入口用跟出口一樣的檢查）：第一段入口在、出口不在；後面的段入口不在。
  - 每一段要各自通過自己種類的發布門檻（證據次數、失敗率、跨距、Vault 參數……）。卡在某一段的門檻時，記成 `legRefused:<門檻>`，在 `link.legChains` 看得到。
- 這局 DropDown #22 又被走了 3 次（Core v2 自己的記錄），下一局證據是 3，超過 DropDown 的門檻 2，所以「Climb #4 + Climb #19 + DropDown #22」會接成一條腿鏈發布。如果還是沒有，`link.legChains` 會寫出是哪一段的哪個門檻。

**4. 先叫 Tagilla 再叫 Scav，跟隨玩家或 Native 對 Scav 都沒用（`OrbitControlGuard`、`OrbitControlPolicy`）**
- 原因：Scav 生出來時 ORBIT 還沒接手（`orbitAgent: false`），但之後 ORBIT 還是給它掛上了自己的 agent（下一次下指令時 `orbitAgent: true`），Scav 一路走到 117～195 m 外。RC168 的做法只在 ORBIT 註冊大腦那一刻把測試 Bot 標成排除，之後 ORBIT 重新接手就擋不住。
- 修正：用 ORBIT 自己公開的 API `Orbit.Api.OrbitBotControl.ExcludeBot`／`EnableBot`。測試 Bot 只要還是測試 Bot，就請 ORBIT 完全不要控制它；生成時勾了「04 ORBIT Takeover」或正在跑 ORBIT 模式的指令時例外；不再是測試 Bot、而且還活著時交還給 ORBIT。每秒檢查一次，不 patch ORBIT。沒有 ORBIT 或 API 不在時什麼都不做。
- `rc175b.orbitControl`：排除、交還、被拒、錯誤的次數與現在排除中的數量；`test.spawn` 也多了 `orbitControl`。

**5. Tagilla 跟隨玩家做 Traversal 時常常卡在原地（`OwnAiReleasePolicy`）**
- 原因：RC173w 為 PIT 隊友加的規則是「隊友自己的 AI 在動時（治療、撿東西、戰鬥），不交新的足跡步驟，已經交的也收回」。Boss 的大腦一直都是它自己的邏輯，所以 Tagilla 每一步都被拒絕（這局 148 次），站在玩家剛走過的 link 前面不動。
- 修正：BT 自己的測試指令（跟隨玩家、Native 等，ORBIT 模式除外）在帶這隻 Bot 時，這條規則不套用：照樣交步驟、不收回。PIT 隊友與一般 Bot 不受影響。
- `rc175b.ownAiRunDriven`：在 Bot 自己的 AI 運作中仍交給它的步驟數。

**實機要確認的事**
- F12 測試工具 19 開著繞一圈：一排水泥護欄每一個都有標記，而且兩邊都有（標記在翻過去的起點那一側，有 `->`）；`rc175.discovery.refused` 的 `shape:narrow` 明顯變少。
- 叫 Black Div、PMC USEC：會動；如果還是不會動，畫面會說原因（`noFirearm` 或 `not active`），把 `test.spawn`／`test.spawn.inactive` 給我看。
- 先叫 Tagilla 再叫 Scav：對 Scav 下「跟隨玩家」「Native」都會照做，不會走掉；`rc175b.orbitControl.excludes` 至少 1。
- Tagilla 跟隨玩家走過 link：不會站在 link 前面不動；`rc173w.ownAiAssignRefused` 接近 0、`rc175b.ownAiRunDriven` 有數字。
- 立交橋：`link.legChains` 出現 `legs:Climb+Climb+DropDown` 且 `publishable`，隊友會走；沒有的話看 `refused` 的 `legRefused:*`。
- 分析器新增「RC175b Leg gates, discovery ways, test-bot readiness, ORBIT control」一節。

## RC175a：自動發現不再標在不能翻的東西上、所有種類的測試 Bot 都生得出來、隊友會走 Climb + Climb + DropDown

這版修 RC175 實機（raid 20261122-093801 bigmap、20261122-094808 Interchange）回報的三個問題。所有規則都是通用的：不針對某張地圖、某個位置、某個物件或某一條 link，也不依賴 SAIN／ORBIT／PIT 的特定版本（掛勾點照舊用名稱與成員查找，不寫死版本）。

**1. 自動發現把很多不能翻的東西標成 Vault（`DiscoveryShapePolicy`、`ObstacleProbe.MeasureShape`）**
- 原因：RC175 只量「正前方一條線」的高度、頂端與後面的落地點，所以細的柱子、欄杆的支柱、旁邊還有更高東西的矮台、頂端凹凸不平的雜物堆、會被推動的物件，都會被當成可以翻的矮牆。另外一般 NavMesh 算出來「沒有路」的情況，有一部分其實是算路失敗（只有 1 個轉角、長度 0），被誤判成「省路」。
- 修正：量到方案之後，再量一次障礙物的形狀，下列任一項成立就不記成假設：
  - `movable`：正面是會動的剛體（不是 kinematic）；
  - `narrow`：左右 0.3 m 處只要有一邊沒有正面（太窄，像柱子）；
  - `higherBeside`：左右旁邊的東西比頂端高 0.15 m 以上（旁邊有更高的擋著）；
  - `unevenTop`：頂端幾個點的高低差超過 0.12 m（雜物堆、不平的頂）；
  - `bodyBlocked`：翻過去的路線上，身體的高度（Vault 0.3／0.6／0.9 m、Climb 0.3／0.9／1.5 m，左中右三條）有東西擋住；
  - `plainInvalid`：一般 NavMesh 的路算失敗（沒有算出路、轉角少於 2 個或長度幾乎是 0），這種結果不能拿來判斷省不省路。
- 同一個格子、同一個方向被形狀規則拒絕過，就不再量（省時間）。
- `v2.discovery` 多了 `shape` 欄位；`rc175.discovery` 多了 `shapeChecks`、`shapeRefusals`、`plainInvalid`，不收的原因多了 `shape:*`。

**2. 除了 Scav 以外的測試 Bot 都生不出來（`TestBotSpawner`）**
- 原因：RC175 的記錄顯示 4 個逾時都是「`ActivateBot` 已經結束、Bot 在世界上、有 BotOwner、BotState 停在 NonActive」。查 EFT 的程式：用「設定檔」生成的 Bot 不會設定 `SpawnProfileData`（用「生成資料」生成的才會）；SPT 的生成 patch 會讀這個欄位，讀到空值就丟例外，Bot 停在 NonActive，永遠不會啟動。Scav 剛好走的是不讀這個欄位的路，所以只有 Scav 生得出來。
- 修正：BT 用設定檔生成時，在 EFT 把 Bot 分組之前補上 `SpawnProfileData`（已經有值就不動）。對所有種類都一樣，沒有針對 Boss 或某個角色。
- 逾時記錄多了 `spawnProfileData`；`rc175a.spawn.spawnDataSet` 是補上的次數。

**3. 立交橋隊友不會走 Climb + Climb + DropDown（`LegChainPolicy`、`CoreV2Host.BuildLegChains`、`TraversalAgent.ContinueLeg`）**
- 原因：玩家示範的是「爬上矮箱 → 再爬上高箱 → 跳下」。第一段 Climb 的出口在矮箱頂上，不在 NavMesh 上（`exitOffNavMesh`）；第二段 Climb 的入口也在矮箱頂上（`entryOffNavMesh`）。驗證器一條一條看，兩條都不收，所以這條路從來沒有發布過，雖然玩家各走過四十幾次。
- 修正：**腿鏈（leg chain）**——驗證時，只因為「出口不在 NavMesh」被拒絕的紀錄，可以接上「入口就是它的出口、只因為入口不在 NavMesh 被拒絕」的紀錄，一直接到出口回到 NavMesh 為止（最多 4 段；接點水平 1 m、垂直 0.5 m 以內；不接回頭的那一條；同時有幾條可接時選證據最多的）。
  - 整條腿鏈當成一條 link 發布（入口是第一段的入口，出口是最後一段的出口，證據取各段最少的），跟一般 link 一樣經過驗證器；每一段都要能準備好路線，否則整條不發布（`legNotReady`）。
  - 隊友一段一段走，每一段用自己的執行器（Climb、Climb、……），段與段之間不回到一般跟隨，也不退回入口。
  - 腿鏈不參與「換到旁邊的另一條 link」，失敗時隔離的是整條腿鏈。
  - 箱頂跳下的 DropDown 本身有兩次以上的證據時，照舊可以單獨發布。
- 記錄：`link.legChains`（每條腿鏈由哪幾段組成、發不發布、原因）；`v2.agent.result` 的 `chainLink`；`rc175a.legChainsStarted`、`legsChained`。
- 分析器新增「RC175a Leg chains, discovery shape, spawn profile data」一節。

**離線驗證**
- RC169 QA 新增第 80 節：
  - 腿鏈的接法、停止條件、拒絕原因、組成的欄位；Agent 一段一段走、不切換、隔離整條；
  - 形狀規則的每一條與判斷順序、算路失敗的判斷；
  - 測試 Bot 補上生成資料，沒有針對角色；
  - 規則沒有寫死地圖、位置或物件，也沒有寫在 `FollowerTraversalTestRuntime.cs`。
  - 共 1677 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：0 FAIL，`.err` 空白，建置 0 警告。
- 遷移的舊檢查（都有註解，沒有刪除）：路線與 link 的比較改用 `RouteEdgeId`（腿鏈時是整條腿鏈的編號）、驗證階段多了 `BuildLegChains()`、Walk 路線交棒前先試下一段腿、版本字串 RC175 → RC175a。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC175a-SPT416`。
2. **自動發現**：同 RC175 開 F12 01、19 與疊加層 05，到上次截圖那些地方看，不能翻的東西不應該再出現 `? Vault`；分析器「RC175」的不收原因會有 `shape:*`、`plainInvalid`。
3. **測試 Bot**：「02 測試Bot種類」選 bossTagilla、pmcUSEC、blackDivLead 這類角色生成，應該都會動；分析器「RC175a」會列出各種類生成的數量。
4. **腿鏈**：在 Interchange 那個 Climb + Climb + DropDown 的地方帶隊友走過去，看分析器「RC175a」的 `Leg chains`（應該 publishable 1 條以上）與 `Agents started ... leg chains`。

## RC175：自動發現（實驗）、驗收矩陣、Boss 測試 Bot 的診斷

這版做 roadmap 的 RC175，先確認 RC174c 的實機結果（raid 20261121-233414）。所有規則都是通用的：不針對某張地圖、某個位置、某種材質或某一條 link，也不依賴 SAIN／ORBIT／PIT 的特定版本。

**RC174c 這局的分析（沒有問題）**
- **RC174 的自救驗收通過**：
  - 自救 42 次，成功 42 次，自救後被傳送 0 次（目標：20 次以上、不靠傳送 50 % 以上）；
  - 71 個方案都從 link 入口量，67 個可以做（都是 Vault），4 個因為沒有障礙物不做（都是 #259）。#259 是一條沿線量不到障礙物的 Vault link，仲裁階梯改走別的路（`ReturnAndRouteAround`），是正確的處理。
- **強制失敗 72 次**，全部在 8 秒內有結果，逾時 0。
- **交接文件 1.2 節的指標這局全部達標**：
  - 嘗試失敗 0 %、沒嘗試就失敗 0 次、自動傳送 0 次、卡住超過 8 秒 0 次；
  - 玩家移動時 Bot 站著最多 1.7 %；
  - 動作結束到重新移動 p90 0.016 s，排隊等待 p90 1.15 s，交接急煞 1.23 %；
  - BT 每幀平均 0.197 ms。
- 其他：
  - 外洩 0、Agent 例外 0；
  - 傳送只有 PIT 的 F4（8 次）；
  - `LogOutput.log` 沒有 BT 的警告或錯誤，有錯誤的是其他模組（Fika、WeaponCamoAndStickers）。
- **RC174c 修正的結果**：
  - 第一次自救的 tick 從 18.53 ms 降到 16.2 ms。最慢的一段是 `rescue.before` 8.74 ms，也就是開始自救之前、仲裁那一段，所以這版再把仲裁拆開（見下面第 4 點）；
  - 預熱在第 4 個方向（180 度）量到障礙物，但那面牆 2.03 m 太高、沒有方案，所以沒有建到 link。這版改成一直轉到有方案為止；
  - 生測試 Bot 已經自己一幀：讀設定檔 2.95 ms，生成 71.5 ms。生成這一段是 EFT 自己建立 Bot（`ActivateBot`），BT 沒辦法再拆，而且只有 F12 測試工具會用到。
- 開局 500 ms 是這次開遊戲的第一局（legacy startRaid 316 ms），不是這版的範圍。

**1. 自動發現（實驗）（`DiscoveryPolicy`、`DiscoveryScanner`）**
- F12 測試工具新增「19 自動發現（實驗）」，預設關閉，要先打開「01」。
- 打開後的做法：
  - 每 0.5 秒量一次，起點是玩家周圍 NavMesh 上的點：8 個方向，先 1 m、再 3.5 m；
  - 量法和自救一樣（`ObstacleProbe`），再交給 `Generalizer` 算方案；
  - 以下條件都符合才記成「假設」：
    - 方案是 Vault 或 Climb；
    - 樣板夠強（相似度 0.8 以上、預估成功率 0.9 以上）；
    - 離已知 link 的兩端、以及別的假設都超過 2 m；
    - 每 2 m 一格只記一個，一局最多 64 個；
  - 每個假設都會算出兩端，並查一般 NavMesh 怎麼走：沒有路，或要繞 2 倍以上且多 5 m 以上，就標成「省路」。
- 記錄與顯示：
  - 每個假設寫一筆 `v2.discovery`；
  - `v2.agent.summary` 的 `rc175.discovery` 有次數，以及每種不收的原因；
  - 除錯疊加層（Bot Traversal 區的 05）在 40 m 內畫出 `? Vault 0.65 m`，省路的會多寫 `(shortcut)`。
- **這版的限制**：假設不發布、不存檔、Bot 也不會去走。roadmap 寫的「PIT 隊友在自救或明顯省路時嘗試」，要先在實機確認假設的品質（誤判多不多），才會放到下一版。

**2. 驗收矩陣（`QA/Build-AcceptanceMatrix.py`，分析器的「RC175 Acceptance matrix cell」）**
- 分析器每局多寫一段「Acceptance matrix cell」：
  - 這局在矩陣的哪一格：地圖、隊友數、PassThrough、Fika host、測試 Bot 的種類與目標模式；
  - 交接文件 1.2 節 9 項指標各自的數值，以及有沒有達標。
- 指標怎麼算：
  - 失敗只算真的失敗，不算 F12 強制失敗；
  - 自動傳送 = watchdog 傳送 + Agent 傳送；PIT 的 F4 不算。
- 新腳本把多局的報告彙整成一張表，輸出三部分：
  - 每局一列；
  - 矩陣每一格有幾局、其中幾局全部達標；
  - 沒有達標的指標，以及還沒有任何一局涵蓋的格子。
- 舊的報告會自動用新版分析器重新分析（`.jsonl` 要在同一個資料夾）。
- 用最近三局試跑的結果：
  - RC174 那局（20261121-201741）有兩項沒有達標：沒嘗試就失敗每 10 分鐘 1.35 次，排隊等待 p90 3.43 s；
  - RC174b、RC174c 兩局全部達標；
  - 還沒有涵蓋的格子：Interchange、Sandbox、1 隻 Bot、PassThrough 開、戰鬥中斷，以及 ORBIT／QB／LB 目標模式和 BlackDiv／RUAF／UNTAR 測試 Bot。

**3. Boss 測試 Bot 生不出來時記下卡在哪裡**
- RC174 那局（20261121-201741）有 4 個角色在 25 秒內都沒有回報生成完成：bossTagilla、bossPartisan、bossKnight、blackDivLead。
- 逾時的那筆 `test.spawn` 現在多了 `stopped`：
  - EFT 的 `ActivateBot` 工作是否還在跑、出錯（附訊息）或已經結束；
  - 這個 Bot 有沒有出現在遊戲世界、有沒有 BotOwner、BotState 停在哪一個狀態。
- `v2.agent.summary` 的 `rc175.spawnTimeouts` 依卡住的位置計數；分析器「RC175」會列出來。
- 根本的修正要等實機資料指出卡在哪裡，才能決定怎麼改。

**4. 其他**
- 開局預熱：一直轉到某個方向的障礙物有方案為止（`RescueWarmPolicy.Done`）。8 個方向都沒有方案時，用第一個量到的障礙物。
- 一個失敗的 tick 多三段計時：`arbiter.pre`（失敗前的條件）、`arbiter.report`（仲裁）、`arbiter.event`（決定的記錄）。

**離線驗證**
- RC169 QA 新增第 79 節：
  - 自動發現：方向與距離的順序、收與不收的每一條規則、格子、省路的判斷；
  - 掃描器只量、記錄，不發布、不存、不走；F12 19 預設關閉，而且要先開 01；有計時、統計、每局重設、疊加層；
  - 生成逾時的記錄內容；
  - 預熱轉到有方案為止、仲裁的三段順序；
  - 規則沒有寫死地圖、位置或材質，也沒有寫在 `FollowerTraversalTestRuntime.cs`。
  - 共 1664 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5571 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC174c：預熱的迴圈改成「轉到有方案為止」；
  - 版本字串 RC174c → RC175。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC175-SPT416`。
2. **自動發現**：
   - F12 打開測試工具「01」和「19 自動發現（實驗）」，以及 Bot Traversal 區的「05 除錯疊加層」；
   - 在有矮牆、箱子、欄杆的地方走一走，疊加層會出現 `? Vault ...` 或 `? Climb ...`；
   - 看分析器「RC175」：假設的數量、不收的原因、`slowest probe` 應該在 2 ms 以下；
   - 告訴我哪些標記看起來不對（例如畫在不能翻的東西上）。
3. **Boss 測試 Bot**：
   - 「02 測試Bot種類」選 bossTagilla、bossKnight 這類角色，按測試工具的「05 產生快捷鍵」；
   - 生不出來的話，分析器「RC175」的 `Spawns that never called back` 會寫卡在哪裡。
4. **驗收矩陣**：每局換一格玩，例如：
   - 換地圖：Interchange、Sandbox；
   - 只帶 1 隻 Bot；
   - PassThrough 開；
   - 測試 Bot 用 ORBIT／QB 模擬／LB 模擬目標模式，或 BlackDiv／RUAF／UNTAR 種類。

   全部的 log 放在同一個資料夾，跑：

```powershell
python -I QA/Build-AcceptanceMatrix.py "D:\Games\SIT_DIR\SPT AKI 4.1.6\BepInEx\plugins\BotTraversal\Data\Logs" --out QA/AcceptanceMatrix.md
```

5. 平常和 PIT 隊友玩時把「18」和「19」關掉。
6. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.v2outcomes／candidates／learningaudit／linkids／navmesh.json`、`global.templates.v2.json` 一起給我（換地圖時是那張地圖的檔案）。

**還沒做**：
- RC175a：讓 PIT 隊友在自救或明顯省路時試用假設；依矩陣的結果修正；依生成逾時的記錄修正 Boss 測試 Bot。
- RC176：預設改用 Core v2。條件是連續 3 局、2 張地圖都不低於舊核心。（RC176 已實作，見本檔最上面。）

## RC174c：開局預熱轉向找障礙物、自救開始的分段計時、測試 Bot 分幀生成

這版是 RC174b 的實機修正（raid 20261121-224954）。所有規則都是通用的：不針對某張地圖、某個位置、某種材質或某一條 link，也不依賴 SAIN／ORBIT／PIT 的特定版本。

**這局的分析**
- **RC174b 的薄鐵板修正有效**：
  - Vault #133：正面 1.98 m、頂端 0.62 m，方案是 Vault，3 次都成功；Vault #278 用 Vault，2 次都成功；
  - 23 個方案全部可以做（都是 Vault），量不到正面的 0 個；
  - `topFromFace` 是 0：從正面後 1 cm 開始的向下射線就已經打到頂端，不需要補量。
- **自救 14 次，成功 14 次，自救後被傳送 0 次**。驗收要 20 次，這局只少在測試時間短（3.9 分鐘）。
- **強制失敗 24 次**，全部在 8 秒內解決。
- **其他都正常**：
  - 局結束的最後一筆統計有寫；
  - RC173z1 照樣正常（寫檔那 5 秒最慢一幀的中位數 3.0 ms）；
  - 繞圈 0、外洩 0、Agent 例外 0；
  - Walk 23/23；VaultClimb 成功 19、部分成功 9、失敗 0；
  - 傳送只有 PIT 的 F4（4 次），另外是 link 掃描放置測試 Bot。
- **還有三個問題**：
  1. **有一幀 72.7 ms，是測試工具的生 Bot**（約 184 秒）。上一局 74.2 ms 那一幀也是它。原因是同一幀裡讀完設定檔、開始載入、載入一好就直接生出來。
  2. **第一次自救那個 tick 花了 18.53 ms**（Approach #1500001，第 9713 幀，189.4 秒）。失敗、算方案、仲裁決定自救、開始自救全在同一個 tick；最慢的段落只寫「decide」9.262 ms，看不出是建 link、找路點還是切換。
  3. **開局預熱只量了玩家正前方**，那裡沒有障礙物（`noObstacle`，4.07 ms）。所以頂端、落地、方案、建 link、找路點這些路徑都沒有預熱到。
- 開局 510.7 ms 是這次開遊戲的第一局（legacy startRaid 311.4 ms、coreV2.doors 71.9 ms），不是這版的範圍。

**1. 開局預熱轉向找障礙物（`RescueWarmPolicy`、`ObstacleProbe.Warm`）**
- 從玩家正前方開始，每次轉 45 度，最多 8 個方向，量到障礙物就停。
- 方案可以做的話，再建一次暫時的 link，並找一次它的路點。這條 link 不會被切換使用、不會發布、也不會留下來。
- 記錄：`v2.agent.summary` 的 `rc174a.warm` 多了 `heading`（-1 表示 8 個方向都沒有障礙物），`detail` 多了建 link 的結果。

**2. 自救開始的分段計時**
- 開始自救拆成 `rescue.before`／`rescue.build`／`rescue.prepare`／`rescue.switch`／`rescue.event`／`rescue.approach` 六段。
- 最慢 tick 的 `maxSection` 會直接寫是哪一段。

**3. 測試 Bot 分幀生成（`SpawnStagePolicy`、`TestBotSpawner`）**
- 讀設定檔、開始載入的那一幀，不會再接著生出 Bot，改到之後的幀。
- 一幀最多生一個 Bot。
- 記錄：
  - 每生一個 Bot 寫一筆 `test.spawn.cost`（`profileMs`、`spawnMs`）；
  - `v2.agent.summary` 的 `rc174c.spawnStages` 有兩段的最大值，以及延後到之後幀的次數（`deferred`）。

**離線驗證**
- RC169 QA 新增第 78 節：
  - 預熱的 8 個方向、找到障礙物就停、建 link 和找路點的順序，不會切換或發布；
  - 自救開始的六段順序；
  - 測試 Bot 分幀、一幀最多一個、兩段計時與記錄；
  - 規則沒有寫死地圖或位置，也沒有寫在 `FollowerTraversalTestRuntime.cs`。
  - 共 1655 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5562 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC174a：預熱的統計多了 `heading`；
  - 版本字串 RC174b → RC174c。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC174c-SPT416`。
2. **自救**（和 RC174b 一樣）：
   - F12 測試工具打開「18 強制失敗後直接自救」；
   - 用測試 Bot 跑 Vault 的 link 掃描；
   - 「12 強制失敗類型」選 Cycle，按數字鍵 4 累積 20 次以上。這次請玩久一點（10 分鐘以上），讓自救次數超過 20。
3. 看分析器「RC174c」：
   - `Warm-up` 的 heading 不是 -1，detail 最後是 `prepared`；
   - `Slowest Core v2 tick` 如果是自救，會寫是哪一段，而且應該比 18.5 ms 低；
   - `Test bot stages` 的 spawn 最大值就是生一個 Bot 要的時間；分析器「RC174a」的最慢一幀不應該再是 `testTools.spawner` 70 ms 以上。
4. 分析器「RC174」的 `Acceptance`：自救 20 次以上、不靠傳送 50 % 以上。
5. 平常和 PIT 隊友玩時把 18 關掉，PIT 隊友的自動傳送次數不應高於 RC172。
6. F12 07 維持 AllNonPit。
7. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.v2outcomes／candidates／learningaudit／linkids／navmesh.json`、`global.templates.v2.json` 一起給我。

**還沒做**：RC175（自動發現（實驗）、完整驗收；Boss 測試 Bot 生不出來的問題）。

## RC174b：薄障礙物的高度、失敗兩次的自救不再重複、局結束的最後一筆統計

這版是 RC174a 的實機修正（raid 20261121-214917）。所有規則都是通用的：不針對某張地圖、某個位置、某種材質或某一條 link，也不依賴 SAIN／ORBIT／PIT 的特定版本。

**這局的分析**
- **RC174 的自救驗收通過**：
  - 自救 21 次：成功 18 次、失敗 3 次，自救後被傳送 0 次（不靠傳送 100 %，目標 50 %）；
  - 分析器原本只寫 18 次。原因是最後一筆統計在局結束前 50 秒就寫了，後面的 3 次沒算到。
- **RC174a 的修正有效**：37 個方案全部從 link 入口量，33 個可以做，4 個因為沒有障礙物不做。
- **開局的第一次量測**只花 0.08 ms，第一次自救不再卡。這局最慢的 Core v2 tick 是 6.0 ms。
- **RC173z1 照樣正常**：存檔全在背景寫，寫檔那 5 秒最慢一幀的中位數是 2.7 ms。
- **還有三個問題**：
  1. **Vault #133、#278 被當成台階走過去**：
     - 障礙物是一片 5 cm 厚的薄鐵板，地面往鐵板那邊向下斜；
     - 量頂端的第一條向下射線打在鐵板前 5 cm 之後，已經越過鐵板，打到後面的地面，所以量成「比入口低 0.18 m／0.13 m 的台階」；
     - #133 用走的失敗了 3 次（每次 4 秒，人一直站在鐵板前），#278 碰巧走過去了。
  2. **Vault #146 完全量不到正面**：只打 3 條射線，都從鐵板旁邊或縫隙過去了。
  3. **有一幀 74.2 ms**，記錄只寫是測試工具，看不出是生 Bot、掃 link 還是按鍵。
- 這局沒有看到其他退步：Core v2 自己的傳送 0（4 次傳送都是 PIT 的 F4，另外是 link 掃描放置測試 Bot），外洩 0，Agent 例外 0。`LogOutput.log` 裡沒有 BT 的錯誤，有錯誤的是其他模組（AmandsGraphics、Fika）。

**1. 薄障礙物的高度（`ObstacleTopPolicy`、`ObstacleProbe`）**
- 找正面的射線從 3 條改成 21 條：7 種高度（0.15～1.2 m），沿 link 那條線和左右各 0.2 m。
- 找頂端的向下射線從正面後 1 cm 開始（再來 3 cm、6 cm，之後每 10 cm）。原本從 5 cm 開始，薄鐵板會被跳過。
- 量到的頂端如果比正面射線打到的最高點還低（容許 5 cm），就是越過了薄障礙物、打到後面的地面。這時改用沿著正面往上一層一層打的射線，最後一條還打得到的高度就是頂端。
- 記錄：`v2.rescue` 的 measure `detail` 寫 `topFromFace`，`v2.agent.summary` 的 `rc174b.topFromFace` 有次數。

**2. 失敗兩次的自救不再重複（`RescueMemory`）**
- 同一條 link、同一種自救動作連續失敗兩次（中間沒有成功），這局就不再用這個方法，原因是 `failedBefore`，仲裁階梯照常走下一步。
- 成功或部分成功會把次數清掉；換一種動作或換一條 link 不受影響；每局重新開始。
- 記錄：自救結果多了 `from`（為哪條 link 自救）、`strategy`、`refusesNext`。

**3. 局結束的最後一筆統計**
- 診斷檔關閉時（局結束或 F12 關掉）再寫一筆 `v2.agent.summary`，標 `final`，在 `diagnosticStop` 之前。
- `FollowerTraversalTestRuntime.cs` 只多一行呼叫 `DiagnosticsSession.OnDiagnosticsStopping`，沒有規則寫在裡面。
- 分析器「RC174」的自救次數改成取統計和事件兩者中較大的那個。

**4. 測試工具的分段與最慢一幀的時間**
- 測試工具拆成 `testTools.keys`／`sweep`／`spawner`／`targets`／`hostility`。
- `perf.frame` 的 `worst` 多了 `ago`：最慢那一幀在這筆記錄前幾秒。分析器會換算成局內時間。

**離線驗證**
- RC169 QA 新增第 77 節：
  - 射線的高度、左右位置與向下射線的間距；頂端沒量到的判斷；往上打的射線補量；
  - 失敗兩次不再用、成功或部分成功清掉、別的動作和 link 不受影響、每局重設、檢查的位置在算完方案之後；
  - 最後一筆統計在 `diagnosticStop` 之前、runtime 只呼叫 hook；
  - 測試工具的分段、最慢一幀的時間；
  - 規則沒有寫死地圖、位置或材質。
  - 共 1649 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5556 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC170b／RC170c：測試工具的 tick 多了分段用的計時參數（`Tick(world, ref hostAt)`）；
  - RC174a：正面射線多了左右各 0.2 m；
  - 版本字串 RC174a → RC174b。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC174b-SPT416`。
2. **自救**（和 RC174a 一樣）：
   - F12 測試工具打開「18 強制失敗後直接自救」；
   - 用測試 Bot 跑 Vault 的 link 掃描；
   - 「12 強制失敗類型」選 Cycle，按數字鍵 4 累積 20 次以上。
3. 看分析器「RC174b」：
   - `Tops from the rising rays` 有次數，#133／#278 這類薄鐵板的方案應該是 Vault，不是 Walk；
   - `plans with no face` 應該比 4 少；
   - `Final summary at the file close: yes`；
   - 有卡頓時，`Test tools parts` 會寫是哪一段。
4. 分析器「RC174」的 `Acceptance`：自救 20 次以上、不靠傳送 50 % 以上。
5. 平常和 PIT 隊友玩時把 18 關掉，PIT 隊友的自動傳送次數不應高於 RC172。
6. F12 07 維持 AllNonPit。
7. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.v2outcomes／candidates／learningaudit／linkids／navmesh.json`、`global.templates.v2.json` 一起給我。

**還沒做**：RC175（自動發現（實驗）、完整驗收；Boss 測試 Bot 生不出來的問題）。

## RC174a：自救從 link 入口量障礙物、沒有障礙物不自救、強制失敗直接自救

這版是 RC174 的實機修正（raid 20261121-201741）。所有規則都是通用的：不針對某張地圖、某個位置或某一條 link，也不依賴 SAIN／ORBIT／PIT 的特定版本。

**這局的分析**
- **RC173z1 確認通過**：
  - 遊戲中存檔全在背景執行緒寫（23 次，失敗 0）；
  - 每次寫檔那 5 秒最慢的一幀中位數 2.6 ms（RC173z 是每次 10～15 ms）。最高的 26.5 ms 在舊系統，不是存檔；
  - JIT 預熱完成（2214 個方法，0 失敗）；
  - 第一次通過結束不再卡。
- **RC174 自救一次都沒有開始**：量了 18 次、出了 15 個方案、開始 0 次。原因有四個：
  1. 射線從 Bot 身體的位置往前打。強制失敗時身體常常已經在障礙物後面或還離得很遠，所以 13 個方案根本沒量到正面，被當成「前面是平地、直接走」——但那些都是 Vault link；
  2. 真的量到正面的 2 次在 1.57 m、1.60 m，超過 1.5 m 的上限，所以不做；
  3. 「沒有正面」被當成可以走的方案，而不是不做；
  4. 仲裁階梯對強制失敗會先重試、換樣板，輪到自救前就已經處理掉了，所以驗收的 20 次湊不到。
- **第一次量測卡了 16.4 ms**（`Approach #31` 的 `decide`）：第一次打射線和第一次算方案都是第一次使用。
- 有兩幀 207 ms、71.7 ms 沒有任何事件可以對上，記錄裡看不出是哪一段。
- 樣板庫 49 個、舊系統經驗有讀到；NavMesh 指紋正常，發布的 link 中端點不在 NavMesh 上的 0 條。
- 傳送全是 PIT 的 F4，Core v2 自己沒有傳送。
- **Boss 測試 Bot 生不出來**：卡在 EFT 自己的啟用（Bot 一直沒進入 Active，ORBIT 喚醒也要 Active 才會動）。不是 BT 的問題，留到 RC175 處理。

**1. 自救從失敗那條 link 的入口量（`RescueProbePolicy`、`ObstacleProbe`）**
- 起點改成失敗那條 edge 的入口（助跑點），方向沿著 edge 往出口，不再用 Bot 身體站的位置。
- 量多遠：edge 的水平長度再多 0.5 m，最少 2 m、最多 4 m。
- 正面距離的上限跟著改成 4 m（從入口量，不是從身體量）。
- 記錄：`v2.rescue` 的 plan 多了 `origin`（entry）、`reach`、`fromBody`（身體離入口多遠）、`rescueFirst`。

**2. 沒有障礙物就不自救（`Generalizer`）**
- 沿著 edge 沒有量到正面時，一律不做，原因是 `noObstacle`。
- 只有量到的台階（0.35 m 以下）才會用走的。

**3. 強制失敗直接自救（F12 測試工具「18 強制失敗後直接自救」，預設關閉）**
- 只有在打開時、測試 Bot、測試工具強制的失敗（`forced:` 開頭）才會生效。真的失敗、PIT 隊友、一般 Bot 都照原來的順序。
- 有嘗試過的失敗：身體在入口那一側時，先試 `ZeroShotRescue`，失敗再照原來的順序往下走；身體已經過去或卡在中間的照舊。
- 靠近時卡住的失敗：先試 `RescueSearch`，再 Restage／RetrySame。
- 沒有方案時，仲裁階梯完全照舊。

**4. 第一次量測移到開局、慢的幀記錄是哪一段**
- 開局在 NavMesh 監看之後，用玩家的位置先量一次、算一次方案（`ObstacleProbe.Warm`，開局分段 `coreV2.rescueWarm`）。
- 量測那一個 tick 拆成 `failure`／`rescue.probe`／`rescue.plan`／`rescue.event`。
- `perf.frame` 新增：
  - `gcFrames`：這 5 秒內有垃圾回收的幀數；
  - `hostsTop`：hosts 裡最花時間的那個呼叫；
  - `worst` 多了 `gc`、`hostPart`、`hostPartMs`。
- hosts 拆成 `lateTargets`／`culling`／`orbitSleep`／`moverAdapters`／`generalBots`／`testTools`。
- 記錄：`v2.agent.summary` 的 `rc174a`；分析器「RC174a」一節。

**離線驗證**
- RC169 QA 新增第 76 節：
  - 量測範圍（2～4 m、edge 長度加 0.5 m）、從入口量、射線長度；
  - 沒有正面就不自救；
  - 強制失敗直接自救的條件、仲裁階梯的順序（入口那一側、已經過去、沒有方案、靠近時卡住）；
  - F12 選項、開局的第一次量測、tick 分段、hosts 分段與垃圾回收記錄；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`，也沒有寫死地圖。
  - 共 1641 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5548 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC174 動作選擇：沒有正面不再是 Walk 或 `noFaceLandingTooFar`，改成 `noObstacle`；
  - RC174 可行性：正面上限從 1.5 m 改成 4 m（1.8 m 可行、4.2 m 不行）；
  - RC174 接線：量測從入口開始（`Measure(staging, way, reach)`）；
  - RC173x 最慢一幀的複製改成區塊（多記垃圾回收與 hosts 分段）；
  - 版本字串 RC174 → RC174a。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC174a-SPT416`。
2. 分析器「RC174a」：`Probe from entry`，開局量測的 ms 和結果有寫出來。
3. **自救驗收**：
   - 開 F12 測試工具，打開「18 強制失敗後直接自救」；
   - 用測試 Bot 走有 Vault／Climb 的 link；
   - 「12 強制失敗類型」選 ExecuteStalled 或 ApproachStalled，按「13 強制失敗快捷鍵」（數字鍵 4），累積 20 次以上；
   - 分析器「RC174」的 `Acceptance`：自救 20 次以上，其中不靠傳送的 50 % 以上；
   - 「RC174a」的 `Plans measured from the entry` 列出方案與不做的原因。
4. 平常和 PIT 隊友玩（18 關掉）：PIT 隊友的自動傳送次數不應高於 RC172。
5. **NavMesh 改變**：打開 F12「12 除錯：視為 NavMesh 已改變」玩一局，`NavMesh: changed True (forced True)`，端點失效的 link 為 0。這局玩完**記得關掉**。
6. 如果還有卡頓的幀，看「RC174a」的 `worst ... gc`、`host part`，就知道是垃圾回收還是哪一個呼叫。
7. F12 07 維持 AllNonPit。
8. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.v2outcomes／candidates／learningaudit／linkids／navmesh.json`、`global.templates.v2.json` 一起給我。

**還沒做**：RC175（自動發現（實驗）、完整驗收；Boss 測試 Bot 生不出來的問題）。

## RC174：自救與泛化 v2（零樣本自救、樣板庫、edge 信心、NavMesh 改變偵測）

這版是 roadmap 的 RC174。RC173z1 的兩項實機確認（存檔不再卡、第一次通過結束不再卡）和這版一起測。

所有規則都是通用的：不針對某張地圖、某個位置或某一條 link，也不依賴 SAIN／ORBIT／PIT 的特定版本。用到的遊戲 API：
- 碰撞層用 EFT 自己的 `LayersMaskController.HighPolyWithTerrainMask`；
- NavMesh 用 Unity 的 `NavMesh.SamplePosition`／`CalculateTriangulation`。

**1. 零樣本自救（`ObstacleProbe`、`Generalizer`、`AgentRescue`）**
- 誰會做：只有 PIT 隊友與測試 Bot。一般 Bot 照舊，不嘗試。
- 什麼時候做：通過失敗後，仲裁階梯原本的兩步 `ZeroShotRescue`（有嘗試過的失敗）和 `RescueSearch`（靠近時卡住）不再跳過。
- 先量前面的障礙物（每次失敗只量一次），從腳下往前打射線，量出：
  - 正面多遠、頂端多高、多厚；
  - 落地點高低差、頭頂空間、後面還有多少空間；
  - 落地點和頂端是否在 NavMesh 上。
- 從量到的形狀決定動作：
  - 0.35 m 以下的台階：直接走；
  - 1.5 m 以下：翻過去（Vault）。落地點接近頂端時改成爬上去（Climb）；
  - 更高：不做。
- 可行性。以下任一項不符就不做：
  - 落地點（Climb 是頂端）要在 NavMesh 上；
  - 頭頂空間：Vault 0.9 m、Climb 1.5 m；
  - 助跑要有 0.6 m；
  - 正面在 1.5 m 以內。
- 評分 = 成功率估計 × 形狀相似度 × 可行性，0.6 以上才做。這個門檻和仲裁階梯 `ZeroShotRescue` 的門檻相同。
  - 沒有同一動作的樣板時，只靠舊系統的經驗，最高也到不了 0.6，所以不做；
  - 樣板本身大多失敗時也不做。
- 怎麼做：
  - 照量到的障礙物建一條臨時 edge（id 1500000 起），起點在正面前 0.5 m，終點在量到的落地點；
  - 這條 edge 只有這隻 Bot 自己用，不發布；
  - 和換到替代 edge 走同一條路（`SwitchToAlternate`），從助跑點開始。
- 結果：
  - 原生成功一次只記成候選，寫在 Core v2 的學習存檔（`CoreV2Rescue`）；
  - 要通過該類別的最少次數才會發布，Walk 也至少 2 次；
  - 自救後還是被傳送的次數會另外記錄。

**2. 樣板庫（`TemplateLibrary`，`Data/CoreV2/global.templates.v2.json`）**
- 每局開始時，從已學到的 edge 建樣板。每個樣板是一種動作配一種形狀（高度與落地點分格），只計原生成功，記錄參數的中位數。
- 每張地圖的樣板都會合併；隔離或停用的不算。
- 舊系統的經驗（`Data/Learning/global.traversalprofiles.json`，只讀）當作先驗：
  - 舊系統的恢復傳送不算成功；
  - 先驗最多算 20 次嘗試，之後每多 20 次新嘗試，權重減半；
  - 成功率估計 =（成功 + 先驗成功率 × 權重 + 1）÷（嘗試 + 權重 + 2）。

**3. edge 信心（`EdgeConfidencePolicy`）**
- 六種狀態：
  - 假設：從沒通過；
  - 候選：通過次數還不到發布門檻；
  - 已驗證；
  - 可信：5 次以上、失敗不超過 1 成；
  - 隔離；
  - 停用。
- 可信的 link 成本打 85 折，其他照舊。

**4. NavMesh 改變偵測（`NavMeshWatch`，`Data/CoreV2/{map}.navmesh.json`）**
- 每局開始時算一次 NavMesh 的指紋，存檔裡同時記住每條 edge 的兩端站在 NavMesh 的哪裡。
- 指紋和上一局不同時，驗證每條 edge 都會比對兩端（看移得比較多的那一端）：
  - 0.15 m 以內：保留；
  - 0.5 m 以內：重新對齊並降成候選，要再原生通過該類別的最少次數才回來；
  - 更遠：這局隔離。
- 除錯選項 F12「12 除錯：視為 NavMesh 已改變」（預設關閉）：強制當成已改變。
- 記錄：`v2.navmesh`、`v2.agent.summary` 的 `rc174`；分析器「RC174」一節。

**離線驗證**
- RC169 QA 新增第 75 節：
  - 障礙物形狀分格與相似度；舊系統經驗的匯入與先驗權重；
  - 樣板的建立、合併與存檔讀回；
  - 動作選擇、可行性、評分與每一種不做的原因；
  - 臨時 edge 的位置與參數、候選紀錄、Walk 也要 2 次；
  - 仲裁階梯走到自救兩步；信心狀態與可信成本；
  - NavMesh 指紋、改變規則、降級後恢復、監看檔讀回；
  - 接線、存檔都走 `StoreWriter`、`Data/Learning` 只讀；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`。
  - 共 1631 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5538 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC169「自救還沒做（已知缺口）」：改成檢查自救的前置條件有在量；
  - RC170e 驗證結束的順序：前面多了 `NavMeshWatch.Finish()`；
  - 版本字串 RC173z1 → RC174。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC174-SPT416`。
2. **RC173z1 的確認**：照常玩一局（5 分鐘以上）。看分析器「RC173z1」：
   - `Store writes in play on the worker` 大於 0，`failed` 0；
   - 每次寫檔那 5 秒最慢的一幀低於 10 ms；
   - `JIT warm-up: started True, done True`；
   - `Slowest Core v2 tick` 不再是第一次通過結束時 17 ms 的 `decide`。
3. **RC174 自救**：
   - 開 F12 測試工具，用測試 Bot 走有 Vault／Climb 的 link；
   - 「12 強制失敗類型」選 Cycle（或 FellShort、ApproachStalled），按「13 強制失敗快捷鍵」（數字鍵 4），累積 20 次以上；
   - 分析器「RC174」的 `Acceptance`：自救 20 次以上，其中不靠傳送的 50 % 以上；
   - `Plans refused` 列出不做的原因。
4. 平常和 PIT 隊友玩：PIT 隊友的自動傳送次數不應高於 RC172。
5. **NavMesh 改變**：
   - 打開 F12「12 除錯：視為 NavMesh 已改變」玩一局，`NavMesh: ... changed True (forced by F12 12 True)`；
   - 每條 edge 都有比對（kept／realigned／quarantined），`with an end the validator did not find on the NavMesh` 為 0；
   - 這局玩完**記得關掉**。
6. F12 07 維持 AllNonPit。
7. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.v2outcomes／candidates／learningaudit／linkids／navmesh.json`、`global.templates.v2.json` 一起給我。

**還沒做**：RC175（自動發現（實驗）、完整驗收）。

## RC173z1：存檔改在背景寫、第一次翻越結束不再卡、JIT 預熱重新啟用

用 raid `20261121-174655`（RC173z，約 5.9 分鐘，4 隻 PIT 隊友都在 Core v2）檢查。

**RC173z 的三項都有作用**
- 換手 4 次以上的 line：0（目標 0；RC173y 那局 #1000009 換手 35 次）。順位跟著通行權 1 次，最多一條 line 換手 1 次。
- 門的清單在開局建好：214 個門、74.3 ms（`perf.raidStart` 的 `coreV2.doors`）；遊戲中掃描場景 0 次。第一次翻越不再卡 70～90 ms。
- 通過結果：Walk 55／55、Drop 18／18、Jump 7／7、Vault／Climb 9／9，沒有失敗。
- 卡住超過 8 秒：0；看門狗傳送 0、agent 傳送 0。12 次傳送都是你按 PIT F4。
- `LogOutput.log` 沒有 Bot Traversal 的錯誤。

這局剩下的是兩種卡頓。都改成通用規則，不針對某一個檔案或某一條 link。

**1. 每 30 秒一次 10～15 ms 的卡頓：Core v2 在遊戲中寫存檔**
- 把每 5 秒的幀記錄和寫檔事件對起來，每次寫 `bigmap.candidates.json`（68 KB）的那 5 秒，都有一幀 10～15 ms：1034.9、1065.0、1145.1、1175.2、1210.2、1240.3、1270.3、1320.4 s，最慢的一段都是 `coreV2`。寫 `bigmap.v2outcomes.json` 的那幾段約 9 ms。
- 原因：這兩個檔案每 30 秒在 Unity 的主執行緒上同步寫入（先寫暫存檔再取代），這一幀要等硬碟寫完。
- 新規則 1（`StoreWritePolicy`／`StoreWriter`）：
  - 遊戲中，檔案內容一樣在主執行緒產生，寫入硬碟改到背景執行緒；
  - 局結束（shutdown）時照舊在當下寫完，下一局讀到的一定是完整的檔案；
  - 同一個檔案還在排隊等寫時，新的內容直接取代舊的；舊內容絕不會蓋過新內容；
  - 寫入結果回到主執行緒才記錄（`v2.ledger`／`v2.candidates` 多了 `background`、`ms`）；寫失敗時存檔標回「有變更」，下一次再寫；
  - 學習稽核報告（`learningaudit.json`）也走同一條路。`Data/Learning` 仍然只讀不寫。
- 記錄：`rc173z1.stores`（背景寫幾次、局結束寫幾次、被取代幾次、失敗幾次、最慢一次幾 ms）。

**2. 第一次翻越「結束」那一次更新 17.4 ms（Rejoin #170，1029.8 s）**
- 這是這局最慢的一次 Core v2 更新，在 `decide` 段 17.2 ms：Chris 這局第一次通過結束、寫結果的那一刻。之後的通過結果都沒有這麼慢。
- 原因：通過結束的程式（`Crossed`，結果記錄很大）是這個遊戲行程第一次被呼叫，當下才編譯。
- RC173w 停掉 JIT 預熱，是因為第一次 Climb 還是卡 77 ms；RC173z 已經查出那 77 ms 是掃描場景找門，不是編譯。
- 新規則 2：
  - 外掛載入時（還在主選單、沒有進 raid）重新啟動 RC173v 的 JIT 預熱，在背景執行緒把 Core v2 的程式先編譯好；
  - 每一類（Walk／Drop／Jump／Vault）第一次的通過結果標成「第一次使用」，並把結束這一步拆成 `transition`、`result.api`、`result.event`、`result.ledger` 四段。下一局如果還慢，可以看出是哪一段。
- 記錄：`rc173z1.jit`（是否啟動、完成、編譯幾個方法、花幾 ms）。

**其他這局看過、不用改的**
- 1074.6 s 那一幀 34.6 ms：舊系統的學習一次登記了三段你的翻越（episode 11～13）。只發生一次，在 `FollowerTraversalTestRuntime.cs` 的舊系統裡，這版不動。
- 看門狗第 1 階段「沒抓住任何東西」6 次，都自己恢復：
  - 1017～1019 s 三隻：開局四隻擠在一起，互相讓路時被 PIT 煞車，你已經跑遠；
  - 1101～1103 s Knight、Ghost：你過 WalkThrough #199（往下 3.4 m）之前，牠們用 PIT 自己的跟隨在轉角慢了 3 秒；你一過，隊友就照你的路線走 #199；
  - 1261.5 s Leon：你停著不動，PIT 的跟隨距離還沒到。
- Leon 在 Jump #1000007 往後走 3.2 m：牠站在助跑區裡，被送到助跑區後面（RC173n，照設計）。

**離線驗證**
- RC169 QA 新增第 74 節：
  - 規則 1：遊戲中在背景寫、局結束在當下寫；舊內容不會蓋過新內容；
  - 用真的暫存資料夾寫檔：同一個檔案連寫兩次，留下的是新的、沒有留下暫存檔；局結束那一次寫完就是完整的，排在背景的舊內容不會再蓋過去；寫失敗會回報失敗；
  - 三個存檔都走 `StoreWriter`，結果在 Core v2 的更新裡回報；
  - 規則 2：每一類第一次的結果算第一次使用、結束這一步拆成四段、外掛載入時啟動 JIT 預熱；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`。
  - 共 1592 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5496 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC170e 結果存檔、RC172c 候選存檔「先寫暫存檔再取代」：改成檢查 `StoreWriter` 這樣寫；
  - RC173v、RC173w「JIT 預熱不啟動」：改成啟動；
  - 版本字串 RC173z → RC173z1。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173z1-SPT416`。
2. 照常玩一局（5 分鐘以上，讓存檔寫幾次）。看分析器「RC173z1」：
   - `Store writes in play on the worker`：大於 0，`failed` 0；
   - `Slowest frame in the 5 s window of each write`：目標低於 10 ms（RC173z 那局 10～15 ms）；
   - `JIT warm-up: started True, done True`；
   - `Slowest Core v2 tick`：第一次通過結束不應再是 17 ms 的 `decide`。
3. F12 07 維持 AllNonPit。
4. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：RC174（自救與泛化 v2）。開局 `StartRaid` 的約 300 ms 在舊系統裡，這版沒有動。

## RC173z：讓出去的通行權連同順位一起給、讓來讓去有上限、門的清單在開局建好

用 raid `20261121-163411`（RC173y，7.3 分鐘，4 隻 PIT 隊友都在 Core v2）檢查。

**RC173y 的項目**
- 排在 Walk／Drop 通過者後面、原地等的 15 次（規則 1 有作用）。
- 隊友經過 link 追過之後還自己走長的一般路：0（目標 0）。
- 通過結果：Walk 65／65、Drop 18／18、Jump 10／10（另有 1 次沒起跳就放棄）、Vault／Climb 7／7。
- 看門狗傳送 0、agent 傳送 0、外洩 0。16 次傳送都是你按 PIT F4。
- RC173y 的分段記錄找到了第一次翻越卡頓的位置（第 3 點）。

這局有一個新問題，以及卡頓的原因。都改成通用規則，不針對某一條 link 或某一隻 Bot。

**1. Climb #1000009：Ghost 和 Knight 在入口互相讓了 30 秒，誰都沒爬（253～283 s）**
- 四隻都要爬 #1000009（episode 9：4 次開始、0 次成功），最後是你按 F4 把牠們傳過去。Chris、Leon 在後面站了 27 秒。
- 分析器數到這條 line 的通行權換手 35 次（讓出 18 次、還回 17 次），中間沒有任何一隻開始通過。每一輪大約 1.8 秒：
  1. Knight 先排、拿到通行權，走向起點（離起點 1.1 m）；
  2. Ghost 離起點只有 0.6 m，比 Knight 近 0.5 m 以上，所以 Knight 把通行權讓給 Ghost（RC172c6「近的先走」）；
  3. Ghost 到起點要開始時，排隊順序卻還是 Knight 第一：排隊順序要近 1.0 m 以上才算，不然看誰先到（RC172b3）。Ghost 被判「排第二」，回去排隊，把通行權還回去（RC173o）；
  4. Knight 又拿到，Ghost 還是比較近，又讓給 Ghost……一直重複。
- 原因：「讓通行權」和「排隊順序」各用一套標準（0.5 m／1.0 m）。兩隻距離差在 0.5～1.0 m 之間時，兩套說法相反。RC173o 的 #1000041 也是這種情況。
- 新規則 1（`PortalAdmissionPolicy.TurnAfterYield`）：通行權讓給近的那隻時，排隊的順位也一起給（沿用 RC173q 的「讓出順位」）。拿到的那隻就是排第一，讓的那隻排第二。兩套說法不會再相反；就算拿到的那隻暫時被擋、把通行權還回去，下一個拿到的還是牠，不會換回去。
- 新規則 2（`MaxGrantTransfers` = 4）：同一條 line 的通行權在沒有任何一隻開始通過的情況下換手 4 次（讓出或還回都算），就不再讓給近的，直到有一隻開始通過。以後就算又有兩條規則說法相反，line 還是會前進。
- 記錄：`rc173z.turnsCarried`、`flipHolds`、`maxTransfers`。

**2. 第一次翻越那一次更新 77.6 ms：原因找到了（Vault #115，243.9 s）**
- RC173y 的分段指出時間在 `enter.event`（77.6 ms），也就是寫 `v2.agent.crossing` 記錄那一段；EFT 的翻越呼叫只花 0.878 ms。
- 這段記錄會檢查「翻越的路線上有沒有門」。capsule 沒碰到門時，就去問門的清單（`DoorLinkIndex`）。這是這一局第一次問，清單當場掃描整個場景（`FindObjectsOfType<NavMeshDoorLink>`），在遊戲進行中卡了一下。
- 之前幾版都一樣：RC173v 74.8／79.8／74.1 ms、RC173w 77 ms、RC173x 91 ms，都在該局第一次 Vault 或第一次過門。RC173v 的 JIT 預熱沒幫上忙，因為這不是編譯，是掃描場景。
- 新規則 3（`DoorLinkIndexPolicy`）：
  - 門的清單在開局 Core v2 的步驟裡建好（`perf.raidStart` 新增一段 `coreV2.doors`），翻越和過門時只讀清單；
  - 清單裡的門被破壞時，只把它從清單拿掉，不重新掃描場景。
- 記錄：`rc173z.doorIndex`（是否開局建好、門數、花幾 ms、遊戲中掃描幾次（目標 0）、拿掉幾個）。

**3. 開局那一幀 364 ms：拆開後的結果**
- 舊系統的 `StartRaid` 佔 306.8 ms。它在讀舊的學習資料（native-proven、skill evidence、profile）並清空上一局的狀態。
- Core v2 自己的步驟合計約 55 ms：匯入 21.3、整理 17.7、候選 10.7、合併 4.8 ms。沒量到的只有 2.0 ms。
- `StartRaid` 在 `FollowerTraversalTestRuntime.cs` 裡，依規定不在那裡加新邏輯，所以這版不動。這一幀在開局載入時，不影響遊戲進行中。

**其他這局看過、不用改的**
- Knight 324～348 s 被判「soft wait 太久」22 秒：先在 WalkThrough #200 等 Jump #89 的助跑區（8.2 s），再在 #89 排第二（11.2 s）。#89 和 Vault #126 共用一條 line（RC172c5 同位置），前面兩隻依序通過。這是排隊，不是卡住。
- 482～500 s Ghost 走錯方向、Chris 停住：都在你按 F4 之後，交回 PIT 的一般跟隨。Chris 是 PIT 自己的跟隨距離（12 m）還沒到；Ghost 走的是 PIT 自己的 NavMesh 路線。不是 BT 的規則。
- 排在後面「走去等待點」40 次（RC173y 的指標）：幾乎都是 #1000009 讓來讓去時，Ghost、Knight 每一輪都走回自己的起跑區。規則 1 解決後應該會降回來。

**離線驗證**
- RC169 QA 新增第 73 節：
  - 規則 1：順位跟著通行權（讓的那隻原本從拿的那隻得到的順位會還回去）；用 #1000009 的距離（1.27／0.75 m），舊規則 Ghost 排第二，新規則 Ghost 第一、Knight 第二；
  - 重播 #1000009：Ghost 拿到 Knight 讓出的通行權，到起點再要一次可以通過；還回去之後 Knight 還是第二，不會再換手；
  - 規則 2：換手 4 次之後不再讓出；policy 本身的判斷也一致；
  - 規則 3：只有這局還沒有清單時才掃描場景；開局在 agent 重設之後建好清單；遊戲中只讀清單；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`。
  - 共 1582 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5486 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC172c6 的讓出規則接線檢查，改成多帶這條 line 的換手次數；
  - RC173o 的 #1000041 模擬：Ghost 拿到 Chris 讓出的通行權後，現在連順位一起拿到，所以是 Ghost 通過、Chris 排第二（原本是 Chris 通過）；「還回去之後 line 照樣前進」這一點不變；
  - 版本字串 RC173y → RC173z。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173z-SPT416`。
2. 照常玩一局，找 Vault／Climb 或窄的入口讓四隻排隊。看分析器「RC173z」：
   - `Lines whose grant changed hands 4+ times`：目標 0；
   - `Door links: found at the raid start True`，`scans in play` 目標 0；
   - `Slowest Core v2 tick`：第一次 Vault 不應再是 70～90 ms 的 `enter.event`。
3. F12 07 維持 AllNonPit。
4. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：RC174（自救與泛化 v2）。開局 `StartRaid` 的 307 ms 在舊系統裡，這版沒有動。

## RC173y：排在後面的不退步、最後一隻跟著大家走、卡頓拆段

用 raid `20261121-141132`（RC173x，10.1 分鐘，4 隻 PIT 隊友都在 Core v2，12 場戰鬥）檢查。

**RC173x 的項目都有改善**
- `approachStalled` 0（只靠直線距離才算有進度 18 次）；開局 `groupNoSpot` 0。
- 隊友傳送 0、看門狗傳送 0、外洩 0。
- 通過結果：Walk 61／61、Drop 16／16、Jump 4／4、Vault／Climb 13／14（#117 失敗的是一般 Bot）。

你回報的兩件事都找到原因，改成通用規則，不針對某一條 link 或某一隻 Bot。

**1. 斜坡 WT + Dropdown：後面排隊的隊友會先後退一步（WalkThrough #1000025 → DropDown #1000026，514～519 s）**
- 每次輪到下一隻開始走 #1000025，排在牠後面的隊友就被要求「離開正在通過那隻的起跑區」（RC173i 的規則），走到更後面的等待點，再走回來：
  - Knight、Leon 各退 0.2 m；
  - Ghost 退了 0.9 m（離起點 1.3 m 退到 2.4 m）。
- 但這三次，等的隊友都站在「正在通過那隻」的後面 0.8～1.6 m。WalkThrough 和 Drop 的通過只會從身體往前走，不會往回，所以站在牠後面根本不擋路。
- RC173i 的規則原本是為了「通過的那隻從等待者後面跑進來」的情況，那個情況照舊。
- 新規則（`WaitSpotPolicy.LeadInMatters`）：
  - 正在通過的是 Walk 或 Drop，而等待者在牠後面超過 0.6 m 時，不必離開起跑區，原地等；
  - Vault（會先往後走到助跑點）和 Jump（要助跑）照舊；
  - 等待者在通過者旁邊或前面、通過者從後面跑進來時照舊。
- Drop 那一步本身沒有退步：三次都從身體所在的位置直接往下（RC173s 規則 6）。
- 記錄：`rc173y.waitsBehindHolder`。

**2. 排隊最後的隊友直接繞遠路（WalkThrough #1000016 之後，454～466 s）**
- 四隻依序通過 #1000016 之後，下一個要跟的示範（#217）的起點走不到：
  - Ghost、Knight、Leon 都改成「經過 link 追玩家」，走 #160、#190 上樓梯，大約 13 m；
  - Chris 排最後，晚 1.4～3.2 秒出來，身後的足跡比較長（21.8 m），所以一般 NavMesh 的路（27.6 m）剛好落在「足跡 × 1.2 + 2 m = 28.2 m」以內，被判定可以跳過，交回 PIT 自己的跟隨；
  - PIT 的路不會走 BT 的 link，Chris 從下面繞了約 25 m，比其他三隻晚約 4 秒到（Leon 的 28.0 m 剛好超過 27.6 m，才沒有繞）。
- RC173h 已有「隊友走過這個示範，就不要自己走比足跡長 1 m 以上的一般路」，但它只算「通過」，沒算「經過 link 追過去」。
- 新規則（`TrailPolicy.TeammateTookLinks`）：
  - 隊友正在通過、已經通過，或因為這一步不能用而經過 link 追過去，都算「隊伍走的路」；
  - 這時一般路比足跡長超過 1 m，就不跳過：這一步能用就照足跡通過，不能用就跟大家一樣經過 link 追；
  - 只有一隻時照舊；一般路真的比較短時照舊跳過。
- 記錄：`v2.trail.teammate` 新增 `chased`；`rc173y.teammateChaseHolds`。

**3. 第一次翻越那一次更新 91 ms（Execute #1000002）**
- RC173x 的分段找到時間在 `decide` 這一段（90.7 ms），EFT 的翻越呼叫只花 0.654 ms。這一段包含進入 Execute 的全部工作。
- 這是整個遊戲第一次 Vault（這次只玩一局）。RC173v 的 JIT 預熱只處理 BT 自己命名空間的程式碼，所以剩下的可能是 EFT 自己的程式碼、其他模組接在 TraversalApi 上的程式碼，或第一次用到的記錄欄位型別。
- 新記錄（`v2.agent.summary` 的 `scheduler`）：
  - 進入 Execute 再拆成 `enter.lease`、`enter.begin`（executor 開始，含 EFT 的查詢）、`enter.api`（其他模組）、`enter.event`（記錄內容）；狀態機判斷本身叫 `decision`；
  - `maxFirstUse`：最慢那次是不是這個遊戲裡第一次進入這種通過。
- 下局就能看出是哪一段，再決定怎麼預熱或分散。

**4. 開局那一幀 454 ms，其中 raidStart 340 ms**
- RC173x 的記錄找到最慢一幀在開局，`raidStart` 佔 339.5 ms，沒量到的 0；但 raidStart 是一整塊（三個呼叫）。
- 新記錄 `perf.raidStart`（每局一次）：舊系統的 `StartRaid`、RC164 重設，以及 Core v2 開局的每一步（存檔、取消發布、agent、掛勾點、learning audit、候選、匯入、合併、整理）各花多少，最大的一段（`top`）和沒量到的時間。

**其他這局確認、不用改的**
- #1000026 的三次 Drop 都從原地開始（`dropAheadStarts` 2 + 起點就在 Drop 裡 1），沒有退步。
- #162 Leon 被自己的 AI 接手（戰鬥中）後放棄 2 次，之後走的一般路比足跡短（18.8／25.0 m），不是繞路。
- #117 Vault `vaultNoState`：一般 Bot，回到起點就好了，沒有傳送。

**離線驗證**
- RC169 QA 新增第 72 節：
  - 規則 1：後面超過 0.6 m 才算「在後面」，只適用 Walk／Drop；Vault、Jump、旁邊或前面、從後面跑進來都照舊；
  - 模擬 #1000025 的三次：舊規則三隻都要退，新規則都不退；RC173i 的情況照樣要退；
  - 規則 2：模擬 ep 20 四隻：舊規則「追、追、追、跳過」，新規則四隻都追；只有一隻時照舊跳過、一般路真的短時照舊跳過、能用的一步照樣通過；
  - 規則 3：最慢那次記下是不是第一次使用（較快的不會蓋掉，換局清空）；進入 Execute 的分段順序；
  - 規則 4：最長一段的選法（NaN 不算、同長取前面）；開局的分段順序；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`。
  - 共 1573 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5477 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC173h 的隊友規則接線檢查，改成新的 `TeammateCrosses(..., out bool teammateChased)`；
  - RC173k 的 `ApiStart()` 到 `v2.agent.crossing` 距離上限 200 → 360 字（中間多了 `enter.api` 分段）；
  - 版本字串 RC173x → RC173y。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173y-SPT416`。
2. 照常玩一局，找有排隊的地方（斜坡、窄門），以及隊友走散的地方。看分析器「RC173y」：
   - `Waiters left where they stood behind a Walk / Drop holder`：應該有幾次；`walks to a wait spot out of the own link lead-in` 應少於 25；
   - `plain rounds > trail + 1 m taken after a teammate chased the same step`：目標 0；
   - `Slowest Core v2 tick`：看最長的是哪一段、是不是 `first Execute`；
   - `Raid start`：看最大的是哪一段。
3. F12 07 維持 AllNonPit。
4. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：RC174（自救與泛化 v2）。第一次翻越與開局的卡頓，要等 RC173y 的分段記錄找到是哪一段之後再處理。

## RC173x：走向起點的進度、開局疊在一起的讓路、卡頓記錄是哪一段

用 raid `20261121-131021`（RC173w，9.3 分鐘，AllNonPit，4 隻 PIT 隊友都在 Core v2，沒有戰鬥）檢查。

**RC173w 的三項都有改善**
- 開局 Core v2 那一幀 42 ms（上一局 1365 ms）；類型查詢 5 次，最慢 0.294 ms。
- 隊友傳送 0、看門狗傳送 0、外洩 0。
- 轉圈 1 次（上一局 15 次）；讓路／休息擋下的寫入 363 次，其中穿過玩家 1 次。
- 通過結果：Walk 56／56、Jump 5／5、Drop 16 + 1 部分、Vault／Climb 8／9。

查出四件事，都改成通用規則，不針對某一條 link 或某一隻 Bot。

**1. 衝刺煞車時走過轉角，被當成卡住（Chris，WalkThrough #170，139.2 s）**
- Chris 以 5.5 m/s 衝刺時被接手，離起點 2.94 m，NavMesh 路線有 3 個轉角。
- EFT 的衝刺煞車動作把身體帶過了第一個轉角（沒進到算「到達」的 0.35 m 內），所以「沿路線還剩幾公尺」從 3.01 變成 3.06 m；但身體其實離起點近了 0.66 m（2.28 m）。
- RC169g 只看沿路線的距離：0.75 秒沒少 0.3 m 就算 `approachStalled`，失敗處理把一個正在走進來的隊友退回去重來（之後有通過）。
- 新規則（`ApproachProgressPolicy`）：
  - 沿路線剩下的距離（繞牆時用）或直線距離（切過或衝過轉角時用），任一個創新低 0.3 m 都算有進度；
  - 真的停住（包括被牆擋住）兩個都不會變，0.75 秒後照樣算卡住；
  - 兩個最佳值都只會變小，來回走動不算進度。
- 記錄：`v2.agent.summary` 的 `rc173x.approachStraightProgress`（只靠直線距離才算有進度的次數）。

**2. 開局四隻疊在一起，3 秒都讓不開（121.3～124.1 s）**
- 四隻隊友出生在同一點，貼著玩家；每隻都找到相同的 6 個讓路點（1.8 m 外、背向玩家），但其中只有 3 個彼此相距 0.9 m 以上，所以一定有一隻要留在原地。
- 群體規劃要求移動者的路線離「留在原地的隊友」0.55 m 以上；四隻的起點都在同一點，任何路線一開始就在那 0.55 m 內，所以每個方案都是 `pathThroughStuck`，四隻全部不動：3 秒內 36 次 `groupNoSpot`，直到玩家自己走開。
- 新規則（`GroupYieldPlanner.PathClearOf`）：
  - 路線的起點本來就跟某個身體重疊（不到 0.55 m）時，只要求「一路離開它」：不比起點更靠近，離開 0.55 m 之後就不再回到 0.55 m 內；
  - 起點本來就離得夠遠的路線，照舊要保持 0.55 m；
  - 留在原地的隊友和不能動的隊友都用同一條規則。
  - 這局的情況：三隻各自走開，第四隻下一次判斷就有空間。
- 記錄：`yield.group` 新增 `overlapStarts`；`rc173x.groupOverlapMoves`。

**3. 開局那一幀 478 ms，大部分沒被量到**
- 這局最慢的一幀 477.8 ms（126.3 s 那一段），但各子系統加起來只有約 100 ms。
- 沒量到的是：開局處理（`StartRaid`、`CoreV2Host.RaidStarted`）、別的模組相關的每幀工作（ABPS／ORBIT 補丁、一般 Bot、測試工具），以及找隊友。
- 新記錄（`perf.frame`）：
  - 新子系統 `hosts`、`scan`、`raidStart`；
  - 每 5 秒的最慢一幀另外拆開：`worst.ms`、最大的子系統 `worst.top`／`topMs`、沒有任何子系統量到的 `unmeasuredMs`。
- 下局就能看出開局卡頓在哪一塊，再決定怎麼分散。

**4. 第一次翻越那一次更新 76 ms，EFT 的翻越呼叫只有 0.88 ms**
- 這局 Core v2 最慢的一次更新是 76.2 ms（Execute，第一次 Vault #1000004），EFT 自己的翻越呼叫只花 0.883 ms，所以時間花在別處。
- 記錄寫入是在背景執行緒做序列化，主執行緒只放進佇列，不是原因。
- 新記錄：每次更新分段計時（watch、body、portal、executor、state、decide）；最慢的那次記下最長的一段（`scheduler.maxSection`、`maxSectionMs`）。

**其他這局確認、不用改的**
- #198 分析器報「較遠的先過」1 次：Knight 晚到、排在隊伍第 2 位，照規則本來就不會拿到通行權（只有排第 1 的才會換）。分析器改成只算排第 1 的。
- #109 Vault `vaultNoState`、#74 Drop `executeTimeout`：都是一般 Bot。#109 EFT 拒絕翻越，回到起點就好了。#74 的 link 終點比起點高，身體衝過終點站在更高的地方，最後當成部分完成。兩次都沒有傳送。
- 看門狗第 1 階段 3 次（`wrongDirection`），都自己恢復了。

**離線驗證**
- RC169 QA 新增第 71 節：
  - 進度規則：路線或直線創新低 0.3 m 才算、NaN 不算；
  - 模擬：Chris 的情況舊規則 0.8 秒 `approachStalled`，新規則走進去；被牆擋住的 1.1 秒、來回走動的 0.8 秒照樣卡住；
  - 重疊起點的路線判斷（走開可以、穿過不行、起點夠遠的照舊 0.55 m、離開後再回來不行）；
  - 模擬開局四隻疊在一起、6 個讓路點：三隻走開、彼此相距 0.9 m 以上、一隻留下；站在不能動的隊友身上也能走開；
  - 最慢一幀的未量到時間；`hosts`／`scan`／`raidStart` 的量測位置；
  - 分段計時：最慢那次記下最長一段，較快的不會蓋掉，換局清空；分段順序；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`。
  - 共 1561 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5465 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC169g 的走向起點進度檢查改成 `ApproachProgressPolicy.Step`；
  - 版本字串 RC173w → RC173x。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173x-SPT416`。
2. 照常玩一局，開局先站著不動幾秒（讓隊友疊在一起）。看分析器「RC173x」：
   - `Group yields that walked off a teammate`：開局應該有幾次；`groupNoSpot` 應遠少於 36；
   - `Worst frame`：看最大的是哪一塊（`raidStart`／`hosts`／`scan`），以及 `unmeasured` 還剩多少；
   - `Slowest Core v2 tick`：看最長的是哪一段；
   - `approachStalled`：目標 0；`Approach progress seen on the straight line only` 會有一些。
3. F12 07 維持 AllNonPit。
4. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：RC174（自救與泛化 v2）。開局與第一次翻越的卡頓，要等 RC173x 的記錄找到是哪一段之後再處理。

## RC173w：開局不卡頓、隊友自己的 AI 在動時交還、讓路後不被拉回

用 raid `20261121-115454`（RC173v，9.9 分鐘，AllNonPit，4 隻 PIT 隊友都在 Core v2）檢查。

**RC173v 的三項都有改善**
- 看門狗傳送 0 次（上一局 4 次）；戰鬥後的等待照規則記錄。
- 靠近 link 的快速掃描 4660 次；一般 Bot 外洩 1 次（上一局 3 次）。
- 通過結果：Walk 18／18、Vault／Climb 9／9、Jump 1／1、Drop 14 + 1 部分 + 1 失敗（就是下面第 3 項的傳送）。

查出五件事，都改成通用規則，不針對某一條 link 或某一隻 Bot。

**1. 開局卡 1.4 秒**
- 這局最慢的一幀 1784 ms；其中 Core v2 在開局那一幀用了 1365 ms（前三局只有 36～51 ms）。
- 原因：RC173v 第一次查詢隊友的 AI 動作時，用了 Harmony 的 `AccessTools.TypeByName`。名稱不含組件時，它會把所有已載入組件的每一個類型列舉一遍；有載入失敗類型的組件還會每次都再丟一次例外。離線量到 25 個組件就要 80 ms，遊戲裡的組件多很多。
- 新規則（`TypeLookup`）：
  - 別的模組的類型一律用完整名稱逐一問各個組件（`Assembly.GetType`），不列舉、不丟例外，每次遠低於 1 ms；
  - 仍然只用名稱，不寫死對方的組件或版本；找到就快取，找不到不快取（之後才載入的模組仍然找得到）。
- 全部 8 個查詢點都換掉了：PIT Follow 步態、BigBrain 動作、ABPS 豁免、ORBIT 休眠、ORBIT 敵意、ORBIT 管理器、測試名單。
- 記錄：`v2.agent.summary` 的 `rc173w.typeLookup`（次數、快取、找不到、總毫秒、最慢一次是哪個名稱）。

**2. 預先編譯沒有效果**
- 第一次 Climb 那一幀還是 77 ms，跟 RC173v 之前一樣。所以尖峰不是 BT 的 JIT。
- RC173w 不再啟動預先編譯（程式保留，`scheduler.jit.started` 會是 False）。
- 新記錄：`v2.agent.vault` 的 `injectMs` 和 `scheduler.maxInjectMs`，量 EFT 自己的翻越呼叫花多久。下局就能確認尖峰是不是在 EFT 裡面。

**3. 隊友自己的 AI 在動時，還是被當成「走不到起點」而傳送（1 次）**
- 393.2 s：Ghost 在臨時 Drop #1000016 排隊時，SAIN 正在找掩體、搜索（`SeekCoverAction`、`SearchAction`）。
  - 387.4 s 輪到它，但身體是 SAIN 在控制，沒走向起點；0.75 秒後 `approachStalled`；
  - 失敗處理一路重試，最後在 393.2 s 傳送。
- 原因：RC173v 只讓看門狗等隊友自己的 AI；正在排隊或走向起點的足跡步驟還是照常計時。
- 新規則（`OwnAiReleasePolicy`）：
  - 足跡步驟只在追蹤、排隊、走向起點時（還沒接手身體）檢查；
  - 隊友自己的 AI 控制身體期間，走向起點的卡住／逾時不算失敗；
  - 連續 1 秒都是自己的 AI，就把這一步交還（`ownAi`，不算失敗、不進失敗處理、不傳送）；
  - 自己的 AI 在動時，足跡也不會發下一步。回到 PIT Follow 後照常再發。
  - 路線上的 link（Bot 自己的路要過的）和已經開始執行的通過都不受影響。
- 記錄：`v2.agent.ownAi`（哪個動作、在哪個狀態、幾秒）；`rc173w.ownAiReleases`、`ownAiAssignRefused`。

**4. Knight 讓路後被拉回，原地繞了 8 次（489～552 s）**
- 玩家站著不動。Knight 讓開後，PIT 的隊形點剛好在玩家另一側 3 m，PIT 每 3 秒叫它走過去，路線直接穿過玩家（離玩家中心 0.13 m），又觸發讓路，於是一直繞。
- 原因有兩個：
  - RC172b2 以後，Core v2 隊友不算舊核心的隊友，移動守衛整個略過它們，所以讓路／休息時擋 PIT 寫入的規則（RC165e／RC166f）從沒用上。這局「休息時擋下的目的地」是 0。
  - 休息規則只擋「比現在更靠近玩家」的目的地；這個隊形點跟現在一樣遠，所以舊規則也會放行。
- 新規則（`CrowdWritePolicy`、`YieldPolicy.RestPathThroughPlayer`）：
  - Core v2 的 PIT 隊友也套用讓路／休息的寫入規則，但只有這兩條，不套舊核心的其他權限；BT 自己的寫入永遠不擋。PIT 的 `GoToByWay` 隊形路線一樣判斷。
  - 休息時，從隊友到目的地的直線如果在 1 m 內經過站著的玩家，也擋下；隊友留在讓開後的位置，玩家移動 2 m 以上、離開 7 m 或 60 秒後照常結束。
- 記錄：`rc173w.crowdRefusals`、`restThroughPlayer`；`v2.motion.quality` 新增 `crowd`（`yield`／`rest`），分析器把讓路中的轉圈分開算。

**5. 一般 Bot 外洩 1 次（431.4 s，Climb #1）**
- 記錄的路線沒經過這條 link，看不出是掃描漏掉還是 Bot 自己爬上去。
- 新記錄：`link.leak` 的 `context.lastScanUsedLink`，表示上一次閒置掃描看到的路線有沒有經過這條 link。

**其他這局確認正常的**
- Core v2 每幀平均 0.16 ms；agent 例外 0；排隊卡住 0。
- 看門狗只有一次第 1 階段（Knight 325.6 s，4.6 秒後自己恢復）。

**離線驗證**
- RC169 QA 新增第 70 節：
  - 類型查詢：只接受完整名稱、找得到（含巢狀類型）、會快取、找不到不快取，兩次找不到不到 50 ms；Bot Traversal 裡沒有任何 `TypeByName` 呼叫；
  - 交還規則：只在追蹤／排隊／走向起點、只對足跡步驟、1 秒後交還；執行中永遠不交還；
  - 模擬：自己的 AI 控制時 1.0 秒交還、沒有失敗；在跟隨的身體仍然 0.8 秒 `approachStalled`；
  - 人群寫入規則的真值表；「穿過玩家」的判斷（在中間、1 m 內才算；沒走到、反方向、側邊都不算）；
  - 模擬 Knight 60 秒 20 次被叫回：舊規則 20 次都放行，新規則全部擋下；
  - 守衛的安裝位置、注入計時、外洩欄位；
  - 這些規則都不在 `FollowerTraversalTestRuntime.cs`。
  - 共 1548 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5449 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC172b 的 PIT 隊友呼叫點清單多了移動守衛（2 處）；
  - RC173v 的 BigBrain 查詢改成 `TypeLookup.Find`；
  - RC173v 的預先編譯改成「不啟動」；
  - 版本字串 RC173v → RC173w。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173w-SPT416`。
2. 照常玩一局，最好有幾場戰鬥。看分析器「RC173w」：
   - `Type lookups`：最慢一次應遠低於 1 ms；`Slowest Core v2 tick` 不應再出現開局上千 ms；
   - `Trail steps given back to the own AI`：有戰鬥時會有幾次；`agent teleports` 目標 0；
   - `EFT Vault / Climb injection`：第一次的毫秒數。如果接近 77 ms，尖峰就在 EFT 裡。
3. 站著不動，讓隊友擠過來讓路幾次。看 `Crowd write refusals` 和 `Circling windows`：讓路中的轉圈目標 0。
4. F12 07 維持 AllNonPit。`General bot leaks` 目標 0；如果還有，看 `last scan over the link`。
5. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：RC174（自救與泛化 v2）。要等 RC173w 確認開局卡頓、交還和繞圈這三項在實機上都改善後再開始。

## RC173v：看門狗等隊友自己的 AI、靠近 link 時快掃、第一次通過不卡頓

用 raid `20261121-103534`（RC173u，13.6 分鐘，AllNonPit）查出四件事，都改成通用規則，不針對某一條 link 或某一隻 Bot。

**1. 看門狗把剛打完仗的隊友傳送走（4 次）**
- 這局 4 次看門狗傳送全部發生在戰鬥剛結束時：
  - 447.9 s：Chris／Leon／Knight 同時被傳送（玩家以 5.3 m/s 跑走，相距 29～61 m）。當時三隻分別在 PIT 的戰鬥後停留（`CombatPostCombatLingerAction`）、SAIN 的隊友戰鬥、EFT 的 `PatrolCombatWaitAction` 裡。
  - 722.5 s：Knight 在兩次治療之間，停在 PIT 的戰鬥守點（`CombatHoldPositionAction`）。
- 原因：BT 判斷「戰鬥中」用的是 EFT 記憶（有敵人、被射擊、手榴彈、立即威脅），敵人一消失就算結束。但隊友自己的 AI 還沒回到跟隨（PIT 戰鬥層會再停留、守點、治療），BT 就把它當成卡住。
- 新規則（`OwnLogicPolicy`、`OwnLogic`）：
  - 看門狗只保證「想跟卻跟不上」的隊友。
  - BigBrain 目前執行的動作只要不是 PIT 的 Follow，就是隊友自己的 AI 在控制：改成軟性等待，20 秒後才算數。BT 不會在戰鬥、停留、守點、治療中把它傳送走；真的卡死 20 秒以上仍然會救。
  - `BrainManager.GetActiveLogic` 用「名稱 + 形狀」找，PIT 的 Follow 用類型名稱找，不寫死 BigBrain 或 PIT 的版本。
  - 找不到其中一個時，維持原本 8 秒的行為。
- 記錄：`v2.watchdog` 的豁免寫成 `ownLogic:<動作名稱>`；`v2.agent.summary` 新增 `ownLogic`（查詢次數、軟性等待次數）。

**2. 遠處一般 Bot 自己走過 link（外洩 3 次）**
- 三隻一般 Bot 離玩家 228～800 m，自己走過 #257（Vault）、#34（Climb）、#72（DropDown）。之前的 AllNonPit 局都是 0 次。
- 原因：RC173u 的分級更新讓 150 m 外的閒置一般 Bot 每 0.5 秒才掃一次路線，太慢。
- 新規則：閒置一般 Bot 離任何已發布 link 的起點 20 m 內時，不管離玩家多遠都每 0.1 秒掃一次。跑步時 20 m 大約 3 秒，可以掃到 30 次。
- 只有在距離規則要等超過 0.1 秒時才查 link 距離，所以平常不會多花時間。
- 記錄：`scheduler.nearLinkScans`。外洩事件 `link.leak` 新增 `context`，內容包括：
  - agent 狀態、離上次掃描幾秒、離玩家多遠；
  - 當時是誰的路線（BotMover／ORBIT／外部模組），以及這條路線是否經過那條 link；
  - Bot 自己的 AI 動作。

  下次可以直接分辨「掃描漏掉」和「Bot 自己翻過去」。

**3. 第一次通過時卡頓（74～80 ms）**
- 這三局最慢的 Core v2 幀（74.8／79.8／74.1 ms）都落在該局「第一次 Vault」或「第一次開門通過」的那 5 秒內。這是 .NET 第一次執行那段程式時的即時編譯（JIT）。
- 新規則（`JitWarmup`）：
  - 啟動時在背景執行緒把 Core v2 和 TraversalApi 的所有方法先編譯一次（`RuntimeHelpers.PrepareMethod`）；
  - 不執行任何程式、不呼叫 Unity、不跑靜態建構子。
- EFT 自己的翻越程式仍會在某個身體第一次翻越時由 EFT 編譯，這部分 BT 控制不了。
- 記錄：`scheduler.jit`（方法數、失敗數、毫秒）；最慢一次更新多記 `maxEdge`（哪條 link）。如果下局還有尖峰，可以分辨是 BT 還是 EFT 的程式。

**4. 隊友轉圈 5 次（「其他」類）**
- 查過每一段，都是隊友自己的 AI 在動，BT 都沒有接手：
  - 514.5 s：Knight 在 EFT 的 `PatrolCombatWait` 原地張望；
  - 669.3 s／671.3 s：Chris、Ghost 在 SAIN 戰鬥移動；
  - 700.9 s：Knight 在戰鬥中定點射擊；
  - 1036.8 s：Leon 剛結束 PIT 的守點指令。
- 421.0 s：Leon 在戰鬥中通過有門的 #164，等門的 4 秒裡轉身看敵人。
- 新記錄：`v2.motion.quality` 每一段都寫上當時的 AI 動作（`logic`）和 agent 狀態（`agent`）。分析器把轉圈分成「BT agent」「PIT Follow」「隊友自己的 AI」三類，只有前兩類算問題。

**取消的驗收**
- Smoothie 開／關比較：依你的指示取消，之後不再列入。

**其他這局確認正常的**
- Drop 4／4、Walk 6／6，排隊卡住 0，agent 傳送 0。
- Core v2 每幀平均 0.083 ms。
- 移動模組守衛已安裝，沒有任何寫入被擋（這局沒有登記的外部模組）。
- `LogOutput.log` 裡的 `IndexOutOfRangeException` 來自 AmandsGraphics，不是 BT。

**離線驗證**
- RC169 QA 新增第 69 節：
  - AI 動作的分類與豁免：Follow、未知維持原規則，其他 AI 改成軟性等待，指令／治療仍是硬性；
  - 看門狗模擬：跟隨中卡住 8 秒傳送，自己的 AI 控制時 20 秒後才處理；
  - 以名稱和形狀找 BigBrain API，沒有寫死版本；
  - 排程的 link 規則：遠處 Bot 以 6.5 m/s 衝向 link 的 60 fps 模擬，最後 20 m 掃描 25 次以上、間隔不超過 0.12 秒；
  - 預先編譯的範圍（只有 BT 的 Core v2 與 TraversalApi）與安裝位置；
  - 外洩記錄的欄位，在 agent 結束前讀取；
  - 轉圈記錄的 AI 動作欄位。
  - 共 1528 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5426 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC173 的閒置節流檢查改成先算間隔；
  - RC173u 的計時檢查多帶 link 編號；
  - 版本字串 RC173u → RC173v。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173v-SPT416`。
2. 照常玩一局，最好有幾場戰鬥，打完後馬上跑開。看分析器「RC173v」：
   - `Watchdog teleports` 應該是 0，或只有 20 秒以上的真正卡住；
   - `waited on` 會列出等了哪些 AI 動作。
3. F12 07 維持 AllNonPit。看：
   - `General bot leaks`：目標 0；如果還有，`context` 會說明原因；
   - `near-link scans`；
   - `compiled ahead` 的 `done` 應該是 True，`prepared` 有數千個。
4. 第一次 Vault／開門通過時，`slowest tick` 應該明顯低於 74 ms。
5. 敵人追擊驗收（F12「07b」）和 SAIN／ORBIT 戰鬥移動，有空再跑。
6. 把 `.jsonl`、`LogOutput.log`，以及 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：RC174（自救與泛化 v2）。要等 RC173v 確認看門狗、外洩和尖峰這三項在實機上都改善後再開始。

## RC173u：把剩下的項目做完（不再調整 Jump／Drop／排隊）

這版不再調整通過的細節，而是把 RC173t 列的「還沒做」逐項收掉。每一項只有兩種結果：用程式做完並離線驗證；或者用 raid `20261120-223650` 的資料查清楚原因，確定不是 BT 的行為、或這局已經不再發生。

**用程式做完的**
1. **移動模組在 Suspend 之後仍寫入移動**（`MoverWritePolicy`、`MoverWriteGuard`）
   - 用 `TraversalApi` 登記的模組，在 BT 呼叫 `Suspend` 之後，如果自己的組件還在呼叫 `Player.Move`：
     - 這些寫入一律擋掉；
     - 0.25 秒之後的寫入開始計數，第 10 次就停用這個登記（`v2.api.moverWrites`，原因 `movedWhileSuspended`）；
     - 被停用的登記，它的 Bot 一直擋到 BT 放手為止。
   - 寫入者只用組件名稱判斷（略過 BT、EFT、Harmony、MonoMod、Unity、mscorlib 的呼叫層），所以 EFT 自己和其他模組的寫入不受影響。
   - `Player.Move` 和它的覆寫都用「名稱 + 第一個參數是 `Vector2`」找到，不寫死版本或模組名稱，SAIN／ORBIT／PIT 更新也不用改。
   - 沒有暫停中的 Bot 時，這個掛勾只做一次計數檢查。
2. **`IsPostureHeld`**（公開 API v3）
   - `TraversalApi.IsPostureHeld(bot)`：BT 正在固定這隻 Bot 的姿勢（Core v2 蹲著通過，或舊跟隨的蹲姿）。
   - 這段時間經過 `BotOwner.SetPose`、`BotMover.SetPose`、`BotMover.TargetPose`、`BotLay.TryLay` 的姿勢寫入原本就會被擋（RC171h），現在其他模組也能先查詢。
   - `docs/Api-ForModAuthors.md` 已更新。
3. **`AgentScheduler` 分級更新與每幀預算**
   - 只排程「閒置中的一般 Bot」（F12 07 = AllNonPit）：
     - 離玩家 60 m 內每 0.1 秒掃一次路線（和 RC173 一樣）；
     - 150 m 內每 0.25 秒；
     - 更遠每 0.5 秒。
   - 每幀最多 8 次閒置掃描、0.6 ms；超過的留到下一幀，會輪流掃到。
   - 排隊、走向 link、通過中、看著路線上 link 的 Bot，以及所有 PIT 隊友和測試 Bot，仍然每幀更新，行為不變。
   - 每次 agent 更新都計時，寫進 `v2.agent.summary` 的 `scheduler`（次數、平均、最慢一次和當時的狀態、超過 2 ms 的次數），下次可以直接查出這局那次 79.8 ms 的尖峰是哪個狀態。
4. **QuestingBots 1.2.0／LootingBots 1.8.0 呼叫的離線驗證**
   - 直接讀取放在專案旁邊的原始碼壓縮檔，確認 F12 測試 Bot 的兩種模擬和它們的呼叫一致：
     - QuestingBots：`NavMesh.CalculatePath(start, end, -1, path)` 之後 `GoToByWay(corners, reachDistance)`，到達距離預設 0.5 m；
     - LootingBots：`GoToPoint(dest, true, -1f, false, false)`。
   - 壓縮檔不在時，用記錄下來的呼叫比對 BT 的模擬。
5. **分析器把轉圈依原因分開**
   - raid 剛開始、所有隊友生在同一點互相推開的：EFT／PIT 行為；
   - 被跑過來的身體擋到、側身讓開的：碰撞讓位，是正確行為；
   - 其他：真正要看的，目標 0。

**用資料查清楚的（raid `20261120-223650`）**
- **PIT 跟隨在玩家附近轉圈（3 次）**：都不是 BT 的問題。
  - 90.8 s／92.2 s：raid 開始時 4 個隊友和玩家生在同一點（相距 0.47 m），身體互相推開（`nearBody` 1.5 s）。
  - 221.5 s：玩家以 4.9 m/s 衝向 Chris（最近 0.74 m），Chris 側身讓開後再跟上（碰撞讓位）。
- **跟隨時玩家在動、隊友停住（`stuckWhileLeaderMoves` 17 段）**：
  - 都是 PIT Follow 擁有身體時的 1.5 秒左右停頓；
  - BT 沒有寫入停止或零輸入（`stopWriters`、`zeroInputWriters` 都是空的）；
  - 屬於 PIT 自己的跟隨節奏，BT 不介入。
- **Climb 重新接近的大轉向、Drop #239 的轉向**：這局 Vault／Climb 8／8、修正 0；#239 通過 4／4；沒有任何 Vault／Climb／Drop 轉超過 300°（RC173j、RC173s 之後不再出現）。
- **Walk `fellBelowCorridor`（#199）**：這局 #199 通過 3／3，沒有再發生。
- **通道裡隊友身體相碰**：這局有身體接觸紀錄，但 0 次因此失敗、0 次 `queueStalled`、0 次傳送（RC173n～RC173s 的排隊與助跑區規則已處理）。

**只能在遊戲裡驗收的**（程式已經在，需要你跑一局確認，不需要再寫程式）
- 敵人追擊：F12「07b 一般 Bot 戰鬥中使用 link」打開，躲到箱型車後或箱子上，讓敵方 Bot 追過來。目標 10 次裡至少 8 次翻過來，外洩 0。
- SAIN 戰鬥中的移動、ORBIT 風格化行進：照常玩一局，有一般 Bot 的戰鬥和 ORBIT 行進就好，分析器的一般 Bot 段會列出接手與失敗。
- Smoothie 開／關的比較：同一張地圖、同一條路線各跑一局，比較分析器 Movement quality 的 `inputFlips`、`frameJumps`。

**記錄與分析**
- `v2.api.moverWrites`；`rc173l.movers` 新增 `moveGuard`，每個登記新增 `writesRefused`、`writeViolations`。
- `v2.agent.summary` 的 `scheduler`。
- `QA/Analyze-RaidLog.py` 新增「RC173u」一節。這局的基準：
  - 轉圈 3 段（開局疊在一起 2、碰撞讓位 1、其他 0）；
  - Core v2 每幀平均 0.141 ms，最慢一幀 79.8 ms。

**離線驗證**
- RC169 QA 新增第 68 節：
  - 移動模組守衛的判斷：60 fps 模擬中模組自己的 120 次寫入全部擋下、EFT 與其他模組的 240 次全部放行、第 24 幀（0.4 秒）停用；
  - 以名稱和形狀找掛勾，沒有寫死版本；
  - `IsPostureHeld`；
  - 排程規則：40 隻閒置一般 Bot、60 fps、10 秒的模擬，每幀最多 8 次，沒有 Bot 比自己的間隔多等 0.1 秒以上；
  - QuestingBots／LootingBots 原始碼的呼叫比對。
  - 共 1514 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5412 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC173 閒置掃描檢查改成 `AgentSchedulerPolicy`；
  - RC173k／RC173l 的 `ApiVersion` 2 → 3；
  - 版本字串 RC173t → RC173u。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173u-SPT416`，而且沒有 `[BT][MoveGuard] no Player.Move` 的警告。
2. 照常玩一局，順便驗收 RC173t：樓梯不轉圈、#200 → #89 交棒不被拉回。
3. 可以的話，F12 07 設成 AllNonPit 跑一局（一般 Bot 多一點），看分析器「RC173u」的 `scheduler`：`deferred` 可以大於 0，`maxMs` 和 `maxState` 告訴我們尖峰在哪裡。
4. 上面「只能在遊戲裡驗收的」三項，有空再各跑一局。
5. 把 `.jsonl`、`LogOutput.log`，和 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做**：路線圖上 RC173 系列沒有剩下需要寫程式的項目。下一個階段是 RC174（自救與泛化 v2），要等 RC173t／RC173u 的實機結果確認沒有退步後再開始。

## RC173t：Walk 路線不再往回折；交棒給 Jump／Vault 時不放手（分析 raid `20261120-223650-481-bigmap-g2`）

這局跑的是 RC173s（4.2 分鐘）。76 次通過全部成功，agent 傳送 0 次，看門狗傳送 0 次，`queueStalled` 0 次。RC173s 的 Jump／Drop 規則都有作用：
- Jump 回頭（修正）0 次（上一局 5 次），`pathChanged` 0 次（上一局 3 次）；
- 範圍外直接改走替代 link 2 次，原地起跳 4 次，DropDown 從原地開始 1 次；
- Vault／Climb 8／8，修正 0。
- Jump 3 次成功、1 次失敗：#88 的 Chris 衝過起跳點（`jumpTakeoffMissed`），失敗階梯直接改走 #31 並成功，沒有回頭。

剩下的兩個問題都不是 Jump／Drop 本身，而是 Walk 路線和交棒。

**1. 臨時 WalkThrough #1000004（舊 #215，往北下樓梯）：Ghost 原地轉了 411°，卡住**
- 經過：
  - 玩家沿 x = 163.2 往北衝下樓梯。這段示範的走廊點從原始起點之前兩個麵包屑開始記錄。
  - 組出來的路線是：起點 → 入口 → 原始起點（163.43／26.02）→ **往回 0.37 m** 到第 133 號麵包屑（163.24／25.70，沿通道方向在原始起點後面 0.23 m）→ 再往北。
  - 這是一個 156° 的折返。RC173j 的折返移除有檢查「直接走過去的路是不是通的」，但這裡那條 0.19 m 的捷徑經過樓梯邊緣被判成不通，所以折返留著。
  - 其他三個隊友只轉了 109° 左右，Ghost 被折返點拉回樓梯上，2.17 s 內轉了 411°，最後卡住。
- 修正（`LanePolicy.DropBacktracks`，規則 1）：
  - 一個短折返點（轉 100° 以上、有一段短於 1.5 m），如果沿整段通道的方向（路線第一點到最後一點）比前一點**往後退超過 0.1 m**，就是通道開始前記到的點。沒有通道會轉身往回走再走回來，所以直接拿掉，不用再做捷徑檢查。
  - 條件是跳過它的距離不超過 1 m、高低差不超過 0.5 m（在身體本身掃過的範圍內）。
  - 不會誤拿的情況：
    - 繞牆角的折返尖端在前面，不是往後；
    - 迴轉樓梯的平台在前一段的前面，兩段樓梯相差一層樓高。
  - 套用到所有 Walk 路線（已發布的和這局的臨時路線），在「身體後面的點」之後、RC173j 折返檢查之前執行。

**2. WalkThrough #200 交棒給 Jump #89：被拉回 1.23 m／1.58 m**
- 經過：
  - #200 在 #89 的助跑段交棒（RC173g）。
  - 交棒後 agent 先做 rejoin：把身體交還給 BotMover 0.32 s，這時身體還在往斜坡上衝、離開了 NavMesh。
  - BotMover 把 Leon 拉回 1.23 m、Ghost 拉回 1.58 m（回到它最後的 link 點），0.03 s 後 #89 才接手。
- 修正（`RollingStartPolicy.RouteChains`，規則 2）：
  - Bot 自己路線上的 Walk 交棒給已發布的助跑 link（Jump、Vault／Climb）時，在 rejoin 之前直接接著做那個 link，身體一直由 agent 握著，中間沒有任何一幀交給 BotMover。
  - 條件（三個都要成立，否則照舊 rejoin）：
    - 路線上 Walk 的下一個 link 就是交棒的那個 link；
    - 它的起點在 5 m 內；
    - 高低差在 2.5 m 內。
  - 和 trail 的鏈接一樣，會先問那個 link 的隊伍（有人在過就排隊），並保留路線上的位置。

**記錄與分析**
- `v2.agent.crossing` 的 `lane` 新增 `backtracksDropped`。
- 鏈接的 Walk 結果記錄 `chained = "routeHandoff"`。
- `v2.agent.summary` 的 `rc173t`：`laneBacktracksDropped`、`routeChained`、`routeChainsRefused`。
- `QA/Analyze-RaidLog.py` 新增「RC173t」一節。這局的基準：
  - 繞圈的 Walk 通過 1 次（#1000004 Ghost 411°）；
  - 交棒 4 次、鏈接 0 次、交棒後被拉回 2 次。

**離線驗證**
- RC169 QA 新增第 67 節：
  - 用 #1000004 的實際 8 個點重現：只拿掉第 133 號麵包屑，其他點都保留，拿掉後沒有折返；
  - 繞牆角、迴轉樓梯、長跳過、小後退、長段都不會被拿掉；
  - 模擬 300 多條直線通道（後退 0.15～0.9 m、左右 0.4 m、12 個方向）：每條只拿掉那個後退點，乾淨的路線一個點都不拿；
  - #200 → #89 會鏈接；trail、沒交棒、下一個 link 不同、太遠、NaN 都照舊 rejoin。
  - 共 1500 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5398 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC172a3 的路線通過檢查：仍然先記錄路線通過，再接著做交棒的 link；
  - 版本字串 RC173s → RC173t（RC169 測試、`Test-Ingress.ps1`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173t-SPT416`。
2. 場景 A：帶 3～4 個隊友在同一段往下的樓梯或斜坡上衝刺經過（例如這局的 #215 樓梯），一次跑遠一點、一次緊跟。
   - 不應該有隊友在入口原地轉圈。
   - 分析器「RC173t」一節的繞圈次數應該是 0，`backtracksDropped` 可能大於 0。
3. 場景 B：再走一次斜坡 #200／#197 接 Jump #89／Vault #126。
   - 交棒後不應該被拉回（`snapBack` 0）。
   - `routeChained` 應該大於 0。
4. 重複 RC173s 的 Jump／Drop 場景，確認 Jump 回頭和 `pathChanged` 仍是 0。
5. 把 `.jsonl`、`LogOutput.log`，和 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做（移到 RC173u）**：這局沒有資料可以驗證，或不是 BT 自己的行為。
- PIT 跟隨在玩家附近的轉向（繞圈）：這局在 raid 開始 90.8 s／92.2 s 和 221.5 s（Chris）。
- 跟隨時玩家在動、隊友停住（`stuckWhileLeaderMoves` 13 次，Follow 階段）；`animatorFrozen` 63 段（20% 在畫面外）。
- #88 的 Chris 衝過起跳點：失敗階梯已經處理，下次如果還有再看。
- Climb 重新接近、走回軌跡時的大轉向；Drop #239 的轉向。
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測。
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`。
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段。
- Smoothie 開／關的比較局（跑步抖動）。
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證。
- 通道裡隊友身體相碰；Walk `fellBelowCorridor`（#199）。

## RC173s：Jump 只往前、不回頭助跑；同一個通道一條隊；DropDown／Jump 從原地開始（分析 raid `20261120-211118-835-bigmap-g2`）

這局跑的是 RC173r。104 次通過全部成功，agent 傳送 0 次，看門狗傳送 0 次，`queueStalled` 0 次（RC173r 的規則 1、2 有效）。問題集中在三個地方：斜坡 WalkThrough #197 頂端的 Jump #89／Vault #126、斜坡 #1000038 接 DropDown #1000039、Jump #88 接 DropDown #55 → #79。這版是這些問題的最後一次調整，所以整理了 RC171～RC173r 每一版的經驗，用六條一般規則處理，套用到所有 Jump／Drop link 和所有 Bot，不是只修這幾個 link。

**1. 斜坡 #197 + Jump #89／Vault #126：隊友互卡、卡在入口、回頭助跑**
- 經過：
  - #89（衝刺 Jump，6.94 m）和 #126（Vault）的起點只差 0.02 m，落在同一個屋頂上（相差 3.66 m、方向相同），但各自一條隊伍。
  - Knight 三次在起跳點前 0.82～1.12 m 被接手，每次都轉身走回斜坡下面（最多 6 m、修正 3 次、10～13 秒），穿過在斜坡上等 #126 的 Ghost、Leon（分別等了 12.7 s、23.3 s），最後還是錯過起跳點（`jumpTakeoffMissed` 3 次）。
  - Knight 走的路線在 #89 和 #126 之間切換，被判成「路線變了」（`pathChanged` 3 次）放回隊伍。
- 修正（`JumpForwardPolicy`）：
  - 規則 1：Jump 執行時絕不往後走。不放助跑起點，錯過後不退回去重跑，沒衝刺到也不重跑；從站的地方往前跑，在原本的起跳窗口起跳。
  - 規則 2：衝刺 Jump 在「跑步」狀態也能起跳，速度要到示範速度的 70%（1.1～3.5 m/s；#89 是 3.5 m/s，這局成功的那次起跳是 3.94 m/s，落在 90% 的距離）。沒有可替代的 link 時，跑步任何速度都可以起跳，因為往前跳是唯一的路。
  - 規則 3：身體已經在範圍外時（過了起跳點、離跳線太遠、前面的空間不夠加速到起跳速度），有替代 link 就立刻改走（#89 → Vault #126）。沒有替代 link 就往前跑然後跳；已經過了起跳點就交給失敗階梯（先試替代 link），不回頭。
  - 規則 4：錯過起跳窗口就交給失敗階梯，不走回去。
  - 規則 5：已經在跳線上、在助跑接近點和起跳點之間時，接近階段在原地結束，不再走到後面的助跑點。助跑點不能用時，接近點改在起跳點前 1.1 m（不會在起跳點上或後面）。
- 修正（排隊）：
  - 同一個起點、落在同一層、方向相同（落點 5 m 內、方向差 14° 內）的 link 共用一條隊伍：#89／#126 現在是同一條。
  - 改走替代 link 後，路線經過原本的 Jump 不再算「路線變了」。
  - 讓出助跑空間時，只算正在跑這個 Jump 的隊友；同一條隊伍裡走替代 link 的隊友不算。
  - Jump 助跑區縮短為助跑接近點 + 1 m（衝刺 5.15 m，原本 7 m），因為不會再從更後面助跑。

**2. 斜坡 #1000038 + DropDown #1000039：每次都先往後退一步才跳**
- 原因：Chris、Leon、Knight 從斜坡以 2.5 m/s 走到 DropDown 起點等，滑過起點 0.43～0.65 m（還在上面）。輪到時先被帶回起點 0.25 m（轉身），再往前跳下去。Ghost 沒有等，直接跳。
- 修正（規則 6，`ForwardStartPolicy`）：身體已經在 Drop 的線上、過了起點（最多半個 Drop、1.5 m）、還在起點的高度時，從原地開始 Drop。

**3. Jump #88 → DropDown #55 → #79：回頭助跑**
- 原因：Chris 以 4.13 m/s 跑步（不是衝刺）到達 #88（衝刺 Jump，1.87 m）。舊規則只接受衝刺狀態，所以 Chris 跑過起跳窗口，再走回去兩次（轉了 407°）。
- 修正：規則 2（跑步 3.5 m/s 以上就可以起跳），以及規則 1、4（不走回去）。

**記錄與分析**
- `v2.agent.jumpStandIn`：範圍外直接改走替代 link（從哪個 link、到哪個、原因、位置）。
- `v2.agent.jump` 新增 `runTakeoff`、`standIn`；Jump 開始和失敗的記錄新增 `outOfRange`、`standIn`、`runTakeoff`。
- `v2.agent.summary` 的 `rc173s`：`jumpStandInsFirst`、`jumpRunTakeoffs`、`jumpInPlaceStarts`、`jumpShortApproaches`、`dropAheadStarts`、`standInRoutesKept`、`standInHoldsSkipped`。
- `QA/Analyze-RaidLog.py` 新增「RC173s」一節。這局的基準：Jump 回頭（修正）5 次（#89 Knight 3、#88 Chris 2）、Jump 失敗 3 次、`pathChanged` 3 次。

**離線驗證**
- RC169 QA 新增第 66 節，用 #89、#126、#88、#1000039 的實際座標和速度重現：Knight 三次接手都判成範圍外並改走 #126、Chris 第一次就起跳、DropDown 從原地開始、#89／#126 同一條隊。另外模擬每個判成範圍內的起點只往前跑也能在窗口結束前加速到起跳速度。共 1490 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5388 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - RC171／RC171b／RC171c／RC173f 的助跑放置、修正、重跑檢查改成「只往前」；
  - RC172c5 的同一條隊檢查：落點往同方向 1.6 m 現在算同一條，改成往旁邊 1.6 m；
  - RC173n 的助跑區 7 m → 5.15 m；
  - 版本字串 RC173r → RC173s（RC169 測試、`Test-Ingress.ps1`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173s-SPT416`。
2. 場景 A：帶 3～4 個隊友走斜坡 #197 到 Jump #89／Vault #126，玩家先跑遠一點（12～20 m）一次、緊跟一次。
   - 不應該有隊友轉身走回斜坡下面。
   - 離起跳點太近的隊友直接改走 Vault #126（`jumpStandIn`），其他的往前跑然後跳。
   - 大家排同一條隊，不互相擋住。
3. 場景 B：走斜坡 #1000038 接 DropDown #1000039，讓隊友排隊。排隊的隊友應該從等的地方直接跳下去，不先退一步。
4. 場景 C：走 Jump #88 → DropDown #55 → #79。隊友第一次經過就起跳（跑步也可以），不回頭。
5. 分析器「RC173s」一節：Jump 回頭 0、`pathChanged` 0，Jump 失敗最好也是 0。
6. 把 `.jsonl`、`LogOutput.log`，和 `Data/CoreV2` 的 `bigmap.skillevidence／nativeproven／v2outcomes／candidates／learningaudit／linkids.json` 一起給我。

**還沒做（移到 RC173t）**：這局沒有資料可以驗證，或不是 BT 自己的行為。
- 前幾版移過來的：
  - PIT 跟隨在玩家附近的轉向（繞圈，這局 4 次）；通過後被拉回（#200）；
  - Climb 重新接近、走回軌跡時的大轉向（#1000007、#1000027）；Drop #239 的轉向；
  - 登記的移動模組在 Suspend 之後仍然寫入移動的偵測；
  - `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
  - SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
  - Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
  - QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
  - 通道裡隊友身體相碰；不是 Core v2 agent 的隊友站在助跑區時由碰撞讓位系統讓開；
  - Walk `fellBelowCorridor`（#199）。
- 這局新看到的：
  - #1000004 Walk 的大轉向（411°／386°）；
  - #115、#1000053 接近階段卡住（`approachStalled` 各 1 次）；
  - #89 斜坡頂起跳前被判成「在空中」擋住起跳；
  - Leon 在 #1000038 轉了 172°。

## RC173r：已經過了起點的隊友不再讓給後面的人、出口有隊友在等時在入口等、衝刺守衛（分析 raid `20261120-195407-119-bigmap-g2`）

這局跑的是 RC173q。102 次通過全部成功，agent 傳送 0 次，看門狗沒有傳送任何隊友（RC173q 規則 2 有效：276 次交給 agent 處理）。剩下 2 次排隊卡住（`queueStalled`），都在斜坡 WalkThrough #1000030 接 DropDown #1000031；另外 Vault #126 有 2 次翻越前要修正（Knight、Leon 衝刺出通道）。這版用三條一般規則修正，套用到所有 link 和所有 Bot。

**1. 排隊的隊友在 DropDown 入口擋住後面要執行的隊友（#1000030 → #1000031，2 次 `queueStalled`）**
- 經過：
  - 斜坡通道 #1000030 的出口離 DropDown 起點只有 0.49 m。
  - 326.0 s：Leon 走完斜坡，站在 DropDown 起點上等（Ghost 還在跳）。
  - 326.6 s：Chris 被放進斜坡（Walk 允許跟在後面一起走），走到出口時撞上 Leon，把 Leon 推進 DropDown 的入口 0.72 m，自己站在起點上。
  - 328.4 s：Leon 是隊伍第一個，把站在它「後面」的 Chris 當成擋住起點的人，依 RC173q 規則 1 把順序讓給 Chris。
  - 換 Chris 第一個後，Chris 被站在入口裡的 Leon 擋住；順序不會讓回去，兩個都站了 6 秒（334.4 s 兩次 `queueStalled`），之後才一個接一個跳下去。
- 修正 1（`EntryWayPolicy` 規則 1）：起點上的身體只有在「擋在路上」時才算擋住：沿著 link 方向（起點 → 落點）在自己後面的身體不算。已經過了起點的隊友不會再為後面的人等，也不會把順序讓給後面的人。
- 修正 2（`EntryWayPolicy` 規則 2）：link 的出口（1.2 m 內）有隊友在另一條隊伍裡等時，這條 link 在入口等，不走（或跳）到那個隊友身上。
  - 4 個入口檢查（接手、足跡連續步驟、排隊、走到起點）都會問。
  - 反向的 link（等的那個隊友的出口就是這條 link 的起點）不算，避免互等。
  - 用的是 RC173n 規則 3 同一套等法，後面排隊的人也看得到隊伍有在動。
- 記錄：`v2.agent.behindIgnored`、`v2.agent.exitHold`；`v2.agent.summary` 的 `rc173r.behindBodiesIgnored`、`exitHolds`。

**2. 通道接 Vault 時煞不住（WalkThrough #197 → Vault #126，2 次翻越前修正）**
- 原因：Knight、Leon（玩家在 12～20 m 外）在通道裡以 5.2／4.9 m/s 衝刺，衝到翻越點前 1 m，衝過入口窗口再回頭（365°／367°）。RC173p 的煞車每一幀都有關掉衝刺，但這局「關衝刺時發現又在衝刺」共 2422 次：有別的模組每幀又把衝刺打開。Ghost、Chris（玩家在 8 m 內）以 2.7 m/s 到達，直接翻過去。
- 修正（衝刺守衛 `SprintGuard`，規則 3）：BT 這一幀或上一幀關掉某個隊友的衝刺時，其他人要打開它的衝刺會被擋下。BT 自己要衝刺（衝刺 Jump 的助跑）照常通過。
  - 掛勾點用名稱和參數形狀找（`BotMover` 所有叫 `Sprint`、`Player` 所有叫 `EnableSprint`、第一個參數是 bool 的方法），不寫死簽名或版本。
  - 不看是誰寫的：PIT、SAIN、ORBIT、EFT 自己的都一樣擋。SAIN／ORBIT／PIT 更新後不需要改。
  - 沒有被 BT 控制的隊友時，只做一次數量檢查。
- 記錄：`rc173r.sprintGuard`（安裝、patch 數、擋下次數、依來源模組）。

**這局其他確認過的狀況（這版沒有改）**
- 5 次繞圈都不在通過中，都是 PIT 跟隨在玩家附近停下、再跟上時的轉向（`StopNearLeader` → `FollowLeader`），有 2 次在讓位之後：觀察中。
- 看門狗第 1 階段 3 次（都因為又開始前進而結束，沒有傳送）。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173r」一節：沒有為後面的人等的次數、出口有人時在入口等的次數、`queueStalled`、衝刺守衛擋下的次數與來源、Vault／Climb 翻越前修正。
- 這局的基準：`queueStalled` 2 次、#126 翻越前修正 2 次。

**離線驗證**
- RC169 QA 新增第 65 節（用 #1000031 的實際座標重現：Chris 不在 Leon 的路上、Leon 立刻通過；斜坡出口 0.49 m 有人時在入口等；衝刺守衛的判斷），共 1469 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5364 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：RC173n 4 個入口檢查改成 `HoldAtEntry`、RC173q 找擋住的身體改成 `BodyOnWay`、版本字串 RC173q → RC173r（RC169 測試、`Test-Ingress.ps1`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173r-SPT416`，而且沒有 `[BT][SprintGuard]` 警告。
2. 帶 3～4 個隊友走斜坡 #1000030 接 DropDown #1000031：前一個在 DropDown 起點等時，後面的應該在斜坡入口等，不會走上去推人；大家一個接一個跳下去。
3. 帶隊友（玩家先跑遠一點）走 #197 接 Vault #126：隊友應該不衝刺地到翻越點，直接翻過去。
4. 分析器「RC173r」一節：`queueStalled` 應該是 0；衝刺守衛「擋下次數」大於 0 時，來源會列出是哪個模組；#126 翻越前修正應該是 0。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173s）**：這局沒有資料可以驗證，或不是 BT 自己的行為。
- PIT 跟隨在玩家附近的轉向（繞圈）；通過後被拉回（#200）；
- Climb 重新接近、走回軌跡時的大轉向（#1000007、#1000027）；Drop #239 的轉向；
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（這局沒有登記的模組）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
- 通道裡隊友身體相碰（規則 2 先處理出口的部分）；不是 Core v2 agent 的隊友站在助跑區時，由碰撞讓位系統讓開；
- Walk `fellBelowCorridor`（#199）。

## RC173q：擋住隊伍第一個的隊友先走、隊伍有在動時看門狗不傳送（分析 raid `20261120-170237-842-bigmap-g2`）

這局跑的是 RC173p。100 次通過全部成功，agent 傳送 0 次。RC173p 有效：衝刺 Jump 6 次都是衝刺狀態起跳、不用修正；Vault／Climb 12 次都不用修正就翻越。剩下 3 次排隊卡住（`queueStalled`）和 1 次看門狗傳送。這版用兩條一般規則修正，套用到所有 link 和所有 Bot。

**1. 隊伍第一個被排在後面的隊友擋住，兩個互等（Vault #1000006、DropDown #1000033，3 次 `queueStalled`）**
- 原因：
  - #1000006：Leon 從前一段 Walk 直接接上 Vault（足跡連續步驟），它的起點是那段 Walk 的終點，比翻越點早 1.6 m。
  - 排第二的 Knight 走到自己的等待點（自己起點前 1.2 m），剛好離 Leon 的起點只有 0.47 m。
  - Leon 被 Knight 的身體擋住不能出發（`WaitBodyBlocked`），Knight 又在等 Leon，6 秒都沒人動，最後判定卡住。Leon 一退出，Knight 就立刻通過。
  - #1000033 一樣：Chris 排第二，站在起點上（所有等待點都不能用），Leon 被擋住，前後卡了兩次。
- 修正：隊伍第一個的起點被身體擋住 0.75 秒以上，而且擋住的是同一條隊伍裡在等的隊友時，就把順序讓給它，讓站在起點的隊友先走（`QueueTurnPolicy` 規則 1、`PortalAdmission.GiveTurn`）。
  - 讓出的順序優先於「近的先走」和「先到先走」。
  - 同一對隊友只讓一次，不會互相讓來讓去。
  - 玩家、路過的身體、正在通過的隊友不算。
- 記錄：`v2.agent.queueTurn`；`v2.agent.summary` 的 `rc173q.turnsGiven`、`admissionTurnsGiven`。

**2. 隊伍一直有在動，看門狗還是把排最後的隊友傳送走（WalkThrough #197，1 次傳送）**
- 原因：
  - Chris 排第 4，前面 3 個隊友一個一個通過，接著跳 Jump #89（RC173n 規則 3）。agent 有算到隊伍在動，所以沒有判定卡住。
  - 但看門狗的「軟等待」上限是 20 秒，不管隊伍有沒有在動。Chris 排到第一個後 5.5 秒就被傳送了（`livenessTeleport`）。
- 修正：Core v2 的隊友在排隊、而且隊伍 4 秒內有在動時，看門狗交給 agent 處理，不傳送（`QueueTurnPolicy` 規則 2、`PitFollowerPolicy.LivenessExemption`）。
  - agent 自己的排隊上限仍然有效：6 秒沒進展、排隊硬上限，所以不會無限等。
  - 隊伍超過 4 秒沒動時，就回到原本的 20 秒軟等待。
- 記錄：看門狗原因 `coreV2Agent:lineMoving`；`rc173q.watchdogLineHoldTicks`。

**這局其他確認過的狀況（這版沒有改）**
- 6 次繞圈（`circling`）都不在通過中，大多發生在 PIT F4 把玩家傳送到隊友旁邊之後，隊友繞著玩家做碰撞讓位：觀察中。
- 1 次通過後被拉回（#200 Knight 1.22 m）：觀察中。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173q」一節：讓出的順序、`queueStalled` 次數、看門狗放掉的 agent。
- 這局的基準：`queueStalled` 3 次、看門狗傳送排隊中的 agent 1 次。

**離線驗證**
- RC169 QA 新增第 64 節（用 #1000006 重現互等、用 #197 的數字驗證看門狗），共 1460 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5352 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC173p → RC173q（RC169 測試、`Test-Ingress.ps1`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173q-SPT416`。
2. 帶 3～4 個隊友連續走「通道接 Vault」或「通道接 DropDown」（例如 #1000005 → #1000006、#1000033）：隊伍應該一個接一個通過，不會有人站在別人起點上、大家一起等。
3. 帶隊友排長隊走 #197 → Jump #89：排最後的隊友應該等到輪到自己再通過，不會被傳送。
4. 分析器「RC173q」一節：`queueStalled` 和「被看門狗放掉的 agent」應該是 0；有互擋的情況時，「讓出的順序」大於 0。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173r）**：
- 繞著玩家做碰撞讓位的轉向（PIT F4 之後）；通過後被拉回（#200）；
- Climb 重新接近、走回軌跡時的大轉向（#1000007、#1000027）；Drop #239 的轉向；
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（`Player.Move` 守衛）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
- 通道裡隊友身體相碰；不是 Core v2 agent 的隊友站在助跑區時，由碰撞讓位系統讓開；
- Walk `fellBelowCorridor`（#199）。

## RC173p：通道交給 Jump 時用衝刺跑完、交給 Vault／Climb 時先減速（分析 raid `20261120-153333-370-bigmap-g2`）

這局跑的是 RC173o。排隊卡住（`queueStalled`）0 次，整局只有 1 次傳送，RC173o 有效。這局看到的兩個問題來自同一個原因：通道（WalkThrough／PhysicalCorridor）在 Vault 或 Jump 前提早結束、直接接上動作時（RC173g 交接），通道裡的走法沒有配合下一個動作。這版用兩條一般規則修正，套用到所有通道、所有需要助跑的 link 和所有 Bot。

**1. WT+Vault：隊友衝過頭，再回頭重來（WalkThrough #197 → Vault #126）**
- 原因：
  - Leon 和 Knight 跑出通道時還在衝刺（5.3／3.3 m/s），而且離翻越點只剩 1 m。
  - Vault 的入口窗口只有 0.34 m 深，身體要在裡面停 0.06 秒才算數。它們直接衝過窗口，走回去再跑一次（Leon 轉了 401°、Knight 398°，各花 5.3～5.5 秒）。
  - Ghost 出通道時沒有衝刺（2.7 m/s），一次就翻過去（3.1 秒、5°）。
- 修正：通道接 Vault／Climb 時，在翻越點前 3.5 m 開始收掉衝刺，速度最多降到精確步伐（0.65），讓身體慢慢進入窗口（`HandoffGaitPolicy`，規則 2）。
- 記錄：`v2.agent.summary` 的 `rc173p.runInBrakes`。

**2. WT+Jump：不起跳，回頭找助跑起點（PhysicalCorridor #1000046 → Jump #88）**
- 原因：
  - #88 是示範時用衝刺起跳的 Jump，起跳時身體必須在衝刺狀態，否則被擋下（`gait`）。
  - Leon 和 Knight 衝刺跑完通道，馬上就跳（1.4～1.5 秒）。
  - Chris 和 Ghost 被擋在通道入口等（RC173n 規則 3），之後用一般跑步走通道，到起跳點時還不是衝刺狀態。Chris 跑過頭、走回 4 m 再跑一次（6.5 秒、355°）；Ghost 失敗 3 次，最後改走旁邊的 Climb #31（共轉了 901°）。
- 修正：通道接的是衝刺 Jump 時，整條通道就是 Jump 的助跑，用衝刺跑完（通道要精確走的地方和蹲姿通道除外），到起跳點時已經在衝刺（`HandoffGaitPolicy`，規則 1）。
  - 跟隨足跡的那一步，也從示範時的 link 讀出這是衝刺還是一般跑步的 Jump（`TrailHost.PeekRunUp`）。
- 記錄：`rc173p.passageSprints`。

**這局其他確認過的狀況（這版沒有改）**
- RC173o：`queueStalled` 0、傳送 1。
- Climb #1000007、#1000027 重新接近和走回軌跡時轉了 111～191°；Drop #239 Ghost 轉了 202°；Leon 在 #239 `approachStalled` 被傳送 1 次：移到 RC173q。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173p」一節：衝刺跑完的通道、減速進入的通道、衝刺 Jump 起跳時的狀態、修正過才起跳的 Jump、修正過才翻越的 Vault、因步伐被擋下的幀數。
- 這局的基準：#126 有 2 次修正才翻越，失敗的 Jump 有 31 幀因 `gait` 被擋下。

**離線驗證**
- RC169 QA 新增第 63 節（用 #126、#88 的實際數字），共 1453 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5345 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173o → RC173p（RC169 測試、`Test-Ingress.ps1`）；
  - `PeekRunUp` 多回傳示範時的 link（`out int linkId`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173p-SPT416`。
2. 帶 3～4 個隊友走通道接 Vault（例如 #197 → #126）：每個隊友出通道後應該直接翻過去，不再衝過頭再回頭。
3. 帶隊友走通道接衝刺 Jump（例如 #1000046 → #88），包括被擋在入口等過的隊友：應該衝刺跑完通道直接起跳，不再回頭找助跑起點。
4. 分析器「RC173p」一節：`passageSprints`、`runInBrakes` 大於 0；衝刺 Jump 起跳時不是衝刺狀態應該是 0；修正過才翻越的 Vault 應該減少。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173q）**：
- Climb 重新接近、走回軌跡時的大轉向（#1000007、#1000027）；Drop #239 的轉向和 `approachStalled` 傳送；
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（`Player.Move` 守衛）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
- 通道裡隊友身體相碰；不是 Core v2 agent 的隊友站在助跑區時，由碰撞讓位系統讓開；
- Walk `fellBelowCorridor`（#199）。

## RC173o：退回隊伍的隊友交出通過權、前面在等時後面不算卡住、跳下去的隊友不再被傳送回上面（分析 raid `20261120-143844-963-bigmap-g2`）

這局跑的是 RC173n。Jump 5／5 全部成功，沒有傳送，RC173n 的助跑空間規則有效。但整局還有 7 次傳送：5 次是排隊卡住（`queueStalled`），集中在 Climb #1000041、#1000046 和 PhysicalCorridor #1000065；1 次是 DropDown #1000031 跳下去後被傳送回上面；1 次是 WalkThrough #199 `fellBelowCorridor`。這版用三條一般規則修前兩類（6 次），套用到所有 link 和所有 Bot。

**1. 退回隊伍的隊友還握著通過權，整條隊伍卡死（Climb #1000041、#1000046，4 次傳送）**
- 原因：
  - #1000041：Chris 拿到通過權，又讓給比較近的 Ghost（RC172c6）。Ghost 走到起點時發現 Chris 排在它前面（1.19 m 對 1.47 m，Chris 先到），於是退回隊伍，但仍然握著通過權。
  - Chris 是隊伍第一個，一直在等這個「正在通過」的 Ghost。實際上沒有人在通過，但 Chris 的等待被當成隊伍有在動，所以它不會失敗。
  - 其他人（Ghost、Leon、Knight）卡住、退回起點、重試，最後被傳送。23 秒內沒有任何人通過。#1000046 是同樣的情況。
- 修正：隊友一回到隊伍，就交出它在這條隊伍的通過權（`PortalAdmission.ReturnGrant`、`QueueGrantPolicy.ReturnsGrant`）。只有「正在通過」的權利會交出；已經在出口側的身體保留位置。
- 記錄：`v2.agent.queue` 的 `grantReturned`；`v2.agent.summary` 的 `rc173o.grantsReturned`、`admissionGrantsReturned`。

**2. 前面的人在等時，後面的人被當成卡住（PhysicalCorridor #1000065，1 次傳送）**
- 原因：Leon 排第一，在通道入口等 Jump #88（RC173n 規則 3），對它來說隊伍有在動。但排在後面的 Knight 只有自己名次往前時才算有進展，6 秒後就判定 `queueStalled`，最後被傳送。
- 修正：排在後面的隊友，在隊伍裡有別人正在通過，或隊伍第一個正在等前面的助跑時（1 秒內），也算隊伍有在動（`QueueGrantPolicy.LineMoving`、`PortalAdmission.MarkHeld`）。這段時間也和 RC173m 一樣不算進排隊硬上限（最多扣 20 s）。
- 記錄：`rc173o.lineMoving`。

**3. 已經跳下去的隊友被傳送回上面（DropDown #1000031，1 次傳送）**
- 原因：
  - Leon 從 4.1 m 跳下 3.2 m，落在 Ghost 和 Knight 剛落地完成的下層地板（`lowerFloor`）。
  - 失敗那一幀它還在滑動，被判定成「空中」，所以被當成在中間，往 3 m 上面的起點走。
  - 走不上去就被傳送，落點的 NavMesh 抓到上層地板，結果被送回上面。
- 修正：
  - 已經掉到邊緣以下的 Drop 身體，就算那一幀判定在空中，也算出口側（`FailureLadder.SideOf`）。落在下層而且有路可以繼續走，就在原地完成（`TreatAsPartial`）。
  - 判斷身體有沒有下去，除了執行器的紀錄，也看身體現在的高度（`DropPolicy.WentDown`）。
  - 最後一步的傳送，不會把已經跳下去的身體送到比它高 1 m 以上的地方，改用身體所在位置的 NavMesh（`DropPolicy.TeleportBackUp`）。
- 記錄：`rc173o.dropAirborneExitSides`、`dropTeleportsKeptBelow`。

**這局其他確認過的狀況（這版沒有改）**
- Jump 5／5、傳送 0；通道在入口等 7 次；改用 Climb #31 一次（RC173n 有效）。
- WalkThrough #199 `fellBelowCorridor`（Knight，1 次傳送）：觀察中。
- Vault #115 `vaultNoState` 一次：已經自己繞路解決。
- Follow KPI：卡住超過 8 秒的 KPI 為 0 項。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173o」一節：交出的通過權、排隊卡住次數、傳送和原因、Drop 失敗的身體位置。

**離線驗證**
- RC169 QA 新增第 62 節（用 #1000041、#1000065、#1000031 的實際數字重現卡死），共 1445 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5334 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173n → RC173o（RC169 測試、`Test-Ingress.ps1`）；
  - 跟隨足跡那一步在等助跑時，也會把隊伍標記成「在等」。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173o-SPT416`。
2. 帶 3～4 個隊友連續爬箱子或車頂（例如 #1000041、#1000046）：隊伍應該一個接一個爬上去，不再全部站著等，也不再被傳送。
3. 帶隊友跳下高處落到下一層（例如 #1000031）：就算落地時滑了一下，也應該留在下層繼續跟，不會被送回上面。
4. 分析器「RC173o」一節的 `queueStalled` 和傳送應該明顯減少。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173p）**：
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（`Player.Move` 守衛）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
- 通道裡隊友身體相碰；不是 Core v2 agent 的隊友站在助跑區時，由碰撞讓位系統讓開；
- Walk `fellBelowCorridor`（#199）。

## RC173n：排隊的隊友讓出 Jump 的助跑空間、通道出口是助跑區時在入口等、跳不過去改用 Vault／Climb（分析 raid `20261120-133137-862-bigmap-g2`）

這局跑的是 RC173m。單純的 WalkThrough 沒問題，但 Jump 只有 16 次裡 11 次通過，整局 5 次傳送，幾乎都在 Jump #89／#88。兩個 Jump 的助跑區剛好是前一段通道的出口（#89 前面是 WalkThrough #197，#88 前面是 PhysicalCorridor #1000075），隊友一個接一個走出通道後就站在助跑區裡等。追下去是三個共通原因，這版用四條一般規則修，套用到所有 Jump 和所有 Bot，不是只修 #89、#88。

**這局看到的狀況**
- 等候點全部被拒絕（`inLinkLane`／`offNavMesh`／`leadIn`），隊友只好原地等，站在 staging 點和助跑區上。
- Knight 在 #89 來回走了 14.8 s（轉了 971°，`jumpTakeoffMissed`），最後被傳送。
- Ghost 是隊伍第一個，但 Knight 的身體站在 staging 點上，它無法起步（`queueStalled`）。
- #88：Knight 在身體之間無法衝刺（`jumpCannotSprint`）被傳送；Leon 排隊超時被傳送。
- 跳不過去時，失敗階梯從來沒有試過旁邊不需要助跑的 Vault／Climb。

**規則 1：Jump 的助跑區**
- 從起跳點往後 7 m（衝刺助跑最長 6 m＋1 m 餘量；不能衝刺時 3.2＋1 m）到落地點，lane 左右各 0.8 m（`RunUpPolicy.JumpZoneBack`／`InZone`）。

**規則 2：排隊的隊友不站在助跑區裡**
- 不是下一個（隊伍第 2 個以後），或有別人正在助跑時，不在助跑區裡等（`RunUpPolicy.MayWaitHere`）。等候點從助跑區外開始找。
- 找不到等候點時不再原地等，而是往後退或往旁邊讓開（`WaitSpotPlanner.TryRetreat`）：
  - 往後：助跑區外 1 m 起，每 1 m 一格，最多 5 格，正後方和左右 0.9 m；
  - 往旁邊：身體所在位置左右 1.3 m、2.0 m；
  - 每個候選點都要在平地 NavMesh 上、不在助跑區、不靠近落差、走得到，選路最短的。
- 隊伍第一個在沒有人助跑時可以留在原地（它就從那裡助跑）。

**規則 3：通道出口是別人的助跑區時，在通道入口等**
- 一條 link 的出口落在 10 m 內某個 Jump 的助跑區裡，而那個 Jump 的隊伍還有別的 Bot，就先不進這條 link，在它自己的入口等（那裡有空間）（`RunUpPolicy.HoldForRunUpAhead`）。
- 這種 Walk 通道一次只過一個，不再緊跟著過（`RunUpPolicy.FollowSpacing`）。
- 記錄：`v2.agent.runUpHold`（每條 link 一次）。

**規則 4：跳不過去改用不需要助跑的 link**
- Jump 因為助跑失敗（`jumpCannotSprint`、`jumpTakeoffMissed`、`jumpEntryNotAcquired`、`queueStalled`、`queueTimeout`、`approachStalled`）時，失敗階梯第一步先換附近不需要助跑的 link（Vault／Climb／Walk／Drop）。條件：
  - 入口在起跳點 3 m 內；
  - 落點在 Jump 的落點 3 m（高差 1.2 m）內，或從它的落點平地走 8 m 內可以到。
- 排在後面等超過 2 s、而那條 link 的隊伍是空的，排隊中就直接換過去（每次通過最多一次）。
- 換過去時，跟隨足跡的這一步也一起換成新的 link（`TrailHost.SwapActive`），過完不會再回頭補跳。
- 只用這個 Bot 自己能用的動作類別（`UsableClassMaskOf`）。
- 記錄：`v2.agent.alternate`（`reason` 是 `ladder` 或 `lineSplit`）。

**這局其他確認過的狀況（這版沒有改）**
- Drop 24／24；重試排到隊伍 7 次（RC173m 有效）。
- Walk #198、#1000026 `fellBelowCorridor`（1 次傳送、1 次部分完成）：觀察中。
- Vault #1000035 `queueStalled` 重排 2 次：觀察中。
- 隊友之間身體相碰 17 次。這版的規則 2、3 主要減少 Jump 附近的碰撞。

**記錄與分析**
- `v2.agent.summary` 新增 `rc173n`：`runUpHolds`、`runUpWaitsOut`、`runUpRetreats`、`retreatsRefused`、`runUpStandIns`、`lineSplits`、`trailStandIns`。
- `QA/Analyze-RaidLog.py` 新增「RC173n」一節：Jump 通過／傳送／繞圈次數、在入口等的通道、退開的等候、換用的 link。

**離線驗證**
- RC169 QA 新增第 61 節（用 #89、#126、#31 的實際數字），共 1435 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5324 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173m → RC173n（RC169 測試、`Test-Ingress.ps1`）；
  - `EndsInLine` 現在也包含 AlternateTemplate；
  - Walk 的跟隨間距在出口是助跑區時關閉；
  - 走向等候點時避開的區域改由 `WaitAvoid()` 提供。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173n-SPT416`。
2. 帶 3～4 個隊友過 #197 → #89（或 #1000075 → #88）：
   - 前面有人在跳時，後面的隊友應該停在 #197 的入口，不再擠在助跑區；
   - 已經在助跑區的隊友應該往後退或讓到旁邊。
3. Jump 跳不過去時，應該看到隊友改用旁邊的 Vault／Climb。
4. 分析器「RC173n」一節會列出 `runUpHold`、`retreat`、`alternate`。Jump 傳送應該減少。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173o）**：
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（`Player.Move` 守衛）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
- 通道裡隊友身體相碰；不是 Core v2 agent 的隊友站在助跑區時，由碰撞讓位系統讓開；
- Walk `fellBelowCorridor`。

## RC173m：已經走進通道的隊友不再被帶回起點、重試排到隊伍就算結束、等別人通過的時間不算排隊超時（分析 raid `20261120-121921-698-bigmap-g2`）

這局跑的是 RC173l。129 次結果裡 127 次通過，2 次被傳送（Knight 在 WalkThrough #222、Ghost 在 Jump #89）。Drop 24／24 全部成功，RC173l 修的 Drop 和撤離都確認有效。兩次傳送追下去是三個共通原因，這版三個都用一般規則修，套用到所有 link 和所有 Bot，不是只修 #222、#89。

**1. 已經走進 Walk 通道的隊友被帶回起點（WalkThrough #222，約 1485 s、1530 s）**
- 原因：隊友從上一段 chain 或自己的移動，已經走進這條 5.11 m 的通道 1.4～2.6 m（Leon 在 1.41 m、離 lane 0.09 m）。但 Approach 仍然把它帶回身後的 staging 點：轉身、`approachStalled`、Restage 又走出去，Knight 最後被傳送。
- 修正：Walk 的 Approach 先判斷身體是不是已經在通道裡（`WalkPolicy.InsideWalk`），符合以下全部條件才算：
  - 沿通道超過 staging 0.3 m，而且離終點還有 0.5 m 以上；
  - 離 lane（staging、學到的 lane 點、settle）平面距離 0.6 m 以內；
  - 和 lane 的高度差 0.8 m 以內；
  - 身體到最近的 lane 點之間胸口高度沒有牆（隔著圍欄站在通道旁邊的不算）。

  在通道裡就直接從身體所在的位置開始走，Walk 執行器本來就會把 lane 切在身體處。這是 RC173j Drop「已經在落點裡」規則的 Walk 版。Restage 指定的回退點不套用這條規則。
- 記錄：`v2.agent.crossing` 的 `startedInside`；`v2.agent.summary` 的 `rc173m.walksStartedInside`。

**2. 重試已經排進隊伍，還是被當成超時，最後被傳送（Knight #222、Ghost #89）**
- 原因：失敗階梯的 RetrySame 有 3 s 的時限。Knight 重試時把通過權讓給比較近的隊友（RC172c6），排在第三；Ghost 站在 staging 點旁 0.08 m 等前面的隊友通過。兩個都是正常排隊，時限卻照算，到期後一路升到傳送。
- 修正：Restage／RetrySame／RetryTransient 執行後如果 Bot 已經在這個 link 的隊伍裡（`FailureLadder.EndsInLine`），這一步就算有結果（`v2.arbiter.result` outcome `requeued`）。之後由隊伍自己的時限管，每次通過最多 2 次，避免無限重排。
- 記錄：`rc173m.recoveryRequeues`。

**3. 排隊的硬上限在別人還在通過時就到期（Jump #89，Ghost）**
- 原因：Knight 的 Jump 為了助跑往回走 5 m，整段通過花了 13 s。Ghost 排在後面，10 s 的排隊硬上限先到期（`queueTimeout`），進入失敗階梯。
- 修正：排隊期間別的 Bot 正在通過這個 link 的時間（`WaitForExitClear`）不算進硬上限，最多扣 20 s（`AgentStateMachine.QueueHardElapsed`）。軟上限（6 s 沒進展）照舊，因為有人在通過本來就算隊伍在動。通過本身有自己的時限和失敗階梯，所以不會無限等。
- 記錄：`rc173m.queueCrossingWaitSeconds`。

**這局其他確認過的狀況（這版沒有改）**
- Knight #89 Jump 轉了 456°：助跑往回走是設計如此。
- Chris #222 轉了 372°：可能是通道裡和 Knight 身體相碰，觀察中。
- Leon #135 Vault 447°、7 段繞圈時窗、#1000033 的 `queueStalled`：觀察中。
- Follow KPI：幾段 1.5～8 s 的短暫靜止，卡住超過 8 秒的 KPI 為 0 項。
- RC173l 確認：Drop 24／24、Drop 傳送 0；落地站住 4 次；撤離時 4 個隊友都停下（leaderOffMap）；link leak 0；F4 傳送 20 次沒有被拉回。
- SAIN 4.5.1、ORBIT 3.2.1：BT 需要的成員都找到了，不用改。TraversalApi：started／ended 126／126，沒有移動模組登記。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173m」一節：已經在通道裡就開始的通過、重試排到隊伍、排隊時等別人通過的秒數、`queueTimeout`／`queueStalled` 次數、agent 傳送。

**離線驗證**
- RC169 QA 新增第 60 節（用 #222、#89 的實際數字），共 1424 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5313 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC173l → RC173m（RC169 測試、`Test-Ingress.ps1`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173m-SPT416`。
2. 帶隊友走一段有連續 Walk 通道的路（例如 #222 附近）：已經走進通道的隊友應該直接往前走，不再回頭找起點。分析器「RC173m」一節會列出 `startedInside` 的通過。
3. 多個隊友一起過 Jump（例如 #89）：排在後面的隊友應該等前面的通過完，不再被傳送。`queueTimeout` 和 agent 傳送應為 0。
4. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173n）**：
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（`Player.Move` 守衛）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；
- Jump 助跑時快速進入的往回走；通道裡隊友身體相碰。

## RC173l：Dropdown 落地後不再衝下一層、落在更低處就地完成、玩家撤離後隊友停下、移動模組登記 API（TraversalApi v2）（分析 raid `20261120-104816-235-bigmap-g2`）

這局跑的是 RC173k。52 次通過，51 次成功，1 次失敗（DropDown #1000017 被傳送）。問題不大，所以這版修了兩個真問題和分析器的一個誤報，然後接著做路線圖上的移動模組登記。

**1. DropDown #1000017：跳下後衝過頭、從下一層邊緣掉下去，最後被傳送回上面（約 268～272 s）**
- 原因：隊友是跑著（Sprint）跳下的。落地後身體在 1.51 m 的落點軸上一路衝到 6.06 m，從下一層的邊緣掉下去，比落點低了 2.93 m。BT 判定「落點走不到」，就照順序把它往回帶到上面的起點，最後傳送上去。
- 修正（套用到所有 DropDown，不是只修這個 link）：
  - Drop 期間一律放開 Sprint（`MotionDriver.ReleaseSprint`），跑著接近的隊友也一樣。
  - 落地後如果身體已經超過落點 0.5 m，就站住不再給輸入，讓落地穩下來（以前會繼續沿軸往前走）。
  - 如果真的落到更低的地方：身體站在一般 NavMesh 上、比落點低 5 m 以內、而且從那裡往前的路走得通（隊友：到玩家最新那個在 NavMesh 上的足跡點；其他 Bot：到它的目的地），就把這次 Drop 當成在路上完成（`TreatAsPartial`），不再往回帶、不再傳送。
- 記錄：每次 Drop 結果的 `drop.sprintReleases`、`drop.landedStopFrames`；`v2.agent.summary` 的 `rc173l`（`dropSprintReleases`、`dropLandedStops`、`lowerLandingsOnWay`）。

**2. 玩家撤離後，兩個隊友在原地追來追去（452～462 s）**
- 原因：撤離時遊戲把玩家往上移了 500 m（y 499.6）。隊友去追玩家最後一個在地面上的足跡點，兩個都擠到同一點互相讓路，形成兩段繞圈時窗。
- 修正：玩家離他最後站過的地面高度差超過 50 m，就當作離開地圖，隊友停下不追。每段只記一次 `v2.trail.leaderOffMap`；`v2.trail.summary` 的 `leaderOffMap`。屋頂、樓梯間的高度差都遠小於 50 m，不受影響。

**3. 分析器的誤報（不是 BT 的問題）**
- 「卡住或走錯方向超過 8 秒」把 Core v2 agent 正在排隊、走足跡、通過的時段算進去，但執行中的看門狗本來就豁免這些時段。分析器現在把 `v2.agent.queue`／`trail`／`crossing`／`admitted` 到 `v2.agent.result`／`v2.trail.result` 之間（最多 30 s）視為處理中。這局重新分析：0 項。

**這局其他確認過的狀況**
- #1000009 `approachStalled` 一次：重新站位後就過去了，屬於失敗階梯正常運作。
- 346.8 s 一段繞圈時窗：只有一段、很短，這版沒有改，下一局繼續觀察。
- 畫面外動畫被凍結 15%：Smoothie 在畫面外節流動畫。
- Sprint 中位速度 4.83 m/s；F4 傳送 13 次，沒有被拉回。
- SAIN 4.5.1、ORBIT 3.2.1：BT 需要的成員都找到了，不用改。
- TraversalApi v1：started 44／ended 44，沒有訂閱者（這局沒有其他模組使用），正常。

**移動模組登記（TraversalApi v2，路線圖上 RC173 剩下的部分）**
- `ApiVersion = 2`。v1 的成員全部保留，沒有改名或刪除。說明與範例在 `docs/Api-ForModAuthors.md`。
- `RegisterSimpleMover(id, drives, getDestination, suspend, resume)`：模組只告訴 BT 目的地。BT 用這隻 Bot 能用的 link 自己算路線、找出路上的 link；模組自己的尋路查詢永遠看不到 link，所以不會有 leak。
- `RegisterMover(ITraversalMover)`：模組有自己的路徑，BT 直接讀（`TryGetActivePath`，revision 不變就是同一條路）。模組的查詢只有包在 `TraversalApi.OpenPathScope(bot)` 裡、或在 BT 呼叫它的 `ResumeAt`／`ResumeToDestination`／`Repath` 時才看得到 link。
- BT 接手身體（Approach～Exit／Recover）時呼叫一次 Suspend，放手時呼叫一次 Resume（完整登記先試 `ResumeAt` link 後的轉角，不行再 `ResumeToDestination`；失敗繞路時先 `Repath`）。Bot 離開名單、死亡、F12 範圍關掉時也會交回或清除。
- 優先順序：登記的移動模組 → ORBIT → EFT BotMover。只對一般 Bot（F12 07 = AllNonPit）有效。
- 保護：每個回呼都包在 try/catch 裡，丟出例外就停用該登記（`v2.api.moverDisabled`）；無效或重複的 id 被拒絕。沒有任何登記時，這部分完全不執行。
- 記錄：`v2.api.moverSuspend`、`v2.api.moverResume`；`v2.agent.summary` 的 `rc173l.movers`；`adapter` 狀態的 `external`。
- 沒有寫死任何模組的版本，也不依賴 SAIN／ORBIT 的成員名稱。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173l」一節：Drop 的 Sprint 放開、落地站住、落在更低處就地完成、Drop 被傳送的次數、玩家離開地圖、移動模組摘要。
- 上面的卡住誤報已經從分析器拿掉。

**離線驗證**
- RC169 QA 新增第 59 節（用 #1000017 和撤離時的實際數字），共 1416 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5305 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC173k → RC173l（RC169 測試、`Test-Ingress.ps1`）；RC173k 的 `ApiVersion == 1` 改成 v2。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173l-SPT416`。
2. 跑著帶隊友去 DropDown（尤其下面還有一層的地方）：隊友跳下後應該在落點附近站住，不再衝下一層；就算掉到更低處，也應該從那裡繼續跟，不再被傳送回上面。分析器「RC173l」一節的 `Drop results with a teleport` 應為 0。
3. 撤離時：隊友應該停在原地，不再互相繞圈；分析器會列出 `Leader off the map`。
4. 沒有其他模組登記時，`movers` 的 `registered` 是 0，這是正常的。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173m）**：
- 登記的移動模組在 Suspend 之後仍然寫入移動的偵測（`Player.Move` 守衛）；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證；`approachStalled` 0.75 s 規則在轉身時的寬限。

## RC173k：已經站在下一步起點時不再回頭補走、Vault／Climb 動畫不再算成轉圈、公開 TraversalApi v1（分析 raid `20261119-230430-713-bigmap-g2`）

這局跑的是 RC173j。63 次通過全部成功，Drop 的 executeTimeout 是 0，Climb 鏈沒有再等待（0 次），終點旁直接落地 4 次。問題不大，所以這版修了剩下的一個真問題和幾個誤報，然後接著做 RC173 還沒完成的公開 API。

**1. Ghost 在車廂地板上往下走、繞一圈再走回來（Vault #126，190.6 s，轉了 683°）**
- 原因：足跡上還欠著玩家走上車廂的那一小段 PhysicalCorridor（#1000027，只有 0.64 m）。可是 Ghost 已經站在車廂上，離下一步 Vault #126 的起點只有 0.5 m。BT 照順序要它先補走那一小段，它就往下走、繞一圈、再走上來，接著又從側面接近、往後退 1.73 m 去助跑。
- 修正（套用到所有 Walk 類的步驟，不是只修這個 link）：
  - 欠的步驟是 Walk 類（WalkThrough、PhysicalCorridor），而身體已經站在「接在它後面的那一步」的起點旁（平面 0.6 m 內、高度差 0.35 m 內），就把這個 Walk 步驟算成走完，直接接下一步。
  - 下一步必須是同一條路：玩家在這個 Walk 之後做的第一步（breadcrumb 接得上）、起點在 Walk 步驟終點 2 m／高度 1.5 m 內，而且玩家已經做過。
  - 身體到下一步起點之間，NavMesh 直線要走得通（有牆、有斷層就照舊補走）。
  - 最多往後看 4 步。Vault、Climb、Drop、Jump 本身永遠不會這樣被跳過。
  - 記錄：`v2.trail.atLaterStart`（跳過哪一步、接到哪一步、離起點多遠）；`v2.trail.summary` 的 `laterStarts`。

**2. 筆直的 Climb 被算成轉了 546°／574°（#1000060）**
- 原因：EFT 的 ClimbUp 動畫會讓身體前後移動幾公分，0.6 s 內的移動方向在 153°、45°、−45°、−112° 之間跳，轉角計就把這些加起來。
- 修正：EFT 的動作狀態（ClimbUp、ClimbOver、VaultingLanding、VaultingFallDown）那幾幀不算轉角，動作前後的方向也不互相比較。每次通過的 `turned` 和移動品質的時窗兩個轉角計都改了。

**3. 分析器的兩個誤報（不是 BT 的問題）**
- 「同一處 link 有兩隻同時被放行」（#200／#197）：Walk 類的隊友本來就照跟隨間距跟在正在通過的隊友後面（RC169b 的設計）。分析器現在不把 Walk 類算進去。
- Exit 等 0.44 s（383.4 s、386.2 s）：那是從 lane 回到 NavMesh 後重新跟上，身體一直在走，不是在等。分析器現在跳過這種情況。

**這局其他確認過的狀況**
- 「領隊在動、隊友卻停住」：PIT 的 Follow 在領隊 3～5 m 內會自己停，是 PIT 的行為。
- 454～476 s 不動：玩家自己站著。
- 移動品質的繞圈時窗：是 PIT Follow 讓路後的掉頭，不是 BT 的路線。
- 畫面外動畫被凍結 11%：裝了 Smoothie 1.1.0，在畫面外節流動畫。
- Sprint 中位速度 4.61 m/s；F4 傳送 16 次，沒有被拉回。
- ORBIT 3.2.1、SAIN 4.5.1：BT 需要的成員都找到了，不用改。

**公開 TraversalApi v1（RC173 還沒做完的部分）**
- 給其他模組用的公開 API，命名空間 `BotTraversal.Api`，說明在 `docs/Api-ForModAuthors.md`。
- 查詢：`IsActive`、`IsTraversing(bot)`（BT 正在控制身體）、`IsHandled(bot)`（BT 正在處理）、`IsSuppressed(bot)`。
- 事件：`TraversalStarted`、`TraversalEnded`。每次通過只發一次，重試不重發；連續的一串 link 每段各一對。訂閱者丟出例外會被移除並記錄，不會影響 Bot。
- 暫停：`Suppress(bot, reason)` 回傳 `IDisposable`。暫停期間：
  - BT 不對這隻 Bot 開始新的通過（已經在進行的會先完成）；
  - PIT 隊友交回給 PIT（和 PIT 指令的 hold 一樣）；
  - 一般 Bot 看不到 link。
  - 多個模組可以同時暫停，最後一個 `Dispose` 才解除；每局開始全部清除。
- `ApiVersion = 1`，`PluginGuid = "bottraversal.standalone"`。之後只加不改，不寫死 SAIN／ORBIT／PIT 的版本。
- 記錄：`v2.agent.summary` 的 `api` 欄（訂閱數、事件數、錯誤、暫停次數、被拒絕的 agent）。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173k」一節：跳過的 Walk 步驟、轉 300° 以上的通過（Vault／Climb 動畫不算）、TraversalApi 摘要。
- 上面兩個誤報已經從分析器拿掉；這局重新分析，兩項都是 0。

**離線驗證**
- RC169 QA 新增第 58 節（用這局車廂的座標），共 1397 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5286 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC173j → RC173k（RC169 測試、`Test-Ingress.ps1`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173k-SPT416`。
2. 玩家走上一小段坡或台階、馬上 Vault／Climb：隊友已經站在上面時，應該直接接著翻越，不再往下走一圈。分析器「Walk steps passed with the body already at a later start」會列出次數。
3. 分析器「Crossings that turned 300 degrees or more」應為 0（Climb 動畫不再算進去）。
4. 不用其他模組時，`api` 欄的訂閱數是 0，這是正常的。
5. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173l）**：
- 轉接器登記：`RegisterSimpleMover`、`RegisterMover`；
- Smoothie 開／關的比較局（跑步抖動）；PIT Follow 急停時旁邊有身體或視線偏離；
- `AgentScheduler` 分級更新與每幀預算；`IsPostureHeld`；
- SAIN 戰鬥移動與敵人追擊；ORBIT 風格化行進換掉的路段；
- QB 1.2.0／LB 1.8.0 離線 stub 簽名驗證。

## RC173j：Climb 後立刻接 Dropdown、不再回頭轉一圈（含崎嶇 WalkThrough）、DropDown #72 不再繞圈逾時、改用實測垂直速度（分析 raid `20261119-214635-538-bigmap-g2`）

這局回報的問題和分析時找到的問題，總共六類。每一類都是一條規則套用到全部 link、全部隊友，不是只修單一 link。

**根本原因：EFT 給 Bot 的垂直速度不能用**
- 隊友站著不動時，EFT 的 `player.Velocity.y` 會讀到 +4～+7 m/s。以前 Landing、Exit 和移動品質的「站穩」判斷都用這個值。
- 現在改用 `VerticalSpeedMeter`：用身體高度的變化自己算（每 0.05 s 以上取一次，中斷超過 0.5 s 就重新開始）。
- 走在斜坡或碎石上時，身體本來就會跟著地面上下。所以「站穩」的上限另外加上水平速度 × 0.7（約 35° 坡）。站著不動時的上限和以前一樣。

**1. 隊友 Climb 上去後，站在上面約 0.5 秒才 Dropdown**
- 原因：Vault／Climb 落地後，要「穩定落地 0.3 s」才算完成，這段時間沒有輸入，身體就站著。Chris 在 #1000050 的箱頂從 466.05 s 停到 466.80 s（落地 45／54 幀，量到的最大垂直速度 0.96／1.25 m/s）。每一次 Vault 都停了 0.3 s。
- 修正：
  - 落地點已經在終點旁邊（0.6 m 內、高度差 0.5 m 內、實測垂直速度 1 m/s 內，而且確實過去了）就立刻完成，不再等。
  - 其他情況下，EFT 回報已著地只要穩定 0.1 s；沒有著地旗標才照舊等 0.3 s。
  - Exit 的站穩判斷也改用實測垂直速度加坡度上限。

**2. 有些動作還是會回頭轉一圈**
- Jump #1000008（207.2 s、212.8 s）：接近階段停在跳躍起點附近，然後往回走去助跑，轉了一圈。
  - 修正：Jump 的接近直接走到助跑點（站立助跑距離 − 0.4 m + 接近半徑 0.45 m + 0.1 m；Run 約 1.75 m、Sprint 約 4.15 m）。
  - 助跑點要在 NavMesh 上、和起跑點同一層、直線走得到，而且不用繞路；不合格就照舊。
  - staging 點本來就在那麼後面時，不會再往前移。
- Climb #1000011（243.2 s）：staging 點在起點後 0.96 m，以前大於 0.9 m 就不設 run-in 點，可是接近半徑 0.45 m，抵達時只在 0.5 m 處，就又往回走。
  - 修正：staging 點要在 0.6 m + 0.45 m = 1.05 m 以外，才算自己就是 run-in 點。
- DropDown #72：落地後身體已經走過終點，還被拉回終點，在原地繞圈。
  - 修正：落地後走過 58% 的長度，就沿著 link 方向繼續走，不再回頭找終點。
- Jump 落地沒到終點時，往終點走，不再沿著起跳方向走過頭。

**3. 崎嶇地形的 WalkThrough 也會回頭轉一圈**
- 原因：跟著足跡過 WalkThrough 時，路線是由三段組成：足跡的 staging 點、學到的路線各點、足跡的 settle 點。學到的路線起點在玩家直線旁 0.8 m，前幾個點又往反方向走，整條路線就變成一來一回、每段約 1 m 的「髮夾彎」。
  - 這局的例子：Ghost 在 #1000056 一次 4.7 m 的通過轉了 763°；Chris 在 #1000058／#1000062 轉了 354°；#1000031、#158 約 350°。
- 修正：
  - **去掉短髮夾彎**：路線上轉角 100° 以上、而且相鄰一段短於 1.5 m 的點，在捷徑走得通時拿掉（NavMesh 直線沒擋到、身體高度沒撞到牆）。之字形樓梯每段都好幾公尺，不受影響；捷徑被擋住的也保留。
  - **閘門過了就算過了**：跑太快繞到轉角外面時，只要已經在下一段上（離下一段 0.45 m 內、離轉角 1.5 m 內），就算已經通過，不再被拉回轉角。

**4. DropDown #72 兩隻都 executeTimeout**
- 原因：問題 2 的繞圈，加上走在碎石上時用 EFT 的垂直速度永遠判斷不穩。
- 修正：落地後沿 link 方向走；站穩判斷改用實測垂直速度加坡度上限。

**5. #239 接近一直卡住**
- 原因：身體已經在下坡面上，比 staging 點低，卻還要回到上面的 staging 點。結果 approachStalled 兩次，最後被傳送。
- 修正：沿 link 方向已經走了 0.2 m 以上、而且比 staging 點低 0.3 m 以上，就算已經抵達，直接開始 Drop。

**6. 跑步速度變慢與視覺抖動（觀察結果）**
- 這局 Sprint 的中位速度 5.10 m/s，Sprint 但速度不到 4 m/s 的只有 2%，動畫被凍結 0%。沒有看到跑步變慢。
- 急停 111 次，大多是 PIT 的 Follow 自己停的；其中旁邊 1.5 m 內有其他身體的 16 次，視線偏離的 18 次。
- Walk 結束後 0.4～1.0 s 的空檔不是停下來，身體一直在移動。
- 移動品質的統計原本有誤判，已經修正：
  - 傳送被算成跳動：一幀移動 2 m 以上現在算傳送，不算跳；
  - EFT 垂直速度的雜訊被算成彈跳：現在用實測垂直速度的上下反轉，每個時窗至少 6 次才算；
  - 新增「繞圈」判定：同一方向轉 300° 以上，而且移動距離很短。
- 每次通過的結果（`v2.agent.result`）新增 `turned`（最大轉角、淨轉角、是否繞圈），之後轉圈直接看得到。

**這局其他確認過的狀況**
- 531～547 s 的 wrongDirection 是在跟著足跡鏈走，不是走錯。
- F4 傳送 13 次：12 次是 PIT 的 F4，1 次是 #239 自己的救援。
- 鏈的下一步排隊 3 次（RC173i 的規則有效）。

**ORBIT 3.2.1**
- 看過附件的原始碼：SquadTravel 的掃視用 `bot.Steering.LookToDirection`，只對 ORBIT 自己帶的 Bot 有作用。BT 的 LookGuard 和跑步面向本來就會處理，BT 不用改。
- BT 原始碼裡沒有寫死 ORBIT 版本，`QA/Compatibility416` 只記錄安裝的版本（3.1.1 以後都可以）。

**記錄與分析**
- `v2.agent.summary` 新增 `rc173j`：終點旁落地次數、從坡面上開始的 Drop、Jump 助跑點接近、去掉的髮夾彎、繞圈的通過。
- Vault／Climb 的落地紀錄新增 `atSettle`；Walk 的路線紀錄新增 `hairpinsRemoved`。
- `QA/Analyze-RaidLog.py` 新增「RC173j」一節，包含：
  - 終點旁落地；
  - Climb 鏈等待超過 0.3 s 的次數（目標 0）；
  - 從坡面上開始的 Drop、Jump 助跑點接近、去掉的髮夾彎；
  - 轉 300° 以上的通過（這局 6 次，目標 0）；
  - Drop executeTimeout（這局 2 次，目標 0）；
  - 移動品質的繞圈時窗與傳送次數。

**離線驗證**
- RC169 QA 新增第 57 節（用這局的座標與數值），共 1376 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5262 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173i → RC173j（RC169 測試、`Test-Ingress.ps1`）；
  - Landing 逾時判斷改用實測垂直速度；
  - Agent 接近 run-in 點那一行多了 Jump；
  - Exit 站穩判斷多了水平速度；
  - RC169g 一個 regex 的距離放寬（中間多了 Jump 助跑點接近的計數）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173j-SPT416`。
2. 箱子鏈（Climb 接 Drop）：爬上去應該馬上跳下。分析器「Vault / Climb landings」的「at the settle point」會有次數，「Climb chain steps that waited over 0.3 s」應為 0。
3. Jump、Climb、DropDown：接近和落地後都不應該再回頭轉一圈。分析器「Crossings that turned 300 degrees or more」應為 0；如果還有，會列出 link 編號和轉了幾度。
4. 崎嶇地形的 WalkThrough：不應該再一來一回。「lane hairpins removed」會有次數。
5. DropDown #72：不應該再 executeTimeout。
6. 跑步：分析器「Movement quality」會列出繞圈時窗和傳送次數。
7. 把 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173k）**：
- 依 `v2.motion.quality` 的實際資料修跑步抖動（Smoothie 動畫節流比較局還沒有資料）；
- PIT Follow 急停時，旁邊 1.5 m 內有身體或視線偏離的情況；
- RC173h 留下的：Jump #89 landingInvalid、#163／#1000052 approachStalled、Chris #88 重新接近太慢、舊版 PIT 跟隨停住 5 s；
- 公開 `TraversalApi`；`AgentScheduler` 分級更新；SAIN 戰鬥移動與 ORBIT 風格化行進。

## RC173i：爬上箱子立刻跳下、排隊不再同時衝、不擋住正要過的隊友、少繞遠路、記錄隊友跑步的實際狀態（分析 raid `20261119-200217-068-bigmap-g2`）

這局回報的五個問題全部找到原因。每一個修正都是一條規則套用到全部 link／全部隊友，不是針對單一 link。

**1. 隊友 Climb 上去後，站在上面約 0.5 秒才 Dropdown**
- 原因：Climb 結束後的 Exit 要等 EFT 的「著地」旗標穩定 0.1 s，但站在箱頂時 EFT 常回報「沒著地」，身體其實已經停在終點旁邊不動。
  - Ghost 477.4 s 等 0.53 s、Chris 481.8 s 等 0.57 s、Ghost 500.8 s 等 0.64 s（`v2.trail.chain` 的 `gap`），都是 Climb 之後接 Drop。
- 修正（`AgentStateMachine.ExitSteady`）：Exit 時身體停在終點旁邊（`VaultClimbPolicy.Rests`：平面 1 m、高度 0.5 m 內），而且垂直速度不超過 0.4 m/s（和 Drop 落地同一個標準），就算站穩，不必等 EFT 的旗標。還在往下掉就照舊等。

**2. 排隊有時同時執行、撞在一起**
- 原因：一條足跡鏈裡的下一步（`trailChain:next`／`laneBack`）會直接開始執行，完全沒問那個 link 的隊伍。這局有 21 次這樣直接進去（Drop 8、Walk 6、Jump 4、Vault／Climb 3）。
  - Vault #126（358 s）：Chris 剛開始翻，0.2 s 後 Ghost 的鏈也直接翻進去，兩個身體撞在一起。
  - DropDown #72（334–340 s）：兩隻都跳到同一個落點，身體互相彈開，最後兩隻都 executeTimeout。
- 修正：鏈的下一步和其他入口一樣，要先拿到隊伍的入場和過 link 許可（`AgentCrowd.ChainAdmitted`，判斷在 `PortalAdmissionPolicy.ChainDenied`）。拿不到就進 Queue 等，前一隻過完再走（`v2.trail.chainQueued`）。

**3. 要過 link 的隊友被排隊的隊友擋住（之前不是規畫過了嗎？）**
- 之前的規畫（RC172c5／RC173）只做了一半：
  - RC172c5 只禁止站在自己 link 的「起點之後」；
  - RC173 禁止站在「另一個 link」的起跑線上，但特別排除了同一個 link，以為 RC172c5 已經處理。
  - 結果「同一個 link、起點之前」這一段沒人管。
- 這局的情況：#1000042，Chris 拿到過 link 的許可，從後面跑向起點；Ghost 排第一，就站在起點前 1.05 m、軸線偏 0.2 m 的地方原地等，正好擋在 Chris 的路上。Chris approachTimeout，連續失敗兩次後繞了 31 m。
- 修正：
  - 同一個 link 也算：持有許可的隊友還沒跑過起點（0.3 m 內）之前，排隊的隊友不能站在它的起跑線上（起點前到終點、左右 0.8 m）。它跑過起點之後，下一隻可以站回起點後面準備。
  - 起跑線的長度依 link 類別：Jump 是 4.5 m（RC173h 的助跑交接點），其他 2 m（`WaitSpotPolicy.LeadInBackFor`）。
  - 規畫等候位置時，避開那條起跑線，候選位置多試幾個，一直試到起跑線外面（`WaitSpotPolicy.CandidatesBeyond`）。
- 記錄：`v2.agent.waitSpot` 的 `ownLeadIn`；`v2.agent.summary` 的 `waitsOutOfOwnLeadIn`、`waitSpotsLeadIn`。

**4. 少數隊友仍不執行 Traversal、繞遠路**
- 原因：「平路不比足跡長太多就不跟」的規則是 1.3 倍 + 5 m，太寬。
  - ep12：Chris 走了 21.8 m 的平路，足跡只有 15.6 m（長 40%，但還在 25.3 m 的上限內）；Ghost 那時平路比足跡短，走平路沒問題。
- 修正：改成 1.2 倍 + 2 m（`TrailPolicy.SkipRatio`／`SkipExtraMetres`）。用這局全部 8 次繞路比對過，只有 Chris ep12 會改成過 link，其餘（平路差不多或比較短）照舊。RC173h 的 ep84／ep102 也照舊。
- 學習稽核擱置的紀錄（樓梯 DropDown 等）仍用原本的 1.3 倍 + 5 m（`TrailPolicy.HoldSkipRatio`），不會因為這次收緊而去過被擱置的紀錄。

**5. 跑步動畫是 Sprint 但速度只有 Run／Walk，以及「一邊前進一邊前後左右瞬移」**
- 這局能確定的：
  - 黑盒子（20 Hz）裡大多數「Sprint 但慢」是急煞或撞人之後的加速過程，例如 Chris 469.7 s 在 Climb 前撞上 Ghost。修正 2、3 會直接減少這種情況。
  - 兩隻身體擠在同一個落點時會互相彈開，看起來就是瞬移（DropDown #72），修正 2 處理。
  - Adaptive Bot Culling 這局沒有剔除隊友（豁免 0 次），所以不是 RC173h 那個原因。
- 還不能確定的（這局的記錄裡沒有資料）：
  - 動畫是否被節流：這局裝了 Smoothie 1.1.0，它的「Fewer animation updates for far or unseen bots」會降低動畫更新頻率（看不到的 10 Hz、看得到 40 m 內全速），沒有公開 API。動畫降頻時，身體照常移動但動畫一頓一頓，看起來就像前後瞬移。
  - 視線方向：SAIN 或其他模組在跑步中把隊友的視線轉向側邊時，EFT 會把往前跑換成側跑或倒退，速度變慢但仍是 Sprint 姿態，身體也會左右滑。
- 修正：
  - **跑步時面向前進方向**（`RunFacingPolicy`）：PIT 隊友沒有敵人、沒被射擊、沒有玩家指令、沒在過 link，速度至少 1.5 m/s、路還有 2 m 以上時，偏離前進方向超過 60 度的視線寫入，改成 EFT 自己的「看前進方向」。
    - 掛在 EFT 的 `BotSteering`（RC173c 已經掛的同一組方法），不找 SAIN／ORBIT／PIT 的型別或版本，它們更新後照樣有效。
    - 有敵人或戰鬥時完全不介入。
  - **新的移動品質紀錄**（`MotionQuality`，每一幀量一次）：隊友在移動時每 3 s 寫一行 `v2.motion.quality`，內容如下：
    - Sprint／Run／Walk 各幾秒，以及 Sprint 但低於 4 m/s 幾秒；
    - 側向輸入（超過 45 度）的時間、輸入方向翻轉次數；
    - 一幀移動超過 0.5 m（瞬移）的次數、方向反轉次數、著地時垂直彈跳的幀數；
    - 視線偏離前進方向的時間；
    - 動畫器關閉、凍結（時間沒前進）的時間；
    - 有沒有在畫面上、離鏡頭多遠，1 m 內有沒有別的身體；
    - 跑步面向改寫了幾次。
  - 每個時段有一個判定：`ok`／`animatorFrozen`／`frameJumps`／`sprintSideways`／`sprintBlocked`／`sprintSlow`／`inputFlips`／`bounce`／`lookOff`。
  - 下一局就能分出是動畫節流、側跑、撞人還是真的跑慢。

**這局其他確認過的狀況**
- F4：18 次全部是 PIT 的 F4，拉回 0 次、重定 link 16 次，RC173h 的傳送守衛有效。
- 剩下的失敗：Chris #1000042 approachTimeout 是修正 3 的情況；DropDown #72 兩隻都 executeTimeout 是修正 2 的情況。

**ORBIT 3.2.0**
- 遊戲資料夾裡的 ORBIT 已經換成 3.2.0（這局的記錄載入的還是 3.1.1）。
- BT 用到的 ORBIT 成員（`QA/Compatibility416` 的 47 項契約）在 3.2.0 全部還在，BT 本身不用改。BT 原始碼裡沒有寫死 ORBIT 版本。
- QA 原本寫死「ORBIT 3.1.1」的檢查改成記錄安裝的版本（3.1.1 以後都可以），成員檢查照舊。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173i」一節，包含：
  - 鏈的下一步排隊幾次；
  - Exit 等超過 0.3 s 的次數（這局 3 次，目標 0）；
  - 從自己 link 起跑線移開的等候次數；
  - 超過 1.2 倍 + 2 m 的繞路（這局 1 次，目標 0）；
  - 移動品質（畫面內外分開統計）、跑步面向改寫次數與來源。

**離線驗證**
- RC169 QA 新增第 56 節（用這局的座標與路長），共 1358 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5241 項，0 FAIL，`.err` 空白。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173h → RC173i（RC169 測試 21 處、`Test-Ingress.ps1`）；
  - 跳過規則的邊界（4 m 足跡從 10.2／10.3 m 改成 6.8／6.9 m；45／33.5 m 單獨也改成過 link，RC173h 決策表的例子改用 40 m）；
  - 等候位置規劃多了要避開的起跑線（呼叫參數、候選檢查的 regex）；
  - Agent 送出的入場／過 link 請求從 3 處變 4 處（多了鏈的下一步）；
  - LookGuard 前置判斷從一次計數變兩次（多了跑步面向）；
  - `QA/Compatibility416` 的 ORBIT 版本從固定 3.1.1 改成記錄實際版本。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173i-SPT416`。
2. 箱子鏈（Climb 接 Drop）：爬上去應該馬上跳下，不再站著停一下。分析器「Exits that waited over 0.3 s」應為 0。
3. 兩隻隊友連續過同一串 link：後面那隻應該等前一隻過完才進去，不再撞在一起。「Chain steps that waited for their line」會有次數。
4. 排隊時：前一隻跑向起點時，排隊的隊友應該站到起跑線外面，不再擋住。
5. 跑步：請另外跑一局**把 Smoothie 的「Fewer animation updates for far or unseen bots」關掉**，和開著的一局比較。分析器「Movement quality windows」：
   - `animatorFrozen` 多，就是動畫節流造成的；
   - `sprintSideways`／`lookOff` 多，就是視線方向造成的（跑步面向會修正，`Run-facing` 有次數）；
   - `sprintBlocked` 多，就是撞人造成的。
6. 把這兩局的 `.jsonl` 和 `LogOutput.log` 一起給我。

**還沒做（移到 RC173j）**：
- 依 `v2.motion.quality` 的實際資料修跑步抖動（例如 Smoothie 節流時讓隊友保持全速動畫）；
- RC173h 留下的：Jump #89 一次 landingInvalid、#163／#1000052 approachStalled、Chris #88 重新接近太慢、舊版 PIT 跟隨停住 5 s；
- 公開 `TraversalApi`；`AgentScheduler` 分級更新；SAIN 戰鬥移動與 ORBIT 風格化行進。

## RC173h：F4 傳送不再被拉回、隊友走同一條路、跳躍提前助跑不回頭、隊友不再被 Bot 剔除拖慢（分析 raid `20261119-172209-322-bigmap-g2`）

這局回報的四個問題，加上分析時找到的一個，總共五類。每一類都是「一個規則套用到全部 link／全部隊友」，不是針對單一 link 修。

**1. F4 傳送被拉回原地、要按很多次、可能到別的樓層或摔傷**
- 原因：PIT 的 F4 用 EFT 的 `Player.Teleport` 把隊友搬到玩家旁邊，但 EFT 的 BotMover 還記著傳送前最後一次用過的 NavMesh link（傳送前 0.02 s 才更新）。BotMover 下一次執行時，就把身體拉回那個 link。
  - Ghost 886.7 s 傳送，887.7 s 被拉回 226.6 m；Chris 1084.4 s 傳送，1085.4 s 被拉回 157.4 m（玩家 1090 s 又按了一次 F4）。
  - 這局記錄裡的三次「snapBack」其實都是 F4，以前被誤判成過完 link 被拉回。
  - 傳送點如果不在 NavMesh 上、不在玩家那一層、或要繞很遠才能走到玩家，就可能落到別的樓層或摔下去。
- 修正（新的 `TeleportPolicy` 純規則 + `TeleportGuard`）：
  - 掛勾點只用 EFT 自己的 `Player.Teleport`（用方法名稱和第一個參數是 `Vector3` 找，所有多載都掛），再加上「一個 tick 內身體移動超過 6 m」的偵測。**沒有寫死 PIT、SAIN、ORBIT 的任何型別或版本**，誰傳送（PIT、其他模組、EFT 自己）都一樣處理，之後它們更新也不受影響。
  - 傳送後 3 s 內，BotMover 的 link 離身體超過 1 m 就重新定在身體上（和 RC168d 過完 link 的做法相同）。
  - 3 s 內身體如果又回到出發點附近（max(3 m, 傳送距離 15%) 內）而且離目標超過 4 m，就是被拉回：再放回目標，每次傳送最多 2 次。
  - 隊友傳送到玩家 10 m 內（F4 集合）時檢查落點：要在 NavMesh 上（0.5 m 內）、和玩家同一層（1.2 m 內）、有完整的路走到玩家，而且不超過 max(8 m, 2 × 直線 + 4 m)。不合格就改用玩家周圍合格的位置（`v2.teleport.respot`）。
  - 傳送後足跡游標移到玩家目前的位置：已經傳送過去的部分不會再回頭去找。進行中的 Agent 也一併結束（先移游標，所以不算一次失敗）。
  - Core v2 自己的救援傳送標記為自己的，不會被當成外部傳送。
- 記錄：`v2.teleport`、`v2.teleport.pullBack`、`v2.teleport.respot`、`v2.trail.teleported`；`v2.agent.summary` 多 `teleportGuard`。

**2. 隊友只有一隻執行，另一隻繞遠路**
- 原因：「平路不比足跡長太多就不跟」的規則是 1.3 倍 + 5 m，每隻隊友各自判斷。路長在邊界附近時，一隻剛好跟、另一隻剛好不跟。
  - ep1（平路 45 m／足跡 33.5 m）、ep4（39／31.4）、ep8（19.6／14.9）、Climb ep77（15.5／11.8）：都是一隻過 link，另一隻繞平路。
- 修正（`TrailPolicy.ShouldSkip` 加上隊友規則）：
  - 另一隻隊友正在過或已經過了同一個示範時，平路只要比足跡長超過 1 m，就跟著過。
  - 平路沒有比較長（ep84：19.3／20.9、ep102：10.5／10.7）照樣走平路；只有一隻隊友時規則不變。
- 記錄：`v2.trail.teammate`。

**3. 跳躍前回頭助跑或回頭轉一圈**
- 原因：RC173g 的 Walk 在 Jump 起點前 1.2 m 交接，但 Sprint 跳躍站著起跑需要 4.0 m 助跑。
  - Jump #89／#1000027 每次都從起點前 1.12–1.16 m 開始（778.7 s 等），速度 2.5–2.8 m/s 仍不夠快，只好回頭走 2.9 m 再跑，回頭時轉身。
- 修正（全部助跑 link 共用）：
  - Jump 的交接點改到起點前 4.5 m（站著起跑 4.0 m + 0.5 m），從那裡直接開始助跑，不論身體在動還是站著。Vault／Climb 照舊 1.0 m。
  - 斜坡上交接點可以比較低：起點前 1 m 內容許 1 m 高度差，之後每 1 m 多 0.5 m，最多 2.5 m。
  - 交接後足跡直接接上助跑那一步（5 m 內），不會先被「2 m 內才串接」的規則交回去，再在起點前 0.7 m 重新接近。
  - 交接前檢查助跑線上沒有障礙（NavMesh raycast 到起點 0.6 m 內），擋住就照舊走到起點。
  - 還是要回頭時，退 4.5 m 以內都面向 link 倒退，不再轉身走回去再轉回來。
- 舊核心的泛化契約（提前助跑、已經過的不回頭）在這裡用同一套規則：交接距離由 `JumpPolicy` 的助跑長度推出來，不是逐條設定。

**4. 貨車門口的 DropDown 卡 5.3 s**
- 原因：Ghost 在貨車門口撞來撞去，每次離地都被算成「有進展」，所以沒有及早放棄。
  - 同一個門口有已發布的 Vault #126（161 次原生成功），走的是同一條路，只是類別不同。
- 修正：
  - Drop 在空中時，只有比之前最低點再低 1 cm 才算進展（`DropPolicy.AirborneProgress`）。模擬同一個情況，約 1.2 s 就放棄，不是 5.3 s；真的往下掉照常完成。
  - 足跡步驟找不到同類別的 link 時，可以用「同一條路」的已發布 link 代替（進出口都在 1.5 m／0.6 m 內、不是 Walk、原生成功較多的優先），例如 DropDown → Vault #126（`v2.trail.sameWay`）。

**5. 隊友跑步變慢、視覺抖動**
- 原因：這局裝了 Adaptive Bot Culling 1.2.0（Disable AI、Only suppress when culled、Disable body Animator 都開著）。隊友在鏡頭後方時被剔除，AI、移動和動畫停下來，看起來就是忽快忽慢、抖動（199 次減速，大多有輸入、Run、玩家在 6 m 外）。
- 修正：玩家的隊友和測試 Bot、正在過 link 的 Bot 一樣，不被 Bot 剔除停掉（`CullingPolicy.Follower`）。`v2.agent.summary` 的 `culling.follower` 會記錄次數。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173h」一節：傳送次數與來源、被拉回與放回次數、落點檢查、足跡游標移動、隊友規則、同一條路代替、交接後 Jump 回頭的次數（這局 5 次，目標 0）、隊友被豁免剔除的次數。

**離線驗證**
- RC169 QA 新增第 55 節（用這局的實際座標），共 1340 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5223 項，0 FAIL，`.err` 空白；RC168 QA 277 項全過（`TeleportGuard` 放回身體時和 `AgentRecovery` 一樣不停止 mover）。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173g → RC173h（RC169 測試、`Test-Ingress.ps1`）；
  - 第 54 節的 Jump 交接 1.2 m → 4.5 m、退 5 m 不面向 link 的例子；
  - TrailHost 的跳過判斷加上隊友參數；
  - 讀取完整 PIT 隊友名單的位置多了 `CullingExemption`（1）和 `TeleportGuard`（2）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173h-SPT416` 和 `[BT] RC173h teleport guard: Player.Teleport hooked`。
2. F4：按一次就應該到玩家旁邊而且留在那裡。分析器「RC173h」一節的「Pull-backs」如果有次數，「put back」應該一樣多；不應該再到別的樓層或摔傷。
3. 兩隻隊友跟過同一個 link：應該兩隻都過，不再一隻繞路。
4. 斜坡跑上來接 Jump #89：應該直接跳，不再回頭走或轉圈。「Jump lead-ins walking back」應為 0。
5. 貨車門口：不應該卡 5 s；鏡頭轉開時隊友應該照常跑，不再忽快忽慢。

**還沒做（移到 RC173i）**：
- Jump #89 一次 landingInvalid（Chris 785.2 s，之後被傳送）；#163、#1000052 的 approachStalled；Chris #88 重新接近太慢；
- 舊版 PIT 跟隨停住 5 s；減速時的身體狀態（剔除豁免之後再量一次）；
- 公開 `TraversalApi`；`AgentScheduler` 分級更新；SAIN 戰鬥移動與 ORBIT 風格化行進。

## RC173g：箱子鏈不再跳過還沒爬的那一步、斜坡跑上來直接跳過去或翻過去（分析 raid `20261119-155349-053-bigmap-g2`）

這局整體正常：
- RC173f 的滾動起步 6 次全部成功。
- held 紀錄放行 4 次，`learningAuditHeld` 繞路 0 次，`wrongDirection` 傳送 0 次。
- 一般 Bot 在整張地圖 8 次過了 7 次。

但還有三類執行問題。原本排在 RC173g 的大項目先移到 RC173h，這版先修這三類，而且都是「一個規則套用到全部 link」。

**1. 箱子鏈：還沒爬上去就被當成已經到了，然後在地上做 DropDown 被傳送**
- 原因：串接中的足跡步驟，只要身體離「後面某一步的終點」水平 1.5 m 內、高度差 1 m 內，就當成已經完成而跳過。
  - 246.7／248.6 s：兩隻隊友走完通道後，站在 Climb #4 終點下方 0.72 m 處，被當成已經爬上去。
  - 接著管子頂端的 DropDown #300 被從地面發出，結果沒有進展（noProgress），兩隻都被傳送（249.1／250.6 s）。
  - 260.8 s 反過來：Ghost 站在管子頂上，比 DropDown #300 的落點高 0.96 m，也被當成已經跳下去。這次碰巧走回 NavMesh 時走下來了。
- 修正（`TrailPolicy`，所有串接步驟共用）：
  - 高度改成不對稱：身體最多只能比終點低 0.4 m、高 0.5 m，才算到了。
  - RC173e 那幾次真的跳過頭的落點，高度差都只有 0.02–0.21 m，照樣會被跳過。

**2. 斜坡 WT 接 Jump／Vault：走完 WT 已經超過起跳點，只好回頭走一段**
- 原因：WT 的終點落在下一個 link 的起點附近或之後，Walk 一定走到自己的終點才結束。
  - WT #197 的終點比 Jump #89 的起跳點多 0.44 m。兩隻隊友（384.8／386.0 s）以 5.3 m/s 衝到 +0.21 m，只好回頭走 4 m 再助跑，回頭時轉了 180 度。
  - WT #200 的終點在 Vault #126 起點前 0.37 m。Chris（349.6 s）重新接回路線花了 0.32 s，這段時間身體跑到 +0.04 m，只好回頭 1.2 m。
- 修正（`RollingStartPolicy.HandoffApplies／HandoffReached`，Walk 執行器統一處理）：
  - 一個 Walk 的終點如果在某個需要助跑的 link（Vault／Climb／Jump）起點前 1 m 以內，或已經超過起點（最多 1.5 m），而且走的方向和 link 一致、在同一條線上、同一層樓：
  - 這個 Walk 會在 link 起點前 1.0 m（Vault／Climb）或 1.2 m（Jump）提前完成（`completion: "handoff"`）。
  - 下一個 link 就能從正確的位置開始：直接進入助跑，或者用 RC173f 的滾動起步。
  - 足跡串接時看足跡的下一步（每 0.25 s 再看一次，因為玩家可能稍後才做下一步）。
  - 一般路線時看所有已發布的助跑 link，只在一般 NavMesh 上提前完成，這樣路線可以從那裡接回去。
- `v2.agent.result` 多一個 `handoff` 欄位（目標 link；負數是足跡步驟）；`v2.agent.summary` 多 `runUpHandoffs`（armed／handedOver）。

**3. 起跑前短距離回頭時轉一整圈**
- 原因：Vault／Climb／Jump 自己的「走回起跑點」，要到最後 0.8 m 才面向障礙物。
- 修正：改用和 Approach 一樣的規則（RC172c2）。往 link 後方退 2.5 m 以內時，面向 link 倒退，不再轉身走回去再轉回來。
  - 最後 0.8 m 照舊面向障礙物；退更遠（例如 4 m）時照舊面向行走方向。

**記錄與分析**
- `QA/Analyze-RaidLog.py` 新增「RC173g」一節：
  - landedAhead 之後 5 s 內 Drop 因 noProgress 被傳送的次數（目標 0；這局 2）；
  - Walk 提前交接的次數；
  - 走完 Walk 1 s 內在起點或之後才開始的 Vault／Jump 次數（目標 0；這局 3）。

**離線驗證**
- RC169 QA 新增第 54 節（用這局的實際座標），共 1314 項全過；RC168 QA 271 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5191 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173f → RC173g（RC169 測試 29 行、`Test-Ingress.ps1` 4 處）；
  - RC170 和 RC170c 釘住的 `FacingPolicy.LeadInFacesObstacle(vault.ToRunIn)` 改成 `LeadInFacesLink(...)`（最後 0.8 m 的行為不變）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173g-SPT416`。
2. 箱子鏈（通道 → Climb → 管子 DropDown）：隊友應該先爬上去再跳下來，不再在地上被傳送。分析器「RC173g」一節「Drop 被傳送」應為 0。
3. 斜坡 WT 接 Jump #89／Vault #126：隊友和一般 Bot 跑上斜坡後，應直接跳過去或翻過去，不再回頭走。分析器「在起點或之後才開始」應為 0，「提前交接」應有次數。
4. 如果還是要短距離回頭，應該是面向 link 倒退，不再轉一圈。

**還沒做（移到 RC173h）**：
- Ghost 在 515.8–520.8 s 停住 5 s（舊版 PIT 跟隨，mover 有動但 4.6 s 沒有輸入）；
- 減速時的身體狀態（這局 143 次：視線偏離 > 45 度 33 次、1.5 m 內有身體 27 次、禁止 Sprint 22 次）；
- 公開 `TraversalApi`；`AgentScheduler` 分級更新；SAIN 戰鬥移動與 ORBIT 風格化行進。

## RC173f：翻越與跳躍不再回頭轉一圈、隊友第一次就跟著跳下橋邊（分析 raid `20261119-143334-043-bigmap-g2`）

這版三個問題都是「一個規則套用到全部 link」修正，不是針對某一條 link。

**1. 斜坡 WT 接 Vault：回頭轉一圈才翻（和之前的箱子同一類）**
- 原因：Vault／Climb 開始前一律先檢查「離起跳點是不是至少 0.6 m」，不夠就走回起跳點後方 1.2 m 再助跑。
  - 斜坡頂的 Vault #126：每一隻 Bot（隊友和一般 Bot 都一樣）都是沿著翻越方向跑過來的，速度 2.5–2.8 m/s、方向偏差 0–13 度、離起跳點 0.33–0.38 m。
  - 因為不到 0.6 m，全部被送回 1.2 m：轉身 180 度、走回去、再轉回來才翻。這局 5 次、前一局 1 次，#126 每一次都這樣。
- 修正（新的純規則 `RollingStartPolicy`，Vault、Climb、Jump 共用）：
  - 已經沿著方向在跑（Vault／Climb ≥ 1.0 m/s、方向偏差 ≤ 24 度、左右偏移 ≤ 0.5 m、還沒進入觸發範圍）時，直接進入助跑，不再走回去。
  - Jump 同樣規則：用跳躍需要的步態在跑（Sprint 跳要已經在 Sprint）、速度 ≥ 2 m/s、面向與移動方向都對準、還沒進入起跳範圍。
  - 已經看到的前進動作算進「有在前進」的證據，所以一到觸發範圍就能翻。
  - 偏離路線、背對、站著、已經進到或超過觸發範圍的情況，照舊先走回起跑點。
  - 滾動起步如果第一次沒翻成（衝過頭），照舊走回去重來，而且這次不扣修正次數，所以最差也只是和以前一樣。

**2. 橋旁 WT＋DropDown：隊友第一次沒跳就繞遠路**
- 原因：玩家在 1170 s 跳下橋邊 DropDown #94（原生成功 25 次的老 link），落點不在 NavMesh 上，舊學習系統就把這筆紀錄標成「停用」。
  - 隊友的足跡跟隨把「停用」當成「學習稽核擋住」（`learningAuditHeld`），不跟著跳。
  - 兩隻隊友改走一般路線：57.5／58.1 m 的繞路，玩家的足跡只有 9.2／9.7 m。
  - 同一局的 #303（1218 s，一般路線不通或 54 m）和 #302（1299 s，57.4 m）也一樣；前兩局（20261119-111236、20261118-230254）也有。
- 修正（純規則 `TrailPolicy.HoldRefuses`）：
  - 「擋住」本來的用意是：一般 NavMesh 就走得到（例如樓梯），不需要特別動作。
  - 所以只有在一般路線完整且不明顯繞路時（≤ 足跡 × 1.3 + 5 m），才照舊擋住。
  - 一般路線不通或是長繞路時，玩家剛剛真的走過，就跟著走（每一步的驗證和失敗兩次放棄的限制照舊）。
  - 串接中的下一步也一樣判斷：量身體到這一步終點的一般路線。
  - 每次放行寫一行 `v2.trail.heldCrossed`；`v2.trail.summary` 加 `held`（放行／仍擋住）。

**3. 看門狗把「正在走一般路線繞路」當成走錯方向而傳送**
- 1236–1241 s 兩隻隊友都被 `wrongDirection` 傳送（往反方向 10 m）。
- 原因：看門狗算「該往哪走」用的路線包含 BT 的 link 區域，所以指向 link 那條短路；但 PIT 跟隨與足跡追趕走的是不含 link 的一般 NavMesh，第一段剛好背離 link。
- 修正（`LivenessPolicy.PlainDirectionCounts`）：沒有任務目標時，完整的一般 NavMesh 路線也算一個正確方向；兩個方向任一個有前進就算健康。
  - 一般路線不完整時不算；真的往兩條路都相反的方向走，照樣會被抓到。
  - `v2.watchdog` 多一個 `plainDirection` 欄位。
- 第 2 項修好後，這種長繞路本身也會少很多。

**記錄與分析**
- `v2.agent.crossing`／結果的 `vault.start` 多了 `rolling`、`rollingMissed`、`speedAlong`；`jump` 多了 `rolling`（結果另有 `rollingMissed`）。
- `QA/Analyze-RaidLog.py` 新增「RC173f」一節：滾動起步次數與結果、跑步中仍走回去的次數（目標 0）、放行與仍擋住的 held、`wrongDirection` 與傳送次數。

**離線驗證**
- RC169 QA 新增第 53 節（用這局的實際數字），共 1300 項全過；RC168 QA 268 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5174 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173e1 → RC173f（RC169 測試 28 行、`Test-Ingress.ps1` 4 處）；
  - RC172a 釘住「held 一律不跟」那一行，改成新的判斷；
  - RC172c2 找 Vault `Begin` 裡 `Enter(` 的位置，改成含滾動起步的新寫法。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173f-SPT416`。
2. 斜坡 WT 接 Vault：隊友和一般 Bot 跑上斜坡後應直接翻過去，不再轉身走回去。分析器「RC173f」一節的「跑步中仍走回去」應為 0，滾動起步應該都 crossed。
3. 橋旁 WT＋DropDown：玩家第一次跳下去時，隊友應跟著跳（`v2.trail.heldCrossed`），不再繞 57 m。
4. 不應再看到隊友在繞路時被 `wrongDirection` 傳送。

**還沒做（移到 RC173g）**：減速時的身體狀態（視線偏離移動方向、身旁有人、禁止 Sprint）；公開 `TraversalApi`；`AgentScheduler` 分級更新；SAIN 戰鬥移動與 ORBIT 風格化行進。這些都比較大，這版沒有一起做。

## RC173e1：修正 RC173e 無法啟動（分析 `BepInEx/LogOutput.log`）

**發生了什麼**
- RC173e 新增的 F12 設定名稱是 `07c 一般 Bot 範圍（公尺，0 = 整張地圖）`，裡面有 `=`。
- BepInEx 不允許設定名稱含有 `=`、換行、Tab、`\`、`"`、`'`、`[`、`]`（設定檔是 `名稱 = 值` 的格式）。
- 所以載入時一綁定這個設定就丟出例外，啟動程序在這裡中斷：
  - `LogOutput.log` 只有 `loaded: V2-RC173e-SPT416` 一行，之後沒有任何 `[BT]` 訊息；
  - 在這之後的 `07d`、`10`、`11` 和整個「Bot Traversal Test Tools」區塊都沒有綁定（設定檔裡的舊值還在，但 F12 只顯示有綁定的項目），所以 F12 的測試功能全部不見；設定檔裡也沒有產生 `07c`、`07d`；
  - 所有 Harmony 掛勾、資料夾、診斷 Log 都沒有初始化，所以功能幾乎全壞、也沒有 Log。
- BepInEx 沒有把這個例外寫進 `LogOutput.log`，所以 Log 裡完全看不到原因。
- 離線 QA 沒抓到：QA 不會實際執行 BepInEx 的設定綁定。

**這版做了什麼**
- `07c` 改名為 `07c 一般 Bot 範圍（公尺，0 為整張地圖）`，功能和預設值都不變（預設 0 = 整張地圖、`07d` 預設 40）。
- 之後如果啟動失敗，`LogOutput.log` 會寫出 `[BT] Bot Traversal start-up failed - the mod is not running:` 和完整錯誤，不會再無聲無息。
- 新增 QA：檢查外掛裡每一個 F12 區塊名稱與設定名稱，都必須符合 BepInEx 的規則（不含上述字元、不是空的、前後沒有空白）。
  - 已確認這項檢查對 RC173e 的名稱會判定失敗、對新名稱會通過。

**離線驗證**
- RC169 QA 新增第 52 節，共 1286 項全過；RC168 QA 265 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5157 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173e → RC173e1（RC169 測試共 27 行、`Test-Ingress.ps1` 共 4 處）；
  - 第 51 節釘住舊 `07c` 名稱的那一行改成新名稱；
  - `Test-Ingress.ps1` 讀取啟動訊息的位置從 `Awake` 改成 `Startup`（`Awake` 現在只負責包住 `Startup` 並記錄失敗）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173e1-SPT416`，接著有 `[BT]` 開頭的訊息，沒有 `start-up failed`。
2. F12 應該看到 `07c`（0）、`07d`（40），以及完整的「Bot Traversal Test Tools」區塊。
3. 開了 `03 Debug Log寫入` 後，`Data/Logs` 會產生新的 `.jsonl`。
4. 之後照 RC173e 一節的驗收方式測試（橋邊 DropDown、一般 Bot 整張地圖）。

## RC173e：一般 Bot 整張地圖都能用 link、隊友跳下橋邊不再被傳送回去（分析 `20261119-103901-877-bigmap-g2`、`20261119-111236-772-bigmap-g5`）

**這兩局一般 Bot 有沒有看到、使用 link？有，但範圍太小。**
- 第一局（5 分鐘）：合格的一般 Bot 只有 2–8 隻，沒有任何一隻在路線上遇到 link。
- 第二局（26 分鐘）：
  - 一般 Bot 在自己的路線上找到 link 6 次，開始翻越 4 次，4 次全部成功，0 次失敗；
  - ORBIT 替一般 Bot 排了 86 個路徑工作，83 個拿到 link；
  - 轉向守衛（RC173c）拒絕了 935 次其他模組的轉向寫入。
- 大部分 AI 不合格的原因是「超過 150 m」：約 15–23 隻 AI 中有 11–19 隻。

**一般 Bot 一定要有 150 m 的限制嗎？不用，這版改成整張地圖。**
- 150 m 和「最近的 16 隻」是 RC173 為了保守而定的數字，不是技術限制：
  - 遠處的 Bot 走路一樣是用 BotMover，一樣可以規劃經過 link 的路線；
  - 翻越時 Adaptive Bot Culling 對正在翻越的 Bot 本來就有豁免（RC170b），不會翻到一半被凍結；
  - 被 ORBIT 休眠的 Bot 仍然排除（它根本不會動）。
- 新增兩個 F12 設定：
  - `07c 一般 Bot 範圍（公尺，0 為整張地圖）`（RC173e1 起的名稱）：預設 0，也就是整張地圖；設成 150 就和 RC173–RC173d 一樣；
  - `07d 一般 Bot 同時上限`：預設 40（可設 8–64），以前固定 16。
- 效能：這局 2–8 隻一般 Bot 時，Core v2 平均每幀 0.044 ms；閒置的一般 Bot 每 0.1 秒才檢查一次自己的路線。整張地圖、40 隻時的實際成本還沒實測，請看下一局分析報告的「Main-thread cost」一節。
- 安全檢查跟著擴大：偵測「Bot 自己穿過 link（漏網）」的掃描，原本只看你周圍 150 m，現在一般 Bot 在多遠就看多遠。

**PIT 隊友：雙木板 WT 這次正常（RC173d 驗收）**
- `#198`、`#199` 已發布；軌跡被拒絕（`spanImplausible`）0 次。
- 巡邏狀態急停：第一局拒絕 4 次，第二局 0 次；由它造成的減速 0 次。
- 隊友 Sprint 速度中位數：4.22／4.68 m/s（上一局 3.91）；最慢的四分之一：3.24／2.60 m/s（上一局 1.78）。
- 第二局還有 180 次減速，當下的身體狀態：
  - 舉槍瞄準 9 次、禁止 Sprint 19 次；
  - 1.5 m 內有另一個身體 28 次；
  - 視線偏離移動方向超過 45 度 55 次。
  - 沒有單一主因，這版先不動，留到下一版（見路線圖 RC173f）。

**橋旁 WT＋DropDown：被傳送回去、然後繞遠路**
- 你在橋邊走的是一串三步：
  1. DropDown #94：從 y 4.1 跳到一塊很窄的突出平台（y 3.6–3.75，只往下 0.4–0.5 m）；
  2. WalkThrough #258：沿平台走 1 m 多；
  3. 第二個 DropDown（#300／#305）：跳到地面（y 0.73–0.85）。
- 3122–3127 秒，Chris 執行第一步 #94 時，身體沒有停在窄平台上，直接掉到地面：
  - 落點離你整串的終點只有 0.2 m；
  - 但 DropDown 的落地檢查只認「link 終點下方 1.5 m 以內」，他低了 3 m，被判定落地無效（`landingInvalid`）；
  - 失敗處理先試「移到最近的一端」沒成功，接著把他**傳送回橋上的起跳點**；
  - 之後他只能走一般 NavMesh 追你，繞了 56–62 m 的遠路。

**執行完仍回頭找入口**
- 3330–3341 秒同樣的地方，兩名隊友又直接掉到地面（離終點 0.6–0.8 m）：
  - Chris 又是落地無效；Ghost 的落地一直沒被判定為穩定，超過時間上限；兩人都被移到 link 終點正下方的地面。
- 接著軌跡跟隨認為「下一步是 WalkThrough #258」，要他們沿著你的軌跡走回那一步的入口：
  - 那個入口在他們頭上 3 m（平台上）；
  - 兩人對著牆走不動（headOn 148／157），Chris 被放回一般跟隨，Ghost 被傳送。
- 這就是你看到的「執行完還回頭找入口」：其實他們已經站在整串的終點，中間兩步早就不需要了。

**這版做了什麼**（決策在 pure policy：`DropPolicy.LowerLandingAccepted`、`TrailPolicy.ChainLandedAt`、`GeneralBotPolicy.InRange`／`BotLimit`／`LeakScanRange`；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **DropDown 掉到更下面的地板也算成功**，條件二選一：
  - 落點就在你同一串路線後面某一步的終點（1.5 m、高低差 1 m 以內）；
  - 或落點在一般 NavMesh 上、在落地走廊內，而且比 link 終點低不超過 5 m。
  - 只有身體已經落地、而且低於原本的落地範圍時才會檢查；原本的落地規則完全不變。
  - 其他情況（掉到走廊外、掉得太深、不在 NavMesh 上）仍然是落地無效。
- **已經站在串接後段的終點，就跳過中間步驟：**
  - 每次完成一步後，先檢查身體是不是已經在同一串後面某一步的終點；
  - 是的話，軌跡游標直接移到那一步之後，不再回頭補中間的步驟（記錄 `v2.trail.landedAhead`）。
- **一般 Bot 整張地圖：** F12 `07c`（預設 0 = 整張地圖）、`07d`（預設 40 隻）；`v2.general.summary` 會記錄目前的範圍、是否整張地圖、上限。
- **紀錄：** `v2.agent.result` 新增 `landing`（`lowerFloor` 表示落在下方地板）；`v2.agent.summary` 新增 `dropsLandedBelow`。
- **分析報告：** 新增 RC173e 一節：
  - 落在下方地板的次數；
  - DropDown 落地無效、DropDown 傳送的次數（目標 0）；
  - 跳過中間步驟的次數；
  - 往上走回入口（高於身體 1.5 m）的次數（目標 0）；
  - 一般 Bot 的範圍、上限、合格數，以及因為太遠被排除的數量。

**離線驗證**
- RC169 QA 新增第 51 節，共 1282 項全過，涵蓋：
  - 用這局的實際座標模擬：掉到地面以前是落地無效，現在算成功；正常落在平台上仍照舊；落在走廊外仍然無效；
  - 「下方地板」規則的每一個條件（5 m、走廊、NavMesh、數值異常）；
  - 用這局兩串的實際座標：Chris 兩次、Ghost 一次的落點都對到最後一步；在平台上只對到 WT；別的串接、沒有串接編號都不會被跳過；
  - 整張地圖：範圍 0 不限距離、設定的範圍仍然有效、休眠 Bot 仍排除、上限 8–64、漏網掃描範圍；
  - 模擬 Customs 23 隻 AI：以前只有 4 隻能用 link，現在 23 隻；
  - 程式碼位置、版本字串；`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 265 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5153 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173d → RC173e（RC169 測試共 26 行、`Test-Ingress.ps1` 共 4 處）；
  - 一般 Bot 的範圍改成參數（RC169 測試共 20 行，原本的 150 m／16 隻保留為 `LegacyRangeMetres`／`LegacyMaxBots`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173e1-SPT416`（RC173e 本身無法啟動，請用 RC173e1）。
2. F12 的 `07c` 應該是 0、`07d` 應該是 40（舊設定檔沒有這兩項，會自動用預設值）。
3. 照常帶 PIT 隊友玩 Customs，走幾次橋邊那串 DropDown → WT → DropDown，也走雙木板。
4. 驗收（分析報告 RC173e 一節）：
   - 「落在下方地板」有數字；DropDown 落地無效、DropDown 傳送都是 0；
   - 隊友跳下後不再被傳回橋上、不再回頭找入口；「往上走回入口」為 0；
   - 一般 Bot 一行顯示 `whole map True`，「far」接近 0，合格數接近 AI 總數。

## RC173d：PIT 隊友會走雙木板、跟隨時不再被巡邏狀態急停（分析 `20261118-230254-395-bigmap-g2`）

**這局一般 Bot 有沒有看到、使用 link？有。**
- 開局就找到所有掛勾：SAIN 4.5.1、ORBIT 3.1.1，一般 Bot 已就緒；07b（戰鬥中使用 link）這局是開的。
- ORBIT 替一般 Bot 排了 35 個路徑工作，全部配對成功、都拿到 link。
- 421.8 秒，一隻 Scav 在自己的路線上遇到 #154 Vault，第 1 次就翻過去：
  - 只花 2.4 秒，朝向誤差 0 度；
  - RC173c 的轉向守衛有效：這局拒絕了 178 次其他模組的轉向寫入。
- 「接手 9 次、開始 1 次」不是失敗：
  - 「接手」是指在 Bot 規劃的路線上找到一個 link；Bot 實際走到那裡，BT 才會開始翻越。
  - 另外 8 次在走到之前，Bot 就改了路線（戰鬥中重新規劃、ORBIT 換路）。
- 大部分時間合格的一般 Bot 很少，主要是「超過 150 m」（約 20 隻 AI 中有 11–19 隻）。

**PIT 隊友不走雙木板 WT（兩個方向都繞遠路）的原因**
- 那座雙木板是一段斜坡：上去是 #198（成功 181 次），下來是 #199（成功 128 次）。
  - 水平長 6.8 m，高低差 3.5 m（下來 3.6 m）。
- Walk 類 link 的跨度檢查原本只允許高低差 3 m，所以這兩條從來沒有發布（`spanImplausible`）。
- 隊友的軌跡跟隨也用同一條規則：
  - 635、726、755 秒你走過木板時，這一步被判定不能走（legacy 266／267）；
  - 隊友改走一般 NavMesh 追你，繞了 46–59 m 的遠路。
- 這段追趕的目標是木板的另一端，所以你回頭時隊友仍往舊目標跑，看起來更慢、更怪。

**跟隨時抖動、明明在 Sprint 卻很慢**
- 這局隊友在 Sprint 狀態時，速度中位數只有 3.9 m/s，上一局 Customs 是 5.2 m/s。
- 減速（brake）共 212 次，可以確認的原因有兩個：
  1. **EFT 的巡邏狀態急停：**
     - EFT 的 `PatrollingData.Status` 切換到「停留」時會呼叫 `BotOwner.StopMove`；
     - 打完仗後，PIT 的和平狀態處理每 1.5–2 秒就切換一次，所以正在追你的隊友一直被急停；
     - 這局造成 28 次減速（上一局 16 次），726–742 秒那段最明顯。
  2. **木板繞路：** 上一點的遠路追趕。
- 還有一種減速找不到原因：
  - 例如 255–268 秒，兩名隊友在 Sprint 狀態下只以 0.3–0.9 m/s 前進了 12 秒；
  - 這段時間沒有任何停止指令，BT 也沒有寫入。
  - 紀錄裡沒有足夠資訊判斷（可能是舉槍瞄準、被擋住或撞到別人），所以這版在每次減速時多記錄身體狀態，下一局就能判斷。
- 已排除的可能：
  - 路徑重設的頻率：三局相同，約一半的快照目的地有變；
  - EFT 的「起步減速」：程式碼存在，但從來沒有被啟用。

**這版做了什麼**（決策在 pure policy：`PublishPolicy.WalkRampPlausible`、`PatrolStopPolicy`；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **走得上去的斜坡可以超過 3 m：**
  - Walk 類的高低差在 3 m 以內時，規則和以前完全一樣；
  - 超過 3 m 時，最多 6 m，而且坡度不能超過每公尺升 0.75 m（約 37 度）；
  - 發布檢查和隊友軌跡跟隨使用同一條規則，所以 #198／#199 這次會發布，隊友也會跟著你走木板。
  - Drop、Vault／Climb、Jump 的規則完全不變。
- **巡邏狀態急停守衛：**
  - 掛在 EFT 自己的 `PatrollingData.Status` setter 與 `BotOwner.StopMove`；
  - 不用 PIT、SAIN、ORBIT 的名稱或版本，PIT 更新後照樣有效；
  - 只有在以下條件全部成立時，才拒絕這個停止：
    - 是 Core v2 的 PIT 隊友；
    - 不在戰鬥中，也沒有被 hold（治療、PIT 指令）；
    - 有路徑，而且正在跑（≥ 1 m/s）；
    - 你在 5 m 以外，而且也在移動。
  - 其他所有停止都照常；不在巡邏狀態切換中時只做一次計數檢查；任何例外都放行。
- **減速時記錄身體狀態：** `motion.stall` 新增 `body`，包含：
  - 是否在舉槍瞄準；
  - BotMover 是否被擋住、是否禁止 Sprint；
  - 視線和移動方向的夾角；
  - 最近的另一個身體有多遠。
- **紀錄：** `v2.pit.summary` 新增 `patrolStops`（安裝狀態、拒絕次數、放行次數）。
- **分析報告：** 新增 RC173d 一節，包含：
  - 高低差超過 3 m 的 Walk link 有沒有發布；
  - 軌跡被拒絕（`spanImplausible`）的次數；
  - 巡邏狀態急停的拒絕次數，以及由它造成的減速次數；
  - 減速時的身體狀態；
  - 隊友 Sprint 速度的中位數。

**離線驗證**
- RC169 QA 新增第 50 節，共 1268 項全過，涵蓋：
  - 雙木板的兩個方向都算可走；
  - 3 m 以內的 Walk 跨度，以及所有 Drop／Vault／Climb／Jump 跨度，判定和 RC173c 完全一致；
  - 太陡、超過 6 m、超過 15 m 的斜坡仍然拒絕；
  - 巡邏狀態急停規則的每一個放行條件；
  - 模擬 10 秒跟跑：有守衛時跑 50 m；沒有守衛時每 1.75 秒被停一次，只跑約 36 m；
  - 掛勾點沒有 PIT／SAIN／ORBIT 名稱或版本；
  - 版本字串；`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 265 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5139 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC173c → RC173d（RC169 測試共 25 行、`Test-Ingress.ps1` 共 4 處）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173d-SPT416`。
2. 照常帶 PIT 隊友玩 Customs，在雙木板上下各走幾次，也打一兩場仗後繼續跑。
3. 驗收（分析報告 RC173d 一節）：
   - `#198`、`#199` 顯示 published；軌跡被拒絕（`spanImplausible`）為 0；
   - 隊友跟著你上下雙木板，不再繞遠路；
   - `patrolStops.refused` 有數字，「巡邏狀態急停造成的減速」接近 0；
   - 隊友 Sprint 速度的中位數回到 5 m/s 左右；
   - 如果還有減速，看報告「減速時的身體狀態」那一行，找出是哪一種原因。

## RC173c：一般 Bot 翻越時不再被 ORBIT 轉頭、記錄一般 Bot 為何不合格（分析 `20261118-214712-701-bigmap-g2`）

**這局一般 Bot 有沒有看到、使用 link？有，第一次成功。**
- 開局就找到所有掛勾：SAIN（move 1、look 1）、ORBIT（move 1、route 1），一般 Bot 已就緒。
- ORBIT 替一般 Bot 排了 7 個路徑工作，7 個都配對成功、都拿到 link。
- 950–961 秒，一隻由 ORBIT 帶的 Scav 在自己的路線上遇到 #117 Vault（欄杆）：BT 接手，第 3 次嘗試翻過去。
  - 交還時把 ORBIT 的轉角往後推，0.013 秒後 ORBIT 就接著走了；
  - 沒有傳送、沒有受困、沒有 leak，`disableAllLinksForRaid` 為 0。
- **用得少的原因：**
  - 開局約 4 分鐘有 3–6 隻合格的一般 Bot，但全部在戰鬥中。「07b 一般 Bot 戰鬥中使用 link」預設關閉，所以它們看不到 link。
  - 之後約 8 分鐘（441–861 秒）一隻合格的都沒有，但 RC173b 的紀錄說不出原因（可能死了、離你超過 150 m，或被 ORBIT 休眠）。這版補上。
- **前兩次翻越失敗的原因：**
  - 兩次助跑都卡在朝向：分別被擋 64、66 幀，朝向誤差最大 179.8 度。
  - 查 ORBIT 3.1.1：`LookSystem.Update` 每幀用 540 度／秒，把每隻 Bot 的視線轉向 ORBIT 自己路線前方 1.5 m 的點。
  - 這個轉向系統不在 RC173 暫停的移動更新裡，所以 BT 轉身時 ORBIT 一直把頭轉回去。
- **PIT 隊友：** 沒有傳送，看門狗 6 次都是第一階段、`nothingHeld`，很快就恢復。
  - 分析報告裡「Ghost 296–337 秒走錯方向／停住」其實是打完仗在治療（PIT 的 medical hold）；
  - 「Chris 207–221 秒停住」是在戰鬥中；
  - 這兩段都是分析器誤判，這版已修正。

**這版做了什麼**（決策在 pure policy：`LookGuardPolicy`、`GeneralBotPolicy.Rejection`；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **轉向守衛（Look guard）：**
  - 在 EFT 的 `BotSteering` 轉向入口加上 Harmony prefix（Priority.First）：`LookToDirection`、`LookToPoint`、`LookToMovingDirection`、`LookToPathDestPoint`，每個都包含一參數與兩參數版本，共 8 個。
  - BT 握著一般 Bot 的身體時（Approach 到 Exit／Recover），只有 BT 自己的轉向寫得進去；ORBIT、SAIN、EFT 原生層的轉向寫入都被拒絕。
  - 不看是誰寫的，也不比對 SAIN／ORBIT 的名稱或版本，ORBIT 更新後照樣有效。
  - 沒有任何 Agent 時只做一次計數檢查；任何例外都讓原本的寫入照常執行。
  - 只套用在一般 Bot：PIT 隊友與測試 Bot 的行為不變。
- **一般 Bot 為何不合格：** `v2.general.summary` 新增 `candidates`。
  - 包含：AI 數、選中數、超出最近 16 隻的數量，以及其他 Bot 不合格的原因統計；
  - 原因分為：死亡、PIT 隊友、測試 Bot、感染者、非作用中、ORBIT 休眠、超過 150 m；
  - 合格條件和 RC173 完全相同（離線驗證 256 種組合）。
- **紀錄：** Agent 摘要與 `v2.general.summary` 新增 `lookGuard`：拒絕次數，以及抽樣得到的寫入來源組件。
- **分析報告：**
  - 「超過 8 秒停住或走錯方向」把 PIT 的 medical、command、combat hold（以及結束後 2 秒）算進豁免，和遊戲內看門狗一致；這局因此從 3 段變成 0 段。
  - 新增 RC173c 一節：轉向守衛、Vault／Climb 卡在朝向的次數、候選原因。

**怎麼讓一般 Bot 更常用 link**
- 想讓戰鬥中的 Scav／PMC 也翻過來追你，把 F12「07b 一般 Bot 戰鬥中使用 link」打開。這局開局 4 分鐘的一般 Bot 全在戰鬥中。
- 一般 Bot 只在你 150 m 內、最近的 16 隻中挑選。ORBIT 休眠的 Bot 不算。

**離線驗證**
- RC169 QA 新增第 49 節，共 1255 項全過，涵蓋：
  - 轉向守衛規則；
  - 模擬 60 fps、1.5 秒的助跑：有守衛時，身體對準 link，誤差小於 1 度；沒有守衛時，ORBIT 的路線轉向讓身體一直偏離 link，誤差大於 20 度；
  - 每種不合格原因；`Candidate` 和 RC173 完全一致（256 種組合）；
  - 守衛的 8 個掛勾點：沒有 SAIN／ORBIT 名稱或版本，BT 自己的 Face 能通過，只保護一般 Bot，有例外時放行；
  - 版本字串；`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 265 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5126 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC173b → RC173c（RC169 測試共 24 行、`Test-Ingress.ps1` 共 2 處）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC173c-SPT416`，以及 `mover adapters: ... ORBIT active (move 1, route 1), general bots ready`。
2. 07 設 `AllNonPit`，建議這局把 07b 打開，照常帶 PIT 隊友玩 Customs。
3. 驗收（分析報告 RC173b、RC173c 兩節）：
   - 一般 Bot 的 Vault／Climb 沒有「卡在朝向」（`runInStalled:heading`），大多第 1 次就翻過；
   - `lookGuard.refused` 有數字，來源列出 ORBIT；
   - `candidates` 能說明為何有時一隻合格的一般 Bot 都沒有；
   - 一般 Bot 沒有傳送；`disableAllLinksForRaid` 為 0。

## RC173b：ORBIT 帶的一般 Bot 也看得到捷徑、一般 Bot 也會蹲姿通過（分析 `20261118-200545-395-Interchange-g2`、`20261118-201457-724-bigmap-g5`）

**你問的兩件事**

- **第二局（Customs，07 = `AllNonPit`）一般 Bot 有沒有看到或使用 link？沒有。**
  - 本局 88 條 link 都有發布，F12 範圍確實是 `AllNonPit`。
  - 但整局沒有任何一般 Bot 的 Agent 事件：沒有接手，也沒有穿越。
  - 原因：RC173 只在 Bot 自己呼叫 `BotOwner.GoToPoint` 時讓它看到 link，ORBIT 卻不走這條路。ORBIT 先排一個路徑工作（`MovementSystem.ScheduleMoveJob` → `NavJobExecutor.Submit(起點, 目的地)`），幾幀後才用 `NavMesh.CalculatePath` 算路，再沿自己的 `Movement.Path`／`CurrentCorner` 直接推 Bot 的身體。
  - 所以這些查詢一律被 BT 剝掉 link，一般 Bot 照原本的 NavMesh 走，完全沒機會用捷徑。SAIN 戰鬥中自己算的路線也一樣。
  - 這局看不出來，是因為 RC173 的紀錄有兩個缺口（這版都補上了）：
    - Agent 摘要只在有穿越時才寫；
    - 掛勾事件在開局第一幀寫入，那時本局的紀錄檔還沒開。
- **哪一版的 Bot 能蹲姿通過？正式版有這功能。**
  - 從 RC171h 起，Core v2 測試 Bot 會蹲著走 Crouch link；RC172b 起，切到 Core v2 的 PIT 隊友也會。
  - 第一局 Interchange 有 3 條 Crouch link：15 次穿越中 14 次是蹲著走完的，15 次結束後全部站回來（還原 15/15）。姿勢守衛擋下 PIT Fireteam 35 次站起來的寫入。
  - 舊版（legacy）隊友從 RC171i 起，蹲姿也由同一個守衛保住。
  - 只有 RC173 新增的「一般 Bot」暫時看不到 Crouch link（area 26），因為當時 SAIN／ORBIT 的姿勢寫入還沒確認。這版開放了，理由見下面。

**這版做了什麼**（決策都在 pure policy：`OrbitRoutePolicy`、`GeneralBotPolicy`；`FollowerTraversalTestRuntime` 沒有功能邏輯）

- **ORBIT 自己的路線也看得到 link（以形狀尋找掛勾，不寫死版本）：**
  1. **排程掛勾**：找 ORBIT 裡同時符合下列條件的方法，記下「哪隻一般 Bot 要去哪個目的地、從哪裡出發」。
     - 方法所在型別的名稱含 Move；
     - 實例方法；
     - 名稱是 Schedule…Job，或同時含 Move 和 Job；
     - 有一個 Vector3 目的地參數；
     - 有一個參數能找到 Bot。
  2. **算路時配對**：ORBIT 稍後呼叫 `NavMesh.CalculatePath` 時，如果目的地完全相同、起點離那隻 Bot 3 m 內，這一次查詢就給那隻 Bot 自己的 link 範圍。規則和它自己的 GoToPoint 一樣：不在戰鬥中、沒有 leak 冷卻、不在隔離區附近、掛勾都在。其他 ORBIT 查詢照樣看不到 link。
  3. **讀取 ORBIT 的路線**：從 ORBIT 每隻 Bot 的移動更新取得 Agent 物件，再找出它的路線狀態。找法是看形狀：一個欄位的型別裡有 `Vector3[]` 和名稱含 Corner 的 int。BT 的 Agent 在這條路線上找到 link 就接手穿越。
  4. **交還**：把 ORBIT 的目前轉角推到 link 落點之後（`startIndex + 2`，和 BotMover 相同）。ORBIT 在穿越期間重新規劃過的話，就交給 ORBIT 自己繼續，不呼叫 BotMover。
  - 不比對任何方法名稱字串、欄位名稱、參數名稱或版本號。ORBIT 更新後，只要這些形狀還在就照常運作。
  - 找不到時，ORBIT 的路線照舊走一般 NavMesh，不會出錯，`v2.adapter.hooks` 會寫出 `route 0`。
- **一般 Bot 開放蹲姿 link：** 移除 RC173 對一般 Bot 隱藏 area 26 的規則，安全保護沿用現有的機制：
  - BT 握著身體時，姿勢守衛拒絕 `BotOwner`／`BotMover` 的 `SetPose`；
  - SAIN 的移動寫入和 ORBIT 的移動更新本來就暫停；
  - 只要有一次蹲姿掉了，整局的 Crouch link 自動隱藏（`CrouchHidden`），姿勢守衛沒裝好也一樣隱藏。
- **紀錄：**
  - 新事件 `v2.general.summary`：`AllNonPit` 下每 60 秒一行，沒有穿越也寫。內容有：
    - 一般 Bot 合格數；
    - 誰在帶它們：ORBIT 路線、BotMover，或其他（SAIN 自己移動、站著、戰鬥）；
    - 戰鬥中幾隻、此刻看得到 link 的幾隻；
    - ORBIT 路徑工作的記錄、配對、給 link 與過期次數；
    - 一般 Agent 的接手、開始、完成、失敗次數。
  - `v2.adapter.hooks` 在每局開始時再寫一次，紀錄檔裡一定有；新增 ORBIT `route` 掛勾數。
  - `AllNonPit` 下，Agent 摘要沒有穿越也會寫；新增 `orbitRouteTakeovers`，`moverAdapters.orbitRoutes` 記錄轉角推進與失敗次數。
  - `link.publish` 的 log 文字改成正確說明誰看得到 link（舊的「visible to F12 test bots only」已過時）。
- **分析報告：** 新增 RC173b 一節，列出掛勾、每分鐘摘要、ORBIT 路線的配對與交還、蹲姿統計。

**這版沒處理、要再觀察的**
- **ORBIT 的「風格化行進」（styled travel）：** ORBIT 對 20 m 以上的路線會另外規劃。它會把原本路線的一段換成自己的走法，被換掉的那段如果剛好包含 link，那次就不會走捷徑，也不會出錯。下一局看 `jobsGivenLinks` 和 `orbitRouteTakeovers` 的比例就知道影響多大。
- **離開名單的 Bot：** 一般 Bot 離開 150 m／最近 16 隻的名單時，如果手上還拿著含 link 的 ORBIT 路線，BT 不會接手。它會卡住，靠 ORBIT 自己脫困；那時離玩家很遠，物理 leak 偵測也只冷卻那隻 Bot。
- **SAIN 戰鬥中自己算的路線**還是看不到 link，移到 RC173c。
- **第二局：Ghost 被看門狗傳送兩次**（858 s、875 s，`wrongDirection`）。這是 PIT 跟隨的看門狗，和一般 Bot 無關，下一版再查。
- **第一局：蹲到位的時間** p90 是 1.84 s，目標是 1.0 s；可以用，但偏慢。

**離線驗證**
- RC169 QA 新增第 48 節，共 1245 項全過，涵蓋：
  - 排程掛勾的形狀：現在的名稱、改名後的型別和方法都比對得到；工作迴圈、靜態方法、非移動型別、其他移動方法都不算；
  - 路線狀態用形狀找；
  - 查詢配對：目的地差 1 mm 或起點超過 3 m 都不算；
  - 模擬 11 個 ORBIT 查詢（6 隻一般 Bot、4 隻其他 Bot、1 個同目的地但在 40 m 外）：只有那 6 隻各配對一次；
  - 工作過期、ORBIT 驅動判定、交還轉角的推進與夾限；
  - 原始碼沒有版本號，也沒有方法、欄位、參數名稱字串；掛勾不會把例外丟給 ORBIT；
  - 接線位置：`NavQueryObserver`、`AgentRoute` 五個讀取點與 `AgentTrail`；
  - 一般 Bot 的蹲姿規則；只有一般 Bot 使用 ORBIT 路線；版本字串；`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 262 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5113 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC173 → RC173b，共 14 處；
  - RC173「一般 Bot 看不到蹲姿 link」改成「一般 Bot 看得到蹲姿 link」。

**測試方式**
1. `LogOutput.log` 應出現：
   - `Bot Traversal 1.0.1 loaded: V2-RC173b-SPT416`；
   - 進入 raid 後的 `[BT][CoreV2] mover adapters: SAIN active (move 1, look 1), ORBIT active (move 1, route 1), general bots ready`。
2. 一局 Customs（或任何有學習 link 的地圖），F12「07 Core v2 範圍」設 `AllNonPit`，07b 保持關閉，照常帶 PIT 隊友（Core v2 只在有 PIT 隊友的 raid 運作）。
   - 在有 link 的箱子、車頂附近觀察 Scav／PMC 是否沿 link 翻越或蹲著鑽過。
3. 驗收（分析報告 RC173b 一節）：
   - `v2.general.summary` 每分鐘一行；
   - `drivers` 裡 ORBIT route 有數字（代表 ORBIT 在帶這些 Bot）；
   - `jobsGivenLinks` 大於 0；
   - `takeovers`／`crossed` 有數字；
   - 一般 Bot 沒有傳送；
   - `disableAllLinksForRaid` 為 0；
   - 蹲姿 `lost` 為 0、`crouchHidden` 為 False。
4. 一般 Bot 走 link 時如果卡住或走錯，記下時間，分析報告的 `v2.stranded`、`cornerAdvanceMisses` 可以對照。

## RC173：一般 Bot 也會用捷徑、SAIN／ORBIT 轉接器（分析 `20261118-184301-684-Interchange-g2`）

**上一局（RC172c6）的結果**
- 跟隨 KPI 良好；leak 0；同位置 link 共用隊伍 5 次，同時放行 0 次。
- 讓位 1 次。分析報告裡 265.7 秒那次「遠的先走」是分析器誤判：它用的是放行當下的距離。這版改成內插放行到穿越之間的距離，重跑這局結果是 0。
- 剩下一個實際問題（併入這版修正）：283 秒，箱型車車頂。
  - Chris 從跟隨中直接衝刺跑向 Jump #20。
  - Ghost 在同一條隊伍（#3／#20 共用）排第一、原地等候，但衝刺沒關，身體滑到 #20 的準備點上，正好擋在 Chris 的助跑線。
  - Chris 的助跑卡住（leadInStalled），5 秒後被仲裁器傳送。

**這版做了什麼**（決策都在 pure policy：`GeneralBotPolicy`、`MoverAdapterPolicy`、`WaitSpotPolicy.InLeadInLane`；`FollowerTraversalTestRuntime` 沒有功能邏輯）

- **F12「07 Core v2 範圍」新增 `AllNonPit`（所有非 PIT 的 Bot）。** 預設仍是 `TestBotsOnly`，要手動切換。
  - **哪些 Bot 算「一般 Bot」：** 不是 PIT 隊友、不是 F12 測試 Bot、活著且在作用中、不是感染者、沒有被 ORBIT 休眠，離你 150 m 內，取最近的 16 隻。每秒重新挑一次；正在穿越的 Bot 會留到穿越完成。
  - **怎麼用捷徑：** 一般 Bot 自己呼叫 GoToPoint 時（EFT 原生、QuestingBots、LootingBots、ORBIT 的原生移動）看得到 link，和 RC172b2 PIT 隊友戰鬥中的做法相同。它的 Agent 在路線上找到 link 就接手穿越，再交還。
  - **SAIN、ORBIT 自己算的路線不會看到 link**，這些 Bot 照原本的方式移動。
  - **戰鬥中預設不使用：** 新的 F12「07b 一般 Bot 戰鬥中使用 link」預設關閉；打開後，有敵人的 Bot 的 GoToPoint 也看得到 link。
  - **一般 Bot 看不到蹲姿 link（area 26）：** SAIN／ORBIT 的姿勢寫入還沒驗證。
  - **一般 Bot 絕不傳送：** 失敗時放開讓它自己走，並寫入 `v2.stranded`。這條 link 本局對 30 m 內規劃路線的一般 Bot 隔離，Agent 也不再接手它。
  - **一般 Bot 的 leak 只影響它自己：** 它的 link 冷卻 60 秒，整局的 link 照常開著（`link.leak` 的 action 是 `generalBotCooled`）。
  - **效能：** 閒置的一般 Agent 每 0.1 秒檢查一次路線，不是每幀。
- **SAIN／ORBIT 轉接器（不寫死版本）：**
  - 在你的要求下，掛勾點和 PIT Fireteam 一樣不綁定版本。開局第一幀用「形狀」找方法：
    - 方法所在型別的名稱含 Move；
    - 方法名稱是已知的名字，或由相同的字組成（SetTarget…Move…Direction、Update…Movement）；
    - SAIN 的方法要有一個 Vector3 方向參數；
    - 有一個參數能找到 Bot：本身就是 BotOwner，或是一個帶有 BotOwner 欄位或屬性的物件。
  - 不看參數名稱、不看組件版本。SAIN 或 ORBIT 更新後，只要這些形狀還在就照常運作。
  - 目前找到的掛勾：SAIN `PlayerMovementController.SetTargetMoveDirection`／`SetTargetLookDirection`，ORBIT `MovementSystem.UpdateMovement`。
  - BT 握著某隻 Bot 的身體時（Approach 到 Rejoin），只略過那隻 Bot 的 SAIN 移動與轉向寫入、ORBIT 每隻 Bot 的移動更新。任何例外都讓原本的寫入照常執行。
  - **安全閥：** 只要有安裝 SAIN 或 ORBIT，但它的暫停掛勾找不到，就沒有任何一般 Bot 看得到 link，BT 不會跟那個模組搶身體。這種情況寫入 log 與 `v2.adapter.hooks`。
  - `adapter.status` 改成真實狀態：
    - SAIN／ORBIT 為 active／hookNotFound／notInstalled，並列出掛勾數與略過次數；
    - 原生 BotMover 會標示是否啟用；
    - QuestingBots、LootingBots 為 viaNativeBotMover，離線 stub 驗證排在 RC173b。
- **上一局問題的修正（等候的 Bot 讓開別人的助跑線）：**
  - 等候中的 Bot 每次 tick 都檢查自己是不是站在同一條隊伍裡另一條正被穿越的 link 的助跑道上（`WaitSpotPolicy.InLeadInLane`：準備點前 2 m 到落點、軸線兩側 0.8 m、任一端的高度）。是的話就重新規劃等候位置並走出去。
  - 原地等候時一定關掉衝刺，不會再滑出去。
- **紀錄：**
  - 摘要新增 `general`（合格數、尖峰、GoToPoint 範圍次數、leak、受困、隔離、閒置略過）與 `moverAdapters`（略過的 SAIN／ORBIT 寫入）。
  - `admission` 新增 `waitsOutOfOtherLane`、`waitSprintReleases`。
  - 新事件 `v2.stranded`、`v2.adapter.hooks`。
- **分析報告：**
  - 新增 RC173 一節：掛勾狀態、一般 Bot 統計、leak 的處理方式、受困、等候讓開助跑線的次數。
  - RC172c6 一節改用內插距離。

**還沒做（移到 RC173b）：** 公開 `TraversalApi` 與 `docs/Api-ForModAuthors.md`；QB／LB 離線 stub 驗證；完整 `AgentScheduler` 分級更新；SAIN／ORBIT 姿勢驗證與 `IsPostureHeld`；SAIN 戰鬥移動（它自己算的路線）使用 link。

**離線驗證**
- RC169 QA 新增第 47 節，共 1224 項全過，涵蓋：
  - 範圍選擇；一般 Bot 的資格；link 可見條件；掛勾缺失時全部關閉；
  - 不傳送、受困隔離；閒置節流；
  - 掛勾形狀比對：目前的名字、改名後的型別和較長的方法名稱都比對得到；靜態方法、沒有方向參數、找不到 Bot 的都不算；
  - 轉接器程式碼沒有任何版本字串、不依賴參數名稱；
  - 用 283 秒的實際座標驗證 `InLeadInLane`；`CrossingHolder`；
  - 接線位置、版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 259 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5089 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC172c6 → RC173；
  - link 可見條件多了一般 Bot；
  - leak 的 action 多了 `generalBotCooled`；
  - `PitOwnPathScope` 也替一般 Bot 開範圍；
  - `IsPitFollower` 呼叫點多了 `GeneralBots.cs`；
  - RC168 的範圍列舉多了 `AllNonPit`。

**測試方式**
1. `LogOutput.log` 應出現：
   - `Bot Traversal 1.0.1 loaded: V2-RC173-SPT416`；
   - 進入 raid 後的 `[BT][CoreV2] mover adapters: SAIN active (move 1, look 1), ORBIT active (move 1), general bots ready`。
2. 第一局先維持 `TestBotsOnly`，照常帶 PIT 隊友玩一局 Interchange，確認車頂排隊不再擋助跑線。分析報告 RC173 一節的 `waitsOutOfOtherLane`、`waitSprintReleases` 有數字，`leadInStalled` 沒有出現。
3. 第二局把 F12「07 Core v2 範圍」改成 `AllNonPit`，07b 保持關閉，照常帶 PIT 隊友（Core v2 只在有 PIT 隊友的 raid 運作）。在箱型車、箱子附近觀察 Scav／PMC 是否沿 link 翻越。
4. 驗收（分析報告 RC173 一節）：
   - `driversReady` 為 True；
   - `disableAllLinksForRaid` 為 0；
   - 一般 Bot 沒有傳送；
   - `v2.stranded` 有的話列出來看是哪條 link；
   - 遊戲 FPS 沒有明顯下降。

## RC172c6：離入口近的先走（分析 `20261118-174819-960-Interchange-g2`；RC172 系列最後一次調整，接著進 RC173）

**RC172c5 有效的部分**
- 車頂 Jump #20／Climb #3 共用一條隊伍 7 次；同位置 link 在別隻還在穿越時被放行：0（上次 2 次）。
- 傳送後 5 秒內的 leak：0；runInStalled：0。
- 等候後起跑的朝向中位數 2.8°（上次 17.1°）。

**這次看到的問題與原因**（使用者回報：車頂有時執行的 Bot 被前面的 Bot 擋住，應該是離入口近的先走）
- 424.7 秒，箱型車車頂 Climb #3：
  - Ghost 在離準備點 2.46 m 時先拿到放行（plannedNear），開始走過去。
  - 0.1 秒後 Chris_Redfield 到了，只離準備點 0.92 m，但放行已經給了 Ghost，Chris 只能排第一個、原地等候——正好站在 Ghost 要走的路上。
  - Ghost 被 Chris 的身體擋住，4.5 秒後 approachTimeout，仲裁器把 Ghost 傳送上車頂；Chris 接著 queueTimeout。損失約 10 秒。
  - 原因：放行一給出就固定給那一隻，即使牠還在走過來、而另一隻已經站在入口前面。RC172b3 的「近的先排」只用在還在排隊的 Bot 之間。

**這版做了什麼**（決策在 pure policy `PortalAdmissionPolicy.YieldsGrant`；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **還沒開始執行的放行，讓給離入口更近的 Bot：**
  - 拿到放行、但還在走向準備點（還沒進入 Execute）的 Bot，遇到排隊中、離準備點比牠近 0.5 m 以上的 Bot，就把放行讓出去，自己回到隊伍等候（`v2.agent.yield`，不算失敗）。
  - 已經開始執行（進入 Execute 或身體已經在回報穿越位置）的不會被搶走。
  - 因為讓位而拿到的放行不會再被搶回去（不會兩隻來回讓）。
- **紀錄：** 摘要 `admission` 新增 `grantsYielded`、`approachesYielded`。
- **分析報告：** 新增 RC172c6 一節：讓出的放行次數、「近的在等、遠的先走」次數、這種情況後遠的那隻 approach 失敗的次數（這局 1 次，就是 424.8 秒那次）。

**離線驗證**
- RC169 QA 新增第 46 節，共 1205 項全過，涵蓋：
  - `YieldsGrant` 邊界（0.5 m、已開始、因讓位得到、NaN）；
  - 用 `PortalAdmission` 重演 424.7 秒：Chris（0.92 m）拿到放行、Ghost（2.46 m）收到一次讓位通知並等候、搶不回來；Ghost 已開始執行時 Chris 照舊等；
  - 狀態機：讓位的 Approach 進 Queue（"yielded"，不是失敗）；
  - 程式位置、版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 256 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5067 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC172c5 → RC172c6（RC169 十一項、Test-Ingress 兩項）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172c6-SPT416`。
2. 正常玩一局 Interchange，帶 2 隻 PIT 隊友經過箱型車車頂和箱子鏈即可（不需要特別重複）。
3. 驗收（分析報告 RC172c6 一節）：「近的在等、遠的先走」0、之後 approach 失敗 0；肉眼：靠近入口的那隻先爬，另一隻在後面等。
4. 之後直接進 RC173（SAIN、ORBIT 轉接器）；這裡如果還有小問題，記下來併入 RC173 一起處理。

## RC172c5：同一個位置的 link 共用一條隊伍、不在別人的起跑線上等候（分析 `20261118-115843-626-Interchange-g2`）

**RC172c4 有效的部分**
- Approach／走去等候點時關掉 Sprint：57 次 crossing 中有 8 次在路上關過 Sprint（摘要累計 527 次關閉）。
- Vault／Climb 開始時還在 Sprint：26 次中只剩 1 次（上次 3 次）。
- 等候後起跑的朝向：中位數 17.1°（上次 91° 那種情況不再出現），超過 30° 的 17 次中有 7 次。
- RC172c3 維持：拿掉身後的點 6 次、unsteady 落地 0、Vault 等候中位數 0 秒。

**這次看到的問題與原因**
- **車頂兩個 link 同時放行，最後傳送（244～249 秒）：**
  - 箱型車車頂的 Jump #20 和 Climb #3 其實是同一個通道（起點相距 0.16 m、準備點 0.88 m、落點 0.49 m），只是被發布成兩個 link。
  - 每個 link 各有自己的隊伍：Ghost 走 #20、Chris_Redfield 走 #3，兩隻同時被放行，在同一個位置互相卡住（兩邊都 approachStalled）。
  - 仲裁器把 Ghost 傳送到車頂；傳送讓身體「從 #3 的起點跑到終點」，物理掃描把它當成 #3 的 physical leak，又做了一次 rescue。
- **第一個等候的隊友站在別人的起跑線上（302～321 秒）：**
  - Chris 在 #3 隊伍排第一，原地等候；但它站的位置在準備點往前 1.31 m、偏離中線 0.04 m，正好是正在爬的那隻要助跑的地方。
  - Ghost 的助跑兩次 runInStalled（被擋住），Chris 最後 queueTimeout，損失約 13 秒。
  - RC172b3 讓「第一個」可以原地等（避免走回 3～4 m），但沒有排除站在自己 link 通道裡面的情況。
- 同樣的情況也出現在車頂往下的 DropDown #17 和 #5（準備點 0.42 m、落點 1.42 m）：Ghost 正在跳 #17 時 Chris 被放行到 #5。
- 還沒處理（下一輪看）：#21 Vault 一次最大朝向誤差 179°、412.9 秒後退 1.33 m；#1000026 Climb 後退 0.63 m；363～375 秒 Chris 的 wrongDirection。

**這版做了什麼**（決策都在 pure policy；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **同一個位置的 link 共用一條隊伍**（`PortalAdmissionPolicy.SharesLine`）：
  - 兩個 link 的準備點相距 1.2 m 以內、落點相距 1.5 m 以內、高度差都在 0.5 m 以內，就是同一個通道。
  - 隊伍編號用這組 link 裡最小的 id（`PrivateLinkPublisher.AdmissionLine`）；排隊、放行、回報位置、離開都走這條隊伍。
  - 同一條隊伍裡換成另一個 link（例如從 #20 換到 #3）不會失去原本的位置。
  - 方向相反、在旁邊 1.3 m、不同高度的 link 照舊各自排隊。
- **不在自己 link 的通道裡原地等候**（`WaitSpotPolicy.InOwnRunIn`）：
  - 身體在準備點往前 0.3 m 到落點之間、離中線 0.8 m 以內：不原地等，走去準備點後面的等候點（即使要往回走）。
  - 其他情況照 RC172b3 的規則（第一個在 2.5 m 內原地等）。
- **傳送不算 leak**：Core v2 自己的傳送之後 2 秒內，物理掃描不把「從起點到終點」算成 leak（`LastTeleportAt`）。
- **紀錄：**
  - `v2.agent.queue` 新增 `line`；`v2.agent.waitSpot` 新增 `ownRunIn`。
  - 摘要 `admission` 新增 `sharedLineJoins`、`waitsOutOfRunIn`、`teleportScansExempt`。
- **分析報告：**
  - 新增 RC172c5 一節：共用隊伍的次數、同位置 link 在別隻還在穿越時被放行的次數（這次 2 次）、移出通道的等候、runInStalled／queueTimeout、傳送後 5 秒內的 leak（這次 1 次）。
  - 修正 RC172c4 一節的 `approachSprintReleases` 摘要欄（它在 `continuity` 裡，之前印出 None）。

**離線驗證**
- RC169 QA 新增第 45 節，共 1197 項全過，涵蓋：
  - 車頂 #20／#3 實際座標共用隊伍（兩個方向）；旁邊 1.3 m、落點 1.6 m、高 0.6 m、另一層、反方向都不共用；
  - 用 `PortalAdmission` 模擬：分開的隊伍兩隻同時放行，共用隊伍只放行一隻；
  - Chris 在 #3 通道 1.31 m 處：不原地等；通道邊界（0.3 m、落點、0.8 m 側邊、高度、NaN）；第一個等候點不在通道內；
  - 程式位置（所有排隊／放行／回報都走隊伍編號、傳送後掃描豁免、摘要欄位）、版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 256 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5059 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC172c4 → RC172c5（RC169 十項、Test-Ingress 兩項）；排隊／放行／回報的呼叫字串 `EdgeId`／`portalEdge` → `Line`／`portalLine`，以及原地等候的呼叫多了 `ownRunIn`（RC169 四項）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172c5-SPT416`。
2. 和上次一樣，帶 2 隻 PIT 隊友進 Interchange，**重點走箱型車車頂**（上去、下來各幾次），也走箱子鏈和圍欄 Vault。盡量不用傳送與 F4。
3. 驗收（分析報告 RC172c5 一節）：
   - 同位置 link 在別隻還在穿越時被放行：0；
   - 傳送後 5 秒內的 leak：0；
   - runInStalled、queueTimeout：0（或明顯少於這次的 1／1）；
   - RC172c4 一節維持（Vault／Climb 開始時在 Sprint 0～1、approachStalled 與傳送 0）。
   - 肉眼：兩隻隊友到車子時一隻先爬、另一隻在後面等，不會兩隻擠在同一個位置；等候的那隻不會站在正在爬的那隻前面。

## RC172c4：走向起跑點不再衝過頭、等候時面向 link（分析 `20261118-111031-250-Interchange-g2`）

**RC172c3 有效的部分**
- 回 NavMesh 的路線拿掉身後的點 3 次（箱頂），沒有再看到回頭。
- Vault／Climb 落地 16 次，沒有一次等滿 3 秒（上次車頂 214 幀）；最長 69 幀。
- 圍欄 Vault 等候 1.12 秒（上次 2.0～3.5 秒），提前放行 1 次。
- 朝向：最大誤差中位數 14.4°、動作結束時 5.4°；18 次 Approach 全部面向 link。

**這次看到的問題與原因**
- **箱子 #1000011 衝過頭、最後被傳送：**
  - Chris_Redfield 在離準備點 2.9 m 時交給 Core v2，身體還在 Sprint（BotMover 的 sprint 是 BT 路線帶進來的，`mover.sprinting` 持續 2 秒）。
  - Approach 從來不關 Sprint。Sprint 會讓身體往「正在看的方向」跑，所以它衝過準備點。
  - 衝過頭後目標在身後，RC172c2 的規則讓它面向 link 倒退；但 Sprint 中的倒退輸入還是往前跑，於是往錯的方向跑了 9 m。
  - 連續三次 approachStalled 後，仲裁器把它傳送回準備點（本局唯一一次傳送）。
- **車頂 #3 一次 vaultNoState：**
  - 那次 crossing 開始時身體在 Sprint（本局 Vault／Climb 開始時在 Sprint 的有 3 次，失敗的就是其中一次），EFT 拒絕了 ClimbUp。
  - 原因同上：Approach 沒有關 Sprint，RunIn 才開始關，來不及。
- **等候的那隻起跑時偏 91°：**
  - 等候時看著旁邊的準備點，而不是 link 的方向。輪到它時要先原地轉 90° 左右。
- 不是 BT 的問題：
  - 359 秒玩家傳送 190 m、接著多次按 PIT F4 把隊友傳過來；隊友被放在高處掉下 6 m，PIT 進入 10.6 秒醫療等待。這段被算進「玩家在走、隊友不動」。
  - Jump #1000014 的兩次「後退 1.81／1.55 m」是設計好的站立助跑（1.6 m）。分析報告現在把它另外列出，不算後退。

**這版做了什麼**（都放在 pure policy `FacingPolicy`；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **Approach 與走去等候點時關掉 Sprint**（`ApproachReleasesSprint`）：
  - 剩下 3 m 以內；或移動方向偏離身體正前方超過 60°；或正在面向 link 倒退：關掉 Sprint，用走的。
  - 3 m 以外而且往正前方走，照常可以 Sprint（遠的不會變慢）。
- **等候時面向 link**（`WaitFacesLink`）：
  - 離準備點 2.5 m 以內等候：看 link 的方向（等一下就從這裡起跑）。
  - 更遠的照舊看準備點。
- **紀錄：**
  - `v2.agent.crossing` 新增 `approachSprintReleases`；摘要新增 `approachSprintReleases`。
  - PIT 隊友也會寫 `v2.trail.summary`（以前只有 F12 測試 Bot 會寫，所以 RC172c3 一節的 summary 欄是空的）。
- **分析報告：**
  - 新增 RC172c4 一節：關掉 Sprint 的次數、Vault／Climb 開始時還在 Sprint 的次數、等候後起跑的朝向、approachStalled 與傳送次數。
  - RC172b3 一節的「後退」不再把 Jump 站立助跑算進去，改成另外列出。

**離線驗證**
- RC169 QA 新增第 44 節，共 1185 項全過，涵蓋：
  - `ApproachReleasesSprint` 的邊界（3 m、60°、倒退、NaN）；
  - 模擬交接時還在 Sprint：20／30／60／144 fps 下都停在準備點，不會衝過頭（不關 Sprint 會衝出 9 m 以上）；
  - 車頂等候點實際座標：改成看 link 方向，起跑時少轉約 90°；2.5 m 邊界；
  - 程式位置、PIT 隊友寫 trail summary、版本字串。
- RC168 QA 256 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5047 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC172c3 → RC172c4（RC169 九項、Test-Ingress 兩項）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172c4-SPT416`。
2. 和上次一樣，F12 `11` = All，帶 2 隻 PIT 隊友進 Interchange，走箱子鏈、箱型車車頂、圍欄 Vault 各幾次。這次**盡量不要用傳送與 F4**，讓「玩家在走、隊友不動」的數字乾淨。
3. 驗收（分析報告 RC172c4 一節）：
   - Vault／Climb 開始時還在 Sprint：0；
   - approachStalled 與傳送：0；
   - 等候後起跑的朝向：多數低於 30°；
   - RC172c3 一節維持（unsteady 0、有拿掉身後的點、Vault 等候低於 1.5 秒）。
   - 肉眼：隊友跑向箱子或車子時不會衝過頭再折返；等候的那隻面向要爬的方向，輪到它直接起跑。

## RC172c3：第二個箱子不再回頭、車頂不再急停、Vault 隊友緊跟著翻（分析 `20261118-100447-614-Interchange-g2`）

**RC172c2 有效的部分**
- 翻越／攀爬的朝向最大誤差中位數 4.7°，沒有超過 90° 的。
- 動作結束時的朝向中位數 7.7°。
- 22 次 Approach 全部面向 link，沒有再背對 link 走開再轉回來。
- 地點 key 存了 1 筆（`created:placeKey`）。
- 所以第一個箱子正常。剩下的兩個問題跟朝向無關。

**實機看到的問題與原因**
- **第二個箱子回頭轉一圈：**
  - Climb 1000031 爬上箱頂後，身體落在玩家下一個足跡點（seq 405）**前方** 0.3 m。
  - 回 NavMesh 的路線（lane 2000003）是「身體 → 405 → 406 → 407 → 408」，第一步就往回走 0.32 m。
  - 兩隻隊友都先走回 405 再轉向前：看起來就是在箱頂轉一圈。
- **車頂 Sprint 前急停：**
  - Climb #3 的第二隻隊友爬上車頂後，站在離 settle 點 0.34 m 的地方，Idle 約 3 秒。
  - EFT 在車頂一直回報「沒有著地」（grounded False）。落地規則要等「著地且穩定」，所以一直等到 3 秒上限（landing 214 幀，標成 unsteady）。
  - 這段時間沒有任何走路輸入，就是 Sprint 上車頂前的停頓。
- **Vault（圍欄 1000040／41／42）：**
  - 每次翻越本身都乾淨：注入 0.6 秒、動作 1.62 秒、落地 23 幀，約 3 秒。
  - 第二隻隊友每次等 2.0～3.5 秒：規則是前一隻要離開 settle 點 1 m 才放行。
  - 圍欄只有一個人寬，但翻越本身不會撞在一起，所以不需要等那麼久。

**這版做了什麼**（都放在 pure policy；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **回 NavMesh 的路線去掉身後的點**（`TrailPolicy.DropPassed`）：
  - 路線是「身體, p1, p2, …」。只要身體到 p2 不比 p1 到 p2 遠，就表示身體已經越過 p1，把 p1 拿掉，一直檢查到不成立。
  - 身體和路線終點一定保留。
  - 用箱頂實際座標：405 被拿掉，路線直接往前走 406 → 407 → 408。
- **車頂落地不再等 EFT 的「著地」**（`VaultClimbPolicy.Rests`）：
  - 已著地，或者「沒著地但離 settle 點 1 m 內、高度差 0.5 m 內」都算站穩。
  - 仍然要垂直速度夠慢、持續 0.3 秒（原本的穩定規則）。
  - 車頂那次會在 0.3 秒後接著走，不再等滿 3 秒。
- **Vault 隊友緊跟著翻**（`PortalAdmissionPolicy.FollowAlong`）：
  - 只有 Vault：前一隻沿 link 走過 1.5 m 後，下一隻就可以開始翻。
  - Climb、Drop、Jump、Walk 的規則都不變（Climb 爬上去的落點容易擋住下一隻，仍然要等前一隻離開 1 m）。
- **紀錄：**
  - `v2.trail.chain` 新增 `laneDropped`（拿掉幾個身後的點）。
  - Vault／Climb 結果的 `landing` 新增 `ungroundedRest`（EFT 說沒著地，但已在 settle 點旁站穩）。
  - 摘要新增 `lanePointsDropped`（trail）、`landingsUngrounded`、`vaultFollowGrants`（agent）。
- **分析報告：** 新增 RC172c3 一節，列出：
  - 回 NavMesh 的路線數與拿掉的點數；
  - Climb 落地幀數中位數與最大值、`ungroundedRest` 與 unsteady 筆數；
  - Vault／Climb 的等候時間中位數與最大值、提前放行次數。

**離線驗證**
- RC169 QA 新增第 43 節，共 1173 項全過，涵蓋：
  - 用箱頂實際座標驗證 405 被拿掉；往前、轉彎的點都保留；身體與終點一定保留；`LaneBack` 新舊兩個多載結果相同；
  - `Rests` 的邊界（1 m、0.5 m、NaN）；模擬車頂落地在 20／30／60／144 fps 下 0.3 秒後結束，不等到 3 秒；
  - `FollowAlong` 只給 Vault；`Decide` 在 1.4 m 等、1.6 m 放行、Climb 不變；經由 `PortalAdmission` 實際排隊：0.8 m 等、1.7 m 放行，提前放行計數 1；
  - 程式位置與版本字串。
- RC168 QA 256 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5035 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC172c2 → RC172c3（RC169 八項、Test-Ingress 兩項）；
  - RC169 的 `RequestCrossing` 呼叫多了 `FollowAlong` 參數；
  - RC170c 的落地順序檢查改成 `if (!rests || !slow)`；
  - RC170f 的落地紀錄檢查改成允許後面接 `ungroundedRest`。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172c3-SPT416`。
2. 和上次一樣，F12 `11` = All，帶 2 隻 PIT 隊友進 Interchange，走箱子鏈、箱型車車頂、圍欄 Vault 各幾次。
3. 驗收（分析報告 RC172c3 一節）：
   - 「breadcrumbs dropped behind the body」大於 0（箱頂那段）；
   - Climb 落地沒有 unsteady（或明顯少於上次），`ungroundedRest` 大於 0；
   - Vault 等候中位數低於 1.5 秒，提前放行大於 0；
   - RC172c2 一節的朝向數字維持（maxError 中位數低於 60°）。
   - 肉眼：第二個箱子爬上去直接往前走；車頂 Sprint 前不再停頓；圍欄兩隻隊友幾乎接連翻過去。

## RC172c2：爬箱子與車頂不再原地轉圈、沒有 key 的示範也會保留（分析 `20261117-231236-237-Interchange-g2`、`20261117-232034-265-Interchange-g5`）

**實機看到的問題與原因**
- **爬箱子回頭轉一圈：**
  - 每一次爬上箱子，結果的朝向都偏離行進方向 47～92°。
  - 原因：EFT 的 ClimbUp 動作進行時，Core v2 沒有設定視線方向。動作一結束，身體轉向別的視線目標。
  - 下一段 Climb（箱子鏈的第二層）只好原地轉回來，facing trace 的最大誤差達 82～155°。看起來就是「爬上去轉一圈再爬」。
- **車頂停頓不順：**
  - 輪到 Climb #3 的那隻 bot 原本在障礙物旁邊等（離起爬點 0.6 m）。
  - 輪到它時，它背對車子走回 1.3 m 外的準備點，再原地轉 179° 才起跑（最大誤差 179.4°、轉了 1.14 秒）。
  - 從等候到起爬花了 5.3 秒。
- **學習存檔漏記：**
  - g5 的一個 Vault 進出點都在 NavMesh 上、走成功 4 次，卻每次都是 `ignored:noKey`。
  - 原因：那筆舊紀錄沒有 ExperienceKey，所以從來沒有存下來。
- 其他 RC172c 存檔沒發佈的原因（`exitOffNavMesh`／`entryOffNavMesh`，例如箱頂、車廂內）是正常的：這些地方本來就每局由足跡的暫時 edge 處理。

**這版做了什麼**（都放在 pure policy `FacingPolicy`；`FollowerTraversalTestRuntime` 沒有功能邏輯）
- **動作中的視線：**
  - Vault／Climb 的 EFT 動作、落地、Jump 在空中時，每一幀都把視線設在行進方向（`HoldsTravelLook`）。
  - 落地後 EFT 不再控制身體時，偏太多就把身體轉回來（鬆散規則：偏 20° 以上 0.3 秒才轉）。
  - 落到 settle 點 1 m 內時，朝向也保持行進方向，不跟著忽左忽右的「往 settle 點」方向轉。
- **走回準備點時面向 link：**
  - Approach 的目標在 link 後方超過 110°，而且只剩 2.5 m 內：倒退幾步、面向 link，像人退後準備助跑，不再轉身走過去再轉回來。
  - 任何 Approach 的最後 0.8 m 也面向 link，起跑時已經對齊，不會瞬間急轉。
- **沒有 ExperienceKey 的示範：**
  - 用地點產生 key（`v2place:類型:進點>出點`，整數公寸，Mono 和 .NET 結果相同）存進 `candidates.json`（`created:placeKey`）。
  - 之後同一個地方的成功會累加，跟一般候選一樣在下一局發佈。
  - 原本的舊紀錄不修改。
- **紀錄：**
  - Vault／Climb 結果的 `facing` 新增 `actionEndHeading`（EFT 動作結束時偏多少）與 `stillLookFrames`。
  - `v2.agent.crossing` 新增 `approachFacedLink`。
  - crossing 的 `heading` 改在開始時重新量（以前顯示的是上一條 link 的值）。
  - 摘要新增 `approachesFacingLink`、`placeKeys`。
- **分析報告：** 新增 RC172c2 一節，列出：
  - 翻越／攀爬的最大朝向誤差中位數、超過 90° 的筆數；
  - 動作結束與結果時的朝向；
  - 原地起爬的轉身時間；
  - 面向 link 的 Approach 次數；
  - 地點 key 的存檔筆數。

**離線驗證**
- RC169 QA 新增第 42 節，共 1156 項全過，涵蓋：
  - 用車頂實際座標驗證倒退面向 link；距離太遠、方向沒有在後方都照常走；最後 0.8 m；
  - 視線保持與落地轉身的規則；
  - 模擬落地偏 77° 在 20／30／60／144 fps 下 0.7 秒內轉回；
  - g5 Vault 的地點 key、讀寫來回、下一局用兩次 Core v2 成功發佈；
  - 程式位置與版本字串。
- RC168 QA 256 項全過。
- 完整 `QA/Run-CorridorQA.ps1`：5018 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC172c → RC172c2（RC169 七項、Test-Ingress 兩項）；
  - RC170、RC172a2 的「still 分支是單行」兩項，改成檢查新的多行分支（原地轉身只在非 EFT 動作時、其餘保持視線、都不寫走路輸入）；
  - RC172c 的 `ignored:noKey` 一項，改成 `created:placeKey`。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172c2-SPT416`。
2. 和上次一樣，F12 `11` = All，帶 2 隻 PIT 隊友進 Interchange，走箱子鏈與箱型車車頂各幾次。
3. 驗收（分析報告 RC172c2 一節）：
   - 翻越／攀爬的 facing maxError 中位數低於 60°，超過 90° 的筆數明顯少於上次（上次幾乎每次都超過）；
   - 「動作結束時的朝向」中位數低於 30°；
   - 箱子鏈第二層的原地起爬幾乎不轉；
   - 「面向 link 的 Approach」大於 0。
   - 肉眼：爬上箱子不再轉一圈；車頂等候的那隻不再背對車子走開再轉回來。
4. 再到 g5 那個 Vault 翻兩次：這局應出現 `created:placeKey`，下一局那條 link 會發佈。

## RC172c：Core v2 自己的學習存檔（全部隊友歸 Core v2 時，新示範也會保留到下一局）

**為什麼需要**
- Core v2 開局只讀 `Data/Learning/{map}.nativeproven.json`。
- 你新做的示範要寫進這個檔，必須先有一隻**舊核心**隊友實際走成功一次。
- F12 `11 PIT 隊友核心` = All 時沒有舊核心隊友，所以這一局的新示範到下一局就不見了：隊友這局跟得過去，下一局卻沒有那條 link。

**這版做了什麼**
- **Core v2 自己記：**
  - Core v2 隊友（或「跟隨玩家」的測試 Bot）照你的示範走成功一次（足跡的暫時 edge），就把這筆示範存進 `Data/CoreV2/{map}.candidates.json`（`v2.candidate`）。
  - 格式和 `nativeproven.json` 的單筆相同：類型、ExperienceKey、起訖點、走過的足跡點、翻越參數、障礙物等等。Core v2 自己的成功與失敗次數另外記在 `CoreV2` 欄位，`NativeSuccessCount` 維持 0（不冒充舊核心的實證）。
  - 同一筆示範（同一個 ExperienceKey，或同一個地方：同類型、進出點 1.5 m 內）只記一筆，次數累加。走失敗只累加在已經有的那筆，不會新增。
  - 每 30 秒和撤離時寫檔：先寫暫存檔再換掉，和 `v2outcomes.json` 一樣。最多 400 筆，滿了先丟成功次數最少、最舊的。
  - **`Data/Learning` 仍然不寫。**
- **下一局開局合併：**
  - 和 `nativeproven.json` 是同一個匯入器。
  - 跟舊檔同一筆（同 key 或同一個地方）：Core v2 的成功次數加到那筆的實證上。
  - 舊檔沒有的：變成一條新的 edge（`candidate`）。
  - 然後照常經過 link 編號、學習資料把關（樓梯、蹲姿）、清理、驗證、去重，和舊檔的紀錄完全一樣。
  - 沒有 `nativeproven.json`、但有存檔時，只匯入存檔。
- **發佈門檻：舊核心的實證次數 + Core v2 的成功次數。** 次數下限不變：
  - Walk 1、Drop／Vault／Climb 2、Jump 3。
  - 例如兩隻隊友各爬一次新的箱子，下一局就會發佈，跟以前兩次舊核心成功一樣。只有一隻爬過一次的，要再爬一次。
  - Core v2 自己的失敗也算在失敗率裡（5 次以上、失敗超過兩成就不發佈）。
- F12 `11` 的說明和 `v2.owner` 不再寫「新示範不會保留」。
- **分析報告：** 新增 RC172c 一節，列出：
  - 開局合併的結果；
  - 存檔來的 edge 有幾條發佈；
  - 舊紀錄因 Core v2 的成功而發佈的數量；
  - 這局記了幾筆；
  - 有幾筆下一局夠格發佈。

**離線驗證**
- RC169 QA 新增第 41 節，共 1136 項全過，涵蓋：
  - 存檔格式（用上一局的沙包 Climb 實際資料）；
  - 只有成功才新增、同 key 或同地方累加、沒有紀錄或 key 不存；
  - 400 筆上限；
  - 讀寫來回；
  - 合併（同 key、同地方、新 edge）；
  - 發佈門檻：
    - Climb 舊核心 1 次 + Core v2 1 次會發佈；
    - 只有 Core v2 1 次不發佈，2 次就發佈；
    - Walk 保留走過的路線與姿勢；
    - 失敗率；
  - 沒有舊檔時只匯入存檔；
  - 程式位置：測試強制的失敗不記、回到 NavMesh 的路線不記、合併在 link 編號與清理之前、檔案只在 `Data/CoreV2`；
  - 版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 完整 `QA/Run-CorridorQA.ps1`：4998 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC172b3 → RC172c（RC169 六項、Test-Ingress 兩項）；
  - RC172a 第 35 節：暫時 edge 仍然不寫帳本，改成交給學習存檔（`TrailHost.NoteCandidate`）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172c-SPT416`。
2. 第一局：
   - F12 `11` = **All**，帶 2 隻 PIT 隊友進 Interchange。
   - 做一個**還沒學過**的動作，例如換一個箱子或圍欄翻過去，讓兩隻隊友都跟過去，然後撤離。
3. 第二局：同一張地圖再進一次，走到同一個地方。
4. 驗收（分析報告 RC172c 一節）：
   - 第一局「這局記了幾筆」大於 0，「下一局夠格發佈」大於 0；
   - 第二局「存檔來的 edge 發佈」大於 0，而且隊友在那裡用的是發佈的 link（`v2.trail.edge` 少了，`source` 是 `published`）；
   - `Data/Learning` 的檔案時間沒有因為 Core v2 改變。
5. 同時請照 RC172b3 的驗收看一次跨越途中往回、冷卻、停頓（這版沒有改那些行為）。

## RC172b3：沒有冷卻、出問題放回最近的 NavMesh 繼續跟、走箱型車與爬箱子不再回頭或急停（分析 `20261117-202849-919-Interchange-g2`）

**上一局（RC172b2）的回報**
- 蹲著走箱型車：兩隻隊友都是進入口走幾步、回頭幾步，才又往前走。
- 爬箱子時有一隻隊友被傳送到遠處。
- 爬箱子和車頂也會停頓、急停或回頭。
- 你的要求：leak 或其他問題發生時不要有冷卻時間，記下問題，把隊友放回最近的 NavMesh，繼續用 link 或其他方式跟你。

**原因（從每秒的隊友位置 `followerSnapshot` 投影到每次跨越的方向算出來）**
1. **箱型車走幾步又回頭：**
   - 足跡的一串步驟（鏈）從隊友身體所在的位置開始，可是學到的車廂路線第一個點在身體後方約 1.3 m。
   - 所以路線是「身體 → 後面的第一個點 → 往前」，兩隻隊友都先往回走約 1 m 再前進（例：z -118.9 → -117.9 → -119.1）。
   - 舊記錄裡 #7 兩次、#1000023 一次。
2. **走到一半失敗就退回入口：** 路線中段卡一下（卡住、被擋、引擎不收），失敗處理的第一步是「換一條路線」或「退回去繞路」，隊友就走回入口重來。
3. **爬箱子和車頂前的停頓、急停：**
   - BT 給的準備點路線在終點前約 2 m 開始減速，停在前 1 m。
   - Agent 要等它靜止 0.75 秒才接手（RC172b2 的「停在準備點前」），就是你看到的停頓和急停。
4. **爬之前往回走：**
   - Climb 的準備點差不多就在起爬點上，沒有助跑距離。
   - 執行器的助跑（LeadIn）會先把隊友往回帶 1.2 m 再衝。舊記錄裡 #1000013、#1000018、#1000037 都是這樣。
5. **姿勢沒保住就整步失敗：** 蹲姿在路線中段掉了一下，就當成「蹲不下去」，整步失敗重來。
6. **被傳送到遠處（爬箱子）：**
   - 一次 Climb 失敗後，整類 Vault／Climb 冷卻 120 秒（RC172a3 對 Core v2 隊友沒有排除）。
   - 這段時間足跡步驟被拒絕 4 次，隊友到不了你，8 秒保證把牠傳送走。
7. **排隊的人退得很遠：** 等候的隊友被送到 3～4 m 外的等候點，常常是往回走；排隊順序也只看誰先登記，不看誰比較近。
8. **leak 的冷卻：** RC172b2 的 leak 讓那隻隊友的 link 冷卻 60 秒，這段時間牠只能走平面路線，跟不過障礙。

**這版做了什麼**
- **沒有冷卻：**
  - Core v2 隊友的失敗不再冷卻整類（`FailureCoolsClass` 對隊友一律不冷卻）；測試 Bot 的規則不變。
  - leak 不再冷卻 link、也沒有次數上限：記一筆 `v2.pit.leak`（action `rescueAndContinue`，coolSeconds 0）。
  - 如果隊友離開了 NavMesh，在 4 m 內找最近的平面 NavMesh 把牠放回去（`v2.pit.rescue`），然後照常用 link 跟你。
  - 舊核心的 PIT 隊友 leak 也只記錄（`followerLogged`），不再關掉整局 link。只有非隊友的 Bot 才照 RC166 關閉整局。
  - 8 秒保證要傳送、而隊友不在 NavMesh 上時，優先放到最近的 NavMesh（`teleportedNearestNavMesh`），不再直接放到遠處。
- **箱型車不再回頭：**
  - 走路線開始時，如果身體已經站在學到的路線上（離路線 0.8 m 內、已經走進 0.2 m 以上、高度差 0.45 m 內），身後的點全部丟掉，從身體所在的位置往前走（`skippedBehind`）。
  - 身體還在路線起點之前時不變。
- **走到一半卡一下就原地繼續：**
  - 身體還在路線上時（走進 0.3 m 以上、離路線 1 m 內），卡住、被擋、引擎不收這三種失敗，先原地重新開始這一步（`v2.agent.resume`）。
  - 不換路線、也不退回入口；原地重來仍失敗才照原本的順序處理。
- **蹲姿掉一下就原地重新蹲：** 最多 2 次，不算整步失敗（`regate`）。
- **爬箱子、車頂不再停頓或急停：**
  - 足跡步驟的準備點在 3 m 內、同一層樓時，Agent 立刻自己走過去（`plannedNear`），不再等 BT 的路線停住。
  - BT 的路線停在一個高度差超過 1.2 m、而且 6 m 內的準備點前 1.5 秒（例如準備點在箱子上），就放手讓足跡重新找路（`stagingUnreachable`）。
  - 足跡在送出步驟前也會先檢查：身體到準備點的平面路線不完整時不送，改走追趕。
- **爬之前不再往回走：** Vault／Climb 的接近點改成助跑點（起爬點前 1.2 m）。路上順路走到那裡就直接衝，不再先到準備點再往回走。助跑點不在平面 NavMesh 上、不在同一層、或離準備點太遠時，照舊走到準備點。
- **排隊：**
  - 比較近的人排前面：兩個人距離準備點差 1 m 以上時，近的先過。
  - 第一個人在準備點 2.5 m 內就原地等。後面的人只要不擋在通道裡、又不會太靠近入口，就在原地等（`inPlace`），不再退到幾公尺外。
- **分析報告：** 新增 RC172b3 一節，列出：
  - leak、冷卻、放回 NavMesh 的次數；
  - 因冷卻拒絕的足跡步驟；
  - 8 秒保證的傳送方式；
  - **跨越途中往回超過 0.5 m 的次數**（逐秒位置投影到跨越方向）；
  - plannedNear、原地繼續、重新蹲、丟掉身後點的次數；
  - 原地等候的次數。

**離線驗證**
- RC169 QA 新增第 40 節，共 1113 項全過，涵蓋：
  - 用上一局箱型車的實際資料驗證丟掉身後點；
  - 排隊順序與原地等候；
  - 原地繼續的條件與失敗處理順序（原地重來仍失敗時照舊）；
  - 重新蹲的次數上限；
  - plannedNear 與到不了的準備點的狀態轉換；
  - 助跑點；
  - 隊友不冷卻、測試 Bot 照舊；
  - 放回 NavMesh 的規則；
  - 程式位置、版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 256 項全過。完整 `QA/Run-CorridorQA.ps1`：4975 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC172b2 → RC172b3（RC169 五項、Test-Ingress）；
  - RC172b2 第 39 節：leak 冷卻（`LinksCoolUntil`）與次數上限移除，action 改成 `rescueAndContinue`／`followerLogged`；`Stopped short` 接手加上 `plannedNear`；
  - RC172a3：`FailureCoolsClass` 多了隊友參數；
  - RC169g：接近點可以是助跑點；排隊的 `RequestCrossing` 多了距離；`IsPitFollower` 的呼叫位置數；
  - RC168e：`link.leak` 的 action。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172b3-SPT416`。
2. F12：`07` 維持 TestBotsOnly，`11 PIT 隊友核心` = **All**。帶 2 隻 PIT 隊友進 Interchange。
3. 照上一局再走一次：
   - 蹲著走箱型車（正向、反向）；
   - 箱子鏈、車頂；
   - 兩隻隊友一起排隊過同一個地方。
4. 驗收（分析報告 RC172b3 一節）：
   - **跨越途中往回超過 0.5 m：0**；
   - 冷卻 0、因冷卻拒絕的足跡步驟 0；
   - `moverStoppedShort`（停頓）接近 0，大多是 `plannedNear`；
   - leak 或卡住時是放回最近的 NavMesh，不是傳送到遠處；
   - 退到 2 m 外等候的次數接近 0。

## RC172b2：Core v2 隊友的 leak 不再關掉整局 link、過完不再被拉回、戰鬥中也照樣跟過去（分析 `20261117-144955-219-Interchange-g2`、`20261117-150620-267-Interchange-g5`）

**上兩局（RC172b）的結果**
- 回報：
  - EveryOther 那局沒什麼問題。
  - All 那局剛開始正常跟隨。但蹲著走廂型車時常常回頭才繼續，執行完要繼續跟隨時被傳送回執行前的位置附近。
  - 後來到爬箱子時完全不執行、直接傳送，之後所有 Traversal 都不執行。叫出 Scav 也顯示 leak。
- 分析報告：
  - EveryOther 那局其實沒有任何隊友歸 Core v2（`v2.owner` 沒記到，見原因 6），等於一局舊核心：卡住 0、傳送 0。
  - All 那局兩隻都是 Core v2：卡住視窗 19、8 秒保證傳送 15 次、被拉回（snap-back）3 次。
  - 1263 秒 Ghost 一次 leak（WalkThrough #7），之後整局 link 關閉。

**原因：不是學習資料的問題**
- 兩局的學習檔（skillevidence、traversalprofiles、nativeproven）沒有異常；失敗都出在 Core v2 接 PIT 隊友的流程。
1. **leak 把整局 link 關掉（爬箱子不執行、之後全部不執行、Scav 顯示 leak）：**
   - 追趕路線在「BT 路線」標記設好之前就送給 BotMover。
   - 這隻隊友自己的路線因此被當成 leak，依 RC166 的規則整局 link 關閉。Scav 測試 Bot 看到的 leak 也是這一次。
2. **link 一關，Agent 就整個停了：**
   - 足跡步驟其實不需要 NavMesh link（Agent 照示範走），卻沒有人執行。
   - 隊友每 1.2 秒被送去準備點，8 秒後傳送，一個箱子接一個箱子。
3. **蹲著走廂型車回頭、傳送回執行前的位置附近：**
   - Agent 走完整段鏈，交還時 BotMover 還拿著第一步準備點的舊路線。
   - 隊友走回車廂，被 BotMover 拉回準備點那一側，站著直到 8 秒保證把它傳送走。
4. **移動器停在準備點前：**
   - 路線剛好停在準備點前 1～1.8 m，Agent 一直等它走進接手範圍，等滿 11 秒才放棄這一步。
   - 這期間擋住箱子入口，另一隻隊友也被傳送。
5. **交還後要等 PIT 自己重新找路：** 交還時只把移動器停住，PIT 隔一陣子才重新找路；有一次停了 46 秒，你已經走遠了。
6. **歸屬沒有記到：**
   - 隊友登記時記錄檔還沒開，`v2.owner` 兩局都沒寫進去。
   - EveryOther 局的第 2 隻隊友也沒有被登記成 Core v2，所以那局等於一局舊核心。
7. **戰鬥等於暫停：** PIT 政策、Agent、足跡三個地方都把交戰當成暫停，和你要的「戰鬥中也要跟過來」相反。
8. **到不了你、又沒欠示範時不追趕：** 你站在箱子上或車裡，平面 NavMesh 到不了你，又沒有欠的示範。15 次傳送中有 10 次是這種情況。

**這版做了什麼**
- **leak 只影響那一隻隊友：**
  - BT 的路線在送出之前就綁定（`LinksBound`），追趕不會再被當成 leak。
  - 真的發生 leak 時（每局最多 5 次）：結束那隻隊友的路線，牠的 link 冷卻 60 秒，其他人和整局的 link 都不受影響。超過 5 次才照 RC166 關閉整局。
  - `link.leak` 的 action 會寫 `endFollowerRoute`。
- **link 關閉時，足跡步驟照樣執行：** Agent 不再因為 link 關閉而停止；只有依賴 link 的部分停止（掃描找不到 link、看不到 link）。
- **交還不再留下舊路線：**
  - Agent 走完、BT 路線結束時，BotMover 改拿一條新的平面路線，到你前方 2.5 m。
  - 你在 4 m 內、PIT 指令或醫療時改成停下；傳送或死亡時不動。
  - Agent 還拿著身體時先記下，放手的那一刻才交還。
- **停在準備點前的那一步，由 Agent 自己走過去：** 足跡步驟的移動器在準備點 4 m 內靜止 0.75 秒，Agent 就接手走到準備點（必要時繞牆）。只限 BT 規劃的步驟、同一層樓。
- **戰鬥中照樣跟過去：**
  - 交戰、被射擊、手榴彈、生存威脅都不再暫停。你翻過去，隊友就跟著翻過去。
  - 交戰或執行 PIT 指令時，EFT 戰鬥行為與 PIT 指令自己算的路線也看得到 link。路線經過 link 時，由 Agent 執行跨越（`PitOwnPathScope`）。
  - Agent 只是在看這條路線上的 link 時，不擋戰鬥改路線；戰鬥改路線後，Agent 就放掉那條 link。
  - 交戰仍然不啟動移動中跟隨，8 秒保證仍是硬豁免（戰鬥本來就會讓隊友亂動）。
  - 交戰中 BT 路線結束時改成停下，不把隊友往你那邊拉進空曠處，讓戰鬥行為接手。
- **仍然暫停的：**
  - 醫療中、PIT 指令（Hold、前往某點、撿東西）：足跡不發新路線。但 PIT 指令讓隊友自己走時，路上的 link 照樣執行。
  - 只在 Agent 閒置時才算：手在忙、EFT 動畫接管、傳送緩衝。
- **到不了你就追趕：** 沒有欠示範、但平面 NavMesh 到不了你時，改走看得到 link 的追趕路線（`plainPartial`）。
- **Agent 兩次不接的步驟直接放棄：** 例如 Agent 正在收尾，這一步不再一直欠著。
- **歸屬：**
  - `v2.owner` 會等記錄檔開了再寫，所以每隻隊友都會記到；session header 也記下 `pitFollowersCore`。
  - **F12 `11 PIT 隊友核心` 改成局內就生效：** 每隻隊友在沒有進行中的工作時才切換，log 記 `v2.owner`（reason `settingChanged`）。衝突交還舊核心的隊友，本局不再切回。
- **分析報告：**
  - 新增 RC172b2 一節：leak 處理方式、交還（路線／停下）、走過去的停住步驟、戰鬥中的路線與跨越、自己的戰鬥路線用到 link 的次數、到不了你的追趕、局內切換、snap-back。
  - RC172b 一節在沒有 `v2.owner` 的舊記錄上，改從 `v2.pit.begin` 推斷歸屬。

**沒有做的（排在後面）**
- **敵人追過來：** 你躲到需要翻越的地方時，敵方 Bot 也能翻過來追擊，要等 RC173（一般 Bot 使用 link），已寫進路線圖 RC173 的驗收。
- **新示範保留到下一局：** 歸 Core v2 的隊友這一局的新示範，要等 RC172c 才會保留。

**離線驗證**
- RC169 QA 第 39 節（共 1087 項）全過，涵蓋：
  - 交還規則：各種原因、距離、戰鬥中；你前方 2.5 m 的點；
  - 到不了你的追趕、戰鬥不暫停、戰鬥中的路線看得到 link；
  - 停住步驟的條件與狀態轉換、局內切換的安全條件；
  - 送出前綁定、leak 只影響單一隊友、link 關閉時 Agent 照常執行、交還與 Agent 恢復、戰鬥路線範圍一定關閉、歸屬記錄與局內切換的程式位置；
  - 版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC168 QA 256 項全過。完整 `QA/Run-CorridorQA.ps1`：4949 項，0 FAIL。
- 遷移的舊檢查（都有註解，沒有刪除）：
  - 版本字串 RC172b → RC172b2（RC169 四項、Test-Ingress 兩項）；
  - link 綁定改看 `LinksBound`（RC168、RC169 各一項）；
  - RC172b 第 38 節：戰鬥不再是暫停原因；移動中跟隨與 8 秒保證多一個戰鬥參數；`Reissue(Bot, Planned)`；守門、暫停結束 Agent、交還的寫法；
  - RC168e：`link.leak` 的 action 多了 `endFollowerRoute`。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172b2-SPT416`。
2. F12：`07` 維持 TestBotsOnly，`11 PIT 隊友核心` = **All**（或 EveryOther 對照）。帶 2 隻以上 PIT 隊友進 Interchange。
3. 照上一局的路線再走一次：
   - 箱型車正向／反向（蹲著走）、箱子鏈、車頂；
   - 一次交戰時躲到箱型車或箱子後面，看隊友有沒有跟過去；
   - 下一次 Hold 指令再解除；
   - 局中叫出 Scav 測試 Bot，確認 link 還在。
4. 想測局內切換時：局中把 `11` 從 All 改成 None，再改回 All。
5. 驗收（分析報告 RC172b2 一節）：
   - 整局關閉 link 0 次；
   - Core v2 隊友的傳送次數接近舊核心（目標 ≤ 2），snap-back 0；
   - Core v2 隊友的 Tracking 逾時接近 0；
   - 交還大多是 Route；
   - 戰鬥中有 BT 路線或跨越。

## RC172b：PIT 隊友切換到 Core v2（實驗開關，混合模式）

**這版做了什麼**
- **F12 新設定 `11 PIT 隊友核心`（預設 None）：**
  - None：所有隊友照舊由舊核心管（和 RC172a3 完全一樣）。
  - EveryOther：BT 登記的第 2、4…隻隊友歸 Core v2，其餘歸舊核心。只有一隻隊友時等於 None。同一局就能比較兩邊。
  - All：全部歸 Core v2。**RC172c 還沒做，這一局的新示範不會留到下一局**（log 的 `v2.owner` 會註明）。
  - 歸屬在隊友第一次被登記時決定，整局不變；改設定要**下一局**才生效。`07 Core v2 範圍` 必須不是 Off。
- **歸屬：**
  - `BossPlayers.IsFollower` 改成「舊核心管的隊友」，另加 `IsPitFollower`（所有 PIT 隊友）。
  - 全部呼叫點逐一歸類：舊核心自己的工作（約 30 處）只看自己的隊友。兩邊都要的（8 秒保證、碰撞讓位、黑盒子、移動中跟隨、PassThrough、玩家示範記錄器）仍看完整名單。
  - 外掛每格的舊核心更新只對舊核心的隊友執行；Core v2 的隊友另外照常寫黑盒子（`followerSnapshot`）。
- **Core v2 隊友怎麼跟：**
  - 和 RC172a 測試 Bot 的「跟隨玩家」用同一套足跡規則（`TrailHost`）。
  - 平常由 **PIT 自己跟隨**。只有兩種情況由 BT 發路線：
    - 欠一筆示範：先走到準備點，再由 Agent 執行；
    - 欠的步驟不能用而改追趕：走看得到 link 的路線。
  - BT 路線或 Agent 拿著這隻隊友時，PIT 的跟隨路徑與停下指令會被拒絕。PIT 1.1.2 直接寫 `BotPathController.GoToByWay` 的那條也擋。其他時候完全不擋。
  - Agent 過完一段後先問足跡下一步；沒有下一步就停住 BT 的路線，交回 PIT。
- **`PitFollowerPolicy`（暫停）：**
  - 以下情況不發新的 BT 路線，已經在通道裡的 Agent 走完才交回（FinishOnly）：
    - 戰鬥（有敵人、被射擊、手榴彈）、生存威脅、醫療中、任何 PIT 指令（Hold、前往某點、撿東西等）；
    - 只在 Agent 閒置時才算：手在忙、EFT 動畫接管、傳送緩衝。
  - `v2.pit.hold` 記錄開始與結束。
- **8 秒保證：**
  - Core v2 隊友第 4 秒結束 Agent 並收回 BT 路線（舊核心隊友照舊）。
  - 第 8 秒傳送到你附近的安全點，並通知 PIT。
  - 有暫停原因時硬豁免；Agent 工作中軟豁免。
- **移動中跟隨（RC160～162）：**
  - Core v2 隊友沒有暫停、沒有 BT 路線、Agent 閒置且著地時才追；
  - 「前方有工作」改看「還欠示範」。
- **兩個核心在同一個入口：** 混合模式時，舊核心隊友正在跨越的通道（身體在入口到出口 1.2 m 內），對 Core v2 的入口許可就是被佔用。舊核心本來就把 Core v2 的身體當障礙。
- **衝突偵測：** Core v2 的隊友一出現舊核心的探測或路線任務，就記 `v2.owner.conflict`，這隻隊友本局交還舊核心。
- **分析報告新增 RC172b 一節：**
  - 每隻隊友的歸屬、衝突次數；
  - BT 路線（準備／追趕）、交還原因、擋下的 PIT 路徑數；
  - 暫停原因，以及暫停期間是否出現新的 BT 路線（應為 0）；
  - 兩邊各自的 8 秒保證觸發與傳送次數、玩家走動時原地不動的比例、入口互讓與排隊卡住次數。

**離線驗證**
- RC169 QA 第 38 節，共 1067 項全過，涵蓋：
  - 歸屬規則（None／EveryOther／All、Core v2 關閉、交還後不再回來）；
  - `CoreSelector`；
  - `PitFollowerPolicy` 每個暫停原因，以及 Agent 工作中哪些不算；
  - 移動中跟隨與 8 秒保證的豁免；
  - **每個呼叫點的歸類**：`IsFollower` 與 `IsPitFollower` 在每個檔案的次數都固定下來；
  - 外掛更新迴圈、Agent、守門、8 秒保證、移動中跟隨、讓位、入口的接線；
  - 版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC172a3 → RC172b（RC169 三項、Test-Ingress 兩項）；RC168e「link 只綁在測試 Bot 自己的目標路線」多了「或 Core v2 隊友的 BT 追趕路線」（RC168 與 RC169 各一項）。

**測試方式（建議先用 EveryOther）**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172b-SPT416`。
2. F12 設定：
   - `11 PIT 隊友核心` = **EveryOther**，`07` 維持 TestBotsOnly；
   - 帶至少 2 隻 PIT 隊友進 Interchange。設定在進場前改好；如果在局內改，要下一局才生效。
3. 照平常玩：
   - 箱型車正向／反向、車頂、箱子鏈各走幾次；
   - 跑動一段距離；
   - 至少各一次：交戰、下 Hold 指令再解除、讓隊友治療。
4. 驗收（分析報告 RC172b 一節）：
   - 衝突 0；
   - 暫停期間 BT 路線 0，戰鬥／Hold／醫療各至少出現一次；
   - Core v2 隊友的跟上率、玩家走動時原地不動比例、傳送次數不比舊核心隊友差；
   - 入口互卡（排隊卡住）0。
5. EveryOther 沒問題後，再試一局 **All**。這局的新示範不會保留。

## RC172a3：白做的示範不跟、箱型車反向不再繞車頂（分析 `20261117-125731-460-Interchange-g2`）

**上一局（RC172a2）的結果**
- 回報：大致都正常成功；箱型車反向偶爾還是會走車頂；車頂有一次卡住一下；示範錯誤或失敗時還是會被學到並照做。
- 分析報告：開始跟隨後的示範 68 筆（同一通道的重複記錄合併 60 筆），舊版隊友跟上 21%、Core v2 57%；延遲中位數 Core v2 0.66 秒、舊版 5.06 秒；鏈的交接 p90 0.016 秒；洩漏 0、零輸入違規 0；`standIn` 決策 33 次、站著起爬 6 次。

**原因（都從記錄找到）**
1. **箱型車反向走車頂（314～319 秒）：** 穿過車廂後足跡說「停」，但測試工具的移動器還在走上一個準備點的舊路線，把 Bot 拉回車廂旁；之後改成直接追你，路線從後面的 Climb（#3）上車頂、再從 DropDown（#5）下來。
2. **箱型車反向走車頂（453～460 秒）：** 405.9 秒一條足跡車道（2000007）`noProgress` 失敗，把整個 Walk 類別冷卻 120 秒；下一次穿過車廂的足跡步驟被拒（`classCooling`），只好追著走車頂。
3. **車頂卡住（617～645 秒）：** 路線自己已經爬過後面的 Climb（#3），足跡卻還欠著同一個 Climb（ep126），又把 Bot 送回去重做；在車頂上 `trackingTimeout` 兩次後才放棄（`failedTwice`）。
4. **錯誤示範被照做：**
   - 587.8 秒原地失敗的 Jump（L40）只移動了 0.16 m、高 0.32 m（舊版隊友照做也失敗）；
   - 585～586 秒從車廂側面進去（L38）又從同一側出來（L39）。
5. **沒修（影響小）：** `test.stuck` 3 次都是同一隻 Bot 在 187～193 秒，出生在 NavMesh 外，EFT 自己的 `AICoversData.GetClosest` 在 GoToPoint 裡丟例外，由傳送解決；`queueStalled` 4 次是在車廂通道裡排在舊版隊友後面等。

**這版做了什麼**
- **白做的示範不跟（`v2.trail.futile`）：** 欠的示範若符合以下任一項就退役（游標越過它，不會再做）：
  - `inPlace`：起點到終點水平 0.5 m、高度 0.5 m 內（原地失敗的跳躍）；
  - `noRise`：Climb 沒有爬高 0.4 m；
  - `roundTrip`：和前或後一筆接著的示範（2 個足跡點內、從它的出口開始）回到原點 1 m（高度 0.6 m）內（同一側進去又出來）。
  - 正常的車廂穿越（一側進、另一側出）、箱子鏈、2 m 的 DropDown 都不受影響。
- **路線經過的通道算數（`v2.trail.routeCrossed`）：** Agent 依路線（不是足跡步驟）通過一個通道時，若和欠的示範是同一個通道，游標直接越過那筆示範，不會再被送回去重做。
- **足跡步驟失敗不冷卻整類：** 足跡的臨時 edge 與車道（id ≥ 1000000）失敗只按示範計次（兩次放棄），不再把整個類別冷卻 120 秒；學到的 link 照舊冷卻。足跡步驟被拒也只看自己的冷卻槽（蹲姿通道看蹲姿槽）。
- **準備後停住：** 足跡說「停」而 Bot 剛走完準備路線、或 Agent 恢復後沒有要走的地方時，停住測試工具的移動器（0.5 秒後重新決定），不讓舊路線把 Bot 拉走。`test.result` 的 follow 多了 `moverStops`。
- **分析報告：** 新增 RC172a3 一行：退役的示範（依原因）、路線經過而越過的示範、`classCooling` 追逐次數、移動器停住次數。上一局的 `classCooling` 追逐是 2 次。

**離線驗證**
- RC169 QA 第 37 節，共 1048 項全過，涵蓋：
  - 用那一局的示範座標：L40 原地、L38／L39 往返、Climb 沒爬高 → 退役；車廂正常穿越（L21 → L20）、後面的 Climb #3、2 m DropDown → 照常要做；
  - `RouteCredit`：最早欠的同一個通道才算、游標之前或還沒完成的不算；
  - 足跡 edge／車道（1000003、2000007）失敗不冷卻類別，學到的 link（#3）照舊冷卻；
  - 接線的固定檢查：兩處退役迴圈、路線經過的處理、冷卻槽、移動器停住、版本字串、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC172a2 → RC172a3（RC169 兩項、Test-Ingress 兩項）；RC171h 的冷卻寫法（多了只對學到的 link 冷卻的條件）；RC172a 的 Agent 恢復接線（沒有要走的地方時停住移動器）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172a3-SPT416`。
2. 準備同 RC172a2（F12 `06 Target Mode` = FollowPlayer，產生 1～2 個測試 Bot，PIT 隊友一起）。
3. 每個項目至少 3 次：箱型車反向、箱型車正向、車頂、箱子鏈；另外故意做一兩次失敗的原地跳、從車廂同一側進去再出來。
4. 驗收（分析報告 RC172a 一節與 RC172a3 一行）：
   - 跟隨者不再繞車頂、車頂上不再 `trackingTimeout`；
   - 故意做錯的示範出現在「退役的示範」（`inPlace`／`roundTrip`），跟隨者不照做；
   - `classCooling` 追逐 0；
   - Core v2 跟上率不低於舊版隊友。

## RC172a2：箱子鏈原地起爬、跟隨目標不再落到地面或車頂（分析 `20261117-104951-443-Interchange-g2`）

**上一局（RC172a）的結果**
- 回報：箱型車正向完全正常、反向一開始 Scav 不跟（先跑去爬車頂），後來幾次才正常；車頂完全正常；箱子爬上跳下只有 PIT 隊友跟得上，Scav 跑到入口撞箱子幾下後就跑回箱型車的路線。
- 分析報告：開始跟隨後的示範 40 筆，舊版隊友跟上 38%，Core v2 也是 38%；洩漏 0、零輸入違規 0、沒有 BT 例外；鏈的交接 p90 0.017 秒；示範到開始的延遲中位數 Core v2 0.44 秒、舊版 4.07 秒。
- 沒過的：箱子鏈 0／4、箱型車反向前幾次、`test.stuck` 5 次。

**原因（都從記錄找到）**
1. **箱子第二段 Climb 往後退下箱子：** 在第一個箱子上面接著做第二段 Climb 時，照一般規則往後退 1.2 m 助跑，結果退出箱子邊緣掉下去（離地 21 次、`runInStalled`），只好在地面上再試。其實它當時站在起點前 0.23 m、方向差 54 度，舊版的 Climb 在 0.30 m 內本來就可以站著爬，只需要轉身。
2. **第一段 Climb 被「跳過」：** 你站在箱子上時，一般 NavMesh 把你的位置吸到 1.1 m 下面的地面，算出「路線完整」，於是判定可以直接走過去，跳過了 Climb（793 秒）。
3. **第二段 Climb 在地面上準備：** 欠的是第二段（入口在第一個箱子上），結果去地面上離入口最近的足跡點準備，永遠上不去（795 秒）。
4. **箱型車反向先爬車頂：** 你在車廂裡時，你的位置被吸到車頂，跟隨者就照著去爬車頂（601、610 秒）。從車頂回地面的準備路線只有一部分（partial），又白等了 11.6 秒兩次。
5. **新的一步馬上被記失敗：** 接到新的足跡步驟時，Agent 清掉舊步驟的動作被算到新步驟頭上，兩次後就不再試（`failedTwice` 太早）。
6. **`test.stuck` 5：** 跟隨者已經在你下方的可到達點等你，卻被測試工具當成卡住處理。

**這版做了什麼**
- **Climb 原地起爬（受限起點）：**
  - 開始前往起點後方每 0.15 m 往下打射線，量出「同一個平面還有多長」（高度差 0.3 m 內）。
  - 後方夠 1.35 m → 照舊助跑 1.2 m；不夠但扣掉 0.15 m 邊界還有 ≥ 0.6 m → 縮短助跑；更短 → **站著起爬**：只走到起點前 0.1 m 的位置。
  - 站著起爬時方向差超過 12 度，先**原地轉身**（不寫走路輸入，只停下並轉向），最多 2.5 秒，超過記 `turnInPlaceTimeout`。
  - Vault 不受影響（仍需要助跑的跑步步態）。
  - Vault／Climb 的開始與結果記錄多了 `start`：`room`（後方長度）、`leadIn`、`standing`、`turnSeconds`。
- **跟隨目標：**
  - 「跳過」只在一般路線真的到得了你身邊時才成立（吸附點離你 1 m、高度 0.6 m 內）；你在箱子上就不會再跳過 Climb。
  - 你不在一般 NavMesh 上（箱子上、車廂裡）時，跟隨者走到你最近 40 個足跡點中、最新一個在 NavMesh 上且著地的點（`standIn`），到了（1.5 m、高度 1 m 內）就停下等你，不會再去爬車頂。
  - 欠的步驟入口不在 NavMesh 上時，往前找同一條鏈的第一步（最多 4 步）從那裡開始做；箱子的第二段 Climb 會從第一段開始做，Climb → Climb → DropDown 一次做完。`v2.trail.cross` 多了 `headOf`。
  - 準備點只用和入口高度差 0.6 m 內的足跡點，不會在箱子下面的地面準備。
- **測試工具：**
  - 準備路線只有一部分（partial）就立刻記失敗（`stagingRoute:partial`），不再白等 11.6 秒。
  - 被告知停下、或已經到達走路目標的跟隨者不算卡住。
- **Agent：** 接新的足跡步驟前先清掉舊的計畫邊，不會把新步驟記成失敗。
- **版本字串一致：** RC172a 漏改診斷記錄的版本（記錄檔頭寫成 RC171i），這版三處一起改成 RC172a2，並加檢查確保三處一致。
- **分析報告：**
  - RC172a 一節只計算第一次開始跟隨之後的示範（之前的另外列出）；記錄器對同一條舊 edge 5 秒內的重複記錄合併成一筆。
  - 新增 RC172a2 一行：`standIn` 決策次數、從鏈的第一步開始的次數、站著起爬／縮短助跑的次數。

**離線驗證**
- RC169 QA 第 36 節，共 1036 項全過，涵蓋：
  - 後方長度的量法、助跑長度（1.2 m／縮短／站著）、站著起爬的到位條件、原地轉身；
  - 用 RC172a 那局的數字：第二段 Climb 站在起點前 0.23 m、方向差 54 度 → 轉身後不用走就能起爬；
  - `Reaches`（你在箱子上：差 1.1 m，不算到得了）、`standIn`、`Arrived`；
  - 用那局箱子的三筆示範（82／83／84）驗證鏈的第一步，以及從第一步開始 Climb → Climb → DropDown 每步都在 2 m 內接上；
  - Agent／測試工具接線的固定檢查、三處版本字串一致、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移的舊檢查（都有註解，沒有刪除）：版本字串 RC172a → RC172a2（RC169 一項、Test-Ingress 兩項）；MotionDriver.Stop 呼叫數 3 → 4（多了原地轉身）；RC170 的「EFT 動作期間不寫輸入」改成允許原地轉身（只停下與轉向，進入動作那一刻就關掉）；RC172a 的測試工具卡住條件多了 `waitsAtTarget`。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172a2-SPT416`，raid 記錄檔頭也應是 RC172a2。
2. 準備同 RC172a：帶 PIT 隊友進 Interchange，F12 `07` 設 TestBotsOnly、打開 `01`、`06 Target Mode` 設 **FollowPlayer**，產生 1～2 個測試 Bot 後按 Num8。
3. 每個項目至少 3 次：
   - **箱子**爬上去（Climb → Climb）再跳下（DropDown）；
   - **箱型車反向**（從另一側蹲著穿過）；
   - 箱型車正向、車頂照舊各走幾次，確認沒有退步。
4. 驗收（分析報告 RC172a 一節與 RC172a2 一行）：
   - 箱子鏈、箱型車反向各 ≥ 3 次全部通過；
   - 箱子鏈應看到「站著起爬」或「縮短助跑」與「從鏈的第一步開始」；
   - 跟隨者不再去爬車頂；
   - `test.stuck` 0；洩漏、零輸入違規 0；
   - Core v2 跟上率不低於舊版隊友。

## RC172a：Core v2 沿玩家足跡跟隨（依 `docs/CoreV2-RC172-DesignReview_zh-TW.md` 3.1／3.2／4.1 實作）

**為什麼做這個**
- RC171i 那局 PIT 隊友全部正常通過，靠的是舊核心「沿你的足跡、照你這局的示範做一遍」。
- Core v2 的 Agent 只會走路線上剛好經過的 link，不會主動照著你的足跡走；箱子鏈、出口不在 NavMesh 上的 link 都走不了。
- 複審的結論是先做「足跡優先」（trail-first），而且先只給 F12 測試 Bot 用，PIT 隊友完全不動。

**這版做了什麼**
- **讀你的足跡（唯讀）：** 新的橋接只讀舊記錄器的足跡點（約每 0.55 m 一點）和這局的示範（Climb、DropDown、WalkThrough、Jump…），不寫入、不存檔。舊的學習資料不受影響。
- **每個跟隨者有一個游標：** 記住自己已經走到你足跡的哪一點。
  - 游標只往前、不會越過還沒做的示範的起點。
  - 「欠的示範」= 在游標之後、而且你已經做完的示範。
- **每 1～2 秒決定一次（PIT 1.1.2 的節奏）：**
  - 有欠的示範：
    - 一般 NavMesh 可以直接走到你身邊，而且路長不超過足跡長 × 1.3 + 5 m → **跳過**（像平地走過去就好）。
    - 這一步做不了（擱置的記錄、同類連續失敗冷卻中）→ **追你**（照一般路線，看得到已發佈的 link）。
    - 其他 → **照你的示範做一遍**。你停在障礙物另一側 4 m 的情況也一樣會做（上一局 36% 的情況）。
  - 沒有欠的示範：離你 5 m（高度差 1.75 m）以內就停下，否則走到你身邊。
- **要做的那一步：**
  - 這局已經發佈、同一個方向、兩端都在 1.5 m（高度 0.6 m）內的 link → 直接用它。
  - 否則用你的示範臨時建一條邊（**不發佈**，不會出現在任何路線上），參數走匯入器同一套（Vault／Climb 需要原生參數；WalkThrough 用你的足跡當走道，用你走過去時最低的姿勢，所以蹲著過的會蹲著過）。
  - 入口不在 NavMesh 上時，先走到入口前 4 m 內最後一個在 NavMesh 上的足跡點。
  - 同一筆示範失敗兩次就不再試，改成追你。
- **連續動作（鏈）：**
  - 做完一步後，如果下一筆欠的示範入口在 2 m（高度 1.5 m）內 → Agent 不放手，直接接著做下一步（箱子的 Climb → Climb → DropDown）。
  - 落地點不在 NavMesh 上、附近也沒有下一步 → 沿你的足跡走回 NavMesh（最多 15 m）再交還。
  - 其他 → 照常交還。
- **F12「06 Target Mode」新增 `FollowPlayer`：**
  - 選好測試 Bot 後按 Num8，它們就開始跟你。按 Num9 清除。
  - 在你身邊 6 m 內等你的 Bot 不算卡住（不會被測試工具的防卡機制處理）。
- **記錄：**
  - `v2.trail.cross`／`skip`／`chase`／`decision`／`result`／`chain`／`edge`／`refused`／`summary`，以及 `v2.agent.trail`。
  - `v2.agent.result` 多了 `chained`（鏈的下一步）和 `chainGap`（交接秒數）。
  - `test.result` 多了 `follow`。
  - 分析報告新增「RC172a」一節：每筆示範舊版隊友有沒有跟上、Core v2 有沒有跟上、各花多久，以及驗收數字。

**離線驗證**
- RC169 QA 第 35 節，共 1019 項，涵蓋：
  - 游標、欠的示範、鏈的下一步（記錄器可能重疊 2 點）；
  - 跳過規則、決策表、做完後的三種去向、走回 NavMesh 的走道；
  - 臨時邊（Climb 有／沒有原生參數、蹲姿 WalkThrough、Jump、跨距過大、未知種類）；
  - 模擬一個跟隨者走完 Interchange 箱子鏈（Climb → Climb → DropDown，中間不交還）；
  - Agent／測試工具接線的固定檢查；橋接不寫入舊資料；`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移的舊檢查（都有註解）：版本字串 RC171i → RC172a（RC169 一項、Test-Ingress 兩項）；RC168 固定的測試工具 `Issue` 簽章多了 `plain` 參數（一項）。沒有刪除任何檢查。

**限制**
- 足跡由舊記錄器產生，它只在有 PIT 隊友的突襲中運作，所以測試時要帶 PIT 隊友。
- PIT 隊友本身不受影響（RC172b 才會讓 Core v2 接手 PIT 隊友，而且預設關閉）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC172a-SPT416`。
2. 準備：帶 PIT 隊友進 Interchange。F12：`07 Core v2 範圍` 設 TestBotsOnly，打開 `01`，`06 Target Mode` 設 **FollowPlayer**。
3. 在你附近產生 1～2 個測試 Bot（Num7），選好後按 **Num8**，它們開始跟你。
4. 每個項目至少走 3 次：
   - **箱型車**蹲著穿過去（兩個方向都走）；
   - **箱子**爬上去（Climb → Climb）再跳下（DropDown）；
   - 平地走一段、繞一點路（測「跳過」）；
   - 在障礙物另一側停下等（測「離你 4 m 但還是要做」）。
5. 驗收（分析報告 RC172a 一節）：
   - Core v2 跟上率不低於舊版隊友 10 個百分點以上；每條邊 ≥ 3 次時成功率 ≥ 90%；
   - 示範到開始的延遲中位數不比舊版慢 1 秒以上；
   - 箱型車反向、箱子鏈各 ≥ 3 次全部通過；
   - 鏈的交接 p90 ≤ 0.2 秒；
   - `test.stuck` 0；其他章節的洩漏、零輸入違規 0。

## RC171i：舊版隊友的蹲姿由姿勢守衛保住、Climb 承諾接上本局的示範（分析 `20261116-211435-926-Interchange-g2`）

**這局發生什麼事（Interchange 箱型車 Cargo_Gazel）**
- **箱型車蹲姿 WalkThrough 全部失敗，原因是姿勢被別人改回站姿。**
  - BT 每一幀都要求姿勢 0（蹲），但失敗的那幾段時間，隊友的 PoseLevel 一直是 1.00；在車頂下是 0.59／0.67。
  - 例如 Chris 在 181～185 秒、244～251 秒、294～305 秒、322～337 秒，以及 432～441 秒。
  - 舊核心的蹲姿閘門規則是「PoseLevel 高於要求 + 0.05 就原地等（輸入為零）」，所以隊友站在入口不動，直到 3 秒看門狗判失敗。
  - 有另一個模組在 BT 之後把姿勢寫回站姿（SAIN／PIT／EFT 本身都有可能）。這局的記錄看不出是誰，所以這版會在守衛擋下時記下來源。
- **附近的 Climb + Climb + DropDown、Climb + WalkThrough + DropDown 也失敗，原因是承諾與這局的示範對不上編號。**
  - 隊友跟著你的足跡走到攀爬入口時，被鎖定的是已經實證過的 Climb #4／#3。
  - 但你這局的攀爬被記成新的候選（#4 的影子候選，或同位置的新 Climb：示範 24、26、29）。
  - 舊核心要求「承諾的那條邊這局要有一筆示範」，找不到就拒絕：`automaticProbeRequiresRecordedCommitment` 共 43 次。
  - 所以隊友從沒爬上去，最後被傳送（`automaticRecoveryTeleportCompleted` 11 次）。
  - Chris 在 365 秒的 DropDown #9 失敗是下游結果：他根本沒爬上去。
  - Ghost 在 456～464 秒走完一次鏈（chain 38），證明鏈本身可以走。
- LogOutput.log 沒有 BT 的例外。

**這版做了什麼**
- **舊版隊友的蹲姿也走 RC171h 的姿勢守衛：**
  - 舊核心要求蹲下時，改由守衛保住姿勢。
  - 期間其他模組想把隊友改成站姿，都會被擋下，值先記著。
  - 隊友的 WalkThrough 不再要蹲（或 0.5 秒沒有再要求）就結束；結束時寫回被擋下的最後一次要求，沒有就站起來。
  - Core v2 Agent 的守衛優先；Core v2 的重置不會動到舊版隊友的守衛。
  - 守衛沒裝上時，維持舊的寫法。
- **Climb 承諾接上這局的示範：**
  - 承諾的那條邊這局沒有示範時，會在最近 12 筆示範裡找同一次攀爬，條件是：
    - 30 秒內、同種類；
    - 是承諾邊的影子候選，或兩端都在 1 m、高度差 0.6 m 以內；
    - 還沒被處理過。
  - 找到後，承諾改綁那一筆示範，用已實證的那條邊執行。
  - 記錄為 `capabilityCommitmentEpisodeAliased`。
- **記錄：**
  - `v2.follower.pose` 每次蹲姿兩行：`held`，以及 `restored`。`restored` 帶擋下次數，`refusedBy` 是**被擋下的寫入者**，這就是上一局看不到的那個模組。
  - `capabilityCrouchPostureAcquisition`／`capabilityCrouchMotion` 多了 `poseGuarded` 和 `guardRefusals`。
  - 分析報告新增「RC171i」一節，每一局都會出現。

**離線驗證**
- RC169 QA 第 34 節，共 995 項，涵蓋：
  - 舊版隊友守衛的保持、跳過、恢復規則；
  - 20／60／144 fps 下「有站姿寫入者」的模擬：沒有守衛永遠蹲不下去，有守衛 1.5 秒內蹲好；
  - 承諾對應的每個邊界（影子候選、同位置、超過 30 秒、種類不同、距離或高度超出）；
  - 守衛 patch、Tick／重置、執行路徑的固定檢查；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移的舊檢查（都有註解）：版本字串 RC171h → RC171i（RC169 一項、Test-Ingress 兩項）。沒有刪除任何檢查。

**用箱型車測 Scav（F12 測試 Bot，Core v2）要知道的事**
- 這局 Core v2 發佈的蹲姿 link 只有一條：**#7，從車尾往側門方向**。反方向沒有 link，所以測試要從車尾那側產生、目標設在側門外。
- 車頂那條 Climb #3／DropDown #5 也有發佈，但只有路線需要經過車頂時才會走。
- 箱子那條 Climb + Climb + DropDown 鏈 Core v2 還不能走：入口的 link #4 出口不在 NavMesh 上，中段的 Climb 和 DropDown 沒有匯入（沒有穩定落點）。
- 測試 Bot 的蹲姿在 RC171h 已經由守衛處理；這是第一次在真的蹲姿通道上驗收。

**還沒做**
- 誰把隊友改成站姿：要看下一局 `v2.follower.pose` 的 `refusedBy`。如果是 SAIN 或 PIT，RC173 的轉接器會改成直接協調。
- 蹲姿 link 不做雙向（需要你從另一側示範一次）。
- 箱子鏈的中段匯入。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171i-SPT416`，而且沒有 `[BT][PoseGuard] patch ... failed／missing`。
2. 舊版隊友（PIT）：帶隊友在箱型車蹲著穿過去。
   - 預期：隊友到入口蹲下、穿過、出去後站起來。
   - 分析報告 RC171i 一節的「Follower crouch holds」應大於 0，「at PoseLevel > 0.95」應接近 0，`refusedBy` 會列出被擋下的模組。
3. 箱子鏈：帶隊友爬上箱子再跳下。
   - 預期：`automaticProbeRequiresRecordedCommitment` 明顯減少，出現 `capabilityCommitmentEpisodeAliased`，傳送次數減少。
4. Scav 測試（F12）：`07 Core v2 範圍` 設 TestBotsOnly，打開 `01`。在車尾後幾公尺產生測試 Bot（Num7），目標設在側門外（Num8）；或用逐條測試（Num6，`16` 填 `7`）跑 ≥ 10 次。
   - 驗收：通過率 ≥ 90%、`lost` 0、`bypasses` 0、恢復 100%。

## RC171h：Core v2 測試 Bot 的蹲姿步態（依路線圖「RC171h」一節實作）

**背景**
- RC171g 的實機（`20261116-195646-897-bigmap-g2`）確認：隊友整局沒有蹲下，舊版 301 被擱置，`KeptCrouchPassages` 是 0，沒有發現新的問題。
- 之前 Core v2 遇到「站著過不去」的通道一律不發佈（`crouchRequired`），只有舊版 PIT 隊友會蹲。PIT 隊友切到 Core v2（RC172）之前，Core v2 要先會蹲，否則切換後會少一種能力。

**這版做了什麼**
- **蹲姿 link：** 站著過不去的蹲姿 WalkThrough 不再擋下，改發佈成蹲姿 link，放在 NavMesh area 26（Walk 30、Drop 29、Vault／Climb 28、Jump 27 不變）。
  - 只有 F12 測試 Bot 看得到，而且只在牠的 Agent 會接手時才看得到。
  - 成本比一般 Walk 高（以 0.8 速度計時，再加 2），只有真的省路時才會走。
- **蹲著走：** Walk 執行器多了姿勢條件（照舊核心的規則）：
  - 往入口走（Approach）時就開始蹲，關掉衝刺；
  - 入口前 0.3 m 有一道閘門：身體還沒蹲到位就停下來等，最多 1.5 秒；超過算 `postureNotReached`（沒有嘗試，仲裁者重新排位）；
  - 走的時候速度最多 0.8；蹲到位以後姿勢升高超過 0.5 秒算 `postureLost`；
  - 牆壁檢查和車道檢查改用蹲下的身體大小；
  - 走過出口就站起來。
- **姿勢守衛：** 蹲著的期間，其他模組（SAIN、ORBIT、PIT、EFT 自己）想改姿勢都會被擋下，值先記著；結束時寫回最後一次要求的姿勢（沒有就回到接手前的姿勢）。所以是延後，不是丟掉。
  - EFT 不會讓身體在低矮處站起來，所以恢復時不會撞頭。
  - 任何離開方式（正常通過、失敗繞路、重置、例外）都會恢復姿勢。
  - 如果姿勢在守衛沒擋任何東西的情況下被改掉（有人繞過守衛），本局所有 Bot 都看不到蹲姿 link，並記錄 `v2.pose.bypass`。
- **F12 新選項 `17 以蹲姿走Walk Link`：** 打開後，測試 Bot 走**每一條** Walk link 都用蹲姿步態。目前還沒有真的蹲姿通道，用這個驗收。
- **記錄：**
  - `v2.agent.pose`：hold（開始蹲）、reached（蹲到位，花了幾秒）、notReached、lost、restored（恢復成多少、擋下幾次）；
  - `v2.pose.bypass`；
  - `v2.agent.crossing／result／failure` 多一個 `posture` 欄位；`v2.agent.summary` 多一個 `posture` 區塊；
  - `link.publish` 的 `byClass` 會有 `CrouchWalk`，另外列出沒發佈的蹲姿通道數和「平面 NavMesh 已經連通」的數量；
  - 分析報告新增「RC171h: crouch gait」一節，直接列出驗收數字。

**離線驗證**
- RC169 QA 第 33 節（共 976 項），涵蓋：
  - 姿勢規則的每個邊界（蹲到位、閘門、1.5 秒、0.5 秒、速度上限、恢復的優先順序、繞過判定）；
  - 20、60、144 fps 的模擬蹲走；
  - area 26 與類別遮罩、成本、冷卻；
  - 守衛的 patch、每一條釋放路徑都會恢復姿勢；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移的舊檢查（都有註解）：零輸入原因從 2 種變 3 種（多了蹲姿閘門）、`ExecutorAreasMask` 多 area 26、`HintClassMask` 0xF → 0x1F、Core v2 不再用 `crouchRequired` 擋下蹲姿通道。沒有刪除任何檢查。
- 離線測試沒有 Unity 物理，EFT 實際蹲下的速度要看實機。

**還沒做**
- PIT 隊友仍由舊核心蹲（RC172 才切換）。
- SAIN、ORBIT 轉接器的姿勢檢查、公開 API `IsPostureHeld`（RC173）。
- 姿勢區（平面 NavMesh 已經連通的蹲姿通道）只計數。
- 學習檔的永久清理建議清單、連鎖動作、被困偵測 `v2.stranded`。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171h-SPT416`，而且沒有 `[BT][PoseGuard] patch ... failed／missing`。
2. F12：`07 Core v2 範圍` 設 TestBotsOnly，打開 `01 啟用測試工具` 和 `17 以蹲姿走Walk Link`。
3. 在一條 Walk link（WalkThrough）入口前幾公尺產生測試 Bot（Num7），目標設在出口後面（Num8）。
   - 預期：Bot 往入口走時蹲下，到入口通常已經蹲好；蹲著走過去；過了出口站起來，接著照原路走。
   - 也可以用逐條測試（Num6，`16` 填 `walk` 或編號），一次跑多條。
4. 驗收（看分析報告的 RC171h 一節）：強制蹲姿通過 ≥ 20 次、蹲到位 p90 ≤ 1.0 秒、恢復 100%、`lost` 0、`bypasses` 0；Walk、Drop、Vault／Climb、Jump 的逐條結果不比 RC171g 差。
5. 如果你示範了一處真的站著過不去的通道：`Data/CoreV2/bigmap.learningaudit.json` 的 `KeptCrouchPassages` 會列出它，`link.publish.byClass.CrouchWalk` 會是 1 以上。關掉 `17`，用逐條測試填它的編號跑 ≥ 10 次。

## RC171g：只有站著真的過不去才算蹲姿通道（分析 `20261116-165636-018-bigmap-g2`）

**這局發生什麼事**
- 閘門在 #298 房間擋下了 11 段蹲姿示範（`crouchNotNeeded` 7、`crouchTooShort` 2、`crouchNotMoving` 1 等）。
- 只有一段沒擋下：208 秒那段 2.35 m 的蹲走，(623.03, -126.91) → (622.14, -124.73)，中間穿過一道門。它被存成舊版 edge 301。
  - 存下的那一刻，舊版就把它當成本局可用的路線。Chris 在 208.4 秒、Ghost 在 212.7 秒都蹲著走過去。
  - 你在 206 秒還在蹲著走的時候，舊版就先替兩個隊友預約了這條路。
- 之前的 #245、#246 這局進場時都已經被擱置，這次和它們無關。

**為什麼沒擋下**
- 閘門放行時不會記錄原因，所以這次只能用排除法：
  - 速度 0.83 m/s、長度 2.35 m，不是原地蹲，也不是太短；
  - 兩端都在 NavMesh 上，你在門兩側走的其他段落 NavMesh 都是直線可走；
  - 剩下唯一的可能：沿著你蹲著走的路線，站著的身體（半徑 0.25 m）擦到了門框或家具邊角。
- RC171d～f 的規則是「你走的那條線站著會撞到，就算需要蹲」，沒有問「旁邊有沒有站著走得通的路」。
- 存檔裡這筆的路線只剩起點和終點，下一局進場檢查會改用直線，同樣會被判成「需要蹲」，隊友會再蹲。

**修正**
- 「需要蹲」改成：沿你走的路線**和** NavMesh 路徑，站著的身體都會撞到（或 NavMesh 根本沒有完整路徑），才算蹲姿通道。
  - 只是你自己的路線擦到東西、NavMesh 路徑站著走得過去：判成 `crouchNotNeeded`（站著的 DropDown／WalkThrough 判成 `navMeshWalks`）。
  - NavMesh 路徑沿著 bot 的路線檢查，身體半徑用 0.2 m（NavMesh 本身已經離牆一個 agent 半徑）。
  - 真的要蹲著鑽的地方（頭頂有東西、NavMesh 也穿過那裡，或 NavMesh 要繞很遠）照樣保留。
- 錄製閘門、進場檢查、Core v2 都用同一套規則。
- 結果：edge 301 下一局進場應該會被擱置（`crouchNotNeeded`，detail 會寫 `clear along the NavMesh path (the lane hits something)`），隊友不會再在那道門蹲下。這一點要等實機確認，離線測試沒有 Unity 物理。

**新的記錄**
- 閘門保留一筆示範時，寫 `learning.intake.kept`（每局最多 60 筆），裡面有原因：
  - `endNotOnNavMesh`：端點不在 NavMesh 上；
  - `noNavMeshPath`：NavMesh 沒有完整路徑；
  - `steepPath`：NavMesh 路徑有很陡的一段（台階）；
  - `navMeshDetour`：NavMesh 要繞很遠；
  - `standingBodyBlocked`：站著沿路線和 NavMesh 路徑都會撞到（真的要蹲）。
- `Data/CoreV2/bigmap.learningaudit.json` 新增 `KeptCrouchPassages`：進場檢查後還保留的蹲姿通道和原因。隊友只會在這些地方蹲下。
- 分析報告新增「閘門保留的示範」和「保留的蹲姿通道」兩行。

**離線驗證**
- RC169 QA 第 32 節（共 928 項），涵蓋：
  - 站姿規則的每一種組合；
  - edge 301 的實際數字（門框 vs. 低矮通道）；
  - 每一種保留原因；
  - 閘門、進場檢查、Core v2 的接線；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 沒有遷移或刪除任何舊檢查。

**還沒做**
- 蹲姿目前只有舊版 PIT 隊友會做。Core v2 沒有蹲姿步態，需要蹲的通道一律不發佈，路線圖 RC172～RC176 也沒有這一項。（RC171h 已補上測試 Bot 的蹲姿步態。）
- 學習檔的永久清理建議清單、連鎖動作、被困偵測 `v2.stranded`（同 RC171f）。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171g-SPT416`，而且沒有任何 `not installed`。
2. 打開 `Data/CoreV2/bigmap.learningaudit.json`：
   - `Records` 裡應該有舊版 301（key `c90ef1e8…`），`crouchNotNeeded`；
   - `KeptCrouchPassages` 列出還保留的蹲姿通道。如果有哪一筆你覺得站著明明過得去，告訴我它的 link 編號。
3. 帶隊友走 #298 房間和那道門 (622～623, -124.7～-127)，看他們是不是站著走過去。
4. 在房間裡蹲著走幾段，包括貼著門框走：都不應該被學到。如果有被學到，log 會有 `learning.intake.kept`，裡面寫著原因。

## RC171f：蹲姿檢查改沿著實際走過的路線（分析 `20261116-160849-581-bigmap-g2`，另外對照 `20261116-155800-361-bigmap-g2`）

**樓梯：正常**
- 19 條樓梯 DropDown 都被擱置（`DropDownsHeld` 19）。
- (606, -127)：你在樓上（y 4.67）待到 359 秒，隊友就留在樓上陪你。你下樓後，Chris 3 秒、Ghost 約 5 秒就用一般 NavMesh 走到樓下，沒有做 DropDown 動作。
- (634, -131)：兩個隊友都在 2～3 秒內跑下樓梯，沒有卡住。
- (-147, -18)：Ghost 和 Chris 1～2 秒就下去了。
- 真的台階還是照常往下跳：(-142, 11) 的 DropDown（舊版 119，原生成功 126 次）和 (-142, 1) 的 DropDown（舊版 43）都由兩個隊友原生跳下成功。審查沒有判定它們。
- 你在 (634, -131) 再跑下樓梯的 2 段，又被閘門擋下，沒有學。
- 分析報告原本寫「隊友本來要走的樓梯 DropDown」，其實那 19 筆都在 131.5 秒同一次路線掃描時記下，只代表被檢查過。報告的說法已經改正。

**蹲下跟隨：不正常，是 RC171d 檢查的漏洞**
- 隊友蹲下的地方是 #298 那個房間的 L 形路線：(618.6, -125.2) → 轉角 (621.2, -125.5) → (622.5, -127.6)，舊版 302（Core v2 link #245）。
  - Ghost 在 196.9～204.3 秒、Chris 在 204.8～214.7 秒蹲著走過去；Ghost 在 250.6 秒又蹲了一下。
- 這筆是在你上一局（`155800`，你沒有傳的那局）125.7 秒學到的：你在那個房間蹲著繞了一個 L 形，舊版把整段 4.69 m 記成一筆蹲姿 WalkThrough。
- 為什麼閘門沒擋：
  - 「站著的身體塞不塞得進去」原本是沿著兩端之間的**直線**檢查。
  - 這條直線切過房間的轉角，碰到牆或家具，被判成「站著塞不進去」，就當成真的要蹲著鑽的通道保留下來。
  - 實際上你走的路線站著完全塞得進去（RC171d 那局同一條路線分成兩段直線時，都被判成 `crouchNotNeeded` 擋下）。
- 進場檢查也是同一個原因，沒有擱置它。

**修正**
- 站著的身體改成沿著你**實際走過的路線**檢查：
  - 用舊版記錄的走廊取樣點：起點 → 中間的取樣點 → 終點；
  - 每 0.25 m 檢查一次，最多 120 次。
- 錄製閘門、進場檢查、Core v2 都改用同一條路線（Core v2 用匯入的 WalkLane）。
- 沒有走廊取樣點的紀錄（DropDown 等）照舊用直線。
- 結果：
  - link #245 下一局進場就會被判成 `crouchNotNeeded`，隊友不會再在那裡蹲下；
  - 以後蹲著繞過家具的路線也不會再被學到；
  - 真的要蹲著鑽的通道（頭頂有東西），沿著路線一樣會撞到，照樣保留。

**記錄**
- 判定細節多了 `along the lane`（沿路線檢查）。
- 分析報告新增「隊友為哪條 link 蹲下」（隊友、時間、舊版 edge id），下次可以直接看出來。

**離線驗證**
- RC169 QA 第 31 節（共 917 項），涵蓋：
  - 什麼時候沿路線檢查、檢查次數的邊界；
  - #298 房間 L 形路線的實際數字；
  - 錄製閘門、進場檢查、Core v2 都傳入路線；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 遷移 1 項 RC171d 檢查（閘門呼叫多了路線參數，已加註解），沒有刪除任何檢查。

**這版還沒做（下一版）**
- 學習檔的永久清理建議清單（只寫 `Data/CoreV2`，不改 `Data/Learning`）。
- 連鎖動作：上一條 link 走完直接接 Jump 的助跑。
- 被困偵測 `v2.stranded`、路線檢查強制化、一般 Bot 的 Jump 開關。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171f-SPT416`，而且沒有任何 `not installed`。
2. 打開 `Data/CoreV2/bigmap.learningaudit.json`：應該有 link #245（舊版 key `0f8a0d80…`），`crouchNotNeeded`、`along the lane`；`WalkThroughsSetAside` 應該是 21 左右。
3. 帶隊友再走一次 #298 房間（618～623, -125～-128），看他們是不是站著走過去。
4. 在房間裡蹲著繞過家具走一段：不應該再被學到（log 會有 `learning.intake.refused`、`along the lane`）。
5. 每局的 jsonl 都請傳回來（包括中間的局），這次的問題就是發生在沒傳的那一局。

## RC171e：樓梯 DropDown 本局擱置（分析 `20261116-150657-952-bigmap-g2`）

**上一局（RC171d）的結果**
- 閘門有裝上，這局拒絕了 7 筆示範：
  - 你在 #298 房間蹲著走的 3 段（2.1～3.2 m，站著的身體塞得進去、NavMesh 直線可走）；
  - #298 那條 0.44 m 用站姿又走了 2 次；
  - (634, -131) 用 Sprint 跑下樓梯的 2 段（每段 2.1～2.3 m 下降 1.1～1.4 m）。
- 學習檔進場 297 筆、離場存檔 297 筆，沒有新增任何一筆。
  - 舊版仍然會印 `playerNaturalDropDownLearned`，但那 2 筆其實被閘門擋掉、沒有存。分析報告現在會標出來。
- 進場檢查 188 筆，判定 39 筆：
  - 17 筆蹲姿 WalkThrough；
  - 3 筆站姿 WalkThrough（樓梯底部）；
  - 19 筆 DropDown。
- 20 筆 WalkThrough 這局被擱置。你走過 #298（舊版 297）和 #221（舊版 296）時，兩個隊友都沒有拿到可執行的步驟，所以沒人再蹲下，也沒有卡住超過 8 秒。

**逐筆確認沒有誤判**
- 17 筆蹲姿：全部在平地（宿舍二樓 y 7.8、(197, 31)、(19, -26) 等），站著的身體塞得進去，NavMesh 路徑等於直線長度。
- 19 筆 DropDown 都是一整串樓梯：
  - (163, 22～26) 4 筆；
  - (-147, -18) 6 筆；
  - (-39, -13) 和 (-39, -8)；
  - (606, -126) 3 筆；
  - (220, -175)；
  - (634, -131) 2 筆，舊版自己也把這裡判成「一般 NavMesh 的 DropDown」。
- 兩端直線坡度 21～48°，NavMesh 路徑只比直線長 0.1～1.3 m。
- (-6, 0.7, 10) 一帶真正的台階邊緣沒有被判定。
- 站姿 WalkThrough #165 雖然原生成功 37 次，但它是 (163, 26) 樓梯底部 0.5 m 的一步，NavMesh 路徑 1.5 m 就能走到。擱置後隊友直接走 NavMesh。

**修正**
1. **樓梯 DropDown 本局擱置：**
   - 舊版沒有 DropDown 的「本局否決」清單，所以 RC171d 只能列在報告裡。
   - 現在在舊版「這個隊友是否隔離這條 link」的檢查（`IsFollowerTraversalEdgeQuarantined`，路線選擇和路線任務步驟都會問它）後面加了 Harmony postfix。
   - 被判定為 `navMeshWalks` 的 DropDown，這局對每個隊友都回答「已隔離」，隊友就直接走 NavMesh 下樓梯。
   - 只存在這一局（每局進場時清空、重新檢查），不寫檔、不停用。
   - 第一次有隊友本來要走它時，會記一筆 `learning.audit.held`。
2. **真的台階不會被當成樓梯（安全網）：**
   - 如果 NavMesh 路徑裡有一段坡度超過 50°、高低差超過 0.5 m，那是烘焙進 NavMesh 的跳下連結，不是樓梯。
   - 這種紀錄一律保留（錄製閘門、進場檢查、Core v2 都一樣）。
   - 用這局的路徑長度估算，最陡的樓梯 (606, -126) 約 47°，仍在門檻內，應該照樣被擱置。如果下局 `DropDownsHeld` 明顯少於 19，代表安全網保留了某些樓梯，請把報告傳給我。

**記錄**
- `learning.audit` 多了 `dropDownsHeld`；`bigmap.learningaudit.json` 多了 `DropDownsHeld`。
- `learning.audit.held`：每條被擱置的 DropDown，第一次有隊友本來要走它的時間。
- 分析報告的 RC171d／RC171e 一節：擱置的 DropDown 數量、隊友本來要走的那幾條，以及舊版「學到了」但其實被擋掉的行數。

**離線驗證**
- RC169 QA 第 30 節（共 911 項），涵蓋：
  - 陡坡段的每個邊界，以及這局樓梯的實際數字；
  - 陡坡時台階保留、蹲姿原地照樣判定；
  - RC171d 的判定結果完全不變；
  - 哪些 DropDown 會被擱置；
  - postfix 只改被擱置的 link、每局清空、不寫檔不停用；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 沒有遷移或刪除任何既有檢查。

**這版還沒做（下一版）**
- 學習檔的永久壓縮：再看一兩局沒有誤判之後做。只會在 `Data/CoreV2` 產生建議清單，不直接改 `Data/Learning`。
- 連鎖動作：上一條 link 走完直接接 Jump 的助跑，不用先停下。
- 被困偵測 `v2.stranded`，以及「被困一次就隔離那一條 link」。
- 路線檢查強制化（前方有實體就不嘗試）。
- 一般 Bot 的 Jump 開關。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171e-SPT416`，而且沒有 `not installed`（`RC171d learning intake gate` 或 `RC171e learning audit DropDown hold`）。
2. `Data/CoreV2/bigmap.learningaudit.json` 的 `DropDownsHeld` 應該是 19 左右。
3. 帶隊友跑下這些樓梯：(606, -126)、(634, -131)、(-147, -18)、(163, 24)。看隊友是不是照一般走路下樓，不再做 DropDown 的動作或卡在樓梯上。
4. 找一個真的台階往下跳（例如 (-6, 0.7, 10) 一帶），確認隊友還是會跟著跳下去。
5. 把 `LogOutput.log` 和這局的 jsonl 傳回來。

## RC171d：學習資料把關與自動清理（分析 `20261116-135548-397-bigmap-g2`）

**上一局（RC171c）的結果**
- Jump：12/12 成功（100%）。#89 三次都從 #197 的坡上（4.0 m）開始助跑；落在另一側 1 次、高起平台 4 次、不穩落地 0 次。
- 逐條測試 4/4 通過。
- 沒有任何一次因為 legacyRecovery 而不讓路。
- 舊版隊友唯一的失敗：Chris 在 605 秒和 611 秒卡在 WalkThrough #298。

**學習資料裡不該學的東西**
1. **蹲下的 WalkThrough：**
   - 舊版錄製端只要你蹲著移動，就直接把那一段當成 WalkThrough 候選，完全不檢查 NavMesh 能不能走。
   - 這局學到的 #298：在房間裡蹲著移動 0.44 m，NavMesh 路徑本來就是 0.44 m。539 秒學到，Chris 605 秒和 611 秒都卡在它上面。
   - 另一筆：蹲著從樓梯走下去 5.2 m，樓梯每一段 NavMesh 都通。
   - 學習檔裡共有 17 筆蹲姿 WalkThrough（#204～#213、#216～#221 和 #298）：
     - 10 筆示範速度不到 0.3 m/s（0.00～0.29），就是蹲著站在原地；
     - 1 筆只有 0.44 m；
     - 另外 6 筆（0.4～0.8 m/s）要看現場 NavMesh 與頭頂空間才能判斷，交給遊戲內的檢查。
   - 隊友走這些 link 時會照著蹲下，這就是「莫名其妙的 Crouch」。
2. **樓梯被學成 DropDown：**
   - 跑下樓梯時腳會短暫離地，錄製端就記成 DropDown。
   - 例如 (606, -126) 的 #66、#68、#69：在 0.54～0.61 m 的距離裡下降 0.58～0.67 m，Sprint。RC171b 時 Chris 就卡在這個樓梯。
   - 舊版本身已經擋掉不少（這局 `playerNaturalDropDownRejected` 53 次），但還是有漏網的。
   - (-6, 0.7, 10) 一帶 1.1～1.27 m 的 DropDown 是真的台階邊緣，保留。

**修正（三層，都不改 `Data/Learning` 的檔案）**
1. **錄製閘門（不再學到）：**
   - 舊版學習的唯一入口 `RememberLearnedTraversalEdge` 前面加了一道 Harmony 檢查，新學和更新的紀錄都會經過。
   - 只檢查 WalkThrough 和 DropDown（Vault／Climb／Jump 是 NavMesh 做不到的動作，照常學）。
   - 拒絕的情況：
     - `crouchNotMoving`：蹲姿、示範速度低於 0.3 m/s；
     - `crouchTooShort`：蹲姿、不到 0.6 m；
     - `crouchNotNeeded`：蹲姿，但站著的身體塞得進去，而且 NavMesh 本來就走得到；
     - `navMeshWalks`：站姿的 WalkThrough／DropDown，站著的身體塞得進去，而且一般 NavMesh（藏起 BT 自己的 link）路徑完整、長度不超過「平面距離 × 1.6 ＋ 高低差 ＋ 0.5 m」，也就是樓梯和一般地板。
   - 一定保留的情況：端點不在 NavMesh 上（0.6 m 內、高低差 0.4 m 內，台階頂不會被投影到下面的地板）、路徑不完整或要繞遠路、站著會撞到東西（例如要蹲著鑽過的低矮通道）。
   - 判斷規則在 `LearningIntakePolicy`（純函式，離線測試），量測在 `LearningAudit`。
2. **每局自動清理已經學到的：**
   - 進場 3 秒後，把學習檔裡所有 WalkThrough／DropDown 用同一套規則檢查一次（每格 6 筆）。
   - 被判定的 WalkThrough：這局交給舊版自己的「本局否決」清單（runtime-only，從不存檔），隊友這局不會再走、也不會再蹲。
   - 被判定的 DropDown：舊版沒有對應的機制，只列在報告裡。
   - 清單寫到 `Data/CoreV2/bigmap.learningaudit.json`（每筆有 link 編號、舊版 id、原因、量測細節和座標）。
3. **Core v2 不發佈：**
   - 被判定的紀錄，驗證結果是 `learningAudit`。
   - 保留下來但站著塞不進去的蹲姿通道，驗證結果是 `crouchRequired`。Core v2 沒有蹲姿步態，這種只交給舊版隊友。

**為什麼不直接刪檔**
- 學習檔是唯讀的（舊版可能還在寫）。永久壓縮之後再做：先看幾局 `learningaudit.json` 確認沒有誤判。

**記錄**
- `learning.intake.refused`：每一筆被拒絕的示範（種類、原因、量測、座標、這局第幾筆）。
- `learning.audit`：進場檢查的結果（檢查幾筆、判定幾筆、各原因數量、這局擱置的 WalkThrough 數、DropDown 數、報告路徑、前 80 筆清單）。
- 分析報告新增「RC171d」一節：拒絕學習的示範、進場檢查結果、Core v2 沒發佈的紀錄。不論有沒有用測試 Bot 都會出現。

**離線驗證**
- RC169 QA 第 29 節（共 903 項），涵蓋：
  - 蹲姿判定、只檢查 WalkThrough／DropDown；
  - NavMesh 路徑長度規則的每個邊界；
  - #298、樓梯蹲走、示範速度 0.02 m/s、低矮通道、沒有步態資料的紀錄；
  - (606, -126) 的樓梯 DropDown、真的台階邊緣（要繞遠路、沒有路徑、台階頂不在 NavMesh 上、身體會撞到邊緣）；
  - 站著的身體檢查次數；
  - 閘門裝在學習入口、出錯時保留紀錄、清理不刪不停用不存檔、報告只寫到 `Data/CoreV2`、Core v2 驗證順序、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 沒有遷移或刪除任何既有檢查。

**這版還沒做（下一版）**
- 學習檔的永久壓縮（確認幾局沒有誤判之後）。
- 舊版 DropDown 的本局擱置（目前只列在報告裡）。
- 連鎖動作：上一條 link 走完直接接 Jump 的助跑，不用先停下。
- 被困偵測 `v2.stranded`，以及「被困一次就隔離那一條 link」。
- 路線檢查強制化（前方有實體就不嘗試）。
- 一般 Bot 的 Jump 開關。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171d-SPT416`，而且沒有 `RC171d learning intake gate not installed`。
2. 進場後打開 `Data/CoreV2/bigmap.learningaudit.json`，看被判定的紀錄是不是真的不該學（蹲姿原地、樓梯）。如果有真的台階或通道被誤判，告訴我它的 link 編號。
3. 帶隊友走到 #298 那個房間（622, 1.4, -126）附近和 (606, -126) 的樓梯，看隊友還會不會蹲下或卡住。
4. 自己試著蹲著走幾步、跑下樓梯：這些不應該再被學到（log 裡會有 `learning.intake.refused`）。真的台階往下跳、真的要蹲著鑽的通道還是要學得到。
5. 把 `LogOutput.log` 和這局的 jsonl 傳回來。

## RC171c：隊友讓路、斜坡助跑、跳過水管、落地後繼續走（分析 `20261116-122626-891-bigmap-g2`）

**上一局（RC171b）的結果**
- PIT Fireteam 1.1.2：橋接 `active`，契約 `active`，步態交給 PIT 自己的滯後；PIT 直接路徑判定 92 次、拒絕 9 次。PIT 更新的問題已解決。
- Jump：接手 33 次，起跳 26 次，成功 22 次＋1 次部分成功（已起跳的 85%）。
  - #88、#90、#96、#99、#100、#101、#104 都成功；#104 的高起平台、#99／#104 的落點都正常。
  - 逐條測試的競爭 link：隱藏 36 條、18 次因此改走正確路線。
- 碰撞讓路 55 次，其中 2 次走樓梯。

**你回報的四個問題，原因**
1. **Chris 碰到卻不讓位**（共 10 次玩家碰撞沒讓，時間在 499～593 秒和 947 秒）：
   - 讓位前會檢查「舊版恢復是否正在進行」。
   - 舊版的「終端恢復」旗標（`LearningV350TerminalRecoveryEligible`）在 490.5 秒（路線任務 12、WalkThrough 295）被設起來，到 990.8 秒才清掉。
   - 這 500 秒裡，實際控制移動的是一般 Follow（記錄裡 movementOwner 是 `Follow`），Chris 常常只是站在你旁邊 1.7 m 待命。
   - 只因為這個旗標還掛著，讓位就一直被判定為「舊版恢復中」而拒絕。
2. **#89 是「斜坡 WalkThrough ＋ Jump」嗎？是。學習資料沒有問題：**
   - #89：Sprint 跳 6.94 m，玩家原生成功 160 次。
   - WalkThrough #197：從坡底 (475.2, 4.22, -143.0) 衝上坡頂 (466.3, 5.87, -142.4)，Sprint 5.45 m/s，原生成功 40 次。**終點剛好就是 #89 的起跳點**，方向也一樣。#193／#195／#196 是同一個坡的 Run 版本。
   - 問題在 Jump 執行器：
     - 起跳點後方的 NavMesh 只有約 3.2 m（坡本身沒有 NavMesh，是學過的 lane），所以助跑被縮成 2.89 m。
     - 往回走到助跑起點時是背對跳的方向；要衝刺得先轉 180°（花 1.3～2.8 秒）。
     - 「1.5 秒內沒有進入衝刺就放棄」的規則從轉身前就開始計時，所以 7 次都是 `jumpCannotSprint noSprintState`，另外 2 次接近卡住。
3. **跳過水管後回頭找入口並算失敗（#102，3 次都這樣）：**
   - 水管很窄；玩家當初跳得比需要的遠很多（跳距 4.54 m）。
   - Bot 已經跳過水管，落在前方 1.33～1.35 m、和落地點同高的地面上。
   - 但「至少要前進一半跳距（2.27 m）」的規則判成 `jumpLandedShort`，仲裁就把它帶回入口，最後放棄。
   - #97 也有 1 次一樣（落在 2.03 m，需要 2.14 m）。
4. **落在障礙物上沒有順暢地繼續走（#101）：**
   - 落地後要等「著地且垂直速度 ≤ 0.4」連續 0.3 秒才會繼續；這段時間身體完全停住。
   - 在碎石／障礙物上這個條件一直不成立，就站著等滿 3 秒，結果每次花 6.1～6.3 秒。

**修正**
1. **讓位：** 只有「終端恢復旗標」而且移動權在一般 Follow 手上時，不再阻止讓位。
   - 真的在恢復（失敗策略、能力返回、生命週期恢復任務、低台階、跳躍落地）時仍然不讓。
   - 旗標掛著但移動權在 Recovery 手上時也仍然不讓。
   - 規則在 `YieldPolicy.LegacyRecoveryBlocksYield`（純函式）。
   - 舊版恢復本身、存活檢查（liveness）都沒改。
2. **Jump 助跑可以延伸到學過的 WalkThrough 上（斜坡）：**
   - 條件：一條已發佈的 Walk link，終點離起跳點 ≤ 0.75 m（高低差 ≤ 0.6 m），方向和跳的方向一致（dot ≥ 0.9），整條離跳的直線 ≤ 0.6 m。
   - 符合時，助跑可以往回延伸到它的起點（少 0.3 m）。
   - #89 會在 #197 的坡上用完整的 4～6 m 衝刺助跑，不再被截成 2.89 m。
3. **Sprint 助跑不再因為轉身而放棄：**
   - 「等衝刺」從身體轉到面向跳的方向（dot ≥ 0.7）才開始計時。
   - 接近起跳點（起跳提前量 ＋ 0.5 m 內）還沒進入衝刺：當成一次修正，從更遠的地方重新助跑（最多 2 次），不再直接失敗。
   - 只有 EFT 不准衝刺（`canSprintFalse`）、修正用完、或面向路線 4 秒還沒衝刺，才算 `jumpCannotSprint`。
4. **落在水管另一側算成功：**
   - 判成 `jumpLandedShort` 時，再檢查身體是否站在 NavMesh 上（高低差 ≤ 0.6 m）、前進 ≥ 0.8 m，而且從身體到完成點的 NavMesh 直線沒有被擋住。
   - 三個都成立，就是已經在另一側，直接走到完成點。
   - 掉進溝裡（`jumpFellShort`）仍然是失敗。
5. **落地後繼續往前走：**
   - 落地期間持續朝完成點前進（像玩家一直按著前進），不再停住。
   - 判定時機縮短：落在高起的平台 0.1 秒、身體穩定 0.3 秒、其他情況著地 0.6 秒就判定（原本最少 0.3 秒穩定、最多等 3 秒）。

**記錄**
- `yield.start`：`latchIgnored`（這次讓位是越過終端恢復旗標）。
- Jump 記錄：`runUpLane`（助跑延伸到哪條 Walk link，-1 表示沒有）、`farSide`（落在另一側算成功）、`sprintCorrections`（因為沒衝刺而重新助跑的次數）。
- 分析報告新增「RC171c」一節：越過旗標的讓位、仍然因為 legacyRecovery 沒讓的玩家碰撞、斜坡助跑、重新助跑、另一側落地、不穩落地。

**離線驗證**
- RC169 QA 第 28 節（共 882 項），涵蓋：
  - 讓位規則的完整真值表；
  - Walk lane 助跑空間的每個邊界，以及 #89 的實際數字；
  - 衝刺規則的每個邊界、#89 轉身時不再失敗；20／30／60／144 fps 模擬：0.8 秒內進入衝刺的 4 m 助跑不會被判成太慢；
  - 水管 #102 的實際落點；落地判定時機的每個邊界；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 沒有遷移或刪除任何既有檢查。

**這版還沒做（下一版）**
- 連鎖動作：上一條 link（例如 #197 的斜坡）走完直接接 Jump 的助跑，不用先停下。
- 被困偵測 `v2.stranded`，以及「被困一次就隔離那一條 link」。
- 路線檢查強制化（前方有實體就不嘗試）。
- 一般 Bot 的 Jump 開關。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171c-SPT416`。
2. **讓位**：帶隊友玩一陣子，尤其是隊友走過學過的路線之後，去擠一下站著待命的隊友，看他會不會讓開。
3. **Jump**：Customs，F12 測試工具：
   - 「16 範圍」填 `89,102,97,101`（或 `jump` 全部）；
   - 「15 次數」維持 3；
   - 按 Num6。
   - #89：看助跑有沒有從坡上開始、有沒有進入衝刺並跳過去。
   - #102：看跳過水管後是不是直接往前走完，不再回頭。
   - #101：看落地後是不是馬上繼續走。
4. 把 `LogOutput.log` 和這局的 jsonl 傳回來。

## RC171b：PIT 更新後照常運作、樓梯讓路、Jump 助跑修正（分析 `20261116-103339-489-bigmap-g2`）

**上一局（RC171）的結果**
- Jump：接手 20 次，起跳 11 次，成功 9 次（已起跳的 82%，目標 ≥ 90%）。
  - #88（Sprint）3/3、#90（Sprint）2/2、#100（Run）3/3：起跳樣本很漂亮（橫向 0～0.24 m、朝向 ≥ 0.995、Sprint 4.8～5.2 m/s）。
  - **#89（Sprint，跳 7 m）0 次起跳，9 次失敗**：
    - 接手時已經離起跳點只剩 1～2 m（staging 點只在起跳點前 0.7 m），只好往回走 2.4 m，再從站著開始助跑；
    - 2.4 m 不夠進入衝刺狀態（衝刺時間 0 秒），兩次衝過起跳點，最後 `entryTimeout`。
    - 成功的 #88／#90 是在起跳點前約 3.5 m、已經以 2.5 m/s 在跑的狀態接手，0.55 秒內進入衝刺。
  - **#104（Run）2 次 `jumpLandedShort` 是誤判**：
    - 起跳完美（橫向 0.02、速度 2.73～3.02 m/s）；
    - 落在前方 1.71 m、比起跳點**高 0.64 m** 的地方：這是溝中間凸起的平台，不是掉進溝裡。
  - 逐條測試 5 條 `routeDoesNotUseLink`：路線改走旁邊的 Vault（#102 走 #130、#96 走 #142、#97 走 #133、#101 走 #111、#99 走 #146）。
- **PIT Fireteam 1.1.2：隊友的 Traversal 全部失效。** 原因：
  - BT 只認完全相同的 PIT 版本字串（`0.9.1`、`1.1.1`）和兩個審查過的模組識別碼（MVID）。
  - 1.1.2 一出來，BT 讀的成員其實一個都沒變，但版本與 MVID 變了：
    - 橋接沒啟用（adapter 狀態 `notAttached`）；
    - Follow 交接、RC160 移動中跟隨、步態滯後全部關掉（log：`[RC105 Follow gait] PIT build differs`）。
  - 另外 1.1.2 有兩個行為變更：
    - Follow 路徑改成直接寫 `BotPathController.GoToByWay`，繞過 BT 的寫入守門；
    - PIT 有自己的衝刺滯後，並且會衝刺到新的隊形位置。
- **隊友在樓梯前被卡住（Chris_Redfield 在 (606.1, 4.45, -126.2) 的最上一階停了 19 秒）：**
  - 碰撞讓路找地方時，只在身體同一高度找 NavMesh（半徑 0.5 m）。
  - 往下 0.6～2 m 的階梯都找不到，每次搜尋有 37～48 個點是「不在 NavMesh 上」，結果一直「沒有地方可讓」，所以不會往樓梯下走。

**修正**
1. **PIT 改成「看契約，不看版本」**（新文件 `docs/PIT-Compatibility_zh-TW.md`）：
   - 任何三段純數字、≥ 0.9.1 的獨立版 PIT 都會進入契約檢查。
   - BT 讀的型別、指令讀取、Follow 的三個方法簽章都在 → 全部功能照常啟用。
   - 缺了哪一個，log 會寫出來（例：`contractMissing:commandReader`），並把隊友完整交還 PIT，不會只接一半。
   - 審查過的 MVID 只寫進 log（`reviewed build`／`not a reviewed build: contract only`）。
2. **PIT 1.1.2 的直接路徑也要經過 BT 守門：**
   - `BotPathController.GoToByWay` 加上守門。只有「PIT 隊友 ＋ PIT 原本的 Follow 呼叫」會被判定，規則和 `BotOwner.GoToPoint` 完全一樣。
   - EFT 自己的 GoToPoint 內部也會走到 GoToByWay。這種已經判定過的路徑直接放行，不會判兩次。
   - 其他呼叫（BT、EFT、其他 mod、PIT 的避險移動）一律放行。
3. **PIT 有自己的衝刺滯後時，BT 不再覆寫步態**，避免取消 PIT 的隊形衝刺。
4. **碰撞讓路會走樓梯：**
   - 身體高度找不到 NavMesh 時，往下／往上 0.6、1.2、1.8 m 再找一次（最多 2.2 m 高低差）。
   - 樓梯上的點只接受「沿著樓梯走過去」的路徑：長度 ≤ 平面距離 × 1.6 ＋ 高低差 ＋ 0.5 m，不接受繞到另一層。
   - 「單線前方讓路」（lead-ahead）也一樣，玩家在 2.2 m 高低差內都會考慮。
5. **Jump 助跑：**
   - 從站著開始：Sprint 助跑 4 m（每次衝過起跳點再加 1 m，最多 6 m）；Run 維持 1.6 m（每次加 0.8 m，最多 3.2 m）。
   - 已經沿路線以 ≥ 2 m/s 在跑、而且距離夠：沿用 RC171 的短助跑（Sprint 2.4 m）。
   - 助跑起點後方是牆（NavMesh 提早結束）就縮短，但不短於 RC171 的長度。
   - **接手提早**：Jump link 在起跳點前「站立助跑長度 ＋ 0.5 m」就接手（#89：3.8 m），不用再往回走。
   - 每次修正重新給接近時間；Jump 整體時間上限 18 → 24 秒。
   - 離路線很遠時，橫向容許隨距離放寬到 1.5 m（助跑的追蹤會把線拉直）。
6. **Jump 落在高起的平台不再判失敗**：前進 ≥ 0.8 m 且比起跳點高 ≥ 0.3 m → 繼續走到完成點（走不到由原本的「沒有進展」規則結束）。掉進溝裡仍然是 `jumpFellShort`。
7. **逐條測試的競爭 link：** 規劃的路線沒有用到要測的 link 時，暫時隱藏路線上搶走它的非 Walk link（入口與出口都在 8 m 內），再算一次路，最多 2 輪。

**記錄**
- `adapter.status` 的 PIT 一列：
  - 真實狀態（`active`／`contractMissing:…`）；
  - `standaloneVersion`、`contract`；
  - `gait`（`PIT's own hysteresis`／`BT hysteresis`）。
- `link.gate.stats`：`pitFollowWays`／`pitFollowWaysRefused`（PIT 1.1.2 直接路徑被判定／被拒絕的次數）。
- `yield.start`：`stair`、`dy`；被拒原因新增 `stairDetour`／`leadStairDetour`。
- Jump 記錄：`runUp`、`runUpShortened`、`speedAlong`、`raisedLanding`。
- `test.sweep.attempt`：`competitors`；`test.sweep.done`：`competitorHolds`、`attemptsWithCompetitors`、`routedAfterCompetitorHold`。
- 分析報告新增「RC171b」一節。PIT 已安裝但橋接沒啟用時，會用粗體警告。

**離線驗證**
- RC169 QA 第 27 節（共 866 項），涵蓋：
  - PIT 版本准入與契約；
  - GoToByWay 守門順序與不重複判定；
  - 樓梯點規則；
  - Jump 助跑長度、接手半徑（#89 實際數字）、#104 落點（實際數字）；
  - 競爭 link；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- Compatibility416 直接讀已安裝的 `pitFireTeam.dll`（1.1.2）檢查契約：
  - 版本與 MVID 只回報；
  - PIT 用 GoToByWay 時，BT 必須有對應的守門。
- 遷移、沒有刪除的檢查：
  - Replay 的「1.1.0／1.1.2／2.0.0 必須被拒」→ 改成「必須被接受」；
  - Test-Ingress／Test-FaultDetection 的 MVID 檢查 → 改成契約檢查；
  - Compatibility416 的 1.1.1 版本、MVID 固定值；
  - RC169 的路線檢查寫法、Jump 時間上限 18 → 24 秒。

**這版還沒做（下一版 RC171c）**
- 連鎖動作：下一條 link 在 6 m 內時，跳完直接接下一個接近。
- 被困偵測 `v2.stranded`，以及「被困一次就隔離那一條 link」。
- 路線檢查強制化（前方有實體就不嘗試）。
- 一般 Bot 的 Jump 開關。

**測試方式**
1. `LogOutput.log` 應出現：
   - `Bot Traversal 1.0.1 loaded: V2-RC171b-SPT416`；
   - `[PIT compatibility] Standalone PIT 1.1.2 detected; follower contract verified`；
   - `[RC171b Follow gait] PIT FollowAction contract verified (… not a reviewed build: contract only); … gait left to PIT's own hysteresis`。
   - 如果出現 `not admitted` 或 `contract incomplete`，把 log 傳回來，裡面會寫缺哪個成員。
2. **PIT 隊友**：帶隊友走一段有學過的 link 的路線（例如你之前測過的 Vault／Drop），看隊友有沒有照學過的路線過去。
3. **樓梯**：在樓梯上和隊友擦身而過或擋住隊友，看隊友會不會往樓梯上下讓開，而不是停在最上一階。
4. **Jump**：Customs，F12 測試工具：
   - 「16 範圍」填 `jump`（或只測 `89,104,102,96`）；
   - 「15 次數」維持 3；
   - 按 Num6。
   - 特別看 #89：有沒有從更遠的地方開始衝刺、有沒有跳過去。
5. 把 `LogOutput.log` 和這局的 jsonl 傳回來。

## RC171：Jump 執行器（分析 `20261115-224138-025-bigmap-g2`）

**上一局（RC170j）的結果**
- 回報：#154 的 Scav 有伸手開門；順便測的 PIT 隊友開門也有伸手。開門手部動作到此解決。
- 記錄：2 次開門都是「直接補手」（`forced`），衝刺全程關閉，門板在 2.44 秒轉動。
- 分析報告原本把這種情況標成「沒有手（LayHand 備援）」，這是誤判：
  - Bot 的手部動畫器不回報手部進度，所以 `hand max` 一直是 0，但手其實有動（你看到了）。
  - 這版改標成「直接補手（Bot 動畫器不回報手部進度）」。
- 品質關卡：這局只測了 #154，沒有失敗；上一次 Vault 逐條測試 32 過 0 失敗、#153 3/3。G1／G2 沒有問題，所以照路線圖做 RC171。

**動工前的對照表（G4）**
- 新文件 `docs/CoreV2-JumpContract_zh-TW.md`：舊版 Jump 的每一條規則，逐項標明「移植／取代／不做」。
- 重點：
  1. 舊版的 Jump 只有一個原生動作：用學到的步態（Run 或 Sprint）沿路線跑到起跳點，在起跳窗口內呼叫一次 EFT 的 `MovementContext.TryJump()`。
  2. **EFT 的跳躍不會自己往前跳。** 起跳那一刻的移動方向與速度決定跳多遠；空中按前進鍵只會維持速度，不能改方向。所以助跑的方向與速度最重要。
  3. 學習資料的 19 筆 Jump：Run 11 筆（2.5～3.6 m/s）、Sprint 8 筆（4.7～5.5 m/s），跳躍距離 1.1～6.9 m。玩家示範的速度**不當成** Bot 的門檻（舊版 V4.14 的結論），只要求起跳時 ≥ 1.10 m/s，Sprint 示範的要在衝刺狀態起跳。

**修正與新增**
1. **Jump 執行器（`JumpExecutor`）：**
   - 太靠近起跳點、已經超過、或偏離路線時，先走回助跑起點（Run 往回 1.6 m、Sprint 往回 2.4 m）。
   - 助跑：沿路線跑向起跳點，身體轉向跳躍方向；Sprint 的 link 會開衝刺，Run 的 link 不開。
   - 起跳窗口（舊版數字）：
     - 起跳點前 `速度 × 0.10 秒`（0.10～0.42 m）到起跳點後 0.16 m；
     - 橫向 ≤ 0.36 m；
     - 身體朝向與跳躍方向約 17° 內、移動方向約 20° 內；
     - 速度 ≥ 1.10 m/s、在地面、能跳（體力與身體狀況）、Run 或 Sprint 狀態。
   - 窗口內呼叫一次 `TryJump`。0.65 秒內要進入跳躍狀態（或離地），否則算 EFT 沒接受（`jumpNoState`，仲裁者會重試一次）。
   - 空中維持沿跳躍方向的前進輸入（和玩家示範一樣按住前進）。
   - 落地穩定後判定：
     - 比落點與完成點低 1 m 以上：掉下去了（`jumpFellShort`）；
     - 前進不到跳躍距離的一半：沒跳過去（`jumpLandedShort`）；
     - 否則走到完成點。
   - 錯過起跳點：回助跑起點重跑，最多 2 次，之後算「沒有起跳」（`jumpTakeoffMissed`），交仲裁者重新接近。
   - 體力不夠或身體狀況不允許跳：記錄原因（`jumpRefused:stamina`／`jumpRefused:condition`），算「沒有起跳」。
   - 衝刺 1.5 秒內進不了衝刺狀態：`jumpCannotSprint`，算「沒有起跳」。
2. **Jump link 開放給測試 Bot：** 執行器遮罩、可用類別都加入 Jump；分類冷卻和其他類別相同。
3. **逐條測試支援 Jump：**
   - 「16 範圍」可以填 `jump`，或填號碼。
   - 測某一條 Jump 時，6 m 內同方向跨同一道溝的其他 Jump 會暫時隱藏（#96～#104 有好幾條平行的）。
   - Num5 的 link 提示不再標「(not swept)」。
4. **匯入：** Jump 紀錄新增起跳點（`RawStart`）、落地點（`RawEnd`）、步態與示範速度；沒有起跳點的不發布（`jumpDataMissing`）。

**這版還沒做（下一版 RC171b）**
- 連鎖動作：下一條 link 在 6 m 內時，跳完直接接下一個接近（例如 RC160 的 Jump + DropDown + DropDown）。
- 被困偵測 `v2.stranded`，以及「被困一次就隔離那一條 link」。
- 路線檢查強制化（前方有實體就不嘗試）。
- 一般 Bot 的 Jump 開關：目前 link 只給 F12 測試 Bot 用，一般 Bot 的開關跟 RC172 的範圍切換一起做。

**記錄**
- 新事件 `v2.agent.jump`（起跳當下）：
  - 前向、橫向、朝向、移動方向、速度、狀態、是否衝刺、提前量；
  - 修正次數、被哪條門檻擋過（`blocks`）、示範的步態與速度。
- `v2.agent.crossing`／`result`／`failure` 新增 `jump` 欄位：
  - 階段、修正次數、最後擋住的門檻、空中時間、最高高度、落點前進距離、落差、離完成點距離。
- 摘要新增 `jumps`：
  - 成功、起跳、沒起跳、EFT 沒接受、掉下去；
  - `TryJump` 呼叫與被拒次數、要求衝刺次數。
- 分析報告新增「RC171」一節：
  - 每條 Jump link 的接手、成功、放棄次數；
  - 已起跳的成功率（目標 ≥ 90%、≥ 15 次）；
  - 起跳樣本、失敗原因、擋住起跳的門檻統計、空中時間。

**離線驗證**
- QA 第 26 節（RC169 共 830 項）涵蓋：
  - 起跳窗口每一條規則的邊界；
  - Run／Sprint 步態規則；
  - 走回助跑起點與修正次數；
  - 落地判定；
  - 仲裁者的失敗原因對應；
  - 模擬助跑：20／30／60／144 fps、1.2／2.9／5.4 m/s，全部在窗口內起跳、不會一步跨過窗口；
  - 匯入與發布條件；
  - 逐條測試與隱藏平行 link；
  - Core v2 只有一個 `TryJump` 呼叫點；
  - 記錄欄位；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 舊的檢查有 8 項因為「Jump 還沒有執行器」的前提改變而遷移，沒有刪除。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC171-SPT416`。
2. 地圖 Customs，開 F12 測試工具：
   - 「16 範圍」填 `jump`；
   - 「15 次數」維持 3；
   - 按 Num6 開始逐條測試。
3. 這局發布的 Jump link 有 10 條：
   - Run：#96、#97、#99、#100、#101、#104（同一條溝，約 (158～172, 26～35)），#102（約 (573, 1.3, -35)）。
   - Sprint：#88（約 (-276, -0.8, -49)）、#89（約 (466, 5.9, -142)，跳 7 m）、#90（約 (-7.5, -0.4, 9.5)，跳上去再下來）。
4. 請近距離看幾次：
   - 有沒有助跑後才跳；
   - Sprint 的 link 有沒有衝刺；
   - 有沒有跳過去、落地後有沒有卡住。
5. 也可以只測某幾條，例如「16 範圍」填 `96,102,88`。
6. 把 `LogOutput.log` 和這局的 jsonl 傳回來。報告的「RC171」一節會列出每條的結果與失敗原因。

## RC170j：武器動畫狀態與直接補手部動作（分析 `20261115-214741-013-bigmap-g2`）

**回報**
- #154 還是沒有伸手開門。提問：
  - 為什麼原生的開門有動畫？
  - 是不是其他模組影響？
  - 是不是呼叫成玩家的開門、不是 Bot 的？

**這局 RC170i 的記錄**
- 3 次開門，衝刺從頭到尾都是關的（`sprint frames 0`）。
- 但**武器動畫一直不是待機狀態**（`weaponIdle = false`）：
  - 送出前等滿 1 秒還是不待機；
  - 進入 `LayHand` 時也不待機。
- 因此 EFT 的 `SetInteractInHands` 直接略過手部動作，門板在 2.45 秒才轉動，也就是 `LayHand` 1.6 秒的備援路線。
- 這次確認擋住的是「武器不待機」這個條件，不是衝刺。

**回答提問**
1. **呼叫的是 Bot 自己的開門，不是玩家的。**
   - 我們呼叫的是 Bot 的 `player.CurrentManagedState.StartDoorInteraction(門, Open)`。
   - EFT 原生 Bot 開門（`BotDoorOpener.Interact`）最後呼叫的就是這一行，完全相同。
   - PIT Fireteam 的「開門」指令（`GestureCommandAction.HandleOpenDoor`）是先走到門口、停下，再呼叫 `BotDoorOpener.Interact`，所以也走到同一個地方。
   - 三條路線最後都經過同一個 EFT 檢查：衝刺關閉、武器動畫在待機（`IDLE`／`IDLE WEAPON`／`IDLE PLANT`）。
2. **原生有動畫的差別，在開門那一刻武器動畫的狀態**，不在呼叫方式。原生 Bot 開門時武器在待機狀態，所以通過檢查；這隻測試 Bot 在 #154 門前武器一直不在待機。
3. **其他模組**：掃過所有插件 DLL。
   - 會碰到開門或手部動作的只有：PIT Fireteam（開門指令、手勢）、ORBIT、SAIN（`DoorHandler`，管門的開關狀態）、DoorOverhaul（玩家開門的擺動、踢門）。
   - 沒有任何一個會修改 Bot 開門時的武器狀態。
   - 我們自己的 CoreV2 也沒有碰武器或手。
   - 所以目前看不出是其他模組造成的。但武器停在哪個狀態，上一版沒有記錄（例如舉槍、換彈、其他模組加的姿勢），這版會記錄下來。

**修正**
1. **記錄武器動畫的實際狀態名稱**：
   - 讀的是 EFT 檢查用的那一層（手部動畫第 1 層）；
   - 記錄送出時、進入 `LayHand` 時、互動中的變化，以及正在轉換到哪個狀態；
   - 也記錄是 Unity 的動畫器還是 EFT 的 FastAnimator。
   - 下一局就能直接看到是哪個狀態擋住。
2. **直接補手部動作**：
   - 條件：只有「武器不待機」這個檢查沒過（衝刺關閉、非簡化骨架），且進入 `LayHand` 0.2 秒後手還沒動；
   - 做法：依 EFT 原本的順序，執行 `SetInteractInHands` 通過檢查後做的步驟，各一次：
     - `CancelInventoryAnimation`
     - `RemoveLeftHandItem(2.5)`
     - `AnimatedInteractions.SetInteraction(門的動畫編號)`
     - `OnAnimatedInteraction`
     - `SetIKInteraction(握把)`
   - 每次開門最多一次；出錯就記錄下來，不影響 EFT 的開門。
   - RC170i 的「武器待機才補呼叫」保留；兩者互斥，每次開門最多擇一。

**記錄**
- `v2.agent.door` 的 `interaction` 新增：`weaponAtOpen`、`weaponAtLayHand`、`weaponTrace`、`animationId`、`forced`、`forceError`。
- 摘要的 `doors` 新增 `handForces`、`handForceFaults`。
- 分析報告新增「RC170j」一節：
  - 列出每次開門的武器狀態；
  - 統計直接補手的次數，以及補完手有沒有動。

**離線驗證**
- QA 第 25 節（RC169 共 798 項）涵蓋：
  - 直接補手的所有條件；
  - 和 RC170i 補呼叫互斥；
  - 步驟和 EFT 原本的順序相同、只走完整骨架；
  - 每次開門只補一次、錯誤會記錄；
  - 武器狀態讀的位置和 EFT 檢查的一樣；
  - 記錄欄位；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC170j-SPT416`。
2. 到門那邊**先把門關上**，「16 範圍」填 `154`，連跑 4～5 次，近距離看 Scav 有沒有伸手。
3. 報告的 RC170j 節會列出：
   - 武器卡在哪個狀態；
   - `forced`（有沒有直接補手）；
   - 補完後的手部進度（`hand max` 接近 1 代表手有動）。
4. 有空可以順便看一隻原生 Bot（沒有在 Bot Traversal 測試中）開門，確認牠有沒有伸手，方便比對。
5. 把 `LogOutput.log` 和這局的 jsonl 傳回來。

## RC170i：開門的手部動作（分析 `20261115-204700-375-bigmap-g2`）

**回報**
- 門那條 #154（門關著）：Scav 開門還是沒有手部動作。

**這局的結果**
- RC170h 的修正有效：
  - 放置後滑走距離從中位數 1.92 m（最大 4.4 m）降到 0.48 m（最大 1.03 m）；
  - #153 3 次都穿過；
  - `vault` 逐條測試 32 pass／0 fail／3 unverified（#142、#148、#25 各有 1～2 次 `placementDrifted`）。
- #154 開門 3 次，RC170h 新加的記錄顯示：
  - 每次都是 `Idle → Approach → DoorInteraction`，互動期間沒有任何移動輸入，門也有打開；
  - 所以「身體還在動」不是原因。

**根因（反組譯 EFT 確認的流程）**
- EFT 的開門互動（`DoorInteractState`）有兩個子狀態：`LayHand`（伸手）→ `HandAway`（收手）。
- 手部動作是在 `LayHand` 開始時呼叫 `MovementContext.SetInteractInHands` 播放的，但這個呼叫在下面兩種情況會**直接略過、不播動畫**：
  1. **衝刺旗標開著**（`Physical.Sprinting`）；
  2. **武器動畫不在待機狀態**（`FirearmsAnimator.IsIdling()` 為 false）。
- 手沒動時，`LayHand` 會在 **1.6 秒後自動結束**並開門。這就是「門會開、但沒有手」的原因。
- 另外，只要有人重新開啟衝刺（`Player.EnableSprint(true)`），EFT 會把正在播的互動動畫強制停掉。
- RC170e 只在送出開門請求那一格關掉衝刺。但 EFT 是在 0.45 秒後（`Approach` 結束、進入 `LayHand`）才檢查，中間 PIT／BotMover 有機會把衝刺打開。
- 上一局的記錄沒有衝刺旗標和武器狀態，所以兩種情況是哪一種還要這局確認。
- EFT 原生的 Bot 開門（`BotDoorOpener`）每次開門前都會 `SprintPause(4 s)`。

**修正**
1. **送出開門請求前先等 EFT 的條件成立**：
   - 衝刺關掉、武器待機才送出，最多等 1 秒；
   - 等待期間持續關衝刺。
2. **互動期間衝刺保持關閉**：每一格檢查，被打開就馬上關掉，並持續 `SprintPause`。
3. **補一次手部動作**：
   - 條件：進入 `LayHand` 0.2 秒後手還完全沒動，而且此時條件已成立（沒衝刺、武器待機）；
   - 做法：呼叫 EFT 自己的 `StartInteractionAnimation` 一次，和 EFT 原本做的完全相同；
   - 簡化骨架的 Bot 不補（那種情況手部進度本來就是 0）。

**記錄**
- `v2.agent.door` 的 `interaction` 新增：
  - 送出時：衝刺、武器待機、為了條件等了多久；
  - 進入 `LayHand` 的時間點，以及當時的衝刺、武器待機；
  - 是否簡化骨架；
  - 手部進度最大值與開始時間；
  - 門板開始轉動的時間（約 1.6 秒 = 走的是沒有手的備援路線）；
  - 互動中衝刺被打開的格數；
  - 是否補過手部動作。
- 摘要的 `doors` 新增 `handsWaits`、`handRearms`、`sprintKeptOff`。
- 分析報告新增「RC170i」一節，每次開門會標示 `hands moved`、`no hands (LayHand fallback)` 或 `simplified skeleton`。

**離線驗證**
- QA 第 24 節（RC169 共 791 項）涵蓋：
  - 送出前條件與 1 秒上限；
  - 補手部動作的所有條件（只補一次、0.2 秒、手沒動、沒衝刺、武器待機、非簡化骨架）；
  - 檢查和等待的順序；
  - 互動中保持關衝刺；
  - 讀的是 EFT 自己檢查的旗標；
  - 記錄欄位；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- RC170h 的記錄欄位 pin 因為後面接了新欄位而調整，沒有刪除。

**測試方式**
1. `LogOutput.log` 應出現 `Bot Traversal 1.0.1 loaded: V2-RC170i-SPT416`。
2. 到門那邊**先把門關上**，「16 範圍」填 `154`，連跑 4～5 次，近距離看 Scav 開門有沒有伸手。
3. 報告的 RC170i 節每次開門會寫：
   - `hands moved`：手有動；
   - `no hands (LayHand fallback)`：還是沒有手，請連同 sprint／idle 欄位一起傳回來，可以看出是哪個條件擋住。
4. 有空可以再跑一次 `vault`，確認逐條測試照常。
5. 把 `LogOutput.log` 和這局的 jsonl 傳回來。

## RC170h：逐條測試放置後不再沿舊路滑走、#153 不再 0 pass、開門先站穩再互動（分析 `20261115-192106-032-bigmap-g2`）

**回報**
- 門那條是 #154：Scav 開門時沒有動畫，穿過後門保持開著。
- 逐條測試偶爾穿過障礙物（1～2 次 pass），也有 0 pass 被跳過的 link。

**這局的結果**
- Vault／Climb 接手 112 次，112 次都穿過。逐條測試 30 pass／0 fail／5 unverified。
- #154 開門 2 次，`interactState` 都是 true（EFT 有進入互動狀態），穿過後門保持開著。

**根因**
1. **放置後 Bot 還在走上一次的路（穿透障礙物）**
   - 傳送到起點後，EFT 的 BotMover 還保留上一次測試的路徑，在等待的 0.8 秒內繼續往舊方向走。
   - 從「傳送點」到「實際送出目標時的位置」：中位數 1.92 m，p90 2.35 m，最大 4.4 m。
   - 例如 #15 滑了 2.14 m，直接穿過牆，到牆的另一邊後根本不需要 link 就能走到，所以那次算 pass 但其實是穿牆；#109 滑了 1.73 m。
   - 傳送後也沒有清掉上一次穿越的「回頭檢查」，出現 68 次假的回頭判定。
2. **#153 是 0 pass**
   - #153（門那邊的 Vault）旁邊有一條 DropDown #83，起點只差 0.36 m、終點只差 0.51 m、方向幾乎一樣（0.99）。
   - RC170f 只會隱藏同一道牆上的 Vault／Climb 鄰居，不會隱藏 Drop，所以每次算路都選了 #83，#153 一次都沒被用到。
3. **開門沒有動畫**
   - 開門請求在 Bot 剛被叫停的那一格就送出，當時身體還在跑（狀態 Run）。
   - EFT 的 BotMover 在互動期間還在繼續寫入移動，互動動畫會被移動覆蓋。
   - 這一點的證據還不完整，這版加了互動過程的記錄，下一局就能確認。
4. 測試結束的訊息把 crossed 和 partial 接成字串，出現 `20/2` 這種錯誤數字（實際是 2 + 0 / 2）。

**修正**
1. **放置後先停掉舊路**：傳送後立刻呼叫 `BotMover.Stop()`，並清掉上一次穿越的回頭檢查。
2. **送出目標前檢查有沒有滑走**：身體離放置點超過 0.75 m 就重新放回同一點一次（最多 1 次）；還是滑走就把這次記為 unrouted（`placementDrifted`），不算 pass。
3. **測 Vault／Climb 時也隱藏同一處的 Drop**：起點和終點都在 0.75 m 內、方向一致（≥ 0.8）的 DropDown 會在測試時暫時隱藏。方向相反的不受影響。
4. **開門先站穩**：身體進入 Idle 或水平速度 ≤ 0.3 m/s 才開始開門互動，最多等 0.6 秒。
5. **互動期間暫停 BotMover**：開門前暫停 BotMover 的移動寫入，互動過程持續暫停，穿過門之後恢復。
6. 修正結束訊息的數字。

**記錄**
- `test.sweep.attempt` 新增 `drift`（送出目標時離放置點的距離）、`placeRetries`。
- `test.sweep.done` 新增 `placeStops`、`placeDrifted`、`placeRetries`。
- `v2.agent.door` 新增 `interaction`：等站穩的秒數、開門時速度、玩家狀態變化與時間（例如 `Idle@0.00>DoorOpen@0.05>Idle@1.10`）、互動格數、有移動輸入的格數、BotMover 仍在移動的格數。
- 摘要的 `doors` 新增 `stillWaits`、`moverPauses`。
- 分析報告新增「RC170h」一節。

**離線驗證**
- QA 第 23 節（RC169 共 784 項）涵蓋：滑走的門檻、放置後停掉舊路、送出目標前檢查、重新放置一次、Drop 鄰居用這局 #153／#83 的實際距離驗證並檢查邊界、站穩條件、BotMover 暫停與恢復的位置、記錄欄位、`FollowerTraversalTestRuntime` 沒有功能邏輯。
- 舊 pin「每次只傳送一次」（RC169h、RC170c）已遷移為「放置一次，滑走時最多放回同一點一次」，沒有刪除。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現 `Bot Traversal 1.0.1 loaded: V2-RC170h-SPT416`。
2. 「16 範圍」填 `vault` 跑一輪：
   - 留意還有沒有穿牆；
   - 報告的 RC170h 節：`drift` 應該都在 0.75 m 以下，`placementDrifted` 應該接近 0；
   - #153 應該有 pass。
3. 到門那邊**先把門關上**，「16 範圍」填 `154`，連跑 4～5 次：
   - 看 Scav 開門有沒有手部動作；
   - 報告的 RC170h 節會列出每次開門的狀態變化（trace）和 BotMover 是否還在移動。
4. 把 `LogOutput.log` 和這局的 jsonl 傳回來分析。

## RC170g：link 編號每局固定、Num5 列出所有類型、找不到編號時說明原因（回報：填 `122` 找不到）

**問題**
- 上一局（RC170e）在「16 範圍」填 `122`，出現 `Sweep: no testable link matches '122' (Walk and Drop only)`；在門附近按小鍵盤 5 也看不到 #122。

**根因**
1. **link 編號是匯入順序，會跟著學習資料變動**
   - 編號照 `bigmap.nativeproven.json` 裡紀錄的順序從 1 開始排。
   - 舊的學習系統在遊戲中會插入新紀錄（上上局 223 筆，上一局 241 筆），插入點之後的編號全部往後移。
   - 門那條 Vault（285.8, 3.6, −172.0）在 RC170c／RC170d 是 #122，到 RC170e 變成 **#124**。
   - 上一局的 #122 是另一筆紀錄：(−13.4, −0.25, 1.9) 的 Vault，只成功過 1 次，沒有發布（`tooFewNativeSuccesses`），所以逐條測試找不到。
   - 其實門那條 #124 在 `vault` 逐條測試中有測到：3 次都通過。但門一直是開著的（每次都沒有開門動作），所以「門關著」和「開門動畫」還是沒驗證到。
2. **Num5 只列 Walk 和 Drop**
   - 小鍵盤 5 一直沿用 RC169 的設定，只找最近 3 條 Walk／Drop link。
   - 門那邊列出的是 #83（DropDown）、#240、#214，看不到 Vault #124，所以在現場也查不到編號。
3. 找不到時的訊息寫「Walk and Drop only」，這是舊訊息。Vault／Climb 從 RC170 起就能逐條測試了。

**修正**
1. **link 編號每局固定**
   - 新增 `Data/CoreV2/bigmap.linkids.json`，記錄每筆學習紀錄（以 ExperienceKey 識別）第一次拿到的編號。
   - 之後每局都用同一個編號；新紀錄拿「歷來最大編號 + 1」。紀錄消失時，它的編號保留不再給別人。
   - 第一次執行時照目前檔案順序編號，所以這一局的編號和 RC170e／RC170f 這局看到的一樣，之後就不再變動。
   - 沒有穩定 key 的紀錄（`legacy-N`）、同一個 key 出現第二次的紀錄，只拿當局的臨時編號，不寫入檔案。
   - 這個檔案放在 `Data/CoreV2`，`Data/Learning` 仍然不會被修改。檔案讀不到時，當局改用檔案順序，也不會覆蓋原檔。
2. **Num5 列出所有類型**：最近 4 條，包含 Walk、Drop、Vault／Climb、Jump。Jump 還不能逐條測試，會標示 `(not swept)`。
3. **找不到編號時說明原因**，例如：
   - `#122 (Vault) is not published this raid: tooFewNativeSuccesses`
   - `#999 is no link on this map`
   - `#5 (Jump) cannot be swept yet`

**記錄**
- 新事件 `link.ids`：已知 key 數、沿用、新增、無穩定 key、重複 key、和檔案順序不同的筆數、最大編號、是否寫入。
- `test.linkHint` 的 `links` 新增 `sweepable`。
- 分析報告新增「RC170g」一節。

**離線驗證**
- QA 第 22 節（RC169 共 772 項）涵蓋：
  - 第一次照檔案順序編號；
  - 前面插入新紀錄時，門那條的編號不變；
  - 消失紀錄的編號不會給別人；
  - 無 key 或重複 key 只拿臨時編號；
  - 檔案的讀寫；
  - 編號在學習資料清理和去重之前就已決定；
  - Num5 的類型和數量；
  - 找不到時的原因文字。
- 舊 pin「the link hint lists Drop links too」已遷移為新的類型設定（仍然包含 Drop），沒有刪除。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現 `Bot Traversal 1.0.1 loaded: V2-RC170g-SPT416`。
2. 第一局會建立 `BepInEx/plugins/BotTraversal/Data/CoreV2/bigmap.linkids.json`，報告的 RC170g 節會寫 `registry created`。
3. 到門那邊按小鍵盤 5，找出門那條 Vault 的編號（上一局是 #124，第一次建檔會沿用當時的檔案順序，請以 Num5 顯示的為準）。之後每一局都會是同一個編號。
4. 「16 範圍」填這個編號，先**把門關上**再跑；連跑 4～5 次，留意 Bot 會不會開門、開門有沒有手部動作、穿過後門是否保持開著。
5. RC170f 的測試（`vault`、`31`）照常進行。
6. 把 `LogOutput.log` 和這局的 jsonl 傳回來分析。

## RC170f：逐條測試時暫時隱藏同一道牆上的其他 link、碎石堆落地判定、提示訊息分類（分析 `20261115-135430-507-bigmap-g2`）

**上一局（RC170e，`vault` 完整跑完一次，另外 `214` 跑一次）的結果**
- Vault／Climb 接手 90 次：成功 88、部分成功 2、失敗 0。
- 逐條測試 34 條：通過 25、失敗 0、未驗證 9（RC170d 是 23／2／23）。
- 學習資料清理：匯入 241 筆，隔離 11 筆，重複 14 筆，發布 87 條。
- 成績簿 `bigmap.v2outcomes.json` 共寫入 22 次，有 33 筆，`Data/Learning` 沒有被修改。
- `LinkNotUsed` 0 次。
- 這局沒有開門動作（`opens` 0），所以 #122 的門和開門動畫這局沒驗證到；蓋章 3 次、door link 備援 15 次。

**根因與修正**
1. **剩下 9 條未驗證：同一道長牆上每隔 1.5～4 m 就有一條 link**
   - 這 9 條都不是壞掉的 link。它們都在同一道長牆上：#36、#130、#9、#15、#12、#22、#136、#25 一路排過去，每條都是不同的翻越點，彼此距離超過 RC170e 判定「同一處」的 1.5 m，所以沒有被去重。
   - 測試時，規劃階段算出的路線確實會經過被測的 link；但 BotMover 真正送出的路線，因為起點差幾公分，就改走隔壁那條。例如 #22 走了 #12／#15，#9 走了 #130，#142 走了 #115，#108 走了 #117，#25 走了 #136。
   - 這對實戰沒有影響（Bot 會挑最近的翻越點），只是逐條測試測不到。
   - 修正：逐條測試每次嘗試前，把被測 link「同一道障礙、同方向」的鄰居暫時從 NavMesh 拿掉，嘗試結束再放回去。
     - 條件：入口和出口都在 6 m 內，方向夾角 60° 內。
     - 只有 Vault／Climb 會被暫時拿掉。Walk、Drop、Jump 不動，因為路線可能要串接它們（例如 #215→#214、Walk→Drop）。
     - 被拿掉的 link 仍保留 id 和資料，只拿掉 NavMesh 實例。
     - 放回失敗（理論上不會發生）時會撤銷那條 link，並記錄 `link.revoke`。
     - 放回的時機：每次嘗試結束、下一次嘗試前、測試停止時。
2. **#31 Climb 兩次部分成功：碎石堆上一直「不穩」**
   - #31 是爬上碎石堆（heap_plit_frag_3）。兩次失敗時，身體離 settle 點只有 0.52 m、低 0.5 m，已經算到達位置。
   - 但碎石地面讓「著地」或「垂直速度」一直跳動，3 s 內始終湊不到連續 0.3 s 的穩定落地，所以被判定為 `landingInvalid`，由仲裁器補完。
   - 修正：落地時間用完時，如果身體已越過起跳點、不在 settle 點下方超過 1.5 m、也沒有在下墜（垂直速度 ≤ 1 m/s），就從目前位置進入 Settling，而不是直接判失敗。#31 那個位置會直接算作到達。
   - 另外修正：`landForward` 之前沒有在每次穿越開始時歸零，所以 #31 那筆 0.86 其實是上一條 link 留下來的值。
3. **F12 提示一直紅字出現「#146 endpointInvalid」**
   - 這是學習資料清理刻意排除的紀錄（端點在原點），不是錯誤。
   - 改成以一般訊息顯示：「Filtered from learning data: #146 ...」。只有真正不能用的 link 才顯示紅字。
4. **#215 在 Tracking 停了 6 s（只記錄，不修改）**
   - 身體在 (178.34, 0.8, −27.44)，離下一個角點 2 m，有輸入，但沒有移動，像是被小障礙卡住。
   - 3 s 時重新送路線，6 s 時測試工具 teleport 後恢復。後面兩次從其他起點出發都正常。
   - 只發生一次，目前資訊不足以判斷原因，先觀察。

**記錄**
- `test.sweep.attempt`：新增 `held`（這次嘗試暫時拿掉的 link）。
- `test.sweep.done`：新增 `attemptsWithHolds`、`heldTotal`、`holdReaddFailures`（目標 0）。
- `v2.agent.result` 的 `vault`：新增 `landing`，內容是落地期間的幀數、著地幀數、最大垂直速度，以及是否因不穩而改走 settle。
- `v2.agent.summary`：新增 `landingsUnsteady`。
- `test.linkHint` 的 `unused`：新增 `filtered`。
- 分析報告新增「RC170f」一節。

**離線驗證**
- QA 第 21 節（RC169 共 760 項）涵蓋：
  - 暫時拿掉鄰居的條件邊界；Walk／Drop／Jump 不會被拿掉；
  - 用這局那道牆的實際座標，確認搶路的鄰居都會被拿掉、別處的不會；
  - 落地逾時改走 settle 的條件；#31 的位置算作到達；
  - 拿掉和放回的時機，以及只有逐條測試會拿掉 link；
  - 記錄欄位、提示訊息分類；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 舊的 pin 都通過，不需要遷移。

**還沒實機驗證：**
- 那 9 條在鄰居被拿掉後是否都能通過；
- 碎石堆落地（#31）是否改為直接成功；
- #122 的門和開門動畫（上一局沒測到）。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現 `Bot Traversal 1.0.1 loaded: V2-RC170f-SPT416`。
2. 「16 範圍」填 `vault`，按小鍵盤 6 跑完一次。預期 `Unrouted` 幾乎為 0；報告的 RC170f 節會列出每次嘗試拿掉了哪些鄰居。
3. 「16 範圍」填 `31`，跑一次，應該 3 次都成功（看 `landingsUnsteady`）。
4. 「16 範圍」填門那條 link 的編號（編號會變動，見 RC170g；用 Num5 查），連跑 4～5 次，門開著和關著的狀況都試。留意門是否保持開著，以及開門時有沒有手部動作。
5. 換版本後，成績簿會重新計算（RC170e 的成績移到 `Prior*`），這是正常的。
6. 把 `LogOutput.log` 和這局的 jsonl 傳回來分析。

## RC170e：學習資料自動清理、同一處只留一條 Vault／Climb、門保持開著（分析 `20261114-112235-605-bigmap-g2`）

**上一局（RC170d，`vault` 跑到一半按停）的結果**
- 48 條 Vault／Climb link：通過 23（RC170c 是 12）、失敗 2、未驗證 23；強制重算路 104／104。
- Agent 閒置時的 `LinkNotUsed` 只剩 3 次，全部在 #119；暫緩到達 10 次，全部由 Agent 完成。
- #122：門關著時會先開門再翻越；門開著時反而失敗，而且失敗後門又被關上。

**根因與修正**
1. **還在跳過的 link：學習資料裡同一處有好幾筆紀錄**
   - 剩下被跳過的，幾乎都是同一道圍籬、同方向的另一筆紀錄（入口和出口相距 1.5 m 內）。路線規劃走了隔壁那條，所以這條永遠測不到，也用不到。例如 #9／#10／#119、#117／#125、#6／#128、#12／#16、#14／#27、#17／#25／#135、#26／#149、#36／#138、#113／#127。
   - 另外，匯入一直只看 `nativeproven.json` 的 `FailedExecutions`，但舊版寫入端從來沒填過這個欄位（全部是 0）。真正的失敗次數在 `skillevidence.json`，例如 #25 是 31 次中失敗 13 次、#110 是 3 次中失敗 2 次、#117 是 86 次中失敗 18 次。
   - 修正（`LearningHygiene`）：**不修改任何學習檔**，只在匯入時隔離。規則依序如下：
     - `endpointInvalid`：端點在世界原點或不是數字（#144 的 SettledEnd 是 0,0,0）。
     - `noDemonstratedObstacle`：Vault／Climb 從沒有玩家示範（`PlayerValidated` false），也沒有障礙物紀錄。這就是橋旁 WalkThrough 尾段那條莫名的 Vault（#114），還有 #131、#144。
     - `approachReversed`：Vault／Climb 學到的助跑方向和入口→出口方向相反（#110）。
     - `coreV2FailureRate`：這個版本 Core v2 自己跑過 4 次以上，成功不到一半。
     - 下面兩條只在 Core v2 還沒有自己的結論時才用舊紀錄判斷：
       - `neverSucceeded`：原生從來沒成功過，也就是你示範失敗的紀錄（#23、#24、#108，以及 Jump #96、DropDown #76）。
       - `legacyMostlyFailed`：3 次以上、失敗不少於成功（Jump #90 56 次中失敗 28 次，Jump #91 9 次中失敗 5 次）。
     - Walk 類只套用第一條（Walk 是主幹，舊的失敗數描述的是舊隨從，不是這條通道）。
   - 修正（重複紀錄）：驗證完、發布前，同一處的 Vault／Climb 只留排名最高的一條，其他標記為 `duplicate`（`link.edges` 會顯示 `dupOf`）。
     - 排名方式：成功次數 ×（1 − 失敗率）²，再加上 Core v2 自己的結果：成功 +20、失敗 −30、部分成功 −15。
     - 用目前的 bigmap 資料離線模擬：隔離 11 筆、重複 11 筆。Vault／Climb 可發布的 link 由 48 條變 35 條。
     - 被拿掉的重複紀錄：#6→#128、#10→#9、#16→#12、#17→#25、#27→#14、#117→#125、#119→#9、#127→#113、#135→#25、#138→#36、#149→#26。
   - **資料學習調整（Core v2 自己的成績簿）**：每次 Agent 穿越的結果（成功／部分／失敗）依 ExperienceKey 記到 `Data/CoreV2/<map>.v2outcomes.json`。
     - 這個檔不在 `Data/Learning`，舊學習檔永遠唯讀。
     - 寫入方式：先寫暫存檔再取代原檔，最多每 30 s 寫一次，另外在一局結束時寫一次。
     - 換版本時，成績會移到 `Prior*` 重新計算，因為新的執行器會讓舊結論失效。
     - 測試工具強制的失敗不計入。
     - 下一局匯入時，這份成績會參與隔離和排名。
2. **#122 為什麼偶爾還是有關門動作**
   - 反組譯 EFT 的 `BotDoorOpener` 找到原因：Bot 自己的大腦，在「門開著、而且擋在要走的路線上」時，會呼叫 `Interact(Close)` 把門關上（`InteractionWithDoor`）。
   - 唯一的例外是 `ForcedNotClose`：15 s 內有 Bot 開過這扇門（`NavMeshDoorLink.LastOpenByBotTime`）。EFT 的 Bot 自己開門時會蓋這個章；Core v2 的 Vault／Climb 門沒有對應的 door link，所以從來沒蓋章，結果翻越中的 Bot 自己的大腦把門關了。
   - Door Overhaul 的「身體推門」只對主玩家生效（`DoorPusher` 只處理 `MainPlayer`），所以不是它。
   - 門開著時沒看到門，是因為行進線的膠囊打到的是門框，而門框不在 Door 底下。
   - 修正：
     - 收集場景的 `NavMeshDoorLink`（每局一次）；
     - Agent 經過的門（開著，或自己要求開的）每 1 s 蓋一次 `LastOpenByBotTime`，EFT 的 Bot 就會讓門保持開著；
     - 膠囊沒打到門板時，改用門的 door link 找行進線上的門；
     - 門板正在關（互動中、開啟比例變小）時先等它關好再重新開門，不再在 0.66 時就當成可以通過。
3. **開門沒有動畫**
   - EFT 的 Bot 開門也是呼叫同一個 `StartDoorInteraction(Open)`，由它切換到 `DoorInteraction` 狀態，用動畫事件推門，所以呼叫本身會播動畫。
   - 和 EFT Bot 的差別在於：
     - EFT 的 Bot 會先看向門（`LookPoint`）；
     - 先暫停衝刺（`SprintPause 4`）；
     - 走到 0.3 m 內才開門。
   - RC170e 補上了前兩點：先轉向門（35° 內，最多 0.8 s），開門前關掉衝刺並暫停 4 s。
   - 另外記錄開門時的玩家狀態，以及有沒有進入 `DoorInteraction`／`Open` 狀態，下一局可以直接確認動畫有沒有播放。
   - RC170d 的門事件不小心把 `distance`、`waited` 註解掉了，已經恢復。

**記錄**
- `link.hygiene`：匯入時記錄隔離的紀錄、原因、舊證據與 v2 成績；去重後記錄每筆重複對應到哪一條。
- `link.edges`：新增 `key`、`dupOf`、`evidence`、`v2`。
- `v2.ledger`：成績簿的寫入與錯誤。
- `v2.agent.door`：新增 `closing`、`face:<角度>` 兩個動作，以及 `stateAtOpen`、`interactState`、`keptOpen`。
- `v2.agent.summary`：
  - `doors` 新增 `keptOpen`、`closingWaits`、`faced`、`faceTimeouts`、`interactStates`、`linkFallbacks`；
  - 新增 `hygiene`、`ledgerForcedSkipped`。
- 分析報告新增「RC170e」一節。

**離線驗證**
- QA 第 20 節（RC169 共 745 項）涵蓋：
  - 每條隔離規則的邊界；
  - Core v2 成績優先於舊證據；
  - 同一處判定、排名、去重（同分保留小 id、不動 Walk）；
  - 匯入 `PlayerValidated`／障礙物／證據；
  - 成績簿計數、換版本、檔案來回讀寫；
  - 門的行進線判定（door link 備援只採用開著或擺動中的門）、關門判定、等待、轉向與蓋章；
  - 沒有任何 Core v2 檔案同時提到 Data/Learning 又寫檔；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 舊的 pin 都通過，不需要遷移。

**還沒實機驗證：**
- 蓋章後 #122 的門是不是真的不再被關上；
- 開門動畫有沒有出現（看 `interactState`，以及報告的「EFT interaction state reached」）；
- 去重後，剩下那條是不是都走得到（Sweep 應該不再出現同一道圍籬互相搶路）；
- Jump #90、#91 被隔離後，原本走 Jump 的地方會改走其他路線。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現 `Bot Traversal 1.0.1 loaded: V2-RC170e-SPT416`。
2. 「16 範圍」填 `vault`，按小鍵盤 6 跑完一次。這次只剩 35 條，跳過的應該很少；報告的 RC170e 節會列出隔離和重複的紀錄。
3. 「16 範圍」填 `122`，連跑 4～5 次，門開著或關著都試。門應該保持開著，或先開門再翻越；`closingWaits` 應該很少。另外留意開門時有沒有手部動作。
4. 跑完後 `BepInEx/plugins/BotTraversal/Data/CoreV2/bigmap.v2outcomes.json` 應該存在，`Data/Learning` 下的檔案修改時間不變。
5. 把 `LogOutput.log` 和這局的 jsonl 傳回來分析。

## RC170d：逐條測試每次重新算路、穿越中不再誤判、Vault／Climb 先開門（分析 `20261114-100923-734-bigmap-g2`）

**上一局（RC170c，`vault` 完整跑完一次）的結果**
- 遠距離：已正常執行（ORBIT 睡眠豁免有效）。
- Vault／Climb：72 次中 70 次成功，`landingInvalid` 0 次。
- 逐條測試 116 次嘗試：成功 68、`Unrouted` 25、`LinkNotUsed` 21、失敗 2。48 條只有 12 條通過、1 條失敗、35 條未驗證。

**根因與修正**
1. **「不執行、直接穿過障礙物」**
   - 14 次 `LinkNotUsed` 時 Agent 一直是 Idle，從沒接手；BotMover 直接把身體「瞬移」過去（`test.jump` 1.0～2.4 m）。
   - 原因：逐條測試每次嘗試都送到**同一個目標點**。`GoToPoint` 沒有 `force` 時，BotMover 判定是同一條路（`IsSameWay`），沿用上一次的路徑，路徑索引已經在 link 之後。Agent 往前找不到 link，所以不接手。
   - 這也解釋了「成功、失敗、成功」交替出現：上一次在 link 後被取消，下一次就沿用舊路徑；上一次走到終點，下一次才會重算。
   - 修正：
     - 逐條測試下目標時一律 `force`，每次都重新算路；
     - 下達後再確認 link 在 BotMover 目前的索引**之前方**，否則記為 `issuedRouteBehindLink`；
     - Agent 的掃描記憶加上路徑點陣列比對，擺位時清空。
2. **穿越到一半被判「沒用到 link」**
   - 7 次（#132 ×3、#27 ×3、#109）Agent 正在 Execute，測試跑的 2 m 到達半徑已經涵蓋 settle 點，所以先判定「到達」。
   - 修正：Agent 還在處理這條 link 時，「到達」先暫緩，最多等 12 s，由 Agent 自己的結果決定。Agent 回到 Idle 都沒有結果才記 `LinkNotUsed`；超過 12 s 記為失敗 `agentStillBusy`。
3. **Sweep 連續跳過好幾條**
   - 和之前的亂傳送無關，那些都沒有傳送（`teleported: false`，每條約 1 s）。
   - 原因：同一道圍籬上有好幾條平行的 Vault link，從 3.5～7 m 後方出發時，最短路線都走隔壁那條。例如 #26、#138、#36 都走 #128；#15 走 #22；#16、#12 走 #134。所以這條 link 第一次就被放棄（`routeDoesNotUseLink`）。
   - 修正：起點候選在最後加上入口正後方 2 m 和 1.2 m，原本 7 個的順序不變。
   - `Unrouted` 記錄的 start／target 改成這條 link 自己的 staging／settle，不再顯示上一次的位置。
4. **小門第一次通過後被關上**
   - #122 是穿過小鐵門（`Outside_Door_Metal_20_R_210-100`）的 Vault。第一次撞到的是門框（門開著）→ 成功。第二、三次撞到的是門板 `..._door_BALLISTIC_metalthin` → `vaultBackOnEntrySide`，之後冷卻 120 s。TraceSix 在第二次之前記到「A door moved」。
   - 誰關的：PIT 的 `FollowerDoorAutoClosePatch`（postfix `BotDoorOpener.WantPassTheDoor`）只對 PIT 隊友生效，測試 Scav 不受影響。比較可能是 **Door Overhaul 的物理門**（彈簧、擺動、門閂）被身體推回去。這點還沒實機確認，所以 RC170d 會記錄通過後的門狀態。
   - 修正：Vault／Climb 在注入前沿著行進線找門，使用和 Walk 相同的開門規則：
     - 走到把手；
     - 用 EFT 的 `StartDoorInteraction(Open)` 開門；
     - 門打開到 60% 再繼續助跑。
   - 等門期間，入口計時和無進度計時都暫停。
   - 門鎖住時，照 Walk 的規則交給仲裁器繞路。

**記錄**
- `v2.agent.crossing` 的 `vault` 新增 `door`（行進線上的門：id、狀態、可否操作、開啟比例）。
- Vault 結果新增 `doorHeld`（等門秒數）和 `doorAfter`（通過後那扇門的狀態）。
- `v2.agent.door` 新增 `cls`。
- `test.target` 新增 `force`。
- `test.sweep.attempt` 新增 `runEndDeferred`。
- `test.sweep.done` 新增 `runEndsDeferred`、`runEndsDeferredResolved`、`routesBehindLink`。
- 分析報告新增「RC170d」一節。

**離線驗證**
- QA 第 19 節（RC169 共 714 項）涵蓋：
  - 強制重算路、link 必須在前方、掃描記憶；
  - 2 m／1.2 m 起點；
  - 暫緩到達的邊界值與順序；
  - 門規則適用的類別；
  - 行進線找門、等門時暫停計時、Execute 中先跑門規則再跑 Vault；
  - 記錄欄位；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 舊 pin 遷移：RC169h「7 個起點」改成 9 個，意義不變（全部在入口側、彼此不重複）。

**還沒實機驗證：**
- 小門被關上到底是不是 Door Overhaul 造成的（看 `doorAfter`）；
- Door Overhaul 的門用 `StartDoorInteraction` 能不能正常打開；
- 入口後方 2 m／1.2 m 起點的助跑距離，對 Vault 是否足夠（不夠時會先走 LeadIn）。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現 `Bot Traversal 1.0.1 loaded: V2-RC170d-SPT416`。
2. 「16 範圍」填 `vault`，按小鍵盤 6 跑完一次。觀察以下幾點：
   - 不應該再看到 Bot 沒有動作就直接穿過障礙物；
   - 跳過的 link 應該明顯變少；
   - Bot 穿越後落地時，不應該被記成「沒用到 link」。
3. 「16 範圍」填 `122`，單獨跑幾次。第二、三次如果門是關的，Bot 應該會先走到門邊開門再翻越。
4. 把 `LogOutput.log` 和這局的 jsonl 傳回來分析。

## RC170c：Bot 主動轉身、Climb 接續下落、逐條測試不再亂傳送、遠距離不再被停用（分析 `20261113-214038-897-bigmap-g2`）

**上一局（RC170b，完整跑完一次 num6）的結果**
- Vault／Climb：74 次成功、13 次部分成功、18 次失敗；注入 88 次，注入當下全部是 `Run`、面向偏差約 0°。**注入本身是好的，問題在注入之前和之後。**
- 失敗事件中 `vaultEntryNotAcquired` 67 次，59 次停在 RunIn，原因多半是 `heading`：面向差 13～30°，而且好幾秒都轉不過來。
- `landingInvalid` 13 次，**全部是 Climb**：爬上去之後站在障礙物頂上，比 settle 點高 0.4～1.4 m，還差 1.7～1.9 m 才到。等滿 3 s 落地時限後，被仲裁器直接傳送到出口。這就是「climb 之後沒有接續 dropdown」。
- 逐條測試 148 次嘗試中，70 次 `Unrouted`。每次嘗試最多會把 Bot 傳送到 7 個起點，每傳一次才檢查路線，所以看起來像「胡亂傳送、亂走」。另外 88 次 `snapBack` 其實是逐條測試的擺位傳送被誤算。
- #154：在入口 1.56 m 處就接手，但人站在 `Fence_concrete_01` 後面。84 次碰撞中 71 次是正面撞牆，兩次 `noProgress`。
- 遠距離停用：這局 ABC 一次都沒有想剔除測試 Bot（覆寫 0 次），所以不是 ABC。原因是 **ORBIT 3.1.1 Ghost Mode**：離玩家 220～250 m 以上的 Bot 會被「睡眠」，要等玩家回到 200 m 內才醒。LogOutput 中的設定是 `sleep>250m (default-dormant>220m) wake<200m`，Scav 和其他類型都開啟。

**根因與修正**
1. **轉身與側身走路**
   - Core v2 只透過 `BotSteering.LookToDirection` 設定面向，但 SAIN 的 smooth turn patch 等其他模組會覆寫許多 Bot 的轉向，身體不一定轉過去。
   - 移動輸入是相對身體朝向換算的，身體沒轉，就變成側身或倒退走。
   - RC170 的 LeadIn 一路面向障礙物，整段助跑都是倒退或側走。
   - 修正：新增 `MotionDriver.TurnBody`，直接轉動身體，仍然是唯一的寫入者。規則在 `FacingPolicy`：
     - Vault／Climb 的 RunIn，以及 LeadIn 最後 0.8 m：精準轉身，每秒 540°，誤差 1.5° 以內停止；
     - 其他走路：先給轉向 0.3 s，之後若仍偏 20° 以上就直接轉；
     - LeadIn 在離助跑點 0.8 m 以外時，面向行進方向走過去。
2. **Climb 之後接續下落**
   - 新增 `VaultClimbPolicy.Dismount`：動作結束 0.4 s 後，如果人在障礙物頂上（比 settle 點高 ≥ 0.25 m、已越過原始起點、不在下墜、還沒到 settle 點），就直接進入 Settling，走向 settle 點並跳下去。
   - 不再等 3 s 後被仲裁器傳送。
3. **逐條測試只傳送一次**
   - 改成先用 Bot Traversal 自己的路線查詢（與實際執行相同的 link 範圍），找出「路線會經過這條 link」的起點和目標，**之後才傳送一次**。
   - 實際下達的路線和規劃不同時，這次嘗試記為 `Unrouted`，不會再傳送第二次。
   - `noStartPoint`、`routeDoesNotUseLink` 每次結果都一樣，所以第一次就放棄這條 link，記為未驗證，不再浪費三次。
   - 擺位傳送時會結束上一次通過的 snap-back 監看，不再被誤算。
4. **#154 撞牆**
   - 新增入口視線檢查：進入接手半徑後，用 NavMesh raycast 檢查身體到 staging 點之間有沒有牆。有牆就繼續交給 BotMover 繞過去，不接手。
   - 越過 staging 點仍會立刻接手；Tracking 的時間上限照舊。
5. **遠距離不再被停用**
   - ORBIT 有公開 API：`Orbit.Api.OrbitBotControl.SetBotSleepAllowed(BotOwner, bool, string)`。新增 `OrbitSleepGuard`，每秒對以下 Bot 呼叫一次：
     - F12 測試 Bot 和你的 PIT 隊友：整局保持清醒；
     - 其他 Bot：只在 traversal Agent 持有身體時保持清醒，結束後還給 ORBIT。
   - 已經睡著的 Bot 會被 ORBIT 自己喚醒。不 patch ORBIT 的任何方法；ORBIT 的原生 ghost 判斷（`NativeGhostSystem.CanSleep`）本身就會檢查這個 API。
   - 沒有 ORBIT 時什麼都不做。

**記錄**
- summary 新增 `takeoversDeferredBlocked`、`climbDismounts`、`bodyTurns`、`bodyTurnDegrees`、`orbitSleep`。
- Vault 結果／失敗的 `vault` 欄位新增 `dismounted`、`landRise`、`facing`（轉身幀數、秒數、最大誤差）。
- `test.sweep.attempt` 新增 `teleported`；`test.sweep.done` 新增 `planQueries`、`planTeleports`；`test.spawn` 新增 `orbitSleep`。
- 分析報告新增「RC170c」一節。

**離線驗證**
- QA 第 18 節（RC169 共 698 項）涵蓋：
  - 轉身步進與觸發條件的邊界值；
  - 20～144 fps 從任何角度轉到 8° 以內的模擬，最慢 172/540 s 加一幀；
  - Dismount 的邊界值（含本局的實際數字）；
  - 逐條測試立即放棄的規則；
  - 狀態機：有牆時留在 Tracking、越過 staging 仍接手、時限仍有效；
  - ORBIT 只走公開 API；
  - 一次嘗試只傳送一次、轉身只在 `MotionDriver`；
  - `FollowerTraversalTestRuntime` 沒有功能邏輯。
- 兩個舊 pin 已遷移：RC169h 的 `PlaceNext` 改為 `PlanAndPlace`；RC170 的 LeadIn 面向規則。

**還沒實機驗證：**
- `player.Rotate` 直接轉身時，SAIN 或其他模組是否還會把身體轉回去；
- 從障礙物頂上走下去是否每個 Climb 都能落到 settle 點；
- ORBIT 是否真的讓 250 m 外的隊友和測試 Bot 保持活動。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現：
   - `Bot Traversal 1.0.1 loaded: V2-RC170c-SPT416`；
   - 進 raid 後：`ORBIT Ghost Mode present: test bots, followers and bots in a traversal are kept awake ...`；
   - ORBIT 自己的 `BOT SLEEP: blocked bot=...`（每隻測試 Bot 和隊友各一行）。
2. 「16 範圍」填 `vault`，按小鍵盤 6 跑完一次。觀察以下幾點：
   - 進入口前 Bot 會先轉正，不再側身；
   - Climb 爬上去之後會繼續往前跳下；
   - 每次嘗試最多只傳送一次。
3. 把隊友和測試 Bot 留在原地，自己跑到 250 m 以外，再回來確認它們有沒有繼續動作。
4. 用 `154` 單獨跑幾次，看是否還會撞牆。

## RC170b：測試 Bot 不再被 Adaptive Bot Culling 凍結（分析 `20261113-203316-782-bigmap-g2`、`20261113-204049-100-bigmap-g5`）

**上一局（RC170）的結果**
- Vault 注入 10 次，10 次都翻過去並落地（`settle`），注入時全部在 `Run` 狀態、面向偏差 0.0°。**Vault 本身沒有造成卡死。**
- 失敗 8 次，全部是 `vaultEntryNotAcquired`（沒有嘗試）：#127 三次面向一直停在 168.2°，#132 四次停在 70.8°／77.5°。面向在好幾秒內完全不變，表示 Bot 根本沒有在轉身。
- 23 次 `test.stuck`：有路徑、input 1.0，但 `moving false`、身體在 `IdlePlayerState`，距離玩家 2.9～17 m（一次 270 m）。Agent 沒有持有身體。這些時段和上面兩條 Vault 失敗重疊。
- 逐條測試不會因為離玩家遠而自己停止；`botGone` 是按了清除鍵（`test.clear`）才結束的。

**根因：Adaptive Bot Culling 1.2.0**
- 設定：`Disable AI = true`、`Only suppress when culled = true`、`Disable body Animator = true`。
- Bot 被剔除時（不在畫面內、被 culling grid 擋住，或超過 LOD 距離），ABC 會停掉它的大腦、BotMover、轉向和動畫器。所以只有你剛好看著它時才會動、才會轉身，看起來就像「角度偶爾對上才執行」。
- **回答「離玩家太遠會不會被停止」：** 會，但不只是距離。只要不在你的畫面內，近距離也會被停止。Bot Traversal 自己的 StandBy 已經關掉，這是 ABC 做的。
- 另外發現：ABC、ABPS、ORBIT 都比 Bot Traversal 晚載入（LogOutput 第 747 行 Bot Traversal，805 ABC，807 ABPS，850 ORBIT）。所以 RC167／RC168 的「ABPS 清除保護」和「ORBIT 不接管測試 Bot」在 Awake 時找不到目標，**從來沒有生效**。

**修正**
- 新增 `CullingExemption`，對 ABC 的三個判斷加 postfix：
  - `ShouldSuppressAi` → 不抑制（大腦、mover、轉向）；
  - `IsPlayerCulled` → 不算被剔除（定期視線感知）；
  - `IsPlayerEffectivelyVisible` → 算可見（動畫器、呈現、聲音）。
- 適用對象（`CullingPolicy.Exempt`）：F12 測試 Bot，以及 traversal Agent 正持有身體的 Bot（Vault／Climb／Drop 途中動畫器不能被關）。其他 Bot 照 ABC 原本的決定；模型的顯示剔除仍交給 ABC。
- ABPS 清除保護、ORBIT 排除和 ABC 豁免都改成在進入 raid 的第一幀安裝（只裝一次）。
- **記錄：**
  - `test.spawn` 新增 `cullingExemption`、`abpsDespawnGuard`、`orbitExclusion`；
  - `test.stuck`（probe）、`test.result` 和 Vault 失敗的 `vault` 欄位新增 `culling`：ABC 對這隻 Bot 想剔除幾次（`ai`／`cull`／`visible`）、多久之前；
  - 分析報告新增「RC170b」一節。
- QA 第 17 節：規則、三個 patch 只會「解除剔除」、不碰顯示剔除、延後安裝的順序、記錄欄位、`FollowerTraversalTestRuntime` 沒有功能邏輯。

**還沒實機驗證：** 豁免是否真的讓 Bot 在你背後也持續移動、轉身。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現：
   - `Bot Traversal 1.0.1 loaded: V2-RC170b-SPT416`；
   - 進 raid 後出現 `Adaptive Bot Culling present: ... (3 method(s))`；
   - `late guards: abpsDespawn=True ... orbitExclusion=True`。
2. 和 RC170 一樣：「16 範圍」填 `vault`，按小鍵盤 6。**這次刻意轉身不看 Bot**，也走遠一點，確認它照樣移動、對準入口、翻越。
3. 再用 `walk` 或 `153` 跑一次，確認 Walk 沒有變差（G2）。

## RC170：Vault／Climb 執行器與 Walk 精準步態（分析 `20261113-173054-615-bigmap-g2`）

**上一局（RC169g）的結果**
- Core v2 Walk：成功 52 次，失敗 0 次。各條：#153 14、#203 17、#220 8、#159 5、#161 4、#41 3、#156 1。Drop：成功 11 次，失敗 0 次。
- #153 執行階段失敗 1 次（`lateralDrift`），所以是 15 次中成功 14 次（93%），達到 G1 門檻（至少 3 次、成功率 ≥ 90%）。失敗後仲裁器改走 #156，成功。
- **失敗的根因：** 那隻 Bot 在衝刺中以 4.07 m/s 接手。它在入口處沒有轉進通道，反而往東多衝了約 2.4 m。
  - 舊核心的 WalkThrough 有「精準步態」：遇到以下任一種情況，就放開衝刺、改用走路（速度 ≤ 0.65）：
    - 偏離路線超過 0.22 m；
    - 面向偏差約 20° 以上；
    - 煞車距離 `max(1.2, 0.25 + 0.3v + 0.08v²)` 之內有急轉彎。
  - Core v2 沒有這條規則。
  - 其他以 4.8～5.5 m/s 衝刺接手的都成功了，所以衝刺是風險因素，不是唯一原因。
- **9 次 `test.stuck`：** 這些是測試工具的問題，不是 traversal 的問題。目標點在上層（y = 3.45），Bot 站在正下方（y = 0.8），2 m／2.5 m 的抵達判定永遠不會成立，而 mover 又沒有路徑。手動下目標時請避開樓上。
- **排隊等待 p90 4.68 s（目標 3 s）：** 不是品質關卡。長的等待都排在慢的 Drop 或門後面（#220、#159、#41）；#153 的等待都 ≤ 1.94 s；交接空檔 p90 只有 0.35 s。
- `LogOutput.log` 沒有任何 Bot Traversal 錯誤。這一局用的是舊 DLL，逐條測試沒有跑到。
- G1、G2 都通過（G2 沒有對照資料，所以不算變差），依照 G7 開始做新功能 RC170。

**1. Walk 精準步態（修正 #153 那一次失敗）**
- 移植舊核心的規則（`WalkPolicy.Precision`）：上述三個條件任一成立時，放開衝刺，速度上限 0.65。
- 還沒進入通道之前，轉進通道那一下就算作「下一個轉彎」。
- 記錄：`v2.agent.result` 新增 `gait`：
  - `precisionSeconds`：精準步態的秒數；
  - `sprintReleased`：有沒有放開衝刺；
  - `sprintAtTakeover`：接手時是否在衝刺；
  - `speedAtTakeover`：接手時的速度。

**2. Vault／Climb 執行器（`VaultClimbExecutor`，依照 `docs/CoreV2-VaultClimbContract_zh-TW.md`）**
- **流程：**
  1. LeadIn：先倒退到原始起點後方 1.2 m 的助跑點，面向障礙物。
  2. RunIn：沿著行進線走向原始起點，放開衝刺；面向沒對齊時用 0.6 的速度，對齊後 0.9。
  3. 在入口條件連續成立 0.06 s 後，把學到的參數一次寫進動畫器（不呼叫 `TryVaulting`）。
  4. 等引擎的 Vault／Climb 動作播完；這段時間 Core v2 完全不寫輸入。
  5. 確認穩定落地，再走到 settle 點。
- **入口條件（舊核心的數字）：**
  - 距原始起點 ≤ 0.55 m，位置在起點前 0.24 m 到過起點 0.10 m 之間。
  - 面向偏差：Vault ≤ 8°，Climb ≤ 12°。
  - 橫向偏差 ≤ 障礙物半寬 − 0.32 m（Vault 至少 0.16 m，Climb 至少 0.22 m，最多 0.75 m）。
  - Vault 要在 Run／Sprint 狀態，而且前進了 0.08 m。
  - Climb 不能在衝刺，高度差 ≤ 0.40 m。
  - 走過頭就倒退重來，最多 2 次，之後記為 `vaultEntryNotAcquired`，算作「沒有嘗試」，交給仲裁器的入口步驟。
  - 注入前比照舊核心，檢查是否已經在動作中、正在開門、正在治療、手上有手榴彈。任一成立就不注入，記為 `vaultBodyBusy`，同樣算作沒有嘗試。
- **注入之後：**
  - 0.35 s 內沒有進入動作狀態、身體也沒有往前動，記為 `vaultNoState`，並清掉動畫器的 bool。
  - 落地後如果還在入口那一側，記為 `vaultBackOnEntrySide`；落到 settle 點以下，記為 `landingInvalid`。
- **發布條件：** 必須有有效的 `NativeVaultParameters`，否則不發布，原因是 `vaultParametersInvalid`。
- **F12：**
  - 「07 對象」與「14 逐條測試」的說明加入 Vault／Climb。
  - 「16 範圍」可以填 `vault` 或 `climb`（兩個都代表 Vault／Climb 類）。
  - 逐條測試會把 Vault／Climb 納入；Jump 仍列為 `notTestable`。
- **記錄：**
  - `v2.agent.vault`：每次注入一筆，含入口取樣——距離、前後、橫向與容許值、面向、身體狀態、是否衝刺、速度、修正次數、各條件擋下的次數。
  - `v2.agent.crossing`、`v2.agent.result`、`v2.agent.failure` 新增 `vault` 欄位，記錄停在哪個階段、為什麼。
  - summary 新增 `vaults`、`climbs`、`vaultInjections`、`vaultNoState`、`vaultEntryFailures`、`sprintReleases`、`walkPrecisionReleases`。
  - 分析報告新增「RC170: Vault / Climb, Walk precision gait」一節。

**離線驗證（G8）**
- QA 第 16 節：每條入口規則都在邊界值測過。
- 8 種起點在 60／30／20 fps 下各模擬一次進場（Vault、Climb 都測）：
  - 起點：線上 3 m 外、站在原始起點、走過頭、在側面、背對、側身等；
  - 60 與 30 fps：全部一次取得入口，不需要修正；
  - 20 fps：也全部取得，但共需要 14 次倒退修正。**主機幀率很低時，Vault 會比較慢。**
- 另外檢查了注入的順序、只有一個注入呼叫點、動畫器只在 `MotionDriver` 寫入。

**還沒實機驗證的：** 整個 Vault／Climb 執行器，以及 Walk 精準步態。這是第一次用 Core v2 觸發引擎的 Vault／Climb。

**測試方式**
1. 安裝 DLL 後，`LogOutput.log` 應該出現 `Bot Traversal 1.0.1 loaded: V2-RC170-SPT416`（RC170b 起為 `V2-RC170b-SPT416`）。
2. 在 Customs 平坦處生一隻測試 Bot，「07」選 `LastSpawned`。
3. 「16 範圍」填 `vault`，按小鍵盤 6 開始逐條測試。Vault／Climb 約 47 條 × 3 次，估計 40～50 分鐘，可以中途停止。
4. 再把「16」改成 `walk`，或填 `153`，確認精準步態沒有讓 Walk 變差（G2）。
5. 手動下目標時避開樓上或屋頂（上一局 9 次 stuck 都是這種情況）。
6. 觀察 Bot 翻越時：有沒有先倒退到障礙物前、對齊、走過去，引擎有沒有播出翻越或攀爬動畫，落地後有沒有繼續走。

**你下一次提供記錄時，我會看：**
1. `RC170` 一節：Vault／Climb 每條的成功次數；注入時的身體狀態（Vault 是否在 `Run`）；失敗在哪個階段、原因是什麼。
2. `Link sweep`：Vault／Climb 有多少條 pass／fail／unverified，Walk、Drop 有沒有變差。
3. `gait`：#153 以衝刺接手時有沒有放開衝刺，結果如何。
4. `vaultNoState`：如果很多，代表引擎沒有接受注入，RC170b 要改注入方式。

---

## RC169h：逐條 Link 測試工具與 Vault／Climb 契約對照表

**這一版是什麼：** RC169g 的全部修正，加上兩件 RC170 的前置工作。Core v2 的走法沒有再改，所以你可以一次測兩件事：RC169g 的排隊修正，以及新的逐條測試。

**1. 逐條 Link 測試（F12「Bot Traversal Test Tools」新增 14、15、16）**
- **做什麼：** 讓一隻測試 Bot 依序走過每一條已發布的 Walk、Drop link，每條各走數次，每條的結果各自計算（G1 關卡需要的就是這個）。之前手動下目標，9 局只走到 11 條，發布的約 100 條。
- **怎麼用：**
  1. 開啟「01 啟用測試工具」。
  2. 在平坦處生出一隻測試 Bot（小鍵盤 7），「07 套用對象」選「最後生成」（`LastSpawned`）。
  3. 按「14 逐條Link測試快捷鍵」（預設小鍵盤 6）開始；再按一次停止。
  4. 「15 次數」預設 3（G1 至少要 3 次）；「16 範圍」空白＝全部，也可以填 `153,159`、`150-160`、`walk`、`drop`。
- **每次嘗試：** 把測試 Bot 傳送到 link 入口那一側（沿軸線往後 7、5、3.5 m，或繞著入口 5 m 的四個點；必須走得到入口、沒有牆隔著、沒有別的身體），用一般的「原生目標」送到出口後方 3 m。送出後檢查這條路徑真的經過這條 link，沒有就換下一個起點；全部起點都不經過就記為「未驗證」。
- **只動測試 Bot：** 不碰 PIT 隊友和一般 Bot。每次嘗試前會清掉上一次失敗留下的整類冷卻與仲裁紀錄，所以一次失敗不會讓後面的 link 全部繞路。
- **不能測的：** Vault／Climb／Jump 還沒有執行器，只列在開始事件的 `notTestable`（Vault／Climb 47 條、Jump 12 條）。RC170、RC171 完成後再納入。
- **時間（估計，沒有實測過）：** 約 100 條 × 3 次 × 18 秒 ≈ 90 分鐘。可以分段測：先用範圍篩選，或跑一段後停止，已完成的 link 的結果都已經寫入記錄檔。
- **記錄：** `test.sweep.start`、`test.sweep.attempt`（每次嘗試：結果、原因、秒數、起點、終點、路徑上的 link）、`test.sweep.edge`（每條 link 的結果與判定：pass／fail／unverified）、`test.sweep.done`（各類別統計、失敗清單、未驗證清單）。分析報告新增「Link sweep (RC169h)」一節。
- **判定：** 嘗試 ≥ 3 次且成功率 ≥ 90% 為 pass（partial 算成功）；有失敗且低於 90% 為 fail；有效嘗試不足 3 次或「沒有經過這條 link」為 unverified。

**2. Vault／Climb 舊核心契約對照表（G4）**
- 新文件 `docs/CoreV2-VaultClimbContract_zh-TW.md`。重點：
  - 舊核心**不是重播示範**：先走到原始起點 0.55 m 內（Vault 夾角 ≤ 8°、Climb ≤ 12°、橫向由障礙物寬度決定），再把學到的高度、長度、後方比例、前進速度**直接寫進動畫器**並設定 `DoVault`／`DoClimb`，一次性觸發，然後等引擎動作播完。
  - 引擎的偵測函式 `TryVaulting` 回傳 true 就代表動作**已經開始**，不是無副作用的檢查，所以路線圖原本的「開始前用引擎偵測確認」要改。
  - `MotionSamples` 只是「玩家示範過」的證明，原生執行不用它；輔助重播、原生跳躍後備、前跳後備都不搬進 Core v2。
  - Customs 的 Vault 47 筆、Climb 40 筆，參數欄位幾乎全有；Vault 的 `EgressSamples` 只有 3 筆。
  - RC170 第一步要補讀幾個還沒逐行確認的函式，並實測 `MotionDriver` 如何進入 Run 狀態（舊核心 Vault 要求 Run／Sprint 狀態）。

**RC169g 的重測重點照舊**（見下一節）：#153 排隊、單隻、其他 link 多隻一起走。現在可以用逐條測試一次涵蓋。

**你下一次提供記錄時，我會看：**
1. `Link sweep` 一節：有多少條 pass／fail／unverified；fail 的原因。
2. `RC169g wait spots` 和 `Approach failure`：排隊修正有沒有效。
3. 逐條測試和手動測試在 #153 的結果是否一致。

---

## RC169g：#153 排隊後的接近路線（`20261113-163008-348-bigmap-g2`）

**RC169f 實測結果：** 沒有 BT 例外，其他 link 沒有退步（#203 10/0、#161 5/0、#159 3/0、#220 4/0）。**#153：接手後 8 次全部通過（路線、入口、關卡都照預期），但有 4 次在接手前就失敗**，失敗的 4 隻全是「要排隊」的 Scav。隊友（舊核心）這一局正常。

**1. 為什麼「前面幾隻成功、後面的撞牆」**
- 第一隻 Bot 直接從自己的路線接近起點，在 1.5 m 內接手，然後沿 RC169f 的路線走過去：8 次都成功。
- 後面的 Bot 到的時候 link 還有人在走，所以要排隊。Core v2 排隊的做法是：
  1. 在起點「後方」沿 link 軸線（起點→終點的反方向）找等待點。#153 的軸線朝北，所以等待點選在起點南邊 3 m 的 (-153.80, -50.97)。
  2. 用一條直線走到等待點；輪到它時，再用一條直線走回起點，要走到 0.45 m 內才接手。
- 問題是起點南邊被截圖裡那道牆隔開了：Bot 其實是從西北邊、穿過兩片水泥牆之間的窄縫來的，等待點卻在牆另一側的凹處。輪到它時，直線往東北走，被牆擋住，只能貼著牆往北滑，停在牆角 (-153.81, -48.0)，離起點 1.5 m，0.75 秒沒有進展就判定 `approachStalled`，交給仲裁者繞路。4 次失敗的位置都是這個牆角。
- 也就是說，RC169f 把「走過 link」改成照隊友的契約，但「排隊、走回起點」這一段還是直線，而且等待點不看實際走不走得到。

**2. 舊核心怎麼做**
- 舊核心排隊時讓 Bot **停在自己來的路上**（`CommitCapabilityPortalHold`），不會另外找一個點，所以不會跑到牆的另一邊。

**修正：**
- **沿 NavMesh 走，不走直線：** 走到等待點、從等待點走回起點、重新接近（RetrySame／Restage）都改成先算一條 NavMesh 路徑（不經過 link），沿轉角一個一個走（0.35 m 內換下一個轉角）。進展也改成以「路徑剩下的長度」計算。算不出路徑時才退回直線，並記錄次數。
- **等待點優先放在自己來的路上：** 沿 Bot 自己的路徑（BotMover 到起點之前的轉角）往回 1.2 m、2.2 m、3.2 m…排成一列，不左右錯開（來的路可能就是窄縫）。這和舊核心「停在來的路上」是同一個想法，只是彼此間隔 1 m。
- **等待點必須「走得到」：** 不管是哪一種等待點，從起點到那裡的 NavMesh 路徑長度不能超過直線距離 × 1.5 + 1 m；超過代表中間隔著牆，不採用。Restage 的「起點後方 1 m」也套用同樣的檢查。
- 接手和走過 link 的部分（RC169f）沒有改。

**離線驗證（第 14 節，22 項）：** 用這局的實際座標建模：記錄到的等待點、起點、Bot 停住的牆角，以及西側的 L 形牆。
- 舊做法：從記錄到的等待點直線走回起點，會沿牆往北滑，停在 (-153.8, -48.0) 左右的牆角，觸發 approachStalled。和實機一致。
- 舊等待點會被新規則拒絕：從起點繞過牆走到那裡要 8.6 m，直線只有 3.4 m。
- 新做法：來的路上前 4 個等待點都走得到，每一隻都能沿轉角穿過窄縫回到起點 0.45 m 內，中途沒有停滯。
- 沒有障礙時，兩點路徑和原本的直線完全一樣。
- 這是簡化模擬，牆的位置是依記錄推出來的，不是實機結果。

**新增的記錄：**
- `v2.agent.waitSpot`：`source`（arrival／axis）、被拒絕的候選和原因（例如 `detour8.6`）、`route`（是否沿 NavMesh、轉角數、長度）。
- `v2.agent.admitted`：走回起點的 `route`。
- `v2.agent.failure` 的 `approach`：目標（等待點／起點／restage 點）、離起點多遠、等待點和來源、路徑走到第幾個轉角、還剩多少。
- `v2.agent.summary`：等待點來源與被拒絕的次數、沿 NavMesh／直線的路徑次數。
- 分析報告新增「RC169g wait spots」和「RC169g … failure」兩行。

**品質檢驗（這一版的檢討）：**
- RC169f 的契約對照表只比對了「走過 link」這一段，**沒有比對排隊和接近**。這兩段同樣是 Core v2 在 lane 外自己驅動身體，也同樣是直線。對照表已補上這一列（`docs/CoreV2-QualityReview-RC169f_zh-TW.md` 第 3、8 節）。
- RC169f 的模擬只測了「直接接手」這一條進入路徑，沒有測「排隊後被放行」。新增規則：每一種進入 Execute 的路徑（直接接手、排隊放行、重試／restage）都要有模擬。
- 新增關卡 **G8**：Core v2 在 lane 外移動身體時一律沿 NavMesh 轉角，不能用直線朝世界座標走；有靜態檢查。
- 對照表（G2）這局顯示 #153 為 ok（Core v2 8/12，隊友 5/9），原因是隊友前 4 次失敗來自示範路線起點在圍籬西側。G1 逐條關卡有正確擋下 #153（8/12 < 90%）。所以這一版仍然是修正版，不是 RC170。

**重測重點：**
1. **#153 排隊：** 一次放 3～4 隻 Scav 同時走 #153（讓後面的要排隊），至少 8 次。目標 ≥ 90% 通過、不傳送。
2. **#153 單隻：** 確認 RC169f 的走法沒有被影響。
3. **其他 Walk／Drop link 也讓多隻一起走**（#161、#203、#41／#44），因為這一版改的是所有 link 的排隊和接近。
4. **分析：** 看「RC169g wait spots」一行：`arrival` 應該佔大多數，`routes … along NavMesh corners` 應該接近全部。如果還有失敗，看「RC169g Approach failure」那一行停在第幾個轉角、還剩多少。

## RC169f：#153 根因修正與品質檢驗（`20261113-151137-181-bigmap-g2`）

**RC169e 實測結果：** 沒有 BT 例外。斜坡的合成 link #220 通過 4/4，隊友和 Scav 都能走（你確認過）。#161 開門 4/4、#203 4/4。仲裁者 14 次決策，最長 2.01 秒。**#153 仍然是 1 次成功、7 次失敗，全部以傳送結束。**

**1. #153 為什麼一直失敗**
- RC169e 新增的失敗紀錄第一次給了答案：7 次失敗撞到的都是同一個物件 `Fence_concrete_01`（水泥圍籬），撞擊面朝西。也就是說 Bot 站在圍籬的**西側**，而通道在東側。
- 這條通道的走法是：從停穩的起點 (-152.3, -47.9) 先往東到 (-151.9, -47.8)，繞過圍籬南端，再轉向北走。
- Core v2 的走法是：在起點周圍 0.9～1.6 m 內（任何方向）就接手，然後朝「起點到終點的直線」上前方 1 m 的點走。從 log 看 Bot 是從西側接近的（上一局有一次停在 (-153.8, -48.1)；這一版起會記錄接手時的位置）。接手後直接往東北走，就撞上圍籬的西面，之後一路貼著圍籬往北。
- RC169e 的「不再往外滑」沒有幫助，因為問題在一開始就站錯邊（這局向外滑動被擋下 239～324 次，Bot 只是改成原地推牆到逾時）。

**2. 你的問題：是不是沒有套用相同的泛化 Contract？**

**是。** 對照同一局舊核心隊友在同一條通道（舊編號 #195，同一筆學習資料）的紀錄：

| 項目 | 舊核心（隊友） | Core v2（RC169e 以前） |
|---|---|---|
| 停穩的起點 | 只當作接近點 | 當作通道的起點 |
| 實際入口 | 原始起點，橫向誤差 0.22 m 內才開始走 | 沒有；最遠 1.6 m 外就開始走 |
| 路線 | 玩家實際走過的點，偏離不到 0.11 m | 一條直線 |
| 起步前 | 用膠囊掃過路線，被擋住就不走，並記錄擋住的物件 | 沒有 |

- 隊友第二次示範（546～558 秒）4/4 通過，用的就是上面這套做法。
- 補充一個你可能沒注意到的細節：隊友第一次示範（281～297 秒）其實也失敗了 4 次，原因同樣是這道圍籬。那一次你的路線起點在圍籬西側，舊核心在起步前就檢查出「圍籬擋住第 0 段」而放棄。所以舊核心也依賴示範的路線品質，但它失敗得快、而且知道原因。
- RC168 匯入學習資料時只保留了兩個端點（當時的設計是「執行器參數留在舊檔案」），所以路線和實際入口都沒有帶進 Core v2。這是設計決定造成的缺口，不是單一的程式錯誤。

**3. 你的問題：目前還沒有使用到 add NavMesh 的功能嗎？**
- **有在用 link。** Core v2 從 RC166 起用 `NavMesh.AddLink` 發布私有 link。這局 Bot 的路徑經過 #153 共 8 次，路徑規劃沒有問題；失敗的是「走過去」這一段。
- **沒有加 NavMesh 地面。** 我查了遊戲原始碼：EFT 自己不會在執行時加 NavMesh 地面或 link，只有門會用障礙物切割 NavMesh。而且新加的地面不會自動和原本的 NavMesh 接起來，還是要靠 link，Bot 也還是要有人帶著走過那一段。所以它不能取代這次的修正。

**修正（把舊核心的 WalkThrough 契約移植到 Core v2）：**
- **匯入路線：** Walk 類 link 現在帶著學習資料裡的路線：停穩起點 → 原始起點 → 路線取樣 → 原始終點 → 停穩終點。Customs 匯入的 69 條 Walk 類 edge 中，有 62 條因此有了形狀。
  - 離直線太遠（2.5 m）、高度差太大（2 m）、往回走的取樣會被丟掉。
  - 路線長度超過直線兩倍加 2 m 時，退回直線。
- **先到入口：** 接手後，Bot 先走到路線起點 0.45 m 內。已經站在路線口的不用繞回去。
- **急轉彎關卡：** 路線轉彎超過 35 度的點是關卡，Bot 要走到 0.3 m 內才能轉向下一段，所以不會抄捷徑撞上圍籬的端點。#153 的關卡就在原始起點 (-151.91, -47.80)，那裡轉 68 度向北。
- **沿路線走：** 兩個關卡之間仍然是朝前方 1 m 的點走，但這個點在路線上，不在直線上。偏離、滑動限制、完成判定都改成以路線為準。
- **起步前檢查路線（只記錄）：** 接手時用膠囊掃過每一段，記錄第一個被實心物件擋住的段和物件名稱。這一版不會因此取消通過，先收集資料；之後會轉成強制（見路線圖 RC171）。

**離線驗證：** 用這條通道的實際座標加上一道模擬圍籬測試。舊的直線走法從西北邊接手會停在圍籬西側、永遠走不完（和實機一樣）；新的走法從起點周圍 42 個位置接手，42 次都從東側通過。這是簡化的模擬，不是實機結果。

**新增的記錄：**
- `v2.agent.crossing` 的 `lane`：路線點數、長度、接手時離起點多遠、是否需要先走到起點、第一個關卡、路線檢查結果（被擋的段、距離、物件）。
- `v2.agent.failure` 的 `walk.lane`：停在第幾段、通過了幾個關卡、下一個關卡、是否還在走向起點。
- `link.edges` 的 `lane`（每條 link 的路線點數）、`link.import` 的 `importedLanes`。

**4. 品質檢驗**

完整內容在 `docs/CoreV2-QualityReview-RC169f_zh-TW.md`，重點如下：
- **我這邊的流程缺失：** 同一條 link 在 3 局裡失敗 16 次，我連續 3 個版本修的是症狀（判定為幾何問題、限制滑動），沒有回頭對照舊核心怎麼走同一條通道。路線圖原本就有「Walk 成功率 ≥ 95%」的門檻，實際各局是 0%～75%，我卻每次都把 RC170 列為下一步。
- **測試範圍太小：** 9 局裡 Core v2 實際走過的 link 只有 11 條，發布的約 100 條。
- **從這一版起的關卡（分析報告會自動列出）：**
  - 逐條驗收：每條 link 各自計算，嘗試 3 次以上時成功率要 ≥ 90%。
  - 不比隊友差：同一局裡隊友和 Core v2 都走過的通道會並排比較，Core v2 較差的標記 **WORSE**。
  - 涵蓋率：這一局實際走過幾條 link。
  - 同一條 link 連續兩局未達標時，下一次修正前必須先對照舊核心的執行紀錄和遊戲原始碼。
  - 上面兩項關卡沒通過時，下一個 RC 就是修正版，不是新功能。
- **路線圖只補了原本沒有的項目：** RC170 的兩個前置條件和「逐條驗收」工具、RC171 把路線檢查轉為強制、RC172 的候選 link 要帶示範路線。逐條隔離、連續動作、自救等原本就有的沒有改。

**重測重點：**
1. **#153：** 從南邊（z 約 -48）下目標到北邊（z 約 -40），至少 8 次。目標是 ≥ 90% 通過、不傳送。
2. **帶隊友走同一條通道：** 同一局裡讓隊友也走 #153，分析報告的對照表才有資料。
3. **其他 Walk link 沒有變差：** #161（門）、#203、#159 各走幾次。這一版改了所有 Walk link 的走法，這是主要的回歸風險。
4. **分析：** `python QA/Analyze-RaidLog.py <log>`，看「Quality gates (RC169f)」一節。如果 #153 還是失敗，請看「RC169f lane check」那一行有沒有列出被擋住的段，以及失敗紀錄裡「stopped on segment」是第幾段。

## RC169e：RC169d 實測修正（`20261113-134318-669-bigmap-g2`）

**RC169d 實測結果：** 沒有 BT 例外。DropDown 15/15 通過。開門正常：`approach` → `open` → `opened` 各 1 次，沒有逾時。新匯入的崎嶇路段（北往南，#203）8 次全部通過。仲裁者 12 次決策，最長 2.02 秒。有問題的是下面四項。

**1. 反向崎嶇 WalkThrough（#153，南往北）常撞牆後被傳送（1 次成功、6 次失敗）**
- 每次失敗的情況都一樣：通道長 5.02 m，Bot 走到約 4.2 m 處時，已經偏離中線 1.3～1.6 m（往西），站在比較高的地方卡住。
- 原因：Walk 執行器碰到牆會沿著牆滑開，每次失敗都滑了 43～58 次，越滑越偏，最後爬上旁邊的高處。卡住 1.5 秒後判定「沒有前進」，脫困失敗，最後被傳送到終點。
- 玩家自己走的路線一直在中線附近（偏不到 0.4 m），所以應該是滑得太遠，不是路線本身的問題。

**修正：**
- 偏離中線超過 0.6 m 後，不再往外滑，改為朝中線前方 0.5 m 的點走回去。
- 在通道最後 1/4 卡住時，如果身體已經站在出口那一側的 NavMesh 上，而且走到終點的路很短（不超過 3 m，或直線距離 × 1.5 + 1 m），就算通過，不再判定失敗、也不會被傳送。
- 失敗時記錄更多資料（`v2.agent.failure` 的 `walk` 欄位）：偏離距離（當下與最大值）、向左／向右滑了幾次、被擋下的向外滑動次數、最後撞到的位置和碰撞體名稱、出口那一側的路徑長度。

**2. F12 的 link 按鍵沒有顯示「Not usable」**
- 原因：距離是從玩家的身體算的。你按鍵時正在用自由視角，身體還站在 (-168, 5)，離斜坡約 27 m、離崎嶇路段約 53 m，15 m 內當然什麼都沒有。
- 修正：改成從攝影機的位置算（自由視角也算）。附近沒有不能用的 link 時，也會顯示「Not usable: none within 15 m」，讓你知道按鍵有作用。
- 現在每條不能用的 link 後面會用方括號附上驗證時量到的數值。例如：助跑點每個距離失敗的原因（`noNavMesh`、高低差、被擋住的距離）、離最近的 NavMesh 多遠，或原生路徑的長度。

**3. 斜坡 WalkThrough＋DropDown（約 -142, 11）完全不使用**
- 先更正 RC169d 的說明：RC169d 把斜坡寫成 (-146, -18)，但你說的斜坡（隊友走的那個）其實在 (-142, 11)。路線是先走 1.8 m 跨過一段 NavMesh 的缺口到一塊突出的平台上，再往下跳 2.2 m。玩家分別走過 387 次和 122 次。
- 原因：兩段的銜接點在平台上，不在 NavMesh 上。所以前半段 WalkThrough（#204）的出口不在 NavMesh 上（`exitOffNavMesh`），後半段 DropDown 的入口也不在，兩段單獨都不能當成 link。
- 修正：匯入時把這種「WalkThrough 接著 DropDown」合成一條 Drop link，從 WalkThrough 的起點到 DropDown 的終點，由 Drop 執行器沿直線走過去、往下跳。合成條件：
  - 兩段都至少走過 3 次。
  - 銜接點的位置差在 0.75 m 內、高度差在 0.5 m 內。
  - 銜接點離起點到終點的直線不超過 0.6 m。
  - 銜接點沒有「停穩」紀錄，表示玩家是一路走過去的。
  - 同一段 WalkThrough 只接成功次數最多的那一段 DropDown。
- 以這張地圖的資料估算，會多 3 條合成 link，斜坡那條預計是 #220。新 link 的編號接在最後面，原有編號不變。這條 link 一樣要通過 NavMesh 驗證；如果沒有發布，`link.edges` 和 F12 都會顯示原因和量到的數值。

**4. 帶隊友走斜坡，只有第一隻 Bot 成功**
- 隊友走的是舊版的跟隨路線：先走 #198（WalkThrough），再走 #117（DropDown），兩段屬於同一串動作。
- 第一隻 Bot（Chris）兩段都完成了。它走完 #198、準備 #117 時，另外三隻 Bot 被排進 #117 的隊伍，但它們的路線**只有 #117**，少了前面的 #198。
- 它們其實還站在 #198 前面（離 #198 出口約 2.5 m）。中間是 WalkThrough 的缺口，沒有 NavMesh 路徑能走到 #117 的入口，所以每秒都被判定「路徑被拒絕」，一直站著不動，8 秒後被監視器傳送。
- 修正：加入隊伍時，如果這隻 Bot 還沒走過同一串動作中前一段的 link（還在那一段出口之前 5 m 內、同一層），它的路線會先放進那一段，再放進排隊的這一段。
- 記錄：`capabilityLocalMissionRegistered` 新增 `steps`、`prefixEdge`、`queuedEdge`，以及判斷時量到的數值（`chain`）。

**重測重點：**
1. **#153 反向崎嶇：** 從南邊（z 約 -48）下目標到北邊（z 約 -40）。應該不會再被傳送；`v2.agent.result` 的 `completion` 是 `line` 或 `exitSide`。如果還是失敗，`v2.agent.failure` 的 `walk` 欄位會告訴我撞到了什麼。
2. **斜坡合成 link：** 自由視角對著斜坡按 F12 的 link 按鍵，看 #220 是可用的 link，還是列在「Not usable」裡（附原因和數值）。可用的話，從上方下目標到斜坡下方試試看。
3. **帶隊友走斜坡：** 4 隻隊友應該都能依序走過；不應再出現 `capabilityPortalApproachPathRejected` 加上 8 秒傳送。
4. **分析：** `python QA/Analyze-RaidLog.py <log>`，看以「RC169e」開頭的幾行（合成 link、驗證數值、Walk 失敗紀錄、完成方式、隊伍加入）。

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

**原因：** 遊戲的 `BotSpawner.SpawnBotsInZoneOnPositions` 最後會呼叫 `IBotCreator.ActivateBot(BotCreationData, ...)`，它會**忽略**我放進 `BotCreationData` 的 profile：它從客戶端共用的 profile 池挑一個，池裡沒有就向 backend 另外要（可能被其他模組的生成過濾擋掉）。我的 profile 沒有被使用，也沒有載入它的外觀與裝備資源，Bot 就產生不完整。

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

### 安裝（兩個東西）

1. **客戶端：** 關閉遊戲，用 `BotTraversal-1.0.1-SOURCE/bin/Release/net472/BotTraversal.dll` 覆蓋 `BepInEx/plugins/BotTraversal/BotTraversal.dll`。
2. **BT server 元件（產生測試 Bot 需要）：** 把整個 `BotTraversalServer/dist/BotTraversalServer` 資料夾複製到 `SPT_Runtime/user/mods/`，重新啟動 SPT server。啟動時 server 視窗會出現 `[Bot Traversal] Test bot route ready: /bottraversal/testbot/generate`。沒有看到這一行，產生測試 Bot 會失敗並顯示原因。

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
| 10 對感染者友好 | 開 | 測試 Bot 和感染者（infected，季節活動角色）互不視為敵人；關閉後感染者會攻擊測試 Bot。 |

- 只在 Fika host（或沒有 Fika 的單機）啟用。Fika client 按快捷鍵只會看到一則提示。
- 每個失敗都會顯示畫面通知，並寫成事件，不會靜默失敗。

### 測試 Bot 怎麼產生（為什麼要 server 元件）

- 其他模組可能在 server 端攔截 `BotController.Generate`，濾掉部分產生請求。
- BT server 元件另外提供 `/bottraversal/testbot/generate`，直接呼叫 `BotController.GenerateBotWaves`（`Generate` 裡真正產生 Bot 的那個受保護方法），ABPS 的攔截碰不到它。回傳格式和 `/client/game/bot/generate` 相同。
- 客戶端先載入這個 profile 的外觀與裝備資源，再用 `IBotCreator.ActivateBot(profile, position, zone, ...)` 在你指定的點位產生（RC167 用的 `SpawnBotsInZoneOnPositions` 會忽略指定的 profile，RC167b 起不再使用）。所以不受那類過濾影響。
- 這個產生路徑直接指定點位，不經過 ABPS 的 `TryToSpawnInZone` 上限判斷；遊戲本身的 Bot 總數上限是否還會擋住，要實機確認。
- `test.spawn` 的失敗原因：`serverError`、`timeout`、`serverReturnedNoBot`、`bundleLoadTimeout`、`bundleLoadFailed`、`noBotSpawner`、`noBotZone`、`noBotCreator`、`activateException`、`spawnCallbackTimeout`。

### 友好中立

- 測試 Bot 的 profile id 在產生當下就登記（敵我判斷在建立 Bot 的過程中就會執行）。
- 對 `BotsGroup.IsPlayerEnemy`、`AddEnemy`、`CheckAndAddEnemy` 加上最高優先權的 prefix：只要任一方是測試 Bot，就回報「不是敵人」，也不加入敵人名單。雙向，對象包含你、PIT 隊友、其他測試 Bot 與一般 Bot。沒有測試 Bot 時，這些檢查完全不變。
- 測試 Bot 不加入 PIT 小隊。

### 防止被 ABPS 清掉

- ABPS 的「遠距離清除」（Enable Despawning）會清掉距離玩家太遠的 Scav／PMC。
- BT 自己在 ABPS 的 `AttemptToDespawnBot` 前加一個 prefix，不清掉測試 Bot。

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
2. 都能產生原生角色、BlackDiv、RUAF、UNTAR 各至少一種。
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
- **NavMeshAgent 共 7 個：** Bot1～4、其他 Bot 兩個、玩家模型上一個。全部已移除 BT area。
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
