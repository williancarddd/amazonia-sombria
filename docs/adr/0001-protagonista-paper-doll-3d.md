# ADR 0001 — Protagonista em *paper doll* pré-renderizado a partir de 3D

- **Status:** aceito por decisão humana em 26/11/2026.
- **Escopo:** só o protagonista (O Calado). NPCs, inimigos, chefes e fauna continuam com a arte de D18.
- **Revisa:** D18, que deixa de valer para o protagonista. A regra "Veste e Talismã não aparecem no sprite" de D30 também cai. A amarração de cada Empunhadura a um caminho (R-5, R-9) **não muda**: ela é regra de jogo, e só a justificativa visual dela deixa de existir. Qualquer mudança nessa regra exige uma nova decisão humana.
- **Registro:** este arquivo é o contrato. A §8.22 e a §18.1 da especificação técnica apontam para ele.

## 1. Contexto

- **Problema:** as folhas pintadas por prompt (D18) trazem a arma desenhada dentro do quadro, uma folha de ataque/cast por caminho e a Veste e o Talismã invisíveis. O gerador também não mantém a proporção entre arquivos, o que exige calibração por largura de cabeça. Cada animação nova custa arte × arma × 5 direções.
- **Spike de 26/11/2026:** um corpo 3D com esqueleto, vestido por script no Blender e renderizado na câmera do jogo, mostrou que:
  - camadas renderizadas separadas e empilhadas batem com o render único, com no máximo 3 px de borda diferentes em 16 384;
  - proporção e cores ficam iguais em todos os quadros;
  - cada quadro custa cerca de 0,5 s de render.

## 2. Decisão

O protagonista passa a ser produzido como *paper doll*:

1. Um corpo 3D com esqueleto recebe o visual base (L1), a pintura do caminho e cada equipamento como objetos separados.
2. Um script do Blender renderiza cada **camada** em todas as animações e direções, com a câmera fixa do jogo.
3. Um empacotador gera uma folha por camada.
4. O jogo empilha, na mesma pose, as camadas do que está equipado.

### 2.1 Fontes e ferramentas (todas CC0, Quaternius)

| Item | Onde | Observação |
|---|---|---|
| Blender 4.5.17 LTS | `~/Applications/blender-4.5.17-linux-x64/blender` | Instalação local, fora do repositório. Roda sem interface (`-b`) com EEVEE na GPU |
| Universal Animation Library 1, Standard | `content-src/art/incoming/quaternius_ual1/UAL1_Standard.glb` | Esqueleto de 65 ossos e 43 ações |
| Universal Base Characters, Standard | `content-src/art/incoming/quaternius_ubc/` | Corpo `Superhero_Male_FullBody`, afinado e rejuvenescido por script. Mesmo esqueleto e mesmos eixos da UAL, então as ações valem direto |
| Render | `tools/render_protagonist_3d.py` | Roda **dentro** do Blender e gera os quadros brutos por camada mais `manifest.json` |
| Empacotador | `tools/pack_protagonist_layers.py` | Python + Pillow. Gera as folhas e os JSON do jogo |

O corpo Teen da versão paga (Source) é uma troca futura opcional. Os scripts derivam todas as posições dos ossos, então a troca é só de arquivo.

## 3. Clipes (contrato)

A câmera é ortográfica, com inclinação de **35°** (dentro de ±5° de φ, §8.22). São 8 direções, com 5 desenhadas (`s`, `se`, `e`, `ne`, `n`) e o oeste espelhado. Os nomes dos clipes seguem a regra atual: `<clipe>_<direção>`.

| Clipe | Folha | Ação de origem | Quadros | fps | Loop | Evento `impact` |
|---|---|---|---|---|---|---|
| `idle` | base | `Idle_Loop` | 4 | 6 | sim | — |
| `run` | base | `Jog_Fwd_Loop` | 6 | 10 | sim | — |
| `dodge` | base | `Roll` | 4 | 12 | não | — |
| `hurt` | base | `Hit_Chest` | 2 | 8 | não | — |
| `death` | base | `Death01` | 6 | 8 | não | — |
| `attack_swing` | action | `Sword_Attack` | 6 | 12 | não | quadro 3 |
| `attack_thrust` | action | `Punch_Jab` | 6 | 12 | não | quadro 3 |
| `attack_claws` | action | `Punch_Jab` + `Punch_Cross` (em sequência) | 6 | 12 | não | quadro 3 |
| `attack_blowgun` | action | **animação por script**: leva a zarabatana à boca com as duas mãos e sopra | 6 | 12 | não | quadro 3 |
| `cast` | action | `Spell_Simple_Shoot` | 6 | 12 | não | quadro 3 |
| `attack_point` | action | `Pistol_Shoot` + **inclinação por script** da arma: aponta para onde o personagem olha, sobe à mira, coice no disparo e assenta (`AIM_TILT_KEYS`). Desde D40 | 6 | 12 | não | quadro 3 |

- **Amostragem dos quadros:** em clipes de ataque e cast, o quadro 3 cai no instante de maior velocidade das mãos na ação de origem. Os quadros 0–2 ficam antes desse instante e os 4–5 depois. Isso mantém a sincronia de I-18.
- **Ritual de *respec*:** continua usando `cast` mais lento, como hoje.
- **Sem arma:** o protagonista sem Empunhadura, antes do Totem, usa `attack_thrust` (soco).

## 4. Camadas e itens

### 4.1 Ordem de desenho (fixa)

`corpo → Veste → Talismã → arma`

- Cada camada de item é renderizada com o corpo como *holdout*, ou seja, o pedaço que fica atrás do corpo já sai transparente. O jogo só empilha.
- **Limitação aceita:** o *holdout* é só o corpo. Uma arma que passe atrás de uma Veste larga pode aparecer por cima dela em alguns quadros.

### 4.2 Corpo

- **O que inclui:** pele, cabelo, olhos e o visual base fixo (tanga de fibra, faixa de entrecasca, cinto, bolsa no quadril esquerdo, Amuleto de Osso-e-Cipó) mais a pintura.
- **Variante de pintura:** `neutral` antes de escolher o caminho (linhas finas de jenipapo nos antebraços e canelas, L1). Depois, o valor de `classes.palette_variant`: `stone_ochre`, `seasons_blue`, `flora_green`, `dead_ash`, `animals_gold`. As pinturas seguem a tabela L2 de `docs/prompts/01_protagonist.md`.

### 4.3 Empunhaduras

Formas simples, seguindo as descrições L3. O estilo de ataque vem da folha da arma (`attack_style`).

| `item_id` | Estilo de ataque | Fora do ataque (folha base) | No ataque e no cast (folha action) |
|---|---|---|---|
| `itauba_club` | `swing` | costas, na diagonal | mão direita |
| `basalt_maul` | `swing` | costas | mão direita |
| `storm_staff` | `point` (D40) | costas | ataque: as duas mãos, apontado para o alvo, com a pegada a 0,60 m da base; `cast`: mão direita |
| `obsidian_blade` | `swing` | cintura, quadril direito | mão direita |
| `ancients_spear` | `thrust` | costas | mão direita |
| `bone_claw` | `claws` | nas duas mãos (sempre) | nas duas mãos |
| `tucum_blowgun` | `blowgun` | costas | mãos, na boca durante o ataque |

### 4.4 Vestes (visual aprovado em 26/11/2026)

| `item_id` | Forma |
|---|---|
| `fiber_cloak` | Capa curta de entrecasca bege sobre os ombros, até o meio das costas |
| `dryleaf_cape` | Capa de folhas secas sobrepostas, cor ocre, nos ombros e costas |
| `caiman_cuirass` | Colete de placas escamadas verde-oliva escuro, no peito e nas costas |
| `igapo_storm_mantle` | Manto longo azul-acinzentado escuro, até os joelhos |

As Vestes recebem pesos do corpo, então deformam em todas as animações. Nenhuma pode atravessar o corpo nos clipes da §3.

### 4.5 Talismãs

`jaguar_tooth`, `river_stone`, `samauma_seed` e `harpia_plume` ficam pendurados no cinto, no quadril direito (a bolsa fica no esquerdo). Assim não se confundem com o Amuleto de Osso-e-Cipó, que é pista da história e está sempre no pescoço.

## 5. Arquivos (contrato)

### 5.1 Pasta e nomes

A pasta é `Content/Sprites/Characters/Protagonist/`.

| Arquivo | Conteúdo |
|---|---|
| `body_<variante>_base.png/.json` | Corpo, clipes `idle`, `run`, `dodge`, `hurt`, `death`. Células de 128 × 128 |
| `body_<variante>_action.png/.json` | Corpo, os 5 `attack_*` (o `attack_point` desde D40) e `cast`. Células de 192 × 192, para os golpes não serem cortados |
| `item_<item_id>_base.png/.json` | Item nos clipes da folha base |
| `item_<item_id>_action.png/.json` | Item nos clipes da folha action. A arma traz só o próprio `attack_<estilo>` e o `cast`; Veste e Talismã trazem todos |

### 5.2 Campos do JSON

São os de hoje (`cell_width`, `cell_height`, `world_height_m` = 1.75, `directions` = 8, `view_pitch_deg` = 35, `animations` com `name`, `row`, `frames`, `fps`, `loop`, `flip_x`, `events`), mais estes:

| Campo | Nível | Significado |
|---|---|---|
| `col` | animação | Coluna da célula inicial da tira. Sem o campo, vale 0. Várias tiras dividem uma linha de até 12 células |
| `layer` | folha | `body`, `outfit`, `talisman` ou `weapon` |
| `variant` | folha | Variante de pintura (só no corpo) |
| `item_id` | folha | Item da camada (só em itens) |
| `attack_style` | folha | `swing`, `thrust`, `claws`, `blowgun` ou `point` (só em armas; `point` desde D40) |
| `ground_offset_px` | folha | Distância, em px, entre o ponto de apoio no chão e o fundo da célula. **Igual em todas as folhas** |

### 5.3 Regras de pixel

- **Escala única:** o `idle_s` do corpo tem 112 px de altura (64 px/m, D18).
- **Mesmo ponto de apoio** em todas as camadas e folhas.
- **Alfa binário** (`AlphaTestEffect`) e contorno escuro de 1 px por camada.
- **Atlas ≤ 4096 px.** A folha action passa da recomendação de 2048 (fica com cerca de 2304 px), mas respeita o limite.

### 5.4 Limitação conhecida

O pé que avança na direção da câmera fica mais baixo na tela do que o ponto de apoio. Para caber na célula, o apoio fica `ground_offset_px` (≈ 14 px) acima do fundo, e o personagem aparece ≈ 0,2 m "atrás" da posição da simulação. Colisão e mira não mudam, porque usam a cápsula (§8.22).

## 6. Regras do motor (contrato)

1. **Sincronia:** um único relógio de animação, o do corpo, decide o clipe e o quadro. Cada camada desenha **o mesmo clipe e o mesmo índice de quadro** a partir da própria folha. Se uma camada não tem o clipe, ela não é desenhada naquele quadro.
2. **Escolha do clipe de ataque:** `attack_<attack_style da arma equipada>`, ou `attack_thrust` sem arma. `cast` e o ritual continuam como hoje. Armas `'ranged'` usam `attack_<estilo>` quando o estilo tem pose própria de mira (`blowgun`, `point`) e as folhas têm o clipe. Caso contrário, usam `cast` (D35, D40).
3. **Desenho:** as camadas são empilhadas na ordem da §4.1, sem *z-fighting* entre quads coplanares, e no passe `SpritesCutout`. O flash de dano, a tintura de luz e a translucidez de furtividade valem para **todas** as camadas.
4. **Carga:** só o que está equipado (corpo da variante atual + até 3 itens). A carga é preguiçosa, com cache por cena (`AssetScope.Scene`) e sem recarregar a cada quadro. O teto de memória é NFR-12.
5. **Resolução de caminhos:** só pelo `AssetCatalog` (I-19), a partir das entradas de `GDD_ASSETS.json` e da regra de nomes da §5.1. Nenhuma cena monta caminho de arquivo.
6. **Tela de título:** passa a usar `idle_ne` de `body_neutral_base`.
7. **Banco de dados:** não muda. Cada item de equipamento (`items.item_type = 'equipment'`) **deve** ter um par `item_<id>_base/_action`, e um teste de conteúdo garante isso.

## 7. Regeneração e conferência

Da raiz do repositório, ajuste `BLENDER` para a instalação local e `RAW` para a pasta de trabalho.

```bash
BLENDER=/caminho/para/blender
RAW=/tmp/amazonia-protagonist
"$BLENDER" -b --factory-startup --python tools/render_protagonist_3d.py -- --out "$RAW/neutral" --variant neutral --items itauba_club
python3 tools/pack_protagonist_layers.py --raw "$RAW/neutral"
```

Ao empacotar variantes ou itens renderizados em lotes separados, use `--calibration-raw "$RAW/neutral"` para reaproveitar a escala e o alinhamento do corpo neutro. A [entrega do pacote 3D](../../content-src/art/protagonist3d/DELIVERY.md#como-regenerar) registra os comandos do lote completo e da página de conferência.

## 8. Aceite

1. **Pacote completo:** 6 variantes de corpo e 15 itens, cada um com folhas base e action, sem corpo atravessando roupa e com o impacto no quadro 3 de todos os ataques.
2. **Testes de conteúdo verdes:** contrato da §5 e regra 7 da §6. `dotnet build` com 0 erros e 0 avisos, `dotnet test` verde.
3. **No jogo:** trocar Empunhadura, Veste e Talismã muda o visual na hora, em todas as animações. O ataque segue o estilo da arma. A pintura muda com o caminho.
4. **Limpeza (feita em 26/11/2026):** as folhas pintadas antigas (`protagonist_*sheet.*`) foram removidas. Os originais pintados foram descartados (seguem no histórico do Git). O `tools/pack_protagonist_sheets.py` **ficou**, porque outros 5 empacotadores (NPCs, inimigos, props, retratos e UI) importam dele as funções de recorte e alfa. Ele virou só biblioteca compartilhada, sem comando próprio.
