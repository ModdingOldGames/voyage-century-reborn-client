"""The companies' flags for their ships (Resources/OpenVCO/Companies): flag_<company>.png, the stern flag with the emblem, and
pennant_<company>.png, the long masthead pennant. The pennant's cloth narrows in the mesh (ShipFactory.CompanyFlag); its picture
runs from edge to edge and knows where the swallow tail is cut. Own work of the OpenVCO project, the emblems CC-BY-SA-4.0.
    python -I tools/company-art/make_flags.py <folder with emblem_*_1024.png>"""
import hashlib, os, re, sys
import numpy as np
from PIL import Image

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'Assets', 'OpenVCO', 'Resources', 'OpenVCO', 'Companies')
META = open(os.path.join(OUT, 'eic.png.meta'), encoding='utf-8').read()
CUT = .68  # where the tail begins; the same number as ShipFactory.TailCut
COLOURS = {'eic': ((30, 44, 78), (196, 180, 146)), 'astrolabe': ((26, 66, 48), (160, 126, 58)), 'blackpennant': ((24, 21, 25), (120, 26, 27))}


def save(rgb, name):
    Image.fromarray(rgb.clip(0, 255).astype('uint8'), 'RGB').save(os.path.join(OUT, name + '.png'), optimize=True)
    meta = re.sub(r'guid: \w+', 'guid: ' + hashlib.md5(('openvco-companies/' + name).encode()).hexdigest(), META)
    meta = re.sub(r'enableMipMap: \d', 'enableMipMap: 1', meta)
    with open(os.path.join(OUT, name + '.png.meta'), 'w', newline='\n') as f: f.write(meta)


def cloth(w, h, seed, folds):
    """Light on the folds, weave and wear."""
    rng = np.random.default_rng(seed); y, x = np.mgrid[0:h, 0:w] / np.array([h, w])[:, None, None]
    light = np.ones((h, w))
    for k in range(folds):
        d = (x - (k + rng.uniform(.2, .8)) / folds - rng.normal(0, .05) * y) * folds / rng.uniform(.35, .6)
        light += rng.uniform(.10, .22) * (np.exp(-d * d) - np.exp(-(d - 1.5) ** 2))
    spots = np.asarray(Image.fromarray(rng.random((9, 14)).astype('f')).resize((w, h), Image.BICUBIC))
    return (light + .22 * (spots - .5) + .07 * (rng.random((h, w)) - .5))[..., None]


for n, (key, (field, border)) in enumerate(COLOURS.items()):
    field, border = np.array(field, float), np.array(border, float)
    w, h = 384, 256
    y, x = np.mgrid[0:h, 0:w]; edge = np.minimum(np.minimum(x, w - 1 - x), np.minimum(y, h - 1 - y))
    img = np.where((edge < 17)[..., None], border, field)
    if key == 'eic':  # dark emblem: it stands on the cream cloth of the sails
        img = np.where((edge < 17)[..., None], field, border)
    e = Image.open(os.path.join(sys.argv[1], 'emblem_%s_1024.png' % key)).convert('RGBA')
    e = e.crop(e.getbbox()); k = 196 / max(e.size); e = np.asarray(e.resize((round(e.width * k), round(e.height * k)), Image.LANCZOS)).astype(float)
    t, l = (h - e.shape[0]) // 2, (w - e.shape[1]) // 2; a = e[..., 3:] / 255
    img[t:t + e.shape[0], l:l + e.shape[1]] = img[t:t + e.shape[0], l:l + e.shape[1]] * (1 - a) + e[..., :3] * .85 * a
    save(img * cloth(w, h, 40 + n, 5), 'flag_' + key)

    w, h = 512, 64
    y, x = np.mgrid[0:h, 0:w]; u, v = x / (w - 1), np.abs(y / (h - 1) - .5) * 2  # v 0 in the middle, 1 at the edge
    notch = np.clip((u - CUT) / (1 - CUT), 0, 1) * .8
    img = np.where(((v > .74) | (x < 9) | ((u > CUT - .02) & (v < notch + .22)))[..., None], border, field)
    save(img * cloth(w, h, 60 + n, 11), 'pennant_' + key)
