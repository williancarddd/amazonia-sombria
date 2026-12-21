#!/usr/bin/env python3
"""Generate a seamless 1024x1024 crater ash & vitrified crust ground texture (tex_ground_crater_ash).

Derived from Content/Textures/ground_quarry_moss.png by wrapping edges seamlessly,
desaturating/darkening into scorched volcanic ash & charcoal grit, accentuating cracked
vitrified crust facets, and weaving subtle muted pale-amber mineral veins into deep crevices.
"""

from __future__ import annotations

import math
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
SRC = ROOT / "Content/Textures/ground_quarry_moss.png"
OUT = ROOT / "Content/Textures/ground_crater_ash.png"
SIZE = 1024


def _tile_noise(x: int, y: int, period: int, seed: int) -> float:
    """Smooth periodic value noise on [0, 1] using bilinear interpolation of hashed grid points."""
    fx = (x % SIZE) / SIZE * period
    fy = (y % SIZE) / SIZE * period
    ix = int(math.floor(fx)) % period
    iy = int(math.floor(fy)) % period
    tx = fx - math.floor(fx)
    ty = fy - math.floor(fy)
    ux = tx * tx * (3.0 - 2.0 * tx)
    uy = ty * ty * (3.0 - 2.0 * ty)

    def h(gx: int, gy: int) -> float:
        n = ((gx % period) * 374761393 + (gy % period) * 668265263 + seed * 1442695041) & 0xFFFFFFFF
        n = (n ^ (n >> 13)) * 1274126177 & 0xFFFFFFFF
        return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0

    v00 = h(ix, iy)
    v10 = h(ix + 1, iy)
    v01 = h(ix, iy + 1)
    v11 = h(ix + 1, iy + 1)
    vx0 = v00 + (v10 - v00) * ux
    vx1 = v01 + (v11 - v01) * ux
    return vx0 + (vx1 - vx0) * uy


def main() -> None:
    src = Image.open(SRC).convert("RGB").resize((SIZE, SIZE), Image.Resampling.LANCZOS)
    spx = src.load()

    # Build seamless base by blending the image with a half-period-shifted copy via cosine window.
    half = SIZE // 2
    base_l = [[0.0] * SIZE for _ in range(SIZE)]
    for y in range(SIZE):
        wy = 0.5 - 0.5 * math.cos(2.0 * math.pi * y / SIZE)
        sy = (y + half) % SIZE
        for x in range(SIZE):
            wx = 0.5 - 0.5 * math.cos(2.0 * math.pi * x / SIZE)
            w = wx * wy
            sx = (x + half) % SIZE
            r0, g0, b0 = spx[x, y]
            r1, g1, b1 = spx[sx, sy]
            l0 = (0.30 * r0 + 0.55 * g0 + 0.15 * b0) / 255.0
            l1 = (0.30 * r1 + 0.55 * g1 + 0.15 * b1) / 255.0
            base_l[y][x] = l0 * w + l1 * (1.0 - w)

    out = Image.new("RGB", (SIZE, SIZE))
    opx = out.load()

    for y in range(SIZE):
        for x in range(SIZE):
            lum = base_l[y][x]
            # Multi-scale tileable FBM for ash patches and vitrified crust
            n_macro = _tile_noise(x, y, 4, 11) * 0.6 + _tile_noise(x, y, 8, 29) * 0.4
            n_vein = _tile_noise(x, y, 12, 53) * 0.65 + _tile_noise(x, y, 24, 97) * 0.35

            # Compress brightness into dark scorched volcanic ash / charcoal range (~0.14..0.38)
            ash = 0.14 + (lum ** 1.25) * 0.28 + (n_macro - 0.5) * 0.08
            # Vitrified dark obsidian-like crust patches where macro noise is high
            vitrified = max(0.0, min(1.0, (n_macro - 0.55) * 3.2))
            ash = ash * (1.0 - 0.22 * vitrified) + (lum * 0.18) * vitrified

            # Subtle muted pale-amber/ochre mineral veins inside deep crevices (low lum + narrow vein ridge)
            ridge = 1.0 - abs(n_vein - 0.5) * 2.0  # 1 along 0.5 contour
            crevice = max(0.0, min(1.0, (0.36 - lum) * 3.5))
            vein = (max(0.0, ridge - 0.84) / 0.16) ** 1.6 * crevice * max(0.0, n_macro - 0.35) * 1.4
            vein = min(0.55, vein)

            r = ash * 1.04 + vein * 0.42
            g = ash * 0.98 + vein * 0.27
            b = ash * 1.01 + vein * 0.09

            opx[x, y] = (
                max(0, min(255, round(r * 255.0))),
                max(0, min(255, round(g * 255.0))),
                max(0, min(255, round(b * 255.0))),
            )

    OUT.parent.mkdir(parents=True, exist_ok=True)
    out.save(OUT)
    print(f"SAVED {OUT} ({out.size[0]}x{out.size[1]}, {out.mode})")


if __name__ == "__main__":
    main()
