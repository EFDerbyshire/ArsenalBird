"""How many missiles of a salvo the small lasers of src/Pulse.cs let through.  python3 check/pulse.py"""
import os, re, numpy as np
H = os.path.dirname(os.path.abspath(__file__)) + '/../'; src = open(H + 'src/Pulse.cs').read()
get = lambda n: float(re.search(rf'\b{n} = ([\d.]+)', src)[1]); REACH, RELOAD, STEP, NEED = map(get, ('Reach', 'Reload', 'Step', 'Needed'))
L = [l.strip().split(';') for l in open(H + 'art/pulse.txt') if l[0] != '#']; P = np.array([[float(v) for v in l[2:5]] for l in L]); up = np.array([l[5] == 'back' for l in L])
def through(n, speed, high, side, spread=1500, ends=650):
    """high, side: degrees over her and round from the bow; spread: m from the first to the last; ends: where the shield is"""
    e, s = np.radians([high, side]); d = np.array([np.cos(e) * np.sin(s), np.sin(e), np.cos(e) * np.cos(s)]); far = REACH + np.linspace(0, spread, n); left = np.full(n, NEED); ready = np.zeros(len(P)); t = 0; got = 0
    while True:
        live = left > 0
        if not live.any(): return got
        for i in np.where(live & (far < ends))[0]: got += 1; left[i] = 0
        for i in np.argsort(far):
            if left[i] <= 0 or far[i] > REACH: continue
            a = d * far[i] - P; ok = (ready <= t) & ((a[:, 1] > 0) == up)
            if not ok.any(): continue
            k = np.argmin(np.where(ok, (a ** 2).sum(1), np.inf)); ready[k] = t + RELOAD; left[i] -= 1; break
        t += STEP; far -= speed * STEP
if __name__ == '__main__':
    for what, v in (('bomb or cruise missile, 250 m/s', 250), ('missile, 800 m/s', 800), ('fast missile, 1400 m/s', 1400)):
        for where, high, side in (('above, bow', 15, 0), ('below, side', -15, 90)):
            print(f'{what:34}{where:13}', '  '.join(f'{n}: {through(n, v, high, side)}' for n in (1, 4, 8, 16, 32)))
