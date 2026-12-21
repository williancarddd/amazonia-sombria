#!/usr/bin/env python3
"""Pack generated icon sheets and the HUD kit into runtime UI assets.

Raw sources (one generated image per group, prompts from docs/prompts/08_icons.md and
docs/prompts/10_hud.md):
    content-src/art/icons/raw/*.png
    content-src/art/ui/raw/*.png

Outputs (paths from docs/GDD_ASSETS.json):
    Content/UI/Icons/Items/consumables_sheet.png   + .json   (ico_consumables_economy)
    Content/UI/Icons/Tools/tools_sheet.png         + .json   (ico_tools)
    Content/UI/Icons/Items/equipment_sheet.png     + .json   (ico_equipment, normal + broken)
    Content/UI/Icons/Items/quest_items_sheet.png   + .json   (ico_quest_clues)
    Content/UI/Icons/Skills/element_emblems.png    + .json   (ico_element_emblems)
    Content/UI/Icons/Skills/skills_sheet.png       + .json   (ico_skill_tree)
    Content/UI/Hud/ui_amazon_atlas.png             + .json   (ui_hud_frames)
    Content/UI/Cursors/cursors_<32|48|64|96>.png   + .json   (ui_cursors; icons carry a normalized "hotspot")
    Content/UI/Cursors/click_burst.png             + .json   (ui_cursors; 4-frame click effect, soft alpha)

Icon sheet JSON: {"cell_width", "cell_height", "icons": [{"id", "col", "row"}]}; ids are the
database ids (items, skills, elements). HUD atlas JSON: {"pieces": [{"id", "x", "y", "w", "h",
"slice"?}]}, where "slice" = [left, top, right, bottom] 9-slice insets in px (first-pass
estimates; docs/prompts/10_hud.md asks for a manual clean-up pass in a pixel editor).

Usage:
    python3 tools/pack_ui_art.py
"""

from __future__ import annotations

import json
import statistics
import sys
from dataclasses import dataclass
from pathlib import Path

from PIL import Image, ImageChops

sys.path.insert(0, str(Path(__file__).resolve().parent))
from pack_protagonist_sheets import clean_background_alpha, label_components  # noqa: E402

ICON_RAW = Path("content-src/art/icons/raw")
UI_RAW = Path("content-src/art/ui/raw")
ICON_OUT = Path("Content/UI/Icons")
HUD_OUT = Path("Content/UI/Hud")
SCULPTED_HUD_RAW = UI_RAW / "hud_sculpted_decomposed.png"
ORB_SOCKET_HUD_RAW = UI_RAW / "hud_orbs_compact_sockets.png"

MIN_SPECK_AREA = 40   # raw px; smaller disconnected specks are dropped
ATTACH_GAP = 32       # raw px; detached pieces closer than this join the nearest item
ICON_PADDING = 2      # px kept free on each side of an icon cell


# --------------------------------------------------------------------------- segmentation

def segment(im: Image.Image, rows: list[int], name: str, with_boxes: bool = False) -> list:
    """Split a generated sheet into separate pieces, returned in reading order.

    `rows` is the expected number of pieces per row (top to bottom). Pieces are found as
    connected components on a 2x-reduced alpha mask; detached bits join the nearest piece.
    With `with_boxes`, returns (piece, bbox_in_source) pairs so callers can recompose neighbours.
    """
    expected = sum(rows)
    w, h = im.size
    alpha = im.getchannel("A")
    small = alpha.reduce(2)
    sw, sh = small.size
    mask = bytearray(1 if v else 0 for v in small.tobytes())

    items = []
    for comp in label_components(mask, sw, sh):
        xs = [i % sw for i in comp]
        ys = [i // sw for i in comp]
        bbox = (min(xs) * 2, min(ys) * 2, (max(xs) + 1) * 2, (max(ys) + 1) * 2)
        items.append([len(comp) * 4, bbox, [comp]])
    items.sort(key=lambda t: t[0], reverse=True)
    if len(items) < expected:
        raise RuntimeError(f"{name}: found {len(items)} pieces, expected {expected}")

    top_median = statistics.median(t[0] for t in items[:expected])
    majors = [t for t in items if t[0] >= 0.15 * top_median]
    minors = [t for t in items if t[0] < 0.15 * top_median]

    while len(majors) > expected:
        idx = min(range(len(majors)), key=lambda i: majors[i][0])
        victim = majors.pop(idx)
        near = min(range(len(majors)), key=lambda j: _gap(victim[1], majors[j][1]))
        _merge(majors[near], victim)
    if len(majors) < expected:
        raise RuntimeError(f"{name}: only {len(majors)} large pieces, expected {expected}")

    for minor in minors:
        if minor[0] < MIN_SPECK_AREA:
            continue
        near = min(range(len(majors)), key=lambda j: _gap(minor[1], majors[j][1]))
        if _gap(minor[1], majors[near][1]) <= ATTACH_GAP:
            _merge(majors[near], minor)

    # Reading order: sort by vertical centre, cut into the expected row counts, sort each row by x.
    majors.sort(key=lambda m: (m[1][1] + m[1][3]) / 2)
    ordered = []
    cursor = 0
    for count in rows:
        row = sorted(majors[cursor:cursor + count], key=lambda m: (m[1][0] + m[1][2]) / 2)
        ordered.extend(row)
        cursor += count

    pieces = []
    for _, _, comps in ordered:
        sel = bytearray(sw * sh)
        for comp in comps:
            for i in comp:
                sel[i] = 255
        sel_img = Image.frombytes("L", (sw, sh), bytes(sel)).resize((sw * 2, sh * 2), Image.Resampling.NEAREST)
        piece = im.copy()
        piece.putalpha(ImageChops.multiply(alpha, sel_img.crop((0, 0, w, h))))
        box = piece.getbbox()
        pieces.append((piece.crop(box), box) if with_boxes else piece.crop(box))
    return pieces


def _gap(a, b) -> int:
    dx = max(0, max(a[0], b[0]) - min(a[2], b[2]))
    dy = max(0, max(a[1], b[1]) - min(a[3], b[3]))
    return max(dx, dy)


def _merge(dst, src) -> None:
    dst[0] += src[0]
    dst[1] = (min(dst[1][0], src[1][0]), min(dst[1][1], src[1][1]),
              max(dst[1][2], src[1][2]), max(dst[1][3], src[1][3]))
    dst[2].extend(src[2])


# --------------------------------------------------------------------------- resampling

def resize_crisp(img: Image.Image, nw: int, nh: int) -> Image.Image:
    """Premultiplied LANCZOS downscale with binary alpha (no dark or bright halos)."""
    src = img.convert("RGBA")
    px = src.load()
    for y in range(src.height):
        for x in range(src.width):
            r, g, b, a = px[x, y]
            px[x, y] = (0, 0, 0, 0) if a == 0 else (r, g, b, 255)
    out = src.resize((max(1, nw), max(1, nh)), Image.Resampling.LANCZOS)
    opx = out.load()
    for y in range(out.height):
        for x in range(out.width):
            r, g, b, a = opx[x, y]
            if a < 128:
                opx[x, y] = (0, 0, 0, 0)
            else:
                k = 255.0 / a
                opx[x, y] = (min(255, round(r * k)), min(255, round(g * k)), min(255, round(b * k)), 255)
    return out


def fit(img: Image.Image, box: int) -> Image.Image:
    s = box / max(img.width, img.height)
    return resize_crisp(img, round(img.width * s), round(img.height * s))


def scale_by(img: Image.Image, s: float) -> Image.Image:
    return resize_crisp(img, round(img.width * s), round(img.height * s))


# --------------------------------------------------------------------------- icon sheets

@dataclass(frozen=True)
class IconGroup:
    raw: str
    rows: list[int]
    ids: list[str]


def write_icon_sheet(out_png: Path, cell: int, columns: int, entries: list[tuple[str, Image.Image]]) -> None:
    rows = (len(entries) + columns - 1) // columns
    sheet = Image.new("RGBA", (cell * columns, cell * rows), (0, 0, 0, 0))
    icons = []
    for n, (icon_id, piece) in enumerate(entries):
        col, row = n % columns, n // columns
        icon = fit(piece, cell - 2 * ICON_PADDING)
        sheet.paste(icon, (col * cell + (cell - icon.width) // 2, row * cell + (cell - icon.height) // 2), icon)
        icons.append({"id": icon_id, "col": col, "row": row})
    out_png.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_png)
    meta = {"cell_width": cell, "cell_height": cell, "icons": icons}
    out_png.with_suffix(".json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {out_png} ({sheet.width}x{sheet.height}, {len(icons)} icons)")


# Single-icon regenerations that replace one cell of a group sheet (content-src/art/icons/raw/override_<id>.png):
# harpia_swoop redrawn as a real harpy eagle; fear_voice_echo redrawn without fangs.
OVERRIDE_PREFIX = "override_"


def load_single_override(icon_id: str) -> tuple[str, Image.Image]:
    path = ICON_RAW / f"{OVERRIDE_PREFIX}{icon_id}.png"
    single = clean_background_alpha(Image.open(path))
    return (icon_id, single.crop(single.getbbox()))


def load_group(group: IconGroup) -> list[tuple[str, Image.Image]]:
    path = ICON_RAW / group.raw
    pieces = segment(clean_background_alpha(Image.open(path)), group.rows, group.raw)
    entries = list(zip(group.ids, pieces))
    for i, (icon_id, _) in enumerate(entries):
        override = ICON_RAW / f"{OVERRIDE_PREFIX}{icon_id}.png"
        if override.is_file():
            entries[i] = load_single_override(icon_id)
            print(f"  [icons] {icon_id}: override {override.name}")
    return entries


CONSUMABLES_TOOLS = IconGroup(
    "consumables_tools.png", [4, 3],
    ["amber", "dragonblood_extract", "guarana_broth", "repair_scroll",
     "smoke_gourd", "copaiba_lantern", "rift_amulet"])
EQUIPMENT_IDS = ["itauba_club", "storm_staff", "tucum_blowgun", "obsidian_blade",
                 "bone_claw", "fiber_cloak", "caiman_cuirass", "dryleaf_cape",
                 "jaguar_tooth", "river_stone", "samauma_seed", "harpia_plume"]
EXTRA_EQUIPMENT_IDS = [
    "basalt_maul", "ancients_spear", "igapo_storm_mantle",
    "igapo_staff", "paxiuba_blowgun", "cold_ash_blade", "harpia_claws", "ancients_rod",
    "dead_lights_core",
]
EQUIPMENT = IconGroup("equipment.png", [4, 4, 4], EQUIPMENT_IDS)
EQUIPMENT_BROKEN = IconGroup("equipment_broken.png", [4, 4, 4], [f"{i}_broken" for i in EQUIPMENT_IDS])
QUEST_ITEMS = IconGroup(
    "quest_items.png", [4, 3],
    ["bone_vine_amulet", "clue_m3_amulet", "yara_necklace", "clue_m2_camp",
     "fear_voice_echo", "clue_m5_weapons", "clue_m7_tree"])
ELEMENTS = IconGroup("element_emblems.png", [5], ["stone", "seasons", "flora", "dead", "animals"])
SKILLS = IconGroup(
    "skills.png", [3, 3, 3, 3, 3],
    ["basalt_stomp", "ridge_fissure", "rock_shell",
     "flood_mire", "ebb_whirl", "storm_crack",
     "thorn_burst", "timbo_dart", "snap_seed",
     "ash_veil", "whisper_blade", "grave_mark",
     "jaguar_pounce", "serpent_evasion", "harpia_swoop"])
SKILLS_STONE_A = IconGroup(
    "skills_stone_a.png", [4, 3],
    ["slab_rain", "seismic_rupture", "deep_stomp", "crushing_stomp",
     "shard_burst", "living_basalt", "thick_vein"])
SKILLS_STONE_B = IconGroup(
    "skills_stone_b.png", [4, 3],
    ["quick_vein", "patient_rock", "landslide", "ridge_weight",
     "unyielding_ridge", "gift_stone_wave", "mastery_stone_heart"])
SKILLS_SEASONS_A = IconGroup(
    "skills_seasons_a.png", [4, 3],
    ["blinding_mist", "wind_cut", "deep_mire", "wide_mire",
     "torrent", "lingering_mist", "strong_ebb"])
SKILLS_SEASONS_B = IconGroup(
    "skills_seasons_b.png", [4, 3],
    ["quick_ebb", "flood_sap", "great_flood", "storm_eye",
     "seasons_wheel", "gift_seasons_gust", "mastery_seasons_cycle"])
SKILLS_FLORA_A = IconGroup(
    "skills_flora_a.png", [4, 3],
    ["vine_whip", "nettle_rain", "cutting_burst", "light_burst",
     "tucum_spine", "timbo_tip", "sticky_sap"])
SKILLS_FLORA_B = IconGroup(
    "skills_flora_b.png", [4, 3],
    ["quick_sprout", "held_sap", "acid_sap_shot", "true_thorn",
     "thorn_trail", "gift_flora_barbs", "mastery_flora_venom"])
SKILLS_DEAD_A = IconGroup(
    "skills_dead_a.png", [4, 3],
    ["shadowless_step", "death_echo", "frozen_blade", "long_blade",
     "bound_soul", "cold_echo", "deep_veil"])
SKILLS_DEAD_B = IconGroup(
    "skills_dead_b.png", [4, 3],
    ["quick_veil", "shadow_edge", "cold_cut", "last_whisper",
     "dark_step", "gift_dead_veil", "mastery_dead_silence"])
SKILLS_ANIMALS_A = IconGroup(
    "skills_animals_a.png", [4, 3],
    ["hunter_scent", "canopy_leap", "true_pounce", "quick_pounce",
     "anaconda_coil", "wide_claws", "serpent_skin"])
SKILLS_ANIMALS_B = IconGroup(
    "skills_animals_b.png", [4, 3],
    ["quick_scent", "open_claws", "otter_hunt", "jaguar_heart",
     "tanned_hide", "gift_animals_pounce", "mastery_animals_instinct"])


def pack_icons() -> None:
    ct = load_group(CONSUMABLES_TOOLS)
    consumables = ct[:4] + [load_single_override("ash_travel_scroll"), load_single_override("timbo_vine")]
    write_icon_sheet(ICON_OUT / "Items/consumables_sheet.png", 64, 6, consumables)
    write_icon_sheet(ICON_OUT / "Tools/tools_sheet.png", 64, 3, ct[4:])
    equipment_normal = load_group(EQUIPMENT) + [load_single_override(i) for i in EXTRA_EQUIPMENT_IDS]
    equipment_broken = load_group(EQUIPMENT_BROKEN) + [load_single_override(f"{i}_broken") for i in EXTRA_EQUIPMENT_IDS]
    write_icon_sheet(ICON_OUT / "Items/equipment_sheet.png", 64, 5, equipment_normal + equipment_broken)
    quest_items = load_group(QUEST_ITEMS) + [load_single_override("hunter_tracks_bundle")]
    write_icon_sheet(ICON_OUT / "Items/quest_items_sheet.png", 64, 4, quest_items)
    write_icon_sheet(ICON_OUT / "Skills/element_emblems.png", 128, 5, load_group(ELEMENTS))
    base_skills = load_group(SKILLS)
    all_skills = (
        base_skills[0:3] + load_group(SKILLS_STONE_A) + load_group(SKILLS_STONE_B)
        + base_skills[3:6] + load_group(SKILLS_SEASONS_A) + load_group(SKILLS_SEASONS_B)
        + base_skills[6:9] + load_group(SKILLS_FLORA_A) + load_group(SKILLS_FLORA_B)
        + base_skills[9:12] + load_group(SKILLS_DEAD_A) + load_group(SKILLS_DEAD_B)
        + base_skills[12:15] + load_group(SKILLS_ANIMALS_A) + load_group(SKILLS_ANIMALS_B)
    )
    write_icon_sheet(ICON_OUT / "Skills/skills_sheet.png", 64, 17, all_skills)


# --------------------------------------------------------------------------- HUD atlas

@dataclass(frozen=True)
class HudPiece:
    id: str
    # Exactly one sizing rule: target width, target height, or None = use the sheet scale.
    width: int | None = None
    height: int | None = None
    slice: tuple[int, int, int, int] | None = None
    # Optional: keep only a centred horizontal segment of this many px (tileable strips).
    tile_segment: int | None = None


@dataclass(frozen=True)
class HudSheet:
    raw: str
    rows: list[int]
    pieces: list[HudPiece]
    scale_from: str  # piece id whose sizing rule defines the scale for pieces without one


HUD_SHEETS = [
    HudSheet("hud_frames.png", [2, 2, 1], [
        HudPiece("panel_large", width=192, slice=(16, 16, 16, 16)),
        HudPiece("panel_trader", slice=(16, 24, 16, 16)),
        HudPiece("dialogue_box", slice=(16, 16, 16, 16)),
        HudPiece("portrait_frame", slice=(12, 12, 12, 12)),
        HudPiece("tooltip", slice=(6, 6, 6, 6)),
    ], scale_from="panel_large"),
    HudSheet("hud_controls.png", [3, 3, 3, 2], [
        HudPiece("slot_empty", width=48, slice=(12, 12, 12, 12)),
        HudPiece("slot_hover", width=48, slice=(12, 12, 12, 12)),
        HudPiece("slot_selected", width=48, slice=(12, 12, 12, 12)),
        HudPiece("button_normal", slice=(8, 8, 8, 8)),
        HudPiece("button_hover", slice=(8, 8, 8, 8)),
        HudPiece("button_pressed", slice=(8, 8, 8, 8)),
        HudPiece("hotbar_socket", width=40),
        HudPiece("cooldown_overlay", width=40),
        HudPiece("currency_socket", width=24),
        HudPiece("marker_quest", width=16),
        HudPiece("marker_campfire", width=16),
    ], scale_from="slot_empty"),
    HudSheet("hud_bars_tree.png", [1, 1, 1, 1, 4, 3], [
        HudPiece("bar_frame", height=16, slice=(8, 4, 8, 4)),
        HudPiece("fill_vitality", height=12, tile_segment=8),
        HudPiece("fill_sap", height=12, tile_segment=8),
        HudPiece("compass_strip", height=24, slice=(12, 4, 12, 4)),
        HudPiece("node_locked", width=56),
        HudPiece("node_available", width=56),
        HudPiece("node_chosen", width=56),
        HudPiece("node_blocked", width=56),
        HudPiece("connector_straight", height=8),
        HudPiece("connector_corner"),
        HudPiece("connector_fork"),
    ], scale_from="connector_straight"),
]


def pack_hud() -> None:
    placed: list[tuple[HudPiece, Image.Image]] = []
    for sheet in HUD_SHEETS:
        raw = segment(clean_background_alpha(Image.open(UI_RAW / sheet.raw)), sheet.rows, sheet.raw)
        by_id = dict(zip((p.id for p in sheet.pieces), raw))
        ref_spec = next(p for p in sheet.pieces if p.id == sheet.scale_from)
        ref = by_id[ref_spec.id]
        sheet_scale = (ref_spec.width / ref.width) if ref_spec.width else (ref_spec.height / ref.height)
        for spec in sheet.pieces:
            src = by_id[spec.id]
            if spec.width:
                s = spec.width / src.width
            elif spec.height:
                s = spec.height / src.height
            else:
                s = sheet_scale
            img = scale_by(src, s)
            if spec.tile_segment and img.width > spec.tile_segment:
                cx = img.width // 2
                img = img.crop((cx - spec.tile_segment // 2, 0, cx + spec.tile_segment // 2, img.height))
            placed.append((spec, img))
            print(f"  [hud] {spec.id:18s} raw={src.size} -> {img.size}")

    # Simple shelf packing into a fixed-width atlas, 2 px gutter.
    atlas_w, gutter = 512, 2
    x = y = shelf_h = 0
    rects = []
    for spec, img in placed:
        if x + img.width > atlas_w:
            x, y, shelf_h = 0, y + shelf_h + gutter, 0
        rects.append((spec, img, x, y))
        x += img.width + gutter
        shelf_h = max(shelf_h, img.height)
    atlas_h = y + shelf_h
    atlas = Image.new("RGBA", (atlas_w, atlas_h), (0, 0, 0, 0))
    pieces = []
    for spec, img, px, py in rects:
        atlas.paste(img, (px, py), img)
        entry = {"id": spec.id, "x": px, "y": py, "w": img.width, "h": img.height}
        if spec.slice:
            entry["slice"] = list(spec.slice)
        pieces.append(entry)
    HUD_OUT.mkdir(parents=True, exist_ok=True)
    out_png = HUD_OUT / "ui_amazon_atlas.png"
    atlas.save(out_png)
    out_png.with_suffix(".json").write_text(json.dumps({"pieces": pieces}, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {out_png} ({atlas_w}x{atlas_h}, {len(pieces)} pieces)")


def center_orb_window(piece: Image.Image, canvas_size: int = 980) -> Image.Image:
    """Center an orb's transparent liquid window while preserving its attached key sockets."""
    rgba = piece.convert("RGBA")
    w, h = rgba.size
    small = rgba.getchannel("A").reduce(2)
    sw, sh = small.size
    mask = bytearray(1 if alpha == 0 else 0 for alpha in small.tobytes())
    holes = []
    for comp in label_components(mask, sw, sh):
        xs = [i % sw for i in comp]
        ys = [i // sw for i in comp]
        box = (min(xs) * 2, min(ys) * 2, (max(xs) + 1) * 2, (max(ys) + 1) * 2)
        if box[0] > 0 and box[1] > 0 and box[2] < w and box[3] < h:
            holes.append((len(comp), box))
    if not holes:
        raise RuntimeError("Orb frame has no transparent inner window")

    _, (left, top, right, bottom) = max(holes, key=lambda entry: entry[0])
    center_x = (left + right) * 0.5
    center_y = (top + bottom) * 0.5
    offset_x = int(round((canvas_size * 0.5) - center_x))
    offset_y = int(round((canvas_size * 0.5) - center_y))
    if offset_x < 0 or offset_y < 0 or offset_x + w > canvas_size or offset_y + h > canvas_size:
        raise RuntimeError(f"Orb frame does not fit centered canvas: {piece.size}")

    canvas = Image.new("RGBA", (canvas_size, canvas_size), (0, 0, 0, 0))
    canvas.alpha_composite(rgba, (offset_x, offset_y))
    return canvas


def pack_sculpted_hud() -> None:
    """Pack the reviewed, decomposed bottom HUD without touching the other UI atlases."""
    raw_pieces = segment(
        clean_background_alpha(Image.open(SCULPTED_HUD_RAW)),
        [3, 3],
        SCULPTED_HUD_RAW.name,
    )
    orb_pieces = segment(
        clean_background_alpha(Image.open(ORB_SOCKET_HUD_RAW)),
        [2],
        ORB_SOCKET_HUD_RAW.name,
    )
    orb_pieces = [center_orb_window(piece) for piece in orb_pieces]
    specs = [
        HudPiece("vitality_frame", width=160),
        HudPiece("sap_frame", width=160),
        HudPiece("skill_slot", width=48),
        HudPiece("skill_slot_selected", width=48),
    ]
    sources = [orb_pieces[0], orb_pieces[1], raw_pieces[3], raw_pieces[4]]
    placed: list[tuple[HudPiece, Image.Image]] = []
    # Legacy sheet retains the proposed base and original orbs. Runtime uses the approved socketed
    # orb source, independent skill slots, and a code-assembled XP bar.
    for spec, raw in zip(specs, sources, strict=True):
        img = scale_by(raw, spec.width / raw.width) if spec.width else raw
        placed.append((spec, img))
        print(f"  [sculpted-hud] {spec.id:20s} raw={raw.size} -> {img.size}")

    atlas_w, gutter = 1024, 2
    x = y = shelf_h = 0
    rects = []
    for spec, img in placed:
        if x > 0 and x + img.width > atlas_w:
            x, y, shelf_h = 0, y + shelf_h + gutter, 0
        rects.append((spec, img, x, y))
        x += img.width + gutter
        shelf_h = max(shelf_h, img.height)

    atlas_h = y + shelf_h
    atlas = Image.new("RGBA", (atlas_w, atlas_h), (0, 0, 0, 0))
    pieces = []
    for spec, img, px, py in rects:
        atlas.paste(img, (px, py), img)
        entry = {"id": spec.id, "x": px, "y": py, "w": img.width, "h": img.height}
        if spec.slice:
            entry["slice"] = list(spec.slice)
        pieces.append(entry)

    HUD_OUT.mkdir(parents=True, exist_ok=True)
    out_png = HUD_OUT / "ui_hud_sculpted.png"
    atlas.save(out_png)
    out_png.with_suffix(".json").write_text(json.dumps({"pieces": pieces}, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {out_png} ({atlas_w}x{atlas_h}, {len(pieces)} pieces)")


# --------------------------------------------------------------------------- cursors (ui_cursors)

CURSOR_OUT = Path("Content/UI/Cursors")
CURSOR_SIZES = (32, 48, 64, 96)          # picked at runtime by UI scale (CursorService)
POINTER_FAMILY = ("default", "hover", "pressed", "blocked")
CURSOR_IDS = POINTER_FAMILY + ("interact", "attack")
BURST_CELL = 96


def resize_soft(img: Image.Image, nw: int, nh: int) -> Image.Image:
    """Premultiplied LANCZOS that keeps soft alpha (light effects, not sprites)."""
    src = img.convert("RGBa")
    out = src.resize((max(1, nw), max(1, nh)), Image.Resampling.LANCZOS)
    return out.convert("RGBA")


def _tip(img: Image.Image) -> tuple[int, int]:
    """Arrow tip of an up-left pointer: the opaque pixel closest to the top-left corner."""
    a = img.getchannel("A").load()
    return min(((x, y) for y in range(img.height) for x in range(img.width) if a[x, y]), key=lambda p: p[0] + p[1])


def _top_point(img: Image.Image) -> tuple[int, int]:
    """Fingertip of the pointing hand: the topmost opaque pixel (left-most on ties)."""
    a = img.getchannel("A").load()
    return min(((x, y) for y in range(img.height) for x in range(img.width) if a[x, y]), key=lambda p: (p[1], p[0]))


def pack_cursors() -> None:
    pieces = dict(zip(CURSOR_IDS, segment(clean_background_alpha(Image.open(UI_RAW / "cursors.png")), [6], "cursors.png")))
    CURSOR_OUT.mkdir(parents=True, exist_ok=True)
    family_max = max(max(pieces[i].width, pieces[i].height) for i in POINTER_FAMILY)

    for size in CURSOR_SIZES:
        sheet = Image.new("RGBA", (size * len(CURSOR_IDS), size), (0, 0, 0, 0))
        icons = []
        for col, cid in enumerate(CURSOR_IDS):
            src = pieces[cid]
            if cid in POINTER_FAMILY:
                # One scale for the whole pointer family, tips pinned to the same spot (pressed stays smaller).
                s = (size - 2) / family_max
                img = resize_crisp(src, round(src.width * s), round(src.height * s))
                tx, ty = _tip(img)
                ox, oy = 1 - tx, 1 - ty
                hotspot = (1, 1)
            else:
                img = fit(src, size - 2)
                ox, oy = (size - img.width) // 2, (size - img.height) // 2
                if cid == "interact":
                    tx, ty = _top_point(img)
                    hotspot = (ox + tx, oy + ty)
                else:
                    hotspot = (size // 2, size // 2)
            cell = Image.new("RGBA", (size, size), (0, 0, 0, 0))
            cell.paste(img, (ox, oy), img)
            sheet.paste(cell, (col * size, 0))
            icons.append({"id": cid, "col": col, "row": 0,
                          "hotspot": [round(hotspot[0] / (size - 1), 4), round(hotspot[1] / (size - 1), 4)]})
        out = CURSOR_OUT / f"cursors_{size}.png"
        sheet.save(out)
        meta = {"cell_width": size, "cell_height": size, "icons": icons}
        out.with_suffix(".json").write_text(json.dumps(meta, indent=2) + "\n", encoding="utf-8")
        print(f"SAVED {out} ({sheet.width}x{sheet.height}, hotspots {[i['hotspot'] for i in icons]})")

    # Click burst: 4 equal cells sharing one centre; the generator filled late frames with a white disc, so
    # light low-saturation pixels (white/grey haze) are dropped and only the amber ring and sparks remain (soft alpha kept).
    raw = Image.open(UI_RAW / "click_burst.png").convert("RGBA")
    w, h = raw.size
    cw = w // 4
    side = min(cw, h)
    sheet = Image.new("RGBA", (BURST_CELL * 4, BURST_CELL), (0, 0, 0, 0))
    icons = []
    for i in range(4):
        cx, cy = i * cw + cw // 2, h // 2
        frame = raw.crop((cx - side // 2, cy - side // 2, cx + side // 2, cy + side // 2))
        px = frame.load()
        for y in range(frame.height):
            for x in range(frame.width):
                r, g, b, a = px[x, y]
                if a and max(r, g, b) > 110 and max(r, g, b) - min(r, g, b) < 70:  # white/grey haze, not amber
                    px[x, y] = (0, 0, 0, 0)
        img = resize_soft(frame, BURST_CELL, BURST_CELL)
        sheet.paste(img, (i * BURST_CELL, 0))
        icons.append({"id": f"burst_{i}", "col": i, "row": 0})
    out = CURSOR_OUT / "click_burst.png"
    sheet.save(out)
    out.with_suffix(".json").write_text(json.dumps({"cell_width": BURST_CELL, "cell_height": BURST_CELL, "icons": icons}, indent=2) + "\n", encoding="utf-8")
    print(f"SAVED {out} ({sheet.width}x{sheet.height})")


def main() -> int:
    if len(sys.argv) == 2 and sys.argv[1] == "--sculpted-hud-only":
        pack_sculpted_hud()
        return 0

    pack_icons()
    pack_hud()
    pack_cursors()
    return 0


if __name__ == "__main__":
    sys.exit(main())
