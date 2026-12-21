"""Gera um atlas de fonte bitmap (PNG + JSON) para o HUD, sem precisar do Content Pipeline.

Uso:
    python3 -I tools/make_font.py /usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf Content/font_ui.png 26
"""
import json
import sys
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

CHARS = (
    "".join(chr(c) for c in range(32, 127))
    + "áàâãéêíóôõúüçÁÀÂÃÉÊÍÓÔÕÚÜÇ"
    + "←→↑↓·•"
)


def main() -> None:
    ttf, out_png, size = sys.argv[1], Path(sys.argv[2]), int(sys.argv[3])
    font = ImageFont.truetype(ttf, size)
    ascent, descent = font.getmetrics()
    line_h = ascent + descent

    pad, atlas_w = 2, 512
    x = y = pad
    glyphs = {}
    placements = []
    for ch in CHARS:
        left, top, right, bottom = font.getbbox(ch)
        w, h = max(right - left, 1), max(bottom - top, 1)
        if x + w + pad > atlas_w:
            x = pad
            y += line_h + pad
        placements.append((ch, x, y, left, top))
        glyphs[ch] = {
            "x": x, "y": y, "w": w, "h": h,
            "xoff": left, "yoff": top,
            "adv": round(font.getlength(ch)),
        }
        x += w + pad

    atlas_h = 1
    while atlas_h < y + line_h + pad:
        atlas_h *= 2
    img = Image.new("RGBA", (atlas_w, atlas_h), (255, 255, 255, 0))
    draw = ImageDraw.Draw(img)
    for ch, gx, gy, left, top in placements:
        draw.text((gx - left, gy - top), ch, font=font, fill=(255, 255, 255, 255))

    out_png.parent.mkdir(parents=True, exist_ok=True)
    img.save(out_png)
    out_png.with_suffix(".json").write_text(
        json.dumps({"lineHeight": line_h, "ascent": ascent, "glyphs": glyphs}, ensure_ascii=False)
    )
    print(f"{out_png}: {atlas_w}x{atlas_h}, {len(glyphs)} glifos, altura de linha {line_h}")


if __name__ == "__main__":
    main()
