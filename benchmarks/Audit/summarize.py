"""Aggregates a run of run.sh (one directory of CSVs) into per-row medians of meat and lit.

Usage: summarize.py <run dir> [out.csv]

Exits with 1, after writing what it can, when the run is incomplete or a value check fails:
- a launch in plan.txt has no CSV, or progress.txt does not show it exiting with 0 (plan.txt is required);
- a CSV has an #error line, a bad or duplicate row, or a value that is not finite;
- the rows of one (mode, backend, set) differ between launches (both libraries, every round);
- a value dump is missing for a row, its two files differ in size, or a value differs by more than 1e-3.
  The one known exception, stated in README.md, is `sequence` at the end of the timed frames, which may
  differ by up to 1 (a loop boundary); it is counted and listed, not treated as an error.

Ratios are meat / lit of the medians over rounds, from unrounded values. A round is a win when meat < lit,
a tie when equal, a loss otherwise.
"""
import csv, glob, math, os, re, statistics, struct, sys

METRICS = ['frame_med_us', 'frame_mean_us', 'frame_p95_us', 'frame_max_us', 'create_us', 'first_update_us',
           'create_first_us', 'cpu_us_per_frame', 'alloc_per_frame_B', 'gc0_per_kframe', 'gc2_per_kframe',
           'mem_managed_B', 'mem_native_B', 'after_managed_B', 'frames', 'block']
TOL, BOUNDARY = 1e-3, ('sequence', 'end')
run = sys.argv[1]
out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(run, 'summary.csv')
name = re.compile(r'^(manual|loop|w2)-(Mono2x|IL2CPP|CoreCLR)-(main|validation|odd|small)-(meat|lit)-(\d+)\.csv$')
errors = []

plan_path = os.path.join(run, 'plan.txt')
if not os.path.exists(plan_path): sys.exit('no plan.txt in ' + run)
plan = [tuple(l.split()) for l in open(plan_path, encoding='utf-8') if l.strip()]
exits = {}
if os.path.exists(os.path.join(run, 'progress.txt')):
    for l in open(os.path.join(run, 'progress.txt'), encoding='utf-8'):
        p = l.split()
        if len(p) >= 6: exits[tuple(p[:5])] = p[5]
for mode, be, st, lib, k in plan:
    if exits.get((mode, be, st, lib, k)) != 'exit=0': errors.append('launch %s did not exit with 0: %s' % ((mode, be, st, lib, k), exits.get((mode, be, st, lib, k))))
    if not os.path.exists(os.path.join(run, '%s-%s-%s-%s-%s.csv' % (mode, be, st, lib, k))): errors.append('missing CSV for %s' % ((mode, be, st, lib, k),))
planned = {(m, b, s, int(k), l) for m, b, s, l, k in plan}

data = {}   # (mode, be, set, round, lib) -> {(work, n, metric): value}
for path in sorted(glob.glob(os.path.join(run, '*.csv'))):
    base = os.path.basename(path)
    if os.path.abspath(path) == os.path.abspath(out): continue
    m = name.match(base)
    if not m: errors.append('unexpected file ' + base); continue
    mode, be, st, lib, k = m.groups()
    if (mode, be, st, int(k), lib) not in planned: errors.append('not in plan.txt: ' + base)
    rows = {}
    for r in csv.reader(open(path, encoding='utf-8')):
        if not r: continue
        if r[0] == '#error': errors.append(base + ': ' + ','.join(r[1:])[:300]); continue
        if r[0].startswith('#'): continue
        if len(r) != 6: errors.append(base + ': bad row ' + ','.join(r)); continue
        key = (r[2], int(r[3]), r[4])
        if key in rows: errors.append(base + ': duplicate ' + str(key)); continue
        v = float(r[5])
        if not math.isfinite(v): errors.append(base + ': not finite ' + str(key))
        rows[key] = v
    data[(mode, be, st, int(k), lib)] = rows

# Every launch of one (mode, backend, set) must have the same rows.
for g in sorted({k[:3] for k in data}):
    launches = {k: set(v) for k, v in data.items() if k[:3] == g}
    union = set().union(*launches.values())
    for k, keys in sorted(launches.items()):
        for key in sorted(union - keys): errors.append('%s: %s missing' % (k, key))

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

# Values: for every row of every launch, both dumps (after 30 frames and at the end) of both libraries.
compared, worst, boundary = 0, 0.0, []
for (mode, be, st, k, lib), rows in sorted(data.items()):
    if lib != 'meat': continue
    d = os.path.join(run, 'dump-%s-%s-%s-%d' % (mode, be, st, k))
    for work, n in sorted({(r[0], r[1]) for r in rows if r[2] == 'frame_med_us'}):
        if work == 'idle': continue
        for when in ('30', 'end'):
            fm = os.path.join(d, 'meat_%s_%d_%s.bin' % (work, n, when)); fl = os.path.join(d, 'lit_%s_%d_%s.bin' % (work, n, when))
            if not (os.path.exists(fm) and os.path.exists(fl)): errors.append('dump missing: %s %s %d %s' % (d, work, n, when)); continue
            a, b = open(fm, 'rb').read(), open(fl, 'rb').read()
            if len(a) != len(b): errors.append('dump sizes differ: ' + fm); continue
            c = len(a) // 4
            x, y = struct.unpack('<%df' % c, a), struct.unpack('<%df' % c, b)
            if not all(map(math.isfinite, x + y)): errors.append('dump not finite: ' + fm); continue
            diff = max((abs(p - q) for p, q in zip(x, y)), default=0.0)
            compared += 1
            if diff <= TOL: worst = max(worst, diff)
            elif (work, when) == BOUNDARY and diff <= 1.0: boundary.append((os.path.relpath(fm, run), diff))
            else: errors.append('values differ by %g: %s' % (diff, os.path.relpath(fm, run)))
print('launches', len(data), 'of', len(plan), 'cells', len(cells))
print('dump pairs compared:', compared, 'largest difference within tolerance:', worst, 'loop-boundary exceptions:', len(boundary))
for o in boundary: print('  boundary', o)
print('errors:', len(errors))
for e in errors[:60]: print('  ' + e)
print('wrote', out)
sys.exit(1 if errors else 0)
