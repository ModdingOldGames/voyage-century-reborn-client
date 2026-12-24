#!/usr/bin/env python3
"""Draws every picture of the notice-board window (Runtime/UI/Panels/BountyBoardPanel.cs) from nothing: wood, paper,
seals, stamps and craft emblems. Own work of the OpenVCO project under the client's licence; no 0.70, BBO or third-party
picture goes in. The numbers are seeded, so a second run gives the same files.

  python tools/bounty-board-art/make_art.py      writes Assets/OpenVCO/Resources/OpenVCO/BountyBoard/
"""
import os, math, hashlib
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy.ndimage import gaussian_filter, zoom

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))
OUT = os.path.join(ROOT, 'Assets', 'OpenVCO', 'Resources', 'OpenVCO', 'BountyBoard')
os.makedirs(OUT, exist_ok=True)

META = '''fileFormatVersion: 2
guid: %s
TextureImporter:
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
    sRGBTexture: 1
    linearTexture: 0
  isReadable: 0
  textureSettings:
    serializedVersion: 2
    filterMode: 2
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  alphaUsage: 1
  alphaIsTransparency: 1
  textureType: 0
  textureShape: 1
  maxTextureSize: 2048
  platformSettings:
  - serializedVersion: 4
    buildTarget: DefaultTexturePlatform
    maxTextureSize: 2048
    textureFormat: -1
    textureCompression: 2
    compressionQuality: 100
    overridden: 0
  userData: 
  assetBundleName: 
  assetBundleVariant: 
'''

def save(img, name):
    path = os.path.join(OUT, name)
    if name.endswith('.jpg'): img.convert('RGB').save(path, quality=88, subsampling=0)
    else: img.save(path, optimize=True)
    with open(path + '.meta', 'w', newline='\n') as f:
        f.write(META % hashlib.md5(('openvco-bounty-board/' + name).encode()).hexdigest())

def noise(rng, h, w, sy, sx):
    """Smooth noise -1..1, sy/sx = feature size in pixels."""
    a = rng.standard_normal((int(h / sy) + 4, int(w / sx) + 4))
    a = zoom(a, (h / (a.shape[0] - 3), w / (a.shape[1] - 3)), order=3)[:h, :w]
    return a / (np.abs(a).max() + 1e-6)

def wood(rng, h, w, light, dark, along='x', knots=2):
    """A plank, grain along x (or y)."""
    if along == 'y': return np.transpose(wood(rng, w, h, light, dark, 'x', knots), (1, 0, 2))
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    bend = noise(rng, h, w, h * .9, w * .35) * h * .22
    v = yy + bend
    for _ in range(knots):
        kx, ky, r = rng.uniform(.08, .92) * w, rng.uniform(.25, .75) * h, rng.uniform(.10, .2) * h
        d = np.exp(-(((xx - kx) / (r * 3.2)) ** 2 + ((yy - ky) / (r * 1.3)) ** 2))
        v += np.sign(yy - ky) * d * r * 1.7
    rings = .5 + .5 * np.sin(v / h * rng.uniform(26, 40) + noise(rng, h, w, h * .5, w * .2) * 2)
    fine = noise(rng, h, w, 1.6, 70) * .5 + noise(rng, h, w, 2.6, 160) * .5
    broad = noise(rng, h, w, h * .7, w * .3)
    t = np.clip(.47 + .20 * (rings - .5) + .38 * fine + .17 * broad, 0, 1)[..., None]
    return np.array(dark) * (1 - t) + np.array(light) * t

def bevel(img, k=7, up=1.22, down=.55):
    h, w = img.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    g = np.ones((h, w))
    for d, f in ((yy, up), (xx, 1 + (up - 1) * .6), (h - 1 - yy, down), (w - 1 - xx, 1 - (1 - down) * .7)):
        g *= 1 + (f - 1) * np.clip(1 - d / k, 0, 1) ** 1.6
    return img * g[..., None]

def rgba(rgb, a):
    return Image.fromarray(np.dstack([np.clip(rgb, 0, 255), np.clip(a, 0, 1) * 255]).astype(np.uint8), 'RGBA')

def nail(img, x, y, r, rng, tone=(60, 56, 52)):
    h, w = img.shape[:2]
    yy, xx = np.mgrid[0:h, 0:w]
    d = np.hypot(xx - x, yy - y)
    s = np.hypot(xx - x - r * .5, yy - y - r * .7)
    img *= (1 - .55 * np.clip(1 - (s - r * .4) / (r * 1.1), 0, 1))[..., None]
    m = np.clip(r - d + .5, 0, 1)[..., None]
    lit = 1 + .9 * np.clip(-((xx - x) + (yy - y)) / (r * 1.6), -.6, 1)
    img[:] = img * (1 - m) + np.array(tone) * lit[..., None] * m

def board(name, light, dark, frame_light, frame_dark, seed):
    rng = np.random.default_rng(seed)
    W, H, F = 1440, 1050, 48
    img = np.zeros((H, W, 3))
    edges = np.linspace(F - 8, H - F + 8, 7).astype(int)
    for i in range(6):
        a, b = edges[i], edges[i + 1]
        cut = int(rng.uniform(.25, .75) * W) if i % 2 else W
        for x0, x1 in ((0, cut), (cut, W)):
            if x1 - x0 < 10: continue
            tint = rng.uniform(.84, 1.1)
            p = bevel(wood(rng, b - a - 4, x1 - x0 - 3, light, dark, knots=int(rng.integers(1, 4))) * tint, 6)
            img[a:b - 4, x0:x1 - 3] = p
            for nx in (x0 + 34 + (F if x0 == 0 else 0), x1 - 36 - (F if x1 == W else 0)):
                for ny in (a + 26, b - 30): nail(img, nx, ny, 5, rng)
    # inner shade under the frame
    yy, xx = np.mgrid[0:H, 0:W]
    d = np.minimum.reduce([yy - F, xx - F, H - F - yy, W - F - xx]).astype(float)
    top = np.clip(1 - (yy - F) / 46, 0, 1) * .4
    img *= (1 - np.clip(1 - d / 26, 0, 1) * .5 - top * (d > 0))[..., None].clip(.2, 1)
    img *= (1.06 - .30 * (((xx - W / 2) / (W / 2)) ** 2 + ((yy - H / 2) / (H / 2)) ** 2) / 2)[..., None]
    for (y0, y1, x0, x1, along) in ((0, F, 0, W, 'x'), (H - F, H, 0, W, 'x'), (0, H, 0, F, 'y'), (0, H, W - F, W, 'y')):
        img[y0:y1, x0:x1] = bevel(wood(rng, y1 - y0, x1 - x0, frame_light, frame_dark, along, knots=3), 8, 1.35, .45)
    # iron corners
    for cx, cy in ((0, 0), (1, 0), (0, 1), (1, 1)):
        s = 104
        m = Image.new('L', (s, s), 0); q = ImageDraw.Draw(m)
        q.polygon([(3, 3), (s - 3, 3), (s - 16, F // 2 + 3), (s - 3, F - 4), (F + 8, F - 4), (F - 4, F + 8), (F - 4, s - 3), (F // 2 + 3, s - 16), (3, s - 3)], fill=255)
        plate = 50 + 18 * noise(rng, s, s, 7, 7) + 9 * noise(rng, s, s, 2, 2)
        a = np.array(m) / 255.
        edge = np.clip(a - gaussian_filter(np.roll(np.roll(a, 2, 0), 2, 1), 1.4), 0, 1)
        plate = (plate + 90 * edge)[..., None] * np.array([1.0, .95, .9])
        if cx: a, plate = a[:, ::-1], plate[:, ::-1]
        if cy: a, plate = a[::-1], plate[::-1]
        ys, xs = slice(H - s, H) if cy else slice(0, s), slice(W - s, W) if cx else slice(0, s)
        img[ys, xs] = img[ys, xs] * (1 - a[..., None]) + plate * a[..., None]
        for px, py in ((24, 24), (80, 24), (24, 80)):
            nail(img, W - px if cx else px, H - py if cy else py, 6, rng, (120, 112, 100))
    save(Image.fromarray(np.clip(img, 0, 255).astype(np.uint8)), name)

def sign(name, light, dark, seed, motif):
    rng = np.random.default_rng(seed)
    W, H, S = 1160, 152, 2
    m = Image.new('L', (W * S, H * S), 0); q = ImageDraw.Draw(m)
    e = 34 * S
    q.polygon([(e, 8 * S), (W * S - e, 8 * S), (W * S - 8 * S, H * S // 2 - 14 * S), (W * S - 26 * S, H * S // 2), (W * S - 8 * S, H * S // 2 + 14 * S),
               (W * S - e, H * S - 12 * S), (e, H * S - 12 * S), (8 * S, H * S // 2 + 14 * S), (26 * S, H * S // 2), (8 * S, H * S // 2 - 14 * S)], fill=255)
    a = np.array(m.resize((W, H), Image.LANCZOS)) / 255.
    img = wood(rng, H, W, light, dark, knots=2)
    rim = np.clip(a - gaussian_filter(np.roll(np.roll(a, 4, 0), 3, 1), 3), 0, 1)
    low = np.clip(a - gaussian_filter(np.roll(np.roll(a, -4, 0), -3, 1), 3), 0, 1)
    img = img * (1 + .8 * rim - .75 * low)[..., None]
    # a carved line round the edge
    inner = gaussian_filter((gaussian_filter(a, 9) > .93).astype(float), .8)
    line = np.clip(4 * inner * (1 - inner), 0, 1)
    img *= (1 - .55 * line)[..., None]
    for cx in (104, W - 104):
        icon = Image.new('L', (96 * 4, 96 * 4), 0)
        motif(ImageDraw.Draw(icon), 4)
        if cx > W / 2: icon = icon.transpose(Image.FLIP_LEFT_RIGHT)
        k = np.array(icon.resize((96, 96), Image.LANCZOS)) / 255.
        y0, x0 = H // 2 - 50, cx - 48
        lit = np.clip(np.roll(np.roll(k, 2, 0), 2, 1) - k, 0, 1)
        z = img[y0:y0 + 96, x0:x0 + 96]
        img[y0:y0 + 96, x0:x0 + 96] = z * (1 - .9 * k[..., None]) * (1 - .5 * lit[..., None]) + np.array([222, 178, 96]) * (.62 + .22 * noise(rng, 96, 96, 6, 6))[..., None] * k[..., None]
    sh = gaussian_filter(np.pad(a, ((0, 12), (0, 0)))[12 - 4:, :][:H], 7) * .6
    al = np.maximum(a, sh * (1 - a))
    save(rgba(img * a[..., None], al), name)

# ---- line drawings, on a 96 x 96 field scaled by k (fill 255 on black) ---------------------------------------------------

def rot(points, deg, cx=48, cy=48):
    c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
    return [(cx + (x - cx) * c - (y - cy) * s, cy + (x - cx) * s + (y - cy) * c) for x, y in points]

def poly(q, k, pts, fill=255): q.polygon([(x * k, y * k) for x, y in pts], fill=fill)
def line(q, k, pts, w, fill=255):
    q.line([(x * k, y * k) for x, y in pts], fill=fill, width=int(w * k), joint='curve')
    for x, y in (pts[0], pts[-1]): dot(q, k, x, y, w / 2, fill)
def dot(q, k, x, y, r, fill=255, ry=None):
    ry = r if ry is None else ry
    q.ellipse([(x - r) * k, (y - ry) * k, (x + r) * k, (y + ry) * k], fill=fill)

def blades_and_skull(q, k):
    for sgn in (-1, 1):
        t = lambda p: rot([(48 + sgn * (x - 48), y) for x, y in p], sgn * 45, 48, 52)
        poly(q, k, t([(45, 4), (49, -2), (52, 6), (52, 72), (45, 72)]))
        poly(q, k, t([(37, 71), (60, 71), (60, 76), (37, 76)]))
        poly(q, k, t([(46, 75), (51, 75), (51, 92), (46, 92)]))
    dot(q, k, 48, 42, 24, 0); poly(q, k, [(32, 50), (64, 50), (62, 76), (34, 76)], 0)
    dot(q, k, 48, 41, 20, 255, 19); poly(q, k, [(38, 54), (58, 54), (57, 71), (39, 71)])
    dot(q, k, 40, 43, 5.6, 0, 6.4); dot(q, k, 56, 43, 5.6, 0, 6.4)
    poly(q, k, [(48, 48), (51.5, 56), (44.5, 56)], 0)
    for x in (43, 48, 53): line(q, k, [(x, 62), (x, 71)], 1.4, 0)

def hammer_and_needle(q, k):
    t = lambda p: rot(p, -40)
    poly(q, k, t([(44.5, 30), (51.5, 30), (52.5, 94), (43.5, 94)]))
    poly(q, k, t([(26, 10), (62, 10), (72, 20), (62, 30), (26, 30)]))
    u = lambda p: rot(p, 42)
    pts = u([(48, 98), (45, 80), (44.5, 6), (48, 0), (51.5, 6), (51, 80)])
    poly(q, k, [(x, y) for x, y in u([(48, 101), (41, 84), (41, -2), (55, -2), (55, 84)])], 0)
    poly(q, k, pts)
    poly(q, k, u([(47, 6), (49, 6), (49, 18), (47, 18)]), 0)

def e_sewing(q, k):
    # a spool with thread, and a needle
    poly(q, k, [(18, 12), (58, 12), (58, 21), (18, 21)]); poly(q, k, [(18, 73), (58, 73), (58, 82), (18, 82)])
    poly(q, k, [(24, 24), (52, 24), (52, 70), (24, 70)])
    for y in range(29, 70, 7): line(q, k, [(24, y + 2), (52, y - 2)], 2, 0)
    line(q, k, [(52, 62), (66, 70), (74, 50), (77, 20)], 2.4)
    poly(q, k, [(74, 10), (81, 10), (79.5, 86), (77.5, 92), (75.5, 86)]); poly(q, k, [(76.4, 14), (78.6, 14), (78.6, 25), (76.4, 25)], 0)

def e_foundry(q, k):
    # an anvil under a hammer
    poly(q, k, [(8, 46), (28, 44), (84, 44), (84, 54), (66, 60), (60, 70), (72, 80), (72, 88), (26, 88), (26, 80), (38, 70), (34, 60), (18, 56)])
    t = lambda p: rot(p, 24, 52, 26)
    poly(q, k, t([(34, 10), (62, 10), (62, 27), (34, 27)])); poly(q, k, t([(62, 15.5), (92, 15.5), (92, 21.5), (62, 21.5)]))

def e_alchemy(q, k):
    poly(q, k, [(39, 10), (57, 10), (57, 15), (54, 15), (54, 38), (80, 80), (76, 88), (20, 88), (16, 80), (42, 38), (42, 15), (39, 15)])
    poly(q, k, [(46, 17), (50, 17), (50, 40), (58, 54), (38, 54), (46, 40)], 0)
    for x, y, r in ((40, 68, 4), (54, 74, 5), (50, 62, 2.6)): dot(q, k, x, y, r, 0)
    dot(q, k, 63, 24, 3.4); dot(q, k, 70, 12, 2.4)

def e_ship(q, k):
    poly(q, k, [(8, 62), (88, 58), (76, 82), (24, 82)]); line(q, k, [(46, 10), (46, 62)], 3.4); line(q, k, [(68, 22), (68, 60)], 2.8)
    poly(q, k, [(43, 14), (43, 56), (16, 56)]); poly(q, k, [(49, 16), (62, 34), (62, 54), (49, 54)]); poly(q, k, [(71, 24), (84, 40), (82, 52), (71, 52)])
    line(q, k, [(10, 90), (24, 87), (38, 91), (52, 87), (66, 91), (84, 87)], 2.6)

def e_mining(q, k):
    # an ingot below crossed picks
    for s in (-1, 1):
        t = lambda p: rot([(48 + s * (x - 48), y) for x, y in p], s * 38, 48, 44)
        poly(q, k, t([(46, 14), (50, 14), (50.6, 84), (45.4, 84)]))
        poly(q, k, t([(20, 26), (34, 14), (48, 10), (62, 14), (76, 26), (60, 20), (48, 18), (36, 20)]))
    poly(q, k, [(26, 70), (70, 70), (80, 92), (16, 92)], 0); poly(q, k, [(30, 73), (66, 73), (74, 89), (22, 89)])

def e_lumber(q, k):
    # a saw over a log
    dot(q, k, 24, 74, 14); dot(q, k, 24, 74, 9.4, 0); dot(q, k, 24, 74, 6.2); dot(q, k, 24, 74, 2.8, 0)
    poly(q, k, [(24, 60), (84, 60), (88, 66), (88, 82), (84, 88), (24, 88), (34, 82), (39, 74), (34, 66)])
    t = lambda p: rot(p, -14, 48, 34)
    teeth = [(84 - i * 3.6, 44 + (4.6 if i % 2 else 0)) for i in range(18)]
    poly(q, k, t([(84, 26), (84, 44)] + teeth + [(22, 36)])); poly(q, k, t([(84, 20), (97, 22), (97, 46), (84, 46)])); poly(q, k, t([(88, 28), (93, 28), (93, 39), (88, 39)]), 0)

def ink(name, draw, tone=(58, 36, 22), size=128, seed=5):
    rng = np.random.default_rng(seed)
    m = Image.new('L', (96 * 8, 96 * 8), 0); draw(ImageDraw.Draw(m), 8)
    a = np.array(m.resize((size, size), Image.LANCZOS)) / 255.
    a *= np.clip(.86 + .30 * noise(rng, size, size, 5, 5), 0, 1)
    save(rgba(np.ones((size, size, 3)) * np.array(tone), a), name)

# ---- paper ----------------------------------------------------------------------------------------------------------------

def paper(name, w, h, base, seed, wear=1.0, ruled=False, frame=False, faded=False, fold=True):
    rng = np.random.default_rng(seed)
    pad = 12
    W, H = w + pad * 2, h + pad * 2
    yy, xx = np.mgrid[0:H, 0:W].astype(float)
    rag = lambda n, s: gaussian_filter(rng.standard_normal(n), s) * s ** .5
    def side(n): return 3 + wear * (3.2 * rag(n, 22) + 1.7 * rag(n, 4) + .8 * rag(n, 1.2))
    l, r, t, b = side(H), side(H), side(W), side(W)
    d = np.minimum.reduce([xx - pad - l[:, None], W - pad - r[:, None] - xx, yy - pad - t[None, :], H - pad - b[None, :] - yy])
    # a torn or dog-eared corner
    for cx, cy, p in ((0, 1, .8), (1, 1, .55), (1, 0, .3)):
        if rng.random() < p * wear:
            c = rng.uniform(16, 40) * wear
            u = (xx - pad) if cx == 0 else (W - pad - xx); v = (yy - pad) if cy == 0 else (H - pad - yy)
            d = np.minimum(d, (u + v * rng.uniform(.7, 1.4) - c + 2.2 * noise(rng, H, W, 5, 5)) * .7)
    a = np.clip(d + .5, 0, 1)
    tone = 1 + .05 * noise(rng, H, W, 90, 90) + .035 * noise(rng, H, W, 24, 24) + .022 * noise(rng, H, W, 2, 5) + .018 * noise(rng, H, W, 1.3, 1.3)
    rgb = np.array(base, float) * tone[..., None]
    brown = np.clip(1 - d / (22 + 10 * noise(rng, H, W, 30, 30)), 0, 1) ** 1.8 * (.34 if not faded else .18)
    rgb = rgb * (1 - brown[..., None] * np.array([.55, .72, .95]))
    for _ in range(3):                                             # foxing and a drip ring
        cx, cy, q = rng.uniform(.1, .9) * W, rng.uniform(.1, .9) * H, rng.uniform(14, 46)
        e = np.hypot(xx - cx, yy - cy) + 3 * noise(rng, H, W, 12, 12)
        rgb *= 1 - (np.clip(1 - np.abs(e - q) / 3.5, 0, 1) * .05 + np.clip(1 - e / q, 0, 1) * .035)[..., None] * np.array([.6, .9, 1.3])
    if fold:
        for pos, axis in ((H * rng.uniform(.47, .53), 0), (W * rng.uniform(.47, .53), 1)):
            e = (yy if axis == 0 else xx) - pos + 1.2 * noise(rng, H, W, 40, 40)
            rgb *= (1 - .07 * np.exp(-(e / 1.3) ** 2) + .05 * np.exp(-((e - 2.6) / 1.6) ** 2))[..., None]
    rgb *= (1 - .10 * np.clip(1 - d / 2.4, 0, 1))[..., None]
    if ruled:
        for y in range(pad + 92, H - pad - 20, 44):
            rgb *= (1 - .10 * np.exp(-((yy - y + .5 * noise(rng, H, W, 60, 60)) / .9) ** 2) * (d > 14))[..., None] * 1
    if frame:
        box = np.minimum.reduce([xx - pad, W - pad - xx, yy - pad, H - pad - yy])
        rough = np.clip(.7 + .5 * noise(rng, H, W, 6, 6), 0, 1)
        for at, wd, st in ((20, 2.2, .62), (27, .8, .5)):
            rgb *= (1 - st * rough * np.clip(wd - np.abs(box - at), 0, 1))[..., None] * 1
    save(rgba(rgb, a), name)

def shadow():
    a = np.zeros((128, 128)); a[24:104, 24:104] = 1
    save(rgba(np.zeros((128, 128, 3)), gaussian_filter(a, 9) * .62), 'shadow.png')

def pin(name, tone):
    n = 56; yy, xx = np.mgrid[0:n, 0:n].astype(float)
    c, r = n / 2 - 3, 14.
    d = np.hypot(xx - c, yy - c)
    a = np.clip(r - d + .5, 0, 1)
    z = np.sqrt(np.clip(1 - (d / r) ** 2, 0, 1))
    lit = .42 + .75 * np.clip((-(xx - c) * .5 - (yy - c) * .6) / r + z * .6, 0, 1.2)
    spec = np.exp(-(((xx - c + 4.6) ** 2 + (yy - c + 5.4) ** 2) / 7)) * 165
    ring = 1 - .35 * np.exp(-((d - 8.6) / 1.2) ** 2)
    rgb = np.array(tone) * (lit * ring)[..., None] + spec[..., None]
    sh = gaussian_filter(np.clip(r - np.hypot(xx - c - 5, yy - c - 7) + .5, 0, 1), 2.6) * .6
    save(rgba(rgb * a[..., None], np.maximum(a, sh * (1 - a))), name)

def seal(name, tone, pips, seed):
    rng = np.random.default_rng(seed)
    n = 176; yy, xx = np.mgrid[0:n, 0:n].astype(float)
    c = n / 2; ang = np.arctan2(yy - c, xx - c); d = np.hypot(xx - c, yy - c)
    wob = sum(rng.uniform(.6, 2.6) * np.sin(ang * f + rng.uniform(0, 6.28)) for f in (2, 3, 4, 5, 7))
    edge = 74 + wob
    a = np.clip(edge - d + .5, 0, 1)
    height = np.clip((edge - d) / 9, 0, 1) ** .6 * 9
    height -= 5 * np.clip((60 - d) / 3, 0, 1)                      # the pressed field, the word stands in it
    m = Image.new('L', (n * 4, n * 4), 0); q = ImageDraw.Draw(m)
    for i in range(3):                                             # three stars in the upper field, filled = difficulty
        x, y = c + (i - 1) * 27, c - 29 + abs(i - 1) * 5
        star = [(x + (12.5 if j % 2 == 0 else 5.2) * math.sin(j * math.pi / 5), y - (12.5 if j % 2 == 0 else 5.2) * math.cos(j * math.pi / 5)) for j in range(10)]
        if i < pips: q.polygon([(p * 4, o * 4) for p, o in star], fill=255)
        else: q.line([(p * 4, o * 4) for p, o in star + star[:1]], fill=120, width=7)
    height += np.array(m.resize((n, n), Image.LANCZOS)) / 255. * 4.5
    height += 1.1 * noise(rng, n, n, 12, 12) + .3 * noise(rng, n, n, 3, 3)
    height = gaussian_filter(height, 1.0)
    gy, gx = np.gradient(height)
    lit = np.clip(.80 - .34 * gx - .42 * gy, .28, 1.9)
    spec = np.clip(-(gx + gy) - .75, 0, 1) * 80
    rgb = np.array(tone) * lit[..., None] + spec[..., None]
    # the word's field, darker and flat
    word = np.exp(-(((yy - c - 14) / 17) ** 4)) * np.clip((58 - d) / 4, 0, 1)
    rgb *= (1 - .34 * word)[..., None]
    # the earned stars are gilded
    g = Image.new('L', (n * 4, n * 4), 0); gq = ImageDraw.Draw(g)
    for i in range(pips):
        x, y = c + (i - 1) * 27, c - 29 + abs(i - 1) * 5
        gq.polygon([((x + (12 if j % 2 == 0 else 5) * math.sin(j * math.pi / 5)) * 4, (y - (12 if j % 2 == 0 else 5) * math.cos(j * math.pi / 5)) * 4) for j in range(10)], fill=255)
    gold = np.array(g.resize((n, n), Image.LANCZOS))[..., None] / 255. * .85
    rgb = rgb * (1 - gold) + np.array((244, 214, 140)) * np.clip(lit, .75, 1.1)[..., None] * gold
    sh = gaussian_filter(np.roll(np.roll(a, 6, 0), 4, 1), 4) * .5
    save(rgba(rgb * a[..., None], np.maximum(a, sh * (1 - a))), name)

def stamp(name, tone, seed):
    """The rubbed frame of the TAKEN stamp, white: the window inks it and writes the word."""
    rng = np.random.default_rng(seed)
    W, H = 360, 124
    m = Image.new('L', (W * 2, H * 2), 0); q = ImageDraw.Draw(m)
    q.rounded_rectangle([12, 12, W * 2 - 12, H * 2 - 12], 26, outline=255, width=15); q.rounded_rectangle([36, 36, W * 2 - 36, H * 2 - 36], 14, outline=255, width=5)
    a = np.array(m.resize((W, H), Image.LANCZOS)) / 255.
    a *= np.clip(.95 + .9 * noise(rng, H, W, 7, 7) + .5 * noise(rng, H, W, 1.6, 1.6), .12, 1)
    save(rgba(np.ones((H, W, 3)) * np.array(tone), a * .95), name)

def guild(seed=71):
    """The guild's stamp on order slips: a merchant's scales in a beaded ring."""
    rng = np.random.default_rng(seed)
    n = 176; S = 4; m = Image.new('L', (n * S, n * S), 0); q = ImageDraw.Draw(m); c = n / 2
    for r, w in ((82, 4), (62, 2)): q.ellipse([(c - r) * S, (c - r) * S, (c + r) * S, (c + r) * S], outline=255, width=w * S)
    for i in range(28):
        g = i * math.tau / 28; dot(q, S, c + 72 * math.cos(g), c + 72 * math.sin(g), 3.1)
    line(q, S, [(c, c - 44), (c, c + 34)], 5); dot(q, S, c, c - 46, 6); poly(q, S, [(c - 18, c + 42), (c + 18, c + 42), (c + 9, c + 32), (c - 9, c + 32)])
    line(q, S, [(c - 38, c - 28), (c, c - 34), (c + 38, c - 28)], 4)
    for s in (-1, 1):
        x = c + s * 36
        line(q, S, [(x, c - 28), (x - 15, c + 6)], 2); line(q, S, [(x, c - 28), (x + 15, c + 6)], 2)
        q.pieslice([(x - 17) * S, (c - 9) * S, (x + 17) * S, (c + 21) * S], 0, 180, fill=255)
    a = np.array(m.resize((n, n), Image.LANCZOS)) / 255.
    a *= np.clip(.85 + .9 * noise(rng, n, n, 11, 11) + .4 * noise(rng, n, n, 2, 2), .1, 1)
    save(rgba(np.ones((n, n, 3)) * np.array((38, 74, 112)), a), 'guild.png')

def plaque(name, light, dark, seed):
    """A small wooden button, stretched by its middle (24 px ends)."""
    rng = np.random.default_rng(seed)
    W, H = 256, 60
    img = bevel(wood(rng, H, W, light, dark, knots=0), 6, 1.5, .5)
    m = Image.new('L', (W * 4, H * 4), 0); ImageDraw.Draw(m).rounded_rectangle([4, 4, W * 4 - 5, H * 4 - 5], 30, fill=255)
    save(rgba(img, np.array(m.resize((W, H), Image.LANCZOS)) / 255.), name)

if __name__ == '__main__':
    board('combat-board.jpg', (112, 84, 60), (44, 31, 23), (84, 55, 38), (30, 19, 14), 11)
    board('craft-board.jpg', (196, 150, 96), (120, 80, 44), (128, 88, 52), (62, 38, 22), 12)
    sign('combat-sign.png', (128, 52, 40), (62, 20, 17), 21, blades_and_skull)
    sign('craft-sign.png', (72, 104, 92), (28, 50, 46), 22, hammer_and_needle)
    for i in range(3):
        paper('poster%d.png' % (i + 1), 536, 536, (226, 200, 150), 31 + i, 1.15, frame=True)
        paper('slip%d.png' % (i + 1), 536, 536, (240, 231, 206), 41 + i, .55, ruled=True)
    paper('blank.png', 536, 536, (214, 205, 184), 51, .8, faded=True)
    paper('poster-large.png', 880, 1180, (228, 203, 154), 61, 1.2, frame=True)
    paper('slip-large.png', 880, 1180, (242, 233, 209), 62, .6, ruled=True)
    shadow(); pin('pin-iron.png', (112, 108, 104)); pin('pin-brass.png', (206, 158, 66))
    seal('seal0.png', (74, 122, 62), 1, 81); seal('seal1.png', (196, 122, 26), 2, 82); seal('seal2.png', (168, 26, 24), 3, 83)
    stamp('stamp.png', (255, 255, 255), 91); guild()
    plaque('button.png', (150, 104, 62), (92, 58, 34), 95)
    for i, (n, f) in enumerate((('sewing', e_sewing), ('foundry', e_foundry), ('alchemy', e_alchemy), ('shipbuilding', e_ship), ('mining', e_mining), ('lumber', e_lumber))):
        ink('craft-%s.png' % n, f, seed=100 + i)
