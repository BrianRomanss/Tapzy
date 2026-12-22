"""
Snakes & Ladders backdrops (one for each board theme) and the hub icons of the two dice games, drawn in
code in the same flat, outlined style as draw_blade.py.

  python ArtPrompts/draw_snakes.py [folder]     writes into Assets/Tapzy/Resources/Art, or the folder given

- snakes_bg_jungle / _candy / _space / _desert   1080 x 2400, kept dark in the middle so the names and the die read well
- tile_snakes_ladders, tile_ludo                  512 x 512 hub icons
"""

import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

import draw_blade as b
from draw_blade import INK, S, disc, new, poly, pts, rgb, save, shrink

W, H = 1080, 2400


def gradient(stops):
    t = np.linspace(0, 1, H)
    rows = np.stack([np.interp(t, [s for s, _ in stops], [rgb(h)[i] for _, h in stops]) for i in range(3)], -1)
    return Image.fromarray(np.repeat(rows[:, None, :], W, 1).astype(np.uint8), "RGB").convert("RGBA")


class Layer:
    """Shapes drawn at twice the size and laid over a picture smoothly."""

    def __init__(self, im):
        self.im, self.top = im, Image.new("RGBA", (W * 2, H * 2), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.top)

    def poly(self, p, c):
        self.d.polygon([(x * 2, y * 2) for x, y in p], fill=c)

    def disc(self, x, y, r, c):
        self.d.ellipse([(x - r) * 2, (y - r) * 2, (x + r) * 2, (y + r) * 2], fill=c)

    def line(self, p, c, w):
        self.d.line([(x * 2, y * 2) for x, y in p], fill=c, width=int(w * 2), joint="curve")

    def done(self, blur=0):
        t = self.top.resize((W, H), Image.LANCZOS)
        self.im.alpha_composite(t.filter(ImageFilter.GaussianBlur(blur)) if blur else t)


def leaf(l, x, y, angle, length, width, colour, rib):
    a = math.radians(angle)
    at = lambda u, v: (x + math.cos(a) * u - math.sin(a) * v, y + math.sin(a) * u + math.cos(a) * v)
    side = [(length * t, width * math.sin(math.pi * t ** 0.8)) for t in np.linspace(0, 1, 24)]
    l.poly([at(u, v) for u, v in side] + [at(u, -v) for u, v in reversed(side)], colour)
    l.line([at(0, 0), at(length * 0.94, 0)], rib, 5)
    for t in (0.25, 0.42, 0.59, 0.75):
        w = width * math.sin(math.pi * t ** 0.8) * 0.75
        for s in (-1, 1):
            l.line([at(length * t, 0), at(length * (t + 0.11), s * w)], rib, 3)


def jungle():
    im = gradient([(0, "0E3B2E"), (0.3, "15513B"), (0.65, "0F3F30"), (1, "07231C")])
    rng = np.random.default_rng(4)
    l = Layer(im)
    for _ in range(26):  # far foliage
        x, y = rng.uniform(0, W), rng.choice([rng.uniform(0, 520), rng.uniform(1700, 2400)])
        leaf(l, x, y, rng.uniform(0, 360), rng.uniform(150, 260), rng.uniform(32, 55), rgb("1A5E45"), rgb("155039"))
    l.done(2)
    l = Layer(im)
    for x, drop in ((90, 470), (250, 300), (840, 330), (1000, 520)):  # vines
        p = [(x + 16 * math.sin(y / 46 + x), y) for y in range(-10, drop, 12)]
        l.line(p, rgb("0C3527"), 9)
        for i in range(5, len(p) - 2, 6):
            leaf(l, *p[i], 60 if i % 12 < 6 else 120, 52, 14, rgb("2B7D56"), rgb("1F6545"))
    for corner_x, side in ((-30, 1), (W + 30, -1)):  # big leaves reaching in from the corners
        for y, turn, size, c in ((-20, 62, 430, "1F6B4B"), (40, 32, 380, "2A8259"), (200, 6, 300, "1F6B4B"),
                                 (2420, -64, 480, "1F6B4B"), (2360, -34, 420, "2A8259"), (2200, -8, 320, "1B6146")):
            leaf(l, corner_x, y, turn if side > 0 else 180 - turn, size, size * 0.22, rgb(c), rgb("174F39"))
    l.done()
    return im


def candy():
    im = gradient([(0, "5B1E5E"), (0.35, "7A2A6B"), (0.7, "57205E"), (1, "381344")])
    rng = np.random.default_rng(9)
    l = Layer(im)
    for x, y, r in ((130, 210, 120), (960, 330, 90), (90, 2130, 110), (985, 2210, 150)):  # lollipops
        l.line([(x, y), (x + (60 if x < 500 else -60), y + r * 3.4)], rgb("F3D9E6", 110), 16)
        for i in range(12):
            a0 = i * math.pi / 6
            arm = [(x, y)] + [(x + math.cos(a0 + t * 1.3 + k * math.pi / 6) * r * t, y + math.sin(a0 + t * 1.3 + k * math.pi / 6) * r * t)
                              for k, ts in ((0, np.linspace(0, 1, 14)), (1, np.linspace(1, 0, 14))) for t in ts]
            l.poly(arm, rgb("E85D9E" if i % 2 else "F9C6DA"))
    for x, y, r, c in ((330, 110, 34, "4FC3E8"), (760, 150, 40, "FFC857"), (560, 60, 26, "8CE08A"), (330, 2290, 40, "FFC857"), (700, 2320, 34, "4FC3E8")):
        l.poly([(x - r * 2.1, y - r * 0.8), (x, y), (x - r * 2.1, y + r * 0.8)], rgb(c, 200))  # wrapped sweets
        l.poly([(x + r * 2.1, y - r * 0.8), (x, y), (x + r * 2.1, y + r * 0.8)], rgb(c, 200))
        l.disc(x, y, r, rgb(c))
        l.disc(x - r * 0.3, y - r * 0.3, r * 0.3, rgb("FFFFFF", 150))
    for _ in range(90):  # sprinkles
        x, y, a = rng.uniform(0, W), rng.uniform(0, H), rng.uniform(0, 3.14)
        c = rng.choice(["F9C6DA", "FFC857", "4FC3E8", "8CE08A"])
        l.line([(x, y), (x + math.cos(a) * 20, y + math.sin(a) * 20)], rgb(c, 90), 7)
    l.done()
    return im


def space():
    im = gradient([(0, "0B0B2A"), (0.4, "1B1650"), (0.75, "141040"), (1, "07071E")])
    rng = np.random.default_rng(2)
    l = Layer(im)
    for x, y, r, c in ((200, 300, 300, "5A2A9C"), (900, 500, 260, "24489C"), (800, 2050, 340, "5A2A9C"), (150, 1900, 260, "1F5C8C")):
        l.disc(x, y, r, rgb(c, 80))
    l.done(90)
    l = Layer(im)
    for _ in range(190):
        x, y, r = rng.uniform(0, W), rng.uniform(0, H), rng.choice([1.6, 2.2, 3.4])
        l.disc(x, y, r, rgb("FFFFFF", int(rng.uniform(90, 230))))
    for x, y, r in ((420, 150, 20), (80, 700, 15), (960, 1750, 20), (300, 2230, 16)):
        l.poly([(x, y - r), (x + r * .22, y - r * .22), (x + r, y), (x + r * .22, y + r * .22), (x, y + r), (x - r * .22, y + r * .22), (x - r, y), (x - r * .22, y - r * .22)], rgb("FFF3C4"))
    # a ringed planet, a moon, a big world rising at the bottom
    px, py, r = 170, 260, 105
    ring = lambda t0, t1, k: [(px + math.cos(t) * r * k * math.cos(-.35) - math.sin(t) * r * k * .28 * math.sin(-.35),
                               py + math.cos(t) * r * k * math.sin(-.35) + math.sin(t) * r * k * .28 * math.cos(-.35)) for t in np.linspace(t0, t1, 60)]
    l.line(ring(math.pi, 2 * math.pi, 1.75), rgb("F2C185"), 17)
    l.disc(px, py, r, rgb("E8895A"))
    for dy, h in ((-38, 9), (-6, 13), (34, 10)):
        half = math.sqrt(r * r - dy * dy) - 3
        l.line([(px - half, py + dy), (px + half, py + dy)], rgb("CC6B45"), h)
    l.line(ring(0, math.pi, 1.75), rgb("F2C185"), 17)
    l.disc(930, 190, 58, rgb("C9CCE6"))
    for dx, dy, k in ((-18, -14, 13), (20, 8, 17), (-10, 28, 8)):
        l.disc(930 + dx, 190 + dy, k, rgb("A4A8CC"))
    l.disc(540, 3150, 900, rgb("2D3FA3"))
    l.disc(500, 3190, 900, rgb("25348C"))
    l.done()
    return im


def desert():
    im = gradient([(0, "3A1D4E"), (0.22, "7A3352"), (0.45, "A3503F"), (0.62, "6E3440"), (1, "2E1626")])
    rng = np.random.default_rng(6)
    l = Layer(im)
    l.disc(800, 260, 150, rgb("FFD27A", 40))
    l.disc(800, 260, 112, rgb("FFD27A"))
    for _ in range(40):
        l.disc(rng.uniform(0, W), rng.uniform(0, 380), rng.uniform(1.5, 3), rgb("FFF1D0", 170))
    dune = lambda base, amp, k, ph, c: l.poly([(0, H), *[(x, base + amp * math.sin(x / k + ph)) for x in range(0, W + 9, 9)], (W, H)], rgb(c))
    dune(1560, 60, 210, 0.4, "7C3B44")
    dune(1800, 70, 260, 2.4, "5F2C3C")

    def cactus(x, y, k, c):
        l.line([(x, y), (x, y - 330 * k)], rgb(c), 74 * k)
        l.disc(x, y - 330 * k, 37 * k, rgb(c))
        for s, h, up in ((-1, 150, 120), (1, 200, 90)):
            p = [(x, y - h * k), (x + s * 95 * k, y - h * k), (x + s * 95 * k, y - (h + up) * k)]
            l.line(p, rgb(c), 46 * k)
            for q in p[1:]:
                l.disc(*q, 23 * k, rgb(c))

    cactus(130, 1890, 0.8, "46223A")
    cactus(960, 1880, 0.62, "46223A")
    dune(2090, 60, 300, 4.2, "472036")
    cactus(940, 2230, 1.0, "2C1428")
    dune(2210, 40, 240, 1.0, "2C1428")
    l.done()
    return im


# ---------------------------------------------------------------- hub icons

def die(im, x, y, size, angle, value):
    face, d = new(160, 160)
    d.rounded_rectangle([10 * S, 10 * S, 150 * S, 150 * S], 32 * S, fill=rgb("D5D8E6"), outline=INK, width=9 * S)
    d.rounded_rectangle([18 * S, 18 * S, 138 * S, 136 * S], 26 * S, fill=rgb("FFFFFF"))
    d.rounded_rectangle([10 * S, 10 * S, 150 * S, 150 * S], 32 * S, outline=INK, width=9 * S)
    spots = {5: [(-1, -1), (1, -1), (0, 0), (-1, 1), (1, 1)], 6: [(-1, -1), (1, -1), (-1, 0), (1, 0), (-1, 1), (1, 1)]}[value]
    for u, v in spots:
        disc(d, 80 + u * 32, 80 + v * 32, 12, INK)
    s = shrink(face).resize((size, size), Image.LANCZOS).rotate(angle, Image.BICUBIC, expand=True)
    im.alpha_composite(s, (int(x - s.width / 2), int(y - s.height / 2)))


def tile_snakes():
    im, d = new(512, 512)
    # the ladder, leaning right
    foot, top, half = (118, 464), (326, 44), 46
    ux, uy = top[0] - foot[0], top[1] - foot[1]
    n = math.hypot(ux, uy)
    ux, uy = ux / n, uy / n
    at = lambda t, v: (foot[0] + ux * t - uy * v, foot[1] + uy * t + ux * v)
    for ink, w in ((INK, 34), (rgb("FFC857"), 17)):
        for t in np.arange(50, n - 20, 74):
            d.line(pts([at(t, -half), at(t, half)]), fill=ink if ink == INK else rgb("E39A2B"), width=int((w - 4) * S))
        for v in (-half, half):
            a, z = at(0, v), at(n, v)
            d.line(pts([a, z]), fill=ink, width=w * S)
            for q in (a, z):
                disc(d, *q, w / 2, ink)
    # the snake, winding over it
    path = [(70 + 370 * t + 22 * math.sin(t * 5), 118 + 300 * t + 82 * math.sin(t * 8.2 + 0.2) * (0.55 + 0.45 * math.sin(math.pi * t))) for t in np.linspace(0, 1, 170)]
    width = lambda t: 34 - 25 * max(0, t - 0.45) / 0.55
    for grow, pick in ((9, lambda i: INK), (0, lambda i: rgb("9B51E0") if (i // 12) % 2 else rgb("B978F2"))):
        for i in range(len(path) - 1, -1, -1):
            disc(d, *path[i], width(i / len(path)) + grow, pick(i))
    hx, hy = path[0]
    d.line(pts([(hx - 40, hy + 26), (hx - 58, hy + 52)]), fill=INK, width=15 * S)
    d.line(pts([(hx - 40, hy + 26), (hx - 56, hy + 49)]), fill=rgb("FF4D5E"), width=7 * S)
    disc(d, hx, hy, 58, INK)
    disc(d, hx, hy, 49, rgb("B978F2"))
    for s in (-1, 1):
        disc(d, hx + s * 24 + 2, hy - 20, 20, rgb("FFFFFF"), 6)
        disc(d, hx + s * 24 - 2, hy - 15, 9, INK)
    d.arc([(hx - 26) * S, (hy - 4) * S, (hx + 24) * S, (hy + 34) * S], 20, 150, fill=INK, width=7 * S)
    out = shrink(im)
    die(out, 408, 104, 150, -14, 5)
    save(out, "tile_snakes_ladders")


def tile_ludo():
    im, d = new(512, 512)
    box = lambda x0, y0, x1, y1, r, f, w=0: d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], r * S, fill=f, outline=INK if w else None, width=int(w * S))
    box(26, 26, 486, 486, 58, rgb("FFFFFF"), 13)
    colours = {(0, 0): "FF4D7D", (1, 0): "4CC25A", (0, 1): "35B8F0", (1, 1): "FFC233"}
    for (i, j), c in colours.items():
        x, y = 48 + i * 256, 48 + j * 256
        box(x, y, x + 160, y + 160, 34, rgb(c), 9)
        disc(d, x + 80, y + 80, 48, rgb("FFFFFF"), 7)
        disc(d, x + 80, y + 80, 24, rgb(c), 6)
    m = 256
    for a, c in ((-90, "4CC25A"), (0, "FFC233"), (90, "35B8F0"), (180, "FF4D7D")):  # the four home runs meet in the middle
        t = math.radians(a)
        q = lambda u, v: (m + math.cos(t) * u - math.sin(t) * v, m + math.sin(t) * u + math.cos(t) * v)
        poly(d, [q(52, -20), q(194, -20), q(194, 20), q(52, 20)], rgb(c), 6)
        poly(d, [q(0, 0), q(52, -52), q(52, 52)], rgb(c), 7)
    out = shrink(im)
    die(out, 256, 256, 218, 12, 6)
    save(out, "tile_ludo")


if __name__ == "__main__":
    if len(sys.argv) > 1:
        b.ART = Path(sys.argv[1])
    for f in (jungle, candy, space, desert):
        save(f().convert("RGB"), "snakes_bg_" + f.__name__)
    tile_snakes()
    tile_ludo()
