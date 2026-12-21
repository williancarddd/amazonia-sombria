#!/usr/bin/env python3
"""Pack generated world props, collectibles and Fear Trace clues into SpriteSheetLoader sheets.

Raw sources (docs/prompts/06_world_items_and_clues.md, generated under D18): content-src/art/props/raw/*.png

Each piece gets its own row with a single-frame clip named after the piece id, so the game picks a
piece or state by clip name ("intact"/"cracked"/"broken", "dormant"/"awakened", ...). Sheets are
1-direction billboards drawn at the fixed 40-degree camera (anchored at the cell's bottom centre), except
the Fear Trace ground decals: seen straight from above (90 degrees), centred in the cell and rendered
through GroundDecals. Pixel density is the project's 64 px/m (D18), so each piece is scaled to its world size.

Outputs (paths from docs/GDD_ASSETS.json):
    prop_training_post     -> training_post_sheet.png
    nat_collectible_herbs  -> collectible_herbs_sheet.png
    str_fear_clue_props    -> fear_clue_sheet.png (billboards) + fear_clue_decals_sheet.png (variant "decals",
                              AssetCatalog.ResolveVariantPath)

Usage:
    python3 tools/pack_prop_sheets.py
"""

from __future__ import annotations

import json
import sys
from dataclasses import dataclass
from pathlib import Path

from PIL import Image, ImageDraw

sys.path.insert(0, str(Path(__file__).resolve().parent))
from pack_protagonist_sheets import clean_background_alpha  # noqa: E402
from pack_ui_art import resize_crisp, segment  # noqa: E402

PX_PER_METER = 64
RAW_DIR = Path("content-src/art/props/raw")
CATALOG = Path("docs/GDD_ASSETS.json")
BG_KEY = (255, 0, 255)


@dataclass(frozen=True)
class Piece:
    id: str
    size_m: float      # world size along `axis`
    axis: str = "h"    # "h" = height, "w" = width, "max" = longest side (ground decals)
    parts: int = 1     # consecutive segments recomposed into this piece (objects drawn as separate parts)


@dataclass(frozen=True)
class Sheet:
    raw: str
    rows: list[int]            # pieces per row in the generated image (reading order)
    pieces: list[Piece]
    catalog_id: str
    cell: int
    decal: bool = False        # True: top-down ground decal sheet, written as the "decals" variant


SHEETS = [
    # Height not given in the docs: 1.2 m chosen for a chest-high training post (adjustable).
    Sheet("training_post.png", [3], [Piece("intact", 1.2), Piece("cracked", 1.2), Piece("broken", 1.2)],
          "prop_training_post", 128),
    # "waist-high standing stone" (06_world_items_and_clues.md §3).
    # "Each about 0.4 to 0.6 m tall" (§1).
    Sheet("collectible_herbs.png", [3], [Piece("guarana", 0.5), Piece("dragonblood", 0.6), Piece("timbo", 0.55)],
          "nat_collectible_herbs", 64),
    # Sizes not given in the docs except where noted; estimates from the objects described (adjustable).
    Sheet("fear_clue_billboards.png", [4, 5], [
        Piece("torn_basket", 0.6),
        Piece("broken_amulet", 0.5),
        Piece("torn_shelter", 1.8, "w"),
        Piece("cold_fire_pit", 1.0, "w"),
        Piece("dropped_spear", 1.8, "w"),
        Piece("stuck_weapons", 1.5, parts=3),  # club, blowgun and spear each stand in their own mud patch
        Piece("amulet_cluster", 1.1, "w"),
    ], "str_fear_clue_props", 128),
    Sheet("fear_clue_decals_v2.png", [3, 2], [
        Piece("claw_marks", 1.5, "max"),       # "about 1.5 m long" (§2.2)
        Piece("old_bones", 1.3, "max"),
        Piece("yara_necklace", 0.7, "max"),
        Piece("broken_jar", 0.9, "max"),
        Piece("rooted_body", 1.9, "max"),      # "Decalque 128" (§3)
    ], "str_fear_clue_props", 128, decal=True),
]


def remove_background(im: Image.Image) -> Image.Image:
    """Transparent sources go through the shared alpha cleanup; an opaque (near-white) background is removed by
    flood fill from the borders, so light details inside the objects are kept."""
    rgba = im.convert("RGBA")
    w, h = rgba.size
    if min(rgba.getpixel(p)[3] for p in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1))) < 220:
        return clean_background_alpha(rgba)

    rgb = rgba.convert("RGB")
    seeds = [(0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1), (w // 2, 0), (w // 2, h - 1), (0, h // 2), (w - 1, h // 2)]
    for seed in seeds:
        if rgb.getpixel(seed) != BG_KEY:
            ImageDraw.floodfill(rgb, seed, BG_KEY, thresh=40)
    out = rgba.copy()
    px, rpx = out.load(), rgb.load()
    for y in range(h):
        for x in range(w):
            r, g, b, _ = px[x, y]
            px[x, y] = (0, 0, 0, 0) if rpx[x, y] == BG_KEY else (r, g, b, 255)
    return out


def output_path(sheet: Sheet, catalog: dict[str, str]) -> Path:
    base = Path(catalog[sheet.catalog_id])
    if not sheet.decal:
        return base
    stem = base.stem[: -len("_sheet")] if base.stem.endswith("_sheet") else base.stem
    return base.with_name(f"{stem}_decals_sheet{base.suffix}")


def pack(sheet: Sheet, catalog: dict[str, str]) -> None:
    im = remove_background(Image.open(RAW_DIR / sheet.raw))
    segments = segment(im, sheet.rows, sheet.raw, with_boxes=True)
    pieces = []
    cursor = 0
    for spec in sheet.pieces:
        group = segments[cursor:cursor + spec.parts]
        cursor += spec.parts
        if spec.parts == 1:
            pieces.append(group[0][0])
        else:  # paste the parts at their source positions (keeps their relative layout, nothing else)
            box = (min(b[0] for _, b in group), min(b[1] for _, b in group),
                   max(b[2] for _, b in group), max(b[3] for _, b in group))
            combined = Image.new("RGBA", (box[2] - box[0], box[3] - box[1]), (0, 0, 0, 0))
            for part, (x0, y0, _, _) in group:
                combined.alpha_composite(part, (x0 - box[0], y0 - box[1]))
            pieces.append(combined)
    cell, max_content = sheet.cell, sheet.cell - 4
    out = Image.new("RGBA", (cell, cell * len(pieces)), (0, 0, 0, 0))
    animations = []

    for row, (spec, src) in enumerate(zip(sheet.pieces, pieces)):
        ref = {"h": src.height, "w": src.width, "max": max(src.width, src.height)}[spec.axis]
        s = spec.size_m * PX_PER_METER / ref
        s = min(s, max_content / src.width, max_content / src.height)
        img = resize_crisp(src, round(src.width * s), round(src.height * s))
        x = (cell - img.width) // 2
        y = row * cell + ((cell - img.height) // 2 if sheet.decal else cell - 2 - img.height)
        out.paste(img, (x, y), img)
        animations.append({"name": spec.id, "row": row, "frames": 1, "fps": 1.0, "loop": False, "flip_x": False, "events": []})
        print(f"  [{sheet.raw}] {spec.id:15s} raw={src.size} -> {img.size}")

    path = output_path(sheet, catalog)
    path.parent.mkdir(parents=True, exist_ok=True)
    out.save(path)
    meta = {
        "cell_width": cell,
        "cell_height": cell,
        "world_height_m": max(p.size_m for p in sheet.pieces),
        "directions": 1,
        "view_pitch_deg": 90 if sheet.decal else 40,
        "animations": animations,
    }
    path.with_suffix(".json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {path} ({out.width}x{out.height})")


def main() -> int:
    catalog = {a["id"]: a["path"] for a in json.loads(CATALOG.read_text(encoding="utf-8"))["assets"]}
    for sheet in SHEETS:
        pack(sheet, catalog)
    return 0


if __name__ == "__main__":
    sys.exit(main())
