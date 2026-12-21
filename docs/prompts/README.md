# Prompts de Geração de Arte — Spritesheets, Ícones, Retratos e HUD

> **Ferramenta-alvo:** **Codex CLI** com GPT-image — técnica padrão do projeto, com comando, cadeia de referências, aprovação humana, recuperação de falhas e empacotamento em `ESPECIFICACAO_TECNICA.md` **§9.5**. O fluxo manual no ChatGPT (§2 abaixo) continua válido como alternativa.
> **Estilo:** pixel art detalhada para billboards num cenário 3D iluminado (D2), câmera fixa a 40° abaixo do horizonte (D15).
> **Escopo:** só arte específica do jogo, difícil de achar pronta. **Fora:** árvores, rochas, estruturas 3D, texturas de terreno/água e áudio.
> **Fontes de verdade:** `GDD_ASSETS.json` (IDs e caminhos), `GDD_DICIONARIO.md` (nomes), `GDD_ROTEIRO_MISSOES.md` e `GDD_HISTORIA.md` (lore), `ESPECIFICACAO_TECNICA.md` §8.22–8.23 (contrato técnico).

O texto dos prompts está em **inglês**, porque o modelo responde melhor. As explicações estão em PT-BR. Os nomes próprios do jogo (Kauê, Jaguara, Bruma-Fria...) aparecem nos prompts só como rótulo; a aparência sempre é descrita em palavras.

---

## 1. Arquivos

| Arquivo | Conteúdo | IDs do catálogo |
|---|---|---|
| [`00_style_guide.md`](00_style_guide.md) | **Bloco de estilo** (colar no início de toda conversa), convenção de direções, escala em pixels e modelos de prompt | — |
| [`01_protagonist.md`](01_protagonist.md) | O Calado: base + 5 caminhos | `char_protagonist_base` |
| [`02_npcs.md`](02_npcs.md) | Ancião Kauê (forma normal), 5 Guardiões, Mascate Tupiara | `char_master_kaue`, `char_village_npcs` |
| [`03_enemies.md`](03_enemies.md) | 5 arquétipos + variante de elite dos Sem-Volta | `mob_*` |
| [`04_bosses.md`](04_bosses.md) | O Eco da Voz, Kauê (chefe), Anhangá-Vazio | `boss_*` |
| [`05_fauna.md`](05_fauna.md) | Onça, Harpia, Urubu-rei, Coruja | `fauna_amazon_ambient` |
| [`06_world_items_and_clues.md`](06_world_items_and_clues.md) | Plantas coletáveis e Rastros de Medo | `nat_collectible_herbs`, `str_fear_clue_props` |
| [`07_vfx.md`](07_vfx.md) | Efeitos das 15 habilidades-assinatura, ferramentas, Bruma-Fria, Luzes Mortas, vaga-lumes | `vfx_*` |
| [`08_icons.md`](08_icons.md) | Consumíveis, ferramentas, equipamentos, itens de missão, emblemas, habilidades | `ico_*` |
| [`09_portraits.md`](09_portraits.md) | Retratos de diálogo | `ui_dialogue_portraits` |
| [`10_hud.md`](10_hud.md) | Molduras 9-slice, barras, bússola, slots | `ui_hud_frames` |
| [`11_title_screen.md`](11_title_screen.md) | Fundo animado da tela inicial: arte-chave + 5 camadas de parallax | `ui_title_backdrop` |
| [`12_prologue.md`](12_prologue.md) | Ilustrações animadas das 3 telas do Prólogo | `ui_prologue_scenes` |

---

## 2. Fluxo de trabalho no ChatGPT (alternativa manual — o padrão é o Codex, `ESPECIFICACAO_TECNICA.md` §9.5)

1. **Uma conversa por personagem** (ou por conjunto de ícones). O contexto da conversa é o que mantém a consistência.
2. **Mensagem 1:** cole o **bloco de estilo** (`00_style_guide.md` §1) e, logo abaixo, o **prompt de folha de referência** do personagem.
3. Itere até aprovar a referência (use "editar seleção" para corrigir detalhes). **Salve a imagem aprovada** como `reference.png` na pasta de trabalho do asset.
4. **Mensagens seguintes:** um prompt de **faixa de animação** por vez (uma animação × uma direção por imagem). Se o personagem "derivar" (mudar cor, roupa ou proporção), **anexe de novo o `reference.png`** e repita o prompt.
5. Exporte cada imagem em PNG e siga o pós-processamento (§3).

**Regras práticas:**
- Peça **uma faixa por imagem**. Pedir a folha inteira numa imagem só gera quadros inconsistentes e fora de grade.
- O GPT-image **não garante** a contagem exata de quadros nem um loop perfeito. Se vier 5 quadros em vez de 6, regere ou complete um quadro intermediário no editor de pixel art.
- Para quadros-chave difíceis (impacto do golpe), gere primeiro a **pose-chave isolada** e depois peça a faixa "passando por esta pose no quadro 3".
- Se o fundo transparente falhar, peça **fundo magenta chapado `#FF00FF`** e remova por chroma key.

---

## 3. Pós-processamento obrigatório (antes do Portão 3)

A saída do GPT-image *parece* pixel art, mas não tem grade de pixels real. Todo sprite passa por:

1. **Remover o fundo** (transparência ou chroma key `#FF00FF`), sem deixar halo.
2. **Recortar** cada quadro da faixa.
3. **Reduzir com vizinho mais próximo** (*nearest neighbor*) até a altura-alvo da tabela de escala (`00_style_guide.md` §3).
4. **Quantizar a paleta** (~32 cores por personagem; usar a mesma paleta em todos os quadros do mesmo personagem).
5. **Limpar no editor** (Aseprite/LibreSprite): contorno de 1 px, pixels soltos, olhos/mãos consistentes entre quadros.
6. **Alinhar o pivô:** pés no centro da base da célula (`anchor = (0.5, 1.0)`), na **mesma linha de base** em todos os quadros.
7. **Empacotar** (D19): salvar a saída crua em `content-src/art/<grupo>/raw/` e rodar o empacotador do grupo — `pack_npc_sheets.py`, `pack_prop_sheets.py`, `pack_portraits.py` ou `pack_ui_art.py`. Eles removem o fundo, recortam por componentes conexos, calibram a escala a 64 px/m e escrevem o `.json` (`cell_width`, `cell_height`, `world_height_m`, `directions`, **`view_pitch_deg`**, `animations`, `events`) no caminho do catálogo. Os passos 1–6 acima ficam automáticos; o retoque manual (4–5) continua opcional.
8. Registrar a origem no `GDD_ASSETS.json` (`license_or_source`: `"generated: GPT-image, prompt docs/prompts/<arquivo>.md#<id>"`) e conferir os termos de uso da ferramenta.

---

## 4. Prioridade de produção (do catálogo)

| Estágio | O que gerar primeiro |
|---|---|
| `stage_0_foundation` | Protagonista: referência + linhas compartilhadas + 1 caminho completo |
| `stage_1_vertical_slice` | Kauê (forma normal), Vulto-Tocado, Rastros de Medo, VFX de impacto + VFX de 1 caminho, emblemas dos 5 elementos, ícones de habilidade de 1 caminho, retratos (Kauê calmo), HUD |
| `stage_2_economy_items` | Guardiões + Mascate, Cuspidor de Timbó, plantas coletáveis, ícones de consumíveis/ferramentas/equipamentos/missão |
| `stage_3_zones_classes` | Casca-Funda, Fera-Torta, Eco-Faminto, O Eco da Voz, fauna, VFX de ferramentas/Bruma-Fria, 4 caminhos restantes |
| `stage_4_finale_bosses` | Kauê (chefe), Anhangá-Vazio, retrato revelado de Kauê, eco distorcido de Yara |

---

## 5. Cuidados de lore e conteúdo

- **Plot twist do Mestre:** a forma normal de Kauê (sprite e retrato calmo) **não pode** parecer vilão: nada de olhos brilhando, sorriso cruel ou paleta sinistra. A cicatriz na têmpora existe, mas fica discreta sob o capuz. Só `boss_master_kaue_phase1` e o retrato `portrait_kaue_revealed` mostram o lado sombrio. **Não publique** essas imagens fora da equipe antes do lançamento.
- **A Entidade não aparece antes da M8:** O Eco da Voz é bruma e ilusão, **sem** o núcleo de luzes.
- **Palavras proibidas (`GDD_DICIONARIO.md` §1):** não use nos prompts nem nos nomes de arquivo termos de outras obras (ex.: o nome em inglês das "luzes mortas" de uma obra de terror conhecida). Descreva sempre como *"pale-orange incomprehensible lights"*.
- **Representação cultural:** os personagens são **fictícios**, inspirados na Amazônia com respeito: sem caricatura, sem "fantasia tribal" genérica e sem copiar adornos sagrados de um povo real específico. Isso já está no bloco de estilo.
- **Sem texto nas imagens:** nomes e números são desenhados pela UI do jogo, a partir de `pt-BR.json` e do banco.

---

## 6. Decisões visuais aprovadas (D18 — 25/11/2026)

As lacunas abaixo foram **aprovadas por um humano em 25/11/2026** (decisão D18 na `ESPECIFICACAO_TECNICA.md` §18.1) e propagadas para `GDD_ASSETS.json` v1.5, `GDD_DICIONARIO.md`, `GDD_ESQUELETO.md` e `GDD_ROTEIRO_MISSOES.md`. Mudanças futuras nesses pontos precisam de nova confirmação humana (regra 1.3 do `AGENTS.md`).

| # | Lacuna | Onde aparece | Decisão aprovada |
|---|---|---|---|
| L1 | Aparência base do protagonista (idade, cabelo, roupa) não está definida | `01_protagonist.md` | Jovem de ~16–17 anos, cabelo preto liso na altura do queixo, tanga/bermuda de fibra, faixa de tecido de entrecasca no tronco, pés descalços, bolsa lateral |
| L2 | O catálogo fala em "3 opções por slot", mas as fichas das classes já definem **5 armas iniciais** (Bordoana de Itaúba, Cajado de Tormenta, Zarabatana de Tucum, Lâmina de Obsidiana, Garra de Osso). O *Cajado de Tormenta* não está no `GDD_DICIONARIO.md` §7 | `01`, `08` | Gerar as 5 armas iniciais + os itens de exemplo do dicionário; atualizar o catálogo e o dicionário depois da aprovação |
| L3 | Padrão de pintura corporal por caminho (urucum/jenipapo) não definido | `01`, `08` | Pedra = blocos largos; Estações = linhas onduladas de chuva; Flora = nervuras de folha; Mortos = cinza clara sobre preto; Animais = rosetas de onça |
| L4 | Linhas do protagonista: para não multiplicar a folha inteira por 5, as linhas de locomoção são **compartilhadas sem arma na mão** e só `attack`/`cast` são por caminho | `01` | Arma presa nas costas/cintura nas linhas compartilhadas |
| L5 | Formas da Etapa 2A do Anhangá ("pesadelos da floresta") não estão definidas | `04_bosses.md` | Massa metamórfica de bruma + 3 formas a definir (o arquivo traz opções) |
| L6 | Visual da **Guarda dos Sem-Volta** (elite tier 5) não definido | `03_enemies.md` | Recolor dos 5 arquétipos: tons de cinza-osso e brilho alaranjado pálido nos olhos |
| L7 | Pistas citadas no roteiro que **faltavam no catálogo** (incluídas na v1.5, `str_fear_clue_props`, `prop_seal_stones`, `prop_training_post`): cântaro quebrado (prólogo), armas fincadas na lama (M5), corpo antigo coberto de raízes (M3), pedras-selo (M4), troncos de treino (M1) | `06_world_items_and_clues.md` | Prompts incluídos como "fora do catálogo — confirmar antes de gerar" |
| L8 | "Lenço/colar de Yara": o roteiro M8 hesita entre os dois; o catálogo diz "colar" | `06`, `08` | Colar |
| L9 | Ícones da árvore de habilidades além das 15 assinaturas (nós, Dádivas, Maestrias) ainda não têm nomes | `08_icons.md` | Modelo de prompt genérico, preenchido quando os nós existirem no banco |
| L10 | Escala em pixels (64 px por metro → protagonista ≈ 112 px) | `00_style_guide.md` | Proposta, calibrar no spike S1 junto com λ e `fov` |
| L11 | Sexo e idade do **Pajé Jaguara** e do **Mascate Tupiara** não estão definidos; os IDs de 4 Guardiões e os nomes de arquivo por espécie da fauna também não estão no banco/catálogo | `02_npcs.md`, `05_fauna.md` | Homem adulto nos dois casos; IDs `guardian_araca`, `elder_itajuba`, `shaman_iaracaba`, `guardian_moacir`; arquivos `fauna_<species>_sheet` |
