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

    per_bot = collections.defaultdict(list)
    for e in events:
        if e.get('eventType') == 'followerSnapshot':
            p = e['payload']
            per_bot[nick(e)].append((e['raidTime'], p.get('leaderDistance', 0), p.get('displacement', 0), bool(p.get('combat'))))
    result = {}
    for bot, snaps in per_bot.items():
        moving_still = 0
        for t, lead, disp, combat in snaps:
            if disp < 0.15 and lead > 3:
                a, b = player_pos(t - 1), player_pos(t)
                if a and b and dist(a, b) > 1.0:
                    moving_still += 1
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
        w('- ABPS %s, zombie survival %s' % (abps.get('version'), abps.get('zombieSurvival')))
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
    w('| bot | snapshots | player moving & bot still | % | still windows >=1.5s | total s | longest | windows while player moving | s |')
    w('|---|---:|---:|---:|---:|---:|---|---:|---:|')
    for bot, k in kpi.items():
        lw = k['longestStillWindow']
        w('| %s | %d | %d | %s | %d | %s | %s | %d | %s |' % (bot, k['snapshots'], k['playerMovingBotStillSnapshots'],
                                                    k['playerMovingBotStillPercent'], k['stillWindowsOver1p5s'],
                                                    k['stillWindowSeconds'],
                                                    '%.1f-%.1f' % tuple(lw) if lw else '-',
                                                    k['stillWhileLeaderMovingWindows'], k['stillWhileLeaderMovingSeconds']))
    w('')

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
    w('')
    w('## Event volume (top 20)')
    for name, n in by_type.most_common(20):
        w('- %s: %d' % (name, n))
    return '\n'.join(md) + '\n', out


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
