# Every section and shape the code asks for by name exists, and no shape is left without a home.  python3 check/names.py
import os, re, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from modelfile import read, here
N = {n['name']: n for n in read('model.bin')[1]}; src = ''.join(open(f'{here}/src/{f}').read() for f in ('Ship.cs', 'Carrier.cs'))
sections = {n['section'] for n in N.values()}; hull = {l.split(';')[0]: l.strip().split(';')[1:] for l in open(here + '/art/hull.txt') if l[0] != '#'}
assert set(hull) == sections, set(hull) ^ sections; assert abs(sum(float(v[3]) for v in hull.values()) - 1) < .001
for k, v in hull.items(): assert N[v[4]]['section'] == k, k
for x in re.findall(r'parts\["([^"]+)"\]', src): assert x in sections, x
for x in re.findall(r'model\.Find\("([^"]+)"\)', src): assert x in N, x
wings = re.findall(r'"([^"]+)"', re.search(r'Wings = \{ ([^}]+)', src)[1]); groups = re.findall(r'"([^"]+)"', re.search(r'Launchers = \{ ([^}]+)', src)[1]); assert set(wings) | set(groups) <= sections
B = [l.strip().split(';') for l in open(here + '/art/bays.txt') if l[0] != '#']; assert len(B) == 80
for i, b in enumerate(B):
    assert int(b[0]) == i + 1 and b[1] == groups[i // 20]
E = [k for k in sections if k.startswith('Engine')]; P = [n for n in N if n.startswith('Propeller')]; assert len(E) == 8
for e in E: assert sum(abs(N[p]['pos'][0] - float(hull[e][0])) < 5 for p in P) == 2, e
print('ok', len(N), 'shapes,', len(sections), 'sections,', len(B), 'bays,', len(P), 'propellers')
