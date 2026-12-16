"""
Tapzy dice and token sprites for the 2D board games (plan step 14). Run headless:

    blender -b --factory-startup -P Tools/Blender/dice_tokens.py

Renders straight into Assets/Tapzy/Resources/Art/ (transparent PNGs, picked up by UI/Art.cs):
- dice_1.png .. dice_6.png    the die at rest, face up, seen from slightly above-front (256 x 256)
- dice_roll_00.png .. _11.png a tumble loop played while the die rolls (256 x 256)
- ludo_token.png              a classic tiered pawn, three-quarter view (256 x 256)
- snake_token.png             a rounder bullet pawn with a ball head (256 x 256)

The pawns are rendered white with soft grey shading and a dark outline: the game tints them with
each player's colour (Image.color multiplies), so one sprite serves every seat, and the outline
keeps a pawn visible on a square of its own colour.
"""

import math
import os
import sys

import bpy
import numpy as np
from mathutils import Euler, Quaternion, Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402

ART = os.path.join(c.ROOT, "Assets", "Tapzy", "Resources", "Art")
SIZE = 256
DIE = 1.0           # edge length
PIP_R = 0.095
PIP_AT = 0.26       # pip offset from the face centre

# where the pips sit on a face, in face coordinates (-1..1)
PIPS = {
    1: [(0, 0)],
    2: [(-1, 1), (1, -1)],
    3: [(-1, 1), (0, 0), (1, -1)],
    4: [(-1, 1), (1, 1), (-1, -1), (1, -1)],
    5: [(-1, 1), (1, 1), (0, 0), (-1, -1), (1, -1)],
    6: [(-1, 1), (1, 1), (-1, 0), (1, 0), (-1, -1), (1, -1)],
}
# which face looks which way (opposite faces add up to 7)
FACES = {1: (0, 0, 1), 6: (0, 0, -1), 2: (0, -1, 0), 5: (0, 1, 0), 3: (1, 0, 0), 4: (-1, 0, 0)}


# ---------------------------------------------------------------- models

def build_die():
    body = c.rounded_box("Die", DIE, DIE, DIE, 0.16, 6)
    c.smooth(body, 30)
    c.assign(body, c.material("Die_Body", c.hex_color("FBF8F1"), 0.25, coat=0.6))
    pip_mat = c.material("Die_Pip", c.hex_color("1E1B2E"), 0.4)
    red = c.material("Die_Pip_One", c.hex_color("E53935"), 0.4)
    pips = []
    for value, normal in FACES.items():
        n = Vector(normal)
        # two axes across the face
        a = Vector((1, 0, 0)) if abs(n.x) < 0.5 else Vector((0, 1, 0))
        b = n.cross(a)
        for (x, y) in PIPS[value]:
            pip = c.uv_sphere("pip", PIP_R * (1.6 if value == 1 else 1.0), 20, 10)
            pip.scale = (1, 1, 0.45)
            c.freeze(pip)
            # turn the flattened pip to face along n, then sink it so only a shallow dish shows
            pip.rotation_euler = n.to_track_quat("Z", "Y").to_euler()
            pip.location = n * (DIE / 2 - 0.012) + (a * x + b * y) * PIP_AT
            c.freeze(pip)
            c.assign(pip, red if value == 1 else pip_mat)
            c.smooth(pip, 80)
            pips.append(pip)
    die = c.join("Die", [body] + pips)
    return die


def build_ludo_pawn():
    # a classic tiered pawn: wide base, waist, collar, ball head (radius, height) bottom to top
    profile = [(0.0, 0.0), (0.48, 0.0), (0.5, 0.05), (0.48, 0.12), (0.36, 0.18), (0.3, 0.3), (0.22, 0.55),
               (0.18, 0.72), (0.3, 0.76), (0.31, 0.8), (0.2, 0.84)]
    body = c.lathe("body", profile, 48, caps=(False, True))
    head = c.uv_sphere("head", 0.24, 40, 20)
    head.location = (0, 0, 1.03)
    c.freeze(head)
    pawn = c.join("LudoPawn", [body, head])
    c.smooth(pawn, 50)
    c.assign(pawn, c.material("Pawn", c.hex_color("FFFFFF"), 0.3, coat=0.8))
    return pawn


def build_snake_pawn():
    # a rounder bullet: a domed body and a ball head on a short neck
    profile = [(0.0, 0.0), (0.44, 0.0), (0.46, 0.06), (0.44, 0.14), (0.38, 0.32), (0.28, 0.52), (0.16, 0.66),
               (0.12, 0.7)]
    body = c.lathe("body", profile, 48, caps=(False, True))
    head = c.uv_sphere("head", 0.22, 40, 20)
    head.location = (0, 0, 0.84)
    c.freeze(head)
    ring = c.lathe("ring", [(0.42, 0.13), (0.475, 0.15), (0.475, 0.19), (0.4, 0.21)], 48, caps=(False, False))
    pawn = c.join("SnakePawn", [body, head, ring])
    c.smooth(pawn, 50)
    c.assign(pawn, c.material("Pawn", c.hex_color("FFFFFF"), 0.3, coat=0.8))
    return pawn


# ---------------------------------------------------------------- rendering

def stage():
    scene = bpy.context.scene
    scene.render.resolution_x = scene.render.resolution_y = SIZE
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "BLENDER_EEVEE"

    world = bpy.data.worlds.new("World")
    scene.world = world
    try:
        world.use_nodes = True
    except Exception:
        pass
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (1, 1, 1, 1)
    bg.inputs["Strength"].default_value = 0.55   # soft fill from all round, so shadows stay light and tintable

    for (n, energy, rot) in (("Key", 3.2, (35, 0, 25)), ("Rim", 1.2, (70, 0, 200))):
        ld = bpy.data.lights.new(n, "SUN")
        ld.energy = energy
        ld.angle = math.radians(8)
        obj = c.link(bpy.data.objects.new(n, ld))
        obj.rotation_euler = tuple(math.radians(a) for a in rot)

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam = c.link(bpy.data.objects.new("Cam", cam_data))
    scene.camera = cam
    return cam


def aim(cam, target, elevation, scale, azimuth=0.0):
    el, az = math.radians(elevation), math.radians(azimuth)
    d = Vector((math.cos(el) * math.sin(az), -math.cos(el) * math.cos(az), math.sin(el)))
    cam.location = Vector(target) + d * 10
    cam.rotation_euler = (-d).to_track_quat("-Z", "Y").to_euler()
    cam.data.ortho_scale = scale
    cam.data.clip_end = 30


def render(name):
    path = os.path.join(ART, name + ".png")
    bpy.context.scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    c.log("sprite", os.path.relpath(path, c.ROOT))


def outline(name, width=5, colour=(0.09, 0.07, 0.14)):
    """Adds a dark sticker outline round a rendered sprite: dark stays dark under the game's tint."""
    path = os.path.join(ART, name + ".png")
    img = bpy.data.images.load(path)
    w, h = img.size
    px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
    a = px[..., 3]
    grown = a.copy()
    for dy in range(-width, width + 1):
        for dx in range(-width, width + 1):
            if dx * dx + dy * dy <= width * width:
                grown = np.maximum(grown, np.roll(np.roll(a, dy, 0), dx, 1))
    # the outline sits under the sprite: composite the sprite over a dark silhouette
    out = np.empty_like(px)
    out[..., :3] = px[..., :3] * a[..., None] + np.array(colour, dtype=np.float32) * (1 - a[..., None])
    out[..., 3] = grown
    img.pixels.foreach_set(out.ravel())
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def show_only(obj):
    for o in bpy.context.scene.objects:
        if o.type == "MESH":
            o.hide_render = o is not obj


# the die turned so each value faces up (+Z), with a small twist so it looks thrown, not placed
UP = {
    1: (0, 0, 0),
    6: (180, 0, 0),
    2: (-90, 0, 0),
    5: (90, 0, 0),
    3: (0, -90, 0),
    4: (0, 90, 0),
}


# ---------------------------------------------------------------- build

c.reset_scene()
os.makedirs(ART, exist_ok=True)
cam = stage()
die = build_die()
ludo = build_ludo_pawn()
snake = build_snake_pawn()

show_only(die)
aim(cam, (0, 0, 0), 62, 1.75)
for value, rot in UP.items():
    die.rotation_euler = Euler(tuple(math.radians(a) for a in rot), "XYZ")
    die.rotation_euler.rotate(Euler((0, 0, math.radians(-14)), "XYZ"))
    render("dice_%d" % value)

# the tumble: a full turn about a tilted axis, so every frame shows a different mix of faces
frames = 12
axis = Vector((1.0, 0.55, 0.3)).normalized()
for i in range(frames):
    angle = 2 * math.pi * i / frames
    die.rotation_euler = Quaternion(axis, angle).to_euler()
    die.location = (0, 0, 0.08 * math.sin(2 * angle))  # a little bounce
    render("dice_roll_%02d" % i)
die.location = (0, 0, 0)

show_only(ludo)
aim(cam, (0, 0, 0.5), 32, 1.62)
render("ludo_token")
outline("ludo_token")

show_only(snake)
aim(cam, (0, 0, 0.42), 32, 1.45)
render("snake_token")
outline("snake_token")
c.log("dice and tokens done")
