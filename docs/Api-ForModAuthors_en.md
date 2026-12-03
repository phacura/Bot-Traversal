# Bot Traversal Public API (for mod authors)

Version: `TraversalApi.ApiVersion = 3`.

- v1 came with RC173k.
- v2 came with RC173l and added mover registration.
- v3 came with RC173u. It added `IsPostureHeld` and blocks registrations that keep moving a bot while suspended.

Namespace: `BotTraversal.Api`, in `BotTraversal.dll`.
Chinese version: [Api-ForModAuthors.md](Api-ForModAuthors.md).

Bot Traversal (BT) makes bots vault, climb, jump, drop down and squeeze through narrow passages. While BT handles a crossing, it takes control of the bot's body.

With this API, other mods can:

- tell when BT is controlling a bot;
- get notified when BT starts or finishes a crossing;
- ask BT not to start new crossings for a bot for a while;
- (v2) register as a mover, so BT takes over near a link and hands the bot back after the crossing (`RegisterSimpleMover`, `RegisterMover`).

## Compatibility promise

- Members are only ever added, never renamed or removed. Each addition raises `ApiVersion` by 1.
- Call the API from the Unity main thread only.
- Use a soft dependency: your mod must keep working when BT is not installed.

## Soft dependency

The BepInEx plugin GUID is `bottraversal.standalone`. It is also available as `TraversalApi.PluginGuid`.

Declare the dependency with `[BepInDependency("bottraversal.standalone", BepInDependency.DependencyFlags.SoftDependency)]` and check at runtime:

```csharp
using BepInEx.Bootstrap;

static bool BtLoaded => Chainloader.PluginInfos.ContainsKey("bottraversal.standalone");
```

Only touch `BotTraversal.Api` types when `BtLoaded` is true. Put those calls in a separate class: when BT is not installed, that class is never loaded. If you prefer not to reference `BotTraversal.dll` at compile time, you can call the API through reflection.

## Queries

```csharp
bool on      = TraversalApi.IsActive;            // Core v2 is on and links are published this raid
bool body    = TraversalApi.IsTraversing(bot);   // BT is moving this bot's body: do not write its movement or look direction
bool handled = TraversalApi.IsHandled(bot);      // BT is working on this bot (queued, walking to a link, or crossing)
bool held    = TraversalApi.IsSuppressed(bot);   // someone suppressed this bot with Suppress
bool pose    = TraversalApi.IsPostureHeld(bot);  // v3: BT is holding this bot's posture (a crouched crossing): do not change it
```

While `IsTraversing` is true, BT blocks movement writes to the bot from other writers (SAIN, ORBIT, EFT's BotMover). Your mod should stop writing during that time too.

While `IsPostureHeld` is true, BT blocks posture writes made through `BotOwner.SetPose`, `BotMover.SetPose`, `BotMover.TargetPose` and `BotLay.TryLay`. Do not make the bot stand up, go prone, or change its crouch height.

## Events

```csharp
TraversalApi.TraversalStarted += (bot, info) => { /* the body belongs to BT until TraversalEnded */ };
TraversalApi.TraversalEnded   += (bot, info, success) => { /* success: the body made it across */ };
```

`TraversalInfo` fields:

| Field | Meaning |
|---|---|
| `Kind` | `"WalkThrough"`, `"PhysicalCorridor"`, `"DropDown"`, `"Vault"`, `"Climb"` or `"Jump"` |
| `Entry`, `Exit` | Where the crossing starts (the staging point) and ends (the settle point) |
| `ExpectedSeconds` | A rough estimate, for your own timeouts. It is the walk at about 3 m/s plus the action time: Vault/Climb 1.5 s, Jump 1.0 s, Drop 0.8 s. The minimum is 0.5 s. |
| `LinkId` | BT's link number, kept from raid to raid. Negative or above 1000000 means a link that exists for this raid only. |

Rules:

- Each crossing raises exactly one `TraversalStarted` and one `TraversalEnded`. A retry of the same crossing does not raise `Started` again.
- A chain of links, such as climbing onto a crate and then jumping down, raises one pair of events per link.
- If your handler throws, BT removes it and counts one error. The bot is not affected.
- At the end of each raid, the `api` field of `v2.agent.summary` in the log lists the subscriber count, the event count and the errors.

## Suppress

```csharp
IDisposable hold = TraversalApi.Suppress(bot, "myCutscene");
// ... a scripted scene, your own climbing ...
hold.Dispose();   // release
```

- While suppressed, BT starts no new crossing for the bot. PIT followers are handed back to PIT; other bots see no links.
- A crossing already in progress finishes first. If you need control right away, check `IsTraversing(bot)` first or wait for `TraversalEnded`.
- Several mods can suppress the same bot at once. The bot is released only after the last `Dispose`.
- All suppressions are cleared when a raid starts.

## Example: your mover steps aside while BT has the bot

```csharp
[BepInPlugin("example.mymover", "My Mover", "1.0.0")]
[BepInDependency("bottraversal.standalone", BepInDependency.DependencyFlags.SoftDependency)]
public class MyMover : BaseUnityPlugin
{
    void Awake()
    {
        if (Chainloader.PluginInfos.ContainsKey("bottraversal.standalone")) BtBridge.Hook();
    }

    // Ask before writing movement
    internal static bool MayDrive(BotOwner bot)
        => !Chainloader.PluginInfos.ContainsKey("bottraversal.standalone") || BtBridge.MayDrive(bot);
}

// Loaded only when BT is installed
static class BtBridge
{
    internal static void Hook()
    {
        BotTraversal.Api.TraversalApi.TraversalEnded += (bot, info, ok) =>
        {
            // Walk on from bot.Position to your own destination
        };
    }

    internal static bool MayDrive(BotOwner bot) => !BotTraversal.Api.TraversalApi.IsTraversing(bot);
}
```

This example only steps aside. On its own, BT takes over only when the bot's own route (EFT BotMover, ORBIT) passes a link. If your mod moves bots itself and you want BT to take them across links too, register as a mover (v2, below).

## Registering a mover (v2, RC173l)

Registrations apply to general bots only:

- F12 "07 Core v2 Scope" must be `AllNonPit`.
- The bot must be within the 07c range and the 07d count. BT picks bots the same way it does for any other brain.
- PIT followers and F12 test bots are not affected.

Route read order for a bot: registered mover → ORBIT → EFT BotMover. When several registrations claim the same bot, the first one registered wins.

### Simple registration: give BT only the destination

```csharp
IDisposable reg = TraversalApi.RegisterSimpleMover(
    "example.mymover",                                  // 1-64 characters, no control characters; an id cannot be registered twice
    bot => MyMover.Drives(bot),                         // are you moving this bot right now?
    (BotOwner bot, out Vector3 dest) => MyMover.TryGetGoal(bot, out dest),   // where it is going (false: nowhere)
    bot => MyMover.Pause(bot),                          // BT takes over: stop writing movement and look, but keep your goal
    (bot, pos) => MyMover.ContinueFrom(bot, pos));      // BT hands back: walk on from pos (where the bot stands now) to the same goal
// When you no longer need it: reg.Dispose();
```

- BT plans its own route to the destination you report, over the links this bot can use, and finds the links on the way.
- BT plans again when:
  - the destination moves more than 1.5 m;
  - the bot strays more than 4 m from the route;
  - the route is older than 5 s.
- BT does not re-plan while it is handling the bot, and re-plans at most every 0.5 s.
- Your own pathfinding queries never see BT's links, so your route never leads the bot into a link it will not cross.
- When the bot reaches a link and BT takes the body, BT calls `suspend` once. When BT lets go, it calls `resume` once. BT lets go when:
  - the crossing completes;
  - it fails and the bot detours;
  - the bot leaves BT's range.
- Your bot has to walk near the link on its own before BT takes over. If your route goes another way, BT does not force a detour.

### Full registration: you have your own path

```csharp
class MyMoverAdapter : ITraversalMover
{
    public string Id => "example.mymover";
    public bool Drives(BotOwner bot) => ...;
    // corners: the current path; currentIndex: the corner the bot walks toward;
    // revision: changes when the path is replaced (same revision = same path)
    public bool TryGetActivePath(BotOwner bot, out Vector3[] corners, out int currentIndex, out Vector3 destination, out int revision) => ...;
    public event Action<BotOwner> PathChanged;          // optional: the revision is what counts
    public void Suspend(BotOwner bot) => ...;           // stop writing movement and look; keep the path and goal
    public bool ResumeAt(BotOwner bot, int revision, int cornerIndexAfter) => ...;   // walk on from the corner after the link's far end; return false if you cannot
    public void ResumeToDestination(BotOwner bot, Vector3 destination) => ...;      // plan again from where the bot stands
    public bool Repath(BotOwner bot, int areaMask) => ...;                          // after a failure: plan again with this area mask (the failed link's class is removed)
}

IDisposable reg = TraversalApi.RegisterMover(new MyMoverAdapter());
```

BT takes over only when your path goes through a link. Your pathfinding queries see links only in two cases:

1. Inside `TraversalApi.OpenPathScope(bot)`:
   ```csharp
   using (TraversalApi.OpenPathScope(bot))
       NavMesh.CalculatePath(from, to, NavMesh.AllAreas, path);
   ```
   Dispose it in the same frame, for example with `using`. While BT is controlling the body, or when this bot cannot use links right now, you get a handle that does nothing, and the query runs against the plain NavMesh.
2. Inside BT's calls to your `ResumeAt`, `ResumeToDestination` and `Repath`. A path you compute synchronously inside those calls sees the links.

Hand-back order:

- After a completed crossing, BT first tries `ResumeAt(revision, the corner after the link's far end)`. If that returns false, it calls `ResumeToDestination`.
- After a failed crossing, when BT detours, it first calls `Repath`. If that returns false, it also falls back to `ResumeToDestination`.

### Protection

- Every callback is wrapped in try/catch. If any callback throws, the registration is disabled for the rest of the game session, and its bots go back to having no registered mover. `LogOutput.log` shows `[BT][API] mover ... disabled`.
- Invalid or duplicate ids are refused, and you get a handle that does nothing. An id that was disabled or disposed can be registered again.
- At the start of each raid, every registration's counters are reset. The registrations themselves are kept.
- v3 (RC173u): write guard.
  - Between `Suspend` and `Resume`, BT blocks `Player.Move` writes that come from your mod's assembly.
  - For 0.25 s after `Suspend`, writes still in flight are blocked but not counted. After that, the 10th write disables the registration (`v2.api.moverWrites`, reason `movedWhileSuspended`).
  - The bots of a disabled registration stay blocked until BT lets go.
  - Detection uses only the assembly name. No mod or version is hard-coded.
- Log events:
  - `v2.api.moverSuspend`;
  - `v2.api.moverResume`, whose `how` is `resume`, `resumeAt`, `toDestination` or `repath`;
  - `v2.api.moverDisabled`.
- The `rc173l.movers` field of `v2.agent.summary` lists each registration's state and counts.

## Multiplayer transports: native vault event

`BotTraversal.Core.FollowerNativeVaultNetworkBridge` (namespace `BotTraversal.Core`, kept for existing addons) raises `VaultInjected` whenever BT starts a native EFT vault or climb for a bot (`Strategy` says which).

The `VaultEvent` argument carries what a transport (for example a Fika addon) needs to replay the same vault on remote clients:

- `Player`, `ProfileId`;
- `Strategy`, `VaultingPoint`, `VaultingHeight`, `VaultingLength`;
- `DemonstratedVaultingSpeed`, `BehindObstacleRatio`, `AbsoluteForwardVelocity`;
- `EdgeId`, `TriggeredAt`.

BT itself does not reference Fika. A subscriber that throws is logged and does not affect the bot.

```csharp
BotTraversal.Core.FollowerNativeVaultNetworkBridge.VaultInjected += e =>
{
    // send e.ProfileId, e.Strategy, e.VaultingPoint, ... to the observers
};
```

## Multiplayer transports: learning bridge (RC215)

`BotTraversal.Api.LearningNetworkBridge` (its own `Version = 1`; `TraversalApi.ApiVersion` is unchanged) lets a network mod carry the players' demonstrations to the host. Every bot runs on the host, so only the host publishes links; every player records on their own game.

- A transport calls `AttachTransport(name)` when its network is up for the raid and `DetachTransport(name)` when it goes down. A Fika client records its player only while a transport is attached.
- Client: `DemonstrationReady` (an `Action<string>`) is raised with each finished demonstration, a JSON text of at most `MaxPayloadBytes` (60000) UTF-8 bytes. Send it to the host unchanged, reliably and in order.
- Host: hand each one to `Submit(sender, payload)`; `sender` names the client (its player's profile id; the logs show only `p1`, `p2`, ... by the order the host first heard from it). It returns false when this game is not the host, the text is empty or too large, or too many wait.
- The host checks every demonstration with its own learning audit and bot-body tests before publishing it, as for its own player's.
- `Transport`, `HasTransport` and `Role` (`"Single"`, `"Host"`, `"Headless"` or `"Client"`) can be read at any time.
- A subscriber that throws is logged; the others still get the demonstration.

Bot Traversal ships its own Fika transport, `BotTraversal.FikaSync.dll` (GUID `bottraversal.fikasync`). It uses Fika's public modding API only (`FikaNetworkManagerCreatedEvent`, `RegisterPacket`, `SendData`).

```csharp
LearningNetworkBridge.AttachTransport("MyNet");
LearningNetworkBridge.DemonstrationReady += payload => myNet.SendToHost(payload);        // client
myNet.OnFromClient += (sender, payload) => LearningNetworkBridge.Submit(sender, payload);  // host
```

## Version history

| ApiVersion | Release | Added |
|---|---|---|
| 1 | RC173k | `IsActive`, `IsTraversing`, `IsHandled`, `IsSuppressed`, `Suppress`, `TraversalStarted`, `TraversalEnded`, `TraversalInfo` |
| 2 | RC173l | `RegisterSimpleMover`, `RegisterMover`, `ITraversalMover`, `OpenPathScope` |
| 3 | RC173u | `IsPostureHeld`; suspended movers' `Player.Move` writes are blocked |
