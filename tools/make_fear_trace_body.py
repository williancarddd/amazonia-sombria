#!/usr/bin/env python3
"""Build the M3 Fear Trace body as a low static Blender model and baked OBJ atlas.

Outputs:
    content-src/art/props/fear_trace_body.blend
    Content/Structures/fear_trace_body.obj / .mtl / .png

The body lies on the ground, with the skull, ribs, and bone-and-vine amulet exposed between
low roots. All geometry and materials are original and deterministic.
"""
from __future__ import annotations

import argparse
import math
import os
import sys
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Vector

NAME = "fear_trace_body"
ROOT_DIR = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT_DIR / "Content/Structures"
BLEND_PATH = ROOT_DIR / "content-src/art/props/fear_trace_body.blend"


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    return scene


def make_material(name: str, dark: tuple[float, float, float], light: tuple[float, float, float], scale: float):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*dark, 1.0)
    mat.use_nodes = True
    nt = mat.node_tree
    nodes, links = nt.nodes, nt.links
    bsdf = next(n for n in nodes if n.type == "BSDF_PRINCIPLED")
    tex = nodes.new("ShaderNodeTexNoise")
    tex.inputs["Scale"].default_value = scale
    tex.inputs["Detail"].default_value = 2.0
    tex.inputs["Roughness"].default_value = 0.72
    ramp = nodes.new("ShaderNodeValToRGB")
    ramp.color_ramp.elements[0].position = 0.22
    ramp.color_ramp.elements[0].color = (*dark, 1.0)
    ramp.color_ramp.elements[1].position = 0.78
    ramp.color_ramp.elements[1].color = (*light, 1.0)
    links.new(tex.outputs["Fac"], ramp.inputs["Fac"])
    links.new(ramp.outputs["Color"], bsdf.inputs["Base Color"])
    return mat


def ellipsoid(name: str, pos: tuple[float, float, float], size: tuple[float, float, float], mat,
              rotation: tuple[float, float, float] = (0.0, 0.0, 0.0), segments: int = 16):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segments, ring_count=8, radius=1.0, location=pos)
    obj = bpy.context.object
    obj.name = name
    obj.scale = size
    obj.rotation_euler = rotation
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    obj.data.materials.append(mat)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def capsule(name: str, start: tuple[float, float, float], end: tuple[float, float, float], radius: float, mat):
    a, b = Vector(start), Vector(end)
    delta = b - a
    obj = ellipsoid(name, tuple((a + b) * 0.5), (radius, radius, delta.length * 0.5 + radius * 0.45), mat)
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(delta.normalized())
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return obj


def tube(name: str, points: list[tuple[float, float, float]], radius: float, mat, resolution: int = 8):
    curve = bpy.data.curves.new(name, "CURVE")
    curve.dimensions = "3D"
    curve.resolution_u = max(resolution, 2)
    curve.bevel_depth = radius
    curve.bevel_resolution = 1
    spline = curve.splines.new("BEZIER")
    spline.bezier_points.add(len(points) - 1)
    for point, co in zip(spline.bezier_points, points):
        point.co = co
        point.handle_left_type = "AUTO"
        point.handle_right_type = "AUTO"
    obj = bpy.data.objects.new(name, curve)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(mat)
    bpy.context.view_layer.objects.active = obj
    obj.select_set(True)
    bpy.ops.object.convert(target="MESH")
    obj = bpy.context.object
    obj.select_set(False)
    for poly in obj.data.polygons:
        poly.use_smooth = True
    return obj


def make_model():
    soil = make_material("Soil", (0.10, 0.075, 0.045), (0.25, 0.17, 0.085), 17.0)
    root = make_material("Root", (0.075, 0.045, 0.026), (0.28, 0.16, 0.075), 22.0)
    moss = make_material("Moss", (0.035, 0.09, 0.045), (0.18, 0.26, 0.08), 28.0)
    bone = make_material("Bone", (0.22, 0.16, 0.09), (0.55, 0.41, 0.23), 24.0)
    socket = make_material("Socket", (0.025, 0.018, 0.012), (0.09, 0.055, 0.028), 13.0)
    pendant = make_material("Pendant", (0.22, 0.12, 0.045), (0.62, 0.39, 0.12), 18.0)
    fungi = make_material("PaleFungi", (0.38, 0.40, 0.22), (0.88, 0.82, 0.48), 16.0)

    # Low, irregular soil bed keeps the silhouette grounded without becoming a flat card.
    ellipsoid("BurialBed", (0.0, 0.0, 0.035), (1.05, 0.73, 0.07), soil, segments=24)

    # Skull and jaw at the head end (negative X); dark orbital recesses face upward.
    ellipsoid("Skull", (-0.72, 0.0, 0.20), (0.24, 0.205, 0.14), bone)
    ellipsoid("Jaw", (-0.47, 0.0, 0.14), (0.13, 0.145, 0.045), bone)
    for side in (-1, 1):
        ellipsoid("EyeSocket", (-0.77, side * 0.075, 0.326), (0.068, 0.045, 0.016), socket)
        tube("BrowRidge", [(-0.85, side * 0.13, 0.33), (-0.79, side * 0.075, 0.345),
                            (-0.72, side * 0.025, 0.33)], 0.018, bone)
        capsule("CheekBone", (-0.70, side * 0.15, 0.295), (-0.53, side * 0.10, 0.25), 0.022, bone)
    ellipsoid("NasalCavity", (-0.59, 0.0, 0.318), (0.035, 0.027, 0.016), socket)
    for i in range(5):
        y = (i - 2) * 0.045
        ellipsoid("Teeth", (-0.40, y, 0.185), (0.018, 0.014, 0.02), bone, segments=8)

    # Spine and an open rib cage remain the dominant readable body shape.
    for i in range(7):
        x = -0.43 + i * 0.105
        ellipsoid("Vertebra", (x, 0.0, 0.205), (0.065, 0.062, 0.055), bone, segments=10)
    for i in range(6):
        x = -0.34 + i * 0.105
        tube("Rib", [(x - 0.045, -0.06, 0.235), (x - 0.02, -0.20, 0.28),
                      (x + 0.045, -0.34, 0.265), (x + 0.09, -0.39, 0.22)], 0.026, bone)
        tube("Rib", [(x - 0.045, 0.06, 0.235), (x - 0.02, 0.20, 0.28),
                      (x + 0.045, 0.34, 0.265), (x + 0.09, 0.39, 0.22)], 0.026, bone)
    # Pelvis and long bones of arms and legs.
    for side in (-1, 1):
        tube("Pelvis", [(0.20, 0.0, 0.19), (0.27, side * 0.14, 0.23),
                         (0.20, side * 0.25, 0.19), (0.08, side * 0.20, 0.18)], 0.055, bone)
        capsule("Femur", (0.24, side * 0.20, 0.18), (0.59, side * 0.28, 0.16), 0.055, bone)
        capsule("Shin", (0.61, side * 0.28, 0.15), (0.91, side * 0.33, 0.12), 0.038, bone)
        ellipsoid("Knee", (0.60, side * 0.28, 0.16), (0.075, 0.07, 0.065), bone, segments=10)
        # Arms rest beside the chest and stay clear of the amulet.
        capsule("Humerus", (-0.39, side * 0.28, 0.19), (-0.21, side * 0.53, 0.13), 0.038, bone)
        capsule("Forearm", (-0.22, side * 0.53, 0.13), (-0.49, side * 0.62, 0.11), 0.028, bone)
        for finger in range(3):
            yy = side * (0.59 + finger * 0.035)
            tube("Finger", [(-0.49, yy, 0.11), (-0.56, yy + side * 0.025, 0.09)], 0.012, bone, 1)

    # Bone-and-vine amulet lies across the upper ribs, visible from the fixed oblique camera.
    tube("AmuletCord", [(-0.40, -0.12, 0.31), (-0.20, 0.0, 0.34), (-0.40, 0.12, 0.31)], 0.012, root)
    ellipsoid("Amulet", (-0.28, 0.0, 0.365), (0.075, 0.052, 0.025), pendant, segments=12)
    tube("AmuletMark", [(-0.32, 0.0, 0.389), (-0.28, 0.025, 0.39), (-0.24, 0.0, 0.389),
                         (-0.28, -0.025, 0.39), (-0.32, 0.0, 0.389)], 0.006, bone, 1)

    # Roots frame the remains and cross only limbs/outer edges, leaving skull, ribs, and pendant exposed.
    tube("RootLeft", [(-1.0, -0.63, 0.09), (-0.74, -0.54, 0.17), (-0.56, -0.43, 0.23),
                       (-0.22, -0.48, 0.14), (0.18, -0.58, 0.10), (0.68, -0.54, 0.11), (1.0, -0.43, 0.08)], 0.055, root)
    tube("RootRight", [(-0.98, 0.60, 0.08), (-0.72, 0.52, 0.15), (-0.48, 0.46, 0.18),
                        (-0.06, 0.48, 0.13), (0.38, 0.56, 0.10), (0.77, 0.52, 0.12), (1.02, 0.36, 0.07)], 0.06, root)
    tube("RootCrown", [(-1.03, -0.38, 0.07), (-0.96, -0.15, 0.15), (-0.90, 0.12, 0.19),
                        (-0.84, 0.37, 0.11)], 0.045, root)
    tube("RootFoot", [(0.48, -0.53, 0.08), (0.60, -0.37, 0.14), (0.74, -0.20, 0.19),
                       (0.92, -0.05, 0.13), (1.05, 0.11, 0.08)], 0.045, root)
    for i, (x, y) in enumerate([(-0.88, -0.43), (-0.73, 0.42), (-0.32, -0.58), (0.24, 0.55), (0.77, -0.48)]):
        tube("RootBranch", [(x - 0.12, y, 0.07), (x, y * 0.82, 0.13), (x + 0.12, y * 0.92, 0.17)],
             0.025 + (i % 2) * 0.006, root)
        ellipsoid("MossPatch", (x, y * 0.87, 0.18), (0.095, 0.07, 0.018), moss, segments=10)

    # Small fungi at the perimeter, not over the bones or pendant.
    for i, (x, y) in enumerate([(-0.9, 0.42), (-0.48, -0.61), (0.37, 0.60), (0.88, 0.29), (0.72, -0.52)]):
        ellipsoid("FungusStem", (x, y, 0.105), (0.018, 0.018, 0.055), fungi, segments=8)
        ellipsoid("FungusCap", (x, y, 0.16), (0.07, 0.055, 0.028), fungi, segments=10)

    # Join meshes so the runtime loads one static model and one baked atlas.
    bpy.ops.object.select_all(action="DESELECT")
    objs = [obj for obj in bpy.context.scene.objects if obj.type == "MESH"]
    for obj in objs:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    body = bpy.context.object
    body.name = NAME
    body.data.name = NAME
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.006, area_weight=0.0,
                             scale_to_bounds=True)
    bpy.ops.object.mode_set(mode="OBJECT")
    return body


def bake_atlas(body, size: int, path: Path):
    image = bpy.data.images.new("FearTraceBody_Albedo", size, size, alpha=False, float_buffer=True)
    for material in body.data.materials:
        if material is None:
            continue
        nodes = material.node_tree.nodes
        for node in nodes:
            node.select = False
        target = nodes.new("ShaderNodeTexImage")
        target.image = image
        target.select = True
        nodes.active = target
    bpy.ops.object.select_all(action="DESELECT")
    body.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.bake(type="DIFFUSE", pass_filter={"COLOR"}, margin=8, margin_type="EXTEND", use_clear=True)
    pixels = np.empty(size * size * 4, dtype=np.float32)
    image.pixels.foreach_get(pixels)
    rgb = np.clip(pixels.reshape(size, size, 4)[..., :3], 0.0, 1.0)
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGB"
    scene.render.image_settings.color_depth = "8"
    image_out = bpy.data.images.new("FearTraceBody_Atlas", size, size, alpha=False, float_buffer=True)
    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[..., :3] = rgb
    image_out.pixels.foreach_set(rgba.ravel())
    image_out.save_render(str(path), scene=scene)
    for material in body.data.materials:
        if material:
            nodes = material.node_tree.nodes
            active = nodes.active
            if active and active.type == "TEX_IMAGE" and active.image == image:
                nodes.remove(active)


def export_obj(body, out_dir: Path):
    export_mesh = body.data.copy()
    export_mesh.materials.clear()
    export_material = bpy.data.materials.new(NAME)
    export_mesh.materials.append(export_material)
    for polygon in export_mesh.polygons:
        polygon.material_index = 0
    export_obj = bpy.data.objects.new(f"{NAME}_export", export_mesh)
    bpy.context.scene.collection.objects.link(export_obj)
    bpy.ops.object.select_all(action="DESELECT")
    export_obj.select_set(True)
    bpy.context.view_layer.objects.active = export_obj
    bpy.ops.wm.obj_export(filepath=str(out_dir / f"{NAME}.obj"), export_selected_objects=True,
                          forward_axis="NEGATIVE_Z", up_axis="Y", export_uv=True, export_normals=True,
                          export_materials=True, export_triangulated_mesh=True, export_colors=False,
                          export_vertex_groups=False, apply_modifiers=True, path_mode="STRIP")
    bpy.data.objects.remove(export_obj, do_unlink=True)
    bpy.data.meshes.remove(export_mesh)
    bpy.data.materials.remove(export_material)
    (out_dir / f"{NAME}.mtl").write_text(
        f"newmtl {NAME}\nKd 1.000 1.000 1.000\nmap_Kd {NAME}.png\n", encoding="utf-8")


def preview(body, path: Path):
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_EEVEE_NEXT"
    scene.render.resolution_x = 900
    scene.render.resolution_y = 680
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.film_transparent = True
    bpy.ops.object.camera_add(location=(3.4, -4.8, 5.5))
    camera = bpy.context.object
    direction = Vector((0.0, 0.0, 0.20)) - camera.location
    camera.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 3.2
    scene.camera = camera
    for loc, energy, size in [((1, -3, 5), 500, 4), ((-3, 1, 3), 260, 3)]:
        bpy.ops.object.light_add(type="AREA", location=loc)
        light = bpy.context.object
        light.data.energy = energy
        light.data.shape = "DISK"
        light.data.size = size
        light.rotation_euler = (Vector((0, 0, 0.1)) - light.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser()
    parser.add_argument("--size", type=int, default=1024)
    parser.add_argument("--preview", type=Path, default=ROOT_DIR / "content-src/art/props/fear_trace_body_preview.png")
    args = parser.parse_args(argv)
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    BLEND_PATH.parent.mkdir(parents=True, exist_ok=True)
    reset_scene()
    body = make_model()
    bake_atlas(body, args.size, OUT_DIR / f"{NAME}.png")
    export_obj(body, OUT_DIR)
    bpy.ops.wm.save_as_mainfile(filepath=str(BLEND_PATH))
    preview(body, args.preview)
    print(f"{NAME}: {len(body.data.vertices)} vertices, {len(body.data.polygons)} faces; wrote {OUT_DIR}")


if __name__ == "__main__":
    main()
