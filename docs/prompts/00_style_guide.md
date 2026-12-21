# 00 — Guia de Estilo, Convenções e Modelos de Prompt

Este arquivo é a **base de todos os outros**. Em cada conversa nova no ChatGPT, a primeira mensagem é o **bloco de estilo (§1)** seguido do prompt específico do asset.

---

## 1. Bloco de estilo (colar sempre no início da conversa)

### 1.1 Sprites de mundo (personagens, criaturas, chefes, fauna, itens no chão)

```text
STYLE GUIDE — apply to every image in this conversation unless I say otherwise.

Medium: detailed high-resolution pixel art game sprite. Crisp, hard-edged pixels on a consistent pixel grid, no blur, no soft airbrush gradients, no painterly brush strokes. Limited palette (about 32 colors per character). A 1-pixel outline in a deep, desaturated tone of the local color (not pure black). Shading in 3 to 4 clear steps per material.

Lighting: soft directional key light from the upper left, gentle ambient occlusion where limbs meet the body. No cast shadow on the ground (the game engine draws its own shadow).

Camera: fixed three-quarter top-down view. The viewer looks down at the subject from about 40 degrees below the horizon: we see the top of the head and the shoulders, but the face, torso and legs are still clearly readable. Same camera angle in every image.

World and mood: dark, serious Amazon-rainforest folklore with slow-burning cosmic horror. Earthy colors: deep forest greens, wet mud browns, ochre clay, urucum red, jenipapo blue-black, warm amber resin. Use cold pale mist and pale-orange eerie light only where I ask for it.

People: fictional characters inspired by Amazonian rainforest cultures, drawn respectfully and realistically grounded — no caricature, no generic "tribal costume", no copy of sacred regalia from any specific real people. Clothing made of plant fiber, bark cloth, cotton, leather, seeds, bone and wood. Body paint in urucum red and jenipapo black.

Output: fully transparent background (if transparency is not possible, use a flat solid #FF00FF magenta background with nothing else on it). No text, no letters, no labels, no frame numbers, no grid lines, no borders, no watermark, no UI.
```

### 1.2 Ícones, retratos e HUD

Use o bloco 1.1 trocando o parágrafo **Camera** por:

```text
Camera: straight-on front view for icons and UI pieces; slight three-quarter front view for portraits (head and shoulders). Ignore the top-down camera rule for this conversation.
```

### 1.3 VFX

Use o bloco 1.1 trocando os parágrafos **Camera** e **Output** por:

```text
Camera: same three-quarter top-down view (40 degrees below the horizon) for effects that stand up in the world; straight top-down (90 degrees, looking straight down) for effects that lie flat on the ground — I will say which one.

Output: for glowing, additive effects (fire, lightning, light, sparks) use a pure flat black #000000 background, because the engine adds the light on top of the scene. For solid or smoky effects (thorns, rocks, ash, smoke, mud) use a fully transparent background. No text, no labels, no grid lines.
```

---

## 2. Convenção de direções (câmera fixa, D15)

A câmera olha sempre para o "norte" do mapa. A direção é **para onde o personagem olha, vista na tela**:

| Código | Para onde olha | Como pedir no prompt |
|---|---|---|
| `S` | Para o jogador (de frente) | `facing the viewer (front view, toward the bottom of the screen)` |
| `SE` | Frente 3/4 para a direita | `three-quarter front view, turned toward the bottom-right of the screen` |
| `E` | Perfil para a direita | `side profile view, facing the right edge of the screen` |
| `NE` | Costas 3/4 para a direita | `three-quarter back view, facing the top-right of the screen` |
| `N` | De costas | `back view, facing away from the viewer, toward the top of the screen` |

- **8 direções:** desenhar só `S, SE, E, NE, N`. `SW, W, NW` saem por espelhamento (`flip_x`). Com o espelhamento, a arma troca de mão; isso é aceito no projeto.
- **4 direções (cardeais):** desenhar `S, E, N`; `W` por espelhamento.
- **1 direção:** desenhar só `S` (ou a vista indicada no asset).

---

## 3. Escala em pixels [APROVADO — L10, D18; ajuste fino no spike S1]

Régua: **64 px por metro**, com o protagonista de 1,75 m ≈ **112 px** de altura.

| Grupo | Altura no mundo | Altura do sprite | Célula (L×A) |
|---|---|---|---|
| Protagonista, Guardiões, Mascate | 1,6–1,8 m | 102–115 px | 128 × 128 |
| Ancião Kauê (normal e chefe) | 1,85 m | ≈ 118 px | 128 × 128 (chefe: 160 × 160 por causa das poses amplas) |
| Vulto-Tocado, Cuspidor de Timbó | 1,8–1,9 m | ≈ 120 px | 128 × 128 |
| Eco-Faminto | 2,0 m (difuso) | ≈ 128 px | 160 × 160 |
| Casca-Funda | 2,4 m | ≈ 154 px | 192 × 192 |
| Fera-Torta (quadrúpede) | 1,1 m de altura, 2,2 m de comprimento | — | 192 × 192 |
| O Eco da Voz | 3,5 m | ≈ 224 px | 256 × 256 |
| Anhangá-Vazio | ~8 m | ≈ 480 px | 512 × 512 (uma folha por fase) |
| Onça | 0,75 m de altura | — | 128 × 128 |
| Harpia, Urubu-rei (em voo) | 1,7–2 m de envergadura | — | 128 × 128 |
| Coruja | 0,4 m | ≈ 26 px | 64 × 64 |
| Itens e pistas no chão | 0,2–0,6 m | 13–38 px | 64 × 64 |
| Ícones de UI | — | — | 64 × 64 |
| Retratos | — | — | 256 × 256 |

**Ao gerar,** peça a imagem grande (o GPT-image gera de 1024 a 1536 px) e reduza depois com vizinho mais próximo. Frase útil para o prompt: *"draw it as if it were a {altura}-pixel-tall sprite scaled up, with chunky, even pixels"*.

---

## 4. Modelos de prompt

### 4.1 Folha de referência (primeira imagem de cada personagem)

```text
Create a CHARACTER REFERENCE SHEET for a game sprite.

Character: {CHARACTER_DESCRIPTION}

Show the same character standing in a neutral idle pose, {DIRECTION_LIST}, side by side in one horizontal row, all at exactly the same size and scale, feet on the same baseline, evenly spaced, not overlapping. This sheet is the master reference: every later image must match its proportions, colors, outfit and details exactly.
```

`{DIRECTION_LIST}` para 8 direções: `in 5 views from left to right: front view facing the viewer; three-quarter front view turned toward the bottom-right; side profile facing right; three-quarter back view facing the top-right; back view`.
Para 4 direções: `in 3 views from left to right: front view facing the viewer; side profile facing right; back view`.

### 4.2 Faixa de animação (uma por mensagem)

```text
Using the approved reference character above (identical design, proportions, colors and outfit), draw the "{ANIMATION}" animation, {DIRECTION_PHRASE}.

{FRAME_COUNT} frames in a single horizontal row, left to right in time order. Each frame sits in an equal-width cell, the character is the same size in every frame, feet on the same baseline, nothing crossing into the neighboring frame.

Motion: {MOTION_DESCRIPTION}
{LOOP_RULE}
```

- `{DIRECTION_PHRASE}`: a coluna "Como pedir no prompt" da §2.
- `{LOOP_RULE}`: `The last frame must flow seamlessly back into the first frame (looping animation).` ou `This animation plays once and ends on the final pose (no loop).`

### 4.3 Correção de deriva (quando o personagem muda)

```text
The character drifted from the reference. Redraw the same animation strip, but match the attached reference image exactly: same {o que mudou: e.g. "hair length, red body-paint pattern on the left arm, and fiber skirt color"}. Keep the poses you already made.
```

### 4.4 Variante de paleta (recolor)

```text
Recolor the attached sprite strip without changing any shape, pose or pixel position. Replace {OLD_COLORS} with {NEW_COLORS}. Keep the outline and shading steps. Same transparent background.
```

---

## 5. Animações obrigatórias por tipo (ESPECIFICACAO_TECNICA §8.22)

| Tipo | Animações | Quadros sugeridos |
|---|---|---|
| Protagonista | `idle`, `run`, `attack`, `dodge`, `cast`, `hurt`, `death` | 4 · 6 · 6 · 4 · 6 · 2 · 6 |
| Guardiões, Mascate, Kauê normal | `idle`, `talk` | 4 · 4 |
| Inimigos | `idle`, `patrol`/`run`, `alert`, `attack`, `hurt`, `death` | 4 · 6 · 3 · 6 · 2 · 6 |
| Chefes | os de inimigo + fases (ver `04_bosses.md`) | variável |

O quadro de impacto de cada `attack`/`cast` (normalmente o 3º ou 4º) recebe `{"frame": n, "name": "impact"}` no `.json`. **Diga no prompt qual quadro é o impacto**, para a pose de maior extensão cair nele.
