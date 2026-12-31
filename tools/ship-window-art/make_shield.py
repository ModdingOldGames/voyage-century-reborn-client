"""Draws the empty picture of the ship window's three auxiliary cells: a round wooden shield with a boss, dark and grey like
0.70's own empty cells. Our own drawing; no picture of any client is read.

    python make_shield.py ../../Assets/StreamingAssets/OpenVCO/ship-auxiliary.png
"""
import math
import random
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFilter

N = 128          # the picture; the cell shows it at 32
K = 4            # drawn larger, scaled down once
S = N * K
C = S / 2


def disc(draw, r, **kw):
    draw.ellipse((C - r, C - r, C + r, C + r), **kw)


def mask(r, inner=0):
    m = Image.new("L", (S, S), 0)
    d = ImageDraw.Draw(m)
    disc(d, r, fill=255)
    if inner:
        disc(d, inner, fill=0)
    return m


def lit(r0, base, depth):
    """A ring's or a dome's light from the upper left."""
    img = Image.new("L", (S // 8, S // 8))
    c = S // 16
    for y in range(S // 8):
        for x in range(S // 8):
            dx, dy = (x - c) * 8 / r0, (y - c) * 8 / r0
            img.putpixel((x, y), int(max(0, min(255, base - depth * (dx + dy) / 1.414))))
    return img.resize((S, S), Image.BICUBIC)


def main(path):
    rng = random.Random(1650)
    grey = Image.new("L", (S, S), 0)
    wood_r, rim_r, boss_r = S * 0.375, S * 0.455, S * 0.125

    # five boards, laid aslant, each with its own tone and grain
    wood = Image.new("L", (S, S), 60)
    d = ImageDraw.Draw(wood)
    width = 2 * wood_r / 5
    for i in range(5):
        x = C - wood_r + i * width
        tone = 66 + rng.randint(-9, 9)
        d.rectangle((x, 0, x + width, S), fill=tone)
        for _ in range(16):
            gx = x + rng.uniform(0.08, 0.92) * width
            d.line([(gx + 5 * math.sin(y / 60 + i), y) for y in range(0, S, 12)], fill=tone + rng.randint(-13, 9), width=2)
        d.rectangle((x - 3, 0, x + 3, S), fill=18)
        d.rectangle((x + 4, 0, x + 6, S), fill=tone + 22)
    wood = wood.rotate(24, resample=Image.BICUBIC)
    wood = ImageChops.multiply(wood, lit(wood_r, 215, 75))
    grey.paste(wood, mask=mask(wood_r))

    # iron rim with eight rivets, and the boss on its plate
    grey.paste(lit(rim_r, 78, 62), mask=mask(rim_r, wood_r))
    d = ImageDraw.Draw(grey)
    disc(d, rim_r, outline=20, width=6)
    disc(d, wood_r, outline=14, width=8)
    for i in range(8):
        a = math.tau * (i + 0.5) / 8
        x, y, r = C + (wood_r + rim_r) / 2 * math.cos(a), C + (wood_r + rim_r) / 2 * math.sin(a), S * 0.017
        d.ellipse((x - r, y - r + 3, x + r, y + r + 3), fill=16)
        d.ellipse((x - r, y - r, x + r, y + r), fill=128)
    grey.paste(lit(boss_r * 1.45, 58, 34), mask=mask(boss_r * 1.45))
    disc(d, boss_r * 1.45, outline=16, width=6)
    grey.paste(lit(boss_r, 96, 88), mask=mask(boss_r))
    disc(d, boss_r, outline=18, width=5)
    shine = Image.new("L", (S, S), 0)
    r, x, y = boss_r * 0.3, C - boss_r * 0.36, C - boss_r * 0.36
    ImageDraw.Draw(shine).ellipse((x - r, y - r, x + r, y + r), fill=38)
    grey = ImageChops.add(grey, shine.filter(ImageFilter.GaussianBlur(9)))

    # the cells' cold grey; a little see-through, so the cell's own ground shows
    tint = [grey.point(lambda v, f=f: int(v * f)) for f in (0.70, 0.73, 0.76)]
    alpha = mask(rim_r).point(lambda v: v * 225 // 255)
    Image.merge("RGBA", (*tint, alpha)).resize((N, N), Image.LANCZOS).save(path, optimize=True)


if __name__ == "__main__":
    main(sys.argv[1])
