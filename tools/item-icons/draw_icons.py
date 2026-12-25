"""Bag pictures of articles that have neither a model of ours nor a fitting 0.70 picture: shapes built here from numbers,
so nothing is copied from anywhere. Called by item_icons.py; alone it writes the pictures large, to look at:

    python tools/item-icons/draw_icons.py <folder>
"""
import os, sys
import numpy as np
from PIL import Image
K = 256
# article -> picture. The squid is Goods IDName00003537, the yellow golem's stones IDName00001015.
DRAWN = {'IDName00003537': 'drawn_squid', 'IDName00001015': 'drawn_yellow-stones'}

def unit(v): return v / np.linalg.norm(v, axis=-1, keepdims=True)
def smin(a, b, k): h = np.clip(.5 + .5 * (b - a) / k, 0, 1); return b + (a - b) * h - k * h * (1 - h)
def noise(p, seed):
    """soft lumps: a sum of a few turned waves"""
    r = np.random.RandomState(seed); s = 0
    for f in (5, 9, 17, 31): s = s + np.sin((p @ unit(r.normal(size=3))) * f + r.rand() * 6) * np.sin((p @ unit(r.normal(size=3))) * f * 1.3 + r.rand() * 6) / f ** .5
    return s
def march(dist, paint, light=(-.45, .75, .6), shine=.35):
    y, x = np.mgrid[0:K, 0:K]; o = np.stack([(x + .5) / K * 2 - 1, 1 - (y + .5) / K * 2, np.full((K, K), 2.)], -1).reshape(-1, 3)
    d = np.array([0, 0, -1.]); t = np.zeros(len(o))
    for _ in range(90): t = np.minimum(t + dist(o + t[:, None] * d) * .8, 5)
    p = o + t[:, None] * d; hit = dist(p) < .012
    e = .006; n = unit(np.stack([dist(p + e * a) - dist(p - e * a) for a in np.eye(3)], -1) + 1e-9)
    L = unit(np.array(light)); dif = np.clip(n @ L, 0, 1); spec = np.clip(n @ unit(L + [0, 0, 1]), 0, 1) ** 28
    shade = np.ones(len(p))
    for s in (.05, .12, .22): shade -= .55 * np.clip(s - dist(p + n * s), 0, None) / s / 3 * 1.6
    c = paint(p, n) * (.28 + .85 * dif)[:, None] * np.clip(shade, .25, 1)[:, None] + shine * spec[:, None]
    return np.concatenate([np.clip(c, 0, 1), hit[:, None]], 1).reshape(K, K, 4)

def squid():
    a = np.radians(42); R = np.array([[np.cos(a), np.sin(a), 0], [-np.sin(a), np.cos(a), 0], [0, 0, 1]])   # u: along the body, tip up right
    r = np.random.RandomState(4); arms = []
    for i in range(7):                                    # arms fan out behind the head and curl
        w = (i - 3) / 3; long = i in (1, 5); q = [np.array([-.2, w * .10, .05 * (i % 2)])]; ang = np.pi + w * -.55; turn = w * .16 + (.1 if i % 2 else -.1)
        for k in range(8): ang += turn * (k / 4); q.append(q[-1] + np.array([np.cos(ang), np.sin(ang), 0]) * (.135 if long else .095))
        arms.append((q, long))
    def split(p): return p @ R.T
    def body(q):
        u = np.clip((q[:, 0] - .02) / .82, 0, 1); rad = .235 * np.sqrt(np.clip(1 - u ** 2.2, 0, 1)) + .01
        return np.hypot(np.hypot(q[:, 1], q[:, 2]) - 0, np.clip(-(q[:, 0] - .02), 0, None) + np.clip(q[:, 0] - .84, 0, None)) - rad
    def fins(q):
        u = (q[:, 0] - .62) / .27; half = .40 * np.clip(1 - np.abs(u) ** 1.5, 0, 1)
        return np.maximum(np.maximum(np.abs(q[:, 1]) - half, np.abs(q[:, 2]) - .03), np.abs(q[:, 0] - .62) - .27) * .6
    def head(q): return np.linalg.norm((q - [-.10, 0, .02]) * [1, 1.05, 1.1], axis=1) - .15
    def limbs(q):
        d = np.full(len(q), 9.)
        for pts, long in arms:
            for k in range(8):
                A, B = pts[k], pts[k + 1]; h = np.clip((q - A) @ (B - A) / ((B - A) @ (B - A)), 0, 1)
                w = .055 * (1 - (k + h) / 9.5) + (.028 * np.exp(-((k + h - 7.2) / .8) ** 2) if long else 0)
                d = np.minimum(d, np.linalg.norm(q - A - h[:, None] * (B - A), axis=1) - w)
        return d
    def dist(p):
        q = split(p); return smin(smin(np.minimum(body(q), fins(q)), head(q), .05), limbs(q), .03) * .75
    def paint(p, n):
        q = split(p); c = np.array([.80, .42, .36]) * np.ones((len(q), 1)); s = np.clip(noise(q * 3, 2) * 1.1, -.5, 1)[:, None]
        c = c * (1 - .28 * np.clip(s, 0, 1)) + .05; pale = np.clip(np.abs(q[:, 1]) / .24 - .25, 0, 1)[:, None] * (q[:, :1] > .02); c = c * (1 - .45 * pale) + np.array([.95, .78, .70]) * .45 * pale
        c = np.where((np.abs(q[:, 0] - .02) < .018)[:, None] & (np.abs(q[:, 1:2]) < .25), c * .55, c)
        for side in (-1, 1):
            e = np.hypot(q[:, 0] + .11, q[:, 1] - side * .085); c = np.where((e < .078)[:, None], [.93, .86, .62], c); c = np.where((e < .046)[:, None], [.03, .03, .05], c)
        return c
    return march(dist, paint)

def stones():
    r = np.random.RandomState(11); S = []
    for c, s in (((-.12, .22, -.15), .44), ((.42, .12, -.25), .33), ((.08, -.34, .22), .32), ((-.60, -.28, .1), .27), ((-.34, -.60, .2), .19), ((.60, -.48, .1), .24)):
        N = unit(r.normal(size=(26, 3))); S.append((np.array(c), N, s * r.uniform(.8, 1., 26)))
    def each(p): return np.stack([((p - c) @ N.T - h).max(1) for c, N, h in S], 1)
    def dist(p): return (each(p).min(1) - .012 * noise(p * 1.6, 7)) * .8
    def paint(p, n):
        s = noise(p * 1.4, 3); c = np.array([.47, .43, .37]) * np.ones((len(p), 1)); c = c * (1 + .16 * s)[:, None]
        tint = np.array([1, .88, 1.08, .94, 1.12, 1.03])[each(p).argmin(1)][:, None]; c = c * tint
        vein = np.abs(noise(p * 1.1, 9)) < .07; return np.where(vein[:, None], [.80, .62, .08], c)
    return march(dist, paint, shine=.05)

SHAPE = {'drawn_squid': squid, 'drawn_yellow-stones': stones}
def draw(name, out):
    p = os.path.join(out, name + '.png'); Image.fromarray((SHAPE[name]() * 255).round().astype('uint8')).save(p); return p

if __name__ == '__main__':
    from item_icons import icon
    for n in SHAPE: icon(draw(n, sys.argv[1])).save(os.path.join(sys.argv[1], n + '_32.png'))
