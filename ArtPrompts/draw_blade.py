"""
Blade Spin's art, drawn in code in the hub icons' style: flat cartoon shapes, cel shading, thick dark outline.

  python ArtPrompts/draw_blade.py [folder]        writes into Assets/Tapzy/Resources/Art, or into the folder

- blade_log_oak / _birch / _stone / _month_gold   the log's face. The rim is at RIM of the half-width (see BladeSpinGame.LogArt)
- blade_boss_1 ... _6, and each with _hurt  the six bosses (BladeSpinGame.Bosses, same order), and the face they pull when a blade lands
- blade_cracks_1, _2                        cracks laid over any log as the stage goes on
- blade_plate, blade_thorn, blade_guard     what later stages add: iron on the rim, a thorn, the guard that circles the log
- blade_metal, blade_grip                   the knife in two layers, tip up, filling the height: the game tints the metal
- blade_apple, blade_apple_half             the bonus apple, and its left half once split (the game mirrors it)
- blade_glow                                soft light with rays, white: the game tints it
- bg_blade_spin                             the night forest behind it all
- tile_blade_spin                           the hub icon
"""

import math
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART = Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).resolve().parent.parent / "Assets" / "Tapzy" / "Resources" / "Art"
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


def log(name, bark, bark_dark, face, face_dark, ring, heart, seed=3, birch=False, stone=False):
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
            d.line(pts(p[i:i + 2]), fill=heart, width=int(max(3, 11 - 9 * i / len(p)) * S))
    if not stone:
        kx, ky = c - 104, c + 74
        poly(d, loop(kx, ky, 31, wobble(rng, 2)), face_dark, 6, ring)
        poly(d, loop(kx, ky, 15, wobble(rng, 1.5)), heart)
    out = shrink(im)
    save(out, name)
    return out


# ---------------------------------------------------------------- the six bosses

C, R = 256, 256 * RIM


def polar(a, r):
    """A point on the log: degrees clockwise from the top, and the distance from the middle."""
    t = math.radians(a - 90)
    return C + math.cos(t) * r, C + math.sin(t) * r


def rings(d, colour, radii, rng, amount=3.2):
    for i, r in enumerate(radii):
        poly(d, loop(C + i * 1.5, C - i, r, wobble(rng, amount)), None, (5, 8)[i % 2], colour)


def eye(d, s, x, y, w, h, white, iris, lid=None, droop=0.0, slant=0.0):
    """One eye, s = -1 left or 1 right. droop covers the top by that share, slant tips the lid down towards the nose."""
    cx = C + s * x
    d.ellipse([(cx - w) * S, (y - h) * S, (cx + w) * S, (y + h) * S], fill=white)
    r = h * 0.52
    disc(d, cx - s * w * 0.18, y + h * 0.18, r, iris, 4)
    disc(d, cx - s * w * 0.18, y + h * 0.18, r * 0.45, INK)
    disc(d, cx - s * w * 0.18 - r * 0.35, y + h * 0.18 - r * 0.35, r * 0.28, rgb("FFFFFF"))
    if lid:
        cut = y - h + 2 * h * droop
        inner, outer = cut + slant, cut - slant
        # only the part of the eye above the lid's edge
        edge = lambda x: inner + (outer - inner) * (s * (x - cx) + w) / (2 * w)
        ring = [(cx + math.cos(t) * w, y + math.sin(t) * h) for t in np.linspace(0, 2 * math.pi, 90, endpoint=False)]
        d.polygon(pts([(px, min(py, edge(px))) for px, py in ring]), fill=lid)
        d.line(pts([(cx - s * (w + 4), inner), (cx + s * (w + 4), outer)]), fill=INK, width=9 * S)
    d.ellipse([(cx - w) * S, (y - h) * S, (cx + w) * S, (y + h) * S], outline=INK, width=8 * S)


def squeezed(d, x=74, y=C - 28, k=40, w=16):
    """Eyes shut tight: > <"""
    for s in (-1, 1):
        cx = C + s * x
        d.line(pts([(cx + s * k, y - k * 0.7), (cx - s * k * 0.8, y), (cx + s * k, y + k * 0.7)]), fill=INK, width=w * S, joint="curve")


def ouch(d, y=C + 86, w=52, h=38, inside="7A1020", tongue="FF7A8A"):
    """A round, wobbling cry."""
    f = lambda t: 4 * math.sin(3 * t)
    shape = [(C + math.cos(t) * (w + f(t)), y + math.sin(t) * (h + f(t))) for t in np.linspace(0, 2 * math.pi, 60, endpoint=False)]
    poly(d, shape, rgb(inside))
    d.ellipse([(C - w * 0.55) * S, (y + h * 0.1) * S, (C + w * 0.55) * S, (y + h * 0.85) * S], fill=rgb(tongue))
    poly(d, shape, None, 9)


def teeth(d, x0, x1, y0, y1, n, fill, gum):
    """A flat row of clenched teeth."""
    box = [(x0, y0), (x1, y0), (x1 + 8, (y0 + y1) / 2), (x1, y1), (x0, y1), (x0 - 8, (y0 + y1) / 2)]
    poly(d, box, fill)
    for i in range(1, n):
        x = x0 + (x1 - x0) * i / n
        d.line(pts([(x, y0), (x, y1)]), fill=gum, width=6 * S)
    d.line(pts([(x0 - 8, (y0 + y1) / 2), (x1 + 8, (y0 + y1) / 2)]), fill=gum, width=6 * S)
    poly(d, box, None, 10)


def rivet(d, a, r, size=11, light="D7DBE6"):
    x, y = polar(a, r)
    disc(d, x, y, size, rgb(light), 4)


def rim(bark, bark_dark, face, face_dark, rng, plates=30):
    im, d = new(512, 512)
    disc(d, C, C, R, INK)
    disc(d, C, C, R - 9, bark)
    for i in range(plates):
        a = 360 * (i + rng.uniform(-0.25, 0.25)) / plates
        d.line(pts([polar(a, R - 9), polar(a + 2, R - 9 - rng.uniform(10, 24))]), fill=bark_dark, width=7 * S)
    poly(d, loop(C, C, 212, wobble(rng, 2.5)), face_dark, 8)
    poly(d, loop(C, C, 199, wobble(rng, 2)), face)
    return im, d


def grinder(hurt):
    """A grindstone: speckled stone, a steel axle for a nose, clenched teeth."""
    rng = np.random.default_rng(21)
    im, d = rim(rgb("59606F"), rgb("3C4250"), rgb("AEB6C6"), rgb("858DA0"), rng, 44)
    for _ in range(120):
        a, r = rng.uniform(0, 360), rng.uniform(20, 188)
        x, y = polar(a, r)
        disc(d, x, y, rng.uniform(2, 5.5), rgb("8F97AA") if rng.random() < 0.6 else rgb("D3D9E6"))
    for r in (168, 118):
        poly(d, loop(C, C, r, wobble(rng, 2)), None, 5, rgb("969EB1"))
    for a in (20, 140, 262):  # chips out of the edge
        x, y = polar(a, 206)
        poly(d, [(x - 22, y - 6), (x - 2, y - 17), (x + 20, y - 4), (x + 8, y + 15), (x - 13, y + 13)], rgb("6C7487"), 6)
    if hurt:
        squeezed(d)
        ouch(d)
    else:
        for s in (-1, 1):
            eye(d, s, 80, C - 36, 44, 38, rgb("FFE9A8"), rgb("FF7A1F"), rgb("858DA0"), 0.36, 16)
        teeth(d, C - 86, C + 86, C + 72, C + 124, 6, rgb("F4F6FB"), INK)
    nose = [polar(a, 27)[:2] for a in range(30, 390, 60)]
    poly(d, [(x, y + 10) for x, y in nose], rgb("F2B632"), 8)
    disc(d, C, C + 10, 9, rgb("8A5208"), 4)
    return im


def knotty(hurt):
    """An old oak: knots round the eyes, mossy brows and moustache."""
    rng = np.random.default_rng(22)
    im, d = rim(rgb("6B4326"), rgb("452712"), rgb("D59A58"), rgb("A86F38"), rng)
    rings(d, rgb("B17A41"), (178, 152, 126, 98, 70), rng)
    moss, moss_dark = rgb("6FB23A"), rgb("4A8526")
    for s in (-1, 1):  # the knots
        poly(d, loop(C + s * 78, C - 26, 62, wobble(rng, 3)), rgb("A86F38"), 7, rgb("7A4A20"))
        poly(d, loop(C + s * 78, C - 26, 51, wobble(rng, 2)), None, 5, rgb("7A4A20"))
    if hurt:
        squeezed(d, 78, C - 24, 32)
        ouch(d, C + 104, 40, 28)
    else:
        for s in (-1, 1):
            eye(d, s, 78, C - 24, 40, 36, rgb("FFF6DC"), rgb("7A4A20"), rgb("A86F38"), 0.42, -6)
        d.arc([(C - 50) * S, (C + 52) * S, (C + 50) * S, (C + 124) * S], 25, 155, fill=INK, width=10 * S)
    lift = -22 if hurt else 0
    for s in (-1, 1):
        brow = [(C + s * 18, C - 66 + lift), (C + s * 44, C - 96 + lift), (C + s * 84, C - 108 + lift), (C + s * 128, C - 92 + lift), (C + s * 140, C - 64 + lift),
                (C + s * 112, C - 74 + lift), (C + s * 92, C - 66 + lift), (C + s * 70, C - 74 + lift), (C + s * 46, C - 60 + lift)]
        poly(d, brow, moss, 8)
        tash = [(C, C + 40), (C + s * 34, C + 32), (C + s * 78, C + 46), (C + s * 118, C + 34), (C + s * 134, C + 52), (C + s * 104, C + 84),
                (C + s * 74, C + 78), (C + s * 46, C + 88), (C + s * 20, C + 72), (C, C + 78)]
        poly(d, tash, moss, 8)
        d.line(pts([(C + s * 30, C + 52), (C + s * 62, C + 62), (C + s * 100, C + 58)]), fill=moss_dark, width=7 * S, joint="curve")
    poly(d, loop(C, C + 24, 24, wobble(rng, 2)), rgb("B9783C"), 8)
    for a, k in ((-8, 26), (10, 20), (128, 24), (236, 22)):  # moss on the bark
        x, y = polar(a, 226)
        poly(d, loop(x, y, k, wobble(rng, 4), 40), moss, 6)
    return im


def sawtooth(hurt):
    """A circular saw with a shark's grin."""
    im, d = new(512, 512)
    n = 20
    edge = []
    for i in range(n):
        a = 360 * i / n
        edge += [polar(a, 208), polar(a + 15, R - 2)]
    poly(d, edge, rgb("AEB9CC"), 9)
    disc(d, C, C, 206, rgb("C6D0E0"))
    poly(d, [polar(a, 200) for a in range(20, 201, 4)], rgb("AEB9CC"))  # the lower side in shade
    disc(d, C, C, 178, rgb("D9E1EE"), 7)
    for a in range(30, 390, 60):
        x, y = polar(a, 192)
        disc(d, x, y, 8, rgb("7C889E"), 4)
    for r in (148, 112):
        d.arc([(C - r) * S, (C - r) * S, (C + r) * S, (C + r) * S], 200, 330, fill=rgb("EEF3FA"), width=7 * S)
    band = [polar(a, 178) for a in range(-62, 63, 4)] + [(C + 157, C - 66), (C - 157, C - 66)]
    poly(d, band, rgb("E23B4E"), 8)
    if hurt:
        squeezed(d, 76, C - 18, 36)
        ouch(d)
    else:
        for s in (-1, 1):
            shape = [(C + s * 22, C + 2), (C + s * 126, C - 56), (C + s * 122, C + 2), (C + s * 74, C + 22)]
            poly(d, shape, rgb("FFF3B8"), 9)
            disc(d, C + s * 78, C - 8, 14, rgb("E23B4E"), 5)
        mouth = [(C - 122, C + 54), (C - 60, C + 72), (C, C + 78), (C + 60, C + 72), (C + 122, C + 54), (C + 92, C + 112), (C + 40, C + 140), (C - 40, C + 140), (C - 92, C + 112)]
        poly(d, mouth, rgb("7A1020"))
        top = [(C - 122 + 244 * i / 8, C + 54 + 24 * math.sin(math.pi * i / 8)) for i in range(9)]
        for i in range(8):
            (x0, y0), (x1, y1) = top[i], top[i + 1]
            poly(d, [(x0, y0), (x1, y1), ((x0 + x1) / 2, (y0 + y1) / 2 + 30)], rgb("FFFFFF"), 5)
        poly(d, mouth, None, 9)
    return im


def stump(hurt):
    """A heavy, sleepy stump with toadstools on its head."""
    rng = np.random.default_rng(24)
    im, d = rim(rgb("3F6B4A"), rgb("28482F"), rgb("C9D79A"), rgb("93AC66"), rng)
    rings(d, rgb("A6BC74"), (180, 150, 118, 84), rng)
    moss = rgb("5DA24B")
    for a in range(-70, 71, 14):
        x, y = polar(a, 206)
        poly(d, loop(x, y, 30 + 7 * math.sin(a), wobble(rng, 4), 40), moss, 0)
    for a in range(-66, 67, 22):
        x, y = polar(a, 178)
        d.arc([(x - 18) * S, (y - 16) * S, (x + 18) * S, (y + 16) * S], 20, 160, fill=rgb("3C7A34"), width=7 * S)
    for x, y, k in ((C - 58, C - 142, 1.0), (C + 4, C - 162, 1.35), (C + 62, C - 138, 0.85)):  # toadstools
        poly(d, [(x - 13 * k, y), (x + 13 * k, y), (x + 16 * k, y + 44 * k), (x - 16 * k, y + 44 * k)], rgb("FFF0D6"), 7)
        cap = [(x + math.cos(t) * 42 * k, y + 6 * k + math.sin(t) * 38 * k) for t in np.linspace(math.pi, 2 * math.pi, 30)]
        poly(d, cap, rgb("E8404A"), 8)
        for dx, dy, q in ((-18, -8, 7), (6, -20, 8), (22, -4, 5)):
            disc(d, x + dx * k, y + dy * k, q * k, rgb("FFFFFF"))
    if hurt:
        squeezed(d, 80, C - 10, 38)
        ouch(d, C + 92)
    else:
        for s in (-1, 1):
            eye(d, s, 80, C - 12, 46, 38, rgb("FFFDF0"), rgb("3C7A34"), rgb("93AC66"), 0.55, 0)
        d.line(pts([(C - 88, C + 98), (C - 40, C + 84), (C + 40, C + 84), (C + 88, C + 98)]), fill=INK, width=13 * S, joint="curve")
        poly(d, [(C + 18, C + 86), (C + 48, C + 87), (C + 46, C + 58), (C + 22, C + 58)], rgb("FFFFFF"), 7)
    poly(d, loop(C, C + 34, 26, wobble(rng, 2)), rgb("93AC66"), 8)
    return im


def iron_bark(hurt):
    """A log in armour: riveted plates, a visor with cold light behind it."""
    rng = np.random.default_rng(25)
    im, d = rim(rgb("3A3F57"), rgb("23273B"), rgb("7886A8"), rgb("4E5878"), rng, 24)
    quarter = [rgb("8593B6"), rgb("6C7A9C"), rgb("7886A8"), rgb("5F6C8E")]
    for i in range(4):
        poly(d, [(C, C)] + [polar(a, 196) for a in range(i * 90, i * 90 + 91, 5)], quarter[(i + 3) % 4], 8)
    for i in range(16):
        rivet(d, i * 22.5 + 11, 180, 9)
    d.line(pts([polar(-58, 150), polar(-30, 168)]), fill=rgb("B9C6E4"), width=9 * S)
    visor = [(C - 150, C - 62), (C - 60, C - 46), (C, C - 30), (C + 60, C - 46), (C + 150, C - 62), (C + 146, C + 12), (C + 60, C + 26), (C, C + 38), (C - 60, C + 26), (C - 146, C + 12)]
    poly(d, visor, rgb("151A2E"), 10)
    if hurt:
        for s in (-1, 1):
            cx = C + s * 82
            d.line(pts([(cx + s * 34, C - 42), (cx - s * 26, C - 16), (cx + s * 34, C + 6)]), fill=rgb("5CF2FF"), width=13 * S, joint="curve")
    else:
        for s in (-1, 1):
            poly(d, [(C + s * 32, C - 8), (C + s * 124, C - 44), (C + s * 118, C - 6), (C + s * 58, C + 8)], rgb("5CF2FF"))
            poly(d, [(C + s * 52, C - 6), (C + s * 108, C - 27), (C + s * 104, C - 10), (C + s * 66, C)], rgb("E6FEFF"))
    y0, y1 = (C + 66, C + 146) if hurt else (C + 76, C + 128)
    grille = [(C - 84, y0), (C + 84, y0), (C + 66, y1), (C - 66, y1)]
    poly(d, grille, rgb("151A2E"), 10)
    for i in range(1, 6):
        x = i / 6
        d.line(pts([(C - 84 + 168 * x, y0 + 4), (C - 66 + 132 * x, y1 - 4)]), fill=rgb("AAB7D6"), width=11 * S)
    return im


def king(hurt):
    """The Splinter King: spikes of torn wood all round, a gold crown, fire inside."""
    rng = np.random.default_rng(26)
    im, d = new(512, 512)
    spikes = []
    n = 26
    for i in range(n):
        a = 360 * i / n
        spikes += [polar(a, 212), polar(a + 7 + rng.uniform(-3, 3), R - rng.uniform(0, 10))]
    poly(d, spikes, rgb("7A1D2C"), 9)
    poly(d, loop(C, C, 208, wobble(rng, 2.5)), rgb("8E2230"), 8)
    poly(d, loop(C, C, 195, wobble(rng, 2)), rgb("C9363F"))
    rings(d, rgb("A02833"), (176, 150, 122, 94), rng)
    for a, k in ((115, 80), (205, 60), (262, 86)):
        p = [polar(a + rng.uniform(-4, 4), r) for r in range(200, 200 - k, -16)]
        d.line(pts(p), fill=INK, width=8 * S, joint="curve")
    fire, hot = rgb("FF8A1F"), rgb("FFD23D")
    if hurt:
        squeezed(d, 78, C - 6, 38)
        ouch(d, C + 98, 54, 38, "5E1420", "FF8A1F")
    else:
        for s in (-1, 1):
            poly(d, [(C + s * 22, C + 6), (C + s * 126, C - 50), (C + s * 126, C + 6), (C + s * 76, C + 32), (C + s * 36, C + 26)], hot, 10)
            disc(d, C + s * 76, C - 2, 15, rgb("C2260F"), 5)
        mouth = [(C - 120, C + 60), (C - 78, C + 82), (C - 44, C + 62), (C - 14, C + 84), (C + 14, C + 84), (C + 44, C + 62), (C + 78, C + 82),
                 (C + 120, C + 60), (C + 86, C + 124), (C + 46, C + 112), (C + 18, C + 140), (C - 18, C + 140), (C - 46, C + 112), (C - 86, C + 124)]
        poly(d, mouth, fire, 10)
    crown = [(C - 108, C - 66), (C - 124, C - 150), (C - 70, C - 112), (C - 42, C - 172), (C, C - 116), (C + 42, C - 172), (C + 70, C - 112), (C + 124, C - 150), (C + 108, C - 66)]
    poly(d, crown, rgb("FFC233"))
    poly(d, [(C - 113, C - 92), (C + 113, C - 92), (C + 108, C - 66), (C - 108, C - 66)], rgb("E0920F"))
    poly(d, crown, None, 10)
    for x, y in ((-124, -150), (-42, -172), (42, -172), (124, -150)):
        disc(d, C + x, C + y, 12, rgb("FFE48A"), 6)
    for x, c in ((-62, "3DE0FF"), (0, "E23B4E"), (62, "3DE0FF")):
        poly(d, [(C + x, C - 93), (C + x + 13, C - 79), (C + x, C - 65), (C + x - 13, C - 79)], rgb(c), 5)
    return im


BOSSES = (grinder, knotty, sawtooth, stump, iron_bark, king)


def bosses():
    for i, draw in enumerate(BOSSES):
        save(shrink(draw(False)), "blade_boss_%d" % (i + 1))
        save(shrink(draw(True)), "blade_boss_%d_hurt" % (i + 1))


# ---------------------------------------------------------------- what wears on a log, and what later stages add

def cracks():
    for level, starts in ((1, (35, 170, 285)), (2, (35, 98, 170, 232, 285, 338))):
        rng = np.random.default_rng(31)
        im, d = new(512, 512)
        for a in starts:
            p, r, t = [polar(a, 206)], 206, a
            depth = rng.uniform(95, 125) + 25 * level
            while r > 206 - depth:
                r -= rng.uniform(17, 27)
                t += rng.uniform(-9, 9)
                p.append(polar(t, r))
            for i in range(len(p) - 1):
                w = 15 * (1 - i / len(p)) + 4
                d.line(pts(p[i:i + 2]), fill=INK, width=int(w * S))
                disc(d, *p[i + 1], w * 0.42, INK)
            m = len(p) // 3
            x, y = p[m]
            side = polar(t + (24 if rng.random() < 0.5 else -24), 206 - depth * 0.62)
            d.line(pts([(x, y), side]), fill=INK, width=6 * S)
        save(shrink(im), "blade_cracks_%d" % level)


def arc_band(cx, cy, r0, r1, half, n=30):
    up = [math.radians(-90 - half + 2 * half * i / n) for i in range(n + 1)]
    return [(cx + math.cos(t) * r1, cy + math.sin(t) * r1) for t in up] + [(cx + math.cos(t) * r0, cy + math.sin(t) * r0) for t in reversed(up)]


def hazards():
    """All three are drawn pointing up, two pixels to a unit of the playfield."""
    # iron over a piece of the rim (radius 210): 36 degrees wide, its middle at the middle of the picture
    im, d = new(320, 184)
    cx, cy = 160, 92 + 2 * 200
    band = arc_band(cx, cy, 2 * 168, 2 * 226, 17.5)
    poly(d, band, rgb("8E99B4"))
    poly(d, arc_band(cx, cy, 2 * 168, 2 * 186, 17.5), rgb("6B7590"))
    poly(d, arc_band(cx, cy, 2 * 212, 2 * 220, 15), rgb("D5DDF0"))
    for a in (-13, 13):
        t = math.radians(-90 + a)
        disc(d, cx + math.cos(t) * 2 * 199, cy + math.sin(t) * 2 * 199, 12, rgb("E4E9F6"), 5)
    for a in (-6, 0, 6):  # a warning: no way in here
        t = math.radians(-90 + a)
        x, y = cx + math.cos(t) * 2 * 199, cy + math.sin(t) * 2 * 199
        d.line(pts([(x - 9, y + 17), (x + 9, y - 17)]), fill=rgb("FFC233"), width=11 * S)
    poly(d, band, None, 8)
    save(shrink(im), "blade_plate")

    # a thorn, tip up
    im, d = new(96, 200)
    shape = [(48, 8), (62, 70), (78, 192), (18, 192), (34, 70)]
    poly(d, shape, rgb("B0379A"))
    poly(d, [(48, 8), (62, 70), (78, 192), (50, 192)], rgb("7E2374"))
    poly(d, [(48, 8), (58, 54), (38, 54)], rgb("FFD23D"))
    poly(d, shape, None, 9)
    save(shrink(im), "blade_thorn")

    # the guard: a curved iron shield, 40 degrees of a ring of radius 365
    im, d = new(560, 180)
    cx, cy = 280, 84 + 2 * 365
    band = arc_band(cx, cy, 2 * 346, 2 * 384, 19)
    poly(d, band, rgb("7E8AA8"))
    poly(d, arc_band(cx, cy, 2 * 346, 2 * 358, 19), rgb("5B6580"))
    poly(d, arc_band(cx, cy, 2 * 374, 2 * 379, 17), rgb("D5DDF0"))
    for a in (-15.5, -8, 8, 15.5):
        t = math.radians(-90 + a)
        disc(d, cx + math.cos(t) * 2 * 365, cy + math.sin(t) * 2 * 365, 11, rgb("E4E9F6"), 5)
    poly(d, band, None, 9)
    disc(d, cx, cy - 2 * 365, 44, rgb("E23B4E"), 9)
    disc(d, cx, cy - 2 * 365, 25, rgb("FFC233"), 7)
    save(shrink(im), "blade_guard")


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
    bosses()
    cracks()
    hazards()
    k = knife()
    a = apple()
    glow()
    backdrop()
    tile(oak, k, a)
