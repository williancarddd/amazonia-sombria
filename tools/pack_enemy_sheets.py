#!/usr/bin/env python3
"""Pack raw enemy animation PNGs (5 rows x N cols each) into 128x128 spritesheets + SpriteSheetLoader JSON.

Raw sources: content-src/art/enemies/<enemy_id>/raw/<anim>.png, rows = directions S, SE, E, NE, N (8 directions,
west side mirrored), columns = frames (docs/prompts/03_enemies.md). Output: Content/Sprites/Enemies/<enemy_id>_sheet.*
(the mob_<enemy_id> catalog path).

Pose extraction reuses tools/pack_protagonist_sheets.py (row bands + connected components, binary alpha, crisp
resize). Each animation gets one uniform scale so its reference column reaches a target height, which keeps the
creature the same size across separately generated strips.

Usage:
    python3 tools/pack_enemy_sheets.py            # every enemy listed in ENEMIES
    python3 tools/pack_enemy_sheets.py touched_shade
"""

from __future__ import annotations

import json
import sys
from dataclasses import dataclass
from pathlib import Path

from PIL import Image

sys.path.insert(0, str(Path(__file__).resolve().parent))
import pack_protagonist_sheets as pps  # noqa: E402  (shared pose extraction helpers)

RAW_ROOT = Path("content-src/art/enemies")
OUT_DIR = Path("Content/Sprites/Enemies")


@dataclass(frozen=True)
class EnemyAnim:
    name: str
    frames: int
    fps: float
    loop: bool
    impact_frame: int | None
    ref_col: int            # column used as the height ruler (a stable standing pose)
    target_height: float    # output px of the reference column (64 px/m, D18)
    raw: str | None = None  # raw file name when it differs from the clip name (default: the clip name)


@dataclass(frozen=True)
class EnemySpec:
    world_height_m: float
    anims: list[EnemyAnim]
    output: Path | None = None  # sheet path without extension; default Content/Sprites/Enemies/<id>_sheet
    raw_root: Path | None = None  # folder holding <id>/raw; default content-src/art/enemies


ENEMIES: dict[str, EnemySpec] = {    # Onça-pintada (fauna, V110): a healthy animal, packed with the enemy cutter (5 raw rows, west mirrored). ~0.9 m
    # sitting, ~0.75 m at the shoulder walking.
    "jaguar": EnemySpec(0.9, [
        EnemyAnim("idle", 4, 5, True, None, ref_col=0, target_height=60),
        EnemyAnim("walk", 6, 7, True, None, ref_col=0, target_height=52),
        EnemyAnim("flee", 6, 12, True, None, ref_col=0, target_height=52),
    ], output=Path("Content/Sprites/Fauna/fauna_jaguar_sheet"), raw_root=Path("content-src/art/fauna")),
    # Vulto-Tocado: ~1.85 m hunched villager (00_style_guide §3: ~120 px when upright).
    "touched_shade": EnemySpec(1.85, [
        EnemyAnim("idle", 4, 6, True, None, ref_col=0, target_height=112),
        EnemyAnim("patrol", 6, 8, True, None, ref_col=0, target_height=110),
        EnemyAnim("alert", 3, 8, False, None, ref_col=2, target_height=116),
        EnemyAnim("attack", 6, 12, False, 3, ref_col=5, target_height=110),
        EnemyAnim("hurt", 2, 8, False, None, ref_col=1, target_height=108),
        EnemyAnim("death", 6, 8, False, None, ref_col=0, target_height=110),
    ]),
    # Cuspidor de Timbó: ~1.90 m slender vine-wrapped figure (03_enemies.md §2: ~122 px).
    "timbo_spitter": EnemySpec(1.90, [
        EnemyAnim("idle", 4, 6, True, None, ref_col=0, target_height=116),
        EnemyAnim("patrol", 6, 8, True, None, ref_col=0, target_height=114),
        EnemyAnim("alert", 3, 8, False, None, ref_col=2, target_height=118),
        EnemyAnim("attack", 6, 12, False, 3, ref_col=5, target_height=114),
        EnemyAnim("hurt", 2, 8, False, None, ref_col=0, target_height=112),
        EnemyAnim("death", 6, 8, False, None, ref_col=0, target_height=114),
    ]),
    # Eco-Faminto: ~2.00 m tall floating smoky silhouette (03_enemies.md §5: ~128 px).
    "hungry_echo": EnemySpec(2.00, [
        EnemyAnim("idle", 4, 6, True, None, ref_col=0, target_height=118),
        EnemyAnim("patrol", 6, 8, True, None, ref_col=0, target_height=116),
        EnemyAnim("alert", 3, 8, False, None, ref_col=2, target_height=120),
        EnemyAnim("attack", 6, 12, False, 3, ref_col=5, target_height=118),
        EnemyAnim("hurt", 2, 8, False, None, ref_col=0, target_height=114),
        EnemyAnim("death", 6, 8, False, None, ref_col=0, target_height=116),
    ]),
    # Ancião Kauê revelado (chefe da M8, fase 1): ~1.85 m (04_bosses.md §2: ~118 px). The raw strips keep the prompt
    # names; the clips are the ones the engine plays (walk -> patrol, thorn burst -> alert, stone wave -> attack,
    # kneel_beg -> death). retreat_ash has no engine hook yet (PI-5) and is packed under its own name.
    "master_kaue": EnemySpec(1.85, [
        EnemyAnim("idle", 4, 6, True, None, ref_col=0, target_height=118),
        EnemyAnim("patrol", 6, 8, True, None, ref_col=0, target_height=116, raw="walk"),
        EnemyAnim("alert", 6, 10, False, 3, ref_col=0, target_height=116, raw="attack_thorn_burst"),
        EnemyAnim("attack", 6, 12, False, 3, ref_col=0, target_height=116, raw="attack_stone_wave"),
        EnemyAnim("hurt", 2, 8, False, None, ref_col=0, target_height=114),
        EnemyAnim("death", 6, 8, False, None, ref_col=0, target_height=114, raw="kneel_beg"),
        EnemyAnim("retreat_ash", 6, 8, False, None, ref_col=0, target_height=116),
    ], output=Path("Content/Sprites/Bosses/master_kaue_boss_sheet"), raw_root=Path("content-src/art/bosses")),
}


def pack_enemy(enemy_id: str, spec: EnemySpec) -> None:
    raw_dir = (spec.raw_root or RAW_ROOT) / enemy_id / "raw"
    rows = len(spec.anims) * len(pps.DIRECTIONS)
    sheet = Image.new("RGBA", (pps.CELL * 6, pps.CELL * rows), (0, 0, 0, 0))
    animations = []

    for a_idx, anim in enumerate(spec.anims):
        raw_path = raw_dir / f"{anim.raw or anim.name}.png"
        if not raw_path.is_file():
            raise FileNotFoundError(f"Missing raw animation: {raw_path}")

        im = pps.clean_background_alpha(Image.open(raw_path))
        grid = pps.extract_grid_poses(im, expected_rows=5, expected_cols=anim.frames, name=f"{enemy_id}/{anim.raw or anim.name}")
        ref_heights = sorted(grid[r][anim.ref_col].height for r in range(5))
        scale = pps.cap_scale(anim.target_height / ref_heights[2], grid)

        heights = []
        for d_idx, direction in enumerate(pps.DIRECTIONS):
            row = a_idx * 5 + d_idx
            for col in range(anim.frames):
                pose = pps.resize_clean_rgba(grid[d_idx][col], scale)
                heights.append(pose.height)
                x = col * pps.CELL + (pps.CELL - pose.width) // 2
                y = max(row * pps.CELL + 2, row * pps.CELL + (pps.GROUND_Y - pose.height))
                sheet.paste(pose, (x, y), pose)
            animations.append({
                "name": f"{anim.name}_{direction}",
                "row": row,
                "frames": anim.frames,
                "fps": anim.fps,
                "loop": anim.loop,
                "flip_x": False,
                "events": [{"frame": anim.impact_frame, "name": "impact"}] if anim.impact_frame is not None else [],
            })
        print(f"  [{enemy_id}] {anim.name:7s}: scale {scale:.3f} heights {min(heights)}..{max(heights)}")

    stem = spec.output or OUT_DIR / f"{enemy_id}_sheet"
    stem.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(stem.with_suffix(".png"))
    meta = {
        "cell_width": pps.CELL,
        "cell_height": pps.CELL,
        "world_height_m": spec.world_height_m,
        "directions": 8,
        "view_pitch_deg": 40,
        "animations": animations,
    }
    stem.with_suffix(".json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {stem.with_suffix('.png')} ({sheet.width}x{sheet.height})")


def main() -> int:
    targets = sys.argv[1:] or list(ENEMIES)
    for enemy_id in targets:
        pack_enemy(enemy_id, ENEMIES[enemy_id])
    return 0


if __name__ == "__main__":
    sys.exit(main())
