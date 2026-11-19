# Bot Traversal 公開 API（給其他模組作者）

版本：`TraversalApi.ApiVersion = 1`（RC173k 起）。命名空間 `BotTraversal.Api`，在 `BotTraversal.dll` 裡。

Bot Traversal（BT）會讓 Bot 翻越、攀爬、跳躍、跳下、穿過窄道。BT 接手時會暫時控制 Bot 的身體。
這份 API 讓其他模組：

- 知道 BT 什麼時候在控制某隻 Bot；
- 在 BT 開始或結束一次通過時收到通知；
- 要求 BT 暫時不要對某隻 Bot 開始新的通過。

這一版只有查詢、事件和暫停。讓其他移動模組登記成轉接器（`RegisterSimpleMover`、`RegisterMover`，見 `docs/CoreV2-Interfaces.md` 第 10 節）會在之後的版本加入。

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
```

`IsTraversing` 為 true 的期間，BT 會把其他寫入者對這隻 Bot 的移動擋掉（SAIN、ORBIT、EFT 的 BotMover）。你的模組也應該在這段時間停止寫入。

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
