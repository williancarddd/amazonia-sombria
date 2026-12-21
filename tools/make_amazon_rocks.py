#!/usr/bin/env python3
"""Build Amazonian rock structures (nat_quarry_rocks, nat_river_stones) as OBJ + baked textures.
Runs inside Blender 4.5 LTS (headless or via MCP execute_blender_code):

    blender -b --factory-startup --python tools/make_amazon_rocks.py -- [--out Content/Nature/Rocks]

Generates in <out>/:
  - quarry_rock_01..05.{obj,mtl,png}  (large quarry / forest / waterfall rock formations, 1024 px atlas)
  - river_stone_01..03.{obj,mtl,png}  (riverbank & forest floor stones, 512 px atlas)

Units: metres, Z-up in Blender; OBJ exported Y-up, -Z forward, origin at base centre with slight
ground embed (z < 0) so rocks sit cleanly on sloped terrain. Deterministic output (fixed seeds).
"""
import argparse
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, noise


USER_OUT_DEFAULT = "Content/Nature/Rocks"


# ---- Scene & Mesh Helpers ------------------------------------------------------------------------------------

def reset_scene():
    if bpy.app.background:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    else:
        for obj in list(bpy.data.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        for coll in list(bpy.data.collections):
            bpy.data.collections.remove(coll)
        for datablock in (bpy.data.meshes, bpy.data.materials, bpy.data.images, bpy.data.lights):
            for item in list(datablock):
                if item.users == 0:
                    datablock.remove(item)
    scene = bpy.context.scene
    try:
        scene.render.engine = "CYCLES"
    except TypeError as exc:
        sys.exit(f"Cycles unavailable: {exc}")
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    return scene


def bsdf_of(mat):
    return next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def new_mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    return m


def lco_node(nt):
    a = nt.nodes.new("ShaderNodeAttribute")
    a.attribute_type = "GEOMETRY"
    a.attribute_name = "lco"
    return a.outputs["Vector"]


def ramp(nt, stops):
    r = nt.nodes.new("ShaderNodeValToRGB")
    el = r.color_ramp.elements
    el[0].position, el[0].color = stops[0]
    el[1].position, el[1].color = stops[-1]
    for p, c in stops[1:-1]:
        e = el.new(p)
        e.color = c
    return r


def finish_part(obj, me, coll, mat):
    lco = me.attributes.new("lco", "FLOAT_VECTOR", "POINT")
    for i, v in enumerate(me.vertices):
        lco.data[i].vector = v.co
    me.transform(obj.matrix_world)
    obj.matrix_world = Matrix.Identity(4)
    me.materials.append(mat)
    coll.objects.link(obj)
    return obj


def join_collection(coll, name):
    objs = list(coll.objects)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = name
    ob.data.name = name
    return ob


def unwrap(ob):
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.005, area_weight=0.0,
                             scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")


def bake_diffuse(ob, size):
    img = bpy.data.images.new("bake_diffuse", size, size, alpha=False, float_buffer=True)
    for slot in ob.material_slots:
        nt = slot.material.node_tree
        node = nt.nodes.new("ShaderNodeTexImage")
        node.image = img
        for n in nt.nodes:
            n.select = False
        node.select = True
        nt.nodes.active = node
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, margin=8, margin_type="EXTEND", use_clear=True)
    px = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    for slot in ob.material_slots:
        nt = slot.material.node_tree
        nt.nodes.remove(nt.nodes.active)
    bpy.data.images.remove(img)
    return px.reshape(size, size, 4)[..., :3]


def save_png(rgb_linear, path, size):
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.compression = 100
    img = bpy.data.images.new("atlas_out", size, size, alpha=False, float_buffer=True)
    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[..., :3] = np.clip(rgb_linear, 0.0, 1.0)
    img.pixels.foreach_set(rgba.ravel())
    img.save_render(path, scene=scene)
    bpy.data.images.remove(img)


def canonical_order(lines, name):
    remap, sorted_lists = {}, {}
    for prefix in ("vt ", "vn "):
        items = [ln for ln in lines if ln.startswith(prefix)]
        order = sorted(set(items))
        position = {item: i + 1 for i, item in enumerate(order)}
        remap[prefix] = {old + 1: position[item] for old, item in enumerate(items)}
        sorted_lists[prefix] = order
    faces = []
    for ln in lines:
        if ln.startswith("f "):
            corners = []
            for tok in ln.split()[1:]:
                p, t, n = tok.split("/")
                corners.append(f"{p}/{remap['vt '][int(t)]}/{remap['vn '][int(n)]}")
            faces.append("f " + " ".join(corners))
    header = [ln for ln in lines if ln.startswith(("mtllib ", "o "))]
    positions = [ln for ln in lines if ln.startswith("v ")]
    return (header + positions + sorted_lists["vt "] + sorted_lists["vn "]
            + [f"usemtl {name}"] + sorted(faces))


def export_model(ob, name, out_dir):
    for m in list(ob.data.materials):
        bpy.data.materials.remove(m)
    ob.data.materials.clear()
    ob.data.materials.append(bpy.data.materials.new(name))

    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(ob.data)
    bm.free()

    obj_path = os.path.join(out_dir, f"{name}.obj")
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.ops.wm.obj_export(
        filepath=obj_path,
        export_selected_objects=True,
        forward_axis="NEGATIVE_Z",
        up_axis="Y",
        export_uv=True,
        export_normals=True,
        export_materials=True,
        export_triangulated_mesh=False,
        export_colors=False,
        export_vertex_groups=False,
        apply_modifiers=True,
        path_mode="STRIP",
    )
    with open(obj_path, encoding="utf-8") as f:
        lines = [ln for ln in f.read().splitlines() if not ln.startswith("#")]
    lines = canonical_order(lines, name)
    with open(obj_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("# Generated by tools/make_amazon_rocks.py — do not edit by hand\n")
        f.write("\n".join(lines) + "\n")
    with open(os.path.join(out_dir, f"{name}.mtl"), "w", encoding="utf-8", newline="\n") as f:
        f.write(f"newmtl {name}\nKd 1.000 1.000 1.000\nmap_Kd {name}.png\n")
    return obj_path


# ---- Procedural Amazonian Materials --------------------------------------------------------------------------

def mat_amazon_basalt(name="Mat_AmazonBasalt", wet_base=0.05, moss_amount=0.55, warm_sandstone=0.0):
    """Dark humid Amazonian basalt/sandstone with moss on upward-facing surfaces and wet dark base."""
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)

    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep_n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Normal"], sep_n.inputs["Vector"])

    sep_p = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(lco, sep_p.inputs["Vector"])

    # Macro & micro rock noise
    n_macro = nt.nodes.new("ShaderNodeTexNoise")
    n_macro.inputs["Scale"].default_value = 2.4
    n_macro.inputs["Detail"].default_value = 6.0
    n_macro.inputs["Roughness"].default_value = 0.65
    nt.links.new(lco, n_macro.inputs["Vector"])

    # Stratified horizontal bands (sedimentary/basalt layers)
    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "Z"
    wave.inputs["Scale"].default_value = 2.6
    wave.inputs["Distortion"].default_value = 4.5
    wave.inputs["Detail"].default_value = 4.0
    nt.links.new(lco, wave.inputs["Vector"])

    mix_tex = nt.nodes.new("ShaderNodeMix")
    mix_tex.data_type = "FLOAT"
    mix_tex.inputs["Factor"].default_value = 0.45
    nt.links.new(n_macro.outputs["Fac"], mix_tex.inputs["A"])
    nt.links.new(wave.outputs["Fac"], mix_tex.inputs["B"])

    # Base rock palette: dark charcoal-basalt or warm dark Amazonian sandstone
    c_dark = (0.045 + 0.025 * warm_sandstone, 0.042 + 0.015 * warm_sandstone, 0.040, 1.0)
    c_mid = (0.095 + 0.055 * warm_sandstone, 0.088 + 0.032 * warm_sandstone, 0.080 + 0.008 * warm_sandstone, 1.0)
    c_hi = (0.155 + 0.065 * warm_sandstone, 0.145 + 0.040 * warm_sandstone, 0.130 + 0.010 * warm_sandstone, 1.0)
    rock_ramp = ramp(nt, [(0.25, c_dark), (0.55, c_mid), (0.85, c_hi)])
    nt.links.new(mix_tex.outputs["Result"], rock_ramp.inputs["Fac"])

    # Moss mask from normal.z + noise
    n_moss = nt.nodes.new("ShaderNodeTexNoise")
    n_moss.inputs["Scale"].default_value = 4.5
    n_moss.inputs["Detail"].default_value = 5.0
    nt.links.new(lco, n_moss.inputs["Vector"])

    moss_score = nt.nodes.new("ShaderNodeMath")
    moss_score.operation = "ADD"
    nt.links.new(sep_n.outputs["Z"], moss_score.inputs[0])

    moss_noise_scale = nt.nodes.new("ShaderNodeMath")
    moss_noise_scale.operation = "MULTIPLY_ADD"
    moss_noise_scale.inputs[1].default_value = 0.55
    moss_noise_scale.inputs[2].default_value = -0.35 + (moss_amount - 0.5) * 0.4
    nt.links.new(n_moss.outputs["Fac"], moss_noise_scale.inputs[0])
    nt.links.new(moss_noise_scale.outputs["Value"], moss_score.inputs[1])

    moss_mask = ramp(nt, [(0.62, (0, 0, 0, 1)), (0.82, (1, 1, 1, 1))])
    nt.links.new(moss_score.outputs["Value"], moss_mask.inputs["Fac"])

    moss_col = ramp(nt, [
        (0.25, (0.035, 0.068, 0.025, 1.0)),
        (0.60, (0.062, 0.115, 0.038, 1.0)),
        (0.88, (0.105, 0.155, 0.048, 1.0)),
    ])
    nt.links.new(n_moss.outputs["Fac"], moss_col.inputs["Fac"])

    mix_moss = nt.nodes.new("ShaderNodeMix")
    mix_moss.data_type = "RGBA"
    nt.links.new(moss_mask.outputs["Color"], mix_moss.inputs["Factor"])
    nt.links.new(rock_ramp.outputs["Color"], mix_moss.inputs["A"])
    nt.links.new(moss_col.outputs["Color"], mix_moss.inputs["B"])

    # Wet darkening near ground (z < 0.35)
    wet_mask = ramp(nt, [(wet_base - 0.1, (0.45, 0.45, 0.45, 1)), (wet_base + 0.35, (1.0, 1.0, 1.0, 1))])
    nt.links.new(sep_p.outputs["Z"], wet_mask.inputs["Fac"])

    mul_wet = nt.nodes.new("ShaderNodeMix")
    mul_wet.data_type = "RGBA"
    mul_wet.blend_type = "MULTIPLY"
    mul_wet.inputs["Factor"].default_value = 1.0
    nt.links.new(mix_moss.outputs["Result"], mul_wet.inputs["A"])
    nt.links.new(wet_mask.outputs["Color"], mul_wet.inputs["B"])

    nt.links.new(mul_wet.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.85
    return m


def mat_strangler_root(name="Mat_StranglerRoot"):
    """Dark damp reddish-brown strangler-fig root bark with subtle moss."""
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)

    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 6.0
    n.inputs["Detail"].default_value = 6.0
    nt.links.new(lco, n.inputs["Vector"])

    r = ramp(nt, [
        (0.25, (0.045, 0.030, 0.020, 1.0)),
        (0.55, (0.095, 0.065, 0.042, 1.0)),
        (0.82, (0.135, 0.098, 0.062, 1.0)),
    ])
    nt.links.new(n.outputs["Fac"], r.inputs["Fac"])
    nt.links.new(r.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.88
    return m


# ---- Geometry Builders ---------------------------------------------------------------------------------------

def make_faceted_rock_bmesh(seed, rx, ry, rz, subdiv=2, strata_strength=0.18, noise_amp=0.22, flat_top=0.0):
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    off = Vector((rng.uniform(-50, 50), rng.uniform(-50, 50), rng.uniform(-50, 50)))

    for v in bm.verts:
        p = v.co.copy()
        n1 = noise.noise(p * 1.45 + off)
        n2 = noise.noise(p * 3.10 + off * 1.7)
        strata = math.sin(p.z * 6.5 + n1 * 1.8) * strata_strength
        disp = 1.0 + n1 * noise_amp + n2 * (noise_amp * 0.4) + strata
        v.co.x *= rx * disp
        v.co.y *= ry * disp
        v.co.z *= rz * disp
        if flat_top > 0.0 and v.co.z > rz * flat_top:
            v.co.z = rz * flat_top + (v.co.z - rz * flat_top) * 0.25

    for f in bm.faces:
        f.smooth = False
    return bm


def add_rock_part(coll, mat, name, bm, location=(0, 0, 0), rotation=(0, 0, 0), scale=(1, 1, 1)):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    ob.matrix_world = (
        Matrix.Translation(location)
        @ Matrix.Rotation(rotation[2], 4, "Z")
        @ Matrix.Rotation(rotation[1], 4, "Y")
        @ Matrix.Rotation(rotation[0], 4, "X")
        @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1.0))
    )
    return finish_part(ob, me, coll, mat)


def ground_and_embed(ob, embed=0.12):
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    min_z = min(v.z for v in bb)
    cx = 0.5 * (min(v.x for v in bb) + max(v.x for v in bb))
    cy = 0.5 * (min(v.y for v in bb) + max(v.y for v in bb))
    shift = Matrix.Translation((-cx, -cy, -min_z - embed))
    ob.data.transform(shift)
    ob.data.update()


def add_root_tube(coll, mat, name, pts, r_start, r_end, sides=7):
    bm = bmesh.new()
    rings = []
    n_pts = len(pts)
    for idx, p in enumerate(pts):
        t = idx / max(1, n_pts - 1)
        r = r_start * (1.0 - t) + r_end * t
        if idx == 0:
            tangent = (pts[1] - pts[0]).normalized()
        elif idx == n_pts - 1:
            tangent = (pts[-1] - pts[-2]).normalized()
        else:
            tangent = (pts[idx + 1] - pts[idx - 1]).normalized()
        up = Vector((0, 0, 1)) if abs(tangent.z) < 0.9 else Vector((1, 0, 0))
        side_a = tangent.cross(up).normalized()
        side_b = tangent.cross(side_a).normalized()
        ring = []
        for s in range(sides):
            ang = 2.0 * math.pi * s / sides
            v_pos = p + (side_a * math.cos(ang) + side_b * math.sin(ang)) * r
            ring.append(bm.verts.new(v_pos))
        rings.append(ring)

    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        for s in range(sides):
            sn = (s + 1) % sides
            bm.faces.new((r0[s], r0[sn], r1[sn], r1[s]))
    bm.faces.new(rings[0][::-1])
    bm.faces.new(rings[-1])
    for f in bm.faces:
        f.smooth = True

    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    return finish_part(ob, me, coll, mat)


# ---- Model Builders ------------------------------------------------------------------------------------------

def build_quarry_rock_01(coll):
    """Stratified basalt waterfall monolith/pillar (~1.9 x 1.8 m base, ~2.9 m tall)."""
    mat = mat_amazon_basalt("Mat_Quarry01", wet_base=0.45, moss_amount=0.58)
    parts = [
        (101, (0.95, 0.85, 0.95), (0.0, 0.0, 0.70), (0.0, 0.0, 0.2)),
        (102, (0.78, 0.72, 0.85), (0.12, -0.08, 1.55), (0.06, -0.05, 0.9)),
        (103, (0.58, 0.55, 0.72), (-0.08, 0.10, 2.30), (-0.05, 0.04, 1.8)),
        (104, (0.65, 0.50, 0.45), (-0.65, -0.45, 0.35), (0.1, 0.0, 0.4)),
        (105, (0.55, 0.45, 0.38), (0.68, 0.40, 0.30), (-0.1, 0.1, 2.1)),
    ]
    for idx, (seed, rad, loc, rot) in enumerate(parts):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.20, noise_amp=0.22)
        add_rock_part(coll, mat, f"QR01_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "quarry_rock_01")
    ground_and_embed(ob, embed=0.14)
    return ob


def build_quarry_rock_02(coll):
    """Broad stratified sandstone/basalt slab ledge (~4.8 x 5.2 m base, ~1.8 m tall)."""
    mat = mat_amazon_basalt("Mat_Quarry02", wet_base=0.25, moss_amount=0.62, warm_sandstone=0.35)
    parts = [
        (201, (2.35, 2.55, 0.65), (0.0, 0.0, 0.48), (0.02, -0.03, 0.1), 0.55),
        (202, (1.85, 1.95, 0.62), (-0.35, 0.25, 0.98), (-0.03, 0.02, 0.7), 0.50),
        (203, (1.25, 1.35, 0.55), (0.55, -0.45, 1.28), (0.04, 0.02, 1.4), 0.48),
        (204, (1.10, 0.90, 0.42), (-1.45, -1.10, 0.35), (0.10, 0.05, 2.3), 0.0),
        (205, (0.95, 1.15, 0.40), (1.55, 1.05, 0.32), (-0.08, -0.05, 0.5), 0.0),
    ]
    for idx, (seed, rad, loc, rot, ft) in enumerate(parts):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.22, noise_amp=0.18, flat_top=ft)
        add_rock_part(coll, mat, f"QR02_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "quarry_rock_02")
    ground_and_embed(ob, embed=0.15)
    return ob


def build_quarry_rock_03(coll):
    """Stepped wet quarry cascade/outcrop block (~5.5 x 5.0 m base, ~2.2 m tall)."""
    mat = mat_amazon_basalt("Mat_Quarry03", wet_base=0.55, moss_amount=0.52)
    parts = [
        (301, (2.60, 2.35, 0.72), (0.0, 0.0, 0.52), (0.0, 0.02, -0.2), 0.55),
        (302, (1.75, 1.65, 0.85), (-0.75, 0.60, 1.15), (0.03, -0.02, 0.6), 0.52),
        (303, (1.55, 1.45, 0.78), (0.85, 0.55, 1.05), (-0.02, 0.04, 1.5), 0.50),
        (304, (1.15, 1.05, 0.65), (0.05, 0.95, 1.62), (0.02, 0.01, 2.4), 0.45),
        (305, (1.10, 0.95, 0.45), (1.70, -1.20, 0.38), (0.08, -0.06, 0.9), 0.0),
        (306, (0.90, 0.85, 0.38), (-1.75, -1.05, 0.32), (-0.06, 0.08, 1.9), 0.0),
    ]
    for idx, (seed, rad, loc, rot, ft) in enumerate(parts):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.20, noise_amp=0.20, flat_top=ft)
        add_rock_part(coll, mat, f"QR03_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "quarry_rock_03")
    ground_and_embed(ob, embed=0.15)
    return ob


def build_quarry_rock_04(coll):
    """Boulder embraced by thick strangler-fig roots and moss (~3.2 x 3.0 m base, ~2.3 m tall)."""
    mat_rock = mat_amazon_basalt("Mat_Quarry04Rock", wet_base=0.35, moss_amount=0.68)
    mat_root = mat_strangler_root("Mat_Quarry04Root")

    bm_main = make_faceted_rock_bmesh(401, 1.45, 1.35, 1.25, subdiv=2, strata_strength=0.14, noise_amp=0.24)
    add_rock_part(coll, mat_rock, "QR04_Main", bm_main, location=(0.0, 0.0, 1.05))
    bm_side = make_faceted_rock_bmesh(402, 0.85, 0.78, 0.65, subdiv=2, strata_strength=0.14, noise_amp=0.22)
    add_rock_part(coll, mat_rock, "QR04_Side", bm_side, location=(1.05, -0.45, 0.50), rotation=(0.1, 0.15, 0.8))

    # Twisting strangler-fig roots wrapping tightly over the boulder
    rng = random.Random(404)
    for r_idx in range(6):
        ang0 = (2.0 * math.pi * r_idx / 6.0) + rng.uniform(-0.2, 0.2)
        pts = []
        steps = 9
        for s in range(steps):
            t = s / (steps - 1)
            ang = ang0 + t * rng.uniform(0.35, 0.65) * (1 if r_idx % 2 == 0 else -1)
            if t < 0.25:
                rad = 0.35 + t * 2.8
                z = 2.08 - t * 0.65
            elif t < 0.70:
                u = (t - 0.25) / 0.45
                rad = 1.05 + u * 0.25
                z = 1.92 - u * 1.10
            else:
                u = (t - 0.70) / 0.30
                rad = 1.30 + u * 0.45
                z = 0.82 * (1.0 - u) - 0.08 * u
            pts.append(Vector((rad * math.cos(ang), rad * math.sin(ang), z)))
        add_root_tube(coll, mat_root, f"QR04_Root_{r_idx}", pts, r_start=0.11, r_end=0.06, sides=6)

    ob = join_collection(coll, "quarry_rock_04")
    ground_and_embed(ob, embed=0.14)
    return ob


def build_quarry_rock_05(coll):
    """Clustered mossy basalt outcrop with fissures (~3.8 x 3.5 m base, ~1.9 m tall)."""
    mat = mat_amazon_basalt("Mat_Quarry05", wet_base=0.30, moss_amount=0.60, warm_sandstone=0.15)
    parts = [
        (501, (1.20, 1.05, 1.05), (-0.45, 0.25, 0.88), (0.08, -0.10, 0.4)),
        (502, (1.05, 0.95, 0.88), (0.75, -0.25, 0.72), (-0.12, 0.08, 1.3)),
        (503, (0.95, 0.88, 0.68), (-0.15, -0.85, 0.55), (0.14, 0.06, 2.2)),
        (504, (0.88, 0.95, 0.72), (0.35, 0.85, 0.60), (-0.08, -0.14, 0.9)),
        (505, (0.72, 0.65, 0.42), (-1.25, -0.35, 0.32), (0.18, 0.12, 1.7)),
    ]
    for idx, (seed, rad, loc, rot) in enumerate(parts):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.16, noise_amp=0.22)
        add_rock_part(coll, mat, f"QR05_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "quarry_rock_05")
    ground_and_embed(ob, embed=0.14)
    return ob


def build_river_stone_01(coll):
    """Cluster of smooth wet igarapé river stones with moss (~1.5 x 1.3 m, ~0.55 m tall)."""
    mat = mat_amazon_basalt("Mat_River01", wet_base=0.50, moss_amount=0.42)
    stones = [
        (601, (0.48, 0.38, 0.30), (0.0, 0.0, 0.22), (0.05, -0.06, 0.3)),
        (602, (0.36, 0.30, 0.24), (0.46, 0.22, 0.18), (-0.08, 0.10, 1.2)),
        (603, (0.34, 0.28, 0.22), (-0.44, -0.18, 0.16), (0.10, 0.04, 2.1)),
        (604, (0.26, 0.22, 0.17), (0.15, -0.42, 0.12), (-0.05, -0.08, 0.8)),
        (605, (0.24, 0.20, 0.16), (-0.25, 0.38, 0.12), (0.04, 0.06, 1.7)),
    ]
    for idx, (seed, rad, loc, rot) in enumerate(stones):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.04, noise_amp=0.14)
        for f in bm.faces:
            f.smooth = True
        add_rock_part(coll, mat, f"RS01_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "river_stone_01")
    ground_and_embed(ob, embed=0.08)
    return ob


def build_river_stone_02(coll):
    """Half-buried mossy forest boulder with smaller pebbles (~1.4 x 1.2 m, ~0.85 m tall)."""
    mat = mat_amazon_basalt("Mat_River02", wet_base=0.28, moss_amount=0.65)
    stones = [
        (701, (0.62, 0.54, 0.48), (0.0, 0.0, 0.38), (0.08, -0.04, 0.5)),
        (702, (0.30, 0.26, 0.20), (0.55, -0.25, 0.16), (-0.1, 0.08, 1.4)),
        (703, (0.22, 0.19, 0.15), (-0.48, 0.30, 0.12), (0.06, -0.1, 2.3)),
    ]
    for idx, (seed, rad, loc, rot) in enumerate(stones):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.12, noise_amp=0.20)
        add_rock_part(coll, mat, f"RS02_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "river_stone_02")
    ground_and_embed(ob, embed=0.10)
    return ob


def build_river_stone_03(coll):
    """Flat mossy stepping-slab rock with edge pebbles (~1.7 x 1.4 m, ~0.45 m tall)."""
    mat = mat_amazon_basalt("Mat_River03", wet_base=0.35, moss_amount=0.55, warm_sandstone=0.25)
    stones = [
        (801, (0.78, 0.65, 0.26), (0.0, 0.0, 0.20), (0.02, -0.02, 0.2), 0.42),
        (802, (0.26, 0.22, 0.15), (0.68, 0.35, 0.12), (0.05, 0.04, 1.1), 0.0),
        (803, (0.22, 0.18, 0.13), (-0.65, -0.32, 0.10), (-0.04, 0.06, 2.0), 0.0),
    ]
    for idx, (seed, rad, loc, rot, ft) in enumerate(stones):
        bm = make_faceted_rock_bmesh(seed, *rad, subdiv=2, strata_strength=0.10, noise_amp=0.15, flat_top=ft)
        add_rock_part(coll, mat, f"RS03_{idx}", bm, location=loc, rotation=rot)
    ob = join_collection(coll, "river_stone_03")
    ground_and_embed(ob, embed=0.08)
    return ob


MODELS = [
    ("quarry_rock_01", build_quarry_rock_01, 1024),
    ("quarry_rock_02", build_quarry_rock_02, 1024),
    ("quarry_rock_03", build_quarry_rock_03, 1024),
    ("quarry_rock_04", build_quarry_rock_04, 1024),
    ("quarry_rock_05", build_quarry_rock_05, 1024),
    ("river_stone_01", build_river_stone_01, 512),
    ("river_stone_02", build_river_stone_02, 512),
    ("river_stone_03", build_river_stone_03, 512),
]


def build_all(out_dir, showcase=False):
    os.makedirs(out_dir, exist_ok=True)
    showcase_objs = []
    if showcase:
        reset_scene()
        x_cursor = 0.0
        for name, builder, _size in MODELS:
            coll = bpy.data.collections.new(name)
            bpy.context.scene.collection.children.link(coll)
            ob = builder(coll)
            bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
            width = max(v.x for v in bb) - min(v.x for v in bb)
            ob.location = (x_cursor + width * 0.5, 0.0, 0.0)
            x_cursor += width + 1.2
            showcase_objs.append(ob)
        return showcase_objs

    for name, builder, tex_size in MODELS:
        reset_scene()
        coll = bpy.data.collections.new(name)
        bpy.context.scene.collection.children.link(coll)
        ob = builder(coll)
        unwrap(ob)
        rgb = bake_diffuse(ob, tex_size)
        png_path = os.path.join(os.path.abspath(out_dir), f"{name}.png")
        save_png(rgb, png_path, tex_size)
        obj_path = export_model(ob, name, out_dir)
        tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
        bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
        span = [max(v[i] for v in bb) - min(v[i] for v in bb) for i in range(3)]
        print(f"{name}: {len(ob.data.vertices)} verts, {tris} tris, "
              f"{span[0]:.2f} x {span[1]:.2f} m, {span[2]:.2f} m tall -> {obj_path}")
    return []


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default=USER_OUT_DEFAULT)
    ap.add_argument("--showcase", action="store_true")
    args = ap.parse_args(argv)
    build_all(args.out, showcase=args.showcase)


if __name__ == "__main__":
    main()
