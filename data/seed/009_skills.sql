-- Official skills for all 5 classes + 5 Village Gifts + 5 Same-Element Masteries (GDD_DICIONARIO.md §6, GDD_ESQUELETO.md Bloco 3)
-- sfx_cue holds a cue id of Client/Audio/SoundCatalog (validated by Content.Tests/AudioCueContentTests).
-- These are placeholders over the shipped SFX; they move to the per-element cues once aud_sfx_elem_* ship.
INSERT INTO skills (
    id, element_id, display_name, description, skill_kind, grant_source,
    sap_cost, cooldown_seconds, base_damage, range_meters, area_radius_meters, duration_seconds,
    effect_json, icon_asset_id, sfx_cue, vfx_asset_id
) VALUES
-- ==================== STONE (Pedra) ====================
('basalt_stomp', 'stone', 'Pisada de Basalto', 'Esmaga o chão no ponto escolhido causando dano em área e atordoamento breve.',
 'active', 'skill_tree', 14.0, 3.5, 26.0, 4.5, 3.2, 0.0,
 '{"behavior":"area_slam","windup_s":0.22,"active_s":0.1,"recovery_s":0.32,"knockback_m":2.4,"stagger_s":0.5,"ignore_frontal_armor":true,"vfx_profile":"stone_basalt_stomp"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('ridge_fissure', 'stone', 'Fenda da Serra', 'Abre uma rachadura linear de pedra que atravessa blindados.',
 'active', 'skill_tree', 18.0, 5.0, 34.0, 6.5, 0.0, 0.0,
 '{"behavior":"line_fissure","windup_s":0.2,"active_s":0.12,"recovery_s":0.3,"half_width_m":1.2,"knockback_m":1.5,"ignore_frontal_armor":true,"vfx_profile":"stone_ridge_fissure"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('rock_shell', 'stone', 'Casca de Rocha', 'Recobre o corpo com basalto vivo absorvendo dano por 5 segundos.',
 'active', 'skill_tree', 16.0, 8.0, 0.0, 0.0, 0.0, 5.0,
 '{"behavior":"self_shield","windup_s":0.1,"active_s":0.05,"recovery_s":0.15,"shield_amount":65.0,"vfx_profile":"stone_rock_shell"}',

 'ico_skill_tree', 'ui.confirm', NULL),
('slab_rain', 'stone', 'Chuva de Laje', 'Ergue e derruba fragmentos pesados sobre uma zona ampla.',
 'active', 'skill_tree', 22.0, 7.0, 42.0, 6.5, 4.2, 0.0,
 '{"behavior":"area_slam","windup_s":0.28,"active_s":0.12,"recovery_s":0.35,"knockback_m":3.0,"stagger_s":0.7,"ignore_frontal_armor":true,"vfx_profile":"stone_slab_rain"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('seismic_rupture', 'stone', 'Ruptura Sísmica', 'Impacto profundo que racha o solo em longo alcance.',
 'active', 'skill_tree', 24.0, 8.5, 48.0, 8.0, 0.0, 0.0,
 '{"behavior":"line_fissure","windup_s":0.24,"active_s":0.12,"recovery_s":0.35,"half_width_m":1.5,"knockback_m":1.5,"ignore_frontal_armor":true,"vfx_profile":"stone_seismic_rupture"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('gift_stone_wave', 'stone', 'Dádiva da Pedreira', 'Onda curta de cascalho aprendida com o Ancião Itajubá.',
 'active', 'village_gift', 14.0, 5.5, 22.0, 4.5, 2.8, 0.0,
 '{"behavior":"area_slam","windup_s":0.2,"active_s":0.1,"recovery_s":0.25,"knockback_m":2.0,"stagger_s":0.4,"ignore_frontal_armor":true,"vfx_profile":"stone_gift_stone_wave"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('mastery_stone_heart', 'stone', 'Maestria do Basalto', 'Aprofunda o impacto telúrico e fortalece a Casca de Rocha.',
 'passive', 'village_mastery', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_area_mult":1.15,"bonus_shield_mult":1.20}', 'ico_skill_tree', NULL, NULL),

-- ==================== SEASONS (Estações) ====================
('flood_mire', 'seasons', 'Atoleiro da Cheia', 'Alaga o solo no ponto escolhido, criando um atoleiro que desacelera inimigos na área.',
 'active', 'skill_tree', 14.0, 4.5, 16.0, 6.5, 3.6, 4.0,
 '{"behavior":"ground_zone","windup_s":0.15,"active_s":0.1,"recovery_s":0.22,"slow_ratio":0.45,"zone_tag":"wet","vfx_profile":"seasons_flood_mire"}',

 'ico_skill_tree', 'combat.melee.slash', 'vfx_five_elements'),
('ebb_whirl', 'seasons', 'Redemoinho de Vazante', 'Rajada giratória de água e vento que empurra grupos.',
 'active', 'skill_tree', 18.0, 5.5, 28.0, 5.5, 3.4, 0.0,
 '{"behavior":"area_slam","windup_s":0.18,"active_s":0.1,"recovery_s":0.26,"knockback_m":3.2,"stagger_s":0.35,"ignore_frontal_armor":true,"vfx_profile":"seasons_ebb_whirl"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('storm_crack', 'seasons', 'Estalo de Tormenta', 'Descarga rápida de relâmpago em linha reta contra alvos na chuva.',
 'active', 'skill_tree', 20.0, 6.0, 38.0, 7.5, 0.0, 0.0,
 '{"behavior":"line_fissure","windup_s":0.16,"active_s":0.1,"recovery_s":0.24,"half_width_m":1.0,"knockback_m":1.5,"ignore_frontal_armor":true,"shock_s":1.05,"conducts_zone_tag":"wet","vfx_profile":"seasons_storm_crack"}',

 'ico_skill_tree', 'combat.hit.impact', 'vfx_five_elements'),
('blinding_mist', 'seasons', 'Névoa Cega', 'Ergue bruma fria no ponto escolhido que fere e desacelera perseguidores.',
 'active', 'skill_tree', 16.0, 6.0, 20.0, 6.0, 3.8, 4.5,
 '{"behavior":"ground_zone","windup_s":0.14,"active_s":0.1,"recovery_s":0.2,"slow_ratio":0.55,"vfx_profile":"seasons_blinding_mist"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('wind_cut', 'seasons', 'Vento-Corte', 'Lâmina de ar da vazante lançada em alta velocidade.',
 'active', 'skill_tree', 15.0, 4.0, 30.0, 8.0, 0.0, 0.0,
 '{"behavior":"projectile","windup_s":0.12,"active_s":0.06,"recovery_s":0.18,"knockback_m":1.0,"vfx_profile":"seasons_wind_cut"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('gift_seasons_gust', 'seasons', 'Dádiva das Estações', 'Rajada úmida do Igapó ensinada pela Xamã Iaraçaba.',
 'active', 'village_gift', 14.0, 5.5, 18.0, 5.5, 3.2, 3.5,
 '{"behavior":"ground_zone","windup_s":0.14,"active_s":0.1,"recovery_s":0.2,"slow_ratio":0.4,"zone_tag":"gust","vfx_profile":"seasons_gift_seasons_gust"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('mastery_seasons_cycle', 'seasons', 'Maestria das Quatro Estações', 'Estende a duração das zonas de controle e amplia o dano das habilidades.',
 'passive', 'village_mastery', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_duration_mult":1.25,"bonus_damage_mult":1.12}', 'ico_skill_tree', NULL, NULL),

-- ==================== FLORA (Flora / Espinhos) ====================
('thorn_burst', 'flora', 'Rajada de Espinhos', 'Dispara espinhos afiados de tucum em longo alcance.',
 'active', 'skill_tree', 12.0, 2.8, 24.0, 8.5, 0.0, 0.0,
 '{"behavior":"projectile","windup_s":0.1,"active_s":0.05,"recovery_s":0.16,"knockback_m":1.0,"vfx_profile":"flora_thorn_burst"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('timbo_dart', 'flora', 'Dardo de Timbó', 'Projétil banhado em seiva tóxica que marca e enfraquece a presa.',
 'active', 'skill_tree', 15.0, 4.5, 29.0, 9.0, 0.0, 4.0,
 '{"behavior":"projectile","windup_s":0.12,"active_s":0.05,"recovery_s":0.18,"knockback_m":1.0,"apply_marked":true,"apply_weakened":true,"vfx_profile":"flora_timbo_dart"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('snap_seed', 'flora', 'Semente-Estalo', 'Espalha sementes cortantes na área escolhida para desacelerar inimigos.',
 'active', 'skill_tree', 16.0, 6.0, 22.0, 6.5, 3.2, 3.5,
 '{"behavior":"ground_zone","windup_s":0.14,"active_s":0.08,"recovery_s":0.2,"slow_ratio":0.45,"vfx_profile":"flora_snap_seed"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('vine_whip', 'flora', 'Chicote de Cipó', 'O cipó-titica atinge os inimigos em uma faixa à frente e se enrola neles, reduzindo sua velocidade de movimento.',
 'active', 'skill_tree', 18.0, 5.0, 34.0, 6.5, 0.0, 2.0,
 '{"behavior":"line_fissure","slow_ratio":0.8,"windup_s":0.14,"active_s":0.1,"recovery_s":0.22,"half_width_m":1.0,"knockback_m":1.5,"ignore_frontal_armor":true,"vfx_profile":"flora_vine_whip"}',

 'ico_skill_tree', 'combat.melee.slash', 'vfx_vine_whip'),
('nettle_rain', 'flora', 'Chuva de Urtiga', 'Esporos ácidos que punem grupos parados na trilha.',
 'active', 'skill_tree', 20.0, 7.0, 36.0, 7.0, 3.8, 4.0,
 '{"behavior":"ground_zone","windup_s":0.18,"active_s":0.1,"recovery_s":0.24,"slow_ratio":0.35,"vfx_profile":"flora_nettle_rain"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('gift_flora_barbs', 'flora', 'Dádiva dos Espinhos', 'Disparo veloz de espinhos ensinado pela Guardiã Araçá que enfraquece o alvo.',
 'active', 'village_gift', 12.0, 4.5, 22.0, 8.0, 0.0, 3.0,
 '{"behavior":"projectile","windup_s":0.1,"active_s":0.05,"recovery_s":0.16,"knockback_m":1.0,"apply_weakened":true,"vfx_profile":"flora_gift_flora_barbs"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('mastery_flora_venom', 'flora', 'Maestria do Timbó', 'Amplia alcance e dano dos disparos de espinhos.',
 'passive', 'village_mastery', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_range_mult":1.20,"bonus_damage_mult":1.12}', 'ico_skill_tree', NULL, NULL),

-- ==================== DEAD (Mortos) ====================
('whisper_blade', 'dead', 'Lâmina do Sussurro', 'Avanço cortante com crítico garantido contra alvos que não detectaram você.',
 'active', 'skill_tree', 14.0, 4.0, 30.0, 4.5, 1.5, 0.0,
 '{"behavior":"dash_strike","windup_s":0.08,"active_s":0.12,"recovery_s":0.18,"knockback_m":2.0,"guaranteed_crit_when_undetected":true,"vfx_profile":"dead_whisper_blade"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('ash_veil', 'dead', 'Véu de Cinza', 'Desaparece em cinza fria ficando invisível aos inimigos por 3.5 segundos.',
 'active', 'skill_tree', 16.0, 8.5, 0.0, 0.0, 0.0, 3.5,
 '{"behavior":"stealth_veil","windup_s":0.05,"active_s":0.05,"recovery_s":0.1,"vfx_profile":"dead_ash_veil"}',

 'ico_skill_tree', 'movement.dodge', NULL),
('grave_mark', 'dead', 'Marca do Túmulo', 'Marca o inimigo mais próximo expondo seu ponto fraco.',
 'active', 'skill_tree', 10.0, 5.0, 0.0, 8.5, 0.0, 6.0,
 '{"behavior":"mark_target","windup_s":0.08,"active_s":0.05,"recovery_s":0.12,"vfx_profile":"dead_grave_mark"}',

 'ico_skill_tree', 'ui.alert', NULL),
('shadowless_step', 'dead', 'Passo Sem Sombra', 'Corte rápido à frente que atravessa guardas desprevenidos.',
 'active', 'skill_tree', 18.0, 5.5, 38.0, 5.5, 1.6, 0.0,
 '{"behavior":"dash_strike","windup_s":0.08,"active_s":0.12,"recovery_s":0.2,"knockback_m":2.0,"guaranteed_crit_when_undetected":true,"vfx_profile":"dead_shadowless_step"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('death_echo', 'dead', 'Eco da Morte', 'Explosão silenciosa de cinzas no ponto escolhido que ignora escudo.',
 'active', 'skill_tree', 22.0, 7.5, 42.0, 5.5, 3.0, 0.0,
 '{"behavior":"area_slam","windup_s":0.15,"active_s":0.08,"recovery_s":0.22,"knockback_m":2.0,"ignore_frontal_armor":true,"vfx_profile":"dead_death_echo"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('gift_dead_veil', 'dead', 'Dádiva dos Mortos', 'Manto breve de cinzas ensinado pelo Guardião Moacir.',
 'active', 'village_gift', 15.0, 9.0, 0.0, 0.0, 0.0, 2.8,
 '{"behavior":"stealth_veil","windup_s":0.05,"active_s":0.05,"recovery_s":0.1,"vfx_profile":"dead_gift_dead_veil"}',

 'ico_skill_tree', 'movement.dodge', NULL),
('mastery_dead_silence', 'dead', 'Maestria dos Sem-Volta', 'Aumenta o multiplicador de crítico em golpes furtivos.',
 'passive', 'village_mastery', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_stealth_crit_mult":0.35}', 'ico_skill_tree', NULL, NULL),

-- ==================== ANIMALS (Animais) ====================
('jaguar_pounce', 'animals', 'Bote da Onça', 'Salto veloz para frente rasgando inimigos na chegada.',
 'active', 'skill_tree', 13.0, 3.5, 28.0, 4.8, 1.8, 0.0,
 '{"behavior":"dash_strike","windup_s":0.08,"active_s":0.14,"recovery_s":0.18,"knockback_m":2.0,"vfx_profile":"animals_jaguar_pounce"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('serpent_evasion', 'animals', 'Esquiva de Serpente', 'Postura ágil que ergue proteção breve contra contra-ataques.',
 'active', 'skill_tree', 14.0, 7.0, 0.0, 0.0, 0.0, 4.0,
 '{"behavior":"self_shield","windup_s":0.06,"active_s":0.05,"recovery_s":0.1,"shield_amount":50.0,"vfx_profile":"animals_serpent_evasion"}',

 'ico_skill_tree', 'movement.dodge', NULL),
('harpia_swoop', 'animals', 'Rasante de Harpia', 'Investida longa em linha reta que corta vários alvos na trilha.',
 'active', 'skill_tree', 18.0, 5.5, 35.0, 6.2, 2.0, 0.0,
 '{"behavior":"dash_strike","windup_s":0.1,"active_s":0.14,"recovery_s":0.2,"knockback_m":2.0,"vfx_profile":"animals_harpia_swoop"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('hunter_scent', 'animals', 'Faro de Caçador', 'Foca a presa mais próxima preparando o próximo bote.',
 'active', 'skill_tree', 10.0, 5.0, 0.0, 8.0, 0.0, 6.0,
 '{"behavior":"mark_target","windup_s":0.06,"active_s":0.05,"recovery_s":0.1,"vfx_profile":"animals_hunter_scent"}',

 'ico_skill_tree', 'ui.select', NULL),
('canopy_leap', 'animals', 'Salto de Copa', 'Aterrissagem brutal de predador que atordoa quem estiver no ponto mirado.',
 'active', 'skill_tree', 20.0, 6.5, 38.0, 5.5, 3.2, 0.0,
 '{"behavior":"area_slam","windup_s":0.14,"active_s":0.1,"recovery_s":0.22,"knockback_m":2.0,"stagger_s":0.45,"ignore_frontal_armor":true,"vfx_profile":"animals_canopy_leap"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('gift_animals_pounce', 'animals', 'Dádiva da Onça', 'Investida curta ensinada pelo Pajé Jaguara na Aldeia da Onça.',
 'active', 'village_gift', 13.0, 5.0, 24.0, 4.0, 1.6, 0.0,
 '{"behavior":"dash_strike","windup_s":0.08,"active_s":0.12,"recovery_s":0.18,"knockback_m":2.0,"vfx_profile":"animals_gift_animals_pounce"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('mastery_animals_instinct', 'animals', 'Maestria do Jaguaretê', 'Reduz o tempo de recarga das investidas e aumenta o alcance do bote.',
 'passive', 'village_mastery', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"cooldown_mult":0.90,"bonus_dash_range_m":1.0}', 'ico_skill_tree', NULL, NULL);

-- =============================================================================================================
-- Raízes do Caminho, even Graus 6..14 (owner decision V61 on the V53 proposal; names approved as written, D8).
-- PROVISIONAL (V61/D7): every number below (multipliers, Sap, Recarga, dano, alcance, raio, duração, effect_json
-- timings) is the V53 proposal's playtest starting point, not a balanced value.
--   passive  = global multipliers (the keys PassiveSkillEffect reads), like the village masteries.
--   modifier = the same keys, applied ONLY to effect_json.target_skill_ids (V61 package A).
--   active   = an existing archetype; icon_asset_id NULL = element emblem, sfx_cue = the cue of an existing active of
--              the same archetype, VFX chosen by archetype/element (D9: no new art).
-- Grau 14 apexes are passives with a drawback and cost 2 points (skill_tree_nodes.point_cost, V61 package C).
-- =============================================================================================================
INSERT INTO skills (
    id, element_id, display_name, description, skill_kind, grant_source,
    sap_cost, cooldown_seconds, base_damage, range_meters, area_radius_meters, duration_seconds,
    effect_json, icon_asset_id, sfx_cue, vfx_asset_id
) VALUES
-- ==================== STONE (Pedra) ====================
('deep_stomp', 'stone', 'Pisada Funda', 'Só a Pisada de Basalto: +15% de área.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["basalt_stomp"],"bonus_area_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('crushing_stomp', 'stone', 'Pisada Esmagadora', 'Só a Pisada de Basalto: +15% de dano.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["basalt_stomp"],"bonus_damage_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('shard_burst', 'stone', 'Estouro de Estilhaços', 'Explosão rápida de estilhaços em volta do próprio corpo: dano, empurrão e atordoamento.',
 'active', 'skill_tree', 18.0, 5.0, 36.0, 0.0, 3.6, 0.0,
 '{"behavior":"area_slam","windup_s":0.14,"active_s":0.1,"recovery_s":0.26,"knockback_m":3.0,"stagger_s":0.4,"ignore_frontal_armor":true,"vfx_profile":"stone_shard_burst"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('living_basalt', 'stone', 'Basalto Vivo', '+8% de dano das habilidades.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_damage_mult":1.08}', 'ico_skill_tree', NULL, NULL),
('thick_vein', 'stone', 'Veio Grosso', 'Sua habilidade de Grau 2: Fenda da Serra +20% de largura, ou Casca de Rocha +20% de escudo.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["ridge_fissure","rock_shell"],"bonus_area_mult":1.20,"bonus_shield_mult":1.20}', 'ico_skill_tree', NULL, NULL),
('quick_vein', 'stone', 'Veio Ligeiro', 'Sua habilidade de Grau 2: -20% de Recarga.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["ridge_fissure","rock_shell"],"cooldown_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('patient_rock', 'stone', 'Rocha Paciente', '-8% no custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"sap_cost_mult":0.92}', 'ico_skill_tree', NULL, NULL),
('landslide', 'stone', 'Desabamento', 'Derruba a encosta no ponto mirado: área grande, preparo lento, atordoamento longo.',
 'active', 'skill_tree', 28.0, 10.0, 56.0, 7.0, 4.6, 0.0,
 '{"behavior":"area_slam","windup_s":0.34,"active_s":0.12,"recovery_s":0.4,"knockback_m":3.5,"stagger_s":0.9,"ignore_frontal_armor":true,"vfx_profile":"stone_landslide"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('ridge_weight', 'stone', 'Peso da Serra', '+22% de dano e +15% de área, mas +10% de Recarga.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_damage_mult":1.22,"bonus_area_mult":1.15,"cooldown_mult":1.10}', 'ico_skill_tree', NULL, NULL),
('unyielding_ridge', 'stone', 'Serra Inabalável', '+25% de escudo, +15% de duração e +12% de dano, mas +12% de custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_shield_mult":1.25,"bonus_duration_mult":1.15,"bonus_damage_mult":1.12,"sap_cost_mult":1.12}', 'ico_skill_tree', NULL, NULL),

-- ==================== SEASONS (Estações) ====================
('deep_mire', 'seasons', 'Atoleiro Fundo', 'Só o Atoleiro da Cheia: +25% de duração.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["flood_mire"],"bonus_duration_mult":1.25}', 'ico_skill_tree', NULL, NULL),
('wide_mire', 'seasons', 'Atoleiro Largo', 'Só o Atoleiro da Cheia: +15% de área.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["flood_mire"],"bonus_area_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('torrent', 'seasons', 'Enxurrada', 'Faixa de água em linha que empurra forte quem estiver nela.',
 'active', 'skill_tree', 16.0, 5.5, 34.0, 7.5, 0.0, 0.0,
 '{"behavior":"line_fissure","windup_s":0.16,"active_s":0.1,"recovery_s":0.26,"half_width_m":1.4,"knockback_m":3.5,"ignore_frontal_armor":true,"vfx_profile":"seasons_torrent"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('lingering_mist', 'seasons', 'Bruma Persistente', '+8% de duração dos efeitos.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_duration_mult":1.08}', 'ico_skill_tree', NULL, NULL),
('strong_ebb', 'seasons', 'Vazante Forte', 'Sua habilidade de Grau 2 (Redemoinho de Vazante ou Névoa Cega): +15% de área.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["ebb_whirl","blinding_mist"],"bonus_area_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('quick_ebb', 'seasons', 'Vazante Ligeira', 'Sua habilidade de Grau 2: -20% de Recarga.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["ebb_whirl","blinding_mist"],"cooldown_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('flood_sap', 'seasons', 'Seiva da Cheia', '-6% no custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"sap_cost_mult":0.94}', 'ico_skill_tree', NULL, NULL),
('great_flood', 'seasons', 'Grande Cheia', 'Alaga uma área grande no ponto mirado: desacelera forte e deixa o chão molhado (combina com o Estalo de Tormenta).',
 'active', 'skill_tree', 20.0, 8.5, 38.0, 7.0, 5.0, 6.0,
 '{"behavior":"ground_zone","windup_s":0.24,"active_s":0.1,"recovery_s":0.3,"slow_ratio":0.5,"zone_tag":"wet","vfx_profile":"seasons_great_flood"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('storm_eye', 'seasons', 'Olho da Tormenta', '+22% de área e +18% de duração, mas +12% de custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_area_mult":1.22,"bonus_duration_mult":1.18,"sap_cost_mult":1.12}', 'ico_skill_tree', NULL, NULL),
('seasons_wheel', 'seasons', 'Roda das Estações', '-18% de Recarga e +15% de Velocidade de Ataque, mas -8% de dano.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"cooldown_mult":0.82,"bonus_damage_mult":0.92,"attack_speed_bonus":0.15}', 'ico_skill_tree', NULL, NULL),

-- ==================== FLORA (Flora / Espinhos) ====================
('cutting_burst', 'flora', 'Rajada Cortante', 'Só a Rajada de Espinhos: +15% de dano.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["thorn_burst"],"bonus_damage_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('light_burst', 'flora', 'Rajada Leve', 'Só a Rajada de Espinhos: -20% de custo de Seiva.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["thorn_burst"],"sap_cost_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('tucum_spine', 'flora', 'Espinho de Tucum', 'Espinho longo e estreito que atravessa toda a fila de inimigos à frente.',
 'active', 'skill_tree', 18.0, 6.0, 36.0, 9.0, 0.0, 0.0,
 '{"behavior":"line_fissure","windup_s":0.14,"active_s":0.08,"recovery_s":0.2,"half_width_m":0.6,"knockback_m":1.0,"ignore_frontal_armor":true,"vfx_profile":"flora_tucum_spine"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('timbo_tip', 'flora', 'Ponta de Timbó', '+8% de dano das habilidades e +12% de Velocidade de Ataque.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_damage_mult":1.08,"attack_speed_bonus":0.12}', 'ico_skill_tree', NULL, NULL),
('sticky_sap', 'flora', 'Seiva Grudenta', 'Sua habilidade de Grau 2 (Dardo de Timbó ou Semente-Estalo): +25% de duração e +15% de dano.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["timbo_dart","snap_seed"],"bonus_duration_mult":1.25,"bonus_damage_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('quick_sprout', 'flora', 'Broto Rápido', 'Sua habilidade de Grau 2: -20% de Recarga.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["timbo_dart","snap_seed"],"cooldown_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('held_sap', 'flora', 'Seiva Contida', '-6% no custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"sap_cost_mult":0.94}', 'ico_skill_tree', NULL, NULL),
('acid_sap_shot', 'flora', 'Disparo de Seiva-Ácida', 'Disparo pesado de longa distância que enfraquece o alvo atingido.',
 'active', 'skill_tree', 24.0, 9.0, 52.0, 9.5, 0.0, 5.0,
 '{"behavior":"projectile","windup_s":0.18,"active_s":0.05,"recovery_s":0.22,"knockback_m":1.5,"apply_weakened":true,"vfx_profile":"flora_acid_sap_shot"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('true_thorn', 'flora', 'Espinho Certeiro', '+22% de dano e +18% de Velocidade de Ataque, mas +10% de Recarga.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_damage_mult":1.22,"cooldown_mult":1.10,"attack_speed_bonus":0.18}', 'ico_skill_tree', NULL, NULL),
('thorn_trail', 'flora', 'Trilha de Espinhos', '+22% de área e +20% de duração, mas -8% de dano (estilo armadilha).',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_area_mult":1.22,"bonus_duration_mult":1.20,"bonus_damage_mult":0.92}', 'ico_skill_tree', NULL, NULL),

-- ==================== DEAD (Mortos) ====================
('frozen_blade', 'dead', 'Lâmina Gelada', 'Só a Lâmina do Sussurro: +0,25 no crítico furtivo.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["whisper_blade"],"bonus_stealth_crit_mult":0.25}', 'ico_skill_tree', NULL, NULL),
('long_blade', 'dead', 'Lâmina Longa', 'Só a Lâmina do Sussurro: +15% de alcance do avanço.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["whisper_blade"],"bonus_range_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('bound_soul', 'dead', 'Alma-Presa', 'Lança uma lasca de sombra que marca o alvo; crítico garantido se ele não detectou você.',
 'active', 'skill_tree', 16.0, 6.0, 26.0, 8.0, 0.0, 5.0,
 '{"behavior":"projectile","windup_s":0.1,"active_s":0.05,"recovery_s":0.16,"knockback_m":0.5,"guaranteed_crit_when_undetected":true,"apply_marked":true,"vfx_profile":"dead_bound_soul"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('cold_echo', 'dead', 'Eco Frio', '+0,10 no crítico furtivo.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_stealth_crit_mult":0.10}', 'ico_skill_tree', NULL, NULL),
('deep_veil', 'dead', 'Véu Profundo', 'Sua habilidade de Grau 2 (Véu de Cinza ou Marca do Túmulo): +20% de duração e -20% de custo de Seiva.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["ash_veil","grave_mark"],"bonus_duration_mult":1.20,"sap_cost_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('quick_veil', 'dead', 'Véu Ligeiro', 'Sua habilidade de Grau 2: -20% de Recarga.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["ash_veil","grave_mark"],"cooldown_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('shadow_edge', 'dead', 'Fio de Sombra', '+6% de dano das habilidades e +10% de Velocidade de Ataque.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_damage_mult":1.06,"attack_speed_bonus":0.10}', 'ico_skill_tree', NULL, NULL),
('cold_cut', 'dead', 'Corte-Frio', 'Avanço pesado com crítico garantido em quem não detectou você.',
 'active', 'skill_tree', 24.0, 9.0, 52.0, 6.0, 1.8, 0.0,
 '{"behavior":"dash_strike","windup_s":0.08,"active_s":0.12,"recovery_s":0.22,"knockback_m":2.0,"guaranteed_crit_when_undetected":true,"vfx_profile":"dead_cold_cut"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('last_whisper', 'dead', 'Último Sussurro', '+0,30 no crítico furtivo e +14% de dano, mas +12% de custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_stealth_crit_mult":0.30,"bonus_damage_mult":1.14,"sap_cost_mult":1.12}', 'ico_skill_tree', NULL, NULL),
('dark_step', 'dead', 'Passo de Breu', '+25% de duração e -12% de Recarga, mas -8% de dano.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_duration_mult":1.25,"cooldown_mult":0.88,"bonus_damage_mult":0.92}', 'ico_skill_tree', NULL, NULL),

-- ==================== ANIMALS (Animais) ====================
('true_pounce', 'animals', 'Bote Certeiro', 'Só o Bote da Onça: +15% de dano.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["jaguar_pounce"],"bonus_damage_mult":1.15}', 'ico_skill_tree', NULL, NULL),
('quick_pounce', 'animals', 'Bote Ligeiro', 'Só o Bote da Onça: -20% de Recarga.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["jaguar_pounce"],"cooldown_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('anaconda_coil', 'animals', 'Aperto da Sucuri', 'Golpe em volta do próprio corpo que atordoa quem estiver perto.',
 'active', 'skill_tree', 16.0, 6.0, 26.0, 0.0, 2.6, 0.0,
 '{"behavior":"area_slam","windup_s":0.1,"active_s":0.1,"recovery_s":0.22,"knockback_m":1.0,"stagger_s":0.8,"ignore_frontal_armor":true,"vfx_profile":"animals_anaconda_coil"}',

 'ico_skill_tree', 'combat.hit.impact', NULL),
('wide_claws', 'animals', 'Garras Largas', '+8% de área (raio do golpe na chegada das investidas).',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_area_mult":1.08}', 'ico_skill_tree', NULL, NULL),
('serpent_skin', 'animals', 'Pele de Serpente', 'Sua habilidade de Grau 2 (Esquiva de Serpente ou Faro de Caçador): +20% de escudo, duração e alcance.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["serpent_evasion","hunter_scent"],"bonus_shield_mult":1.20,"bonus_duration_mult":1.20,"bonus_range_mult":1.20}', 'ico_skill_tree', NULL, NULL),
('quick_scent', 'animals', 'Faro Ligeiro', 'Sua habilidade de Grau 2: -20% de Recarga.',
 'modifier', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"target_skill_ids":["serpent_evasion","hunter_scent"],"cooldown_mult":0.80}', 'ico_skill_tree', NULL, NULL),
('open_claws', 'animals', 'Garras Abertas', '+12% de área e +10% de dano das habilidades.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_area_mult":1.12,"bonus_damage_mult":1.10}', 'ico_skill_tree', NULL, NULL),
('otter_hunt', 'animals', 'Caçada da Ariranha', 'Investida longa e pesada que rasga um grupo na chegada.',
 'active', 'skill_tree', 24.0, 8.5, 50.0, 7.0, 2.2, 0.0,
 '{"behavior":"dash_strike","windup_s":0.1,"active_s":0.16,"recovery_s":0.22,"knockback_m":2.5,"vfx_profile":"animals_otter_hunt"}',

 'ico_skill_tree', 'combat.melee.slash', NULL),
('jaguar_heart', 'animals', 'Coração de Onça', '-16% de Recarga, +0,8 m nas investidas e +15% de Velocidade de Ataque, mas +12% de custo de Seiva.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"cooldown_mult":0.84,"bonus_dash_range_m":0.80,"sap_cost_mult":1.12,"attack_speed_bonus":0.15}', 'ico_skill_tree', NULL, NULL),
('tanned_hide', 'animals', 'Pele Curtida', '+25% de escudo e +18% de dano, mas +8% de Recarga.',
 'passive', 'skill_tree', 0.0, 0.0, 0.0, 0.0, 0.0, 0.0,
 '{"bonus_shield_mult":1.25,"bonus_damage_mult":1.18,"cooldown_mult":1.08}', 'ico_skill_tree', NULL, NULL);
