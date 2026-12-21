#!/usr/bin/env python3
"""Build the Fogueira de Pedra (str_stone_campfire) as OBJ + baked texture atlas. Runs INSIDE Blender 4.5 LTS.

    ~/Applications/blender-4.5.17-linux-x64/blender -b --factory-startup \
        --python tools/make_stone_campfire.py -- [--out Content/Structures] [--size 1024] [--save-blend /tmp/x.blend]

Writes <out>/stone_campfire.obj / .mtl / .png (spec §8.22, D2). The look follows the approved concept scene
content-src/art/props/campfire_concept/indigenous_campfire.blend (D41), at game scale: the protagonist is 1.75 m,
the stone ring is ~2.4 m across.

    - 10 river stones, two per sector, leaving five gaps;
    - five big logs laid as a star through the gaps (the indigenous "fogo de estrela": the tips meet in the
      middle and are pushed in as they burn), charred and cracked toward the tips;
    - a teepee of eight logs over seven kindling sticks;
    - a low ash bed and loose glowing coals (brasas) in and around it.

Flames, sparks, smoke and light are NOT part of the mesh: the game draws them (Presentation/Vfx/CampfireVfx).

Materials are procedural node trees baked with Cycles into one atlas: albedo (diffuse colour) plus the emission
of embers and log cracks, so the coals stay orange in the texture. Every object keeps its pre-transform
coordinates in the point attribute "lco" so the shaders still work after the transforms are applied and the
parts are joined into one mesh.

Units are meters, Z up in Blender; the OBJ exporter writes Y up, -Z forward (what ObjModelLoader expects), origin at
the base centre. Output is deterministic (fixed seeds).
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

SCALE = 1.5               # concept layout (unscaled units) -> game metres
NAME = "stone_campfire"


# ---- Scene helpers --------------------------------------------------------------------------------------------

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    try:
        scene.render.engine = "CYCLES"
    except TypeError as exc:
        sys.exit(f"Cycles unavailable: {exc}")
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    return scene


def finish(obj, me, coll, mat):
    """Stores the local coordinates in 'lco', bakes the transform into the mesh and assigns the material."""
    lco = me.attributes.new("lco", "FLOAT_VECTOR", "POINT")
    for i, v in enumerate(me.vertices):
        lco.data[i].vector = v.co
    me.transform(obj.matrix_world)
    obj.matrix_world = Matrix.Identity(4)
    me.materials.append(mat)
    coll.objects.link(obj)
    return obj


def float_attr(me, name, values):
    attr = me.attributes.new(name, "FLOAT", "POINT")
    for i, v in enumerate(values):
        attr.data[i].value = v


# ---- Materials (shader graphs read "lco" instead of Object coordinates) -----------------------------------------

def new_mat(name):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    return m


def bsdf_of(m):
    return next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")


def ramp(nt, stops):
    r = nt.nodes.new("ShaderNodeValToRGB")
    el = r.color_ramp.elements
    el[0].position, el[0].color = stops[0]
    el[1].position, el[1].color = stops[-1]
    for p, c in stops[1:-1]:
        e = el.new(p)
        e.color = c
    return r


def lco_node(nt):
    a = nt.nodes.new("ShaderNodeAttribute")
    a.attribute_type = "GEOMETRY"
    a.attribute_name = "lco"
    return a.outputs["Vector"]


def attr_fac(nt, name):
    a = nt.nodes.new("ShaderNodeAttribute")
    a.attribute_type = "GEOMETRY"
    a.attribute_name = name
    return a.outputs["Fac"]


def map_range(nt, src, fmin, fmax, tmin=0.0, tmax=1.0):
    n = nt.nodes.new("ShaderNodeMapRange")
    n.inputs["From Min"].default_value = fmin
    n.inputs["From Max"].default_value = fmax
    n.inputs["To Min"].default_value = tmin
    n.inputs["To Max"].default_value = tmax
    nt.links.new(src, n.inputs["Value"])
    return n.outputs["Result"]


def math_op(nt, op, a, b):
    n = nt.nodes.new("ShaderNodeMath")
    n.operation = op
    for i, v in enumerate((a, b)):
        if isinstance(v, (int, float)):
            n.inputs[i].default_value = v
        else:
            nt.links.new(v, n.inputs[i])
    return n.outputs[0]


def mix_rgb(nt, fac, a, b):
    n = nt.nodes.new("ShaderNodeMix")
    n.data_type = "RGBA"
    nt.links.new(fac, n.inputs["Factor"])
    for sock, v in ((n.inputs[6], a), (n.inputs[7], b)):
        if isinstance(v, tuple):
            sock.default_value = v
        else:
            nt.links.new(v, sock)
    return n.outputs[2]


def mat_river_stone():
    """River stone: noisy grey-ochre, soot-darkened on the side facing the fire (world radius)."""
    m = new_mat("M_RiverStone")
    nt, L, b = m.node_tree, m.node_tree.links, bsdf_of(m)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 6.0
    nz.inputs["Detail"].default_value = 8.0
    L.new(lco_node(nt), nz.inputs["Vector"])
    rp = ramp(nt, [(0.30, (0.07, 0.065, 0.058, 1)), (0.5, (0.19, 0.17, 0.145, 1)), (0.72, (0.29, 0.235, 0.165, 1))])
    L.new(nz.outputs["Fac"], rp.inputs["Fac"])
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    L.new(geo.outputs["Position"], sep.inputs[0])
    cmb = nt.nodes.new("ShaderNodeCombineXYZ")
    L.new(sep.outputs["X"], cmb.inputs["X"])
    L.new(sep.outputs["Y"], cmb.inputs["Y"])
    ln = nt.nodes.new("ShaderNodeVectorMath")
    ln.operation = "LENGTH"
    L.new(cmb.outputs[0], ln.inputs[0])
    soot = map_range(nt, ln.outputs["Value"], 0.45 * SCALE * 1.05, 0.70 * SCALE)
    L.new(mix_rgb(nt, soot, (0.03, 0.026, 0.024, 1), rp.outputs["Color"]), b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.45
    return m


def mat_firewood():
    """Bark that chars toward the burning tip ('char' attribute) with glowing cracks on the charred part."""
    m = new_mat("M_FirewoodCharred")
    nt, L, b = m.node_tree, m.node_tree.links, bsdf_of(m)
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (0.15, 6.0, 6.0)      # grain stretched along the log (local X)
    L.new(lco_node(nt), mp.inputs["Vector"])
    wave = nt.nodes.new("ShaderNodeTexWave")
    wave.wave_type = "BANDS"
    wave.bands_direction = "X"
    wave.inputs["Scale"].default_value = 3.0
    wave.inputs["Distortion"].default_value = 9.0
    wave.inputs["Detail"].default_value = 6.0
    L.new(mp.outputs[0], wave.inputs["Vector"])
    bark = ramp(nt, [(0.2, (0.07, 0.045, 0.03, 1)), (0.6, (0.20, 0.13, 0.08, 1)), (0.9, (0.33, 0.24, 0.16, 1))])
    L.new(wave.outputs["Fac"], bark.inputs["Fac"])
    char = attr_fac(nt, "char")
    L.new(mix_rgb(nt, char, bark.outputs["Color"], (0.02, 0.016, 0.014, 1)), b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.8
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.feature = "DISTANCE_TO_EDGE"
    vor.inputs["Scale"].default_value = 30.0
    L.new(lco_node(nt), vor.inputs["Vector"])
    crack = map_range(nt, vor.outputs["Distance"], 0.05, 0.0)
    hot = map_range(nt, char, 0.55, 1.0)
    L.new(math_op(nt, "MULTIPLY", math_op(nt, "MULTIPLY", crack, hot), 3.5), b.inputs["Emission Strength"])
    b.inputs["Emission Color"].default_value = (1.0, 0.16, 0.01, 1)
    return m


def mat_ash_bed():
    """Grey ash with charcoal bits and embers concentrated in the middle."""
    m = new_mat("M_AshEmbers")
    nt, L, b = m.node_tree, m.node_tree.links, bsdf_of(m)
    co = lco_node(nt)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 14.0
    nz.inputs["Detail"].default_value = 6.0
    L.new(co, nz.inputs["Vector"])
    rp = ramp(nt, [(0.3, (0.015, 0.012, 0.01, 1)), (0.55, (0.07, 0.065, 0.06, 1)), (0.75, (0.17, 0.16, 0.15, 1))])
    L.new(nz.outputs["Fac"], rp.inputs["Fac"])
    L.new(rp.outputs["Color"], b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.97
    vor = nt.nodes.new("ShaderNodeTexVoronoi")
    vor.inputs["Scale"].default_value = 18.0
    L.new(co, vor.inputs["Vector"])
    ember = map_range(nt, vor.outputs["Distance"], 0.12, 0.0)
    ln = nt.nodes.new("ShaderNodeVectorMath")
    ln.operation = "LENGTH"
    L.new(co, ln.inputs[0])
    centre = map_range(nt, ln.outputs["Value"], 0.42, 0.05)
    L.new(math_op(nt, "MULTIPLY", math_op(nt, "MULTIPLY", ember, centre), 5.0), b.inputs["Emission Strength"])
    b.inputs["Emission Color"].default_value = (1.0, 0.18, 0.01, 1)
    return m


def mat_coal():
    """Glowing coal: hot orange cracks, dark charcoal, a little grey ash on the top faces."""
    m = new_mat("M_GlowingCoal")
    nt, L, b = m.node_tree, m.node_tree.links, bsdf_of(m)
    nz = nt.nodes.new("ShaderNodeTexNoise")
    nz.inputs["Scale"].default_value = 9.0
    nz.inputs["Detail"].default_value = 6.0
    L.new(lco_node(nt), nz.inputs["Vector"])
    hot = map_range(nt, nz.outputs["Fac"], 0.35, 0.55)
    geo = nt.nodes.new("ShaderNodeNewGeometry")
    sep = nt.nodes.new("ShaderNodeSeparateXYZ")
    L.new(geo.outputs["Normal"], sep.inputs[0])
    ash = map_range(nt, sep.outputs["Z"], 0.7, 0.95, 0.0, 0.45)
    glow = math_op(nt, "MULTIPLY", hot, math_op(nt, "SUBTRACT", 1.0, ash))
    L.new(math_op(nt, "MULTIPLY", glow, 5.0), b.inputs["Emission Strength"])
    L.new(mix_rgb(nt, attr_fac(nt, "rnd"), (1.0, 0.12, 0.008, 1), (1.0, 0.3, 0.03, 1)), b.inputs["Emission Color"])
    L.new(mix_rgb(nt, ash, (0.018, 0.014, 0.012, 1), (0.35, 0.33, 0.31, 1)), b.inputs["Base Color"])
    b.inputs["Roughness"].default_value = 0.9
    return m


# ---- Geometry (concept layout units; every object is scaled by SCALE about the centre) ---------------------------

ROOT = Matrix.Scale(SCALE, 4)


def stone_ring(coll, mat):
    rng = random.Random(41)
    log_angles = [math.radians(18 + 72 * i) + rng.uniform(-0.06, 0.06) for i in range(5)]
    idx = 0
    for a0 in log_angles:
        for frac in (1 / 3, 2 / 3):
            a = a0 + math.radians(72) * frac + rng.uniform(-0.05, 0.05)
            rr = 0.64 + rng.uniform(-0.03, 0.03)
            sx, sy, sz = rng.uniform(0.16, 0.19), rng.uniform(0.11, 0.15), rng.uniform(0.10, 0.14)
            bm = bmesh.new()
            bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
            off = Vector((rng.uniform(0, 50), rng.uniform(0, 50), rng.uniform(0, 50)))
            for v in bm.verts:
                v.co *= 1 + 0.16 * noise.noise(v.co * 1.4 + off)
                if v.co.z < -0.45:
                    v.co.z = -0.45 + (v.co.z + 0.45) * 0.15
            me = bpy.data.meshes.new(f"Stone_{idx:02d}")
            bm.to_mesh(me)
            bm.free()
            for p in me.polygons:
                p.use_smooth = True
            ob = bpy.data.objects.new(f"Stone_{idx:02d}", me)
            rot = (rng.uniform(-0.1, 0.1), rng.uniform(-0.1, 0.1), a + math.pi / 2 + rng.uniform(-0.25, 0.25))
            local = (Matrix.Translation((rr * math.cos(a), rr * math.sin(a), 0.45 * sz - 0.015))
                     @ Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
                     @ Matrix.Diagonal((sx, sy, sz, 1.0)))
            ob.matrix_world = ROOT @ local
            finish(ob, me, coll, mat)
            idx += 1
    return log_angles


def make_log(coll, mat, name, p_cold, p_hot, radius, seed, char_from=0.55, segs=10, rings=9, tip_taper=0.55):
    """Tube along local +X from the cold end (0) to the burning tip; 'char' rises toward the tip."""
    r = random.Random(seed)
    d = Vector(p_hot) - Vector(p_cold)
    length = d.length
    bm = bmesh.new()
    off = Vector((r.uniform(0, 90), r.uniform(0, 90), 0))
    rings_v, chars = [], {}
    for j in range(rings + 1):
        t = j / rings
        bend = Vector((0, 0.02 * math.sin(t * math.pi + seed), 0.012 * math.sin(t * math.pi * 1.3 + seed)))
        rad = radius * (1.0 - (1.0 - tip_taper) * max(0.0, (t - 0.6) / 0.4) ** 1.5)
        ring = []
        for s in range(segs):
            ang = 2 * math.pi * s / segs
            rr = rad * (1 + 0.08 * noise.noise(Vector((t * 4, ang, 0)) + off))
            v = bm.verts.new(Vector((t * length, rr * math.cos(ang), rr * math.sin(ang))) + bend)
            c = max(0.0, min(1.0, (t - char_from) / (1.0 - char_from)))
            chars[v] = c * c * (3 - 2 * c)
            ring.append(v)
        rings_v.append(ring)
    for j in range(rings):
        a, b = rings_v[j], rings_v[j + 1]
        for s in range(segs):
            bm.faces.new((a[s], a[(s + 1) % segs], b[(s + 1) % segs], b[s]))
    cold_cap = bm.faces.new(list(reversed(rings_v[0])))
    hot_cap = bm.faces.new(rings_v[-1])
    tip = bmesh.ops.poke(bm, faces=[hot_cap])["verts"][0]
    tip.co.x += radius * 0.5
    chars[tip] = 1.0
    chars[bmesh.ops.poke(bm, faces=[cold_cap])["verts"][0]] = 0.0
    bm.verts.index_update()
    values = [0.0] * len(bm.verts)
    for v, c in chars.items():
        values[v.index] = c
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    float_attr(me, "char", values)
    ob = bpy.data.objects.new(name, me)
    rot = Vector((1, 0, 0)).rotation_difference(d.normalized())
    ob.matrix_world = ROOT @ Matrix.Translation(Vector(p_cold)) @ rot.to_matrix().to_4x4()
    return finish(ob, me, coll, mat)


def firewood(coll, mat, log_angles):
    rng = random.Random(4100)
    for i, a in enumerate(log_angles):
        rad = rng.uniform(0.062, 0.075)
        r_out = rng.uniform(0.86, 0.92)          # shorter than the concept so the ends stay near the blocker
        r_in = rng.uniform(0.07, 0.11)
        p_cold = (r_out * math.cos(a), r_out * math.sin(a), rad * 0.95)
        p_hot = (r_in * math.cos(a + 0.15), r_in * math.sin(a + 0.15), rad + 0.035 + 0.012 * i)
        make_log(coll, mat, f"StarLog_{i}", p_cold, p_hot, rad, seed=i * 7 + 3, char_from=0.5)
    rng = random.Random(7)
    for i in range(8):
        a = 2 * math.pi * i / 8 + rng.uniform(-0.12, 0.12)
        rf = rng.uniform(0.40, 0.47)
        foot = (rf * math.cos(a), rf * math.sin(a), 0.05)
        top = (0.07 * math.cos(a + 2.4), 0.07 * math.sin(a + 2.4), rng.uniform(0.72, 0.84))
        make_log(coll, mat, f"Teepee_{i}", foot, top, rng.uniform(0.042, 0.055), seed=300 + i,
                 char_from=0.2, segs=8, rings=7, tip_taper=0.45)
    rng = random.Random(1234)
    for i in range(7):
        a = 2 * math.pi * i / 7 + rng.uniform(-0.15, 0.15)
        rf = rng.uniform(0.2, 0.27)
        foot = (rf * math.cos(a), rf * math.sin(a), 0.07)
        top = (0.035 * math.cos(a + 2.0), 0.035 * math.sin(a + 2.0), rng.uniform(0.34, 0.42))
        make_log(coll, mat, f"Kindling_{i}", foot, top, rng.uniform(0.016, 0.024), seed=100 + i,
                 char_from=0.15, segs=6, rings=4, tip_taper=0.4)


def ash_bed(coll, mat):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=8, radius=1.0)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -1e-4], context="VERTS")   # dome only, open base
    for v in bm.verts:
        v.co.x *= 0.5
        v.co.y *= 0.5
        v.co.z *= 0.06
        v.co.z += 0.008 * noise.noise(v.co * 9)
    me = bpy.data.meshes.new("AshBed")
    bm.to_mesh(me)
    bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new("AshBed", me)
    ob.matrix_world = ROOT @ Matrix.Translation((0, 0, 0.002))
    finish(ob, me, coll, mat)


def coals(coll, mat):
    rng = random.Random(555)
    spots = [(0.5 * math.sqrt(rng.random()), rng.uniform(0, 6.283)) for _ in range(30)]
    spots += [(rng.uniform(0.45, 0.56), rng.uniform(0, 6.283)) for _ in range(14)]
    for i, (rr, a) in enumerate(spots):
        s = rng.uniform(0.03, 0.06) * (1.25 - min(rr, 0.5))
        bm = bmesh.new()
        bmesh.ops.create_icosphere(bm, subdivisions=1, radius=1.0)
        off = Vector((i * 11.0, i * 5.0, 0))
        for v in bm.verts:
            v.co *= 1 + 0.3 * noise.noise(v.co * 1.6 + off)
            v.co.z *= 0.6
        me = bpy.data.meshes.new(f"Coal_{i:02d}")
        bm.to_mesh(me)
        bm.free()
        float_attr(me, "rnd", [rng.random()] * len(me.vertices))
        ob = bpy.data.objects.new(f"Coal_{i:02d}", me)
        rot = (rng.uniform(-0.4, 0.4), rng.uniform(-0.4, 0.4), rng.uniform(0, 6.283))
        local = (Matrix.Translation((rr * math.cos(a), rr * math.sin(a), 0.03 + s * 0.3 + 0.03 * max(0, 0.3 - rr)))
                 @ Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
                 @ Matrix.Diagonal((s * rng.uniform(0.8, 1.3), s * rng.uniform(0.8, 1.3), s, 1.0)))
        ob.matrix_world = ROOT @ local
        finish(ob, me, coll, mat)


# ---- Bake + export ---------------------------------------------------------------------------------------------

def join_all(coll):
    objs = list(coll.objects)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.view_layer.objects.active
    ob.name = NAME
    ob.data.name = NAME
    return ob


def unwrap(ob):
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.004, area_weight=0.0,
                             scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")


def bake(ob, size, bake_type, pass_filter=None):
    img = bpy.data.images.new(f"bake_{bake_type.lower()}", size, size, alpha=False, float_buffer=True)
    for slot in ob.material_slots:
        nt = slot.material.node_tree
        node = nt.nodes.new("ShaderNodeTexImage")
        node.image = img
        for n in nt.nodes:
            n.select = False
        node.select = True
        nt.nodes.active = node
    kwargs = dict(type=bake_type, margin=8, margin_type="EXTEND", use_clear=True)
    if pass_filter:
        kwargs["pass_filter"] = pass_filter
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.bake(**kwargs)
    px = np.empty(size * size * 4, dtype=np.float32)
    img.pixels.foreach_get(px)
    for slot in ob.material_slots:
        nt = slot.material.node_tree
        nt.nodes.remove(nt.nodes.active)
    return px.reshape(size, size, 4)


def save_png(rgb_linear, path, size):
    """Linear RGB -> sRGB PNG through Blender's colour management (Standard view)."""
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.view_settings.exposure = 0.0
    scene.view_settings.gamma = 1.0
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    scene.render.image_settings.compression = 100      # lossless; smallest file
    img = bpy.data.images.new("atlas_out", size, size, alpha=False, float_buffer=True)
    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[..., :3] = rgb_linear
    img.pixels.foreach_set(rgba.ravel())
    img.save_render(path, scene=scene)


def canonical_order(lines):
    """The OBJ exporter works in parallel, so the order of its UV and normal lists and of some faces changes
    between runs. Rewrites the file in a fixed layout (sorted UVs and normals, remapped and sorted faces, no
    smoothing-group lines, which ObjModelLoader ignores) so the same geometry gives a byte-identical file."""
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
            + [f"usemtl {NAME}"] + sorted(faces))


def export(ob, out_dir):
    for m in list(ob.data.materials):
        bpy.data.materials.remove(m)
    ob.data.materials.clear()
    ob.data.materials.append(bpy.data.materials.new(NAME))
    # Triangulate here (deterministic); the exporter's own triangulation runs in parallel and reorders faces.
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="BEAUTY")
    bm.to_mesh(ob.data)
    bm.free()
    obj_path = os.path.join(out_dir, f"{NAME}.obj")
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.ops.wm.obj_export(filepath=obj_path, export_selected_objects=True, forward_axis="NEGATIVE_Z", up_axis="Y",
                          export_uv=True, export_normals=True, export_materials=True, export_triangulated_mesh=False,
                          export_colors=False, export_vertex_groups=False, apply_modifiers=True, path_mode="STRIP")
    with open(obj_path, encoding="utf-8") as f:
        lines = [ln for ln in f.read().splitlines() if not ln.startswith("#")]
    lines = canonical_order(lines)
    with open(obj_path, "w", encoding="utf-8", newline="\n") as f:
        f.write("# Generated by tools/make_stone_campfire.py — do not edit by hand\n")
        f.write("\n".join(lines) + "\n")
    with open(os.path.join(out_dir, f"{NAME}.mtl"), "w", encoding="utf-8", newline="\n") as f:
        f.write(f"newmtl {NAME}\nKd 1.000 1.000 1.000\nmap_Kd {NAME}.png\n")
    return obj_path


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", default="Content/Structures")
    ap.add_argument("--size", type=int, default=1024)
    ap.add_argument("--save-blend", default=None)
    args = ap.parse_args(argv)
    os.makedirs(args.out, exist_ok=True)

    reset_scene()
    coll = bpy.data.collections.new("Campfire")
    bpy.context.scene.collection.children.link(coll)
    log_angles = stone_ring(coll, mat_river_stone())
    firewood(coll, mat_firewood(), log_angles)
    ash_bed(coll, mat_ash_bed())
    coals(coll, mat_coal())

    ob = join_all(coll)
    unwrap(ob)
    albedo = bake(ob, args.size, "DIFFUSE", {"COLOR"})
    emit = bake(ob, args.size, "EMIT")
    # Embers keep their glow in the albedo: screen-add the emission (soft-clipped) over the diffuse colour.
    glow = 1.0 - np.exp(-0.55 * emit[..., :3])
    rgb = 1.0 - (1.0 - albedo[..., :3]) * (1.0 - glow)
    if args.save_blend:
        bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(args.save_blend))
    save_png(np.clip(rgb, 0.0, 1.0), os.path.join(os.path.abspath(args.out), f"{NAME}.png"), args.size)
    obj_path = export(ob, args.out)

    tris = sum(len(p.vertices) - 2 for p in ob.data.polygons)
    bb = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    span = [max(v[i] for v in bb) - min(v[i] for v in bb) for i in range(3)]
    print(f"{NAME}: {len(ob.data.vertices)} vertices, {tris} triangles, "
          f"{span[0]:.2f} x {span[1]:.2f} m, {span[2]:.2f} m tall -> {obj_path}")


if __name__ == "__main__":
    main()
