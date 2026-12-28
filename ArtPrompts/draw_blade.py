"""
Blade Spin's art, drawn in code in the hub icons' style: flat cartoon shapes, cel shading, thick dark outline.

  python ArtPrompts/draw_blade.py        writes straight into Assets/Tapzy/Resources/Art

- blade_log_oak / _birch / _stone / _month_gold / _boss   the log's face. The rim is at RIM of the half-width (see BladeSpinGame.LogArt)
- blade_metal, blade_grip                   the knife in two layers, tip up, filling the height: the game tints the metal
- blade_apple, blade_apple_half             the bonus apple, and its left half once split (the game mirrors it)
- blade_glow                                soft light with rays, white: the game tints it
- bg_blade_spin                             the night forest behind it all
- tile_blade_spin                           the hub icon
"""

import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART = Path(__file__).resolve().parent.parent / "Assets" / "Tapzy" / "Resources" / "Art"
S = 4  # everything is drawn 4x and scaled down
INK = (22, 16, 30, 255)
RIM = 0.97


def rgb(h, a=255):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


def new(w, h):
    im = Image.new("RGBA", (w * S, h * S), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)


def shrink(im):
    # premultiplied, so transparent edges don't darken
    px = np.asarray(im).astype(np.float32) / 255
    px[..., :3] *= px[..., 3:]
    h, w = px.shape[0] // S, px.shape[1] // S
    px = px.reshape(h, S, w, S, 4).mean((1, 3))
    a = px[..., 3:]
    px[..., :3] = np.where(a > 0, px[..., :3] / np.maximum(a, 1e-6), 0)
    return Image.fromarray((px * 255 + 0.5).astype(np.uint8), "RGBA")


def save(im, name):
    im.save(ART / (name + ".png"))
    print(name, im.size)


def pts(p):
    return [(x * S, y * S) for x, y in p]


def poly(d, p, fill, line=0, ink=INK):
    d.polygon(pts(p), fill=fill)
    if line:
        q = pts(p) + pts(p[:2])
        d.line(q, fill=ink, width=int(line * S), joint="curve")


def disc(d, x, y, r, fill, line=0):
    d.ellipse([(x - r) * S, (y - r) * S, (x + r) * S, (y + r) * S], fill=fill, outline=INK if line else None, width=int(line * S))


def over(im, layer, mask):
    """Composites layer onto im, only where mask is set."""
    clear = Image.new("RGBA", im.size, (0, 0, 0, 0))
    im.alpha_composite(Image.composite(layer, clear, mask))


# ---------------------------------------------------------------- the log

def wobble(rng, amount, waves=(2, 3, 5, 7)):
    k = [(w, rng.uniform(0, 6.28), rng.uniform(0.4, 1.0) / w ** 0.5) for w in waves]
    return lambda a: amount * sum(m * math.sin(w * a + p) for w, p, m in k)


def loop(cx, cy, r, f, n=240):
    return [(cx + math.cos(t) * (r + f(t)), cy + math.sin(t) * (r + f(t))) for t in (2 * math.pi * i / n for i in range(n))]


def log(name, bark, bark_dark, face, face_dark, ring, heart, seed=3, birch=False, stone=False, boss=False):
    N, c = 512, 256
    R = c * RIM
    rng = np.random.default_rng(seed)
    im, d = new(N, N)
    disc(d, c, c, R, INK)
    disc(d, c, c, R - 9, bark)
    # bark: short plates round the rim
    for i in range(30):
        a = 2 * math.pi * (i + rng.uniform(-0.25, 0.25)) / 30
        for r0, r1 in ((R - 9, R - 9 - rng.uniform(9, 22)),):
            d.line(pts([(c + math.cos(a) * r0, c + math.sin(a) * r0), (c + math.cos(a + 0.03) * r1, c + math.sin(a + 0.03) * r1)]),
                   fill=INK if birch else bark_dark, width=int((9 if birch else 7) * S))
    poly(d, loop(c, c, 212, wobble(rng, 2.5)), face_dark, 8)
    poly(d, loop(c, c, 199, wobble(rng, 2)), face)
    if stone:
        # facets and chips instead of rings
        for _ in range(16):
            a, r = rng.uniform(0, 6.28), rng.uniform(40, 170)
            x, y, k = c + math.cos(a) * r, c + math.sin(a) * r, rng.uniform(9, 24)
            poly(d, [(x + math.cos(t) * k * rng.uniform(0.7, 1.2), y + math.sin(t) * k * rng.uniform(0.5, 1)) for t in np.linspace(0, 5.3, 6)],
                 ring if rng.random() < 0.6 else heart)
        for r in (150, 86):
            poly(d, loop(c, c, r, wobble(rng, 3)), None, 6, ring)
    else:
        rings = [176, 152, 126, 100, 74, 50]
        for i, r in enumerate(rings):
            poly(d, loop(c + (i * 1.5), c - i, r, wobble(rng, 3.2)), None, (5, 8)[i % 2], ring)
        poly(d, loop(c + 9, c - 6, 27, wobble(rng, 3)), heart, 5, ring)
    # cracks from the edge inwards: with the knot, they make the spin easy to read
    for a, k in ((0.5, 96), (2.5, 66), (4.3, 118), (5.5, 50)):
        p = [(c + math.cos(a) * 200, c + math.sin(a) * 200)]
        r = 200
        while r > 200 - k:
            r -= 18
            t = a + rng.uniform(-0.05, 0.05)
            p.append((c + math.cos(t) * r, c + math.sin(t) * r))
        for i in range(len(p) - 1):
            d.line(pts(p[i:i + 2]), fill=INK if boss else heart, width=int(max(3, 11 - 9 * i / len(p)) * S))
    if not stone and not boss:
        kx, ky = c - 104, c + 74
        poly(d, loop(kx, ky, 31, wobble(rng, 2)), face_dark, 6, ring)
        poly(d, loop(kx, ky, 15, wobble(rng, 1.5)), heart)
    if boss:
        # an iron band with rivets, and a carved, glowing scowl
        ringim, rd = new(N, N)
        disc(rd, c, c, 214, INK)
        disc(rd, c, c, 207, rgb("6B7080"))
        disc(rd, c, c, 200, rgb("8E94A6"))
        disc(rd, c, c, 188, INK)
        rd.ellipse([(c - 181) * S, (c - 181) * S, (c + 181) * S, (c + 181) * S], fill=(0, 0, 0, 0))
        im.alpha_composite(ringim)
        for i in range(12):
            a = 2 * math.pi * i / 12
            disc(d, c + math.cos(a) * 198, c + math.sin(a) * 198, 11, rgb("D7DBE6"), 4)
        for s in (-1, 1):
            eye = [(c + s * 24, c - 14), (c + s * 122, c - 72), (c + s * 126, c - 16), (c + s * 76, c + 14), (c + s * 36, c + 6)]
            poly(d, eye, rgb("FFC233"), 10)
            disc(d, c + s * 74, c - 18, 15, rgb("C2260F"), 5)
        mouth = [(c - 118, c + 56), (c - 76, c + 78), (c - 44, c + 58), (c - 14, c + 80), (c + 14, c + 80), (c + 44, c + 58), (c + 76, c + 78),
                 (c + 118, c + 56), (c + 84, c + 118), (c + 46, c + 108), (c + 18, c + 134), (c - 18, c + 134), (c - 46, c + 108), (c - 84, c + 118)]
        poly(d, mouth, rgb("FF7A1F"), 10)
    out = shrink(im)
    save(out, name)
    return out


# ---------------------------------------------------------------- the knife

def knife():
    W, H, c = 128, 512, 64
    # metal, near white so the game's tint shows true: a double-edged blade, one side in shade
    im, d = new(W, H)
    half = 29
    outline = [(c, 6), (c + 15, 44), (c + half, 104), (c + half - 3, 330), (c - half + 3, 330), (c - half, 104), (c - 15, 44)]
    poly(d, outline, (255, 255, 255, 255))
    poly(d, [(c, 6), (c + 15, 44), (c + half, 104), (c + half - 3, 330), (c, 330)], (196, 200, 214, 255))
    poly(d, [(c - 5, 110), (c + 5, 110), (c + 5, 330), (c - 5, 330)], (160, 165, 184, 255))  # the groove
    poly(d, [(c - 21, 190), (c - 12, 176), (c - 12, 214), (c - 21, 228)], (228, 232, 242, 255))
    poly(d, outline, None, 7)
    metal = shrink(im)
    save(metal, "blade_metal")

    im, d = new(W, H)
    gold, gold_dark, gold_light = rgb("FFC233"), rgb("D98A12"), rgb("FFE48A")
    leather, leather_dark = rgb("8A4B2A"), rgb("6B3519")
    grip = [(c - 19, 340), (c + 19, 340), (c + 23, 400), (c + 18, 474), (c - 18, 474), (c - 23, 400)]
    poly(d, grip, leather)
    poly(d, [(c + 6, 340), (c + 19, 340), (c + 23, 400), (c + 18, 474), (c + 6, 474)], leather_dark)
    for y in (366, 392, 418, 444):
        d.line(pts([(c - 21, y + 8), (c + 21, y - 6)]), fill=rgb("C98A55"), width=6 * S)
    poly(d, grip, None, 7)
    guard = [(c - 52, 318), (c + 52, 318), (c + 56, 332), (c + 46, 348), (c - 46, 348), (c - 56, 332)]
    poly(d, guard, gold)
    poly(d, [(c - 56, 332), (c + 56, 332), (c + 46, 348), (c - 46, 348)], gold_dark)
    d.line(pts([(c - 40, 325), (c - 8, 325)]), fill=gold_light, width=4 * S)
    poly(d, guard, None, 7)
    disc(d, c, 485, 24, gold, 7)
    disc(d, c + 3, 489, 11, gold_dark)
    disc(d, c - 7, 478, 5, gold_light)
    g = shrink(im)
    save(g, "blade_grip")
    out = metal.copy()
    out.alpha_composite(g)
    return out


# ---------------------------------------------------------------- the apple

def apple_shape(cx, cy, r):
    p = []
    for i in range(160):
        t = 2 * math.pi * i / 160
        # a dent at the top, a small one below, and wide shoulders
        k = 1 - 0.2 * math.exp(-((t - 4.712) / 0.34) ** 2) - 0.07 * math.exp(-((t - 1.571) / 0.3) ** 2)
        p.append((cx + math.cos(t) * r * 1.04 * k, cy + math.sin(t) * r * k))
    return p


def apple():
    N, cx, cy, r = 192, 96, 108, 70
    shape = apple_shape(cx, cy, r)

    def leaf(d):
        d.line(pts([(cx, cy - 50), (cx + 3, cy - 72), (cx + 10, cy - 88)]), fill=INK, width=15 * S, joint="curve")
        d.line(pts([(cx, cy - 50), (cx + 3, cy - 72), (cx + 9, cy - 86)]), fill=rgb("8A5A2B"), width=6 * S, joint="curve")
        lf = [(cx + 6, cy - 66), (cx + 22, cy - 90), (cx + 54, cy - 92), (cx + 44, cy - 68), (cx + 24, cy - 58)]
        poly(d, lf, rgb("4CC25A"), 6)

    im, d = new(N, N)
    leaf(d)
    poly(d, shape, rgb("F0323C"))
    mask = Image.new("L", im.size, 0)
    ImageDraw.Draw(mask).polygon(pts(shape), fill=255)
    shade = Image.new("RGBA", im.size, rgb("B91C34"))
    sd = ImageDraw.Draw(shade)
    sd.ellipse([(cx - 92) * S, (cy - 98) * S, (cx + 50) * S, (cy + 50) * S], fill=rgb("F0323C"))
    over(im, shade, mask)
    d = ImageDraw.Draw(im)
    d.ellipse([(cx - 48) * S, (cy - 40) * S, (cx - 20) * S, (cy - 4) * S], fill=rgb("FF9AA0"))
    poly(d, shape, None, 8)
    whole = shrink(im)
    save(whole, "blade_apple")

    # the left half, cut face showing
    im, d = new(N, N)
    left = [(min(x, cx), y) for x, y in shape]
    poly(d, left, rgb("F0323C"))
    flesh = [(min(x, cx), y) for x, y in apple_shape(cx, cy, r - 11)]
    poly(d, flesh, rgb("FFF3C4"))
    poly(d, [(cx, cy - 34), (cx - 22, cy - 8), (cx - 20, cy + 16), (cx, cy + 34)], rgb("F2DB93"))
    d.ellipse([(cx - 17) * S, (cy - 6) * S, (cx - 6) * S, (cy + 14) * S], fill=rgb("6B3519"))
    poly(d, left, None, 8)
    save(shrink(im), "blade_apple_half")
    return whole


# ---------------------------------------------------------------- light and backdrop

def glow():
    N = 512
    y, x = np.mgrid[0:N, 0:N].astype(np.float32)
    x, y = (x - 255.5) / 256, (y - 255.5) / 256
    r = np.hypot(x, y)
    fall = np.clip(1 - r, 0, 1) ** 1.6
    rays = np.clip(np.cos(np.arctan2(y, x) * 12) * 3 + 0.5, 0, 1)
    a = fall * (0.55 + 0.3 * rays)
    px = np.full((N, N, 4), 255, np.uint8)
    px[..., 3] = (np.clip(a, 0, 1) * 255).astype(np.uint8)
    save(Image.fromarray(px, "RGBA"), "blade_glow")


def backdrop():
    W, H = 1080, 2400
    rng = np.random.default_rng(12)
    t = np.linspace(0, 1, H)
    stops = [(0, "0E1F3D"), (0.36, "1D4E68"), (0.7, "173A56"), (1, "0B1B33")]
    rows = np.stack([np.interp(t, [s for s, _ in stops], [rgb(h)[i] for _, h in stops]) for i in range(3)], -1)
    im = Image.fromarray(np.repeat(rows[:, None, :], W, 1).astype(np.uint8), "RGB").convert("RGBA")
    # moonlight where the log hangs (Field y 330 of a centred 1920)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    g = np.clip(1 - np.hypot(xx - W / 2, (yy - (H / 2 - 330)) * 0.85) / 820, 0, 1) ** 1.7
    light = np.zeros((H, W, 4), np.uint8)
    light[..., :3] = rgb("6FD0D8")[:3]
    light[..., 3] = (g * 110).astype(np.uint8)
    im.alpha_composite(Image.fromarray(light, "RGBA"))

    def trees(colour, xs, w0, w1, ground):
        layer = Image.new("RGBA", (W * 2, H * 2), (0, 0, 0, 0))
        d = ImageDraw.Draw(layer)
        q = lambda p: [(x * 2, y * 2) for x, y in p]
        for x in xs:
            w = rng.uniform(w0, w1)
            lean = rng.uniform(-30, 30)
            d.polygon(q([(x - w / 2, -10), (x + w / 2, -10), (x + lean + w * 0.55, ground - 60), (x + lean + w * 1.1, ground + 40),
                         (x + lean - w * 1.1, ground + 40), (x + lean - w * 0.55, ground - 60)]), fill=colour)
            for _ in range(3):
                y, s = rng.uniform(100, ground - 700), rng.choice([-1, 1])
                bx = x + lean * y / ground
                L = rng.uniform(90, 200)
                d.polygon(q([(bx, y - w * 0.16), (bx + s * L, y - L * 0.75), (bx + s * L * 1.02, y - L * 0.72), (bx, y + w * 0.2)]), fill=colour)
        hill = [(0, H), (0, ground)] + [(x, ground + 26 * math.sin(x / 170 + ground) + 12 * math.sin(x / 61)) for x in range(0, W + 1, 12)] + [(W, H)]
        d.polygon(q(hill), fill=colour)
        im.alpha_composite(layer.resize((W, H), Image.LANCZOS))

    trees(rgb("1C5168"), [60, 210, 395, 700, 860, 1010], 34, 58, 1700)
    trees(rgb("153F58"), [-10, 130, 930, 1085], 70, 100, 1850)
    trees(rgb("0E2A42"), [-30, 1112], 150, 180, 2030)
    # fireflies
    fly = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(fly)
    for _ in range(34):
        x, y, r = rng.uniform(20, W - 20), rng.uniform(250, 2150), rng.uniform(3, 6)
        d.ellipse([x - r * 3, y - r * 3, x + r * 3, y + r * 3], fill=rgb("FFE98A", 40))
        d.ellipse([x - r, y - r, x + r, y + r], fill=rgb("FFF1B0", 190))
    im.alpha_composite(fly.filter(ImageFilter.GaussianBlur(1.2)))
    save(im.convert("RGB"), "bg_blade_spin")


def tile(oak, knf, apl):
    N = 512
    im = Image.new("RGBA", (N, N), (0, 0, 0, 0))

    def put(src, size, pos, angle):
        s = src.resize((round(src.width * size), round(src.height * size)), Image.LANCZOS).rotate(angle, Image.BICUBIC, expand=True)
        im.alpha_composite(s, (round(pos[0] - s.width / 2), round(pos[1] - s.height / 2)))

    c = (N / 2, N / 2)
    for a in (45, 180, 290):  # where the handles stick out, degrees counter-clockwise from the right
        t = math.radians(a)
        put(knf, 0.5, (c[0] + math.cos(t) * 122, c[1] - math.sin(t) * 122), a + 90)
    t = math.radians(118)
    put(apl, 0.66, (c[0] + math.cos(t) * 176, c[1] - math.sin(t) * 176), 25)
    put(oak, 0.62, c, 0)
    save(im, "tile_blade_spin")


if __name__ == "__main__":
    oak = log("blade_log_oak", rgb("7A4421"), rgb("542B12"), rgb("EDB673"), rgb("C98544"), rgb("C07A3A"), rgb("8A4B22"))
    log("blade_log_birch", rgb("F4EEE2"), rgb("33303A"), rgb("F7E3BC"), rgb("DDBE8A"), rgb("D2AC72"), rgb("9C7443"), 5, birch=True)
    log("blade_log_stone", rgb("6C7280"), rgb("474C59"), rgb("A9AFBC"), rgb("858B9A"), rgb("8C92A1"), rgb("6A7080"), 8, stone=True)
    log("blade_log_month_gold", rgb("B9740F"), rgb("8A5208"), rgb("FFD452"), rgb("E09A14"), rgb("EDAE26"), rgb("A8650C"), 14)
    log("blade_log_boss", rgb("4A1220"), rgb("2A0A14"), rgb("C23A3E"), rgb("8E2230"), rgb("96252F"), rgb("5E1420"), 11, boss=True)
    k = knife()
    a = apple()
    glow()
    backdrop()
    tile(oak, k, a)
