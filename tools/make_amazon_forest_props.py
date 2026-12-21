#!/usr/bin/env python3
"""Build Amazonian forest floor props (fallen wood, leafcutter anthills, termite mounds, igapó roots)
as OBJ + baked textures. Runs inside Blender 4.5 LTS:

    blender -b --factory-startup --python tools/make_amazon_forest_props.py -- [--out Content/Nature/Foliage]

Generates in <out>/ (512 px atlas each):
  - fallen_wood_01..04.{obj,mtl,png}    (nat_fallen_wood)
  - anthill_01..02.{obj,mtl,png}        (nat_leafcutter_anthill)
  - termite_mound_01..02.{obj,mtl,png}  (nat_termite_mound)
  - igapo_roots_01..02.{obj,mtl,png}    (nat_igapo_roots)

Units: metres, Z-up in Blender; OBJ exported Y-up, -Z forward, origin at base centre with slight
ground embed (z < 0) so props sit cleanly on sloped terrain. Deterministic output (fixed seeds).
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


USER_OUT_DEFAULT = "Content/Nature/Foliage"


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
        f.write("# Generated by tools/make_amazon_forest_props.py — do not edit by hand\n")
        f.write("\n".join(lines) + "\n")
    with open(os.path.join(out_dir, f"{name}.mtl"), "w", encoding="utf-8", newline="\n") as f:
        f.write(f"newmtl {name}\nKd 1.000 1.000 1.000\nmap_Kd {name}.png\n")
    return obj_path


def ground_and_embed(ob, embed=0.08):
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    min_z = min(v.z for v in bb)
    cx = 0.5 * (min(v.x for v in bb) + max(v.x for v in bb))
    cy = 0.5 * (min(v.y for v in bb) + max(v.y for v in bb))
    shift = Matrix.Translation((-cx, -cy, -min_z - embed))
    ob.data.transform(shift)
    ob.data.update()


# ---- Procedural Amazonian Materials --------------------------------------------------------------------------

def mat_mossy_bark(name="Mat_MossyBark", moss_strength=0.55, dry=False):
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)

    geom = nt.nodes.new("ShaderNodeNewGeometry")
    sep_n = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(geom.outputs["Normal"], sep_n.inputs["Vector"])

    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "X"
    wave.inputs["Scale"].default_value = 5.0
    wave.inputs["Distortion"].default_value = 6.0
    wave.inputs["Detail"].default_value = 4.0
    nt.links.new(lco, wave.inputs["Vector"])

    c0 = (0.042, 0.028, 0.018, 1.0) if not dry else (0.068, 0.048, 0.032, 1.0)
    c1 = (0.088, 0.058, 0.036, 1.0) if not dry else (0.125, 0.092, 0.062, 1.0)
    c2 = (0.125, 0.086, 0.055, 1.0) if not dry else (0.175, 0.135, 0.092, 1.0)
    bark_ramp = ramp(nt, [(0.2, c0), (0.55, c1), (0.85, c2)])
    nt.links.new(wave.outputs["Fac"], bark_ramp.inputs["Fac"])

    n_moss = nt.nodes.new("ShaderNodeTexNoise")
    n_moss.inputs["Scale"].default_value = 5.5
    n_moss.inputs["Detail"].default_value = 4.0
    nt.links.new(lco, n_moss.inputs["Vector"])

    add_m = nt.nodes.new("ShaderNodeMath")
    add_m.operation = "ADD"
    nt.links.new(sep_n.outputs["Z"], add_m.inputs[0])

    mul_m = nt.nodes.new("ShaderNodeMath")
    mul_m.operation = "MULTIPLY_ADD"
    mul_m.inputs[1].default_value = 0.5
    mul_m.inputs[2].default_value = -0.35 + (moss_strength - 0.5) * 0.45
    nt.links.new(n_moss.outputs["Fac"], mul_m.inputs[0])
    nt.links.new(mul_m.outputs["Value"], add_m.inputs[1])

    mask = ramp(nt, [(0.55, (0, 0, 0, 1)), (0.75, (1, 1, 1, 1))])
    nt.links.new(add_m.outputs["Value"], mask.inputs["Fac"])

    moss_col = ramp(nt, [
        (0.25, (0.032, 0.065, 0.022, 1.0)),
        (0.65, (0.068, 0.118, 0.036, 1.0)),
    ])
    nt.links.new(n_moss.outputs["Fac"], moss_col.inputs["Fac"])

    mix_col = nt.nodes.new("ShaderNodeMix")
    mix_col.data_type = "RGBA"
    nt.links.new(mask.outputs["Color"], mix_col.inputs["Factor"])
    nt.links.new(bark_ramp.outputs["Color"], mix_col.inputs["A"])
    nt.links.new(moss_col.outputs["Color"], mix_col.inputs["B"])

    nt.links.new(mix_col.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.90
    return m


def mat_shelf_fungus(name="Mat_ShelfFungus"):
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)
    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 8.0
    nt.links.new(lco, n.inputs["Vector"])
    r = ramp(nt, [(0.25, (0.18, 0.11, 0.05, 1.0)), (0.75, (0.42, 0.28, 0.14, 1.0))])
    nt.links.new(n.outputs["Fac"], r.inputs["Fac"])
    nt.links.new(r.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.80
    return m


def mat_laterite_anthill(name="Mat_LateriteAnthill"):
    """Reddish-ochre Amazonian laterite clay for sauveiro mounds."""
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)

    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 6.5
    n.inputs["Detail"].default_value = 7.0
    n.inputs["Roughness"].default_value = 0.72
    nt.links.new(lco, n.inputs["Vector"])

    r = ramp(nt, [
        (0.20, (0.145, 0.055, 0.025, 1.0)),
        (0.55, (0.245, 0.098, 0.042, 1.0)),
        (0.85, (0.330, 0.145, 0.062, 1.0)),
    ])
    nt.links.new(n.outputs["Fac"], r.inputs["Fac"])
    nt.links.new(r.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.94
    return m


def mat_cut_leaf(name="Mat_CutLeaf"):
    m = new_mat(name)
    bsdf = bsdf_of(m)
    bsdf.inputs["Base Color"].default_value = (0.065, 0.155, 0.040, 1.0)
    bsdf.inputs["Roughness"].default_value = 0.75
    return m


def mat_termite_clay(name="Mat_TermiteClay"):
    """Dark weathered ochre-brown clay with mossy base for cupinzeiro."""
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)

    sep_p = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(lco, sep_p.inputs["Vector"])

    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 7.0
    n.inputs["Detail"].default_value = 6.0
    nt.links.new(lco, n.inputs["Vector"])

    clay_ramp = ramp(nt, [
        (0.20, (0.095, 0.062, 0.036, 1.0)),
        (0.55, (0.165, 0.112, 0.065, 1.0)),
        (0.85, (0.235, 0.162, 0.095, 1.0)),
    ])
    nt.links.new(n.outputs["Fac"], clay_ramp.inputs["Fac"])

    base_moss = ramp(nt, [(0.05, (0.045, 0.075, 0.028, 1.0)), (0.32, (1.0, 1.0, 1.0, 1.0))])
    nt.links.new(sep_p.outputs["Z"], base_moss.inputs["Fac"])

    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    nt.links.new(clay_ramp.outputs["Color"], mul.inputs["A"])
    nt.links.new(base_moss.outputs["Color"], mul.inputs["B"])

    nt.links.new(mul.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.92
    return m


def mat_igapo_root(name="Mat_IgapoRoot"):
    """Wet dark algae-stained swamp root bark."""
    m = new_mat(name)
    nt = m.node_tree
    bsdf = bsdf_of(m)
    lco = lco_node(nt)

    sep_p = nt.nodes.new("ShaderNodeSeparateXYZ")
    nt.links.new(lco, sep_p.inputs["Vector"])

    n = nt.nodes.new("ShaderNodeTexNoise")
    n.inputs["Scale"].default_value = 6.0
    n.inputs["Detail"].default_value = 5.0
    nt.links.new(lco, n.inputs["Vector"])

    bark = ramp(nt, [
        (0.25, (0.048, 0.035, 0.022, 1.0)),
        (0.65, (0.105, 0.075, 0.048, 1.0)),
    ])
    nt.links.new(n.outputs["Fac"], bark.inputs["Fac"])

    algae = ramp(nt, [(0.08, (0.025, 0.048, 0.022, 1.0)), (0.45, (1.0, 1.0, 1.0, 1.0))])
    nt.links.new(sep_p.outputs["Z"], algae.inputs["Fac"])

    mul = nt.nodes.new("ShaderNodeMix")
    mul.data_type = "RGBA"
    mul.blend_type = "MULTIPLY"
    mul.inputs["Factor"].default_value = 1.0
    nt.links.new(bark.outputs["Color"], mul.inputs["A"])
    nt.links.new(algae.outputs["Color"], mul.inputs["B"])

    nt.links.new(mul.outputs["Result"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.80
    return m


# ---- Geometry Helpers ----------------------------------------------------------------------------------------

def add_tube(coll, mat, name, pts, radii, sides=8, seed=1, noise_amp=0.08, flat_shade=False):
    rng = random.Random(seed)
    off = Vector((rng.uniform(-20, 20), rng.uniform(-20, 20), rng.uniform(-20, 20)))
    bm = bmesh.new()
    rings = []
    n_pts = len(pts)
    for idx, p in enumerate(pts):
        r = radii[idx]
        if idx == 0:
            tan = (pts[1] - pts[0]).normalized()
        elif idx == n_pts - 1:
            tan = (pts[-1] - pts[-2]).normalized()
        else:
            tan = (pts[idx + 1] - pts[idx - 1]).normalized()
        up = Vector((0, 0, 1)) if abs(tan.z) < 0.9 else Vector((1, 0, 0))
        sa = tan.cross(up).normalized()
        sb = tan.cross(sa).normalized()
        ring = []
        for s in range(sides):
            ang = 2.0 * math.pi * s / sides
            dir_v = sa * math.cos(ang) + sb * math.sin(ang)
            v_pos = p + dir_v * r
            n_val = noise.noise(v_pos * 3.5 + off)
            v_pos += dir_v * (r * noise_amp * n_val)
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
        f.smooth = not flat_shade

    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    return finish_part(ob, me, coll, mat)


def add_shelf_fungi(coll, mat, prefix, positions_and_scales):
    for idx, (pos, yaw, scale) in enumerate(positions_and_scales):
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
        for v in bm.verts:
            if v.co.y < 0:
                v.co.y *= 0.15
            v.co.z *= 0.24
            v.co.x *= 1.15
        for f in bm.faces:
            f.smooth = True
        me = bpy.data.meshes.new(f"{prefix}_{idx}")
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new(f"{prefix}_{idx}", me)
        ob.matrix_world = Matrix.Translation(pos) @ Matrix.Rotation(yaw, 4, "Z") @ Matrix.Scale(scale, 4)
        finish_part(ob, me, coll, mat)


# ---- Prop Builders -------------------------------------------------------------------------------------------

def build_fallen_wood_01(coll):
    """Hollow fallen mossy log with bracket fungi (~3.2 x 0.9 m, ~0.68 m tall)."""
    mat_bark = mat_mossy_bark("Mat_FW01Bark", moss_strength=0.68)
    mat_fungi = mat_shelf_fungus("Mat_FW01Fungi")

    pts = [Vector((-1.55 + i * 0.39, math.sin(i * 0.45) * 0.12, 0.28 + math.sin(i * 0.35) * 0.04)) for i in range(9)]
    radii = [0.34, 0.36, 0.35, 0.33, 0.32, 0.31, 0.29, 0.27, 0.24]
    add_tube(coll, mat_bark, "FW01_Log", pts, radii, sides=10, seed=11, noise_amp=0.14)

    # Broken side branch stub
    b_pts = [Vector((0.25, 0.25, 0.35)), Vector((0.55, 0.52, 0.56)), Vector((0.72, 0.65, 0.64))]
    add_tube(coll, mat_bark, "FW01_Stub", b_pts, [0.12, 0.09, 0.05], sides=7, seed=12, noise_amp=0.12)

    add_shelf_fungi(coll, mat_fungi, "FW01_Fungi", [
        ((-0.65, -0.32, 0.34), -1.5, 0.13),
        ((-0.48, -0.31, 0.40), -1.4, 0.10),
        ((0.45, -0.29, 0.32), -1.6, 0.14),
        ((0.62, -0.27, 0.26), -1.5, 0.09),
        ((-0.10, 0.34, 0.38), 1.6, 0.11),
    ])
    ob = join_collection(coll, "fallen_wood_01")
    ground_and_embed(ob, embed=0.08)
    return ob


def build_fallen_wood_02(coll):
    """Broken splintered fallen trunk with creeping roots (~2.4 x 0.9 m, ~0.58 m tall)."""
    mat_bark = mat_mossy_bark("Mat_FW02Bark", moss_strength=0.52)
    pts = [Vector((-1.15 + i * 0.33, -math.cos(i * 0.5) * 0.08, 0.25)) for i in range(8)]
    radii = [0.30, 0.31, 0.29, 0.27, 0.25, 0.22, 0.16, 0.08]
    add_tube(coll, mat_bark, "FW02_Trunk", pts, radii, sides=9, seed=21, noise_amp=0.18)

    # Two root flares at the butt end
    add_tube(coll, mat_bark, "FW02_RootA", [Vector((-1.05, 0.10, 0.28)), Vector((-1.32, 0.38, 0.04))], [0.14, 0.06], sides=7, seed=22)
    add_tube(coll, mat_bark, "FW02_RootB", [Vector((-1.05, -0.10, 0.24)), Vector((-1.30, -0.36, 0.02))], [0.13, 0.05], sides=7, seed=23)

    ob = join_collection(coll, "fallen_wood_02")
    ground_and_embed(ob, embed=0.08)
    return ob


def build_fallen_wood_03(coll):
    """Low cluster of dry fallen branches & exposed twigs (~2.0 x 1.7 m, ~0.38 m tall)."""
    mat_dry = mat_mossy_bark("Mat_FW03Dry", moss_strength=0.18, dry=True)
    branches = [
        ([Vector((-0.95, -0.35, 0.07)), Vector((-0.45, -0.10, 0.12)), Vector((0.15, 0.14, 0.16)), Vector((0.85, 0.32, 0.08))], [0.09, 0.08, 0.06, 0.03], 31),
        ([Vector((-0.55, 0.65, 0.06)), Vector((-0.15, 0.32, 0.14)), Vector((0.28, -0.10, 0.17)), Vector((0.75, -0.55, 0.05))], [0.08, 0.07, 0.05, 0.03], 32),
        ([Vector((-0.75, 0.15, 0.05)), Vector((-0.30, -0.18, 0.11)), Vector((0.10, -0.48, 0.09)), Vector((0.45, -0.75, 0.04))], [0.07, 0.06, 0.05, 0.02], 33),
        ([Vector((0.05, 0.08, 0.14)), Vector((0.22, 0.30, 0.24)), Vector((0.45, 0.55, 0.31)), Vector((0.64, 0.72, 0.34))], [0.05, 0.04, 0.03, 0.015], 34),
    ]
    for idx, (pts, rads, seed) in enumerate(branches):
        add_tube(coll, mat_dry, f"FW03_Br_{idx}", pts, rads, sides=7, seed=seed, noise_amp=0.16)
    ob = join_collection(coll, "fallen_wood_03")
    ground_and_embed(ob, embed=0.05)
    return ob


def build_fallen_wood_04(coll):
    """Decaying mossy tree stump with shelf mushrooms (~1.2 x 1.2 m, ~0.90 m tall)."""
    mat_bark = mat_mossy_bark("Mat_FW04Bark", moss_strength=0.65)
    mat_fungi = mat_shelf_fungus("Mat_FW04Fungi")

    pts = [Vector((0.0, 0.0, 0.0)), Vector((0.02, -0.02, 0.30)), Vector((0.04, 0.0, 0.60)), Vector((0.02, 0.03, 0.85))]
    add_tube(coll, mat_bark, "FW04_Stump", pts, [0.44, 0.36, 0.33, 0.30], sides=12, seed=41, noise_amp=0.16)

    for idx in range(5):
        ang = 2.0 * math.pi * idx / 5.0 + 0.3
        r_pts = [
            Vector((0.28 * math.cos(ang), 0.28 * math.sin(ang), 0.24)),
            Vector((0.52 * math.cos(ang), 0.52 * math.sin(ang), 0.02)),
        ]
        add_tube(coll, mat_bark, f"FW04_Root_{idx}", r_pts, [0.14, 0.06], sides=7, seed=42 + idx)

    add_shelf_fungi(coll, mat_fungi, "FW04_Fungi", [
        ((0.31, 0.12, 0.44), 0.3, 0.14),
        ((0.25, 0.22, 0.53), 0.7, 0.11),
        ((-0.28, -0.18, 0.36), -2.5, 0.12),
    ])
    ob = join_collection(coll, "fallen_wood_04")
    ground_and_embed(ob, embed=0.09)
    return ob


def make_anthill_mound(coll, mat_clay, mat_leaf, seed, lobes, size_xy=1.0):
    rng = random.Random(seed)
    off = Vector((rng.uniform(-30, 30), rng.uniform(-30, 30), 0.0))

    # Broad organic clay base apron
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)
    for v in bm.verts:
        if v.co.z < -0.1:
            v.co.z = -0.1
        x, y, z = v.co.x * size_xy, v.co.y * size_xy, max(0.0, v.co.z)
        n_val = noise.noise(Vector((x * 2.4, y * 2.4, z * 2.4)) + off)
        height = 0.0
        for lx, ly, lr, lh in lobes:
            d = math.hypot(x - lx, y - ly) / lr
            if d < 1.25:
                cone = max(0.0, 1.0 - (d / 1.25) ** 1.4) * (lh * 0.75)
                height = max(height, cone)
        v.co.x = x * (1.0 + 0.12 * n_val)
        v.co.y = y * (1.0 + 0.12 * n_val)
        v.co.z = height + (0.04 * n_val if z > 0.05 else -0.05)
    for f in bm.faces:
        f.smooth = True
    me = bpy.data.meshes.new(f"Mound_{seed}")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(f"Mound_{seed}", me)
    finish_part(ob, me, coll, mat_clay)

    # Distinct volcano-like cratered vents (olheiros) with dark inner throat
    mat_hole = new_mat(f"Mat_Hole_{seed}")
    bsdf_of(mat_hole).inputs["Base Color"].default_value = (0.025, 0.012, 0.008, 1.0)
    for l_idx, (lx, ly, lr, lh) in enumerate(lobes):
        bm_c = bmesh.new()
        sides = 10
        r_outer = lr * 0.42
        r_inner = lr * 0.17
        z_base = lh * 0.45
        z_rim = lh * 0.98
        z_pit = lh * 0.35
        ring_out = [bm_c.verts.new((lx + r_outer * math.cos(2 * math.pi * s / sides),
                                     ly + r_outer * math.sin(2 * math.pi * s / sides), z_base)) for s in range(sides)]
        ring_rim = [bm_c.verts.new((lx + (r_inner * 1.45) * math.cos(2 * math.pi * s / sides),
                                     ly + (r_inner * 1.45) * math.sin(2 * math.pi * s / sides), z_rim)) for s in range(sides)]
        ring_pit = [bm_c.verts.new((lx + r_inner * 0.65 * math.cos(2 * math.pi * s / sides),
                                     ly + r_inner * 0.65 * math.sin(2 * math.pi * s / sides), z_pit)) for s in range(sides)]
        for s in range(sides):
            sn = (s + 1) % sides
            bm_c.faces.new((ring_out[s], ring_out[sn], ring_rim[sn], ring_rim[s]))
            f_in = bm_c.faces.new((ring_rim[s], ring_rim[sn], ring_pit[sn], ring_pit[s]))
            f_in.material_index = 1
        f_bot = bm_c.faces.new(ring_pit[::-1])
        f_bot.material_index = 1
        for f in bm_c.faces:
            f.smooth = True
        me_c = bpy.data.meshes.new(f"Crater_{seed}_{l_idx}")
        bm_c.to_mesh(me_c)
        bm_c.free()
        ob_c = bpy.data.objects.new(f"Crater_{seed}_{l_idx}", me_c)
        lco = me_c.attributes.new("lco", "FLOAT_VECTOR", "POINT")
        for i, v in enumerate(me_c.vertices):
            lco.data[i].vector = v.co
        me_c.materials.append(mat_clay)
        me_c.materials.append(mat_hole)
        coll.objects.link(ob_c)

    # Cut green leaf bits scattered around the craters
    for i in range(12):
        ang = rng.uniform(0, 2.0 * math.pi)
        dist = rng.uniform(0.20, 0.78) * size_xy
        lx, ly = dist * math.cos(ang), dist * math.sin(ang)
        lz = 0.20 + max(0.0, 0.35 - dist * 0.35)
        bm_l = bmesh.new()
        bmesh.ops.create_grid(bm_l, x_segments=1, y_segments=1, size=0.065)
        me_l = bpy.data.meshes.new(f"Leaf_{seed}_{i}")
        bm_l.to_mesh(me_l)
        bm_l.free()
        ob_l = bpy.data.objects.new(f"Leaf_{seed}_{i}", me_l)
        ob_l.matrix_world = Matrix.Translation((lx, ly, lz)) @ Matrix.Rotation(rng.uniform(0, 6.28), 4, "Z") @ Matrix.Rotation(0.25, 4, "X")
        finish_part(ob_l, me_l, coll, mat_leaf)


def build_anthill_01(coll):
    """Wide reddish-ochre laterite sauveiro mound (~1.9 x 1.8 m, ~0.62 m tall)."""
    mat_clay = mat_laterite_anthill("Mat_AH01Clay")
    mat_leaf = mat_cut_leaf("Mat_AH01Leaf")
    lobes = [
        (0.0, 0.0, 0.72, 0.58),
        (-0.42, 0.28, 0.45, 0.40),
        (0.45, -0.22, 0.42, 0.36),
        (-0.15, -0.45, 0.38, 0.30),
    ]
    make_anthill_mound(coll, mat_clay, mat_leaf, seed=51, lobes=lobes, size_xy=0.95)
    ob = join_collection(coll, "anthill_01")
    ground_and_embed(ob, embed=0.08)
    return ob


def build_anthill_02(coll):
    """Compact twin-cone sauveiro with cratered vents (~1.5 x 1.4 m, ~0.72 m tall)."""
    mat_clay = mat_laterite_anthill("Mat_AH02Clay")
    mat_leaf = mat_cut_leaf("Mat_AH02Leaf")
    lobes = [
        (-0.22, 0.12, 0.56, 0.68),
        (0.30, -0.15, 0.48, 0.52),
        (0.05, 0.36, 0.34, 0.32),
    ]
    make_anthill_mound(coll, mat_clay, mat_leaf, seed=52, lobes=lobes, size_xy=0.78)
    ob = join_collection(coll, "anthill_02")
    ground_and_embed(ob, embed=0.08)
    return ob


def add_termite_turret(coll, mat, name, center_xy, base_r, height, seed):
    rng = random.Random(seed)
    off = Vector((rng.uniform(-20, 20), rng.uniform(-20, 20), 0.0))
    bm = bmesh.new()
    rings = []
    segs_z = 9
    sides = 12
    for iz in range(segs_z):
        t = iz / (segs_z - 1)
        z = t * height
        # Tapered organic spire with a rounded tip
        r_base = base_r * ((1.0 - t * 0.78) ** 0.75)
        if iz == segs_z - 1:
            r_base *= 0.25
        ring = []
        for s in range(sides):
            ang = 2.0 * math.pi * s / sides
            # Vertical buttress flutes
            flute = 1.0 + 0.18 * math.sin(ang * 5.0 + seed) * (1.0 - t * 0.5)
            n_val = noise.noise(Vector((math.cos(ang) * 2.0, math.sin(ang) * 2.0, t * 4.5)) + off)
            r = r_base * flute * (1.0 + 0.14 * n_val)
            ring.append(bm.verts.new((center_xy[0] + r * math.cos(ang), center_xy[1] + r * math.sin(ang), z)))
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
    finish_part(ob, me, coll, mat)


def build_termite_mound_01(coll):
    """Sculpted ribbed dark-ochre clay termite tower (~1.3 x 1.2 m, ~1.65 m tall)."""
    mat = mat_termite_clay("Mat_TM01")
    add_termite_turret(coll, mat, "TM01_Main", (0.0, 0.0), 0.52, 1.65, seed=61)
    add_termite_turret(coll, mat, "TM01_Shoulder", (0.28, -0.18), 0.30, 0.95, seed=62)
    ob = join_collection(coll, "termite_mound_01")
    ground_and_embed(ob, embed=0.10)
    return ob


def build_termite_mound_02(coll):
    """Multi-turret weathered Amazonian termite mound (~1.4 x 1.3 m, ~1.45 m tall)."""
    mat = mat_termite_clay("Mat_TM02")
    add_termite_turret(coll, mat, "TM02_A", (-0.12, 0.08), 0.44, 1.45, seed=63)
    add_termite_turret(coll, mat, "TM02_B", (0.32, -0.12), 0.34, 1.10, seed=64)
    add_termite_turret(coll, mat, "TM02_C", (-0.30, -0.28), 0.28, 0.78, seed=65)
    ob = join_collection(coll, "termite_mound_02")
    ground_and_embed(ob, embed=0.10)
    return ob


def build_igapo_roots_01(coll):
    """Tangled arching swamp/igapó stilt roots (~2.2 x 2.0 m, ~1.15 m tall)."""
    mat = mat_igapo_root("Mat_IG01")
    rng = random.Random(71)
    # Central gnarled crown
    add_tube(coll, mat, "IG01_Core", [Vector((0, 0, 0.55)), Vector((0.05, 0.02, 1.12))], [0.22, 0.16], sides=8, seed=70)
    for i in range(7):
        ang = 2.0 * math.pi * i / 7.0 + rng.uniform(-0.2, 0.2)
        reach = rng.uniform(0.75, 1.05)
        h_mid = rng.uniform(0.65, 0.95)
        pts = [
            Vector((0.10 * math.cos(ang), 0.10 * math.sin(ang), 0.85)),
            Vector((reach * 0.52 * math.cos(ang + 0.15), reach * 0.52 * math.sin(ang + 0.15), h_mid)),
            Vector((reach * 0.88 * math.cos(ang), reach * 0.88 * math.sin(ang), 0.32)),
            Vector((reach * math.cos(ang - 0.08), reach * math.sin(ang - 0.08), -0.05)),
        ]
        add_tube(coll, mat, f"IG01_Stilt_{i}", pts, [0.11, 0.09, 0.07, 0.05], sides=7, seed=72 + i)
    ob = join_collection(coll, "igapo_roots_01")
    ground_and_embed(ob, embed=0.08)
    return ob


def build_igapo_roots_02(coll):
    """Cluster of curved pneumatophore knee-roots rising from dark mud (~1.8 x 1.7 m, ~0.85 m tall)."""
    mat = mat_igapo_root("Mat_IG02")
    rng = random.Random(81)
    for i in range(8):
        ang = 2.0 * math.pi * i / 8.0 + rng.uniform(-0.25, 0.25)
        dist = rng.uniform(0.20, 0.65)
        cx, cy = dist * math.cos(ang), dist * math.sin(ang)
        h = rng.uniform(0.42, 0.82)
        span = rng.uniform(0.20, 0.34)
        dx, dy = span * math.cos(ang + 0.5), span * math.sin(ang + 0.5)
        pts = [
            Vector((cx - dx, cy - dy, -0.04)),
            Vector((cx - dx * 0.4, cy - dy * 0.4, h * 0.72)),
            Vector((cx, cy, h)),
            Vector((cx + dx * 0.4, cy + dy * 0.4, h * 0.70)),
            Vector((cx + dx, cy + dy, -0.04)),
        ]
        add_tube(coll, mat, f"IG02_Knee_{i}", pts, [0.06, 0.08, 0.07, 0.07, 0.05], sides=7, seed=82 + i)
    ob = join_collection(coll, "igapo_roots_02")
    ground_and_embed(ob, embed=0.06)
    return ob


MODELS = [
    ("fallen_wood_01", build_fallen_wood_01, 512),
    ("fallen_wood_02", build_fallen_wood_02, 512),
    ("fallen_wood_03", build_fallen_wood_03, 512),
    ("fallen_wood_04", build_fallen_wood_04, 512),
    ("anthill_01", build_anthill_01, 512),
    ("anthill_02", build_anthill_02, 512),
    ("termite_mound_01", build_termite_mound_01, 512),
    ("termite_mound_02", build_termite_mound_02, 512),
    ("igapo_roots_01", build_igapo_roots_01, 512),
    ("igapo_roots_02", build_igapo_roots_02, 512),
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
            x_cursor += width + 1.0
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
