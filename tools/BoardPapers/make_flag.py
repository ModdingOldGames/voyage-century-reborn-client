"""Draws our own picture for the 0.70 icon TEXTURES/prop/200213.tga (docs/item-models.md, "Pictures we cover").

Own work, drawn only by this script: a plain sand-coloured flag with a dark blue anchor, filling the picture like the
other flag icons of the series (200201 to 200214). It is no country's flag.

    python make_flag.py ../../Assets/StreamingAssets/OpenVCO/icon-200213.png
"""
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

S, OUT = 512, 32
u = S / 32.0


def anchor():
    m = Image.new('L', (S, S), 0)
    d = ImageDraw.Draw(m)
    box = lambda x0, y0, x1, y1: [x0 * u, y0 * u, x1 * u, y1 * u]
    d.ellipse(box(13.2, 4.6, 18.8, 10.2), fill=255)
    d.ellipse(box(15.0, 6.4, 17.0, 8.4), fill=0)
    d.rectangle(box(14.8, 9.6, 17.2, 26.4), fill=255)
    d.rounded_rectangle(box(10.4, 11.4, 21.6, 13.6), radius=1.0 * u, fill=255)
    d.arc(box(7.0, 9.2, 25.0, 27.4), 22, 158, fill=255, width=round(2.4 * u))
    for s in (-1, 1):
        d.polygon([((16 + s * 10.6) * u, 22.6 * u), ((16 + s * 9.4) * u, 17.0 * u), ((16 + s * 5.4) * u, 21.2 * u)], fill=255)
    return m


y, x = np.mgrid[0:S, 0:S] / S
warp = 0.020 * np.sin(6.3 * x + 0.6)
fold = 0.5 * np.sin(2 * np.pi * (1.55 * x - 0.55 * y + 0.08) + 0.6 * np.sin(5 * y)) + 0.25 * np.sin(2 * np.pi * (3.3 * x + 0.5 * y))
light = 1.0 + 0.13 * fold
cloth = np.array([236, 222, 188.0])
navy = np.array([38, 58, 96.0])
a = np.asarray(anchor().filter(ImageFilter.GaussianBlur(2)), float) / 255
ys = np.clip(((y + warp) * S).astype(int), 0, S - 1)
a = a[ys, (x * S).astype(int)][..., None]
rgb = np.clip((cloth * (1 - a) + navy * a) * light[..., None], 0, 255).astype('uint8')
Image.fromarray(rgb, 'RGB').resize((OUT, OUT), Image.LANCZOS).convert('RGBA').save(sys.argv[1], optimize=True)
print('written', sys.argv[1])
