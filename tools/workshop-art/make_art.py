"""Pictures of the Workshop window: its icon for the Command window and the shortcut bar, and the two marks of its list.
Own work of the OpenVCO project under the client's licence; no 0.70, BBO or third-party material goes in.
    python tools/workshop-art/make_art.py"""
import hashlib, os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
OUT = os.path.join(ROOT, 'Assets', 'OpenVCO', 'Resources', 'OpenVCO', 'Workshop')
META = open(os.path.join(ROOT, 'Assets', 'OpenVCO', 'Resources', 'OpenVCO', 'BountyBoard', 'craft-foundry.png.meta'), encoding='utf-8').read()

def save(img, name):
    os.makedirs(OUT, exist_ok=True)
    img.save(os.path.join(OUT, name), optimize=True)
    guid = hashlib.md5(('openvco-workshop/' + name).encode()).hexdigest()
    lines = ['guid: ' + guid if l.startswith('guid: ') else l for l in META.split('\n')]
    with open(os.path.join(OUT, name + '.meta'), 'w', newline='\n') as f: f.write('\n'.join(lines))

def rot(points, deg, cx, cy):
    a = np.radians(deg); c, s = np.cos(a), np.sin(a)
    return [(cx + (x - cx) * c - (y - cy) * s, cy + (x - cx) * s + (y - cy) * c) for x, y in points]

def layer(n, k, polys, light, dark):
    """A shape lit from the top left: a gradient fill, a bright upper edge, a dark outline."""
    m = Image.new('L', (n * k, n * k), 0); d = ImageDraw.Draw(m)
    for p in polys: d.polygon([(x * k, y * k) for x, y in p], fill=255)
    a = np.array(m) / 255.
    ys, xs = np.mgrid[0:n * k, 0:n * k] / (n * k)
    t = np.clip((xs + ys) / 2 * 1.5 - .25, 0, 1)[..., None]
    rgb = np.array(light) * (1 - t) + np.array(dark) * t
    soft = np.array(m.filter(ImageFilter.GaussianBlur(k * 1.1))) / 255.
    edge = np.roll(np.roll(soft, k, 0), k, 1) - np.roll(np.roll(soft, -k, 0), -k, 1)
    rgb = np.clip(rgb * (1 - .75 * edge[..., None]), 0, 255)
    shape = Image.fromarray(np.dstack([rgb, a * 255]).astype('uint8'), 'RGBA')
    rim = m.filter(ImageFilter.MaxFilter(2 * k + 1))
    under = Image.new('RGBA', m.size, (24, 12, 5, 0)); under.putalpha(rim)
    return Image.alpha_composite(under, shape)

def icon(n=64, k=8):
    rng = np.random.default_rng(12)
    ys, xs = np.mgrid[0:n * k, 0:n * k] / k
    grain = np.sin(ys * 1.9 + np.sin(xs * .11) * 2.4 + rng.random() * 6) * .5 + np.sin(ys * 5.3 + xs * .05) * .3
    glow = np.clip(1 - np.hypot(xs - 32, ys - 36) / 42, 0, 1)
    ground = np.array((74, 42, 20)) * (1 + .13 * grain)[..., None] + np.array((120, 58, 14)) * (glow ** 1.6)[..., None]
    img = Image.fromarray(np.dstack([np.clip(ground, 0, 255), np.full(xs.shape, 255)]).astype('uint8'), 'RGBA')
    d = ImageDraw.Draw(img)
    for w, c in ((3.2, (26, 13, 4)), (2.4, (190, 142, 52)), (.9, (92, 56, 18))): d.rectangle([0, 0, n * k - 1, n * k - 1], outline=c + (255,), width=int(w * k))
    anvil = [(10, 35), (20, 33), (54, 33), (54, 39), (43, 43), (39, 48), (46, 53), (46, 57), (19, 57), (19, 53), (26, 48), (23, 42), (14, 40)]
    img = Image.alpha_composite(img, layer(n, k, [anvil], (182, 188, 196), (66, 70, 80)))
    t = lambda p: rot(p, -32, 34, 20)
    img = Image.alpha_composite(img, layer(n, k, [t([(38, 17.4), (60, 17.4), (60, 22), (38, 22)])], (214, 150, 84), (120, 70, 32)))
    img = Image.alpha_composite(img, layer(n, k, [t([(22, 11), (40, 11), (40, 28), (22, 28), (19, 24), (19, 15)])], (222, 226, 232), (96, 100, 112)))
    d = ImageDraw.Draw(img)
    for x0, y0, x1, y1 in ((15, 29, 9, 24), (19, 27, 15, 20), (13, 32, 6, 31)): d.line([x0 * k, y0 * k, x1 * k, y1 * k], fill=(255, 208, 92, 255), width=int(1.3 * k))
    return img.resize((n, n), Image.LANCZOS)

def lack(n=48, k=8):
    m = Image.new('RGBA', (n * k, n * k)); d = ImageDraw.Draw(m)
    d.ellipse([3 * k, 3 * k, 45 * k, 45 * k], fill=(222, 146, 30, 255), outline=(60, 30, 6, 255), width=3 * k)
    d.rounded_rectangle([21 * k, 10 * k, 27 * k, 28 * k], 2 * k, fill=(40, 20, 4, 255)); d.ellipse([20.5 * k, 31 * k, 27.5 * k, 38 * k], fill=(40, 20, 4, 255))
    return m.resize((n, n), Image.LANCZOS)

def drawing(n=48, k=8):
    m = Image.new('RGBA', (n * k, n * k)); d = ImageDraw.Draw(m)
    d.rectangle([10 * k, 6 * k, 38 * k, 42 * k], fill=(230, 210, 162, 255), outline=(70, 45, 18, 255), width=3 * k)
    for y in (16, 24, 32): d.line([16 * k, y * k, 32 * k, y * k], fill=(90, 60, 30, 255), width=3 * k)
    return m.resize((n, n), Image.LANCZOS)

if __name__ == '__main__':
    save(icon(), 'workshop.png'); save(lack(), 'mark-lack.png'); save(drawing(), 'mark-drawing.png')
