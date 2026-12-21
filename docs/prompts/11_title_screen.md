# 11 — Fundo Animado da Tela Inicial (`ui_title_backdrop`)

- **Destino:** `Content/UI/Title/` — 5 camadas PNG de parallax + `title_backdrop.json` (posições e profundidades)
- **Tamanho de cada camada:** **1536 × 864 px**. O jogo escala o canvas para **cobrir** a tela virtual (§8.25) com 4% de folga (`view_cover_margin`), que absorve o parallax e o balanço do vento; em 16:9 o canvas aparece a ≈ 0,87× e sobram ≈ 30 px de cada lado e ≈ 17 px em cima e embaixo. A escala do protagonista e do fogo é ajustada à arte no JSON (`protagonist.scale`, `fire.scale`), não fixada em 64 px/m.
- **Bloco de estilo:** §1.1 do guia, com a substituição de câmera abaixo (§2).
- **Conceito aprovado (25/11/2026):** *"A última fogueira antes do Breu"*. Noite na **Clareira do Mestre** (Zona 1, "cercada por samaúmas"). O Calado, de costas, ao lado da **Fogueira de Pedra**, encara a mata escura.

> **Arte estática, vida por código.** As imagens trazem só cenário parado. Fogo, faíscas, vaga-lumes, névoa em movimento, os olhos na mata, relâmpago e o próprio O Calado são desenhados pelo jogo (§5). **Não pinte nenhum deles** nas camadas.

---

## 1. Composição (canvas 1536 × 864)

A interface do menu ocupa a **coluna central** (brasão do título e painel de botões, x ≈ 360–920 e y ≈ 115–640 na tela virtual). Os pontos de interesse ficam nos **terços laterais**:

```text
 x:0                                                                  1536
 y:0   ┌───────────────────────────────────────────────────────────────┐
       │ céu entre copas                           LUA (baixar p/ y≈160)│
       │ copa distante ──────── [brasão do título] ─────────            │
       │ samaúma com raízes        [painel de                           │
       │ tabulares (esquerda)       botões]          ABERTURA ESCURA     │
       │                                             (1260–1400,        │
       │                                              360–500)          │
       │    FOGUEIRA (≈375,732)                                         │
       │  O Calado (código, na frente, pés ≈ 250,835)                   │
 y:864 └───────────────────────────────────────────────────────────────┘
```

| Ponto (coordenadas no canvas) | Camada | Uso no código |
|---|---|---|
| Fogueira de Pedra, centro do anel ≈ (375, 732), ~320 px de largura na arte gerada | `title_ground` | chamas, brilho e faíscas em cima (`fire.scale` = 3,2) |
| Pés de O Calado ≈ (250, 835), na frente e à esquerda do anel, olhando por cima do fogo para a abertura | — | sprite `idle_ne` de `char_protagonist_base` a 3× (`protagonist.scale`) |
| Abertura escura na mata ≈ (1260–1400, 360–500) | `title_forest_mid` | onde surgem os olhos da onça |
| Lua: **baixar para y ≈ 120–200**, meio encoberta pela copa | `title_sky` | na arte-chave ela ficou alta demais e sai cortada no recorte 16:9 |

**Câmera:** vista levemente elevada, **cerca de 15–20° acima do horizonte**, para ver o chão da clareira, os troncos e um pedaço do céu acima da linha das copas. É mais baixa que a câmera de jogo (40° abaixo do horizonte); o sprite de O Calado, desenhado a 35°, fica de costas e em primeiro plano, e a diferença de ângulo não aparece.

**Arte-chave gerada (25/11/2026):** `content-src/art/title/raw/key_art.png`. A composição seguiu a folha, mas o modelo ignorou a escala pedida (o anel saiu com ~320 px em vez de 90) e pôs a lua no topo. As coordenadas acima e o `title_backdrop.json` já refletem a arte real; a lua é corrigida na extração da camada do céu.

---

## 2. Substituição do bloco de estilo

Cole o bloco §1.1 do guia, trocando os parágrafos **Camera** e **Output** por:

```text
Camera: a wide, slightly elevated view of a forest clearing at night, about 15 to 20 degrees above the horizon, like a 2D game title screen. Landscape 16:9 framing. Flat 2D game background layers, not a photo, no depth-of-field blur.

Pixel scale: draw it as if it were pixel art at 1 pixel = 1.5 centimeters, so a standing teenage boy would be about 112 pixels tall in the final 1536 x 864 image. Chunky, even pixels, no anti-aliasing smear.

Output: no text, no letters, no logo, no title, no UI, no frame, no watermark. No people, no animals, no fire flames, no sparks, no glowing eyes, no fireflies (the game draws those itself).
```

---

## 3. Arte-chave (primeira imagem, aprovar antes das camadas)

A arte-chave é a **referência de composição**. Todas as camadas são extraídas dela depois, nas mesmas posições.

```text
Create the KEY ART for a game title screen background, 1536 x 1024, landscape.

Scene: a forest clearing in the Amazon rainforest at night, surrounded by giant samaúma (kapok) trees. On the left side, in the middle distance, a colossal samaúma trunk with huge tabular buttress roots spreading over the ground. Across the back, a dense wall of trunks, açaí palms and hanging lianas. In the right third, a narrow gap between trunks opens into pitch-black forest, darker than anything else in the image. Above the distant tree line, a deep blue-green night sky with faint stars and a waning moon in the upper right, half veiled by thin clouds. Low, cold, pale mist lies along the base of the far trees.

Ground: the bare floor of the clearing, packed dark earth with fallen leaves, small ferns and roots at the edges. In the lower left third, a ring of rounded river stones about 90 pixels wide with charred logs and ash inside — an unlit campfire (no flames). The ground and the sides of the trunks facing the campfire carry a faint warm amber glow, as if from embers; everything else is lit by cold, dim moonlight.

Framing: dark, almost black-green leaves and heliconia silhouettes at the far left and far right edges, and a few hanging leaves along the top edge. Keep the center of the image calm and dark enough for a title logo and a menu to sit on top of it.

Mood: quiet, ominous, sacred; the forest feels alive and watching. Palette: deep forest greens, jenipapo blue-black, wet mud browns, cold moon teal, small touches of warm amber.

Keep all important content inside the central band between y = 80 and y = 944 (the top and bottom 80 pixels will be cropped).
```

---

## 4. Camadas (uma mensagem por camada, com a arte-chave anexada)

Modelo de extração (envie com a **arte-chave aprovada anexada**):

```text
Using the attached approved key art, output ONLY the {LAYER} layer, at exactly the same position, size and colors, on a fully transparent background (or flat #FF00FF magenta if transparency is not possible). {COMPLETION_RULE} Everything that belongs to other layers must be removed. Same 1536 x 1024 canvas.
```

`{COMPLETION_RULE}` para camadas de trás: `Where nearer objects covered this layer in the key art, paint the hidden parts so the layer is complete (it will slide sideways behind the nearer layers).`

| Ordem | Arquivo | `{LAYER}` | Fundo | Profundidade (parallax) |
|---|---|---|---|---|
| 1 (fundo) | `title_sky.png` | `night sky: gradient, stars, moon and thin clouds — fill the whole canvas. Move the moon lower, so its center is about 200 pixels from the top of the 1024-pixel canvas, partly behind where the tree line will be` | **opaco** | 0,05 |
| 2 | `title_canopy_far.png` | `distant tree line and canopy silhouette with the low mist at its base` | transparente acima das copas | 0,20 |
| 3 | `title_forest_mid.png` | `middle forest: the giant samaúma with buttress roots, the wall of trunks, palms and hanging lianas, including the pitch-black gap on the right` | transparente no céu | 0,45 |
| 4 | `title_ground.png` | `clearing floor only: earth, leaves, ferns, roots and the unlit stone campfire ring` | transparente acima do chão | 0,70 |
| 5 (frente) | `title_foreground.png` | `near framing silhouettes only: dark leaves and heliconias at the left and right edges and hanging leaves at the top` | transparente no centro | 1,00 |

**Regra da camada da frente:** a folhagem da esquerda **não pode** cobrir a fogueira nem a área de O Calado (fica à esquerda de x ≈ 300 e abaixo de y ≈ 600 no canvas).

---

## 5. O que o código desenha (não pintar)

| Elemento | Comportamento |
|---|---|
| **Vento** | cada camada balança lateralmente de leve, com amplitude crescente da camada 2 à 5; o parallax segue o cursor do mouse (até ±40 px na camada da frente) |
| **Fogo** | chamas, brilho âmbar pulsante que tinge o chão e os troncos próximos, faíscas subindo |
| **O Calado** | sprite `idle_ne` (respiração em 4 quadros) de `char_protagonist_base`, pés no ponto da §1 |
| **Névoa** | faixas de névoa fria atravessando devagar a base das copas |
| **Vaga-lumes** | os que o menu já tem hoje |
| **Olhos na mata** (a cada 20–40 s) | um **par de olhos de onça** refletindo o fogo (brilho dourado-esverdeado, à altura de um animal) abre na abertura escura, pisca e some quando o fogo estala |
| **Relâmpago distante** (raro) | o céu clareia por um instante e recorta a silhueta da copa distante; sem raio visível |
| **Reação ao menu** | passar pelo botão "Novo jogo" aviva o fogo; confirmar faz o fogo baixar e a tela escurecer até o Prólogo |

> **Lore (README §5):** a Entidade não aparece antes da M8, então os olhos são **de onça** (fauna do jogo), nunca luzes pálidas-alaranjadas nem algo sem forma. Eles acenam ao medo do jovem (a onça é uma das formas da Fase 2 do chefe final) sem revelar nada. **Kauê não aparece** na tela inicial.

---

## 6. Pós-processamento — `python3 tools/pack_title_backdrop.py`

As camadas brutas ficam em `content-src/art/title/raw/layer_<camada>.png`. O script:

1. Recorta cada camada de 1536 × 1024 para **1536 × 864** (tira 80 px em cima e 80 px embaixo).
2. Limpa o fundo das camadas 2–5 (alfa real ou chroma key `#FF00FF`): alfa < 16 vira 0 e alfa ≥ 240 vira 255 (o gerador deixa as áreas opacas em 251–253).
3. **Escurece o céu abaixo do horizonte** (y 520–580 do bruto) para mata fechada: qualquer fresta entre as matas e o chão, inclusive as abertas pelo parallax, vira sombra em vez de uma faixa de céu.
4. **Confere o alinhamento:** mede, para cada camada, a diferença média para a arte-chave nos pixels opacos e grava `stack_preview.png` (as 5 camadas empilhadas) ao lado de `key_art_cropped.png`.

A quantização de paleta não foi aplicada: a arte gerada não tem grade de pixel real e o degradê do céu é contínuo.

`Content/UI/Title/title_backdrop.json` guarda as camadas (arquivo, profundidade, amplitude do balanço), a folga do enquadramento, o parallax e os pontos da §1 (fogueira, pés de O Calado, abertura dos olhos), para a arte mudar sem mexer no código. A origem está registrada em `GDD_ASSETS.json` (`ui_title_backdrop`).
