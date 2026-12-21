#!/usr/bin/env python3
"""Generate the Tiled authoring project (ESPECIFICACAO_TECNICA.md §8.20.5-§8.20.6) from the game data.

Outputs:
    content-src/tiled/amazonia.tiled-project      custom classes + enums (dropdowns validated in the editor)
    content-src/tiled/tilesets/ground_materials.png/.tsj
                                                  one 32 px tile (= 1 m) per ground material of §8.20.5

Enum values come from the built content database and the asset catalog, so map authors can only pick
IDs that exist (invariant I-15). Re-run after changing data/seed/*.sql or docs/GDD_ASSETS.json:

    dotnet run --project tools/DataBuilder
    python3 tools/build_tiled_project.py

The files are fully regenerated; maps (Content/World/**) are never touched.
"""

from __future__ import annotations

import json
import sqlite3
import sys
from pathlib import Path

from PIL import Image, ImageDraw

DB_PATH = Path("Content/Data/game_data.db")
CATALOG = Path("docs/GDD_ASSETS.json")
ATMOSPHERES = Path("Content/Rendering/atmospheres.json")  # presets cited by `Atmosphere` areas (§8.20.11)
TILED_DIR = Path("content-src/tiled")
PROJECT_FILE = TILED_DIR / "amazonia.tiled-project"
TILESET_DIR = TILED_DIR / "tilesets"
TILE_PX = 32  # ppm = 32: one tile is one meter (§7.2)

# §8.20.5, in tile-id order (tile id = index; gid = firstgid + index). Colors are an authoring palette only.
# Only append: reordering or removing an entry changes the tile ids already painted in every map.
GROUND_MATERIALS: list[tuple[str, tuple[int, int, int]]] = [
    ("forest_floor", (58, 82, 44)),
    ("igapo_mud", (86, 64, 42)),
    ("quarry_stone", (122, 124, 120)),
    ("crater_ash", (150, 140, 156)),
    ("grass", (96, 150, 64)),
    ("riverbed", (52, 84, 104)),
    ("trail_dirt", (128, 96, 62)),
]

PROP_ASSET_CATEGORIES = {"model_3d_nature", "model_3d_structure", "sprite_item"}
SCATTER_ASSET_CATEGORIES = {"model_3d_nature"}
AMBIENT_SCHEDULES = ["always", "daylight", "nightfall"]  # AmbientEmitter.schedule (§8.24.2)


def read_ids(db: sqlite3.Connection, table: str) -> list[str]:
    return [row[0] for row in db.execute(f"SELECT id FROM {table} ORDER BY id")]  # noqa: S608 - fixed table names


def catalog_ids(categories: set[str]) -> list[str]:
    assets = json.loads(CATALOG.read_text(encoding="utf-8"))["assets"]
    return sorted(a["id"] for a in assets if a["category"] in categories)


def enum(type_id: int, name: str, values: list[str], flags: bool = False) -> dict:
    return {
        "id": type_id,
        "name": name,
        "storageType": "string",
        "type": "enum",
        "values": values,
        "valuesAsFlags": flags,
    }


def member(name: str, kind: str, value, enum_name: str | None = None) -> dict:
    m = {"name": name, "type": kind, "value": value}
    if enum_name:
        m["propertyType"] = enum_name
    return m


def klass(type_id: int, name: str, color: str, use_as: list[str], members: list[dict]) -> dict:
    return {
        "color": color,
        "drawFill": True,
        "id": type_id,
        "members": members,
        "name": name,
        "type": "class",
        "useAs": use_as,
    }


def build_project(db: sqlite3.Connection) -> dict:
    zones = read_ids(db, "zones")
    enemies = read_ids(db, "enemies")
    npcs = read_ids(db, "npcs")
    campfires = read_ids(db, "campfires")
    objectives = read_ids(db, "mission_objectives")
    shops = read_ids(db, "shops")
    prop_assets = catalog_ids(PROP_ASSET_CATEGORIES)
    scatter_assets = catalog_ids(SCATTER_ASSET_CATEGORIES)
    materials = [m for m, _ in GROUND_MATERIALS]
    items = read_ids(db, "items")
    missions = read_ids(db, "missions")
    fear_clues = [r[0] for r in db.execute("SELECT id FROM dialogues WHERE trigger_type = 'fear_clue' ORDER BY id")]
    presets = sorted(json.loads(ATMOSPHERES.read_text(encoding="utf-8"))["presets"])

    types = [
        enum(1, "ZoneId", zones),
        enum(2, "EnemyId", enemies),
        enum(3, "NpcId", npcs),
        enum(4, "CampfireId", campfires),
        enum(5, "ObjectiveId", objectives),
        enum(6, "PropAssetId", prop_assets),
        enum(7, "ScatterAssetIds", scatter_assets, flags=True),  # stored as "id_a,id_b"
        enum(8, "GroundMaterial", materials),
        enum(9, "ShopId", shops),
        enum(10, "AtmospherePresetId", presets),
        enum(11, "AmbientSchedule", AMBIENT_SCHEDULES),
        enum(12, "ItemId", items),
        enum(13, "MissionId", [""] + missions),  # empty = always present (Pickup.mission_id)
        enum(14, "FearClueDialogueId", fear_clues),
        # Map-level mandatory properties (§8.20.5).
        klass(20, "Region", "#ff808080", ["map"], [
            member("zone_id", "string", zones[0], "ZoneId"),
            member("seed", "int", 0),
        ]),
        # Object classes (§8.20.6). Colors only tint objects in the editor.
        klass(21, "Spawner", "#ffd04040", ["object"], [
            member("enemy_id", "string", enemies[0], "EnemyId"),
            member("count", "int", 1),
            member("patrol_radius_m", "float", 0.0),
            member("night_only", "bool", False),
            member("from_mission_id", "string", "", "MissionId"),  # empty = always; else empty until that mission starts (Q-17)
        ]),
        klass(22, "Campfire", "#fff08a30", ["object"], [
            member("campfire_id", "string", campfires[0], "CampfireId"),
        ]),
        klass(23, "NpcSpawn", "#ff4080e0", ["object"], [
            member("npc_id", "string", npcs[0], "NpcId"),
        ]),
        klass(24, "Trigger", "#ffe0d040", ["object"], [
            member("trigger_id", "string", ""),
            member("once", "bool", True),
        ]),
        klass(25, "RootSeal", "#ffa050d0", ["object"], [
            member("zone_id", "string", zones[0], "ZoneId"),
        ]),
        klass(26, "Prop", "#ff9a7040", ["object"], [
            member("asset_id", "string", prop_assets[0], "PropAssetId"),
            member("scale", "float", 1.0),
            member("collides", "bool", True),
            member("destructible", "bool", False),
            member("max_health", "float", 0.0),
            member("variant", "string", ""),  # spritesheet animation; empty = picked by name hash (D28)
        ]),
        klass(27, "ScatterArea", "#5540a040", ["object"], [
            member("asset_ids", "string", "", "ScatterAssetIds"),
            member("density_per_m2", "float", 0.0),
            member("min_spacing_m", "float", 1.0),
            member("scale_min", "float", 1.0),
            member("scale_max", "float", 1.0),
            member("on_water", "bool", False),
            member("edge_falloff_m", "float", 0.0),  # inner soft edge where neighbouring areas interleave (D28)
        ]),
        klass(28, "ObjectiveMarker", "#ffffc800", ["object"], [
            member("objective_id", "string", objectives[0], "ObjectiveId"),
        ]),
        klass(29, "PlayerStart", "#ffffffff", ["object"], [
            member("spawn_id", "string", ""),
        ]),
        # Water body of the `water` layer (§8.20.5-§8.20.6).
        klass(30, "Water", "#664090d0", ["object"], [
            member("depth_m", "float", 1.0),
        ]),
        # River polyline of the `water` layer: flows from its first point to its last; carves its channel (§8.20.7).
        klass(31, "River", "#ff3070c0", ["object"], [
            member("width_m", "float", 10.0),
            member("depth_m", "float", 2.0),
        ]),
        # Trade hut counter (§8.20.6): the Prop draws the hut, this binds the shop.
        # Vegetation-free corridor of the `scatter` layer (§8.20.8): a polyline; nothing is painted on the ground.
        klass(39, "ClearPath", "#ffe0d0a0", ["object"], [
            member("width_m", "float", 3.0),
        ]),
        # Where a boss can be fought at any time (V102).
        klass(40, "BossArena", "#ffd04040", ["object"], [
            member("enemy_id", "string", enemies[0], "EnemyId"),
        ]),
        klass(32, "Shop", "#ffd0b040", ["object"], [
            member("shop_id", "string", shops[0], "ShopId"),
        ]),
        # Relief shapes of the `relief` layer (§8.20.7), applied in layer order.
        klass(33, "HeightArea", "#44806040", ["object"], [
            member("height_m", "float", 0.0),
            member("blend_m", "float", 8.0),
            member("roughness_m", "float", 0.0),
        ]),
        klass(34, "Ramp", "#ffc08040", ["object"], [
            member("width_m", "float", 6.0),
            member("from_height_m", "float", 0.0),
            member("to_height_m", "float", 0.0),
        ]),
        # Sensory layer `atmosphere` (§8.20.11, §8.24.2, D28).
        klass(35, "Atmosphere", "#3390a0c0", ["object"], [
            member("preset_id", "string", "default", "AtmospherePresetId"),
            member("blend_m", "float", 40.0),
        ]),
        klass(36, "AmbientEmitter", "#ff60c0a0", ["object"], [
            member("cue_id", "string", ""),  # positional cue of SoundCatalog, checked by the content tests
            member("schedule", "string", "always", "AmbientSchedule"),
            member("gain", "float", 1.0),
        ]),
        # Map pickups and Fear Traces in `gameplay` (§8.20.12, D28).
        klass(37, "Pickup", "#ffe0a020", ["object"], [
            member("item_id", "string", items[0], "ItemId"),
            member("quantity", "int", 1),
            member("mission_id", "string", "", "MissionId"),
            member("respawn", "bool", False),
            member("variant", "string", ""),
        ]),
        klass(38, "Clue", "#ffc02040", ["object"], [
            member("dialogue_id", "string", fear_clues[0], "FearClueDialogueId"),
            member("radius_m", "float", 2.5),
        ]),
    ]

    return {
        "automappingRulesFile": "",
        "commands": [],
        "extensionsPath": "extensions",
        "folders": ["../../Content/World", "tilesets"],
        "properties": [],
        "propertyTypes": types,
    }


def build_tileset() -> dict:
    image_path = TILESET_DIR / "ground_materials.png"
    width = TILE_PX * len(GROUND_MATERIALS)
    img = Image.new("RGBA", (width, TILE_PX), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    for i, (_, rgb) in enumerate(GROUND_MATERIALS):
        x0 = i * TILE_PX
        draw.rectangle([x0, 0, x0 + TILE_PX - 1, TILE_PX - 1], fill=(*rgb, 255))
    img.save(image_path)

    return {
        "columns": len(GROUND_MATERIALS),
        "image": image_path.name,
        "imageheight": TILE_PX,
        "imagewidth": width,
        "margin": 0,
        "name": "ground_materials",
        "spacing": 0,
        "tilecount": len(GROUND_MATERIALS),
        "tileheight": TILE_PX,
        "tilewidth": TILE_PX,
        "type": "tileset",
        "version": "1.10",
        "tiles": [
            {
                "id": i,
                "properties": [
                    {"name": "material_id", "propertyType": "GroundMaterial", "type": "string", "value": name},
                ],
            }
            for i, (name, _) in enumerate(GROUND_MATERIALS)
        ],
    }


def main() -> int:
    if not DB_PATH.exists():
        print(f"error: {DB_PATH} not found; run `dotnet run --project tools/DataBuilder` first", file=sys.stderr)
        return 1

    TILESET_DIR.mkdir(parents=True, exist_ok=True)
    with sqlite3.connect(DB_PATH) as db:
        project = build_project(db)

    PROJECT_FILE.write_text(json.dumps(project, indent=4, ensure_ascii=False) + "\n", encoding="utf-8")
    tileset_file = TILESET_DIR / "ground_materials.tsj"
    tileset_file.write_text(json.dumps(build_tileset(), indent=4) + "\n", encoding="utf-8")

    enum_count = sum(1 for t in project["propertyTypes"] if t["type"] == "enum")
    class_count = len(project["propertyTypes"]) - enum_count
    print(f"wrote {PROJECT_FILE} ({enum_count} enums, {class_count} classes)")
    print(f"wrote {tileset_file} + ground_materials.png ({len(GROUND_MATERIALS)} materials)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
