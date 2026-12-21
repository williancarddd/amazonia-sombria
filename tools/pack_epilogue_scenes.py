#!/usr/bin/env python3
"""Crop the generated epilogue illustrations into Content/UI/Epilogue/ (docs/prompts/13_epilogue.md).

Raw sources (1536x1024) live in content-src/art/epilogue/raw/epilogue_<n>_<name>.png. Each is resized to 1536x1024 if
needed, cropped by 80 px top and bottom to 1536x864 (the EpilogueScene spark position uses this crop) and saved opaque.

Usage:
    python3 tools/pack_epilogue_scenes.py
"""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image

RAW_DIR = Path("content-src/art/epilogue/raw")
OUT_DIR = Path("Content/UI/Epilogue")
SIZE = (1536, 1024)
CROP_TOP = 80
CROP_BOTTOM = 80

SCENES = [
    ("epilogue_1_crater.png", "epilogue_1_crater.png"),
    ("epilogue_2_sunrise.png", "epilogue_2_sunrise.png"),
    ("epilogue_3_fissure.png", "epilogue_3_fissure.png"),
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
