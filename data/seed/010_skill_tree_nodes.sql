-- Bifurcated skill trees ('Raízes do Caminho', R-6, owner decision V61 on the V53 proposal):
--   * Grau 1 root, granted when the path is chosen at the Totem;
--   * a free "1 of 2" choice at every EVEN Grau 2..14 (R-6 exclusivity per Grau); every node's parent is the
--     class root (V61/D3), so no Grau locks the choice of another one; sides have no fixed meaning (D11);
--   * point_cost 1, except the Grau 14 apex (a passive with a drawback) which costs 2 (V61 package C).
-- Skill points: 1 per even Grau (003_level_progression.sql) + 1 from the same-element Mastery = 8 points for the
-- 7 choices (6 x 1 + the apex 2). Grau 6/10 = modifiers, Grau 8 = new active | passive, Grau 12 = passive | new active.
INSERT INTO skill_tree_nodes (id, class_id, required_level, branch_side, skill_id, parent_node_id, point_cost) VALUES
-- Stone Warden (Pedra)
('stone_lv1_root',     'stone_warden',   1, 'root',   'basalt_stomp',      NULL,                1),
('stone_lv2_left',     'stone_warden',   2, 'left',   'ridge_fissure',     'stone_lv1_root',    1),
('stone_lv2_right',    'stone_warden',   2, 'right',  'rock_shell',        'stone_lv1_root',    1),
('stone_lv4_left',     'stone_warden',   4, 'left',   'slab_rain',         'stone_lv1_root',    1),
('stone_lv4_right',    'stone_warden',   4, 'right',  'seismic_rupture',   'stone_lv1_root',    1),
('stone_lv6_left',     'stone_warden',   6, 'left',   'deep_stomp',        'stone_lv1_root',    1),
('stone_lv6_right',    'stone_warden',   6, 'right',  'crushing_stomp',    'stone_lv1_root',    1),
('stone_lv8_left',     'stone_warden',   8, 'left',   'shard_burst',       'stone_lv1_root',    1),
('stone_lv8_right',    'stone_warden',   8, 'right',  'living_basalt',     'stone_lv1_root',    1),
('stone_lv10_left',    'stone_warden',  10, 'left',   'thick_vein',        'stone_lv1_root',    1),
('stone_lv10_right',   'stone_warden',  10, 'right',  'quick_vein',        'stone_lv1_root',    1),
('stone_lv12_left',    'stone_warden',  12, 'left',   'patient_rock',      'stone_lv1_root',    1),
('stone_lv12_right',   'stone_warden',  12, 'right',  'landslide',         'stone_lv1_root',    1),
('stone_lv14_left',    'stone_warden',  14, 'left',   'ridge_weight',      'stone_lv1_root',    2),
('stone_lv14_right',   'stone_warden',  14, 'right',  'unyielding_ridge',  'stone_lv1_root',    2),

-- Season Shaman (Estações)
('seasons_lv1_root',   'season_shaman',  1, 'root',   'flood_mire',        NULL,                1),
('seasons_lv2_left',   'season_shaman',  2, 'left',   'ebb_whirl',         'seasons_lv1_root',  1),
('seasons_lv2_right',  'season_shaman',  2, 'right',  'blinding_mist',     'seasons_lv1_root',  1),
('seasons_lv4_left',   'season_shaman',  4, 'left',   'storm_crack',       'seasons_lv1_root',  1),
('seasons_lv4_right',  'season_shaman',  4, 'right',  'wind_cut',          'seasons_lv1_root',  1),
('seasons_lv6_left',   'season_shaman',  6, 'left',   'deep_mire',         'seasons_lv1_root',  1),
('seasons_lv6_right',  'season_shaman',  6, 'right',  'wide_mire',         'seasons_lv1_root',  1),
('seasons_lv8_left',   'season_shaman',  8, 'left',   'torrent',           'seasons_lv1_root',  1),
('seasons_lv8_right',  'season_shaman',  8, 'right',  'lingering_mist',    'seasons_lv1_root',  1),
('seasons_lv10_left',  'season_shaman', 10, 'left',   'strong_ebb',        'seasons_lv1_root',  1),
('seasons_lv10_right', 'season_shaman', 10, 'right',  'quick_ebb',         'seasons_lv1_root',  1),
('seasons_lv12_left',  'season_shaman', 12, 'left',   'flood_sap',         'seasons_lv1_root',  1),
('seasons_lv12_right', 'season_shaman', 12, 'right',  'great_flood',       'seasons_lv1_root',  1),
('seasons_lv14_left',  'season_shaman', 14, 'left',   'storm_eye',         'seasons_lv1_root',  2),
('seasons_lv14_right', 'season_shaman', 14, 'right',  'seasons_wheel',     'seasons_lv1_root',  2),

-- Thorn Hunter (Flora)
('flora_lv1_root',     'thorn_hunter',   1, 'root',   'thorn_burst',       NULL,                1),
('flora_lv2_left',     'thorn_hunter',   2, 'left',   'timbo_dart',        'flora_lv1_root',    1),
('flora_lv2_right',    'thorn_hunter',   2, 'right',  'snap_seed',         'flora_lv1_root',    1),
('flora_lv4_left',     'thorn_hunter',   4, 'left',   'vine_whip',         'flora_lv1_root',    1),
('flora_lv4_right',    'thorn_hunter',   4, 'right',  'nettle_rain',       'flora_lv1_root',    1),
('flora_lv6_left',     'thorn_hunter',   6, 'left',   'cutting_burst',     'flora_lv1_root',    1),
('flora_lv6_right',    'thorn_hunter',   6, 'right',  'light_burst',       'flora_lv1_root',    1),
('flora_lv8_left',     'thorn_hunter',   8, 'left',   'tucum_spine',       'flora_lv1_root',    1),
('flora_lv8_right',    'thorn_hunter',   8, 'right',  'timbo_tip',         'flora_lv1_root',    1),
('flora_lv10_left',    'thorn_hunter',  10, 'left',   'sticky_sap',        'flora_lv1_root',    1),
('flora_lv10_right',   'thorn_hunter',  10, 'right',  'quick_sprout',      'flora_lv1_root',    1),
('flora_lv12_left',    'thorn_hunter',  12, 'left',   'held_sap',          'flora_lv1_root',    1),
('flora_lv12_right',   'thorn_hunter',  12, 'right',  'acid_sap_shot',     'flora_lv1_root',    1),
('flora_lv14_left',    'thorn_hunter',  14, 'left',   'true_thorn',        'flora_lv1_root',    2),
('flora_lv14_right',   'thorn_hunter',  14, 'right',  'thorn_trail',       'flora_lv1_root',    2),

-- Ash Stalker (Mortos)
('dead_lv1_root',      'ash_stalker',    1, 'root',   'whisper_blade',     NULL,                1),
('dead_lv2_left',      'ash_stalker',    2, 'left',   'ash_veil',          'dead_lv1_root',     1),
('dead_lv2_right',     'ash_stalker',    2, 'right',  'grave_mark',        'dead_lv1_root',     1),
('dead_lv4_left',      'ash_stalker',    4, 'left',   'shadowless_step',   'dead_lv1_root',     1),
('dead_lv4_right',     'ash_stalker',    4, 'right',  'death_echo',        'dead_lv1_root',     1),
('dead_lv6_left',      'ash_stalker',    6, 'left',   'frozen_blade',      'dead_lv1_root',     1),
('dead_lv6_right',     'ash_stalker',    6, 'right',  'long_blade',        'dead_lv1_root',     1),
('dead_lv8_left',      'ash_stalker',    8, 'left',   'bound_soul',        'dead_lv1_root',     1),
('dead_lv8_right',     'ash_stalker',    8, 'right',  'cold_echo',         'dead_lv1_root',     1),
('dead_lv10_left',     'ash_stalker',   10, 'left',   'deep_veil',         'dead_lv1_root',     1),
('dead_lv10_right',    'ash_stalker',   10, 'right',  'quick_veil',        'dead_lv1_root',     1),
('dead_lv12_left',     'ash_stalker',   12, 'left',   'shadow_edge',       'dead_lv1_root',     1),
('dead_lv12_right',    'ash_stalker',   12, 'right',  'cold_cut',          'dead_lv1_root',     1),
('dead_lv14_left',     'ash_stalker',   14, 'left',   'last_whisper',      'dead_lv1_root',     2),
('dead_lv14_right',    'ash_stalker',   14, 'right',  'dark_step',         'dead_lv1_root',     2),

-- Beast Runner (Animais)
('animals_lv1_root',   'beast_runner',   1, 'root',   'jaguar_pounce',     NULL,                1),
('animals_lv2_left',   'beast_runner',   2, 'left',   'serpent_evasion',   'animals_lv1_root',  1),
('animals_lv2_right',  'beast_runner',   2, 'right',  'hunter_scent',      'animals_lv1_root',  1),
('animals_lv4_left',   'beast_runner',   4, 'left',   'harpia_swoop',      'animals_lv1_root',  1),
('animals_lv4_right',  'beast_runner',   4, 'right',  'canopy_leap',       'animals_lv1_root',  1),
('animals_lv6_left',   'beast_runner',   6, 'left',   'true_pounce',       'animals_lv1_root',  1),
('animals_lv6_right',  'beast_runner',   6, 'right',  'quick_pounce',      'animals_lv1_root',  1),
('animals_lv8_left',   'beast_runner',   8, 'left',   'anaconda_coil',     'animals_lv1_root',  1),
('animals_lv8_right',  'beast_runner',   8, 'right',  'wide_claws',        'animals_lv1_root',  1),
('animals_lv10_left',  'beast_runner',  10, 'left',   'serpent_skin',      'animals_lv1_root',  1),
('animals_lv10_right', 'beast_runner',  10, 'right',  'quick_scent',       'animals_lv1_root',  1),
('animals_lv12_left',  'beast_runner',  12, 'left',   'open_claws',        'animals_lv1_root',  1),
('animals_lv12_right', 'beast_runner',  12, 'right',  'otter_hunt',        'animals_lv1_root',  1),
('animals_lv14_left',  'beast_runner',  14, 'left',   'jaguar_heart',      'animals_lv1_root',  2),
('animals_lv14_right', 'beast_runner',  14, 'right',  'tanned_hide',       'animals_lv1_root',  2);
