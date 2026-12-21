#!/usr/bin/env python3
"""Generate procedural stylized impact & elemental particle atlas (vfx_impact_particles, 0 Codex quota).

    vfx_impact_particles -> Content/Vfx/impact_particles_sheet.png + .json

Packs a clean 4x2 grid of 64x64 high-contrast particle sprites (256x128 RGBA):
    (0,0) puff        — soft layered organic dust / smoke cloud
    (1,0) spark       — elongated luminous directional spark streak
    (2,0) leaf        — jagged tropical rainforest leaf silhouette
    (3,0) shard       — faceted angular basalt / bark splinter
    (0,1) ring        — expanding luminous radial shockwave ring
    (1,1) star_flash  — dazzling 4-point starburst core flash
    (2,1) mote        — radiant glowing orb with soft halo
    (3,1) petal       — vibrant curved blossom / ember flake

All sprites are authored in white/luminance alpha so ParticleSystem can tint them dynamically into
extravagant, colorful elemental palettes (Stone, Seasons, Flora, Dead, Animals, Amber, Crimson).

Usage:
    python3 tools/make_vfx_impact_sheet.py
"""

from __future__ import annotations

import json
import math
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = Path("Content/Vfx")
CELL = 64


def make_puff() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    px = im.load()
    blobs = [(32, 32, 20, 1.0), (22, 28, 14, 0.85), (42, 30, 14, 0.85), (30, 41, 13, 0.8), (35, 22, 13, 0.8)]
    for y in range(CELL):
        for x in range(CELL):
            acc = 0.0
            for bx, by, br, bw in blobs:
                d = math.hypot(x - bx, y - by) / br
                if d < 1.0:
                    acc = max(acc, ((1.0 - d * d) ** 1.45) * bw)
            if acc > 0.01:
                shade = int(205 + 50 * acc)
                px[x, y] = (shade, shade, shade, int(min(255, acc * 245)))
    return im


def make_spark() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    px = im.load()
    for y in range(CELL):
        for x in range(CELL):
            nx = (x - 32.0) / 28.0
            ny = (y - 32.0) / 7.5
            d = math.hypot(nx, ny)
            if d < 1.0:
                core = (1.0 - d) ** 1.35
                px[x, y] = (255, 255, 255, int(min(255, core * 255)))
    return im


def make_leaf() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    draw = ImageDraw.Draw(im, "RGBA")
    pts = [
        (10, 42), (18, 22), (32, 12), (48, 12), (55, 18),
        (48, 34), (36, 48), (22, 52), (12, 48),
    ]
    draw.polygon(pts, fill=(235, 240, 235, 255))
    draw.line([(12, 46), (52, 16)], fill=(255, 255, 255, 255), width=2)
    draw.line([(26, 36), (22, 24)], fill=(255, 255, 255, 210), width=1)
    draw.line([(36, 28), (34, 17)], fill=(255, 255, 255, 210), width=1)
    draw.line([(36, 28), (45, 30)], fill=(255, 255, 255, 210), width=1)
    return im.filter(ImageFilter.GaussianBlur(radius=0.35))


def make_shard() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    draw = ImageDraw.Draw(im, "RGBA")
    outer = [(32, 8), (48, 22), (43, 50), (24, 54), (16, 32)]
    highlight = [(32, 8), (48, 22), (33, 31), (16, 32)]
    shadow = [(16, 32), (33, 31), (43, 50), (24, 54)]
    draw.polygon(outer, fill=(220, 220, 220, 255))
    draw.polygon(highlight, fill=(255, 255, 255, 255))
    draw.polygon(shadow, fill=(175, 175, 185, 255))
    return im


def make_ring() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    px = im.load()
    for y in range(CELL):
        for x in range(CELL):
            r = math.hypot(x - 32.0, y - 32.0)
            dist_band = abs(r - 22.0) / 6.5
            if dist_band < 1.0:
                a = (1.0 - dist_band) ** 1.6
                px[x, y] = (255, 255, 255, int(min(255, a * 255)))
    return im


def make_star_flash() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    px = im.load()
    for y in range(CELL):
        for x in range(CELL):
            dx = abs(x - 32.0)
            dy = abs(y - 32.0)
            r = math.hypot(dx, dy)
            core = max(0.0, 1.0 - r / 14.0) ** 1.6
            h_ray = max(0.0, 1.0 - dx / 30.0) * max(0.0, 1.0 - dy / 5.5)
            v_ray = max(0.0, 1.0 - dy / 30.0) * max(0.0, 1.0 - dx / 5.5)
            d1 = abs((x - 32.0) - (y - 32.0)) * 0.7071
            d2 = abs((x - 32.0) + (y - 32.0)) * 0.7071
            diag = max(
                max(0.0, 1.0 - r / 20.0) * max(0.0, 1.0 - d1 / 4.2),
                max(0.0, 1.0 - r / 20.0) * max(0.0, 1.0 - d2 / 4.2),
            ) * 0.65
            val = min(1.0, core + h_ray * 0.95 + v_ray * 0.95 + diag)
            if val > 0.01:
                px[x, y] = (255, 255, 255, int(val * 255))
    return im


def make_mote() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    px = im.load()
    for y in range(CELL):
        for x in range(CELL):
            r = math.hypot(x - 32.0, y - 32.0) / 26.0
            if r < 1.0:
                a = (1.0 - r) ** 2.2
                if r < 0.35:
                    a = min(1.0, a + (1.0 - r / 0.35) * 0.5)
                px[x, y] = (255, 255, 255, int(min(255, a * 255)))
    return im


def make_petal() -> Image.Image:
    im = Image.new("RGBA", (CELL, CELL), (0, 0, 0, 0))
    draw = ImageDraw.Draw(im, "RGBA")
    pts = [(16, 44), (18, 22), (34, 12), (48, 20), (46, 38), (30, 48)]
    draw.polygon(pts, fill=(248, 245, 250, 245))
    draw.ellipse((22, 18, 42, 38), fill=(255, 255, 255, 255))
    return im.filter(ImageFilter.GaussianBlur(radius=0.5))


def main() -> None:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    sprites = [
        ("puff", make_puff(), 0, 0),
        ("spark", make_spark(), 1, 0),
        ("leaf", make_leaf(), 2, 0),
        ("shard", make_shard(), 3, 0),
        ("ring", make_ring(), 0, 1),
        ("star_flash", make_star_flash(), 1, 1),
        ("mote", make_mote(), 2, 1),
        ("petal", make_petal(), 3, 1),
    ]
    sheet = Image.new("RGBA", (CELL * 4, CELL * 2), (0, 0, 0, 0))
    entries = []
    for name, tile, col, row in sprites:
        sheet.paste(tile, (col * CELL, row * CELL))
        entries.append({"id": name, "col": col, "row": row})

    png_path = OUT_DIR / "impact_particles_sheet.png"
    json_path = OUT_DIR / "impact_particles_sheet.json"
    sheet.save(png_path)
    meta = {"cell_width": CELL, "cell_height": CELL, "sprites": entries}
    json_path.write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"WROTE {png_path} ({sheet.width}x{sheet.height}) + {json_path}")


if __name__ == "__main__":
    main()
