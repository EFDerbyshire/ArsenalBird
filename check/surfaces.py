"""The elevons and rudders at every angle up to full travel, each against its neighbours turned the other way and against all that stands still: nothing may cut into anything.   python3 check/surfaces.py"""
import os, re, sys; import numpy as np; sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from modelfile import read, here, Rotation, bent
import bpy
from mathutils.bvhtree import BVHTree
src = open(here + '/src/Surfaces.cs').read(); MOST = {k: float(re.search(rf'{k} = ([\d.]+)f', src)[1]) for k in ('Elevon', 'Rudder')}
tree = lambda V, F: BVHTree.FromPolygons(V.tolist(), F.tolist())
def mesh(n, a=0):
    o = [0, *np.cumsum([len(s[1]) for s in n['subs']])]; V = np.concatenate([s[1] for s in n['subs']]); F = np.concatenate([s[4] + k for s, k in zip(n['subs'], o)])
    if 'hinge' in n: V = (n['hinge'] * Rotation.from_euler('x', a, degrees=True) * n['hinge'].inv()).apply(V)
    return bent(n, V + n['pos']), F
N = [n for n in read('model.bin')[1] if n['subs'] and not n['name'].startswith('COL_')]; still = [(n['name'], tree(*mesh(n))) for n in N if 'hinge' not in n and 'Propeller' not in n['name']]; move = [n for n in N if 'hinge' in n]; bad = 0
props = [n for n in N if 'Propeller' in n['name']]; near = 1e9
for n in move:
    top = MOST[n['name'].split()[0]]
    for a in np.linspace(-top, top, 9):
        V, F = mesh(n, a); t = tree(V, F); hit = [(k, len(t.overlap(s))) for k, s in still if t.overlap(s)]
        for m in move:
            if m is not n and np.linalg.norm(m['pos'] - n['pos']) < 45:
                for b in (-a, a * .5, 0): hit += [(m['name'], b)] if t.overlap(tree(*mesh(m, b))) else []
        for p in props:   # the whole disc that the blades sweep
            r = np.linalg.norm(np.concatenate([s[1] for s in p['subs']])[:, :2], axis=1).max(); z = np.concatenate([s[1] for s in p['subs']])[:, 2]; W = V - p['pos']; inside = np.linalg.norm(W[:, :2], axis=1) < r + 1
            if inside.any(): near = min(near, (W[inside, 2] - z.max()).min())
        if hit: bad += 1; print(n['name'], round(a, 1), hit[:5])
print(len(move), 'parts,', bad, 'poses that cut into something; least room before the propellers', round(near, 1), 'm'); assert not bad and near > 1
