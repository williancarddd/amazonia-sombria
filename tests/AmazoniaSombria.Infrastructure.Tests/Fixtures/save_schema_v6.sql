-- Save file fixture: schema v6 (Part 2 of docs/database_schema.sql at commit 61b8c39) with one profile in slot 1.
-- Frozen history used by SaveSchemaMigrationTests: never edit it to match a newer schema.
-- Slot 1 also holds a skill in hotbar slot 5, which v6 allowed and the v7 step moves to the first free slot (V58).

PRAGMA foreign_keys = ON;

-- 2.1 Save Profiles (3 slots max; fixed class per profile — P16, P41)
CREATE TABLE IF NOT EXISTS save_profiles (
    slot_index              INTEGER PRIMARY KEY CHECK (slot_index BETWEEN 1 AND 3),
    profile_name            TEXT NOT NULL,
    class_id                TEXT NOT NULL,     -- Logical ref to game_data.classes(id)
    difficulty_id           TEXT NOT NULL DEFAULT 'normal', -- Logical ref to game_data.difficulty_presets(id)
    level                   INTEGER NOT NULL DEFAULT 1 CHECK (level BETWEEN 1 AND 15),
    current_xp              INTEGER NOT NULL DEFAULT 0,
    unspent_attribute_pts   INTEGER NOT NULL DEFAULT 0,
    unspent_skill_pts       INTEGER NOT NULL DEFAULT 0,
    current_health          REAL NOT NULL,
    current_sap             REAL NOT NULL,
    amber_balance           INTEGER NOT NULL DEFAULT 0,
    current_zone_id         TEXT NOT NULL,
    last_campfire_id        TEXT NOT NULL,     -- Last lit campfire (respawn & manual save point)
    world_x                 REAL NOT NULL,
    world_y                 REAL NOT NULL,
    world_z                 REAL NOT NULL,
    time_of_day_hours       REAL NOT NULL DEFAULT 9.0,
    played_seconds          INTEGER NOT NULL DEFAULT 0,
    last_respec_played_sec  INTEGER NOT NULL DEFAULT -1800, -- 30-min (1800s) respec cooldown (P24)
    death_count             INTEGER NOT NULL DEFAULT 0,
    game_version            TEXT NOT NULL DEFAULT '0.1.0', -- SemVer of the build that last wrote this profile
    created_at_utc          TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%SZ', 'now')),
    updated_at_utc          TEXT NOT NULL DEFAULT (strftime('%Y-%m-%dT%H:%M:%SZ', 'now')),
    -- v6: position in the flood-pulse year, [0, 1) (SeasonCycle.NormalizedYear); NULL = profile saved before v6
    season_normalized_year  REAL CHECK (season_normalized_year IS NULL OR (season_normalized_year >= 0.0 AND season_normalized_year < 1.0)),
    -- v6: played_seconds of the last Rito das Cinzas, so its cooldown survives a reload; NULL = never used
    last_ash_rite_played_sec INTEGER
);

-- 2.2 Player Distributed Attributes (P22)
CREATE TABLE IF NOT EXISTS player_attributes (
    slot_index          INTEGER PRIMARY KEY REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    strength            INTEGER NOT NULL,
    dexterity           INTEGER NOT NULL,
    vitality            INTEGER NOT NULL,
    spirit              INTEGER NOT NULL
);

-- 2.3 Player Unlocked Skills (Tree Choices + Cross-Element Village Gifts + Same-Element Mastery)
CREATE TABLE IF NOT EXISTS player_unlocked_skills (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    skill_id            TEXT NOT NULL,
    source_type         TEXT NOT NULL CHECK (source_type IN ('skill_tree', 'village_gift', 'village_mastery')),
    tree_node_id        TEXT,
    hotbar_slot         INTEGER CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 6),
    PRIMARY KEY (slot_index, skill_id)
);

-- 2.4 Player Inventory ('Bornal' — 20 slots, stackable consumables, durability tracking — P25, P34)
CREATE TABLE IF NOT EXISTS player_inventory (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    bag_slot            INTEGER NOT NULL CHECK (bag_slot BETWEEN 0 AND 19),
    item_id             TEXT NOT NULL,
    quantity            INTEGER NOT NULL DEFAULT 1 CHECK (quantity >= 1),
    current_durability  INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (slot_index, bag_slot)
);

-- 2.5 Player Equipped Gear (3 slots: weapon, outfit, talisman — P29, P34)
CREATE TABLE IF NOT EXISTS player_equipment (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    equipment_slot      TEXT NOT NULL CHECK (equipment_slot IN ('weapon', 'outfit', 'talisman')),
    item_id             TEXT NOT NULL,
    current_durability  INTEGER NOT NULL DEFAULT 100 CHECK (current_durability >= 0),
    PRIMARY KEY (slot_index, equipment_slot)
);

-- 2.6 Player Unlocked Tools (3 exploration + combat tools — P26)
CREATE TABLE IF NOT EXISTS player_tools (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    tool_item_id        TEXT NOT NULL,         -- 'smoke_gourd', 'copaiba_lantern', 'rift_amulet'
    PRIMARY KEY (slot_index, tool_item_id)
);

-- 2.7 Zone Unlocks, Discovered Campfires & Shop Purchase Limits
CREATE TABLE IF NOT EXISTS player_unlocked_zones (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    zone_id             TEXT NOT NULL,
    PRIMARY KEY (slot_index, zone_id)
);

-- Every Fogueira de Pedra the player has rested at (added on rest, restored on load — V31)
CREATE TABLE IF NOT EXISTS player_discovered_campfires (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    campfire_id         TEXT NOT NULL,
    PRIMARY KEY (slot_index, campfire_id)
);

CREATE TABLE IF NOT EXISTS player_shop_purchases (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    shop_id             TEXT NOT NULL,
    item_id             TEXT NOT NULL,
    purchased_count     INTEGER NOT NULL DEFAULT 0 CHECK (purchased_count >= 0),
    PRIMARY KEY (slot_index, shop_id, item_id)
);

-- 2.8 Mission, Objective & Clue Progress (P31, P35)
CREATE TABLE IF NOT EXISTS player_mission_progress (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    mission_id          TEXT NOT NULL,
    status              TEXT NOT NULL CHECK (status IN ('locked', 'available', 'active', 'completed')),
    PRIMARY KEY (slot_index, mission_id)
);

CREATE TABLE IF NOT EXISTS player_objective_progress (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    objective_id        TEXT NOT NULL,
    current_count       INTEGER NOT NULL DEFAULT 0 CHECK (current_count >= 0),
    is_completed        INTEGER NOT NULL DEFAULT 0 CHECK (is_completed IN (0, 1)),
    PRIMARY KEY (slot_index, objective_id)
);

CREATE TABLE IF NOT EXISTS player_discovered_clues (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    dialogue_id         TEXT NOT NULL,
    PRIMARY KEY (slot_index, dialogue_id)
);

-- 2.9 Map pickups taken for good (D28): non-respawning Tiled `Pickup` objects, keyed '<zone_id>:<tiled object id>'
CREATE TABLE IF NOT EXISTS player_collected_pickups (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    pickup_key          TEXT NOT NULL,
    PRIMARY KEY (slot_index, pickup_key)
);

-- 2.10 Puzzle props activated by the profile
CREATE TABLE IF NOT EXISTS player_aligned_seal_stones (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    stone_key           TEXT NOT NULL,
    PRIMARY KEY (slot_index, stone_key)
);

CREATE TABLE IF NOT EXISTS player_pending_mission_rewards (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    mission_id          TEXT NOT NULL,
    PRIMARY KEY (slot_index, mission_id)
);

CREATE INDEX IF NOT EXISTS idx_save_missions_status ON player_mission_progress(slot_index, status);
CREATE INDEX IF NOT EXISTS idx_player_inventory_item ON player_inventory(slot_index, item_id);

INSERT INTO save_profiles (
    slot_index, profile_name, class_id, difficulty_id, level, current_xp,
    unspent_attribute_pts, unspent_skill_pts, current_health, current_sap,
    amber_balance, current_zone_id, last_campfire_id,
    world_x, world_y, world_z, time_of_day_hours,
    played_seconds, last_respec_played_sec, death_count, game_version,
    season_normalized_year, last_ash_rite_played_sec
) VALUES (
    1, 'Tainã', 'stone_warden', 'hard', 4, 610,
    1, 2, 150.5, 70.25,
    120, 'jaguar_village', 'campfire_jaguar_village',
    210.5, 3.25, 380.75, 19.5,
    3600, 900, 2, '0.1.0',
    0.6875, 3000
);
INSERT INTO player_attributes (slot_index, strength, dexterity, vitality, spirit) VALUES (1, 12, 4, 8, 5);
INSERT INTO player_unlocked_skills (slot_index, skill_id, source_type, tree_node_id, hotbar_slot) VALUES
    (1, 'basalt_stomp', 'skill_tree', 'stone_lv1_root', 1),
    (1, 'gift_animals_pounce', 'village_gift', NULL, NULL),
    (1, 'ridge_fissure', 'skill_tree', 'stone_lv2_a', 5);
INSERT INTO player_inventory (slot_index, bag_slot, item_id, quantity, current_durability) VALUES
    (1, 0, 'dragonblood_extract', 3, 0),
    (1, 4, 'fiber_cloak', 1, 55);
INSERT INTO player_equipment (slot_index, equipment_slot, item_id, current_durability) VALUES (1, 'weapon', 'itauba_club', 70);
INSERT INTO player_tools (slot_index, tool_item_id) VALUES (1, 'smoke_gourd');
INSERT INTO player_unlocked_zones (slot_index, zone_id) VALUES (1, 'jaguar_village'), (1, 'master_clearing');
INSERT INTO player_discovered_campfires (slot_index, campfire_id) VALUES (1, 'campfire_jaguar_village');
INSERT INTO player_shop_purchases (slot_index, shop_id, item_id, purchased_count) VALUES (1, 'shop_jaguar_village', 'fiber_cloak', 1);
INSERT INTO player_mission_progress (slot_index, mission_id, status) VALUES
    (1, 'm1_clearing', 'completed'),
    (1, 'm2_riverbank', 'active');
INSERT INTO player_objective_progress (slot_index, objective_id, current_count, is_completed) VALUES (1, 'm2_obj2', 2, 0);
INSERT INTO player_discovered_clues (slot_index, dialogue_id) VALUES (1, 'clue_m2_camp');
INSERT INTO player_collected_pickups (slot_index, pickup_key) VALUES (1, 'jaguar_village:412');
INSERT INTO player_aligned_seal_stones (slot_index, stone_key) VALUES (1, 'thorn_village:seal_stone_2');
INSERT INTO player_pending_mission_rewards (slot_index, mission_id) VALUES (1, 'm1_clearing');

PRAGMA user_version = 6;
