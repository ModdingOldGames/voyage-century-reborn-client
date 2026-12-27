"""Weathers the painted sheets of the companies' sail cloths (docs/item-models.md, "Company ships"): duller and darker colours,
soft folds, creases, bleached ridges and stains, drawn from noise. Everything is ours; the badge keeps its own colours, only
its folds and wear are the cloth's.

  python -I age_sails.py <folder with the clean sheets> <ItemModels/sails>

The whole square sail, small, is also the cloth of the ship on the world map (Resources/OpenVCO/Companies/map_<company>.png).
"""
import glob, hashlib, os, re, sys
import numpy as np
from PIL import Image

# Part of the cloth and its mean colour; ours, set in the game against the approved pictures and the companies' coats.
CLOTHS = {
    2990001: [("cream", (158, 141, 109)), ("blue", (22, 33, 58))],
    2990002: [("all", (22, 52, 37))],
    2990003: [("all", (70, 15, 14))],
}
PALE = {2990001: (174, 162, 136), 2990002: (74, 86, 62), 2990003: (106, 52, 41)}  # where sun and salt took the dye


COMPANIES = {2990001: "eic", 2990002: "astrolabe", 2990003: "blackpennant"}
RESOURCES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "OpenVCO", "Resources", "OpenVCO", "Companies")


def map_cloth(sheet, cloth):
    """The first cell, the plain square sail without damage, at the world map's size."""
    name, cell = "map_" + COMPANIES[cloth], round(sheet.width / 3)
    sheet.convert("RGB").crop((2, 2, cell - 2, cell - 2)).resize((128, 128), Image.LANCZOS).save(os.path.join(RESOURCES, name + ".png"), optimize=True)
    with open(os.path.join(RESOURCES, "flag_eic.png.meta"), encoding="utf-8") as f:
        meta = f.read()
    with open(os.path.join(RESOURCES, name + ".png.meta"), "w", newline="\n") as f:
        f.write(re.sub(r"guid: \w+", "guid: " + hashlib.md5(("openvco-companies/" + name).encode()).hexdigest(), meta))


def noise(rng, w, h, nx, ny):
    """Soft noise from 0 to 1 with nx by ny spots."""
    small = Image.fromarray(rng.random((ny + 2, nx + 2)).astype("f"))
    n = np.asarray(small.resize((w, h), Image.BICUBIC))
    return (n - n.min()) / (n.max() - n.min())


def wear(seed, w, h):
    """Light of the folds (about 1) and bleaching (0 to 1) of one cell."""
    rng = np.random.default_rng(seed)
    y, x = np.mgrid[0:h, 0:w] / np.array([h, w])[:, None, None]
    light = np.zeros((h, w))
    for _ in range(9):  # folds hang from the yard, spread and fade downwards
        at, lean, width, deep = rng.random(), rng.normal(0, .16), rng.uniform(.018, .05), rng.uniform(.10, .24)
        d = (x - at - lean * y) / (width * (1 + y))
        light += deep * (np.exp(-d * d) - .9 * np.exp(-(d - 1.6) ** 2)) * (1 - .55 * y)
    for _ in range(5):  # creases across, where the sail was furled
        at, lean = rng.random(), rng.normal(0, .06)
        d = (y - at - lean * x - .02 * np.sin(x * 9 + at * 20)) / .012
        light += .10 * (np.exp(-d * d) - np.exp(-(d - 1.8) ** 2))
    light += .30 * (noise(rng, w, h, 5, 5) - .5) + .16 * (noise(rng, w, h, 17, 17) - .5)
    light += .10 * (rng.random((h, w)) - .5)  # weave
    pale = np.clip(noise(rng, w, h, 7, 9) * .6 + noise(rng, w, h, 24, 30) * .5 - .62, 0, 1) * .9
    return np.clip(1 + light, .45, 1.5), np.clip(pale + np.clip(light - .16, 0, 1) * .5, 0, .32)


def cells(size):
    third, sixth = size / 3, size / 6
    for row, (top, high) in enumerate(((0, third), (third, third), (2 * third, sixth), (2 * third + sixth, sixth))):
        for col in range(3):
            yield row, slice(round(top), round(top + high)), slice(round(col * third), round((col + 1) * third))


def age(path, clean):
    cloth = int(os.path.basename(path)[:7])
    img = np.asarray(Image.open(path).convert("RGBA")).astype(float)
    rgb, plain = img[..., :3], np.asarray(Image.open(clean).convert("RGBA")).astype(float)[..., :3]
    badge = np.clip((np.abs(rgb - plain).max(-1) - 6) / 18, 0, 1)[..., None]
    out = np.zeros_like(rgb)
    top = np.s_[:round(img.shape[0] / 3), :round(img.shape[1] / 3)]  # the whole sail, damage 0, sets the scale
    for part, colour in CLOTHS[cloth]:
        blue = plain[..., 2] > plain[..., 0]
        mask = blue if part == "blue" else ~blue if part == "cream" else np.ones(blue.shape, bool)
        scale = np.array(colour) / plain[top][mask[top]].mean(0)
        out[mask] = (plain * scale)[mask]
    out = out * (1 - badge) + rgb * .7 * badge
    for row, ys, xs in cells(img.shape[0]):
        # one cloth, one pattern: the damaged sail is the same sail
        light, pale = wear(cloth * 10 + (row > 1), xs.stop - xs.start, ys.stop - ys.start)
        c = out[ys, xs]
        pale = pale * (1 - .7 * badge[ys, xs, 0])
        c = c * (1 - pale[..., None]) + np.array(PALE[cloth]) * pale[..., None]
        out[ys, xs] = c * light[..., None]
    return Image.fromarray(np.dstack([out.clip(0, 255), img[..., 3]]).round().astype("uint8"), "RGBA")


if __name__ == "__main__":
    source, target = sys.argv[1:3]
    for path in sorted(glob.glob(os.path.join(source, "299000?*.png"))):
        name = os.path.basename(path)
        folder = glob.glob(os.path.join(target, name[:7] + "_*"))[0]
        sheet = age(path, os.path.join(source, name[:7] + ".png"))
        sheet.save(os.path.join(folder, "textures", name), optimize=True)
        if name == name[:7] + ".png":
            map_cloth(sheet, int(name[:7]))
        print(name)
