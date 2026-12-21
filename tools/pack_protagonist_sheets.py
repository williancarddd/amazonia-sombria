#!/usr/bin/env python3
"""Shared pose extraction and alpha helpers of the sheet packers (pack_npc_sheets, pack_enemy_sheets,
pack_prop_sheets, pack_portraits, pack_ui_art). Not a command: the protagonist is rendered by
tools/render_protagonist_3d.py and packed by tools/pack_protagonist_layers.py (ADR 0001).

Pose extraction
    Rows are found by horizontal projection. Inside each row band, poses are
    separated by connected components (not by vertical cuts), so a foot or claw
    that horizontally overlaps the neighbouring frame stays with its own pose.
    Detached pieces (weapon tips, claws) join the nearest pose; tiny specks are
    dropped.
"""

from __future__ import annotations

import statistics

from PIL import Image, ImageChops

CELL = 128
GROUND_Y = 126  # Feet baseline inside 128x128 cell (anchor = 0.5, 1.0)
MAX_CONTENT = 124
DIRECTIONS = ("s", "se", "e", "ne", "n")


MIN_SPECK_AREA = 25  # raw px; disconnected specks smaller than this are generation noise
ATTACH_GAP = 24      # raw px; max bbox gap for a detached piece to join a pose


def clean_background_alpha(im: Image.Image) -> Image.Image:
    """Convert raw RGBA/RGB image into clean binary alpha (0 or 255) removing faint edge noise."""
    rgba = im.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()

    corners = [px[0, 0], px[w - 1, 0], px[0, h - 1], px[w - 1, h - 1]]
    # A solid background makes every corner opaque. A subject touching one corner (e.g. a portrait's
    # shoulders cut by the bottom edge) must not switch a transparent image to colour keying.
    max_corner_a = min(c[3] for c in corners)

    # Detect if image actually has an opaque solid corner background (fallback safety)
    if max_corner_a >= 220:
        bg_r, bg_g, bg_b, _ = corners[0]
        for y in range(h):
            for x in range(w):
                r, g, b, a = px[x, y]
                if abs(r - bg_r) + abs(g - bg_g) + abs(b - bg_b) < 35:
                    px[x, y] = (0, 0, 0, 0)
                else:
                    px[x, y] = (r, g, b, 255)
        return rgba

    thresh = max(128, max_corner_a + 48)
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a < thresh:
                px[x, y] = (0, 0, 0, 0)
            else:
                px[x, y] = (r, g, b, 255)
    return rgba


def label_components(mask: bytearray, w: int, h: int) -> list[list[int]]:
    """8-connected components of a flat 0/1 mask; returns lists of flat indices."""
    seen = bytearray(w * h)
    comps: list[list[int]] = []
    for start in range(w * h):
        if not mask[start] or seen[start]:
            continue
        seen[start] = 1
        stack = [start]
        comp: list[int] = []
        while stack:
            i = stack.pop()
            comp.append(i)
            y, x = divmod(i, w)
            for ny in (y - 1, y, y + 1):
                if ny < 0 or ny >= h:
                    continue
                row = ny * w
                for nx in (x - 1, x, x + 1):
                    if 0 <= nx < w:
                        k = row + nx
                        if mask[k] and not seen[k]:
                            seen[k] = 1
                            stack.append(k)
        comps.append(comp)
    return comps


def find_bands(profile: list[int], expected: int, min_span: int = 12, merge_gap: int = 4) -> list[tuple[int, int]]:
    """Find `expected` contiguous non-zero bands in a 1D density profile.

    If two adjacent sprites touch slightly (fewer bands than expected), splits the widest band
    at its minimum-density interior valley until `expected` bands are found.
    If tiny speckles create extra bands (more than expected), merges the closest pair or drops
    tiny dust fragments.
    """
    raw: list[tuple[int, int]] = []
    in_band = False
    start = 0
    for i, count in enumerate(profile):
        if count > 0 and not in_band:
            start = i
            in_band = True
        elif count == 0 and in_band:
            raw.append((start, i))
            in_band = False
    if in_band:
        raw.append((start, len(profile)))

    # Merge tiny gaps inside a single pose (e.g. gap between foot and skirt or weapon tip)
    merged: list[tuple[int, int]] = []
    for s, e in raw:
        if merged and s - merged[-1][1] <= merge_gap:
            merged[-1] = (merged[-1][0], e)
        else:
            merged.append((s, e))

    # Drop tiny noise specks
    bands = [b for b in merged if (b[1] - b[0]) >= min_span]

    # If still too many bands, iteratively merge the pair with the smallest gap
    while len(bands) > expected:
        best_idx = min(range(len(bands) - 1), key=lambda i: bands[i + 1][0] - bands[i][1])
        bands[best_idx] = (bands[best_idx][0], bands[best_idx + 1][1])
        bands.pop(best_idx + 1)

    # If too few bands (e.g. two sprites touched by a couple pixels), split widest band at min-density valley
    while len(bands) < expected:
        widest_idx = max(range(len(bands)), key=lambda i: bands[i][1] - bands[i][0])
        s, e = bands[widest_idx]
        span = e - s
        search_l = s + int(span * 0.25)
        search_r = s + int(span * 0.75)
        split_at = min(range(search_l, search_r), key=lambda k: profile[k])
        bands[widest_idx : widest_idx + 1] = [(s, split_at), (split_at, e)]

    return bands


def _bbox_gap(a: tuple[int, int, int, int], b: tuple[int, int, int, int]) -> int:
    dx = max(0, max(a[0], b[0]) - min(a[2], b[2]))
    dy = max(0, max(a[1], b[1]) - min(a[3], b[3]))
    return max(dx, dy)


def _union(a: tuple[int, int, int, int], b: tuple[int, int, int, int]) -> tuple[int, int, int, int]:
    return (min(a[0], b[0]), min(a[1], b[1]), max(a[2], b[2]), max(a[3], b[3]))


def _split_band_by_columns(band: Image.Image, expected: int) -> list[Image.Image]:
    """Fallback for touching poses: vertical cuts at density valleys."""
    w, h = band.size
    px = band.getchannel("A").load()
    col_prof = [sum(1 for y in range(h) if px[x, y] > 0) for x in range(w)]
    poses = []
    for x0, x1 in find_bands(col_prof, expected, min_span=14, merge_gap=10):
        crop = band.crop((x0, 0, x1, h))
        bbox = crop.getbbox()
        if bbox is None:
            raise RuntimeError(f"Empty pose detected in column band {x0}..{x1}")
        poses.append(crop.crop(bbox))
    return poses


def _segment_band(band: Image.Image, expected: int, where: str) -> list[Image.Image]:
    """Split one row band into `expected` poses using connected components.

    Labelling runs on a 2x-reduced mask (any opaque pixel marks its 2x2 block) to keep the
    pure-Python flood fill fast; every full-resolution pixel inherits its block's label.
    """
    w, h = band.size
    alpha = band.getchannel("A")
    small = alpha.reduce(2)
    sw, sh = small.size
    sdata = small.tobytes()
    mask = bytearray(1 if v else 0 for v in sdata)
    comps = label_components(mask, sw, sh)

    items = []  # (area_blocks, bbox_fullres, blocks)
    for comp in comps:
        xs = [i % sw for i in comp]
        ys = [i // sw for i in comp]
        bbox = (min(xs) * 2, min(ys) * 2, (max(xs) + 1) * 2, (max(ys) + 1) * 2)
        items.append((len(comp) * 4, bbox, comp))
    items.sort(key=lambda t: t[0], reverse=True)

    if len(items) < expected:
        print(f"    WARN {where}: {len(items)} components < {expected} poses; falling back to column cuts")
        return _split_band_by_columns(band, expected)

    top_median = statistics.median(t[0] for t in items[:expected])
    majors = [[t[1], [t]] for t in items if t[0] >= 0.35 * top_median]
    minors = [t for t in items if t[0] < 0.35 * top_median]

    # A pose split into two large parts (e.g. weapon detached from the hand): merge the
    # smallest major into its nearest major until the count matches.
    while len(majors) > expected:
        idx = min(range(len(majors)), key=lambda i: sum(t[0] for t in majors[i][1]))
        victim = majors.pop(idx)
        near = min(range(len(majors)), key=lambda j: _bbox_gap(victim[0], majors[j][0]))
        majors[near][0] = _union(majors[near][0], victim[0])
        majors[near][1].extend(victim[1])

    if len(majors) < expected:
        print(f"    WARN {where}: {len(majors)} poses found < {expected}; falling back to column cuts")
        return _split_band_by_columns(band, expected)

    for area, bbox, comp in minors:
        if area < MIN_SPECK_AREA:
            continue
        near = min(range(len(majors)), key=lambda j: _bbox_gap(bbox, majors[j][0]))
        if _bbox_gap(bbox, majors[near][0]) <= ATTACH_GAP:
            majors[near][1].append((area, bbox, comp))

    majors.sort(key=lambda m: (m[0][0] + m[0][2]) / 2)

    poses = []
    for k, (_, members) in enumerate(majors, start=1):
        sel = bytearray(sw * sh)
        for _, _, comp in members:
            for i in comp:
                sel[i] = 255
        sel_img = Image.frombytes("L", (sw, sh), bytes(sel)).resize((sw * 2, sh * 2), Image.Resampling.NEAREST)
        sel_img = sel_img.crop((0, 0, w, h))
        pose_alpha = ImageChops.multiply(alpha, sel_img)
        pose = band.copy()
        pose.putalpha(pose_alpha)
        bbox = pose.getbbox()
        if bbox is None:
            raise RuntimeError(f"Empty pose {k} in {where}")
        poses.append(pose.crop(bbox))
    return poses


def extract_grid_poses(im: Image.Image, expected_rows: int, expected_cols: int, name: str = "") -> list[list[Image.Image]]:
    """Extract a 2D list [row][col] of tightly-cropped RGBA pose images."""
    w, h = im.size
    alpha = im.getchannel("A")
    px = alpha.load()

    row_prof = [sum(1 for x in range(w) if px[x, y] > 0) for y in range(h)]
    row_bands = find_bands(row_prof, expected_rows, min_span=20, merge_gap=6)

    grid: list[list[Image.Image]] = []
    for r, (y0, y1) in enumerate(row_bands):
        band = im.crop((0, y0, w, y1))
        grid.append(_segment_band(band, expected_cols, f"{name} row {r}"))
    return grid


def resize_clean_rgba(pose: Image.Image, scale: float) -> Image.Image:
    """Resize pose keeping crisp edges and binary alpha (0 or 255) with zero dark/white halos."""
    nw = max(1, round(pose.width * scale))
    nh = max(1, round(pose.height * scale))
    if nw > MAX_CONTENT or nh > MAX_CONTENT:
        fit = min(MAX_CONTENT / pose.width, MAX_CONTENT / pose.height)
        nw = max(1, round(pose.width * fit))
        nh = max(1, round(pose.height * fit))

    # Premultiply before LANCZOS to avoid RGB bleeding from transparent black pixels,
    # then unpremultiply and threshold alpha cleanly.
    src = pose.convert("RGBA")
    sw, sh = src.size
    spx = src.load()
    premul = Image.new("RGBA", (sw, sh))
    ppx = premul.load()
    for y in range(sh):
        for x in range(sw):
            r, g, b, a = spx[x, y]
            if a == 0:
                ppx[x, y] = (0, 0, 0, 0)
            else:
                ppx[x, y] = (r, g, b, 255)

    resized = premul.resize((nw, nh), Image.Resampling.LANCZOS)
    rpx = resized.load()
    for y in range(nh):
        for x in range(nw):
            r, g, b, a = rpx[x, y]
            if a < 128:
                rpx[x, y] = (0, 0, 0, 0)
            else:
                # Unpremultiply RGB to recover original brightness at antialiased edges
                inv = 255.0 / a
                rr = min(255, round(r * inv))
                gg = min(255, round(g * inv))
                bb = min(255, round(b * inv))
                rpx[x, y] = (rr, gg, bb, 255)
    return resized


def cap_scale(scale: float, grid: list[list[Image.Image]]) -> float:
    max_h = max(p.height for row in grid for p in row)
    max_w = max(p.width for row in grid for p in row)
    return min(scale, MAX_CONTENT / max_h, MAX_CONTENT / max_w)
