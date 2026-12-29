"""
Bubble Pop's level map: five worlds stacked from the beach up to space, drawn in code in the hub icons' style.

  python ArtPrompts/draw_bubble_map.py [folder]     writes into Assets/Tapzy/Resources/Art, or the folder given

- bubble_world_1 ... _5   1080 x 2280 each: 12 levels, 190 apart, the first 150 above the bottom (BubbleMap.cs lays the path).
  Each world's lower edge is drawn over the colour the one below ends in, so they join without a line.
  The path swings 285 to each side of the middle. That leaves the free places SLOTS for the big things; the first one,
  low on the left, is for the world's name.
- bubble_step   64 x 64     one dot of the path, tinted by the game
- bubble_node   176 x 176   a level's button, white so the game can colour it
- bubble_star   128 x 128   an outlined star, tinted gold or grey
- bubble_pin    136 x 168   the frame round the player's face; its tip is the middle of the lower edge
"""

import math
import sys
from multiprocessing import Pool
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART = Path(__file__).resolve().parent.parent / "Assets" / "Tapzy" / "Resources" / "Art"
W, H, K = 1080, 2280, 2
INK = (22, 16, 30, 255)
A, B, C = (850, 1370), (225, 800), (850, 235)  # the middles of the free places
TOPS = ["F6D08A", "5FBF5B", "9CCBF2", "4C5FC4", "140F3C"]  # the colour each world ends in at its top


def rgb(h, a=255):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


def path_x(i):
    return W / 2 + 285 * math.sin((i + 0.5) * math.pi / 3)


class Pic:
    def __init__(self, stops):
        t = np.linspace(0, 1, H)
        rows = np.stack([np.interp(t, [s for s, _ in stops], [rgb(h)[i] for _, h in stops]) for i in range(3)], -1)
        self.im = Image.fromarray(np.repeat(rows[:, None, :], W, 1).astype(np.uint8), "RGB").convert("RGBA")
        self.start()

    def start(self):
        self.top = Image.new("RGBA", (W * K, H * K), (0, 0, 0, 0))
        self.d = ImageDraw.Draw(self.top)

    def flush(self, blur=0):
        # premultiplied, so soft and see-through edges don't turn grey
        px = np.asarray(self.top).astype(np.float32) / 255
        px[..., :3] *= px[..., 3:]
        px = px.reshape(H, K, W, K, 4).mean((1, 3))
        if blur:
            soft = Image.fromarray((px * 255 + 0.5).astype(np.uint8), "RGBA").filter(ImageFilter.GaussianBlur(blur))
            px = np.asarray(soft).astype(np.float32) / 255
        base = np.asarray(self.im).astype(np.float32)[..., :3] / 255
        out = base * (1 - px[..., 3:]) + px[..., :3]
        self.im = Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8), "RGB").convert("RGBA")
        self.start()

    def poly(self, p, c, line=0):
        q = [(x * K, y * K) for x, y in p]
        if c:
            self.d.polygon(q, fill=c)
        if line:
            self.d.line(q + q[:2], fill=INK, width=int(line * K), joint="curve")

    def disc(self, x, y, r, c, line=0, squash=1.0):
        self.d.ellipse([(x - r) * K, (y - r * squash) * K, (x + r) * K, (y + r * squash) * K], fill=c, outline=INK if line else None, width=int(line * K))

    def line(self, p, c, w):
        self.d.line([(x * K, y * K) for x, y in p], fill=c, width=int(w * K), joint="curve")
        for x, y in (p[0], p[-1]):
            self.disc(x, y, w / 2, c)

    def inked(self, p, c, w, line=8):
        self.line(p, INK, w + line * 2)
        self.line(p, c, w)

    def blob(self, discs, c, line=8, shade=None):
        """Overlapping circles read as one outlined shape: a cloud, a bush, a tree top."""
        for x, y, r in discs:
            self.disc(x, y, r + line, INK)
        for x, y, r in discs:
            self.disc(x, y, r, shade or c)
        if shade:
            for x, y, r in discs:
                self.disc(x - r * 0.1, y - r * 0.14, r * 0.86, c)

    def edge(self, below, c, wave, lip=None):
        """The world's lower edge: what lies under it shows the colour the world below ends in."""
        top = [(x, H - 70 + wave(x)) for x in range(-10, W + 20, 10)]
        self.poly([(-10, H + 10), *top, (W + 10, H + 10)], below)
        if lip:
            self.line(top, lip, 14)


def bumps(n, h, ph=0.0):
    """A scalloped edge, for bushes, snow and clouds."""
    return lambda x: -abs(math.sin((x / W + ph) * math.pi * n)) * h


def scatter(rng, n, keep=145):
    """Places clear of the path and of the four free slots."""
    out = []
    while len(out) < n:
        x, y = rng.uniform(20, W - 20), rng.uniform(60, H - 130)
        i = (H - y - 150) / 190
        if abs(x - path_x(i)) < keep + 30 or any(abs(x - sx) < 250 and abs(y - sy) < 190 for sx, sy in (A, B, C, (290, 1940))):
            continue
        if all(math.hypot(x - u, y - v) > 90 for u, v in out):
            out.append((x, y))
    return out


# ---------------------------------------------------------------- the five worlds

def beach():
    p = Pic([(0, TOPS[0]), (0.5, "F8D898"), (1, "F3C77F")])
    rng = np.random.default_rng(1)
    for x, y in scatter(rng, 40, 0):  # ripples in the sand
        p.line([(x - 26, y), (x, y - 7), (x + 26, y)], rgb("E2B168", 150), 6)
    coast = lambda y, k: 968 + 30 * math.sin(y / 120) + 14 * math.sin(y / 47 + 1) + k + max(0, 620 - y) * 0.45
    for k, c in ((-26, "FFE9BE"), (0, "FFFFFF"), (16, "6FDCE8"), (58, "3CC3DD"), (120, "25A9CF")):
        p.poly([(W + 9, H + 9), *[(coast(y, k), y) for y in range(H + 10, 330, -10)], (W + 9, 330)], rgb(c))
    # A: a sandcastle
    x, y = 780, A[1] + 90
    p.poly([(x - 150, y + 14), (x - 120, y - 24), (x + 120, y - 24), (x + 150, y + 14)], rgb("E3AE5E"), 8)
    for dx, h, w in ((-78, 116, 58), (78, 116, 58), (0, 170, 74)):
        q = [(x + dx - w / 2, y - 14), (x + dx - w / 2, y - h), (x + dx - w / 2 - 8, y - h), (x + dx - w / 2 - 8, y - h - 26)]
        for i in range(3):
            u = x + dx - w / 2 - 8 + (w + 16) * i / 2.5
            q += [(u, y - h - 26), (u + (w + 16) / 5, y - h - 26), (u + (w + 16) / 5, y - h - 12), (u + (w + 16) / 2.5, y - h - 12)] if i < 2 else \
                 [(u, y - h - 26), (x + dx + w / 2 + 8, y - h - 26)]
        q += [(x + dx + w / 2 + 8, y - h), (x + dx + w / 2, y - h), (x + dx + w / 2, y - 14)]
        p.poly(q, rgb("F2C470"), 8)
        p.disc(x + dx, y - h * 0.62, 10, rgb("8A5A22"))
    p.poly([(x - 24, y - 8), (x - 24, y - 50), (x, y - 72), (x + 24, y - 50), (x + 24, y - 8)], rgb("8A5A22"), 7)
    p.inked([(x, y - 196), (x, y - 268)], rgb("F7F1E4"), 7, 5)
    p.poly([(x + 5, y - 268), (x + 62, y - 248), (x + 5, y - 226)], rgb("F0525F"), 7)
    # B: a palm tree
    x, y = B[0] - 20, B[1] + 170
    p.disc(x + 20, y + 8, 96, rgb("D9A558"), 0, 0.26)
    trunk = [(x + 46 * math.sin(t * 1.5), y - 300 * t) for t in np.linspace(0, 1, 14)]
    p.inked(trunk, rgb("B0733A"), 34)
    for q in trunk[1:-1:2]:
        p.line([(q[0] - 14, q[1] + 3), (q[0] + 14, q[1] - 3)], rgb("8A5428"), 6)
    tx, ty = trunk[-1]
    for a, c in ((200, "2E9E58"), (-20, "2E9E58"), (160, "3DBB69"), (20, "3DBB69"), (235, "52CF7C"), (-55, "52CF7C"), (270, "3DBB69")):
        t = math.radians(a)
        leaf = [(tx + math.cos(t) * 170 * u, ty + math.sin(t) * 120 * u + 100 * u * u) for u in np.linspace(0, 1, 12)]
        side = [30 * math.sin(math.pi * min(1, u * 0.96 + 0.04)) for u in np.linspace(0, 1, 12)]
        up = [(q[0], q[1] - s) for q, s in zip(leaf, side)]
        p.poly(up + [(q[0], q[1] + s * 0.5) for q, s in zip(reversed(leaf), reversed(side))], rgb(c), 7)
    for dx, dy in ((-20, 14), (18, 20), (0, 34)):
        p.disc(tx + dx, ty + dy, 18, rgb("8A5428"), 6)
    # C: a beach ball and a parasol
    x, y = 790, C[1] + 60
    p.inked([(x + 60, y + 60), (x + 10, y - 150)], rgb("F7F1E4"), 10, 6)
    dome = [(x + 10 + 170 * math.cos(t), y - 104 - 110 * math.sin(t)) for t in np.linspace(math.pi, 0, 41)]
    p.poly(dome, rgb("F0525F"))
    for k0, c in ((0.66, "FFF6E6"), (0.24, "F0525F")):
        p.poly([(x + 10 + (q[0] - x - 10) * k0, q[1]) for q in dome], rgb(c))
    p.poly(dome, None, 9)
    p.disc(x - 110, y + 46, 50, rgb("FFFFFF"), 8)
    for i, c in enumerate(("F0525F", "FFC233", "3CA9F0")):
        a0 = i * 2.094 + 0.3
        p.poly([(x - 110, y + 46)] + [(x - 110 + 45 * math.cos(a0 + t), y + 46 + 45 * math.sin(a0 + t)) for t in np.linspace(0, 1.05, 10)], rgb(c))
    p.disc(x - 110, y + 46, 10, rgb("FFFFFF"), 5)
    # small things
    for i, (x, y) in enumerate(scatter(rng, 9)):
        if x > 900:
            continue
        if i % 3 == 0:  # a starfish
            star = [(x + math.cos(-math.pi / 2 + j * math.pi / 5 + 0.3) * (30 if j % 2 == 0 else 14), y + math.sin(-math.pi / 2 + j * math.pi / 5 + 0.3) * (30 if j % 2 == 0 else 14)) for j in range(10)]
            p.poly(star, rgb("FF8A5C"), 7)
        elif i % 3 == 1:  # a shell
            p.poly([(x, y + 20)] + [(x + 28 * math.cos(t), y - 4 - 24 * math.sin(t)) for t in np.linspace(math.pi, 0, 14)], rgb("FFC9D6"), 7)
            for dx in (-10, 0, 10):
                p.line([(x, y + 12), (x + dx, y - 18)], rgb("E58CA4"), 4)
        else:
            p.disc(x, y, 15, rgb("CFA25C"), 0, 0.7)
    p.flush()
    return p.im


def tree(p, x, y, k, leaf, light):
    p.poly([(x - 20 * k, y), (x - 13 * k, y - 100 * k), (x + 13 * k, y - 100 * k), (x + 20 * k, y)], rgb("8A5428"), 8)
    p.blob([(x - 52 * k, y - 130 * k, 58 * k), (x + 52 * k, y - 130 * k, 58 * k), (x, y - 190 * k, 72 * k), (x, y - 120 * k, 56 * k)], rgb(light), 8, rgb(leaf))


def hills():
    p = Pic([(0, TOPS[1]), (0.5, "76CE62"), (1, "8EDB6A")])
    rng = np.random.default_rng(2)
    for x, y, r in ((160, 1500, 330), (900, 900, 380), (200, 300, 340), (930, 1980, 300)):  # soft rises in the ground
        p.disc(x, y, r, rgb("A6E67C", 80), 0, 0.42)
    p.flush(6)
    for x, y in scatter(rng, 34, 10):  # grass
        for dx, dy in ((-11, -13), (0, -20), (11, -13)):
            p.line([(x, y), (x + dx, y + dy)], rgb("3E9C48"), 6)
    # A: a pond with a duck
    x, y = A[0] + 10, A[1] + 20
    p.disc(x, y, 176, INK, 0, 0.56)
    p.disc(x, y, 168, rgb("E9D08F"), 0, 0.55)
    p.disc(x, y + 3, 146, rgb("45BDE6"), 0, 0.52)
    p.disc(x - 8, y - 6, 126, rgb("6FD3F2"), 0, 0.46)
    for dx, dy in ((-84, 22), (-50, 46)):
        p.poly([(x + dx, y + dy)] + [(x + dx + 26 * math.cos(t), y + dy + 13 * math.sin(t)) for t in np.linspace(0.5, 5.9, 18)], rgb("3DAA55"), 5)
    p.poly([(x - 6, y + 4), (x + 8, y - 22), (x + 74, y - 26), (x + 98, y - 46), (x + 92, y + 6), (x + 60, y + 26), (x + 16, y + 26)], rgb("FFE06B"), 7)
    p.disc(x + 4, y - 40, 27, rgb("FFE06B"), 7)
    p.poly([(x - 22, y - 42), (x - 48, y - 34), (x - 20, y - 28)], rgb("FF8A2B"), 6)
    p.disc(x - 4, y - 47, 5, INK)
    # B: trees
    tree(p, B[0] + 95, B[1] + 120, 0.86, "2F9A4C", "46B95E")
    tree(p, B[0] - 40, B[1] + 160, 1.15, "2B8F49", "3FB25A")
    p.blob([(B[0] + 40, B[1] + 150, 34), (B[0] + 84, B[1] + 158, 28), (B[0] + 4, B[1] + 160, 26)], rgb("57C76B"), 7, rgb("37A351"))
    # C: a cottage
    x, y = C[0] - 10, C[1] + 100
    p.poly([(x + 52, y - 176), (x + 52, y - 250), (x + 88, y - 250), (x + 88, y - 140)], rgb("C96A4A"), 8)
    for i in range(3):
        p.disc(x + 74 + i * 24, y - 278 - i * 26, 15 + i * 5, rgb("FFFFFF", 200))
    p.poly([(x - 104, y), (x - 104, y - 116), (x + 104, y - 116), (x + 104, y)], rgb("FFF0CF"), 9)
    p.poly([(x - 140, y - 106), (x - 74, y - 214), (x + 74, y - 214), (x + 140, y - 106)], rgb("F0525F"), 9)
    for row, half in ((0, 90), (1, 106)):
        yy = y - 178 + row * 36
        p.line([(x - half, yy), (x + half, yy)], rgb("C93446"), 6)
    p.poly([(x - 26, y), (x - 26, y - 70), (x + 26, y - 70), (x + 26, y)], rgb("9A5C2C"), 8)
    p.disc(x + 13, y - 34, 5, rgb("FFC233"))
    for dx in (-66, 66):
        p.poly([(x + dx - 20, y - 78), (x + dx + 20, y - 78), (x + dx + 20, y - 40), (x + dx - 20, y - 40)], rgb("8FE0F7"), 7)
    for i, (x, y) in enumerate(scatter(rng, 13)):  # flowers and toadstools
        if i % 4 == 3:
            p.poly([(x - 10, y + 24), (x - 7, y), (x + 7, y), (x + 10, y + 24)], rgb("FFF0D6"), 6)
            p.poly([(x + 30 * math.cos(t), y + 4 - 28 * math.sin(t)) for t in np.linspace(math.pi, 0, 16)], rgb("F0525F"), 7)
            for dx, dy in ((-12, -8), (8, -14)):
                p.disc(x + dx, y + dy, 5, rgb("FFFFFF"))
        else:
            for j in range(5):
                t = j * 2 * math.pi / 5
                p.disc(x + 14 * math.cos(t), y + 14 * math.sin(t), 13, INK)
            for j in range(5):
                t = j * 2 * math.pi / 5
                p.disc(x + 14 * math.cos(t), y + 14 * math.sin(t), 9, rgb(("FFFFFF", "FF9AC6", "FFE06B")[i % 3]))
            p.disc(x, y, 9, rgb("FFB01F"))
    p.edge(rgb(TOPS[0]), None, lambda x: 26 * math.sin(x / 130) + 10 * math.sin(x / 41), rgb("4FAE50"))
    p.flush()
    return p.im


def pine(p, x, y, k):
    p.poly([(x - 14 * k, y), (x - 14 * k, y - 40 * k), (x + 14 * k, y - 40 * k), (x + 14 * k, y)], rgb("7A4A2A"), 7)
    for i, (w, base, h) in enumerate(((92, 30, 110), (76, 96, 104), (58, 160, 100))):
        yy = y - base * k
        p.poly([(x - w * k, yy), (x, yy - h * k), (x + w * k, yy)], rgb("2F8F78"), 8)
        p.poly([(x - w * 0.5 * k, yy - h * 0.47 * k), (x, yy - h * 0.96 * k), (x + w * 0.5 * k, yy - h * 0.47 * k), (x + w * 0.24 * k, yy - h * 0.38 * k), (x, yy - h * 0.52 * k),
                (x - w * 0.24 * k, yy - h * 0.38 * k)], rgb("FFFFFF"))


def peaks():
    p = Pic([(0, TOPS[2]), (0.3, "BFE0F8"), (0.7, "E3F2FC"), (1, "F4FAFF")])
    rng = np.random.default_rng(3)
    for x, y, r in ((200, 1560, 340), (900, 1050, 360), (180, 420, 320), (900, 2050, 280)):  # drifts
        p.disc(x, y, r, rgb("A9D3F0", 120), 0, 0.3)
        p.disc(x, y - 22, r * 0.96, rgb("FFFFFF", 150), 0, 0.28)
    p.flush(5)
    # A: pines
    pine(p, A[0] + 95, A[1] + 90, 0.95)
    pine(p, A[0] - 40, A[1] + 130, 1.2)
    # B: a snowman
    x, y = B[0], B[1] + 90
    p.disc(x, y + 62, 120, rgb("9CC8E8"), 0, 0.2)
    p.disc(x, y, 80, rgb("FFFFFF"), 9)
    p.disc(x, y - 116, 58, rgb("FFFFFF"), 9)
    for s in (-1, 1):
        p.line([(x + s * 74, y - 22), (x + s * 134, y - 78)], INK, 11)
        p.line([(x + s * 112, y - 58), (x + s * 138, y - 50)], INK, 9)
        p.disc(x + s * 20, y - 128, 8, INK)
    p.poly([(x - 4, y - 116), (x + 62, y - 100), (x - 2, y - 96)], rgb("FF8A2B"), 7)
    p.inked([(x - 48, y - 68), (x, y - 56), (x + 48, y - 68)], rgb("F0525F"), 20, 7)
    p.inked([(x + 30, y - 58), (x + 40, y - 8)], rgb("F0525F"), 18, 7)
    for dy in (-14, 20):
        p.disc(x, y + dy, 8, INK)
    p.poly([(x - 66, y - 158), (x + 66, y - 158), (x + 66, y - 174), (x - 66, y - 174)], rgb("3A3A5A"), 8)
    p.poly([(x - 42, y - 172), (x - 42, y - 236), (x + 42, y - 236), (x + 42, y - 172)], rgb("3A3A5A"), 8)
    p.poly([(x - 40, y - 178), (x + 40, y - 178), (x + 40, y - 194), (x - 40, y - 194)], rgb("F0525F"))
    # C: the mountain
    x, y = C[0], C[1] + 120
    for mx, h, w, c, dark in ((x + 100, 210, 150, "7C93B8", "647BA2"), (x - 40, 310, 205, "8EA5C9", "7189B0")):
        p.poly([(mx - w, y), (mx, y - h), (mx + w, y)], rgb(c), 10)
        p.poly([(mx, y - h + 6), (mx + w - 10, y - 3), (mx + 24, y - 3), (mx - 14, y - h * 0.5)], rgb(dark))
        cap = 0.42
        jag = [(mx - w * cap, y - h * (1 - cap)), (mx - w * cap * 0.55, y - h * (1 - cap * 1.22)), (mx - w * 0.1, y - h * (1 - cap * 0.82)), (mx + w * cap * 0.4, y - h * (1 - cap * 1.25)), (mx + w * cap, y - h * (1 - cap))]
        p.poly([(mx, y - h)] + jag, rgb("FFFFFF"), 8)
    for i, (x, y) in enumerate(scatter(rng, 16)):  # snowflakes, a few stones
        if i % 4 == 0:
            p.poly([(x - 34, y + 14), (x - 22, y - 14), (x + 8, y - 22), (x + 32, y + 2), (x + 28, y + 14)], rgb("8EA5C9"), 7)
            p.poly([(x - 24, y - 10), (x + 8, y - 20), (x + 26, y - 2), (x + 4, y - 4), (x - 12, y + 2)], rgb("FFFFFF"))
        else:
            for a in range(3):
                t = a * math.pi / 3 + 0.2
                p.line([(x - 20 * math.cos(t), y - 20 * math.sin(t)), (x + 20 * math.cos(t), y + 20 * math.sin(t))], rgb("7FB8E2"), 6)
    p.edge(rgb(TOPS[1]), None, bumps(7, 46), rgb("CFE6F7"))
    p.flush()
    return p.im


def cloud(p, x, y, k, c="FFFFFF", shade="CFE3F8", line=8):
    p.blob([(x - 92 * k, y, 46 * k), (x - 34 * k, y - 30 * k, 60 * k), (x + 40 * k, y - 18 * k, 54 * k), (x + 98 * k, y + 4 * k, 40 * k), (x, y + 12 * k, 44 * k)], rgb(c), line, rgb(shade))


def clouds():
    p = Pic([(0, TOPS[3]), (0.35, "5B8FE6"), (0.75, "7DBBF5"), (1, "9FD3FA")])
    rng = np.random.default_rng(4)
    for x, y in scatter(rng, 22, 0):
        k = rng.uniform(0.8, 1.9)
        for dx, r in ((-60, 34), (0, 52), (62, 38)):
            p.disc(x + dx * k, y, r * k, rgb("FFFFFF", 46), 0, 0.62)
    p.flush(5)
    # A: a balloon
    x, y = A[0], A[1] - 30
    for dx in (-34, 34):
        p.line([(x + dx * 1.5, y + 74), (x + dx * 0.8, y + 150)], INK, 6)
    p.poly([(x - 34, y + 146), (x + 34, y + 146), (x + 27, y + 196), (x - 27, y + 196)], rgb("C98A45"), 8)
    skin = [(x + 112 * math.sin(t) * (1 if math.cos(t) > -0.2 else 0.98 - 0.42 * (-math.cos(t) - 0.2) ** 1.2), y - 112 * math.cos(t)) for t in np.linspace(0, 2 * math.pi, 80)]
    p.poly(skin, rgb("F0525F"))
    for k0, c in ((0.66, "FFC233"), (0.3, "FFF6E6")):
        p.poly([(x + (q[0] - x) * k0, q[1]) for q in skin], rgb(c))
    p.poly(skin, None, 9)
    # B: a rainbow between two clouds
    x, y = B[0] + 5, B[1] + 90
    for i, c in enumerate((None, "F0525F", "FF9A3D", "FFD93D", "52C96B", "45A8F0", "8A6BE8", None)):
        r = 160 if i == 0 else 168 - i * 17
        p.d.pieslice([(x - r) * K, (y - r) * K, (x + r) * K, (y + r) * K], 180, 360, fill=INK if c is None else rgb(c))
    r = 168 - 7 * 17 - 9
    p.d.pieslice([(x - r) * K, (y - r) * K, (x + r) * K, (y + r) * K], 180, 360, fill=rgb("7FB6F2"))
    cloud(p, x - 128, y + 10, 0.72)
    cloud(p, x + 122, y + 14, 0.72)
    # C: a castle on a cloud
    x, y = C[0], C[1] + 70
    for dx, w, h, c in ((-76, 58, 124, "F3E9FF"), (76, 58, 124, "F3E9FF"), (0, 84, 168, "FFFFFF")):
        p.poly([(x + dx - w / 2, y), (x + dx - w / 2, y - h), (x + dx + w / 2, y - h), (x + dx + w / 2, y)], rgb(c), 8)
        p.poly([(x + dx - w / 2 - 13, y - h), (x + dx, y - h - w * 1.05), (x + dx + w / 2 + 13, y - h)], rgb("8A6BE8" if dx else "F0525F"), 8)
        p.disc(x + dx, y - h * 0.68, 11, rgb("5B4AA0"), 4)
    p.poly([(x - 22, y), (x - 22, y - 44), (x, y - 66), (x + 22, y - 44), (x + 22, y)], rgb("9A5C2C"), 7)
    cloud(p, x - 60, y + 34, 0.95)
    cloud(p, x + 78, y + 40, 0.8)
    for x, y in scatter(rng, 7, 140):
        cloud(p, x, y, 0.42, line=6)
    p.edge(rgb(TOPS[2]), None, lambda x: 0)
    p.flush()
    for x, k in ((40, 0.9), (250, 1.05), (480, 0.85), (700, 1.1), (930, 0.95), (1080, 0.8)):  # the snow ends in a bank of cloud
        cloud(p, x, H - 66, k, line=0, shade="E6F1FC")
    p.flush()
    return p.im


def space():
    p = Pic([(0, TOPS[4]), (0.4, "231A63"), (0.8, "37319A"), (1, "4650B4")])
    rng = np.random.default_rng(5)
    for x, y, r, c in ((200, 1500, 300, "7A3FC0"), (900, 950, 320, "2F5FC0"), (250, 350, 300, "9A3FA8"), (850, 2000, 260, "4A6BD8")):
        p.disc(x, y, r, rgb(c, 90))
    p.flush(80)
    for _ in range(170):
        x, y = rng.uniform(0, W), rng.uniform(0, H - 160)
        p.disc(x, y, rng.choice([1.8, 2.6, 4]), rgb("FFFFFF", int(rng.uniform(110, 240))))
    for x, y in scatter(rng, 12, 60):
        r = rng.uniform(15, 27)
        p.poly([(x + math.cos(j * math.pi / 4) * (r if j % 2 == 0 else r * 0.3), y + math.sin(j * math.pi / 4) * (r if j % 2 == 0 else r * 0.3)) for j in range(8)], rgb("FFF3C4"))
    # A: a planet with a ring
    x, y, r = A[0], A[1], 96
    ring = lambda a0, a1, k: [(x + math.cos(t) * r * k * math.cos(-.35) - math.sin(t) * r * k * .28 * math.sin(-.35), y + math.cos(t) * r * k * math.sin(-.35) + math.sin(t) * r * k * .28 * math.cos(-.35))
                              for t in np.linspace(a0, a1, 60)]
    p.inked(ring(math.pi, 2 * math.pi, 1.7), rgb("FFD27A"), 17, 7)
    p.disc(x, y, r + 8, INK)
    p.disc(x, y, r, rgb("FF8F5C"))
    for dy, h in ((-40, 13), (-6, 18), (36, 13)):
        half = math.sqrt(r * r - dy * dy) - 8
        p.line([(x - half, y + dy), (x + half, y + dy)], rgb("E36B42"), h)
    p.inked(ring(0, math.pi, 1.7), rgb("FFD27A"), 17, 7)
    # B: a rocket
    x, y = B
    t = math.radians(28)
    at = lambda u, v: (x + u * math.cos(t) - v * math.sin(t), y + u * math.sin(t) + v * math.cos(t))
    p.poly([at(-34, 118), at(0, 236), at(34, 118)], rgb("FF8A1F"), 8)
    p.poly([at(-17, 118), at(0, 184), at(17, 118)], rgb("FFE06B"))
    for s in (-1, 1):
        p.poly([at(s * 48, 30), at(s * 104, 104), at(s * 96, 142), at(s * 40, 112)], rgb("F0525F"), 9)
    hull = [at(-44, 118), *[at(-62 * math.sin(math.pi * (0.24 + 0.76 * k)) ** 0.8, 118 - 290 * k) for k in np.linspace(0.05, 0.98, 20)], at(0, -176),
            *[at(62 * math.sin(math.pi * (0.24 + 0.76 * k)) ** 0.8, 118 - 290 * k) for k in np.linspace(0.98, 0.05, 20)], at(44, 118)]
    p.poly(hull, rgb("F6F7FF"), 9)
    nose = [at(-41, -85), at(-26, -128), at(0, -176), at(26, -128), at(41, -85)]
    p.poly(nose, rgb("F0525F"), 8)
    p.disc(*at(0, -26), 29, rgb("6FD3F2"), 9)
    p.disc(*at(-8, -34), 8, rgb("FFFFFF"))
    # C: the moon, with a flag for whoever gets there
    x, y, r = C[0], C[1] + 30, 118
    p.disc(x, y, r + 9, INK)
    p.disc(x, y, r, rgb("B9BEDD"))
    p.disc(x - 10, y - 12, r * 0.88, rgb("DADDF0"))
    for dx, dy, k in ((-46, -18, 23), (34, 24, 30), (-22, 54, 16), (46, -48, 14)):
        p.disc(x + dx, y + dy, k, rgb("A9AFD2"), 5)
    p.inked([(x - 4, y - r + 6), (x - 4, y - r - 96)], rgb("F7F1E4"), 9, 6)
    p.poly([(x + 3, y - r - 96), (x + 84, y - r - 70), (x + 3, y - r - 42)], rgb("FFC233"), 8)
    p.edge(rgb(TOPS[3]), None, lambda x: 0)
    p.flush()
    for x, k in ((30, 0.95), (260, 0.8), (470, 1.05), (720, 0.85), (930, 1.1)):  # the last clouds
        cloud(p, x, H - 62, k, "8FA0EA", "7484D8", 0)
    p.flush()
    return p.im


def piece(w, h, draw, k=8):
    """A small see-through picture, drawn large and shrunk without grey edges."""
    im = Image.new("RGBA", (w * k, h * k), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    draw(lambda x, y, r, c: d.ellipse([(x - r) * k, (y - r) * k, (x + r) * k, (y + r) * k], fill=c), lambda p, c: d.polygon([(x * k, y * k) for x, y in p], fill=c))
    px = np.asarray(im).astype(np.float32)
    a = px[..., 3:] / 255
    small = lambda q: q.reshape(h, k, w, k, -1).mean((1, 3))
    alpha = small(a)
    colour = small(px[..., :3] * a) / np.maximum(alpha, 1e-4)
    return Image.fromarray((np.concatenate([colour, alpha * 255], -1) + 0.5).astype(np.uint8), "RGBA")


def step(disc, poly):
    disc(32, 32, 20, INK)
    disc(32, 32, 14, rgb("FFFFFF"))


def node(disc, poly):
    disc(88, 88, 86, INK)
    disc(88, 88, 77, rgb("BDBDBD"))
    disc(88, 82, 71, rgb("FFFFFF"))
    disc(88, 86, 62, rgb("ECECEC"))


def star(disc, poly):
    def shape(r, grow, up, c):
        """A star with round tips, grown evenly on every side."""
        tips = [(64 + math.cos(-math.pi / 2 + j * math.pi / 5) * (r if j % 2 == 0 else r * 0.56), 68 - up + math.sin(-math.pi / 2 + j * math.pi / 5) * (r if j % 2 == 0 else r * 0.56)) for j in range(10)]
        poly(tips, c)
        for (x0, y0), (x1, y1) in zip(tips, tips[1:] + tips[:1]):
            for t in np.linspace(0, 1, 40):
                disc(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t, grow, c)

    shape(44, 17, 0, INK)
    shape(44, 8, 0, rgb("CFCFCF"))
    shape(41, 7, 4, rgb("FFFFFF"))


def pin(disc, poly):
    for r, c, tip in ((66, INK, 166), (57, rgb("FFFFFF"), 149)):
        disc(68, 68, r, c)
        poly([(68 - r * 0.72, 68 + r * 0.69), (68 + r * 0.72, 68 + r * 0.69), (68, tip)], c)


WORLDS = (beach, hills, peaks, clouds, space)


def make(i):
    return i, WORLDS[i]().convert("RGB")


if __name__ == "__main__":
    folder = Path(sys.argv[1]) if len(sys.argv) > 1 else ART
    for name, size, draw in (("step", (64, 64), step), ("node", (176, 176), node), ("pin", (136, 168), pin), ("star", (128, 128), star)):
        piece(*size, draw).save(folder / ("bubble_%s.png" % name))
    with Pool(3) as pool:
        for i, im in pool.imap_unordered(make, range(5)):
            im.save(folder / ("bubble_world_%d.png" % (i + 1)))
            print("bubble_world_%d" % (i + 1), im.size)
