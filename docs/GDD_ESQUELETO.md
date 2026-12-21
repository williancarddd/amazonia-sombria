# Esqueleto do GDD: Versão Consolidada (v1 Jogável)

> **Status:** Consolidado a partir de [`GDD_HISTORIA.md`](GDD_HISTORIA.md), [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md) e [`GDD_ROTEIRO_MISSOES.md`](GDD_ROTEIRO_MISSOES.md).
> **Catálogo de assets (2 devs):** [`GDD_ASSETS.json`](GDD_ASSETS.json)
> **Modelagem de dados (SQLite, 100% em inglês):** [`database_schema.sql`](database_schema.sql) · [`DATABASE_DESIGN.md`](DATABASE_DESIGN.md)
> **Regra de engenharia:** Todo código C#, nomes de arquivos de código, tabelas, colunas e enums do banco de dados devem ser **em inglês**; os textos exibidos ao jogador seguem estritamente o [`GDD_DICIONARIO.md`](GDD_DICIONARIO.md).

---

## Ponto de partida (status das decisões-base)

| # | Decisão | Status |
|---|---|---|
| 1 | Personagens e elenco (protagonista silencioso + 6–8 NPCs nomeados) | **fechado** (Bloco 2) |
| 2 | RPG **offline** com **8 missões lineares** na v1 (5–10 min cada) | **fechado** (Bloco 5) |
| 3 | Mecânicas clássicas: Bornal (mochila), 3 ferramentas, 2 extratos (poções), árvore bifurcada, atributos distribuíveis, degradação ao morrer | **fechado** (Bloco 4) |
| 4 | **5 classes** elementais jogáveis (produção sequencial: 1 perfeita → outras 4) | **fechado** (Bloco 3) |
| 5 | Ambientação: **Floresta Amazônica sombria (folclore amazônico + terror cósmico)** | **fechado** (Bloco 0 e 1) |
| 6 | Dinâmica principal: **Ação em tempo real com câmera de cima (estilo *Diablo* / *Hades*)** | **fechado** (Bloco 0) |

## O que o protótipo atual oferece (e o que muda na Etapa 0)

- **Reaproveitável diretamente:** arquitetura MonoGame 3D/HD-2D, ciclo dia/noite, áudio por eventos (`Content/Audio/`), modelos base de natureza (`Content/Nature/`), sistema de habilidades com recarga, IA base de patrulha/alerta, mapa e menus.
- **Mudança obrigatória na Etapa 0:** trocar a câmera 3ª pessoa por **câmera isométrica / de cima** com mira no plano do chão (*Diablo*/*Hades*), substituir a arte oriental pela paleta amazônica e estruturar o banco **SQLite**.

---

## Bloco 0: Visão e escopo

Decisão:
- **Dinâmica principal (P1):** Ação em tempo real com **câmera de cima** (*Diablo* / *Hades*).
- **Ambientação (P2):** Floresta densa estilo **Amazônia**, inspirada no **folclore amazônico**, com personagens ligados a elementos da natureza e possibilidade de adquirir habilidades de outros elementos ao ter contato com as vilas.
- **Pitch em uma frase:** *"Um RPG de ação top-down na floresta amazônica em que um jovem órfão silencioso domina forças da natureza para investigar o desaparecimento da mãe e quebrar um ciclo de terror de 50 anos — até descobrir que seu próprio mestre serve à entidade."*
- **3 Pilares do jogo:**
  1. **Combate ágil com leitura clara** (ação em tempo real + pitadas de furtividade e *game feel* impactante).
  2. **Progressão tática e escolhas de build** (atributos distribuíveis, árvore bifurcada, Dádivas de Vila e degradação/reparo de itens).
  3. **Mistério e terror atmosférico na mata** (rastros macabros, zonas noturnas letais e revelação progressiva do pacto do Mestre).
- **Sensação do jogador (P3):** Ação com um pouco de furtividade (combate é o centro; missões específicas pedem discrição).
- **Duração da v1 (P4):** **1 a 2 horas** (8 missões de 5–10 min).
- **Tom (P5):** **Sério e épico** (*God of War*, *Tomb Raider*, *Wolverine*) com horror psicológico crescente (*It — A Coisa*).
- **Plataforma e controle:** PC com teclado e mouse (mira top-down via raycast no plano do chão); suporte a controle opcional depois.
- **Fora da v1 (P6):** Crafting, Multiplayer, Montarias/veículos, Escolhas que mudam o final, Dublagem completa (usar **onomatopeias** curtas nos diálogos).
- **Mantido na v1 (P6):** Desbloqueio progressivo de zonas do mapa conforme as missões avançam (estilo *GTA* via *Selos de Raiz*), estrutura preparada para missões secundárias e escalonamento de dificuldade dos inimigos (5 níveis iniciais + 3 presets Fácil/Normal/Difícil).

---

## Bloco 1: Mundo e história

Decisão:
- **Conflito central (P7):** Um ser cósmico extradimensional (*Anhangá-Vazio / O Faminto*, vindo do *Além-Céu*) caiu na floresta amazônica em um cataclismo pré-histórico (*A Rasgadura*), criando a **Cratera das Luzes**. Desperta a cada **50 anos** (*A Colheita*) por ~1 ano, alimentando-se do medo humano e metamorfoseando-se no maior medo das vítimas (forma verdadeira: **As Luzes Mortas**).
- **Plot Twist (O Pacto do Mestre):** Nos primeiros ataques há séculos, a entidade iria matar o **Ancião Kauê**; ele se ofereceu como servo em troca da vida eterna. Desde então, ele localiza e recruta jovens com afinidade elemental (os únicos capazes de ferir a entidade) para entregá-los **antes** que fiquem fortes o bastante.
- **Símbolo visível da ameaça:** *Bruma-Fria* avançando pela mata, *Fungos-Bruma* bioluminescentes, *Árvores-Ocas* perto da cratera e o silêncio súbito da floresta na *Boca da Noite*.
- **Por que existem 5 classes (P9):** A Clareira do Mestre ensina 5 caminhos ligados às 5 forças da natureza, correspondentes às **5 vilas elementais** da Mata-Mãe (onde o jogador pode aprender habilidades cruzadas — *Dádivas de Vila*).
- **Como contamos a história (P8, V87):** Caixas de diálogo com retrato + onomatopeias antes/depois das missões + 4 **Rastros de Medo** investigáveis no mapa. O *Quadro de Incumbências* reúne a história de cada missão, quem a passou e sua lista de objetivos.
- **Ciclo dia/noite (P10):** Afeta o gameplay por zona e por missão — zonas específicas ficam muito mais perigosas no *Breu* (noite), e há missões exclusivamente noturnas (ex.: M6).
- **As 6 zonas da Mata-Mãe + Arena Final (7 registros em `zones`):**
  1. **Clareira do Mestre** (`master_clearing` — Base, todos os caminhos)
  2. **Aldeia da Onça** (`jaguar_village` — Mata fechada/rio, *Animais*)
  3. **Vila dos Espinhos** (`thorn_village` — Selva densa vigiada, *Flora/Espinhos*)
  4. **Pedreira das Águas** (`water_quarry` — Serras/cachoeiras, *Pedra* · Mini-chefe M4 + contos antigos)
  5. **Igapó das Estações** (`season_igapo` — Pântano/alagado, *Estações* · perigo noturno)
  6. **Borda dos Antigos** (`ancients_edge` — Ruínas/cemitério, *Mortos* · emboscada de elite)
  - **Arena Final — Cratera das Luzes** (`lights_crater`, `is_boss_arena = 1` — covil pré-histórico da M8)

> Detalhamento completo em [`GDD_HISTORIA.md`](GDD_HISTORIA.md) e [`GDD_ROTEIRO_MISSOES.md`](GDD_ROTEIRO_MISSOES.md).

### Geografia e percurso (aprovado em 25/11/2026)
O mundo é montado em blocos de **160 m** e mede **640 × 480 m** (norte no alto da tela):

```
       0 m         160 m        320 m        480 m        640 m
 0 m   ┌────────────┬─────────────────────────┬────────────┐
       │ 3 ESPINHOS │       4 PEDREIRA        │  6 BORDA   │
       │ M3         │ M4 (serra, cachoeira,   │  M7        │
       │ ravina     │     gruta do Eco)       │  ruínas    │
 160 m │ oeste      ├────────────┬────────────┤  suspensas │
       │            │ 1 CLAREIRA │  5 IGAPÓ   │            │
       │            │ M1 · base  │  M5 · M6   │            │
 320 m ├────────────┴────────────┤            ├────────────┤
       │   2 ALDEIA DA ONÇA      │            │ 7 CRATERA  │
       │   M2 (rio, ponte)       │            │  M8        │
 480 m └─────────────────────────┴────────────┴────────────┘
```

- **Clareira no centro:** encosta na Onça, nos Espinhos, na Pedreira e no Igapó ("todos os caminhos"). O jogador volta a ela antes da M5, depois da M6 e antes da M7, sempre atravessando uma só fronteira.
- **Percurso:** Clareira (M1) → Onça (M2) → Espinhos (M3) → Pedreira (M4) → Clareira, onde Kauê manda ao Igapó (M5) → fronteira Clareira–Igapó no Breu (M6) → Igapó → Borda (M7) → Cratera (M8). Cada zona nova encosta numa já liberada; o perigo (`enemy_tier`) cresce para leste.
- **Passagens:** uma por fronteira. Cada passagem tem um *Selo de Raiz* que some quando as duas zonas estão liberadas. Fora das passagens, as fronteiras são mata fechada, paredão ou rio. A fronteira **Igapó–Cratera é fechada para sempre** (paredão): a Cratera só é alcançada descendo da Borda dos Antigos.
- **Relevo e água:** serra alta ao norte (Pedreira); as cachoeiras descem para o Igapó, que é baixo e alagado; o rio segue para o sul, passa pela Aldeia da Onça (ponte da M2) e sai a oeste. O igarapé da Clareira é afluente desse rio. A Cratera é uma depressão vitrificada abaixo da Borda.
- **M6:** a *Fogueira do Igapó* fica colada na fronteira com a Clareira — é a "fogueira principal" defendida no Breu, e de lá a volta até Kauê é curta.
- **Água:** água rasa (igapó, beira de rio) é atravessável em velocidade normal (sem lentidão); rio fundo é barreira e só se cruza por ponte ou passagem. Até **0,9 m** de profundidade dá para atravessar; acima disso a água bloqueia como parede (`balance_constants`: `water_wade_max_depth_m`).
- **Espaço reservado:** cada zona guarda uma área fora do caminho principal para missões secundárias e caçadas no Breu (níveis 11–15).
- **Rito das Cinzas (viagem às bases das aldeias, V87):** o **Pergaminho das Cinzas** custa 35 Âmbar na Cabana de Troca, é de uso único e abre os destinos conhecidos do Rito. Viaja apenas para a **Fogueira de Pedra** de uma vila aberta (*Clareira do Mestre* e as 5 vilas elementais; a arena final da *Cratera das Luzes* fica excluída). A tecla dedicada abre a lista se o jogador tiver um pergaminho; ele só é consumido após uma viagem válida.

---

## Bloco 2: Personagens

Decisão:
- **Protagonista (P11/P12):** Personagem **fixo e silencioso** (*O Calado*), mudando cor/pintura corporal conforme a classe escolhida. Perdeu o pai ainda criança; sua mãe (**Yara**) desaparece no início da Colheita, disparando sua jornada. Começa como órfão guiado pelo Mestre e termina como o primeiro *Escolhido* a desvendar a traição e quebrar o ciclo.
- **Quantidade de NPCs nomeados (P13):** **6 a 8 personagens** (1 por área + Mestre + Mascate).
- **Aparição do vilão (P14):** A Entidade não revela sua forma real até o final (deixa rastros macabros e ecos de voz); na **Missão 4** ocorre a primeira projeção física (*O Eco da Voz*) e o **Ancião Itajubá** liga o amuleto aos **contos antigos que ouvia desde criança** sobre sumiços de 50 em 50 anos (plantando a suspeita sem entregar o twist). A confirmação definitiva, o fechamento do destino da mãe (Yara) e a confissão do pacto do Mestre acontecem na **Missão 8**.

### Elenco da v1

| Nome / Papel | Zona | Motivação | Função de Gameplay | Missões | Visual |
|---|---|---|---|---|---|
| **O Calado** *(Protagonista)* | Todas | Encontrar a mãe | Personagem jogável, silencioso (P12) | M1–M8 | Jovem de ~16–17 anos, cabelo preto liso na altura do queixo, tanga de fibra, faixa de entrecasca no peito, bolsa lateral, descalço, Amuleto de Osso-e-Cipó no pescoço; pintura por caminho (D18) |
| **Ancião Kauê** *(Mestre / Vilão)* | Clareira do Mestre | Manter-se vivo servindo à Entidade | Dá missões, ensina base; **Chefe Final Fase 1** | M1–M8 | Manto escuro, cajado de itaúba, cicatriz antiga |
| **Yara** *(Mãe desaparecida)* | Prólogo / Ecos | Gatilho emocional do jovem | Memórias e ecos usados pela Entidade | Prólogo, M4, M8 | Retrato sereno → eco distorcido |
| **Pajé Jaguara** *(Vila Animais)* | Aldeia da Onça | Proteger os caçadores da margem | Dá contexto + **Dádiva de Animais** | M2 | Homem adulto (~40 anos), pintura de onça, lança curta |
| **Mascate Tupiara** *(Mercador)* | Cabanas de Troca | Sobreviver negociando na mata | Vende extratos, equipamentos e *Pergaminho de Benzedura* | M2–M8 | Homem de meia-idade, bornal/cesto grande, lanternas e frascos |
| **Guardiã Araçá** *(Vila Flora)* | Vila dos Espinhos | Salvar coletores e vigiar a mata | Entrega **Cabaça de Fumaça** + **Dádiva de Flora** | M3 | Capa de folhas/cipó, zarabatana |
| **Ancião Itajubá** *(Vila Pedra)* | Pedreira das Águas | Alertar sobre o ciclo de 50 anos | Revela a pista dos 50 anos + **Dádiva de Pedra** | M4 | Cajado de pedra, rosto marcado pela idade |
| **Xamã Iaraçaba** *(Vila Estações)* | Igapó das Estações | Sobreviver às tormentas e ao Breu | Alerta sobre Kauê + equipamento raro + **Dádiva de Estações** | M5, M6 | Manto úmido, colar de âmbar |
| **Guardião Moacir** *(Vila Mortos)* | Borda dos Antigos | Dar descanso aos *Sem-Volta* | Entrega **Dádiva dos Mortos** e guia até a cratera | M7 | Veste de cinza, bastão de osso |

---

## Bloco 3: As 5 classes

Decisão:
- **Ordem de produção (P15):** Fazer **1 classe até ficar perfeita** (recomendado: **Pedra** — dano em área, mais próxima do protótipo), depois produzir as outras 4.
- **Escolha e permanência (P16):** **Fixa por perfil/save** (para jogar com outra classe, inicia-se um novo perfil).
- **Habilidades cruzadas (P2):** Ao ajudar cada uma das 5 vilas elementais, o jogador recebe 1 **Dádiva de Vila** daquele elemento. **Se a vila for do mesmo elemento da classe inicial**, o Pajé concede uma **Habilidade de Maestria exclusiva** + **+1 ponto de habilidade**.
- **Recurso (P17):** Barra única de **Seiva** + **tempo de recarga** (*cooldown*).
- **Movimento (P19, revisado por D32):** Igual para todas as classes (corrida em `Shift`, esquiva/dash em `Ctrl Esq.` e salto em arco direcional estilo *Diablo* em `Espaço`), mantendo o design de fases e bloqueios 2,5D consistentes.
- **Completabilidade (P20):** **Todas as 8 missões** podem ser vencidas com qualquer uma das 5 classes.

### Fichas das 5 Classes (P18)

| Elemento (Chave DB) | Papel | Fantasia | Arma / Atributo | 3 Habilidades-Assinatura | Ponto Forte / Fraqueza |
|---|---|---|---|---|---|
| **Pedra** (`stone`) | **Dano em área** | "Quebro o chão sob vários inimigos de uma vez." | Bordoana de Itaúba / **Força** | 1. *Pisada de Basalto* · 2. *Fenda da Serra* · 3. *Casca de Rocha* | Forte contra grupos e blindados / Mais lenta na recuperação |
| **Estações** (`seasons`) | **Controle** | "Dobro chuva, vento e névoa para ditar o ritmo da luta." | Cajado de Tormenta / **Espírito** | 1. *Atoleiro da Cheia* · 2. *Redemoinho de Vazante* · 3. *Estalo de Tormenta* | Controla multidões e zonas / Dano direto menor em alvo único |
| **Flora / Espinhos** (`flora`) | **Atirador** | "Abato a ameaça antes que chegue perto." | Zarabatana de Tucum / **Destreza** | 1. *Rajada de Espinhos* · 2. *Dardo de Timbó* · 3. *Semente-Estalo* | Alto alcance e precisão / Frágil se cercada corpo a corpo |
| **Mortos** (`dead`) | **Furtivo** | "Desapareço na cinza e finalizo pelas costas." | Lâmina de Obsidiana / **Destreza** | 1. *Véu de Cinza* · 2. *Lâmina do Sussurro* · 3. *Marca do Túmulo* | Crítico devastador e furtividade / Sofre em lutas prolongadas frontais |
| **Animais** (`animals`) | **Ágil** | "Caço em movimento, entrando e saindo sem ser tocado." | Garra de Osso / **Destreza + Vigor** | 1. *Bote da Onça* · 2. *Esquiva de Serpente* · 3. *Rasante de Harpia* | Mobilidade extrema e reposicionamento / Exige timing e controle de Seiva |

---

## Bloco 4: Progressão, itens e economia

Decisão:
- **Nível máximo (P21):** **15** (curva exigente — "upar não é fácil"): a campanha principal (**M1–M8**) fecha em torno do **nível 10**, enquanto os níveis **11–15** ficam para **missões secundárias** (P6) e caçadas no *Breu* (úteis no modo Difícil).
- **Atributos (P22):** **Distribuição manual pelo jogador** a cada nível entre 4 atributos: **Força** (`strength`), **Destreza** (`dexterity`), **Vigor** (`vitality`), **Espírito** (`spirit`).
- **Árvore de habilidades — *Raízes do Caminho* (P23, V61):** Caminho com **bifurcações**: a raiz no Grau 1 (dada no Totem) e **1 de 2 opções a cada Grau par** (2, 4, …, 14) — mistura de ativas, *Habilidades Passivas* e *Modificadores*. Por caminho são 15 nós: as 5 habilidades da classe na raiz e nos Graus 2 e 4, **Modificadores** nos Graus 6 e 10, ativa nova ou passiva nos Graus 8 e 12 e um ápice no Grau 14 (passiva forte com uma desvantagem, que custa 2 pontos). Todo nó pende da raiz, então nenhuma escolha trava a de outro Grau. Pontos de habilidade só nos Graus pares (1 por Grau par), mais o da Maestria.
- **Respec — *Rito da Muda* (P24):** Grátis na base (Clareira do Mestre), com **cooldown de 30 minutos**.
- **Mochila — *Bornal* (P25):** Lista com **20 espaços**; consumíveis empilham até 5 por espaço.
- **Ferramentas (P26):** **3 ferramentas** que servem tanto para exploração quanto para combate:
  1. **Cabaça de Fumaça** (`smoke_gourd`, M3): nuvem de esporos + invisibilidade por 3 s.
  2. **Lanterna de Copaíba** (`copaiba_lantern`, M6): ilumina o Breu e corta a *Bruma-Fria*.
  3. **Amuleto da Rasgadura** (`rift_amulet`, M7): abre o *Selo de Raiz* da Cratera das Luzes.
- **Poções / Extratos (P27/P28):** **2 tipos** — **Extrato de Sangue-de-Dragão** (Vitalidade) e **Caldo de Guaraná** (Seiva), ambos recuperando **aos poucos em 3 segundos** (máx. 5 por pilha). Entre um uso e outro há uma **recarga curta compartilhada de 3 s** (`extract_cooldown_s`, valor provisório — V04, 29/11/2026), para duas curas graduais nunca correrem ao mesmo tempo.
- **Equipamento (P29):** **3 slots** com valores fixos — **Empunhadura** (`weapon`), **Veste** (`outfit`) e **Talismã** (`talisman`), escalando em **Escalões I–V** por *Power Budget* (`Core/Balance/EquipmentBudgetModel`: base 16 / 24 / 34 / 46 / 60 × multiplicador do slot × multiplicador de raridade).
- **Empunhadura do caminho (D30) e equipamento visível (D31):** cada Empunhadura pertence a um caminho, e só ele a equipa e a encontra na Cabana de Troca. As 5 armas iniciais são Escalão I; na Pedreira das Águas (Escalão III), cada caminho ganha sua arma rara (*Malho de Basalto*, *Cajado do Igapó*, *Zarabatana de Paxiúba*, *Adaga de Cinza-Fria*, *Garras de Harpia*). No Escalão V, a *Lança dos Antigos* (corpo a corpo) e o *Cajado-Espinho dos Antigos* (à distância) servem a qualquer caminho. No sprite em camadas do protagonista (ADR 0001), **Veste e Talismã são visíveis** em todas as animações, e a **arma equipada aparece nas costas ou na cintura fora do combate** (ou nas mãos no caso da *Garra de Osso*) e vai para a mão no ataque e no cast, seguindo o estilo da arma.

| Escalão | Graus | Zonas | Missões |
|---|---|---|---|
| **I** | 1–2 | Clareira do Mestre, Aldeia da Onça | M1, M2 |
| **II** | 3–4 | Vila dos Espinhos | M3 |
| **III** | 5–6 | Pedreira das Águas | M4 |
| **IV** | 7–8 | Igapó das Estações | M5, M6 |
| **V** | 9–15 | Borda dos Antigos, Cratera das Luzes | M7, M8 + pós-campanha |
- **Degradação ao morrer + Save Manual (P34 + P41):** A **Fogueira de Pedra** funciona como ponto de **save manual** e também como **ponto de respawn**. Ao morrer, o jogador volta à última fogueira acesa mantendo o progresso da sessão, e o jogo **salva tudo logo depois de renascer**, já com a **perda de durabilidade dos equipamentos** (V30), então fechar o jogo não evita a degradação; o reparo é feito com **Pergaminho de Benzedura** (`repair_scroll`) comprado nas cabanas.
- **Recuperação na base (V87):** permanecendo parado perto de uma Fogueira de Pedra por 5 segundos, Vitalidade e Seiva começam a se recuperar gradualmente; ambas chegam ao máximo em 10 segundos. `campfire_recovery_delay_s`, `campfire_recovery_duration_s` e `campfire_recovery_radius_m` estão em `balance_constants`.
- **Pergaminho de Benzedura (V87):** um uso repara todos os equipamentos quebrados (durabilidade 0), equipados ou guardados no Bornal.
- **Moeda e Lojas (P30):** Moeda **Âmbar** (`amber`); **1 Cabana de Troca por área**, cada uma oferecendo itens adaptados àquela zona + extratos e pergaminhos de reparo.

### Fórmulas de atributos, combate e durabilidade (D11/D12 — proposta v1 aceita em 24/11/2026, calibrar em playtest)

> Os coeficientes ficam na tabela `balance_constants` e nos pesos `classes.power_weight_*` do `game_data.db`. Nenhum número abaixo pode ser escrito direto no código. Os valores iniciais são ponto de partida; o ajuste é feito na Fase 2 jogando.

**Notação:** `FOR`, `DES`, `VIG`, `ESP` = atributo total (base da classe + pontos distribuídos + bônus de equipamento com durabilidade > 0).

| Grandeza | Fórmula | Coeficientes iniciais (`balance_constants`) |
|---|---|---|
| Vitalidade máxima | `base_health + a · VIG + l · (Grau − 1)` | `hp_per_vitality` a = 10 · `hp_per_level` l = 10 |
| Seiva máxima | `base_sap + b · ESP` | `sap_per_spirit` b = 5 |
| Regeneração de Seiva (por segundo) | `r₀ + r₁ · ESP`, pausada por `t_pausa` após gastar Seiva | `sap_regen_base` r₀ = 4,0 · `sap_regen_per_spirit` r₁ = 0,2 · `sap_regen_delay_s` t_pausa = 0,5 s |
| Poder da classe (`POD`) | `w_for·FOR + w_des·DES + w_vig·VIG + w_esp·ESP` | Pesos por classe (abaixo) |
| Dano de saída | `(dano_base + ataque_do_equipamento + f · FOR) · mult_passivas · (1 + POD / k)` | `power_divisor` k = 50 · `attack_power_per_strength` f = 0,5 |
| Chance de crítico | `min(c_max, c₀ + c₁ · DES)` | `crit_base` c₀ = 0,05 · `crit_per_dexterity` c₁ = 0,004 · `crit_max` c_max = 0,40 |
| Multiplicador de crítico | `M` (habilidades podem sobrescrever em `effect_json`) | `crit_multiplier` M = 1,5 |
| Defesa (`DEF`) | `defesa_do_equipamento + d · VIG` | `defense_per_vitality` d = 0,5 |
| Dano recebido | `dano · K / (K + DEF)` (retorno decrescente; nunca chega a 0) | `defense_constant` K = 50 (DEF 50 ⇒ metade do dano) |
| Esquiva | `s` metros em `t` segundos; invulnerável nos primeiros `i` segundos; recarga `c`; **não gasta Seiva** (P17, P19) | `dodge_distance_m` 4,0 · `dodge_duration_s` 0,30 · `dodge_iframes_s` 0,20 · `dodge_cooldown_s` 1,05 |
| Salto em arco (*Diablo*) | `s` metros em arco parabólico de altura `h` por `t` segundos; recarga `c`; respeita barreiras 2,5D; **não gasta Seiva** (D32) | `jump_distance_m` 3,5 · `jump_height_m` 1,65 · `jump_duration_s` 0,48 · `jump_cooldown_s` 1,0 |
| Velocidade de movimento | igual para todas as classes (P19); ataque à distância em movimento desacelera para `ranged_attack_move_speed_mult` (sem corrida) | `player_move_speed_mps` 6,0 m/s · `ranged_attack_move_speed_mult` 0,60 |
| Congelamento no impacto (*hit-stop*) | P45 | `hit_stop_s` 0,05 s |
| Alvo **Marcado** | dano recebido × `m` (Marca do Túmulo, Faro de Caçador, Dardo de Timbó) | `marked_damage_bonus_mult` m = 1,20 |
| Atacante **Enfraquecido** | dano causado × `w` (Dardo de Timbó, por `duration_seconds` da habilidade — V06) | `weakened_damage_mult` w = 0,80 |
| **Lentidão** | vale só a lentidão mais forte (nunca se multiplicam), com piso: `velocidade × max(piso, 1 − lentidão)` (V14); chefes limitam lentidão a `boss_slow_max_ratio` e atordoamento a `boss_stun_duration_mult` | `slow_move_speed_floor` piso = 0,20 · `boss_slow_max_ratio` 0,30 · `boss_stun_duration_mult` 0,35 |
| **Escudo** | absorve o dano antes da Vitalidade, depois da defesa (V14); renova sem acumular e escala com Vigor: `(base + e · VIG) · mult_escudo` | `effect_json.shield_amount` · `shield_per_vitality` e = 2,0 |
| **Extratos** (cura híbrida) | `base + p · Máx` ao longo de 3 s (escala com o Grau) | `consumable_health_percent` 0,20 · `consumable_sap_percent` 0,20 |

**Pesos de poder por classe (`classes.power_weight_*`)** — derivados da coluna "Arma / Atributo" do Bloco 3:

| Classe | Força | Destreza | Vigor | Espírito |
|---|---|---|---|---|
| Pedra (`stone_warden`) | 1,0 | 0 | 0 | 0 |
| Estações (`season_shaman`) | 0 | 0 | 0 | 1,0 |
| Flora (`thorn_hunter`) | 0 | 1,0 | 0 | 0 |
| Mortos (`ash_stalker`) | 0 | 1,0 | 0 | 0 |
| Animais (`beast_runner`) | 0 | 0,5 | 0,5 | 0 |

**Regras complementares:**
- **Inimigos** não têm atributos: usam `enemies.max_health` e `enemies.attack_damage`, multiplicados pelo preset de dificuldade (`enemy_health_mult` ao surgir, `enemy_damage_mult` a cada golpe). O *Casca-Funda* reduz o dano frontal por um multiplicador em `behavior_json` (`frontal_damage_mult`), o que obriga a flanquear.
- **Golpe furtivo (Mortos):** habilidades com `guaranteed_crit_when_undetected` em `effect_json` têm crítico garantido contra alvos que ainda não detectaram o jogador. É a fantasia "finalizo pelas costas".
- **Perda de durabilidade na morte (D12):** cada equipamento carregado (equipado ou no Bornal) perde `⌈death_durability_loss · durabilidade_máxima⌉`, com piso em 0. No Normal (0,25), um item novo quebra após 4 mortes.
- **Equipamento quebrado (D12):** com durabilidade 0, o item continua equipado, mas **não concede nenhum bônus** até ser reparado com o *Pergaminho de Benzedura* (que restaura a durabilidade máxima).

---

## Bloco 5: As 8 missões

Decisão:
- **Ordem e duração (P31/P32):** **8 missões lineares** (M1 → M8) de **5 a 10 minutos** cada.
- **Tipos de objetivo (P33):** Eliminar, coletar, chegar/travessia, furtividade, escolta curta, puzzle, defender ponto e chefes — variando entre missões consecutivas.
- **Recebimento e acompanhamento (P35):** Diálogo com o Mestre/Pajés + **marcador no mapa e bússola**.
- **Morte (P34):** Volta ao último checkpoint/save com degradação de itens (reparável na cabana).

| # | ID (SQLite — EN) | Nome | Zona | Objetivo Principal | Recompensa-Chave |
|---|---|---|---|---|---|
| **M1** | `m1_clearing` | O Chamado da Clareira | Clareira do Mestre | Treino + escolha de classe | Classe + *Amuleto de Osso-e-Cipó* |
| **M2** | `m2_riverbank` | Rastros na Margem | Aldeia da Onça | Coletar pistas + eliminar inimigos | Lojas abrem + Dádiva *Animais* |
| **M3** | `m3_thorns` | O Que Sobrou Entre os Espinhos | Vila dos Espinhos | Furtividade + escolta curta | **Cabaça de Fumaça** + Dádiva *Flora* |
| **M4** | `m4_quarry` | A Voz na Pedreira *(Virada)* | Pedreira das Águas | Travessia + puzzle + **Mini-Chefe 1** | Dádiva *Pedra* + Pista dos 50 anos |
| **M5** | `m5_igapo` | O Peso das Estações | Igapó das Estações | Eliminar focos em grupo | Equipamento raro + Dádiva *Estações* |
| **M6** | `m6_dark_night` | A Noite Sem Nome *(Breu)* | Igapó / Base à noite | Defender ponto contra ondas noturnas | **Lanterna de Copaíba** |
| **M7** | `m7_no_return` | O Caminho dos Sem-Volta | Borda dos Antigos | Travessia no Breu + Emboscada de Elite (Tier 5) | **Amuleto da Rasgadura** + Dádiva *Mortos* |
| **M8** | `m8_dead_lights` | As Luzes Mortas *(Clímax)* | Cratera das Luzes | **Chefe Final (2 Fases)** | Fim do ciclo de 50 anos |

> Roteiro detalhado e diálogos completos em [`GDD_ROTEIRO_MISSOES.md`](GDD_ROTEIRO_MISSOES.md).

---

## Bloco 6: Inimigos e chefes

Decisão:
- **Tipos de inimigo (P37):** **5 arquétipos** (4 diurnos + 1 noturno), escalando em **5 níveis de dificuldade de NPC** conforme as missões avançam (P6):
  1. **Vulto-Tocado** (`touched_shade` — comum corpo a corpo): combate básico.
  2. **Cuspidor de Timbó** (`timbo_spitter` — à distância): pune ficar parado.
  3. **Casca-Funda** (`deep_bark` — blindado frontal): exige flanquear ou usar habilidade.
  4. **Fera-Torta** (`twisted_beast` — veloz): exige esquiva e leitura de bote.
  5. **Eco-Faminto** (`hungry_echo` — noturno/Breu): emboscada em zonas escuras.
- **Chefes (P38):** **2 chefes** — **1 mini-chefe** (*O Eco da Voz* na M4) + **Chefe Final em 2 fases** na M8 (*Ancião Kauê* → *Anhangá-Vazio / As Luzes Mortas*). Na M7, o clímax é uma emboscada da guarda de elite dos *Sem-Volta* (tier 5).
- **Chefes sempre disponíveis (V102):** os três esperam em arenas próprias desde o começo (o dono aceitou que isso revela Kauê antes da M8). Depois de morto, o corpo fica 60 s com contagem e o chefe retorna. A revanche não dá XP nem Âmbar, mas pode deixar itens da floresta no corpo.
- **Respawn (P39):** Inimigos derrotados **voltam quando começa uma nova missão**.
- **Dificuldade (P40):** **Fácil / Normal / Difícil** (presets no SQLite multiplicando vida/dano/agressividade).

---

## Bloco 7: Save, UI e técnico

Decisão:
- **Save (P41, revisado por D38):** **Manual**, em pontos de save pelo mapa (**Fogueiras de Pedra**), com **3 perfis/slots** (1 classe fixa por perfil). Salvar à mão (descansar na fogueira ou a tecla **F5**, *Salvar na Fogueira*) **só funciona perto de uma Fogueira de Pedra** (V01, 29/11/2026); longe dela, F5 avisa que é preciso se aproximar. Além disso, o progresso é **salvo automaticamente a cada minuto de jogo e ao fechar o jogo** (D38, D39), onde o jogador está, e ele volta a esse ponto ao continuar. Ao morrer, continua voltando à última fogueira, e o jogo salva logo depois de renascer (V30).
- **Banco de dados (P42):** **SQLite** (dividido em `game_data.db` para conteúdo editável e `save_profiles.db` — **um único arquivo** com os 3 perfis, decisão D4 — para progresso do jogador). **Todo código, tabelas, colunas e enums em inglês** (`docs/database_schema.sql`).
- **Mundo (D13):** **mundo contínuo** — as 7 zonas formam uma única floresta sem telas de carga entre elas; os *Selos de Raiz* são barreiras físicas que somem quando a zona é desbloqueada. Cada zona é montada como um mapa no **Tiled** e encaixada num arquivo de mundo (D3).
- **Personagens, criaturas e itens (D2):** estilo **HD-2D** — protagonista, NPCs, inimigos, chefes, fauna e itens/coletáveis no mundo usam **spritesheets 2D (`.png` + `.json`)** em billboards integrados ao cenário; apenas objetos de cenário selecionados (árvores, rochas e estruturas) são modelos 3D (`.obj`). A pintura corporal do protagonista por classe varia por paleta/spritesheet.
- **Câmera (D15):** **fixa**, como em *Diablo* / *Hades*. Fica inclinada ~50° acima do chão (40° abaixo do horizonte), sempre na mesma direção (norte do mapa no alto da tela) e só acompanha o jogador. Não gira e não muda de inclinação. A roda do mouse **só aproxima** a câmera, de 23 m até 10,5 m de distância (`camera.json`: `distance_m` → `min_distance_m`), e nunca afasta além da distância calibrada (zoom aprovado em 29/11/2026, V15). Os sprites dos personagens são levemente tombados na direção da câmera para não parecerem "folhas" vistos de cima. A arte é desenhada num único ângulo (vista 3/4 de cima, 8 direções com espelhamento = 5 direções desenhadas).
- **Mapa da Mata-Mãe (V19, 29/11/2026):** o mapa do mundo é **desenhado pelo jogo a partir dos mapas do Tiled** (relevo, curvas de nível, água e regiões), sem pintura à mão, então acompanha qualquer mudança no mundo. As regiões ainda seladas aparecem dessaturadas e hachuradas, e cada fronteira é desenhada uma única vez com o mesmo traço, para as bordas ficarem homogêneas.
- **Arquitetura técnica:** ver [`ESPECIFICACAO_TECNICA.md`](ESPECIFICACAO_TECNICA.md).
- **Ordem de produção das 6 telas novas (P43):**
  1. Escolha de classe (*Escolha do Caminho*)
  2. Mochila (*Bornal*)
  3. Árvore de habilidades (*Raízes do Caminho*)
  4. Quadro de Incumbências
  5. Loja (*Cabana de Troca*)
  6. Caixa de diálogo (*Fala / Retrato*)
- **Idioma na v1:** Interface e diálogos em **português brasileiro** (estrutura preparada com chaves de texto para eventual tradução futura).
- **Performance (P44):** **60 FPS** no computador mais fraco da equipe.
- **Game Feel (P45):** Som em cada golpe + tremor de câmera + *hit-stop* (0,05 s) + partículas (poeira, faíscas, folhas).
- **Testes (P46):** Conduzidos pela própria equipe (2 desenvolvedores).

---

## Bloco 8: Metas concretas e critério de "pronto"

| Parâmetro | Meta v1 |
|---|---|
| Dinâmica principal | Ação em tempo real top-down (*Diablo*/*Hades*) |
| Ambientação | Floresta amazônica sombria (folclore amazônico + terror cósmico) |
| Duração da campanha | 1 a 2 h |
| Duração média por missão | 5 a 10 min |
| Nível máximo | 15 (campanha fecha ~10–12; evolução exigente) |
| Nós por árvore de habilidade | 15 por caminho (raiz + 2 opções em cada Grau par, 2–14; V61) |
| Pontos de habilidade ao fim da campanha | 5 até o Grau 10 (6 com a Maestria); no Grau 14, 7 + 1 da Maestria = 8 pontos para as 7 escolhas, porque o ápice do Grau 14 custa 2 (jogador escolhe 1 ramo por Grau par; V61) |
| Tipos de extrato (poção) | 2 (Vitalidade e Seiva, cura em 3 s, pilha máx. 5) |
| Ferramentas | 3 (*Cabaça de Fumaça*, *Lanterna de Copaíba*, *Amuleto da Rasgadura*) |
| Itens de equipamento no total | 9+ (3 opções × 3 slots: Empunhadura, Veste, Talismã) |
| Tipos de inimigo | 5 (4 comuns + 1 noturno) |
| Chefes | 2 (Mini-chefe na M4 + Chefe final em 2 fases na M8) |
| NPCs com nome | 8 (Mestre, Mãe/Ecos, 5 Pajés/Guardiões, Mascate) |
| Slots de mochila (*Bornal*) | 20 |
| Níveis de dificuldade | 3 presets (Fácil / Normal / Difícil) + 5 tiers de inimigos |
| Meta de FPS | 60 FPS no PC mais fraco da equipe |

**Critério de pronto da v1:** as 8 missões jogáveis do início ao fim com as 5 classes, câmera top-down fluida, banco SQLite funcionando (dados + save manual em Fogueiras de Pedra), degradação/reparo de itens e nenhum bloqueio de progresso.

---

## Roadmap por Fatia Vertical (P47)

| Etapa | Entrega | Ao final dá para... |
|---|---|---|
| **0 — Base** | Câmera top-down + mira no chão + integração SQLite (`game_data.db` / `save_profiles.db`) + terreno/flora base amazônica | Andar, mirar e lutar na visão de cima no cenário amazônico |
| **1 — Fatia Vertical** | 1ª classe perfeita (**Pedra**) + M1 (Clareira) + Fogueira de Pedra (save manual) + Tela de Escolha de Classe + 1º inimigo (*Vulto-Tocado*) | Jogar o início completo e salvar o progresso |
| **2 — Economia & Itens** | Bornal (20 slots) + Extratos + Degradação/Pergaminhos + Cabana de Troca + Quadro de Incumbências + M2 (Aldeia da Onça) | Coletar Âmbar, comprar, reparar itens e concluir M2 |
| **3 — Árvore & Meio da Campanha** | Raízes do Caminho + Atributos manuais + Rito da Muda (30 min) + Diálogos com retrato + M3–M5 + *Cabaça de Fumaça* + Mini-chefe M4 | Jogar metade da campanha com build real e a virada narrativa |
| **4 — Outras 4 Classes** | Produzir *Estações*, *Flora*, *Mortos* e *Animais* + Dádivas de Vila | Jogar com as 5 classes completas |
| **5 — Reta Final & Chefes** | M6 (Breu + *Lanterna de Copaíba*) + M7 (*Amuleto da Rasgadura* + Emboscada de Elite) + M8 (Chefe final 2 fases + Epílogo) | **v1 completa do início ao fim** |
| **6 — Polimento** | Game feel (hit-stop, tremor, partículas), balanceamento Fácil/Normal/Difícil, missões secundárias opcionais e correção de bugs | Entregar a v1 jogável |

---

## Estacionamento (ideias explicitamente fora da v1 → v2)

- Crafting (fabricação de itens com ingredientes coletados).
- Modo multiplayer / cooperativo.
- Montarias ou barcos/veículos navegáveis.
- Escolhas de diálogo que alteram o final da história.
- Dublagem completa de falas (na v1: apenas onomatopeias curtas).
- Continuação da faísca deixada no epílogo da Cratera das Luzes.
