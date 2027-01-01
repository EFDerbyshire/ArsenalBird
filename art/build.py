"""Makes the grey flying wing: model.bin, hull.txt, bays.txt.  python3 art/build.py
Drawn in metres: x to starboard, y forward, z up, 0 = the wing's middle plane. Written in Unity's directions: starboard +x, up +y, forward +z.
Drawn 600 m across and made as big as Span in src/Ship.cs says; the bays and what is in them fit the drones and keep their size. Another size: change Span, run this, build."""
import gzip, os, re, struct
import numpy as np, trimesh
import sys; import skin
here = os.path.dirname(os.path.abspath(__file__))
S = float(re.search(r'const float Span = ([\d.]+)f', open(here + '/../src/Ship.cs').read())[1]) / 600
#      x, leading edge, trailing edge, thickness, height
# the same scale holds for the engines, the disc, the flaps and where the cells lie
ST = [(0,69,-15,19,0),(18,60,-15,18.5,.2),(41,53.3,-16.5,15.5,1.2),(106,34.7,-27.5,12.6,7.5),(185,12.2,-37.5,10.4,16.5),(258,-8.7,-43.6,8,30),(264,-10.6,-44,7.2,32),(270,-15.8,-44.4,6.2,36.2),(300,-42,-48,1.5,60)]
ENG = [(27,15.2,9.3,22,49.6),(106,9.2,5.5,10,34),(185,9.2,6,10,27),(262,9.2,7,10,18)]   # x, size, height of its shaft over the wing's middle there, propeller radius, how far its nose reaches ahead of the trailing edge
BORD = skin.BORD   # where the middle and the wings' stretches meet
SETS = [69,144]; ROW = 10 if S > 1.5 else 5; PER = 2 * ROW; ROOM = (8.0, 10.6, 4.4)   # bays in a row, in a group; room of one: across, along, up
PITCH, GAP, APART = 9.1 / S, 3. / S, 15.6 / S   # from cell to cell; between the two fives of a row; from row to row: they lie in each other like a honeycomb
CAV = [c / S for c in ROOM]
GREY, DARK, PALE, GLASS = range(4)
X = [s[0] for s in ST]; at = lambda x, i: float(np.interp(abs(x), X, [s[i] for s in ST]))
PROF = [(0,.0,.0),(.03,.17,-.13),(.1,.34,-.25),(.25,.5,-.36),(.4,.52,-.4),(.6,.42,-.34),(.8,.22,-.2),(1,.02,-.02)]   # along the chord; top and bottom, in thicknesses
lie = lambda u, i: float(np.interp(u, [p[0] for p in PROF], [p[i] for p in PROF]))
def ring(x, u0=0, u1=1):   # the wing's outline at x, or the part of it between two shares of the chord
    a, b, t, h = (at(x, i) for i in (1, 2, 3, 4)); return [(x, a + (b - a) * u, h + t * z) for u in sorted({u0, u1} | {p[0] for p in PROF if u0 < p[0] < u1}) for z in (lie(u, 1), lie(u, 2))]
hull3 = lambda p: trimesh.convex.convex_hull(np.array(p, float))
box = lambda x0, x1, y0, y1, z0, z1: hull3([(x, y, z) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)])
def cut(m, axis, v, keep):   # keep: 1 what is above v
    n = [0, 0, 0]; n[axis] = keep; o = [0, 0, 0]; o[axis] = v; return m.slice_plane(o, n).convex_hull
solids, bays, simple = [], [], []   # simple: what bullets hit, without the bays
def add(sec, m, paint=GREY): solids.append((sec, m, paint))
name = lambda i, k: ('Inner', 'Mid', 'Outer')[i] + (' starboard' if k > 0 else ' port')
# ---- middle, in two: the front is the aircraft itself, the rear holds what belongs to the ship's stern
for x0, x1 in ((0, 18), (18, BORD[0])):
    for k in (1, -1):
        m = hull3(ring(k * x0) + ring(k * x1)); add('Middle', cut(m, 1, 10, 1)); add('Stern', cut(m, 1, 10, -1)); simple += solids[-2:]
# ---- the wings: in the inner two stretches two staggered rows of bays, the outer stretch empty, and what lies between the sets
shape = skin.Shape(S, ST, PROF, ENG, []); skin.ST_[:] = ST
def low(x, y): return min(float(shape.z(S * abs(x) + a, S * y + b, False)) for a in (-4.3, 0, 4.3) for b in (-5.3, 0, 5.3)) / S   # the skin's lowest spot over a cell
half = ((ROW + .5) * PITCH + GAP) / 2; FRONT = .27   # share of the chord at which the front row lies
row_u = lambda x, r: FRONT + r * APART / (at(x, 1) - at(x, 2))
for i, c in enumerate(SETS):
    lo, hi = c - half, c + half; before = BORD[0] if i == 0 else SETS[i - 1] + half
    for k in (1, -1):
        sec = name(i, k); room = {}; ends = [before, *[x for x in X if before < x < hi], hi if i == 0 else BORD[2]]
        simple += [(sec, hull3(ring(k * a) + ring(k * b)), GREY) for a, b in zip(ends, ends[1:])]
        for a, b in [(before, lo)] + ([(hi, BORD[2])] if i == 1 else []): add(sec, hull3(ring(k * a) + ring(k * b)))
        for row in (0, 1):
            span = lambda a, b: hull3([p for q in (a, b) for p in ring(k * q, *((0, (row_u(q, 0) + row_u(q, 1)) / 2) if row == 0 else ((row_u(q, 0) + row_u(q, 1)) / 2, 1)))])
            first = lo + row * PITCH / 2
            a, b = (lo, first) if row else (hi - PITCH / 2, hi); add(sec, span(a, b)); add(sec, span(first + ROW // 2 * PITCH, first + ROW // 2 * PITCH + GAP))
            for n in range(ROW):
                a = first + n * PITCH + (GAP if n >= ROW // 2 else 0); x = a + PITCH / 2; m = span(a, a + PITCH); u = row_u(x, row)
                y = at(x, 1) + (at(x, 2) - at(x, 1)) * u; z = low(x, y); y0, y1 = y - CAV[1] / 2, y + CAV[1] / 2
                add(sec, cut(m, 1, y1, 1)); add(sec, cut(m, 1, y0, -1)); mid = cut(cut(m, 1, y1, -1), 1, y0, 1)
                add(sec, cut(mid, 2, z + CAV[2], 1)); w = cut(mid, 2, z + CAV[2], -1)
                for e in (-1, 1): add(sec, cut(w, 0, k * x + e * CAV[0] / 2, e))
                room[2 * n + row] = (sec, k * x, y, z)
        bays += [room[n] for n in range(PER)]   # counted outwards: one of the front row, one of the rear row
for k in (1, -1):
    for a, b in ((BORD[2], 258), (258, 270), (270, 300)): add(name(2, k), hull3(ring(k * a) + ring(k * b))); simple.append(solids[-1])
# ---- cockpit, radar, engines
add('Bridge', hull3([(k * x, y, float(shape.z(x * S, y * S, t)) / S) for k in (1, -1) for x in (0, 3, 6, 9, 12) for y in (46, 52, 57, 61, 64, 67) if y < shape._le(x) for t in (True, False)]))   # the flared nose
disc = lambda r, y0, y1, x, z, n=16: hull3([(x + r * np.cos(t), y, z + r * np.sin(t)) for y in (y0, y1) for t in np.linspace(0, 2 * np.pi, n, endpoint=False)])
add('Upper tower', hull3([(12 * np.cos(t) * f, 38 + 12 * np.sin(t) * f, z) for t in np.linspace(0, 2 * np.pi, 20, endpoint=False) for f, z in ((1, 5), (1, 9.6), (.6, 11))]), DARK)
simple += solids[-2:]; props = []; engines = []; first = len(solids)
for n, (x, r, over, prop, nose) in enumerate(ENG):
    for k in (1, -1):
        sec = f'Engine {n * 2 + (1 if k < 0 else 2)}'; te = at(x, 2); z = at(x, 4) + over; f = r / 8; le = te + nose - 4; end = te - (skin.OUT if n == 0 else 0)
        cir = lambda y, q, dz=0: [(k * x + q * np.cos(t), y, z + dz + q * np.sin(t)) for t in np.linspace(0, 2 * np.pi, 12, endpoint=False)]
        top = lambda y: at(x, 4) + at(x, 3) * .47
        add(sec, hull3(cir(te + 14 * f, 2.6 * f) + cir(end - 4 * f, 2 * f))); add(sec, hull3(cir(end - 7.4 * f, 1.7 * f) + cir(end - 11 * f, .5 * f)))
        if n == 0:   # the fin under the big engine, and the brace from there up to it
            T_, B_, _, E_ = skin.FIN
            for a in (((15.5, B_, 2, 0), (-5, B_, .6, 0), (1.5, E_, .5, 3.2), (-7.2, E_, .4, 3.2)), ((15, 0, 2, 0), (15.5, B_, 2, 0), (-5, B_, .6, 0), (-11.5, T_, .8, 0), (0, T_, 2.5, 0))): add(sec, hull3([(k * (x + d) + w * q, te + y, h) for y, h, w, d in a for q in (1, -1)]))
        add(sec, hull3(cir(te + 14 * f, 2.6 * f) + [(k * x + s * 1.2 * f, le, top(0)) for s in (1, -1)] + [(k * x + s * 2 * f, te + 8 * f, top(0) - 2) for s in (1, -1)]))   # what carries it on the wing
        engines.append((sec, k * x, te + 5 * f, z)); props.append((sec, k * x, end - 6.5 * f, z, prop))
simple += solids[first:]
for i, (sec, m, _) in enumerate(solids + simple): assert m.is_volume and abs(m.volume / m.convex_hull.volume - 1) < 1e-3, (sec, i)
# ---- to her real size
for m in {id(m): m for _, m, _ in solids + simple}.values(): m.apply_scale(S)
bays = [(sec, *(S * v for v in q)) for sec, *q in bays]; props = [(sec, *(S * v for v in q)) for sec, *q in props]; CAV = ROOM; roof = lambda x: S * (at(x / S, 4) + at(x / S, 3) * .5)
# ---- the laser's ball and the shield's rings, both only looks for now
LASER = (0, skin.EYE[0] * S, float(shape.z(0, skin.EYE[0] * S, False)) + 1.7)
def ball(c, r): m = trimesh.creation.icosphere(2, r); m.apply_translation(c); return m
# ---- writing
PAINT = [('Skin top', 'top', [1, 1, 1, 1], [0, 0]), ('Skin under', 'under', [1, 1, 1, 1], [0, 0]), ('Dark grey', '', [.045, .049, .053, 1], [.2, .35]), ('Blade', '', [.012, .012, .013, 1], [0, .45]), ('Tip yellow', '', [.62, .36, .03, 1], [0, .4]), ('Pale metal', '', [.3, .31, .32, 1], [.3, .4]), ('Rack white', '', [.5, .5, .49, 1], [0, .4]),
    ('Cell grey', '', [.1, .105, .11, 1], [.3, .4]), ('Bay light', 'glow', [1, .62, .3, 1], [0, 0]), ('Lamp red', 'glow', [1, .03, .015, 1], [0, 0]), ('Lamp green', 'glow', [.03, 1, .15, 1], [0, 0]), ('Lamp white', 'glow', [1, .93, .8, 1], [0, 0]),
    ('Laser mount', 'mount', [1, 1, 1, 1], [0, 0]), ('Lens', '', [.012, .016, .035, 1], [.1, .92])]   # second: its pictures (paint.py), or a lamp
NUM = {q[0]: i for i, q in enumerate(PAINT)}
turn = lambda Q: np.stack([Q[..., 0], Q[..., 2], Q[..., 1]], -1); nodes = []
def flat(paint, m): T = m.triangles.astype(float); return paint, T, np.repeat(m.face_normals.astype(float)[:, None], 3, 1), np.zeros((len(T), 3, 2))
def node(nm, section, parts, pivot=(0, 0, 0), axes=None):   # parts: (paint, triangles, normals, uv)
    subs = {}; out = []
    for paint, T, N, U in parts: subs.setdefault(paint, []).append((T, N, U))
    for paint, q in subs.items():
        T, N, U = (np.concatenate(c) for c in zip(*q)); T, N = turn(T - np.array(pivot, float))[:, ::-1], turn(N)[:, ::-1]; U = U[:, ::-1]
        if axes is not None: T, N = T @ axes, N @ axes   # as seen along its own hinge
        c = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); l = np.linalg.norm(c, axis=1) > 1e-9; T, N, U, c = T[l], N[l], U[l], c[l]
        V, i = np.unique(np.concatenate([np.round(T, 3), np.round(N, 2), np.round(U, 5)], -1).reshape(-1, 8), axis=0, return_inverse=True); i = i.reshape(-1, 3); i = i[(i != np.roll(i, 1, 1)).all(1)]; out.append((NUM[paint], V[:, :3], V[:, 3:6], V[:, 6:], i))
    nodes.append((nm, section, turn(np.array(pivot, float)), [0, 0, 0, 1] if axes is None else Rotation.from_matrix(axes).as_quat(), out))
shape.bays = bays; parts = skin.build(shape); D, P_ = skin.DARK, skin.PALE
from scipy.spatial.transform import Rotation
moving = [q for q in parts if '|' in q[0]]; parts = [q for q in parts if '|' not in q[0]]
for sec in dict.fromkeys(q[0] for q in moving):   # what turns: x along its hinge to starboard (a rudder's: up), z to the front
    nm, home = sec.split('|'); k = -1 if 'port' in nm else 1; ends = [np.array(e, float) * (k, 1, 1) for e in shape.hinges[nm.replace('starboard ', '').replace('port ', '') if nm[0] == 'E' else 'Rudder']]; p0, p1 = turn(np.array(ends if k > 0 or nm[0] == 'R' else ends[::-1]))
    right = (p1 - p0) / np.linalg.norm(p1 - p0); ahead = np.array((0, 0, 1.)) - right * right[2]; ahead /= np.linalg.norm(ahead); node(nm, home, [q[1:] for q in moving if q[0] == sec], (ends[0] + ends[1]) / 2, np.column_stack([right, np.cross(ahead, right), ahead]))
for sec in dict.fromkeys(q[0] for q in solids): node(f'Hull {sec}', sec, [q[1:] for q in parts if q[0] == sec])
assert {q[0] for q in parts} <= {q[0] for q in solids}, {q[0] for q in parts} - {q[0] for q in solids}
for i, (sec, m, _) in enumerate(simple): node(f'COL_{i} {sec}', sec, [flat(D, m)])
def rings(c, rows, n=24): t = np.linspace(0, 2 * np.pi, n, endpoint=False); return [np.column_stack([c[0] + r * np.cos(t), c[1] + r * np.sin(t), np.full(n, c[2] + h)]) for r, h in rows]
L = skin.Kit(); L.loft('', P_, rings(LASER, [(1.5 * np.cos(a), 1.5 * np.sin(a)) for a in np.linspace(-.75, 1.5, 12)], 24), both=False, edge=50); L.loft('', 'Blade', rings(LASER, [(1.12, -1.0), (1.0, -1.12), (.8, -1.32), (.4, -1.47), (.02, -1.5)], 24), both=False, edge=50)   # a lens in its ball
node('Laser', 'Middle', [q[1:] for q in L.parts], LASER)
for n, (sec, x, y, z, r) in enumerate(props):
    h_ = 2.04 * ENG[n // 2][1] / 8 * S / r   # the housing of its blades is as thick as the nacelle before it
    for c, (dy, s) in enumerate(((r * .1, 1), (-r * .1, -1))):
        P = skin.blades(r, s if x > 0 else -s, c * np.pi / 4, h_); k = skin.Kit(); t = np.linspace(0, 2 * np.pi, 33)[:-1]; k.loft('', D, [np.column_stack([q * r * np.cos(t), np.full(32, h * r), q * r * np.sin(t)]) for q, h in ((h_ - .006, -.092), (h_, -.084), (h_, .084), (h_ - .006, .092))], both=False, edge=20)
        at_ = np.array((x, y + dy, z)); node(f'Propeller {n + 1}{"AB"[c]}', sec, [(p, T + at_, N, U) for _, p, T, N, U in P + k.parts], at_)
b = bytearray(); I = lambda x: b.extend(struct.pack('<i', x)); W = lambda a: b.extend(np.asarray(a, '<f4').tobytes())
def Tx(x): x = x.encode(); I(len(x)); b.extend(x)
I(len(PAINT))
for n, kind, c, ms in PAINT: Tx(n); Tx(kind); W(c); W(ms)
I(len(nodes))
for n, sec, pos, rot, subs in nodes:
    Tx(n); Tx(sec); I(-1); W(pos); W(rot); I(len(subs))
    for p, V, N, U, q in subs: I(p); I(len(V)); I(q.size); W(V); W(N); W(U); b.extend(q.astype('<i4').tobytes())
open(f'{here}/model.bin', 'wb').write(gzip.compress(bytes(b), 9, mtime=0))
with open(here + '/hull.txt', 'w') as f:
    print("# made by build.py: section; its middle, starboard, up, forward (m); share of the weight; its first collision shape", file=f); tot = sum(m.volume for _, m, _ in solids)
    for sec in dict.fromkeys(q[0] for q in solids):
        q = [m for s, m, _ in solids if s == sec]; v = sum(m.volume for m in q); c = sum(m.volume * m.center_mass for m in q) / v; first = next(i for i, s in enumerate(simple) if s[0] == sec); print(f'{sec};{c[0]:.2f};{c[2]:.2f};{c[1]:.2f};{v / tot:.4f};COL_{first} {sec}', file=f)
with open(here + '/bays.txt', 'w') as f:
    print("# made by build.py: bay; section; x, y, z of the middle of its opening (m)", file=f)
    for n, (s, x, y, z) in enumerate(bays): print(f'{n + 1};{s};{x:.2f};{z:.2f};{y:.2f}', file=f)
with open(here + '/pulse.txt', 'w') as f:
    print("# made by build.py: small laser; section; x, y, z of its window (m); on her back or belly", file=f)
    for n, (s, x, y, z, top) in enumerate(shape.pulses): print(f"{n + 1};{s};{x:.2f};{z:.2f};{y:.2f};{'back' if top else 'belly'}", file=f)
import pickle; pickle.dump(dict(S=S, ST=ST, PROF=PROF, ENG=ENG, bays=bays), open(here + '/shape.pkl', 'wb'))
print(len(nodes), 'objects,', len(solids), 'solids,', len(simple), 'collision shapes,', len(bays), 'bays,', sum(len(q) for n in nodes if not n[0].startswith('COL_') for *_, q in n[4]), 'triangles,', len(b) // 1024, 'kB; roof over the bays at least', round(min(roof(x) - z - CAV[2] for _, x, y, z in bays), 2))
