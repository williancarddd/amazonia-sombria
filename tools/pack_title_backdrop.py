#!/usr/bin/env python3
"""Post-process the generated title-screen layers into Content/UI/Title/ (docs/prompts/11_title_screen.md §6).

Raw sources (1536x1024, one per layer, generated from the approved key art) live in content-src/art/title/raw/:
    key_art.png, layer_sky.png, layer_canopy_far.png, layer_forest_mid.png, layer_ground.png, layer_foreground.png

For each layer:
    1. resize to the key art size if the generator returned another size;
    2. clean the background: real alpha is kept (faint noise dropped); a flat #FF00FF background is chroma-keyed;
       the sky layer is forced opaque;
    3. crop the 80 px top and bottom bands -> 1536x864 (title_backdrop.json coordinates use this crop);
    4. report opaque coverage and how closely the layer's opaque pixels match the key art (alignment check);
    5. save as Content/UI/Title/title_<layer>.png.
Finally a stacked preview is written next to the raw files (stack_preview.png) for a visual diff with the key art.

Usage:
    python3 tools/pack_title_backdrop.py
"""

from __future__ import annotations

import sys
from pathlib import Path

from PIL import Image, ImageChops, ImageStat

RAW_DIR = Path("content-src/art/title/raw")
OUT_DIR = Path("Content/UI/Title")
CROP_TOP = 80
CROP_BOTTOM = 80
ALPHA_NOISE = 16          # alpha below this is generation noise -> fully transparent
ALPHA_OPAQUE = 240        # alpha at or above this is meant to be opaque -> 255
# Below the horizon the sky turns into dark undergrowth, so any gap between the forest layers and the ground
# (or one opened by parallax) reads as shadow instead of a strip of sky. Rows in raw 1024 px coordinates.
SKY_FLOOR_START = 520
SKY_FLOOR_END = 580
SKY_FLOOR_COLOR = (8, 16, 13, 255)
MAGENTA_TOLERANCE = 60    # sum of channel distances to #FF00FF treated as background

# (raw file, output file, opaque layer?)
LAYERS = [
    ("layer_sky.png", "title_sky.png", True),
    ("layer_canopy_far.png", "title_canopy_far.png", False),
    ("layer_forest_mid.png", "title_forest_mid.png", False),
    ("layer_ground.png", "title_ground.png", False),
    ("layer_foreground.png", "title_foreground.png", False),
]


def has_magenta_background(im: Image.Image) -> bool:
    rgb = im.convert("RGB")
    w, h = rgb.size
    corners = [rgb.getpixel((0, 0)), rgb.getpixel((w - 1, 0)), rgb.getpixel((0, h - 1)), rgb.getpixel((w - 1, h - 1))]
    return sum(1 for r, g, b in corners if abs(r - 255) + g + abs(b - 255) < MAGENTA_TOLERANCE) >= 2


def clean_alpha(im: Image.Image, opaque: bool) -> Image.Image:
    rgba = im.convert("RGBA")
    if opaque:
        rgba.putalpha(255)
        return rgba

    if rgba.getchannel("A").getextrema() == (255, 255) and has_magenta_background(rgba):
        px = rgba.load()
        w, h = rgba.size
        for y in range(h):
            for x in range(w):
                r, g, b, _ = px[x, y]
                if abs(r - 255) + g + abs(b - 255) < MAGENTA_TOLERANCE:
                    px[x, y] = (0, 0, 0, 0)
        return rgba

    # The generator leaves opaque areas at alpha 251-253; snap them to 255 so stacked layers never turn see-through.
    alpha = rgba.getchannel("A").point(lambda a: 0 if a < ALPHA_NOISE else 255 if a >= ALPHA_OPAQUE else a)
    rgba.putalpha(alpha)
    return rgba


def darken_sky_floor(sky: Image.Image) -> Image.Image:
    w, h = sky.size
    ramp = [0 if y < SKY_FLOOR_START else 255 if y >= SKY_FLOOR_END
            else round(255 * (y - SKY_FLOOR_START) / (SKY_FLOOR_END - SKY_FLOOR_START)) for y in range(h)]
    mask = Image.new("L", (1, h))
    mask.putdata(ramp)
    floor = Image.new("RGBA", (w, h), SKY_FLOOR_COLOR)
    return Image.composite(floor, sky, mask.resize((w, h)))


def coverage(im: Image.Image) -> float:
    hist = im.getchannel("A").histogram()
    return 1.0 - hist[0] / (im.width * im.height)


def alignment_error(layer: Image.Image, key: Image.Image) -> float:
    """Mean RGB difference (0-255) between the layer and the key art, over the layer's opaque pixels."""
    mask = layer.getchannel("A").point(lambda a: 255 if a >= 200 else 0)
    if mask.getbbox() is None:
        return float("nan")
    diff = ImageChops.difference(layer.convert("RGB"), key.convert("RGB")).convert("L")
    return ImageStat.Stat(diff, mask).mean[0]


def main() -> int:
    key_path = RAW_DIR / "key_art.png"
    if not key_path.is_file():
        print(f"Missing {key_path}")
        return 1
    key = Image.open(key_path).convert("RGBA")
    box = (0, CROP_TOP, key.width, key.height - CROP_BOTTOM)
    key_crop = key.crop(box)

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    stack = Image.new("RGBA", key_crop.size, (0, 0, 0, 255))
    missing = 0
    for raw_name, out_name, opaque in LAYERS:
        raw_path = RAW_DIR / raw_name
        if not raw_path.is_file():
            print(f"  MISSING {raw_path}")
            missing += 1
            continue

        im = Image.open(raw_path)
        if im.size != key.size:
            print(f"  {raw_name}: resized {im.size} -> {key.size}")
            im = im.convert("RGBA").resize(key.size, Image.Resampling.LANCZOS)
        layer = clean_alpha(im, opaque)
        if opaque:
            layer = darken_sky_floor(layer)
        layer = layer.crop(box)
        layer.save(OUT_DIR / out_name, optimize=True)
        stack.alpha_composite(layer)
        print(f"  {out_name}: coverage {coverage(layer):6.1%}  alignment error {alignment_error(layer, key_crop):5.1f}")

    stack.convert("RGB").save(RAW_DIR / "stack_preview.png")
    key_crop.convert("RGB").save(RAW_DIR / "key_art_cropped.png")
    print(f"Stack vs key art mean difference: {ImageStat.Stat(ImageChops.difference(stack.convert('RGB'), key_crop.convert('RGB')).convert('L')).mean[0]:.1f}")
    return 1 if missing else 0


if __name__ == "__main__":
    sys.exit(main())
