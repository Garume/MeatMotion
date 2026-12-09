# Compares AUDIT_DUMP files of meat and lit value by value. Usage: compare72.py <dumpdir> [tol]
import sys, os, struct, glob
d = sys.argv[1]; tol = float(sys.argv[2]) if len(sys.argv) > 2 else 1e-3
bad = 0
for m in sorted(glob.glob(os.path.join(d, 'meat_*.bin'))):
    l = os.path.join(d, 'lit_' + os.path.basename(m)[5:])
    if not os.path.exists(l): print('missing', l); continue
    a = open(m, 'rb').read(); b = open(l, 'rb').read()
    if len(a) != len(b): print('size', os.path.basename(m), len(a), len(b)); bad += 1; continue
    n = len(a) // 4
    x = struct.unpack('<%df' % n, a); y = struct.unpack('<%df' % n, b)
    diffs = [abs(p - q) for p, q in zip(x, y)]
    worst = max(diffs) if diffs else 0
    over = sum(1 for v in diffs if v > tol)
    if over: bad += 1
    print('%-48s values=%7d max_abs_diff=%.3g over_tol=%d' % (os.path.basename(m)[5:-4], n, worst, over))
print('workloads over tolerance:', bad)
