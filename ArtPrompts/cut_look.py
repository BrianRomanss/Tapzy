"""
Cuts the big game pictures (hero_<game id>.png) out of the approved Home picture, refs/look_home_b.png.

  py -3 ArtPrompts/cut_look.py              write ArtPrompts/sprites/ and Assets/Tapzy/Resources/Art/
  py -3 ArtPrompts/cut_look.py --no-install only ArtPrompts/sprites/

Every object there has a dark outline, so a fill that starts at the crop's edge and stops at dark pixels finds the
background. A few spots need help and are drawn by hand below: the open end of the pool cue, the carrom board's edge
where white speed lines cross it, and the bottom of the log, which the word BLADE covers.
hero_juice_slash is not in that picture: it is a normal prompt, cut with cut.py.
"""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw
from scipy import ndimage

ROOT = Path(__file__).resolve().parent
SPRITES = ROOT / "sprites"
UNITY_ART = ROOT.parent / "Assets" / "Tapzy" / "Resources" / "Art"
S = 4            # work at 4x for smooth edges
SIZE, PAD = 640, 0.04


def crop(look, box):
    c = look.crop(box)
    return c.resize((c.width * S, c.height * S), Image.LANCZOS)


def lum(img):
    return np.asarray(img).astype(np.float32) @ np.array([0.3, 0.59, 0.11], np.float32)


def solid(img, dark, clean_edges=True):
    """Everything the background fill cannot reach. Things that run into the crop's edge are dropped."""
    wall = lum(img) < dark
    lab, _ = ndimage.label(~wall)
    rim = np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))
    keep = ~np.isin(lab, rim[rim > 0])
    if clean_edges:
        lab, _ = ndimage.label(keep)
        rim = np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))
        keep &= ~np.isin(lab, rim[rim > 0])
    # thin leftovers of drop shadows, and specks
    keep = ndimage.binary_opening(keep, iterations=S)
    lab, n = ndimage.label(keep)
    if n:
        sizes = ndimage.sum(keep, lab, range(1, n + 1))
        keep = np.isin(lab, 1 + np.flatnonzero(sizes > 900 * S))
    return keep


def opened(mask, r):
    """Removes everything thinner than 2r pixels, keeping round shapes round."""
    core = ndimage.distance_transform_edt(mask) > r
    return ndimage.distance_transform_edt(~core) <= r


def poly_mask(shape, points):
    m = Image.new("L", (shape[1], shape[0]))
    ImageDraw.Draw(m).polygon([(x * S, y * S) for x, y in points], fill=255)
    return np.asarray(m) > 0


def cutout(img, keep):
    """RGBA with soft edges; the last pixels before the edge fade to the outline's black, so no background tint shows."""
    alpha = ndimage.gaussian_filter(keep.astype(np.float32), 1.6)
    inside = ndimage.distance_transform_edt(keep)
    rgb = np.asarray(img).astype(np.float32)
    edge = np.clip(1 - inside / (1.0 * S), 0, 1)[..., None] * 0.75
    rgb = rgb * (1 - edge) + np.array([20, 14, 16], np.float32) * edge
    return Image.fromarray(np.dstack([rgb, alpha * 255]).clip(0, 255).astype(np.uint8), "RGBA")


def save(name, art, install):
    art = art.crop(art.getchannel("A").point(lambda v: 255 if v > 24 else 0).getbbox())
    room = SIZE * (1 - PAD * 2)
    k = min(room / art.width, room / art.height)
    art = art.resize((round(art.width * k), round(art.height * k)), Image.LANCZOS)
    # as wide as the others but only as tall as it needs, in steps of 4 so phones can compress it
    tall = -(-(art.height + round(SIZE * PAD * 2)) // 4) * 4
    out = Image.new("RGBA", (SIZE, tall))
    out.paste(art, ((SIZE - art.width) // 2, (tall - art.height) // 2))
    for folder in [SPRITES] + ([UNITY_ART] if install else []):
        out.save(folder / f"hero_{name}.png")
    print(f"  hero_{name}: {art.width}x{art.height}, scaled {k * S:.2f}x")


def pool(look):
    box = (84, 1582, 482, 1866)
    img = crop(look, box)
    # close the cue where it runs off the tile, a little before the tile's edge
    d = ImageDraw.Draw(img)
    p, q = (354, 52), (373.5, 68)
    d.line([(p[0] * S, p[1] * S), (q[0] * S, q[1] * S)], fill=(22, 14, 12), width=4 * S)
    yy, xx = np.mgrid[0:img.height, 0:img.width] / S
    beyond = ((xx - p[0]) * (q[1] - p[1]) - (yy - p[1]) * (q[0] - p[0]) > 2 * np.hypot(q[0] - p[0], q[1] - p[1])) & (xx > 330) & (yy < 110)
    a = np.asarray(img).copy()
    a[beyond] = (40, 140, 180)
    img = Image.fromarray(a)
    return cutout(img, solid(img, 70))


def ludo(look):
    img = crop(look, (558, 1582, 957, 1866))
    keep = solid(img, 95)
    # the red pawn would vanish on the red card: make it blue
    hsv = np.asarray(img.convert("HSV")).copy()
    pawn = keep & (np.mgrid[0:img.height, 0:img.width][1] < 125 * S) & (hsv[..., 1] > 60) & ((hsv[..., 0] < 22) | (hsv[..., 0] > 225))
    hsv[..., 0] = np.where(pawn, 152, hsv[..., 0])
    return cutout(Image.fromarray(hsv, "HSV").convert("RGB"), keep)


def snakes(look):
    img = crop(look, (1031, 1582, 1432, 1868))
    keep = solid(img, 95)
    # the card's yellow shows between the rungs
    a = np.asarray(img).astype(np.int16)
    yellow = (abs(a - np.array([255, 222, 60])).sum(axis=2) < 110) & (np.mgrid[0:img.height, 0:img.width][1] > 190 * S)
    lab, n = ndimage.label(ndimage.binary_opening(yellow & keep, iterations=3))
    big = 1 + np.flatnonzero(ndimage.sum(yellow, lab, range(1, n + 1)) > 60 * S * S)
    return cutout(img, keep & ~ndimage.binary_dilation(np.isin(lab, big), iterations=5))


def blade(look):
    x0, y0 = 1010, 2035
    look = look.copy()
    # the log's hidden bottom, in the coordinates of the big log: front ellipse, and the same ellipse further back
    ox, oy, hide = 1130, 2070, 247
    big = look.crop((ox, oy, ox + 290, oy + 330)).resize((290 * S, 330 * S), Image.LANCZOS)
    new = Image.new("RGB", big.size, (90, 190, 80))
    d = ImageDraw.Draw(new)

    def ellipse(cx, rx, ry, fill):
        d.ellipse([(cx - rx) * S, (148 - ry) * S, (cx + rx) * S, (148 + ry) * S], fill=fill)
    line, bark, band, cream = (62, 33, 24), (100, 57, 37), (180, 111, 67), (246, 201, 139)
    for shrink, fill in ((0, line), (4, bark)):
        ellipse(168, 100 - shrink, 117 - shrink, fill)
        d.rectangle([131 * S, 148 * S, 168 * S, (265 - shrink) * S], fill=fill)
    ellipse(131.5, 100, 117, line)
    ellipse(131.5, 96, 113, band)
    ellipse(131.5, 84, 102, cream)
    big.paste(new.crop((0, hide * S, big.width, big.height)), (0, hide * S))
    look.paste(big.resize((290, 330), Image.LANCZOS), (ox, oy))
    ImageDraw.Draw(look).rectangle([x0, oy + hide, ox - 1, oy + 330], fill=(90, 190, 80))
    img = crop(look, (x0, y0, 1420, y0 + 325))
    keep = solid(img, 95)
    # the log's face is too light for the fill to stop at everywhere: it is solid
    log = Image.new("L", img.size)
    d = ImageDraw.Draw(log)
    for cx in (131.5, 166):
        x, y = cx + ox - x0, 148 + oy - y0
        d.ellipse([(x - 97) * S, (y - 107) * S, (x + 97) * S, (y + 108) * S], fill=255)
    return cutout(img, keep | (np.asarray(log) > 0))


# the carrom board's outer edge, clockwise from the top corner
BOARD = [(392, 15), (405, 11.7), (418, 12.7), (428, 17.3), (436, 26), (613.3, 315), (618.5, 329), (617.3, 347), (613.3, 365), (606.7, 376.7), (595, 383.3),
         (206.7, 507.3), (196.7, 509), (185, 506.7), (175, 501.7), (166.7, 492.7), (16.7, 181.7), (12.7, 168.3), (12.3, 128.3), (16, 116.7), (25, 108.3)]
# where white speed lines cross that edge: the outline is redrawn there
STREAKS = [((125, 45), (215, 105)), ((450, 60), (520, 145)), ((60, 280), (170, 440)), ((395, 385), (520, 455))]


def carrom(look):
    ox, oy = 120, 530
    full = Image.new("RGB", (720 * S, 620 * S))
    left, top = 45, 40  # room round the board for the coins
    full.paste(crop(look, (ox - left, oy - top, ox - left + 720, oy - top + 620)))
    shift = [(x + left, y + top) for x, y in BOARD]
    d = ImageDraw.Draw(full)
    loop = shift + shift[:1]
    for (x1, y1), (x2, y2) in STREAKS:
        for (ax, ay), (bx, by) in zip(loop, loop[1:]):
            n = max(2, int(np.hypot(bx - ax, by - ay) * 2))
            for i in range(n):
                x, y = ax + (bx - ax) * i / n, ay + (by - ay) * i / n
                if x1 + left <= x <= x2 + left and y1 + top <= y <= y2 + top:
                    d.ellipse([(x - 2) * S, (y - 2) * S, (x + 2) * S, (y + 2) * S], fill=(66, 34, 22))
    shape = (full.height, full.width)
    board = cutout(full, poly_mask(shape, shift))

    def coin(x1, y1, x2, y2):
        c = crop(look, (ox + x1, oy + y1, ox + x2, oy + y2))
        return cutout(c, solid(c, 95))
    black, red = coin(8, 400, 120, 505), coin(442, 415, 552, 518)
    # the white coin at the top crosses the banner's black frame: tell it apart by having no colour
    c = crop(look, (ox + 70, oy - 12, ox + 170, oy + 80))
    a = np.asarray(c).astype(np.int16)
    grey = opened((a.max(axis=2) - a.min(axis=2)) < 48, 16 * S)
    lab, n = ndimage.label(grey)
    white = lab == 1 + int(np.argmax(ndimage.sum(grey, lab, range(1, n + 1))))
    white = cutout(c, ndimage.binary_fill_holes(white))
    out = Image.new("RGBA", full.size)
    out.alpha_composite(board)
    for art, x, y in ((white, 70, -12), (black, 8, 400), (red, 442, 415), (black.transpose(Image.FLIP_LEFT_RIGHT), 505, 0)):
        out.alpha_composite(art, (round((x + left) * S), round((y + top) * S)))
    return out


def main():
    install = "--no-install" not in sys.argv
    look = Image.open(ROOT / "refs" / "look_home_b.png").convert("RGB")

    def plain(box, dark):
        img = crop(look, box)
        return cutout(img, solid(img, dark))
    save("carrom", carrom(look), install)
    save("pool", pool(look), install)
    save("ludo", ludo(look), install)
    save("snakes_ladders", snakes(look), install)
    save("block_fit", plain((84, 2035, 482, 2319), 82), install)
    save("bubble_burst", plain((558, 2035, 957, 2319), 95), install)
    save("blade_spin", blade(look), install)


if __name__ == "__main__":
    main()
