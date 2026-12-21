#!/usr/bin/env python3
"""Build authentic Brazilian Amazonian Palms (Açaizeiro & Buriti - nat_acai_buriti_palm).
Runs INSIDE Blender 5.0.

Botanical details:
1. acai_palm_01 - Açaizeiro (Euterpe oleracea):
   - Multi-stemmed cespitose clump (touceira) with 3 organic stipes (main + leaning + young shoot).
   - Basal stilt/breathing roots characteristic of flooded igapó/várzea swamps.
   - Gracefully arching pinnate fronds with 3D curved drooping leaflets (plumose feather-like canopy).

2. acai_palm_02 - Buriti (Mauritia flexuosa):
   - Sturdy, columnar solitary stipe with fiber markings and breathing pneumatophore roots.
   - Magnificent crown of large costapalmate (fan-like) fronds with long stout petioles.
   - Spreading 3D curved leaf blades that gently bend under gravity and sway in the wind.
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


# ---- Açaizeiro Clump (Euterpe oleracea) -------------------------------------------------------

def build_acai_clump(bm: bmesh.types.BMesh, uv, height: float, rng: random.Random):
    # Main mature stipe
    pts1 = []
    n1 = 20
    lean_dir1 = Vector((0.7, 0.4, 0.0)).normalized()
    for i in range(n1 + 1):
        t = i / n1
        z = height * t
        curve = lean_dir1 * (math.sin(t * math.pi * 0.85) * 0.55 * t)
        flare = math.exp(-z * 2.2) * 0.09
        ring_bump = math.sin(t * math.pi * 28.0) * 0.008
        r = 0.13 * (1.0 - t * 0.18) + flare + ring_bump
        pts1.append((Vector((curve.x, curve.y, z)), max(0.06, r)))
    sweep_tube(bm, uv, pts1, segments=9)
    crown1 = pts1[-1][0]

    # Secondary leaning stipe
    pts2 = []
    n2 = 16
    h2 = height * 0.70
    lean_dir2 = Vector((-0.6, 0.7, 0.0)).normalized()
    for i in range(n2 + 1):
        t = i / n2
        z = h2 * t
        curve = lean_dir2 * (0.28 + math.sin(t * math.pi * 0.7) * 0.45 * t)
        flare = math.exp(-z * 2.5) * 0.07
        ring_bump = math.sin(t * math.pi * 20.0) * 0.007
        r = 0.10 * (1.0 - t * 0.20) + flare + ring_bump
        pts2.append((Vector((curve.x, curve.y, z)), max(0.05, r)))
    sweep_tube(bm, uv, pts2, segments=8)
    crown2 = pts2[-1][0]

    # Young sucker stipe
    pts3 = []
    n3 = 10
    h3 = height * 0.38
    lean_dir3 = Vector((0.2, -0.8, 0.0)).normalized()
    for i in range(n3 + 1):
        t = i / n3
        z = h3 * t
        curve = lean_dir3 * (0.25 + t * 0.35)
        r = 0.07 * (1.0 - t * 0.22)
        pts3.append((Vector((curve.x, curve.y, z)), max(0.04, r)))
    sweep_tube(bm, uv, pts3, segments=7)
    crown3 = pts3[-1][0]

    # Adventitious breathing roots at base
    for i in range(12):
        ang = (i / 12.0) * math.tau + rng.uniform(-0.15, 0.15)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        rpts = [
            (rad * 0.18 + UP * rng.uniform(0.15, 0.45), 0.025),
            (rad * rng.uniform(0.35, 0.65), 0.015),
            (rad * rng.uniform(0.55, 0.85) - UP * 0.05, 0.010)
        ]
        sweep_tube(bm, uv, rpts, segments=5)

    return crown1, crown2, crown3


def build_acai_fronds(bm: bmesh.types.BMesh, uv, crown1: Vector, crown2: Vector, crown3: Vector, rng: random.Random):
    leaf_count = 0

    def frond(origin: Vector, heading: float, length: float, arch_factor: float, droop_factor: float):
        nonlocal leaf_count
        dir_xy = Vector((math.cos(heading), math.sin(heading), 0.0))
        steps = 10
        rachis_pts = []
        for s in range(steps + 1):
            t = s / steps
            z_arch = math.sin(t * math.pi * 0.8) * (length * arch_factor) - (t * t * t) * (length * droop_factor)
            xy = origin + dir_xy * (length * t)
            rachis_pts.append(Vector((xy.x, xy.y, origin.z + z_arch)))

        for s in range(1, len(rachis_pts) - 1):
            t = s / len(rachis_pts)
            p0 = rachis_pts[s]
            tangent = (rachis_pts[s + 1] - rachis_pts[s - 1]).normalized()
            side = tangent.cross(UP).normalized()
            leaf_len = rng.uniform(0.85, 1.35) * math.sin(t * math.pi * 0.9)
            leaf_w = leaf_len * 0.12

            for side_sign in (-1.0, 1.0):
                leaf_count += 1
                droop_vec = (side * (0.60 * side_sign) + tangent * 0.30 - UP * rng.uniform(0.65, 0.95)).normalized()
                cross = droop_vec.cross(tangent).normalized()

                p_mid = p0 + droop_vec * (leaf_len * 0.45) - UP * 0.06
                p_tip = p0 + droop_vec * leaf_len - UP * 0.16

                v0 = bm.verts.new(p0)
                v1_l = bm.verts.new(p_mid + cross * (leaf_w * 0.5))
                v1_r = bm.verts.new(p_mid - cross * (leaf_w * 0.5))
                v2 = bm.verts.new(p_tip)

                f1 = bm.faces.new((v0, v1_l, v1_r))
                f1.loops[0][uv].uv = (0.5, 0.0)
                f1.loops[1][uv].uv = (1.0, 0.5)
                f1.loops[2][uv].uv = (0.0, 0.5)

                f2 = bm.faces.new((v1_l, v2, v1_r))
                f2.loops[0][uv].uv = (1.0, 0.5)
                f2.loops[1][uv].uv = (0.5, 1.0)
                f2.loops[2][uv].uv = (0.0, 0.5)

    for i in range(14):
        ang = (i / 14.0) * math.tau + rng.uniform(-0.12, 0.12)
        tier = i % 3
        if tier == 0:
            frond(crown1, ang, rng.uniform(3.6, 4.3), 0.38, 0.48)
        elif tier == 1:
            frond(crown1, ang, rng.uniform(3.2, 3.8), 0.30, 0.55)
        else:
            frond(crown1, ang, rng.uniform(2.6, 3.2), 0.45, 0.35)

    for i in range(10):
        ang = (i / 10.0) * math.tau + rng.uniform(-0.15, 0.15)
        frond(crown2, ang, rng.uniform(2.5, 3.2), 0.32, 0.50)

    for i in range(7):
        ang = (i / 7.0) * math.tau + rng.uniform(-0.15, 0.15)
        frond(crown3, ang, rng.uniform(1.8, 2.3), 0.28, 0.45)

    bm.normal_update()
    return bm, leaf_count


# ---- Buriti Palm (Mauritia flexuosa) ---------------------------------------------------------

def build_buriti_trunk(bm: bmesh.types.BMesh, uv, height: float, rng: random.Random):
    pts = []
    n = 20
    lean_dir = Vector((0.5, -0.6, 0.0)).normalized()
    for i in range(n + 1):
        t = i / n
        z = height * t
        offset = lean_dir * (math.sin(t * math.pi * 0.6) * 0.28 * t)
        flare = math.exp(-z * 1.8) * 0.18
        ring_bump = math.sin(t * math.pi * 22.0) * 0.009
        r = 0.24 * (1.0 - t * 0.22) + flare + ring_bump
        pts.append((Vector((offset.x, offset.y, z)), max(0.09, r)))
    sweep_tube(bm, uv, pts, segments=10)

    # Pneumatophore breathing roots around base
    for i in range(16):
        ang = (i / 16.0) * math.tau + rng.uniform(-0.15, 0.15)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        pneu_pts = [
            (rad * rng.uniform(0.4, 1.2), 0.02),
            (rad * rng.uniform(0.4, 1.2) + UP * rng.uniform(0.12, 0.35), 0.015)
        ]
        sweep_tube(bm, uv, pneu_pts, segments=4)

    return pts[-1][0]


def build_buriti_fronds(bm: bmesh.types.BMesh, uv, crown: Vector, rng: random.Random):
    leaf_count = 0

    def fan_frond(origin: Vector, heading: float, pitch_deg: float, length: float):
        nonlocal leaf_count
        dir_xy = Vector((math.cos(heading), math.sin(heading), 0.0))
        pitch_rad = math.radians(pitch_deg)

        # Petiole stalk
        stalk_len = length * 0.50
        stalk_end = origin + (dir_xy * math.cos(pitch_rad) + UP * math.sin(pitch_rad)) * stalk_len
        fan_center = stalk_end
        fan_heading = dir_xy
        fan_side = dir_xy.cross(UP).normalized()
        fan_up = fan_side.cross(fan_heading).normalized()

        seg_count = rng.randint(14, 18)
        fan_spread_rad = math.radians(135.0)
        for s in range(seg_count):
            leaf_count += 1
            t = (s / (seg_count - 1)) - 0.5
            ang = t * fan_spread_rad
            # 3D curve on fan blade segment
            seg_dir = (fan_heading * math.cos(ang) + fan_side * math.sin(ang) - UP * (abs(t) * 0.38 + 0.18)).normalized()
            seg_len = length * 0.65 * (1.0 - abs(t) * 0.28)
            seg_w = seg_len * 0.14

            mid_pos = fan_center + seg_dir * (seg_len * 0.5) - UP * 0.08
            tip_pos = fan_center + seg_dir * seg_len - UP * 0.22
            s_cross = seg_dir.cross(fan_up).normalized()

            v0 = bm.verts.new(fan_center)
            v1_l = bm.verts.new(mid_pos + s_cross * (seg_w * 0.5))
            v1_r = bm.verts.new(mid_pos - s_cross * (seg_w * 0.5))
            v2 = bm.verts.new(tip_pos)

            f1 = bm.faces.new((v0, v1_l, v1_r))
            f1.loops[0][uv].uv = (0.5, 0.0)
            f1.loops[1][uv].uv = (1.0, 0.5)
            f1.loops[2][uv].uv = (0.0, 0.5)

            f2 = bm.faces.new((v1_l, v2, v1_r))
            f2.loops[0][uv].uv = (1.0, 0.5)
            f2.loops[1][uv].uv = (0.5, 1.0)
            f2.loops[2][uv].uv = (0.0, 0.5)

    total_fans = 18
    for i in range(total_fans):
        heading = (i / total_fans) * math.tau + rng.uniform(-0.12, 0.12)
        tier = i % 3
        if tier == 0:
            pitch = rng.uniform(48.0, 68.0)
            flen = rng.uniform(3.5, 4.2)
        elif tier == 1:
            pitch = rng.uniform(18.0, 38.0)
            flen = rng.uniform(3.8, 4.5)
        else:
            pitch = rng.uniform(-10.0, 12.0)
            flen = rng.uniform(3.2, 3.8)
        fan_frond(crown, heading, pitch, flen)

    bm.normal_update()
    return bm, leaf_count


# ---- Textures --------------------------------------------------------------------------------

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


def write_palm_bark(path: str, rng: random.Random):
    def px(u, v):
        ring_phase = math.sin(v * math.tau * 14.0)
        ring_shadow = max(0.0, ring_phase) * 0.18
        fiber = math.sin(u * math.tau * 24.0) * 0.08
        n = rng.uniform(0.95, 1.05)
        if v > 0.88:
            k = (0.75 + ring_shadow * 0.5) * n
            return (0.12 * k, 0.32 * k, 0.08 * k, 1.0)
        else:
            val = (0.75 - ring_shadow + fiber) * n
            return (0.28 * val, 0.24 * val, 0.20 * val, 1.0)
    write_image(path, 128, 256, px)


def write_palm_leaf(path: str, rng: random.Random):
    def px(u, v):
        d = abs(u - 0.5) * 2.0
        base_r = 0.06 + 0.14 * v
        base_g = 0.28 + 0.22 * v
        base_b = 0.03 + 0.04 * v
        midrib = math.exp(-((d * 12.0) ** 2)) * 0.35
        groove = 1.0 - 0.22 * d * d
        n = rng.uniform(0.97, 1.03)
        r = min(1.0, (base_r + midrib * 0.32) * groove * n)
        g = min(1.0, (base_g + midrib * 0.28) * groove * n)
        b = min(1.0, (base_b + midrib * 0.06) * groove * n)
        return (r, g, b, 1.0)
    write_image(path, 64, 128, px)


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


def build_variant_acai(out_dir: str):
    name = "acai_palm_01"
    target_height = 7.8
    seed = 441

    reset_scene()
    bark_tex = "acai_palm_bark.png"
    leaf_tex = "acai_palm_leaf_cutout.png"

    bark_bm = bmesh.new()
    bark_uv = bark_bm.loops.layers.uv.new("UVMap")
    rng = random.Random(seed)
    c1, c2, c3 = build_acai_clump(bark_bm, bark_uv, target_height, rng)
    bark_bm.normal_update()

    leaf_bm = bmesh.new()
    leaf_uv = leaf_bm.loops.layers.uv.new("UVMap")
    _, leaf_count = build_acai_fronds(leaf_bm, leaf_uv, c1, c2, c3, random.Random(seed + 1))

    bark = to_object(bark_bm, f"{name}_trunk", "PalmTrunk", bark_tex)
    leaf = to_object(leaf_bm, f"{name}_fronds", "PalmLeaf_cutout", leaf_tex)
    scale = normalise([bark, leaf], target_height)

    write_palm_bark(os.path.join(out_dir, bark_tex), random.Random(seed + 2))
    write_palm_leaf(os.path.join(out_dir, leaf_tex), random.Random(seed + 3))

    bpy.ops.object.select_all(action="DESELECT")
    bark.select_set(True)
    leaf.select_set(True)
    bpy.context.view_layer.objects.active = bark

    obj_path = os.path.join(out_dir, f"{name}.obj")
    mtl_path = os.path.join(out_dir, f"{name}.mtl")

    bpy.ops.wm.obj_export(filepath=obj_path, export_selected_objects=True, export_materials=True,
                          export_normals=True, export_uv=True, export_triangulated_mesh=True,
                          forward_axis="NEGATIVE_Z", up_axis="Y")

    write_mtl(mtl_path, [("PalmTrunk", bark_tex), ("PalmLeaf_cutout", leaf_tex)])
    tris = sum(len(p.vertices) - 2 for p in bark.data.polygons) + \
           sum(len(p.vertices) - 2 for p in leaf.data.polygons)
    print(f"Generated {name} (Açaí Touceira): height {target_height}m, {leaf_count} leaflets, {tris} tris -> {obj_path}")


def build_variant_buriti(out_dir: str):
    name = "acai_palm_02"
    target_height = 8.5
    seed = 552

    reset_scene()
    bark_tex = "acai_palm_bark.png"
    leaf_tex = "acai_palm_leaf_cutout.png"

    bark_bm = bmesh.new()
    bark_uv = bark_bm.loops.layers.uv.new("UVMap")
    rng = random.Random(seed)
    crown = build_buriti_trunk(bark_bm, bark_uv, target_height, rng)
    bark_bm.normal_update()

    leaf_bm = bmesh.new()
    leaf_uv = leaf_bm.loops.layers.uv.new("UVMap")
    _, leaf_count = build_buriti_fronds(leaf_bm, leaf_uv, crown, random.Random(seed + 1))

    bark = to_object(bark_bm, f"{name}_trunk", "PalmTrunk", bark_tex)
    leaf = to_object(leaf_bm, f"{name}_fronds", "PalmLeaf_cutout", leaf_tex)
    scale = normalise([bark, leaf], target_height)

    bpy.ops.object.select_all(action="DESELECT")
    bark.select_set(True)
    leaf.select_set(True)
    bpy.context.view_layer.objects.active = bark

    obj_path = os.path.join(out_dir, f"{name}.obj")
    mtl_path = os.path.join(out_dir, f"{name}.mtl")

    bpy.ops.wm.obj_export(filepath=obj_path, export_selected_objects=True, export_materials=True,
                          export_normals=True, export_uv=True, export_triangulated_mesh=True,
                          forward_axis="NEGATIVE_Z", up_axis="Y")

    write_mtl(mtl_path, [("PalmTrunk", bark_tex), ("PalmLeaf_cutout", leaf_tex)])
    tris = sum(len(p.vertices) - 2 for p in bark.data.polygons) + \
           sum(len(p.vertices) - 2 for p in leaf.data.polygons)
    print(f"Generated {name} (Buriti Majestoso): height {target_height}m, {leaf_count} fan blades, {tris} tris -> {obj_path}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Content/Nature/Trees")
    ap.add_argument("--variant", default="all")
    args = ap.parse_args(argv)

    out_dir = os.path.abspath(args.out)
    os.makedirs(out_dir, exist_ok=True)

    if args.variant in ("1", "all"):
        build_variant_acai(out_dir)
    if args.variant in ("2", "all"):
        build_variant_buriti(out_dir)


if __name__ == "__main__":
    main()
