-- Trade Huts ('Cabanas de Troca', P30: 1 per unlocked region, adapted to biome + extracts & repair scrolls)
INSERT INTO shops (id, zone_id, npc_id, display_name) VALUES
('shop_jaguar_village', 'jaguar_village', 'merchant_tupiara', 'Cabana da Margem'),
('shop_thorn_village',  'thorn_village',  'merchant_tupiara', 'Cabana dos Espinhos'),
('shop_water_quarry',   'water_quarry',   'merchant_tupiara', 'Cabana da Pedreira'),
('shop_season_igapo',   'season_igapo',   'merchant_tupiara', 'Cabana do Igapó'),
('shop_ancients_edge',  'ancients_edge',  'merchant_tupiara', 'Cabana dos Antigos');

INSERT INTO shop_inventory (shop_id, item_id, price_override, unlock_mission_id, stock_limit) VALUES
-- Aldeia da Onça
('shop_jaguar_village', 'dragonblood_extract', NULL, NULL, NULL),
('shop_jaguar_village', 'guarana_broth',       NULL, NULL, NULL),
('shop_jaguar_village', 'repair_scroll',       NULL, NULL, NULL),
('shop_jaguar_village', 'ash_travel_scroll',   NULL, NULL, NULL),
('shop_jaguar_village', 'fiber_cloak',         NULL, NULL, 1),
('shop_jaguar_village', 'jaguar_tooth',        NULL, NULL, 1),

-- Vila dos Espinhos
('shop_thorn_village',  'dragonblood_extract', NULL, NULL, NULL),
('shop_thorn_village',  'guarana_broth',       NULL, NULL, NULL),
('shop_thorn_village',  'repair_scroll',       NULL, NULL, NULL),
('shop_thorn_village',  'ash_travel_scroll',   NULL, NULL, NULL),
('shop_thorn_village',  'dryleaf_cape',        NULL, 'm2_riverbank', 1),
('shop_thorn_village',  'river_stone',         NULL, 'm2_riverbank', 1),

-- Pedreira das Águas
('shop_water_quarry',   'dragonblood_extract', NULL, NULL, NULL),
('shop_water_quarry',   'guarana_broth',       NULL, NULL, NULL),
('shop_water_quarry',   'repair_scroll',       NULL, NULL, NULL),
('shop_water_quarry',   'ash_travel_scroll',   NULL, NULL, NULL),
('shop_water_quarry',   'basalt_maul',         NULL, 'm3_thorns', 1),
('shop_water_quarry',   'igapo_staff',         NULL, 'm3_thorns', 1),
('shop_water_quarry',   'paxiuba_blowgun',     NULL, 'm3_thorns', 1),
('shop_water_quarry',   'cold_ash_blade',      NULL, 'm3_thorns', 1),
('shop_water_quarry',   'harpia_claws',        NULL, 'm3_thorns', 1),
('shop_water_quarry',   'caiman_cuirass',      NULL, 'm3_thorns', 1),

-- Igapó das Estações
('shop_season_igapo',   'dragonblood_extract', NULL, NULL, NULL),
('shop_season_igapo',   'guarana_broth',       NULL, NULL, NULL),
('shop_season_igapo',   'repair_scroll',       NULL, NULL, NULL),
('shop_season_igapo',   'ash_travel_scroll',   NULL, NULL, NULL),
('shop_season_igapo',   'samauma_seed',        NULL, 'm4_quarry', 1),
('shop_season_igapo',   'harpia_plume',        NULL, 'm4_quarry', 1),
('shop_season_igapo',   'igapo_storm_mantle',  NULL, 'm5_igapo',  1),

-- Borda dos Antigos
('shop_ancients_edge',  'dragonblood_extract', NULL, NULL, NULL),
('shop_ancients_edge',  'guarana_broth',       NULL, NULL, NULL),
('shop_ancients_edge',  'repair_scroll',       NULL, NULL, NULL),
('shop_ancients_edge',  'ash_travel_scroll',   NULL, NULL, NULL),
('shop_ancients_edge',  'ancients_spear',      NULL, 'm6_dark_night', 1),
('shop_ancients_edge',  'ancients_rod',        NULL, 'm6_dark_night', 1);

-- V05: the starting weapon may be sold, and the village hut sells each path's own weapon back. Every path
-- sees only its own weapon here (required_class_id, D30); stock is unlimited so a sold weapon is never lost.
INSERT INTO shop_inventory (shop_id, item_id, price_override, unlock_mission_id, stock_limit) VALUES
('shop_jaguar_village', 'itauba_club',    NULL, NULL, NULL),
('shop_jaguar_village', 'storm_staff',    NULL, NULL, NULL),
('shop_jaguar_village', 'tucum_blowgun',  NULL, NULL, NULL),
('shop_jaguar_village', 'obsidian_blade', NULL, NULL, NULL),
('shop_jaguar_village', 'bone_claw',      NULL, NULL, NULL);
