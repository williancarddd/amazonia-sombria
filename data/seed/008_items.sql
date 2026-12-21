-- Official items, consumables, repair scroll, 3 tools, quest relics and 3-slot equipment (GDD_DICIONARIO.md §7)
INSERT INTO items (
    id, display_name, description, item_type, equipment_slot, rarity, max_stack,
    buy_price_amber, sell_price_amber, max_durability,
    heal_health_amount, heal_sap_amount, heal_duration_seconds,
    bonus_strength, bonus_dexterity, bonus_vitality, bonus_spirit,
    bonus_attack_power, bonus_defense, effect_json, icon_asset_id, world_sprite_asset_id,
    combat_range, tier
) VALUES
-- Consumables (gradual 3s recovery, max_stack = 5, R-3/R-4); effect_json.quick_slot binds the Q/R quick-use keys and HUD cell
('dragonblood_extract', 'Extrato de Sangue-de-Dragão', 'Seiva rubra que restaura Vitalidade aos poucos em 3 segundos.',
 'consumable', NULL, 'common', 5, 20, 8, 0, 45.0, 0.0, 3.0, 0, 0, 0, 0, 0.0, 0.0, '{"quick_slot":"health"}', 'ico_consumables_economy', 'nat_collectible_herbs', NULL, NULL),
('guarana_broth', 'Caldo de Guaraná', 'Infusão amarga que restaura Seiva aos poucos em 3 segundos.',
 'consumable', NULL, 'common', 5, 20, 8, 0, 0.0, 30.0, 3.0, 0, 0, 0, 0, 0.0, 0.0, '{"quick_slot":"sap"}', 'ico_consumables_economy', 'nat_collectible_herbs', NULL, NULL),

-- Repair and travel scrolls (R-12; travel uses the unlocked village-base destinations of the Rito das Cinzas)
('repair_scroll', 'Pergaminho de Benzedura', 'Resina e reza antiga que restaura todos os equipamentos quebrados.',
 'repair', NULL, 'common', 5, 35, 12, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{}', 'ico_consumables_economy', NULL, NULL, NULL),
('ash_travel_scroll', 'Pergaminho das Cinzas', 'Um rito guardado em papel que conduz a uma fogueira de pedra de uma vila já conhecida.',
 'quest', NULL, 'common', 5, 35, 12, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{"world_action":"ash_rite"}', 'ico_consumables_economy', NULL, NULL, NULL),

-- 3 Exploration + Combat Tools (P26)
('smoke_gourd', 'Cabaça de Fumaça', 'Estoura uma nuvem espessa de esporos, quebra perseguição e oculta por 3 segundos.',
 'tool', NULL, 'rare', 1, 0, 0, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{"invisibility_s":3.0,"cooldown_s":15.0}', 'ico_tools', NULL, NULL, NULL),
('copaiba_lantern', 'Lanterna de Copaíba', 'Ilumina o Breu, revela trilhas ocultas e corta a Bruma-Fria da cratera.',
 'tool', NULL, 'relic', 1, 0, 0, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{"light_radius_m":9.0,"dispels_mist":true}', 'ico_tools', NULL, NULL, NULL),
('rift_amulet', 'Amuleto da Rasgadura', 'Chave de osso e pedra capaz de abrir o Selo de Raiz da Cratera das Luzes.',
 'tool', NULL, 'relic', 1, 0, 0, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{"opens_zone":"lights_crater"}', 'ico_tools', NULL, NULL, NULL),

-- Story / Quest items
('bone_vine_amulet', 'Amuleto de Osso-e-Cipó', 'Símbolo entregue pelo Ancião Kauê a quem aprende na Clareira.',
 'quest', NULL, 'common', 1, 0, 0, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{}', 'ico_quest_clues', NULL, NULL, NULL),
('hunter_tracks_bundle', 'Pertences dos Caçadores', 'Restos rasgados recolhidos na margem da Aldeia da Onça.',
 'quest', NULL, 'common', 5, 0, 0, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{}', 'ico_quest_clues', 'str_fear_clue_props', NULL, NULL),

-- Gathered materials (D28): sell-only, picked from Tiled `Pickup` objects that regrow
('timbo_vine', 'Cipó de Timbó', 'Cipó venenoso colhido na mata. A Cabana de Troca paga por ele.',
 'material', NULL, 'common', 10, 0, 4, 0, 0.0, 0.0, 0.0, 0, 0, 0, 0, 0.0, 0.0, '{}', 'ico_consumables_economy', 'nat_collectible_herbs', NULL, NULL),

-- Weapons ('weapon' slot — 5 starting T1 + 5 progression T3 + 2 relics T5; balanced via EquipmentBudgetModel)
('itauba_club', 'Bordoana de Itaúba', 'Madeira pesada e escura feita para abrir fendas no solo.',
 'equipment', 'weapon', 'common', 1, 45, 18, 100, 0.0, 0.0, 0.0, 2, 0, 1, 0, 8.5, 0.0, '{"vfx_profile":"heavy_club","hit_weight":"heavy","sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.80,"pitch":-0.18}]}}', 'ico_equipment', NULL, 'melee', 1),
('storm_staff', 'Cajado de Tormenta', 'Galho retorcido por raio que canaliza vento e enxurrada.',
 'equipment', 'weapon', 'common', 1, 45, 18, 100, 0.0, 0.0, 0.0, 0, 0, 0, 3, 8.5, 0.0, '{"vfx_profile":"storm_bolt","hit_weight":"medium","projectile_speed_key":"ranged_staff_speed_mps","projectile_range_key":"ranged_staff_range_m","sfx":{"launch":[{"cue":"movement.dodge","volume":0.72,"pitch":0.26},{"cue":"ritual.molt","volume":0.42,"pitch":0.35}],"hit_target":[{"cue":"combat.hit.impact","volume":0.85,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}],"hit_obstacle":[{"cue":"combat.hit.impact","volume":0.62,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}],"expire":[{"cue":"combat.hit.impact","volume":0.62,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}]}}', 'ico_equipment', NULL, 'ranged', 1),
('tucum_blowgun', 'Zarabatana de Tucum', 'Cano leve de palmeira para disparos rápidos com espinhos.',
 'equipment', 'weapon', 'common', 1, 45, 18, 100, 0.0, 0.0, 0.0, 0, 3, 0, 0, 8.5, 0.0, '{"vfx_profile":"thorn_dart","hit_weight":"light","attack_speed_bonus":0.15,"projectile_speed_key":"ranged_blowgun_speed_mps","projectile_range_key":"ranged_blowgun_range_m","sfx":{"launch":[{"cue":"movement.dodge","volume":0.62,"pitch":0.42}],"hit_obstacle":[{"cue":"combat.hit.chop","volume":0.45,"pitch":0.22}]}}', 'ico_equipment', NULL, 'ranged', 1),
('obsidian_blade', 'Lâmina de Obsidiana', 'Fio negro silencioso moldado para golpes pelas costas.',
 'equipment', 'weapon', 'common', 1, 45, 18, 100, 0.0, 0.0, 0.0, 0, 3, 0, 0, 8.5, 0.0, '{"vfx_profile":"obsidian_blade","hit_weight":"light","sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.68,"pitch":0.30}]}}', 'ico_equipment', NULL, 'melee', 1),
('bone_claw', 'Garra de Osso', 'Empunhadura curta feita para botes velozes e esquivas.',
 'equipment', 'weapon', 'common', 1, 45, 18, 100, 0.0, 0.0, 0.0, 0, 2, 1, 0, 8.5, 0.0, '{"vfx_profile":"bone_claws","hit_weight":"light","sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.72,"pitch":0.24},{"cue":"combat.melee.slash","volume":0.52,"pitch":0.34,"min_variation":2}]}}', 'ico_equipment', NULL, 'melee', 1),
('basalt_maul', 'Malho de Basalto', 'Arma forjada nas serras da Pedreira das Águas.',
 'equipment', 'weapon', 'rare', 1, 120, 48, 120, 0.0, 0.0, 0.0, 4, 0, 2, 0, 20.0, 4.0, '{"vfx_profile":"basalt_maul","hit_weight":"heavy","sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.86,"pitch":-0.26},{"cue":"combat.hit.impact","volume":0.34,"pitch":-0.34,"forward_m":1.4}]}}', 'ico_equipment', NULL, 'melee', 3),
('igapo_staff', 'Cajado do Igapó', 'Madeira alagada de raiz aérea que concentra chuva e raio.',
 'equipment', 'weapon', 'rare', 1, 120, 48, 120, 0.0, 0.0, 0.0, 0, 0, 2, 5, 21.0, 0.0, '{"vfx_profile":"igapo_bolt","hit_weight":"medium","projectile_speed_key":"ranged_staff_speed_mps","projectile_range_key":"ranged_staff_range_m","sfx":{"launch":[{"cue":"movement.dodge","volume":0.72,"pitch":0.26},{"cue":"ritual.molt","volume":0.42,"pitch":0.35}],"hit_target":[{"cue":"combat.hit.impact","volume":0.85,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}],"hit_obstacle":[{"cue":"combat.hit.impact","volume":0.62,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}],"expire":[{"cue":"combat.hit.impact","volume":0.62,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}]}}', 'ico_equipment', NULL, 'ranged', 3),
('paxiuba_blowgun', 'Zarabatana de Paxiúba', 'Cano longo de paxiúba talhado para disparos de alta precisão.',
 'equipment', 'weapon', 'rare', 1, 120, 48, 120, 0.0, 0.0, 0.0, 0, 5, 0, 2, 22.0, 0.0, '{"vfx_profile":"paxiuba_dart","hit_weight":"light","attack_speed_bonus":0.25,"projectile_speed_key":"ranged_blowgun_speed_mps","projectile_range_key":"ranged_blowgun_range_m","sfx":{"launch":[{"cue":"movement.dodge","volume":0.62,"pitch":0.42}],"hit_obstacle":[{"cue":"combat.hit.chop","volume":0.45,"pitch":0.22}]}}', 'ico_equipment', NULL, 'ranged', 3),
('cold_ash_blade', 'Adaga de Cinza-Fria', 'Lâmina temperada em cinza antiga que corta sem ruído.',
 'equipment', 'weapon', 'rare', 1, 120, 48, 120, 0.0, 0.0, 0.0, 0, 5, 2, 0, 22.0, 0.0, '{"vfx_profile":"cold_ash_blade","hit_weight":"light","attack_speed_bonus":0.12,"sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.68,"pitch":0.30}]}}', 'ico_equipment', NULL, 'melee', 3),
('harpia_claws', 'Garras de Harpia', 'Lâminas curvas de osso e cipó feitas para rasgar em movimento.',
 'equipment', 'weapon', 'rare', 1, 120, 48, 120, 0.0, 0.0, 0.0, 0, 4, 3, 0, 21.0, 0.0, '{"vfx_profile":"harpia_claws","hit_weight":"light","attack_speed_bonus":0.15,"sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.72,"pitch":0.24},{"cue":"combat.melee.slash","volume":0.52,"pitch":0.34,"min_variation":2}]}}', 'ico_equipment', NULL, 'melee', 3),
('ancients_spear', 'Lança dos Antigos', 'Relíquia recuperada junto aos guardiões da Borda dos Antigos.',
 'equipment', 'weapon', 'relic', 1, 225, 90, 140, 0.0, 0.0, 0.0, 4, 4, 4, 0, 40.0, 5.0, '{"vfx_profile":"relic_spear","hit_weight":"medium","attack_speed_bonus":0.10,"range_key":"spear_attack_range_m","sfx":{"swing":[{"cue":"combat.melee.slash","volume":0.74,"pitch":0.10}]}}', 'ico_equipment', NULL, 'melee', 5),
('ancients_rod', 'Cajado-Espinho dos Antigos', 'Relíquia antiga que dispara rajadas à distância sem perder o ritmo.',
 'equipment', 'weapon', 'relic', 1, 225, 90, 140, 0.0, 0.0, 0.0, 0, 4, 4, 4, 40.0, 5.0, '{"vfx_profile":"relic_rod","hit_weight":"medium","attack_speed_bonus":0.12,"projectile_speed_key":"ranged_staff_speed_mps","projectile_range_key":"ranged_staff_range_m","sfx":{"launch":[{"cue":"movement.dodge","volume":0.72,"pitch":0.26},{"cue":"ritual.molt","volume":0.42,"pitch":0.35}],"hit_target":[{"cue":"combat.hit.impact","volume":0.85,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}],"hit_obstacle":[{"cue":"combat.hit.impact","volume":0.62,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}],"expire":[{"cue":"combat.hit.impact","volume":0.62,"pitch":0.16},{"cue":"water.splash","volume":0.38,"pitch":0.22}]}}', 'ico_equipment', NULL, 'ranged', 5),

-- Outfits ('outfit' slot)
('fiber_cloak', 'Manto de Fibra', 'Tecido de entrecasca leve que protege sem travar os passos.',
 'equipment', 'outfit', 'common', 1, 45, 18, 100, 0.0, 0.0, 0.0, 0, 1, 2, 0, 0.0, 7.0, '{}', 'ico_equipment', NULL, NULL, 1),
('dryleaf_cape', 'Capa de Folha-Seca', 'Camuflagem leve costurada na Vila dos Espinhos.',
 'equipment', 'outfit', 'common', 1, 65, 26, 100, 0.0, 0.0, 0.0, 0, 2, 1, 1, 0.0, 11.0, '{}', 'ico_equipment', NULL, NULL, 2),
('caiman_cuirass', 'Couraça de Couro-de-Jacaré', 'Placas rígidas tratadas em óleo de andiroba.',
 'equipment', 'outfit', 'rare', 1, 110, 44, 120, 0.0, 0.0, 0.0, 1, 0, 5, 0, 0.0, 20.0, '{}', 'ico_equipment', NULL, NULL, 3),
('igapo_storm_mantle', 'Manto da Tormenta', 'Veste rara do Igapó que resiste à chuva pesada e ao Breu.',
 'equipment', 'outfit', 'relic', 1, 160, 64, 130, 0.0, 0.0, 0.0, 0, 2, 3, 4, 0.0, 29.0, '{}', 'ico_equipment', NULL, NULL, 4),

-- Talismans ('talisman' slot)
('jaguar_tooth', 'Dente de Onça', 'Presa marcada com urucum que aguça o instinto de caça.',
 'equipment', 'talisman', 'common', 1, 35, 14, 80, 0.0, 0.0, 0.0, 1, 2, 0, 0, 3.0, 0.0, '{}', 'ico_equipment', NULL, NULL, 1),
('river_stone', 'Pedra de Rio', 'Seixo polido pela correnteza que firma o corpo e a mente.',
 'equipment', 'talisman', 'common', 1, 50, 20, 80, 0.0, 0.0, 0.0, 0, 0, 2, 2, 0.0, 6.0, '{}', 'ico_equipment', NULL, NULL, 2),
('samauma_seed', 'Semente de Samaúma', 'Relíquia antiga que amplia a reserva de Seiva e Vitalidade.',
 'equipment', 'talisman', 'rare', 1, 105, 42, 100, 0.0, 0.0, 0.0, 1, 1, 3, 3, 4.0, 10.0, '{}', 'ico_equipment', NULL, NULL, 4),
('harpia_plume', 'Pluma de Harpia', 'Pena das copas altas que acelera golpes críticos e precisão.',
 'equipment', 'talisman', 'rare', 1, 105, 42, 100, 0.0, 0.0, 0.0, 0, 4, 1, 2, 12.0, 4.0, '{}', 'ico_equipment', NULL, NULL, 4),
('dead_lights_core', 'Núcleo das Luzes Mortas', 'Estilhaço vitrificado arrancado de Anhangá-Vazio. Pulsa com força fria e amplifica todos os caminhos elementais.',
 'equipment', 'talisman', 'relic', 1, 0, 140, 160, 0.0, 0.0, 0.0, 4, 4, 4, 4, 8.0, 6.0, '{}', 'ico_equipment', NULL, NULL, 5);

-- Link starting weapons onto the 5 playable classes (FK validated)
UPDATE classes SET starting_weapon_id = 'itauba_club'    WHERE id = 'stone_warden';
UPDATE classes SET starting_weapon_id = 'storm_staff'    WHERE id = 'season_shaman';
UPDATE classes SET starting_weapon_id = 'tucum_blowgun'  WHERE id = 'thorn_hunter';
UPDATE classes SET starting_weapon_id = 'obsidian_blade' WHERE id = 'ash_stalker';
UPDATE classes SET starting_weapon_id = 'bone_claw'      WHERE id = 'beast_runner';

-- Each weapon belongs to one path, so the path's attack/cast sheet always shows a matching weapon (D30).
-- The Lança dos Antigos and Cajado-Espinho dos Antigos stay any-path relics (required_class_id NULL).
UPDATE items SET required_class_id = 'stone_warden'  WHERE id IN ('itauba_club', 'basalt_maul');
UPDATE items SET required_class_id = 'season_shaman' WHERE id IN ('storm_staff', 'igapo_staff');
UPDATE items SET required_class_id = 'thorn_hunter'  WHERE id IN ('tucum_blowgun', 'paxiuba_blowgun');
UPDATE items SET required_class_id = 'ash_stalker'   WHERE id IN ('obsidian_blade', 'cold_ash_blade');
UPDATE items SET required_class_id = 'beast_runner'  WHERE id IN ('bone_claw', 'harpia_claws');
