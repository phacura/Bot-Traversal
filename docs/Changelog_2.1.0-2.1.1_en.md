# Bot Traversal — Changelog 2.1.0 → 2.1.1

Requires SPT 4.1.6.

## Updating from 2.1.0

1. Close the game. Close the Fika Headless too if you use one.
2. Overwrite `BepInEx/plugins/BotTraversal/BotTraversal.dll` with the new one.
3. **Fika:** nothing to do. The Fika addon has not changed and is still 2.1.0. It works with Bot Traversal 2.1.1. If you install it for the first time, use the one in this package.
4. **Server component (optional):** nothing to do. `BotTraversalServer` has not changed (1.0.1) and works with 2.1.1.
5. Start the game and check that `BepInEx/LogOutput.log` contains:
   - `Bot Traversal 2.1.1 loaded: V2-RC270-SPT416`
   - `RC270 clip lift: the mover's body placement hooked.`
   - with Fika: `Bot Traversal Fika Sync 2.1.0 loaded`

**Your data and settings**
- Keep the `BepInEx/plugins/BotTraversal/Data/` folder. Everything learned so far is kept. Do not delete it.
- Your F12 settings are kept; no option was renamed or removed. There is one new developer option, **08b Walk Links As NavMesh** (on by default).
- A new file appears in `Data/CoreV2/` by itself: `<map>.clipspots.json`. It records the places where bots walked through something solid, such as a door threshold.

---

## 2.1.1

### Door thresholds
- **Teammates step onto door thresholds instead of walking through them.** The game puts a bot's body at the height of the map's navigation. It looks only 0.2 m down for ground, so its collision does not lift it. Where the navigation runs under a threshold, bots walked straight through it, while you stepped over it. Bot Traversal now notices when a teammate has something solid right over its feet, or is inside a wall.
  - **The threshold covers part of the doorway:** after 3 such passages, that small spot (up to 0.35 m across) is cut out of the navigation, so the route goes over the top.
    - Each cut is checked. The 8 points around it must still reach each other without a long way round; if they do not, the cut is undone.
  - **The threshold spans the whole doorway** (it is part of the wall): cutting it would close the door. Instead, the spot is marked as a step when you walk across on top of it.
    - After 2 passages, every bot the game puts there is lifted onto the surface under it, like taking a stair step. Only surfaces 0.15–0.5 m above the feet count.
    - A cut that would disconnect the area, or send bots a long way round, also becomes a step.
  - **You walk through at the bots' height:** that tells Bot Traversal nothing solid is there, so the spot is never cut or lifted.
  - Terrain, doors and other interactive objects, and bodies are ignored.
  - Spots are saved and applied from the start of the next raid.

### Walk links become ground
- **Proven walk-through links are built into the navigation.** On some maps the navigation covers only the landings of a staircase, and a learned link joins the flights. Before, teammates on the stairs were pulled back to the nearest landing, which looked like a teleport. They also had to queue to cross one at a time.
  - Now a proven walk-through link is built into the navigation at raid start, and every bot walks it like normal ground.
  - A link that fails its own check stays a link. Developer option **08b** turns this off.
- **Stair cracks are bridged.** Some stairs have a gap of a few dozen centimetres in the navigation, only at the bottom step of each flight. These gaps are joined with very short links that every bot can see.
- **Narrow stairs are built too**, with a smaller radius (down to 0.1 m) instead of being refused.
- **A door beside the stairs no longer stops them being built.** A link stays a link only when it really passes through the doorway.
- **No walking through walls.** A built piece is at most 0.6 m wide on each side, so bots stay near the line you walked.
- **Some places stay links.** A walk-through place that starts and ends where a proven vault or jump does stays a link. An example is a small door with a step, where you can both walk through and vault.

### Giving way in narrow places
- **Teammates queue in narrow ways.** On stairs and in narrow passages, a teammate waits 1.6 m behind the teammate ahead instead of pushing through them. It moves on when the gap opens, and stays at least 1 m back while walking. When you walk toward the line, the whole line backs up together.
- **You are the head of the line.** In a doorway or narrow way, teammates stop 1.6 m before you instead of squeezing past you. A teammate's path that passes within 1 m of you counts as in your way, so teammates no longer walk round you through a door.
- **Giving way no longer drops teammates off narrow stairs.** A teammate giving way follows its line. It stops if it drifts 0.55 m off the line, leaves the navigation or leaves the ground.
- **Giving way on stair landings.** On a staircase made of separate flights, a teammate can step onto the next flight over a proven link to give way. On long, steep stairs it can step to another flight.
- **Standing on stairs counts as standing.** The game often reports a teammate standing still on stairs as off the ground. Such teammates did not give way before; now they do.
- **Link exits are kept clear.**
  - If someone stands still at the far end of a link, the next teammate waits there, for up to 6 s.
  - A teammate that has just crossed and stopped within 1.4 m of you steps aside.
  - A teammate queueing for a link steps back when you bump into it.
- **Fewer extra teleports.** The game sometimes pulls a bot back onto the navigation by 2–3 m. Bot Traversal no longer adds a second move on top of it when the bot is already on the navigation.

### Following
- **No more running the long way round.** A route to a vault that first goes up a slope was mistaken for a changed route. The teammate was handed back to its own following, so it ran back and forth or took a long way round. This no longer happens.

### Test tools
- **01b Suppress All Bot Spawns no longer stops raid loading at 80%.** The game's own spawns are now skipped in the game itself: waves, bosses, spawns without a wave, and the BTR driver. Test bots and PIT teammates still spawn.
- **F12 test bots wait at doors.** A test bot opening a door is no longer treated as stuck and moved. It waits for up to 10 s.

### Fika
- No change. The Fika addon stays 2.1.0.

---

### Notes
- No game files are changed. Bot Traversal adds data only under `BepInEx/plugins/BotTraversal/Data/`.
- PIT Fireteam stays optional. Without it, learning, publishing and general-bot links still work.
