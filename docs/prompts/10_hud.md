# 10 — Molduras de Interface e HUD (`ui_hud_frames`)

- **Destino:** `Content/UI/Hud/ui_amazon_atlas.png` (atlas 9-slice)
- **Bloco de estilo:** §1.1 com a substituição §1.2 (vista frontal)
- **Materiais:** madeira escura, cipó trançado, pedra, âmbar (catálogo)
- **Espaço virtual:** 1280 × 720 (§8.25). Pixel art de UI com escala inteira.

> O GPT-image **não gera** 9-slice com medidas exatas. Use as imagens como **kit de referência** e recorte/limpe no editor: cantos de tamanho fixo e bordas que se repetem sem emenda. Tamanhos sugeridos abaixo.

```text
UI KIT SHEET: a set of separate game interface pieces in one image, arranged in a grid with empty space between them, front view, flat (no perspective), pixel art with 1-pixel outlines, made of dark carved wood, braided vine, mossy stone and warm amber resin, with a dark, serious Amazon-forest feel. No text, no icons inside the frames, no characters. Pieces, in order: {LIST}
```

---

## 1. Painéis e molduras

| Peça | Tamanho final | Descrição para `{LIST}` |
|---|---|---|
| Painel grande | 9-slice, cantos 16 px | `a large rectangular panel of dark wood planks framed by braided vine, with small amber studs at the four corners, empty dark interior` |
| Caixa de diálogo | 9-slice, cantos 16 px | `a wide, short dialogue box frame of dark wood with a vine border, plus a separate square portrait frame of carved wood to sit on its left` |
| Slot de inventário (Bornal) | 48 × 48 | `a square inventory slot carved into dark wood, in 3 states: empty, hovered (thin amber glow edge), selected (bright amber border)` |
| Botão | 9-slice, cantos 8 px | `a rectangular button of polished dark wood with a vine edge, in 3 states: normal, hover (lighter wood), pressed (darker, inset)` |
| Painel da Cabana de Troca | 9-slice | `a panel styled as a trader's counter: dark wood with hanging gourds and small lanterns along the top edge` |
| Tooltip | 9-slice, cantos 6 px | `a small dark stone tooltip plate with a thin amber edge` |

## 2. Barras e recursos

| Peça | Tamanho final | Descrição para `{LIST}` |
|---|---|---|
| Moldura da barra | 9-slice, 16 px de altura | `a long thin bar frame of dark wood wrapped with vine, empty inside` |
| Preenchimento Vitalidade | tira de 4 × 12 px repetível | `a seamless horizontal fill strip of thick dark-red sap with a lighter red highlight line on top` |
| Preenchimento Seiva | tira de 4 × 12 px repetível | `a seamless horizontal fill strip of glowing green-amber plant sap with a lighter highlight line on top` |
| Slots de habilidade/ferramenta | 40 × 40 | `a round hotbar socket carved in stone with a thin wood ring, plus a dark semi-circle overlay for cooldown` |
| Contador de Âmbar | 24 × 24 | `a small framed socket of dark wood to hold a currency icon` |

## 3. Bússola e marcador (P35)

| Peça | Tamanho final | Descrição para `{LIST}` |
|---|---|---|
| Faixa da bússola | 9-slice horizontal | `a long horizontal compass strip of dark wood with small carved tick marks, empty center` |
| Marcador de missão | 16 × 16 | `a small amber-resin diamond marker with a dark outline` |
| Marcador de Fogueira de Pedra | 16 × 16 | `a tiny symbol of a ring of stones with a small flame` |

## 4. Raízes do Caminho (árvore de habilidades)

| Peça | Tamanho final | Descrição para `{LIST}` |
|---|---|---|
| Nó da árvore | 56 × 56 | `a round skill node socket of carved wood, in 4 states: locked (grey, cracked), available (faint amber glow), chosen (bright amber with vine wrap), blocked by the other branch (dark, covered by dry vine)` |
| Conector | tira repetível 8 px | `a straight segment of root to connect nodes, seamless when repeated, plus a curved corner piece and a split (fork) piece` |

## 5. Cursor do mouse e efeito de clique (`ui_cursors`)

- **Destino:** `Content/UI/Cursors/` — `cursors_<32|48|64|96>.png` (+ `.json` com o ponto ativo normalizado de cada cursor) e `click_burst.png` (4 quadros). Empacotar com `tools/pack_ui_art.py`.
- **Uso no jogo:** cursor de hardware (`CursorService`), tamanho mais próximo de 32 px × escala da UI; **pressionado** enquanto o botão esquerdo está seguro; o anel de clique aparece em todas as telas.
- **Estados:** normal; sobre item clicável; pressionado; **bloqueado** (item travado ou caro demais na Cabana de Troca, região selada no mapa); interagir (morador ou objeto); atacar (inimigo). Anexar o kit de HUD (`hud_controls`) como referência de material.

```text
CURSOR SET: 6 separate mouse cursor icons for a game, in one image, in a single horizontal row, evenly spaced with generous empty transparent space between them so they never touch. Match the materials and palette of the attached UI kit (dark carved wood, pale bone, braided vine, warm amber resin). Each cursor must read clearly at 32x32 pixels: bold simple silhouette, a dark 2-pixel outline so it stays visible on both bright and dark backgrounds, no thin details, no text. Items, left to right:
1) Default pointer: a classic arrow-pointer silhouette (tip at the top-left, pointing up-left) carved from pale bone with a thin dark wood rim and a small amber resin inlay near the tip.
2) Hover pointer: exactly the same pointer, same shape and size, with a warm glowing amber edge.
3) Pressed pointer: exactly the same pointer, slightly darker and a bit smaller, as if pushed in.
4) Blocked pointer: exactly the same pointer turned to dull grey stone, with a small bold red-ochre X mark at its lower right.
5) Interact cursor: a small open hand carved from pale bone, palm facing the viewer, index finger pointing up, with an amber resin dot on the palm.
6) Attack cursor: a round aiming reticle made of three curved jaguar claws around a small central dot, in urucum red with a dark outline.
```

```text
UI CLICK EFFECT: a 4-frame animation in one image, a single horizontal row of 4 equal cells, left to right in time order, generous empty transparent space between frames so they never touch. Flat, seen straight-on, transparent background, no text. Warm amber resin light matching the attached UI kit.
Frame 1: a small bright amber point with a tiny ring. Frame 2: the ring expands, bright amber, with 4 small sparks. Frame 3: a wider, thinner ring, sparks drifting outward, starting to fade. Frame 4: a very wide, faint, broken ring almost gone. Each frame centered in its cell, same center point in every frame.
```

> O gerador tende a preencher os últimos quadros do clique com um disco branco; o empacotador remove pixels claros sem saturação e mantém só o anel e as faíscas de âmbar.

---

## 6. HUD inferior esculpida em peças separadas (`ui_hud_sculpted`)

- **Destino da fonte:** `content-src/art/ui/raw/hud_sculpted_decomposed.png`
- **Molduras atuais das orbes:** `content-src/art/ui/raw/hud_orbs_compact_sockets.png` (molduras ampliadas e compactas; dois encaixes à direita em Vitalidade e dois à esquerda em Seiva).
- **Destino empacotado:** `Content/UI/Hud/ui_hud_sculpted.png` + `.json`
- **Empacotamento:** `python3 tools/pack_ui_art.py --sculpted-hud-only`
- **Referência de estilo:** atlas anterior `Content/UI/Hud/ui_hud_sculpted.png`; preservar madeira escura, raízes esculpidas, pedra e resina âmbar.
- **Nota da folha original:** `hud_sculpted_decomposed.png` permanece como fonte histórica dos slots e da proposta de base; as molduras antigas das orbes foram substituídas no runtime pela folha separada de encaixes descrita abaixo.
- **Ordem de leitura no atlas de origem:** base central; moldura vazada do orbe de Vitalidade; moldura vazada do orbe de Seiva; slot normal; slot selecionado do mesmo tamanho; trilho vazio de experiência.
- **Composição no jogo:** orbes laterais próximos de sete slots quadrados independentes; miniaturas de tecla abaixo dos slots; experiência texturizada acima deles, com o nível à esquerda. A base central e o trilho ilustrado ficam arquivados na fonte, mas são excluídos do runtime para manter a HUD modular. Efeitos ativos/passivos aparecem acima da HUD em uma fila de até oito colunas, recentes na linha superior. Líquido, preenchimento, trilho, brilho, recarga, ícones e texto são renderizados pelo jogo.

As molduras das orbes usam a folha separada abaixo. O centro grande e os quatro encaixes menores devem permanecer transparentes: o jogo desenha o líquido, os ícones, os valores e as mini teclas por cima. O empacotador centraliza o centro transparente de cada orbe antes de reduzir a arte.

```text
COMPACT SCULPTED ORB FRAMES WITH ACTION SOCKETS: one transparent PNG with exactly two isolated, equal-scale, front-facing circular resource-orb frames side by side. Left vitality frame uses restrained warm amber metal and has exactly two small transparent key/icon sockets on its right side (upper and lower); its left side has no unused sockets or protruding attachments. Right sap frame uses restrained teal-green resin and has exactly two small transparent sockets on its left side (upper and lower); its right side has no socket or unused protruding attachment. Match the approved HUD style: dark sculpted roots, weathered wood, dark stone, readable crisp detail at compact game-UI scale. Enlarge both circular orb rims and liquid windows while keeping equal inner-window diameters, centered geometry, and consistent frame thickness. Connect only the specified sockets to each orb rim with roots; remove every unused side attachment to keep the pair tight. The large center windows and all four socket centers are fully transparent. Transparent background, minimal gap, no overlap or crop. No text, numbers, letters, keys, icons, liquid, glass, slot, bar, panel, border, shadow, extra socket, unused side ornament, or watermark.
```

```text
SCULPTED HUD KIT SHEET: six independent front-facing game UI components in a transparent PNG, arranged in a tidy 3-column by 2-row grid with generous transparent spacing. Match the approved earlier HUD atlas: sculpted dark roots, weathered wood, dark stone, and warm amber resin. No perspective tilt. In reading order: (1) long low central carved-root base panel, empty center, no embedded sockets; (2) circular vitality-orb frame with a fully transparent hollow center; (3) matching sap-orb frame with restrained teal-green resin accents and a fully transparent hollow center; (4) square normal skill-slot frame with dark recessed center; (5) selected skill-slot frame with exactly the same square dimensions and silhouette as the normal slot, brighter amber rim; (6) long narrow empty experience-track frame with a transparent interior. Keep every piece isolated and uncropped. No text, numbers, key labels, icons, liquid, XP fill, progress ticks, characters, or background scene. Crisp silhouettes that remain legible at small size.
```

## Checklist de aceite

- [ ] Cantos e bordas recortados em tamanhos inteiros; bordas repetem sem emenda.
- [ ] Contraste suficiente sobre o cenário noturno (*Breu*) e diurno.
- [ ] Nenhum texto embutido: todo texto vem de `Content/Localization/pt-BR.json`.
