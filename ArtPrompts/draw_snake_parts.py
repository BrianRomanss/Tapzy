"""
The snakes, the ladders and the two powers of Snakes & Ladders, drawn in code (backdrops and tiles: draw_snakes.py).

  python ArtPrompts/draw_snake_parts.py       writes straight into Assets/Tapzy/Resources/Art

- snake_body            one stretch of skin that repeats along the body: white with grey diamonds and black edges, tinted
- snake_head            the head from above, snout up, white with a black rim, tinted; snake_face lies over it (eyes, nostrils)
- snake_mouth           the open mouth that grows over the snout; snake_tongue flicks out from under it
- snakes_ladder         a ladder in three parts, bottom end (first quarter), one rung (middle half), top end; white, tinted
- snake_token_shine     the white glints over the tinted pawn
- power_shield, power_reroll    the two powers, in full colour
"""

import math

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

from draw_ludo import ART, INK, S, rgb, rimmed, rounded_poly, save

WHITE = (255, 255, 255, 255)


def body():
    w, h = 128 * S, 128 * S
    ys, xs = np.mgrid[0:h, 0:w].astype(np.float32)
    u, v = xs / w * 2 - 1, ys / h
    a = np.abs(u)
    base = np.full((h, w), 1.0, np.float32)
    # a row of diamonds down the back, darker, each with a light heart
    d = np.abs((v * 1.0) % 1 - 0.5) * 2          # 0 at the middle of the diamond, 1 between two
    shape = a / 0.62 + d / 0.86
    base = np.where(shape < 1, 0.70, base)
    base = np.where(shape < 0.42, 0.92, base)
    # round: darker towards the edges, a soft light along the left
    base *= 1 - 0.30 * np.clip((a - 0.45) / 0.45, 0, 1) ** 1.6
    base = np.minimum(1, base + 0.16 * np.exp(-((u + 0.42) / 0.12) ** 2))
    rim = 0.80
    ink = np.array(INK[:3], np.float32) / 255
    k = np.clip((a - rim) * w / 2 / 3 + 0.5, 0, 1)[..., None]
    px = base[..., None] * (1 - k) + ink * k
    alpha = np.clip((0.985 - a) * w / 2 / 5, 0, 1)
    im = Image.fromarray((np.dstack([px, alpha]) * 255).astype(np.uint8), "RGBA")
    save(im, "snake_body", (128, 128))


def smooth(points, n, soft):
    return rounded_poly((n, n), [(x * n / 200, y * n / 200) for x, y in points], soft)


def head():
    n = 200 * S
    # from the neck (below) out to the jaws and in again to a round snout (above)
    half = [(28, 196), (32, 168), (56, 140), (66, 108), (62, 78), (48, 48), (30, 26), (12, 16)]
    pts = [(100 + x, y) for x, y in half] + [(100 - x, y) for x, y in reversed(half)]
    m = smooth(pts, n, 22)
    im = rimmed(m, WHITE, 26)
    shade = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(shade)
    d.polygon([(n * x / 200, n * y / 200) for x, y in [(100, 88), (118, 122), (100, 158), (82, 122)]], fill=70)      # a diamond on the crown
    d.ellipse((n * 0.36, n * 0.80, n * 0.64, n * 1.1), fill=52)                                                     # under the jaw line
    im.paste(Image.new("RGBA", (n, n), (0, 0, 0, 255)), (0, 0), ImageChops.multiply(shade.filter(ImageFilter.GaussianBlur(3)), m))
    low = ImageChops.subtract(m, ImageChops.offset(m, -int(n * 0.045), 0))
    im.paste(Image.new("RGBA", (n, n), (0, 0, 0, 255)), (0, 0), low.point(lambda v: v // 5))
    glint = Image.new("L", (n, n), 0)
    ImageDraw.Draw(glint).ellipse((n * 0.33, n * 0.17, n * 0.47, n * 0.24), fill=255)
    im.paste(Image.new("RGBA", (n, n), WHITE), (0, 0), ImageChops.multiply(glint.rotate(42, center=(n * 0.4, n * 0.2)), m))
    save(im, "snake_head", (200, 200))

    face = Image.new("RGBA", (n, n), INK[:3] + (0,))
    d = ImageDraw.Draw(face)
    q = lambda x, y, r: tuple(int(v * n / 200) for v in (x - r, y - r, x + r, y + r))
    for s in (-1, 1):
        d.ellipse(q(100 + s * 40, 84, 25), fill=INK)
        d.ellipse(q(100 + s * 40, 84, 20), fill=WHITE)
        d.ellipse(q(100 + s * 37, 78, 11), fill=INK)
        d.ellipse(q(100 + s * 37 - 4, 73, 4), fill=WHITE)
        d.ellipse(q(100 + s * 11, 34, 4.5), fill=INK)
    save(face, "snake_face", (200, 200))


def mouth():
    n = 160 * S
    m = Image.new("L", (n, n), 0)
    ImageDraw.Draw(m).ellipse((n * 0.12, n * 0.14, n * 0.88, n * 0.9), fill=255)
    im = rimmed(m, rgb("8E1230"), 24)
    inside = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(inside)
    d.ellipse((n * 0.24, n * 0.26, n * 0.76, n * 0.78), fill=rgb("4F0618"))
    d.ellipse((n * 0.30, n * 0.62, n * 0.70, n * 1.02), fill=rgb("FF6B86"))
    for s in (-1, 1):
        c = 0.5 + s * 0.17
        d.polygon([(n * (c - 0.075), n * 0.15), (n * (c + 0.075), n * 0.15), (n * c, n * 0.43)], fill=WHITE)
    im.paste(inside, (0, 0), ImageChops.multiply(m, inside.getchannel("A")))
    save(im, "snake_mouth", (160, 160))


def tongue():
    w, h = 64 * S, 96 * S
    im = Image.new("RGBA", (w, h), INK[:3] + (0,))
    d = ImageDraw.Draw(im)
    lines = [[(32, 96), (32, 44)], [(32, 46), (14, 14)], [(32, 46), (50, 14)]]
    for width, colour in ((19, INK), (10, rgb("FF4D73"))):
        for l in lines:
            p = [(x * S, y * S) for x, y in l]
            d.line(p, fill=colour, width=width * S)
            for x, y in p:
                r = width * S / 2
                d.ellipse((x - r, y - r, x + r, y + r), fill=colour)
    save(im, "snake_tongue", (64, 96))


def ladder():
    w, h = 128 * S, 256 * S
    m = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(m)
    q = lambda *v: tuple(x * S for x in v)
    for y in (128,):
        d.rounded_rectangle(q(24, y - 11, 104, y + 11), 6 * S, fill=200)
    d.rounded_rectangle(q(12, 22, 38, 234), 13 * S, fill=255)
    d.rounded_rectangle(q(90, 22, 116, 234), 13 * S, fill=255)
    solid = m.point(lambda v: 255 if v > 90 else 0)
    im = rimmed(solid, WHITE, 28)
    grey = Image.new("L", (w, h), 255)
    d = ImageDraw.Draw(grey)
    d.rectangle(q(38, 117, 90, 139), fill=214)
    d.rectangle(q(38, 131, 90, 139), fill=168)
    for x in (12, 90):
        d.rectangle(q(x + 17, 0, x + 26, 256), fill=186)
        d.rectangle(q(x + 5, 0, x + 9, 256), fill=255)
    for x in (25, 103):
        d.ellipse(q(x - 6, 122, x + 6, 134), fill=140)  # the nail that holds the rung
    tone = Image.merge("RGB", (grey, grey, grey)).convert("RGBA")
    im.paste(tone, (0, 0), solid)
    save(im, "snakes_ladder", (128, 256))


def token_shine():
    n = 256 * S
    t = Image.open(ART / "snake_token.png").convert("RGBA").getchannel("A").resize((n, n), Image.LANCZOS)
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    d.ellipse((n * 0.395, n * 0.135, n * 0.485, n * 0.215), fill=235)
    d.ellipse((n * 0.50, n * 0.13, n * 0.535, n * 0.165), fill=190)
    d.line((n * 0.39, n * 0.46, n * 0.30, n * 0.62), fill=190, width=int(n * 0.034))
    d.arc((n * 0.20, n * 0.50, n * 0.82, n * 0.885), 112, 160, fill=200, width=int(n * 0.028))
    m = ImageChops.multiply(m.filter(ImageFilter.GaussianBlur(3)), t)
    out = Image.new("RGBA", (n, n), (255, 255, 255, 0))
    out.putalpha(m)
    save(out, "snake_token_shine", (256, 256))


def shield():
    n = 192 * S
    q = lambda pts: [(x * S, y * S) for x, y in pts]
    out = [(96, 14), (128, 30), (170, 36), (170, 88), (158, 130), (130, 160), (96, 180), (62, 160), (34, 130), (22, 88), (22, 36), (64, 30)]
    m = rounded_poly((n, n), q(out), 14)
    im = rimmed(m, rgb("FFC91F"), 26)
    inner = rounded_poly((n, n), q([(96 + (x - 96) * 0.76, 92 + (y - 92) * 0.76) for x, y in out]), 12)
    im.paste(Image.new("RGBA", (n, n), rgb("2F86FF")), (0, 0), inner)
    half = Image.new("L", (n, n), 0)
    ImageDraw.Draw(half).rectangle((96 * S, 0, n, n), fill=255)
    im.paste(Image.new("RGBA", (n, n), rgb("1D63D8")), (0, 0), ImageChops.multiply(inner, half))
    star = []
    for i in range(10):
        a, r = math.radians(-90 + i * 36), 38 if i % 2 == 0 else 17
        star.append((96 + r * math.cos(a), 92 + r * math.sin(a)))
    im.alpha_composite(rimmed(rounded_poly((n, n), q(star), 6), WHITE, 10))
    save(im, "power_shield", (192, 192))


def reroll():
    n = 192 * S
    # two arrows chasing each other round a die
    im = Image.new("RGBA", (n, n), INK[:3] + (0,))
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    c, r, w = 96, 70, 24
    for start in (200, 20):
        d.arc([(c - r - w / 2) * S, (c - r - w / 2) * S, (c + r + w / 2) * S, (c + r + w / 2) * S], start, start + 118, fill=255, width=w * S)
        a = math.radians(start + 118)
        at = lambda rad, ang: ((c + rad * math.cos(ang)) * S, (c + rad * math.sin(ang)) * S)
        d.polygon([at(r - 28, a - 0.04), at(r + 28, a - 0.04), at(r, a + 0.62)], fill=255)
    im.alpha_composite(rimmed(m, rgb("FF8A1F"), 22))
    die = Image.new("L", (n, n), 0)
    ImageDraw.Draw(die).rounded_rectangle([60 * S, 60 * S, 132 * S, 132 * S], 17 * S, fill=255)
    die = die.rotate(12, resample=Image.BICUBIC)
    im.alpha_composite(rimmed(die, WHITE, 20))
    dots = Image.new("RGBA", (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(dots)
    for x, y in ((78, 78), (96, 96), (114, 114), (78, 114), (114, 78)):
        d.ellipse([(x - 7) * S, (y - 7) * S, (x + 7) * S, (y + 7) * S], fill=INK)
    im.alpha_composite(dots.rotate(12, resample=Image.BICUBIC))
    save(im, "power_reroll", (192, 192))


if __name__ == "__main__":
    for part in (body, head, mouth, tongue, ladder, token_shine, shield, reroll):
        part()
