#!/usr/bin/env python3
"""Build the Samaúma (nat_kapok_tree) as OBJ + textures. Runs INSIDE Blender 5.0. (D43)

    blender -b --factory-startup --python tools/make_kapok_tree.py -- \
        [--out Content/Nature/Trees] [--name kapok_tree_01] [--seed 33] [--save-blend /tmp/x.blend]

Writes <out>/<name>.obj / .mtl / _bark.png / _leaf_cutout.png (spec §8.22, D2, D43).

The tree is the Amazonian kapok described in docs/GDD_ASSETS.json: a monumental trunk with wide
buttress roots, the visual landmark of the Clareira do Mestre.

    - a clear bole of 11 m, tapering, with a slight organic lean;
    - 8 buttress roots (sapopemas), tall against the trunk and dying out on the ground;
    - 7 primary limbs that flatten towards the horizontal into an umbrella crown, branching twice;
    - foliage as palmate sprays of 5-7 leaflets (the kapok's leaf is compound), not spheres, placed
      along the twigs, pushed off the axis for volume, plus an infill over the hub so the top-down
      camera sees continuous canopy instead of a ring.

Wind is NOT baked into the mesh: the game bends it (Client/World/WindField + vegetation_wind.mgfx, D42).

The model is exactly 20 m tall with its base at y = 0, so KAPOK_SCALE = 0.45 used by the
region maps still yields the ~9 m tree D33 calibrated, and the 7 regional maps do
not need regenerating. The foliage material ends in _cutout: ObjModelLoader then alpha-tests it and
draws it with CullNone, without which the single-sided leaflets would vanish seen from below.

Units are metres, Z up in Blender; the OBJ exporter writes Y up, -Z forward (what ObjModelLoader
expects). Output is deterministic for a given --seed.
"""
import argparse
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

NAME = "kapok_tree_01"
TARGET_HEIGHT_M = 20.0          # KAPOK_SCALE = 0.45 -> ~9 m in game (D33)
BOLE_HEIGHT_M = 11.0            # clear trunk before the first fork
UP = Vector((0.0, 0.0, 1.0))


# ---- Scene helpers ---------------------------------------------------------------------------

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = "METRIC"
    scene.unit_settings.scale_length = 1.0


def ring_frame(direction, previous_side):
    """An orthonormal side vector for a swept ring, carried along so the tube does not twist."""
    d = direction.normalized()
    side = previous_side - d * previous_side.dot(d)
    if side.length < 1e-5:
        side = d.cross(UP if abs(d.dot(UP)) < 0.9 else Vector((1.0, 0.0, 0.0)))
    return side.normalized()


def sweep_tube(bm, uv_layer, points, segments=7):
    """Sweep a ring of `segments` vertices along `points` = [(position, radius), ...]."""
    side = Vector((1.0, 0.0, 0.0))
    rings = []
    for i, (p, r) in enumerate(points):
        nxt = points[min(i + 1, len(points) - 1)][0]
        prv = points[max(i - 1, 0)][0]
        d = (nxt - prv)
        if d.length < 1e-6:
            d = Vector((0.0, 0.0, 1.0))
        side = ring_frame(d, side)
        other = d.normalized().cross(side)
        ring = []
        for k in range(segments):
            a = (k / segments) * math.tau
            ring.append(bm.verts.new(p + (side * math.cos(a) + other * math.sin(a)) * r))
        rings.append(ring)

    for i in range(len(rings) - 1):
        a, b = rings[i], rings[i + 1]
        for k in range(segments):
            k2 = (k + 1) % segments
            try:
                f = bm.faces.new((a[k], a[k2], b[k2], b[k]))
            except ValueError:
                continue
            # Bark UVs: around the trunk horizontally, up its length vertically.
            for loop, (u, v) in zip(f.loops, [(k / segments, i), ((k + 1) / segments, i),
                                              ((k + 1) / segments, i + 1), (k / segments, i + 1)]):
                loop[uv_layer].uv = (u, v * 0.25)
    return rings


# ---- Trunk, buttresses, branches -------------------------------------------------------------

def build_trunk(bm, uv_layer):
    points = []
    steps = 9
    for i in range(steps + 1):
        t = i / steps
        z = t * BOLE_HEIGHT_M
        x = math.sin(t * 2.1) * 0.22 * t
        y = math.cos(t * 1.7) * 0.18 * t
        r = 1.55 * (1.0 - t) ** 1.55 + 0.52
        points.append((Vector((x, y, z)), r))
    sweep_tube(bm, uv_layer, points, segments=10)


def build_buttresses(bm, uv_layer, rng, count=8):
    """Radial fins: tall where they meet the trunk, fading out across the ground."""
    for k in range(count):
        ang = (k / count) * math.tau + rng.uniform(-0.12, 0.12)
        d = Vector((math.cos(ang), math.sin(ang), 0.0))
        s_dir = Vector((-d.y, d.x, 0.0))
        r_in, r_out = 0.8, rng.uniform(4.3, 5.6)
        h_top = rng.uniform(5.4, 6.8)
        thick = rng.uniform(0.34, 0.50)
        curl = rng.uniform(-0.3, 0.3)

        rings, seg = [], 12
        for i in range(seg + 1):
            s = i / seg
            rad = r_in + s * (r_out - r_in)
            top = h_top * (1.0 - s) ** 1.85
            th = thick * (1.0 - 0.78 * s)
            base = d * rad + s_dir * (curl * s * s * rad * 0.4)
            lo = base + Vector((0.0, 0.0, -0.3 * (1.0 - s)))
            rings.append((
                bm.verts.new(lo - s_dir * th),
                bm.verts.new(lo + s_dir * th),
                bm.verts.new(base + s_dir * th + Vector((0.0, 0.0, top))),
                bm.verts.new(base - s_dir * th + Vector((0.0, 0.0, top))),
            ))
        for i in range(seg):
            a, b = rings[i], rings[i + 1]
            for j in range(4):
                j2 = (j + 1) % 4
                try:
                    f = bm.faces.new((a[j], a[j2], b[j2], b[j]))
                except ValueError:
                    continue
                for loop, (u, v) in zip(f.loops, [(0.0, i), (1.0, i), (1.0, i + 1), (0.0, i + 1)]):
                    loop[uv_layer].uv = (u, v * 0.25)
        try:
            f = bm.faces.new(rings[0])
            for loop in f.loops:
                loop[uv_layer].uv = (0.5, 0.5)
        except ValueError:
            pass


def flatten_towards_horizontal(d, amount):
    """Blend a direction towards the ground plane: it levels off, never droops past horizontal."""
    h = Vector((d.x, d.y, 0.0))
    if h.length < 1e-5:
        return d
    h.normalize()
    return (d * (1.0 - amount) + h * amount).normalized()


def build_branches(bm, uv_layer, rng):
    """7 primaries sweeping into an umbrella crown. Returns twig polylines for the foliage."""
    twigs = []

    def grow(origin, direction, length, r0, depth):
        points, p, d = [], origin.copy(), direction.normalized()
        seg = 7
        for i in range(seg + 1):
            t = i / seg
            points.append((p.copy(), r0 * (1.0 - t) ** 0.8 + 0.03))
            if i == seg:
                break
            d = flatten_towards_horizontal(d, 0.36 if depth == 0 else 0.26)
            d = (d + Vector((rng.uniform(-.16, .16), rng.uniform(-.16, .16),
                             rng.uniform(-.05, .10)))).normalized()
            p = p + d * (length / seg)

        sweep_tube(bm, uv_layer, points, segments=6 if depth < 2 else 4)
        twigs.append((depth, [q for q, _ in points]))
        if depth >= 2:
            return
        for _ in range(3 if depth == 0 else 2):
            base = points[rng.randint(seg // 2, seg - 1)][0]
            a = rng.uniform(0.0, math.tau)
            side = Vector((math.cos(a), math.sin(a), 0.0)) * rng.uniform(0.7, 1.1)
            nd = (d + side + Vector((0.0, 0.0, rng.uniform(0.22, 0.58)))).normalized()
            grow(base, nd, length * rng.uniform(0.52, 0.66), r0 * 0.55, depth + 1)

    top = 10.6
    for i in range(7):
        a = (i / 7) * math.tau + rng.uniform(-0.15, 0.15)
        out = Vector((math.cos(a), math.sin(a), 0.0))
        d = (out * 0.80 + Vector((0.0, 0.0, rng.uniform(1.15, 1.65)))).normalized()
        grow(Vector((out.x * 0.5, out.y * 0.5, top + rng.uniform(-1.1, 2.4))),
             d, rng.uniform(6.9, 8.1), 0.46, 0)

    # Infill inner crown limbs so the center/hub is populated by real wood branches!
    for i in range(8):
        a = (i / 8.0) * math.tau + rng.uniform(-0.22, 0.22)
        out = Vector((math.cos(a), math.sin(a), 0.0))
        d = (out * rng.uniform(0.40, 0.70) + Vector((0.0, 0.0, rng.uniform(1.2, 1.8)))).normalized()
        grow(Vector((out.x * 0.4, out.y * 0.4, top + rng.uniform(0.2, 2.2))),
             d, rng.uniform(4.8, 6.2), 0.35, 1)

    return twigs


# ---- Foliage ---------------------------------------------------------------------------------

def build_foliage(twigs, rng):
    """Palmate sprays of leaflets attached directly to twigs, with zero floating leaves."""
    bm = bmesh.new()
    uv = bm.loops.layers.uv.new("UVMap")

    def leaflet(origin, d, s, length, width):
        d = d.normalized()
        s = s.normalized()
        v0 = bm.verts.new(origin)
        arch = -0.06 * length
        mid = origin + d * (length * 0.38) + UP * arch
        v1 = bm.verts.new(mid + s * (width * 0.5))
        v2 = bm.verts.new(origin + d * length + UP * (arch * 1.5))
        v3 = bm.verts.new(mid - s * (width * 0.5))
        f = bm.faces.new((v0, v1, v2, v3))
        # v runs base -> tip, matching the leaf texture's gradient.
        for loop, c in zip(f.loops, [(0.5, 0.0), (1.0, 0.38), (0.5, 1.0), (0.0, 0.38)]):
            loop[uv].uv = c

    def spray(centre, ref, perp2):
        count = rng.randint(5, 7)
        base_ang = rng.uniform(0.0, math.tau)
        for j in range(count):
            a = base_ang + (j / count) * math.tau + rng.uniform(-0.25, 0.25)
            radial = (ref * math.cos(a) + perp2 * math.sin(a)).normalized()
            droop = rng.uniform(0.32, 0.70)
            d = (radial * (1.0 - droop * 0.45) - UP * droop).normalized()
            s = d.cross(UP + radial * 0.25)
            if s.length < 1e-4:
                s = radial
            leaflet(centre, d, s, rng.uniform(0.72, 1.25), rng.uniform(0.30, 0.46))
        return count

    # Sample along every twig; primaries only carry leaves on their outer half, so the fork
    # stays a visible limb the way it does on a real kapok.
    samples = []
    for depth, pts in twigs:
        start = 0.50 if depth == 0 else 0.15
        for i in range(len(pts) - 1):
            if i / (len(pts) - 1) < start:
                continue
            a, b = pts[i], pts[i + 1]
            seg = b - a
            n = max(1, int(seg.length / 0.16))
            for k in range(n):
                t = (k + rng.random()) / n
                samples.append((a + seg * t, seg.normalized()))

    leaflets = 0
    for p, along in samples:
        ref = along.cross(UP)
        if ref.length < 1e-4:
            ref = Vector((1.0, 0.0, 0.0))
        ref.normalize()
        perp2 = along.cross(ref).normalized()
        for _ in range(rng.randint(2, 3)):
            oa = rng.uniform(0.0, math.tau)
            # Sits right at the twig surface (0.01 to 0.05 m offset) - no leaves floating in thin air!
            centre = p + (ref * math.cos(oa) + perp2 * math.sin(oa)) * rng.uniform(0.01, 0.05)
            leaflets += spray(centre, ref, perp2)

    bm.normal_update()
    return bm, leaflets


# ---- Textures --------------------------------------------------------------------------------

def write_image(path, width, height, pixel_fn):
    """Create an image, fill it with pixel_fn(u, v) -> (r, g, b, a) in 0..1, and save it."""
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


def write_bark_texture(path, rng):
    def px(u, v):
        # Vertical streaking plus coarse blotches: pale grey-brown kapok bark.
        streak = 0.82 + 0.18 * math.sin(u * math.tau * 9.0) * math.sin(u * math.tau * 23.0 + 1.1)
        blotch = 0.90 + 0.10 * math.sin(v * math.tau * 3.0 + u * 5.0)
        n = rng.uniform(0.93, 1.07)
        k = streak * blotch * n
        return (min(1.0, 0.215 * k), min(1.0, 0.200 * k), min(1.0, 0.178 * k), 1.0)
    write_image(path, 128, 128, px)


def write_leaf_texture(path, rng):
    def px(u, v):
        # Brazilian tropical foliage (matching Atlantic/Amazon reference):
        # Emerald green base (0.07, 0.26, 0.05), fresh lime tip (0.20, 0.46, 0.06), pale yellow midrib.
        base_r = 0.07 + 0.13 * v
        base_g = 0.26 + 0.20 * v
        base_b = 0.04 + 0.03 * v
        d = abs(u - 0.5) * 2.0
        # Pale yellow-green midrib
        rib = math.exp(-((d * 8.0) ** 2)) * 0.22
        # Glossy highlights along leaf body
        edge = 1.0 - 0.15 * d * d
        n = rng.uniform(0.96, 1.04)
        r = min(1.0, (base_r + rib * 0.28) * edge * n)
        g = min(1.0, (base_g + rib * 0.25) * edge * n)
        b = min(1.0, (base_b + rib * 0.06) * edge * n)
        return (r, g, b, 1.0)
    write_image(path, 64, 128, px)


# ---- Assembly and export ---------------------------------------------------------------------

def to_object(bm, name, material_name, texture_file):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    mat = bpy.data.materials.new(material_name)
    mesh.materials.append(mat)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    obj["texture_file"] = texture_file
    return obj


def normalise(objects, height_m):
    """Scale to an exact height, centre on XY and drop the base to z = 0."""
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


def write_mtl(path, entries):
    lines = [f"# {os.path.basename(path)[:-4]}: materials ending in _cutout are alpha-tested"]
    for material, texture in entries:
        lines += [f"newmtl {material}", "Kd 1 1 1", f"map_Kd {texture}", ""]
    with open(path, "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Content/Nature/Trees")
    ap.add_argument("--name", default=NAME)
    ap.add_argument("--seed", type=int, default=33)
    ap.add_argument("--save-blend", default=None)
    args = ap.parse_args(argv)

    out_dir = os.path.abspath(args.out)
    os.makedirs(out_dir, exist_ok=True)
    bark_tex = f"{args.name}_bark.png"
    leaf_tex = f"{args.name}_leaf_cutout.png"

    reset_scene()

    # Each phase gets its own stream, so tweaking one does not reshuffle the others.
    bark_bm = bmesh.new()
    bark_uv = bark_bm.loops.layers.uv.new("UVMap")
    build_trunk(bark_bm, bark_uv)
    build_buttresses(bark_bm, bark_uv, random.Random(args.seed))
    twigs = build_branches(bark_bm, bark_uv, random.Random(args.seed + 1))
    bark_bm.normal_update()

    leaf_bm, leaflets = build_foliage(twigs, random.Random(args.seed + 2))

    bark = to_object(bark_bm, "kapok_bark", "kapok_bark", bark_tex)
    leaf = to_object(leaf_bm, "kapok_leaf", "kapok_leaf_cutout", leaf_tex)

    scale = normalise([bark, leaf], TARGET_HEIGHT_M)

    write_bark_texture(os.path.join(out_dir, bark_tex), random.Random(args.seed + 3))
    write_leaf_texture(os.path.join(out_dir, leaf_tex), random.Random(args.seed + 4))

    bpy.ops.object.select_all(action="DESELECT")
    bark.select_set(True)
    leaf.select_set(True)
    bpy.context.view_layer.objects.active = bark

    obj_path = os.path.join(out_dir, f"{args.name}.obj")
    # Materials must be exported: the usemtl lines are what split bark from foliage on load.
    bpy.ops.wm.obj_export(filepath=obj_path, export_selected_objects=True, export_materials=True,
                          export_normals=True, export_uv=True, export_triangulated_mesh=True,
                          forward_axis="NEGATIVE_Z", up_axis="Y")

    # Blender's own .mtl carries node-tree guesses and no map_Kd; overwrite it with the form
    # ObjModelLoader actually reads (one texture per material, _cutout = alpha-tested).
    write_mtl(os.path.join(out_dir, f"{args.name}.mtl"),
              [("kapok_bark", bark_tex), ("kapok_leaf_cutout", leaf_tex)])

    tris = sum(len(p.vertices) - 2 for p in bark.data.polygons) + \
           sum(len(p.vertices) - 2 for p in leaf.data.polygons)
    print(f"{args.name}: {TARGET_HEIGHT_M:.1f} m tall, scale {scale:.4f}, "
          f"{leaflets} leaflets, {tris} triangles -> {out_dir}")

    if args.save_blend:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args.save_blend))


if __name__ == "__main__":
    main()
