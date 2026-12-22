"""
Shared helpers for Tapzy's model scripts (run headless, see build_all.ps1):

    blender -b --factory-startup -P Tools/Blender/<model>.py

Conventions
- 1 Blender unit = 1 Unity unit = 10 cm of the real object. Carrom and pool are modelled 10x their
  real size so Unity's physics (tuned for metre-sized things) stays stable; the game camera hides it.
- Y is up in Unity. Scripts model in Blender's usual Z-up and export_fbx() converts (Y up, -Z forward,
  scale and modifiers applied), so a model's top faces +Y in Unity and imports at scale 1.
- Textures are painted with numpy (Canvas) and saved as PNG next to the FBX, in Textures/.
- Every model also gets a preview PNG under Tools/Blender/previews/ for review before Unity.
"""

import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Tapzy", "Models")
PREVIEWS = os.path.join(HERE, "previews")


def log(*parts):
    print("[tapzy]", *parts, flush=True)


# ---------------------------------------------------------------- scene

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0
    return scene


def out_dir(game):
    path = os.path.join(MODELS, game)
    os.makedirs(os.path.join(path, "Textures"), exist_ok=True)
    return path


def hex_color(h, alpha=1.0):
    h = h.lstrip("#")
    srgb = [int(h[i:i + 2], 16) / 255.0 for i in (0, 2, 4)]
    return tuple(srgb) + (alpha,)


def to_linear(c):
    """sRGB (0..1) to linear, for colours typed into shader sockets."""
    def f(x):
        return x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4
    return (f(c[0]), f(c[1]), f(c[2]), c[3] if len(c) > 3 else 1.0)


# ---------------------------------------------------------------- materials

def material(name, color=(0.8, 0.8, 0.8, 1.0), roughness=0.5, metallic=0.0, coat=0.0, image=None, emission=None,
             emission_strength=0.0):
    """A Principled BSDF material. color is sRGB (hex_color). image, if given, drives Base Color."""
    m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nodes = m.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = to_linear(color)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Coat Weight"].default_value = coat
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = to_linear(emission)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    if image is not None:
        tex = nodes.new("ShaderNodeTexImage")
        tex.image = image
        tex.location = (-400, 200)
        m.node_tree.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    m.diffuse_color = color  # what the viewport and Unity's fallback show
    return m


def assign(obj, *mats):
    obj.data.materials.clear()
    for m in mats:
        obj.data.materials.append(m)
    return obj


# ---------------------------------------------------------------- textures

class Canvas:
    """
    An RGBA float image painted with numpy, in UV space: (0,0) bottom-left, (1,1) top-right.
    Shapes are anti-aliased over about one pixel.
    """

    def __init__(self, size, background=(1, 1, 1, 1), height=None):
        self.w = size
        self.h = height or size
        self.px = np.empty((self.h, self.w, 4), dtype=np.float32)
        self.px[:] = background
        ys, xs = np.mgrid[0:self.h, 0:self.w].astype(np.float32)
        self.u = (xs + 0.5) / self.w
        self.v = (ys + 0.5) / self.h
        self.aa = 1.5 / min(self.w, self.h)

    def blend(self, mask, color):
        mask = np.clip(mask, 0.0, 1.0)[..., None] * color[3]
        self.px[..., :3] = self.px[..., :3] * (1 - mask) + np.array(color[:3], dtype=np.float32) * mask
        return self

    def coverage(self, dist):
        """Signed distance (negative inside) to a soft 0..1 mask."""
        return np.clip(0.5 - dist / self.aa, 0.0, 1.0)

    def circle(self, cx, cy, r, color, width=None, sx=1.0):
        """A disc, or a ring of the given width. sx stretches x (for equirectangular maps)."""
        d = np.sqrt(((self.u - cx) / sx) ** 2 + (self.v - cy) ** 2) - r
        if width is not None:
            d = np.abs(d) - width * 0.5
        return self.blend(self.coverage(d), color)

    def line(self, x0, y0, x1, y1, width, color, sx=1.0):
        """A capsule-ended stroke. sx stretches x as in circle(); width is measured in v."""
        p = np.stack([(self.u - x0) / sx, self.v - y0], -1)
        ab = np.array([(x1 - x0) / sx, y1 - y0], dtype=np.float32)
        t = np.clip((p @ ab) / max(float(ab @ ab), 1e-9), 0.0, 1.0)
        closest = t[..., None] * ab
        d = np.linalg.norm(p - closest, axis=-1) - width * 0.5
        return self.blend(self.coverage(d), color)

    def rect(self, x0, y0, x1, y1, color):
        dx = np.maximum(x0 - self.u, self.u - x1)
        dy = np.maximum(y0 - self.v, self.v - y1)
        return self.blend(self.coverage(np.maximum(dx, dy)), color)

    def band(self, v0, v1, color):
        return self.rect(-1, v0, 2, v1, color)

    def noise(self, scale, seed=0):
        """Smooth value noise in 0..1, tiling in u."""
        rng = np.random.default_rng(seed)
        gw, gh = max(2, int(scale)), max(2, int(scale * self.h / self.w))
        grid = rng.random((gh + 1, gw + 1)).astype(np.float32)
        grid[:, -1] = grid[:, 0]
        gx = self.u * gw
        gy = self.v * gh
        x0 = np.floor(gx).astype(int) % gw
        y0 = np.clip(np.floor(gy).astype(int), 0, gh - 1)
        fx = gx - np.floor(gx)
        fy = gy - np.floor(gy)
        fx = fx * fx * (3 - 2 * fx)
        fy = fy * fy * (3 - 2 * fy)
        a = grid[y0, x0]
        b = grid[y0, x0 + 1]
        c = grid[y0 + 1, x0]
        d = grid[y0 + 1, x0 + 1]
        return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

    def tint(self, mask, color):
        return self.blend(mask, color)

    def save(self, path, name=None):
        name = name or os.path.splitext(os.path.basename(path))[0]
        img = bpy.data.images.get(name)
        if img is not None:
            bpy.data.images.remove(img)
        img = bpy.data.images.new(name, self.w, self.h, alpha=True)
        img.pixels.foreach_set(np.clip(self.px, 0, 1).ravel())
        img.filepath_raw = path
        img.file_format = "PNG"
        img.save()
        log("texture", os.path.relpath(path, ROOT))
        return img


def wood(canvas, light, dark, stretch=40.0, seed=1, vertical=False):
    """Wood grain: long streaks plus a few rings, between two sRGB colours."""
    u, v = (canvas.v, canvas.u) if vertical else (canvas.u, canvas.v)
    n = canvas.noise(6, seed)
    streak = 0.5 + 0.5 * np.sin((v * stretch + n * 6.0) * math.pi)
    grain = np.clip(streak ** 3 * 0.8 + canvas.noise(60, seed + 1) * 0.2, 0, 1)
    lo = np.array(light[:3], dtype=np.float32)
    hi = np.array(dark[:3], dtype=np.float32)
    canvas.px[..., :3] = lo * (1 - grain[..., None]) + hi * grain[..., None]
    return canvas


# ---------------------------------------------------------------- meshes

def link(obj):
    bpy.context.scene.collection.objects.link(obj)
    return obj


def from_bmesh(name, bm):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    return link(bpy.data.objects.new(name, me))


def smooth(obj, angle_deg=35.0):
    """Smooth shading with sharp edges above the angle (Blender 4.1+ has no auto smooth)."""
    me = obj.data
    me.shade_smooth()
    if hasattr(me, "set_sharp_from_angle"):
        me.set_sharp_from_angle(angle=math.radians(angle_deg))
    return obj


def bevel(obj, width, segments=3, angle_deg=40.0):
    mod = obj.modifiers.new("Bevel", "BEVEL")
    mod.width = width
    mod.segments = segments
    mod.limit_method = "ANGLE"
    mod.angle_limit = math.radians(angle_deg)
    mod.harden_normals = False
    return mod


def apply_modifiers(obj):
    bpy.context.view_layer.objects.active = obj
    for m in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)
    return obj


# where a cylinder's caps sit in its texture: a disc centred at (0.5, 0.55) with radius 0.42, clear of
# the side strip along the bottom (v < 0.1). Paint cap designs with CapCanvas-style coordinates.
CAP_CENTRE = (0.5, 0.55)
CAP_RADIUS = 0.42


def cylinder(name, radius, depth, segments=48, z=0.0):
    """
    A cylinder standing on z (bottom at z). Both caps map onto the disc CAP_CENTRE / CAP_RADIUS of the
    texture; the sides map onto the strip v = 0..0.1 along its bottom.
    """
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments, radius1=radius, radius2=radius, depth=depth)
    bmesh.ops.translate(bm, vec=Vector((0, 0, z + depth * 0.5)), verts=bm.verts)
    uv = bm.loops.layers.uv.new("UVMap")
    for f in bm.faces:
        for loop in f.loops:
            co = loop.vert.co
            if abs(f.normal.z) > 0.5:
                loop[uv].uv = (CAP_CENTRE[0] + co.x / radius * CAP_RADIUS, CAP_CENTRE[1] + co.y / radius * CAP_RADIUS)
            else:
                a = (math.atan2(co.y, co.x) / (2 * math.pi)) % 1.0
                loop[uv].uv = (a, (co.z - z) / depth * 0.1)  # sides use a thin strip at the bottom of the map
    return from_bmesh(name, bm)


def lathe(name, profile, segments=48, caps=(True, True), inside=False):
    """
    Spins a profile [(radius, z), ...] (bottom to top) around Z. UVs: u around, v along the profile
    by length, so a texture's rows run along the object (stripes, wraps). caps=(bottom, top) closes
    an end that does not meet the axis; inside=True turns the faces inward (cups, pockets).
    """
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    lengths = [0.0]
    for i in range(1, len(profile)):
        lengths.append(lengths[-1] + math.dist(profile[i - 1], profile[i]))
    total = lengths[-1] or 1.0
    rings = []
    for (r, z) in profile:
        ring = []
        for s in range(segments):
            a = 2 * math.pi * s / segments
            ring.append(bm.verts.new((r * math.cos(a), r * math.sin(a), z)))
        rings.append(ring)
    for i in range(len(rings) - 1):
        for s in range(segments):
            s2 = (s + 1) % segments
            f = bm.faces.new((rings[i][s], rings[i][s2], rings[i + 1][s2], rings[i + 1][s]))
            us = (s / segments, (s + 1) / segments)
            vs = (lengths[i] / total, lengths[i + 1] / total)
            for loop, (uu, vv) in zip(f.loops, ((us[0], vs[0]), (us[1], vs[0]), (us[1], vs[1]), (us[0], vs[1]))):
                loop[uv].uv = (uu, vv)
    # caps where the profile does not close on the axis
    for idx, flip, wanted in ((0, True, caps[0]), (len(rings) - 1, False, caps[1])):
        if wanted and profile[idx][0] > 1e-5:
            verts = rings[idx][::-1] if flip else rings[idx]
            f = bm.faces.new(verts)
            for loop in f.loops:
                loop[uv].uv = (0.5, lengths[idx] / total)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if inside:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return from_bmesh(name, bm)


def uv_sphere(name, radius, segments=48, rings=24):
    """A UV sphere whose UVs are an equirectangular map: u around the equator from +X, v from bottom pole to top."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")
    grid = []
    for j in range(rings + 1):
        theta = math.pi * j / rings  # 0 at the bottom pole
        row = []
        for i in range(segments + 1):
            phi = 2 * math.pi * i / segments
            x = radius * math.sin(theta) * math.cos(phi)
            y = radius * math.sin(theta) * math.sin(phi)
            z = -radius * math.cos(theta)
            row.append(bm.verts.new((x, y, z)))
        grid.append(row)
    for j in range(rings):
        for i in range(segments):
            quad = (grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i])
            f = bm.faces.new(quad)
            for loop, (ii, jj) in zip(f.loops, ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))):
                loop[uv].uv = (ii / segments, jj / rings)
    # the seam and the poles keep separate vertices for their UVs but must shade as one surface
    return from_bmesh(name, bm)


def rounded_box(name, sx, sy, sz, radius, segments=4):
    """A box centred on the origin with rounded vertical edges and a small top bevel."""
    bpy.ops.mesh.primitive_cube_add(size=1)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = (sx, sy, sz)
    bpy.ops.object.transform_apply(scale=True)
    bevel(obj, radius, segments, 30)
    apply_modifiers(obj)
    return obj


def box_uv_project(obj, size=1.0):
    """Planar top-down UVs (x, y) / size, good for boards and table beds."""
    me = obj.data
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    uv = me.uv_layers.active.data
    for poly in me.polygons:
        for li in poly.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            uv[li].uv = (0.5 + co.x / size, 0.5 + co.y / size)
    return obj


def boolean_cut(target, cutter, apply=True):
    mod = target.modifiers.new("Cut", "BOOLEAN")
    mod.operation = "DIFFERENCE"
    mod.object = cutter
    mod.solver = "EXACT"
    if apply:
        apply_modifiers(target)
        bpy.data.objects.remove(cutter, do_unlink=True)
    return target


def join(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name
    return obj


def place(obj, x=0.0, y=0.0, z=0.0):
    obj.location = (x, y, z)
    return obj


def freeze(obj):
    """Applies location/rotation/scale so the exported mesh carries no transform."""
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return obj


# ---------------------------------------------------------------- export

def export_fbx(objs, path):
    """
    Exports exactly these objects for Unity: Y up, -Z forward, scale and modifiers applied, so a model
    imports at scale 1 with no rotation on its root. Texture paths are written relative to the FBX.
    """
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"MESH", "EMPTY"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=True,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        use_tspace=True,
        use_triangles=True,  # Unity discards n-gons it finds self-intersecting (boolean cuts make those)
        add_leaf_bones=False,
        bake_anim=False,
        path_mode="RELATIVE",
        embed_textures=False,
    )
    log("fbx", os.path.relpath(path, ROOT), "(" + ", ".join(o.name for o in objs) + ")")


# ---------------------------------------------------------------- preview

def _bounds(objs):
    bpy.context.view_layer.update()  # matrix_world is stale right after objects move
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))
    return lo, hi


def preview(objs, name, size=768, elevation=35.0, azimuth=-35.0, background="2A1F5C", margin=1.15):
    """Renders the objects from a three-quarter view to Tools/Blender/previews/<name>.png."""
    if os.environ.get("TAPZY_NO_PREVIEW"):  # models and textures only, much faster
        return
    scene = bpy.context.scene
    os.makedirs(os.path.dirname(os.path.join(PREVIEWS, name)) or PREVIEWS, exist_ok=True)
    lo, hi = _bounds(objs)
    centre = (lo + hi) * 0.5
    radius = max((hi - lo).length * 0.5, 1e-3)

    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 70
    cam = link(bpy.data.objects.new("PreviewCam", cam_data))
    el, az = math.radians(elevation), math.radians(azimuth)
    fov = 2 * math.atan(cam_data.sensor_width / (2 * cam_data.lens))
    dist = radius * margin / math.sin(fov / 2)
    cam.location = centre + Vector((math.cos(el) * math.sin(az), -math.cos(el) * math.cos(az), math.sin(el))) * dist
    cam.rotation_euler = (centre - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam_data.clip_end = dist * 4
    scene.camera = cam

    for (n, energy, rot) in (("Key", 4.0, (50, 10, 30)), ("Fill", 1.5, (60, -20, -120))):
        ld = bpy.data.lights.new(n, "SUN")
        ld.energy = energy
        lo_ = link(bpy.data.objects.new(n, ld))
        lo_.rotation_euler = tuple(math.radians(a) for a in rot)

    world = bpy.data.worlds.new("PreviewWorld")
    scene.world = world
    try:
        world.use_nodes = True
    except Exception:
        pass
    bg = world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = to_linear(hex_color(background))
    bg.inputs["Strength"].default_value = 0.6

    scene.render.resolution_x = size
    scene.render.resolution_y = size
    scene.render.film_transparent = False
    scene.view_settings.view_transform = "Standard"
    path = os.path.join(PREVIEWS, name + ".png")
    scene.render.filepath = path
    for engine in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT", "CYCLES"):
        try:
            scene.render.engine = engine
            if engine == "CYCLES":
                scene.cycles.samples = 32
                scene.cycles.device = "CPU"
            bpy.ops.render.render(write_still=True)
            log("preview", os.path.relpath(path, ROOT), "(" + engine + ")")
            break
        except Exception as e:  # no GPU context for EEVEE in this session: fall back to Cycles on the CPU
            log("render with", engine, "failed:", e)

    for o in (cam,):
        bpy.data.objects.remove(o, do_unlink=True)
    for n in ("Key", "Fill"):
        if n in bpy.data.objects:
            bpy.data.objects.remove(bpy.data.objects[n], do_unlink=True)
    return path


def lay_out(objs, gap=0.4):
    """Places objects side by side along X for a group preview (does not change exported files)."""
    x = 0.0
    for o in objs:
        lo, hi = _bounds([o])
        o.location.x += x - lo.x
        x += (hi.x - lo.x) + gap
    return objs


def args():
    """Arguments after '--' on the Blender command line."""
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
