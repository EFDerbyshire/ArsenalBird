# The ways that Ways.cs wrote, against the ship's own solids and against each other. python3 ways.py ways.txt out|in|pairs (three jobs, side by side)
import sys, os, numpy as np
sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
import modelfile
SPAN, HIGH, LONG = 3.4, 0.9, 4.2   # half of a drone with room to spare, m
S = [(n, m) for q in modelfile.solids().values() for n, m in q]
planes = [(n, *(lambda e: (e[:, :3], e[:, 3]))(np.unique(np.round(np.c_[m.face_normals, -np.einsum('ij,ij->i', m.face_normals, m.triangles[:, 0])], 4), axis=0)), m.bounds) for n, m in S]
g = np.array([(x, y, z) for x in np.linspace(-SPAN, SPAN, 7) for y in (-HIGH, 0, HIGH) for z in np.linspace(-LONG, LONG, 7)])
def clear(pts):  # a lower bound of the distance to the ship
    best = 99, ''
    for n, N, d, b in planes:
        if (np.maximum(b[0] - pts.max(0), pts.min(0) - b[1]) > best[0]).any(): continue
        c = (pts @ N.T + d).max(1).min()
        if c < best[0]: best = c, n
    return best
runs = {}; caught = []
for l in open(sys.argv[1]):
    w, t, c, b, *f = l.strip().split(';')
    if w == 'caught': caught.append((float(f[0]), float(f[1]), t, c, int(b)))
    else: runs.setdefault((w, t, c, int(b)), []).append([float(v) for v in f])
runs = {k: np.array(v) for k, v in runs.items()}
C = np.array([c[:2] for c in caught]); assert (C[:, 0] > 0).all(), [c for c in caught if c[0] < 0]
print(f'{len(C)} ways back all caught, after {C[:, 0].min():.0f} to {C[:, 0].max():.0f} s; hardest push {C[:, 1].max():.1f} m/s2')
def turned(r): a = np.radians(r[4]); return np.array([[np.cos(a), -np.sin(a), 0], [np.sin(a), np.cos(a), 0], [0, 0, 1]])
job = sys.argv[2]
for w in ('out', 'in'):
    if w != job: continue
    rows = []
    for k, R in runs.items():
        if k[0] != w: continue
        for r in (R[::3] if w == 'out' else R[-150::5]):
            if w == 'out' and r[0] < 1.3 or np.linalg.norm(r[1:4]) > 700: continue
            c, n = clear(g @ turned(r).T + r[1:4])
            rows.append((c, n, k, r))
    rows.sort(key=lambda q: q[0]); print(w, 'closest to the ship:', *[(round(float(c), 1), n, k[1:], [float(v) for v in r]) for c, n, k, r in rows[:4]], sep='\n   ')
    if w == 'out':
        up = [q for q in rows if 30 < q[3][4] < 150]; print('   closest while it rolls:', round(float(up[0][0]), 1), 'm to', up[0][1])
# drones after each other: every pair of one group, one let go some time after the other; before that it hangs
if job == 'pairs':
    def ext(R): a = np.radians(R[:, 4]); c, s = abs(np.cos(a)), abs(np.sin(a)); w, h = np.where(R[:, 0] < 1.7, 1.6, SPAN), np.where(R[:, 0] < 1.7, 1.6, HIGH); return np.c_[c * w + s * h, s * w + c * h, np.full(len(R), LONG + .4)]   # folded at first (Bays.Pose)
    worst = (99,)
    for (w, t, c, i), A in runs.items():
        if w != 'out': continue
        for j in range(i // 20 * 20, i // 20 * 20 + 20):
            if j == i: continue
            B = runs[(w, t, c, j)]
            for lag in (4, 5, 6, 9, 10, 12, 15, 20, 25, 30, 40, 50):   # tenths of a second
                if lag < 12 and abs(A[0, 1] - B[0, 1]) < 8.5: continue   # Paths.Beside
                at = np.maximum(np.arange(len(A)) - lag, 0); a, b = A, B[at]
                v = (np.abs(a[:, 1:4] - b[:, 1:4]) - ext(a) - ext(b)).max(1); s = int(v.argmin())   # along the axis on which they are furthest apart
                if v[s] < worst[0]: worst = (v[s], t, c, i + 1, j + 1, lag / 10, s / 10)
    print('closest two that leave after each other: %.1f m (turn %s, climb %s, bays %d and %d, %.1f s apart, after %.1f s)' % worst)
