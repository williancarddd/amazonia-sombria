"""Seal stone (prop_seal_stones) from the "Dartmoor Standing Stone Menhir" scan by artfletch, CC BY 4.0.

https://sketchfab.com/3d-models/dartmoor-standing-stone-menhir-ff0e907b2b3045e78f97cbd100d77e66
(direct .glb: https://zenodo.org/records/10273952; sha256 4093a427cf7f421761eef23dd2951194e9c347b883cd9bb5903b7c3ed9b32e90)

The download is a 2.2 M triangle diorama (the stone plus a 12 x 12 m block of ground and water). This keeps only the
standing stone, reduces it to a game budget and writes Content/Structures/seal_stone.obj + .mtl + .png (metres, Y up,
origin at the centre of the base, a little of the foot below y = 0 so it sits into sloping ground). The stone's shape
and the scan's own texture are otherwise unchanged. The 72 MB source is not kept in the repository.

    blender -b --factory-startup --python tools/make_seal_stone.py -- <menhir.glb> Content/Structures
"""

import sys
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

HEIGHT_M = 2.4       # above the ground; the protagonist is 1.75 m
EMBED_M = 0.12       # kept below y = 0
TARGET_TRIS = 5000
CROP_RADIUS = 1.65   # source units around the stone's axis (the stone reaches ~1.55)
FOOT_RADIUS = 1.35   # tighter near the ground, so no turf comes along
FOOT_HEIGHT = 0.5

source, out_dir = sys.argv[sys.argv.index("--") + 1:][:2]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=source)

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
for o in meshes:
    o.data.transform(o.matrix_world)
    o.parent = None
    o.matrix_world.identity()
bpy.context.view_layer.objects.active = meshes[0]
for o in meshes:
    o.select_set(True)
bpy.ops.object.join()
stone = bpy.context.view_layer.objects.active

bm = bmesh.new()
bm.from_mesh(stone.data)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)  # the download splits the mesh into 65k chunks

top = max(v.co.z for v in bm.verts)
crown = [v.co for v in bm.verts if v.co.z > top - 1.5]
axis = Vector((sum(c.x for c in crown) / len(crown), sum(c.y for c in crown) / len(crown)))


def reach(co):
    return (Vector((co.x, co.y)) - axis).length


ring = sorted(v.co.z for v in bm.verts if 1.3 < reach(v.co) < 2.0 and v.normal.z > 0.5)
ground = ring[len(ring) // 2]
print("AXIS", [round(a, 3) for a in axis], "GROUND", round(ground, 3), "TOP", round(top, 3))



def outside(face):
    c = face.calc_center_median()
    return c.z < ground - 0.1 or reach(c) > (FOOT_RADIUS if c.z < ground + FOOT_HEIGHT else CROP_RADIUS)


drop = [f for f in bm.faces if outside(f)]
bmesh.ops.delete(bm, geom=drop, context="FACES")

# Keep the biggest connected piece (the stone with whatever rocks touch its foot).
seen, pieces = set(), []
for face in bm.faces:
    if face in seen:
        continue
    stack, piece = [face], []
    seen.add(face)
    while stack:
        f = stack.pop()
        piece.append(f)
        for edge in f.edges:
            for other in edge.link_faces:
                if other not in seen:
                    seen.add(other)
                    stack.append(other)
    pieces.append(piece)
pieces.sort(key=len, reverse=True)
bmesh.ops.delete(bm, geom=[f for piece in pieces[1:] for f in piece], context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
bm.to_mesh(stone.data)
bm.free()

count = len(stone.data.polygons)
mod = stone.modifiers.new("decimate", "DECIMATE")
mod.ratio = TARGET_TRIS / count
mod.use_collapse_triangulate = True
bpy.ops.object.modifier_apply(modifier=mod.name)

mesh = stone.data
scale = HEIGHT_M / (top - ground)
mesh.transform(__import__("mathutils").Matrix.Translation((-axis.x, -axis.y, -ground)))
mesh.transform(__import__("mathutils").Matrix.Scale(scale, 4))
# The broad face turns south (Blender -Y), toward the game camera.
mesh.transform(__import__("mathutils").Matrix.Rotation(-1.5707963267948966, 4, "Z"))
for v in mesh.vertices:
    v.co.z = max(v.co.z, -EMBED_M)
mesh.update()
mesh.calc_loop_triangles()

out = Path(out_dir)
image = next(i for i in bpy.data.images if i.size[0] > 0)
image.filepath_raw = str((out / "seal_stone.png").resolve())
image.file_format = "PNG"
image.save()

# Written by hand so the file is byte-identical between runs (Blender's exporter reorders its output).
uv = mesh.uv_layers.active.data
positions, uvs, normals, faces = {}, {}, {}, []


def index(table, key):
    return table.setdefault(key, len(table) + 1)


normal_of = [n.vector for n in mesh.vertex_normals]
for tri in mesh.loop_triangles:
    corners = []
    for loop in tri.loops:
        vertex = mesh.loops[loop].vertex_index
        p, n = mesh.vertices[vertex].co, normal_of[vertex]
        corners.append((index(positions, f"{p.x:.5f} {p.z:.5f} {-p.y:.5f}"),
                        index(uvs, f"{uv[loop].uv.x:.6f} {uv[loop].uv.y:.6f}"),
                        index(normals, f"{n.x:.4f} {n.z:.4f} {-n.y:.4f}")))
    faces.append("f " + " ".join("/".join(map(str, c)) for c in corners))

lines = ["# seal_stone: tools/make_seal_stone.py, from 'Dartmoor Standing Stone Menhir' by artfletch (CC BY 4.0)",
         "mtllib seal_stone.mtl"]
lines += [f"v {k}" for k in positions] + [f"vt {k}" for k in uvs] + [f"vn {k}" for k in normals]
lines += ["usemtl seal_stone"] + faces
(out / "seal_stone.obj").write_text("\n".join(lines) + "\n", encoding="utf-8")
(out / "seal_stone.mtl").write_text("newmtl seal_stone\nKd 1 1 1\nmap_Kd seal_stone.png\n", encoding="utf-8")

xs = [v.co.x for v in mesh.vertices]; ys = [v.co.y for v in mesh.vertices]; zs = [v.co.z for v in mesh.vertices]
print("RESULT tris", len(faces), "width", round(max(xs) - min(xs), 2), "depth", round(max(ys) - min(ys), 2),
      "height", round(min(zs), 2), round(max(zs), 2))
