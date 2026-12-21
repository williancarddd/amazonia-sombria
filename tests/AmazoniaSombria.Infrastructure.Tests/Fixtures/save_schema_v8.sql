-- Save file fixture: schema v8 (Part 2 before the v9 hotbar step) with one profile in slot 1.
PRAGMA foreign_keys = OFF;
BEGIN TRANSACTION;
CREATE TABLE player_aligned_seal_stones (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    stone_key           TEXT NOT NULL,
    PRIMARY KEY (slot_index, stone_key)
);
INSERT INTO "player_aligned_seal_stones" VALUES(1,'thorn_village:seal_stone_2');
CREATE TABLE player_attributes (
    slot_index          INTEGER PRIMARY KEY REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    strength            INTEGER NOT NULL,
    dexterity           INTEGER NOT NULL,
    vitality            INTEGER NOT NULL,
    spirit              INTEGER NOT NULL
);
INSERT INTO "player_attributes" VALUES(1,12,4,8,5);
CREATE TABLE player_collected_pickups (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    pickup_key          TEXT NOT NULL,
    PRIMARY KEY (slot_index, pickup_key)
);
INSERT INTO "player_collected_pickups" VALUES(1,'jaguar_village:412');
CREATE TABLE player_discovered_campfires (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    campfire_id         TEXT NOT NULL,
    PRIMARY KEY (slot_index, campfire_id)
);
INSERT INTO "player_discovered_campfires" VALUES(1,'campfire_jaguar_village');
CREATE TABLE player_discovered_clues (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    dialogue_id         TEXT NOT NULL,
    PRIMARY KEY (slot_index, dialogue_id)
);
INSERT INTO "player_discovered_clues" VALUES(1,'clue_m2_camp');
CREATE TABLE player_equipment (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    equipment_slot      TEXT NOT NULL CHECK (equipment_slot IN ('weapon', 'outfit', 'talisman')),
    item_id             TEXT NOT NULL,
    current_durability  INTEGER NOT NULL DEFAULT 100 CHECK (current_durability >= 0),
    PRIMARY KEY (slot_index, equipment_slot)
);
INSERT INTO "player_equipment" VALUES(1,'weapon','itauba_club',70);
CREATE TABLE player_inventory (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    bag_slot            INTEGER NOT NULL CHECK (bag_slot BETWEEN 0 AND 19),
    item_id             TEXT NOT NULL,
    quantity            INTEGER NOT NULL DEFAULT 1 CHECK (quantity >= 1),
    current_durability  INTEGER NOT NULL DEFAULT 0,
    PRIMARY KEY (slot_index, bag_slot)
);
INSERT INTO "player_inventory" VALUES(1,0,'dragonblood_extract',3,0);
INSERT INTO "player_inventory" VALUES(1,4,'fiber_cloak',1,55);
CREATE TABLE player_mission_progress (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    mission_id          TEXT NOT NULL,
    status              TEXT NOT NULL CHECK (status IN ('locked', 'available', 'active', 'completed')), failed INTEGER NOT NULL DEFAULT 0 CHECK (failed IN (0, 1)),
    PRIMARY KEY (slot_index, mission_id)
);
INSERT INTO "player_mission_progress" VALUES(1,'m1_clearing','completed',0);
INSERT INTO "player_mission_progress" VALUES(1,'m2_riverbank','active',0);
CREATE TABLE player_objective_progress (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    objective_id        TEXT NOT NULL,
    current_count       INTEGER NOT NULL DEFAULT 0 CHECK (current_count >= 0),
    is_completed        INTEGER NOT NULL DEFAULT 0 CHECK (is_completed IN (0, 1)),
    PRIMARY KEY (slot_index, objective_id)
);
INSERT INTO "player_objective_progress" VALUES(1,'m2_obj2',2,0);
CREATE TABLE player_pending_mission_rewards (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    mission_id          TEXT NOT NULL,
    PRIMARY KEY (slot_index, mission_id)
);
INSERT INTO "player_pending_mission_rewards" VALUES(1,'m1_clearing');
CREATE TABLE player_shop_purchases (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    shop_id             TEXT NOT NULL,
    item_id             TEXT NOT NULL,
    purchased_count     INTEGER NOT NULL DEFAULT 0 CHECK (purchased_count >= 0),
    PRIMARY KEY (slot_index, shop_id, item_id)
);
INSERT INTO "player_shop_purchases" VALUES(1,'shop_jaguar_village','fiber_cloak',1);
CREATE TABLE player_tools (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    tool_item_id        TEXT NOT NULL,         -- 'smoke_gourd', 'copaiba_lantern', 'rift_amulet'
    PRIMARY KEY (slot_index, tool_item_id)
);
INSERT INTO "player_tools" VALUES(1,'smoke_gourd');
CREATE TABLE player_unlocked_skills (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    skill_id            TEXT NOT NULL,
    source_type         TEXT NOT NULL CHECK (source_type IN ('skill_tree', 'village_gift', 'village_mastery')),
    tree_node_id        TEXT,
    -- v7: 1-based keyboard hotbar slot, 4 slots (V28/V58); NULL = unlocked but not on the hotbar
    hotbar_slot         INTEGER CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 4),
    PRIMARY KEY (slot_index, skill_id)
);
INSERT INTO "player_unlocked_skills" VALUES(1,'basalt_stomp','skill_tree','stone_lv1_root',1);
INSERT INTO "player_unlocked_skills" VALUES(1,'gift_animals_pounce','village_gift',NULL,NULL);
INSERT INTO "player_unlocked_skills" VALUES(1,'ridge_fissure','skill_tree','stone_lv2_a',2);
CREATE TABLE player_unlocked_zones (
    slot_index          INTEGER NOT NULL REFERENCES save_profiles(slot_index) ON DELETE CASCADE,
    zone_id             TEXT NOT NULL,
    PRIMARY KEY (slot_index, zone_id)
);
INSERT INTO "player_unlocked_zones" VALUES(1,'jaguar_village');
INSERT INTO "player_unlocked_zones" VALUES(1,'master_clearing');
CREATE TABLE save_profiles (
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
INSERT INTO "save_profiles" VALUES(1,'Tainã','stone_warden','hard',4,610,1,2,150.5,70.25,120,'jaguar_village','campfire_jaguar_village',210.5,3.25,380.75,19.5,3600,900,2,'0.1.0','2026-12-01T01:42:18Z','2026-12-01T01:42:18Z',0.6875,3000);
CREATE INDEX idx_save_missions_status ON player_mission_progress(slot_index, status);
CREATE INDEX idx_player_inventory_item ON player_inventory(slot_index, item_id);
COMMIT;
PRAGMA foreign_keys = ON;
PRAGMA user_version = 8;
