# Compares the AUDIT_DUMP files of meat and lit in one dump directory, value by value.
# Usage: compare.py <dumpdir> [tol]. Exits with 1 when a file has no counterpart, the sizes differ or a value
# differs by more than tol (default 1e-3). summarize.py runs the same check over a whole run.
import sys, os, struct, glob, math
d = sys.argv[1]; tol = float(sys.argv[2]) if len(sys.argv) > 2 else 1e-3
bad = 0
for lib, other in (('meat', 'lit'), ('lit', 'meat')):
    for f in sorted(glob.glob(os.path.join(d, lib + '_*.bin'))):
        if not os.path.exists(os.path.join(d, other + '_' + os.path.basename(f)[len(lib) + 1:])): print('no', other, 'file for', os.path.basename(f)); bad += 1
for m in sorted(glob.glob(os.path.join(d, 'meat_*.bin'))):
    l = os.path.join(d, 'lit_' + os.path.basename(m)[5:])
    if not os.path.exists(l): continue
    a = open(m, 'rb').read(); b = open(l, 'rb').read()
    if len(a) != len(b): print('size', os.path.basename(m), len(a), len(b)); bad += 1; continue
    n = len(a) // 4
    x = struct.unpack('<%df' % n, a); y = struct.unpack('<%df' % n, b)
    diffs = [abs(p - q) if math.isfinite(p) and math.isfinite(q) else math.inf for p, q in zip(x, y)]
    worst = max(diffs) if diffs else 0
    over = sum(1 for v in diffs if v > tol)
    if over: bad += 1
    print('%-48s values=%7d max_abs_diff=%.3g over_tol=%d' % (os.path.basename(m)[5:-4], n, worst, over))
print('files with a problem:', bad)
sys.exit(1 if bad else 0)
