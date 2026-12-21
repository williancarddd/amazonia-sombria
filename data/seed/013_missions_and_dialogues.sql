-- Official M1..M8 Main Story Missions, Objectives, Dialogues and 4 Fear Clues (GDD_ROTEIRO_MISSOES.md)
INSERT INTO missions (
    id, sequence_order, is_main_story, display_name, summary, zone_id, giver_npc_id,
    recommended_level, forced_time_of_day, target_duration_minutes,
    reward_xp, reward_amber, reward_item_id, reward_skill_id, unlocks_zone_id, prerequisite_mission_id
) VALUES
('m1_clearing',    1, 1, 'O Chamado da Clareira',          'Desperte seu caminho no Totem, treine contra os Vultos-Tocados e volte ao Ancião Kauê junto à Fogueira da Clareira.', 'master_clearing', 'master_kaue',      1, 'day',   7,  180,  50, 'bone_vine_amulet',  NULL,                  'jaguar_village', NULL),
('m2_riverbank',   2, 1, 'Rastros na Margem',              'Investigue o sumiço dos caçadores na Aldeia da Onça, recolha pertences e limpe a ponte.',        'jaguar_village',  'shaman_jaguara',   2, 'day',   8,  260,  85, NULL,                'gift_animals_pounce', 'thorn_village',  'm1_clearing'),
('m3_thorns',      3, 1, 'O Que Sobrou Entre os Espinhos', 'Infiltre a mata fechada na Boca da Noite e escolte o coletor preso na ravina oeste.',            'thorn_village',   'guardian_araca',   4, 'dusk',  9,  340, 130, 'smoke_gourd',       'gift_flora_barbs',    'water_quarry',   'm2_riverbank'),
('m4_quarry',      4, 1, 'A Voz na Pedreira',              'Alinhe as três pedras-selo na cachoeira e enfrente O Eco da Voz na gruta tomada pela Bruma.',    'water_quarry',    'elder_itajuba',    5, 'mist', 10,  460, 120, NULL,                'gift_stone_wave',     'season_igapo',   'm3_thorns'),
('m5_igapo',       5, 1, 'O Peso das Estações',            'Abata as quatro Feras-Tortas que guardam os focos de Fungo-Bruma no Igapó sob tormenta antes que a escuridão avance.',       'season_igapo',    'master_kaue',      7, 'storm', 9,  560, 150, 'igapo_storm_mantle','gift_seasons_gust',   NULL,             'm4_quarry'),
('m6_dark_night',  6, 1, 'A Noite Sem Nome',               'Defenda a Fogueira de Pedra contra três ondas de Ecos-Famintos durante o Breu.',                   'season_igapo',    'merchant_tupiara', 8, 'night', 8,  440, 145, 'copaiba_lantern',   NULL,                  'ancients_edge',  'm5_igapo'),
('m7_no_return',   7, 1, 'O Caminho dos Sem-Volta',        'Atravesse as ruínas suspensas com a Lanterna de Copaíba e vença a Guarda dos Sem-Volta.',        'ancients_edge',   'guardian_moacir',  9, 'night',10,  520, 165, 'rift_amulet',       'gift_dead_veil',      'lights_crater',  'm6_dark_night'),
('m8_dead_lights', 8, 1, 'As Luzes Mortas',                'Desça à Cratera das Luzes e encerre o ciclo de cinquenta anos de Anhangá-Vazio.',                'lights_crater',   'master_kaue',     10, 'night',10,  750, 220, NULL,                NULL,                  NULL,             'm7_no_return');

INSERT INTO mission_objectives (id, mission_id, step_order, objective_type, display_text, target_id, required_count, marker_world_x, marker_world_z) VALUES
-- M1
('m1_obj1', 'm1_clearing',    1, 'talk',         'Ouvir o Ancião Kauê na Clareira',                    'dlg_m1_intro',         1,   0.0,  -4.0),
('m1_obj2', 'm1_clearing',    2, 'choose_class', 'Tocar o Totem dos Cinco Caminhos e escolher classe', NULL,                   1,   4.0,  -2.0),
('m1_obj3', 'm1_clearing',    3, 'eliminate',    'Derrotar os Vultos-Tocados na borda da clareira',    'touched_shade',        2,  10.0,   6.0),
('m1_obj4', 'm1_clearing',    4, 'talk',         'Retornar ao Ancião Kauê junto à fogueira',           'dlg_m1_outro',         1,   0.0,  -4.0),
-- M2
('m2_obj1', 'm2_riverbank',   1, 'talk',         'Falar com o Pajé Jaguara na Aldeia da Onça',         'dlg_m2_intro',         1,  NULL,  NULL),
('m2_obj2', 'm2_riverbank',   2, 'collect',      'Recolher pertences dos caçadores na margem',         'hunter_tracks_bundle', 3,  NULL,  NULL),
('m2_obj3', 'm2_riverbank',   3, 'eliminate',    'Eliminar os Cuspidores de Timbó na ponte',           'timbo_spitter',        3,  NULL,  NULL),
('m2_obj4', 'm2_riverbank',   4, 'talk',         'Retornar ao Pajé Jaguara',                           'dlg_m2_outro',         1,  NULL,  NULL),
-- M3
('m3_obj1', 'm3_thorns',      1, 'talk',         'Ouvir a Guardiã Araçá na Vila dos Espinhos',         'dlg_m3_intro',         1,  NULL,  NULL),
('m3_obj2', 'm3_thorns',      2, 'stealth',      'Passar sem alarme pelos arbustos da ravina oeste',   'thorn_ravine_stealth', 1,  NULL,  NULL),
('m3_obj_clue', 'm3_thorns',  3, 'talk',         'Investigar o Rastro de Medo antes da ravina',        'clue_m3_amulet',       1,  NULL,  NULL),
('m3_obj3', 'm3_thorns',      4, 'escort',       'Escoltar o coletor sobrevivente até a saída',        'thorn_collector',      1,  NULL,  NULL),
('m3_obj4', 'm3_thorns',      5, 'talk',         'Mostrar o amuleto antigo à Guardiã Araçá',           'dlg_m3_outro',         1,  NULL,  NULL),
-- M4
('m4_obj1', 'm4_quarry',      1, 'talk',         'Conversar com o Ancião Itajubá na Pedreira',         'dlg_m4_intro',         1,  NULL,  NULL),
('m4_obj2', 'm4_quarry',      2, 'puzzle',       'Alinhar as três pedras-selo na trilha da cachoeira', 'prop_seal_stones',    3,  NULL,  NULL),
('m4_obj3', 'm4_quarry',      3, 'boss',         'Derrotar O Eco da Voz na gruta da Bruma-Fria',       'voice_echo',           1,  NULL,  NULL),
('m4_obj4', 'm4_quarry',      4, 'talk',         'Falar com o Ancião Itajubá perto da fogueira',       'dlg_m4_outro',         1,  NULL,  NULL),
-- M5
('m5_obj1', 'm5_igapo',       1, 'talk',         'Receber o chamado do Ancião Kauê para o Igapó',      'dlg_m5_intro',         1,  NULL,  NULL),
('m5_obj2', 'm5_igapo',       2, 'eliminate',    'Abater Feras-Tortas nos focos de Fungo-Bruma',       'twisted_beast',        4,  NULL,  NULL),
('m5_obj3', 'm5_igapo',       3, 'talk',         'Retornar à Xamã Iaraçaba no Igapó das Estações',     'dlg_m5_outro',         1,  NULL,  NULL),
-- M6
('m6_obj1', 'm6_dark_night',  1, 'talk',         'Atender o alerta do Mascate Tupiara na Boca da Noite','dlg_m6_intro',        1,  NULL,  NULL),
('m6_obj2', 'm6_dark_night',  2, 'defend',       'Defender a fogueira contra as ondas no Breu',        'igapo_campfire_wave',  3,  NULL,  NULL),
('m6_obj3', 'm6_dark_night',  3, 'talk',         'Encontrar o Ancião Kauê ao amanhecer na Clareira',   'dlg_m6_outro',         1,  NULL,  NULL),
-- M7
('m7_obj1', 'm7_no_return',   1, 'talk',         'Falar com o Guardião Moacir na Borda dos Antigos',   'dlg_m7_intro',         1,  NULL,  NULL),
('m7_obj2', 'm7_no_return',   2, 'reach',        'Atravessar as ruínas suspensas com a Lanterna',      'ancients_altar',       1,  NULL,  NULL),
('m7_obj3', 'm7_no_return',   3, 'defend',       'Vencer a emboscada da Guarda dos Sem-Volta',         'sem_volta_ambush',     1,  NULL,  NULL),
-- M8
('m8_obj1', 'm8_dead_lights', 1, 'talk',         'Chegar ao altar da Cratera das Luzes',                'dlg_m8_confession',    1,  NULL,  NULL),
('m8_obj2', 'm8_dead_lights', 2, 'boss',         'Vencer quem guarda a fenda luminosa',                'master_kaue',          1,  NULL,  NULL),
('m8_obj3', 'm8_dead_lights', 3, 'boss',         'Destruir o núcleo de Anhangá-Vazio',                 'void_anhanga',         1,  NULL,  NULL);

-- Existing mission markers anchor world interactions and encounters.
-- "reminder_dialogue" names what the mission's NPC says when asked again while the objective is current (Core
-- ObjectiveGuidance); "reminder_on_start" also plays it the moment the objective becomes current (M1 "Diálogo
-- Pós-Totem", GDD_ROTEIRO_MISSOES), also when the path step was completed out of order.
UPDATE mission_objectives SET world_behavior_json = '{"spawn_at_marker":true,"reminder_dialogue":"dlg_remind_m5_obj2"}' WHERE id = 'm5_obj2';
UPDATE mission_objectives SET world_behavior_json = '{"enemies":["touched_shade_elite","timbo_spitter_elite","deep_bark_elite","twisted_beast_elite","hungry_echo"],"unprovoked_enemies":["hungry_echo"],"reminder_dialogue":"dlg_remind_m7_obj3"}' WHERE id = 'm7_obj3';
-- M3 pressure during the escort (GDD_ROTEIRO_MISSOES M3): a random Vulto-Tocado or Cuspidor de Timbó hunts the collector.
UPDATE mission_objectives SET world_behavior_json = '{"enemies":["touched_shade","timbo_spitter"],"reminder_dialogue":"dlg_remind_m3_obj3"}' WHERE id = 'm3_obj3';
UPDATE mission_objectives SET world_behavior_json = '{"enemies":["hungry_echo","twisted_beast","touched_shade"],"unprovoked_enemies":["hungry_echo"],"time_on_complete":"dawn","reminder_dialogue":"dlg_remind_m6_obj2"}' WHERE id = 'm6_obj2';
UPDATE mission_objectives SET world_behavior_json = '{"interact_at_marker":true}' WHERE id = 'm8_obj1';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m1_obj2"}' WHERE id = 'm1_obj2';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m1_obj3","reminder_on_start":true}' WHERE id = 'm1_obj3';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m2_obj2"}' WHERE id = 'm2_obj2';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m2_obj3"}' WHERE id = 'm2_obj3';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m3_obj2"}' WHERE id = 'm3_obj2';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m3_obj_clue"}' WHERE id = 'm3_obj_clue';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m4_obj2"}' WHERE id = 'm4_obj2';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m4_obj3"}' WHERE id = 'm4_obj3';
UPDATE mission_objectives SET world_behavior_json = '{"reminder_dialogue":"dlg_remind_m7_obj2"}' WHERE id = 'm7_obj2';

-- Dialogues & Fear Clues (strictly preserving Master Kauê's plot twist until M8)
INSERT INTO dialogues (id, mission_id, trigger_type, journal_entry_text) VALUES
('dlg_m1_intro',      'm1_clearing',    'mission_start', NULL),
('dlg_m1_outro',      'm1_clearing',    'mission_end',   'Recebi o Amuleto de Osso-e-Cipó do Ancião Kauê. Os primeiros rastros apareceram na Aldeia da Onça.'),
('dlg_m2_intro',      'm2_riverbank',   'mission_start', NULL),
('clue_m2_camp',      'm2_riverbank',   'fear_clue',     'Rastro #1: Acampamento rasgado com marcas de garra e urubus-rei circulando sobre a margem.'),
('dlg_m2_outro',      'm2_riverbank',   'mission_end',   'Pajé Jaguara mencionou que sempre que os sumiços começam, alguém da Clareira manda jovens mata adentro.'),
('dlg_m3_intro',      'm3_thorns',      'mission_start', NULL),
('clue_m3_amulet',    'm3_thorns',      'fear_clue',     'Rastro #2: Encontrei outro Amuleto de Osso-e-Cipó igual ao meu num corpo velho demais para ser recente.'),
('dlg_m3_outro',      'm3_thorns',      'mission_end',   'Guardiã Araçá perguntou quantos jovens a Clareira já enviou. Recebi a Cabaça de Fumaça.'),
('dlg_m4_intro',      'm4_quarry',      'mission_start', NULL),
('dlg_m4_outro',      'm4_quarry',      'mission_end',   'Itajubá ouvia desde criança contos sobre um velho de manto escuro que levava jovens fortes a cada 50 anos.'),
('dlg_m5_intro',      'm5_igapo',       'mission_start', NULL),
('clue_m5_weapons',   'm5_igapo',       'fear_clue',     'Rastro #3: Três armas antigas fincadas na lama com amuletos partidos de aprendizes anteriores.'),
('dlg_m5_outro',      'm5_igapo',       'mission_end',   'Xamã Iaraçaba alertou que os jovens da Clareira sempre eram mandados ao igapó quando ficavam fortes.'),
('dlg_m6_intro',      'm6_dark_night',  'mission_start', NULL),
('dlg_m6_outro',      'm6_dark_night',  'mission_end',   'Sob a luz da Lanterna de Copaíba vi a cicatriz funda na têmpora de Kauê - a mesma dos contos antigos.'),
('dlg_m7_intro',      'm7_no_return',   'mission_start', NULL),
('clue_m7_tree',      'm7_no_return',   'fear_clue',     'Rastro #4: Uma Árvore-Oca coberta por dezenas de Amuletos de Osso-e-Cipó de gerações inteiras.'),
('dlg_m8_confession', 'm8_dead_lights', 'mission_start', 'Ancião Kauê confessou o pacto de séculos com O Faminto. A caçada termina na Cratera das Luzes.'),
-- Boss-phase cues (GDD_ROTEIRO_MISSOES): the mother's voice at the cave mouth (M4) and the Master's fall (M8, Fase 1 -> Fase 2).
('dlg_m4_echo',        'm4_quarry',      'boss_phase',    'Na gruta ouvi a voz de minha mãe me chamando pelo nome. Minha mãe não estava lá.'),
('dlg_m8_fall',        'm8_dead_lights', 'boss_phase',    NULL),
-- Contextual mid-mission NPC guidance, linked to its objective by world_behavior_json.reminder_dialogue
('dlg_remind_m1_obj2',     'm1_clearing',   'npc_ambient', NULL),
('dlg_remind_m1_obj3',     'm1_clearing',   'npc_ambient', NULL),
('dlg_remind_m2_obj2',     'm2_riverbank',  'npc_ambient', NULL),
('dlg_remind_m2_obj3',     'm2_riverbank',  'npc_ambient', NULL),
('dlg_remind_m3_obj2',     'm3_thorns',     'npc_ambient', NULL),
('dlg_remind_m3_obj_clue', 'm3_thorns',     'npc_ambient', NULL),
('dlg_remind_m3_obj3',     'm3_thorns',     'npc_ambient', NULL),
('dlg_remind_m4_obj2',     'm4_quarry',     'npc_ambient', NULL),
('dlg_remind_m4_obj3',     'm4_quarry',     'npc_ambient', NULL),
('dlg_remind_m5_obj2',     'm5_igapo',      'npc_ambient', NULL),
('dlg_remind_m6_obj2',     'm6_dark_night', 'npc_ambient', NULL),
('dlg_remind_m7_obj2',     'm7_no_return',  'npc_ambient', NULL),
('dlg_remind_m7_obj3',     'm7_no_return',  'npc_ambient', NULL),
-- Reusable regional conversations: no mission gate, available after mission-specific dialogue takes priority.
('dlg_ambient_master_kaue',      NULL, 'npc_ambient', NULL),
('dlg_ambient_shaman_jaguara',   NULL, 'npc_ambient', NULL),
('dlg_ambient_merchant_tupiara', NULL, 'npc_ambient', NULL),
('dlg_ambient_guardian_araca',   NULL, 'npc_ambient', NULL),
('dlg_ambient_elder_itajuba',    NULL, 'npc_ambient', NULL),
('dlg_ambient_shaman_iaracaba',  NULL, 'npc_ambient', NULL),
('dlg_ambient_guardian_moacir',  NULL, 'npc_ambient', NULL);

INSERT INTO dialogue_lines (dialogue_id, line_order, speaker_npc_id, portrait_mood, text) VALUES
-- M1
('dlg_m1_intro', 1, 'master_kaue', 'neutral', 'Você caminhou longe sem dizer uma palavra. Eu sei quem você procura. A mata já engoliu gente demais nesta estação.'),
('dlg_m1_intro', 2, 'master_kaue', 'tense',   'A cada cinquenta anos, algo antigo desperta sob a floresta. Os antigos chamam de O Faminto. Ele se alimenta do medo e leva primeiro os desprotegidos.'),
('dlg_m1_intro', 3, 'master_kaue', 'neutral', 'Mas o sangue que corre em você não é comum. Toque o Totem dos Cinco Caminhos aqui na clareira e desperte seu elemento.'),
('dlg_remind_m1_obj2', 1, 'master_kaue', 'neutral', 'O Totem dos Cinco Caminhos espera logo adiante na clareira. Toque-o para despertar o elemento que corre no seu sangue.'),
('dlg_remind_m1_obj3', 1, 'master_kaue', 'neutral', 'O elemento respondeu ao seu sangue. Agora teste essa força antes de sair da clareira.'),
('dlg_remind_m1_obj3', 2, 'master_kaue', 'tense',   'Abata os dois Vultos-Tocados que rondam a borda da clareira, descanse na Fogueira de Pedra se precisar salvar e depois volte até mim.'),
('dlg_m1_outro', 1, 'master_kaue', 'neutral', 'Guarde este Amuleto de Osso-e-Cipó. É o sinal de quem aprende comigo. Descanse na Fogueira de Pedra sempre que quiser salvar seu passo.'),
('dlg_m1_outro', 2, 'master_kaue', 'tense',   'Os primeiros rastros apareceram na Aldeia da Onça. Procure o Pajé Jaguara por lá e limpe a margem. E se a mata calar, não olhe para trás.'),
-- M2
('dlg_m2_intro', 1, 'shaman_jaguara', 'tense',   'Um garoto com o amuleto da Clareira... Chegou tarde. Três caçadores sumiram ontem perto do rio.'),
('dlg_m2_intro', 2, 'shaman_jaguara', 'neutral', 'Recolha os três pertences dos nossos rastreadores na margem, derrube os três Cuspidores de Timbó na ponte e volte para me contar o que achou. Se precisar de extratos, fale com o Mascate Tupiara na Cabana de Troca.'),
('dlg_remind_m2_obj2', 1, 'shaman_jaguara', 'neutral', 'Procure os três pertences dos caçadores espalhados pela margem do rio e depois limpe os Cuspidores de Timbó na ponte.'),
('dlg_remind_m2_obj3', 1, 'shaman_jaguara', 'tense',   'Você já recolheu os pertences na margem. Agora derrube os três Cuspidores de Timbó que tomaram a ponte e volte até mim.'),
('clue_m2_camp', 1, NULL,             'fear',    'As tendas foram rasgadas por dentro. Urubus-rei giram em silêncio acima da lama fresca.'),
('dlg_m2_outro', 1, 'shaman_jaguara', 'tense',   'Você luta firme. Nas histórias dos antigos, sempre que os sumiços começam pela margem, aparece alguém da Clareira mandando jovens mata adentro.'),
('dlg_m2_outro', 2, 'shaman_jaguara', 'neutral', 'Leve esta técnica da nossa aldeia. Siga para a Vila dos Espinhos e procure a Guardiã Araçá.'),
-- M3
('dlg_m3_intro',   1, 'guardian_araca', 'tense', 'Bom que você não fala - eles ouvem longe entre os cipós. Um dos nossos coletores ficou preso na ravina oeste. Passe pelas sombras dos arbustos, investigue qualquer rastro pelo caminho e traga o coletor vivo até mim.'),
('dlg_remind_m3_obj2',     1, 'guardian_araca', 'tense', 'Use os arbustos fechados para cruzar a ravina oeste sem chamar atenção das patrulhas.'),
('dlg_remind_m3_obj_clue', 1, 'guardian_araca', 'tense', 'Antes de entrar na ravina oeste há algo estranho sob os cipós. Investigue esse rastro e siga até o coletor.'),
('dlg_remind_m3_obj3',     1, 'guardian_araca', 'tense', 'Encontre o coletor encurralado na ravina oeste e escolte-o em segurança até a entrada da vila.'),
('clue_m3_amulet', 1, NULL,             'fear',  'Sob raízes e Fungos-Bruma, um corpo antigo ainda segura um Amuleto de Osso-e-Cipó idêntico ao seu, corroído por décadas.'),
('dlg_m3_outro',   1, 'guardian_araca', 'fear',  'Esse osso já estava apodrecendo aqui muito antes de você nascer. Quantos jovens a Clareira já mandou para essa mata?'),
('dlg_m3_outro',   2, 'guardian_araca', 'tense', 'Pegue esta Cabaça de Fumaça. Se for cercado, estoure no chão e suma. Na Pedreira das Águas, procure o Ancião Itajubá - dizem que algo lá em cima imita vozes.'),
-- M4
('dlg_m4_intro', 1, 'elder_itajuba', 'tense',   'A Bruma-Fria tomou a cachoeira alta. Quem sobe ouve a voz de quem já se perdeu chamando pelo nome. Alinhe as três pedras-selo na trilha para abrir a gruta, enfrente o que responder lá dentro e volte até mim perto da fogueira.'),
('dlg_remind_m4_obj2', 1, 'elder_itajuba', 'neutral', 'Alinhe as três pedras-selo na trilha da cachoeira para desviar a água e abrir a gruta da Bruma-Fria.'),
('dlg_remind_m4_obj3', 1, 'elder_itajuba', 'tense',   'A gruta já está aberta. Suba, derrube O Eco da Voz na Bruma-Fria e desça para falar comigo perto da fogueira.'),
('dlg_m4_outro', 1, 'elder_itajuba', 'fear',    'Espera... eu conheço esse desenho no seu amuleto. Eu ouvia os contos antigos sobre isso desde que era criança.'),
('dlg_m4_outro', 2, 'elder_itajuba', 'tense',   'Meu avô contava que, de cinquenta em cinquenta anos, aparecia um velho de manto escuro e cicatriz funda na têmpora entregando esse amuleto aos jovens mais fortes. Nenhum jamais voltou.'),
('dlg_m4_outro', 3, 'elder_itajuba', 'neutral', 'A gente achava que eram só histórias para assustar criança... ou que o manto passava de mestre para mestre. Volte à Clareira para ouvir o Ancião Kauê, mas fique atento, garoto.'),
-- M5
('dlg_m5_intro',    1, 'master_kaue',     'tense', 'Você enfrentou o Eco na Pedreira e voltou inteiro... evoluiu depressa demais. Vá sozinho ao Igapó das Estações, abata as quatro Feras-Tortas nos focos de Fungo-Bruma e procure a Xamã Iaraçaba quando terminar.'),
('dlg_remind_m5_obj2', 1, 'master_kaue',  'tense', 'O Igapó das Estações piora com a tormenta. Abata as quatro Feras-Tortas nos focos de Fungo-Bruma e procure a Xamã Iaraçaba lá mesmo.'),
('clue_m5_weapons', 1, NULL,              'fear',  'Três armas antigas estão fincadas na lama escura. Em cada cabo, restos de amuletos partidos.'),
('dlg_m5_outro',    1, 'shaman_iaracaba', 'tense', 'Poucos saem vivos daquela parte do igapó. Os velhos contos diziam: os jovens da Clareira sempre eram mandados ao lugar mais fundo quando ficavam fortes.'),
('dlg_m5_outro',    2, 'shaman_iaracaba', 'dark',  'Não sei que jogo seu mestre está jogando, mas leve esta relíquia e a força das Estações. Hoje o Breu vai cair antes da hora - fale com o Mascate Tupiara perto da fogueira.'),
-- M6
('dlg_m6_intro', 1, 'merchant_tupiara', 'fear',  'A mata calou antes da hora! Os Ecos-Famintos saíram do igapó imitando voz de gente! O Velho sumiu pro mato no meio da gritaria - segure as três ondas junto à fogueira enquanto eu acendo o óleo de copaíba, e ao amanhecer procure Kauê na Clareira!'),
('dlg_remind_m6_obj2', 1, 'merchant_tupiara', 'fear', 'Não saia de perto da fogueira! Segure as três ondas de Ecos-Famintos no Breu até o óleo de copaíba firmar.'),
('dlg_m6_outro', 1, 'master_kaue',      'neutral', 'Fui rastrear a origem do ataque.'),
('dlg_m6_outro', 2, NULL,               'dark',  'Quando a luz da Lanterna de Copaíba toca o rosto de Kauê, ele ajeita o capuz depressa. Na têmpora, sob a sombra, aparece uma cicatriz funda.'),
('dlg_m6_outro', 3, 'master_kaue',      'dark',  'Você segurou a noite... e trouxe fogo de copaíba. Bom. Encontrei o caminho para o ninho do Faminto atrás da Borda dos Antigos. Siga até lá, fale com o Guardião Moacir e eu vou na frente abrir passagem.'),
-- M7
('dlg_m7_intro', 1, 'guardian_moacir', 'dark', 'O homem de manto escuro passou por aqui sem olhar para trás. Os mortos desta borda são todos os jovens dos contos antigos - os Sem-Volta.'),
('dlg_m7_intro', 2, 'guardian_moacir', 'tense','Leve a Dádiva dos Mortos. Atravesse as ruínas suspensas com a Lanterna de Copaíba até o altar, vença os cinco guardiões corrompidos da emboscada e tome o Amuleto da Rasgadura para descer à Cratera das Luzes.'),
('dlg_remind_m7_obj2', 1, 'guardian_moacir', 'tense', 'Use a Lanterna de Copaíba para atravessar as ruínas suspensas no Breu até alcançar o altar do selo.'),
('dlg_remind_m7_obj3', 1, 'guardian_moacir', 'dark',  'Derrote os cinco guardiões da Guarda dos Sem-Volta que cercam o altar para abrir a descida à Cratera das Luzes.'),
('clue_m7_tree', 1, NULL,              'dark', 'Uma Árvore-Oca seca ergue dezenas de Amuletos de Osso-e-Cipó pendurados nos galhos como lembranças de séculos de sacrifícios.'),
-- M8
('dlg_m8_confession', 1, NULL, 'dark', 'Perto do altar, caído junto às raízes secas, está o colar de Yara. Diante da fenda que pulsa com luzes pálidas e alaranjadas, o Ancião Kauê se vira devagar.'),
('dlg_m8_confession', 2, 'master_kaue', 'revealed', 'Você encontrou o colar dela. Eu precisava que você viesse até a Clareira - o medo traz os jovens mais rápido do que qualquer chamado.'),
('dlg_m8_confession', 3, 'master_kaue', 'revealed', 'Sua mãe? Deixei que a levassem. Um órfão não tem para onde ir, a não ser para a mão de quem o acolhe.'),
('dlg_m8_confession', 4, 'master_kaue', 'revealed', 'Olhe onde estamos. Foi aqui que ele caiu do Além-Céu, antes de existir qualquer aldeia nesta floresta. Nos primeiros ataques, há séculos, ele ia me matar. Eu não aceitei morrer. Ofereci minha vida para servi-lo - e enquanto o alimento a cada cinquenta anos, o tempo não me alcança.'),
('dlg_m8_confession', 5, 'master_kaue', 'revealed', 'Os contos que os velhos contam às crianças? Todos eles falam de mim. Só existe uma ameaça real para o meu senhor: jovens com o sangue elemental da mata, capazes de crescer e matá-lo. Por isso eu os encontro cedo, marco com o amuleto... e os mando mata adentro, longe, antes que fiquem fortes demais.'),
('dlg_m8_confession', 6, 'master_kaue', 'revealed', 'Eu ofereço mais um Escolhido, meu senhor! Tome o medo dele e me mantenha vivo!'),
('dlg_m8_confession', 7, NULL, 'dark', 'O silêncio pesa. A fenda pulsa, mas o jovem não recua: pega o colar da mãe, ergue a Lanterna de Copaíba e empunha a arma.'),
('dlg_m8_confession', 8, 'master_kaue', 'revealed', 'Você desconfiou... e ficou forte longe dos meus olhos. Pois então eu mesmo acabo com você antes que seja tarde!'),
-- Boss-phase cues. The mother's call opens the M4 fight; the fall closes Fase 1 of M8 before the Entity takes over.
('dlg_m4_echo', 1, 'mother_yara', 'echo', 'Filho... estou aqui... por que demorou?'),
('dlg_m8_fall', 1, 'master_kaue', 'revealed', 'Meu senhor... eu servi por séculos... me cure... me mantenha vivo!'),
('dlg_m8_fall', 2, NULL,          'dark',     'Um feixe das Luzes Mortas sobe da cratera e reduz Kauê a cinzas. O Faminto descarta quem falha.');

INSERT INTO dialogue_lines (dialogue_id, line_order, speaker_npc_id, portrait_mood, text) VALUES
-- Regional conversations, offered when no mission-specific line takes priority.
('dlg_ambient_master_kaue', 1, 'master_kaue', 'neutral', 'A trilha da Clareira muda com a chuva. Fique atento às marcas no chão; a mata nem sempre devolve pelo mesmo caminho.'),
('dlg_ambient_shaman_jaguara', 1, 'shaman_jaguara', 'tense', 'A corrente mudou junto à ponte. Se a água subir mais, a passagem pode ceder. Não deixe a margem sem vigia.'),
('dlg_ambient_merchant_tupiara', 1, 'merchant_tupiara', 'neutral', 'Tenho recebido pedidos de extratos que não consigo atender. As ervas perto da trilha estão sumindo depressa.'),
('dlg_ambient_guardian_araca', 1, 'guardian_araca', 'tense', 'Os cipós fecharam outra vez a trilha do oeste. Quem conhece cada curva ainda não voltou para contar o que viu.'),
('dlg_ambient_elder_itajuba', 1, 'elder_itajuba', 'tense', 'As pedras junto à cachoeira vibram quando a Bruma-Fria desce. A água faz barulho; isso parece vir de baixo.'),
('dlg_ambient_shaman_iaracaba', 1, 'shaman_iaracaba', 'fear', 'A água cobriu raízes que nunca ficavam submersas. O igapó está mudando depressa, e os bichos já procuram terreno alto.'),
('dlg_ambient_guardian_moacir', 1, 'guardian_moacir', 'dark', 'A terra cedeu perto das ruínas, mas não há pegadas ao redor. Vou observar antes que alguém atravesse por ali.');
