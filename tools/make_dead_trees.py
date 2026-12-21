#!/usr/bin/env python3
"""Build the Corrupted Hollow / Dead Trees (nat_dead_hollow_tree - Árvore-Oca / Raiz-Morta).
Runs INSIDE Blender 5.0.

Usage:
    blender -b --factory-startup --python tools/make_dead_trees.py -- \
        [--out Content/Nature/Trees] [--variant 1|2|all]

Lore and visual details (GDD_HISTORIA & GDD_ASSETS):
- Twisted, hollowed out, dark decaying wood marking the proximity of the Entity (Borda dos Antigos & Cratera das Luzes).
- Splintered broken branches resembling grasping claws.
- Exposed tangled roots clinging to ash and corrupted soil.
- Zero floating geometry: fully grounded structural silhouettes.
"""
from __future__ import annotations

import argparse
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

UP = Vector((0.0, 0.0, 1.0))


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def ring_frame(direction: Vector, previous_side: Vector) -> Vector:
    d = direction.normalized()
    side = previous_side - d * previous_side.dot(d)
    if side.length < 1e-5:
        side = d.cross(UP if abs(d.dot(UP)) < 0.9 else Vector((1.0, 0.0, 0.0)))
    return side.normalized()


def sweep_tube(bm: bmesh.types.BMesh, uv_layer, points: list[tuple[Vector, float]], segments: int = 8):
    side = Vector((1.0, 0.0, 0.0))
    rings = []
    for i, (p, r) in enumerate(points):
        nxt = points[min(i + 1, len(points) - 1)][0]
        prv = points[max(i - 1, 0)][0]
        d = nxt - prv
        if d.length < 1e-6:
            d = Vector((0.0, 0.0, 1.0))
        side = ring_frame(d, side)
        other = d.normalized().cross(side)
        ring = []
        for s in range(segments):
            ang = (s / segments) * math.tau
            radial = side * math.cos(ang) + other * math.sin(ang)
            v = bm.verts.new(p + radial * r)
            ring.append(v)
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0 = rings[i]
        r1 = rings[i + 1]
        v0 = i / (len(rings) - 1)
        v1 = (i + 1) / (len(rings) - 1)
        for s in range(segments):
            s_next = (s + 1) % segments
            u0 = s / segments
            u1 = (s + 1) / segments
            f = bm.faces.new((r0[s], r1[s], r1[s_next], r0[s_next]))
            for loop, (u, v) in zip(f.loops, [(u0, v0), (u0, v1), (u1, v1), (u1, v0)]):
                loop[uv_layer].uv = (u, v)

    bottom_cap = bm.faces.new(list(reversed(rings[0])))
    for loop in bottom_cap.loops:
        loop[uv_layer].uv = (0.5, 0.0)
    top_cap = bm.faces.new(rings[-1])
    for loop in top_cap.loops:
        loop[uv_layer].uv = (0.5, 1.0)


# ---- Variant 1: Tall Hollow Trunk with Clawed Limbs ------------------------------------------

def build_dead_tree_01(bm: bmesh.types.BMesh, uv, height: float, rng: random.Random):
    """Twisted hollow trunk with splintered crown and reaching dead limbs."""
    # Main trunk
    n = 16
    trunk_pts = []
    lean_angle = rng.uniform(0.0, math.tau)
    lean_dir = Vector((math.cos(lean_angle), math.sin(lean_angle), 0.0))

    for i in range(n + 1):
        t = i / n
        z = height * 0.75 * t
        # Organic gnarled bend
        bend = lean_dir * (math.sin(t * math.pi * 0.8) * 0.55 * t)
        flare = math.exp(-z * 1.8) * 0.45
        r = 0.50 * (1.0 - t * 0.35) + flare
        trunk_pts.append((Vector((bend.x, bend.y, z)), r))

    sweep_tube(bm, uv, trunk_pts, segments=9)
    fork_pos = trunk_pts[-1][0]
    fork_r = trunk_pts[-1][1]

    # Stilted root claws clutching the corrupted earth
    for i in range(5):
        ang = (i / 5.0) * math.tau + rng.uniform(-0.2, 0.2)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        rpts = []
        for s in range(5):
            st = s / 4.0
            rpos = rad * (0.6 + st * 1.5) + UP * (math.exp(-st * 2.5) * 1.8)
            rpts.append((rpos, max(0.05, 0.22 * (1.0 - st * 0.65))))
        sweep_tube(bm, uv, rpts, segments=6)

    def grow_dead_limb(origin: Vector, direction: Vector, length: float, radius: float, depth: int):
        pts = [(origin, radius)]
        curr = Vector(origin)
        d = Vector(direction).normalized()
        steps = max(3, int(length / 0.6))
        for s in range(1, steps + 1):
            t = s / steps
            # Jagged zig-zag fractures
            deviation = Vector((rng.uniform(-0.25, 0.25), rng.uniform(-0.25, 0.25), rng.uniform(-0.15, 0.20)))
            d = (d + deviation).normalized()
            curr = curr + d * (length / steps)
            r = radius * (1.0 - t * 0.70)
            pts.append((curr, max(0.02, r)))

        sweep_tube(bm, uv, pts, segments=6 if depth == 0 else 4)

        if depth < 2:
            num_sub = rng.randint(1, 3)
            for j in range(num_sub):
                sub_t = rng.uniform(0.40, 0.85)
                idx = int(sub_t * (len(pts) - 1))
                sub_origin = pts[idx][0]
                tangent = (pts[min(idx + 1, len(pts) - 1)][0] - pts[max(0, idx - 1)][0]).normalized()
                side = tangent.cross(UP).normalized()
                side_sign = 1.0 if j % 2 == 0 else -1.0
                sub_d = (tangent * 0.50 + side * (0.75 * side_sign) + UP * rng.uniform(0.1, 0.5)).normalized()
                grow_dead_limb(sub_origin, sub_d, length * rng.uniform(0.45, 0.65), pts[idx][1] * 0.60, depth + 1)

    # 4 major dead limbs like grasping claws
    for i in range(4):
        ang = (i / 4.0) * math.tau + rng.uniform(-0.25, 0.25)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        d = (rad * rng.uniform(0.8, 1.2) + UP * rng.uniform(0.6, 1.3)).normalized()
        origin = fork_pos + rad * (fork_r * 0.6)
        grow_dead_limb(origin, d, height * 0.45 * rng.uniform(0.7, 1.0), fork_r * 0.55, 0)

    # Shattered splinter spire at top
    spire_pts = [(fork_pos, fork_r * 0.45),
                 (fork_pos + UP * 0.8 + Vector((0.08, -0.05, 0.0)), fork_r * 0.25),
                 (fork_pos + UP * 1.5 + Vector((-0.04, 0.06, 0.0)), 0.02)]
    sweep_tube(bm, uv, spire_pts, segments=5)


# ---- Variant 2: Broken Bent Trunk with Splintered Snag ---------------------------------------

def build_dead_tree_02(bm: bmesh.types.BMesh, uv, height: float, rng: random.Random):
    """Bent splintered snag with torn wood crown and tangled roots."""
    n = 14
    trunk_pts = []
    bend_angle = rng.uniform(0.0, math.tau)
    bend_dir = Vector((math.cos(bend_angle), math.sin(bend_angle), 0.0))

    # Pronounced arching lean
    for i in range(n + 1):
        t = i / n
        z = height * 0.82 * t
        bend = bend_dir * (math.pow(t, 1.4) * 1.1)
        flare = math.exp(-z * 1.5) * 0.38
        r = 0.48 * (1.0 - t * 0.40) + flare
        trunk_pts.append((Vector((bend.x, bend.y, z)), r))

    sweep_tube(bm, uv, trunk_pts, segments=8)
    tip_pos = trunk_pts[-1][0]
    tip_r = trunk_pts[-1][1]

    # Tangled roots on tension side
    for i in range(4):
        ang = bend_angle + math.pi + rng.uniform(-0.8, 0.8)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        rpts = []
        for s in range(5):
            st = s / 4.0
            rpos = rad * (0.8 + st * 1.8) + UP * (math.exp(-st * 2.2) * 1.5)
            rpts.append((rpos, max(0.04, 0.20 * (1.0 - st * 0.65))))
        sweep_tube(bm, uv, rpts, segments=5)

    # Jagged splinter spikes where trunk was sheared off
    for s in range(5):
        ang = (s / 5.0) * math.tau + rng.uniform(-0.2, 0.2)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        spike_len = rng.uniform(0.6, 1.4)
        sp_pts = [
            (tip_pos + rad * (tip_r * 0.7), tip_r * 0.30),
            (tip_pos + rad * (tip_r * 0.4) + bend_dir * 0.2 + UP * spike_len, 0.015)
        ]
        sweep_tube(bm, uv, sp_pts, segments=4)

    # 2 struggling crooked side branches
    for j in range(2):
        side_ang = bend_angle + (0.9 if j == 0 else -0.9)
        sdir = (Vector((math.cos(side_ang), math.sin(side_ang), 0.0)) * 0.8 + UP * 0.4).normalized()
        mid_origin = trunk_pts[int(len(trunk_pts) * 0.65)][0]
        bpts = [(mid_origin, tip_r * 0.45)]
        curr = Vector(mid_origin)
        for step in range(3):
            curr = curr + sdir * 0.7 + Vector((rng.uniform(-0.15, 0.15), rng.uniform(-0.15, 0.15), -0.1))
            bpts.append((curr, max(0.03, tip_r * 0.45 * (1.0 - (step + 1) / 3.0))))
        sweep_tube(bm, uv, bpts, segments=5)


# ---- Texture: Charred Corrupted Wood ---------------------------------------------------------

def write_image(path: str, width: int, height: int, pixel_fn):
    img = bpy.data.images.new(os.path.basename(path), width=width, height=height, alpha=True)
    buf = [0.0] * (width * height * 4)
    for y in range(height):
        v = y / (height - 1) if height > 1 else 0.0
        for x in range(width):
            u = x / (width - 1) if width > 1 else 0.0
            r, g, b, a = pixel_fn(u, v)
            i = (y * width + x) * 4
            buf[i:i + 4] = [r, g, b, a]
    img.pixels[:] = buf
    img.filepath_raw = path
    img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)


def write_dead_tree_bark(path: str, rng: random.Random):
    """Charred, decaying wood with ash-grey grain and faint purple corruption veins."""
    def px(u, v):
        # Splintered vertical wood grain
        grain = math.sin(u * math.tau * 18.0) * math.sin(u * math.tau * 37.0 + 0.5)
        fissure = math.sin(u * math.tau * 8.0 + v * 4.0) * 0.25
        n = rng.uniform(0.93, 1.07)
        val = max(0.12, min(0.95, (0.42 + 0.35 * grain + fissure) * n))

        # Dark weathered charcoal with purplish corruption undertone
        r = 0.15 * val + 0.02 * math.sin(v * math.tau * 2.0)
        g = 0.13 * val
        b = 0.16 * val + 0.03 * math.cos(u * math.tau * 3.0)
        return (min(1.0, r), min(1.0, g), min(1.0, b), 1.0)
    write_image(path, 128, 256, px)


def to_object(bm: bmesh.types.BMesh, name: str, material_name: str, texture_file: str):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mat = bpy.data.materials.new(material_name)
    mesh.materials.append(mat)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj["texture_file"] = texture_file
    return obj


def normalise(objects, height_m: float):
    xs, ys, zs = [], [], []
    for o in objects:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            xs.append(w.x)
            ys.append(w.y)
            zs.append(w.z)
    k = height_m / (max(zs) - min(zs))
    shift = Matrix.Translation((-(max(xs) + min(xs)) / 2, -(max(ys) + min(ys)) / 2, -min(zs)))
    for o in objects:
        o.matrix_world = (Matrix.Diagonal((k, k, k, 1.0)) @ shift) @ o.matrix_world
    return k


def write_mtl(path: str, entries: list[tuple[str, str]]):
    lines = [f"# {os.path.basename(path)[:-4]}: materials ending in _cutout are alpha-tested"]
    for material, texture in entries:
        lines += [f"newmtl {material}", "Kd 1 1 1", f"map_Kd {texture}", ""]
    with open(path, "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines))


def build_variant(var_id: int, out_dir: str):
    name = f"dead_tree_0{var_id}"
    target_height = 6.8 if var_id == 1 else 5.8
    seed = 910 + var_id

    reset_scene()
    bark_tex = f"{name}_TreeBarkUV.png"

    bark_bm = bmesh.new()
    bark_uv = bark_bm.loops.layers.uv.new("UVMap")
    rng = random.Random(seed)

    if var_id == 1:
        build_dead_tree_01(bark_bm, bark_uv, target_height, rng)
    else:
        build_dead_tree_02(bark_bm, bark_uv, target_height, rng)
    bark_bm.normal_update()

    bark = to_object(bark_bm, f"{name}_wood", "TreeBarkUV", bark_tex)
    scale = normalise([bark], target_height)

    write_dead_tree_bark(os.path.join(out_dir, bark_tex), random.Random(seed + 1))

    bpy.ops.object.select_all(action="DESELECT")
    bark.select_set(True)
    bpy.context.view_layer.objects.active = bark

    obj_path = os.path.join(out_dir, f"{name}.obj")
    mtl_path = os.path.join(out_dir, f"{name}.mtl")

    bpy.ops.wm.obj_export(filepath=obj_path, export_selected_objects=True, export_materials=True,
                          export_normals=True, export_uv=True, export_triangulated_mesh=True,
                          forward_axis="NEGATIVE_Z", up_axis="Y")

    write_mtl(mtl_path, [("TreeBarkUV", bark_tex)])
    tris = sum(len(p.vertices) - 2 for p in bark.data.polygons)
    print(f"Generated {name}: height {target_height}m, {tris} tris -> {obj_path}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Content/Nature/Trees")
    ap.add_argument("--variant", default="all")
    args = ap.parse_args(argv)

    out_dir = os.path.abspath(args.out)
    os.makedirs(out_dir, exist_ok=True)

    if args.variant == "all":
        build_variant(1, out_dir)
        build_variant(2, out_dir)
    else:
        build_variant(int(args.variant), out_dir)


if __name__ == "__main__":
    main()
