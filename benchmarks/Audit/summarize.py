"""Aggregates a run of run.sh into per-row values of meat and lit, and the gates.

Usage: summarize.py <run dir> [out.csv] [--fail-on-gate]

It reads the CSV format of the harness at the same commit (the #runtime, #timing, #warmup and #built_backend
headers of every launch, the rows of REQUIRED). A run made with an older harness (meta.txt: source) is
summarized with the summarize.py of that commit; this one reports its missing headers as errors.

--fail-on-gate: also exit with 2 when a gate check is FAIL (without it, FAIL is reported, not an exit code).

Exits with 1, after writing what it can, when the run is incomplete or a value check fails:
- a launch in plan.txt has no CSV, or progress.txt does not show it exiting with 0 (plan.txt is required);
- a launch lacks a metric that a gate judges for its set (REQUIRED below), even if every launch lacks it;
- a CSV has an #error line (an exception or error the player logged, a workload whose values did not move in
  30 frames), a bad or duplicate row, or a value that is not finite;
- the rows of one (mode, backend, set) differ between launches (every library, every round);
- a value dump is missing for a row, its two files differ in size, or a value differs by more than 1e-3.
  The one known exception, stated in README.md, is `sequence` at the end of the timed frames: an element at a
  loop boundary may be 0 in one library and 1 in the other (each within 1e-3); it is counted and listed.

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
import csv, glob, hashlib, math, os, re, statistics, struct, sys

METRICS = ['frame_med_us', 'frame_mean_us', 'frame_tmean_us', 'frame_p95_us', 'frame_max_us', 'create_us', 'first_update_us',
           'create_first_us', 'cpu_us_per_frame', 'alloc_per_frame_B', 'alloc_late_per_frame_B', 'gc0_per_kframe', 'gc2_per_kframe',
           'mem_managed_B', 'mem_native_B', 'after_managed_B', 'frames', 'block',
           # single-workload launches (RunSeries)
           'create_cold_us', 'cold_create_first_us', 'cold_frame_us', 'steady_after_frames', 'wall_med_us',
           'create_warm_us', 'heap_per_tween_B', 'heap_cold_per_tween_B', 'running_managed_B', 'create_warm_gc0',
           'retained_managed_B', 'retained_native_B', 'update_med_us', 'overlaps',
           'mem_managed_per_tween_B', 'mem_native_per_tween_B', 'mem_private_per_tween_B', 'retained_private_B', 'steady_frame_med_us', 'steady_frame_p95_us', 'steady_update_med_us',
           'create_cold_gc0', 'running_private_B', 'cold_cpu_cycles', 'warmup_done_before_create', 'warmup_after_create_us', 'create_steady_gc0', 'create_steady_us', 'first_update_steady_us', 'create_first_steady_us', 'steady_frames_before',
           'late_active', 'overlaps_late']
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
    alloc = ['alloc_per_frame_B', 'alloc_step_objects', 'alloc_warmup_overlap']
    if work == 'idle-after-peak': return ['frame_med_us']
    if work == 'idle': return (['frame_med_us', 'frame_tmean_us'] if st == 'ui' else ['frame_med_us']) + alloc
    if st.startswith('mix.'): return ['frame_med_us', 'steady_frame_med_us', 'create_first_steady_us', 'overlaps', 'overlaps_late', 'late_active',
                                      'alloc_late_per_frame_B', 'alloc_late_step_objects', 'alloc_late_warmup_overlap', 'cold_create_first_us', 'cold_cpu_cycles',
                                      'warmup_done_before_create', 'warmup_after_create_us'] + alloc
    if st == 'ui': return ['frame_med_us', 'frame_tmean_us', 'frame_p95_us', 'frame_max_us', 'create_warm_us'] + alloc + (['frame_mean_us'] if work == 'ui-screen' else [])
    if st.startswith('cold.'): return ['frame_med_us', 'cold_create_first_us', 'cold_cpu_cycles', 'warmup_done_before_create', 'warmup_after_create_us']
    if st in ('scale', 'info', 'scale64k'): return ['frame_med_us'] + alloc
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
# run.sh records the plan's size and hash in meta.txt: a plan.txt edited afterwards (a launch taken out) fails.
meta_path = os.path.join(run, 'meta.txt')
meta = open(meta_path, encoding='utf-8').read().splitlines() if os.path.exists(meta_path) else []
plan_line = next((l.split() for l in meta if l.startswith('plan ')), None)
plan_hash = hashlib.sha256(open(plan_path, 'rb').read()).hexdigest()
if plan_line is None or plan_line[1] != str(len(plan)) or plan_line[-1] != plan_hash:
    errors.append('plan.txt does not match meta.txt (%s; plan.txt has %d launches, sha256 %s)' % (' '.join(plan_line) if plan_line else 'no plan line', len(plan), plan_hash))
source = next((l.split(' ', 1)[1] for l in meta if l.startswith('source ')), None)
# The plan itself: not empty, and every comparison complete (meat and lit; the floor for ui; both memory sizes).
if not plan: errors.append('plan.txt lists no launch')
groups = {}
for m, b, s, l, k in plan: groups.setdefault((m, b, s, int(k)), set()).add(l)
for (m, b, s, k), libs in sorted(groups.items()):
    if not {'meat', 'lit'} <= libs: errors.append('plan: %s lacks %s' % ((m, b, s, k), sorted({'meat', 'lit'} - libs)))
    if m == 'loop' and s == 'ui' and 'base' not in libs: errors.append('plan: %s lacks base' % ((m, b, s, k),))
    if m == 'mem' and '.' not in s: errors.append('plan: memory set %s has no size (v3-ui.64000, v3-ui.128000)' % s)
    elif m == 'mem':
        w_, n_ = s.split('.', 1)
        other = '%s.%s' % (w_, '128000' if n_ == '64000' else '64000')
        if (m, b, other, k) not in groups: errors.append('plan: %s has no %s launch' % ((m, b, s, k), other))

data = {}   # (mode, be, set, round, lib) -> {(work, n, metric): value}
allocmode = {}  # (mode, be, set, round, lib) -> how the launch counted allocations (thread, monoused, none)
control = {}    # (mode, be, set, round, lib) -> (small objects until the counter moved, -1 never; its step in bytes)
warmup = {}     # (mode, be, set, round, lib) -> the warm-up wait's state (finished, nothread, timeout, unavailable, nowait)
timing = {}     # (mode, be, set, round, lib) -> loop or manual
built = {}      # (mode, be, set, round, lib) -> the backend the player was built for
config = {}     # (mode, be, set, round, lib) -> the #config fields (warmframes, frames, gc, seed, ...)
workers = {}    # (mode, be, set, round, lib) -> the job worker count the launch ran with
sources = {}    # (mode, be, set, round, lib) -> AUDIT_SOURCE
dumps = {}      # (mode, be, set, round, lib, work, n, when) -> floats the player wrote to that dump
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
        if r[0] == '#warmup': warmup[(mode, be, st, int(k), lib)] = r[1] if len(r) > 1 else ''; continue
        if r[0] == '#timing': timing[(mode, be, st, int(k), lib)] = r[1] if len(r) > 1 else ''; continue
        if r[0] == '#built_backend': built[(mode, be, st, int(k), lib)] = r[1] if len(r) > 1 else ''; continue
        if r[0] == '#config': config[(mode, be, st, int(k), lib)] = dict(x.split('=', 1) for x in r[1:] if '=' in x); continue
        if r[0] == '#workers': workers[(mode, be, st, int(k), lib)] = r[1].strip() if len(r) > 1 else ''; continue
        if r[0] == '#source': sources[(mode, be, st, int(k), lib)] = r[1] if len(r) > 1 else ''; continue
        if r[0] == '#dump' and len(r) == 5: dumps[(mode, be, st, int(k), lib, r[1], int(r[2]), r[3])] = int(r[4]); continue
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
for key in sorted(data):
    if key not in allocmode: errors.append('%s: no #runtime header (how allocations were counted)' % (key,))
    # The counters the probe uses: total (every thread, exact) or monoused (the heap, with automatic collections
    # off), each with a control that saw it move (at least one object, a step above 0).
    am, cfg = allocmode.get(key, 'none'), config.get(key, {})
    if am not in ('total', 'monoused', 'none'): errors.append('%s: allocation counter %s' % (key, am))
    if am == 'monoused' and cfg.get('gc') != 'Manual': errors.append('%s: monoused with gc=%s (automatic collections must be off)' % (key, cfg.get('gc')))
    if am != 'none' and not (control.get(key, (-1, -1))[0] >= 1 and control.get(key, (-1, -1))[1] > 0):
        errors.append('%s: the allocation counter control did not move (%s)' % (key, control.get(key)))
    # run.sh's settings: 30 warm-up frames and 240 measured ones, the round as the seed, the worker count of a
    # w<N> launch, one source for the whole run.
    if cfg.get('warmframes') != '30' or cfg.get('frames') != '240': errors.append('%s: warmframes=%s frames=%s, not 30 and 240' % (key, cfg.get('warmframes'), cfg.get('frames')))
    if cfg.get('seed') != str(key[3]): errors.append('%s: seed %s, not the round %d' % (key, cfg.get('seed'), key[3]))
    if key[0].startswith('w') and workers.get(key) != key[0][1:]: errors.append('%s: ran with %s workers' % (key, workers.get(key)))
    if source is not None and sources.get(key) != source: errors.append('%s: source %s, the run says %s' % (key, sources.get(key), source))
    if built.get(key) != key[1]: errors.append('%s: the player was built for %s' % (key, built.get(key, '(not recorded)')))
    # Gates are taken from the player-loop timing only (run.sh's); manual mode times the workload's own work too.
    if timing.get(key) != 'loop': errors.append('%s: timing %s, not loop' % (key, timing.get(key, '(not recorded)')))
    # LitMotion, the floor and every memory launch measure after MeatMotion's warm-up thread has finished, or
    # where no such thread ran; MeatMotion's own timing launches do not wait (nowait).
    if key[4] in ('lit', 'base', 'basew') or key[0] == 'mem':
        if warmup.get(key) not in ('finished', 'nothread'):
            errors.append('%s: the warm-up wait ended %s, not finished' % (key, warmup.get(key, '(not recorded)')))
    elif warmup.get(key) not in ('nowait', 'finished', 'nothread'):
        errors.append('%s: warm-up state %s' % (key, warmup.get(key, '(not recorded)')))
    for (work, n, metric), v in data[key].items():
        if metric in ('mem_managed_per_tween_B', 'mem_private_per_tween_B') and v <= 0:
            errors.append('%s: %s %d %s is %g (memory that did not grow: a failed reading)' % (key, work, n, metric, v))
        if metric == 'late_active' and work.startswith('mix50k-recreate') and v < 0.9 * n:
            errors.append('%s: only %d of %d tweens ran in the late window' % (key, v, n))
        # A time below 0 is not a measurement (wall series use -1 for "not measured", but not in rows).
        if (metric in TIME or metric.endswith('_us')) and v < 0: errors.append('%s: %s %d %s = %g, a negative time' % (key, work, n, metric, v))
        # A workload that recreated a tween still running (the probe's #error, if it was lost).
        if metric in ('overlaps', 'overlaps_late') and v != 0: errors.append('%s: %s %d %s = %g' % (key, work, n, metric, v))
# Every launch must have its set's expected rows, and every launch of one (mode, backend, set) the same rows.
for (mode, be, st, k, lib), rows in sorted(data.items()):
    exp = expected(mode, st, lib)
    if exp is None: continue
    for work, n in exp:
        for metric in required(mode, st, work):
            if lib == 'base' and metric not in ('frame_med_us', 'frame_mean_us', 'frame_tmean_us'): continue  # the floor is only timed
            if (work, n, metric) not in rows: errors.append('%s: expected row %s %d (%s) missing' % ((mode, be, st, k, lib), work, n, metric))
    if mode == 'mem':
        if '.' not in st: continue  # reported with the plan
        mw, mn = st.split('.', 1)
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
warm_voids = []  # allocation windows MeatMotion's warm-up thread overlapped (void, listed)
for (mode, be, st, k, lib), rows in data.items():
    for (work, n, metric), v in rows.items():
        if metric in METRICS: cells.setdefault((mode, be, st, work, n, metric), {}).setdefault(k, {})[lib] = v
        # a heap growth across a creation in which a collection ran is not a value
        for heap, gc in (('heap_per_tween_B', 'create_warm_gc0'), ('heap_cold_per_tween_B', 'create_cold_gc0')):
            if metric == heap and rows.get((work, n, gc), 0) > 0: cells[(mode, be, st, work, n, metric)][k][lib] = math.nan
        # allocations of a launch that could not count them are not values
        # In a launch that counted: a window MeatMotion's warm-up thread overlapped is void (the thread's own
        # allocations may count: CoreCLR's counter sees every thread), listed in warm_voids; a count below 0 (the
        # heap shrank: a collection) or one after which the counter no longer moved is an error of the run.
        if metric in ('alloc_per_frame_B', 'alloc_late_per_frame_B') and allocmode.get((mode, be, st, k, lib), 'none') != 'none':
            late = metric == 'alloc_late_per_frame_B'
            step = rows.get((work, n, 'alloc_late_step_objects' if late else 'alloc_step_objects'), -1)
            overlap = rows.get((work, n, 'alloc_late_warmup_overlap' if late else 'alloc_warmup_overlap'), 1)
            if control.get((mode, be, st, k, lib), (-1, -1))[0] < 1 or v < 0 or step < 1:
                errors.append('%s: %s %d %s = %g is not a count (counter control %s, step after the window %g)'
                              % ((mode, be, st, k, lib), work, n, metric, v, control.get((mode, be, st, k, lib)), step))
                cells[(mode, be, st, work, n, metric)][k][lib] = math.nan
            elif overlap != 0:
                warm_voids.append((mode, be, st, k, lib, work, n, metric))
                cells[(mode, be, st, work, n, metric)][k][lib] = math.nan
        elif metric in ('alloc_per_frame_B', 'alloc_late_per_frame_B'):
            cells[(mode, be, st, work, n, metric)][k][lib] = math.nan
        if metric == 'cold_cpu_cycles' and v < 0: cells[(mode, be, st, work, n, metric)][k][lib] = math.nan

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
def ratio_ok(s, limit, slack=None):
    """Paired ratio within limit, or (when a slack is given) a difference of the medians within it. The slack is
    judged first: it holds whatever lit's values are; without it, a round with lit 0 or less leaves no ratio (n/a),
    or a fail when the difference is over the slack."""
    if slack is not None and s['meat'] - s['lit'] <= slack: return s['paired'], True
    if s['paired'] is None: return None, (False if slack is not None else None)
    return s['paired'], s['paired'] <= limit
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
    if mode == 'cold' and metric == 'cold_create_first_us' and be in ('IL2CPP', 'CoreCLR'):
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
    # Memory while running, per tween, at each size: paired ratio <= 1.5.
    if mode == 'mem' and metric in ('mem_managed_per_tween_B', 'mem_private_per_tween_B'):
        what = 'managed memory' if metric == 'mem_managed_per_tween_B' else 'private bytes'
        v, ok = ratio_ok(s, 1.5)
        gate('U3', be, row, '%s while running per tween paired ratio <= 1.5x lit' % what, v, 1.5, ok)
    if mode == 'mem' and metric in ('retained_managed_B', 'retained_private_B'):
        what = {'retained_managed_B': 'managed memory kept after the end', 'retained_private_B': 'private bytes kept after the end'}[metric]
        v, ok = ratio_ok(s, 1.5, 65536)
        gate('U3', be, row, what + ' paired ratio <= 1.5x lit or <= 64 KB more', v, 1.5, ok)
# Rows whose allocations no launch counted (Mono and IL2CPP outside the alloc launches): n/a, listed.
# 0 B per frame: meat alone, in every round its own launch counted (LitMotion's count does not matter here). A value
# above 0 in any counted round fails; no value above 0 but a round not counted (or none counted) is n/a.
# Which window: mix50k-recreate 30 s after its steady creation, when its storage has stopped growing (240 frames),
# with the frames 60-299 (while it grows) disclosed; the other mix rows their frames 60-299 (mix50k-run's finite
# tweens all run then); every other row its 240 measured frames after the warm-up frames. One gate per row over the
# loop and alloc launches that counted. "total" counts every byte; a heap counter (monoused) moves in steps, so up to
# one step (alloc_small_step bytes) in a window could go unseen: the check's text states it. The counter's step
# after the window (small objects before it moved) shows it still moved there.
def alloc_window(st, work): return 'alloc_late_per_frame_B' if work.startswith('mix50k-recreate') else 'alloc_per_frame_B'
def window_text(st, work):
    if work.startswith('mix50k-recreate'): return '240 frames, 30 s after the steady creation'
    return 'frames 60-299' if st.startswith('mix.') else 'the 240 measured frames'
byrow = {}
for (mode, be, st, work, n, metric), byround in cells.items():
    if mode not in ('loop', 'alloc') or work in ALLOC_EXEMPT or work == 'idle-after-peak': continue
    if metric != alloc_window(st, work): continue
    # A launch that could not count allocations at all (Mono and IL2CPP outside the alloc launches) is not part of
    # the gate; a counted launch whose value is void (see above) makes it n/a.
    for k, v in byround.items():
        if 'meat' in v and allocmode.get((mode, be, st, k, 'meat'), 'none') != 'none':
            byrow.setdefault((be, st, work, n), []).append((mode, k, v['meat']))
steps = {}
for (mode, be, st, k, lib), rows in data.items():
    if lib != 'meat' or mode not in ('loop', 'alloc'): continue
    for (work, n, metric), v in rows.items():
        if metric == ('alloc_late_step_objects' if work.startswith('mix50k-recreate') else 'alloc_step_objects') and v > 0 and not math.isnan(cells.get((mode, be, st, work, n, alloc_window(st, work)), {}).get(k, {}).get('meat', math.nan)):
            steps[(be, st, work, n)] = max(steps.get((be, st, work, n), 0), v)
for (be, st, work, n), vals in sorted(byrow.items()):
    seen = [x for _, _, x in vals if not math.isnan(x)]
    worst = max(seen) if seen else None
    void = len(seen) < len(vals)
    ok = False if worst is not None and worst > 0 else (None if void or worst is None else True)
    modes = sorted({allocmode.get((m, be, st, k, 'meat')) for m, k, _ in vals})
    hide = max([control.get((m, be, st, k, 'meat'), (-1, -1))[1] for m, k, _ in vals if allocmode.get((m, be, st, k, 'meat')) == 'monoused'] or [0])
    resolution = 'every byte counted' if not hide else 'up to %d B in the window (%.0f B per frame) could go unseen' % (hide, hide / 240)
    gate('U1' if st == 'ui' else 'U3', be, '%s %s %d' % (st, work, n),
         'no allocation seen (%s; %d of %d counted launches valid; counter %s: %s; after the window it moved within %s small objects)'
         % (window_text(st, work), len(seen), len(vals), '/'.join(modes), resolution, int(steps.get((be, st, work, n), 0)) or '?'),
         worst, 0, ok)
    if alloc_window(st, work) == 'alloc_late_per_frame_B':
        grow = [c for c in [cells.get((m, be, st, work, n, 'alloc_per_frame_B')) for m in ('loop', 'alloc')] if c]
        gm = [v['meat'] for c in grow for v in c.values() if 'meat' in v and not math.isnan(v['meat'])]
        gl = [v['lit'] for c in grow for v in c.values() if 'lit' in v and not math.isnan(v['lit'])]
        gate('U3', be, '%s %s %d' % (st, work, n), 'allocation while the storage grows (frames 60-299 after the steady creation), disclosed: meat %s, lit %s B per frame'
             % (statistics.median(gm) if gm else '?', statistics.median(gl) if gl else '?'), statistics.median(gm) if gm else None, '', None)
# A row that no launch counted (or whose counted launch lacks the value): n/a, listed once.
for (be, st, work, n) in sorted({(k[1], k[2], k[3], k[4]) for k in summary if k[0] in ('loop', 'alloc') and k[5] == 'frame_med_us'}):
    if work not in ALLOC_EXEMPT and work != 'idle-after-peak' and (be, st, work, n) not in byrow:
        gate('U1' if st == 'ui' else 'U3', be, '%s %s %d' % (st, work, n), 'no allocation seen (allocations not counted)', None, 0, None)
# Memory while running, per tween: the difference between the 128,000 and the 64,000 launches of a round, over
# 64,000 tweens (memory a library had committed and free before cancels out); managed and private bytes.
for be in sorted({k[1] for k in data if k[0] == 'mem'}):
    for metric, what in (('mem_managed_per_tween_B', 'managed memory'), ('mem_private_per_tween_B', 'private bytes')):
        per = {}
        for (mode, b, st, k, lib), rows in data.items():
            if mode != 'mem' or b != be or '.' not in st: continue
            mw, mn = st.split('.', 1); mn = int(mn)
            if (mw, mn, metric) in rows: per.setdefault((mw, k, lib), {})[mn] = rows[(mw, mn, metric)] * mn  # bytes, not per tween
        for mw in sorted({x[0] for x in per}):
            marg = {}
            for (w_, k, lib), by in per.items():
                if w_ == mw and 64000 in by and 128000 in by: marg.setdefault(k, {})[lib] = (by[128000] - by[64000]) / 64000
            rounds = sorted(r for r, v in marg.items() if 'meat' in v and 'lit' in v)
            if not rounds: continue
            ms = [marg[r]['meat'] for r in rounds]; ls = [marg[r]['lit'] for r in rounds]
            pr = statistics.median([x / y for x, y in zip(ms, ls)]) if all(y > 0 for y in ls) else None
            # Each size is judged above; the slope (memory per tween added from 64,000 to 128,000) is disclosed.
            gate('U3', be, 'mem %s 64000-128000' % mw, '%s per tween added from 64,000 to 128,000, disclosed (meat %.1f B, lit %.1f B)'
                 % (what, statistics.median(ms), statistics.median(ls)), pr, '', None)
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
            # Each player recorded how many floats it wrote (#dump): a file cut short, or not whole floats, fails.
            wrote = {dumps.get((mode, be, st, k, l, work, n, when)) for l in ('meat', 'lit')}
            if len(a) % 4 != 0 or wrote != {len(a) // 4}:
                errors.append('dump of %d bytes, the players wrote %s floats: %s' % (len(a), sorted(wrote, key=str), fm)); continue
            c = len(a) // 4
            if c == 0 or (floats_per(work, n) is not None and c != floats_per(work, n)): errors.append('dump of %d floats (expected %s): %s' % (c, floats_per(work, n) or 'some', fm)); continue
            x, y = struct.unpack('<%df' % c, a), struct.unpack('<%df' % c, b)
            if not all(map(math.isfinite, x + y)): errors.append('dump not finite: ' + fm); continue
            diff = max((abs(p - q) for p, q in zip(x, y)), default=0.0)
            compared += 1
            if diff <= TOL: worst = max(worst, diff)
            elif (work, when) == BOUNDARY:
                # A sequence that reaches its loop's end on this frame may stand at 0 in one library and 1 in the
                # other: only such elements (one value near 0, the other near 1) are let through, every other element
                # keeps the usual tolerance.
                swapped = [(p, q) for p, q in zip(x, y) if abs(p - q) > TOL]
                if all(min(abs(p), abs(q)) <= TOL and abs(max(p, q) - 1) <= TOL and abs(min(p, q)) <= TOL for p, q in swapped):
                    boundary.append((os.path.relpath(fm, run), len(swapped)))
                else: errors.append('values differ by %g: %s' % (diff, os.path.relpath(fm, run)))
            else: errors.append('values differ by %g: %s' % (diff, os.path.relpath(fm, run)))
print('launches', len(data), 'of', len(plan), 'cells', len(cells))
print('dump pairs compared:', compared, 'largest difference within tolerance:', worst, 'loop-boundary exceptions:', len(boundary))
for o in boundary: print('  boundary', o)
verdicts = [s['verdict'] for k, s in summary.items() if k[5] == 'frame_med_us' and s['verdict']]
print('frame_med_us verdicts: loss %d, tie %d, win %d' % (verdicts.count('loss'), verdicts.count('tie'), verdicts.count('win')))
print('allocation windows void because the warm-up thread was running:', len(warm_voids))
for o in warm_voids[:20]: print('  warm-up overlap', o)
print('gates: %d checks, %d failed, %d n/a' % (len(gates), sum(1 for g in gates if g[-1] == 'FAIL'), sum(1 for g in gates if g[-1] == 'n/a')))
for g in gates:
    if g[-1] == 'FAIL': print('  FAIL', g[0], g[1], g[2], g[3], g[4])
print('errors:', len(errors))
for e in errors[:60]: print('  ' + e)
print('wrote', out, 'and', gates_out)
if errors: sys.exit(1)
sys.exit(2 if fail_on_gate and any(g[-1] == 'FAIL' for g in gates) else 0)
