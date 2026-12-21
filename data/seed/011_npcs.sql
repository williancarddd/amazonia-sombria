-- 8 Official Named Characters (GDD_ROTEIRO_MISSOES.md & GDD_DICIONARIO.md §12)
INSERT INTO npcs (
    id, display_name, title, role, zone_id, element_id,
    gift_skill_id, same_element_mastery_skill_id,
    portrait_asset_id, sprite_asset_id, voice_cue
) VALUES
('master_kaue',      'Ancião Kauê',       'O Velho da Clareira',   'mentor',           'master_clearing', NULL,      NULL,                  NULL,                     'ui_dialogue_portraits',      'char_master_kaue',      'voice.male'),
('mother_yara',      'Yara',              'Mãe Desaparecida',      'story',            NULL,              NULL,      NULL,                  NULL,                     'ui_dialogue_portraits',       NULL,                'voice.female'),
('shaman_jaguara',   'Pajé Jaguara',      'Guardião da Onça',      'village_guardian', 'jaguar_village',  'animals', 'gift_animals_pounce', 'mastery_animals_instinct','ui_dialogue_portraits',   'char_village_npcs',   'voice.male'),
('merchant_tupiara', 'Mascate Tupiara',   'Mercador da Mata',      'merchant',         'jaguar_village',  NULL,      NULL,                  NULL,                     'ui_dialogue_portraits',   'char_village_npcs',   'voice.male'),
('guardian_araca',   'Guardiã Araçá',     'Vigília dos Espinhos',  'village_guardian', 'thorn_village',   'flora',   'gift_flora_barbs',    'mastery_flora_venom',    'ui_dialogue_portraits',     'char_village_npcs',     'voice.female'),
('elder_itajuba',    'Ancião Itajubá',    'Guardião da Pedreira',  'village_guardian', 'water_quarry',    'stone',   'gift_stone_wave',     'mastery_stone_heart',    'ui_dialogue_portraits',   'char_village_npcs',   'voice.male'),
('shaman_iaracaba',  'Xamã Iaraçaba',     'Voz das Estações',      'village_guardian', 'season_igapo',    'seasons', 'gift_seasons_gust',   'mastery_seasons_cycle',  'ui_dialogue_portraits',  'char_village_npcs',  'voice.female'),
('guardian_moacir',  'Guardião Moacir',   'Guarda dos Sem-Volta',  'village_guardian', 'ancients_edge',   'dead',    'gift_dead_veil',      'mastery_dead_silence',   'ui_dialogue_portraits',    'char_village_npcs',    'voice.male');
