#!/usr/bin/env python3
"""RC175: join several raid reports into one acceptance-matrix table (roadmap RC175, handoff document 1.2).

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
    ('noAttemptPer10Min', 'no-attempt /10m'),
    ('teleportsPer4BotsPer10Min', 'teleports /4 bots /10m'),
    ('stuckOver8s', 'stuck > 8 s'),
    ('stillWhilePlayerMovesPct', 'still %'),
    ('rejoinP90', 'rejoin p90 s'),
    ('waitP90', 'wait p90 s'),
    ('brakePct', 'brakes %'),
    ('frameMeanMs', 'frame ms'),
]

# The matrix of the roadmap (RC175): every value should be covered by at least one raid that met every target.
MAPS = ['bigmap', 'interchange', 'sandbox']
TARGET_MODES = ['Native', 'Orbit', 'QuestingBotsSim', 'LootingBotsSim']
ROLE_FAMILIES = {'BlackDiv': 'blackdiv', 'RUAF': 'ruaf', 'UNTAR': 'untar'}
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
            if (data is None or 'matrix' not in data or reanalyze) and os.path.exists(jsonl):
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
    return ('%s' % t['value']) + ('' if t['pass'] else ' X')


def build(reports):
    md = ['# Acceptance matrix (RC175)', '', '%d raids. X marks a value that misses the handoff document 1.2 target.' % len(reports), '']
    md.append('| raid | version | map | min | bots | PassThrough | zombie | Fika host | sources | ' + ' | '.join(l for _, l in TARGETS) + ' | met |')
    md.append('|' + '---|' * (9 + len(TARGETS) + 1))
    rows = []
    for path, data in reports:
        m = data['matrix']
        c, t = m.get('cell') or {}, m.get('targets') or {}
        sources = sorted(set(list((c.get('targetModes') or {}).keys()) + list((c.get('roles') or {}).keys())))
        met = not m.get('failing')
        rows.append((path, c, t, met, m.get('failing') or []))
        name = os.path.basename(path).replace('.report.json', '')
        md.append('| %s | %s | %s | %s | %s | %s | %s | %s | %s | %s | %s |' % (
            name, c.get('version'), c.get('map'), c.get('minutes'), c.get('followers'), on(c.get('passThrough')), on(c.get('zombie')),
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
        cover('zombie mode', on(value), lambda c, v=value: bool(c.get('zombie')) == v)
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
    md += ['', '## Checked by hand (not in the log)', ''] + ['- ' + m for m in MANUAL]
    md.append('- the routes: each source one route over 100 m through at least 2 links (the sweep and target events show the links crossed)')
    return '\n'.join(md) + '\n'


def on(v):
    return 'on' if v else 'off'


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
