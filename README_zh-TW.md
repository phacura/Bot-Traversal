# Bot Traversal 2.0.0

讓 Bot 會翻越、攀爬、跳躍、跳下、鑽過窄處，跟你走同一條路。Bot Traversal 從你自己的移動學會地圖上的這些地方，把它們變成只有 Bot Traversal 看得到的導航連結（link），讓你的 PIT 隊友和其他 Bot 使用。

適用 SPT 4.1.6。版本標記 `2.0.0+RC209.SPT416`（`V2-RC209-SPT416`）。

## 它會做什麼

- **跟著你學：** 你翻過圍欄、爬上箱子、跳下平台、從窄縫走過去，Bot Traversal 會記下來。通過檢查的動作在同一場 raid 就能用，不用等到下一場。
- **隊友跟上你：** PIT Fireteam 的隊友會在你走過的地方照著做，依序排隊，一個過了下一個再過，不會擠在同一處。走不過去時會換方法、繞近路，最後才傳送。
- **其他 Bot 也會用（預設開啟）：** 你附近的一般 Bot 會在自己的移動中使用學到的地方，但不會被傳送。
- **越用越準：** 每次跨越的成功與失敗都會記錄。試用中的 link 失敗一次，這場 raid 就不再用；累積失敗的會被隔離。
- **不需要 PIT：** 沒裝 PIT Fireteam 時，其他 Bot 仍然會學習、發佈並使用這些地方。

## 需求與相容性

| 項目 | 說明 |
|---|---|
| SPT | 4.1.6（必要） |
| PIT Fireteam | 選用。用 1.1.2 與 1.1.3 測試過。Bot Traversal 用 plugin id 與成員名稱找 PIT，不看版本號 |
| SAIN、ORBIT | 選用。偵測到時，一般 Bot 的移動會透過它們自己的路線使用學到的地方 |
| Fika | 支援。只有 host（或單機）會學習、發佈 link、驅動 Bot；client 交給 host |
| Adaptive Bot Culling | 相容。你的隊友、測試 Bot、正在跨越的 Bot 不會被它停掉 AI 或動畫 |
| Smoothie | **已知問題**，見下方 |

## 安裝

1. **客戶端（必要）：** 把 `BotTraversal.dll` 放到 `BepInEx/plugins/BotTraversal/`。第一次啟動時會在同一個資料夾建立 `Data/`。
2. **server 元件（選用）：** 只有要用 F12「Bot Traversal Test Tools」的「01b Suppress All Bot Spawns」或測試 Bot 時才需要。把 `BotTraversalServer` 整個資料夾複製到 SPT 的 `user/mods/`，然後重新啟動 SPT server。server 元件目前是 1.0.1，可以和客戶端 2.0.0 一起用。
3. 確認安裝：BepInEx 的 `LogOutput.log` 裡有 `Bot Traversal 2.0.0 loaded: V2-RC209-SPT416`。

從舊版升級：直接覆蓋 DLL。學到的資料會保留並沿用。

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
| 07c Other Bots Range | 0（整張地圖） | 只讓你這個距離內的 Bot 使用 |
| 07d Other Bots Limit | 40 | 同時使用的 Bot 上限，近的優先。遊戲變慢時調低 |
| 09 Collision Yield／10 Distance | 你和隊友／1.0 m | 02 關閉時，閒著的隊友被碰到或快被撞到時讓開多遠 |

「Bot Traversal Test Tools」一節是給測試用的，預設全部關閉。

## 資料與記錄

- `Data/CoreV2/`：每張地圖學到的地方與成功、失敗紀錄。請不要手動修改。
- `Data/Learning/`：舊版的資料，只會讀取，不再寫入。
- `Data/Logs/`：只有開啟「03 Debug Logging」才會寫入，每場 raid 一個 `.jsonl` 檔。一場 30 分鐘的 raid 可能有 20 MB 以上，記得定期清理。

**回報問題時**，請開啟 03、重現問題後附上：
- 那一場的 `Data/Logs/*.jsonl`
- `BepInEx/LogOutput.log`
- 發生的大約時間與地點，以及你裝了哪些 mod

## 已知問題與限制

- **Smoothie（1.1.0）會讓隊友變慢、卡住：** Smoothie 會暫停它判斷為看不到的動畫器，並改動障礙物與人群（crowd）的更新。實測裝著它時，隊友動畫凍結和看門狗介入明顯變多，工廠出現傳送；拿掉後恢復正常。建議關掉 Smoothie 裡和動畫暫停、障礙物和人群更新有關的選項，或不要一起使用。
- **隊友會跟你跳一樣高：** 你跳下很高的地方時，隊友也會跟著跳，可能和你一樣受摔傷。
- **還沒完整測過的情境：** 戰鬥中的跨越、Sandbox（Ground Zero）、只帶一個隊友、沒裝 PIT 時一般 Bot 實際跨越。如果遇到問題，請照上面的方式回報。
- **學習需要示範：** 地圖上沒人示範過的地方，Bot 不會自己發明走法。新地圖剛開始時，隊友可能要靠繞路或傳送跟上，你多走幾次就會改善。
- 少數使用者回報進 raid 的讀取時間變長，以及 PIT 在主選單的選項消失。開發端沒有重現；Bot Traversal 在你出生之後才做 raid 初始化（約 0.05 - 0.3 秒，只做一次），也沒有修改任何選單或設定介面。若你遇到，請附上 `LogOutput.log` 回報。

## 給其他 mod 作者

公開 API（`TraversalApi`，ApiVersion 3）：查詢 Bot 是否正在跨越、事件、暫停 Bot Traversal 對某隻 Bot 的控制、登記你自己的移動模組。說明見 `docs/Api-ForModAuthors_en.md`（英文）。

## 2.0.0 的主要改變

- 已經走得通的「跳下再爬上」組合不再另外發佈，隊友不再跳到 NavMesh 外的平台上、不再繞遠路。
- 隊友跳到 NavMesh 外的中途點時，下一個隊友先在入口等。
- 身體不在 NavMesh 上時不會退到凹處；站在走不上去的起點下方時，改走附近的短路線。
- 追趕你的隊友不再互相讓路；跳躍時追趕不會中斷。
- 隊友身邊開著的門保持開著，不會被關上、不會在門前慢走；卡在關著的門前時會先開門再考慮傳送。

每一版的詳細修正與測試方式見 `START_HERE_RC169_1.0.1_zh-TW.md`，開發路線圖見 `docs/CoreV2-Roadmap_zh-TW.md`。
