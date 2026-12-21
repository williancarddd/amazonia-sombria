# Plano de Desenvolvimento em 4 Fases — RPG Amazônia Sombria (v1 Jogável)

> **Documentos obrigatórios de referência (ler antes de cada etapa):**
> [`AGENTS.md`](../AGENTS.md) · [`CONTEXTO_IA.md`](CONTEXTO_IA.md) · [`GDD_ESQUELETO.md`](GDD_ESQUELETO.md) · [`GDD_HISTORIA.md`](GDD_HISTORIA.md) · [`GDD_ROTEIRO_MISSOES.md`](GDD_ROTEIRO_MISSOES.md) · [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md) · [`GDD_ASSETS.json`](GDD_ASSETS.json) · [`database_schema.sql`](database_schema.sql) · [`DATABASE_DESIGN.md`](DATABASE_DESIGN.md) · [`ESPECIFICACAO_TECNICA.md`](ESPECIFICACAO_TECNICA.md) *(arquitetura, padrões e processo — obrigatória para qualquer código)*

---

## Situação verificável em 30/11/2026

<!-- plan-status:begin -->
> **Fase atual (calculada): Fase 3** — a fase mais baixa que ainda tem critério de saída em aberto. Não se escreve à mão: `python3 -I tools/plan_status.py` recalcula este bloco a partir das caixas marcadas do plano (regra no `AGENTS.md` §4).

| Fase | Itens marcados | Critérios de saída | Situação |
|---|---|---|---|
| Fase 0 | 3/3 | 3/3 | concluída |
| Fase 1 | 17/17 | 4/4 | concluída |
| Fase 2 | 14/18 | 2/2 | concluída |
| Fase 3 | 22/25 | 2/4 | atual |
| Fase 4 | 10/16 | 1/4 | adiantada em paralelo |
<!-- plan-status:end -->

> As marcações abaixo mostram só o que dá para conferir no repositório (código, dados, catálogo e testes) depois das rodadas 1 a 4 da auditoria de 29/11/2026 (respostas do dono V62–V77 incluídas; build 0/0 em Debug e Release; 840 testes passando). Itens de playtest, medição de desempenho e revisão narrativa ficam abertos até alguém executá-los e registrar o resultado.

| Fase | O que já está no repositório | O que falta conferir ou entregar |
|---|---|---|
| **Fase 0** | Base refatorada em `Core`/`Infrastructure`/`Client`, sem `Legacy/` nem código ou spritesheets ninja; `Content/` organizado; SQLite (`DataBuilder`, `game_data.db` gerado e versionado); 4 projetos de teste (`Core`, `Infrastructure`, `Content`, `Client`) e CI em Linux e Windows (`.github/workflows/ci.yml`) | — |
| **Fase 1 — concluída por aceite (V86)** | Câmera fixa a 40° com zoom só para perto (V15); 7 regiões no Tiled com relevo global; Clareira e demais regiões montadas; mira no chão; banco e save multiplataforma | Polimento opcional: formalizar a travessia S2 e otimizar FPS (35–53 medidos; 881 MiB/1 GiB de VRAM do sistema com as 7 regiões carregadas). A meta global NFR-1 continua valendo para a certificação da v1. |
| **Fase 2** | As 5 classes jogáveis (`classes.is_enabled = 1`); M1–M8 cadastradas com todos os objetivos; Bornal, Raízes, Quadro de Incumbências, Cabana, Diálogo e Escolha do Caminho; *Raízes do Caminho* completas (V61: 15 nós por caminho, escolha nos Graus pares 2–14, ápice que custa 2 pontos, tela que rola 4 Graus por vez); save na fogueira, por tempo e ao fechar (save v7, cópia antes de passos destrutivos); degradação na morte | Playtest ponta a ponta registrado; números da árvore V61 (PROVISIONAL) calibrados em *playtest*; 50 ícones dos nós novos (`ico_skill_tree_v61_nodes`, pendente); parte dos assets de áudio e retratos (catálogo) |
| **Fase 3** | Objetivos `stealth`, `escort`, `puzzle`, `defend` e `boss` (regras de *puzzle* e defesa no `Core`); chefe `voice_echo` com fases em `behavior_json`; Cabaça de Fumaça e Lanterna de Copaíba; regras do *Breu* (V54: perigo noturno no alcance de detecção; V59: lanterna ilumina o portador, sempre acesa quando carregada, V68); *Isca de voz* do *Eco-Faminto* (V70, a antiga pergunta do `mimics_voice`: no *Breu* a voz imitada atrai o jogador e arma um golpe de emboscada; números PROVISIONAL) | Arte de `mob_twisted_beast`, `mob_hungry_echo` e `boss_voice_echo` (pendentes no catálogo; `mob_deep_bark` pronto em 3D pré-renderizado a 96 px/m, V85); máscara visual do *Breu* (PI-11); atlas de `vfx_tools_and_dead_lights` criado (ligação runtime pendente); a isca já tem palco e som próprio (V78/V90) |
| **Fase 4** | M7 e M8 cadastradas (`master_kaue` → `void_anhanga`); formas do Anhangá-Vazio a 75% / 50% / 25% de vida com a Lanterna adiantando 10% (V56), sempre na ordem, sem forma pulada (portão de vida, V62); imunidade periódica a empurrão dos chefes (V51); 3 presets de dificuldade no banco | Visual e ataques próprios de cada forma e de Kauê (PI-5); arte dos chefes; expurgo final (38 assets `pending`, com o pedido de áudio da isca de voz) |

---

## 0. Protocolo Obrigatório de Execução (Regra dos 4 Portões)

**Nenhuma etapa pode começar a ser codificada diretamente.** Antes de escrever código ou conteúdo em qualquer etapa das 4 fases, a equipe/IA deve passar pelos **4 Portões**:

### Portão 1 — Validação de Documentos e Técnicas *(antes de codar)*
1. Consultar `docs/` para validar narrativa, regras de negócio, vocabulário (`GDD_DICIONARIO.md`) e schema (`database_schema.sql`).
2. **Validar a técnica escolhida antes de implementar:** consultar `docs/CONTEXTO_IA.md` (invariantes de renderização, ordem de desenho, módulos do mundo e blend states), padrões MonoGame 3.8.6.1 DesktopGL / .NET 10, `Microsoft.Data.Sqlite`, e **confirmar com um humano (com justificativa)** qualquer decisão técnica ou narrativa que não esteja fechada em `docs/`.
3. Garantir padrão de idioma: **100% inglês** em código C#, arquivos de código, tabelas/colunas/enums SQLite e paths de assets; **PT-BR** apenas nos textos exibidos ao jogador.

### Portão 2 — Pedido Explícito de Itens e Assets da Etapa *(antes de integrar)*
1. No início de cada etapa, apresentar à equipe (`dev_1` / `dev_2`) a **lista exata de itens e assets necessários** (IDs de `GDD_ASSETS.json`, paths, formatos, tabelas SQLite e decisões pendentes).
2. Se algum asset ainda não foi adquirido, **confirmar com o humano** se a etapa aguarda o asset final ou usa placeholder temporário catalogado (nunca misturar asset definitivo com lixo sem registro).

### Portão 3 — Validação e Limpeza de Assets *(em TODA fase)*
Como **quase todos os assets atuais do protótipo oriental não serão mais usados**, toda fase exige:
1. **Validação dos novos assets recebidos:** conferir path exato em `docs/GDD_ASSETS.json`, formato técnico (`.obj`/`.png`/`.wav` 16-bit PCM/`.ogg`), escala em metros (referência: jogador ~1,75 m), recorte alfa/transparência, tileability de texturas, ausência de estalo em loops de áudio, licença/créditos preenchidos (`license_or_source`) e atualização de `status` para `"done"`.
2. **Remoção/descarte planejado de assets antigos:** deletar de `Content/` (e do código correspondente) os assets orientais já substituídos na fase, mantendo o repositório limpo e sem arquivos órfãos.

### Portão 4 — Critério de Aceite e Verificação *(para encerrar a etapa)*
1. `dotnet build` com **0 erros e 0 avisos**.
2. Teste visual/funcional real (execução do jogo e inspeção de câmera, colisão e UI) — nunca encerrar etapa só lendo código.
3. Integridade SQLite validada (`PRAGMA foreign_key_check;` sem violações) quando a etapa tocar em dados.
4. Performance **>= 60 FPS** no computador mais fraco da equipe (P44).
5. **Zero palavras proibidas** do `GDD_DICIONARIO.md` em qualquer texto exibido ao jogador.

---

## Inventário de Descarte × Reaproveitamento do Protótipo Atual

> **Decisão D17 (25/11/2026):** não haverá desenvolvimento paralelo com pasta `Legacy/` nem manutenção do jogo ninja como referência. Toda a base técnica do protótipo é **refatorada por completo** diretamente para a arquitetura do `AmazoniaSombria` na **Fase 0**, seguida imediatamente pela **limpeza dos spritesheets de personagens e conteúdo ninja** e pela **reorganização de áudios e ambientes em pastas identificáveis**.

| Categoria Atual em `Content/` / Código | Decisão | Fase de Ação | Observação |
|---|---|---|---|
| `ninja_directions.*`, `ninja_sheet.*`, `samurai_sheet.*`, `fighter_sheet.*`, `shinobi_sheet.*` + `tools/make_ninja_directions.py` | **DESCARTAR** | **Fase 0** | Removidos imediatamente após a refatoração da base; `SpriteSheet.cs` e `tools/pack_spritesheet.py` são reaproveitados para os spritesheets amazônicos em `Content/Sprites/` (D2/D17) |
| `Content/Nature/Pine_1..5.obj`, `Leaf_Pine.png` | **DESCARTAR** | **Fase 0** | Pinheiros não pertencem à floresta amazônica |
| `Content/Audio/Sfx/kunai_*`, `shunshin_*`, `crimson_*`, `thunder_*`, `dummy_*`, `jump_cloth_*`, `land_*` + `.impeccable/` | **DESCARTADO** | **Fase 0** | Sons de habilidades orientais e do pulo do protótipo removidos na limpeza inicial. O salto em arco atual (D32, `Space`) entrou depois, com feedback próprio |
| Código temático ninja (`VioletThunder.cs`, `CrimsonIllusion.cs`, `KunaiThrow.cs`, `PillarTeleport.cs`, `Targets.cs` oriental, estruturas feudais em `World3D.cs`) | **REMOVER NA REFATORAÇÃO** | **Fase 0** | Toda a base útil (motor, câmera, terreno, billboards, áudio, eventos, fontes, input, UI) é refatorada diretamente em `Core`/`Infrastructure`/`Client`, descartando o tema ninja |
| `Content/Shaders/shunshin_smoke.mgfx`, `shunshin_warp.mgfx` | **REMOVIDO (V47, 29/11/2026)** | — | Nenhum código os carregava. Um shader de *Bruma-Fria*, se for preciso, nasce novo e em inglês em `Content/Shaders/` e entra no catálogo (categoria `shader`) |
| `Content/Nature/CommonTree_*`, `TwistedTree_1`, `Bush_*`, `Fern_1`, `Flower_*`, `Rock_Medium_*` + texturas | **MANTER E REORGANIZAR** | **Fase 0** | Organizados em pastas identificáveis: `Content/Nature/Trees/`, `Content/Nature/Foliage/`, `Content/Nature/Rocks/` e `Content/Nature/Textures/` |
| `Content/Audio/Ambience/amb_*` (5 loops) e `Content/Audio/Sfx/` base (`step_*`, `water_splash_*`, `dash_whoosh`, `crouch_cloth`, `melee_*`, `hit_*`, `ui_*`) | **MANTER E REORGANIZAR** | **Fase 0** | Organizados em `Content/Audio/Ambience/` e `Content/Audio/Sfx/{Movement,Combat,Ui}/` |
| `Content/font_ui.{png,json}` | **MOVIDO** | **Fase 0** | Está em `Content/Fonts/` (id `font_ui` no catálogo); o teste de conteúdo confere a cobertura de glifos de todo texto PT-BR |

---

## FASE 0 — Refatoração Completa da Base & Limpeza de Assets (antes da Fase 1)

**Meta da Fase:** refatorar integralmente a base do protótipo atual diretamente na arquitetura [`ESPECIFICACAO_TECNICA.md`](ESPECIFICACAO_TECNICA.md) (`Core` / `Infrastructure` / `Client`), **sem manter código ninja paralelo**, descartando todos os spritesheets de personagens antigos e conteúdo temático oriental e deixando `Content/` limpo apenas com **áudios**, **ambientes/natureza**, **fonte** e **shaders** organizados em pastas claras.

### Etapas (detalhe em `ESPECIFICACAO_TECNICA.md` §15.1)
- **Etapa 0.1 — Esqueleto da Solução:** criar `AmazoniaSombria.sln`, `global.json`, `Directory.*.props`, `.editorconfig`, projetos `Core` / `Infrastructure` / `Client` + 3 projetos de teste (`xUnit`).
- **Etapa 0.2 — Refatoração Completa da Base:** migrar e refatorar integralmente a base reaproveitável do protótipo diretamente para `Core` e `Client` (`GameHost`, `CompositionRoot`, `DisplayService`, `InputService`, `SceneStack`, `GameClock` com passo fixo, `EventBus`, `RenderPipeline`, `BillboardBatch`, `SpriteSheetLoader`, `ObjModelLoader`, `BitmapFont`, `AudioService`/`GameAudioRouter`/`LoopMixer`, base de terreno/céu/câmera/UI), removendo de vez as habilidades e estruturas feudais ninja.
- **Etapa 0.3 — Limpeza e Organização de `Content/`:** remover todos os spritesheets de personagens existentes (`ninja_*`, `samurai_*`, `fighter_*`, `shinobi_*`), pinheiros (`Pine_*`, `Leaf_Pine.png`), SFX de técnicas ninja/pulo e scripts obsoletos (`make_ninja_directions.py`); manter e organizar apenas **áudios** (`Content/Audio/Ambience/`, `Content/Audio/Sfx/{Movement,Combat,Ui}/`), **ambientes/natureza** (`Content/Nature/{Trees,Foliage,Rocks,Textures}/`), **fonte** (`Content/Fonts/`) e estrutura vazia pronta para `Content/Sprites/`, `Content/World/`, `Content/Data/` e `Content/Localization/`.
- **Etapa 0.4 — Camada de Dados SQLite:** integrar `Microsoft.Data.Sqlite`, schema único em `docs/database_schema.sql` + `data/seed/*.sql` (D8/D16), `tools/DataBuilder`, `SqliteGameDataSource` e `SqliteSaveRepository`.
- **Etapa 0.5 — Rede de Segurança & Documentação:** testes de unidade/integração/conteúdo (`Content.Tests`: FKs, dicionário, glifos, assets), CI (GitHub Actions) em Linux e Windows, `DebugOverlay`, `AssetCatalog`; reescrever `CONTEXTO_IA.md` e arquivar `AMBIENTE_CHECKLIST.md` e `CAMERA_AND_MOUSE.md` em `docs/archive/` (D9).

### Validação de Saída da Fase 0
- [x] Zero pasta `Legacy/`, zero código de habilidades/estruturas ninja e zero spritesheets de personagens antigos em `Content/`.
- [x] `Content/` organizado em pastas identificáveis (hoje também com os sprites, modelos e dados das fases seguintes); a cena base roda limpa.
- [x] `dotnet build` = **0 erros, 0 avisos**; `dotnet test` verde; CI configurado em `.github/workflows/ci.yml` (Linux e Windows). Na rodada 1 da auditoria (29/11/2026): build 0/0 e 537 testes passando; depois das rodadas 2 e 3 e da frente R2-X: build 0/0 (Debug e Release) e 777 testes.

---

## FASE 1 — Fundação Técnica, Câmera Top-Down, Banco SQLite & Base Amazônica

**Meta da Fase:** Converter o protótipo 3ª pessoa oriental na fundação real do RPG top-down amazônico com banco SQLite operacional, câmera isométrica/de cima estável, limpeza inicial de assets obsoletos e a **Clareira do Mestre** navegável.

### Pré-requisitos e Validação Técnica (Portão 1)
- [x] **Técnica de Câmera Top-Down (D15 — câmera fixa):** inclinação fixa calibrada em 40° após comparação visual com a referência isométrica de Diablo IV (limite superior da faixa de 30°–40° do *spike* S3), guinada fixa (norte do Tiled no alto da tela), sem rotação ou inclinação pelo jogador; a roda do mouse só aproxima, de 23 m até `min_distance_m` = 10,5 m (V15); billboard inclinado dos sprites (λ = 0,5, `ESPECIFICACAO_TECNICA.md` §8.22–8.23, I-24); mira por raio do cursor contra o relevo. A transparência de copas sobre o jogador foi retirada de vez (V16): as árvores menores da D33 já não cobrem o jogador.
- [x] **Técnica de Banco SQLite:** pacote NuGet `Microsoft.Data.Sqlite` em .NET 10 Linux, cópia de `Content/Data/game_data.db` pelo `.csproj` e diretório multiplataforma para `saves/save_profiles.db` (`AppPaths`).
- [x] **Técnica de Terreno e Colisão:** os limiares de declive do protótipo viraram fonte única em `Core/Movement/SlopeRules` (`WalkableSlopeCos`/`RegainSlopeCos` com histerese). O `World3D` e o `PlayRadius` radial deixaram de existir: o limite do mundo é a geografia (`ESPECIFICACAO_TECNICA.md` §8.7).
- [x] **Decisão Humana Obrigatória antes de codar:** personagens, NPCs, inimigos, chefes, fauna e itens/coletáveis no mundo continuam em **spritesheets 2D (`.png` + `.json`) em billboards HD-2D**, mantendo apenas objetos de cenário selecionados (árvores, rochas e estruturas) em **3D (`.obj`)** — decisão revisada em 25/11/2026 (D2). Validar o pipeline no *spike* S1 (`ESPECIFICACAO_TECNICA.md` §15.3).
- [x] **Técnica de Mundo Contínuo (D3/D13/D16):** montagem das zonas no Tiled pronta (`Content/World/amazonia.world` + 7 mapas em `Regions/` + relevo global `terrain_height.r16`) com frustum culling. **Aceite V86:** as 7 regiões carregaram juntas; VRAM do sistema chegou a 881 MiB de 1 GiB. A travessia formal de 2 regiões do *spike* S2 fica como polimento opcional.

### Itens e Assets Necessários na Fase 1 (Portão 2 — pedir antes de iniciar)
**`dev_1` (Visual / 3D / Texturas):**
- [x] `nat_reusable_base_pack` — validação dos modelos mantidos em `Content/Nature/{Trees,Foliage,Rocks,Textures}/` (já limpos de `Pine_*` na Fase 0).
- [x] `nat_kapok_tree` (`Content/Nature/Trees/kapok_tree_01.obj`) — Samaúma da Clareira.
- [x] `nat_brazil_nut_tree` (`Content/Nature/Trees/brazil_nut_tree_01.obj`) — Castanheira / copa alta.
- [x] `char_protagonist_base` (`Content/Sprites/Characters/Protagonist/`, *paper doll* 3D em camadas — D31, ADR 0001) — Protagonista: 6 corpos (neutro + 5 pinturas de caminho) e as 15 peças de equipamento em folhas direcionais com as animações obrigatórias.
- [x] `tex_ground_forest` (`Content/Textures/ground_dense_forest.png`) — Solo de mata densa (D45, Poly Haven CC0).

**`dev_2` (Áudio / Dados / UI):**
- [x] `aud_amb_reusable_base` (`Content/Audio/Ambience/`) — validação dos 5 loops existentes.
- [x] `aud_sfx_reusable_core` (`Content/Audio/Sfx/{Movement,Combat,Ui}/`) — validação dos SFX base reorganizados na Fase 0.
- [x] Validação de acentuação PT-BR em `Content/Fonts/font_ui.{png,json}` (teste de cobertura de glifos no `Content.Tests`).

### Etapas de Execução
- **Etapa 1.1 — Validação de Assets Amazônicos Base:** validar `CommonTree`/`Bush`/`Fern`/`Rock` em `Content/Nature/`, `Content/Fonts/font_ui` e áudios em `Content/Audio/`; integrar os primeiros spritesheets e árvores amazônicas; atualizar `docs/GDD_ASSETS.json`.
- **Etapa 1.2 — Seeds de Conteúdo da Clareira:** com a infraestrutura SQLite já entregue na **Etapa 0.4**, criar os seeds de conteúdo da Clareira (`zones`, `campfires`, `npcs`, `balance_constants`), com posições espaciais lidas diretamente do mapa Tiled em runtime.
- **Etapa 1.3 — Câmera Top-Down Fixa e Controles:** finalizar `TopDownCamera` para visão de cima fixa (*Diablo/Hades*, D15), sem rotação, inclinação ou *lock-on* que gira a câmera; parâmetros em `Content/Rendering/camera.json`; mira pelo cursor no chão e movimento WASD relativo à tela. A transparência de copas sobre o jogador saiu do escopo (V16) e o zoom pela roda do mouse foi aprovado (V15).
- **Etapa 1.4 — Cenário Base (Clareira do Mestre):** montar a **Clareira do Mestre** no Tiled como primeira região do mundo contínuo (relevo global, materiais do solo, Samaúma, rio e água); a água continua sendo a última superfície desenhada (passe `Water`, `ESPECIFICACAO_TECNICA.md` §6.3).

### Validação de Saída da Fase 1 (Portões 3 e 4)
- [x] Todos os assets da Fase 1 validados em formato, escala, licença e marcados `"done"` ou `"reusable"` em `docs/GDD_ASSETS.json`.
- [x] Zero pinheiros ou estruturas orientais visíveis na Clareira.
- [x] `dotnet build` Debug e Release = **0 erros, 0 avisos**; `game_data.db` e `save_profiles.db` passam em `PRAGMA integrity_check;` e `PRAGMA foreign_key_check;` (30/11/2026).
- [x] **Aceite V86:** o teste de saída desta fase (mira responsiva e meta de 60 FPS) fica como polimento opcional, sem alegação de aprovação técnica. Medições otimizadas em 30/11/2026 ficaram em 35–53 FPS; a melhor captura estável marcou 53 FPS médios (18,75 ms, p99 19,16 ms). A mira não foi validada por input manual nesta sessão. Perfil `performance` e água desligada não resolveram. O NFR-1 continua como critério global para a certificação da v1.

---

## FASE 2 — Fatia Vertical Jogável (Classe Pedra + Economia + Save Manual + M1 e M2)

**Meta da Fase:** Entregar uma fatia vertical completa, divertida e polida: jogar o **Prólogo**, **M1 (Clareira do Mestre)** e **M2 (Aldeia da Onça)** com a **1ª classe perfeita (`stone_warden` — Pedra)**, todas as 6 telas essenciais funcionando, save manual na *Fogueira de Pedra*, degradação de itens ao morrer, *Cabana de Troca* e desbloqueio do 1º *Selo de Raiz*.

### Pré-requisitos e Validação Técnica (Portão 1)
- [ ] **Validação Narrativa:** revisar diálogos do Prólogo, M1 e M2 em `GDD_ROTEIRO_MISSOES.md` e conferir 100% dos termos no `GDD_DICIONARIO.md`.
- [ ] **Técnica de Combate & Game Feel (P45):** validar arquitetura orientada a dados para habilidades (lendo custos/cooldown/raio do SQLite), hit-stop (0,05 s sem quebrar física/áudio), screen shake e pool de partículas.
- [ ] **Técnica de Save & Degradação (P34/P41):** validar transação atômica no SQLite ao salvar na *Fogueira de Pedra* e gravação imediata da perda de durabilidade na morte.
- [ ] **Técnica de UI (P43):** definir layout 1280×720 escalável (sem quebrar em 4K) para as 6 telas na ordem priorizada: `1. ClassSelection` → `2. Inventory (Bornal)` → `3. SkillTree (Raízes)` → `4. MissionJournal` → `5. Shop (Cabana)` → `6. DialogueBox`.

### Itens e Assets Necessários na Fase 2 (Portão 2 — pedir antes de iniciar)
**`dev_1` (Visual / 3D / Sprites / VFX):**
- [x] `nat_acai_buriti_palm`, `nat_collectible_herbs`
- [x] `str_stone_campfire`, `str_five_paths_totem`, `str_root_seal`, `str_fear_clue_props`, `str_trade_hut`, `str_vine_bridge`
- [x] `char_master_kaue`, `char_village_npcs` *(mínimo nesta fase: Pajé Jaguara + Mascate Tupiara)*
- [x] `mob_touched_shade`, `mob_timbo_spitter`
- [x] `tex_ground_igapo_mud` *(margem de rio)*
- [x] `vfx_impact_particles`, `vfx_five_elements` *(ao menos efeitos de Pedra)*

**`dev_2` (Áudio / Ícones / Retratos / UI):**
- [x] `aud_sfx_elem_stone`, `aud_sfx_tools_campfire` *(Fogueira + Selo)*, `aud_sfx_enemy_alerts`, `aud_sfx_items_economy`, `aud_sfx_step_mud`
- [x] `aud_amb_dusk_silence` *(Boca da Noite — para o Prólogo)*
- [x] `aud_voice_npc_onomatopoeia` *(reduzido a feminina, masculina, protagonista e monstros)*
- [x] `aud_mus_combat` (música somente em combate; música regional removida por V89)
- [x] `ico_element_emblems`, `ico_skill_tree` *(árvore completa de Pedra)*, `ico_consumables_economy`, `ico_equipment`, `ico_quest_clues`
- [x] `ui_dialogue_portraits` *(Kauê calmo, Jaguara, Tupiara — feito)*, `ui_hud_frames` *(em andamento no catálogo)*

### Etapas de Execução
- **Etapa 2.1 — Classe Pedra + Combate Base + Tela 1 (Escolha do Caminho):** implementar `stone_warden` (*Pisada de Basalto*, *Fenda da Serra*, *Casca de Rocha*), recurso *Seiva* + cooldown, hit-stop, tremor e partículas usando os arquétipos modulares de habilidade.
- **Etapa 2.2 — Save Manual, Degradação, Bornal e Árvore (Telas 2 e 3):** *Fogueira de Pedra* (3 perfis; F5 salva só perto de uma fogueira, V01), morte com respawn e o snapshot completo salvo logo após renascer (V30), *Bornal* (20 slots, extratos 3 s com recarga curta entre usos, V04), *Raízes do Caminho* (bifurcação 1 de 2 em cada Grau par, 2–14; árvore aprovada pelo dono na V61 a partir do rascunho da V53, com Modificadores nos Graus 6 e 10, ativa ou Habilidade Passiva nos Graus 8 e 12 e ápice de 2 pontos no Grau 14; pontos de habilidade só nos Graus pares, mais o da Maestria; números PROVISIONAL até o *playtest*), distribuição manual de atributos e *Rito da Muda* (cooldown 30 min, devolve a soma dos custos dos nós).
- **Etapa 2.3 — IA Inimiga, Economia, Missões e Diálogos (Telas 4, 5 e 6):** *Vulto-Tocado* e *Cuspidor de Timbó*, *Quadro de Incumbências* + bússola/marcador, *Cabana de Troca* (Âmbar, *Pergaminho de Benzedura*, *Pergaminho das Cinzas*, limite de estoque) e *Caixa de Diálogo* com retratos e onomatopeias.
- **Etapa 2.4 — Integração Prólogo + M1 + M2:** construir **Aldeia da Onça** (`jaguar_village`), Rastro de Medo #1, *Selo de Raiz* abrindo a próxima zona e concessão da 1ª *Dádiva de Vila* (ou *Maestria* se mesmo elemento).

### Validação de Saída da Fase 2 (Portões 3 e 4)
- **Verificações pontuais aceitas pelo dono:** mascate único junto à Cabana da Margem e interação pela cabana; roteiro Prólogo → M1 → save na fogueira → M2; revisão de combate, Quadro de Incumbências, recuperação, reparo e Bornal — todos reportados como corretos. Isso não substitui o ciclo completo abaixo.
- [x] Assets ativos de `stage_1_vertical_slice` e `stage_2_economy_items` auditados: arquivos e créditos conferidos, status `"done"` no JSON (itens `"dropped"` excluídos por V89).
- [x] Teste jogável ponta a ponta aceito pelo dono: Prólogo → M1 → save na fogueira → M2 → morrer e reparar item degradado na cabana → fechar e reabrir save sem perda.

---

## FASE 3 — 4 Classes Restantes, Zonas 3–5, Furtividade, Breu e Virada Narrativa (M3–M6)

**Meta da Fase:** Multiplicar a base validada na Fase 2 para entregar todas as **5 classes**, as **Dádivas de Vila / Maestrias**, as zonas **Vila dos Espinhos**, **Pedreira das Águas** e **Igapó das Estações**, mecânicas de **furtividade**, **puzzle**, **escolta**, **ciclo noturno letal (*Breu*)**, ferramentas (**Cabaça de Fumaça** e **Lanterna de Copaíba**) e o **Mini-Chefe 1 (*O Eco da Voz*, M4)** com a pista dos contos antigos do Ancião Itajubá.

### Pré-requisitos e Validação Técnica (Portão 1)
- [ ] **Validação Narrativa:** conferir em `GDD_ROTEIRO_MISSOES.md` que **M4, M5 e M6 mantêm a suspeita graduada** (contos antigos de Itajubá + cicatriz na M6) **sem revelar o pacto do Mestre antes da M8**.
- [x] **Técnica de Furtividade e Escolta (M3):** validar cone de visão/alcance de detecção dos inimigos, cobertura em arbustos, estado invisível da *Cabaça de Fumaça* (3 s) e IA simples/confiável para escolta curta (evitar travamento em obstáculos).
- [x] **Técnica de Iluminação Noturna / Breu (M6):** iluminação noturna e `MoodVignette` ativas; recorte radial do *Breu* (PI-11) retirado por redução de escopo. Regras no código: `zones.night_danger_mult` aumenta o **alcance de detecção** dos inimigos no *Breu* (V54) e a Lanterna ilumina o **jogador** (`perception_breu_light_mult` = 0,6, V59).
- [x] **Técnica de Boss State Machine (M4):** validar máquina de estados reutilizável para chefes (fases, telegrafia de golpes, invocações/ecos) que também servirá na M8.

### Itens e Assets Necessários na Fase 3 (Portão 2 — pedir antes de iniciar)
**`dev_1` (Visual / 3D / Sprites / VFX):**
- [x] `nat_thorn_bush_vine`, `nat_giant_water_lily`, `nat_quarry_rocks`, `nat_mist_fungus`
- [x] `char_protagonist_base` *(finalizar as 4 paletas/pinturas restantes)*, `char_village_npcs` *(Araçá, Itajubá, Iaraçaba)*
- [x] `mob_deep_bark` *(feito em 3D pré-renderizado, V85)*, `mob_twisted_beast` *(feito)*, `mob_hungry_echo` *(feito)*
- [x] `boss_voice_echo` *(Mini-Chefe M4)*
- [x] `fauna_amazon_ambient`
- [x] `tex_ground_quarry_stone` (asset criado e integrado pelo material Tiled; terceiro canal do shader)
- [x] `vfx_five_elements` *(completar Estações, Flora, Mortos, Animais)*
- [x] `vfx_tools_and_dead_lights` (atlas 8×8, metadados e consumidor runtime: ferramentas, Cratera, chefe, projéteis e vaga-lumes Tiled)

**`dev_2` (Áudio / Ícones / Retratos):**
- [x] `aud_amb_jungle_storm` (loop criado e atribuído ao preset de atmosfera do Igapó)
- [x] `aud_amb_waterfall`, `aud_amb_stream`, `aud_amb_frog_chorus` (loops posicionais para emissores Tiled)
- [x] `aud_sfx_elem_seasons`, `aud_sfx_elem_flora`, `aud_sfx_elem_dead`, `aud_sfx_elem_animals`, `aud_sfx_tools_campfire` *(Cabaça de Fumaça + Lanterna de Copaíba; o áudio da Lanterna já existe)*
- [x] `aud_voice_npc_onomatopoeia` *(escopo reduzido a feminina, masculina, protagonista e monstros; `aud_voice_entity_echoes` descartado)*
- [x] `aud_sfx_echo_voice_lure` *(três variações CC0 geradas; cue posicional usa os arquivos próprios)*
- [x] `aud_mus_miniboss` *(descartado por redução de escopo — usa `aud_mus_combat`)*
- [x] `ico_tools`, `ico_skill_tree` *(ícones das outras 4 classes + Dádivas/Maestrias)*
- [x] `ico_skill_tree_v61_nodes` *(50 ícones dos nós novos dos Graus 6–14 + 20 restantes de Grau 4, Dádivas e Maestrias gerados e empacotados em `skills_sheet.png`)*
- [x] `ui_dialogue_portraits` *(Araçá, Itajubá, Iaraçaba, eco de Yara)*

### Etapas de Execução
- **Etapa 3.1 — As 4 Classes Restantes & Dádivas/Maestrias:** cadastrar no SQLite e implementar `season_shaman`, `thorn_hunter`, `ash_stalker` e `beast_runner`, garantindo que qualquer classe vence M1–M2 (P20) e recebe *Dádiva de Vila* ou *Maestria* corretamente.
- **Etapa 3.2 — M3 (`m3_thorns` — Vila dos Espinhos):** cenário fechado, sistema de furtividade, escolta curta, Rastro #2 (amuleto corroído antigo) e ferramenta **Cabaça de Fumaça**.
- **Etapa 3.3 — M4 (`m4_quarry` — Pedreira das Águas):** serras/cachoeiras, inimigo *Casca-Funda*, puzzle das 3 pedras-selo, **Mini-Chefe 1 (`voice_echo`)** com ecos de Yara e diálogo dos contos antigos do Ancião Itajubá.
- **Etapa 3.4 — M5 (`m5_igapo`) e M6 (`m6_dark_night`):** *Igapó das Estações* sob Tormenta, *Fera-Torta*, Rastro #3, defesa noturna no *Breu* contra *Eco-Faminto*, ferramenta **Lanterna de Copaíba** e cena da cicatriz de Kauê.

### Validação de Saída da Fase 3 (Portões 3 e 4)
- **Verificações pontuais aceitas pelo dono:** M3 (`m3_thorns` — Vila dos Espinhos) e M4 (`m4_quarry` — Pedreira das Águas) concluídas em playtest. Isso não substitui o teste completo M1 → M6 abaixo.
- [x] Todos os assets de `stage_3_zones_classes` validados e marcados `"done"` em `docs/GDD_ASSETS.json` (com os itens fora de escopo marcados `"dropped"`).
- [x] Shaders antigos (`shunshin_*`) removidos (V47, 29/11/2026).
- [ ] Teste completo de M1 até M6 rodando com pelo menos 2 classes diferentes (confirmando furtividade, puzzle, Mini-Chefe M4, noite/Lanterna e zero bloqueios).
- [ ] `dotnet build` = **0 erros, 0 avisos**; 60 FPS no Igapó sob chuva e partículas.

---

## FASE 4 — Clímax Final (M7–M8), Dificuldades, Expurgo Final de Assets & Polimento da v1

**Meta da Fase:** Concluir a campanha com **M7 (Borda dos Antigos + Emboscada de Elite Tier 5)** e **M8 (Cratera das Luzes + Confissão de Kauê + Chefe Final em 2 Fases + Epílogo)**, ativar os 3 presets de dificuldade (`easy`/`normal`/`hard`), curva até nível 15 (missões secundárias/caçadas no *Breu*), remover **100% dos resíduos/assets órfãos** e certificar a v1 pronta.

### Pré-requisitos e Validação Técnica (Portão 1)
- [ ] **Validação Narrativa:** conferir palavra por palavra os diálogos da M7, a cena do colar de Yara, a confissão completa de Ancião Kauê, as 2 fases da luta final e o epílogo (incluindo a faísca pós-créditos) contra `GDD_ROTEIRO_MISSOES.md` e `GDD_DICIONARIO.md`.
- [ ] **Técnica da Luta Final em 2 Fases (M8):** validar transição fluida entre `master_kaue` (Fase 1) → descarte pelas Luzes Mortas → `void_anhanga` (Fase 2A ilusões/medo + interação com *Lanterna de Copaíba* → Fase 2B núcleo das *Luzes Mortas*). Implementado (V56): as formas mudam aos 75% / 50% / 25% de vida (provisório) e a luz da Lanterna perto do chefe adianta a troca em 10% de vida; um golpe grande não pula forma: o dano além do limiar da próxima forma se perde (V62); falta dar visual e ataque próprios a cada forma (PI-5).
- [ ] **Técnica de Balanceamento & Dificuldades (P6/P40):** validar multiplicadores em `difficulty_presets` (`easy`/`normal`/`hard`), 5 tiers de inimigos e curva de XP (`level_progression` 1..15).

### Itens e Assets Necessários na Fase 4 (Portão 2 — pedir antes de iniciar)
**`dev_1` (Visual / 3D / Sprites):**
- [x] `nat_dead_hollow_tree`
- [x] `str_ancients_ruins`, `str_crater_altar`
- [x] `char_village_npcs` *(Guardião Moacir)*
- [x] `boss_master_kaue_phase1`, `boss_void_anhanga` *(ambos `"done"` em `docs/GDD_ASSETS.json`)*
- [x] `tex_ground_crater_ash`

**`dev_2` (Áudio / Música / Retratos):**
- [x] `aud_amb_crater_drone`
- [x] `aud_mus_final_boss` *(Fase 1 Mestre + Fase 2 Luzes Mortas; um loop com dois movimentos, V111)*
- [x] `aud_voice_npc_onomatopoeia` *(coberto pelos bancos feminino/masculino/protagonista/monstros)*
- [x] `ui_dialogue_portraits` *(Moacir, Kauê revelado/sombrio)*

### Etapas de Execução
- **Etapa 4.1 — M7 (`m7_no_return` — Borda dos Antigos):** ruínas suspensas no *Breu*, uso ativo da *Lanterna de Copaíba*, Rastro #4 (Árvore-Oca de amuletos), **Emboscada da Guarda de Elite dos Sem-Volta (Tier 5)**, *Dádiva/Maestria dos Mortos* e **Amuleto da Rasgadura**.
- **Etapa 4.2 — M8 (`m8_dead_lights` — Cratera das Luzes):** arena final vitrificada (`is_boss_arena = 1`), colar de Yara, diálogo-confissão de Kauê, **Fase 1 (`master_kaue`)**, **Fase 2 (`void_anhanga` / As Luzes Mortas)** e **Epílogo (O Nascer de Kuaracy)**.
- **Etapa 4.3 — Dificuldades, Níveis 11–15 e Polimento:** ativar `easy`/`normal`/`hard`, adicionar missões secundárias / caçadas noturnas no *Breu* para progressão de níveis 11–15, ajustar timings de hit-stop, áudio e câmera.
- **Etapa 4.4 — Expurgo Final de Assets & Certificação da v1:**
  - Rodar auditoria automática comparando **todos os arquivos em `Content/`** contra `docs/GDD_ASSETS.json` → **0 arquivos órfãos**, **0 assets orientais antigos**, **100% dos assets ativos com status `"done"` ou `"reusable"`** (itens `"dropped"` estão fora do escopo) e `license_or_source` preenchido em `CREDITS.md`.
  - Testar campanha completa (M1 → M8) validando que **todas as 5 classes** completam o jogo sem soft-lock, com save/load íntegro e **>= 60 FPS** no PC mais fraco da equipe.

### Validação de Saída da Fase 4 — Critério de Pronto da v1
- [x] 100% dos 110 registros de `docs/GDD_ASSETS.json` resolvidos (102 `done`, 3 `reusable`, 0 `pending`, 5 `dropped`); nenhum arquivo não catalogado em `Content/`.
- [ ] `dotnet build` e `dotnet build -c Release` com **0 erros e 0 avisos**.
- [ ] `PRAGMA foreign_key_check;` limpo em `game_data.db` e `save_profiles.db`.
- [ ] Campanha completa (1–2 h) jogável do Prólogo ao Epílogo nas 5 classes, nas 3 dificuldades, a >= 60 FPS.

---

## Resumo de Carga de Assets por Fase (para os 2 Devs)

| Fase | Foco | Assets `dev_1` | Assets `dev_2` | Limpeza Obrigatória |
|---|---|---|---|---|
| **Fase 0** | Refatoração Completa da Base + Limpeza de `Content/` + SQLite | — | — | Remover spritesheets de personagens ninja, `Pine_*`, código/SFX de habilidades e pulo ninja; organizar áudios e ambientes em pastas claras |
| **Fase 1** | Base Top-Down + Clareira no Tiled + Spritesheet Base | 6 itens (`stage_0`) | 2 pacotes base + fonte | Validar paleta/escala dos assets mantidos e catalogar novos |
| **Fase 2** | Fatia Vertical (Pedra + M1/M2 + Economia/Save) | 14 itens (`stage_1` + `stage_2`) | 16 itens (`stage_1` + `stage_2`) | Substituir placeholders provisórios pelos assets finais da fatia |
| **Fase 3** | 4 Classes + Zonas 3–5 + M3–M6 + Mini-Chefe M4 | 11 itens (`stage_3`) | 9 itens (`stage_3`) | Feito: shaders `shunshin_*` apagados (V47) |
| **Fase 4** | M7–M8 + Chefe Final 2 Fases + Dificuldades + Polimento | 7 itens (`stage_4`) | 3 itens (`stage_4`) | Expurgo final: **0 arquivos órfãos** em `Content/` e 100% `license_or_source` preenchido |
