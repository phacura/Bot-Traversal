# Bot Traversal 公開 API（給其他模組作者）

版本：`TraversalApi.ApiVersion = 3`（v1 從 RC173k 起；v2 從 RC173l 起，加入移動模組登記；v3 從 RC173u 起，加入 `IsPostureHeld`，並且擋下暫停中仍在寫移動的登記）。命名空間 `BotTraversal.Api`，在 `BotTraversal.dll` 裡。

Bot Traversal（BT）會讓 Bot 翻越、攀爬、跳躍、跳下、穿過窄道。BT 接手時會暫時控制 Bot 的身體。
這份 API 讓其他模組：

- 知道 BT 什麼時候在控制某隻 Bot；
- 在 BT 開始或結束一次通過時收到通知；
- 要求 BT 暫時不要對某隻 Bot 開始新的通過；
- （v2）把自己登記成移動模組：BT 在 link 附近接手、過完交回（`RegisterSimpleMover`、`RegisterMover`）。

## 相容性承諾

- 只會新增，不會改名或刪除。每次新增，`ApiVersion` 加 1。
- 只在 Unity 主執行緒呼叫。
- 用軟相依：BT 沒裝時，你的模組要照常運作。

## 軟相依的寫法

BepInEx 的 plugin GUID 是 `bottraversal.standalone`（也在 `TraversalApi.PluginGuid`）。

建議用 `[BepInDependency("bottraversal.standalone", BepInDependency.DependencyFlags.SoftDependency)]`，再在執行時確認：

```csharp
using BepInEx.Bootstrap;

static bool BtLoaded => Chainloader.PluginInfos.ContainsKey("bottraversal.standalone");
```

只有 `BtLoaded` 為 true 時，才去碰 `BotTraversal.Api` 的型別。建議把這些呼叫放在獨立的類別裡，BT 沒裝時就不會載入那個類別。不想編譯期參考 `BotTraversal.dll` 的話，也可以用反射呼叫。

## 查詢

```csharp
bool on       = TraversalApi.IsActive;            // Core v2 開著，而且這局有發佈 link
bool body     = TraversalApi.IsTraversing(bot);   // BT 正在移動這隻 Bot 的身體：不要寫它的移動或視線
bool handled  = TraversalApi.IsHandled(bot);      // BT 正在處理這隻 Bot（排隊、走向 link、通過中）
bool held     = TraversalApi.IsSuppressed(bot);   // 有人用 Suppress 暫停了這隻 Bot
bool pose     = TraversalApi.IsPostureHeld(bot);  // v3：BT 正在固定這隻 Bot 的姿勢（蹲著通過），不要改它的姿勢
```

`IsTraversing` 為 true 的期間，BT 會把其他寫入者對這隻 Bot 的移動擋掉（SAIN、ORBIT、EFT 的 BotMover）。你的模組也應該在這段時間停止寫入。

`IsPostureHeld` 為 true 的期間，經過 `BotOwner.SetPose`、`BotMover.SetPose`、`BotMover.TargetPose`、`BotLay.TryLay` 的姿勢寫入會被擋掉；請不要讓 Bot 站起來、趴下或改變蹲的高度。

## 事件

```csharp
TraversalApi.TraversalStarted += (bot, info) => { /* 身體歸 BT，直到 TraversalEnded */ };
TraversalApi.TraversalEnded   += (bot, info, success) => { /* success：身體過去了 */ };
```

`TraversalInfo` 的欄位：

| 欄位 | 說明 |
|---|---|
| `Kind` | `"WalkThrough"`、`"PhysicalCorridor"`、`"DropDown"`、`"Vault"`、`"Climb"`、`"Jump"` |
| `Entry`、`Exit` | 起點（staging）和終點（settle） |
| `ExpectedSeconds` | 粗估秒數（走路約 3 m/s，再加上動作時間），給你自己設逾時用 |
| `LinkId` | BT 的 link 編號（大於 1000000 的是這局才有的臨時 link） |

規則：

- 每次通過只會有一次 `TraversalStarted` 和一次 `TraversalEnded`。同一次通過重試，不會再發一次 `Started`。
- 連續通過的一串 link（例如爬上箱子接著跳下），每一段各有一對事件。
- 你的處理函式丟出例外時，BT 會把它移除並記一次錯誤，不會影響 Bot。
- 每局結束時，記錄裡的 `v2.agent.summary` 的 `api` 欄會列出訂閱數、事件數和錯誤。

## 暫停（Suppress）

```csharp
IDisposable hold = TraversalApi.Suppress(bot, "myCutscene");
// ... 劇情演出、你自己的攀爬 ...
hold.Dispose();   // 解除
```

- 暫停期間，BT 不會對這隻 Bot 開始新的通過。PIT 隊友這時會交回給 PIT，一般 Bot 這時看不到 link。
- 已經在進行的通過，會先完成。所以如果你需要馬上接手，先檢查 `IsTraversing(bot)`，或等 `TraversalEnded`。
- 多個模組可以同時暫停同一隻 Bot，最後一個 `Dispose` 之後才解除。
- 每局開始時，所有暫停都會清除。

## 範例：自己的移動模組在 BT 接手時讓開

```csharp
[BepInPlugin("example.mymover", "My Mover", "1.0.0")]
[BepInDependency("bottraversal.standalone", BepInDependency.DependencyFlags.SoftDependency)]
public class MyMover : BaseUnityPlugin
{
    void Awake()
    {
        if (Chainloader.PluginInfos.ContainsKey("bottraversal.standalone")) BtBridge.Hook();
    }

    // 寫入移動前先問一次
    internal static bool MayDrive(BotOwner bot)
        => !Chainloader.PluginInfos.ContainsKey("bottraversal.standalone") || BtBridge.MayDrive(bot);
}

// 只有 BT 裝了才會載入這個類別
static class BtBridge
{
    internal static void Hook()
    {
        BotTraversal.Api.TraversalApi.TraversalEnded += (bot, info, ok) =>
        {
            // 從 bot.Position 重新走向你自己的目的地
        };
    }

    internal static bool MayDrive(BotOwner bot) => !BotTraversal.Api.TraversalApi.IsTraversing(bot);
}
```

上面的範例只是「讓開」：BT 只會在 Bot 自己的路線（EFT BotMover、ORBIT）經過 link 時接手。你的模組自己移動 Bot 時，要讓 BT 也能帶它過 link，請用下面的登記（v2）。

## 登記移動模組（v2，RC173l）

只對一般 Bot 有效：F12「07 Core v2 Scope」要設成 `AllNonPit`，Bot 要在 07c 範圍、07d 數量內（和其他大腦一樣由 BT 挑選）。PIT 隊友和 F12 測試 Bot 不受影響。

同一隻 Bot 的路線讀取順序：登記的移動模組 → ORBIT → EFT BotMover。多個登記都說要驅動同一隻 Bot 時，先登記的優先。

### 簡易登記：只告訴 BT 目的地

```csharp
IDisposable reg = TraversalApi.RegisterSimpleMover(
    "example.mymover",                                  // 1～64 字，不能有控制字元；同一個 id 不能重複登記
    bot => MyMover.Drives(bot),                         // 這隻 Bot 現在是不是你在移動
    (BotOwner bot, out Vector3 dest) => MyMover.TryGetGoal(bot, out dest),   // 它要去哪裡（沒有就回 false）
    bot => MyMover.Pause(bot),                          // BT 接手：停止寫入移動與視線，但不要清掉目標
    (bot, pos) => MyMover.ContinueFrom(bot, pos));      // BT 交回：從 pos（Bot 現在的位置）重新走向原目標
// 不用了：reg.Dispose();
```

- BT 用你回報的目的地，以這隻 Bot 能用的 link 自己算一條路線，找出路上的 link。目的地移動超過 1.5 m、Bot 離開路線超過 4 m、或路線超過 5 秒，BT 會重算（BT 正在處理時不重算，最快每 0.5 秒一次）。
- 你自己的尋路查詢永遠看不到 BT 的 link，所以你的路線不會帶 Bot 走進它不會過的 link。
- Bot 走到 link 附近、BT 接手身體時，呼叫一次 `suspend`；BT 放手時（通過完成、失敗繞路、或 Bot 離開 BT 的範圍）呼叫一次 `resume`。
- 注意：你的 Bot 要自己走到 link 附近 BT 才會接手。如果你的路線繞別的路，BT 不會強迫它改道。

### 完整登記：你有自己的路徑

```csharp
class MyMoverAdapter : ITraversalMover
{
    public string Id => "example.mymover";
    public bool Drives(BotOwner bot) => ...;
    // corners：目前路徑；currentIndex：正走向的轉角；revision：路徑換掉時要變（同一個 revision 視為同一條路）
    public bool TryGetActivePath(BotOwner bot, out Vector3[] corners, out int currentIndex, out Vector3 destination, out int revision) => ...;
    public event Action<BotOwner> PathChanged;          // 選用：revision 才是判斷依據
    public void Suspend(BotOwner bot) => ...;           // 停止寫入移動與視線，保留路徑與目標
    public bool ResumeAt(BotOwner bot, int revision, int cornerIndexAfter) => ...;   // 從 link 對面的下一個轉角繼續；不行就回 false
    public void ResumeToDestination(BotOwner bot, Vector3 destination) => ...;      // 從現在位置重新尋路
    public bool Repath(BotOwner bot, int areaMask) => ...;                          // 失敗後用這個 areaMask 重算（失敗的 link 類別已拿掉）
}

IDisposable reg = TraversalApi.RegisterMover(new MyMoverAdapter());
```

- 你的路徑要經過 link，BT 才會接手。你的尋路查詢只有在下面兩種情況看得到 link：
  1. 包在 `TraversalApi.OpenPathScope(bot)` 裡：
     ```csharp
     using (TraversalApi.OpenPathScope(bot))
         NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
     ```
     同一幀內 `Dispose`（用 `using`）。BT 正在控制身體、或這隻 Bot 現在不能用 link 時，拿到的是什麼都不做的 handle，查詢就是一般 NavMesh。
  2. BT 呼叫你的 `ResumeAt`、`ResumeToDestination`、`Repath` 時（在這些呼叫裡同步算路就看得到）。
- 交回順序：通過完成先試 `ResumeAt(revision, link 終點後一個轉角)`；回 false 就呼叫 `ResumeToDestination`。通過失敗、BT 要繞路時先呼叫 `Repath`；回 false 也改用 `ResumeToDestination`。

### 保護

- 每個回呼都包在 try/catch 裡。任何回呼丟出例外，這個登記在這次遊戲期間停用，它的 Bot 回到「沒有登記的移動模組」；`LogOutput.log` 會有 `[BT][API] mover ... disabled`。
- 無效或重複的 id 會被拒絕，回傳一個什麼都不做的 handle。被停用或已 `Dispose` 的 id 可以重新登記。
- 每局開始時，各登記的計數歸零，登記本身保留。
- v3（RC173u）：從 `Suspend` 到 `Resume` 之間，BT 會擋掉來自你模組組件（assembly）的 `Player.Move` 寫入。`Suspend` 之後 0.25 秒內還在途中的寫入只擋不算；之後再寫第 10 次，這個登記就停用（`v2.api.moverWrites`，原因 `movedWhileSuspended`）。被停用的登記，它的 Bot 會一直被擋到 BT 放手為止。判斷只看組件名稱，不寫死任何模組或版本。
- 記錄：`v2.api.moverSuspend`、`v2.api.moverResume`（`how`：`resume`／`resumeAt`／`toDestination`／`repath`）、`v2.api.moverDisabled`；`v2.agent.summary` 的 `rc173l.movers` 列出每個登記的狀態與次數。

## 多人學習的傳輸（RC215）

`BotTraversal.Api.LearningNetworkBridge`（自己的 `Version = 1`；`TraversalApi.ApiVersion` 不變）讓網路模組把玩家的示範送到 host。所有 Bot 都在 host 上跑，所以只有 host 發佈 link；每位玩家在自己的遊戲錄製。

- 傳輸模組在這局網路建立時呼叫 `AttachTransport(name)`，網路結束時呼叫 `DetachTransport(name)`。Fika client 只在有傳輸模組時才錄製自己的玩家。
- client：每完成一個示範就觸發 `DemonstrationReady`（`Action<string>`），內容是最多 `MaxPayloadBytes`（60000）UTF-8 bytes 的 JSON 文字。原封不動、可靠且依序送到 host。
- host：把每一筆交給 `Submit(sender, payload)`。`sender` 是 client 玩家的 profile id；log 只顯示 `p1`、`p2`……（依 host 第一次收到的順序）。這台不是 host、內容是空的或太大、等待的太多時回傳 false。
- host 會先用自己的學習稽核與 Bot 身體測試檢查每一筆，才發佈，跟自己玩家的示範一樣。
- 隨時可以讀 `Transport`、`HasTransport` 與 `Role`（`"Single"`、`"Host"`、`"Headless"`、`"Client"`）。
- 訂閱者丟出例外只會記在 log，其他訂閱者照樣收到。

BT 附帶自己的 Fika 傳輸模組 `BotTraversal.FikaSync.dll`（GUID `bottraversal.fikasync`），只用 Fika 公開的 modding API（`FikaNetworkManagerCreatedEvent`、`RegisterPacket`、`SendData`）。
