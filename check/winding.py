"""Nothing is inside out: looks at her from all round with rays. The first thing a ray meets must be the painted side of a face; Unity doesn't draw the other side, so one would see through her there.
(Comparing faces with their normals proves nothing: build.py makes the normals from the faces.)   python3 check/winding.py"""
import os, sys, numpy as np, collections
from modelfile import read
import bpy
from mathutils.bvhtree import BVHTree
from mathutils import Vector
V, F, name, n0 = [], [], [], 0
for n in read('model.bin')[1]:
    if n['name'].startswith('COL_'): continue
    for p, v, N, U, t in n['subs']: V.append(v + n['pos']); F.append(t[:, ::-1] + n0); n0 += len(v); name += [f"{n['name'].rstrip('0123456789AB')} / paint {p}"] * len(t)   # turned: this tree wants them anticlockwise
V, F = np.concatenate(V), np.concatenate(F); tree = BVHTree.FromPolygons(V[:, [0, 2, 1]].tolist(), F.tolist()); T = V[F][:, :, [0, 2, 1]]; c = np.cross(T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]); mid = T.mean(1); rng = np.random.default_rng(1)
bad, seen = collections.Counter(), 0; spots = collections.defaultdict(list); area = np.linalg.norm(c, axis=1)
DIRS = [(a, e) for e in (-80, -45, -15, 15, 45, 80) for a in range(0, 360, 45)]; sizes = np.sqrt(area); pick = lambda k: np.concatenate([rng.choice(len(F), k, p=area / area.sum()), rng.choice(len(F), k)])
for a, e in DIRS:
    d = np.array([np.cos(np.radians(e)) * np.sin(np.radians(a)), np.cos(np.radians(e)) * np.cos(np.radians(a)), np.sin(np.radians(e))])
    for i in pick(2500):   # from far away towards some face
        w = rng.dirichlet((1, 1, 1)); at = w @ T[i]; hit, _, f, _ = tree.ray_cast(Vector(at + d * 3000), Vector(-d))
        if f is None: continue
        seen += 1
        if c[f] @ d < -1e-3 * area[f]: bad[name[f]] += 1; spots[name[f]].append((np.round(hit, 1).tolist(), a, e, round(float(area[f]), 2), np.round(c[f] / area[f], 2).tolist()))
print(seen, 'looks,', sum(bad.values()), 'at the back of a face'); [print(f'{n:5} {k}', spots[k][:4]) for k, n in bad.most_common()]
assert sum(bad.values()) < seen * 2.5e-4   # what is left: slits of a few cm along the cells' rims, mostly
