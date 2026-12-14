# BotTraversal

**Bots that can vault, climb, jump, drop down and crouch through tight spots in SPT**

https://youtu.be/GtWoYFwGgj0

**If you like this mod, please consider supporting me on Ko-fi: https://ko-fi.com/phacura**

## BotTraversal {.tabset}

### Description

The NavMesh doesn't cover everything. Pipes, window sills, crates, low gaps, broken stairs: you can get across them, the bots can't. BotTraversal fixes that.

You show the way and the bots follow. Every time you vault, climb, jump, drop down or crouch through somewhere, BotTraversal checks that a bot body can really do the same move. If it can, it becomes a link that bots will use, in this raid and in later raids.

- **Every bot can use them.** Your teammates, PMCs, Scavs, Raiders, Rogues, Bosses and modded bots.
- **In a fight too.** SAIN's own routes (chasing you, finding cover, flanking) can go through the links. Your teammates keep crossing during a fight.
- **Teammates follow your trail.** They retrace your exact path and also take proven shortcuts when they fall behind.
- **Multiplayer.** With Fika, every player teaches routes; the host checks them and shares them with all bots.
- **PIT Fireteam is optional.** BotTraversal works on its own.

The full list of changes is in the changelog.

**Status:** 2.1.0. Usable, still being improved.

### Installation

**Requirements**

- SPT 4.1.6
- Optional: PIT Fireteam, SAIN, ORBIT, Fika (see Compatibility & API)

**Install**

1. Download the release and extract it.
2. Copy the folders into your SPT folder, keeping the folder structure:
   - `BepInEx/plugins/BotTraversal`: the mod itself (required).
   - `BepInEx/plugins/BotTraversal/BotTraversal.FikaSync.dll`: **only if you play with Fika.** Put it on the host, on every client and on Headless. Single-player users don't need it. Without Fika it simply doesn't load.
   - `user/mods/BotTraversalServer`: the server part. Only needed for the "Suppress All Bot Spawns" test option.
3. Start the game. `BepInEx/LogOutput.log` should show `Bot Traversal 2.1.0 loaded`. With the Fika addon you should also see `Bot Traversal Fika Sync 2.1.0 loaded`.

**Updating from 2.0.x**

- **Just replace the DLLs.** Overwrite `BotTraversal.dll` in `BepInEx/plugins/BotTraversal/`.
- **Fika users:** overwrite `BotTraversal.FikaSync.dll` too, on the host, every client and Headless. It must be the same version as BotTraversal.
- Learned data and F12 settings are kept. There is one new F12 option, **06b Follower Link Shortcuts** (on by default).
- The server part hasn't changed (still 1.0.1), so you don't need to reinstall it.
- New files appear in `Data/CoreV2/` by themselves (`<map>.fallspots.json`, `<map>.landings.json`). Don't delete the `Data` folder.

**Updating from 1.x**

- Delete the old BotTraversal files first, then install 2.1.0.
- Your old F12 config file keeps its old values. Delete it if you want the new defaults.
- What's been learned is stored in `BepInEx/plugins/BotTraversal/Data`. Keep that folder if you don't want to lose it.

**Settings (F12)**

| Setting | What it does |
|---|---|
| **01 Enable** | The main switch. Off = bots move like in the unmodded game. |
| **02 Friendly Pass-Through** | On: teammates walk through you and each other. Off (default): real collision, with taking turns and collision yield. |
| **06 Moving Follow Distance** | With PIT: while you keep moving, teammates close in to this distance (default 5 m) and don't pause after a move. 0 = PIT's own behavior. |
| **06b Follower Link Shortcuts** | With PIT: a teammate that fell behind takes a learned spot (vault, climb, jump, drop, crouch passage) when it's clearly shorter than walking round to you. Only proven spots, never in a fight. Spots you just crossed are always followed on your trail. Default on. |
| **07 Bots Using Learned Routes** | Which other bots use the links: Off, test bots only, or every bot (default). Your PIT teammates always do. |
| **07b Other Bots In Combat** | Whether bots in a fight use the links too (default on). |
| **07c Other Bots Range** | Only bots within this distance of you use the links (in multiplayer: of the nearest player). 0 (default) = the whole map. |
| **07d Other Bots Limit** | At most this many bots use the links at once, nearest first (default 40). Lower it if the game slows down. |
| **09 Collision Yield** | When pass-through is off: an idle teammate steps aside when you (PlayerOnly) or you and other teammates (PlayerAndFollowers, default) bump into it or are about to walk into it. |
| **10 Collision Yield Distance** | How far it steps aside (0.8 to 1.5 m, default 1 m; at most 0.5 m under a Hold command). |
| **03 Debug Logging** | Writes a detailed log for bug reports. Leave it off for normal play, the files get big. (Log detail and the debug overlay are advanced settings.) |

Developer options and the **Test Tools** section are hidden unless you turn on advanced settings in F12. They're for testing, not for normal play.

### Features

| Feature | What it does |
|---|---|
| **Learn from the player** | Your vaults, climbs, jumps, drops and crouch walks become links. Each one is checked first to make sure a bot body really fits through it. |
| **Learned from where bots land** | If your move ends on a ledge the bots can't stand on, BotTraversal remembers where bots actually land and publishes the link from there once it's consistent. |
| **Every bot can use them** | Links work for teammates and for other bots. A new link is a trial link until bots have proven it. If it keeps failing, it gets dropped. |
| **SAIN routes too** | SAIN plans its own paths in a fight (moving, chasing, cover, flanking). Those paths can go through the links, so enemies can vault a window or drop down after you. |
| **Teammates follow your trail** | Teammates retrace your exact path: where you stood up, where you crouched, which gap you stepped over. On the way they keep checking: if walking straight to you has become shorter, they skip the step. |
| **Shortcuts** | A teammate that fell behind takes a proven link (including multi-step ones) when it's clearly shorter than walking round. |
| **Teammates in a fight** | Teammates keep crossing in a fight, their own fight moves can use the links, and afterwards they return to your trail instead of running off to an old cover spot. |
| **Multi-step moves** | Climb, walk a short stretch on top (up to 4.5 m, small gaps included), then drop: done as one move without stopping in between. Other bots use these too. |
| **Crouch passages** | Bots crouch where you crouched, and only there. |
| **Taking turns** | One bot at a time at narrow spots. The others wait nearby, not in the way, and move up as soon as it's clear. A teammate parked on an entrance is moved aside. |
| **Collision yield** | With pass-through off, an idle teammate steps aside when you or another teammate bumps into it. Teammates that are crossing, waiting their turn, fighting or following a command never step aside. |
| **Doors stay open** | Teammates stop the game from closing doors right behind them, and open a door that got shut in their way. |
| **Keeping up with you** | With PIT, teammates keep closing in while you move instead of stopping at the edge of the follow radius. |
| **After you go down** | If you die and the raid goes on, your teammates become regular bots and keep using the links. Any crossing in progress is finished first. |
| **Multiplayer learning** | With Fika, every player teaches. The host checks each move and shares it with all bots. On Headless, the server's own character is never treated as a player. Other players see bots vault and climb. |
| **Out-of-map rescue** | A bot that falls through a hole in the map is put back on the NavMesh, and the hole is cut out of the NavMesh so no bot routes into it again. Other mods' rescues go first. |
| **Recovery** | Teammates retry, restart, then take another way; teleporting is the last resort. Other bots are never teleported: a bot that gets stuck is released and avoids that spot for the rest of the raid. |
| **Learning is saved** | What's learned carries over between raids, per map. A new map starts learning right away. If a map update moves things, learned spots are checked again: small shifts are realigned, big ones are set aside. |
| **Test tools** | Spawn test bots, send them anywhere, have them follow your path, block all other bot spawns, or force failures to watch the recovery. |

### How this works

1. **You move.** BotTraversal watches your vaults, climbs, jumps, drops and crouch walks. With Fika, it watches every player.
2. **It checks.** Each move is tested against a bot-sized body: is there ground, is there room, does it need a crouch? With Fika, the host runs these checks.
3. **It publishes.** Moves that pass become links that bots can path through: through the game's own pathing and through SAIN's and ORBIT's routes.
4. **Bots use them.** When a bot's route goes through a link, BotTraversal takes over the body for that move, then hands it straight back to normal AI.
5. **It keeps score.** Successes, failures and where bots landed are recorded. Good links stay; bad ones get dropped.

**Who does what**

- **BotTraversal** only handles the move itself, taking turns, collision yield, and recovering when something goes wrong.
- **PIT Fireteam, SAIN, ORBIT** keep doing what they always do: squad orders, combat, normal movement.

While a bot is crossing, BotTraversal briefly blocks other mods from moving, stopping, turning or teleporting that bot, so nothing fights over the body.

### Compatibility & API

**Tested with**

| Mod / game | Status |
|---|---|
| SPT 4.1.6 | Supported |
| PIT Fireteam 1.1.2 – 1.1.4 | Optional. Teammates follow your trail. |
| SAIN | Compatible. Its own routes use the links; its movement and turning are paused only during a crossing. |
| ORBIT 3.4.0, 3.5.0 | Compatible. Its routes use the links; its movement is paused only during a crossing. Bots it puts to sleep (Ghost Mode) are left alone. |
| Fika | Supported, with or without Headless. Needs `BotTraversal.FikaSync.dll`. Every player teaches; the host checks, publishes and stores the links. Only the host can use the test tools. |

BotTraversal finds other mods by plugin ID and by method shape, never by a hard-coded version number. Updates to SAIN, ORBIT, PIT or Fika should keep working as long as they don't rename the parts BotTraversal hooks into. If a SAIN or ORBIT update does break the hook, BotTraversal plays it safe: other bots simply stop using links, and nothing fights over them.

**Known issues**

- **Smoothie:** with Smoothie installed, teammates can freeze up or fall behind, because of its animator pause and crowd patches. If teammates feel slow, try without Smoothie.
- **Fall damage:** bots copy your drops, high ones included. They take fall damage just like you would.
- **Learning needs a demonstration:** bots don't invent moves nobody has shown them. On a new map teammates may need to walk round (or be teleported) until you've crossed a spot a few times.
- **Other players' teammates:** in multiplayer, teammates of players other than the host act as regular bots. They use links on their own routes but don't retrace their player's exact trail yet.
- **Fika:** host, client and Headless raids have been played, but not every combination. Reports are very welcome (see Support and feedback).

**API for mod authors**

Namespace `BotTraversal.Api`, plugin GUID `bottraversal.standalone`. Use it as a soft dependency: your mod should still work when BotTraversal isn't installed.

| You can... | API |
|---|---|
| Check whether BotTraversal is running or moving a bot | `IsActive`, `IsTraversing(bot)`, `IsHandled(bot)`, `IsPostureHeld(bot)` |
| Get notified when a crossing starts or ends | `TraversalStarted`, `TraversalEnded` (kind, entry, exit, expected time, link ID) |
| Stop BotTraversal from using links on a bot for a while | `Suppress(bot, reason)` (dispose the handle to release it) |
| Plug in your own mover: BotTraversal takes over near a link and hands the bot back | `RegisterSimpleMover`, `RegisterMover` |
| Send players' moves to the host in multiplayer (used by the Fika addon) | `LearningNetworkBridge` |
| Sync vaults in multiplayer | `FollowerNativeVaultNetworkBridge.VaultInjected` |

The API only ever grows: nothing is renamed or removed. The full guide is in `docs/Api-ForModAuthors_en.md`.

### Roadmap

| Goal | Plan |
|---|---|
| **More maps verified** | Customs, Interchange and Factory have been tested so far. Ground Zero and the other maps are next. |
| **Multiplayer** | More live testing with Fika (with and without Headless), driven by player reports. |
| **Teammates of every player** | In multiplayer, each player's teammates follow that player's own trail. |
| **Fewer failures** | Fewer stuck moments, detours and teleports on tricky spots. |
| **Bots learning on their own** | Bots discovering new links without you showing them first. |
| **Performance** | Keep the cost low with lots of bots on the map. |

### Other Demo

**1.0.1**

- Ported to SPT 4.1.6
- Added crouch support

https://youtu.be/VtW-Tey9Gc4

**1.0.0**

https://youtu.be/nhCwYevsrHA

### Support and feedback

Bug reports and feedback are very welcome.

**When reporting a bug, please include:**

- BotTraversal, SPT and PIT/SAIN/ORBIT/Fika versions
- The map and the exact spot (a screenshot or video helps a lot)
- What you expected and what happened
- `BepInEx/LogOutput.log`, plus the debug log from `BepInEx/plugins/BotTraversal/Data/Logs` if you have F12 03 on
- With Fika: the logs from the host (or Headless) **and** from the clients involved
- Your Pass-Through and Collision Yield settings, if the problem is about bots bumping or queueing

{.endtabset}
