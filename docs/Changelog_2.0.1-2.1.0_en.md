# Bot Traversal — Changelog 2.0.1 → 2.1.0

Requires SPT 4.1.6.

## Updating from 2.0.1

1. Close the game. Close the Fika Headless too if you use one.
2. Overwrite `BepInEx/plugins/BotTraversal/BotTraversal.dll` with the new one.
3. **Fika only:** overwrite `BepInEx/plugins/BotTraversal/BotTraversal.FikaSync.dll` as well. Do this on the host, on every client and on the Headless. The addon must be the same version as Bot Traversal.
4. **Server component (optional):** nothing to do. `BotTraversalServer` is unchanged (1.0.1) and works with 2.1.0.
5. Start the game and check `BepInEx/LogOutput.log` for:
   - `Bot Traversal 2.1.0 loaded: V2-RC257-SPT416`
   - with Fika: `Bot Traversal Fika Sync 2.1.0 loaded`

**Your data and settings**
- Keep the `BepInEx/plugins/BotTraversal/Data/` folder. Everything learned so far is kept and used by 2.1.0. Do not delete it.
- Your F12 settings are kept; no option was renamed or removed. There is one new option, **06b teammate link shortcuts** (on by default). It lets teammates take proven links as shortcuts in normal following.
- New files appear in `Data/CoreV2/` by themselves:
  - `<map>.fallspots.json`: spots where bots fell out of the map.
  - `<map>.landings.json`: where bots really landed after each crossing.
- Some links that never published before (ends on a ledge off the NavMesh) start to publish after bots have crossed them a few times. This can take a raid or two on each map.
- **Fika:** update every machine. A host on 2.0.1 does not start raids on a Headless, and does not send bot vault animations to the other players.

---

## 2.1.0

### Following
- **No more running off to old cover points after a fight.** During a fight a teammate's own AI points its movement at cover. When the fight ended, Bot Traversal still held a route for the teammate, but its legs kept heading to the old cover point, sometimes 100 m or more. Now, if the place a teammate is walking to is more than 3 m from where Bot Traversal wants it, for 1 s, the route is issued again. This applies only outside a fight, while the teammate's own logic is just following. It happens at most twice in 20 s; after that the teammate is handed back to its own AI.
- **Steps are re-checked on the way.** Whether to follow you over a step (a jump, drop, vault…) used to be decided once. Now it is checked again every 2 s while the teammate walks to the step. If walking straight to you has become shorter, the step is skipped. A skip does not count as a failure.
- **Normal following uses multi-part links.** Some links are made of several parts, for example walking across a bridge and then dropping off it. Teammates used to take these only when chasing you. In normal following they ran a long way round. Now they take such a link as a shortcut when it is published, well proven, and none of its parts failed this raid.

### Learning
- **Multi-part links find a complete way.** When joining one part to the next, Bot Traversal used to pick the part with the most proofs and give up at a dead end. Now it prefers parts that end on the NavMesh, so the whole link can be finished. It backs up to try other parts at a dead end, and it drops ways that lead back to where they began.
- **Links are published from where bots really land.** Some demonstrations end on a ledge off the NavMesh, for example a small step you landed on first when dropping. These could never be published, even after teammates had crossed them hundreds of times. Now Bot Traversal records where bots start and land on each crossing, in `Data/CoreV2/<map>.landings.json`. When at least 2 crossings land at the same spot on the NavMesh, that spot is used to validate and publish the link. Starts off the NavMesh are handled the same way.
- Each raid log now lists places that were demonstrated and crossed but are still not published, with the reason.

### Fika
- The Fika addon is rebuilt at 2.1.0.

---

## 2.0.2

### Crossing safety
- **Other mods can't interrupt a crossing.** While a bot is on a link, other mods' commands to move, stop, jump or teleport its body are refused. Examples are a combat mod's stop-in-place, ORBIT 3.5.0's squad give-way, and its "lost support" pull-back. Your own commands to your teammates, such as a regroup teleport, still work.
- **Bots that fall out of the map are brought back.** A bot counts as falling out of the map in either of these cases:
  - it is airborne for 1.5 s with no ground within 100 m below;
  - it ends up more than 10 m below its last NavMesh position, with no NavMesh nearby.

  It is teleported back to its last position or to the nearest NavMesh. Other mods' rescues go first, and Bot Traversal is the last resort, with at most 3 rescues per bot in 60 s.
- **Holes in the map are cut out of the NavMesh.** Bot Traversal records where bots walked off the NavMesh and fell, in `Data/CoreV2/<map>.fallspots.json`. It cuts those spots out of the NavMesh with Unity NavMesh carving, so the game and every movement mod route around them.
  - Link ends are never cut.
  - If a cut disconnects nearby paths, it is undone and that spot is never cut again.
  - A spot that has been fallen through twice or more is cut at the start of every raid.
- **Falls rescued by other mods are recorded too.** Movement mods such as ORBIT usually catch a fall within a fraction of a second. These falls are now recorded as fall spots as well. This works with any mod and any version.
- **Bots moved out of the map by other mods are not treated as falls.** An example is a mod taking your teammates along when you extract. Bot Traversal no longer pulls these bots back or cuts holes where they stood. Old fall-spot files that contain such mistakes are discarded and recording starts again.
- **Sleeping bots are not treated as cheats.** Some mods put distant bots to sleep and restore them later. Such a body could suddenly appear past a link, and its links were paused by mistake. Bodies that slept, or just woke, no longer count. Bot Traversal also never takes over a sleeping bot, for example in ORBIT Ghost Mode.

### SAIN and fights
- **SAIN's own routes use learned links.** SAIN plans its own paths: its moves, its way to the enemy, cover search and flanking. Those paths never went through learned windows or drops. Now they can see general-bot links, so enemies chasing you can vault windows and drop down. Bot Traversal takes over at the link and hands SAIN its route back afterwards. The hooks are found from what the code calls, not from SAIN version numbers or class names.
- **SAIN's body turn is paused during a takeover.** A bot no longer gets turned back toward its target while it is lining up for a window.
- **PIT teammates keep crossing in a fight.** A teammate that is close to a step keeps it in a fight instead of giving up as soon as it sees an enemy. Steps that failed in a fight are set aside, not counted as failures.
- **After a fight, teammates continue along your route** instead of taking a long way round.
- **A teammate's own fight moves use learned links.** This covers the AI's own fight routes and thinking: moving to cover, chasing and searching.
- **Refused routes don't count as failures.** In a fight, a teammate's own AI may refuse a route Bot Traversal gives it. That is now set aside and the route is offered again later, instead of being recorded as a failed step.
- **Lost routes are issued again.** Sometimes a teammate's own logic stops its route, for example to wait for healing. The route is now issued again or handed back cleanly, instead of the teammate standing still until the watchdog teleports it.
- **No teleport loop while a teammate's own AI is busy.** While its own AI is doing something, such as searching after a fight, Bot Traversal waits 20 s before teleporting it back to you. If the same behaviour was just interrupted and the teammate goes straight back to it, it is allowed to finish, for up to 120 s.

### Following
- **Shortcuts in normal following.** Teammates take proven links as shortcuts while following you normally, not only when chasing you. A shortcut is used only when it saves at least 15 m and 30 % of the way.
- **Owed steps are measured on the real NavMesh** from the step's end, so a teammate no longer skips your shortcut after you walk a short loop.
- **Blocking teammates are walked aside.** A teammate parked on a link entrance is moved aside, and a teammate waits when another body stands on its start point.
- **Waits on top of off-NavMesh surfaces.** A teammate that jumps up after you onto a top surface with no NavMesh now waits there while you stand on it, for up to 20 s. Before, it could be dragged to the nearest ground and fall.
- **Better jumps.** Before jumping a gap, the teammate predicts how far from the line it will land and corrects its direction first.
  - A replacement link for a failed jump must really cross the gap; climbing onto the take-off box no longer counts.
  - A failed jump up that drops the bot to the floor below is no longer counted as crossed, and the next part is not started from below.
- **Drops without a step back.** A teammate already standing on the edge after queueing drops from where it stands.
- **Vaults on narrow tops.** The run-in back-step is shortened to the ground available (at least 0.3 m), so the bot no longer steps off the side.
- **Longer walked parts in chained moves.** The walk between two moves, for example climb, walk across the top, then drop, can now be up to 4.5 m (was 3 m). Each step is still tested for body space and ground.

### Learning
- **New maps start learning.** A map with no learned data, or a raid with no usable link, used to switch the new core off for the whole raid, so nothing was ever learned there. Now Bot Traversal stays in a learning state: demonstrations are recorded and published as soon as they are usable.
- **Each kind of demonstration has its share.** Each kind (walk, drop, jump, vault, climb) can use at most 20 of the raid's 60 demonstrations. Short walks can no longer crowd out jumps, vaults and climbs.

### Fika
- **Raids on Fika Headless start.** The raid runs without a local main player. The BepInEx log explains why a raid has not started yet.
- **Other players see bots vault and climb.** The game's vault notice is now sent for bots, so other players see the animation. The vault speed is sent as well.
- **A client's drops are published in the same raid.** The host decides a client's "disabled" state itself.

---

### Notes
- No game files are changed. Bot Traversal adds data only under `BepInEx/plugins/BotTraversal/Data/`.
- PIT Fireteam stays optional. Without it, learning, publishing and general-bot links still work.
