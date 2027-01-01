"""Draws the numbers for the drones (src/Markings.cs): art/numbers.png, 8 x 10 squares, 1 to 80, white with the shape in the alpha.
python3 art/stencils.py <BarlowSemiCondensed-SemiBold.ttf>   (Google Fonts, OFL; the drone's own stencils are in much the same letters)"""
import os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont
N, K = 256, 4 # a square; drawn that much larger
rng = np.random.default_rng(4)
def noise(n): return np.asarray(Image.fromarray((rng.random((n, n)) * 255).astype('uint8')).resize((N, N), Image.BICUBIC), float) / 255
sheet = np.zeros((10 * N, 8 * N))
for i in range(80):
    text = str(i + 1); font = ImageFont.truetype(sys.argv[1], 100); box = font.getbbox('0')
    wide = font.getbbox(text); wide = wide[2] - wide[0]
    font = ImageFont.truetype(sys.argv[1], round(100 * N * K * min(.72 / (box[3] - box[1]), .84 / wide)))
    big = Image.new('L', (N * K, N * K)); draw = ImageDraw.Draw(big); l, t, r, b = font.getbbox(text)
    draw.text(((N * K - l - r) / 2, (N * K - t - b) / 2), text, 255, font)
    im = np.asarray(big.resize((N, N), Image.LANCZOS).filter(ImageFilter.GaussianBlur(.6)), float) / 255
    # Rubbed a little and chipped here and there, like the lettering that is already on it.
    worn = 1 - .12 * noise(9) - .5 * np.clip((noise(80) * .6 + noise(20) * .4 - .79) * 12, 0, 1)
    sheet[i // 8 * N:(i // 8 + 1) * N, i % 8 * N:(i % 8 + 1) * N] = im * worn
out = np.full((10 * N, 8 * N, 4), 255, 'uint8'); out[..., 3] = np.clip(sheet * 255, 0, 255)
Image.fromarray(out).save(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'numbers.png'), optimize=True)
