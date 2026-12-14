#!/usr/bin/env python3
"""Bot Traversal raid-log analyzer (RC159).

Reads one raid's JSONL diagnostics (all -partN files) and writes a Markdown report plus a
JSON summary. Works on legacy RC158 logs (KPI reconstructed from followerSnapshot /
playerBreadcrumb) and on RC159+ logs (session.header, motion.stall with attribution,
traversal.timeline / traversal.rejoin, motion.handoff, motion.zeroInput*).

Usage:
    python -I QA/Analyze-RaidLog.py <log.jsonl | Logs directory> [--source <src dir>] [--out <report.md>]

With a directory, the newest *.jsonl session (excluding -partN continuations) is used.
"""
import argparse
import bisect
import collections
import json
import math
import os
import re
import statistics
import sys

# ---------------------------------------------------------------- loading


def resolve_parts(path):
    if os.path.isdir(path):
        sessions = [f for f in os.listdir(path) if f.endswith('.jsonl') and not re.search(r'-part\d+\.jsonl$', f)]
        if not sessions:
            sys.exit('no .jsonl session in ' + path)
        sessions.sort(key=lambda f: os.path.getmtime(os.path.join(path, f)))
        path = os.path.join(path, sessions[-1])
    base = re.sub(r'\.jsonl$', '', path)
    parts = [path]
    n = 2
    while os.path.exists('%s-part%d.jsonl' % (base, n)):
        parts.append('%s-part%d.jsonl' % (base, n))
        n += 1
    return parts


def load(parts):
    events, bad = [], 0
    for part in parts:
        with open(part, encoding='utf-8', errors='replace') as handle:
            for line in handle:
                line = line.strip()
                if not line:
                    continue
                try:
                    events.append(json.loads(line))
                except json.JSONDecodeError:
                    bad += 1
    events = [e for e in events if 'raidTime' in e or e.get('eventType', '').startswith('diagnosticFile')]
    events.sort(key=lambda e: (e.get('raidTime', 0), e.get('sequence', 0)))
    return events, bad


def nick(e):
    bot = e.get('bot') or {}
    return bot.get('nickname') or bot.get('profileId') or '-'


def pct(values, q):
    if not values:
        return None
    values = sorted(values)
    k = (len(values) - 1) * q
    lo, hi = math.floor(k), math.ceil(k)
    return values[lo] if lo == hi else values[lo] + (values[hi] - values[lo]) * (k - lo)


def fmt(v, digits=2):
    if v is None:
        return '-'
    if isinstance(v, float):
        return ('%%.%df' % digits) % v
    return str(v)


# ---------------------------------------------------------------- source map


def build_site_map(source):
    site_re = re.compile(r'"(R\d+-[0-9A-F]{8,})"')
    method_re = re.compile(r'(?:private|internal|public|protected)[^=;(]*?\s([A-Za-z_][A-Za-z0-9_]*)\s*\(')
    sites = {}
    if not source or not os.path.isdir(source):
        return sites
    for root, _, files in os.walk(source):
        for name in files:
            if not name.endswith('.cs') or 'Catalog' in name:
                continue
            path = os.path.join(root, name)
            with open(path, encoding='utf-8-sig', errors='replace') as handle:
                lines = handle.readlines()
            last_method = '?'
            for i, line in enumerate(lines):
                m = method_re.search(line)
                if m and not line.strip().startswith('//'):
                    last_method = m.group(1)
                for site in site_re.findall(line):
                    sites.setdefault(site, '%s:%d %s' % (os.path.relpath(path, source), i + 1, last_method))
    return sites


# ---------------------------------------------------------------- legacy KPI


def legacy_kpi(events):
    crumbs = [(e['raidTime'], e['payload']['position']) for e in events if e.get('eventType') == 'playerBreadcrumb']
    times = [c[0] for c in crumbs]

    def player_pos(t):
        if not crumbs:
            return None
        i = min(max(bisect.bisect_left(times, t), 0), len(crumbs) - 1)
        return crumbs[i][1]

    def dist(a, b):
        return math.dist((a['x'], a['y'], a['z']), (b['x'], b['y'], b['z']))

    # RC197: the times a bot stood in a crossing's line (queued -> admitted) or crossed (crossing -> result); a still second
    # in one of them is a reasonable queue wait (handoff 1.2 "excluding reasonable queue waits"), not a follower left behind
    lines = collections.defaultdict(list)
    open_line, open_cross = {}, {}
    for e in events:
        et = e.get('eventType')
        if et in ('v2.agent.queue', 'v2.agent.waitSpot', 'v2.trail.chainQueued'):
            open_line.setdefault(nick(e), e.get('raidTime') or 0)
        elif et == 'v2.agent.admitted' and nick(e) in open_line:
            lines[nick(e)].append((open_line.pop(nick(e)), e.get('raidTime') or 0))
        elif et == 'v2.agent.crossing':
            open_cross[nick(e)] = e.get('raidTime') or 0
        elif et == 'v2.agent.result' and nick(e) in open_cross:
            lines[nick(e)].append((open_cross.pop(nick(e)), e.get('raidTime') or 0))

    def in_line(bot, t):
        return any(s0 - 0.5 <= t <= s1 + 0.5 for s0, s1 in lines.get(bot, ()))

    # RC201: the matrix counts a still second only when the bot stands beyond the follow distance (the mod's moving-leader
    # follow distance from the session header, 5 m by default): a follower standing inside it while the player walks on is
    # where it should be, not left behind
    header = next((e.get('payload') or {} for e in events if e.get('eventType') == 'session.header'), None) or {}
    try:
        follow = float((header.get('options') or {}).get('movingFollowDistance', 5.0))
    except (TypeError, ValueError):
        follow = 5.0

    per_bot = collections.defaultdict(list)
    for e in events:
        if e.get('eventType') == 'followerSnapshot':
            p = e['payload']
            per_bot[nick(e)].append((e['raidTime'], p.get('leaderDistance', 0), p.get('displacement', 0), bool(p.get('combat'))))
    result = {}
    for bot, snaps in per_bot.items():
        moving_still = 0
        teleport_still = 0   # RC177: of those, the player's own teleport (over 15 m in one second; no run is that fast)
        queue_still = 0      # RC197: of the others, in a crossing's line or crossing
        beyond_still = 0     # RC201: of the rest, beyond the follow distance
        for t, lead, disp, combat in snaps:
            if disp < 0.15 and lead > 3:
                a, b = player_pos(t - 1), player_pos(t)
                if a and b and dist(a, b) > 1.0:
                    moving_still += 1
                    if dist(a, b) > 15.0:
                        teleport_still += 1
                    elif in_line(bot, t):
                        queue_still += 1
                    elif lead > follow:
                        beyond_still += 1
        windows, cur = [], None
        moving_windows, mcur = [], None
        for t, lead, disp, combat in snaps:
            a, b = player_pos(t - 1), player_pos(t)
            leader_moving = bool(a and b and dist(a, b) > 0.5)
            mstuck = lead > 4 and disp < 0.15 and not combat and leader_moving
            if mstuck:
                mcur = [t, t] if mcur is None else [mcur[0], t]
            elif mcur:
                moving_windows.append(mcur)
                mcur = None
            stuck = lead > 4 and disp < 0.15 and not combat
            if stuck:
                cur = [t, t] if cur is None else [cur[0], t]
            elif cur:
                windows.append(cur)
                cur = None
        if cur:
            windows.append(cur)
        windows = [w for w in windows if w[1] - w[0] >= 1.5]
        if mcur:
            moving_windows.append(mcur)
        moving_windows = [w for w in moving_windows if w[1] - w[0] >= 1.5]
        result[bot] = {
            'snapshots': len(snaps),
            'playerMovingBotStillSnapshots': moving_still,
            'playerMovingBotStillPercent': round(100.0 * moving_still / len(snaps), 1) if snaps else 0,
            'playerTeleportBotStillSnapshots': teleport_still,
            'playerMovingBotStillPercentNoTeleport': round(100.0 * (moving_still - teleport_still) / len(snaps), 1) if snaps else 0,
            'playerMovingBotStillInLineSnapshots': queue_still,
            'playerMovingBotStillPercentNoLine': round(100.0 * (moving_still - teleport_still - queue_still) / len(snaps), 1) if snaps else 0,
            'followDistance': follow,   # RC201
            'playerMovingBotStillBeyondFollowSnapshots': beyond_still,
            'playerMovingBotStillPercentBeyondFollow': round(100.0 * beyond_still / len(snaps), 1) if snaps else 0,
            'stillWindowsOver1p5s': len(windows),
            'stillWindowSeconds': round(sum(w[1] - w[0] for w in windows), 1),
            'longestStillWindow': max(windows, key=lambda w: w[1] - w[0]) if windows else None,
            'stillWhileLeaderMovingWindows': len(moving_windows),
            'stillWhileLeaderMovingSeconds': round(sum(w[1] - w[0] for w in moving_windows), 1),
        }
    return result


# ---------------------------------------------------------------- report


def analyze(parts, source):
    events, bad = load(parts)
    by_type = collections.Counter(e.get('eventType') for e in events)
    site_map = build_site_map(source)
    out = {'files': [os.path.basename(p) for p in parts], 'events': len(events), 'corruptLines': bad}
    md = []
    w = md.append
    w('# Bot Traversal raid report')
    w('')
    w('Files: ' + ', '.join('`%s`' % os.path.basename(p) for p in parts) + '  ')
    w('Events: %d, corrupt lines: %d' % (len(events), bad))
    t0 = min((e['raidTime'] for e in events if 'raidTime' in e), default=0)
    t1 = max((e['raidTime'] for e in events if 'raidTime' in e), default=0)
    w('Raid time: %.1f - %.1f s (%.1f min)' % (t0, t1, (t1 - t0) / 60.0))
    w('')

    header = next((e['payload'] for e in events if e.get('eventType') == 'session.header'), None)
    out['header'] = header
    w('## Session')
    if header:
        bt = header.get('botTraversal', {})
        w('- Bot Traversal %s (%s), DLL SHA-256 `%s`' % (bt.get('detailedVersion'), bt.get('marker'), bt.get('dllSha256')))
        w('- Options: `%s`' % json.dumps(header.get('options'), ensure_ascii=False))
        w('- Map %s, raid generation %s' % (header.get('map'), header.get('raidGeneration')))
        pit = header.get('pit', {})
        w('- PIT %s, followDistance %s' % (pit.get('version'), pit.get('followDistance')))
        w('- Fika installed %s, isServer %s' % (header.get('fika', {}).get('installed'), header.get('fika', {}).get('isServer')))
        abps = header.get('abps', {})
        w('- ABPS %s' % abps.get('version'))
        sup = header.get('spawnSuppression') or {}   # RC205: F12 Test Tools 01b
        w('- Suppress All Bot Spawns: setting %s, server %s, generation calls hooked %s' % (sup.get('setting'), sup.get('server'), sup.get('hooked')))
    else:
        w('- Legacy log (no `session.header`; RC158 or older). KPI below is reconstructed from snapshots.')
    adapters = next((e['payload'] for e in events if e.get('eventType') == 'adapter.status'), None)
    if adapters:
        w('- Adapters: ' + '; '.join('%s=%s' % (a.get('name'), a.get('status')) for a in adapters.get('adapters', [])))
    w('')

    # attempts
    attempts = [e for e in events if e.get('eventType') == 'learningV322TraversalAttemptSummary']
    w('## Traversal attempts')
    table = collections.Counter()
    failures = []
    elapsed_by_kind = collections.defaultdict(list)
    for e in attempts:
        p = e['payload']
        outcome = ('success' if p.get('success') else 'fail') + '/' + str(p.get('actualExecutor'))
        table[(p.get('kind'), outcome)] += 1
        elapsed_by_kind[(p.get('kind'), outcome)].append(p.get('elapsed', 0))
        if not p.get('success'):
            failures.append((e['raidTime'], nick(e), p.get('kind'), p.get('edgeId'), p.get('failureStage'), p.get('reason')))
    w('| kind | outcome | count | median s | p90 s |')
    w('|---|---|---:|---:|---:|')
    for (kind, outcome), n in sorted(table.items()):
        vals = elapsed_by_kind[(kind, outcome)]
        w('| %s | %s | %d | %s | %s |' % (kind, outcome, n, fmt(pct(vals, 0.5)), fmt(pct(vals, 0.9))))
    out['attempts'] = {'total': len(attempts), 'failures': len(failures)}
    if failures:
        w('')
        w('Failures:')
        for f in failures:
            w('- %.1f s %s %s edge %s stage %s: `%s`' % f)
    w('')

    # legacy KPI
    kpi = legacy_kpi(events)
    out['followKpi'] = kpi
    w('## Follow KPI (from 1 Hz snapshots)')
    # RC177: "player's teleport" = of those samples, the player moved over 15 m in the second (the player's own teleport,
    # which no follower can walk after); "% without" leaves them out. The acceptance matrix keeps the old % (comparable).
    w('| bot | snapshots | player moving & bot still | % | of them the player teleported | % without | still windows >=1.5s | total s | longest | windows while player moving | s |')
    w('|---|---:|---:|---:|---:|---:|---:|---:|---|---:|---:|')
    for bot, k in kpi.items():
        lw = k['longestStillWindow']
        w('| %s | %d | %d | %s | %d | %s | %d | %s | %s | %d | %s |' % (bot, k['snapshots'], k['playerMovingBotStillSnapshots'],
                                                    k['playerMovingBotStillPercent'], k['playerTeleportBotStillSnapshots'],
                                                    k['playerMovingBotStillPercentNoTeleport'], k['stillWindowsOver1p5s'],
                                                    k['stillWindowSeconds'],
                                                    '%.1f-%.1f' % tuple(lw) if lw else '-',
                                                    k['stillWhileLeaderMovingWindows'], k['stillWhileLeaderMovingSeconds']))
    if any(k.get('playerMovingBotStillInLineSnapshots') for k in kpi.values()):   # RC197
        w('- Without the player\'s teleports and the seconds in a crossing\'s line or crossing (handoff 1.2, the matrix target): ' + ', '.join(
            '%s %s %% (%d in line)' % (bot, k['playerMovingBotStillPercentNoLine'], k['playerMovingBotStillInLineSnapshots']) for bot, k in kpi.items()))
    if kpi:   # RC201: the matrix target
        w('- Of those, beyond the follow distance (the matrix target, RC201): ' + ', '.join(
            '%s %s %% (%d snapshots beyond %s m)' % (bot, k['playerMovingBotStillPercentBeyondFollow'], k['playerMovingBotStillBeyondFollowSnapshots'],
                                                    k['followDistance']) for bot, k in kpi.items()))
    w('')

    # RC164 eight-second guarantee, link probe, performance
    liveness_section(events, by_type, w, out)
    # RC165 collision yield
    yield_section(events, w, out)
    # RC166 private links (observation mode)
    links_section(events, w, out)
    agents_section(events, w, out)
    rc171d_section(events, w, out)   # learning data: every raid, with or without test bots
    rc171i_section(events, w, out)   # RC171i: legacy follower crouch hold, Climb commitment alias (every raid)
    rc172a_section(events, w, out)   # RC172a: trail-first following, follow rate per demonstration (every raid)
    rc172b_section(events, w, out)   # RC172b: PIT followers on Core v2, mixed-mode comparison (raids with v2.owner)
    rc172b2_section(events, w, out)  # RC172b2: follower leaks, hand-backs, fights, stalled steps (raids with a Core v2 follower)
    rc172b3_section(events, w, out)  # RC172b3: no cooldowns, rescues, back-steps in crossings, near steps, run-in, the line
    rc172c_section(events, w, out)  # RC172c: Core v2's own learning store (kept, merged, published next raid)
    rc172c2_section(events, w, out)  # RC172c2: facing over the box / car roof, approaches facing the link, place keys
    rc172c3_section(events, w, out)  # RC172c3: lane back past points dropped, roof landings resting, Vault follow
    rc172c4_section(events, w, out)  # RC172c4: Approach sprint released, the wait looks along the link
    rc172c5_section(events, w, out)  # RC172c5: same-place links share a line, no wait in the own run-in, teleport not a leak
    rc172c6_section(events, w, out)  # RC172c6: a grant still walking in goes to the closer waiting bot
    rc173_section(events, w, out)  # RC173: general bots (AllNonPit), SAIN / ORBIT hooks, a waiter out of another lead-in lane
    rc173b_section(events, w, out)  # RC173b: ORBIT's own routes over the links, v2.general.summary, crouch for general bots
    rc173c_section(events, w, out)  # RC173c: look guard for held general bots, why bots were not general bots
    rc173d_section(events, w, out)  # RC173d: walked ramps over 3 m, patrol-status stops, follower sprint speed
    rc173e_section(events, w, out)  # RC173e: drops landing on the floor below, chain steps landed past, general bots on the whole map
    rc173f_section(events, w, out)  # RC173f: rolling starts, held records crossed, the watchdog's plain direction
    rc173g_section(events, w, out)  # RC173g: chain steps landed at their end's height, Walk hand-over before a run-up link, lead-in facing
    rc173h_section(events, w, out)  # RC173h: teleport guard, teammates, run-up hand-over, drop progress, follower culling
    rc173i_section(events, w, out)  # RC173i: Climb exit, chain admission, own lead-in, skip rule, movement quality
    rc173j_section(events, w, out)  # RC173j: measured landings, inside drops, run-up approach, lane hairpins, circling
    rc173k_section(events, w, out)  # RC173k: Walk steps passed at a later start, action frames out of the turn meter, TraversalApi
    rc173l_section(events, w, out)  # RC173l: Drop sprint / landed stop / lower landing on the way, leader off the map, external movers
    rc173m_section(events, w, out)  # RC173m: Walk starts inside the passage, retries ended in line, queue time behind a crossing
    rc173n_section(events, w, out)  # RC173n: Jump run-up clearance, passages held at their entry, stand-in links
    rc173o_section(events, w, out)  # RC173o: crossing grants given back in line, the line behind moves, drops never sent back up
    rc173p_section(events, w, out)  # RC173p: a passage into a Sprint jump sprints, a passage into a Vault / Climb brakes
    rc173r_section(events, w, out)  # RC173r: a body behind never blocks the staging point, exit holds, the sprint guard
    rc173s_section(events, w, out)  # RC173s: forward-only Jump, Run takeoff, stand-in first, in-place Jump / Drop starts, one line per passage
    rc173t_section(events, w, out)  # RC173t: no step back inside a Walk lane, route hand-over chains into its run-up link
    rc173u_section(events, w, out)  # RC173u: agent scheduler, API mover write guard, circling split by cause
    rc173v_section(events, w, out)  # RC173v: own-AI watchdog wait, scans near a link, compiled ahead, leak context
    rc184_section(events, w, out)  # RC184: why demonstrations were held, legOnly, the raid-end summary, Core v2 yield / PIT contract
    rc185_section(events, w, out)  # RC185: Core v2's own recording of the player (source, demonstrations, holds, parity)
    rc186_section(events, w, out)  # RC186: crossings of known Walk links, chain heads the player walked away from
    rc187_section(events, w, out)  # RC187: known drop links, drops of 3 - 3.5 m
    rc188_section(events, w, out)  # RC188: what the player finished is learned; same-way stand-ins
    rc189_section(events, w, out)  # RC189: short known crossings; legacy-only verdicts (the gate for removing the legacy core)
    rc190_section(events, w, out)  # RC190: chain steps that start behind the step before (a follower sent back)
    rc191_section(events, w, out)  # RC191: the legacy core no longer runs (no legacy event, the moved guards and black box)
    rc192_section(events, w, out)  # RC192: known crossings with a hop (the time in the air left out of the window)
    rc193_section(events, w, out)  # RC193: short steps the NavMesh does not join, crouched Drops and lanes, low-step rescues
    rc194_section(events, w, out)  # RC194: a chain head out of reach gives way to the owed step; lanes that failed before an owed step
    rc195_section(events, w, out)  # RC195: a temporary Drop walks the player's run-in, crouches where the player did; level Drops refused
    rc196_section(events, w, out)  # RC196: lane back from the walked point; one failure counts once; a stall walked again from the start; followers teleported across
    rc197_section(events, w, out)  # RC197: the first in line moves up behind a Walk / Drop holder; grant -> crossing start by class
    rc198_section(events, w, out)  # RC198: move-ups sent back out of a lead-in; test-tool targets held while on a link; failures after a test-tool move
    rc199_section(events, w, out)  # RC199: Drop landings that stopped on the far side; Drops started 'inside' off their path
    rc200_section(events, w, out)  # RC200: owed steps out of reach approached along the player's breadcrumbs, not chased
    rc201_section(events, w, out)  # RC201: a step crossed backwards over a short published link is not that link
    rc202_section(events, w, out)  # RC202: a nearLeader hand-back to a moving player 4 - 5 m away is a short route
    rc203_section(events, w, out)  # RC203: intended stops, failure episodes, Walk climb progress, takeoff windows passed in one tick
    rc270_section(events, w, out)  # RC270: bodies lifted onto a threshold the NavMesh runs through
    rc269_section(events, w, out)  # RC269: followers inside something solid on the NavMesh, spots cut out of it
    rc268_section(events, w, out)  # RC268: routes judged by their path end, walk lanes over a vault stay links, patch sides at most 0.6 m
    rc267_section(events, w, out)  # RC267: no walk round the player through a door, a waiting follower stays put, deeper flight walk-aheads
    rc266_section(events, w, out)  # RC266: standing on stairs is not airborne, followers wait before the player in a narrow way
    rc265_section(events, w, out)  # RC265: teammates wait behind a teammate in a narrow way, the line behind a yield moves too
    rc264_section(events, w, out)  # RC264: yields walked along their line, stair flights in one walk, the game's mover snaps
    rc263_section(events, w, out)  # RC263: a walk lane kept off the NavMesh only by a door it passes through
    rc262_section(events, w, out)  # RC262: stair cracks bridged, narrow lanes patched, test bots wait at doors
    rc260_section(events, w, out)  # RC260: proven walk links built into the NavMesh
    rc259_section(events, w, out)  # RC259: link exits kept clear, give way to the player
    rc258_section(events, w, out)  # RC258: collision yields over published walk links
    rc257_section(events, w, out)  # RC257: link shortcuts over published leg chains
    rc256_section(events, w, out)  # RC256: replaced routes issued again, owed steps measured again on the way, leg chains searched, landed ends
    rc254_section(events, w, out)  # RC254: ends reached at their height, no leg from below, own-logic give-backs set aside once
    rc252_section(events, w, out)  # RC252: lost routes issued again, after-fight chases, own thinking over the links
    rc250_section(events, w, out)  # RC250: refused fight routes, occupied staging points, teammates walked aside
    rc248_section(events, w, out)  # RC248: owed steps kept when the way over them is shorter on the NavMesh
    rc246_section(events, w, out)  # RC246: link shortcuts in normal following, the trail beside them
    rc244_section(events, w, out)  # RC244: the seconds a follower is held after a fight, and by what
    rc242_section(events, w, out)  # RC242: a follower's own fight route sees the links; the agent crosses a link on it
    rc241_section(events, w, out)  # RC241: an owed step is held in a fight (never chased); a lane given back in a fight is not spent
    rc240_section(events, w, out)  # RC240: PIT teammates keep a near step in a fight; a fight's failures set aside
    rc238_section(events, w, out)  # RC238: the version of the vault notice that tells, its speed; the host decides a sender's "disabled"
    rc237_section(events, w, out)  # RC237: the game's vault notice for the vaults Bot Traversal starts (multiplayer observers)
    rc236_section(events, w, out)  # RC236: a Fika headless host's raid without a local player, why a raid waited
    rc235_section(events, w, out)  # RC235: each kind of demonstration has its share of the raid's 60
    rc234_section(events, w, out)  # RC234: learning without a published link (a map nobody learned yet)
    rc232_section(events, w, out)  # RC232: off-NavMesh hold, Jump landing on the line, Drops without a back-step
    rc230_section(events, w, out)  # RC230: Jump stand-ins cross, longer gap legs, short Vault run-ins
    rc228_section(events, w, out)  # RC228: no soft-cap teleport loop for a follower's own logic
    rc226_section(events, w, out)  # RC226: bodies moved out of the map are not falls; unchecked cuts; older spot files
    rc225_section(events, w, out)  # RC225: falls another mover put back, their exits to the fall spots
    rc223_section(events, w, out)  # RC223: sleeping bodies are not leaks
    rc222_section(events, w, out)  # RC222: SAIN body turn paused, takeover ends
    rc221_section(events, w, out)  # RC221: SAIN own routes over the links
    rc220_section(events, w, out)  # RC220: fall spots cut out of the NavMesh
    rc219_section(events, w, out)  # RC219: bodies back from outside the map, sleeping bodies left alone
    rc217_section(events, w, out)  # RC217: other mods' writes to a held body refused, ORBIT's support watch paused
    rc215_section(events, w, out)  # RC215: Fika multiplayer learning - the role, demonstrations sent, received, read and refused, by source; the players' followers
    rc214_section(events, w, out)  # RC214: the leader down - followers handed to the general bots, their crossings after it
    rc213_section(events, w, out)  # RC213: gap walks from the tested line's start, crouched only near where a standing body hits
    rc212_section(events, w, out)  # RC212: the gap test's layers, ends the player stood on, island-top chains taken
    rc211_section(events, w, out)  # RC211: every gap test (where it failed, what it hit), bent lanes, cracks stepped over, chains from an island's top
    rc210_section(events, w, out)  # RC210: leg chains over a walk gap or from a first leg on the NavMesh, crouched legs, gap legs crossed
    rc209_section(events, w, out)  # RC209: leg chains whose links already connect, the middle of a chain held, retreats off the NavMesh, bodies below the staging point, follower doors
    rc208_section(events, w, out)  # RC208: level Drops, followers running after the player together, stale-path refreshes, animatorFrozen on screen
    rc207_section(events, w, out)  # RC207: Drop landings on the player's way on, short hops through a published WalkThrough
    rc206_section(events, w, out)  # RC206: chases held before a crossing still in progress, plain-walked known steps, staging detours
    rc204_section(events, w, out)  # RC204: Walk falls off the lane, alternates on another floor, the step before an owed step
    rc183_section(events, w, out)  # RC183: live leg chains of the raid's demonstrations, the legacy store full, a build older than RC182
    rc182_section(events, w, out)  # RC182: demonstrations published in the same raid, Core v2's own record of them
    rc181_section(events, w, out)  # RC181: game-started raid, settled NavMesh, own-AI waits on an owed step, trial links
    rc180_section(events, w, out)  # RC180: PIT optional (the raid runs without followers), stale medical holds, the way via the step
    rc176a_section(events, w, out)  # RC176a: link agent types from the loaded NavMesh, round trips by direction, detours past an on-mesh trail
    rc176_section(events, w, out)  # RC176: Core v2 the default for PIT followers, same-way links, the settings type found ahead
    rc175f_section(events, w, out)  # RC175f: strong template of the action, Climb without the top length, the game's climb height
    rc175e_section(events, w, out)  # RC175e: Vault / Climb by the game's limits, landing tries, known links drawn
    rc175d_section(events, w, out)  # RC175d: discovery shape window, square re-measure, shape / plan / follow-up traces
    rc175c_section(events, w, out)  # RC175c: discovery follow-ups, ORBIT takeover under BT runs, link cost by the bots' pace
    rc175b_section(events, w, out)  # RC175b: leg refusals, discovery ways, test-bot readiness, ORBIT control, run-driven own AI
    rc175a_section(events, w, out)  # RC175a: leg chains (Climb + Climb + Drop), the discovery's shape refusals, the spawn profile data
    rc175_section(events, w, out)  # RC175: automatic discovery (experimental), spawns that never called back, the arbiter's parts
    rc174c_section(events, w, out)  # RC174c: the warm-up's heading, the rescue start's parts, a test bot's stages
    rc174b_section(events, w, out)  # RC174b: a thin face's top, rescue memory, the final summary, test tools parts
    rc174a_section(events, w, out)  # RC174a: the rescue probe from the failed edge's entry, rescue first (F12 18), GC and host parts
    rc174_section(events, w, out)  # RC174: zero-shot rescue, templates, edge confidence, the NavMesh watch
    rc173z1_section(events, w, out)  # RC173z1: store files on a worker thread, the first crossing result named, the JIT warm-up
    rc173z_section(events, w, out)  # RC173z: the turn goes with the grant, the hand-over limit, door links at the raid start
    rc173y_section(events, w, out)  # RC173y: waiters behind a Walk / Drop holder, the team's way, Execute-entry parts, raid-start split
    rc173x_section(events, w, out)  # RC173x: Approach progress on either measure, stacked group yields, frame split, tick sections
    rc173w_section(events, w, out)  # RC173w: type lookups, own-AI release, crowd rules for Core v2 followers, injection time
    rc173q_section(events, w, out)  # RC173q: a blocking teammate in line goes first, the watchdog leaves a moving line to the agent
    parity_section(events, w, out)
    sweep_section(events, w, out)

    # RC159 stalls
    stalls = [e for e in events if e.get('eventType') == 'motion.stall']
    stall_ends = {e['payload'].get('episodeId'): e['payload'] for e in events if e.get('eventType') == 'motion.stallEnd'}
    if stalls or 'session.header' in by_type:
        w('## Stalls and brakes (black box, RC159+)')
        groups = collections.defaultdict(list)
        for e in stalls:
            p = e['payload']
            a = p.get('attribution') or {}
            cause = attribution_key(a)
            duration = stall_ends.get(p.get('episodeId'), {}).get('durationSeconds')
            groups[(p.get('kind'), cause)].append((e['raidTime'], nick(e), duration))
        ranked = sorted(groups.items(), key=lambda kv: (-len(kv[1]), -sum(d or 0 for _, _, d in kv[1])))
        w('| kind | attributed cause | count | total stall s | examples (raid s, bot) |')
        w('|---|---|---:|---:|---|')
        for (kind, cause), items in ranked[:25]:
            total = sum(d or 0 for _, _, d in items)
            examples = ', '.join('%.1f %s' % (t, b) for t, b, _ in items[:4])
            w('| %s | %s | %d | %s | %s |' % (kind, cause.replace('|', '/'), len(items), fmt(total, 1), examples))
        out['stalls'] = {'events': len(stalls), 'groups': [
            {'kind': k, 'cause': c, 'count': len(v), 'totalSeconds': sum(d or 0 for _, _, d in v)} for (k, c), v in ranked]}
        w('')

    # rejoin
    rejoins = [e['payload'] for e in events if e.get('eventType') == 'traversal.rejoin']
    if rejoins:
        w('## Rejoin after traversal (RC159+)')
        by_outcome = collections.defaultdict(list)
        for r in rejoins:
            by_outcome[r.get('outcome')].append(r.get('latencySeconds', 0))
        w('| outcome | count | median s | p90 s | max s |')
        w('|---|---:|---:|---:|---:|')
        for outcome, vals in sorted(by_outcome.items()):
            w('| %s | %d | %s | %s | %s |' % (outcome, len(vals), fmt(pct(vals, 0.5)), fmt(pct(vals, 0.9)), fmt(max(vals))))
        slow = sorted(rejoins, key=lambda r: -r.get('latencySeconds', 0))[:8]
        w('')
        w('Slowest rejoins:')
        for r in slow:
            w('- attempt %s %s edge %s: %s after %.2f s, owner %s, zero writers %s, stop writers %s' % (
                r.get('attemptId'), r.get('kind'), r.get('edgeId'), r.get('outcome'), r.get('latencySeconds', 0),
                r.get('ownerAtEnd'), short(r.get('zeroInputWriters')), short(r.get('stopWriters'))))
        out['rejoin'] = {k: {'count': len(v), 'median': pct(v, 0.5), 'p90': pct(v, 0.9)} for k, v in by_outcome.items()}
        w('')

    # timeline
    timelines = [e['payload'] for e in events if e.get('eventType') == 'traversal.timeline']
    if timelines:
        w('## Attempt timelines (RC159+)')
        stage_totals = collections.defaultdict(list)
        for t in timelines:
            for stage, seconds in (t.get('stageSeconds') or {}).items():
                stage_totals[(t.get('kind'), stage)].append(seconds)
        w('| kind | stage | attempts | median s | p90 s |')
        w('|---|---|---:|---:|---:|')
        for (kind, stage), vals in sorted(stage_totals.items()):
            w('| %s | %s | %d | %s | %s |' % (kind, stage, len(vals), fmt(pct(vals, 0.5)), fmt(pct(vals, 0.9))))
        zero = [t.get('zeroInputSeconds', 0) for t in timelines]
        w('')
        w('Zero-input seconds inside attempts: median %s, p90 %s, max %s' % (fmt(pct(zero, 0.5)), fmt(pct(zero, 0.9)), fmt(max(zero) if zero else None)))
        w('')

    # handoffs
    handoffs = [e['payload'] for e in events if e.get('eventType') == 'motion.handoff']
    if handoffs:
        w('## Ownership handoffs (RC159+)')
        groups = collections.defaultdict(list)
        for h in handoffs:
            groups[(h.get('from'), h.get('to'))].append(h)
        w('| from -> to | count | median speed before | median speed after | drops >50% |')
        w('|---|---:|---:|---:|---:|')
        for (a, b), items in sorted(groups.items(), key=lambda kv: -len(kv[1])):
            before = [h.get('speedBefore', 0) for h in items]
            after = [h.get('speedAfter', 0) for h in items]
            drops = sum(1 for h in items if h.get('speedBefore', 0) > 1.0 and h.get('speedDropRatio', 0) > 0.5)
            w('| %s -> %s | %d | %s | %s | %d |' % (a, b, len(items), fmt(pct(before, 0.5)), fmt(pct(after, 0.5)), drops))
        w('')

    # zero input writers
    zero_totals = collections.Counter()
    zero_counts = collections.Counter()
    for e in events:
        if e.get('eventType') == 'motion.zeroInputSummary':
            for entry in e['payload'].get('entries', []):
                zero_totals[entry['writer']] += entry.get('seconds', 0)
                zero_counts[entry['writer']] += entry.get('streaks', 0)
    if zero_totals:
        w('## BT zero-input writers (RC159+)')
        w('| writer (site / stack) | source | seconds | streaks |')
        w('|---|---|---:|---:|')
        for writer, seconds in zero_totals.most_common(15):
            site = writer.split(' | ')[0]
            w('| %s | %s | %.1f | %d |' % (writer.replace('|', '/'), site_map.get(site, '-'), seconds, zero_counts[writer]))
        out['zeroInputWriters'] = [{'writer': k, 'seconds': v, 'source': site_map.get(k.split(' | ')[0])} for k, v in zero_totals.most_common(30)]
        w('')

    # legacy decision counters
    w('## Legacy decision counters')
    wt = [e['payload'] for e in events if e.get('eventType') == 'capabilityWalkThroughWallTargetConstrained']
    zero_wt = sum(1 for p in wt if round(p.get('distance', 1), 2) == 0)
    w('- WalkThrough wall target constrained: %d, clipped to 0: %d' % (len(wt), zero_wt))
    nip = collections.Counter((e['payload'].get('phase'), e['payload'].get('state')) for e in events
                              if e.get('eventType') == 'capabilityNativeConsumerInputNotPublished')
    w('- Native consumer input not published: %d %s' % (sum(nip.values()), dict(nip.most_common(6))))
    portal = collections.Counter(e['payload'].get('waitReason') for e in events if e.get('eventType') == 'capabilityPortalQueueWaiting')
    w('- Portal queue waiting: %d %s' % (sum(portal.values()), dict(portal)))
    staging = collections.Counter(e['payload'].get('reason') for e in events if e.get('eventType') == 'capabilityNoAttemptStaging')
    w('- RC161 no-attempt staging: %d %s; released to Follow (no teleport): %d' % (
        sum(staging.values()), dict(staging.most_common(6)), by_type.get('capabilityNoAttemptReleasedToFollow', 0)))
    w('- RC161 WT wall slide: %d, initial overlap ignored: %d' % (
        by_type.get('capabilityWalkThroughWallSlide', 0), by_type.get('capabilityWalkThroughInitialOverlapIgnored', 0)))
    carry = collections.Counter(e['payload'].get('endReason') for e in events if e.get('eventType') == 'motion.carry')
    w('- RC162 queue head cleared early: %d, entry-lane back-off: %d; locomotion carry: %d %s' % (
        by_type.get('capabilityPortalQueueHeadClearedEarly', 0), by_type.get('capabilityPortalQueueBackoffStarted', 0),
        sum(carry.values()), dict(carry.most_common(6))))
    w('- RC163 head body-blocked waits: %d; released-follow recovered: %d, stuck-guard teleports: %d' % (
        by_type.get('capabilityPortalQueueHeadBodyBlocked', 0), by_type.get('capabilityReleasedFollowRecovered', 0),
        by_type.get('capabilityReleasedFollowStuckTeleport', 0)))
    teleports = collections.Counter(e['payload'].get('reason') for e in events if e.get('eventType') == 'automaticRecoveryTeleportContextPrepared')
    w('- Automatic recovery teleports: %d %s' % (sum(teleports.values()), dict(teleports)))
    ml_end = collections.Counter(e['payload'].get('endReason') for e in events if e.get('eventType') == 'follow.movingLeader.end')
    if ml_end:
        w('- Moving-leader follow sessions: %d, end reasons %s' % (sum(ml_end.values()), dict(ml_end)))
    yielded = by_type.get('capabilityCompletedFollowYielded', 0)
    w('- Completed traversal yielded to PIT formation (no new path): %d' % yielded)
    rejected = collections.Counter((e['payload'].get('writeKind'), e['payload'].get('writer'), e['payload'].get('owner'))
                                   for e in events if e.get('eventType') == 'movementWriterRejected')
    w('- Movement writer rejected: %d, top %s' % (sum(rejected.values()), rejected.most_common(4)))
    frames = sorted(e['payload'].get('frameMilliseconds', 0) for e in events if e.get('eventType') == 'learningV343TraversalFrameLoadSample')
    if frames:
        w('- Slow-frame samples: %d, p50 %.1f ms, p90 %.1f ms, max %.1f ms' % (len(frames), pct(frames, 0.5), pct(frames, 0.9), frames[-1]))
    out['legacyCounters'] = {'wtConstrained': len(wt), 'wtConstrainedZero': zero_wt,
                             'nativeInputNotPublished': sum(nip.values()), 'portalWaiting': dict(portal),
                             'completedFollowYielded': yielded, 'writerRejected': sum(rejected.values())}
    matrix_section(events, w, out, t0, t1)  # RC175: this raid as one cell of the acceptance matrix (QA/Build-AcceptanceMatrix.py)
    w('')
    w('## Event volume (top 20)')
    for name, n in by_type.most_common(20):
        w('- %s: %d' % (name, n))
    return '\n'.join(md) + '\n', out


# ---------------- RC164 ----------------
# Python port of CoreV2.Arbitration.LivenessPolicy for 1 Hz snapshots, so the same "stuck or wrong way
# for more than 8 s while having a goal" KPI can be measured on any log (RC158+). Exemptions are rebuilt
# from events: portal-queue waits and traversal attempts are soft waits (capped at 20 s), combat and
# player commands are hard exemptions. The bot's route-mission target also counts as a legitimate
# direction, exactly like the runtime policy.
LV_WINDOW, LV_FINAL, LV_MIN_COVER, LV_STALL, LV_WRONG, LV_SOFT_CAP = 4.0, 8.0, 3.5, 1.0, -1.5, 20.0
LV_CLEAR_HOLD = 4.0  # RC165: an open episode clears only after 4 s of continuous healthy verdicts
LV_HOLD_GRACE = 2.0  # RC173c: a PIT hold (medical / command / combat) exempts until 2 s after it ends


def _lv_dir(x, z, tx, tz):
    dx, dz = tx - x, tz - z
    m = math.hypot(dx, dz)
    return (dx / m, dz / m) if m >= 0.05 else None


LV_V2_SPAN_OPEN = ('v2.agent.queue', 'v2.agent.trail', 'v2.agent.crossing', 'v2.agent.admitted')   # RC173l
LV_V2_SPAN_CLOSE = ('v2.agent.result', 'v2.trail.result')
LV_V2_SPAN_MAX = 30.0   # a span with no result (a line left) exempts 30 s at most


def snapshot_liveness(events, moving_follow=5.0):
    import bisect
    queue, attempts, targets = collections.defaultdict(list), collections.defaultdict(list), collections.defaultdict(list)
    # RC173c: PIT's own holds (v2.pit.hold medical / command, v2.pit.combat) - raid 20261118-214712: Ghost healing after a
    # fight (296.6 - 337.8 s) was counted as 35 s stuck / wrong way; the runtime watchdog already exempts these holds
    holds, open_holds = collections.defaultdict(list), {}
    open_v2 = {}   # RC173l
    for e in events:
        b, t, et, p = nick(e), e.get('raidTime', 0), e.get('eventType'), e.get('payload') or {}
        if et in ('v2.pit.hold', 'v2.pit.combat'):
            key = (b, et, p.get('reason'))
            if p.get('phase') == 'start':
                open_holds.setdefault(key, t)
            elif p.get('phase') == 'end' and key in open_holds:
                holds[b].append((open_holds.pop(key), t + LV_HOLD_GRACE))
            continue
        if et == 'capabilityPortalQueueWaiting':
            queue[b].append(t)
            ent = p.get('entry')
            if isinstance(ent, dict):
                targets[b].append((t, (ent.get('x', 0), ent.get('z', 0))))
        elif et == 'learningV322TraversalAttemptSummary':
            attempts[b].append((t - (p.get('elapsed') or 0), t))
        elif et in LV_V2_SPAN_OPEN:
            # RC173l: a Core v2 agent works on the bot (queue, trail step, crossing) until its result - raid 20261120-104816
            # counted these spans as stuck while the runtime's own watchdog exempts them
            open_v2.setdefault(b, t)
        elif et in LV_V2_SPAN_CLOSE and b in open_v2:
            t0 = open_v2.pop(b)
            attempts[b].append((t0, min(t + LV_HOLD_GRACE, t0 + LV_V2_SPAN_MAX)))
        elif et == 'cf12BTRouteLeaseCommitted' and isinstance(p.get('target'), str):
            nums = re.findall(r'-?\d+\.?\d*', p['target'])
            if len(nums) == 3:
                targets[b].append((t, (float(nums[0]), float(nums[2]))))
    for (b, _, _), t0 in open_holds.items():
        holds[b].append((t0, float('inf')))
    for b, t0 in open_v2.items():   # RC173l: a span still open at the end of the log
        attempts[b].append((t0, t0 + LV_V2_SPAN_MAX))
    snaps = collections.defaultdict(list)
    for e in events:
        if e.get('eventType') == 'followerSnapshot':
            snaps[nick(e)].append(e)
    episodes = []
    for b, rows in snaps.items():
        qs = sorted(queue.get(b, []))
        tg = sorted(targets.get(b, []), key=lambda x: x[0])
        tts = [x[0] for x in tg]
        samples, prev_leader = [], None
        st = {'since': -1.0, 'soft': -1.0, 'from': -100.0, 'worst': 0.0, 'kind': None, 'healthy': -1.0}

        def close(end):
            if st['since'] >= 0 and st['worst'] >= LV_FINAL:
                episodes.append({'bot': b, 'start': round(st['since'], 1), 'end': round(end, 1),
                                 'seconds': round(st['worst'], 1), 'kind': st['kind']})

        for e in rows:
            t, p = e['raidTime'], e['payload']
            bp, lp = p.get('botPosition') or {}, p.get('leaderPosition') or {}
            bx, bz, lx, lz = bp.get('x', 0), bp.get('z', 0), lp.get('x', 0), lp.get('z', 0)
            lspeed = 0.0 if prev_leader is None else math.hypot(lx - prev_leader[1], lz - prev_leader[2]) / max(0.01, t - prev_leader[0])
            prev_leader = (t, lx, lz)
            strict = p.get('strict') or {}
            d1 = None
            if strict.get('status') != 'PathInvalid':
                for c in (strict.get('corners') or [])[1:]:
                    if math.hypot(c['x'] - bx, c['z'] - bz) >= 0.3:
                        d1 = _lv_dir(bx, bz, c['x'], c['z'])
                        if d1:
                            break
            d1 = d1 or _lv_dir(bx, bz, lx, lz)
            i = bisect.bisect_right(tts, t) - 1
            d2 = _lv_dir(bx, bz, tg[i][1][0], tg[i][1][1]) if i >= 0 and t - tts[i] <= 3.0 else None
            samples.append((t, bx, bz, d1, d2))
            dist = math.dist([bp.get('x', 0), bp.get('y', 0), bp.get('z', 0)], [lp.get('x', 0), lp.get('y', 0), lp.get('z', 0)])
            engage = max(moving_follow + 2, 5) if lspeed >= 1.0 and moving_follow > 0 else 12.5
            goal = engage < dist <= 120
            hard = (not goal) or p.get('combat') or (p.get('activeCommand') or 'None') != 'None' or \
                any(a <= t <= z for a, z in holds.get(b, []))   # RC173c: PIT medical / command / combat holds
            j = bisect.bisect_left(qs, t - 1.2)
            soft = (j < len(qs) and qs[j] <= t + 0.2) or any(a - 0.2 <= t <= z + 0.2 for a, z in attempts.get(b, []))
            win = [x for x in samples if x[0] >= t - LV_WINDOW - 1.01]
            verdict = None
            if len(win) >= 2 and win[-1][0] - win[0][0] >= LV_MIN_COVER:
                prog = 0.0
                for a, c in zip(win, win[1:]):
                    mx, mz = c[1] - a[1], c[2] - a[2]
                    cand = [mx * d[0] + mz * d[1] for d in (a[3], a[4]) if d]
                    prog += max(cand) if cand else 0.0
                verdict = 'wrongDirection' if prog <= LV_WRONG else 'stalled' if prog < LV_STALL else 'healthy'
            if hard:
                close(t)
                st.update(since=-1.0, soft=-1.0, worst=0.0)
                st['from'] = t
                continue
            if verdict is None:
                continue
            if verdict == 'healthy':
                if st['since'] >= 0:
                    if st['healthy'] < 0:
                        st['healthy'] = t
                    if t - st['healthy'] < LV_CLEAR_HOLD:
                        continue
                close(t)
                st.update(since=-1.0, soft=-1.0, worst=0.0, healthy=-1.0)
                continue
            st['healthy'] = -1.0
            if soft:
                if st['soft'] < 0:
                    st['soft'] = max(t - LV_WINDOW, st['from'])
                if t - st['soft'] < LV_SOFT_CAP:
                    st['since'] = -1.0
                    st['from'] = t
                    continue
                if st['since'] < 0:
                    st['since'] = st['soft']
                    st['kind'] = verdict + ':softWaitCap'
            else:
                st['soft'] = -1.0
            if st['since'] < 0:
                st['since'] = max(t - LV_WINDOW, st['from'])
                st['kind'] = verdict
            st['worst'] = max(st['worst'], t - st['since'])
        close(rows[-1]['raidTime'] if rows else 0)
    return episodes


def liveness_section(events, by_type, w, out):
    header = next((e['payload'] for e in events if e.get('eventType') == 'session.header'), None) or {}
    moving_follow = (header.get('options') or {}).get('movingFollowDistance', 5.0)
    try:
        moving_follow = float(moving_follow)
    except (TypeError, ValueError):
        moving_follow = 5.0
    episodes = snapshot_liveness(events, moving_follow)
    out['stuckOver8s'] = {'count': len(episodes), 'episodes': episodes}
    w('## Stuck or wrong direction for more than 8 s (from snapshots)')
    w('KPI target: 0. The bot had a goal (leader moving and beyond moving-follow distance + 2 m, or idle beyond 12.5 m), '
      'was not in combat, a command, a PIT medical / command hold (RC173c), a portal-queue wait or a traversal attempt (soft waits count after 20 s), and made '
      'under 1 m of progress per 4 s toward the leader path or its route-mission entry.')
    if episodes:
        w('')
        w('| bot | start s | end s | unhealthy s | first verdict |')
        w('|---|---:|---:|---:|---|')
        for ep in episodes:
            w('| %s | %.1f | %.1f | %.1f | %s |' % (ep['bot'], ep['start'], ep['end'], ep['seconds'], ep['kind']))
    else:
        w('- none')
    w('')

    wd = [e for e in events if e.get('eventType') == 'v2.watchdog']
    cleared = [e['payload'] for e in events if e.get('eventType') == 'v2.watchdog.cleared']
    if wd or cleared or 'navlink.probe' in by_type:
        w('## Eight-second guarantee (RC164 watchdog)')
        stc = collections.Counter((e['payload'].get('stage'), e['payload'].get('verdict'), e['payload'].get('action')) for e in wd)
        w('| stage | verdict | action | count |')
        w('|---:|---|---|---:|')
        for (stage, verdict, action), n in sorted(stc.items(), key=lambda kv: (kv[0][0] or 0, -kv[1])):
            w('| %s | %s | %s | %d |' % (stage, verdict, action, n))
        if wd:
            w('')
            w('Events:')
            for e in wd[:40]:
                p = e['payload']
                lg = p.get('legacy') or {}
                w('- %.1f s %s stage %s %s after %.1f s, leader %.1f m (%s m/s), path %s, exemption %s/%s -> `%s`; probe %s mission %s recovery %s queue %s' % (
                    e['raidTime'], nick(e), p.get('stage'), p.get('reason'), p.get('unhealthyFor', 0), p.get('leaderDistance', 0),
                    fmt(p.get('leaderSpeed')), p.get('pathStatus'), p.get('exemption'), p.get('exemptionDetail'), p.get('action'),
                    lg.get('hasProbe'), lg.get('missionId'), lg.get('activeRecovery', lg.get('hasRecoveryState')), lg.get('portalWaiting')))
        if cleared:
            secs = [c.get('episodeSeconds', 0) for c in cleared]
            by = collections.Counter(c.get('clearedBy') for c in cleared)
            w('')
            w('Episodes cleared: %d, duration median %s s, max %s s, cleared by %s' % (len(cleared), fmt(pct(secs, 0.5)), fmt(max(secs)), dict(by)))
        out['watchdog'] = {'events': len(wd), 'stage1': sum(1 for e in wd if e['payload'].get('stage') == 1),
                           'stage2': sum(1 for e in wd if e['payload'].get('stage') == 2), 'cleared': len(cleared)}
        w('')

    probe = next((e['payload'] for e in events if e.get('eventType') == 'navlink.probe'), None)
    if probe:
        w('## Private NavMesh link probe (RC164)')
        w('- Outcome: **%s** (%.1f ms)' % (probe.get('outcome'), probe.get('elapsedMs', 0)))
        for k in sorted(k for k in probe if k.startswith('check.')):
            w('- %s: %s' % (k[6:], probe[k]))
        w('- Probe area %s, areas within 40 m %s, agent type ids %s, NavMeshAgent components %s' % (
            probe.get('probeArea'), probe.get('areasWithin40m'), probe.get('agentTypeIds'), probe.get('navMeshAgentComponents')))
        w('- Pair %s, baseline %s %.1f m vs straight %.1f m' % (probe.get('pairKind'), probe.get('baselineStatus'),
                                                               probe.get('baselineLength') or 0, probe.get('straightDistance') or 0))
        for k in ('withLink', 'explicitMaskExcluded', 'prefixStripped', 'afterRemoval'):
            q = probe.get(k) or {}
            if q:
                w('- %s: status %s, corners %s, length %.1f, uses link %s' % (k, q.get('status'), q.get('cornerCount'), q.get('length') or 0, q.get('usesLink')))
        if probe.get('exception'):
            w('- Exception: `%s`' % probe.get('exception'))
        out['navlinkProbe'] = {k: v for k, v in probe.items() if not isinstance(v, (dict, list))}
        w('')

    perf = [e['payload'] for e in events if e.get('eventType') == 'perf.frame']
    gate = [e['payload'] for e in events if e.get('eventType') == 'link.gate.stats']
    if perf or gate:
        w('## Main-thread cost and path queries (RC164)')
        if perf:
            avg = [p.get('avgMs', 0) for p in perf]
            p99 = [p.get('p99Ms', 0) for p in perf]
            mx = [p.get('maxMs', 0) for p in perf]
            bots = max(p.get('bots', 0) for p in perf)
            w('- BotTraversalPlugin.Update: mean of 5 s averages %s ms, worst 5 s average %s ms, worst p99 %s ms, worst frame %s ms (up to %d followers)' % (
                fmt(sum(avg) / len(avg), 3), fmt(max(avg), 3), fmt(max(p99), 3), fmt(max(mx), 2), bots))
            subs = collections.defaultdict(list)
            for p in perf:
                for name, v in (p.get('subsystems') or {}).items():
                    subs[name].append(v.get('avgMs', 0))
            w('- Subsystems (mean ms/frame): ' + ', '.join('%s %s' % (k, fmt(sum(v) / len(v), 4)) for k, v in sorted(subs.items())))
            out['perf'] = {'meanAvgMs': sum(avg) / len(avg), 'worstAvgMs': max(avg), 'worstP99Ms': max(p99), 'worstFrameMs': max(mx)}
        if gate:
            calls = sum(g.get('calculatePathCalls', 0) for g in gate)
            secs = 10.0 * len(gate)
            callers = collections.Counter()
            for g in gate:
                callers.update(g.get('sampledCallers') or {})
            w('- NavMesh.CalculatePath: %d calls in %.0f s (%.1f/s); sampled callers %s' % (
                calls, secs, calls / secs if secs else 0, dict(callers.most_common(10))))
            out['pathQueries'] = {'calls': calls, 'perSecond': calls / secs if secs else 0, 'callers': dict(callers)}
        w('')


def yield_section(events, w, out):
    starts = [e for e in events if e.get('eventType') == 'yield.start']
    ends = [e['payload'] for e in events if e.get('eventType') == 'yield.end']
    nospot = [e['payload'] for e in events if e.get('eventType') == 'yield.noSpot']
    blocked = [e for e in events if e.get('eventType') == 'yield.playerBlocked']
    header = next((e['payload'] for e in events if e.get('eventType') == 'session.header'), None) or {}
    opts = header.get('options') or {}
    if not (starts or ends or nospot or blocked or 'collisionYield' in opts):
        return
    w('## Collision yield (RC165, PassThrough OFF)')
    w('- Setting: %s, distance %s m, pass-through %s' % (opts.get('collisionYield'), opts.get('collisionYieldDistance'), opts.get('passThrough')))
    by_other = collections.Counter('player' if e['payload'].get('other') == 'player' else 'follower' for e in starts)
    sides = collections.Counter(e['payload'].get('side') for e in starts)
    reasons = collections.Counter(e['payload'].get('reason') for e in starts)
    w('- Yields started: %d (to %s), sides %s, triggers %s' % (len(starts), dict(by_other), dict(sides), dict(reasons)))
    if ends:
        er = collections.Counter(str(x.get('endReason')).split(':')[0] for x in ends)
        moved = [x.get('moved', 0) for x in ends]
        secs = [x.get('seconds', 0) for x in ends]
        w('- Ended: %s; moved median %s m, duration median %s s' % (dict(er.most_common(8)), fmt(pct(moved, 0.5)), fmt(pct(secs, 0.5))))
        rests = [e['payload'] for e in events if e.get('eventType') == 'yield.rest']
        if rests:
            w('- Rest after yield (RC166f): %d, median %s s, approach destinations refused %d, BT follow paths toward the player while resting %d, ended %s' % (
                len(rests), fmt(pct([r.get('seconds', 0) for r in rests], 0.5)), sum(r.get('refused', 0) for r in rests),
                sum(r.get('scopedFollowTowardPlayer', 0) for r in rests), dict(collections.Counter(str(r.get('endReason')).split(':')[0] for r in rests).most_common(5))))
        grp = [e['payload'] for e in events if e.get('eventType') == 'yield.group' and 'activeKept' in e['payload']]
        if grp:
            w('- Yields re-planned with the group (RC166f): kept %d, new spot %d, stopped %d' % (
                sum(g.get('activeKept', 0) for g in grp), sum(g.get('activeRegrouped', 0) for g in grp), sum(g.get('activeStopped', 0) for g in grp)))
        waited = [x for x in ends if x.get('waitFrames')]
        if any('waitFrames' in x for x in ends):
            w('- Yields that paused for a body in front (RC166e): %d, gave up and re-planned (bodyAhead) %d' % (
                len(waited), sum(1 for x in ends if x.get('endReason') == 'bodyAhead')))
    paths = [e['payload'].get('pathLength') for e in starts if e['payload'].get('pathLength') is not None]
    if paths:
        w('- NavMesh yield paths (RC165d): median %s m, p90 %s m, max %s m' % (fmt(pct(paths, 0.5)), fmt(pct(paths, 0.9)), fmt(max(paths))))
    if nospot:
        w('- No valid spot: %d, top reason %s' % (len(nospot), dict(collections.Counter(x.get('lastRejection') for x in nospot).most_common(6))))
        total = collections.Counter()
        for x in nospot:
            total.update(x.get('rejected') or {})
        if total:
            w('  - all candidate rejections: %s' % dict(total.most_common(8)))
        planner = collections.Counter(x.get('planner') for x in nospot if 'planner' in x)
        if planner:
            w('  - group planner reason (RC166c): %s; followers with no option at all %d' % (
                dict(planner.most_common(8)), sum(1 for x in nospot if 'options' in x and not x.get('options'))))
    # Oscillation: the same follower steps in opposite world directions within 3 s (RC165b logs carry
    # the world step direction; older RC165 logs fall back to the relative side label).
    flips = 0
    last = {}
    for e in starts:
        b, t, p = nick(e), e['raidTime'], e['payload']
        d = p.get('dir')
        key = (d.get('x', 0), d.get('z', 0)) if isinstance(d, dict) else p.get('side')
        if b in last and t - last[b][0] <= 3.0:
            prev = last[b][1]
            if isinstance(key, tuple) and isinstance(prev, tuple):
                if key[0] * prev[0] + key[1] * prev[1] < -0.5:
                    flips += 1
            elif key in ('left', 'right') and prev in ('left', 'right') and key != prev:
                flips += 1
        last[b] = (t, key)
    w('- Back-and-forth steps within 3 s (target 0): %d' % flips)
    sp = [e['payload'].get('moverDestSpeed') for e in starts if e['payload'].get('moverDestSpeed') is not None]
    if sp:
        w('- Mover target speed at yield start: zero %d of %d (raised to walking speed while yielding since RC165b)' % (sum(1 for x in sp if x <= 0.01), len(sp)))
    moving = sum(1 for e in starts if e['payload'].get('selfMoving'))
    if moving:
        w('- Moving followers that stopped their path to yield to the player (RC165e): %d' % moving)
    close = 0
    snaps = 0
    for e in events:
        if e.get('eventType') != 'followerSnapshot':
            continue
        p = e['payload']
        b, l = p.get('botPosition') or {}, p.get('leaderPosition') or {}
        if not b or not l or abs(b.get('y', 0) - l.get('y', 0)) > 1.5:
            continue
        snaps += 1
        if math.hypot(b.get('x', 0) - l.get('x', 0), b.get('z', 0) - l.get('z', 0)) < 0.6:
            close += 1
    if snaps:
        w('- Snapshots with a follower inside 0.6 m of the player (body overlap; target 0): %d of %d' % (close, snaps))
    contacts = [e['payload'] for e in events if e.get('eventType') == 'yield.contact']
    if contacts:
        by_state = collections.Counter(c.get('followerState') for c in contacts)
        secs = [c.get('seconds', 0) for c in contacts]
        w('- Body contacts with the player (RC165f, >= 0.2 s inside 0.75 m): %d, median %s s, max %s s; follower state %s' % (
            len(contacts), fmt(pct(secs, 0.5)), fmt(max(secs)), dict(by_state.most_common(8))))
        w('  - contacts where the follower never yielded: %d' % sum(1 for c in contacts if not c.get('yieldedDuringContact')))
    pairs = [e['payload'] for e in events if e.get('eventType') == 'yield.contactFollowers']
    if pairs:
        secs = [c.get('seconds', 0) for c in pairs]
        w('- Follower-follower body contacts (RC166b, >= 0.2 s inside 0.65 m): %d, median %s s, max %s s; states %s' % (
            len(pairs), fmt(pct(secs, 0.5)), fmt(max(secs)), dict(collections.Counter(c.get('states') for c in pairs).most_common(6))))
    groups = [e['payload'] for e in events if e.get('eventType') == 'yield.group']
    if groups:
        w('- Group plans (RC166b): %d, movers per plan median %s, teammates moved to make way %d, followers left without a spot %d' % (
            len(groups), fmt(pct([g.get('movers', 0) for g in groups], 0.5)), sum(g.get('madeWay', 0) for g in groups),
            sum(g.get('withoutSpot', 0) for g in groups)))
    long_blocks = [e for e in blocked if e['payload'].get('seconds', 0) >= 1.0]
    w('- Player blocked by a follower for >= 1 s (target 0): %d' % len(long_blocks))
    for e in long_blocks[:15]:
        p = e['payload']
        w('  - %.1f s: %.1f s by %s, yielded %s, blocker state %s' % (e['raidTime'], p.get('seconds', 0), p.get('blocker'),
                                                                     p.get('blockerYielded'), p.get('blockerState')))
    out['yield'] = {'starts': len(starts), 'toPlayer': by_other.get('player', 0), 'noSpot': len(nospot),
                    'flips': flips, 'playerBlockedOver1s': len(long_blocks)}
    w('')


def links_section(events, w, out):
    imp = next((e['payload'] for e in events if e.get('eventType') == 'link.import'), None)
    val = next((e['payload'] for e in events if e.get('eventType') == 'link.validate'), None)
    pub = next((e['payload'] for e in events if e.get('eventType') == 'link.publish'), None)
    if not (imp or val or pub):
        return
    w('## Private NavMesh links (RC166 observation mode)')
    if imp:
        w('- Import: %s read %s, imported %s (skipped: no settled points %s, disabled %s, unknown kind %s)%s' % (
            imp.get('file'), imp.get('read'), imp.get('imported'), imp.get('skippedNoSettledPoints'),
            imp.get('skippedDisabled'), imp.get('skippedUnknownKind'),
            ('; RC169d WalkThrough with a raw end: %s' % imp.get('importedRawEndpoints')) if imp.get('importedRawEndpoints') is not None else '') +
            (('; RC169e Walk -> Drop chains: %s' % imp.get('importedChains')) if imp.get('importedChains') is not None else '') +
            (('; RC169f Walk edges with a learned lane: %s' % imp.get('importedLanes')) if imp.get('importedLanes') is not None else ''))
    if val:
        w('')
        w('| kind | publishable | not publishable (reasons) |')
        w('|---|---:|---|')
        for kind, reasons in sorted((val.get('byKind') or {}).items()):
            ok = reasons.get('ok', 0)
            rest = {k: v for k, v in reasons.items() if k != 'ok'}
            w('| %s | %d | %s |' % (kind, ok, ', '.join('%s %d' % kv for kv in sorted(rest.items(), key=lambda kv: -kv[1])) or '-'))
        w('')
    if pub:
        w('- Published: %s %s, failures %s, gate mask %s, visible to bots: %s' % (
            pub.get('published'), pub.get('byClass'), pub.get('failures'), pub.get('gateMask'), pub.get('visibleToBots')))
    agents = [e['payload'] for e in events if e.get('eventType') == 'navmesh.agents']
    if agents:
        a = agents[0]
        w('- NavMeshAgents: %s (%s), BT areas stripped %d times' % (a.get('count'), ', '.join(a.get('names') or []),
                                                                   sum(x.get('strippedBtAreas', 0) for x in agents)))
    leaks = [e for e in events if e.get('eventType') == 'link.leak']
    revokes = [e['payload'] for e in events if e.get('eventType') == 'link.revoke']
    w('- Leaks (target 0): %d%s' % (len(leaks), ''.join(' | %.1f s %s %s edge %s (%s) -> %s' % (
        e['raidTime'], e['payload'].get('source'), nick(e), e['payload'].get('edgeId'), e['payload'].get('kind'),
        e['payload'].get('action', 'disableAllLinksForRaid')) for e in leaks[:5])))
    w('- Revokes: %s' % (', '.join('%s (%s)' % (r.get('reason'), r.get('revoked')) for r in revokes) or 'none'))
    sums = [e['payload'] for e in events if e.get('eventType') == 'link.shadow.summary']
    if sums:
        samples = sum(s.get('samples', 0) for s in sums)
        base_inc = sum(s.get('baselineIncomplete', 0) for s in sums)
        rescued = sum(s.get('rescuedByLinks', 0) for s in sums)
        shorter = sum(s.get('shorterByLinks', 0) for s in sums)
        worse = sum(s.get('linksMadeItWorse', 0) for s in sums)
        saved = sum(s.get('metresSaved', 0) for s in sums)
        w('- Shadow queries (follower -> player): %d samples; plain NavMesh incomplete %d, of which complete with links %d (%s); '
          'shorter with links %d (%.0f m saved); worse with links %d' % (
              samples, base_inc, rescued, ('%.0f%%' % (100.0 * rescued / base_inc)) if base_inc else '-', shorter, saved, worse))
        out['links'] = {'samples': samples, 'baselineIncomplete': base_inc, 'rescued': rescued, 'shorter': shorter,
                        'worse': worse, 'leaks': len(leaks), 'published': pub.get('published') if pub else None}
    gate = [e['payload'] for e in events if e.get('eventType') == 'link.gate.stats']
    if gate:
        w('- Gate: %d stripped queries, %d BT scoped queries' % (max(g.get('strippedQueries', 0) for g in gate),
                                                                max(g.get('scopedQueries', 0) for g in gate)))
    w('')


def agents_section(events, w, out):
    """RC167 test runs and RC168 Core v2 agents (test bots only)."""
    spawns = [e for e in events if e.get('eventType') == 'test.spawn']
    targets = [e for e in events if e.get('eventType') == 'test.target']
    results = [e for e in events if e.get('eventType') == 'test.result']
    crossings = [e for e in events if e.get('eventType') == 'v2.agent.crossing']
    agent_results = [e for e in events if e.get('eventType') == 'v2.agent.result']
    failures = [e for e in events if e.get('eventType') == 'v2.agent.failure']
    releases = [e for e in events if e.get('eventType') == 'v2.agent.release']
    violations = [e for e in events if e.get('eventType') == 'v2.zeroInput.violation']
    if not (spawns or targets or results or crossings):
        return
    w('## Test bots and Core v2 agents (RC167 / RC168)')
    ok_spawns = [e for e in spawns if e['payload'].get('ok')]
    w('- Spawns: %d ok, %d failed%s' % (len(ok_spawns), len(spawns) - len(ok_spawns), ''.join(
        ' | %s' % e['payload'].get('error') for e in spawns if not e['payload'].get('ok'))[:300]))
    if ok_spawns:
        w('- Spawn details: core point set %d/%d, StandBy off %d/%d, ORBIT agent %d/%d' % (
            sum(1 for e in ok_spawns if (e['payload'].get('corePointId') or -1) >= 0), len(ok_spawns),
            sum(1 for e in ok_spawns if e['payload'].get('standByOff')), len(ok_spawns),
            sum(1 for e in ok_spawns if e['payload'].get('orbitAgent')), len(ok_spawns)))
    hostility = [e['payload'] for e in events if e.get('eventType') == 'test.hostility']
    if hostility:
        t = hostility[-1].get('totals') or {}
        w('- Hostility guard (RC168b): group records purged %s, memory records purged %s, memory adds blocked %s, PIT MakeEnemy blocked %s; last %s' % (
            t.get('groupPurged', 0), t.get('memoryPurged', 0), t.get('memoryAddBlocked', 0), t.get('pitMakeEnemyBlocked', 0),
            hostility[-1].get('last') or '-'))
    jumps = [e['payload'] for e in events if e.get('eventType') == 'test.jump']
    if jumps or any('jumps' in e['payload'] for e in results):
        w('- One-tick jumps > 1 m (RC168d, BotMover snaps): %d%s' % (len(jumps), ''.join(
            ' | %sm dy %s at %ss agent=%s link %sm' % (j.get('jump'), j.get('dy'), j.get('at'), j.get('agentBusy'),
                                                    (j.get('mover') or {}).get('distance')) for j in jumps[:5])))
    stuck = [e['payload'] for e in events if e.get('eventType') == 'test.stuck']
    if stuck or any('unsticks' in e['payload'] for e in results):
        w('- Stuck runs unstuck (RC168f, target 0): %d (teleports %d)%s' % (len(stuck), sum(1 for x in stuck if x.get('action') == 'teleport'), ''.join(
            ' | stage %s %ss still at %s: agent=%s moving=%s owns=%s legacySkip=%s nav=%s link %sm' % (
                x.get('stage'), x.get('stillSeconds'), x.get('body'), (x.get('probe') or {}).get('agent'), (x.get('probe') or {}).get('moving'),
                (x.get('probe') or {}).get('ownsMover'), (x.get('probe') or {}).get('legacySkip'), (x.get('probe') or {}).get('navLinks'),
                ((x.get('probe') or {}).get('mover') or {}).get('distance')) for x in stuck[:4])))
    routes = [e['payload'].get('routeLinks') for e in targets if 'routeLinks' in e['payload']]
    if routes:
        w('- Target routes over Walk links (RC168f): %d/%d %s' % (sum(1 for r in routes if r), len(routes),
                                                               collections.Counter(tuple(r) for r in routes if r).most_common(5)))
    by_mode = collections.defaultdict(lambda: [0, 0])
    errors = collections.defaultdict(int)
    for e in targets:
        p = e['payload']
        by_mode[p.get('mode')][0 if p.get('ok') else 1] += 1
        if not p.get('ok'):
            errors[p.get('error')] += 1
    if targets:
        w('- Targets sent: %s; errors: %s' % (', '.join('%s %d ok / %d failed' % (m, v[0], v[1]) for m, v in sorted(by_mode.items())),
                                            ', '.join('%s %d' % kv for kv in sorted(errors.items(), key=lambda kv: -kv[1])) or 'none'))
    if results:
        w('')
        w('| mode | runs | arrived | timeout | cleared/replaced | median s | links crossed | link failures |')
        w('|---|---:|---:|---:|---:|---:|---:|---:|')
        modes = collections.defaultdict(list)
        for e in results:
            modes[e['payload'].get('mode')].append(e['payload'])
        for m, rs in sorted(modes.items()):
            crossed = sum(1 for r in rs for x in (r.get('edges') or []) if (x.get('outcome') or '') == 'crossed')
            failed = sum(1 for r in rs for x in (r.get('edges') or []) if (x.get('outcome') or '').startswith('failed'))
            secs = sorted(r.get('seconds', 0) for r in rs if r.get('outcome') == 'arrived')
            w('| %s | %d | %d | %d | %d | %s | %d | %d |' % (m, len(rs), sum(1 for r in rs if r.get('outcome') == 'arrived'),
                sum(1 for r in rs if r.get('outcome') == 'timeout'),
                sum(1 for r in rs if r.get('outcome') in ('cleared', 'replaced')),
                fmt(secs[len(secs) // 2], 1) if secs else '-', crossed, failed))
        w('')
    if crossings or agent_results:
        done = [e['payload'] for e in agent_results if e['payload'].get('outcome') == 'crossed']
        lost = [e['payload'] for e in agent_results if e['payload'].get('outcome') == 'failed']
        lat = [d['rejoin']['latency'] for d in done if d.get('rejoin') and d['rejoin'].get('latency', -1) >= 0]
        # RC203: a nearLeader Stop beside a standing player is the hand-back's own result, not a hand-over brake
        intended = rc203_intended_stops(events)
        brakes = sum(1 for d in done if d.get('rejoin') and d['rejoin'].get('brake') and id(d) not in intended)
        attempts = len(done) + len(lost)
        w('- Walk crossings (target >= 20, success >= 95%%): %d crossed, %d failed (detour)%s; first-try %d' % (
            len(done), len(lost), (' = %.0f%% success' % (100.0 * len(done) / attempts)) if attempts else '',
            sum(1 for d in done if d.get('attempts') == 1)))
        w('- Rejoin (p90 <= 0.3 s): p50 %s s, p90 %s s over %d; no mover input within 1 s: %d; handoff brakes (<= 5%%): %d%s' % (
            fmt(pct(lat, 0.5), 3), fmt(pct(lat, 0.9), 3), len(lat), len(done) - len(lat), brakes,
            (' (%.0f%%)' % (100.0 * brakes / len(done))) if done else ''))
        strategies = collections.defaultdict(int)
        for d in done:
            strategies[(d.get('rejoin') or {}).get('strategies')] += 1
        if strategies:
            w('- Resume strategies: %s' % ', '.join('%s %d' % kv for kv in sorted(strategies.items(), key=lambda kv: -kv[1])))
        reasons = collections.defaultdict(int)
        for f in failures:
            reasons['%s->%s' % (f['payload'].get('reason'), f['payload'].get('ladder'))] += 1
        w('- Failures: %s' % (', '.join('%s %d' % kv for kv in sorted(reasons.items(), key=lambda kv: -kv[1])) or 'none'))
        rel = collections.defaultdict(int)
        for r in releases:
            rel[r['payload'].get('reason')] += 1
        w('- Releases without a crossing: %s' % (', '.join('%s %d' % kv for kv in sorted(rel.items(), key=lambda kv: -kv[1])) or 'none'))
        held = [r['payload'] for r in releases if r['payload'].get('held')]
        if held:
            w('- Released while holding the body (target 0 except death): %s' % '; '.join(
                '#%s %s in %s navMesh %s' % (h.get('edgeId'), h.get('reason'), h.get('state'), h.get('navMesh')) for h in held[:6]))
        finishing = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.finishing']
        if finishing:
            w('- Finished after a reset (RC168c): %d (%s)' % (len(finishing), ', '.join(sorted(set(str(f.get('reason')) for f in finishing)))))
        relinked = [d for d in done if (d.get('relink') or {}).get('ok')]
        if any('relink' in d for d in done):
            w('- BotMover relinked at handover (RC168d, target all): %d/%d' % (len(relinked), len(done)))
        snaps = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.snapBack']
        w('- Snap-backs after a handover (RC168d, target 0): %d%s' % (len(snaps), ''.join(
            ' | #%s %sm %s+%ss relinked=%s' % (s.get('edgeId'), s.get('jump'), 'toStaging ' if s.get('towardStaging') else '',
                                               s.get('sinceHandover'), s.get('relinked')) for s in snaps[:4])))
        summaries = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.summary']
        if summaries and ('faults' in summaries[-1]):
            w('- Agent exceptions (RC168d, target 0): host %s, per agent %s' % (summaries[-1].get('faults'), summaries[-1].get('agentFaults')))
        leaks = [e['payload'] for e in events if e.get('eventType') == 'link.leak']
        w('- Link leaks (target 0): %d%s' % (len(leaks), ''.join(' | %s #%s %s' % (l.get('source'), l.get('edgeId'), l.get('role')) for l in leaks[:3])))
        scoped = [l for l in leaks if l.get('action') == 'endTestRun']
        if scoped:
            w('- Leaks bound to a test run (RC168e, links stayed on): %d/%d' % (len(scoped), len(leaks)))
        per_edge = collections.defaultdict(lambda: [0, 0])
        for d in done:
            per_edge[d.get('edgeId')][0] += 1
        for d in lost:
            per_edge[d.get('edgeId')][1] += 1
        w('- Per edge (crossed/failed): %s' % ', '.join('#%s %d/%d' % (k, v[0], v[1]) for k, v in sorted(per_edge.items(), key=lambda kv: str(kv[0]))))
        w('- Zero-input violations (target 0): %d' % len(violations))
        out['agents'] = {'crossed': len(done), 'failed': len(lost), 'rejoinP90': pct(lat, 0.9), 'brakes': brakes,
                         'zeroInputViolations': len(violations)}
    rc169_section(events, w, out)
    rc170_section(events, w, out)
    rc170b_section(events, w, out)
    rc170c_section(events, w, out)
    rc170d_section(events, w, out)
    rc170e_section(events, w, out)
    rc170f_section(events, w, out)
    rc170g_section(events, w, out)
    rc170h_section(events, w, out)
    rc170i_section(events, w, out)
    rc170j_section(events, w, out)
    rc171_section(events, w, out)
    rc171b_section(events, w, out)
    rc171c_section(events, w, out)
    rc171h_section(events, w, out)
    w('')


def rc169_section(events, w, out):
    """RC169: DropDown crossings, the failure arbiter (8 s guarantee) and portal admission (queues)."""
    agent_results = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.result']
    decisions = [e['payload'] for e in events if e.get('eventType') == 'v2.arbiter.decision']
    arbiter = [e['payload'] for e in events if e.get('eventType') == 'v2.arbiter.result']
    queues = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.queue']
    forced = [e['payload'] for e in events if e.get('eventType') == 'test.forceFailure']
    if not (agent_results or decisions or arbiter or queues or forced):
        return
    w('')
    w('### RC169: Drop, failure arbiter, admission')
    by_cls = collections.defaultdict(lambda: collections.Counter())
    for r in agent_results:
        by_cls[r.get('cls') or 'Walk'][r.get('outcome')] += 1
    for cls, c in sorted(by_cls.items()):
        ok = c['crossed'] + c['partial']
        n = ok + c['failed']
        w('- %s crossings (target >= 20 at >= 95%%): %d crossed + %d partial, %d failed%s' % (
            cls, c['crossed'], c['partial'], c['failed'], (' = %.0f%% success' % (100.0 * ok / n)) if n else ''))
    drops = [r.get('drop') for r in agent_results if r.get('cls') == 'Drop' and r.get('drop')]
    if drops:
        w('- Drop falls: median %s m, airborne median %s s' % (fmt(pct([d.get('fall', 0) for d in drops], 0.5)), fmt(pct([d.get('airborne', 0) for d in drops], 0.5))))
    if decisions or arbiter:
        secs = [a.get('seconds', 0) for a in arbiter]
        late = [a for a in arbiter if not a.get('withinGuarantee')]
        w('- Arbiter: %d decisions, %d results; seconds to a result median %s, p90 %s, max %s; late (> 8 s, target 0): %d' % (
            len(decisions), len(arbiter), fmt(pct(secs, 0.5)), fmt(pct(secs, 0.9)), fmt(max(secs) if secs else None), len(late)))
        w('- Arbiter outcomes: %s' % ', '.join('%s %d' % kv for kv in collections.Counter(a.get('outcome') for a in arbiter).most_common(10)))
        w('- Ladders: %s' % ', '.join('%s %d' % kv for kv in collections.Counter(a.get('ladder') for a in arbiter).most_common(8)))
        skipped = collections.Counter()
        for d in decisions:
            for part in (d.get('skipped') or '').split(','):
                if part:
                    skipped[part] += 1
        if skipped:
            w('- Skipped steps: %s' % ', '.join('%s %d' % kv for kv in skipped.most_common(8)))
        no_decision = [a for a in arbiter if not a.get('ladder')]
        if no_decision:
            w('- Results without a logged ladder (target 0): %d' % len(no_decision))
    if forced:
        forced_results = [a for a in arbiter if str((a.get('failure') or {}).get('detail') or '').startswith('forced')]
        w('- Forced failures (target 10, each a result within 8 s): armed %d (%s); results %d, within 8 s %d' % (
            len(forced), ', '.join('%s %d' % kv for kv in collections.Counter(f.get('cause') for f in forced).most_common()),
            len(forced_results), sum(1 for a in forced_results if a.get('withinGuarantee'))))
    summaries = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.summary']
    adm = (summaries[-1].get('admission') if summaries else None) or {}
    if queues or adm:
        w('- Admission (4 bots in a row: wait p90 <= 3 s): queued %d, granted %s, wait p90 %s s over %s, wait stops %s, wait spots %s (refused %s), lines cleared %s, dropped %s' % (
            len(queues), adm.get('granted'), adm.get('waitP90'), adm.get('waitSamples'), adm.get('waitStops'), adm.get('waitSpots'),
            adm.get('waitSpotsRefused'), adm.get('cleared'), adm.get('dropped')))
        w('- Queue reasons: %s' % ', '.join('%s %d' % kv for kv in collections.Counter(q.get('reason') for q in queues).most_common(6)))
        # RC169b: total wait includes the crossings ahead (inherent); the handoff gap is the admission's own delay
        if adm.get('gapP90') is not None:
            w('- RC169b handoff gap (link freed -> next waiting bot admitted, target p90 <= 3 s): p90 %s s over %s; path changes in line %s' % (
                adm.get('gapP90'), adm.get('gapSamples'), adm.get('queuePathChanged')))
    # RC169c: doors in Walk corridors and the look-back guard after a crossing
    door_events = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.door']
    look_backs = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.lookBack']
    last = summaries[-1] if summaries else {}
    doors = last.get('doors') or {}
    if door_events or look_backs or doors or last.get('lookBacks') is not None:
        w('- RC169c doors (Walk): events %s; summary opens %s, locked %s, timeouts %s' % (
            ', '.join('%s %d' % kv for kv in collections.Counter(d.get('action') for d in door_events).most_common(8)) or 'none',
            doors.get('opens'), doors.get('locked'), doors.get('timeouts')))
        for d in door_events[:8]:
            w('  - door #%s %s: state %s, %s m, waited %s s, held %s s, link %s' % (
                d.get('edgeId'), d.get('action'), d.get('state'), d.get('distance'), d.get('waited'), d.get('held'), d.get('fromLink')))
        w('- RC169c look-backs after a crossing (mover heading back over the link, re-pathed): %s (summary %s); re-issued %d' % (
            len(look_backs), last.get('lookBacks'), sum(1 for l in look_backs if l.get('reissued'))))
    # RC169d: per-edge link results and the F12 link key's unusable links
    edge_ev = next((e['payload'] for e in events if e.get('eventType') == 'link.edges'), None)
    if edge_ev:
        es = edge_ev.get('edges') or []
        by_reason = collections.Counter((x.get('kind'), x.get('reason')) for x in es)
        w('- RC169d link.edges: %d edges, published %d (raw end %d); not published: %s' % (
            len(es), sum(1 for x in es if x.get('published')), sum(1 for x in es if x.get('published') and x.get('raw')),
            ', '.join('%s/%s %d' % (k, r, n) for (k, r), n in by_reason.most_common(12) if r != 'published')))
        # RC169e: chain links, and what the validator measured for the rejected ones
        ch = [x for x in es if x.get('chain')]
        if ch:
            w('- RC169e chain links (Walk -> Drop): %s' % ', '.join('#%s %s%s' % (
                x.get('id'), 'published' if x.get('published') else x.get('reason'),
                (' [%s]' % x.get('detail')) if x.get('detail') else '') for x in ch))
        det = [x for x in es if x.get('detail') and not x.get('published') and x.get('native', 0) >= 3]
        if det:
            w('- RC169e not published, walked >= 3 times, with the validator detail: %s' % '; '.join('#%s %s %s [%s]' % (
                x.get('id'), x.get('kind'), x.get('reason'), x.get('detail')) for x in det[:10]))
    hints = [e['payload'] for e in events if e.get('eventType') == 'test.linkHint']
    for h in hints:
        if h.get('unused'):
            w('- F12 link key, unusable near the %s: %s' % (h.get('from', 'body'), ', '.join('#%s %s %s m %s%s%s' % (
                u.get('id'), u.get('kind'), u.get('distance'), u.get('reason'), (' [%s]' % u.get('detail')) if u.get('detail') else '',
                ' (raw)' if u.get('raw') else '') for u in h['unused'])))
        elif h.get('from'):
            w('- F12 link key from the %s at %s: no unusable link within 15 m' % (h.get('from'), h.get('at')))
    # RC169e: Walk failure trace and how walks completed
    walk_fail = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.failure' and (e['payload'] or {}).get('walk')]
    for f in walk_fail[:12]:
        t = f['walk']
        hit = t.get('hit') or {}
        ln = t.get('lane') or {}
        w('- RC169e walk failure #%s %s at %s/%s m: lateral %s (max %s), slides %s (left %s, right %s), outward refused %s, head-on %s, exit-side path %s, last hit %s %s%s' % (
            f.get('edgeId'), f.get('reason'), f.get('along'), f.get('corridor'), t.get('lateral'), t.get('maxLateral'), t.get('slides'),
            t.get('left'), t.get('right'), t.get('outwardRefused'), t.get('headOn'), t.get('exitSidePath'), hit.get('collider'), hit.get('point'),
            ('; RC169f lane %s points, stopped on segment %s, gates passed %s, next gate %s, entry pending %s' % (
                ln.get('points'), ln.get('segment'), ln.get('gatesPassed'), ln.get('nextGate'), ln.get('entryPending'))) if ln else ''))
    # RC169f: takeovers on a learned lane
    lane_cross = [(e['payload'] or {}) for e in events if e.get('eventType') == 'v2.agent.crossing' and (e['payload'] or {}).get('lane')]
    if lane_cross:
        shaped = [c for c in lane_cross if (c['lane'].get('learned') or 0) > 2]
        gated = [c for c in lane_cross if c['lane'].get('entryGate')]
        dist = [c['lane'].get('entryDistance') for c in lane_cross if c['lane'].get('entryDistance') is not None]
        w('- RC169f Walk takeovers: %d, on a learned lane %d, walked to the lane start first %d; distance to the lane start at takeover median %s m, max %s m' % (
            len(lane_cross), len(shaped), len(gated), fmt(pct(dist, 0.5)), fmt(max(dist) if dist else None)))
        blocked = collections.Counter((c.get('edgeId'), c['lane'].get('blockedSegment'), c['lane'].get('blocker')) for c in lane_cross
                                      if (c['lane'].get('blockedSegment') if c['lane'].get('blockedSegment') is not None else -1) >= 0)
        if blocked:
            w('- RC169f lane check (sweep at the takeover; diagnostic): %s' % ', '.join(
                '#%s segment %s blocked by %s x%d' % (k[0], k[1], k[2], n) for k, n in blocked.most_common(8)))
        else:
            w('- RC169f lane check (sweep at the takeover; diagnostic): no lane segment blocked by solid geometry')
    completions = collections.Counter((e['payload'] or {}).get('completion') for e in events
                                      if e.get('eventType') == 'v2.agent.result' and (e['payload'] or {}).get('outcome') == 'crossed' and (e['payload'] or {}).get('cls') in (None, 'Walk'))   # RC170: Walk only
    if completions:
        w('- RC169e Walk crossings by completion: %s' % ', '.join('%s %d' % (k or 'unrecorded', n) for k, n in completions.most_common()))
    # RC169e: legacy portal-queue enrolment with the same-chain step before the queued one
    enrol = [e['payload'] for e in events if e.get('eventType') == 'capabilityLocalMissionRegistered' and (e['payload'] or {}).get('source') == 'portalQueueEnrollment']
    if enrol:
        pre = [x for x in enrol if (x.get('prefixEdge') or -1) >= 0]
        w('- RC169e queue enrolments: %d, with the same-chain step first %d (%s)' % (
            len(enrol), len(pre), ', '.join('#%s then #%s' % (x.get('prefixEdge'), x.get('queuedEdge')) for x in pre[:6])))
    # RC169g: wait spots (arrival route first, every spot reachable without a detour) and the NavMesh routes Queue /
    # Approach walk; a Queue / Approach failure names its target and route
    spots = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.waitSpot']
    adms = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.admitted']
    rc169g = {}
    if any('source' in x or 'route' in x for x in spots) or any('route' in x for x in adms) or 'routesNavMesh' in adm:
        src = collections.Counter(x.get('source') or ('refused' if x.get('refused') and not x.get('spot') else 'unrecorded') for x in spots)
        routed = [x for x in spots + adms if x.get('route')]
        nav = sum(1 for x in routed if x['route'].get('navMesh'))
        w('- RC169g wait spots: %s (summary: arrival %s, axis %s, refused as a detour or without a path %s); Queue / Approach routes along NavMesh corners %d of %d (summary: %s NavMesh, %s straight)' % (
            ', '.join('%s %d' % kv for kv in src.most_common()) or 'none', adm.get('waitSpotsArrival'), adm.get('waitSpotsAxis'),
            adm.get('waitSpotsUnreachable'), nav, len(routed), adm.get('routesNavMesh'), adm.get('routesStraight')))
        rc169g = {'waitSpotSources': dict(src), 'routes': len(routed), 'routesNavMesh': nav}
    appr = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.failure' and (e['payload'] or {}).get('approach')]
    for f in appr[:8]:
        a = f['approach']
        rt = a.get('route') or {}
        ws = a.get('waitSpot') or {}
        w('- RC169g %s failure #%s %s: going to %s, %s m from staging (best %s m left), wait spot %s (%s), route NavMesh %s, %s corners, next %s, %s m left' % (
            f.get('state'), f.get('edgeId'), f.get('reason'), a.get('target'), a.get('toStaging'), a.get('best'),
            ('(%s, %s)' % (ws.get('x'), ws.get('z'))) if ws else '-', a.get('waitSource'), rt.get('navMesh'), rt.get('corners'), rt.get('next'), rt.get('left')))
    if appr:
        rc169g['approachFailureTraces'] = len(appr)
    out['rc169g'] = rc169g
    out['rc169'] = {
        'byClass': {k: dict(v) for k, v in by_cls.items()},
        'arbiterDecisions': len(decisions), 'arbiterResults': len(arbiter),
        'arbiterLate': sum(1 for a in arbiter if not a.get('withinGuarantee')),
        'forcedArmed': len(forced), 'queued': len(queues), 'waitP90': adm.get('waitP90'),
        'gapP90': adm.get('gapP90'), 'gapSamples': adm.get('gapSamples'),
        'doorEvents': len(door_events), 'lookBacks': len(look_backs),
        'walkFailureTraces': len(walk_fail), 'walkCompletions': dict(completions),
        'queueEnrolments': len(enrol), 'queueEnrolmentsWithPrefix': sum(1 for x in enrol if (x.get('prefixEdge') or -1) >= 0),
    }


def rc170_section(events, w, out):
    """RC170: Vault / Climb crossings (VaultClimbExecutor, one native injection each) and the Walk precision gait."""
    vaults = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.vault']
    results = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.result']
    vres = [r for r in results if r.get('cls') == 'VaultClimb']
    vfail = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.failure' and (e['payload'] or {}).get('vault')]
    vcross = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.crossing' and (e['payload'] or {}).get('vault')]
    gaits = [r for r in results if r.get('gait')]
    summaries = [e['payload'] for e in events if e.get('eventType') == 'v2.agent.summary']
    last = summaries[-1] if summaries else {}
    if not (vaults or vres or vfail or vcross or gaits or 'vaults' in last):
        return
    w('')
    w('### RC170: Vault / Climb, Walk precision gait')
    res = {}
    if vcross or vres or vaults or 'vaults' in last:
        c = collections.Counter(r.get('outcome') for r in vres)
        ok = c['crossed'] + c['partial']
        n = ok + c['failed']
        w('- Vault/Climb crossings (G1: >= 3 per link at >= 90%%): takeovers %d, %d crossed + %d partial, %d failed%s; summary vaults %s, climbs %s, injections %s (faults %s), no state %s, entry failures %s' % (
            len(vcross), c['crossed'], c['partial'], c['failed'], (' = %.0f%% success' % (100.0 * ok / n)) if n else '',
            last.get('vaults'), last.get('climbs'), last.get('vaultInjections'), last.get('vaultInjectionFaults'), last.get('vaultNoState'), last.get('vaultEntryFailures')))
        per = collections.defaultdict(collections.Counter)
        for r in vres:
            per[r.get('edgeId')][r.get('outcome')] += 1
        if per:
            w('- Vault/Climb per link: %s' % ', '.join('#%s %d/%d' % (k, v['crossed'] + v['partial'], v['crossed'] + v['partial'] + v['failed'])
                                                     for k, v in sorted(per.items(), key=lambda kv: str(kv[0]))))
        starts = collections.Counter(((x.get('vault') or {}).get('strategy'), (x.get('vault') or {}).get('phase')) for x in vcross)
        if starts:
            w('- Takeovers by strategy / first phase: %s' % ', '.join('%s %s %d' % (k[0], k[1], n2) for k, n2 in starts.most_common()))
        mism = [x for x in vcross if ((x.get('vault') or {}).get('obstacle') or {}).get('matches') is False]
        if mism:
            w('- Obstacle check (log only) did not match the recorded obstacle: %s' % ', '.join('#%s %s vs %s' % (
                x.get('edgeId'), x['vault']['obstacle'].get('hit'), x['vault']['obstacle'].get('recorded')) for x in mism[:8]))
        for v in vaults[:16]:
            en = v.get('entry') or {}
            w('  - inject #%s %s ok %s%s: %s m (fwd %s, lat %s / tol %s), heading %s deg, state %s, sprinting %s, speed %s, gain %s, corrections %s, blocks %s' % (
                v.get('edgeId'), v.get('strategy'), v.get('ok'), (' (%s)' % v.get('error')) if v.get('error') else '',
                en.get('distance'), en.get('forward'), en.get('lateral'), en.get('lateralTolerance'), en.get('heading'), en.get('state'),
                en.get('sprinting'), en.get('speed'), en.get('gain'), v.get('corrections'), v.get('blocks')))
        states = collections.Counter(en.get('state') for en in ((v.get('entry') or {}) for v in vaults))
        if states:
            w('- Body state at the injection (legacy: Vault needs Run/Sprint, Climb not Sprint): %s' % ', '.join('%s %d' % kv for kv in states.most_common()))
        by_phase = collections.Counter(((f.get('vault') or {}).get('phase'), f.get('reason')) for f in vfail)
        if by_phase:
            w('- Vault/Climb failures by phase / reason: %s' % ', '.join('%s %s %d' % (k[0], k[1], n2) for k, n2 in by_phase.most_common(10)))
        for f in vfail[:10]:
            t = f['vault']
            w('  - failure #%s %s: %s phase %s, injected %s, saw state %s (%s, %s s), entry block %s, blocks %s, fwd %s lat %s heading %s, land fwd %s, to settle %s%s' % (
                f.get('edgeId'), f.get('reason'), t.get('strategy'), t.get('phase'), t.get('injected'), t.get('sawState'), t.get('state'),
                t.get('stateSeconds'), t.get('entryBlock'), t.get('blocks'), t.get('forward'), t.get('lateral'), t.get('heading'),
                t.get('landForward'), t.get('toSettle'), (' inject error %s' % t.get('injectError')) if t.get('injectError') else ''))
        comp = collections.Counter((r.get('vault') or {}).get('completion') or r.get('completion') for r in vres if r.get('outcome') == 'crossed')
        if comp:
            w('- Vault/Climb crossings by completion: %s' % ', '.join('%s %d' % (k or 'unrecorded', n2) for k, n2 in comp.most_common()))
        res.update({'takeovers': len(vcross), 'byOutcome': dict(c), 'injections': len(vaults),
                    'injectOk': sum(1 for v in vaults if v.get('ok')), 'failuresByPhase': {'%s/%s' % k: n2 for k, n2 in by_phase.items()},
                    'perLink': {str(k): dict(v) for k, v in per.items()}, 'entryStates': dict(states)})
    if gaits:
        prec = [g['gait'] for g in gaits if (g['gait'].get('precisionSeconds') or 0) > 0]
        spr = [g for g in gaits if g['gait'].get('sprintAtTakeover')]
        w('- Walk precision gait (legacy WalkThrough: side > 0.22 m, heading dot < 0.94 or a turn within braking distance -> walk <= 0.65): %d of %d Walk results used it (median %s s), sprint released %d; sprinting at takeover %d (outcomes %s)' % (
            len(prec), len(gaits), fmt(pct([p.get('precisionSeconds') for p in prec], 0.5)), sum(1 for g in gaits if g['gait'].get('sprintReleased')),
            len(spr), ', '.join('%s %d' % kv for kv in collections.Counter(g.get('outcome') for g in spr).most_common()) or '-'))
        res.update({'walkGaitResults': len(gaits), 'walkPrecision': len(prec), 'walkSprintAtTakeover': len(spr),
                    'walkPrecisionReleases': last.get('walkPrecisionReleases'), 'sprintReleases': last.get('sprintReleases')})
    out['rc170'] = res


def rc170b_section(events, w, out):
    """RC170b: Adaptive Bot Culling. A culled bot has no brain, mover, steering or animator; test bots and bots in a
    traversal are exempt. Shows what was installed and how often ABC tried to cull a bot that was kept running."""
    spawns = [e['payload'] or {} for e in events if e.get('eventType') == 'test.spawn' and (e['payload'] or {}).get('ok')]
    stuck = [e['payload'] or {} for e in events if e.get('eventType') == 'test.stuck']
    results = [e['payload'] or {} for e in events if e.get('eventType') == 'test.result']
    vfail = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.failure' and (e['payload'] or {}).get('vault')]
    has = [s for s in spawns if 'cullingExemption' in s]
    if not has and not any('culling' in ((s.get('probe') or {})) for s in stuck) and not any('culling' in r for r in results):
        return
    w('')
    w('### RC170b: Adaptive Bot Culling exemption, late guards')
    last = has[-1] if has else {}
    ce = last.get('cullingExemption')
    w('- At the last spawn: ABC exemption %s; ABPS despawn guard %s; ORBIT exclusion %s' % (
        'not installed (ABC absent)' if ce is None else ('installed, %s method(s), overrides ai %s / cull %s / visible %s (agent %s)' % (
            ce.get('methods'), ce.get('ai'), ce.get('cull'), ce.get('visible'), ce.get('agent')) if ce.get('installed') else 'NOT installed'),
        last.get('abpsDespawnGuard'), last.get('orbitExclusion')))
    culled = [r for r in results if (r.get('culling') or {}).get('ai')]
    w('- Test runs ABC tried to cull (kept running): %d of %d; stuck events with ABC overrides: %d of %d' % (
        len(culled), len(results), sum(1 for s in stuck if ((s.get('probe') or {}).get('culling') or {}).get('ai')), len(stuck)))
    vc = [f for f in vfail if ((f['vault'].get('culling') or {}).get('ai'))]
    if vfail:
        w('- Vault/Climb failures on a bot ABC tried to cull: %d of %d' % (len(vc), len(vfail)))
    out['rc170b'] = {'exemption': ce, 'abpsDespawnGuard': last.get('abpsDespawnGuard'), 'orbitExclusion': last.get('orbitExclusion'),
                     'runsCulled': len(culled), 'runs': len(results), 'vaultFailuresCulled': len(vc)}


def rc170c_section(events, w, out):
    """RC170c: body facing (direct turns), Climb dismount, takeovers deferred behind a wall, the sweep's plan-first
    placement (one teleport per attempt) and ORBIT Ghost Mode sleep blocked for test bots / followers / agents."""
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = summaries[-1] if summaries else {}
    vres = [e['payload'] or {} for e in events if e.get('eventType') in ('v2.agent.result', 'v2.agent.failure') and (e['payload'] or {}).get('vault')]
    traced = [r for r in vres if 'facing' in (r.get('vault') or {})]
    attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt']
    done = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.done']
    spawns = [e['payload'] or {} for e in events if e.get('eventType') == 'test.spawn' and 'orbitSleep' in (e['payload'] or {})]
    snaps = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.snapBack']
    if not (traced or 'takeoversDeferredBlocked' in last or any('teleported' in a for a in attempts) or spawns):
        return
    w('')
    w('### RC170c: facing, Climb dismount, entry line, sweep placement, ORBIT sleep')
    res = {}
    if traced or 'bodyTurns' in last:
        turned = [r for r in traced if ((r['vault'].get('facing') or {}).get('turnFrames') or 0) > 0]
        errs = [x for x in ((r['vault'].get('facing') or {}).get('maxError') for r in traced) if x is not None]
        w('- Body turns (target: every Vault/Climb lines up by turning, not by luck): %d of %d traced Vault/Climb runs turned the body (max error median %s deg, p90 %s deg); summary turns %s frames, %s deg' % (
            len(turned), len(traced), fmt(pct(errs, 0.5)), fmt(pct(errs, 0.9)), last.get('bodyTurns'), last.get('bodyTurnDegrees')))
        res.update({'traced': len(traced), 'turned': len(turned), 'maxErrorP90': pct(errs, 0.9), 'bodyTurns': last.get('bodyTurns')})
    climbs = [r for r in vres if (r.get('vault') or {}).get('strategy') == 'Climb']
    if climbs:
        dis = [r for r in climbs if r['vault'].get('dismounted')]
        land_fail = [r for r in climbs if r.get('reason') == 'landingInvalid']
        w('- Climb dismounts (walked off the top to the settle point; target: landingInvalid 0): %d of %d Climb results (summary %s); landingInvalid %d' % (
            len(dis), len(climbs), last.get('climbDismounts'), len(land_fail)))
        res.update({'climbs': len(climbs), 'dismounted': len(dis), 'landingInvalid': len(land_fail)})
    if 'takeoversDeferredBlocked' in last:
        w('- Takeovers deferred: no free NavMesh line from the body to the staging point (a wall or fence between): %s' % last.get('takeoversDeferredBlocked'))
        res['takeoversDeferredBlocked'] = last.get('takeoversDeferredBlocked')
    if attempts:
        tagged = [a for a in attempts if 'teleported' in a]
        tel = sum(1 for a in tagged if a.get('teleported'))
        unr = collections.Counter(a.get('reason') for a in attempts if a.get('outcome') == 'Unrouted')
        w('- Sweep attempts: %d (%d with a placement teleport); unrouted by reason: %s' % (
            len(attempts), tel, ', '.join('%s %d' % kv for kv in unr.most_common()) or 'none'))
        if done:
            d = done[-1]
            w('- Sweep plan: %s route queries, %s teleports for %s attempts (target: teleports <= attempts)' % (d.get('planQueries'), d.get('planTeleports'), d.get('attempts')))
            res.update({'planQueries': d.get('planQueries'), 'planTeleports': d.get('planTeleports')})
        res.update({'sweepAttempts': len(attempts), 'sweepTeleports': tel, 'unrouted': dict(unr)})
    if snaps or 'snapBacks' in last:
        w('- Snap-backs after a crossing (sweep placements no longer counted): %d events, summary %s' % (len(snaps), last.get('snapBacks')))
        res['snapBacks'] = len(snaps)
    orb = last.get('orbitSleep') if 'orbitSleep' in last else (spawns[-1].get('orbitSleep') if spawns else None)
    if 'orbitSleep' in last or spawns:
        if orb is None:
            w('- ORBIT Ghost Mode sleep guard: ORBIT absent (no-op)')
        else:
            a = orb.get('awakeNow') or {}
            w('- ORBIT Ghost Mode sleep blocked: %s blocks, %s releases, %s refusals, %s errors; kept awake now test %s / follower %s / agent %s' % (
                orb.get('blocks'), orb.get('releases'), orb.get('refusals'), orb.get('errors'), a.get('test'), a.get('follower'), a.get('agent')))
        res['orbitSleep'] = orb
    out['rc170c'] = res


def rc170d_section(events, w, out):
    """RC170d: idle sweep attempts the agent never took (BotMover snapped across), run ends deferred while the agent
    crosses, routes behind the link, the closer start points, and doors on Vault / Climb links."""
    attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt']
    done = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.done']
    targets = [e['payload'] or {} for e in events if e.get('eventType') == 'test.target']
    doors = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.door']
    crossings = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.crossing' and (e['payload'] or {}).get('cls') == 'VaultClimb']
    vres = [e['payload'] or {} for e in events if e.get('eventType') in ('v2.agent.result', 'v2.agent.failure') and (e['payload'] or {}).get('vault')]
    tagged = any('runEndDeferred' in a for a in attempts) or any('force' in t for t in targets) or any('door' in (c.get('vault') or {}) for c in crossings)
    if not tagged:
        return
    w('')
    w('### RC170d: sweep re-path and run ends, closer start points, doors on Vault / Climb links')
    res = {}
    if attempts:
        idle_lnu = [a for a in attempts if a.get('outcome') == 'LinkNotUsed' and not str(a.get('agent') or '').startswith(('Execute', 'Exit', 'Rejoin', 'Approach', 'Queue', 'Tracking', 'Recover'))]
        busy_lnu = [a for a in attempts if a.get('outcome') == 'LinkNotUsed' and a not in idle_lnu]
        deferred = [a for a in attempts if a.get('runEndDeferred')]
        behind = [a for a in attempts if a.get('reason') == 'issuedRouteBehindLink']
        near = [a for a in attempts if a.get('teleported') and (a.get('startCandidate') or 0) >= 7]
        forced = sum(1 for t in targets if t.get('force'))
        w('- LinkNotUsed with the agent idle (BotMover snapped across; target 0): %d; while the agent held a link: %d' % (len(idle_lnu), len(busy_lnu)))
        w('- Run ends deferred until the agent finished the link: %d attempts (%s)' % (
            len(deferred), ', '.join('#%s a%s %s' % (a.get('edgeId'), a.get('attempt'), a.get('outcome')) for a in deferred[:8]) or 'none'))
        w('- Forced targets (new path every attempt): %d of %d test.target; issued routes with the link already behind the mover: %d' % (forced, len(targets), len(behind)))
        w('- Placements from the closer start points (2 / 1.2 m back): %d' % len(near))
        res.update({'idleLinkNotUsed': len(idle_lnu), 'busyLinkNotUsed': len(busy_lnu), 'runEndsDeferred': len(deferred), 'forcedTargets': forced,
                    'routesBehindLink': len(behind), 'nearStarts': len(near)})
        if done:
            d = done[-1]
            if 'runEndsDeferred' in d:
                w('- Sweep done: run ends deferred %s, resolved by the agent note %s, routes behind the link %s' % (
                    d.get('runEndsDeferred'), d.get('runEndsDeferredResolved'), d.get('routesBehindLink')))
    if crossings or doors:
        with_door = [c for c in crossings if (c.get('vault') or {}).get('door')]
        states = collections.Counter(((c['vault'].get('door') or {}).get('state')) for c in with_door)
        vdoors = [d for d in doors if d.get('cls') == 'VaultClimb']
        acts = collections.Counter(d.get('action') for d in vdoors)
        after = collections.Counter(((r['vault'].get('doorAfter') or {}).get('state')) for r in vres if (r.get('vault') or {}).get('doorAfter'))
        held = [r['vault'].get('doorHeld') for r in vres if (r.get('vault') or {}).get('doorHeld')]
        w('- Vault/Climb takeovers with a door on the travel line: %d of %d (states %s)' % (
            len(with_door), len(crossings), ', '.join('%s %d' % kv for kv in states.most_common()) or 'none'))
        w('- Vault/Climb door actions: %s; door state after the crossing: %s; held at a door %d runs (max %s s)' % (
            ', '.join('%s %d' % kv for kv in acts.most_common()) or 'none', ', '.join('%s %d' % kv for kv in after.most_common()) or 'none',
            len(held), fmt(max(held) if held else None)))
        res.update({'vaultDoorTakeovers': len(with_door), 'vaultDoorActions': dict(acts), 'doorAfter': dict(after)})
    out['rc170d'] = res


def rc170e_section(events, w, out):
    """RC170e: learning hygiene (quarantined records, duplicates of one crossing, Core v2 outcome ledger) and doors kept
    open (LastOpenByBotTime stamps), closing leaves waited for, open gates found by their door link, interaction state."""
    hyg = [e['payload'] or {} for e in events if e.get('eventType') == 'link.hygiene']
    ledger = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.ledger']
    doors = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.door']
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt']
    tagged = hyg or ledger or any('interactState' in d for d in doors)
    if not tagged:
        return
    w('')
    w('### RC170e: learning hygiene, outcome ledger, doors kept open')
    res = {}
    imp = next((h for h in hyg if h.get('phase') == 'import'), None)
    dd = next((h for h in hyg if h.get('phase') == 'dedupe'), None)
    if imp:
        w('- Import: %s edges, skill evidence %s (%s records), ledger %s entries (%s of this release %s); quarantined %s: %s' % (
            imp.get('edges'), 'found' if imp.get('evidenceFound') else 'missing', imp.get('evidenceRecords'), imp.get('ledgerEntries'),
            imp.get('ledgerCurrent'), imp.get('release'), imp.get('quarantined'),
            ', '.join('%s %s' % kv for kv in sorted((imp.get('reasons') or {}).items())) or 'none'))
        for r in (imp.get('records') or [])[:24]:
            w('  - #%s %s %s (player %s, obstacle %s, evidence %s, v2 %s)' % (
                r.get('id'), r.get('kind'), r.get('reason'), r.get('pv'), r.get('obstacle'), r.get('evidence'), r.get('v2')))
        res.update({'quarantined': imp.get('quarantined'), 'reasons': imp.get('reasons'), 'evidenceFound': imp.get('evidenceFound'),
                    'learningFilesWritten': imp.get('learningFilesWritten')})
    if dd:
        w('- Duplicates of one Vault / Climb crossing (not published): %s - %s' % (
            dd.get('duplicates'), ', '.join('#%s->#%s' % (r.get('id'), r.get('of')) for r in (dd.get('records') or [])) or 'none'))
        res['duplicates'] = dd.get('duplicates')
    if ledger:
        acts = collections.Counter(l.get('action') for l in ledger)
        last = ledger[-1]
        w('- Outcome ledger (Data/CoreV2/<map>.v2outcomes.json): %s; last: %s entries, %s notes this raid' % (
            ', '.join('%s %d' % kv for kv in acts.most_common()), last.get('entries'), last.get('notes')))
        res['ledger'] = dict(acts)
    if summaries:
        s_ = summaries[-1]
        dr = s_.get('doors') or {}
        if 'keptOpen' in dr:
            w('- Doors: opens %s, kept open (stamps) %s, closing leaves waited for %s, faced first %s (turn timeouts %s), interaction state seen %s, open gates found by door link %s' % (
                dr.get('opens'), dr.get('keptOpen'), dr.get('closingWaits'), dr.get('faced'), dr.get('faceTimeouts'), dr.get('interactStates'), dr.get('linkFallbacks')))
            res['doors'] = dr
        if 'ledgerForcedSkipped' in s_:
            w('- Test-forced crossings kept out of the ledger: %s' % s_.get('ledgerForcedSkipped'))
    opened = [d for d in doors if d.get('action') == 'opened' and 'interactState' in d]
    if opened:
        seen = sum(1 for d in opened if d.get('interactState'))
        st = collections.Counter(d.get('stateAtOpen') for d in opened)
        w('- Door opened events: %d, EFT interaction state (DoorInteraction / Open) reached in %d; player state at the request: %s' % (
            len(opened), seen, ', '.join('%s %d' % kv for kv in st.most_common()) or 'none'))
        res['openedInteractState'] = [seen, len(opened)]
    closing = [d for d in doors if d.get('action') == 'closing']
    if closing:
        w('- Closing leaves met: %s' % ', '.join('#%s %s swing %s' % (d.get('edgeId'), d.get('door'), d.get('swing')) for d in closing[:10]))
    if attempts:
        oc = collections.Counter(a.get('outcome') for a in attempts)
        w('- Sweep attempts by outcome: %s' % ', '.join('%s %d' % kv for kv in oc.most_common()))
        res['sweepOutcomes'] = dict(oc)
    out['rc170e'] = res


def rc170f_section(events, w, out):
    """RC170f: the sweep holds the parallel Vault / Climb neighbours of the link under test (unrouted attempts should
    be gone), a landing window that ran out on rubble settles from where the body stands, filtered records in the hint."""
    attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt']
    dones = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.done']
    results = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.result']
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    hints = [e['payload'] or {} for e in events if e.get('eventType') == 'test.linkHint']
    landings = [(r.get('edgeId'), (r.get('vault') or {}).get('landing')) for r in results if isinstance((r.get('vault') or {}).get('landing'), dict)]
    tagged = any('held' in a for a in attempts) or landings or any('attemptsWithHolds' in d for d in dones)
    if not tagged:
        return
    w('')
    w('### RC170f: sweep holds same-crossing neighbours, landing on rubble, filtered records in the hint')
    res = {}
    held = [a for a in attempts if a.get('held')]
    if attempts:
        un = [a for a in attempts if a.get('outcome') == 'Unrouted']
        w('- Sweep attempts %d, with neighbours held %d (links held per attempt: max %s); unrouted %d (%s)' % (
            len(attempts), len(held), max([len(a.get('held') or []) for a in attempts] or [0]), len(un),
            ', '.join('%s %d' % kv for kv in collections.Counter(a.get('reason') for a in un).most_common()) or 'none'))
        for a in un[:12]:
            w('  - #%s attempt %s %s route %s held %s' % (a.get('edgeId'), a.get('attempt'), a.get('reason'), a.get('route'), a.get('held')))
        res.update({'attempts': len(attempts), 'withHolds': len(held), 'unrouted': len(un)})
    for d in dones:
        if 'attemptsWithHolds' in d:
            w('- Sweep %s: %s pass / %s fail / %s unverified of %s; holds in %s attempts (%s links), failed re-adds %s (target 0)' % (
                d.get('reason'), d.get('pass'), d.get('fail'), d.get('unverified'), d.get('links'), d.get('attemptsWithHolds'), d.get('heldTotal'), d.get('holdReaddFailures')))
            res['holdReaddFailures'] = d.get('holdReaddFailures')
    if landings:
        uns = [(eid, l) for eid, l in landings if l.get('unsteady')]
        fr = [l.get('frames') or 0 for _, l in landings]
        gr = [(l.get('grounded') or 0) / float(l.get('frames')) for _, l in landings if l.get('frames')]
        w('- Vault / Climb landings %d: settled after the window ran out (unsteady) %d %s; landing frames median %s, grounded share median %s' % (
            len(landings), len(uns), '(' + ', '.join('#%s maxVy %s' % (eid, l.get('maxVy')) for eid, l in uns[:10]) + ')' if uns else '',
            sorted(fr)[len(fr) // 2] if fr else '-', round(sorted(gr)[len(gr) // 2], 2) if gr else '-'))
        res['landingsUnsteady'] = len(uns)
    li = [r for r in results if r.get('cls') == 'VaultClimb' and (r.get('vault') or {}).get('phase') == 'Landing' and r.get('outcome') != 'crossed']
    if li:
        w('- Vault / Climb ended in the landing phase (target 0): %s' % ', '.join('#%s %s' % (r.get('edgeId'), r.get('outcome')) for r in li[:10]))
    res['endedInLanding'] = len(li)
    if summaries and 'landingsUnsteady' in summaries[-1]:
        res['summaryLandingsUnsteady'] = summaries[-1].get('landingsUnsteady')
    filt = sum(1 for h in hints for u in (h.get('unused') or []) if u.get('filtered'))
    if hints:
        w('- Link hints %d; filtered (learning hygiene) records named as such %d' % (len(hints), filt))
    out['rc170f'] = res


def rc170g_section(events, w, out):
    """RC170g: link numbers kept from raid to raid (Data/CoreV2/{map}.linkids.json), the link hint lists every class,
    the sweep says why an asked number is not swept."""
    ids = [e['payload'] or {} for e in events if e.get('eventType') == 'link.ids']
    hints = [e['payload'] or {} for e in events if e.get('eventType') == 'test.linkHint']
    tagged_hints = [h for h in hints if any('sweepable' in l for l in (h.get('links') or []))]
    if not ids and not tagged_hints:
        return
    w('')
    w('### RC170g: link numbers kept from raid to raid, link hint lists every class')
    res = {}
    for i in ids:
        if i.get('action') == 'assigned':
            w('- Link numbers (%s): registry %s, %s known keys; kept %s, new %s, no stable key %s, repeated key %s; numbers that differ from the file order %s; highest %s; written %s%s' % (
                i.get('map'), 'found' if i.get('found') else 'created', i.get('known'), i.get('kept'), i.get('added'), i.get('unkeyed'), i.get('repeated'),
                i.get('moved'), i.get('highest'), i.get('written'), (' error ' + str(i.get('error'))) if i.get('error') else ''))
            res.update({'found': i.get('found'), 'kept': i.get('kept'), 'added': i.get('added'), 'moved': i.get('moved'), 'writeError': i.get('error')})
        else:
            w('- Link numbers: %s (%s), this raid in file order' % (i.get('action'), i.get('error')))
            res['readFailed'] = True
    if tagged_hints:
        kinds = collections.Counter(l.get('kind') for h in tagged_hints for l in (h.get('links') or []))
        w('- Link hints %d listing %s' % (len(tagged_hints), ', '.join('%s %d' % kv for kv in kinds.most_common())))
        res['hintKinds'] = dict(kinds)
    out['rc170g'] = res


def rc170h_section(events, w, out):
    """RC170h: the sweep placement stops BotMover's last path and checks the body did not drift before the target is
    sent (re-placed once, else unrouted placementDrifted), the Drop twin of a Vault / Climb is held, and the door
    interaction starts from a standing body with BotMover paused (interaction trace per door event)."""
    attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt']
    dones = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.done']
    doors = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.door']
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    tagged_a = [a for a in attempts if 'drift' in a]
    tagged_d = [d for d in doors if 'interaction' in d]
    if not tagged_a and not tagged_d and not any('placeStops' in d for d in dones):
        return
    w('')
    w('### RC170h: sweep placement drift, Drop twin held, door interaction from a standing body')
    res = {}
    if tagged_a:
        dr = sorted(float(a.get('drift') or 0) for a in tagged_a if a.get('teleported'))
        over = [a for a in tagged_a if float(a.get('drift') or 0) > 0.75]
        retried = [a for a in tagged_a if (a.get('placeRetries') or 0) > 0]
        pd = [a for a in tagged_a if a.get('reason') == 'placementDrifted']
        w('- Placed attempts %d: drift at target time median %s m, p90 %s, max %s (limit 0.75); re-placed %d; ended placementDrifted %d (target 0)' % (
            len(dr), dr[len(dr) // 2] if dr else '-', dr[int(len(dr) * 0.9)] if dr else '-', dr[-1] if dr else '-', len(retried), len(pd)))
        for a in (pd + [a for a in over if a not in pd])[:10]:
            w('  - #%s attempt %s drift %s retries %s outcome %s %s' % (a.get('edgeId'), a.get('attempt'), a.get('drift'), a.get('placeRetries'), a.get('outcome'), a.get('reason') or ''))
        res.update({'placed': len(dr), 'driftMedian': dr[len(dr) // 2] if dr else None, 'driftMax': dr[-1] if dr else None,
                    'replaced': len(retried), 'placementDrifted': len(pd)})
        by_edge = collections.defaultdict(list)
        for a in tagged_a:
            by_edge[a.get('edgeId')].append(a)
        zero = sorted(str(k) for k, v in by_edge.items() if v and not any(x.get('outcome') in ('Crossed', 'Partial') for x in v))
        if zero:
            w('- Links swept with no crossed / partial attempt: %s' % ', '.join('#' + z for z in zero[:20]))
        res['linksWithoutCrossing'] = len(zero)
    for d in dones:
        if 'placeStops' in d:
            w('- Sweep %s: path stops after placement %s, drifted %s, re-placed %s' % (d.get('reason'), d.get('placeStops'), d.get('placeDrifted'), d.get('placeRetries')))
            res.update({'placeStops': d.get('placeStops'), 'placeDrifted': d.get('placeDrifted'), 'placeRetries': d.get('placeRetries')})
    if tagged_d:
        req = [d for d in tagged_d if d.get('interaction')]
        w('- Door events with an interaction %d (of %d)' % (len(req), len(tagged_d)))
        for d in req[:12]:
            i = d.get('interaction') or {}
            w('  - #%s %s state %s: stood after %s s, speed at request %s m/s; trace %s; frames %s, with input %s, BotMover moving %s' % (
                d.get('edgeId'), d.get('action'), d.get('state'), i.get('stillWaited'), i.get('speedAtOpen'), i.get('trace') or '-',
                i.get('frames'), i.get('inputFrames'), i.get('moverMovingFrames')))
        mv = [d for d in req if ((d.get('interaction') or {}).get('moverMovingFrames') or 0) > 0]
        res.update({'doorInteractions': len(req), 'doorMoverMoving': len(mv)})
    if summaries:
        dr_ = summaries[-1].get('doors') or {}
        if 'stillWaits' in dr_:
            w('- Summary doors: opens %s, waited to stand %s, BotMover pauses %s' % (dr_.get('opens'), dr_.get('stillWaits'), dr_.get('moverPauses')))
            res.update({'stillWaits': dr_.get('stillWaits'), 'moverPauses': dr_.get('moverPauses')})
    out['rc170h'] = res


def rc170i_section(events, w, out):
    """RC170i: door hands. EFT plays the hands in DoorInteractState's LayHand (SetInteractInHands), which does nothing
    while sprinting or while the weapon animator is not idling; LayHand then opens the door by its 1.6 s fallback.
    Per interaction: the gate at the request and in LayHand, the hand progress, when the leaf moved, re-armed."""
    doors = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.door']
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    tagged = [d for d in doors if 'handMax' in (d.get('interaction') or {}) and d.get('action') == 'opened']
    if not tagged and not (summaries and 'handRearms' in (summaries[-1].get('doors') or {})):
        return
    w('')
    w('### RC170i: door hands (EFT hand gate, hand progress, LayHand fallback)')
    res = {}
    verdicts = collections.Counter()
    for d in tagged[:15]:
        i = d.get('interaction') or {}
        v = _door_hand_verdict(i)
        verdicts[v] += 1
        w('- #%s: %s; gate at request sprint %s idle %s (waited %s s); LayHand at %s s sprint %s idle %s; hand max %s from %s s; leaf moved at %s s; sprint frames %s; re-armed %s' % (
            d.get('edgeId'), v, i.get('sprintAtOpen'), i.get('weaponIdleAtOpen'), i.get('handsWaited'), i.get('layHandAt'), i.get('sprintAtLayHand'),
            i.get('weaponIdleAtLayHand'), i.get('handMax'), i.get('handStartAt'), i.get('swingAt'), i.get('sprintFrames'), i.get('rearmed')))
    for d in tagged[15:]:
        verdicts[_door_hand_verdict(d.get('interaction') or {})] += 1
    if tagged:
        w('- Door interactions %d: %s' % (len(tagged), ', '.join('%s %d' % kv for kv in verdicts.most_common())))
    res.update({'interactions': len(tagged), 'handsMoved': verdicts['hands moved'] + verdicts['hands moved (taken directly)'],
                'handsTakenDirectly': verdicts['hands moved (taken directly)'] + verdicts[_DIRECT_NO_PROGRESS],
                'noHands': verdicts['no hands (LayHand fallback)'],
                'simplified': verdicts['simplified skeleton (no hand progress)'],
                'rearmed': sum(1 for d in tagged if (d.get('interaction') or {}).get('rearmed'))})
    if summaries:
        dr = summaries[-1].get('doors') or {}
        if 'handRearms' in dr:
            w('- Summary doors: waited for the hand gate %s, LayHand re-armed %s, sprint turned back on during an interaction %s' % (
                dr.get('handsWaits'), dr.get('handRearms'), dr.get('sprintKeptOff')))
            res.update({'handsWaits': dr.get('handsWaits'), 'handRearms': dr.get('handRearms'), 'sprintKeptOff': dr.get('sprintKeptOff')})
    out['rc170i'] = res


_DIRECT_NO_PROGRESS = 'hands taken directly (bot animator reports no hand progress)'


def _door_hand_verdict(i):
    """RC171: the door-hand verdict of one interaction. A bot's hands animator (UnityAnimatorWrapper) reports no hand
    progress, so after RC170j's direct hand steps (forced) the hand max stays 0 while the hands do move (the user saw
    them in raid 20261115-224138); that is not the LayHand fallback."""
    hand = float(i.get('handMax') or 0)
    if i.get('simplified'):
        return 'simplified skeleton (no hand progress)'
    if hand > 0.5:
        return 'hands moved (taken directly)' if i.get('forced') else 'hands moved'
    if i.get('forced') and not i.get('forceError'):
        return _DIRECT_NO_PROGRESS
    return 'no hands (LayHand fallback)'


def rc170j_section(events, w, out):
    """RC170j: the weapon animator state EFT's idle check reads (hands animator layer 1) at the request, in LayHand and
    its changes, and EFT's hand steps taken directly when only that check fails (forced), with the hand progress after."""
    doors = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.door']
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    tagged = [d for d in doors if 'weaponAtLayHand' in (d.get('interaction') or {}) and d.get('action') == 'opened']
    if not tagged and not (summaries and 'handForces' in (summaries[-1].get('doors') or {})):
        return
    w('')
    w('### RC170j: weapon state at the door, hand steps taken directly')
    res = {}
    states = collections.Counter()
    forced = moved_after = 0
    for d in tagged:
        i = d.get('interaction') or {}
        states[i.get('weaponAtLayHand') or '-'] += 1
        if i.get('forced'):
            forced += 1
            if float(i.get('handMax') or 0) > 0.5:
                moved_after += 1
    for d in tagged[:12]:
        i = d.get('interaction') or {}
        w('- #%s anim %s: weapon at request `%s`; in LayHand `%s`; forced %s%s; hand max %s from %s s; leaf moved at %s s' % (
            d.get('edgeId'), i.get('animationId'), i.get('weaponAtOpen'), i.get('weaponAtLayHand'), i.get('forced'),
            (' (error ' + str(i.get('forceError')) + ')') if i.get('forceError') else '', i.get('handMax'), i.get('handStartAt'), i.get('swingAt')))
        if i.get('weaponTrace'):
            w('  - weapon states: %s' % i.get('weaponTrace'))
    if tagged:
        w('- Weapon state in LayHand: %s' % ', '.join('`%s` %d' % kv for kv in states.most_common(6)))
        w('- Hands taken directly %d, hand moved after it %d (target: all)' % (forced, moved_after))
    res.update({'interactions': len(tagged), 'forced': forced, 'handMovedAfterForce': moved_after, 'weaponStates': dict(states.most_common(6))})
    if summaries:
        dr = summaries[-1].get('doors') or {}
        if 'handForces' in dr:
            w('- Summary doors: hands taken directly %s, faults %s' % (dr.get('handForces'), dr.get('handForceFaults')))
            res.update({'handForces': dr.get('handForces'), 'handForceFaults': dr.get('handForceFaults')})
    out['rc170j'] = res


def rc171_section(events, w, out):
    """RC171: the Jump executor - takeoffs (v2.agent.jump), crossings and failures per link (G1), where a failed
    jump stopped (phase, the takeoff rule that blocked it, landing), and the summary's jumps."""
    def is_jump(p):
        return (p.get('cls') == 'Jump') or (p.get('kind') == 'Jump')
    takeoffs = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.jump']
    cross = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.crossing' and is_jump(e['payload'] or {})]
    results = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.result' and is_jump(e['payload'] or {})]
    fails = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.failure' and is_jump(e['payload'] or {})]
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('jumps') or {}) if summaries else {}
    if not (takeoffs or cross or results or fails or last):
        return
    w('')
    w('### RC171: Jump executor')
    res = {}
    per = collections.defaultdict(lambda: {'takeovers': 0, 'crossed': 0, 'partial': 0, 'failed': 0})
    for c in cross:
        per[c.get('edgeId')]['takeovers'] += 1
    for r in results:
        o = r.get('outcome')
        if o in ('crossed', 'partial', 'failed'):
            per[r.get('edgeId')][o] += 1
    crossed = sum(v['crossed'] for v in per.values())
    partial = sum(v['partial'] for v in per.values())
    failed_results = sum(v['failed'] for v in per.values())
    attempted = sum(1 for f in fails if f.get('failure') == 'Attempted')
    no_attempt = sum(1 for f in fails if f.get('failure') == 'NoAttempt')
    ok_takeoffs = [t for t in takeoffs if t.get('ok')]
    w('- Jump takeovers %d, takeoffs %d (refused %d), crossed %d + partial %d, failures %d (attempted %d, no takeoff %d), links given up %d' % (
        len(cross), len(ok_takeoffs), len(takeoffs) - len(ok_takeoffs), crossed, partial, len(fails), attempted, no_attempt, failed_results))
    tried = crossed + partial + attempted
    if tried:
        w('- Success of attempted jumps: %d / %d = %.0f%% (target >= 90%%, >= 15 jumps)' % (crossed + partial, tried, 100.0 * (crossed + partial) / tried))
    for eid in sorted(per, key=lambda k: (k is None, k if isinstance(k, int) else 0)):
        v = per[eid]
        w('  - #%s: takeovers %d, crossed %d, partial %d, given up %d' % (eid, v['takeovers'], v['crossed'], v['partial'], v['failed']))
    for t in takeoffs[:12]:
        s = t.get('takeoff') or {}
        w('- takeoff #%s %s: ok %s%s; forward %s lateral %s (lead %s), facing %s heading %s, speed %s m/s in %s (demonstrated %s), corrections %s' % (
            t.get('edgeId'), t.get('gait'), t.get('ok'), (' refused ' + str(t.get('refused'))) if t.get('refused') else '',
            s.get('forward'), s.get('lateral'), s.get('lead'), s.get('facing'), s.get('heading'), s.get('speed'), s.get('state'),
            (t.get('demonstrated') or {}).get('speed'), t.get('corrections')))
    reasons = collections.Counter(f.get('reason') for f in fails)
    if reasons:
        w('- Failure reasons: %s' % ', '.join('`%s` %d' % kv for kv in reasons.most_common(8)))
    blocks = collections.Counter()
    for f in fails:
        j = f.get('jump') or {}
        for k, n in (j.get('blocks') or {}).items():
            blocks[k] += n
        w('  - #%s %s (%s): phase %s, takeoff block `%s`, corrections %s, air %s s, max height %s, landed %s of %s m forward, drop %s, to settle %s' % (
            f.get('edgeId'), f.get('reason'), f.get('failure'), j.get('phase'), j.get('takeoffBlock'), j.get('corrections'), j.get('air'),
            j.get('maxHeight'), j.get('landForward'), j.get('span'), j.get('landDrop'), j.get('toSettle')))
    if blocks:
        w('- Takeoff rules that held the body (frames): %s' % ', '.join('`%s` %d' % kv for kv in blocks.most_common(8)))
    airs = [float((r.get('jump') or {}).get('air') or 0) for r in results if r.get('outcome') == 'crossed' and r.get('jump')]
    if airs:
        airs.sort()
        w('- Crossed jumps: air time median %.2f s (max %.2f), state latency %s' % (airs[len(airs) // 2], airs[-1],
            ', '.join(str((r.get('jump') or {}).get('stateLatency')) for r in results if r.get('outcome') == 'crossed')[:120]))
    if last:
        w('- Summary jumps: %s' % ', '.join('%s %s' % kv for kv in last.items()))
    res.update({'takeovers': len(cross), 'takeoffs': len(ok_takeoffs), 'crossed': crossed, 'partial': partial, 'failures': len(fails),
                'attempted': attempted, 'noAttempt': no_attempt, 'reasons': dict(reasons.most_common(8)),
                'perLink': {str(k): v for k, v in per.items()}, 'summary': last})
    out['rc171'] = res


def rc171i_section(events, w, out):
    """RC171i: the legacy follower's crouch held by the pose guard (v2.follower.pose held / restored, refusals by writer),
    crouch acquisition with the guard, and Climb commitments aliased to this raid's candidate crossing."""
    fp = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.follower.pose']
    acq = [e['payload'] or {} for e in events if e.get('eventType') == 'capabilityCrouchPostureAcquisition']
    alias = [e['payload'] or {} for e in events if e.get('eventType') == 'capabilityCommitmentEpisodeAliased']
    blocked = [e['payload'] or {} for e in events if e.get('eventType') == 'capabilityAutomaticProbeAdmissionBlocked']
    if not (fp or acq or alias or blocked):
        return
    w('')
    w('### RC171i: legacy follower crouch (pose guard) and Climb commitment alias')
    held = [p for p in fp if p.get('phase') == 'held']
    restored = [p for p in fp if p.get('phase') == 'restored']
    sources = collections.Counter()
    for p in restored:
        for k, n in (p.get('refusedBy') or {}).items():
            sources[k] += n
    w('- Follower crouch holds %d, restored %d (alive %d); reasons %s' % (len(held), len(restored), sum(1 for p in restored if p.get('alive')),
        ', '.join('`%s` %d' % kv for kv in collections.Counter(p.get('reason') for p in restored).most_common(6)) or 'none'))
    if restored:
        secs = sorted(float(p.get('seconds') or 0) for p in restored)
        refusals = sum(int(p.get('refusals') or 0) for p in restored)
        w('- Hold length median %.2f s, max %.2f s; guard refusals %d; restored to %s' % (
            secs[len(secs) // 2], secs[-1], refusals, ', '.join('%s %d' % kv for kv in collections.Counter(p.get('restoredTo') for p in restored).most_common(4))))
    if sources:
        w('- **Other pose writers refused** (the RC171h raid\'s unknown writer): %s' % ', '.join('`%s` %d' % kv for kv in sources.most_common(8)))
    if acq:
        guarded = [p for p in acq if p.get('poseGuarded')]
        standing = [p for p in acq if (p.get('actualPose') or 0) > 0.95]
        w('- Crouch acquisition waits %d (guarded %d); at PoseLevel > 0.95: %d (guarded %d)' % (
            len(acq), len(guarded), len(standing), sum(1 for p in standing if p.get('poseGuarded'))))
    if alias:
        w('- Climb commitments aliased to this raid\'s crossing: %d (%s)' % (len(alias),
            ', '.join('%s %d' % kv for kv in collections.Counter(p.get('via') for p in alias).most_common())))
        for p in alias[:8]:
            w('  - edge #%s <- episode %s (edge #%s, %s), age %s s, entry gap %s m, exit gap %s m' % (
                p.get('edge'), p.get('episode'), p.get('episodeEdge'), p.get('via'), p.get('age'), p.get('entryGap'), p.get('exitGap')))
    reasons = collections.Counter(p.get('message') for p in blocked)
    if reasons:
        w('- Probe admissions still blocked: %s (RC171h raid: automaticProbeRequiresRecordedCommitment 43)' % ', '.join('`%s` %d' % kv for kv in reasons.most_common(6)))
    out['rc171i'] = {'followerHolds': len(held), 'followerRestored': len(restored), 'refusedBy': dict(sources),
                     'acquisitionWaits': len(acq), 'aliased': len(alias), 'blocked': dict(reasons)}


def rc172a_section(events, w, out, window=120.0):
    """RC172a: trail-first following (docs/CoreV2-RC172-DesignReview_zh-TW.md 4.1). Per demonstration of the player
    (playerTraversalEpisodeRegistered): did a legacy follower take it (learningV322TraversalAttemptStarted / Summary of
    the same legacy edge within 120 s) and did a Core v2 trail follower (v2.trail.cross / result of the episode; a skip
    walks the plain NavMesh instead), and how long after the demonstration. Then the acceptance numbers: v2 follow rate
    within 10 points of legacy, per edge >= 3 attempts success >= 90 %, lag median within 1 s of legacy, chain gap p90
    <= 0.2 s, test.stuck 0."""
    raw_demos = [(e.get('raidTime') or 0.0, e.get('payload') or {}) for e in events if e.get('eventType') == 'playerTraversalEpisodeRegistered']
    # RC172a2: the recorder registers one passage many times (raid 20261117-104951: 22 WalkThroughs of the van's rear in 1.2 s);
    # one demonstration per legacy edge within 5 s; the merged episodes count for it
    demos, last_at, merged = [], {}, 0
    # only demonstrations while a FollowPlayer run was on (before it no Core v2 follower could follow)
    follow_from = min([e.get('raidTime') or 0.0 for e in events if e.get('eventType') == 'test.target'
                       and (e.get('payload') or {}).get('mode') == 'FollowPlayer'] or [0.0])
    before = sum(1 for t0, _ in raw_demos if t0 < follow_from)
    raw_demos = [(t0, d) for t0, d in raw_demos if t0 >= follow_from]
    for t0, d in raw_demos:
        edge = d.get('edgeId')
        if edge and edge in last_at and t0 - last_at[edge][0] < 5.0:
            last_at[edge][1].setdefault('_also', []).append(d.get('episodeId'))
            merged += 1
            continue
        d = dict(d)
        demos.append((t0, d))
        if edge:
            last_at[edge] = (t0, d)
    trail = [e for e in events if str(e.get('eventType') or '').startswith('v2.trail.') or e.get('eventType') == 'v2.agent.trail']
    if not trail:
        return
    res = {}
    w('')
    w('### RC172a: trail-first following (follow rate per demonstration)')
    starts = [(e.get('raidTime') or 0.0, nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'learningV322TraversalAttemptStarted']
    summaries = [(e.get('raidTime') or 0.0, nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'learningV322TraversalAttemptSummary']
    def of(t):
        return [(e.get('raidTime') or 0.0, nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == t]
    crosses, results, skips, chases = of('v2.trail.cross'), of('v2.trail.result'), of('v2.trail.skip'), of('v2.trail.chase')
    rows = []
    leg_lags, v2_lags = [], []
    leg_followed = v2_followed = v2_skipped = 0
    for t0, d in demos:
        ep, edge = d.get('episodeId'), d.get('edgeId')
        eps = set([ep] + list(d.get('_also') or []))
        leg = [(t, n, p) for t, n, p in starts if edge and p.get('edgeId') == edge and t0 <= t <= t0 + window]
        leg_ok = [(t, n, p) for t, n, p in summaries if edge and p.get('edgeId') == edge and t0 <= t <= t0 + window and p.get('success')]
        v2c = [(t, n, p) for t, n, p in crosses if p.get('episode') in eps]
        v2ok = [(t, n, p) for t, n, p in results if p.get('episode') in eps and p.get('outcome') == 'crossed']
        v2s = [(t, n, p) for t, n, p in skips if p.get('episode') in eps]
        if leg:
            leg_lags.append(min(t for t, _, _ in leg) - t0)
        if leg_ok:
            leg_followed += 1
        if v2c:
            v2_lags.append(min(t for t, _, _ in v2c) - t0)
        if v2ok:
            v2_followed += 1
        elif v2s:
            v2_skipped += 1
        rows.append((t0, ep, edge, d.get('kind'), len(leg), len(leg_ok), len(v2c), len(v2ok), len(v2s),
                     (min(t for t, _, _ in leg) - t0) if leg else None, (min(t for t, _, _ in v2c) - t0) if v2c else None))
    n = len(demos)
    def rate(k):
        return 100.0 * k / n if n else 0.0
    def med(v):
        v = sorted(v)
        return v[len(v) // 2] if v else None
    v2_rate = rate(v2_followed + v2_skipped)
    w('- Demonstrations %d after the first FollowPlayer run (%d before it not counted; %d recorder duplicates of the same legacy edge within 5 s merged): legacy followed %d (%.0f %%), Core v2 crossed %d + skipped on the plain NavMesh %d (%.0f %%)%s' % (
        n, before, merged, leg_followed, rate(leg_followed), v2_followed, v2_skipped, v2_rate,
        ('; **v2 more than 10 points below legacy**' if n and v2_rate < rate(leg_followed) - 10 else '')))
    lm, vm = med(leg_lags), med(v2_lags)
    w('- Demonstration -> start lag median: legacy %s s (n %d), v2 %s s (n %d)%s' % (
        fmt(lm), len(leg_lags), fmt(vm), len(v2_lags), ('; **v2 more than 1 s slower**' if lm is not None and vm is not None and vm > lm + 1.0 else '')))
    for r in rows[:30]:
        w('  - %.1f s episode %s (legacy edge #%s %s): legacy %d start / %d ok%s; v2 %d cross / %d ok / %d skip%s' % (
            r[0], r[1], r[2], r[3], r[4], r[5], (' after %.1f s' % r[9]) if r[9] is not None else '', r[6], r[7], r[8], (' after %.1f s' % r[10]) if r[10] is not None else ''))
    # results per v2 edge (published link or temporary edge of the trail)
    per = collections.defaultdict(lambda: [0, 0])
    by_source = collections.Counter()
    for t, nk, p in results:
        if p.get('outcome') == 'abandoned':
            continue
        key = '%s #%s' % (p.get('source'), p.get('edgeId'))
        per[key][0] += 1
        if p.get('outcome') == 'crossed':
            per[key][1] += 1
        by_source[(p.get('source'), p.get('outcome'))] += 1
    weak = ['%s %d/%d' % (k, v[1], v[0]) for k, v in sorted(per.items()) if v[0] >= 3 and v[1] < 0.9 * v[0]]
    w('- v2 trail results: %s; edges >= 3 attempts below 90 %%: %s' % (
        ', '.join('%s %s %d' % (s_, o, c) for (s_, o), c in sorted(by_source.items(), key=lambda kv: str(kv[0]))) or 'none', ', '.join(weak) or 'none'))
    fails = collections.Counter(p.get('reason') for _, _, p in results if p.get('outcome') != 'crossed')
    if fails:
        w('- Not crossed: %s' % ', '.join('`%s` %d' % kv for kv in fails.most_common(8)))
    if chases:
        w('- Chased (owed step unusable, links visible): %d (%s)' % (len(chases), ', '.join('`%s` %d' % kv for kv in collections.Counter(p.get('reason') for _, _, p in chases).most_common(6))))
    refused = collections.Counter((e.get('payload') or {}).get('reason') for e in events if e.get('eventType') == 'v2.trail.refused')
    if refused:
        w('- Temporary edges refused: %s' % ', '.join('`%s` %d' % kv for kv in refused.most_common(8)))
    built = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.edge']
    if built:
        w('- Temporary edges built: %d (%s)' % (len(built), ', '.join('%s %d' % kv for kv in collections.Counter('%s%s' % (p.get('cls'), ' crouch' if p.get('crouch') else '') for p in built).most_common(6))))
    chain = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.chain']
    gaps = [float(p.get('chainGap')) for p in (e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.result') if p.get('chained') and p.get('chainGap') is not None]
    gp = pct(gaps, 0.9) if gaps else None
    w('- Chains: %s; handoff gap p90 %s s (n %d)%s' % (
        ', '.join('%s %d' % kv for kv in collections.Counter(p.get('step') for p in chain).most_common()) or 'none', fmt(gp, 3), len(gaps),
        '; **over 0.2 s**' if gp is not None and gp > 0.2 else ''))
    # RC172a2: stand-in targets, chains started from their head, standing Climb starts
    stand_in = sum(1 for e in events if e.get('eventType') == 'v2.trail.decision' and (e.get('payload') or {}).get('standIn'))
    heads = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.trail.cross' and (e.get('payload') or {}).get('headOf')]
    starts = [((e.get('payload') or {}).get('vault') or {}).get('start') or {} for e in events
              if e.get('eventType') in ('v2.agent.result', 'v2.agent.failure') and ((e.get('payload') or {}).get('vault') or {}).get('start')]
    standing = [x for x in starts if x.get('standing')]
    short_lead = [x for x in starts if not x.get('standing') and (x.get('leadIn') or 1.2) < 1.2]
    w('- RC172a2: stand-in decisions %d; crosses from the chain head %d (%s); Vault/Climb starts standing %d (turn max %s s), short lead-in %d' % (
        stand_in, len(heads), ', '.join('ep%s for ep%s' % (p.get('episode'), p.get('headOf')) for p in heads[:6]) or 'none',
        len(standing), fmt(max([x.get('turnSeconds') or 0 for x in standing]) if standing else None), len(short_lead)))
    res.update({'standInDecisions': stand_in, 'chainHeads': len(heads), 'standingStarts': len(standing), 'shortLeadIns': len(short_lead), 'mergedDemos': merged})
    # RC172a3: futile demonstrations retired, route crossings credited, class-cooling chases, mover stops after staging
    futile = collections.Counter((e.get('payload') or {}).get('reason') for e in events if e.get('eventType') == 'v2.trail.futile')
    credits = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.trail.routeCrossed']
    cooling = sum(1 for _, _, p in chases if p.get('reason') == 'classCooling')
    mover_stops = 0
    for e in events:
        if e.get('eventType') == 'test.result':
            fol = (e.get('payload') or {}).get('follow') or {}
            mover_stops = max(mover_stops, int(fol.get('moverStops') or 0))
    w('- RC172a3: futile demonstrations retired %d (%s); route crossings credited %d (%s); classCooling chases %d%s; follow mover stops %d' % (
        sum(futile.values()), ', '.join('%s %d' % kv for kv in futile.most_common()) or 'none',
        len(credits), ', '.join('ep%s via #%s' % (p.get('episode'), p.get('edgeId')) for p in credits[:6]) or 'none',
        cooling, ' **(a trail lane or edge should not cool a class)**' if cooling else '', mover_stops))
    res.update({'futileRetired': sum(futile.values()), 'routeCredits': len(credits), 'classCoolingChases': cooling, 'followMoverStops': mover_stops})
    stuck = sum(1 for e in events if e.get('eventType') == 'test.stuck')
    decisions = collections.Counter((e.get('payload') or {}).get('action') for e in events if e.get('eventType') == 'v2.trail.decision')
    w('- Decisions %s; test bot unsticks %d%s' % (', '.join('%s %d' % kv for kv in decisions.most_common()) or 'none', stuck, ' **(acceptance: 0)**' if stuck else ''))
    last = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.trail.summary'), None)
    if last:
        w('- Last summary: crosses %s, results %s, chain %s' % (last.get('crosses'), last.get('results'), last.get('chain')))
    res.update({'demonstrations': n, 'legacyFollowed': leg_followed, 'v2Crossed': v2_followed, 'v2Skipped': v2_skipped,
                'legacyRate': round(rate(leg_followed), 1), 'v2Rate': round(v2_rate, 1),
                'legacyLagMedian': lm, 'v2LagMedian': vm, 'perEdge': {k: v for k, v in per.items()}, 'weakEdges': weak,
                'notCrossed': dict(fails), 'refused': dict(refused), 'chainGapP90': gp, 'chainGaps': len(gaps), 'testStuck': stuck,
                'decisions': dict(decisions), 'summary': last})
    out['rc172a'] = res


def rc172b_section(events, w, out):
    """RC172b: PIT followers switched to Core v2 (docs/CoreV2-RC172-DesignReview_zh-TW.md 4.2). Owners per follower
    (v2.owner), ownership conflicts, BT routes and PIT paths refused while they held, holds by reason (combat, a PIT command,
    healing) with no new BT route inside a hold, and per core: trail / legacy crossings, the eight-second guarantee's kicks
    and teleports, and how often a follower stood still while the player walked (followerSnapshot)."""
    owners = {}
    mode = None
    for e in events:
        if e.get('eventType') == 'v2.owner':
            p = e.get('payload') or {}
            owners[_bot_id(e)] = p.get('owner')
            mode = p.get('mode')
    inferred = False
    if not owners:
        # RC172b2: RC172b lost the owner events of followers registered before the log opened (raids 20261117-144955 /
        # -150620 had none). Core v2's followers are the ones its driver began; every other follower is the legacy core's.
        for e in events:
            if e.get('eventType') == 'v2.pit.begin':
                owners[_bot_id(e)] = 'coreV2'
                mode = (e.get('payload') or {}).get('mode') or mode
        if not owners:
            return
        for e in events:
            if e.get('eventType') == 'followerSnapshot' and _bot_id(e) and _bot_id(e) not in owners:
                owners[_bot_id(e)] = 'legacy'
        inferred = True
    res = {'ownersInferred': inferred}
    w('')
    w('## RC172b PIT followers on Core v2')
    names = {}
    for e in events:
        b = e.get('bot')
        if isinstance(b, dict) and b.get('profileId'):
            names[b['profileId']] = b.get('nickname')
    conflicts = [e for e in events if e.get('eventType') == 'v2.owner.conflict']
    for e in conflicts:
        owners[_bot_id(e)] = 'legacy(handedBack)'
    w('- Mode %s; owners%s: %s; conflicts %d%s' % (mode, ' (inferred: no v2.owner in this log)' if inferred else '',
      ', '.join('%s %s' % (names.get(k, k[:6]), v) for k, v in owners.items()),
      len(conflicts), ' **(acceptance: 0)**' if conflicts else ''))
    v2ids = {k for k, v in owners.items() if v == 'coreV2'}
    # BT routes and holds
    routes = [e for e in events if e.get('eventType') == 'v2.pit.route']
    releases = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.pit.release']
    holds = collections.Counter()
    in_hold = {}
    routes_in_hold = []
    for e in events:
        t = e.get('eventType')
        bid = _bot_id(e)
        if t == 'v2.pit.hold':
            p = e.get('payload') or {}
            if p.get('phase') == 'start':
                in_hold[bid] = p.get('reason')
                holds[str(p.get('reason')).split(':')[0] if not str(p.get('reason')).startswith('command:') else p.get('reason')] += 1
            else:
                in_hold.pop(bid, None)
        elif t == 'v2.pit.route' and in_hold.get(bid):
            routes_in_hold.append((e.get('raidTime'), names.get(bid), in_hold.get(bid)))
    kinds = collections.Counter((e.get('payload') or {}).get('kind') for e in routes)
    why = collections.Counter(str(p.get('why')).split(':')[0] for p in releases)
    last = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.pit.summary'), {})
    w('- BT routes %d (%s); given back %d (%s); PIT paths / stops refused while held %s; mover stops %s' % (
        len(routes), ', '.join('%s %d' % kv for kv in kinds.most_common()) or 'none', len(releases),
        ', '.join('%s %d' % kv for kv in why.most_common(8)) or 'none', last.get('guardRefused', 0), last.get('moverStops', 0)))
    need = ['combat', 'command:HoldPosition', 'medical']
    seen = {k: holds.get(k, 0) for k in need}
    w('- Holds: %s; BT routes inside a hold %d%s; acceptance (each at least once): %s' % (
        ', '.join('%s %d' % kv for kv in holds.most_common()) or 'none', len(routes_in_hold),
        ' **(acceptance: 0)** ' + ', '.join('%.1f s %s (%s)' % r for r in routes_in_hold[:4]) if routes_in_hold else '',
        ', '.join('%s %s' % (k, 'ok' if v else '**not seen**') for k, v in seen.items())))
    # per core: crossings, watchdog, standing still while the player walks
    def core_of(bid):
        return 'coreV2' if bid in v2ids else 'legacy'
    v2cross = collections.Counter()
    for e in events:
        if e.get('eventType') == 'v2.trail.result':
            p = e.get('payload') or {}
            # RC252: a step set aside (a refusal, a fight, a route thrown away) is owed still - not an abandoned step
            outcome = p.get('outcome')
            if outcome == 'abandoned' and (p.get('fightSetAside') or p.get('ownAiSetAside')):   # RC254: ownAiSetAside
                outcome = 'setAside'
            v2cross[(names.get(_bot_id(e)), outcome)] += 1
    leg = collections.Counter()
    for e in events:
        if e.get('eventType') == 'learningV322TraversalAttemptStarted':
            leg[names.get(_bot_id(e))] += 1
    watch = collections.Counter()
    for e in events:
        if e.get('eventType') == 'v2.watchdog':
            p = e.get('payload') or {}
            watch[(core_of(_bot_id(e)), p.get('stage'))] += 1
    still = collections.defaultdict(lambda: [0, 0])
    prev = {}
    for e in events:
        if e.get('eventType') != 'followerSnapshot':
            continue
        p = e.get('payload') or {}
        bid = _bot_id(e)
        lp = p.get('leaderPosition') or {}
        t = e.get('raidTime') or 0.0
        if bid in prev and isinstance(lp, dict) and 'x' in lp:
            t0, l0 = prev[bid]
            dt = t - t0
            if 0.5 <= dt <= 2.5:
                moved = math.hypot(lp['x'] - l0['x'], lp['z'] - l0['z']) / dt
                if moved >= 1.0 and (p.get('leaderDistance') or 0) > 5.0:
                    c = still[core_of(bid)]
                    c[0] += 1
                    if (p.get('displacement') or 0) < 0.2 * dt:
                        c[1] += 1
        if isinstance(lp, dict) and 'x' in lp:
            prev[bid] = (t, lp)
    tele = collections.Counter(core_of(_bot_id(e)) for e in events if e.get('eventType') == 'v2.agent.teleport')
    for core in ('legacy', 'coreV2'):
        n, st = still.get(core, [0, 0])
        w('- %s: watchdog kicks %d, teleports %d%s; still while the player walks %s (n %d)' % (
            core, watch.get((core, 1), 0), watch.get((core, 2), 0), (', agent teleports %d' % tele.get(core, 0)) if core == 'coreV2' else '',
            ('%.0f %%' % (100.0 * st / n)) if n else 'n/a', n))
    w('- Trail results per bot: %s; legacy starts per bot: %s' % (
        ', '.join('%s %s %d' % (k[0], k[1], v) for k, v in sorted(v2cross.items(), key=lambda kv: str(kv[0]))) or 'none',
        ', '.join('%s %d' % kv for kv in leg.most_common()) or 'none'))
    stalled = sum(1 for e in events if e.get('eventType') == 'v2.agent.failure' and 'queueStalled' in str((e.get('payload') or {}).get('reason')))
    w('- Entries held for a legacy crossing %s; queue stalls %d' % (last.get('legacyOccupied', 0), stalled))
    res.update({'mode': mode, 'owners': owners, 'conflicts': len(conflicts), 'routes': len(routes), 'routeKinds': dict(kinds),
                'releases': dict(why), 'guardRefused': last.get('guardRefused', 0), 'holds': dict(holds), 'routesInHold': len(routes_in_hold),
                'watchdog': {'%s/%s' % k: v for k, v in watch.items()}, 'stillWhileLeaderWalks': {k: v for k, v in still.items()},
                'legacyOccupied': last.get('legacyOccupied', 0), 'queueStalls': stalled})
    out['rc172b'] = res


def rc172b2_section(events, w, out):
    """RC172b2 (raid 20261117-150620 and the player's request): a Core v2 follower's leaks bound to it, BT routes handed back
    (fresh route / stop), trail steps walked to a staging point the mover stopped short of, the trail in a fight and the
    follower's own fight moves over the links, chases where the plain NavMesh does not reach the player, owners switched by
    an F12 change in the raid, steps the agent refused, agents running with the links off, snap-backs and look-backs."""
    begins = [e for e in events if e.get('eventType') == 'v2.pit.begin']
    if not begins:
        return
    names = {}
    for e in events:
        b = e.get('bot')
        if isinstance(b, dict) and b.get('profileId'):
            names[b['profileId']] = b.get('nickname')
    v2ids = {_bot_id(e) for e in begins}
    w('')
    w('## RC172b2 Core v2 followers: leaks, hand-backs, fights')
    res = {}
    leaks = [e for e in events if e.get('eventType') == 'link.leak']
    actions = collections.Counter((e.get('payload') or {}).get('action', 'disableAllLinksForRaid') for e in leaks)
    v2leaks = [e for e in leaks if _bot_id(e) in v2ids]
    off = actions.get('disableAllLinksForRaid', 0)
    w('- Leaks %d (%s); by Core v2 followers %d; links revoked for the raid %d%s' % (
        len(leaks), ', '.join('%s %d' % kv for kv in actions.most_common()) or 'none', len(v2leaks), off,
        ' **(acceptance: 0)**' if off else ''))
    hb = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.pit.handback']
    modes = collections.Counter(p.get('mode') for p in hb)
    hb_why = collections.Counter('%s/%s' % (str(p.get('why')).split(':')[0], p.get('mode')) for p in hb)
    failed = collections.Counter(str(p.get('status')) for p in hb if p.get('mode') == 'Stop' and p.get('status'))
    w('- Hand-backs %d (%s); by why/mode: %s; route not possible: %s' % (
        len(hb), ', '.join('%s %d' % kv for kv in modes.most_common()) or 'none',
        ', '.join('%s %d' % kv for kv in hb_why.most_common(8)) or 'none', ', '.join('%s %d' % kv for kv in failed.most_common(5)) or 'none'))
    adm = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.admitted' and (e.get('payload') or {}).get('reason') == 'moverStoppedShort']
    tto = sum(1 for e in events if e.get('eventType') == 'v2.trail.result' and 'trackingTimeout' in str((e.get('payload') or {}).get('reason')) and _bot_id(e) in v2ids)
    w('- Stalled trail steps walked to their staging point %d; Tracking timeouts of Core v2 followers %d' % (len(adm), tto))
    # fights
    spells = collections.Counter()
    in_fight = {}
    routes_fight = collections.Counter()
    cross_fight = collections.Counter()
    for e in events:
        t = e.get('eventType')
        bid = _bot_id(e)
        p = e.get('payload') or {}
        if t == 'v2.pit.combat':
            if p.get('phase') == 'end':
                in_fight.pop(bid, None)
            else:
                if p.get('phase') == 'start':
                    spells[p.get('reason')] += 1
                in_fight[bid] = p.get('reason')
        elif t == 'v2.pit.route' and in_fight.get(bid):
            routes_fight[p.get('kind')] += 1
        elif t == 'v2.agent.crossing' and in_fight.get(bid):
            cross_fight['planned' if p.get('planned') else 'ownPath'] += 1
        elif t == 'v2.trail.result' and in_fight.get(bid):
            cross_fight['trail:' + str(p.get('outcome'))] += 1
    last = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.pit.summary'), {})
    w('- Fights %d (%s); BT routes in a fight %s; crossings / trail results in a fight %s; own fight moves over the links %s' % (
        sum(spells.values()), ', '.join('%s %d' % kv for kv in spells.most_common()) or 'none',
        ', '.join('%s %d' % kv for kv in routes_fight.most_common()) or '0',
        ', '.join('%s %d' % kv for kv in cross_fight.most_common()) or '0', last.get('ownPathScopes', 0)))
    partial = sum(1 for e in events if e.get('eventType') == 'v2.trail.chase' and (e.get('payload') or {}).get('reason') == 'plainPartial')
    switches = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.owner' and (e.get('payload') or {}).get('reason') == 'settingChanged']
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    lo = agent_sum.get('linksOff') or {}
    w('- Chases with no plain way to the player %d; owner switches in the raid %d (%s); steps the agent refused %s; agent ticks with the links off %s (resets %s)' % (
        partial, len(switches), ', '.join('%s->%s' % (s.get('from'), s.get('owner')) for s in switches[:4]) or 'none',
        last.get('assignRefusals', 0), lo.get('ticks', 0), lo.get('resets', 0)))
    snaps = collections.Counter(names.get(_bot_id(e)) for e in events if e.get('eventType') == 'v2.agent.snapBack' and _bot_id(e) in v2ids)
    looks = collections.Counter(names.get(_bot_id(e)) for e in events if e.get('eventType') == 'v2.agent.lookBack' and _bot_id(e) in v2ids)
    w('- Snap-backs per follower %s; look-backs %s' % (
        ', '.join('%s %d' % kv for kv in snaps.most_common()) or '0', ', '.join('%s %d' % kv for kv in looks.most_common()) or '0'))
    res.update({'leaks': len(leaks), 'leakActions': dict(actions), 'followerLeaks': len(v2leaks), 'linksRevoked': off,
                'handBacks': dict(modes), 'handBackWhy': dict(hb_why), 'stalledStepsWalked': len(adm), 'trackingTimeouts': tto,
                'fights': dict(spells), 'routesInFight': dict(routes_fight), 'crossingsInFight': dict(cross_fight),
                'ownPathScopes': last.get('ownPathScopes', 0), 'plainPartialChases': partial, 'ownerSwitches': len(switches),
                'assignRefusals': last.get('assignRefusals', 0), 'agentTicksWithoutLinks': lo.get('ticks', 0),
                'snapBacks': dict(snaps), 'lookBacks': dict(looks)})
    out['rc172b2'] = res


def rc172b3_section(events, w, out):
    """RC172b3 (raid 20261117-202849 and the player's report): followers stepped back about a metre inside the van on every
    chain, paused before every Climb / DropDown and walked back for a Climb's run-up; a failed Climb cooled its class 120 s;
    a queued follower walked 3-4 m back to a wait spot. Counts the rescues (nearest NavMesh, no cooldown), the back-steps
    inside crossings (follower snapshots projected on staging -> settle; acceptance 0 over 0.5 m), the near / stranded /
    run-in rules, the in-lane resumes and pose re-gates, and the line (waits in place, closer first)."""
    begins = [e for e in events if e.get('eventType') == 'v2.pit.begin']
    if not begins:
        return
    v2ids = {_bot_id(e) for e in begins}
    w('')
    w('## RC172b3 continuity: no cooldowns, back-steps, pauses')
    res = {}
    leaks = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.pit.leak']
    rescues = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.pit.rescue']
    rout = collections.Counter(str(p.get('outcome')) for p in rescues)
    cooled = sum(1 for p in leaks if (p.get('coolSeconds') or 0) > 0)
    w('- Follower leaks %d (cooldowns %d%s); rescues %d (%s)' % (len(leaks), cooled, ' **(acceptance: 0)**' if cooled else '',
        len(rescues), ', '.join('%s %d' % kv for kv in rout.most_common()) or 'none'))
    refused = collections.Counter((e.get('payload') or {}).get('reason') for e in events
                                  if e.get('eventType') in ('v2.trail.chase', 'v2.trail.decision') and _bot_id(e) in v2ids)
    cooling = refused.get('classCooling', 0)
    w('- Trail steps refused for a cooling class %d%s; chased for an unreachable staging point %d' % (
        cooling, ' **(acceptance: 0)**' if cooling else '', refused.get('stagingUnreachable', 0)))
    wd = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.watchdog' and _bot_id(e) in v2ids]
    tele = collections.Counter(str(p.get('action')) for p in wd if p.get('stage') == 2)
    w('- Watchdog teleports of Core v2 followers: %s' % (', '.join('%s %d' % kv for kv in tele.most_common()) or 'none'))
    # back-steps inside crossings: snapshots between v2.agent.crossing and v2.agent.result, projected on staging -> settle
    snaps = collections.defaultdict(list)
    for e in events:
        if e.get('eventType') == 'followerSnapshot':
            bp = (e.get('payload') or {}).get('botPosition')
            if isinstance(bp, dict):
                snaps[_bot_id(e)].append((e['raidTime'], bp['x'], bp['z']))
    open_x = {}
    backs = []
    run_ups = []   # RC172c4
    lead_ins = []   # RC185: a Vault / Climb started in its lead-in walks back to it by design
    crossings = 0
    for e in events:
        t = e.get('eventType')
        bid = _bot_id(e)
        if bid not in v2ids:
            continue
        p = e.get('payload') or {}
        if t == 'v2.agent.crossing' and isinstance(p.get('staging'), dict) and isinstance(p.get('settle'), dict):
            vx = p.get('vault') if isinstance(p.get('vault'), dict) else {}
            open_x[bid] = (e['raidTime'], p.get('edgeId'), p.get('kind'), p.get('trigger'), p['staging'], p['settle'], vx.get('phase'))
        elif t == 'v2.agent.result' and bid in open_x:
            t0, eid, kind, trig, st, se, vphase = open_x.pop(bid)
            crossings += 1
            dx, dz = se['x'] - st['x'], se['z'] - st['z']
            n = (dx * dx + dz * dz) ** 0.5
            if n < 0.3:
                continue
            dx, dz = dx / n, dz / n
            best, worst = None, 0.0
            for (ts, x, z) in snaps.get(bid, []):
                if ts < t0 or ts > e['raidTime']:
                    continue
                a = (x - st['x']) * dx + (z - st['z']) * dz
                if best is not None and best - a > worst:
                    worst = best - a
                best = a if best is None else max(best, a)
            # RC172c4: a Jump's standing run-up walks back by design (RC171b); counted apart, not a back-step
            jr = (e.get('payload') or {}).get('jump')
            run_up = float(jr.get('runUp') or 0) if isinstance(jr, dict) else 0.0
            # RC185 (raid 20261124-144058: a 0.54 m "back-step" was a Vault started in its LeadIn phase): the lead-in walk back
            vr = (e.get('payload') or {}).get('vault')
            lead_in = float(((vr.get('start') or {}).get('leadIn') or 0)) if isinstance(vr, dict) and isinstance(vr.get('start'), dict) else 0.0
            if worst > 0.5:
                if run_up > 0 and worst <= run_up + 0.5:
                    run_ups.append((round(t0, 1), eid, kind, trig, round(worst, 2)))
                elif vphase == 'LeadIn' and lead_in > 0 and worst <= lead_in + 0.5:
                    lead_ins.append((round(t0, 1), eid, kind, trig, round(worst, 2)))
                else:
                    backs.append((round(t0, 1), eid, kind, trig, round(worst, 2)))
    w('- Crossings checked %d; back-steps over 0.5 m inside a crossing %d%s; Jump run-ups walked back (by design) %d; Vault / Climb lead-ins walked back (by design) %d' % (
        crossings, len(backs), ' **(acceptance: 0)**' if backs else '', len(run_ups), len(lead_ins)))
    for b in backs[:8]:
        w('  - %.1f s #%s %s (%s): back %.2f m' % b)
    adm = collections.Counter((e.get('payload') or {}).get('reason') for e in events if e.get('eventType') == 'v2.agent.admitted' and _bot_id(e) in v2ids)
    w('- Admissions: plannedNear %d, moverStoppedShort %d (pause before a step), stagingUnreachable releases %d' % (
        adm.get('plannedNear', 0), adm.get('moverStoppedShort', 0),
        sum(1 for e in events if e.get('eventType') == 'v2.agent.release' and (e.get('payload') or {}).get('reason') == 'stagingUnreachable')))
    resumes = sum(1 for e in events if e.get('eventType') == 'v2.agent.resume')
    regates = sum(1 for e in events if e.get('eventType') == 'v2.agent.pose' and (e.get('payload') or {}).get('phase') == 'regate')
    skipped = [((e.get('payload') or {}).get('lane') or {}).get('skippedBehind', 0) or 0 for e in events if e.get('eventType') == 'v2.agent.crossing']
    w('- In-lane resumes %d; pose re-gates %d; Walk lanes started at the body (points behind dropped) %d' % (
        resumes, regates, sum(1 for k in skipped if k > 0)))
    alts = sum(1 for e in events if e.get('eventType') == 'v2.agent.alternate' and _bot_id(e) in v2ids)
    w('- Alternates (walk back to another entry) by Core v2 followers %d' % alts)
    ws = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.waitSpot' and _bot_id(e) in v2ids]
    inplace = sum(1 for p in ws if p.get('inPlace'))
    far = [p for p in ws if not p.get('inPlace') and (p.get('distance') or 0) > 2.0]
    w('- Line: waits in place %d, wait spots %d (over 2 m away %d)' % (inplace, len(ws) - inplace, len(far)))
    res.update({'leaks': len(leaks), 'cooldowns': cooled, 'rescues': len(rescues), 'classCooling': cooling,
                'backSteps': len(backs), 'leadInWalkBacks': len(lead_ins), 'crossingsChecked': crossings, 'plannedNear': adm.get('plannedNear', 0),
                'stoppedShort': adm.get('moverStoppedShort', 0), 'resumes': resumes, 'regates': regates,
                'waitsInPlace': inplace, 'farWaitSpots': len(far)})
    out['rc172b3'] = res


def rc172c_section(events, w, out):
    """RC172c: Core v2's own learning store, Data/CoreV2/{map}.candidates.json. A demonstration Core v2 crossed on a
    temporary trail edge is kept (v2.candidate), the store is merged at the next raid's import (v2.candidates merged:
    proofs onto a legacy record of the same key / place, or an edge of its own) and published against the legacy minimum
    (Walk 1, Drop / Vault / Climb 2, Jump 3). Acceptance: demonstration -> crossed by a Core v2 follower -> published next
    raid without the legacy core (link.edges: candidate and published)."""
    notes = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.candidate']
    store = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.candidates']
    edges_ev = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'link.edges']
    if not notes and not store:
        return
    w('')
    w('## RC172c learning store: demonstrations kept, merged and published')
    merged = [p for p in store if p.get('action') == 'merged']
    if merged:
        m = merged[-1]
        w('- At import: %s candidates read; onto legacy records %s by key, %s by place; %s imported as their own edges%s' % (
            m.get('read'), m.get('matchedKey'), m.get('matchedPlace'), m.get('imported'),
            (', %s refused by the importer' % m.get('refused')) if m.get('refused') else ''))
    fails = [p for p in store if p.get('action') in ('readFailed', 'writeFailed')]
    if fails:
        w('- **Store errors: %s**' % ', '.join('%s (%s)' % (p.get('action'), p.get('error')) for p in fails[:3]))
    edges = (edges_ev[-1].get('edges') if edges_ev else None) or []
    cand = [x for x in edges if x.get('candidate')]
    pub = [x for x in cand if x.get('published')]
    helped = [x for x in edges if not x.get('candidate') and (x.get('proofs') or 0) > 0]
    helped_pub = [x for x in helped if x.get('published')]
    if edges_ev:
        reasons = collections.Counter(str(x.get('reason')) for x in cand if not x.get('published'))
        w('- Store edges published %d of %d%s; legacy records with Core v2 proofs %d (published %d)' % (
            len(pub), len(cand), (' (not: %s)' % ', '.join('%s %d' % kv for kv in reasons.most_common())) if reasons else '',
            len(helped), len(helped_pub)))
        for x in pub[:8]:
            w('  - #%s %s proofs %s' % (x.get('id'), x.get('kind'), x.get('proofs')))
    res = collections.Counter(str(p.get('result')) for p in notes)
    w('- This raid: crossings noted %d (%s)' % (len(notes), ', '.join('%s %d' % kv for kv in res.most_common()) or 'none'))
    by_kind = collections.Counter(str(p.get('kind')) for p in notes if p.get('result') == 'created')
    if by_kind:
        w('  - new candidates by kind: %s' % ', '.join('%s %d' % kv for kv in by_kind.most_common()))
    ready = {}
    for p in notes:
        if p.get('key'):
            ready[p['key']] = p
    reach = sum(1 for p in ready.values() if (p.get('crossed') or 0) >= (p.get('publishAt') or 99))
    w('- Candidates crossed often enough to publish next raid: %d of %d' % (reach, len(ready)))
    written = [p for p in store if p.get('action') == 'written']
    if written:
        w('- Store written %d times (last: %s candidates)' % (len(written), written[-1].get('candidates')))
    out['rc172c'] = {'noted': len(notes), 'created': res.get('created', 0), 'counted': res.get('counted', 0),
                     'readyNextRaid': reach, 'storeEdges': len(cand), 'storePublished': len(pub),
                     'legacyHelped': len(helped), 'legacyHelpedPublished': len(helped_pub),
                     'merged': merged[-1] if merged else None, 'errors': len(fails)}
    w('')


def rc172c2_section(events, w, out):
    """RC172c2 (raids 20261117-231236 / 232034): the box Climbs ended 47 - 92 degrees off the travel line and the next
    Climb of the chain turned in place back; the car roof's waiting bot walked back facing away and turned 179 degrees;
    a Vault without an ExperienceKey was never kept. Acceptance: Vault / Climb results with facing maxError under 60 and
    the heading when EFT's action ended under 30 (median), standing chain Climbs that hardly turn, approaches that faced
    the link, place-keyed candidates instead of ignored:noKey."""
    res = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('cls') == 'VaultClimb']
    crossings = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.crossing']
    notes = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.candidate']
    traced = [p for p in res if isinstance((p.get('vault') or {}).get('facing'), dict) and 'actionEndHeading' in (p['vault']['facing'])]
    if not traced and not any('approachFacedLink' in p for p in crossings):
        return
    w('')
    w('## RC172c2 facing over boxes and roofs, approaches facing the link, place keys')
    def med(xs):
        xs = sorted(xs)
        return xs[len(xs) // 2] if xs else None
    errs = [p['vault']['facing'].get('maxError') or 0 for p in traced]
    ends = [p['vault']['facing'].get('actionEndHeading') for p in traced if (p['vault']['facing'].get('actionEndHeading') or -1) >= 0]
    final = [(p.get('vault') or {}).get('heading') or 0 for p in traced]
    big = [p for p in traced if (p['vault']['facing'].get('maxError') or 0) > 90]
    standing = [p for p in traced if ((p.get('vault') or {}).get('start') or {}).get('standing')]
    w('- Vault / Climb results %d: facing maxError median %s (over 90: %d), heading when the action ended median %s, at the result median %s' % (
        len(traced), med(errs), len(big), med(ends), med(final)))
    if standing:
        w('  - standing (chain) Climbs %d: turn-in-place median %s s, maxError median %s' % (
            len(standing), med([p['vault']['start'].get('turnSeconds') or 0 for p in standing]), med([p['vault']['facing'].get('maxError') or 0 for p in standing])))
    for p in big[:6]:
        f = p['vault']['facing']
        w('  - #%s %s %s: maxError %s, action end %s, result %s, still-look frames %s' % (
            p.get('edgeId'), p.get('kind'), p.get('trigger'), f.get('maxError'), f.get('actionEndHeading'), p['vault'].get('heading'), f.get('stillLookFrames')))
    faced = [p for p in crossings if p.get('approachFacedLink')]
    w('- Crossings after an approach that faced the link: %d of %d' % (faced.__len__(), sum(1 for p in crossings if p.get('trigger') == 'reapproached')))
    res_n = collections.Counter(str(p.get('result')) for p in notes)
    w('- Learning store: place-keyed candidates %d, still ignored:noKey %d' % (res_n.get('created:placeKey', 0), res_n.get('ignored:noKey', 0)))
    out['rc172c2'] = {'vaultResults': len(traced), 'maxErrorMedian': med(errs), 'over90': len(big), 'actionEndMedian': med(ends),
                      'resultHeadingMedian': med(final), 'approachFacedLink': len(faced),
                      'placeKeys': res_n.get('created:placeKey', 0), 'noKey': res_n.get('ignored:noKey', 0)}
    w('')


def rc172c3_section(events, w, out):
    """RC172c3 (raid 20261118-100447): the second box's lane back started 0.32 m behind the landed body (both followers
    turned around on the box top); the car roof landing waited 3 s for EFT's "grounded" with the body 0.34 m from the
    settle point (the stop before the sprint); each fence Vault held the next follower 2.0 - 3.5 s. Acceptance: lanes
    back with passed points dropped, Climb landings that end well inside 3 s (ungroundedRest instead of unsteady), and
    Vault waits under 1.5 s with early follow grants."""
    chain = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.trail.chain']
    res = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('cls') == 'VaultClimb']
    adm = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.admitted']
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    trail_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.trail.summary'), {})
    landed = [p for p in res if isinstance((p.get('vault') or {}).get('landing'), dict) and 'ungroundedRest' in p['vault']['landing']]
    lane_d = [p for p in chain if 'laneDropped' in p]
    if not landed and not lane_d and 'vaultFollowGrants' not in agent_sum:
        return
    def med(xs):
        xs = sorted(xs)
        return xs[len(xs) // 2] if xs else None
    w('')
    w('## RC172c3 lane back past points, roof landings, Vault follow')
    lanes = [p for p in lane_d if p.get('step') == 'laneBack' or (p.get('laneDropped') or 0) > 0]
    dropped = sum(p.get('laneDropped') or 0 for p in lane_d)
    w('- Lanes back %d, breadcrumbs dropped behind the body %d (summary %s)' % (
        len(lanes), dropped, ((trail_sum.get('chain') or {}).get('lanePointsDropped'))))
    for p in [p for p in lane_d if (p.get('laneDropped') or 0) > 0][:6]:
        w('  - after episode %s: dropped %s, lane points %s, cursor %s' % (p.get('after'), p.get('laneDropped'), p.get('lane'), p.get('cursor')))
    climbs = [p for p in landed if (p.get('vault') or {}).get('strategy') == 'Climb']
    frames = [p['vault']['landing'].get('frames') or 0 for p in climbs]
    rested = [p for p in landed if p['vault']['landing'].get('ungroundedRest')]
    unsteady = [p for p in landed if p['vault']['landing'].get('unsteady')]
    w('- Vault / Climb landings %d (Climb %d): Climb landing frames median %s, max %s; rested by the settle point not grounded %d; unsteady (3 s window ran out) %d' % (
        len(landed), len(climbs), med(frames), max(frames) if frames else None, len(rested), len(unsteady)))
    for p in unsteady[:6]:
        v = p['vault']
        w('  - #%s %s: unsteady, frames %s, toSettle %s' % (p.get('edgeId'), v.get('strategy'), v['landing'].get('frames'), v.get('toSettle')))
    vw = [float(p.get('waited') or 0) for p in adm if p.get('kind') == 'Vault']
    cw = [float(p.get('waited') or 0) for p in adm if p.get('kind') == 'Climb']
    w('- Admission waits: Vault %d (median %s s, max %s s), Climb %d (median %s s); early Vault follow grants %s; summary landingsUngrounded %s' % (
        len(vw), med(vw), max(vw) if vw else None, len(cw), med(cw), agent_sum.get('vaultFollowGrants'), agent_sum.get('landingsUngrounded')))
    out['rc172c3'] = {'lanes': len(lanes), 'laneDropped': dropped, 'climbLandingFramesMedian': med(frames),
                      'ungroundedRest': len(rested), 'unsteady': len(unsteady), 'vaultWaitMedian': med(vw), 'vaultWaitMax': max(vw) if vw else None,
                      'vaultFollowGrants': agent_sum.get('vaultFollowGrants'), 'landingsUngrounded': agent_sum.get('landingsUngrounded')}
    w('')


def rc172c4_section(events, w, out):
    """RC172c4 (raid 20261118-111031): a follower handed over 2.9 m before a box Climb still sprinted, ran 9 m past the
    staging point and was teleported; a car roof run-in began sprinting and EFT refused the ClimbUp; the waiting bot began
    its run-in 91 degrees off the link. Acceptance: no Vault / Climb crossing begins sprinting, no approachStalled
    teleport, sprint releases counted, crossing-start headings after a wait mostly under 30 degrees."""
    cross = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.crossing']
    if not any('approachSprintReleases' in p for p in cross):
        return
    def med(xs):
        xs = sorted(xs)
        return xs[len(xs) // 2] if xs else None
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    released = [p for p in cross if (p.get('approachSprintReleases') or 0) > 0]
    vc = [p for p in cross if p.get('cls') == 'VaultClimb']
    vc_sprint = [p for p in vc if p.get('sprinting')]
    heads = [((p.get('vault') or {}).get('heading') or 0) for p in vc if p.get('trigger') == 'reapproached']
    big = [h for h in heads if h > 30]
    fails = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.failure']
    stalled = [p for p in fails if p.get('reason') == 'approachStalled']
    tele = sum(1 for e in events if e.get('eventType') == 'v2.agent.teleport')
    no_state = [p for p in fails if p.get('reason') == 'vaultNoState']
    w('')
    w('## RC172c4 Approach sprint, wait facing')
    # RC172c5: the summary counts it under continuity (the top-level read printed None)
    sprint_sum = (agent_sum.get('continuity') or {}).get('approachSprintReleases', agent_sum.get('approachSprintReleases'))
    w('- Crossings after a walk that released sprint %d of %d (summary approachSprintReleases %s)' % (len(released), len(cross), sprint_sum))
    w('- Vault / Climb crossings that began sprinting %d of %d (target 0); vaultNoState %d' % (len(vc_sprint), len(vc), len(no_state)))
    w('- Vault / Climb crossing-start heading after a wait: median %s, over 30 degrees %d of %d' % (med(heads), len(big), len(heads)))
    w('- approachStalled %d, agent teleports %d (target 0)' % (len(stalled), tele))
    out['rc172c4'] = {'sprintReleasedCrossings': len(released), 'vcSprinting': len(vc_sprint), 'vaultNoState': len(no_state),
                      'startHeadingMedian': med(heads), 'startHeadingOver30': len(big), 'approachStalled': len(stalled), 'teleports': tele}
    w('')


def _shares_line(a_st, a_se, b_st, b_se):
    """RC172c5: PortalAdmissionPolicy.SharesLine (staging 1.2 m, settle 1.5 m, level 0.5 m)."""
    def close(a, b, m):
        try:
            return (a['x'] - b['x']) ** 2 + (a['z'] - b['z']) ** 2 <= m * m and abs(a['y'] - b['y']) <= 0.5
        except (TypeError, KeyError):
            return False
    return close(a_st, b_st, 1.2) and close(a_se, b_se, 1.5)


def rc172c5_section(events, w, out):
    """RC172c5 (raid 20261118-115843, van roof): Jump #20 and Climb #3 are one passage; on two lines two bots were admitted
    at once, stalled, one was teleported and the scan called the teleport a physical leak. The first in line for #3 waited
    1.31 m inside its run-in and blocked the crossing bot (runInStalled twice, queueTimeout). Acceptance: no bot starts a
    same-place link while another bot is still crossing its twin, no wait in place inside the own run-in, no leak within 5 s after
    that bot's agent teleport."""
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    adm = agent_sum.get('admission') or {}
    if 'sharedLineJoins' not in adm:
        return
    # link crossings only (a trail's PhysicalCorridor steps are lanes, not lines); the first one is still crossing
    # until its bot's next v2.agent.result (else 3 s)
    # (an admission to the approach counts as a start too: raid 20261118-115843 Chris was admitted to #3 while Ghost crossed #20)
    geo = {}
    for e in events:
        q = e.get('payload') or {}
        if isinstance(q, dict) and q.get('edgeId') is not None and q.get('staging') and q.get('settle'):
            geo.setdefault(q.get('edgeId'), {'staging': q.get('staging'), 'settle': q.get('settle')})
    cross = [(e.get('raidTime') or 0, _bot_id(e), dict(geo.get((e.get('payload') or {}).get('edgeId')) or {}, edgeId=(e.get('payload') or {}).get('edgeId')))
             for e in events if e.get('eventType') in ('v2.agent.crossing', 'v2.agent.admitted') and (e.get('payload') or {}).get('kind') != 'PhysicalCorridor'
             and (e.get('payload') or {}).get('cls') != 'Walk' and (e.get('payload') or {}).get('kind') != 'WalkThrough']   # RC173k: a Walk follower is granted behind a crossing body by design (RC169b)
    results = [(e.get('raidTime') or 0, _bot_id(e)) for e in events if e.get('eventType') == 'v2.agent.result']
    clash = []
    for i, (t1, b1, p1) in enumerate(cross):
        end1 = next((t for t, b in results if b == b1 and t >= t1), t1 + 3)
        for t2, b2, p2 in cross[i + 1:]:
            if t2 >= end1:
                break
            if b1 == b2 or p1.get('edgeId') == p2.get('edgeId'):
                continue
            if _shares_line(p1.get('staging'), p1.get('settle'), p2.get('staging'), p2.get('settle')):
                clash.append((round(t1, 1), p1.get('edgeId'), round(t2, 1), p2.get('edgeId')))
    queues = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.queue']
    shared_q = [p for p in queues if p.get('line') is not None and p.get('line') != p.get('edgeId')]
    spots = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.waitSpot']
    out_of_run_in = [p for p in spots if p.get('ownRunIn')]
    fails = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.failure']
    run_in_stalled = sum(1 for f in fails if str((f.get('vault') or {}).get('entryBlock') or '').startswith('runInStalled'))
    queue_timeouts = sum(1 for f in fails if f.get('reason') == 'queueTimeout')
    tele = [(e.get('raidTime') or 0, _bot_id(e)) for e in events if e.get('eventType') == 'v2.agent.teleport']
    leaks = [(e.get('raidTime') or 0, _bot_id(e), (e.get('payload') or {}).get('edgeId')) for e in events if e.get('eventType') == 'link.leak']
    after_tele = [(round(t, 1), eid) for t, b, eid in leaks if any(b == tb and 0 <= t - tt <= 5 for tt, tb in tele)]
    w('')
    w('## RC172c5 Same-place lines, run-in waits, teleport leaks')
    w('- Joins of a shared line %s (queue events on a shared line %d)' % (adm.get('sharedLineJoins'), len(shared_q)))
    w('- Same-place links started by a second bot while the first was crossing %d%s' % (len(clash), ' **(acceptance: 0)**' if clash else ''))
    for c in clash[:6]:
        w('  - %.1f s #%s and %.1f s #%s' % c)
    w('- Waits moved out of the own run-in %s (wait spot events %d); runInStalled %d, queueTimeout %d' % (
        adm.get('waitsOutOfRunIn'), len(out_of_run_in), run_in_stalled, queue_timeouts))
    w("- Leaks within 5 s after the same bot agent's teleport %d%s; teleport scans exempt %s" % (
        len(after_tele), ' **(acceptance: 0)**' if after_tele else '', adm.get('teleportScansExempt')))
    out['rc172c5'] = {'sharedLineJoins': adm.get('sharedLineJoins'), 'sameLineClashes': len(clash), 'waitsOutOfRunIn': adm.get('waitsOutOfRunIn'),
                      'runInStalled': run_in_stalled, 'queueTimeouts': queue_timeouts, 'leaksAfterTeleport': len(after_tele),
                      'teleportScansExempt': adm.get('teleportScansExempt')}
    w('')


def rc172c6_section(events, w, out):
    """RC172c6 (raid 20261118-174819, van roof #3, 424.7 s): Ghost was granted 2.46 m out, Chris queued 0.92 m out and waited
    in Ghost's way; Ghost timed out and was teleported. Acceptance: no farther bot crosses first while a closer one (by more
    than 0.5 m) waits in the same line; no approachTimeout / approachStalled after such a wait."""
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    adm = agent_sum.get('admission') or {}
    if 'grantsYielded' not in adm:
        return
    geo = {}
    for e in events:
        q = e.get('payload') or {}
        if isinstance(q, dict) and q.get('edgeId') is not None and q.get('staging') and q.get('settle'):
            geo.setdefault(q.get('edgeId'), (q.get('staging'), q.get('settle')))
    def same(a, b):
        if a == b:
            return True
        ga, gb = geo.get(a), geo.get(b)
        return bool(ga and gb and _shares_line(ga[0], ga[1], gb[0], gb[1]))
    ev = [(e.get('raidTime') or 0, e.get('eventType'), _bot_id(e), e.get('payload') or {}) for e in events
          if e.get('eventType') in ('v2.agent.admitted', 'v2.agent.queue', 'v2.agent.crossing', 'v2.agent.failure', 'v2.agent.yield')]
    farther_first, stalled_after = [], []
    for i, (t, kind, b, p) in enumerate(ev):
        if kind != 'v2.agent.queue' or p.get('distanceToStaging') is None:
            continue
        # RC173x: only the head of the line may take a grant (RC172c6); a bot queued behind another waiter is not "closer first"
        if p.get('index') not in (None, 0):
            continue
        mine, eid = p.get('distanceToStaging'), p.get('edgeId')
        grant = None
        for t2, k2, b2, p2 in reversed(ev[:i]):
            if t - t2 > 5:
                break
            if b2 != b and k2 == 'v2.agent.admitted' and same(p2.get('edgeId'), eid):
                grant = (t2, b2, p2.get('distanceToStaging'))
                break
        if not grant or grant[2] is None:
            continue
        # RC173: the holder walked in since its grant - its distance when this bot queued, interpolated between the grant
        # (grant[2]) and its crossing (0 m); raid 20261118-184301 at 265.7 s read 2.46 m at the grant, about 1.56 m at the queue
        tc = next((t3 for t3, k3, b3, p3 in ev[i + 1:] if t3 - t <= 20 and b3 == grant[1] and k3 == 'v2.agent.crossing' and same(p3.get('edgeId'), eid)), None)
        held = grant[2] * max(0.0, (tc - t) / (tc - grant[0])) if tc is not None and tc > grant[0] else grant[2]
        if not (mine + 0.5 < held):
            continue
        first = next(((b3, k3, p3) for t3, k3, b3, p3 in ev[i + 1:] if t3 - t <= 20 and k3 in ('v2.agent.crossing', 'v2.agent.failure')
                      and b3 in (b, grant[1]) and same(p3.get('edgeId'), eid)), None)
        if first and first[0] == grant[1] and first[1] == 'v2.agent.crossing':
            farther_first.append((round(t, 1), eid, round(held, 2), round(mine, 2)))
        if first and first[0] == grant[1] and first[1] == 'v2.agent.failure' and str(first[2].get('reason')).startswith('approach'):
            stalled_after.append((round(t, 1), eid, first[2].get('reason')))
    yields = sum(1 for _, k, _, _ in ev if k == 'v2.agent.yield')
    w('')
    w('## RC172c6 Closer bot first')
    w('- Grants given up to a closer bot %s (Approaches that yielded %s, v2.agent.yield %d)' % (adm.get('grantsYielded'), adm.get('approachesYielded'), yields))
    w('- A farther bot crossed first while a closer one waited %d%s' % (len(farther_first), ' **(acceptance: 0)**' if farther_first else ''))
    for f in farther_first[:6]:
        w('  - %.1f s #%s: the granted bot at %.2f m (interpolated), waiting at %.2f m' % f)
    w('- The farther grant failed its approach after such a wait %d%s' % (len(stalled_after), ' **(acceptance: 0)**' if stalled_after else ''))
    for f in stalled_after[:6]:
        w('  - %.1f s #%s %s' % f)
    out['rc172c6'] = {'grantsYielded': adm.get('grantsYielded'), 'yields': yields, 'fartherFirst': len(farther_first), 'approachFailedAfter': len(stalled_after)}
    w('')


def rc173_section(events, w, out):
    """RC173: the general bots (F12 07 = AllNonPit) - eligible / peak, their own GoToPoint scopes, crossings, leaks bound to
    the bot, strandings (no teleport) and quarantined links; the SAIN / ORBIT hooks found by shape (no version written into
    BT) and the movement writes they paused; the fold-in from raid 20261118-184301 (a waiter leaves another crossing link's
    lead-in lane and stops sprinting). Acceptance: hooks active for every installed movement mod (driversReady), general
    leaks never turn the raid's links off, no general teleport, a waiter never stalls another bot's lead-in."""
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    gen = agent_sum.get('general') or {}
    ma = agent_sum.get('moverAdapters') or {}
    adm = agent_sum.get('admission') or {}
    hooks = next(((e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.adapter.hooks'), None)
    stranded = [e for e in events if e.get('eventType') == 'v2.stranded']
    leaks = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.leak']
    if not gen and hooks is None and 'waitsOutOfOtherLane' not in adm:
        return
    w('')
    w('## RC173 General bots and SAIN / ORBIT adapters')
    if hooks is not None:
        for name in ('sain', 'orbit'):
            h = hooks.get(name) or {}
            w('- %s: %s (installed %s, version %s, move hooks %s%s)%s' % (
                name.upper(), h.get('status'), h.get('installed'), h.get('version'), h.get('move'),
                (', look hooks %s' % h.get('look')) if name == 'sain' else '', (' error ' + str(h.get('error'))) if h.get('error') else ''))
        w('- Hooks found by shape: %s' % (', '.join(hooks.get('hooks') or []) or 'none'))
        w('- General bots ready (every installed movement mod has its pause hook): %s%s' % (
            hooks.get('driversReady'), '' if hooks.get('driversReady') else ' **(a hook is missing: no general bot sees a link)**'))
    else:
        w('- v2.adapter.hooks: not written (no raid frame with the player alive?)')
    if gen:
        w('- Scope AllNonPit %s; eligible now %s, peak %s, seen %s (max %s within %s m); combat links %s' % (
            gen.get('on'), gen.get('eligible'), gen.get('peak'), gen.get('seen'), gen.get('maxBots'), gen.get('maxDistance'), gen.get('combatLinks')))
        w('- Own GoToPoint scopes with links %s; idle ticks skipped %s' % (gen.get('ownPathScopes'), gen.get('idleTicksSkipped')))
        w('- Leaks bound to the bot %s; stranded (released, no teleport) %s; quarantined links %s; takeovers refused on them %s' % (
            gen.get('leaks'), gen.get('stranded'), gen.get('quarantined'), gen.get('quarantineRefusals')))
    if ma:
        w('- Paused writes while BT held the body: SAIN move %s / look %s, ORBIT move %s; bot not resolved %s' % (
            ma.get('sainMoveSkips'), ma.get('sainLookSkips'), ma.get('orbitMoveSkips'), ma.get('resolveFailures')))
    raid_off = [l for l in leaks if l.get('action') == 'disableAllLinksForRaid']
    gen_leaks = [l for l in leaks if l.get('action') == 'generalBotCooled']
    w('- link.leak generalBotCooled %d; disableAllLinksForRaid %d%s' % (len(gen_leaks), len(raid_off), ' **(acceptance: 0)**' if raid_off else ''))
    for e in stranded[:6]:
        q = e.get('payload') or {}
        w('  - stranded %.1f s #%s %s (%s, off NavMesh %s)' % (e.get('raidTime') or 0, q.get('edgeId'), q.get('kind'), q.get('detail'), q.get('bodyOffNavMesh')))
    if 'waitsOutOfOtherLane' in adm:
        w('- Waits moved out of another crossing link\'s lead-in lane %s; waiting bodies that stopped sprinting %s' % (
            adm.get('waitsOutOfOtherLane'), adm.get('waitSprintReleases')))
    out['rc173'] = {'driversReady': (hooks or {}).get('driversReady'), 'eligiblePeak': gen.get('peak'), 'ownPathScopes': gen.get('ownPathScopes'),
                    'generalLeaks': len(gen_leaks), 'raidWideLeaks': len(raid_off), 'stranded': len(stranded),
                    'waitsOutOfOtherLane': adm.get('waitsOutOfOtherLane'), 'waitSprintReleases': adm.get('waitSprintReleases')}
    w('')

def rc173b_section(events, w, out):
    """RC173b: raid 20261118-201457 (Customs, 07 = AllNonPit) - 88 links live, no general bot ever crossed: ORBIT plans its
    own routes (a queued path job, NavMesh.CalculatePath later) and steers the bots itself, never through GoToPoint. Now the
    job a general bot's schedule queued gets that bot's link areas, the agent reads ORBIT's route and hands back by moving
    ORBIT's corner past the link. v2.general.summary (every 60 s under AllNonPit) shows who drove the general bots and
    whether their routes saw links; the agent summary is written under AllNonPit even with no crossing. Acceptance: ORBIT
    route hook found, jobs given links > 0 when general bots walk near links, takeovers / crossings by general bots, no
    disableAllLinksForRaid, general crossings on crouch links walked crouched."""
    sums = [e for e in events if e.get('eventType') == 'v2.general.summary']
    hooks = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.adapter.hooks']
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    if not sums and not any('route' in (h.get('orbit') or {}) for h in hooks) and 'orbitRouteTakeovers' not in agent_sum:
        return
    w('')
    w('## RC173b General bots on ORBIT routes')
    h = next((x for x in hooks if x.get('when') == 'raidStart'), hooks[-1] if hooks else None)
    if h is not None:
        o = h.get('orbit') or {}
        w('- Hooks at %s: ORBIT %s (pause %s, route %s), SAIN %s; general bots ready %s' % (
            h.get('when'), o.get('status'), o.get('move'), o.get('route'), (h.get('sain') or {}).get('status'), h.get('driversReady')))
        if o.get('installed') and not o.get('route'):
            w('  - **ORBIT route hook not found: ORBIT-driven general bots plan on the plain NavMesh (no link)**')
    last = (sums[-1].get('payload') or {}) if sums else {}
    g = last.get('general') or agent_sum.get('general') or {}
    orr = last.get('orbitRoutes') or (agent_sum.get('moverAdapters') or {}).get('orbitRoutes') or {}
    if sums:
        w('- v2.general.summary lines %d (every 60 s)' % len(sums))
        for e in sums[-6:]:
            q = e.get('payload') or {}
            d = q.get('drivers') or {}
            gg = q.get('general') or {}
            w('  - %.0f s: eligible %s, drivers ORBIT route %s / BotMover %s / other %s, in combat %s, links visible %s; ORBIT jobs given links %s, takeovers %s, crossed %s' % (
                e.get('raidTime') or 0, gg.get('eligible'), d.get('orbitRoute'), d.get('botMover'), d.get('other'), q.get('inCombat'),
                q.get('linksVisibleNow'), (q.get('orbitRoutes') or {}).get('jobsGivenLinks'), gg.get('takeovers'), gg.get('crossed')))
    else:
        w('- v2.general.summary: none (07 was not AllNonPit, or the raid was under 60 s)')
    if g:
        w('- General agents: links found on a route %s, crossings started %s, crossed %s, failed %s; own GoToPoint / ORBIT job scopes %s' % (
            g.get('takeovers'), g.get('started'), g.get('crossed'), g.get('failed'), g.get('ownPathScopes')))
    if orr:
        w('- ORBIT routes: schedule hooks %s, route state %s, bots seen %s; jobs recorded %s, matched %s, given links %s, expired %s' % (
            orr.get('scheduleHooks'), orr.get('routeState'), orr.get('orbitDriven'), orr.get('jobsRecorded'), orr.get('jobsMatched'),
            orr.get('jobsGivenLinks'), orr.get('jobsExpired')))
        w('- Hand-back on ORBIT routes: corner advanced %s, misses %s, re-plans left to ORBIT %s; takeovers on ORBIT routes %s' % (
            orr.get('cornerAdvances'), orr.get('cornerAdvanceMisses'), orr.get('reissuesLeftToOrbit'), agent_sum.get('orbitRouteTakeovers')))
        if orr.get('routeState') == 'missing':
            w('  - **ORBIT route state not found by shape (no Vector3[] + ...Corner field): agents cannot read ORBIT routes**')
    post = agent_sum.get('posture') or {}
    if post:
        w('- Crouch (all agents, general bots included since RC173b): holds %s, crossed crouched %s, lost %s, crouch links hidden %s, pose bypasses %s' % (
            post.get('holds'), post.get('crossed'), post.get('lost'), post.get('crouchHidden'), post.get('bypasses')))
    out['rc173b'] = {'summaries': len(sums), 'jobsGivenLinks': orr.get('jobsGivenLinks'), 'takeovers': g.get('takeovers'),
                     'generalCrossed': g.get('crossed'), 'generalFailed': g.get('failed'), 'orbitRouteTakeovers': agent_sum.get('orbitRouteTakeovers'),
                     'cornerAdvances': orr.get('cornerAdvances')}
    w('')

def rc173c_section(events, w, out):
    """RC173c: raid 20261118-214712 (Customs) - the first general bot crossing on ORBIT's route (#117 Vault) needed 3 attempts:
    entries blocked on heading, facing maxError 179.8 - ORBIT's LookSystem turned the bot along ORBIT's route every frame.
    The look guard refuses other look writers while BT holds a general bot. And no general bot was eligible for 8 of 16
    minutes with no reason logged: v2.general.summary counts the reasons now. Acceptance: general Vault / Climb entries
    without heading stalls, look guard refusals by source, candidate reasons explain an empty roster."""
    sums = [e for e in events if e.get('eventType') == 'v2.general.summary']
    agent_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary'), {})
    lg = agent_sum.get('lookGuard') or ((sums[-1].get('payload') or {}).get('lookGuard') if sums else None)
    cands = [((e.get('payload') or {}).get('candidates'), e.get('raidTime') or 0) for e in sums if (e.get('payload') or {}).get('candidates')]
    if lg is None and not cands:
        return
    w('')
    w('## RC173c Look guard and general bot candidates')
    if lg is not None:
        w('- Look guard: installed %s (%s patches); look writes refused while BT held a general bot %s; by %s' % (
            lg.get('installed'), lg.get('patches'), lg.get('refused'), lg.get('refusedBy') or 'none'))
    vault_fail = [e for e in events if e.get('eventType') == 'v2.agent.failure' and (e.get('payload') or {}).get('cls') == 'VaultClimb']
    heading = [e for e in vault_fail if 'heading' in str(((e.get('payload') or {}).get('vault') or {}).get('entryBlock'))]
    w('- Vault / Climb entry failures %d, of them run-ins stalled on heading %d (all agents)' % (len(vault_fail), len(heading)))
    if cands:
        w('- Candidates per v2.general.summary (AI bots / picked / beyond the nearest 16 / why not):')
        for c, t in cands[-8:]:
            w('  - %.0f s: AI %s, picked %s, cut %s, not: %s' % (t, c.get('ai'), c.get('picked'), c.get('cutBeyondNearest'),
                                                              ', '.join('%s %s' % kv for kv in sorted((c.get('rejected') or {}).items())) or 'none'))
    out['rc173c'] = {'lookGuardRefused': (lg or {}).get('refused'), 'lookGuardBy': (lg or {}).get('refusedBy'),
                     'vaultClimbEntryFailures': len(vault_fail), 'headingStalls': len(heading), 'summaries': len(cands)}
    w('')

def rc173d_section(events, w, out):
    """RC173d: raid 20261118-230254 (Customs) - the double-plank WalkThrough (#198 / #199, 3.5 m up over 6.8 m) was never
    published and the followers' trail refused the player's crossings ("spanImplausible"): they took the 46 - 59 m way round
    in both directions. Walk spans may now climb up to 6 m at <= 0.75 m per metre. EFT's patrol-status setter (PIT's peace
    change) stopped running followers every 1.5 - 2 s after a fight: refused while a follower runs after a moving player.
    Acceptance: the plank links published, trail steps taken over them, patrol stops refused, sprint speed back to normal."""
    edges = next(((e.get('payload') or {}).get('edges') or [] for e in events if e.get('eventType') == 'link.edges'), [])
    ramps = []
    for d in edges:
        if d.get('kind') in ('WalkThrough', 'PhysicalCorridor') and d.get('entry') and d.get('exit'):
            dy = d['exit'][1] - d['entry'][1]
            if abs(dy) > 3.0:
                ramps.append((d.get('id'), d.get('kind'), round(dy, 2), d.get('published'), d.get('reason'), d.get('native')))
    span_refused = [e for e in events if e.get('eventType') == 'v2.trail.refused' and (e.get('payload') or {}).get('reason') == 'spanImplausible']
    pit_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.pit.summary'), {})
    ps = pit_sum.get('patrolStops')
    brakes = [e for e in events if e.get('eventType') == 'motion.stall' and (e.get('payload') or {}).get('kind') == 'brake']
    patrol_brakes = [e for e in brakes if 'PatrollingData.set_Status' in str((((e.get('payload') or {}).get('attribution') or {}).get('lastStop') or {}).get('stack'))
                     and ((((e.get('payload') or {}).get('attribution') or {}).get('lastStop') or {}).get('ageSeconds') or 99) < 2.5]
    bodies = [((e.get('payload') or {}).get('attribution') or {}).get('body') for e in brakes]
    bodies = [b for b in bodies if isinstance(b, dict)]
    import math
    prev, sprint = {}, []
    for e in events:
        if e.get('eventType') != 'followerSnapshot':
            continue
        b, pl, t = nick(e), e.get('payload') or {}, e.get('raidTime') or 0
        pos = pl.get('botPosition')
        if not pos:
            continue
        if b in prev:
            t0, p0 = prev[b]
            if 0.05 < t - t0 < 2.5 and pl.get('playerState') == 'Sprint' and not pl.get('combat'):
                sprint.append(math.hypot(pos['x'] - p0['x'], pos['z'] - p0['z']) / (t - t0))
        prev[b] = (t, pos)
    if not ramps and not span_refused and ps is None and not brakes:
        return
    w('')
    w('## RC173d Walked ramps, patrol-status stops, follower sprint speed')
    if ramps:
        w('- Walk links climbing more than 3 m (id kind dy published reason native): ' + '; '.join('#%s %s %s %s %s %s' % r for r in ramps[:10]))
    w('- Trail steps refused as spanImplausible: %d (target 0)' % len(span_refused))
    if ps is not None:
        w('- Patrol-status stops: guard installed %s (%s patches), refused %s, let through %s' % (ps.get('installed'), ps.get('patches'), ps.get('refused'), ps.get('admitted')))
    w('- Brakes %d, after a patrol-status stop (within 2.5 s) %d' % (len(brakes), len(patrol_brakes)))
    if bodies:
        aim = sum(1 for b in bodies if b.get('aiming'))
        blk = sum(1 for b in bodies if b.get('moverBlocked'))
        nos = sum(1 for b in bodies if b.get('noSprint'))
        near = sum(1 for b in bodies if 0 <= (b.get('nearestBody') if b.get('nearestBody') is not None else -1) < 1.5)
        turned = sum(1 for b in bodies if (b.get('lookVsMoveDeg') or -1) > 45)
        w('- Body at the brakes (RC173d): aiming %d, mover blocked %d, no sprint %d, another body within 1.5 m %d, look > 45 deg off the movement %d (of %d)' % (
            aim, blk, nos, near, turned, len(bodies)))
    if sprint:
        sprint.sort()
        w('- Follower speed in Sprint (not fighting): median %.2f m/s, p25 %.2f, under 2.5 m/s %d of %d (raid 20261118-230254: median 3.91, p25 1.78)' % (
            sprint[len(sprint) // 2], sprint[len(sprint) // 4], sum(1 for v in sprint if v < 2.5), len(sprint)))
    out['rc173d'] = {'ramps': len(ramps), 'rampsPublished': sum(1 for r in ramps if r[3]), 'spanRefused': len(span_refused),
                     'patrolStopsRefused': (ps or {}).get('refused'), 'patrolBrakes': len(patrol_brakes), 'brakes': len(brakes),
                     'sprintMedian': round(sprint[len(sprint) // 2], 2) if sprint else None}
    w('')

def rc173e_section(events, w, out):
    """RC173e: raid 20261119-111236 (Customs, the bridge) - the followers fell past DropDown #94's ledge to where the player's
    chain ended: landingInvalid, one teleported back to the top, both later sent back up to the WalkThrough's entry. A Drop
    landing below the settle window now counts on the chain's end or the NavMesh below, and the trail skips the chain steps the
    body already stands past. The general bots use F12 07c / 07d (default: the whole map, 40 bots) instead of 150 m / 16.
    Acceptance: lowerFloor landings, no Drop landingInvalid / teleport below the settle point, landedAhead, no lane back up."""
    drop_ids = set()
    for e in events:
        pl = e.get('payload') or {}
        if e.get('eventType') in ('v2.agent.crossing', 'v2.agent.result', 'v2.agent.failure') and pl.get('cls') == 'Drop':
            drop_ids.add((nick(e), pl.get('edgeId')))
    lower = [e for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('landing') == 'lowerFloor']
    invalid = [e for e in events if e.get('eventType') == 'v2.agent.failure' and (e.get('payload') or {}).get('cls') == 'Drop'
               and (e.get('payload') or {}).get('reason') == 'landingInvalid']
    drop_tp = [e for e in events if e.get('eventType') == 'v2.agent.teleport' and (nick(e), (e.get('payload') or {}).get('edgeId')) in drop_ids]
    landed = [e for e in events if e.get('eventType') == 'v2.trail.landedAhead']
    lane_up = [e for e in events if e.get('eventType') == 'v2.trail.chain' and (e.get('payload') or {}).get('step') == 'laneBack'
               and ((e.get('payload') or {}).get('nextDy') or 0) > 1.5]
    gen = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.general.summary'), None)
    if not lower and not invalid and not drop_tp and not landed and not lane_up and gen is None:
        return
    w('')
    w('## RC173e Drops onto the floor below, chain steps landed past, general bots on the whole map')
    w('- Drop crossings that landed on the floor below the settle point (lowerFloor): %d' % len(lower))
    w('- Drop landingInvalid: %d, teleports on a Drop: %d (raid 20261119-111236: 2 and 1)' % (len(invalid), len(drop_tp)))
    for e in (invalid + drop_tp)[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s %s #%s %s body %s' % (e.get('raidTime') or 0, nick(e), e.get('eventType'), pl.get('edgeId'), pl.get('reason') or '', pl.get('body') or pl.get('to')))
    w('- Chain steps the body landed past (v2.trail.landedAhead): %d' % len(landed))
    for e in landed[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s after episode %s -> episode %s (%s #%s), cursor %s -> %s' % (e.get('raidTime') or 0, nick(e), pl.get('after'), pl.get('episode'),
                                                                                  pl.get('kind'), pl.get('legacyEdge'), pl.get('cursorFrom'), pl.get('cursorTo')))
    w('- Lanes back toward an entry more than 1.5 m above the body: %d (target 0; raid 20261119-111236: 2)' % len(lane_up))
    if gen is not None:
        g = gen.get('general') or {}
        c = gen.get('candidates') or {}
        rej = c.get('rejected') or {}
        w('- General bots: range %s (whole map %s), limit %s; last refresh AI %s, picked %s, far %s, cut beyond the limit %s; peak %s' % (
            g.get('maxDistance'), g.get('wholeMap'), g.get('maxBots'), c.get('ai'), c.get('picked'), rej.get('far', 0), c.get('cutBeyondNearest'), g.get('peak')))
        w('- General agents: links found on a route %s, started %s, crossed %s, failed %s' % (g.get('takeovers'), g.get('started'), g.get('crossed'), g.get('failed')))
    out['rc173e'] = {'lowerFloor': len(lower), 'dropLandingInvalid': len(invalid), 'dropTeleports': len(drop_tp), 'landedAhead': len(landed),
                     'laneUp': len(lane_up), 'generalWholeMap': ((gen or {}).get('general') or {}).get('wholeMap')}
    w('')

def rc173f_section(events, w, out):
    """RC173f: raid 20261119-143334 (Customs) - Vault #126 at the top of the slope WalkThrough: every follower and general bot
    arrived running along the line 0.33 - 0.38 m before the raw start and walked 1.2 m back for its lead-in (turned round);
    the bridge DropDown #94 (and #303 / #302) was held because the legacy recorder disabled its record, both followers ran a
    57 m detour, and the detour then drew a wrongDirection teleport (the watchdog measured the path through BT's links).
    Acceptance: walk-backs while running along the line near 0, rolling starts crossing, learningAuditHeld chases only where
    the plain path is short, no wrongDirection teleport with plainDirection true."""
    starts = []
    for e in events:
        if e.get('eventType') != 'v2.agent.crossing':
            continue
        pl = e.get('payload') or {}
        v = pl.get('vault')
        j = pl.get('jump')
        if v:
            st = v.get('start') or {}
            starts.append((e, 'vault', v.get('phase'), st.get('rolling'), pl.get('speed') or 0, v.get('forward'), v.get('lateral'), v.get('heading')))
        elif j:
            starts.append((e, 'jump', j.get('phase'), j.get('rolling'), pl.get('speed') or 0, j.get('forward'), j.get('lateral'), None))
    rolling = [x for x in starts if x[3]]
    # the RC173e-and-before shape: a lead-in started while running along the line, close to the raw start
    walkback = [x for x in starts if x[2] == 'LeadIn' and not x[3] and x[4] >= 1.0 and x[5] is not None and -1.2 <= x[5] <= 0
                and abs(x[6] or 0) <= 0.5 and (x[7] is None or x[7] <= 24)]
    results = {}
    for e in events:
        if e.get('eventType') in ('v2.agent.result', 'v2.agent.failure'):
            pl = e.get('payload') or {}
            v = pl.get('vault') or pl.get('jump') or {}
            st = v.get('start') if isinstance(v.get('start'), dict) else v
            if isinstance(st, dict) and st.get('rolling'):
                key = 'crossed' if e.get('eventType') == 'v2.agent.result' and pl.get('outcome') == 'crossed' else 'failed'
                results[key] = results.get(key, 0) + 1
                if st.get('rollingMissed'):
                    results['missedOnce'] = results.get('missedOnce', 0) + 1
    held_x = [e for e in events if e.get('eventType') == 'v2.trail.heldCrossed']
    held_chase = [e for e in events if e.get('eventType') == 'v2.trail.chase' and (e.get('payload') or {}).get('reason') == 'learningAuditHeld']
    wd = [e for e in events if e.get('eventType') == 'v2.watchdog' and (e.get('payload') or {}).get('reason') == 'wrongDirection']
    wd_tp = [e for e in wd if (e.get('payload') or {}).get('action') == 'teleported']
    wd_plain = [e for e in wd if (e.get('payload') or {}).get('plainDirection')]
    if not starts and not held_x and not held_chase and not wd:
        return
    w('')
    w('## RC173f Rolling starts, held records crossed, the watchdog plain direction')
    w('- Vault / Climb / Jump starts: %d, rolling %d (crossed %d, failed %d, missed once and walked back %d)' % (
        len(starts), len(rolling), results.get('crossed', 0), results.get('failed', 0), results.get('missedOnce', 0)))
    w('- Lead-ins started while running along the line (turn-round walk-backs): %d (target 0; raid 20261119-143334: 5 of 8, all #126)' % len(walkback))
    for x in walkback[:6]:
        e = x[0]
        w('  - %.1f s %s %s #%s speed %.2f forward %s lateral %s heading %s' % (e.get('raidTime') or 0, nick(e), x[1], (e.get('payload') or {}).get('edgeId'), x[4], x[5], x[6], x[7]))
    w('- Held records crossed (plain NavMesh does not walk them): %d; still chased as learningAuditHeld: %d (raid 20261119-143334: 0 and 5)' % (len(held_x), len(held_chase)))
    for e in (held_x + held_chase)[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s %s %s #%s plain %s' % (e.get('raidTime') or 0, nick(e), e.get('eventType'), pl.get('kind'), pl.get('legacyEdge'), pl.get('plain')))
    w('- Watchdog wrongDirection: %d (plain direction counted %d), teleported %d (raid 20261119-143334: 2 teleports)' % (len(wd), len(wd_plain), len(wd_tp)))
    out['rc173f'] = {'starts': len(starts), 'rolling': len(rolling), 'rollingCrossed': results.get('crossed', 0), 'walkBacks': len(walkback),
                     'heldCrossed': len(held_x), 'heldChases': len(held_chase), 'wrongDirection': len(wd), 'wrongDirectionTeleports': len(wd_tp)}
    w('')

# RC188: the recorder's refusals by what they mean. A size window (the legacy "implausible") is gone; what is left is a
# failed demonstration, one the plain NavMesh walks, or one where nothing moved.
RC188_FAILED = ('timeout', 'airborneTimeout', 'unreachable', 'cancelledForVaultClimb', 'teleport', 'aboveReach')
RC188_NOT_NEEDED = ('navMeshWalks',)
RC188_NOTHING = ('notADrop', 'notAJump', 'inPlace', 'tooShort')


def rc188_group(r):
    r = r or ''
    if r.startswith('intake') or r in RC188_NOT_NEEDED:
        return 'notNeeded'
    if r in RC188_FAILED:
        return 'failed'
    if r in RC188_NOTHING:
        return 'nothingMoved'
    return 'sizeWindow' if r == 'implausible' else 'other'


# RC191: the event types only the legacy core wrote (its learner, its capability executor and its writer authority)
LEGACY_EVENT_RE = re.compile(r'^(learningV|capability|playerTraversal|playerWalkThrough|playerNatural|playerVault|playerJump|'
                             r'privateWalkThrough|movementWriter|movementPhysical|traversalLowValue|traversalEdgeQuarantined|'
                             r'traversalPerfSpike|walkThroughPrecision|walkThroughCandidate|learning\.intake\.)|^playerState$')


def _rc203_who(e):
    b = e.get('bot')
    return b.get('nickname') if isinstance(b, dict) else b


def _rc203_leader_speed(events):
    """The player's planar speed around a raid time from the breadcrumbs (None when too few)."""
    crumbs = [(e.get('raidTime') or 0, (e.get('payload') or {}).get('position')) for e in events if e.get('eventType') == 'playerBreadcrumb']
    crumbs = [c for c in crumbs if isinstance(c[1], dict)]
    times = [c[0] for c in crumbs]

    def speed_at(t):
        if len(crumbs) < 2:
            return None
        i = bisect.bisect_left(times, t - 0.5)
        j = bisect.bisect_left(times, t + 0.5)
        i, j = min(max(i, 0), len(crumbs) - 1), min(max(j, 0), len(crumbs) - 1)
        if j <= i or crumbs[j][0] - crumbs[i][0] <= 0.05:
            return None
        a, b = crumbs[i][1], crumbs[j][1]
        return math.hypot(b['x'] - a['x'], b['z'] - a['z']) / (crumbs[j][0] - crumbs[i][0])
    return speed_at


def rc203_intended_stops(events):
    """RC203: the crossed v2.agent.result payloads (by id) whose slow-down was an intended stop: a nearLeader hand-back to
    Stop beside a standing player (< 1 m/s) within 1 s before, no fight. From RC203 the result says so itself
    (rejoin.intendedStop, brake false); older builds are judged from the hand-back event (the breadcrumbs' speed before RC202)."""
    speed_at = _rc203_leader_speed(events)
    stops = collections.defaultdict(list)
    for e in events:
        if e.get('eventType') != 'v2.pit.handback':
            continue
        p = e.get('payload') or {}
        if p.get('mode') != 'Stop' or str(p.get('why') or '').split(':')[0] != 'nearLeader' or p.get('combat'):
            continue
        spd = p.get('leaderSpeed')
        if not isinstance(spd, (int, float)):
            spd = speed_at(e.get('raidTime') or 0)
        if isinstance(spd, (int, float)) and 0 <= spd < 1.0:
            stops[_rc203_who(e)].append(e.get('raidTime') or 0)
    out = set()
    for e in events:
        if e.get('eventType') != 'v2.agent.result':
            continue
        p = e.get('payload') or {}
        r = p.get('rejoin') or {}
        if 'intendedStop' in r:
            if r.get('intendedStop'):
                out.add(id(p))
            continue
        if not r.get('brake'):
            continue
        t = e.get('raidTime') or 0
        if any(0 <= t - s <= 1.0 for s in stops.get(_rc203_who(e), [])):
            out.add(id(p))
    return out


def rc270_section(events, w, out):
    """RC270 (2.1.1). Raid 20261214-111642 (a large map, RC269): the game's mover puts a bot's body on the NavMesh's height,
    so at a small door in a concrete fence, whose threshold stood 0.36 m over the NavMesh across the whole doorway, the
    bodies went through it; a cut there could only disconnect the door, and the player walking on the threshold's top was
    taken for walking the spot, which refused it. Now the player on a surface above a spot marks it as a step: never cut,
    and from two passages the bodies the game puts there are lifted onto the surface (so is a spot whose cut disconnected
    the NavMesh round it)."""
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = ((summaries[-1].get('rc269') if summaries else None) or {}).get('clipSpots') or {}
    on_top = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.playerOnTop']
    made = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.lift']
    lifted = [e for e in events if e.get('eventType') == 'v2.clipSpot.lifted']
    refused = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.refused']
    store = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.store' and (e.get('payload') or {}).get('action') == 'read']
    by_spot = collections.Counter((e.get('payload') or {}).get('spot') for e in lifted)
    bots = collections.Counter((e.get('bot') or {}).get('nickname') for e in lifted)
    rises = [float((e.get('payload') or {}).get('rise') or 0) for e in lifted]
    w('')
    w('## RC270 bodies lifted onto a threshold the NavMesh runs through')
    w(f"- Lift hook {'-' if last.get('liftHooked') is None else ('on' if last.get('liftHooked') else 'off')}; lift spots at the raid start {store[-1].get('lifts', '-') if store else '-'}, "
      f"made this raid {len(made)} " + (', '.join(f"#{p.get('spot')} {p.get('why')}" for p in made[:6]) if made else ''))
    w(f"- Player on a spot's top {len(on_top)} " + (', '.join(f"#{p.get('spot')} +{p.get('dy')} m" for p in on_top[:6]) if on_top else '')
      + f"; refused as the player walks it at the bodies' height {len(refused)}")
    w(f"- Bodies lifted (logged at most every 3 s per body and spot) {len(lifted)}, frames {last.get('liftedFrames', '-')}"
      + (f", rise {min(rises):.2f} - {max(rises):.2f} m" if rises else '')
      + (' (' + ', '.join(f'#{s} x{n}' for s, n in by_spot.most_common(6)) + '; ' + ', '.join(f'{b} x{n}' for b, n in bots.most_common(6)) + ')' if lifted else '')
      + f"; errors {last.get('liftErrors', '-')}")
    out['rc270'] = {'liftHooked': last.get('liftHooked'), 'liftSpotsMade': len(made), 'playerOnTop': len(on_top), 'lifted': len(lifted),
                    'liftedFrames': last.get('liftedFrames'), 'refused': len(refused)}


def rc269_section(events, w, out):
    """RC269 (2.1.1). Raid 20261213-225856 (a large map, RC268): beside a small door with a threshold the NavMesh had a low
    strip that cut the doorway's corner 0.25 - 0.3 m below the threshold's top; followers walked it and went through the
    threshold (about 100 of their path corners ran over it), while the player and a follower that gave way stepped onto the
    threshold's top - NavMesh too. Now a follower walking on the NavMesh inside something solid (a surface straight over its
    feet, or a wall) is a passage; three passages at one spot cut a small disc out of the NavMesh there, checked like a fall
    spot (and undone when the NavMesh round it no longer joins up or goes the long way)."""
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = ((summaries[-1].get('rc269') if summaries else None) or {}).get('clipSpots') or {}
    passages = [e for e in events if e.get('eventType') == 'v2.clipSpot.passage']
    cuts = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.cut']
    checks = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.verified']
    refused = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.refused']
    held = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.clipSpot.held']
    kinds = collections.Counter((e.get('payload') or {}).get('kind') for e in passages)
    after_cut = sum(1 for e in passages if (e.get('payload') or {}).get('cut'))
    spots = collections.OrderedDict()
    for e in passages:
        p = e.get('payload') or {}
        spots[p.get('spot')] = p
    undone = collections.Counter(c.get('why') for c in checks if not c.get('kept'))
    kept = sum(1 for c in checks if c.get('kept'))
    w('')
    w('## RC269 followers inside something solid on the NavMesh, spots cut out of it')
    w(f"- Passages {len(passages)} (surface over the feet {kinds.get('sunk', 0)}, in a wall {kinds.get('wall', 0)}); "
      f"probes {last.get('probes', '-')}, hits on terrain / doors / bodies left out {last.get('excludedHits', '-')}")
    for sid, p in list(spots.items())[:6]:
        a = p.get('at') or {}
        w(f"  - spot {sid}: {p.get('passages')} passage(s), radius {p.get('radius')} m, last at ({a.get('x')}, {a.get('y')}, {a.get('z')}), "
          f"{p.get('kind')}" + (f" {p.get('sink')} m" if p.get('sink') is not None else '') + (f", {p.get('what')}" if p.get('what') else '')
          + (', cut' if p.get('cut') else '') + (', refused' if p.get('refused') else ''))
    w(f"- Cuts {len(cuts)} (raid start {sum(1 for c in cuts if c.get('origin') == 'raidStart')}, live {sum(1 for c in cuts if c.get('origin') == 'live')}, "
      f"grown {sum(1 for c in cuts if c.get('origin') == 'grown')}); kept {kept}, undone {sum(undone.values())} "
      + (', '.join(f'{k} {v}' for k, v in undone.items()) if undone else '')
      + f"; held by a link end {len(held)}; refused as the player walks there {len(refused)}")
    w(f"- Passages at a spot already cut {after_cut} (should stay near 0: the cut keeps the followers on the walkable way)")
    out['rc269'] = {'passages': len(passages), 'sunk': kinds.get('sunk', 0), 'wall': kinds.get('wall', 0), 'spots': len(spots), 'cuts': len(cuts),
                    'kept': kept, 'undone': dict(undone), 'held': len(held), 'playerWalks': len(refused), 'afterCut': after_cut}


def rc268_section(events, w, out):
    """RC268 (2.1.0). Raid 20261213-215932 (a large map, RC267): Leon was sent to a vault's start on top of a crate 6 m up a
    ramp; the route was called replaced after 1 s each time (the mover's next waypoint lay 4.7 m from the start, its path
    ended there) and given back, and his own follow took the 220 m way round - he ran back and forth and drifted 120 m away.
    Two walk lanes through the old gas station's small door (a step: a WalkThrough and a Vault) were built as NavMesh where two vaults run (followers
    stood 9 - 11 s there), and patches with 1 m of room per side reached through walls by small doors (bodies snapped
    0.7 - 1.25 m in a frame). Now the route is judged by its path's end, such lanes stay links and sides count at most 0.6 m."""
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('rc268') if summaries else None) or {}
    lost = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.pit.routeLost' and (e.get('payload') or {}).get('cause') == 'replaced']
    reissues = sum(1 for p in lost if p.get('phase') == 'reissue')
    givebacks = sum(1 for p in lost if p.get('phase') == 'giveBack')
    crosses = collections.Counter(((e.get('bot') or {}).get('nickname'), (e.get('payload') or {}).get('episode'))
                                  for e in events if e.get('eventType') == 'v2.trail.cross')
    retried = sorted(((b, ep, n) for (b, ep), n in crosses.items() if n >= 3), key=lambda x: -x[2])
    patches = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.navPatch']
    obstacle = [p for p in patches if p.get('result') == 'obstacleLink']
    built = [p for p in patches if p.get('result') == 'built']
    bridged = [p for p in patches if p.get('result') == 'bridged']
    walk_max = max([float(p.get('walkable') or 0) for p in built] or [0])
    seam_max = max([float(p.get('seamWidth') or 0) for p in built] or [0])
    bridge_max = max([float(x or 0) for p in bridged for x in (p.get('widths') or [])] or [0])
    ends = [tuple(p[k]) for p in built + bridged for k in ('staging', 'settle') if isinstance(p.get(k), list) and len(p[k]) == 3]
    snaps = 0
    for e in events:
        if e.get('eventType') != 'v2.motion.quality':
            continue
        p = e.get('payload') or {}
        a = p.get('at')
        if float(p.get('maxStep') or 0) < 0.5 or int(p.get('teleports') or 0) > 0 or not isinstance(a, list) or len(a) != 3:
            continue
        if any(math.hypot(a[0] - q[0], a[2] - q[2]) <= 3.0 and abs(a[1] - q[1]) <= 2.0 for q in ends):
            snaps += 1
    w('')
    w('## RC268 routes judged by their path end, walk lanes over a vault stay links, patch sides at most 0.6 m')
    w(f"- Routes called replaced: re-issued {reissues}, given back {givebacks} (RC267 raid: 23 / 7); kept because the path ends at the target "
      f"{last.get('routeEndKept', '-')} s; a follower sent to the same step 3+ times: {len(retried)} "
      + (', '.join(f'{b} #{ep} x{n}' for b, ep, n in retried[:4]) if retried else '') + " (RC267 raid: Leon #8 x6)")
    w(f"- Walk lanes kept links over a vault or jump (obstacleLink) {len(obstacle)} "
      + (', '.join(f"#{p.get('edgeId')}/{p.get('kind')} #{p.get('obstacle')}" for p in obstacle[:6]) if obstacle else '')
      + f"; sides cut to the proven room {last.get('sidesCapped', '-')}")
    w(f"- Widest patch walkable {walk_max:.2f} m, seam {seam_max:.2f} m, bridge {bridge_max:.2f} m (RC267 raid: 1.80 / 1.00 / 1.00; now at most 0.60 / 0.50 / 0.50)")
    w(f"- Body snaps (a frame step of 0.5 m or more, no teleport) within 3 m of a patch or bridge end {snaps} (RC267 raid: 19)")
    out['rc268'] = {'replacedReissues': reissues, 'replacedGiveBacks': givebacks, 'routeEndKept': last.get('routeEndKept'), 'stepRetried': len(retried),
                    'obstacleLink': len(obstacle), 'walkableMax': walk_max, 'seamMax': seam_max, 'bridgeMax': bridge_max, 'snapsNearPatches': snaps}


def rc267_section(events, w, out):
    """RC267 (2.1.0). Raid 20261213-174709 (a large map, RC266): with the player on the dormitory stairs' top landing beside a
    door, Chris's own follow kept sending him to a point 4 m past the door; his path passed 0.75 m from the player (not on the
    way at 0.7 m) and the rest judged only the straight line, so he walked up into the player every 2 s for 36 s (0 writes
    refused). On the long lower flight a follower 2.5 m above its foot found no spot. Now the player is on a way within 1 m,
    a waiting follower is not walked on through the one ahead, the rest looks at the way walked and a flight walk-ahead may
    go as deep as the flight."""
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('rc267') if summaries else None) or {}
    holds = [e for e in events if e.get('eventType') == 'v2.column.hold' and (e.get('payload') or {}).get('behind') == 'player']
    rel = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.column.release']
    restops = sum(int(p.get('restops') or 0) for p in rel)
    rests = [e.get('payload') or {} for e in events if e.get('eventType') == 'yield.rest']
    way_through = sum(int(p.get('wayThrough') or 0) for p in rests)
    # the same follower pushed back from the player again within 4 s (a follower walking up into a standing player)
    repeats, lastp = 0, {}
    for e in events:
        if e.get('eventType') != 'yield.start' or (e.get('payload') or {}).get('other') != 'player':
            continue
        b, t = (e.get('bot') or {}).get('nickname'), e.get('raidTime', 0)
        if b in lastp and t - lastp[b] <= 4.0:
            repeats += 1
        lastp[b] = t
    contacts = [e.get('payload') or {} for e in events if e.get('eventType') == 'yield.contact']
    never = [p for p in contacts if not p.get('yieldedDuringContact')]
    no_opt = [e for e in events if e.get('eventType') == 'yield.noSpot' and (e.get('payload') or {}).get('other') == 'player'
              and (e.get('payload') or {}).get('planner') == 'noOptions']
    w('')
    w('## RC267 no walk round the player through a door, a waiting follower stays put, deeper flight walk-aheads')
    w(f"- Waits before the player {len(holds)} (RC266 raid: 17); movers stopped again while waiting {restops} (summary {last.get('restops', '-')}), "
      f"writes refused through the one ahead {last.get('throughRefused', '-')}, NavMesh paths of writes {last.get('pathQueries', '-')}")
    w(f"- Rest refusals by the way walked {way_through} (summary {last.get('restWayRefusals', '-')}); yields from the player repeated within 4 s by the same follower "
      f"{repeats} (RC266 raid: 62)")
    w(f"- Player contacts {len(contacts)} (RC266 raid: 16), never yielded {len(never)} (RC266 raid: 4); yields to the player with no option at all "
      f"{len(no_opt)} (RC266 raid: 32); flight walk-aheads deeper than 2.2 m {last.get('deepFlightLeads', '-')}")
    out['rc267'] = {'playerHolds': len(holds), 'restops': restops, 'throughRefused': last.get('throughRefused'), 'restWayRefusals': way_through,
                    'repeatYields': repeats, 'contactsNeverYielded': len(never), 'noOptions': len(no_opt), 'deepFlightLeads': last.get('deepFlightLeads')}


def rc266_section(events, w, out):
    """RC266 (2.1.0). Raid 20261213-171742 (a large map, RC265): Ghost stood 11 s on the dormitory stairs' upper flight with
    the game's grounded flag off, so he never yielded when the player walked into him (1.7 s, 2.3 s); and with the player on
    the top landing by the door Chris walked up into him every 1 - 2 s. Now a body standing on the NavMesh is grounded for the
    yield, and the player is the front of the line in a narrow way."""
    ends = collections.Counter((e.get('payload') or {}).get('endReason') for e in events if e.get('eventType') == 'yield.end')
    rests = collections.Counter((e.get('payload') or {}).get('endReason') for e in events if e.get('eventType') == 'yield.rest')
    contacts = [e.get('payload') or {} for e in events if e.get('eventType') == 'yield.contact']
    air = [p for p in contacts if p.get('followerState') == 'airborne']
    never = [p for p in contacts if not p.get('yieldedDuringContact')]
    holds = [e for e in events if e.get('eventType') == 'v2.column.hold' and (e.get('payload') or {}).get('behind') == 'player']
    rel = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.column.release' and (e.get('payload') or {}).get('behind') == 'player']
    reasons = collections.Counter(str(p.get('reason')).split(':')[0] for p in rel)
    secs = sorted(p.get('seconds') or 0 for p in rel)
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('rc266') if summaries else None) or {}
    w('')
    w('## RC266 standing on stairs is not airborne, followers wait before the player in a narrow way')
    w(f"- Bodies the game called airborne that stood on the NavMesh (could yield): {last.get('perchSaves', '-')}; yields ended 'airborne' {ends.get('airborne', 0)} (RC265 raid: 18), "
      f"rests ended 'busy:airborne' {rests.get('busy:airborne', 0)} (RC265 raid: 18)")
    w(f"- Player contacts {len(contacts)}: follower airborne {len(air)} (RC265 raid: 4), never yielded {len(never)} (RC265 raid: 5), longest {max([p.get('seconds') or 0 for p in contacts] or [0])} s (RC265 raid: 2.34)")
    w(f"- Waits before the player: {len(holds)} (summary {last.get('playerHolds', '-')}); ended {dict(reasons)}; median {secs[len(secs) // 2] if secs else 0} s, longest {secs[-1] if secs else 0} s")
    for e in holds[:6]:
        p = e.get('payload') or {}
        w(f"  - {e.get('raidTime', 0):.1f} s {(e.get('bot') or {}).get('nickname')}: gap {p.get('gap')} m, from {p.get('from')}, at {p.get('at')}")
    out['rc266'] = {'perchSaves': last.get('perchSaves'), 'airborneEnds': ends.get('airborne', 0), 'airborneRests': rests.get('busy:airborne', 0),
                    'contactsAirborne': len(air), 'contactsNeverYielded': len(never), 'playerHolds': len(holds)}


def rc265_section(events, w, out):
    """RC265 (2.1.0). Raid 20261213-161936 (a large map, RC264): with the player on the dormitory stairs' upper landing all four
    followers walked into the small middle landing (the only place within 5 m of him), pushed into each other and swapped places
    by yields for 20 s; when he came down every way out ran through a teammate and the first yield came 1.5 - 5 s late. Now a
    follower waits behind a teammate standing on its way in a narrow place (1.6 m), never walks through it to the player, and a
    yield takes the line behind it along."""
    holds = [e for e in events if e.get('eventType') == 'v2.column.hold']
    rel = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.column.release']
    reasons = collections.Counter(str(p.get('reason')).split(':')[0] for p in rel)
    secs = sorted(p.get('seconds') or 0 for p in rel)
    pair = [e for e in events if e.get('eventType') == 'yield.contactFollowers']
    tm = [e for e in events if e.get('eventType') == 'yield.start' and (e.get('payload') or {}).get('other') not in ('player', 'group')]
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('rc265') if summaries else None) or {}
    col = last.get('column') or {}
    w('')
    w('## RC265 teammates wait in line in a narrow way, the line behind a yield moves too')
    w(f"- Waits behind a teammate: {len(holds)} (from the follow way before it started {sum(1 for e in holds if (e.get('payload') or {}).get('from') == 'way')}); "
      f"ended {dict(reasons)}; median {secs[len(secs) // 2] if secs else 0} s, longest {secs[-1] if secs else 0} s")
    w(f"- Summary: own-follow writes refused while waiting {col.get('writesRefused', '-')}, follow ways through a teammate refused {col.get('waysRefused', '-')}, "
      f"yields to a waiting teammate skipped {col.get('yieldsSkipped', '-')}, teammates seen ahead in the open (not waited for) {col.get('openSkips', '-')}, "
      f"line recruited behind a yield {last.get('chainRecruits', '-')}, hand-back routes turned into a stop {last.get('handBackStops', '-')}")
    w(f"- Yields to a teammate {len(tm)} (RC264 raid: 67), teammate body contacts {len(pair)} (RC264 raid: 20, longest 5.18 s), "
      f"longest now {max([(e.get('payload') or {}).get('seconds') or 0 for e in pair] or [0])} s")
    for e in holds[:8]:
        p = e.get('payload') or {}
        w(f"  - {e.get('raidTime', 0):.1f} s {(e.get('bot') or {}).get('nickname')} behind {p.get('behind')}: gap {p.get('gap')} m, narrow {p.get('narrow')}, from {p.get('from')}, player {p.get('leader')} m, at {p.get('at')}")
    out['rc265'] = {'holds': len(holds), 'releases': dict(reasons), 'teammateYields': len(tm), 'teammateContacts': len(pair),
                    'writesRefused': col.get('writesRefused'), 'waysRefused': col.get('waysRefused'), 'chainRecruits': last.get('chainRecruits')}


def rc264_section(events, w, out):
    """RC264 (2.1.0). Raid 20261213-153922 (a large map, RC263): the dormitory stairs were NavMesh end to end, but a
    follower fell 4 m off the middle flight while it yielded (per-frame input straight at the next corner), the game's mover
    snapped bodies that left the NavMesh back 2 - 3 m and the teleport guard moved one again (a respot 2.1 m up the same
    staircase); 163 of 191 yields were in that stairwell, in 1 m hops. Now a yield walks along its way's line, stops beside
    it, off the NavMesh or in the air, ends only at its spot's height; on a flight it walks ahead past the player's reach;
    a short move by someone else that leaves the body on the NavMesh is not answered with a respot."""
    starts = [e.get('payload') or {} for e in events if e.get('eventType') == 'yield.start']
    ends = [e.get('payload') or {} for e in events if e.get('eventType') == 'yield.end']
    by = collections.Counter(p.get("endReason") for p in ends)
    flight = sum(1 for p in starts if p.get('flight'))
    planned, fell = {}, []
    for e in events:
        et = e.get('eventType')
        if et not in ('yield.start', 'yield.end'):
            continue
        bot = (e.get('bot') or {}).get('nickname')
        p = e.get('payload') or {}
        if et == 'yield.start':
            planned[bot] = p.get('dy') or 0
        elif p.get('endReason') == 'arrived' and (p.get('dyAtEnd') or 0) < planned.get(bot, 0) - 1.0:
            fell.append(p)  # ended over its spot more than 1 m below the spot's height
    tps = [e for e in events if e.get('eventType') == 'v2.teleport']
    writers = collections.Counter((e.get("payload") or {}).get("writer") or "none" for e in tps)
    skipped = [e for e in events if e.get('eventType') == 'v2.teleport.respotSkipped']
    respots = [e for e in events if e.get('eventType') == 'v2.teleport.respot']
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('rc264') if summaries else None) or {}
    y = last.get('yield') or {}
    w('')
    w('## RC264 yields along their line, stair flights in one walk, the game\'s mover snaps')
    w(f"- Yields started {len(starts)}, along a stair flight {flight}; ends by the walk rules: offPath {by.get('offPath', 0)}, "
      f"offNavMesh {by.get('offNavMesh', 0)}, otherFloor {by.get('otherFloor', 0)}, airborne {by.get('airborne', 0)}; "
      f"'arrived' over 1 m below the spot (a fall before RC264) {len(fell)} (target 0)")
    w(f"- Summary: flight searches {y.get('flightSearches', '-')}, flight yields {y.get('flightYields', '-')}, "
      f"turned back onto the line {y.get('recentered', '-')}, step ends {y.get('stepEnds', '-')}")
    w(f"- Teleports by writer {dict(writers)}; the game's mover snaps {last.get('moverSnaps', '-')}; respots {len(respots)}, "
      f"left alone (short move, body on the NavMesh) {len(skipped)}")
    for e in skipped[:8]:
        p = e.get('payload') or {}
        w(f"  - {e.get('raidTime', 0):.1f} s {(e.get('bot') or {}).get('nickname')}: {p.get('problem')} after {p.get('writer')} {p.get('length')} m at {p.get('at')} (dy {p.get('dy')})")
    out['rc264'] = {'flightYields': flight, 'offPath': by.get('offPath', 0), 'offNavMesh': by.get('offNavMesh', 0),
                    'otherFloor': by.get('otherFloor', 0), 'airborne': by.get('airborne', 0), 'fellArrived': len(fell),
                    'moverSnapTeleports': writers.get('moverSnap', 0), 'respotsSkipped': len(skipped)}


def rc263_section(events, w, out):
    """RC263 (2.1.0). Raid 20261213-150228 (a large map, RC262): the dormitory's lower flight was built, the upper one was
    not tried - a door's middle lay within 1.2 m of its lane. A lane is now kept off the NavMesh only when it passes
    through a doorway (crosses the door's closed leaf); doors near a lane are logged (v2.navPatch doorBeside /
    doorCrossed)."""
    patch = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.navPatch']
    beside = [p for p in patch if p.get('result') == 'doorBeside']
    crossed = [p for p in patch if p.get('result') == 'doorCrossed']
    still = [p for p in patch if p.get('result') == 'notTried' and p.get('why') == 'doorOnLane']
    w('')
    w('## RC263 walk lanes kept off the NavMesh only by a door they pass through')
    w(f"- Doors near a walk lane: beside {len(beside)}, passed through {len(crossed)}; lanes not tried for a door {len(still)}")
    for p in (crossed + beside)[:16]:
        w(f"  - #{p.get('edgeId')} {p.get('result')}: door {p.get('door')}, lane piece {p.get('segment')}, middle {p.get('mid')}, hinge {p.get('hinge')}, leaf end {p.get('leafEnd')}{', no leaf' if p.get('noLeaf') else ''}")
    out['rc263'] = {'doorsBeside': len(beside), 'doorsCrossed': len(crossed), 'notTriedForDoor': len(still)}


def rc262_section(events, w, out):
    """RC262 (2.1.0). Raid 20261213-135623 (a large map, RC261): the dormitory's outside flights were not patched - one
    refused as too narrow (0.77 m of room), the other found no hole (its breaks are cracks at the foot of each flight, every
    sample within 0.2 m of NavMesh). Neighbouring lane samples are now checked for a way between them; a crack gets a short
    two-way Walkable link (v2.navPatch result 'bridged', or 'built' with bridges). A narrow lane is built with a fitted
    radius (radius below 0.3). Walk links not tried say why (result 'notTried'). A test bot opening a door is no longer
    taken for stuck (test.result doorWaits)."""
    patch = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.navPatch']
    bridged = [p for p in patch if p.get('result') == 'bridged']
    built = [p for p in patch if p.get('result') == 'built']
    with_bridges = [p for p in built if (p.get('bridges') or 0) > 0]
    fitted = [p for p in built if isinstance(p.get('radius'), (int, float)) and 0 < p.get('radius') < 0.299]
    bridge_failed = [p for p in patch if p.get('result') == 'failed' and p.get('kind') == 'bridge']
    not_tried = [p for p in patch if p.get('result') == 'notTried']
    results = [e.get('payload') or {} for e in events if e.get('eventType') == 'test.result']
    door_waits = sum(int(p.get('doorWaits') or 0) for p in results)
    stuck = [e.get('payload') or {} for e in events if e.get('eventType') == 'test.stuck']
    stuck_door = [s for s in stuck if (((s.get('probe') or {}).get('player')) or {}).get('state') == 'DoorInteractState']
    w('')
    w('## RC262 stair cracks bridged, narrow lanes patched, test bots wait at doors')
    w(f"- Lanes joined by bridges only {len(bridged)}, patches with bridges {len(with_bridges)}, patches with a fitted radius {len(fitted)}, bridges that failed their check {len(bridge_failed)}")
    for p in bridged[:12]:
        w(f"  - #{p.get('edgeId')} bridged: lane {p.get('lane')} m, cracks at {p.get('cracks')} m, widths {p.get('widths')}, path {p.get('forward')} / back {p.get('back')} m, {p.get('ms')} ms")
    for p in fitted[:12]:
        w(f"  - #{p.get('edgeId')} built with radius {p.get('radius')}: walkable {p.get('walkable')} m, bridges {p.get('bridges')}")
    for p in bridge_failed[:12]:
        w(f"  - #{p.get('edgeId')} bridge FAILED {p.get('failure')}: cracks at {p.get('cracks')} m, path {p.get('forward')} / back {p.get('back')} m")
    reasons = {}
    for p in not_tried:
        reasons[p.get('why')] = reasons.get(p.get('why'), 0) + 1
    w(f"- Walk links not tried {len(not_tried)} {reasons if reasons else ''}")
    for p in not_tried[:16]:
        w(f"  - #{p.get('edgeId')}: {p.get('why')}{', cracks ' + str(p.get('cracks')) if p.get('cracks') else ''}")
    w(f"- Test bots: door interactions the stuck watch waited through {door_waits}; stuck while in a door interaction {len(stuck_door)} (target 0)")
    out['rc262'] = {'bridged': len(bridged), 'withBridges': len(with_bridges), 'fittedRadius': len(fitted), 'bridgeFailed': len(bridge_failed),
                    'notTried': len(not_tried), 'doorWaits': door_waits, 'stuckAtDoor': len(stuck_door)}


def rc260_section(events, w, out):
    """RC260 (2.1.0). Raid 20261212-165731 (a large map, RC259): an outside staircase whose flights only published walk
    links join; a follower standing on a flight outside a crossing had no NavMesh within 0.4 m and the game's own mover
    pulled it back 1.3 - 1.7 m in one frame. Proven walk links are now built into the NavMesh at raid start
    (v2.navPatch: built / covered / failed / refused / removed); owed steps over them are plain walking
    (v2.trail.navPatched). Follower snapshots off the NavMesh (strict.startSampled false) are counted."""
    patch = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.navPatch']
    built = [p for p in patch if p.get('result') == 'built']
    failed = [p for p in patch if p.get('result') == 'failed']
    covered = [p for p in patch if p.get('result') == 'covered']
    refused = [p for p in patch if p.get('result') == 'refused']
    removed = [p for p in patch if p.get('result') == 'removed']
    steps = [e for e in events if e.get('eventType') == 'v2.trail.navPatched']
    pubs = [((e.get('payload') or {}).get('navPatches')) for e in events if e.get('eventType') == 'link.publish']
    pubs = [x for x in pubs if isinstance(x, dict)]
    sums = [(((e.get('payload') or {}).get('rc260')) or {}) for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if isinstance(x, dict) and x]
    last = sums[-1] if sums else {}
    snaps = [e for e in events if e.get('eventType') == 'followerSnapshot']
    off = [e for e in snaps if (((e.get('payload') or {}).get('strict')) or {}).get('startSampled') is False]
    w('')
    w('## RC260 walk links built into the NavMesh')
    if pubs:
        p = pubs[-1]
        w(f"- At publish: on {p.get('on')}, patches {p.get('patches')}, built {p.get('built')}, covered {p.get('covered')}, failed {p.get('failed')}, "
          f"build {p.get('ms')} ms (max {p.get('maxMs')}); {p.get('settings')}; not tried {p.get('refused')}")
    else:
        w('- No link.publish with navPatches (an older build, or no raid start)')
    w(f"- Patches built {len(built)}, covered by an earlier patch {len(covered)}, failed their check {len(failed)}, too narrow {len(refused)}, removed {sum(int(p.get('removed') or 0) for p in removed)}")
    for p in built[:12]:
        w(f"  - #{p.get('edgeId')}: lane {p.get('lane')} m, holes {p.get('holes')}, steepest {p.get('steepest')} deg (build slope {p.get('slope')}), "
          f"walkable {p.get('walkable')} m, seams {p.get('seams')}, path {p.get('forward')} / back {p.get('back')} m, {p.get('ms')} ms")
    for p in failed[:12]:
        w(f"  - #{p.get('edgeId')} FAILED {p.get('failure')}: lane {p.get('lane')} m, holes {p.get('holes')}, walkable {p.get('walkable')} m, "
          f"path {p.get('forward')} / back {p.get('back')} m{' report ' + str(p.get('report')) if p.get('report') else ''}")
    w(f"- Owed steps over a patch walked as plain NavMesh: {len(steps)} (summary {last.get('trailSteps', '-')}, demonstrations {last.get('demos', '-')})")
    w(f"- Follower snapshots off the NavMesh: {len(off)} of {len(snaps)}")
    for e in off[:8]:
        s = ((e.get('payload') or {}).get('strict')) or {}
        r = s.get('rawStart') or {}
        w(f"  - {fmt(e.get('raidTime'))} s {nick(e)}: ({fmt(r.get('x'), 1)}, {fmt(r.get('y'), 2)}, {fmt(r.get('z'), 1)})")
    out['rc260'] = {'patches': len(built), 'covered': len(covered), 'failed': len(failed), 'narrow': len(refused),
                    'stepsPlain': len(steps), 'offNavMeshSnapshots': len(off)}


def rc259_section(events, w, out):
    """RC259 (2.1.0). Raid 20261212-155036 (a large map, RC258): four followers crossed the dormitory's outside stairs one
    second apart and stopped where they landed, 0.9 - 1.3 m from the player, on the landing the next one crossed onto. Now a
    trail step waits while a body stands still at the link's far end (v2.agent.exitOccupied, at most 6 s), a follower that
    stops beside the player within 4 s of its crossing is asked to step clear (v2.trail.stepClear, yield reason 'exitClear'),
    and a waiting step the player touched for 0.8 s goes back to its place in line (v2.agent.playerInWay). Link yields: a
    trial link crossed twice this raid makes a way, ways up to 8 m, a link yield the follower's own crossing took over counts
    as handed over. (RC260: its door leaf log was removed.)"""
    def ev(t):
        return [e for e in events if e.get('eventType') == t]
    occ = ev('v2.agent.exitOccupied')
    waits = [e for e in occ if (e.get('payload') or {}).get('phase') != 'wentOn']
    went = [e for e in occ if (e.get('payload') or {}).get('phase') == 'wentOn']
    clears = ev('v2.trail.stepClear')
    way = ev('v2.agent.playerInWay')
    starts = [e for e in ev('yield.start') if (e.get('payload') or {}).get('reason') == 'exitClear']
    sums = [(((e.get('payload') or {}).get('rc259')) or {}) for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if isinstance(x, dict) and x]
    last = sums[-1] if sums else {}
    w('')
    w('## RC259 link exits kept clear, give way to the player')
    by_player = sum(1 for e in waits if (e.get('payload') or {}).get('byPlayer'))
    w(f"- Far end occupied: waits {len(waits)} (by the player {by_player}), went on after 6 s {len(went)}")
    for e in waits[:8]:
        p = e.get('payload') or {}
        w(f"  - {fmt(e.get('raidTime'))} s {nick(e)}: #{p.get('edgeId')} {p.get('kind')} in {p.get('state')}, {p.get('by')} {p.get('bodyMetres')} m from the settle point")
    w(f"- Step clear after a crossing: asked {len(clears)}, exitClear yields started {len(starts)}; summary {last.get('clear', '-')}")
    for e in clears[:8]:
        p = e.get('payload') or {}
        w(f"  - {fmt(e.get('raidTime'))} s {nick(e)}: player {p.get('leader')} m (dy {p.get('leaderDy')}), {p.get('sinceCrossed')} s after the crossing")
    w(f"- Waiting steps that gave way to the player {len(way)}")
    for e in way[:8]:
        p = e.get('payload') or {}
        w(f"  - {fmt(e.get('raidTime'))} s {nick(e)}: #{p.get('edgeId')} {p.get('kind')} in {p.get('state')}, contact {p.get('contact')} s")
    out['rc259'] = {'exitWaits': len(waits), 'exitWentOn': len(went), 'stepClears': len(clears), 'exitClearYields': len(starts),
                    'playerInWay': len(way)}


def rc258_section(events, w, out):
    """RC258 (2.1.0). Raid 20261212-143125 (a large map, RC257): an outside staircase whose flights only published walk
    links join - a follower on a landing found no yield spot 72 times (the rest of the raid once). Now a spot the plain
    NavMesh cannot reach may be reached over one published walk link (yield.start 'link'). (RC260: its door log was
    removed.)"""
    starts = [e for e in events if e.get('eventType') == 'yield.start']
    over = [e for e in starts if (e.get('payload') or {}).get('link')]
    ends = [e.get('payload') or {} for e in events if e.get('eventType') == 'yield.end' and (e.get('payload') or {}).get('link') is not None]
    nospot = [e for e in events if e.get('eventType') == 'yield.noSpot']
    sums = [(((e.get('payload') or {}).get('rc258')) or {}) for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if isinstance(x, dict) and x]
    last = sums[-1] if sums else {}
    ly = last.get('linkYields') or {}
    w('')
    w('## RC258 collision yields over published walk links')
    w(f"- Yields started {len(starts)}, over a link {len(over)}; no spot {len(nospot)}")
    end_counts = {}
    for p in ends:
        k = str(p.get('endReason'))
        end_counts[k] = end_counts.get(k, 0) + 1
    w(f"- Link yields ended: {end_counts or '-'}; summary yields {ly.get('yields', '-')}, arrived {ly.get('arrived', '-')}, link path queries {ly.get('queries', '-')}, refusals {ly.get('refusals', '-')}")
    for e in over[:10]:
        p = e.get('payload') or {}
        lk = p.get('link') or {}
        w(f"  - {fmt(e.get('raidTime'))} s {nick(e)}: other {p.get('other')}, link #{lk.get('id')} {lk.get('kind')}, dy {p.get('dy')}, path {p.get('pathLength')} m")
    out['rc258'] = {'linkYields': len(over), 'noSpot': len(nospot)}


def rc257_section(events, w, out):
    """RC257 (2.1.0). Raid 20261210-170507 (a large map, RC256): a bridge's walk + drop down is published only as a leg chain,
    and every normal-following shortcut over it was refused as 'link:notRegistry' - two followers 1 m from the drop ran a 35 m
    way round while the two that chased went down the chain. Now a published leg chain that is no trial link and has no leg
    failed this raid carries a shortcut (v2.pit.shortcut edges, the summary's rc246 chainsAllowed)."""
    def chain(i):
        return isinstance(i, int) and 700000 < i < 800000
    starts = [e for e in events if e.get('eventType') == 'v2.pit.shortcut' and (e.get('payload') or {}).get('phase') == 'start']
    over = [e for e in starts if any(chain((x or {}).get('id')) for x in ((e.get('payload') or {}).get('edges') or []))]
    legs = [e for e in events if e.get('eventType') == 'v2.pit.shortcutLink']
    sums = [((((e.get('payload') or {}).get('rc246')) or {}).get('shortcuts')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if isinstance(x, dict)]
    last = sums[-1] if sums else {}
    w('')
    w('## RC257 link shortcuts over published leg chains')
    w(f"- Shortcuts started {len(starts)}, of them over a leg chain {len(over)}; links crossed on shortcuts {sum(1 for e in legs if (e.get('payload') or {}).get('outcome') == 'crossed')}, failed {sum(1 for e in legs if (e.get('payload') or {}).get('outcome') != 'crossed')} (target 0)")
    for e in over[:8]:
        p = e.get('payload') or {}
        w(f"  - {fmt(e.get('raidTime'))} s {nick(e)}: plain {p.get('plain')} m vs links {p.get('links')} m, edges {[x.get('id') for x in (p.get('edges') or [])]}")
    ref = (last.get('refusals') or {}) if isinstance(last, dict) else {}
    w(f"- Summary: chains allowed {last.get('chainsAllowed', '-')}, refused as notRegistry {ref.get('link:notRegistry', 0)} (leg chains no longer among them), failed this raid {ref.get('link:failedThisRaid', 0)}")


def rc256_section(events, w, out):
    """RC256 (2.1.0). Raid 20261210-160536 (a large map, RC254): (A) after a fight two followers' movers kept walking to the
    fight's old cover points while Bot Traversal still held its staging route (101 m and 107 m); (B) a step decided 81.6 m
    away was still walked when the player stood 11.8 m off by the plain NavMesh (75 m in 19 s); (C) a leg chain took the leg
    with the most proofs and gave up at a dead end (noNextLeg) though another leg completed it, and another chain came back to
    where it began; (D) a walk down crossed 175 times was never published because its recorded exit stood on a lip off the
    NavMesh, while the bots always landed at one spot on the ground below. Now a held route whose path leads elsewhere is
    issued again (v2.pit.routeLost cause 'replaced'), the active step is measured again every 2 s on the way to it
    (v2.trail.stepRecheck), chains search with back-up (link.legChains rc256), and records are validated from where bodies
    consistently landed or began (v2.landing); v2.unpublishedCrossed lists what is still not published."""
    lost = [e for e in events if e.get('eventType') == 'v2.pit.routeLost' and (e.get('payload') or {}).get('cause') == 'replaced']
    re_ = [e for e in lost if (e.get('payload') or {}).get('phase') == 'reissue']
    gb = [e for e in lost if (e.get('payload') or {}).get('phase') == 'giveBack']
    rech = [e for e in events if e.get('eventType') == 'v2.trail.stepRecheck']
    chains = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'link.legChains']
    land = [e for e in events if e.get('eventType') == 'v2.landing']
    unpub = [e for e in events if e.get('eventType') == 'v2.unpublishedCrossed']
    written = [e for e in events if e.get('eventType') == 'v2.landings' and (e.get('payload') or {}).get('action') == 'written']
    sums = [((e.get('payload') or {}).get('rc256')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if x]
    if not lost and not rech and not land and not unpub and not written and not sums and not any(c.get('rc256') for c in chains):
        return
    w('')
    w("## RC256 replaced routes issued again, owed steps measured again on the way, leg chains searched, landed ends")
    w('- (A) Held routes whose path led elsewhere: issued again %d, given back %d' % (len(re_), len(gb)))
    for e in lost[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: %s %s, path %s m off the target, body %s m away, logic %s' % (e.get('raidTime', 0), nick(e), p.get('phase'), p.get('kind'), p.get('moverOff'), p.get('distance'), p.get('logic')))
    w('- (B) Owed steps skipped when measured again on the way: %d' % len(rech))
    for e in rech[:6]:
        p = e.get('payload') or {}
        pl = p.get('plain') or {}
        w('  - %.1f s %s: #%s %s, %s m from staging, plain %s m vs trail %s m%s' % (e.get('raidTime', 0), nick(e), p.get('edgeId'), p.get('kind'), p.get('toStaging'),
                                                                                  pl.get('length'), pl.get('trail'), ', teammate' if p.get('teammate') else ''))
    for c in chains:
        r = c.get('rc256')
        if r:
            w('- (C) Leg chains: built %s, refused %s, legs backed out of %s, round trips refused %s, chains found after a back-up %s' % (
                c.get('built'), c.get('refused'), r.get('backtracks'), r.get('roundTrips'), r.get('chainsAfterBacktrack')))
    kept = [e for e in land if (e.get('payload') or {}).get('kept')]
    w('- (D) Records validated from where bodies landed or began: kept %d, not kept %d' % (len(kept), len(land) - len(kept)))
    for e in land[:8]:
        p = e.get('payload') or {}
        w('  - #%s %s %s: %s -> %s%s' % (p.get('id'), p.get('kind'), p.get('key'), p.get('was'), p.get('after'), '' if p.get('kept') else ' (ends restored)'))
    if written:
        w('- Landing book written %d times, %s records' % (len(written), (written[-1].get('payload') or {}).get('entries')))
    for e in unpub[-1:]:
        p = e.get('payload') or {}
        w('- Demonstrated and crossed but not published: %s %s' % (p.get('count'), p.get('reasons')))
        for r in (p.get('records') or [])[:12]:
            w('  - #%s %s %s crossed %s: %s%s%s' % (r.get('id'), r.get('kind'), r.get('key'), r.get('crossed'), r.get('reason'),
                                                 ', landing known' if r.get('landing') else '', ', start known' if r.get('start') else ''))
    if sums:
        last = sums[-1]
        w('- Summary: routeReplaced %s, stepRechecks %s' % (last.get('routeReplaced'), last.get('stepRechecks')))
    out['rc256'] = {'replacedReissues': len(re_), 'replacedGivenBack': len(gb), 'stepRecheckSkips': len(rech), 'landedKept': len(kept),
                    'landedNotKept': len(land) - len(kept), 'unpublishedCrossed': (unpub[-1].get('payload') or {}).get('count') if unpub else None}


def rc254_section(events, w, out):
    """RC254 (2.0.2). The RC253 raids: a general bot's jump onto a raised top rose too little twice and the body fell 1.75 m to
    the floor beside the top; the unstick step's planar arrival under the settle point turned the failure into a crossing
    (unstuckToExit, counted in the outcome ledger) and the leg chain started its walk along the top from the floor, which
    failed at once (fellBelowCorridor). And a follower's trail step given back to its own logic while it healed, before any
    crossing began, was counted as the step's failure (twice in two raids). Now an end is reached only at its height
    (v2.agent.belowExit: routed around from the floor, still a failure), no leg starts from under the leg before
    (v2.agent.legFromBelow), and the first give-back of a step before its crossing is set aside (trail result ownAiSetAside).
    Older logs: unstuck-to-exit ends and chain legs that failed within 0.5 s of their start."""
    below = [e for e in events if e.get('eventType') == 'v2.agent.belowExit']
    from_below = [e for e in events if e.get('eventType') == 'v2.agent.legFromBelow']
    to_exit = [e for e in events if e.get('eventType') == 'v2.arbiter.result' and (e.get('payload') or {}).get('outcome') == 'unstuckToExit']
    starts = {}
    quick = []
    for e in events:
        t = e.get('eventType'); p = e.get('payload') or {}
        key = (_bot_id(e), p.get('edgeId'))
        if t == 'v2.agent.crossing' and p.get('trigger') == 'legChain':
            starts[key] = e.get('raidTime', 0)
        elif t == 'v2.agent.failure' and p.get('failure') == 'Attempted' and key in starts:
            if e.get('raidTime', 0) - starts.pop(key) <= 0.5:
                quick.append(e)
    results = [e for e in events if e.get('eventType') == 'v2.trail.result' and (e.get('payload') or {}).get('reason') == 'released:ownAi']
    set_aside = [e for e in results if (e.get('payload') or {}).get('ownAiSetAside')]
    counted = [e for e in results if not (e.get('payload') or {}).get('ownAiSetAside') and not (e.get('payload') or {}).get('fightSetAside')]
    sums = [((e.get('payload') or {}).get('rc254')) for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if x]
    if not below and not from_below and not to_exit and not quick and not results and not sums:
        return
    w('')
    w("## RC254 ends reached at their height, no leg from below, own-logic give-backs set aside once")
    w('- Unstick steps ended under the settle point and routed around from the floor (still failures): %d' % len(below))
    for e in below[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s %.2f m under the settle point (%s)' % (e.get('raidTime', 0), nick(e), p.get('edgeId'), p.get('kind'), p.get('below') or 0, p.get('detail')))
    w('- Unstick steps that ended at the exit (a crossing): %d' % len(to_exit))
    w('- Chain legs not started from under the leg before: %d' % len(from_below))
    w('- Chain legs that failed within 0.5 s of their start (target 0): %d' % len(quick))
    for e in quick[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s %s' % (e.get('raidTime', 0), nick(e), p.get('edgeId'), p.get('kind'), p.get('reason')))
    w('- Trail steps given back to the own logic before their crossing: set aside %d, counted %d (fights left out)' % (len(set_aside), len(counted)))
    for e in (set_aside + counted)[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s, failures %s' % (e.get('raidTime', 0), nick(e), p.get('edgeId'), 'set aside' if p.get('ownAiSetAside') else 'counted', p.get('failures')))
    if sums:
        last = sums[-1]
        w('- Summary: recoverBelowExit %s, legsFromBelow %s, ownAiSetAside %s' % (last.get('recoverBelowExit'), last.get('legsFromBelow'), last.get('ownAiSetAside')))
    out['rc254'] = {'belowExit': len(below), 'unstuckToExit': len(to_exit), 'legsFromBelow': len(from_below), 'quickLegFailures': len(quick),
                    'ownAiSetAside': len(set_aside), 'ownAiCounted': len(counted)}


def rc252_section(events, w, out):
    """RC252 (2.0.2). The RC251 raid: a follower's own wait-to-heal stopped the mover once and threw Bot Traversal's staging
    route away; the agent waited in Tracking for a route that no longer existed and the body stood 13 s until the
    watchdog teleported it. After short fights three teammates' own logics kept them standing while the player walked on,
    20 s each, until the watchdog teleported them. A lost route is now issued again or given back (v2.pit.routeLost), a
    follower held after a fight while the player walks off is chased to the player after 8 s (v2.pit.afterFightChase),
    the whole of a follower's own thinking sees the links while its own moves may cross them (summary brainScopes), and a
    refused route is asked again on a logic change no sooner than 2 s after the last try. Older logs: Tracking releases by
    the watchdog and the after-fight teleports."""
    lost = [e for e in events if e.get('eventType') == 'v2.pit.routeLost']
    ch = [e for e in events if e.get('eventType') == 'v2.pit.afterFightChase']
    sums = [((e.get('payload') or {}).get('rc252')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if x]
    old_lost = [e for e in events if e.get('eventType') == 'v2.agent.release' and (e.get('payload') or {}).get('reason') == 'livenessTeleport'
                and (e.get('payload') or {}).get('state') == 'Tracking']
    wd = [e for e in events if e.get('eventType') == 'v2.watchdog' and (e.get('payload') or {}).get('action') == 'teleported']
    wd_own = [e for e in wd if str((e.get('payload') or {}).get('exemptionDetail') or '').startswith('ownLogic:')]
    if not lost and not ch and not sums and not old_lost and not wd_own:
        return
    w('')
    w("## RC252 lost routes issued again, after-fight chases, own thinking over the links")
    last = sums[-1] if sums else {}
    rl = last.get('routeLost') or {}
    re_ = [e for e in lost if (e.get('payload') or {}).get('phase') == 'reissue']
    gb = [e for e in lost if (e.get('payload') or {}).get('phase') == 'giveBack']
    w('- Held routes lost (no path, body still): issued again %d (the route held afterwards %s), given back to the own logic %d (set aside, still owed); own logics: %s' % (
        len(re_), rl.get('recovered', '?'), len(gb), ', '.join('%s %s' % kv for kv in sorted((rl.get('logics') or {}).items())) or '-'))
    for e in (re_ + gb)[:8]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: %s %s after %s s, %s m from the target, logic %s, agent %s%s' % (
            e.get('raidTime', 0), nick(e), p.get('phase'), p.get('kind'), p.get('seconds'), p.get('distance'), p.get('logic'), p.get('agent'),
            (', error %s' % p.get('error')) if p.get('error') else ''))
    w('- Trail steps in Tracking released by the watchdog\'s teleport (target 0): %d' % len(old_lost))
    af = last.get('afterFightChase') or {}
    wants = [e for e in ch if (e.get('payload') or {}).get('phase') == 'want']
    starts = [e for e in ch if (e.get('payload') or {}).get('phase') == 'start']
    ends = [e for e in ch if str((e.get('payload') or {}).get('phase') or '').startswith('end:')]
    w('- After-fight chases: asked %d, started %d; ends: %s' % (
        len(wants), len(starts), ', '.join('%s %d' % (k, v) for k, v in sorted(collections.Counter(str((e.get('payload') or {}).get('phase'))[4:] for e in ends).items())) or '-'))
    for e in starts[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: %s s after the fight (stood %s s), player %s m away (moved %s m), logic %s' % (
            e.get('raidTime', 0), nick(e), p.get('watch'), p.get('still'), p.get('leader'), p.get('leaderMoved'), p.get('logic')))
    w('- Watchdog teleports while the own logic held the follower: %d' % len(wd_own))
    for e in wd_own[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: %s, leader %s m' % (e.get('raidTime', 0), nick(e), p.get('exemptionDetail'), round(p.get('leaderDistance') or 0, 1)))
    if sums:
        w('- Own thinking over the links: hook installed %s, thinking ticks scoped %s, path queries inside them %s' % (
            last.get('brainScopeInstalled'), last.get('brainScopes'), last.get('brainQueries')))
        w('- Refused routes: own-logic changes held back (under 2 s after the last try) %s' % last.get('logicRetriesHeld'))
    out['rc252'] = {'reissues': len(re_), 'givenBack': len(gb), 'recovered': rl.get('recovered'), 'trackingTeleports': len(old_lost),
                    'afterFightWants': len(wants), 'afterFightChases': len(starts), 'ownLogicTeleports': len(wd_own),
                    'brainScopes': last.get('brainScopes'), 'brainQueries': last.get('brainQueries')}


def rc250_section(events, w, out):
    """RC250 (2.0.2). The RC249 raid: in a fight the followers' own logic turned every staging route down (the path came back
    invalid while the plain NavMesh joined the body and the staging point), retried every 2 s and partly counted; and a
    teammate parked on a walk-through's staging point while it healed, so the teammate behind failed its approach by the
    time limit twice and gave the step up. Now a refused route is set aside and backed off (v2.pit.routeRefused), a body
    standing on the staging point is a wait (v2.agent.stagingOccupied), and a parked teammate is walked a step aside
    (v2.pit.makeWay). Older logs: the staging routes that failed invalid and the approaches that timed out."""
    refused = [e for e in events if e.get('eventType') == 'v2.pit.routeRefused']
    occ = [e for e in events if e.get('eventType') == 'v2.agent.stagingOccupied']
    mw = [e for e in events if e.get('eventType') == 'v2.pit.makeWay']
    sums = [((e.get('payload') or {}).get('rc250')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if x]
    results = [e for e in events if e.get('eventType') == 'v2.trail.result']
    invalid = [e for e in results if str((e.get('payload') or {}).get('reason') or '').startswith('stagingRoute:pathInvalid')]
    timeouts = [e for e in results if any(k in str((e.get('payload') or {}).get('reason') or '') for k in ('approachTimeout', 'approachStalled', 'queueStalled'))]
    if not refused and not occ and not mw and not sums and not invalid and not timeouts:
        return
    w('')
    w("## RC250 refused fight routes, occupied staging points and teammates walked aside")
    res = {}
    last = sums[-1] if sums else {}
    starts = [e for e in refused if (e.get('payload') or {}).get('phase') == 'start']
    ends = [e for e in refused if (e.get('payload') or {}).get('phase') == 'end']
    w('- Staging routes refused by the own logic: %s in %d spell(s); ended by: %s; retried at a fight end %s, at a logic change %s' % (
        last.get('routeRefusals', len(starts)), len(starts),
        ', '.join('%s %d' % (k, sum(1 for e in ends if (e.get('payload') or {}).get('how') == k)) for k in sorted(set((e.get('payload') or {}).get('how') for e in ends))) or '-',
        last.get('fightEndRetries', '?'), last.get('logicRetries', '?')))
    for e in starts[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: %s #%s, %s m away, logic %s, fight %s' % (e.get('raidTime', 0), nick(e), p.get('kind'), p.get('edgeId'), p.get('distance'), p.get('logic'), p.get('combat')))
    counted = [e for e in invalid if not (e.get('payload') or {}).get('fightSetAside')]
    w('- Staging routes that failed invalid (not refused): %d, counted as failures %d' % (len(invalid), len(counted)))
    w('- Staging points occupied by a standing body: %d wait(s); given back after the wait %s' % (len(occ), last.get('occupiedGivenBack', '?')))
    for e in occ[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: %s #%s in %s, %s stood %s m from it' % (e.get('raidTime', 0), nick(e), p.get('kind'), p.get('edgeId'), p.get('state'), p.get('by'), p.get('bodyMetres')))
    mstart = [e for e in mw if (e.get('payload') or {}).get('phase') == 'start']
    mend = [e for e in mw if (e.get('payload') or {}).get('phase') == 'end']
    mret = [e for e in mw if (e.get('payload') or {}).get('phase') == 'returned']
    mno = [e for e in mw if (e.get('payload') or {}).get('phase') in ('noSpot', 'leaseRefused')]
    w('- Teammates walked aside: %d (no spot / lease refused %d); ends: %s; walked back by the own logic %d' % (
        len(mstart), len(mno), ', '.join('%s %d' % (k, sum(1 for e in mend if (e.get('payload') or {}).get('end') == k)) for k in sorted(set((e.get('payload') or {}).get('end') for e in mend))) or '-', len(mret)))
    for e in mstart[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s for %s: %s #%s, %s m from the staging point after %s s, logic %s, step %s m' % (
            e.get('raidTime', 0), nick(e), p.get('waiter'), p.get('kind'), p.get('edgeId'), p.get('toStaging'), p.get('occupied'), p.get('logic'), p.get('step')))
    w('- Trail steps failed by an approach / queue limit: %d' % len(timeouts))
    for e in timeouts[:6]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s, failures %s, gives up %s' % (e.get('raidTime', 0), nick(e), p.get('edgeId'), p.get('reason'), p.get('failures'), p.get('givesUp')))
    res = {'refusals': last.get('routeRefusals', len(starts)), 'refusalSpells': len(starts), 'invalidRoutes': len(invalid), 'invalidCounted': len(counted),
           'occupiedWaits': len(occ), 'makeWay': len(mstart), 'makeWayReturned': len(mret), 'limitFailures': len(timeouts)}
    out['rc250'] = res


def rc248_section(events, w, out):
    """RC248 (2.0.2). The RC247 raid: the player dropped off a ledge during a fight; the followers were held (the fight,
    healing) while the player walked on, and 35 s later the owed drop was skipped as 'plainNavMeshWalks': the plain way
    (52 - 60 m) was compared with the way over the step measured along the player's breadcrumbs (62 - 69 m) although the
    NavMesh walk from the drop's end was 25 - 36 m. The way past a step is now the shorter of the two (v2.trail.stepWay
    when that keeps the step owed). Older logs: skips with a shadow query over a link far shorter than the plain way."""
    kept = [e for e in events if e.get('eventType') == 'v2.trail.stepWay']
    skips = [e for e in events if e.get('eventType') == 'v2.trail.skip' and (e.get('payload') or {}).get('reason') == 'plainNavMeshWalks']
    sums = [((e.get('payload') or {}).get('stepWay')) for e in events if e.get('eventType') == 'v2.trail.summary']
    sums = [x for x in sums if x]
    if not kept and not skips and not sums:
        return
    w('')
    w("## RC248 owed steps kept when the way over them is shorter on the NavMesh")
    res = {}
    if kept or sums:
        last = sums[-1] if sums else {}
        w('- Skips checked against the NavMesh walk from the step\'s end %s; steps kept owed %d' % (last.get('checks', '?'), len(kept)))
        for e in kept[:8]:
            p = e.get('payload') or {}
            w('  - %.1f s %s: %s episode %s, %s s after the demonstration: plain %s m, along the breadcrumbs %s m, over the step %s m, fighting %s' % (
                e.get('raidTime', 0), nick(e), p.get('kind'), p.get('episode'), p.get('demoAge'), p.get('plain'), p.get('alongTrail'), p.get('stepWay'), p.get('fighting')))
        res = {'checks': last.get('checks'), 'kept': len(kept)}
    w('- Owed steps skipped as plainNavMeshWalks: %d' % len(skips))
    shadows = {}
    for e in events:
        if e.get('eventType') == 'link.shadow':
            shadows.setdefault(nick(e), []).append(e)
    doubtful = 0
    for e in skips:
        p = e.get('payload') or {}
        t = e.get('raidTime', 0)
        near = [x for x in shadows.get(nick(e), []) if abs(x.get('raidTime', 0) - t) <= 5]
        if not near:
            continue
        q = min(near, key=lambda x: abs(x.get('raidTime', 0) - t)).get('payload') or {}
        b, l = q.get('baselineLength') or -1, q.get('withLinksLength') or -1
        if b > 0 and l > 0 and b > l * 1.2 + 2:
            doubtful += 1
            w('  - %.1f s %s: %s %s s after the demonstration, plain %s m vs trail %s m; a way over the links was %.0f m' % (
                t, nick(e), p.get('kind'), p.get('demoAge'), (p.get('plain') or {}).get('length'), (p.get('plain') or {}).get('trail'), l))
    res['skips'] = len(skips)
    res['skipsWithShorterLinkWay'] = doubtful
    out['rc248'] = res


def rc246_section(events, w, out):
    """RC246 (2.0.2). The player's request after RC245: teammates use the links in normal following too, with the learning and
    the demonstrations untouched. With nothing owed and the plain way reaching the player, a follower whose way over the
    proven links is clearly shorter (15 m and 30 %) takes the existing chase over them (v2.pit.shortcut, v2.pit.shortcutLink,
    the summary's rc246). A step the player demonstrated is still crossed first: the trail crossings are listed beside it.
    Older logs (no such events): an estimate from the shadow queries outside fights."""
    sc = [e for e in events if e.get('eventType') == 'v2.pit.shortcut']
    links = [e for e in events if e.get('eventType') == 'v2.pit.shortcutLink']
    sums = [((e.get('payload') or {}).get('rc246')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if x]
    shadows = [e for e in events if e.get('eventType') == 'link.shadow']
    trail = [e for e in events if e.get('eventType') == 'v2.trail.result']
    after = [e for e in events if e.get('eventType') == 'v2.pit.afterFight']
    if not sc and not sums and not shadows and not trail:
        return
    w('')
    w("## RC246 PIT teammates' link shortcuts in normal following")
    res = {}
    started = [e for e in sc if (e.get('payload') or {}).get('phase') == 'start']
    ended = [e for e in sc if (e.get('payload') or {}).get('phase') == 'end']
    if sc or sums:
        last = (sums[-1] or {}).get('shortcuts') or {} if sums else {}
        saved = sum((e.get('payload') or {}).get('saved', 0) for e in started)
        crossed = sum(1 for e in links if (e.get('payload') or {}).get('outcome') == 'crossed')
        failed = len(links) - crossed
        w('- Shortcuts started %d (%.0f m shorter in all); links crossed on them %d, failed %d (target 0); enabled %s' % (
            len(started), saved, crossed, failed, last.get('enabled', '?')))
        by_end = {}
        for e in ended:
            k = (e.get('payload') or {}).get('why')
            by_end[k] = by_end.get(k, 0) + 1
        w('- Ended: %s' % (', '.join('%s %d' % kv for kv in sorted(by_end.items(), key=lambda kv: -kv[1])) or 'none'))
        ref = last.get('refusals') or {}
        if ref:
            w('- Checks %s; not taken: %s' % (last.get('checks'), ', '.join('%s %d' % kv for kv in sorted(ref.items(), key=lambda kv: -kv[1])[:10])))
        for e in started[:8]:
            p = e.get('payload') or {}
            w('  - %.1f s %s: plain %s m, over the links %s m (saved %s m), first link %s m along, player %s m away, links %s, logic %s' % (
                e.get('raidTime', 0), nick(e), p.get('plain'), p.get('links'), p.get('saved'), p.get('entryAlong'), p.get('leader'),
                ' '.join('#%s %s' % (x.get('id'), x.get('kind')) for x in (p.get('edges') or [])), p.get('logic')))
        res = {'started': len(started), 'saved': round(saved, 1), 'crossed': crossed, 'failed': failed, 'ended': by_end}
    elif shadows:
        spans, open_ = {}, {}
        for e in events:
            if e.get('eventType') != 'v2.pit.combat':
                continue
            who, ph = nick(e), (e.get('payload') or {}).get('phase')
            if ph == 'start':
                open_[who] = e.get('raidTime', 0)
            elif ph == 'end' and who in open_:
                spans.setdefault(who, []).append((open_.pop(who), e.get('raidTime', 0)))
        for who, t in open_.items():
            spans.setdefault(who, []).append((t, 1e9))
        plain = 0
        for e in shadows:
            p = e.get('payload') or {}
            b, l = p.get('baselineLength') or -1, p.get('withLinksLength') or -1
            if b <= 0 or l <= 0 or b - l < 15 or l > b * 0.7:
                continue
            t = e.get('raidTime', 0)
            if any(s0 - 0.01 <= t <= s1 + 30 for s0, s1 in spans.get(nick(e), [])):
                continue
            plain += 1
        w('- Estimate from shadow queries (no RC246 events in this log): samples where the links were 15 m and 30 %% shorter outside fights: %d' % plain)
        res = {'estimate': True, 'plainShorter': plain}
    if trail:
        ok = sum(1 for e in trail if (e.get('payload') or {}).get('outcome') == 'crossed')
        by = {}
        for e in trail:
            k = (e.get('payload') or {}).get('outcome')
            by[k] = by.get(k, 0) + 1
        w("- The player's crossings followed (trail, unchanged): %s" % ', '.join('%s %d' % kv for kv in sorted(by.items(), key=lambda kv: -kv[1])))
        res['trail'] = {'results': len(trail), 'crossed': ok}
    still = [(e.get('payload') or {}).get('stillSeconds') for e in after if (e.get('payload') or {}).get('leaderAway')]
    still = [x for x in still if x is not None]
    if still:
        w('- After a fight with the player away: the body stood %.1f s in all (RC246 stillSeconds)' % sum(still))
        res['afterFightStill'] = round(sum(still), 1)
    out['rc246'] = res


def rc244_section(events, w, out):
    """RC244 (2.0.2), measured only. After a fight the player walked off while a teammate stood 3 - 10 s with its own logic
    still running and fell 25 - 50 m behind. From each fight's end the follower is watched until it follows again (the follow
    logic or a BT route), a new fight or a hold starts, or 30 s pass: v2.pit.afterFight names the logics it ran meanwhile.
    Older logs (no such events): an estimate from the 1 Hz snapshots (seconds until the body moved)."""
    import math
    after = [e for e in events if e.get('eventType') == 'v2.pit.afterFight']
    ends = [e for e in events if e.get('eventType') == 'v2.pit.fightLinkEnd']
    sums = [((e.get('payload') or {}).get('rc244')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if x]
    fights_end = [e for e in events if e.get('eventType') == 'v2.pit.combat' and (e.get('payload') or {}).get('phase') == 'end']
    if not after and not ends and not sums and not fights_end:
        return
    w('')
    w("## RC244 PIT teammates held after a fight (measured, nothing changed)")
    res = {}
    if after:
        held = [e for e in after if (e.get('payload') or {}).get('held')]
        away = [e for e in after if (e.get('payload') or {}).get('leaderAway')]
        secs = sorted((e.get('payload') or {}).get('seconds', 0) for e in away)
        w('- Fight ends watched %d; held >= 2 s %d; held while the player walked away beyond the follow distance %d (%.1f s in all, longest %.1f s)' % (
            len(after), len(held), len(away), sum(secs), secs[-1] if secs else 0))
        by_end, by_logic = {}, {}
        for e in after:
            p = e.get('payload') or {}
            by_end[p.get('end')] = by_end.get(p.get('end'), 0) + 1
        for e in away:
            for k, v in ((e.get('payload') or {}).get('logics') or {}).items():
                by_logic[k] = by_logic.get(k, 0) + v
        w('- Watch ends: %s' % ', '.join('%s %d' % kv for kv in sorted(by_end.items(), key=lambda kv: -kv[1])))
        w('- Own logics while held with the player away (seconds): %s' % (', '.join('%s %.1f' % kv for kv in sorted(by_logic.items(), key=lambda kv: -kv[1])) or 'none'))
        for e in sorted(away, key=lambda e: -(e.get('payload') or {}).get('seconds', 0))[:8]:
            p = e.get('payload') or {}
            w('  - %.1f s %s: %.1f s after a %.1f s fight, player %s -> %s m away (moved %s m), ended %s, first logic %s' % (
                e.get('raidTime', 0), nick(e), p.get('seconds', 0), p.get('fightSeconds', 0), p.get('leaderStart'), p.get('leaderMax'),
                p.get('leaderMoved'), p.get('end'), p.get('firstLogic')))
        res = {'watched': len(after), 'held': len(held), 'heldLeaderAway': len(away), 'seconds': round(sum(secs), 1), 'logics': by_logic}
    elif fights_end:
        # estimate from the snapshots: seconds from the fight's end until the body moved, while the player moved
        snaps = {}
        for e in events:
            if e.get('eventType') == 'followerSnapshot':
                snaps.setdefault(nick(e), []).append(e)
        starts = {}
        for e in events:
            if e.get('eventType') == 'v2.pit.combat' and (e.get('payload') or {}).get('phase') == 'start':
                starts.setdefault(nick(e), []).append(e.get('raidTime', 0))
        rows = []
        for f in fights_end:
            who, t0 = nick(f), f.get('raidTime', 0)
            again = min([t for t in starts.get(who, []) if t > t0] or [t0 + 30])
            lp, moved_leader, first, dmax = None, 0.0, None, 0.0
            for s in snaps.get(who, []):
                t = s.get('raidTime', 0)
                if t < t0:
                    continue
                if t > min(t0 + 30, again) or first is not None:
                    break
                p = s.get('payload') or {}
                L = p.get('leaderPosition') or {}
                q = (L.get('x', 0), L.get('z', 0))
                if lp is not None:
                    moved_leader += math.hypot(q[0] - lp[0], q[1] - lp[1])
                lp = q
                dmax = max(dmax, p.get('leaderDistance', 0))
                if p.get('displacement', 0) > 0.5:
                    first = t - t0
            if first is not None and first >= 2 and moved_leader >= 3 and dmax > 5:
                rows.append((first, f.get('raidTime', 0), who, dmax))
        rows.sort(reverse=True)
        w('- Estimate from snapshots (no RC244 events in this log): fight ends %d; held >= 2 s while the player walked away %d (%.1f s in all)' % (
            len(fights_end), len(rows), sum(r[0] for r in rows)))
        for r in rows[:8]:
            w('  - %.1f s %s: still %.1f s, player up to %.1f m away' % (r[1], r[2], r[0], r[3]))
        res = {'estimate': True, 'heldLeaderAway': len(rows), 'seconds': round(sum(r[0] for r in rows), 1)}
    if ends:
        w("- Fight-route takeovers ended before their crossing: %d" % len(ends))
        for e in ends[:8]:
            p = e.get('payload') or {}
            w('  - %.1f s %s: edge %s from %s, %s after %s s, %s m to its entry, fighting %s, own links %s, logic %s' % (
                e.get('raidTime', 0), nick(e), p.get('edgeId'), p.get('from'), p.get('reason'), p.get('seconds'),
                p.get('distanceToStaging'), p.get('fighting'), p.get('ownLinks'), p.get('logic')))
    out['rc244'] = res


def rc242_section(events, w, out):
    """RC242 (2.0.2). The RC241 raid: a follower's own fight moves never used a link (own-path scopes 0 over 69 fights) and it
    chased enemies the long way round - its combat logic plans and walks its own route, which only the general bots had
    opened to the links. A follower whose own moves may cross links (a fight or a command, not healing, no BT route) now has
    its own queries scoped, the agent reads that route and crosses a link on it."""
    links = [e for e in events if e.get('eventType') == 'v2.pit.fightLink']
    sums = [((e.get('payload') or {}).get('rc242')) for e in events if e.get('eventType') == 'v2.pit.summary']
    sums = [x for x in sums if x]
    fights = sum(1 for e in events if e.get('eventType') == 'v2.pit.combat' and (e.get('payload') or {}).get('phase') == 'start')
    if not links and not sums:
        return
    last = sums[-1] if sums else {}
    w('')
    w("## RC242 PIT teammates' own fight routes over the links")
    w('- Fights %d; own fight queries that saw the links %s (target > 0 when there are fights)' % (fights, last.get('ownRouteScopes', '-')))
    w("- Links taken over on a teammate's own fight route: %d (crossed %s, failed %s)" % (len(links), last.get('crossed', '-'), last.get('failed', '-')))
    for e in links[:8]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: edge %s %s (%s), %s m to its entry, logic %s' % (
            e.get('raidTime', 0), nick(e), p.get('edgeId'), p.get('kind'), p.get('cls'), p.get('distanceToStaging'), p.get('logic')))
    out['rc242'] = {'fights': fights, 'takeovers': len(links), 'summary': last}


def rc241_section(events, w, out):
    """RC241 (2.0.2). In two fights the trail gave each follower its one approach lane to a step out of the plain NavMesh's
    reach; every lane's route failed at once in the fight and the next decision chased the step, so after the fight the
    followers walked 160 - 200 m of plain NavMesh instead of the 22 - 55 m trail. In a fight an owed step is now held (no
    lane spent, never chased) and decided again after the fight; a lane given back in a fight is not spent."""
    holds = [e for e in events if e.get('eventType') == 'v2.trail.fightHold']
    kept = [e for e in events if e.get('eventType') == 'v2.trail.result' and (e.get('payload') or {}).get('laneKept')]
    sums = [((e.get('payload') or {}).get('fight')) for e in events if e.get('eventType') == 'v2.trail.summary']
    sums = [x for x in sums if x]
    # chases past an owed step while the follower fought (from v2.pit.combat start / end)
    fighting, ended, chased = {}, {}, []
    for e in events:
        t = e.get('eventType'); who = nick(e); p = e.get('payload') or {}
        if t == 'v2.pit.combat':
            if p.get('phase') in ('start', 'change'):
                fighting[who] = True
            elif p.get('phase') == 'end':
                fighting[who] = False; ended[who] = e.get('raidTime', 0)
        elif t == 'v2.trail.chase' and p.get('episode') is not None:
            infight = fighting.get(who) or (e.get('raidTime', 0) - ended.get(who, -100) < 5)
            if infight:
                chased.append(e)
    if not holds and not kept and not sums and not chased:
        return
    last = sums[-1] if sums else {}
    w('')
    w("## RC241 Owed steps held in a fight, never chased; lanes given back in a fight not spent")
    w('- Owed steps held in a fight: %d' % len(holds))
    for e in holds[:8]:
        p = e.get('payload') or {}
        pl = p.get('plain') or {}
        w('  - %.1f s %s: episode %s %s (%s / %s), plain %s m vs trail %s m, lane tried %s' % (
            e.get('raidTime', 0), nick(e), p.get('episode'), p.get('kind'), p.get('reason'), p.get('refused'),
            pl.get('length'), pl.get('trail'), p.get('laneTried')))
    w('- Approach lanes given back in a fight (not spent): %d' % len(kept))
    w('- Chases past an owed step while fighting (target 0): %d' % len(chased))
    for e in chased[:8]:
        p = e.get('payload') or {}
        pl = p.get('plain') or {}
        w('  - %.1f s %s: episode %s %s, %s, plain %s m vs trail %s m' % (
            e.get('raidTime', 0), nick(e), p.get('episode'), p.get('kind'), p.get('reason'), pl.get('length'), pl.get('trail')))
    if last:
        w('- Summary: holds %s, lanes kept %s, lanes deferred %s' % (last.get('holds', '-'), last.get('lanesKept', '-'), last.get('lanesDeferred', '-')))
    out['rc241'] = {'holds': len(holds), 'lanesKept': len(kept), 'fightChases': len(chased), 'summary': last}


def rc240_section(events, w, out):
    """RC240 (2.0.2). In a fight a teammate's own logic took two trail steps one second after the fight began (one stood on
    the ledge in the middle of a chain), the give-back and a staging route that failed in the fight were counted as two
    failures, and both teammates chased the player over a 71 m plain detour instead of the 25 m trail. A step queued for or
    approached within 6 m is now finished in a fight, a chain's middle is never given back, and in a fight a give-back, a
    failed staging route or a refusal is set aside (still owed), not counted."""
    keeps = [e for e in events if e.get('eventType') == 'v2.agent.fightKeep']
    results = [e for e in events if e.get('eventType') == 'v2.trail.result' and (e.get('payload') or {}).get('fightSetAside')]
    gave = [e for e in events if e.get('eventType') == 'v2.agent.ownAi']
    chases = [e for e in events if e.get('eventType') == 'v2.trail.chase' and (e.get('payload') or {}).get('reason') == 'failedTwice']
    sums = [(e.get('payload') or {}).get('rc240') for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if x]
    if not keeps and not results and not gave and not sums:
        return
    starts = [e for e in keeps if (e.get('payload') or {}).get('phase') == 'start']
    why, ends = {}, {}
    for e in keeps:
        p = e.get('payload') or {}
        if p.get('phase') == 'start':
            why[p.get('why')] = why.get(p.get('why'), 0) + 1
        else:
            ends[p.get('how')] = ends.get(p.get('how'), 0) + 1
    reasons = {}
    for e in results:
        r = (e.get('payload') or {}).get('reason')
        reasons[r] = reasons.get(r, 0) + 1
    last = sums[-1] if sums else {}
    w('')
    w("## RC240 PIT teammates keep a near step in a fight, a fight's failures set aside")
    w('- Steps kept against the own logic: %d %s; ended %s' % (len(starts), why or '', ends or '-'))
    for e in starts[:8]:
        p = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s in %s, %s, %s m to the staging point (logic %s, fighting %s)' % (
            e.get("raidTime", 0), nick(e), p.get("edgeId"), p.get("kind"), p.get("state"), p.get("why"),
            p.get('distanceToStaging'), p.get('logic'), p.get('fighting')))
    w('- Given back to the own logic (RC173w, not kept): %d' % len(gave))
    w('- Trail failures set aside in a fight (still owed): %d %s' % (len(results), reasons or ''))
    w('- Steps given up after two failures (failedTwice chases): %d' % len(chases))
    if last:
        w('- Summary: kept %s %s, ended %s, set aside %s, staging retries in a fight %s' % (
            last.get('fightKeeps', '-'), last.get('why') or '', last.get('ends') or '-', last.get('fightSetAside', '-'), last.get('fightRetries', '-')))
    out['rc240'] = {'kept': len(starts), 'why': why, 'ends': ends, 'givenBack': len(gave), 'setAside': reasons, 'failedTwice': len(chases), 'summary': last}


def rc238_section(events, w, out):
    """RC238 (2.0.2). The RC237 notice was given to the bot ("told") and the client still saw him walk through the window: the
    multiplayer mod's bot body overrides the notice with an empty method, so the version that sends the vault never ran. The
    notice now goes to the first version from the body's type up that does something, with the game's own vault speed set
    first (0 before a body's first vault). And a client has no NavMesh to settle its recordings on, so every drop it sent was
    "disabled" (a leg only) and none was published in its raid; the host now decides that hold by its own NavMesh."""
    vaults = [e for e in events if e.get('eventType') == 'v2.agent.vault']
    sums = [(e.get('payload') or {}).get('rc238') for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if x]
    demos = [e for e in events if e.get('eventType') == 'v2.demo.live' and (e.get('payload') or {}).get('sentHold') is not None]
    dsums = [((e.get('payload') or {}).get('live') or {}).get('sentHolds') for e in events if e.get('eventType') == 'v2.demo.summary']
    dsums = [x for x in dsums if x]
    if not vaults and not sums and not demos and not dsums:
        return
    senders = {}
    speeds = []
    for e in vaults:
        p = e.get('payload') or {}
        k = '%s via %s' % (p.get('notice') or '-', p.get('noticeSender') or '-')
        senders[k] = senders.get(k, 0) + 1
        if p.get('noticeSpeed') is not None:
            speeds.append(p.get('noticeSpeed'))
    last = sums[-1] if sums else {}
    w('')
    w("## RC238 Vault notice past an empty override, vault speed, senders' holds decided by the host")
    w('- Vaults / Climbs %d: notice via %s; speeds told %s' % (len(vaults), senders or '-', speeds or '-'))
    if last:
        w('- Summary: base versions told %s, silent %s, sender %s, speeds set %s (faults %s), last speed %s' % (
            last.get('baseNotices', '-'), last.get('silent', '-'), last.get('senderType') or '-', last.get('speedsSet', '-'),
            last.get('speedFaults', '-'), last.get('lastSpeed')))
    held = {}
    for e in demos:
        p = e.get('payload') or {}
        k = '%s %s -> %s: %s' % (p.get('kind'), p.get('sentHold'), p.get('hold') or 'none', p.get('outcome'))
        held[k] = held.get(k, 0) + 1
    dl = dsums[-1] if dsums else {}
    w("- Players' demonstrations with a sender's hold: %d %s; 'disabled' cleared by the host %s, kept %s" % (
        len(demos), held or '', dl.get('cleared', '-'), dl.get('kept', '-')))
    out['rc238'] = {'vaults': len(vaults), 'senders': senders, 'speeds': speeds, 'summary': last, 'sentHolds': held, 'demoSummary': dl}


def rc237_section(events, w, out):
    """RC237 (2.0.2). On a Fika headless host a boss crossed a window Vault link (EFT's own Vault state, crossed in 3.7 s) but the
    player on the client saw him walk through the window. EFT's own vault ends with Player.OnVaulting(), where the multiplayer
    mod tells the observers to play the same Vault or Climb; Bot Traversal starts the vault itself and never gave that notice.
    It now does, with the link's learned parameters. Lists each started vault's notice and the player type it went to."""
    vaults = [e for e in events if e.get('eventType') == 'v2.agent.vault']
    sums = [(e.get('payload') or {}).get('rc237') for e in events if e.get('eventType') == 'v2.agent.summary']
    sums = [x for x in sums if x]
    if not vaults and not sums:
        return
    outcomes = {}
    players = {}
    for e in vaults:
        p = e.get('payload') or {}
        n = p.get('notice') or 'none (before RC237)'
        outcomes[n] = outcomes.get(n, 0) + 1
        t = p.get('noticePlayer') or '-'
        players[t] = players.get(t, 0) + 1
    last = sums[-1] if sums else {}
    w('')
    w('## RC237 Vault notice for multiplayer observers')
    w('- Vaults / Climbs started %d: notice %s; player types %s' % (len(vaults), outcomes or '-', players or '-'))
    if last:
        w('- Summary: notices %s, no field %s, faults %s%s' % (last.get('notices', '-'), last.get('noField', '-'), last.get('faults', '-'),
                                                           (', last error ' + str(last.get('lastError'))) if last.get('lastError') else ''))
    out['rc237'] = {'vaults': len(vaults), 'notice': outcomes, 'players': players, 'summary': last}


def rc236_section(events, w, out):
    """RC236 (2.0.2). A Fika headless host has no local player at all: its MainPlayer stays null for the whole raid. Up to RC235
    a world without a local player counted as gone, so on a headless host no raid ever started (no raid file, no published
    links, no general bots) and the demonstrations the clients sent were cleared every frame. The raid now runs on a headless
    host with the world alone; the BepInEx log says why a raid waits, and the raid file gets v2.raid.running once it runs.
    Lists the role, whether a local player was there and what the raid waited for."""
    running = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.raid.running']
    if not running:
        return
    role = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.fika.role']
    r = running[-1]
    fika = r.get('fika') or {}
    w('')
    w('## RC236 Raid start (Fika role, local player)')
    w('- Role %s (isServer %s, isHeadless %s), local player %s, game %s' % (
        fika.get('role', '-'), fika.get('isServer', '-'), fika.get('isHeadless', '-'),
        'yes' if r.get('mainPlayer') else 'none', r.get('game', '-')))
    if r.get('waited'):
        w('- Waited %s s for: %s' % (r.get('waitedSeconds', '-'), r.get('waited')))
    if fika.get('role') == 'Headless':
        received = None
        for e in events:
            if e.get('eventType') == 'v2.agent.summary':  # RC237: the summary that carries rc215 (was: v2.general.summary)
                rem = (e.get('payload') or {}).get('rc215') or {}
                host = rem.get('host') or {}
                if host:
                    received = host
        w("- Headless host: the raid runs without a local player (RC235 and before: it never started); players' demonstrations %s" % (
            received if received is not None else '-'))
    out['rc236'] = {'role': fika.get('role'), 'mainPlayer': r.get('mainPlayer'), 'game': r.get('game'),
                    'waited': r.get('waited'), 'waitedSeconds': r.get('waitedSeconds'), 'roleEvents': len(role)}


def rc235_section(events, w, out):
    """RC235 (2.0.2). A Fika client's raid (RC215 build): 248 short walk-throughs recorded in five minutes used its 60 sends a
    raid in the first 50 s (59 walks, 1 drop); the later Jump, Vault and Climb demonstrations were never sent. One kind now
    takes at most 20 of the raid's 60 - on the local player's reads, a client's sends and the host's reads of each player.
    A demonstration over its kind's share is skipped ("kindCap") and does not count towards the 60. Lists the demonstrations
    by kind and the ones skipped."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    demo = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.demo.summary']
    live = (demo[-1].get('live') if demo else None) or {}
    if rc < 235 and 'kinds' not in live:
        return
    sent = {}
    sent_cap = {}
    for e in events:
        if e.get('eventType') != 'v2.demo.sent':
            continue
        p = e.get('payload') or {}
        k = p.get('kind') or 'unknown'
        if p.get('outcome') == 'kindCap':
            sent_cap[k] = sent_cap.get(k, 0) + 1
        elif p.get('outcome') == 'sent':
            sent[k] = sent.get(k, 0) + 1
    remote_cap = {}
    for e in events:
        p = e.get('payload') or {}
        if e.get('eventType') == 'v2.demo.remote' and p.get('outcome') == 'kindCap':
            key = '%s:%s' % (p.get('source') or '?', p.get('kind') or 'unknown')
            remote_cap[key] = remote_cap.get(key, 0) + 1
    local_cap = {}
    for e in events:
        p = e.get('payload') or {}
        if e.get('eventType') == 'v2.demo.live' and p.get('outcome') == 'kindCap':
            k = p.get('kind') or 'unknown'
            local_cap[k] = local_cap.get(k, 0) + 1
    w('')
    w('## RC235 Each kind of demonstration has its share')
    w('- Local player: read by kind %s, skipped over the share %s (summary %s)' % (
        live.get('kinds') or '-', local_cap or '-', live.get('kindCapped', '-')))
    if sent or sent_cap:
        w('- Fika client: sent by kind %s, not sent over the share %s' % (sent or '-', sent_cap or '-'))
    if remote_cap:
        w("- Host: players' demonstrations refused over the share %s" % remote_cap)
    out['rc235'] = {'kinds': live.get('kinds'), 'kindCapped': live.get('kindCapped'), 'sent': sent, 'sentKindCap': sent_cap,
                    'remoteKindCap': remote_cap, 'localKindCap': local_cap}
    w('')


def rc234_section(events, w, out):
    """RC234 (2.0.2). The learning gap on a map with nothing published: up to RC233 Core v2 was off for the raid when the map
    had no learned record and no candidate, or when no link was published, and the player's (and the Fika clients')
    demonstrations were never read - a map nobody had learned could never start. Such a raid now reads the map like any (an
    empty list, the NavMesh fingerprint) and stays in a learning phase: the demonstrations are read, stored and published; the
    first published link starts the running phase. Lists the import, the learning phase (why, how long) and the demonstrations
    read and stored."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    demo = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.demo.summary']
    s = (demo[-1].get('learning') if demo else None) or {}
    if rc < 234 and not s:
        return
    imports = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.import']
    imp = imports[-1] if imports else {}
    phases = [(e.get('raidTime'), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.learning']
    live = (demo[-1].get('live') if demo else None) or {}
    cand = (demo[-1].get('candidates') if demo else None) or {}
    w('')
    w('## RC234 Learning without a published link')
    w('- Import: records on the map %s (legacy file %s, read %s, candidates merged %s)' % (
        imp.get('records', '-'), imp.get('found', '-'), imp.get('read', '-'), (imp.get('candidates') or {}).get('merged', '-')))
    w('- Learning phase: entered %s, turned into the running phase %s, learning at the raid end %s, why %s, seconds %s' % (
        s.get('entered', '-'), s.get('toRunning', '-'), s.get('learningNow', '-'), s.get('why') or '-', s.get('seconds', '-')))
    for t, p in phases[:10]:
        w('  - at %.1f: %s (%s), links %s, demonstrations read %s%s' % (
            t or 0, p.get('phase'), p.get('why'), p.get('links', 0), p.get('read', 0),
            ', learned for %s s' % p.get('learnedFor') if p.get('learnedFor') is not None else ''))
    w('- Demonstrations: read %s, published %s, stored %s; candidate store %s' % (
        live.get('read', '-'), live.get('published', '-'), live.get('stored', '-'),
        {k: cand.get(k) for k in ('candidates', 'created', 'demonstrations', 'writes') if k in cand} or '-'))
    out['rc234'] = {'summary': s, 'records': imp.get('records'), 'phases': len(phases)}
    w('')


def rc232_section(events, w, out):
    """RC232 (2.0.2). Raid 20261206-223711 (bigmap, RC231 live): (A) a follower crossed a temporary Jump onto a top off the
    NavMesh while the player stood on it; with no next step and no lane back it was handed back and the relink put it 1.86 m
    down - the body is now held where it stands and the trail asked again once a second (at most 20 s). (B) A takeoff at heading
    dot 0.941, 0.12 m off the line and drifting out, fell short; the predicted landing lateral (lateral + span x tan(heading))
    must now be within 0.36 m too. (C) Every queued-then-admitted follower Drop stepped back to the staging point and turned
    round; a body on the drop's line past the staging point at the lip's height now starts there, without a step back. Lists
    the holds, the Jump takeoffs held for the landing and each Drop's step back and turn."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc232') if summaries else None) or {}
    if rc < 232 and not s:
        return
    holds = [(e.get('raidTime'), nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.offMeshHold']
    ends = [(e.get('raidTime'), nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.offMeshHoldEnd']
    jumps = []
    for e in events:
        if e.get('eventType') != 'v2.agent.jump':
            continue
        p = e.get('payload') or {}
        held = ((p.get('blocks') or {}).get('landingLateral') or 0)
        if held:
            jumps.append((e.get('raidTime'), nick(e), p, held))
    starts = {}
    drops = []
    for e in events:
        et = e.get('eventType')
        p = e.get('payload') or {}
        if p.get('cls') != 'Drop':
            continue
        if et == 'v2.agent.crossing':
            starts[nick(e)] = p
        elif et == 'v2.agent.result':
            c = starts.pop(nick(e), None) or {}
            d = p.get('drop') or {}
            drops.append((e.get('raidTime'), nick(e), p, c, d.get('backStep'), (p.get('turned') or {}).get('max')))
    w('')
    w('## RC232 Off-NavMesh hold, Jump landing on the line, Drops without a back-step')
    w('- Off-NavMesh holds: %s (chained on %s, on the NavMesh %s, timed out %s, released %s); events %d / %d' % (
        s.get('offMeshHolds', '-'), s.get('chained', '-'), s.get('onNavMesh', '-'), s.get('timedOut', '-'), s.get('released', '-'), len(holds), len(ends)))
    for t, b, d in ends[:10]:
        w('  - %s at %.1f: #%s held %s s, %s' % (b, t or 0, d.get('edgeId'), d.get('seconds'), d.get('reason')))
    w('- Jump takeoffs held for a landing off the line: %s crossings (events %d)' % (s.get('jumpLandingLateralHeld', '-'), len(jumps)))
    for t, b, p, held in jumps[:10]:
        to = p.get('takeoff') or {}
        w('  - %s at %.1f: #%s held %d frames, took off heading %s, landing %s m, %s' % (
            b, t or 0, p.get('edgeId'), held, to.get('heading'), to.get('landing'), 'ok' if p.get('ok') else p.get('refused') or 'failed'))
    w('- Drops: started in place at the lip height %s, in place without a step %s, step back of 0.25 m or more %s' % (
        s.get('dropAheadAtLip', '-'), s.get('dropInPlaceStill', '-'), s.get('dropBackSteps', '-')))
    for t, b, p, c, back, turned in drops[:30]:
        w('  - %s at %.1f: #%s %s, step back %s m, turned %s deg, %s' % (
            b, t or 0, p.get('edgeId'), c.get('trigger') or '-', back if back is not None else '-', turned if turned is not None else '-', p.get('outcome')))
    out['rc232'] = {'summary': s, 'holds': len(holds), 'jumpsHeld': len(jumps), 'drops': len(drops),
                    'dropTurnsOver90': sum(1 for x in drops if (x[5] or 0) > 90)}
    w('')


def rc230_section(events, w, out):
    """RC230 (2.0.2). Raid 20261206-215858 (bigmap, a box-to-top route): (1) a Vault onto a box stood in for a Jump that takes
    off from that box top - it ended 0.7 m from the takeoff, the swap credited the Jump's trail step and the followers chased
    partial paths, were teleported or went 60 m round; a stand-in must now cross what the Jump crosses (not end at its takeoff,
    and land where the Jump lands when that is off the NavMesh). (2) The player walked 3.5 - 4.0 m along the top between two
    legs; a gap leg may now be 4.5 m (was 3 m). (3) A Vault from a narrow top (room 0.9 m) walked back 1.2 m and fell off;
    a Vault now runs in from the room there is (room - 0.15 m, at least 0.3 m). Lists the stand-ins taken and refused, the gap
    tests over 3 m and the Vault starts with a short run-in."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc230') if summaries else None) or {}
    if rc < 230 and not s:
        return
    stand_ins = [(e.get('raidTime'), nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.jumpStandIn']
    alts = [(e.get('raidTime'), nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.alternate']
    gaps = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.gapTest']
    long_gaps = [g for g in gaps if (g.get('planar') or 0) > 3.0]
    starts = []
    for e in events:
        if e.get('eventType') not in ('v2.agent.result', 'v2.agent.failure'):
            continue
        p = e.get('payload') or {}
        st = (p.get('vault') or {}).get('start') or {}
        if st and not st.get('standing') and (st.get('leadIn') or 1.2) < 1.2:
            starts.append((e.get('raidTime'), nick(e), p, st))
    w('')
    w('## RC230 Jump stand-ins cross, longer gap legs, short Vault run-ins')
    w('- Stand-ins refused: ending at the Jump takeoff %s, not landing where an off-NavMesh Jump lands %s (checks, not crossings)' % (
        s.get('standInsBackStepRefused', '-'), s.get('standInsOffNavMeshRefused', '-')))
    w('- Stand-ins taken: before the Jump %d, alternates %d' % (len(stand_ins), len(alts)))
    for t, b, d in stand_ins[:10]:
        w('  - %s at %.1f: Jump #%s -> %s #%s (%s)' % (b, t or 0, d.get('from'), d.get('kind'), d.get('to'), d.get('why')))
    w('- Gap legs: up to %s m; gap tests %d, over 3 m %d (walkable or bent %d)' % (
        s.get('gapPlanar', '-'), len(gaps), len(long_gaps), sum(1 for g in long_gaps if g.get('result') in ('walkable', 'bent'))))
    for g in long_gaps[:10]:
        w('  - #%s -> #%s %.2f m, dy %.2f: %s' % (g.get('from'), g.get('to'), g.get('planar') or 0, g.get('dy') or 0, g.get('result')))
    w('- Vault/Climb run-ins shorter than 1.2 m: %d (Vault short run-ins %s)' % (len(starts), s.get('vaultShortLeadIns', '-')))
    for t, b, p, st in starts[:10]:
        w('  - %s at %.1f: %s #%s room %s m, run-in %s m, %s' % (
            b, t or 0, p.get('kind'), p.get('edgeId'), st.get('room'), st.get('leadIn'), p.get('outcome') or p.get('detail') or '-'))
    out['rc230'] = {'summary': s, 'standInsTaken': len(stand_ins), 'longGapTests': len(long_gaps), 'shortRunIns': len(starts)}
    w('')


def rc228_section(events, w, out):
    """RC228 (2.0.2). The watchdog lets a follower's own AI (a fight's search, SAIN, an EFT node) run for 20 s, then teleports it
    near the player. In raid 20261205-220149 (1083 - 1239 s) a follower's own AI searched for an enemy 60 m away: four teleports,
    and each time its own AI walked it back. When the same own logic was ended by a soft-cap teleport shortly before, the wait is
    now 120 s (still bounded). Lists the first teleports, the waits left to the own AI, the teleports at the long cap, and the
    stuck windows (from snapshots) that a wait left to the own AI explains. The stuck KPI itself is not changed."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = ((summaries[-1].get('rc228') if summaries else None) or {}).get('watchdog') or {}
    reps = [(e.get('raidTime'), nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.watchdog.ownLogicRepeat']
    finals = [(e.get('raidTime'), nick(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.watchdog'
              and (e.get('payload') or {}).get('stage') == 2 and str((e.get('payload') or {}).get('reason') or '').endswith(':softWaitCapExceeded')
              and str((e.get('payload') or {}).get('exemptionDetail') or '').startswith('ownLogic:')]
    if rc < 228 and not s and not reps:
        return
    w('')
    w('## RC228 Own logic of a follower: no teleport loop')
    w('- Caps: %s s, %s s for the same own logic within %s s of its teleport' % (s.get('cap', 20), s.get('repeatCap', 120), s.get('window', 120)))
    w('- Soft-cap teleports of an own logic: first %s, at the long cap %s; waits left to the own AI past 20 s %s (events %d)' % (
        s.get('ownSoftCapFinals', '-'), s.get('repeatFinals', '-'), s.get('repeatWaits', '-'), len(reps)))
    for t, b, d in finals[:20]:
        w('  - teleport: %s at %.1f, %s after %.1f s, leader %.1f m, long cap %s' % (
            b, t or 0, d.get('exemptionDetail'), d.get('unhealthyFor') or 0, d.get('leaderDistance') or 0, bool(d.get('repeatOwnLogic'))))
    for t, b, d in reps[:20]:
        w('  - left to its own AI: %s at %.1f, %s again %.0f s after its teleport, leader %.1f m' % (
            b, t or 0, d.get('ownLogic'), d.get('sinceTeleport') or 0, d.get('leaderDistance') or 0))
    stuck = ((out.get('stuckOver8s') or {}).get('episodes')) or []
    explained = [ep for ep in stuck if any(b == ep.get('bot') and ep.get('start', 0) - 1 <= (t or 0) <= ep.get('end', 0) + 1 for t, b, _ in reps)]
    w('- Stuck windows over 8 s with a wait left to the own AI: %d of %d (still counted in the KPI)' % (len(explained), len(stuck)))
    for ep in explained[:10]:
        w('  - %s %.1f - %.1f s (%.1f s, %s)' % (ep.get('bot'), ep.get('start', 0), ep.get('end', 0), ep.get('seconds', 0), ep.get('kind')))
    out['rc228'] = {'summary': s, 'repeatEvents': len(reps), 'ownSoftCapTeleports': len(finals), 'stuckExplained': len(explained)}
    w('')


def rc226_section(events, w, out):
    """RC226 (2.0.2). When the player left the raid, the squad's bodies were moved 500 m down in one frame (raid
    20261205-210429): the out-of-map rescue took them for falls, put them back three times and cut a 3.35 m hole where they had
    stood, kept by a check that tested no pair ("0 of 0 pairs"). A body that went farther in one tick than it can on its own, or
    that someone else teleported, was moved: out of the map it is left to its mover (no rescue, no fall spot). A cut that cannot
    be checked is undone; spots of an older file are dropped. Lists the moves, the bodies left to their mover, the unchecked
    cuts and the dropped spots."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc226') if summaries else None) or {}
    mv, fs = s.get('moved') or {}, s.get('fallSpots') or {}
    moved = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.outOfMap.moved']
    stale = [(e.get('raidTime'), e.get('payload') or {}) for e in events
             if e.get('eventType') == 'v2.fallSpot.store' and (e.get('payload') or {}).get('action') == 'staleDropped']
    unchecked = [(e.get('raidTime'), e.get('payload') or {}) for e in events
                 if e.get('eventType') == 'v2.fallSpot.verified' and (e.get('payload') or {}).get('notChecked')]
    rescues = [e for e in events if e.get('eventType') == 'v2.outOfMap.rescue']
    if rc < 226 and not s and not moved:
        return
    w('')
    w('## RC226 Bodies moved out of the map are not falls')
    w('- Moves by someone: steps too long %s, teleports %s (Bot Traversal\'s own teleports %s); out of the map after a move, left to the mover %s (events %d); rescues %d' % (
        mv.get('jumps', '-'), mv.get('teleports', '-'), mv.get('ownTeleports', '-'), mv.get('outOfMap', '-'), len(moved), len(rescues)))
    w('- Fall spots: file format %s; spots of an older file dropped %s (events %d); cuts undone as unchecked %s (events %d)' % (
        fs.get('format', '-'), fs.get('stale', '-'), len(stale), fs.get('notChecked', '-'), len(unchecked)))
    for t, b, d in moved[:20]:
        a, f = d.get('at') or {}, d.get('from') or {}
        w('  - %s at %s: %s at (%.1f, %.1f, %.1f), %s of %s m from (%.1f, %.1f, %.1f), %ss after the move' % (
            b.get('nickname') or b.get('profileId'), t, d.get('why'), a.get('x', 0), a.get('y', 0), a.get('z', 0), d.get('how'), d.get('length'),
            f.get('x', 0), f.get('y', 0), f.get('z', 0), d.get('sinceMove')))
    for t, d in unchecked[:10]:
        w('  - unchecked: spot %s at %s (%s), ring %s points -> undone, refused' % (d.get('spot'), t, d.get('origin'), d.get('ring')))
    out['rc226'] = {'summary': s, 'moved': len(moved), 'stale': len(stale), 'unchecked': len(unchecked)}
    w('')


def rc225_section(events, w, out):
    """RC225 (2.0.2). A faster rescue puts a falling body back within a fraction of a second, before the RC219 rescue's turn, so
    the holes those bodies fell through never reached the fall spots (raid 20261205-170032 and every raid since RC220: no spot).
    A fall now starts when a body goes down off the ground with no ground below; when someone puts it back (higher again, on the
    NavMesh, within 3 s), its exit goes to the fall spots like a rescue's own. Lists the falls begun, put back, and their exits."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc225') if summaries else None) or {}
    returned = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.outOfMap.returned']
    exits = [(e.get('raidTime'), e.get('payload') or {}) for e in events
             if e.get('eventType') == 'v2.fallSpot.exit' and (e.get('payload') or {}).get('why') == 'returned']
    if rc < 225 and not s and not returned:
        return
    w('')
    w('## RC225 Falls another mover put back')
    w('- Falls begun (off the ground, going down, no ground below) %s; put back by another mover %s (events %s); exits given to the fall spots %s (fall-spot exit events from a return %d)' % (
        s.get('fallStarts', '-'), s.get('returned', '-'), s.get('events', '-'), s.get('exits', '-'), len(exits)))
    for t, b, d in returned[:20]:
        f, to, x = d.get('from') or {}, d.get('to') or {}, d.get('exit')
        w('  - %s at %s: fell at (%.1f, %.1f, %.1f), back at (%.1f, %.1f, %.1f) after %ss (rose %s m)%s' % (
            b.get('nickname') or b.get('profileId'), t, f.get('x', 0), f.get('y', 0), f.get('z', 0), to.get('x', 0), to.get('y', 0), to.get('z', 0),
            d.get('seconds'), d.get('rise'), ', exit (%.1f, %.1f, %.1f)' % (x.get('x', 0), x.get('y', 0), x.get('z', 0)) if x else ', no recent good place - no exit'))
    for t, d in exits[:20]:
        w('  - spot %s%s at %s: exits %s, raids %s, radius %s%s' % (d.get('spot'), ' (new)' if d.get('isNew') else '', t, d.get('exits'), d.get('raids'), d.get('radius'),
            ', refused' if d.get('refused') else ''))
    out['rc225'] = {'summary': s, 'returned': len(returned), 'exits': len(exits)}
    w('')


def rc223_section(events, w, out):
    """RC223. A body whose GameObject is off (put to sleep by another mod) is moved by that mod, not by walking: the physical
    leak scan no longer calls such a move a leak. Raid 20261205-162505 cooled an idle bot 378 m from the player for passing a
    Climb link's ends in 1.5 s while far bots were being put to sleep."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc223') if summaries else None) or {}
    explained = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.leak.asleep']
    leaks = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events
             if e.get('eventType') == 'link.leak' and (e.get('payload') or {}).get('source') == 'physical']
    if rc < 223 and not s and not explained:
        return
    w('')
    w('## RC223 Sleeping bodies are not leaks')
    w('- Bodies seen asleep by the leak scan %s; physical leaks a sleeping body explained %s (events %s); physical leaks still counted %d (target: none by a sleeping body)' % (
        s.get('asleepSeen', '-'), s.get('explained', '-'), s.get('events', '-'), len(leaks)))
    for tm, b, d in explained[:20]:
        w('  - %s at %s: #%s asleep now %s, %ss since last seen asleep, crossed the ends in %ss (straight %s m, NavMesh %s m)' % (
            b.get('nickname') or b.get('profileId'), tm, d.get('edgeId'), d.get('asleepNow'), d.get('sinceAsleep'), d.get('elapsed'),
            d.get('straight'), d.get('baseline')))
    for tm, b, d in leaks[:10]:
        w('  - leak kept: %s at %s: #%s %s -> %s' % (b.get('nickname') or b.get('profileId'), tm, d.get('edgeId'), d.get('kind'), d.get('action')))
    out['rc223'] = {'summary': s, 'explained': len(explained), 'leaks': len(leaks)}
    w('')


def rc222_section(events, w, out):
    """RC222. (1) SAIN's own body turn (its smooth-turn patch turns the body toward SAIN's last look target every frame) is
    paused while BT holds the body, as its movement and look writes are: raid 20261205-140439 held a vault entry 3 s at 29.8
    degrees while BT turned the body and SAIN turned it back. (2) A general bot's takeover that ends before its crossing starts
    is counted by reason and by whose route it was; the first ones are written as v2.general.takeoverEnd events."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc222') if summaries else None) or {}
    ends = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.general.takeoverEnd']
    if rc < 222 and not s and not ends:
        return
    t = s.get('takeoverEnds') or {}
    def counts(d):
        return ', '.join('%s %s' % kv for kv in sorted((d or {}).items(), key=lambda kv: -kv[1])) or '-'
    w('')
    w('## RC222 SAIN body turn paused, takeovers that ended before the crossing')
    w('- SAIN turn hooks %s, turn writes skipped while held %s' % (s.get('sainTurnHooks', '-'), s.get('sainTurnSkips', '-')))
    w('- Takeovers ended before the crossing: %s (events %s); by reason: %s' % (t.get('ends', '-'), t.get('events', '-'), counts(t.get('byReason'))))
    w('  - by route: %s' % counts(t.get('byRoute')))
    w('  - on SAIN routes, by reason: %s' % counts(t.get('sainByReason')))
    for tm, b, d in ends[:30]:
        w('  - %s at %s: #%s %s from %s after %ss, %s m to staging, route %s (SAIN drives %s, route now %s, link still on it %s)' % (
            b.get('nickname') or b.get('profileId'), tm, d.get('edgeId'), d.get('reason'), d.get('from'), d.get('seconds'),
            d.get('toStaging'), d.get('route'), d.get('sainDrives'), d.get('routeNow'), d.get('linkOnRoute')))
    out['rc222'] = {'summary': s, 'endEvents': len(ends)}
    w('')


def rc221_section(events, w, out):
    """RC221. SAIN plans its combat moves itself (its own NavMesh.CalculatePath: moves, path to the enemy, cover, strafe) and steers
    the body along its own corner list, so its routes never ran over a learned window. SAIN's own path queries now see a general
    bot's links; the agent reads SAIN's route, crosses the link and hands back by moving SAIN's corner index past it (or leaves
    the re-plan to SAIN). Lists the hooks found by shape, the mover and route state found, the scoped queries, the routes read,
    the takeovers and the hand-backs."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = summaries[-1] if summaries else {}
    s = last.get('rc221') or {}
    hooks = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.adapter.hooks']
    general = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.general.summary']
    if rc < 221 and not s:
        return
    w('')
    w('## RC221 SAIN own routes over the links')
    sain = (hooks[-1].get('sain') if hooks else None) or {}
    w('- SAIN: installed %s, version %s, status %s, move hooks %s, route scopes %s%s' % (
        sain.get('installed', '-'), sain.get('version', '-'), sain.get('status', '-'), sain.get('move', '-'), sain.get('route', '-'),
        ', error ' + str(sain.get('error')) if sain.get('error') else ''))
    names = [n for n in ((hooks[-1].get('hooks') if hooks else None) or []) if str(n).startswith('SainRoute:')]
    for n in names[:20]:
        w('  - scoped: %s' % n)
    w('- Shape: callers of the path query %s (one step up %s), left as they are %s; mover %s, route state %s' % (
        s.get('callersFound', '-'), s.get('relayCallers', '-'), s.get('callersSkipped', '-'), s.get('mover', '-'), s.get('routeState', '-')))
    w('- Raid: SAIN-known general bots %s, scoped queries %s, routes read %s, takeovers on SAIN routes %s; hand-backs: corner moved %s, missed %s, re-plan left to SAIN %s%s' % (
        s.get('sainKnown', '-'), s.get('scopedCalls', '-'), s.get('routesRead', '-'), last.get('sainRouteTakeovers', '-'),
        s.get('cornerAdvances', '-'), s.get('cornerAdvanceMisses', '-'), s.get('reissuesLeftToSain', '-'),
        ', error ' + str(s.get('error')) if s.get('error') else ''))
    drivers = [((g.get('drivers') or {}).get('sainRoute'), (g.get('drivers') or {}).get('orbitRoute'), (g.get('drivers') or {}).get('botMover')) for g in general]
    if drivers:
        w('- Drivers over the raid (SAIN route / ORBIT route / BotMover, last 8 summaries): %s' % ', '.join('/'.join('-' if v is None else str(v) for v in d) for d in drivers[-8:]))
    out['rc221'] = {'summary': s, 'takeovers': last.get('sainRouteTakeovers'), 'scoped': names}
    w('')


def rc220_section(events, w, out):
    """RC220. Where a bot body left the NavMesh and fell out of the map, the place is kept per map (Data/CoreV2/{map}.fallspots.json)
    and cut out of the NavMesh with a carving obstacle, so no route leads into the hole again. A cut is kept clear of link ends; a cut
    that disconnected the NavMesh around it is undone and the spot refused. Spots confirmed by two exits are cut at the raid start.
    Lists the spots read, the exits, the cuts, the checks after each cut and the refusals."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc220') if summaries else None) or {}
    def evs(name):
        return [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == name]
    store, exits, carves = evs('v2.fallSpot.store'), evs('v2.fallSpot.exit'), evs('v2.fallSpot.carve')
    checks, refused, full = evs('v2.fallSpot.verified'), evs('v2.fallSpot.refused'), evs('v2.fallSpot.full')
    if rc < 220 and not s and not exits and not carves:
        return
    w('')
    w('## RC220 Fall spots cut out of the NavMesh')
    w('- Spots: read %s, now %s, cut now %s; exits %s (new spots %s); cuts %s (at the raid start %s, grown %s); checked %s, undone %s (target 0); too near a link end %s; full %s; writes %s, write errors %s, errors %s' % (
        s.get('loaded', '-'), s.get('spots', '-'), s.get('cutNow', '-'), s.get('exits', '-'), s.get('newSpots', '-'), s.get('carves', '-'),
        s.get('startCarves', '-'), s.get('recarves', '-'), s.get('verified', '-'), s.get('undone', '-'), s.get('refusedLinkEnd', '-'),
        s.get('full', '-'), s.get('writes', '-'), s.get('writeErrors', '-'), s.get('errors', '-')))
    for t, b, d in store[:5]:
        w('  - file: %s at %s (%s spots, %s to cut%s)' % (d.get('action'), t, d.get('spots', '-'), d.get('toCarve', '-'),
            ', ' + str(d.get('error')) if d.get('error') else ''))
    for t, b, d in exits[:30]:
        e = d.get('exit') or {}
        w('  - exit: %s at %s -> spot %s%s (%.1f, %.1f, %.1f), %s, exits %s, raids %s, radius %s%s' % (
            b.get('nickname') or b.get('profileId'), t, d.get('spot'), ' (new)' if d.get('isNew') else '', e.get('x', 0), e.get('y', 0), e.get('z', 0),
            d.get('why'), d.get('exits'), d.get('raids'), d.get('radius'), ', refused' if d.get('refused') else ''))
    for t, b, d in carves[:30]:
        a = d.get('at') or {}
        w('  - cut: spot %s at %s (%s) (%.1f, %.1f, %.1f) radius %s of %s m, %s exits, ring %s points' % (
            d.get('spot'), t, d.get('origin'), a.get('x', 0), a.get('y', 0), a.get('z', 0), d.get('radius'), d.get('wanted'), d.get('exits'), d.get('ring')))
    for t, b, d in checks[:30]:
        w('  - check: spot %s at %s (%s): %s of %s pairs still reach each other%s' % (
            d.get('spot'), t, d.get('origin'), d.get('pairsAfter'), d.get('pairsBefore'), ' -> UNDONE, refused' if d.get('cutsOff') else (' -> UNDONE (unchecked), refused' if d.get('notChecked') else '')))
    for t, b, d in refused[:10]:
        w('  - not cut: spot %s at %s (%s): radius %s, %s m clear of the nearest link end' % (d.get('spot'), t, d.get('why'), d.get('radius'), d.get('cleared')))
    for t, b, d in full[:5]:
        w('  - full: %s spots, exit at %s not kept' % (d.get('spots'), t))
    out['rc220'] = {'summary': s, 'exitEvents': len(exits), 'carveEvents': len(carves), 'checkEvents': len(checks),
                    'undone': sum(1 for _, _, d in checks if d.get('cutsOff')), 'refusedEvents': len(refused)}
    w('')


def rc219_section(events, w, out):
    """RC219. A bot body that fell out of the map (in the air with no floor below, or far under the last place it stood on the
    NavMesh with no NavMesh near) is teleported back to that place, or to the nearest NavMesh, after other mods' faster fall
    rescues had their turn; at most 3 times in 60 s per bot. No crossing starts on a body another mod put to sleep (its game
    object switched off). Lists the rescues, misses, give-ups and the sleeping-body suspensions."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc219') if summaries else None) or {}
    o = s.get('outOfMap') or {}
    rescues = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.outOfMap.rescue']
    gave = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.outOfMap.gaveUp']
    misses = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.outOfMap.miss']
    if rc < 219 and not s and not rescues:
        return
    w('')
    w('## RC219 Bodies back from outside the map, sleeping bodies left alone')
    w('- Out-of-map watch: bodies watched %s, candidates %s, rescues %s (from the last good place %s, nearest NavMesh %s), misses %s, gave up %s, errors %s' % (
        o.get('watched', '-'), o.get('candidates', '-'), o.get('rescues', '-'), o.get('fromGood', '-'), o.get('fromNear', '-'),
        o.get('misses', '-'), o.get('gaveUps', '-'), o.get('errors', '-')))
    w('- By cause: %s' % (o.get('byWhy') or {}))
    w('- Crossings held off a sleeping body (target: every one, no takeover of a body asleep): %s' % s.get('asleepSuspends', '-'))
    for t, b, d in rescues[:30]:
        f, to = d.get('from') or {}, d.get('to') or {}
        w('  - %s at %s: %s, %s (%.1f, %.1f, %.1f) -> (%.1f, %.1f, %.1f), airborne %s s, under the last good place %s m, #%s' % (
            b.get('nickname') or b.get('profileId'), t, d.get('why'), d.get('source'), f.get('x', 0), f.get('y', 0), f.get('z', 0),
            to.get('x', 0), to.get('y', 0), to.get('z', 0), d.get('airborne'), d.get('belowGood'), d.get('count')))
    for t, b, d in gave[:10]:
        w('  - gave up: %s at %s (%s, %s rescues)' % (b.get('nickname') or b.get('profileId'), t, d.get('why'), d.get('rescues')))
    for t, b, d in misses[:10]:
        w('  - no NavMesh in reach: %s at %s (%s)' % (b.get('nickname') or b.get('profileId'), t, d.get('why')))
    out['rc219'] = {'summary': s, 'rescueEvents': len(rescues), 'gaveUpEvents': len(gave), 'missEvents': len(misses)}
    w('')


def rc217_section(events, w, out):
    """RC217. While Bot Traversal holds a bot's body for a crossing it is the only one that moves it. Up to RC216 only the
    writers it knew were paused; another mod could still write the body through the game (a combat stop, a jump, a squad
    spacing step, a fall-recovery teleport) and break the crossing. Now such a write to a held body is refused when the code
    that wrote it is another mod's (told apart by assembly), and ORBIT's per-bot body-support watch is paused like its
    movement update. Lists the guard's hooks, the refused writes by kind and writer, and ORBIT's support hooks."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc217') if summaries else None) or {}
    refused = [(e.get('raidTime'), e.get('bot') or {}, e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.heldBody.refused']
    hooks = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.adapter.hooks']
    orbit = ((hooks[-1].get('orbit') if hooks else None) or {})
    if rc < 217 and not s and not refused:
        return
    w('')
    w('## RC217 Held body: other mods\' writes refused')
    w('- Guard: installed %s, hooks move %s / teleport %s / jump %s' % (s.get('installed', '-'), s.get('moveHooks', '-'), s.get('teleportHooks', '-'), s.get('jumpHooks', '-')))
    w('- Refused: moves %s, teleports %s, jumps %s; teleports of a led follower let through %s' % (
        s.get('movesRefused', '-'), s.get('teleportsRefused', '-'), s.get('jumpsRefused', '-'), s.get('ledTeleportsLet', '-')))
    by = s.get('refusedBy') or {}
    for k, n in sorted(by.items(), key=lambda kv: -kv[1])[:12]:
        w('  - %s x%s' % (k, n))
    w('- ORBIT body-support watch: hooks %s, paused %s (ORBIT installed %s, support hooks at start %s)' % (
        s.get('orbitSupportHooks', '-'), s.get('orbitSupportSkips', '-'), orbit.get('installed', '-'), orbit.get('support', '-')))
    for t, b, d in refused[:20]:
        w('  - %s at %s: %s by %s (#%s)' % (b.get('nickname') or b.get('profileId'), t, d.get('kind'), d.get('writer'), d.get('count')))
    out['rc217'] = {'summary': s, 'refusedEvents': len(refused), 'orbitSupport': orbit.get('support')}
    w('')


def rc215_section(events, w, out):
    """RC215. Fika multiplayer learning. Every bot runs on the Fika host, so only the host publishes links; every player records
    on their own game and a client sends each finished demonstration to the host (Bot Traversal's Fika addon), which checks it
    with its own learning audit and bot-body tests before publishing it. A headless host's player is nobody's: it is never
    recorded, never a range origin, and it leads no follower; the followers of the other players are general bots on the host.
    Lists the role, what a client sent (and why not), what the host received, read and refused, the live demonstrations by
    source, and the players' followers counted by their leader."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    fika = header.get('fika') or {}
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc215') if summaries else None) or {}
    roles, sent, remote, census, client = [], [], [], [], []
    live = {}
    for e in events:
        et = e.get('eventType')
        d = e.get('payload') or {}
        if et == 'v2.fika.role':
            roles.append(d)
        elif et == 'v2.demo.sent':
            sent.append(d)
        elif et == 'v2.demo.remote':
            remote.append(d)
        elif et == 'v2.fika.followers':
            census.append((e.get('raidTime'), d))
        elif et == 'v2.fika.summary':
            client.append(d.get('rc215') or {})
        elif et == 'v2.demo.live':
            src = d.get('source') or 'local'
            k = d.get('outcome') or '-'
            live.setdefault(src, {})
            live[src][k] = live[src].get(k, 0) + 1
    if not s and client:
        s = client[-1]
    if rc < 215 and not s and not roles and not sent and not remote:
        return
    w('')
    w('## RC215 Fika multiplayer learning')
    w('- Session: Fika installed %s, isServer %s, isHeadless %s, role %s, transport %s' % (
        fika.get('installed', '-'), fika.get('isServer', '-'), fika.get('isHeadless', '-'), fika.get('role', '-'), fika.get('transport', '-')))
    for d in roles[:5]:
        f = d.get('fika') or {}
        w('  - role %s (%s), transport %s, players %s' % (f.get('role'), d.get('mode'), d.get('transport'), d.get('players', '-')))
    c = s.get('client') or {}
    h = s.get('host') or {}
    ok = [d for d in sent if d.get('outcome') == 'sent']
    notsent = {}
    for d in sent:
        if d.get('outcome') != 'sent':
            notsent[d.get('outcome')] = notsent.get(d.get('outcome'), 0) + 1
    w('- Client: sent %d (summary %s), not sent %s, largest %s bytes' % (
        len(ok), c.get('sent', '-'), ', '.join('%s x%d' % kv for kv in sorted(notsent.items(), key=lambda kv: str(kv[0]))) or '-', c.get('maxBytes', '-')))
    for d in ok[:10]:
        w('  - episode %s %s: %s bytes, %s points (hold %s)' % (d.get('episode'), d.get('kind'), d.get('bytes'), d.get('points'), d.get('hold')))
    refused = {}
    for d in remote:
        refused[(d.get('source'), d.get('outcome'))] = refused.get((d.get('source'), d.get('outcome')), 0) + 1
    w('- Host: received %s, read %s, queued %s, senders %s, read by sender %s' % (
        h.get('received', '-'), h.get('read', '-'), h.get('queued', '-'), h.get('senders', '-'), h.get('readFrom', '-')))
    if refused:
        w('  - refused: ' + ', '.join('%s %s x%d' % (k[0], k[1], n) for k, n in sorted(refused.items(), key=lambda kv: str(kv[0]))))
    if live:
        w('- Live demonstrations by source:')
        for src in sorted(live):
            w('  - %s: %s' % (src, ', '.join('%s x%d' % kv for kv in sorted(live[src].items()))))
    w('- Followers of the players by their leader (changes): %d' % len(census))
    for t, d in census[:10]:
        w('  - at %s: %s (players %s, others %s)' % (t, d.get('followers'), d.get('players'), d.get('others')))
    out['rc215'] = {'summary': s, 'session': {k: fika.get(k) for k in ('installed', 'isServer', 'isHeadless', 'role', 'transport')},
                    'sent': len(ok), 'notSent': [{'why': k, 'count': n} for k, n in notsent.items()],
                    'refused': [{'source': k[0], 'why': k[1], 'count': n} for k, n in refused.items()],
                    'bySource': live, 'census': [{'at': t, 'followers': d.get('followers')} for t, d in census]}
    w('')


def rc214_section(events, w, out):
    """RC214. Up to RC213 Bot Traversal's raid ended when the player died ("worldGone"). It now lasts as long as the game world:
    while the leader is down its followers are general bots (F12 07, 07b - 07d), a crossing one of them held is finished first,
    and the recording pauses. Lists the leader's changes, every follower handed over and what it did, and the crossings and
    results of those bots after the leader went down."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc214') if summaries else None) or {}
    changes, handed = [], []
    for e in events:
        et = e.get('eventType')
        if et == 'v2.leader':
            changes.append((e.get('raidTime'), e.get('payload') or {}))
        elif et == 'v2.leader.follower':
            handed.append((e.get('raidTime'), (e.get('bot') or {}), e.get('payload') or {}))
    if rc < 214 and not s and not changes:
        return
    downs = [t for t, d in changes if d.get('state') == 'down']
    down_at = downs[0] if downs else None
    ids = set(b.get('profileId') for _, b, _ in handed if b.get('profileId'))
    after, results = [], {}
    if down_at is not None:
        for e in events:
            t = e.get('raidTime')
            b = e.get('bot') or {}
            if t is None or t < down_at or not isinstance(b, dict):
                continue
            et = e.get('eventType')
            d = e.get('payload') or {}
            if et == 'v2.agent.crossing':
                after.append((t, b, d, b.get('profileId') in ids))
            elif et == 'v2.agent.result':
                k = ('handed' if b.get('profileId') in ids else 'other', d.get('outcome'))
                results[k] = results.get(k, 0) + 1
    w('')
    w('## RC214 Leader down: followers as general bots')
    w('- Summary: leader up %s, downs %s, followers at down %s, crossings finished %s, agents ended %s, down for %s s' % (
        s.get('leaderUp', '-'), s.get('downs', '-'), s.get('followersAtDown', '-'), s.get('finished', '-'), s.get('ended', '-'), s.get('downFor', '-')))
    for t, d in changes:
        w('  - %s at %s: %s followers, general scope %s (on %s)' % (d.get('state'), t, d.get('followers'), d.get('generalScope'), d.get('generalOn')))
    w('- Followers handed over: %d' % len(handed))
    for t, b, d in handed[:20]:
        w('  - %s at %s: %s (edge %s, state %s)' % (b.get('nickname') or b.get('profileId'), t, d.get('action'), d.get('edgeId'), d.get('state')))
    w('- Crossings after the leader went down: %d (by handed-over followers: %d)' % (len(after), sum(1 for x in after if x[3])))
    for t, b, d, h in after[:20]:
        w('  - %s #%s %s at %s%s' % (b.get('nickname') or b.get('profileId'), d.get('edgeId'), d.get('kind'), t, ' (follower)' if h else ''))
    if results:
        w('- Results after it: ' + ', '.join('%s %s x%d' % (k[0], k[1], n) for k, n in sorted(results.items(), key=lambda kv: str(kv[0]))))
    out['rc214'] = {'summary': s, 'changes': [{'at': t, 'state': d.get('state'), 'followers': d.get('followers')} for t, d in changes],
                    'handed': len(handed), 'crossingsAfter': len(after), 'followerCrossingsAfter': sum(1 for x in after if x[3]),
                    'results': [{'who': k[0], 'outcome': k[1], 'count': n} for k, n in results.items()]}
    w('')


def rc213_section(events, w, out):
    """RC213 (raid 20261201-130037 bigmap; RC212, F12 test bots). The chain's walk gap was used, but from where the Climb
    before it left the body (0.5 m short of the gap's tested start, lower and to the side) the walk went straight to the
    gap's end over untested ground, crouched from its start, and the body stuck in a crack (5 of 8 crossings ended in a
    teleport) while the followers stepped over it standing. Lists every walk-gap crossing (lane points, whether the tested
    start was a gate, the crouch arc), where the pose went down, the failures with where the body stood, and the summary."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc213') if summaries else None) or {}

    def gap(d):
        try:
            return int(d.get('edgeId')) > 800000000
        except (TypeError, ValueError):
            return False

    starts, holds, fails, results = [], [], [], {}
    for e in events:
        et = e.get('eventType')
        d = e.get('payload') or {}
        if not gap(d):
            continue
        if et == 'v2.agent.crossing':
            starts.append(d)
        elif et == 'v2.agent.pose' and d.get('phase') == 'hold':
            holds.append(d)
        elif et == 'v2.agent.failure':
            fails.append(d)
        elif et == 'v2.agent.result':
            k = (d.get('edgeId'), d.get('outcome'), d.get('reason'))
            results[k] = results.get(k, 0) + 1
    if rc < 213 and not s and not starts:
        return
    w('')
    w('## RC213 Walk gaps from the tested start, crouched near where a standing body hits')
    w('- Summary: start gates %s, gone down at the crouch point %s, gap legs with a crouch point %s' % (
        s.get('startGates', '-'), s.get('crouchLate', '-'), s.get('crouchFromLegs', '-')))
    w('- Walk-gap crossings begun: %d' % len(starts))
    for d in starts[:30]:
        lane = d.get('lane') or {}
        w('  - #%s attempt %s (%s): lane %s pts, start gate %s, crouch arc %s, staging %s' % (
            d.get('edgeId'), d.get('attempt'), d.get('trigger'), lane.get('points'), lane.get('startGate', '-'),
            lane.get('crouchArc', '-'), d.get('staging')))
    late = [h for h in holds if h.get('crouchAlong') is not None]
    w('- Crouch holds on walk gaps: %d (went down along the lane: %d)' % (len(holds), len(late)))
    for h in late[:20]:
        w('  - #%s down at %s m (%s)' % (h.get('edgeId'), h.get('crouchAlong'), h.get('crouchDetail') or '-'))
    w('- Walk-gap failures: %d' % len(fails))
    for d in fails[:20]:
        walk = d.get('walk') or {}
        w('  - #%s %s at %s/%s m, body %s, climbs %s' % (d.get('edgeId'), d.get('reason'), d.get('along'), d.get('corridor'),
                                                         d.get('body'), walk.get('climbs')))
    if results:
        w('- Walk-gap results: ' + ', '.join('#%s %s%s x%d' % (k[0], k[1], (' ' + str(k[2])) if k[2] else '', n)
                                            for k, n in sorted(results.items(), key=lambda kv: str(kv[0]))))
    else:
        w('- Walk-gap results: none')
    out['rc213'] = {'summary': s, 'crossings': len(starts),
                    'startGates': sum(1 for d in starts if (d.get('lane') or {}).get('startGate')),
                    'crouchAlong': [h.get('crouchAlong') for h in late][:20], 'failures': len(fails),
                    'results': [{'id': k[0], 'outcome': k[1], 'reason': k[2], 'count': n} for k, n in results.items()]}
    w('')


def rc212_section(events, w, out):
    """RC212 (raid 20261201-120243 bigmap; RC211, F12 test bots). The gap tests from Climb #330's top to DropDown #318 failed:
    no ground under the drop's entry (the sill the player crouched on) and, on the straight line, a window pane's ballistic
    collider. The host's rays used the bullet layers. Lists the layers the gap test now uses (ground: bullet or player
    collision layers; body: the player's collision layers), the gap tests that relied on an end the player stood on, the
    chains from an island top with their verdicts, and the bots that crossed them."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    tests = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.gapTest']
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc212') if summaries else None) or {}
    lc = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.legChains']
    masks = (lc[-1].get('gapMasks') if lc else None) or {}
    if rc < 212 and not masks and not s:
        return
    chains = (lc[-1].get('chains') if lc else None) or []
    tails = [c for c in chains if c.get('tail')]
    tail_ids = set(c.get('id') for c in tails)
    crossed = {}
    for e in events:
        if e.get('eventType') != 'v2.agent.result':
            continue
        d = e.get('payload') or {}
        if d.get('edgeId') in tail_ids:
            k = (d.get('edgeId'), d.get('outcome') or d.get('result'))
            crossed[k] = crossed.get(k, 0) + 1
    w('')
    w('## RC212 Gap tests on the layers a body stands on, ends the player stood on')
    w('- Ground layers: %s' % (', '.join(str(x) for x in masks.get('ground') or []) or '-'))
    w('- Body layers: %s' % (', '.join(str(x) for x in masks.get('body') or []) or '-'))
    stood = [t for t in tests if t.get('endsStood')]
    w('- Gap tests walkable only by an end the player stood on: %d (summary %s)' % (len(stood), s.get('endsStood', '-')))
    for t in stood[:20]:
        w('  - #%s -> #%s: %s%s' % (t.get('from'), t.get('to'), t.get('result'), (' via %s' % t.get('via')) if t.get('via') else ''))
    w('- Chains from an island top: %d' % len(tails))
    for c in tails[:20]:
        w('  - #%s legs %s: %s%s' % (c.get('id'), c.get('legs'), c.get('reason'), (' (%s)' % c.get('detail')) if c.get('detail') else ''))
    if crossed:
        w('- Island-top chains the bots took: ' + ', '.join('#%s %s x%d' % (k[0], k[1], n) for k, n in sorted(crossed.items(), key=lambda kv: str(kv[0]))))
    else:
        w('- Island-top chains the bots took: none')
    out['rc212'] = {'masks': masks, 'summary': s, 'endsStood': [(t.get('from'), t.get('to')) for t in stood][:20],
                    'tails': [{'id': c.get('id'), 'legs': c.get('legs'), 'reason': c.get('reason')} for c in tails][:20],
                    'crossed': [{'id': k[0], 'outcome': k[1], 'count': n} for k, n in crossed.items()]}
    w('')


def rc211_section(events, w, out):
    """RC211 (raid 20261201-113546 bigmap; RC210, F12 test bots). Climb #330 was published and a test bot climbed it; the
    gap to DropDown #318 failed the host's test (no record said where), so there was no chain and the bot stood on the top
    until the test tool moved it. Lists every gap test (link.gapTest: the legs, the straight line's verdict, the metres along
    to the failing point and what the body hit, the waypoint a bent lane went through, the crack stepped over), the chains
    that start on an island's top (tail) and the summary counters."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    tests = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.gapTest']
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc211') if summaries else None) or {}
    lc = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.legChains']
    chains = (lc[-1].get('chains') if lc else None) or []
    tails = [c for c in chains if c.get('tail')]
    if rc < 211 and not tests and not s:
        return
    w('')
    w('## RC211 Gap tests, bent lanes, cracks stepped over, chains from an island top')
    from collections import Counter
    res = Counter(t.get('result') for t in tests)
    w('- Gap tests logged: %d (%s); summary bent %s, strides %s, tail chains %s' % (
        len(tests), ', '.join('%s %d' % kv for kv in sorted(res.items(), key=lambda kv: str(kv[0]))) or '-',
        s.get('bent', '-'), s.get('strides', '-'), s.get('tailChains', '-')))
    for t in tests[:40]:
        w('  - #%s -> #%s %s m dy %s: %s (straight %s at %s m%s)%s%s' % (
            t.get('from'), t.get('to'), t.get('planar'), t.get('dy'), t.get('result'), t.get('straight'), t.get('at'),
            (' hit %s' % t.get('hit')) if t.get('hit') else '', (' via %s' % t.get('via')) if t.get('via') else '',
            (' crack %s m' % t.get('stride')) if t.get('stride') else ''))
    w('- Chains from an island top: %d%s' % (len(tails), (' (' + ', '.join('#%s %s %s' % (c.get('id'), c.get('legs'), c.get('reason')) for c in tails[:10]) + ')') if tails else ''))
    out['rc211'] = {'tests': len(tests), 'results': dict(res), 'summary': s, 'tails': [c.get('id') for c in tails],
                    'failed': [{'from': t.get('from'), 'to': t.get('to'), 'result': t.get('result'), 'at': t.get('at'), 'hit': t.get('hit')}
                               for t in tests if t.get('result') not in ('walkable', 'bent')][:40]}
    w('')


def rc210_section(events, w, out):
    """RC210 (raid 20261201-104641 bigmap; RC209, F12 test bots). The player climbed onto a narrow top (Climb #330, its exit on a
    small NavMesh patch there), walked 2.6 m along it off the NavMesh and dropped through an opening (DropDown #318, entry off
    the NavMesh, 30 proofs). The followers replayed the trail; the test bots took the long plain way round: #318 was refused
    ("entryOffNavMesh") and no leg chain held it (legs had to join within 1 m, the first leg had to end off the NavMesh).
    Lists the gap tests, the leg chains with a walk gap (a Walk leg of at most 3 m) or a first leg on the NavMesh (island),
    whether each was published, the legs that crouch, and the gap legs the bots crossed."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc210') if summaries else None) or {}
    lc = [e.get('payload') or {} for e in events if e.get('eventType') == 'link.legChains']
    gaps = (lc[-1].get('gaps') if lc else None) or s.get('gaps') or {}
    gap_base = 800000000
    chains = [c for c in ((lc[-1].get('chains') if lc else None) or [])
              if any(isinstance(l, int) and l > gap_base for l in (c.get('legs') or [])) or c.get('island')]
    edges = {}
    for e in events:
        if e.get('eventType') == 'link.edges':
            for d in (e.get('payload') or {}).get('edges') or []:
                edges[d.get('id')] = d
    crossed = [e for e in events if e.get('eventType') == 'v2.agent.result' and isinstance((e.get('payload') or {}).get('edgeId'), int)
               and (e.get('payload') or {}).get('edgeId') > gap_base]
    if rc < 210 and not s and not gaps and not chains:
        return
    w('')
    w('## RC210 Leg chains over a walk gap or from a first leg on the NavMesh')
    w('- Gap tests: %s tested, %s walkable, %s body blocked, %s no ground under' % (
        gaps.get('tested', '-'), gaps.get('walkable', '-'), gaps.get('bodyBlocked', '-'), gaps.get('noGround', '-')))
    w('- Published chains with a gap leg: %s; with an island first leg: %s; legs that crouch: %s' % (
        gaps.get('gapChains', '-'), gaps.get('islandChains', '-'), gaps.get('crouchLegs', '-')))
    for c in chains[:20]:
        d = edges.get(c.get('id')) or {}
        legs = ['gap' if isinstance(l, int) and l > gap_base else '#%s' % l for l in (c.get('legs') or [])]
        w('  - #%s %s [%s]%s%s: %s%s' % (c.get('id'), c.get('chain'), ' + '.join(legs), ' island' if c.get('island') else '',
                                       (' crouch %s' % c.get('crouchLegs')) if c.get('crouchLegs') else '',
                                       'published' if d.get('published') else (d.get('reason') or c.get('reason') or '-'),
                                       (' (%s)' % d.get('detail')) if d.get('detail') and not d.get('published') else ''))
    w('- Gap legs crossed by the bots: %d%s' % (
        len(crossed), (' (' + ', '.join('%.1f s %s chain #%s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('chainLink'))
                                      for e in crossed[:8]) + ')') if crossed else ''))
    out['rc210'] = {'gaps': gaps, 'chains': [{'id': c.get('id'), 'chain': c.get('chain'), 'legs': c.get('legs'), 'island': c.get('island'),
                                              'published': bool((edges.get(c.get('id')) or {}).get('published'))} for c in chains],
                    'gapLegsCrossed': len(crossed), 'summaryGapLegsCrossed': s.get('gapLegsCrossed')}
    w('')


def rc209_section(events, w, out):
    """RC209 (raids 20261129-214646 Interchange, -220202 factory4_day; RC208, PIT). Interchange: the chain #700007 (DropDown
    #46 down onto a trailer bed off the NavMesh, Climb #43 back up) joined two points the published links already joined
    (#50); the followers dropped one after another onto the bed, one retreated into the ground pocket beside it, RetrySame
    walked it into the step and RouteAround went 194 m round. 615 - 627 s: two followers catching up with a standing player
    gave way to each other. factory: the moving-leader chase flapped (ineligible while airborne), EFT's door opener closed
    open doors on the followers' way and walked them at 0.5 m/s, a shut door was never opened and the watchdog teleported.
    Lists leg chains not published because the links already connect, middles held, retreats refused off the NavMesh,
    bodies below an unwalkable staging point, airborne chase holds and follower doors kept open or opened."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc209') if summaries else None) or {}
    holds = [e for e in events if e.get('eventType') == 'v2.trail.middleHold']
    doors = [e for e in events if e.get('eventType') == 'v2.follow.doorAssist']
    joined = max([(e.get('payload') or {}).get('chainsAlreadyJoined') or 0 for e in events if e.get('eventType') == 'link.publish'] or [0])
    if rc < 209 and not s and not holds and not doors:
        return
    w('')
    w('## RC209 Leg chains whose links already connect, the middle of a chain held, retreats off the NavMesh, bodies below the staging point, follower doors')
    w('- Leg chains not published (the published links already connect their ends): %s' % s.get('chainsAlreadyJoined', joined))
    w('- Middles of a leg chain held (the next leg starts off the NavMesh): %d%s; entries held back for a held middle: %s' % (
        len(holds), (' (' + ', '.join('%.1f s %s line #%s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('line'))
                                      for e in holds[:8]) + ')') if holds else '', s.get('middleWaits', '-')))
    w('- Retreats refused, the body off the NavMesh: %s' % s.get('retreatsOffNavMesh', '-'))
    w('- Failures below an unwalkable staging point (RouteAround or the last step, no RetrySame): %s' % s.get('belowStaging', '-'))
    w('- Moving-leader chase held while airborne: %s' % s.get('airborneHolds', '-'))
    w('- Follower doors kept open: %s; opened by the watchdog: %d%s; refused: %s' % (
        s.get('doorsKeptOpen', '-'), len(doors), (' (' + ', '.join('%.1f s %s' % (e.get('raidTime') or 0, _rc203_who(e)) for e in doors[:8]) + ')') if doors else '',
        s.get('doorAssistsRefused', '-')))
    out['rc209'] = {'chainsAlreadyJoined': s.get('chainsAlreadyJoined', joined), 'middleHolds': len(holds), 'middleWaits': s.get('middleWaits'),
                    'retreatsOffNavMesh': s.get('retreatsOffNavMesh'), 'belowStaging': s.get('belowStaging'), 'airborneHolds': s.get('airborneHolds'),
                    'doorsKeptOpen': s.get('doorsKeptOpen'), 'doorsAssisted': len(doors), 'doorAssistsRefused': s.get('doorAssistsRefused')}
    w('')


def rc208_section(events, w, out):
    """RC208 (raids 20261129-201415 bigmap, -202507 Interchange, -203803 factory4_day; RC207, PIT). Interchange: the trial
    DropDown #800005 resolved its staging point on the settle floor (both at y 27.11); Chris and Ghost walked to and past the
    settle point and never fell (noProgress, fellShort), one teleport, one detour. Interchange 1086.9 - 1096.8 s: Ghost gave
    way to a moving teammate four times in 8 s while the player sprinted away and was teleported 27 m behind. factory
    1619 - 1628 s: with the player running, PIT's Follow was forced every 0.45 s (stale target), every call a new path, 0.2 s
    Idle and a turn; two followers were teleported. animatorFrozen covered 55 - 85 % of the windows, mostly off screen.
    Lists Drops completed level, contacts between followers running after the player together, the stale-target refresh
    interval, and the motion windows that are frozen on screen."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    s = (summaries[-1].get('rc208') if summaries else None) or {}
    drops = [e for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('cls') == 'Drop']
    level = [e for e in drops if ((e.get('payload') or {}).get('drop') or {}).get('level')]
    windows = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.motion.quality']
    frozen = [p for p in windows if p.get('verdict') == 'animatorFrozen']
    seen = [p for p in windows if 'animatorFrozenOnScreen' in p]
    if rc < 208 and not s and not level and not seen:
        return
    w('')
    w('## RC208 Level Drops, followers running after the player together, stale-path refreshes, animatorFrozen on screen')
    w('- Drop crossings completed level (staging point on the settle floor): %d of %d Drop results%s' % (
        len(level), len(drops), (' (' + ', '.join('%.1f s %s #%s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('edgeId'))
                                                  for e in level[:8]) + ')') if level else ''))
    w('- Contacts between two followers running after the player together, no yield: %s' % s.get('chaseContactsSkipped', '-'))
    w('- Stale-target refresh of the moving-leader chase: every %s s' % s.get('staleRefreshSeconds', '-'))
    w('- Motion windows animatorFrozen (on screen only): %d of %d%s' % (
        len(frozen), len(windows), (' (frozen on screen %.1f s of %.1f s seen)' % (
            sum(p.get('animatorFrozenOnScreen') or 0 for p in seen), sum(p.get('onScreen') or 0 for p in seen))) if seen else ''))
    out['rc208'] = {'dropLevel': len(level), 'drops': len(drops), 'chaseContactsSkipped': s.get('chaseContactsSkipped'),
                    'staleRefreshSeconds': s.get('staleRefreshSeconds'), 'frozenWindows': len(frozen), 'windows': len(windows)}
    w('')


def rc207_section(events, w, out):
    """RC207 (raid 20261129-192123 bigmap; RC206, PIT). The double plank going down: the player ran off the upper floor onto
    the plank 1.4 m down and on down it; every follower walked the temporary drop down the slope past its settle point to the
    plank's foot (where the player had run), "landingInvalid" 2 m under the settle window, and was walked 2.5 m back up the
    plank (UnstickToNearestEnd) before the lane took it down again. The small door: the player hopped through it 0.11 m lower;
    that matched an imported DropDown of the same place before the door's published WalkThrough, the followers' temporary
    drop ran its straight line across the doorway into the wall beside it (fellShort, teleports). Lists Drop landings
    accepted on the player's own breadcrumbs, the trail going on from there, Drop landingInvalid failures, short hops
    registered as a published WalkThrough's crossing, and the RC207 counters."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    walked = [e for e in events if e.get('eventType') == 'v2.trail.walkedOn']
    trail = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.summary']
    demo = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.demo.summary']
    t = trail[-1] if trail else {}
    capture = ((demo[-1].get('capture') if demo else None) or {})
    hops = capture.get('knownHops')
    drops = [e for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('cls') == 'Drop']
    lower = [e for e in drops if (e.get('payload') or {}).get('completion') == 'lowerFloor']
    invalid = [e for e in events if e.get('eventType') == 'v2.agent.failure' and (e.get('payload') or {}).get('cls') == 'Drop' and
               (e.get('payload') or {}).get('reason') == 'landingInvalid']
    if rc < 207 and not walked and 'walkedOn' not in t and hops is None:
        return
    w('')
    w("## RC207 Drop landings on the player's way on, short hops through a published WalkThrough")
    w("- The trail went on from the player's breadcrumb the body stood at after a crossing: %d%s" % (
        len(walked), (' (' + ', '.join('%.1f s %s %s -> %s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('cursorFrom'),
                                       (e.get('payload') or {}).get('cursorTo')) for e in walked[:8]) + ')') if walked else ''))
    w('- Drop crossings completed on the floor below the settle point (lowerFloor): %d of %d Drop results' % (len(lower), len(drops)))
    w('- Drop landingInvalid failures (target 0 where the player walked on): %d%s' % (
        len(invalid), (' (' + ', '.join('%.1f s %s #%s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('edgeId'))
                                        for e in invalid[:8]) + ')') if invalid else ''))
    w("- Short hops registered as a published WalkThrough's crossing (before an imported drop): %s" % (hops if hops is not None else '-'))
    w('- Counters: walked on %s' % t.get('walkedOn', '-'))
    out['rc207'] = {'walkedOn': len(walked), 'lowerFloor': len(lower), 'landingInvalid': len(invalid), 'knownHops': hops, 'walkedOnCounter': t.get('walkedOn')}
    w('')


def rc206_section(events, w, out):
    """RC206 (raids 20261129-165216 Interchange, -170302 bigmap, -171030 factory4_day; RC205, PIT). bigmap: two followers took
    the long way. At 1084.1 s a chase retired the trail to the newest breadcrumb 0.1 s before the walk through the small door
    and the drop behind it were registered; neither was owed and the follower walked the plain NavMesh's 220 m way round.
    At the rugged walk a 1 m step on the link's far side matched the published link (the older breadcrumb 1.3 m from its
    start); a follower was sent to the link's start, 7.6 m away in a straight line and 100 m round, and the step timed out.
    Lists Skip / Chase decisions held before a demonstration still in progress, known-link matches the plain NavMesh walks
    short (not registered), staging points refused as a long detour, and the RC206 counters."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    held = [e for e in events if e.get('eventType') in ('v2.trail.skip', 'v2.trail.chase') and (e.get('payload') or {}).get('heldOpen')]
    trail = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.summary']
    demo = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.demo.summary']
    t = trail[-1] if trail else {}
    capture = ((demo[-1].get('capture') if demo else None) or {})
    plain = capture.get('knownWalkedPlain')
    if rc < 206 and not held and 'stagingDetours' not in t and plain is None:
        return
    w('')
    w('## RC206 Chases held before a crossing in progress, plain-walked known steps, staging detours')
    w('- Skip / Chase held before a demonstration still in progress: %d%s' % (
        len(held), (' (' + ', '.join('%.1f s %s %s held %s' % (e.get('raidTime') or 0, _rc203_who(e), e.get('eventType')[9:],
                                      (e.get('payload') or {}).get('heldOpen')) for e in held[:8]) + ')') if held else ''))
    w('- Known-link matches the plain NavMesh walks short (not registered): %s' % (plain if plain is not None else '-'))
    w('- Staging points refused as a long detour: %s; retires held open (counter): %s' % (t.get('stagingDetours', '-'), t.get('retiresHeldOpen', '-')))
    out['rc206'] = {'heldOpen': len(held), 'knownWalkedPlain': plain, 'stagingDetours': t.get('stagingDetours'), 'retiresHeldOpen': t.get('retiresHeldOpen')}
    w('')


def rc204_section(events, w, out):
    """RC204 (raids 20261129-134933 Interchange, -141214 bigmap; RC203, PIT). Interchange: every failure at one place. A trail
    chain went from a Jump onto a narrow ledge into a Walk back across it; the body slid off onto the ground 1.1 m below and the
    ladder walked it back to a staging point up on the ledge, took another link up there and teleported it (six times). The
    ladder's alternates and the Jump's stand-ins were links staged on the floor above the body (approach stalled, teleport, or
    the 196 m way round). A chase moved the cursor past a step captured 60 ms later; the next step was out of reach and the
    follower ran 188 m round. Lists Walk falls off the lane and how they went on, alternates whose approach stalled at once,
    the steps before an owed step owed instead, and the agent's RC204 counters."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    fails = [e for e in events if e.get('eventType') == 'v2.agent.failure' and not str((e.get('payload') or {}).get('reason') or '').startswith('forced:')]
    falls = [e for e in fails if (e.get('payload') or {}).get('reason') == 'fellOffLane']
    results = [e for e in events if e.get('eventType') == 'v2.arbiter.result']

    def ended(e):
        p = e.get('payload') or {}
        t = e.get('raidTime') or 0
        for r in results:
            rp = r.get('payload') or {}
            if _rc203_who(r) == _rc203_who(e) and rp.get('edgeId') == p.get('edgeId') and 0 <= (r.get('raidTime') or 0) - t <= 10:
                return rp.get('outcome')
        return '?'
    alts = [e for e in events if e.get('eventType') == 'v2.agent.alternate']   # a Jump's stand-in logs v2.agent.jumpStandIn as well
    stalled = []
    for a in alts:
        t = a.get('raidTime') or 0
        to = (a.get('payload') or {}).get('to')
        for f in fails:
            fp = f.get('payload') or {}
            if _rc203_who(f) == _rc203_who(a) and fp.get('edgeId') == to and 0 <= (f.get('raidTime') or 0) - t <= 4 and \
                    fp.get('reason') in ('approachStalled', 'approachTimeout'):
                stalled.append((a, f))
                break
    befores = [e for e in events if e.get('eventType') == 'v2.trail.stepBefore']
    restarts = [e for e in events if e.get('eventType') == 'v2.agent.restart']
    summaries = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    counters = (summaries[-1].get('rc204') if summaries else None) or {}
    if rc < 204 and not falls and not stalled and not befores and not counters:
        return
    w('')
    w('## RC204 Falls off a Walk lane, alternates on another floor, the step before an owed step')
    w('- Walk falls off the lane: %d%s; restarts from the start %d' % (
        len(falls), (' (' + ', '.join('%.1f s %s #%s -> %s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('edgeId'), ended(e))
                                      for e in falls[:8]) + ')') if falls else '', len(restarts)))
    w('- Alternates / stand-ins: %d; approach stalled within 4 s: %d%s' % (
        len(alts), len(stalled), (' (' + ', '.join('%.1f s %s #%s -> #%s %s' % (a.get('raidTime') or 0, _rc203_who(a), (a.get('payload') or {}).get('from'),
                                  (a.get('payload') or {}).get('to'), (f.get('payload') or {}).get('reason')) for a, f in stalled[:8]) + ')') if stalled else ''))
    w('- Steps before an owed step owed instead: %d%s' % (
        len(befores), (' (' + ', '.join('%.1f s %s episode %s for %s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('before'),
                                        (e.get('payload') or {}).get('owed')) for e in befores[:8]) + ')') if befores else ''))
    if counters:
        w('- Agent counters: alternates off the floor %s, fell off %s (routed on %s, teleported %s), step before owed %s' % (
            counters.get('alternatesOffFloor', 0), counters.get('fellOffLane', 0), counters.get('fellOffRoutedOn', 0),
            counters.get('fellOffTeleported', 0), counters.get('stepBeforeOwed', 0)))
    out['rc204'] = {'fellOffLane': len(falls), 'fellOffEnded': collections.Counter(ended(e) for e in falls), 'restarts': len(restarts),
                    'alternates': len(alts), 'alternatesStalled': len(stalled), 'stepBefore': len(befores), 'counters': counters}
    w('')


def rc203_section(events, w, out):
    """RC203 (raids 20261127-112122 Interchange, -113512 bigmap, -114828 factory4_day; RC202, PIT, 1 follower). factory: hand-over
    brakes 2 of 5 (40 %), both a nearLeader Stop beside a standing player - the hand-back's own result, now an intended stop.
    bigmap: no-attempt 4.0 / 10 min from one general bot at one place (a Jump, then its alternate Vault three times): the gate
    counts failure episodes (a failure while a recovery step runs is that episode's). Interchange: the crouched WalkThrough up a
    0.69 m step stalled with the body rising (noProgress), the restart crossed: a climb toward the lane's height is progress.
    Lists the intended stops and the brakes left, failure events against episodes, Walk climbs and noProgress stalls with their
    rise, and Jump takeoff misses whose whole window passed between two ticks."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    intended = rc203_intended_stops(events)
    results = [e for e in events if e.get('eventType') == 'v2.agent.result' and ((e.get('payload') or {}).get('outcome') == 'crossed')]
    slowed = [e for e in results if ((e['payload'].get('rejoin') or {}).get('brake')) or id(e['payload']) in intended]
    left = [e for e in slowed if id(e['payload']) not in intended]
    fails = [e for e in events if e.get('eventType') == 'v2.agent.failure' and not str((e.get('payload') or {}).get('reason') or '').startswith('forced:')]
    episodes = [e for e in fails if (e.get('payload') or {}).get('step') is None]
    by_cls = collections.Counter((e.get('payload') or {}).get('failure') or '?' for e in fails)
    ep_cls = collections.Counter((e.get('payload') or {}).get('failure') or '?' for e in episodes)
    walk_stalls = [e for e in fails if (e.get('payload') or {}).get('cls') == 'Walk' and (e.get('payload') or {}).get('reason') == 'noProgress']
    climbs = sum(((e['payload'].get('walls') or {}).get('climbs') or 0) for e in results)
    climbed_results = sum(1 for e in results if ((e['payload'].get('walls') or {}).get('climbs') or 0) > 0)
    misses = [e for e in fails if (e.get('payload') or {}).get('reason') == 'jumpTakeoffMissed']

    def skipped(p):
        j = p.get('jump') or {}
        if 'takeoffSkipped' in j:
            return bool(j.get('takeoffSkipped'))
        b = j.get('blocks') or {}
        # older builds: only "early" ticks, then the one "overshot" tick - nothing seen inside the window
        return bool(b) and b.get('overshot', 0) == 1 and set(b) <= {'early', 'overshot', 'airborne', 'transition'}
    skips = [e for e in misses if skipped(e.get('payload') or {})]
    if rc < 203 and not slowed and len(fails) == len(episodes) and not walk_stalls and not misses:
        return
    w('')
    w('## RC203 Intended stops, failure episodes, Walk climb progress, takeoff windows passed in one tick')
    w('- Crossings that slowed in the rejoin: %d; intended stops beside a standing player %d; brakes left %d of %d crossings%s' % (
        len(slowed), len(slowed) - len(left), len(left), len(results),
        (' (' + ', '.join('%.1f s %s' % (e.get('raidTime') or 0, _rc203_who(e)) for e in left[:8]) + ')') if left else ''))
    w('- Failures: %d events (%s), %d episodes (%s); events while a recovery step ran %d' % (
        len(fails), ', '.join('%s %d' % kv for kv in sorted(by_cls.items())) or 'none',
        len(episodes), ', '.join('%s %d' % kv for kv in sorted(ep_cls.items())) or 'none', len(fails) - len(episodes)))
    w('- Walk climb progress: %d clock restarts over %d crossings; Walk noProgress stalls %d%s' % (
        climbs, climbed_results, len(walk_stalls),
        (' (' + ', '.join('%.1f s %s #%s rose %s m, climbs %s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('edgeId'),
            ((e.get('payload') or {}).get('walk') or {}).get('rise', '?'), ((e.get('payload') or {}).get('walk') or {}).get('climbs', '?')) for e in walk_stalls[:8]) + ')') if walk_stalls else ''))
    w('- Jump takeoff misses: %d; the whole window passed between two ticks: %d%s' % (
        len(misses), len(skips),
        (' (' + ', '.join('%.1f s %s #%s from %s' % (e.get('raidTime') or 0, _rc203_who(e), (e.get('payload') or {}).get('edgeId'),
            ((e.get('payload') or {}).get('jump') or {}).get('missedFrom', '?')) for e in skips[:8]) + ')') if skips else ''))
    out['rc203'] = {'slowed': len(slowed), 'intendedStops': len(slowed) - len(left), 'brakes': len(left), 'crossed': len(results),
                    'failureEvents': len(fails), 'failureEpisodes': len(episodes), 'byClass': dict(by_cls), 'episodesByClass': dict(ep_cls),
                    'walkClimbs': climbs, 'walkStalls': len(walk_stalls), 'jumpMisses': len(misses), 'jumpTakeoffsSkipped': len(skips)}
    w('')


def rc202_section(events, w, out):
    """RC202 (Interchange raid 20261127-094913, PIT, 1 follower): 3 of 21 crossings braked, all three a nearLeader hand-back
    to Stop with the player 3.4 / 4.5 / 4.8 m away and still running. The user chose (2026-11-27): with the player 4 - 5 m
    away and moving, the hand-back is a short plain route to 2.5 m short of the player (Stop when the plain path is not
    complete). Lists, for any build, the nearLeader hand-backs by mode, those at 4 - 5 m with the player moving (the
    player's speed from the breadcrumbs, or the event's own leaderSpeed from RC202), and the brakes right after a Stop."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    crumbs = [(e.get('raidTime') or 0, (e.get('payload') or {}).get('position')) for e in events if e.get('eventType') == 'playerBreadcrumb']
    crumbs = [c for c in crumbs if isinstance(c[1], dict)]
    times = [c[0] for c in crumbs]

    def speed_at(t):
        if len(crumbs) < 2:
            return None
        i = bisect.bisect_left(times, t - 0.5)
        j = bisect.bisect_left(times, t + 0.5)
        i, j = min(max(i, 0), len(crumbs) - 1), min(max(j, 0), len(crumbs) - 1)
        if j <= i or crumbs[j][0] - crumbs[i][0] <= 0.05:
            return None
        a, b = crumbs[i][1], crumbs[j][1]
        return math.hypot(b['x'] - a['x'], b['z'] - a['z']) / (crumbs[j][0] - crumbs[i][0])

    hands, brakes = [], []
    for e in events:
        et, b, t, p = e.get('eventType'), who(e), e.get('raidTime') or 0, e.get('payload') or {}
        if et == 'v2.pit.handback' and str(p.get('why') or '').split(':')[0] == 'nearLeader':
            spd = p.get('leaderSpeed')
            if not isinstance(spd, (int, float)):
                spd = speed_at(t)
            hands.append((t, b, p.get('mode'), p.get('leader'), spd, p.get('status'), bool(p.get('nearRoute'))))
        elif et == 'v2.agent.result' and ((p.get('rejoin') or {}).get('brake')):
            brakes.append((t, b))
    modes = collections.Counter(h[2] for h in hands)
    band = [h for h in hands if isinstance(h[3], (int, float)) and h[3] > 4.0 and isinstance(h[4], (int, float)) and h[4] >= 1.0]
    band_modes = collections.Counter(h[2] for h in band)
    stops = [h for h in hands if h[2] == 'Stop']
    after = []
    for t, b in brakes:
        for h in stops:
            if h[1] == b and 0 <= t - h[0] <= 1.0:
                after.append((t, b, h[3], h[4]))
                break
    if rc < 202 and not band:
        return
    w('')
    w('## RC202 Hand-back near a moving player: a short route at 4 - 5 m, not a stop')
    w('- nearLeader hand-backs: %d (%s)' % (len(hands), ', '.join('%s %d' % kv for kv in sorted(modes.items())) or 'none'))
    w('- Of them with the player 4 - 5 m away and moving (>= 1 m/s): %d (%s)%s' % (
        len(band), ', '.join('%s %d' % kv for kv in sorted(band_modes.items())) or 'none',
        (' - ' + ', '.join('%.1f s %s %s m %.1f m/s %s%s' % (h[0], h[1], h[3], h[4], h[2], (' (' + h[5] + ')') if h[5] else '') for h in band[:8])) if band else ''))
    w('- Brakes within 1 s after a nearLeader Stop: %d of %d brakes%s' % (
        len(after), len(brakes), (' (' + ', '.join('%.1f s %s at %s m' % x[:3] for x in after[:8]) + ')') if after else ''))
    out['rc202'] = {'nearLeaderHandBacks': len(hands), 'byMode': dict(modes), 'movingBand': len(band), 'movingBandByMode': dict(band_modes),
                    'brakesAfterNearLeaderStop': len(after), 'brakes': len(brakes)}
    w('')


def rc201_section(events, w, out):
    """RC201 (Interchange raid 20261127-094913, PIT, 1 follower): the player went back down WalkThrough #33 (0.69 m long,
    episode 17, the recorder's knownWay reverse). A link shorter than the 1.5 m match radius also matched with its ends
    swapped, so the trail took #33 (one way up) for the step: its staging point lay on the player's new side (RC200's
    approach lane carried Ghost down, the chain walked #33 up again), Ghost stood above the next DropDown out of reach and
    the watchdog teleported him. RC200's raid (20261126-231248, episode 19) was the same link the same way. Lists, for any
    build, the demonstrations the recorder saw crossing a known link backwards and whether the trail then used that link
    (target 0), and the published links passed over as reversed (v2.trail.reversed, RC201+)."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    backwards = {}   # episode -> (time, kind, known link)
    used = []        # (time, bot, episode, kind, link, how)
    used_keys = set()
    reversed_rows = []
    results = {}
    summ = None
    for e in events:
        et, b, t, p = e.get('eventType'), who(e), e.get('raidTime') or 0, e.get('payload') or {}
        if et == 'v2.capture.episode' and p.get('knownWay') == 'reverse' and p.get('known') is not None:
            backwards[p.get('episode')] = (t, p.get('kind'), p.get('known'))
        elif et in ('v2.trail.cross', 'v2.trail.chain', 'v2.trail.approachLane'):
            ep = p.get('next') if et == 'v2.trail.chain' else p.get('episode')
            link = p.get('stepEdgeId') if et == 'v2.trail.approachLane' else p.get('edgeId')
            if ep in backwards and link == backwards[ep][2] and (b, ep) not in used_keys:
                used_keys.add((b, ep))
                used.append((t, b, ep, backwards[ep][1], link, et.split('.')[-1]))
        elif et == 'v2.trail.decision' and p.get('owed') in backwards and p.get('refused') == 'stagingUnreachable' and (b, p.get('owed')) not in used_keys:
            # before RC201 the matched link's staging point lay on the player's new side: refused as out of reach
            used_keys.add((b, p.get('owed')))
            used.append((t, b, p.get('owed'), backwards[p['owed']][1], backwards[p['owed']][2], 'stagingUnreachable'))
        elif et == 'v2.trail.reversed':
            reversed_rows.append((t, b, p.get('episode'), p.get('kind'), p.get('edgeId')))
        elif et == 'v2.trail.result' and p.get('episode') in backwards:
            results.setdefault((b, p.get('episode')), p.get('outcome'))
        elif et == 'v2.trail.summary':
            summ = p.get('reversed') or summ
    if rc < 201 and not backwards:
        return
    w('')
    w('## RC201 Steps crossed backwards over a short published link')
    w('- Demonstrations crossing a known link backwards (recorder knownWay reverse): %d%s' % (
        len(backwards), (' (' + ', '.join('episode %s %s #%s at %.1f s' % (ep, v[1], v[2], v[0]) for ep, v in sorted(backwards.items())[:8]) + ')') if backwards else ''))
    w('- Of them taken by the trail as that link, the other way (target 0): %d%s' % (
        len(used), (' (' + ', '.join('%.1f s %s episode %s %s #%s by %s' % x for x in used[:8]) + ')') if used else ''))
    if rc >= 201 or reversed_rows:
        w('- Published links passed over as reversed: %d%s' % (
            len(reversed_rows), (' (' + ', '.join('%.1f s %s episode %s %s #%s' % x for x in reversed_rows[:8]) + ')') if reversed_rows else ''))
        res = collections.Counter(results.values())
        w('- Those steps then: %s' % (', '.join('%s %d' % kv for kv in sorted(res.items())) or '-'))
        w('- Summary: %s' % (summ or '-'))
    out['rc201'] = {'backwardsDemonstrations': len(backwards), 'takenAsTheLinkTheOtherWay': len(used),
                    'reversedPassedOver': len(reversed_rows), 'stepResults': dict(collections.Counter(results.values()))}
    w('')


def rc200_section(events, w, out):
    """RC200 (Interchange raid 20261126-231248, PIT, 1 follower): the player ran down a rubble slope the plain NavMesh does
    not join and dropped off its end (DropDown episode 20). Its staging point was unreachable from Ghost's side of the gap
    (v2.trail.chase stagingUnreachable), the chase ran a partial path to the gap's edge and stopped, and the watchdog
    teleported Ghost 8.6 s later. Such a step is now approached along the player's own breadcrumbs (v2.trail.approachLane)
    and crossed from the lane's end. Lists, for any build, the unreachable-staging chases and the watchdog teleports of the
    same bot within 20 s after one (target 0), and the approach lanes with their results."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    chases, teleports, lanes, lane_results, chained = [], [], [], [], []
    approach_steps, step_results = {}, []
    summ = None
    for e in events:
        et, b, t, p = e.get('eventType'), who(e), e.get('raidTime') or 0, e.get('payload') or {}
        if et == 'v2.trail.chase' and p.get('reason') == 'stagingUnreachable':
            chases.append((t, b, p.get('episode'), p.get('kind')))
        elif et == 'v2.watchdog' and p.get('action') == 'teleported':
            teleports.append((t, b))
        elif et == 'v2.trail.approachLane':
            lanes.append((t, b, p.get('outcome'), p.get('episode'), p.get('kind'), p.get('points'), p.get('length'), p.get('checks')))
        elif et == 'v2.trail.result' and p.get('source') == 'approachLane':
            lane_results.append((t, b, p.get('outcome'), p.get('reason')))
        elif et == 'v2.trail.chain' and p.get('approach') and p.get('step') == 'next':
            chained.append((t, b, p.get('next'), p.get('kind')))
            approach_steps[(b, p.get('next'))] = t
        elif et == 'v2.trail.result' and (b, p.get('episode')) in approach_steps:
            step_results.append((t, b, p.get('episode'), p.get('outcome')))
            approach_steps.pop((b, p.get('episode')))
        elif et == 'v2.trail.summary':
            summ = p.get('approach') or summ
    after = []
    for t, b, ep, kind in chases:
        for tt, bb in teleports:
            if bb == b and 0 <= tt - t <= 20.0:
                after.append((t, b, ep, kind, tt))
                break
    if rc < 200 and not chases:
        return
    w('')
    w('## RC200 Owed steps out of reach: approach lanes along the player\'s breadcrumbs')
    w('- Owed steps chased because their staging point was unreachable: %d%s' % (
        len(chases), (' (' + ', '.join('%.1f s %s episode %s %s' % x for x in chases[:8]) + ')') if chases else ''))
    w('- Of them followed by a watchdog teleport of the same bot within 20 s (target 0): %d%s' % (
        len(after), (' (' + ', '.join('%.1f s %s episode %s %s -> teleport %.1f s' % x for x in after[:8]) + ')') if after else ''))
    if rc >= 200 or lanes:
        outcomes = collections.Counter(x[2] for x in lanes)
        w('- Approach lanes: %d issued, %d not found (%s)' % (
            outcomes.get('lane', 0), sum(v for k, v in outcomes.items() if k != 'lane'),
            ', '.join('%s %d' % kv for kv in sorted(outcomes.items()) if kv[0] != 'lane') or 'none'))
        for t, b, oc, ep, kind, pts, length, checks in lanes[:8]:
            w('  - %.1f s %s episode %s %s: %s, %s points, %s m, %s checks' % (t, b, ep, kind, oc, pts, length, checks))
        res = collections.Counter(x[2] for x in lane_results)
        w('- Approach lane results: %s; went on to the step %d; the step then %s' % (
            ', '.join('%s %d' % kv for kv in sorted(res.items())) or 'none', len(chained),
            ', '.join('%s %d' % kv for kv in sorted(collections.Counter(x[3] for x in step_results).items())) or '-'))
        w('- Summary: %s' % (summ or '-'))
    out['rc200'] = {'unreachableChases': len(chases), 'teleportsAfterUnreachable': len(after),
                    'approachLanes': sum(1 for x in lanes if x[2] == 'lane'), 'approachMisses': sum(1 for x in lanes if x[2] != 'lane'),
                    'approachCrossed': sum(1 for x in lane_results if x[2] == 'crossed'), 'approachChained': len(chained),
                    'stepsCrossedAfterApproach': sum(1 for x in step_results if x[3] == 'crossed')}
    w('')


def rc199_section(events, w, out):
    """RC199 (Interchange raid 20261126-220839, PIT, PassThrough on): temporary DropDown #1000001 failed 4
    of 4 - (1) three bodies landed on the far side (along 4.56 - 4.64 of 5.19) and stopped 0.55 m short of the settle point;
    the landing never read as steady while they pressed on, so each ran 5 s to executeTimeout and the arbiter settled it
    (partialSettled). A landing that stopped on the far side now completes there (summary rc199 dropStalledLandings);
    (2) a body waiting on the floor beside the crate, 2.4 m off the drop's line and below its lip, was taken as already
    inside the drop (startedInside), failed fellShort and was teleported. Inside now needs the body within 0.6 m of the
    drop's own path (summary rc199 dropInsideOffLine). Lists both for any build."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    far_timeouts, inside, stalled = [], {}, 0
    inside_rows = []
    summ = None
    for e in events:
        et, b, t, p = e.get('eventType'), who(e), e.get('raidTime') or 0, e.get('payload') or {}
        if et == 'v2.agent.failure' and p.get('cls') == 'Drop' and p.get('reason') == 'executeTimeout':
            d = p.get('drop') or {}
            along, corr = p.get('along'), p.get('corridor')
            if d.get('phase') == 'Landed' and isinstance(along, (int, float)) and isinstance(corr, (int, float)) and corr > 0 and along >= 0.58 * corr:
                far_timeouts.append((t, b, p.get('edgeId'), along, corr))
        elif et == 'v2.agent.crossing' and p.get('cls') == 'Drop' and p.get('startedInside'):
            inside[b] = (t, p.get('edgeId'), p.get('distanceToStaging'))
        elif et == 'v2.agent.result' and p.get('cls') == 'Drop':
            if (p.get('drop') or {}).get('stalledLanding'):
                stalled += 1
            if b in inside and inside[b][1] == p.get('edgeId'):
                t0, edge, dist = inside.pop(b)
                inside_rows.append((t0, b, edge, dist, p.get('outcome'), p.get('reason')))
        elif et == 'v2.agent.summary':
            summ = p.get('rc199') or summ
    if rc < 199 and not (far_timeouts or inside_rows):
        return
    w('')
    w('## RC199 Drop landings stopped on the far side, Drops started inside off their path')
    w('- Drop executeTimeouts after a landing on the far side (target 0): %d%s' % (
        len(far_timeouts), (' (' + ', '.join('%.1f s %s #%s along %s of %s' % x for x in far_timeouts[:8]) + ')') if far_timeouts else ''))
    w('- Drop crossings that started inside the drop: %d' % len(inside_rows))
    for t0, b, edge, dist, outcome, reason in inside_rows[:8]:
        w('  - %.1f s %s #%s, %s m from staging: %s%s' % (t0, b, edge, dist, outcome, (' (' + reason + ')') if reason else ''))
    if rc >= 199:
        w('- Landings completed where the body stopped (DropPolicy.StalledLanding): %d (summary %s)' % (stalled, summ or '-'))
    out['rc199'] = {'farSideTimeouts': len(far_timeouts), 'startedInside': len(inside_rows),
                    'startedInsideFailed': sum(1 for r in inside_rows if r[4] == 'failed'), 'stalledLandings': stalled}
    w('')


def rc198_section(events, w, out):
    """RC198 (Interchange raids 20261125-225250 with PIT, 20261125-225756 test bots without PIT): (1) RC197's move-up looked at
    the first teammate crossing only; a teammate granted and still walking in had its lead-in taken and the waiter was sent
    back out (v2.agent.waitSpot ownLeadIn within 3 s of the same bot's v2.agent.moveUp) - the move-up now waits for every
    holder and takes a short corridor's end; (2) an F12 target sent while a test bot's agent was on a Climb moved the body
    74 m (EFT's GoToPoint off the NavMesh) and the Climb ended as an attempt failure - such a target now waits (test.target
    deferred). Lists both for any build, and failures that follow a teleport of the same bot within 2 s."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('profileId') if isinstance(b, dict) else b
    last_up, bounced = {}, []
    tele, after_tele = {}, []
    deferred = 0
    for e in events:
        et, b, t, p = e.get('eventType'), who(e), e.get('raidTime') or 0, e.get('payload') or {}
        if et == 'v2.agent.moveUp' and not p.get('refused'):
            last_up[b] = (t, p.get('edgeId'))
        elif et == 'v2.agent.waitSpot' and p.get('ownLeadIn') and b in last_up and t - last_up[b][0] <= 3.0 and last_up[b][1] == p.get('edgeId'):
            bounced.append((t, p.get('edgeId')))
            last_up.pop(b, None)
        elif et == 'v2.teleport':
            tele[b] = t
        elif et == 'v2.agent.failure' and b in tele and 0 <= t - tele[b] <= 2.0:
            after_tele.append((t, p.get('edgeId'), p.get('kind'), p.get('reason')))
        elif et == 'test.target' and p.get('deferred'):
            deferred += 1
    summ = None
    for e in events:
        if e.get('eventType') == 'v2.agent.summary':
            summ = (e.get('payload') or {}).get('rc198') or summ
    if rc < 198 and not (bounced or after_tele):
        return
    w('')
    w('## RC198 Move-ups out of a lead-in, test-tool targets on a link')
    w('- Move-ups sent back out of the lead-in of a teammate still walking in: %d%s (target 0)' % (
        len(bounced), (' (' + ', '.join('%.1f s #%s' % x for x in bounced[:8]) + ')') if bounced else ''))
    w('- Failures within 2 s of a teleport of the same bot: %d%s' % (
        len(after_tele), (' (' + ', '.join('%.1f s #%s %s %s' % x for x in after_tele[:8]) + ')') if after_tele else ''))
    if rc >= 198:
        w('- Test-tool targets held while the agent was on a link: %d (summary %s)' % (deferred, summ or '-'))
    out['rc198'] = {'moveUpBounces': len(bounced), 'failuresAfterTeleport': len(after_tele), 'targetsDeferred': deferred}
    w('')


def rc197_section(events, w, out):
    """RC197 (raid 20261125-220446): the line's overhead is the walk from the wait spot into the link after the grant (median
    0.5 s a hand-over, about 29 s in the raid); the first in line of a Walk / Drop now moves up to just behind the staging
    point once the holder is 1.2 m along (v2.agent.moveUp), and the admission times grant -> crossing start (summary rc197
    startGapP90). Lists grant -> crossing start by class for the bots that waited (any build)."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    waited, granted, starts = set(), {}, collections.defaultdict(list)
    for e in events:
        et, b, t = e.get('eventType'), who(e), e.get('raidTime') or 0
        if et in ('v2.agent.queue', 'v2.agent.waitSpot', 'v2.trail.chainQueued'):
            waited.add(b)
        elif et == 'v2.agent.admitted' and b in waited:
            granted[b] = t
            waited.discard(b)
        elif et == 'v2.agent.crossing' and b in granted:
            p = e.get('payload') or {}
            starts[str(p.get('cls') or p.get('kind') or '?')].append(t - granted.pop(b))
    moves = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.agent.moveUp']
    planned = [p for p in moves if not p.get('refused')]
    refused = collections.Counter(str(p.get('refused')) for p in moves if p.get('refused'))
    summ = None
    for e in events:
        if e.get('eventType') == 'v2.agent.summary':
            summ = (e.get('payload') or {}).get('rc197') or summ
    if rc < 197 and not starts:
        return
    def p50(xs):
        xs = sorted(xs)
        return xs[len(xs) // 2] if xs else None
    w('')
    w('## RC197 Move up behind the holder, grant -> crossing start')
    allx = [x for xs in starts.values() for x in xs]
    w('- Grant -> crossing start of the bots that waited: %d hand-overs, median %s s, total %.1f s (%s)' % (
        len(allx), round(p50(allx), 2) if allx else '-', sum(allx), ', '.join(
            '%s %d median %.2f' % (k, len(xs), p50(xs)) for k, xs in sorted(starts.items())) or '-'))
    if rc >= 197:
        w('- Moved up: %d (refused %d%s)' % (len(planned), sum(refused.values()),
                                           (': ' + ', '.join('%s %d' % kv for kv in sorted(refused.items()))) if refused else ''))
        for p in planned[:8]:
            w('  - #%s %s: %s m to staging, holder %s m along (%s)' % (p.get('edgeId'), p.get('cls'), p.get('toStaging'),
                                                                     p.get('holderAlong'), p.get('holderClass')))
        if summ:
            w('- Counters: move-ups %s, refused %s, spots %s / refused %s; grant -> start p90 %s s over %s' % (
                summ.get('moveUps'), summ.get('moveUpsRefused'), summ.get('moveUpSpots'), summ.get('moveUpSpotsRefused'),
                summ.get('startGapP90'), summ.get('startGapSamples')))
    out['rc197'] = {'moveUps': len(planned), 'moveUpsRefused': dict(refused), 'grantToStart': {k: round(p50(xs), 2) for k, xs in starts.items()},
                    'grantToStartTotal': round(sum(allx), 1), 'startGapP90': (summ or {}).get('startGapP90')}
    w('')


def rc196_section(events, w, out):
    """RC196 (raid 20261125-212139): (1) a chain step's lane back starts where the body walked to (the end of the step it
    just crossed), not past a futile step retired after it (laneFrom < cursor); (2) a step taken again and given up without
    an attempt within a second of its failure is the same failure (v2.trail.result repeat, not counted); (3) a Walk / Drop
    that stalled before its far side is walked once more from its staging point (RestartFromStart, v2.agent.restart) before
    the alternates and the last step; (4) the last step of a PIT follower's trail step teleports to its far end
    (v2.agent.teleport end farEnd). Lists the teleports (any build) with the end they went to."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    teleports = [(e.get('raidTime') or 0, who(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.teleport']
    if rc < 196 and not teleports:
        return
    chains = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.chain']
    walked = [p for p in chains if p.get('step') == 'laneBack' and isinstance(p.get('laneFrom'), int) and isinstance(p.get('cursor'), int)
              and p.get('laneFrom') < p.get('cursor')]
    results = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.result']
    repeats = [p for p in results if p.get('repeat')]
    gaveUp = [p for p in results if p.get('givesUp')]
    restarts = [(e.get('raidTime') or 0, who(e), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.agent.restart']
    decisions = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.arbiter.decision']
    restartDecisions = [p for p in decisions if p.get('step') == 'RestartFromStart']
    # the outcome of each restart: the next result of the same bot on the same edge
    outcomes = collections.Counter()
    for t, b, p in restarts:
        nxt = next((e for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('raidTime') or 0) >= t and who(e) == b
                    and (e.get('payload') or {}).get('edgeId') == p.get('edgeId')), None)
        outcomes[((nxt or {}).get('payload') or {}).get('outcome') or 'none'] += 1
    w('')
    w('## RC196 Lane back from the walked point, one failure once, restart from the start, teleport across')
    if rc >= 196:
        w('- Lanes back from the walked point (past a retired step): %d%s' % (len(walked), (' (laneFrom/cursor ' + ', '.join(
            '%s/%s' % (p.get('laneFrom'), p.get('cursor')) for p in walked[:8]) + ')') if walked else ''))
        failed = [p for p in results if p.get('outcome') != 'crossed']   # RC198: v2.trail.result carries the crossings too
        w('- Trail results: %d (failed %d), the same failure again (not counted) %d, steps given up %d' % (len(results), len(failed), len(repeats), len(gaveUp)))
        w('- Restarts from the staging point: %d (arbiter decisions %d; next result %s)' % (
            len(restarts), len(restartDecisions), ', '.join('%s %d' % kv for kv in sorted(outcomes.items())) or '-'))
        for t, b, p in restarts[:8]:
            w('  - %.1f s %s #%s %s (%s, %s): along %s of %s m, %s m to staging%s' % (
                t, b, p.get('edgeId'), p.get('kind'), p.get('cause'), p.get('side'), p.get('along'), p.get('corridor'), p.get('toStaging'),
                ', trail step' if p.get('trail') else ''))
    ends = collections.Counter((p.get('end') or 'unknown') for t, b, p in teleports)
    w('- Last-step teleports: %d (%s)' % (len(teleports), ', '.join('%s %d' % kv for kv in sorted(ends.items())) or '-'))
    for t, b, p in teleports[:8]:
        w('  - %.1f s %s #%s moved %s to %s (%s)' % (t, b, p.get('edgeId'), p.get('moved'), p.get('to'), p.get('end') or '-'))
    summ = None
    for e in events:
        if e.get('eventType') == 'v2.agent.summary':
            summ = (e.get('payload') or {}).get('rc196') or summ
    tsum = None
    for e in events:
        if e.get('eventType') == 'v2.trail.summary':
            pl = e.get('payload') or {}
            if 'lanesFromWalked' in pl:
                tsum = pl
    if summ or tsum:
        w('- Counters: restarts %s, trail teleports across %s, lanes from walked %s, repeat failures %s' % (
            (summ or {}).get('restarts', '-'), (summ or {}).get('trailTeleportsAcross', '-'),
            (tsum or {}).get('lanesFromWalked', '-'), (tsum or {}).get('repeatFailures', '-')))
    out['rc196'] = {'lanesFromWalked': len(walked), 'repeatFailures': len(repeats), 'givenUp': len(gaveUp), 'restarts': len(restarts),
                    'restartOutcomes': dict(outcomes), 'teleports': len(teleports), 'teleportEnds': dict(ends)}
    w('')


def rc195_section(events, w, out):
    """RC195 (raid 20261125-164829): a temporary Drop's run-in walks the player's breadcrumbs from its staging point to the
    entry (the straight line cut over a gap the player stepped over; bodies off to the side went diagonally into it), with
    the Walk lane's entry rule, and a crouched one goes down where the player went down (standing before). A temporary Drop
    whose ends do not descend is refused ("noDescent"). Lists every temporary Drop crossing with where it started (any
    build: the RC194 raid shows the case); the run-in counts only for a build of RC195 or later."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    def temporary(eid):
        return isinstance(eid, int) and 1000000 <= eid < 1500000
    starts, rows = {}, []
    for e in events:
        et, p = e.get('eventType'), e.get('payload') or {}
        if et == 'v2.agent.crossing' and p.get('cls') == 'Drop' and temporary(p.get('edgeId')):
            starts[(who(e), p.get('edgeId'))] = p
        elif et == 'v2.agent.result' and p.get('cls') == 'Drop' and temporary(p.get('edgeId')):
            s = starts.pop((who(e), p.get('edgeId')), {}) or {}
            ri = s.get('runIn') or {}
            rows.append((e.get('raidTime') or 0, who(e), p.get('edgeId'), p.get('outcome'), p.get('reason'), s.get('startedInside'),
                         s.get('distanceToStaging'), ri.get('points'), ri.get('entryGate'), ri.get('crouchArc'), (p.get('drop') or {}).get('crouchDue')))
    if rc < 195 and not rows:
        return
    edges = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.edge' and (e.get('payload') or {}).get('cls') == 'Drop']
    refused = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.refused' and (e.get('payload') or {}).get('reason') == 'noDescent']
    w('')
    w('## RC195 Temporary Drops on the player\'s run-in')
    if rc >= 195:
        with_run = [p for p in edges if (p.get('runIn') or 0) > 0]
        w('- Temporary Drop steps resolved: %d, on the player\'s run-in %d, crouch point on the run-in %d' % (
            len(edges), len(with_run), sum(1 for p in with_run if p.get('crouchAt'))))
        w('- Level Drops refused (noDescent): %d%s' % (len(refused), (' (episodes ' + ', '.join(str(p.get('episode')) for p in refused[:8]) + ')') if refused else ''))
    by = collections.Counter(r[3] for r in rows)
    w('- Temporary Drop crossings: %d (%s)' % (len(rows), ', '.join('%s %d' % kv for kv in sorted(by.items())) or '-'))
    for t, b, eid, outcome, why, inside, ds, pts, gate, carc, due in [r for r in rows if r[3] != 'crossed'][:8]:
        w('  - %.1f s %s #%s %s (%s): started inside %s, %.2f m from staging; run-in %s, entry gate %s, crouch arc %s, crouched %s' % (
            t, b, eid, outcome, why, inside, ds or 0, pts if pts is not None else '-', gate if gate is not None else '-',
            carc if carc is not None else '-', due if due is not None else '-'))
    out['rc195'] = {'dropSteps': len(edges), 'runIns': sum(1 for p in edges if (p.get('runIn') or 0) > 0), 'noDescent': len(refused),
                    'crossings': len(rows), 'crossed': by.get('crossed', 0)}
    w('')


def rc194_section(events, w, out):
    """RC194 (raid 20261125-161451, 772.9 s): a follower's lane into a crouched DropDown stalled, the guarantee put it back
    on the pipe top and the trail gave it the chain's head (a Climb staged on the ground below); that staging was out of
    reach, so the DropDown was never tried again. A chain head out of reach now gives way to the owed step itself
    (v2.trail.headGaveWay). Lists every failed trail lane with what the bot did next (any build: the RC193 raid shows the
    case); the head count only for a build of RC194 or later."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    rc = int(m.group(1)) if m else 0
    gave = [e for e in events if e.get('eventType') == 'v2.trail.headGaveWay']
    lanes = [i for i, e in enumerate(events) if e.get('eventType') == 'v2.trail.result' and (e.get('payload') or {}).get('source') == 'lane'
             and (e.get('payload') or {}).get('outcome') in ('failed', 'abandoned')]
    if rc < 194 and not lanes:
        return
    def who(e):
        b = e.get('bot')
        return b.get('nickname') if isinstance(b, dict) else b
    rows = []
    for i in lanes:
        f = events[i]
        t, b = f.get('raidTime') or 0, who(f)
        nxt, crossed, refused = None, None, 0
        for e in events[i + 1:]:
            et, tt = e.get('eventType'), e.get('raidTime') or 0
            if tt > t + 30:
                break
            if who(e) != b:
                continue
            p = e.get('payload') or {}
            if et == 'v2.trail.decision' and nxt is None and p.get('reason') != 'leaderAway':
                nxt = '%s %s%s' % (p.get('action'), p.get('reason'), (' (' + str(p.get('refused')) + ')') if p.get('refused') else '')
            if et == 'v2.trail.decision' and p.get('refused') == 'stagingUnreachable':
                refused += 1
            if et == 'v2.trail.result' and crossed is None and p.get('outcome') == 'crossed' and (p.get('episode') or 0) > 0:
                crossed = (p.get('episode'), round(tt - t, 1))
        rows.append((t, b, (f.get('payload') or {}).get('reason'), nxt, crossed, refused))
    w('')
    w('## RC194 Chain heads out of reach, lanes that failed before an owed step')
    if rc >= 194:
        w('- Chain heads that gave way to the owed step (head staging out of reach): %d' % len(gave))
        for e in gave[:6]:
            p = e.get('payload') or {}
            w('  - %.1f s %s: head #%s %s -> #%s %s (edge %s, crouch %s, last crossed #%s)' % (
                e.get('raidTime') or 0, who(e), p.get('head'), p.get('headKind'), p.get('episode'), p.get('kind'), p.get('edgeId'), p.get('crouch'), p.get('lastCrossed')))
    w('- Trail lanes failed or given up: %d' % len(rows))
    for t, b, why, nxt, crossed, refused in rows[:8]:
        w('  - %.1f s %s (%s): next %s; next step crossed %s; head/step refused unreachable %d' % (
            t, b, why, nxt or '-', ('#%s after %.1f s' % crossed) if crossed else 'none within 30 s', refused))
    out['rc194'] = {'headsGaveWay': len(gave), 'lanesFailed': len(rows), 'lanesThenCrossed': sum(1 for r in rows if r[4])}
    w('')


def rc193_section(events, w, out):
    """RC193 (raid 20261125-150550): (a) a Drop and a lane back hold the player's crouch (the follower's run-in under a low
    ceiling stood up and fell short); (b) a short step the plain NavMesh does not join is followed, not retired "inPlace" /
    "noRise" (v2.trail.futileKept; the followers stayed in a small pit); (c) a Climb lower than every Climb template is
    compared as the lowest one (the rescue refused a feasible 0.36 m step "scoreLow"). Only for a build of RC193 or later."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    if not m or int(m.group(1)) < 193:
        return
    kept = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.trail.futileKept']
    futile = collections.Counter((e.get('payload') or {}).get('reason') for e in events if e.get('eventType') == 'v2.trail.futile')
    edges = {}
    for e in events:
        if e.get('eventType') == 'v2.trail.edge':
            p = e.get('payload') or {}
            edges[p.get('edgeId')] = p
    crouch_drops = [p for p in edges.values() if p.get('crouch') and p.get('cls') == 'Drop']
    holds = collections.Counter()
    for e in events:
        if e.get('eventType') == 'v2.agent.pose' and (e.get('payload') or {}).get('phase') == 'hold':
            holds[(e.get('payload') or {}).get('kind')] += 1
    drops = collections.Counter()
    for e in events:
        if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('cls') == 'Drop':
            p = e.get('payload') or {}
            drops[('crouched ' if p.get('posture') else '') + str(p.get('outcome'))] += 1
    low = []
    for e in events:
        if e.get('eventType') == 'v2.rescue' and (e.get('payload') or {}).get('phase') == 'plan':
            p = e.get('payload') or {}
            h = (p.get('measure') or {}).get('height')
            if p.get('strategy') == 'Climb' and isinstance(h, (int, float)) and h < 0.7:
                low.append(p)
    summ = {}
    for e in events:
        if e.get('eventType') == 'v2.trail.summary':
            summ = e.get('payload') or summ
    w('')
    w('## RC193 Crouched Drops and lanes, short steps out, low steps rescued')
    w('- Short steps kept (the plain NavMesh does not join their ends): %d; still retired: %s' % (
        len(kept), ', '.join('%s %d' % kv for kv in futile.most_common()) or 'none'))
    for p in kept[:6]:
        w('  - #%s %s %.2f m along, %+.2f m up (plain %s, straight %s)' % (p.get('episode'), p.get('kind'), p.get('span') or 0, p.get('rise') or 0, p.get('plain'), p.get('straight')))
    w('- Temporary Drops built crouched: %d; posture holds by kind: %s' % (len(crouch_drops), ', '.join('%s %d' % kv for kv in holds.most_common()) or 'none'))
    w('- Drop results: %s' % (', '.join('%s %d' % kv for kv in drops.most_common()) or 'none'))
    w('- Climb rescues of steps under 0.7 m: %d planned ok, %d refused (%s)' % (
        sum(1 for p in low if p.get('ok')), sum(1 for p in low if not p.get('ok')),
        ', '.join('%s %d' % kv for kv in collections.Counter(p.get('refused') for p in low if not p.get('ok')).most_common()) or '-'))
    if summ:
        w('- v2.trail.summary: futileKept %s, crouchDrops %s, crouchLanes %s, standingDropsPassed %s' % (
            summ.get('futileKept'), summ.get('crouchDrops'), summ.get('crouchLanes'), summ.get('standingDropsPassed')))
    out['rc193'] = {'futileKept': len(kept), 'futile': dict(futile), 'crouchDrops': len(crouch_drops), 'holds': dict(holds),
                    'dropResults': dict(drops), 'lowClimbRescues': len(low), 'lowClimbRescuesOk': sum(1 for p in low if p.get('ok'))}
    w('')


def rc192_section(events, w, out):
    """RC192 (raid 20261125-132612): a crossing of one of Core v2's published Walk links is 0.7 s on the ground; the time
    in the air (a hop over a threshold, up to 1 s) is no longer counted, so a run with a hop through a small passage is
    registered the first time (v2.capture.episode rule "knownAirborne"). The legacy core is deleted. Only for a build of
    RC192 or later."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    if not m or int(m.group(1)) < 192:
        return
    eps = [p for p in ((e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.capture.episode') if p.get('known')]
    air = [p for p in eps if p.get('rule') == 'knownAirborne']
    short = [p for p in eps if p.get('rule') == 'knownShort']
    w('')
    w('## RC192 Known crossings with a hop')
    w('- Crossings of published links registered: %d (with a hop on the way, knownAirborne: %d; short, knownShort: %d)' % (len(eps), len(air), len(short)))
    for p in air[:6]:
        w('  - #%s %s %s %.2f s %s' % (p.get('known'), p.get('knownWay'), p.get('kind'), p.get('seconds') or 0, p.get('mode')))
    out['rc192'] = {'known': len(eps), 'knownAirborne': len(air), 'knownShort': len(short)}
    w('')


def rc191_section(events, w, out):
    """RC191 (docs/CoreV2-LegacyRetirement_zh-TW.md section 4): the legacy core no longer runs. Every PIT follower is
    Core v2's (options pitFollowersCoreIs "only"), the raid log is Core v2's own and no legacy event is written (target 0);
    the black box (followerSnapshot, playerBreadcrumb) goes on, and the pieces that moved out of the legacy core report in
    v2.agent.summary rc191: the crowd guard on PIT's own writes, the PIT Follow hook of the moving-leader chase and the
    snapshots. Only for a build of RC191 or later."""
    header = out.get('header') or {}
    m = re.search(r'RC(\d+)', str((header.get('botTraversal') or {}).get('marker') or ''))
    if not m or int(m.group(1)) < 191:
        return
    opts = header.get('options') or {}
    legacy = collections.Counter(e.get('eventType') for e in events if LEGACY_EVENT_RE.match(str(e.get('eventType') or '')))
    snaps = sum(1 for e in events if e.get('eventType') == 'followerSnapshot')
    crumbs = sum(1 for e in events if e.get('eventType') == 'playerBreadcrumb')
    summ = {}
    for e in events:
        if e.get('eventType') == 'v2.agent.summary':
            summ = (e.get('payload') or {}).get('rc191') or summ
    w('')
    w('## RC191 The legacy core retired')
    w('- PIT followers core: %s (target only)' % opts.get('pitFollowersCoreIs'))
    w('- Legacy events in the log (target 0): %d%s' % (sum(legacy.values()),
      ' - **' + ', '.join('%s %d' % kv for kv in legacy.most_common(6)) + '**' if legacy else ''))
    w('- Black box: followerSnapshot %d, playerBreadcrumb %d%s' % (snaps, crumbs, ' (snapshot errors %s)' % summ.get('snapshotErrors') if summ.get('snapshotErrors') else ''))
    if summ:
        w('- Crowd guard: %s targets; PIT GoToPoint refused %s, PIT Follow ways %s (refused %s)' % (
            summ.get('crowdTargets'), summ.get('goToPointRefused'), summ.get('pitFollowWays'), summ.get('pitFollowWaysRefused')))
        w('- PIT Follow hook: %s; calls %s, moving-leader applied %s, errors %s' % (
            'active' if summ.get('followHook') else '**not active**', summ.get('followCalls'), summ.get('followApplied'), summ.get('followErrors')))
    else:
        w('- No v2.agent.summary rc191 in the log')
    out['rc191'] = {'coreIs': opts.get('pitFollowersCoreIs'), 'legacyEvents': sum(legacy.values()), 'snapshots': snaps, 'breadcrumbs': crumbs,
                    'followHook': summ.get('followHook'), 'crowdTargets': summ.get('crowdTargets')}
    w('')


def rc190_section(events, w, out):
    """RC190 (raid 20261125-103438): a short demonstration in the middle of the rugged slope was registered at a longer
    published WalkThrough's ends (RC189 knownShort, by the radii of a walk past the exit); the player's next step began
    1.85 m back up the slope and the followers turned 381 - 438 degrees. Any step registered past where the player was shows
    here: the next step of the same chain starts behind the step's end, along the step's own way (target 0). The same
    crossing registered twice (both ends within 1 m: an own walk and the known link right after it) is left out - the
    followers skip the second one where they landed (v2.trail.landedAhead)."""
    eps = [(e.get('raidTime'), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.capture.episode']
    if not eps:
        return
    by_chain = {}
    for t, p in eps:
        if p.get('chain') is None or not p.get('start') or not p.get('end'):
            continue
        by_chain.setdefault(p.get('chain'), []).append((t, p))
    back = []
    dup = 0
    for chain, steps in by_chain.items():
        steps.sort(key=lambda x: (x[1].get('startSeq') or 0, x[0]))
        for (t0, a), (t1, b) in zip(steps, steps[1:]):
            sx, sz, ex, ez = a['start'][0], a['start'][2], a['end'][0], a['end'][2]
            span = ((ex - sx) ** 2 + (ez - sz) ** 2) ** 0.5
            if span < 0.35:
                continue
            ux, uz = (ex - sx) / span, (ez - sz) / span
            behind = -((b['start'][0] - ex) * ux + (b['start'][2] - ez) * uz)
            same = (((a['start'][0] - b['start'][0]) ** 2 + (a['start'][2] - b['start'][2]) ** 2) ** 0.5 <= 1.0 and
                    ((a['end'][0] - b['end'][0]) ** 2 + (a['end'][2] - b['end'][2]) ** 2) ** 0.5 <= 1.0)
            if same:
                dup += 1
            elif behind > 0.5:
                back.append((t1, a, b, behind))
    w('')
    w('## RC190 Chain steps that start behind the step before')
    w('- Steps whose next step (same chain) starts over 0.5 m behind their end, along their way (target 0): %d' % len(back))
    for t, a, b, behind in back[:8]:
        w('  - %.1f s episode %s %s (%s%s) end %s -> episode %s %s start %s: %.2f m behind' % (
            t or 0, a.get('episode'), a.get('kind'), a.get('rule') or 'own', ' #%s %s' % (a.get('known'), a.get('knownWay')) if a.get('known') else '',
            a.get('end'), b.get('episode'), b.get('kind'), b.get('start'), behind))
    w('- The same crossing registered twice in a row (left out above): %d' % dup)
    out['rc190'] = {'backStarts': len(back), 'sameTwice': dup, 'knownShort': sum(1 for _, p in eps if p.get('rule') == 'knownShort')}
    w('')


def rc189_section(events, w, out):
    """RC189 (raid 20261124-222449): a short demonstration at a published WalkThrough is that link's crossing
    (v2.capture.episode rule "knownShort"), and each legacy-only parity record says why Core v2 has none (verdict
    notNeeded / duplicate / nearOwn / gap). The legacy core is removed (RC190) only after raids with no gap and no
    fallback report. A log before RC189 has no verdict: those records are listed as "unjudged"."""
    eps = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.capture.episode']
    par = [(e.get('raidTime'), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.capture.parity']
    if not (eps or par):
        return
    short = [p for p in eps if p.get('rule') == 'knownShort']
    only = [(t, p) for t, p in par if p.get('outcome') == 'legacyOnly']
    verdicts = {}
    for _, p in only:
        v = p.get('verdict') or 'unjudged'
        verdicts[v] = verdicts.get(v, 0) + 1
    gaps = [(t, p) for t, p in only if p.get('verdict') == 'gap']
    w('')
    w('## RC189 Short known crossings, legacy-only verdicts (the legacy removal gate)')
    w('- Short demonstrations registered as a published WalkThrough\'s crossing: %d' % len(short))
    for p in short[:6]:
        w('  - episode %s: link #%s %s, start %s end %s' % (p.get('episode'), p.get('known'), p.get('knownWay'), p.get('start'), p.get('end')))
    w('- Legacy-only records %d by verdict: %s' % (len(only), verdicts or 'none'))
    for t, p in only[:14]:
        w('  - %.1f s legacy #%s %s: %s (Core v2 link #%s %s, near own %s)' % (t or 0, p.get('legacyEdge'), p.get('legacyKind'), p.get('verdict') or 'unjudged',
                                                                          p.get('link'), p.get('linkReason'), p.get('nearOwn')))
    w('- **Gaps (legacy-only records with no reason Core v2 can do without them; the RC190 removal wants 0): %d**' % len(gaps))
    out['rc189'] = {'knownShort': len(short), 'legacyOnly': len(only), 'verdicts': verdicts, 'legacyGaps': len(gaps)}
    w('')


def rc188_section(events, w, out):
    """RC188 (raid 20261124-211634): "learn what the player demonstrated; avoid only failed or needless demonstrations".
    The recorder's refusals grouped by meaning (a "sizeWindow" refusal - the legacy "implausible" - must not appear any
    more); the demonstrations kept that the old windows refused (v2.capture.episode "rule": smallDrop / shortWalk /
    longDrop, a drop over 3.25 m on, a jump over 5.5 m on); and the same-way stand-ins (v2.trail.sameWay) - a leg chain
    (#700001+) standing in for one leg sent the followers back to its first leg (the pipe)."""
    summary = None
    for e in events:
        if e.get('eventType') == 'v2.demo.summary':
            cap = (e.get('payload') or {}).get('capture') or {}
            if cap.get('points'):
                summary = cap
    eps = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.capture.episode']
    stand = [(e.get('raidTime'), (e.get('bot') or {}).get('nickname'), e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.trail.sameWay']
    if not (summary or eps or stand):
        return

    def planar(p):
        s, t = p.get('start'), p.get('end')
        if not (isinstance(s, list) and isinstance(t, list) and len(s) == 3 and len(t) == 3):
            return None
        return ((s[0] - t[0]) ** 2 + (s[2] - t[2]) ** 2) ** 0.5

    groups = {}
    for k, n in ((summary or {}).get('rejected') or {}).items():
        g = rc188_group(k.split(':', 1)[1] if ':' in k else k)
        groups.setdefault(g, {})[k] = n
    rules = {}
    for p in eps:
        if p.get('rule'):
            rules[p['rule']] = rules.get(p['rule'], 0) + 1
    far_drops = [p for p in eps if p.get('kind') == 'DropDown' and (planar(p) or 0) > 3.25]
    far_jumps = [p for p in eps if p.get('kind') == 'Jump' and (planar(p) or 0) > 5.5]
    chains = [s for s in stand if 700000 <= (s[2].get('edgeId') or 0) < 900000]
    size = sum(((groups.get('sizeWindow') or {}).values()))
    w('')
    w('## RC188 What the player finished is learned')
    w('- Refusals by meaning: ' + ('; '.join('%s %d %s' % (g, sum(d.values()), d) for g, d in sorted(groups.items())) if groups else 'none'))
    w('- Size-window refusals (the legacy "implausible", gone in RC188): %d' % size)
    w('- Kept past the old windows: %s; drops over 3.25 m on %d; jumps over 5.5 m on %d' % (rules or 'none', len(far_drops), len(far_jumps)))
    for p in [p for p in eps if p.get('rule')][:8]:
        w('  - episode %s %s (%s): start %s end %s' % (p.get('episode'), p.get('kind'), p.get('rule'), p.get('start'), p.get('end')))
    w('- Same-way stand-ins %d; by a leg chain (sends a follower back to its first leg, expected 0 from RC188) %d' % (len(stand), len(chains)))
    for t, bot, p in chains[:6]:
        w('  - %.1f s %s: episode %s %s stood in by #%s (%s), entry %s m away' % (t or 0, bot, p.get('episode'), p.get('kind'), p.get('edgeId'), p.get('cls'), p.get('entryGap')))
    out['rc188'] = {'refusals': {g: sum(d.values()) for g, d in groups.items()}, 'sizeRefusals': size, 'kept': rules,
                    'farDrops': len(far_drops), 'farJumps': len(far_jumps), 'standIns': len(stand), 'standInsBehind': len(chains)}
    w('')


def rc187_section(events, w, out):
    """RC187 (raid 20261124-181020, the ledge beside the bridge): a landing just short of a drop (0.08 - 0.55 m) at one of
    Core v2's DropDown links is a crossing of it (v2.capture.episode kind DropDown with "known"), and a drop of up to 3.5 m is
    a drop (it was refused above 3 m as "implausible", so the followers had nothing owed there and walked round)."""
    drops = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.capture.episode' and (e.get('payload') or {}).get('kind') == 'DropDown']
    known = [p for p in drops if p.get('known')]

    def height(p):
        s, t = p.get('start'), p.get('end')
        return s[1] - t[1] if isinstance(s, list) and isinstance(t, list) and len(s) == 3 and len(t) == 3 else None
    high = [p for p in drops if (height(p) or 0) > 3.0]
    refused = []
    for e in events:
        p = e.get('payload') or {}
        if e.get('eventType') == 'v2.capture.rejected' and p.get('kind') == 'DropDown' and p.get('reason') == 'implausible':
            h = height(p)
            if h is not None and h > 3.0:
                refused.append(round(h, 2))
    if not (drops or refused):
        return
    w('')
    w('## RC187 Known drop links, drops of 3 - 3.5 m')
    w('- DropDowns registered %d; crossings of a known drop link (a landing 0.08 - 0.55 m lower) %d; drops over 3 m kept %d' % (len(drops), len(known), len(high)))
    for p in known[:6]:
        w('  - episode %s: link #%s, start %s end %s' % (p.get('episode'), p.get('known'), p.get('start'), p.get('end')))
    for p in high[:6]:
        w('  - episode %s: %.2f m, start %s end %s' % (p.get('episode'), height(p), p.get('start'), p.get('end')))
    w('- Drops refused over 3 m: %d%s' % (len(refused), (' (' + ', '.join('%.2f m' % h for h in refused[:8]) + ')') if refused else ''))
    out['rc187'] = {'drops': len(drops), 'knownDrops': len(known), 'highDrops': len(high), 'refusedHigh': len(refused)}
    w('')


def rc186_section(events, w, out):
    """RC186 (raid 20261124-163528): the small door - Core v2's recorder registers each crossing of one of its own published
    WalkThrough links, either way (v2.capture.episode "known" / "knownWay"), as the legacy learner's known WalkThrough route
    facts did; without them the followers detoured (v2.trail.onMeshDetour). The double plank - a chain head (v2.trail.cross
    "headOf") is only a step the player stayed at until the owed one began; the breadcrumbs between them are listed."""
    eps = {}
    known = []
    for e in events:
        if e.get('eventType') != 'v2.capture.episode':
            continue
        p = e.get('payload') or {}
        eps[p.get('episode')] = p
        if p.get('known'):
            known.append(p)
    heads = [(e.get('payload') or {}) for e in events if e.get('eventType') == 'v2.trail.cross' and (e.get('payload') or {}).get('headOf')]
    det = [e for e in events if e.get('eventType') == 'v2.trail.onMeshDetour']
    summ = next(((e.get('payload') or {}).get('capture') for e in reversed(events)
                 if e.get('eventType') == 'v2.demo.summary' and isinstance((e.get('payload') or {}).get('capture'), dict)), None)
    if not (known or heads or det or (summ and 'known' in summ)):
        return
    w('')
    w('## RC186 Known Walk links crossed by the player, chain heads')
    ways = collections.Counter(str(p.get('knownWay')) for p in known)
    w('- Crossings of Core v2\'s published Walk links registered: %d (forward %d, reverse %d); raid end %s' % (
        len(known), ways.get('forward', 0), ways.get('reverse', 0), summ.get('known') if summ else None))
    for p in known[:6]:
        w('  - episode %s: %s link #%s %s, start %s end %s' % (p.get('episode'), p.get('kind'), p.get('known'), p.get('knownWay'), p.get('start'), p.get('end')))
    w('- Followers detouring past a trail step on the NavMesh (v2.trail.onMeshDetour): %d' % len(det))
    gaps = []
    for p in heads:
        own, head = eps.get(p.get('headOf')), eps.get(p.get('episode'))
        gap = own.get('startSeq') - head.get('endSeq') if own and head and own.get('startSeq') is not None and head.get('endSeq') is not None else None
        gaps.append((p.get('episode'), p.get('headOf'), gap))
    w('- Crossings started from a chain head: %d%s' % (len(heads), (' - ' + ', '.join(
        'ep%s for ep%s (%s breadcrumbs between)' % g for g in gaps[:6])) if gaps else ''))
    out['rc186'] = {'knownCrossings': len(known), 'knownWays': dict(ways), 'onMeshDetours': len(det),
                    'chainHeads': [{'episode': a, 'headOf': b, 'between': c} for a, b, c in gaps]}
    w('')


def rc185_section(events, w, out):
    """RC185 (retirement items 12 "capture" and 13 B): Core v2 records the player itself (LeaderRecorder through LeaderCapture).
    v2.capture.source says who the raid read (F12 "13"); v2.capture.episode each demonstration Core v2 registered,
    v2.capture.settle its settled exit, v2.capture.rejected what it refused (implausible, the NavMesh walks it, the intake
    gate); v2.capture.parity compares it with the legacy learner while that is there (matched / coreOnly / legacyOnly).
    v2.demo.summary "capture" counts them at the raid end."""
    src = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.capture.source']
    eps = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.capture.episode']
    settles = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.capture.settle']
    rej = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.capture.rejected']
    par = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.capture.parity']
    summ = next(((e.get('payload') or {}).get('capture') for e in reversed(events)
                 if e.get('eventType') == 'v2.demo.summary' and isinstance((e.get('payload') or {}).get('capture'), dict)), None)
    legacy_eps = [e for e in events if e.get('eventType') == 'playerTraversalEpisodeRegistered']
    if not (src or eps or par or summ):
        if legacy_eps:
            w('')
            w('## RC185 Demonstration capture')
            w('- No v2.capture events: a build before RC185 (the legacy learner recorded %d demonstrations)' % len(legacy_eps))
        return
    w('')
    w('## RC185 Demonstration capture (Core v2\'s own recorder)')
    s = src[-1] if src else {}
    w('- Source: `%s` (F12 "13" `%s`), legacy learner present: %s' % (s.get('source'), s.get('setting'), s.get('legacyLearner')))
    kinds = collections.Counter(str(p.get('kind')) for p in eps)
    w('- Demonstrations registered by Core v2: %d (%s); legacy learner: %d' % (
        len(eps), ', '.join('%s %d' % kv for kv in kinds.most_common()) or 'none', len(legacy_eps)))
    settled = sum(1 for p in eps if p.get('settledEnd')) + sum(1 for p in settles if p.get('settled'))
    disabled = sum(1 for p in settles if p.get('disabled')) + sum(1 for p in eps if p.get('disabled') and not p.get('settling'))
    w('- Settled exits %d; unsettled %d; disabled (a drop off a top off the NavMesh, a Jump up that never settled) %d; with EFT vault parameters %d' % (
        settled, sum(1 for p in settles if not p.get('settled')), disabled, sum(1 for p in eps if p.get('native'))))
    rc = collections.Counter('%s:%s' % (p.get('kind'), p.get('reason')) for p in rej)
    w('- Refused: %s' % (', '.join('%s %d' % kv for kv in rc.most_common(8)) or 'none'))
    po = collections.Counter(str(p.get('outcome')) for p in par)
    backfill = max([int(p.get('legacyBackfill') or 0) for p in par] or [0])   # RC186: not counted, no line of its own
    w('- Parity with the legacy learner: matched %d, Core v2 only %d, legacy only %d, covered %d (RC186), legacy follower backfill %d (RC186, not a demonstration)%s' % (
        po.get('matched', 0), po.get('coreOnly', 0), po.get('legacyOnly', 0), po.get('covered', 0), backfill,
        '' if par or not s.get('legacyLearner') else ' (no parity lines yet)'))
    for p in [p for p in par if p.get('outcome') not in ('matched', 'covered')][:8]:
        w('  - %s: %s%s start %s end %s' % (p.get('outcome'), p.get('kind') or p.get('legacyKind'),
                                          ' (legacy #%s)' % p.get('legacyEdge') if p.get('legacyEdge') else '', p.get('start'), p.get('end')))
    if summ:
        w('- Raid-end capture: points %s, episodes %s, holds %s, rejected %s, chained %s, teleports %s, errors %s' % (
            summ.get('points'), summ.get('episodes'), summ.get('holds'), summ.get('rejected'), summ.get('chained'), summ.get('teleports'), summ.get('errors')))
    out['rc185'] = {'source': s.get('source'), 'episodes': dict(kinds), 'legacyEpisodes': len(legacy_eps), 'settled': settled,
                    'refused': dict(rc), 'parity': dict(po), 'summary': summ}
    w('')


def rc184_section(events, w, out):
    """RC184: why a demonstration was held (v2.demo.live hold: audit / disproof / disabled) - raid 20261124-130754: every drop
    off a box top was "held" because the legacy learner disabled it (its top off the NavMesh), so no live leg chain; a disabled
    record is now a leg only (legOnly). The raid's own v2.demo.summary written before the file closes (diagnosticsStopping).
    Retirement item 13 A / C: Core v2's own yield readiness (v2.agent.summary rc184) and PIT contract (adapter.status)."""
    live = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.demo.live']
    summs = [e.get('payload') or {} for e in events if e.get('eventType') == 'v2.demo.summary']
    agent = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.agent.summary' and (e.get('payload') or {}).get('rc184')), None)
    adapters = [e.get('payload') or {} for e in events if e.get('eventType') == 'adapter.status']
    pit = None
    for a in adapters:
        for row in (a.get('adapters') or a.get('rows') or []):
            if isinstance(row, dict) and str(row.get('name', '')).startswith('PIT'):
                pit = row
    if not (live or summs or agent or pit):
        return
    w('')
    w('## RC184 Held demonstrations, the raid-end summary, Core v2 yield and PIT contract')
    holds = collections.Counter(str(pl.get('hold')) for pl in live if pl.get('hold'))
    leg_only = [pl for pl in live if pl.get('outcome') == 'legOnly' or pl.get('hold') == 'disabled']
    w('- Holds on read demonstrations: %s; read as legs only (the learner disabled them): %d' % (dict(holds) or 'none', len(leg_only)))
    old_held = [pl for pl in live if pl.get('outcome') == 'held' and 'hold' not in pl]
    if old_held:
        w('  - %d "held" without a reason: a build before RC184 (a disabled drop never became a leg)' % len(old_held))
    reasons = [str(sm.get('reason')) for sm in summs]
    final = [r for r in reasons if r.startswith('diagnosticsStopping')]
    w('- v2.demo.summary: %d (%s)%s' % (len(summs), ', '.join(reasons) or 'none',
        '' if final or not live else ' - **no raid-end summary in this file (build before RC184): the analyzer reads the raid start\'s zeros**'))
    if agent:
        r = agent.get('rc184') or {}
        w('- Yield readiness: Core v2 answered %s, the legacy core asked %s (only its own followers); PIT contract `%s`, F4 regroups %s' % (
            r.get('yieldOwn'), r.get('yieldLegacyAsked'), r.get('pitContract'), r.get('pitF4')))
    if pit:
        w('- PIT adapter: status `%s`, version %s, contract `%s`, manual regroup %s' % (pit.get('status'), pit.get('standaloneVersion'), pit.get('contract'), pit.get('manualRegroup')))
    out['rc184'] = {'holds': dict(holds), 'legOnly': len(leg_only), 'summaries': reasons, 'finalSummary': bool(final),
                    'yield': (agent or {}).get('rc184'), 'pitManualRegroup': (pit or {}).get('manualRegroup')}
    w('')


def rc183_section(events, w, out):
    """RC183: demonstrations of a climb onto a top off the NavMesh and the drop down from it published at once as one
    leg-chain link (v2.demo.live with chain / legs, v2.demo.summary chains / legsKept) - raid 20261124-114345: the build in
    the game was RC181 (no live demonstrations), and the legacy learning store was full (capabilityLearningCapacityDeferred,
    294 records over the soft limit 256), so the demonstrations never reached Data/Learning."""
    episodes = [e for e in events if e.get('eventType') == 'playerTraversalEpisodeRegistered']
    deferred = [e.get('payload') or {} for e in events if e.get('eventType') == 'capabilityLearningCapacityDeferred']
    live = [e for e in events if e.get('eventType') == 'v2.demo.live']
    chains = [e for e in live if (e.get('payload') or {}).get('chain')]
    summ = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.demo.summary'), None)
    header = next(((e.get('payload') or {}) for e in events if e.get('eventType') == 'session.header'), {})
    release = str((header.get('botTraversal') or {}).get('marker') or '')
    if not (episodes or deferred or chains):
        return
    w('')
    w('## RC183 Demonstrations: live leg chains, the legacy store')
    m = re.search(r'RC(\d+)', release)
    old_build = bool(m) and int(m.group(1)) < 182
    w('- Demonstrations registered %d; read by Core v2 live %d%s' % (
        len(episodes), len(live), ' - **this build (%s) has no live demonstrations (RC182+): install the newer DLL**' % release if old_build and episodes else ''))
    full = [p for p in deferred if p.get('persistentLearningChanged') is False]
    if full:
        last = full[-1]
        w('- **Legacy learning store full**: %d capacity refusals (records %s, soft limit %s, %s) - new demonstrations are not saved to Data/Learning; Core v2 keeps them in its candidates (RC182+)' % (
            len(full), last.get('edges'), last.get('softLimit'), last.get('reason')))
    else:
        w('- Legacy learning store: no capacity refusal')
    for e in chains[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s chain %s legs %s: %s%s%s' % (e.get('raidTime', 0), pl.get('chain'), pl.get('legs'), pl.get('outcome'),
            (' #%s' % pl.get('edgeId')) if pl.get('edgeId') is not None else '', ' (trial)' if pl.get('trial') else ''))
    lv = (summ or {}).get('live') or {}
    w('- Live leg chains: %d logged; summary chains %s, legs kept %s' % (len(chains), lv.get('chains'), lv.get('legsKept')))
    out['rc183'] = {'episodes': len(episodes), 'liveRead': len(live), 'oldBuild': old_build, 'legacyStoreFull': len(full),
                    'chains': len(chains), 'chainsPublished': sum(1 for e in chains if (e.get('payload') or {}).get('outcome') == 'published'),
                    'summaryChains': lv.get('chains')}
    w('')


def rc182_section(events, w, out):
    """RC182: the player's demonstrations published in the raid they were made in (v2.demo.live per demonstration:
    published / alreadyPublished / why not; v2.demo.summary at the end) and kept in Core v2's own candidate store
    (outcome demonstrated) - the user, 2026-11-24: a Vault shown in raid 20261124-101708 reached the general bots only
    at the next raid's import. Live demonstration links are numbered 800001 and up; their crossings are v2.trial."""
    live = [e for e in events if e.get('eventType') == 'v2.demo.live']
    summ = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.demo.summary'), None)
    if not live and summ is None:
        return
    w('')
    w('## RC182 Demonstrations published in the same raid')
    outcomes = {}
    for e in live:
        o = (e.get('payload') or {}).get('outcome')
        outcomes[o] = outcomes.get(o, 0) + 1
    ids = set()
    for e in live:
        pl = e.get('payload') or {}
        if pl.get('outcome') == 'published' and pl.get('edgeId') is not None:
            ids.add(pl.get('edgeId'))
    w('- Demonstrations read %d: %s' % (len(live), outcomes))
    for e in live[:12]:
        pl = e.get('payload') or {}
        w('  - %.1f s episode %s %s: %s%s%s, stored %s, key %s' % (
            e.get('raidTime', 0), pl.get('episode'), pl.get('kind'), pl.get('outcome'),
            (' #%s' % pl.get('edgeId')) if pl.get('edgeId') is not None else '', ' (trial)' if pl.get('trial') else '',
            pl.get('stored'), pl.get('key')))
    crossed = [e for e in events if e.get('eventType') == 'v2.trial' and (e.get('payload') or {}).get('edgeId') in ids]
    co = {}
    for e in crossed:
        o = (e.get('payload') or {}).get('outcome')
        co[o] = co.get(o, 0) + 1
    gen = sum(1 for e in crossed if (e.get('payload') or {}).get('general'))
    w('- Crossings of this raid\'s demonstration links: %d %s (general bots %d)' % (len(crossed), co, gen))
    if summ is not None:
        lv = summ.get('live') or {}
        cand = summ.get('candidates') or {}
        w('- Summary: read %s, published %s (trial %s), already published %s, stored %s, not published %s; reasons %s' % (
            lv.get('read'), lv.get('published'), lv.get('trials'), lv.get('alreadyPublished'), lv.get('stored'),
            lv.get('notPublished'), lv.get('reasons')))
        w('- Candidate store: demonstrations %s (%s)' % (cand.get('demonstrations'), cand))
    else:
        w('- Summary: none (the raid did not end through Core v2 shutdown)')
    out['rc182'] = {'read': len(live), 'outcomes': outcomes, 'publishedIds': sorted(ids), 'crossings': len(crossed),
                    'crossingOutcomes': co, 'generalCrossings': gen,
                    'summary': (summ or {}).get('live'), 'demonstrations': ((summ or {}).get('candidates') or {}).get('demonstrations')}
    w('')


def rc181_section(events, w, out):
    """RC181: the raid starts once the game has started and Core v2 validates on a settled NavMesh (v2.navmesh phase
    settle: fingerprint read again every 3 s), an own-AI refusal keeps the owed step for up to 20 s (v2.pit.ownAiWait
    start / end, v2.pit.summary ownAiWaits) and trial links (link.publish trial, v2.trial, link.revoke scope one) -
    raid 20261123-225612: 0 of 82 links published on a NavMesh not whole yet (241735 vertices against 280753), Chris
    given up on the owed step after two own-AI refusals in 0.03 s (233 m plain way against 46 m)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    nav = [e.get('payload') or {} for e in ev('v2.navmesh')]
    settle = [p for p in nav if p.get('phase') == 'settle']
    pub = [e.get('payload') or {} for e in ev('link.publish')]
    trials = ev('v2.trial')
    waits = ev('v2.pit.ownAiWait')
    revokes = [e.get('payload') or {} for e in ev('link.revoke') if (e.get('payload') or {}).get('scope') == 'one']
    pit_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.pit.summary'), {})
    if not (settle or trials or waits or any('trial' in p for p in pub) or 'ownAiWaits' in pit_sum):
        return
    w('')
    w('## RC181 Game-started raid, settled NavMesh, own-AI waits, trial links')
    if settle:
        last = settle[-1]
        w('- NavMesh settle: %d reads, last verdict %s at %s s (fingerprint %s, before %s), changed against the stored one %s' % (
            len(settle), last.get('verdict'), last.get('sinceRaidStart'), last.get('fingerprint'), last.get('before'), last.get('changed')))
        for p in settle[:4]:
            w('  - %s s: %s -> %s same %s verdict %s%s' % (p.get('sinceRaidStart'), p.get('before'), p.get('fingerprint'), p.get('same'),
                p.get('verdict'), (' error ' + str(p.get('error'))) if p.get('error') else ''))
        if last.get('verdict') == 'timeout':
            w('  - **the NavMesh still changed after 30 s: validated as it was**')
    else:
        w('- NavMesh settle: none logged (RC180 or older build, or Core v2 did not reach validation)')
    if pub:
        p = pub[-1]
        fails = p.get('failures') or {}
        tr = p.get('trial') or {}
        w('- Links published %s; self-check failures %s; trial links published %s (ledger keys %s)' % (
            p.get('published'), fails.get('selfCheckFailed', 0), tr.get('published'), tr.get('ledgerKeys')))
        if p.get('published') == 0 and fails.get('selfCheckFailed', 0) > 0:
            w('  - **no link published: every link failed the self-check (NavMesh not whole at validation?)**')
    outcomes = {}
    for e in trials:
        o = (e.get('payload') or {}).get('outcome')
        outcomes[o] = outcomes.get(o, 0) + 1
    withdrawn = sum(1 for e in trials if (e.get('payload') or {}).get('withdrawn'))
    by_general = sum(1 for e in trials if (e.get('payload') or {}).get('general'))
    w('- Trial crossings: %d %s (general bots %d, followers %d); withdrawn %d (link.revoke one %d)' % (
        len(trials), outcomes, by_general, len(trials) - by_general, withdrawn, len(revokes)))
    for e in trials[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s %s, proofs before %s of %s, failures before %s%s' % (
            e.get('raidTime', 0), (e.get('bot') or {}).get('nickname'), pl.get('edgeId'), pl.get('kind'), pl.get('outcome'),
            pl.get('proofsBefore'), pl.get('minimum'), pl.get('failuresBefore'), ' (withdrawn)' if pl.get('withdrawn') else ''))
    starts = [e for e in waits if (e.get('payload') or {}).get('phase') == 'start']
    ends = [e for e in waits if (e.get('payload') or {}).get('phase') == 'end']
    how = {}
    for e in ends:
        h = str((e.get('payload') or {}).get('how') or '').split(':')[0]
        how[h] = how.get(h, 0) + 1
    logics = {}
    for e in starts:
        l = (e.get('payload') or {}).get('logic')
        logics[l] = logics.get(l, 0) + 1
    w('- Own-AI waits on an owed step: %d started (summary %s), ended %s; own logics %s' % (len(starts), pit_sum.get('ownAiWaits'), how, logics))
    for e in ends[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s: #%s %s after %s s' % (e.get('raidTime', 0), (e.get('bot') or {}).get('nickname'), pl.get('edgeId'), pl.get('how'), pl.get('seconds')))
    out['rc181'] = {'settleReads': len(settle), 'settleVerdict': settle[-1].get('verdict') if settle else None,
                    'published': pub[-1].get('published') if pub else None,
                    'selfCheckFailed': ((pub[-1].get('failures') or {}).get('selfCheckFailed', 0)) if pub else None,
                    'trialPublished': ((pub[-1].get('trial') or {}).get('published')) if pub else None,
                    'trialCrossings': len(trials), 'trialOutcomes': outcomes, 'trialWithdrawn': withdrawn,
                    'ownAiWaits': len(starts), 'ownAiWaitEnds': how}
    w('')


def rc180_section(events, w, out):
    """RC180: PIT Fireteam optional - the raid is the player's (session header pit / fika, followers seen, links
    published, general bots' crossings, candidates), stale medical holds (v2.pit.medicalStale: stuck hands walked by
    PIT no longer hold the trail) and the way to a step through its start (v2.trail.summary viaStepChecks /
    viaStepShorter) - raid 20261123-214610: a 44.2 m plain round against a 54.6 m trail from a lagging cursor."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    header = out.get('header') or {}
    pit = header.get('pit') or {}
    fika = header.get('fika') or {}
    trail = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.trail.summary'), {})
    pit_sum = next(((e.get('payload') or {}) for e in reversed(events) if e.get('eventType') == 'v2.pit.summary'), {})
    gen = next((((e.get('payload') or {}).get('general') or {}) for e in reversed(events) if e.get('eventType') == 'v2.general.summary'), {})
    pub = [e.get('payload') or {} for e in ev('link.publish')]
    cands = [e.get('payload') or {} for e in ev('v2.candidates')]
    stale = ev('v2.pit.medicalStale')
    if not (header or trail or pit_sum or stale):
        return
    followers = sorted({(e.get('bot') or {}).get('nickname') for e in ev('followerSnapshot') if (e.get('bot') or {}).get('nickname')})
    w('')
    w('## RC180 PIT optional, stale medical holds, the way via the step')
    pit_on = bool(pit.get('version'))
    w('- PIT Fireteam: %s; Fika: %s' % ('installed %s' % pit.get('version') if pit_on else '**not installed** (the raid runs without it)',
        ('host' if fika.get('isServer') in (True, None) else 'client') if fika.get('installed') else 'not installed'))
    w('- Followers seen: %d %s; links published %s; general bots crossed %s, failed %s, leaks %s' % (
        len(followers), followers, pub[-1].get('published') if pub else None, gen.get('crossed'), gen.get('failed'), gen.get('leaks')))
    if cands:
        c = cands[-1]
        w('- Candidates: %s (%s), imported %s, refused %s' % (c.get('candidates'), c.get('action'), c.get('imported'), c.get('refused')))
    if not pit_on and not pub:
        w('  - **no link published without PIT: the raid did not run (RC180 expects it to)**')
    w('- Stale medical holds (hands stuck on a medical controller, walked by PIT): %d (summary %s)' % (len(stale), pit_sum.get('medicalStale')))
    for e in stale[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s: held %s s, moved %s m, hands %s' % (e.get('raidTime', 0), (e.get('bot') or {}).get('nickname'),
            pl.get('seconds'), pl.get('moved'), pl.get('hands')))
    w('- Trail length via the step start: checks %s, shorter than from the cursor %s' % (trail.get('viaStepChecks'), trail.get('viaStepShorter')))
    out['rc180'] = {'pitInstalled': pit_on, 'followers': len(followers), 'published': pub[-1].get('published') if pub else None,
                    'generalCrossed': gen.get('crossed'), 'medicalStale': len(stale), 'viaStepChecks': trail.get('viaStepChecks'),
                    'viaStepShorter': trail.get('viaStepShorter')}
    w('')


def rc176a_section(events, w, out):
    """RC176a: private links tried per agent type of the loaded NavMesh (link.publish agentTypes, navlink.probe
    agentTypesTried / agentTypeId), round trips only against the first demonstration's direction (v2.trail.futile
    roundTrip), and the detours past a trail the leader walked on the NavMesh (v2.trail.onMeshDetour gap) -
    raid 20261122-213046: 0 of 101 links published, same-direction duplicates retired as round trips."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    pub = [e.get('payload') or {} for e in ev('link.publish')]
    probes = [e.get('payload') or {} for e in ev('navlink.probe')]
    det = [e for e in ev('v2.trail.onMeshDetour')]
    if not (any('agentTypes' in p for p in pub) or any('agentTypesTried' in p for p in probes) or det):
        return
    w('')
    w('## RC176a Link agent types, round trips by direction, detours past an on-mesh trail')
    if pub:
        p = pub[-1]
        at = p.get('agentTypes') or {}
        w('- Links published %s; self-check failures %s' % (p.get('published'), (p.get('failures') or {}).get('selfCheckFailed', 0)))
        w('  - agent types: settings %s, of agents %s (%s components); published by type %s; retries %s; no surface %s' % (
            at.get('settings'), at.get('ofAgents'), at.get('agentComponents'), at.get('published'), at.get('retries'), at.get('noSurface')))
        if p.get('published') == 0 and (p.get('failures') or {}).get('selfCheckFailed', 0) > 0:
            w('  - **no link published: every agent type failed the self-check**')
    for p in probes[:1]:
        w('- Probe: %s, tried %s, used type %s; surfaces at start %s, at end %s' % (
            p.get('outcome'), p.get('agentTypesTried'), p.get('agentTypeId'), p.get('agentTypeSurfacesAtStart'), p.get('agentTypeSurfacesAtEnd')))
    rt = [e for e in ev('v2.trail.futile') if (e.get('payload') or {}).get('reason') == 'roundTrip']
    w('- Round trips retired: %d' % len(rt))
    gaps = [e for e in det if (e.get('payload') or {}).get('gap')]
    w('- Detours past an on-mesh trail: %d logged, %d with a gap found' % (len(det), len(gaps)))
    for e in gaps[:8]:
        pl = e.get('payload') or {}
        g = pl.get('gap') or {}
        w('  - %.1f s %s: plain %s m / trail %s m; gap #%s->#%s %s -> %s straight %s m, plain %s (%s m), area %s/%s cost %s/%s, surfaces %s / %s' % (
            e.get('raidTime', 0), (e.get('bot') or {}).get('nickname'), pl.get('plain'), pl.get('trail'), g.get('seqFrom'), g.get('seqTo'),
            g.get('from'), g.get('to'), g.get('straight'), 'complete' if g.get('complete') else 'partial', g.get('length'),
            g.get('areaFrom'), g.get('areaTo'), g.get('costFrom'), g.get('costTo'), g.get('surfacesFrom'), g.get('surfacesTo')))
    out['rc176a'] = {'published': pub[-1].get('published') if pub else None, 'agentTypes': (pub[-1].get('agentTypes') if pub else None),
                     'probe': probes[0].get('outcome') if probes else None, 'probeAgentType': probes[0].get('agentTypeId') if probes else None,
                     'roundTrips': len(rt), 'onMeshDetours': len(det), 'onMeshGaps': len(gaps)}
    w('')


def rc176_section(events, w, out):
    """RC176: PIT followers on Core v2 by default (options pitFollowersCoreIs), a link left out behind a published one of
    the same way (link.publish sameWay, link.edges sameWayPublished), the game settings' type found on the warm-up thread
    (rc175e.nativeLimits aheadMs / scansAtRaidStart) and the raid start's template part."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    opts = ((out.get('header') or {}).get('options') or {})
    pub = [e.get('payload') or {} for e in ev('link.publish')]
    lim = {}
    for e in ev('v2.agent.summary'):
        l = ((e.get('payload') or {}).get('rc175e') or {}).get('nativeLimits')
        if l:
            lim = l
    if not ('pitFollowersCoreIs' in opts or any('sameWay' in p for p in pub) or 'aheadMs' in lim):
        return
    w('')
    w('## RC176 Core v2 the default, same-way links, the settings type found ahead')
    w('- PIT followers core: %s (%s)' % (opts.get('pitFollowersCore'), opts.get('pitFollowersCoreIs')))
    if opts.get('pitFollowersCoreIs') == 'legacy':
        w('  - **every PIT follower on the legacy core this raid**')
    same = []
    for e in ev('link.edges'):
        for x in (e.get('payload') or {}).get('edges') or []:
            if x.get('reason') == 'sameWayPublished':
                same.append(x)
    if pub:
        p = pub[-1]
        w('- Links left out behind a published one of the same way: %s; self-check failures %s' % (p.get('sameWay'), (p.get('failures') or {}).get('selfCheckFailed', 0)))
    for x in same[:8]:
        w('  - #%s %s: %s' % (x.get('id'), x.get('kind'), x.get('detail')))
    if lim:
        w('- Game settings type: found ahead %s in %s ms; scans left to the raid start %s' % (lim.get('aheadDone'), lim.get('aheadMs'), lim.get('scansAtRaidStart')))
    for e in events:
        pl = e.get('payload') or {}
        if pl.get('totalMs') is not None and isinstance(pl.get('parts'), dict) and 'coreV2.templates' in pl['parts']:
            w('- Raid start %.1f ms, template part %.1f ms (RC175f raid 20261122-203015: 507 / 78 ms)' % (pl['totalMs'], pl['parts']['coreV2.templates']))
            break
    out['rc176'] = {'core': opts.get('pitFollowersCore'), 'coreIs': opts.get('pitFollowersCoreIs'), 'sameWay': len(same),
                    'aheadMs': lim.get('aheadMs'), 'scansAtRaidStart': lim.get('scansAtRaidStart')}
    w('')


def rc175f_section(events, w, out):
    """RC175f: a discovery find kept by any strong template of its action (v2.discovery switched, summary
    rc175.discovery.strongerTemplates), a Climb compared without the top's length (the game's climb length limit,
    rc175e.nativeLimits.climbMaxLength), too high only above the game's own climb height (never below 1.5 m) -
    raid 20261122-192804: 24 weakTemplate refusals, 19 tooHigh ones at 1.5 - 1.72 m."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    lim, disc = {}, {}
    for e in ev('v2.agent.summary'):
        pl = e.get('payload') or {}
        if (pl.get('rc175e') or {}).get('nativeLimits'):
            lim = pl['rc175e']['nativeLimits']
        d = (pl.get('rc175') or {}).get('discovery')
        if d:
            disc = d
    hyps = [e.get('payload') or {} for e in ev('v2.discovery')]
    plans = [e.get('payload') or {} for e in ev('v2.discovery.plan')]
    if not ('strongerTemplates' in disc or 'climbMaxLength' in lim or any('switched' in h for h in hyps)):
        return
    w('')
    w("## RC175f Strong template of the action, Climb without the top length, the game's climb height")
    ceiling = max(1.5, float(lim.get('climbMaxHeight') or 0))
    if lim:
        w('- Climb limits: up to %s m high, %s m long (source %s); too high above %.2f m' % (lim.get('climbMaxHeight'), lim.get('climbMaxLength'), lim.get('source'), ceiling))
    switched = [h for h in hyps if h.get('switched')]
    w('- Finds kept by a strong template other than the highest-score one: %d (summary %s)' % (len(switched), disc.get('strongerTemplates')))
    for h in switched[:8]:
        w('  - #%s %s %s m -> %s (similarity %s, estimate %s)' % (h.get('id'), h.get('strategy'), h.get('height'), h.get('template'), h.get('similarity'), h.get('estimate')))
    climbs = [h for h in hyps if h.get('strategy') == 'Climb']
    tall = [h for h in climbs if float(h.get('height') or 0) > 1.5]
    if hyps:
        w('- Climb finds %d of %d; above the former 1.5 m: %d' % (len(climbs), len(hyps), len(tall)))
    if plans:
        weak = [p for p in plans if p.get('why') == 'weakTemplate']
        high = [p for p in plans if p.get('why') == 'plan:tooHigh']
        w('- Plan refusals traced: weakTemplate %d (Climb %d), tooHigh %d' % (len(weak), sum(1 for p in weak if p.get('strategy') == 'Climb'), len(high)))
        under = [p for p in high if float(p.get('height') or 0) <= ceiling]
        if under:
            w('  - **tooHigh at or under the climb height: %d**' % len(under))
        for p in weak[:8]:
            w('  - weak: %s %s m t %s -> %s (similarity %s, estimate %s) %s' % (p.get('strategy'), p.get('height'), p.get('thickness'), p.get('template'),
                                                                              p.get('similarity'), p.get('estimate'), p.get('collider')))
    out['rc175f'] = {'strongerTemplates': disc.get('strongerTemplates'), 'switched': len(switched), 'climbFinds': len(climbs), 'climbsAbove15': len(tall),
                     'weakTemplate': sum(1 for p in plans if p.get('why') == 'weakTemplate'), 'climbMaxLength': lim.get('climbMaxLength')}
    w('')


def rc175e_section(events, w, out):
    """RC175e: Vault or Climb by the game's own move limits (read by name at raid start: rc175e.nativeLimits), a Climb over
    and down ending at its landing (v2.discovery over), the landing looked for at 0.6 / 0.3 / 0.9 / 1.2 m past the top
    (landingTry, landingsFurther), and the known links that hold a discovery probe back drawn and written
    (v2.discovery.known) - raid 20261122-154702: a 1.15 - 1.21 m top planned as a Vault, the face in front of the player
    unmarked behind two learned Climbs."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    x, disc = {}, {}
    for e in ev('v2.agent.summary'):
        pl = e.get('payload') or {}
        if pl.get('rc175e'):
            x = pl['rc175e']
        d = (pl.get('rc175') or {}).get('discovery')
        if d:
            disc = d
    known = [e.get('payload') or {} for e in ev('v2.discovery.known')]
    hyps = [e.get('payload') or {} for e in ev('v2.discovery')]
    plans = [e.get('payload') or {} for e in ev('v2.discovery.plan')]
    if not (x or known or any('over' in h for h in hyps)):
        return
    w('')
    w('## RC175e Vault or Climb by the game\'s limits, landing tries, known links shown')
    lim = x.get('nativeLimits') or {}
    if lim:
        w('- Game limits: vault up to %s m high and %s m long, climb up to %s m (source %s, %s)' % (
            lim.get('vaultMaxHeight'), lim.get('vaultMaxLength'), lim.get('climbMaxHeight'), lim.get('source'), lim.get('detail')))
        if lim.get('source') != 'game':
            w('  - **not all read from the game** - the shipped defaults are in use for the rest')
    if 'landingsFurther' in x or 'landingsFurther' in disc:
        w('- Landings taken past the first point tried: %s (discovery and rescue probes)' % x.get('landingsFurther', disc.get('landingsFurther')))
    if hyps:
        strat = collections.Counter(str(h.get('strategy')) for h in hyps)
        over = sum(1 for h in hyps if h.get('over'))
        tries = collections.Counter(int(h.get('landingTry') or 0) for h in hyps)
        w('- Finds %d: %s; Climbs over and down %d; landing taken at try %s' % (
            len(hyps), ', '.join('%s %d' % kv for kv in strat.most_common()), over, ', '.join('%d: %d' % kv for kv in sorted(tries.items()))))
        tall = [h for h in hyps if h.get('strategy') == 'Vault' and float(h.get('height') or 0) > float(lim.get('vaultMaxHeight') or 1.1)]
        if tall:
            w('  - **Vault finds higher than the game\'s vault: %d**' % len(tall))
    if plans:
        why = collections.Counter(str(p.get('why')) for p in plans)
        land = sum(n for k, n in why.items() if 'OffNavMesh' in k)
        w('- Plan refusals traced %d, of them landing / top off the NavMesh %d' % (len(plans), land))
    w('- Known links shown (held a probe back): %d%s' % (len(known), ' (summary %s)' % disc.get('knownShown') if 'knownShown' in disc else ''))
    for k in known[:12]:
        w('  - #%s %s %s m at %s' % (k.get('id'), k.get('kind'), k.get('height'), k.get('face')))
    out['rc175e'] = {'limits': lim, 'finds': len(hyps), 'climbsOver': sum(1 for h in hyps if h.get('over')), 'knownShown': len(known),
                     'landingsFurther': x.get('landingsFurther')}
    w('')


def rc175d_section(events, w, out):
    """RC175d: discovery's face window (three neighbouring side rays around the hit), shape refusals in 0.5 m cells, a
    slanted probe measured again square to the face, and bounded traces of single probes (v2.discovery.shape / .plan /
    .followUp) - raid 20261122-144956: one find on a row walked on both sides, 331 probes refused unmeasured."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    shapes = [e.get('payload') or {} for e in ev('v2.discovery.shape')]
    plans = [e.get('payload') or {} for e in ev('v2.discovery.plan')]
    fups = [e.get('payload') or {} for e in ev('v2.discovery.followUp')]
    disc = {}
    for e in ev('v2.agent.summary'):
        d = ((e.get('payload') or {}).get('rc175') or {}).get('discovery')
        if d:
            disc = d
    if not (shapes or plans or fups or 'squared' in disc):
        return
    w('')
    w('## RC175d Discovery shape window and single-probe traces')
    if 'squared' in disc:
        w('- Measured again square to the face %s; finds off the hit\'s centre %s; traces %s' % (disc.get('squared'), disc.get('offCentre'), disc.get('traces')))
    if shapes:
        why = collections.Counter(str(p.get('why')) for p in shapes)
        rays = collections.Counter(str(p.get('rays')) for p in shapes if p.get('why') == 'narrow')
        w('- Shape refusals traced %d: %s' % (len(shapes), ', '.join('%s %d' % kv for kv in why.most_common())))
        if rays:
            w('  - narrow side rays (-0.6 .. +0.6): ' + ', '.join('%s %d' % kv for kv in rays.most_common(6)))
        byObj = collections.Counter(str(p.get('collider')) for p in shapes)
        w('  - by obstacle: ' + ', '.join('%s %d' % kv for kv in byObj.most_common(6)))
    if plans:
        why = collections.Counter(str(p.get('why')) for p in plans)
        w('- Plan refusals traced %d: %s' % (len(plans), ', '.join('%s %d' % kv for kv in why.most_common(8))))
        byObj = collections.Counter((str(p.get('collider')), str(p.get('why'))) for p in plans)
        for (c, y), n in byObj.most_common(8):
            w('  - %s: %s x%d' % (c, y, n))
    if fups:
        res = collections.Counter((str(p.get('kind')), 'found' if p.get('found') else str(p.get('why'))) for p in fups)
        w('- Follow-ups traced %d: %s' % (len(fups), ', '.join('%s/%s %d' % (k, y, n) for (k, y), n in res.most_common(10))))
    out['rc175d'] = {'shapeTraces': len(shapes), 'planTraces': len(plans), 'followUpTraces': len(fups), 'squared': disc.get('squared'), 'offCentre': disc.get('offCentre')}
    w('')


def rc175c_section(events, w, out):
    """RC175c: discovery follow-ups straight at a find's face (its far side, the next one along it) and the side-ray angle
    allowance (raid 20261122-123724: 7 finds in 4 minutes, each from the player's side only); a BT run takes a test bot
    spawned with ORBIT Takeover from ORBIT while it drives it (orbitExcludedNow, orbitReissues); the link cost by the bots'
    own crossing time (pacedEdges) with class floors and the crouch pace 1.25 m/s (from one side the bots went over a
    vehicle's roof, never through its crouch passage)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    x, disc = {}, {}
    for e in ev('v2.agent.summary'):
        pl = e.get('payload') or {}
        if pl.get('rc175c'):
            x = pl['rc175c']
        d = (pl.get('rc175') or {}).get('discovery')
        if d:
            disc = d
    hyps = [e.get('payload') or {} for e in ev('v2.discovery')]
    kinds = collections.Counter(str(h.get('kind') or 'seed') for h in hyps)
    targets = [e.get('payload') or {} for e in ev('test.target')]
    excludedNow = sum(1 for p in targets if p.get('orbitExcludedNow'))
    stillOrbit = sum(1 for p in targets if p.get('orbitAgent') and p.get('mode') != 'Orbit' and not p.get('orbitExcludedNow'))
    if not (x or 'kind' in ''.join(map(str, hyps[:1])) or excludedNow):
        return
    w('')
    w('## RC175c Discovery follow-ups, ORBIT under BT runs, cost by the bots\' pace')
    if hyps:
        w('- Discovery finds by probe: ' + ', '.join('%s %d' % kv for kv in kinds.most_common()))
        t0 = min(float((e.get('raidTime') or 0)) for e in ev('v2.discovery'))
        t1 = max(float((e.get('raidTime') or 0)) for e in ev('v2.discovery'))
        w('- Finds from %.0f s to %.0f s of the raid (%.1f per minute)' % (t0, t1, len(hyps) * 60.0 / max(1.0, t1 - t0)))
        sides = collections.Counter()
        for h in hyps:
            sides[str(h.get('collider'))] += 1
        both = 0
        byObstacle = collections.defaultdict(set)
        for h in hyps:
            byObstacle[str(h.get('collider'))].add(h.get('sector'))
        for k, s in byObstacle.items():
            if any(((a - b) % 8) == 4 for a in s for b in s if a is not None and b is not None):
                both += 1
        w('- Obstacle names with finds from both sides (opposite sectors): %d of %d' % (both, len(byObstacle)))
    fu = disc.get('followUps') if disc else None
    if fu:
        w('- Follow-up probes %s, finds %s, dropped %s, still queued %s' % (fu.get('probes'), fu.get('finds'), fu.get('dropped'), fu.get('queued')))
        ref = disc.get('refused') or {}
        fref = {k: v for k, v in ref.items() if str(k).startswith('followUp:')}
        if fref:
            w('  - follow-up refusals: ' + ', '.join('%s %d' % kv for kv in sorted(fref.items(), key=lambda kv: -kv[1])[:8]))
    w('- Test targets that took the bot from ORBIT at the issue: %d; non-ORBIT targets still with an ORBIT agent: %d' % (excludedNow, stillOrbit))
    if x:
        w('- Re-issued after ORBIT let go: %s; edges costed by the bots\' own pace: %s; crouch pace %s m/s' % (x.get('orbitReissues'), x.get('pacedEdges'), x.get('crouchPace')))
    out['rc175c'] = {'finds': len(hyps), 'kinds': dict(kinds), 'followUps': fu, 'orbitExcludedNow': excludedNow, 'stillOrbit': stillOrbit,
                     'orbitReissues': x.get('orbitReissues'), 'pacedEdges': x.get('pacedEdges')}
    w('')


def rc175b_section(events, w, out):
    """RC175b: leg-chain legs told by their ends, each through its own gate ('legRefused:<gate>'); discovery finds held back
    only by the same way, one per way and obstacle (raid 20261122-110641: every barrier marked one way only); test bots
    without a firearm asked for again and a bot that never turned Active reported (test.spawn.inactive); test bots excluded
    from ORBIT through its API; trail steps of a run-driven bot not refused to its own AI."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    x = {}
    for e in ev('v2.agent.summary'):
        pl = e.get('payload') or {}
        if pl.get('rc175b'):
            x = pl['rc175b']
    inactive = [e.get('payload') or {} for e in ev('test.spawn.inactive')]
    noFirearm = [e.get('payload') or {} for e in ev('test.spawn') if str((e.get('payload') or {}).get('error') or '').startswith('noFirearm')]
    hyps = [e.get('payload') or {} for e in ev('v2.discovery')]
    legRefused = collections.Counter()
    for e in ev('link.legChains'):
        for k, v in ((e.get('payload') or {}).get('refused') or {}).items():
            if str(k).startswith('legRefused:'):
                legRefused[k] += v
    if not (x or inactive or noFirearm or legRefused):
        return
    w('')
    w('## RC175b Leg gates, discovery ways, test-bot readiness, ORBIT control')
    if legRefused:
        w('- Leg chains refused at a leg\'s own gate: ' + ', '.join('%s %d' % kv for kv in legRefused.most_common()))
    if hyps:
        ways = collections.Counter()
        for h in hyps:
            ways[(str(h.get('collider')), h.get('sector'))] += 1
        obstacles = collections.Counter(str(h.get('collider')) for h in hyps)
        sectors = sorted(set(h.get('sector') for h in hyps if h.get('sector') is not None))
        w('- Discovery finds %d over %d obstacle names, world sectors %s' % (len(hyps), len(obstacles), sectors))
    rd = x.get('spawnReadiness') or {}
    if rd:
        w('- Test-bot readiness: profiles asked again %s, refused %s, became Active %s, stayed inactive %s' % (rd.get('askedAgain'), rd.get('refused'), rd.get('becameActive'), rd.get('stayedInactive')))
    for p in inactive[:10]:
        w('  - inactive %s: state %s, weaponReady %s, firearm %s, after %s s' % (p.get('role'), p.get('botState'), p.get('weaponReady'), p.get('firearm'), p.get('seconds')))
    for p in noFirearm[:10]:
        w('  - refused %s: %s' % (p.get('role'), p.get('error')))
    oc = x.get('orbitControl')
    if oc:
        w('- ORBIT control: excluded %s, enabled again %s, refused %s, errors %s, excluded now %s' % (oc.get('excludes'), oc.get('enables'), oc.get('refusals'), oc.get('errors'), oc.get('excludedNow')))
    if x:
        w('- Trail steps handed to a run-driven bot while its own AI ran: %s' % x.get('ownAiRunDriven'))
    out['rc175b'] = {'legRefused': dict(legRefused), 'readiness': rd, 'inactive': len(inactive), 'noFirearm': len(noFirearm),
                     'orbitControl': oc, 'ownAiRunDriven': x.get('ownAiRunDriven'), 'discoveryFinds': len(hyps)}
    w('')


def rc175a_section(events, w, out):
    """RC175a: records refused only for an end off the NavMesh joined into one leg-chain link (raid 20261122-094808: the
    followers never took a Climb + Climb + DropDown way), crossed leg by leg; the discovery's shape refusals (a movable face,
    a narrow or uneven top, a higher face beside it, no room for the body, no usable plain way); test bots of any role get
    the spawn profile data the game's own spawn sets (raid 20261122-093801: no role but Scav ever spawned)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    x = {}
    for e in ev('v2.agent.summary'):
        pl = e.get('payload') or {}
        if pl.get('rc175a'):
            x = pl['rc175a']
    built = ev('link.legChains')
    legs = [e.get('payload') or {} for e in ev('v2.agent.result') if (e.get('payload') or {}).get('chainLink') is not None]
    disc = {}
    for e in ev('v2.agent.summary'):
        pl = e.get('payload') or {}
        if (pl.get('rc175') or {}).get('discovery'):
            disc = pl['rc175']['discovery']
    if not (x or built or legs):
        return
    w('')
    w('## RC175a Leg chains, discovery shape, spawn profile data')
    for b in built:
        p = b.get('payload') or {}
        w('- Leg chains on %s: built %s, publishable %s, refused %s' % (p.get('map'), p.get('built'), p.get('publishable'), p.get('refused') or {}))
        for c in (p.get('chains') or [])[:10]:
            w('  - #%s %s legs %s, proofs %s: %s%s' % (c.get('id'), c.get('chain'), c.get('legs'), c.get('proofs'), c.get('reason'),
                                                    (' (%s)' % c.get('detail')) if c.get('detail') else ''))
    if x:
        w('- Agents started %s leg chains, chained %s legs; legs crossed as part of a chain %d' % (x.get('legChainsStarted'), x.get('legsChained'), len(legs)))
        sp = x.get('spawn') or {}
        w('- Test bots given the spawn profile data: %s' % sp.get('spawnDataSet'))
    if disc:
        w('- Discovery shape checks %s, refused %s, no usable plain way %s' % (disc.get('shapeChecks'), disc.get('shapeRefusals'), disc.get('plainInvalid')))
    roles = collections.Counter(str((e.get('payload') or {}).get('role')) for e in ev('test.spawn') if (e.get('payload') or {}).get('ok'))
    if roles:
        w('- Test bots spawned by role: ' + ', '.join('%s %d' % kv for kv in roles.most_common()))
    out['rc175a'] = {'legChains': [(b.get('payload') or {}).get('built') for b in built], 'publishable': [(b.get('payload') or {}).get('publishable') for b in built],
                     'legChainsStarted': x.get('legChainsStarted'), 'legsChained': x.get('legsChained'), 'chainLegsCrossed': len(legs),
                     'shapeRefusals': disc.get('shapeRefusals'), 'plainInvalid': disc.get('plainInvalid'), 'rolesSpawned': dict(roles)}
    w('')


def rc175_section(events, w, out):
    """RC175: automatic discovery (F12 test tools 19, experimental) - hypotheses near the player, never published or walked;
    a test bot spawn that never called back says where it stopped (raid 20261121-201741: 4 boss / lead roles); the
    arbiter's parts of a failure tick (raid 20261121-233414: 8.7 ms 'rescue.before')."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    x = {}
    for e in summ:
        pl = e.get('payload') or {}
        if pl.get('rc175'):
            x = pl['rc175']
    hyps = [e.get('payload') or {} for e in ev('v2.discovery')]
    timeouts = [e.get('payload') or {} for e in ev('test.spawn') if (e.get('payload') or {}).get('error') == 'spawnCallbackTimeout']
    if not (x or hyps or timeouts):
        return
    w('')
    w('## RC175 Automatic discovery, spawns that never called back')
    d = x.get('discovery') or {}
    if d:
        w('- Discovery on %s: probes %s, faces %s, plans %s, hypotheses %s (events %d), saving a way %s, slowest probe %s ms'
          % (d.get('on'), d.get('probes'), d.get('hits'), d.get('plans'), d.get('hypotheses'), len(hyps), d.get('shortcuts'), d.get('maxMs')))
    ref = d.get('refused') or {}
    if ref:
        w('  - not kept: ' + ', '.join('%s %d' % kv for kv in sorted(ref.items(), key=lambda kv: -kv[1])))
    for h in hyps[:12]:
        pl = h.get('plain') or {}
        w('  - #%s %s %s m (%s, score %s): plain way %s %s m vs %s m straight%s'
          % (h.get('id'), h.get('strategy'), h.get('height'), h.get('template'), h.get('score'), 'complete' if pl.get('complete') else 'none',
             pl.get('length'), pl.get('straight'), ' - saves a way' if h.get('savesWay') else ''))
    by = collections.Counter(h.get('strategy') for h in hyps)
    if by:
        w('  - by action: ' + ', '.join('%s %d' % kv for kv in by.most_common()))
    if timeouts:
        w('- Spawns that never called back %d:' % len(timeouts))
        for t in timeouts[:8]:
            st = t.get('stopped') or {}
            w('  - %s (%s): activation %s, in the world %s, BotOwner %s, state %s'
              % (t.get('role'), t.get('source'), st.get('activateTask', 'n/a'), st.get('playerFound'), st.get('botOwner'), st.get('botState')))
    st = x.get('spawnTimeouts') or {}
    if st:
        w('  - by where they stopped: ' + ', '.join('%s %d' % kv for kv in sorted(st.items())))
    out['rc175'] = {'discovery': d, 'hypotheses': len(hyps), 'byAction': dict(by), 'savesWay': sum(1 for h in hyps if h.get('savesWay')),
                    'spawnTimeouts': len(timeouts), 'spawnTimeoutStates': st}
    w('')


MATRIX_TARGETS = [
    # key, label, target text, pass(value); pass None = a reference row, shown and kept but not a target (RC197)
    ('attemptFailurePct', 'attempt failure', '<= 2 %', lambda v: v <= 2.0),
    ('noAttemptPer10Min', 'no-attempt failures / 10 min', '<= 1', lambda v: v <= 1.0),
    # RC203: the gate counts failure episodes; every ladder step's own failure is a reference row
    ('noAttemptStepsPer10Min', 'no-attempt failures / 10 min, every ladder step', 'reference', None),
    ('teleportsPer4BotsPer10Min', 'automatic teleports / 4 bots / 10 min', '<= 1', lambda v: v <= 1.0),
    ('stuckOver8s', 'stuck or wrong way > 8 s', '0', lambda v: v == 0),
    # RC197: the handoff's 1.2 target leaves out reasonable queue waits: the gate is the % without the player's teleports and
    # the seconds in a crossing's line; the raw % (RC175-RC196's gate) stays as a reference row, comparable with old raids
    # RC201: and only beyond the follow distance (a follower inside it is where it should be); the % out of lines (RC197-RC200's
    # gate) stays as a reference row
    # RC201 migration: the gate is the still % beyond the follow distance (was: ('stillExcludingLinesPct', 'still while the player moves, not in a line (worst bot)', '<= 3 %', lambda v: v <= 3.0),)
    ('stillBeyondFollowPct', 'still while the player moves, beyond the follow distance, not in a line (worst bot)', '<= 3 %', lambda v: v <= 3.0),
    ('stillExcludingLinesPct', 'still while the player moves, not in a line (worst bot)', 'reference', None),
    ('stillWhilePlayerMovesPct', 'still while the player moves, raw (worst bot)', 'reference', None),
    ('rejoinP90', 'action end -> moving again p90', '<= 0.3 s', lambda v: v <= 0.3),
    # RC197: the roadmap's RC169b gate is the hand-over gap (link freed -> the next bot granted); the line wait holds every
    # crossing ahead of a bot (about 2 s each, one at a time), so it is a reference row
    ('gapP90', 'hand-over gap p90 (link freed -> next granted)', '<= 3 s', lambda v: v <= 3.0),
    ('waitP90', 'line wait p90 (includes the crossings ahead)', 'reference', None),
    ('brakePct', 'hand-over brakes', '<= 5 %', lambda v: v <= 5.0),
    ('frameMeanMs', 'BT main thread per frame (mean of 5 s averages)', '<= 1 ms', lambda v: v <= 1.0),
]


def matrix_section(events, w, out, t0, t1):
    """RC175: the handoff document's 1.2 targets for this raid, and the matrix dimensions it covers (map, followers,
    PassThrough, Fika host, the test bots' sources; RC205: whether bot spawns were suppressed). QA/Build-AcceptanceMatrix.py joins the reports."""
    header = out.get('header') or {}
    minutes = max(0.0, (t1 - t0) / 60.0)
    opts = header.get('options') or {}
    kpi = out.get('followKpi') or {}
    followers = len(kpi)
    by_class = (out.get('rc169') or {}).get('byClass') or {}
    total = sum(sum(v.values()) for v in by_class.values()) if by_class else 0
    natural = collections.Counter()
    natural_steps = collections.Counter()   # RC203: every failure event, a ladder step's own failure too (a reference row)
    for e in events:
        if e.get('eventType') == 'v2.agent.failure':
            p = e.get('payload') or {}
            if not str(p.get('reason') or '').startswith('forced:'):
                natural_steps[p.get('failure') or '?'] += 1
                # RC203: one failed passage is one failure - a failure while a recovery step runs (step set) is that
                # episode's, not a new one (bigmap raid 20261127-113512: one Jump, then its alternate Vault three times)
                if p.get('step') is None:
                    natural[p.get('failure') or '?'] += 1
    agents = out.get('agents') or {}
    teleports = ((out.get('rc173v') or {}).get('watchdogTeleports') or 0) + ((out.get('rc172c4') or {}).get('teleports') or 0)
    v = {}
    if total:
        v['attemptFailurePct'] = round(100.0 * natural.get('Attempted', 0) / total, 2)
    if minutes > 0:
        # RC197: a raid shorter than 10 min counts as 10 min (one event in a 7 min raid is not 1.4 events per 10 min; the
        # rate over raids is QA/Build-AcceptanceMatrix.py's)
        per = max(minutes, 10.0)
        v['noAttemptPer10Min'] = round(natural.get('NoAttempt', 0) * 10.0 / per, 2)
        v['noAttemptStepsPer10Min'] = round(natural_steps.get('NoAttempt', 0) * 10.0 / per, 2)   # RC203: reference
        v['teleportsPer4BotsPer10Min'] = round(teleports * 10.0 / per * 4.0 / max(1, followers), 2)
    if 'stuckOver8s' in out:
        v['stuckOver8s'] = (out.get('stuckOver8s') or {}).get('count', 0)
    if kpi:
        v['stillWhilePlayerMovesPct'] = max((b.get('playerMovingBotStillPercent') or 0) for b in kpi.values())
        v['stillExcludingLinesPct'] = max((b.get('playerMovingBotStillPercentNoLine', b.get('playerMovingBotStillPercent')) or 0) for b in kpi.values())
        v['stillBeyondFollowPct'] = max((b.get('playerMovingBotStillPercentBeyondFollow') or 0) for b in kpi.values())   # RC201
    if agents.get('rejoinP90') is not None:
        v['rejoinP90'] = round(agents['rejoinP90'], 3)
    if (out.get('rc169') or {}).get('waitP90') is not None:
        v['waitP90'] = out['rc169']['waitP90']
    if (out.get('rc169') or {}).get('gapP90') is not None:
        v['gapP90'] = out['rc169']['gapP90']
    if agents.get('crossed'):
        v['brakePct'] = round(100.0 * (agents.get('brakes') or 0) / agents['crossed'], 2)
    if (out.get('perf') or {}).get('meanAvgMs') is not None:
        v['frameMeanMs'] = round(out['perf']['meanAvgMs'], 3)
    targets, failing = {}, []
    for key, label, text, ok in MATRIX_TARGETS:
        if key in v:
            if ok is None:   # RC197: a reference row never fails the raid
                targets[key] = {'value': v[key], 'target': text, 'pass': True, 'reference': True}
                continue
            passed = bool(ok(v[key]))
            targets[key] = {'value': v[key], 'target': text, 'pass': passed}
            if not passed:
                failing.append(key)
    roles = collections.Counter()
    for e in events:
        if e.get('eventType') == 'test.spawn' and (e.get('payload') or {}).get('ok'):
            roles[str((e.get('payload') or {}).get('role'))] += 1
    modes = collections.Counter(str((e.get('payload') or {}).get('mode')) for e in events if e.get('eventType') == 'test.target')
    fika = header.get('fika') or {}
    sup = header.get('spawnSuppression') or {}
    cell = {
        'map': header.get('map'), 'version': (header.get('botTraversal') or {}).get('marker'), 'minutes': round(minutes, 1),
        'followers': followers, 'passThrough': opts.get('passThrough'), 'noSpawns': bool(sup.get('server')),
        'fikaHost': bool(fika.get('installed')) and bool(fika.get('isServer')), 'roles': dict(roles), 'targetModes': dict(modes),
        'playerTeleports': (out.get('rc173h') or {}).get('teleports', 0), 'fights': sum(((out.get('rc172b2') or {}).get('fights') or {}).values()),
        'naturalFailures': dict(natural), 'naturalFailureSteps': dict(natural_steps), 'crossings': total, 'automaticTeleports': teleports,
        'pitCore': opts.get('pitFollowersCore'), 'pitCoreIs': opts.get('pitFollowersCoreIs')   # RC176: which core drove the PIT followers
    }
    # RC203 migration: the gate counts failure episodes and leaves out intended stops (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc201'})
    # RC204 migration: reports carry the RC204 section; older ones are analyzed again (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc203'})
    # RC205 migration: the cell drops the old spawn-mode column and records the suppression; older reports are analyzed again (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc204'})
    # RC206 migration: the gates moved to rc206 (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc205'})
    # RC207 migration: the gates moved to rc207 (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc206'})
    # RC208 migration: the gates moved to rc208 (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc207'})
    # RC209 migration: the gates moved to rc209 (was: out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc208'})
    out['matrix'] = {'cell': cell, 'targets': targets, 'failing': failing, 'gates': 'rc209'}
    w('')
    w('## RC175 Acceptance matrix cell (handoff 1.2)')
    w('- %s, %s, %.1f min, %d followers, PassThrough %s, spawns suppressed %s, Fika host %s; test bots %s; targets %s'
      % (cell['map'], cell['version'], minutes, followers, cell['passThrough'], cell['noSpawns'], cell['fikaHost'],
         dict(roles) or '-', dict(modes) or '-'))
    w('| target | value | goal | |')
    w('|---|---:|---|---|')
    for key, label, text, ok in MATRIX_TARGETS:
        t = targets.get(key)
        w('| %s | %s | %s | %s |' % (label, t['value'] if t else 'n/a', text,
                                    ('-' if t.get('reference') else 'OK' if t['pass'] else 'NOT MET') if t else '-'))
    w('- Natural failures (not forced): %s over %d crossings; automatic teleports %d; player teleports (PIT F4) %s'
      % (dict(natural) or 'none', total, teleports, cell['playerTeleports']))


def rc174c_section(events, w, out):
    """RC174c (raid 20261121-224954): the warm-up turns until a face is seen and builds the temporary edge once; the rescue
    start's parts are scheduler sections (the first rescue's 18.53 ms tick was all 'decide'); a test bot's profile and spawn
    are in different frames, at most one spawn a frame, each stage timed (test.spawn.cost)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    c, warm, sched = {}, {}, {}
    for e in summ:
        pl = e.get('payload') or {}
        if pl.get('rc174c'):
            c = pl['rc174c']
            warm = (pl.get('rc174a') or {}).get('warm') or warm
            sched = pl.get('scheduler') or sched
    costs = [e.get('payload') or {} for e in ev('test.spawn.cost')]
    if not (c or costs):
        return
    w('')
    w('## RC174c Warm-up heading, rescue start parts, test bot stages')
    w('- Warm-up: %s ms, heading %s (0 = the player\'s forward, -1 = no face at 8 headings), %s'
      % (warm.get('ms'), warm.get('heading'), warm.get('detail')))
    sec = str(sched.get('maxSection') or '')
    w('- Slowest Core v2 tick %s ms (%s %s): section %s %s ms%s'
      % (sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', sec, sched.get('maxSectionMs'),
         ' (a rescue start part)' if sec.startswith('rescue.') else ''))
    st = c.get('spawnStages') or {}
    w('- Test bot stages: profile max %s ms, spawn max %s ms, spawns moved to a later frame %s; spawns timed %d'
      % (st.get('profileMsMax'), st.get('spawnMsMax'), st.get('deferred'), len(costs)))
    for p in sorted(costs, key=lambda p: -((p.get('spawnMs') or 0) + (p.get('profileMs') or 0)))[:5]:
        w('  - %s (%s): profile %s ms, spawn %s ms' % (p.get('role'), p.get('source'), p.get('profileMs'), p.get('spawnMs')))
    out['rc174c'] = {'warmHeading': warm.get('heading'), 'warmDetail': warm.get('detail'), 'maxSection': sec, 'maxSectionMs': sched.get('maxSectionMs'),
                     'spawnStages': st, 'spawnsTimed': len(costs)}
    w('')

def rc174b_section(events, w, out):
    """RC174b (raid 20261121-214917): a thin face's top from the rising rays (Vault #133 / #278 were walked as a step below the
    entry), 21 face rays (#146 had no face), a plan that failed twice on a link not offered again there, one more summary when
    the diagnostics file closes, the test tools' own parts in the perf log."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    b = {}
    final = None
    for e in summ:
        x = (e.get('payload') or {}).get('rc174b')
        if x:
            b = x
            if x.get('final'):
                final = e
    rescue = [e.get('payload') or {} for e in ev('v2.rescue')]
    plans = [p for p in rescue if p.get('phase') == 'plan']
    results = [p for p in rescue if p.get('phase') == 'result']
    if not (b or any('refusesNext' in p for p in results)):
        return
    w('')
    w('## RC174b Thin faces, rescue memory, the final summary, test tools parts')
    thin = [p for p in plans if (p.get('measure') or {}).get('detail') == 'topFromFace']
    w('- Tops from the rising rays (a thin face) %s (plans %d); plans with no face %d of %d'
      % (b.get('topFromFace'), len(thin), sum(1 for p in plans if not (p.get('measure') or {}).get('hit')), len(plans)))
    for p in thin[:8]:
        m = p.get('measure') or {}
        w('  - #%s %s: %s %s, face %s m, top %s m, landing %s' % (p.get('edgeId'), p.get('kind'), 'plan' if p.get('ok') else 'refused:' + str(p.get('refused')),
                                                                  p.get('strategy'), m.get('face'), m.get('height'), m.get('landingDy')))
    rep_ = sum(1 for p in plans if p.get('refused') == 'failedBefore')
    w('- Plans not offered again (failed twice on the link) %s (events %d); failed plans remembered %s' % (b.get('repeatsRefused'), rep_, b.get('failedPlans')))
    by = {}
    for p in results:
        k = '#%s %s' % (p.get('from'), p.get('strategy'))
        d = by.setdefault(k, {'crossed': 0, 'partial': 0, 'failed': 0})
        o = p.get('outcome') or 'failed'
        d[o if o in d else 'failed'] += 1
    if by:
        w('- Rescues by failed link / action: ' + ', '.join('%s %d/%d/%d' % (k, v['crossed'], v['partial'], v['failed']) for k, v in sorted(by.items())) + ' (crossed / partial / failed)')
    w('- Final summary at the file close: %s' % ('yes (%.1f s)' % (final.get('raidTime') or 0) if final else 'no'))
    parts = {}
    for e in ev('perf.frame'):
        pl = e.get('payload') or {}
        for name, ms in (((pl.get('hostsTop') or {}).get('part'), (pl.get('hostsTop') or {}).get('ms')), ((pl.get('worst') or {}).get('hostPart'), (pl.get('worst') or {}).get('hostPartMs'))):
            if name and str(name).startswith('testTools'):
                parts[name] = max(parts.get(name, 0), ms or 0)
    if parts:
        w('- Test tools parts, slowest: ' + ', '.join('%s %.2f ms' % kv for kv in sorted(parts.items(), key=lambda kv: -kv[1])))
    out['rc174b'] = {'topFromFace': b.get('topFromFace'), 'thinPlans': len(thin), 'repeatsRefused': b.get('repeatsRefused', rep_), 'final': final is not None,
                     'byLink': by, 'testToolsParts': parts}
    w('')

def rc174a_section(events, w, out):
    """RC174a (raid 20261121-201741: 15 rescue plans, 0 rescues): the failed edge's obstacle is measured from the edge's own
    entry along it (2 - 4 m), no face is no rescue, F12 test tools 18 sends a test bot's forced failure to the rescue first;
    the first probe is paid at the raid start; the perf log names a GC inside a frame and the host call that held the time."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    a = last.get('rc174a') or {}
    plans = [e.get('payload') or {} for e in ev('v2.rescue') if (e.get('payload') or {}).get('phase') == 'plan']
    perf = [(e.get('raidTime') or 0, e.get('payload') or {}) for e in ev('perf.frame')]
    if not (a or any(p.get('origin') for p in plans) or any('gcFrames' in pl for _, pl in perf)):
        return
    w('')
    w('## RC174a Rescue probe from the entry, rescue first, GC and host parts')
    warm = a.get('warm') or {}
    w('- Probe from %s, rescue first (F12 test tools 18) %s; raid-start warm-up %s ms (%s)'
      % (a.get('probeFrom'), a.get('rescueFirst'), warm.get('ms'), warm.get('detail')))
    entry = [p for p in plans if p.get('origin') == 'entry']
    ok = [p for p in entry if p.get('ok')]
    first = [p for p in entry if p.get('rescueFirst')]
    refused = {}
    for p in entry:
        if not p.get('ok'):
            k = p.get('refused') or 'unknown'
            refused[k] = refused.get(k, 0) + 1
    strat = {}
    for p in ok:
        k = p.get('strategy') or '?'
        strat[k] = strat.get(k, 0) + 1
    w('- Plans measured from the entry %d of %d: ok %d (%s), refused %s; with rescue first %d (RC174 raid: 0 rescues, 13 no-face Walk plans)'
      % (len(entry), len(plans), len(ok), ', '.join('%s %d' % kv for kv in sorted(strat.items())) or '-',
         ', '.join('%s %d' % kv for kv in sorted(refused.items(), key=lambda kv: -kv[1])) or '-', len(first)))
    reach = [p.get('reach') for p in entry if p.get('reach') is not None]
    fb = [p.get('fromBody') for p in entry if p.get('fromBody') is not None]
    if reach:
        w('  - reach %.2f - %.2f m; body to the entry %.2f - %.2f m' % (min(reach), max(reach), min(fb) if fb else 0, max(fb) if fb else 0))
    gc = sum(pl.get('gcFrames') or 0 for _, pl in perf)
    frames = sum(pl.get('frames') or 0 for _, pl in perf)
    w('- Frames with a garbage collection inside %d of %d' % (gc, frames))
    slow = sorted(((pl.get('worst') or {}).get('ms') or 0, t, pl) for t, pl in perf)[-5:]
    for ms, t, pl in reversed(slow):
        wo = pl.get('worst') or {}
        ht = pl.get('hostsTop') or {}
        if wo.get('ago') is not None:
            t = t - (wo.get('ago') or 0)   # RC174b: the frame's own time
        w('  - worst %.1f ms (at / window to %.1f s): gc %s, largest %s %.1f ms, host part %s %s ms, unmeasured %.1f ms; window hosts top %s %s ms'
          % (ms, t, wo.get('gc'), wo.get('top'), wo.get('topMs') or 0, wo.get('hostPart'), wo.get('hostPartMs'), wo.get('unmeasuredMs') or 0, ht.get('part'), ht.get('ms')))
    tops = {}
    for _, pl in perf:
        ht = pl.get('hostsTop') or {}
        if ht.get('part'):
            k = ht['part']
            tops[k] = max(tops.get(k, 0), ht.get('ms') or 0)
    if tops:
        w('- Host parts, slowest per part: ' + ', '.join('%s %.2f ms' % kv for kv in sorted(tops.items(), key=lambda kv: -kv[1])))
    sched = last.get('scheduler') or {}
    if str(sched.get('maxSection') or '').startswith('rescue') or sched.get('maxSection') == 'failure':
        w('- Slowest Core v2 tick %s ms: section %s %s ms' % (sched.get('maxMs'), sched.get('maxSection'), sched.get('maxSectionMs')))
    out['rc174a'] = {'probeFrom': a.get('probeFrom'), 'rescueFirst': a.get('rescueFirst'), 'warm': warm, 'entryPlans': len(entry), 'ok': len(ok),
                     'refused': refused, 'rescueFirstPlans': len(first), 'gcFrames': gc, 'hostParts': tops}
    w('')

def rc174_section(events, w, out):
    """RC174 (roadmap: rescue and generalization v2): a PIT follower's or test bot's failed crossing is rescued zero-shot - the
    obstacle in front measured, the generalizer's plan from the template library (score >= 0.6), crossed as a temporary edge;
    one native success is a candidate. Acceptance: 20+ forced-failure rescues, half of them without a teleport; PIT teleports
    not above RC172; after F12 12 (NavMesh treated as changed) every edge re-validated and no link published with an end off
    the NavMesh."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    r174 = last.get('rc174') or {}
    rescue = [e.get('payload') or {} for e in ev('v2.rescue')]
    plans = [p for p in rescue if p.get('phase') == 'plan']
    starts = [p for p in rescue if p.get('phase') == 'start']
    results = [p for p in rescue if p.get('phase') == 'result']
    nav = [e.get('payload') or {} for e in ev('v2.navmesh')]
    tmpl = [e.get('payload') or {} for e in ev('v2.templates')]
    if not (r174 or rescue or nav or tmpl):
        return
    w('')
    w('## RC174 Zero-shot rescue, templates, edge confidence, the NavMesh watch')
    rs = dict(r174.get('rescue') or {})
    crossed = sum(1 for p in results if p.get('outcome') == 'crossed')
    # RC174b: a summary written before the raid end counts fewer than the events (raid 20261121-214917: 18 vs 21)
    for k, n in (('started', len(starts)), ('crossed', crossed), ('failed', sum(1 for p in results if p.get('outcome') == 'failed')),
                 ('partial', sum(1 for p in results if p.get('outcome') == 'partial'))):
        if rs and (rs.get(k) or 0) < n:
            rs[k] = n
    forced = sum(1 for p in plans if str(p.get('detail') or '').startswith('forced:'))
    w('- Rescue: probes %s, planned %s, started %s, crossed %s, partial %s, failed %s, teleported after a rescue %s, candidate notes %s (forced-failure plans %d)'
      % (rs.get('probes', len(plans)), rs.get('planned', sum(1 for p in plans if p.get('ok'))), rs.get('started', len(starts)), rs.get('crossed', crossed),
         rs.get('partial'), rs.get('failed'), rs.get('teleportedAfter'), rs.get('candidateNotes'), forced))
    started = rs.get('started', len(starts)) or 0
    tele = rs.get('teleportedAfter') or 0
    if started:
        w('- Acceptance: %d rescues (target 20+ forced), %d without a teleport = %.0f %% (target 50 %%+)' % (started, started - tele, 100.0 * (started - tele) / started))
    refused = rs.get('refused') or {}
    if not refused:
        for p in plans:
            if not p.get('ok'):
                k = p.get('refused') or 'unknown'
                refused[k] = refused.get(k, 0) + 1
    if refused:
        w('- Plans refused: ' + ', '.join('%s %s' % (k, v) for k, v in sorted(refused.items(), key=lambda kv: -kv[1])))
    by = {}
    for p in starts:
        k = (p.get('kind') or '?') + ' ' + str(p.get('template') or '-')
        by[k] = by.get(k, 0) + 1
    if by:
        w('- Rescues by action / template: ' + ', '.join('%s %d' % (k, v) for k, v in sorted(by.items())))
    for p in plans[:12]:
        m = p.get('measure') or {}
        w('  - #%s %s %s: %s %s score %s (estimate %s, similarity %s), face %s m, top %s m, thick %s, landing %s, headroom %s, %s'
          % (p.get('edgeId'), p.get('kind'), p.get('detail'), 'plan' if p.get('ok') else 'refused:' + str(p.get('refused')), p.get('strategy'), p.get('score'),
             p.get('estimate'), p.get('similarity'), m.get('face'), m.get('height'), m.get('thickness'), m.get('landingDy'), m.get('headroom'), m.get('collider')))
    t = r174.get('templates') or {}
    built = next((p for p in tmpl if p.get('action') == 'built'), {})
    w('- Templates: library %s (this map %s, maps %s), legacy prior found %s %s, %s ms%s'
      % (t.get('library', built.get('library')), t.get('mapTemplates', built.get('mapTemplates')), t.get('maps', built.get('maps')), t.get('priorsFound', built.get('priorsFound')),
         built.get('priors') or '', t.get('ms', built.get('ms')), (', error ' + str(t.get('error'))) if t.get('error') else ''))
    n = r174.get('navMesh') or {}
    fp = next((p for p in nav if p.get('phase') == 'fingerprint'), {})
    pub = next((p for p in nav if p.get('phase') == 'published'), {})
    w('- NavMesh: fingerprint %s (last %s), changed %s (forced by F12 12 %s), %s ms; checked %s, kept %s, realigned %s, quarantined %s, ends gone %s, new %s, re-proven %s, still downgraded %s'
      % (n.get('fingerprint', fp.get('fingerprint')), fp.get('last'), n.get('changed', fp.get('changed')), n.get('forced', fp.get('forced')), n.get('fingerprintMs', fp.get('ms')),
         n.get('checkedEdges'), n.get('kept'), n.get('realigned'), n.get('quarantined'), n.get('invalidEnds'), n.get('newEdges'), n.get('reproven'), n.get('stillDowngraded')))
    w('- Published links %s, with an end the validator did not find on the NavMesh %s (target 0); confidence %s'
      % (pub.get('published'), n.get('publishedWithoutEnds', pub.get('publishedWithoutEnds')), n.get('confidence') or pub.get('confidence')))
    out['rc174'] = {'rescue': rs or {'plans': len(plans), 'starts': len(starts), 'crossed': crossed}, 'forcedPlans': forced, 'refused': refused,
                    'templates': t or built, 'navMesh': n or fp, 'publishedWithoutEnds': n.get('publishedWithoutEnds', pub.get('publishedWithoutEnds'))}
    w('')

def rc173z1_section(events, w, out):
    """RC173z1 (raid 20261121-174655): Core v2's own files are written on a worker thread in play (every 30 s interval
    write took a 10 - 15 ms frame), the first crossing result of a class is first use and its parts are named (Rejoin #170:
    decide 17.2 ms), the JIT warm-up runs again before any raid."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    z1 = last.get('rc173z1') or {}
    sched = last.get('scheduler') or {}
    writes = [e for e in events if e.get('eventType') in ('v2.ledger', 'v2.candidates') and ((e.get('payload') or {}).get('action') in ('written', 'writeFailed'))]
    bg = [e for e in writes if (e.get('payload') or {}).get('background') is True]
    fg = [e for e in writes if (e.get('payload') or {}).get('background') is False]
    failed = [e for e in writes if (e.get('payload') or {}).get('action') == 'writeFailed']
    # the 5 s frame window around each write: the slowest frame and its top subsystem
    frames = [(e.get('raidTime') or 0, e.get('payload') or {}) for e in ev('perf.frame')]
    spikes = []
    for e in writes:
        t = e.get('raidTime') or 0
        win = next((p for (ft, p) in frames if ft >= t), None)
        if win is not None:
            spikes.append(win.get('maxMs') or 0)
    if not (z1 or writes):
        return
    w('')
    w('## RC173z1 Store files on a worker thread, the first crossing result named, the JIT warm-up')
    st = z1.get('stores') or {}
    w('- Store writes in play on the worker %d, on the caller (raid end) %d, failed %d; writer summary: background %s, foreground %s, replaced %s, dropped %s, failed %s, slowest file %s ms (worker) / %s ms (caller)'
      % (len(bg), len(fg), len(failed), st.get('background'), st.get('foreground'), st.get('replaced'), st.get('dropped'), st.get('failed'), st.get('maxWorkerMs'), st.get('maxCallerMs')))
    if spikes:
        w('- Slowest frame in the 5 s window of each write: max %.1f ms, median %.1f ms (RC173z raid: 10 - 15 ms in every candidates window)'
          % (max(spikes), sorted(spikes)[len(spikes) // 2]))
    jit = z1.get('jit') or sched.get('jit') or {}
    w('- JIT warm-up: started %s, done %s, %s types, %s methods compiled, %s failed, %s ms (on its own thread at plugin load)'
      % (jit.get('started'), jit.get('done'), jit.get('types'), jit.get('prepared'), jit.get('failed'), jit.get('ms')))
    w('- Slowest Core v2 tick %s ms in %s %s: longest section %s %s ms, first use %s (RC173z raid: 17.42 ms, decide 17.211 ms, the first result Rejoin #170)'
      % (sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', sched.get('maxSection'), sched.get('maxSectionMs'), sched.get('maxFirstUse')))
    out['rc173z1'] = {'backgroundWrites': len(bg), 'foregroundWrites': len(fg), 'failedWrites': len(failed), 'stores': st, 'jit': jit,
                      'maxWriteWindowFrameMs': max(spikes) if spikes else None, 'maxSection': sched.get('maxSection'), 'maxSectionMs': sched.get('maxSectionMs')}
    w('')

def rc173z_section(events, w, out):
    """RC173z (raid 20261121-163411): a grant given up to a closer bot carries the turn (Climb #1000009: Ghost and Knight
    handed the grant over 35 times in 30 s, nobody climbed, the player teleported them), a line stops handing its grant
    over after 4 hand-overs without a crossing, the door links are found at the raid start (first Vault: enter.event 77.6 ms)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    z = last.get('rc173z') or {}
    sched = last.get('scheduler') or {}
    # hand-overs per line since a crossing began on it (a yield, or a grant given back on entering the line)
    lineOf, runs, best, firstAt = {}, {}, {}, {}
    for e in events:
        t = e.get('eventType')
        if t not in ('v2.agent.yield', 'v2.agent.queue', 'v2.agent.crossing'):
            continue
        pl = e.get('payload') or {}
        if t == 'v2.agent.crossing':
            ln = lineOf.get(pl.get('edgeId'), pl.get('edgeId'))
            runs[ln] = 0
            continue
        ln = pl.get('line')
        if ln is None:
            continue
        if pl.get('edgeId') is not None:
            lineOf[pl.get('edgeId')] = ln
        if t == 'v2.agent.queue' and not pl.get('grantReturned'):
            continue
        n = runs.get(ln, 0) + 1
        runs[ln] = n
        if n == 1:
            firstAt[ln] = e.get('raidTime') or 0
        if n > best.get(ln, (0, 0, 0))[0]:
            best[ln] = (n, firstAt.get(ln, 0), e.get('raidTime') or 0)
    looping = sorted([(ln, v) for ln, v in best.items() if v[0] >= 4], key=lambda kv: -kv[1][0])
    if not (z or looping or summ):
        return
    w('')
    w('## RC173z The turn goes with the grant, the hand-over limit, door links at the raid start')
    w('- Lines whose grant changed hands 4+ times without a crossing beginning: %d (target 0; RC173y raid: #1000009 35 in 30 s, nobody climbed)' % len(looping))
    for ln, (n, a, b) in looping[:6]:
        w('  - line #%s: %d hand-overs, %.1f - %.1f s' % (ln, n, a, b))
    w('- Summary: turns carried with a yielded grant %s, yields refused by the hand-over limit %s, most hand-overs in one line %s'
      % (z.get('turnsCarried'), z.get('flipHolds'), z.get('maxTransfers')))
    di = z.get('doorIndex') or {}
    rs = ev('perf.raidStart')
    doorsMs = None
    for e in rs[:1]:
        doorsMs = ((e.get('payload') or {}).get('parts') or {}).get('coreV2.doors')
    w('- Door links: found at the raid start %s (%s links, %s ms, raid-start part coreV2.doors %s ms); scans in play %s (target 0), destroyed links dropped %s'
      % (di.get('builtAtStart'), di.get('links'), di.get('ms'), doorsMs, di.get('lazyScans'), di.get('pruned')))
    w('- Slowest Core v2 tick %s ms in %s %s: longest section %s %s ms, first Execute of its class %s (RC173y raid: 79.7 ms, enter.event 77.6 ms at the first Vault #115)'
      % (sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', sched.get('maxSection'), sched.get('maxSectionMs'), sched.get('maxFirstUse')))
    out['rc173z'] = {'loopingLines': len(looping), 'maxHandOvers': max([v[0] for v in best.values()] or [0]), 'turnsCarried': z.get('turnsCarried'),
                     'flipHolds': z.get('flipHolds'), 'doorIndex': di, 'maxSection': sched.get('maxSection'), 'maxSectionMs': sched.get('maxSectionMs')}
    w('')

def rc173y_section(events, w, out):
    """RC173y (raid 20261121-141132): a waiter behind a Walk / Drop holder stays (the step back before the ramp
    WalkThrough #1000025 -> DropDown #1000026), a teammate's chase over the links counts for the teammate rule (Chris, last
    out of #1000016, took the 27.6 m plain round), the Execute entry's parts and first use, the raid start split (340 ms)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    y = last.get('rc173y') or {}
    sched = last.get('scheduler') or {}
    rs = ev('perf.raidStart')
    if not (y or rs):
        return
    w('')
    w("## RC173y Waiters behind the holder, the team's way, Execute-entry parts, raid-start split")
    backs = [e for e in ev('v2.agent.waitSpot') if (e.get('payload') or {}).get('ownLeadIn') and (e.get('payload') or {}).get('spot')]
    w('- Waiters left where they stood behind a Walk / Drop holder %s; walks to a wait spot out of the own link lead-in %d (RC173x raid: 25, the ramp #1000025 four of them)'
      % (y.get('waitsBehindHolder'), len(backs)))
    for e in backs[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s: %.2f m to the spot' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('distance') or 0))
    chased = {}
    for e in ev('v2.trail.chase'):
        pl = e.get('payload') or {}
        if pl.get('episode') is not None: chased.setdefault(pl.get('episode'), set()).add(nick(e))
    longSkips = []
    for e in ev('v2.trail.skip'):
        pl = e.get('payload') or {}
        pn = pl.get('plain') or {}
        others = chased.get(pl.get('episode'), set()) - {nick(e)}
        if others and (pn.get('length') or 0) > (pn.get('trail') or 0) + 1.0:
            longSkips.append((e, pn, others))
    mates = [e for e in ev('v2.trail.teammate') if (e.get('payload') or {}).get('chased')]
    w('- Skips refused because a teammate chased the step over the links %s (events %d); plain rounds > trail + 1 m taken after a teammate chased the same step %d (target 0; RC173x raid: 1, Chris ep 20 27.6 / 21.8 m)'
      % (y.get('teammateChaseHolds'), len(mates), len(longSkips)))
    for e, pn, others in longSkips[:6]:
        w('  - %.1f s %s ep %s: plain %s m vs trail %s m (chased by %s)' % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('episode'), pn.get('length'), pn.get('trail'), ', '.join(sorted(others))))
    w('- Slowest Core v2 tick %s ms in %s %s: longest section %s %s ms, first Execute of its class this game session %s (RC173x raid: 91.0 ms, decide 90.7 ms, first Vault)'
      % (sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', sched.get('maxSection'), sched.get('maxSectionMs'), sched.get('maxFirstUse')))
    for e in rs[:3]:
        pl = e.get('payload') or {}
        parts = pl.get('parts') or {}
        top = sorted(parts.items(), key=lambda kv: -(kv[1] or 0))[:6]
        w('- Raid start %.1f ms (%s): longest %s %.1f ms, unmeasured %.1f ms; parts %s (RC173x raid: raidStart 339.5 ms in one block)'
          % (pl.get('totalMs') or 0, pl.get('map'), pl.get('top'), pl.get('topMs') or 0, pl.get('unmeasuredMs') or 0, ', '.join('%s %.1f' % (k, v or 0) for k, v in top)))
    if not rs:
        w('- Raid start split: no perf.raidStart event (RC173y not running?)')
    out['rc173y'] = {'waitsBehindHolder': y.get('waitsBehindHolder'), 'ownLeadInSpots': len(backs), 'teammateChaseHolds': y.get('teammateChaseHolds'),
                     'longSkipsAfterChase': len(longSkips), 'maxSection': sched.get('maxSection'), 'maxFirstUse': sched.get('maxFirstUse'),
                     'raidStart': (rs[0].get('payload') if rs else None)}
    w('')

def rc173x_section(events, w, out):
    """RC173x (raid 20261121-131021): Approach progress on the route or the straight line (Chris #170 approachStalled while
    coming in), group-yield paths walk off a body they start on (four followers stacked at the raid start, 3 s of groupNoSpot),
    the plugin update's hosts / scan / raid start measured with the worst frame split (477.8 ms frame, ~370 ms unmeasured),
    the slowest Core v2 tick's section (76.2 ms first Vault, EFT's call 0.88 ms)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    x = last.get('rc173x') or {}
    sched = last.get('scheduler') or {}
    perf = ev('perf.frame')
    stalls = [e for e in ev('v2.agent.failure') if (e.get('payload') or {}).get('reason') == 'approachStalled']
    groups = [(e.get('payload') or {}) for e in ev('yield.group')]
    nospot = [e for e in ev('yield.noSpot') if (e.get('payload') or {}).get('lastRejection') == 'groupNoSpot']
    if not (x or any(((e.get('payload') or {}).get('worst')) for e in perf)):
        return
    w('')
    w('## RC173x Approach progress, stacked group yields, frame split, tick sections')
    w('- Approach progress seen on the straight line only %s; approachStalled %d (RC173w raid: 1, Chris #170 0.66 m closer)'
      % (x.get('approachStraightProgress'), len(stalls)))
    for e in stalls[:6]:
        pl = e.get('payload') or {}
        ap = pl.get('approach') or {}
        w('  - %.1f s %s #%s: %.2f m to staging (best on the route %s, left %s)'
          % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), ap.get('toStaging') or 0, ap.get('best'), (ap.get('route') or {}).get('left')))
    ov = sum(g.get('overlapStarts') or 0 for g in groups)
    stuck = [g for g in groups if (g.get('withoutSpot') or 0) > 1 and (g.get('movers') or 0) == 0]
    w('- Group yields that walked off a teammate they started on %s (summary %s); plans where nobody could move and 2+ had no spot %d; groupNoSpot %d (RC173w raid: 36 in 3 s at the raid start)'
      % (ov, x.get('groupOverlapMoves'), len(stuck), len(nospot)))
    worst = None
    for e in perf:
        pl = e.get('payload') or {}
        wo = pl.get('worst') or {}
        if wo and (worst is None or (wo.get('ms') or 0) > (worst[1].get('ms') or 0)):
            worst = (e.get('raidTime') or 0, wo, pl.get('subsystems') or {})
    if worst:
        t, wo, subs = worst
        w('- Worst frame %.1f ms (window to %.1f s): largest %s %.1f ms, unmeasured %.1f ms (RC173w raid: 477.8 ms, about 370 ms unmeasured)'
          % (wo.get('ms') or 0, t, wo.get('top'), wo.get('topMs') or 0, wo.get('unmeasuredMs') or 0))
        for k in ('hosts', 'scan', 'raidStart'):
            mx = max(((((e.get('payload') or {}).get('subsystems') or {}).get(k) or {}).get('maxMs') or 0) for e in perf)
            avg = [(((e.get('payload') or {}).get('subsystems') or {}).get(k) or {}).get('avgMs') for e in perf]
            avg = [a for a in avg if a is not None]
            w('  - %s: worst %.2f ms, mean of 5 s averages %.4f ms' % (k, mx, sum(avg) / len(avg) if avg else 0.0))
    else:
        w('- Worst frame split: no perf.frame worst field (RC173x not running?)')
    w('- Slowest Core v2 tick %s ms in %s %s: longest section %s %s ms (EFT injection slowest %s ms at %s)'
      % (sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', sched.get('maxSection'), sched.get('maxSectionMs'),
         sched.get('maxInjectMs'), sched.get('maxInjectEdge')))
    out['rc173x'] = {'approachStraightProgress': x.get('approachStraightProgress'), 'approachStalled': len(stalls),
                     'groupOverlapMoves': x.get('groupOverlapMoves'), 'groupStuckPlans': len(stuck), 'groupNoSpot': len(nospot),
                     'worstFrame': worst[1] if worst else None, 'maxSection': sched.get('maxSection'), 'maxSectionMs': sched.get('maxSectionMs')}
    w('')

def rc173w_section(events, w, out):
    """RC173w (raid 20261121-115454): other mods' types by full name (the raid-start frame took 1365 ms), a trail step given
    back while the follower's own AI drives it (approachStalled -> ladder -> teleport there), the crowd write rules for Core v2
    PIT followers (Knight circled 8 times in 60 s), EFT's Vault / Climb injection timed (77 ms first Climb), leak route."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    w173 = last.get('rc173w') or {}
    sched = last.get('scheduler') or {}
    own = last.get('ownLogic') or {}
    rel = ev('v2.agent.ownAi')
    vaults = ev('v2.agent.vault')
    inj = [(e.get('payload') or {}).get('injectMs') for e in vaults if (e.get('payload') or {}).get('injectMs') is not None]
    mq = ev('v2.motion.quality')
    circ = [e for e in mq if (e.get('payload') or {}).get('verdict') == 'circling']
    leaks = [e for e in ev('link.leak') if (e.get('payload') or {}).get('action') == 'generalBotCooled']
    if not (w173 or rel or inj):
        return
    w('')
    w('## RC173w Type lookups, own-AI release, crowd rules for Core v2 followers, injection time')
    tl = w173.get('typeLookup') or {}
    w('- Type lookups by full name: %s lookups, %s cached, %s misses, %s ms in all, slowest %s ms (%s) (target: every lookup well under 1 ms; RC173v: raid-start frame 1365 ms)'
      % (tl.get('lookups'), tl.get('cached'), tl.get('misses'), tl.get('totalMs'), tl.get('maxMs'), tl.get('slowest')))
    w('- Slowest Core v2 tick %s ms in %s %s; compiled ahead %s (RC173w: not started)'
      % (sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', (sched.get('jit') or {}).get('started')))
    w('- Trail steps given back to the own AI %s, not handed while it drove %s (target: no approachStalled -> teleport under an own AI)'
      % (w173.get('ownAiReleases'), w173.get('ownAiAssignRefused')))
    by = {}
    for e in rel:
        pl = e.get('payload') or {}
        k = '%s in %s' % (pl.get('logic'), pl.get('state'))
        by[k] = by.get(k, 0) + 1
    if by:
        w('  - ' + ', '.join('%s %d' % kv for kv in sorted(by.items(), key=lambda kv: -kv[1])))
    w('- Watchdog soft waits on the own AI (ticks, from the summary) %s' % own.get('watchdogSoft'))
    w('- Crowd write refusals for Core v2 followers %s, of them a way through the standing player %s'
      % (w173.get('crowdRefusals'), w173.get('restThroughPlayer')))
    drivers = {}
    for e in circ:
        pl = e.get('payload') or {}
        crowd = pl.get('crowd')
        if crowd:
            k = 'crowd ' + crowd
        elif pl.get('agent') and not str(pl.get('agent')).startswith('Idle'):
            k = 'BT agent'
        elif pl.get('logic') == 'follow':
            k = 'PIT follow'
        else:
            k = 'own AI ' + str(pl.get('logic'))
        drivers[k] = drivers.get(k, 0) + 1
    w('- Circling windows %d: %s (target: none under crowd yield / rest; RC173v raid: Knight 8)' % (len(circ), ', '.join('%s %d' % kv for kv in sorted(drivers.items())) or 'none'))
    if inj:
        w('- EFT Vault / Climb injection: %d calls, slowest %.3f ms (scheduler: %s ms at %s), first %.3f ms (RC173v raid: first Climb tick 77 ms)'
          % (len(inj), max(inj), sched.get('maxInjectMs'), sched.get('maxInjectEdge'), inj[0]))
    else:
        w('- EFT Vault / Climb injection: no Vault / Climb this raid')
    for e in leaks[:6]:
        c = (e.get('payload') or {}).get('context') or {}
        w('  - leak %.1f s %s #%s: agent %s, route over the link %s, last scan over the link %s'
          % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('edgeId'), c.get('agent'), c.get('routeUsesLink'), c.get('lastScanUsedLink')))
    out['rc173w'] = {'typeLookup': tl, 'ownAiReleases': w173.get('ownAiReleases'), 'ownAiAssignRefused': w173.get('ownAiAssignRefused'),
                     'crowdRefusals': w173.get('crowdRefusals'), 'restThroughPlayer': w173.get('restThroughPlayer'),
                     'circlingByDriver': drivers, 'injectMaxMs': max(inj) if inj else None, 'generalLeaks': len(leaks)}
    w('')

def rc173v_section(events, w, out):
    """RC173v (raid 20261121-103534): the watchdog waits softly while a follower's own AI drives it (4 teleports there, all
    after a fight), idle general bots within 20 m of a link scan every 0.1 s (3 far leaks there at 0.5 s), Core v2 code
    compiled ahead of the first crossing (74 - 80 ms first-Vault / first-door spikes), and a general bot's leak context."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    own = last.get('ownLogic') or {}
    sched = last.get('scheduler') or {}
    wd = ev('v2.watchdog')
    tele = [e for e in wd if (e.get('payload') or {}).get('action', '').startswith('teleport')]
    soft = [e for e in wd if str((e.get('payload') or {}).get('exemptionDetail') or '').startswith('ownLogic:')]
    leaks = ev('link.leak')
    mq = ev('v2.motion.quality')
    circ = [e for e in mq if (e.get('payload') or {}).get('verdict') == 'circling']
    if not (own or wd or leaks or circ or sched.get('jit')):
        return
    w('')
    w('## RC173v Own-AI watchdog wait, scans near a link, compiled ahead, leak context')
    w('- Own logic (BigBrain active logic): %s' % (', '.join('%s %s' % kv for kv in own.items()) or 'none (pre-RC173v log)'))
    w('- Watchdog teleports %d (target 0 while the own AI drives; raid 20261121-103534: 4, all in a post-fight linger / hold); watchdog lines waiting on the own AI %d'
      % (len(tele), len(soft)))
    for e in tele[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s teleported after %.1f s, leader %.1f m, exemption %s' % (e.get('raidTime') or 0, nick(e), pl.get('unhealthyFor') or 0,
          pl.get('leaderDistance') or 0, pl.get('exemptionDetail')))
    by = {}
    for e in soft:
        k = str((e.get('payload') or {}).get('exemptionDetail'))
        by[k] = by.get(k, 0) + 1
    if by:
        w('  - waited on: ' + ', '.join('%s %d' % kv for kv in sorted(by.items(), key=lambda kv: -kv[1])))
    w('- Scheduler: near-link scans %s, slowest tick %s ms in %s %s; compiled ahead %s'
      % (sched.get('nearLinkScans'), sched.get('maxMs'), sched.get('maxState'), sched.get('maxEdge') or '', sched.get('jit')))
    gl = [e for e in leaks if (e.get('payload') or {}).get('action') == 'generalBotCooled']
    w('- General bot leaks %d (target 0; raid 20261120-223650 had none, raid 20261121-103534: 3 at 228 - 800 m)' % len(gl))
    for e in gl[:6]:
        pl = e.get('payload') or {}
        c = pl.get('context') or {}
        w('  - %.1f s %s #%s %s: agent %s, last scan %s s ago, %s m from the player, route %s over the link %s, logic %s'
          % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), c.get('agent'), c.get('sinceScan'), c.get('playerMetres'),
             c.get('route'), c.get('routeUsesLink'), c.get('logic')))
    drivers = {}
    for e in circ:
        pl = e.get('payload') or {}
        if 'logic' not in pl:
            continue
        k = 'BT agent' if pl.get('agent') and not str(pl.get('agent')).startswith('Idle') else ('PIT follow' if pl.get('logic') == 'follow' else 'own AI ' + str(pl.get('logic')))
        drivers[k] = drivers.get(k, 0) + 1
    w('- Circling windows %d by driver: %s (target: 0 under the BT agent or PIT follow)' % (len(circ), ', '.join('%s %d' % kv for kv in drivers.items()) or 'n/a (pre-RC173v log)'))
    out['rc173v'] = {'ownLogic': own, 'watchdogTeleports': len(tele), 'ownLogicWaits': len(soft), 'generalLeaks': len(gl),
                     'nearLinkScans': sched.get('nearLinkScans'), 'jit': sched.get('jit'), 'circlingByDriver': drivers}
    w('')

def rc173u_section(events, w, out):
    """RC173u: the agent scheduler (idle general bots on a distance schedule, per-frame budget, tick times), the
    TraversalApi v3 move guard (a suspended mover's own Player.Move writes), and circling windows split by cause:
    raid 20261120-223650 had two at the raid start (90.8 s / 92.2 s) where every follower spawned on one spot 0.47 m
    from the player and the bodies pushed apart (nearBody 1.5 s) - EFT / PIT, not a crossing."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    sched = last.get('scheduler') or {}
    movers = ((last.get('rc173l') or {}).get('movers') or {})
    guard = movers.get('moveGuard') or {}
    perf = ev('perf.frame')
    first_begin = {}
    for e in ev('v2.pit.begin'):
        first_begin.setdefault(nick(e), e.get('raidTime') or 0)
    circ = [e for e in ev('v2.motion.quality') if (e.get('payload') or {}).get('verdict') == 'circling']
    yields = {}
    for e in ev('yield.start') + ev('yield.contact'):
        yields.setdefault(nick(e), []).append(e.get('raidTime') or 0)
    spawn, yielded, other = [], [], []
    for e in circ:
        pl = e.get('payload') or {}
        t = e.get('raidTime') or 0
        t0 = first_begin.get(nick(e))
        if t0 is not None and t - t0 <= 10.0 and (pl.get('nearBody') or 0) >= 1.0:
            spawn.append(e)
        elif any(t - 3.5 <= y <= t for y in yields.get(nick(e), [])):
            yielded.append(e)   # stepping aside for a body running into it (collision yield) inside the window
        else:
            other.append(e)
    writes = ev('v2.api.moverWrites')
    if not (sched or perf or circ or guard):
        return
    w('')
    w('## RC173u Agent scheduler, API move guard, circling by cause')
    w('- Scheduler: %s' % (', '.join('%s %s' % kv for kv in sched.items()) or 'none (pre-RC173u log)'))
    if perf:
        cv = [((e.get('payload') or {}).get('subsystems') or {}).get('coreV2') or {} for e in perf]
        avg = sum(c.get('avgMs') or 0 for c in cv) / len(cv)
        w('- perf.frame coreV2: %d windows, mean of averages %.3f ms, worst frame %.1f ms (target: average <= 1 ms, p99 <= 2 ms with 20+ bots)'
          % (len(perf), avg, max(c.get('maxMs') or 0 for c in cv)))
    w('- API move guard: %s; movers disabled for writing while suspended %d' % (
        (', '.join('%s %s' % kv for kv in guard.items()) or 'no registered mover'), len(writes)))
    for e in writes[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s mover %s: refused %s, counted %s' % (e.get('raidTime') or 0, nick(e), pl.get('id'), pl.get('refused'), pl.get('violations')))
    w('- Circling windows %d: at the raid start among stacked spawns %d (EFT / PIT), stepping aside for a body (collision yield) %d, others %d (target 0)'
      % (len(circ), len(spawn), len(yielded), len(other)))
    for e in other[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s turned %s (net %s), %s m/s, side %s s, near body %s s, at %s' % (
            e.get('raidTime') or 0, nick(e), pl.get('turned'), pl.get('turnNet'), pl.get('speed'), pl.get('sideInput'), pl.get('nearBody'), pl.get('at')))
    out['rc173u'] = {'scheduler': sched, 'moveGuard': guard, 'moverWrites': len(writes), 'circling': len(circ), 'circlingSpawn': len(spawn), 'circlingYield': len(yielded), 'circlingOther': len(other)}
    w('')

def rc173t_section(events, w, out):
    """RC173t: raid 20261120-223650 (bigmap). Temporary WalkThrough #1000004: the lane stepped 0.37 m back to a breadcrumb
    recorded before the passage (a 156-degree hairpin); Ghost turned 411 degrees and stalled. WalkThrough #200 handed over to
    Jump #89 and rejoined for 0.32 s: BotMover snapped Leon 1.23 m and Ghost 1.58 m back.
    Acceptance: circled Walk crossings 0, snap-backs after a hand-over 0, route hand-overs chained."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    o = last.get('rc173t') or {}
    begins = [e for e in ev('v2.agent.crossing') if (e.get('payload') or {}).get('cls') == 'Walk']
    dropped = [e for e in begins if (((e.get('payload') or {}).get('lane') or {}).get('backtracksDropped') or 0) > 0]
    results = ev('v2.agent.result')
    walk_results = [e for e in results if (e.get('payload') or {}).get('cls') == 'Walk']
    circled = [e for e in walk_results if ((e.get('payload') or {}).get('turned') or {}).get('circled')]
    chained = [e for e in results if (e.get('payload') or {}).get('chained') == 'routeHandoff']
    handoffs = [e for e in walk_results if (e.get('payload') or {}).get('completion') == 'handoff']
    snaps = ev('v2.agent.snapBack')
    if not (o or begins):
        return
    w('')
    w('## RC173t No step back inside a Walk lane, route hand-over chains')
    w('- Summary rc173t: %s' % (', '.join('%s %s' % kv for kv in o.items()) or 'none'))
    w('- Walk crossings %d, lanes with step-back points dropped %d (rule 1); circled Walk crossings %d (target 0; raid 20261120-223650: #1000004 Ghost 411 degrees)'
      % (len(begins), len(dropped), len(circled)))
    for e in dropped[:8]:
        pl = e.get('payload') or {}
        ln = pl.get('lane') or {}
        w('  - %.1f s %s #%s dropped %s (points %s, learned %s, hairpins %s)' % (
            e.get('raidTime') or 0, nick(e), pl.get('edgeId'), ln.get('backtracksDropped'), ln.get('points'), ln.get('learned'), ln.get('hairpinsRemoved')))
    for e in circled[:8]:
        pl = e.get('payload') or {}
        tr = pl.get('turned') or {}
        w('  - circled: %.1f s %s #%s %s, max %s, net %s, %s s' % (
            e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), tr.get('max'), tr.get('net'), pl.get('seconds')))
    w('- Walk hand-overs %d, chained straight into the published run-up link %d (rule 2; refused %s); snap-backs %d (target 0; raid 20261120-223650: #200 -> #89 twice)'
      % (len(handoffs), len(chained), o.get('routeChainsRefused'), len(snaps)))
    for e in chained[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s -> #%s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('handoff')))
    for e in snaps[:8]:
        pl = e.get('payload') or {}
        w('  - snap: %.1f s %s #%s %s m, towardStaging %s, +%s s after the hand-over' % (
            e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('jump'), pl.get('towardStaging'), pl.get('sinceHandover')))
    out['rc173t'] = {'walkCrossings': len(begins), 'lanesDropped': len(dropped), 'circled': len(circled), 'handoffs': len(handoffs),
                     'routeChained': len(chained), 'snapBacks': len(snaps), 'summary': o}
    w('')

def rc173s_section(events, w, out):
    """RC173s: raid 20261120-211118 (bigmap). Jump #89 beside Vault #126 at the top of ramp #197: Knight walked back down the
    ramp three times (up to 6 m) through the bots waiting for #126 on their own line; Chris at Jump #88 ran past the window in
    the Run state and walked back twice; the bots waiting past DropDown #1000039's staging point stepped back before every drop.
    Acceptance: jump corrections (walk-backs) 0, out-of-range Jumps go over the stand-in at once, Sprint jumps may take off in
    the Run state, Jump / Drop approaches end in place, #89 / #126 share a line (no pathChanged between them)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    o = last.get('rc173s') or {}
    def is_jump(p):
        return (p.get('cls') == 'Jump') or (p.get('kind') == 'Jump')
    standins = ev('v2.agent.jumpStandIn')
    takeoffs = ev('v2.agent.jump')
    run_takeoffs = [e for e in takeoffs if (e.get('payload') or {}).get('runTakeoff')]
    walked = [e for e in takeoffs if ((e.get('payload') or {}).get('corrections') or 0) > 0]
    fails = [e for e in ev('v2.agent.failure') if is_jump(e.get('payload') or {})]
    fail_walked = [e for e in fails if (((e.get('payload') or {}).get('jump') or {}).get('corrections') or 0) > 0]
    begins = [e for e in ev('v2.agent.crossing') if is_jump(e.get('payload') or {})]
    out_of_range = [e for e in begins if ((e.get('payload') or {}).get('jump') or {}).get('outOfRange')]
    path_changed = [e for e in ev('v2.agent.release') if (e.get('payload') or {}).get('reason') == 'pathChanged']
    if not (o or standins or takeoffs):
        return
    w('')
    w('## RC173s Forward-only Jump, stand-in first, in-place starts')
    w('- Summary rc173s: %s' % (', '.join('%s %s' % kv for kv in o.items()) or 'none'))
    w('- Jump takeoffs %d, in the Run state (Sprint jump, rule 2) %d, with corrections (walk-backs) %d (target 0; raid 20261120-211118: #89 Knight 3, #88 Chris 2)'
      % (len(takeoffs), len(run_takeoffs), len(walked)))
    for e in takeoffs[:10]:
        pl = e.get('payload') or {}
        tk = pl.get('takeoff') or {}
        w('  - %.1f s %s #%s %s ok %s: speed %s, state %s, runTakeoff %s, standIn %s, corrections %s' % (
            e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('gait'), pl.get('ok'), tk.get('speed'), tk.get('state'),
            pl.get('runTakeoff'), pl.get('standIn'), pl.get('corrections')))
    w('- Jumps that went over the stand-in link at once (out of range, rule 3): %d events (summary %s)' % (len(standins), o.get('jumpStandInsFirst')))
    for e in standins[:10]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s -> #%s %s (%s; forward %s, lateral %s, along %s m/s)' % (
            e.get('raidTime') or 0, nick(e), pl.get('from'), pl.get('to'), pl.get('kind'), pl.get('why'), pl.get('forward'), pl.get('lateral'), pl.get('speedAlong')))
    w('- Jump crossings started out of range: %d (%s)' % (len(out_of_range), ', '.join(sorted(set(
        str(((e.get('payload') or {}).get('jump') or {}).get('outOfRange')) for e in out_of_range))) or '-'))
    reasons = {}
    for e in fails:
        pl = e.get('payload') or {}
        k = '%s:%s' % (pl.get('reason'), ((pl.get('jump') or {}).get('takeoffBlock') or (pl.get('jump') or {}).get('outOfRange') or '-'))
        reasons[k] = reasons.get(k, 0) + 1
    w('- Jump failures %d (with walk-backs %d, target 0): %s' % (len(fails), len(fail_walked), ', '.join('%s %d' % kv for kv in sorted(reasons.items(), key=lambda kv: -kv[1])) or 'none'))
    w('- Approaches ended in place: Jump %s, Drop past its staging point %s; short Jump approach points %s (raid 20261120-211118: every queued #1000039 drop stepped back 0.25 m)'
      % (o.get('jumpInPlaceStarts'), o.get('dropAheadStarts'), o.get('jumpShortApproaches')))
    w('- Stand-in routes kept (route over the replaced Jump, no pathChanged) %s; stand-in holders not counted as a run-up %s' % (o.get('standInRoutesKept'), o.get('standInHoldsSkipped')))
    w('- pathChanged releases: %d (raid 20261120-211118: #126 bounced in Queue)' % len(path_changed))
    for e in path_changed[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s in %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('state')))
    out['rc173s'] = {'takeoffs': len(takeoffs), 'runTakeoffs': len(run_takeoffs), 'walkBacks': len(walked) + len(fail_walked), 'standInsFirst': len(standins),
                     'outOfRange': len(out_of_range), 'jumpFailures': len(fails), 'pathChanged': len(path_changed), 'summary': o}
    w('')

def rc173r_section(events, w, out):
    """RC173r: raid 20261120-195407 (bigmap). WalkThrough #1000030 -> DropDown #1000031: Chris walked the ramp onto Leon
    waiting on the drop's staging point; Leon gave Chris (behind it) its turn and then blocked Chris from the drop's lane
    (queueStalled x2). Vault #126: Knight / Leon came off #197 sprinting although braked (another writer re-enabled sprint).
    Acceptance: queueStalled 0, behind-bodies ignored, exit holds, sprint-guard refusals by writer, #126 vault corrections."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    o = last.get('rc173r') or {}
    behind = ev('v2.agent.behindIgnored')
    holds = ev('v2.agent.exitHold')
    stalled = [e for e in ev('v2.agent.failure') if (e.get('payload') or {}).get('reason') == 'queueStalled']
    turns = ev('v2.agent.queueTurn')
    vaults = ev('v2.agent.vault')
    fixed = [e for e in vaults if ((e.get('payload') or {}).get('corrections') or 0) > 0]
    if not (o or behind or holds):
        return
    sg = o.get('sprintGuard') or {}
    w('')
    w('## RC173r Bodies behind the staging point, exit holds, sprint guard')
    w('- Crossings that did not wait for a body behind them: %d events (summary %s)' % (len(behind), o.get('behindBodiesIgnored')))
    for e in behind[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s (index %s, %s m from staging)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), pl.get('index'), pl.get('distanceToStaging')))
    w('- Links held at their entry while a teammate waited on the exit: %d events (summary %s)' % (len(holds), o.get('exitHolds')))
    for e in holds[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s held for the waiter at #%s (%s m from staging)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), pl.get('waiterEdge'), pl.get('distanceToStaging')))
    w('- queueStalled failures: %d; turns given %d (raid 20261120-195407: 2 queueStalled at #1000031 after a turn to the body behind)' % (len(stalled), len(turns)))
    w('- Sprint guard: installed %s, patches %s, sprint-on writes refused %s, by %s' % (sg.get('installed'), sg.get('patches'), sg.get('refused'), sg.get('refusedBy')))
    w('- Vault / Climb injections after corrections: %d of %d (raid 20261120-195407: 2, #126 Knight / Leon off #197 sprinting)' % (len(fixed), len(vaults)))
    for e in fixed[:6]:
        pl = e.get('payload') or {}
        en = pl.get('entry') or {}
        w('  - %.1f s %s #%s corrections %s, sprinting %s, speed %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('corrections'), en.get('sprinting'), en.get('speed')))
    out['rc173r'] = {'behindIgnored': len(behind), 'exitHolds': len(holds), 'queueStalled': len(stalled), 'sprintRefused': sg.get('refused'), 'vaultCorrections': len(fixed), 'summary': o}
    w('')

def rc173q_section(events, w, out):
    """RC173q: raid 20261120-170237 (bigmap). Vault #1000006 / DropDown #1000033: the first in line was body-blocked by a
    teammate waiting behind it (3 queueStalled). WalkThrough #197: the watchdog teleported Chris after 20 s in a line that
    moved. Acceptance: turns given, queueStalled, watchdog releases of a waiting agent (livenessTeleport / livenessKick)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    o = last.get('rc173q') or {}
    turns = ev('v2.agent.queueTurn')
    stalled = [e for e in ev('v2.agent.failure') if (e.get('payload') or {}).get('reason') == 'queueStalled']
    released = [e for e in ev('v2.agent.release') if str((e.get('payload') or {}).get('reason') or '').startswith('liveness')]
    if not (o or turns or stalled or released):
        return
    w('')
    w('## RC173q Blocking teammate goes first, watchdog and a moving line')
    w('- Turns given to a teammate blocking the staging point: %d events (summary %s, admission %s)' % (len(turns), o.get('turnsGiven'), o.get('admissionTurnsGiven')))
    for e in turns[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s (index %s, %s m from staging)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), pl.get('index'), pl.get('distanceToStaging')))
    w('- queueStalled failures: %d (raid 20261120-170237: 3, all a body-blocked first in line)' % len(stalled))
    w('- Agents released by the watchdog: %d (raid 20261120-170237: 1, Chris in line at #197); watchdog ticks that left a moving line to the agent %s' %
      (len(released), o.get('watchdogLineHoldTicks')))
    for e in released[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s in %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('reason'), pl.get('state')))
    out['rc173q'] = {'turnsGiven': len(turns), 'queueStalled': len(stalled), 'watchdogReleases': len(released), 'summary': o}
    w('')

def rc173p_section(events, w, out):
    """RC173p: raid 20261120-153333 (bigmap). WalkThrough #197 -> Vault #126: Leon / Knight left the passage sprinting 1 m
    before the vault point, ran through the entry window and walked back (401 / 398 degrees). PhysicalCorridor #1000046 ->
    Jump #88: Chris / Ghost reached the Sprint jump's takeoff in the Run state, ran past and walked back (355 / 901 degrees).
    Acceptance: passages sprinting into Sprint jumps and braking into run-ins, Sprint takeoffs not in the Sprint state,
    Vault / Climb entries with corrections, Jump takeoff blocks by gait."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    o = last.get('rc173p') or {}
    takeoffs = [(e.get('payload') or {}) for e in ev('v2.agent.jump')]
    sprint_ok = [t for t in takeoffs if t.get('ok') and t.get('gait') == 'Sprint']
    sprint_not = [t for t in sprint_ok if ((t.get('takeoff') or {}).get('state') or '') != 'Sprint']
    jcorr = [t for t in takeoffs if t.get('ok') and (t.get('corrections') or 0) > 0]
    vaults = [(e.get('payload') or {}) for e in ev('v2.agent.vault')]
    vcorr = [v for v in vaults if (v.get('corrections') or 0) > 0]
    gait_blocks = 0
    for e in ev('v2.agent.failure'):
        j = (e.get('payload') or {}).get('jump') or {}
        gait_blocks += int((j.get('blocks') or {}).get('gait') or 0)
    if not (o or takeoffs or vaults):
        return
    w('')
    w('## RC173p Passage gait into run-up links')
    w('- Passages run at a sprint into a Sprint jump: %s; braked into a Vault / Climb run-in: %s' % (o.get('passageSprints'), o.get('runInBrakes')))
    w('- Sprint-jump takeoffs %d, not in the Sprint state %d; takeoffs after corrections %d; failed jumps blocked by gait %d frames' %
      (len(sprint_ok), len(sprint_not), len(jcorr), gait_blocks))
    for t in jcorr[:6]:
        w('  - #%s %s: corrections %s, state %s, speed %s m/s' % (t.get('edgeId'), t.get('gait'), t.get('corrections'),
                                                                 (t.get('takeoff') or {}).get('state'), (t.get('takeoff') or {}).get('speed')))
    w('- Vault / Climb injections %d, after corrections %d (raid 20261120-153333: #126 Leon / Knight walked back after running through the window)' %
      (len(vaults), len(vcorr)))
    for v in vcorr[:6]:
        en = v.get('entry') or {}
        w('  - #%s %s: corrections %s, sprinting %s, speed %s, forward %s' % (v.get('edgeId'), v.get('strategy'), v.get('corrections'),
                                                                          en.get('sprinting'), en.get('speed'), en.get('forward')))
    out['rc173p'] = {'sprintTakeoffs': len(sprint_ok), 'sprintTakeoffsNotSprinting': len(sprint_not), 'jumpCorrections': len(jcorr),
                     'vaults': len(vaults), 'vaultCorrections': len(vcorr), 'gaitBlockFrames': gait_blocks, 'summary': o}
    w('')

def rc173o_section(events, w, out):
    """RC173o: raid 20261120-143844 (bigmap). Climb #1000041 / #1000046: a bot granted the crossing went back to the line and
    kept the grant; the first in line waited for it 20+ s and the others were teleported (queueStalled). PhysicalCorridor
    #1000065: the bot behind a head held for Jump #88 stalled. DropDown #1000031: a body 3.2 m down was teleported back up.
    Acceptance: grants given back, waiters behind a moving line, queueStalled and teleports, Drop failures on the exit side."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    o = last.get('rc173o') or {}
    queues = ev('v2.agent.queue')
    returned = [e for e in queues if (e.get('payload') or {}).get('grantReturned')]
    fails = ev('v2.agent.failure')
    stalled = [e for e in fails if (e.get('payload') or {}).get('reason') == 'queueStalled']
    results = ev('v2.agent.result')
    tele = [e for e in results if 'teleport' in str((e.get('payload') or {}).get('reason') or '')]
    tele_stalled = [e for e in tele if 'queueStalled' in str((e.get('payload') or {}).get('reason') or '')]
    drop_fail = [e for e in fails if (e.get('payload') or {}).get('cls') == 'Drop' and (e.get('payload') or {}).get('failure') == 'Attempted']
    if not (o or returned or stalled or tele or drop_fail):
        return
    w('')
    w('## RC173o Crossing grants given back in line, the line behind moves, drops kept below')
    w('- Grants given back on entering the line: %d events (summary agents %s, admission %s); waiters behind a moving line: %s' %
      (len(returned), o.get('grantsReturned'), o.get('admissionGrantsReturned'), o.get('lineMoving')))
    for e in returned[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s (%s, index %s, %s m from staging)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), pl.get('reason'), pl.get('index'), pl.get('distanceToStaging')))
    w('- queueStalled failures: %d; teleports %d, of them after queueStalled %d (raid 20261120-143844: 23 queueStalled, 7 teleports, 5 after queueStalled)' %
      (len(stalled), len(tele), len(tele_stalled)))
    for e in tele[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), pl.get('reason')))
    w('- Drop failures inside the crossing: %d; on the exit side while airborne %s; teleports kept on the floor below %s' %
      (len(drop_fail), o.get('dropAirborneExitSides'), o.get('dropTeleportsKeptBelow')))
    for e in drop_fail[:6]:
        pl = e.get('payload') or {}
        d = pl.get('drop') or {}
        w('  - %.1f s %s #%s %s side %s (phase %s, fall %s m)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('reason'), pl.get('side'), d.get('phase'), d.get('fall')))
    out['rc173o'] = {'grantsReturned': len(returned), 'queueStalled': len(stalled), 'teleports': len(tele), 'teleportsAfterQueueStalled': len(tele_stalled),
                     'dropFailures': len(drop_fail), 'summary': o}
    w('')

def rc173n_section(events, w, out):
    """RC173n: raid 20261120-133137 (bigmap). Jump #89 / #88: the followers waited in place in the Jump's run-up (the end of
    the passage before it), the jumper walked back and forth (971 degrees) or could not sprint, the first in line could not
    start past a body on the staging point; Jump 11 / 16, 5 teleports. Acceptance: Jump crossings and teleports, waiters
    moved out of the run-up, retreats, passages held at their entry, Vault / Climb stand-ins (ladder / line split)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    n = last.get('rc173n') or {}
    holds = ev('v2.agent.runUpHold')
    retreats = [e for e in ev('v2.agent.waitSpot') if (e.get('payload') or {}).get('source') == 'retreat']
    alts = ev('v2.agent.alternate')
    jumps = [e for e in ev('v2.agent.result') if (e.get('payload') or {}).get('cls') == 'Jump']
    jok = [e for e in jumps if (e.get('payload') or {}).get('outcome') == 'crossed']
    jtele = [e for e in jumps if 'teleport' in str((e.get('payload') or {}).get('reason') or '')]
    circled = [e for e in jumps if ((e.get('payload') or {}).get('turned') or {}).get('circled')]
    if not (n or holds or retreats or alts or jumps):
        return
    w('')
    w('## RC173n Jump run-up clearance and stand-in links')
    w('- Jump results: %d crossed of %d, teleported %d, circled %d (raid 20261120-133137: 11 of 16, 5 teleports with #89 / #88)' % (len(jok), len(jumps), len(jtele), len(circled)))
    w('- Passages held at their entry while the Jump at their exit was busy: %d (summary %s)' % (len(holds), n.get('runUpHolds')))
    for e in holds[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s held for Jump #%s (%s m from its staging point)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('kind'), pl.get('ahead'), pl.get('distanceToStaging')))
    w('- Waiters sent out of the run-up: %s; retreats (back / aside): %d (summary %s, none found %s)' % (n.get('runUpWaitsOut'), len(retreats), n.get('runUpRetreats'), n.get('retreatsRefused')))
    for e in retreats[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s index %s to %s m away (run-up %s, other lane %s)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('index'), pl.get('distance'), pl.get('runUp'), pl.get('otherLane')))
    w('- Stand-in links: %d (from a Jump %s, line splits %s, trail steps moved %s)' % (len(alts), n.get('runUpStandIns'), n.get('lineSplits'), n.get('trailStandIns')))
    for e in alts[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s -> #%s %s (%s, trail %s)' % (e.get('raidTime') or 0, nick(e), pl.get('from'), pl.get('to'), pl.get('kind'), pl.get('reason'), pl.get('trail')))
    out['rc173n'] = {'jumps': len(jumps), 'jumpsCrossed': len(jok), 'jumpTeleports': len(jtele), 'jumpsCircled': len(circled), 'holds': len(holds),
                     'retreats': len(retreats), 'standIns': len(alts), 'summary': n}
    w('')

def rc173m_section(events, w, out):
    """RC173m: raid 20261120-121921 (bigmap). Followers already 1.4 - 2.6 m inside WalkThrough #222 were walked back to its
    staging point (turned, approachStalled, Restage, Knight teleported); RetrySame steps ran out while the bot waited in the
    line (Knight #222, Ghost #89) and ended in a teleport; Ghost's queue hit the 10 s hard limit behind Knight's 13 s Jump
    crossing. Acceptance: Walk starts inside the passage, recovery steps ended in line ("requeued"), queue seconds behind a
    crossing, agent teleports, queueTimeout / queueStalled failures."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    m = last.get('rc173m') or {}
    inside = [e for e in ev('v2.agent.crossing') if (e.get('payload') or {}).get('startedInside')]
    arb = ev('v2.arbiter.result')
    requeued = [e for e in arb if (e.get('payload') or {}).get('outcome') == 'requeued']
    tele = ev('v2.agent.teleport')
    fails = ev('v2.agent.failure')
    qt = [e for e in fails if (e.get('payload') or {}).get('reason') == 'queueTimeout']
    qs = [e for e in fails if (e.get('payload') or {}).get('reason') == 'queueStalled']
    if not (m or inside or requeued):
        return
    w('')
    w('## RC173m Walk inside the passage, retries ended in line, queue behind a crossing')
    w('- Crossings that started with the body already inside (Walk / Drop): %d (summary walks %s; raid 20261120-121921: WalkThrough #222 walked back to staging)' % (
        len(inside), m.get('walksStartedInside')))
    for e in inside[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s, %s m from staging' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('cls'), pl.get('distanceToStaging')))
    w('- Recovery steps that ended in the line ("requeued"): %d (summary %s)' % (len(requeued), m.get('recoveryRequeues')))
    for e in requeued[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s after %s s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('step'), pl.get('seconds')))
    w('- Queue seconds behind a crossing bot (not counted toward the hard limit): %s' % m.get('queueCrossingWaitSeconds'))
    w('- Queue failures: queueTimeout %d, queueStalled %d; agent teleports %d (raid 20261120-121921: queueTimeout 1, teleports 2)' % (len(qt), len(qs), len(tele)))
    for e in tele[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s teleported' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId')))
    out['rc173m'] = {'startedInside': len(inside), 'requeued': len(requeued), 'teleports': len(tele), 'queueTimeouts': len(qt),
                     'queueStalled': len(qs), 'summary': m}
    w('')

def rc173l_section(events, w, out):
    """RC173l: raid 20261120-104816 (bigmap). DropDown #1000017 sprinted over its settle point, ran off the next ledge, fell
    2.9 m further and was teleported back up; after the extraction (the player moved 500 m up) both followers chased the
    last breadcrumb and circled. Acceptance: Drop sprint releases, landed stops past the settle point, lower landings
    finished on the way (no teleport), leader off the map stops, TraversalApi v2 movers."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    l = last.get('rc173l') or {}
    off = ev('v2.trail.leaderOffMap')
    susp, res, dis = ev('v2.api.moverSuspend'), ev('v2.api.moverResume'), ev('v2.api.moverDisabled')
    drops = [e for e in ev('v2.agent.result') if (e.get('payload') or {}).get('cls') == 'Drop']
    tele = [e for e in drops if 'teleport' in str((e.get('payload') or {}).get('reason') or '')]
    if not (l or off or susp or dis):
        return
    w('')
    w('## RC173l Drop landing, leader off the map, external movers')
    w('- Drops: %d, sprint released during a Drop %s, landed stops past the settle point %s, lower landings finished on the way %s, Drop results with a teleport %d (raid 20261120-104816: #1000017 ran off the next ledge, teleported)' % (
        len(drops), l.get('dropSprintReleases'), l.get('dropLandedStops'), l.get('lowerLandingsOnWay'), len(tele)))
    w('- Leader off the map (extracted): %d stops (summary %s)' % (len(off), l.get('leaderOffMap')))
    for e in off[:4]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s leader y %s, ground y %s' % (e.get('raidTime') or 0, nick(e), pl.get('leaderY'), pl.get('groundY')))
    mv = l.get('movers') or {}
    if mv:
        w('- TraversalApi movers: registered %s, refused %s, faults %s%s, suspended now %s; events suspend %d, resume %d, disabled %d' % (
            mv.get('registered'), mv.get('refused'), mv.get('faults'), (' (' + str(mv.get('lastFault')) + ')') if mv.get('lastFault') else '',
            mv.get('suspendedNow'), len(susp), len(res), len(dis)))
        for m in (mv.get('movers') or [])[:8]:
            w('  - %s (%s, %s): takeovers %s, suspends %s, resumes %s (at corner %s, refused %s, to destination %s, repaths %s), routes %s, plan failures %s' % (
                m.get('id'), m.get('kind'), m.get('status'), m.get('takeovers'), m.get('suspends'), m.get('resumes'), m.get('resumesAt'),
                m.get('resumesAtRefused'), m.get('resumesToDestination'), m.get('repaths'), m.get('routes'), m.get('planFailures')))
    out['rc173l'] = {'drops': len(drops), 'dropTeleports': len(tele), 'leaderOffMap': len(off), 'summary': l,
                     'moverSuspends': len(susp), 'moverResumes': len(res), 'moverDisabled': len(dis)}
    w('')

def rc173k_section(events, w, out):
    """RC173k: raid 20261119-230430 (bigmap). Ghost stood on the wagon floor at Vault #126's start while the trail still owed
    the 0.64 m PhysicalCorridor up onto it: down, round and up again, a side lead-in, a 1.73 m back-step, 683 degrees. Climb
    #1000060 read 546 / 574 degrees from the ClimbUp animation. Acceptance: Walk steps passed with the body at a later
    start (v2.trail.atLaterStart), back-steps over 0.5 m inside a crossing 0, crossings turned 300 degrees or more 0,
    TraversalApi subscribers / events / suppressions."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    later = ev('v2.trail.atLaterStart')
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    api = last.get('api') or {}
    circled = []
    for e in ev('v2.agent.result'):
        t = (e.get('payload') or {}).get('turned') or {}
        m = t.get('max')
        if isinstance(m, (int, float)) and m >= 300:
            circled.append((e, m))
    if not (later or api or circled):
        return
    w('')
    w('## RC173k Walk steps at a later start, action frames, TraversalApi')
    w('- Walk steps passed with the body already at a later start: %d (summary %s; raid 20261119-230430: Ghost #126 walked down and round instead)' % (
        len(later), last.get('laterStarts')))
    for e in later[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s passed ep%s %s -> ep%s %s, %s m from its start (dy %s)' % (
            e.get('raidTime') or 0, nick(e), pl.get('passed'), pl.get('passedKind'), pl.get('later'), pl.get('laterKind'), pl.get('toStart'), pl.get('dy')))
    w('- Crossings that turned 300 degrees or more (Vault / Climb animation frames not counted): %d (target 0; raid 20261119-230430: 4, two of them Climb animation)' % len(circled))
    for e, m in circled[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s turned %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('cls'), m))
    if api:
        w('- TraversalApi v%s: subscribers started %s / ended %s; events started %s, ended %s; subscriber faults %s%s; suppressions open %s (opened %s, closed %s), refused agents %s' % (
            api.get('version'), api.get('startedSubscribers'), api.get('endedSubscribers'), api.get('started'), api.get('ended'),
            api.get('subscriberFaults'), (' (' + str(api.get('lastFault')) + ')') if api.get('lastFault') else '', api.get('suppressionsOpen'),
            api.get('suppressionsOpened'), api.get('suppressionsClosed'), api.get('refusals')))
    out['rc173k'] = {'laterStarts': len(later), 'circled': len(circled), 'api': api}
    w('')

def rc173j_section(events, w, out):
    """RC173j: raid 20261119-214635 (bigmap). Vault / Climb landings waited 0.3 s on the box top (Climb -> Drop pause);
    EFT's Velocity.y read +4 .. +7 m/s for standing bots; DropDown #72 circled and timed out twice; Jump #1000008 and
    Climb #1000011 walked back and turned round after the approach; #239 stalled on the drop face; rough WalkThroughs
    turned 354 - 763 degrees (#1000056 / #1000058 / #1000062). Acceptance: landings at the settle point, no Climb Exit gap
    over 0.3 s, drops that started inside, Jump run-up approaches, hairpins removed, crossings that turned 300 degrees
    or more one way (target 0), circling / teleport windows, Drop executeTimeout (target 0)."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    results = ev('v2.agent.result')
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    j = last.get('rc173j') or {}
    vaults = [e for e in results if ((e.get('payload') or {}).get('vault') or {}).get('landing')]
    at_settle = [e for e in vaults if (((e['payload'].get('vault') or {}).get('landing') or {}).get('atSettle'))]
    land_frames = [((e['payload'].get('vault') or {}).get('landing') or {}).get('frames') or 0 for e in vaults]
    gaps = []
    for e in results:
        pl = e.get('payload') or {}
        g = pl.get('chainGap')
        if pl.get('chained') and pl.get('cls') == 'VaultClimb' and isinstance(g, (int, float)) and g > 0.3:
            gaps.append((e, g))
    circled = []
    for e in results:
        t = (e.get('payload') or {}).get('turned') or {}
        m = t.get('max')
        if isinstance(m, (int, float)) and m >= 300:
            circled.append((e, m, t.get('net')))
    hair = 0
    for e in events:
        ln = (e.get('payload') or {}).get('lane')
        if isinstance(ln, dict) and isinstance(ln.get('hairpinsRemoved'), int):
            hair += ln['hairpinsRemoved']
    drop_to = [e for e in results if (e.get('payload') or {}).get('cls') == 'Drop' and (e.get('payload') or {}).get('reason') == 'executeTimeout']
    quality = ev('v2.motion.quality')
    circ_w = [e for e in quality if (e.get('payload') or {}).get('verdict') == 'circling']
    tele_w = sum(((e.get('payload') or {}).get('teleports') or 0) for e in quality)
    if not (vaults or j or circled or circ_w or drop_to or hair):
        return
    w('')
    w('## RC173j Measured landings, inside drops, run-up approach, lane hairpins, circling')
    w('- Vault / Climb landings: %d, at the settle point %d (summary %s); landing frames median %s (raid 20261119-214635: 45 - 54 frames, 0.3 s on the box)' % (
        len(vaults), len(at_settle), j.get('landingsAtSettle'), sorted(land_frames)[len(land_frames) // 2] if land_frames else 'n/a'))
    w('- Climb chain steps that waited over 0.3 s: %d (target 0)' % len(gaps))
    for e, g in gaps[:6]:
        w('  - %.1f s %s #%s gap %s s' % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('edgeId'), g))
    w('- Drops that started inside the drop: %s (raid 20261119-214635: #239 approachStalled x2, then a teleport)' % j.get('dropsStartedInside'))
    w('- Jump run-up approaches: %s; lane hairpins removed: %d (summary %s)' % (j.get('runUpApproaches'), hair, j.get('laneHairpinsRemoved')))
    w('- Crossings that turned 300 degrees or more one way: %d (target 0; summary %s; raid 20261119-214635: 6, up to 763)' % (len(circled), j.get('crossingsCircled')))
    for e, m, n in circled[:8]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s %s turned %s (net %s)' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('cls'), pl.get('outcome'), m, n))
    w('- Drop executeTimeout: %d (target 0; raid 20261119-214635: 2 at DropDown #72)' % len(drop_to))
    w('- Movement quality: circling windows %d, teleports %d' % (len(circ_w), tele_w))
    for e in circ_w[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s turned %s (net %s), %.2f m/s' % (e.get('raidTime') or 0, nick(e), pl.get('turned'), pl.get('turnNet'), pl.get('speed') or 0))
    out['rc173j'] = {'vaultLandings': len(vaults), 'atSettle': len(at_settle), 'climbGaps': len(gaps), 'dropsStartedInside': j.get('dropsStartedInside'),
                     'runUpApproaches': j.get('runUpApproaches'), 'hairpinsRemoved': hair, 'circled': len(circled),
                     'dropExecuteTimeouts': len(drop_to), 'circlingWindows': len(circ_w), 'teleports': tele_w}
    w('')

def rc173i_section(events, w, out):
    """RC173i: raid 20261119-200217 (bigmap). A Climb -> Drop chain stood 0.53 - 0.57 s on the box top (Exit waited for EFT's
    grounded flag); 21 chain steps went straight in without asking the line (Vault #126 collision, DropDown #72 double
    landing); Ghost waited in the lead-in of the link Chris was crossing (#1000042, approachTimeout, 31 m detour); Chris took a
    40 % longer plain way (ep 12). Acceptance: chain steps that met a held line queued (chainQueued), no Exit gap over 0.3 s
    after a Climb, waits moved out of the same link's lead-in, no skip past trail x 1.2 + 2 m; v2.motion.quality windows
    sorted by what they saw (on / off screen), animator frozen share, run-facing redirects."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    queued, quality = ev('v2.trail.chainQueued'), ev('v2.motion.quality')
    skips = ev('v2.trail.skip')
    lead = [e for e in ev('v2.agent.waitSpot') if (e.get('payload') or {}).get('ownLeadIn')]
    summ = ev('v2.agent.summary')
    last = (summ[-1].get('payload') or {}) if summ else {}
    trail = last.get('trail') or {}
    mq = last.get('motionQuality') or {}
    # the Exit wait before the trail's next step (v2.trail.chain gap; v2.agent.result chainGap for chained steps)
    climb_gaps = []
    for e in ev('v2.trail.chain') + ev('v2.agent.result'):
        pl = e.get('payload') or {}
        g = pl.get('gap') if e.get('eventType') == 'v2.trail.chain' else (pl.get('chainGap') if pl.get('chained') else None)
        if e.get('eventType') == 'v2.trail.chain' and pl.get('after') == -1:
            continue   # RC173k: after a lane step the body walked the whole gap (not an Exit wait)
        if isinstance(g, (int, float)) and g > 0.3:
            climb_gaps.append((e, g))
    climb_gaps.sort(key=lambda x: x[0].get('raidTime') or 0)
    long_skips = []
    for e in skips:
        p = (e.get('payload') or {}).get('plain') or {}
        L, T = p.get('length'), p.get('trail')
        if isinstance(L, (int, float)) and isinstance(T, (int, float)) and L > T * 1.2 + 2.0 + 1e-6:
            long_skips.append((e, L, T))
    if not (queued or quality or lead or climb_gaps or long_skips or trail.get('chainQueued') or mq):
        return
    w('')
    w('## RC173i Climb exit, chain admission, own lead-in, skip rule, movement quality')
    den = collections.Counter('%s/%s' % ((e.get('payload') or {}).get('cls'), (e.get('payload') or {}).get('denied')) for e in queued)
    w('- Chain steps that waited for their line: %d (%s; raid 20261119-200217: 21 went straight in)' % (
        len(queued), ', '.join('%s %d' % kv for kv in den.most_common()) or 'none'))
    for e in queued[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s %s (%s) holder %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('cls'), pl.get('denied'), pl.get('holder')))
    w('- Exits that waited over 0.3 s before the trail went on: %d (target 0; raid 20261119-200217: 3 after Climbs, 0.53 - 0.64 s)' % len(climb_gaps))
    for e, g in climb_gaps[:6]:
        w('  - %.1f s %s %s gap %s s' % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('step') or (e.get('payload') or {}).get('chained'), g))
    w("- Waits moved out of the own link's lead-in while a teammate ran in: %d (summary %s; wait spots refused in a lead-in %s)" % (
        len(lead), (last.get('admission') or {}).get('waitsOutOfOwnLeadIn'), (last.get('admission') or {}).get('waitSpotsLeadIn')))
    w('- Skips past trail x 1.2 + 2 m: %d of %d (target 0)' % (len(long_skips), len(skips)))
    for e, L, T in long_skips[:6]:
        w('  - %.1f s %s ep%s plain %s / trail %s' % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('episode'), L, T))
    if quality:
        def agg(rows):
            n = len(rows)
            sec = sum((e['payload'].get('seconds') or 0) for e in rows) or 1e-6
            f = lambda k: sum((e['payload'].get(k) or 0) for e in rows)
            return n, sec, {
                'speed': sum((e['payload'].get('speed') or 0) * (e['payload'].get('seconds') or 0) for e in rows) / sec,
                'sprint': f('sprint') / sec, 'sprintSlow': f('sprintSlow') / sec, 'side': f('sideInput') / sec,
                'lookOff': f('lookOff') / sec, 'frozen': f('animatorFrozen') / sec, 'off': f('animatorOff') / sec,
                'near': f('nearBody') / sec, 'flips': f('inputFlips') / sec, 'jumps': f('frameJumps'), 'rev': f('reversals'),
                'bounce': f('bounce')}
        on = [e for e in quality if ((e.get('payload') or {}).get('onScreen') or 0) > 0.5 * ((e.get('payload') or {}).get('seconds') or 1)]
        off = [e for e in quality if e not in on]
        verdicts = collections.Counter((e.get('payload') or {}).get('verdict') for e in quality)
        w('- Movement quality windows: %d (%s)' % (len(quality), ', '.join('%s %d' % kv for kv in verdicts.most_common())))
        for name, rows in (('on screen', on), ('off screen', off)):
            if not rows:
                continue
            n, sec, a = agg(rows)
            w('  - %s: %d windows, %.0f s, %.2f m/s; sprint %.0f %%, sprint slower than 4 m/s %.0f %%, sideways input %.0f %%, look off the movement %.0f %%, '
              'animator frozen %.0f %% / off %.0f %%, body within 1 m %.0f %%, input flips %.2f /s, frame jumps %d, reversals %d, bounce frames %d' % (
                name, n, sec, a['speed'], 100 * a['sprint'], 100 * a['sprintSlow'], 100 * a['side'], 100 * a['lookOff'],
                100 * a['frozen'], 100 * a['off'], 100 * a['near'], a['flips'], a['jumps'], a['rev'], a['bounce']))
        bad = [e for e in quality if (e.get('payload') or {}).get('verdict') not in ('ok', None)]
        for e in bad[:8]:
            pl = e.get('payload') or {}
            w('  - %.1f s %s %s: %.2f m/s, sprintSlow %s s, side %s s, frozen %s s, near %s s, flips %s, jumps %s, on screen %s s at %s m' % (
                e.get('raidTime') or 0, nick(e), pl.get('verdict'), pl.get('speed') or 0, pl.get('sprintSlow'), pl.get('sideInput'),
                pl.get('animatorFrozen'), pl.get('nearBody'), pl.get('inputFlips'), pl.get('frameJumps'), pl.get('onScreen'), pl.get('cameraDistance')))
    rf = mq.get('runFacing') or {}
    if rf:
        w('- Run-facing: %s off-movement look writes turned to the movement (by %s)' % (
            rf.get('redirects'), ', '.join('%s %s' % kv for kv in sorted((rf.get('by') or {}).items(), key=lambda kv: -kv[1])) or 'n/a'))
    out['rc173i'] = {'chainQueued': len(queued), 'climbGaps': len(climb_gaps), 'ownLeadIn': len(lead), 'longSkips': len(long_skips),
                     'qualityWindows': len(quality), 'runFacing': rf.get('redirects')}
    w('')

def rc173h_section(events, w, out):
    """RC173h: raid 20261119-172209 (Customs). F4 (Player.Teleport) left BotMover's link at the old place and the body was
    pulled back 157 - 227 m (Ghost 887.7 s, Chris 1085.4 s); teammates split (one crossed, the other took a 24 - 34 %
    longer plain way); Jump #89 started 1.1 m before its takeoff and walked 2.9 m back for its run-up; a DropDown at the
    wagon door stalled 5.3 s; Adaptive Bot Culling stopped the followers behind the camera. Acceptance: pull-backs undone
    (none left standing), regroup spots checked, the trail cursor moved on every teleport, teammate holds counted,
    no Jump lead-in walk-back over 1 m after a hand-over, followers exempt from culling."""
    ev = lambda t: [e for e in events if e.get('eventType') == t]
    tps, pulls, respots = ev('v2.teleport'), ev('v2.teleport.pullBack'), ev('v2.teleport.respot')
    trail_tp, mates, same = ev('v2.trail.teleported'), ev('v2.trail.teammate'), ev('v2.trail.sameWay')
    summ = [e for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summ[-1].get('payload') or {}) if summ else {}
    tg = last.get('teleportGuard') or {}
    cull = last.get('culling') or {}
    # Jump lead-ins (walk back for the run-up) of 1 m or more right after a Walk hand-over of the same bot
    walkbacks = []
    handed = {}
    for e in events:
        t = e.get('raidTime') or 0
        b = nick(e)
        pl = e.get('payload') or {}
        if e.get('eventType') == 'v2.agent.result' and pl.get('completion') == 'handoff':
            handed[b] = t
        elif e.get('eventType') == 'v2.agent.crossing' and b in handed and t - handed[b] <= 1.5:
            j = pl.get('jump') or {}
            fwd = j.get('forward')
            if j.get('phase') == 'LeadIn' and fwd is not None and fwd > -3.6:
                walkbacks.append((e, fwd, pl.get('speed')))
                handed.pop(b, None)
    if not (tps or pulls or respots or trail_tp or mates or same or tg or walkbacks or cull.get('follower')):
        return
    w('')
    w('## RC173h Teleport guard, teammates, run-up hand-over, drop progress, follower culling')
    src = collections.Counter((e.get('payload') or {}).get('source') for e in tps)
    own = sum(1 for e in tps if (e.get('payload') or {}).get('own'))
    f4 = sum(1 for e in tps if (e.get('payload') or {}).get('pitF4'))
    w('- Teleports seen: %d (%s; own %d, during PIT F4 %d); hook %s' % (len(tps), ', '.join('%s %d' % kv for kv in src.most_common()) or 'none', own, f4, tg.get('hooked')))
    restored = sum(1 for e in pulls if (e.get('payload') or {}).get('restored'))
    w('- Pull-backs after a teleport: %d, put back %d (raid 20261119-172209: 2 pull-backs of 157 - 227 m, never put back)' % (len(pulls), restored))
    for e in pulls[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s %s s after the teleport, %s m from where it left (restored %s, mover %s)' % (
            e.get('raidTime') or 0, nick(e), pl.get('sinceTeleport'), pl.get('toFrom'), pl.get('restored'), pl.get('mover')))
    probs = collections.Counter((e.get('payload') or {}).get('problem') for e in respots)
    moved = sum(1 for e in respots if (e.get('payload') or {}).get('moved'))
    w('- Regroup spots that failed the check: %d (%s), moved to a ring spot %d' % (len(respots), ', '.join('%s %d' % kv for kv in probs.most_common()) or 'none', moved))
    for e in respots[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s %s at %s (dy %s) -> %s' % (e.get('raidTime') or 0, nick(e), pl.get('problem'), pl.get('at'), pl.get('dy'), pl.get('spot')))
    w('- Trail cursor moved to the player on a teleport: %d; relinks %s (settle %s); agents ended %s' % (
        len(trail_tp), tg.get('relinks'), tg.get('settleRelinks'), tg.get('agentsEnded')))
    w('- Teammate rule (crossed by the other follower, plain way > trail + 1 m): %d skip(s) turned into crossings' % len(mates))
    for e in mates[:6]:
        pl = e.get('payload') or {}
        p = pl.get('plain') or {}
        w('  - %.1f s %s ep%s %s (teammate %s): plain %s / trail %s' % (e.get('raidTime') or 0, nick(e), pl.get('episode'), pl.get('kind'), pl.get('teammate'), p.get('length'), p.get('trail')))
    w('- Same-way published links standing in for a trail link of another class: %d' % len(same))
    for e in same[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s ep%s %s -> %s #%s (%s native successes, entry gap %s)' % (e.get('raidTime') or 0, pl.get('episode'), pl.get('kind'), pl.get('cls'), pl.get('edgeId'), pl.get('native'), pl.get('entryGap')))
    w('- Jump lead-ins walking back over 0.4 m right after a hand-over: %d (target 0; raid 20261119-172209: every #89 / #1000027, 2.9 m)' % len(walkbacks))
    for e, fwd, sp in walkbacks[:6]:
        w('  - %.1f s %s #%s forward %s speed %s' % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('edgeId'), fwd, sp))
    if cull:
        w('- Adaptive Bot Culling: followers exempted %s times (agents %s, test bots by AI %s)' % (cull.get('follower'), cull.get('agent'), cull.get('ai')))
    out['rc173h'] = {'teleports': len(tps), 'pullBacks': len(pulls), 'restored': restored, 'respots': len(respots),
                     'trailTeleported': len(trail_tp), 'teammate': len(mates), 'sameWay': len(same), 'walkBacks': len(walkbacks),
                     'cullingFollower': cull.get('follower')}
    w('')

def rc173g_section(events, w, out):
    """RC173g: raid 20261119-155349 (Customs). Chain steps were taken as landed within 1.0 m of height: Ghost / Chris 0.72 m
    below Climb #4's end skipped the Climb, DropDown #300 was issued from the ground (noProgress, teleport); a Walk ending
    past a run-up link's start (WalkThrough #197 -> Jump #89, #200 -> Vault #126) made the link start past it and walk
    1.2 - 4 m back facing away (155 - 180 degrees). Acceptance: no Drop teleported for noProgress right after a landedAhead,
    hand-overs counted, no lead-in started past the link's start after a Walk, short lead-ins facing the link."""
    landed = [e for e in events if e.get('eventType') == 'v2.trail.landedAhead']
    handoffs = [e for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('completion') == 'handoff']
    armed_walks = [e for e in events if e.get('eventType') == 'v2.agent.result' and (e.get('payload') or {}).get('handoff') is not None]
    # a Drop teleported for noProgress within 5 s of a landedAhead of the same bot (RC173f and before: 2)
    tp_after_skip = []
    last_skip = {}
    for e in events:
        t = e.get('raidTime') or 0
        b = nick(e)
        if e.get('eventType') == 'v2.trail.landedAhead':
            last_skip[b] = t
        elif e.get('eventType') == 'v2.agent.result':
            pl = e.get('payload') or {}
            if pl.get('cls') == 'Drop' and str(pl.get('reason') or '').startswith('teleport') and b in last_skip and t - last_skip[b] <= 5.0:
                tp_after_skip.append(e)
    # lead-ins started past the start right after a Walk of the same bot (the RC173f shape: forward >= -0.24, LeadIn, < 1 s after the Walk)
    past_start = []
    walk_end = {}
    for e in events:
        t = e.get('raidTime') or 0
        b = nick(e)
        pl = e.get('payload') or {}
        if e.get('eventType') == 'v2.agent.result' and pl.get('cls') == 'Walk' and pl.get('outcome') == 'crossed':
            walk_end[b] = t
        elif e.get('eventType') == 'v2.agent.crossing' and b in walk_end and t - walk_end[b] <= 1.0:
            v = pl.get('vault') or pl.get('jump') or {}
            fwd = v.get('forward')
            if v.get('phase') == 'LeadIn' and fwd is not None and fwd >= -0.24:
                past_start.append((e, 'vault' if pl.get('vault') else 'jump', fwd, pl.get('speed')))
    summ = [e for e in events if e.get('eventType') == 'v2.agent.summary']
    hs = ((summ[-1].get('payload') or {}).get('runUpHandoffs') if summ else None) or {}
    if not landed and not handoffs and not past_start and not tp_after_skip and not hs:
        return
    w('')
    w('## RC173g Chain steps landed at their height, Walk hand-over before a run-up link, lead-in facing')
    w('- Chain steps taken as landed (landedAhead): %d; Drops teleported for noProgress within 5 s after one: %d (target 0; raid 20261119-155349: 2)' % (len(landed), len(tp_after_skip)))
    for e in tp_after_skip[:4]:
        w('  - %.1f s %s #%s %s' % (e.get('raidTime') or 0, nick(e), (e.get('payload') or {}).get('edgeId'), (e.get('payload') or {}).get('reason')))
    w('- Walks handed over before a run-up link: %d (armed %d; summary armed %s handed over %s)' % (len(handoffs), len(armed_walks), hs.get('armed'), hs.get('handedOver')))
    for e in handoffs[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s #%s -> %s' % (e.get('raidTime') or 0, nick(e), pl.get('edgeId'), pl.get('handoff')))
    w('- Run-up links started at / past their start right after a Walk (walk-back): %d (target 0; raid 20261119-155349: 3)' % len(past_start))
    for x in past_start[:6]:
        e = x[0]
        w('  - %.1f s %s %s #%s forward %s speed %s' % (e.get('raidTime') or 0, nick(e), x[1], (e.get('payload') or {}).get('edgeId'), x[2], x[3]))
    out['rc173g'] = {'landedAhead': len(landed), 'dropTeleportsAfterSkip': len(tp_after_skip), 'handoffs': len(handoffs),
                     'armed': len(armed_walks), 'startedPastAfterWalk': len(past_start)}
    w('')

def _bot_id(e):
    b = e.get('bot')
    return b.get('profileId') if isinstance(b, dict) else None


def rc171h_section(events, w, out):
    """RC171h: the crouch gait - crouch links published (area 26), pose holds (v2.agent.pose: hold / reached / notReached /
    lost / restored), crossings walked crouched (forced F12 mode apart), the pose guard (refusals by writer, bypasses),
    and the acceptance numbers of the roadmap (forced >= 20 passes, reach p90 <= 1.0 s, restore 100 %, lost 0, bypass 0)."""
    pub = next((e['payload'] for e in events if e.get('eventType') == 'link.publish'), None) or {}
    poses = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.pose']
    bypass = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.pose.bypass']
    held = lambda p: (p.get('posture') or {}).get('held')
    cross = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.crossing' and held(e['payload'] or {})]
    results = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.result' and held(e['payload'] or {})]
    fails = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.failure' and held(e['payload'] or {})]
    summaries = [e['payload'] or {} for e in events if e.get('eventType') == 'v2.agent.summary']
    last = (summaries[-1].get('posture') or {}) if summaries else {}
    by_class = pub.get('byClass') or {}
    crouch_pub = pub.get('crouch') or {}
    if not (poses or bypass or cross or results or fails or by_class.get('CrouchWalk') or crouch_pub.get('unpublished') or crouch_pub.get('zoneCandidates') or (last and last.get('holds'))):
        return
    w('')
    w('### RC171h: crouch gait (area 26, pose guard)')
    w('- Crouch links published %s (area %s); crouch passages not published %s; posture-zone candidates (plain NavMesh already connects) %s' % (
        by_class.get('CrouchWalk', 0), (pub.get('areas') or {}).get('crouch'), crouch_pub.get('unpublished', 0), crouch_pub.get('zoneCandidates', 0)))
    phases = collections.Counter(p.get('phase') for p in poses)
    w('- v2.agent.pose: %s' % (', '.join('%s %d' % kv for kv in phases.most_common()) or 'none'))
    forced_x = sum(1 for r in results if r.get('outcome') in ('crossed', 'partial') and (r.get('posture') or {}).get('forced'))
    real_x = sum(1 for r in results if r.get('outcome') in ('crossed', 'partial') and not (r.get('posture') or {}).get('forced'))
    real_tried = real_x + sum(1 for f in fails if f.get('failure') == 'Attempted' and not (f.get('posture') or {}).get('forced'))
    forced_tried = forced_x + sum(1 for f in fails if f.get('failure') == 'Attempted' and (f.get('posture') or {}).get('forced'))
    w('- Crossings walked crouched: forced (F12 17) %d / %d attempted (target >= 20 passes); real crouch links %d / %d (target >= 10 at >= 90%%)' % (
        forced_x, forced_tried, real_x, real_tried))
    reach = sorted(float(p.get('seconds')) for p in poses if p.get('phase') == 'reached' and p.get('seconds') is not None)
    if reach:
        w('- Time to go down (hold start -> PoseLevel <= pose + 0.05): median %.2f s, p90 %.2f s, max %.2f s over %d (target p90 <= 1.0 s)' % (
            reach[len(reach) // 2], pct(reach, 0.9), reach[-1], len(reach)))
    gate = [float(p.get('gateWaited') or 0) for p in poses if p.get('phase') == 'reached']
    if gate:
        w('- Waited at the gate: %d of %d crossings, longest %.2f s' % (sum(1 for g in gate if g > 0), len(gate), max(gate)))
    restored = [p for p in poses if p.get('phase') == 'restored']
    holds = [p for p in poses if p.get('phase') == 'hold']
    if holds or restored:
        alive_restored = sum(1 for p in restored if p.get('alive'))
        w('- Holds %d, restored %d (alive %d); reasons %s' % (len(holds), len(restored), alive_restored,
            ', '.join('`%s` %d' % kv for kv in collections.Counter(p.get('reason') for p in restored).most_common(6))))
    for p in [q for q in poses if q.get('phase') in ('notReached', 'lost')][:10]:
        w('  - #%s %s: level %s (pose %s), waited %s, above %s, along %s, guard refusals %s, bypass %s' % (
            p.get('edgeId'), p.get('phase'), p.get('level'), p.get('pose'), p.get('waited'), p.get('above'), p.get('along'), p.get('refusals'), p.get('bypass')))
    if bypass:
        w('- **Pose guard bypassed %d time(s)**: crouch links hidden for the raid (%s)' % (len(bypass), bypass[0]))
    reasons = collections.Counter(f.get('reason') for f in fails)
    if reasons:
        w('- Failures with a pose hold: %s' % ', '.join('`%s` %d' % kv for kv in reasons.most_common(8)))
    if last:
        w('- Summary posture: %s' % ', '.join('%s %s' % kv for kv in last.items()))
        started = last.get('guardHolds') or 0
        ends = (last.get('restores') or 0) + (last.get('droppedDead') or 0)
        if started:
            w('- Restore rate: %d / %d holds given back (target 100%%), lost %s, bypasses %s' % (ends, started, last.get('lost'), last.get('bypasses')))
    out['rc171h'] = {'crouchLinks': by_class.get('CrouchWalk', 0), 'crouchPublish': crouch_pub, 'phases': dict(phases),
                     'forcedCrossed': forced_x, 'forcedAttempted': forced_tried, 'realCrossed': real_x, 'realAttempted': real_tried,
                     'reachP90': pct(reach, 0.9) if reach else None, 'bypasses': len(bypass), 'failures': dict(reasons), 'summary': last}


def rc171b_section(events, w, out):
    """RC171b: PIT admitted by contract (version, contract, gait owner, GoToByWay Follow paths judged), collision
    yields on stairs, the Jump run-up / raised landings, sweep competitor holds."""
    res = {}
    header = next((e['payload'] for e in events if e.get('eventType') == 'session.header'), None) or {}
    adapters = next((e['payload'] for e in events if e.get('eventType') == 'adapter.status'), None) or {}
    pit_row = next((a for a in adapters.get('adapters', []) if 'PIT' in str(a.get('name'))), None)
    gate = [e['payload'] or {} for e in events if e.get('eventType') == 'link.gate.stats']
    last_gate = gate[-1] if gate else {}
    yields = [e for e in events if e.get('eventType') == 'yield.start']
    stair = [e for e in yields if (e.get('payload') or {}).get('stair')]
    rejected = collections.Counter()
    for e in yields:
        for k, n in ((e.get('payload') or {}).get('rejected') or {}).items():
            if k in ('stairDetour', 'leadStairDetour', 'offNavMesh', 'heightChange', 'leadOffNavMesh', 'leadHeightChange'):
                rejected[k] += n
    jump_traces = []
    for e in events:
        if e.get('eventType') in ('v2.agent.crossing', 'v2.agent.result', 'v2.agent.failure'):
            j = (e.get('payload') or {}).get('jump') or {}
            if 'runUp' in j:
                jump_traces.append((e.get('eventType'), (e.get('payload') or {}).get('edgeId'), j))
    sweep_done = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.done']
    comp_attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt' and (e.get('payload') or {}).get('competitors')]
    if not (pit_row or stair or jump_traces or comp_attempts or 'pitFollowWays' in last_gate):
        return
    w('')
    w('### RC171b: PIT contract, stairs, Jump run-up, sweep competitors')
    pit_installed = (header.get('pit') or {}).get('installed')
    if pit_row:
        status = str(pit_row.get('status'))
        w('- PIT adapter: status `%s`, standalone version %s, contract `%s`, gait %s, original Follow bridge %s' % (
            status, pit_row.get('standaloneVersion'), pit_row.get('contract'), pit_row.get('gait'), pit_row.get('originalFollowBridge')))
        if (pit_installed or pit_row.get('installed')) and not status.startswith('active'):
            w('- **WARNING: PIT is installed but the follower bridge is NOT active (`%s`) - teammates get no learned-route Follow integration. '
              'Look for "[PIT compatibility]" / "[RC171b Follow gait]" in LogOutput.log for the missing member.**' % status)
        res['pit'] = {'status': status, 'version': pit_row.get('standaloneVersion'), 'contract': pit_row.get('contract'), 'gait': pit_row.get('gait')}
    if 'pitFollowWays' in last_gate:
        w('- PIT Follow paths through BotPathController.GoToByWay (PIT 1.1.2 direct commits): judged %s, refused %s' % (
            last_gate.get('pitFollowWays'), last_gate.get('pitFollowWaysRefused')))
        res['pitFollowWays'] = last_gate.get('pitFollowWays'); res['pitFollowWaysRefused'] = last_gate.get('pitFollowWaysRefused')
    by = collections.Counter(nick(e) for e in stair)
    w('- Collision yields %d, on stairs %d%s; ring rejections (summed per yield) %s' % (
        len(yields), len(stair), (' (' + ', '.join('%s %d' % kv for kv in by.most_common(5)) + ')') if stair else '',
        ', '.join('`%s` %d' % kv for kv in rejected.most_common()) or 'none'))
    for e in stair[:6]:
        pl = e.get('payload') or {}
        w('  - %.1f s %s: stair yield dy %s, path %s m, side %s, other %s' % (e.get('raidTime') or 0, nick(e), pl.get('dy'), pl.get('pathLength'), pl.get('side'), pl.get('other')))
    res['stairYields'] = len(stair)
    if jump_traces:
        runups = collections.Counter()
        shortened = raised = 0
        for kind, eid, j in jump_traces:
            if kind == 'v2.agent.crossing':
                runups['%s m' % j.get('runUp')] += 1
                if j.get('runUpShortened'):
                    shortened += 1
            if kind != 'v2.agent.crossing' and j.get('raisedLanding'):
                raised += 1
        w('- Jump run-ups at takeover: %s; shortened by a wall %d; raised landings settled on %d' % (
            ', '.join('%s x%d' % kv for kv in runups.most_common()), shortened, raised))
        for kind, eid, j in [t for t in jump_traces if t[0] == 'v2.agent.crossing'][:10]:
            w('  - #%s run-up %s m (speed along %s m/s, forward %s, lateral %s)%s' % (eid, j.get('runUp'), j.get('speedAlong'), j.get('forward'), j.get('lateral'),
                ' shortened' if j.get('runUpShortened') else ''))
        res['jumpRunUps'] = dict(runups); res['raisedLandings'] = raised
    if sweep_done or comp_attempts:
        d = sweep_done[-1] if sweep_done else {}
        w('- Sweep competitor holds: %s links held in %s attempts, routed after a hold %s' % (
            d.get('competitorHolds', sum(len(a.get('competitors') or []) for a in comp_attempts)), d.get('attemptsWithCompetitors', len(comp_attempts)),
            d.get('routedAfterCompetitorHold')))
        for a in comp_attempts[:8]:
            w('  - #%s: held competitors %s -> %s (%s)' % (a.get('edgeId'), a.get('competitors'), a.get('outcome'), a.get('reason')))
        res['competitorAttempts'] = len(comp_attempts)
    out['rc171b'] = res


def rc171c_section(events, w, out):
    """RC171c: yields past a bare legacy terminal recovery latch (and the yields still refused for legacy recovery), Jump
    run-ups onto a learned Walk lane, Sprint run-ups started again, far-side landings, unsteady / raised landings."""
    res = {}
    yields = [e for e in events if e.get('eventType') == 'yield.start']
    latch = [e for e in yields if (e.get('payload') or {}).get('latchIgnored')]
    refused = collections.Counter()
    for e in events:
        pl = e.get('payload') or {}
        if e.get('eventType') == 'yield.contact' and isinstance(pl, dict) and pl.get('followerState') == 'legacyRecovery' and not pl.get('yieldedDuringContact'):
            refused[nick(e)] += 1
    traces = []
    for e in events:
        if e.get('eventType') in ('v2.agent.crossing', 'v2.agent.result', 'v2.agent.failure'):
            j = (e.get('payload') or {}).get('jump') or {}
            if 'runUpLane' in j:
                traces.append((e.get('eventType'), (e.get('payload') or {}).get('edgeId'), e.get('payload') or {}, j))
    if not (latch or refused or traces):
        return
    w('')
    w('### RC171c: yield latch, Jump run-up lane, Sprint run-up again, far-side landings')
    w('- Yields past a bare terminal recovery latch (Follow owns the writer): %d%s; player contacts not yielded (legacyRecovery): %s' % (
        len(latch), (' (' + ', '.join('%s %d' % kv for kv in collections.Counter(nick(e) for e in latch).most_common(5)) + ')') if latch else '',
        ', '.join('%s %d' % kv for kv in refused.most_common(5)) or 'none'))
    res['latchIgnoredYields'] = len(latch); res['legacyRecoveryRefusals'] = sum(refused.values())
    if traces:
        lanes = collections.Counter()
        far = sprint_again = unsteady = raised = 0
        cannot = collections.Counter()
        for kind, eid, pl, j in traces:
            if kind == 'v2.agent.crossing' and (j.get('runUpLane') or -1) >= 0:
                lanes['#%s on lane #%s (%s m)' % (eid, j.get('runUpLane'), j.get('runUp'))] += 1
            if kind == 'v2.agent.crossing':
                continue
            if j.get('farSide'):
                far += 1
            sprint_again += j.get('sprintCorrections') or 0
            if j.get('unsteady'):
                unsteady += 1
            if j.get('raisedLanding'):
                raised += 1
            if kind == 'v2.agent.failure' and str(pl.get('reason') or pl.get('failure') or '').startswith('jumpCannotSprint'):
                cannot['#%s %s' % (eid, j.get('takeoffBlock'))] += 1
        w('- Jump run-ups onto a learned Walk lane: %s' % (', '.join('%s x%d' % kv for kv in lanes.most_common(8)) or 'none'))
        w('- Sprint run-ups started again (not sprinting near the takeoff): %d; jumpCannotSprint: %s' % (
            sprint_again, ', '.join('%s x%d' % kv for kv in cannot.most_common(6)) or 'none'))
        w('- Landings: across on the far side %d, raised %d, unsteady (3 s window) %d' % (far, raised, unsteady))
        res.update({'runUpLanes': sum(lanes.values()), 'sprintRunUpsAgain': sprint_again, 'farSideLandings': far,
                    'raisedLandings': raised, 'unsteadyLandings': unsteady, 'cannotSprint': sum(cannot.values())})
    out['rc171c'] = res


def rc171d_section(events, w, out):
    """RC171d: the learning intake gate (demonstrations refused before the legacy learner kept them), the raid-start
    audit of the learned WalkThrough / DropDown records (WalkThroughs set aside this raid, DropDowns flagged) and the
    Core v2 records not published (learningAudit / crouchRequired)."""
    refused = [e.get('payload') or {} for e in events if e.get('eventType') == 'learning.intake.refused']
    kept = [e.get('payload') or {} for e in events if e.get('eventType') == 'learning.intake.kept']   # RC171g
    audit = next((e.get('payload') or {} for e in events if e.get('eventType') == 'learning.audit'), None)
    edge_ev = next((e.get('payload') or {} for e in events if e.get('eventType') == 'link.edges'), None)
    v2 = collections.Counter()
    if edge_ev:
        for x in edge_ev.get('edges') or []:
            if x.get('reason') in ('learningAudit', 'crouchRequired'):
                v2[(x.get('reason'), str(x.get('detail') or '').split(':')[0], x.get('kind'))] += 1
    held = [e for e in events if e.get('eventType') == 'learning.audit.held']
    # RC171f: which learned link a follower crouched on (capabilityCrouchPostureAcquisition after its attempt start)
    crouched = []
    last_attempt = {}
    for e in events:
        t = e.get('eventType')
        if t == 'learningV322TraversalAttemptStarted':
            last_attempt[nick(e)] = (e.get('payload') or {})
        elif t == 'capabilityCrouchPostureAcquisition':
            a = last_attempt.get(nick(e)) or {}
            crouched.append((e.get('raidTime') or 0.0, nick(e), a.get('edgeId'), a.get('kind')))
    if not (refused or kept or audit or v2 or held or crouched):
        return
    res = {}
    w('')
    w('### RC171d - RC171g: learning intake gate, audit, held stair DropDowns, follower crouches')
    by = collections.Counter((p.get('kind'), p.get('verdict')) for p in refused)
    w('- Demonstrations refused before learning: %d%s' % (len(refused), (' (' + ', '.join('%s %s x%d' % (k, v, n) for (k, v), n in by.most_common(8)) + ')') if refused else ''))
    for p in refused[:6]:
        s = p.get('start') or {}
        w('  - %s %s at (%.1f, %.2f, %.1f): %s' % (p.get('kind'), p.get('verdict'), s.get('x', 0), s.get('y', 0), s.get('z', 0), p.get('detail')))
    # RC171e: the legacy learner logs playerNaturalDropDownLearned even when the gate refused the record (nothing stored)
    # RC171g: demonstrations the gate kept, and why (crouch passages first)
    if kept:
        kb = collections.Counter((p.get('kind'), p.get('kept'), (p.get('pose') or 1.0) <= 0.6) for p in kept)
        w('- Demonstrations kept by the gate (RC171g): %d (%s)' % (len(kept), ', '.join(
            '%s%s %s x%d' % (k, ' crouched' if c else '', r, n) for (k, r, c), n in kb.most_common(8))))
        for p in sorted(kept, key=lambda q: (q.get('pose') or 1.0) > 0.6)[:6]:
            s = p.get('start') or {}
            w('  - %s kept %s at (%.1f, %.2f, %.1f): %s' % (p.get('kind'), p.get('kept'), s.get('x', 0), s.get('y', 0), s.get('z', 0), p.get('detail')))
    res['intakeKept'] = len(kept)
    res['intakeKeptByReason'] = dict(collections.Counter('%s/%s' % (p.get('kind'), p.get('kept')) for p in kept))
    refused_at = [(e.get('raidTime') or 0.0, (e.get('payload') or {}).get('start') or {}) for e in events
                  if e.get('eventType') == 'learning.intake.refused' and (e.get('payload') or {}).get('kind') == 'DropDown']
    claimed = 0
    for e in events:
        if e.get('eventType') != 'playerNaturalDropDownLearned':
            continue
        t, s = e.get('raidTime') or 0.0, (e.get('payload') or {}).get('start') or {}
        if any(abs(t - rt) < 1.0 and abs((s.get('x') or 0) - (rs.get('x') or 0)) < 0.3 and abs((s.get('z') or 0) - (rs.get('z') or 0)) < 0.3 for rt, rs in refused_at):
            claimed += 1
    if claimed:
        w('- Legacy `playerNaturalDropDownLearned` lines for demonstrations the gate refused (nothing stored): %d' % claimed)
    res['legacyLearnedLinesRefused'] = claimed
    res['intakeRefused'] = len(refused)
    res['intakeByVerdict'] = {'%s/%s' % k: n for k, n in by.items()}
    if audit:
        if audit.get('error'):
            w('- Raid-start audit FAILED: %s' % audit.get('error'))
            res['auditError'] = audit.get('error')
        else:
            w('- Raid-start audit: %s records, %s flagged (%s); WalkThroughs set aside this raid %s; DropDowns flagged %s, held this raid %s; report %s' % (
                audit.get('audited'), audit.get('flagged'), ', '.join('%s %s' % kv for kv in sorted((audit.get('reasons') or {}).items())) or 'none',
                audit.get('walkThroughsSetAside'), audit.get('dropDownsFlagged'),
                audit.get('dropDownsHeld') if 'dropDownsHeld' in audit else 'n/a (RC171d: report only)', audit.get('report')))
            for r in (audit.get('records') or [])[:12]:
                s = r.get('start') or {}
                w('  - link #%s (legacy %s) %s %s, natives %s: %s at (%.1f, %.2f, %.1f)' % (
                    r.get('link'), r.get('legacyId'), r.get('kind'), r.get('verdict'), r.get('natives'), r.get('detail'), s.get('x', 0), s.get('y', 0), s.get('z', 0)))
            kc = audit.get('keptCrouchPassages')
            if kc is not None:
                w('- Crouch passages the audit kept (RC171g; followers crouch through these): %d' % len(kc))
                for r in kc[:8]:
                    s = r.get('start') or {}
                    w('  - link #%s (legacy %s) kept %s, natives %s: %s at (%.1f, %.2f, %.1f)' % (
                        r.get('link'), r.get('legacyId'), r.get('kept'), r.get('natives'), r.get('detail'), s.get('x', 0), s.get('y', 0), s.get('z', 0)))
                res['keptCrouchPassages'] = len(kc)
            res.update({'audited': audit.get('audited'), 'flagged': audit.get('flagged'), 'walkThroughsSetAside': audit.get('walkThroughsSetAside'),
                        'dropDownsFlagged': audit.get('dropDownsFlagged'), 'dropDownsHeld': audit.get('dropDownsHeld'), 'auditReasons': audit.get('reasons')})
    if held:
        w('- Held stair DropDowns first checked by a follower (RC171e, legacy edge ids; a route scan checks them all at once): %s' % ', '.join(
            '#%s (%s s)' % ((e.get('payload') or {}).get('edgeId'), (e.get('payload') or {}).get('firstAtRaidTime')) for e in held[:12]))
    res['heldTaken'] = len(held)
    if crouched:
        w('- Followers crouching for a learned link (RC171f; legacy edge id of the attempt before): %s' % ', '.join(
            '%s %.1f s #%s %s' % (n, t, eid, k) for t, n, eid, k in crouched[:10]))
    res['followerCrouches'] = len(crouched)
    if v2:
        w('- Core v2 not published: %s' % ', '.join('%s %s %s x%d' % (r, d, k, n) for (r, d, k), n in v2.most_common(8)))
        res['v2NotPublished'] = sum(v2.values())
    w('')
    out['rc171d'] = res


def _planar(a, b):
    return math.hypot(a[0] - b[0], a[2] - b[2])


def parity_section(events, w, out):
    """RC169f quality gate: the same passage crossed by legacy followers and by Core v2 agents in one raid.
    A passage where Core v2 does worse than the followers the player led is a parity gap and blocks the next RC."""
    edge_ev = next((e['payload'] for e in events if e.get('eventType') == 'link.edges'), None)
    if not edge_ev:
        return
    v2_edges = {x.get('id'): x for x in (edge_ev.get('edges') or [])}
    # legacy passages: coordinates come from the native-verified events, attempts from the timelines
    legacy_geo = {}
    for e in events:
        if e.get('eventType') == 'traversalLinkNativeVerified':
            p = e['payload'] or {}
            a, b = p.get('a'), p.get('b')
            if a and b:
                legacy_geo[p.get('edgeId')] = ((a['x'], a['y'], a['z']), (b['x'], b['y'], b['z']), p.get('kind'))
    legacy = collections.defaultdict(lambda: {'ok': 0, 'fail': 0, 'seconds': [], 'reasons': collections.Counter()})
    for e in events:
        if e.get('eventType') == 'traversal.timeline':
            p = e['payload'] or {}
            r = legacy[p.get('edgeId')]
            if p.get('success'):
                r['ok'] += 1
                if p.get('elapsed') is not None:
                    r['seconds'].append(p['elapsed'])
            else:
                r['fail'] += 1
                r['reasons'][p.get('failureStage') or p.get('reason')] += 1
    v2 = collections.defaultdict(lambda: {'ok': 0, 'fail': 0, 'seconds': [], 'reasons': collections.Counter()})
    for e in events:
        if e.get('eventType') == 'v2.agent.result':
            p = e['payload'] or {}
            r = v2[p.get('edgeId')]
            if p.get('outcome') in ('crossed', 'partial'):
                r['ok'] += 1
                if p.get('seconds') is not None:
                    r['seconds'].append(p['seconds'])
            else:
                r['fail'] += 1
                r['reasons'][p.get('reason')] += 1
    rows = []
    for vid, vr in v2.items():
        ve = v2_edges.get(vid)
        if not ve:
            continue
        best = None
        for lid, (a, b, kind) in legacy_geo.items():
            if lid not in legacy:
                continue
            d = max(_planar(a, ve['entry']), _planar(b, ve['exit']))
            if d <= 1.0 and abs(a[1] - ve['entry'][1]) <= 0.6 and (best is None or d < best[0]):
                best = (d, lid)
        if best is None:
            continue
        lr = legacy[best[1]]
        lt, vt = lr['ok'] + lr['fail'], vr['ok'] + vr['fail']
        if lt == 0 or vt == 0:
            continue
        lrate, vrate = lr['ok'] / lt, vr['ok'] / vt
        lmed, vmed = pct(lr['seconds'], 0.5), pct(vr['seconds'], 0.5)
        worse = vrate < lrate - 0.10 or (vrate >= lrate - 0.10 and lmed and vmed and vmed > lmed * 1.5 + 1.0)
        rows.append({'v2': vid, 'legacy': best[1], 'kind': ve.get('kind'), 'legacyOk': lr['ok'], 'legacyFail': lr['fail'], 'legacyMedian': lmed,
                     'v2Ok': vr['ok'], 'v2Fail': vr['fail'], 'v2Median': vmed, 'worse': worse,
                     'v2Reasons': dict(vr['reasons'])})
    if not v2:
        return
    w('## Quality gates (RC169f)')
    published = [x for x in v2_edges.values() if x.get('published')]
    exercised = sorted({k for k in v2 if k in v2_edges}, key=str)
    below = sorted([k for k, r in v2.items() if r['ok'] + r['fail'] >= 3 and r['ok'] / (r['ok'] + r['fail']) < 0.9], key=str)
    w('- Coverage: Core v2 exercised %d of %d published links this raid (%s). Links never exercised are unverified, not passed.' % (
        len(exercised), len(published), ', '.join('#%s' % k for k in exercised)))
    w('- Per-link gate (>= 3 attempts and >= 90%% crossed, each link on its own; target: none below): %s' % (
        ', '.join('#%s %d/%d' % (k, v2[k]['ok'], v2[k]['ok'] + v2[k]['fail']) for k in below) or 'none below'))
    shaped = [x for x in published if (x.get('lane') or 0) > 2]
    if any('lane' in x for x in v2_edges.values()):
        w('- Published Walk links with a learned lane: %d' % len(shaped))
    out['quality'] = {'published': len(published), 'exercised': len(exercised), 'belowGate': below}
    if not rows:
        w('- Parity: no passage was crossed by both legacy followers and Core v2 agents in this raid.')
        w('')
        return
    rows.sort(key=lambda r: (not r['worse'], str(r['v2'])))
    w('')
    w('### Legacy followers vs Core v2 on the same passage (parity gate)')
    w('Target: Core v2 is never worse than the followers the player led (success within 10 points, median time within 1.5x + 1 s). A row marked WORSE blocks the next RC.')
    w('')
    w('| Core v2 | legacy | kind | followers crossed/failed | median s | Core v2 crossed/failed | median s | verdict | Core v2 failures |')
    w('|---|---|---|---:|---:|---:|---:|---|---|')
    for r in rows:
        w('| #%s | #%s | %s | %d/%d | %s | %d/%d | %s | %s | %s |' % (
            r['v2'], r['legacy'], r['kind'], r['legacyOk'], r['legacyFail'], fmt(r['legacyMedian']), r['v2Ok'], r['v2Fail'], fmt(r['v2Median']),
            '**WORSE**' if r['worse'] else 'ok', ', '.join('%s %d' % kv for kv in r['v2Reasons'].items()) or '-'))
    w('')
    out['parity'] = {'passages': len(rows), 'worse': [r['v2'] for r in rows if r['worse']], 'rows': rows}


def sweep_section(events, w, out):
    """RC169h: the F12 per-link sweep. One test bot, every published Walk / Drop link several times, each link on its own (G1)."""
    starts = [e for e in events if e.get('eventType') == 'test.sweep.start']
    if not starts:
        return
    attempts = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.attempt']
    edges = {}
    for e in events:
        if e.get('eventType') == 'test.sweep.edge':
            p = e['payload'] or {}
            edges[p.get('id')] = p
    done = [e['payload'] or {} for e in events if e.get('eventType') == 'test.sweep.done']
    w('## Link sweep (RC169h)')
    for s_ev in starts:
        p = s_ev['payload'] or {}
        w('- Sweep started at %s s: %s links x %s attempts, filter "%s", not testable (no executor yet): %s' % (
            fmt(s_ev.get('raidTime')), p.get('planned'), p.get('attempts'), p.get('filter') or 'all', p.get('notTestable') or 'none'))
    by_edge = collections.defaultdict(list)
    for a in attempts:
        by_edge[a.get('edgeId')].append(a)
    verdicts = collections.Counter(x.get('verdict') for x in edges.values())
    planned = sum((s_ev['payload'] or {}).get('planned') or 0 for s_ev in starts)
    if done:
        d = done[-1]
        w('- Ended (%s) after %s s: %s of %s links finished: **%s pass, %s fail, %s unverified** (G1: >= 3 counted attempts and >= 90%% each)' % (
            d.get('reason'), d.get('seconds'), d.get('finished'), d.get('links'), d.get('pass'), d.get('fail'), d.get('unverified')))
        for cls, v in (d.get('perClass') or {}).items():
            w('  - %s: %s pass, %s fail, %s unverified' % (cls, v.get('pass'), v.get('fail'), v.get('unverified')))
    else:
        w('- The sweep did not finish (no test.sweep.done): %d of %s links have a result; %s' % (
            len(edges), planned, ', '.join('%s %d' % kv for kv in verdicts.most_common()) or 'none'))
    outcomes = collections.Counter(a.get('outcome') for a in attempts)
    w('- Attempts: %d (%s)' % (len(attempts), ', '.join('%s %d' % kv for kv in outcomes.most_common())))
    ks = collections.Counter(a.get('startCandidate') for a in attempts)
    w('- Start point used (0-2 straight back 7 / 5 / 3.5 m, 3-6 around the staging point at 5 m): %s' % ', '.join('k%s %d' % kv for kv in sorted(ks.items(), key=lambda kv: str(kv[0]))))
    bad = [x for x in edges.values() if x.get('verdict') != 'pass']
    if bad:
        w('')
        w('| link | class | verdict | crossed | partial | failed | link not used | unrouted | median s | why |')
        w('|---|---|---|---:|---:|---:|---:|---:|---:|---|')
        for x in sorted(bad, key=lambda x: (x.get('verdict') != 'fail', str(x.get('id')))):
            secs = [a.get('seconds') for a in by_edge.get(x.get('id'), []) if a.get('outcome') in ('Crossed', 'Partial') and a.get('seconds') is not None]
            w('| #%s | %s | %s | %s | %s | %s | %s | %s | %s | %s |' % (
                x.get('id'), x.get('cls'), '**%s**' % x.get('verdict') if x.get('verdict') == 'fail' else x.get('verdict'), x.get('crossed'), x.get('partial'),
                x.get('failed'), x.get('notUsed'), x.get('unrouted'), fmt(pct(secs, 0.5)), '; '.join(map(str, (x.get('reasons') or [])[:3])) or x.get('giveUp') or '-'))
        w('')
    out['sweep'] = {'planned': planned, 'results': len(edges), 'verdicts': dict(verdicts), 'attempts': len(attempts),
                    'finished': bool(done), 'failing': sorted(x.get('id') for x in edges.values() if x.get('verdict') == 'fail')}


def attribution_key(a):
    zero = a.get('zeroInput')
    if zero:
        return 'zeroInput %s %s' % (zero.get('site'), first_frames(zero.get('stack')))
    stop = a.get('lastStop')
    if stop and stop.get('ageSeconds', 99) < 1.0 and stop.get('admitted'):
        return 'stop %s %s' % (stop.get('writeKind'), first_frames(stop.get('stack')))
    handoff = a.get('lastHandoff')
    if handoff and handoff.get('ageSeconds', 99) < 1.0:
        return 'handoff %s->%s (%s)' % (handoff.get('from'), handoff.get('to'), handoff.get('reason'))
    if (a.get('mission') or {}).get('portalWaiting'):
        return 'portalQueueWait'
    if a.get('probe'):
        return 'probe %s/%s' % (a['probe'].get('kind'), a['probe'].get('stage'))
    mover = a.get('mover') or {}
    if not mover.get('hasPath'):
        return 'owner %s, no mover path (idle follow)' % a.get('owner')
    return 'owner %s, mover has path' % a.get('owner')


def first_frames(stack, n=2):
    if not stack:
        return ''
    return ' < '.join(stack.split(' < ')[:n])


def short(items):
    if not items:
        return '-'
    return '; '.join('%s(%s)' % (i.get('writer'), i.get('seconds', i.get('count'))) for i in items)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('log')
    default_source = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'BotTraversal-1.0.1-SOURCE', 'src')
    parser.add_argument('--source', default=default_source)
    parser.add_argument('--out')
    args = parser.parse_args()
    parts = resolve_parts(args.log)
    report, summary = analyze(parts, args.source)
    out = args.out or re.sub(r'\.jsonl$', '', parts[0]) + '.report.md'
    with open(out, 'w', encoding='utf-8') as handle:
        handle.write(report)
    with open(re.sub(r'\.md$', '', out) + '.json', 'w', encoding='utf-8') as handle:
        json.dump(summary, handle, ensure_ascii=False, indent=1, default=str)
    print(report)
    print('Report written: ' + out)


if __name__ == '__main__':
    main()
