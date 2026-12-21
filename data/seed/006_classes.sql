-- 5 Playable elemental classes with D11 power weights (GDD_ESQUELETO.md Bloco 3 & 4)
INSERT INTO classes (
    id, element_id, role, display_name, fantasy_summary,
    base_health, base_sap, base_strength, base_dexterity, base_vitality, base_spirit,
    starting_weapon_id, palette_variant,
    power_weight_strength, power_weight_dexterity, power_weight_vitality, power_weight_spirit,
    is_enabled
) VALUES
('stone_warden',  'stone',   'aoe_damage', 'Caminho da Pedra',    'Quebro o chão sob vários inimigos de uma vez.',         120,  60, 10,  4,  8,  4, NULL, 'stone_ochre',  1.0, 0.0, 0.0, 0.0, 1),
('season_shaman', 'seasons', 'control',    'Caminho das Estações','Dobro chuva, vento e névoa para ditar o ritmo da luta.', 95,  90,  4,  6,  6, 10, NULL, 'seasons_blue', 0.0, 0.0, 0.0, 1.0, 1),
('thorn_hunter',  'flora',   'ranged',     'Caminho da Flora',    'Abato a ameaça antes que chegue perto.',                 90,  75,  4, 10,  5,  7, NULL, 'flora_green',  0.0, 1.0, 0.0, 0.0, 1),
('ash_stalker',   'dead',    'stealth',    'Caminho dos Mortos',  'Desapareço na cinza e finalizo pelas costas.',           95,  70,  5, 10,  5,  6, NULL, 'dead_ash',     0.0, 1.0, 0.0, 0.0, 1),
('beast_runner',  'animals', 'agile',      'Caminho dos Animais', 'Caço em movimento, entrando e saindo sem ser tocado.',  105,  65,  6,  9,  8,  3, NULL, 'animals_gold', 0.0, 0.5, 0.5, 0.0, 1);
