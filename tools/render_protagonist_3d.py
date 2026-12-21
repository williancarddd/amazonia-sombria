#!/usr/bin/env python3
"""Render the 3D paper-doll protagonist into raw per-layer frames. Runs INSIDE Blender 4.5 LTS.

Contract: docs/adr/0001-protagonista-paper-doll-3d.md (clips, layers, sockets, sheet layout).
Pack the output with tools/pack_protagonist_layers.py.

    ~/Applications/blender-4.5.17-linux-x64/blender -b --factory-startup \
        --python tools/render_protagonist_3d.py -- --out /tmp/raw --variant neutral --items itauba_club \
        [--clips idle,run,attack_swing] [--save-blend /tmp/scene.blend]

Sources (CC0, Quaternius): UAL1 Standard (skeleton + 43 actions) and the Universal Base Characters
Superhero_Male body, both on the same 65-bone rig, so the actions drive the body directly.

Output: <out>/<layer>/<clip>_<dir>_<i>.png (straight alpha, RES x RES*cos(pitch)) + <out>/manifest.json.
Layers: "body" (body + base outfit + paint variant) and "item_<item_id>" for every requested item. An item
layer is rendered with the body as holdout, so whatever is behind the body is already cut out and the game
only has to stack layers in a fixed order (body -> outfit -> talisman -> weapon).
"""
import argparse
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree
from mathutils.geometry import intersect_point_line
from mathutils.kdtree import KDTree

UAL_GLB = 'content-src/art/incoming/quaternius_ual1/UAL1_Standard.glb'
BODY_GLTF = 'content-src/art/incoming/quaternius_ubc/Base Characters/Godot - UE/Superhero_Male_FullBody.gltf'

PITCH_DEG = 35.0          # matches the existing sheets' view_pitch_deg (spec §8.22: |pitch - phi| <= 5)
CELL_M = 3.0              # render frame width in metres (the packer scales the figure to 112 px)
FEET_Y = 0.82             # ground point as a fraction of the render height
RES = 768
TARGET_H = 1.75
DIRS = (('s', 0), ('se', 45), ('e', 90), ('ne', 135), ('n', 180))
SKIN_TARGET = (204, 134, 92)          # medium-brown (L1), sRGB, before toon shading
HEAD_SCALE = 1.23                     # youthful head proportion from approved refinement option 02
PAINT_SCALE = 1.44                    # improve official markings' readability at the 112 px runtime height
SLIM_F = (('spine', 0.711), ('pelvis', 0.745), ('clavicle', 0.711), ('upperarm', 0.677), ('lowerarm', 0.711),
          ('thigh', 0.711), ('calf', 0.728), ('neck', 0.86))

# Contract clip table (ADR 0001 §3). sheet: base 128 px cells / action 192 px cells. impact: frame index of the
# "impact" event; the frame sampling puts that index on the fastest hand movement of the source action.
CLIPS = {
    'idle':          dict(sheet='base',   actions=['Idle_Loop'],          frames=4, fps=6,  loop=True,  impact=None),
    'run':           dict(sheet='base',   actions=['Jog_Fwd_Loop'],       frames=6, fps=10, loop=True,  impact=None),
    'dodge':         dict(sheet='base',   actions=['Roll'],               frames=4, fps=12, loop=False, impact=None),
    'hurt':          dict(sheet='base',   actions=['Hit_Chest'],          frames=2, fps=8,  loop=False, impact=None),
    'death':         dict(sheet='base',   actions=['Death01'],            frames=6, fps=8,  loop=False, impact=None),
    'attack_swing':  dict(sheet='action', actions=['Sword_Attack'],       frames=6, fps=12, loop=False, impact=3),
    'attack_thrust': dict(sheet='action', actions=['Punch_Jab'],          frames=6, fps=12, loop=False, impact=3),
    'attack_claws':  dict(sheet='action', actions=['Punch_Jab', 'Punch_Cross'], frames=6, fps=12, loop=False, impact=3),
    # Scripted: idle stance + IK arms holding the blowgun at the mouth; inhale, blow on frame 3, recover (BLOW_KEYS).
    'attack_blowgun':dict(sheet='action', actions=['Idle_Loop'], frames=6, fps=12, loop=False, impact=3, script='blowgun'),
    'cast':          dict(sheet='action', actions=['Spell_Simple_Shoot'], frames=6, fps=12, loop=False, impact=3),
    # Two-handed aim (ranged staff, D40): the weapon points where the character faces, rises into aim, kicks up on the
    # release (frame 3) and settles (AIM_TILT_KEYS).
    'attack_point':  dict(sheet='action', actions=['Pistol_Shoot'],       frames=6, fps=12, loop=False, impact=3),
}


def parse_args():
    p = argparse.ArgumentParser()
    p.add_argument('--out', required=True)
    p.add_argument('--variant', default='neutral')
    p.add_argument('--items', default='')
    p.add_argument('--clips', default=','.join(CLIPS))
    p.add_argument('--save-blend', default='')
    p.add_argument('--items-only', action='store_true')
    return p.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])


ARGS = parse_args()
bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.context.scene


def import_gltf(path):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=os.path.abspath(path))
    return [o for o in bpy.data.objects if o not in before]


# ---------------------------------------------------------------------------------------------- scene setup
_new = import_gltf(BODY_GLTF)
arm = next(o for o in _new if o.type == 'ARMATURE')
_meshes = [o for o in _new if o.type == 'MESH' and o.parent is not None]
for o in [o for o in _new if o.type == 'MESH' and o.parent is None]:
    bpy.data.objects.remove(o)                                    # the kit's preview sphere
body = max(_meshes, key=lambda o: len(o.data.vertices))
extras = [o for o in _meshes if o is not body]                    # eyes, eyebrows
arm.name = 'Rig'
for o in import_gltf(UAL_GLB):                                    # keep only the actions
    if o.type == 'MESH':
        bpy.data.objects.remove(o)
    elif o.type == 'ARMATURE':
        o.name = 'UAL'
        for t in o.animation_data.nla_tracks:
            t.mute = True
arm.animation_data_create()
arm.data.pose_position = 'REST'
bpy.context.view_layer.update()


def srgb(c):
    return tuple(((v / 255 + 0.055) / 1.055) ** 2.4 for v in c) + (1.0,)


def make_mat(name, rgb, stripes=None, image=None, tint=None, stripe_dir='X'):
    """Painterly toon look: sun light through an eased 3-tone ramp, times the base colour, edges darkened."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    for n in list(nt.nodes):
        if n.type != 'OUTPUT_MATERIAL':
            nt.nodes.remove(n)
    out = nt.nodes['Material Output']
    diff = nt.nodes.new('ShaderNodeBsdfDiffuse')
    s2r = nt.nodes.new('ShaderNodeShaderToRGB')
    ramp = nt.nodes.new('ShaderNodeValToRGB')
    ramp.color_ramp.interpolation = 'EASE'
    e = ramp.color_ramp.elements
    e[0].position = 0.08; e[0].color = (0.30, 0.27, 0.30, 1)
    e[1].position = 0.55; e[1].color = (1.0, 0.97, 0.92, 1)
    e.new(0.30).color = (0.62, 0.58, 0.58, 1)
    if image is not None:
        tex = nt.nodes.new('ShaderNodeTexImage'); tex.image = image
        tmix = nt.nodes.new('ShaderNodeMix'); tmix.data_type = 'RGBA'; tmix.blend_type = 'MULTIPLY'
        tmix.inputs['Factor'].default_value = 1.0
        nt.links.new(tex.outputs['Color'], tmix.inputs['A'])
        tmix.inputs['B'].default_value = tint
        col = tmix.outputs['Result']
    else:
        base = nt.nodes.new('ShaderNodeRGB'); base.outputs[0].default_value = srgb(rgb)
        col = base.outputs[0]
    if stripes:
        tc = nt.nodes.new('ShaderNodeTexCoord')
        wave = nt.nodes.new('ShaderNodeTexWave')
        wave.bands_direction = stripe_dir
        wave.inputs['Scale'].default_value = stripes
        wave.inputs['Distortion'].default_value = 4.0
        smix = nt.nodes.new('ShaderNodeMix'); smix.data_type = 'RGBA'; smix.blend_type = 'MULTIPLY'
        smix.inputs['Factor'].default_value = 0.3
        nt.links.new(col, smix.inputs['A'])
        nt.links.new(tc.outputs['Object'], wave.inputs['Vector'])
        nt.links.new(wave.outputs['Color'], smix.inputs['B'])
        col = smix.outputs['Result']
    shade = nt.nodes.new('ShaderNodeMix'); shade.data_type = 'RGBA'; shade.blend_type = 'MULTIPLY'
    shade.inputs['Factor'].default_value = 1.0
    nt.links.new(diff.outputs[0], s2r.inputs[0])
    nt.links.new(s2r.outputs['Color'], ramp.inputs['Fac'])
    nt.links.new(col, shade.inputs['A'])
    nt.links.new(ramp.outputs['Color'], shade.inputs['B'])
    lw = nt.nodes.new('ShaderNodeLayerWeight'); lw.inputs['Blend'].default_value = 0.35
    edge = nt.nodes.new('ShaderNodeMix'); edge.data_type = 'RGBA'; edge.blend_type = 'MULTIPLY'
    nt.links.new(lw.outputs['Facing'], edge.inputs['Factor'])
    nt.links.new(shade.outputs['Result'], edge.inputs['A'])
    edge.inputs['B'].default_value = (0.55, 0.5, 0.5, 1)
    emit = nt.nodes.new('ShaderNodeEmission')
    nt.links.new(edge.outputs['Result'], emit.inputs['Color'])
    nt.links.new(emit.outputs[0], out.inputs['Surface'])
    return m


MAT = {
    'hair': make_mat('hair', (54, 40, 33)),
    'fiber': make_mat('fiber', (160, 112, 60), stripes=90.0),
    'bark': make_mat('bark', (206, 180, 136), stripes=25.0),
    'cotton': make_mat('cotton', (196, 178, 140)),
    'woven': make_mat('woven', (192, 152, 92), stripes=40.0),
    'bone': make_mat('bone', (226, 214, 184)),
    'vine': make_mat('vine', (70, 72, 36)),
    'paint': make_mat('paint', (18, 22, 34)),
    'eye': make_mat('eye', (18, 12, 10)),
    'wood': make_mat('wood', (62, 36, 22), stripes=30.0),
}

# ---------------------------------------------------------------------------------------------- skin + shaping
skin_img = None
for m in body.data.materials:
    for n in (m.node_tree.nodes if m and m.use_nodes else []):
        if n.type == 'TEX_IMAGE' and n.image and not any(k in n.image.name for k in ('Normal', 'Rough')):
            skin_img = n.image
px = np.empty(skin_img.size[0] * skin_img.size[1] * 4, np.float32)
skin_img.pixels.foreach_get(px)
px = px.reshape(-1, 4)[:, :3]
skinlike = px[(px[:, 0] > 0.15) & (px[:, 0] > px[:, 1] * 1.15) & (px[:, 1] > px[:, 2])]
tint = tuple((np.array(srgb(SKIN_TARGET)[:3]) / np.maximum(skinlike.mean(axis=0), 1e-3)).tolist()) + (1.0,)
MAT['skin'] = make_mat('skin', None, image=skin_img, tint=tint)
body.data.materials.clear(); body.data.materials.append(MAT['skin'])
for p in body.data.polygons:
    p.material_index = 0
for o in extras:
    o.data.materials.clear()
    o.data.materials.append(MAT['eye'] if 'Eye' in o.name and 'brow' not in o.name.lower() else MAT['hair'])

group_names = {g.index: g.name for g in body.vertex_groups}
bones = arm.data.bones
bh = lambda n: arm.matrix_world @ bones[n].head_local
bt = lambda n: arm.matrix_world @ bones[n].tail_local
pivot = bh('Head')

for ob in [body] + extras:
    names = {g.index: g.name for g in ob.vertex_groups}
    for v in ob.data.vertices:
        wh = sum(g.weight for g in v.groups if names[g.group] == 'Head')
        if wh > 0:
            v.co = pivot + (v.co - pivot) * (1 + (HEAD_SCALE - 1) * wh)
    ob.data.update()

# Pull each vertex towards its bones' axes: a lean 16-17 year old instead of the kit's superhero build.
for v in body.data.vertices:
    acc = Vector()
    for g in v.groups:
        name = group_names[g.group]
        f = next((f for k, f in SLIM_F if name.startswith(k)), 1.0)
        if f >= 1.0 or g.weight <= 0:
            continue
        c, t = intersect_point_line(v.co, bones[name].head_local, bones[name].tail_local)
        c = bones[name].head_local if t < 0 else bones[name].tail_local if t > 1 else c
        acc += (c - v.co) * (1 - f) * g.weight
    v.co = v.co + acc / (sum(g.weight for g in v.groups) or 1.0)
body.data.update()

body_verts = [body.matrix_world @ v.co for v in body.data.vertices]
body_weights = [{group_names[g.group]: g.weight for g in v.groups} for v in body.data.vertices]
kd = KDTree(len(body_verts))
for i, p in enumerate(body_verts):
    kd.insert(p, i)
kd.balance()
bvh = BVHTree.FromPolygons(body_verts, [tuple(p.vertices) for p in body.data.polygons])
BODY_TOP = max(p.z for p in body_verts)


# ---------------------------------------------------------------------------------------------- mesh helpers
def cross_section(z, groups, band=0.02):
    pts = [p for p, w in zip(body_verts, body_weights) if abs(p.z - z) < band and w and max(w, key=w.get) in groups]
    xs = [p.x for p in pts]; ys = [p.y for p in pts]
    return (min(xs), max(xs), min(ys), max(ys))


def new_obj(name, bm, mat):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    me.materials.append(mat)
    ob = bpy.data.objects.new(name, me)
    sc.collection.objects.link(ob)
    ob.parent = arm
    return ob


def rig_rigid(ob, weights):
    for g, w in weights.items():
        vg = ob.vertex_groups.get(g) or ob.vertex_groups.new(name=g)
        vg.add(range(len(ob.data.vertices)), w, 'REPLACE')
    ob.modifiers.new('arm', 'ARMATURE').object = arm


def rig_from_body(ob, k=4):
    """Copy skin weights from the nearest body vertices (inverse-distance blend)."""
    acc = []
    for v in ob.data.vertices:
        p = ob.matrix_world @ v.co
        tot = {}; wsum = 0.0
        for (_, idx, d) in kd.find_n(p, k):
            f = 1.0 / max(d, 1e-4)
            wsum += f
            for g, w in body_weights[idx].items():
                tot[g] = tot.get(g, 0.0) + w * f
        acc.append({g: w / wsum for g, w in tot.items()})
    for i, ws in enumerate(acc):
        for g, w in ws.items():
            if w >= 0.02:
                (ob.vertex_groups.get(g) or ob.vertex_groups.new(name=g)).add([i], w, 'REPLACE')
    ob.modifiers.new('arm', 'ARMATURE').object = arm


def ring_strip(center, u, v, ru, rv, width, rows=3, segs=64):
    """Closed band: ellipse in the (u, v) plane, extruded +-width/2 along u x v."""
    n = u.cross(v).normalized()
    bm = bmesh.new(); grid = []
    for r in range(rows):
        off = (r / (rows - 1) - 0.5) * width
        grid.append([bm.verts.new(center + u * (ru * math.cos(2 * math.pi * s / segs))
                                  + v * (rv * math.sin(2 * math.pi * s / segs)) + n * off) for s in range(segs)])
    for r in range(rows - 1):
        for s in range(segs):
            bm.faces.new((grid[r][s], grid[r][(s + 1) % segs], grid[r + 1][(s + 1) % segs], grid[r + 1][s]))
    return bm


def shrink_onto_body(ob, offset):
    for v in ob.data.vertices:
        loc, nrm, _, _ = bvh.find_nearest(ob.matrix_world @ v.co)
        v.co = ob.matrix_world.inverted() @ (loc + nrm * offset)


def solidify(ob, t):
    m = ob.modifiers.new('solid', 'SOLIDIFY'); m.thickness = t; m.offset = 1.0


def deform_first(ob):
    ob.modifiers.move(next(k for k, m in enumerate(ob.modifiers) if m.type == 'ARMATURE'), 0)


def lathe(name, profile, mat, segs=16):
    """Solid of revolution along +Z: profile = [(height, radius), ...] from butt to tip."""
    bm = bmesh.new(); rings = []
    for (h, r) in profile:
        rings.append([bm.verts.new(Vector((r * math.cos(2 * math.pi * s / segs), r * math.sin(2 * math.pi * s / segs), h)))
                      for s in range(segs)])
    for a, b in zip(rings, rings[1:]):
        for s in range(segs):
            bm.faces.new((a[s], a[(s + 1) % segs], b[(s + 1) % segs], b[s]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    return new_obj(name, bm, mat)


# ---------------------------------------------------------------------------------------------- base outfit (body layer)
hp_ = [p for p, w in zip(body_verts, body_weights) if w and max(w, key=w.get) == 'Head']
hlo = Vector((min(p.x for p in hp_), min(p.y for p in hp_), min(p.z for p in hp_)))
hhi = Vector((max(p.x for p in hp_), max(p.y for p in hp_), max(p.z for p in hp_)))
hc, hsz = (hlo + hhi) / 2, hhi - hlo
hz = lambda u: hlo.z + (hhi.z - hlo.z) * u

# Chin-length straight black hair with a ragged fringe (rigid on Head).
bm = bmesh.new()
bmesh.ops.create_uvsphere(bm, u_segments=40, v_segments=24, radius=1.0)
for vt in bm.verts:
    vt.co = Vector((vt.co.x * hsz.x * 0.60, vt.co.y * hsz.y * 0.58, vt.co.z * hsz.z * 0.56)) + hc + Vector((0, 0.010, 0.018))
bmesh.ops.delete(bm, geom=[vt for vt in bm.verts if (vt.co.z < hz(0.72) and vt.co.y < hc.y - hsz.y * 0.10)
                           or vt.co.z < hz(0.20)], context='VERTS')
for k, vt in enumerate([vt for vt in bm.verts if any(e.is_boundary for e in vt.link_edges)]):
    if k % 2:
        continue
    down = Vector((0, -0.25 if vt.co.y < hc.y else 0.15, -1)).normalized()
    side = Vector((1, 0, 0)) if abs(vt.co.x - hc.x) < hsz.x * 0.25 else Vector((0, 1, 0))
    bm.faces.new((bm.verts.new(vt.co + side * 0.012), bm.verts.new(vt.co - side * 0.012),
                  bm.verts.new(vt.co + down * (0.03 + 0.02 * ((k * 7919) % 5) / 4))))
hair = new_obj('hair', bm, MAT['hair'])
tex = bpy.data.textures.new('hair_noise', 'CLOUDS'); tex.noise_scale = 0.04
disp = hair.modifiers.new('lumps', 'DISPLACE'); disp.texture = tex; disp.strength = 0.018; disp.texture_coords = 'OBJECT'
solidify(hair, 0.012)
rig_rigid(hair, {'Head': 1.0})

# Palm-fibre wrap skirt, waist -> mid-thigh.
thigh_len = (bh('thigh_l') - bt('thigh_l')).length
TOP_Z = bh('pelvis').z + 0.118                     # covers the kit's underwear waistband
HEM_Z = bh('thigh_l').z - 0.69 * thigh_len
x0, x1, y0, y1 = cross_section(TOP_Z, {'pelvis', 'spine_01'})
tx, ty, tcy = (x1 - x0) / 2 + 0.022, (y1 - y0) / 2 + 0.026, (y0 + y1) / 2
x0, x1, y0, y1 = cross_section(HEM_Z, {'thigh_l', 'thigh_r'})
bx, by, bcy = (x1 - x0) / 2 + 0.07, (y1 - y0) / 2 + 0.08, (y0 + y1) / 2
RINGS, SEGS = 7, 48
bm = bmesh.new(); grid = []
for r in range(RINGS):
    t = r / (RINGS - 1)
    z = TOP_Z + (HEM_Z - TOP_Z) * t
    rx = tx + (bx - tx) * t ** 0.8; ry = ty + (by - ty) * t ** 0.8; cy = tcy + (bcy - tcy) * t
    grid.append([bm.verts.new(Vector((rx * math.cos(2 * math.pi * s / SEGS), cy + ry * math.sin(2 * math.pi * s / SEGS),
                                      z - (0.018 * (1 + math.sin(2 * math.pi * s / SEGS * 23.0)) if r == RINGS - 1 else 0.0))))
                 for s in range(SEGS)])
for r in range(RINGS - 1):
    for s in range(SEGS):
        bm.faces.new((grid[r][s], grid[r][(s + 1) % SEGS], grid[r + 1][(s + 1) % SEGS], grid[r + 1][s]))
skirt = new_obj('skirt', bm, MAT['fiber'])
solidify(skirt, 0.008)
for g in ('pelvis', 'thigh_l', 'thigh_r'):
    skirt.vertex_groups.new(name=g)
for v in skirt.data.vertices:
    t = max(0.0, min(1.0, (TOP_Z - v.co.z) / (TOP_Z - HEM_Z)))
    side = max(0.0, min(1.0, (v.co.x + 0.06) / 0.12))          # 0 = right leg (-X), 1 = left leg (+X)
    leg = 0.75 * t ** 1.3
    skirt.vertex_groups['pelvis'].add([v.index], 1.0 - leg, 'REPLACE')
    skirt.vertex_groups['thigh_l'].add([v.index], leg * side, 'REPLACE')
    skirt.vertex_groups['thigh_r'].add([v.index], leg * (1.0 - side), 'REPLACE')
skirt.modifiers.new('arm', 'ARMATURE').object = arm
deform_first(skirt)

# Braided cotton belt and the woven side bag on the front-left hip (+X = character's left, -Y = front).
belt = new_obj('belt', ring_strip(Vector((0, tcy, TOP_Z - 0.012)), Vector((1, 0, 0)), Vector((0, 1, 0)),
                                  tx + 0.006, ty + 0.006, 0.026), MAT['cotton'])
solidify(belt, 0.008); rig_from_body(belt); deform_first(belt)
bm = bmesh.new(); bmesh.ops.create_cube(bm, size=1.0)
bmesh.ops.bevel(bm, geom=list(bm.edges), offset=0.25, segments=3, affect='EDGES')
bag_z = TOP_Z - 0.11
bt_ = max(0.0, min(1.0, (TOP_Z - bag_z) / (TOP_Z - HEM_Z)))
ang = math.radians(-50)
bag_c = (Vector(((tx + (bx - tx) * bt_ ** 0.8) * math.cos(ang), tcy + (ty + (by - ty) * bt_ ** 0.8) * math.sin(ang), bag_z))
         + Vector((math.cos(ang), math.sin(ang), 0)) * 0.035)
rot = Matrix.Rotation(ang, 3, 'Z')
for vt in bm.verts:
    vt.co = rot @ Vector((vt.co.x * 0.05, vt.co.y * 0.10, vt.co.z * 0.11)) + bag_c
rig_rigid(new_obj('bag', bm, MAT['woven']), {'pelvis': 0.7, 'thigh_l': 0.3})

# Undyed bark-cloth band from the right shoulder to the left hip.
sh = Vector((bh('upperarm_r').x + 0.03, 0.0, bt('spine_03').z + 0.022))
hp = Vector((bh('thigh_l').x + 0.06, 0.0, bh('pelvis').z + 0.113))
band = new_obj('band', ring_strip((sh + hp) / 2, (hp - sh).normalized(), Vector((0, 1, 0)),
                                  (hp - sh).length / 2 + 0.03, 0.17, 0.115, rows=7, segs=96), MAT['bark'])
shrink_onto_body(band, 0.016)
solidify(band, 0.006); rig_from_body(band); deform_first(band)

# Amulet of Bone-and-Vine (story clue, always worn): cord + carved bone pendant tied with vine.
cord_c = Vector((0, bh('neck_01').y + 0.02, bh('neck_01').z + 0.012))
cv = Vector((0, math.cos(math.radians(35)), math.sin(math.radians(35))))
cord = new_obj('cord', ring_strip(cord_c, Vector((1, 0, 0)), cv, 0.09, 0.12, 0.006, rows=2, segs=48), MAT['vine'])
shrink_onto_body(cord, 0.006); rig_from_body(cord)
hit, _, _, _ = bvh.ray_cast(Vector((0, -0.5, (cord_c - cv * 0.12).z - 0.045)), Vector((0, 1, 0)))
bm = bmesh.new(); bmesh.ops.create_cone(bm, cap_ends=True, segments=10, radius1=0.014, radius2=0.010, depth=0.05)
for vt in bm.verts:
    vt.co = vt.co + hit + Vector((0, -0.012, 0))
rig_rigid(new_obj('pendant', bm, MAT['bone']), {'spine_03': 1.0})
PENDANT = hit.copy()            # outfits must leave the amulet (story clue, L1) uncovered
rig_rigid(new_obj('pendant_vine', ring_strip(hit + Vector((0, -0.012, 0.008)), Vector((1, 0, 0)), Vector((0, 1, 0)),
                                             0.015, 0.015, 0.008, rows=2, segs=16), MAT['vine']), {'spine_03': 1.0})

# ---------------------------------------------------------------------------------------------- body paint (L1 neutral, L2 paths)
# Marks are sized to read at 112 px: blocks and wide bands, strokes >= 1.6 cm, dots >= 1.1 cm radius.
def stroke(name, pts, width, mat, offset=0.0035):
    """Ribbon painted on the body surface through `pts` (each projected to the nearest surface point)."""
    width *= PAINT_SCALE
    proj = [bvh.find_nearest(p)[:2] for p in pts]
    bm = bmesh.new(); rows = []
    for i, (loc, nrm) in enumerate(proj):
        a = proj[max(i - 1, 0)][0]; b = proj[min(i + 1, len(proj) - 1)][0]
        side = (b - a).normalized().cross(nrm).normalized() * (width / 2)
        rows.append((bm.verts.new(loc + nrm * offset + side), bm.verts.new(loc + nrm * offset - side)))
    for (a1, b1), (a2, b2) in zip(rows, rows[1:]):
        bm.faces.new((a1, b1, b2, a2))
    ob = new_obj(name, bm, mat); rig_from_body(ob)
    return ob


def dot(name, p, radius, mat, offset=0.004, segs=10):
    radius *= PAINT_SCALE
    loc, nrm = bvh.find_nearest(p)[:2]
    u = nrm.orthogonal().normalized(); v = nrm.cross(u)
    bm = bmesh.new(); c = bm.verts.new(loc + nrm * offset)
    ring = [bm.verts.new(loc + nrm * offset + (u * math.cos(2 * math.pi * k / segs) + v * math.sin(2 * math.pi * k / segs)) * radius)
            for k in range(segs)]
    for k in range(segs):
        bm.faces.new((c, ring[k], ring[(k + 1) % segs]))
    ob = new_obj(name, bm, mat); rig_from_body(ob)
    return ob


def band(name, bone, t0, t1, mat, radius=0.11, offset=0.003):
    """Wide paint block wrapped around a limb between t0 and t1 of the bone."""
    span = t1 - t0
    if span <= 0.15:
        mid = (t0 + t1) / 2
        t0, t1 = mid - span * PAINT_SCALE / 2, mid + span * PAINT_SCALE / 2
    h, t = bh(bone), bt(bone)
    axis = (t - h).normalized()
    u = axis.orthogonal().normalized(); v = axis.cross(u)
    ob = new_obj(name, ring_strip(h.lerp(t, (t0 + t1) / 2), u, v, radius, radius, (t1 - t0) * (t - h).length, rows=6, segs=40), mat)
    shrink_onto_body(ob, offset); rig_from_body(ob)
    return ob


def limb_pts(bone_a, bone_b, side_dir, n=16, wave=0.0, waves=3, t0=0.06, t1=0.94):
    """Points along two consecutive limb bones, pushed toward `side_dir` (stroke() projects them on the skin)."""
    a, m, b = bh(bone_a), bt(bone_a), bt(bone_b)
    axis = (b - a).normalized(); perp = axis.cross(side_dir).normalized()
    pts = []
    for i in range(n):
        s = t0 + (t1 - t0) * i / (n - 1)
        p = a.lerp(m, s * 2) if s < 0.5 else m.lerp(b, (s - 0.5) * 2)
        pts.append(p + side_dir.normalized() * 0.12 + perp * wave * math.sin(s * waves * 2 * math.pi))
    return pts


def surface_point(x, z, back=False):
    hit = bvh.ray_cast(Vector((x, 0.6 if back else -0.6, z)), Vector((0, -1 if back else 1, 0)))[0]
    return hit if hit is not None else Vector((x, 0, z))


JEN = MAT['paint']                                   # jenipapo blue-black
OCHRE = make_mat('paint_ochre', (190, 116, 52))
CLAY = make_mat('paint_white_clay', (236, 232, 218))
ASH = make_mat('paint_ash', (200, 196, 186))
URUCUM = make_mat('paint_urucum', (184, 50, 28))
CHEST_TOP, CHEST_BOT = bt('spine_03').z - 0.06, TOP_Z + 0.04
FRONT_ARM = Vector((0, -1, 0.35))
v_ = ARGS.variant
if v_ == 'neutral':                                  # L1: faint lines on forearms and shins only
    for bone in ('lowerarm_l', 'lowerarm_r'):
        for t in (0.38, 0.60):
            band(f'paint_{bone}_{t}', bone, t - 0.03, t + 0.03, JEN, radius=0.09, offset=0.0025)
    for bone in ('calf_l', 'calf_r'):
        for t in (0.38, 0.54):
            band(f'paint_{bone}_{t}', bone, t - 0.02, t + 0.02, JEN, radius=0.10, offset=0.0025)
elif v_ == 'stone_ochre':                            # wide solid blocks on shoulders and forearms, ochre clay on shins
    for s in ('l', 'r'):
        band(f'stone_fore_{s}', f'lowerarm_{s}', 0.22, 0.88, JEN)
        band(f'stone_shoulder_{s}', f'upperarm_{s}', 0.02, 0.42, JEN, radius=0.13)
        band(f'stone_shin_{s}', f'calf_{s}', 0.28, 0.82, OCHRE)
elif v_ == 'seasons_blue':                           # wavy vertical rain lines on arms and chest + white clay dots
    for k, x in enumerate((-0.10, -0.035, 0.03, 0.095)):
        pts = [surface_point(x + 0.01 * math.sin(i / 11 * 6 * math.pi), CHEST_TOP + (CHEST_BOT - CHEST_TOP) * i / 11) for i in range(12)]
        stroke(f'rain_chest_{k}', pts, 0.02, JEN)
    for s in ('l', 'r'):
        for k, side in enumerate((FRONT_ARM, Vector((0, -0.3, 1)))):
            stroke(f'rain_arm_{s}_{k}', limb_pts(f'upperarm_{s}', f'lowerarm_{s}', side, wave=0.012, waves=5), 0.018, JEN)
    for k, (x, dz) in enumerate([(-0.07, 0.0), (0.06, -0.03), (-0.01, -0.08), (0.11, -0.12), (-0.12, -0.15), (0.02, -0.19)]):
        dot(f'clay_{k}', surface_point(x, CHEST_TOP + dz), 0.017, CLAY)
    for s in ('l', 'r'):
        for k, t in enumerate((0.15, 0.55)):
            dot(f'clay_arm_{s}_{k}', bh(f'upperarm_{s}').lerp(bt(f'upperarm_{s}'), t) + Vector((0, 0, 0.12)), 0.017, CLAY)
elif v_ == 'flora_green':                            # leaf-vein lines down the arms + red urucum seed dots
    for s in ('l', 'r'):
        pts = limb_pts(f'upperarm_{s}', f'lowerarm_{s}', FRONT_ARM)
        stroke(f'vein_{s}', pts, 0.018, JEN)
        for k in range(2, len(pts) - 1, 2):
            axis = (pts[k + 1] - pts[k - 1]).normalized()
            perp = axis.cross(FRONT_ARM).normalized()
            for sgn in (1, -1):
                stroke(f'vein_{s}_{k}_{sgn}', [pts[k], pts[k] + axis * 0.03 + perp * 0.045 * sgn], 0.013, JEN)
        for k, t in enumerate((0.12, 0.3, 0.48, 0.66, 0.84)):
            dot(f'urucum_{s}_{k}', limb_pts(f'upperarm_{s}', f'lowerarm_{s}', Vector((0, 0, 1)), n=2, t0=t, t1=t)[0], 0.016, URUCUM)
            dot(f'urucum_front_{s}_{k}', limb_pts(f'upperarm_{s}', f'lowerarm_{s}', Vector((0, -1, 0)), n=2, t0=t + 0.08, t1=t + 0.08)[0], 0.016, URUCUM)
elif v_ == 'dead_ash':                               # ash-grey/white clay around the eyes and on forearms over black bands
    mask = [surface_point(hc.x + hsz.x * (i / 8 - 0.5) * 0.95, hz(0.53)) for i in range(9)]
    stroke('mourning_mask', mask, 0.055, ASH, offset=0.002)
    for s in ('l', 'r'):
        band(f'ash_fore_{s}', f'lowerarm_{s}', 0.14, 0.90, ASH)
        for k, (t0, t1) in enumerate(((0.30, 0.38), (0.62, 0.70))):
            band(f'ash_black_{s}_{k}', f'lowerarm_{s}', t0, t1, JEN, offset=0.0055)
elif v_ == 'animals_gold':                           # jaguar rosettes in jenipapo over urucum streaks: shoulders, back, thighs
    for s in ('l', 'r'):
        band(f'urucum_shoulder_{s}', f'upperarm_{s}', 0.0, 0.55, URUCUM, radius=0.13)
        band(f'urucum_thigh_{s}', f'thigh_{s}', 0.70, 0.97, URUCUM, radius=0.13)
        for k, t in enumerate((0.10, 0.28, 0.46)):
            for j, side in enumerate((Vector((0, -1, 0.5)), Vector((0, 0.4, 1)))):
                dot(f'spot_arm_{s}_{k}_{j}', bh(f'upperarm_{s}').lerp(bt(f'upperarm_{s}'), t) + side.normalized() * 0.12, 0.014, JEN, offset=0.006)
        for k, t in enumerate((0.76, 0.90)):
            for j, side in enumerate((Vector((0, -1, 0)), Vector((1 if s == 'l' else -1, 0, 0)))):
                dot(f'spot_thigh_{s}_{k}_{j}', bh(f'thigh_{s}').lerp(bt(f'thigh_{s}'), t) + side * 0.15, 0.014, JEN, offset=0.006)
    for k, (x, dz) in enumerate([(-0.09, -0.02), (0.08, -0.05), (-0.02, -0.11), (0.11, -0.16), (-0.12, -0.20)]):
        dot(f'urucum_back_{k}', surface_point(x, CHEST_TOP + dz, back=True), 0.026, URUCUM)
        dot(f'spot_back_{k}', surface_point(x, CHEST_TOP + dz, back=True), 0.013, JEN, offset=0.007)
else:
    raise SystemExit(f'unknown paint variant: {v_}')


# ---------------------------------------------------------------------------------------------- equipment items
def attach(ob, bone, local):
    """Parent `ob` rigidly to `bone`, placed at `local` (matrix in the bone's rest space)."""
    ob.parent = arm; ob.parent_type = 'BONE'; ob.parent_bone = bone
    ob.matrix_world = arm.matrix_world @ bones[bone].matrix_local @ local


def back_socket(length):
    """Diagonal across the back (head end over the right shoulder), for clubs/staffs/blowguns carried at rest."""
    zc = bh('spine_02').lerp(bt('spine_03'), 0.5).z
    hit, _, _, _ = bvh.ray_cast(Vector((0, 0.6, zc)), Vector((0, -1, 0)))
    axis = Vector((-math.sin(math.radians(32)), 0, math.cos(math.radians(32))))
    centre = Vector((0, hit.y + 0.045, zc))
    m = Matrix.Translation(centre - axis * (length / 2)) @ axis.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    return bones['spine_03'].matrix_local.inverted() @ (arm.matrix_world.inverted() @ m)


# Grips in the hand bone's rest space. Default = through the fist (clubs, staffs: bone local Z = index -> thumb);
# 'knuckles' = claws pointing past the knuckles; 'level' (spear) is handled in create_item().
ALONG = Matrix.Rotation(math.radians(-90), 4, 'X')                 # object +Z -> hand bone +Y (finger direction)


def hand_grip(spec):
    grip_at = spec.get('grip_at', 0.10)                             # metres from the butt to the hand
    if spec.get('grip') == 'knuckles':
        return Matrix.Translation(Vector((-0.005, 0.10, 0.0))) @ ALONG
    return Matrix.Translation(Vector((-0.025, 0.085, -grip_at)))


def lathe_part(profile, segs=16, origin=Vector(), axis=Vector((0, 0, 1)), sx=1.0):
    """Solid of revolution along `axis` from `origin`: profile = [(height, radius), ...]; sx < 1 flattens (blades)."""
    rot = axis.normalized().to_track_quat('Z', 'Y').to_matrix()

    def build(bm):
        rings = [[bm.verts.new(origin + rot @ Vector((r * sx * math.cos(2 * math.pi * s / segs), r * math.sin(2 * math.pi * s / segs), h)))
                  for s in range(segs)] for h, r in profile]
        for a, b in zip(rings, rings[1:]):
            for s in range(segs):
                bm.faces.new((a[s], a[(s + 1) % segs], b[(s + 1) % segs], b[s]))
    return build


def sphere_part(center, radii, segs=10):
    def build(bm):
        res = bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(4, segs // 2 + 2), radius=1.0)
        for v in res['verts']:
            v.co = Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2])) + center
    return build


def card_part(base, down, side, length, width):
    """Flat leaf/feather: a diamond hanging from `base` along `down`."""
    def build(bm):
        a = bm.verts.new(base)
        b = bm.verts.new(base + down * (length * 0.35) + side * (width / 2))
        c = bm.verts.new(base + down * length)
        d = bm.verts.new(base + down * (length * 0.35) - side * (width / 2))
        bm.faces.new((a, b, c, d))
    return build


def multi_obj(name, parts):
    """One object built from several (builder, material) parts."""
    bm = bmesh.new(); mats = []
    for build, mat in parts:
        n0 = len(bm.faces)
        build(bm)
        if mat not in mats:
            mats.append(mat)
        for f in list(bm.faces)[n0:]:
            f.material_index = mats.index(mat)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me); sc.collection.objects.link(ob); ob.parent = arm
    return ob


STONE = make_mat('basalt', (84, 84, 88))
DRIFT = make_mat('driftwood', (204, 190, 160), stripes=30.0)
PALM = make_mat('palm_wood', (74, 50, 30), stripes=30.0)
OBSIDIAN = make_mat('obsidian', (28, 26, 34))
FEATHER = make_mat('heron_feather', (172, 176, 178), stripes=60.0)
RIVER = make_mat('river_stone', (108, 126, 138))
RIVER_B = make_mat('river_stone_b', (122, 130, 124))
RIVER_C = make_mat('river_stone_c', (92, 106, 118))
FEATHER_TIP = make_mat('heron_feather_tip', (88, 92, 100), stripes=60.0)
HERON_DOWN = make_mat('heron_down', (200, 202, 202), stripes=80.0)
VINE_LEAF = make_mat('vine_leaf', (82, 104, 46))
IGAPO_WOOD = make_mat('igapo_wood', (54, 44, 34), stripes=35.0)
WATER_CRYSTAL = make_mat('water_crystal', (72, 198, 194))
PAXIUBA = make_mat('paxiuba_wood', (46, 28, 18), stripes=36.0)
URUCUM_CORD = make_mat('urucum_cord', (168, 48, 34))
COLD_ASH = make_mat('cold_ash_blade', (148, 158, 166))
HARPIA_TALON = make_mat('harpia_talon', (42, 40, 44))
HARPIA_WRAP = make_mat('harpia_wrap', (92, 62, 38))
RELIC_WOOD = make_mat('relic_wood', (58, 38, 24), stripes=30.0)
RELIC_GOLD = make_mat('relic_gold', (218, 174, 72))
RELIC_AMBER = make_mat('relic_amber', (242, 188, 76))


# ---------------------------------------------------------------------------------------------- weapons (L3, simple forms)
def build_itauba_club():
    return multi_obj('itauba_club', [(lathe_part([(0.00, 0.000), (0.00, 0.020), (0.02, 0.022), (0.04, 0.017), (0.30, 0.018), (0.45, 0.028),
                                                   (0.58, 0.045), (0.66, 0.050), (0.72, 0.042), (0.76, 0.020), (0.77, 0.000)]), MAT['wood'])])


def build_basalt_maul():
    return multi_obj('basalt_maul', [(lathe_part([(0, 0), (0, .018), (.48, .02), (.48, 0)]), MAT['wood']),
                                     (lathe_part([(.44, 0), (.44, .075), (.66, .075), (.66, 0)], segs=6), STONE)])


def build_storm_staff():
    """Tall pale driftwood staff topped with a knot of vine, river stones and grey heron feathers (L3).

    Detailed head (27/11/2026): the twisted, cracked driftwood splits into a four-prong claw (one prong snapped)
    gripping a river pebble; a vine knot lashes it, with leaves, tendrils and a hanging end; more pebbles sit in the
    wrap; grey heron feathers (notched, dark tips) and two tufts of down hang on fibre cords.
    One object, butt at the origin, +Z up, 1.42 m; deterministic (Perlin noise), so every call builds the same mesh.
    """
    L, SHAFT_TOP, SEG = 1.42, 1.381, 32
    Z = Vector((0, 0, 1))
    bm = bmesh.new()
    mats = []

    def smooth(a, b, x):
        t = max(0.0, min(1.0, (x - a) / (b - a)))
        return t * t * (3 - 2 * t)

    def angdiff(a, b):
        return (a - b + math.pi) % (2 * math.pi) - math.pi

    def radial(a):
        return Vector((math.cos(a), math.sin(a), 0))

    def tangent(a):
        return Vector((-math.sin(a), math.cos(a), 0))

    def nz(x, y, z):
        return noise.noise(Vector((x, y, z)))

    def finish(n0, mat):
        bm.faces.ensure_lookup_table()
        faces = [bm.faces[i] for i in range(n0, len(bm.faces))]
        bmesh.ops.recalc_face_normals(bm, faces=faces)
        if mat not in mats:
            mats.append(mat)
        for f in faces:
            f.material_index = mats.index(mat); f.smooth = True
        return faces

    # --- shaft: twisted, slightly bent driftwood with knots and broken cracks along the grain
    def center(h):
        t = h / L
        return Vector((0.020 * math.sin(math.pi * t * 1.05) + 0.005 * math.sin(h * 9.0 + 0.7),
                       0.009 * math.sin(h * 4.1 + 1.3) + 0.003 * math.sin(h * 13.0), h))

    profile = [(0.0, 0.010), (0.008, 0.015), (0.03, 0.0175), (0.5, 0.0185), (0.8, 0.0178), (1.1, 0.0165), (1.22, 0.0155),
               (1.27, 0.019), (1.31, 0.0215), (1.34, 0.019), (1.362, 0.015), (1.374, 0.010), (1.381, 0.004)]
    knots = [(0.18, 5.1, 0.0040, 0.020), (0.33, 1.2, 0.0060, 0.028), (0.84, 4.0, 0.0050, 0.024),
             (1.06, 2.4, 0.0045, 0.020), (1.24, 0.4, 0.0040, 0.020)]

    def base_r(h):
        for (h0, r0), (h1, r1) in zip(profile, profile[1:]):
            if h <= h1:
                return r0 + (r1 - r0) * smooth(h0, h1, h)
        return profile[-1][1]

    def shaft_radius(h, a):
        tw = a - h * 1.8
        gn = 0.07 + 0.20 * smooth(1.22, 1.33, h)
        r = base_r(h) * (1 + 0.06 * math.cos(2 * tw) + gn * nz(math.cos(a) * 1.4, math.sin(a) * 1.4, h * 7.0)
                         + 0.04 * nz(math.cos(a) * 4, math.sin(a) * 4, h * 25.0))
        for hk, ak, amp, sg in knots:
            r += amp * math.exp(-((h - hk) / sg) ** 2 - (angdiff(a, ak) / 0.55) ** 2)
        for g in (0.6, 2.1, 3.9, 5.2):
            presence = min(1.0, max(0.0, nz(h * 5.0, g * 3.0, 0.5) + 0.15) * 2.5)
            r -= 0.0016 * (0.5 + 0.8 * smooth(1.0, 1.3, h)) * presence * math.exp(-(angdiff(tw, g) / 0.12) ** 2)
        return max(r, 0.001)

    n0 = len(bm.faces)
    hs = [SHAFT_TOP * i / 150 for i in range(1, 150)]
    rings = [[bm.verts.new(center(h) + radial(2 * math.pi * s / SEG) * shaft_radius(h, 2 * math.pi * s / SEG))
              for s in range(SEG)] for h in hs]
    bot, top = bm.verts.new(center(0.0) - Z * 0.001), bm.verts.new(center(SHAFT_TOP) + Z * 0.001)
    for a_, b_ in zip(rings, rings[1:]):
        for s in range(SEG):
            bm.faces.new((a_[s], a_[(s + 1) % SEG], b_[(s + 1) % SEG], b_[s]))
    for s in range(SEG):
        bm.faces.new((rings[0][(s + 1) % SEG], rings[0][s], bot))
        bm.faces.new((rings[-1][s], rings[-1][(s + 1) % SEG], top))
    finish(n0, DRIFT)

    def tube(pts, radii, mat, segs=7):
        n0 = len(bm.faces)
        rings, prev_n = [], None
        for i, p in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            n = (prev_n - t * prev_n.dot(t)).normalized() if prev_n else t.orthogonal().normalized()
            prev_n = n
            b = t.cross(n)
            rings.append([bm.verts.new(p + (n * math.cos(2 * math.pi * s / segs) + b * math.sin(2 * math.pi * s / segs)) * radii[i])
                          for s in range(segs)])
        for a_, b_ in zip(rings, rings[1:]):
            for s in range(segs):
                bm.faces.new((a_[s], a_[(s + 1) % segs], b_[(s + 1) % segs], b_[s]))
        c0, c1 = bm.verts.new(pts[0]), bm.verts.new(pts[-1])
        for s in range(segs):
            bm.faces.new((rings[0][(s + 1) % segs], rings[0][s], c0))
            bm.faces.new((rings[-1][s], rings[-1][(s + 1) % segs], c1))
        return finish(n0, mat)

    # --- river pebbles
    def pebble(pos, rot, radii, mat, seed, flat_back=True):
        rt, rr, ru = radii
        n0 = len(bm.faces)
        verts = bmesh.ops.create_icosphere(bm, subdivisions=3, radius=1.0)['verts']
        sv = Vector((seed * 3.1, 1.7, 0.4))
        for v in verts:
            d = 1 + 0.13 * noise.noise(v.co * 1.1 + sv) + 0.04 * noise.noise(v.co * 3.0 + sv)
            y = v.co.y * (0.55 if (flat_back and v.co.y < 0) else 1.0)
            v.co = pos + rot @ (Vector((v.co.x * rt, y * rr, v.co.z * ru)) * d)
        return verts, finish(n0, mat)

    side_stones = [(1.292, 0.35, (0.017, 0.013, 0.021), RIVER), (1.305, 2.45, (0.015, 0.012, 0.019), RIVER_B),
                   (1.282, 4.35, (0.013, 0.011, 0.016), RIVER_C), (1.262, 1.50, (0.008, 0.007, 0.009), RIVER_C),
                   (1.318, 5.55, (0.009, 0.008, 0.010), RIVER)]
    stone_frames = []
    for i, (h, a, (rt, rr, ru), mat) in enumerate(side_stones):
        rot = Matrix((tangent(a), radial(a), Z)).transposed()
        pos = center(h) + radial(a) * (shaft_radius(h, a) * 0.80 + rr * 0.55)
        pebble(pos, rot, (rt, rr, ru), mat, i)
        stone_frames.append((h, a, pos, rot, (rt, rr, ru)))

    top_pos = center(1.400)
    top_rot = Matrix.Rotation(0.25, 3, 'X') @ Matrix.Rotation(0.6, 3, 'Z')
    tverts, tfaces = pebble(top_pos, top_rot, (0.021, 0.020, 0.018), RIVER, 9, flat_back=False)
    tidx = {v: i for i, v in enumerate(tverts)}
    top_bvh = BVHTree.FromPolygons([v.co.copy() for v in tverts], [[tidx[v] for v in f.verts] for f in tfaces])

    def top_hit(target, direction):
        loc, _, _, _ = top_bvh.ray_cast(target + direction * 0.1, -direction)
        return loc

    def stone_surface(h, a):
        """Distance from the staff axis to the outside of any side pebble along this ray (0 if none)."""
        best, C, u = 0.0, center(h), radial(a)
        for _, _, S, R, (rt, rr, ru) in stone_frames:
            RT = R.transposed()
            o, d = RT @ (C - S), RT @ u
            k = Vector((1 / (rt * 1.08), 1 / (rr * 1.08), 1 / (ru * 1.08)))
            o2, d2 = Vector((o.x * k.x, o.y * k.y, o.z * k.z)), Vector((d.x * k.x, d.y * k.y, d.z * k.z))
            A, B, Cc = d2.dot(d2), 2 * o2.dot(d2), o2.dot(o2) - 1
            disc = B * B - 4 * A * Cc
            if disc > 0:
                best = max(best, (-B + math.sqrt(disc)) / (2 * A))
        return best

    # --- driftwood claw: four gnarled, twisting prongs climbing around the top pebble (the last one snapped)
    for k, (a0, htop, rtip) in enumerate([(0.40, 1.416, 0.0026), (1.95, 1.412, 0.0028), (3.50, 1.408, 0.0026),
                                          (5.00, 1.392, 0.0050)]):
        pts, radii = [], []
        for i in range(48):
            t = i / 47
            h = 1.300 + (htop - 1.300) * t
            a = a0 + 0.95 * t
            rad = rtip + (0.0078 - rtip) * (1 - t) ** 0.7
            axis = Vector((top_pos.x, top_pos.y, h)) if h > 1.37 else center(h)
            hit = top_hit(axis, radial(a))
            stone_rho = (hit - axis).length if hit else 0.0
            wood_rho = (shaft_radius(h, a) - rad * 0.55) if h < SHAFT_TOP else 0.0
            rho = max(wood_rho, stone_rho + rad * 0.75 + 0.0008, 0.011 * (1 - t) + 0.008) + 0.0016 * nz(t * 7, k * 2.0, 0.1)
            pts.append(axis + radial(a) * rho)
            radii.append(rad * (1 + 0.14 * nz(t * 9, k, 3.3)))
        tube(pts, radii, DRIFT, segs=10)

    # --- vine knot: main wrap, a crossing wrap, lashing bands over the side pebbles, two strands over the top pebble
    vine, VR = MAT['vine'], 0.0042

    def helix(h0, h1, turns, a0, extra, n=240, direction=1):
        pts = []
        for i in range(n):
            t = i / (n - 1)
            h = h0 + (h1 - h0) * t
            a = a0 + direction * 2 * math.pi * turns * t
            pts.append(center(h) + radial(a) * (shaft_radius(h, a) + extra + 0.0012 * nz(t * 9, a0, 0.3)))
        return pts

    wrap = helix(1.248, 1.340, 3.2, 0.0, 0.0035)
    tube(wrap, [VR * (0.6 + 0.4 * smooth(0, 0.08, i / len(wrap)) * (1 - smooth(0.92, 1, i / len(wrap)))) for i in range(len(wrap))], vine)
    cross = helix(1.262, 1.330, 1.2, 1.9, 0.0075, direction=-1)
    tube(cross, [VR * 0.85] * len(cross), vine)
    for h, a, _, _, (rt, rr, ru) in stone_frames[:3]:
        for dz in (ru * 0.55, -ru * 0.50):
            pts = []
            for j in range(48):
                t = j / 47
                aa, hh = a + (t - 0.5) * 2.2, h + dz + 0.004 * (t - 0.5)
                pts.append(center(hh) + radial(aa) * max(shaft_radius(hh, aa) + 0.003, stone_surface(hh, aa) + 0.0022))
            tube(pts, [0.0026] * len(pts), vine, segs=6)
    for k, (a, tilt) in enumerate(((1.30, 0.50), (3.40, -0.42))):
        u, w = radial(a), (Z * math.cos(tilt) + tangent(a) * math.sin(tilt)).normalized()
        pts = []
        for i in range(64):
            t = i / 63
            phi = -0.85 + (math.pi + 1.7) * t
            v = (u * math.cos(phi) + w * math.sin(phi)).normalized()
            hit = top_hit(top_pos, v)
            pts.append(top_pos + v * (((hit - top_pos).length if hit else 0.021) + 0.0024 + 0.0009 * nz(t * 8, k, 1.1)))
        tube(pts, [0.0022 * (1 + 0.15 * math.sin(i / 63 * 9 + k)) for i in range(64)], vine)
    knot = []
    for i in range(60):
        t = i / 59
        a, h = 3.3 + 1.1 * math.sin(math.pi * t), 1.268 + 0.035 * t
        r = max(shaft_radius(h, a) + 0.006, stone_surface(h, a) + 0.004) + 0.010 * math.sin(math.pi * t)
        knot.append(center(h) + radial(a) * r)
    tube(knot, [VR * 1.1] * len(knot), vine)

    # --- flat blades (feathers, leaves) and fluffy down
    def vane(base, d, side, length, width, curl, seed, mat, shape, tip_mat=None, tip_from=0.80, jag=0.08,
             notches=(), asym=0.72, fold_k=0.16, N=40):
        d = d.normalized()
        side = (side - d * side.dot(d)).normalized()
        nrm = side.cross(d).normalized()
        n0 = len(bm.faces)
        rows, spine, tip_rows = [], [], []
        for i in range(N + 1):
            t = i / N
            c = base + d * (length * t) + nrm * (curl * length * t * t)
            spine.append(c)
            w = width * shape(t)
            jl, jr = 1 + jag * nz(t * 31, seed, 0.2), 1 + jag * nz(t * 31, seed, 5.7)
            for tn, sd, dep in notches:
                cut = 1 - dep * math.exp(-((t - tn) / 0.02) ** 2)
                jl, jr = (jl * cut, jr) if sd == 'l' else (jl, jr * cut)
            fold = nrm * (-fold_k * w)
            rows.append((bm.verts.new(c - side * (w * asym * jl) + fold), bm.verts.new(c), bm.verts.new(c + side * (w * jr) + fold), t))
        for (l0, c0, r0, t0), (l1, c1, r1, _) in zip(rows, rows[1:]):
            f1, f2 = bm.faces.new((l0, c0, c1, l1)), bm.faces.new((c0, r0, r1, c1))
            if tip_mat is not None and t0 >= tip_from:
                tip_rows += [f1, f2]
        finish(n0, mat)
        if tip_rows:
            if tip_mat not in mats:
                mats.append(tip_mat)
            for f in tip_rows:
                f.material_index = mats.index(tip_mat)
        return spine, nrm

    def feather_shape(t):
        if t < 0.12:
            return 0.05
        u = (t - 0.12) / 0.88
        return min(1.0, u / 0.22) ** 0.6 * math.sqrt(max(0.0, 1 - u ** 2.6))

    def leaf_shape(t):
        if t < 0.15:
            return 0.06
        return math.sin(math.pi * (((t - 0.15) / 0.85) ** 0.7)) ** 0.85

    def leaf(base, d, side, length, seed):
        vane(base, d, side, length, length * 0.30, 0.18, seed, VINE_LEAF, leaf_shape, jag=0.03, asym=1.0, fold_k=0.25, N=12)

    for k, f in enumerate((0.08, 0.27, 0.49, 0.71, 0.90)):
        i = int(f * (len(wrap) - 1))
        p = wrap[i]
        rad = p - center(p.z); rad.z = 0; rad.normalize()
        leaf(p, rad * 0.8 + (wrap[i + 1] - wrap[i - 1]).normalized() * 0.5 + Z * (0.45 if k % 2 else -0.35),
             Z.cross(rad), 0.029 + 0.003 * (k % 3), k * 1.7)
    for k, f in enumerate((0.42, 0.84)):                               # curly tendrils
        p = wrap[int(f * (len(wrap) - 1))]
        rad = p - center(p.z); rad.z = 0; rad.normalize()
        tng = rad.cross(Z)
        pts = [p + rad * (0.004 + 0.016 * t) + Z * (0.006 * t if k else -0.006 * t)
               + (tng * math.cos(4.2 * math.pi * t) + Z * math.sin(4.2 * math.pi * t)) * (0.007 * (1 - 0.7 * t)) - tng * 0.007
               for t in [j / 39 for j in range(40)]]
        tube(pts, [0.0011 * (1 - 0.5 * j / 39) for j in range(40)], vine, segs=5)
    p0 = knot[-1]                                                      # vine end hanging from the knot
    a_end = math.atan2(p0.y - center(p0.z).y, p0.x - center(p0.z).x)
    rad, tng = radial(a_end), tangent(a_end)
    hang = [p0 - Z * (0.105 * t) + rad * (0.013 * math.sin(math.pi * 0.8 * t)) + tng * (0.008 * math.sin(2 * math.pi * t))
            for t in [j / 29 for j in range(30)]]
    tube(hang, [0.0032 * (1 - 0.6 * j / 29) for j in range(30)], vine, segs=6)
    for k, t in enumerate((0.35, 0.65, 0.97)):
        leaf(hang[int(t * 29)], rad * 0.6 + tng * (0.7 if k % 2 else -0.7) - Z * 0.4, Z.cross(rad), 0.026 + 0.002 * k, 7 + k)

    for i, (h, a, drop, length, width, curl, notches) in enumerate([
            (1.256, 1.00, 0.040, 0.170, 0.026, 0.10, ((0.46, 'l', 0.65), (0.66, 'r', 0.5))),
            (1.258, 2.25, 0.028, 0.150, 0.023, -0.08, ((0.55, 'r', 0.6),)),
            (1.254, 5.30, 0.055, 0.125, 0.020, 0.07, ((0.40, 'l', 0.55), (0.72, 'l', 0.45)))]):
        rad, tng = radial(a), tangent(a)
        start = center(h) + rad * (shaft_radius(h, a) + 0.003)
        cord = [start + rad * (0.016 * math.sin(math.pi * 0.5 * k / 11)) - Z * (drop * k / 11) + tng * (0.004 * math.sin(math.pi * k / 11))
                for k in range(12)]
        tube(cord, [0.0019] * len(cord), MAT['fiber'], segs=5)
        d = (rad * 0.32 - Z + tng * (0.12 * (1 if i % 2 else -1))).normalized()
        spine, nrm = vane(cord[-1], d, tng, length, width, curl, i * 2.3, FEATHER, feather_shape, tip_mat=FEATHER_TIP, notches=notches)
        n_q = int(len(spine) * 0.9)
        tube([s + nrm * 0.0008 for s in spine[:n_q]], [0.0017 * (1 - 0.8 * j / len(spine)) for j in range(n_q)], MAT['bone'], segs=5)
        tube([cord[-1] - d * 0.002, cord[-1] + d * 0.012], [0.0028, 0.0026], MAT['fiber'], segs=6)

    for i, (h, a, length) in enumerate([(1.258, 0.20, 0.045), (1.256, 4.50, 0.040)]):    # tufts of heron down
        rad, tng = radial(a), tangent(a)
        base = center(h) + rad * (shaft_radius(h, a) + 0.004) - Z * 0.004
        d = (rad * 0.45 - Z + tng * 0.1).normalized()
        side = (tng - d * tng.dot(d)).normalized()
        nrm = side.cross(d).normalized()
        seed = 11 + i * 1.9
        tube([base + d * (length * j / 9) + nrm * (0.15 * length * (j / 9) ** 2) for j in range(10)],
             [0.0012 * (1 - 0.6 * j / 9) for j in range(10)], HERON_DOWN, segs=4)
        for j in range(14):
            t = 0.2 + 0.8 * j / 13
            p = base + d * (length * t) + nrm * (0.15 * length * t * t)
            for sgn in (-1, 1):
                q = nz(j * 0.7, sgn, seed)
                bd = (d * 0.55 + side * (sgn * 0.85) + nrm * (0.35 * q)).normalized()
                blen = length * 0.42 * (1 - 0.45 * t) * (1 + 0.3 * q)
                tube([p + bd * (blen * s / 5) + d * (blen * 0.35 * (s / 5) ** 2) + nrm * (0.006 * q * (s / 5) ** 2) for s in range(6)],
                     [0.0008 * (1 - 0.6 * s / 5) for s in range(6)], HERON_DOWN, segs=4)

    me = bpy.data.meshes.new('storm_staff'); bm.to_mesh(me); bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new('storm_staff', me); sc.collection.objects.link(ob); ob.parent = arm
    return ob


def build_obsidian_blade():
    return multi_obj('obsidian_blade', [(lathe_part([(0, 0), (0, .016), (.12, .016), (.12, 0)]), MAT['cotton']),
                                        (lathe_part([(.12, 0), (.12, .035), (.20, .038), (.38, 0)], sx=0.25), OBSIDIAN)])


def build_ancients_spear():
    return multi_obj('ancients_spear', [(lathe_part([(0, 0), (0, .014), (1.16, .016), (1.16, 0)]), MAT['wood']),
                                        (lathe_part([(1.12, 0), (1.12, .03), (1.2, .04), (1.36, 0)], sx=0.35), MAT['bone']),
                                        (lathe_part([(1.10, .018), (1.15, .018)]), MAT['vine'])])


def build_bone_claw():
    """Three curved bone blades lashed past the knuckles (one hand)."""
    return multi_obj('bone_claw', [(lathe_part([(0, .011), (.05, .009), (.12, 0)], segs=8, origin=Vector((0, off, 0))), MAT['bone'])
                                   for off in (-0.022, 0.0, 0.022)])


def build_tucum_blowgun():
    parts = [(lathe_part([(0, 0), (0, .016), (.03, .02), (1.0, .015), (1.0, 0)]), PALM)]
    for z in (.22, .5, .78):
        parts.append((lathe_part([(z, .018), (z + .03, .018)]), MAT['cotton']))     # fibre cord wraps
    return multi_obj('tucum_blowgun', parts)


def build_igapo_staff():
    """Waterlogged dark aerial-root staff cradling a luminous turquoise river crystal and heron feathers (1.46 m)."""
    parts = [
        # Main waterlogged twisted-look shaft
        (lathe_part([(0.00, 0.000), (0.01, 0.016), (0.20, 0.019), (0.60, 0.020), (1.05, 0.019),
                     (1.22, 0.024), (1.28, 0.016), (1.30, 0.000)]), IGAPO_WOOD),
        # Vine bindings near top & grip
        (lathe_part([(0.50, 0.022), (0.64, 0.022)]), MAT['vine']),
        (lathe_part([(1.18, 0.027), (1.26, 0.027)]), MAT['vine']),
        # Two curved root prongs framing the crystal
        (lathe_part([(1.24, 0.013), (1.33, 0.015), (1.42, 0.011), (1.46, 0.003)],
                    origin=Vector((0.045, 0.0, 0.0)), segs=8), IGAPO_WOOD),
        (lathe_part([(1.24, 0.013), (1.33, 0.015), (1.42, 0.011), (1.46, 0.003)],
                    origin=Vector((-0.045, 0.0, 0.0)), segs=8), IGAPO_WOOD),
        # Luminous river crystal orb at crown
        (sphere_part(Vector((0.0, 0.0, 1.37)), (0.046, 0.042, 0.056), segs=12), WATER_CRYSTAL),
        # Hanging heron feathers below the vine knot
        (card_part(Vector((0.032, 0.0, 1.20)), Vector((0.18, 0.0, -0.98)).normalized(), Vector((0.0, 1.0, 0.0)), 0.19, 0.055), FEATHER),
        (card_part(Vector((-0.032, 0.0, 1.18)), Vector((-0.20, 0.0, -0.98)).normalized(), Vector((0.0, 1.0, 0.0)), 0.17, 0.048), FEATHER_TIP),
    ]
    return multi_obj('igapo_staff', parts)


def build_paxiuba_blowgun():
    """Longer dark paxiuba palm blowgun with flared mouthpiece, urucum cord wraps and carved bone muzzle ring (1.12 m)."""
    parts = [
        (lathe_part([(0.00, 0.000), (0.00, 0.024), (0.04, 0.026), (0.08, 0.018),
                     (1.06, 0.015), (1.12, 0.016), (1.12, 0.000)]), PAXIUBA),
        (lathe_part([(1.04, 0.022), (1.10, 0.021)]), MAT['bone']),
        (lathe_part([(0.06, 0.022), (0.11, 0.022)]), URUCUM_CORD),
    ]
    for z in (0.28, 0.56, 0.84):
        parts.append((lathe_part([(z, 0.020), (z + 0.035, 0.020)]), URUCUM_CORD))
        parts.append((lathe_part([(z + 0.035, 0.019), (z + 0.055, 0.019)]), MAT['vine']))
    return multi_obj('paxiuba_blowgun', parts)


def build_cold_ash_blade():
    """Longer ritual ash-tempered dagger with bone crossguard and pale cold-ash curved-profile blade (0.46 m)."""
    parts = [
        # Cord-wrapped hilt & bone pommel
        (lathe_part([(0.00, 0.000), (0.01, 0.022), (0.03, 0.017), (0.13, 0.017), (0.14, 0.000)]), MAT['cotton']),
        (sphere_part(Vector((0.0, 0.0, 0.01)), (0.022, 0.022, 0.022), segs=8), MAT['bone']),
        # Bone crossguard
        (sphere_part(Vector((0.0, 0.0, 0.14)), (0.018, 0.058, 0.016), segs=10), MAT['bone']),
        # Cold-ash blade with dark obsidian spine
        (lathe_part([(0.14, 0.000), (0.15, 0.042), (0.28, 0.046), (0.38, 0.030), (0.46, 0.000)], sx=0.22), COLD_ASH),
        (lathe_part([(0.15, 0.000), (0.16, 0.018), (0.32, 0.016), (0.42, 0.000)], sx=0.35, origin=Vector((0.0, -0.012, 0.0))), OBSIDIAN),
    ]
    return multi_obj('cold_ash_blade', parts)


def build_harpia_claws():
    """Three long harpy-eagle talon blades mounted on a dark leather wrist/knuckle strap (0.17 m, worn on both hands)."""
    parts = [
        (sphere_part(Vector((0.0, 0.0, 0.00)), (0.026, 0.046, 0.024), segs=10), HARPIA_WRAP),
    ]
    for off, length in ((-0.028, 0.155), (0.0, 0.175), (0.028, 0.155)):
        parts.append((lathe_part([(0.00, 0.013), (0.04, 0.012), (0.09, 0.009), (length, 0.000)],
                                 segs=8, origin=Vector((0.0, off, 0.0))), HARPIA_TALON))
        parts.append((lathe_part([(0.00, 0.014), (0.035, 0.013), (0.05, 0.010)],
                                 segs=8, origin=Vector((0.0, off, 0.0))), MAT['bone']))
    return multi_obj('harpia_claws', parts)


def build_ancients_rod():
    """Ancient relic ranged rod of dark hardwood, gold rings, bone-thorn crescent and glowing amber shard (1.50 m)."""
    parts = [
        (lathe_part([(0.00, 0.000), (0.01, 0.018), (0.06, 0.021), (0.60, 0.018),
                     (1.18, 0.020), (1.28, 0.026), (1.32, 0.000)]), RELIC_WOOD),
        # Golden relic rings along shaft
        (lathe_part([(0.14, 0.022), (0.19, 0.022)]), RELIC_GOLD),
        (lathe_part([(0.56, 0.022), (0.62, 0.022)]), RELIC_GOLD),
        (lathe_part([(1.16, 0.025), (1.24, 0.026)]), RELIC_GOLD),
        # Bone-and-thorn relic crown prongs
        (lathe_part([(1.25, 0.014), (1.36, 0.018), (1.46, 0.012), (1.50, 0.000)],
                    origin=Vector((0.055, 0.0, 0.0)), segs=8), MAT['bone']),
        (lathe_part([(1.25, 0.014), (1.36, 0.018), (1.46, 0.012), (1.50, 0.000)],
                    origin=Vector((-0.055, 0.0, 0.0)), segs=8), MAT['bone']),
        (lathe_part([(1.28, 0.012), (1.39, 0.014), (1.48, 0.000)],
                    origin=Vector((0.0, 0.048, 0.0)), segs=8), MAT['bone']),
        # Glowing pale-amber relic core shard
        (lathe_part([(1.31, 0.000), (1.36, 0.042), (1.43, 0.040), (1.49, 0.000)], segs=6), RELIC_AMBER),
        # Hanging dark relic feathers
        (card_part(Vector((0.036, 0.0, 1.20)), Vector((0.20, 0.0, -0.98)).normalized(), Vector((0.0, 1.0, 0.0)), 0.21, 0.055), FEATHER_TIP),
        (card_part(Vector((-0.036, 0.0, 1.18)), Vector((-0.20, 0.0, -0.98)).normalized(), Vector((0.0, 1.0, 0.0)), 0.19, 0.050), FEATHER_TIP),
    ]
    return multi_obj('ancients_rod', parts)


# ---------------------------------------------------------------------------------------------- outfits (ADR 0001 §4.4)
vdom = [max(w, key=w.get) if w else '' for w in body_weights]
body_normals = [(body.matrix_world.to_3x3() @ v.normal).normalized() for v in body.data.vertices]
NECK_Z = bh('neck_01').z
SHOULDER_Z = bh('upperarm_r').z
SHOULDER_X = abs(bh('upperarm_r').x)


def face_group(p):
    gs = [vdom[v] for v in p.vertices]
    return max(set(gs), key=gs.count)


def body_shell(name, select, offset, mat, thickness=0.006):
    """Copy of the body faces chosen by select(center, normal, group), pushed `offset` out along the vertex normals.
    Weights are copied exactly from the source vertices, so the garment deforms with the skin instead of clipping."""
    faces = [p for p in body.data.polygons
             if select(body.matrix_world @ p.center, (body.matrix_world.to_3x3() @ p.normal).normalized(), face_group(p))]
    ids = sorted({v for p in faces for v in p.vertices})
    bm = bmesh.new(); remap = {}
    for vi in ids:
        remap[vi] = bm.verts.new(body_verts[vi] + body_normals[vi] * offset)
    for p in faces:
        try:
            bm.faces.new([remap[v] for v in p.vertices])
        except ValueError:
            pass
    ob = new_obj(name, bm, mat)
    for new_i, vi in enumerate(ids):
        for g, w in body_weights[vi].items():
            if w >= 0.01:
                (ob.vertex_groups.get(g) or ob.vertex_groups.new(name=g)).add([new_i], w, 'REPLACE')
    ob.modifiers.new('arm', 'ARMATURE').object = arm
    solidify(ob, thickness); deform_first(ob)
    return ob, faces


def cape_select(z_bottom):
    """Shoulders + back down to z_bottom; the chest stays open so the band and the amulet remain visible."""
    def sel(p, n, g):
        if g not in ('spine_02', 'spine_03', 'clavicle_l', 'clavicle_r', 'upperarm_l', 'upperarm_r', 'neck_01') \
                and not (g in ('spine_01', 'pelvis') and p.z > z_bottom):
            return False
        if g.startswith('upperarm') and abs(p.x) > SHOULDER_X + 0.09:
            return False
        if g == 'neck_01' and p.z > NECK_Z + 0.03:
            return False
        back = n.y > 0.10 and p.z > z_bottom
        top = n.z > 0.45 and p.z > SHOULDER_Z - 0.05
        side = abs(n.x) > 0.6 and p.z > SHOULDER_Z - 0.10 and g.startswith(('clavicle', 'upperarm'))
        return back or top or side
    return sel


def build_fiber_cloak():
    """Short undyed bark-cloth cape over the shoulders, down to mid-back."""
    return [body_shell('fiber_cloak', cape_select(bh('spine_02').z), 0.018, make_mat('bark_cloak', (214, 190, 146), stripes=25.0))[0]]


def build_dryleaf_cape():
    """Overlapping dry leaves (ochre) on the shoulders and back, down to the waist."""
    base, faces = body_shell('dryleaf_cape', cape_select(TOP_Z + 0.03), 0.016, make_mat('leaf_base', (110, 74, 36)))
    tones = [make_mat(f'dry_leaf_{k}', c) for k, c in enumerate(((182, 124, 58), (152, 98, 44), (204, 152, 74)))]
    parts = []
    for k, p in enumerate(faces[::2]):
        c = body.matrix_world @ p.center
        n = (body.matrix_world.to_3x3() @ p.normal).normalized()
        down = Vector((0, 0, -1)) + n * n.z
        if down.length < 0.4:
            continue
        down.normalize()
        side = down.cross(n).normalized()
        jitter = ((k * 7919) % 7 - 3) / 3.0 * 0.25
        parts.append((card_part(c + n * (0.026 + 0.004 * (k % 3)) - down * 0.02, (down + side * jitter).normalized(), side, 0.075, 0.042),
                      tones[k % 3]))
    leaves = multi_obj('dryleaf_cape_leaves', parts)
    rig_from_body(leaves)
    return [base, leaves]


def build_caiman_cuirass():
    """Dark olive scaled plates on chest and back; open neckline so the amulet stays visible."""
    def sel(p, n, g):
        if g not in ('spine_01', 'spine_02', 'spine_03', 'pelvis', 'clavicle_l', 'clavicle_r'):
            return False
        if p.z < TOP_Z - 0.01 or p.z > NECK_Z - 0.01:
            return False
        return not (n.y < -0.15 and p.z > PENDANT.z - 0.06)
    return [body_shell('caiman_cuirass', sel, 0.026, make_mat('caiman_plates', (58, 70, 40), stripes=55.0, stripe_dir='Z'), thickness=0.01)[0]]


def build_igapo_storm_mantle():
    """Long dark blue-grey mantle: shoulder cape + a back panel hanging to the knees (swings with the hips)."""
    mat = make_mat('storm_mantle', (52, 64, 80), stripes=20.0)
    cape = body_shell('igapo_storm_mantle', cape_select(bh('spine_02').z), 0.02, mat, thickness=0.008)[0]
    z0, z1 = bh('spine_02').z + 0.04, bh('calf_l').z + 0.04
    x0, x1, y0, y1 = cross_section(bh('spine_02').z, {'spine_01', 'spine_02', 'spine_03'})
    rx0, ry0, cy0 = (x1 - x0) / 2 + 0.05, (y1 - y0) / 2 + 0.05, (y0 + y1) / 2
    rx1, ry1 = bx + 0.10, by + 0.12
    rows, segs = 9, 28
    bm = bmesh.new(); grid = []
    for r in range(rows):
        t = r / (rows - 1)
        z = z0 + (z1 - z0) * t
        rx, ry, cy = rx0 + (rx1 - rx0) * t, ry0 + (ry1 - ry0) * t, cy0 + (bcy - cy0) * t
        grid.append([bm.verts.new(Vector((rx * math.cos(math.radians(35 + 110 * s / (segs - 1))),
                                          cy + ry * math.sin(math.radians(35 + 110 * s / (segs - 1))),
                                          z - (0.025 * (1 + math.sin(s * 2.3)) if r == rows - 1 else 0.0))))
                     for s in range(segs)])
    for r in range(rows - 1):
        for s in range(segs - 1):
            bm.faces.new((grid[r][s], grid[r][s + 1], grid[r + 1][s + 1], grid[r + 1][s]))
    panel = new_obj('igapo_storm_mantle_panel', bm, mat)
    for g in ('spine_03', 'spine_02', 'pelvis'):
        panel.vertex_groups.new(name=g)
    for v in panel.data.vertices:
        w_top = max(0.0, 1.0 - 2.5 * max(0.0, min(1.0, (z0 - v.co.z) / (z0 - z1))))
        panel.vertex_groups['spine_03'].add([v.index], w_top * 0.5, 'REPLACE')
        panel.vertex_groups['spine_02'].add([v.index], w_top * 0.5, 'REPLACE')
        panel.vertex_groups['pelvis'].add([v.index], 1.0 - w_top, 'REPLACE')
    panel.modifiers.new('arm', 'ARMATURE').object = arm
    solidify(panel, 0.008); deform_first(panel)
    return [cape, panel]


# ---------------------------------------------------------------------------------------------- talismans (ADR 0001 §4.5)
def build_talisman(item_id):
    """Hangs from the belt at the front-right hip (the bag is front-left), sized to read at 112 px."""
    a = math.radians(-125)                                          # -X = character's right, -Y = front
    z = TOP_Z - 0.03
    t = max(0.0, min(1.0, (TOP_Z - z) / (TOP_Z - HEM_Z)))
    rx, ry = tx + (bx - tx) * t ** 0.8, ty + (by - ty) * t ** 0.8
    out = Vector((math.cos(a), math.sin(a), 0))
    top = Vector((rx * math.cos(a), tcy + ry * math.sin(a), z)) + out * 0.03
    end = top + Vector((0, 0, -0.04))
    down = Vector((0, 0, -1))
    parts = [(lathe_part([(0, .004), (.04, .004)], segs=6, origin=top, axis=down), MAT['vine'])]
    if item_id == 'jaguar_tooth':
        parts += [(lathe_part([(0, .016), (.02, .015), (.08, 0)], segs=10, origin=end, axis=Vector((0.2, -0.1, -1))), make_mat('fang', (240, 230, 200))),
                  (lathe_part([(0, .018), (.012, .018)], segs=10, origin=end, axis=down), URUCUM)]
    elif item_id == 'river_stone':
        parts += [(sphere_part(end + Vector((0, 0, -0.026)), (.036, .017, .03)), RIVER)]
    elif item_id == 'samauma_seed':
        parts += [(sphere_part(end + Vector((0, 0, -0.048)), (.033, .033, .029)), make_mat('kapok_fluff', (242, 240, 232))),
                  (sphere_part(end + Vector((0, 0, -0.02)), (.014, .014, .024)), make_mat('seed', (120, 80, 42)))]
    elif item_id == 'harpia_plume':
        parts += [(card_part(end, (down + out * 0.25).normalized(), out.cross(down).normalized(), .13, .036),
                   make_mat('harpia_feather', (214, 212, 204), stripes=40.0, stripe_dir='Z'))]
    ob = multi_obj(item_id, parts)
    ob.data.transform(Matrix.Translation(top) @ Matrix.Scale(1.4, 4) @ Matrix.Translation(-top))   # readable at 112 px
    return ob


# ---------------------------------------------------------------------------------------------- blowgun rig (attack_blowgun)
# The blowgun sits at the mouth (child of the Head bone); IK pulls both wrists to it. BLOW_KEYS moves it per frame:
# draw/inhale back, blow forward on frame 3 (impact), recover.
mouth_hit = bvh.ray_cast(Vector((0, -0.6, hz(0.28))), Vector((0, 1, 0)))[0]
blow_world = Matrix.Translation(mouth_hit + Vector((0, -0.012, 0))) @ Vector((0, -1, -0.12)).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
blow_root = bpy.data.objects.new('blow_root', None); sc.collection.objects.link(blow_root)
attach(blow_root, 'Head', bones['Head'].matrix_local.inverted() @ (arm.matrix_world.inverted() @ blow_world))
BLOW_BASE = blow_root.location.copy()
BLOW_KEYS = [(-0.10, -0.06), (-0.12, -0.02), (-0.14, 0.0), (0.07, 0.02), (0.03, 0.0), (-0.06, -0.04)]   # (forward, up) metres
for side, along in (('r', 0.17), ('l', 0.40)):
    target = bpy.data.objects.new(f'blow_ik_{side}', None); sc.collection.objects.link(target)
    target.parent = blow_root
    target.location = Vector((0.0, -0.07, along))
    ik = arm.pose.bones[f'lowerarm_{side}'].constraints.new('IK')
    ik.name = 'blow_ik'; ik.target = target; ik.chain_count = 2; ik.influence = 0.0


AIM_OBJS = []                                    # 'point' weapons in their attack pose (create_item)
AIM_TILT_KEYS = (-12.0, -6.0, -2.0, 6.0, 1.0, -3.0)   # degrees above level per attack_point frame (kick on frame 3)


def aim_rotation(tilt_deg):
    """Armature-space rotation pointing the item's +Z where the character faces (-Y), tilted up by tilt_deg."""
    t = math.radians(tilt_deg)
    return Vector((0, -math.cos(t), math.sin(t))).to_track_quat('Z', 'Y')


def apply_clip_rig(clip, frame_index):
    """Switches the scripted rig on for scripted clips (attack_blowgun) and resets it for every other clip;
    sets the aim tilt of 'point' weapons for attack_point."""
    on = clip is not None and CLIPS[clip].get('script') == 'blowgun'
    for side in ('r', 'l'):
        arm.pose.bones[f'lowerarm_{side}'].constraints['blow_ik'].influence = 1.0 if on else 0.0
    fwd, up = BLOW_KEYS[frame_index] if on else (0.0, 0.0)
    blow_root.location = BLOW_BASE + Vector((0, up, fwd))
    for o in AIM_OBJS:
        o.rotation_quaternion = aim_rotation(AIM_TILT_KEYS[frame_index] if clip == 'attack_point' else 0.0)


# ---------------------------------------------------------------------------------------------- item registry
# item_id -> kind, attack style (weapons), carry socket while not attacking, builder, length (m), grip.
ITEMS = {
    'itauba_club': dict(kind='weapon', attack_style='swing', carry='back', build=build_itauba_club, length=0.77),
    'basalt_maul': dict(kind='weapon', attack_style='swing', carry='back', build=build_basalt_maul, length=0.66),
    # aim_grip_at: metres from the butt to the hands in attack_point (the head ends near the projectile launch point).
    'storm_staff': dict(kind='weapon', attack_style='point', carry='back', build=build_storm_staff, length=1.42, grip_at=0.55,
                        aim_grip_at=0.60),
    'obsidian_blade': dict(kind='weapon', attack_style='swing', carry='hip', build=build_obsidian_blade, length=0.38, grip_at=0.06),
    'ancients_spear': dict(kind='weapon', attack_style='thrust', carry='back', build=build_ancients_spear, length=1.36,
                           grip='level', grip_at=0.50),
    'bone_claw': dict(kind='weapon', attack_style='claws', carry='hands', build=build_bone_claw, length=0.12, grip='knuckles'),
    'tucum_blowgun': dict(kind='weapon', attack_style='blowgun', carry='back', build=build_tucum_blowgun, length=1.0),
    'igapo_staff': dict(kind='weapon', attack_style='point', carry='back', build=build_igapo_staff, length=1.46, grip_at=0.56,
                        aim_grip_at=0.62),
    'paxiuba_blowgun': dict(kind='weapon', attack_style='blowgun', carry='back', build=build_paxiuba_blowgun, length=1.12),
    'cold_ash_blade': dict(kind='weapon', attack_style='swing', carry='hip', build=build_cold_ash_blade, length=0.46, grip_at=0.07),
    'harpia_claws': dict(kind='weapon', attack_style='claws', carry='hands', build=build_harpia_claws, length=0.17, grip='knuckles'),
    'ancients_rod': dict(kind='weapon', attack_style='point', carry='back', build=build_ancients_rod, length=1.50, grip_at=0.58,
                         aim_grip_at=0.64),
    'fiber_cloak': dict(kind='outfit', build=build_fiber_cloak),
    'dryleaf_cape': dict(kind='outfit', build=build_dryleaf_cape),
    'caiman_cuirass': dict(kind='outfit', build=build_caiman_cuirass),
    'igapo_storm_mantle': dict(kind='outfit', build=build_igapo_storm_mantle),
    'jaguar_tooth': dict(kind='talisman', build=lambda: [build_talisman('jaguar_tooth')]),
    'river_stone': dict(kind='talisman', build=lambda: [build_talisman('river_stone')]),
    'samauma_seed': dict(kind='talisman', build=lambda: [build_talisman('samauma_seed')]),
    'harpia_plume': dict(kind='talisman', build=lambda: [build_talisman('harpia_plume')]),
}


def tag(o, item_id, sheet, only=None, also=None):
    """Visibility tags read by layer_visible(): sheet = base|action|both; only/also = comma-separated clip names."""
    o['item'] = item_id; o['sheet'] = sheet
    if only:
        o['only_clips'] = only
    if also:
        o['also_clips'] = also
    return o


def create_item(item_id):
    spec = ITEMS[item_id]
    if spec['kind'] == 'weapon':
        if spec['carry'] == 'hands':                                    # claws: worn on both hands in every clip
            objs = []
            for bone in ('hand_r', 'hand_l'):
                o = spec['build'](); attach(o, bone, hand_grip(spec)); objs.append(tag(o, item_id, 'both'))
            return objs
        carry = spec['build']()
        if spec['carry'] == 'hip':
            attach(carry, 'pelvis', Matrix.Translation(Vector((-.14, -.12, -.12))) @ Matrix.Rotation(math.radians(90), 4, 'X'))
        else:
            attach(carry, 'spine_03', back_socket(spec['length']))
        if spec['attack_style'] == 'blowgun':                           # stowed while casting, at the mouth to shoot
            mouth = spec['build'](); mouth.parent = blow_root
            return [tag(carry, item_id, 'base', also='cast'), tag(mouth, item_id, 'action', only='attack_blowgun')]
        if spec['attack_style'] == 'point':
            # Ranged staff: in the fist for cast (as before); in attack_point it points where the character faces
            # (fixed armature-space direction, tilted per frame by apply_clip_rig) and only its grip follows the hand.
            cast_hand = spec['build']()
            attach(cast_hand, 'hand_r', hand_grip(spec))
            aim = spec['build']()
            aim.data.transform(Matrix.Translation(Vector((0, 0, -spec['aim_grip_at']))))
            aim.parent = arm
            aim.matrix_world = arm.matrix_world @ (Matrix.Translation(bh('hand_r')) @ aim_rotation(0.0).to_matrix().to_4x4())
            aim.rotation_mode = 'QUATERNION'
            follow = aim.constraints.new('COPY_LOCATION')
            follow.target = arm; follow.subtarget = 'hand_r'; follow.head_tail = 0.6
            AIM_OBJS.append(aim)
            return [tag(carry, item_id, 'base'), tag(cast_hand, item_id, 'action', only='cast'),
                    tag(aim, item_id, 'action', only='attack_point')]
        hand = spec['build']()
        if spec.get('grip') == 'level':
            # Spear: the UAL jab keeps the fist pointing up, so the shaft follows the torso (level, pointing forward)
            # and only its grip point follows the hand.
            hand.data.transform(Matrix.Translation(Vector((0, 0, -spec['grip_at']))))
            level = Matrix.Translation(bh('hand_r')) @ Vector((0, -1, 0.05)).normalized().to_track_quat('Z', 'Y').to_matrix().to_4x4()
            attach(hand, 'spine_03', bones['spine_03'].matrix_local.inverted() @ (arm.matrix_world.inverted() @ level))
            follow = hand.constraints.new('COPY_LOCATION')
            follow.target = arm; follow.subtarget = 'hand_r'; follow.head_tail = 0.6
        else:
            attach(hand, 'hand_r', hand_grip(spec))
        return [tag(carry, item_id, 'base'), tag(hand, item_id, 'action')]
    objs = spec['build']()
    if spec['kind'] == 'talisman':
        for o in objs:
            rig_rigid(o, {'pelvis': 0.75, 'thigh_r': 0.25})
    return [tag(o, item_id, 'both') for o in objs]


def layer_visible(o, item_id, sheet, clip):
    if o['item'] != item_id:
        return False
    if o.get('only_clips'):
        return clip in o['only_clips'].split(',')
    if clip in o.get('also_clips', '').split(','):
        return True
    return o.get('sheet') in (sheet, 'both')


requested = [i for i in ARGS.items.split(',') if i]
item_objs = {i: create_item(i) for i in requested}

# ---------------------------------------------------------------------------------------------- camera, light
tt = bpy.data.objects.new('turntable', None); sc.collection.objects.link(tt)
arm.parent = tt
s = TARGET_H / BODY_TOP
tt.scale = (s, s, s)
arm.data.pose_position = 'POSE'

pitch = math.radians(PITCH_DEG)
cam_data = bpy.data.cameras.new('cam'); cam_data.type = 'ORTHO'; cam_data.ortho_scale = CELL_M
cam = bpy.data.objects.new('cam', cam_data); sc.collection.objects.link(cam); sc.camera = cam
fwd = Vector((0, math.cos(pitch), -math.sin(pitch)))
cam.location = Vector((0, 0, (FEET_Y - 0.5) * CELL_M * math.cos(pitch) / math.cos(pitch))) - fwd * 10
cam.rotation_euler = (math.radians(90) - pitch, 0, 0)
sc.render.resolution_x = RES
sc.render.resolution_y = round(RES * math.cos(pitch))
sc.render.resolution_percentage = 100
sc.render.film_transparent = True
sc.render.engine = 'BLENDER_EEVEE_NEXT'
sc.eevee.taa_render_samples = 32
sc.view_settings.view_transform = 'Standard'
sc.view_settings.look = 'None'
world = bpy.data.worlds.new('w'); sc.world = world; world.use_nodes = True
world.node_tree.nodes['Background'].inputs[0].default_value = (0.55, 0.6, 0.7, 1)
world.node_tree.nodes['Background'].inputs[1].default_value = 0.25
sun = bpy.data.lights.new('sun', 'SUN'); sun.energy = 3.4; sun.angle = math.radians(8)
sun_obj = bpy.data.objects.new('sun', sun); sc.collection.objects.link(sun_obj)
sun_obj.rotation_euler = (-Vector((-0.55, -0.6, 0.85))).to_track_quat('-Z', 'Y').to_euler()

# ---------------------------------------------------------------------------------------------- animation timeline
ad = arm.animation_data


def segments(clip):
    out = []
    for name in CLIPS[clip]['actions']:
        a = bpy.data.actions[name]
        out.append((a, a.frame_range[0], a.frame_range[1]))
    return out


def set_time(segs, t):
    """Pose the rig at global time t (frames) over the concatenated source actions."""
    for a, f0, f1 in segs:
        span = f1 - f0
        if t <= span or (a, f0, f1) == segs[-1]:
            ad.action = a
            if hasattr(ad, 'action_slot') and len(a.slots):
                ad.action_slot = a.slots[0]
            f = f0 + min(t, span)
            sc.frame_set(int(f), subframe=f - int(f))
            return
        t -= span


def impact_time(segs, total):
    """Fastest hand movement of the source action = the hit (I-18 'impact' frame)."""
    best, best_t, prev = -1.0, 0.0, None
    tt.rotation_euler = (0, 0, 0)
    for k in range(int(total) + 1):
        set_time(segs, k)
        pts = [arm.matrix_world @ arm.pose.bones[b].head for b in ('hand_r', 'hand_l')]
        if prev is not None:
            speed = max((p - q).length for p, q in zip(pts, prev))
            if speed > best:
                best, best_t = speed, k - 0.5
        prev = pts
    return best_t


def sample_times(clip):
    c = CLIPS[clip]
    segs = segments(clip)
    total = sum(f1 - f0 for _, f0, f1 in segs)
    n = c['frames']
    if c['loop']:
        return segs, [total * i / n for i in range(n)]
    if c.get('script'):
        return segs, [total * 0.25 * i / (n - 1) for i in range(n)]   # subtle idle under the scripted pose
    if c['impact'] is None:
        return segs, [total * i / max(1, n - 1) for i in range(n)]
    ti, k = impact_time(segs, total), c['impact']
    return segs, [ti * i / k if i <= k else ti + (total - ti) * (i - k) / (n - 1 - k) for i in range(n)]


# ---------------------------------------------------------------------------------------------- render
if ARGS.save_blend:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(ARGS.save_blend))

all_items = [o for objs in item_objs.values() for o in objs]
body_objs = [o for o in sc.objects if o.type == 'MESH' and 'item' not in o]


def layer_clips(item_id):
    spec = ITEMS[item_id]
    clips = [c for c in CLIPS if CLIPS[c]['sheet'] == 'base' or c == 'cast']
    if spec['kind'] == 'weapon':
        return [c for c in clips + [f"attack_{spec['attack_style']}"] if c in CLIPS]
    return list(CLIPS)


wanted = [c for c in ARGS.clips.split(',') if c]
os.makedirs(ARGS.out, exist_ok=True)
manifest = dict(pitch_deg=PITCH_DEG, cell_m=CELL_M, feet_y=FEET_Y, res=RES, variant=ARGS.variant,
                clips={c: {k: v for k, v in CLIPS[c].items() if k != 'actions'} for c in wanted},
                layers={} if ARGS.items_only else {'body': dict(kind='body', variant=ARGS.variant, clips=wanted)})
for i in requested:
    manifest['layers'][f'item_{i}'] = dict(kind=ITEMS[i]['kind'], item_id=i, attack_style=ITEMS[i].get('attack_style'),
                                           clips=[c for c in layer_clips(i) if c in wanted])

for clip in wanted:
    apply_clip_rig(None, 0)                                   # impact detection runs on the plain action
    segs, times = sample_times(clip)
    sheet = CLIPS[clip]['sheet']
    for fi, t in enumerate(times):
        set_time(segs, t)
        apply_clip_rig(clip, fi)
        for dname, yaw in DIRS:
            tt.rotation_euler = (0, 0, math.radians(yaw))
            jobs = ([] if ARGS.items_only else [('body', None)]) + [(f'item_{i}', i) for i in requested if clip in manifest['layers'][f'item_{i}']['clips']]
            for layer, item_id in jobs:
                for o in body_objs:
                    o.hide_render = False
                    o.is_holdout = item_id is not None
                for o in all_items:
                    o.is_holdout = False
                    o.hide_render = not (item_id is not None and layer_visible(o, item_id, sheet, clip))
                sc.render.filepath = os.path.abspath(f'{ARGS.out}/{layer}/{clip}_{dname}_{fi}.png')
                bpy.ops.render.render(write_still=True)
    print('CLIP', clip, 'done', flush=True)

with open(os.path.join(ARGS.out, 'manifest.json'), 'w') as fh:
    json.dump(manifest, fh, indent=2)
print('DONE', flush=True)
