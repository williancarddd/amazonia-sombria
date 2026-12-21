# 04 — Chefes: O Eco da Voz, Kauê (Servo) e Anhangá-Vazio

- **Destino:** `Content/Sprites/Bosses/<boss>_sheet.png` + `.json`
- **Atlas:** ≤ 4096 × 4096 px. O Anhangá precisa de **uma folha por fase** (§8.22, RISK-2).
- ⚠️ **Spoiler da M8.** Não compartilhe estas imagens fora da equipe.

---

## 1. O Eco da Voz (`boss_voice_echo`) — mini-chefe M4

- **Célula:** 256 × 256 · ≈ 224 px (3,5 m) · **1 direção** (flutua e é quase simétrico, o que deixa a folha barata)
- **Lore:** primeira projeção física da Entidade. **Não revela** a forma verdadeira: é bruma instável e ilusão. Ecoa a voz de Yara. Ao morrer, vira cinza e um **clarão pálido** foge pela fenda (o clarão é VFX, em `07_vfx.md`).

```text
Create a CHARACTER REFERENCE for a boss sprite, front view only, facing the viewer from the 40-degree top-down camera.

Character: O Eco da Voz, an unstable apparition about 3.5 m tall made of cold, pale grey-blue mist (Bruma-Fria). Its shape keeps almost becoming a woman with long hair and an outstretched hand — a distorted memory of a mother — but the outline is never stable: the face is a blurred, featureless oval, the hair dissolves into drifting fog, the arm is too long and splits into several ghostly hands. Inside the mist, faint shapes of reaching hands and open mouths. No glowing core, no orange light, no cosmic elements. Cold, sad and threatening at the same time.
```

| Animação | Quadros | Loop | `{MOTION_DESCRIPTION}` |
|---|---|---|---|
| `idle` | 6 | sim | `Hovers and breathes; the outline wavers between a woman's silhouette and shapeless fog.` |
| `move` | 6 | sim | `Drifts forward; mist trails behind; hands stretch and contract.` |
| `attack_scream` | 6 | não | `Leans back, the blurred face splits into a wide dark mouth and screams; the mist bursts outward on frame 4.` |
| `summon_illusion` | 6 | não | `Raises the many hands; two smaller copies of its silhouette peel off its sides on frame 4.` |
| `hurt` | 2 | não | `The mist tears apart and snaps back together.` |
| `death` | 8 | não | `The shape collapses inward, turns from mist into falling grey ash, and the ash pile settles; final frame: only ash on the ground.` |

---

## 2. Ancião Kauê — Servo do Ciclo (`boss_master_kaue_phase1`) — chefe final, fase 1

- **Célula:** 160 × 160 · ≈ 118 px · **8 direções**
- **Lore:** mesmo personagem de `02_npcs.md`, agora **revelado**: capuz para trás, cicatriz funda bem visível, calma substituída por fúria fria. Usa **versões corrompidas** dos elementos (ondas de pedra, rajadas de espinhos, recuo em cinzas).
- **Fluxo:** anexe o `reference.png` aprovado de Kauê normal e peça a variante.

```text
Using the attached reference of Ancião Kauê (same face, body, hair, mantle and itaúba staff), create his REVEALED boss version in the same views.

Changes: the hood is thrown back, showing the deep, old scar across the right temple clearly. The calm, kind expression is gone, replaced by cold fury: jaw clenched, eyes hard. The dark mantle is torn at the edges and dusted with grey ash. His bone-and-vine amulets now hang from the staff like trophies. A faint pale-orange light flickers deep in the cracks of the staff wood. Posture: upright, aggressive, staff held with both hands.
```

| Animação | Quadros | Loop | `{MOTION_DESCRIPTION}` |
|---|---|---|---|
| `idle` | 4 | sim | `Combat stance, staff held diagonally, mantle swaying, heavy breathing through the nose.` |
| `walk` | 6 | sim | `Slow, deliberate, menacing walk, staff tapping the ground.` |
| `attack_stone_wave` | 6 | não | `Raises the staff high and drives its end into the ground on frame 4, body leaning into the blow.` |
| `attack_thorn_burst` | 6 | não | `Swings the staff in a wide arc and thrusts the free hand forward with fingers spread on frame 4.` |
| `retreat_ash` | 6 | não | `Crouches, sweeps the mantle around himself on frame 3, the body breaks into ash from the feet up on frame 5, frame 6 almost gone.` |
| `hurt` | 2 | não | `Staggers back, staff raised defensively.` |
| `kneel_beg` | 6 | não | `Falls to his knees, drops the staff, raises both trembling hands upward, pleading; final frame holds that pose (the death beam and disintegration are VFX).` |

---

## 3. Anhangá-Vazio / As Luzes Mortas (`boss_void_anhanga`) — chefe final, fase 2

- **Célula:** 512 × 512 (1 direção para massa, transição e núcleo 2B) e 384 × 384 a 48 px/m (**4 direções**: `s`, `e`, `n` + espelhamento oeste para `void_anhanga_2a_forms_sheet`) · **4 folhas** (V106: nenhuma passa de 4096 px de lado): `void_anhanga_2a_sheet` (massa, morfoses e quebra), `void_anhanga_2a_forms_sheet` (as três formas de medo em 4 direções), `void_anhanga_transition_sheet`, `void_anhanga_2b_sheet`. Os quadros brutos vêm em grade (linhas × colunas), não em uma fileira, e o empacotador (`tools/pack_boss_sheets.py anhanga`) os recorta
- **Lore:** ser cósmico do Além-Céu que se transforma no maior medo de quem o vê. Forma verdadeira: **luzes alaranjadas/pálidas incompreensíveis** que paralisam quem olha. Nunca use o termo em inglês de outra obra (ver README §5).

### 3.1 Etapa 2A — Metamorfose do Medo [PRODUZIDO EM SPRITE — V106, D18]

As formas estão registradas no `GDD_ROTEIRO_MISSOES.md` (M8, Etapa 2A): **uma forma-base metamórfica** + **3 formas de medo**:

- **A. Fera de raízes:** uma onça gigantesca feita de raízes e sombra (medo da mata).
- **B. A mãe que não é a mãe:** uma figura alta de Yara de costas, que se vira e não tem rosto (medo de perder a mãe).
- **C. O homem de manto:** uma silhueta enorme de capuz com dezenas de amuletos pendurados (medo da traição).

```text
Create a BOSS REFERENCE, front view facing the viewer from the 40-degree top-down camera, very large creature about 8 m tall.

Character: Anhangá-Vazio in its shifting stage — a towering, writhing mass of dark roots, black mud, wet bark and cold mist, constantly trying to take a shape from the viewer's worst fear. Its surface ripples with half-formed faces, claws and reaching hands. Deep inside the cracks, only the faintest hint of pale-orange light leaks out (do not show the core yet). Overwhelming, organic and wrong.
```

| Animação | Quadros | Loop | `{MOTION_DESCRIPTION}` |
|---|---|---|---|
| `idle_mass` | 6 | sim | `The mass heaves and ripples, faces surface and sink back.` |
| `morph_to_form_{A/B/C}` | 8 | não | `The mass pulls together and rises into {FORM_DESCRIPTION}, fully formed on the last frame.` |
| `form_{A/B/C}_attack` | 6 | não | `{FORM} strikes toward the viewer on frame 4.` |
| `form_break` | 6 | não | `The form cracks under light, pieces fall away and it melts back into the shapeless mass.` |

### 3.2 Transição — a casca se abre (`void_anhanga_transition_sheet`)

```text
Using the attached Anhangá-Vazio reference, draw an 8-frame one-shot animation in a single row: the mass of roots and mud splits open vertically down the middle like a cracking shell; blinding pale-orange and pale-white light pours out of the gap, growing on each frame; on the last frame the shell halves are pulled wide open and the light inside is fully exposed.
```

### 3.3 Etapa 2B — Forma Verdadeira (`void_anhanga_2b_sheet`)

```text
Create a BOSS REFERENCE, front view, about 8 m tall.

Character: the true form of the entity — the broken shell of roots and bark hangs open like two dead wings, and in the center floats a cluster of incomprehensible lights: several slowly orbiting spheres of pale-orange and sickly pale-white light, connected by thin bright filaments, the light is so intense that the shapes are hard to read. Around it, the air seems to bend. Beautiful and horrifying. Keep the light shapes simple and readable in pixel art: concentric rings of 3 to 4 brightness steps.
```

| Animação | Quadros | Loop | `{MOTION_DESCRIPTION}` |
|---|---|---|---|
| `idle_core` | 8 | sim | `The light spheres orbit slowly and pulse; the filaments flicker.` |
| `attack_beam_charge` | 6 | não | `All spheres gather into one point and glow brighter on each frame.` |
| `attack_orbs` | 6 | não | `The spheres scatter outward from the core on frame 4.` |
| `hurt_core` | 2 | não | `The lights dim and flicker violently.` |
| `implode` | 10 | não | `The spheres collapse into each other, the light shrinks to a single point and goes out in silence; the shell falls; last frame almost empty, only dark falling fragments.` |

---

## Checklist de aceite

- [ ] O Eco da Voz **não** tem luz laranja nem núcleo.
- [ ] Kauê chefe é reconhecivelmente o mesmo homem da forma normal (cajado, cabelo, manto).
- [ ] Anhangá: cada folha ≤ 4096 × 4096 px; as luzes em anéis de 3–4 tons (o brilho extra vem do passe `Additive`/VFX).
- [ ] Formas da 2A conferidas com o `GDD_ROTEIRO_MISSOES.md` (M8).
