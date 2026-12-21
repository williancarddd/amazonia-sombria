#!/usr/bin/env python3
"""Render crisp stylized 2D pixel-art equipment icons (normal + broken) from 3D weapon meshes in Blender 4.5 LTS.

Outputs 512x512 crisp pixel-art-stylized PNGs on solid white (#FFFFFF) into content-src/art/icons/raw/
so tools/pack_ui_art.py packs them seamlessly into Content/UI/Icons/Items/equipment_sheet.png.

Usage:
    ~/Applications/blender-4.5.17-linux-x64/blender -b --factory-startup --python tools/render_weapon_icons_3d.py
"""
import math
import os
import sys

OUT_DIR = os.path.abspath("content-src/art/icons/raw")
WEAPONS = [
    "igapo_staff",
    "paxiuba_blowgun",
    "cold_ash_blade",
    "harpia_claws",
    "ancients_rod",
]


def postprocess_raw_icons(raw_dir):
    from PIL import Image, ImageFilter

    os.makedirs(OUT_DIR, exist_ok=True)
    for wid in WEAPONS:
        for broken in (False, True):
            suffix = "_broken" if broken else ""
            raw_path = os.path.join(raw_dir, f"{wid}{suffix}.png")
            out_path = os.path.join(OUT_DIR, f"override_{wid}{suffix}.png")
            raw = Image.open(raw_path).convert("RGBA")

            bbox = raw.getbbox()
            cropped = raw.crop(bbox)
            w, h = cropped.size
            scale = 56.0 / max(w, h)
            nw, nh = max(1, round(w * scale)), max(1, round(h * scale))
            small = cropped.resize((nw, nh), Image.NEAREST)

            canvas = Image.new("RGBA", (64, 64), (0, 0, 0, 0))
            canvas.paste(small, ((64 - nw) // 2, (64 - nh) // 2), small)

            alpha = canvas.getchannel("A").point(lambda v: 255 if v >= 96 else 0)
            canvas.putalpha(alpha)
            dilated = alpha.filter(ImageFilter.MaxFilter(3))
            outline = Image.new("RGBA", (64, 64), (28, 18, 12, 255))
            outline.putalpha(dilated)
            combined = Image.alpha_composite(outline, canvas)

            up = combined.resize((512, 512), Image.NEAREST)
            white_bg = Image.new("RGBA", (512, 512), (255, 255, 255, 255))
            final = Image.alpha_composite(white_bg, up).convert("RGB")
            final.save(out_path)
            print(f"[icon3d] saved {out_path}", flush=True)


if "--postprocess" in sys.argv:
    idx = sys.argv.index("--postprocess")
    postprocess_raw_icons(sys.argv[idx + 1])
    sys.exit(0)

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector


def clear_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def srgb_to_lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def make_toon_mat(name, rgb, broken=False, emit=0.0):
    r, g, b = rgb
    if broken:
        # Muted, faded, weathered look for broken state (D12)
        lum = 0.299 * r + 0.587 * g + 0.114 * b
        r = int(r * 0.55 + lum * 0.35)
        g = int(g * 0.55 + lum * 0.35)
        b = int(b * 0.55 + lum * 0.35)
        emit *= 0.2

    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()

    out = nt.nodes.new("ShaderNodeOutputMaterial")
    if emit > 0.0:
        em = nt.nodes.new("ShaderNodeEmission")
        em.inputs["Color"].default_value = (srgb_to_lin(r), srgb_to_lin(g), srgb_to_lin(b), 1.0)
        em.inputs["Strength"].default_value = 1.0 + emit
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
        return mat

    # 3-step cel-shaded toon look (dark shadow, midtone, warm highlight)
    diff = nt.nodes.new("ShaderNodeBsdfDiffuse")
    diff.inputs["Color"].default_value = (1.0, 1.0, 1.0, 1.0)
    s2r = nt.nodes.new("ShaderNodeShaderToRGB")
    ramp = nt.nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.interpolation = "CONSTANT"
    elems = ramp.color_ramp.elements
    elems[0].position = 0.0
    elems[0].color = (srgb_to_lin(int(r * 0.48)), srgb_to_lin(int(g * 0.45)), srgb_to_lin(int(b * 0.44)), 1.0)
    elems[1].position = 0.32
    elems[1].color = (srgb_to_lin(r), srgb_to_lin(g), srgb_to_lin(b), 1.0)
    hi = ramp.color_ramp.elements.new(0.72)
    hi.color = (
        srgb_to_lin(min(255, int(r * 1.28 + 18))),
        srgb_to_lin(min(255, int(g * 1.24 + 14))),
        srgb_to_lin(min(255, int(b * 1.18 + 10))),
        1.0,
    )
    nt.links.new(diff.outputs["BSDF"], s2r.inputs["Shader"])
    nt.links.new(s2r.outputs["Color"], ramp.inputs["Fac"])
    nt.links.new(ramp.outputs["Color"], out.inputs["Surface"])
    return mat


def lathe_part(profile, segs=12, sx=1.0, sy=1.0, origin=Vector((0, 0, 0)), rot=Euler((0, 0, 0))):
    def build(bm):
        m = Matrix.Translation(origin) @ rot.to_matrix().to_4x4()
        rings = []
        for z, r in profile:
            if r <= 1e-6:
                rings.append([bm.verts.new(m @ Vector((0, 0, z)))])
            else:
                ring = []
                for i in range(segs):
                    a = 2 * math.pi * i / segs
                    ring.append(bm.verts.new(m @ Vector((math.cos(a) * r * sx, math.sin(a) * r * sy, z))))
                rings.append(ring)
        for a, b in zip(rings, rings[1:]):
            if len(a) == 1 and len(b) > 1:
                for i in range(segs):
                    bm.faces.new((a[0], b[i], b[(i + 1) % segs]))
            elif len(a) > 1 and len(b) == 1:
                for i in range(segs):
                    bm.faces.new((a[(i + 1) % segs], a[i], b[0]))
            elif len(a) > 1 and len(b) > 1:
                for i in range(segs):
                    bm.faces.new((a[i], a[(i + 1) % segs], b[(i + 1) % segs], b[i]))
    return build


def sphere_part(center, radii, segs=12):
    def build(bm):
        res = bmesh.ops.create_uvsphere(bm, u_segments=segs, v_segments=max(6, segs // 2 + 2), radius=1.0)
        for v in res["verts"]:
            v.co = Vector((v.co.x * radii[0], v.co.y * radii[1], v.co.z * radii[2])) + center
    return build


def card_part(base, down, side, length, width):
    def build(bm):
        a = bm.verts.new(base)
        b = bm.verts.new(base + down * (length * 0.35) + side * (width / 2))
        c = bm.verts.new(base + down * length)
        d = bm.verts.new(base + down * (length * 0.35) - side * (width / 2))
        bm.faces.new((a, b, c, d))
    return build


def build_mesh_obj(name, parts):
    bm = bmesh.new()
    mats = []
    for fn, mat in parts:
        n0 = len(bm.faces)
        fn(bm)
        if mat not in mats:
            mats.append(mat)
        idx = mats.index(mat)
        bm.faces.ensure_lookup_table()
        for f in list(bm.faces)[n0:]:
            f.material_index = idx
            f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


def build_weapon_icon_mesh(weapon_id, broken):
    # Bold chunky proportions tuned specifically for 64x64 inventory icon readability
    igapo_wood = make_toon_mat("igapo_wood", (84, 62, 46), broken)
    vine = make_toon_mat("vine", (76, 118, 54), broken)
    crystal = make_toon_mat("crystal", (74, 224, 214), broken, emit=0.35)
    feather = make_toon_mat("feather", (164, 182, 194), broken)
    feather_dark = make_toon_mat("feather_dark", (82, 96, 112), broken)
    paxiuba = make_toon_mat("paxiuba", (78, 46, 28), broken)
    urucum = make_toon_mat("urucum", (196, 56, 38), broken)
    bone = make_toon_mat("bone", (222, 206, 174), broken)
    ash_blade = make_toon_mat("ash_blade", (174, 188, 198), broken)
    obsidian = make_toon_mat("obsidian", (42, 40, 52), broken)
    cotton = make_toon_mat("cotton", (172, 152, 118), broken)
    leather = make_toon_mat("leather", (112, 74, 44), broken)
    talon = make_toon_mat("talon", (52, 48, 56), broken)
    relic_wood = make_toon_mat("relic_wood", (82, 54, 34), broken)
    relic_gold = make_toon_mat("relic_gold", (236, 188, 72), broken)
    relic_amber = make_toon_mat("relic_amber", (255, 196, 68), broken, emit=0.45)
    crack_dark = make_toon_mat("crack_dark", (32, 24, 20), False)

    if weapon_id == "igapo_staff":
        parts = [
            (lathe_part([(0.00, 0.0), (0.02, 0.042), (0.55, 0.045), (1.02, 0.056), (1.10, 0.0)]), igapo_wood),
            (lathe_part([(0.34, 0.052), (0.52, 0.052)]), vine),
            (lathe_part([(0.96, 0.068), (1.08, 0.068)]), vine),
            # Left prong
            (lathe_part([(1.02, 0.030), (1.16, 0.036), (1.30, 0.024), (1.36, 0.0)],
                        origin=Vector((0.095, 0.0, 0.0)), rot=Euler((0, -0.18, 0))), igapo_wood),
            # Right prong (snapped shorter when broken)
            (lathe_part([(1.02, 0.030), (1.14, 0.034), (1.20 if broken else 1.36, 0.0)],
                        origin=Vector((-0.095, 0.0, 0.0)), rot=Euler((0, 0.18, 0))), igapo_wood),
            # Turquoise crystal orb (chipped/smaller when broken)
            (sphere_part(Vector((0.0, 0.0, 1.22)), (0.082, 0.075, 0.105) if not broken else (0.065, 0.060, 0.075)), crystal),
            # Hanging heron feathers (broad side facing camera along -Y)
            (card_part(Vector((0.06, -0.02, 0.98)), Vector((0.42, 0.0, -0.90)).normalized(), Vector((0.90, 0.0, 0.42)).normalized(), 0.34, 0.13), feather),
            (card_part(Vector((-0.06, -0.02, 0.95)), Vector((-0.44, 0.0, -0.89)).normalized(), Vector((0.89, 0.0, -0.44)).normalized(), 0.25 if broken else 0.30, 0.11), feather_dark),
        ]
        if broken:
            parts.append((lathe_part([(-0.025, 0.056), (0.025, 0.056)], origin=Vector((0.0, 0.0, 0.66)), rot=Euler((0, 0.28, 0))), crack_dark))
            parts.append((card_part(Vector((0.04, -0.02, 0.44)), Vector((0.75, 0.0, -0.66)).normalized(), Vector((0.66, 0.0, 0.75)).normalized(), 0.20, 0.045), vine))
        return build_mesh_obj(weapon_id, parts)

    if weapon_id == "paxiuba_blowgun":
        parts = [
            (lathe_part([(0.00, 0.0), (0.01, 0.068), (0.09, 0.072), (0.17, 0.042),
                         (1.18, 0.036), (1.26, 0.038), (1.26, 0.0)]), paxiuba),
            (lathe_part([(1.12, 0.054), (1.22, 0.050)]), bone),
            (lathe_part([(0.12, 0.050), (0.20, 0.050)]), urucum),
            (lathe_part([(0.42, 0.047), (0.50, 0.047)]), urucum),
            (lathe_part([(0.50, 0.045), (0.56, 0.045)]), vine),
            (lathe_part([(0.78, 0.045), (0.86, 0.045)]), urucum),
            (lathe_part([(0.86, 0.043), (0.92, 0.043)]), vine),
            # Thorn sight spike at muzzle
            (lathe_part([(0.0, 0.024), (0.10, 0.0)], origin=Vector((0.035, 0.0, 1.17)), rot=Euler((0, 0.75, 0)), segs=6), bone),
        ]
        if broken:
            parts.append((lathe_part([(-0.025, 0.050), (0.025, 0.050)], origin=Vector((0.0, 0.0, 0.66)), rot=Euler((0, 0.35, 0))), crack_dark))
            parts.append((card_part(Vector((0.04, -0.02, 0.46)), Vector((0.72, 0.0, -0.70)).normalized(), Vector((0.70, 0.0, 0.72)).normalized(), 0.22, 0.040), urucum))
            parts.append((card_part(Vector((-0.04, -0.02, 0.82)), Vector((-0.72, 0.0, -0.70)).normalized(), Vector((0.70, 0.0, -0.72)).normalized(), 0.18, 0.036), urucum))
        return build_mesh_obj(weapon_id, parts)

    if weapon_id == "cold_ash_blade":
        tip_z = 0.88 if broken else 1.08
        parts = [
            (lathe_part([(0.00, 0.0), (0.04, 0.052), (0.28, 0.048), (0.30, 0.0)]), cotton),
            (sphere_part(Vector((0.0, 0.0, 0.03)), (0.068, 0.068, 0.062)), bone),
            # Carved bone crossguard
            (sphere_part(Vector((0.0, 0.0, 0.30)), (0.165, 0.055, 0.052)), bone),
            # Wide pale ash blade
            (lathe_part([(0.30, 0.0), (0.34, 0.115), (0.66, 0.125), (0.86, 0.082), (tip_z, 0.0)], sy=0.28), ash_blade),
            # Dark obsidian central vein
            (lathe_part([(0.32, 0.0), (0.36, 0.048), (0.72, 0.038), (tip_z - 0.06, 0.0)], sy=0.45, origin=Vector((-0.02, 0.0, 0.0))), obsidian),
        ]
        if broken:
            parts.append((lathe_part([(-0.024, 0.126), (0.024, 0.126)], sy=0.35, origin=Vector((0.0, 0.0, 0.62)), rot=Euler((0, 0.26, 0))), crack_dark))
            parts.append((card_part(Vector((0.05, -0.02, 0.18)), Vector((0.70, 0.0, -0.70)).normalized(), Vector((0.70, 0.0, 0.70)).normalized(), 0.22, 0.045), cotton))
        return build_mesh_obj(weapon_id, parts)

    if weapon_id == "harpia_claws":
        parts = [
            # Rugged leather knuckle grip
            (sphere_part(Vector((0.0, 0.0, 0.16)), (0.29, 0.09, 0.11)), leather),
            (lathe_part([(0.09, 0.088), (0.23, 0.088)], sx=2.9, sy=0.95), vine),
            # Hanging harpy feathers from grip (broad side facing camera)
            (card_part(Vector((-0.22, -0.02, 0.12)), Vector((-0.42, 0.0, -0.90)).normalized(), Vector((0.90, 0.0, -0.42)).normalized(), 0.28, 0.11), feather),
            (card_part(Vector((0.22, -0.02, 0.12)), Vector((0.42, 0.0, -0.90)).normalized(), Vector((0.90, 0.0, 0.42)).normalized(), 0.24, 0.10), feather_dark),
        ]
        # Three widely fanned, crisp harpy eagle talons
        claw_specs = [(-0.20, 0.74, -0.26), (0.0, 0.88, 0.0), (0.20, 0.50 if broken else 0.74, 0.26)]
        for xoff, length, tilt in claw_specs:
            parts.append((lathe_part([(0.0, 0.046), (0.18, 0.042), (0.34, 0.032)],
                                     origin=Vector((xoff, 0.0, 0.21)), rot=Euler((0, tilt, 0)), segs=10), bone))
            parts.append((lathe_part([(0.24, 0.038), (0.50, 0.028), (length, 0.0)],
                                     origin=Vector((xoff, 0.0, 0.21)), rot=Euler((0, tilt, 0)), segs=10), talon))
        if broken:
            parts.append((lathe_part([(-0.022, 0.044), (0.022, 0.044)], origin=Vector((0.0, 0.0, 0.56))), crack_dark))
            parts.append((card_part(Vector((0.02, -0.02, 0.09)), Vector((0.45, 0.0, -0.89)).normalized(), Vector((0.89, 0.0, 0.45)).normalized(), 0.24, 0.045), leather))
        return build_mesh_obj(weapon_id, parts)

    if weapon_id == "ancients_rod":
        parts = [
            (lathe_part([(0.00, 0.0), (0.02, 0.042), (0.60, 0.042), (1.05, 0.055), (1.14, 0.0)]), relic_wood),
            # Gold relic rings
            (lathe_part([(0.16, 0.052), (0.24, 0.052)]), relic_gold),
            (lathe_part([(0.58, 0.052), (0.66, 0.052)]), relic_gold),
            (lathe_part([(1.00, 0.068), (1.10, 0.068)]), relic_gold),
            # Bone-thorn crescent crown
            (lathe_part([(1.06, 0.032), (1.22, 0.040), (1.38, 0.024), (1.45, 0.0)],
                        origin=Vector((0.115, 0.0, 0.0)), rot=Euler((0, -0.22, 0))), bone),
            (lathe_part([(1.06, 0.032), (1.20, 0.036), (1.26 if broken else 1.45, 0.0)],
                        origin=Vector((-0.115, 0.0, 0.0)), rot=Euler((0, 0.22, 0))), bone),
            # Glowing golden-amber shard
            (lathe_part([(1.12, 0.0), (1.22, 0.088 if not broken else 0.064),
                         (1.34, 0.080 if not broken else 0.052), (1.42 if not broken else 1.35, 0.0)], segs=6), relic_amber),
            # Dark feathers (broad side facing camera)
            (card_part(Vector((0.065, -0.02, 1.00)), Vector((0.44, 0.0, -0.90)).normalized(), Vector((0.90, 0.0, 0.44)).normalized(), 0.34, 0.13), feather_dark),
            (card_part(Vector((-0.065, -0.02, 0.96)), Vector((-0.44, 0.0, -0.90)).normalized(), Vector((0.90, 0.0, -0.44)).normalized(), 0.28, 0.11), feather_dark),
        ]
        if broken:
            parts.append((lathe_part([(-0.025, 0.056), (0.025, 0.056)], origin=Vector((0.0, 0.0, 0.76)), rot=Euler((0, 0.28, 0))), crack_dark))
            parts.append((card_part(Vector((0.05, -0.02, 0.62)), Vector((0.72, 0.0, -0.70)).normalized(), Vector((0.70, 0.0, 0.72)).normalized(), 0.22, 0.042), relic_gold))
        return build_mesh_obj(weapon_id, parts)

    raise ValueError(f"Unknown weapon_id: {weapon_id}")


def render_icon(weapon_id, broken, out_path):
    clear_scene()
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.render.resolution_x = 512
    sc.render.resolution_y = 512
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"

    ob = build_weapon_icon_mesh(weapon_id, broken)

    # Diagonal RPG icon orientation (bottom-left to top-right, matching override_basalt_maul & override_ancients_spear)
    ob.rotation_euler = Euler((math.radians(8), math.radians(42), math.radians(-10)), "XYZ")
    bpy.context.view_layer.update()

    # Center bounding box at origin and scale to fill ~84% of ortho frame
    corners = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    xs = [c.x for c in corners]
    ys = [c.y for c in corners]
    zs = [c.z for c in corners]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    ob.location = Vector((-cx, -cy, -cz))
    bpy.context.view_layer.update()

    span = max(max(xs) - min(xs), max(zs) - min(zs))

    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = span * 1.18
    cam = bpy.data.objects.new("Cam", cam_data)
    sc.collection.objects.link(cam)
    cam.location = Vector((0.0, -4.0, 0.0))
    cam.rotation_euler = Euler((math.radians(90), 0.0, 0.0), "XYZ")
    sc.camera = cam

    # Warm key sun + cool rim light
    key_data = bpy.data.lights.new("Key", "SUN")
    key_data.energy = 3.2
    key = bpy.data.objects.new("Key", key_data)
    sc.collection.objects.link(key)
    key.rotation_euler = Euler((math.radians(48), math.radians(20), math.radians(-35)), "XYZ")

    fill_data = bpy.data.lights.new("Fill", "SUN")
    fill_data.energy = 1.1
    fill = bpy.data.objects.new("Fill", fill_data)
    sc.collection.objects.link(fill)
    fill.rotation_euler = Euler((math.radians(65), math.radians(-25), math.radians(140)), "XYZ")

    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    sc.render.filepath = out_path
    bpy.ops.render.render(write_still=True)
    print(f"[icon3d-raw] rendered {out_path}", flush=True)


def main():
    raw_dir = "/tmp/weapon_icons_raw"
    if "--raw-out" in sys.argv:
        raw_dir = sys.argv[sys.argv.index("--raw-out") + 1]
    os.makedirs(raw_dir, exist_ok=True)
    for wid in WEAPONS:
        render_icon(wid, False, os.path.join(raw_dir, f"{wid}.png"))
        render_icon(wid, True, os.path.join(raw_dir, f"{wid}_broken.png"))
    print("ICONS_3D_RAW_DONE", flush=True)


if __name__ == "__main__":
    main()
