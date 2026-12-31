"""Draws the wax seals of the Voyage Log's Achievements page. Everything is our own drawing, computed here.

A step just done gets a dark red seal, one paid from earlier voyages a dark blue one: an anchor pressed into wax with an uneven
rim, over two short ends of old gold ribbon. Soft edges, 192 pixels for a place of 48 (OpenVCO.UI.DeedSeal).

    python make_seals.py ../../Assets/StreamingAssets/OpenVCO
"""
import os
import sys

import numpy as np
from PIL import Image

OUT, OVER = 192, 4
N = OUT * OVER
UNIT = N / 48.0  # one pixel of the place of 48


def smooth(edge0, edge1, x):
    t = np.clip((x - edge0) / (edge1 - edge0), 0, 1)
    return t * t * (3 - 2 * t)


def blur(a, radius):
    """Three box blurs, close to a Gaussian; radius in places of 48."""
    r = max(1, int(radius * UNIT / 2))
    for _ in range(3):
        for axis in (0, 1):
            pad = [(0, 0), (0, 0)]
            pad[axis] = (r + 1, r)
            c = np.cumsum(np.pad(a, pad, mode="edge"), axis=axis)
            a = (np.take(c, range(2 * r + 1, c.shape[axis]), axis) - np.take(c, range(0, c.shape[axis] - 2 * r - 1), axis)) / (2 * r + 1)
    return a


def segment(x, y, ax, ay, bx, by):
    dx, dy = bx - ax, by - ay
    t = np.clip(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1)
    return np.hypot(x - ax - t * dx, y - ay - t * dy)


def polygon(x, y, points):
    """Signed distance to a polygon, negative inside."""
    d = np.full(x.shape, 1e9)
    inside = np.zeros(x.shape, bool)
    for (ax, ay), (bx, by) in zip(points, points[1:] + points[:1]):
        d = np.minimum(d, segment(x, y, ax, ay, bx, by))
        if ay != by:
            inside ^= ((ay > y) != (by > y)) & (x < (bx - ax) * (y - ay) / (by - ay) + ax)
    return np.where(inside, -d, d)


def anchor(x, y):
    """Signed distance to the anchor, centre 0,0, about 17 high, y downwards."""
    ring = np.abs(np.hypot(x, y + 7.1) - 1.75) - 0.75
    shank = segment(x, y, 0, -5.2, 0, 7.4) - 1.05
    stock = segment(x, y, -4.3, -3.2, 4.3, -3.2) - 0.95
    angle = np.arctan2(y - 0.4, x)
    arms = np.abs(np.hypot(x, y - 0.4) - 7.2) - (0.75 + 0.55 * np.sin(np.clip(angle, 0, np.pi)))
    arms = np.where((angle > 0.26) & (angle < np.pi - 0.26), arms, 1e9)
    left = polygon(x, y, [(-9.0, -0.6), (-9.3, 4.6), (-4.6, 3.0)])
    right = polygon(-x, y, [(-9.0, -0.6), (-9.3, 4.6), (-4.6, 3.0)])
    return np.minimum.reduce([ring, shank, stock, arms, left, right])


def over(rgb, alpha, colour, cover):
    """Lays a colour over the picture, straight alpha."""
    total = cover + alpha * (1 - cover)
    mix = (colour * cover[..., None] + rgb * (alpha * (1 - cover))[..., None]) / np.maximum(total, 1e-6)[..., None]
    return mix, total


def seal(wax, shine):
    y, x = np.mgrid[0:N, 0:N].astype(np.float64)
    x, y = (x + 0.5) / UNIT, (y + 0.5) / UNIT
    soft = 0.22
    grain = blur(np.random.default_rng(1652).normal(size=(N, N)), 0.5)
    grain /= grain.std()
    rgb, alpha = np.zeros((N, N, 3)), np.zeros((N, N))
    cx, cy = 24.0, 20.4

    # the ribbon: two ends that spread below the wax, each cut like a swallow's tail
    for side in (-1, 1):
        u, v = (x - cx) * side, y
        d = polygon(u, v, [(0.6, 30), (9.4, 29), (12.6, 45.2), (8.3, 43.0), (4.6, 46.6)])
        across = (u - 0.6 - (v - 30) * 0.24) / 8.4
        light = 0.80 + 0.22 * np.sin(across * 5.2 + (0.4 if side < 0 else 1.5)) + 0.03 * grain
        light = light * (1 - 0.35 * smooth(-1.1, -0.5, d)) + 0.10 * np.sin(u * 7.0)
        light *= 0.55 + 0.45 * smooth(35.5, 41.5, v)  # shadow of the wax
        rgb, alpha = over(rgb, alpha, np.array([176, 134, 58.0]) * light[..., None], smooth(soft, -soft, d))

    # the wax: a disc whose rim ran out unevenly under the stamp
    a = np.arctan2(y - cy, x - cx)
    rim = 17.6 + 0.62 * np.sin(2 * a + 0.7) + 0.50 * np.sin(3 * a + 2.1) + 0.42 * np.sin(5 * a + 4.0) + 0.26 * np.sin(8 * a + 1.2)
    d = np.hypot(x - cx, y - cy) - rim
    r = np.hypot(x - cx, y - cy)
    edge = 13.4 + 0.18 * np.sin(3 * a + 1)
    roll = np.sqrt(np.clip(1 - ((r - (edge + rim) / 2) / ((rim - edge) / 2 + 0.5)) ** 2, 0, 1))
    height = 2.3 * roll + 0.55 * smooth(edge + 0.6, edge - 1.2, r)
    figure = anchor((x - cx) / 1.12, (y - cy - 0.2) / 1.12) * 1.12
    height += 1.25 * smooth(0.45, -0.75, figure)
    height = blur(height, 0.35) + 0.014 * grain
    gy, gx = np.gradient(height, 1 / UNIT)
    normal = np.dstack([-gx, -gy, np.ones_like(gx)])
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    lamp = np.array([-0.52, -0.62, 0.59])
    half = lamp + np.array([0, 0, 1.0])
    half /= np.linalg.norm(half)
    diffuse = np.clip(normal @ lamp, 0, 1)
    gloss = np.clip(normal @ half, 0, 1)
    light = 0.34 + 1.12 * diffuse
    light *= 1 - 0.36 * blur((figure < 0.9).astype(float), 0.6) * smooth(0.0, 0.7, figure)  # the hollow around the anchor
    light *= 1 + 0.34 * smooth(0.2, -0.5, figure)
    light *= 1 - 0.45 * smooth(-1.6, 0.0, d)
    colour = np.array(wax, float) * light[..., None] + np.array(shine, float) * (0.5 * gloss ** 26)[..., None]
    glow = np.exp(-(((x - cx + 10.2) * 0.72 + (y - cy + 10.8) * 0.69) / 1.7) ** 2 - ((-(x - cx + 10.2) * 0.69 + (y - cy + 10.8) * 0.72) / 4.2) ** 2)
    colour += np.array(shine, float) * (0.42 * glow)[..., None]

    shadow = blur((np.hypot(x - cx - 0.5, y - cy - 1.0) - rim < 0).astype(float), 1.1) * 0.55
    rgb, alpha = over(rgb, alpha, np.array([8, 5, 4.0]), shadow)
    rgb, alpha = over(rgb, alpha, np.clip(colour, 0, 255), smooth(soft, -soft, d))

    # down to size with weighted colours, so no dark fringe comes in from what is clear
    small = lambda m: m.reshape(OUT, OVER, OUT, OVER, -1).mean(axis=(1, 3))
    cover = small(alpha)[..., 0]
    colour = small(rgb * alpha[..., None]) / np.maximum(cover, 1e-6)[..., None]
    colour[cover < 0.002] = np.array(wax, float) * 0.5
    return Image.fromarray(np.dstack([np.clip(colour, 0, 255), cover * 255]).round().astype(np.uint8), "RGBA")


if __name__ == "__main__":
    for name, wax, shine in (("seal-red.png", (112, 15, 16), (255, 190, 165)), ("seal-blue.png", (25, 42, 92), (186, 208, 250))):
        seal(wax, shine).save(os.path.join(sys.argv[1], name), optimize=True)
