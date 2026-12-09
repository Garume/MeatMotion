"""Aggregates a run of run.sh (one directory of CSVs) into per-row medians of meat and lit.

Usage: pool72.py <run dir> [out.csv]
Files are named <mode>-<backend>-<set>-<lib>-<round>.csv. Every (mode, backend, set, round) must have both
libraries, every row present in one library must be present in the other, and a key may appear only once per
file: anything else is an error, not a skipped row. Ratios are meat / lit of the medians over rounds, from
unrounded values; a round is a win when meat < lit, a tie when equal, a loss otherwise.
"""
import csv, glob, os, re, statistics, sys, struct

METRICS = ['frame_med_us', 'frame_mean_us', 'frame_p95_us', 'create_us', 'first_update_us', 'create_first_us',
           'cpu_us_per_frame', 'gc0_per_kframe', 'mem_managed_B', 'mem_native_B', 'after_managed_B']
run = sys.argv[1]
out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(run, 'summary.csv')
name = re.compile(r'^(manual|loop|w2)-(Mono2x|IL2CPP|CoreCLR)-(main|validation|odd)-(meat|lit)-(\d+)\.csv$')
data = {}   # (mode, be, set, round, lib) -> {(work, n, metric): value}
errors = []
for path in sorted(glob.glob(os.path.join(run, '*.csv'))):
    base = os.path.basename(path)
    if base == os.path.basename(out): continue
    m = name.match(base)
    if not m: errors.append('unexpected file ' + base); continue
    mode, be, st, lib, k = m.groups()
    rows = {}
    for r in csv.reader(open(path, encoding='utf-8')):
        if not r: continue
        if r[0] == '#error': errors.append(base + ': ' + ','.join(r[1:])[:300]); continue
        if r[0].startswith('#'): continue
        if len(r) != 6: errors.append(base + ': bad row ' + ','.join(r)); continue
        key = (r[2], int(r[3]), r[4])
        if key in rows: errors.append(base + ': duplicate ' + str(key)); continue
        rows[key] = float(r[5])
    data[(mode, be, st, int(k), lib)] = rows
groups = sorted({k[:4] for k in data})
for g in groups:
    for lib in ('meat', 'lit'):
        if g + (lib,) not in data: errors.append('missing %s for %s' % (lib, g))
    if g + ('meat',) in data and g + ('lit',) in data:
        a, b = set(data[g + ('meat',)]), set(data[g + ('lit',)])
        for key in sorted(a ^ b): errors.append('%s: %s only in one library' % (g, key))
cells = {}
for (mode, be, st, k, lib), rows in data.items():
    for (work, n, metric), v in rows.items():
        if metric in METRICS: cells.setdefault((mode, be, st, work, n, metric), {}).setdefault(k, {})[lib] = v
with open(out, 'w', newline='', encoding='utf-8') as f:
    w = csv.writer(f)
    w.writerow(['mode', 'backend', 'set', 'workload', 'n', 'metric', 'rounds', 'meat_median', 'lit_median', 'ratio', 'wins', 'ties', 'losses', 'meat_rounds', 'lit_rounds'])
    for key in sorted(cells):
        rounds = sorted(r for r, v in cells[key].items() if 'meat' in v and 'lit' in v)
        if not rounds: continue
        ms = [cells[key][r]['meat'] for r in rounds]; ls = [cells[key][r]['lit'] for r in rounds]
        mm, lm = statistics.median(ms), statistics.median(ls)
        wins = sum(1 for x, y in zip(ms, ls) if x < y); ties = sum(1 for x, y in zip(ms, ls) if x == y)
        w.writerow(list(key) + [len(rounds), repr(mm), repr(lm), repr(mm / lm) if lm else '', wins, ties, len(rounds) - wins - ties,
                                ' '.join(repr(x) for x in ms), ' '.join(repr(x) for x in ls)])
# Values: every dump of meat against the same dump of lit.
worst, files, over = 0.0, 0, []
for d in sorted(glob.glob(os.path.join(run, 'dump-*'))):
    for m in glob.glob(os.path.join(d, 'meat_*.bin')):
        l = os.path.join(d, 'lit_' + os.path.basename(m)[5:])
        if not os.path.exists(l): errors.append('dump without lit: ' + m); continue
        a, b = open(m, 'rb').read(), open(l, 'rb').read()
        if len(a) != len(b): errors.append('dump sizes differ: ' + m); continue
        n = len(a) // 4
        x, y = struct.unpack('<%df' % n, a), struct.unpack('<%df' % n, b)
        diff = max((abs(p - q) for p, q in zip(x, y)), default=0.0)
        files += 1
        worst = max(worst, diff)
        if diff > 1e-3: over.append((os.path.relpath(m, run), diff))
print('files', len(data), 'groups', len(groups), 'cells', len(cells))
print('value dumps compared:', files, 'largest absolute difference:', worst, 'over 1e-3:', len(over))
for o in over[:20]: print('  over', o)
print('errors:', len(errors))
for e in errors[:40]: print('  ' + e)
print('wrote', out)
sys.exit(1 if errors else 0)
