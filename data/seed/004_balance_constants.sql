-- Balance constants (D11/D12 — authoritative coefficients from GDD_ESQUELETO.md Bloco 4)
INSERT INTO balance_constants (id, value, unit, description) VALUES
('hp_per_vitality',        10.0,  'points',            'Maximum Vitality gained per point of Vitality'),
('hp_per_level',           10.0,  'points',            'Maximum Vitality gained automatically per Grau above 1'),
('sap_per_spirit',          5.0,  'points',            'Maximum Sap gained per point of Spirit'),
('sap_regen_base',          4.0,  'per_second',        'Base Sap regeneration per second'),
('sap_regen_per_spirit',    0.2,  'per_second',        'Additional Sap regeneration per second per Spirit'),
('sap_regen_delay_s',       0.5,  'seconds',           'Pause before Sap regeneration resumes after spending Sap'),
('campfire_recovery_delay_s', 5.0, 'seconds', 'Stationary time beside a base campfire before gradual Vitality and Sap recovery begins'),
('campfire_recovery_duration_s', 10.0, 'seconds', 'Time to restore Vitality and Sap to maximum after campfire recovery begins'),
('campfire_recovery_radius_m', 3.5, 'meters', 'Maximum distance from a base campfire for stationary recovery'),
('power_divisor',          50.0,  'points',            'Divisor k in outgoing damage formula (1 + POW / k)'),
('crit_base',               0.05, 'ratio',             'Base critical strike chance c0'),
('crit_per_dexterity',      0.004,'ratio',             'Additional critical chance per point of Dexterity c1'),
('crit_max',                0.40, 'ratio',             'Maximum non-guaranteed critical chance c_max'),
('crit_multiplier',         1.5,  'ratio',             'Default critical damage multiplier M'),
('defense_per_vitality',    0.5,  'points',            'Defense gained per point of Vitality'),
('defense_constant',       50.0,  'points',            'Half-damage defense constant K in K / (K + DEF)'),
('dodge_distance_m',        4.0,  'meters',            'Horizontal dodge distance'),
('dodge_duration_s',        0.30, 'seconds',           'Total dodge travel duration'),
('dodge_iframes_s',         0.20, 'seconds',           'Invulnerability window at start of dodge'),
('dodge_cooldown_s',        1.05, 'seconds',           'Cooldown between dodges'),
('jump_distance_m',         3.5,  'meters',            'Horizontal distance covered by a directional leap arc'),
('jump_height_m',           1.65, 'meters',            'Peak vertical height above terrain during a leap arc'),
('jump_duration_s',         0.48, 'seconds',           'Total airtime of a directional leap arc'),
('jump_cooldown_s',         1.00, 'seconds',           'Cooldown between leaps'),
('basic_attack_damage',    14.0,  'points',            'Base damage of the basic attack before offense/defense scaling'),
('basic_attack_range_m',    2.6,  'meters',            'Basic attack reach, added to the target collision radius'),
('basic_attack_arc_cos',    0.25, 'ratio',             'Minimum cosine between aim and target direction for a basic attack hit (~151 degree frontal arc)'),
('basic_attack_knockback_m',0.0,  'meters',            'Default basic attacks do not displace the target actor'),
('basic_attack_windup_s',   0.15, 'seconds',           'Delay between basic attack input and hit resolution; the impact frame is synced to it (I-18)'),
('basic_attack_cooldown_s', 0.42, 'seconds',           'Minimum interval between basic attack inputs (includes the windup)'),
('attack_speed_per_dexterity', 0.005, 'ratio',         'Basic attack speed bonus per point of Dexterity (+0.5% per point)'),
('max_attack_speed_mult',      2.0,   'multiplier',    'Upper cap on total basic attack speed multiplier (preserves animation and hit-stop clarity)'),
('player_death_sequence_s', 2.0,  'seconds',           'Death animation time before respawning at the last campfire (P34)'),
('player_move_speed_mps',      6.0,  'meters_per_second', 'Base run speed shared by all classes (P19)'),
('hit_stop_s',                 0.05, 'seconds',           'Real-time impact freeze duration (P45)'),
('consumable_heal_duration_s', 3.0,  'seconds',           'Gradual recovery duration for extracts and broths (R-4)'),
('respec_cooldown_seconds', 1800.0,  'seconds',           'Cooldown between Rito da Muda respecs (30 minutes, R-7)'),
('ash_rite_cooldown_s',       60.0, 'seconds',           'Cooldown between Rito das Cinzas village-base teleports'),
('ash_rite_channel_s',         0.0,  'seconds',           'Channeling time before Rito das Cinzas teleports (0 = instant during development)'),
('water_wade_max_depth_m',      0.9,  'meters',            'Deepest water the player can wade; deeper water blocks like a wall (GDD Bloco 1)'),
('pickup_respawn_s',          600.0, 'seconds',           'Time before a regrowing map pickup (herbs) can be gathered again (D28)'),
('pickup_collect_min_s',        3.0, 'seconds',           'Minimum random channeling time to gather a world pickup item (excludes boss drops)'),
('pickup_collect_max_s',        6.0, 'seconds',           'Maximum random channeling time to gather a world pickup item (excludes boss drops)');

-- Live ground layer (Core/World/SurfaceState): decay rates are normalised units per second,
-- where 1.0 empties a full channel in one second.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('surface_wetness_decay_per_s',    0.012,  'per_second', 'Ground wetness dry-out rate; full wetness clears in about 83 s'),
('surface_mud_decay_per_s',        0.004,  'per_second', 'Tracked-in mud weathering rate; a full mud track clears in about 4 min'),
('surface_trample_decay_per_s',    0.0025, 'per_second', 'Ground cover recovery rate after being flattened; full trample clears in about 6.5 min'),
('surface_scar_decay_per_s',       0.0,    'per_second', 'Burn and dug-ground fade rate; zero keeps scars for the whole session'),
('surface_mud_wetness_threshold',  0.45,   'ratio',      'Combined wetness/mud level at which dry ground is classified as Mud'),
('surface_trail_wear_threshold',   0.45,   'ratio',      'Trail wear at which ground cover is classified as bare Dirt'),
('surface_step_trample_gain',      0.14,   'ratio',      'Trample added to the ground by one footstep at walking pace'),
('surface_step_trample_radius_m',  0.60,   'meters',     'Radius over which one footstep spreads its trample; must span at least one 0.5 m cell so repeated passes accumulate instead of depending on sub-cell alignment'),
('surface_step_wetness_gain',      0.30,   'ratio',      'Wetness added to the ground by one footstep taken in water or mud'),
('surface_step_wetness_radius_m',  0.55,   'meters',     'Radius over which a footstep in water or mud spreads wetness');

-- Dirty feet (Core/World/FootMudTracker): mud picked up in water or mud and dropped again on drier ground.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('foot_mud_pickup_per_step',   0.45, 'ratio',  'Share of the remaining clean capacity a boot picks up per step taken in water or mud'),
('foot_mud_deposit_fraction',  0.18, 'ratio',  'Share of the carried mud left on the ground per step on drier ground; about twenty steps clean a boot'),
('foot_mud_deposit_radius_m',  0.80, 'meters', 'Radius over which a step spreads the mud it drops; wide enough that a bilinear read of the grid sees the smear rather than averaging it away'),
('foot_mud_min_visible',       0.05, 'ratio',  'Carried mud below this counts as clean: no deposit and no print');

-- Footing per ground material (Core/World/SurfaceSpeedProfile). A trail packed hard by traffic beats
-- untouched litter, so the path the player wears in is worth following.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('surface_speed_forest_floor', 1.00, 'ratio', 'Movement speed multiplier on damp leaf litter'),
('surface_speed_dirt',         1.06, 'ratio', 'Movement speed multiplier on a packed bare trail'),
('surface_speed_mud',          0.62, 'ratio', 'Movement speed multiplier in mud'),
('surface_speed_stone',        1.00, 'ratio', 'Movement speed multiplier on rock'),
('surface_speed_wood',         1.02, 'ratio', 'Movement speed multiplier on boards and logs'),
('surface_speed_water',        1.00, 'ratio', 'Movement speed multiplier in open water (no slowdown)'),
('surface_speed_grass',        0.96, 'ratio', 'Movement speed multiplier through clearing growth'),
('surface_speed_shallow_water',1.00, 'ratio', 'Movement speed multiplier in the ankle-deep margin (no slowdown)'),
('surface_speed_riverbed',     0.92, 'ratio', 'Movement speed multiplier on sand and gravel'),
('surface_speed_ash',          0.88, 'ratio', 'Movement speed multiplier on crater ash');

-- Standing flora (Core/World/FloraRegistry): damage walks a plant down, time walks it back up.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('flora_scarred_at_health_fraction', 0.60,  'ratio',   'Health share below which a trunk reads as wounded but still stands'),
('flora_scar_heal_s',                120.0, 'seconds', 'Time an unfinished wound takes to close over back to intact'),
('flora_broken_to_sprout_s',         240.0, 'seconds', 'Time a felled stump lies before its first shoot'),
('flora_sprout_to_sapling_s',        180.0, 'seconds', 'Time a shoot takes to reach sapling size'),
('flora_sapling_to_intact_s',        300.0, 'seconds', 'Time a sapling takes to reach full size again');
INSERT INTO balance_constants (id, value, unit, description) VALUES
('flora_tree_health',         220.0, 'points', 'Health of a scale-1 forest tree before it is felled; each tree scales it by its size'),
('flora_undergrowth_health',   28.0, 'points', 'Health of a bush or fern');

-- Global flood pulse (Core/World/SeasonCycle): Cheia, Vazante, Estio and Tormenta run worldwide.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('season_length_s',             900.0, 'seconds',    'Length of one season; a full four-season year is four times this'),
('season_water_amplitude_m',      0.55,'meters',     'Water level swing either side of the base level; peak to trough is twice this'),
('season_rain_wetness_per_s',    0.05, 'per_second', 'Ground wetness written per second at full downpour during Tormenta');

-- Combat status effects, destructible props and ranged enemies (Marco 1)
INSERT INTO balance_constants (id, value, unit, description) VALUES
('marked_damage_bonus_mult',      1.20, 'ratio',             'Outgoing damage multiplier against targets afflicted by the Marked status effect'),
('training_post_max_health',     60.0,  'points',            'Default health of an M1 destructible training post prop when max_health is omitted on the map'),
('enemy_projectile_speed_mps',   11.0,  'meters_per_second', 'Horizontal travel speed of ranged enemy projectiles'),
('enemy_projectile_hit_radius_m', 0.55, 'meters',            'Horizontal collision radius for ranged enemy projectiles');

-- Stealth perception, escort and mini-boss tuning (Marco 2)
INSERT INTO balance_constants (id, value, unit, description) VALUES
('stealth_awareness_fill_rate',    0.85, 'per_second',        'Rate at which an enemy awareness meter fills while spotting the player'),
('stealth_awareness_decay_rate',   0.45, 'per_second',        'Rate at which an enemy awareness meter decays while the player is hidden'),
('stealth_cover_reveal_dist_m',    2.4,  'meters',            'Distance within which an enemy detects a player hiding inside cover'),
('cover_reveal_after_action_s',    2.0,  'seconds',           'Time a player inside cover stays visible after attacking, casting or being hit (V98)'),
('boss_respawn_s',                60.0,  'seconds',           'Time a fallen boss body lies before the boss returns to its arena (V102)'),
('boss_loot_chance',               0.6,  'ratio',             'Chance a boss rematch leaves forest items on the body (V102, provisional)'),
('boss_loot_max_stacks',           3.0,  'items',             'Most different items one boss rematch drop holds (V102, provisional)'),
('boss_loot_max_quantity',         2.0,  'items',             'Most units of each item in a boss rematch drop (V102, provisional)'),
('escort_max_health',            360.0,  'points',            'Maximum Vitality of an escorted villager ally'),
('escort_wave_interval_s',         12.0,  'seconds',           'Interval between random hostile reinforcements during the M3 escort'),
('escort_wave_max_alive',           2.0,  'actors',            'Maximum living hostile reinforcements hunting the M3 escort'),
('escort_wave_min_radius_m',         6.0,  'meters',            'Minimum distance from the M3 escort where reinforcements spawn'),
('escort_wave_max_radius_m',         8.0,  'meters',            'Maximum distance from the M3 escort where reinforcements spawn'),
('escort_death_animation_s',         0.85, 'seconds',           'Time the M3 collector death animation plays before mission restart'),
('escort_hurt_animation_s',          0.5,  'seconds',           'Duration of the M3 collector hurt animation after taking damage'),
('escort_follow_speed_mps',        5.2,  'meters_per_second', 'Run speed of an escorted ally following the protagonist'),
('boss_voice_echo_scream_cd_s',    5.5,  'seconds',           'Cooldown between Voice Echo radial mist shockwave pulses'),
('boss_voice_echo_scream_radius_m', 5.2, 'meters',            'Radius of the Voice Echo radial mist shockwave pulse');

-- Differentiated weapon basic attacks, player projectiles, and weapon hit-stop weights (D34/D35)
INSERT INTO balance_constants (id, value, unit, description) VALUES
('ranged_blowgun_speed_mps',      20.0,  'meters_per_second', 'Travel speed of blowgun thorn darts launched by ranged basic attacks'),
('ranged_blowgun_range_m',         8.5,  'meters',            'Maximum travel distance of blowgun thorn darts'),
('ranged_staff_speed_mps',        15.5,  'meters_per_second', 'Travel speed of storm bolts launched by ranged staff basic attacks'),
('ranged_staff_range_m',           9.0,  'meters',            'Maximum travel distance of storm staff bolts'),
('player_projectile_hit_radius_m', 0.42, 'meters',            'Horizontal collision radius for player basic-attack projectiles'),
('spear_attack_range_m',           3.4,  'meters',            'Extended melee reach for thrusting spear basic attacks'),
('hit_stop_light_mult',            0.55, 'ratio',             'Hit-stop duration multiplier for fast light weapons (claws, obsidian blade)'),
('hit_stop_heavy_mult',            1.35, 'ratio',             'Hit-stop duration multiplier for heavy weapons (itauba club, basalt maul)');

-- Enemy provocation on hit (D36)
INSERT INTO balance_constants (id, value, unit, description) VALUES
('enemy_provoked_memory_s',        4.0,  'seconds',           'Seconds an enemy hit by the player keeps chasing it even outside its vision cone or detection radius');

-- Periodic autosave (D39)
INSERT INTO balance_constants (id, value, unit, description) VALUES
('autosave_interval_s',           60.0,  'seconds',           'Play time between automatic background saves of the current profile');

-- Skill elemental combos
INSERT INTO balance_constants (id, value, unit, description) VALUES
('storm_conduct_damage_mult',      0.55, 'ratio',             'Damage multiplier propagated across a wet ground zone when struck by a conducting lightning skill'),
('storm_conduct_stun_s',           0.45, 'seconds',           'Micro-stun duration applied to enemies electrified inside a conducted wet zone'),
('storm_conduct_shock_s',          1.25, 'seconds',           'Shocked status visual/effect duration applied to enemies inside a conducted wet zone');

-- Actor simulation radius and exit hysteresis (technical specification §8.20.4).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('actor_activity_radius_m',       96.0,  'meters',            'Radius around the player in which dormant actors resume simulation'),
('actor_activity_hysteresis_m',   16.0,  'meters',            'Extra radius an active actor can travel beyond the activation radius before going dormant');

-- Objective encounter placement and activation.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('objective_encounter_activation_radius_m', 12.0, 'meters', 'Distance from the objective marker at which a marker encounter or defense wave is triggered'),
('objective_encounter_spawn_radius_m',    10.0, 'meters', 'Preferred distance from the objective marker for enemy arrivals');

-- Positional objective goals (§8.17): one radius per objective type, decided in Core/Missions.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('objective_reach_radius_m',           3.2,  'meters', 'Distance from a reach objective marker at which the player counts as arrived'),
('objective_stealth_goal_radius_m',    4.6,  'meters', 'Distance from a stealth objective marker at which the player passes, if no enemy is engaged'),
('objective_escort_arrival_radius_m', 12.0,  'meters', 'Distance from the escort destination at which the escorted ally counts as delivered');

-- Mission periods on the player's local clock (V03, V104): hour each forced_time_of_day / time_on_complete period shows.
-- The world clock is never held; the view travels to the period at time_of_day_local_blend_hours_per_s.
-- Each hour must fall in its period's DayPhase of the TimeOfDay palette (content test).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('time_of_day_day_hour',    10.5, 'hours', 'Clock hour of the day period (Hora Clara)'),
('time_of_day_dawn_hour',    6.0, 'hours', 'Clock hour of the dawn period restored after a night mission (Hora Clara / Abertura)'),
('time_of_day_dusk_hour',   19.5, 'hours', 'Clock hour of the dusk period, middle of the Dusk phase (Boca da Noite)'),
('time_of_day_night_hour',  23.0, 'hours', 'Clock hour of the night period (Breu)'),
('time_of_day_mist_hour',    7.5, 'hours', 'Clock hour of the mist period (Bruma-Fria mission)'),
('time_of_day_storm_hour',  15.5, 'hours', 'Clock hour of the storm period (Tormenta mission)'),
('time_of_day_local_blend_hours_per_s', 4.0, 'hours_per_second', 'How fast the view travels to a mission period and back to the world clock (clock hours per real second)');

-- Combat, abilities and items (fix workstream W3, 2026-11-29). Rows marked "mirrors" move a value that was a C#
-- literal into the database unchanged; the others are new rules decided by the owner (V04, V06, V12, V14).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('extract_cooldown_s',                  3.0,  'seconds', 'Shared cooldown between extract uses so gradual heals never stack in parallel (V04; equals the 3 s heal, R-4)'),
('weakened_damage_mult',                0.80, 'ratio',   'Outgoing damage multiplier of an actor afflicted by Weakened (Dardo de Timbó, V06; mirrors the +20 % of Marked)'),
('slow_move_speed_floor',               0.20, 'ratio',   'Lowest movement multiplier any slow can impose; the strongest slow wins and slows never multiply (V14)'),
('skill_min_line_range_m',              1.5,  'meters',  'Shortest lane of a line or projectile skill when the cursor is close to the caster (mirrors a C# constant)'),
('skill_min_dash_distance_m',           1.2,  'meters',  'Shortest dash of a dash_strike skill when the cursor is close to the caster (mirrors a C# constant)'),
('skill_projectile_hit_radius_m',       0.45, 'meters',  'Half-width added to the target radius when a projectile skill picks its target (mirrors a C# literal)'),
('ground_zone_refresh_interval_s',      0.15, 'seconds', 'Interval at which a ground zone re-applies its slow to hostiles inside it (mirrors a C# constant)'),
('ground_zone_slow_linger_s',           0.45, 'seconds', 'Slow duration each ground-zone refresh applies, so the slow fades shortly after leaving (mirrors a C# constant)'),
('ground_zone_initial_slow_s',          0.55, 'seconds', 'Slow duration applied by the landing of a ground zone (mirrors a C# literal)'),
('basic_attack_ranged_knockback_mult',  0.55, 'ratio',   'Share of basic_attack_knockback_m carried by ranged basic-attack projectiles (mirrors a C# literal)'),
('hit_stop_ranged_basic_mult',          0.25, 'ratio',   'Hit-stop multiplier of ranged basic-attack hits so ranged paths do not stall while kiting (mirrors a C# literal)'),
('enemy_attack_knockback_m',            0.0,  'meters',  'Default enemy melee attacks and projectiles do not displace the player or escort');

-- Movement, perception, enemy AI and flora regrowth tuning (Core/Movement, Core/Perception, Core/AI, Core/World/FloraRegistry).
-- Values marked PROVISIONAL are not in the GDD: they keep the AI rules working until a playtest tunes them.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('player_sprint_mult',               1.45, 'ratio',             'Run speed multiplier while sprinting'),
('steep_slope_slide_speed_mps',      4.5,  'meters_per_second', 'Downhill slide speed added while standing on a slope steeper than 45 degrees'),
('uphill_min_speed_mult',            0.35, 'ratio',             'Speed share left walking up a 45 degree slope; full speed up to 35 degrees'),
('perception_crouch_range_mult',     0.65, 'ratio',             'Enemy sight range multiplier (m_postura) while the player hides in cover without sprinting'),
('perception_sprint_range_mult',     1.35, 'ratio',             'Enemy sight range multiplier (m_postura) while the player sprints'),
('perception_breu_light_mult',       0.60, 'ratio',             'Enemy sight range multiplier (m_luz) in the Breu on a target outside every carried light (V59); the Lanterna de Copaíba lights its bearer, who is seen at full range'),
('perception_eye_height_m',          1.25, 'meters',            'Height of an observer eye above its feet for the line of sight (h_olho)'),
('perception_chest_height_m',        1.25, 'meters',            'Height of a target chest above its feet for the line of sight (h_peito)'),
('enemy_idle_before_patrol_s',       1.0,  'seconds',           'Pause at a patrol point before walking to the next one'),
('enemy_patrol_speed_mult',          0.6,  'ratio',             'Move speed share of an enemy walking its patrol'),
('enemy_alert_speed_mult',           0.8,  'ratio',             'Move speed share of an alerted enemy investigating the last known position'),
('enemy_backstep_speed_mult',        0.75, 'ratio',             'Move speed share of a ranged enemy stepping back from a target inside its preferred minimum range'),
('enemy_return_speed_mult',          0.85, 'ratio',             'Move speed share of an enemy walking back home after losing its target'),
('enemy_waypoint_reach_m',           0.4,  'meters',            'Distance at which an enemy counts a patrol point or route waypoint as reached'),
('enemy_alert_reach_m',              0.6,  'meters',            'Distance at which an alerted enemy stops at the last known position'),
('enemy_home_reach_m',               0.5,  'meters',            'Distance at which a returning enemy counts as home'),
('enemy_reengage_leash_ratio',       0.75, 'ratio',             'Share of the leash radius inside which a returning enemy chases a target it sees again'),
('enemy_alert_hold_s',               2.0,  'seconds',           'Time an alerted enemy investigates before walking home'),
('enemy_backstep_timeout_s',         1.5,  'seconds',           'PROVISIONAL: longest a ranged enemy backs off before it fires point-blank instead'),
('enemy_cornered_check_s',           0.35, 'seconds',           'PROVISIONAL: window over which a backing-off ranged enemy must make progress'),
('enemy_cornered_min_progress_m',    0.25, 'meters',            'PROVISIONAL: distance a backing-off ranged enemy must cover per window, or it counts as cornered and attacks'),
('enemy_path_replan_s',              0.4,  'seconds',           'Interval between path replans of a chasing, investigating or returning enemy (spec 8.9: 0.25-0.5 s)'),
('enemy_melee_reach_pad_m',          0.8,  'meters',            'Extra horizontal reach of an enemy melee strike beyond its attack range; the telegraph ring uses it too'),
('enemy_fast_lunge_m',               1.15, 'meters',            'Distance a fast enemy lunges toward its target as the strike lands; the telegraph ring includes it'),
('enemy_projectile_range_bonus_m',   3.0,  'meters',            'Travel distance of a ranged enemy projectile beyond the enemy attack range'),
('enemy_projectile_min_range_m',     9.0,  'meters',            'Shortest travel distance of a ranged enemy projectile'),
('escort_hunter_detection_bonus_m', 12.0,  'meters',            'Extra sight range of an enemy hunting the M3 escort'),
('flora_sapling_health_fraction',    0.55, 'ratio',             'Share of full health a felled plant has again on reaching the sapling stage'),
('flora_sprout_health_fraction',     0.20, 'ratio',             'Share of full health a felled plant has again on reaching the sprout stage');

-- Static scenery collision (Client/World/SceneryCollisionProfile, R7-16/V41): blockers of trunks, rocks and footprints.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('world_tree_trunk_radius_m',      0.36, 'meters', 'Trunk blocker radius of a scale-1 forest tree from the reusable nature pack'),
('world_tree_trunk_height_m',      3.8,  'meters', 'Trunk blocker height of a scale-1 forest tree from the reusable nature pack'),
('world_landmark_trunk_radius_m',  0.95, 'meters', 'Trunk blocker radius of a scale-1 landmark tree standing in for a missing model'),
('world_landmark_trunk_height_m',  5.2,  'meters', 'Trunk blocker height of a scale-1 landmark tree standing in for a missing model'),
('world_rock_blocker_width_share', 0.35, 'ratio',  'Rock blocker radius as a share of the rock model width'),
('world_rock_blocker_height_share',0.75, 'ratio',  'Rock blocker height as a share of the rock model height'),
('world_rock_blocker_min_height_m',0.7,  'meters', 'Lowest blocker height of a rock'),
('world_footprint_blocker_share',  0.4,  'ratio',  'Blocker radius of catalog plants and structures as a share of their ground footprint extent'),
('world_plant_blocking_height_m',  1.5,  'meters', 'Catalog plants taller than this (after scale) block movement with their ground footprint');

-- Mission objective goals (R2-C, R4-08 remainder): a seal stone of a puzzle objective is aligned from beside it
-- (Core/Missions/ObjectiveGoals + PuzzleObjectiveHandler); the same radius is its interaction radius.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('objective_puzzle_align_radius_m',    3.0,  'meters', 'Distance from a seal stone at which the player can align it for a puzzle objective');

-- Enemy AI round 2 (Core/AI, R2-B): corpse time owned by the simulation and the melee height reach (W4 review).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('enemy_corpse_s',                  3.0,  'seconds', 'Time a defeated enemy body stays before the simulation removes it; the view fades it out over the end of this time'),
('enemy_melee_height_tolerance_m',  1.8,  'meters',  'PROVISIONAL: largest vertical gap between an enemy and its target feet at which a melee strike still connects (about one body height); a target on a ledge or bridge beyond it is out of reach');

-- R2-E (W8 review N9): health classes of the static scenery (Client/World/SceneryCollisionProfile).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('world_landmark_health_mult',     3.0,  'ratio',  'Health of a landmark tree standing in for a missing model, as a multiple of a forest tree health'),
('world_tree_health_min_height_m', 2.5,  'meters', 'Catalog plants taller than this (after scale) have a forest tree health; lower ones an undergrowth plant health');

-- R4-B round 4 (V63, V67): hit-stop scale per hit type (Client/Presentation/Feedback/HitStopTuning, CombatFeel; today's
-- values, moved out of C#) and the dialogue advance grace (Client/Scenes/Gameplay/DialogueInputGate).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('hit_stop_medium_mult',        1.0,  'ratio',   'Hit-stop duration multiplier for medium weapons and weapons without a hit_weight'),
('hit_stop_critical_mult',      1.4,  'ratio',   'Hit-stop multiplier of a critical hit the player deals or takes, on top of the weapon weight'),
('hit_stop_line_strike_mult',   1.15, 'ratio',   'Hit-stop multiplier of a player line strike (line_fissure) that hits at least one target'),
('hit_stop_conduction_mult',    1.35, 'ratio',   'Hit-stop multiplier of a player line strike conducting through a wet zone'),
('dialogue_advance_grace_s',    0.30, 'seconds', 'PROVISIONAL: real time after a dialogue opens during which Enter, Space, the interact key and clicks do not advance it, so a key pressed for something else never skips an unseen line; Esc still closes at once (V63)');

-- V88 (Q-23): keep combat music for the owner-approved 2 seconds after the last pursuit ends.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('combat_music_exit_delay_s', 2.0, 'seconds', 'Real time to keep the current combat or boss music after no enemy is pursuing the player (V88)');

-- Balance audit remediation: universal STR secondary bonus, VIT shield scaling, hybrid consumables, boss CC resistance, leash heal & ranged attack move penalty.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('attack_power_per_strength',     0.5,  'points',     'Universal base attack power gained per point of Strength, mirroring defense_per_vitality'),
('shield_per_vitality',           2.0,  'points',     'Additional shield absorption gained per point of Vitality on self_shield skills'),
('consumable_health_percent',     0.20, 'ratio',      'Share of Max Vitality added to base heal_health_amount on health extracts'),
('consumable_sap_percent',        0.20, 'ratio',      'Share of Max Sap added to base heal_sap_amount on sap broths'),
('ranged_attack_move_speed_mult', 0.60, 'ratio',      'Movement speed multiplier while firing a ranged basic attack on the move (disables sprint)'),
('boss_stun_duration_mult',       0.35, 'ratio',      'Stun duration multiplier applied to boss enemies (0 while KnockbackImmune)'),
('boss_slow_max_ratio',           0.30, 'ratio',      'Maximum movement slow ratio applied to boss enemies'),
('enemy_return_heal_rate_per_s',  0.25, 'per_second', 'Share of Max Health regenerated per second while an enemy returns home after leashing');

-- Ambient fauna (V110, PROVISIONAL, tune in playtest): never hostile, never saved; raised near the player and removed when far.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('fauna_spawn_interval_s',        50.0, 'seconds',    'Base time between two appearances of the same ambient animal (each species scales it)'),
('fauna_flyover_altitude_m',      14.0, 'meters',     'Height above the ground of the harpy eagle crossing and the king vulture circle'),
('fauna_flyover_speed_mps',        7.0, 'meters_per_second',    'Flight speed of the harpy eagle crossing; the vulture circles and drifts at half of it'),
('fauna_ground_spawn_radius_m',   22.0, 'meters',     'Distance from the player at which a jaguar or an owl is raised (vulture circle centre: 1.1x, owl: 0.7x)'),
('fauna_despawn_radius_m',        48.0, 'meters',     'Distance from the player beyond which an ambient animal is removed'),
('fauna_jaguar_flee_radius_m',    11.0, 'meters',     'Distance from the player at which the watching jaguar turns and bounds away'),
('fauna_jaguar_flee_speed_mps',    5.5, 'meters_per_second',    'Speed of the fleeing jaguar'),
('fauna_owl_watch_radius_m',      10.0, 'meters',     'Distance at which the perched owl turns its head to the player'),
('fauna_owl_flyaway_radius_m',     5.0, 'meters',     'Distance at which the owl spreads its wings and flies off');

-- Melee reach floor (PI-2): shortest reach any melee basic attack has, whatever its weapon data says.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('melee_min_reach_m', 0.5, 'meters', 'Technical floor of a melee basic attack reach (the hit test and the swing VFX both read it)');

-- The player's body before a path is chosen at the Totem (PI-12): used until class stats replace it (D11).
INSERT INTO balance_constants (id, value, unit, description) VALUES
('pre_class_health',            110.0, 'points', 'Max Vitality of the player before a class is chosen'),
('pre_class_sap',                65.0, 'points', 'Max Sap of the player before a class is chosen'),
('pre_class_attribute_points',    6.0, 'points', 'Each base attribute (Strength, Dexterity, Vitality, Spirit) of the player before a class is chosen');

-- Epilogue (O Nascer de Kuaracy): real seconds the world plays on, with the mission-complete toast, after the last
-- story mission is won and before the epilogue scene takes the screen. PROVISIONAL, tune in playtest.
INSERT INTO balance_constants (id, value, unit, description) VALUES
('epilogue_delay_s', 4.0, 'seconds', 'Pause between winning the last story mission and the epilogue scene opening (PROVISIONAL)');
