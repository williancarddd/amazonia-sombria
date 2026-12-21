# Contexto Técnico para IAs — AmazoniaSombria v1

Documento de referência rápida para agentes de IA e desenvolvedores (atualizado em 29/11/2026, depois das rodadas 1 a 4 da auditoria).
Para contratos, invariantes e decisões completas, consulte [`ESPECIFICACAO_TECNICA.md`](ESPECIFICACAO_TECNICA.md) (v1.0) e [`AGENTS.md`](../AGENTS.md). O que foi decidido mas ainda não está no código fica na §18.4 da especificação (`PI-n`), junto com as perguntas abertas ao dono (`Q-n`).

---

## 1. Visão Geral

- **Projeto:** RPG de ação offline top-down em estilo **HD-2D** ambientado na floresta amazônica sombria.
- **Stack:** C# / .NET 10 / MonoGame 3.8.6.1 DesktopGL + SQLite (`Microsoft.Data.Sqlite`) + DotTiled + `xUnit`.
- **Visual (D2 / D15):**
  - Personagens, NPCs, inimigos, chefes, fauna e itens coletáveis em **spritesheets 2D (`.png` + `.json`)** desenhados em billboards inclinados (`Content/Rendering/camera.json`). Os VFX usam spritesheets, partículas e malhas 3D leves (D56).
  - Apenas objetos de cenário selecionados (árvores, rochas, folhagens e estruturas) em **3D estático (`.obj` + `.png`)**.
  - Câmera top-down perspectiva **fixa** (`pitch = 40°`, `yaw = 0°`, sem rotação nem inclinação pelo jogador). A roda do mouse só **aproxima**: de `distance_m` (23 m) até `min_distance_m` (10,5 m) (zoom aprovado, V15).
  - Não há transparência de copas (V16, decisão final): as árvores da D33 não cobrem o jogador.

---

## 2. Estrutura da Solução (`AmazoniaSombria.sln`)

| Projeto | Responsabilidade |
|---|---|
| `src/AmazoniaSombria.Core` | Domínio puro: `GameClock` (passo fixo 1/60 s + hit-stop), `EventBus`, `Actor` (com a posição do passo anterior para a interpolação), `KinematicController` (2,5D com esquiva e salto em arco, D32), `SlopeRules`, `SpatialHashGrid`, `NavigationService` (`NavGrid` global + A*) + `PathFollower`, `PerceptionSystem`, `AbilityCaster` + `SkillEffectCatalog` + `PassiveModifiers`, habilidades de NPC (`Abilities/Npc`), `CombatResolver`, `EnemyStateMachine` + `EnemyBehaviorCatalog` + `BossEncounterProfile`, `MissionRunner` + `ObjectiveGuidance` + `MissionClock`, `ProgressionSystem` (árvore V61), `TimeOfDay`, `AshRiteService`, `SaveService`, definições imutáveis (`ItemEffectCatalog` incluído) e `SessionSnapshot`. Proibido depender de GPU/IO/Input/SQLite. |
| `src/AmazoniaSombria.Infrastructure` | SQLite (`SqliteGameDataSource`, `SqliteSaveRepository`, `SchemaBootstrap`, `SaveSchemaMigrations`), Tiled (`TiledWorldReader`), relevo (`HeightfieldReader`), localização JSON (`JsonTextProvider`), configurações (`JsonSettingsStore`), logs rotacionados e `AppPaths`. |
| `src/AmazoniaSombria.Client` | Executável MonoGame: `GameHost` (raiz de composição: o **único** que cria serviços de longa duração, I-5), `DisplayService`, `FrameLimiter`, `InputService` + `GameActionCatalog`, `SceneStack`, `GameplayScene` + `RpgSessionController` (implementam as etapas do passo fixo e da sessão; o estado em `Core/Session/GameSession` e a ordem em `Core/Session/GameSimulation`, V112; o restante da PI-1 segue aberto), `TopDownCamera`, `RenderPipeline` + `SceneRenderTarget`, `LightingState`, renderizadores, `BillboardBatch`, `WorldBuilder`, `PresentationClock`, `FeedbackDirector`, `Client/UI` (layouts, `ControlHints`, `SkillEffectViews`, `SkillTreeScroll`), áudio (`AudioService`, `GameAudioRouter`, `WeaponSoundBook`, `SoundPropagation`, `AmbientSoundField`, `LoopMixer`) e `Client/Debug` (somente DEBUG). |
| `tools/DataBuilder` | Gera `Content/Data/game_data.db` (gerado **e versionado**) a partir de `docs/database_schema.sql` (Parte 1) + `data/seed/*.sql` e valida FKs + integridade. |
| `tests/AmazoniaSombria.*.Tests` | `Core.Tests` (regras de domínio), `Infrastructure.Tests` (SQLite, atomicidade e migrações do save), `Content.Tests` (FKs, palavras proibidas, glifos, câmera I-24, catálogo de assets, mapas, I-17 parcial) e `Client.Tests` (catálogo de ações, teclas, dicas de tecla, buffer de entrada, ritmo de quadros, interpolação no desenho, pilha de cenas, layouts e rolagem da HUD, assets e áudio). |

---

## 3. Organização de `Content/` (D17)

```text
Content/
├─ Audio/
│  ├─ Ambience/          # Laços de floresta, pássaros, margem, grilos e vento
│  ├─ Sfx/
│  │  ├─ Movement/       # Passos, água, esquiva e agachar
│  │  ├─ Combat/         # Golpes, impactos e mortes
│  │  ├─ Ritual/         # Som do ritual (Rito da Muda)
│  │  └─ Ui/             # Feedback sonoro de interface
│  └─ CREDITS.md         # Fonte e licença de cada som
├─ Data/                 # game_data.db (gerado pelo DataBuilder e versionado; refazer após mudar seeds).
│                        # No build, docs/GDD_ASSETS.json é copiado para Data/ da saída.
├─ Fonts/                # font_ui.{png,json} (id font_ui)
├─ Localization/         # pt-BR.json (todos os textos de UI)
├─ Nature/
│  ├─ Trees/ · Foliage/ · Rocks/   # Modelos 3D de natureza (.obj + .mtl)
│  └─ Textures/          # Texturas de natureza (.png)
├─ Rendering/            # camera.json (câmera e zoom, D15/V15), atmospheres.json (névoa, luz e leito por bioma, D28),
│                        # fireflies.json (colônias de vaga-lumes, D46/V22)
├─ Shaders/              # 12 shaders compilados (.mgfx), catálogo `shader`: terreno, vento, água (superfície, onda e 7 passes de fluido), VFX
├─ Sprites/              # Spritesheets HD-2D .png + .json (D2, D19)
│  ├─ Characters/        # Protagonist/ (paper doll, D31), master_kaue, VillageNpcs/<npc_id>_sheet
│  ├─ Enemies/           # Vulto-Tocado, Cuspidor de Timbó
│  └─ Items/             # props, coletáveis, pedras-selo, troncos de treino e Rastros de Medo (+ decalques vistos de cima)
├─ Structures/           # Estruturas 3D (.obj + .mtl + .png; variantes _01, _02…)
├─ Textures/             # Solo (ground_dense_forest.png, D45)
├─ UI/
│  ├─ Cursors/           # cursors_<32|48|64|96>.png + .json
│  ├─ Hud/               # ui_amazon_atlas (peças 9-slice), ui_hud_sculpted (D21)
│  ├─ Icons/             # app_icon.png (id app_icon) e folhas de ícones por grupo (.json mapeia id do banco → célula)
│  ├─ Portraits/         # portrait_<npc_id>[_<portrait_mood>].png (256×256)
│  ├─ Prologue/ · Title/ # Ilustrações do Prólogo e fundo da tela inicial
│  └─ Textures/          # Superfícies de painel (madeira, casca, couro, papel, pergaminho)
├─ Vfx/                  # Atlas de partículas e de elementos, ruído (.png + .json)
│  └─ Meshes/            # vfx_{pillar,ring,vortex,dome}.obj (D56)
└─ World/                # amazonia.world + Regions/<zone_id>.tmj (7, Tiled, §8.20); terrain_height.r16/.json gerados e versionados
```

A arte crua gerada fica em `content-src/art/**/raw/` (fora do build) e é empacotada para `Content/` por `tools/pack_*.py` (D19). As referências do banco (`*_asset_id`) apontam para IDs do `GDD_ASSETS.json`; o código resolve assets pelo `AssetCatalog` (I-19), os arquivos fixos sem ID por `Client/Assets/ContentFiles` e os shaders por `ShaderLoader`. Restam por caminho fora de `Client/Assets` só `skill_vfx_surface.mgfx` e `Sprites/Fauna` na `GameplayScene` (PI-11).

---

## 4. Comandos Principais

```bash
dotnet restore AmazoniaSombria.sln
dotnet build AmazoniaSombria.sln
dotnet build AmazoniaSombria.sln -c Release
dotnet test AmazoniaSombria.sln
dotnet run --project src/AmazoniaSombria.Client
```

- **Banco e catálogo.** Rode `dotnet run --project tools/DataBuilder` após editar schema ou seeds. Rode `python3 tools/build_tiled_project.py` para atualizar os tipos do Tiled quando os dados usados pelo editor ou o catálogo mudarem.
- **Mapas.** Os mapas em `Content/World/Regions/*.tmj` são a fonte do mundo: edite-os no Tiled e rode `python3 tools/build_heightmap.py` para atualizar o relevo e as prévias.
- **Shaders.** `python3 tools/build_shaders.py` gera os `.mgfx`; todo shader novo entra em `ShaderLoader.RuntimeShaders` e no catálogo (categoria `shader`). Carregue shaders só em construtores e etapas de carga, **nunca durante `Draw`**: cada carga desenha um triângulo de prova num alvo 1 × 1 para forçar a compilação do GLSL (e restaura alvos, estados, *viewport* e *scissor*), o que quebraria um passe em andamento.
- **Medir o ritmo de quadros.** Desligue o VSync em Configurações › Vídeo (o `FrameLimiter` limita a 240 FPS) e rode com `AMAZONIA_DEBUG_OVERLAY=1` para abrir o `DebugOverlay` já no boot.
- **Saves de teste.** Rode o jogo com `XDG_DATA_HOME=<diretório de rascunho>` (Linux) para nunca tocar saves e configurações reais.

### 4.1 Variáveis de ambiente (todas só em builds DEBUG)

| Variável | Valores | Efeito |
|---|---|---|
| `AMAZONIA_DEV_MODE` | `1` ou `true` | Liga o modo de desenvolvimento (começa desligado): zonas abertas, itens, Âmbar, classe escolhida |
| `AMAZONIA_DEBUG_LOCK_ZONES` | `1` | Com o modo de desenvolvimento, mantém os Selos de Raiz fechados |
| `AMAZONIA_DEV_CLASS` | `<class_id>` | Classe inicial das sessões novas do modo de desenvolvimento |
| `AMAZONIA_DEBUG_START` | `gameplay`, `prologue[:n]` ou `epilogue[:n]` | `gameplay`: sessão descartável no perfil 3, sem tela de carga e **sem save automático nenhum**; `prologue[:n]` / `epilogue[:n]`: abre o Prólogo ou o Epílogo no cartão `n` |
| `AMAZONIA_AUTO_SCREENSHOT_S` | `s[,s…]` | Capturas automáticas tantos segundos após o boot |
| `AMAZONIA_DEBUG_COMBAT` | `1`, `passive`, `seasons`, `seasons_night`, `seasons_gust` | Cenas de teste de combate (golpear o primeiro inimigo, ficar parado entre dois, vitrine de Estações de dia ou de noite, zona `gust` da *Dádiva das Estações* lançada de novo a cada recarga — V73) |
| `AMAZONIA_DEBUG_TELEPORT` | `x,z` | Teleporta uma vez para o ponto |
| `AMAZONIA_DEBUG_MODAL` | `map`, `ash_rite`, `bag`, `skill_tree`, `totem` (ou `class`), `loot` (primeiro corpo de chefe com espólio), `dialogue:<id>` (toca esse diálogo uma vez) | Abre o modal uma vez (`skill_tree` = *Raízes do Caminho*) |
| `AMAZONIA_DEBUG_OVERLAY` | `1` | Abre o `DebugOverlay` (FPS, tempo de quadro) já no boot, sem precisar do F3 |
| `AMAZONIA_DEBUG_TOD` | hora (`float`) | Hora inicial e ignora os períodos forçados de missão (capturas noturnas) |
| `AMAZONIA_WATER_NS` | `0` | Desliga a simulação Navier-Stokes da água |
| `AMAZONIA_WATER_REFRACT` | `0` | Desliga a refração da água |
| `AMAZONIA_TERRAIN_PBR` | `0` | Desliga os mapas de normal e roughness do chão da floresta |
| `AMAZONIA_REFERENCE_CONTENT_DB` | caminho | Só testes: banco de referência gerado pelo CI para comparar com o versionado |

Teclas de DEBUG: F3 (`DebugOverlay`) e F12 (captura em `<dados do usuário>/screenshots/`). Detalhes em §8.27 da especificação.

---

## 5. Invariantes Críticos

1. **Ordem de desenho (`RenderPipeline`):** `OpaqueStatic → GroundDecals → SpritesCutout → Water → TransparentSorted → CustomEffects → Additive → PostProcess → Ui`. Não há passe de céu (V40): a cor de limpeza é a cor da névoa. Água sempre com `DepthRead` antes das transparências ordenadas. O pipeline é dono do alvo de cena (`SceneRenderTarget`) e o resolve no backbuffer logo antes do `PostProcess`.
2. **Folhagem recortada:** `ReferenceAlpha` fixo de 128 no `AlphaTestEffect` e no shader de vento; nenhuma copa esmaece (V16).
3. **Tempo:** `GameClock` é o único acumulador da simulação (`IsFixedTimeStep = false`; o VSync dá o ritmo ou, com ele desligado, o `FrameLimiter` a 240 FPS); simulação só recebe Δ (I-6); a água em GPU tem relógio de apresentação próprio. Views e VFX que seguem o tempo simulado usam o Δ do `PresentationClock` (limitado a 0,1 s); o tempo real de câmera e ambiente também é limitado a 0,1 s.
   - **Desenho interpolado:** todo `Actor` (e projétil) guarda a posição do passo anterior (`BeginFixedStep`) e é desenhado em `GetInterpolatedPosition(α)`. O α vem de `RenderContext.InterpolationAlpha`, que a `GameplayScene` preenche com o `_drawAlpha` dela — o α do relógio, **congelado** na pausa e com modal aberto (senão os atores tremem entre os dois últimos passos). Telegrafias, overlays de status, rastros e barras de vida seguem a posição desenhada; acertos e alcance usam sempre a posição crua do passo.
4. **Luz única por quadro:** renderizadores leem só o `LightingState` do `RenderContext` (V38); `LightDir` aponta para o sol/lua (V18).
5. **Sem estado global mutável:** resolução e escala de UI vivem em `DisplayService`.
6. **Input em ponto único:** somente `AmazoniaSombria.Client.Input` acessa `Keyboard`/`Mouse`. Toda ação nova segue o passo a passo de `AGENTS.md` §3 (`GameActionCatalog`). `MenuConfirm` (Enter ou Space) só nos menus de entrada, no Prólogo e no diálogo; `Confirm` (só Enter) na pausa e nos modais do jogo; modais navegam por `Navigate*` (V26, V52). Toda dica que nomeia tecla é uma linha de `UI/Presenters/ControlHints`.
7. **Game feel em um dono:** hit-stop, tremor, flash, números e VFX só no `FeedbackDirector` (V37).
8. **Save:** todo save passa pelo `SaveService`; o esquema é a Parte 2 de `docs/database_schema.sql` (embutida); mudar o esquema exige um passo novo em `SaveSchemaMigrations` (V32, V33).
9. **Idioma:** 100% inglês em código, comentários, logs e SQL; PT-BR exclusivamente no banco SQLite e em `Content/Localization/pt-BR.json`, validado automaticamente contra `docs/GDD_DICIONARIO.md`. Números exibidos passam por `UiNumberFormat` (vírgula decimal, V27).
10. **Build 0/0:** manter `dotnet build` (Debug e Release) e `dotnet test` com 0 erros e 0 avisos (CI valida `-c Release` com `TreatWarningsAsErrors`).

---

## 6. Onde está cada coisa (módulos citados com frequência)

| Módulo | Para que serve |
|---|---|
| `Client/Bootstrap/GameHost` | Raiz de composição: cria log, configurações, input, textos, `GameDataSet`, catálogo, repositório de save, áudio e tema; valida os shaders no boot; fechamento seguro (D38) |
| `Client/Scenes/Gameplay/RpgSessionController.*` | Sessão de jogo: monta os sistemas do `Core`, roda o passo da sessão, combate, interações, missões no mundo, morte e save |
| `Client/Rendering/Lighting/LightingState` | Luz, névoa e sombra do quadro, montadas uma vez do `TimeOfDay` |
| `Client/Rendering/{Terrain,Vegetation,Decals,Water}/…Renderer` | Desenho do terreno, da vegetação/estruturas, das sombras de cenário e da água |
| `Client/Rendering/SceneRenderTarget` | Alvo de cena do pipeline (refração da água, resolução antes do pós-processo) |
| `Client/Assets/ShaderLoader` | Nome de shader → arquivo; `ValidateAll` no boot (carrega e compila); `TryLoad`/`TryLoadFile` com reserva; nunca durante `Draw` |
| `Client/Platform/FrameLimiter` · `Client/Presentation/PresentationClock` | Limite de 240 FPS com VSync desligado (sono em passos de 1 ms + espera curta); Δ de apresentação e tempo exibido `S + α·Δ` |
| `Client/Presentation/Feedback/FeedbackDirector` | Eventos → hit-stop, câmera (`ICameraFeedback`), flash, números e VFX; dono dos sistemas de partículas e VFX (inclusive a ondulação da isca de voz, `VoiceLureVfx`) |
| `Client/Presentation/Feedback/HitStopTuning` | Duração do hit-stop por peso de arma e tipo de golpe, lida uma vez de `balance_constants` (V67) |
| `Client/Scenes/Gameplay/DialogueInputGate` | Regra de entrada do diálogo: Esc fecha na hora; avançar espera `dialogue_advance_grace_s` depois de cada diálogo aberto (V63) |
| `Client/UI` | `ScreenLayouts` (geometria única das telas), `SkillTreeScroll` (Raízes com 4 Graus visíveis), presenters (`ControlHints`, `SkillEffectViews`, `StatPresenters`, `KeyLabels`, `UiNumberFormat`), `HotbarModel` (4 slots), `UiTextLayout` |
| `Client/World/SceneryClassifier` · `SceneryCollisionProfile` · `WindField` | Como cada modelo se move e projeta sombra; tamanho dos bloqueadores (banco); vento único |
| `Core/Navigation/NavigationService` · `PathFollower` | `NavGrid` global montado sob demanda (e um segundo, na folga dos chefes), A*, e o seguidor de caminho de cada inimigo (com memória de alvo inalcançável) |
| `Core/AI/EnemyBehaviorCatalog` · `Core/Abilities/Npc/*` | `behavior_json` lido e validado uma vez na sessão; habilidades de NPC (`knockback_immunity` dos chefes, V51; `voice_lure` do *Eco-Faminto*, V70, que arma o golpe de emboscada) |
| `Core/AI/BossPhaseMachine` | Fases dos chefes, uma por avaliação, e o portão de vida (`GateHealth` → `HealthComponent.DamageFloor`, V62): nenhum golpe pula uma forma |
| `Core/Definitions/ItemEffects` | `items.effect_json` tipado (atalhos Q/R, ferramentas, luz da lanterna) |
| `Core/Missions/ObjectiveGuidance` | Lembretes e fala ao começar um objetivo, vindos de `world_behavior_json` |
| `Core/Missions/MissionClock` | Impõe o período forçado da missão à visão local do jogador (sem parar o relógio do mundo) até o objetivo com `time_on_complete` (V03/V55/V103) |
| `Core/World/AshRiteService` | Regras do Rito das Cinzas (V17) |
| `Core/Abilities/SkillEffectCatalog` | Leitura tipada de `skills.effect_json` na carga (estrita em DEBUG, V36) |
