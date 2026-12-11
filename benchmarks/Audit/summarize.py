"""Aggregates a run of run.sh (or run-v116.sh) into per-row values of meat and lit, and the gates.

Usage: summarize.py <run dir> [out.csv] [--fail-on-gate]

--fail-on-gate: also exit with 2 when a gate check is FAIL (without it, FAIL is reported, not an exit code).

Exits with 1, after writing what it can, when the run is incomplete or a value check fails:
- a launch in plan.txt has no CSV, or progress.txt does not show it exiting with 0 (plan.txt is required);
- a launch lacks a metric that a gate judges for its set (REQUIRED below), even if every launch lacks it;
- a CSV has an #error line (an exception or error the player logged, a workload whose values did not move in
  30 frames), a bad or duplicate row, or a value that is not finite;
- the rows of one (mode, backend, set) differ between launches (every library, every round);
- a value dump is missing for a row, its two files differ in size, or a value differs by more than 1e-3.
  The one known exception, stated in README.md, is `sequence` at the end of the timed frames, which may
  differ by up to 1 (a loop boundary); it is counted and listed, not treated as an error.

summary.csv, one line per (mode, backend, set, workload, n, metric):
  meat_median, lit_median, base_median   medians over rounds
  ratio                                  meat_median / lit_median (kept for tables.py)
  paired_ratio, paired_min, paired_max   median, min and max over rounds of that round's meat / lit
  wins, ties, losses                     rounds in which meat was lower, equal, higher
  verdict (time metrics, 6 rounds or more; plan-fable-2026-12-11 2.4): loss when paired_ratio > 1.05 and meat
  was higher in at least 7/8 of the rounds; win when paired_ratio < 0.95 and lower in at least 7/8; otherwise
  tie. A row whose medians differ by 1 us or less is a tie. Fewer rounds (the worker-count rows): no verdict.
gates.csv: each check of gates U1, U2 and U3 (plan section 1) with its value, its limit and pass / FAIL / n/a.
  A gate compares the paired ratio (the median over rounds of meat / lit) with its limit; the 7/8 rule is the
  verdict column's only, shown next to the gate for reference. A 0 B per frame check takes the largest value of
  all rounds; a worst-frame check takes the 7/8 rank of the rounds' worst frames (one round's spike may pass).
  Ratios in the gates are paired_ratio, the memory ratios too. n/a: the value could not be measured (allocations
  on a runtime and launch that cannot count them, a LitMotion value of 0 or less as the denominator).
A round whose value is void (a heap growth across a creation in which a collection ran, allocations a launch
could not count) is left out of that cell; the cell keeps the other rounds and says how many it has.
The sets of run.sh have expected rows (EXPECTED below, the same as AuditProbe.cs): a launch that lacks one of
them, or its frame_med_us, fails, and so does a value dump of the wrong size (mix rows 18 floats per tween, ui
rows 11 per item) or an empty one.
"""
import csv, glob, math, os, re, statistics, struct, sys

METRICS = ['frame_med_us', 'frame_mean_us', 'frame_tmean_us', 'frame_p95_us', 'frame_max_us', 'create_us', 'first_update_us',
           'create_first_us', 'cpu_us_per_frame', 'alloc_per_frame_B', 'alloc_late_per_frame_B', 'gc0_per_kframe', 'gc2_per_kframe',
           'mem_managed_B', 'mem_native_B', 'after_managed_B', 'frames', 'block',
           # single-workload launches (RunSeries)
           'create_cold_us', 'cold_create_first_us', 'cold_frame_us', 'steady_after_frames', 'wall_med_us',
           'create_warm_us', 'heap_per_tween_B', 'heap_cold_per_tween_B', 'running_managed_B', 'create_warm_gc0',
           'retained_managed_B', 'retained_native_B', 'update_med_us', 'overlaps',
           'mem_managed_per_tween_B', 'mem_native_per_tween_B', 'mem_private_per_tween_B', 'retained_private_B', 'steady_frame_med_us', 'steady_frame_p95_us', 'steady_update_med_us',
           'create_cold_gc0', 'running_private_B', 'cold_cpu_cycles', 'warmup_done_before_create', 'warmup_after_create_us', 'create_steady_gc0', 'create_steady_us', 'first_update_steady_us', 'create_first_steady_us', 'steady_frames_before']
TIME = {'frame_tmean_us', 'steady_frame_med_us', 'steady_frame_p95_us', 'frame_med_us', 'frame_mean_us', 'frame_p95_us', 'frame_max_us', 'create_us', 'first_update_us', 'create_first_us',
        'cpu_us_per_frame', 'create_cold_us', 'cold_create_first_us', 'cold_frame_us', 'wall_med_us', 'create_warm_us',
        'create_steady_us', 'first_update_steady_us', 'create_first_steady_us'}
TOL, BOUNDARY = 1e-3, ('sequence', 'end')
args = [a for a in sys.argv[1:] if a != '--fail-on-gate']
fail_on_gate = '--fail-on-gate' in sys.argv[1:]
run = args[0]
out = args[1] if len(args) > 1 else os.path.join(run, 'summary.csv')
gates_out = os.path.join(os.path.dirname(out), 'gates.csv')
name = re.compile(r'^([a-z0-9]+)-(Mono2x|IL2CPP|CoreCLR)-([A-Za-z0-9.\-]+)-(meat|lit|base|basew)-(\d+)\.csv$')
errors = []
UI = ('ui-fade', 'ui-move', 'ui-pulse', 'ui-screen')
SCALE = [('ui-mixed', 4096), ('ui-mixed', 64000), ('natural-end', 4096), ('natural-end', 64000), ('v3-natural', 4096), ('v3-natural', 64000),
         ('color-mixed', 4096), ('color-mixed', 64000), ('type-natural', 4096), ('type-natural', 64000), ('sequence', 2048), ('sequence', 32000),
         ('transform-mixed', 4096), ('transform-mixed', 16384)]
INFO = ([('first-uniform', 64000)] + [('uniform', n) for n in (16, 256, 4096, 64000)] + [(w, n) for w in ('churn', 'delay-loop-cancel', 'interactive') for n in (256, 4096, 64000)] +
        [('seek', n) for n in (128, 2048, 32000)] + [(w, n) for w in ('transform-roots', 'transform-shared') for n in (256, 4096, 16384)] +
        [('v3-ui', 4096), ('v3-ui', 64000)] + [(w, 64000) for w in ('natural-oncomplete', 'natural-closure', 'natural-await', 'natural-asyncawait', 'ui-closure', 'ui-loopcallback')] +
        [(w, n) for w in ('ui-mixed', 'natural-end') for n in (1000, 5000)])
def expected(mode, st, lib):
    """(workload, n) rows a launch of run.sh must have timed; None for sets this script does not know (old runs)."""
    peak = [('idle-after-peak', 0)] if lib != 'base' else []
    if mode == 'mem': return []
    if st == 'ui': return [('idle', 0)] + [(w, n) for w in UI for n in (1, 4, 16, 64, 256)] + peak
    if st == 'scale': return SCALE + peak
    if st == 'info': return INFO + peak
    if st == 'scale64k': return [x for x in SCALE if x[1] == 64000] + peak
    if st.startswith('mix.'): return [(st[4:], 50000)]
    if st.startswith('cold.'): r, n = st[5:].rsplit('.', 1); return [(r, int(n))]
    return None
def required(mode, st, work):
    """Metrics the gates judge for a row of this set, which every launch must have."""
    if mode == 'mem': return ['mem_managed_per_tween_B', 'retained_managed_B', 'mem_private_per_tween_B', 'retained_private_B']
    if work in ('idle', 'idle-after-peak'): return ['frame_med_us', 'frame_tmean_us'] if st == 'ui' else ['frame_med_us']
    if st.startswith('mix.'): return ['frame_med_us', 'steady_frame_med_us', 'create_first_steady_us', 'alloc_per_frame_B', 'alloc_late_per_frame_B']
    if st == 'ui': return ['frame_med_us', 'frame_tmean_us', 'frame_p95_us', 'frame_max_us', 'create_warm_us', 'alloc_per_frame_B'] + (['frame_mean_us'] if work == 'ui-screen' else [])
    if st.startswith('cold.'): return ['frame_med_us', 'cold_create_first_us']
    if st in ('scale', 'info', 'scale64k'): return ['frame_med_us', 'alloc_per_frame_B']
    return ['frame_med_us']
def floats_per(work, n):
    if work.startswith('mix50k'): return 18 * n
    if work in UI: return 11 * n
    return None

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
allocmode = {}  # (mode, be, set, round, lib) -> how the launch counted allocations (thread, monoused, none)
control = {}    # (mode, be, set, round, lib) -> (small objects until the counter moved, -1 never; its step in bytes)
for path in sorted(glob.glob(os.path.join(run, '*.csv'))):
    base = os.path.basename(path)
    if os.path.abspath(path) in (os.path.abspath(out), os.path.abspath(gates_out)): continue
    m = name.match(base)
    if not m: errors.append('unexpected file ' + base); continue
    mode, be, st, lib, k = m.groups()
    if (mode, be, st, int(k), lib) not in planned: errors.append('not in plan.txt: ' + base)
    rows = {}
    for r in csv.reader(open(path, encoding='utf-8')):
        if not r: continue
        if r[0] == '#error': errors.append(base + ': ' + ','.join(r[1:])[:300]); continue
        if r[0] == '#runtime':
            am = next((x[6:] for x in r if x.startswith('alloc=')), 'none')
            allocmode[(mode, be, st, int(k), lib)] = am
            # The positive control (small objects until the counter moves). A counter that never moved, or a launch
            # without the control (older harness), counts nothing that a 0 B gate could trust: its values are void
            # (n/a), which is not an error of the run.
            small = next((float(x[20:]) for x in r if x.startswith('alloc_small_objects=')), -1)
            step = next((float(x[17:]) for x in r if x.startswith('alloc_small_step=')), -1)
            control[(mode, be, st, int(k), lib)] = (small, step)
            continue
        if r[0].startswith('#'): continue
        if len(r) != 6: errors.append(base + ': bad row ' + ','.join(r)); continue
        if r[0] != lib or r[1] != be: errors.append(base + ': row of %s %s in this file' % (r[0], r[1])); continue
        key = (r[2], int(r[3]), r[4])
        if key in rows: errors.append(base + ': duplicate ' + str(key)); continue
        v = float(r[5])
        if not math.isfinite(v): errors.append(base + ': not finite ' + str(key))
        rows[key] = v
    data[(mode, be, st, int(k), lib)] = rows

for key, m in sorted(allocmode.items()):
    if key[0] == 'alloc' and m == 'none': errors.append('%s: an alloc launch that could not count allocations' % (key,))
# Every launch must have its set's expected rows, and every launch of one (mode, backend, set) the same rows.
for (mode, be, st, k, lib), rows in sorted(data.items()):
    exp = expected(mode, st, lib)
    if exp is None: continue
    for work, n in exp:
        for metric in required(mode, st, work):
            if lib == 'base' and metric not in ('frame_med_us', 'frame_mean_us', 'frame_tmean_us'): continue  # the floor is only timed
            if (work, n, metric) not in rows: errors.append('%s: expected row %s %d (%s) missing' % ((mode, be, st, k, lib), work, n, metric))
    if mode == 'mem':
        mw, mn = (st.split('.', 1) + ['64000'])[:2]  # v3-ui.64000 (v3-ui alone: runs before 12/2026, 64,000)
        for metric in required(mode, st, ''):
            if (mw, int(mn), metric) not in rows: errors.append('%s: memory row %s %s %s missing' % ((mode, be, st, k, lib), mw, mn, metric))
for g in sorted({k[:3] for k in data}):
    launches = {k: set(v) for k, v in data.items() if k[:3] == g}
    union = set().union(*launches.values())
    for k, keys in sorted(launches.items()):
        for key in sorted(union - keys):
            if k[4] == 'base' and key[0] == 'idle-after-peak': continue  # base skips the after-peak check (no ends)
            errors.append('%s: %s missing' % (k, key))

cells = {}
for (mode, be, st, k, lib), rows in data.items():
    for (work, n, metric), v in rows.items():
        if metric in METRICS: cells.setdefault((mode, be, st, work, n, metric), {}).setdefault(k, {})[lib] = v
        # a heap growth across a creation in which a collection ran is not a value
        for heap, gc in (('heap_per_tween_B', 'create_warm_gc0'), ('heap_cold_per_tween_B', 'create_cold_gc0')):
            if metric == heap and rows.get((work, n, gc), 0) > 0: cells[(mode, be, st, work, n, metric)][k][lib] = math.nan
        # allocations of a launch that could not count them are not values
        if metric in ('alloc_per_frame_B', 'alloc_late_per_frame_B') and (allocmode.get((mode, be, st, k, lib), 'none') == 'none' or control.get((mode, be, st, k, lib), (-1, -1))[0] < 0):
            cells[(mode, be, st, work, n, metric)][k][lib] = math.nan

def verdict(metric, ms, ls):
    if metric not in TIME or len(ms) < 6: return ''
    mm, lm = statistics.median(ms), statistics.median(ls)
    if abs(mm - lm) <= 1.0: return 'tie'
    ratios = [x / y for x, y in zip(ms, ls) if y > 0]
    if not ratios: return ''
    pr = statistics.median(ratios)
    need = math.ceil(len(ms) * 7 / 8)
    if pr > 1.05 and sum(1 for x, y in zip(ms, ls) if x > y) >= need: return 'loss'
    if pr < 0.95 and sum(1 for x, y in zip(ms, ls) if x < y) >= need: return 'win'
    return 'tie'

summary = {}
with open(out, 'w', newline='', encoding='utf-8') as f:
    w = csv.writer(f)
    w.writerow(['mode', 'backend', 'set', 'workload', 'n', 'metric', 'rounds', 'meat_median', 'lit_median', 'ratio', 'wins', 'ties', 'losses',
                'meat_rounds', 'lit_rounds', 'base_median', 'paired_ratio', 'paired_min', 'paired_max', 'verdict'])
    for key in sorted(cells):
        # A round whose meat or lit value is void (NaN) is left out; the others are kept.
        rounds = sorted(r for r, v in cells[key].items() if 'meat' in v and 'lit' in v and not math.isnan(v['meat']) and not math.isnan(v['lit']))
        if not rounds: continue
        ms = [cells[key][r]['meat'] for r in rounds]; ls = [cells[key][r]['lit'] for r in rounds]
        bs = [cells[key][r]['base'] for r in rounds if 'base' in cells[key][r]]
        mm, lm = statistics.median(ms), statistics.median(ls)
        wins = sum(1 for x, y in zip(ms, ls) if x < y); ties = sum(1 for x, y in zip(ms, ls) if x == y)
        # Paired ratios only when every round has lit > 0 (the gates' rule); otherwise the columns are empty.
        ratios = [x / y for x, y in zip(ms, ls)] if all(y > 0 for y in ls) else []
        v = verdict(key[5], ms, ls)
        summary[key] = dict(meat=mm, lit=lm, base=statistics.median(bs) if bs else None, verdict=v, rounds=len(rounds), meat_rounds=sorted(ms),
                            paired=statistics.median(ratios) if ratios else None)
        w.writerow(list(key) + [len(rounds), repr(mm), repr(lm), repr(mm / lm) if lm else '', wins, ties, len(rounds) - wins - ties,
                                ' '.join(repr(x) for x in ms), ' '.join(repr(x) for x in ls),
                                repr(statistics.median(bs)) if bs else '',
                                repr(statistics.median(ratios)) if ratios else '', repr(min(ratios)) if ratios else '', repr(max(ratios)) if ratios else '', v])

# ---------- gates (plan-fable-2026-12-11 section 1); only rows present in this run are checked ----------
gates = []
def gate(g, be, row, check, value, limit, ok):
    gates.append([g, be, row, check, '' if value is None else repr(value), limit, 'n/a' if ok is None else 'pass' if ok else 'FAIL'])
def get(mode, be, st, work, n, metric): return summary.get((mode, be, st, work, n, metric))
UI_COUNT = {'ui-screen': 3}  # tweens per item
# Rows whose user code allocates (closures, async methods): the per-frame allocation is not the library's alone.
# natural-await is not one: it hands the library a continuation made beforehand, so what it allocates is the library's.
ALLOC_EXEMPT = {'ui-move', 'natural-closure', 'natural-asyncawait', 'ui-closure'}
def ratio_ok(s, limit, slack_us=None):
    """Paired ratio within limit (U1 also passes a difference of 1 us or less)."""
    if s['paired'] is None: return None, None
    ok = s['paired'] <= limit or (slack_us is not None and s['meat'] - s['lit'] <= slack_us)
    return s['paired'], ok
for (mode, be, st, work, n, metric), s in sorted(summary.items()):
    row = '%s %s %d' % (st, work, n)
    if mode == 'loop' and st == 'ui' and be in ('IL2CPP', 'CoreCLR') and work != 'idle-after-peak':
        tweens = n * UI_COUNT.get(work, 1)
        # ui-screen stands still most frames (30 of every 45 or so): its median is an idle frame, so its mean is judged.
        # Rows of 16 items or fewer take a few 100 ns timer ticks a frame: the median moves in whole ticks, so the
        # mean of the frames at or below the 95th percentile is judged.
        central = 'frame_mean_us' if work == 'ui-screen' else 'frame_tmean_us' if n <= 16 else 'frame_med_us'
        if work == 'idle':
            if metric == 'frame_tmean_us' and s['base'] is not None:
                gate('U1', be, row, 'idle frame (mean to p95) - base <= 0.3 us', s['meat'] - s['base'], 0.3, s['meat'] - s['base'] <= 0.3)
        elif metric == central:
            if s['base'] is not None:
                lib_part = s['meat'] - s['base']
                gate('U1', be, row, '%s - base <= 20 ns x N + 1 us' % central, lib_part, 0.02 * tweens + 1, lib_part <= 0.02 * tweens + 1)
            v, ok = ratio_ok(s, 1.10, 1.0); gate('U1', be, row, '%s paired ratio <= 1.10 or diff <= 1 us' % central, v, 1.10, ok)
        elif metric == 'frame_max_us':
            med = get(mode, be, st, work, n, 'frame_med_us')
            # ui-screen creates 3N tweens in one frame: that frame may also spend the creation budget
            extra = 0.3 * tweens if work == 'ui-screen' else 0
            worst = s['meat_rounds'][max(0, math.ceil(len(s['meat_rounds']) * 7 / 8) - 1)]
            if med: gate('U1', be, row, 'worst frame (7/8 of rounds) <= median + 100 us' + (' + 300 ns x 3N' if extra else ''), worst, med['meat'] + 100 + extra, worst <= med['meat'] + 100 + extra)
        elif metric == 'frame_p95_us':
            v, ok = ratio_ok(s, 1.10, 1.0); gate('U1', be, row, 'p95 frame paired ratio <= 1.10 or diff <= 1 us', v, 1.10, ok)
        elif metric == 'create_warm_us':
            gate('U1', be, row, 'create (warm) <= 300 ns x N + 5 us', s['meat'], 0.3 * tweens + 5, s['meat'] <= 0.3 * tweens + 5)
            v, ok = ratio_ok(s, 1.10, 1.0); gate('U1', be, row, 'create (warm) paired ratio <= 1.10 or diff <= 1 us', v, 1.10, ok)
    if mode == 'cold' and metric == 'cold_create_first_us':
        if be == 'IL2CPP': gate('U1', be, row, 'cold create + first update <= 1 ms', s['meat'], 1000, s['meat'] <= 1000)
        else: v, ok = ratio_ok(s, 1.10); gate('U1', be, row, 'cold create + first update paired ratio <= 1.10', v, 1.10, ok)
    if mode == 'loop' and (st == 'scale' or st in ('mix.mix50k-run', 'mix.mix50k-recreate')) and work != 'idle-after-peak' and be in ('IL2CPP', 'CoreCLR'):
        limit = 1.05 if be == 'IL2CPP' else 1.10
        # mix rows: the steady frames (2 s after the process's first creation); scale rows were warmed up already
        frame = 'steady_frame_med_us' if st.startswith('mix.') else 'frame_med_us'
        if metric == frame:
            v, ok = ratio_ok(s, limit); gate('U2', be, row, '%s paired ratio <= %.2f (verdict %s)' % (frame, limit, s['verdict']), v, limit, ok)
        # mix rows: the creation of the whole table and its first update, made after the steady frames (warm code)
        if metric == 'create_first_steady_us' and st.startswith('mix.'):
            v, ok = ratio_ok(s, limit); gate('U2', be, row, 'create + first update (steady) paired ratio <= %.2f (verdict %s)' % (limit, s['verdict']), v, limit, ok)
    # What is kept after the end: managed and private bytes (LitMotion keeps native arrays, which managed memory leaves
    # out). Paired ratio <= 1.5, or no more than 64 KB above lit (a ratio of two small numbers is noise).
    if mode == 'mem' and metric in ('retained_managed_B', 'retained_private_B'):
        what = {'retained_managed_B': 'managed memory kept after the end', 'retained_private_B': 'private bytes kept after the end'}[metric]
        v, ok = ratio_ok(s, 1.5, 65536)
        gate('U3', be, row, what + ' paired ratio <= 1.5x lit or <= 64 KB more', v, 1.5, ok)
# Rows whose allocations no launch counted (Mono and IL2CPP outside the alloc launches): n/a, listed.
# 0 B per frame: meat alone, in every round its own launch counted (LitMotion's count does not matter here). A value
# above 0 in any counted round fails; no value above 0 but a round not counted (or none counted) is n/a.
counted = set()
for (mode, be, st, work, n, metric), byround in sorted(cells.items()):
    # Mix rows are judged 30 s after their steady creation (alloc_late_per_frame_B), when the storage has stopped
    # growing; their alloc_per_frame_B (frames 60-299, while it grows) is disclosed in summary.csv.
    if metric != ('alloc_late_per_frame_B' if st.startswith('mix.') else 'alloc_per_frame_B'): continue
    if mode not in ('loop', 'alloc') or work in ALLOC_EXEMPT or work == 'idle-after-peak': continue
    vals = [v['meat'] for v in byround.values() if 'meat' in v]
    if not vals: continue
    if any(not math.isnan(x) for x in vals): counted.add((be, st, work, n))
    seen = [x for x in vals if not math.isnan(x)]
    worst = max(seen) if seen else None
    void = len(seen) < len(vals)
    ok = False if worst is not None and worst > 0 else (None if void or worst is None else True)
    gate('U1' if st == 'ui' else 'U3', be, '%s %s %s %d' % (mode, st, work, n),
         '0 B per frame (every counted round, %d of %d)' % (len(seen), len(vals)), worst, 0, ok)
for (mode, be, st, work, n, metric) in sorted(summary):
    if mode == 'loop' and metric == 'frame_med_us' and work not in ALLOC_EXEMPT and work != 'idle-after-peak' and (be, st, work, n) not in counted:
        gate('U1' if st == 'ui' else 'U3', be, '%s %s %s %d' % (mode, st, work, n), '0 B per frame (allocations not counted)', None, 0, None)
# Memory while running, per tween: the difference between the 128,000 and the 64,000 launches of a round, over
# 64,000 tweens (memory a library had committed and free before cancels out); managed and private bytes.
for be in sorted({k[1] for k in data if k[0] == 'mem'}):
    for metric, what in (('mem_managed_per_tween_B', 'managed memory'), ('mem_private_per_tween_B', 'private bytes')):
        per = {}
        for (mode, b, st, k, lib), rows in data.items():
            if mode != 'mem' or b != be or '.' not in st: continue
            mw, mn = st.split('.', 1); mn = int(mn)
            if (mw, mn, metric) in rows: per.setdefault((k, lib), {})[mn] = rows[(mw, mn, metric)] * mn  # bytes, not per tween
        marg = {}
        for (k, lib), by in per.items():
            if 64000 in by and 128000 in by: marg.setdefault(k, {})[lib] = (by[128000] - by[64000]) / 64000
        rounds = sorted(r for r, v in marg.items() if 'meat' in v and 'lit' in v)
        if not rounds: continue
        ms = [marg[r]['meat'] for r in rounds]; ls = [marg[r]['lit'] for r in rounds]
        ok_lit = all(y > 0 for y in ls)
        pr = statistics.median([x / y for x, y in zip(ms, ls)]) if ok_lit else None
        gate('U3', be, 'mem v3-ui 64000-128000', '%s per tween (128,000 - 64,000) paired ratio <= 1.5x lit (meat %.1f B, lit %.1f B)'
             % (what, statistics.median(ms), statistics.median(ls)), pr, 1.5, None if pr is None else pr <= 1.5)
with open(gates_out, 'w', newline='', encoding='utf-8') as f:
    w = csv.writer(f)
    w.writerow(['gate', 'backend', 'row', 'check', 'value', 'limit', 'result'])
    w.writerows(gates)

# Values: for every row of every launch, both dumps (after 30 frames and at the end) of meat and lit.
compared, worst, boundary = 0, 0.0, []
for (mode, be, st, k, lib), rows in sorted(data.items()):
    if lib != 'meat': continue
    d = os.path.join(run, 'dump-%s-%s-%s-%d' % (mode, be, st, k))
    exp = expected(mode, st, lib)
    for work, n in sorted(set(exp) if exp is not None else {(r[0], r[1]) for r in rows if r[2] == 'frame_med_us'}):
        if work in ('idle', 'idle-after-peak'): continue
        # single-workload launches (RunSeries) also dump after the steady frames
        for when in ('30', 'end', 'steady') if st.startswith(('mix.', 'cold.')) else ('30', 'end'):
            fm = os.path.join(d, 'meat_%s_%d_%s.bin' % (work, n, when)); fl = os.path.join(d, 'lit_%s_%d_%s.bin' % (work, n, when))
            if not (os.path.exists(fm) and os.path.exists(fl)): errors.append('dump missing: %s %s %d %s' % (d, work, n, when)); continue
            a, b = open(fm, 'rb').read(), open(fl, 'rb').read()
            if len(a) != len(b): errors.append('dump sizes differ: ' + fm); continue
            c = len(a) // 4
            if c == 0 or (floats_per(work, n) is not None and c != floats_per(work, n)): errors.append('dump of %d floats (expected %s): %s' % (c, floats_per(work, n) or 'some', fm)); continue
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
verdicts = [s['verdict'] for k, s in summary.items() if k[5] == 'frame_med_us' and s['verdict']]
print('frame_med_us verdicts: loss %d, tie %d, win %d' % (verdicts.count('loss'), verdicts.count('tie'), verdicts.count('win')))
print('gates: %d checks, %d failed, %d n/a' % (len(gates), sum(1 for g in gates if g[-1] == 'FAIL'), sum(1 for g in gates if g[-1] == 'n/a')))
for g in gates:
    if g[-1] == 'FAIL': print('  FAIL', g[0], g[1], g[2], g[3], g[4])
print('errors:', len(errors))
for e in errors[:60]: print('  ' + e)
print('wrote', out, 'and', gates_out)
if errors: sys.exit(1)
sys.exit(2 if fail_on_gate and any(g[-1] == 'FAIL' for g in gates) else 0)
