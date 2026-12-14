# BotTraversal

**Bots that can vault, climb, jump, drop down and crouch through tight spots in SPT**

https://youtu.be/GtWoYFwGgj0

**If you like this mod, please consider supporting me on Ko-fi: https://ko-fi.com/phacura**

## BotTraversal {.tabset}

### Description

The NavMesh doesn't cover everything. Pipes, window sills, crates, low gaps, broken stairs: you can get across them, the bots can't. BotTraversal fixes that.

You show the way and the bots follow. Every time you vault, climb, jump, drop down or crouch through somewhere, BotTraversal checks that a bot body can really do the same move. If it can, it becomes a link that bots will use, in this raid and in later raids.

**What's new in 2.0.0**

- **PIT Fireteam is optional.** BotTraversal now works on its own.
- **All bots can use what you've learned**, not just your teammates: PMCs, Scavs, Raiders, Rogues, Bosses and modded bots.
- **Brand-new core.** The old 1.x traversal code is gone.
- **Multi-step moves.** For example: climb onto a pipe, walk along it, then crouch and drop through a window.
- **Better teamwork.** Teammates take turns at narrow spots, step aside when you bump into them, and keep doors open behind you.
- **Far fewer teleports** when something goes wrong.
- **Public API** for other mod authors.

**Status:** 2.0.0. Usable, but still being improved.

### Installation

**Requirements**

- SPT AKI 4.1.6
- Optional: PIT Fireteam, SAIN, ORBIT (see Compatibility & API)

**Install**

1. Download the release and extract it.
2. Copy the folders into your SPT folder, keeping the folder structure:
   - `BepInEx/plugins/BotTraversal`: the mod itself (required)
   - `user/mods/BotTraversalServer`: the server part. Only needed for the "Suppress All Bot Spawns" test option.
3. Start the game. `BepInEx/LogOutput.log` should show `Bot Traversal 2.0.0 loaded`.

**Updating from 1.x**

- Delete the old BotTraversal files first, then install 2.0.0.
- Your old F12 config file keeps its old values. Delete it if you want the new defaults.
- What's been learned is stored in `BepInEx/plugins/BotTraversal/Data`. Keep that folder if you don't want to lose it.

**Settings (F12)**

| Setting | What it does |
|---|---|
| **01 Enable** | The main switch. Off = bots move like in the unmodded game. |
| **02 Friendly Pass-Through** | On: teammates walk through you and each other. Off (default): real collision, with taking turns and collision yield. |
| **06 Moving Follow Distance** | With PIT: while you keep moving, teammates close in to this distance (default 5 m) and don't pause after a move. 0 = PIT's own behavior. |
| **07 Bots Using Learned Routes** | Which other bots use the links: Off, test bots only, or every bot (default). Your PIT teammates always do. |
| **07b Other Bots In Combat** | Whether bots in a fight use the links too (default on). |
| **07c Other Bots Range** | Only bots within this distance of you use the links. 0 (default) = the whole map. |
| **07d Other Bots Limit** | At most this many bots use the links at once, nearest first (default 40). Lower it if the game slows down. |
| **09 Collision Yield** | When pass-through is off: an idle teammate steps aside when you (PlayerOnly) or you and other teammates (PlayerAndFollowers, default) bump into it or are about to walk into it. |
| **10 Collision Yield Distance** | How far it steps aside (0.8 to 1.5 m, default 1 m; at most 0.5 m under a Hold command). |
| **03 Debug Logging** | Writes a detailed log for bug reports. Leave it off for normal play, the files get big. (Log detail and the debug overlay are advanced settings.) |

Developer options and the **Test Tools** section are hidden unless you turn on advanced settings in F12. They're for testing, not for normal play.

### Features

| Feature | What it does |
|---|---|
| **Learn from the player** | Your vaults, climbs, jumps, drops and crouch walks become links. Each one is checked first to make sure a bot body really fits through it. |
| **Every bot can use them** | Links work for teammates and for other bots. A new link is a trial link until bots have proven it. If it keeps failing, it gets dropped. |
| **Teammates follow your trail** | Teammates retrace your exact path: where you stood up, where you crouched, which gap you stepped over. |
| **Multi-step moves** | Climb, walk, then drop, all done as one move without stopping in between. |
| **Crouch passages** | Bots crouch where you crouched, and only there. |
| **Taking turns** | One bot at a time at narrow spots. The others wait nearby, not in the way, and move up as soon as it's clear. |
| **Collision yield** | With pass-through off, an idle teammate steps aside when you or another teammate bumps into it. Teammates that are crossing, waiting their turn, fighting or following a command never step aside. |
| **Doors stay open** | Teammates stop the game from closing doors right behind them, and open a door that got shut in their way. |
| **Keeping up with you** | With PIT, teammates keep closing in while you move instead of stopping at the edge of the follow radius. |
| **Recovery** | Teammates retry, restart, then take another way; teleporting is the last resort. Other bots are never teleported: a bot that gets stuck is released and avoids that spot for the rest of the raid. |
| **Learning is saved** | What's learned carries over between raids, per map. If a map update moves things, learned spots are checked again: small shifts are realigned, big ones are set aside. |
| **Test tools** | Spawn test bots, send them anywhere, have them follow your path, block all other bot spawns, or force failures to watch the recovery. |

### How this works

1. **You move.** BotTraversal watches your vaults, climbs, jumps, drops and crouch walks.
2. **It checks.** Each move is tested against a bot-sized body: is there ground, is there room, does it need a crouch?
3. **It publishes.** Moves that pass become links that bots can path through.
4. **Bots use them.** When a bot's route goes through a link, BotTraversal takes over the body for that move, then hands it straight back to normal AI.
5. **It keeps score.** Successes and failures are recorded. Good links stay; bad ones get dropped.

**Who does what**

- **BotTraversal** only handles the move itself, taking turns, collision yield, and recovering when something goes wrong.
- **PIT Fireteam, SAIN, ORBIT** keep doing what they always do: squad orders, combat, normal movement.

While a bot is crossing, BotTraversal briefly blocks other mods from moving that bot, so nothing fights over the body.

### Compatibility & API

**Tested with**

| Mod / game | Status |
|---|---|
| SPT AKI 4.1.6 | Supported |
| PIT Fireteam 1.1.3 | Optional. Teammates follow your trail. |
| SAIN | Compatible. Its movement is paused only during a crossing. |
| ORBIT 3.4.0 | Compatible. Its movement is paused only during a crossing. |
| Fika | Only the host learns and publishes links, and only the host can use the test tools. Vault events can be sent to other clients through the API. |

BotTraversal finds other mods by plugin ID and by method shape, never by a hard-coded version number. Updates to SAIN, ORBIT or PIT should keep working as long as they don't rename the parts BotTraversal hooks into. If a SAIN or ORBIT update does break the hook, BotTraversal plays it safe: other bots simply stop using links, and nothing fights over them.

**Known issues**

- **Smoothie:** with Smoothie installed, teammates can freeze up or fall behind, because of its animator pause and crowd patches. If teammates feel slow, try without Smoothie.
- **Fall damage:** bots copy your drops, high ones included. They take fall damage just like you would.

**API for mod authors**

Namespace `BotTraversal.Api`, plugin GUID `bottraversal.standalone`. Use it as a soft dependency: your mod should still work when BotTraversal isn't installed.

| You can... | API |
|---|---|
| Check whether BotTraversal is running or moving a bot | `IsActive`, `IsTraversing(bot)`, `IsHandled(bot)`, `IsPostureHeld(bot)` |
| Get notified when a crossing starts or ends | `TraversalStarted`, `TraversalEnded` (kind, entry, exit, expected time, link ID) |
| Stop BotTraversal from using links on a bot for a while | `Suppress(bot, reason)` (dispose the handle to release it) |
| Plug in your own mover: BotTraversal takes over near a link and hands the bot back | `RegisterSimpleMover`, `RegisterMover` |
| Sync vaults in multiplayer | `FollowerNativeVaultNetworkBridge.VaultInjected` |

The API only ever grows: nothing is renamed or removed. The full guide is in `docs/Api-ForModAuthors_en.md`.

### Roadmap

| Goal | Plan |
|---|---|
| **More maps verified** | Customs, Interchange and Factory have been tested so far. Ground Zero and the other maps are next. |
| **Combat** | Better link use while bots are fighting. |
| **Fewer failures** | Fewer stuck moments, detours and teleports on tricky spots. |
| **Bots learning on their own** | Bots discovering new links without you showing them first. |
| **Performance** | Keep the cost low with lots of bots on the map. |

### Other Demo

**1.0.1**

- Ported to SPT AKI 4.1.6
- Added crouch support

https://youtu.be/VtW-Tey9Gc4

**1.0.0**

https://youtu.be/nhCwYevsrHA

### Support and feedback

Bug reports and feedback are very welcome.

**When reporting a bug, please include:**

- BotTraversal, SPT and PIT/SAIN/ORBIT versions
- The map and the exact spot (a screenshot or video helps a lot)
- What you expected and what happened
- `BepInEx/LogOutput.log`, plus the debug log from `BepInEx/plugins/BotTraversal/Data/Logs` if you have F12 03 on
- Your Pass-Through and Collision Yield settings, if the problem is about bots bumping or queueing

{.endtabset}
