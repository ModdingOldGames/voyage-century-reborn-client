"""Pictures of the shipwright's window: the companies' badges, the boards of the five grades, the lock, the turning arrow and the
sky behind the ship. Own work of the OpenVCO project; the badges are the emblems of our companies (CC-BY-SA-4.0), the boards are
cut from the conversation window's own art. No 0.70, BBO or third-party material goes in.
    python -I tools/company-art/make_art.py <folder with emblem_*_256.png> [<folder with the Conversation art>]"""
import hashlib, os, re, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..')
RES = os.path.join(ROOT, 'Assets', 'OpenVCO', 'Resources', 'OpenVCO')
OUT = os.path.join(RES, 'Companies')
CONV = sys.argv[2] if len(sys.argv) > 2 else os.path.join(RES, 'Conversation')
META = open(os.path.join(CONV, 'tick.png.meta'), encoding='utf-8').read()
os.makedirs(OUT, exist_ok=True)

def save(img, name):
    img.save(os.path.join(OUT, name + '.png'), optimize=True)
    guid = hashlib.md5(('openvco-companies/' + name).encode()).hexdigest()
    with open(os.path.join(OUT, name + '.png.meta'), 'w', newline='\n') as f: f.write(re.sub(r'guid: \w+', 'guid: ' + guid, META))

def board(src, w, h, edge):
    """The wood of a wide board on another size: its edges stay, its two ends run into each other in the middle."""
    a = Image.open(os.path.join(CONV, src + '.png')).convert('RGBA')
    def end(x):
        out = Image.new('RGBA', (w, h))
        for s0, s1, t0, t1 in ((0, edge, 0, edge), (edge, a.height - edge, edge, h - edge), (a.height - edge, a.height, h - edge, h)):
            out.paste(a.crop((x, s0, x + w, s1)).resize((w, t1 - t0), Image.LANCZOS), (0, t0))
        return out
    ramp = np.clip((np.arange(w) - w * .3) / (w * .4), 0, 1) * 255
    return Image.composite(end(a.width - w), end(0), Image.fromarray(np.repeat(ramp[None], h, 0).astype('uint8')))

for key in ('eic', 'astrolabe', 'blackpennant'):
    save(Image.open(os.path.join(sys.argv[1], f'emblem_{key}_256.png')).convert('RGBA').resize((168, 168), Image.LANCZOS), key)
W, H, E = 405, 183, 30
for state in ('', '-lit', '-down'): save(board('half' + state, W, H, E), 'grade' + state)
off = board('half-off', W, H, E); lit = board('half-lit', W, H, E)
rim = Image.new('L', (W, H), 255); ImageDraw.Draw(rim).rounded_rectangle((13, 13, W - 14, H - 14), 14, fill=0)
gilt = off.copy(); gilt.paste(lit, (0, 0), rim.filter(ImageFilter.GaussianBlur(1.5)))
save(off, 'locked'); save(gilt, 'locked-lit'); save(off, 'locked-down')

K = 4
lock = Image.new('RGBA', (39 * K, 48 * K)); d = ImageDraw.Draw(lock); c = (178, 170, 150, 255)
d.arc((8 * K, 2 * K, 31 * K, 36 * K), 180, 360, fill=c, width=5 * K)
d.rectangle((8 * K, 18 * K, 13 * K - 1, 24 * K), fill=c); d.rectangle((26 * K, 18 * K, 31 * K - 1, 24 * K), fill=c)
d.rounded_rectangle((3 * K, 21 * K, 36 * K, 46 * K), 4 * K, fill=c)
d.ellipse((16 * K, 27 * K, 23 * K, 34 * K), fill=(30, 26, 20, 255)); d.rectangle((18 * K, 32 * K, 21 * K, 40 * K), fill=(30, 26, 20, 255))
save(lock.resize((39, 48), Image.LANCZOS), 'lock')
turn = Image.open(os.path.join(CONV, 'plate.png')).convert('RGBA').resize((60 * K, 60 * K), Image.LANCZOS)
ImageDraw.Draw(turn).polygon([(18 * K, 30 * K), (38 * K, 18 * K), (38 * K, 42 * K)], fill=(243, 207, 116, 255))
save(turn.resize((60, 60), Image.LANCZOS), 'turn')

y = np.linspace(0, 1, 230)[:, None]; stops = [0, .35, .62, .64, 1]
col = [(94, 132, 168), (134, 164, 188), (186, 200, 206), (92, 128, 153), (26, 56, 84)]
sky = np.stack([np.interp(y, stops, [q[i] for q in col]) for i in range(3)], -1)
save(Image.fromarray(np.repeat(sky, 16, 1).astype('uint8')), 'sky')
print(sum(os.path.getsize(os.path.join(OUT, f)) for f in os.listdir(OUT)) // 1024, 'KB', len(os.listdir(OUT)))
