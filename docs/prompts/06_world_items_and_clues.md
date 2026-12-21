# 06 — Itens no Chão e Rastros de Medo

Dois tipos de desenho, conforme a forma do objeto:

| Tipo | Quando usar | Vista | Passe de render |
|---|---|---|---|
| **Billboard** (em pé) | Objetos com altura: plantas, armas fincadas, mochila apoiada | 3/4 de cima a 40° (bloco §1.1) | `SpritesCutout` |
| **Decalque de chão** (deitado) | Objetos chatos no chão: marcas de garra, ossadas, colar caído, cacos | **Diretamente de cima (90°)**, sem perspectiva | `GroundDecals` |

> Um objeto deitado desenhado como billboard parece "colado na parede". Por isso o que fica no chão é decalque. Para decalques, troque a linha **Camera** do bloco de estilo por: `Camera: straight top-down view, looking directly down at the ground at 90 degrees, no perspective.`

- **Célula:** 64 × 64 (decalques grandes: 128 × 128) · 1 direção · 1 quadro (o brilho de "interagível" é feito por shader)
- **Lote:** gere vários itens **numa imagem só**, em grade, e recorte depois (é mais barato e mantém a coerência):

```text
Draw {N} separate game item sprites in a single image, arranged in a grid with generous empty space between them, each object fully separate, same pixel scale for all, nothing overlapping. Items, in order: {LIST}.
```

---

## 1. Plantas coletáveis (`nat_collectible_herbs`) — billboard

`Content/Sprites/Items/collectible_herbs_sheet.png` · Aldeia da Onça e vilas

```text
Items, in order:
1) Guaraná plant cluster: a small shrub with glossy leaves and bunches of red guaraná fruits split open, each showing a black seed with a white rim, looking like open eyes.
2) Sangue-de-Dragão sapling: a short young tree trunk with a cut in the bark oozing thick, dark-red sap, a few large heart-shaped leaves on top.
3) Timbó vine: a tangle of dark woody timbó vine coiling around a short stake, with small dull-green leaves and a few poisonous pale pods.
Each about 0.4 to 0.6 m tall, drawn from the 40-degree top-down camera, base on the ground.
```

## 2. Rastros de Medo (`str_fear_clue_props`) — catálogo

`Content/Sprites/Items/fear_clue_sheet.png`

### 2.1 Billboards

```text
Items, in order:
1) A torn apprentice's backpack basket of woven fiber, ripped open on one side, leaning against nothing, with a broken strap and a few spilled bundles at its base.
2) The bone-and-vine amulet of an apprentice, broken in two, hanging from a short twig stuck in the ground (the same small carved-bone pendant tied with vine that the protagonist wears, but old, cracked and dark with age).
Drawn from the 40-degree top-down camera.
```

### 2.2 Decalques de chão (vista de cima 90°)

```text
Items, in order, all lying flat on the ground, seen straight from above:
1) Four deep, parallel claw gouges torn into dark forest soil, about 1.5 m long, with turned-up dirt at the edges (draw on transparent background, just the marks and the displaced earth).
2) Scattered old human-sized bones half sunk into leaf litter, a skull partly covered with moss and pale fungus, no gore.
3) Yara's necklace lying on dark stone: a simple cord necklace of small red and black seeds with one carved wooden pendant, slightly tangled.
```

> **L8:** o roteiro da M8 diz "lenço/colar". Usamos **colar**, como no catálogo.

---

## 3. Pistas extras do roteiro [APROVADO — L7, D18; no catálogo v1.5]

| Pista | Onde | Tipo | Prompt (itens para a grade) |
|---|---|---|---|
| Cântaro quebrado | Prólogo | Decalque | `A broken clay water jar lying on its side on wet mud, shattered into large shards, water spilled, seen straight from above.` |
| Acampamento rasgado | M2 (Rastro #1) | Billboard (2–3 peças) | `A collapsed hunter's lean-to shelter of palm leaves torn apart; a cold fire pit of blackened stones; a dropped hunting spear.` |
| Corpo antigo coberto de raízes | M3 (Rastro #2) | Modelo 3D estático baixo | Ver `tools/make_fear_trace_body.py`: esqueleto deitado com crânio, costelas e amuleto visíveis; raízes e Fungos-Bruma contornam o corpo sem esconder a silhueta. Sem gore explícito. |
| 3 armas fincadas na lama | M5 (Rastro #3) | Billboard | `Three old weapons stuck upright in mud — a wooden club, a blowgun and a bone-tipped spear — each with a broken bone-and-vine amulet hanging from it.` |
| Pedras-selo | M4 (puzzle) | Billboard (2 estados) | `A waist-high standing stone carved with a simple spiral, in two versions: dark and dormant; and with the carving faintly glowing pale blue.` |
| Troncos de treino | M1 (D14, `Prop` destrutível) | Billboard (3 estados) | `A training post of rough wood wrapped with fiber rope, in three versions: intact; cracked; split and broken.` |
| Árvore-Oca com dezenas de amuletos | M7 (Rastro #4) | — | Árvore é modelo 3D (`nat_dead_hollow_tree`); só os amuletos pendurados são sprite: `A dense cluster of dozens of old bone-and-vine amulets hanging from short cords, different ages from fresh to rotten, as one sprite.` |

---

## Checklist de aceite

- [ ] Nenhum *gore* explícito: o terror vem da sugestão (ossos, marcas, objetos largados).
- [ ] O amuleto das pistas é **o mesmo desenho** do pingente do protagonista, só que velho.
- [ ] Decalques sem perspectiva; billboards a 40°.
- [ ] `.json` com `directions: 1` (billboards) e `view_pitch_deg: 40`; decalques registrados como textura de `GroundDecals`.
