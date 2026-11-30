#!/usr/bin/env python3
"""RC175: join several raid reports into one acceptance-matrix table (roadmap RC175, handoff document 1.2).
RC176: a core column (v2 / legacy / mixed: which core drove the PIT followers) and the default switch gate.

    python -I QA/Build-AcceptanceMatrix.py <report.json | log.jsonl | Logs directory> [...] [--out matrix.md] [--reanalyze]

Each raid's `matrix` block comes from QA/Analyze-RaidLog.py (RC175+). A .jsonl without a report, or a report written by an
older analyzer (no `matrix` block), is analyzed again when its .jsonl is next to it. Prints the table and writes it to --out
when given.
"""
import argparse
import glob
import json
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ANALYZER = os.path.join(HERE, 'Analyze-RaidLog.py')

TARGETS = [
    ('attemptFailurePct', 'attempt fail %'),
    ('noAttemptPer10Min', 'no-attempt /10m'),   # RC203: failure episodes; every ladder step's failure is the reference below
    ('noAttemptStepsPer10Min', 'no-attempt steps /10m'),
    ('teleportsPer4BotsPer10Min', 'teleports /4 bots /10m'),
    ('stuckOver8s', 'stuck > 8 s'),
    ('stillBeyondFollowPct', 'still % (beyond follow distance)'),   # RC201: the target; the two below are references
    ('stillExcludingLinesPct', 'still % (not in a line)'),   # RC197: the handoff 1.2 target; the raw % below is a reference
    ('stillWhilePlayerMovesPct', 'still % raw'),
    ('rejoinP90', 'rejoin p90 s'),
    ('gapP90', 'hand-over gap p90 s'),   # RC197: the RC169b gate; the line wait below is a reference
    ('waitP90', 'wait p90 s'),
    ('brakePct', 'brakes %'),
    ('frameMeanMs', 'frame ms'),
]

# The matrix of the roadmap (RC175): every value should be covered by at least one raid that met every target.
MAPS = ['bigmap', 'interchange', 'sandbox']
TARGET_MODES = ['Native', 'Orbit', 'QuestingBotsSim', 'LootingBotsSim']
ROLE_FAMILIES = {'BlackDiv': 'blackdiv', 'RUAF': 'ruaf', 'UNTAR': 'untar'}
# RC176 (roadmap): PIT followers go to Core v2 by default once the KPI of PIT followers on Core v2 is, three raids in a row
# and over two maps, no worse than the legacy core's. A raid counts when it is long enough to say something.
GATE_RAIDS, GATE_MAPS, GATE_MIN_MINUTES = 3, 2, 3.0
LOWER_IS_BETTER = [k for k, _ in TARGETS]   # RC197: the reference rows are compared too (the legacy core's raids have them)
WORSE_MARGIN = 0.1   # a Core v2 mean more than 10 % (and 0.01) above the legacy core's is worse
MANUAL = ['forward and reverse on the same links', 'stop half-way and walk on', 'combat interruption (fights in the log count)']


def map_family(name):
    n = (name or '').lower()
    return 'sandbox' if n.startswith('sandbox') else n


def analyze(jsonl):
    subprocess.run([sys.executable, '-I', ANALYZER, jsonl], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, check=False)
    report = jsonl[:-len('.jsonl')] + '.report.json'
    return report if os.path.exists(report) else None


def collect(paths, reanalyze):
    reports = []
    for p in paths:
        items = []
        if os.path.isdir(p):
            items = sorted(glob.glob(os.path.join(p, '*.jsonl'))) + sorted(glob.glob(os.path.join(p, '*.report.json')))
        else:
            items = [p]
        for item in items:
            if item.endswith('.jsonl'):
                report = item[:-len('.jsonl')] + '.report.json'
            elif item.endswith('.report.json'):
                report = item
            else:
                continue
            if report in (r for r, _ in reports):
                continue
            jsonl = report[:-len('.report.json')] + '.jsonl'
            data = load(report)
            # RC176: a report from before the cell said which core drove the PIT followers is analyzed again too
            stale = data is not None and 'pitCore' not in ((data.get('matrix') or {}).get('cell') or {})
            # RC197: and one from before the reference rows (the gate is the hand-over gap and the still % not in a line)
            # RC201: and one from before the still % beyond the follow distance
            # RC201 migration: reports from before RC201's gate are analyzed again (was: stale = stale or (data is not None and (data.get('matrix') or {}).get('gates') != 'rc197'))
            # RC203: and one from before the failure episodes and the intended stops
            # RC203 migration: reports from before RC203's gate are analyzed again (was: stale = stale or (data is not None and (data.get('matrix') or {}).get('gates') != 'rc201'))
            # RC204: and one from before the RC204 section
            # RC204 migration: reports from before RC204's gate are analyzed again (was: stale = stale or (data is not None and (data.get('matrix') or {}).get('gates') != 'rc203'))
            # RC205 migration: the stale check moved to rc205 (was: != 'rc204'); RC206 migration: the stale check moved to rc206 (was: != 'rc205')
            # RC207 migration: the stale check moved to rc207 (was: != 'rc206')
            # RC208 migration: the stale check moved to rc208 (was: != 'rc207')
            # RC209 migration: the stale check moved to rc209 (was: != 'rc208')
            stale = stale or (data is not None and (data.get('matrix') or {}).get('gates') != 'rc209')
            if (data is None or 'matrix' not in data or stale or reanalyze) and os.path.exists(jsonl):
                report = analyze(jsonl) or report
                data = load(report)
            if data is None or 'matrix' not in data:
                print('skipped (no matrix block, no .jsonl next to it): ' + report, file=sys.stderr)
                continue
            reports.append((report, data))
    return reports


def load(path):
    try:
        with open(path, encoding='utf-8') as handle:
            return json.load(handle)
    except (OSError, ValueError):
        return None


def mark(t):
    if not t:
        return 'n/a'
    if t.get('reference'):   # RC197: a reference row, never a miss
        return '(%s)' % t['value']
    return ('%s' % t['value']) + ('' if t['pass'] else ' X')


def build(reports):
    md = ['# Acceptance matrix (RC175)', '', '%d raids. X marks a value that misses the handoff document 1.2 target.' % len(reports), '']
    md.append('| raid | version | map | min | bots | core | PassThrough | no spawns | Fika host | sources | ' + ' | '.join(l for _, l in TARGETS) + ' | met |')
    md.append('|' + '---|' * (10 + len(TARGETS) + 1))
    rows = []
    for path, data in reports:
        m = data['matrix']
        c, t = m.get('cell') or {}, m.get('targets') or {}
        sources = sorted(set(list((c.get('targetModes') or {}).keys()) + list((c.get('roles') or {}).keys())))
        met = not m.get('failing')
        rows.append((path, c, t, met, m.get('failing') or []))
        name = os.path.basename(path).replace('.report.json', '')
        md.append('| %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s |' % (
            name, c.get('version'), c.get('map'), c.get('minutes'), c.get('followers'), core_of(c) or '?', on(c.get('passThrough')), on(c.get('noSpawns')),
            on(c.get('fikaHost')), ', '.join(sources) or '-', ' | '.join(mark(t.get(k)) for k, _ in TARGETS), 'yes' if met else 'no'))
    md += ['', '## Coverage', '', '| dimension | value | raids | raids that met every target |', '|---|---|---:|---:|']
    missing = []

    def cover(dim, value, pick):
        hit = [r for r in rows if pick(r[1])]
        good = [r for r in hit if r[3]]
        md.append('| %s | %s | %d | %d |' % (dim, value, len(hit), len(good)))
        if not good:
            missing.append('%s %s' % (dim, value))

    for name in MAPS:
        cover('map', name, lambda c, n=name: map_family(c.get('map')) == n)
    cover('followers', '1', lambda c: c.get('followers') == 1)
    cover('followers', '4', lambda c: (c.get('followers') or 0) >= 4)
    for value in (True, False):
        cover('PassThrough', on(value), lambda c, v=value: bool(c.get('passThrough')) == v)
    cover('Fika host', 'on', lambda c: bool(c.get('fikaHost')))
    cover('F4 regroup', 'player teleports > 0', lambda c: (c.get('playerTeleports') or 0) > 0)
    cover('combat', 'fights > 0', lambda c: (c.get('fights') or 0) > 0)
    for mode in TARGET_MODES:
        cover('source', mode, lambda c, m=mode: (c.get('targetModes') or {}).get(m, 0) > 0)
    for label, key in ROLE_FAMILIES.items():
        cover('source', label, lambda c, k=key: any(k in r.lower() for r in (c.get('roles') or {})))
    md += ['', '## Not met', '']
    failing = [(p, f) for p, _, _, met, f in rows if not met]
    if not failing and not missing:
        md.append('- none')
    for p, f in failing:
        md.append('- %s: %s' % (os.path.basename(p).replace('.report.json', ''), ', '.join(f)))
    for m in missing:
        md.append('- not covered by a raid that met every target: ' + m)
    md += gate_lines(rows)   # RC176
    md += ['', '## Checked by hand (not in the log)', ''] + ['- ' + m for m in MANUAL]
    md.append('- the routes: each source one route over 100 m through at least 2 links (the sweep and target events show the links crossed)')
    return '\n'.join(md) + '\n'


def on(v):
    return 'on' if v else 'off'


def core_of(c):
    """'v2' (every PIT follower on Core v2), 'legacy' (none), 'mixed', or None (a raid from before RC172b2 wrote it)."""
    v = c.get('pitCore')
    return {'All': 'v2', 'None': 'legacy', 'EveryOther': 'mixed'}.get(v)


def gate(rows):
    """RC176: the default switch gate over rows of (path, cell, targets, met, failing) in time order. Returns a dict:
    counted - the raids that count (Core v2 for every follower, at least one follower, GATE_MIN_MINUTES long);
    streak - the latest of those in a row that met every target; maps - their map families; legacy - per target, the
    legacy core's mean and Core v2's over the streak (None when there is no legacy raid); ok - the gate is met."""
    counted = [r for r in rows if core_of(r[1]) == 'v2' and (r[1].get('followers') or 0) >= 1 and (r[1].get('minutes') or 0) >= GATE_MIN_MINUTES]
    streak = []
    for r in reversed(counted):
        if not r[3]:
            break
        streak.append(r)
    streak.reverse()
    maps = sorted(set(map_family(r[1].get('map')) for r in streak))
    legacy_rows = [r for r in rows if core_of(r[1]) == 'legacy' and (r[1].get('minutes') or 0) >= GATE_MIN_MINUTES]
    compare, worse = {}, []
    if legacy_rows and streak:
        for key in LOWER_IS_BETTER:
            lv = [r[2][key]['value'] for r in legacy_rows if key in r[2]]
            vv = [r[2][key]['value'] for r in streak if key in r[2]]
            if lv and vv:
                lm, vm = sum(lv) / len(lv), sum(vv) / len(vv)
                compare[key] = (round(lm, 3), round(vm, 3))
                if vm > lm * (1 + WORSE_MARGIN) + 0.01:
                    worse.append(key)
    ok = len(streak) >= GATE_RAIDS and len(maps) >= GATE_MAPS and not worse
    return {'counted': counted, 'streak': streak, 'maps': maps, 'legacy': compare if legacy_rows else None, 'worse': worse, 'ok': ok}


def gate_lines(rows):
    g = gate(rows)
    md = ['', '## RC176 default switch gate (PIT followers on Core v2)', '']
    md.append('- Rule: the last %d raids in a row with every PIT follower on Core v2 (%.0f min or longer) met every target, over %d maps or more, and no target worse than the legacy core\'s'
              % (GATE_RAIDS, GATE_MIN_MINUTES, GATE_MAPS))
    md.append('- Raids that count: %d; the latest run that met every target: %d (%s), maps %s'
              % (len(g['counted']), len(g['streak']), ', '.join(os.path.basename(r[0]).replace('.report.json', '') for r in g['streak'][-GATE_RAIDS:]) or '-',
                 ', '.join(g['maps']) or '-'))
    if g['legacy'] is None:
        md.append('- Legacy core: no raid with every PIT follower on the legacy core (%.0f min or longer) in these logs - the targets alone decide' % GATE_MIN_MINUTES)
    else:
        md.append('- Legacy core mean vs Core v2 over the run: ' + ', '.join('%s %s / %s' % (k, lv, vv) for k, (lv, vv) in g['legacy'].items()))
        if g['worse']:
            md.append('  - **worse than the legacy core: %s**' % ', '.join(g['worse']))
    md.append('- Gate: **%s**' % ('met' if g['ok'] else 'not met'))
    return md


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('paths', nargs='+')
    parser.add_argument('--out')
    parser.add_argument('--reanalyze', action='store_true', help='analyze every .jsonl again')
    args = parser.parse_args()
    reports = collect(args.paths, args.reanalyze)
    if not reports:
        print('no raid reports with a matrix block', file=sys.stderr)
        return 1
    text = build(reports)
    if args.out:
        with open(args.out, 'w', encoding='utf-8') as handle:
            handle.write(text)
    sys.stdout.buffer.write(text.encode('utf-8'))
    return 0


if __name__ == '__main__':
    sys.exit(main())
