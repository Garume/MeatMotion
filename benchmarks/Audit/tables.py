# Markdown tables for benchmarks/Audit/README.md from summarize.py output. Usage: tables.py summary.csv [more.csv ...]
import csv, sys
sys.stdout.reconfigure(encoding="utf-8")
rows = [r for f in sys.argv[1:] for r in csv.DictReader(open(f, encoding='utf-8'))]
BE = ('Mono2x', 'IL2CPP', 'CoreCLR')
MODES = [('loop', 'main'), ('loop', 'validation'), ('loop', 'odd'), ('loop', 'small'), ('manual', 'main'), ('manual', 'validation'), ('manual', 'odd'), ('manual', 'small'), ('w2', 'main')]
# Rows where every tween has the same start, duration, ease and ends: MeatMotion evaluates one timeline per page there.
IDENTICAL = ('first-uniform', 'uniform', 'churn', 'uniform-after-churn', 'uniform-again')
index = {(r['mode'], r['backend'], r['set'], r['workload'], r['n'], r['metric']): r for r in rows}
def get(mode, be, st, w, n, m): return index.get((mode, be, st, w, str(n), m))
def cell(r, scale=1, fmt='{:,.0f}'):
    if r is None: return '—'
    return (fmt.format(float(r['meat_median']) / scale) + ' / ' + fmt.format(float(r['lit_median']) / scale) +
            (' ({:.2f}, {}/{})'.format(float(r['ratio']), r['wins'], r['rounds']) if r['ratio'] else ' (both 0)'))
def largest(mode, st):
    big = {}
    for r in rows:
        if r['mode'] == mode and r['set'] == st and r['metric'] == 'frame_med_us' and r['workload'] not in ('idle',) + IDENTICAL[3:]:
            big[r['workload']] = max(big.get(r['workload'], 0), int(r['n']))
    return sorted(big.items())
def table(mode, st, metric='frame_med_us', backends=BE, scale=1, fmt='{:,.0f}'):
    if not largest(mode, st): return
    print('| Workload | ' + ' | '.join(backends) + ' |'); print('|---|' + '---|' * len(backends))
    for w, n in largest(mode, st):
        print('| `%s` %s | ' % (w, '{:,}'.format(n)) + ' | '.join(cell(get(mode, be, st, w, n, metric), scale, fmt) for be in backends) + ' |')
    print()
def counts(metric, title):
    print('### Rows where MeatMotion is slower: %s\n' % title)
    print('"a of b" counts rows whose ratio is above 1; ties (ratio exactly 1) are listed separately. The figure in brackets leaves out the rows of identical tweens (%s).\n' % ', '.join('`%s`' % w for w in IDENTICAL[:3]))
    print('| Mode, set | ' + ' | '.join(BE) + ' |'); print('|---|' + '---|' * 3)
    for mode, st in MODES:
        cells = []
        for be in BE:
            rs = [r for r in rows if r['mode'] == mode and r['set'] == st and r['backend'] == be and r['metric'] == metric and r['workload'] != 'idle' and r['ratio']]
            if not rs: cells.append('—'); continue
            slower = sorted(((float(r['ratio']), r['workload'], r['n']) for r in rs if float(r['ratio']) > 1), reverse=True)
            ties = [r for r in rs if float(r['ratio']) == 1]
            plain = [r for r in rs if r['workload'] not in IDENTICAL]
            c = '%d of %d (%d of %d)' % (len(slower), len(rs), sum(1 for q, w, n in slower if w not in IDENTICAL), len(plain))
            if ties: c += ', %d tie%s' % (len(ties), '' if len(ties) == 1 else 's')
            if slower: c += ': ' + ', '.join('`%s` %s (%.2f)' % (w, '{:,}'.format(int(n)), q) for q, w, n in slower[:6]) + (' …' if len(slower) > 6 else '')
            cells.append(c)
        if any(c != '—' for c in cells): print('| %s, %s | ' % (mode, st) + ' | '.join(cells) + ' |')
    print()
counts('frame_med_us', 'frame median')
counts('frame_p95_us', 'p95 sample')
counts('frame_max_us', 'worst sample')
counts('create_first_us', 'creation plus first update')
counts('first_update_us', 'first update after creation')
for mode, st in MODES:
    if not largest(mode, st): continue
    label = {'loop': 'Player loop', 'manual': 'Manual dispatcher', 'w2': 'Two job workers, manual dispatcher'}[mode]
    backends = BE if mode != 'w2' else ('IL2CPP', 'CoreCLR')
    print('### %s, %s set, frame median (µs)\n' % (label, st)); table(mode, st, backends=backends)
for mode, st in (('loop', 'main'), ('loop', 'validation')):
    print('### Player loop, %s set, worst sample (µs)\n' % st); table(mode, st, 'frame_max_us')
    print('### Player loop, %s set, allocation per frame (B, CoreCLR only)\n' % st); table(mode, st, 'alloc_per_frame_B', backends=('CoreCLR',))
    print('### Player loop, %s set, first update after creation (ms)\n' % st); table(mode, st, 'first_update_us', scale=1000, fmt='{:,.2f}')
    print('### Player loop, %s set, creation plus first update (ms)\n' % st); table(mode, st, 'create_first_us', scale=1000, fmt='{:,.2f}')
