#!/usr/bin/env python3
"""Crop the generated prologue illustrations into Content/UI/Prologue/ (docs/prompts/12_prologue.md).

Raw sources (1536x1024) live in content-src/art/prologue/raw/scene_<n>_<name>.png. Each is resized to 1536x1024 if
needed, cropped by 80 px top and bottom to 1536x864 (prologue_scenes.json coordinates use this crop) and saved opaque.

Usage:
    python3 tools/pack_prologue_scenes.py
"""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image

RAW_DIR = Path("content-src/art/prologue/raw")
OUT_DIR = Path("Content/UI/Prologue")
SIZE = (1536, 1024)
CROP_TOP = 80
CROP_BOTTOM = 80

SCENES = [
    ("scene_1_house.png", "prologue_1_house.png"),
    ("scene_2_igarape.png", "prologue_2_igarape.png"),
    ("scene_3_trail.png", "prologue_3_trail.png"),
]


def main() -> int:
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    missing = 0
    for raw_name, out_name in SCENES:
        raw = RAW_DIR / raw_name
        if not raw.is_file():
            print(f"  MISSING {raw}")
            missing += 1
            continue
        im = Image.open(raw).convert("RGB")
        if im.size != SIZE:
            print(f"  {raw_name}: resized {im.size} -> {SIZE}")
            im = im.resize(SIZE, Image.Resampling.LANCZOS)
        im.crop((0, CROP_TOP, SIZE[0], SIZE[1] - CROP_BOTTOM)).save(OUT_DIR / out_name, optimize=True)
        print(f"  {out_name}: {SIZE[0]}x{SIZE[1] - CROP_TOP - CROP_BOTTOM}")
    return 1 if missing else 0


if __name__ == "__main__":
    sys.exit(main())
