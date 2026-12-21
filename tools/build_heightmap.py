#!/usr/bin/env python3
"""Compose the global terrain heightfield from the relief shapes drawn in Tiled (ESPECIFICACAO_TECNICA §8.20.7).

Inputs
    Content/World/amazonia.world and its region maps:
        layer `relief`: HeightArea (polygon / rectangle / ellipse), Ramp (polyline)
        layer `water`:  River (polyline; flows from its first point to its last), Water (polygon / rectangle / ellipse)
    content-src/tiled/amazonia.tiled-project (class defaults for fields an object does not override)

Outputs (all generated; never edit by hand)
    Content/World/terrain_height.r16 + terrain_height.json   runtime heightfield, 1 m resolution (§8.20.7)
    content-src/tiled/height_preview/<zone_id>.jpg            shaded relief shown in each map's `height_preview` layer
    content-src/tiled/height_preview/world.png                whole-world overview at 2 px/m

Composition order: HeightAreas (map order of the .world, then object order; later shapes win where they overlap)
-> roughness noise -> Ramps -> Rivers (merged into chains by touching end points) -> Water bodies.

Usage:
    python3 tools/build_heightmap.py
"""

from __future__ import annotations

import hashlib
import json
import math
import random
import sys
import tempfile
from array import array
from dataclasses import dataclass
from pathlib import Path

from PIL import Image, ImageDraw, ImageFilter

WORLD_FILE = Path("Content/World/amazonia.world")
PROJECT_FILE = Path("content-src/tiled/amazonia.tiled-project")
R16_FILE = Path("Content/World/terrain_height.r16")
META_FILE = Path("Content/World/terrain_height.json")
PREVIEW_DIR = Path("content-src/tiled/height_preview")

PPM = 32  # Tiled pixels per meter (§7.2)
RELIEF_SEED = 1337  # roughness noise; one global field so region borders never show a seam
NOISE_OCTAVES = ((64.0, 1.0), (32.0, 0.5), (16.0, 0.25), (8.0, 0.125))  # (feature size m, amplitude)
RIVER_SURFACE_DROP_M = 0.3  # water surface sits a little below the surrounding ground
BANK_WIDTH_M = 8.0  # banks beside a river are cut down to a walkable slope over this width
BANK_SLOPE = 0.38  # rise per meter of bank (~21 degrees, gentle and walkable)
WATER_BANK_WIDTH_M = 6.0  # smooth walkable bank easement around water bodies
WATER_BANK_SLOPE = 0.35  # rise per meter of lake/pool bank (~19 degrees)
SHORE_SIGMA_M = 1.5  # softness of a water body's shore
RIVER_SAMPLE_M = 2.0  # spacing of the river samples written for the runtime
CONTOUR_STEP_M = 2.0


@dataclass
class Shape:
    zone_id: str
    object_id: int
    name: str
    cls: str
    props: dict
    points: list[tuple[float, float]]  # global meters (x east, z south)


# --------------------------------------------------------------------------------------------------- loading


def class_defaults() -> dict[str, dict]:
    project = json.loads(PROJECT_FILE.read_text(encoding="utf-8"))
    return {
        t["name"]: {m["name"]: m["value"] for m in t["members"]}
        for t in project["propertyTypes"]
        if t["type"] == "class"
    }


def rotate(px: float, py: float, degrees: float) -> tuple[float, float]:
    """Tiled rotation: clockwise on screen (y down) around the object's origin."""
    if not degrees:
        return px, py
    r = math.radians(degrees)
    c, s = math.cos(r), math.sin(r)
    return px * c - py * s, px * s + py * c


def object_outline(o: dict) -> list[tuple[float, float]] | None:
    """Object geometry in map pixels, or None for point / text / tile objects."""
    x, y, rot = o["x"], o["y"], o.get("rotation", 0)
    if "polygon" in o:
        rel = [(p["x"], p["y"]) for p in o["polygon"]]
    elif "polyline" in o:
        rel = [(p["x"], p["y"]) for p in o["polyline"]]
    elif o.get("point") or "text" in o or "gid" in o:
        return None
    elif o.get("ellipse"):
        w, h = o["width"], o["height"]
        rel = [(w / 2 + w / 2 * math.cos(a), h / 2 + h / 2 * math.sin(a))
               for a in (i * 2 * math.pi / 40 for i in range(40))]
    elif o.get("width", 0) > 0 and o.get("height", 0) > 0:
        w, h = o["width"], o["height"]
        rel = [(0, 0), (w, 0), (w, h), (0, h)]
    else:
        return None
    return [(x + rx, y + ry) for rx, ry in (rotate(px, py, rot) for px, py in rel)]


def load_world(defaults: dict[str, dict]):
    world = json.loads(WORLD_FILE.read_text(encoding="utf-8"))
    regions, shapes = [], {"HeightArea": [], "Ramp": [], "River": [], "Water": []}
    for entry in world["maps"]:
        path = WORLD_FILE.parent / entry["fileName"]
        tmj = json.loads(path.read_text(encoding="utf-8"))
        props = {p["name"]: p["value"] for p in tmj.get("properties", [])}
        zone_id = props.get("zone_id", path.stem)
        ox, oz = entry["x"] / PPM, entry["y"] / PPM
        w_m = tmj["width"] * tmj["tilewidth"] / PPM
        h_m = tmj["height"] * tmj["tileheight"] / PPM
        regions.append((zone_id, ox, oz, w_m, h_m))
        for layer in tmj["layers"]:
            if layer.get("type") != "objectgroup" or layer["name"] not in ("relief", "water"):
                continue
            for o in layer["objects"]:
                cls = o.get("type") or o.get("class") or ""
                if cls not in shapes:
                    continue
                outline = object_outline(o)
                if not outline or len(outline) < 2:
                    continue
                merged = dict(defaults.get(cls, {}))
                merged.update({p["name"]: p["value"] for p in o.get("properties", [])})
                pts = [(ox + px / PPM, oz + py / PPM) for px, py in outline]
                shapes[cls].append(Shape(zone_id, o["id"], o.get("name", ""), cls, merged, pts))
    return regions, shapes


def check_regions(regions) -> tuple[int, int]:
    """I-20: region maps do not overlap and exactly cover the heightfield domain."""
    width = max(ox + w for _, ox, _, w, _ in regions)
    depth = max(oz + h for _, _, oz, _, h in regions)
    errors = []
    if min(ox for _, ox, _, _, _ in regions) != 0 or min(oz for _, _, oz, _, _ in regions) != 0:
        errors.append("the world must start at (0, 0)")
    for i, a in enumerate(regions):
        for b in regions[i + 1:]:
            if a[1] < b[1] + b[3] and b[1] < a[1] + a[3] and a[2] < b[2] + b[4] and b[2] < a[2] + a[4]:
                errors.append(f"regions {a[0]} and {b[0]} overlap")
    if abs(sum(w * h for *_, w, h in regions) - width * depth) > 1e-6:
        errors.append("regions leave holes in the world rectangle")
    if errors:
        sys.exit("I-20 violated: " + "; ".join(errors))
    return int(round(width)), int(round(depth))


# --------------------------------------------------------------------------------------------------- field


class Field:
    def __init__(self, width_m: int, depth_m: int):
        self.ws, self.ds = width_m + 1, depth_m + 1  # samples at integer meters, edges included
        n = self.ws * self.ds
        self.h = array("f", bytes(4 * n))
        self.rough = array("f", bytes(4 * n))
        self.water = bytearray(n)  # 1 where the sample is under water (previews)

    def sample(self, x: float, z: float) -> float:
        x = min(max(x, 0.0), self.ws - 1.001)
        z = min(max(z, 0.0), self.ds - 1.001)
        ix, iz = int(x), int(z)
        fx, fz = x - ix, z - iz
        k = iz * self.ws + ix
        h = self.h
        top = h[k] + (h[k + 1] - h[k]) * fx
        bottom = h[k + self.ws] + (h[k + self.ws + 1] - h[k + self.ws]) * fx
        return top + (bottom - top) * fz


def polygon_weight(points, grow_m: float, sigma_m: float):
    """Rasterized polygon at 1 px/m: (x0, z0, width, height, bytes). grow_m dilates, sigma_m softens."""
    pad = grow_m + 3 * sigma_m + 2
    x0 = math.floor(min(p[0] for p in points) - pad)
    z0 = math.floor(min(p[1] for p in points) - pad)
    x1 = math.ceil(max(p[0] for p in points) + pad)
    z1 = math.ceil(max(p[1] for p in points) + pad)
    img = Image.new("L", (x1 - x0 + 1, z1 - z0 + 1), 0)
    draw = ImageDraw.Draw(img)
    local = [(px - x0, pz - z0) for px, pz in points]
    draw.polygon(local, fill=255)
    if grow_m > 0:
        draw.line(local + [local[0]], fill=255, width=max(1, round(2 * grow_m)), joint="curve")
    if sigma_m > 0:
        img = img.filter(ImageFilter.GaussianBlur(sigma_m))
    return x0, z0, img.width, img.height, img.tobytes()


def apply_height_area(f: Field, s: Shape) -> None:
    blend = max(0.0, float(s.props["blend_m"]))
    target, rough = float(s.props["height_m"]), float(s.props["roughness_m"])
    # Grow by half the blend and blur with sigma = blend/4: full weight at the outline, ~0 at outline + blend.
    x0, z0, w, h, data = polygon_weight(s.points, blend / 2, blend / 4)
    for j in range(h):
        z = z0 + j
        if not 0 <= z < f.ds:
            continue
        row = j * w
        base = z * f.ws
        for i in range(w):
            v = data[row + i]
            x = x0 + i
            if v and 0 <= x < f.ws:
                t = v / 255.0
                k = base + x
                f.h[k] += (target - f.h[k]) * t
                f.rough[k] += (rough - f.rough[k]) * t


def apply_noise(f: Field) -> None:
    rng = random.Random(RELIEF_SEED)
    total = array("f", bytes(4 * f.ws * f.ds))
    for size, amp in NOISE_OCTAVES:
        gw, gh = int(f.ws / size) + 3, int(f.ds / size) + 3
        grid = Image.new("L", (gw, gh))
        grid.putdata([rng.randrange(256) for _ in range(gw * gh)])
        smooth = grid.resize((f.ws, f.ds), Image.BICUBIC).tobytes()
        for k, v in enumerate(smooth):
            total[k] += amp * (v / 127.5 - 1.0)
    peak = max(abs(v) for v in total) or 1.0
    for k in range(len(total)):
        if f.rough[k]:
            f.h[k] += f.rough[k] * total[k] / peak


def nearest_on_polyline(f: Field, points, reach: float) -> dict[int, tuple[float, float]]:
    """For every sample within reach of the polyline: (distance, arc length of the closest point)."""
    best: dict[int, tuple[float, float]] = {}
    s0 = 0.0
    for (ax, az), (bx, bz) in zip(points, points[1:]):
        dx, dz = bx - ax, bz - az
        seg2 = dx * dx + dz * dz
        seg = math.sqrt(seg2)
        if seg < 1e-6:
            continue
        xa = max(0, math.floor(min(ax, bx) - reach))
        xb = min(f.ws - 1, math.ceil(max(ax, bx) + reach))
        za = max(0, math.floor(min(az, bz) - reach))
        zb = min(f.ds - 1, math.ceil(max(az, bz) + reach))
        for z in range(za, zb + 1):
            for x in range(xa, xb + 1):
                t = ((x - ax) * dx + (z - az) * dz) / seg2
                t = 0.0 if t < 0 else 1.0 if t > 1 else t
                px, pz = ax + dx * t - x, az + dz * t - z
                d = math.sqrt(px * px + pz * pz)
                if d <= reach:
                    k = z * f.ws + x
                    old = best.get(k)
                    if old is None or d < old[0]:
                        best[k] = (d, s0 + seg * t)
        s0 += seg
    return best


def smoothstep(t: float) -> float:
    t = 0.0 if t < 0 else 1.0 if t > 1 else t
    return t * t * (3 - 2 * t)


def polyline_length(points) -> float:
    return sum(math.dist(a, b) for a, b in zip(points, points[1:]))


def apply_ramp(f: Field, s: Shape) -> None:
    half = max(0.5, float(s.props["width_m"]) / 2)
    h0, h1 = float(s.props["from_height_m"]), float(s.props["to_height_m"])
    length = polyline_length(s.points) or 1.0
    for k, (d, along) in nearest_on_polyline(f, s.points, 2 * half).items():
        weight = 1.0 if d <= half else 1.0 - smoothstep((d - half) / half)
        target = h0 + (h1 - h0) * min(1.0, along / length)
        f.h[k] += (target - f.h[k]) * weight


def river_chains(rivers: list[Shape]) -> list[list[Shape]]:
    """Joins rivers whose last point touches another river's first point (a river crossing a region border)."""
    remaining = list(rivers)
    chains = []
    while remaining:
        chain = [remaining.pop(0)]
        grown = True
        while grown:
            grown = False
            for r in remaining:
                if math.dist(chain[-1].points[-1], r.points[0]) < 0.75:
                    chain.append(r)
                    remaining.remove(r)
                    grown = True
                    break
                if math.dist(r.points[-1], chain[0].points[0]) < 0.75:
                    chain.insert(0, r)
                    remaining.remove(r)
                    grown = True
                    break
        chains.append(chain)
    return chains


def apply_river_chain(f: Field, chain: list[Shape], precomputed_surface: list[float] | None = None) -> dict:
    points = [chain[0].points[0]]
    for r in chain:
        points.extend(r.points[1:])
    length = polyline_length(points)

    # Water surface along the chain: ground height under the centre line, never rising downstream.
    steps = max(2, int(length) + 1)
    if precomputed_surface is not None and len(precomputed_surface) == steps:
        surface = precomputed_surface
    else:
        surface = []
        seg_index, seg_start = 0, 0.0
        lowest = math.inf
        for i in range(steps):
            target = length * i / (steps - 1)
            while seg_index < len(points) - 2 and seg_start + math.dist(points[seg_index], points[seg_index + 1]) < target:
                seg_start += math.dist(points[seg_index], points[seg_index + 1])
                seg_index += 1
            a, b = points[seg_index], points[seg_index + 1]
            seg = math.dist(a, b) or 1.0
            t = min(1.0, (target - seg_start) / seg)
            lowest = min(lowest, f.sample(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
            surface.append(lowest - RIVER_SURFACE_DROP_M)

    def surface_at(along: float) -> float:
        u = min(max(along / length * (steps - 1), 0.0), steps - 1.0)
        i = min(int(u), steps - 2)
        return surface[i] + (surface[i + 1] - surface[i]) * (u - i)

    along_offset = 0.0
    for r in chain:
        half = max(0.5, float(r.props["width_m"]) / 2)
        depth = float(r.props["depth_m"])
        for k, (d, along) in nearest_on_polyline(f, r.points, half + BANK_WIDTH_M).items():
            surf = surface_at(along_offset + along)
            if d <= half:
                u = d / half
                channel = math.cos(math.pi / 2 * u) ** 2
                # Subtle organic ripples and sediment dunes along the riverbed
                bed_wave = (
                    math.sin((along_offset + along) * 0.45) * 0.05 +
                    math.cos((along_offset + along) * 0.90 + u * 2.0) * 0.025
                ) * channel
                bottom = surf - (depth * channel + bed_wave)
                f.h[k] = min(f.h[k], bottom)
                f.water[k] = 1
            else:
                w = 1.0 - smoothstep((d - half) / BANK_WIDTH_M)
                target_bank = surf + BANK_SLOPE * (d - half)
                if target_bank < f.h[k]:
                    f.h[k] = f.h[k] * (1.0 - w) + target_bank * w
        along_offset += polyline_length(r.points)

    # Resample the chain every RIVER_SAMPLE_M so the runtime water follows waterfalls that happen mid-segment.
    widths_by_segment = []
    for r in chain:
        widths_by_segment.extend([float(r.props["width_m"])] * (len(r.points) - 1))
    samples, sample_surface, sample_width = [], [], []
    run = 0.0
    for seg, (a, b) in enumerate(zip(points, points[1:])):
        seg_len = math.dist(a, b)
        n = max(1, math.ceil(seg_len / RIVER_SAMPLE_M))
        for i in range(n + (1 if seg == len(points) - 2 else 0)):
            t = i / n
            samples.append([round(a[0] + (b[0] - a[0]) * t, 3), round(a[1] + (b[1] - a[1]) * t, 3)])
            sample_surface.append(round(surface_at(run + seg_len * t), 3))
            sample_width.append(widths_by_segment[seg])
        run += seg_len
    return {
        "objects": [{"zone_id": r.zone_id, "object_id": r.object_id, "name": r.name} for r in chain],
        "points_m": samples,
        "surface_m": sample_surface,
        "width_per_point_m": sample_width,
    }


def point_in_polygon(px: float, pz: float, pts: list[tuple[float, float]]) -> bool:
    inside = False
    j = len(pts) - 1
    for i in range(len(pts)):
        xi, zi = pts[i]
        xj, zj = pts[j]
        if ((zi > pz) != (zj > pz)) and (px < (xj - xi) * (pz - zi) / (zj - zi + 1e-12) + xi):
            inside = not inside
        j = i
    return inside


def dist_to_polygon_outline(px: float, pz: float, pts: list[tuple[float, float]]) -> float:
    min_d = math.inf
    n = len(pts)
    for i in range(n):
        ax, az = pts[i]
        bx, bz = pts[(i + 1) % n]
        abx, abz = bx - ax, bz - az
        len2 = abx * abx + abz * abz
        if len2 < 1e-8:
            d = math.hypot(px - ax, pz - az)
        else:
            t = max(0.0, min(1.0, ((px - ax) * abx + (pz - az) * abz) / len2))
            d = math.hypot(px - (ax + t * abx), pz - (az + t * abz))
        if d < min_d:
            min_d = d
    return min_d


def apply_water(f: Field, s: Shape, surface_override: float | None = None) -> dict:
    pts = [(p[0], p[1]) for p in s.points]
    if surface_override is not None:
        surface = surface_override
    else:
        boundary = []
        for a, b in zip(pts, pts[1:] + pts[:1]):
            n = max(1, int(math.dist(a, b) * 2))
            boundary.extend(f.sample(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n) for i in range(n))
        surface = min(boundary) - RIVER_SURFACE_DROP_M
    depth = float(s.props["depth_m"])

    pad = WATER_BANK_WIDTH_M + 2.0
    min_x = max(0, int(math.floor(min(p[0] for p in pts) - pad)))
    max_x = min(f.ws - 1, int(math.ceil(max(p[0] for p in pts) + pad)))
    min_z = max(0, int(math.floor(min(p[1] for p in pts) - pad)))
    max_z = min(f.ds - 1, int(math.ceil(max(p[1] for p in pts) + pad)))

    ramp_width = 5.0

    for z in range(min_z, max_z + 1):
        for x in range(min_x, max_x + 1):
            px, pz = float(x), float(z)
            inside = point_in_polygon(px, pz, pts)
            d = dist_to_polygon_outline(px, pz, pts)
            k = z * f.ws + x

            if inside:
                f.water[k] = 1
                t = min(1.0, d / ramp_width)
                depth_factor = 0.5 * (1.0 - math.cos(t * math.pi))
                # Organic natural bed undulations: subtle sandbars, sediment waves and dunes
                bed_noise = (
                    math.sin(x * 0.38 + z * 0.27) * 0.06 +
                    math.cos(x * 0.65 - z * 0.52) * 0.03 +
                    math.sin((x + z) * 0.95) * 0.015
                ) * depth_factor
                bottom = surface - (depth * depth_factor + bed_noise)
                f.h[k] = min(f.h[k], bottom)
            elif d <= WATER_BANK_WIDTH_M:
                # Gentle walkable shore bank: smoothly cuts high terrain down to meet the water line
                w = 1.0 - smoothstep(d / WATER_BANK_WIDTH_M)
                target_bank = surface + WATER_BANK_SLOPE * d
                if target_bank < f.h[k]:
                    f.h[k] = f.h[k] * (1.0 - w) + target_bank * w

    return {"zone_id": s.zone_id, "object_id": s.object_id, "name": s.name,
            "surface_m": round(surface, 3), "depth_m": depth}


# --------------------------------------------------------------------------------------------------- output


def encode_r16(f: Field) -> tuple[bytes, dict]:
    lo, hi = min(f.h), max(f.h)
    offset = math.floor(lo) - 1.0
    scale = math.ceil(hi - offset) + 1.0
    values = array("H", (round((v - offset) / scale * 65535) for v in f.h))
    if sys.byteorder == "big":
        values.byteswap()
    return values.tobytes(), {"height_offset_m": offset, "height_scale_m": scale, "min_m": round(lo, 3), "max_m": round(hi, 3)}


HYPSOMETRY = [(-12.0, (70, 58, 82)), (-4.0, (72, 92, 66)), (0.0, (92, 122, 72)),
              (4.0, (124, 142, 84)), (10.0, (154, 144, 104)), (18.0, (196, 186, 170))]


def ground_color(height: float) -> tuple[float, float, float]:
    if height <= HYPSOMETRY[0][0]:
        return HYPSOMETRY[0][1]
    for (h0, c0), (h1, c1) in zip(HYPSOMETRY, HYPSOMETRY[1:]):
        if height <= h1:
            t = (height - h0) / (h1 - h0)
            return tuple(a + (b - a) * t for a, b in zip(c0, c1))
    return HYPSOMETRY[-1][1]


def shaded(f: Field) -> Image.Image:
    lx, ly, lz = -0.55, 0.70, -0.45  # light from the north-west, above
    norm = math.sqrt(lx * lx + ly * ly + lz * lz)
    lx, ly, lz = lx / norm, ly / norm, lz / norm
    out = bytearray(3 * f.ws * f.ds)
    h, ws, ds = f.h, f.ws, f.ds
    for z in range(ds):
        for x in range(ws):
            k = z * ws + x
            gx = (h[k + 1 if x < ws - 1 else k] - h[k - 1 if x else k]) / 2
            gz = (h[k + ws if z < ds - 1 else k] - h[k - ws if z else k]) / 2
            nx, ny, nz = -gx, 1.0, -gz
            nl = math.sqrt(nx * nx + ny * ny + nz * nz)
            light = max(0.0, (nx * lx + ny * ly + nz * lz) / nl)
            shade = 0.45 + 0.75 * light
            if f.water[k]:
                r, g, b = 52, 96, 140
                shade = 0.85 + 0.25 * light
            else:
                r, g, b = ground_color(h[k])
            band = math.floor(h[k] / CONTOUR_STEP_M)
            if (x < ws - 1 and math.floor(h[k + 1] / CONTOUR_STEP_M) != band) or \
               (z < ds - 1 and math.floor(h[k + ws] / CONTOUR_STEP_M) != band):
                shade *= 0.78
            out[3 * k] = min(255, int(r * shade))
            out[3 * k + 1] = min(255, int(g * shade))
            out[3 * k + 2] = min(255, int(b * shade))
    return Image.frombytes("RGB", (ws, ds), bytes(out))


def write_previews(f: Field, regions) -> None:
    PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
    img = shaded(f)
    img.resize((img.width * 2, img.height * 2), Image.NEAREST).save(PREVIEW_DIR / "world.png")
    for zone_id, ox, oz, w, h in regions:
        crop = img.crop((int(ox), int(oz), int(ox + w), int(oz + h)))
        # Image layers draw at map-pixel size, so the preview matches the map's 32 px per meter.
        crop.resize((int(w) * PPM, int(h) * PPM), Image.BICUBIC).save(PREVIEW_DIR / f"{zone_id}.jpg", quality=82)


def sources_hash() -> str:
    """SHA-256 over the .world and region maps (relative path + bytes, ordinal order): a content test compares it
    with the current maps, so a map edited without re-running this tool is caught."""
    root = WORLD_FILE.parent
    files = [WORLD_FILE] + sorted(root.glob("Regions/*.tmj"))
    digest = hashlib.sha256()
    for path in sorted(files, key=lambda q: q.relative_to(root).as_posix()):
        digest.update(path.relative_to(root).as_posix().encode("utf-8"))
        digest.update(path.read_bytes())
    return digest.hexdigest()


def main() -> int:
    source_digest = sources_hash()
    defaults = class_defaults()
    regions, shapes = load_world(defaults)
    width, depth = check_regions(regions)
    f = Field(width, depth)

    for s in shapes["HeightArea"]:
        if len(s.points) >= 3:
            apply_height_area(f, s)
    apply_noise(f)
    for s in shapes["Ramp"]:
        apply_ramp(f, s)

    # Solve continuous, matching water surfaces from the uncarved terrain so rivers and water
    # bodies connect seamlessly with zero vertical step/cliff artifacts at junctions.
    chains = river_chains(shapes["River"])
    water_shapes = [s for s in shapes["Water"] if len(s.points) >= 3]

    wb_natural = {}
    for s in water_shapes:
        pts = [(p[0], p[1]) for p in s.points]
        boundary = []
        for a, b in zip(pts, pts[1:] + pts[:1]):
            n = max(1, int(math.dist(a, b) * 2))
            boundary.extend(f.sample(a[0] + (b[0] - a[0]) * i / n, a[1] + (b[1] - a[1]) * i / n) for i in range(n))
        wb_natural[s.name] = min(boundary)

    chain_data = []
    for chain in chains:
        points = [chain[0].points[0]]
        for r in chain:
            points.extend(r.points[1:])
        length = polyline_length(points)
        steps = max(2, int(length) + 1)
        surface = []
        seg_index, seg_start = 0, 0.0
        lowest = math.inf
        for i in range(steps):
            target = length * i / (steps - 1)
            while seg_index < len(points) - 2 and seg_start + math.dist(points[seg_index], points[seg_index + 1]) < target:
                seg_start += math.dist(points[seg_index], points[seg_index + 1])
                seg_index += 1
            a, b = points[seg_index], points[seg_index + 1]
            seg = math.dist(a, b) or 1.0
            t = min(1.0, (target - seg_start) / seg)
            lowest = min(lowest, f.sample(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
            surface.append(lowest - RIVER_SURFACE_DROP_M)
        chain_data.append({"chain": chain, "points": points, "surface": surface})

    wb_final_surface = {}
    for data in chain_data:
        p_start = data["points"][0]
        p_end = data["points"][-1]
        for wb in water_shapes:
            wb_pts = [(p[0], p[1]) for p in wb.points]
            if point_in_polygon(p_start[0], p_start[1], wb_pts) or dist_to_polygon_outline(p_start[0], p_start[1], wb_pts) < 4.0:
                shared_surf = data["surface"][0]
                wb_final_surface[wb.name] = shared_surf
                data["surface"][0] = shared_surf
            if point_in_polygon(p_end[0], p_end[1], wb_pts) or dist_to_polygon_outline(p_end[0], p_end[1], wb_pts) < 4.0:
                wb_surf = wb_final_surface.get(wb.name, wb_natural[wb.name] - RIVER_SURFACE_DROP_M)
                shared_surf = min(data["surface"][-1], wb_surf)
                wb_final_surface[wb.name] = shared_surf
                data["surface"][-1] = shared_surf

    for wb in water_shapes:
        if wb.name not in wb_final_surface:
            wb_final_surface[wb.name] = wb_natural[wb.name] - RIVER_SURFACE_DROP_M

    for data in chain_data:
        surf = data["surface"]
        for i in range(1, len(surf)):
            if surf[i] > surf[i - 1]:
                surf[i] = surf[i - 1]

    rivers = [apply_river_chain(f, data["chain"], precomputed_surface=data["surface"]) for data in chain_data]
    waters = [apply_water(f, s, surface_override=wb_final_surface[s.name]) for s in water_shapes]

    raw, stats = encode_r16(f)
    meta = {
        "format": "r16",
        "generated_by": "tools/build_heightmap.py",
        "sources_sha256": source_digest,
        "r16_sha256": hashlib.sha256(raw).hexdigest(),
        "width_samples": f.ws,
        "depth_samples": f.ds,
        "resolution_m": 1.0,
        "origin_m": [0.0, 0.0],
        "height_offset_m": stats["height_offset_m"],
        "height_scale_m": stats["height_scale_m"],
        "rivers": rivers,
        "water_bodies": waters,
    }
    with tempfile.TemporaryDirectory(prefix=".heightfield-", dir=META_FILE.parent) as temporary:
        staged_binary = Path(temporary) / R16_FILE.name
        staged_meta = Path(temporary) / META_FILE.name
        staged_binary.write_bytes(raw)
        staged_meta.write_text(json.dumps(meta, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        if sources_hash() != source_digest:
            raise RuntimeError("World maps changed during heightfield generation. Run the tool again.")
        staged_binary.replace(R16_FILE)
        staged_meta.replace(META_FILE)
    write_previews(f, regions)

    print(f"world {width} x {depth} m, height {stats['min_m']} .. {stats['max_m']} m")
    print(f"{len(shapes['HeightArea'])} height areas, {len(shapes['Ramp'])} ramps, "
          f"{len(rivers)} river chains, {len(waters)} water bodies")
    print(f"wrote {R16_FILE}, {META_FILE}, {PREVIEW_DIR}/")
    return 0


if __name__ == "__main__":
    sys.exit(main())
