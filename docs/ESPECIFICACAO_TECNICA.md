# Especificação Técnica e Metodológica — AmazoniaSombria v1

| Campo | Valor |
|---|---|
| Versão do documento | 1.5 (V90–V91 em 30/11/2026; decisões registradas em §18.1) |
| Data | 30/11/2026 |
| Escopo | Arquitetura de software, modelo de execução, subsistemas, pipeline de conteúdo, qualidade e plano de refatoração da base |
| Decisões já incorporadas | **D1** nome raiz `AmazoniaSombria` · **D2** estilo **HD-2D** (spritesheets 2D para personagens/criaturas/itens + 3D estático apenas em objetos de cenário selecionados; VFX também com malhas leves, D56) · **D3** regiões montadas no **Tiled** · **D13** **mundo contínuo** com frustum culling e raio de atividade · **D15** **câmera fixa** + **billboard inclinado** (zoom só para perto, V15) · **D16** processo e infraestrutura enxutos para 2 devs · **D17** refatoração direta e completa da base (sem `Legacy/` paralelo) · **D18** arte específica do jogo gerada pelos prompts de `docs/prompts/` (pixel art, 64 px/m) · **D-S** solução com **3 projetos** + 4 projetos de teste (`xUnit`) · **D4–D57** e **V01–V91** (§18.1) |
| Decisões pendentes | Nenhuma de arquitetura. Restos de implementação e perguntas ao dono: §18.4 (`PI-n`, `Q-n`). A fase atual do plano é calculada das caixas do próprio plano (`tools/plan_status.py`) |

---

## 0. Convenções deste documento

### 0.1 Palavras normativas
As palavras **DEVE**, **NÃO DEVE**, **RECOMENDADO**, **NÃO RECOMENDADO** e **PODE** têm o sentido da RFC 2119:

- **DEVE / NÃO DEVE**: requisito obrigatório. Violá-lo é defeito, mesmo que o jogo funcione.
- **RECOMENDADO / NÃO RECOMENDADO**: pode ser contrariado com justificativa escrita no PR.
- **PODE**: opcional.

### 0.2 Identificadores
| Prefixo | Significado | Exemplo |
|---|---|---|
| `A-n` | Premissa (*assumption*) adotada por esta especificação | A-3 |
| `I-n` | Invariante do sistema, verificável por teste ou medição | I-7 |
| `R-n` | Regra de domínio derivada do GDD | R-12 |
| `NFR-n` | Requisito não funcional quantificado | NFR-1 |
| `D-n` | Decisão (tomada ou pendente) | D4 |
| `P-n` | Pergunta/decisão inicial do GDD (consolidada em `GDD_ESQUELETO.md`) | P34 |
| `RISK-n` | Risco técnico | RISK-2 |
| `V-n` | Decisão do dono na auditoria de 29/11/2026 (§18.1.1) | V15 |
| `PI-n` | Pendência de implementação: decidido aqui, ainda não está no código (§18.4) | PI-11 |
| `Q-n` | Pergunta aberta ao dono, levantada na auditoria e ainda sem resposta (§18.4); um número respondido não é reutilizado | Q-23 |

### 0.3 Precedência entre documentos
Siga [`AGENTS.md`](../AGENTS.md) para as regras de trabalho. Para o conteúdo e as regras de jogo, consulte os GDDs vigentes:

- [`GDD_ESQUELETO.md`](GDD_ESQUELETO.md) cobre o escopo e as mecânicas da v1.
- [`GDD_HISTORIA.md`](GDD_HISTORIA.md) cobre a história e o mundo.
- [`GDD_ROTEIRO_MISSOES.md`](GDD_ROTEIRO_MISSOES.md) cobre a sequência de missões, as falas e o ritmo das revelações.
- [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md) cobre o vocabulário exibido ao jogador.
- [`NARRATIVA_CONTRATO.md`](NARRATIVA_CONTRATO.md) fixa os fatos canônicos, o calendário de revelações e as regras de continuidade que o agente `story-judge` e os testes `NarrativeContinuityTests` conferem.

Para dados e assets, consulte [`database_schema.sql`](database_schema.sql), [`DATABASE_DESIGN.md`](DATABASE_DESIGN.md) e [`GDD_ASSETS.json`](GDD_ASSETS.json). Para arquitetura e contratos técnicos, consulte esta especificação, seguida pelos [ADRs](adr/) aplicáveis e pelo código existente. O [plano de desenvolvimento](PLANO_DESENVOLVIMENTO.md) organiza a execução por fases. O [contexto técnico](CONTEXTO_IA.md) serve como guia de navegação.

Em caso de conflito entre documentos vigentes, peça esclarecimento a um humano conforme `AGENTS.md`.

### 0.4 Guia de leitura por tipo de tarefa
Agentes de IA **DEVEM** ler §0, §4.4 e §14 em toda tarefa. Além disso:

| Tarefa | Seções obrigatórias |
|---|---|
| Regra de jogo (combate, inventário, missão, progressão) | §8 (subsistema correspondente), §10, §11 |
| Renderização, câmera, animação, terreno | §6.3, §7, §8.20–8.23, §9 |
| Dados, banco e save | §8.5, §8.19, §9.4 |
| UI e textos | §8.25 |
| Assets novos | §9 (arte gerada: §9.5 + `docs/prompts/`) |
| Reestruturação ou pacote novo | §3, §4, §14.4 (ADR obrigatório) |
| Implementar uma decisão do dono (`V-n`) | §18.1.1 e §18.4 (pendências `PI-n` e perguntas abertas `Q-n`) |

---

## 1. Escopo e premissas

### 1.1 Escopo
Especificar a arquitetura da v1 descrita em `GDD_ESQUELETO.md`: RPG de ação offline, câmera de cima, 8 missões, 5 classes, 7 zonas (6 + arena), SQLite para conteúdo e save, 60 FPS no PC mais fraco da equipe. O documento também define o processo pelo qual humanos e agentes de IA alteram o código.

### 1.2 Premissas
| ID | Premissa | Origem | Consequência técnica |
|---|---|---|---|
| A-1 | Jogo single-player e offline | GDD Bloco 0 | Sem rede, sem servidor, sem anti-trapaça. |
| A-2 | Plataforma PC (Windows x64 e Linux x64), teclado e mouse; controle opcional depois | GDD Bloco 0 | Camada de ações de input desde o início (§8.3). |
| A-3 | Movimento do jogador = corrida, esquiva/dash (`LeftControl`) e salto em arco direcional estilo *Diablo* (`Space`), igual para todas as classes (revisado por D32) | P19, D32 | Colisão de gameplay mantida em **2,5D**: plano XZ + altura do terreno (§8.7), respeitando Selos de Raiz, bloqueadores e água funda; o salto aplica um arco parabólico vertical visual com sombra ancorada no solo (`JumpHeightMeters`). |
| A-4 | Estilo **HD-2D**: personagens, NPCs, inimigos, chefes, fauna e itens/coletáveis no mundo são **spritesheets 2D** (`.png` + `.json`) em billboards iluminados; apenas objetos de cenário selecionados (árvores, rochas, estruturas) são modelos 3D estáticos; os VFX usam spritesheets, partículas e malhas 3D estáticas leves (D56) | D2, D56 | Reaproveita e evolui o pipeline de billboards (`BillboardBatch`) + `SpriteSheet` (§8.22). Sem skinning 3D na v1; modelos 3D ficam restritos a objetos estáticos (`.obj` via `ObjModelLoader`). |
| A-5 | Zonas são montadas no Tiled, um mapa por região, compostos por um arquivo `.world` | D3 | Mapas `.tmj` + `.world` são a fonte de verdade espacial (§8.20). |
| A-6 | **Mundo contínuo**: as 7 zonas são regiões de um único espaço, sem telas de carga entre elas; Selos de Raiz são barreiras físicas | D13 | Mundo carregado na `LoadingScene` com frustum culling e simulação limitada a um raio de atividade (`ActivitySet`, §8.20). Streaming assíncrono por células fica fora da v1 e só entra se a medição real exigir (D15). |
| A-7 | A simulação de jogo roda em uma única thread | Restrição do MonoGame/OpenGL (contexto GL preso à thread principal) | Paralelismo só no carregamento de dados de CPU (§6.4). |
| A-8 | O perfil de save só passa a existir no banco no **primeiro save**, na Fogueira de Pedra da M1, quando a classe já foi escolhida no Totem | `GDD_ROTEIRO_MISSOES.md` M1 passos 1–3; `save_profiles.class_id NOT NULL` | Antes disso a sessão vive só em memória. Sair antes de acender a fogueira descarta o progresso (§8.19). |

---

## 2. Diagnóstico histórico do protótipo

Esta seção registra a base analisada em 24/11/2026 e as razões para a migração. Consulte §4 e §5 para a arquitetura vigente.

### 2.1 Métricas do protótipo (medidas em 24/11/2026)
| Métrica | Valor |
|---|---|
| Projetos / solução | 1 `.csproj`, sem `.sln` |
| Arquivos C# / linhas | 30 / ~12.500 |
| Arquivos acima de 600 linhas | `World3D` 2.049 · `TextureFactory` 1.535 · `GameMenu` 1.312 · `NinjaGame` 822 · `Hud` 743 |
| Maior método | `NinjaGame.Update`, ~314 linhas |
| Acoplamento eferente C<sub>e</sub> (tipos do projeto referenciados) | `NinjaGame` 19 · `Hud` 16 · `GameMenu` 10 · `VioletThunder` 10 · `KunaiThrow` 9 |
| Estado estático mutável | `NinjaGame.ScreenWidth/ScreenHeight/UiScale/UiWidth/UiHeight/UiTransform`, lidos por 6 arquivos |
| Pontos de leitura direta de teclado/mouse | 4 arquivos (`NinjaGame`, `Camera3D`, `Sky3D`, `GameMenu`) |
| Campos inicializados com `null!` | 19 em `NinjaGame` |
| Literais de texto PT-BR em `.cs` | 52 |
| Testes automatizados / CI / analisadores extras | 0 / não / não |
| Build | 0 erros, 0 avisos (regras padrão do SDK) |

### 2.2 Ativos técnicos a preservar
| Ativo | Localização | Classificação |
|---|---|---|
| `EventBus` tipado com eventos `readonly record struct` (Observer) | `Events/EventBus.cs` | Reaproveitar, com a semântica corrigida em §8.2 |
| `GameAudioRouter` (Mediator evento → som) | `Audio/GameAudioRouter.cs` | Reaproveitar |
| `LoopMixer` (ambiente em camadas com crossfade) | `Audio/LoopMixer.cs` | Reaproveitar |
| Lote de billboards HD-2D | `Renderer3D.cs` | Reaproveitar para personagens, NPCs, inimigos, chefes, fauna, itens no chão, partículas e VFX (D2) |
| Parser e empacotador de spritesheets | `SpriteSheet.cs`, `tools/pack_spritesheet.py` | Reaproveitar e evoluir com direções, âncora e eventos de impacto (§8.22) |
| Agrupamento de geometria estática por material | `World3D.StructureBuilder` | Reaproveitar a técnica |
| Regras de declive com fonte única e histerese | `World3D.WalkableSlopeCos/RegainSlopeCos` | Reaproveitar (vira `SlopeRules`) |
| Culling por frustum + distância máxima por modelo | `World3D` | Reaproveitar |
| Esmaecimento de copas com `ReferenceAlpha` coerente | `World3D.DrawFadedTrees` | **Aposentado (V16, 29/11/2026):** removido em 27/11 junto com a redução das árvores (D33); as copas não cobrem mais o jogador (§8.23) |
| Classificação de material de superfície | `World3D.SurfaceAt` | Reaproveitar o conceito (vira derivado do mapa de materiais, I-14) |
| Compilador GLSL → MGFX sem MGCB/Wine | `tools/build_shaders.py` | Reaproveitar e documentar (RISK-3) |
| Cultura de medição (`NINJA_SHOT`, `terrain_probe.py`) | `NinjaGame`, `tools/` | Reaproveitar como `Debug/ScreenshotCapture` |

### 2.3 Defeitos estruturais e causa raiz
| # | Defeito | Princípio violado | Efeito sobre a v1 |
|---|---|---|---|
| E1 | Classes-Deus (`World3D`, `NinjaGame`, `GameMenu`, `Hud`) | Responsabilidade única; coesão | Conflitos de merge e edições sobrepostas entre 2 devs e agentes de IA. |
| E2 | Regra, input, efeito visual e desenho na mesma classe (cada habilidade) | Separação de responsabilidades (modelo × apresentação) | O GDD pede ~25 habilidades. O modelo atual escala linearmente em código: ~25 × 450 linhas. |
| E3 | Acoplamento em estrela (C<sub>e</sub> alto em HUD, menu e jogo) | Inversão de dependência | Cada habilidade nova obriga a mexer em 4 a 5 arquivos. |
| E4 | Estado global estático mutável | Dependências explícitas | Dependências ocultas; código impossível de testar isoladamente. |
| E5 | Input lido em vários lugares, com teclas fixas no código | Ponto único de entrada | Remapeamento e suporte a controle caros. |
| E6 | Conteúdo dentro do código (stats, textos, caminhos de arquivo) | Separação dados/código | Incompatível com o schema SQLite e com a validação pelo dicionário. |
| E7 | Passo de tempo variável | Determinismo da simulação | Hit-stop, física e IA dependem do FPS. |
| E8 | Campos públicos mutáveis em entidades | Encapsulamento | Qualquer arquivo muda qualquer estado; defeitos sem dono. |
| E9 | Nada impõe as regras (sem testes, análise ou CI) | Verificação automática | Regras só existem enquanto alguém lembra delas; agentes de IA divergem. |

**Conclusão.** O protótipo tem uma base técnica sólida e validada (renderização HD-2D, billboards, spritesheets, terreno/declives, culling, fade de copas, áudio reativo e eventos), mas faltam camadas e contratos. A estratégia adotada é **refatoração direta e completa da base** (**D17**, §15): não se mantém um jogo ninja paralelo em `Legacy/`. Toda a base reaproveitável da §2.2 é refatorada diretamente para os projetos `Core`, `Infrastructure` e `Client` do `AmazoniaSombria`, removendo de imediato o conteúdo estritamente temático ninja (habilidades, estruturas feudais, spritesheets de personagens antigos, pinheiros e SFX orientais) e reorganizando `Content/` com apenas áudios, ambientes/natureza, fonte e shaders em pastas identificáveis.

### 2.4 Inconsistências encontradas na documentação
| Inconsistência | Fontes | Tratamento |
|---|---|---|
| Arquivo de save: `save_slot_N.db` × `saves/save_profiles.db` | `GDD_ESQUELETO` Bloco 7 × `DATABASE_DESIGN`, `database_schema.sql` | **Resolvido (D4):** arquivo único; `GDD_ESQUELETO` corrigido |
| "Não adicione PNG" × catálogo com texturas PNG | `CONTEXTO_IA` §3.4 × `GDD_ASSETS.json` | **Resolvido (D9, AC-10):** `CONTEXTO_IA.md` reescrito para o AmazoniaSombria |
| Três numerações de fases | `AMBIENTE_CHECKLIST`, `PLANO_DESENVOLVIMENTO`, `GDD_ESQUELETO` | **Resolvido (D9, AC-10):** `AMBIENTE_CHECKLIST.md` e `CAMERA_AND_MOUSE.md` estão em `docs/archive/`; `PLANO_DESENVOLVIMENTO.md` é o roteiro único |
| Personagens, itens e objetos 3D no catálogo | `GDD_ASSETS.json` × D2 (revisada em 25/11/2026) | **Resolvido (AC-1):** catálogo v1.3 padroniza spritesheets `.png + .json` em `Content/Sprites/` para personagens, inimigos, chefes, fauna e itens/pistas; apenas objetos de cenário selecionados (natureza e estruturas) são 3D (`.obj`) |
| `campfires.world_x/y/z` no banco × posições autoradas no Tiled | `database_schema.sql` × D3 | **Resolvido (D15):** o mapa Tiled é a fonte espacial única em runtime; colunas `world_x/y/z` em `campfires` são opcionais (`NULL`), sem sincronização Tiled → SQLite |
| A palavra proibida "Dragão" aparece no nome oficial "Extrato de Sangue-de-Dragão" | `GDD_DICIONARIO` §1 × §7 | **Resolvido (D6):** bloco `forbidden-words` com modos de correspondência e exceções no `GDD_DICIONARIO.md` §1 |
| Fórmulas de atributos → status derivados, regeneração de Seiva e crítico não definidas | `GDD_ESQUELETO` Bloco 3/4 × `database_schema.sql` | **Resolvido (D11):** fórmulas no `GDD_ESQUELETO` Bloco 4; coeficientes em `balance_constants` e `classes.power_weight_*` |
| Semântica da perda de durabilidade (fração do máximo ou do atual?) e efeito da durabilidade zero | `difficulty_presets.death_durability_loss` | **Resolvido (D12):** fração do máximo, arredondada para cima; item com durabilidade 0 não concede bônus |

---

## 3. Requisitos não funcionais quantificados

| ID | Requisito | Métrica e critério | Verificação |
|---|---|---|---|
| NFR-1 | Desempenho | p99 do tempo de frame ≤ 16,7 ms (60 FPS) em todas as zonas, no PC de referência (D10, §18.2) | `DebugOverlay` com histograma de 600 frames |
| NFR-2 | Orçamento da simulação | p99 de `FixedUpdate` ≤ 4 ms com 40 atores ativos | Cronômetro por subsistema no overlay |
| NFR-3 | Coleta de lixo | Sem alocações desnecessárias de buffers, texturas ou coleções grandes nos loops quentes (`FixedUpdate`/`Draw`); sem engasgos perceptíveis de GC | `DebugOverlay` + profiling quando necessário |
| NFR-4 | Tempo de boot | Até o menu principal ≤ 5 s em SSD | Medição do início do processo ao menu (não há cena de boot; o `GameHost` monta tudo no `Initialize`/`LoadContent`) |
| NFR-5 | Carga do mundo | Carga inicial (novo jogo ou continuar) ≤ 8 s em SSD; travessia entre regiões sem telas de carga | Cronômetro em `LoadingScene` |
| NFR-6 | Save | Transação completa na Fogueira ≤ 50 ms | Teste de integração |
| NFR-7 | Integridade de dados | Zero violações em `PRAGMA foreign_key_check` e `PRAGMA integrity_check` | Testes + CI |
| NFR-8 | Durabilidade do save | Save e penalidade de morte executam em transação SQLite única (tudo ou nada) | Teste de integração com rollback em exceção |
| NFR-9 | Previsibilidade | Combate e geração de vegetação aceitam semente explícita para testes reprodutíveis | Testes unitários no `Core.Tests` |
| NFR-10 | Portabilidade | Build e testes verdes em `ubuntu-latest` e `windows-latest` | CI |
| NFR-11 | Manutenibilidade | Arquivos e métodos enxutos (meta ~400–600 linhas); regras críticas R-1..R-19 cobertas por testes unitários | Revisão de código + `xUnit` |
| NFR-12 | Memória | Working set ≤ 1,5 GB; VRAM ≤ 1 GB (verificar nos spikes S1/S2) | `DebugOverlay` + monitor do SO |

---

## 4. Arquitetura lógica

### 4.1 Estilo arquitetural
Arquitetura em camadas com **inversão de dependência**: o núcleo de domínio (`Core`) declara as abstrações de que precisa (dados, terreno, consultas espaciais, textos), e as camadas externas as implementam. Dentro do `Core`, o modelo de entidades é **composição de componentes** (não ECS, §8.6). A comunicação entre subsistemas desacoplados é feita por **eventos de domínio síncronos** (§8.2).

### 4.2 Grafo de dependências entre projetos
```mermaid
flowchart TD
    Client["AmazoniaSombria.Client<br/>exe MonoGame: render, áudio, input, UI, cenas"]
    Infra["AmazoniaSombria.Infrastructure<br/>SQLite, arquivos, JSON"]
    Core["AmazoniaSombria.Core<br/>domínio: regras, estado, eventos"]
    Client --> Infra
    Client --> Core
    Infra --> Core
    CT["Core.Tests"] --> Core
    IT["Infrastructure.Tests"] --> Infra
    XT["Content.Tests<br/>dados, dicionário, assets, mapas"] --> Infra
    XT --> Client
    LT["Client.Tests<br/>input, cenas, assets, áudio"] --> Client
    DB["tools/DataBuilder"] --> Infra
```

### 4.3 Regras formais de dependência
Seja `deps(X)` o conjunto de namespaces dos quais o assembly X depende.

| ID | Invariante |
|---|---|
| I-1 | `deps(Core) ∩ {Infrastructure, Client, Microsoft.Xna.Framework.Graphics, .Input, .Audio, .Media, .Content, Microsoft.Data.Sqlite, System.IO (arquivos)} = ∅`. Do MonoGame, o `Core` **PODE** usar apenas tipos matemáticos: `Vector2/3/4`, `Quaternion`, `Matrix`, `BoundingBox`, `BoundingSphere`, `Ray`, `Plane`, `MathHelper`. |
| I-2 | `deps(Infrastructure) ∩ {Client, Microsoft.Xna.Framework.Graphics, .Input, .Audio} = ∅` |
| I-3 | Apenas o namespace `AmazoniaSombria.Client.Input` depende de `Keyboard`, `Mouse` e `GamePad`. |
| I-4 | Nenhum tipo dos três projetos declara campo `static` mutável para compartilhar estado de sessão/tela. |
| I-5 | Apenas `AmazoniaSombria.Client.Bootstrap.GameHost` (raiz de composição) instancia serviços de longa duração do processo (log, configurações, input, textos, `GameDataSet`, catálogo, repositório de save, áudio, tema e fonte da UI). Serviços de uma sessão de jogo nascem na `GameplayScene`/`RpgSessionController` e morrem com ela. Não existe `CompositionRoot` separado. |

I-1 e I-2 são impostas diretamente pelo compilador (referências entre `.csproj`). I-3 a I-5 são verificadas em revisão de código.

### 4.4 Mapa de responsabilidades (dono único)
Cada linha define o **único** módulo autorizado a implementar o assunto, com o nome real do arquivo (29/11/2026, depois das rodadas 2, 3 e 4). Implementar o assunto em outro módulo é defeito, mesmo que funcione.

| Assunto | Dono | Proibido em outro lugar |
|---|---|---|
| Serviços de longa duração do processo (raiz de composição) | `Client/Bootstrap/GameHost` | Outro tipo criar log, banco, save, áudio, input ou catálogo globais (I-5) |
| Última missão da campanha (dispara o epílogo) | `Core/Definitions/CampaignStart.FinalMission` | Id de missão no código |
| Contagem e disparo do epílogo | `RpgSessionController.TickEpilogueDue`, lida pela `GameplayScene` | Outra cena decidir quando o epílogo abre |
| Tempo e cartões do epílogo | `Client/Scenes/Epilogue/EpilogueTimeline` | Tempos de cartão dentro da cena ou do fundo |
| Tempo simulado, escala de tempo, hit-stop | `Core/Time/GameClock` (único acumulador da simulação, §6.1) | Timers próprios de pausa, `Thread.Sleep`, ligar o `IsFixedTimeStep` do MonoGame |
| Toques de entrada entre passos fixos | `Client/Input/FixedStepInputBuffer` | Cena guardar "pressionado" por conta própria |
| Ritmo de quadros com o VSync desligado (limite de 240 FPS) | `Client/Platform/FrameLimiter` | `Thread.Sleep` ou espera ativa em cena, renderizador ou laço do `GameHost` |
| Tempo simulado exibido no quadro e Δ de apresentação (limitado a 0,1 s) | `Client/Presentation/PresentationClock` | View ou VFX de ambiente derivando o próprio Δ do `GameTime` |
| Estado de bookkeeping da sessão (slot, perfil, dificuldade, tempo jogado e simulado, zona, fogueira ativa, ponto de renascer, fogueiras descobertas, Rito das Cinzas, mortes, contagem da morte; V112) | `Core/Session/GameSession` (o `RpgSessionController` o encaminha) | Outro tipo guardar por conta própria zona, fogueira, ponto de renascer, tempo jogado ou número de mortes |
| Ordem do passo fixo e do passo da sessão (I-7, V112) | `Core/Session/GameSimulation` (`FixedStepPhase`, `SessionStepPhase`, `StepPipeline<T>`) | Cena ou controlador chamar as etapas fora do pipeline, pular, repetir ou reordenar uma etapa |
| Orquestração da sessão: sistemas do mundo, combate, inimigos e interações (provisório até o restante da PI-1) | `Client/Scenes/Gameplay/RpgSessionController` (implementa as etapas `SessionStepPhase`) + `GameplayScene` (implementa as etapas `FixedStepPhase`, em `GameplayScene.Simulation`) | Outro lugar montar os sistemas do `Core` da sessão |
| Publicação e assinatura de eventos | `Core/Events/EventBus` | Callbacks diretos entre subsistemas |
| Limiares de declive caminhável | `Core/Movement/SlopeRules` | Recalcular o ângulo do declive |
| Movimento e resolução de colisão de atores (inclusive empurrão) | `Core/Movement/KinematicController` | Atores somando velocidade à posição por conta própria |
| Separação ator × ator | `Core/Movement/ActorSeparation` | Empurrar atores para fora uns dos outros em outro lugar |
| Altura, normal e material do terreno | implementação de `ITerrainQuery` em `Client/World/TerrainField` | Funções de altura duplicadas |
| Estado mutável do solo (umidade, lama, pisoteio, cicatriz) | `Core/World/SurfaceState` | Qualquer sistema guardar por conta própria o que aconteceu num ponto do chão |
| Estação corrente, pulso de cheia e nível d'água | `Core/World/SeasonCycle` | Sistemas assumirem nível d'água constante ou derivarem estação por conta própria |
| Estágio de vida da flora (dano e rebrota) | `Core/World/FloraRegistry` | Prop guardar a própria vida ou cronômetro de rebrota |
| Índice de bloqueadores estáticos e vizinhança | `Core/Spatial/SpatialHashGrid` (`ISpatialQuery`) | Outro índice de bloqueadores; varrer caixas fora de `Core/Spatial` |
| Segmento contra bloqueadores estáticos (linha de visada, oclusão de som) | `Core/Spatial/GridRaycaster` | Testar segmento × caixa fora de `Core/Spatial` |
| Caminhos | `Core/Navigation/NavigationService` (`NavGrid` global, A*) + `PathFollower` por agente | Caminhos ad hoc dentro de IA |
| Percepção (visão, furtividade, medidor de suspeita) | `Core/Perception/PerceptionSystem` (`VisionCone`, `AwarenessMeter`) | Teste de visão dentro de cérebros de IA |
| Custo de Seiva, recarga, ciclo de vida das habilidades | `Core/Abilities/AbilityCaster` | Habilidade checar a própria recarga |
| Leitura tipada de `skills.effect_json` | `Core/Abilities/SkillEffectCatalog` (+ `EffectJsonReader`) | Parse de `effect_json` no laço de jogo ou na UI (a UI lê `AbilityCaster.Catalog` por `SkillEffectViews`) |
| Leitura tipada de `items.effect_json` (atalhos rápidos, ferramentas, luz, relíquias) | `Core/Definitions/ItemEffects` (`ItemEffectCatalog`) | Parse dessas chaves em sessão, HUD ou VFX (as chaves de arma — `vfx_profile` de ataque, `hit_weight`, `sfx`, projéteis — são de `WeaponCombatProfile` e `WeaponSoundBook`) |
| Leitura tipada de `enemies.behavior_json` | `Core/AI/EnemyBehaviorCatalog` (+ `BehaviorJsonReader`; perfis `EnemyBehaviorProfile` e `BossEncounterProfile`) | Parse de `behavior_json` na sessão, na view ou no spawn |
| Habilidades de NPC (V51, V70): catálogo de arquétipos e execução por inimigo | `Core/Abilities/Npc/NpcAbilityCatalog` (parse de `behavior_json.abilities`, arquétipos em `NpcAbilityRegistry`: `KnockbackImmunityAbility`, `VoiceLureAbility`) + `NpcAbilityDirector` (relógios por inimigo, situação de cada passo e multiplicador do golpe de emboscada, `SpendStrikeMultiplier`) | Imunidade, isca, emboscada ou outra habilidade de inimigo escrita como regra própria, com ID ou número no código |
| Efeitos de status (duração, acúmulo, lentidão mais forte) | `Core/Actors/Actor` (`StatusEffectsComponent`) | Sistema guardar status próprio do ator |
| Cálculo de dano | `Core/Combat/CombatResolver` | Alterar `Health` sem passar por `DamageRequest` |
| Perfil de ataque da arma | `Core/Combat/PlayerProjectile` (`WeaponCombatProfile`) | ID de arma no código |
| IA de inimigos e fases de chefe | `Core/AI/EnemyStateMachine` (+ `BossPhaseMachine`), dados em `Core/AI/BossEncounterProfile` (lido pelo `EnemyBehaviorCatalog`) | Regra de chefe com ID no código |
| Portão de vida dos chefes (V62: nenhum golpe passa do limiar da próxima fase) | `Core/AI/BossPhaseMachine.GateHealth` (põe o piso em `HealthComponent.DamageFloor`), respeitado só pelo `CombatResolver` (etapa 7, §8.12) | Sessão, IA ou view limitando a vida de um chefe por conta própria |
| Progresso de missão e objetivos | `Core/Missions/MissionRunner` + `ObjectiveHandlers` | UI ou inimigo marcando objetivo como concluído |
| Período local de missão (hora imposta à visão e às regras do encontro; o relógio do mundo nunca para, V103) | `Core/Missions/MissionClock` + `Core/World/TimeOfDay.Apply` | Cena forçar período de missão por conta própria; qualquer código parar ou mover a hora do mundo |
| Fala de orientação do objetivo corrente (lembrete e fala ao começar o passo) | `Core/Missions/ObjectiveGuidance` (de `world_behavior_json`, lido pelo `MissionRunner`) | Convenção de nome de diálogo (`dlg_remind_*`) ou escolha de fala no cliente |
| Selos de Raiz abertos e fechados | `Core/Missions/RootSealSet` | Outro registro de zonas desbloqueadas |
| Conteúdo de mundo dos objetivos e gatilhos de missão | `RpgSessionController.Missions` (cliente, até PI-1) | Cena ou HUD criar ondas, escolta ou chefe de missão |
| Região corrente do jogador | `Core/World/RegionMap` | Testes de posição para descobrir a zona espalhados pelo código |
| Atmosfera local: névoa, luz e leitos de ambiente por área (§8.20.11, D28) | `Client/World/AtmosphereField` | Cena, renderizador ou mixer mudando névoa, luz ou leito por região |
| Coletáveis e Rastros de Medo do mapa (§8.20.12, D28) | `Core/World/CollectibleSet` | Cena ou HUD decidindo se um item do mapa aparece ou já foi pego |
| Quais atores simulam (raio de atividade) | `Core/World/ActivitySet` | Sistemas decidindo por conta própria se um ator "está longe" |
| Spawns e reposição de inimigos (dia × *Breu*, portão de missão `from_mission_id`, V78) | `Core/World/SpawnDirector` | Spawner próprio fora dele |
| *Rito das Cinzas* (destinos, regras e recarga, §8.20.13, V17) | `Core/World/AshRiteService` | Cena ou mapa decidindo destino ou recarga |
| Construção visual do mundo | `Client/World/WorldBuilder` (composição) com `TerrainMeshBuilder`, `WaterMeshBuilder` e `SceneryPlacement` (R7-12) | Renderizadores carregando recursos de mundo por conta própria |
| Como cada modelo de cenário se move, solta folhas ou faz sombra | `Client/World/SceneryClassifier` | Decidir por caminho de arquivo |
| Tamanho dos bloqueadores de tronco e rocha | `Client/World/SceneryCollisionProfile` (de `balance_constants`, V41) | Literal de tamanho no `WorldBuilder` |
| Vento | `Client/World/WindField` | Senoides de vento próprias em vegetação, folhas ou vaga-lumes |
| Leitura do banco de conteúdo | `Infrastructure/Sqlite/SqliteGameDataSource` | SQL fora de `Infrastructure/Sqlite` |
| Quando salvar e o que vai no save (D38) | `Core/Session/SaveService` | Cena, controlador ou HUD chamando `ISaveRepository` direto ou repetindo a lógica de salvar |
| Escrita do save, quarentena e esquema | `Infrastructure/Sqlite/SqliteSaveRepository` + `SaveSchemaMigrations` (esquema = Parte 2 de `docs/database_schema.sql`, embutida) | Escrever em banco fora do repositório; cópia do esquema em C# |
| Metadados de cada ação (rótulo, categoria, Manual) | `Client/Input/GameActionCatalog` | Lista de ações própria em Configurações ou no Manual |
| Mapa tecla → ação, teclas fixas e reservadas | `Client/Input/InputBindings` | Ler teclado fora de `Client/Input` (I-3) |
| Resolução e escala da UI | `Client/Platform/DisplayService` | Campos estáticos de tela |
| Ordem de desenho e alvo de cena | `Client/Rendering/RenderPipeline` (+ `SceneRenderTarget`) | Um renderizador chamar `Draw` de outro ou trocar o alvo de render por conta própria |
| Luz, névoa e sombra do quadro | `Client/Rendering/Lighting/LightingState` (montado do `TimeOfDay`, V38) | Renderizador calcular luz ou névoa por conta própria |
| Nome de shader → arquivo, validação e compilação no boot | `Client/Assets/ShaderLoader` (só em construtores e etapas de carga, nunca durante `Draw`) | `new Effect(File.ReadAllBytes(...))` fora dele |
| Resolução de ID de asset → arquivo | `Client/Assets/AssetCatalog` (+ `ContentFiles` para os arquivos fixos sem ID) | `Path.Combine(..., "Content", ...)` fora de `Assets/` (restos: PI-11) |
| Música: faixa pedida pela cena, *crossfade* e streaming OGG (V84) | `Client/Audio/MusicDirector` (+ `OggMusicVoice`; cues de combate/chefe dirigidos por evento) | Tocar música fora dele; música regional; `MediaPlayer`/`Song` |
| Evento → som | `Client/Audio/GameAudioRouter` | Tocar som dentro de regra de jogo |
| Som de cada arma | `Client/Audio/WeaponSoundBook` (de `items.effect_json`, V42) | ID de arma ou *cue* de arma no código |
| Distância, direção, oclusão e Doppler de um som | `Client/Audio/SoundPropagation` | Atenuação ou `pan` calculados dentro de cena, HUD ou renderizador |
| Ambiente posicional (emissores no mundo) | `Client/Audio/AmbientSoundField` | Cena criando `LoopVoice` por conta própria |
| Evento → hit-stop, tremor de câmera, flash, números e VFX (V37) | `Client/Presentation/Feedback/FeedbackDirector` (inclusive a ondulação da isca de voz, `VoiceLureVfx`, V70) | Criar partícula ou mexer na câmera dentro de regra de jogo ou cena |
| Duração do hit-stop por peso de arma e tipo de golpe (V67) | `Client/Presentation/Feedback/HitStopTuning` (de `balance_constants`, lido uma vez) | Multiplicador de hit-stop literal em C# |
| Regra de entrada do diálogo (carência ao abrir, Esc imediato, V63) | `Client/Scenes/Gameplay/DialogueInputGate` (lido só pelo `RpgHudOverlay`) | Cena ou HUD decidindo por conta própria quando uma tecla avança ou fecha o diálogo |
| Geometria das telas (desenho, *hover* e clique) | `Client/UI/Screens/ScreenLayouts` (V39) | Retângulo de tela calculado em separado para desenhar e para clicar |
| Rolagem das *Raízes do Caminho* (4 Graus visíveis, V61) | `Client/UI/Screens/SkillTreeScroll` (+ `SkillTreeScreenLayout`) | Posição de rolagem guardada pelo HUD ou calculada à parte para desenhar e para clicar |
| O que as telas mostram do efeito de uma habilidade | `Client/UI/Presenters/SkillEffectViews` (do `SkillEffectCatalog`) e `StatPresenters` | Tela lendo `effect_json` ou recalculando multiplicadores |
| Dica de tela que nomeia teclas | `Client/UI/Presenters/ControlHints` (modelo do `pt-BR.json` + ações que preenchem os `{n}`) | Tecla escrita no texto ou dica montada direto na cena |
| Formatação de número exibido | `Client/UI/Presenters/UiNumberFormat` (V27) | `ToString()` de número em texto ao jogador |
| Texto exibido ao jogador | Banco + `Content/Localization/pt-BR.json`, via `ITextProvider` | Literal PT-BR em `.cs` |

---

## 5. Estrutura física

### 5.1 Árvore de pastas
A árvore abaixo é a **real** depois da rodada 4 da auditoria (29/11/2026, rodadas 1 a 4, V01–V77). Arquivos agrupados por `·`; um nome de tipo entre parênteses mostra onde mora um tipo que não tem arquivo próprio. Módulos previstos que ainda não existem estão na §18.4.

```
/
├─ AmazoniaSombria.sln
├─ global.json                       # SDK 10.0.x, rollForward=latestPatch
├─ Directory.Build.props             # §11.1
├─ Directory.Packages.props          # versões centralizadas (CPM)
├─ .editorconfig · .gitattributes · .gitignore
├─ .github/workflows/ci.yml          # §11.5
├─ AGENTS.md · README.md · CREDITS.md
├─ docs/
│  ├─ GDD_*.md · database_schema.sql · GDD_ASSETS.json · DATABASE_DESIGN.md
│  ├─ ESPECIFICACAO_TECNICA.md · CONTEXTO_IA.md · PLANO_DESENVOLVIMENTO.md
│  ├─ adr/                           # opcional: apenas decisões estruturais grandes (0001: paper doll do protagonista)
│  └─ prompts/                       # prompts de arte (D18)
├─ data/
│  └─ seed/NNN_<tabela>.sql          # conteúdo versionado em texto (schema único em docs/database_schema.sql)
├─ content-src/                      # fontes de autoria (não vão para o build)
│  ├─ tiled/amazonia.tiled-project   # tipos customizados do Tiled (§8.20.6), gerado por tools/build_tiled_project.py
│  ├─ tiled/tilesets/*.tsj
│  ├─ tiled/height_preview/          # GERADO por tools/build_heightmap.py (versionado)
│  └─ art/                           # arte crua (D23) e fontes Blender
├─ Content/                          # somente artefatos de runtime (pastas identificáveis — D17)
│  ├─ Data/game_data.db              # GERADO por tools/DataBuilder, versionado para o jogo abrir direto após o clone
│  ├─ Localization/pt-BR.json
│  ├─ World/amazonia.world · Regions/<zone_id>.tmj (7) · terrain_height.r16 · terrain_height.json (os dois últimos GERADOS e versionados)
│  ├─ Sprites/Characters|Enemies|Items/*.png + *.json
│  │  └─ Characters/Protagonist/     # paper doll 3D em camadas (D31, ADR 0001)
│  ├─ Nature/Trees|Foliage|Rocks|Textures/   # objetos 3D de ambiente (D2/D17)
│  ├─ Structures/*.obj + *.mtl + *.png       # estruturas 3D amazônicas (D2; variantes _01, _02…)
│  ├─ Textures/                      # solo (tex_ground_*)
│  ├─ Vfx/*.png|*.json · Vfx/Meshes/*.obj    # atlas de partículas e de elementos; malhas leves dos efeitos (D56)
│  ├─ Audio/Ambience/*.wav · Sfx/Movement|Combat|Ui|Ritual/*.wav · CREDITS.md   # música: planejada (V44, §8.24)
│  ├─ Rendering/camera.json          # câmera e billboard (§8.23)
│  ├─ Rendering/atmospheres.json     # presets de atmosfera (§8.20.11, D28)
│  ├─ Rendering/fireflies.json       # vaga-lumes (D46, V22)
│  ├─ Fonts/font_ui.{png,json} · Shaders/*.mgfx (12, catálogo `shader`)
│  └─ UI/Hud · Icons · Portraits · Textures · Title · Prologue · Cursors · ui_amazon_atlas.{png,json}
├─ src/
│  ├─ AmazoniaSombria.Core/
│  │  ├─ Abstractions/   Interfaces.cs (IGameDataSource, ISaveRepository, ITerrainQuery, ITextProvider, ILog)
│  │  ├─ Time/           GameClock (+ FrameTime)
│  │  ├─ Events/         EventBus, GameplayEvents (todos os eventos de domínio + SurfaceMaterial)
│  │  ├─ Definitions/    GameDefinitions (*Definition, GameDataSet), BalanceKeys, ContentValidationException, ItemEffects (+ ItemEffectCatalog)
│  │  ├─ Actors/         Actor (+ ActorId, ActorRegistry, componentes, StatusEffectKind), DerivedStats
│  │  ├─ Movement/       KinematicController (+ KinematicTuning), SlopeRules, WaterWadingRules, ActorSeparation
│  │  ├─ Spatial/        SpatialHashGrid (+ ISpatialQuery), GridRaycaster
│  │  ├─ Navigation/     NavigationSystem (NavGrid, AStarPathfinder, PathSmoother, NavReachability), NavigationService, PathFollower, GroundRoutePlanner
│  │  ├─ Perception/     PerceptionSystem (VisionCone, AwarenessMeter, IOcclusionQuery)
│  │  ├─ Abilities/      AbilityCaster, AbilityRegistry, AbilityContracts, AbilityParameters, AbilityTuning, AbilityTargeting, AbilityCastContext,
│  │  │                  EffectJsonReader, SkillEffectCatalog, PassiveModifiers, GroundZones, Behaviors/ (8 arquétipos + PhasedAbilityInstance),
│  │  │                  Npc/ (NpcAbilityCatalog, NpcAbilityRegistry, NpcAbilityDirector, NpcAbilityContracts, KnockbackImmunityAbility, VoiceLureAbility)
│  │  ├─ Combat/         CombatResolver (+ DamageRequest, DamageResult), PlayerProjectile (+ WeaponCombatProfile)
│  │  ├─ AI/             EnemyStateMachine (+ EnemyAiTuning, BossPhaseMachine, BossPhaseDefinition, EnemyAttackGeometry), BossEncounterProfile,
│  │  │                  EnemyBehaviorCatalog (+ EnemyBehaviorProfile), BehaviorJsonReader
│  │  ├─ Inventory/      InventorySystem (Bag, ItemStack, Equipment, EquipmentRules, ToolBelt, DurabilityRules, ConsumableService), ConsumableCooldown
│  │  ├─ Progression/    ProgressionSystem (LevelingService, SkillTreeService, RespecService, VillageGiftService)
│  │  ├─ Economy/        ShopService (+ Wallet, ShopState)
│  │  ├─ Missions/       MissionRunner, ObjectiveHandlers (IObjectiveHandler + registro), ObjectiveGoals, ObjectiveGuidance, ObjectiveStateProbe, MissionClock,
│  │  │                  MissionWorldBindings, RootSealSet
│  │  ├─ Dialogue/       DialogueRunner
│  │  ├─ World/          WorldLayout, RegionMap, ActivitySet, TimeOfDay, SpawnDirector, CollectibleSet, AshRiteService, SurfaceState (+ perfis),
│  │  │                  SeasonCycle, FloraRegistry, FootMudTracker, WaterSurfaceGrid, RiverFlowGrid, Heightfield, GroundMaterialGrid, AtmosphereState
│  │  └─ Session/        GameSession (estado da sessão, V112), GameSimulation (ordem do passo fixo e do passo da sessão, I-7, V112),
│  │                     SaveService (único ponto de save, D38), SessionSnapshot, SaveStorageException
│  ├─ AmazoniaSombria.Infrastructure/
│  │  ├─ Sqlite/         SqliteGameDataSource, SqliteSaveRepository, SchemaBootstrap, SaveSchemaMigrations, SqliteRow
│  │  ├─ Tiled/          TiledWorldReader (.world + .tmj → WorldLayout), PropertyBinder, BoundProperties, WorldResourceReader
│  │  ├─ Terrain/        HeightfieldReader (.r16)
│  │  ├─ Localization/   JsonTextProvider
│  │  ├─ Settings/       JsonSettingsStore (+ UserSettings)
│  │  ├─ Logging/        FileLog
│  │  └─ Paths/          AppPaths
│  └─ AmazoniaSombria.Client/
│     ├─ Program.cs · Icon.ico · Icon.bmp
│     ├─ Bootstrap/      GameHost (: Game) — raiz de composição (I-5)
│     ├─ Platform/       DisplayService, FrameLimiter
│     ├─ Input/          InputService (+ GameAction, InputBindings, InputFrame), GameActionCatalog, FixedStepInputBuffer, CursorService, KeyDisplay
│     ├─ Scenes/         SceneStack (+ IScene), MainMenu/, Profiles/ (ProfileSelectScene, ProfileDeleteConfirmation), Prologue/, Loading/,
│     │                  Settings/ (SettingsScene, ManualInputDiagram), Gameplay/
│     │  └─ Gameplay/    GameplayScene.* (cena e passo fixo), RpgSessionController.* (orquestrador da sessão e da simulação), RpgHudOverlay.* (HUD e modais),
│     │                  DialogueInputGate (regra de entrada do diálogo, V63)
│     ├─ Assets/         AssetCatalog, AssetScope, ContentFiles, TextureLoader, ObjModelLoader, ShaderLoader, BitmapFont, UiAtlas
│     ├─ World/          TerrainField (ITerrainQuery), WorldBuilder, TerrainMeshBuilder, WaterMeshBuilder, SceneryPlacement, WorldLayoutLoader, VegetationScatter, SceneryClassifier, SceneryCollisionProfile,
│     │                  SceneryData, SpriteProps, WindField, AtmosphereField, AtmospherePresets, MapFootprint
│     ├─ Rendering/      RenderPipeline (+ RenderPass, RenderContext), SceneRenderTarget, Camera/TopDownCamera, Lighting/LightingState,
│     │                  Terrain/TerrainRenderer, Vegetation/VegetationRenderer, Water/, Billboards/BillboardBatch, Decals/GroundShadowRenderer,
│     │                  PostFx/MoodVignette, Procedural/, Ui/ (AmazoniaUiTheme.*, MinimapCartographer, WorldMapImage, PortraitCache, UiProceduralFactory, ClickBurstOverlay)
│     ├─ Animation/      SpriteSheet (+ SpriteSheetLoader, SpriteAnimator, DirectionResolver)
│     ├─ Presentation/   ActorView, EnemyView, NpcView, CombatFeedback, PresentationClock,
│     │                  Feedback/ (FeedbackDirector, CombatFeel, HitStopTuning, FloatingCombatText, HitFlashTracker, ICameraFeedback),
│     │                  Vfx/ (ParticleSystem.*, AttackVfxSystem, AttackVfxPresets, SkillVfx*, ActorStatusVfx, ElementVfxPalette, VfxProfileRegistry,
│     │                       VoiceLureVfx, FirefliesVfx, FireflySwarm, FallingLeavesVfx, …)
│     ├─ Audio/          AudioService, GameAudioRouter, WeaponSoundBook, SoundCatalog, SoundCue, LoopMixer, LoopVoice, BedWeights, SoundPropagation,
│     │                  AmbientSoundField, AmbientEmitter, SoundOcclusionProbe, PcmWaveFile, MusicDirector, OggMusicVoice
│     ├─ UI/             Hud/ (HotbarModel), Presenters/ (ControlHints, KeyLabels, SkillEffectViews, StatPresenters, TotemVfxStyles, UiNumberFormat),
│     │                  Screens/ (ScreenLayouts, UiViewport, BagScreenLayout, ListScreenLayouts, SkillTreeScreenLayout, SkillTreeScroll, TotemScreenLayout,
│     │                           WorldMapScreenLayout, MapBorders),
│     │                  Widgets/ (UiTextLayout, HexColor)
│     └─ Debug/          DebugOverlay, DevMode (+ ScreenshotCapture)   (somente DEBUG)
├─ tests/
│  ├─ AmazoniaSombria.Core.Tests/
│  ├─ AmazoniaSombria.Infrastructure.Tests/   # Fixtures/save_schema_v2..v7.sql
│  ├─ AmazoniaSombria.Content.Tests/          # referencia Infrastructure e Client
│  └─ AmazoniaSombria.Client.Tests/           # código só do Client (V39)
├─ tools/
│  ├─ DataBuilder/        # console C#: database_schema.sql (Parte 1) + seeds → game_data.db
│  ├─ build_shaders.py · build_heightmap.py · build_tiled_project.py
│  ├─ render_protagonist_3d.py · pack_protagonist_layers.py · pack_*.py · make_*.py
│  ├─ plan_status.py                # fase atual do PLANO calculada das caixas marcadas (V77; checado por PlanStatusTests)
│  └─ import_model.py · install_linux_desktop_entry.sh
└─ spikes/ · personagem 3d/          # material de experimento fora do build (não citar em código)
```

### 5.2 Regras de organização
- Namespace **DEVE** ser igual ao caminho da pasta.
- Classes de serviço e lógica ficam em arquivos próprios; `record`/`struct` pequenos e relacionados do mesmo domínio (ex.: eventos ou definições) **PODEM** ser agrupados no mesmo arquivo.
- Nenhum `.cs` na raiz de projeto, exceto `Program.cs`.
- Pastas genéricas (`Utils`, `Helpers`, `Misc`, `Common` fora de `Core`) **NÃO DEVEM** ser criadas.

---

## 6. Modelo de execução

### 6.1 Laço principal com passo fixo e interpolação
O `GameHost` roda com `IsFixedTimeStep = false`: o MonoGame entrega uma atualização por quadro, ritmada pelo VSync (`SynchronizeWithVerticalRetrace`, ligado por padrão e ajustável em Configurações › Vídeo) ou, com o VSync desligado, pelo `Client/Platform/FrameLimiter` (limite de 240 FPS, abaixo). O passo fixo de MonoGame **NÃO DEVE** ser religado, porque entregaria um Δ constante, travaria o desenho em 60 FPS, contornaria o limite de "espiral da morte" do relógio e cegaria o `DebugOverlay` (R6-01). O `Core/Time/GameClock` é o **único acumulador** de passo fixo da simulação. A simulação avança em passos de duração constante Δ = 1/60 s, desacoplados da taxa de desenho (Fiedler, *Fix Your Timestep*). Seja `f` o tempo real do frame (`GameTime.ElapsedGameTime`, lido só pelo `GameHost`), `σ ≥ 0` a escala de tempo (`TimeScale`, hoje sempre 1) e `A` o acumulador:

```
f ← clamp(f_real, 0, 0.25)                 // limita a "espiral da morte"
se hit-stop ativo:                         // GameClock.HitStop
    restante ← restante − f ; retorna 0    // o tempo congelado não entra no acumulador
A ← A + f · σ
n ← 0
while A ≥ Δ and n < N_max (= 5):
    simulation.FixedStep(Δ)                // estado S_k → S_{k+1}
    A ← A − Δ ; n ← n + 1
if n = N_max and A ≥ Δ: A ← A mod Δ        // descarta o atraso residual, mantém a fase
α ← A / Δ                                  // fator de interpolação ∈ [0,1)
render(α)                                  // RenderContext.InterpolationAlpha (α congelado na pausa e nos modais)
realtimeSystems.Update(min(f, 0.1))        // UI, áudio, câmera, vento, água: tempo real limitado
```

- **I-6:** nenhum código de simulação lê `GameTime`. A simulação só recebe Δ, por meio de `FrameTime` (`RealDeltaSeconds`, `FixedDeltaSeconds`, `FixedSteps`, `InterpolationAlpha`, `SimulatedSeconds`).
- **Hit-stop** (P45): `GameClock.HitStop(d)` congela a simulação durante `d` segundos de **tempo real**. Hit-stops sobrepostos não se somam: prevalece o maior restante. Enquanto dura, nenhum passo ocorre; áudio, UI, câmera, vento e água continuam. A duração vem do `FeedbackDirector` (§8.26).
- **Entrada entre passos (`Client/Input/FixedStepInputBuffer`):** um quadro sem passo (hit-stop ou monitor acima de 60 Hz) guarda os bits de "pressionado" do `InputFrame` e os entrega ao **primeiro** passo seguinte. Depois de cada passo, `InputFrame.ConsumeOneShot()` limpa pressionado/solto, `FirstPressedKey` e a roda do mouse, então um salto ou uma esquiva apertados em qualquer quadro chegam a **exatamente um** passo. O buffer é limpo ao abrir um modal, ao pausar e ao trocar de cena.
- **Estado de interpolação no `Core`:** todo `Actor` guarda `PreviousPosition`, capturada por `BeginFixedStep()` no início de cada passo, e expõe `GetInterpolatedPosition(α)` = `lerp(anterior, atual, α)`; um salto maior que `InterpolationSnapDistanceMeters` (6 m) dentro do passo (teleporte) vai direto para a posição atual. `PlayerProjectile` tem o mesmo par. A regra de jogo nunca lê a posição interpolada: acertos, alcance e telegrafias de dano usam a posição crua do passo.
- **Interpolação no desenho (α de desenho):** a `GameplayScene` guarda `_drawAlpha` = α do relógio nos quadros que seguem o caminho da simulação e o **congela** enquanto a pausa ou um modal está aberto (o relógio continua andando, mas nenhum passo move ninguém; sem o congelamento cada ator oscilaria entre seus dois últimos passos). Esse valor vai para `RenderContext.InterpolationAlpha` em `GameplayScene.Draw`. Desenham na posição interpolada com ele: o protagonista (`GetInterpolatedVisualPosition`, que a câmera segue), inimigos, NPCs, escolta, projéteis inimigos e do jogador (com rastros e partículas), os VFX de status, as telegrafias dos ataques inimigos (`EnemyAttackGeometry`: a forma acompanha o inimigo desenhado, com raio, comprimento e direção inalterados) e as barras de vida; o `FeedbackDirector` recebe o mesmo α nos métodos `Update` e `Queue*`.
- **Relógio de apresentação (`Client/Presentation/PresentationClock`):** o tempo exibido é `SimulatedSeconds + α·Δ`. O Δ por quadro que ele entrega cresce suave com o tempo real × σ, é zero no hit-stop, soma exatamente o tempo simulado e é limitado a `MaxDeltaSeconds` = 0,1 s. Ele move animação de sprite, VFX de ambiente e vaga-lumes nos quadros sem passo, para que não andem aos saltos de 1/60 s em monitores acima de 60 Hz. Câmera, VFX e ambiente em tempo real também usam o tempo real limitado a 0,1 s, para que um quadro longo (travada, arrastar a janela) não vire um salto.
- **Segundo relógio, só de apresentação:** a simulação de água em GPU (`Client/Rendering/Water/WaterFluidSimulation`) tem seu próprio `FixedStepAccumulator` (1/60 s, no máximo 4 passos por quadro), alimentado com tempo real, porque as constantes de onda, amortecimento e espuma do shader são por passo. Ele não afeta regra de jogo e não para no hit-stop.
- **Limitador de quadros (`Client/Platform/FrameLimiter`):** com o VSync desligado o `GameHost` chama `WaitForNextFrame()` depois de apresentar cada quadro, com limite de `DefaultMaxFramesPerSecond` = 240 FPS numa grade de prazos fixos (um quadro atrasado mais de um período recomeça a grade, em vez de correr para recuperar). Ele dorme em passos de 1 ms (`SleepStep`) enquanto ainda cabem 1 ms + o atraso de despertar medido + 0,2 ms de margem antes do prazo, e espera o resto com *yield*/*spin*. A estimativa do atraso sobe na hora após um despertar tardio e cai devagar (teto de 2 ms), então um pico de preempção não transforma o limitador em espera ativa. No Windows o passo de 1 ms depende do `timeBeginPeriod(1)` que o SDL2 (MonoGame DesktopGL) liga na partida; no Linux e no macOS o sono já é de ~1 ms. Ele só ritma o laço do host: o `GameClock` continua sendo o único acumulador da simulação e nada ali é temporizador de jogo. Com o VSync ligado (`Enabled = false`) ele retorna na hora.

### 6.2 Ordem de atualização (`GameHost.Update` → `GameplayScene` → `RpgSessionController`)
A ordem é um invariante (**I-7**). Alterá-la exige registro na §18.1. A ordem está no `Core` (V112): `Core/Session/GameSimulation` declara as etapas do passo fixo (`FixedStepPhase`, tabela abaixo) e as do passo da sessão (`SessionStepPhase`) na ordem em que rodam (a ordem do `enum` **é** a ordem de execução) e um `StepPipeline<T>` que o `Client` preenche com as implementações. `GameplayScene.FixedStep` roda o pipeline do passo fixo (etapas em `GameplayScene.Simulation`) e, na etapa 5, o `RpgSessionController.Update` roda o pipeline da sessão. Quem liga as etapas não escolhe a ordem, não repete e não pula nenhuma: a única exceção é a ausência de sessão (`_rpg` nulo), que pula só as etapas 0, 5, 6 e 7 (`GameSimulation.SessionBoundFixedStepPhases`). `Core.Tests/GameSimulationTests` fixa as duas ordens; mudá-las exige registro na §18.1. O estado de bookkeeping da sessão mora em `Core/Session/GameSession`.

**Por quadro (`GameHost.Update`):** pedido de fechamento do sistema → `DisplayService.UpdateFromViewport` → `InputService.Poll` (um `InputFrame` por quadro) → (DEBUG: F3, F12, captura automática) → `GameClock.Advance` → `SceneStack.Update(FrameTime, InputFrame)` → `AudioService.Update(f)` → `MusicDirector.Update(f, SceneStack.MusicCue)` → cursor e `ClickBurstOverlay`. Depois do `Draw` (apresentação do quadro), `FrameLimiter.WaitForNextFrame` quando o VSync está desligado (§6.1).

**Por quadro, dentro de `GameplayScene.Update`:**
1. `PresentationClock.Advance` dá o Δ de apresentação (§6.1). Fora da pausa, views de NPC, brilho de itens de missão, VFX de ambiente e vaga-lumes avançam esse Δ (congelam no hit-stop).
2. **Modal aberto** (`RpgModalKind ≠ None`): cancela a mira, limpa o buffer de entrada, entrega a entrada ao `RpgHudOverlay` (animação do Totem e rolagem das Raízes com o tempo real limitado a 0,1 s) e **retorna**: a simulação não roda com modal aberto e o α de desenho fica congelado.
3. **Pausa** (`_paused`): o menu de pausa lê a entrada e **retorna**.
4. Raio do cursor contra o relevo; zoom pela roda (§8.23); atalhos (`HandleRpgShortcuts`); DEBUG: combate, teleporte e modal de depuração.
5. `_drawAlpha` ← α do relógio; `FixedSteps` vezes: `FixedStep(Δ, entrada)` (tabela abaixo); só o primeiro passo recebe os toques guardados.
6. Views de inimigos e do protagonista (Δ de apresentação) → `FeedbackDirector.Update` (Δ de apresentação, tempo real limitado e α de desenho) → pulso de água das zonas molhadas → `WorldBuilder.ApplyFloraChanges` → alimentação e relógio próprio da água (tempo real) → `WorldBuilder.RefreshGroundColoursNear` e `WorldBuilder.Update` (vento e nível d'água visual, tempo real) → `TopDownCamera.Update` (tempo real) → ouvinte, `LoopMixer` e `AmbientSoundField` (tempo real).

**Por passo fixo (`GameplayScene.FixedStep` → `GameSimulation`, `FixedStepPhase`):**

| # | Etapa (`FixedStepPhase`) | Dono |
|---|---|---|
| 0 | `BeginInterpolation`: `BeginFixedStep` de todos os atores e projéteis inimigos (posição anterior da interpolação, §6.1) | `GameplayScene` |
| 1 | Hora do dia e atmosfera do ponto do jogador | `Core/World/TimeOfDay`, `Client/World/AtmosphereField` |
| 2 | Intenção de movimento (zerada morrendo ou com a trava de ataque, §8.12); caminhada até um alvo interativo clicado | `GameplayScene` |
| 3 | Salto e esquiva (limpam a trava de ataque; publicam `ActorJumped`/`ActorDodged`); corrida | `KinematicController` |
| 4 | Passo cinemático do jogador | `Core/Movement/KinematicController.Step` |
| 5 | Passo da sessão (subtabela) | `RpgSessionController.Update` |
| 6 | Relógio de missão: período local pendente (§8.17, V103) | `Core/Missions/MissionClock` |
| 7 | Teleporte pendente (fogueira, Rito das Cinzas, renascer) | `GameplayScene` |
| 8 | Pouso, entrada na água, pegadas e lama nos pés | `GameplayScene`, `FootMudTracker` |
| 9 | Camada viva do solo | `Core/World/SurfaceState.Update` |
| 10 | Rebrota da flora | `Core/World/FloraRegistry.Update` |
| 11 | Estação e nível d'água | `Core/World/SeasonCycle.Update` |
| 12 | Chuva sobre o solo | `GameplayScene.ApplyRainfall` |

**Passo da sessão (`RpgSessionController.Update` → `SessionStepPhase`: `Clocks`, `Cooldowns`, `PlayerPlacement`, `WorldContent`, `PendingBasicAttack`, `VitalsAndRewards`, `PlayerStatus`, `Abilities`, `DisplacementSync`, `CoverConcealment`, `Enemies`, `Projectiles`, `Escort`, `Objectives`, `DeathDetection`, `TeleportHandoff`, `DeathCountdown`), em ordem:** tempo jogado → `SaveService.Tick` (save automático, D39) → recargas (`ConsumableCooldown` dos extratos, Cabaça de Fumaça, aviso de furtividade) e avisos → recarga e trava do ataque básico → posição, região (`RegionMap`), cobertura e validade do alvo marcado → `CollectibleSet.Update` e conteúdo dinâmico de missão → ataque básico pendente (re-mira, *windup*, acerto) → status derivados e recompensas pendentes de missão → `StatusEffects.Tick` do jogador → `AbilityCaster.Tick` (recargas, Seiva e instâncias de habilidade de todos os atores) → `UpdateEnemies` (Breu, spawns noturnos, *warm-up* do `NavGrid`; por inimigo ativo: status, habilidades de NPC (`NpcAbilityDirector.Tick`, §8.13), visão, `AwarenessMeter`, mecânicas de chefe (fase e portão de vida, V62), FSM, movimento, ataque; depois corpos e `ActorSeparation`) → projéteis inimigos e do jogador → escolta → objetivos `reach` e `stealth` → morte (`BeginDeathSequence`) → teleporte pendente → contagem da morte e `RespawnPlayer`.

- Etapas 9–11 (camada viva, flora e estação) rodam no passo fixo e por isso param no hit-stop (corrige R9-07).
- O `ActivitySet` decide quais inimigos executam o passo (§8.20.4). Não há etapa global de `SpatialHashGrid.Rebin`: o índice espacial só tem a camada estática (§8.8).
- Os eventos são entregues de forma síncrona durante as etapas (§8.2). O `MissionRunner` processa cada evento no momento da publicação.

### 6.3 Ordem de desenho (`RenderPipeline`)
Cada renderizador implementa `IRenderable { RenderPass Pass; void Draw(RenderContext) }` e se registra num passe (`RenderPipeline.Register`). O pipeline executa os passes na ordem do `enum RenderPass` (**I-8**); dentro de um passe, vale a ordem de registro. Nenhum renderizador chama o `Draw` de outro. Hoje só a `GameplayScene` monta um pipeline: registra um delegado por passe e, depois do delegado de `PostProcess`, a `MoodVignette`.

**Não há passe de céu (V40):** com a câmera fixa da D15, nenhum raio do frustum passa acima do horizonte, então a cor de limpeza (a cor da névoa do quadro, `LightingState.FogColor`) é todo o céu visível. O antigo `SkyRenderer` foi removido.

**Alvo de cena:** o `RenderPipeline` é dono do `Client/Rendering/SceneRenderTarget` (um `RenderTarget2D` do tamanho do backbuffer, cor + profundidade de 24 bits). Os passes do mundo desenham nele; a água pede uma cópia para a refração (`CopyForSampling`, no máximo uma vez por quadro e só quando alguma malha de água está na tela, `WaterRenderer.AnyVisible`); **logo antes do passe `PostProcess`** o pipeline o resolve no backbuffer (`ResolveToBackbuffer`, mistura opaca). Por isso `PostProcess` e `Ui` desenham direto no quadro final.

| # | Passe (`RenderPass`) | Conteúdo hoje | Profundidade | Mistura |
|---|---|---|---|---|
| 2 | `OpaqueStatic` | Terreno (`TerrainRenderer`, `terrain_surface.mgfx`), decks de ponte e paredes de Selo de Raiz; árvores, rochas, arbustos e estruturas 3D (`VegetationRenderer`: casca opaca, folhas recortadas com `ReferenceAlpha` 128, copas com `vegetation_wind.mgfx`) | leitura + escrita | opaco / alpha test |
| 3 | `GroundDecals` | Sombras-bolha do cenário (`GroundShadowRenderer`) e dos atores, pegadas e decalques do `FeedbackDirector`, telegrafia dos ataques inimigos (`CombatFeedback`), superfícies de habilidade no chão | leitura | alfa |
| 4 | `SpritesCutout` | Personagens, NPCs, inimigos, chefes e itens no mundo (billboards HD-2D com recorte alfa, §8.22) | leitura + escrita | `AlphaTestEffect` |
| 5 | `Water` | Água (`WaterRenderer`, `water_surface.mgfx`), sempre a última superfície do mundo; refração lida da cópia do alvo de cena | leitura | alfa |
| 6 | `TransparentSorted` | Partículas alfa de todas as categorias (folhas caindo incluídas), sprites translúcidos | leitura | alfa |
| 7 | `CustomEffects` | Volumes dos efeitos de habilidade sobre malhas 3D leves (`SkillVfxSurfaceRenderer`, `skill_vfx_surface.mgfx`, D56) | por efeito | por efeito |
| 8 | `Additive` | Vaga-lumes, brilhos, partículas aditivas e projéteis luminosos | leitura | aditivo |
| 9 | `PostProcess` | Vinheta (`PostFx/MoodVignette`, 0,22 de dia a 0,50 na noite fechada), já no backbuffer | — | tela cheia |
| 10 | `Ui` | HUD, modais e diálogo (`RpgHudOverlay`), números de dano | — | espaço virtual 1280×720 escalado |

Os valores 0 e 1 do `enum` não são usados (o passe de céu saiu). A máscara do *Breu* prevista no passe `PostProcess` ainda não existe (§8.21, pendência PI-11).

As armadilhas já documentadas continuam normativas:
- `BasicEffect`/`AlphaTestEffect` produzem alfa pré-multiplicado; usar `BlendState.AlphaBlend`, nunca `NonPremultiplied`.
- A folhagem recortada usa `ReferenceAlpha` fixo de 128 (efeito padrão e shader de vento concordam); não há esmaecimento de copas (V16).
- `OpaqueRgbOnly` preserva o canal alfa do render target.

### 6.4 Modelo de concorrência
- **I-9:** criação e destruição de recursos de GPU (`Texture2D`, `VertexBuffer`, `Effect`) ocorrem **somente** na thread principal.
- A `LoadingScene` **PODE** executar em uma `Task` de fundo apenas o trabalho de CPU: parse de `.tmj`, `.json`/`.png` de spritesheets, `.obj`, `.r16`, consultas SQLite e geração de malha em arrays. O resultado é entregue à thread principal para envio à GPU.
- A simulação, os eventos e a UI são estritamente *single-threaded*. Não há locks no código de jogo.
- **Exceção restrita ao save (D39, V30):** o save automático por tempo e o save logo após renascer capturam o `SessionSnapshot` na thread principal e gravam o arquivo numa `Task` de fundo, porque a transação SQLite com `synchronous = FULL` leva ~40 ms e travaria um quadro. O snapshot é um *Memento* imutável e nada é compartilhado com a simulação. O único lock fica dentro de `Core/Session/SaveService` e serializa todas as gravações. Assim, o save da fogueira, o de fim de sessão e o de renascer esperam um save automático ainda em andamento, em vez de disputar o arquivo.

### 6.5 Tempo de vida e posse de recursos
Recursos pertencem a um **escopo** (`AssetScope`), descartado em bloco (D15):

| Escopo | Duração | Conteúdo |
|---|---|---|
| `Global` | Processo inteiro | Fontes, UI, spritesheet do protagonista, sons comuns, `GameDataSet` |
| `Scene` | Enquanto a cena estiver ativa (ex.: `GameplayScene` ou overlay) | Malhas do mundo, texturas de terreno, spritesheets de inimigos/NPCs, modelos 3D de cenário e recursos específicos da cena |

- **I-10:** todo `IDisposable` de GPU ou áudio é registrado em um `AssetScope` e descartado quando o escopo fecha.

---

## 7. Fundamentos matemáticos e convenções espaciais

### 7.1 Sistema de coordenadas e unidades
- Sistema destro (*right-handed*), **+Y para cima**, convenção do MonoGame. A câmera olha para −Z na base local.
- Unidades SI: **metros, segundos, radianos, quilogramas** (este último só se houver física). Graus aparecem apenas em dados de autoria (Tiled, JSON) e são convertidos na leitura.
- Régua de escala: protagonista com 1,75 m (`GDD_ASSETS`, Portão 3).
- **Orientação de atores:** guinada (*yaw*) ψ com vetor frente `f(ψ) = (sin ψ, 0, cos ψ)`. A lógica de simulação (mira, cones de visão, setor frontal blindado) usa ψ contínuo; a camada de apresentação mapeia o ângulo relativo entre `f(ψ)` e a câmera para a direção discreta do spritesheet (§8.22).
- Convenção de matrizes do MonoGame (vetor-linha): `world = scale · rotation · translation`.

### 7.2 Mapeamento Tiled → mundo
Seja `ppm` o número de pixels por metro do mapa (**constante de projeto = 32**, com tiles de 32 px = 1 m). Para um objeto Tiled em `(x_px, y_px)` com rotação `θ_deg` (horária):

```
x_world = x_px / ppm
z_world = y_px / ppm                    // eixo y do Tiled (para baixo) ↔ +Z do mundo
y_world = H(x_world, z_world) + elevation_offset
ψ = −θ_deg · π / 180                    // horário no Tiled ↔ anti-horário visto de cima
```
As coordenadas acima são locais ao mapa da região; somam-se ao offset do mapa no arquivo `.world` (também em pixels, dividido por `ppm`) para obter coordenadas globais. A origem global é o canto superior esquerdo do `.world`.

### 7.3 Suavização independente de taxa de quadros
Toda aproximação exponencial (câmera, zoom, atmosfera, volumes de áudio) **DEVE** usar a forma fechada:

```
x ← x + (x_alvo − x) · (1 − e^(−k·dt))
```
Aqui `k` [s⁻¹] é a constante de convergência. A forma `x += (alvo − x) · k · dt` é proibida porque depende do FPS e diverge para `k·dt > 1`.

### 7.4 Orientação discreta de sprites (HD-2D)
- Dado o vetor frente do ator `f(ψ)` no plano XZ e a direção horizontal da câmera `c_xz`, o ângulo relativo `θ_rel = atan2(cross_y(c_xz, f), dot(c_xz, f))` é quantizado em `N ∈ {1, 4, 8}` setores (conforme declarado no spritesheet).
- Aplica-se histerese angular (`±5°` na fronteira de setor) para evitar alternância rápida (*flickering*) quando o ator anda ou mira próximo à bissetriz entre duas direções.
- Com a câmera fixa (D15, §8.23), `c_xz` é constante (= −Z, "norte" do Tiled no alto da tela). Assim, `θ_rel` depende só de `ψ` e a direção exibida é a mesma em qualquer ponto do mundo.
- Para objetos 3D estáticos (estruturas, árvores, rochas), a orientação usa a matriz de rotação em Y derivada do Tiled (§7.2).

### 7.5 Aleatoriedade
- Sistemas que precisam de previsibilidade em testes ou geração reprodutível (`CombatResolver`, `VegetationScatter`) recebem um `Random` (com semente configurável) por injeção. Isso garante testes estáveis (NFR-9) e floresta reprodutível sem burocracia global.

---

## 8. Especificação dos subsistemas

Cada subsistema é descrito por: **responsabilidade**, **modelo**, **contrato**, **invariantes**, **complexidade** e **testes**.

### 8.1 Tempo — `Core/Time/GameClock`
- **Responsabilidade:** acumulador do passo fixo, escala de tempo σ e hit-stop. O tempo jogado (`played_seconds`) é contado pela sessão (`RpgSessionController.PlayedSeconds`), um passo por vez.
- **Contrato:**
```csharp
public sealed class GameClock
{
    public const float FixedDeltaSeconds = 1f / 60f;
    public const int MaxStepsPerFrame = 5;                // tempo real limitado a 0,25 s por quadro
    public float TimeScale { get; set; }                  // σ (hoje sempre 1)
    public double SimulatedSeconds { get; }               // Σ de passos executados × Δ
    public float InterpolationAlpha { get; }              // α ∈ [0,1)
    public bool IsHitStopped { get; }
    public int Advance(float realFrameSeconds);           // retorna o número de passos a executar
    public void HitStop(float realSeconds);               // congela por 'realSeconds' de tempo real
    public FrameTime CreateFrameTime(float realFrameSeconds, int steps);
}
```
- **Invariantes:** `0 ≤ α < 1`; `passos por frame ≤ 5`; hit-stops sobrepostos não se somam (prevalece o maior restante); o tempo real de um hit-stop nunca entra no acumulador.
- **Testes:** sequência de frames de 7 ms, 16 ms e 40 ms produz o número esperado de passos; o hit-stop congela `SimulatedSeconds` e libera exatamente após `d` de tempo real.

### 8.2 Eventos — `Core/Events/EventBus`
- **Modelo:** publicação/assinatura tipada; um canal por tipo `T : struct`.
- **Semântica de entrega:**
  1. **Síncrona:** `Publish` retorna após todos os handlers executarem.
  2. **Ordem:** handlers são invocados na ordem de inscrição.
  3. **Reentrância:** publicar um evento de **outro** tipo dentro de um handler é permitido, com profundidade máxima 8 (`Debug.Assert`). Publicar o **mesmo** tipo dentro do próprio handler é proibido.
  4. **Mutação durante o despacho:** inscrições feitas durante um despacho só valem a partir do despacho seguinte. Cancelamentos durante o despacho marcam o slot como nulo, e a lista é compactada ao fim (implementado no `Channel<T>` do `EventBus`: ninguém é pulado).
- **Regras de modelagem:**
  - Eventos são **fatos no passado** (`ActorKilled`, `ItemCollected`), `readonly record struct`, sem referência a objetos mutáveis de longa duração. Carregam IDs e valores.
  - Eventos **não** são pedidos de serviço nem esperam resposta.
  - Toda inscrição retorna `IDisposable` e **DEVE** ser descartada pelo dono do ciclo de vida (cena ou subsistema).
- **Complexidade:** `Publish` custa O(h), com h = número de handlers. Não aloca memória (struct passada por `in`).
- **Testes:** ordem de entrega; cancelamento durante o despacho não pula ninguém; inscrição durante o despacho não recebe o evento corrente; publicação reentrante proibida dispara a asserção.

### 8.3 Input — `Client/Input`
- **Modelo:** padrão *Command* em duas camadas: **dispositivo → ação → intenção**.
  - `InputService` amostra teclado e mouse **uma vez por quadro** e produz um `InputFrame` imutável. Controle (gamepad) fica para depois da v1 (A-2, §8.25).
  - `InputBindings` (`InputService.cs`) mapeia `GameAction → tecla`. Guarda os padrões das ações remapeáveis, as teclas fixas de UI (`FixedKeyMap`) e as teclas reservadas (`ReservedKeys`). Persiste em `settings.json` por `JsonSettingsStore` (`UserSettings.KeyBindings`, só ações remapeáveis).
  - `GameActionCatalog` é a **tabela única** de metadados das ações: chave de rótulo e de descrição no `pt-BR.json`, categoria (`ManualCategory`: Movimento, Combate, Mundo), remapeável ou fixa, se aparece no teclado do Manual, contextos de leitura (`InputContext`, *flags*: `World` no jogo livre; `Turntable` nos modais que navegam com as teclas fixas W/A/S/D — prévias do Bornal e do Totem, Mapa, Quadro de Incumbências e Rito das Cinzas —, onde são lidas `RotatePreview*` e `Navigate*`; `WorldAndTurntable` para os atalhos que também fecham esses modais: `ToggleBag`, `ToggleMap`, `ToggleJournal`, `RiteOfAshes`) e botão de mouse. `ManualRows` descreve as linhas dos 3 cartões do Manual. A lista de remapeamento de `SettingsScene` (`GameActionCatalog.RebindableActions`) e o Manual (`Scenes/Settings/ManualInputDiagram`) **derivam** dessa tabela (V45). O passo a passo para uma ação nova está em `AGENTS.md` §3.
- **`GameAction`** (37 valores, no máximo 64 por causa das máscaras `ulong`):

| Grupo | Ações e tecla padrão | Remapeável |
|---|---|---|
| Movimento | `MoveUp` W, `MoveDown` S, `MoveLeft` A, `MoveRight` D (as setas também movem, fixas), `Sprint` LeftShift, `Dodge` LeftControl, `Jump` Space (D32) | sim |
| Combate | `Skill1..Skill4` 1–4 (hotbar de 4, V28), `QuickHealHealth` Q, `QuickHealSap` R, `UseTool` F, `MarkTarget` C (também o botão do meio) | sim |
| Mundo | `Interact` E, `ToggleBag` B, `ToggleMap` Tab, `ToggleSkillTree` K, `ToggleJournal` J, `QuickSave` F5, `RiteOfAshes` T (B, Tab, J e T valem em `WorldAndTurntable`, então não aceitam W/A/S/D) | sim |
| Prévia giratória (Bornal, Totem) | `RotatePreviewLeft` Q, `RotatePreviewRight` E — lidas só no contexto `Turntable`, por isso podem repetir Q/E (e não aceitam W/A/S/D) | sim |
| Mouse | `Attack` botão esquerdo (M1); `MoveClick` botão direito (M2: lança a Habilidade Principal, slot 1 da hotbar; segurar mira no chão) | não |
| UI fixa (V26, V52) | `Pause` Esc, `Confirm` Enter (modais do jogo e pausa), `MenuConfirm` Enter **e** Space (menus de entrada, Prólogo e diálogo), `Cancel` Esc, `NavigateUp/Down/Left/Right` W/S/A/D **e** setas (contexto `Turntable`), `DeleteEntry` Delete | não |
| Somente DEBUG | `ToggleDebugOverlay` F3, `CaptureScreenshot` F12 | não |

- **Teclas reservadas:** Enter, Esc, setas, F3 e F12 nunca são aceitas num remapeamento (`InputBindings.IsReserved`). Space e WASD não são reservadas, mas uma ação que compartilha contexto com uma ação fixa de UI também não pode tomar a tecla fixa dela (`IsFixedKeyIn`): nada do contexto `Turntable` recebe W/A/S/D, e a tentativa volta como `RejectedReserved`.
- **Conflito ao remapear (V25):** se a tecla nova já pertence a **uma** ação que compartilha contexto com a ação remapeada (`GameActionCatalog.SharesContext`), as duas **trocam** de tecla (`RebindOutcome.Swapped`). A troca é recusada (`RejectedConflict`) se a tecla estiver com duas ações ou se a troca criar um conflito para a ação que recebe a tecla antiga. Ação fixa → `RejectedFixedAction`; tecla reservada → `RejectedReserved`. A tela mostra `ui.settings.rebind_swapped`, `ui.settings.rebind_conflict` ou `ui.settings.rebind_reserved`.
- **Migração de `settings.json` (`InputBindings.Import`):** nada é descartado em silêncio.
  - Um arquivo sem `Jump` e com `Dodge = Space` (anterior à D32) descarta a esquiva salva, e valem os padrões novos.
  - Ações desconhecidas e ações fixas (builds antigos gravavam `Confirm`, `Pause`…) são ignoradas.
  - Tecla que não existe, tecla reservada (ex.: um `Jump = Enter` antigo) ou tecla fixa de UI no mesmo contexto: a ação volta ao padrão e o log registra.
  - Conflitos que o arquivo deixa: primeiro, uma ação que o jogador nunca mexeu cede a tecla e fica com a tecla que a ação salva deixou livre (como faria uma troca manual); o que sobrar é resolvido na ordem de Configurações, movendo a ação não salva (ou a mais tardia) para a primeira tecla livre — o próprio padrão, os outros padrões, depois teclas sobressalentes — com aviso no log.
- **`MenuConfirm` × `Confirm` (V52):** duas ações fixas.
  - `MenuConfirm` (Enter **ou** Space) é lida nos menus de entrada (título, perfis, configurações), no Prólogo e para avançar o diálogo — no diálogo, só depois da carência de abertura (V63, `DialogueInputGate`, §8.18).
  - `Confirm` (só Enter) é lida nos modais do jogo (Cabana de Troca, Bornal, Rito das Cinzas, Fogueira, Totem, Mapa), na pausa e na tela de erro da carga; neles confirma-se com Enter ou clique, então um Space pensado como Salto (D32) nunca compra, viaja nem escolhe caminho.
  - Os modais do HUD navegam pelas ações fixas `Navigate*`, nunca pelas remapeáveis `MoveUp/Down/Left/Right` (V26); o *hover* do mouse só muda a seleção quando o ponteiro se move (`InputFrame.PointerMoved`), para não disputar com o teclado.
  - No jogo livre (sem modal nem pausa) nenhuma das duas é lida, então Space só salta.
- **Contrato:**
```csharp
public readonly record struct InputFrame(
    Vector2 Move,                 // |Move| ≤ 1; +Y = MoveDown
    Point CursorPosition,         // pixels da janela
    ulong PressedMask, ulong HeldMask, ulong ReleasedMask,  // bit = 1UL << (int)GameAction
    Keys? FirstPressedKey = null, // captura de remapeamento
    Point VirtualCursor = default,// cursor no espaço virtual 1280×720
    int ScrollDelta = 0,          // roda do mouse (zoom, §8.23)
    bool PointerMoved = false);
```
  O raio do cursor no mundo é calculado pela cena (`TopDownCamera`, §8.23), não pelo `InputFrame`.
- **Nomes de tecla:** `KeyDisplay` mostra o nome em PT-BR de `ui.keyname.<Keys>` (cai no nome do MonoGame para letras e F1–F12); os botões do mouse usam `ui.mousename.Left/Right` (`UI/Presenters/KeyLabels`). Toda dica que nomeia teclas é uma linha de `UI/Presenters/ControlHints` (modelo do `pt-BR.json` + as ações ou teclas fixas que preenchem os `{n}`, §8.25), nunca a tecla escrita no texto.
- **Cursor:** `CursorService` desenha o cursor do atlas `ui_cursors` (`Default`, `Hover`, `Blocked`, `Interact`, `Attack`) no tamanho mais próximo de 32 px × escala da UI.
- **Invariantes:** I-3; o `InputFrame` não muda depois de construído; o evento *pressionado* chega a exatamente um passo fixo (`FixedStepInputBuffer`, §6.1).
- **Testes (`Client.Tests`):** `GameActionCatalogTests` (uma linha por ação, chaves de texto existentes, toda ação visível tem linha no Manual, toda ação remapeável tem tecla padrão, cartões do Manual cabem no layout, toda tecla do Manual tem nome PT-BR, toda `ui.keyname.*` é uma tecla real), `InputBindingsTests` (troca, Q/E da prévia, conflitos, reservadas, fixas, persistência, migração), `InputFrameTests` (montagem e buffer entre passos, incluindo 144 Hz e esquiva durante o hit-stop), `ControlHintTests` (cada modelo de dica tem exatamente os `{n}` das teclas que recebe; Space só aparece onde confirma).

### 8.4 Cenas — `Client/Scenes/SceneStack`
- **Modelo:** pilha de estados (*State* + *Pushdown Automaton*). Não há cena de boot: o `GameHost` monta os serviços no `Initialize`/`LoadContent` e abre o menu principal.
```mermaid
stateDiagram-v2
    [*] --> MainMenu: GameHost.ShowMainMenu (ReplaceAll)
    MainMenu --> ProfileSelect: Jogar (ReplaceAll)
    MainMenu --> Settings: push
    ProfileSelect --> Prologue: perfil novo
    Prologue --> Loading: fim do Prólogo
    ProfileSelect --> Loading: continuar
    ProfileSelect --> MainMenu: voltar
    Loading --> Gameplay: HandOver (entra antes de sair a carga)
    Loading --> MainMenu: falha na carga (tela de erro recuperável)
    Gameplay --> Settings: push (menu de pausa)
    Settings --> [*]: pop
    Gameplay --> Epilogue: push (última missão da história vencida, após epilogue_delay_s)
    Epilogue --> Gameplay: pop (volta ao mundo vivo)
    Gameplay --> MainMenu: sair para o menu
    state Gameplay {
        [*] --> Mundo
        Mundo --> Modal: RpgModalKind (Escolha do Caminho | Diálogo | Bornal | Mapa | Raízes | Quadro de Incumbências | Cabana | Fogueira | Rito das Cinzas)
        Modal --> Mundo: Esc ou a própria tecla
        Mundo --> Pausa: Esc
        Pausa --> Mundo: Esc / Continuar
    }
```
- **`EpilogueScene` ("O Nascer de Kuaracy", V115):** empilhada sobre a `GameplayScene` (mundo congelado; `BlocksUpdateBelow` e `BlocksDrawBelow` verdadeiros), com 3 cartões: (1) frio e bruma, (2) primeira luz de Kuaracy, (3) sem texto, uma faísca por ~0,5 s e fim automático. Avança com `MenuConfirm` ou clique (ignora toques por 0,6 s após cada cartão; no cartão 3 só depois de a faísca se apagar); `Cancel` pula. A lógica de tempo é `EpilogueTimeline` (pura, testável sem GPU); o fundo é `EpilogueBackdrop`. Depuração: `AMAZONIA_DEBUG_START=epilogue[:n]`. Dica de teclas: `ControlHints.Epilogue`.
- **Cenas:** `MainMenuScene`, `ProfileSelectScene`, `PrologueScene`, `LoadingScene` (a única tela de carga do mundo contínuo), `GameplayScene` e `SettingsScene`. Todas bloqueiam o `Update` de baixo; só a `SettingsScene` deixa desenhar a cena de baixo (`BlocksDrawBelow = false`).
- **Carga à prova de falha (R7-08):** uma etapa da `LoadingScene` que lança exceção não derruba o jogo: o erro vai ao log e a tela passa ao estado de erro recuperável (`ui.loading.failed`); `Confirm`, `Cancel` ou um clique voltam ao menu. Só erros de que nenhuma tela se recupera (memória esgotada, processo corrompido) continuam derrubando (`LoadingScene.IsFatal`). Isso inclui um erro de conteúdo na montagem da sessão, como uma linha inválida de `enemies.behavior_json` em Release (V64, §8.5; teste `Client.Tests/LoadingFailureTests`). A passagem para o jogo usa `SceneStack.HandOver(cena)`: a `GameplayScene` é empilhada e **entra primeiro**; só depois que o `Enter` retorna as cenas de baixo saem (de cima para baixo). Se o `Enter` lança, a cena sai da pilha sem `Exit` (nunca entrou), a pilha fica como estava e a `LoadingScene` mostra o mesmo erro recuperável, continuando dona da cena meio montada (o `Exit` dela a descarta).
- **Sobreposições dentro do jogo não são cenas:** os painéis do HUD são estados do `RpgSessionController.ActiveModal` (`enum RpgModalKind { None, ClassSelection, Dialogue, Bag, WorldMap, SkillTree, Journal, Shop, Campfire, AshRite }`), tratados e desenhados pelo `RpgHudOverlay`. A pausa é o campo `_paused` da `GameplayScene` (menu Continuar / Configurações / Menu principal). Só Configurações entra na `SceneStack` por *push*.
- **Contrato:**
```csharp
public interface IScene
{
    bool BlocksUpdateBelow { get; }
    bool BlocksDrawBelow { get; }
    CursorState Cursor => CursorState.Default;
    void Enter();
    void Exit();                                      // descarta inscrições e o AssetScope da cena
    void Update(in FrameTime time, in InputFrame input);
    void Draw(RenderContext context);
}
```
- **Invariantes:** só a cena do topo recebe input (as de baixo recebem um `InputFrame` vazio); uma cena empilhada durante um `Update` começa no quadro seguinte (R6-02); `Exit` é chamado exatamente uma vez por `Enter`; `SceneStack.Clear` chama o `Exit` de todas e agrega as falhas (é assim que o fechamento salva, D38).
- **Testes:** `Client.Tests/SceneStackTests` (incluindo `HandOver` que entra antes de as cenas de baixo saírem e que deixa a pilha intacta quando o `Enter` falha).

### 8.5 Dados de conteúdo — `Definitions` + `SqliteGameDataSource`
- **Modelo:** padrão *Type Object*. Cada linha de tabela de conteúdo vira um `record` imutável (`SkillDefinition`, `EnemyDefinition`...). O conjunto completo é um `GameDataSet` com índices `FrozenDictionary<TId, TDef>` (`System.Collections.Frozen`), que dão busca O(1) e são seguros para leitura concorrente.
- **Carga:** conexão `Mode=ReadOnly`, uma consulta por tabela, mapeadores escritos à mão (sem ORM e sem reflexão). A carga é **total** no boot (`GameHost.Initialize`): o conteúdo inteiro é da ordem de centenas de linhas.
- **Constantes:** toda constante de `balance_constants` lida pelo código tem o nome em `Core/Definitions/BalanceKeys` e é lida com `GetConstant` (falha rápida se faltar). O teste de conteúdo `EveryBalanceKeyReadByTheCode_ExistsInTheDatabase` confere que toda chave lida existe no banco. Valor ainda sem número no GDD leva a palavra **PROVISIONAL** na descrição da linha.
- **JSON embutido — parse tipado na carga (V36):** nenhum JSON de conteúdo é lido no laço de jogo.
  - `skills.effect_json`: `Core/Abilities/SkillEffectCatalog` lê todas as habilidades uma vez, ao montar o `AbilityCaster` da sessão, com `EffectJsonReader`. Cada arquétipo declara um record de parâmetros (`AbilityParameters.cs`) e o leitor rejeita chave desconhecida (`RejectUnknownKeys`), `behavior` ausente ou desconhecido, coluna `skills.skill_kind` fora de `active`/`passive`/`modifier`, tipo errado e número fora da faixa. Um `modifier` **DEVE** ter `target_skill_ids` (lista não vazia de habilidades `active` existentes, V61); um `passive` **NÃO DEVE** ter. Erros viram `Core/Definitions/ContentValidationException` ("Content '<id>': …").
  - **Modo estrito × tolerante (`ContentValidationMode`):** em DEBUG o padrão é **estrito** (o erro derruba a montagem da sessão: falha rápida). Em Release o padrão é **tolerante**: a habilidade com erro é desligada (`DisabledSkillIds`), o erro vai ao log e `TryCast` passa a recusá-la; o resto do jogo roda. Os testes de conteúdo usam sempre o modo estrito, então um erro de digitação nunca chega a um build.
  - A UI e os VFX leem os parâmetros já tipados (`AbilityCaster.Catalog`, projetados uma vez por sessão em `Client/UI/Presenters/SkillEffectViews`). Só a vitrine DEBUG de Estações (`GameplayScene.WorldContent`, `AMAZONIA_DEBUG_COMBAT=seasons`/`seasons_night`/`seasons_gust`) ainda procura texto em `effect_json` (PI-12).
  - `items.effect_json`: as chaves de ferramentas, extratos e relíquias são lidas uma vez por `Core/Definitions/ItemEffects` (`ItemEffectCatalog`, mesmo modo estrito × tolerante), que também rejeita dois itens no mesmo `quick_slot` (`health`/`sap`), `opens_zone` com zona inexistente e ferramenta ativa (`cooldown_s`) sem `invisibility_s`. As chaves de arma são de `WeaponCombatProfile.Resolve` (perfil de ataque) e `WeaponSoundBook.FromItems` (sons, no boot). Arma à distância sem `projectile_speed_key`/`projectile_range_key` lança `ContentValidationException`.
  - `enemies.behavior_json`: `Core/AI/EnemyBehaviorCatalog` lê todas as linhas na montagem da sessão (`EnemyBehaviorProfile` de todo inimigo, `BossEncounterProfile` de chefe) e valida os *adds* e o `succeeded_by` contra o bestiário. Em modo estrito chave desconhecida, chave obrigatória ausente e número fora da faixa lançam `ContentValidationException`; em modo tolerante (Release) a chave desconhecida vai ao log e é ignorada — também uma chave opcional escrita errada, que deixa valer o padrão (V36) —, mas valor obrigatório ausente ou inválido continua lançando, porque o inimigo não pode ser simulado sem ele. A sessão (e com ela o `EnemyBehaviorCatalog`) é montada dentro de uma etapa da `LoadingScene` (`GameplayScene.InitializeRpgAndHudStage`), então essa `ContentValidationException` mostra a tela de erro recuperável da carga e volta ao menu, sem derrubar o jogo (V64, §8.4). A chave `abilities` é lida pelo `NpcAbilityCatalog` (§8.13), que em modo tolerante desliga só as habilidades do inimigo com erro.
  - `mission_objectives.world_behavior_json`: `MissionWorldBindings` e `MissionClock` validam na montagem da sessão e lançam `InvalidDataException`.
  - As chaves de cada JSON estão em `DATABASE_DESIGN.md` §4.

### 8.6 Atores — `Core/Actors`
- **Modelo:** um único tipo `Actor` (jogador, inimigo, chefe, NPC, alvo destrutível), composto por um conjunto **fixo e tipado** de componentes opcionais. Não há dicionário genérico de componentes; isso dá verificação em tempo de compilação e acesso O(1):

| Componente | Estado | Usado por |
|---|---|---|
| posição e guinada (no próprio `Actor`) + `KinematicController` do jogador | posição, posição anterior do passo (`PreviousPosition`, para a interpolação, §6.1), yaw, velocidade, raio | Todos os atores móveis |
| `HealthComponent` | atual, máxima, invulnerável até t | Combatentes, alvos destrutíveis |
| `SapPoolComponent` | atual, máxima, regeneração e pausa após gasto (`balance_constants`, D11) | Jogador |
| `AttributesComponent` | força, destreza, vigor, espírito (base + bônus) | Jogador |
| `AbilitySetComponent` | habilidades desbloqueadas, equipadas e recargas; `HotbarSize = 4`, o mesmo número da HUD (`HotbarModel.SkillSlotCount`) e do save (V28, V58) | Jogador, chefes |
| `StatusEffectsComponent` | efeitos com duração (§8.12) | Combatentes |
| `Faction` | `Player`, `Hostile`, `Neutral` | Combatentes |
| máquina de estados (`EnemyStateMachine`, guardada pela sessão) | estado da IA | Inimigos, chefes |
| `InteractableComponent` | tipo de interação, alvo | NPCs, Totem, Fogueira |

- A montagem dos atores a partir de definições e de spawns do mapa está hoje no `RpgSessionController` (não há `ActorFactory`).
- `ActorRegistry` mantém os atores ativos, com IDs geracionais (`ActorId = (index, generation)`) para detectar referências pendentes a atores removidos.
- **Invariantes:** nenhum campo público mutável; um ator removido não aparece em consultas no passo seguinte; um `ActorId` com geração antiga resolve para "inexistente".

### 8.7 Movimento e colisão 2,5D — `Core/Movement`
- **Modelo (A-3):** atores são **cilindros verticais** (raio `r`, altura `h`) apoiados no terreno: `y = H(x, z)`. Os obstáculos estáticos são formas 2D no plano XZ (círculo, retângulo orientado, polígono convexo) com extensão vertical. Projéteis são esferas ou segmentos.
- **Algoritmo do `KinematicController` por passo:**
  1. Velocidade desejada `v* = intenção · velocidade_base · modificadores` (status, declive).
  2. Integração semi-implícita: `p' = p + v · Δ`.
  3. **Resolução de penetração** contra obstáculos vizinhos (consultados no `SpatialHashGrid`) por projeção mínima do vetor de separação: até 4 iterações, com deslizamento tangencial.
  4. **Restrição de declive:** se `n_y(p') < WalkableSlopeCos`, o componente de `v` que sobe o declive é removido. Há histerese com `RegainSlopeCos`.
  5. **Água (D25):** com `WaterWadingRules` (de `balance_constants`: `water_wade_max_depth_m`), a água atravessável não reduz a velocidade do personagem (multiplicador neutro `1,0`) e um passo que entraria em água com a profundidade limite ou mais é barrado, mantendo o eixo que continua raso (desliza pela margem). Fora d'água vale `SurfaceSpeedProfile`. O bloqueio usa `GetBlockingWaterDepth` (sem a estação, §8.20.10).
  6. `p'.y = H(p'.x, p'.z)`.
  7. **Rede de segurança do limite do mundo:** se `p'` sair do retângulo do domínio do relevo (menos uma margem de 2 m), empurrar de volta preservando o movimento tangencial. A barreira real é a geografia (serras com declive > 45°, rios profundos e `blockers`); o `PlayRadius` radial do protótipo deixa de existir no mundo contínuo.
- **Esquiva/dash:** deslocamento com curva de velocidade definida em dados e janela de invulnerabilidade (*i-frames*) via `Health.InvulnerableUntil`. Distância, duração, *i-frames* e recarga vêm de `balance_constants` (`dodge_*`, D11). A esquiva não gasta Seiva.
- **Salto direcional em arco (D32):** salto parabólico estilo *Diablo* (`y_arco(t) = 4·h·t·(1 − t)`), lançado na direção do movimento ativo ou do cursor no chão quando parado. Distância, altura de pico, duração e recarga vêm de `balance_constants` (`jump_*`). O ator continua resolvendo bloqueadores 2,5D, Selos de Raiz, declives e água funda no plano XZ; a câmera e a sombra permanecem ancoradas no terreno enquanto o sprite sobe em arco (`GetInterpolatedVisualPosition`), com impacto/poeira/splash no pouso (`ActorJumped`, `ActorLanded`). Não gasta Seiva.
- **Colisão ator × ator:** separação suave (*soft collision*) com peso inverso à massa lógica. Evita que inimigos se empilhem sem travar o jogador.
- **Complexidade:** O(k) por ator, com k = obstáculos nas células vizinhas (k pequeno e limitado pela densidade).
- **Testes:** ator não atravessa obstáculo com Δ máximo e velocidade máxima de dash (prova de ausência de tunelamento: `v_max · Δ < r_min`, ou subpassos); declive acima de 45° impede subida; histerese não oscila.

### 8.8 Consultas espaciais — `Core/Spatial`
- **Estrutura:** grade uniforme (*spatial hash*) com célula `c = 4 m`, só com a **camada estática**: bloqueadores do mundo inteiro inseridos na carga, cada um com um *handle* (`AddStaticBlocker`, `SetBlockerEnabled`, `ReplaceBlocker`). Selos de Raiz abertos e árvores derrubadas desligam ou trocam seus bloqueadores (R-10, §8.20.10).
- **Contrato:** `ISpatialQuery.QueryStaticBlockersNear(x, z, raio)` devolve as caixas próximas, sem repetição e num buffer reaproveitado. `Core/Spatial/GridRaycaster` faz o segmento × bloqueadores (linha de visada, oclusão de som).
- **Atores:** não há camada dinâmica. Consultas de atores (alvos de habilidade, marcação de alvo, IA) são **varreduras lineares** de `ActorRegistry.All`, aceitáveis nas contagens atuais (≤ 40 ativos, NFR-2); a separação ator × ator (`ActorSeparation`) ordena por X e varre. A camada dinâmica só entra se o `DebugOverlay` mostrar custo real.
- **Invariante:** resultados idênticos aos da força bruta O(n) sobre as caixas estáticas.

### 8.9 Navegação — `Core/Navigation`
- **Representação (V09):** um `NavGrid` **global** de células de 0,5 m (`NavigationService.DefaultCellSizeMeters`; ≈ 1,2 M células para 640 × 480 m), criado **sob demanda** pela sessão (`NavigationService.CreateForWorld`, raio de agente 0,45 m). A camada estática é rasterizada em blocos de 16 × 16 células (8 m) na primeira consulta; no primeiro passo e depois de um teleporte (salto de mais de 8 m: viagem, Rito das Cinzas, renascer) `FillAround` preenche 40 m em volta do jogador de uma vez, e o `WarmUp` adianta 2 blocos por passo dentro do raio de atividade + histerese (112 m). **Grade de chefe:** os chefes planejam num segundo `NavGrid` igual, com folga de 0,95 m, para nunca planejar por uma passagem em que não cabem; a arena (40 m) é preenchida de uma vez quando o chefe se move pela primeira vez. Uma célula é caminhável se, e somente se, o declive é ≤ 45° (`SlopeRules`), não há bloqueador estático (inflado pelo raio do agente), não há degrau abrupto nem barreira lateral e a água está abaixo do limite de travessia. Os Selos de Raiz fechados são uma camada de sobreposição com contagem por célula, aberta por `OpenRootSeal` no evento `RootSealOpened` (R-10).
- **Busca:** A* (Hart, Nilsson & Raphael, 1968) em vizinhança-8 (custo 1 e √2, sem cortar quinas) com heurística octil `h = Δ_max + (√2 − 1)·Δ_min`, `PriorityQueue` do .NET, limite de 4.096 nós expandidos numa janela de até 192 células com margem de 24 (a margem dobra se esgotar). Início e fim são encaixados na célula caminhável mais próxima (até 4 células). **Suavização:** *string pulling* (`PathSmoother`).
- **Uso pelos inimigos:** cada inimigo tem um `PathFollower`. Em todo estado com movimento (patrulha, alerta, perseguição, retorno), o seguidor anda reto quando o trecho é diretamente caminhável e roda A* quando não é, replanejando a cada `enemy_path_replan_s` (0,4 s, com um deslocamento de fase por ID para que inimigos nascidos juntos não busquem no mesmo passo) ou quando o alvo salta mais de 4 m (`GoalJumpReplanMeters`). Waypoint alcançado a `enemy_waypoint_reach_m` (0,4 m).
  - **Memória de falha:** uma busca que não acha rota espera 4 intervalos (`FailedPlanBackoff`) e, durante essa espera, um salto do alvo não força outra busca. A célula do alvo que falhou fica lembrada por 10 intervalos (até 8 alvos), e um alvo a até 2 células dela não é buscado de novo. Só entra na memória o alvo de uma busca que **realmente rodou**; os demais alvos continuam sendo tentados. Assim, perseguir um alvo inalcançável (ilha, zona selada) custa uma busca falha por espera, não uma por salto.
- **Escolta (M3):** usa o mesmo `NavGrid` global. `GroundRoutePlanner` (grade local de até 48 m, montada a cada pedido) só atende andarilhos com raio acima de 0,45 m quando o passo direto trava; no conteúdo atual nenhum usa.
- *Flow field* (Dijkstra) fica fora da v1 (D16) e só entra se o perfil na M6 mostrar gargalo real.
- **Teste de I-17 (`Content.Tests/NavigationContentTests`):** monta o mundo real e abre as zonas na ordem `unlock_order`; enquanto uma zona está selada, nenhuma fogueira ou marcador de objetivo dela pode ser alcançável a partir do `PlayerStart` (vazamento de Selo); depois de aberta, cada um deve ser alcançável a até 2 m. O teste é pulado se faltarem os arquivos de relevo. A cobertura de `NpcSpawn`, `Clue` e `Pickup` prevista na I-17 ainda não está no teste (pendência PI-13).

### 8.10 Percepção e furtividade — `Core/Perception`
Um observador `o` (posição `p_o`, frente `f_o`, alcance `R`, abertura `θ`) **percebe** o alvo `t` em um passo se, e somente se (`VisionCone.CanSee`):

```
‖p_t − p_o‖ ≤ R · max(0,1; m_luz) · max(0,1; m_postura) · m_noite
∧ (θ = 360° ∨ ∠(f_o, p_t − p_o) ≤ θ / 2)
∧ LineOfSight(p_o + 1,25 m, p_t + 1,25 m, máscara = Blocker ∪ Cover)   // chefes: só Blocker
∧ ¬ t.StatusEffects.Has(Invisible)                                      // Cabaça de Fumaça, Véu de Cinza
```
- `R` = `enemies.detection_radius`; `θ` = `fov_deg` de `behavior_json` (obrigatório, 1–360; 150 nos comuns, 360 nos chefes).
- `m_postura`: em cobertura e sem correr → `perception_crouch_range_mult` (0,65); correndo → `perception_sprint_range_mult` (1,35); senão 1.
- **Oculto na cobertura (V98):** dentro de um volume `cover` o jogador fica como na nuvem de esporos: invisível para os inimigos (perseguição quebrada), sprite transparente e um estouro de esporos ao sumir (`PlayerConcealed`). Atacar, usar habilidade ou levar golpe o revela por `cover_reveal_after_action_s` (2 s). Regra em `RpgSessionController.IsConcealedByCover`.
- `m_luz` (V11, V59): só no *Breu* (`DayPhase.DeepNight`), em `PerceptionTuning.LightMultiplier`. Um alvo **fora** de toda luz carregada é visto a `perception_breu_light_mult` = 0,6 do alcance (ou ao `light_mult` próprio do `behavior_json` do inimigo, quando houver). A Lanterna de Copaíba ilumina **quem a carrega**: alvo dentro do raio da luz carregada (`light_radius_m` = 9 m, lido do `ItemEffectCatalog`; vale a maior luz entre as ferramentas do jogador) tem `m_luz` = 1, então o portador é visto a alcance cheio (risco × recompensa). A lanterna fica acesa sempre que está entre as ferramentas, sem tecla de ligar (V68).
- `m_noite` (V54): no *Breu*, `zones.night_danger_mult` da zona onde o **inimigo** está multiplica `R` (`PerceptionTuning.NightDangerRangeMultiplier`, valor ≤ 0 lança `InvalidDataException`); fora do *Breu* vale 1. Também alarga o alcance dos caçadores da escolta. Nunca escala dano: golpes, projéteis e pulsos de névoa dos inimigos usam o dano da definição (teste `Night_danger_never_scales_an_enemy_strike`).
- Inimigos comuns passam pelo `AwarenessMeter` (enche 0,85/s visto, esvazia 0,45/s); chefes e caçadores da escolta usam a visibilidade direta.
- **Estímulos além da visão:** um golpe vindo do jogador (provocação, D36, §8.13) e uma isca de voz disparada (V70, §8.13: o jogador chegou ao ponto da voz) fazem o inimigo notar o jogador na hora, mesmo fora do cone e do alcance: o medidor de suspeita enche (`AwarenessMeter.Alarm`) e o inimigo é provocado a partir da posição do jogador por `enemy_provoked_memory_s`. Caçadores da escolta ganham `escort_hunter_detection_bonus_m` (12 m) e visão de 360°.
- **Complexidade:** O(observadores × alvos próximos), com o raio de visada limitado a candidatos que já passaram no teste de distância e ângulo.

### 8.11 Habilidades — `Core/Abilities`
- **Modelo:** *Strategy* + *Registry*, dirigido por dados. As habilidades do GDD são **linhas** na tabela `skills`. Cada uma referencia um **arquétipo de comportamento** em `effect_json.behavior`:

```json
{ "behavior": "area_slam", "windup_s": 0.25, "active_s": 0.10, "recovery_s": 0.45,
  "knockback_m": 2.5, "ignore_frontal_armor": true, "stagger_s": 0.4 }
```

- **Arquétipos registrados** (`AbilityRegistry.CreateDefault`, 8): `area_slam`, `line_fissure`, `self_shield`, `projectile`, `dash_strike`, `stealth_veil`, `ground_zone`, `mark_target`. Registrar um segundo arquétipo com a mesma chave lança `ArgumentException` (erro de montagem, não substituição). `projectile_spread`, `summon_echo` e `passive_stat` ficaram fora; um arquétipo novo exige classe, testes e registro na §18.1.
- **Passivas e modificadores** (`skill_kind` = `passive`/`modifier`) não têm arquétipo: são multiplicadores (`PassiveSkillEffect`: Seiva, Recarga, dano, alcance, área, duração, escudo, alcance do *dash*, crítico furtivo). `PassiveModifiers` monta, para cada habilidade lançada ou pré-visualizada, o produto de **toda passiva desbloqueada** (passivas da árvore e Maestrias: globais) com **todo modificador desbloqueado que a cita** em `effect_json.target_skill_ids` (V61, pacote A). Um multiplicador que piora a habilidade (a desvantagem do ápice do Grau 14) é mostrado com o tom de penalidade (§8.25).
- **Ciclo de vida de uma instância:** `AbilityPhase { Windup, Active, Recovery, Interrupted, Completed }`.
```mermaid
stateDiagram-v2
    [*] --> Windup: Cast aceito (Seiva debitada, recarga iniciada)
    Windup --> Active: windup_s
    Active --> Recovery: active_s
    Recovery --> Completed: recovery_s
    Windup --> Interrupted: atordoado / morto
    Completed --> [*]
    Interrupted --> [*]
```
- **Pré-condições do `AbilityCaster.TryCast`:** habilidade desbloqueada, equipada e não desligada pelo catálogo; `recarga = 0`; `Seiva ≥ sap_cost`; o ator não está em `Windup/Active` de outra habilidade não cancelável; o ator não está atordoado (`Stun`).
- **Pós-condições:** Seiva debitada uma única vez; recarga iniciada com `cooldown_seconds` (× modificadores); evento `AbilityCast` publicado; instância registrada.
- **Contrato:**
```csharp
public interface IAbilityBehavior
{
    string Key { get; }                                                       // "area_slam"
    IAbilityParameters Parse(SkillDefinition skill, EffectJsonReader json);   // na carga (§8.5)
    IAbilityInstance CreateInstance(in AbilityCastContext context, IAbilityParameters parameters);
}

public interface IAbilityInstance
{
    ActorId CasterId { get; }
    string SkillId { get; }
    AbilityPhase Phase { get; }
    bool IsCancelable { get; }
    void Tick(float dt, in AbilityCastContext context);                       // emite DamageRequest via contexto
    void Interrupt();
}
```
  `IAbilityParameters.Timeline` traz `windup_s`, `active_s` e `recovery_s` (obrigatórios).
- **Alvos:** golpes de dano atingem hostis e também props neutros destrutíveis (troncos de treino da M1, `GDD_ROTEIRO_MISSOES.md`); marcação e mira automática ignoram props. Cada instância guarda os alvos já atingidos (**um acerto por alvo por instância**).
- **Separação de apresentação:** o comportamento **não** sabe de partículas, som ou animação. A camada `Presentation` escuta `AbilityCast`, `AbilityPhaseChanged`, `AbilityTelegraphStarted`, `AbilityZoneSpawned`/`Expired`, `AbilityLineStruck`, `AbilityDashStruck` e `AbilityZoneConducted` e escolhe o efeito pelo `vfx_profile`/elemento (§8.26).
- **Alocação:** instâncias **não** usam *Object Pool* (uma instância e um conjunto de alvos por lançamento, o que é pouco); só as listas de alvos hostis são reaproveitadas. Pool só entra se o `DebugOverlay` mostrar GC.
- **Custo de uma habilidade nova:** 1 linha em `data/seed/` se o arquétipo existir; caso contrário, 1 classe de arquétipo, mais testes e registro na §18.1.
- **Árvore de habilidades (V08 → V53 → V61):** aprovada pelo dono a partir do rascunho da V53. Por classe há 15 nós: a raiz (Grau 1, dada no Totem) e uma escolha **1 de 2** em cada Grau par de 2 a 14. A raiz e os Graus 2 e 4 trazem as 5 habilidades de cada classe já nomeadas no GDD (`GDD_DICIONARIO.md` §6); os 10 nós novos por classe são **modificadores** nos Graus 6 e 10, **ativa nova ou passiva** nos Graus 8 e 12 e um **ápice** no Grau 14 (passiva com desvantagem, `point_cost` = 2). Toda ativa nova usa um arquétipo existente; os números são **PROVISIONAL** (V61/D7) e os ícones são o emblema do elemento até a arte chegar (D9, pedido no `GDD_ASSETS.json`). Regras de desbloqueio e pontos: §8.15 e R-6/R-7.

### 8.12 Combate — `Core/Combat`
- **Pipeline de dano** (`CombatResolver.Resolve`, função determinística dado o `IRandom`), na ordem implementada:

```
DamageRequest(Source, Target, SkillId?, BaseDamage, HitPoint, Knockback,
              GuaranteedCritWhenUndetected, CritMultiplierOverride?, IgnoreFrontalArmor, AlreadyFinal)
  1. validar:     origem, alvo e Health existem ∧ alvo vivo ∧ ¬invulnerável(t) ∧ facções diferentes (Neutral × Neutral aceito)
  2. ofensiva:    jogador: d₁ = (base + ATK_equip) · (1 + POW / k)                        // power_divisor, D11
                  inimigo: d₁ = (base > 0 ? base : enemies.attack_damage) · enemy_damage_mult
     2b. enfraquecido (V06): origem com Weakened ⇒ d₁ · weakened_damage_mult (0,80)
                  (2 + 2b = CombatResolver.ComputeOutgoingDamage)
  3. crítico:     só origem jogador: p = 1 se GuaranteedCritWhenUndetected ∧ alvo não detectou o jogador,
                  senão min(c_max, c₀ + c₁·DES); M = CritMultiplierOverride ?? crit_multiplier
                  d₂ = d₁ · (U < p ? M : 1),  U ~ IRandom
     3b. marcado:    alvo com Marked ⇒ d₂ · marked_damage_bonus_mult (1,20)                 // D54
  4. setor:       ¬IgnoreFrontalArmor ∧ alvo blindado ∧ origem no arco frontal (frontal_armor_arc_cos)
                  ⇒ d₃ = d₂ · frontal_damage_mult
  5. defesa:      só alvo jogador: d₄ = d₃ · K / (K + DEF),  DEF = max(0, DEF_equip + d·VIG)   // inimigos: sem defesa
     AlreadyFinal (V66): as etapas 2 a 5 são puladas e d₄ = base — um valor já final (a parte conduzida de um golpe
                  resolvido): sem crítico próprio e sem Enfraquecido, Marcado, armadura ou defesa de novo
  6. escudo:      d₅ = max(0, EscudoAbsorve(max(0, d₄)))      // escudos absorvem do mais novo ao mais antigo; vale com AlreadyFinal
  7. aplicar:     d₆ = Health.ApplyDamageInternal(d₅)          // único lugar que respeita o piso de vida
                  sem piso (DamageFloor = 0) ou current − d₅ ≥ piso: current ← max(0, current − d₅), d₆ = d₅
                  senão (portão de vida do chefe, V62):         d₆ = max(0, current − piso), current ← min(current, piso)
                  // o excedente se perde; um golpe que mata guarda o valor inteiro
     7b. empurrão (V12): alvo sobreviveu ∧ não Neutral ∧ ¬KnockbackImmune ∧ |knockback| > 0 ⇒ desloca pelo controlador de movimento
                  (um golpe parado no portão ainda empurra)
  8. publicar:    DamageApplied(d₆) (sem empurrão quando o alvo está imune) → ActorHurt(d₆) → KnockbackApplied (se empurrou)
                  → ActorKilled (se Health = 0)
  retorno:        DamageResult(Applied, FinalDamage = d₆, IsCritical, TargetKilled, DamageBeforeGate = d₅)
```
- `enemy_health_mult` é aplicado **uma vez**, no spawn, não a cada golpe. O perigo noturno não entra no dano: ele só alarga a detecção no *Breu* (V54, §8.10).
- Notação e valores iniciais em `GDD_ESQUELETO.md` Bloco 4 (D11). Todo coeficiente (`power_divisor`, `crit_base`, `crit_per_dexterity`, `crit_max`, `crit_multiplier`, `defense_constant`, `defense_per_vitality`, `marked_damage_bonus_mult`, `weakened_damage_mult`) é lido de `balance_constants` por `BalanceKeys`; o código **NÃO DEVE** conter nenhum deles.
- **Portão de vida (V62):** `HealthComponent.DamageFloor` é a vida abaixo da qual o dano não leva o ator (0 = nenhum). Só a máquina de fases do chefe o define (`BossPhaseMachine.GateHealth`, §8.13); a cura e `RestoreCurrent` o ignoram. `DamageApplied` e `ActorHurt` informam o que o golpe tirou de fato, sem o excedente que o portão segurou; um golpe que não tira nada mostra só o brilho de escudo (§8.26).
- **Propriedades verificadas por teste:** `d ≥ 0`; `d` não decrescente em `POW`, `base` e `ATK_equip`; `d` estritamente decrescente em `DEF` com limite inferior 0 não atingido (`K/(K+DEF) > 0`); com `IRandom` fixo, resultado determinístico.
- **Status (`Core/Actors`, `StatusEffectKind`):** `HealHealthOverTime`, `HealSapOverTime`, `Slow`, `Stun`, `Invisible`, `Shield`, `Marked`, `Shocked`, `Weakened`, `KnockbackImmune` (V51), `Ambush` (V70). Reaplicar um efeito da mesma origem renova (maior tempo restante e maior magnitude); origens diferentes coexistem.
  - **Lentidão (V14):** vale a **mais forte**, nunca se multiplicam: `vel = clamp(1 − maior_lentidão, slow_move_speed_floor, 1)`, com piso global 0,20.
  - **Marcado:** dano recebido × 1,20 (etapa 3b). Fontes: `mark_target` (*Marca do Túmulo*, *Faro de Caçador*) e *Dardo de Timbó*.
  - **Enfraquecido (V06):** dano causado × 0,80 (etapa 2b). Fonte: *Dardo de Timbó*, que aplica Marcado e Enfraquecido por `skills.duration_seconds` (4 s × modificadores). O status tem VFX próprio em `ActorStatusVfx` ("fazer o VFX", V06).
  - **Escudo:** absorve antes da Vitalidade (etapa 6); valor = `shield_amount` × modificadores; some ao chegar a ~0.
  - **Atordoado:** bloqueia lançar, interrompe um *windup* e congela a FSM do inimigo.
  - **Emboscada (`Ambush`, V70):** armada pela isca de voz disparada (§8.13) por `ambush_window_s`, com magnitude `ambush_damage_mult`; gasta pelo próximo golpe básico do inimigo (`StatusEffectsComponent.TryConsume`, abaixo).
- **Golpe de emboscada (V70):** o golpe básico de um inimigo (corpo a corpo ou cuspe, `ResolveEnemyAttack`) pede `NpcAbilityDirector.SpendStrikeMultiplier(atacante, alvo)` antes de montar o golpe: com o status `Ambush`, a base (`enemies.attack_damage`) é multiplicada por `ambush_damage_mult` (1,5, PROVISIONAL), o status é **gasto** por esse golpe, acerte ou erre (confirmado na V79), e o diretor publica `AmbushStruck`; sem o status o multiplicador é 1. Como o `damage_mult` do pulso de névoa, o multiplicador entra **uma vez**, na base da etapa 2, e o valor multiplicado aparece no `DamageApplied`.
- **Empurrão (V12, V51):** o deslocamento vai pelo `KinematicController` (colide com o mundo). Golpe inimigo: `enemy_attack_knockback_m` (0,6 m); pulso de névoa de chefe: `mist_pulse.push_m`; habilidades: `knockback_m`. **Chefes são empurrados normalmente** fora da janela da habilidade `knockback_immunity` (§8.13); dentro dela (status `KnockbackImmune`) o golpe acerta, mas não empurra nem dá *kick* de câmera. VFX (V12, "garantir VFX"): o `FeedbackDirector` assina `KnockbackApplied` e emite uma derrapagem de poeira na direção real do empurrão (`EmitKnockbackSkid`, cor do chão sob o ator); um ator que quase não se moveu (preso contra um bloqueador) não derrapa.
- **Condução (D55, V07, V66):** o *Estalo de Tormenta* (`conducts_zone_tag = "wet"`) que cruza uma poça molhada (`zone_tag = "wet"`, *Atoleiro da Cheia*) conduz dano aos inimigos dentro da poça. Só a *tag* `wet` conduz; a `gust` da rajada é só visual (V73, §8.26). Regras (`LineFissureBehavior`):
  - **Uma vez por alvo por lançamento** (V07): quem já foi atingido pela linha não recebe a condução, nem o atordoamento dela; com poças sobrepostas, a **maior** cruzada vence.
  - **Dano (V66, "55% do dano FINAL que o golpe causou na linha, sem novo crítico"):** `storm_conduct_damage_mult` (0,55) × o **maior** golpe da linha, lido de `DamageResult.DamageBeforeGate` — depois de crítico, Marcado, armadura, defesa e escudo do alvo da linha, mas **antes** do portão de vida de um chefe (o portão é regra de forma, não um golpe mais fraco; revisão R4-A S3). O excedente de um golpe que matou conta inteiro.
  - Uma linha que não acertou ninguém ainda eletrifica a água: conduz 0,55 × o dano ofensivo da linha (etapas 2 e 2b, com o Enfraquecido do lançador, `ComputeOutgoingDamage`).
  - O golpe conduzido vai com `AlreadyFinal` e sem empurrão: não rola crítico próprio nem passa de novo por Enfraquecido, Marcado, armadura ou defesa (o Enfraquecido do lançador entrou uma vez, pelo golpe da linha); o escudo do alvo conduzido e o portão de vida de um chefe ainda valem.
  - Todo alvo conduzido que sobrevive fica `Shocked` por `storm_conduct_shock_s` (1,25 s) e atordoado por `storm_conduct_stun_s` (0,45 s), mesmo quando o dano conduzido é 0 (golpe da linha todo absorvido por escudo; mantido na V80: o escudo segura o dano, a água continua elétrica).
  - Testes: `Core.Tests/CombatAndAbilitiesTests` (uma vez por alvo pela maior poça; crítico e Marcado da linha conduzidos e golpe conduzido sem crítico; escudo do alvo conduzido; linha parada no portão de um chefe; linha sem alvo; zona `gust` não conduz).
- **Ataque básico e trava de movimento (D53):** o golpe básico corpo a corpo, e o à distância sem alvo marcado, travam o movimento por `basic_attack_cooldown_s` (0,42 s; *windup* `basic_attack_windup_s` 0,15 s): a intenção de movimento é zerada, a corrida desliga e o personagem encara a direção do golpe. Com arma à distância **e** alvo marcado, pode atacar andando. Salto, esquiva e morte soltam a trava.
- **Trava de movimento nas habilidades (V104):** toda habilidade lançada pelo jogador trava o movimento por `windup_s + active_s + recovery_s` da própria linha em `skills`, com as mesmas solturas da D53; o deslocamento de um `dash_strike` vem da habilidade e não é afetado. Se o jogador volta a andar depois do quadro `impact`, a pose de conjuração dá lugar à corrida (só visual).
- **Ataque básico à distância (D48):** quando há um alvo marcado, a zarabatana ou o cajado apontam para a posição atual dele no instante do disparo e o projétil percorre até essa posição. Sem alvo marcado, percorre somente até o ponto da mira no chão. Em ambos os casos, o alcance calculado nunca excede `projectile_range_key` da arma (`balance_constants`). Enquanto uma arma à distância está equipada, `GameplayScene` mostra no chão uma linha fina e translúcida até o limite máximo, alinhada ao alvo marcado ou à mira.
- **Prévia de mira:** indicadores de alcance, trajetória e destino exibidos durante a mira de habilidades e do ataque básico usam a paleta e opacidade comuns de `Client/Presentation/Vfx/TargetingPreviewStyle`; cores elementais são reservadas aos efeitos já lançados. `UserSettings.ShowRangedAttackIndicator` controla somente a linha de alcance máximo do ataque básico à distância.
- **Game feel (P45):** `DamageApplied` aciona, na apresentação, o hit-stop (via `GameClock`), o tremor de câmera, as partículas, o flash e os números (§8.26). A simulação só publica o fato.

### 8.13 IA — `Core/AI`
- **Inimigos comuns:** máquina de estados finitos `EnemyStateMachine` (um `switch` sobre `EnemyStateId`).
```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Patrol
    Patrol --> Alert: estímulo
    Alert --> Chase: percepção confirmada
    Alert --> Patrol: estímulo expirou
    Chase --> Attack: alvo no alcance
    Attack --> Recover
    Recover --> Chase
    Chase --> Return: além da coleira (leash_radius_m) a partir de casa
    Return --> Patrol
    Idle --> Chase: dano recebido (provocação, D36)
    Patrol --> Chase: dano recebido
    Alert --> Chase: dano recebido
    Return --> Chase: dano recebido
    Idle --> Dead
    Patrol --> Dead
    Alert --> Dead
    Chase --> Dead
    Attack --> Dead
    Recover --> Dead
```
- **Provocação (D36):** todo `DamageApplied` vindo do jogador é um estímulo. O inimigo atingido enche o medidor de suspeita, guarda a posição do atacante e o persegue por `balance_constants.enemy_provoked_memory_s`, mesmo fora do cone de visão ou do `detection_radius`. Passado esse tempo, volta a valer a percepção normal (§8.10). A invisibilidade (*Cabaça de Fumaça*) apaga a provocação: o inimigo vai para `Alert` e investiga o ponto do golpe. Ao estourar a coleira (`Return`), a provocação também é esquecida.
- **Coleira:** `leash_radius_m` vem de `behavior_json` (obrigatório; 14–16,5 m nos comuns, 26 m nos chefes; o Kauê chefe da M8 usa 60 m, para perseguir por toda a Cratera das Luzes, bacia de ≈112 × 100 m); dentro de `leash × enemy_reengage_leash_ratio` (0,75) o inimigo volta à luta.
- Os arquétipos (`melee`, `ranged`, `armored`, `fast`, `night_stalker`) reutilizam os mesmos estados com parâmetros diferentes de `behavior_json` (`attack_range_m`, `windup_s`, `recover_s`, `fov_deg`, `leash_radius_m`; lidos pelo `EnemyBehaviorCatalog`, §8.5):
  - `armored`: setor frontal com redução de dano (`frontal_armor_arc_cos`, `frontal_damage_mult`; exige flanquear);
  - `ranged`: manter distância (`preferred_min_range_ratio`);
  - `fast`: bote telegrafado (`enemy_fast_lunge_m`);
  - `night_stalker`: ativo só no *Breu* (`is_night_only`, `SpawnDirector`). O *Eco-Faminto* (`hungry_echo`) "imita vozes humanas para atrair o jogador" (`GDD_DICIONARIO.md`): isso é a habilidade de NPC `voice_lure` (V70, abaixo). A antiga *flag* `mimics_voice`, sem mecânica, saiu dos dados e hoje é chave desconhecida (teste `EnemyAiTests`).
- **Altura do golpe corpo a corpo:** um inimigo corpo a corpo só prepara o golpe (`Chase` → `Attack`) e só acerta se o desnível entre os pés dele e os do alvo for ≤ `enemy_melee_height_tolerance_m` (1,8 m, PROVISIONAL), então um alvo numa ponte ou num barranco acima fica fora de alcance em vez de ser atingido através do relevo (`EnemyBrainContext.IsMelee`).
- **Corpo:** o inimigo derrotado fica `enemy_corpse_s` (3 s) no chão e então a simulação o remove; a view esmaece o corpo no fim desse tempo. Remover o inimigo também apaga os projéteis dele ainda em voo.
- **Telegrafia do ataque inimigo (V20):** corpo a corpo = disco no chão com o **alcance real** do golpe (`attack_range_m + enemy_melee_reach_pad_m`, mais o bote dos rápidos), o mesmo raio do teste de acerto; à distância = linha até o alvo com o comprimento e a largura reais do projétil. Desenhada no passe `GroundDecals` (`CombatFeedback`), acompanhando o inimigo na posição desenhada (§6.1); o teste de acerto usa a forma crua do passo.
- **Chefes:** `BossPhaseMachine` (no mesmo arquivo da FSM) mantém as fases de `BossEncounterProfile`, lido de `behavior_json` (V10, D52):
  - `phases[]`: `id`, `enter_below_health_ratio` (a primeira é 1,0; as seguintes decrescem estritamente em (0, 1]), `pattern` (padrões `mist_pulse` e `thorn_burst`), `aggression_mult` (≥ 1; divide *windup* e recuperação), `mist_bolts`, `adds` (`enemy_id`, `count`, `spread_m`, `offset_z_m`, `patrol_radius_m`, invocados uma vez ao entrar na fase), `toast_key`, `stage` e `form`;
  - raiz: `spawn_on_objective` (o chefe nasce no marcador do objetivo `boss`), `spawn_toast_key`, `succeeded_by` (o chefe seguinte da luta), `mist_pulse` (`damage_mult`, `push_m`, `bolt_damage_mult`, `bolt_range_m`, `bolt_speed_mult`, `bolt_spread_rad`, `initial_cooldown_mult`), `pattern_cooldown_s` e os perfis `thorn_burst` (`radius_m`, `windup_s`, `damage_mult`, `push_m`) e `poison_trail` (`emit_spacing_m`, `patch_radius_m`, `patch_lifetime_s`, `poison_duration_s`, `poison_tick_interval_s`, `poison_damage_per_tick`).
  - raiz, diálogos de chefe (V115): `intro_dialogue_id` (diálogo `boss_phase` tocado **uma vez** quando o chefe entra no marcador, nunca depois de uma morte do jogador nem em revanche; hoje o Eco da Voz, `dlg_m4_echo`) e `defeat_dialogue_id` (tocado uma vez ao vencer a luta fora de revanche, **antes** de o próximo chefe da cadeia `succeeded_by` nascer; hoje Kauê, `dlg_m8_fall`). Os dois são opcionais; o `EnemyBehaviorCatalog.Build` recusa (`ContentValidationException`) id que não exista, que não seja `boss_phase` ou que não pertença a uma missão com objetivo `boss` desse inimigo.
  - raiz (V56): `light_phase_lead_ratio` (0–0,5) — com o chefe dentro da luz carregada pelo jogador (§8.10), todo limiar posterior sobe essa fração; a carga recusa um limiar + antecipação ≥ 1 (a luz nunca pula a primeira forma), uma antecipação sem fase seguinte e dois limiares seguidos que não distam mais que a antecipação (senão, logo depois de uma troca, o portão seguinte poderia ficar acima da vida; revisão R4-A N3).
  - A troca de fase é por **limiar de vida** (mais a antecipação da luz), checada a cada passo por `BossPhaseMachine.EvaluateHealth`, **uma fase por avaliação** e sempre na ordem (V62): a próxima fase com limiar entra quando a vida chega à vida de entrada dela (limiar + antecipação corrente, × vida máxima) **ou** quando a vida repousa no piso do portão (abaixo) — assim um golpe parado no portão com a luz entra na forma mesmo que o chefe saia da luz antes da avaliação (revisão R4-A S1). A troca publica `BossPhaseChanged`, mostra o aviso e invoca os *adds*. Fases sem limiar só entram por evento de roteiro (`ForcePhase`, só para a frente) e nunca pela vida.
  - **Portão de vida (V62, "o dano que passa do limiar se perde: cada forma sempre aparece"):** `BossPhaseMachine.GateHealth` põe em `HealthComponent.DamageFloor` a vida de entrada da **próxima fase com limiar**, com a antecipação da luz do momento; o `CombatResolver` nunca leva a vida abaixo desse piso (etapa 7, §8.12), então o excedente de um golpe grande se perde e o `DamageApplied` informa só o que o golpe tirou. A sessão chama `GateHealth` ao criar o chefe (os golpes do jogador do mesmo passo resolvem antes do primeiro passo do chefe) e o `EvaluateHealth` o move depois de cada avaliação. Um piso que a luz ergue acima da vida atual segura todo dano até a forma trocar, na avaliação seguinte. Só a **última** fase com limiar fica sem piso, então só ela pode cair; fases de roteiro não têm portão. Um golpe parado no portão ainda empurra o chefe fora da janela de `knockback_immunity`; um golpe que o portão segura inteiro não mostra o brilho de escudo, e sim o pulso próprio "a forma resiste" (V81): o `DamageApplied` traz `HeldByHealthGate` e o `FeedbackDirector` emite `ParticleSystem.EmitGateResist` (anel escuro que se fecha e partículas puxadas para dentro, sem flash branco, sem texto).
  - **M4:** `voice_echo` em 2 fases (50% com 3 projéteis de névoa e 2 *Vultos-Tocados*).
  - **M8 (V56/PI-5):** `master_kaue` (fases a 100% e 45%) → `void_anhanga`, cujas formas 2A (`jaguar_shadow`, `faceless_mother`, `cloaked_man`) e 2B (`dead_lights`) entram a **100% / 75% / 50% / 25%** de vida (PROVISIONAL, *playtest*), com `light_phase_lead_ratio` = 0,10: a luz da Lanterna de Copaíba sobre o chefe adianta cada troca em 10% de vida, e o portão de vida (V62) faz as quatro formas aparecerem sempre, na ordem. As duas últimas formas mantêm o enfurecimento antigo da fase 2 (`aggression_mult` 1,35). Na 2A, o Anhangá deixa poças de seiva-ácida enquanto anda; contato aplica Seiva-Ácida por 0,5 s, com 5 de dano a cada 0,25 s. Também prepara uma explosão radial de espinhos telegrafada antes do impacto. Os valores da seiva e dos espinhos em `012_enemies.sql` são PROVISIONAL e precisam de *playtest*. A folha da 2A agora contém `patrol` (seis quadros com tentáculos alternando o apoio) e `attack` (seis quadros de recuo e avanço dos galhos; o evento `impact` coincide com o fim do aviso radial). `EnemyView` reproduz o ataque durante a contagem de espinhos e ajusta a velocidade ao windup configurado. As formas de medo, a transição e a forma 2B ainda não têm mudança visual; folhas adicionais seguem pendentes em `GDD_ASSETS.json`. A sequência Kauê → Anhangá é dada pelos dois objetivos `boss` seguidos da M8 (`m8_obj2`, `m8_obj3`); `succeeded_by` só é validado contra o bestiário. Ataques próprios de Kauê e do Anhangá em 2B continuam na PI-5.
- **Pacote de habilidades de NPC (V51, `Core/Abilities/Npc`):** arquétipos de habilidade de inimigo (*Strategy* + *Registry*, como as habilidades do jogador), configurados por inimigo em `behavior_json.abilities` = lista de `{ "id": <arquétipo>, …chaves do arquétipo }`.
  - `NpcAbilityRegistry.CreateDefault` registra os arquétipos (um `id` repetido lança `ArgumentException`). `NpcAbilityCatalog.Build` lê todas as listas uma vez, no construtor do `RpgSessionController`, junto com o log: `id` desconhecido, chave sobrando ou `id` repetido no mesmo inimigo lançam em modo estrito; em modo tolerante as habilidades desse inimigo são desligadas e registradas.
  - **Modelo de passo (V70):** `NpcAbilityDirector` guarda um conjunto vivo por ator (criado na primeira vez que o inimigo é avançado e preso fracamente ao ator: um inimigo que renasce é um ator novo e começa do zero) e avança **todo inimigo vivo e ativo** a cada passo, em `UpdateEnemies`, logo depois dos status do inimigo e antes da visão (§6.2). Cada habilidade recebe a situação do inimigo nesse passo (`NpcAbilitySituation`: estado da FSM; se ele conhece um alvo, por ver ou por provocação; se é *Breu*; e a presa — o jogador vivo, fora da sequência de morte e não invisível, senão nula) e **decide quando o próprio relógio corre**: `knockback_immunity` só com o inimigo **engajado** (`Chase`, `Attack`, `Recover`; patrulha, alerta e retorno param o relógio); `voice_lure` só com o inimigo **sem alvo no *Breu*** (`IsUnaware`: `Idle`, `Patrol` ou `Alert` sem alvo conhecido; `Return` fica de fora, confirmado na V79).
  - O que uma habilidade faz cai no próprio ator (status) ou no barramento; a sessão só aplica os sinais devolvidos (`NpcAbilitySignals`). `RevealsPrey`: o inimigo nota a presa na hora, como um golpe faria (§8.10: `AwarenessMeter.Alarm` e provocação a partir da posição do jogador por `enemy_provoked_memory_s`).
  - Perguntas de chão vão pela sonda `INpcAbilityWorld` (`FurthestWalkablePoint`: o ponto mais distante em linha reta sobre células caminháveis da grade de navegação dos inimigos comuns, na altura do terreno; nula nos testes sem mundo, que usam a linha reta na altura do inimigo).
  - `SpendStrikeMultiplier(atacante, alvo)`: multiplicador do golpe básico do inimigo, que gasta a emboscada (§8.12).
  - `knockback_immunity` (V51; chaves `interval_s` e `duration_s`, com `duration_s` < `interval_s`): a cada `interval_s` de combate o inimigo recebe `KnockbackImmune` por `duration_s` e publica `NpcAbilityActivated`. Os 3 chefes usam 15 s / 5 s; o intervalo é PROVISIONAL (o dono não deu o número). Sinal visual: aura de "enraizado" do `ActorStatusVfx` enquanto o status dura (lida do próprio status). Fora da janela o chefe é empurrado normalmente.
  - `voice_lure`, "Isca de voz" (V70, só no `hungry_echo`): no *Breu*, enquanto o *Eco-Faminto* está parado ou patrulhando sem ter achado ninguém (`Idle`/`Patrol`; `Alert` e `Return` não contam) e o jogador está a até `hearing_radius_m`, a cada `interval_s` (de início a início; uma isca vencida espera um jogador ao alcance) ele lança a voz por `lure_duration_s` de um ponto a `lure_offset_m` na direção do jogador (nunca além dele, mantido em chão caminhável pela sonda com linha livre a partir do inimigo; sem isca se o deslocamento ficar abaixo de 0,25 m). O ponto guarda esse deslocamento em relação ao inimigo enquanto ele anda e é reajustado a cada passo contra obstáculos (`VoiceLureStarted`). A isca não começa com o jogador já dentro do anel de gatilho. Um jogador a até `trigger_radius_m` da voz, com linha livre até ela e diferença de altura até `enemy_melee_height_tolerance_m`, **dispara** a isca (nunca através de parede nem de uma ponte acima): o inimigo o nota na hora (`RevealsPrey`, §8.10) e recebe `Ambush` por `ambush_window_s` com magnitude `ambush_damage_mult`, gasto pelo próximo golpe básico (§8.12, `AmbushStruck`). Ficar ciente de um alvo, ser provocado ou o fim do *Breu* calam a voz na hora; o relógio pausa até o inimigo voltar a estar sem alvo no *Breu* (`VoiceLureEnded`: `Sprung`, `Expired` ou `Interrupted`).
    - Chaves, todas obrigatórias e PROVISIONAL (V65, números do `012_enemies.sql`): `interval_s` 9,0 (≥ 0,1); `lure_duration_s` 3,0 (≥ 0,1 e < `interval_s`); `lure_offset_m` 4,0 (≥ 0,25); `hearing_radius_m` 18,0 (≥ 0,1 e > `lure_offset_m` + `trigger_radius_m`, ou nenhum jogador poderia ser atraído); `trigger_radius_m` 3,0 (≥ 0,1); `ambush_window_s` 2,0 (≥ 0,1); `ambush_damage_mult` 1,5 (≥ 1).
    - Sinais: anéis de ondulação no ar onde a voz está e lampejo do golpe de emboscada (`VoiceLureVfx`, §8.26); som `enemy.echo.voice_lure`, provisório até o pedido de áudio ser aprovado (§8.24).
    - **Palco na campanha (V78):** (1) na M6, as ondas de defesa trazem o Eco **sem provocação** (`world_behavior_json.unprovoked_enemies` do `m6_obj2`, lido pelo `MissionWorldBindings` no `DefenseWorldBinding.UnprovokedEnemyIds`): ele chega sem alvo e pode chamar o jogador para longe da fogueira; os outros da onda continuam provocados. (2) Dois spawners noturnos de `hungry_echo` no *Igapó das Estações* (`igapo_night_echoes_south` e `_east`), vazios até a M6 começar (`from_mission_id` = `m6_dark_night`, §8.20.6): o roteiro apresenta o Eco na M6. A M7 continua com os Ecos já provocados (é uma emboscada).
- **Morte do jogador (V13):** chefes e encontros de missão voltam com a vida cheia; os *adds* invocados por fase de chefe (registrados por chefe) e os projéteis em voo somem (§8.17).
- *Behavior Trees* e GOAP: **NÃO RECOMENDADO** na v1. A expressividade adicional não compensa a complexidade com 5 arquétipos e 3 chefes.
- **Contrato:** a FSM não usa interface de estado; o contexto (`EnemyBrainContext`) traz percepção, navegação e alvo, e o estado corrente é `CurrentStateId`.
```csharp
public sealed class EnemyStateMachine
{
    public EnemyBrainContext Context { get; }
    public EnemyStateId CurrentStateId { get; }   // Idle, Patrol, Alert, Chase, Attack, Recover, Return, Dead
    public void Update(float dt);
    public void Provoke(Vector3 attackerPosition, float memorySeconds);
    public void ClearProvocation();
}
```
- **Testes:** tabelas de transição por arquétipo (estado, estímulo) → próximo estado; transições de fase do chefe por limiar exato de vida (`EnemyAiTests`, `ProgressionMissionsAndAiTests`); portão de vida — golpe enorme parado na próxima forma, formas em ordem e só a última cai, portões a 85/60/35 com a luz, golpe parado no portão da luz que entra na forma fora da luz, fases de roteiro sem portão, uma forma por avaliação (`Core.Tests/BossHealthGateTests`); habilidades de NPC (`NpcAbilityTests`); isca de voz — cadência, só sem alvo no *Breu* e com o jogador ao alcance, voz que acompanha o Eco em chão caminhável, emboscada só na janela e aplicada uma vez pelo `CombatResolver` (`Core.Tests/VoiceLureAbilityTests`); a isca com o conteúdo real, de noite e nunca de dia, ondulação, lampejo e *cue* (`Content.Tests/VoiceLureContentTests`); leitura estrita de todo `behavior_json` (`EnemyContentTests`); regras da sessão — *adds* na derrota, luz que adianta a forma, perigo noturno no alcance e nunca no dano, tempo do corpo (`EnemySessionBehaviourTests`); dados de chefe e cadeia da M8 (`NavigationContentTests`).

### 8.14 Inventário, equipamento e durabilidade — `Core/Inventory`
- `Bag`: vetor de 20 slots (`bag_slot ∈ [0,19]`), cada um vazio ou com `ItemStack(itemId, quantity, durability)`.
- `Equipment`: 3 slots (`weapon`, `outfit`, `talisman`). Uma Empunhadura com `items.required_class_id` só entra no perfil daquele caminho (`EquipmentRules.IsWearableBy`, D30); a *Lança dos Antigos* não tem caminho. `TryEquipDirect` (arma inicial e carga do save) não aplica a regra; o jogador equipa por `TryEquipFromBag`, que aplica.
- `ToolBelt`: ferramentas desbloqueadas.
- **Extratos e atalhos:** a cura gradual dos extratos (P27/P28) é um status `HealHealthOverTime`/`HealSapOverTime` de 3 s, não um laço no inventário. `ConsumableService` aplica o consumo e um `ConsumableCooldown` **único e compartilhado** (`extract_cooldown_s` = 3,0 s, provisório, V04) bloqueia qualquer consumível — *Extrato de Sangue-de-Dragão* e *Caldo de Guaraná* — pelo atalho ou pelo Bornal, para que duas curas graduais nunca corram em paralelo. Os atalhos Q/R procuram o item cujo `effect_json` tem `quick_slot` = `health`/`sap` (`ItemEffectCatalog.QuickSlotItem`, sem ID no código). Enquanto a recarga corre, a célula Q da HUD escurece de baixo para cima e mostra os segundos restantes, e tentar beber um extrato pelo atalho ou pelo Bornal mostra `ui.toast.extract_cooldown` com o tempo que falta (V04).
- Regras formais na §10.

### 8.15 Progressão — `Core/Progression`
Tudo em `ProgressionSystem.cs`:
- `PlayerProgressionState`: nível, XP, pontos livres, classe e nós desbloqueados.
- `LevelingService`: curva de `level_progression` (1..15). Ao cruzar `required_total_xp`, concede `attribute_points_gained` (2 por Grau) e `skill_points_gained`. **Pontos de habilidade (V61):** 1 ponto em cada Grau par (2, 4, …, 14 = 7 pontos) e nenhum nos ímpares, porque as *Raízes do Caminho* só oferecem escolha nos Graus pares; com o +1 da Maestria do mesmo elemento (R-8) são 8 pontos para as 7 escolhas (6 × 1 + o ápice do Grau 14, que custa 2). Não sobra ponto. A campanha (~Grau 10) dá 5 pontos, 6 com a Maestria.
- Distribuição manual de atributos (P22) feita pelos comandos de tela (`RpgSessionController.UiCommands`).
- `SkillTreeService`: grafo de nós por classe com exclusividade de ramo por Grau (R-6). Desde a V61 todo nó tem a raiz da classe como pai (D3), então nenhum Grau trava a escolha de outro, e os lados `left`/`right` não têm significado fixo (D11). Desbloquear desconta `skill_tree_nodes.point_cost` (1; 2 no ápice do Grau 14); sem ponto nenhum a recusa é `no_skill_points`, com pontos mas menos que o custo é `insufficient_skill_points`. A exclusividade é checada antes dos pontos, então a tela marca o outro galho de um Grau já escolhido mesmo sem ponto livre. A raiz (Grau 1) é dada ao escolher o caminho no Totem (`GrantStartingRootNode`) e vai para o slot 1 da hotbar.
- `RespecService`: *Rito da Muda* (R-7). Devolve os atributos distribuídos e a **soma dos `point_cost`** dos nós desbloqueados (raiz incluída; um nó salvo que não existe mais no conteúdo conta 1), limpa a árvore e mantém as habilidades que não vêm da árvore (Dádivas, Maestrias) e os slots da hotbar delas. Saves de desenvolvimento anteriores à V61 guardam os pontos extras que já tinham: não há migração (aceito pelo dono, V72).
- `VillageGiftService`: Dádiva × Maestria (R-8).

### 8.16 Economia — `Core/Economy`
- `Wallet`: Âmbar, inteiro não negativo.
- `ShopService`: compra e venda com preço `price_override ?? buy_price_amber`, desbloqueio por missão e estoque limitado (R-9). Operações são **transacionais em memória**: validam todas as pré-condições antes de mutar qualquer estado.
- **Venda (V05):** todo item com `sell_price_amber` > 0 pode ser vendido, inclusive a arma inicial. As 5 armas de caminho ficam na Cabana da Aldeia da Onça (`shop_jaguar_village`) com estoque ilimitado, e cada caminho só vê a sua, então a arma vendida sempre pode ser comprada de volta.
- **Reposição:** vender um item de estoque limitado devolve uma unidade ao estoque **só na Cabana que o lista** (`ShopState.RecordSale`, sem passar do limite). Vendido em outra Cabana, não volta (ex.: *Malho de Basalto*, 1 unidade em `shop_water_quarry`).

### 8.17 Missões — `Core/Missions`
- **Estado de missão:** `locked → available → active → completed` (`MissionStatus`, espelha `player_mission_progress.status`).
  - `available` quando `prerequisite_mission_id` está concluída;
  - `active` ao interagir com o `giver_npc_id` (`TryStartMission`);
  - `completed` quando todos os objetivos estão concluídos: `CompleteMission` grava o estado, abre a zona (`RootSealSet.UnlockZone`, R-10), publica `MissionCompleted` e libera as missões seguintes.
- **Objetivos sequenciais:** o objetivo `k` só fica ativo depois do `k−1` (`step_order`).
- **Estratégia por tipo — tudo no Core:** `ObjectiveHandlerRegistry.CreateDefault(ObjectiveGoals)` tem um `IObjectiveHandler` para cada um dos 10 tipos: `TargetCountObjectiveHandler` (`talk`, `choose_class`, `eliminate`, `collect`, `boss`), `ReachObjectiveHandler`, `StealthObjectiveHandler` (recusa gatilho com alarme), `EscortObjectiveHandler` (exige o alvo certo), `PuzzleObjectiveHandler` (cada pedra-selo do *puzzle* conta uma vez, e só alinhada por quem está ao lado dela: pedra de outro *puzzle*, pedra já contada ou relato de longe não contam) e `DefenseObjectiveHandler` (cada relato de onda vencida vale exatamente uma onda; conclui em `required_count` ondas). Nenhuma regra de conclusão fica no cliente.
- **Gatilhos:** o `MissionRunner` assina `ActorKilled` (→ `boss` ou `eliminate`), `ItemCollected` (→ `collect`) e `DialogueFinished` (→ `talk`). O `RpgSessionController.Missions` monta o conteúdo de mundo de cada objetivo e envia os demais gatilhos (`MissionTrigger`): posição do jogador (`reach`, `stealth` com alarme), onda concluída (`defend`), pedra alinhada (`puzzle`), posição do aliado (`escort`) e classe escolhida no Totem (`choose_class`). Uma onda de defesa nasce do elenco do vínculo quando `ObjectiveGoals.IsWithinActivation` diz que o jogador está no ponto defendido.
- **Reconciliação (`ObjectiveStateProbe`):** para tipos que têm estado real fora do contador — `choose_class` (a classe já foi escolhida) e `collect` (`Bag.CountOf` do item) —, `MissionRunner.ReconcileMission` sobe o objetivo corrente até o que já está satisfeito, publica `ObjectiveUpdated` e segue para o próximo (pode concluir a missão). Roda ao iniciar a missão, depois de cada objetivo concluído e ao carregar o save (`ReconcileActiveMissions`). Assim um item de missão já no Bornal conta para o `collect`.
- **Alvos de posição (`ObjectiveGoals`):** raios `objective_reach_radius_m` (3,2), `objective_stealth_goal_radius_m` (4,6), `objective_escort_arrival_radius_m` (12) e `objective_puzzle_align_radius_m` (3,0; também é o raio de interação da pedra-selo); ondas de defesa e encontros no marcador começam a `objective_encounter_activation_radius_m`. O alvo vem do `MissionWorldBindings`; sem os vínculos do mapa (testes de domínio, ferramentas) só `reach` e `stealth` caem em `marker_world_x/z`, e escolta, *puzzle* e encontros ficam sem alvo.
- **Orientação do objetivo (`ObjectiveGuidance`):** o `world_behavior_json` do objetivo diz o que o morador da missão fala sobre ele: `reminder_dialogue` é a fala quando o jogador pergunta de novo enquanto o objetivo é o corrente, e `reminder_on_start: true` também a toca assim que o objetivo vira o corrente porque o anterior concluiu — por gatilho ou por reconciliação de algo feito fora de ordem (`MissionRunner.TryTakeDueGuidance`; M1, "Diálogo Pós-Totem"). O vínculo é dado, validado ao montar a sessão (o diálogo existe, tem falas e é da missão do objetivo), e substitui a antiga convenção de nome `dlg_remind_<objetivo>`.
- **Vínculos de objetivos com o mundo:** `MissionWorldBindings` valida antes da sessão os marcadores de escolta e de chefes com `spawn_on_objective` em `enemies.behavior_json`. A escolta começa no marcador e termina na colocação do morador responsável pela missão; seu elenco vem de `world_behavior_json.enemies`. `world_behavior_json` também descreve o elenco da defesa, habilita encontros de abate no marcador (`spawn_at_marker`) e sinaliza falas que só podem iniciar ali (`interact_at_marker`). Uma onda concluída incrementa o objetivo e permanece no save; a onda em curso recomeça ao carregar. O objetivo `puzzle` usa `target_id` como ID do asset das peças em sua zona e exige nomes únicos e quantidade igual a `required_count`.
- **Relógio de missão (`MissionClock`, V03/V55/V103):** o **relógio do mundo nunca é parado nem movido por missão**, para que o mesmo mundo sirva a um jogador hoje e a vários online amanhã. Uma missão ativa com `forced_time_of_day` impõe esse período **só à visão do próprio jogador e às regras do encontro** (`TimeOfDayRequest.LocalAt`). `TimeOfDay` guarda dois relógios: o **do mundo** (`WorldHours`, sempre corre; é o que o save grava, `session.time_of_day_hours`) e o **da visão** (`Hours`, o que a iluminação mostra). A visão viaja só para a frente até a hora do período, a `time_of_day_local_blend_hours_per_s` (4 h de relógio por segundo, `balance_constants`), e fica lá; `GameplayHours` já vale a hora do período no mesmo instante, e é ela que `RpgSessionController.EvaluateBreu` lê (inimigos noturnos, percepção). A imposição termina quando conclui o **único** objetivo cujo `world_behavior_json` tem `"time_on_complete": "<período>"`: a visão passa por esse período (`LocalThenWorld`, o amanhecer do M6) e volta a seguir o relógio do mundo. Sem esse objetivo, o período dura a missão inteira e a visão volta ao mundo ao fim dela (`FollowWorld`). Horas dos períodos em `balance_constants` (`time_of_day_<período>_hour`: day 10,5; dawn 6,0; dusk 19,5; night 23,0; mist 7,5; storm 15,5). O período é derivado só do progresso da missão (nada vai para o save) e é reaplicado ao renascer e ao carregar. Hoje só `m6_obj2` tem `time_on_complete` (`dawn`); M1–M5, M7 e M8 mantêm o período a missão inteira. Fora do escopo desta decisão: no online, o servidor decidirá os inimigos noturnos do encontro por instância, sem ler o relógio do mundo. DEBUG: `AMAZONIA_DEBUG_TOD` ignora os períodos de missão.
- **Morte do jogador durante uma missão (V02, V13):** ao morrer, a escolta para (o NPC deixa de seguir), os caçadores vivos e seus projéteis somem e as ondas de caçadores param (elas só nascem enquanto a escolta segue). Ao renascer, o NPC volta ao ponto inicial com a vida cheia, a onda de defesa recomeça, todo chefe vivo é removido junto com os *adds* que ele invocou por fase (registrados por chefe) e renasce com a vida cheia na primeira fase, sem repetir o aviso de entrada (o do objetivo, no marcador), e os grupos de encontro no marcador são refeitos com a vida cheia, mantendo os abates já contados. A trava do relógio de missão é reaplicada. Se o próprio NPC escoltado morre, a missão recomeça (`RestartActiveMission`).
- **Incumbência falha (V97):** se o aliado escoltado morre, `MissionRunner.FailMission` reinicia a missão desde o primeiro objetivo e a marca como falha (`IsFailed`, salva em `player_mission_progress.failed`, v8). O jogador **não** é teleportado. A marca sai quando um objetivo dela volta a ser concluído (`MissionRetried`); só então os inimigos do mundo renascem. O Quadro de Incumbências (J) mostra um X vermelho, *Falhou* e quem procurar.
- **Última missão e epílogo (V115):** a última missão da campanha é **derivada dos dados** (`CampaignStart.FinalMission`: a missão da história de maior `sequence_order`; nenhum id de missão no código). Ao concluí-la, `OnMissionCompleted` arma uma contagem de `epilogue_delay_s` (4,0 s, PROVISIONAL, em `balance_constants`); `RpgSessionController.TickEpilogueDue` devolve verdadeiro uma só vez e a `GameplayScene` empilha a `EpilogueScene`. Nunca dispara ao carregar um save já concluído, numa revanche ou duas vezes. Resto conhecido: os literais `master_kaue`/`void_anhanga` em `UpdateBossArenas`; o estado "epílogo já visto" não é salvo (sair em ~4 s depois da última morte perde o epílogo).
- **Efeitos da conclusão:** recompensas (`reward_xp`, `reward_amber`, `reward_item_id`, `reward_skill_id`; item sem espaço no Bornal fica pendente e é entregue depois), desbloqueio de zona (`unlocks_zone_id`, R-10) e respawn de inimigos ao iniciar a próxima missão (P39).
- **I-12:** nenhum código fora de `Missions/` compara `missionId` com um literal. Comportamentos de roteiro (confissão da M8, ecos de Yara) são dados (`dialogues.trigger_type`) mais handlers genéricos.
- **Testes:** `Core.Tests/MissionObjectiveFlowTests` e `MissionGuidanceAndHandlerTests`; as regras de missão do cliente, com o banco real, em `Content.Tests/SessionMissionRulesTests` (caçadores só com a escolta seguindo, escolta e ondas na morte, chefe e encontros de volta com a vida cheia, trava do relógio reaplicada ao renascer e ao carregar, fala pós-Totem mesmo fora de ordem, lembretes vindos dos dados, pedras-selo e ondas de defesa).

### 8.18 Diálogo — `Core/Dialogue`
- `DialogueRunner` percorre `dialogue_lines` por `line_order` e expõe `CurrentLine(speaker, mood, textKey, voiceCue)`.
- **`boss_phase` (V115):** diálogos desse tipo são consumidos pelas chaves opcionais `intro_dialogue_id` e `defeat_dialogue_id` do `behavior_json` do chefe (§8.13), não pelo mapa. `DialogueRunner.Dismiss(events)` (Esc) conclui uma cena de chefe sem repetir as falas e mantém a pista do diário; qualquer outro diálogo só é cancelado. Linha com `speaker_npc_id` nulo é **narração**: desenhada sem nome nem divisor. `MissionWorldBindings` usa a primeira linha que tem orador como falante do marcador.
- Ao final publica `DialogueFinished(dialogueId)`. Se `journal_entry_text` existir, a pista é registrada em `player_discovered_clues`.
- O protagonista não fala (P12): não existe `speaker` para ele.
- **Entrada do diálogo (V52, V63) — `Client/Scenes/Gameplay/DialogueInputGate`:** a regra de entrada do modal de diálogo tem um dono só, lido pelo `RpgHudOverlay` (o único lugar que trata a entrada do diálogo). Esc (`Cancel`) fecha na hora, sempre. Enter ou Space (`MenuConfirm`), a tecla de interagir (`Interact`) e o clique (`Attack`) avançam a fala — ou terminam o diálogo depois da última —, **exceto** durante `dialogue_advance_grace_s` (0,30 s, PROVISIONAL) de tempo real depois que um diálogo abre, seja o que for que o abriu (objetivo, conversa, Rastro de Medo): um Space apertado para saltar ou uma tecla de interagir apertada duas vezes nunca pula uma fala não vista.
  - A carência recomeça a cada diálogo aberto (`DialogueRunner.StartCount`), não a cada fala; o primeiro quadro de um diálogo novo nunca avança.
  - Conta o tempo real (sem escala nem hit-stop), no máximo 0,1 s por quadro (`MaxGraceStepSeconds`), para um quadro travado (um retrato carregando) não gastar a carência de uma vez.
  - Só toques novos contam: uma tecla segurada desde antes de o diálogo abrir nunca o avança.
  - Testes: `Client.Tests/DialogueInputGateTests` (Space no primeiro quadro e na carência, Space depois dela, Esc na carência, tecla segurada, carência por diálogo e não por fala, quadro travado, valor lido de `balance_constants`).
- **Conversas regionais:** diálogos `npc_ambient` com `mission_id IS NULL` são falas livres de moradores, associadas pelo `speaker_npc_id`. Ao interagir, a fala de objetivo, incumbência disponível, lembrete ou abertura da missão ativa tem prioridade; caso nenhuma se aplique àquele morador, o controlador oferece sua conversa regional. Elas podem ser repetidas, não alteram progresso nem registram pista.

### 8.19 Persistência do save — `Infrastructure/Sqlite/SqliteSaveRepository`
- **Arquivo:** `saves/save_profiles.db` em `AppPaths.UserDataRoot` — **um único arquivo** para os 3 perfis (D4). O arquivo nunca fica ao lado do executável.
- **Configuração da conexão:** `PRAGMA foreign_keys = ON; journal_mode = DELETE; synchronous = FULL`. O *rollback journal* com `FULL` garante atomicidade e durabilidade a falhas de energia sem os arquivos auxiliares do WAL. Um lock (`_fileGate`) serializa o acesso ao arquivo. Abrir (e atualizar) o arquivo espera no máximo **2 s** por um lock de outro processo (`OpenBusyTimeoutSeconds`), porque roda na thread do jogo no boot e a cada nova tentativa de Jogar; leituras e gravações mantêm o padrão de 30 s.
- **Esquema vindo do documento (V32):** a Parte 2 de `docs/database_schema.sql` é compilada na `Infrastructure` como recurso embutido. `SchemaBootstrap.SplitSchemaSql` separa as partes pelos marcadores `-- PART 2: PLAYER SAVE DATABASE` e `-- INDEXES` (cada índice vai para a parte da sua tabela), e `SaveSchemaSql` é exatamente o que um arquivo novo recebe. Não há cópia do esquema em C#: editar a Parte 2 muda o jogo.
- **Versionamento e migrações (V33):** `PRAGMA user_version` = versão do esquema de save; hoje **v7** (`SchemaBootstrap.CurrentSaveSchemaVersion`). `Infrastructure/Sqlite/SaveSchemaMigrations` é uma lista ordenada de passos, **um por versão**, todos executados numa única transação seguida do carimbo da versão nova (falha = arquivo intocado):
  - v2→v3: `player_collected_pickups` (D28);
  - v3→v4: `player_aligned_seal_stones` (pedras do *puzzle*);
  - v4→v5: `player_pending_mission_rewards` (recompensas aguardando espaço no Bornal);
  - v5→v6 (V31): colunas `save_profiles.season_normalized_year` e `last_ash_rite_played_sec`; remove as colunas que só recebiam constante ou nunca eram lidas (`player_mission_progress.started_at_sec`/`completed_at_sec`, `player_tools.is_equipped_quick`, `player_unlocked_zones.unlocked_at_sec`, `player_discovered_campfires.discovered_at_sec`, `player_discovered_clues.discovered_at_sec`);
  - v6→v7 (V58): `player_unlocked_skills.hotbar_slot` passa a `CHECK (hotbar_slot IS NULL OR hotbar_slot BETWEEN 1 AND 4)`. Como o SQLite não muda um `CHECK` no lugar, a tabela é refeita (renomeada para `_v6`, recriada com o nome final para o `CREATE` guardado bater com a Parte 2, copiada e apagada); uma habilidade nos slots 5/6 vai para o primeiro slot livre 1..4 do perfil (o 5 antes do 6), ou sai da hotbar se não houver slot livre.
  - **Política:** um passo publicado é história congelada e nunca é editado. Mudar o esquema = editar a Parte 2 (o que um arquivo novo recebe), acrescentar **um** passo que leva a versão anterior exatamente a esse layout, subir `CurrentSaveSchemaVersion` e acrescentar a *fixture* da versão anterior em `Infrastructure.Tests/Fixtures/`. Colunas novas entram no fim da tabela. A versão 0 (arquivo novo) recebe a Parte 2 inteira; a versão 1 e versões mais novas que o build são recusadas com `InvalidDataException` e o arquivo é preservado.
  - **Cópia de segurança:** um passo que apaga coluna ou tabela ou reescreve valores salvos é marcado `RemovesData` (hoje v5→v6 e v6→v7). Antes de uma atualização que passa por um deles, o repositório copia o arquivo para `save_profiles.db.v{N}.bak` (N = versão de origem), sob um lock compartilhado, lendo o arquivo vivo com `FileShare.ReadWrite` (o SQLite o mantém aberto para escrita, o que o Windows recusaria) e gravando a cópia nova com `flush` para o disco antes do passo. Uma cópia existente nunca é sobrescrita: com os mesmos bytes ela vale como a cópia; senão a nova ganha `-n`. Falha na cópia interrompe a atualização (falha de armazenamento, arquivo intacto).
  - **Falha de atualização não é corrupção:** o arquivo passou no `integrity_check` antes, e os passos rodam numa transação só. Um erro SQLite passageiro (sem permissão, ocupado, travado, sem memória, somente leitura, E/S, disco cheio, não abre) vira `SaveStorageException`; qualquer outra falha de passo vira `InvalidDataException` (este build não converte o arquivo). Nos dois casos o arquivo fica intacto e nunca vai para a quarentena.
- **Operações (`ISaveRepository`):**

| Operação | Gatilho | Semântica |
|---|---|---|
| `CreateProfile(snapshot)` | Primeiro save do slot (A-8) | `INSERT` do perfil completo em uma transação |
| `SaveSnapshot(snapshot)` | Todo save seguinte (gatilhos abaixo) | Uma transação: `UPDATE save_profiles` + substituição das tabelas filhas do slot (`DELETE` + `INSERT`; n < 100 linhas, O(n)) |
| `Load(slot)` | Continuar | `PRAGMA integrity_check` → leitura → `SessionSnapshot` |
| `ListSlots()` / `SlotExists(slot)` | Tela de perfis | Resumo dos 3 slots |
| `DeleteSlot(slot)` | Apagar perfil (com confirmação) | `DELETE FROM save_profiles`; filhas por `ON DELETE CASCADE` |

- **Arquivo corrompido (V29):** é corrupção quando o `integrity_check` (feito ao abrir e a cada `Load`) não devolve `ok` ou o SQLite responde `SQLITE_CORRUPT` (11) ou `SQLITE_NOTADB` (26). O arquivo vai para **quarentena**: é renomeado para `save_profiles.db.corrupt-<aaaaMMdd'T'HHmmss'Z'>` (UTC, com `-n` se repetir; o *journal* junto), um arquivo limpo é criado e a tela de perfis avisa (`ui.profiles.save_recovered`). Se a corrupção aparece durante uma gravação, o snapshot é regravado no arquivo novo. Arquivo **travado**, sem permissão ou com falha de disco **não** é corrupção: o arquivo fica intacto e o repositório lança `SaveStorageException` (perfis: `ui.profiles.save_read_failed`; no boot: `ui.menu.save_unavailable`). Depois de uma falha de armazenamento no boot, cada clique em Jogar tenta abrir o repositório de novo (`GameHost.RetryOpenSaveRepository`), então o jogo volta a funcionar quando o arquivo é liberado, como o texto promete. Versão incompatível: `ui.menu.save_format_unsupported` (não tenta de novo).
- **Padrões:** *Repository* + *Unit of Work* (uma transação por operação) + *Memento* (`SessionSnapshot` é a cópia imutável do estado do perfil; a sessão nunca é serializada diretamente).
- **Ponto único de save (D38):** todo save passa por `Core/Session/SaveService` (`Save(trigger)` síncrono; `SaveInBackground(trigger)` captura na thread principal e grava numa `Task`; `Tick(dt, canSaveNow)` para o save por tempo). Gatilhos: `SaveTrigger { Campfire, SessionEnd, Interval, Respawn }`; resultado: `SaveResult { Created, Updated, Skipped, Failed }`. A classe captura o `SessionSnapshot` (nulo antes da escolha de classe = `Skipped`), chama `CreateProfile` no primeiro save do slot e `SaveSnapshot` nos seguintes, e transforma qualquer falha de gravação em `Failed` registrado em log, sem derrubar o jogo. Um lock único (`_writeGate`) serializa as gravações (§6.4). Sessões descartáveis (`AutomaticSaves = false`) só aceitam `Campfire`.
- **Salvar na fogueira (P41, V01):** descansar na Fogueira de Pedra (modal da fogueira) ou apertar **F5** (`QuickSave`) salva **somente perto de uma Fogueira de Pedra** (raio de interação de 2,6 m). Longe dela, F5 mostra `ui.toast.save_needs_campfire`. Ao salvar: Vitalidade e Seiva cheias, a fogueira vira a fogueira ativa, entra nas descobertas e define o ponto de renascer, e `Save(SaveTrigger.Campfire)` grava.
- **Fim de sessão (D38, V34):** `GameHost.OnExiting` encerra as cenas antes da desmontagem, e `GameplayScene.Exit` chama `Save(SaveTrigger.SessionEnd)`. Fechar a janela e Alt+F4 bastam (V34); os sinais `SIGTERM`, `SIGINT` e `SIGHUP` (desligar, sair da sessão, terminal fechado, Ctrl+C) viram um fechamento normal na thread do jogo. A sessão `AMAZONIA_DEBUG_START=gameplay` não salva ao fechar.
- **Save automático por tempo (D39):** `SaveService.Tick(dt)` roda a cada passo da sessão. Ao completar `autosave_interval_s` (60 s) de jogo, captura e grava em segundo plano (§6.4). Durante a sequência de morte o save espera. Qualquer save reinicia a contagem.
- **Retomada (D38):** ao carregar, o jogador volta à posição salva (`world_x`/`world_z`) e à hora do dia salva. Se a posição não vale mais no mapa (fora de toda região ou em água funda demais), volta ao lado da `last_campfire_id`. O ponto de renascer na morte continua sendo a fogueira.
- **Semântica de morte (P34, V30):** ao morrer, a penalidade de durabilidade (R-11) e o contador de mortes são aplicados na hora, em memória. Depois de `player_death_sequence_s` (2 s) o jogador renasce na fogueira ativa com Vitalidade e Seiva cheias, a zona corrente passa a ser a da fogueira (`CurrentZoneId`), os encontros de missão recomeçam (§8.17) e o **snapshot completo** é salvo logo em seguida (`SaveInBackground(SaveTrigger.Respawn)`), já com o jogador no ponto de renascer. Fechar o jogo durante a animação de morte grava o jogador já renascido e com a penalidade. Não existe mais a gravação parcial `PersistDeathPenalty`.
- **Campos do perfil (V31):** além do que já existia, o save guarda as fogueiras descobertas (`player_discovered_campfires`, entram ao descansar e voltam ao carregar), a posição no ano das cheias (`season_normalized_year`, `SeasonCycle.NormalizedYear`) e o último uso do Rito das Cinzas em segundos jogados (`last_ash_rite_played_sec`), para a recarga sobreviver ao recarregar. A hotbar fica em `player_unlocked_skills.hotbar_slot` (1-based).
- **Testes:** atomicidade (exceção no meio de `SaveSnapshot` faz rollback completo, NFR-8), ida e volta, migração de cada versão a partir das *fixtures* v2–v7 (incluindo a mudança dos slots 5/6 e a cópia `.v{N}.bak`), falha de atualização que nunca vai para a quarentena, quarentena e recuperação (`SaveFileRecoveryTests`), igualdade do esquema criado e do migrado comparando também o `CREATE` normalizado de cada tabela e índice, para pegar diferença de `CHECK` (`SaveSchemaMigrationTests`, `SchemaBootstrapTests`), nova tentativa de Jogar (`Client.Tests/MainMenuPlayRetryTests`) e confirmação de apagar perfil (`Client.Tests/ProfileDeleteConfirmationTests`). A cópia de segurança no Windows (arquivo aberto pelo SQLite) ainda precisa passar no CI `windows-latest` (PI-13).

### 8.20 Mundo contínuo — Tiled → runtime (D3 + D13)

#### 8.20.1 Topologia
O mundo é **uma única floresta contínua** (D13). As 7 zonas do GDD são **regiões** de um mesmo espaço de coordenadas, sem telas de carga entre elas. Para preservar a autoria paralela e evitar conflito de merge, cada região é um mapa Tiled independente. Um **arquivo de mundo do Tiled** (`.world`, recurso nativo do editor) posiciona os mapas lado a lado no espaço global:

```
Content/World/
├─ amazonia.world                 # JSON do Tiled: {maps: [{fileName, x, y}], type: "world"}
├─ Regions/<zone_id>.tmj          # um mapa por zona (master_clearing.tmj, jaguar_village.tmj, ...)
├─ terrain_height.r16             # relevo GLOBAL, um único campo para o mundo inteiro
└─ terrain_height.json            # metadados: largura, profundidade, resolução, escala, offset
```

- **Relevo global.** Um único `terrain_height.r16` cobre o mundo inteiro. Isso elimina por construção as costuras de altura entre regiões; com mapas de relevo por região, a continuidade nas bordas teria de ser verificada e corrigida.
- **Região corrente.** A região que contém o jogador é dada pelo retângulo do mapa no `.world` (ponto em retângulo, O(r) com r = 7). Ela determina `save_profiles.current_zone_id`, o aviso de entrada na região e o `zones.enemy_tier`. Névoa, luz e leito de ambiente vêm das áreas `Atmosphere` (§8.20.11, D28), que se misturam pela distância. Exploração não tem música regional (V89).
- **Selos de Raiz.** São objetos `RootSeal` no mapa: volumes de bloqueio físico (e de visão de navegação) ativos enquanto `zone_id ∉ player_unlocked_zones`. Ao desbloquear (R-10), o volume é removido do `SpatialHashGrid` e do `NavGrid` e o evento `RootSealOpened` dispara o efeito visual e sonoro.

#### 8.20.2 Fluxo de dados
```mermaid
flowchart LR
    W["amazonia.world"] --> R["Infrastructure/Tiled/TiledWorldReader<br/>(DotTiled)"]
    M["Regions/*.tmj"] --> R
    H["terrain_height.r16 + .json"] --> HR["Infrastructure/Terrain/HeightfieldReader"]
    R --> L["Core/World/WorldLayout<br/>(modelo neutro, imutável, coordenadas globais)"]
    HR --> L
    L --> B["Client/World/WorldBuilder<br/>(LoadingScene: malhas, terreno, vegetação e dados espaciais)"]
    B --> CPU["TerrainField · NavGrid · SpatialHashGrid · RegionMap · SpawnTable"]
```
O `Core` só conhece o `WorldLayout`: se o editor de mapas mudar, só o leitor em `Infrastructure/Tiled` muda. O leitor usa o pacote **DotTiled** (D26); o `PropertyBinder` aplica os valores padrão das classes do projeto Tiled (o Tiled só grava no mapa os valores alterados), e o build copia o projeto e os tilesets para `Content/World/` porque `content-src/` não vai para o build. Posições espaciais de fogueiras, NPCs e marcadores de objetivo são lidas diretamente do `WorldLayout` em runtime (sem duplicá-las no SQLite, D16).

#### 8.20.3 Carga do mundo e desempenho visual (D16)
Em HD-2D com spritesheets e objetos 3D estáticos, o mundo inteiro (~640 × 640 m) é construído uma única vez na `LoadingScene` (relevo ≈ 0,8 MB) e mantido no `AssetScope` da `GameplayScene`; o `NavGrid` é montado sob demanda durante o jogo (§8.9):
- o terreno é dividido em blocos de 32 × 32 quads com AABB para **frustum culling**;
- vegetação e estruturas 3D usam **frustum culling + distância máxima** (técnica já validada no protótipo);
- **streaming assíncrono de GPU por células** fica fora da v1 (D16) e só será introduzido se a medição de VRAM/FPS no Spike S2 indicar necessidade real.

#### 8.20.4 Simulação por raio de atividade
Num mundo contínuo, simular todos os atores do mundo é desnecessário (NFR-2). Atores ficam **ativos** somente dentro do raio de 96 m do jogador, com histerese de saída de 16 m (`actor_activity_radius_m` e `actor_activity_hysteresis_m` em `balance_constants`).
- Atores fora do raio ficam **dormentes**: não executam IA, movimento nem percepção. Seu estado fica congelado.
- Ao reentrar no raio, retomam do estado congelado. Inimigos que patrulham voltam ao ponto de origem.
- Chefes e NPCs de escolta ativos numa missão são sempre ativos.

#### 8.20.5 Camadas de cada mapa de região
| Camada Tiled | Tipo | Conteúdo |
|---|---|---|
| `ground_material` | Tile layer (1 tile = 1 m) | ID de material do solo (`forest_floor`, `igapo_mud`, `quarry_stone`, `crater_ash`, `grass`, `riverbed`, `trail_dirt`); cada um mapeia para um valor de `SurfaceMaterial` (§8.20.10); a ordem é fixa e só cresce no fim, porque o índice do tile é o que fica gravado nos mapas |
| `height_preview` | Image layer | Recorte do relevo global, só como referência visual para o autor (gerado, §8.20.7) |
| `relief` | Object layer | Formas de relevo: `HeightArea` e `Ramp` (§8.20.7) |
| `blockers` | Object layer | Polígonos e retângulos intransponíveis |
| `cover` | Object layer | Volumes que bloqueiam visão mas não movimento (arbustos) |
| `water` | Object layer | Lâminas d'água (`Water`) e rios (`River`), que também escavam o relevo |
| `scatter` | Object layer | Áreas de dispersão de vegetação |
| `props` | Object layer | Props posicionados à mão |
| `gameplay` | Object layer | Spawners, fogueiras, NPCs, cabanas (`Shop`), gatilhos, Selos de Raiz, marcadores de objetivo, ponto inicial do jogador, coletáveis (`Pickup`) e Rastros de Medo (`Clue`) (§8.20.12) |
| `atmosphere` | Object layer | Áreas `Atmosphere` (névoa, luz e leito de ambiente, §8.20.11) e sons posicionados à mão (`AmbientEmitter`, §8.24.2). As áreas podem passar da borda do mapa da região |
| `notes` | Object layer | Anotações do autor (textos); **ignorada em runtime** |

Propriedades obrigatórias de cada mapa: `zone_id` e `seed`. As coordenadas locais do mapa somam-se ao offset `(x, y)` do mapa no `.world` para obter coordenadas globais (§7.2).

#### 8.20.6 Tipos customizados (`content-src/tiled/amazonia.tiled-project`)
Os objetos usam *custom classes* do Tiled (≥ 1.9), o que dá ao autor campos tipados e validados no editor. O projeto é gerado por `tools/build_tiled_project.py` a partir de `game_data.db` e `GDD_ASSETS.json`: os campos de ID são listas fechadas (*enums*) com os IDs existentes, o que aplica a I-15 já na autoria. As propriedades obrigatórias do mapa (`zone_id`, `seed`) ficam na classe de mapa `Region`.

| Classe | Campos |
|---|---|
| `Spawner` | `enemy_id`, `count`, `patrol_radius_m`, `night_only`, `from_mission_id` (vazio = sempre; senão o spawner fica vazio até essa missão começar, V78) |
| `Campfire` | `campfire_id` |
| `NpcSpawn` | `npc_id` |
| `Trigger` | `trigger_id`, `once` |
| `RootSeal` | `zone_id` (região que o Selo libera) |
| `Prop` | `asset_id`, `scale`, `collides`, `destructible`, `max_health` (só se `destructible`, ex.: troncos de treino da M1, D14), `variant` (D28: nome da animação dentro do spritesheet, ex.: `torn_shelter` em `str_fear_clue_props`; se não estiver na folha, é procurada na folha irmã `_decals` e o prop vira decalque deitado no chão, ex.: `claw_marks`; vazio = escolhida pelo hash do nome do objeto, como as variantes `_01`, `_02` dos modelos). Props cujo asset é spritesheet são desenhados por `Client/World/SpriteProps`; com `collides`, ganham um bloqueador pequeno no pé |
| `BossArena` | `enemy_id` (V102): ponto onde um chefe pode ser enfrentado a qualquer momento |
| `ClearPath` | `width_m` (V95, §8.20.8): polilinha da camada `scatter` sem vegetação. Os mapas atuais foram editados fora do gerador, então novos corredores são desenhados no Tiled |
| `ScatterArea` | `asset_ids`, `density_per_m2`, `min_spacing_m`, `scale_min`, `scale_max`, `on_water` (plantas flutuantes, como a vitória-régia, só sobre água), `edge_falloff_m` (D28, padrão 0: faixa interna de borda suave, §8.20.8) |
| `ObjectiveMarker` | `objective_id` |
| `PlayerStart` | `spawn_id` (início de jogo novo, antes da primeira fogueira) |
| `Water` | `depth_m` (profundidade da lâmina d'água, camada `water`) |
| `River` | `width_m`, `depth_m` (polilinha na camada `water`; corre do primeiro ao último ponto) |
| `Shop` | `shop_id` (balcão da Cabana de Troca; a cabana em si é um `Prop` `str_trade_hut`) |
| `HeightArea` | `height_m`, `blend_m`, `roughness_m` (camada `relief`) |
| `Ramp` | `width_m`, `from_height_m`, `to_height_m` (polilinha na camada `relief`) |
| `Atmosphere` *(D28)* | `preset_id` (lista fechada dos presets de `Content/Rendering/atmospheres.json`), `blend_m` (padrão 40) — polígono, retângulo ou elipse na camada `atmosphere` (§8.20.11) |
| `AmbientEmitter` *(D28)* | `cue_id` (cue **posicional** do `SoundCatalog`), `schedule` (`always`, `daylight`, `nightfall`), `gain` (padrão 1,0) — ponto na camada `atmosphere` (§8.24.2) |
| `Pickup` *(D28)* | `item_id`, `quantity` (padrão 1), `mission_id` (vazio = sempre presente), `respawn` (padrão falso), `variant` (animação do spritesheet do item) — ponto na camada `gameplay` (§8.20.12) |
| `Clue` *(D28)* | `dialogue_id` (só diálogos `trigger_type = 'fear_clue'`), `radius_m` (padrão 2,5) — ponto na camada `gameplay` (§8.20.12) |

Enums novos do gerador do projeto: `AtmospherePresetId` (de `atmospheres.json`), `ItemId`, `MissionId` e `FearClueDialogueId` (do banco). `cue_id` fica como texto, porque o catálogo de sons está em C# (`SoundCatalog`), e é validado pelo teste de conteúdo (I-15).

#### 8.20.7 Terreno
- **Formato de altura:** `.r16` (inteiros sem sinal de 16 bits, *little-endian*, linha a linha), resolução `s = 1 m`. Conversão: `y = height_offset_m + (v / 65535) · height_scale_m`. Com uma faixa de 40 m, a quantização é ≈ 0,6 mm, contra ≈ 16 cm de um PNG de 8 bits (RISK-7).
- **Autoria (D24):** o relevo é desenhado **no próprio Tiled**, por formas, e composto num campo global único por `tools/build_heightmap.py`:
  1. `HeightArea` (polígono, retângulo ou elipse): leva o terreno até `height_m`, com transição suave de `blend_m` metros para fora do contorno e ruído de amplitude `roughness_m`. Formas posteriores (ordem dos mapas no `.world`, depois ordem dos objetos) vencem onde se sobrepõem.
  2. Ruído global único (semente fixa), modulado pelo `roughness_m` de cada ponto: sem costura entre regiões.
  3. `Ramp` (polilinha): rampa de `from_height_m` a `to_height_m` com largura `width_m`. É o caminho garantido para subir desníveis, já que o salto em arco (D32) não vence desníveis; a inclinação deve ficar abaixo de 35° (`SlopeRules`).
  4. `River` (polilinha): escava o leito. A superfície da água acompanha o chão sob o eixo e **nunca sobe rio abaixo**, o que forma cachoeiras onde o terreno cai. Rios que se tocam pelas pontas (cruzando a fronteira de duas regiões) são tratados como um só. As margens são cortadas para uma inclinação caminhável.
  5. `Water` (polígono): superfície = ponto mais baixo do contorno; fundo = superfície − `depth_m`.
  A ferramenta grava `terrain_height.r16` + `terrain_height.json` (com a superfície de cada rio e lâmina d'água, para o runtime não recalcular) e os recortes `content-src/tiled/height_preview/<zone_id>.jpg` exibidos na camada `height_preview`. Todos são gerados e **versionados**, para o jogo abrir direto após o clone: rodar `python3 tools/build_heightmap.py` após editar mapas (um teste de conteúdo acusa relevo desatualizado).
- **Amostragem:** `H(x, z)` por interpolação bilinear; normal por diferenças centrais, `n = normalize(−∂H/∂x, 1, −∂H/∂z)`.
- **Malha:** cada célula de 64 m é dividida em 4 blocos de 32 × 32 quads com AABB para culling por frustum. Com a câmera de cima, LOD é desnecessário na v1. As bordas compartilham vértices amostrados do mesmo campo global, sem *T-junctions*.
- **Material do solo:** a camada `ground_material` gera, por célula, uma textura de *splat* RGBA (até 4 materiais por célula) com borramento de 1 célula. O shader `terrain_splat.mgfx` mistura os materiais. A paleta de 4 materiais é escolhida por célula entre os presentes nela; um teste garante que nenhuma célula usa mais de 4.
- **I-14:** `TerrainField.SurfaceAt(x, z)` (passos, impactos) lê **a mesma** grade `ground_material` usada na renderização.

#### 8.20.8 Vegetação
Dispersão por **amostragem de disco de Poisson** (Bridson, 2007; O(n)) dentro de cada `ScatterArea`, com semente `seed ⊕ hash(area_id)`. Não nasce vegetação dentro de um `ClearPath` (V95: polilinha da camada `scatter` com `width_m`, que mantém abertas as antigas trilhas sem pintar o chão nem aparecer no mapa), sobre `trail_dirt`, `grass` ou `riverbed`, dentro d'água, nem em declive acima do limite de props (`SlopeRules`, 28°). A floresta é **determinística**: o mesmo mapa sempre gera as mesmas árvores, e um diff de PR não muda a floresta sem querer. Ela é também **idêntica bit a bit em todo SO**: o amostrador de Poisson é caótico, então um último bit diferente no `cos`/`sin` da biblioteca C (glibc × CRT do Windows) faria outra floresta; por isso ele usa `VegetationScatter.PortableUnitVector` (redução de quadrante + série de Taylor em `double`, só somas e produtos IEEE) e o limite de declive dos props é um literal (`SlopeRules.PropSlopeCos` = 0,88294756f = cos 28°), não `MathF.Cos`. Os *hashes* de referência do teste de dispersão valem em Linux e Windows. As instâncias são agrupadas por célula na carga e cortadas por frustum e distância máxima por modelo (técnica atual).

**Transição de bioma (D28).** Nenhuma troca de bioma segue o retângulo da região:
- **Vegetação:** com `edge_falloff_m > 0`, a densidade de uma `ScatterArea` cai de 100% a 0% ao longo dos últimos `edge_falloff_m` metros **dentro** do contorno (curva *smoothstep*, descarte pelo mesmo sorteio semeado, então continua determinística). Áreas de regiões vizinhas se sobrepõem nessa faixa e as espécies se intercalam em vez de trocar numa linha.
- **Material do chão:** onde dois materiais de base se encontram (ex.: `forest_floor` × `igapo_mud`, `forest_floor` × `crater_ash`), a camada `ground_material` leva uma faixa de ~36 m salpicada (pincel aleatório do Tiled), rala de um lado e densa do outro, com a linha de 50% ondulada. A pedra da serra fica de fora: ela termina no próprio paredão, que já é a transição. A mistura de cor dos vizinhos no runtime (e, depois, o *splat* da §8.20.7) transforma o salpicado num degradê.

#### 8.20.9 Invariantes do mundo
- **I-15:** todo `enemy_id`, `npc_id`, `campfire_id`, `zone_id`, `asset_id` e `objective_id` citado nos mapas existe no banco ou no catálogo; todo `zone_id` do banco tem exatamente um mapa de região no `.world`. Com a D28, também `item_id` (com `world_sprite_asset_id`), `mission_id`, `dialogue_id`, `preset_id` (em `atmospheres.json`) e `cue_id` (no `SoundCatalog`, posicional para `AmbientEmitter`, leito sem direção para os presets), e todo `variant` existe como animação no spritesheet citado ou na sua folha `_decals`.
- **I-17:** com todos os Selos abertos, todo `Campfire`, `NpcSpawn`, `ObjectiveMarker`, `Clue` e `Pickup` é alcançável por A* a partir do `PlayerStart`. Além disso, para cada missão `m`, os alvos de `m` são alcançáveis usando só as regiões desbloqueadas até `m`. Isso impede *soft-lock* por geometria ou por ordem de desbloqueio. Verificação hoje: fogueiras e marcadores de objetivo, zona a zona (`NavigationContentTests`, §8.9); `NpcSpawn`, `Clue` e `Pickup` ficam para a PI-13.
- **I-20:** os mapas de região no `.world` não se sobrepõem e a união de seus retângulos cobre o domínio do relevo global.
- **I-28 (D28):** cada diálogo `fear_clue` do banco tem exatamente um `Clue` nos mapas, e todo `Pickup` com `mission_id` fica na zona da própria missão (`missions.zone_id`).
- **I-29 (D28):** `atmospheres.json` tem o preset `default`, e todo preset tem todos os campos; o teste de conteúdo falha em campo ausente ou multiplicador fora de 0,05–2.

#### 8.20.10 Materiais de solo, camada viva e estações
`SurfaceMaterial` (`Core/Events/GameplayEvents.cs`) tem **10 valores** e é a chave única para áudio de passo (`GameAudioRouter.StepCue`), pisada (`Core/World/SurfaceSpeedProfile`), pegadas (`Client/Presentation/Vfx/FootprintDecals`), lama nos pés (`Core/World/FootMudTracker`) e paleta do minimapa. Valores novos são **acrescentados ao fim** para não mover os ordinais existentes.

`TerrainField.GetSurfaceAt` (único dono da classificação, §4.4) resolve um ponto nesta ordem:

| Ordem | Fonte | Resultado |
|---|---|---|
| 1 | Deck de ponte (`str_vine_bridge`, §8.20.6) | `Wood` |
| 2 | Água com a estação aplicada (`Water`/`River`) | profundidade > 0,45 m → `Water`; 0,02–0,45 m → `ShallowWater` |
| 3 | Leito exposto pela Vazante/Estio (água na base, seco agora) | até 0,55 m acima da água → `Mud`; acima disso → `Riverbed` |
| 4 | Camada viva (`SurfaceState`) | umidade ou lama ≥ `surface_mud_wetness_threshold` → `Mud`; desgaste ≥ `surface_trail_wear_threshold` → `Dirt` |
| 5 | Camada `ground_material` do Tiled (7 materiais pintados) | `forest_floor` → `ForestFloor` (ou `Stone` em declive forte); `igapo_mud` → `Mud`; `quarry_stone` → `Stone`; `crater_ash` → `Ash`; `grass` → `Grass`; `riverbed` → `Riverbed`; `trail_dirt` → `Dirt` |

`Wood`, `Water` e `ShallowWater` nunca são pintados: vêm das pontes e da água, para que o mapa não possa contradizer a geometria.

- **Texturas do terreno (V91):** `terrain_surface.mgfx` amostra o piso de mata, lama do Igapó (`vColor.a`) e basalto da Pedreira (`TerrainVertex.TextureCoordinate.x`). Os pesos de lama e basalto vêm da mesma vizinhança 3 × 3 de `GroundMaterial`, com transição suave entre materiais Tiled. Cada textura usa as duas escalas anti-tiling em coordenadas globais; sem o shader, `BasicEffect` mantém a cor do material como fallback.

- **Camada viva:** `Core/World/SurfaceState`, uma grade mutável de 0,5 m com 4 canais (`Wetness`, `MudLoad`, `Trample`, `Scar`) que o jogo escreve em runtime (passos, chuva, lama trazida nos pés). No mundo do Tiled ela é **uma grade quadrada centrada no mundo** cobrindo o lado maior (640 m, ≈ 6,5 MB). `GetTrailWear` = máximo entre `trail_dirt` pintado e o pisoteio ganho, e é assim que a trilha que o jogador realmente percorre aparece. Custo: só células já escritas entram na lista ativa, e o decaimento é linear e uniforme.
- **Estações (`Core/World/SeasonCycle`):** o pulso de cheia soma `±season_water_amplitude_m` à superfície de **toda** a água do layout. Os chunks de água e as vitórias-régias acompanham o nível; cada forma de água ganha uma faixa de cheia de 4 × a amplitude (margem ≈ 1:4) que só aparece onde a água subida cobre o chão. O **bloqueio** de água funda usa a profundidade **sem** a estação (`GetBlockingWaterDepth`), para que uma Cheia nunca feche uma rota (I-17); lentidão e material usam a profundidade atual. Pontes ficam acima do nível máximo da cheia.
- **Altura pura:** `GetHeight` não lê a camada viva nem a estação. Malha, minimapa e colisão são amostrados do mesmo campo na carga; a cor dos chunks é reatualizada aos poucos perto do jogador (`WorldBuilder.RefreshGroundColoursNear`, um chunk por quadro).
- **Flora viva (`Core/World/FloraRegistry`):** toda árvore e vegetação baixa plantada pelo `VegetationScatter` é registrada com vida (`flora_*` em `balance_constants`); dano a derruba e ela rebrota por estágios. O `WorldBuilder` espelha cada estágio na instância e no bloqueador (handle do `SpatialHashGrid`). Planta do catálogo mais alta que `world_tree_health_min_height_m` (2,5 m, depois da escala) tem vida de árvore; as mais baixas, de vegetação rasteira; a árvore-marco que substitui um modelo ausente tem `world_landmark_health_mult` (3×) a vida de uma árvore. Rochas não são destrutíveis; arbustos (inclusive os de espinho) balançam e podem ser derrubados (§8.21).

#### 8.20.11 Atmosfera por área (D28)
Cada bioma tem névoa, luz e som de fundo próprios, e a troca entre eles é gradual: o Igapó é enevoado e esverdeado, a Cratera é cinzenta e escura, a Clareira é aberta. Isso é autorado no Tiled com áreas `Atmosphere`, e não amarrado ao retângulo da região.

- **Presets (`Content/Rendering/atmospheres.json`):** parâmetros de apresentação, como a `camera.json` (não vão para `balance_constants`). Cada preset declara `fog_tint` e `sun_tint` e `ambient_tint` (multiplicadores RGB, 1,0 = neutro), `fog_distance_mult` (multiplica início e fim da névoa; < 1 fecha a névoa), `bed_day_cue` e `bed_night_cue` (leitos sem direção do `LoopMixer`). O topo do arquivo declara `smoothing_s` (constante de tempo da suavização). O preset `default` é obrigatório e vale onde nenhuma área alcança; com tudo em 1,0 ele reproduz o visual atual.
- **O ciclo continua no `TimeOfDay`:** ele segue dono de dia, noite, cor base da névoa e do sol. O preset só **modula** esse resultado, então amanhecer e anoitecer funcionam igual em todo bioma.
- **Composição (mesma regra do `HeightArea`, §8.20.7):** parte do `default`; cada área, na ordem dos mapas no `.world` e depois dos objetos, aplica `estado = lerp(estado, preset, w)`, com `w = 1` dentro do contorno e `w` caindo em *smoothstep* até 0 em `blend_m` metros para fora. Cores e multiplicadores são interpolados; cada leito acumula o peso com que entrou, e o `LoopMixer` faz o *crossfade* por esses pesos.
- **Ponto de amostragem:** a posição do jogador, uma vez por quadro; o quadro inteiro usa o mesmo estado misturado, porque a névoa do `BasicEffect` é por quadro. Névoa diferente em partes da mesma tela exigiria shader próprio e fica fora da v1. Com `blend_m` ≥ 30 m, a troca leva alguns segundos de caminhada.
- **Suavização no tempo:** aproximação exponencial em forma fechada (§7.3) com `smoothing_s`; teleporte (fogueira, morte, depuração) aplica o estado direto, sem transição.
- **Saída:** o estado vai para `TimeOfDay.Atmosphere` (o `TimeOfDay` expõe a luz e a névoa já moduladas, que todos os renderizadores leem, §8.21) e os pesos de leito vão para o `AudioSnapshot.Beds` (§8.24.2). Nenhum outro módulo lê áreas `Atmosphere`. Um salto de mais de 15 m num quadro (fogueira, morte, depuração) é tratado como teleporte e aplica a atmosfera direto.
- **Leitos por zona:** `zones.ambience_day_cue` e `zones.ambience_night_cue` saíram do esquema (D28); os leitos de cada zona foram para os presets. Música regional também saiu do escopo (V89). Sem atmosfera (`AudioSnapshot.Beds` nulo), o mixer toca a mistura clássica: mata de dia, grilos à noite.

#### 8.20.12 Coletáveis e Rastros de Medo no mapa (D28)
O mapa diz **onde** ficam; o banco diz **o quê** (item, diálogo, missão). `Core/World/CollectibleSet` decide o que está disponível e guarda o que já foi pego ou descoberto; a cena só desenha e encaminha a interação.

**`Pickup` (coletável):**
- Aparece como billboard do `items.world_sprite_asset_id` do item (I-19), na animação `variant` (vazio = escolhida pelo hash). Item sem `world_sprite_asset_id` não pode ser `Pickup` (teste de conteúdo).
- **Ervas (D28 e):** `Pickup`s com `respawn`. Guaraná dá 1 `guarana_broth`, Sangue-de-Dragão dá 1 `dragonblood_extract`, Timbó dá 1 `timbo_vine` (*Cipó de Timbó*, tipo `material`, só se vende na Cabana de Troca); voltam depois de `pickup_respawn_s`.
- Interação pelo mesmo fluxo dos demais `Interactable` (tecla de interação ou clique). Ao pegar: o inventário recebe `quantity` do item e publica `ItemCollected`, que já conta para objetivos `collect` (`MissionRunner`). Ex.: os 3 `hunter_tracks_bundle` da M2 são 3 `Pickup` com `mission_id = m2_riverbank`.
- **Brilho de item de missão (D37):** todo `Pickup` com `mission_id` ou cujo item é `item_type = 'quest'` brilha no próprio mundo enquanto está disponível (`Client/Presentation/Vfx/QuestPickupGlowVfx`, passe `Additive`). São uma poça de luz dourada no chão, um halo pulsante, uma coluna vertical de luz e partículas subindo. A parte externa da coluna e as partículas ignoram o teste de profundidade (`BillboardBatch`, `throughGeometry`), para o farol aparecer mesmo com o item sob uma palmeira ou atrás de um tronco. Ervas comuns não brilham.
- **Brilho de Rastro de Medo (V96):** um rastro ainda não investigado, ou que é o alvo do objetivo corrente, tem uma poça de luz vermelha pulsante sob ele (`Client/Presentation/Vfx/FearTraceGlowVfx`, passe `Additive`; a regra é `RpgSessionController.IsClueHighlighted`). Sem coluna de luz.
- `mission_id` preenchido: o coletável só existe enquanto essa missão está ativa. Vazio: sempre presente.
- Sem `respawn`: depois de pego nunca volta, e isso vai para o save (`player_collected_pickups`, chave `<zone_id>:<id do objeto no Tiled>`; o Tiled nunca reaproveita o id de um objeto dentro do mapa). Com `respawn`: volta depois de `pickup_respawn_s` (`balance_constants`) e não vai para o save.

**`Clue` (Rastro de Medo):**
- É o **ponto de interação** do Rastro. A cena visível (abrigo rasgado, marcas de garra, armas fincadas, Árvore-Oca com amuletos) é montada com `Prop`s ao redor, usando os spritesheets `str_fear_clue_props` e o de decalques com `variant`.
- Fica investigável só quando a missão do seu diálogo (`dialogues.mission_id`) está ativa ou concluída; antes disso a cena é só cenário, sem aviso de interação. Assim nenhum Rastro aparece antes do contexto que o roteiro dá (`GDD_ROTEIRO_MISSOES.md`).
- Ao investigar (dentro de `radius_m`): o `DialogueRunner` toca o diálogo; no `DialogueFinished` o Rastro entra em `player_discovered_clues`. Investigar de novo repete o diálogo sem nova entrada.
- Posições seguem o roteiro: #1 margem do rio na Aldeia da Onça (M2), #2 antes da ravina oeste na Vila dos Espinhos (M3), #3 lama do Igapó (M5), #4 Árvore-Oca na Borda dos Antigos (M7). Lugar que o roteiro não fixa é perguntado antes de ser autorado.
- Um Rastro não é objetivo por si só. Para torná-lo obrigatório numa missão basta um objetivo `talk` com `target_id` = id do Rastro. Hoje só o Rastro #2 é (`m3_obj_clue`, passo 3 da M3, antes da escolta), porque o objetivo final da M3 ("Mostrar o amuleto antigo") depende dele (D28 d).

#### 8.20.13 Rito das Cinzas — viagem às bases (`Core/World/AshRiteService`, V17)
O GDD (`GDD_ESQUELETO.md` Bloco 1) define o *Rito das Cinzas*: o jogador volta, a qualquer momento, à **Fogueira de Pedra da base** de uma aldeia já desbloqueada (Clareira do Mestre e as 5 vilas elementais). É a **única** viagem rápida da v1 (D25 revisada).
- **Regras (`AshRiteService`, estático):** `GetVillageBaseDestinations` lista as bases por `zones.unlock_order`; `CanTeleportToZone` exige zona existente, que não seja arena de chefe (`is_boss_arena = 1`, a *Cratera das Luzes* fica de fora), zona desbloqueada no `RootSealSet`, recarga cumprida e fogueira na zona; `ResolveArrivalPosition` põe o jogador a 2 m da fogueira, na altura do terreno.
- **Entrada e custo (V87):** o jogador precisa possuir o item `ash_travel_scroll` (*Pergaminho das Cinzas*, 35 Âmbar, uso único; `effect_json.world_action = "ash_rite"`). A tecla `RiteOfAshes` (T), o Bornal ou o mapa abrem o seletor de destino; o pergaminho só é consumido depois de uma viagem válida. Confirmar chama `RpgSessionController.TryPerformAshRite`, que grava o uso, define a fogueira ativa e o ponto de renascer, enfileira o teleporte (aplicado no passo fixo, §6.2) e publica `AshRitePerformed` (som e VFX de ritual). Falha mostra `ui.toast.ash_rite_cooldown` (mm:ss) ou `ui.toast.ash_rite_blocked`.
- **Recarga persistida (V17, V31):** o último uso é guardado em segundos jogados (`save_profiles.last_ash_rite_played_sec`, save v6), então a recarga sobrevive a recarregar o jogo. `ash_rite_cooldown_s` e `ash_rite_channel_s` valem **0** em desenvolvimento (uso ilimitado e instantâneo, como diz o GDD); o canal ainda não é lido por nada (a viagem é instantânea) e as duas constantes ainda são lidas com valor padrão 0 em vez do `GetConstant` de falha rápida (PI-12). A chegada pelo Rito define a fogueira ativa e o ponto de renascer, mas não acrescenta a fogueira às descobertas (mantido pelo dono, V71).
- **Testes:** `Core.Tests/AshRiteServiceTests`.

### 8.21 Renderização — `Client/Rendering`
- `RenderPipeline` (§6.3) recebe `IRenderable`s registrados por passe, executa a ordem fixa e é dono do alvo de cena (`SceneRenderTarget`). Nenhum renderizador conhece outro. Os renderizadores do mundo são `Terrain/TerrainRenderer`, `Vegetation/VegetationRenderer`, `Decals/GroundShadowRenderer`, `Water/WaterRenderer` e `Billboards/BillboardBatch`; o `WorldBuilder` só os compõe e carrega as texturas do mundo uma vez (`AssetScope`, R6-16); `TerrainMeshBuilder` (chunks e cor do solo), `WaterMeshBuilder` (malhas de água) e `SceneryPlacement` (vegetação, estruturas, Selos de Raiz, pontes, estágios da flora e sombras-bolha) guardam os dados, e os passes `OpaqueStatic` e `GroundDecals` da `GameplayScene` chamam os renderizadores com eles (o `WorldBuilder` não desenha nada: sem fachadas `Draw*`).
- **Estado de luz único por quadro (V38):** `Client/Rendering/Lighting/LightingState` é um `readonly record struct` montado **uma vez por quadro** a partir do `TimeOfDay` (`LightingState.From`, em `GameplayScene.Draw`) e entregue a todos no `RenderContext.Lighting`. Campos: `Ambient` (= luz ambiente × 0,55), `Sun` (= luz do sol/lua × 0,72), `LightDirection` (direção **para** a luz), `LeafLight` (ambiente × 0,58 + sol × 0,48, folhas recortadas), `SpriteTint` (ambiente clareado 35% para os billboards), `WaterSunStrength` (1,05 de dia a 0,48 à noite), `ShadowOpacity` (1 − 0,35 × noite), `FogColor`, `FogStart`, `FogEnd`, `NightFactor`, `SkyTop`, `SkyBottom` e os valores brutos. Derivados: `ShaderLightDirection` (= `LightDirection`), `BasicEffectLightDirection` (= −`LightDirection`, a convenção do `BasicEffect`) e `MaxDrawDistance` (= `FogEnd` + 22 m). Terreno, vegetação 3D, estruturas, sombras, billboards e água leem só esse estado, o que garante coerência entre 2D e 3D. A vinheta lê o `NightFactor` do quadro.
- **Luz do terreno (V18):** a convenção é única (`tools/build_shaders.py`): `LightDir` aponta **para** o sol/lua e o termo de Lambert é `max(dot(N, LightDir), 0)`. O shader do solo faz `lit = Ambient + Sun · ndl` e `rgb = textura · cor_do_vértice · lit`; no chão da floresta o `ndl` usa a normal do mapa `tex_ground_forest_nr` (V93), um especular fraco derivado da roughness é somado ao resultado, e a influência some conforme a lama ou a pedreira cobrem o ponto; o `BasicEffect` de reserva, os decks de ponte e as paredes de Selo usam a mesma luz com a direção negada. Antes da correção a direção ia invertida e o chão plano só recebia luz ambiente. Como o chão ao meio-dia passou a receber ~2,4 × mais luz, o albedo texturizado do solo é escalado por `TexturedGroundExposure` (`TerrainMeshBuilder`), calibrado com capturas antes/depois: 0,48 na correção e **0,56** desde a V60, para o crepúsculo voltar perto do que era (o meio-dia fica ~15% mais claro). O quadro inteiro ao anoitecer ainda fica 15–23% mais escuro que antes da correção, por causa de copa e água; o dono aceitou esse resultado (V69).
- **Névoa:** linear pela profundidade de visão (`clip.w`), a mesma do `BasicEffect`/`AlphaTestEffect`, em todos os shaders (terreno, vegetação, água) e efeitos padrão (vegetação, sombras, billboards, água de reserva), para que chão, folhas, água e sprites desapareçam juntos. Por quadro, o `TimeOfDay` calcula `FogColor = lerp(horizonte, branco, 0,09) · fog_tint`, `FogStart = lerp(68, 52, noite) · fog_distance_mult` e `FogEnd = lerp(172, 145, noite) · fog_distance_mult`, com tintas e multiplicador vindos da atmosfera do ponto do jogador (§8.20.11). Não há névoa exponencial. A cor de limpeza é a própria cor da névoa (não há céu, V40).
- **Paleta mestre (D44, ajustada por D47 e D50):** o `TimeOfDay` é o único dono do grade global. Suas 12 chaves mantêm uma mata encoberta e dessaturada (meio-dia em ambiente `184, 188, 178`, céu ardósia-esverdeado, névoa de 68 a 172 m), e o `NightFactor` é autorado por chave — não inferido do brilho do ambiente —, para que regrar as cores nunca mova as fronteiras de `DayPhase`. A janela de luz diurna foi ampliada; a luz ambiente recebe até 10% de reforço à noite e a cor solar diurna foi elevada para melhorar a leitura dos volumes. Os presets da §8.20.11 continuam diferenciando cada bioma.
- **Vinheta (`Client/Rendering/PostFx/MoodVignette`, D44/D50):** máscara radial de tela cheia no passe `PostProcess`, de 0,22 de dia a 0,50 na noite fechada (borda `6, 10, 12`), desenhada depois que o pipeline resolve o alvo de cena no backbuffer. Não se confunde com a máscara do *Breu*.
- **Classificação do cenário (`Client/World/SceneryClassifier`):** decide, pela categoria do catálogo e pelo ID do asset (nunca pelo caminho), se um modelo é rígido, copa (altura acima de 2,0 m, balança pelo vento e derruba folhas) ou arbusto (balança inteiro), e se projeta sombra no chão (≥ 2,0 m). `model_3d_structure` é sempre rígido; espécies `tree`/`palm`, as árvores do pacote e a árvore-marco são copas; espécies `bush`/`shrub`/`vine` são arbustos (um arbusto de espinhos denso enche a pegada como uma rocha, e pela forma viraria rocha rígida e indestrutível); o resto cai na forma. Os tamanhos dos bloqueadores de tronco e rocha são dados (V41): `SceneryCollisionProfile.FromBalance` lê `world_tree_trunk_radius_m` (0,36), `world_tree_trunk_height_m` (3,8), `world_landmark_trunk_radius_m` (0,95), `world_landmark_trunk_height_m` (5,2), `world_rock_blocker_width_share` (0,35), `world_rock_blocker_height_share` (0,75), `world_rock_blocker_min_height_m` (0,7), `world_footprint_blocker_share` (0,4) e `world_plant_blocking_height_m` (1,5).
- **Sombras:** sem *shadow mapping* (fora do escopo; exige registro e medição, NFR-1). No passe `GroundDecals`: o `GroundShadowRenderer` desenha sombras-bolha do cenário estático (árvores, rochas, estruturas altas), assadas por célula de 32 m como grades que amostram o relevo em cada vértice, com opacidade 0,44 × `ShadowOpacity` e deslocamento de 0,35 m para longe da luz; atores, NPCs e inimigos têm a própria bolha sob os pés (`BillboardBatch.AddGroundDecal`).
  - **Reassar aos poucos:** uma célula fica suja quando um de seus projetores aparece, muda ou some (árvore derrubada ou rebrotada, Selo aberto), e as células visíveis reassam quando o sol ou a lua giram o bastante (o deslocamento andou 0,08 m). No máximo `MaxRebuildsPerFrame` = 2 células por quadro, as mais próximas da câmera primeiro; a célula velha continua desenhando a malha anterior até ser refeita, e uma célula ainda não feita usa uma caixa de recorte do chão inteiro da célula, para um projetor novo não ser cortado antes do bake. `BakeAll` assa tudo de uma vez durante a carga.
- **Vento (D42, D57):** `Client/World/WindField` é a **única** fonte de vento: direção que vagueia (0,031 rad/s) e força em rajadas (0,34 + 0,66 × rajada, duas senoides de 0,067 e 0,173 Hz), com fase por posição. Leem dele o shader `vegetation_wind` (pivô da copa a 38% da altura, inclinação máxima 0,089 rad, flutuação 0,167 m), a reserva por matriz das copas e o balanço dos arbustos (0,030 rad), as folhas caindo e os vaga-lumes. A chama da fogueira tem oscilação própria.
- **Instanciamento de hardware** (`DrawInstancedPrimitives`) para vegetação: **somente** se o perfil mostrar a vegetação como gargalo. Otimização sem medição é proibida.
- **Recorte do *Breu*** (`PostProcess`): máscara radial em espaço de tela, centrada na projeção do jogador, com raio igual à projeção do raio da Lanterna na profundidade do jogador. **Ainda não implementado** (PI-11); hoje o *Breu* (`DayPhase.DeepNight`) só afeta a percepção (luz e alcance, §8.10) e os spawns noturnos.
- **Shaders customizados:** GLSL compilado para MGFX v11 por `tools/build_shaders.py`; os 12 `.mgfx` de runtime estão no catálogo (categoria `shader`). `Client/Assets/ShaderLoader` é o único ponto que transforma nome em caminho: `RuntimeShaders` lista os 12, e cada carga, além de ler o MGFX, **força a compilação**: desenha um triângulo de prova por passe num alvo 1 × 1 e depois restaura os alvos de render, os estados, o *viewport* e o retângulo de *scissor* (o OpenGL do MonoGame só compila o GLSL no primeiro desenho; assim um shader que o driver recusa falha dentro da guarda, não no meio de um quadro). `ValidateAll` carrega, compila e descarta cada um **no boot** (`GameHost.LoadContent`) e registra no log os que faltam ou falham, sem travar o jogo. Cada renderizador carrega o seu no construtor com `TryLoad`/`TryLoadFile` (o `SkillVfxSurfaceRenderer` inclusive) e tem reserva (terreno → `BasicEffect`; vento → copa inclinada por matriz; água → superfície translúcida simples; simulação de água → água parada; VFX de habilidade → marcadores de área simples). As cargas **NÃO DEVEM** acontecer durante `Draw` (a prova liga o próprio alvo; um passe em andamento quebraria): só em construtores e etapas de carga. Só erros de processo (memória, estado corrompido) propagam (RISK-3).

### 8.22 Personagens, criaturas e itens em Spritesheets 2D (HD-2D) — `Client/Assets` + `Client/Animation`
- **Formato de asset:** **Spritesheet em grade `.png` (alfa pré-multiplicado) + `.json`** de metadados (evolução do `SpriteSheet.cs` e de `tools/pack_spritesheet.py`), renderizado como billboard HD-2D no passe `SpritesCutout` (ou `TransparentSorted` para criaturas translúcidas como *Eco-Faminto*).
- **Objetos 3D estáticos (exceção controlada):** apenas objetos de cenário que conferem volume e profundidade ao estilo HD-2D (árvores, rochas, vegetação grande e estruturas/marcos como Cabana de Troca, Fogueira de Pedra, Totem dos 5 Caminhos, Selo de Raiz, Ponte, Ruínas e Altar da Cratera) usam malhas 3D estáticas (`.obj + .png` via `ObjModelLoader`). Nenhum personagem, criatura, item coletável ou VFX usa skinning 3D na v1.
- **Referência pelos dados:** `enemies.sprite_asset_id`, `npcs.sprite_asset_id`, `items.world_sprite_asset_id` (opcional para itens coletáveis/dropados no mundo, mantendo `icon_asset_id` para UI) e `char_protagonist_base` (pasta `Content/Sprites/Characters/Protagonist/`, resolvida por `AssetCatalog.ResolveProtagonistBody`/`ResolveProtagonistItem` com `classes.palette_variant` e `items.id` — D31) apontam para IDs do `GDD_ASSETS.json`; o código nunca cita caminho de sprite (**I-19**).
- **Exceção do protagonista — *paper doll* 3D pré-renderizado (D31, [`docs/adr/0001-protagonista-paper-doll-3d.md`](adr/0001-protagonista-paper-doll-3d.md)):** somente o protagonista (O Calado) abandona as folhas pintadas de D18 e passa a ser composto em tempo real por camadas pré-renderizadas a partir de 3D no Blender (`tools/render_protagonist_3d.py` + `tools/pack_protagonist_layers.py`, fontes CC0 Quaternius). NPCs, inimigos, chefes e fauna seguem em D18.
  - **Pasta e nomes:** `Content/Sprites/Characters/Protagonist/` com `body_<variante>_{base,action}.png/.json` (6 variantes: `neutral` + os 5 `classes.palette_variant`) e `item_<item_id>_{base,action}.png/.json` (todos os itens `item_type = 'equipment'`). Base = células 128 × 128 (`idle`, `run`, `dodge`, `hurt`, `death`); action = células 192 × 192 (`attack_swing`, `attack_thrust`, `attack_claws`, `attack_blowgun`, `attack_point`, `cast`; `attack_point` desde D40).
  - **Ordem e empilhamento:** ordem fixa `body → outfit → talisman → weapon` no passe `SpritesCutout` (ou `TransparentSorted` em furtividade), sem *z-fighting* via deslocamento radial por camada em `BillboardBatch`; flash de dano, tintura de luz e translucidez valem para todas as camadas.
  - **Relógio único e estilo de ataque:** o animador do corpo em `ActorView` decide clipe e quadro (preservando I-18); as camadas equipadas amostram o mesmo clipe e índice de quadro a partir das próprias folhas (camada sem o clipe fica oculta naquele quadro). O ataque usa `attack_<attack_style>` da arma equipada, ou `attack_thrust` sem arma. Durante o ataque básico à distância com alvo marcado, `BasicAttackAimChanged` atualiza a direção da pose sem reiniciar nem dessincronizar o clipe.
  - **Carga:** preguiçosa com cache por cena (`AssetScope.Scene`), carregando apenas o corpo ativo e os até 3 itens equipados e recarregando só quando caminho ou equipamento mudar (NFR-3). A tela de título usa `idle_ne` de `body_neutral_base`.
- **Restrições de aceite** (Portão 3, verificadas por teste de conteúdo):

| Parâmetro | Limite / Contrato | Motivo |
|---|---|---|
| Atlas por spritesheet | ≤ 4096×4096 px (recomendado ≤ 2048×2048 px) | Compatibilidade OpenGL e NFR-12 |
| Grade / pivô | Células uniformes (ou retângulos declarados em JSON), pivô na base central dos pés (`anchor = (0.5, 1.0)`) | Acoplamento correto no terreno `y = H(x, z)` e na sombra-bolha |
| Escala no mundo | `world_height_m` declarado no JSON; protagonista = 1,75 m ± 2% | Régua do projeto coerente com árvores e estruturas 3D |
| Escala em pixels (D18) | **64 px por metro**: protagonista ≈ 112 px numa célula 128 × 128; tabela por grupo em `docs/prompts/00_style_guide.md` §3 (calibrar no spike S1). **Exceção (V85):** inimigos pré-renderizados de 3D usam **96 px/m**, declarados no JSON (`pixels_per_m`, lido em `SpriteSheet.SheetPixelsPerMeter`); o tamanho no mundo não muda, só o detalhe | Densidade de pixel uniforme entre personagens, criaturas e itens |
| Objetos deitados no chão (D18) | Pistas e objetos chatos (marcas de garra, ossadas, colar, cacos) são **texturas de `GroundDecals` desenhadas de cima (90°)**, não billboards | Um billboard de objeto deitado parece "colado na parede" |
| Direções suportadas | `1` (itens/props/estáticos), `4` (N/S/L/O ou diagonais) ou `8` (N/NE/L/SE/S/SO/O/NO), com espelhamento horizontal (`flip_x`) opcional. Com `flip_x`, 8 direções exigem só **5 linhas desenhadas** (S, SE, L, NE, N) e 4 direções cardeais exigem **3** (S, L, N) | Reduz custo de arte sem sacrificar leitura top-down |
| Ângulo de autoria | **Uma única elevação**, igual à inclinação fixa da câmera: vista 3/4 de cima com `view_pitch_deg = φ` (40° na calibração atual, §8.23). Os spritesheets existentes a 35° permanecem dentro da tolerância de ±5°; novos assets usam 40°. Não há conjuntos de sprites para outras elevações | Câmera fixa (D15) torna desnecessárias variantes verticais; corta 2–3× a arte que a câmera livre exigiria |
| Transparência | PNG com canal alfa limpo; carregado pré-multiplicado; `AlphaTestEffect` para recorte nítido e escrita no depth buffer | Sem halos escuros e ordenação correta com terreno/estruturas 3D |
| Animações obrigatórias | Protagonista: `idle`, `run`, `attack`, `dodge`, `cast`, `hurt`, `death` · NPCs: `idle`, `talk` · Inimigos/chefes: `idle`, `patrol`/`run`, `alert`, `attack`, `hurt`, `death` (+ fases em chefes) | `GDD_ASSETS.json` (`char_*`, `mob_*`, `boss_*`) |

- **Metadados JSON do spritesheet (`<sheet>.json`):** declara `cell_width`, `cell_height`, `world_height_m`, `directions` (`1 | 4 | 8`), `view_pitch_deg` (ângulo de autoria; o teste de conteúdo exige `|view_pitch_deg − φ| ≤ 5°`), `animations` (nome, `row`, `col` opcional com padrão 0 para tiras dividindo a mesma linha, contagem de quadros, `fps`, `loop`, `flip_x`) e `events` por quadro (ex.: `{"frame": 3, "name": "impact"}`). Folhas em camadas do protagonista (D31, ADR 0001 §5.2) acrescentam os campos de folha `layer` (`body | outfit | talisman | weapon`), `variant` (só corpo), `item_id` (só itens), `attack_style` (`swing | thrust | claws | blowgun | point`, só armas; `point` desde D40) e `ground_offset_px` (distância do apoio ao fundo da célula, idêntica em todas as folhas do protagonista). Folhas de NPCs, inimigos e props omitem esses campos e mantêm compatibilidade integral.
- **Importação** (CPU, pode rodar em thread de fundo):
  - leitura e validação do `.json` + decodificação dos pixels em memória;
  - envio da `Texture2D` à GPU na thread principal (I-9), respeitando o `AssetScope` (`Global` ou `Scene`).
- **Resolução direcional (`DirectionResolver`):** converte o ângulo relativo entre a guinada `ψ` do ator e a câmera (§7.4) para o setor discreto da direção + flag `flip_x`, aplicando histerese de `±5°` nas fronteiras.
- **Geometria do billboard inclinado (D15, `Client/Rendering/Billboards`):** as 8 direções resolvem a rotação horizontal; o achatamento vertical ("sprite que vira folha" visto de cima) é resolvido pela inclinação do quad.
  - Problema: um billboard cilíndrico puro (eixo `up = Y`) visto com a câmera inclinada φ abaixo do horizonte aparece com altura `h · cos φ` (≈ 82% a 35°, ≈ 41% a 66°).
  - Solução: o quad continua ancorado nos pés (`anchor = (0.5, 1.0)`), mas o eixo vertical tomba para trás, na direção para onde a câmera olha, por uma fração `λ` de φ:
    ```
    right = c_right                                   // eixo lateral da câmera, constante (D15)
    up'   = cos(λφ) · Y + sin(λφ) · c_fwd_xz          // c_fwd_xz: frente horizontal da câmera, normalizada
    canto(u, v) = pés + (u − 0.5) · w · right + v · h · up'
    altura aparente / h = cos((1 − λ) · φ)
    recuo do topo no chão = h · sin(λφ)
    ```
  - Calibração atual: φ = 40°, λ = 0,5 → altura aparente ≈ 94% e recuo do topo ≈ 0,60 m no protagonista (1,75 m). Com λ = 1 o sprite fica de frente para a tela (sem achatamento), mas o topo recua ≈ 1 m e atravessa paredes e troncos atrás do ator; por isso λ < 1.
  - Como a câmera não gira, `right` e `up'` são **calculados uma vez por frame** e compartilhados por todos os billboards de ator do lote (`BillboardBatch`).
  - A normal de iluminação do quad é `−(direção de visão)`, a mesma para todos os atores. A sombra-bolha continua no chão (`GroundDecals`) e não acompanha a inclinação.
  - Colisão, mira e acerto usam a cápsula da simulação, nunca o quad. A inclinação é só visual.
- **Reprodução (`SpriteAnimator`):** avança o quadro corrente conforme a taxa da animação ou sincronizado com a fase de habilidade. Sem alocação por frame; `BillboardBatch` agrupa por textura para minimizar trocas de estado na GPU.
- **Amostragem dos sprites (V23):** as folhas de sprite são carregadas com *mipmaps* (`TextureLoader.LoadPremultipliedWithMipmaps`: cadeia gerada na CPU por média 2 × 2, preservando o recorte alfa) e todo quadro de spritesheet, em qualquer fila do `BillboardBatch` (recorte, translúcido ou aditivo), usa o `SpriteSampler`: `TextureFilter.MinLinearMagPointMipLinear` com *bias* de mip −0,65, minificação linear (sem cintilar quando o sprite encolhe com a distância ou o zoom) e magnificação por ponto (pixel nítido de perto). Decidido com capturas de comparação. Só partículas e decalques usam `LinearClamp` (um sprite translúcido — furtividade, *Eco-Faminto* — não fica borrado).
- **Autoridade de tempo (I-18):** a simulação define as fases do golpe (`windup/active/recovery` em dados, §8.11). A animação **se ajusta**: a cadência de reprodução do spritesheet é escalada para o quadro marcado como `"impact"` no `.json` coincidir com o início de `Active`. A animação nunca decide quando o dano acontece. A lentidão de ataque e habilidade da V87 não altera o trecho sincronizado antes do `"impact"`: vale a partir dele.
- **Variação de pintura corporal por classe** (P11): troca de spritesheet/paleta ou shader de remapeamento de paleta a partir de `classes.palette_variant`, reaproveitando a mesma estrutura de animações.
- **Animação e hit-stop:** o relógio do `SpriteAnimator` usa o tempo **simulado**, então o hit-stop congela o quadro no instante do impacto (*impact freeze*).
- **Feedback de dano e furtividade:** `ActorView` aplica flash de cor/tintura no billboard ao receber dano, ou redução controlada de alfa (passe `TransparentSorted`) quando sob *Cabaça de Fumaça* / *Véu de Cinza* ou para inimigos espectrais (*Eco-Faminto*).

### 8.23 Câmera de cima e mira — `Client/Rendering/Camera`
- **Modelo (D15 — câmera fixa, estilo *Diablo* / *Hades*):** câmera perspectiva em braço fixo:
  - **inclinação φ constante** = 40° abaixo do horizonte (limite superior da faixa de calibração 30°–40° do spike S3). O jogador não altera φ;
  - **guinada ψ_c constante**: a câmera olha para −Z, então o "norte" do Tiled fica no alto da tela e o mapa aparece no jogo com a mesma orientação em que foi montado. O jogador não gira a câmera;
  - **distância D** = `distance_m` (23 m) e campo de visão `fov` fixos; **zoom aprovado (V15):** a roda do mouse só **aproxima**, de `distance_m` até `min_distance_m` (10,5 m), 2 m por clique da roda (`ZoomMetersPerWheelNotch`), com suavização exponencial (`1 − e^(−10·dt)`); nunca afasta além da distância calibrada. Ao aproximar, a antecipação da mira diminui na mesma proporção;
  - segue o jogador **só em translação**, com suavização exponencial (§7.3) e antecipação opcional na direção da mira. *Lock-on* não gira a câmera; ele só marca o alvo.
- **Parâmetros:** `Content/Rendering/camera.json` declara `pitch_deg` (40), `yaw_deg` (0), `distance_m` (23), `min_distance_m` (10,5), `fov_deg` (42), `follow_k` (8,5), `look_ahead_m` (1,4) e `billboard_tilt_fraction` (λ = 0,5, §8.22). Graus só existem no arquivo e são convertidos na leitura (§7.1). São parâmetros de apresentação, não de jogabilidade, e por isso não vão para `balance_constants`.
- **Entrada:** não existem `GameAction`s de rotação ou inclinação de câmera; o zoom lê `InputFrame.ScrollDelta`. O movimento WASD é relativo à tela, que equivale a eixos fixos do mundo (W = −Z).
- **Por que fixa (custo):**
  - a arte é desenhada numa única elevação (§8.22); o zoom não muda φ nem λ;
  - a frente aparente dos atores depende só de ψ, sem caso especial por posição de câmera;
  - o level design no Tiled é WYSIWYG e a oclusão só precisa ser resolvida numa direção de visão;
  - o frustum tem forma constante (o zoom só o encolhe), o que simplifica o frustum culling e o orçamento de desenho;
  - a base dos billboards (§8.22) é calculada uma vez por frame.
- **I-24:** a altura aparente dos sprites de ator é ≥ 90% da altura no mundo: `cos((1 − λ) · φ) ≥ 0,9`, ou seja, `(1 − λ) · φ ≤ 25,8°`. Só depende de φ e λ, então o zoom não a afeta. Um teste unitário valida `camera.json` contra essa regra (e o zoom contra `min_distance_m`), e o teste de conteúdo valida `view_pitch_deg` de cada spritesheet (§8.22).
- **Mira pelo cursor:** raio `r(s) = o + s·d` obtido por `Viewport.Unproject` nos planos *near/far*. A interseção com o terreno é calculada assim:
  1. **marcha** com passo δ = 0,5 m até `r_y(s) ≤ H(r_x(s), r_z(s))`;
  2. **bissecção** de 8 iterações no último intervalo, com erro ≤ δ/2⁸ ≈ 2 mm;
  3. alternativa: o plano `y = y_jogador`.
- **Copas não esmaecem (V16, decisão final):** não há transparência por oclusão de copas nem de construções. Com as árvores na escala da D33 (5–7,5 m, Samaúmas ~9 m, abaixo da câmera) as copas não cobrem o jogador; a folhagem usa `ReferenceAlpha` fixo de 128.
- **Tremor de câmera:** modelo de *trauma* (Eiserloh, GDC 2016): `shake = trauma²`, deslocamento e rotação = `máximo · shake · ruído(t)`, com `trauma` decaindo linearmente (2,2/s), mais um *kick* direcional curto. Disparado só pelo `FeedbackDirector` (porta `ICameraFeedback`, §8.26).

### 8.24 Áudio — `Client/Audio`
- **Mantidos:** `AudioService`, `GameAudioRouter` (Mediator evento → som) e `LoopMixer`. O catálogo de *cues* (`SoundCatalog`) é validado contra as colunas de *cue* do banco e contra os blocos `sfx` das armas.
- **Roteamento (`GameAudioRouter`):** passos (*cue* por material de solo; correndo, volume 1,15 e *pitch* +0,05), esquiva, salto, pouso, entrada na água, dano, golpe básico, disparo e impacto de projétil do jogador, morte, isca de voz do *Eco-Faminto* (`VoiceLureStarted`, posicional na altura da voz), *Rito da Muda*, *Rito das Cinzas* e sons de UI. Golpe de mão nua usa um som fixo de C#.
- **Voz do *Eco-Faminto* (V70/V90):** a *cue* `enemy.echo.voice_lure` usa `enemy_echo_voice_lure_*`, som posicional sem palavras gerado sob a autorização do lote fácil-médio. Ecos não verbais da Entidade (`voice.entity.echo`) estão catalogados, mas sem gatilho de cena até decisão narrativa do dono.
- **Sons elementais e ambientes (V90):** habilidades de Estações, Flora, Mortos e Animais usam as cues de telegrafia, impacto de linha e criação de zona em `GameAudioRouter`. Os emissores Tiled `amb.waterfall`, `amb.stream` e `amb.frogs` são posicionais; `amb.jungle.storm` e `amb.crater.drone` são leitos globais selecionados pelo preset de atmosfera. A cena 2 do prólogo inicia `amb.dusk.silence` após o corte súbito do ambiente anterior. `ToolGranted` toca `tool.canopy_lantern` uma vez ao receber a Lanterna de Copaíba.
- **Som por arma (V42):** cada Empunhadura declara seus sons no próprio `items.effect_json`, num bloco `sfx` com os eventos `swing`, `launch`, `hit_target`, `hit_obstacle` e `expire`; cada evento é uma lista de camadas `{ "cue", "volume" (1), "pitch" (oitavas, 0), "min_variation" (0), "forward_m" (0) }`. `Client/Audio/WeaponSoundBook` lê todos os itens uma vez no boot, indexados pelo `vfx_profile` da arma; bloco malformado gera aviso no log e o teste de conteúdo `WeaponSoundContentTests` confere os blocos do banco. Arma sem sons registra um aviso uma vez.

#### 8.24.1 Física de propagação — `SoundPropagation`
Todo som com posição no mundo — *cue* disparada por evento (`AudioService.Play`) ou laço de ambiente posicional
(`AmbientSoundField`) — passa pelo **mesmo** modelo, para que um passo, um pássaro e a margem do igapó obedeçam
à mesma física. `SoundPropagation` é matemática pura (sem objeto de áudio, sem estado, sem alocação):

`ganho(d) = espalhamento(d) · horizonte(d) · absorção(d) · oclusão`

| Termo | Modelo | Parâmetro por *cue* |
|---|---|---|
| Espalhamento | lei de pressão `1/r` (padrão), `1/r²` ou linear; plano dentro de `MinDistance` | `Rolloff`, `MinDistance` |
| Horizonte audível | `1/r` nunca chega a zero: os últimos 20% do alcance recebem `smoothstep` até zero, garantindo `ganho(MaxDistance) = 0` | `MaxDistance` |
| Absorção do ar | `10^(−dB/20)`, com `dB = dB/m · d` (ar úmido come o agudo) | `AirAbsorptionDbPerMeter` |
| Oclusão | espessura de matéria sólida no caminho, via Beer–Lambert `1 − e^(−L/λ)` (λ = 1,5 m) aplicada com peso por *cue* | `OcclusionStrength` |

- **Estéreo:** `pan = (direção · direita_do_ouvinte) · 0,85 · campoPróximo(d) · difusão(d)`. Uma fonte em cima do
  ouvinte não tem direção (`campoPróximo → 0`) e uma fonte muito distante chega difusa, espalhada pelas copas,
  então a imagem volta a abrir para o centro. O `pan` de um laço é suavizado no `LoopVoice` (passo direto zipa).
- **Doppler:** convenção do OpenAL, `f' = f · (c − v_ouvinte·n) / (c − v_fonte·n)` com `c = 343 m/s`, convertido para
  oitavas (unidade de `Pitch` do MonoGame) e limitado a ⅓ de oitava. **Desligado por padrão** (`DopplerScale = 0`):
  ambiente com oscilação de altura soa defeituoso.
- **Oclusão (geometria):** `ISoundOcclusionProbe`. A implementação de cena (`StaticGeometryOcclusionProbe`) mede os
  metros de bloqueador estático entre os ouvidos e a fonte por `Core/Spatial/GridRaycaster` (interseção exata
  segmento × AABB, com intervalos mesclados — amostragem por pontos atravessa um tronco de 0,7 m sem notar) e
  converte espessura em oclusão. Sem *probe*, o campo é ar livre.
- **I-25:** `ganho` **DEVE** ser monótono não crescente na distância e exatamente 0 em `MaxDistance`; o ouvido na
  posição da fonte **NÃO DEVE** receber `pan` ≠ 0.
- **Mono obrigatório:** o OpenAL ignora posição e `pan` em *buffer* multicanal. Toda *cue* com `Spatial = true` é
  carregada em um canal (`PcmWaveFile`, downmix por média), sem segunda cópia do arquivo em `Content/`.

#### 8.24.2 Ambiente: leitos globais × emissores posicionais
- **`LoopMixer`** mantém só o que **não tem direção** — o leito que soa igual em qualquer ponto da zona
  (chão de floresta, vento, manta distante de grilos à noite), com *crossfade* por `AudioSnapshot`.
- **`AmbientSoundField`** possui o que tem lugar no mundo: cada `AmbientEmitter` tem posição, raios, agenda de
  horário (`Schedules`, compartilhada com o `LoopMixer`) e ganho próprio. Na Clareira, os emissores são derivados do
  que o `WorldBuilder` realmente plantou: bandos nas copas dos bosques mais densos (até 24), grilos sobre a vegetação
  baixa (até 18) e a água ouvida **da margem**: um emissor a cada 28 m no contorno de cada `Water` e ao longo de cada
  `River` do layout (`AmbientSoundField.CreateForWorld`), nunca um ponto no meio do igapó.
- **Desligado por padrão (25/11/2026):** o barramento `Ambience` (leitos do `LoopMixer` e emissores do `AmbientSoundField`) começa em 0% (`UserSettings.AmbienceVolume = 0`); o jogador liga em Configurações › Volume de Ambiente. Efeitos e interface continuam em 100%.
- **Sons à mão (D28):** objetos `AmbientEmitter` do Tiled (cachoeira, sapos num brejo, zumbido de um Selo) entram no mesmo `AmbientSoundField` que os emissores automáticos e disputam o mesmo orçamento de vozes. **Leitos sem direção:** o `LoopMixer` toca os leitos dos presets de atmosfera com os pesos do `AtmosphereField` (§8.20.11), em vez de um conjunto fixo para o mundo todo. Emissor cujo *cue* ainda não tem `.wav` não é criado (cachoeira, sapos e igarapé já estão no mapa e passam a soar quando o áudio chegar).
- **Orçamento de vozes:** no máximo `MaxActiveVoices = 8` laços posicionais. A cada quadro os emissores são
  ordenados por ganho, com bônus de 1,3× para quem já tem voz (histerese — evita dois emissores empatados roubando
  a mesma voz na fronteira). Emissor fora de alcance ou fora de horário faz *fade out* e devolve a voz após 3 s.
- **Estruturas também emitem:** a Fogueira de Pedra recebe um emissor no mesmo ponto em que recebe o fogo
  (`PlaceStructures`), com `1/r²` e alcance curto. O Selo de Raiz tem *cue* (`amb.root.seal`) e ganha emissor
  quando os selos tiverem posição no mundo (Fase 1, Tiled).
- A oclusão de cada emissor é reamostrada a cada 0,25 s, não por quadro.
- **I-26 (papel do id):** um id de *cue* serve a **um** papel. `bed_day_cue` e `bed_night_cue` dos presets de
  atmosfera (`atmospheres.json`) **DEVEM** apontar para *cue* de leito (`Spatial = false`, barramento `Ambience`);
  id de emissor posicional **NÃO DEVE** aparecer nesses campos.
- **I-27 (*cue* resolvível):** toda coluna de *cue* do banco (`skills.sfx_cue`, `npcs.voice_cue`,
  `dialogue_lines.voice_cue_override`) e todo `cue` dos blocos `sfx` das armas **DEVEM** estar nulos ou
  conter um id existente no `SoundCatalog`; `zones.combat_music_cue` e `enemies.music_cue`
  **DEVEM** ser assets `audio_music` do
  `GDD_ASSETS.json`. Os ids de *cue* usados por conteúdo fora do banco (ex.: `prologue_scenes.json`) seguem a
  mesma regra. I-26 e I-27 são verificadas por `Content.Tests/AudioCueContentTests` (os blocos `sfx` das armas, por
  `WeaponSoundContentTests`).
- *Cue* catalogada cujo `.wav` ainda não foi entregue registra uma linha no log na inicialização e fica em
  silêncio — o log serve de lista de pendências de áudio (`GDD_ASSETS.json`, `Content/Audio/CREDITS.md`).
- **`DebugOverlay`** mostra `voices`/`loops` do `AudioService` e `Ambience: ativos/total` da cena.
- **Música (V44, V84):** `MusicDirector` (dono único, criado pelo `GameHost`) toca a música que a cena pede (`IScene.MusicCue`, lida de cima para baixo por `SceneStack.MusicCue`, então um menu aberto sobre o jogo mantém a música ativa) e faz *crossfade* de 2,5 s (`MusicDirector.CrossfadeSeconds`) quando ela muda. Cada faixa é um `OggMusicVoice`: OGG Vorbis decodificado pelo **NVorbis** (MIT, aprovado na V84) em blocos de 4096 quadros na thread principal e enviado a um `DynamicSoundEffectInstance` em laço; nunca fica inteira em memória como PCM. Durante exploração, a cena pede silêncio (V89). Quando ao menos um inimigo vivo está em `Chase`, `Attack` ou `Recover` perseguindo o jogador, a faixa muda para `zones.combat_music_cue`; se um chefe engajado declara `enemies.music_cue`, ela tem prioridade. Ao fim da perseguição, a faixa atual continua por `balance_constants.combat_music_exit_delay_s` (2 s, V88) antes de silenciar novamente. Volume: barramento `AudioBus.Music` (`UserSettings.MusicVolume`, padrão 100%, linha "Volume da Música" em Configurações › Geral) × volume geral, aplicado a cada quadro. Um asset sem arquivo ou que não decodifica toca silêncio e vai ao log uma vez; o jogo nunca falha por falta de música. As faixas `aud_mus_miniboss` e `aud_mus_final_boss` permanecem pendentes no catálogo de assets e ficam em silêncio até serem produzidas; a faixa final catalogada cobre as duas fases do confronto. Testes: `Client.Tests/MusicTests`.
- **Transição entre regiões:** os leitos de ambiente fazem *crossfade* pelos pesos de atmosfera (§8.20.11, §8.24.2), não pelo retângulo da região.
- **Formatos:** SFX em WAV PCM 16 bits; ambiente em WAV em laço sem estalo (Portão 3); música em OGG (quando entrar).

### 8.25 UI e localização — `Client/UI` + `Scenes/Gameplay/RpgHudOverlay`
- **Camada de UI (V39):** `Client/UI` guarda o que é compartilhado por todas as telas e testável sem GPU:
  - `UI/Screens/ScreenLayouts` — **um** record com a geometria de todas as telas (Bornal, Raízes, Totem, Mapa, Cabana, Fogueira, Rito das Cinzas, Quadro de Incumbências, pausa e diálogo), montado uma vez por `UiViewport` (`ScreenLayouts.For(viewport)`) e usado igualmente pelo desenho, pelo *hover* e pelo clique, para que o que se vê seja o que se clica. `UiViewport` = largura e altura virtuais (`DisplayService.UiWidth/UiHeight`), com `CenteredPanel` e o deslocamento do canvas 1280 × 720. Arquivos por tela: `BagScreenLayout`, `ListScreenLayouts`, `SkillTreeScreenLayout`, `TotemScreenLayout`, `WorldMapScreenLayout`, `MapBorders`.
  - `UI/Presenters` — convertem estado do `Core` em texto e números: `ItemStatsPresenter`/`SkillStatsPresenter` (`StatPresenters`, com o tom `StatTone.Penalty` para o que piora a habilidade), `SkillEffectViews` (o que as telas mostram do efeito de cada habilidade, projetado uma vez do `SkillEffectCatalog`; os efeitos de itens vêm do `ItemEffectCatalog` do `Core`), `ControlHints` (toda dica que nomeia teclas), `KeyLabels` (nome da tecla atual de cada ação), `UiNumberFormat` e `TotemVfxStyles` (a prévia do Totem lê as mesmas tabelas que o jogo desenha: `AttackVfxPresets` para as armas e `ElementVfxPalette` para as habilidades, V24).
  - `UI/Hud/HotbarModel` — células da hotbar (4 habilidades, V28), atalhos e ciclo de seleção. `UI/Widgets` — `UiTextLayout` (medir, quebrar e truncar com cache) e `HexColor`.
  - O desenho fica em `Rendering/Ui/AmazoniaUiTheme.*` (painéis, orbes, molduras) e em `Scenes/Gameplay/RpgHudOverlay.*` (HUD e modais). Testes: `Client.Tests/HudLayoutTests`, `UiPresenterTests`, `ControlHintTests` e `SkillTreeScrollTests`; `Content.Tests/PresenterContentTests` e `SessionUiCommandTests` (com o banco real).
- **Modelo:** espaço virtual 1280×720 escalado por `DisplayService` (`s = min(W/1280, H/720)`). Foco em **mouse e teclado**; gamepad fica para depois da v1 (A-2, D16). Telas emitem **comandos** para os serviços do `Core` (`RpgSessionController.UiCommands`: equipar, desequipar, reparar, comprar, vender, atribuir à hotbar, desbloquear nó) e nunca mutam estado diretamente.
- **Navegação em menus (V26, V52):** setas e WASD sempre navegam (`Navigate*`, fixas), Esc cancela, independentemente do remapeamento (§8.3). Nos menus de entrada, no Prólogo e no diálogo confirma-se com Enter ou Space (`MenuConfirm`); na pausa e nos modais do jogo, só com Enter ou clique (`Confirm`). O *hover* só move a seleção quando o mouse se mexe.
- **Números (V27):** todo número exibido passa por `UiNumberFormat`: vírgula decimal e ponto de milhar do PT-BR, independentemente da cultura do sistema ("1,5 s"); formatos `Integer`, `Decimal` (`0.#`), `Fixed1`, `Signed`, `Clock` (mm:ss) e unidades das chaves `ui.unit.*` (`Seconds`, `Meters`, `Percent`…). Número de balanceamento nunca vai escrito no texto do `pt-BR.json`: entra por parâmetro.
- **Dicas com teclas:** textos de dica são modelos com parâmetros posicionais `{0}`, `{1}`… (ex.: `ui.pause.hint`). Cada dica que nomeia teclas é **uma** linha de `UI/Presenters/ControlHints` (`ControlHint(chave, teclas…)`, lista `ControlHints.All`): a tecla de uma ação remapeável vem das teclas atuais, a de uma ação fixa vem das teclas fixas do `InputBindings` (`KeyRef.Fixed(ação, índice)`, ex.: Enter e Space do `MenuConfirm`), e Space só aparece onde ele confirma. `KeyLabels.Hint` injeta os nomes, com cache até um remapeamento. A apagar perfil tem o modelo próprio `ControlHints.ProfilesDelete`. Tecla escrita no texto é defeito; restos conhecidos estão na PI-6.
- **Mapa da Mata-Mãe (V19):** gerado inteiro a partir do `WorldLayout`, sem textura pintada: `Rendering/Ui/WorldMapImage.Build` pinta em memória, a 1 px/m, tons de chão, trilhas, água e margem, relevo e curvas de nível a cada 4 m (mais fortes a cada 20 m), e uma versão dessaturada e hachurada para as regiões seladas; nada vai para o disco. As bordas são homogêneas: `UI/Screens/MapBorders.Compute` emite cada trecho de fronteira **uma única vez** (borda compartilhada = uma linha), dividido onde o vizinho muda, e todos os trechos são desenhados pelas mesmas duas passadas (sombra de 3 px e linha de 1 px) com uma só transformação.
- ***Raízes do Caminho* (V61):** a árvore (raiz + um Grau por linha: 2, 4, …, 14) rola dentro do `SkillTreeScreenLayout.TreeViewport`, que mostra **4 Graus por vez** (`VisibleTiers`) no tamanho cheio dos cartões (o texto nunca encolhe, pedido do dono). `UI/Screens/SkillTreeScroll` prende o alvo a Graus inteiros e aproxima a posição em forma fechada (~0,15 s por Grau); desenho, *hover* e clique leem a mesma posição. A roda do mouse ou as teclas fixas W/S e setas rolam um Grau; bordas esmaecidas, setas e um trilho fino com o polegar mostram o que está escondido. Ao abrir, a tela vai ao Grau mais baixo com um nó desbloqueável agora (senão ao último Grau com nó desbloqueado, senão à raiz) e esquece a rolagem ao fechar. Todo nó pende do tronco central (pai = raiz). O cartão marca o tipo (`ui.skill.kind_passive` "Habilidade Passiva", `ui.skill.kind_modifier` "Modificador", Maestria) e o custo em pontos do ápice; a dica do modificador lista as habilidades-alvo; um multiplicador que piora a habilidade aparece com o tom de penalidade, nunca como bônus. Na HUD, todas as passivas, modificadores e Maestrias desbloqueados viram **um** selo agrupado (`ui.status.passives_group_title`) depois dos efeitos com tempo, com os nomes listados só no *hover*.
- **Marcador dos moradores:** desenhar o ícone `marker_quest` do atlas acima de cada morador visível. Usar brilho dourado quando ele oferece uma incumbência disponível ou está ligado à incumbência ativa; usar tom cinza quando resta apenas conversa. O marcador permanece mesmo com nomes dos moradores ocultos.
- **Ordem de produção das telas (P43):** Escolha do Caminho → Bornal → Raízes do Caminho → Quadro de Incumbências → Cabana de Troca → Caixa de Diálogo.
- **Localização:**
  - textos de conteúdo vêm das colunas do banco;
  - textos de interface vêm de `pt-BR.json`, com chaves hierárquicas em inglês (`ui.bag.title`).
  - Chave ausente aparece como `⟦ui.bag.title⟧` em DEBUG e faz o teste de conteúdo falhar; chave sem uso é removida (V48).
  - Quebra de linha gulosa, O(n) no número de glifos.
- **Preferências:** `UserSettings` persiste em `settings.json` volumes, tela cheia, resolução (1280×720, 1600×900 ou 1920×1080), VSync, dificuldade padrão, teclas, nomes de moradores, modo de lançamento (`hold_to_aim` ou `instant`) e `ShowRangedAttackIndicator` (padrão `false`). JSON legado sem uma chave mantém o padrão; JSON inválido é movido para `settings.json.bad-<UTC>` (cada arquivo ruim guarda o próprio nome, com `-n` se repetir) e valem os padrões; a gravação é atômica (arquivo `.tmp` + troca).
- **Apagar perfil (R6-06):** Apagar (botão ou Del) abre a confirmação com o foco em Cancelar (`Scenes/Profiles/ProfileDeleteConfirmation`); só Confirmar apaga, por clique ou Enter/Space com o foco nele. Enquanto está aberta, setas e A/D (e W/S) movem o foco entre os dois botões; Del de novo, Esc ou confirmar em Cancelar fecham. Nenhuma sequência só da tecla Del apaga.
- **Fonte:** `BitmapFont` (`font_ui`) mantida. Teste de cobertura de glifos sobre todo o texto PT-BR (§11.4).

### 8.26 Retorno audiovisual (*game feel*) — `Client/Presentation/Feedback`
- **Dono único (V37):** o `FeedbackDirector` é o **único** lugar que transforma eventos de domínio em hit-stop, trauma e *kick* de câmera, flash de dano, números flutuantes e VFX. Regra de jogo nunca cria partícula nem chama a câmera.
- **Contrato:** `FeedbackDirector(GraphicsDevice, EventBus, FeedbackPorts, VfxAssetPaths, GameDataSet?, Func<float,float,float>? alturaDoChão)`. `FeedbackPorts(ICameraFeedback Camera, Action<float> TriggerHitStop, Func<ActorId?> PlayerId, Func<bool,float> WeaponHitStopMultiplier, ITextProvider Text, ILog Log)`: a câmera entra pela porta `ICameraFeedback` (`AddTrauma`, `AddDirectionalKick`) e o hit-stop por `TriggerHitStop` → `GameClock.HitStop`. Métodos chamados pela cena: `Update(simDt, realDt, α, …)`, `UpdateAmbient`, `QueueGroundDecals`, `DrawSkillSurfaceGround`/`Volumetric`, `QueueParticles`/`QueueAdditiveParticles`, `ClearTransientEffects` (teleporte), `GetHitFlash`, `ResolveMeleeStrikePoint`. O α que `Update` e os `Queue*` recebem é o α de desenho da cena (§6.1): rastros, partículas de projétil e overlays de status saem de onde o ator ou o projétil é desenhado no quadro.
- **Sistemas que ele possui:** `ParticleSystem` (pool por dono: combate 960 — os 768 do combate mais os 192 do antigo pool de status, que agora dividem esse anel —, habilidades 256, fogueira 192, folhas 224), `AttackVfxSystem` (ataques básicos por `vfx_profile`, com a tabela pública `AttackVfxPresets`), `SkillVfxSystem` (+ atlas, presets, telegrafias, zonas, malhas e `SkillVfxSurfaceRenderer`), `ActorStatusVfx`, `VoiceLureVfx`, `FootprintDecals`, `RespecRitualVfx`, `FallbackAreaMarkers`, `CampfireVfx`, `FallingLeavesVfx`, `CombatFeel` (com `HitStopTuning`), `FloatingCombatText` e `HitFlashTracker`. Cores por elemento em `ElementVfxPalette`: os 5 IDs de elemento (`stone`, `seasons`, `flora`, `dead`, `animals`) são *tags* estáveis de jogo permitidas nessa tabela (V57), e o teste de conteúdo `EveryElementAndZoneTagOfTheSeed_HasItsOwnPreset` confere a tabela contra os elementos e as `zone_tag` do banco. A mesma paleta dá a cor de cada status (`ResolveStatus`); o `ActorStatusVfx` (Lentidão, Eletrocutado, Atordoado, Marcado, Enfraquecido, Escudo e a aura de "enraizado" do `KnockbackImmune`) emite no pool compartilhado do `ParticleSystem`, com `VfxColor` e o atlas comum.
- **Eventos assinados:** passos, esquiva, salto, pouso, entrada na água, golpe básico (início e resolução), projéteis do jogador, `DamageApplied`, `AbilityCast`, telegrafias e zonas de habilidade, linha, *dash* e condução, `ActorKilled`, `ItemConsumed`, `LevelUp`, `RootSealOpened`, `SealStoneAligned`, `BossPhaseChanged`, `RespecPerformed`, `AshRitePerformed`, `ToolUsed` (o evento já traz `HidesUser`, do efeito tipado, então o diretor não lê JSON), `KnockbackApplied` (derrapagem de poeira, §8.12) e, da isca de voz (V70), `VoiceLureStarted`, `VoiceLureEnded` e `AmbushStruck`.
- **Hit-stop (`CombatFeel` + `HitStopTuning`, V67):** só golpes que envolvem o jogador e tiram vida (`CombatFeel.HurtsTarget`). Todo número é uma linha de `balance_constants`, lida uma vez por `HitStopTuning.FromData` (falha rápida); sem banco (`HitStopTuning.None`) nada congela.
  - Golpe que o jogador dá ou recebe: `hit_stop_s` (0,05 s) × peso da arma do golpe do jogador (`hit_weight` no `effect_json`: leve `hit_stop_light_mult` 0,55; médio ou sem peso `hit_stop_medium_mult` 1,0; pesado `hit_stop_heavy_mult` 1,35; ataque básico à distância `hit_stop_ranged_basic_mult` 0,25, para o arqueiro não travar enquanto recua; golpe recebido: 1) × `hit_stop_critical_mult` (1,4) num crítico.
  - Linha do jogador que acerta alguém: `hit_stop_s` × `hit_stop_line_strike_mult` (1,15); condução por zona molhada: `hit_stop_s` × `hit_stop_conduction_mult` (1,35).
  - Golpe de dano 0 não mostra número, flash, tremor nem hit-stop. Se o escudo absorveu tudo, mostra um brilho de escudo (`EmitShieldAbsorb`); se o portão de vida de um chefe segurou o golpe (V62, `DamageApplied.HeldByHealthGate`), mostra o pulso "a forma resiste" (`EmitGateResist`, V81).
  - Testes: `Content.Tests/FeedbackDirectorRoutingTests` (valores do banco, pesos e condução).
- **Números e flash:** `FloatingCombatText` (dano, crítico, cura e recuperação subindo, com leque para golpes empilhados em 0,25 s; desenhado no passe `Ui`); `RegenTracker` (V94: toda recuperação de Vitalidade ou Seiva de qualquer ator — extratos, Fogueira, regeneração passiva e o que vier depois — vira um “+N” sobre o avatar, somado a cada 0,5 s, ou a cada 1,5 s quando é só a regeneração passiva de Seiva; Vitalidade à esquerda, Seiva à direita; mudança de máximo e teleporte não contam); `HitFlashTracker` (flash branco de 0,14 s por ator).
- **VFX com malhas 3D (D56):** os efeitos de habilidade podem usar malhas 3D estáticas leves (`Content/Vfx/Meshes/vfx_{pillar,ring,vortex,dome}.obj`, asset `vfx_five_elements`) desenhadas com o shader `skill_vfx_surface`, além de spritesheets e partículas. Personagens, criaturas e itens continuam 2D (D2).
- **Névoa e rajada (V21, V73):** o visual de uma zona é decidido primeiro pela `zone_tag` (`ElementVfxPalette.ZoneTagStyles`), depois pelo visual sem *tag* do elemento e por fim pela paleta de área do elemento.
  - `wet` (*Atoleiro da Cheia*): poça, chuva e bolhas; é a única *tag* que conduz (§8.12).
  - `gust` (rajada da *Dádiva das Estações*, `gift_seasons_gust`, V73): redemoinho de vento próprio (`SeasonsGustZone`, `SkillZones.EmitGust`) — riscos e lufadas em três braços que giram com o aro, folhas do chão levantadas e um borrifo fino lançado da borda; sem poça e sem chuva. É **só visual**: nenhuma regra lê a `gust`, ela não conduz e a zona só desacelera como qualquer `ground_zone` (`slow_ratio`; intensidade do visual mantida na V82). Vitrine DEBUG: `AMAZONIA_DEBUG_COMBAT=seasons_gust` (§8.27).
  - Sem *tag* (*Névoa Cega*): visual próprio de névoa (fiapos de vapor rasteiros e partículas claras), sem poça.
  - Testes: `PresentationVfxTests` (redemoinho distinto da névoa e sem efeito de jogo; giro no sentido do disco), `Core.Tests/CombatAndAbilitiesTests` (`gust` não conduz).
- **Isca de voz (V70, `VoiceLureVfx`):** enquanto uma isca dura, três anéis claros e frios ondulam no ar, na altura de uma boca (~1,45 m do chão), onde a voz está — um ponto que guarda o deslocamento em relação ao inimigo **desenhado** (α de desenho, §6.1) —, com entrada e saída suaves; uma isca disparada ou interrompida esmaece rápido. Quando a isca é disparada, o golpe de emboscada acende um anel rápido sobre o atacante (`AmbushStruck`). *Billboards* aditivos e sutis (passe `Additive`), que se leem no *Breu* sem iluminá-lo; avançam no tempo simulado da apresentação (a duração da isca é de jogo). Só o `FeedbackDirector` os dirige. Testes: `Content.Tests/VoiceLureContentTests`.
- **Vaga-lumes (V22, D46):** `FirefliesVfx` + `FireflySwarm`, colônias em `Content/Rendering/fireflies.json` (`prop_habitats`: Samaúma raio 5,2 m × 8, Castanheira 4,2 m × 6) mais colônias geradas na margem dos rios e da água. Andar perto não assusta; correr ou esquivar a menos de 3,4 m (velocidade horizontal acima de 1,15 × `player_move_speed_mps`) faz o grupo fugir para cima; muito perto, só desviam.
- `ParticleSystem`: CPU, com pool e presets em C# (sem formato JSON extra, D16). Desenho via `BillboardBatch` nos passes `TransparentSorted` e `Additive`.
- **Testes:** `Content.Tests/FeedbackDirectorRoutingTests` (inclusive o hit-stop por tipo de golpe, V67), `PresentationVfxTests`, `VoiceLureContentTests`, `CombatVfxRoundTwoTests` (derrapagem do empurrão, escudo, chegada do Rito, paleta das Estações, status no pool comum, aura de imunidade só na janela, prévia do Totem com as tabelas do jogo, overlays de status no ator desenhado); `Client.Tests/DrawInterpolationTests` (telegrafia no inimigo desenhado, acerto na posição crua).

### 8.27 Instrumentação — `Client/Debug` (somente DEBUG)
O `.csproj` exclui `Client/Debug/**` do build Release (`<Compile Remove="Debug\**\*.cs" />`); todo código que lê variável de ambiente fica sob `#if DEBUG`.

- `DebugOverlay` (F3, tecla fixa): FPS, tempo de frame (média e p99 numa janela de 600 quadros), contagens de GC por geração e heap, *cues*/vozes/laços do áudio, emissores de ambiente, posição e superfície do jogador, instâncias e bloqueadores da natureza, hora, camada viva do solo (células, desgaste, lama), lama nos pés e pegadas, flora danificada, estação, nível d'água e chuva, estado da água em GPU (Navier-Stokes, refração, tempo de CPU, perturbadores) e se o `DevMode` está ligado.
- `ScreenshotCapture` (F12): grava o backbuffer em `<dados do usuário>/screenshots/shot_yyyyMMdd_HHmmss_fff.png`.
- `DevMode` (substitui o `DevCommands` previsto): ligado pela tela de título ou por `AMAZONIA_DEV_MODE`. Abre todos os Selos de Raiz (salvo `AMAZONIA_DEBUG_LOCK_ZONES=1`); numa sessão nova dá todas as ferramentas, pilhas cheias de consumíveis, 5 Pergaminhos de Benzedura, 5.000 de Âmbar e escolhe a classe; com classe, sobe ao nível máximo com +20 pontos de atributo e +10 de habilidade, desbloqueia a árvore, Maestria e Dádivas, preenche a hotbar 1–4, dá todo equipamento e enche Vitalidade e Seiva. Num save existente só abre as zonas e completa o equipamento. Também permite trocar de caminho no Totem e nas Raízes. Em Release, `_devModeEnabled` é a constante `false`.

**Variáveis de ambiente (todas DEBUG):**

| Variável | Valores | Efeito |
|---|---|---|
| `AMAZONIA_DEV_MODE` | `1` ou `true` | Liga o `DevMode` no boot |
| `AMAZONIA_DEBUG_LOCK_ZONES` | `1` | Mantém os Selos de Raiz fechados mesmo com `DevMode` |
| `AMAZONIA_DEV_CLASS` | `<class_id>` habilitado | Classe inicial das sessões novas do `DevMode` (padrão: a primeira classe habilitada) |
| `AMAZONIA_DEBUG_START` | `gameplay` ou `prologue[:n]` | `gameplay`: sessão descartável no perfil 3, sem tela de carga e sem nenhum save automático (nem por tempo nem ao fechar); `prologue[:n]`: abre o Prólogo no cartão `n` (base 1) e termina no menu |
| `AMAZONIA_AUTO_SCREENSHOT_S` | `s[,s…]` (> 0) | Capturas automáticas tantos segundos após o boot |
| `AMAZONIA_DEBUG_COMBAT` | `1`, `passive`, `seasons`, `seasons_night`, `seasons_gust` | `1`: teleporta ao primeiro inimigo e golpeia a cada 0,6 s; `passive`: fica entre os dois primeiros inimigos sem atacar; `seasons`/`seasons_night`: vitrine das habilidades de Estações — zona molhada e depois a linha de tormenta que conduz (de noite força o período noturno); `seasons_gust`: lança de novo a zona `gust` da *Dádiva das Estações* sempre que a recarga deixa (V73) |
| `AMAZONIA_DEBUG_TELEPORT` | `x,z` | Teleporta uma vez para o ponto |
| `AMAZONIA_DEBUG_MODAL` | `map`, `ash_rite`, `bag`, `skill_tree`, `totem` (ou `class`) | Abre o modal uma vez |
| `AMAZONIA_DEBUG_OVERLAY` | `1` | Abre o `DebugOverlay` (FPS, tempo de quadro) já no boot, para medir o ritmo de quadros sem teclado |
| `AMAZONIA_DEBUG_TOD` | hora (`float`) | Hora inicial (padrão 10,5) e sobrepõe os períodos forçados de missão (capturas noturnas) |
| `AMAZONIA_WATER_NS` | `0` | Desliga a simulação Navier-Stokes da água |
| `AMAZONIA_WATER_REFRACT` | `0` | Desliga a refração da água |

- Fora do jogo: `AMAZONIA_REFERENCE_CONTENT_DB` (só testes: banco de referência gerado pelo CI, §9.4). O jogo lê ainda `XDG_DATA_HOME` (`AppPaths`, Linux) — use um diretório de rascunho para nunca tocar saves reais ao testar.

---

## 9. Pipeline de conteúdo e assets

### 9.1 Formatos de runtime
| Tipo | Formato | Loader | Fonte de autoria |
|---|---|---|---|
| Personagens, NPCs, inimigos, chefes, fauna, itens/coletáveis | `.png` + `.json` (spritesheet HD-2D, com *mipmaps*) | `SpriteSheetLoader` (`Animation/SpriteSheet.cs`) | Prompts D18 → `content-src/art/**/raw/` → `tools/pack_{protagonist,npc,prop}_sheets.py` (D19); Aseprite/Krita para retoques |
| Objetos 3D selecionados (árvores, rochas, estruturas) | `.obj` + `.png` (malha estática) | `ObjModelLoader` | Blender, packs CC0 |
| Ícones e kit de HUD (atlas) | `.png` + `.json` (`icons` em grade ou `pieces` com 9-slice) | `UiAtlas` | Prompts D18 → `tools/pack_ui_art.py` (D19) |
| Retratos de diálogo | `.png` 256×256 por NPC (+ variantes por `portrait_mood`) | `PortraitCache` | Prompts D18 → `tools/pack_portraits.py` (D19) |
| Texturas de terreno, UI e VFX | `.png` (sRGB para cor; linear para máscaras) | `TextureLoader` | Krita/GIMP/Aseprite |
| Relevo (global) | `.r16` + `.json` de metadados | `HeightfieldReader` | Formas no Tiled → `tools/build_heightmap.py` (D24) |
| Mundo e regiões | `.world` + `.tmj` | `TiledWorldReader` (DotTiled, MIT, isolado por adaptador) | Tiled |
| SFX / ambiente | `.wav` PCM 16 bits | `AudioService` | — |
| Música (planejada, V44) | `.ogg` | ainda não existe (§8.24) | — |
| Shaders | `.mgfx` (GLSL → MGFX v11), catálogo `shader` | `ShaderLoader` | `tools/build_shaders.py` |
| Fonte | `.png` + `.json` | `BitmapFont` | `tools/make_font.py` |
| Dados | `.db` gerado de `.sql` | `SqliteGameDataSource` | `data/seed/*.sql` |

### 9.2 Catálogo como fonte de verdade
- `AssetCatalog` lê `GDD_ASSETS.json` (copiado para a saída do build) e resolve `asset_id → path`.
- O código pede um ID (`AssetCatalog.ResolvePath`, `ResolveSpriteSheet`, `ResolvePortrait`, `ResolveProtagonistBody`…), nunca um caminho (**I-19**). Os poucos arquivos fixos sem ID próprio (banco, `pt-BR.json`, cópia do catálogo, pastas de áudio das cues, pasta do mundo Tiled e os parâmetros de `Content/Rendering`: `camera.json`, `atmospheres.json`, `fireflies.json`) ficam em `Client/Assets/ContentFiles`; a fonte `font_ui`, o emblema `app_icon` e as texturas de superfície da UI (`ui_surface_textures`) saem do catálogo; `ShaderLoader` resolve os shaders. O teste `Only_client_assets_builds_paths_into_the_content_folders_it_owns` impede novos caminhos de `Rendering`, `Audio`, `World`, `Fonts` e `Localization` fora de `Client/Assets`. Restam na pendência PI-11 o shader `skill_vfx_surface.mgfx` e as folhas de `Sprites/Fauna` abertos por caminho na `GameplayScene`.
- **Ação AC-1 (atualizada em 25/11/2026, D2 revisada):** catálogo v1.3 aponta `char_*`, `mob_*`, `boss_*`, `fauna_*`, `nat_collectible_herbs` e `str_fear_clue_props` para spritesheets `.png + .json` em `Content/Sprites/`; apenas objetos de cenário selecionados (natureza e estruturas) usam `.obj + .png`.

### 9.3 Política de componentes e assets de licença aberta
**Componentes de software** (todos ligados ao executável):

| Componente | Licença | Compatibilidade com distribuição comercial fechada |
|---|---|---|
| MonoGame | Ms-PL | Sim |
| Microsoft.Data.Sqlite / SQLitePCLRaw / SQLite | MIT / Apache-2.0 / domínio público | Sim |
| DotTiled | MIT | Sim |
| NVorbis 0.10.4 (música em OGG, V44; aprovado na V84) | MIT | Sim |
| xUnit (só testes) | Apache-2.0 | Não distribuído |

- `SharpGLTF` deixa de ser dependência da v1 (sem skinning 3D). `NetArchTest`, `FsCheck` e `Stryker.NET` são dispensados na v1 (D16).
- O editor Tiled é GPL, mas é usado só como ferramenta; os arquivos `.tmj` são nossos e o editor não é ligado ao jogo.
- **Regra:** biblioteca com licença copyleft forte (GPL/AGPL) **NÃO DEVE** ser ligada ao executável.

**Assets de terceiros:**
- Preferência por **CC0**. CC-BY é aceito com atribuição em `CREDITS.md`.
- Proibidos: **NC** (não comercial), **ND** (sem derivações) e licença desconhecida.
- Todo asset **DEVE** ter `license_or_source` preenchido em `GDD_ASSETS.json` antes de `status = "done"`. Isso é verificado por teste.
- Fonte recomendada para protótipo e spike: spritesheets CC0 (ex.: OpenGameArt / Kenney / Liberated Pixel Cup com licença compatível) e packs 3D CC0 da Quaternius para natureza/estruturas.

### 9.4 Construção do banco de conteúdo
```
docs/database_schema.sql (Parte 1) + data/seed/NNN_*.sql
        └─► dotnet run --project tools/DataBuilder
               1. cria um banco temporário e aplica o schema e os índices de conteúdo
               2. aplica seeds em ordem lexicográfica
               3. PRAGMA foreign_key_check ; integrity_check
               4. grava Content/Data/game_data.db de forma atômica (arquivo temporário + rename)
```
- O `.db` gerado é versionado para rodar após o clone. O schema e os seeds em texto são a fonte de verdade (D16). O CI gera uma referência com `--output` fora da árvore de trabalho e o teste `GeneratedContentTests` (variável `AMAZONIA_REFERENCE_CONTENT_DB`) compara tabelas, índices e dados com o banco versionado. Posições espaciais continuam somente nos mapas Tiled.

### 9.5 Geração de sprites e arte com o Codex (técnica padrão — D18/D19)
Técnica validada em 25/11/2026 na produção do protagonista, dos 7 moradores, de 11 retratos, de 75 ícones, do kit de HUD, do cursor, de props e dos Rastros de Medo. O conteúdo dos prompts continua em `docs/prompts/`; esta seção define **como** gerar, recuperar falhas, empacotar e validar.

#### 9.5.1 Ferramenta e comando
- Gerador: **Codex CLI** (`codex exec`) logado na conta ChatGPT, com a ferramenta `image_generation` (GPT-image). Cada imagem consome cota do plano.
- Uma chamada = **uma imagem**, gravada como arte crua em `content-src/art/<grupo>/raw/<nome>.png` (fora do build; versionamento em D23):

```bash
{ echo "Use your image_generation tool to generate ONE PNG image and save it to <saída> (do not crop, edit or post-process it, and do not touch any other file)."
  echo "Image prompt:"; cat <bloco_de_estilo.txt>; cat <prompt_do_asset.txt>; } \
| timeout 900 codex exec --ephemeral -s workspace-write -C <raiz do repo> \
      -c features.image_generation=true -i <referência.png> [-i <outra.png>] -
```

- O prompt **DEVE** ir por stdin (`-`), nunca como argumento. As referências vão com `-i` (aceita várias).
- **RECOMENDADO:** no máximo 5–7 chamadas em paralelo (`xargs -P`). Cada chamada **DEVE** ter `timeout 900`.

#### 9.5.2 Composição do prompt
1. **Bloco de estilo** copiado literalmente de `docs/prompts/00_style_guide.md`:
   - §1.1 para sprites de mundo (câmera 40°);
   - §1.2 para ícones, UI e retratos (vista frontal);
   - §1.3 para VFX;
   - linha de câmera trocada por "vista de cima a 90°" para decalques de chão.
2. **Prompt do asset**, copiado do arquivo do grupo em `docs/prompts/`. O texto enviado descreve o objeto **em inglês e sem nomes PT-BR**: isso evita texto desenhado na imagem e palavras proibidas (`GDD_DICIONARIO.md` §1).
3. **Layout explícito**, sempre dito no prompt:
   - grade com linhas e colunas contadas: "3 rows × 4 columns"; para animação, linhas = direções (`S, SE, E, NE, N`, ou `S, E, N` em 4 direções) e colunas = quadros;
   - "generous empty space, nothing touches";
   - "same size in every frame, feet on the same baseline";
   - "fully transparent background; no text, no grid lines, no labels".
4. **Regras de lore** escritas no próprio prompt quando houver. Ex.: Kauê normal "trustworthy gentle mentor, no glowing eyes".

#### 9.5.3 Cadeia de referências (consistência)
- A **primeira imagem de cada personagem é a folha de referência** (`ref_base.png`, vistas paradas). Ela **DEVE** ser aprovada por um humano antes das animações. Toda animação e todo retrato anexa essa referência.
- **Personagens novos** anexam o `ref_base.png` do protagonista **só como referência de estilo e escala**, com a frase "do NOT copy the boy's design".
- **Variantes** anexam a imagem aprovada da qual derivam:
  - retrato revelado ← retrato calmo;
  - eco de Yara ← retrato em lembrança;
  - quadros degradados ← quadros normais.
- **Objetos do enredo** anexam a arte já aprovada do mesmo objeto. Ex.: colar de Yara, Amuleto de Osso-e-Cipó.
- **Correção pontual** = regerar **só a peça errada** como imagem única, anexando a folha original. O empacotador a usa como *override* (ex.: `override_harpia_swoop.png`).

#### 9.5.4 Etapas e aprovação humana
- **Antes de qualquer geração**, o agente **DEVE** listar o que será gerado e aguardar o OK humano: cada imagem, o conteúdo, o ID do catálogo e o destino.
- **Personagens** seguem esta ordem, com conferência visual entre as etapas: referência → aprovação → animações → empacotamento + validação → retratos.
- **Arte com spoiler** (ex.: `portrait_master_kaue_revealed`, `portrait_mother_yara_echo`) só com OK explícito. Ela fica fora de material público até o lançamento (`docs/prompts/README.md` §5).

#### 9.5.5 Falhas conhecidas do Codex e recuperação
| Sintoma | Causa observada | Tratamento |
|---|---|---|
| Arquivo de saída com 0 bytes ou PNG truncado | O Codex tentou gravar por base64 via shell/stdin e falhou | Recuperar a imagem já gerada (abaixo); **não** regerar |
| Log com `Argument list too long` e processo parado | Base64 passado como argumento de comando | `timeout 900`; recuperar a imagem já gerada |
| Várias imagens para uma chamada | O Codex regera sozinho após falhar ao gravar (até 3×, com custo de cota) | Escolher a melhor entre as geradas |

- **Recuperação:** o Codex guarda toda imagem gerada em `~/.codex/generated_images/<session id>/`. O `session id` aparece no início do log da chamada. O script de geração **DEVE** validar o PNG de saída com Pillow (`Image.open(...).load()`). Se ele for inválido, copia a imagem válida mais recente da sessão.

#### 9.5.6 Limitações do gerador e compensação no empacotamento
| Limitação | Compensação |
|---|---|
| Não respeita escala entre imagens: cada imagem preenche o canvas | Escala calibrada **no empacotador** a 64 px/m (D18). Usa a altura-alvo por personagem; em poses agachadas ou com arma acima da cabeça, usa a largura da cabeça vista de costas |
| Proporção cabeça/corpo varia ~±10% entre folhas | Média geométrica entre a escala por altura e a escala por cabeça. Limite de 124 px de conteúdo na célula de 128 |
| Fundo opaco quase branco em vez de transparente | *Flood fill* a partir das bordas (preserva brancos internos), nunca chroma global |
| Franja colorida com alfa 1–5 / contorno vermelho | Limpeza de alfa decidida pelo canto **menos** opaco + *defringe* da borda |
| Poses sobrepostas na horizontal; objeto desenhado em partes separadas | Segmentação por **componentes conexos** (não por cortes verticais). Partes recompostas com `parts=N` nas posições originais |
| Efeitos de luz preenchidos com disco branco | Alfa suave + remoção de pixels claros sem saturação |
| Detalhes não pedidos (penas, listras, VFX dentro do quadro) | Conferência visual; regerar com regra explícita ("NO feathers…") anexando a referência |
| Não produz pixel art em grade real (pintura reduzida) | Aceito (D18); quantização de paleta e retoque no editor continuam opcionais |

#### 9.5.7 Empacotamento, validação e registro
- **Empacotadores** (D19): `tools/pack_{protagonist,npc,prop}_sheets.py`, `tools/pack_portraits.py` e `tools/pack_ui_art.py`.
  - Eles removem o fundo, segmentam, calibram a escala, ancoram os pés na linha de base e escrevem `.png + .json` no caminho do catálogo.
  - Reempacotar **DEVE** gerar bytes idênticos aos de `Content/`.
- **Validação:**
  - automática: testes de conteúdo (contrato §8.22, referências `*_asset_id`, atlas de UI, cursores);
  - visual: quadro de revisão em fundo neutro, com grade e linha de base marcadas, conferido contra o prompt e as regras de lore.
- **Registro:** `GDD_ASSETS.json` com `status` e `license_or_source` ("Original art generated under D18 (Codex / GPT image) from docs/prompts/…; raw sources in content-src/…; packed by tools/…").

---

## 10. Regras de domínio formalizadas e rastreabilidade

Cada regra é uma função pura do `Core`, com pelo menos um teste nomeado `R<n>_<descrição>`.

| ID | Regra (predicado / efeito) | Origem | Módulo |
|---|---|---|---|
| R-1 | `class_id` do perfil é atribuído uma vez (Totem, M1) e é imutável enquanto o perfil existir | P16, A-8 | `Session` |
| R-2 | `TryCast` ⇔ desbloqueada ∧ equipada ∧ `cooldown = 0` ∧ `Seiva ≥ sap_cost` ∧ ¬atordoado ∧ ¬ocupado | P17 | `Abilities` |
| R-3 | Bornal: `|slots| = 20`; ∀ pilha: `1 ≤ quantity ≤ max_stack`; consumíveis com `max_stack = 5`. Adicionar preenche pilhas compatíveis antes de ocupar slot vazio; falha atômica se não couber | P25 | `Inventory` |
| R-4 | Extrato aplica `HealOverTime(heal_*_amount, heal_duration_seconds = 3)`; usar qualquer consumível exige a recarga compartilhada pronta (`extract_cooldown_s` = 3,0 s, provisório) e a reinicia | P27/P28, V04 | `Inventory` (`ConsumableService`, `ConsumableCooldown`) |
| R-5 | Equipamento: 3 slots; item só entra no slot igual ao seu `equipment_slot`; Empunhadura com `required_class_id` só entra se for o `class_id` do perfil | P29, D30 | `Inventory` |
| R-6 | Nó `n` da árvore desbloqueável ⇔ `n.class_id` = classe do perfil ∧ `level ≥ n.required_level` ∧ (`n.parent_node_id` nulo ∨ pai desbloqueado) ∧ nenhum irmão do mesmo `(class_id, required_level)` desbloqueado ∧ `unspent_skill_pts ≥ n.point_cost`; desbloquear desconta `n.point_cost`. Com a V61, além da raiz (Grau 1, `branch_side = 'root'`, dada no Totem) só há nós nos Graus pares 2–14, todos com a raiz como pai, e `point_cost` = 1 (2 no ápice do Grau 14) | P23, V61 | `Progression` |
| R-7 | Rito da Muda permitido ⇔ fogueira atual com `allows_respec = 1` ∧ `played_seconds − last_respec_played_sec ≥ respec_cooldown_seconds` (1800); devolve os atributos distribuídos e `Σ point_cost` dos nós desbloqueados (raiz incluída), mantendo Dádivas e Maestrias | P24, V61 | `Progression` |
| R-8 | Ao concluir a vila de elemento `e`: se `class.element = e`, concede `same_element_mastery_skill_id` (`village_mastery`) e +1 ponto de habilidade; senão, concede `gift_skill_id` (`village_gift`) | P2 | `Progression` |
| R-9 | Compra permitida ⇔ `amber ≥ preço` ∧ (missão de desbloqueio concluída ∨ nula) ∧ (`stock_limit` nulo ∨ `purchased_count < stock_limit`) ∧ R-3 permite inserir ∧ R-5 permite o caminho. A loja não lista Empunhaduras de outros caminhos (`ShopService.CollectOffered`). Vender um item de estoque limitado repõe uma unidade **só na Cabana que o lista**, sem passar do limite; a arma inicial pode ser vendida e a arma do caminho é revendida sem limite | P30, D30, V05 | `Economy` |
| R-10 | Concluir a missão `m` ⇒ `m.unlocks_zone_id ∈ player_unlocked_zones`; o `RootSeal` dessa região deixa de bloquear movimento e navegação e publica `RootSealOpened` | P6, D13 | `Missions`, `World/RootSeals` |
| R-11 | Morte ⇒ para cada item de equipamento carregado (equipado ou no Bornal): `d' = max(0, d − ⌈death_durability_loss · d_max⌉)`, na hora; renascer na fogueira ativa e salvar o snapshot completo logo em seguida (V30) | P34, D12, V30 | `Inventory` + `Session/SaveService` |
| R-18 | Equipamento com `d = 0` permanece equipado e contribui 0 para todo `bonus_*` até o reparo (R-12) | D12 | `Inventory` |
| R-12 | `repair_scroll` ⇒ `d ← items.max_durability` | P34 | `Inventory` |
| R-13 | Nível ∈ [1, 15]; subir de nível concede os pontos de `level_progression` (2 de atributo por Grau; 1 de habilidade só nos Graus pares, 7 no total, V61) | P21/P22, V61 | `Progression` |
| R-14 | Iniciar uma missão reposiciona os inimigos derrotados de todas as regiões | P39 | `World/SpawnDirector` |
| R-15 | Multiplicadores de `difficulty_presets`: vida no spawn, dano no `CombatResolver`, XP e Âmbar nas recompensas | P40 | `Combat`, `Actors`, `Progression` |
| R-16 | No máximo 3 perfis (`slot_index ∈ {1,2,3}`); save **manual** só perto de uma Fogueira de Pedra (descansar ou F5, V01); saves automáticos a cada `autosave_interval_s`, ao fechar e logo após renascer (D38, D39, V30) | P41, D38, D39, V01 | `Session/SaveService` |
| R-17 | Toda missão M1–M8 é completável por toda classe: nenhum objetivo exige habilidade de classe específica | P20 | Teste de conteúdo + matriz de *playtest* |
| R-19 | Rito das Cinzas permitido ⇔ zona destino desbloqueada ∧ ¬arena de chefe ∧ zona com Fogueira de Pedra ∧ `played_seconds − last_ash_rite_played_sec ≥ ash_rite_cooldown_s` | GDD Bloco 1, V17 | `World/AshRiteService` |

### 10.1 Matriz de rastreabilidade (requisito → implementação → verificação)
| GDD | Regras | Módulo(s) | Verificação |
|---|---|---|---|
| P2 Dádivas/Maestria | R-8 | `Progression/VillageGiftRules` | `Core.Tests` |
| P6 Desbloqueio de zonas | R-10 | `Missions`, `World/RootSeals` | `Core.Tests` + I-17 |
| P10 Ciclo dia/noite | — | `World/TimeOfDay`, `Missions/MissionClock`, `zones.night_danger_mult` (alcance de detecção, V54), `Perception` (m_luz, V59) | `Core.Tests` + captura |
| P16 Classe fixa | R-1 | `Session` | `Core.Tests` |
| P17 Seiva + recarga | R-2 | `Abilities` | `Core.Tests` |
| P19 Movimento comum | — | `Movement/KinematicController` (único) | Teste de arquitetura: nenhuma classe muda o controlador |
| P20 Completabilidade | R-17 | dados | `Content.Tests` + playtest das 5 classes |
| P21–P24 Progressão | R-6, R-7, R-13 | `Progression` | `Core.Tests` |
| P25–P29 Itens | R-3, R-4, R-5 | `Inventory`, `StatusEffects` | `Core.Tests` (propriedades) |
| P30 Economia | R-9 | `Economy` | `Core.Tests` |
| P31–P35 Missões | R-10 | `Missions`, rastreador de missão do HUD (`RpgHudOverlay`) | `Core.Tests` + I-17 |
| P34 + P41 Save e morte | R-11, R-12, R-16 | `Session/SaveService`, `Infrastructure/Sqlite`, `Inventory` | `Core.Tests` (`SaveServiceTests`) + `Infrastructure.Tests` + injeção de falha |
| P37–P39 Inimigos | R-14 | `AI`, `SpawnDirector` | `Core.Tests` (tabelas de transição) |
| P40 Dificuldade | R-15 | `Combat`, `Actors` | `Core.Tests` |
| P42 SQLite | — | `Infrastructure/Sqlite` | `Infrastructure.Tests` |
| P43 Telas | — | `UI/Screens` (`ScreenLayouts`), `RpgHudOverlay` | `Content.Tests` (`HudLayoutTests`) + captura + revisão |
| P44 60 FPS | — | NFR-1..3 | `DebugOverlay` no PC de referência |
| P45 Game feel | — | `GameClock.HitStop`, `FeedbackDirector` | `Core.Tests` (relógio) + captura |

---

## 11. Garantia de qualidade

### 11.1 Configuração de compilação
`Directory.Build.props` (enxuto — D16):
```xml
<Project>
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <LangVersion>latest</LangVersion>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <AnalysisLevel>latest-recommended</AnalysisLevel>
    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
    <Deterministic>true</Deterministic>
    <Version>0.1.0</Version>
    <!-- analisadores pragmáticos: regras de estilo ruidosas não travam a iteração (D16) -->
    <NoWarn>$(NoWarn);CA1848;CA1303;CA2007;CA1711;CA1716;CA1720;CA1002;CA1031;CA1062;CA1305;CA1819;CA1822;CA2227;CA5394</NoWarn>
  </PropertyGroup>
  <PropertyGroup Condition="'$(Configuration)' == 'Release' or '$(CI)' == 'true'">
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
  </PropertyGroup>
</Project>
```

- `CodeMetricsConfig.txt`, `EnforceCodeStyleInBuild` e regras de métricas (`CA1502`/`CA1506`) não travam a compilação (D16); tamanho de arquivos e clareza são cuidados na revisão de código.
- Todo código novo ou refatorado na Fase 0 já nasce diretamente nas pastas definitivas da §5 (sem pasta `Legacy/`, D17).

### 11.2 Padrão de código
| Regra | Especificação |
|---|---|
| Nomes | Convenção .NET: `PascalCase` para tipos e membros públicos; `_camelCase` para campos privados; `camelCase` para locais e parâmetros; interfaces com prefixo `I`. |
| Tipos | `sealed` por padrão. Composição preferida sobre herança. Valores pequenos e imutáveis são `readonly record struct`. |
| Encapsulamento | Nenhum campo público mutável em entidades. Coleções expostas como `IReadOnlyList<T>` ou `ReadOnlySpan<T>`. |
| Estado global | I-4. Evitar estado `static` mutável compartilhado entre cenas/sistemas. |
| Números | Sem número mágico de gameplay; valores vêm de `Definitions` / `balance_constants`. Constantes técnicas são `const` nomeadas com unidade (`ZoomMetersPerWheelNotch`, `DefaultCellSizeMeters`). Valor de jogo ainda sem número no GDD vai para `balance_constants` com **PROVISIONAL** na descrição. |
| Unidades | §7.1. Sufixo obrigatório quando ambíguo (`RangeMeters`, `DurationSeconds`, `YawRadians`). |
| Caminho quente | Evitar alocações óbvias de buffers, texturas ou coleções grandes em `FixedUpdate`/`Draw`; otimizações finas guiadas pelo `DebugOverlay` (NFR-3). |
| Tamanho | Diretriz de revisão: arquivos enxutos (~400–600 linhas) e métodos legíveis, sem trava rígida de compilação. |
| Idioma | Identificadores, comentários e logs em inglês (`AGENTS.md` §2; D7). |
| Comentários | Explicam **por quê** (decisão, invariante, referência), não **o quê**. |
| Erros | Sem `catch` vazio nem genérico sem relançar. Erro de conteúdo falha rápido no boot com mensagem clara. |
| Logs | `ILog` com níveis (`Trace..Error`), gravado em arquivo com rotação em `AppPaths.Logs`. Sem `Console.WriteLine` solto. |
| IDs de conteúdo | Proibido citar ID de conteúdo específico em código de produção (I-12; V43). Exceção aprovada: os 5 IDs de elemento como *tags* da paleta de VFX (V57). Restos em código: PI-12. |

### 11.3 Isolamento de camadas
I-1 (`Core` isolado) e I-2 (`Infrastructure` sem `Client`/GPU) são impostas diretamente pelo grafo de referências dos `.csproj`, dispensando `NetArchTest` (D16).

### 11.4 Estratégia de testes (`xUnit`)
| Nível | Projeto | Técnica | Escopo |
|---|---|---|---|
| Unidade | `Core.Tests` | `xUnit` (`[Fact]` / `[Theory]`) | Regras críticas R-1..R-19; `GameClock`; `EventBus`; FSM; A* e `PathFollower`; `SpatialHashGrid`; `CombatResolver` (inclusive `AlreadyFinal` e condução); portão de vida dos chefes (V62); habilidades de NPC (imunidade, isca de voz e emboscada); árvore V61 (custo, modificadores, Rito da Muda); `ItemEffectCatalog`; interpolação de `Actor`; `MissionRunner`, `ObjectiveGuidance`, *handlers* e `MissionClock`; `SaveService` |
| Integração | `Infrastructure.Tests` | SQLite real em arquivo temporário | Ida e volta do save; rollback em exceção (NFR-8); FKs; migrações v2→v8 por *fixture* (v2–v7) e cópia `.v{N}.bak`; quarentena; configurações (arquivo ruim com carimbo); `FileLog` (nunca lança; depois do `Dispose` vai para o stderr); `HeightfieldReader` |
| Conteúdo | `Content.Tests` | Validação estática (referencia `Infrastructure` e `Client`) | Lista abaixo |
| Cliente | `Client.Tests` (V39) | `xUnit` sem GPU | `GameActionCatalog`, `InputBindings`, `InputFrame` e buffer entre passos, `ControlHints`, `SceneStack` (`HandOver`), `FrameLimiter` e `PresentationClock`, interpolação no desenho, layouts e rolagem da HUD (`HudLayoutTests`, `SkillTreeScrollTests`), presenters, nova tentativa de Jogar, confirmação de apagar perfil, carência do diálogo (V63), filtro de erro da carga (V64), `AssetScope`, sons de arma |

**Validação de conteúdo** (falha o CI):
1. FKs, `CHECK` e `integrity_check` do `game_data.db`.
2. Todo `skills.effect_json` passa pelo `SkillEffectCatalog` em modo estrito (arquétipo registrado, parâmetros válidos, nenhuma chave desconhecida, alvos de modificador válidos); todo `items.effect_json` passa pelo `ItemEffectCatalog`; todo `behavior_json` de inimigo e chefe passa pelo `EnemyBehaviorCatalog` e pelo `NpcAbilityCatalog` em modo estrito; blocos `sfx` das armas válidos.
3. Todo `*_asset_id` existe em `GDD_ASSETS.json`; todo asset `done` tem arquivo e `license_or_source`.
4. Spritesheets `.png + .json` cumprem as restrições da §8.22 (dimensão, grade/pivô, direções, `view_pitch_deg` compatível com `camera.json`, animações obrigatórias, eventos de impacto) e modelos 3D `.obj` de cenário têm texturas válidas.
5. `Content/Rendering/camera.json` cumpre I-24 (`cos((1 − λ) · φ) ≥ 0,9`).
6. Todo *cue* de áudio referenciado existe.
7. I-15, I-17 (parcial, §8.9) e I-20 para o mundo; `balance_constants` contém todas as chaves lidas pelo código (`BalanceKeys`).
8. Nenhuma palavra proibida do dicionário em textos do banco ou de `pt-BR.json`, respeitando a lista de exceções (D6).
9. Todo caractere de texto PT-BR existe em `font_ui.json`.
10. Missões M1→M8 formam cadeia acíclica por `prerequisite_mission_id`; `step_order` contínuo; todo lembrete de objetivo aponta para um diálogo da missão; árvore de cada classe válida (R-6, V61: uma raiz e dois nós em cada Grau par, todos sob a raiz; só o ápice do Grau 14 custa 2 e é passiva com desvantagem; os pontos até o Grau 15 mais a Maestria pagam exatamente um caminho completo; nomes únicos e sem palavra proibida; a árvore rola até o último Grau no tamanho cheio — `SkillTreeContentTests`).
11. O bloco "Fase atual (calculada)" do `PLANO_DESENVOLVIMENTO.md` bate com as caixas marcadas do plano (`PlanStatusTests`, V77).

*FsCheck*, *Stryker.NET*, testes de injeção de falha por processo filho, replay de 1.000 passos e meta fixa de cobertura percentual ficam fora da v1 (D16).

### 11.5 Integração contínua (GitHub Actions)
Matriz `ubuntu-latest` × `windows-latest`, em todo push e PR:
1. `dotnet restore AmazoniaSombria.sln`
2. `dotnet build AmazoniaSombria.sln -c Release` (avisos = erro no CI)
3. `dotnet run --project tools/DataBuilder -- --output <temp>/game_data.db` (banco de referência fora da árvore)
4. `dotnet test AmazoniaSombria.sln -c Release` com `AMAZONIA_REFERENCE_CONTENT_DB` apontando para a referência

Arquivo: `.github/workflows/ci.yml`, em push e PR para `main`, `hml` e `dev`.

O ramo `main` é protegido: PR só entra com CI verde e revisão do outro desenvolvedor.

### 11.6 Definição de Pronto
- [ ] Código no módulo dono (§4.4) e dentro da árvore (§5).
- [ ] `dotnet build` (0 erros / 0 avisos) e `dotnet test` verdes localmente e no CI.
- [ ] Regras novas do `Core` cobertas por teste em `Core.Tests`.
- [ ] Textos ao jogador fora do C# (banco ou `pt-BR.json`), sem palavras proibidas.
- [ ] Testado em jogo real (com conferência no `DebugOverlay` quando tocar render/simulação).

---

## 12. Build, versionamento e distribuição
- **Versão:** SemVer em `Directory.Build.props` (`<Version>0.1.0</Version>`), exibida no menu principal e gravada nos logs e no save (`save_profiles.game_version`).
- **Publicação:**
```bash
dotnet publish src/AmazoniaSombria.Client -c Release -r win-x64   --self-contained true -p:PublishSingleFile=true
dotnet publish src/AmazoniaSombria.Client -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true
```
- `Content/` é copiado ao lado do executável; `game_data.db` é gerado antes da publicação.
- **Caminhos de usuário** (`AppPaths`): `%APPDATA%/AmazoniaSombria` no Windows; `$XDG_DATA_HOME` ou `~/.local/share/AmazoniaSombria` no Linux. Saves, configurações e logs ficam ali, nunca no diretório do executável.
- **Builds Release** excluem `Client/Debug/` (exclusão no `.csproj` por configuração) e com ele todas as variáveis `AMAZONIA_*` (§8.27).

---

## 13. Riscos técnicos

| ID | Risco | P | I | Mitigação |
|---|---|---|---|---|
| RISK-1 | Coerência visual HD-2D (recorte alfa, iluminação direcional em billboards, leitura direcional em câmera de cima e sincronia de quadros com combate) | Baixa | Médio | **Spike S1** na Fase 1 (§15.3) com spritesheet direcional + objetos 3D antes da produção em massa; câmera fixa + billboard inclinado (D15) eliminam o achatamento vertical |
| RISK-2 | Consumo de VRAM por atlas grandes de spritesheets (5 paletas, 8 direções, chefes de grande porte) | Média | Médio | Limite de resolução por atlas (§8.22), uso de `flip_x` para direções espelháveis e descarte por `AssetScope` (`Scene`) |
| RISK-3 | Compilador MGFX feito à mão (`build_shaders.py`): formato binário frágil, conhecimento concentrado | Média | Médio | Documentar o formato; `ShaderLoader.ValidateAll` carrega e compila todo `.mgfx` no boot (um triângulo de prova por passe força o driver a compilar o GLSL); reserva em cada renderizador; manter número mínimo de shaders |
| RISK-4 | Autoria 2D (Tiled) de um mundo 3D: pouca pré-visualização do relevo | Alta | Médio | Camada `height_preview` no Tiled + reinício rápido do jogo (~2 s) |
| RISK-5 | Escopo (5 classes, 8 missões, 2 devs) | Alta | Alto | Habilidades por arquétipo (§8.11); produção sequencial de classes (P15); escopo técnico enxuto (D16) |
| RISK-6 | Deriva arquitetural causada por agentes de IA | Alta | Alto | Separação por `.csproj`, dono único (§4.4) e conduta em §14 |
| RISK-7 | Quantização do relevo | Baixa | Baixo | `.r16` (§8.20.7) |
| RISK-8 | Evolução do schema quebrar saves | Média | Alto | `PRAGMA user_version`; migrações ordenadas, um passo por versão, já antes da v1 (D51, V33, §8.19); *fixture* por versão nos testes; cópia `.v{N}.bak` antes de passo que apaga dados; quarentena de arquivo corrompido (V29) |
| RISK-9 | Custo de A* com muitos agentes (ondas da M6) | Baixa | Médio | Replanejamento espaçado (`enemy_path_replan_s` = 0,4 s) + passo direto quando o trecho é caminhável + limite de nós; *flow field* só se o perfil mostrar gargalo |
| RISK-10 | Falsos positivos no filtro de palavras proibidas ("Sangue-de-Dragão") | Alta | Baixo | Lista legível por máquina com exceções (D6, já criada) |
| RISK-11 | Consumo de VRAM / tempo de carga do mundo contínuo sem streaming | Baixa | Médio | Medição no Spike S2; streaming por células só entra se VRAM/FPS estourar NFR-1/NFR-12 |
| RISK-12 | Edição simultânea do relevo global (arquivo binário único) | Média | Médio | Relevo global com dono único (`dev_1`); demais pessoas editam só mapas de região |

---

## 14. Metodologia de desenvolvimento (humanos e agentes de IA)

### 14.1 Hierarquia de fontes
A §0.3 lista as fontes vigentes e sua precedência. Consulte essa seção antes de resolver divergências ou usar material histórico.

### 14.2 Fluxo de uma tarefa (enxuto — D16)
1. Conferir o GDD e localizar o módulo dono (§4.4) antes de criar arquivos.
2. Implementar a mudança + testes unitários/integração das regras afetadas.
3. Validar `dotnet build` (0/0), `dotnet test` e testar rodando o jogo.
4. Abrir PR curto com descrição objetiva e o checklist da §14.5.

### 14.3 Regras de conduta para agentes de IA
1. **Localizar antes de criar:** buscar o dono do conceito (§4.4 e busca no código). Duplicar regra existente é defeito.
2. **Sem invenção:** nomes, falas, números de balanceamento e fórmulas vêm do GDD (`GDD_ESQUELETO` Bloco 4 / `balance_constants`) ou de uma pergunta a um humano.
3. **Sem novas dependências NuGet ou mudanças estruturais grandes** sem confirmação humana.
4. **Sem alterações oportunistas** fora do escopo pedido.
5. **Evidência, não afirmação:** relatar o que foi executado/validado (build, testes, jogo).
6. **Sem commit ou push** sem pedido explícito (`AGENTS.md` §4).

### 14.4 Registro de decisões (substituindo ADRs burocráticos — D16)
Decisões de dia a dia ficam registradas na tabela da **§18.1** ou na descrição do PR. Um arquivo curto em `docs/adr/` só é necessário para mudanças estruturais grandes (ex.: trocar engine, banco de dados ou pipeline de renderização).

### 14.5 Checklist de PR (enxuto — D16)
```markdown
- [ ] Build limpo (0 erros / 0 avisos) e `dotnet test` verde
- [ ] Testado rodando o jogo (e conferido no `DebugOverlay` se mexeu em render/simulação)
- [ ] Módulo dono correto (§4.4) e textos ao jogador fora do C# (sem palavras proibidas)
- [ ] Assets usados catalogados em `GDD_ASSETS.json` com licença (e legado substituído removido)
```

### 14.6 Controle de versão
- Branches de ambiente (`main`, `hml`, `dev`) + ramos curtos de feature (`feature/...`, `fix/...`, `docs/...`).
- *Conventional Commits* (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`).
- `main` sempre compila, passa nos testes e roda.

---

## 15. Plano de refatoração da base

### 15.1 Fase 0 — Refatoração completa da base e limpeza de `Content/` (D17)

As seções §15.1 e §15.2 registram a migração do protótipo. Os nomes antigos ajudam a rastrear o código migrado. Use §4.4 e §5 para localizar os módulos atuais: por exemplo, `CompositionRoot` nunca foi criado (o `GameHost` é a raiz de composição), o `SkyRenderer` foi removido (V40) e o salto entrou depois (D32).

Em vez de manter um jogo ninja paralelo em `Legacy/`, toda a base técnica do protótipo é refatorada diretamente para os projetos definitivos do `AmazoniaSombria`, limpando de imediato os spritesheets de personagens e o conteúdo temático oriental e organizando áudios e ambientes em pastas identificáveis.

| Etapa | Entrega | Critério de saída |
|---|---|---|
| 0.1 Esqueleto | `.sln`, `global.json`, `Directory.*.props`, `.editorconfig`, 3 projetos (`Core`/`Infrastructure`/`Client`) + 3 de teste (`xUnit`) | Solução compila limpa (0/0) |
| 0.2 Refatoração da base | Migração e refatoração direta de `NinjaGame`, `World3D` (sem estruturas orientais), `Camera3D`, `Sky3D`, `Renderer3D`, `TreeModel`, `SpriteSheet`, `BitmapFont`, `ControlsConfig`, `Audio/*`, `Events/*`, `Hud`/`GameMenu`, `Dust` e `TextureFactory` para `GameHost`, `CompositionRoot`, `DisplayService`, `InputService`, `SceneStack`, `GameClock`, `EventBus`, `RenderPipeline`, `BillboardBatch`, `ObjModelLoader` e `SpriteSheetLoader`; remoção do código temático ninja (`VioletThunder`, `CrimsonIllusion`, `KunaiThrow`, `PillarTeleport`, `Targets` oriental) | Cena base do `AmazoniaSombria` roda limpa (com ator placeholder até Fase 1); build 0/0; zero pasta `Legacy/` |
| 0.3 Limpeza e organização de `Content/` | Remoção de todos os spritesheets de personagens antigos (`ninja_*`, `samurai_*`, `fighter_*`, `shinobi_*`), `Pine_*`/`Leaf_Pine.png`, SFX de habilidades/pulo ninja, `.impeccable/` e `tools/make_ninja_directions.py`; reorganização dos ativos mantidos em `Content/Audio/Ambience/`, `Content/Audio/Sfx/{Movement,Combat,Ui}/`, `Content/Nature/{Trees,Foliage,Rocks,Textures}/`, `Content/Fonts/` e `Content/Shaders/` | `Content/` limpo, apenas áudios, ambientes/natureza, fonte e shaders organizados por pasta identificável; jogo carrega tudo sem caminhos quebrados |
| 0.4 Dados | `docs/database_schema.sql` como schema único + seeds base (`elements`, `classes`, `zones`, `difficulty_presets`, `level_progression`, `balance_constants`); `tools/DataBuilder`; `SqliteGameDataSource`; `SqliteSaveRepository`; `Definitions` | Testes de `Infrastructure.Tests` verdes; FKs limpas |
| 0.5 Rede de segurança & docs | `Content.Tests` (FKs, dicionário, glifos, assets); CI em Linux e Windows; `DebugOverlay`; `AssetCatalog`; `CONTEXTO_IA.md` reescrito; `AMBIENTE_CHECKLIST.md` e `CAMERA_AND_MOUSE.md` arquivados | CI verde; um roteiro e uma especificação vigentes |

### 15.2 Destino dos arquivos do protótipo
| Arquivo | Destino | Fase |
|---|---|---|
| `NinjaGame.cs` | Refatorado em `GameHost`, `CompositionRoot`, `DisplayService`, `InputService`, cenas e `ScreenshotCapture` | 0 |
| `Camera3D.cs` | Refatorado em `Rendering/Camera/TopDownCamera` (base pronta na Fase 0; tuning fixo D15 na Fase 1) | 0–1 |
| `World3D.cs` | Refatorado em `TerrainField`, `SlopeRules`, `SpatialHashGrid`, `TerrainRenderer`, `VegetationScatter`/`Renderer` e `WaterRenderer` (estruturas orientais removidas na Fase 0; batching por material mantido) | 0–1 |
| `Sky3D.cs` | Refatorado em `Core/World/TimeOfDay` + `Rendering/Sky/SkyRenderer` (elementos orientais removidos) | 0–1 |
| `Renderer3D.cs` | Refatorado em `Rendering/Billboards/BillboardBatch` (personagens, NPCs, inimigos, chefes, fauna, itens no chão, partículas e VFX — D2) | 0 |
| `TreeModel.cs` | Refatorado em `Assets/ObjModelLoader` (objetos 3D estáticos de cenário em `Content/Nature/` e `Content/Structures/`) | 0 |
| `TextureFactory.cs` | Ruído → `Rendering/Procedural/Noise`; texturas base limpas para ambiente amazônico até substituição pelos PNGs do catálogo | 0–1 |
| `Player.cs` | Física → `KinematicController` (o pulo do protótipo saiu; o salto em arco voltou pela D32); status → componentes; apresentação → `ActorView` + `SpriteAnimator` HD-2D (D2) | 0–1 |
| `SpriteSheet.cs`, `tools/pack_spritesheet.py` | **Preservados e evoluídos** em `Assets/SpriteSheetLoader` + `Animation/SpriteSheet` com suporte a direções, âncora e eventos de impacto (D2) | 0–1 |
| `ninja_*`, `samurai_*`, `fighter_*`, `shinobi_*`, `tools/make_ninja_directions.py` | **Removidos na Etapa 0.3** (D17); substituídos na Fase 1+ pelos spritesheets amazônicos em `Content/Sprites/` | 0 |
| `VioletThunder.cs`, `CrimsonIllusion.cs`, `KunaiThrow.cs`, `PillarTeleport.cs`, SFX orientais/pulo | **Removidos na Etapa 0.2/0.3** (D17); habilidades do jogo entram via arquétipos na Fase 2 | 0 |
| `Enemies.cs` | Base de IA/movimento refatorada em `Actor` + `AI/Brains` + `ActorView` (`SpriteAnimator` HD-2D) | 0–2 |
| `Targets.cs` | Removido na Fase 0; conceito reaproveitado para os **troncos de treino** da M1 como `Prop` destrutível com `max_health` no mapa (D14) | 0 / 2 |
| `Dust.cs` | Refatorado como emissor do `ParticleSystem` | 0–1 |
| `Hud.cs`, `GameMenu.cs` | Refatorados em `UI/Hud`, `UI/Screens/*`, `UI/Widgets/*` | 0–2 |
| `BitmapFont.cs` | Refatorado em `Assets/BitmapFont` (lendo de `Content/Fonts/`) | 0 |
| `ControlsConfig.cs` | Refatorado em `Input/InputBindings` + `Settings/JsonSettingsStore` | 0 |
| `Audio/*` | Refatorado em `Client/Audio` (apontando para `Content/Audio/{Ambience,Sfx/{Movement,Combat,Ui}}/`) + `MusicStreamer` | 0–2 |
| `Events/*` | Refatorado em `Core/Events` (eventos ninja removidos na Fase 0); `PlayerEventEmitter` → `Presentation` | 0 |
| `tools/fase4_check.py`, `tools/terrain_probe.py` | Aposentados quando o terreno Tiled/`.r16` entrar na Fase 1 | 1 |

### 15.3 Spikes técnicos da Fase 1 (validação de hipóteses antes da produção)
| Spike | Hipótese | Critério de sucesso | Duração máxima |
|---|---|---|---|
| S1 — Pipeline HD-2D (Spritesheets + Objetos 3D) | Spritesheets direcionais (`.png` + `.json`) são carregados, orientados pela câmera (`DirectionResolver`), sincronizados com `Active` (I-18), iluminados de forma coerente com objetos 3D estáticos (`.obj`) e desenhados em lote a 60 FPS com 40 instâncias | NFR-1..3 cumpridos com 40 inimigos animados + objetos 3D; I-18 demonstrada; sem artefatos de alfa/profundidade; billboard inclinado (§8.22) sem atravessar troncos/paredes atrás do ator e com I-24 cumprida; λ calibrado (faixa 0,4–0,7) | 3 dias |
| S2 — Mundo contínuo no Tiled | Um `.world` com 2 regiões + relevo global `.r16` gera terreno com *splat*, colisores, `NavGrid` e spawners, e o jogador atravessa as regiões sem tela de carga | I-14, I-15, I-17 e I-20 verificadas; travessia suave a 60 FPS com frustum culling; VRAM medida dentro de NFR-12 (confirmando dispensa de streaming) | 1 semana |
| S3 — Câmera e mira | Câmera fixa (D15) com mira no relevo e oclusão de copas | Erro de mira < 5 cm; jogador nunca totalmente oculto por copa; φ, D e `fov` fechados em `camera.json` (φ entre 30° e 40°) | 3 dias |

O resultado de cada spike é registrado na §18.1 e calibra os parâmetros da §8.22, §8.23 e §3.

### 15.4 Correspondência com o plano de desenvolvimento
| Fase do plano | Subsistemas desta especificação |
|---|---|
| Fase 1 | S1–S3; `TopDownCamera`; `KinematicController`; `SlopeRules`; `TerrainField`; `SpatialHashGrid`; `NavGrid`; `WorldBuilder` (região Clareira); `RootSeals`; `TimeOfDay`; `SpriteAnimator` + `DirectionResolver`; `SpriteSheetLoader` + `ObjModelLoader`; `BillboardBatch`; `AssetCatalog` |
| Fase 2 | `Actor` e componentes; `AbilityCaster` + arquétipos da classe Pedra; `CombatResolver`; `HitStop`; `FeedbackDirector`; `ParticleSystem`; `Bag`/`Equipment`/`Durability`; `SkillTree`; `Wallet`/`ShopService`; `MissionRunner` + handlers `talk`, `choose_class`, `eliminate`, `collect`; `DialogueRunner`; save completo; 6 telas; FSM de `touched_shade` e `timbo_spitter` |
| Fase 3 | Arquétipos das 4 classes restantes; `PerceptionSystem` (furtividade); handlers `stealth`, `escort`, `puzzle`, `defend`; `BossPhaseMachine` (M4); máscara do *Breu* |
| Fase 4 | Fases do chefe final em dados; dificuldades ativas; auditoria de assets automatizada (§11.4) |

---

## 16. Glossário técnico
| Termo | Definição |
|---|---|
| Arquétipo de habilidade | Implementação de `IAbilityBehavior` parametrizada por dados e reutilizada por várias habilidades |
| *Composition Root* | Único ponto onde o grafo de objetos de longa duração é construído (`GameHost`, I-5) |
| Definição (*Type Object*) | Registro imutável de conteúdo carregado do banco, compartilhado por instâncias em tempo de execução |
| Hit-stop | Congelamento breve da simulação no impacto, para dar peso ao golpe |
| Invariante | Propriedade que vale em todos os estados observáveis do sistema |
| *Memento* | Captura imutável do estado de um objeto, usada para persistência |
| Passo fixo (Δ) | Intervalo constante de tempo simulado por chamada de `FixedUpdate` |
| *Spatial hash* | Grade uniforme que indexa objetos por célula para consultas de vizinhança em tempo esperado O(1) |
| *Splat map* | Textura cujos canais ponderam a mistura de materiais do terreno |
| `LightingState` | Luz, névoa e sombra do quadro, montadas uma vez a partir do `TimeOfDay` e lidas por todos os renderizadores (§8.21) |
| Raio de atividade (`R_sim`) | Distância ao jogador dentro da qual os atores são simulados; fora dela ficam dormentes (§8.20.4) |
| Região | Área do mundo contínuo correspondente a uma zona do GDD (`zones.id`), autorada como um mapa Tiled |

---

## 17. Referências
1. Nystrom, R. *Game Programming Patterns*. Genever Benning, 2014. (Command, Observer, State, Type Object, Component, Object Pool, Spatial Partition)
2. Gregory, J. *Game Engine Architecture*, 3ª ed. CRC Press, 2018. (laço de jogo, animação, subsistemas)
3. Gamma, E.; Helm, R.; Johnson, R.; Vlissides, J. *Design Patterns*. Addison-Wesley, 1994.
4. Fowler, M. *Patterns of Enterprise Application Architecture*. Addison-Wesley, 2002. (Repository, Unit of Work)
5. Fiedler, G. "Fix Your Timestep!", *Gaffer On Games*, 2004.
6. Ericson, C. *Real-Time Collision Detection*. Morgan Kaufmann, 2004.
7. Amanatides, J.; Woo, A. "A Fast Voxel Traversal Algorithm for Ray Tracing". *Eurographics*, 1987.
8. Hart, P.; Nilsson, N.; Raphael, B. "A Formal Basis for the Heuristic Determination of Minimum Cost Paths". *IEEE Trans. SSC*, 1968.
9. Bridson, R. "Fast Poisson Disk Sampling in Arbitrary Dimensions". *SIGGRAPH Sketches*, 2007.
10. Eiserloh, S. "Math for Game Programmers: Juicing Your Cameras With Math". GDC, 2016.
11. SQLite. "Atomic Commit In SQLite"; "PRAGMA user_version".
12. Nygard, M. "Documenting Architecture Decisions", 2011.
13. Bradner, S. RFC 2119, "Key words for use in RFCs to Indicate Requirement Levels", 1997.

---

## 18. Registro de decisões

### 18.1 Tomadas (24/11/2026 a 29/11/2026)
| ID | Decisão | Consequência principal | Onde está aplicada |
|---|---|---|---|
| D1 | Nome raiz `AmazoniaSombria` (nome próprio) | Solução, projetos, namespaces e pastas de usuário | §4, §5, §12 |
| D-S | 3 projetos + 3 projetos de teste (`xUnit`) | Camadas impostas pelo compilador | §4, §5 |
| D2 | **Estilo HD-2D (revisada em 25/11/2026):** personagens, NPCs, inimigos, chefes, fauna, itens/coletáveis e VFX em **spritesheets 2D (`.png` + `.json`)**; apenas objetos de cenário selecionados (árvores, rochas, estruturas) em **3D estático (`.obj`)**. Revisada por D56 (29/11/2026): VFX também podem usar malhas 3D estáticas leves | Pipeline de billboards + `SpriteSheet` preservado e evoluído; `SharpGLTF`/skinning removidos da v1 | §8.22, spike S1; `GDD_ASSETS.json` v1.3; `enemies/npcs.sprite_asset_id`, `items.world_sprite_asset_id` |
| D3 | Zonas montadas no Tiled | Posições espaciais lidas direto dos mapas em runtime (sem duplicar no SQLite) | §8.20 |
| D4 | Save em arquivo único `save_profiles.db` com os 3 perfis | Uma conexão, transações por operação | §8.19; `GDD_ESQUELETO` Bloco 7; `DATABASE_DESIGN` §1 |
| D5 | Textos de interface em `Content/Localization/pt-BR.json` | Sem mudança de schema para textos de UI | §8.25 |
| D6 | Lista de palavras proibidas legível por máquina, com modos e exceções | Teste de conteúdo automático sem falsos positivos conhecidos | `GDD_DICIONARIO.md` §1 (bloco `forbidden-words`); §11.4 |
| D7 | Comentários, identificadores e logs em inglês | Comentários em português do protótipo são traduzidos durante a refatoração da base | §11.2; `AGENTS.md` §3 |
| D8 | Schema único em `docs/database_schema.sql` (revisada em 25/11/2026 via D16) | Sem cópia duplicada em `data/schema/`; `DataBuilder` aplica Parte 1 + `data/seed/*.sql` | §9.4, Etapa 0.3 |
| D9 | Arquivar `AMBIENTE_CHECKLIST.md` e `CAMERA_AND_MOUSE.md`; reescrever `CONTEXTO_IA.md` | Um roteiro e uma especificação vigentes | Etapa 0.5 (feita: AC-10) |
| D10 | **PC de referência (29/11/2026, V50):** a máquina do dono do projeto (§18.2) | NFR-1 e o critério de 60 FPS (P44) passam a ser mensuráveis | §3, §18.2; `PLANO_DESENVOLVIMENTO.md` |
| D11 | Fórmulas de status derivados, dano, crítico, defesa, Seiva e esquiva; coeficientes em `balance_constants` e `classes.power_weight_*` | Nenhum coeficiente no código; balanceamento por dados | `GDD_ESQUELETO` Bloco 4; §8.12; `database_schema.sql` |
| D12 | Perda de durabilidade = `⌈fração · máximo⌉`; item com durabilidade 0 continua equipado sem bônus | R-11, R-18 | `GDD_ESQUELETO` Bloco 4; `DATABASE_DESIGN` §3 |
| D13 | **Mundo contínuo** (revisada em 25/11/2026 via D16): regiões num único espaço, Selos de Raiz como barreiras, frustum culling + raio de atividade (`ActivitySet`) | Sem telas de carga entre zonas; relevo global; streaming por células adiado e só entra se medição exigir | §8.20, A-6, NFR-5, spike S2 |
| D14 | Troncos de treino da M1 como `Prop` destrutível com `max_health` no mapa | Sem tabela nova | §8.20.6; §15.2 |
| D15 | **Câmera fixa + billboard inclinado (calibração visual 25/11/2026):** inclinação φ = 40° e guinada constantes, sem rotação, inclinação ou zoom pelo jogador; sprites de ator com eixo vertical tombado λ·φ (λ = 0,5) | A referência visual aprovada usa vista ARPG isométrica mais alta; spritesheets existentes a 35° permanecem na tolerância de ±5°; novos assets usam 40°; I-24 permanece cumprida. **Revisada por V15 (29/11/2026):** a roda do mouse aproxima a câmera de 23 m até `min_distance_m` = 10,5 m; φ, ψ e λ continuam fixos | §7.4, §8.22, §8.23, spikes S1/S3; `Content/Rendering/camera.json` |
| D16 | **Enxugamento pragmático para 2 devs (25/11/2026):** remove burocracia de ADRs formais/cartões de 9 campos, `CA1502`/`CA1506` bloqueantes, `NetArchTest`/`FsCheck`/`Stryker`, streaming de células na v1, `FlowField`, hot-reload, JSON de VFX, `CaptureMode` headless e `SaveMigrations` pré-v1 (este último **revisado por D51/V33**: migrações de save existem antes da v1, uma por versão) | Mantém os 8 pilares de robustez (3 projetos, passo fixo, `EventBus`, arquétipos de habilidade, composição de `Actor`, SQLite + save atômico, Tiled + HD-2D, `xUnit` + CI) com velocidade de produção | §3, §5, §6.5, §8.9, §8.19, §8.20, §8.25–§8.27, §11, §14, §15 |
| D17 | **Refatoração completa da base e limpeza imediata de `Content/` (25/11/2026):** substitui *Strangler Fig*/`Legacy/` paralelo pela refatoração direta de toda a base do protótipo para o `AmazoniaSombria`, removendo spritesheets de personagens ninja, habilidades/estruturas orientais e pinheiros logo na Fase 0 e organizando áudios e ambientes em pastas identificáveis | Base única limpa desde o início; zero duplicação de código/assets legados | §2.3, §5.1, §15; `PLANO_DESENVOLVIMENTO.md`; `GDD_ASSETS.json` v1.4 |
| D18 | **Produção de arte específica do jogo por prompts (25/11/2026):** personagens, criaturas, chefes, fauna, itens/pistas, VFX, ícones, retratos e HUD são gerados com o conjunto de prompts de `docs/prompts/` (ChatGPT / GPT-image, pixel art) e pós-processados antes do Portão 3; as propostas visuais L1–L11 (aparência do protagonista, 5 armas iniciais, pintura por caminho, linhas compartilhadas sem arma, 3 formas da Etapa 2A, elite por troca de paleta, pistas extras, colar de Yara, escala 64 px/m, IDs de moradores) foram aprovadas | Arte consistente com uma única elevação (D15) e custo controlado; catálogo, dicionário, esqueleto e roteiro alinhados | §8.22; §9.5 (técnica Codex); `docs/prompts/`; `GDD_ASSETS.json` v1.5; `GDD_DICIONARIO.md` §7, §9, §12; `GDD_ESQUELETO.md` Bloco 2; `GDD_ROTEIRO_MISSOES.md` M8 |
| D19 | **Referências de arte pelos dados e empacotamento reproduzível (25/11/2026):** `items/skills.icon_asset_id`, `elements.emblem_asset_id`, `npcs/enemies.sprite_asset_id` e `npcs.portrait_asset_id` guardam IDs do `GDD_ASSETS.json`; entrada de **pasta** = um arquivo por linha (`<npcs.id>_sheet.png`, `portrait_<npcs.id>.png`); célula de ícone indexada pelo id da linha (`<item_id>_broken` = arte degradada, D12); variante de retrato = `dialogue_lines.portrait_mood` (`portrait_<id>_<mood>.png`), **exceto** o retrato revelado de Kauê (ver D20); atlas de UI `.png + .json` (`icons` em grade ou `pieces` com 9-slice); arte crua em `content-src/art/**/raw/` empacotada por `tools/pack_*.py` a 64 px/m | O código nunca cita caminho (I-19); testes de conteúdo validam toda referência e o contrato §8.22; regerar uma imagem crua só exige reempacotar | `database_schema.sql`; `AssetCatalog`, `UiAtlas`, `PortraitCache`, `NpcView`, `AmazoniaUiTheme`; `tools/pack_{protagonist,npc,prop}_sheets.py`, `pack_portraits.py`, `pack_ui_art.py`; `docs/prompts/09_portraits.md`; `Content.Tests` |
| D20 | **Humor `revealed` exclusivo para a confissão da M8 (26/11/2026):** `dialogue_lines.portrait_mood` passa a aceitar `'revealed'`, usado apenas em `dlg_m8_confession` para carregar `portrait_master_kaue_revealed.png`; na M6 (`dlg_m6_outro`) Kauê mantém `'dark'` (retrato padrão) | Evita spoiler do plot twist antes da M8 | `docs/database_schema.sql`, `data/seed/013_missions_and_dialogues.sql`, `PortraitCache` |
| D21 | **HUD com orbes esculpidos mantido como definitivo (26/11/2026):** o HUD inferior mantém os orbes/vasos esculpidos (`ui_hud_sculpted`) e a paleta atual de Vitalidade e Seiva | Elimina divergência entre código e prompt; mantém o visual aprovado no jogo | `RpgHudOverlay`, `ui_hud_sculpted` |
| D22 | **Escalas atuais de NPCs e props confirmadas (26/11/2026):** mantidas as alturas e dimensões já calibradas em `tools/pack_npc_sheets.py` e `tools/pack_prop_sheets.py` | Evita reempacotamento desnecessário e fixa a régua visual da v1 | `tools/pack_npc_sheets.py`, `tools/pack_prop_sheets.py` |
| D23 | **Versionamento de `content-src/` no Git (26/11/2026):** a arte crua e fontes de autoria em `content-src/` passam a ser versionadas no repositório | Reprodutibilidade total do empacotamento por qualquer dev | `.gitignore` |
| D24 | **Relevo desenhado por formas no Tiled (25/11/2026):** em vez de pintar um PNG de 16 bits, o autor desenha `HeightArea`, `Ramp`, `River` e `Water` nos próprios mapas; `tools/build_heightmap.py` compõe o campo global e as prévias | Um editor só; o rio é desenhado uma vez e serve a relevo e água; rampas garantem a travessia sem pulo; relevo reproduzível e revisável em diff | §8.20.5–§8.20.7; `tools/build_heightmap.py`, `tools/build_tiled_project.py` |
| D25 | **Geografia e percurso do mundo (25/11/2026):** 7 regiões em blocos de 160 m (mundo 640 × 480 m), Clareira no centro, uma passagem por fronteira (Igapó–Cratera fechada), Fogueira do Igapó na fronteira com a Clareira (M6), água rasa atravessável e funda como barreira, área reservada por zona. **Corrigida por V17 (29/11/2026):** a única viagem rápida é o *Rito das Cinzas* do GDD, para a Fogueira de Pedra da base de uma aldeia desbloqueada (sem a arena final), com recarga persistida no save (dono `Core/World/AshRiteService`, §8.20.13) | Esqueleto do mundo fixado antes do conteúdo; I-17 e I-20 atendidas por construção | `GDD_ESQUELETO.md` Bloco 1 (Geografia e percurso); `Content/World/`; §8.20.13 |
| D26 | **Pacote `DotTiled` 1.0.0 aprovado (25/11/2026)** para ler os mapas do Tiled (`.tmj`, `.tsj`, tipos customizados) | Leitor do mundo sem parser próprio de Tiled; restrito a `Infrastructure/Tiled` | `Directory.Packages.props`; `TiledWorldReader`, `PropertyBinder`, `WorldResourceReader` |
| D27 | **Integração do branch `feat/hud` sobre o mundo do Tiled (25/11/2026):** o relevo por PNG (`generate_amazon_heightmap.py`, `heightmap_to_r16.py`) é substituído pelo relevo por formas (D24); entram por cima a camada viva do solo, as estações, a flora com rebrota, os pés sujos e pegadas, o `FeedbackDirector`, o áudio posicional, o minimapa e os medalhões do HUD; a câmera fica em 40° (D15) | Um só pipeline de mundo; os sistemas do outro branch passam a ler o layout (água por forma, mundo 640 × 480, grade viva centrada) em vez da bacia única do protótipo | `TerrainField`, `WorldBuilder`, `WaterSurfaceGrid`, `SurfaceState`, `MinimapCartographer`, `AmbientSoundField`, `GameplayScene`, §8.7, §8.20.10, §8.24.2 |
| D28 | **Mais autoria no Tiled (25/11/2026):** classes `Atmosphere`, `AmbientEmitter`, `Pickup` e `Clue`; `variant` em `Prop`; `edge_falloff_m` em `ScatterArea`; transição de bioma no chão e na vegetação (§8.20.6, §8.20.8, §8.20.11, §8.20.12, I-28, I-29). Decidido: **(a)** presets em `Content/Rendering/atmospheres.json`; **(b)** `zones.ambience_*_cue` removidos; **(c)** tabela de save `player_collected_pickups` (save v3, migração aditiva da v2) e constante `pickup_respawn_s` = 600 s; **(d)** Rastro #2 obrigatório na M3 (`m3_obj_clue`); **(e)** ervas coletáveis que rebrotam (Guaraná → Caldo, Sangue-de-Dragão → Extrato, Timbó → novo item `timbo_vine`, tipo `material`, só venda); **(f)** Pertences dos Caçadores com sprite `str_fear_clue_props`, variante `torn_basket` | Névoa, luz e som de fundo eram iguais no mundo todo, chão e vegetação trocavam no retângulo da região, e Rastros e coletáveis (arte pronta) não tinham onde ser colocados | `build_tiled_project.py`, `TiledWorldReader`, `WorldLayout`, `AtmosphereField`, `AtmospherePresets`, `TimeOfDay`, `LoopMixer`, `AmbientSoundField`, `VegetationScatter`, `CollectibleSet`, `SpriteProps`, `RpgSessionController`, esquema e seeds |
| D29 | **Aposentadoria de `tex_water_amazon_river` (26/11/2026):** removida do `GDD_ASSETS.json` porque a água usa simulação/shader óptico em GPU (`WaterFluidSimulation` + `WaterRenderer`) | Remove pendência obsoleta do catálogo de assets | `docs/GDD_ASSETS.json` v1.7 |
| D30 | **Empunhadura presa ao caminho (26/11/2026; revisada por D31):** nova coluna `items.required_class_id` (só em `weapon`; nula = qualquer caminho). As 5 armas iniciais pertencem à própria classe, o *Malho de Basalto* ao Caminho da Pedra e a *Lança dos Antigos* fica sem caminho (relíquia). Uma Empunhadura de outro caminho não equipa (aviso `ui.bag.wrong_path`), e a Cabana de Troca não a lista nem vende | A amarração da arma ao caminho permanece como regra de jogo (R-5, R-9); a justificativa visual original de D18 e a restrição de Veste e Talismã invisíveis caem com D31 (ADR 0001) | R-5, R-9; `EquipmentRules`, `ShopService.CollectOffered`, `RpgHudOverlay`; esquema, `008_items.sql`, `GDD_ESQUELETO` Bloco 4 |
| D31 | **Protagonista em *paper doll* 3D pré-renderizado (26/11/2026 — [`ADR 0001`](adr/0001-protagonista-paper-doll-3d.md)):** revisa D18 apenas para o protagonista (O Calado); NPCs, inimigos, chefes e fauna seguem em D18. Corpo (6 variantes: `neutral` + 5 `classes.palette_variant`) e todos os 15 equipamentos (`items.item_type = 'equipment'`) são renderizados em camadas separadas no Blender (`tools/render_protagonist_3d.py` + `tools/pack_protagonist_layers.py`, bases CC0 Quaternius) e empilhados pelo motor em ordem fixa (`body → outfit → talisman → weapon`) | Veste e Talismã passam a aparecer no sprite, e cada Empunhadura aparece nas costas/cintura/mãos fora do golpe e em mão no ataque/cast usando seu `attack_style` (`swing`, `thrust`, `claws`, `blowgun`; `attack_thrust` sem arma); sem skinning 3D em runtime; banco inalterado | `ADR 0001`; §5.1, §8.22; `SpriteSheet`, `ActorView`, `BillboardBatch`, `GameplayScene`, `AssetCatalog`, `TitleBackdrop`; `GDD_ASSETS.json`, `GDD_ESQUELETO` Bloco 4, `CREDITS.md`; `ProtagonistPaperDollContentTests`, `ProtagonistActorViewTests` |
| D32 | **Salto em arco estilo *Diablo* em `Space` e Esquiva movida para `LeftControl` (26/11/2026):** revisa A-3/P19 com aprovação humana. A Esquiva (`GameAction.Dodge`) sai de `Space` para `LeftControl` (com migração automática de `settings.json` legado), e entra `GameAction.Jump` em `Space` (sem conflito com `Confirm` em `Enter`; a V52 restringe o Space de `Confirm` aos menus de entrada e ao diálogo). O salto usa arco parabólico direcional (movimento ou cursor) dirigido por `balance_constants` (`jump_distance_m`, `jump_height_m`, `jump_duration_s`, `jump_cooldown_s`), mantendo colisão 2,5D (Selos/paredes/água funda), sombra no chão e feedback de pouso | Controles separados sem conflito com a esquiva nem com `Confirm`; salto legível na câmera de cima sem quebrar barreiras de zona; animação usa pose de salto/esquiva até haver clipe 3D dedicado | A-3, §8.3, §8.7; `KinematicController`, `GameplayEvents`, `InputService`, `SettingsScene`, `GameplayScene`, `ActorView`, `ParticleSystem`, `FeedbackDirector`, `GameAudioRouter`; `004_balance_constants.sql`, `pt-BR.json`, `GDD_ESQUELETO` Bloco 3/4 |
| D33 | **Árvores na escala da câmera de cima (26/11/2026; revisada em 27/11/2026):** a pedido humano, as árvores da mata ficam ~45% menores, na proporção do *Diablo*: a maioria com 5–7,5 m, 3–4× a protagonista (1,75 m). Antes tinham ~7,5–20 m, acima da altura da câmera (~15 m). Escala das `ScatterArea` de mata 1,25–2,1 → 0,70–1,10; palmeiras e árvores mortas da cratera 0,9–1,3 → 0,75–1,05; mata de borda 1,2–2,0 → 0,85–1,3; e as 5 Samaúmas da Clareira (`nat_kapok_tree`, modelo de 20 m) recebem `scale = 0,45` (~9 m de altura e ~11 m de copa — ainda imponentes frente à mata comum, sem cruzar a câmera). Para a mata continuar fechada, as matas regionais têm ~2× a densidade e ~¾ do espaçamento mínimo (5,2 → 3,8 m): vegetação 5.797 → 8.779 instâncias, +1,2 ms por quadro no ponto medido (build Debug). `flora_tree_health` 120 → 220 mantém o esforço de derrubar (vida = constante × escala) | As copas deixam de tampar o jogador e a tela (incluindo as Samaúmas da base); a mata fica mais cheia, com mais árvores menores | `tools/build_world_skeleton.py` (`TREE_SCALE`, `KAPOK_SCALE`), 7 mapas regenerados, `VegetationScatter`, `FloraProfile`, seed `004_balance_constants` |
| D34 | **Alcance de combate e caminho exibidos no hover de equipamentos (27/11/2026; revisado por D35):** nova coluna `items.combat_range` (`'melee' \| 'ranged'`, obrigatória em `equipment_slot = 'weapon'` e nula nos demais, imposta por `CHECK`). Com D35, tanto `tucum_blowgun` quanto `storm_staff` são `'ranged'` e as demais 5 armas são `'melee'`. O cartão flutuante de item ao passar o mouse (Bornal e Cabana de Troca) exibe o tipo de combate (`Corpo a corpo` / `À distância`) em Empunhaduras e o Caminho exigido (ou `Qualquer Caminho`) em todo equipamento, destacando em vermelho e bloqueando o cursor quando a arma pertence a outro caminho | O jogador vê no hover se a arma é corpo a corpo ou à distância e qual caminho exige antes de tentar equipar ou comprar; o dado alimenta diretamente o combate `melee` × `ranged` | `docs/database_schema.sql`, `data/seed/008_items.sql`, `ItemDefinition`, `WeaponCombatRange`, `SqliteGameDataSource`, `RpgHudOverlay`, `Content/Localization/pt-BR.json`, `DATABASE_DESIGN.md`, `Core.Tests`, `Infrastructure.Tests`, `Content.Tests` |
| D35 | **Ataques diferenciados por arma, projéteis do jogador e `AttackVfxSystem` (27/11/2026; pose do cajado revisada por D40):** cada Empunhadura declara seu perfil em `items.effect_json` (`vfx_profile`, `hit_weight`, chaves de `balance_constants` para alcance/velocidade), evitando IDs no código (I-12). Armas `'ranged'` (*Zarabatana de Tucum* e *Cajado de Tormenta*) disparam `PlayerProjectile` com colisão segmento-círculo (sem *tunneling*) contra inimigos, props destrutíveis e bloqueadores sólidos; *Cajado de Tormenta* reutiliza o clipe `cast_*` do paper doll no ataque básico (quadro 3 = disparo) com efeitos especiais de saída (vórtice/clarão), voo (orbe + ribbon trail + ondas na água) e chegada (estouro de tormenta); *Garra de Osso* gera 3 marcas paralelas em 4 variações aleatórias incluindo cortes em X (2×3 marcas). Golpes pesados gravam `SurfaceChannel.Scar`, perturbam `WaterFluidSimulation` e ajustam hit-stop/kick direcional de câmera | Combate legível e distinto para cada uma das 7 armas sem novos renders 3D; dono único de VFX mantido em `FeedbackDirector` (§4.4) | `PlayerProjectile`, `WeaponCombatProfile`, `GameplayEvents`, `RpgSessionController`, `ActorView`, `BillboardBatch`, `AttackVfxSystem`, `ParticleSystem`, `FeedbackDirector`, `TopDownCamera`, `GameAudioRouter`, `GameplayScene`, `004_balance_constants.sql`, `008_items.sql` |
| D36 | **Inimigo atingido persegue o jogador (27/11/2026):** a pedido humano, qualquer golpe do jogador (corpo a corpo, projétil ou habilidade) provoca o inimigo atingido: ele enche o medidor de suspeita e entra em `Chase` vindo de `Idle`/`Patrol`/`Alert`/`Return`, rastreando o jogador por `enemy_provoked_memory_s` (4 s) mesmo sem vê-lo. A *Cabaça de Fumaça* e a coleira cancelam a provocação. O primeiro golpe furtivo ainda recebe o crítico garantido, porque o crítico é calculado antes do evento | Antes, um golpe pelas costas, de longe (zarabatana/cajado, D35) ou antes do medidor de suspeita encher não fazia o inimigo reagir | `EnemyStateMachine`, `AwarenessMeter`, `RpgSessionController`, `004_balance_constants.sql` |
| D37 | **Itens de missão brilham no mundo (27/11/2026):** a pedido humano, `Pickup`s de missão (`mission_id`) ou de item `quest` ganham brilho dourado no mapa do jogo, e não só o losango do minimapa: poça de luz, halo, coluna de luz e partículas, com a coluna externa e as partículas visíveis através da folhagem. O brilho some junto com o item (pego ou missão inativa) | Na M2, os 3 Pertences dos Caçadores (0,6 m) sumiam na vegetação da margem, e o jogador não tinha pista de onde estavam | `QuestPickupGlowVfx`, `BillboardBatch`, `GameplayScene` |
| D38 | **Save automático ao fechar o jogo + `SaveService` único (27/11/2026):** a pedido humano, revisa P41. A Fogueira de Pedra continua sendo save manual e ponto de renascer, e agora fechar o jogo (janela, Alt+F4, sair pelo menu, desligar o sistema) também salva todo o progresso onde o jogador está. Ao carregar, o jogador volta a essa posição e à hora do dia salva, que antes era sempre gravada fixa em 10,5 h. Todo save passa por `Core/Session/SaveService` | Fechar o jogo perdia tudo desde a última fogueira; um ponto único evita repetir a lógica de salvar a cada gatilho novo | `SaveService`, `RpgSessionController`, `GameplayScene`, `GameHost`, `pt-BR.json` |
| D39 | **Save automático a cada minuto (27/11/2026):** a pedido humano, além da fogueira e do fechamento (D38), o perfil é salvo sozinho a cada `autosave_interval_s` (60 s) de jogo, sem aviso na tela. A gravação vai para uma `Task` de fundo, com o snapshot capturado na thread principal e um lock único dentro do `SaveService` (exceção registrada na §6.4) | Um travamento ou um processo morto à força perdia tudo desde o último save; gravar na thread principal travaria ~40 ms a cada minuto | `SaveService`, `RpgSessionController`, `004_balance_constants.sql` |
| D40 | **Cajado de Tormenta aponta para o alvo no ataque básico (27/11/2026):** a pedido humano, revisa D35 só na pose: o ataque básico do *Cajado de Tormenta* deixa de reutilizar `cast_*` (em que a mão esquerda lança e o cajado fica solto na mão direita) e passa a usar o clipe novo `attack_point` (estilo `point`, ação UAL `Pistol_Shoot`): o cajado, seguro com as duas mãos, aponta para onde o personagem olha, sobe à mira, dá um coice no quadro 3 (disparo, I-18) e assenta. `ActorView` escolhe `attack_<estilo>` para armas `'ranged'` com pose própria (`blowgun`, `point`) e cai em `cast` quando as folhas não têm o clipe. Corpos (6), Vestes (4), Talismãs (4) e o cajado ganham `attack_point`; o `cast` do cajado e as demais armas não mudam | O jogador vê o personagem mirar o cajado no inimigo no instante do disparo, em vez de um gesto de magia com a outra mão; o projétil, o VFX e o banco não mudam | `ADR 0001` §3, §4.3, §5.2, §6; `tools/render_protagonist_3d.py`; folhas `body_*_action` e `item_*_action` (cajado, Vestes, Talismãs); `ActorView`; `ProtagonistActorViewTests`, `ProtagonistPaperDollContentTests`; `GDD_ASSETS.json`; `content-src/art/protagonist3d/DELIVERY.md` |
| D41 | **Fogueira de Pedra grande, modelada no Blender (27/11/2026):** a pedido humano, a Fogueira de Pedra (`str_stone_campfire`) passa de uma fogueira pequena (anel de ~1,3 m, quatro toras) para uma fogueira grande no estilo indígena. O anel tem ~2,4 m e 10 pedras de rio; cinco toras ficam em estrela (*fogo de estrela*), com uma pirâmide de lenha de 1,3 m, leito de cinzas e brasas. O modelo é gerado por `tools/make_stone_campfire.py` (Blender 4.5, materiais procedurais assados num atlas de 1024 px, ~4,3 mil triângulos) a partir da cena-conceito aprovada (`content-src/art/props/campfire_concept/indigenous_campfire.blend`). A fogueira deixa o `tools/make_clearing_structures.py`. O fogo do código (`CampfireVfx`) acompanha a escala: chamas de até ~2,3 m à frente das toras, halo luminoso, brasa pulsando no leito, luz no chão com 3,8 m de raio e um reflexo fraco de 6,5 m no entorno, além de mais fagulhas. O bloqueio de colisão vai de 0,75 para 1,2 m de raio; o ponto de chegada a 2 m do centro continua livre | Fogueira maior e mais luminosa, que marca o ponto de save à distância; ninguém atravessa as pedras | `tools/make_stone_campfire.py`, `tools/make_clearing_structures.py`, `Content/Structures/stone_campfire.*`, `CampfireVfx`, `GameplayScene` (`StructureByKind`), `GDD_ASSETS.json` |
| D42 | **Vento na mata: copa das árvores balança e folhas caem (27/11/2026):** a pedido humano, revisa D2 (objetos de ambiente estáticos) e a regra do `WorldBuilder` segundo a qual *"trees > 2.5 m remain completely stationary"*. Novo `Client/World/WindField` é dono único do vento (§4.4): uma direção que vagueia e uma força em rajadas (duas senoides lentas de frequências incomensuráveis), com fase por posição para que árvores vizinhas nunca se movam em bloco. O `VisibleProp` passa a carregar duas matrizes — `World` desenha as `OpaqueParts` (tronco e galhos) e `LeafWorld` as `CutoutParts` —, então **o tronco fica plantado e só a copa se inclina**, com pivô a 38% da altura e inclinação de até 0,089 rad na rajada cheia (números reais, D57), seguindo a direção do vento em vez de um eixo fixo. Rotacionar a árvore inteira como se faz com arbusto faria o tronco parecer borracha, que é a razão da exclusão original. Todo modelo de cenário acima de 2,0 m classificado como copa pelo `SceneryClassifier` balança assim; o arbusto continua balançando inteiro por `_swayModels`. Novo `Presentation/Vfx/FallingLeavesVfx` derruba folhas das copas próximas ao jogador: pool próprio de 224 dentro do `ParticleSystem` (nunca disputa com as 768 partículas de combate), queda com flutuação lateral, giro e deriva pelo mesmo `WindField`, morrendo ao tocar o chão. O `WorldBuilder.CollectCanopiesNear` varre as copas num raio de 34 m e é atualizado a cada 0,75 s, não por quadro, para o custo não crescer com o tamanho da mata. **Shader de vento por vértice (aprovado por humano em 27/11/2026):** para mover *galhos* e não só a folhagem, novo `Content/Shaders/vegetation_wind.mgfx`, gerado por `tools/build_shaders.py` (`build_vegetation_shader`) no mesmo pipeline GLSL→MGFX v11 já usado por água e fumaça, sem dependência nova. Ele substitui `BasicEffect`/`AlphaTestEffect` **apenas nas árvores de copa** — rochas, arbustos e estruturas seguem nos efeitos padrão, limitando o alcance de qualquer regressão. O deslocamento por vértice é pesado por `(altura acima da forquilha)² × (0,40 + 0,60 × distância do eixo)`, então o tronco fica imóvel e a ponta do galho é o que mais anda; o vértice ainda cai um pouco ao inclinar, para o galho arquear em vez de esticar, e a folhagem ganha uma flutuação cruzada mais rápida. A iluminação replica o que `SetupLighting` fazia no `BasicEffect` (casca) e o pré-cálculo de `leafLight` que o `AlphaTestEffect` esperava (folha), via flag `lightingEnabled`; o *alpha ref* de 128/255 é preservado. Com o shader ativo, `LeafWorld` volta a ser igual a `World` nas copas, porque o shader passa a mover folha e galho juntos — evitando que a folhagem descole dos galhos. Se o `.mgfx` faltar ou não carregar, o `WorldBuilder` registra aviso e cai no modo de inclinar a copa inteira por matriz | A mata deixa de ser um cenário parado: galhos e copa dobram na rajada, folhas caem sob as árvores e o tronco permanece plantado | `Client/World/WindField`, `SceneryClassifier`, `SceneryData` (`VisibleProp.LeafWorld`), `Rendering/Vegetation/VegetationRenderer` (desenho por vento), `WorldBuilder.CollectCanopiesNear`, `Presentation/Vfx/FallingLeavesVfx`, `GameplayScene`, `tools/build_shaders.py`, `Content/Shaders/vegetation_wind.mgfx` (D57) |
| D43 | **Samaúma autoral substitui o modelo CC0 (27/11/2026):** a pedido humano, o `nat_kapok_tree` deixa de ser o CC0 *Amazon Inspired Tree* de FabinhoSC e passa a ser modelo próprio, feito no Blender 5.0 a partir de referência fotográfica aprovada. Tronco procedural com 8 **sapopemas** (raízes tabulares, traço que o `GDD_ASSETS.json` já descrevia na espécie), fuste limpo de 11 m e copa em guarda-chuva com galhos varrendo na horizontal. A folhagem **não** usa massas esféricas: são buquês palmados de 5-7 folíolos (a samaúma tem folha composta), cada folíolo um losango de 2 triângulos com caimento e orientação aleatórios, espalhados ao longo dos galhos e deslocados do eixo para dar volume, mais um preenchimento no miolo da copa — sem ele a vista de topo mostrava um anel vazado, que é justamente o que a câmera top-down enquadra. O modelo tem **20 m** exatos e base em y = 0, então `KAPOK_SCALE = 0,45` continua dando ~9 m no jogo e os 7 mapas não precisam ser regerados; a copa caiu de 12,7 m para **10,3 m** no jogo, voltando para dentro dos ~11 m que a D33 calibrou. São 33.264 triângulos (5.668 de casca em `kapok_bark` → `OpaqueParts`; 27.596 de folhagem em `kapok_leaf_cutout` → `CutoutParts`): o sufixo `_cutout` garante `CullNone`, sem o qual os folíolos de face única sumiriam vistos por baixo. As texturas de casca e folha são geradas junto com a malha (estrias verticais na casca; gradiente base→ponta com nervura na folha); `kapok_tree_01_TreeBarkUV.png` e `kapok_tree_01_UVMapOptimized_cutout.png` permanecem na pasta porque `brazil_nut_tree_01..03` ainda as referenciam. Como na D41, o modelo é **reproduzível a partir do repositório** por `tools/make_kapok_tree.py` (roda dentro do Blender com `--factory-startup`, determinístico por `--seed`), e não depende de nenhuma cena `.blend` salva | A Samaúma deixa de ser asset de terceiros e passa a ter silhueta e folhagem próprias, coerentes com a espécie e com o enquadramento da câmera, regeneráveis por script | `tools/make_kapok_tree.py`, `Content/Nature/Trees/kapok_tree_01.{obj,mtl}`, `kapok_tree_01_bark.png`, `kapok_tree_01_leaf_cutout.png`, `docs/GDD_ASSETS.json` |
| D44 | **Direção de arte sombria: paleta dessaturada e vinheta (27/11/2026):** a pedido humano ("o jogo está com uma cor muito viva, preciso de algo mais escuro que passe a temática de suspense/terror amazônico"), o jogo deixa o dia-claro saturado e passa a um verde-cinza húmido e encoberto, coerente com a identidade de `GDD_HISTORIA.md` (folclore amazônico sombrio, horror psicológico crescente). Três camadas, nessa ordem de força: **(a) paleta mestre no `TimeOfDay`** — as 12 chaves de céu, horizonte e luz ambiente foram reautoradas; o meio-dia cai de ambiente branco puro (255) para `150, 154, 144` e o céu de azul vivo (`48, 126, 204`) para ardósia-esverdeada (`41, 64, 82`); a noite fica ~45% mais escura e perde o tom violeta; o sol vai de `255, 244, 220` para `186, 184, 168` e a lua de `145, 172, 232` para `88, 104, 138`; a névoa quase não clareia para o branco (0,16 → 0,09) e fecha de 85–220 m para 68–172 m. Como terreno, vegetação (inclusive o shader de vento da D42), billboards HD-2D e água leem todos o mesmo `LightingState` (§8.21; o céu saiu na V40), essa única mudança reescala o jogo inteiro. **`NightFactor` passa a ser autorado por chave** em vez de inferido do brilho do ambiente (`1 − (amb.X − 0,345)/0,655`), porque aquela fórmula amarrava as fases do dia ao valor absoluto do ambiente: escurecer o meio-dia colocaria `DayPhase.Dusk` ao meio-dia, com névoa e luz de crepúsculo. **(b) presets de atmosfera** (`Content/Rendering/atmospheres.json`): o `default` continua neutro em 1,0 (a §8.20.11 segue valendo — o grade global é do `TimeOfDay`), mas cada bioma foi empurrado para o medo; a Clareira para de **clarear** (era `1,03/1,04/1,02` com névoa 1,15) e vira neutra-fria, o Igapó vai a `0,46` de distância de névoa e a Cratera a `0,40`. **(c) vinheta** (`Client/Rendering/PostFx/MoodVignette`, passe `PostProcess` já previsto na §6.3): escurece os cantos até um quase-preto frio, 0,46 de dia e 0,68 na noite fechada; registrada **depois** do `DrawPostProcessPass`, porque é a resolução do alvo de cena da água que devolve o quadro final ao backbuffer. É independente da máscara do *Breu* (§8.21), que é raio de jogabilidade. **Albedo:** só as duas verdes saturadas do chão (`Grass` e o piso de mata padrão) e as chaves de folhagem (copa, arbusto, samambaia, haste — as de samambaia e haste estavam em 230–248, quase branco) foram dessaturadas; lama, leito, pedra e cinza já eram contidos e estão sendo calibrados em outra frente, então ficaram intactos | O jogo era um dia tropical claro e saturado, que contradizia o tom do roteiro; agora o chão da mata vive em penumbra encoberta e cada bioma tem um medo próprio. Nenhuma regra de jogabilidade, posição, asset ou dado mudou: é só apresentação | `Core/World/TimeOfDay` (paleta, `NightFactor` por chave, névoa), `Content/Rendering/atmospheres.json`, `Client/Rendering/PostFx/MoodVignette`, `GameplayScene` (registro do passe), `WorldBuilder` (`MaterialColor`, `MaterialSpec` de folhagem); §8.20.11, §8.21 |
| D45 | **Solo de mata autorado, anti-tiling estocástico e calibração de albedo (28/11/2026):** a pedido humano ("gostei desse solo [brown_mud_leaves_01], nossa area de grama deve ser esse" e posterior "melhore esse solo, ele parece um pano com estampas, seguindo o mesmo padrão"), o chão de floresta do `WorldBuilder` substitui o ruído procedural pela textura fotográfica de 1024 px tileable `Content/Textures/ground_dense_forest.png` (Poly Haven CC0 por Rob Tuytel, asset catalogado `tex_ground_forest`). Para eliminar o artefato visual de repetição em malha ("estampa de tecido"/wallpaper), três técnicas foram combinadas: **(a) Shader de terreno anti-tiling (`Content/Shaders/terrain_surface.mgfx`, gerado por `tools/build_shaders.py`):** amostragem estocástica com duas frequências e rotação de 41° entre camadas em espaço de mundo (camada 1 a ~10,5 m; camada 2 rotacionada a ~17,5 m com offset espacial), mescladas por ruído senoidal orgânico contínuo; a autocorrelação de repetição do grid cai a zero; fallback automático para `BasicEffect` preservado caso o shader não exista; **(b) Harmonização cromática da textura:** atenuação do foco isolado de musgo verde fluorescente para evitar o efeito de "carimbo" periódico na visão aérea; **(c) Modulação macro-orgânica em `TerrainColor` e `MaterialColor`:** ruído FBM de múltiplas frequências (75 m, 25 m e 9 m) variando entre húmus escuro e úmido (0,76) sob copas e folhiço seco âmbar/dourado (1,10) em clareiras ensolaradas, quebrando a uniformidade em escala de tela | Terreno ganha fidelidade visual de folhiço amazônico e barro com aparência contínua, orgânica e não-repetitiva; zero artefato de estampa ou grid periódico | `Content/Textures/ground_dense_forest.png`, `Content/Shaders/terrain_surface.mgfx`, `tools/build_shaders.py`, `WorldBuilder`, `docs/GDD_ASSETS.json` (`tex_ground_forest`), `docs/ESPECIFICACAO_TECNICA.md` |
| D46 | **Vaga-lumes interativos e ancorados ao mundo (28/11/2026):** a pedido humano ("os vagalumes, preciso que ajuste pois eles parecem apenas bolinhas que aparecem e somem na camera, quero que seja interativo para o personagem e não algo para o jogador"), os vaga-lumes saem do `SkyRenderer` (onde eram discos de 50 cm flutuando até 6,5 m na frente da lente sem física) e passam a ser elemento vivo da mata em `Client/Presentation/Vfx/FirefliesVfx`. **(a) Ancoragem ao terreno:** altitude amostrada sobre a cota do chão (`getTerrainHeight`), mantendo os insetos entre 0,40 m e 1,40 m no sub-bosque (máximo 2,20 m ao fugir), eliminando pontos na lente da câmera. **(b) Interatividade com o protagonista:** quando a personagem se aproxima correndo ou em movimento rápido (< 3,4 m), os vaga-lumes se assustam (`StartleTimer`), emitem pulso de alarme (`AgitatedPulse`) e dispersam ativamente na direção oposta ao deslocamento do jogador, ganhando sustentação para cima e ziguezagueando; quando a protagonista está parada ou caminha devagar, eles mantêm voo calmo e suave ao redor sem fugir. **(c) Fidelidade visual:** renderização concêntrica de duas camadas (núcleo diminuto e brilhante de 8 cm em amarelo-branco + halo difuso de 26 cm em verde-limão bioluminescente), ritmo orgânico de respiração biológica (fase de pulso com intervalo escuro) e fade suave ao nascer e morrer, sem popping | Vaga-lumes deixam de parecer artefatos 2D colados na tela e passam a ser fauna viva da mata noturna que reage diretamente à movimentação da protagonista | `Client/Presentation/Vfx/FirefliesVfx.cs`, `GameplayScene.cs`, `SkyRenderer.cs`, `docs/ESPECIFICACAO_TECNICA.md` |
| D47 | **Mais luz noturna e janela diurna ampliada (28/11/2026):** a pedido humano ("a iluminação do jogo parece esta bugado, muito escuro durante a noite, aumente 10%. E parece que fica só de noite, ajuste isso"), a iluminação ambiente do `TimeOfDay` recebe reforço gradual de até 10% conforme `NightFactor` se aproxima de 1, limitado a branco e preservando os matizes do bioma. A curva de amanhecer começa mais cedo e o anoitecer mais tarde: a faixa de luz plena passa de 0,38–0,66 para 0,28–0,70 do ciclo de 600 s. Períodos forçados de missão não mudam. | Noite legível sem remover a atmosfera; exploração livre passa mais tempo em luz diurna | `Core/World/TimeOfDay`, §8.21 |
| D48 | **Ataque básico à distância segue o alvo marcado ou o ponto da mira e mostra o alcance máximo (28/11/2026):** zarabatana e cajado limitam o projétil à distância do alvo marcado; sem alvo marcado, o projétil termina no ponto da mira no chão. Ambos respeitam o alcance máximo definido nos dados. Uma linha fina e translúcida no chão indica esse limite, alinhada ao alvo ou à mira. A pose e a direção da animação acompanham o alvo durante a preparação do disparo, preservando o quadro do clipe. | Disparo e animação deixam de seguir uma distância/direção fixa; o jogador vê o limite da arma antes de atacar | §8.12, §8.22; `RpgSessionController`, `PlayerProjectile`, `ActorView`, `GameplayScene`; `balance_constants` |
| D49 | **Prévia de mira padronizada e indicador opcional (28/11/2026; padrão desligado a pedido humano em 29/11/2026):** a linha de alcance máximo dos ataques básicos à distância pode ser ocultada em Configurações → Geral (`ShowRangedAttackIndicator`, padrão desligado). Todas as prévias de mira de habilidade e ataque usam `TargetingPreviewStyle` com a mesma paleta neutra e níveis de opacidade por camada (limite, trajetória, destino); cores elementais permanecem nos efeitos lançados. | Menos ruído visual e leitura consistente antes de confirmar ataques e habilidades, sem remover a escolha do jogador de exibir a linha de alcance | §8.12, §8.25; `UserSettings`, `SettingsScene`, `TargetingPreviewStyle`, `GameplayScene`, `pt-BR.json` |
| D50 | **Luz diurna mais legível com contraste atmosférico (29/11/2026):** a pedido humano, a iluminação de dia ganha ambiente neutro elevado (meio-dia `184, 188, 178`), sol mais forte (`220, 214, 192`) e vinheta reduzida para `0,22`; os biomas, a paleta sombria e a iluminação noturna mantêm suas características. A intenção é usar a leitura clara de volumes de ARPGs como Diablo sem copiar sua paleta ou remover o suspense amazônico | O dia deixa de parecer desproporcionalmente escuro, com cenário e personagens mais fáceis de ler | §8.21; `Core/World/TimeOfDay`, `Client/Rendering/PostFx/MoodVignette` |
| D51 | **Save v4/v5, `world_behavior_json` e migrações antes da v1 (registrada em 29/11/2026, V46; política fixada por V33):** o save ganhou `player_aligned_seal_stones` (v4, pedras do *puzzle* sobrevivem ao recarregar) e `player_pending_mission_rewards` (v5, recompensa sem espaço no Bornal espera); `mission_objectives.world_behavior_json` descreve elenco de defesa e escolta, encontros e falas no marcador e `time_on_complete`; constantes `objective_encounter_activation_radius_m` e `objective_encounter_spawn_radius_m`. Revisa a D16: as migrações de save **já existem antes da v1**, uma por versão (§8.19) | Saves de teste dos devs continuam abrindo a cada mudança de esquema; RISK-8 passa a valer desde já | §8.17, §8.19; `SaveSchemaMigrations`, `MissionWorldBindings`, `database_schema.sql`, `004_balance_constants.sql` |
| D52 | **Chefes dirigidos por dados — `BossEncounterProfile` (registrada em 29/11/2026, V46; estendida por V10):** cada chefe declara em `enemies.behavior_json` as fases (`phases[]` com limiar de vida, padrão, agressividade, *adds*, aviso, estágio e forma), o pulso de névoa (`mist_pulse`), se nasce no marcador do objetivo (`spawn_on_objective`, `spawn_toast_key`) e quem o sucede (`succeeded_by`) | Sem máquina de duas fases fixa nem números de chefe em C#; a M4 e as formas da M8 (V56) rodam de dados | §8.13; `BossEncounterProfile`, `BossPhaseMachine`, `RpgSessionController.WorldSimulation`, `012_enemies.sql` |
| D53 | **Trava de movimento no ataque básico (registrada em 29/11/2026, V46; entrou em 27/11 com o commit `09e0855`):** o golpe corpo a corpo, e o à distância sem alvo marcado, travam o movimento por `basic_attack_cooldown_s` (0,42 s); com arma à distância e alvo marcado pode-se atacar andando; salto, esquiva e morte soltam a trava | Golpe com peso e direção legível; o arqueiro com alvo marcado mantém a mobilidade | §8.12; `RpgSessionController.Combat` (`IsActionMovementLocked`), `GameplayScene.FixedStep`, `pt-BR.json` (`ui.manual.attack_desc`) |
| D54 | **Bônus contra alvo Marcado (registrada em 29/11/2026, V46; entrou em 26/11 com o commit `43d1f12`):** o status `Marked` (habilidades `mark_target`: *Marca do Túmulo*, *Faro de Caçador*; e o *Dardo de Timbó*) multiplica o dano recebido por `marked_damage_bonus_mult` (1,20), etapa 3b do pipeline | Marcar tem valor de combate, não só de mira | §8.12; `CombatResolver`, `004_balance_constants.sql` |
| D55 | **Condução de tormenta em poça molhada (registrada em 29/11/2026, V46; entrou com o commit `869c95a`; regra fechada por V07 e, quanto à base do dano, por V66):** a linha de tormenta que cruza uma zona `wet` conduz dano aos inimigos dentro dela, com eletrocutado e microatordoamento (`storm_conduct_damage_mult`, `storm_conduct_stun_s`, `storm_conduct_shock_s`) | Combo elemental entre *Atoleiro da Cheia* e *Estalo de Tormenta* da classe Estações | §8.12; `LineFissureBehavior`, `GroundZones`, `FeedbackDirector`, `004_balance_constants.sql` |
| D56 | **VFX de habilidade com malhas 3D estáticas e shader próprio (registrada em 29/11/2026, V46; revisa D2/A-4 só para VFX):** os efeitos de habilidade podem usar malhas leves (`Content/Vfx/Meshes/vfx_{pillar,ring,vortex,dome}.obj`, asset `vfx_five_elements`) desenhadas com `skill_vfx_surface.mgfx`, além de spritesheets e partículas | Efeitos elementais com volume sem *skinning*; personagens, criaturas e itens continuam 2D | §6.3 (`CustomEffects`), §8.26; `SkillVfxSystem`, `SkillVfxSurfaceRenderer`, `GDD_ASSETS.json` |
| D57 | **Números reais do vento (registrada em 29/11/2026, V46; corrige a D42):** pivô da copa a 38% da altura (`WindField.CanopyPivotFraction`), inclinação máxima de 0,089 rad (~5,1°) na rajada cheia (`CanopyLeanRadians`), flutuação da folhagem 0,167 m, arbusto 0,030 rad; copa = modelo de cenário acima de 2,0 m (`SceneryClassifier`); folhas caindo num *pool* próprio de 224 dentro do `ParticleSystem` (o combate tem 768), copas coletadas num raio de 34 m a cada 0,75 s; o desenho por vento está no `VegetationRenderer` (não mais em `WorldBuilder.DrawWindParts`) | A D42 passa a descrever o que roda | D42; §8.21; `WindField`, `SceneryClassifier`, `VegetationRenderer`, `FallingLeavesVfx`, `ParticleSystem` |

Decisões adicionais ficam registradas nesta tabela; ADRs em `docs/adr/` são opcionais e restritos a mudanças estruturais grandes (§14.4).

#### 18.1.1 Decisões do dono na auditoria de 29/11/2026 e aceite de 30/11/2026 (V01–V93)
Decisões tomadas pelo dono a partir da auditoria de 29/11/2026, mais os aceites da Fase 1 e da música de combate em 30/11/2026. **Estado** diz o que está no código depois da rodada 4 (rodadas 1 a 4): *Feito* ou *Parcial*; o que falta está na §18.4 (`PI-n`) e o que espera resposta do dono, nas perguntas `Q-n`. V51–V59 foram tomadas depois da rodada 1 e entraram na rodada 2; V60 e V61, na rodada 3; V62–V77 respondem às perguntas Q-1 a Q-16 das rodadas 2 e 3 e entraram na rodada 4 (a V70 com o detalhe dado pelo dono na mesma data). V88 responde à Q-23.

| ID | Decisão | Onde | Estado |
|---|---|---|---|
| V01 | F5 (*Salvar na Fogueira*) só funciona perto de uma Fogueira de Pedra | §8.19; `RpgSessionController.SaveAtCampfire` | Feito |
| V02 | Morte na escolta da M3: as ondas param e a escolta volta ao ponto inicial | §8.17; `RpgSessionController.Missions`/`Death` | Feito (teste: `SessionMissionRulesTests`) |
| V03 | Período forçado de missão, até concluir o objetivo com `time_on_complete` (a trava do relógio do mundo foi trocada pelo período local na V103) | §8.17; `MissionClock` | Feito → V103 |
| V04 | Extratos: recarga curta entre usos, constante nova no banco (`extract_cooldown_s` = 3,0 s) | §8.14, R-4; `ConsumableCooldown`, célula Q da HUD, `ui.toast.extract_cooldown` | Feito |
| V05 | A arma inicial pode ser vendida e a cabana revende a arma do caminho | §8.16; `ShopService`, `014_shops.sql` | Feito |
| V06 | *Dardo de Timbó* aplica Marcado e Enfraquecido por `duration_seconds`, como diz o texto; "fazer o VFX" | §8.12; `ProjectileBehavior`, `CombatResolver`, `ActorStatusVfx` | Feito |
| V07 | Condução: uma vez por alvo por lançamento, a maior poça vence, dano conduzido = 55% do golpe final da linha | §8.12; `LineFissureBehavior` | Feito (base do dano decidida pela V66) |
| V08 | Árvore de habilidades atual é provisória: completar os nós por nível como no GDD | §8.11, §8.15 | Feito → V53 → V61 |
| V09 | Inimigos usam A* quando perdem a visão, com `NavGrid` global como na especificação | §8.9; `NavigationService`, `PathFollower` | Feito (A* em todo movimento; grade própria dos chefes) |
| V10 | Fases e formas de chefe vindas de `behavior_json`, com a estrutura da §8.13 | §8.13; `BossEncounterProfile`, `EnemyBehaviorCatalog` | Feito (`stage`/`form` consumidos por `EnemyView`; PI-5 resolvido em V106) |
| V11 | Regras da noite: `night_only`, luz na percepção e perigo noturno | §8.10; `SpawnDirector`, `PerceptionSystem` | Feito (V54, V59) |
| V12 | Empurrão aplicado aos atores; "garantir VFX" | §8.12; `CombatResolver`, `KinematicController`, `FeedbackDirector` | Feito |
| V13 | Chefes e encontros voltam com a vida cheia quando o jogador morre | §8.17 | Feito (*adds* de fase incluídos) |
| V14 | Lentidão: vale a mais forte, piso global no banco; documentar Marcado e escudo | §8.12; `StatusEffectsComponent` | Feito |
| V15 | Zoom pela roda do mouse aprovado | §8.23; `TopDownCamera`, `camera.json` | Feito |
| V16 | Remoção da transparência de copas é definitiva | §6.3, §8.23 | Feito |
| V17 | Rito das Cinzas: o GDD vence; corrigir a D25, dar dono e seção e persistir a recarga | D25, §8.20.13; `AshRiteService` | Feito (constantes com valor padrão: PI-12) |
| V18 | Corrigir a luz invertida do terreno e recalibrar com capturas antes/depois | §8.21; `TerrainRenderer`, `TexturedGroundExposure` | Feito (recalibrado pela V60) |
| V19 | Mapa do mundo gerado inteiro do `WorldLayout`, com boa qualidade visual e bordas homogêneas | §8.25; `WorldMapImage`, `MapBorders` | Feito |
| V20 | Telegrafia do ataque inimigo: disco no alcance real (corpo a corpo), linha até o alvo (à distância) | §8.13; `EnemyAttackGeometry`, `CombatFeedback` | Feito (desenhada no inimigo interpolado) |
| V21 | Zonas da *Névoa Cega* e da rajada da *Dádiva das Estações* com visual próprio de névoa/rajada, sem poça | §8.26; `ElementVfxPalette` | Feito (névoa própria, sem poça; a rajada tem `zone_tag` e redemoinho próprios: V73) |
| V22 | Vaga-lumes: ajustar o código à D46 | §8.26; `FireflySwarm`, `fireflies.json` | Feito |
| V23 | Sprites com *mipmaps* e minificação linear (com capturas de comparação) | §8.22; `TextureLoader`, `BillboardBatch` | Feito (também nos sprites translúcidos) |
| V24 | Prévia de arma no Totem com os mesmos estilos de VFX do jogo | §8.25; `TotemVfxStyles`, `AttackVfxPresets` | Feito |
| V25 | Conflito ao remapear: trocar as teclas automaticamente | §8.3; `InputBindings.TryRebind` | Feito |
| V26 | Teclas fixas de UI (setas e WASD sempre) | §8.3, §8.25 | Feito (modais do HUD em `Navigate*`) |
| V27 | Separador decimal vírgula ("1,5 s") | §8.25; `UiNumberFormat` | Feito |
| V28 | Hotbar de 4 na v1 | §8.3, §8.6 | Feito (com V58) |
| V29 | Save corrompido: quarentena (renomear `.corrupt`) e começar limpo, com aviso | §8.19; `SqliteSaveRepository` | Feito (falha de atualização nunca é quarentena) |
| V30 | Penalidade da morte: salvar o snapshot completo logo após renascer | §8.19; `RpgSessionController.Death` | Feito |
| V31 | Implementar fogueiras descobertas, posição da estação e recarga do Rito; remover os demais campos sem uso | §8.19; save v6 | Feito |
| V32 | Carregar a Parte 2 de `docs/database_schema.sql` em runtime | §8.19; `SchemaBootstrap` | Feito |
| V33 | Migrações antes da v1: lista ordenada, um passo por versão; registrar a política | §8.19, D51; `SaveSchemaMigrations` | Feito (cópia `.v{N}.bak`; confirmação no CI Windows: PI-13) |
| V34 | Save ao desligar no Windows: fechar a janela e Alt+F4 bastam | §8.19 | Feito |
| V35 | Atualizar a especificação ao código agora; registrar a extração de `GameSession`/`GameSimulation` como pendente | este documento (v1.0), §4.4, §5.1 | Feito (extração: PI-1) |
| V36 | Validação de conteúdo: parse tipado na carga + testes de conteúdo; falha rápida em DEBUG | §8.5; `SkillEffectCatalog`, `ItemEffectCatalog`, `EnemyBehaviorCatalog`, `NpcAbilityCatalog` | Feito (linha de inimigo inválida em Release → tela de erro da carga: V64) |
| V37 | *Game feel* concentrado no `FeedbackDirector` | §8.26 | Feito |
| V38 | Estado de luz único por quadro (`LightingState`) | §8.21 | Feito |
| V39 | Camada `Client/UI` com layout compartilhado e projeto de testes do Client | §8.25, §11.4; `Client.Tests` | Feito |
| V40 | Remover o passe de céu | §6.3 | Feito |
| V41 | Tamanhos de colisão de tronco e rocha em `balance_constants` | §8.21; `SceneryCollisionProfile` | Feito (também as classes de vida do cenário) |
| V42 | Som e *pitch* de cada arma no `effect_json` da arma | §8.24; `WeaponSoundBook` | Feito |
| V43 | IDs de conteúdo no código vão para os dados | §11.2 | Parcial (PI-12) |
| V44 | Música da v1: marcar como planejada na especificação e definir a fase | §8.24 (Fase 4, Etapa 4.3) | Feito (reprodução OGG em V84; combate e chefes em V88; música regional retirada em V89) |
| V45 | Regra de sincronia do `AGENTS.md`: trocar `BuildManualEntries()` pelo `ManualInputDiagram` e listar os pontos de sincronia | `AGENTS.md` §3 | Feito (com `ControlHints` e V52) |
| V46 | Registrar como aprovadas as decisões não documentadas | D51–D57; V15 (zoom), V16 (copas), V01 (F5) | Feito |
| V47 | Apagar `firefly_01.*` e `shunshin_*.mgfx` | `Content/`; `GDD_ASSETS.json` | Feito (`tools/make_firefly.py` também) |
| V48 | Apagar as 21 chaves sem uso do `pt-BR.json` | `pt-BR.json` | Feito (restos: PI-6) |
| V49 | Atualizar o `PLANO_DESENVOLVIMENTO` marcando o que está feito (fase não informada) | `PLANO_DESENVOLVIMENTO.md` | Feito (fase calculada do próprio plano: V77) |
| V50 | PC de referência = a máquina do dono | §18.2 | Feito |
| V51 | Chefes ficam imunes a empurrão só por uma habilidade deles: pacote de habilidades de NPC em dados (`behavior_json`); primeira habilidade = a cada X s imune por 5 s, com sinal visual; X provisório 15 s no banco | §8.12, §8.13; `Core/Abilities/Npc` | Feito (X = 15 s PROVISIONAL em `behavior_json`; fios soltos: PI-2) |
| V52 | Space confirma só nos menus de entrada (título, perfis, configurações) e avança o diálogo; modais do jogo (Cabana, Bornal, Rito das Cinzas, Fogueira, Totem) só com Enter ou clique; a D32 continua | §8.3, §8.25; `MenuConfirm` × `Confirm`, `ControlHints` | Feito |
| V53 | Nós da árvore (V08): propor um RASCUNHO com efeitos existentes; o dono revisa e aprova antes de entrar no jogo | §8.11 | Feito (rascunho aprovado: V61) |
| V54 | `zones.night_danger_mult` aumenta o ALCANCE DE DETECÇÃO dos inimigos no *Breu* (não o dano) | §8.10 | Feito |
| V55 | Manter: sem objetivo com `time_on_complete`, o período fica parado a missão inteira | §8.17 | Feito |
| V56 | Formas do Anhangá-Vazio (M8): limiares de 75% / 50% / 25% (provisório) e a luz da Lanterna perto do chefe adianta a troca em 10% de vida | §8.13; `012_enemies.sql`, `BossPhaseMachine` | Feito (nenhuma forma é pulada: portão de vida, V62) |
| V57 | Os 5 IDs de elemento são *tags* estáveis permitidas na tabela de paleta de VFX (com teste de conteúdo); documentar | §8.26, §11.2; `ElementVfxPalette` | Feito |
| V58 | Hotbar: alinhar Core, save e esquema a 4 slots; saves antigos com slot 5/6 vão para o primeiro slot livre | §8.6, §8.19 (save v7) | Feito |
| V59 | Lanterna no *Breu*: `perception_breu_light_mult` = 0,6; a lanterna ilumina o JOGADOR, que passa a ser visto a alcance cheio (risco × recompensa) | §8.10 | Feito (lanterna sempre acesa: V68) |
| V60 | Crepúsculo depois da correção da luz do terreno (revisão W8 S1): subir `TexturedGroundExposure` de 0,48 para ~0,56 (crepúsculo perto do anterior, meio-dia ~15% mais claro) | §8.21; `TerrainMeshBuilder` | Feito (0,56; quadro inteiro ao anoitecer aceito: V69) |
| V61 | Conflito D1 da revisão da V53: escolhas da árvore só nos Graus pares 2–14; pontos de habilidade só nos Graus pares (sem ponto sobrando; o ápice do Grau 14 custa 2 e usa o ponto da Maestria). Por classe, 10 nós novos: modificadores nos Graus 6 e 10, ativa ou passiva nova nos Graus 8 e 12, ápice no 14; nomes aprovados (D8). D3 pai = raiz, D5 pacote A, D6 pacote B, D7 números provisórios, D9 arte provisória, D10 rótulos "Habilidade Passiva"/"Modificador", D11 lados livres | §8.11, §8.15, §8.25, R-6, R-7; `009_skills.sql`, `010_skill_tree_nodes.sql`, `003_level_progression.sql`, `SkillTreeService`, `PassiveModifiers` | Feito (números PROVISIONAL; 50 ícones pedidos no `GDD_ASSETS.json`) |
| V62 | Portão de vida dos chefes: o dano que passa do limiar da próxima fase se perde, então toda forma ou fase sempre aparece, como nos RPGs (responde à Q-1) | §8.12, §8.13; `BossPhaseMachine.GateHealth`/`EvaluateHealth`, `HealthComponent.DamageFloor`, `CombatResolver`, `BossEncounterProfile` | Feito (uma fase por avaliação; teste: `BossHealthGateTests`) |
| V63 | Manter as regras de entrada e acrescentar uma curta carência ao abrir um diálogo, durante a qual Space ou avançar não avançam (Q-2) | §8.3, §8.18; `DialogueInputGate`, `DialogueRunner.StartCount`, `dialogue_advance_grace_s` | Feito (0,30 s PROVISIONAL; teste: `DialogueInputGateTests`) |
| V64 | Uma linha de inimigo inválida em Release mostra a tela de erro recuperável, como a da carga (Q-3) | §8.4, §8.5; `LoadingScene.IsFatal`, `GameplayScene.InitializeRpgAndHudStage` | Feito (teste: `LoadingFailureTests`) |
| V65 | Manter os valores PROVISIONAL até o *playtest* (Q-4) | §8.5, §18.4 (nota permanente) | Feito (calibrar no *playtest*) |
| V66 | Dano conduzido = 55% do dano FINAL que o golpe causou na linha, sem crítico novo (Q-5) | §8.12; `LineFissureBehavior`, `DamageRequest.AlreadyFinal`, `DamageResult.DamageBeforeGate` | Feito (fecha a V07; casos de borda: V80) |
| V67 | Levar os multiplicadores de hit-stop por tipo de golpe para `balance_constants` (Q-6) | §8.26; `HitStopTuning`, `hit_stop_{medium,critical,line_strike,conduction}_mult` | Feito |
| V68 | A Lanterna de Copaíba fica sempre acesa quando carregada (Q-7) | §8.10 | Feito (sem tecla de ligar) |
| V69 | Aceitar o crepúsculo que resultou da V60 (Q-8) | §8.21 | Feito (`TexturedGroundExposure` = 0,56) |
| V70 | Dar mecânica à imitação de vozes do *Eco-Faminto* (Q-9). Detalhe do dono, "Isca de voz": no *Breu*, um Eco que não viu o jogador emite de tempos em tempos uma voz imitada de um ponto perto dele, com ondulação visível; se o jogador chega perto do ponto, o Eco ataca primeiro com um golpe de emboscada mais forte. Números provisórios; um som existente fica provisório até um pedido de áudio separado, aprovado pelo dono | §8.10, §8.12, §8.13, §8.24, §8.26; `VoiceLureAbility`, `NpcAbilityDirector`, `VoiceLureVfx`, `012_enemies.sql` | Feito (7 números PROVISIONAL; `mimics_voice` retirada; som: pedido `aud_sfx_echo_voice_lure` aprovado na V83, arquivo pendente; palco na campanha: V78) |
| V71 | Chegar pelo Rito das Cinzas NÃO marca a fogueira como descoberta (manter) (Q-10) | §8.20.13; `AshRiteService` | Feito |
| V72 | Aceitar que saves de desenvolvimento antigos guardem os pontos de habilidade extras (Q-11) | §8.15 | Feito (sem migração) |
| V73 | Dar à rajada uma `zone_tag` e um visual próprios, distintos da névoa (Q-12) | §8.26; `009_skills.sql` (`gift_seasons_gust`: `zone_tag` `gust`), `ElementVfxPalette.SeasonsGustZone`, `SkillZones` | Feito (só visual; fecha a PI-10; intensidade: V82) |
| V74 | Aprovar a HUD e os controles como implementados, com os textos pt-BR novos listados (Q-13) | §8.3, §8.25 | Feito |
| V75 | Aprovar os textos e o comportamento da árvore de habilidades como implementados, com os textos pt-BR novos (Q-14) | §8.11, §8.15, §8.25 | Feito |
| V76 | Aprovar as escolhas de motor como implementadas: 240 FPS fixos com VSync desligado, janela de *spin*, demais limiares de declive em `MathF.Cos`, arbustos de espinho que balançam e caem, textos de falha da carga (Q-15) | §6.1, §8.4, §8.7, §8.20 | Feito |
| V77 | `font_ui` = DejaVu Sans Bold (licença no `CREDITS.md` e no catálogo); `app_icon` gerado por IA; a fase atual do plano é derivada do próprio plano e atualizada sozinha (Q-16) | `CREDITS.md`, `GDD_ASSETS.json`, `PLANO_DESENVOLVIMENTO.md`, `AGENTS.md` §4, §18.2; `tools/plan_status.py`, `PlanStatusTests` | Feito |
| V78 | Dar palco à isca de voz (Q-17): na M6, o Eco das ondas de defesa chega sem provocação (`unprovoked_enemies`); no *Igapó das Estações*, spawners noturnos de `hungry_echo` vazios até a M6 começar (`from_mission_id`) | §8.13, §8.20.6; `MissionWorldBindings`, `SpawnDirector.SetMissionGate`, `013_missions_and_dialogues.sql`, `season_igapo.tmj`, `tools/build_world_skeleton.py` | Feito (testes: `SpawnDirectorTests`, `MissionWorldAndClockTests`, `SessionMissionRulesTests`, `WorldMapContentTests`; os spawners entram na I-17 do `NavigationContentTests`) |
| V79 | Confirmar a emboscada e a isca como implementadas: o `Ambush` é gasto pelo próximo golpe básico, acerte ou erre; o ponto da voz acompanha o Eco; sem isca em `Alert`/`Return` (Q-18) | §8.13 | Feito |
| V80 | Confirmar os casos de borda da condução (a), (b) e (d); em (c), um golpe da linha todo absorvido por escudo conduz 0 mas ainda eletrocuta e atordoa quem está na poça (Q-19) | §8.12 | Feito |
| V81 | Chefe parado no portão de vida ganha um sinal próprio, "a forma resiste", em vez do brilho de escudo: só visual, sem texto, com o som de golpe que já existe (Q-20) | §8.13, §8.26; `DamageApplied.HeldByHealthGate`, `CombatResolver`, `FeedbackDirector`, `ParticleSystem.EmitGateResist` | Feito (teste: `BossHealthGateTests`; o pulso ainda não foi visto em jogo contra um chefe) |
| V82 | Intensidade do redemoinho da rajada aprovada como está, depois de uma captura da vitrine `seasons_gust` (Q-21) | §8.26 | Feito |
| V83 | Aprovar o pedido de áudio `aud_sfx_echo_voice_lure` como especificado: buscar primeiro um som CC0/CC BY; gerar só com confirmação humana (Q-22) | §8.24; `GDD_ASSETS.json` | Parcial (arquivo pendente; até lá, som provisório) |
| V84 | Aprovar o pacote NVorbis (MIT) para música em OGG e ligar música por região com *crossfade* e histerese de 8 m | §8.24, §12; `MusicDirector`, `OggMusicVoice`, `MusicRegionTracker`, `AudioBus.Music`, `UserSettings.MusicVolume` | Mecanismo de reprodução mantido; regra de música regional removida por V89 |
| V85 | Piloto de inimigo 3D pré-renderizado: Casca-Funda modelado por script no Blender (`tools/make_deep_bark_3d.py`, blocos rígidos no esqueleto CC0 UAL1, materiais PBR com texturas CC0 do ambientCG, luz realista) e renderizado a **96 px/m** (1,5× a densidade pintada; 128 px/m não cabe numa folha de 4096 e custaria ~110 MB de VRAM por criatura). Empacotador `tools/pack_3d_enemy_sheet.py` (célula recortada no tamanho real, base da célula = pé da pose parada, animações lado a lado por `col`). Estende a D31 ao Casca-Funda; se aprovado, o mesmo visual vale para o protagonista | §8.22; `SpriteSheet.SheetPixelsPerMeter`, `deep_bark_sheet.{png,json}`, `content-src/art/incoming/SOURCES.md` | Feito para o Casca-Funda (visual realista aprovado pelo dono; animações próprias por pose: guarda com os antebraços diante do rosto, golpe armado atrás da cabeça e batido com os dois punhos no chão — impacto no 4º quadro —, morte que desaba no lugar num monte de pedra e raiz; parado, andar e dano vêm do UAL1. Limite: a morte não pode tombar para a frente, porque a linha do chão da folha é a frente dos pés da pose parada e o que avança para a câmera seria cortado; os quadros finais do monte e o impacto do golpe passam essa linha em até ~0,3 m nas vistas S/SE. Verificado no jogo em 30/11/2026 com `AMAZONIA_DEBUG_COMBAT=passive|1` + `AMAZONIA_DEBUG_COMBAT_TARGET=deep_bark` (alerta, aviso de área, golpe com dano, morte e monte). Falta só decidir o protagonista) |
| V86 | Encerrar a Fase 1 por aceite do dono: a travessia formal de 2 regiões do S2 e o teste de saída da fase (mira responsiva + 60 FPS) passam a polimento opcional, sem alegar que os critérios medidos passaram. Registrar a VRAM observada (881 MiB de 1 GiB com as 7 regiões carregadas) e o desempenho observado (35–53 FPS). A meta NFR-1 continua valendo para a certificação global da v1. | `PLANO_DESENVOLVIMENTO.md` Fase 1; §3 NFR-1; §8.20.3; §15.3 S2 | Fase 1 concluída por aceite; travessia S2 e teste de mira/FPS opcionais nesta fase; NFR-1 segue obrigatório para a v1 |
| V87 | Aplicar os ajustes de gameplay aprovados: ataques básicos e golpes inimigos sem empurrão padrão; animações de ataque e habilidade mais lentas; Quadro de Incumbências (J) com lista, história, responsável e checklist dinâmico; indicadores discretos de pontos na HUD; recuperação gradual na Fogueira de Pedra após 5 s parado, preenchendo Vitalidade e Seiva em 10 s; Pergaminho das Cinzas de uso único por 35 Âmbar; Pergaminho de Benzedura repara todo equipamento quebrado; Bornal compacta após mudanças; retirar trilhas pintadas nos mapas Tiled para alinhar mapa renderizado e minimapa; não desenhar uma segunda cópia do mascate quando a zona já tem seu NPC explícito | §8.12, §8.20, §8.25; seeds, `RpgSessionController`, `RpgHudOverlay`, `InventorySystem`, `GameplayScene.Actors`, mapas Tiled | Implementado; build Debug e Release sem erros ou avisos |
| V88 | Responder à Q-23: usar `zones.combat_music_cue` para combates comuns e `enemies.music_cue` para chefes; manter a música atual por 2 s após o último inimigo deixar de perseguir o jogador. Kauê e Anhangá-Vazio usam `aud_mus_final_boss` (asset único cobre as duas fases); Eco da Voz usa `aud_mus_miniboss` | §8.24; `database_schema.sql`, `005_zones.sql`, `012_enemies.sql`, `balance_constants`, `RpgSessionController`, `GameplayScene`, `MusicDirector` | Implementado; builds Debug e Release sem erros ou avisos. Música de mini-chefe e chefe fica em silêncio até os assets pendentes serem produzidos |
| V89 | Remover música ambiente/regional da v1: exploração fica silenciosa e somente combate/chefes acionam trilha. Excluir `zones.music_cue`, atribuições regionais e `MusicRegionTracker`; retirar `aud_mus_clearing_base`, `aud_mus_forest_day` e `aud_mus_night_tension` dos requisitos ativos. Sons e leitos ambientais continuam. | `database_schema.sql`, `005_zones.sql`, `ZoneDefinition`, `SqliteGameDataSource`, `GameplayScene`, `GDD_ASSETS.json`, §8.24, plano e créditos | Implementado; banco de conteúdo regenerado e builds Debug/Release sem erros ou avisos |
| V90 | Autorizar a execução do lote fácil-médio de assets: Isca de voz sem palavras; sons de habilidade por elemento; loops posicionais de cachoeira, igarapé e anfíbios; leitos de tormenta/Cratera; ecos não verbais catalogados sem gatilho narrativo; Lanterna toca uma vez ao ser recebida; silêncio súbito começa na segunda cena do prólogo. | §8.24; `GDD_ASSETS.json`, `SoundCatalog`, `GameAudioRouter`, `LoopMixer`, cenas do prólogo, gerador de áudio | Integrado; builds Debug/Release sem erros ou avisos; playtest do dono pendente; ecos da Entidade seguem sem gatilho |
| V91 | Autorizar a textura `tex_ground_quarry_stone` no terreno: o shader amostra o basalto como terceiro material, com peso suave calculado dos tiles Tiled `QuarryStone`, preservando o canal existente da lama do Igapó e o fallback `BasicEffect`. | §8.20.5, §8.20.10, §8.21; `TerrainMeshBuilder`, `TerrainRenderer`, `tools/build_shaders.py`, `terrain_surface.mgfx` | Implementado; Debug/Release compilam. Aparência no jogo aguarda playtest do dono |
| V92 | Associar os VFX do atlas aprovado aos gatilhos: Cabaça ao usar; halo enquanto a Lanterna estiver no Bornal; Bruma-Fria na Cratera; pulsação e feixe nas telegrafias do Anhangá-Vazio; desintegração ao morrer e clarão ao se deslocar; vaga-lumes nos habitats Tiled; seiva tóxica nos projéteis do Cuspidor de Timbó. | §8.26; `FeedbackDirector`, `ToolsAndDeadLightsVfx`, `GameplayScene`, `EnemyProjectile` | Implementado; atlas ligado ao runtime; build Debug/Release sem erros ou avisos |
| V93 | PBR no terreno, começando só pelo chão da floresta: o shader do solo lê normal e roughness (`tex_ground_forest_nr`, normal XY em RG e roughness em B, dos mapas CC0 de `brown_mud_leaves_01`, empacotados por `tools/pack_terrain_pbr.py`) nas mesmas duas camadas do albedo; lama e pedreira ficam sem mapas. Sem meta nem teste de desempenho próprios para esta mudança (decisão do dono em 30/11/2026); custo observado de ≈ 2,6 ms por quadro em 1920×1080 no PC de referência. | §8.21; `TerrainRenderer`, `WorldBuilder`, `tools/build_shaders.py` (30/11/2026) | Implementado (DEBUG: `AMAZONIA_TERRAIN_PBR=0` desliga) |
| V94 | Toda regeneração aparece sobre o avatar do personagem ou NPC que a recebe, como número “+N” (verde para Vitalidade, azul para Seiva), a pedido do dono. Só visual: nenhuma regra ou número de jogo muda. | §8.26; `RegenTracker`, `FloatingCombatText`, `FeedbackDirector` (30/11/2026) | Implementado |
| V95 | As antigas trilhas (retiradas do chão na V87) continuam sem vegetação, a pedido do dono: 29 corredores `ClearPath` de 3 m nos sete mapas, sem pintura no chão nem no minimapa. | §8.20.8; `TiledWorldReader`, `VegetationScatter`, mapas Tiled (30/11/2026) | Implementado |
| V96 | Destacar no mundo o Rastro de Medo a investigar, a pedido do dono (o corpo da M3 passava despercebido e o coletor, que só surge depois dele, parecia faltar). A ordem do roteiro não muda. | §8.20; `FearTraceGlowVfx`, `RpgSessionController.IsClueHighlighted` (30/11/2026) | Implementado |
| V97 | Ao morrer o coletor, o personagem não é mais teleportado: volta a pé ao morador, e o Quadro de Incumbências marca a falha, a pedido do dono. Save v8. | §8.17, §8.19; `MissionRunner`, `RpgSessionController`, `RpgHudOverlay`, `SaveSchemaMigrations` (30/11/2026) | Implementado |
| V98 | Na mata o personagem fica de fato oculto, com base na nuvem de esporos, a pedido do dono; atacar revela por 2 s. | §8.10; `RpgSessionController`, `FeedbackDirector`, `balance_constants` (30/11/2026) | Implementado |
| V99 | Pedras-selo passam de sprite 2D a modelo 3D: o menir de Dartmoor (artfletch, CC BY 4.0), escolhido pelo dono, recortado e reduzido a 5 mil triângulos; o estado alinhado é só o brilho. | §9.3; `tools/make_seal_stone.py`, `GDD_ASSETS.json`, `CREDITS.md` (30/11/2026) | Implementado |
| V100 | Animação das Pedras-Selo, escolhida pelo dono: apagada, a pedra fica virada e solta poucas partículas; ao alinhar, treme, levanta poeira e gira até a posição em 1,6 s, depois brilha com muitas partículas. Só visual. | §8.26; `SealStoneVfx`, `WorldBuilder.SetStructurePose`, `FeedbackDirector` (30/11/2026) | Implementado |
| V101 | Arte de *O Eco da Voz* produzida (referência aprovada pelo dono): folha de 1 direção, 256 px, `idle`, `patrol`, `alert` (invocação), `attack` (grito, impacto no quadro 4), `hurt`, `death`. A barra de vida acompanha a altura do sprite. | §9.5; `tools/pack_boss_sheets.py`, `Content/Sprites/Bosses/`, `CombatFeedback` (30/11/2026) | Implementado |
| V102 | Chefes sempre disponíveis em suas arenas (`BossArena` no Tiled), exceto as arenas da M8 (`master_kaue` e `void_anhanga`), que ficam suprimidas até a conclusão de `m8_dead_lights` (decisão do dono em 05/12/2026) para não bloquear nem antecipar a confissão no altar (`m8_obj1`). Morto, o corpo fica no chão com contagem de 60 s e o chefe retorna. Revanche não dá XP, Âmbar nem o espólio comum do inimigo; há 60% de chance (provisório) de 1–3 itens da floresta, 1–2 de cada: brilho e mão sobre o corpo até coletar, tela *Espólio* (duplo clique ou *Coletar tudo*). A luta da missão mantém as recompensas. Cronômetros e espólio não são salvos. | §8.13; `BossArenaDirector`, `BossLoot`, `RpgSessionController.BossArenas`, `RpgHudOverlay.Loot`, mapas, `balance_constants` (30/11/2026, rev. 05/12/2026) | Implementado |
| V103 | Período de missão **local, sem travar o relógio do mundo**, por decisão do dono, pensando no online: a missão impõe o Breu (ou o período forçado) só à visão do jogador e às regras do encontro; o relógio do mundo corre sempre e é o que o save grava. A visão viaja até o período a 4 h/s (`time_of_day_local_blend_hours_per_s`). Vale para todas as missões com `forced_time_of_day` (M3–M8). O roteiro não muda ("a mata calou antes da hora"); a Tupiara não foi movida | §8.17; `MissionClock`, `TimeOfDay`, `EvaluateBreu` | Feito |
| V104 | Travar o movimento durante a habilidade, como no golpe corpo a corpo, a pedido do dono (o personagem deslizava na pose de conjuração) (06/12/2026) | §8.12; `RpgSessionController.Interactions`, `ActorView` | Implementado |
| V105 | **Autonomia delegada para fechar a v1 (19/12/2026):** o dono pediu a finalização completa sem intervenção e autorizou o Claude a adotar a opção recomendada de cada pendência de design, registrando-a aqui como **revisável**. Valem V105 a V110. Lore, nomes e termos continuam só os de `GDD_HISTORIA.md`, `GDD_ROTEIRO_MISSOES.md` e `GDD_DICIONARIO.md`; nada de enredo novo | AGENTS.md §1 | Registrada; revisável |
| V106 | **Chefe final 100% sprite (a pedido do dono, 19/12/2026):** o *Anhangá-Vazio* deixa de ter o modelo 3D do Blender (`anhanga_metamorphic.blend` e os quadros renderizados foram apagados). As quatro folhas (`void_anhanga_2a_sheet`, `void_anhanga_2a_forms_sheet`, `void_anhanga_transition_sheet`, `void_anhanga_2b_sheet`; a 2A foi dividida em duas para não passar de 4096 px) são refeitas como pixel art gerada (D18, §9.5), 1 direção, células de 512 px, com as formas 2A `jaguar_shadow`, `faceless_mother` e `cloaked_man`. O Kauê Servo (Fase 1) já era sprite e fica como está | D18; §9.5; `GDD_ASSETS.json` (`boss_void_anhanga`) | Feito (folhas, `EnemyView`, `thorn_burst`; testes em `FinalBossSpritesTests`) |
| V107 | **M7, Guarda dos Sem-Volta (reconcilia roteiro e seed; revisável):** vale o roteiro, com os cinco arquétipos em tier 5, uma elite de cada, em vez de cinco *Eco-Faminto*. O *Eco-Faminto* já é tier 5 e entra como está. *Vulto-Tocado*, *Cuspidor de Timbó*, *Casca-Funda* e *Fera-Torta* ganham uma definição elite (`<id>_elite`, `difficulty_tier` 5) que reaproveita a folha do arquétipo com troca de paleta (cinza-osso, olhos em laranja pálido, como o catálogo já descreve) e multiplicadores `elite_health_mult`/`elite_damage_mult` em `balance_constants` (PROVISIONAL, playtest). Nenhuma arte nova | `GDD_ROTEIRO_MISSOES.md` (M7); `GDD_ASSETS.json` | Feito (4 linhas `*_elite`, `palette_tint`, M7 `defend` `sem_volta_ambush`; playtest pendente) |
| V108 | **D20, retrato do Kauê revelado (revisável):** `portrait_master_kaue_revealed` entra por um novo `portrait_mood` `revealed`, usado só em `dlg_m8_confession`. O humor `dark` continua nas falas da M6. Mantém o spoiler da M8 fora das cenas anteriores | `GDD_ROTEIRO_MISSOES.md` (M6, M8); §18.2 D20 | Feito (já no schema e em `dlg_m8_confession`; retrato `portrait_master_kaue_revealed.png`) |
| V109 | **Números do mundo (revisável):** profundidade máxima de vau (`water_wade_max_depth_m` = 0,9) e vida do poste de treino (`training_post_max_health` = 60) já estão em `balance_constants` e ficam. Estruturas da vila: reusar os props existentes, sem NPC novo além do catálogo. Vida da floresta: sons posicionais (`AmbientEmitter`) e a fauna da V110, sem tipos novos. Spawners das missões: o marcador `spawn_at_marker` de `world_behavior_json` já cobre M2 a M8. Qualquer valor novo nasce PROVISIONAL, com a palavra na descrição (V65) | V65; §8.5 | Decidida |
| V110 | **Fauna ambiente fechada em 4 espécies:** onça-pintada, harpia, urubu-rei e coruja-rasga-mortalha (`docs/prompts/05_fauna.md`); vaga-lumes continuam partículas. Arte gerada em lote pelo Codex (D18) com autorização do dono em 19/12/2026 e referências aprovadas por checagem contra o guia de estilo | `GDD_ASSETS.json` (`fauna_amazon_ambient`) | Feito (4 folhas; `AmbientFaunaSimulation` + `AmbientFaunaView`; `fauna_*` em `balance_constants`) |
| V111 | **Música do chefe final: um loop, dois movimentos** *(revisável, 19/12/2026, autonomia delegada V105)*: `mus_final_boss_p1.ogg` (32 s, 16 compassos) já traz o movimento trágico do Mestre (compassos 0–7) e o cósmico do Anhangá-Vazio (8–15); não se gera `p2` nem se cria troca de música por fase. Evita código novo de áudio por estágio; o dono revê no playtest e, se quiser troca por fase, pede a `p2`. | `GDD_ASSETS.json` (`aud_mus_final_boss`) | Feito |
| V112 | **Extração parcial de `GameSession` e `GameSimulation` (PI-1)** *(19/12/2026, autonomia delegada V105)*: o estado de bookkeeping da sessão (slot 1 a 3, perfil, dificuldade, tempo jogado e simulado, zona, fogueira ativa, ponto de renascer, fogueiras descobertas, Rito das Cinzas, mortes e contagem da morte) saiu do `RpgSessionController` para `Core/Session/GameSession`, e a ordem do passo fixo (13 etapas, §6.2) e do passo da sessão (17 etapas) virou `FixedStepPhase`/`SessionStepPhase` em `Core/Session/GameSimulation`, executadas por `StepPipeline<T>`. Comportamento, números e ordem inalterados; a API pública do `RpgSessionController` é a mesma (propriedades encaminham para a `GameSession`). Só a falta de sessão pula etapas (0, 5, 6, 7) | Torna a ordem I-7 um invariante do `Core` testável sem MonoGame e tira o estado puro do controlador; as regras do mundo ficam no `Client` até saírem sem tipos de apresentação (PI-1 segue parcial) | `GameSession`, `GameSimulation`, `RpgSessionController`, `GameplayScene.Simulation`, `GameSessionTests`, `GameSimulationTests` |
| V113 | **Destino de Yara em aberto na v1** *(20/12/2026, autonomia delegada pelo dono)*: Kauê admite na confissão que **deixou Yara ser levada** (`dlg_m8_confession`), sem dizer se ela vive; nenhum texto afirma vida ou morte (regra NC-3). Resolve a lacuna entre `GDD_HISTORIA` e o roteiro | `GDD_HISTORIA` §1, `GDD_ROTEIRO_MISSOES` M8, `NARRATIVA_CONTRATO` | Feito |
| V114 | **M5 mantém 4 Feras-Tortas** nos focos de Fungo-Bruma (já validado em playtest); o roteiro foi alinhado ao jogo, e o resumo da missão deixou de falar em "três focos" | `GDD_ROTEIRO_MISSOES` M5, `013_missions_and_dialogues.sql` | Feito |
| V115 | **Epílogo, cenas de chefe e juiz de narrativa:** (a) `EpilogueScene` abre ao concluir a última missão da história (derivada dos dados, `CampaignStart.FinalMission`) após `epilogue_delay_s` e devolve o jogador à cratera; (b) o tipo `boss_phase` agora é consumido por `intro_dialogue_id` (Eco da Voz: voz de Yara) e `defeat_dialogue_id` (queda de Kauê antes do Anhangá-Vazio); (c) narração (orador nulo) permitida para indicações de cena do roteiro (capuz e cicatriz na M6, colar na M8); (d) os objetivos da M8 não nomeiam Kauê (NC-15); (e) o **agente `story-judge`** (`.claude/agents/story-judge.md`) e `NarrativeContinuityTests` revalidam a história a cada mudança de texto; (f) arte do epílogo gerada pelo Codex no padrão do Prólogo (`ui_epilogue_scenes`), com OK do dono | §8.4, §8.13, §8.17, §8.18, `NARRATIVA_CONTRATO`, `docs/prompts/13_epilogue.md` | Feito (arte: ver `GDD_ASSETS.json`) |

### 18.2 PC de referência (D10, resolvida por V50)
Máquina do dono do projeto, coletada em 29/11/2026. É contra ela que se mede NFR-1 (p99 ≤ 16,7 ms) e o critério de 60 FPS do plano (P44).

| Componente | Valor |
|---|---|
| CPU | AMD Ryzen 5 7535U (6 núcleos / 12 threads, até 4,63 GHz) |
| GPU / driver OpenGL | AMD Radeon 680M integrada (Rembrandt), driver Mesa OpenGL |
| RAM | 22 GiB |
| Armazenamento (SSD/HDD) | SSD NVMe 512 GB (SK hynix) |
| Sistema operacional | Ubuntu 24.04.5 LTS, kernel 7.0.0-44-generic |
| Monitor | 1680×1050 a 60 Hz |
| Resolução de teste | 1280×720 e nativa do monitor (1680×1050) |

Não há decisão de arquitetura pendente. A fase atual do plano de desenvolvimento não é escrita à mão: `tools/plan_status.py` a calcula a partir das caixas marcadas de `PLANO_DESENVOLVIMENTO.md` (a fase mais baixa com critério de saída em aberto) e o teste `PlanStatusTests` acusa o bloco desatualizado (V77, decidida em 29/11/2026).

### 18.3 Ações de documentação
| ID | Ação | Documento | Estado |
|---|---|---|---|
| AC-1 | Personagens, NPCs, inimigos, chefes, fauna e itens/pistas como spritesheets `.png + .json` em `Content/Sprites/`; apenas objetos de cenário selecionados em 3D (`.obj`) | `GDD_ASSETS.json` (v1.3) | Feito |
| AC-2 | Decisão "billboard × 3D" atualizada para HD-2D com spritesheets; Fase 0 e spikes S1/S2 atualizados | `PLANO_DESENVOLVIMENTO.md` | Feito |
| AC-3 | Arquivo de save único (D4), mundo contínuo (D13), estilo HD-2D com spritesheets (D2) e fórmulas (D11/D12) | `GDD_ESQUELETO.md` | Feito |
| AC-4 | Obrigatoriedade desta especificação, ADR para exceções e comentários em inglês | `AGENTS.md` §3 | Feito |
| AC-5 | `balance_constants`, `classes.power_weight_*`, `enemies/npcs.sprite_asset_id`, `items.world_sprite_asset_id`, `save_profiles.game_version` | `database_schema.sql`, `DATABASE_DESIGN.md` | Feito |
| AC-6 | Lista `forbidden-words` legível por máquina | `GDD_DICIONARIO.md` §1 | Feito |
| AC-7 | Câmera fixa e billboard inclinado (D15); ângulo único de autoria dos spritesheets | `GDD_ESQUELETO.md`, `PLANO_DESENVOLVIMENTO.md`, `GDD_ASSETS.json` | Feito |
| AC-8 | Enxugamento pragmático para 2 devs (D16) | `ESPECIFICACAO_TECNICA.md`, `PLANO_DESENVOLVIMENTO.md`, `AGENTS.md`, `DATABASE_DESIGN.md`, `database_schema.sql` | Feito |
| AC-9 | Refatoração direta da base sem `Legacy/` paralelo e reorganização de `Content/` (D17) | `ESPECIFICACAO_TECNICA.md`, `PLANO_DESENVOLVIMENTO.md`, `GDD_ASSETS.json` (v1.4), `AGENTS.md` | Feito |
| AC-10 | Reescrita do `CONTEXTO_IA.md` e arquivamento dos docs do protótipo | `docs/CONTEXTO_IA.md`, `docs/archive/` | Feito |
| AC-11 | Prompts de arte e propostas visuais aprovadas (D18) | `docs/prompts/`, `GDD_ASSETS.json` (v1.5), `GDD_DICIONARIO.md`, `GDD_ESQUELETO.md`, `GDD_ROTEIRO_MISSOES.md` | Feito |
| AC-12 | Reconciliação com o código e registro das decisões da auditoria (V35, V45, V46, V49) | esta especificação (v0.9), `AGENTS.md`, `CONTEXTO_IA.md`, `PLANO_DESENVOLVIMENTO.md`, `DATABASE_DESIGN.md`, `GDD_ASSETS.json` (v1.8), `GDD_ESQUELETO.md` | Feito |
| AC-13 | Reconciliação final com o código das rodadas 2 e 3 (V51–V61, R2-X): pendências fechadas, perguntas ao dono listadas, árvore V61 no esqueleto e no dicionário, pedido dos 50 ícones novos | esta especificação (v1.0), `AGENTS.md`, `CONTEXTO_IA.md`, `PLANO_DESENVOLVIMENTO.md`, `DATABASE_DESIGN.md`, `database_schema.sql` (comentário da Parte 1), `GDD_ASSETS.json` (v1.9), `GDD_ESQUELETO.md`, `GDD_DICIONARIO.md` | Feito |
| AC-14 | Reconciliação com o código da rodada 4 (respostas V62–V77): portão de vida, condução, carência do diálogo, tela de erro de conteúdo, hit-stop no banco, rajada, isca de voz; perguntas Q-1 a Q-16 fechadas e Q-17 a Q-22 abertas; pedido de áudio da isca | esta especificação (v1.1), `CONTEXTO_IA.md`, `PLANO_DESENVOLVIMENTO.md`, `DATABASE_DESIGN.md`, `GDD_ASSETS.json` (v1.10) | Feito |

### 18.4 Pendências de implementação e perguntas ao dono
O que este documento descreve como decidido mas o código ainda não faz (depois da rodada 4 da auditoria de 29/11/2026). As rodadas 2 a 4 fecharam a PI-3, a PI-4, a PI-7, a PI-8, a PI-9 e a PI-10 inteiras e a maior parte das outras; as linhas abaixo guardam só o que sobrou, com o mesmo número. Ao fechar um item, atualize a seção citada e apague a linha.

| ID | Pendência | Decisão / origem | Seção |
|---|---|---|---|
| PI-1 | **Parcial (V112, 19/12/2026).** Feito: `Core/Session/GameSession` (estado de bookkeeping da sessão) e `Core/Session/GameSimulation` (ordem do passo fixo e do passo da sessão como pipelines nomeados, I-7), com `Core.Tests/GameSessionTests` e `GameSimulationTests`. Falta: as regras que ainda vivem nos parciais do `RpgSessionController` (~5 mil linhas: combate básico, inimigos, projéteis, escolta, objetivos, interações, conteúdo de mundo das missões) e as etapas do `GameplayScene` (movimento, pés na água, chuva) continuam no `Client`; cada etapa só sai quando deixar de depender de tipos do `Client` (`HitStopTuning`, `UiNumberFormat`, `Client.Debug`, views). Fica aberto até a última etapa sair, uma de cada vez | V35, V112 | §4.4, §6.2 |
| PI-2 | ~~Fios soltos do pacote de NPC~~ **Resolvido (19/12/2026):** `NpcAbilityDirector.Reset` já tem chamador (o despertar de um inimigo dormente); o evento sem assinante `NpcAbilityActivated` foi removido (o sinal visual lê o status `KnockbackImmune`); o piso de alcance corpo a corpo vem de `melee_min_reach_m`. **Resta:** o tempo engajado continua contando através de um estouro de coleira (avaliar em *playtest*) | V51 (revisão R2-A) | §8.13 |
| PI-5 | ~~M8: consumidor de `stage`/`form` e padrões de ataque de Kauê e do Anhangá~~ **Resolvido (19/12/2026, V106):** `EnemyView` troca de folha e de clipe por estágio/forma (`BossFormSheets`, `behavior_json.sprite_sheets`), com os clipes de entrada, quebra e transição; Kauê e o Anhangá (2A/2B) usam `thorn_burst` (PROVISIONAL). `succeeded_by` segue só validado | V10, V56, V106 | §8.13 |
| PI-6 | Textos de tecla que sobraram fora do `ControlHints`: `ui.loading.tip5` (Ctrl Esq., Espaço), `ui.manual.primary_skill_desc`, `ui.key.Skill1` (M2); chave sem uso `ui.hud.amber`; *hover* da lista de um modal sobrepõe o teclado; os caches do Totem ignoram a recarga de dados do modo dev | V48, V52 (revisão R2-D) | §8.3, §8.25 |
| PI-11 | Renderização e assets: máscara do *Breu* no `PostProcess` (os números do recorte — escuridão fora do raio, largura da borda, efeito sem Lanterna — ainda não estão decididos; o plano a retirou por redução de escopo); restos de arquivos de `Content/` abertos por caminho fora de `Client/Assets` (`skill_vfx_surface.mgfx` e `Sprites/Fauna` na `GameplayScene`); demais alocações por quadro do R7-15 (a lista do R7-15 não está em `docs/`; feitas: nomes de clipe, conjuntos de ids, `AtmosphereField`, etiqueta de escalão das barras, chave do `PortraitCache`). Feito: `WorldBuilder` separado em `TerrainMeshBuilder`, `WaterMeshBuilder` e `SceneryPlacement` sem as fachadas `Draw*` (R7-12); texturas do mundo carregadas uma vez pelo `AssetScope` (R6-16); `camera.json`, `atmospheres.json`, `fireflies.json`, `World/`, `Audio/` e `UI/Textures` roteados por `ContentFiles`/catálogo; `font_ui` e `app_icon` pelo catálogo | V40, R7, R9-22 | §6.3, §8.21, §9.2 |
| PI-12 | Dados: **resolvido (19/12/2026):** `AshRiteService` lê recarga e canal por `GetConstant` (falha rápido) e o canal `ash_rite_channel_s` agora age (o Rito demora esse tempo e quebra em combate ou morte; valor atual 0); a ordem das dificuldades, a dificuldade neutra, a zona e a fogueira iniciais vêm do banco (`Core/Definitions/CampaignStart`); o corpo do jogador antes da classe vem de `pre_class_*`. **Resta:** o kit inicial do jogador (ids de itens em `InitializePlayer`); a vitrine DEBUG de Estações procura texto em `effect_json` (só desenvolvimento); `dispels_mist`/`opens_zone` seguem só como texto de dica; em Release uma chave opcional de `behavior_json` escrita errada só vai ao log (V36: os testes de conteúdo, estritos, a pegam antes do build) | V36, V43 | §8.5, §8.20.13, §8.26 |
| PI-13 | Testes: I-17 também para `NpcSpawn`, `Clue` e `Pickup`; a cópia `.v{N}.bak` com o arquivo aberto pelo SQLite precisa passar no CI `windows-latest` (risco de violação de compartilhamento) | I-17, V33 (revisão R2-F) | §8.9, §8.19 |
| PI-15 | Desempenho (só se o `DebugOverlay` mostrar custo): `ReleaseNightSlots` aloca a cada passo; o `FillAround` da grade de chefe roda no meio do jogo, na primeira vez que um chefe se move; o raio de *spawn* é lido a cada *spawn* | revisões R2-B, R2-C | §8.9, §8.20.4 |
| PI-16 | Restos da rodada 4: uma fase de roteiro no **fim** da lista deixa a última fase com limiar sem portão (nenhum dado usa isso; a carga poderia recusar); `AlreadyFinal` pula também a defesa do jogador, então um golpe conduzido por um inimigo (nenhum conduz hoje) ignoraria a defesa; `Client.Tests/LoadingFailureTests` lê o banco real `Content/Data/game_data.db` (teste de cliente que depende do conteúdo); `Content/Audio/CREDITS.md` (mapa de uso) ainda não lista a *cue* provisória `enemy.echo.voice_lure`; o comentário XML de `DamageResult` repete o parâmetro `FinalDamage` | V62, V64, V66, V70 (revisão R4-A: N2, N4, N6) | §8.12, §8.13, §8.24 |

**Valores PROVISIONAL (V65, nota permanente):** ficam como estão até o *playtest*, cada um com a palavra PROVISIONAL na descrição da linha ou no comentário do dado (§8.5): `interval_s` 15 da imunidade a empurrão dos chefes; `enemy_melee_height_tolerance_m` 1,8; curva de fúria 1,0/1,0/1,35/1,35 e limiares 75/50/25 do Anhangá-Vazio; constantes de IA (recuo, encurralado, replanejamento); números da árvore V61; alcance ~12 m do dardo da Flora; `dialogue_advance_grace_s` 0,30 (V63); os 7 números da isca de voz (V70).

**Perguntas respondidas.** As perguntas Q-1 a Q-23 foram respondidas (Q-1 a Q-16: V62–V77; Q-17 a Q-22: V78–V83; Q-23: V88, §18.1.1). Nenhum Q permanece aberto.
