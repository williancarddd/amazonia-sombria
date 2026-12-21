#!/usr/bin/env python3
"""Pack the raw frames of tools/render_protagonist_3d.py into game spritesheets (paper-doll layers).

Contract: docs/adr/0001-protagonista-paper-doll-3d.md. For every layer it writes two sheets next to each other
in Content/Sprites/Characters/Protagonist/:
    <name>_base.png/.json     128 x 128 cells: idle, run, dodge, hurt, death
    <name>_action.png/.json   192 x 192 cells: attack_<style>..., cast
where <name> is body_<variant> or item_<item_id>.

Processing (identical for every layer, so layers stack pixel-exactly):
  1. stretch the render vertically by 1/cos(pitch) (undoes the camera foreshortening, like the painted sheets);
  2. ONE scale for everything: the body's idle S frame 0 becomes TARGET_PX tall;
  3. ONE ground offset from the cell bottom, chosen so that pose's lowest pixel (forward foot) sits on row 126
     of a 128 cell; the same offset is used in 192 cells, so switching sheets never moves the feet;
  4. binary alpha (AlphaTestEffect) and a 1 px dark outline per layer.
Strips (one clip x one direction) are packed left-to-right, MAX_COLS cells per row; each animation entry
declares its "row" and "col".

Usage:
    python3 tools/pack_protagonist_layers.py --raw /tmp/raw [--calibration-raw /tmp/raw_neutral] \
        [--dest Content/Sprites/Characters/Protagonist]
"""
from __future__ import annotations

import argparse
import json
import math
from pathlib import Path

from PIL import Image, ImageChops, ImageFilter

TARGET_PX = 112          # protagonist 1.75 m at 64 px/m (spec §8.22, D18)
LOWEST_ROW = 126         # forward foot of the calibration pose in a 128 cell (painted sheets' feet baseline)
CELL = {'base': 128, 'action': 192}
MAX_COLS = 12
ALPHA_CUT = 110
OUTLINE = (38, 24, 18, 255)
DIRS = ('s', 'se', 'e', 'ne', 'n')
WORLD_HEIGHT_M = 1.75


def stretched(path: Path) -> Image.Image:
    im = Image.open(path).convert('RGBA')
    return im.resize((im.width, im.width), Image.LANCZOS)


def calibrate(raw: Path, feet_y: float) -> tuple[float, int]:
    """Returns (scale, ground offset in px above the cell bottom) from body/idle_s_0.png."""
    im = stretched(raw / 'body' / 'idle_s_0.png')
    a = im.getchannel('A').point(lambda v: 255 if v >= ALPHA_CUT else 0)
    _, top, _, bottom = a.getbbox()
    k = TARGET_PX / (bottom - top)
    ground_row_128 = LOWEST_ROW - (bottom - feet_y * im.width) * k
    return k, round(128 - ground_row_128)


def to_cell(path: Path, k: float, cell: int, ground_offset: int, feet_y: float) -> Image.Image:
    out = Image.new('RGBA', (cell, cell), (0, 0, 0, 0))
    if path.exists():
        im = stretched(path)
        size = max(1, round(im.width * k))
        im = im.resize((size, size), Image.LANCZOS)
        out.paste(im, (round(cell / 2 - size / 2), round(cell - ground_offset - feet_y * size)))
    r, g, b, a = out.split()
    a = a.point(lambda v: 255 if v >= ALPHA_CUT else 0)
    out = Image.merge('RGBA', (r, g, b, a))
    ring = ImageChops.subtract(a.filter(ImageFilter.MaxFilter(3)), a)
    res = Image.new('RGBA', out.size, (0, 0, 0, 0))
    res.paste(Image.new('RGBA', out.size, OUTLINE), mask=ring)
    res.alpha_composite(out)
    return res


def pack_sheet(raw: Path, manifest: dict, layer: str, sheet: str, k: float, ground_offset: int) -> tuple[Image.Image, list] | None:
    info = manifest['layers'][layer]
    clips = [c for c in info['clips'] if manifest['clips'][c]['sheet'] == sheet]
    if not clips:
        return None
    cell = CELL[sheet]
    strips = [(c, d) for c in clips for d in DIRS]
    placed, row, col = [], 0, 0
    for c, d in strips:
        n = manifest['clips'][c]['frames']
        if col + n > MAX_COLS:
            row, col = row + 1, 0
        placed.append((c, d, row, col, n))
        col += n
    rows = row + 1
    atlas = Image.new('RGBA', (MAX_COLS * cell, rows * cell), (0, 0, 0, 0))
    anims = []
    for c, d, r, c0, n in placed:
        meta = manifest['clips'][c]
        for i in range(n):
            atlas.alpha_composite(to_cell(raw / layer / f'{c}_{d}_{i}.png', k, cell, ground_offset, manifest['feet_y']),
                                  ((c0 + i) * cell, r * cell))
        anims.append({
            'name': f'{c}_{d}', 'row': r, 'col': c0, 'frames': n, 'fps': meta['fps'], 'loop': meta['loop'],
            'flip_x': False, 'events': [{'frame': meta['impact'], 'name': 'impact'}] if meta.get('impact') is not None else [],
        })
    used_w = max(c0 + n for _, _, _, c0, n in placed) * cell
    return atlas.crop((0, 0, used_w, rows * cell)), anims


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument('--raw', required=True, type=Path)
    ap.add_argument('--calibration-raw', type=Path, help='raw dir holding body/idle_s_0.png (defaults to --raw)')
    ap.add_argument('--dest', default='Content/Sprites/Characters/Protagonist', type=Path)
    args = ap.parse_args()

    manifest = json.loads((args.raw / 'manifest.json').read_text())
    k, ground_offset = calibrate(args.calibration_raw or args.raw, manifest['feet_y'])
    print(f'scale {k:.4f}, ground {ground_offset} px above the cell bottom')
    args.dest.mkdir(parents=True, exist_ok=True)

    for layer, info in manifest['layers'].items():
        # Body variants and items rendered in separate runs reuse the neutral body's calibration (--calibration-raw)
        # so every layer lines up pixel-exactly.
        name = f"body_{info['variant']}" if info['kind'] == 'body' else layer
        for sheet in ('base', 'action'):
            packed = pack_sheet(args.raw, manifest, layer, sheet, k, ground_offset)
            if packed is None:
                continue
            atlas, anims = packed
            assert atlas.width <= 4096 and atlas.height <= 4096, f'{name}_{sheet}: atlas over 4096 px'
            meta = {
                'cell_width': CELL[sheet], 'cell_height': CELL[sheet], 'world_height_m': WORLD_HEIGHT_M,
                'directions': 8, 'view_pitch_deg': manifest['pitch_deg'], 'ground_offset_px': ground_offset,
                'layer': info['kind'], 'animations': anims,
            }
            if info['kind'] == 'body':
                meta['variant'] = info['variant']
            else:
                meta['item_id'] = info['item_id']
            if info.get('attack_style'):
                meta['attack_style'] = info['attack_style']
            atlas.save(args.dest / f'{name}_{sheet}.png', optimize=True)
            (args.dest / f'{name}_{sheet}.json').write_text(json.dumps(meta, indent=2) + '\n')
            print(f'{name}_{sheet}: {atlas.width}x{atlas.height}, {len(anims)} strips')


if __name__ == '__main__':
    main()
