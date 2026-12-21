# 01 — Protagonista: O Calado (`char_protagonist_base`)

> [!NOTE]
> **Pipeline atualizado (D31 / [`ADR 0001`](../adr/0001-protagonista-paper-doll-3d.md)):** as folhas de sprite do protagonista agora são geradas em camadas (*paper doll* 3D) pelo pipeline Blender + empacotador (`tools/render_protagonist_3d.py` e `tools/pack_protagonist_layers.py`) em `Content/Sprites/Characters/Protagonist/`. Este documento **segue valendo como referência visual** para a aparência base (L1), pinturas corporais por caminho (L2) e descrições das armas iniciais (L3).

- **Destino atual (ADR 0001):** `Content/Sprites/Characters/Protagonist/` (`body_<variante>_{base,action}.png/.json` e `item_<item_id>_{base,action}.png/.json`)
- **Célula:** 128 × 128 · altura ≈ 112 px (1,75 m) · **8 direções** (desenhar S, SE, E, NE, N)
- **Lore:** jovem órfão e silencioso (P11/P12). A pintura corporal muda conforme o caminho escolhido (P11, `classes.palette_variant`). Não fala; a expressão é contida, atenta e tensa, nunca heroica ou sorridente.

---

## 1. Folha de referência base [APROVADO — L1, D18]

Cole o bloco de estilo §1.1 e depois:

```text
Create a CHARACTER REFERENCE SHEET for a game sprite.

Character: a silent orphan boy of about 16 or 17 from a fictional Amazon rainforest village. Lean, wiry build, medium-brown skin, straight black hair cut at chin length with a few loose strands over the forehead, dark serious eyes, closed mouth, tense and watchful expression. He wears a short wrap skirt of woven palm fiber down to mid-thigh, a wide band of undyed bark cloth tied diagonally across the chest from the right shoulder, a braided cotton belt with a small woven side bag on the left hip, and a thin cord necklace with a small pendant of carved bone tied with vine. Barefoot. Thin, faint body-paint lines in jenipapo blue-black on the forearms and shins only (neutral base, no class markings yet). No weapon in his hands; nothing on his back.

Show the same character standing in a neutral idle pose, in 5 views from left to right: front view facing the viewer; three-quarter front view turned toward the bottom-right; side profile facing right; three-quarter back view facing the top-right; back view. All at exactly the same size and scale, feet on the same baseline, evenly spaced, not overlapping. This sheet is the master reference: every later image must match its proportions, colors, outfit and details exactly.
```

> O pingente de osso amarrado com cipó é o **Amuleto de Osso-e-Cipó** (recebido na M1). Ele deve aparecer em todas as linhas: é a pista visual recorrente da história.

---

## 2. Linhas compartilhadas (sem arma na mão) [APROVADO — L4, D18]

Para cada animação abaixo, envie o modelo §4.2 do guia de estilo **5 vezes**, uma por direção (S, SE, E, NE, N).

| Animação | Quadros | Loop | `{MOTION_DESCRIPTION}` |
|---|---|---|---|
| `idle` | 4 | sim | `Subtle breathing: chest rises and falls, shoulders lift one pixel, fingers twitch slightly. Alert stance, knees slightly bent, weight on the balls of the feet.` |
| `run` | 6 | sim | `Fast, low, silent forest run: torso leaning forward, arms pumping close to the body, long strides, bare feet barely touching the ground, hair and side bag bouncing.` |
| `dodge` | 4 | não | `Quick low roll forward: frame 1 crouch, frame 2 tucked mid-roll, frame 3 coming out of the roll, frame 4 back on one knee ready to stand.` |
| `hurt` | 2 | não | `Frame 1 sharp flinch backward, head turned away, arms raised to protect; frame 2 recovering, still off balance.` |
| `death` | 6 | não | `Knees buckle, he drops to one knee, reaches forward for a moment, then collapses onto his side and lies still. Final frame: lying on the ground, motionless.` |

---

## 3. Variantes por caminho (pintura + arma + `attack`/`cast`)

Para cada caminho:
1. **Referência do caminho:** anexe a referência base e envie o prompt de variante abaixo.
2. **Linhas compartilhadas recoloridas:** use o modelo §4.4 (recolor), trocando só as marcas de pintura. Se o recolor alterar pixels, gere as marcas à mão no editor; na aprovação, combine com o dev se a troca vai ser por shader de paleta (§8.22).
3. **`attack` e `cast`:** 5 direções cada, com a arma do caminho.

### Prompt de variante (modelo)

```text
Using the attached reference character (same body, face, hair, outfit, amulet and proportions), create the {PATH_NAME} path variant reference sheet in the same 5 views.

Changes only:
- Body paint: {PAINT}
- Weapon: {WEAPON} — {WEAPON_CARRY}
Everything else stays identical.
```

### Pintura e arma por caminho [APROVADO — L2/L3, D18]

| Caminho (`class_id`) | `{PAINT}` | `{WEAPON}` | `{WEAPON_CARRY}` |
|---|---|---|---|
| Pedra (`stone`) | `wide solid blocks of jenipapo blue-black on the shoulders and forearms, with ochre clay dust smeared over the shins` | `Bordoana de Itaúba — a heavy two-handed war club of very dark, dense wood, flat paddle-shaped head with carved grooves` | `strapped diagonally across the back` |
| Estações (`seasons`) | `thin wavy vertical lines like falling rain in jenipapo blue-black on the arms and chest, with dots of white clay` | `Cajado de Tormenta — a tall staff of pale driftwood topped with a knot of vine, small river stones and grey heron feathers` | `strapped across the back` |
| Flora (`flora`) | `leaf-vein line patterns in jenipapo blue-black running down the arms, with small urucum red dots like seeds` | `Zarabatana de Tucum — a long, slim blowgun of dark palm wood wrapped with fiber cord, plus a small quiver of darts at the hip` | `blowgun strapped across the back` |
| Mortos (`dead`) | `ash-grey and white clay smeared over the face around the eyes and over the forearms, on top of jenipapo black bands (mourning paint)` | `Lâmina de Obsidiana — a short blade of glossy black volcanic glass with a wooden handle wrapped in cord` | `tucked into the belt at the right hip` |
| Animais (`animals`) | `jaguar rosette spots in jenipapo blue-black over urucum red streaks on the shoulders, back and thighs` | `Garra de Osso — a pair of hand-worn claws made of three curved bone blades lashed to a leather grip` | `worn on both hands, held close to the body` |

> As 5 armas iniciais das fichas são as Empunhaduras oficiais (L2 aprovado; catálogo v1.5 e `GDD_DICIONARIO.md` §7 atualizados).

### `attack` e `cast` por caminho

Use o modelo §4.2. O quadro de impacto está indicado; diga isso no prompt (`"frame 4 is the impact frame, with the widest extension"`).

| Caminho | `attack` (6 quadros, impacto no 4) | `cast` (6 quadros, impacto no 4) |
|---|---|---|
| Pedra | `Two-handed overhead club smash: draws the club from his back, raises it high, slams it down in front of him, the head hits the ground on frame 4, recovers.` | `Stamps the right foot hard: crouches, lifts the knee high, stomps down on frame 4 with both arms spread for balance, holds, rises.` |
| Estações | `Wide horizontal staff sweep: draws the staff, winds back, sweeps it in a wide arc in front of him on frame 4, follows through, returns.` | `Raises the staff with both hands above the head, the feathers flutter as if in a strong wind, points the staff forward on frame 4, lowers it.` |
| Flora | `Blowgun shot: draws the blowgun, brings it to the lips, aims along it, cheeks puff and the shot is fired on frame 4, lowers it slightly.` | `Throws a burst of thorns: reaches into the hip quiver, pulls back, flings the arm forward on frame 4 with fingers spread, recovers.` |
| Mortos | `Fast backhand slash: draws the obsidian blade, low crouch, lunges and slashes on frame 4, blade fully extended, pulls back to guard.` | `Crouches and pulls an invisible veil over himself with one arm sweeping across the body on frame 4, head lowered, then freezes in a hunched stealth pose.` |
| Animais | `Double claw swipe: crouches, springs forward, right claw swipe on frame 3 and left claw swipe on frame 4, lands low.` | `Pounce: crouches low like a big cat, coils, leaps forward with both claws out on frame 4, lands on all fours, rises.` |

---

## 4. Checklist de aceite (Portão 3)

- [ ] O Amuleto de Osso-e-Cipó está visível nas 5 direções.
- [ ] Pés na mesma linha de base em todos os quadros; pivô `(0.5, 1.0)`.
- [ ] A arma aparece **só** em `attack`/`cast` e nas referências de caminho (nas costas ou na cintura).
- [ ] Paleta da base ≤ 32 cores; as variantes mudam só a pintura e a arma.
- [ ] `.json` com `view_pitch_deg: 40`, `directions: 8`, `world_height_m: 1.75` e o `impact` marcado.
