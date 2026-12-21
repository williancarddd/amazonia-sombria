# Contrato de Narrativa — Amazônia Sombria v1

> **Para quê:** é a fonte única que o **agente juiz** (`.claude/agents/story-judge.md`) e os testes `tests/AmazoniaSombria.Content.Tests/NarrativeContinuityTests.cs` usam para achar furos de enredo. Não substitui o GDD: resume os **fatos canônicos** e o **calendário de revelações** que `GDD_HISTORIA.md`, `GDD_ROTEIRO_MISSOES.md` e `GDD_DICIONARIO.md` já fixam, mais as decisões V113–V115.
> **Precedência:** `GDD_HISTORIA` > `GDD_ROTEIRO_MISSOES` > `GDD_DICIONARIO` (vocabulário) > este contrato. Se este contrato divergir de um GDD, o GDD vence e o contrato é corrigido.
> **Quem altera:** só um humano aprova mudança de fato canônico (`AGENTS.md` §1.3). Agentes propõem; não decidem.

---

## 1. Fatos canônicos (não mudam sem aprovação humana)

| # | Fato | Fonte |
|---|---|---|
| F1 | A Entidade (**O Faminto** / **Anhangá-Vazio** / **As Luzes Mortas**) veio do **Além-Céu** na **Rasgadura**, que abriu a **Cratera das Luzes**. Desperta a cada **50 anos** (**A Colheita**) e hiberna no **Sono Fundo**. | HISTORIA §1 |
| F2 | Ela se metamorfoseia no **maior medo** da vítima e se alimenta de medo, sobretudo de jovens. O jogador **não vê a forma real até a M8**. | HISTORIA §1 |
| F3 | **Ancião Kauê** (O Velho da Clareira) é um homem comum que, séculos atrás, ofereceu-se como servo para não morrer. Alimenta a Entidade a cada ciclo e por isso o tempo não o alcança. É o homem dos **contos antigos**: manto escuro e **cicatriz funda na têmpora**. | HISTORIA §1, ROTEIRO M4/M6/M8 |
| F4 | Os **Escolhidos** (jovens de afinidade elemental) são a única ameaça à Entidade. Kauê os acha cedo, marca com o **Amuleto de Osso-e-Cipó** e os entrega antes que fiquem fortes. Os que não voltaram são os **Sem-Volta**. | HISTORIA §1 |
| F5 | O protagonista (**O Calado**) **nunca fala** (P12). Perdeu o pai criança; a mãe, **Yara**, some na noite em que a mata cala. Três dias depois Kauê o encontra na trilha. | HISTORIA §1, ROTEIRO Prólogo |
| F6 | Kauê **deixou Yara ser levada** para empurrar o órfão até a Clareira (confessado na M8, V113). | HISTORIA §1, V113 |
| F7 | **Destino de Yara em aberto na v1** (V113): nenhum texto diz se está viva ou morta. Fica para a v2. | V113 |
| F8 | A luta final tem **2 fases**: Kauê (Fase 1) é **descartado** pela Entidade ao cair; depois **Anhangá-Vazio** (2A: três formas do medo — onça de raízes e sombra, mãe sem rosto, homem de manto; 2B: o núcleo das Luzes Mortas). | ROTEIRO M8, V56 |
| F9 | O jogo termina no **Nascer de Kuaracy** com o amuleto quebrado na rocha, o colar de Yara guardado e uma **faísca** que pisca e se apaga (gancho da v2). | ROTEIRO Epílogo, V115 |

## 2. Calendário de revelações (o que o jogador pode saber e quando)

| Missão | Revela / planta | Nunca pode dizer ainda |
|---|---|---|
| Prólogo | Pai morto; Yara sumiu na noite do silêncio; Kauê acolhe. | Quem é Kauê de verdade. |
| M1 | O Faminto existe, ciclo de 50 anos; Kauê entrega o amuleto "sinal de quem aprende comigo". | Que o amuleto marca vítimas. |
| M2 | **Semente:** "sempre aparece alguém da Clareira mandando jovens mata adentro" (Jaguara). Rastro #1. | Nome ou rosto do "alguém". |
| M3 | **Rastro #2:** corpo antigo com o mesmo amuleto. Araçá: "quantos jovens a Clareira já mandou?" | Que o amuleto é de Kauê. |
| M4 | Eco da Voz (voz de Yara, mini-chefe). **Itajubá planta o conto:** velho de manto escuro, **cicatriz na têmpora**, amuleto, jovens que nunca voltam. Pode ser "tradição de mestre a mestre". | Que o velho dos contos é Kauê. |
| M5 | **Rastro #3.** Iaraçaba: "não sei que jogo seu mestre está jogando". | Prova de que Kauê é o velho. |
| M6 | Kauê some no ataque, volta ileso, dá desculpa fria; a **cicatriz** é vista. O diário liga à história de Itajubá. | Pacto, Entidade como senhor de Kauê. |
| M7 | **Rastro #4** (Árvore-Oca). Moacir: o homem de manto passou por aqui; os mortos são os jovens dos contos (Sem-Volta). | A confissão. |
| M8 | **Tudo:** colar, confissão, oferenda, queda de Kauê, formas do medo, núcleo, epílogo. | — |

## 3. Regras verificáveis (NC)

Cada regra marcada **[teste]** é verificada por `NarrativeContinuityTests`. As demais são julgadas pelo agente `story-judge`.

| ID | Regra |
|---|---|
| **NC-1** [teste] | O pacto de Kauê (palavras *meu senhor*, *ofereci*, *servi-lo*, *pacto*) só aparece nos textos da **última missão principal** e do epílogo; em nenhum outro texto do jogador. |
| **NC-2** [teste] | O retrato `revealed` (Kauê sem máscara) só é usado na última missão. |
| **NC-3** [teste] | **Destino de Yara em aberto** (V113): nenhuma frase sobre Yara, a mãe ou o colar diz *morreu/viva/morta/devorada…*. Yara **não fala antes do Eco da Voz (M4)** nem em conversas regionais. |
| **NC-4** [teste] | A **cicatriz** aparece pela primeira vez na M4 (Itajubá) e é confirmada na M6 (narração + diário). Nunca antes da M4. |
| **NC-5** [teste] | Existem exatamente **4 Rastros de Medo** (M2, M3, M5, M7), numerados *Rastro #1..#4* no diário, na ordem das missões. |
| **NC-6** [teste] | Nenhum nome provisório que o dicionário listou e o jogo não escolheu (*Juraci, Iracema, Tainã, Cauã, Iago*) aparece em texto do jogador. |
| **NC-7** [teste] | O Calado nunca fala: sem NPC "protagonista"; linha sem orador é narração ou pista, nunca citação. |
| **NC-8** [teste] | M1–M6 têm diálogo de fechamento (`mission_end`). |
| **NC-9** [teste] | Este contrato e o agente `story-judge` existem. |
| **NC-10** | **Conhecimento coerente:** nenhum NPC sabe, diz ou insinua mais do que o calendário (§2) permite na missão em que fala. |
| **NC-11** | **Fala de personagem:** tom e onomatopeia da tabela do elenco (`GDD_ROTEIRO_MISSOES`); só Kauê é paternal-calmo até a M8. |
| **NC-12** | **Léxico:** termos do `GDD_DICIONARIO` (Âmbar, Vitalidade, Seiva, Breu, Bruma-Fria, Fogueira de Pedra…). Nomes de fogueiras são topônimos (*Fogueira da Margem*), não o termo de salvar. |
| **NC-13** | **Cronologia e geografia:** período do dia, zona e inimigos de cada missão batem com a tabela-resumo do roteiro (M5 usa 4 Feras-Tortas, V114). |
| **NC-14** | **Texto novo exige fonte:** toda fala, legenda ou nota nova cita o trecho do roteiro/história em que se apoia, ou vem marcada para aprovação humana. **Exceção aprovada (V115):** frases de orientação (quem procurar, para onde ir) e linhas de narração que só descrevem indicações de cena do roteiro (capuz e cicatriz na M6, colar no altar e queda de Kauê na M8) são permitidas, desde que não antecipem revelação. |
| **NC-15** | **Objetivos e resumos não vazam:** o Quadro lista os objetivos de uma missão **disponível** antes de o jogador chegar nela; por isso textos de objetivo e resumo da missão seguinte seguem o calendário (§2). Ex.: os objetivos da M8 não nomeiam Kauê como inimigo. |

## 4. Decisões deste contrato

| ID | Decisão |
|---|---|
| **V113** | O destino de Yara fica **em aberto** na v1. Kauê admite na confissão que **deixou Yara ser levada** (`dlg_m8_confession`, linha 3; as linhas 1 e 7 são narração) sem dizer se vive. |
| **V114** | M5 mantém **4 Feras-Tortas** nos focos de Fungo-Bruma (já testado em playtest); o roteiro foi alinhado ao jogo. |
| **V115** | O epílogo é uma cena de legendas (2 cartões + o cartão da faísca, sem texto) sobre 3 ilustrações geradas no padrão do Prólogo (`ui_epilogue_scenes`; a faísca é desenhada por código), mostrada ao concluir a última missão principal; e o agente `story-judge` + `NarrativeContinuityTests` formam o juiz de narrativa. |

## 4.1 Pontos em aberto e resolvidos (decisão do dono)

| ID | Ponto | Situação |
|---|---|---|
| **O-1** | Depois do epílogo, as arenas de `master_kaue` e `void_anhanga` voltam para revanche (V102) e contradizem a queda de Kauê e o apagar das Luzes Mortas. | **Resolvido (20/12/2026):** as arenas livres de `master_kaue` e `void_anhanga` ficam suprimidas permanentemente (eles só surgem na M8); evita também que Kauê renasça durante a transição para o epílogo. |
| **O-2** | Kauê dizia que traz os jovens à cratera "antes que fiquem fortes", mas as pistas mostram jovens mortos nas zonas depois de ficarem fortes. | **Resolvido (20/12/2026):** "…e os mando mata adentro, longe, antes que fiquem fortes demais." |
| **O-3** | `giver_npc_id` da M8 era `guardian_moacir`; a confissão é de Kauê. | **Resolvido (20/12/2026):** `master_kaue`. |
| **O-4** | O colar de Yara só existia como texto. | **Resolvido (20/12/2026):** decal `yara_necklace` ao pé do altar (`m8_yara_necklace` em `lights_crater.tmj`), sem interação. O Prólogo já planta o colar (cordão de sementes com pingente de madeira, na tela 1). |
| **O-5** | O Esc pulava também a faísca, o gancho da v2 (F9). | **Resolvido (20/12/2026):** a faísca do cartão 3 sempre toca, mesmo ao pular. |

---

## 5. Como o juiz trabalha

1. **Quando rodar:** a cada mudança em `docs/GDD_*.md`, `docs/NARRATIVA_CONTRATO.md`, `data/seed/011_npcs.sql`, `012_enemies.sql`, `013_missions_and_dialogues.sql`, `Content/Localization/pt-BR.json` ou em cena narrativa (`Scenes/Prologue`, `Scenes/Epilogue`, diálogos de chefe), e antes de fechar a Fase 4.
2. **Entrada:** o contrato, os três GDDs e os textos reais do jogo (seed + `pt-BR.json`), nunca um resumo.
3. **Saída:** veredito **APROVADO / APROVADO COM RESSALVAS / REPROVADO** e uma lista de furos (regra NC, local exato, trecho citado, severidade, correção sugerida). Furo que exige decisão de enredo vai para o humano com *o quê / por quê / opções recomendadas*.
4. **Limites:** o juiz **não edita** textos nem decide enredo. Corrige-se por pedido humano ou por tarefa explícita.
5. **Camada mecânica:** `dotnet test --filter NarrativeContinuityTests` roda a cada build/CI e barra regressões das regras marcadas [teste].
