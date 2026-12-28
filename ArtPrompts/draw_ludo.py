"""
Ludo's flat art and the emotes every board game shares, drawn in code (the dice and pawn are renders: Tools/Blender/dice_tokens.py).

  python ArtPrompts/draw_ludo.py         writes straight into Assets/Tapzy/Resources/Art

- bg_ludo               night-purple stripes with a soft light behind the board, faint dice and stars
- ludo_star             the mark of a safe square: white with a black rim, tinted
- ludo_arrow            where a colour turns off the track towards home, white, tinted
- ludo_wedge            one quarter of the home square, white with black edges, tinted
- ludo_token_shine      the white glints that lie over the tinted pawn
- emote_<name>          laugh, love, cool, wow, cry, angry
- emote_bubble          the white speech bubble they come in, its tail at the bottom
"""

import math
from pathlib import Path

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

ART = Path(__file__).resolve().parent.parent / "Assets" / "Tapzy" / "Resources" / "Art"
S = 4  # drawn this many times too big, then shrunk smoothly
INK = (20, 14, 40, 255)


def rgb(h, a=255):
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4)) + (a,)


def save(im, name, size):
    im.resize(size, Image.LANCZOS).save(ART / (name + ".png"))
    print(name, size)


def star_points(cx, cy, outer, inner, n=5, turn=-90):
    pts = []
    for i in range(n * 2):
        a, r = math.radians(turn + i * 180 / n), outer if i % 2 == 0 else inner
        pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
    return pts


def rounded_poly(size, pts, soft):
    """A polygon with its corners rounded off, as a mask."""
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    return m.filter(ImageFilter.GaussianBlur(soft)).point(lambda v: 0 if v < 118 else 255 if v > 138 else int((v - 118) * 12.75))


def rimmed(mask, fill, rim):
    """The mask filled with a colour and a black rim of this many pixels round it."""
    grown = mask.filter(ImageFilter.MaxFilter(rim * 2 + 1)).filter(ImageFilter.GaussianBlur(1.2))
    out = Image.new("RGBA", mask.size, INK[:3] + (0,))
    out.paste(Image.new("RGBA", mask.size, INK), (0, 0), grown)
    out.paste(Image.new("RGBA", mask.size, fill), (0, 0), mask)
    return out


# ---------- the backdrop ----------

def backdrop():
    W, H = 1080, 2400
    ys, xs = np.mgrid[0:H, 0:W].astype(np.float32)
    a, b = np.array(rgb("3B2A72")[:3], np.float32), np.array(rgb("463284")[:3], np.float32)
    band = ((xs + ys) / 118) % 2
    k = np.clip(np.minimum(np.abs(band - 0), np.minimum(np.abs(band - 1), np.abs(band - 2))) * 118 / 1.6, 0, 1)
    stripe = np.where(band < 1, 0.5 - 0.5 * k, 0.5 + 0.5 * k)[..., None]
    px = a * (1 - stripe) + b * stripe
    far = np.hypot((xs - W / 2) / (W * 0.95), (ys - H * 0.48) / (H * 0.56))
    px = px * (1.26 - 0.62 * np.clip(far, 0, 1.2) ** 1.5)[..., None]
    im = Image.fromarray(np.clip(px, 0, 255).astype(np.uint8), "RGB").convert("RGBA")
    # faint toys floating about: dice and stars, in the parts the board does not cover
    rng = np.random.default_rng(12)
    layer = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    spots = [(120, 150), (430, 90), (760, 210), (980, 90), (250, 330), (620, 380), (930, 400), (90, 2010), (360, 2110), (700, 2050), (980, 2160),
             (180, 2290), (560, 2300), (860, 2330), (60, 560), (1010, 1880)]
    for i, (x, y) in enumerate(spots):
        size = int(rng.uniform(70, 120))
        t = Image.new("RGBA", (size * 2, size * 2), (0, 0, 0, 0))
        d = ImageDraw.Draw(t)
        ink = (255, 255, 255, 22)
        if i % 2 == 0:
            q = size // 2
            d.rounded_rectangle((q, q, q + size, q + size), size // 5, fill=ink)
            for (px_, py_) in [(0.27, 0.27), (0.73, 0.73), (0.5, 0.5), (0.27, 0.73), (0.73, 0.27)][:5 if i % 4 == 0 else 3]:
                r = size * 0.09
                d.ellipse((q + size * px_ - r, q + size * py_ - r, q + size * px_ + r, q + size * py_ + r), fill=(0, 0, 0, 0))
        else:
            d.polygon(star_points(size, size, size * 0.5, size * 0.23), fill=ink)
        t = t.rotate(float(rng.uniform(-28, 28)), Image.BICUBIC)
        layer.alpha_composite(t, (max(0, min(W - size * 2, x - size)), max(0, min(H - size * 2, y - size))))
    im.alpha_composite(layer)
    im.convert("RGB").save(ART / "bg_ludo.png")
    print("bg_ludo", (W, H))


# ---------- the board ----------

def star():
    n = 96 * S
    m = rounded_poly((n, n), star_points(n / 2, n / 2 + 8, n * 0.42, n * 0.205), 9)
    save(rimmed(m, (255, 255, 255, 255), 16), "ludo_star", (96, 96))


def arrow():
    n = 96 * S
    c = n / 2
    pts = [(c, n * 0.14), (n * 0.84, n * 0.5), (n * 0.63, n * 0.5), (n * 0.63, n * 0.84), (n * 0.37, n * 0.84), (n * 0.37, n * 0.5), (n * 0.16, n * 0.5)]
    save(rimmed(rounded_poly((n, n), pts, 7), (255, 255, 255, 255), 14), "ludo_arrow", (96, 96))


def wedge():
    """Points up: its tip is the middle of the home square, its base the edge."""
    w, h = 408 * 2, 204 * 2
    im = Image.new("RGBA", (w, h), (255, 255, 255, 0))
    d = ImageDraw.Draw(im)
    d.polygon([(0, h), (w, h), (w / 2, 0)], fill=INK)
    e = 11
    d.polygon([(e * 2.4, h), (w - e * 2.4, h), (w / 2, e * 1.4)], fill=(255, 255, 255, 255))
    d.polygon([(w * 0.30, h), (w * 0.70, h), (w / 2, h * 0.58)], fill=(226, 226, 226, 255))  # a softer inner triangle
    save(im, "ludo_wedge", (408, 204))


def token_shine():
    n = 256 * S
    t = Image.open(ART / "ludo_token.png").convert("RGBA").getchannel("A").resize((n, n), Image.LANCZOS)
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    d.ellipse((n * 0.375, n * 0.075, n * 0.475, n * 0.165), fill=235)                 # on the head
    d.ellipse((n * 0.485, n * 0.095, n * 0.52, n * 0.13), fill=190)
    d.chord((n * 0.18, n * 0.6, n * 0.62, n * 0.96), 128, 212, fill=0)
    d.arc((n * 0.215, n * 0.585, n * 0.80, n * 0.955), 120, 196, fill=200, width=int(n * 0.03))  # along the foot
    d.line((n * 0.43, n * 0.44, n * 0.385, n * 0.6), fill=150, width=int(n * 0.028))    # down the body
    m = ImageChops.multiply(m.filter(ImageFilter.GaussianBlur(3)), t)
    out = Image.new("RGBA", (n, n), (255, 255, 255, 0))
    out.putalpha(m)
    save(out, "ludo_token_shine", (256, 256))


# ---------- emotes ----------

E = 256 * S


def p(v):
    return v * E / 256


def head(top, low, rim="8A4A00"):
    """The round face, lighter at the top, with a glint."""
    im = Image.new("RGBA", (E, E), INK[:3] + (0,))
    d = ImageDraw.Draw(im)
    d.ellipse((p(14), p(14), p(242), p(242)), fill=INK)
    mask = Image.new("L", (E, E), 0)
    ImageDraw.Draw(mask).ellipse((p(23), p(23), p(233), p(233)), fill=255)
    ys = np.linspace(0, 1, E)[:, None, None]
    grad = np.array(rgb(top)[:3])[None, None] * (1 - ys) + np.array(rgb(low)[:3])[None, None] * ys
    im.paste(Image.fromarray(np.broadcast_to(grad, (E, E, 3)).astype(np.uint8), "RGB"), (0, 0), mask)
    inner = Image.new("L", (E, E), 0)
    ImageDraw.Draw(inner).ellipse((p(23), p(17), p(233), p(222)), fill=255)
    low_rim = ImageChops.subtract(mask, inner)
    im.paste(Image.new("RGBA", (E, E), rgb(rim, 255)), (0, 0), low_rim.point(lambda v: int(v * 0.42)))
    shine = Image.new("L", (E, E), 0)
    ImageDraw.Draw(shine).ellipse((p(58), p(32), p(142), p(66)), fill=150)
    im.paste(Image.new("RGBA", (E, E), (255, 255, 255, 255)), (0, 0), shine.rotate(16, center=(p(100), p(50))).filter(ImageFilter.GaussianBlur(p(3))))
    return im


def curve(d, box, a, b, width, fill=INK):
    """An arc with round ends."""
    x0, y0, x1, y1 = (p(v) for v in box)
    w = p(width)
    d.arc((x0, y0, x1, y1), a, b, fill=fill, width=int(w))
    cx, cy, rx, ry = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2 - w / 2, (y1 - y0) / 2 - w / 2
    for t in (a, b):
        x, y = cx + rx * math.cos(math.radians(t)), cy + ry * math.sin(math.radians(t))
        d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=fill)


def line(d, pts, width, fill=INK):
    w = p(width)
    q = [(p(x), p(y)) for (x, y) in pts]
    d.line(q, fill=fill, width=int(w), joint="curve")
    for (x, y) in q:
        d.ellipse((x - w / 2, y - w / 2, x + w / 2, y + w / 2), fill=fill)


def mouth(im, box, tongue=True, flat=True):
    """An open laughing mouth: flat top, round bottom, teeth and tongue."""
    m = Image.new("L", (E, E), 0)
    d = ImageDraw.Draw(m)
    x0, y0, x1, y1 = (p(v) for v in box)
    if flat:
        d.chord((x0, y0 - (y1 - y0), x1, y1), 0, 180, fill=255)
    else:
        d.ellipse((x0, y0, x1, y1), fill=255)
    rim = m.filter(ImageFilter.MaxFilter(int(p(5)) // 2 * 2 + 1))
    im.paste(Image.new("RGBA", (E, E), INK), (0, 0), rim)
    im.paste(Image.new("RGBA", (E, E), rgb("7A1230")), (0, 0), m)
    inside = Image.new("RGBA", (E, E), (0, 0, 0, 0))
    di = ImageDraw.Draw(inside)
    if tongue:
        di.ellipse((x0 + (x1 - x0) * 0.2, y1 - (y1 - y0) * 0.42, x1 - (x1 - x0) * 0.2, y1 + (y1 - y0) * 0.45), fill=rgb("FF6B86"))
    if flat:
        di.rounded_rectangle((x0 + (x1 - x0) * 0.08, y0 - p(12), x1 - (x1 - x0) * 0.08, y0 + (y1 - y0) * 0.24), p(6), fill=(255, 255, 255, 255))
    im.paste(inside, (0, 0), ImageChops.multiply(m, inside.getchannel("A")))


def drop(im, cx, cy, size, turn=0.0):
    """A blue tear: round below, pointed above."""
    m = Image.new("L", (E, E), 0)
    d = ImageDraw.Draw(m)
    r = size * 0.5
    d.ellipse((p(cx - r), p(cy - r), p(cx + r), p(cy + r)), fill=255)
    d.polygon([(p(cx - r * 0.93), p(cy - r * 0.35)), (p(cx + r * 0.93), p(cy - r * 0.35)), (p(cx), p(cy - size * 1.25))], fill=255)
    m = m.rotate(turn, center=(p(cx), p(cy)), resample=Image.BICUBIC)
    im.alpha_composite(rimmed(m, rgb("4FC3FF"), int(p(4))))
    g = Image.new("RGBA", (E, E), (0, 0, 0, 0))
    ImageDraw.Draw(g).ellipse((p(cx - r * 0.55), p(cy - r * 0.35), p(cx - r * 0.1), p(cy + r * 0.25)), fill=(255, 255, 255, 210))
    im.alpha_composite(g)


def heart(im, cx, cy, size):
    pts = []
    for i in range(120):
        t = i / 120 * 2 * math.pi
        x, y = 16 * math.sin(t) ** 3, -(13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t))
        pts.append((p(cx + x * size / 34), p(cy + y * size / 34)))
    m = Image.new("L", (E, E), 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    im.alpha_composite(rimmed(m, rgb("FF2F55"), int(p(4.5))))
    g = Image.new("RGBA", (E, E), (0, 0, 0, 0))
    ImageDraw.Draw(g).ellipse((p(cx - size * 0.32), p(cy - size * 0.3), p(cx - size * 0.1), p(cy - size * 0.1)), fill=(255, 255, 255, 220))
    im.alpha_composite(g)


YELLOW = ("FFE45C", "FFB21E")


def laugh():
    im = head(*YELLOW)
    d = ImageDraw.Draw(im)
    curve(d, (56, 82, 112, 132), 200, 340, 11)
    curve(d, (144, 82, 200, 132), 200, 340, 11)
    mouth(im, (66, 134, 190, 206))
    drop(im, 45, 142, 40, -42)
    drop(im, 211, 142, 40, 42)
    return im


def love():
    im = head(*YELLOW)
    heart(im, 82, 103, 76)
    heart(im, 174, 103, 76)
    mouth(im, (80, 156, 176, 210))
    return im


def cool():
    im = head(*YELLOW)
    d = ImageDraw.Draw(im)
    d.rounded_rectangle((p(28), p(84), p(228), p(98)), p(6), fill=INK)
    for (x0, x1) in ((40, 122), (134, 216)):
        d.rounded_rectangle((p(x0), p(84), p(x1), p(138)), p(22), fill=INK)
        d.rounded_rectangle((p(x0), p(84), p(x1), p(108)), p(5), fill=INK)
    g = Image.new("RGBA", (E, E), (0, 0, 0, 0))
    dg = ImageDraw.Draw(g)
    for x in (56, 150):
        dg.line((p(x + 20), p(92), p(x + 2), p(124)), fill=(120, 190, 255, 230), width=int(p(9)))
        dg.line((p(x + 34), p(92), p(x + 20), p(118)), fill=(120, 190, 255, 150), width=int(p(5)))
    im.alpha_composite(g)
    curve(ImageDraw.Draw(im), (84, 122, 180, 198), 25, 150, 11)
    return im


def wow():
    im = head(*YELLOW)
    d = ImageDraw.Draw(im)
    for x in (88, 168):
        d.ellipse((p(x - 24), p(76), p(x + 24), p(130)), fill=INK)
        d.ellipse((p(x - 18), p(82), p(x + 18), p(124)), fill=(255, 255, 255, 255))
        d.ellipse((p(x - 9), p(94), p(x + 9), p(114)), fill=INK)
    curve(d, (60, 44, 112, 84), 205, 330, 9)
    curve(d, (144, 44, 196, 84), 210, 335, 9)
    mouth(im, (100, 146, 156, 214), flat=False)
    return im


def cry():
    im = head(*YELLOW)
    d = ImageDraw.Draw(im)
    for (x0, x1) in ((66, 104), (152, 190)):  # two streams down the cheeks
        d.rounded_rectangle((p(x0 - 4), p(116), p(x1 + 4), p(226)), p(16), fill=INK)
        d.rounded_rectangle((p(x0), p(116), p(x1), p(222)), p(13), fill=rgb("4FC3FF"))
        d.rounded_rectangle((p(x0 + 7), p(126), p(x0 + 15), p(206)), p(4), fill=(255, 255, 255, 200))
    cut = Image.new("L", (E, E), 0)
    ImageDraw.Draw(cut).ellipse((p(14), p(14), p(242), p(242)), fill=255)
    im.putalpha(ImageChops.multiply(im.getchannel("A"), cut))
    d = ImageDraw.Draw(im)
    curve(d, (56, 84, 114, 126), 20, 160, 11)
    curve(d, (142, 84, 200, 126), 20, 160, 11)
    line(d, [(58, 84), (92, 68)], 9)
    line(d, [(198, 84), (164, 68)], 9)
    mouth(im, (106, 148, 150, 204), tongue=True, flat=False)
    return im


def angry():
    im = head("FF8A5C", "F0342E", "6A0010")
    d = ImageDraw.Draw(im)
    for x in (90, 166):
        d.ellipse((p(x - 17), p(100), p(x + 17), p(138)), fill=INK)
        d.ellipse((p(x - 8), p(106), p(x + 2), p(118)), fill=(255, 255, 255, 230))
    line(d, [(58, 78), (112, 104)], 14)
    line(d, [(198, 78), (144, 104)], 14)
    d.rounded_rectangle((p(80), p(160), p(176), p(200)), p(15), fill=INK)
    d.rounded_rectangle((p(87), p(167), p(169), p(193)), p(9), fill=(255, 255, 255, 255))
    for x in (107.5, 128, 148.5):
        d.line((p(x), p(166), p(x), p(194)), fill=INK, width=int(p(5)))
    d.line((p(86), p(180), p(170), p(180)), fill=INK, width=int(p(5)))
    return im


def bubble():
    n = 256 * S
    m = Image.new("L", (n, n), 0)
    d = ImageDraw.Draw(m)
    d.rounded_rectangle((n * 0.06, n * 0.05, n * 0.94, n * 0.81), n * 0.24, fill=255)
    d.polygon([(n * 0.34, n * 0.74), (n * 0.62, n * 0.74), (n * 0.40, n * 0.96)], fill=255)
    save(rimmed(m, (255, 255, 255, 255), int(n * 0.022)), "emote_bubble", (256, 256))


if __name__ == "__main__":
    backdrop()
    star()
    arrow()
    wedge()
    token_shine()
    for draw in (laugh, love, cool, wow, cry, angry):
        save(draw(), "emote_" + draw.__name__, (256, 256))
    bubble()
