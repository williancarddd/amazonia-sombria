#!/usr/bin/env python3
"""Pack frames rendered from a 3D enemy (tools/make_deep_bark_3d.py --render-clips) into one spritesheet + JSON.

Input: <raw>/<clip>_<dir>_<i>.png (square renders, straight alpha) and <raw>/manifest.json (pixels_per_m, feet pixel,
clip timing). Output: Content/Sprites/Enemies/<enemy_id>_sheet.{png,json} with "pixels_per_m" (V85: 3D sprites at
128 px/m keep their world size through SpriteSheet.SheetPixelsPerMeter).

- The cell is the union of every frame's opaque pixels, widened to keep the feet on the cell's horizontal centre
  (the billboard anchor is 0.5, 1.0) and rounded up to a multiple of 4. As for the protagonist
  (tools/pack_protagonist_layers.py), the cell bottom is the ground: the lowest pixel of idle_s_0 (the front of the
  feet) sits GROUND_MARGIN px above it; poses that reach lower are cut there. "ground_offset_px" is rig-origin-to-
  cell-bottom.
- Each clip x direction is a run of frames in one row ("row" + "col"), first-fit into rows of 4096 px; the sheet must
  stay <= 4096 x 4096 (spec §8.22).
- Alpha is cut at 50% (cut-out billboards) and a dark contour of OUTLINE_PX is added, the painted sprites' edge at
  double density.

Usage:
    python3 tools/pack_3d_enemy_sheet.py <raw_dir> <enemy_id>
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageFilter

DIRS = ["s", "se", "e", "ne", "n"]
MAX_ATLAS = 4096
OUTLINE_PX = 2
OUTLINE_RGB = (20, 14, 10)
OUT_DIR = Path("Content/Sprites/Enemies")
GROUND_MARGIN = 2


def binarize(im: Image.Image) -> Image.Image:
    alpha = im.getchannel("A").point(lambda a: 255 if a >= 128 else 0)
    im = im.copy()
    im.putalpha(alpha)
    return im


def outline(im: Image.Image) -> Image.Image:
    alpha = im.getchannel("A")
    grown = alpha.filter(ImageFilter.MaxFilter(OUTLINE_PX * 2 + 1))
    ring = ImageChops.subtract(grown, alpha)
    edge = Image.new("RGBA", im.size, (*OUTLINE_RGB, 0))
    edge.putalpha(ring)
    return Image.alpha_composite(edge, im)


def main() -> int:
    raw, enemy_id = Path(sys.argv[1]), sys.argv[2]
    manifest = json.loads((raw / "manifest.json").read_text())
    feet_x, feet_y = manifest["feet_px"]

    frames: dict[tuple[str, str, int], Image.Image] = {}
    left = top = 10**9
    right = bottom = -1
    for clip, info in manifest["clips"].items():
        for d in DIRS:
            for i in range(info["frames"]):
                im = outline(binarize(Image.open(raw / f"{clip}_{d}_{i}.png").convert("RGBA")))
                frames[(clip, d, i)] = im
                box = im.getbbox()
                if box:
                    left, top = min(left, box[0]), min(top, box[1])
                    right, bottom = max(right, box[2]), max(bottom, box[3])

    half = max(feet_x - left, right - feet_x)
    cell_w = int(-(-(2 * half + 4) // 4) * 4)
    cell_bottom = frames[("idle", "s", 0)].getbbox()[3] + GROUND_MARGIN
    cell_h = int(-(-(cell_bottom - top + 2) // 4) * 4)
    ground_offset = round(cell_h - (feet_y - (cell_bottom - cell_h)))
    crop_x0 = round(feet_x - cell_w / 2)
    crop_y0 = round(cell_bottom - cell_h)

    cols = MAX_ATLAS // cell_w
    rows_used: list[int] = []  # free columns left per row
    placements = []
    for clip, info in manifest["clips"].items():
        for d in DIRS:
            n = info["frames"]
            row = next((r for r, free in enumerate(rows_used) if free >= n), None)
            if row is None:
                rows_used.append(cols)
                row = len(rows_used) - 1
            col = cols - rows_used[row]
            rows_used[row] -= n
            placements.append((clip, d, row, col, info))
    sheet_w, sheet_h = cols * cell_w, len(rows_used) * cell_h
    if sheet_h > MAX_ATLAS:
        raise SystemExit(f"{enemy_id}: sheet {sheet_w}x{sheet_h} exceeds {MAX_ATLAS} px (cell {cell_w}x{cell_h})")
    used_cols = max(cols - free for free in rows_used)
    sheet_w = used_cols * cell_w

    sheet = Image.new("RGBA", (sheet_w, sheet_h), (0, 0, 0, 0))
    animations = []
    for clip, d, row, col, info in placements:
        for i in range(info["frames"]):
            cell = frames[(clip, d, i)].crop((crop_x0, crop_y0, crop_x0 + cell_w, crop_y0 + cell_h))
            sheet.alpha_composite(cell, ((col + i) * cell_w, row * cell_h))
        animations.append({
            "name": f"{clip}_{d}",
            "row": row,
            "col": col,
            "frames": info["frames"],
            "fps": info["fps"],
            "loop": info["loop"],
            "flip_x": False,
            "events": [{"frame": info["impact"], "name": "impact"}] if info["impact"] is not None else [],
        })

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    sheet.save(OUT_DIR / f"{enemy_id}_sheet.png", optimize=True)
    meta = {
        "cell_width": cell_w,
        "cell_height": cell_h,
        "world_height_m": manifest["world_height_m"],
        "directions": 8,
        "view_pitch_deg": manifest["view_pitch_deg"],
        "pixels_per_m": manifest["pixels_per_m"],
        "ground_offset_px": ground_offset,
        "animations": animations,
    }
    (OUT_DIR / f"{enemy_id}_sheet.json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {OUT_DIR / (enemy_id + '_sheet.png')} {sheet_w}x{sheet_h}, cell {cell_w}x{cell_h}, "
          f"{len(rows_used)} rows, ground offset {ground_offset} px")
    return 0


if __name__ == "__main__":
    sys.exit(main())
