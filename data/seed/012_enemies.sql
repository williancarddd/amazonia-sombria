-- Official Bestiary: 5 Archetypes + 2 Bosses (M4 Mini-Boss + M8 2-Phase Final Boss — GDD_DICIONARIO.md §9)
-- behavior_json (§8.10, §8.13): attack_range_m, windup_s, recover_s, fov_deg and leash_radius_m are required.
-- Bosses add "phases": each phase has an id, an optional enter_below_health_ratio (absent = entered only by a scripted
-- event), aggression_mult, the special-attack "pattern", and optional adds/toast/stage/form. M8 follows the roteiro:
-- master_kaue (Fase 1) is succeeded by void_anhanga (Etapa 2A, three forms of fear, then Etapa 2B, the true form).
-- Boss scenes (optional keys): "intro_dialogue_id" is a boss_phase dialogue played once when the boss enters at its objective
-- marker; "defeat_dialogue_id" is one played once when its (non-rematch) fight is won, before the next boss of the chain takes
-- over. Each must be a dialogue of the mission whose boss objective targets this enemy (checked by EnemyBehaviorCatalog).
-- "abilities" (V51, Core/Abilities/Npc): NPC ability archetypes by id. Every boss has "knockback_immunity": every interval_s
-- seconds of engagement it cannot be pushed for duration_s seconds (owner: 5 s). interval_s = 15 is PROVISIONAL (the owner
-- gave no interval; tune in playtest).
-- V70 (owner, 2026-11-29, "Isca de voz"): the Eco-Faminto imitates human voices to draw the player (GDD_DICIONARIO). Its
-- "voice_lure" ability: in the Breu, while it has found no one and the player is within hearing_radius_m, every interval_s it
-- throws its voice for lure_duration_s from a point lure_offset_m toward the player (on walkable ground); a player within
-- trigger_radius_m of the voice is noticed at once and its next strike within ambush_window_s deals ambush_damage_mult times its
-- damage. All seven numbers (9 s, 3 s, 4 m, 18 m, 3 m, 2 s, x1.5) are PROVISIONAL (owner: tune in playtest). It replaces the
-- old "mimics_voice" flag, which had no mechanic.
-- V56 (owner, 2026-11-29): the Anhanga-Vazio changes form at 75 % / 50 % / 25 % of its health (PROVISIONAL, playtest),
-- and "light_phase_lead_ratio" 0.10 makes the Lanterna de Copaiba light (boss inside the light the player carries)
-- break each form 10 % of health earlier. Its last two forms keep the old phase-2 enrage (aggression_mult 1.35).
-- PI-5 (PROVISIONAL, playtest): the 2A forms leave toxic sap every 0.60 m (0.78 m radius, 2.5 s lifetime); contact
-- applies Seiva-Ácida for 0.5 s, dealing 5 damage every 0.25 s. Thorn burst telegraphs for 0.8 s, reaches 4.2 m,
-- deals 0.75x base boss damage and pushes 0.75 m; pattern cooldown is 5.5 s. Tune all values in playtest.
-- V106 (19/12/2026): "sprite_sheets" names the other three sheets of the Anhanga-Vazio (forms of fear, shell opening, 2B
-- core) next to the catalogued mass sheet; the view swaps sheets as the phase changes. Its 2B core now also fires the radial
-- thorn_burst, drawn as the orbs scattering (attack_orbs), and Kaue's ground slam (attack_stone_wave) fires a smaller one in
-- both phases (PROVISIONAL: radius 3.4 m, 0.8 s windup, 0.7x damage, 6.5 s cooldown; tune in playtest, V105).
-- V107 (19/12/2026): the Guarda dos Sem-Volta of M7 are the five archetypes in tier 5. The Eco-Faminto already is tier 5;
-- the other four have an elite row (<id>_elite: 1.6x health, 1.3x damage of the archetype, PROVISIONAL, tune in playtest)
-- that reuses the archetype's spritesheet and swaps the palette with "palette_tint" (the sprite is multiplied by it).
-- Every key is parsed strictly (EnemyBehaviorCatalog): an unknown or misspelt key fails the content tests.
INSERT INTO enemies (
    id, display_name, archetype, difficulty_tier, is_boss, is_night_only,
    max_health, attack_damage, move_speed, detection_radius,
    xp_reward, amber_min, amber_max, behavior_json, sprite_asset_id
) VALUES
('touched_shade', 'Vulto-Tocado',      'melee',         1, 0, 0,  240.0, 24.0, 3.8,  9.0,  45,  6, 12, '{"attack_range_m":1.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14.0}', 'mob_touched_shade'),
('timbo_spitter', 'Cuspidor de Timbó', 'ranged',        2, 0, 0,  260.0, 30.0, 3.4, 12.0,  65,  8, 16, '{"attack_range_m":7.5,"windup_s":0.55,"recover_s":0.90,"fov_deg":150,"leash_radius_m":16.5,"preferred_min_range_ratio":0.42}', 'mob_timbo_spitter'),
('deep_bark',     'Casca-Funda',       'armored',       3, 0, 0,  580.0, 44.0, 2.7,  8.5,  95, 14, 24, '{"attack_range_m":2.1,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14.0,"frontal_armor_arc_cos":0.45,"frontal_damage_mult":0.40}', 'mob_deep_bark'),
('twisted_beast', 'Fera-Torta',        'fast',          4, 0, 0,  540.0, 48.0, 5.4, 11.5, 115, 16, 28, '{"attack_range_m":2.0,"windup_s":0.30,"recover_s":0.50,"fov_deg":150,"leash_radius_m":14.0}', 'mob_twisted_beast'),
('hungry_echo',   'Eco-Faminto',       'night_stalker', 5, 0, 1,  820.0, 58.0, 4.8, 13.0, 150, 22, 36, '{"abilities":[{"id":"voice_lure","interval_s":9.0,"lure_duration_s":3.0,"lure_offset_m":4.0,"hearing_radius_m":18.0,"trigger_radius_m":3.0,"ambush_window_s":2.0,"ambush_damage_mult":1.5}],"attack_range_m":2.2,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14.0}', 'mob_hungry_echo'),
('touched_shade_elite', 'Guarda Vulto-Tocado', 'melee', 5, 0, 0, 384.0, 31.0, 3.8, 9.0, 110, 20, 32, '{"attack_range_m":1.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14.0,"palette_tint":{"r":0.80,"g":0.82,"b":0.86}}', 'mob_touched_shade'),
('timbo_spitter_elite', 'Guarda Cuspidor de Timbó', 'ranged', 5, 0, 0, 416.0, 39.0, 3.4, 12.0, 130, 24, 38, '{"attack_range_m":7.5,"windup_s":0.55,"recover_s":0.90,"fov_deg":150,"leash_radius_m":16.5,"preferred_min_range_ratio":0.42,"palette_tint":{"r":0.80,"g":0.82,"b":0.86}}', 'mob_timbo_spitter'),
('deep_bark_elite', 'Guarda Casca-Funda', 'armored', 5, 0, 0, 928.0, 57.0, 2.7, 8.5, 170, 36, 56, '{"attack_range_m":2.1,"windup_s":0.45,"recover_s":0.65,"fov_deg":150,"leash_radius_m":14.0,"frontal_armor_arc_cos":0.45,"frontal_damage_mult":0.40,"palette_tint":{"r":0.80,"g":0.82,"b":0.86}}', 'mob_deep_bark'),
('twisted_beast_elite', 'Guarda Fera-Torta', 'fast', 5, 0, 0, 864.0, 62.0, 5.4, 11.5, 180, 40, 60, '{"attack_range_m":2.0,"windup_s":0.30,"recover_s":0.50,"fov_deg":150,"leash_radius_m":14.0,"palette_tint":{"r":0.80,"g":0.82,"b":0.86}}', 'mob_twisted_beast'),
('voice_echo',    'O Eco da Voz',      'mini_boss',     3, 1, 0, 3200.0, 52.0, 4.0, 16.0, 320, 55, 85, '{"abilities":[{"id":"knockback_immunity","interval_s":15.0,"duration_s":5.0}],"attack_range_m":2.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":360,"leash_radius_m":26.0,"spawn_on_objective":true,"spawn_toast_key":"ui.toast.voice_echo_spawned","intro_dialogue_id":"dlg_m4_echo","phases":[{"id":"phase_1","enter_below_health_ratio":1.0,"pattern":["mist_pulse"],"mist_bolts":1},{"id":"phase_2","enter_below_health_ratio":0.50,"aggression_mult":1.35,"pattern":["mist_pulse"],"mist_bolts":3,"adds":{"enemy_id":"touched_shade","count":2,"spread_m":3.2,"offset_z_m":2.4,"patrol_radius_m":4.0},"toast_key":"ui.toast.voice_echo_phase2"}],"mist_pulse":{"damage_mult":0.85,"push_m":2.0,"bolt_damage_mult":0.72,"bolt_range_m":14.0,"bolt_speed_mult":0.92,"bolt_spread_rad":0.28,"initial_cooldown_mult":0.65}}', 'boss_voice_echo'),
('master_kaue',   'Ancião Kauê',       'final_boss',    5, 1, 1, 5400.0, 68.0, 4.4, 18.0, 450, 80,120, '{"abilities":[{"id":"knockback_immunity","interval_s":15.0,"duration_s":5.0}],"attack_range_m":2.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":360,"leash_radius_m":60.0,"spawn_on_objective":true,"succeeded_by":"void_anhanga","defeat_dialogue_id":"dlg_m8_fall","pattern_cooldown_s":6.5,"thorn_burst":{"radius_m":3.4,"windup_s":0.8,"damage_mult":0.7,"push_m":0.6},"phases":[{"id":"phase_1","stage":"1","enter_below_health_ratio":1.0,"pattern":["thorn_burst"]},{"id":"phase_2","stage":"1","enter_below_health_ratio":0.45,"aggression_mult":1.35,"pattern":["thorn_burst"]}]}', 'boss_master_kaue_phase1'),
('void_anhanga',  'Anhangá-Vazio',     'final_boss',    5, 1, 1, 8200.0, 78.0, 4.2, 20.0, 800,150,220, '{"abilities":[{"id":"knockback_immunity","interval_s":15.0,"duration_s":5.0}],"attack_range_m":2.8,"windup_s":0.45,"recover_s":0.65,"fov_deg":360,"leash_radius_m":26.0,"spawn_on_objective":true,"sprite_sheets":{"forms":"void_anhanga_2a_forms_sheet","transition":"void_anhanga_transition_sheet","core":"void_anhanga_2b_sheet"},"light_phase_lead_ratio":0.10,"pattern_cooldown_s":4.6,"poison_trail":{"emit_spacing_m":0.60,"patch_radius_m":0.78,"patch_lifetime_s":2.5,"poison_duration_s":0.5,"poison_tick_interval_s":0.25,"poison_damage_per_tick":5.0},"thorn_burst":{"radius_m":4.2,"windup_s":0.8,"damage_mult":0.75,"push_m":0.75},"shadow_lunge":{"windup_s":0.65,"dash_distance_m":7.5,"dash_duration_s":0.32,"hit_radius_m":1.75,"damage_mult":0.95,"push_m":1.2},"fear_blink":{"windup_s":0.60,"blink_behind_m":2.4,"pulse_radius_m":3.8,"damage_mult":0.70,"push_m":0.85},"dead_lights_orbs":{"windup_s":0.55,"orb_count":8,"orb_range_m":14.0,"orb_speed_mps":8.5,"damage_mult":0.65},"dead_lights_beam":{"windup_s":0.95,"range_m":13.0,"width_m":1.8,"damage_mult":1.15,"push_m":1.4},"phases":[{"id":"fear_jaguar_shadow","stage":"2A","form":"jaguar_shadow","enter_below_health_ratio":1.0,"pattern":["shadow_lunge","thorn_burst"]},{"id":"fear_faceless_mother","stage":"2A","form":"faceless_mother","enter_below_health_ratio":0.75,"pattern":["fear_blink","thorn_burst"]},{"id":"fear_cloaked_man","stage":"2A","form":"cloaked_man","enter_below_health_ratio":0.50,"aggression_mult":1.35,"pattern":["thorn_burst","shadow_lunge"]},{"id":"true_form_dead_lights","stage":"2B","form":"dead_lights","enter_below_health_ratio":0.25,"aggression_mult":1.35,"pattern":["dead_lights_orbs","dead_lights_beam","thorn_burst"]}]}', 'boss_void_anhanga');

UPDATE enemies SET music_cue = 'aud_mus_combat' WHERE id = 'voice_echo';
UPDATE enemies SET music_cue = 'aud_mus_final_boss' WHERE id IN ('master_kaue', 'void_anhanga');

INSERT INTO enemy_loot_tables (enemy_id, item_id, drop_chance, min_quantity, max_quantity) VALUES
('touched_shade', 'dragonblood_extract', 0.20, 1, 1),
('timbo_spitter', 'guarana_broth',       0.25, 1, 1),
('deep_bark',     'dragonblood_extract', 0.35, 1, 1),
('deep_bark',     'repair_scroll',       0.15, 1, 1),
('twisted_beast', 'guarana_broth',       0.35, 1, 1),
('hungry_echo',   'repair_scroll',       0.30, 1, 1),
('voice_echo',    'dragonblood_extract', 1.00, 2, 2),
('master_kaue',   'guarana_broth',       1.00, 2, 2),
('void_anhanga',  'dead_lights_core',    1.00, 1, 1);
