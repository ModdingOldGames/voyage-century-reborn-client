"""Draws the papers that cover the ones on the 0.70 picture qingbfao8.bmp (docs/item-models.md, "Pictures we cover").

Own work, drawn only by this script: an old sea chart, a page of handwriting, a harbour sketch with soundings and a list.
Nothing here is taken from the 0.70 picture except where the old papers lie (OLD below), which the script uses to make
sure that no part of them stays visible. The writing is not real writing: no letterhead, no stamp, no readable word.

    python make_papers.py board  ../../Assets/StreamingAssets/OpenVCO/board-papers.png
    python make_papers.py wall   ../../Assets/StreamingAssets/OpenVCO/wall-papers.png     (000045.bmp of the colonies)
    python make_papers.py notice ../../Assets/StreamingAssets/OpenVCO/notice-papers.png   (ztgao.tga)
"""
import math, random, sys
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

S = 2048            # drawn at this size, saved at half
U = S / 1536.0      # the coordinates below are on a 1536 grid
R = random.Random(1662)
N = np.random.RandomState(1662)

OLD = [  # outlines of the old papers and their torn edges
    [(455, 558), (706, 775), (398, 1118), (152, 900)],
    [(798, 484), (1178, 484), (1178, 1012), (798, 1012)],
    [(985, 862), (1356, 862), (1356, 1356), (985, 1356)],
    [(320, 658), (232, 728), (148, 850), (88, 1090), (50, 1172), (850, 1432), (905, 1428), (965, 1470), (978, 1412),
     (1002, 1352), (1000, 1000), (700, 780)],
]


def noise(w, h, cells):
    out = np.zeros((h, w))
    amp = 1.0
    for c in cells:
        g = Image.fromarray((N.rand(c + 1, c + 1) * 255).astype('uint8'))
        out += amp * (np.asarray(g.resize((w, h), Image.BICUBIC), float) / 255 - 0.5)
        amp *= 0.55
    return out


def paper(w, h, colour, torn):
    """A sheet (RGBA) with stains, folds and a slightly uneven edge."""
    n = noise(w, h, (3, 7, 17, 60)) + N.normal(0, 0.05, (h, w))
    yy, xx = np.mgrid[0:h, 0:w]
    edge = np.minimum(np.minimum(xx, w - 1 - xx), np.minimum(yy, h - 1 - yy)).astype(float)
    burn = np.exp(-edge / (0.035 * min(w, h)))
    light = 1 + 0.17 * n - 0.30 * burn
    for fx in (0.5,):
        light += 0.05 * np.exp(-((xx - fx * w) / 3.0) ** 2) - 0.05 * np.exp(-((xx - fx * w - 6) / 4.0) ** 2)
    light += 0.05 * np.exp(-((yy - 0.52 * h) / 3.0) ** 2) - 0.05 * np.exp(-((yy - 0.52 * h - 6) / 4.0) ** 2)
    a = np.clip(np.array(colour)[None, None] * light[..., None], 0, 255)
    wob = noise(w, h, (30, 80)) * torn
    alpha = np.where(edge > 1.0 + torn * 0.55 + wob, 255, 0)
    return Image.fromarray(np.dstack([a, alpha]).astype('uint8'), 'RGBA')


def ink(im, pts, colour, width):
    d = ImageDraw.Draw(im)
    d.line([tuple(p) for p in pts], fill=colour, width=max(1, round(width)), joint='curve')


def scribble(im, x0, y, x1, size, colour):
    """A line that looks like handwriting from a distance and says nothing."""
    x = x0
    while x < x1 - size:
        n = R.randint(2, 7)
        pts = []
        for i in range(n * 8):
            t = i / 8.0
            tall = 1.5 if R.random() < 0.05 else 0.55
            pts.append((x + t * size * 0.62 + size * 0.22 * math.sin(t * 6.28),
                        y - size * tall * (0.5 + 0.5 * math.sin(t * 6.28 + 1.2)) + R.uniform(-1, 1)))
        ink(im, pts, colour, size * 0.13)
        x += n * size * 0.62 + size * R.uniform(0.7, 1.2)


def rose(im, cx, cy, r, colour):
    d = ImageDraw.Draw(im)
    for k in range(16):
        a = k * math.pi / 8
        l = r * (1 if k % 4 == 0 else 0.72 if k % 2 == 0 else 0.45)
        b = 0.10 * r
        tip = (cx + l * math.sin(a), cy - l * math.cos(a))
        for s in (-1, 1):
            side = (cx + s * b * math.cos(a), cy + s * b * math.sin(a))
            d.polygon([tip, side, (cx, cy)], fill=colour if s > 0 else None, outline=colour)
    for q in (0.5, 0.56):
        d.ellipse([cx - r * q, cy - r * q, cx + r * q, cy + r * q], outline=colour, width=2)


def coast(cx, cy, r, rough, squash=1.0):
    """A ragged shore: a leaning, uneven outline whose edges are broken again and again."""
    lean, n = R.uniform(-0.6, 0.6), 11
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n + R.uniform(-0.16, 0.16)
        q = r * R.uniform(1 - rough * 0.55, 1 + rough * 0.45)
        x, y = 1.25 * q * math.cos(a), 0.80 * q * math.sin(a)
        pts.append((cx + x * math.cos(lean) - y * math.sin(lean), cy + squash * (x * math.sin(lean) + y * math.cos(lean))))
    for _ in range(5):
        out = []
        for (x0, y0), (x1, y1) in zip(pts, pts[1:] + pts[:1]):
            l, t = math.hypot(x1 - x0, y1 - y0), R.gauss(0, 0.13)
            t = max(-0.26, min(0.26, t))
            out += [(x0, y0), ((x0 + x1) / 2 - (y1 - y0) * t, (y0 + y1) / 2 + (x1 - x0) * t)]
        pts = out
    return pts + pts[:1]


def chart(w, h):
    im = paper(w, h, (222, 190, 128), 7)
    brown, faint, red = (92, 60, 30, 255), (160, 124, 76, 255), (150, 66, 40, 255)
    d = ImageDraw.Draw(im)
    centre = (0.60 * w, 0.52 * h)
    for k in range(32):                                    # rhumb lines
        a = k * math.pi / 16
        ink(im, [centre, (centre[0] + 2 * w * math.cos(a), centre[1] + 2 * w * math.sin(a))],
            red if k % 8 == 0 else faint, 1)
    for land in (coast(0.13 * w, 0.42 * h, 0.17 * h, 0.55, 1.9), coast(0.86 * w, 0.20 * h, 0.17 * h, 0.5, 0.8),
                 coast(0.40 * w, 0.80 * h, 0.09 * h, 0.8, 0.8), coast(0.47 * w, 0.30 * h, 0.055 * h, 0.45),
                 coast(0.83 * w, 0.76 * h, 0.09 * h, 0.8, 0.8), coast(0.30 * w, 0.62 * h, 0.03 * h, 0.4)):
        shore = Image.new('L', im.size, 0)
        ImageDraw.Draw(shore).polygon(land, fill=255)
        wide = shore.filter(ImageFilter.GaussianBlur(9))
        im.paste(Image.new('RGBA', im.size, (150, 110, 58, 255)), (0, 0), ImageChops.multiply(wide, im.getchannel('A')).point(lambda v: v * 0.42))
        im.paste(Image.new('RGBA', im.size, (196, 158, 92, 255)), (0, 0), shore.point(lambda v: v * 0.75))
        ink(im, land, brown, 4)
        for _ in range(7):                                 # little hills
            p = land[R.randrange(len(land))]
            q = (sum(a for a, _ in land) / len(land), sum(b for _, b in land) / len(land))
            t = R.uniform(0.25, 0.8)
            x, y = p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t
            ink(im, [(x - 11, y), (x, y - 13), (x + 11, y)], brown, 2)
    for _ in range(150):                                   # soundings
        x, y = R.uniform(0.06, 0.94) * w, R.uniform(0.08, 0.92) * h
        d.ellipse([x - 2, y - 2, x + 2, y + 2], fill=brown)
    course = [(0.22 * w, 0.72 * h), (0.36 * w, 0.55 * h), (0.52 * w, 0.62 * h), (0.70 * w, 0.42 * h), (0.76 * w, 0.32 * h)]
    for (xa, ya), (xb, yb) in zip(course, course[1:]):     # a course, dashed
        n = 14
        for i in range(0, n, 2):
            ink(im, [(xa + (xb - xa) * i / n, ya + (yb - ya) * i / n), (xa + (xb - xa) * (i + 1) / n, ya + (yb - ya) * (i + 1) / n)], red, 5)
    rose(im, centre[0], centre[1], 0.17 * h, brown)
    m = 26
    d.rectangle([m, m, w - m, h - m], outline=brown, width=3)
    d.rectangle([m + 14, m + 14, w - m - 14, h - m - 14], outline=brown, width=2)
    for i in range(24):
        if i % 2:
            x0, x1 = m + (w - 2 * m) * i / 24, m + (w - 2 * m) * (i + 1) / 24
            d.rectangle([x0, m, x1, m + 14], fill=brown); d.rectangle([x0, h - m - 14, x1, h - m], fill=brown)
    for x, y, l in ((0.10, 0.88, 0.16), (0.44, 0.17, 0.10), (0.66, 0.88, 0.12)):
        scribble(im, x * w, y * h, (x + l) * w, 17, brown)
    return im


def page(w, h):
    im = paper(w, h, (205, 198, 160), 3)
    c = (58, 44, 34, 255)
    y = 0.10 * h
    while y < 0.80 * h:
        scribble(im, 0.10 * w, y, w * (0.92 if R.random() < 0.8 else R.uniform(0.45, 0.8)), 16, c)
        y += 0.062 * h
    scribble(im, 0.52 * w, 0.92 * h, 0.90 * w, 30, c)
    return im


def harbour(w, h):
    im = paper(w, h, (206, 202, 168), 3)
    c, r = (62, 48, 38, 255), (146, 62, 44, 255)
    d = ImageDraw.Draw(im)
    scribble(im, 0.12 * w, 0.10 * h, 0.80 * w, 24, c)
    bay = [(0.10 * w + 0.80 * w * t, h * (0.36 + 0.22 * math.sin(math.pi * t) + 0.012 * math.sin(31 * t))) for t in [i / 60 for i in range(61)]]
    ink(im, bay, c, 4)
    for i in range(2, 59, 2):
        ink(im, [bay[i], (bay[i][0] + 6, bay[i][1] - 13)], c, 1.5)
    for i in (18, 26, 34):                                 # three piers
        ink(im, [bay[i], (bay[i][0], bay[i][1] - 0.10 * h)], c, 7)
    for gx, gy in ((0.22, 0.26), (0.40, 0.22), (0.62, 0.21), (0.76, 0.27), (0.50, 0.30)):
        d.ellipse([gx * w - 3, gy * h - 3, gx * w + 3, gy * h + 3], fill=r)
        scribble(im, gx * w + 8, gy * h + 5, gx * w + 34, 9, c)
    x, y, s = 0.84 * w, 0.18 * h, 0.05 * h                 # north arrow
    ink(im, [(x, y + s), (x, y - s), (x - 9, y - s + 16), (x, y - s), (x + 9, y - s + 16)], r, 3)
    y = 0.68 * h
    while y < 0.93 * h:
        scribble(im, 0.12 * w, y, w * R.uniform(0.6, 0.9), 15, c)
        y += 0.055 * h
    return im


def tally(w, h):
    im = paper(w, h, (214, 206, 158), 4)
    c = (66, 50, 36, 255)
    scribble(im, 0.14 * w, 0.12 * h, 0.72 * w, 22, c)
    ink(im, [(0.12 * w, 0.155 * h), (0.88 * w, 0.150 * h)], c, 2)
    for k in range(10):
        y = h * (0.225 + 0.068 * k)
        scribble(im, 0.12 * w, y, R.uniform(0.42, 0.60) * w, 15, c)
        for t in range(R.randint(2, 8)):                   # tally strokes
            x = 0.68 * w + t * 0.026 * w
            ink(im, [(x, y - 14), (x + R.uniform(-2, 2), y + 2)], c, 2.5)
    return im


def place(canvas, sheet, quad):
    """Puts a sheet on the four corners (top left, top right, bottom right, bottom left)."""
    w, h = sheet.size
    q = [(x * U, y * U) for x, y in quad]
    A, b = [], []
    for (x, y), (u, v) in zip(q, ((0, 0), (w, 0), (w, h), (0, h))):
        A += [[x, y, 1, 0, 0, 0, -u * x, -u * y], [0, 0, 0, x, y, 1, -v * x, -v * y]]
        b += [u, v]
    k = np.linalg.solve(np.array(A, float), np.array(b, float))
    p = sheet.transform((S, S), Image.PERSPECTIVE, tuple(k), Image.BICUBIC)
    a = p.getchannel('A')
    shadow = ImageChops.offset(a, 7, 9).filter(ImageFilter.GaussianBlur(7)).point(lambda v: v * 0.55)
    canvas.alpha_composite(Image.merge('RGBA', [Image.new('L', (S, S), 14)] * 3 + [shadow]))
    canvas.alpha_composite(p)


def nail(canvas, x, y):
    d = ImageDraw.Draw(canvas)
    x, y, r = x * U, y * U, 9
    d.ellipse([x - r + 3, y - r + 5, x + r + 5, y + r + 7], fill=(40, 30, 20, 255))
    d.ellipse([x - r, y - r, x + r, y + r], fill=(70, 62, 56, 255))
    d.ellipse([x - r + 3, y - r + 2, x + 1, y], fill=(150, 144, 136, 255))


def plan(w, h):
    """The front and the ground plan of a timber house, with measures."""
    im = paper(w, h, (214, 194, 152), 4)
    c, f = (70, 48, 34, 255), (128, 98, 68, 255)
    d = ImageDraw.Draw(im)
    x0, x1, y0, y1 = 0.10 * w, 0.52 * w, 0.40 * h, 0.72 * h
    d.rectangle([x0, y0, x1, y1], outline=c, width=4)
    ink(im, [(x0 - 14, y0), ((x0 + x1) / 2, 0.17 * h), (x1 + 14, y0)], c, 5)
    for i in range(1, 6):
        x = x0 + (x1 - x0) * i / 6
        ink(im, [(x, y0), (x, y1)], c, 3)
    ink(im, [(x0, (y0 + y1) / 2), (x1, (y0 + y1) / 2)], c, 3)
    ink(im, [(x0, y1), (x0 + (x1 - x0) / 6, y0)], c, 3); ink(im, [(x1, y1), (x1 - (x1 - x0) / 6, y0)], c, 3)
    d.rectangle([x0 + (x1 - x0) * 0.42, y0 + (y1 - y0) * 0.45, x0 + (x1 - x0) * 0.58, y1], fill=(150, 116, 80, 255), outline=c, width=3)
    for i in range(9):
        t = i / 9
        ink(im, [(x0 + t * (x1 - x0) / 2, y0 - t * (y0 - 0.17 * h)), (x0 + t * (x1 - x0) / 2 + 9, y0 - t * (y0 - 0.17 * h) + 24)], f, 2)
    ink(im, [(x0, 0.79 * h), (x1, 0.79 * h)], c, 2)
    for x in (x0, (x0 + x1) / 2, x1):
        ink(im, [(x, 0.77 * h), (x, 0.81 * h)], c, 2)
    a0, a1, b0, b1 = 0.62 * w, 0.90 * w, 0.20 * h, 0.62 * h
    d.rectangle([a0, b0, a1, b1], outline=c, width=7)
    ink(im, [(a0, b0 + 0.45 * (b1 - b0)), (a0 + 0.6 * (a1 - a0), b0 + 0.45 * (b1 - b0))], c, 6)
    ink(im, [(a0 + 0.6 * (a1 - a0), b0), (a0 + 0.6 * (a1 - a0), b0 + 0.3 * (b1 - b0))], c, 6)
    d.rectangle([a0 + 10, b1 - 44, a0 + 34, b1 - 10], outline=c, width=3)
    scribble(im, 0.14 * w, 0.11 * h, 0.44 * w, 20, c)
    scribble(im, 0.20 * w, 0.87 * h, 0.42 * w, 16, c)
    for k in range(3):
        scribble(im, 0.62 * w, (0.73 + 0.07 * k) * h, R.uniform(0.78, 0.91) * w, 15, c)
    return im


def town(w, h):
    """A small map: river, ways, houses, fields and wood."""
    im = paper(w, h, (208, 196, 150), 3)
    c, r, g = (72, 54, 38, 255), (150, 70, 46, 255), (112, 104, 62, 255)
    d = ImageDraw.Draw(im)
    river = [(w * (0.60 + 0.07 * math.sin(5 * t) + 0.02 * math.sin(17 * t)), h * (0.05 + 0.90 * t)) for t in [i / 80 for i in range(81)]]
    ink(im, river, (120, 134, 124, 255), 24); ink(im, [(x - 13, y) for x, y in river], c, 2); ink(im, [(x + 13, y) for x, y in river], c, 2)
    for way in ([(0.05, 0.62), (0.22, 0.55), (0.38, 0.50), (0.58, 0.47), (0.76, 0.40), (0.95, 0.44)],
                [(0.30, 0.94), (0.33, 0.70), (0.38, 0.50), (0.35, 0.28), (0.42, 0.06)]):
        ink(im, [(x * w, y * h) for x, y in way], r, 4)
    for _ in range(26):
        x, y = w * (0.37 + R.gauss(0, 0.09)), h * (0.48 + R.gauss(0, 0.14))
        if x < 0.52 * w and 0.1 * h < y < 0.9 * h:
            d.rectangle([x - 9, y - 6, x + 9, y + 6], fill=(168, 104, 74, 255), outline=c, width=2)
    for _ in range(46):
        x, y = w * R.uniform(0.74, 0.93), h * R.uniform(0.56, 0.88)
        ink(im, [(x - 7, y), (x, y - 15), (x + 7, y)], g, 3)
    for k in range(9):
        ink(im, [(w * (0.07 + 0.017 * k), 0.16 * h), (w * (0.09 + 0.017 * k), 0.40 * h)], g, 2)
    d.rectangle([14, 14, w - 14, h - 14], outline=c, width=3)
    scribble(im, 0.70 * w, 0.17 * h, 0.94 * w, 20, c)
    scribble(im, 0.09 * w, 0.84 * h, 0.25 * w, 14, c)
    rose(im, 0.84 * w, 0.29 * h, 0.07 * h, c)
    return im


def rect(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def on(px):
    """Corners in pixels of the 1024 picture, on the 1536 grid."""
    return [(x * 1.5, y * 1.5) for x, y in px]


def board(c):
    place(c, chart(1420, 900), [(238, 590), (1080, 800), (1012, 1506), (8, 1194)])
    place(c, page(620, 700), [(456, 534), (732, 772), (398, 1144), (126, 902)])
    place(c, tally(560, 720), [(972, 850), (1372, 846), (1376, 1372), (974, 1376)])
    place(c, harbour(560, 760), [(784, 470), (1192, 466), (1196, 1030), (780, 1026)])
    for p in ((455, 566), (988, 484), (1176, 868), (276, 640), (980, 1470), (50, 1184)):
        nail(c, *p)
    return OLD


def wall(c):
    """scene/701, 702 and 703/000045.bmp: loose sheets, cut out by the models. The two old maps on it stay."""
    old = [on(rect(0, 0, 470, 352)), on(rect(470, 0, 1024, 279)), on(rect(690, 543, 1024, 1024))]
    d = ImageDraw.Draw(c)
    for q in old:                                          # under the ragged edges
        d.rectangle([q[0][0] * U, q[0][1] * U, q[2][0] * U, q[2][1] * U], fill=(128, 108, 78, 255))
    place(c, plan(940, 704).rotate(180), old[0])           # the wall shows it upside down
    place(c, town(1108, 558), old[1])
    place(c, tally(668, 962), old[2])
    return old


def notice(c):
    """object/ztgao.tga: the same three sheets, pinned on a board, and a page over the verse painted on the planks.
    Everything above y 196 lies in the shadow of the roof."""
    old = [on(rect(526, 343, 738, 502)), on(rect(455, 66, 702, 192)), on([(28, 350), (122, 299), (203, 438), (106, 493)]),
           on(rect(36, 112, 402, 264)), on(rect(40, 264, 130, 322))]
    letter = page(1140, 678)
    x0, y0, x1, y1 = 24, 100, 414, 326
    a = np.asarray(letter).astype(float)
    ys = y0 + (np.arange(letter.height) + 0.5) * (y1 - y0) / letter.height
    a[..., :3] *= np.clip(0.36 + 0.64 * (ys - 190) / 12, 0.36, 1)[:, None, None]
    place(c, Image.fromarray(a.astype('uint8'), 'RGBA'), on(rect(x0, y0, x1, y1)))
    place(c, plan(880, 660), on(rect(521, 338, 743, 507)))
    dark = town(1000, 510)
    dark = Image.merge('RGBA', [b.point(lambda v: v * 0.36) for b in dark.split()[:3]] + [dark.getchannel('A')])
    place(c, dark, on(rect(450, 61, 707, 194)))
    place(c, tally(480, 680), on([(20, 349), (124, 291), (211, 440), (105, 501)]))
    for x, y in ((74, 330), (632, 346)):
        nail(c, x * 1.5, y * 1.5)
    return old


def main(kind, out):
    R.seed(1662); N.seed(1662)
    c = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    papers = {'board': board, 'wall': wall, 'notice': notice}[kind](c)
    a = np.asarray(c.getchannel('A'))
    old = Image.new('L', (S, S), 0)
    for poly in papers:
        ImageDraw.Draw(old).polygon([(x * U, y * U) for x, y in poly], fill=255)
    bare = (np.asarray(old) > 0) & (a < 255)
    if bare.any():
        ys, xs = np.nonzero(bare)
        sys.exit(f'{bare.sum()} pixels of the old papers would stay visible, x {xs.min()/U:.0f}-{xs.max()/U:.0f}, y {ys.min()/U:.0f}-{ys.max()/U:.0f}')
    c.resize((S // 2, S // 2), Image.LANCZOS).save(out, optimize=True)
    print('written', out)


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
