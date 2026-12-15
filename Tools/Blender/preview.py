"""
Round-trip check for an exported model: imports the FBX into an empty scene, prints each mesh's
size (in Unity units, Y up after import into Blender's Z-up) and renders a preview PNG.

    blender -b --factory-startup -P Tools/Blender/preview.py -- Assets/Tapzy/Models/Carrom/carrom_board.fbx [name]
"""

import os
import sys

import bpy

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import common  # noqa: E402

a = common.args()
if not a:
    raise SystemExit("usage: preview.py -- <file.fbx> [preview name]")
path = os.path.abspath(a[0])
name = a[1] if len(a) > 1 else "import_" + os.path.splitext(os.path.basename(path))[0]

common.reset_scene()
bpy.ops.import_scene.fbx(filepath=path)
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in meshes:
    d = o.dimensions
    common.log("imported %-22s size %.3f x %.3f x %.3f  scale %s" % (o.name, d.x, d.y, d.z, tuple(round(s, 3) for s in o.scale)))
common.preview(meshes, name)
