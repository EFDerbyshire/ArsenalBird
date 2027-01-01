"""Paints her two skins: top-/under- paint.jpg, relief.png, shine.png.  python3 art/build.py; python3 art/paint.py   (about a minute)
Layout: skin.place(). Both halves of the wing share a picture, so nothing in it may be lettered. Colours are sRGB figures."""
import os, pickle, sys
import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter as blur, zoom
here = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, here); import skin
G = pickle.load(open(here + '/shape.pkl', 'rb')); S = G['S']; skin.ST_[:] = G['ST']; sh = skin.Shape(S, G['ST'], G['PROF'], G['ENG'], G['bays'])
N = 4096; D = N / skin.SIDE; cut, low = skin.CUT, skin.LOW; M = 1024
px = lambda m: int(round(m * D))
def coarse():   # for every spot of a small picture: x and distance from the leading edge on the wing, real metres; nan elsewhere
    V, U = np.mgrid[0:M, 0:M] * skin.SIDE / M; far = V >= low - 1; x = np.where(far, U + cut - 2, U - 1); c = np.where(far, V - low, V - 2); ok = far | (U <= cut + 2); return np.where(ok, np.clip(x, 0, 300 * S), np.nan), np.where(ok, c, np.nan)
X, C = coarse(); LEN = sh.edge(np.nan_to_num(X)) - sh.te(np.nan_to_num(X)); Y = sh.edge(np.nan_to_num(X)) - C; U_ = C / LEN
big = lambda a: np.asarray(Image.fromarray(a.astype('f4')).resize((N, N), Image.BICUBIC))
def noise(rng, sy, sx, n=M): a = blur(rng.standard_normal((n, n)), (sy, sx), mode='wrap'); return a / a.std()

def plates(top, rng, tone, seam, rise, shine, pale):
    def line(a, b, c, d, w=1, deep=1.):   # a rectangle's edges: a dark seam with a pale edge inside
        seam[a:a + w, c:d] = np.maximum(seam[a:a + w, c:d], deep); seam[a:b, c:c + w] = np.maximum(seam[a:b, c:c + w], deep); pale[a + w:a + w + 1, c:d] = .8; pale[a:b, c + w:c + w + 1] = .8
    v = 0
    while v < N:
        h = px(rng.choice([6.5, 8, 9.5, 11.5])); u = -rng.integers(0, px(16))
        while u < N:
            w = px(rng.choice([9, 13, 17, 22, 28], p=[.2, .25, .25, .2, .1])); a, b, c, d = v, min(v + h, N), max(u, 0), min(u + w, N); u += w
            if d - c < 2 or b - a < 2: continue
            t = rng.normal(0, 1.5 if top else 2.1); tone[a:b, c:d] = t; rise[a:b, c:d] = rng.normal(0, .25); shine[a:b, c:d] = rng.normal(0, .035); line(a, b, c, d)
            q = rng.random()
            if q < .2 and w > px(8):   # a cluster of small ones in one darker shade
                t2 = t - rng.uniform(2, 4.5); e = px(.9); a2, b2, c2, d2 = a + e, b - e, c + e, c + int(w * rng.uniform(.4, .85)); d2 = min(d2, N - 2)
                if d2 - c2 < 12: continue
                tone[a2:b2, c2:d2] = t2; y = a2
                while y < b2 - 6:
                    k = px(rng.choice([1.5, 2.2, 3])); x = c2
                    while x < d2 - 6: m = px(rng.choice([1.6, 2.5, 4])); yy, xx = min(y + k, b2), min(x + m, d2); line(y, yy, x, xx, 1, .75); rise[y:yy, x:xx] += rng.normal(.15, .25); tone[y:yy, x:xx] = t2 + rng.normal(0, .8); x += m
                    y += k
            elif q < .32: k = (c + d) // 2; seam[a:b, k] = .6
            elif q < .44 and w > px(6):   # a hatch
                hh, ww = px(rng.uniform(1.4, 2.6)), px(rng.uniform(1.4, 3.4)); y, x = a + (h - hh) // 2, c + (w - ww) // 2
                if x > 0 and x + ww < N and y + hh < N: tone[y:y + hh, x:x + ww] = t - rng.choice([2, 7, 12]); line(y, y + hh, x, x + ww, 1, .9); rise[y:y + hh, x:x + ww] += .5
        v += h

def paint(top):
    rng = np.random.default_rng(3 if top else 4); tone, seam, rise, shine, pale = (np.zeros((N, N), 'f4') for _ in range(5)); plates(top, rng, tone, seam, rise, shine, pale)
    # ---- lines that belong to her build
    def along(f, w, deep=1., a=0, b=300 * S):   # a line at distance f(x) from the leading edge
        for x0, x1, off, v0 in ((0, cut, 1, 2), (cut, 300 * S, 2 - cut, low)):
            xs = np.arange(max(a, x0), min(b, x1), .8 / D)
            if not len(xs): continue
            v = ((f(xs) + v0) * D).astype(int); u = np.clip(((xs + off) * D).astype(int), 0, N - 1)
            for k in range(w): seam[np.clip(v + k, 0, N - 1), u] = np.maximum(seam[np.clip(v + k, 0, N - 1), u], deep)
            pale[np.clip(v + w, 0, N - 1), u] = 1; tone[np.clip(v + w // 2, 0, N - 1), u] = 0
    def across(x, w, a=0., b=1.):   # a joint from front to back
        L = float(sh.edge(x) - sh.te(x)); far = x >= cut; u = px(x - cut + 2 if far else x + 1); v0 = low if far else 2; seam[px(v0 + a * L):px(v0 + b * L), u:u + w] = 1.25; pale[px(v0 + a * L):px(v0 + b * L), u + w] = 1
    chord = lambda x: sh.edge(x) - sh.te(x); along(lambda x: np.where(x < 15.5 * S, sh.edge(x) - 60.5 * S, np.where(x < 21 * S, 13, 7.5)), 2, 1.2); along(lambda x: chord(x) * (skin.HINGE - .012), 2, 1.1, 42 * S, 256 * S); along(lambda x: chord(x) * .62, 1, .9, 42 * S, 296 * S)
    for x in (*skin.BORD, 262, 268): across(x * S, 3)
    for x in (27, 72, 144, 222): across(x * S, 2, .05, .8)
    if top: across(16.3 * S, 2, .78, 1); across(17.3 * S, 2, .78, 1); across(17.3 * S, 2, .68, .79)   # between the big engines: one wide panel, a narrow one each side
    smudge = np.zeros((M, M)); grime = np.zeros((M, M)); y_, x_ = np.nan_to_num(Y), np.nan_to_num(X); wing = ~np.isnan(X)
    if top:
        r = np.hypot(x_, y_ - skin.DISC[0] * S); V, U = np.mgrid[0:N, 0:px(64)] / D; yy = sh.edge(np.clip(U - 1, 0, None)) - (V - 2); rr = np.hypot(U - 1, yy - skin.DISC[0] * S); R = skin.DISC[1] * S; o = np.s_[0:N, 0:px(64)]
        disc = rr < R + 2.8; tone[o][disc] = 1.5; seam[o][disc] = 0; pale[o][disc] = 0; rise[o][disc] = 0
        for q, w in ((R * .97, .1), (R * .62, .07), (R * .2, .07), (R + 4.5, .12)): seam[o][np.abs(rr - q) < w] = 1
        a = np.arctan2(yy - skin.DISC[0] * S, U - 1); tone[o][(rr < R * .97) & (rr > R * .62)] += ((np.floor(a[(rr < R * .97) & (rr > R * .62)] / (np.pi / 6)) % 3) - 1) * 2.6
        spoke = (np.abs(((a / (np.pi / 6)) % 1) - .5) * rr * np.pi / 6 > rr * np.pi / 12 - .07) & (rr < R * .97) & (rr > R * .62); seam[o][spoke] = 1; grime += np.exp(-((r - R - 1) / 3.5) ** 2) * 9 * wing
        for ex, rad, _, _, nose in G['ENG']: big_ = ex < 60; f = rad / 8 * S; te = float(sh.te(ex * S)); w = 3.4 * f; grime += np.exp(-((x_ - ex * S) / w) ** 2) * 1 / (1 + np.exp((y_ - te - nose * .55 * S) / 4)) * 15 * wing
    else:
        # soot behind the cells: each leaves its own few smears, some hardly any, some nearly black; no two alike, and none as straight as a ruler
        cells = [(x, y) for _, x, y, z in G['bays'] if x > 0]; r2 = np.random.default_rng(11); wander = noise(r2, 34, 9) * 1.1 + noise(r2, 14, 4) * .35; patch = np.clip(noise(r2, 48, 9) * .42 + noise(r2, 24, 3) * .3 + .85, .2, 1.9)
        heavy = np.clip(noise(r2, 12, 12)[500, [int(x * M / skin.SIDE) for x, _ in cells]] * .55 + r2.normal(.75, .35, len(cells)), .12, 1.7)   # neighbours are alike, more or less
        for (x, y), h in zip(cells, heavy):
            d = y - 6.5 - y_; near = (np.abs(x_ - x) < 16) & (d > -14)
            for _ in range(r2.integers(3, 7)):
                at_, w, far_, deep = x + r2.uniform(-5.4, 5.4), r2.choice([.6, 1., 1.8, 3.2], p=[.3, .3, .25, .15]), 7 * np.exp(r2.uniform(0, 2.2)), h * r2.uniform(.35, 1.25); q = d[near]; e = np.clip(q / far_, 0, None)
                smudge[near] += deep * np.exp(-((x_[near] + wander[near] * np.clip(q / 25, 0, 1.4) - at_) / (w * (1 + .9 * e))) ** 2) * np.where(q > 0, np.exp(-e ** 1.5), np.exp(-(q / 2) ** 2))
            smudge[near] += .55 * h * np.exp(-np.maximum(d[near], 0) / 9) * np.exp(-((x_[near] - x) / 5.5) ** 4) * (d[near] > 0)
        smudge *= patch
        for a_, b_, n_ in skin.ZONES:   # the flaps don't all get the same, and some are newer
            for i in range(n_): f_ = (x_ / S > a_ + (b_ - a_) * i / n_) & (x_ / S <= a_ + (b_ - a_) * (i + 1) / n_); on = np.clip((U_[f_] - skin.HINGE + .008) / .012, 0, 1); smudge[f_] *= 1 + on * (r2.choice([.25, .6, 1, 1.5, 2.2]) - 1); grime[f_] += on * r2.uniform(-3, 7)
        for x, y in cells: smudge += np.exp(-(np.maximum(np.abs(x_ - x) / 6.2, np.abs(y_ - y) / 9.5) ** 5)) * .5
        smudge *= wing; grime += np.clip(noise(r2, 30, 20) * 4 + noise(r2, 12, 5) * 2.5, 0, 14) * wing   # and a general, blotchy dirt
        for b in np.linspace(-8, 32, 7):   # the frames of the pods under the big engines
            for k in range(2): u = np.arange(px(19.5 * S), px(34.5 * S)); v = ((sh.edge(u / D - 1) - (b + k * 1.1) * S + 2 - .018 * ((u / D - 1) - 27 * S) ** 2) * D).astype(int); seam[np.clip(v, 0, N - 1), u] = 1; seam[np.clip(v + 1, 0, N - 1), u] = 1
    # ---- the room beside the wing: engines, fins, small parts
    def rings(u0, v0, L, per, at, w=2):
        for q in at: u = px(u0 + q * L); seam[px(v0):px(v0 + per), u:u + w] = 1.2; pale[px(v0):px(v0 + per), u + w] = 1
    if top:
        rings(170, 3, 60 * S, 52, (.16, .36, .58, .8, .95)); rings(280, 3, 35 * S, 30, (.18, .42, .7, .93))
        for u0, L, per in ((170, 60 * S, 52), (280, 35 * S, 30)): a, b = px(u0 + L * .905), px(u0 + L * .905 + .8); tone[px(3):px(3 + per), a:b] = -999   # a red band: keep clear of the blades
    # ---- colour
    wash = noise(rng, 26, 22) * 1.5 + noise(rng, 7, .7) * 1.0 + noise(rng, 22, .5) * 1.2; red = tone < -900; tone[red] = 0
    edge = np.clip(1 - np.nan_to_num(C, nan=99) / 7, 0, 1) * 4 * wing   # the leading edge is polished by the air
    g = 143 + tone + big(wash + edge - grime) - 24 * seam * (.75 if top else .8) + 6.5 * pale * (1 - np.clip(seam, 0, 1)); dirt = np.clip(big(1 - np.exp(-1.35 * smudge)), 0, 1); dirt = np.clip(dirt * (1 + .16 * noise(rng, 60, 1.4, N) * (not top)), 0, 1)
    g = g * (1 - .8 * dirt); rgb = np.stack([g * 1.0, g * .997, g * .98], -1); rgb += dirt[..., None] * (3, 1.5, 0); rgb[red] = (118, 42, 34)
    rgb += rng.normal(0, 1.0, (N, N, 1)); name = 'top' if top else 'under'
    Image.fromarray(np.clip(rgb, 0, 255).astype('u1')).save(f'{here}/{name}-paint.jpg', quality=88, subsampling=2)
    # ---- relief and shine, half as fine
    h = rise * 1.1 - 2.6 * np.clip(seam, 0, 1.3); h = h.reshape(N // 2, 2, N // 2, 2).mean((1, 3)); h = blur(h, .55); gy, gx = np.gradient(h); n = np.stack([-gx * .28, gy * .28, np.ones_like(h)], -1); n /= np.linalg.norm(n, axis=-1, keepdims=True)
    Image.fromarray(np.round(127.5 + 127.5 * n).astype('u1')).save(f'{here}/{name}-relief.png', optimize=True)
    m = (.44 + shine + .06 * big(np.clip(edge / 4, 0, 1)) - .1 * np.clip(seam, 0, 1) - .28 * dirt)[::2, ::2]; m = np.round(np.clip(m, 0, 1) * 40) / 40 * 255; Image.fromarray(np.stack([0 * m, 0 * m + 255, 0 * m, m], -1).astype('u1')).save(f'{here}/{name}-shine.png', optimize=True)
paint(True); paint(False)
