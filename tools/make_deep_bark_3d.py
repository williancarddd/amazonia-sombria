#!/usr/bin/env python3
"""Build the Casca-Funda (deep_bark) 3D creature on the CC0 Quaternius UAL1 rig. Runs INSIDE Blender 4.5 LTS.

Pilot of pre-rendered 3D enemies (docs/prompts/03_enemies.md §3, D31 pilot): a ~2.4 m creature of mossy basalt and
petrified root whose FRONT is an armour plate and whose BACK is weak (cracked bark, pale root flesh, amber sap). The
body is made of rigid chunks parented to the rig's bones (stone barely bends), so the UAL1 actions drive it directly
and no weight painting is needed.

    ~/Applications/blender-4.5.17-linux-x64/blender -b --factory-startup --python tools/make_deep_bark_3d.py -- \
        [--save-blend /path/deep_bark.blend]

Inside a live Blender (MCP): exec(open('<repo>/tools/make_deep_bark_3d.py').read()) builds it in a "deep_bark" scene.

Conventions: rest pose = UAL1 T-pose, the creature faces -Y, Z up, metres. Deterministic: every random draw comes
from SEED.
"""
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector, noise

REPO = os.environ.get("AMAZONIA_REPO") or os.path.dirname(os.path.dirname(os.path.abspath(
    globals().get("__file__", os.path.join(os.getcwd(), "tools", "x.py")))))
UAL_GLB = os.path.join(REPO, "content-src/art/incoming/quaternius_ual1/UAL1_Standard.glb")
SCENE = "deep_bark"
SEED = 2411
WORLD_HEIGHT_M = 2.4      # 03_enemies.md §3
RIG_SCALE = 1.30          # UAL1 is 1.68 m; the hunched body + head hump reach ~2.4 m

rng = random.Random(SEED)

# "pbr": CC0 photo textures (ambientCG, content-src/art/incoming/SOURCES.md), real light, soft shadows, AO.
# "toon": the protagonist's painted 3-tone look with an inverted-hull outline (first pilot).
STYLE = os.environ.get("DEEP_BARK_STYLE", "pbr")
TEX = os.path.join(REPO, "content-src/art/incoming")


# ----------------------------------------------------------------------------------------------- materials

def _node(nt, kind, loc, **inputs):
    n = nt.nodes.new(kind)
    n.location = loc
    for k, v in inputs.items():
        n.inputs[k].default_value = v
    return n


def make_mat(name, dark, light, scale=6.0, detail=6.0, emission=None, edge=0.55, grain=None, crevice=None):
    """Painterly toon look shared with the protagonist (tools/render_protagonist_3d.py make_mat): a two-tone noise
    base colour, lit by the sun through an eased 3-tone ramp, edges darkened, output as emission (EEVEE)."""
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    coord = nt.nodes.new("ShaderNodeTexCoord")
    tex = nt.nodes.new("ShaderNodeTexNoise")
    tex.inputs["Scale"].default_value = scale
    tex.inputs["Detail"].default_value = detail
    nt.links.new(coord.outputs["Object"], tex.inputs["Vector"])
    fac = tex.outputs["Fac"]
    if grain is not None:
        # Bark: noise stretched along Z gives vertical fibres. Parts keep world-aligned object axes (rotations are
        # baked into the mesh), so object Z is up on every chunk.
        mapping = nt.nodes.new("ShaderNodeMapping")
        mapping.inputs["Scale"].default_value = (grain * 3.5, grain * 3.5, grain * 0.15)  # thin, long streaks
        nt.links.new(coord.outputs["Object"], mapping.inputs["Vector"])
        fibres = nt.nodes.new("ShaderNodeTexNoise")
        fibres.inputs["Scale"].default_value = 1.0
        fibres.inputs["Detail"].default_value = 2.0
        nt.links.new(mapping.outputs["Vector"], fibres.inputs["Vector"])
        mix = nt.nodes.new("ShaderNodeMix")
        mix.inputs["Factor"].default_value = 0.97   # fibres dominate: no camouflage blotches
        nt.links.new(fac, mix.inputs["A"])
        nt.links.new(fibres.outputs["Fac"], mix.inputs["B"])
        fac = mix.outputs["Result"]
    tone = nt.nodes.new("ShaderNodeValToRGB")
    tone.color_ramp.interpolation = "CONSTANT"        # flat colour steps read as painted pixels
    tone.color_ramp.elements[0].position = 0.0
    tone.color_ramp.elements[0].color = (*dark, 1)
    tone.color_ramp.elements[1].position = 0.52
    tone.color_ramp.elements[1].color = (*light, 1)
    if crevice is not None:                             # darkest step: fissures in bark, cracks in stone
        tone.color_ramp.elements[0].position = 0.22
        low = tone.color_ramp.elements.new(0.0)
        low.color = (*crevice, 1)
    nt.links.new(fac, tone.inputs["Fac"])

    diff = nt.nodes.new("ShaderNodeBsdfDiffuse")
    s2r = nt.nodes.new("ShaderNodeShaderToRGB")
    light_ramp = nt.nodes.new("ShaderNodeValToRGB")
    light_ramp.color_ramp.interpolation = "EASE"
    e = light_ramp.color_ramp.elements
    e[0].position = 0.08; e[0].color = (0.30, 0.27, 0.30, 1)
    e[1].position = 0.55; e[1].color = (1.0, 0.97, 0.92, 1)
    e.new(0.30).color = (0.62, 0.58, 0.58, 1)
    nt.links.new(diff.outputs[0], s2r.inputs[0])
    nt.links.new(s2r.outputs["Color"], light_ramp.inputs["Fac"])
    shade = nt.nodes.new("ShaderNodeMix"); shade.data_type = "RGBA"; shade.blend_type = "MULTIPLY"
    shade.inputs["Factor"].default_value = 1.0
    nt.links.new(tone.outputs["Color"], shade.inputs["A"])
    nt.links.new(light_ramp.outputs["Color"], shade.inputs["B"])
    lw = nt.nodes.new("ShaderNodeLayerWeight"); lw.inputs["Blend"].default_value = 0.35
    rim = nt.nodes.new("ShaderNodeMix"); rim.data_type = "RGBA"; rim.blend_type = "MULTIPLY"
    nt.links.new(lw.outputs["Facing"], rim.inputs["Factor"])
    nt.links.new(shade.outputs["Result"], rim.inputs["A"])
    rim.inputs["B"].default_value = (edge, edge * 0.92, edge * 0.92, 1)
    col = rim.outputs["Result"]
    if emission is not None:                            # glowing sap / eyes: lift toward the glow colour
        glow = nt.nodes.new("ShaderNodeMix"); glow.data_type = "RGBA"; glow.blend_type = "ADD"
        glow.inputs["Factor"].default_value = emission[1]
        nt.links.new(col, glow.inputs["A"])
        glow.inputs["B"].default_value = (*emission[0], 1)
        col = glow.outputs["Result"]
    emit = nt.nodes.new("ShaderNodeEmission")
    nt.links.new(col, emit.inputs["Color"])
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    return mat


def srgb(hex_str):
    c = [int(hex_str[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(((v + 0.055) / 1.055) ** 2.4 if v > 0.04045 else v / 12.92 for v in c)


def pbr_mat(name, folder, asset, scale=1.0, tint=(1, 1, 1), rough_mult=1.0, bump=1.0, emission=None, stretch_z=1.0):
    """Principled BSDF from an ambientCG 1K set, box-projected in object space (the procedural parts have no UVs;
    parts keep world-aligned object axes, so the projection is consistent across chunks)."""
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    base = os.path.join(TEX, folder, f"{asset}_1K-PNG_")
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    coord = nt.nodes.new("ShaderNodeTexCoord")
    mapping = nt.nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (scale, scale, scale * stretch_z)
    nt.links.new(coord.outputs["Object"], mapping.inputs["Vector"])

    def image(kind, non_color):
        tex = nt.nodes.new("ShaderNodeTexImage")
        tex.image = bpy.data.images.load(base + kind + ".png", check_existing=True)
        if non_color:
            tex.image.colorspace_settings.name = "Non-Color"
        tex.projection = "BOX"
        tex.projection_blend = 0.35
        nt.links.new(mapping.outputs["Vector"], tex.inputs["Vector"])
        return tex

    color = image("Color", False)
    ao = image("AmbientOcclusion", True)
    tinted = nt.nodes.new("ShaderNodeMix"); tinted.data_type = "RGBA"; tinted.blend_type = "MULTIPLY"
    tinted.inputs["Factor"].default_value = 1.0
    nt.links.new(color.outputs["Color"], tinted.inputs["A"])
    tinted.inputs["B"].default_value = (*tint, 1)
    occluded = nt.nodes.new("ShaderNodeMix"); occluded.data_type = "RGBA"; occluded.blend_type = "MULTIPLY"
    occluded.inputs["Factor"].default_value = 0.8
    nt.links.new(tinted.outputs["Result"], occluded.inputs["A"])
    nt.links.new(ao.outputs["Color"], occluded.inputs["B"])
    nt.links.new(occluded.outputs["Result"], bsdf.inputs["Base Color"])

    rough = image("Roughness", True)
    rmul = nt.nodes.new("ShaderNodeMath"); rmul.operation = "MULTIPLY"; rmul.inputs[1].default_value = rough_mult
    nt.links.new(rough.outputs["Color"], rmul.inputs[0])
    nt.links.new(rmul.outputs[0], bsdf.inputs["Roughness"])

    normal = image("NormalGL", True)
    nmap = nt.nodes.new("ShaderNodeNormalMap"); nmap.inputs["Strength"].default_value = bump
    nt.links.new(normal.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = (*emission[0], 1)
        bsdf.inputs["Emission Strength"].default_value = emission[1]
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def glow_mat(name, color, strength):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Roughness"].default_value = 0.25
    bsdf.inputs["Emission Color"].default_value = (*color, 1)
    bsdf.inputs["Emission Strength"].default_value = strength
    nt.links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])
    return mat


def materials():
    if STYLE == "pbr":
        return {
            # Rock064 = mossy grey stone (the prompt's "mossy basalt"); Bark006 is grey-beige, tinted to dark brown.
            "basalt": pbr_mat("db_pbr_basalt", "tex_basalt_ambientcg_Rock064", "Rock064", scale=1.4, tint=(0.62, 0.64, 0.64), bump=1.4),
            "bark": pbr_mat("db_pbr_bark", "tex_bark_ambientcg_Bark006", "Bark006", scale=2.2, tint=(0.27, 0.19, 0.13), bump=1.8, stretch_z=0.6),
            "root": pbr_mat("db_pbr_root", "tex_root_ambientcg_Bark004", "Bark004", scale=4.0, tint=(0.95, 0.86, 0.68), bump=0.8),
            "sap": glow_mat("db_pbr_sap", srgb("e0901e"), 4.0),
            "moss": pbr_mat("db_pbr_moss", "tex_moss_ambientcg_Moss002", "Moss002", scale=3.0, tint=(0.85, 0.95, 0.75), bump=1.0),
            "eye": glow_mat("db_pbr_eye", srgb("dbe8f0"), 3.0),
            "outline": None,
        }
    return materials_toon()


def materials_toon():
    # Two close tones per material (+ a dark crevice step): at 64 px/m strong noise turns into camouflage blotches.
    return {
        "basalt": make_mat("db_basalt", srgb("474a4c"), srgb("5f6362"), scale=2.5, crevice=srgb("2a2c2e")),
        "bark": make_mat("db_bark", srgb("3c2b1d"), srgb("56412c"), scale=5.0, grain=9.0, crevice=srgb("1e150e")),
        "root": make_mat("db_root_flesh", srgb("c2ae88"), srgb("d8c8a4"), scale=6.0),
        "sap": make_mat("db_amber_sap", srgb("c07420"), srgb("e8a234"), scale=10.0, emission=(srgb("5a3008"), 0.7), edge=0.95),
        "moss": make_mat("db_moss", srgb("43592a"), srgb("5f7c38"), scale=14.0, crevice=srgb("2c3b1c")),
        "eye": make_mat("db_eye_cold", srgb("c4d2dc"), srgb("eef4f8"), scale=2.0, emission=(srgb("8090a0"), 1.0), edge=1.0),
        "outline": outline_mat(),
    }


def outline_mat():
    """Inverted-hull outline: back faces of a slightly inflated shell, flat near-black (matches the painted sprites'
    dark contour, also between overlapping chunks)."""
    mat = bpy.data.materials.get("db_outline") or bpy.data.materials.new("db_outline")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    emit = nt.nodes.new("ShaderNodeEmission")
    emit.inputs["Color"].default_value = (*srgb("140e0a"), 1)
    nt.links.new(emit.outputs[0], out.inputs["Surface"])
    mat.use_backface_culling = True
    return mat


def add_outline(ob, mat, thickness=0.018):
    ob.data.materials.append(mat)
    mod = ob.modifiers.new("outline", "SOLIDIFY")
    mod.thickness = thickness
    mod.offset = 1.0
    mod.use_flip_normals = True
    mod.material_offset = len(ob.data.materials) - 1
    mod.use_rim = False


# ----------------------------------------------------------------------------------------------- shapes

def rock(name, center, radii, mat, rough=0.18, facet=0.55, subdiv=3, flat_front=None, smooth=False):
    """Icosphere chunk with low-frequency noise and flattened facets: reads as stone/petrified root."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=subdiv, radius=1.0)
    off = Vector((rng.uniform(-50, 50), rng.uniform(-50, 50), rng.uniform(-50, 50)))
    for v in bm.verts:
        d = v.co.normalized()
        n = noise.noise(d * 1.6 + off)
        n2 = noise.noise(d * 4.0 + off * 1.7) * 0.35
        k = 1.0 + rough * (n + n2)
        p = Vector((d.x * radii[0], d.y * radii[1], d.z * radii[2])) * k
        if flat_front is not None and p.y < -flat_front * radii[1]:
            p.y = -flat_front * radii[1] + (p.y + flat_front * radii[1]) * 0.25
        v.co = p
    # Facet look: snap a few faces flat by averaging their normals' plane.
    bm.normal_update()
    for f in bm.faces:
        if rng.random() < facet * 0.15:
            c = f.calc_center_median()
            for v in f.verts:
                v.co = v.co.lerp(c + (v.co - c) * 0.6, 0.5)
    return _obj(name, bm, mat, center, smooth)


def limb(name, a, b, r0, r1, mat, rough=0.12, segs=10, rings=6, flare=0.0):
    """Tapered knobbly cylinder from a to b (radius r0 -> r1); `flare` widens the last ring (stump feet)."""
    bm = bmesh.new()
    axis = (b - a)
    length = axis.length
    rot = axis.normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()
    off = rng.uniform(0, 100)
    rings_v = []
    for i in range(rings + 1):
        t = i / rings
        r = r0 + (r1 - r0) * t
        if i == rings:
            r *= 1.0 + flare
        ring = []
        for j in range(segs):
            ang = 2 * math.pi * j / segs
            nn = noise.noise(Vector((math.cos(ang) * 2, math.sin(ang) * 2, t * 3 + off)))
            rr = r * (1 + rough * nn)
            ring.append(bm.verts.new(Vector((math.cos(ang) * rr, math.sin(ang) * rr, t * length))))
        rings_v.append(ring)
    for i in range(rings):
        for j in range(segs):
            bm.faces.new((rings_v[i][j], rings_v[i][(j + 1) % segs], rings_v[i + 1][(j + 1) % segs], rings_v[i + 1][j]))
    bm.faces.new(list(reversed(rings_v[0])))
    bm.faces.new(rings_v[-1])
    bmesh.ops.transform(bm, matrix=rot, verts=bm.verts)
    return _obj(name, bm, mat, a)


def strip(name, pts, width, mat, normal_out, taper_start=True, taper_end=True):
    """Flat ribbon along pts, offset along normal_out (cracks of root flesh / sap on the back)."""
    bm = bmesh.new()
    left, right = [], []
    for i, p in enumerate(pts):
        nxt = pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]
        t = i / max(1, len(pts) - 1)
        k = 1.0
        if taper_start and t < 0.5:
            k = max(0.35, math.sin(math.pi * t))
        if taper_end and t > 0.5:
            k = max(0.35, math.sin(math.pi * t))
        side = nxt.cross(normal_out).normalized() * width * k  # tapered only at the crack's real ends
        left.append(bm.verts.new(p + side + normal_out * 0.01))
        right.append(bm.verts.new(p - side + normal_out * 0.01))
    for i in range(len(pts) - 1):
        bm.faces.new((left[i], right[i], right[i + 1], left[i + 1]))
    return _obj(name, bm, mat, Vector())


def _obj(name, bm, mat, location, smooth=False):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for poly in me.polygons:
        poly.use_smooth = smooth
    ob = bpy.data.objects.new(name, me)
    ob.data.materials.append(mat)
    ob.location = location
    bpy.context.scene.collection.objects.link(ob)
    return ob


# ----------------------------------------------------------------------------------------------- build

def import_rig():
    before = set(bpy.data.objects)
    bpy.ops.import_scene.gltf(filepath=UAL_GLB)
    new = [o for o in bpy.data.objects if o not in before]
    arm = next(o for o in new if o.type == "ARMATURE")
    for o in new:
        if o.type == "MESH":
            bpy.data.objects.remove(o, do_unlink=True)
    arm.name = "deep_bark_rig"
    return arm


def attach(ob, arm, bone):
    """Rigid-parent ob to bone, keeping its current world placement (built in rest pose)."""
    world = Matrix.Translation(ob.location)  # parts carry only a location; matrix_world is stale until an update
    ob.parent = arm
    ob.parent_type = "BONE"
    ob.parent_bone = bone
    bpy.context.view_layer.update()
    ob.matrix_world = world


def bone_pts(arm, name):
    b = arm.data.bones[name]
    return arm.matrix_world @ b.head_local, arm.matrix_world @ b.tail_local


def build():
    if bpy.context.window is None:                      # headless: build in the factory scene, emptied
        sc = bpy.context.scene
        for o in list(sc.objects):
            bpy.data.objects.remove(o, do_unlink=True)
    elif SCENE in bpy.data.scenes:
        sc = bpy.data.scenes[SCENE]
        for o in list(sc.objects):
            bpy.data.objects.remove(o, do_unlink=True)
        bpy.context.window.scene = sc
    else:
        sc = bpy.data.scenes.new(SCENE)
        bpy.context.window.scene = sc
    M = materials()
    arm = import_rig()
    arm.data.pose_position = "REST"
    bpy.context.view_layer.update()
    parts = []

    def add(ob, bone):
        attach(ob, arm, bone)
        parts.append(ob)
        return ob

    # Torso: hips, belly and a high shoulder hump that the small head sinks into.
    add(rock("db_hips", Vector((0, 0.04, 0.95)), (0.32, 0.26, 0.19), M["bark"], rough=0.12), "pelvis")
    add(rock("db_belly", Vector((0, 0.04, 1.20)), (0.38, 0.30, 0.24), M["bark"], rough=0.12), "spine_01")
    add(rock("db_chest", Vector((0, 0.07, 1.38)), (0.46, 0.33, 0.23), M["bark"], rough=0.12), "spine_02")
    add(rock("db_hump", Vector((0, 0.16, 1.55)), (0.52, 0.32, 0.22), M["bark"], rough=0.14), "spine_03")

    # Root skirt: thick roots hanging from the hips over the thighs, so the legs read as short stumps.
    for i in range(9):
        ang = math.pi * (0.15 + 0.7 * i / 8)            # front half-ring
        for back_side in (False, True):
            side_y = 1.0 if back_side else -1.0      # -Y is the front
            top = Vector((0.30 * math.cos(ang), 0.04 + side_y * 0.24 * math.sin(ang), 0.98))
            bot = top + Vector((rng.uniform(-0.04, 0.04) + top.x * 0.15, (top.y - 0.04) * 0.25, -rng.uniform(0.30, 0.42)))
            add(limb(f"db_root_skirt_{'b' if back_side else 'f'}{i}", top, bot, 0.065, 0.025, M["bark"], rough=0.2, segs=6, rings=4), "pelvis")

    # FRONT armour (the gameplay read): overlapping angular basalt slabs over chest, belly, hips and face.
    # Rounded, smaller plates that follow the chest's curve (pectorals, sternum, belly): smooth-shaded, not slabs.
    slabs = [  # (x, z, half-width, half-height, bone)
        (-0.15, 1.44, 0.16, 0.10, "spine_03"), (0.15, 1.44, 0.16, 0.10, "spine_03"),
        (0.00, 1.28, 0.19, 0.09, "spine_02"), (0.00, 1.12, 0.17, 0.07, "spine_01"),
    ]
    for i, (x, z, hw, hh, bone) in enumerate(slabs):
        add(rock(f"db_plate_{i}", Vector((x, -0.21, z)), (hw, 0.10, hh), M["basalt"],
                 rough=0.04, facet=0.0, subdiv=3, smooth=True), bone)

    # Head: small, sunk between the shoulders, stone face and two faint cold eyes.
    add(rock("db_head", Vector((0, -0.08, 1.60)), (0.15, 0.15, 0.13), M["bark"], rough=0.10), "Head")
    add(rock("db_face_plate", Vector((0, -0.19, 1.60)), (0.14, 0.06, 0.12), M["basalt"], rough=0.08, subdiv=2, flat_front=0.5), "Head")
    add(rock("db_brow", Vector((0, -0.21, 1.67)), (0.15, 0.05, 0.035), M["basalt"], rough=0.05, subdiv=2), "Head")
    for s in (-1, 1):
        add(rock(f"db_eye_{'l' if s > 0 else 'r'}", Vector((0.05 * s, -0.25, 1.625)), (0.02, 0.012, 0.013), M["eye"], rough=0.0, subdiv=2), "Head")

    # Arms: thick upper arms, HUGE forearms ending in stone fists far past the hands (they nearly reach the ground).
    for s, side in ((1, "l"), (-1, "r")):
        add(rock(f"db_shoulder_{side}", Vector((0.34 * s, 0.06, 1.52)), (0.22, 0.22, 0.20), M["bark"], rough=0.12), f"clavicle_{side}")
        add(rock(f"db_shoulder_plate_{side}", Vector((0.36 * s, -0.10, 1.58)), (0.19, 0.12, 0.11), M["basalt"], rough=0.08, subdiv=2), f"clavicle_{side}")
        add(rock(f"db_moss_shoulder_{side}", Vector((0.36 * s, 0.06, 1.715)), (0.19, 0.17, 0.025), M["moss"], rough=0.5), f"clavicle_{side}")
        for k in range(4):  # moss strands hanging off the shoulder edge
            top = Vector((0.36 * s + rng.uniform(-0.14, 0.14), 0.06 + rng.uniform(-0.12, 0.12), 1.70))
            top += (top - Vector((0.36 * s, 0.06, 1.70))).normalized() * 0.10
            add(limb(f"db_moss_strand_{side}{k}", top, top + Vector((0, 0, -rng.uniform(0.10, 0.22))), 0.022, 0.006, M["moss"], segs=5, rings=3), f"clavicle_{side}")
        add(limb(f"db_upperarm_{side}", Vector((0.30 * s, 0.07, 1.44)), Vector((0.52 * s, 0.07, 1.44)), 0.15, 0.17, M["bark"]), f"upperarm_{side}")
        add(limb(f"db_forearm_{side}", Vector((0.48 * s, 0.07, 1.44)), Vector((1.16 * s, 0.07, 1.44)), 0.19, 0.27, M["bark"], rough=0.14), f"lowerarm_{side}")
        add(rock(f"db_forearm_plate_{side}", Vector((0.84 * s, -0.14, 1.47)), (0.32, 0.09, 0.17), M["basalt"], rough=0.08, subdiv=2, flat_front=0.4), f"lowerarm_{side}")
        add(rock(f"db_fist_{side}", Vector((1.32 * s, 0.05, 1.42)), (0.23, 0.21, 0.21), M["basalt"], rough=0.12, subdiv=2), f"hand_{side}")
        for k in range(3):  # hanging root strands at the elbow
            top = Vector((0.50 * s + 0.05 * k * s, 0.12 + 0.04 * k, 1.36))
            add(limb(f"db_elbow_root_{side}{k}", top, top + Vector((0.02 * s, 0.02, -0.22 - 0.06 * k)), 0.025, 0.01, M["bark"], segs=5, rings=3), f"lowerarm_{side}")

    # Legs: short stump legs widening into root-splayed feet.
    for s, side in ((1, "l"), (-1, "r")):
        add(limb(f"db_thigh_{side}", Vector((0.15 * s, 0.0, 0.95)), Vector((0.15 * s, 0.0, 0.53)), 0.19, 0.18, M["bark"]), f"thigh_{side}")
        add(limb(f"db_calf_{side}", Vector((0.15 * s, 0.0, 0.55)), Vector((0.15 * s, 0.02, 0.06)), 0.18, 0.21, M["bark"], flare=0.45), f"calf_{side}")
        add(rock(f"db_knee_plate_{side}", Vector((0.15 * s, -0.15, 0.56)), (0.09, 0.06, 0.08), M["basalt"], rough=0.04, facet=0.0, subdiv=3, smooth=True), f"calf_{side}")
        add(rock(f"db_foot_{side}", Vector((0.15 * s, -0.06, 0.05)), (0.19, 0.25, 0.06), M["bark"], rough=0.2), f"foot_{side}")

    # BACK weakness: cracks of pale root flesh with glowing amber sap, laid ON the back surface by ray casting.
    bpy.context.view_layer.update()
    deps = bpy.context.evaluated_depsgraph_get()
    back = Vector((0, 1, 0))

    def on_back(x, z):
        hit, loc, nrm, _, ob, _ = bpy.context.scene.ray_cast(deps, Vector((x, 3.0, z)), Vector((0, -1, 0)))
        return (loc + nrm * 0.012, nrm, ob.parent_bone) if hit else (None, None, None)

    # Four long cracks run from the shoulder hump down to the waist. A crack crosses several chunks that bend with
    # different bones, so it is cut into one strip per bone; consecutive strips share their joint point, so the line
    # reads as continuous and never lifts off the surface when the spine bends.
    for i, x0 in enumerate((-0.27, -0.09, 0.10, 0.28)):
        x = x0 + rng.uniform(-0.03, 0.03)
        z = 1.70
        runs, run, run_bone, nrm = [], [], None, back
        while z > 0.92:
            p, n, bone = on_back(x, z)
            if p is not None:
                if run_bone is not None and bone != run_bone:
                    runs.append((run_bone, run, nrm))
                    run = [run[-1]]                         # share the joint with the next strip
                run.append(p)
                run_bone, nrm = bone, n
            z -= 0.04
            x += rng.uniform(-0.025, 0.025) + (0.008 if x0 < 0 else -0.008)
        if run_bone is not None:
            runs.append((run_bone, run, nrm))
        for j, (bone, pts, n) in enumerate(runs):
            if len(pts) < 2:
                continue
            ends = dict(taper_start=j == 0, taper_end=j == len(runs) - 1)
            add(strip(f"db_crack_flesh_{i}_{j}", pts, 0.04, M["root"], n, **ends), bone)
            add(strip(f"db_crack_sap_{i}_{j}", [q + n * 0.006 for q in pts], 0.017, M["sap"], n, **ends), bone)

    for ob in parts:
        if ob.name.startswith(("db_crack", "db_eye")):
            continue                                    # flat decals and the eyes get no hull
        if M["outline"] is None:
            break
        add_outline(ob, M["outline"], 0.012 if ob.name.startswith(("db_moss_strand", "db_elbow_root", "db_root_skirt")) else 0.018)

    turntable = bpy.data.objects.new("db_turntable", None)   # the actions own the rig transform; turn this instead
    bpy.context.scene.collection.objects.link(turntable)
    arm.parent = turntable
    arm.scale = (RIG_SCALE,) * 3
    arm.data.pose_position = "POSE"
    bpy.context.view_layer.update()
    top = max((o.matrix_world @ Vector(c)).z for o in parts for c in o.bound_box)
    print(f"deep_bark: {len(parts)} parts, height {top:.2f} m (target {WORLD_HEIGHT_M})")
    return arm, parts


DIRS = (("s", 0), ("se", 45), ("e", 90), ("ne", 135), ("n", 180))  # west side mirrored in game
PITCH_DEG = 40.0          # view_pitch_deg of the enemy sheets (03_enemies.md)
CELL_M = 3.4              # ortho frame width in metres


def setup_camera(sc, center_z=WORLD_HEIGHT_M * 0.5):
    """Fixed game camera (ortho, 40 deg pitch) + sun, as in tools/render_protagonist_3d.py."""
    pitch = math.radians(PITCH_DEG)
    cam_data = bpy.data.cameras.get("db_cam") or bpy.data.cameras.new("db_cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = CELL_M
    cam = bpy.data.objects.get("db_cam") or bpy.data.objects.new("db_cam", cam_data)
    if cam.name not in sc.collection.objects:
        sc.collection.objects.link(cam)
    sc.camera = cam
    fwd = Vector((0, math.cos(pitch), -math.sin(pitch)))
    cam.location = Vector((0, 0, center_z)) - fwd * 12
    cam.rotation_euler = (math.radians(90) - pitch, 0, 0)
    sc.render.resolution_x = 512
    sc.render.resolution_y = 512
    sc.render.film_transparent = True
    sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.eevee.taa_render_samples = 16
    sc.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.get("db_world") or bpy.data.worlds.new("db_world")
    sc.world = world
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.6, 0.7, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.25
    sun = bpy.data.lights.get("db_sun") or bpy.data.lights.new("db_sun", "SUN")
    sun.energy = 3.4
    sun.angle = math.radians(8)
    sun_obj = bpy.data.objects.get("db_sun") or bpy.data.objects.new("db_sun", sun)
    if sun_obj.name not in sc.collection.objects:
        sc.collection.objects.link(sun_obj)
    sun_obj.rotation_euler = (-Vector((-0.55, -0.6, 0.85))).to_track_quat("-Z", "Y").to_euler()
    if STYLE == "pbr":
        # Real light: warm key sun with soft shadows, a cool sky fill, screen-space AO/GI so chunks settle into
        # each other, filmic (AgX) tone mapping.
        sun.energy = 4.5
        sun.angle = math.radians(14)
        sun.color = (1.0, 0.95, 0.86)
        world.node_tree.nodes["Background"].inputs[0].default_value = (0.50, 0.60, 0.72, 1)
        world.node_tree.nodes["Background"].inputs[1].default_value = 0.65
        sc.view_settings.view_transform = "AgX"
        try:
            sc.view_settings.look = "AgX - Medium High Contrast"
        except TypeError:
            pass
        sc.eevee.taa_render_samples = 48
        for attr, value in (("use_shadows", True), ("use_raytracing", True), ("use_gtao", True),
                            ("fast_gi_method", "GLOBAL_ILLUMINATION"), ("horizon_quality", 0.75)):
            try:
                setattr(sc.eevee, attr, value)
            except (AttributeError, TypeError):
                pass
    return cam


def render_directions(arm, out_dir, prefix="ref"):
    """One still per drawn direction (S, SE, E, NE, N), turning the rig about Z."""
    sc = bpy.context.scene
    setup_camera(sc)
    os.makedirs(out_dir, exist_ok=True)
    paths = []
    turntable = arm.parent
    for dname, yaw in DIRS:
        turntable.rotation_euler = (0, 0, math.radians(yaw))
        sc.render.filepath = os.path.join(out_dir, f"{prefix}_{dname}.png")
        bpy.ops.render.render(write_still=True)
        paths.append(sc.render.filepath)
    turntable.rotation_euler = (0, 0, 0)
    return paths


PIXELS_PER_M = 96          # V85: 3D-rendered sprites at 1.5x the painted density (one 4096 sheet per creature)
FRAME_M = 3.9              # square render frame side, metres (cropped by the packer)
FRAME_CENTER_Z = 1.45      # high enough for the wind-up fists (~2.7 m) in every view

# ----------------------------------------------------------------------------------------------- keyed poses
# The creature's own moves (03_enemies.md §3) are posed per frame by aiming bones in armature space (front = -Y,
# up = +Z, the "l" side = +X), starting from the rest T-pose; stock UAL1 actions cover idle, walk and hurt.

def _v(x, y, z):
    return Vector((x, y, z)).normalized()


def _reset_pose(arm):
    arm.animation_data.action = None
    for pb in arm.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = (1, 0, 0, 0)
        pb.location = (0, 0, 0)
        pb.scale = (1, 1, 1)
    bpy.context.view_layer.update()


def _aim(arm, bone, direction):
    """Turn `bone` (minimal rotation from its current posed orientation) so its Y axis points along `direction`."""
    bpy.context.view_layer.update()
    pb = arm.pose.bones[bone]
    m = pb.matrix.copy()
    rot = m.to_3x3()
    q = rot.col[1].normalized().rotation_difference(direction.normalized())
    pb.matrix = Matrix.Translation(m.translation) @ (q.to_matrix() @ rot).to_4x4()


def _lean(degrees):
    """Spine bones aimed up-and-forward, the bend spread over three bones (positive = toward the front)."""
    dirs = []
    for k in range(1, 4):
        a = math.radians(degrees * k / 3)
        dirs.append(Vector((0, -math.sin(a), math.cos(a))))
    return dirs


def pose(arm, lean=0.0, drop=0.0, arms=None, legs=None, head=0.0):
    _reset_pose(arm)
    if drop:
        bpy.context.view_layer.update()
        pb = arm.pose.bones["pelvis"]
        m = pb.matrix.copy()
        m.translation.z -= drop
        pb.matrix = m
    for bone, d in zip(("spine_01", "spine_02", "spine_03"), _lean(lean)):
        _aim(arm, bone, d)
    if head:
        a = math.radians(lean + head)
        _aim(arm, "neck_01", Vector((0, -math.sin(a), math.cos(a))))
    for side, s in (("l", 1), ("r", -1)):
        upper, lower = (arms or RELAXED_ARMS)
        _aim(arm, f"upperarm_{side}", _v(upper[0] * s, upper[1], upper[2]))
        _aim(arm, f"lowerarm_{side}", _v(lower[0] * s, lower[1], lower[2]))
        if legs:
            thigh, calf = legs
            _aim(arm, f"thigh_{side}", _v(thigh[0] * s, thigh[1], thigh[2]))
            _aim(arm, f"calf_{side}", _v(calf[0] * s, calf[1], calf[2]))
    bpy.context.view_layer.update()


def _mix(a, b, t):
    return tuple((Vector(x).lerp(Vector(y), t)).to_tuple() for x, y in zip(a, b))


RELAXED_ARMS = ((0.35, 0.0, -1.0), (0.15, -0.30, -1.0))
GUARD_ARMS = ((0.55, -0.85, -0.05), (-0.45, -0.30, 1.0))        # forearms crossed up in front of the face
RAISED_ARMS = ((0.45, -0.70, 0.20), (0.05, 0.80, 0.30))          # wind-up: elbows at shoulder height, fists cocked
                                                                # behind the head (~2.7 m; overhead fists leave the frame)
SLAM_ARMS = ((0.22, -0.90, -0.40), (0.08, -0.55, -0.85))        # fists driven into the ground in front
KNEEL_LEGS = ((0.0, -0.75, -0.65), (0.0, 0.45, -0.90))


def clip_alert(arm, fi, parts):
    pose(arm, lean=4 * fi, arms=_mix(RELAXED_ARMS, GUARD_ARMS, fi / 2), head=-6 * fi)


def clip_attack(arm, fi, parts):
    keys = [
        dict(lean=0, arms=RELAXED_ARMS),
        dict(lean=-8, arms=_mix(RELAXED_ARMS, RAISED_ARMS, 0.7)),
        dict(lean=-12, arms=RAISED_ARMS, drop=-0.04),
        dict(lean=34, arms=SLAM_ARMS, drop=0.14),                   # impact (frame 4 of 6)
        dict(lean=38, arms=SLAM_ARMS, drop=0.16),
        dict(lean=16, arms=_mix(SLAM_ARMS, RELAXED_ARMS, 0.6), drop=0.06),
    ]
    pose(arm, **keys[fi])


def clip_death(arm, fi, parts):
    """Staggers, hunches, then the stone crust gives way and the body crumbles in place into a mound of rock and dead
    roots (03_enemies.md §3).

    It collapses downward, not forward: the sheet's ground line is the front of the idle feet (as for every sprite),
    so anything spread toward the camera would be cut off in the views that face it."""
    keys = [
        dict(lean=-10, arms=_mix(RELAXED_ARMS, GUARD_ARMS, 0.3)),
        dict(lean=20, drop=0.08, arms=_mix(RELAXED_ARMS, SLAM_ARMS, 0.35), head=15),
    ]
    pose(arm, **keys[min(fi, 1)])
    if fi < 2:
        return
    t = (fi - 1) / 4                                             # 0.25, 0.5, 0.75, 1
    ease = 1 - (1 - t) ** 2
    crumble = random.Random(SEED + 7)                            # same scatter on every frame and direction
    for ob in parts:
        if ob.name.startswith(("db_crack", "db_eye")):
            ob.hide_render = True                                # the crust breaks: decals and the eyes' glow go out
            continue
        mw = ob.matrix_world.copy()
        loc, rot, scl = mw.decompose()
        lo = min((mw @ Vector(c)).z for c in ob.bound_box)
        rest_z = loc.z - lo                                       # how high the chunk's centre sits when it lies down
        # Pulled in over the feet and stacked: higher chunks stay a little higher, so it reads as a mound.
        # The big bark chunks sink lowest; stone plates, fists and moss settle on top and around them, so the
        # mound shows rock and roots rather than one brown lump.
        big = ob.name.startswith(("db_hump", "db_chest", "db_belly", "db_hips", "db_thigh", "db_calf", "db_head",
                                  "db_shoulder_l", "db_shoulder_r", "db_upperarm", "db_forearm_l", "db_forearm_r"))
        spread = 0.18 if big else 0.24
        lift = 0.45 if big else 0.75 + loc.z * 0.12
        target = Vector((loc.x * spread + crumble.uniform(-0.08, 0.08), loc.y * spread + crumble.uniform(-0.08, 0.08),
                         rest_z * lift + crumble.uniform(0.0, 0.04)))
        spin = Matrix.Rotation(math.radians(crumble.uniform(-1, 1) * (25 if big else 70) * ease), 4,  # long chunks tip less
                               _v(crumble.uniform(-1, 1), crumble.uniform(-1, 1), 0.3))
        ob.matrix_world = Matrix.Translation(loc.lerp(target, ease)) @ spin @ rot.to_matrix().to_4x4() \
            @ Matrix.Diagonal(scl).to_4x4()


# Enemy clips the game asks for (EnemyView): name -> (UAL1 action or keyed-pose function, frames, fps, loop, impact).
CLIPS = {
    "idle": ("Idle_Loop", 4, 5, True, None),
    "patrol": ("Walk_Loop", 6, 6, True, None),                   # slow, heavy steps
    "alert": (clip_alert, 3, 8, False, None),
    "attack": (clip_attack, 6, 10, False, 3),
    "hurt": ("Hit_Chest", 2, 8, False, None),
    "death": (clip_death, 6, 7, False, None),
}


def sample_frames(action, count, loop):
    a, b = action.frame_range
    if loop:
        return [a + (b - a) * i / count for i in range(count)]
    return [a + (b - a) * i / max(1, count - 1) for i in range(count)]


def render_clips(arm, out_dir):
    """Raw frames <out>/<clip>_<dir>_<i>.png at PIXELS_PER_M, plus manifest.json with clip timing and the feet pixel."""
    import json
    from bpy_extras.object_utils import world_to_camera_view

    sc = bpy.context.scene
    cam = setup_camera(sc, FRAME_CENTER_Z)
    cam.data.ortho_scale = FRAME_M
    res = round(FRAME_M * PIXELS_PER_M)
    sc.render.resolution_x = res
    sc.render.resolution_y = res
    turntable = arm.parent
    os.makedirs(out_dir, exist_ok=True)
    bpy.context.view_layer.update()
    feet = world_to_camera_view(sc, cam, Vector((0, 0, 0)))
    manifest = {"pixels_per_m": PIXELS_PER_M, "frame_px": res, "world_height_m": WORLD_HEIGHT_M,
                "view_pitch_deg": PITCH_DEG, "feet_px": [feet.x * res, (1 - feet.y) * res], "clips": {}}
    parts = [o for o in sc.objects if o.parent == arm]
    bases = {o.name: o.matrix_basis.copy() for o in parts}
    for clip, (source, count, fps, loop, impact) in CLIPS.items():
        keyed = callable(source)
        if not keyed:
            action = bpy.data.actions[source]
            arm.animation_data.action = action
            frames = sample_frames(action, count, loop)
        for fi in range(count):
            for o in parts:                                      # undo the previous frame's crumble
                o.matrix_basis = bases[o.name]
                o.hide_render = False
            turntable.rotation_euler = (0, 0, 0)
            if keyed:
                source(arm, fi, parts)
            else:
                frame = frames[fi]
                sc.frame_set(int(frame), subframe=frame - int(frame))
            for dname, yaw in DIRS:
                turntable.rotation_euler = (0, 0, math.radians(yaw))
                sc.render.filepath = os.path.join(out_dir, f"{clip}_{dname}_{fi}.png")
                bpy.ops.render.render(write_still=True)
        manifest["clips"][clip] = {"frames": count, "fps": fps, "loop": loop, "impact": impact,
                                   "source": source.__name__ if keyed else source}
        print("CLIP", clip, "done", flush=True)
    for o in parts:
        o.matrix_basis = bases[o.name]
        o.hide_render = False
    turntable.rotation_euler = (0, 0, 0)
    with open(os.path.join(out_dir, "manifest.json"), "w") as fh:
        json.dump(manifest, fh, indent=2)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    arm, _ = build()
    if "--render-clips" in argv:
        render_clips(arm, argv[argv.index("--render-clips") + 1])
    if "--save-blend" in argv:
        bpy.ops.wm.save_as_mainfile(filepath=argv[argv.index("--save-blend") + 1])


if bpy.app.background:
    main()
