# Créditos de áudio

Todos os sons desta pasta são **CC0 (domínio público)**: o crédito não é obrigatório, mas fica registrado aqui por cortesia.
Os SFX procedurais usam WAV PCM 16-bit mono a 44,1 kHz; ambientes usam WAV PCM 16-bit mono ou estéreo conforme a espacialização;
as músicas usam OGG Vorbis estéreo. Loops têm crossfade de borda.

| Arquivos | Origem | Autor | Licença |
|---|---|---|---|
| `step_stone_*`, `step_grass_*` | [Fantozzi's Footsteps (Grass/Sand & Stone)](https://opengameart.org/content/fantozzis-footsteps-grasssand-stone) | Fantozzi (enviado por qubodup) | CC0 |
| `step_wood_*`, `crouch_cloth`, `hit_chop` | [50 RPG Sound Effects](https://opengameart.org/content/50-rpg-sound-effects) | Kenney (kenney.nl) | CC0 |
| `melee_swing_*` | [Swishes Sound Pack](https://opengameart.org/content/swishes-sound-pack) | artisticdude | CC0 |
| `melee_slash_*` | [20 Sword Sound Effects (Attacks and Clashes)](https://opengameart.org/content/20-sword-sound-effects-attacks-and-clashes) | StarNinjas | CC0 |
| `dash_whoosh` | [Air Woosh Move](https://opengameart.org/content/air-woosh-move) | Almitory | CC0 |
| `hit_impact_*` | [5 break, crunch impacts](https://opengameart.org/content/5-break-crunch-impacts) | Independent.nu (enviado por qubodup) | CC0 |
| `water_splash_*` | [40 CC0 water / splash / slime SFX](https://opengameart.org/content/40-cc0-water-splash-slime-sfx) | rubberduck | CC0 |
| `ui_*` | [Interface Sounds](https://opengameart.org/content/interface-sounds) | Kenney (kenney.nl) | CC0 |
| `Sfx/Ritual/ritual_molt` | Gerado proceduralmente por `tools/make_ritual_sfx.py` (tambor ritual, labareda/brasas, chocalho de sementes e ressonância de madeira) | Equipe AmazoniaSombria | CC0 |
| `Sfx/Combat/player_death`, `Sfx/Combat/enemy_death_*` | Gerado proceduralmente por `tools/make_death_sfx.py` (queda fúnebre do protagonista e dissipação corrompida dos inimigos) | Equipe AmazoniaSombria | CC0 |
| `Ambience/amb_root_seal_hum` | Gerado proceduralmente por `tools/make_root_seal_ambience.py` (zumbido grave modulado, loop de 16 s) | Equipe AmazoniaSombria | CC0 |
| `Sfx/Movement/step_mud_*`, `Sfx/elem_stone_*` | Gerados proceduralmente por `tools/make_mid_tier_audio.py` (passos úmidos; fissura, impacto e estilhaços de basalto) | Equipe AmazoniaSombria | CC0 |
| `Sfx/item_*`, `Sfx/campfire_save`, `Sfx/smoke_gourd`, `Sfx/canopy_lantern`, `Sfx/root_seal_open` | Gerados proceduralmente por `tools/make_mid_tier_audio.py` (itens, ferramentas e selo) | Equipe AmazoniaSombria | CC0 |
| `Sfx/enemy_alert_*`, `Sfx/enemy_attack_*` | Gerados proceduralmente por `tools/make_mid_tier_audio.py` (alerta e ataque; morte usa `enemy_death_*`) | Equipe AmazoniaSombria | CC0 |
| `Voices/voice_{master,shaman,merchant}_*` | Vocalizações sintéticas não verbais, geradas por `tools/make_mid_tier_audio.py`; sem voz humana identificável | Equipe AmazoniaSombria | CC0 |
| `Ambience/amb_campfire`, `Ambience/amb_dusk_silence` | Gerados proceduralmente por `tools/make_mid_tier_audio.py` (fogueira posicional; vento e chamado distante no fim da tarde) | Equipe AmazoniaSombria | CC0 |
| `Music/mus_combat.ogg` | Composição procedural original por `tools/make_mid_tier_audio.py`, codificada em OGG Vorbis | Equipe AmazoniaSombria | CC0 |
| `Music/mus_final_boss_p1.ogg` | Composição procedural original por `tools/make_final_boss_music.py` (loop de 32 s em dois movimentos, V111) | Equipe AmazoniaSombria | CC0 |
| `Ambience/amb_birds`, `amb_wind` | [Park ambiences](https://opengameart.org/content/park-ambiences) | Thimras | CC0 |
| `Ambience/amb_night_crickets` | [Crickets Ambient Noise – loopable](https://opengameart.org/content/crickets-ambient-noise-loopable) | Wolfgang_ | CC0 |
| `Ambience/amb_lake_shore` | [Sea and river wave sounds](https://opengameart.org/content/sea-and-river-wave-sounds) | RandomMind | CC0 |

## Mapa de uso atual

A cena pede uma *cue* pelo id do `SoundCatalog`; o arquivo é resolvido pelo prefixo do nome.
Som com posição no mundo passa pela física de propagação (distância, direção, oclusão) — §8.24 da especificação técnica.

| Uso no jogo | *Cue* | Arquivos |
|---|---|---|
| Passo (superfície vinda do terreno) | `step.forest` · `step.dirt` · `step.stone` · `step.wood` | `step_grass_*`, `step_stone_*`, `step_wood_*` |
| Esquiva | `movement.dodge` | `dash_whoosh` |
| Agachar | `movement.crouch` | `crouch_cloth` |
| Entrar na água / passo em água | `water.splash` | `water_splash_*` |
| Passo na lama | `step.mud` | `step_mud_*` |
| Golpe corpo a corpo e acerto | `combat.melee.swing` · `combat.melee.slash` · `combat.hit.impact` · `combat.hit.chop` | `melee_swing_*`, `melee_slash_*`, `hit_impact_*`, `hit_chop` |
| Morte (protagonista e inimigos) | `combat.death.player` · `combat.death.enemy` | `player_death`, `enemy_death_*` |
| Extrato, troca, reparo e desgaste de equipamento | `item.drink` · `item.trade` · `item.repair` · `item.degrade` | `item_extract_drink`, `item_amber_trade`, `item_scroll_repair`, `item_equipment_degrade` |
| Fogueira, Cabaça de Fumaça e abertura de Selo | `tool.campfire` · `tool.smoke_gourd` · `root_seal.open` | `campfire_save`, `smoke_gourd`, `root_seal_open` |
| Alertas e ataques inimigos | `enemy.alert` · `enemy.attack` | `enemy_alert_*`, `enemy_attack_*` |
| Isca de voz do Eco-Faminto | `enemy.echo.voice_lure` | `enemy_echo_voice_lure_*` |
| Habilidades de Pedra | `ability.stone.crack` · `ability.stone.impact` · `ability.stone.shards` | `elem_stone_crack`, `elem_stone_impact`, `elem_stone_shards` |
| Vocalização não verbal em linhas de diálogo | `voice.master` · `voice.shaman` · `voice.merchant` | `voice_master_*`, `voice_shaman_*`, `voice_merchant_*` |
| Interface e alerta de inimigo | `ui.*` | `ui_click`, `ui_select`, `ui_confirm`, `ui_back`, `ui_error`, `ui_toggle`, `ui_alert` |
| Leito global (sem direção) | `amb.forest` · `amb.wind` · `amb.crickets` | `amb_wind` (provisório para `amb.forest`), `amb_night_crickets` |
| Emissor posicional — bando nas copas (dia) | `amb.birds.roost` | `amb_birds` (downmix para mono) |
| Emissor posicional — margem do igapó | `amb.water.bank` | `amb_lake_shore` (downmix para mono) |
| Emissor posicional — mancha de grilos (noite) | `amb.crickets.patch` | `amb_night_crickets` (downmix para mono) |
| Emissor posicional — Fogueira de Pedra | `amb.campfire` | `amb_campfire` |
| Música de combate | `zones.combat_music_cue` | `aud_mus_combat` (música durante exploração removida por V89) |
| Música de chefe | `enemies.music_cue` | `aud_mus_combat` (mini-chefe), `aud_mus_final_boss` (`mus_final_boss_p1.ogg`) |

A Lanterna de Copaíba toca uma vez quando é recebida e a segunda cena do prólogo inicia a transição de silêncio.
A música de combate usa os campos de zona e inimigo decididos em V88 (confrontos de mini-chefe usam `aud_mus_combat`;
o chefe final usa `aud_mus_final_boss`). As vocalizações de diálogo usam `npcs.voice_cue`
ou `dialogue_lines.voice_cue_override`; NPCs sem cue configurada permanecem sem vocalização.

Emissores posicionais são mono para preservar o pan do OpenAL. Licenças aceitas: CC0 (preferência) ou CC-BY com
atribuição; NC, ND e licença desconhecida são proibidas (§9.3).


## Originais gerados em 2026-11-30 (CC0)

Os loops e efeitos desta lista foram produzidos pelo gerador determinístico do projeto, sem material de terceiros.

| Arquivos | Uso | Origem / licença |
|---|---|---|
| `Ambience/amb_waterfall.wav`, `amb_stream.wav`, `amb_frog_chorus.wav` | Emissores posicionais Tiled | `tools/make_phase3_audio.py`, CC0 |
| `Ambience/amb_jungle_storm.wav`, `amb_crater_mist.wav` | Leitos globais de Igapó e Cratera | `tools/make_phase3_audio.py`, CC0 |
| `Sfx/Combat/ability_season_*`, `ability_flora_*`, `ability_dead_lights_*`, `ability_animals_*` | Telegrafia, impacto e zonas das habilidades elementais (3 variações por cue) | `tools/make_phase3_audio.py`, CC0 |
| `Sfx/Combat/enemy_echo_voice_lure_*.wav` | Isca de voz do Eco-Faminto | `tools/make_phase3_audio.py`, CC0 |
| `Voices/entity_echo_*.wav` | Ecos não verbais catalogados, sem gatilho narrativo ainda | `tools/make_phase3_audio.py`, CC0 |
