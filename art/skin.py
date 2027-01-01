"""What one sees of her: smooth skin, flaps, cells, engines, fins, belly, disc. Used by build.py. Real metres; x starboard, y forward, z up, as in build.py.
Every piece goes out as (paint, triangles, corner normals, corner uv). The two skins share one layout of their pictures (see place); paint.py paints them."""
import numpy as np
from scipy.interpolate import PchipInterpolator as Pchip
from scipy.spatial import Delaunay
A = np.array; TAU = 2 * np.pi
TOP, UNDER, DARK, BLADE, YELLOW, PALE, LIGHT, RED, GREEN, WHITE = 'Skin top', 'Skin under', 'Dark grey', 'Blade', 'Tip yellow', 'Pale metal', 'Bay light', 'Lamp red', 'Lamp green', 'Lamp white'
WHITEBAR = 'Rack white'; CELL_ = 'Cell grey'
SIDE = 370.; CUT = 183.; LOW = 222.   # a picture is that many metres across; where the wing's stretch is cut in two; where the outer one starts

BORD = (41, 106, 185)   # where the middle and the wings' stretches meet
EYE = (54, 2.7, 3.2, 3.)   # the big laser's slot: y of its middle, drawn size; half width, half length of its sides, points, m
DISC = (38, 12)   # the shield's disc: y of its middle, radius, drawn size
class Shape:
    def __init__(s, S, ST, PROF, ENG, bays):
        s.S, s.ENG, s.bays = S, ENG, bays; X = A([q[0] for q in ST], float)
        # the leading edge: straight stretches, and round the middle the flared nose that grows out of them
        nose = A([(0, 69), (4, 68.9), (7, 68.3), (9, 67.1), (10.6, 65.3), (12, 63.5), (13.4, 62.1), (15, 61.1), (18, 59.95), (25, 57.9), (33, 55.6), (41, 53.3)], float)
        q = Pchip(nose[:, 0], nose[:, 1]); s._le = lambda x: np.where(x < 41, q(np.minimum(x, 41)), np.interp(x, X, [q[1] for q in ST]))
        s._te = lambda x: np.interp(x, X, [q[2] for q in ST]); s._t = Pchip(X, [q[3] for q in ST]); s._h = Pchip(X, [q[4] for q in ST])
        p = A(PROF); p[-1, 1:] = .007, -.007; r = np.sqrt(p[:, 0]); s._up, s._lo = Pchip(r, p[:, 1]), Pchip(r, p[:, 2]); s._nose = [Pchip([0, .01, .03, .1, .2, .3, .4], q) for q in ([0, .07, .13, .28, .47, .5, .5], [0, -.04, -.07, -.14, -.24, -.33, -.4])]; b = A([(0, 0), (.03, .16), (.08, .29), (.14, .41), (.2, .48), (.28, .5), (.52, .5), (.64, .455), (.8, .31), (1, .05)]); q_ = Pchip(np.sqrt(b[:, 0]), b[:, 1]); s._back = lambda u: q_(np.sqrt(u))
    le = lambda s, x: s.S * s._le(np.abs(x) / s.S); te = lambda s, x: s.S * s._te(np.abs(x) / s.S)
    edge = lambda s, x: np.maximum(s.le(x), np.where(np.abs(x) < 25 * s.S, np.interp(np.abs(x) / s.S, [0, 4, 7, 9, 25], [69, 68.9, 68.3, 67.1, 57.9]), -999) * s.S)   # the leading edge without the notch beside the nose
    u = lambda s, x, y: np.clip((s.le(x) - y) / (s.le(x) - s.te(x)), 0, 1)
    y = lambda s, x, u: s.le(x) + (s.te(x) - s.le(x)) * u
    def z(s, x, y, top, bare=False):
        a = np.abs(x) / s.S
        # beside the nose the sections run on as if the notch in the edge weren't there, and its flanks round them off
        lead = s.edge(x); deep = (lead - s.le(x)) / s.S; u = np.clip((lead - y) / (lead - s.te(x)), 0, 1); off = np.clip((s.le(x) - y) / s.S / (6 * np.clip(deep / 1.2, .02, 1)), 0, 1); flank = np.where(deep > 1e-3, np.sqrt(1 - (1 - off) ** 2), 1.); f = (s._up if top else s._lo)(np.sqrt(u)); v = np.clip((20 - a) / 10, 0, 1); v = v * v * (3 - 2 * v); f = f + v * (s._nose[0 if top else 1](u) - f) * (u < .4); z = s._h(a) + s._t(a) * f
        if top: w = np.clip((40 - a) / 18, 0, 1); w = w * w * (3 - 2 * w); z = z + w * s._t(a) * (np.where(u < .4, f + (s._back(u) - f) * (1 - v), s._back(u)) - f)      # flat on top from the disc to the tail
        z = s._h(a) + (z - s._h(a)) * flank
        z = z - 1.3 * np.exp(-(a / 9) ** 2) * np.clip(1 - u / .3, 0, 1) ** 2      # the nose hangs a little
        if not top and not bare: z = z - s.belly(a, y / s.S, u)
        return s.S * z
    def belly(s, a, y, u):
        step = lambda q: (lambda t: t * t * (3 - 2 * t))(np.clip(q, 0, 1)); end = step((1 - u) / .14)
        wide = np.interp(y, [-16, 5, 25, 46], [13, 15, 13, 7]); keel = 2. * step((wide + 1.6 - a) / 3.2) * step((50 - y) / 11)
        q = (y - 9) / np.where(y > 9, 30, 27); r = (a - 27) / 8; pod = 4.6 * np.clip(1 - q * q - r * r * (1 + .5 * np.clip(q, 0, 1)), 0, 1) ** .62
        d = np.hypot((a - 7.6) / 5., np.where(y > 25, (y - 25) / 7.5, np.clip(-y, 0, None) / 6)); tube = 4. * np.clip(1 - d * d, 0, 1) ** .64   # the two long bulges, run out softly into the hull
        return np.maximum(keel, pod) * end + tube

def place(x, y, sh):   # where a spot of the wing lies in its picture, metres from the top left corner
    s = np.abs(x); c = sh.edge(x) - y; out = s >= CUT - 1e-6; return np.stack([np.where(out, s - CUT + 2, s + 1), np.where(out, LOW + c, c + 2)], -1)
uv = lambda m: np.stack([m[..., 0] / SIDE, 1 - m[..., 1] / SIDE], -1)

def normals(V, F, edge=38):   # soft over every edge less sharp than that
    T = V[F]; n = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); a = np.linalg.norm(n, axis=1, keepdims=True); n1 = n / np.maximum(a, 1e-12)
    key = np.unique(np.round(V, 3), axis=0, return_inverse=True)[1].ravel()[F].ravel(); face = np.repeat(np.arange(len(F)), 3); o = np.argsort(key, kind='stable'); k = key[o]; start = np.r_[0, np.flatnonzero(np.diff(k)) + 1, len(k)]; size = np.diff(start)
    out = np.zeros((len(key), 3)); cos = np.cos(np.radians(edge))
    for w in np.unique(size):
        g = o[start[:-1][size == w][:, None] + np.arange(w)]; f = face[g]; d = np.einsum('gik,gjk->gij', n1[f], n1[f]) > cos; out[g] = np.einsum('gij,gjk->gik', d, n[f])
    return (out / np.maximum(np.linalg.norm(out, axis=1, keepdims=True), 1e-12)).reshape(-1, 3, 3)

class Kit:
    def __init__(s): s.parts = []
    def add(s, sec, paint, V, F, UV=None, edge=38, both=True, out=None):   # out: a point or a direction the faces look away from or along
        V = A(V, float); F = A(F, int); T = V[F]; c = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); F = F[np.linalg.norm(c, axis=1) > 1e-7]
        if out is not None:
            T = V[F]; c = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); w = (c * (T.mean(1) - A(out, float))).sum(1) < 0; F[w] = F[w][:, ::-1]
        UV = np.zeros((len(V), 2)) if UV is None else uv(A(UV, float)); N = normals(V, F, edge)
        for k in ((1, -1) if both else (1,)):
            q = V * (k, 1, 1); n = N * (k, 1, 1); f = F if k > 0 else F[:, ::-1]
            s.parts.append((sec if isinstance(sec, str) else sec(k), paint, q[f], n if k > 0 else n[:, ::-1], UV[f]))
    def loft(s, sec, paint, rings, UV=None, edge=38, both=True, ends=True, closed=True, flip=False, see=None, away=None):   # rings: stations x points x 3
        R = A(rings, float); m, n = R.shape[:2]; i = np.arange(m * n).reshape(m, n); j = np.roll(i, -1, 1) if closed else i[:, 1:]; i_ = i if closed else i[:, :-1]
        UV = None if UV is None else A(UV, float).reshape(-1, 2)
        q = np.stack([i_[:-1], i_[1:], j[1:], j[:-1]], -1).reshape(-1, 4); F = np.concatenate([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]); V = R.reshape(-1, 3)
        if ends:
            e = []
            for k, r in ((0, i[0]), (1, i[-1])): c = len(V); V = np.vstack([V, V[r].mean(0)]); e.append(np.stack([np.full(n, c), r, np.roll(r, -1)] if not k else [np.full(n, c), np.roll(r, -1), r], -1)); UV = None if UV is None else np.vstack([UV, UV[r].mean(0)])
            F = np.concatenate([F, *e])
        T = V[F]
        if see is not None:   # a point from which the painted side is seen
            if (np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]) * (A(see, float) - T.mean(1))).sum() < 0: F = F[:, ::-1]
        elif ends:
            vol = np.einsum('ij,ij->i', T[:, 0] - V.mean(0), np.cross(T[:, 1] - V.mean(0), T[:, 2] - V.mean(0))).sum()
            if (vol < 0) != flip: F = F[:, ::-1]
        elif flip: F = F[:, ::-1]
        s.add(sec, paint, V, F, UV, edge, both, away)   # away: a point all its faces look away from
    def box(s, sec, paint, c, size, axes=None, both=False, taper=1.):
        M = np.eye(3) if axes is None else A(axes, float); P = [[A(c, float) + M.T @ (A((a, b, e), float) * size * ((taper, taper, 1) if e > 0 else 1) / 2) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for e in (-1, 1)]; s.loft(sec, paint, P, both=both, edge=10)

HEX = lambda w, l, tip: A([(-w, -l), (0, -l - tip), (w, -l), (w, l), (0, l + tip), (-w, l)], float)   # a cell's outline: half width, half length of its sides, how far its points reach on
CELL = dict(w=4.05, l=5.3, tip=2.7); RIM = .4; OUT = 4.2   # OUT: how much further behind the wing the big engines end than the small ones, drawn size
LAUNCHERS = ((13.2, 15.5), (36.5, 11), (47, 33), (80.5, -2.8), (140, -13.7), (218, -20.7)); BALLS = ((185, False),)   # only under the wings
KEEL = dict(ends=(-16.3, -12.8, 31.8, 35.5), rib=A([(.9, 0), (.74, .14), (.55, .35)]), full=A([(2.05, 0), (1.65, 1.35), (1.15, 3.5)]))   # what a pulse laser hangs from: where it grows out of its rib and is whole again, behind the ball, m; half width and depth at the wing, at its crease, at its underside
NOTCH_ = ([0, 1.35, 2.35, 2.9], [1.25, 1.25, .6, 0]); BALL, LENS = 1.7, .38   # the notch: how deep, that far before and behind the ball; the ball's radius, half the angle its window takes
MOUNT, GLASS = 'Laser mount', 'Lens'; mount = lambda u, v: np.stack([np.asarray(u) / 54, np.asarray(v) / 27], -1) * SIDE   # their picture is 54 x 27 m: the keel unrolled, under it the ball and the rib
def side(k): return 'starboard' if k > 0 else 'port'
ZONES = [(42, 100, 6), (112, 179, 6), (191, 256, 6)]   # where the flaps are, drawn size, and how many
HINGE = .8
INTAKES = [(27 + e * 3.9, 7, 2.5, 3.4) for e in (1, -1)] + [(27 + q, y, 1.15, 1.15) for q, y in ((-4.4, 11), (-2.5, 11.3), (2.5, 11.3), (4.4, 11), (-4.2, 3), (-2.4, 2.6), (2.4, 2.6), (4.2, 3))]   # beside the fins: x, y, width, length, drawn size
GRATES = [(e * q, y, .75, 2.2) for q, y in ((2.9, -5.9), (4., -10.)) for e in (1, -1)] + [(e * 1., -12.3 - .6 * i, 1.4, .26) for i in range(3) for e in (1, -1)]   # in the tail plate
CLIPS = np.radians(np.arange(6) * 60.); CLIP, NOTCH = (.75, 2.2), (.95, 2.5)   # the disc's clips: half width, how far they reach over the hull; the same of their cutouts
FIN = (7., -6.5, -10., -25.)   # the fin under a big engine: where it meets the engine, where it turns back to it, from where its rudder hangs, its tip
def rounded(a, b, r, n=3):   # outline of an opening, a x b, its corners rounded
    return np.concatenate([A([(sx * (a / 2 - r) + r * np.cos(q), sy * (b / 2 - r) + r * np.sin(q)) for q in np.linspace(w, w + np.pi / 2, n)]) for sx, sy, w in ((1, 1, 0), (-1, 1, np.pi / 2), (-1, -1, np.pi), (1, -1, 1.5 * np.pi))])
def build(sh):
    sh.pulses = []; S, K = sh.S, Kit(); wing = lambda x: (lambda a: 'Middle' if a < BORD[0] else 'Inner ' if a < BORD[1] else 'Mid ' if a < BORD[2] else 'Outer ')(x / S)
    zones = [(a * S, b * S, n) for a, b, n in ZONES]; infl = lambda x: np.any([(x > a) & (x < b) for a, b, _ in zones], axis=0); C0, CR, GAP = A((0., DISC[0] * S)), DISC[1] * S, 2.2
    cells = [(x, y, z) for _, x, y, z in sh.bays if x > 0]
    # ---- skin, both sides at once, one half; the other is its mirror
    half = S * 300; xs = np.unique(np.round(np.r_[np.linspace(0, 36 * S, 66), np.linspace(36 * S, 256 * S, 93), np.linspace(256 * S, half, 30), CUT, [q for a, b, _ in zones for q in (a, b)], [S * v for v in BORD]], 3)); xs = xs[np.r_[True, np.diff(xs) > .35]]
    us = np.r_[(np.linspace(0, 1, 15) ** 2) * .16, np.linspace(.16, HINGE, 52)[1:], np.linspace(HINGE, 1, 6)[1:]]; W = 130.   # u is stretched to metres for a fair net
    def hole(x, y, top):
        if top:
            q = np.hypot(x, y - C0[1]) < CR + GAP
            for t in CLIPS: a, b = x * np.cos(t) + (y - C0[1]) * np.sin(t), (y - C0[1]) * np.cos(t) - x * np.sin(t); q |= (a > 0) & (a < CR + GAP + NOTCH[1]) & (np.abs(b) < NOTCH[0])
            return q
        dx, dy = np.abs(x), np.abs(y - EYE[0] * S); w = EYE[1]; out = (dx < w) & (dy < EYE[2] + EYE[3] * (1 - dx / w))
        for cx, cy, _ in cells: dx, dy = np.abs(x - cx), np.abs(y - cy); w = CELL['w'] + RIM * .5; l = CELL['l'] + RIM * .3; out |= (dx < w) & (dy < l + CELL['tip'] * (1 - dx / w))
        for cx, cy, a, b in INTAKES: out |= (np.abs(x - cx * S) < a * S / 2) & (np.abs(y - cy * S) < b * S / 2)
        return out
    hw = np.arcsin(NOTCH[0] / (CR + GAP)); brim = []   # the edge of the hole round the disc, with the cutouts for its clips
    for t in CLIPS:
        e, n_ = A((np.cos(t), np.sin(t))), A((-np.sin(t), np.cos(t))); r0, r1 = (CR + GAP) * np.cos(hw), CR + GAP + NOTCH[1]
        brim += [e * a + n_ * b for a, b in [(v, -NOTCH[0]) for v in np.linspace(r0, r1, 4)] + [(r1, 0)] + [(v, NOTCH[0]) for v in np.linspace(r1, r0, 4)]] + [(CR + GAP) * A((np.cos(q), np.sin(q))) for q in np.linspace(t + hw, t + np.pi / 3 - hw, 32)[1:-1]]
    brim = A(brim) + C0
    V, F, kind = [], [], []; n0 = 0
    for top in (True, False):
        gx, gu = [q.ravel() for q in np.meshgrid(xs, us)]; gy = sh.y(gx, gu); rims = []
        if top: rims.append(brim[brim[:, 0] > -1e-6])
        if not top: h = HEX(*EYE[1:])[[4, 3, 2, 1]]; rims.append(np.concatenate([h[i] + (h[i + 1] - h[i]) * np.linspace(0, 1, 7)[:, None] for i in range(3)]) + (0, EYE[0] * S))
        for cx, cy, _ in ([] if top else cells):
            h = HEX(CELL['w'] + RIM * .5, CELL['l'] + RIM * .3, CELL['tip']); rims.append(np.concatenate([h[i] + (h[(i + 1) % 6] - h[i]) * np.linspace(0, 1, 7)[:-1, None] for i in range(6)]) + (cx, cy))
        for cx, cy, a, b in ([] if top else INTAKES): q = A([(-1, -1), (1, -1), (1, 1), (-1, 1)]) * (a * S / 2, b * S / 2); rims.append(np.concatenate([q[i] + (q[(i + 1) % 4] - q[i]) * np.linspace(0, 1, 6)[:-1, None] for i in range(4)]) + (cx * S, cy * S))
        R = np.concatenate(rims); near = np.zeros(len(gx), bool)
        from scipy.spatial import cKDTree
        near = (cKDTree(R).query(np.stack([gx, gy], -1))[0] < .7) & (gx > .01) | hole(gx, gy, top); R[:, 0] = np.maximum(R[:, 0], 0)
        P = np.concatenate([np.stack([gx, gu], -1)[~near], np.stack([R[:, 0], sh.u(R[:, 0], R[:, 1])], -1)]); D = Delaunay(P * (1, W), qhull_options='QJ Pp').simplices
        c = P[D].mean(1); cy = sh.y(c[:, 0], c[:, 1]); a = P[D] * (1, W); e1, e2 = a[:, 1] - a[:, 0], a[:, 2] - a[:, 0]; ok = ~hole(c[:, 0], cy, top) & ~(infl(c[:, 0]) & (c[:, 1] > HINGE)) & (np.abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]) > 1e-4)
        y = sh.y(P[:, 0], P[:, 1]); Q = np.stack([P[:, 0], y, sh.z(P[:, 0], y, top)], -1); D = D[ok]; n = np.cross(Q[D[:, 1]] - Q[D[:, 0]], Q[D[:, 2]] - Q[D[:, 0]])[:, 2]; w = (n < 0) == top; D[w] = D[w][:, ::-1]
        V.append(Q); F.append(D + n0); kind += [top] * len(D); n0 += len(Q)
    V, F, kind = np.concatenate(V), np.concatenate(F), A(kind); N = normals(V, F, 50); ctr = V[F].mean(1)
    # the cut in the skins' pictures runs along a row of points
    for k in (1, -1):
        for top in (True, False):
            for sec in ('Middle', 'Inner ', 'Mid ', 'Outer '):
                for far in (False, True):
                    m = (kind == top) & A([wing(x) == sec for x in ctr[:, 0]]) & ((ctr[:, 0] > CUT) == far)
                    if not m.any(): continue
                    q = V[F[m]]; x = np.maximum(q[..., 0], CUT) if far else np.minimum(q[..., 0], CUT - 1e-3); t = uv(place(x, q[..., 1], sh)); q = q * (k, 1, 1); n = N[m] * (k, 1, 1)
                    if k < 0: q, n, t = q[:, ::-1], n[:, ::-1], t[:, ::-1]
                    K.parts.append((sec + (side(k) if sec != 'Middle' else ''), TOP if top else UNDER, q, n, t))
    # ---- trailing edge where there is no flap, and what closes the wing before the flaps
    def wall(sec, pts, paint, out):   # pts: (x, y) in a row; from the lower to the upper skin
        P = A(pts); lo = np.column_stack([P, sh.z(P[:, 0], P[:, 1], False)]); hi = np.column_stack([P, sh.z(P[:, 0], P[:, 1], True)]); n = len(P); i = np.arange(n - 1); T = np.concatenate([np.stack([i, i + 1, i + 1 + n], -1), np.stack([i, i + 1 + n, i + n], -1)]); Q = np.vstack([lo, hi]); K.add(sec, paint, Q, T, place(Q[:, 0], Q[:, 1], sh), out=Q.mean(0) - A(out, float) * 400)
    edges = [0] + [q for a, b, _ in zones for q in (a, b)] + [half]
    for i, (a, b) in enumerate(zip(edges, edges[1:])):
        x = np.unique(np.r_[a, xs[(xs > a) & (xs < b)], b]); flap = i % 2; sec = lambda k, m=(a + b) / 2: wing(m) + (side(k) if m / S > BORD[0] else '')
        if not flap: wall(sec, [(q, sh.y(q, 1.)) for q in x], TOP, (0, -1, 0))
        if flap:   # a cove under the skins' edges, in which the flaps' round fronts turn
            yc = lambda q: sh.y(q, HINGE) + (sh.z(q, sh.y(q, HINGE), True) - sh.z(q, sh.y(q, HINGE), False)) / 2 + .35; cove = lambda q: [(q, y_, sh.z(q, y_, t_) + d_) for y_, t_, d_ in ((sh.y(q, HINGE), True, 0), (yc(q), True, -.3), (yc(q), False, .3), (sh.y(q, HINGE), False, 0))]
            K.loft(sec, DARK, [cove(q) for q in x], closed=False, ends=False, edge=20, see=((a + b) / 2, sh.y((a + b) / 2, HINGE) - .5, float(sh.z((a + b) / 2, sh.y((a + b) / 2, HINGE), True) + sh.z((a + b) / 2, sh.y((a + b) / 2, HINGE), False)) / 2))
            for q, o in ((a, 1), (b, -1)): wall(sec, [(q, y_) for y_ in np.r_[yc(q), sh.y(q, np.linspace(HINGE, 1, 7))]], DARK, (o, 0, 0))
    wall('Outer ' .__add__('starboard') and (lambda k: 'Outer ' + side(k)), [(half, sh.y(half, v)) for v in us], TOP, (1, 0, 0))
    # ---- flaps: each its own shape that turns about its hinge (build.py makes them nodes, src/Surfaces.cs moves them), round in front, with wedges of sky between them
    sh.hinges = {}; num = 0
    for a, b, n in zones:
        w = (b - a) / n
        for i in range(n):
            num += 1; x0, x1 = a + i * w + .4, a + (i + 1) * w - .4; cut = 2.9; rings, U, ends = [], [], []
            for x, pull in ((x0 + (0 if i else .15), 0 if i else -.7), (x1, 1)):   # the innermost of a row clears the wing beside it too
                r, t = [], []; yh = sh.y(x, HINGE); hi, lo = float(sh.z(x, yh, True)), float(sh.z(x, yh, False)); zh, r_ = (hi + lo) / 2, (hi - lo) / 2 - .08; ends.append((x, yh, zh))
                for top, vs in ((True, np.linspace(HINGE, .997, 6)), (False, np.linspace(.997, HINGE, 6))):
                    for v in vs: q = x - pull * cut * max(0, (v - HINGE) / (1 - HINGE)); y = sh.y(q, v); r.append((q, y, sh.z(q, y, top) + (-.08 if top else .08))); t.append(place(q, y, sh))
                for g in np.linspace(-np.pi / 2, np.pi / 2, 9)[1:]: r.append((x, yh + r_ * np.cos(g), zh + r_ * np.sin(g))); t.append(place(x, yh + .2, sh))
                rings.append(r); U.append(t)
            R, U = A(rings), A(U); m = (x0 + x1) / 2; sec = lambda k, m=m, num=num: f'Elevon {side(k)} {num:02}|{wing(m) + side(k)}'; c = R.reshape(-1, 3).mean(0); sh.hinges[f'Elevon {num:02}'] = ends
            for paint, o in ((TOP, [*range(0, 6)]), (UNDER, [*range(5, 12)]), (UNDER, [*range(11, 16)]), (TOP, [*range(15, 20)])): K.loft(sec, paint, R[:, o], U[:, o].reshape(-1, 2), ends=False, closed=False, edge=35, away=c)
            for e in (0, 1): q = R[e]; K.add(sec, UNDER, np.vstack([q, ends[e]]), [(20, j, (j + 1) % 20) for j in range(20)], np.vstack([U[e], U[e].mean(0)]), out=c)
    # ---- cells: open to the air, a thin pale edge flush with the belly; the rack across them is what a drone sticks to (Bays.Rack)
    for sec, x, y, z in sh.bays:
        def o(g, dz, skin=False): h = HEX(CELL['w'] + g, CELL['l'] + g * .5, CELL['tip'] + g * .25) + (x, y); return np.column_stack([h, (sh.z(h[:, 0], h[:, 1], False) if skin else z) + np.full(6, dz)])
        K.loft(sec, PALE, [o(RIM + .05, .5, True), o(RIM + .05, -.02, True), o(RIM - .03, -.16, True), o(.08, -.16, True), o(.05, .15, True)], both=False, ends=False, edge=12, see=(x, y, z - 40))
        slot = lambda g, dz: np.column_stack([HEX(1.5 + g, 2.6 + g * .5, 1.5 + g * .3) + (x, y), np.full(6, z + dz)])
        K.loft(sec, DARK, [o(.1, .15, True), o(0, .3, True), o(-.25, 4.4)], both=False, ends=False, edge=12, see=(x, y, z - 40))
        K.loft(sec, CELL_, [o(-.25, 4.4), slot(.35, 4.4)], both=False, ends=False, edge=12, see=(x, y, z - 40)); K.loft(sec, PALE, [slot(.35, 4.42), slot(.3, 4.3), slot(.05, 4.3), slot(0, 4.42)], both=False, ends=False, edge=12, see=(x, y, z - 40))
        K.loft(sec, DARK, [slot(0, 4.4), slot(-.1, 5.6)], both=False, ends=False, edge=12, see=(x, y, z - 40)); c = slot(-.1, 5.6); K.add(sec, DARK, c, [(0, i, i + 1) for i in range(1, 5)], both=False, out=c.mean(0) + (0, 0, 9))
        K.box(sec, PALE, (x, y, z + 4.5), (.9, 6.4, .18))   # a rail on two short posts
        for e in (-1.6, 1.6): K.box(sec, WHITEBAR, (x, y + e, z + 5.05), (.34, .4, 1.))
        for e in (-1, 1): K.box(sec, PALE, (x + e * 2.9, y, z + 4.36), (.3, 7.5, .14)); K.box(sec, LIGHT, (x + e * 2.4, y + 5.6, z + 4.34), (.4, .14, .08))
    # ---- the big laser looks out of a slot under the nose: a bevelled edge, a dark pit, its lens hangs inside (build.py)
    e_ = lambda g, dz: (lambda h: np.column_stack([h, sh.z(h[:, 0], h[:, 1], False) + dz]))(HEX(EYE[1] + g, EYE[2] + g * .5, EYE[3] + g * .3) + (0, EYE[0] * S))
    K.loft('Middle', CELL_, [e_(.05, .3), e_(.05, -.1), e_(-.15, -.12), e_(-1.1, .9)], both=False, ends=False, edge=12, see=(0, EYE[0] * S, -60)); K.loft('Middle', DARK, [e_(-1.1, .9), e_(-1.1, 4.5)], both=False, ends=False, edge=12, see=(0, EYE[0] * S, -60)); c = e_(-1.1, 4.5); K.add('Middle', DARK, c, [(0, i, i + 1) for i in range(1, 5)], both=False, out=c.mean(0) + (0, 0, 9))
    # ---- the disc in her back that makes the shield
    t = np.linspace(0, TAU, 73); rr = np.r_[0, np.linspace(.12, 1, 9)] * CR; up = lambda x, y: sh.z(x, y, True); ringz = lambda r, dz: np.column_stack([r * np.cos(t[:-1]), C0[1] + r * np.sin(t[:-1]), up(r * np.cos(t[:-1]), C0[1] + r * np.sin(t[:-1])) + dz])
    D = A([ringz(max(r, .01), 2.9 * (1 - (r / CR) ** 2) + .02) for r in rr]); K.loft('Upper tower', TOP, D, place(D[..., 0], D[..., 1], sh).reshape(-1, 2), ends=False, both=False, edge=40, see=(0, C0[1], 300)); K.loft('Upper tower', PALE, [ringz(CR, .02), ringz(CR + .12, -.12), ringz(CR + .12, -2.6)], ends=False, both=False, edge=30, away=(0, C0[1], float(up(0., C0[1])) - 1))
    bz = up(brim[:, 0], brim[:, 1]); q = np.hypot(brim[:, 0], brim[:, 1] - C0[1]) > CR + GAP - .5; cutout = np.hypot(brim[:, 0], brim[:, 1] - C0[1]) > CR + GAP + .01; B_ = lambda g, dz: np.column_stack([brim, bz + dz])
    K.loft('Upper tower', CELL_, [B_(0, .01), np.column_stack([brim, bz - np.where(cutout, .85, 2.5)])], ends=False, both=False, edge=20, see=(0, C0[1], 40)); K.loft('Upper tower', BLADE, [ringz(CR - .2, -2.4), ringz(CR + GAP + .1, -2.4)], ends=False, both=False, see=(0, C0[1], 300))
    for t in CLIPS:
        e, n_ = A((np.cos(t), np.sin(t))), A((-np.sin(t), np.cos(t))); at = lambda a, b, dz: (lambda p: (*p, float(up(*p)) + dz))(C0 + e * a + n_ * b); r0, r1 = (CR + GAP) * np.cos(hw) - .05, CR + GAP + NOTCH[1]
        K.add('Upper tower', CELL_, [at(r0, -NOTCH[0], -.85), at(r1, -NOTCH[0], -.85), at(r1, NOTCH[0], -.85), at(r0, NOTCH[0], -.85)], [(0, 1, 2), (0, 2, 3)], both=False, out=(0, 0, -900))
        prof = ((-1, -.75), (-1, -.1), (-.86, 0), (.86, 0), (1, -.1), (1, -.75)); K.loft('Upper tower', PALE, [[at(a, CLIP[0] * b * w, z_ + d) for b, z_ in prof] for a, w, d in ((CR - .9, .9, -.1), (CR - .7, 1, .05), (CR + GAP + CLIP[1] - .2, 1, .0), (CR + GAP + CLIP[1], .9, -.12))], both=False, edge=25)
        K.box('Upper tower', DARK, at(CR + GAP + CLIP[1] - .8, 0, 0), (.45, .45, .06), [(*e, 0), (*n_, 0), (0, 0, 1)]); x, y = C0 + .45 * CR * A((np.cos(t + np.pi / 6), np.sin(t + np.pi / 6))); K.box('Upper tower', DARK, (x, y, up(x, y) + 2.9 * (1 - .45 ** 2) + .03), (.5, .9, .1), [(*e, 0), (*n_, 0), (0, 0, 1)])
    # ---- engines
    lamps = []
    for n, (ex, r, over, _, nose) in enumerate(sh.ENG):
        f = r / 8 * S; x = ex * S; te = float(sh.te(x)); sec = lambda k, n=n: f'Engine {n * 2 + (1 if k < 0 else 2)}'; zs = S * (float(np.interp(ex, [q[0] for q in ST_], [q[4] for q in ST_])) + over); big = n == 0; R = (2.75 if big else 2.6) * f; end = te - OUT * S * big
        tip = te + nose * S; hub = end - 4 * f; L = tip - hub; zt = float(sh.z(x, tip, True)) + (-.05 if big else .12) * R; q = np.r_[np.linspace(0, .2, 9) ** 1.0, np.linspace(.2, 1, 17)[1:]]; ring = np.linspace(0, TAU, 33)[:-1] + np.pi / 2
        w_, e_r, po, bk = (.72, 2.04 * f / R, 1.3, .28) if big else (.62, .8, 1.15, .38); fat = lambda s: R * np.where(s < w_, np.sqrt(np.clip(1 - (1 - s / w_) ** 2, 0, 1)) ** po, 1 - (1 - e_r) * np.clip((s - w_) / bk, 0, 1) ** 2); mid = (lambda s: np.where(s < .36, zt + 4.1 * S * (1 - (1 - np.clip(s / .36, 0, 1)) ** 2.2), np.interp(s, [.36, 1], [zt + 4.1 * S, zs + fat(1.)])) - fat(s)) if big else lambda s: zt + (zs - zt) * (lambda w: w * w * (3 - 2 * w))(np.clip(s / .7, 0, 1))   # a big one rises a little out of the wing and then runs on almost level
        ox, oy, per = (170, 3, 52.) if big else (280, 3, 30.); rows = [np.column_stack([x + fat(s) * np.cos(ring), np.full(32, tip - L * s), mid(s) + fat(s) * np.sin(ring)]) for s in q]; T = A([[(ox + L * s, oy + per * (j / 32)) for j in range(32)] for s in q]); full = A(rows)
        full = np.concatenate([full, full[:, :1]], 1); T = np.concatenate([T, T[:, :1] + (0, per)], 1); K.loft(sec, TOP, full, T.reshape(-1, 2), closed=False, ends=False, flip=True)
        # what carries it: a blade between wing and engine, wide where it meets them
        if not big:
            y0, y1 = te + L * .5 if big else te + L * .5, te - 1.2 * f; levels = np.linspace(0, 1, 9); m = 15; chord = np.r_[np.linspace(0, 1, m), np.linspace(1, 0, m)[1:-1]]; sgn = np.r_[np.ones(m), -np.ones(m - 2)]; rows, T = [], []
            for v in levels:
                fl = 1 + .9 * (1 - v) ** 4 + .5 * v ** 5; a, b = y0 + (1 - v) * L * .1, y1 + (1 - v) ** 1.3 * 5.2 * f; yy = a + (b - a) * chord; w = .62 * f * fl * 2.1 * np.sqrt(chord) * np.clip(1 - chord, 0, 1) ** .55 * 1.35
                low = np.where(yy > te + .5, sh.z(x, np.maximum(yy, te + .5), True) - .6, sh.z(x, te + .5, True) - .6) if True else 0; zz = low + (mid(np.clip((tip - yy) / L, 0, 1)) - low) * v; rows.append(np.column_stack([x + sgn * w, yy, zz])); T.append(np.column_stack([170 + (tip - yy), 62 + (40 - (zz - zz.min())) * .9]))
            K.loft(sec, TOP, rows, A(T).reshape(-1, 2), edge=45)
        # hub and cone
        cir = lambda y, q: np.column_stack([x + q * np.cos(ring), np.full(32, y), zs + q * np.sin(ring)])
        K.loft(sec, DARK, [cir(hub + .3 * f, 2.03 * f), cir(hub - .1 * f, 2.03 * f), cir(hub - .2 * f, 1.96 * f), cir(end - 9.1 * f, 1.96 * f)], edge=25); cone = [cir(end - 9.05 * f - 5.0 * f * s, max(2.02 * f * np.sqrt(max(1 - s ** 2.0, 0)) ** 1.0, .02)) for s in np.linspace(0, 1, 15)]
        K.loft(sec, TOP, cone, A([[(284 + 5 * f * s, 75 + 14 * j / 32) for j in range(32)] for s in np.linspace(0, 1, 15)]).reshape(-1, 2), edge=60)
        for e in range(16): a = TAU * e / 16; rr_ = 2.02 * f; K.box(sec, DARK, (x + rr_ * np.cos(a), hub + 1.1 * f, zs + rr_ * np.sin(a)), (.05 * f, 1.3 * f, .22 * f), [(np.cos(a), 0, np.sin(a)), (0, 1, 0), (-np.sin(a), 0, np.cos(a))], both=True)
        if big:   # the fin under it and the brace that runs up from it behind the wing to the engine are one piece; its rudder from the lowest of the hull down to the tip
            m = 15; chord = np.r_[np.linspace(0, 1, m), np.linspace(1, 0, m)[1:-1]]; sgn = np.r_[np.ones(m), -np.ones(m - 2)]; top_, kink, low_, tip_ = FIN; cut = .7
            fin_ = lambda c, sg, z: (lambda a, b, w, o: np.column_stack([x + S * o + sg * S * w * np.sqrt(c) * np.clip(1 - c, 0, 1) ** .7 * 1.75, te + S * (a + (b - a) * c), np.full(len(c), S * z)]))(np.interp(z, [tip_, kink, 0, top_], [1.5, 15.5, 22, 24]), np.interp(z, [tip_, kink, top_], [-7.2, -5, -11.5]), np.interp(z, [tip_, low_, kink, 0, top_], [.55, 1.35, 1.6, 2.1, 3.3]) * (1 + .9 * np.exp(-((z + 8.2) / 1.7) ** 2)), np.interp(z, [tip_, kink], [3.2, 0]))
            skin_ = lambda R: np.column_stack([192 + (te + 26 * S - R[:, 1]), 100 - R[:, 2] / S])
            def piece(c, sg, zz, paint=UNDER, **k): R_ = [fin_(c, sg, z) for z in zz]; K.loft(sec, paint, R_, skin_(np.concatenate(R_)), **k)
            piece(chord, sgn, np.r_[np.linspace(top_, kink, 9), np.linspace(kink, low_, 4)[1:]], edge=45)
            # its rudder turns about the line at cut, its front round in a groove of the fin; 13 degrees to each side (src/Surfaces.cs)
            lip = lambda z: fin_(A([cut - .005]), A([1.]), z)[0]; mid_ = lambda z: fin_(A([cut]), A([0.]), z)[0]; half_ = lambda z: fin_(A([cut]), A([1.]), z)[0][0] - mid_(z)[0]
            f_ = np.linspace(0, cut - .005, 12)
            def front(z): F_ = fin_(np.r_[f_, f_[:0:-1]], np.r_[np.ones(12), -np.ones(11)], z); h = half_(z); m_ = mid_(z); deep = m_[1] + h + .25; groove = A([(m_[0] + e * (h - .04), y_, S * z) for e, y_ in ((1, F_[11, 1]), (1, deep), (-1, deep), (-1, F_[11, 1]))]); return np.vstack([F_[:12], groove, F_[12:]])
            Q = [front(z) for z in np.linspace(low_, tip_, 7)]; G = A([q[11:17] for q in Q]); R_ = A([np.vstack([q[:12], q[16:]]) for q in Q])
            K.loft(sec, UNDER, np.roll(R_, -12, 1), skin_(np.roll(R_, -12, 1).reshape(-1, 3)), closed=False, ends=False, edge=35, away=R_.reshape(-1, 3).mean(0)); K.loft(sec, DARK, G, closed=False, ends=False, edge=25, see=(x + S * 1.6, float(G[3, 0, 1]) - .3, S * (low_ + tip_) / 2))
            tipq = Q[-1]; K.add(sec, UNDER, np.vstack([R_[-1], R_[-1].mean(0)]), [(23, j, (j + 1) % 23) for j in range(23)], skin_(np.vstack([R_[-1], R_[-1].mean(0)])), both=True, out=R_[-1].mean(0) + (0, 0, 50))
            r_ = np.linspace(cut, 1, 8); arc = np.linspace(-np.pi / 2, np.pi / 2, 9)[1:-1]
            def rud(z): B_ = fin_(np.r_[r_, r_[-2::-1]], np.r_[np.ones(8), -np.ones(7)], z); h = half_(z) - .07; m_ = mid_(z); B_[0, 0] = m_[0] + h; B_[-1, 0] = m_[0] - h; return np.vstack([B_, [(m_[0] + h * np.sin(g), m_[1] + h * np.cos(g), S * z) for g in arc]])
            zz = np.r_[low_ - .28, np.linspace(low_, tip_, 7)[1:-1], tip_ + .06]; R_ = [rud(z) for z in zz]; rs = lambda k, n=n: f'Rudder {side(k)}|{sec(k)}'; K.loft(rs, UNDER, R_, skin_(np.concatenate(R_)), edge=35); sh.hinges['Rudder'] = [mid_(min(zz)), mid_(max(zz))]
            lamps.append((sec, RED, (x + S * 3.2, te - 3 * S, (tip_ - .1) * S), 1.))
    # ---- belly: the flat tail between the engines, two long blisters, hatches
    gen = lambda P, k=1.: np.column_stack([192 + np.abs(P[:, 0]) * k, 128 + (40 * S - P[:, 1]) * k])
    def solid(sec, paint, rings, both=False, edge=38, project=True): P = A(rings, float); K.loft(sec, paint, P, gen(P.reshape(-1, 3), .7) if project else None, edge=edge, both=both)
    o = [(-13.5, 3), (-13.5, -12), (-11, -14.5), (-9.5, -20), (9.5, -20), (11, -14.5), (13.5, -12), (13.5, 3)]; lid = lambda g, z: [(S * (a - np.sign(a) * g), S * (b + (g if b < -10 else 0)), S * z) for a, b in o]
    def recess(sec, hole, z, depth, slats=0, along=False, both=False, slope=(0, 0), lip=UNDER, grow=.16):   # a real opening in the belly: a rounded edge in the hull's paint, walls, a floor, slats across
        hole = A(hole); mid = hole.mean(0); size = np.ptp(hole, axis=0); zz = lambda P: z(P) if callable(z) else np.full(len(P), float(z)); o = lambda g, dz: (lambda P: np.column_stack([P, zz(P) + dz]))(mid + (hole - mid) * (1 - 2 * g / size)); see = (*mid, float(zz(mid[None])[0]) - 60)
        K.loft(sec, lip, [o(0, 0), o(grow * .3, .03), o(grow * .8, .16), o(grow, .4)], gen(np.concatenate([o(0, 0)] * 4)), ends=False, both=both, edge=60, see=see); K.loft(sec, CELL_, [o(grow, .4), o(grow, depth)], ends=False, both=both, edge=30, see=see)
        f = o(grow, depth); K.add(sec, DARK, f, [(0, i, i + 1) for i in range(1, len(f) - 1)], both=both, out=f.mean(0) + (0, 0, 9)); w, l = size - 2 * grow
        for q in range(slats):
            t = (q + .5) / slats - .5; c = mid + ((t * w, 0) if along else (0, t * l)); zc = float(zz(c[None])[0]) + min(depth * .5, .6); n_ = A((0, .8, .6)) if not along else A((.8, 0, .6)); g_ = A((1., 0, 0)) if not along else A((0, 1., 0)); u_ = g_ + (0, 0, float(zz((mid + g_[:2])[None])[0] - zz((mid - g_[:2])[None])[0]) / 2); u_ /= np.linalg.norm(u_); n_ = n_ - u_ * (n_ @ u_); n_ /= np.linalg.norm(n_); K.box(sec, CELL_, (*c, zc), ((w if not along else l) + .05, .09, min(depth * .8, (l if not along else w) / slats * .85)), [u_, np.cross(n_, u_), n_], both=both)
    zb = -5. * S; plate = [lid(1.2, -.9), lid(0, -1.5), lid(0, -3.3), lid(.35, -4.6), lid(.9, -5)]; P = A(plate, float); K.loft('Stern', UNDER, P, gen(P.reshape(-1, 3), .7), edge=40, both=False, ends=False, away=(0, -11 * S, -3 * S))
    q = P[0]; K.add('Stern', UNDER, q, [(0, i, i + 1) for i in range(1, len(q) - 1)], gen(q, .7), both=False, out=(0, 0, -900))   # its top, seen behind the wing
    from shapely.geometry import Polygon; from shapely import constrained_delaunay_triangles
    grates = [rounded(a * S, b * S, .12 * S * min(1, b * 2)) + (x * S, y * S) for x, y, a, b in GRATES]; t_ = np.linspace(0, TAU, 33)[:-1]; ring2 = lambda r: np.column_stack([S * r * np.cos(t_), S * (-8 + r * np.sin(t_))]); face = Polygon(P[-1][:, :2], grates + [ring2(1.35)])
    T = A([A(g.exterior.coords)[:3] for g in constrained_delaunay_triangles(face).geoms]); q = np.column_stack([T.reshape(-1, 2), np.full(len(T) * 3, zb)]); K.add('Stern', UNDER, q, np.arange(len(q)).reshape(-1, 3), gen(q, .7), both=False, out=(0, 0, 900))
    for (x, y, a, b), h in zip(GRATES, grates): recess('Stern', h, zb, .9 if b > .5 else .6, 5 if b > .5 else 0, grow=.14 if b > .5 else .07)
    recess('Stern', ring2(1.35), zb, .7); K.loft('Stern', UNDER, [np.column_stack([ring2(r), np.full(32, zb + dz)]) for r, dz in ((1.16, .6), (1.16, .08), (1.1, .0), (.5, -.02), (.02, -.02))], gen(np.concatenate([np.column_stack([ring2(r), np.zeros(32)]) for r in (1.16, 1.16, 1.1, .5, .02)]), .7), ends=False, both=False, edge=40, away=(0, -8 * S, zb + 3))   # the round hatch, flush in its gap
    for t in np.arange(8) * TAU / 8: K.box('Stern', DARK, (S * .95 * np.cos(t), S * (-8 + .95 * np.sin(t)), zb - .02), (.22, .22, .06))
    K.box('Stern', DARK, (0, -14.9 * S, zb - .01), (18 * S, .16, .05))   # the hinge line across it
    under = lambda P: sh.z(P[:, 0], P[:, 1], False)
    for x, y, a, b in INTAKES: q = A([(-1, -1), (1, -1), (1, 1), (-1, 1)]) * (a * S / 2, b * S / 2); q = np.concatenate([q[i] + (q[(i + 1) % 4] - q[i]) * np.linspace(0, 1, 6)[:-1, None] for i in range(4)]) + (x * S, y * S); recess('Middle', q, under, 2.2 if a > 2 else 1.1, 6 if a > 2 else 3, both=True, grow=.3 if a > 2 else .18)
    # ---- twelve launchers on her back (only looks): long and narrow, open in front, a grille on top
    for x, y in LAUNCHERS:
        X_, Y_ = x * S, y * S; h = lambda a, b: float(sh.z(X_ + a, Y_ + b, True)); gx, gy = (h(1, 0) - h(-1, 0)) / 2, (h(0, 2) - h(0, -2)) / 4; ax = A((1, 0, gx)); ax /= np.linalg.norm(ax); ay = A((0, 1, gy)); ay /= np.linalg.norm(ay); az = np.cross(ax, ay); o = A((X_, Y_, h(0, 0)))
        spot = lambda Q: o + np.array(Q, float) @ A([ax, ay, az]); sec = lambda k: wing(X_) + ('' if X_ / S < BORD[0] else side(k))
        foot = lambda Q, k=1.: (lambda P: np.column_stack([P[:, :2], up(P[:, 0], P[:, 1]) + k]))(spot(Q))   # points on the hull itself
        def row(w, y_, h_, skirt=.55):
            s_ = spot([(w, y_, h_ * .55), (w * .96, y_, h_ * .82), (w * .8, y_, h_)]); f = foot([(w + skirt, y_, 0), (w + skirt * .45, y_, 0), (w + .05, y_, 0)], -.02); f[1, 2] += .1 * h_; f[2, 2] += .3 * h_; l = lambda P: o + ((P - o) @ A([ax, ay, az]).T * (-1, 1, 1)) @ A([ax, ay, az])
            g = foot([(-w - skirt, y_, 0), (-w - skirt * .45, y_, 0), (-w - .05, y_, 0)], -.02); g[1, 2] += .1 * h_; g[2, 2] += .3 * h_; return np.concatenate([f, s_, l(s_)[::-1], g[::-1]])
        body = A([row(.12, -6.4, .06, .3), row(.35, -5.6, .55), row(.75, -4.6, 1.05), row(1.0, -2.2, 1.45), row(1.45, -.2, 1.7), row(1.62, 1.2, 1.82), row(1.65, 3.9, 1.8), row(1.6, 4.35, 1.74)]); Q = body.reshape(-1, 3); K.loft(sec, TOP, body, place(Q[:, 0], Q[:, 1], sh), edge=42, ends=False, closed=False, see=o + (0, 0, 60))
        m_ = lambda g, y_, d=0.: spot([(a * (1.6 - g), y_, max(.02, b * (1.74 - g)) + (.12 * (b == 0)) + d * (b > 0)) for a, b in ((1, 0), (1, .55), (.96, .82), (.8, 1), (-.8, 1), (-.96, .82), (-1, .55), (-1, 0))]); front = spot([(0, 30, 1)])[0]
        K.loft(sec, TOP, [m_(0, 4.35), m_(.1, 4.46), m_(.26, 4.4)], ends=False, edge=60, see=front); K.loft(sec, CELL_, [m_(.26, 4.4), m_(.42, 1.9)], ends=False, edge=30, see=front); q = m_(.42, 1.9); K.add(sec, DARK, q, [(0, i, i + 1) for i in range(1, 7)], out=q.mean(0) - ay * 9)
        for z_ in (.55, 1.0): K.box(sec, PALE, spot([(0, 4.1, z_)])[0], (2.4, .5, .07), A([ax, ay, az]), both=True)
        K.box(sec, TOP, spot([(0, 1.6, 1.83)])[0], (1.9, 2.1, .12), A([ax, ay, az]), both=True, taper=.9); K.box(sec, DARK, spot([(0, 1.6, 1.87)])[0], (1.45, 1.6, .09), A([ax, ay, az]), both=True)
        for q in np.linspace(-.6, .6, 6): K.box(sec, PALE, spot([(0, 1.6 + q, 1.91)])[0], (1.45, .1, .1), A([ax, ay, az]), both=True)
        for q in range(4): K.box(sec, DARK, spot([(-1.8 + 1.2 * q, 7.2, .01)])[0], (.16, .55, .06), A([ax, ay, az]), both=True)
    # ---- the pulse lasers: a white ball in a notch of a deep keel, which runs out to the front and back in a low rib; where they are goes to pulse.txt
    for x, top in BALLS:
        X_ = x * S; d = 1 if top else -1; le, te = float(sh.le(X_)), float(sh.te(X_)); sec = lambda k: wing(X_ - .01) + side(k); y0 = le - .3943 * (le - te); h = lambda a, y: float(sh.z(X_ + a, y, top)); far = lambda e: (X_ + 300 * e, y0, h(0, y0) + d * 90)
        def ring(y, e):   # one side of its section, from the wing down: where, and where in its picture
            f = np.interp(y0 - y, KEEL['ends'], [0, 1, 1, 0]); w, t = (KEEL['rib'] * (1 - f) + KEEL['full'] * f).T; cut = np.interp(abs(y - y0), *NOTCH_) * (f == 1); g = np.r_[0, np.cumsum(np.hypot(np.diff(w), np.diff(t)))]
            t1 = t[2] - cut; w1, g1 = np.interp(t1, t, w), np.interp(t1, t, g); mid = h(0, y); P = A([(X_ + e * (w[0] + .1), y, h(e * (w[0] + .1), y) - d * .4), (X_ + e * w[1], y, mid + d * t[1]), (X_ + e * w1, y, mid + d * t1)]); return P, e * (g[2] + w[2] - A([0, g[1], g1]))
        a_, b_, c_, d_ = (y0 - q for q in KEEL['ends']); cuts = [y0 + e * q for q in NOTCH_[0] for e in (1, -1)]; u0 = y0 - KEEL['ends'][0] + 1
        for ys, v0 in ((np.linspace(le - .4, a_, 9), 25.), (np.unique(np.r_[a_, b_, c_, d_, np.linspace(b_, c_, 19), cuts])[::-1], 6.), (np.linspace(d_, te + 5, 7), 25.)):
            R_ = {e: [ring(y, e) for y in ys] for e in (1, -1)}; pic = lambda y, v: mount(np.full(np.shape(v), (u0 if v0 < 20 else ys[0]) - y), v0 + v)
            for e in (1, -1): K.loft(sec, MOUNT, [q for q, _ in R_[e]], [pic(y, v) for y, (_, v) in zip(ys, R_[e])], edge=12, ends=False, closed=False, see=far(e))
            for i in range(len(ys) - 1):   # the underside, and the roof and ends of the notch
                inside = v0 < 20 and abs(ys[i:i + 2].mean() - y0) < NOTCH_[0][-1]; K.loft(sec, CELL_ if inside else MOUNT, [[R_[-1][k][0][2], R_[1][k][0][2]] for k in (i, i + 1)], None if inside else [pic(ys[k], A([R_[-1][k][1][2], R_[1][k][1][2]])) for k in (i, i + 1)], edge=12, ends=False, closed=False, see=(X_, ys[i:i + 2].mean(), h(0, y0) + d * 90))
            if v0 > 20: k = 0 if ys[0] > y0 else -1; q = np.concatenate([R_[1][k][0], R_[-1][k][0][::-1]]); K.add(sec, MOUNT, q, [(0, i, i + 1) for i in range(1, 5)], pic(ys[k], np.r_[R_[1][k][1], R_[-1][k][1][::-1]]), out=q.mean(0) - (0, 9 if k == 0 else -9, 0))
        deep = KEEL['full'][2, 1]; roof = h(0, y0) + d * (deep - NOTCH_[1][0]); R = BALL; c = A((X_, y0, h(0, y0) + d * (deep + 1.5))); t_ = np.linspace(0, TAU, 41)
        turned = lambda prof: [np.column_stack([c[0] + r * np.cos(t_), c[1] + r * np.sin(t_), np.full(41, c[2] + d * z)]) for r, z in prof]
        def lathe(paint, prof, pic=None, edge=30, see=None, mid=0.): K.loft(sec, paint, turned(prof), pic, edge=edge, ends=False, closed=False, **(dict(away=c + (0, 0, d * mid)) if see is None else dict(see=see)))
        below = c + (0, 0, d * 400); q = np.linspace(np.arcsin(.66), np.pi - LENS, 19); lathe(MOUNT, [(R * np.sin(a), -R * np.cos(a)) for a in q], [mount(1 + 20 * t_ / TAU, np.full(41, 13 + 10 * a / np.pi)) for a in q], 60)
        low = R * np.cos(LENS); r = R * np.sin(LENS); lathe(PALE, [(r, low), (r - .05, low + .03), (r - .13, low + .03)], see=below); lathe(DARK, [(r - .13, low + .03), (r - .17, low - .2)], see=c + (0, 0, d * low)); lathe(GLASS, [((r - .17) * np.cos(a), low - .2 + .12 * np.sin(a)) for a in np.linspace(0, 1.5, 6)], edge=60, see=below)
        lathe(WHITEBAR, [(1.12, -1.2), (1.12, -1.72)], mid=-1.46); lathe(WHITEBAR, [(1.12, -1.72), (1.3, -1.78), (1.3, -2.0), (1.24, -2.06)], mid=-1.9); lathe(DARK, [(1.24, -2.06), (1.4, -2.1), (1.4, -2.85)], mid=-2.5)   # its collar, a flange, the ring it turns in
        for a in np.arange(16) * TAU / 16: K.box(sec, PALE, c + (1.31 * np.cos(a), 1.31 * np.sin(a), -d * 1.89), (.07, .07, .1), both=True)
        for e in (1, -1):
            for s_ in (1, -1): K.box(sec, DARK, (X_ + e * .75, y0 + s_ * 1.62, roof + d * .12), (.34, .5, .6), both=True)   # the drives that turn it
            K.box(sec, PALE, (X_ + e * .3, y0 + e * 2.15, roof + d * .5), (.12, .9, .12), both=True)
        for k in (1, -1): sh.pulses.append((sec(k), k * c[0], c[1], c[2], top))
    # ---- lamps: wing tips, tail, and a row along the wing
    tipx = half - .4; ty = float(sh.y(tipx, .3)); tz = float(sh.z(tipx, ty, True))
    def lamp(sec, paint, at, r, both=False):
        t_ = np.linspace(0, TAU, 9)[:-1]; K.loft(sec, paint, [np.column_stack([at[0] + r * np.cos(t_) * np.cos(a), at[1] + r * 1.6 * np.sin(t_) * np.cos(a), np.full(8, at[2] + r * .7 * np.sin(a))]) for a in np.linspace(-1.45, 1.45, 6)], both=both, edge=60)
    lamp('Outer starboard', GREEN, (tipx, ty, tz), 1.1); lamp('Outer port', RED, (-tipx, ty, tz), 1.1); lamp('Stern', WHITE, (0, -20.3 * S, -2 * S), 1.)
    for x in BORD[1:]: lamp(lambda k: wing(x * S + 1) + side(k), WHITE, (x * S, float(sh.te(x * S)) + 3, float(up(x * S, sh.te(x * S) + 3)) + .2), .6, True)
    for sec, p, at, r in lamps: lamp(sec, p, at, r, True)
    return K.parts
ST_ = []

def blades(r, spin, turn, h):   # h: radius of their housing, as a share of r; four swept blades with yellow tips, and the collars they stand in; round the y axis
    k = Kit(); i0 = h - .05; q = np.linspace(i0, 1, 20); ang = np.radians(np.interp(q, [i0, .5, 1], [54, 40, 27])); ch = r * np.interp(q, [i0, .3, .55, .8, .93, 1], [.1, .17, .215, .18, .125, .05]); sw = r * (.045 * np.sin(np.clip((q - i0) / .5, 0, 1) * np.pi) - .26 * np.clip((q - .4) / .6, 0, 1) ** 1.8); th = np.interp(q, [i0, .4, 1], [.3, .1, .05])
    c = A([(-.5, 0), (-.3, .5), (0, .6), (.3, .35), (.5, 0), (.3, -.35), (0, -.6), (-.3, -.5)]); sec = ''
    R = A([[(spin * (s + w * a * np.cos(g) * 1 - w * d * b * np.sin(g)), w * a * np.sin(g) + w * d * b * np.cos(g), p * r) for a, b in c] for p, w, g, s, d in zip(q, ch, ang, sw, th)])
    for i in range(4):
        a = turn + TAU * i / 4; M = A([(np.cos(a), 0, np.sin(a)), (0, 1, 0), (-np.sin(a), 0, np.cos(a))])
        for paint, o in ((BLADE, slice(0, 18)), (YELLOW, slice(17, 20))): k.loft(sec, paint, R[o] @ M.T, both=False, edge=50)
        t = np.linspace(0, TAU, 13)[:-1]; k.loft(sec, PALE, [np.column_stack([v * r * .055 * np.cos(t), v * r * .055 * np.sin(t), np.full(12, p * r)]) @ M.T for p, v in ((h - .085, 1.25), (h - .01, 1.2), (h + .006, .95))], both=False, edge=30)
    return k.parts
