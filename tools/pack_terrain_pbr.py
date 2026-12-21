#!/usr/bin/env python3
"""
Packs the normal and roughness maps of a terrain material into one PNG for the terrain shader (D45 follow-up):
R = tangent-space normal X, G = normal Y (OpenGL convention, "nor_gl"), B = roughness. The shader rebuilds Z.

Runs INSIDE Blender (it reads the EXR maps Poly Haven ships; no extra Python package is needed):

    blender --background --python tools/pack_terrain_pbr.py

Output is 8-bit linear data (no colour transform) and is deterministic for the same inputs.
"""
import struct
import zlib
from array import array
from pathlib import Path

import bpy

ROOT = Path(__file__).resolve().parent.parent
FOREST = ROOT / "content-src/art/incoming/tex_forest_floor_polyhaven_brown_mud_leaves_01/textures"

# (normal map, roughness map, packed output)
MATERIALS = [
    (FOREST / "brown_mud_leaves_01_nor_gl_1k.exr",
     FOREST / "brown_mud_leaves_01_rough_1k.exr",
     ROOT / "Content/Textures/ground_dense_forest_nr.png"),
]


def load_pixels(path: Path):
    """Raw RGBA floats, bottom row first (Blender's order), without any colour management."""
    image = bpy.data.images.load(str(path))
    image.colorspace_settings.name = "Non-Color"
    width, height = image.size
    pixels = array("f", [0.0]) * (width * height * 4)
    image.pixels.foreach_get(pixels)
    bpy.data.images.remove(image)
    return width, height, pixels


def to_byte(value: float) -> int:
    return min(255, max(0, int(value * 255.0 + 0.5)))


def write_rgb_png(path: Path, width: int, height: int, rows: list) -> None:
    def chunk(kind: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    header = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    body = zlib.compress(b"".join(b"\x00" + row for row in rows), 9)
    path.write_bytes(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", body) + chunk(b"IEND", b""))


def pack(normal_path: Path, roughness_path: Path, out_path: Path) -> None:
    width, height, normal = load_pixels(normal_path)
    rough_width, rough_height, roughness = load_pixels(roughness_path)
    if (width, height) != (rough_width, rough_height):
        raise ValueError(f"{normal_path.name} and {roughness_path.name} differ in size")

    rows = []
    for y in range(height - 1, -1, -1):  # PNG stores the top row first
        row = bytearray(width * 3)
        for x in range(width):
            i = (y * width + x) * 4
            row[x * 3] = to_byte(normal[i])
            row[x * 3 + 1] = to_byte(normal[i + 1])
            row[x * 3 + 2] = to_byte(roughness[i])
        rows.append(bytes(row))
    write_rgb_png(out_path, width, height, rows)
    print(f"packed {out_path.relative_to(ROOT)} ({width}x{height})")


for material in MATERIALS:
    pack(*material)
