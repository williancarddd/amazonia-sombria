-- 6 Mata-Mae regions + 1 final boss arena (GDD_ESQUELETO.md Bloco 1)
-- Ambience beds are no longer per zone: they come from the Tiled `Atmosphere` areas and the presets of
-- Content/Rendering/atmospheres.json (ESPECIFICACAO_TECNICA.md §8.20.11, D28). Regional music is out of scope.
INSERT INTO zones (id, display_name, description, element_id, unlock_order, enemy_tier, night_danger_mult, is_boss_arena, is_unlocked_initially, combat_music_cue) VALUES
('master_clearing', 'Clareira do Mestre',   'Refúgio sob a samaúma antiga onde os cinco caminhos começam.', NULL,      1, 1, 1.0, 0, 1, 'aud_mus_combat'),
('jaguar_village',  'Aldeia da Onça',       'Margens fechadas de rio vigiadas pelos caçadores da mata.',    'animals', 2, 1, 1.2, 0, 0, 'aud_mus_combat'),
('thorn_village',   'Vila dos Espinhos',    'Selva fechada de cipós e arbustos onde cada passo exige calma.', 'flora',   3, 2, 1.3, 0, 0, 'aud_mus_combat'),
('water_quarry',    'Pedreira das Águas',   'Serras de basalto e quedas d''água marcadas por contos antigos.','stone',   4, 3, 1.4, 0, 0, 'aud_mus_combat'),
('season_igapo',    'Igapó das Estações',   'Mata alagada sob tormenta onde o Breu se fecha sem aviso.',      'seasons', 5, 4, 1.8, 0, 0, 'aud_mus_combat'),
('ancients_edge',   'Borda dos Antigos',    'Ruínas suspensas tomadas por cinza e silêncio dos Sem-Volta.',   'dead',    6, 5, 2.0, 0, 0, 'aud_mus_combat'),
('lights_crater',   'Cratera das Luzes',    'Ferida pré-histórica da Rasgadura onde o Faminto desperta.',     NULL,      7, 5, 2.2, 1, 0, 'aud_mus_combat');
