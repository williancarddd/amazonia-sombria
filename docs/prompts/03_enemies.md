# 03 — Inimigos: 5 Arquétipos + Guarda dos Sem-Volta

- **Destino:** `Content/Sprites/Enemies/<enemy>_sheet.png` + `.json`
- **Direções:** **8** (desenhar S, SE, E, NE, N)
- **Animações:** `idle` 4 (loop) · `patrol` ou `run` 6 (loop) · `alert` 3 · `attack` 6 (impacto no 4) · `hurt` 2 · `death` 6
- **Lore:** os inimigos são **moradores e criaturas tomados pelo medo** (Corrompidos). Leitura de terror orgânico: casca, raiz, lama, cinza, bruma. **Sem** luzes cósmicas nem o núcleo laranja da Entidade (isso é só da M8). Os olhos podem ter um brilho **pálido e frio**, discreto.

**Fluxo:** bloco de estilo §1.1 → folha de referência (5 vistas) → as 6 animações × 5 direções.

---

## 1. Vulto-Tocado (`mob_touched_shade`) — comum, corpo a corpo

- **Célula:** 128 × 128 · ≈ 120 px

```text
Character: Vulto-Tocado, a forest villager consumed by panic and turned into a hollow hunter. Human silhouette, hunched forward, thin limbs slightly too long, skin greyish and cracked like dry mud, dark streaks of mud and ash running from the eyes, eyes reduced to two faint, cold, pale points. Torn remains of fiber clothing, a broken cord necklace, bare feet with long dirty toenails. Holds a crude club made from a broken branch in the right hand. Movement feels jerky and wrong, but it is still clearly a person.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Twitchy breathing, head jerks slightly to the side, shoulders tremble.` |
| `patrol` | `Slow, dragging, uneven walk, one foot scraping, club hanging low.` |
| `alert` | `Head snaps toward the viewer direction, body stiffens, mouth opens in a silent scream.` |
| `attack` | `Lunging overhead club swing: rears back, leaps forward, club comes down hard on frame 4, stumbles after the blow.` |
| `hurt` | `Recoils violently, head thrown back.` |
| `death` | `Falls to its knees, crumbles forward into a pile of dry mud and ash that collapses flat.` |

## 2. Cuspidor de Timbó (`mob_timbo_spitter`) — à distância

- **Célula:** 128 × 128 · ≈ 122 px

```text
Character: Cuspidor de Timbó, a slender, tall corrupted figure whose body is wrapped and partly replaced by twisted timbó vines; vines coil around the arms and neck, small poisonous dark-green seed pods grow on the shoulders. Its face is half covered by vines, the jaw elongated, the cheeks swollen like a pouch. Sickly yellow-green sap drips from the mouth. Thin legs, bark-like feet.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Sways like a vine in the wind, cheeks slowly inflate and deflate, sap drips.` |
| `patrol` | `Stiff, swaying walk, vines trailing behind.` |
| `alert` | `Straightens up suddenly, the seed pods on the shoulders open.` |
| `attack` | `Spit attack: leans back, cheeks swell hugely, snaps the head forward and spits a glob of toxic sap on frame 4 (draw only a small droplet leaving the mouth; the projectile is a separate effect), recoils.` |
| `hurt` | `Vines whip around, body bends sideways.` |
| `death` | `Vines unravel and the body collapses into a heap of withered vines and dry leaves.` |

## 3. Casca-Funda (`mob_deep_bark`) — blindado frontal

- **Célula:** 192 × 192 · ≈ 154 px (2,4 m)
- **Mecânica:** escudo **só na frente** (setor frontal blindado). As costas precisam parecer **vulneráveis** (casca rachada, carne de raiz exposta, brilho fraco de seiva).

```text
Character: Casca-Funda, a massive, heavy creature about 2.4 m tall whose body has fused with hard roots and a crust of mossy basalt stone. The whole front of the body — chest, belly, forearms and face — is covered by a thick plate of stone and petrified root, like a shield. The back is clearly weak: cracked bark, exposed pale root flesh and glowing amber sap in the cracks. Short, thick legs like tree stumps, huge forearms that reach the ground. Small, deep-set cold eyes in the stone face.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Very slow heavy breathing, small stones crumble from the shoulders.` |
| `run` | `Slow, earth-shaking lumbering walk, forearms swinging and touching the ground.` |
| `alert` | `Raises both stone forearms in front of the face as a guard.` |
| `attack` | `Two-handed ground slam: raises both arms high, slams them into the ground on frame 4, dust and stone chips fly (small), slowly lifts the arms back.` |
| `hurt` | `Staggers, a piece of the crust cracks.` |
| `death` | `Falls forward, the stone crust splits open and the body breaks into rocks and dead roots.` |

## 4. Fera-Torta (`mob_twisted_beast`) — veloz

- **Célula:** 192 × 192 · quadrúpede (≈ 1,1 m de altura, 2,2 m de comprimento)

```text
Character: Fera-Torta, a jaguar twisted and deformed by fear. Large feline body, spine bent at an unnatural angle, legs slightly too long and jointed wrong, patchy fur with dark rosettes partly rotted away showing grey skin, a jaw that opens too wide with too many teeth, one ear torn. Pale, cold glow in the eyes. Its tail ends in exposed vertebrae. Fast, erratic, predatory posture.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Low crouch, tail flicks erratically, head twitches in sudden jerks.` |
| `run` | `Fast, jerky gallop with irregular strides, body twisting.` |
| `alert` | `Freezes, flattens to the ground, jaw opens in a silent snarl.` |
| `attack` | `Pounce: coils low, springs forward with claws out, full extension on frame 4, lands skidding.` |
| `hurt` | `Yelps and twists sideways, legs buckling.` |
| `death` | `Rolls over, legs curl, the body dries out and collapses into fur and bones.` |

## 5. Eco-Faminto (`mob_hungry_echo`) — noturno (Breu)

- **Célula:** 160 × 160 · ≈ 128 px · renderizado no passe `TransparentSorted` (alfa parcial)
- Pinte com **alfa sólido**: a transparência é aplicada pelo jogo. Peça fundo transparente e bordas que se desfazem em fiapos, sem semitransparência pintada.

```text
Character: Eco-Faminto, a night shadow that imitates human voices. A tall, thin humanoid silhouette made of dense dark smoke and deep blue-black shadow, roughly the outline of a person but with arms too long and fingers like dripping smoke. The lower body dissolves into wisps instead of legs. The head has no face except a vertical, mouth-like dark opening and two very faint pale points for eyes. Edges break into smoky tendrils. Draw it fully opaque (the game adds transparency).
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Floats slightly up and down, smoky edges ripple, the head tilts as if listening.` |
| `run` | `Glides forward fast, body stretched and leaning, tendrils streaming behind.` |
| `alert` | `The mouth-like opening widens vertically, as if calling a name.` |
| `attack` | `Lunging grab: arms stretch far forward, smoky fingers close on frame 4, then snap back.` |
| `hurt` | `The body splits for a moment into scattered smoke and reforms.` |
| `death` | `Dissolves into smoke from the edges inward and vanishes completely.` |

---

## 6. Guarda dos Sem-Volta — elite tier 5 (M7) [APROVADO — L6, D18]

Não é folha nova: é **variante de paleta** dos 5 arquétipos (modelo §4.4), para ficar barato.

```text
Recolor the attached sprite strip without changing any shape, pose or pixel position. Shift all skin, bark, fur and smoke colors toward pale bone-grey and ash-white, darken the outlines slightly, and make the eye points a faint pale-orange instead of cold white. Keep shading steps and transparent background.
```

> O laranja pálido nos olhos liga a elite à Cratera sem mostrar a Entidade. Se a equipe preferir manter o laranja exclusivo da M8, troque por "brighter cold white".

---

## Checklist de aceite

- [ ] Silhuetas distintas: curvado e magro (Vulto) · alto com cipós (Cuspidor) · bloco largo (Casca-Funda) · felino baixo (Fera-Torta) · fumaça alta sem pernas (Eco).
- [ ] Casca-Funda: frente blindada **e** costas visivelmente frágeis nas vistas NE e N.
- [ ] Projéteis (seiva, espinhos) **não** desenhados dentro do sprite; eles ficam em `07_vfx.md`.
- [ ] `.json` com `directions: 8`, `view_pitch_deg: 40` e `impact` no quadro 4.
