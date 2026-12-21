#!/usr/bin/env python3
"""Generate modular Skill VFX assets in Blender 4.5 LTS (Atlas + Seamless Noise + 3D VFX Meshes).

Run headlessly:
    blender -b --factory-startup --python tools/make_skill_vfx_assets.py

Or call `build_all(keep_showcase=True)` from inside live Blender (e.g., via Blender MCP) to
generate all files AND leave a live showcase of the 4 VFX meshes + atlas preview in the scene.

Outputs (all deterministic, 0 AI quota):
  - Content/Vfx/elements_vfx_sheet.png   (1024x1024 RGBA, 4x4 grid of 256x256 white/alpha masks)
  - Content/Vfx/elements_vfx_sheet.json  (atlas metadata with cell indices and noise texture ref)
  - Content/Vfx/vfx_noise_tile.png       (256x256 RGBA seamless 4D-periodic noise: R=FBM, G=Voronoi, B=Streaks)
  - Content/Vfx/Meshes/vfx_pillar.obj    (open tapered cylinder for lightning pillars / beams)
  - Content/Vfx/Meshes/vfx_ring.obj      (beveled expanding shockwave / aura collar)
  - Content/Vfx/Meshes/vfx_vortex.obj    (twisted cyclone funnel for whirlwinds)
  - Content/Vfx/Meshes/vfx_dome.obj      (open hemisphere dome for shields / mist domes)
"""

from __future__ import annotations

import json
import math
import os
import random
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, noise


CELL_SIZE = 256
GRID_COLS = 4
GRID_ROWS = 4
ATLAS_SIZE = CELL_SIZE * GRID_COLS  # 1024
NOISE_SIZE = 256


# =====================================================================
# Deterministic mathutils / Blender procedural noise helpers (seamless)
# =====================================================================

def _smoothstep(e0: float, e1: float, x: np.ndarray | float):
    t = np.clip((x - e0) / max(1e-6, (e1 - e0)), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def _periodic_fbm(u: np.ndarray, v: np.ndarray, freq: float, octaves: int = 4, seed: float = 0.0) -> np.ndarray:
    """100% tileable FBM sampled on a 4D torus via Blender's mathutils.noise (fast vectorized over grid)."""
    h, w = u.shape
    out = np.zeros((h, w), dtype=np.float32)
    amp = 0.5
    norm = 0.0
    for o in range(octaves):
        f = freq * (2 ** o)
        # 2D periodic embedding into 3D via rotated harmonic planes (fast & seamlessly tileable in both U,V)
        ang_u = u * (2.0 * math.pi)
        ang_v = v * (2.0 * math.pi)
        rad = f / (2.0 * math.pi)
        cx = np.cos(ang_u) * rad
        sy = np.sin(ang_u) * rad
        cz = np.cos(ang_v) * rad
        sw = np.sin(ang_v) * rad
        # Sample Blender's Perlin noise at two offset 3D slices combining (cx, sy, cz) and (cz, sw, cx)
        slice_val = np.empty((h, w), dtype=np.float32)
        so = seed + o * 17.31
        for iy in range(h):
            cxi = cx[iy]
            syi = sy[iy]
            czi = cz[iy]
            swi = sw[iy]
            row_arr = slice_val[iy]
            for ix in range(w):
                a = noise.noise(Vector((cxi[ix] + so, syi[ix] - so, czi[ix] + swi[ix] * 0.7)))
                b = noise.noise(Vector((czi[ix] - so * 0.5, swi[ix] + so, cxi[ix] - syi[ix] * 0.7)))
                row_arr[ix] = 0.5 + 0.5 * (0.55 * a + 0.45 * b)
        out += slice_val * amp
        norm += amp
        amp *= 0.5
    return np.clip(out / max(1e-6, norm), 0.0, 1.0)


def _periodic_voronoi_ridges(size: int, num_cells: int = 9, seed: int = 42) -> np.ndarray:
    """100% tileable Voronoi cellular ridge + caustic foam pattern (bright cell edges & bubbling domes)."""
    rng = random.Random(seed)
    pts = [(rng.random(), rng.random()) for _ in range(num_cells * num_cells)]
    # Jittered grid for organic even cell spacing
    pts = []
    for gy in range(num_cells):
        for gx in range(num_cells):
            px = (gx + 0.15 + 0.70 * rng.random()) / num_cells
            py = (gy + 0.15 + 0.70 * rng.random()) / num_cells
            pts.append((px, py))

    coords = np.linspace(0.0, 1.0, size, endpoint=False, dtype=np.float32)
    uu, vv = np.meshgrid(coords, coords)
    d1 = np.full((size, size), 1e9, dtype=np.float32)
    d2 = np.full((size, size), 1e9, dtype=np.float32)

    for px, py in pts:
        dx = np.abs(uu - px)
        dx = np.minimum(dx, 1.0 - dx)
        dy = np.abs(vv - py)
        dy = np.minimum(dy, 1.0 - dy)
        dist = np.sqrt(dx * dx + dy * dy)
        mask1 = dist < d1
        d2 = np.where(mask1, d1, np.minimum(d2, dist))
        d1 = np.where(mask1, dist, d1)

    edge = np.clip((d2 - d1) * num_cells * 2.4, 0.0, 1.0)
    ridges = np.power(1.0 - edge, 2.2)
    domes = np.clip(1.0 - d1 * num_cells * 1.45, 0.0, 1.0)
    return np.clip(ridges * 0.78 + domes * 0.32, 0.0, 1.0)


def _fbm_2d(u: np.ndarray, v: np.ndarray, scale: float, octaves: int = 4, seed: float = 0.0) -> np.ndarray:
    """Non-periodic high-detail 2D FBM via Blender mathutils.noise."""
    h, w = u.shape
    out = np.zeros((h, w), dtype=np.float32)
    amp = 0.5
    norm = 0.0
    for o in range(octaves):
        sc = scale * (2.0 ** o)
        ox = seed * 13.7 + o * 7.13
        oy = seed * 5.9 - o * 11.41
        oz = seed * 3.1 + o * 2.3
        layer = np.empty((h, w), dtype=np.float32)
        for iy in range(h):
            vy = float(v[iy, 0]) * sc + oy
            row_u = u[iy]
            row_out = layer[iy]
            for ix in range(w):
                row_out[ix] = 0.5 + 0.5 * noise.noise(Vector((float(row_u[ix]) * sc + ox, vy, oz)))
        out += layer * amp
        norm += amp
        amp *= 0.5
    return np.clip(out / max(1e-6, norm), 0.0, 1.0)


def _make_uv_grid(size: int) -> tuple[np.ndarray, np.ndarray]:
    lin = np.linspace(0.0, 1.0, size, dtype=np.float32)
    return np.meshgrid(lin, lin)


# =====================================================================
# 1. Seamless Multi-Channel Noise Tile (256x256 RGBA)
# =====================================================================

def generate_noise_tile(size: int = NOISE_SIZE) -> np.ndarray:
    """Returns (H, W, 4) float32 RGBA in [0, 1]: R=FBM, G=Voronoi ridges, B=Directional streaks, A=1."""
    u, v = _make_uv_grid(size)
    fbm_r = _periodic_fbm(u, v, freq=4.0, octaves=4, seed=1.7)
    # Contrast-stretch FBM to full dynamic range
    fbm_r = np.clip((fbm_r - 0.18) / 0.64, 0.0, 1.0)

    vor_g = _periodic_voronoi_ridges(size, num_cells=7, seed=108)
    vor_g2 = _periodic_voronoi_ridges(size, num_cells=13, seed=219)
    vor_mix = np.clip(vor_g * 0.72 + vor_g2 * 0.42, 0.0, 1.0)

    # Anisotropic flow streaks (stretched along U)
    streaks_b = _periodic_fbm(u * 1.0, (v * 3.0) % 1.0, freq=3.0, octaves=3, seed=9.3)
    streaks_b = np.clip((streaks_b - 0.22) / 0.56, 0.0, 1.0)

    rgba = np.ones((size, size, 4), dtype=np.float32)
    rgba[..., 0] = fbm_r
    rgba[..., 1] = vor_mix
    rgba[..., 2] = streaks_b
    rgba[..., 3] = 1.0
    return rgba


# =====================================================================
# 2. Modular VFX Atlas Cells (16 x 256x256 -> 1024x1024 RGBA)
# =====================================================================

def _cell_puddle_mask(n: int = CELL_SIZE) -> np.ndarray:
    """(0,0) Organic irregular floodwater / mud puddle with lobate shores and internal liquid ripples."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)
    ang = np.arctan2(y, x)

    # Domain-warped radial contour for irregular natural puddle lobes (attenuate near center so no pinch)
    fbm1 = _fbm_2d(u, v, scale=3.4, octaves=4, seed=11.0)
    fbm2 = _fbm_2d(u + (fbm1 - 0.5) * 0.25, v + (fbm1 - 0.5) * 0.25, scale=6.2, octaves=3, seed=23.0)
    lobe_env = _smoothstep(0.08, 0.48, r)
    lobe = (0.065 * np.sin(ang * 3.0 + 0.6) + 0.045 * np.cos(ang * 5.0 - 1.1) + 0.025 * np.sin(ang * 7.0 + 2.3)) * lobe_env
    warped_r = r + lobe + (fbm1 - 0.5) * 0.24 * lobe_env + (fbm2 - 0.5) * 0.11 * lobe_env

    body = 1.0 - _smoothstep(0.68, 0.90, warped_r)
    # Soft concentric wave modulation inside the pool + crisp shore foam line
    ripples = 0.5 + 0.5 * np.sin(warped_r * 24.0 - fbm2 * 5.0)
    shore_foam = _smoothstep(0.56, 0.75, warped_r) * (1.0 - _smoothstep(0.75, 0.90, warped_r))
    depth_core = 1.0 - _smoothstep(0.0, 0.85, warped_r)

    lum = np.clip(0.52 + 0.28 * depth_core + 0.20 * fbm2 + 0.16 * ripples * body + 0.42 * shore_foam, 0.0, 1.0)
    alpha = np.clip(body * (0.78 + 0.22 * fbm1) + shore_foam * 0.55, 0.0, 1.0)
    # Guarantee clean zero edge so no quad border clipping
    alpha *= (1.0 - _smoothstep(0.92, 0.99, r))

    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = lum
    rgba[..., 1] = lum
    rgba[..., 2] = lum
    rgba[..., 3] = alpha
    return rgba


def _cell_tribal_ring(n: int = CELL_SIZE) -> np.ndarray:
    """(1,0) Amazonian / Marajoara stepped geometric sacred ring with carved organic wear."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)
    ang = np.arctan2(y, x)
    ang01 = (ang + math.pi) / (2.0 * math.pi)

    wear = _fbm_2d(u, v, scale=8.5, octaves=3, seed=31.0)

    # Outer double ring
    outer1 = np.exp(-((r - 0.86) / 0.026) ** 2)
    outer2 = np.exp(-((r - 0.77) / 0.016) ** 2) * 0.82
    inner = np.exp(-((r - 0.67) / 0.015) ** 2) * 0.65

    # Marajoara stepped fretwork between r=0.77 and r=0.86 (16 sectors)
    seg_t = (ang01 * 16.0) % 1.0
    step_wave = np.where((seg_t > 0.18) & (seg_t < 0.82), 1.0, 0.0)
    fret_band = _smoothstep(0.76, 0.78, r) * (1.0 - _smoothstep(0.84, 0.86, r))
    # Diamond glyph centers at each sector
    diamond = np.maximum(0.0, 1.0 - (np.abs(seg_t - 0.5) * 4.2 + np.abs((r - 0.72) / 0.048)))
    # 8 cardinal / intercardinal spear tips pointing outward
    tip_t = (ang01 * 8.0) % 1.0
    tip_ang = np.abs(tip_t - 0.5) * 2.0
    tips = np.maximum(0.0, 1.0 - (tip_ang * 4.5 + np.abs((r - 0.915) / 0.055)))

    pattern = np.clip(outer1 + outer2 + inner + fret_band * step_wave * 0.68 + diamond * 0.88 + tips * 0.95, 0.0, 1.0)
    pattern *= (0.72 + 0.35 * wear)
    pattern *= (1.0 - _smoothstep(0.95, 0.995, r))

    rgba = np.zeros((n, n, 4), dtype=np.float32)
    val = np.clip(pattern * 1.15, 0.0, 1.0)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = np.clip(pattern, 0.0, 1.0)
    return rgba


def _cell_scorch_trail(n: int = CELL_SIZE) -> np.ndarray:
    """(2,0) Elongated charred lightning ground scar along U with forked micro-cracks."""
    u, v = _make_uv_grid(n)
    y = v * 2.0 - 1.0
    x = u * 2.0 - 1.0

    fbm = _fbm_2d(u * 2.2, v, scale=4.5, octaves=4, seed=44.0)
    fine = _fbm_2d(u * 4.0, v * 2.0, scale=9.0, octaves=3, seed=55.0)

    # Tapered longitudinal envelope (clean ends at u=0 and u=1)
    end_fade = _smoothstep(0.02, 0.16, u) * (1.0 - _smoothstep(0.84, 0.98, u))
    wiggle = (fbm - 0.5) * 0.34
    dist_center = np.abs(y + wiggle)

    char_body = (1.0 - _smoothstep(0.14, 0.62, dist_center + (fine - 0.5) * 0.25)) * end_fade
    hot_crack = np.exp(-((dist_center * 7.5) ** 2)) * (0.45 + 0.55 * fine) * end_fade
    # Secondary branching crack lines
    branch = np.exp(-(((np.abs(y - 0.28 * np.sin(u * 18.0 + fbm * 4.0)) - 0.08) * 14.0) ** 2)) * char_body * 0.55

    alpha = np.clip(char_body * (0.65 + 0.35 * fbm) + hot_crack * 0.45 + branch * 0.35, 0.0, 1.0)
    lum = np.clip(0.35 * char_body + 0.95 * hot_crack + 0.65 * branch + 0.25 * fine * char_body, 0.0, 1.0)

    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = lum
    rgba[..., 1] = lum
    rgba[..., 2] = lum
    rgba[..., 3] = alpha
    return rgba


def _cell_vortex_spiral(n: int = CELL_SIZE) -> np.ndarray:
    """(3,0) Swirling 3-arm turbulent vortex spiral (water/wind/storm)."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)
    ang = np.arctan2(y, x)

    turb = _fbm_2d(u, v, scale=4.5, octaves=4, seed=67.0)
    arms = 3.0
    spiral_phase = ang * arms + r * 11.5 + (turb - 0.5) * 2.4
    ridges = np.power(0.5 + 0.5 * np.sin(spiral_phase), 2.0)
    fine_ridges = np.power(0.5 + 0.5 * np.sin(ang * 6.0 + r * 18.0 - turb * 3.0), 3.0)

    radial_env = _smoothstep(0.08, 0.28, r) * (1.0 - _smoothstep(0.58, 0.96, r))
    val = np.clip((ridges * 0.85 + fine_ridges * 0.38) * radial_env * (0.65 + 0.55 * turb), 0.0, 1.0)

    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = np.clip(val * 1.25, 0.0, 1.0)
    rgba[..., 1] = np.clip(val * 1.25, 0.0, 1.0)
    rgba[..., 2] = np.clip(val * 1.25, 0.0, 1.0)
    rgba[..., 3] = val
    return rgba


def _draw_polyline_glow(img: np.ndarray, pts: list[tuple[float, float]], width: float, intensity: float) -> None:
    """Rasterize an anti-aliased glowing lightning polyline into a (H, W) float array."""
    h, w = img.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    for (x0, y0), (x1, y1) in zip(pts[:-1], pts[1:]):
        px0, py0 = x0 * (w - 1), y0 * (h - 1)
        px1, py1 = x1 * (w - 1), y1 * (h - 1)
        dx, dy = px1 - px0, py1 - py0
        seg_len_sq = max(1e-5, dx * dx + dy * dy)
        t = np.clip(((xx - px0) * dx + (yy - py0) * dy) / seg_len_sq, 0.0, 1.0)
        cx = px0 + t * dx
        cy = py0 + t * dy
        dist = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
        core = np.exp(-((dist / max(0.5, width)) ** 2))
        halo = np.exp(-((dist / max(1.0, width * 3.2)) ** 2)) * 0.45
        img[:] = np.maximum(img, (core + halo) * intensity)


def _jagged_path(x0: float, y0: float, x1: float, y1: float, steps: int, jitter: float, rng: random.Random) -> list[tuple[float, float]]:
    pts = [(x0, y0)]
    dx, dy = x1 - x0, y1 - y0
    length = max(1e-5, math.hypot(dx, dy))
    nx, ny = -dy / length, dx / length
    for i in range(1, steps):
        t = i / steps
        env = math.sin(t * math.pi)
        off = rng.uniform(-jitter, jitter) * env
        pts.append((x0 + dx * t + nx * off, y0 + dy * t + ny * off))
    pts.append((x1, y1))
    return pts


def _cell_plasma_beam(n: int = CELL_SIZE) -> np.ndarray:
    """(0,1) Horizontal plasma/electric energy ribbon with crackling braided core."""
    u, v = _make_uv_grid(n)
    y = v * 2.0 - 1.0
    turb = _fbm_2d(u * 2.0, v, scale=6.0, octaves=4, seed=71.0)

    core = np.exp(-((y + (turb - 0.5) * 0.22) / 0.11) ** 2)
    halo = np.exp(-((y + (turb - 0.5) * 0.35) / 0.36) ** 2) * (0.55 + 0.45 * turb)
    strand1 = np.exp(-(((y - 0.18 * np.sin(u * 19.0 + turb * 3.0)) / 0.045) ** 2)) * 0.85
    strand2 = np.exp(-(((y + 0.16 * np.cos(u * 23.0 - turb * 3.5)) / 0.04) ** 2)) * 0.72
    end_env = _smoothstep(0.0, 0.08, u) * (1.0 - _smoothstep(0.92, 1.0, u))

    val = np.clip((core * 1.15 + halo * 0.65 + strand1 + strand2) * end_env, 0.0, 1.0)
    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = np.clip(val * 1.1, 0.0, 1.0)
    rgba[..., 1] = np.clip(val * 1.1, 0.0, 1.0)
    rgba[..., 2] = np.clip(val * 1.1, 0.0, 1.0)
    rgba[..., 3] = val
    return rgba


def _cell_lightning_bolt(n: int = CELL_SIZE) -> np.ndarray:
    """(1,1) High-contrast forked horizontal lightning bolt for dynamic 3D beam ribbons."""
    rng = random.Random(2026)
    acc = np.zeros((n, n), dtype=np.float32)
    main = _jagged_path(0.03, 0.50, 0.97, 0.50, steps=18, jitter=0.14, rng=rng)
    _draw_polyline_glow(acc, main, width=3.4, intensity=1.0)

    # Secondary braided filament
    twin = _jagged_path(0.05, 0.50, 0.95, 0.50, steps=14, jitter=0.19, rng=rng)
    _draw_polyline_glow(acc, twin, width=1.8, intensity=0.68)

    # 4 sharp side forks branching off the main trunk
    for idx in (4, 8, 11, 14):
        bx, by = main[idx]
        sign = 1.0 if idx % 2 == 0 else -1.0
        tx = min(0.96, bx + rng.uniform(0.10, 0.22))
        ty = np.clip(by + sign * rng.uniform(0.18, 0.34), 0.06, 0.94)
        fork = _jagged_path(bx, by, float(tx), float(ty), steps=6, jitter=0.06, rng=rng)
        _draw_polyline_glow(acc, fork, width=1.6, intensity=0.72)

    val = np.clip(acc, 0.0, 1.0)
    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = val
    return rgba


def _cell_lightning_pillar(n: int = CELL_SIZE) -> np.ndarray:
    """(2,1) Vertical braided storm-strike column (clean vertical UVs for vfx_pillar.obj & vertical quads)."""
    rng = random.Random(909)
    acc = np.zeros((n, n), dtype=np.float32)
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    turb = _fbm_2d(u, v * 2.5, scale=5.0, octaves=3, seed=82.0)

    # Soft central column glow
    column = np.exp(-((x / 0.42) ** 2)) * (0.42 + 0.35 * turb)
    acc[:] = column

    # Three braided vertical lightning bolts
    for cx, w, inten in ((0.50, 3.6, 1.0), (0.38, 2.0, 0.78), (0.62, 2.0, 0.78)):
        pts = _jagged_path(cx, 0.02, cx, 0.98, steps=16, jitter=0.11, rng=rng)
        _draw_polyline_glow(acc, pts, width=w, intensity=inten)

    # Horizontal fade at left/right + subtle top/bottom taper
    env = (1.0 - _smoothstep(0.65, 0.98, np.abs(x))) * _smoothstep(0.0, 0.08, v) * (1.0 - _smoothstep(0.92, 1.0, v))
    val = np.clip(acc * env, 0.0, 1.0)
    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = val
    return rgba


def _cell_ripple_ring(n: int = CELL_SIZE) -> np.ndarray:
    """(3,1) Crisp organic expanding water / shockwave ring with turbulent froth edge."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)
    fbm = _fbm_2d(u, v, scale=5.5, octaves=4, seed=97.0)

    wr = r + (fbm - 0.5) * 0.10
    ring1 = np.exp(-((wr - 0.76) / 0.065) ** 2)
    ring2 = np.exp(-((wr - 0.56) / 0.045) ** 2) * 0.52
    ring3 = np.exp(-((wr - 0.38) / 0.035) ** 2) * 0.25
    val = np.clip((ring1 + ring2 + ring3) * (0.72 + 0.40 * fbm), 0.0, 1.0)
    val *= (1.0 - _smoothstep(0.90, 0.99, r))

    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = val
    return rgba


def _cell_bubble_frame(frame_idx: int, n: int = CELL_SIZE) -> np.ndarray:
    """(0..3, 2) 4-frame bursting mud/water bubble flipbook."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)
    ang = np.arctan2(y, x)
    fbm = _fbm_2d(u, v, scale=6.0, octaves=3, seed=120.0 + frame_idx * 17.0)

    rgba = np.zeros((n, n, 4), dtype=np.float32)

    if frame_idx == 0:
        # Swelling dome bubble
        rad = 0.44
        body = 1.0 - _smoothstep(rad - 0.08, rad + 0.03, r)
        rim = np.exp(-((r - rad * 0.86) / 0.06) ** 2)
        spec = np.exp(-(((x + 0.14) ** 2 + (y + 0.15) ** 2) / 0.014))
        lum = np.clip(0.45 * body + 0.72 * rim + 1.0 * spec, 0.0, 1.0)
        alpha = np.clip(body * 0.72 + rim * 0.65 + spec * 0.85, 0.0, 1.0)
    elif frame_idx == 1:
        # Peak taut bubble with glowing tension ring & bright highlight
        rad = 0.66
        body = 1.0 - _smoothstep(rad - 0.07, rad + 0.03, r)
        rim = np.exp(-((r - rad * 0.90) / 0.055) ** 2)
        spec1 = np.exp(-(((x + 0.22) ** 2 + (y + 0.24) ** 2) / 0.018))
        spec2 = np.exp(-(((x - 0.18) ** 2 + (y - 0.22) ** 2) / 0.008)) * 0.65
        lum = np.clip(0.38 * body + 0.92 * rim + spec1 + spec2, 0.0, 1.0)
        alpha = np.clip(body * 0.60 + rim * 0.85 + spec1 * 0.95 + spec2 * 0.6, 0.0, 1.0)
    elif frame_idx == 2:
        # Popping crown ring + outward splash tendrils
        crown_r = 0.72 + 0.08 * np.sin(ang * 7.0 + 0.5) + (fbm - 0.5) * 0.12
        crown = np.exp(-((r - crown_r) / 0.075) ** 2) * (0.55 + 0.55 * fbm)
        # Droplets flying outward
        drops = np.zeros_like(r)
        for k in range(8):
            a = k * (2.0 * math.pi / 8.0) + 0.35
            dx = x - math.cos(a) * 0.82
            dy = y - math.sin(a) * 0.82
            drops = np.maximum(drops, np.exp(-((dx * dx + dy * dy) / 0.0045)))
        lum = np.clip(crown * 1.15 + drops, 0.0, 1.0)
        alpha = np.clip(crown * 0.92 + drops * 0.95, 0.0, 1.0)
    else:
        # Dispersing splash droplets & soft foam mist ring
        mist = np.exp(-((r - 0.76) / 0.13) ** 2) * fbm * 0.48
        drops = np.zeros_like(r)
        for k in range(11):
            a = k * (2.0 * math.pi / 11.0) + 0.18
            dr = 0.78 + 0.12 * math.sin(k * 2.7)
            dx = x - math.cos(a) * dr
            dy = y - math.sin(a) * dr
            drops = np.maximum(drops, np.exp(-((dx * dx + dy * dy) / 0.0028)))
        lum = np.clip(mist * 0.9 + drops, 0.0, 1.0)
        alpha = np.clip(mist * 0.65 + drops * 0.88, 0.0, 1.0)

    alpha *= (1.0 - _smoothstep(0.93, 0.99, r))
    rgba[..., 0] = lum
    rgba[..., 1] = lum
    rgba[..., 2] = lum
    rgba[..., 3] = alpha
    return rgba


def _cell_rain_streak(n: int = CELL_SIZE) -> np.ndarray:
    """(0,3) Crisp vertical shimmering raindrop streak with bright drop head."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    # Drop head near bottom (v=0.78), long delicate tail upward (v=0.05..0.78)
    head = np.exp(-((x / 0.11) ** 2 + ((v - 0.78) / 0.10) ** 2))
    tail_width = 0.032 + 0.055 * np.clip(v / 0.78, 0.0, 1.0)
    tail_env = _smoothstep(0.04, 0.75, v) * (1.0 - _smoothstep(0.78, 0.88, v))
    tail = np.exp(-((x / tail_width) ** 2)) * tail_env * 0.85
    val = np.clip(head * 1.1 + tail, 0.0, 1.0)
    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = val
    return rgba


def _cell_electric_arc(n: int = CELL_SIZE) -> np.ndarray:
    """(1,3) Curved crackling electric arc for Shocked actor overlay & conduction jumps."""
    rng = random.Random(5050)
    acc = np.zeros((n, n), dtype=np.float32)
    # Build a graceful curved C-arc with jagged lightning displacement
    steps = 16
    pts = []
    for i in range(steps + 1):
        t = i / steps
        ang = -math.pi * 0.75 + t * math.pi * 1.50
        env = math.sin(t * math.pi)
        rad = 0.34 + rng.uniform(-0.08, 0.08) * env
        px = 0.50 + math.cos(ang) * rad
        py = 0.50 + math.sin(ang) * rad
        pts.append((px, py))
    _draw_polyline_glow(acc, pts, width=3.0, intensity=1.0)

    # Secondary crackling spark jumping across the chord
    pts2 = _jagged_path(pts[3][0], pts[3][1], pts[12][0], pts[12][1], steps=8, jitter=0.09, rng=rng)
    _draw_polyline_glow(acc, pts2, width=1.6, intensity=0.75)

    # Tiny forks
    for idx in (5, 10):
        bx, by = pts[idx]
        fork = _jagged_path(bx, by, np.clip(bx + rng.uniform(-0.18, 0.18), 0.08, 0.92),
                            np.clip(by + rng.uniform(-0.18, 0.18), 0.08, 0.92), steps=4, jitter=0.04, rng=rng)
        _draw_polyline_glow(acc, fork, width=1.3, intensity=0.65)

    val = np.clip(acc, 0.0, 1.0)
    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = val
    return rgba


def _cell_ozone_smoke(n: int = CELL_SIZE) -> np.ndarray:
    """(2,3) Soft organic wispy smoke / mist puff baked from multi-octave Blender noise."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)
    fbm1 = _fbm_2d(u, v, scale=3.2, octaves=4, seed=303.0)
    fbm2 = _fbm_2d(u + (fbm1 - 0.5) * 0.35, v + (fbm1 - 0.5) * 0.35, scale=5.5, octaves=3, seed=404.0)

    cloud = (1.0 - _smoothstep(0.18, 0.92, r + (fbm1 - 0.5) * 0.45)) * (0.48 + 0.65 * fbm2)
    cloud *= (1.0 - _smoothstep(0.88, 0.99, r))
    # Subtle pseudo-3D top-left lighting on the smoke puff
    shade = np.clip(0.68 - 0.22 * y - 0.14 * x + 0.25 * fbm2, 0.35, 1.0)

    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = shade
    rgba[..., 1] = shade
    rgba[..., 2] = shade
    rgba[..., 3] = np.clip(cloud, 0.0, 1.0)
    return rgba


def _cell_glow_core(n: int = CELL_SIZE) -> np.ndarray:
    """(3,3) Intense radiant impact core with 4-point storm flare + wide soft aura."""
    u, v = _make_uv_grid(n)
    x = u * 2.0 - 1.0
    y = v * 2.0 - 1.0
    r = np.sqrt(x * x + y * y)

    core = np.exp(-((r / 0.18) ** 2))
    halo = np.exp(-((r / 0.52) ** 2)) * 0.58
    ray_h = np.exp(-((np.abs(x) / 0.78) ** 1.6)) * np.exp(-((np.abs(y) / 0.055) ** 2)) * 0.95
    ray_v = np.exp(-((np.abs(y) / 0.78) ** 1.6)) * np.exp(-((np.abs(x) / 0.055) ** 2)) * 0.95
    d1 = np.abs(x - y) * 0.7071
    d2 = np.abs(x + y) * 0.7071
    diag = (np.exp(-((r / 0.48) ** 1.6)) * (np.exp(-((d1 / 0.04) ** 2)) + np.exp(-((d2 / 0.04) ** 2)))) * 0.55

    val = np.clip((core + halo + ray_h + ray_v + diag) * (1.0 - _smoothstep(0.88, 0.99, r)), 0.0, 1.0)
    rgba = np.zeros((n, n, 4), dtype=np.float32)
    rgba[..., 0] = val
    rgba[..., 1] = val
    rgba[..., 2] = val
    rgba[..., 3] = val
    return rgba


def save_rgba_png(rgba_top_down: np.ndarray, out_path: Path) -> None:
    """Write float32 [0..1] RGBA array (row 0 = top) to PNG via Blender Image API (linear/non-color lossless)."""
    h, w, _ = rgba_top_down.shape
    # Blender image buffers are bottom-up! Flip vertically so row 0 is top in PNG.
    flipped = np.flipud(np.clip(rgba_top_down, 0.0, 1.0)).astype(np.float32)

    img_name = f"vfx_export_{out_path.stem}"
    if img_name in bpy.data.images:
        bpy.data.images.remove(bpy.data.images[img_name])

    img = bpy.data.images.new(img_name, width=w, height=h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = "Non-Color"
    img.pixels.foreach_set(flipped.ravel())

    scene = bpy.context.scene
    prev_view = scene.view_settings.view_transform
    prev_fmt = scene.render.image_settings.file_format
    prev_mode = scene.render.image_settings.color_mode
    prev_depth = scene.render.image_settings.color_depth
    prev_comp = scene.render.image_settings.compression
    try:
        scene.view_settings.view_transform = "Raw"
        scene.render.image_settings.file_format = "PNG"
        scene.render.image_settings.color_mode = "RGBA"
        scene.render.image_settings.color_depth = "8"
        scene.render.image_settings.compression = 100
        img.filepath_raw = str(out_path.resolve())
        img.file_format = "PNG"
        img.save()
    finally:
        scene.view_settings.view_transform = prev_view
        scene.render.image_settings.file_format = prev_fmt
        scene.render.image_settings.color_mode = prev_mode
        scene.render.image_settings.color_depth = prev_depth
        scene.render.image_settings.compression = prev_comp


# =====================================================================
# 3. Reusable Lightweight 3D VFX Meshes (bmesh -> canonical .obj)
# =====================================================================

def _canonical_obj(lines: list[str], mesh_name: str) -> str:
    remap, sorted_lists = {}, {}
    for prefix in ("vt ", "vn "):
        items = [ln for ln in lines if ln.startswith(prefix)]
        order = sorted(set(items))
        pos = {item: i + 1 for i, item in enumerate(order)}
        remap[prefix] = {old + 1: pos[item] for old, item in enumerate(items)}
        sorted_lists[prefix] = order
    faces = []
    for ln in lines:
        if ln.startswith("f "):
            corners = []
            for tok in ln.split()[1:]:
                parts = tok.split("/")
                p = parts[0]
                t = str(remap["vt "][int(parts[1])]) if len(parts) > 1 and parts[1] else ""
                n = str(remap["vn "][int(parts[2])]) if len(parts) > 2 and parts[2] else ""
                corners.append(f"{p}/{t}/{n}")
            faces.append("f " + " ".join(corners))
    positions = [ln for ln in lines if ln.startswith("v ")]
    header = [
        "# Generated by tools/make_skill_vfx_assets.py — do not edit by hand",
        f"o {mesh_name}",
    ]
    return "\n".join(header + positions + sorted_lists["vt "] + sorted_lists["vn "] + sorted(faces)) + "\n"


def _create_uv_surface_mesh(
    name: str,
    u_segs: int,
    v_segs: int,
    point_fn,
    wrap_u: bool = True,
) -> bpy.types.Object:
    """Create a triangulated parametric VFX mesh with clean non-overlapping [0..1] UVs."""
    bm = bmesh.new()
    uv_layer = bm.loops.layers.uv.new("UVMap")

    # Duplicate seam column so UV u=1.0 never wraps back to 0.0 across the closing quad!
    grid = []
    for iv in range(v_segs + 1):
        vf = iv / v_segs
        row = []
        for iu in range(u_segs + 1):
            uf = iu / u_segs
            x, y, z = point_fn(uf, vf)
            row.append((bm.verts.new((x, y, z)), uf, vf))
        grid.append(row)

    for iv in range(v_segs):
        for iu in range(u_segs):
            v00, u00, t00 = grid[iv][iu]
            v10, u10, t10 = grid[iv][iu + 1]
            v11, u11, t11 = grid[iv + 1][iu + 1]
            v01, u01, t01 = grid[iv + 1][iu]
            f1 = bm.faces.new((v00, v10, v11))
            f1.smooth = True
            for loop, uv in zip(f1.loops, ((u00, t00), (u10, t10), (u11, t11))):
                loop[uv_layer].uv = uv
            f2 = bm.faces.new((v00, v11, v01))
            f2.smooth = True
            for loop, uv in zip(f2.loops, ((u00, t00), (u11, t11), (u01, t01))):
                loop[uv_layer].uv = uv

    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    return ob


def _export_vfx_obj(ob: bpy.types.Object, out_path: Path) -> None:
    prev_loc = ob.location.copy()
    ob.location = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()

    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.wm.obj_export(
        filepath=str(out_path.resolve()),
        export_selected_objects=True,
        forward_axis="NEGATIVE_Z",
        up_axis="Y",
        export_uv=True,
        export_normals=True,
        export_materials=False,
        export_triangulated_mesh=False,
        export_colors=False,
        export_vertex_groups=False,
        apply_modifiers=True,
    )
    ob.location = prev_loc
    bpy.context.view_layer.update()

    lines = [ln for ln in out_path.read_text(encoding="utf-8").splitlines() if not ln.startswith("#")]
    out_path.write_text(_canonical_obj(lines, ob.name), encoding="utf-8", newline="\n")


def _build_vfx_meshes(mesh_dir: Path, coll: bpy.types.Collection) -> list[bpy.types.Object]:
    mesh_dir.mkdir(parents=True, exist_ok=True)
    created: list[bpy.types.Object] = []

    # 1. vfx_pillar: tapered vertical open cylinder (lightning pillars, beams)
    def pillar_fn(u: float, v: float):
        ang = u * 2.0 * math.pi
        rad = 0.50 * (1.0 - 0.24 * v) + 0.03 * math.sin(v * math.pi * 3.0)
        return (rad * math.cos(ang), rad * math.sin(ang), v * 1.0)

    pillar = _create_uv_surface_mesh("vfx_pillar", 24, 6, pillar_fn)
    coll.objects.link(pillar)
    _export_vfx_obj(pillar, mesh_dir / "vfx_pillar.obj")
    pillar.location = (-3.0, 0.0, 0.0)
    created.append(pillar)

    # 2. vfx_ring: beveled expanding shockwave / aura collar
    def ring_fn(u: float, v: float):
        ang = u * 2.0 * math.pi
        rad = 0.55 + 0.45 * v
        z = 0.14 * math.sin(v * math.pi)
        return (rad * math.cos(ang), rad * math.sin(ang), z)

    ring = _create_uv_surface_mesh("vfx_ring", 32, 3, ring_fn)
    coll.objects.link(ring)
    _export_vfx_obj(ring, mesh_dir / "vfx_ring.obj")
    ring.location = (-1.0, 0.0, 0.0)
    created.append(ring)

    # 3. vfx_vortex: twisted cyclone funnel (ready for Redemoinho de Vazante)
    def vortex_fn(u: float, v: float):
        twist = v * math.pi * 1.4
        ang = u * 2.0 * math.pi + twist
        rad = 0.28 + 0.85 * (v ** 1.35)
        return (rad * math.cos(ang), rad * math.sin(ang), v * 1.0)

    vortex = _create_uv_surface_mesh("vfx_vortex", 28, 8, vortex_fn)
    coll.objects.link(vortex)
    _export_vfx_obj(vortex, mesh_dir / "vfx_vortex.obj")
    vortex.location = (1.2, 0.0, 0.0)
    created.append(vortex)

    # 4. vfx_dome: open smooth hemisphere dome (ready for Casca de Rocha / Névoa Cega)
    def dome_fn(u: float, v: float):
        ang = u * 2.0 * math.pi
        elev = v * (math.pi * 0.48)  # tiny open pole avoids degenerate zero-area tris
        rad = math.cos(elev)
        z = math.sin(elev)
        return (rad * math.cos(ang), rad * math.sin(ang), z)

    dome = _create_uv_surface_mesh("vfx_dome", 24, 10, dome_fn)
    coll.objects.link(dome)
    _export_vfx_obj(dome, mesh_dir / "vfx_dome.obj")
    dome.location = (3.4, 0.0, 0.0)
    created.append(dome)

    return created


def _setup_live_showcase(meshes: list[bpy.types.Object], atlas_path: Path, coll: bpy.types.Collection) -> None:
    """Attach emissive preview materials + atlas board so the user can inspect the kit live in Blender."""
    mat_colors = [
        ("M_VfxPillar_Storm", (0.28, 0.92, 1.0, 1.0)),
        ("M_VfxRing_Mire", (0.12, 0.88, 0.72, 1.0)),
        ("M_VfxVortex_Ebb", (0.18, 0.72, 1.0, 1.0)),
        ("M_VfxDome_Mist", (0.45, 0.95, 0.88, 1.0)),
    ]
    for ob, (mname, col) in zip(meshes, mat_colors):
        m = bpy.data.materials.new(mname)
        m.use_nodes = True
        bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = col
        bsdf.inputs["Emission Color"].default_value = col
        bsdf.inputs["Emission Strength"].default_value = 1.6
        bsdf.inputs["Alpha"].default_value = 0.72
        ob.data.materials.clear()
        ob.data.materials.append(m)

    # Add an upright preview board displaying elements_vfx_sheet.png behind the meshes
    bpy.ops.mesh.primitive_plane_add(size=3.2, location=(0.2, 2.2, 1.6), rotation=(math.pi * 0.5, 0.0, 0.0))
    board = bpy.context.active_object
    board.name = "vfx_atlas_preview"
    for c in list(board.users_collection):
        c.objects.unlink(board)
    coll.objects.link(board)

    bm = bpy.data.materials.new("M_VfxAtlasPreview")
    bm.use_nodes = True
    nt = bm.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(str(atlas_path.resolve()), check_existing=True)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Emission Color"])
    bsdf.inputs["Emission Strength"].default_value = 1.1
    board.data.materials.append(bm)


def build_all(out_dir: str = "Content/Vfx", keep_showcase: bool = False) -> dict:
    vfx_dir = Path(out_dir)
    vfx_dir.mkdir(parents=True, exist_ok=True)
    mesh_dir = vfx_dir / "Meshes"

    # Reset scene cleanly: in headless mode use factory startup; in live Blender preserve add-ons/sockets!
    if not keep_showcase:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    else:
        for obj in list(bpy.data.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        for col_old in list(bpy.data.collections):
            if col_old.name == "SkillVfxKit":
                bpy.data.collections.remove(col_old)
    coll = bpy.data.collections.new("SkillVfxKit")
    bpy.context.scene.collection.children.link(coll)

    # 1. Seamless noise tile
    noise_rgba = generate_noise_tile(NOISE_SIZE)
    noise_path = vfx_dir / "vfx_noise_tile.png"
    save_rgba_png(noise_rgba, noise_path)

    # 2. Modular 4x4 VFX atlas (1024x1024)
    specs = [
        ("puddle_mask", 0, 0, _cell_puddle_mask),
        ("tribal_ring", 1, 0, _cell_tribal_ring),
        ("scorch_trail", 2, 0, _cell_scorch_trail),
        ("vortex_spiral", 3, 0, _cell_vortex_spiral),
        ("plasma_beam", 0, 1, _cell_plasma_beam),
        ("lightning_bolt", 1, 1, _cell_lightning_bolt),
        ("lightning_pillar", 2, 1, _cell_lightning_pillar),
        ("ripple_ring", 3, 1, _cell_ripple_ring),
        ("bubble_0", 0, 2, lambda n=CELL_SIZE: _cell_bubble_frame(0, n)),
        ("bubble_1", 1, 2, lambda n=CELL_SIZE: _cell_bubble_frame(1, n)),
        ("bubble_2", 2, 2, lambda n=CELL_SIZE: _cell_bubble_frame(2, n)),
        ("bubble_3", 3, 2, lambda n=CELL_SIZE: _cell_bubble_frame(3, n)),
        ("rain_streak", 0, 3, _cell_rain_streak),
        ("electric_arc", 1, 3, _cell_electric_arc),
        ("ozone_smoke", 2, 3, _cell_ozone_smoke),
        ("glow_core", 3, 3, _cell_glow_core),
    ]

    atlas = np.zeros((ATLAS_SIZE, ATLAS_SIZE, 4), dtype=np.float32)
    entries = []
    for sprite_id, col, row, fn in specs:
        tile = fn(CELL_SIZE)
        y0 = row * CELL_SIZE
        x0 = col * CELL_SIZE
        atlas[y0:y0 + CELL_SIZE, x0:x0 + CELL_SIZE] = tile
        entries.append({"id": sprite_id, "col": col, "row": row})

    atlas_path = vfx_dir / "elements_vfx_sheet.png"
    save_rgba_png(atlas, atlas_path)

    # 3. 3D VFX meshes (.obj)
    meshes = _build_vfx_meshes(mesh_dir, coll)

    meta = {
        "cell_width": CELL_SIZE,
        "cell_height": CELL_SIZE,
        "columns": GRID_COLS,
        "rows": GRID_ROWS,
        "noise_tile": "vfx_noise_tile.png",
        "meshes": [f"Meshes/{ob.name}.obj" for ob in meshes],
        "sprites": entries,
    }
    json_path = vfx_dir / "elements_vfx_sheet.json"
    json_path.write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")

    if keep_showcase:
        _setup_live_showcase(meshes, atlas_path, coll)
        # Add a gentle studio sun + camera for viewport inspection
        sun_data = bpy.data.lights.new("ShowcaseSun", type="SUN")
        sun_data.energy = 2.0
        sun_obj = bpy.data.objects.new("ShowcaseSun", sun_data)
        sun_obj.rotation_euler = (math.radians(50), 0.0, math.radians(-30))
        coll.objects.link(sun_obj)

        cam_data = bpy.data.cameras.new("ShowcaseCam")
        cam_obj = bpy.data.objects.new("ShowcaseCam", cam_data)
        cam_obj.location = (0.2, -6.5, 4.0)
        direction = Vector((0.2, 0.5, 0.9)) - cam_obj.location
        cam_obj.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
        coll.objects.link(cam_obj)
        bpy.context.scene.camera = cam_obj

    summary = {
        "atlas": str(atlas_path),
        "json": str(json_path),
        "noise": str(noise_path),
        "meshes": [str(mesh_dir / f"{ob.name}.obj") for ob in meshes],
    }
    print(f"VFX KIT GENERATED: {json.dumps(summary)}")
    return summary


if __name__ == "__main__":
    build_all(keep_showcase=False)
