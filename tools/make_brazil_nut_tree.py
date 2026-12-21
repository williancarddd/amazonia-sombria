#!/usr/bin/env python3
"""Build authentic Castanheira-do-Pará (Bertholletia excelsa / nat_brazil_nut_tree).
Runs INSIDE Blender 5.0.

Botanical Architecture & References (NYBG Steere Herbarium / Lecythidaceae monograph):
1. Fuste (Trunk): Columnar, cylindrical, clear of branches for 60-70% of height.
   Deep longitudinal fissures (rhytidome). Gentle basal flutes without giant sapopemas.
2. Copa (Crown): Emergent 'cauliflower' silhouette formed by heavy ascending limbs
   terminating in distinct rounded sub-domes.
3. Folhas (Leaves): Simple, alternate, coriaceous (leathery), oblong-elliptic with:
   - Prominulous yellow-green midrib;
   - 32-40 pairs of dense parallel secondary veins;
   - Crenulate slightly wavy margin;
   - Short stout woody petiole joining the blade directly to the twig bark (zero gap).
4. Variações Anatômicas Únicas:
   - Variant 1 (01): Classic emergent giant (8.8m), symmetrical 6-lobed cauliflower dome.
   - Variant 2 (02): Phototropic leaning centenarian (9.3m), asymmetric twin-axis fork, broad spread.
   - Variant 3 (03): Younger columnar emergent (7.8m), compact ascending verticils.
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


def sweep_tube(bm: bmesh.types.BMesh, uv_layer, points: list[tuple[Vector, float]], segments: int = 9, fissured: bool = False):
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
            radius_mod = r
            if fissured:
                # Longitudinal bark fissures (fendas na casca da castanheira)
                groove = math.sin(ang * 8.0) * 0.09 + math.sin(ang * 16.0) * 0.04
                radius_mod = max(0.04, r * (1.0 + groove))
            radial = side * math.cos(ang) + other * math.sin(ang)
            v = bm.verts.new(p + radial * radius_mod)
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


# ---- 3 Unique Trunk & Crown Architectures ----------------------------------------------------

def build_architecture_01(bm: bmesh.types.BMesh, uv, target_height: float, rng: random.Random):
    """Variant 1: Symmetrical monumental giant with 6 ascending limbs in a cauliflower crown."""
    bole_h = target_height * 0.65
    n_pts = 16
    pts = []
    for i in range(n_pts + 1):
        t = i / n_pts
        z = bole_h * t
        flare = math.exp(-z * 1.8) * 0.42
        r = 0.54 * (1.0 - t * 0.28) + flare
        offset = Vector((math.sin(t * 1.4) * 0.06, math.cos(t * 1.1) * 0.05, z))
        pts.append((offset, r))

    sweep_tube(bm, uv, pts, segments=11, fissured=True)
    fork_pos = pts[-1][0]
    fork_r = pts[-1][1]

    # Basal structural flutes
    for i in range(5):
        ang = (i / 5.0) * math.tau + rng.uniform(-0.15, 0.15)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        flute_pts = []
        for s in range(5):
            st = s / 4.0
            fpos = rad * (0.65 + st * 0.90) + UP * (math.exp(-st * 2.5) * 1.3)
            flute_pts.append((fpos, max(0.05, 0.26 * (1.0 - st * 0.7))))
        sweep_tube(bm, uv, flute_pts, segments=6, fissured=True)

    twigs = []
    def grow_branch(origin, direction, length, radius, depth):
        bpts = [(origin, radius)]
        curr = Vector(origin)
        d = Vector(direction).normalized()
        steps = max(3, int(length / 0.65))
        for step in range(1, steps + 1):
            t = step / steps
            d = (d + UP * (0.11 * (1.0 - t)) + Vector((rng.uniform(-0.10, 0.10), rng.uniform(-0.10, 0.10), 0.0))).normalized()
            if t > 0.75:
                d = (d - UP * (0.14 * t)).normalized()
            curr = curr + d * (length / steps)
            r = radius * (1.0 - t * 0.62)
            bpts.append((curr, max(0.038, r)))

        sweep_tube(bm, uv, bpts, segments=7 if depth == 0 else 5, fissured=False)
        twigs.append((depth, [p[0] for p in bpts]))

        if depth < 2:
            n_sub = rng.randint(2, 3)
            for j in range(n_sub):
                st = rng.uniform(0.50, 0.90)
                idx = int(st * (len(bpts) - 1))
                sub_orig = bpts[idx][0]
                tangent = (bpts[min(idx + 1, len(bpts) - 1)][0] - bpts[max(0, idx - 1)][0]).normalized()
                side = tangent.cross(UP).normalized()
                side_sign = 1.0 if j % 2 == 0 else -1.0
                sub_d = (tangent * 0.60 + side * (0.65 * side_sign) + UP * rng.uniform(0.12, 0.40)).normalized()
                grow_branch(sub_orig, sub_d, length * rng.uniform(0.60, 0.78), bpts[idx][1] * 0.66, depth + 1)

    crown_h = target_height - bole_h
    # 6 primary ascending limbs forming cauliflower dome
    for i in range(6):
        ang = (i / 6.0) * math.tau + rng.uniform(-0.16, 0.16)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        d = (rad * rng.uniform(0.78, 0.95) + UP * rng.uniform(0.85, 1.30)).normalized()
        grow_branch(fork_pos + rad * (fork_r * 0.6), d, crown_h * rng.uniform(0.95, 1.15), fork_r * 0.58, 0)

    # 3 interior hub branches
    for i in range(3):
        ang = (i / 3.0) * math.tau + rng.uniform(-0.2, 0.2)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        d = (rad * 0.35 + UP * rng.uniform(1.2, 1.6)).normalized()
        grow_branch(fork_pos + rad * (fork_r * 0.3) + UP * 0.2, d, crown_h * rng.uniform(0.65, 0.82), fork_r * 0.50, 1)

    return twigs


def build_architecture_02(bm: bmesh.types.BMesh, uv, target_height: float, rng: random.Random):
    """Variant 2: Asymmetric phototropic centenarian leaning toward sunlight with twin-axis bifurcation."""
    bole_h = target_height * 0.58
    n_pts = 16
    pts = []
    lean_dir = Vector((0.85, 0.52, 0.0)).normalized()
    for i in range(n_pts + 1):
        t = i / n_pts
        z = bole_h * t
        flare = math.exp(-z * 1.5) * 0.48
        r = 0.58 * (1.0 - t * 0.26) + flare
        # Pronounced sweeping curve
        offset = lean_dir * (math.pow(t, 1.3) * 0.75) + Vector((0.0, 0.0, z))
        pts.append((offset, r))

    sweep_tube(bm, uv, pts, segments=11, fissured=True)
    fork_pos = pts[-1][0]
    fork_r = pts[-1][1]

    # Strong tension roots on opposite side
    opp_dir = -lean_dir
    for i in range(4):
        ang = math.atan2(opp_dir.y, opp_dir.x) + rng.uniform(-0.7, 0.7)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        rpts = []
        for s in range(5):
            st = s / 4.0
            rpos = rad * (0.7 + st * 1.2) + UP * (math.exp(-st * 2.2) * 1.5)
            rpts.append((rpos, max(0.06, 0.30 * (1.0 - st * 0.7))))
        sweep_tube(bm, uv, rpts, segments=6, fissured=True)

    twigs = []
    def grow_branch(origin, direction, length, radius, depth):
        bpts = [(origin, radius)]
        curr = Vector(origin)
        d = Vector(direction).normalized()
        steps = max(3, int(length / 0.7))
        for step in range(1, steps + 1):
            t = step / steps
            d = (d + UP * (0.09 * (1.0 - t)) + Vector((rng.uniform(-0.14, 0.14), rng.uniform(-0.14, 0.14), 0.0))).normalized()
            curr = curr + d * (length / steps)
            r = radius * (1.0 - t * 0.60)
            bpts.append((curr, max(0.038, r)))

        sweep_tube(bm, uv, bpts, segments=7 if depth == 0 else 5, fissured=False)
        twigs.append((depth, [p[0] for p in bpts]))

        if depth < 2:
            n_sub = rng.randint(2, 3)
            for j in range(n_sub):
                st = rng.uniform(0.48, 0.88)
                idx = int(st * (len(bpts) - 1))
                sub_orig = bpts[idx][0]
                tangent = (bpts[min(idx + 1, len(bpts) - 1)][0] - bpts[max(0, idx - 1)][0]).normalized()
                side = tangent.cross(UP).normalized()
                side_sign = 1.0 if j % 2 == 0 else -1.0
                sub_d = (tangent * 0.55 + side * (0.72 * side_sign) + UP * rng.uniform(0.10, 0.38)).normalized()
                grow_branch(sub_orig, sub_d, length * rng.uniform(0.62, 0.80), bpts[idx][1] * 0.66, depth + 1)

    crown_h = target_height - bole_h
    # Twin dominant axes
    d_main1 = (lean_dir * 1.1 + UP * 0.85).normalized()
    d_main2 = (-lean_dir * 0.55 + lean_dir.cross(UP) * 0.85 + UP * 1.1).normalized()
    grow_branch(fork_pos + lean_dir * (fork_r * 0.6), d_main1, crown_h * 1.25, fork_r * 0.65, 0)
    grow_branch(fork_pos - lean_dir * (fork_r * 0.4), d_main2, crown_h * 1.10, fork_r * 0.58, 0)

    # 3 spreading counter-limbs
    for i in range(3):
        ang = rng.uniform(0.0, math.tau)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        d = (rad * 0.9 + UP * rng.uniform(0.7, 1.2)).normalized()
        grow_branch(fork_pos + rad * (fork_r * 0.5), d, crown_h * rng.uniform(0.75, 0.95), fork_r * 0.48, 0)

    return twigs


def build_architecture_03(bm: bmesh.types.BMesh, uv, target_height: float, rng: random.Random):
    """Variant 3: Younger, slender columnar emergent with compact ascending verticils."""
    bole_h = target_height * 0.68
    n_pts = 14
    pts = []
    for i in range(n_pts + 1):
        t = i / n_pts
        z = bole_h * t
        flare = math.exp(-z * 2.0) * 0.32
        r = 0.44 * (1.0 - t * 0.30) + flare
        pts.append((Vector((math.sin(t * 2.0) * 0.04, math.cos(t * 1.8) * 0.03, z)), r))

    sweep_tube(bm, uv, pts, segments=10, fissured=True)
    fork_pos = pts[-1][0]
    fork_r = pts[-1][1]

    # Compact flutes
    for i in range(4):
        ang = (i / 4.0) * math.tau
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        flute_pts = [
            (rad * 0.55, 0.18),
            (rad * 0.85 + UP * 0.5, 0.10),
            (rad * 1.10, 0.04)
        ]
        sweep_tube(bm, uv, flute_pts, segments=5, fissured=True)

    twigs = []
    def grow_branch(origin, direction, length, radius, depth):
        bpts = [(origin, radius)]
        curr = Vector(origin)
        d = Vector(direction).normalized()
        steps = max(3, int(length / 0.6))
        for step in range(1, steps + 1):
            t = step / steps
            d = (d + UP * (0.14 * (1.0 - t)) + Vector((rng.uniform(-0.09, 0.09), rng.uniform(-0.09, 0.09), 0.0))).normalized()
            curr = curr + d * (length / steps)
            r = radius * (1.0 - t * 0.65)
            bpts.append((curr, max(0.035, r)))

        sweep_tube(bm, uv, bpts, segments=6 if depth == 0 else 5, fissured=False)
        twigs.append((depth, [p[0] for p in bpts]))

        if depth < 2:
            n_sub = rng.randint(2, 3)
            for j in range(n_sub):
                st = rng.uniform(0.55, 0.92)
                idx = int(st * (len(bpts) - 1))
                sub_orig = bpts[idx][0]
                tangent = (bpts[min(idx + 1, len(bpts) - 1)][0] - bpts[max(0, idx - 1)][0]).normalized()
                side = tangent.cross(UP).normalized()
                side_sign = 1.0 if j % 2 == 0 else -1.0
                sub_d = (tangent * 0.65 + side * (0.60 * side_sign) + UP * rng.uniform(0.18, 0.45)).normalized()
                grow_branch(sub_orig, sub_d, length * rng.uniform(0.55, 0.72), bpts[idx][1] * 0.65, depth + 1)

    crown_h = target_height - bole_h
    # 5 steep ascending limbs
    for i in range(5):
        ang = (i / 5.0) * math.tau + rng.uniform(-0.15, 0.15)
        rad = Vector((math.cos(ang), math.sin(ang), 0.0))
        d = (rad * 0.65 + UP * rng.uniform(1.1, 1.5)).normalized()
        grow_branch(fork_pos + rad * (fork_r * 0.55), d, crown_h * rng.uniform(0.9, 1.1), fork_r * 0.55, 0)

    return twigs


# ---- Foliage with Woody Petioles (Bertholletia excelsa) ---------------------------------------

def build_foliage(twigs: list[tuple[int, list[Vector]]], rng: random.Random):
    """Large oblong coriaceous leaves with short woody petioles connecting directly to the twig.
    Zero floating leaves: blade begins at the petiole tip firmly rooted in the wood.
    """
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    def single_leaf_with_petiole(anchor: Vector, direction: Vector, normal: Vector, length: float, width: float):
        d = direction.normalized()
        n = normal.normalized()
        s = d.cross(n).normalized()

        # Woody petiole segment (0.05m stout stalk)
        petiole_len = 0.05
        blade_origin = anchor + d * petiole_len

        # Oblong blade with gentle natural arch
        arch = -0.06 * length
        v0 = bm.verts.new(anchor)  # Rooted right in the bark!
        v_blade_start = bm.verts.new(blade_origin)
        mid = blade_origin + d * (length * 0.45) + n * arch
        v1 = bm.verts.new(mid + s * (width * 0.5))
        tip = blade_origin + d * length + n * (arch * 1.6)
        v2 = bm.verts.new(tip)
        v3 = bm.verts.new(mid - s * (width * 0.5))

        # Petiole wedge
        f_pet = bm.faces.new((v0, v1, v_blade_start))
        for loop in f_pet.loops:
            loop[uv].uv = (0.5, 0.05)

        # Leaf blade quad
        f = bm.faces.new((v_blade_start, v1, v2, v3))
        f.loops[0][uv].uv = (0.5, 0.08)
        f.loops[1][uv].uv = (1.0, 0.45)
        f.loops[2][uv].uv = (0.5, 1.0)
        f.loops[3][uv].uv = (0.0, 0.45)

    def leaf_cluster(anchor: Vector, branch_d: Vector, ref_up: Vector):
        count = rng.randint(5, 6)
        base_rot = rng.uniform(0.0, math.tau)
        side = branch_d.cross(ref_up).normalized()
        for j in range(count):
            ang = base_rot + (j / count) * math.tau + rng.uniform(-0.25, 0.25)
            radial = (ref_up * math.cos(ang) + side * math.sin(ang)).normalized()
            droop = rng.uniform(0.25, 0.55)
            leaf_dir = (branch_d * 0.55 + radial * 0.82 - UP * droop).normalized()
            leaf_normal = leaf_dir.cross(radial)
            if leaf_normal.length < 1e-4:
                leaf_normal = UP
            leaf_normal.normalize()

            leaf_len = rng.uniform(0.72, 1.05)
            leaf_w = leaf_len * rng.uniform(0.35, 0.44)  # Oblong 2.5:1 ratio
            single_leaf_with_petiole(anchor, leaf_dir, leaf_normal, leaf_len, leaf_w)
        return count

    samples = []
    for depth, pts in twigs:
        start_t = 0.55 if depth == 0 else (0.20 if depth == 1 else 0.05)
        for i in range(len(pts) - 1):
            if i / (len(pts) - 1) < start_t:
                continue
            p0, p1 = pts[i], pts[i + 1]
            seg = p1 - p0
            seg_len = seg.length
            steps = max(1, int(seg_len / 0.18))
            for k in range(steps):
                t = (k + rng.random()) / steps
                pos = p0 + seg * t
                d = seg.normalized()
                ref = d.cross(UP)
                if ref.length < 1e-4:
                    ref = Vector((1.0, 0.0, 0.0))
                samples.append((pos, d, ref.normalized()))

    total_leaves = 0
    for pos, d, ref in samples:
        perp = d.cross(ref).normalized()
        phi = rng.uniform(0.0, math.tau)
        # Exactly on the bark surface
        anchor = pos + (ref * math.cos(phi) + perp * math.sin(phi)) * rng.uniform(0.015, 0.035)
        total_leaves += leaf_cluster(anchor, d, perp)

    bm.normal_update()
    return bm, total_leaves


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


def write_bark_texture(path: str, rng: random.Random):
    """Deep longitudinal fissures in weathered charcoal-umber tones."""
    def px(u, v):
        deep_groove = math.sin(u * math.tau * 7.0) * math.sin(u * math.tau * 13.0 + 0.4)
        fine_fissure = math.sin(u * math.tau * 31.0 + v * 3.0) * 0.15
        val = 0.55 + 0.35 * deep_groove + fine_fissure
        n = rng.uniform(0.94, 1.06)
        k = max(0.18, min(1.0, val * n))
        return (0.22 * k, 0.18 * k, 0.15 * k, 1.0)
    write_image(path, 128, 256, px)


def write_leaf_texture(path: str, rng: random.Random):
    """High-detail Bertholletia excelsa leaf blade:
    - Prominulous yellow-green primary midrib;
    - 35 pairs of dense parallel secondary veins;
    - Crenulate slightly wavy margin;
    - Coriaceous glossy sheen.
    """
    def px(u, v):
        d = abs(u - 0.5) * 2.0  # 0 at midrib, 1 at margin

        # Base gradient: deep olive emerald at base to rich vibrant green
        base_r = 0.05 + 0.10 * v
        base_g = 0.22 + 0.18 * v
        base_b = 0.03 + 0.04 * v

        # Prominulous primary midrib (nervura central saliente)
        midrib = math.exp(-((d * 12.0) ** 2)) * 0.34

        # 35 pairs of dense parallel secondary veins (29-45 pairs in herbarium)
        vein_angle = v * 35.0 - d * 4.2
        vein_pattern = max(0.0, math.sin(vein_angle * math.tau)) * 0.10 * (1.0 - d * 0.25)

        # Crenulate undulating margin (borda suavemente ondulada)
        margin_wobble = math.sin(v * math.tau * 12.0) * 0.04
        edge_dist = d + margin_wobble
        edge_falloff = 1.0 - 0.18 * edge_dist * edge_dist

        # Coriaceous wax sheen
        sheen = 1.0 - 0.15 * d * d
        n = rng.uniform(0.97, 1.03)

        r = min(1.0, (base_r + midrib * 0.36 + vein_pattern * 0.06) * edge_falloff * sheen * n)
        g = min(1.0, (base_g + midrib * 0.32 + vein_pattern * 0.14) * edge_falloff * sheen * n)
        b = min(1.0, (base_b + midrib * 0.08) * edge_falloff * sheen * n)
        return (r, g, b, 1.0)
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
    reset_scene()
    name = f"brazil_nut_tree_0{var_id}"
    target_height = 8.8 if var_id == 1 else (9.3 if var_id == 2 else 7.8)
    seed = 880 + var_id

    bark_tex = "brazil_nut_tree_bark.png"
    leaf_tex = "brazil_nut_tree_leaf_cutout.png"

    bark_bm = bmesh.new()
    bark_uv = bark_bm.loops.layers.uv.new("UVMap")
    rng = random.Random(seed)

    if var_id == 1:
        twigs = build_architecture_01(bark_bm, bark_uv, target_height, rng)
    elif var_id == 2:
        twigs = build_architecture_02(bark_bm, bark_uv, target_height, rng)
    else:
        twigs = build_architecture_03(bark_bm, bark_uv, target_height, rng)
    bark_bm.normal_update()

    leaf_bm, leaf_count = build_foliage(twigs, random.Random(seed + 1))

    bark = to_object(bark_bm, f"{name}_bark", "TreeBark", bark_tex)
    leaf = to_object(leaf_bm, f"{name}_leaf", "Leaf_cutout", leaf_tex)
    scale = normalise([bark, leaf], target_height)

    bark_path = os.path.join(out_dir, bark_tex)
    leaf_path = os.path.join(out_dir, leaf_tex)
    if not os.path.exists(bark_path) or var_id == 1:
        write_bark_texture(bark_path, random.Random(seed + 2))
    if not os.path.exists(leaf_path) or var_id == 1:
        write_leaf_texture(leaf_path, random.Random(seed + 3))

    bpy.ops.object.select_all(action="DESELECT")
    bark.select_set(True)
    leaf.select_set(True)
    bpy.context.view_layer.objects.active = bark

    obj_path = os.path.join(out_dir, f"{name}.obj")
    mtl_path = os.path.join(out_dir, f"{name}.mtl")

    bpy.ops.wm.obj_export(filepath=obj_path, export_selected_objects=True, export_materials=True,
                          export_normals=True, export_uv=True, export_triangulated_mesh=True,
                          forward_axis="NEGATIVE_Z", up_axis="Y")

    write_mtl(mtl_path, [("TreeBark", bark_tex), ("Leaf_cutout", leaf_tex)])
    tris = sum(len(p.vertices) - 2 for p in bark.data.polygons) + \
           sum(len(p.vertices) - 2 for p in leaf.data.polygons)
    print(f"Generated unique {name}: height {target_height}m, {leaf_count} leaves, {tris} tris -> {obj_path}")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Content/Nature/Trees")
    ap.add_argument("--variant", default="all")
    args = ap.parse_args(argv)

    out_dir = os.path.abspath(args.out)
    os.makedirs(out_dir, exist_ok=True)

    if args.variant == "all":
        for vid in [1, 2, 3]:
            build_variant(vid, out_dir)
    else:
        build_variant(int(args.variant), out_dir)


if __name__ == "__main__":
    main()
