# Reads model.bin the way Model.cs does: the collision shapes of each section, as Ship.cs places them. Metres, y = 0 at the waterline, bow along +z, starboard +x.
import gzip, os, struct
import numpy as np, trimesh
from scipy.spatial.transform import Rotation
# How far each elevon and rudder is turned, degrees, trailing edge up (a rudder's: to port) positive. TURN=20 all alike, TURN=alt20 each against its neighbour, TURN=wave12 a wave along the wing.
def turned(name, i, T=os.environ.get('TURN', '0')):
    if T[0] == 't': k = np.random.default_rng(i); return 9 + 6.5 * np.sin(float(T[1:]) * 6.283 / 3.6 + k.uniform(0, 6.28))   # TURN=t1.5: the slow wave of src/Surfaces.cs after 1.5 s, all at one pace so that a film of it joins up
    i = i // 2; a = float(T.lstrip('altwve')); return a * (-1) ** i if T[0] == 'a' else a * np.sin(i * 1.1) if T[0] == 'w' else a
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
def read(file):
    b = gzip.open(f'{here}/art/{file}').read(); p = [0]
    def I(): p[0] += 4; return struct.unpack_from('<i', b, p[0] - 4)[0]
    def T(): n = I(); p[0] += n; return b[p[0] - n:p[0]].decode()
    def F(n): p[0] += 4 * n; return np.frombuffer(b, '<f4', n, p[0] - 4 * n).astype(float)
    mats = [(T(), T(), F(4), F(2)) for _ in range(I())]; nodes = []
    for _ in range(I()):
        n, section = T(), T(); par = I(); pos = F(3); rot = F(4); subs = []
        for _ in range(I()): m, v, i = I(), I(), I(); V = F(3 * v).reshape(-1, 3); N = F(3 * v).reshape(-1, 3); U = F(2 * v).reshape(-1, 2); t = np.frombuffer(b, '<i4', i, p[0]).reshape(-1, 3); p[0] += 4 * i; subs.append((mats[m][0], V, N, U, t))
        nodes.append(dict(name=n, section=section, parent=par, pos=pos, rot=rot, subs=subs))
    assert p[0] == len(b)
    for i, n in enumerate(n for n in nodes if n['name'].startswith(('Elevon', 'Rudder'))): n['hinge'] = Rotation.from_quat(n['rot']); R = n['hinge'] * Rotation.from_euler('x', turned(n['name'], i), degrees=True); n['subs'] = [(m, R.apply(V), R.apply(N), U, t) for m, V, N, U, t in n['subs']]
    return mats, nodes
# The outer wings bent as src/Flex.cs does it, BEND=6 m up at the tips: V where it stands in the ship.
def bent(n, V, b=float(os.environ.get('BEND', '0'))):
    if not b or not ('Outer' in n['section'] or n['section'] in ('Engine 7', 'Engine 8')): return V
    R, T = 338., 549.; s = np.sign(n['pos'][0] or V[:, 0].mean()); high = lambda x: np.interp(x, [R, 479, T], [32, 57, 103]); x = np.abs(V[:, 0])
    def at(o): e = np.clip((o - R) / (T - R), 0, 1); a = np.arctan(2 * b * e / (T - R)); dx, dy = x - o, V[:, 1] - high(o); return np.column_stack([s * (o + dx * np.cos(a) - dy * np.sin(a)), high(o) + b * e * e + dx * np.sin(a) + dy * np.cos(a), V[:, 2]])
    if not n['name'].startswith('Hull Outer'): return at(float(479.1 if n['name'].startswith('Hull Engine') else abs(n['pos'][0])))
    t = np.clip((x - R) / (T - R), 0, 1) * 12; f = np.minimum(t.astype(int), 11); w = (t - f)[:, None]; P = np.array([at(R + (T - R) * i / 12) for i in range(13)]); i = np.arange(len(V)); return P[f, i] * (1 - w) + P[f + 1, i] * w
def solids():
    out = {}
    for n in read('model.bin')[1]:
        if n['name'].startswith('COL_'): out.setdefault(n['section'], []).append((n['name'], trimesh.Trimesh(np.concatenate([s[1] for s in n['subs']]) + n['pos'], np.concatenate([s[4] + sum(len(q[1]) for q in n['subs'][:k]) for k, s in enumerate(n['subs'])])).convex_hull))
    return out
if __name__ == '__main__':
    total = 0; mom = 0
    for k, S in sorted(solids().items()):
        vol = 0; c = np.zeros(3)
        for n, m in S:
            if m.bounds[0][1] < 0:
                w = m.slice_plane([0, 0, 0], [0, -1, 0], cap=True) if m.bounds[1][1] > 0 else m
                vol += w.volume; c += w.center_mass * w.volume
        b = np.array([m.bounds for _, m in S]); total += vol; mom += c
        print(f'{k:20s} under water {vol:7.0f} m3 at', (c / vol).round(1) if vol else '', '| all', b[:, 0].min(0).round(1), b[:, 1].max(0).round(1), '| first', S[0][0], len(S))
    print(total, mom / total)
