"""
Tapzy Carrom models (plan step 11). Run headless:

    blender -b --factory-startup -P Tools/Blender/carrom.py

Writes Assets/Tapzy/Models/Carrom/:
- carrom_board.fbx   Board_Surface (playing surface, markings in its texture, 4 pocket holes),
                     Board_Frame (raised wooden frame), Board_Pockets (4 net cups, faces inward)
- carrom_pieces.fbx  Coin_White, Coin_Black, Queen (red, not a crown), Striker, each centred on its pivot
- Textures/          carrom_surface_<skin>.png and carrom_frame_<skin>.png for each board skin,
                     carrom_coin_<kind>.png for the pieces

Sizes follow a tournament board at 10x (1 unit = 10 cm): 74 cm playing surface. The pieces and pockets
are bigger than life and the frame is slim, like the reference game, so the board reads well on a phone.
Keep the sizes in step with Games/Carrom/CarromTable.cs. The playing surface is the plane at height 0.
"""

import math
import os
import sys

import numpy as np

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402

SURFACE = 7.4            # playing surface, square
FRAME = 0.22             # frame width on each side
FRAME_TOP = 0.22         # frame rises above the surface
DEPTH = 0.35             # frame goes this far below the surface
POCKET_R = 0.33
POCKET_AT = SURFACE / 2 - 0.36  # pocket centres sit in the corners, just clear of both edges
COIN_R, COIN_H = 0.2, 0.07
STRIKER_R, STRIKER_H = 0.26, 0.075

# baseline: two lines as far apart as the striker is wide, their middle 11.74 cm from the edge
BASE_HALF = 2.05
BASE_GAP = 0.5
BASE_IN = 1.174 - BASE_GAP / 2  # the outer line, from the edge

SKINS = {
    # name: surface background, line colour, accent (circles), frame light/dark
    "classic_wood": dict(bg=("EBCB98", "D2A469"), line="2B1B12", accent="C62828", frame=("7A4A22", "4A2A12")),
    "red_lacquer": dict(bg=("B71C1C", "8E1414"), line="FFE0A3", accent="FFC233", frame=("2A1210", "120807")),
    "neon_night": dict(bg=("15103A", "0C0A26"), line="3FE0F5", accent="FF4DB8", frame=("1E1A3A", "0E0B22")),
    "ice_rink": dict(bg=("E6F6FF", "CFEAFB"), line="2D6FB3", accent="3FA9F5", frame=("B8DDF2", "8FC2E0")),
    "galaxy_swirl": dict(bg=("3A1D6E", "120B33"), line="FFE7A3", accent="FF7A2F", frame=("26124A", "0E0722")),
    # the 28-day chest's set: gold, with a pale frame that the game tints with the month's gem colour
    "month_gold": dict(bg=("FFD452", "EFA51C"), line="5A3208", accent="B23A1E", frame=("F6F6F6", "C4C4C4")),
}


def U(p):
    """Board coordinate (units, centre 0) to texture coordinate."""
    return 0.5 + p / SURFACE


def W(units):
    return units / SURFACE


def rotate(x, y, quarter):
    for _ in range(quarter):
        x, y = -y, x
    return x, y


# ---------------------------------------------------------------- textures

def paint_surface(skin, size=2048):
    s = SKINS[skin]
    light, dark = c.hex_color(s["bg"][0]), c.hex_color(s["bg"][1])
    cv = c.Canvas(size, light)
    if skin == "classic_wood":
        c.wood(cv, light, dark, stretch=26, seed=3)
    elif skin == "galaxy_swirl":
        # a swirl: noise sampled in polar coordinates, then a sprinkle of stars
        du, dv = cv.u - 0.5, cv.v - 0.5
        r = cv.u * 0 + (du * du + dv * dv) ** 0.5
        n = cv.noise(5, 9)
        k = 0.5 + 0.5 * np.sin(r * 30 - np.arctan2(dv, du) * 3 + n * 8)
        cv.blend(k * 0.8, dark)
        cv.blend((1 - r * 1.6).clip(0, 1) * 0.35, c.hex_color("7C4DFF"))
        rng = np.random.default_rng(4)
        for _ in range(260):
            cv.circle(rng.random(), rng.random(), rng.random() * 0.0016 + 0.0006, c.hex_color("FFFFFF", 0.9))
    else:
        cv.blend(cv.noise(8, 5) * 0.6, dark)
        if skin == "ice_rink":
            rng = np.random.default_rng(7)
            for _ in range(70):  # skate scratches
                x, y, a = rng.random(), rng.random(), rng.random() * math.pi
                L = 0.05 + rng.random() * 0.12
                cv.line(x, y, x + math.cos(a) * L, y + math.sin(a) * L, 0.0012, c.hex_color("FFFFFF", 0.7))
        if skin == "month_gold":  # light rays from the middle, and a few glints
            turn = np.arctan2(cv.v - 0.5, cv.u - 0.5)
            cv.blend((np.sin(turn * 16) > 0) * 0.2, c.hex_color("FFF0B0"))
            rng = np.random.default_rng(15)
            for _ in range(60):
                cv.circle(rng.random(), rng.random(), rng.random() * 0.0022 + 0.001, c.hex_color("FFFFFF", 0.85))
        if skin == "neon_night":
            for i in range(1, 16):  # a faint grid
                cv.line(i / 16, 0, i / 16, 1, 0.001, c.hex_color("3FE0F5", 0.12))
                cv.line(0, i / 16, 1, i / 16, 0.001, c.hex_color("3FE0F5", 0.12))
    markings(cv, c.hex_color(s["line"]), c.hex_color(s["accent"]), glow=skin == "neon_night")
    return cv.save(os.path.join(OUT, "Textures", "carrom_surface_%s.png" % skin))


def markings(cv, line, accent, glow=False):
    lw = W(0.022)

    def ln(x0, y0, x1, y1, w=lw, col=line):
        if glow:
            cv.line(U(x0), U(y0), U(x1), U(y1), w * 4, col[:3] + (0.18,))
        cv.line(U(x0), U(y0), U(x1), U(y1), w, col)

    def ring(x, y, r, w=lw, col=line):
        if glow:
            cv.circle(U(x), U(y), W(r), col[:3] + (0.18,), width=w * 4)
        cv.circle(U(x), U(y), W(r), col, width=w)

    def dot(x, y, r, col):
        cv.circle(U(x), U(y), W(r), col)

    # frame of the play area
    for q in range(4):
        x0, y0 = rotate(-SURFACE / 2 + 0.06, -SURFACE / 2 + 0.06, q)
        x1, y1 = rotate(SURFACE / 2 - 0.06, -SURFACE / 2 + 0.06, q)
        ln(x0, y0, x1, y1, W(0.012))

    for q in range(4):
        # baselines: two lines with a red circle at each end
        y_out = -SURFACE / 2 + BASE_IN
        y_in = y_out + BASE_GAP
        for y in (y_out, y_in):
            ln(*rotate(-BASE_HALF, y, q), *rotate(BASE_HALF, y, q))
        for x in (-BASE_HALF, BASE_HALF):
            cx, cy = rotate(x, (y_out + y_in) / 2, q)
            dot(cx, cy, BASE_GAP / 2, accent)
            ring(cx, cy, BASE_GAP / 2)

        # corner arrow: from beside the pocket towards the centre, arrowhead at the pocket end, an arc at the far end
        px, py = rotate(-POCKET_AT, -POCKET_AT, q)
        d = (-px, -py)
        n = math.hypot(*d)
        d = (d[0] / n, d[1] / n)
        start = (px + d[0] * (POCKET_R + 0.5), py + d[1] * (POCKET_R + 0.5))
        end = (start[0] + d[0] * 2.67, start[1] + d[1] * 2.67)
        ln(*start, *end)
        for side in (-1, 1):
            a = math.atan2(d[1], d[0]) + side * math.radians(28)
            ln(*start, start[0] + math.cos(a) * 0.28, start[1] + math.sin(a) * 0.28)
        ring(end[0] - d[0] * 0.3, end[1] - d[1] * 0.3, 0.3175)

        # a ring round each pocket
        ring(px, py, POCKET_R + 0.02, W(0.03))

    # centre: the queen's circle inside a rosette
    ring(0, 0, 1.2, W(0.028))
    ring(0, 0, 0.8)
    for i in range(8):
        a = i * math.pi / 4
        ring(math.cos(a) * 0.8, math.sin(a) * 0.8, 0.27)
    dot(0, 0, COIN_R, accent)
    ring(0, 0, COIN_R)


def paint_frame(skin, size=1024):
    s = SKINS[skin]
    light, dark = c.hex_color(s["frame"][0]), c.hex_color(s["frame"][1])
    cv = c.Canvas(size, light)
    if skin == "classic_wood":
        c.wood(cv, light, dark, stretch=60, seed=11)
    else:
        cv.blend(cv.noise(10, 6) * 0.7, dark)
    # the frame's UVs are a top-down projection: its inner edge is this square
    e = 0.5 + (SURFACE / 2) / (SURFACE + 2 * FRAME) + 0.012
    square = ((1 - e, 1 - e, e, 1 - e), (e, 1 - e, e, e), (e, e, 1 - e, e), (1 - e, e, 1 - e, 1 - e))
    if skin in ("red_lacquer", "neon_night"):
        col = c.hex_color("FFC233" if skin == "red_lacquer" else "FF4DB8")
        for (x0, y0, x1, y1) in square:
            if skin == "neon_night":
                cv.line(x0, y0, x1, y1, 0.012, col[:3] + (0.35,))  # glow
            cv.line(x0, y0, x1, y1, 0.004, col)
    if skin == "galaxy_swirl":
        rng = np.random.default_rng(12)
        for _ in range(160):
            cv.circle(rng.random(), rng.random(), rng.random() * 0.002 + 0.0008, c.hex_color("FFFFFF", 0.8))
    return cv.save(os.path.join(OUT, "Textures", "carrom_frame_%s.png" % skin))


def paint_coin(kind, size=512):
    face, rim, groove = {
        "white": ("F2E6C9", "D9C9A3", "C4B089"),
        "black": ("2E2A28", "1C1917", "4A4440"),
        "queen": ("D32F2F", "A31F1F", "FFC233"),
        "striker": ("F7F4EE", "D6D0C4", "E53935"),
        "striker_month_gold": ("FFF3CF", "7A1F2B", "E59A12"),  # pearl and gold in a dark rim, to stand out on the gold board
    }[kind]
    cv = c.Canvas(size, c.hex_color(face))
    cx, cy = c.CAP_CENTRE
    k = c.CAP_RADIUS / 0.5  # designs below are sized for a face of radius 0.5

    def ring(r, col, width=None):
        cv.circle(cx, cy, r * k, c.hex_color(col), width=None if width is None else width * k)

    cv.band(0, 0.1, c.hex_color(rim))  # the side strip (see common.cylinder)
    ring(0.47, rim, 0.08)               # the edge of the face matches the side
    ring(0.34, groove, 0.02 if kind in ("white", "black") else 0.035)
    ring(0.24, groove, 0.015)
    if kind == "queen":
        ring(0.11, groove)
    elif kind == "striker":
        ring(0.09, "2B2B2B", 0.02)
    elif kind == "striker_month_gold":
        ring(0.13, rim)
        ring(0.06, face)
    else:
        ring(0.08, groove, 0.015)
    return cv.save(os.path.join(OUT, "Textures", "carrom_coin_%s.png" % kind))


# ---------------------------------------------------------------- meshes

def build_board(surface_img, frame_img):
    # playing surface: a slab whose top is the plane z = 0, with the four pocket holes
    surface = c.rounded_box("Board_Surface", SURFACE, SURFACE, 0.1, 0.001, 1)
    c.place(surface, 0, 0, -0.05)
    c.freeze(surface)
    for sx in (-1, 1):
        for sy in (-1, 1):
            hole = c.cylinder("hole", POCKET_R, 0.6, 48, z=-0.3)
            c.place(hole, sx * POCKET_AT, sy * POCKET_AT, 0)
            c.freeze(hole)
            c.boolean_cut(surface, hole)
    c.box_uv_project(surface, SURFACE)
    c.assign(surface, c.material("Carrom_Surface", (1, 1, 1, 1), 0.35, coat=0.3, image=surface_img))

    # raised frame: a rounded square ring
    outer = SURFACE + 2 * FRAME
    frame = c.rounded_box("Board_Frame", outer, outer, FRAME_TOP + DEPTH, 0.18, 6)
    c.place(frame, 0, 0, (FRAME_TOP - DEPTH) / 2)
    c.freeze(frame)
    inner = c.rounded_box("inner", SURFACE, SURFACE, 3, 0.001, 1)
    c.boolean_cut(frame, inner)
    c.bevel(frame, 0.035, 3, 35)
    c.apply_modifiers(frame)
    c.box_uv_project(frame, outer)
    c.smooth(frame, 40)
    c.assign(frame, c.material("Carrom_Frame", (1, 1, 1, 1), 0.3, coat=0.6, image=frame_img))

    # pocket nets: open cups below each hole, faces turned inward so they show from above
    cups = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            cup = c.lathe("cup", [(0.0, -0.32), (POCKET_R * 0.7, -0.32), (POCKET_R, -0.26), (POCKET_R, 0.0)], 40, caps=(False, False), inside=True)
            c.place(cup, sx * POCKET_AT, sy * POCKET_AT, 0)
            c.freeze(cup)
            cups.append(cup)
    pockets = c.join("Board_Pockets", cups)
    c.smooth(pockets, 60)
    c.assign(pockets, c.material("Carrom_Pocket", c.hex_color("141018"), 0.9))
    return [surface, frame, pockets]


def piece(name, radius, height, img):
    obj = c.cylinder(name, radius, height, 48, z=-height / 2)
    c.bevel(obj, height * 0.22, 3, 30)
    c.apply_modifiers(obj)
    c.smooth(obj, 35)
    c.assign(obj, c.material("Carrom_" + name, (1, 1, 1, 1), 0.3, coat=0.5, image=img))
    return obj


# ---------------------------------------------------------------- build

c.reset_scene()
OUT = c.out_dir("Carrom")

# only some skins' textures, leaving the models alone:  blender ... -P carrom.py -- textures month_gold
if c.args()[:1] == ["textures"]:
    for k in c.args()[1:]:
        paint_surface(k)
        paint_frame(k)
        if k == "month_gold":
            paint_coin("striker_month_gold")
    sys.exit(0)

skin_images = {k: (paint_surface(k), paint_frame(k)) for k in SKINS}
paint_coin("striker_month_gold")
board = build_board(*skin_images["classic_wood"])
c.export_fbx(board, os.path.join(OUT, "carrom_board.fbx"))

pieces = [
    piece("Coin_White", COIN_R, COIN_H, paint_coin("white")),
    piece("Coin_Black", COIN_R, COIN_H, paint_coin("black")),
    piece("Queen", COIN_R, COIN_H, paint_coin("queen")),
    piece("Striker", STRIKER_R, STRIKER_H, paint_coin("striker")),
]
c.export_fbx(pieces, os.path.join(OUT, "carrom_pieces.fbx"))

# ---- previews (nothing below changes the exported files)
for o in board:
    o.hide_render = True
c.lay_out(pieces, 0.12)
c.preview(pieces, "carrom/pieces", elevation=40)
for o in pieces:
    o.location = (0, 0, 0)
for o in board:
    o.hide_render = False

# the opening set-up: queen in the centre, 6 around her, 12 around those, white and black alternating
import bpy  # noqa: E402

layout = [(0.0, 0.0, "Queen")]
for i in range(6):
    a = i * math.pi / 3
    layout.append((math.cos(a) * 2 * COIN_R, math.sin(a) * 2 * COIN_R, "Coin_White" if i % 2 == 0 else "Coin_Black"))
for i in range(12):
    a = i * math.pi / 6
    r = 4 * COIN_R if i % 2 == 0 else 2 * math.sqrt(3) * COIN_R
    layout.append((math.cos(a) * r, math.sin(a) * r, "Coin_Black" if i % 2 == 0 else "Coin_White"))
shown = []
for (x, y, kind) in layout:
    src = bpy.data.objects[kind]
    dup = src.copy()
    dup.data = src.data
    c.link(dup)
    dup.location = (x, y, COIN_H / 2)
    shown.append(dup)
striker = pieces[3].copy()
striker.data = pieces[3].data
c.link(striker)
striker.location = (0, -SURFACE / 2 + BASE_IN + BASE_GAP / 2, STRIKER_H / 2)
shown.append(striker)
for o in pieces:
    o.hide_render = True

c.preview(board + shown, "carrom/board_set", elevation=62, azimuth=0, margin=0.95)
surface_mat = bpy.data.materials["Carrom_Surface"]
frame_mat = bpy.data.materials["Carrom_Frame"]
for skin, (s_img, f_img) in skin_images.items():
    [n for n in surface_mat.node_tree.nodes if n.type == "TEX_IMAGE"][0].image = s_img
    [n for n in frame_mat.node_tree.nodes if n.type == "TEX_IMAGE"][0].image = f_img
    c.preview(board + shown, "carrom/skin_" + skin, size=512, elevation=70, azimuth=0, margin=0.95)
c.log("carrom done")
