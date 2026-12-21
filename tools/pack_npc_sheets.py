#!/usr/bin/env python3
"""Pack raw named-NPC animation PNGs into game-ready 128x128 spritesheets + SpriteSheetLoader JSON.

Raw sources (docs/prompts/02_npcs.md, generated under D18):
    content-src/art/npcs/<npc_id>/raw/{idle,talk[,walk]}.png   3 rows (S, E, N) x 4 frames each

Outputs (paths from docs/GDD_ASSETS.json, resolved by catalog id like npcs.sprite_asset_id):
    char_master_kaue   -> Content/Sprites/Characters/master_kaue_sheet.png (+ .json)
    char_village_npcs  -> Content/Sprites/Characters/VillageNpcs/<npc_id>_sheet.png (+ .json)

Sheet rows are grouped by animation in this order: S, E, N; 4 frames per row; "directions": 4
(west is mirrored from east by DirectionResolver). Only NPCs with a raw animation use it.

Scale: the generator fills the canvas, so raw size says nothing about a character's height.
Each animation is scaled so the median silhouette height of its 12 frames equals
height_m * 64 px/m (D18) * silhouette_ratio. The silhouette ratio is 1.0 when the head is the
top of the silhouette (staffs and spears end below it) and > 1 when a prop rises above the
head (Tupiara's basket), measured on the approved reference sheet.

Usage:
    python3 tools/pack_npc_sheets.py
"""

from __future__ import annotations

import json
import statistics
import sys
from dataclasses import dataclass
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from pack_protagonist_sheets import (  # noqa: E402
    CELL,
    GROUND_Y,
    MAX_CONTENT,
    clean_background_alpha,
    extract_grid_poses,
    resize_clean_rgba,
)

PX_PER_METER = 64  # D18 (docs/prompts/00_style_guide.md §3)
DIRECTIONS = ("s", "e", "n")
FRAMES = 4
ANIMATIONS = (("idle", 6.0), ("talk", 8.0))
COLLECTOR_ANIMATIONS = (*ANIMATIONS, ("walk", 8.0), ("hurt", 8.0), ("death", 6.0))
RAW_ROOT = Path("content-src/art/npcs")
CATALOG = Path("docs/GDD_ASSETS.json")


@dataclass(frozen=True)
class Npc:
    id: str
    catalog_id: str
    height_m: float          # Kauê from 02_npcs.md; others within the 1.6–1.8 m range of the style guide
    silhouette_ratio: float  # silhouette top / head top, measured on the reference sheet
    animations: tuple[tuple[str, float], ...] = ANIMATIONS


NPCS = [
    Npc("master_kaue",      "char_master_kaue",  1.85, 1.00),
    Npc("shaman_jaguara",   "char_village_npcs", 1.78, 1.00),
    Npc("guardian_araca",   "char_village_npcs", 1.62, 1.00),
    Npc("elder_itajuba",    "char_village_npcs", 1.60, 1.00),
    Npc("shaman_iaracaba",  "char_village_npcs", 1.74, 1.00),
    Npc("guardian_moacir",  "char_village_npcs", 1.72, 1.00),
    Npc("merchant_tupiara", "char_village_npcs", 1.66, 1.13),
    # M3 rescue ally; keep the existing escort placeholder scale (GameplayScene: 1.68 m).
    Npc("thorn_collector",  "char_village_npcs", 1.68, 1.00, COLLECTOR_ANIMATIONS),
]


def output_path(npc: Npc, catalog: dict[str, str]) -> Path:
    path = Path(catalog[npc.catalog_id])
    if path.suffix:  # single-file entry
        return path
    return path / f"{npc.id}_sheet.png"  # folder entry: one sheet per NPC


def pack_npc(npc: Npc, catalog: dict[str, str]) -> None:
    sheet = Image.new("RGBA", (CELL * FRAMES, CELL * len(DIRECTIONS) * len(npc.animations)), (0, 0, 0, 0))
    animations = []
    target_px = npc.height_m * PX_PER_METER * npc.silhouette_ratio

    for a_idx, (anim, fps) in enumerate(npc.animations):
        raw_path = RAW_ROOT / npc.id / "raw" / f"{anim}.png"
        im = clean_background_alpha(Image.open(raw_path))
        grid = extract_grid_poses(im, expected_rows=len(DIRECTIONS), expected_cols=FRAMES, name=f"{npc.id}/{anim}")

        med_h = statistics.median(p.height for row in grid for p in row)
        scale = target_px / med_h
        max_h = max(p.height for row in grid for p in row)
        max_w = max(p.width for row in grid for p in row)
        capped = min(scale, MAX_CONTENT / max_h, MAX_CONTENT / max_w)

        heights = []
        for d_idx, direction in enumerate(DIRECTIONS):
            row = a_idx * len(DIRECTIONS) + d_idx
            for col in range(FRAMES):
                pose = resize_clean_rgba(grid[d_idx][col], capped)
                heights.append(pose.height)
                x = col * CELL + (CELL - pose.width) // 2
                y = max(row * CELL + 2, row * CELL + GROUND_Y - pose.height)
                sheet.paste(pose, (x, y), pose)
            animations.append({
                "name": f"{anim}_{direction}",
                "row": row,
                "frames": FRAMES,
                "fps": fps,
                "loop": anim != "death",
                "flip_x": False,
                "events": [],
            })

        note = f" (capped from {scale:.3f})" if capped < scale - 1e-6 else ""
        print(f"  [{npc.id}] {anim}: raw={im.size} median_h={med_h:.0f} target={target_px:.0f}px "
              f"scale={capped:.3f}{note} final_h=({min(heights)}..{max(heights)})")

    out_png = output_path(npc, catalog)
    out_png.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_png)
    meta = {
        "cell_width": CELL,
        "cell_height": CELL,
        "world_height_m": npc.height_m,
        "directions": 4,
        "view_pitch_deg": 40,
        "animations": animations,
    }
    out_png.with_suffix(".json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {out_png} ({sheet.width}x{sheet.height}) + {out_png.with_suffix('.json').name}")


def main() -> int:
    catalog = {a["id"]: a["path"] for a in json.loads(CATALOG.read_text(encoding="utf-8"))["assets"]}
    only = set(sys.argv[1:])
    for npc in NPCS:
        if not only or npc.id in only:
            pack_npc(npc, catalog)
    return 0


if __name__ == "__main__":
    sys.exit(main())
