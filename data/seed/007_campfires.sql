-- Manual save & respawn campfires ('Fogueiras de Pedra', P34/P41)
-- World coordinates are optional fallbacks; Tiled maps own authoritative placements at runtime (D3/D16).
INSERT INTO campfires (id, zone_id, display_name, world_x, world_y, world_z, allows_respec) VALUES
('campfire_master_clearing', 'master_clearing', 'Fogueira da Clareira',   0.0,  0.0,   0.0, 1),
('campfire_jaguar_village',  'jaguar_village',  'Fogueira da Margem',     NULL, NULL,  NULL, 0),
('campfire_thorn_village',   'thorn_village',   'Fogueira dos Espinhos',  NULL, NULL,  NULL, 0),
('campfire_water_quarry',    'water_quarry',    'Fogueira da Pedreira',   NULL, NULL,  NULL, 0),
('campfire_season_igapo',    'season_igapo',    'Fogueira do Igapó',      NULL, NULL,  NULL, 0),
('campfire_ancients_edge',   'ancients_edge',   'Fogueira dos Antigos',   NULL, NULL,  NULL, 0),
('campfire_lights_crater',   'lights_crater',   'Marco da Cratera',       NULL, NULL,  NULL, 0);
