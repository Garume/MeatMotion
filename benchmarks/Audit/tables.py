# Markdown tables for benchmarks/Audit/README.md from summarize.py output. Usage: tables72.py summary.csv [more.csv ...]
import csv, sys
sys.stdout.reconfigure(encoding="utf-8")
rows = [r for f in sys.argv[1:] for r in csv.DictReader(open(f, encoding='utf-8'))]
BE = ('Mono2x', 'IL2CPP', 'CoreCLR')
def get(mode, be, st, w, n, m):
    for r in rows:
        if (r['mode'], r['backend'], r['set'], r['workload'], r['n'], r['metric']) == (mode, be, st, w, str(n), m): return r
def cell(r, scale=1, fmt='{:,.0f}'):
    if r is None: return '—'
    return (fmt.format(float(r['meat_median']) / scale) + ' / ' + fmt.format(float(r['lit_median']) / scale) +
            ' ({:.2f}, {}/{})'.format(float(r['ratio']), r['wins'], r['rounds']))
def largest(mode, st):
    big = {}
    for r in rows:
        if r['mode'] == mode and r['set'] == st and r['metric'] == 'frame_med_us' and r['workload'] not in ('idle', 'first-uniform', 'uniform-after-churn', 'uniform-again'):
            big[r['workload']] = max(big.get(r['workload'], 0), int(r['n']))
    return sorted(big.items())
def table(mode, st, metric='frame_med_us', backends=BE, scale=1, fmt='{:,.0f}'):
    print('| Workload | ' + ' | '.join(backends) + ' |'); print('|---|' + '---|' * len(backends))
    for w, n in largest(mode, st):
        print('| `%s` %s | ' % (w, '{:,}'.format(n)) + ' | '.join(cell(get(mode, be, st, w, n, metric), scale, fmt) for be in backends) + ' |')
    print()
def counts(metric):
    print('| Mode, set | ' + ' | '.join(BE) + ' |'); print('|---|' + '---|' * 3)
    for mode, st in [('manual', 'main'), ('manual', 'validation'), ('manual', 'odd'), ('loop', 'main'), ('w2', 'main')]:
        cells = []
        for be in BE:
            rs = [r for r in rows if r['mode'] == mode and r['set'] == st and r['backend'] == be and r['metric'] == metric and r['workload'] != 'idle']
            if not rs: cells.append('—'); continue
            slower = sorted(((float(r['ratio']), r['workload'], r['n']) for r in rs if float(r['ratio']) >= 1), reverse=True)
            cells.append('%d of %d' % (len(slower), len(rs)) + ('' if not slower else ': ' + ', '.join('`%s` %s (%.2f)' % (w, '{:,}'.format(int(n)), q) for q, w, n in slower[:6]) + (' …' if len(slower) > 6 else '')))
        print('| %s, %s | ' % (mode, st) + ' | '.join(cells) + ' |')
    print()
print('### Rows where MeatMotion is slower: frame median\n'); counts('frame_med_us')
print('### Rows where MeatMotion is slower: p95 frame\n'); counts('frame_p95_us')
print('### Rows where MeatMotion is slower: creation plus first update\n'); counts('create_first_us')
print('### Manual dispatcher, main set, frame median (µs)\n'); table('manual', 'main')
print('### Manual dispatcher, validation set, frame median (µs)\n'); table('manual', 'validation')
print('### Player loop, main set, frame median (µs)\n'); table('loop', 'main')
print('### Two job workers (CoreCLR), main set, frame median (µs)\n'); table('w2', 'main', backends=('CoreCLR',))
print('### Manual dispatcher, main set, creation plus first update (ms)\n'); table('manual', 'main', 'create_first_us', scale=1000, fmt='{:,.2f}')
