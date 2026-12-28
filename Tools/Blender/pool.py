"""
Tapzy Pool models (plan step 12). Run headless:

    blender -b --factory-startup -P Tools/Blender/pool.py

Writes Assets/Tapzy/Models/Pool/:
- pool_table.fbx  Table_Bed (felt bed, top at height 0, 6 pocket holes), Table_Cushions (6 rubber
                  cushions, felt-covered, angled jaws), Table_Rails (wooden rails with sights, plus the
                  apron below), Table_Pockets (6 net cups, faces inward)
- pool_ball.fbx   Ball, centred on its pivot; one mesh, the 16 balls are texture swaps
- pool_cue.fbx    Cue, tip at the pivot, pointing along Unity +Z (the shot direction); the butt runs
                  back along -Z
- Textures/       pool_felt_<skin>.png and pool_rail_<skin>.png for each table skin,
                  pool_ball_<0..15>.png (0 is the cue ball), pool_cue_<skin>.png for each cue skin

Sizes follow a 9-foot table at 10x (1 unit = 10 cm): 254 x 127 cm playing area, 147 cm cue. The balls
(78 mm) and pockets are bigger than life, like the reference game, to be easy to see and aim on a phone;
the pocket mouths are about 2 balls wide. Keep the sizes in step with Games/Pool/PoolTable.cs.
"""

import math
import os
import sys

import bmesh
import bpy
import numpy as np

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402

L, W = 25.4, 12.7          # playing area, cushion nose to cushion nose
CW = 0.5                   # cushion width, nose to rail
RW = 1.1                   # rail width
RAIL_TOP, RAIL_BOTTOM = 0.6, -0.35
CUSH_BACK, CUSH_NOSE = 0.57, 0.49   # cushion top heights; the nose sits at about 63% of a ball's height
BALL_R = 0.39

CORNER_OFF, CORNER_R = 0.38, 0.82     # corner pocket centre sits this far outside the corner, diagonally
SIDE_OFF, SIDE_R = 0.69, 0.64       # side pocket centre sits this far outside the long cushion line
CORNER_GAP = (1.08, 0.56)           # cushion ends from the corner: (nose, back)
SIDE_GAP = (0.8, 0.66)              # cushion ends from the side pocket centre: (nose, back)

BED_L, BED_W = L + 2 * CW + 0.4, W + 2 * CW + 0.4
OUT_L, OUT_W = L + 2 * (CW + RW), W + 2 * (CW + RW)

POCKETS = [(sx * (L / 2 + CORNER_OFF), sy * (W / 2 + CORNER_OFF), CORNER_R) for sx in (-1, 1) for sy in (-1, 1)] + \
          [(0.0, sy * (W / 2 + SIDE_OFF), SIDE_R) for sy in (-1, 1)]

TABLE_SKINS = {
    # felt light/dark, felt line colour, rail light/dark, sight colour
    "classic_green": dict(felt=("1E9E6A", "16805A"), line="E8FFF4", rail=("8A1F1B", "560E0D"), sight="F4EBD6"),
    "royal_blue": dict(felt=("2F5BD3", "2448AE"), line="E6EEFF", rail=("3A2A22", "1E1410"), sight="DCE6FF"),
    "crimson_felt": dict(felt=("B0283E", "8E1E31"), line="FFE6EA", rail=("1E1A1C", "0C0A0B"), sight="FFC233"),
    # the 28-day chest's set: gold rails, and a pale felt that the game tints with the month's gem colour
    "month_gold": dict(felt=("F6F6F6", "CFCFCF"), line="FFFFFF", rail=("F5B733", "B06F12"), sight="FFFDF2"),
}

CUE_SKINS = {
    # shaft, forearm, wrap, butt, accent (rings, inlays)
    "classic": dict(shaft="E9CFA0", forearm="7A4320", wrap="2E2A28", butt="4A2410", accent="F4EBD6"),
    "blue": dict(shaft="E9CFA0", forearm="2F5BD3", wrap="1B2A5C", butt="17306E", accent="FFFFFF"),
    "carbon": dict(shaft="3A3A42", forearm="2B2B33", wrap="18181D", butt="22222A", accent="9AA3B5"),
    "fire_trail": dict(shaft="E9CFA0", forearm="1A1210", wrap="2A0E08", butt="140C0A", accent="FF7A2F"),
    "month_gold": dict(shaft="FBEFD2", forearm="F0AC1E", wrap="6B3F08", butt="F7BE34", accent="FFFFFF"),
}

BALL_COLOURS = ["FFFFFF", "F7C21B", "1F4FD1", "D7261E", "5B2A86", "F26A1B", "1E8A3C", "7A1F1F", "141414"]


def uv_of(x, y, size_x, size_y):
    return 0.5 + x / size_x, 0.5 + y / size_y


def planar_uv(obj, size_x, size_y):
    """Top-down UVs over a rectangle of size_x by size_y centred on the origin."""
    me = obj.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    data = me.uv_layers.active.data
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            data[li].uv = uv_of(co.x, co.y, size_x, size_y)
    return obj


# ---------------------------------------------------------------- table textures

def paint_felt(skin, width=2048):
    s = TABLE_SKINS[skin]
    light, dark = c.hex_color(s["felt"][0]), c.hex_color(s["felt"][1])
    cv = c.Canvas(width, light, height=round(width * BED_W / BED_L))
    cv.blend(cv.noise(10, 2) * 0.35 + cv.noise(160, 3) * 0.25, dark)  # cloth: soft patches plus fine nap
    # a soft light pool in the middle, as under a lamp
    du, dv = (cv.u - 0.5) * BED_L, (cv.v - 0.5) * BED_W
    cv.blend(np.clip(1 - np.sqrt((du / (L * 0.6)) ** 2 + (dv / (W * 0.7)) ** 2), 0, 1) * 0.18, c.hex_color("FFFFFF"))
    line = c.hex_color(s["line"], 0.55)
    sx = BED_W / BED_L  # keeps round things round on a non-square map
    hx, _ = uv_of(-L / 4, 0, BED_L, BED_W)
    _, y0 = uv_of(0, -W / 2, BED_L, BED_W)
    _, y1 = uv_of(0, W / 2, BED_L, BED_W)
    cv.line(hx, y0, hx, y1, 0.0025, line, sx=sx)                      # head string
    for x in (-L / 4, L / 4):                                         # head and foot spots
        cv.circle(*uv_of(x, 0, BED_L, BED_W), 0.004, c.hex_color(s["line"], 0.8), sx=sx)
    return cv.save(os.path.join(OUT, "Textures", "pool_felt_%s.png" % skin))


def paint_rail(skin, width=2048):
    s = TABLE_SKINS[skin]
    light, dark = c.hex_color(s["rail"][0]), c.hex_color(s["rail"][1])
    cv = c.Canvas(width, light, height=round(width * OUT_W / OUT_L))
    if skin == "crimson_felt":
        cv.blend(cv.noise(12, 8) * 0.5, dark)                         # black lacquer
    else:
        c.wood(cv, light, dark, stretch=70, seed=21)
    sx = OUT_W / OUT_L
    sight = c.hex_color(s["sight"])
    mid = CW + RW / 2
    spots = [(x * L / 8, sy * (W / 2 + mid)) for x in (-3, -2, -1, 1, 2, 3) for sy in (-1, 1)] + \
            [(sx_ * (L / 2 + mid), y * W / 4) for y in (-1, 0, 1) for sx_ in (-1, 1)]
    for (x, y) in spots:
        u, v = uv_of(x, y, OUT_L, OUT_W)
        cv.circle(u, v, 0.012, c.hex_color(s["rail"][1], 0.6), sx=sx)  # inlay socket
        cv.circle(u, v, 0.0085, sight, sx=sx)
    if skin == "crimson_felt":  # gold pin line along the inner edge
        e = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
        for i in range(4):
            (ax, ay), (bx, by) = e[i], e[(i + 1) % 4]
            p0 = uv_of(ax * (L / 2 + CW + 0.12), ay * (W / 2 + CW + 0.12), OUT_L, OUT_W)
            p1 = uv_of(bx * (L / 2 + CW + 0.12), by * (W / 2 + CW + 0.12), OUT_L, OUT_W)
            cv.line(*p0, *p1, 0.0022, sight, sx=sx)
    return cv.save(os.path.join(OUT, "Textures", "pool_rail_%s.png" % skin))


# ---------------------------------------------------------------- ball textures

def _arc(cx, cy, rx, ry, a0, a1, n=14):
    return [(cx + rx * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
             cy + ry * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


# stroke digits in a box x 0..1, y 0..1 (each a list of polylines)
DIGITS = {
    "0": [_arc(0.5, 0.5, 0.42, 0.5, 0, 360, 28)],
    "1": [[(0.22, 0.78), (0.55, 1.0), (0.55, 0.0)]],
    "2": [_arc(0.5, 0.7, 0.4, 0.3, 160, -20, 10) + [(0.08, 0.0), (0.95, 0.0)]],
    "3": [_arc(0.48, 0.75, 0.38, 0.25, 150, -90, 12), _arc(0.48, 0.26, 0.44, 0.26, 90, -150, 12)],
    "4": [[(0.7, 0.0), (0.7, 1.0), (0.04, 0.32), (0.98, 0.32)]],
    "5": [[(0.88, 1.0), (0.18, 1.0), (0.12, 0.56)] + _arc(0.48, 0.32, 0.42, 0.32, 125, -150, 14)],
    "6": [_arc(0.52, 0.5, 0.42, 0.5, 60, 180, 8)[:-1] + _arc(0.52, 0.3, 0.42, 0.3, 180, 540, 24)],
    "7": [[(0.05, 1.0), (0.95, 1.0), (0.35, 0.0)]],
    "8": [_arc(0.5, 0.76, 0.33, 0.24, -90, 270, 20), _arc(0.5, 0.27, 0.42, 0.27, 90, 450, 22)],
    "9": [_arc(0.48, 0.5, 0.42, 0.5, 240, 360, 8)[:-1] + _arc(0.48, 0.7, 0.42, 0.3, 0, 360, 24)],
}


def draw_number(cv, text, cu, cv_, height, color, sx):
    """Writes text centred at (cu, cv_) with glyphs height tall (in v); sx as in Canvas.circle."""
    gw = height * 0.62       # glyph width, in the same (v) units
    gap = height * 0.18
    total = len(text) * gw + (len(text) - 1) * gap
    stroke = height * 0.16
    for i, ch in enumerate(text):
        left = -total / 2 + i * (gw + gap)
        for poly in DIGITS[ch]:
            for (x0, y0), (x1, y1) in zip(poly, poly[1:]):
                p0 = (cu + (left + x0 * gw) * sx, cv_ + (y0 - 0.5) * height)
                p1 = (cu + (left + x1 * gw) * sx, cv_ + (y1 - 0.5) * height)
                cv.line(*p0, *p1, stroke, color, sx=sx)


def paint_ball(n, width=1024):
    """Equirectangular map (u around, v pole to pole). Solids 1-8, stripes 9-15, 0 is the cue ball."""
    white = c.hex_color("F7F3EA")
    colour = c.hex_color(BALL_COLOURS[n if n <= 8 else n - 8])
    cv = c.Canvas(width, colour if 1 <= n <= 8 else white, height=width // 2)
    sx = 0.5  # one unit of u spans twice the angle of one unit of v
    if n >= 9:
        cv.band(0.29, 0.71, colour)  # the stripe covers the middle third of the height
    if n == 0:
        # small red dots so the cue ball's spin reads on screen
        for (u, v) in ((0.0, 0.5), (0.25, 0.5), (0.5, 0.5), (0.75, 0.5), (1.0, 0.5), (0.5, 0.0), (0.5, 1.0)):
            cv.circle(u, v, 0.03, c.hex_color("D7261E"), sx=sx)
        cv.band(0.0, 0.03, c.hex_color("D7261E"))
        cv.band(0.97, 1.0, c.hex_color("D7261E"))
    else:
        ink = c.hex_color("141414")
        for u in (0.25, 0.75):  # the number twice, on opposite sides
            cv.circle(u, 0.5, 0.115, white, sx=sx)
            draw_number(cv, str(n), u, 0.5, 0.11 if n < 10 else 0.1, ink, sx)
    cv.blend(cv.noise(40, 30 + n) * 0.04, c.hex_color("000000"))  # a hint of wear
    return cv.save(os.path.join(OUT, "Textures", "pool_ball_%d.png" % n))


# ---------------------------------------------------------------- cue

# (radius, height along the cue, band from this point to the next); tip at 0, butt at the far end
CUE_PROFILE = [
    (0.0, 0.0, "tip"), (0.035, 0.006, "tip"), (0.056, 0.022, "tip"), (0.064, 0.045, "tip"),
    (0.064, 0.12, "ferrule"), (0.066, 0.12, "ferrule"),
    (0.066, 0.37, "shaft"),
    (0.104, 7.3, "ring"), (0.114, 7.3, "ring"), (0.114, 7.42, "forearm"),
    (0.112, 7.42, "forearm"),
    (0.124, 10.0, "ring2"), (0.124, 10.08, "wrap"),
    (0.122, 10.08, "wrap"),
    (0.128, 12.8, "ring3"), (0.133, 12.8, "ring3"), (0.133, 12.88, "butt"),
    (0.131, 12.88, "butt"),
    (0.145, 14.55, "bumper"), (0.142, 14.6, "bumper"), (0.12, 14.7, "bumper"), (0.0, 14.7, "bumper"),
]


def paint_cue(skin, width=256, height=2048):
    s = CUE_SKINS[skin]
    cv = c.Canvas(width, c.hex_color(s["shaft"]), height=height)
    lengths = [0.0]
    for i in range(1, len(CUE_PROFILE)):
        a, b = CUE_PROFILE[i - 1], CUE_PROFILE[i]
        lengths.append(lengths[-1] + math.dist(a[:2], b[:2]))
    total = lengths[-1]
    spans = {}
    for i in range(len(CUE_PROFILE) - 1):
        band = CUE_PROFILE[i][2]
        v0, v1 = lengths[i] / total, lengths[i + 1] / total
        lo, hi = spans.get(band, (v0, v1))
        spans[band] = (min(lo, v0), max(hi, v1))

    def fill(band, col):
        v0, v1 = spans[band]
        cv.rect(-1, v0, 2, v1, col)
        return v0, v1

    v0, v1 = spans["shaft"]
    if skin == "carbon":  # carbon weave: a fine checker of two greys
        weave = ((np.floor(cv.u * 48) + np.floor(cv.v * 400)) % 2).astype(np.float32)
        cv.blend(weave * ((cv.v >= v0) & (cv.v <= v1)) * 0.35, c.hex_color("55555F"))
    else:  # maple grain along the shaft
        grain = c.Canvas(width, (0, 0, 0, 1), height=height)
        c.wood(grain, (0, 0, 0, 1), (1, 1, 1, 1), stretch=6, seed=5, vertical=True)
        cv.blend(grain.px[..., 0] * ((cv.v >= v0) & (cv.v <= v1)) * 0.18, c.hex_color("B98A52"))
    fill("tip", c.hex_color("2F6BD6" if skin != "carbon" else "4A90E2"))
    fill("ferrule", c.hex_color("F7F4EE"))
    for r in ("ring", "ring2", "ring3"):
        fill(r, c.hex_color(s["accent"]))
    f0, f1 = fill("forearm", c.hex_color(s["forearm"]))
    w0, w1 = fill("wrap", c.hex_color(s["wrap"]))
    b0, b1 = fill("butt", c.hex_color(s["butt"]))
    fill("bumper", c.hex_color("111111"))

    # wrap: fine diagonal linen threads
    t = (cv.u * 24 + cv.v * 900) % 1.0
    cv.blend(((t < 0.35) & (cv.v >= w0) & (cv.v <= w1)) * 0.3, c.hex_color("FFFFFF"))

    accent = c.hex_color(s["accent"])
    if skin == "fire_trail":
        # flames licking up the forearm from the wrap: noisy spikes fading towards the shaft
        k = (f1 - cv.v) / (f1 - f0)
        n = cv.noise(8, 40)
        spikes = 0.5 + 0.5 * np.sin(cv.u * 2 * math.pi * 6 + n * 4)
        flame = np.clip((spikes * 0.7 + 0.3) - k * 1.1, 0, 1) * ((cv.v >= f0) & (cv.v <= f1))
        cv.blend(np.clip(flame * 3, 0, 1), c.hex_color("D7261E"))
        cv.blend(np.clip(flame * 3 - 0.8, 0, 1), accent)
        cv.blend(np.clip(flame * 3 - 1.8, 0, 1), c.hex_color("FFD966"))
    else:
        # classic points: four long inlaid spikes rising from the wrap into the forearm
        for i in range(4):
            u = (i + 0.5) / 4
            for side in (-1, 1):
                cv.line(u + side * 0.06, f1, u, f1 - (f1 - f0) * 0.75, 0.0025, accent)
        for i in range(4):  # and a ring of diamonds on the butt sleeve
            cv.circle((i + 0.5) / 4, (b0 + b1) / 2, 0.006, accent, sx=0.125)
    return cv.save(os.path.join(OUT, "Textures", "pool_cue_%s.png" % skin))


# ---------------------------------------------------------------- meshes

def prism(name, plan, z_tops, z0=0.0):
    """A solid from a 2D plan polygon [(x, y), ...] (counter-clockwise), with a top height per point."""
    bm = bmesh.new()
    bottom = [bm.verts.new((x, y, z0)) for (x, y) in plan]
    top = [bm.verts.new((x, y, z)) for (x, y), z in zip(plan, z_tops)]
    bm.faces.new(bottom[::-1])
    bm.faces.new(top)
    n = len(plan)
    for i in range(n):
        j = (i + 1) % n
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return c.from_bmesh(name, bm)


def cushions():
    parts = []
    cn, cb = CORNER_GAP
    sn, sb = SIDE_GAP
    y_n, y_b = W / 2, W / 2 + CW
    for sx in (-1, 1):
        for sy in (-1, 1):
            # long rail, between the corner pocket at x = sx * L/2 and the side pocket at x = 0
            xs_n = sorted((sx * (L / 2 - cn), sx * sn))
            xs_b = sorted((sx * (L / 2 - cb), sx * sb))
            plan = [(xs_n[0], sy * y_n), (xs_n[1], sy * y_n), (xs_b[1], sy * y_b), (xs_b[0], sy * y_b)]
            parts.append(prism("cush", plan, (CUSH_NOSE, CUSH_NOSE, CUSH_BACK, CUSH_BACK)))
    x_n, x_b = L / 2, L / 2 + CW
    for sx in (-1, 1):
        # short rail, between the two corner pockets
        plan = [(sx * x_n, -(W / 2 - cn)), (sx * x_n, W / 2 - cn), (sx * x_b, W / 2 - cb), (sx * x_b, -(W / 2 - cb))]
        parts.append(prism("cush", plan, (CUSH_NOSE, CUSH_NOSE, CUSH_BACK, CUSH_BACK)))
    obj = c.join("Table_Cushions", parts)
    c.bevel(obj, 0.03, 2, 30)
    c.apply_modifiers(obj)
    return obj


def build_table(felt_img, rail_img):
    felt = c.material("Pool_Felt", (1, 1, 1, 1), 0.9, image=felt_img)

    bed = c.rounded_box("Table_Bed", BED_L, BED_W, 0.3, 0.001, 1)
    c.place(bed, 0, 0, -0.15)
    c.freeze(bed)
    for (x, y, r) in POCKETS:
        hole = c.cylinder("hole", r, 1.0, 48, z=-0.5)
        c.place(hole, x, y, 0)
        c.freeze(hole)
        c.boolean_cut(bed, hole)
    planar_uv(bed, BED_L, BED_W)
    c.assign(bed, felt)

    cush = cushions()
    planar_uv(cush, BED_L, BED_W)
    c.smooth(cush, 30)
    c.assign(cush, felt)

    rails = c.rounded_box("Table_Rails", OUT_L, OUT_W, RAIL_TOP - RAIL_BOTTOM, 0.25, 6)
    c.place(rails, 0, 0, (RAIL_TOP + RAIL_BOTTOM) / 2)
    c.freeze(rails)
    inner = c.rounded_box("inner", L + 2 * CW, W + 2 * CW, 3, 0.001, 1)
    c.boolean_cut(rails, inner)
    for (x, y, r) in POCKETS:
        hole = c.cylinder("hole", r + 0.04, 2.0, 48, z=-1.0)
        c.place(hole, x, y, 0)
        c.freeze(hole)
        c.boolean_cut(rails, hole)
    c.bevel(rails, 0.04, 3, 35)
    c.apply_modifiers(rails)
    apron = c.rounded_box("apron", OUT_L - 0.3, OUT_W - 0.3, 1.0, 0.2, 4)
    c.place(apron, 0, 0, RAIL_BOTTOM - 0.5 + 0.02)
    c.freeze(apron)
    rails = c.join("Table_Rails", [rails, apron])
    planar_uv(rails, OUT_L, OUT_W)
    c.smooth(rails, 40)
    c.assign(rails, c.material("Pool_Rail", (1, 1, 1, 1), 0.3, coat=0.6, image=rail_img))

    cups = []
    for (x, y, r) in POCKETS:
        cup = c.lathe("cup", [(0.0, -0.75), (r * 0.7, -0.75), (r, -0.6), (r, RAIL_TOP)], 40, caps=(False, False), inside=True)
        c.place(cup, x, y, 0)
        c.freeze(cup)
        cups.append(cup)
    pockets = c.join("Table_Pockets", cups)
    c.smooth(pockets, 60)
    c.assign(pockets, c.material("Pool_Pocket", c.hex_color("141018"), 0.9))
    return [bed, cush, rails, pockets]


def build_ball(img):
    ball = c.uv_sphere("Ball", BALL_R, 48, 24)
    c.smooth(ball, 180)
    c.assign(ball, c.material("Pool_Ball", (1, 1, 1, 1), 0.15, coat=1.0, image=img))
    return ball


def build_cue(img):
    cue = c.lathe("Cue", [(r, z) for (r, z, _) in CUE_PROFILE], 32, caps=(False, False))
    cue.rotation_euler = (math.radians(-90), 0, 0)  # Blender +Z to +Y: the butt runs to Unity -Z, the tip faces +Z
    c.freeze(cue)
    c.smooth(cue, 30)
    c.assign(cue, c.material("Pool_Cue", (1, 1, 1, 1), 0.3, coat=0.7, image=img))
    return cue


# ---------------------------------------------------------------- build

c.reset_scene()
OUT = c.out_dir("Pool")

# only some skins' textures, leaving the models alone:  blender ... -P pool.py -- textures month_gold
if c.args()[:1] == ["textures"]:
    for k in c.args()[1:]:
        if k in TABLE_SKINS:
            paint_felt(k)
            paint_rail(k)
        if k in CUE_SKINS:
            paint_cue(k)
    sys.exit(0)

table_imgs = {k: (paint_felt(k), paint_rail(k)) for k in TABLE_SKINS}
ball_imgs = [paint_ball(n) for n in range(16)]
cue_imgs = {k: paint_cue(k) for k in CUE_SKINS}

table = build_table(*table_imgs["classic_green"])
c.export_fbx(table, os.path.join(OUT, "pool_table.fbx"))
ball = build_ball(ball_imgs[0])
c.export_fbx([ball], os.path.join(OUT, "pool_ball.fbx"))
cue = build_cue(cue_imgs["classic"])
c.export_fbx([cue], os.path.join(OUT, "pool_cue.fbx"))

# ---- previews (nothing below changes the exported files)


def ball_copy(n, x, y):
    dup = ball.copy()
    dup.data = ball.data.copy()
    m = bpy.data.materials["Pool_Ball"].copy()
    [nd for nd in m.node_tree.nodes if nd.type == "TEX_IMAGE"][0].image = ball_imgs[n]
    dup.data.materials.clear()
    dup.data.materials.append(m)
    c.link(dup)
    dup.location = (x, y, BALL_R)
    dup.hide_render = False
    return dup


for o in table + [cue]:
    o.hide_render = True
ball.hide_render = True

row = [ball_copy(n, (n % 8) * 0.95, -(n // 8) * 0.95) for n in range(16)]
c.preview(row, "pool/balls", elevation=30, azimuth=-10)
row2 = [ball_copy(n, (n % 8) * 0.95, -(n // 8) * 0.95) for n in range(16)]
for o in row2:
    o.rotation_euler = (0, 0, math.radians(90))
for o in row:
    o.hide_render = True
c.preview(row2, "pool/balls_turned", elevation=60, azimuth=0)
for o in row + row2:
    bpy.data.objects.remove(o, do_unlink=True)

cues = []
for i, (k, img) in enumerate(cue_imgs.items()):
    dup = cue.copy()
    dup.data = cue.data.copy()
    m = bpy.data.materials["Pool_Cue"].copy()
    [nd for nd in m.node_tree.nodes if nd.type == "TEX_IMAGE"][0].image = img
    dup.data.materials.clear()
    dup.data.materials.append(m)
    c.link(dup)
    dup.location = (i * 0.5, 0, 0)
    dup.hide_render = False
    cues.append(dup)
c.preview(cues, "pool/cues", elevation=55, azimuth=-60)
for o in cues:
    o.hide_render = True
# the joint up close (the middle of the cue)
tip = cues[0]
tip.hide_render = False
c.preview([tip], "pool/cue_joint", size=512, elevation=20, azimuth=-80, margin=0.12)
tip.hide_render = True

# the opening rack: apex on the foot spot, the 8 in the middle of row three, a solid and a stripe in the back corners
for o in table:
    o.hide_render = False
rack = [[1], [10, 2], [3, 8, 11], [12, 4, 13, 5], [6, 14, 7, 15, 9]]
shown = []
d = 2 * BALL_R + 0.005
for i, r in enumerate(rack):
    for j, n in enumerate(r):
        shown.append(ball_copy(n, L / 4 + i * d * math.sqrt(3) / 2, (j - (len(r) - 1) / 2) * d))
shown.append(ball_copy(0, -L / 4, 0))
aim = cue.copy()
aim.data = cue.data
c.link(aim)
aim.hide_render = False
aim.rotation_euler = (math.radians(4), 0, math.radians(90))   # behind the cue ball, aimed at the rack
aim.location = (-L / 4 - BALL_R - 0.25, 0, BALL_R + 0.05)
c.preview(table + shown + [aim], "pool/table_set", elevation=58, azimuth=0, margin=1.0)

felt_mat = bpy.data.materials["Pool_Felt"]
rail_mat = bpy.data.materials["Pool_Rail"]
for skin, (f_img, r_img) in table_imgs.items():
    [n for n in felt_mat.node_tree.nodes if n.type == "TEX_IMAGE"][0].image = f_img
    [n for n in rail_mat.node_tree.nodes if n.type == "TEX_IMAGE"][0].image = r_img
    c.preview(table + shown, "pool/skin_" + skin, size=512, elevation=75, azimuth=0, margin=0.85)
c.log("pool done")
