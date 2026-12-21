#!/usr/bin/env python3
"""Pack generated dialogue portraits into 256x256 runtime PNGs.

Raw sources (docs/prompts/09_portraits.md, generated under D18): content-src/art/portraits/raw/<raw_name>.png
Output folder: the path of catalog entry 'ui_dialogue_portraits' (npcs.portrait_asset_id), one file per
NPC named 'portrait_<npcs.id>.png' plus variants 'portrait_<npcs.id>_<dialogue_lines.portrait_mood>.png'
that the game picks by the line's mood. 'portrait_master_kaue_revealed' is deliberately NOT a mood name:
Kauê also speaks with mood 'dark' in M6, before the M8 reveal.

The bust is cropped to its opaque area, scaled to fit 256x256 (premultiplied LANCZOS, binary alpha),
centred horizontally and anchored to the bottom edge so the shoulders are cut by the frame.

Usage:
    python3 tools/pack_portraits.py
"""

from __future__ import annotations

import json
import sys
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
from pack_protagonist_sheets import clean_background_alpha  # noqa: E402
from pack_ui_art import resize_crisp  # noqa: E402

SIZE = 256
RAW_DIR = Path("content-src/art/portraits/raw")
CATALOG = Path("docs/GDD_ASSETS.json")

# raw file (prompt name in 09_portraits.md) -> runtime file
PORTRAITS = {
    "portrait_master_kaue_calm": "portrait_master_kaue",
    "portrait_shaman_jaguara": "portrait_shaman_jaguara",
    "portrait_guardian_araca": "portrait_guardian_araca",
    "portrait_elder_itajuba": "portrait_elder_itajuba",
    "portrait_shaman_iaracaba": "portrait_shaman_iaracaba",
    "portrait_guardian_moacir": "portrait_guardian_moacir",
    "portrait_merchant_tupiara": "portrait_merchant_tupiara",
    "portrait_merchant_tupiara_scared": "portrait_merchant_tupiara_fear",
    "portrait_yara_memory": "portrait_mother_yara",
    # Spoiler variants (human-approved 25/11/2026; never in public material before launch).
    "portrait_master_kaue_revealed": "portrait_master_kaue_revealed",
    "portrait_mother_yara_echo": "portrait_mother_yara_echo",
}


def defringe(im: Image.Image) -> Image.Image:
    """Recolour silhouette-edge pixels drawn in near-pure dark red (a generator outline artifact) with the mean
    colour of their opaque interior neighbours, so no red rim survives the downscale."""
    w, h = im.size
    px = im.load()

    def is_edge(x: int, y: int) -> bool:
        return any(not (0 <= nx < w and 0 <= ny < h) or px[nx, ny][3] == 0
                   for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1)))

    fixes = []
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a and r > 35 and g < 25 and b < 25 and is_edge(x, y):
                ring = [px[nx, ny] for nx in range(x - 2, x + 3) for ny in range(y - 2, y + 3)
                        if 0 <= nx < w and 0 <= ny < h and px[nx, ny][3] and not is_edge(nx, ny)]
                if ring:
                    fixes.append((x, y, tuple(sum(c[i] for c in ring) // len(ring) for i in range(3))))
    for x, y, (r, g, b) in fixes:
        px[x, y] = (r, g, b, 255)
    return im


def pack(raw_name: str, out_dir: Path) -> Path:
    im = defringe(clean_background_alpha(Image.open(RAW_DIR / f"{raw_name}.png")))
    bust = im.crop(im.getbbox())
    s = SIZE / max(bust.width, bust.height)
    bust = resize_crisp(bust, round(bust.width * s), round(bust.height * s))
    canvas = Image.new("RGBA", (SIZE, SIZE), (0, 0, 0, 0))
    canvas.paste(bust, ((SIZE - bust.width) // 2, SIZE - bust.height), bust)
    out = out_dir / f"{PORTRAITS[raw_name]}.png"
    canvas.save(out)
    return out


def main() -> int:
    catalog = {a["id"]: a["path"] for a in json.loads(CATALOG.read_text(encoding="utf-8"))["assets"]}
    out_dir = Path(catalog["ui_dialogue_portraits"])
    out_dir.mkdir(parents=True, exist_ok=True)
    for raw_name in PORTRAITS:
        if (RAW_DIR / f"{raw_name}.png").is_file():
            print("SAVED", pack(raw_name, out_dir))
        else:
            print("MISSING raw", raw_name)
    return 0


if __name__ == "__main__":
    sys.exit(main())
