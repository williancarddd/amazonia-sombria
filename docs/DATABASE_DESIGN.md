# Database Architecture & Modeling Guide (SQLite)

> **Schema SQL:** [`database_schema.sql`](database_schema.sql) — **34 tables** (19 content + 15 save) and **9 indexes** (7 content + 2 save), strict FKs and CHECK constraints. Updated 2026-11-30 (save schema v8, failed missions V97).
> **Rule:** **100% English** for all C# code, database tables, columns, enums, and asset paths/IDs. Player-facing Portuguese strings (from [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md)) live only in content columns (`display_name`, `description`, `text`).

---

## 1. Two-Database Separation

1. **`Content/Data/game_data.db` (Read-Only Content DB — 19 tables, 7 indexes):**
   - Built by `tools/DataBuilder` from Part 1 of `docs/database_schema.sql` + `data/seed/*.sql`, **and committed to the repository** so a fresh clone runs. The text schema and seeds stay the source of truth (D16): regenerate after any seed or schema edit with `dotnet run --project tools/DataBuilder`. CI builds a reference copy with `--output` outside the tree and `Content.Tests/GeneratedContentTests` compares it with the committed file (`AMAZONIA_REFERENCE_CONTENT_DB`).
   - Opened read-only at boot and loaded whole into immutable `FrozenDictionary` indexes; editable without recompiling C#.
   - Stores `elements`, `items`, `classes`, `skills`, `skill_tree_nodes`, `difficulty_presets`, `zones` (6 forest zones + 1 boss arena with `is_boss_arena = 1`), `campfires`, `npcs`, `missions`, `mission_objectives`, `dialogues`, `dialogue_lines`, `shops`, `shop_inventory`, `enemies`, `enemy_loot_tables`, `level_progression`, `balance_constants`. (SQLite also keeps its internal `sqlite_sequence`.)
2. **`saves/save_profiles.db` (Writable Player Save DB — 15 tables, 2 indexes, schema v8):**
   - **Single file for all 3 profiles** (decision D4, 2026-11-24), stored in the per-user data folder (`%APPDATA%/AmazoniaSombria` on Windows, `$XDG_DATA_HOME/AmazoniaSombria` or `~/.local/share/AmazoniaSombria` on Linux), never next to the executable.
   - **The runtime schema is Part 2 of `docs/database_schema.sql`** (V32): the file is embedded in `AmazoniaSombria.Infrastructure` and `SchemaBootstrap.SplitSchemaSql` cuts it at `-- PART 2: PLAYER SAVE DATABASE` and `-- INDEXES`. There is no second copy in C#.
   - Version tracked with `PRAGMA user_version`; older files are upgraded by ordered steps (§4). Unsupported versions (1, or newer than the build) are refused and the file is kept. Opening (and upgrading) waits at most **2 s** for a lock held by another process; reads and writes keep the 30 s default.
   - Stores up to **3 profiles** (`slot_index` 1..3), `player_attributes`, `player_unlocked_skills` (with `hotbar_slot` 1..4, v7), `player_inventory` (20 slots), `player_equipment` (3 slots + durability), `player_tools`, `player_unlocked_zones`, `player_discovered_campfires`, `player_shop_purchases`, `player_mission_progress`, `player_objective_progress`, `player_discovered_clues`, `player_collected_pickups` (D28, v3), `player_aligned_seal_stones` (v4) and `player_pending_mission_rewards` (v5). `save_profiles` also keeps the flood-pulse position (`season_normalized_year`) and the last Rito das Cinzas use (`last_ash_rite_played_sec`) since v6 (V31).
   - A corrupt file (failed `integrity_check`, `SQLITE_CORRUPT`, `SQLITE_NOTADB`) is **quarantined** as `save_profiles.db.corrupt-<UTC timestamp>` and a clean file is created, with a warning on the profile screen (V29). A locked or unreadable file is left untouched (`SaveStorageException`); after such a failure at boot, every click on Play tries to open the file again. A failed **upgrade** is never treated as corruption (§4).

---

## 2. Entity-Relationship Overview

```mermaid
erDiagram
    elements ||--o{ classes : defines
    elements ||--o{ skills : powers
    items ||--o{ classes : starting_weapon
    classes ||--o{ items : required_class
    classes ||--o{ skill_tree_nodes : has
    skills ||--o{ skill_tree_nodes : unlocks
    zones ||--o{ campfires : contains
    zones ||--o{ npcs : hosts
    zones ||--o| shops : has
    shops ||--o{ shop_inventory : sells
    items ||--o{ shop_inventory : listed_in
    missions ||--o{ shop_inventory : unlocks_item
    zones ||--o{ missions : stage_for
    missions ||--o{ mission_objectives : breaks_into
    missions ||--o{ dialogues : triggers
    dialogues ||--o{ dialogue_lines : contains
    enemies ||--o{ enemy_loot_tables : drops
    items ||--o{ enemy_loot_tables : dropped_as

    save_profiles ||--|| player_attributes : has
    save_profiles ||--o{ player_unlocked_skills : owns
    save_profiles ||--o{ player_inventory : carries
    save_profiles ||--o{ player_equipment : equips
    save_profiles ||--o{ player_tools : unlocks
    save_profiles ||--o{ player_unlocked_zones : unlocks
    save_profiles ||--o{ player_discovered_campfires : rests_at
    save_profiles ||--o{ player_shop_purchases : tracks_stock
    save_profiles ||--o{ player_mission_progress : tracks
    save_profiles ||--o{ player_objective_progress : tracks
    save_profiles ||--o{ player_discovered_clues : logs
    save_profiles ||--o{ player_collected_pickups : takes
    save_profiles ||--o{ player_aligned_seal_stones : aligns
    save_profiles ||--o{ player_pending_mission_rewards : awaits
```

Save rows reference content ids **logically** (`class_id`, `item_id`, `mission_id`…): the two databases are separate files, so there is no cross-file FK. Every save child table cascades on `save_profiles` delete.

---

## 3. How Core GDD Mechanics Map to Tables

| GDD Mechanic | Implementation in SQLite |
|---|---|
| **Fixed class per profile (P16)** | `save_profiles.class_id` set once at M1 and immutable for that `slot_index` (1..3). |
| **Village Gifts & Same-Element Mastery (P2)** | `npcs.gift_skill_id` grants a cross-element skill (`source_type = 'village_gift'`). If `player.class.element_id == npc.element_id`, grant `npcs.same_element_mastery_skill_id` (`source_type = 'village_mastery'`) + 1 skill point. |
| **Bifurcated Skill Tree (P23, V61)** | `skill_tree_nodes` enforces `UNIQUE (class_id, required_level, branch_side)` with `branch_side IN ('root', 'left', 'right')`. Per class: one `'root'` node at level 1 (granted when the path is chosen at the Totem, `parent_node_id` NULL) and a free left/right choice at every **even** level 2–14, every node's parent being the class root (V61/D3; sides carry no fixed meaning, D11) — 15 nodes per class, 75 in all. `point_cost INTEGER NOT NULL DEFAULT 1 CHECK (point_cost BETWEEN 1 AND 2)`: 1 everywhere except the Grau 14 apex (2). Unlocking needs `unspent_skill_pts ≥ point_cost` and spends it. Skill points come only at even levels (`level_progression.skill_points_gained` = 1 at 2, 4, …, 14; 0 elsewhere) plus the same-element Mastery point: 8 points for the 7 choices. |
| **Free Respec with 30-min cooldown (P24)** | Check `campfires.allows_respec = 1` AND `(played_seconds - last_respec_played_sec) >= respec_cooldown_seconds` (1800). The refund is the **sum of `point_cost`** of the unlocked nodes (root included; a saved node id missing from the content counts 1), not the node count (V61). |
| **Saves (P41, D38, D39, V01, V30)** | The profile row is created on the **first** save (the class is already chosen at the Totem). A manual save needs the player near a Fogueira de Pedra (resting or F5, V01); it adds the fire to `player_discovered_campfires` and sets `last_campfire_id`. Automatic saves run every `autosave_interval_s` (60 s), on exit and right after a respawn. Every save writes the full profile snapshot in one transaction. |
| **Death respawn & degradation (P34, D12, V30)** | On death the durability loss `d' = max(0, d - ceil(death_durability_loss * items.max_durability))` and `death_count` are applied at once; after `player_death_sequence_s` the player respawns at the active campfire and the full snapshot is saved immediately, so quitting cannot bypass the penalty. |
| **Broken equipment (D12)** | An equipment item with `current_durability = 0` stays equipped but contributes **no** bonuses (`bonus_*`) until repaired. |
| **Path-bound weapons & combat range (D30/D34)** | `items.required_class_id` (weapons only, enforced by CHECK; NULL = any path) binds a weapon to one class: only that class can equip or buy it, and shops hide it from other paths. `items.combat_range` (`'melee'` or `'ranged'`, required on every weapon and NULL on non-weapons) classifies combat reach for tooltips and combat rules. Each class's `starting_weapon_id` must be wearable by that class (content test). |
| **Derived stats & combat (D11)** | `classes.power_weight_*` + `balance_constants` feed the formulas in `GDD_ESQUELETO.md` Bloco 4 and spec §8.12. No coefficient is hardcoded in C#. |
| **HD-2D spritesheets (D2)** | `enemies.sprite_asset_id`, `npcs.sprite_asset_id` and `items.world_sprite_asset_id` reference spritesheet entries (`.png` + `.json`) in `GDD_ASSETS.json`. |
| **Repair Scrolls (P34, V87)** | Consuming `repair_scroll` restores every equipped or bagged equipment stack at `current_durability = 0` to `items.max_durability`. One scroll is consumed per use. |
| **Limited Shop Stock (P30, V05)** | Compare `player_shop_purchases.purchased_count` against `shop_inventory.stock_limit`. Selling a limited item back to **the shop that lists it** lowers `purchased_count` (never below 0); the five path weapons are listed at `shop_jaguar_village` with `stock_limit` NULL (unlimited), so a sold starting weapon can always be bought back. |
| **Progressive Map Unlock — GTA-style (P6)** | Completing a mission inserts `missions.unlocks_zone_id` into `player_unlocked_zones`, removing its Root Seal. |
| **Rito das Cinzas (GDD Bloco 1, V17, V87)** | `ash_travel_scroll` (35 Âmbar) invokes the Rito and is consumed only after a successful trip. Travel is only to the campfire of an unlocked village base (`zones.is_boss_arena = 0`). The cooldown is `balance_constants.ash_rite_cooldown_s` (0 during development) measured against `save_profiles.last_ash_rite_played_sec`, so it survives a reload. |
| **Campfire recovery (V87)** | Near a Tiled campfire, remaining stationary for `campfire_recovery_delay_s` starts gradual Vitality and Seiva recovery; `campfire_recovery_duration_s` is the time to refill each pool. Both values and `campfire_recovery_radius_m` live in `balance_constants`. |
| **Level Curve 1..15 (P4/P21)** | `level_progression` tunes M1–M8 to reach ~level 10; levels 11–15 are earned via side missions and night hunts (`Breu`). |
| **Forced mission period (V03, V55, V103)** | `missions.forced_time_of_day` (`day`, `dusk`, `night`, `storm`, `mist`) imposes that period on the player's own view and encounter rules from mission start; the world clock is never held (online-ready). The period ends when the objective whose `world_behavior_json` has `time_on_complete` completes (at most one per mission); without one it lasts the whole mission. Period hours: `balance_constants.time_of_day_<period>_hour`; travel speed of the view: `time_of_day_local_blend_hours_per_s`. |
| **Night danger (P10, V54)** | `zones.night_danger_mult` (1.0 at the Clareira up to 2.2 at the Cratera): in the Breu it multiplies the **detection range** of the enemies standing in that zone (`PerceptionTuning.NightDangerRangeMultiplier`); it never scales damage. Must be > 0. |
| **Combat and boss music (V88–V89)** | Exploration is silent; no regional music cue is stored. `zones.combat_music_cue` selects the common combat track; an engaged boss may override it with `enemies.music_cue`. After the last enemy stops pursuing the player, `balance_constants.combat_music_exit_delay_s` holds the current track for 2 seconds. |
| **Hotbar (V28, V58)** | `player_unlocked_skills.hotbar_slot` (1-based, `CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 4)` since v7), the same 4 slots as `AbilitySetComponent.HotbarSize` and the HUD. |
| **Strict Item Integrity** | `items` CHECK guarantees `equipment_slot IS NOT NULL AND max_durability > 0 AND tier IS NOT NULL` exclusively when `item_type = 'equipment'` (`tier` 1..5 maps to Escalão I–V; NULL for non-equipment). `item_type = 'material'` (D28) marks gathered, sell-only items such as `timbo_vine`. |

---

## 4. Save Schema Versions and Migration Policy (V33)

`src/AmazoniaSombria.Infrastructure/Sqlite/SaveSchemaMigrations.cs` holds one step per version. A file is upgraded by running every step from its version to `SchemaBootstrap.CurrentSaveSchemaVersion` in **one transaction**, then stamping `PRAGMA user_version`; a failure leaves the file untouched.

| Step | Change |
|---|---|
| (v0) | New file: the whole of Part 2. |
| v1 | Pre-release; refused (its files were wiped by the build that introduced v2). |
| v2 → v3 | `CREATE TABLE player_collected_pickups` (D28). |
| v3 → v4 | `CREATE TABLE player_aligned_seal_stones` (puzzle stones survive a reload; an older partial puzzle restarts, a finished one stays finished). |
| v4 → v5 | `CREATE TABLE player_pending_mission_rewards` (rewards waiting for room in the Bornal). |
| v5 → v6 (V31) | `ADD COLUMN save_profiles.season_normalized_year` (REAL, NULL or [0, 1)) and `last_ash_rite_played_sec` (INTEGER, NULL = never used); `DROP COLUMN` of the always-constant or never-read columns `player_mission_progress.started_at_sec` / `completed_at_sec`, `player_tools.is_equipped_quick`, `player_unlocked_zones.unlocked_at_sec`, `player_discovered_campfires.discovered_at_sec`, `player_discovered_clues.discovered_at_sec`. |
| v6 → v7 (V58) | `player_unlocked_skills.hotbar_slot` CHECK becomes `hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 4`. SQLite cannot change a CHECK in place, so the table is renamed to `player_unlocked_skills_v6`, recreated under its final name (its stored `CREATE` text matches Part 2), copied and dropped; a skill saved in slot 5 or 6 moves to its profile's first free slot 1..4 (slot 5 before slot 6), or leaves the hotbar when none is free. |
| v7 → v8 (V97) | `player_mission_progress.failed` (`INTEGER NOT NULL DEFAULT 0`, 0 or 1) is added: a lost mission stays marked until it is taken again. No data is removed. |

Policy: a shipped step is frozen history and is never edited. A schema change edits Part 2 (what a new file gets), appends **one** step that turns the previous version into exactly that layout, bumps `CurrentSaveSchemaVersion`, and adds a fixture of the previous version to `tests/AmazoniaSombria.Infrastructure.Tests/Fixtures/` (v2–v6 exist). New columns are appended at the end of their table, so new and upgraded files have the same column order. The shape test compares tables, columns and indexes **and** the normalized `CREATE` text SQLite stores for each, so a CHECK drift between a new and an upgraded file fails.

- **Backup before data-removing steps:** a step that drops a column or a table or rewrites saved values is marked `RemovesData` (v5 → v6 and v6 → v7). Before an upgrade that runs one, the repository copies the file to `save_profiles.db.v{N}.bak` (N = the source version) under a shared lock, reading the live file with `FileShare.ReadWrite` and flushing the new copy to disk. An existing backup is never overwritten: one with the same bytes counts as the backup, otherwise the new copy gets a `-n` suffix. A failed copy stops the upgrade and keeps the file.
- **A failed upgrade is not corruption:** the file passed `integrity_check` first and the steps run in one transaction. A transient SQLite error (permission, busy, locked, no memory, read-only, I/O, disk full, cannot open) surfaces as `SaveStorageException`; any other step failure as `InvalidDataException` (this build cannot convert the file). Either way the file is left at its old version and is never quarantined.

---

## 5. JSON Columns

All JSON is parsed **once, at load** (spec §8.5); none is read in the game loop. In strict mode (DEBUG and every content test) unknown keys are rejected for `skills.effect_json` and `enemies.behavior_json` (including each `abilities` entry); in lenient mode (Release) a skill or an enemy's ability list with an error is disabled and logged, and an unknown enemy key (a misspelt optional key included, so its default applies) is logged and ignored, but a missing or invalid **required** enemy value still throws — in Release that shows the recoverable loading error screen and returns to the menu instead of crashing (V64, spec §8.4/§8.5). `items.effect_json` and `mission_objectives.world_behavior_json` validate the keys they read and their types and ranges, without rejecting extra keys (the weapon keys of `items.effect_json` belong to other readers).

### 5.1 `skills.effect_json` (`Core/Abilities/SkillEffectCatalog`, strict in DEBUG and in content tests)
The column `skills.skill_kind` (`active`, `passive`, `modifier`) decides which keys apply: active skills need a `behavior`; passive and modifier skills only take the multipliers. A **passive** applies to every skill the actor casts (tree passives, village masteries) and must not have `target_skill_ids`; a **modifier** applies only to the skills listed in its required `target_skill_ids` (V61 package A).

| Key | Meaning |
|---|---|
| `behavior` | Archetype: `area_slam`, `line_fissure`, `self_shield`, `projectile`, `dash_strike`, `stealth_veil`, `ground_zone`, `mark_target` (required for active skills). |
| `windup_s`, `active_s`, `recovery_s` | Ability timeline (required for active skills). |
| `knockback_m` | Push distance (required by `area_slam`, `line_fissure`, `projectile`, `dash_strike`). |
| `ignore_frontal_armor` | `true` = skips the armored-front reduction (required by `area_slam`, `line_fissure`). |
| `stagger_s` | Stun applied on hit (optional). |
| `half_width_m` | Lane half-width of `line_fissure`. |
| `shock_s` | Shocked status on a line hit (optional). |
| `zone_tag` | Optional tag of a `ground_zone`, read by rules and by the zone look (`ElementVfxPalette.ZoneTagStyles`; a content test requires a style for every tag in the seed). Values: `wet` — puddle look, and the only tag a line can conduct through (*Atoleiro da Cheia*, spec §8.12); `gust` — wind-whirl look of the *Dádiva das Estações*, **look only**: no rule reads it and it conducts nothing (V73, spec §8.26). An untagged seasons zone (*Névoa Cega*) looks like mist. |
| `conducts_zone_tag` | `line_fissure`: the zone tag the line electrifies (`wet` on *Estalo de Tormenta*); a content test requires a `ground_zone` skill that produces it. Conducted damage = `storm_conduct_damage_mult` × the lane's strongest final hit (V66, spec §8.12). |
| `shield_amount` | Shield size of `self_shield`. |
| `slow_ratio` | Slow magnitude of `ground_zone` (0..0.99); the strongest slow wins (V14). |
| `guaranteed_crit_when_undetected` | Crit against a target that has not detected the player. |
| `apply_marked`, `apply_weakened` | The hit applies Marked / Weakened for `skills.duration_seconds` (Dardo de Timbó, V06). |
| `sap_cost_mult`, `cooldown_mult`, `bonus_damage_mult`, `bonus_range_mult`, `bonus_area_mult`, `bonus_duration_mult`, `bonus_shield_mult`, `bonus_dash_range_m`, `bonus_stealth_crit_mult` | Passive/modifier multipliers (identity 1, or 0 for the additive ones). A value that makes skills worse (the drawback of a Grau 14 apex, e.g. `cooldown_mult` 1.10) is shown with the penalty tone. |
| `target_skill_ids` | **Modifier only, required:** non-empty array of distinct ids of existing `active` skills the modifier changes (e.g. `deep_stomp` → `["basalt_stomp"]`). Rejected on a passive. |

### 5.2 `items.effect_json`
Tools, extracts and relics are read by `Core/Definitions/ItemEffects` (`ItemEffectCatalog`, strict in DEBUG and content tests, lenient in Release: an invalid row is logged and read as no effect); weapon keys by their own readers.

| Key | Reader | Meaning |
|---|---|---|
| `vfx_profile` | `WeaponCombatProfile`, `WeaponSoundBook`, Totem preview | Weapon attack profile, VFX look and sound key (weapons). |
| `hit_weight` | `WeaponCombatProfile`, `HitStopTuning` | `light` / `medium` (default) / `heavy`: hit-stop weight (`hit_stop_light_mult`, `hit_stop_medium_mult`, `hit_stop_heavy_mult`). |
| `range_key` | `WeaponCombatProfile` | Name of the `balance_constants` row with the melee reach (e.g. `spear_attack_range_m`). |
| `projectile_speed_key`, `projectile_range_key` | `WeaponCombatProfile` | Names of the `balance_constants` rows for ranged weapons (both required on a ranged weapon). |
| `sfx` | `WeaponSoundBook` (V42) | Object with events `swing`, `launch`, `hit_target`, `hit_obstacle`, `expire`; each a list of layers `{cue, volume, pitch, min_variation, forward_m}` (`cue` must be a `SoundCatalog` id). |
| `quick_slot` | `ItemEffectCatalog` | `health` or `sap` only (anything else is rejected): the consumable used by the Q / R quick keys. Two items bound to the same slot are rejected. |
| `invisibility_s`, `cooldown_s` | `ItemEffectCatalog` → session (Cabaça de Fumaça) | Invisibility length and tool cooldown (> 0 when present). A tool with `cooldown_s` is used actively (UseTool) and **must** also have `invisibility_s`, the only active effect in v1. `ToolUsed.HidesUser` comes from this typed value. |
| `light_radius_m` | `ItemEffectCatalog` → session (Lanterna de Copaíba) | Radius of the light the carrier stands in during the Breu (9 m): a target inside it is seen at full range (V59) and a boss inside it changes form earlier (V56). |
| `dispels_mist`, `opens_zone` | `ItemEffectCatalog` → tooltips | Tooltip text only (no gameplay effect yet). `opens_zone` must name an existing zone. |

### 5.3 `enemies.behavior_json` (`EnemyBehaviorProfile`, `BossEncounterProfile`)
| Key | Meaning |
|---|---|
| `attack_range_m`, `windup_s`, `recover_s` | Attack reach and timing (required). |
| `fov_deg` | Vision cone, 1–360 (required; 150 for regular enemies, 360 for bosses). |
| `leash_radius_m` | Distance from home before the enemy gives up the chase (required). |
| `preferred_min_range_ratio` | Ranged enemies keep this fraction of their range. |
| `frontal_armor_arc_cos`, `frontal_damage_mult` | Armored front (Casca-Funda). |
| `light_mult` | Optional per-enemy override of `perception_breu_light_mult`. |
| `spawn_on_objective`, `spawn_toast_key` | Boss spawns at its `boss` objective marker, with a toast. |
| `succeeded_by` | The boss that follows in the same fight (M8: `master_kaue` → `void_anhanga`); validated to be a boss and not itself (the fight order comes from the two `boss` objectives). |
| `light_phase_lead_ratio` | Optional, 0–0.5 (V56): while the boss stands inside the light the player carries, every later phase threshold is raised by this share of health (`void_anhanga`: 0.10). Rejected without a later phase, or when a threshold plus the lead reaches 1.0. |
| `phases[]` | `id`, `enter_below_health_ratio` (first 1.0, then strictly decreasing), `pattern` (`mist_pulse`), `aggression_mult` (≥ 1), `mist_bolts`, `adds` {`enemy_id`, `count`, `spread_m`, `offset_z_m`, `patrol_radius_m`}, `toast_key`, `stage`, `form`. |
| `mist_pulse` | `damage_mult`, `push_m`, `bolt_damage_mult`, `bolt_range_m`, `bolt_speed_mult`, `bolt_spread_rad`, `initial_cooldown_mult`. |
| `abilities` (V51) | NPC ability pack (`Core/Abilities/Npc/NpcAbilityCatalog`): array of `{ "id": <archetype>, …that archetype's keys }`, no id twice, no extra key. First archetype `knockback_immunity`: `interval_s` and `duration_s` (both ≥ 0.1, `duration_s` < `interval_s`) — every `interval_s` seconds of engagement (Chase/Attack/Recover) the enemy is knockback-immune for `duration_s`. All three bosses: 15 s / 5 s (interval PROVISIONAL). Second archetype `voice_lure` (V70, "Isca de voz", `hungry_echo` only), seven required keys, all PROVISIONAL: `interval_s` (9.0, ≥ 0.1; start-to-start time between lures), `lure_duration_s` (3.0, ≥ 0.1 and < `interval_s`), `lure_offset_m` (4.0, ≥ 0; the voice comes from this far toward the player, on walkable ground), `hearing_radius_m` (18.0, ≥ 0.1 and > `lure_offset_m` + `trigger_radius_m`; the Eco only lures a player this close), `trigger_radius_m` (3.0, ≥ 0.1; a player this close to the voice springs it), `ambush_window_s` (2.0, ≥ 0.1; how long the ambush strike stays armed) and `ambush_damage_mult` (1.5, ≥ 1; damage multiplier of that one strike). It runs only in the Breu while the Eco has no target (spec §8.13). The old `mimics_voice` flag was removed and is now an unknown key. |

M8 forms (V56): `void_anhanga` enters its forms at 100% / 75% / 50% / 25% health (PROVISIONAL) with `light_phase_lead_ratio` 0.10.

### 5.4 `mission_objectives.world_behavior_json` (`MissionWorldBindings`, `MissionClock`)
| Key | Meaning |
|---|---|
| `enemies` | Roster of an `escort` (hunters) or `defend` (waves) objective. |
| `unprovoked_enemies` | `defend` only: ids from `enemies` that arrive without being provoked toward the player, so a night stalker can use its Isca de voz from the dark (Q-17, `m6_obj2` → `hungry_echo`). |
| `spawn_at_marker` | An `eliminate` objective spawns its targets at the objective marker. |
| `interact_at_marker` | A `talk` objective can only start at its marker. |
| `time_on_complete` | Period the clock runs from when this objective completes (ends the mission's forced-period hold; e.g. `m6_obj2` → `dawn`). |
| `reminder_dialogue` | Dialogue the mission's NPC plays when asked again while this objective is current (`Core/Missions/ObjectiveGuidance`); must exist, have lines and belong to the objective's mission. Replaces the old `dlg_remind_<objective>` naming convention. |
| `reminder_on_start` | `true`: the reminder also plays as soon as the objective becomes current because the previous one completed (M1 "Diálogo Pós-Totem", `m1_obj3`). |

---

## 6. `balance_constants` Groups

172 rows in `data/seed/004_balance_constants.sql`, grouped by comment headers (each new block goes at the end of the file). Every key read by code is named in `Core/Definitions/BalanceKeys` and read with the fail-fast `GetConstant`; a content test checks they all exist. Values not given by the GDD carry **PROVISIONAL** in their description.

| Group | Examples |
|---|---|
| Core coefficients (D11/D12, `GDD_ESQUELETO.md` Bloco 4) | `power_divisor`, `crit_*`, `defense_*`, `sap_*`, `dodge_*`, `jump_*`, `hit_stop_s`, `basic_attack_*`, `ash_rite_cooldown_s`, `ash_rite_channel_s` |
| Live ground layer, dirty feet, footing per material | `surface_*`, `foot_mud_*`, speed per `SurfaceMaterial` |
| Standing flora and flood pulse | `flora_*`, `season_*` |
| Status effects, props, ranged enemies (Marco 1) | `marked_damage_bonus_mult` and others |
| Stealth, escort and mini-boss (Marco 2) | `perception_*`, `escort_*`, `boss_voice_echo_scream_cd_s` |
| Weapon attacks, projectiles and hit-stop weights (D34/D35) | `ranged_*`, `spear_attack_range_m`, `hit_stop_*_mult` |
| Provocation (D36), autosave (D39), skill combos | `enemy_provoked_memory_s`, `autosave_interval_s`, `storm_conduct_*` |
| Actor activity radius (§8.20.4) and objective encounters | `actor_activity_*`, `objective_encounter_*` |
| Positional objective goals (§8.17) | `objective_reach_radius_m`, `objective_stealth_goal_radius_m`, `objective_escort_arrival_radius_m`, `objective_puzzle_align_radius_m` (3.0: distance from a seal stone to align it, also its interaction radius) |
| Mission periods (V03) | `time_of_day_{day,dawn,dusk,night,mist,storm}_hour` |
| Combat, abilities and items (2026-11-29: V04, V06, V12, V14) | `extract_cooldown_s` (3.0), `weakened_damage_mult` (0.80), `slow_move_speed_floor` (0.20), `enemy_attack_knockback_m` (0.6), `ground_zone_*` |
| Movement, perception, enemy AI and flora regrowth | `enemy_path_replan_s`, `enemy_waypoint_reach_m`, `enemy_melee_reach_pad_m`, `enemy_reengage_leash_ratio`, `perception_breu_light_mult` (0.60, V59: m_luz on a target outside every carried light); PROVISIONAL: `enemy_backstep_timeout_s`, `enemy_cornered_check_s`, `enemy_cornered_min_progress_m` |
| Enemy AI round 2 (R2-B) | `enemy_corpse_s` (3.0: a defeated body stays this long before the simulation removes it; the view fades it out); `enemy_melee_height_tolerance_m` (1.8, **PROVISIONAL**: largest vertical gap at which a melee enemy winds up and connects) |
| Static scenery collision (V41) | `world_tree_trunk_*`, `world_landmark_trunk_*`, `world_rock_blocker_*`, `world_footprint_blocker_share`, `world_plant_blocking_height_m` |
| Static scenery health classes (R2-E) | `world_landmark_health_mult` (3.0: health of a landmark tree stand-in as a multiple of a tree's), `world_tree_health_min_height_m` (2.5: catalog plants taller than this after scale get a tree's health, lower ones an undergrowth plant's) |
| Hit-stop per hit type and dialogue grace (round 4: V67, V63) | `hit_stop_medium_mult` (1.0: medium weapons and weapons without a `hit_weight`), `hit_stop_critical_mult` (1.4: a critical hit the player deals or takes, on top of the weapon weight), `hit_stop_line_strike_mult` (1.15: a player line strike that hits), `hit_stop_conduction_mult` (1.35: a conduction through a wet zone) — all read once by `Client/Presentation/Feedback/HitStopTuning`; `dialogue_advance_grace_s` (0.30, **PROVISIONAL**: real time after a dialogue opens during which Enter, Space, the interact key and clicks do not advance it; Esc still closes at once — `DialogueInputGate`) |

---

## 7. C# / MonoGame Integration Guidelines

- **Package:** `Microsoft.Data.Sqlite` (cross-platform Linux/Windows).
- **C# structure (100% English) — authoritative layout in [`ESPECIFICACAO_TECNICA.md`](ESPECIFICACAO_TECNICA.md) §5, §8.5 and §8.19:**
  - `src/AmazoniaSombria.Infrastructure/Sqlite/SqliteGameDataSource.cs` — loads `Content/Data/game_data.db` (read-only connection) into immutable `FrozenDictionary` indexes at boot.
  - `src/AmazoniaSombria.Infrastructure/Sqlite/SqliteSaveRepository.cs` — one transaction per operation (`CreateProfile`, `SaveSnapshot`, `Load`, `ListSlots`, `DeleteSlot`), quarantine of corrupt files; `journal_mode = DELETE`, `synchronous = FULL`.
  - `src/AmazoniaSombria.Infrastructure/Sqlite/SchemaBootstrap.cs` + `SaveSchemaMigrations.cs` — schema from the embedded `docs/database_schema.sql`, ordered upgrade steps.
  - `src/AmazoniaSombria.Core/Session/SaveService.cs` — the single save entry point (triggers `Campfire`, `SessionEnd`, `Interval`, `Respawn`).
  - `src/AmazoniaSombria.Core/Definitions/` — strongly typed immutable records (`ClassDefinition`, `SkillDefinition`, `ItemDefinition`, `MissionDefinition`, ...) and `BalanceKeys`; `Core/Session/SessionSnapshot` for saves.
