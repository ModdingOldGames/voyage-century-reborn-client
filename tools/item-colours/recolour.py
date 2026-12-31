"""Colours of our own models for the pieces of the overland expeditions that have no model of their own.

    python tools/item-colours/recolour.py [--only OVR1102,...]

pieces.json says which piece wears which model in which colours. The script paints textures/<model>_c<n>.png from the
model's first picture: every named part gets its new colour and keeps the grain, the shadows and the wear of the original.
Then "ItemModelCheck textures" packs them and tools/item-icons draws the bag icons. All pictures are ours; no 0.70 pixel."""
import argparse, glob, json, os, shutil
import numpy as np
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
MODELS = os.path.join(HERE, '..', '..', 'Assets', 'StreamingAssets', 'ItemModels')
W = np.array([.299, .587, .114])

def parts(rgb):
    """The parts one can name by their colour in the original picture."""
    v = rgb.max(2); c = v - rgb.min(2); s = c / np.maximum(v, 1e-4); r, g, b = rgb[..., 0], rgb[..., 1], rgb[..., 2]; d = np.maximum(c, 1e-4)
    h = np.where(v == r, ((g - b) / d) % 6, np.where(v == g, (b - r) / d + 2, (r - g) / d + 4)) * 60
    skin = ((h < 24) | (h > 350)) & (s > .2) & (s < .56) & (v > .5)
    gold = (h > 32) & (h < 64) & (s > .5) & (v > .42)
    grey = s < .17
    return dict(all=np.ones_like(grey), skin=skin, gold=gold, grey=grey, white=(s < .32) & (v > .5), dark=v < .2, light=v > .45,
                red=((h < 13) | (h > 338)) & (s > .4), brown=(h >= 13) & (h < 62) & (s >= .17) & ~gold, green=(h >= 62) & (h < 190) & (s >= .17),
                blue=(h >= 160) & (h < 262) & (s >= .12), violet=(h >= 225) & (h <= 338) & (s >= .12), tan=(h >= 20) & (h < 62) & (s >= .1) & (v > .35))

def soften(x, r):
    fy, fx = np.fft.fftfreq(x.shape[0])[:, None], np.fft.rfftfreq(x.shape[1])[None]
    return np.fft.irfft2(np.fft.rfft2(x) * np.exp(-2 * (np.pi * r) ** 2 * (fx ** 2 + fy ** 2)), x.shape)

def strokes(shape, rng, along, across):
    """Noise drawn out into threads or hairs, about -1 to 1."""
    n = rng.normal(size=shape)
    for axis, length in ((0, along), (1, across)):
        n = sum(np.roll(n, k, axis) for k in range(length)) / length
    return n / (n.std() * 2.2 + 1e-6)

def cloth(lum, m, rule, rng):
    """Light and shade of a worn piece: the old picture multiplied, its folds a little deeper, threads, stains, dirt in the seams."""
    top = np.percentile(lum[m], 90); s = np.clip(lum / max(top, .05), 0, 1.25)
    s = np.clip(s, .02, None) ** np.clip(np.log(rule.get('Middle', .8)) / np.log(np.clip(np.median(s[m]), .05, .97)), .35, 1.1)     # a dark cloth painted light keeps soft shadows
    near = soften(lum, 5); s = s + (lum - near) / max(top, .12) * rule.get('Folds', .55) * min(1, top / .55)
    kind = rule.get('Cloth', 'wool')
    if kind == 'fur':
        hair = strokes(lum.shape, rng, 11, 2) * .6 + strokes(lum.shape, rng, 6, 1) * .35; lock = strokes(lum.shape, rng, 14, 7); s = (.5 + .35 * np.clip(s, 0, 1)) * (.85 + .5 * hair + .3 * lock)
    elif kind == 'plait':
        y, x = np.mgrid[0:lum.shape[0], 0:lum.shape[1]]; w = 13; row = (y // w) % 2; d = ((x + np.where(row, y % w, w - y % w)) % w) / w
        rib = np.minimum(d, 1 - d) * 2; s = (.45 + .5 * np.clip(s, 0, 1)) * (.62 + .5 * np.sqrt(rib)) * np.where((y % w) < 2, .62, 1) * (1 + .12 * strokes(lum.shape, rng, 6, 1))
    else:
        s = s * (1 + .10 * strokes(lum.shape, rng, 1, 5) + .10 * strokes(lum.shape, rng, 5, 1) + .05 * rng.normal(size=lum.shape))
    if 'Calm' in rule: broad = soften(s * m, 4) / np.maximum(soften(m.astype(float), 4), .05); s = np.where(m, broad + (s - broad) * rule['Calm'], s)
    stain = soften(rng.normal(size=lum.shape), 11); stain /= stain.std() * 2.2; spot = soften(rng.normal(size=lum.shape), 3); spot /= spot.std() * 2.2
    wear = rule.get('Wear', 1.0); s = s * (1 + wear * (.05 * stain + .02 * spot))
    dirt = np.clip((near - lum) / max(top, .12) * 1.6 * min(1, top / .55), 0, .35) + np.clip(-stain - .4, 0, .5) * .18
    return np.clip(s, .03, 1.12), np.clip(dirt * wear, 0, .5)

def paint(src, piece, body):
    im = Image.open(src).convert('RGB')
    if max(im.size) > 512: im = im.resize((512, 512), Image.LANCZOS)
    a = np.asarray(im).astype(float) / 255; H, B = a.shape[:2]
    for x0, y0, x1, y1, fx, fy in piece.get('Patch', []):          # a mark that belongs to another piece: covered with the wood beside it
        x0, x1, y0, y1 = int(x0 * B), int(x1 * B), int(y0 * H), int(y1 * H); fx, fy = int(fx * B), int(fy * H)
        a[y0:y1, x0:x1] = a[fy:fy + y1 - y0, fx:fx + x1 - x0]
    p = parts(a); lum = a @ W; free = np.ones(lum.shape, bool); out = a.copy()
    if body: free &= ~p['skin']
    masks = []
    for rule in piece['Paint']:
        m = free.copy()
        for name in rule['Part'].split('&'): m &= ~p[name[1:]] if name[0] == '!' else np.any([p[n] for n in name.split('|')], axis=0)
        if 'Box' in rule:
            x0, y0, x1, y1 = rule['Box']; k = np.zeros_like(m); k[int(y0 * H):int(y1 * H), int(x0 * B):int(x1 * B)] = True; m &= k
        if not m.any(): print('   nothing is', rule['Part'], 'in', os.path.basename(src)); continue
        free &= ~m; masks.append((rule, m))
    if any('Cloth' in r for r, _ in masks):                         # one stray pixel is no part: it goes to the part around it
        free = ~np.any([m for _, m in masks], axis=0)
        near = np.stack([soften(m.astype(float), 2.6) for _, m in masks] + [soften(free.astype(float), 2.6)]); win = near.argmax(0); mine = np.stack([m for _, m in masks] + [free]).argmax(0)
        lost = np.take_along_axis(near, mine[None], 0)[0] < .5
        win = np.where(lost, win, mine); masks = [(r, (win == i)) for i, (r, _) in enumerate(masks)]
    for rule, m in masks:
        if not m.any(): continue
        to = np.array([int(rule['To'][i:i + 2], 16) for i in (0, 2, 4)]) / 255
        soft = np.asarray(Image.fromarray((m * 255).astype('uint8')).filter(ImageFilter.GaussianBlur(.7))).astype(float)[..., None] / 255
        if 'Cloth' in rule:
            s, dirt = cloth(lum, m, rule, np.random.default_rng(piece['Model'] * 10 + piece['Color']))
            new = to * s[..., None]; new = new * (1 - dirt[..., None]) + np.array([.24, .19, .14]) * (.35 + .65 * s[..., None]) * dirt[..., None]
            out = out * (1 - soft) + np.clip(new, 0, 1) * soft; continue
        top = np.percentile(lum[m], 88); shade = (lum / max(top, .05)) ** rule.get('Depth', .85) * 1.12
        new = to * shade[..., None]; over = np.clip(new.max(2) - 1, 0, None)[..., None]; new = np.clip(new + over * .5, 0, 1)
        out = out * (1 - soft) + new * soft
    return Image.fromarray((np.clip(out, 0, 1) * 255).round().astype('uint8'))

def main():
    a = argparse.ArgumentParser(); a.add_argument('--only', default=''); only = [x for x in a.parse_args().only.split(',') if x]
    pieces = json.load(open(os.path.join(HERE, 'pieces.json'), encoding='utf-8')); seen = {}
    for key, piece in pieces.items():
        n = (piece['Model'], piece['Color'])
        if n in seen: raise SystemExit('%s and %s have the same colour %s' % (key, seen[n], n))
        seen[n] = key
        if only and key not in only: continue
        for model in [piece['Model']] + ([piece['ModelF']] if 'ModelF' in piece else []):
            folder = [d for d in glob.glob(os.path.join(MODELS, '%d_*' % model)) if os.path.isdir(d)][0]
            to = os.path.join(folder, 'textures', '%d_c%d.png' % (model, piece['Color']))
            info = os.path.join(folder, os.path.basename(folder) + '.json'); j = json.load(open(info, encoding='utf-8')); words = j.setdefault('colours', [])
            if os.path.exists(to) and not (len(words) > piece['Color'] and words[piece['Color']]): raise SystemExit('%s: %s is a colour of somebody else, take a free number' % (key, os.path.basename(to)))
            paint(os.path.join(folder, 'textures', '%d.png' % model), piece, 'Body' in piece.get('Kind', '')).save(to, optimize=True)
            glove = os.path.join(folder, 'textures', '%d_glove.png' % model)
            if os.path.exists(glove): shutil.copyfile(glove, glove.replace('_glove', '_glove_c%d' % piece['Color']))     # the leather stays as it is
            j['variants'] = len([f for f in os.listdir(os.path.join(folder, 'textures')) if f.endswith('.png') and 'glove' not in f])
            while len(words) <= piece['Color']: words.append('')
            words[piece['Color']] = piece['Words']
            json.dump(j, open(info, 'w', encoding='utf-8', newline='\n'), indent=2, ensure_ascii=False)
    print(len(seen), 'colours')

if __name__ == '__main__': main()
