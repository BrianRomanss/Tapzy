"""
Draws the UI kit's plain symbols in code: white with a black outline and a grey lower edge, like the ones cut from kit_ui.png.
The game tints them. Shapes are given on a 1000 x 1000 board and saved at 256.

  py -3 ArtPrompts/draw_symbols.py
"""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy.ndimage import distance_transform_edt

ROOT = Path(__file__).resolve().parent
S = 1000
RIM = 40        # black outline
LINE = 34       # black lines inside a symbol
EDGE = 34       # height of the grey lower edge


class Mask:
    def __init__(self):
        self.im = Image.new("L", (S, S), 0)
        self.d = ImageDraw.Draw(self.im)

    def box(self, x0, y0, x1, y1, r=0, on=255):
        self.d.rounded_rectangle([x0, y0, x1, y1], r, fill=on)
        return self

    def disc(self, x, y, r, on=255):
        self.d.ellipse([x - r, y - r, x + r, y + r], fill=on)
        return self

    def poly(self, *pts, on=255):
        self.d.polygon(pts, fill=on)
        return self

    def line(self, pts, w, on=255):
        self.d.line(pts, fill=on, width=w, joint="curve")
        for x, y in pts:
            self.disc(x, y, w / 2, on)
        return self

    def arc(self, x, y, r, a0, a1, w, on=255):
        """An arc with round ends; angles in degrees, clockwise from the right."""
        pts = [(x + r * np.cos(np.radians(a)), y + r * np.sin(np.radians(a))) for a in np.linspace(a0, a1, 40)]
        return self.line(pts, w, on)

    def array(self):
        return np.asarray(self.im) > 127


def soften(mask, r):
    """Rounds outer corners by r."""
    core = distance_transform_edt(mask) > r
    return distance_transform_edt(~core) <= r


def save(name, shape, ink=None, corners=14):
    """shape: the white body. ink: black details drawn on top of it."""
    body = soften(shape.array(), corners)
    low = np.zeros_like(body)
    low[:-EDGE] = body[EDGE:]             # the body moved up: what it no longer covers is the grey lower edge
    rim = distance_transform_edt(~body) <= RIM
    drop = np.zeros_like(rim)
    drop[14:] = rim[:-14]                 # the outline is a little heavier below
    rgb = np.zeros((S, S, 3), np.uint8)
    rgb[body] = (196, 200, 214)
    rgb[body & low] = 255
    if ink is not None:
        rgb[ink.array() & rim] = 0
    a = ((rim | drop) * 255).astype(np.uint8)
    ys, xs = np.nonzero(a)
    im = Image.fromarray(np.dstack([rgb, a]), "RGBA").crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))
    k = 236 / max(im.size)
    im = im.resize((round(im.width * k), round(im.height * k)), Image.LANCZOS)
    out = Image.new("RGBA", (256, 256), (0, 0, 0, 0))
    out.paste(im, ((256 - im.width) // 2, (256 - im.height) // 2))
    for folder in (ROOT / "sprites", ROOT.parent / "Assets" / "Tapzy" / "Resources" / "Art"):
        out.save(folder / f"{name}.png")


def main():
    save("ip_check", Mask().line([(200, 520), (400, 720), (800, 280)], 170))
    save("ip_cross", Mask().line([(270, 270), (730, 730)], 170).line([(730, 270), (270, 730)], 170))
    save("ip_back", Mask().poly((110, 500), (500, 130), (500, 340), (870, 340), (870, 660), (500, 660), (500, 870)), corners=44)
    save("ip_info", Mask().disc(500, 200, 105).box(400, 370, 600, 860, 70))
    # game controller: two grips joined by a body, a cross on the left and two buttons on the right
    pad = Mask().box(150, 270, 850, 620, 170).disc(235, 600, 165).disc(765, 600, 165).poly((150, 440), (850, 440), (920, 640), (640, 600), (360, 600), (80, 640))
    keys = Mask().line([(320, 380), (320, 500)], 52).line([(260, 440), (380, 440)], 52).disc(640, 490, 42).disc(735, 395, 42)
    save("ip_games", pad, keys, 60)
    # clipboard with three lines
    save("ip_missions", Mask().box(190, 170, 810, 900, 80).box(350, 90, 650, 260, 60),
         Mask().box(330, 246, 670, 280, 10).line([(330, 420), (670, 420)], 52).line([(330, 570), (670, 570)], 52).line([(330, 720), (560, 720)], 52))
    # shopping bag
    bag = Mask().poly((190, 340), (810, 340), (870, 890), (130, 890)).arc(500, 350, 170, 180, 360, 70)
    save("ip_shop", bag, Mask().box(190, 322, 810, 352).arc(500, 440, 130, 20, 160, 46), 22)
    # gift box with a bow
    gift = Mask().box(190, 470, 810, 900, 40).box(130, 330, 870, 520, 40).disc(385, 220, 120).disc(615, 220, 120).disc(500, 290, 70)
    save("ip_redeem", gift, Mask().box(150, 505, 850, 539).box(413, 345, 447, 900).box(553, 345, 587, 900).box(140, 316, 860, 348).disc(385, 222, 44).disc(615, 222, 44))
    # two joined notes
    save("ip_music", Mask().disc(280, 770, 125).disc(710, 690, 125).box(325, 250, 405, 770).box(755, 170, 835, 690).poly((325, 220), (835, 110), (835, 330), (325, 440)))
    # bell
    save("ip_bell", Mask().disc(500, 140, 62).disc(500, 400, 250).poly((250, 400), (750, 400), (800, 660), (200, 660)).box(120, 640, 880, 770, 65).disc(500, 830, 95),
         Mask().box(120, 762, 880, 796), 30)
    # phone with shaking lines either side
    shake = Mask().box(330, 120, 670, 880, 70)
    for x, a in ((330, 1), (670, -1)):
        shake.line([(x - a * 120, 350), (x - a * 120, 650)], 62).line([(x - a * 250, 430), (x - a * 250, 570)], 62)
    save("ip_vibrate", shake, Mask().box(385, 200, 615, 234).box(385, 730, 615, 764).box(385, 200, 419, 764).box(581, 200, 615, 764).disc(500, 822, 26))
    # pointing hand, for showing new players what to do: one finger up, three folded, the thumb out to the left
    hand = Mask().line([(400, 170), (400, 620)], 150).box(325, 500, 830, 850, 150).line([(545, 490), (545, 640)], 140).line([(662, 510), (662, 660)], 136)
    hand.line([(770, 560), (770, 680)], 126).line([(215, 545), (395, 740)], 128).box(400, 760, 745, 950, 40)
    save("ip_hand", hand, Mask().line([(476, 545), (476, 650)], LINE).line([(604, 545), (604, 660)], LINE).line([(718, 575), (718, 665)], LINE), 26)


if __name__ == "__main__":
    main()
