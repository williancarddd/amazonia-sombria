#!/usr/bin/env python3
"""Packs single-direction boss animation strips into 256x256 spritesheets + SpriteSheetLoader JSON (D18, §9.5.7).

Raw sources: content-src/art/bosses/<boss_id>/raw/<strip>.png, one row of frames each, front view
(docs/prompts/04_bosses.md). Output: the catalog path of the boss. Strips are cut at the emptiest column near each
frame boundary (a mist figure has loose pieces, so connected components would tear it apart). Each strip gets one
scale, so the standing figure of its reference frame reaches the target height, and one baseline, so the hovering
motion inside the strip is kept.

Usage:
    python3 tools/pack_boss_sheets.py [boss_id ...]   # 'anhanga' packs all four of its sheets
"""

from __future__ import annotations

import json
import sys
from dataclasses import dataclass
from pathlib import Path

from PIL import Image

RAW_ROOT = Path("content-src/art/bosses")
CELL = 256
MARGIN = 3


@dataclass(frozen=True)
class Strip:
    raw: str                 # file name without extension
    clip: str                # animation the game plays
    frames: int
    fps: float
    loop: bool
    impact_frame: int | None = None
    ref_col: int = 0         # frame whose figure sets the strip's scale
    cuts: tuple[float, ...] = ()  # frame boundaries as shares of the width, when the frames are not evenly spaced
    grid: tuple[int, int] | None = None  # (rows, columns) when the raw image lays the frames out in a grid, not one row
    extra: tuple[tuple[str, int, float, bool], ...] = ()  # more clips (name, frames, fps, loop) played from the same row
    figure_px_override: int | None = None  # this strip's standing figure height, instead of the sheet's
    keep: int | None = None  # keep this many frames, evenly spread over the raw ones (a sheet may not pass 4096 px a side)
    row: int | None = None   # explicit sheet row when packing multiple clips side by side
    col: int = 0             # starting column on that row


@dataclass(frozen=True)
class Boss:
    output: Path
    world_height_m: float
    figure_px: int           # height of the standing figure (64 px per meter)
    strips: tuple[Strip, ...]
    cell: int = CELL
    raw_root: Path | None = None  # folder holding <folder>/raw; default content-src/art/bosses
    folder: str | None = None     # raw sub-folder; default the part of the key before ':'
    directions: int = 1           # 1 (front only), 4 (s/e/n + west mirror), or 8
    pixels_per_m: float | None = None  # optional density override when cell != world_height_m * 64


BOSSES = {
    "voice_echo": Boss(Path("Content/Sprites/Bosses/voice_echo_sheet.png"), 3.5, 224, (
        Strip("idle", "idle", 6, 6, True),
        Strip("move", "patrol", 6, 8, True),
        Strip("summon_illusion", "alert", 6, 8, False),
        # The mist bursts on the fourth frame: the hit lands there (I-18).
        Strip("attack_scream", "attack", 6, 12, False, impact_frame=3),
        Strip("hurt", "hurt", 2, 8, False, ref_col=1),
        Strip("death", "death", 8, 8, False, cuts=(0.162, 0.301, 0.432, 0.552, 0.670, 0.781, 0.897)),
    )),
    # Anhanga-Vazio (final boss, phase 2): pixel art generated under D18 (V106). 512 px cells = 64 px/m for an 8 m figure,
    # one direction. Every sheet stays within 4096 px a side, so the forms of fear live in their own sheet.
    # Raw frames are laid out in a grid (rows x columns) because a long row of 512 px frames does not fit the generator.
    "anhanga:2a": Boss(Path("Content/Sprites/Bosses/void_anhanga_2a_sheet.png"), 8.0, 496, (
        Strip("idle_mass", "idle", 6, 6, True, grid=(2, 3),
              extra=(("patrol", 6, 6, True), ("alert", 6, 6, False), ("hurt", 2, 8, False))),
        Strip("morph_a", "jaguar_shadow_morph", 8, 10, False, grid=(2, 4), ref_col=7),
        Strip("morph_b", "faceless_mother_morph", 8, 10, False, grid=(2, 4), ref_col=7),
        Strip("morph_c", "cloaked_man_morph", 8, 10, False, grid=(2, 4), ref_col=7),
        Strip("form_break", "form_break", 6, 8, False, grid=(2, 3), extra=(("death", 6, 8, False),)),
    ), cell=512),
    # 4-direction fear forms (S, E, N; West mirrors E via DirectionResolver). 384 px cells at 48 px/m = 8.0 m world
    # height; idle (4f, col 0) + attack (6f, col 4) share each direction's row -> 10x9 grid = 3840x3456 (<= 4096).
    "anhanga:forms": Boss(Path("Content/Sprites/Bosses/void_anhanga_2a_forms_sheet.png"), 8.0, 372, (
        Strip("idle_a", "jaguar_shadow_idle_s", 4, 6, True, grid=(1, 4),
              extra=(("jaguar_shadow_patrol_s", 4, 6, True),), row=0, col=0),
        Strip("attack_a", "jaguar_shadow_attack_s", 6, 10, False, impact_frame=3, grid=(2, 3), row=0, col=4),
        Strip("idle_a_e", "jaguar_shadow_idle_e", 4, 6, True, grid=(1, 4),
              extra=(("jaguar_shadow_patrol_e", 4, 6, True),), figure_px_override=264, row=1, col=0),
        Strip("attack_a_e", "jaguar_shadow_attack_e", 6, 10, False, impact_frame=3, grid=(2, 3), row=1, col=4),
        Strip("idle_a_n", "jaguar_shadow_idle_n", 4, 6, True, grid=(1, 4),
              extra=(("jaguar_shadow_patrol_n", 4, 6, True),), row=2, col=0),
        Strip("attack_a_n", "jaguar_shadow_attack_n", 6, 10, False, impact_frame=3, grid=(2, 3), row=2, col=4),

        Strip("idle_b_s", "faceless_mother_idle_s", 4, 6, True, grid=(1, 4),
              extra=(("faceless_mother_patrol_s", 4, 6, True),), row=3, col=0),
        Strip("attack_b", "faceless_mother_attack_s", 6, 10, False, impact_frame=3, grid=(2, 3), row=3, col=4),
        Strip("idle_b", "faceless_mother_idle_e", 4, 6, True, grid=(1, 4),
              extra=(("faceless_mother_patrol_e", 4, 6, True),), row=4, col=0),
        Strip("attack_b_e", "faceless_mother_attack_e", 6, 10, False, impact_frame=3, grid=(2, 3), row=4, col=4),
        Strip("idle_b_n", "faceless_mother_idle_n", 4, 6, True, grid=(1, 4),
              extra=(("faceless_mother_patrol_n", 4, 6, True),), row=5, col=0),
        Strip("attack_b_n", "faceless_mother_attack_n", 6, 10, False, impact_frame=3, grid=(2, 3), row=5, col=4),

        Strip("idle_c", "cloaked_man_idle_s", 4, 6, True, grid=(1, 4),
              extra=(("cloaked_man_patrol_s", 4, 6, True),), row=6, col=0),
        Strip("attack_c", "cloaked_man_attack_s", 6, 10, False, impact_frame=3, grid=(2, 3), row=6, col=4),
        Strip("idle_c_e", "cloaked_man_idle_e", 4, 6, True, grid=(1, 4),
              extra=(("cloaked_man_patrol_e", 4, 6, True),), row=7, col=0),
        Strip("attack_c_e", "cloaked_man_attack_e", 6, 10, False, impact_frame=3, grid=(2, 3), row=7, col=4),
        Strip("idle_c_n", "cloaked_man_idle_n", 4, 6, True, grid=(1, 4),
              extra=(("cloaked_man_patrol_n", 4, 6, True),), row=8, col=0),
        Strip("attack_c_n", "cloaked_man_attack_n", 6, 10, False, impact_frame=3, grid=(2, 3), row=8, col=4),
    ), cell=384, directions=4, pixels_per_m=48.0),
    "anhanga:transition": Boss(Path("Content/Sprites/Bosses/void_anhanga_transition_sheet.png"), 8.0, 496, (
        Strip("transition", "transition", 8, 10, False, grid=(2, 4), ref_col=0),
    ), cell=512),
    "anhanga:2b": Boss(Path("Content/Sprites/Bosses/void_anhanga_2b_sheet.png"), 8.0, 496, (
        Strip("idle_core", "idle", 8, 8, True, grid=(2, 4),
              extra=(("patrol", 8, 8, True),)),
        Strip("attack_beam_charge", "alert", 6, 8, False, grid=(2, 3), extra=(("attack_beam_charge", 6, 8, False),)),
        Strip("attack_orbs", "attack", 6, 10, False, impact_frame=3, grid=(2, 3)),
        Strip("hurt_core", "hurt", 2, 8, False, grid=(1, 2)),
        Strip("implode", "death", 10, 8, False, grid=(2, 5), keep=8),
    ), cell=512),
}


# Fauna (docs/prompts/05_fauna.md, V110): healthy animals packed with the same single-direction cutter. A flyer seen from
# above is as wide as the wingspan, so figure_px is set high and the cell width decides the scale of each strip (the
# wingspan fills the cell). Perched animals scale by their reference frame instead.
FAUNA_ROOT = Path("content-src/art/fauna")
FAUNA_OUT = Path("Content/Sprites/Fauna")
FLYER = 9999
BOSSES.update({
    "fauna:harpy_eagle": Boss(FAUNA_OUT / "fauna_harpy_eagle_sheet.png", 2.0, FLYER, (
        Strip("glide", "glide", 4, 6, True),
        Strip("flap", "flap", 6, 10, True, grid=(2, 3)),
    ), cell=128, raw_root=FAUNA_ROOT, folder="harpy_eagle"),
    "fauna:king_vulture": Boss(FAUNA_OUT / "fauna_king_vulture_sheet.png", 1.9, FLYER, (
        Strip("circle", "circle", 4, 6, True),
        Strip("perched_feed", "perched_feed", 4, 4, True, figure_px_override=84),
        Strip("takeoff", "takeoff", 6, 8, False, grid=(2, 3), ref_col=2, figure_px_override=84),
    ), cell=128, raw_root=FAUNA_ROOT, folder="king_vulture"),
    # The branch is part of every frame, so every strip scales its perched reference frame to the same 46 px.
    "fauna:barn_owl": Boss(FAUNA_OUT / "fauna_barn_owl_sheet.png", 0.72, 46, (
        Strip("idle", "idle", 4, 4, True),
        Strip("head_turn", "head_turn", 4, 3, False),
        Strip("fly_away", "fly_away", 6, 8, False, grid=(2, 3)),
    ), cell=128, raw_root=FAUNA_ROOT, folder="barn_owl"),
})


def clear_background(im: Image.Image) -> Image.Image:
    """Binary alpha. An opaque canvas (plain white) is keyed everywhere, gaps inside the mist included: the figure's
    palest grey-blue is far from the canvas white."""
    rgba = im.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()
    # An opaque canvas, or a plain bright one the generator left semi-transparent (alpha around 150), is keyed out.
    corner = px[0, 0]
    if corner[3] >= 220 or (corner[3] >= 40 and sum(corner[:3]) >= 690):
        bg = corner[:3]
        for y in range(h):
            for x in range(w):
                r, g, b, _ = px[x, y]
                if abs(r - bg[0]) + abs(g - bg[1]) + abs(b - bg[2]) < 45:
                    px[x, y] = (0, 0, 0, 0)
                elif px[x, y][3] < 255:
                    # Bright, still-translucent pixels are the canvas bleeding into the edge (a pale halo); the rest of
                    # the translucent pixels are figure art the canvas left semi-transparent.
                    bleed = px[x, y][3] < 235 and r + g + b >= 640
                    px[x, y] = (0, 0, 0, 0) if bleed else (r, g, b, 255)
    rgba.putalpha(rgba.getchannel("A").point(lambda a: 255 if a >= 128 else 0))
    return rgba


def cut_frames(im: Image.Image, frames: int, shares: tuple[float, ...] = ()) -> list[tuple[Image.Image, int]]:
    """(figure cropped to its pixels, bottom row in the strip) for each frame."""
    w, h = im.size
    alpha = im.getchannel("A").load()
    filled = [sum(1 for y in range(h) if alpha[x, y]) for x in range(w)]
    cuts = [0]
    for k in range(1, frames):
        share = shares[k - 1] if shares else k / frames
        centre, reach = round(share * w), w // (frames * (14 if shares else 4))
        cuts.append(min(range(centre - reach, centre + reach), key=lambda x: (filled[x], abs(x - centre))))
    cuts.append(w)
    result = []
    for left, right in zip(cuts, cuts[1:]):
        part = im.crop((left, 0, right, h))
        box = part.getbbox()
        if box is None:
            raise ValueError("empty frame in strip")
        result.append((part.crop(box), box[3]))
    return result


def cut_grid(im: Image.Image, rows: int, columns: int, frames: int) -> list[tuple[Image.Image, int]]:
    """Frames of a raw image laid out in a grid (read left to right, then top to bottom), cut at the emptiest rows
    and columns near the even boundaries so loose pieces of a mist figure are not torn off."""
    w, h = im.size
    alpha = im.getchannel("A").load()

    def emptiest(count_at, size: int, parts: int, lo: int, hi: int) -> list[int]:
        found = [lo]
        for k in range(1, parts):
            centre = lo + round(k * (hi - lo) / parts)
            reach = (hi - lo) // (parts * 4)
            found.append(min(range(centre - reach, centre + reach), key=lambda v: (count_at(v), abs(v - centre))))
        found.append(hi)
        return found

    row_cuts = emptiest(lambda y: sum(1 for x in range(w) if alpha[x, y]), h, rows, 0, h)
    result: list[tuple[Image.Image, int]] = []
    for top, bottom in zip(row_cuts, row_cuts[1:]):
        band = im.crop((0, top, w, bottom))
        band_alpha = band.getchannel("A").load()
        bw, bh = band.size
        col_cuts = emptiest(lambda x: sum(1 for y in range(bh) if band_alpha[x, y]), bw, columns, 0, bw)
        for left, right in zip(col_cuts, col_cuts[1:]):
            part = band.crop((left, 0, right, bh))
            box = part.getbbox()
            if box is None:
                raise ValueError("empty frame in grid")
            result.append((part.crop(box), box[3]))
    if len(result) != frames:
        raise ValueError(f"grid {rows}x{columns} gave {len(result)} frames, expected {frames}")
    return result


def resize(pose: Image.Image, scale: float) -> Image.Image:
    size = (max(1, round(pose.width * scale)), max(1, round(pose.height * scale)))
    small = pose.convert("RGBa").resize(size, Image.Resampling.LANCZOS).convert("RGBA")
    small.putalpha(small.getchannel("A").point(lambda a: 255 if a >= 128 else 0))
    return small


def pack(boss_id: str, boss: Boss) -> None:
    cell = boss.cell
    rows = max((s.row if s.row is not None else i) for i, s in enumerate(boss.strips)) + 1
    columns = max(s.col + (s.keep or s.frames) for s in boss.strips)
    sheet = Image.new("RGBA", (cell * columns, cell * rows), (0, 0, 0, 0))
    animations = []
    for idx, strip in enumerate(boss.strips):
        row = strip.row if strip.row is not None else idx
        folder = boss.folder or boss_id.split(":")[0]
        raw = clear_background(Image.open((boss.raw_root or RAW_ROOT) / folder / "raw" / f"{strip.raw}.png"))
        frames = (cut_grid(raw, strip.grid[0], strip.grid[1], strip.frames) if strip.grid
                  else cut_frames(raw, strip.frames, strip.cuts))
        if strip.keep is not None:
            frames = [frames[round(k * (len(frames) - 1) / (strip.keep - 1))] for k in range(strip.keep)]
        reference, baseline = frames[strip.ref_col]
        scale = (strip.figure_px_override or boss.figure_px) / reference.height
        # No frame may outgrow its cell (the scream throws the mist wide).
        scale = min([scale] + [(cell - 2 * MARGIN) / max(f.width, f.height) for f, _ in frames])
        for offset, (figure, bottom) in enumerate(frames):
            pose = resize(figure, scale)
            x = (strip.col + offset) * cell + (cell - pose.width) // 2
            y = row * cell + cell - MARGIN - pose.height - max(0, round((baseline - bottom) * scale))
            sheet.alpha_composite(pose, (x, max(row * cell, y)))
        entry: dict = {
            "name": strip.clip, "row": row, "frames": strip.keep or strip.frames, "fps": strip.fps, "loop": strip.loop,
            "flip_x": False,
            "events": [{"frame": strip.impact_frame, "name": "impact"}] if strip.impact_frame is not None else [],
        }
        if strip.col:
            entry["col"] = strip.col
        animations.append(entry)
        for name, count, fps, loop in strip.extra:
            extra_entry: dict = {"name": name, "row": row, "frames": count, "fps": fps, "loop": loop, "flip_x": False,
                                 "events": []}
            if strip.col:
                extra_entry["col"] = strip.col
            animations.append(extra_entry)
        print(f"  [{boss_id}] {strip.raw:16s} scale {scale:.3f}")

    boss.output.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(boss.output)
    meta: dict = {"cell_width": cell, "cell_height": cell, "world_height_m": boss.world_height_m,
                  "directions": boss.directions, "view_pitch_deg": 40, "animations": animations}
    if boss.pixels_per_m is not None:
        meta["pixels_per_m"] = boss.pixels_per_m
    boss.output.with_suffix(".json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {boss.output} ({sheet.width}x{sheet.height})")


def main() -> int:
    wanted = sys.argv[1:]
    for boss_id in [k for k in BOSSES if not wanted or any(k == a or k.startswith(a + ":") for a in wanted)]:
        pack(boss_id, BOSSES[boss_id])
    return 0


if __name__ == "__main__":
    sys.exit(main())
