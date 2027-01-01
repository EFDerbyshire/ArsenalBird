"""The icons (span 1097.28 m, see Ship.Span): her outline from straight above, nose up, white, and that under a round shield. python3 art/icon.py"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw
here = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, here + '/../check')
from modelfile import read
SIZE, FINE = 256, 8; white = Image.new('L', (SIZE,) * 2, 255)
def outline(k, up=0):
    im = Image.new('L', (SIZE * FINE,) * 2, 0); d = ImageDraw.Draw(im)
    for n in read('model.bin')[1]:
        if not n['name'].startswith(('Hull ', 'Propeller ')): continue
        for s in n['subs']:
            P = np.c_[SIZE / 2 + (s[1] + n['pos'])[:, 0] * k, SIZE / 2 - up - (s[1] + n['pos'])[:, 2] * k] * FINE
            for t in s[4]: d.polygon([tuple(P[i]) for i in t], fill=255)
    return im, d
def save(im, name): im = im.resize((SIZE,) * 2, Image.LANCZOS); Image.merge('RGBA', (white, white, white, im)).save(f'{here}/{name}.png'); print(name, im.getbbox())
save(outline(250 / 1097.28)[0], 'map-icon')
im, d = outline(170 / 1097.28); d.ellipse([14 * FINE, 14 * FINE, 242 * FINE, 242 * FINE], outline=255, width=14 * FINE); save(im, 'shield-icon')
