"""
Tapzy Juice Slash models (plan step 13). Run headless:

    blender -b --factory-startup -P Tools/Blender/fruit.py

Writes Assets/Tapzy/Models/JuiceSlash/:
- juice_<kind>.fbx for watermelon, orange, apple, banana, golden, frost. Each holds three meshes:
  <Kind> (whole), <Kind>_HalfA and <Kind>_HalfB (pre-cut, with a flesh-coloured cut face).
  All three share the fruit's pivot (its centre), so on a slice the game hides the whole fruit,
  shows both halves at the same transform and pushes them apart. The cut is the plane x = 0:
  the halves separate along the model's X axis, so the game turns the fruit about the view axis
  until X lies across the swipe. HalfA is the +X half in Blender (it imports as -X in Unity,
  which mirrors X); the two are opposite either way.
- juice_bomb.fbx: Bomb (no halves; it explodes).
- Textures/ juice_<kind>_skin.png and juice_<kind>_flesh.png, juice_bomb.png.

Materials per mesh: 0 skin, 1 flesh (cut face), 2 stem/stalk, 3 leaf (apple, golden).
The bomb: 0 shell, 1 fuse, 2 metal cap, 3 spark (emissive).
Scale: 1 unit = 100 px of the 2D game's canvas, so the radii match JuiceSlashGame.Looks
(watermelon 0.95, orange 0.75, apple 0.72, banana 0.70, golden 0.80, frost 0.75, bomb 0.80).
Long axes: the watermelon, apple and golden fruit stand along Unity Y; the banana lies along X.
"""

import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402

FLESH_SLOT, EXTRA_SLOT = 1, 2


# ---------------------------------------------------------------- shapes

def tube(name, path, radii, segments=24, ridges=0, ridge_depth=0.0):
    """
    A closed tube along a path of points in the XZ plane, with a radius at each point (ends pinch to
    the given radii and are capped). UVs: u around, v along the path. ridges adds flat-ish sides.
    """
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    up = Vector((0, 1, 0))
    rings = []
    n = len(path)
    lengths = [0.0]
    for i in range(1, n):
        lengths.append(lengths[-1] + (Vector(path[i]) - Vector(path[i - 1])).length)
    for i, (p, r) in enumerate(zip(path, radii)):
        a = Vector(path[max(i - 1, 0)])
        b = Vector(path[min(i + 1, n - 1)])
        t = (b - a).normalized()
        nrm = up.cross(t).normalized()
        ring = []
        for s in range(segments):
            th = 2 * math.pi * s / segments
            rr = r * (1 - ridge_depth * (0.5 + 0.5 * math.cos(th * ridges))) if ridges else r
            ring.append(bm.verts.new(Vector(p) + (nrm * math.cos(th) + up * math.sin(th)) * rr))
        rings.append(ring)
    total = lengths[-1] or 1
    for i in range(n - 1):
        for s in range(segments):
            s2 = (s + 1) % segments
            f = bm.faces.new((rings[i][s], rings[i][s2], rings[i + 1][s2], rings[i + 1][s]))
            us = (s / segments, (s + 1) / segments)
            vs = (lengths[i] / total, lengths[i + 1] / total)
            for loop, uvv in zip(f.loops, ((us[0], vs[0]), (us[1], vs[0]), (us[1], vs[1]), (us[0], vs[1]))):
                loop[uv].uv = uvv
    for ring, v in ((rings[0][::-1], 0.0), (rings[-1], 1.0)):
        f = bm.faces.new(ring)
        for loop in f.loops:
            loop[uv].uv = (0.5, v)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return c.from_bmesh(name, bm)


def slab(name, outline, thickness):
    """A thin solid from a closed outline [(x, y), ...] in the XY plane, centred on z = 0."""
    bm = bmesh.new()
    lo = [bm.verts.new((x, y, -thickness / 2)) for (x, y) in outline]
    hi = [bm.verts.new((x, y, thickness / 2)) for (x, y) in outline]
    bm.faces.new(lo[::-1])
    bm.faces.new(hi)
    for i in range(len(outline)):
        j = (i + 1) % len(outline)
        bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.loops.layers.uv.new("UVMap")
    return c.from_bmesh(name, bm)


def join_with(name, objs, mats):
    """Joins parts, keeping each face's material index (a part with no slots would lose it)."""
    for o in objs:
        keep = [p.material_index for p in o.data.polygons]  # clearing the slots resets these
        c.assign(o, *mats)
        for p, i in zip(o.data.polygons, keep):
            p.material_index = i
    return c.join(name, objs)


def set_material_index(obj, index):
    for p in obj.data.polygons:
        p.material_index = index
    return obj


def apple_profile(r):
    """Bottom to top, (radius, height), for an apple of radius r: a dimple at each pole."""
    pts = [(0.0, -0.62), (0.16, -0.66), (0.42, -0.62), (0.66, -0.42), (0.78, -0.12), (0.8, 0.12),
           (0.74, 0.38), (0.58, 0.58), (0.36, 0.68), (0.16, 0.62), (0.05, 0.5), (0.0, 0.46)]
    k = r / 0.8
    return [(a * k, b * k) for (a, b) in pts]


def stem_and_leaf(r, leaf=True):
    stem = c.cylinder("stem", 0.035 * r / 0.72, 0.28 * r / 0.72, 10, z=0.0)
    stem.rotation_euler = (math.radians(12), math.radians(6), 0)
    stem.location = (0, 0, 0.42 * r / 0.8)
    c.freeze(stem)
    parts = [stem]
    if leaf:
        # a pointed oval, lying off to the +X side so the cut at x = 0 misses it
        outline = []
        for i in range(24):
            t = math.pi * 2 * i / 24
            x = 0.5 * (1 - math.cos(t))
            y = 0.18 * math.sin(t) * (1 - abs(x - 0.45) * 0.8)
            outline.append((x, y))
        lf = slab("leaf", outline, 0.025)
        lf.scale = (0.42 * r / 0.72,) * 3
        lf.rotation_euler = (math.radians(15), math.radians(-28), math.radians(-25))
        lf.location = (0.05, 0.02, 0.6 * r / 0.8)
        c.freeze(lf)
        parts.append(lf)
    set_material_index(stem, EXTRA_SLOT)
    if leaf:
        set_material_index(lf, 3)
    return parts


# ---------------------------------------------------------------- textures

TEX = {}


def save(cv, name):
    img = cv.save(os.path.join(OUT, "Textures", name + ".png"))
    TEX[name] = img
    return img


def skin_texture(kind):
    W = 1024
    if kind == "watermelon":
        cv = c.Canvas(W, c.hex_color("3DB35A"), height=W // 2)
        cv.blend(cv.noise(12, 1) * 0.3, c.hex_color("2E9E4F"))
        # dark wavy stripes from pole to pole
        wav = cv.noise(4, 2) * 0.05 + np.sin(cv.v * math.pi * 10) * 0.006
        k = np.abs(((cv.u + wav) * 14) % 1.0 - 0.5)
        cv.blend(np.clip((0.22 - k) / 0.04, 0, 1) * (0.7 + 0.3 * cv.noise(30, 3)), c.hex_color("1B5E2B"))
        cv.blend((cv.v > 0.96) * 0.6, c.hex_color("C9B458"))  # the stalk end
    elif kind == "orange":
        cv = c.Canvas(W, c.hex_color("FF9A1F"), height=W // 2)
        cv.blend(cv.noise(10, 4) * 0.35, c.hex_color("F57C00"))
        dimples = cv.noise(220, 5)
        cv.blend(np.clip(dimples - 0.55, 0, 1) * 1.2, c.hex_color("C25E00"))
        cv.blend(np.clip(0.4 - dimples, 0, 1) * 1.0, c.hex_color("FFC46B"))
        cv.band(0.975, 1.0, c.hex_color("6B8E23"))
    elif kind in ("apple", "golden"):
        # lathe UVs: v runs bottom to top along the profile
        if kind == "apple":
            base, streak, top = "E53935", "B71C1C", "FFB74D"
        else:
            base, streak, top = "FFC233", "E0A100", "FFF2B3"
        cv = c.Canvas(W, c.hex_color(base), height=W // 2)
        n = cv.noise(60, 7)
        streaks = 0.5 + 0.5 * np.sin(cv.u * math.pi * 90 + cv.noise(5, 8) * 8)
        cv.blend(streaks * n * 0.45, c.hex_color(streak))
        cv.blend(np.clip((cv.v - 0.55) * 2.0, 0, 1) * cv.noise(8, 9) * 0.5, c.hex_color(top))
        cv.blend(np.clip((cv.v - 0.9) * 10, 0, 1) * 0.5, c.hex_color("8D6E2C" if kind == "apple" else "B8860B"))
        if kind == "golden":
            rng = np.random.default_rng(11)
            for _ in range(70):
                cv.circle(rng.random(), rng.random() * 0.9 + 0.05, rng.random() * 0.004 + 0.002, c.hex_color("FFFFFF", 0.9), sx=0.5)
    elif kind == "banana":
        cv = c.Canvas(W, c.hex_color("FFE14D"), height=W // 2)
        cv.blend(cv.noise(8, 12) * 0.3, c.hex_color("F2C200"))
        for i in range(5):  # the ridges run along the banana (v is along, u is around)
            cv.line((i + 0.5) / 5, 0, (i + 0.5) / 5, 1, 0.012, c.hex_color("D9A800", 0.5))
        rng = np.random.default_rng(13)
        for _ in range(40):  # ripe freckles
            cv.circle(rng.random(), rng.random() * 0.8 + 0.1, rng.random() * 0.006 + 0.002, c.hex_color("7A4A12", 0.7))
        cv.blend(np.clip((0.07 - cv.v) / 0.03, 0, 1), c.hex_color("4A3018"))      # the blossom tip
        cv.blend(np.clip((cv.v - 0.86) / 0.04, 0, 1), c.hex_color("7FA33A"))      # the stalk, still green
        cv.blend(np.clip((cv.v - 0.97) / 0.02, 0, 1), c.hex_color("4A3018"))
    elif kind == "frost":
        cv = c.Canvas(W, c.hex_color("8FE3FF"), height=W // 2)
        cv.blend(cv.noise(14, 15) * 0.5, c.hex_color("4FC3F7"))
        cv.blend(np.clip(cv.noise(90, 16) - 0.5, 0, 1) * 1.6, c.hex_color("FFFFFF"))
        rng = np.random.default_rng(17)
        for _ in range(30):  # frost crystals: little six-armed stars
            x, y, s = rng.random(), rng.random() * 0.8 + 0.1, rng.random() * 0.02 + 0.015
            for a in range(3):
                t = a * math.pi / 3
                cv.line(x - math.cos(t) * s * 0.5, y - math.sin(t) * s, x + math.cos(t) * s * 0.5, y + math.sin(t) * s,
                        0.003, c.hex_color("FFFFFF", 0.9), sx=0.5)
    elif kind == "bomb":
        cv = c.Canvas(W, c.hex_color("2A2730"), height=W // 2)
        cv.blend(cv.noise(16, 18) * 0.5, c.hex_color("15131A"))
        cv.band(0.44, 0.56, c.hex_color("E53935"))                  # a red danger band round the middle
        for i in range(12):
            cv.circle((i + 0.5) / 12, 0.5, 0.025, c.hex_color("FFC233"), sx=0.5)
        cv.band(0.0, 0.04, c.hex_color("15131A"))
    return save(cv, "juice_%s_skin" % kind if kind != "bomb" else "juice_bomb")


def flesh_texture(kind, size=512):
    """The cut face: the cut outline maps onto the circle of radius 0.5 round the centre."""
    look = {
        "watermelon": ("FF4D6D", "FF7A8E"),
        "orange": ("FFB84D", "FFD27A"),
        "apple": ("FFF3C4", "FFFBE6"),
        "banana": ("FFF2C2", "FFF8D6"),
        "golden": ("FFE79A", "FFF6D0"),
        "frost": ("CFF4FF", "F2FDFF"),
    }[kind]
    cv = c.Canvas(size, c.hex_color(look[0]))
    r = np.sqrt((cv.u - 0.5) ** 2 + (cv.v - 0.5) ** 2)
    cv.blend(np.clip(1 - r * 2.2, 0, 1) * 0.8, c.hex_color(look[1]))  # juicier, lighter towards the middle
    cv.blend(cv.noise(40, 20) * 0.12, c.hex_color("FFFFFF"))
    if kind == "watermelon":
        cv.circle(0.5, 0.5, 0.485, c.hex_color("2E7D32"), width=0.03)
        cv.circle(0.5, 0.5, 0.445, c.hex_color("E8F5C8"), width=0.05)
        cv.circle(0.5, 0.5, 0.41, c.hex_color("FFB3BF"), width=0.02)
        for i in range(14):  # black seeds in a ring, pointing at the centre
            a = 2 * math.pi * i / 14 + 0.2
            for rr in (0.22, 0.3):
                x, y = 0.5 + math.cos(a + rr) * rr, 0.5 + math.sin(a + rr) * rr
                cv.line(x, y, x + math.cos(a + rr) * 0.025, y + math.sin(a + rr) * 0.025, 0.022, c.hex_color("1A1A1A"))
    elif kind == "orange":
        cv.circle(0.5, 0.5, 0.48, c.hex_color("FF8A00"), width=0.04)
        cv.circle(0.5, 0.5, 0.445, c.hex_color("FFF1D6"), width=0.03)
        for i in range(10):  # segment walls
            a = 2 * math.pi * i / 10
            cv.line(0.5, 0.5, 0.5 + math.cos(a) * 0.43, 0.5 + math.sin(a) * 0.43, 0.012, c.hex_color("FFF1D6"))
        rng = np.random.default_rng(21)
        for _ in range(140):  # juice cells
            a, rr = rng.random() * 2 * math.pi, rng.random() * 0.38 + 0.05
            cv.circle(0.5 + math.cos(a) * rr, 0.5 + math.sin(a) * rr, 0.012, c.hex_color("FFD27A", 0.6))
        cv.circle(0.5, 0.5, 0.045, c.hex_color("FFF1D6"))
    elif kind in ("apple", "golden"):
        core = c.hex_color("EAD9A0" if kind == "apple" else "F2D46B")
        # the core: an oval down the middle with a star-shaped heart, and two seeds
        d = np.sqrt(((cv.u - 0.5) / 0.6) ** 2 + ((cv.v - 0.48) / 1.0) ** 2) - 0.2
        cv.blend(cv.coverage(d) * 0.7, core)
        cv.line(0.5, 0.68, 0.5, 0.95, 0.012, core)   # up to the stem
        cv.line(0.5, 0.28, 0.5, 0.06, 0.012, core)   # down to the blossom end
        seed = c.hex_color("5D3A1A" if kind == "apple" else "8D6E2C")
        for s in (-1, 1):
            x = 0.5 + s * 0.045
            cv.line(x, 0.44, x + s * 0.01, 0.52, 0.035, seed)
        if kind == "golden":
            rng = np.random.default_rng(22)
            for _ in range(50):
                cv.circle(rng.random() * 0.8 + 0.1, rng.random() * 0.8 + 0.1, rng.random() * 0.005 + 0.002, c.hex_color("FFFFFF", 0.9))
        cv.circle(0.5, 0.5, 0.49, c.hex_color("E53935" if kind == "apple" else "FFC233"), width=0.02)
    elif kind == "banana":
        cv.circle(0.5, 0.5, 0.47, c.hex_color("FFE14D"), width=0.06)
        cv.circle(0.5, 0.5, 0.43, c.hex_color("F7EFC0"), width=0.02)
        for i in range(3):  # the three seed lines meeting in the middle
            a = 2 * math.pi * i / 3 + math.pi / 2
            cv.line(0.5, 0.5, 0.5 + math.cos(a) * 0.14, 0.5 + math.sin(a) * 0.14, 0.03, c.hex_color("E8D79A"))
        cv.circle(0.5, 0.5, 0.03, c.hex_color("8A7240"))
    elif kind == "frost":
        cv.circle(0.5, 0.5, 0.48, c.hex_color("4FC3F7"), width=0.04)
        for i in range(6):  # a big snowflake in the ice
            a = math.pi * i / 3
            ex, ey = 0.5 + math.cos(a) * 0.36, 0.5 + math.sin(a) * 0.36
            cv.line(0.5, 0.5, ex, ey, 0.018, c.hex_color("FFFFFF"))
            for f in (0.45, 0.7):
                bx, by = 0.5 + math.cos(a) * 0.36 * f, 0.5 + math.sin(a) * 0.36 * f
                for s in (-1, 1):
                    t = a + s * math.radians(45)
                    cv.line(bx, by, bx + math.cos(t) * 0.08, by + math.sin(t) * 0.08, 0.012, c.hex_color("FFFFFF"))
    return save(cv, "juice_%s_flesh" % kind)


# ---------------------------------------------------------------- materials

def materials(kind):
    skin = TEX["juice_%s_skin" % kind]
    flesh = TEX["juice_%s_flesh" % kind]
    gold = kind == "golden"
    frost = kind == "frost"
    m_skin = c.material("Juice_%s_Skin" % kind.title(), (1, 1, 1, 1),
                        0.25 if gold else (0.15 if frost else 0.45),
                        metallic=0.85 if gold else 0.0, coat=0.6 if kind in ("apple", "frost") else 0.2, image=skin,
                        emission=c.hex_color("FFC233") if gold else None, emission_strength=0.15 if gold else 0.0)
    m_flesh = c.material("Juice_%s_Flesh" % kind.title(), (1, 1, 1, 1), 0.35, coat=0.8, image=flesh)
    extra = {"banana": "4A3018", "frost": "E6FAFF"}.get(kind, "5D3A1A")
    m_extra = c.material("Juice_%s_Extra" % kind.title(), c.hex_color(extra), 0.6)
    return m_skin, m_flesh, m_extra


# ---------------------------------------------------------------- whole fruit

def build_whole(kind):
    parts = []
    if kind == "watermelon":
        body = c.uv_sphere("body", 0.95, 48, 24)
        body.scale = (1.0, 1.0, 1.2)
        c.freeze(body)
    elif kind == "orange":
        body = c.uv_sphere("body", 0.75, 48, 24)
        body.scale = (1.0, 1.0, 0.94)
        c.freeze(body)
    elif kind in ("apple", "golden"):
        r = 0.72 if kind == "apple" else 0.8
        body = c.lathe("body", apple_profile(r), 48, caps=(False, False))
        parts += stem_and_leaf(r, leaf=True)
    elif kind == "banana":
        # an arc lying along X, ends curling up; 5 soft ridges; thick in the middle, pinched at the ends
        n = 28
        path, radii = [], []
        for i in range(n):
            t = i / (n - 1)
            x = (t - 0.5) * 1.75
            path.append((x, 0.0, 0.55 * (2 * t - 1) ** 2 - 0.2))
            radii.append(0.26 * max(math.sin(math.pi * t), 0.0) ** 0.55 + 0.02)
        body = tube("body", path, radii, 30, ridges=5, ridge_depth=0.08)
        # the stalk: a short square-ish stub off the +X end
        stalk = tube("stalk", [(0.86, 0, 0.36), (0.95, 0, 0.47), (1.0, 0, 0.55)], [0.05, 0.045, 0.04], 8)
        set_material_index(stalk, EXTRA_SLOT)
        parts.append(stalk)
    elif kind == "frost":
        body = c.uv_sphere("body", 0.75, 14, 8)  # faceted, like cut ice
    else:
        raise ValueError(kind)
    mats = list(materials(kind))
    if kind in ("apple", "golden"):
        mats.append(c.material("Juice_Leaf", c.hex_color("43A047"), 0.5))
    obj = join_with(kind.title(), [body] + parts, mats)
    if kind == "frost":
        obj.data.shade_flat()
    else:
        c.smooth(obj, 60 if kind != "banana" else 50)
    return obj


# ---------------------------------------------------------------- halves

def cut_half(whole, keep_positive, name):
    """Copies the whole fruit, keeps one side of x = 0 and closes the cut with a flesh face."""
    obj = whole.copy()
    obj.data = whole.data.copy()
    obj.name = name
    c.link(obj)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
    res = bmesh.ops.bisect_plane(bm, geom=geom, dist=1e-5, plane_co=(0, 0, 0), plane_no=(1, 0, 0),
                                 clear_inner=keep_positive, clear_outer=not keep_positive)
    cut_edges = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
    filled = bmesh.ops.holes_fill(bm, edges=cut_edges, sides=0)["faces"]
    if not filled:
        raise RuntimeError("could not close the cut on " + name)
    tri = bmesh.ops.triangulate(bm, faces=filled, quad_method="BEAUTY", ngon_method="BEAUTY")["faces"]
    # the cut outline maps onto the flesh texture's circle (radius 0.5 round the centre)
    cut_verts = {v for f in tri for v in f.verts}
    ys = [v.co.y for v in cut_verts]
    zs = [v.co.z for v in cut_verts]
    cy, cz = (min(ys) + max(ys)) / 2, (min(zs) + max(zs)) / 2
    hy, hz = max((max(ys) - min(ys)) / 2, 1e-4), max((max(zs) - min(zs)) / 2, 1e-4)
    uv = bm.loops.layers.uv.active
    for f in tri:
        f.material_index = FLESH_SLOT
        f.smooth = False
        for loop in f.loops:
            loop[uv].uv = (0.5 + (loop.vert.co.y - cy) / hy * 0.5, 0.5 + (loop.vert.co.z - cz) / hz * 0.5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    return obj


# ---------------------------------------------------------------- bomb

def build_bomb():
    r = 0.8
    body = c.uv_sphere("body", r * 0.92, 48, 24)
    cap = c.cylinder("cap", r * 0.26, r * 0.22, 24, z=r * 0.8)
    c.bevel(cap, 0.03, 2, 30)
    c.apply_modifiers(cap)
    set_material_index(cap, EXTRA_SLOT)
    path = []
    for i in range(10):
        t = i / 9
        path.append((0.18 * math.sin(t * 2.2) * r, 0.0, r * (1.0 + 0.45 * t)))
    fuse = tube("fuse", path, [0.045 * r] * 10, 10)
    set_material_index(fuse, 1)
    spark = c.uv_sphere("spark", 0.09 * r, 12, 8)
    spark.location = Vector(path[-1]) + Vector((0, 0, 0.04))
    c.freeze(spark)
    set_material_index(spark, 3)
    skin = TEX["juice_bomb"]
    bomb = join_with("Bomb", [body, cap, fuse, spark], (
             c.material("Juice_Bomb", (1, 1, 1, 1), 0.25, metallic=0.4, coat=0.6, image=skin),
             c.material("Juice_Bomb_Fuse", c.hex_color("C8A26B"), 0.8),
             c.material("Juice_Bomb_Metal", c.hex_color("8C8C99"), 0.35, metallic=0.9),
             c.material("Juice_Bomb_Spark", c.hex_color("FFC233"), 0.5, emission=c.hex_color("FFD966"), emission_strength=6.0)))
    c.smooth(bomb, 50)
    return bomb


# ---------------------------------------------------------------- build

c.reset_scene()
OUT = c.out_dir("JuiceSlash")
KINDS = ["watermelon", "orange", "apple", "banana", "golden", "frost"]

for k in KINDS:
    skin_texture(k)
    flesh_texture(k)
skin_texture("bomb")

built = {}
for k in KINDS:
    whole = build_whole(k)
    a = cut_half(whole, True, whole.name + "_HalfA")
    b = cut_half(whole, False, whole.name + "_HalfB")
    c.export_fbx([whole, a, b], os.path.join(OUT, "juice_%s.fbx" % k))
    built[k] = (whole, a, b)
bomb = build_bomb()
c.export_fbx([bomb], os.path.join(OUT, "juice_bomb.fbx"))

# ---- previews (nothing below changes the exported files)
for objs in built.values():
    for o in objs[1:]:
        o.hide_render = True
wholes = [built[k][0] for k in KINDS] + [bomb]
c.lay_out(wholes, 0.35)
c.preview(wholes, "juice/whole", elevation=20, azimuth=-20)
for o in wholes:
    o.hide_render = True

shown = []
x = 0.0
for k in KINDS:
    _, a, b = built[k]
    # turn each half so its cut face looks at the camera, and set the pair side by side, slightly apart
    for half, turn in ((b, -90), (a, 90)):
        half.hide_render = False
        half.rotation_euler = (0, 0, math.radians(turn))
        half.location = (0, 0, 0)
        shown.append(half)
    c.lay_out([b, a], 0.08)
    for half in (b, a):
        half.location.x += x
    lo, hi = c._bounds([b, a])
    x = hi.x + 0.35
c.preview(shown, "juice/halves", elevation=15, azimuth=0)
for o in shown:
    o.hide_render = True

# one close-up per fruit: whole on the left, the opened halves on the right
for k in KINDS:
    whole, a, b = built[k]
    whole.location = (0, 0, 0)
    whole.rotation_euler = (0, 0, math.radians(30))
    whole.hide_render = a.hide_render = b.hide_render = False
    a.location = b.location = (0, 0, 0)
    c.lay_out([whole, b, a], 0.25)
    c.preview([whole, b, a], "juice/" + k, size=512, elevation=25, azimuth=0)
    for o in (whole, a, b):
        o.hide_render = True
c.log("fruit done")
