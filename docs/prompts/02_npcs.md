# 02 — Moradores Nomeados: Kauê, Guardiões e Mascate

- **Destino:** `Content/Sprites/Characters/master_kaue_sheet.png` e `Content/Sprites/Characters/VillageNpcs/<npc_id>_sheet.png` (+ `.json`). IDs seguem o padrão de `npcs.id` no `database_schema.sql` (`master_kaue`, `shaman_jaguara`, `merchant_tupiara`); os outros quatro foram aprovados (L11, D18) e estão no `GDD_DICIONARIO.md` §12
- **Célula:** 128 × 128 · **4 direções** (desenhar S, E, N; `W` por espelhamento) · animações `idle` (4, loop) e `talk` (4, loop)
- **Fonte:** elenco em `GDD_ROTEIRO_MISSOES.md` e a coluna "Visual" do `GDD_ESQUELETO.md` Bloco 2

> **L11 aprovado (D18):** Pajé Jaguara é um homem adulto (~40 anos) e Mascate Tupiara um homem de meia-idade (`GDD_ESQUELETO.md` Bloco 2).

**Fluxo:** bloco de estilo §1.1 → folha de referência (modelo §4.1 com **3 vistas**) → `idle` e `talk` em S, E e N (modelo §4.2).

---

## 1. Ancião Kauê — forma normal (`char_master_kaue`)

> ⚠️ **Twist:** aqui ele é o **mentor confiável**. Calmo, sábio, paternal. Proibido: olhos brilhando, sorriso cruel, sombras exageradas no rosto, cores doentias. A cicatriz existe, mas fica quase escondida pela borda do capuz (ela é "revelada" pela luz da Lanterna na M6, então não pode chamar atenção).

```text
Character: Ancião Kauê, an elderly but tall and imposing forest elder and mentor, about 1.85 m, upright posture despite his age. Weathered dark-brown skin, long grey-white hair falling over the shoulders, short grey beard, calm, wise, kind and patient expression. He wears a long, heavy dark-brown hooded mantle of woven bark fiber, hood up, with the edge of the hood partly shadowing the right side of his forehead; under the hood edge there is only a faint, barely visible old scar on the right temple. Simple cotton tunic underneath, cord belt, leather sandals. He holds a tall walking staff of very dark itaúba wood, polished by years of use, in his right hand. A few small bone-and-vine amulets hang from his belt. Overall impression: a trustworthy, gentle teacher.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Slow, calm breathing, both hands resting on the staff, a slight sway of the mantle, occasional slow blink.` |
| `talk` | `Speaks calmly: slight nod, the free left hand opens in a slow explaining gesture and returns, the staff stays planted.` |

---

## 2. Pajé Jaguara — vila dos Animais (`shaman_jaguara`)

```text
Character: Pajé Jaguara, the leader of the hunters' village of the jaguar, an adult man in his forties, strong and lean, sharp hunter's eyes, alert and dry expression. Jaguar-rosette body paint in jenipapo blue-black over urucum red on the shoulders, arms and face. A jaguar-tooth necklace, a short wrap of dark leather at the waist, woven armbands. He holds a short hunting spear with a dark wooden shaft and a bone point, tip pointing up.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Restless hunter stance: weight shifts from foot to foot, head turns slightly as if listening to the forest, spear held upright.` |
| `talk` | `Short, dry gestures: chin lifts, he points once with the spear tip and returns it upright.` |

## 3. Guardiã Araçá — Vila dos Espinhos (`guardian_araca`)

```text
Character: Guardiã Araçá, the young adult woman who leads the thorn village, slim and agile, suspicious, narrowed eyes, low guarded posture. She wears a hooded short cape made of overlapping green and dry leaves stitched with vine, a fiber wrap top and skirt, leaf-vein body paint on the arms. A long, slim blowgun rests on her shoulder and a small dart quiver hangs at her hip.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Crouched, watchful stance: glances left and right, fingers tap the blowgun, cape leaves rustle.` |
| `talk` | `Speaks low and fast: leans slightly forward, a quick hand gesture near the face as if asking for silence.` |

## 4. Ancião Itajubá — Pedreira das Águas (`elder_itajuba`)

```text
Character: Ancião Itajubá, an old stone-village elder, short and broad, deeply lined face marked by age, white cropped hair, heavy eyebrows, tired but honest eyes. He wears a thick cloak of rough grey fiber dusted with ochre clay and a band of river stones across the chest. He leans on a heavy staff whose top is a rough stone lashed with cord.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Heavy, slow breathing, leaning on the stone staff, a small tremble in the hand.` |
| `talk` | `Raspy storyteller gestures: lifts the free hand slowly as if recalling an old tale, shakes the head slightly, lowers the hand.` |

## 5. Xamã Iaraçaba — Igapó das Estações (`shaman_iaracaba`)

```text
Character: Xamã Iaraçaba, a solemn adult woman shaman of the flooded-forest village, tall and serene, long black hair wet and heavy. She wears a long damp mantle of dark blue-green woven fiber with dripping edges, wavy rain-line body paint on the arms, and a prominent necklace of large amber resin beads. Bare feet, ankles muddy.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Calm, rhythmic breathing; water drips from the mantle edges; hands folded in front.` |
| `talk` | `Slow, cadenced gestures like falling rain: both hands open and lower gently, head tilts.` |

## 6. Guardião Moacir — Borda dos Antigos (`guardian_moacir`)

```text
Character: Guardião Moacir, the quiet guardian of the village of the dead, a lean middle-aged man, serene and almost sorrowful expression, eyes half closed. He wears a long, loose robe of ash-grey cloth, ash and white clay on the face and forearms (mourning paint), and holds a slender staff carved from pale bone with small hanging seed rattles.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Almost motionless, very slow breathing, the seed rattles sway slightly.` |
| `talk` | `Whispering: leans the head forward slightly, one hand rises a little with open palm, then returns.` |

## 7. Mascate Tupiara — Cabanas de Troca (`merchant_tupiara`)

```text
Character: Mascate Tupiara, a practical middle-aged traveling forest trader, stocky, quick eyes, grumpy but not unfriendly expression. He carries a huge woven backpack basket overflowing with bundles, gourds, small clay jars and two small hanging resin lanterns; glass-like amber bottles and pouches hang from his belt. Patched fiber tunic, straw-colored headband.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Shifts the heavy basket on the back, adjusts a strap, the hanging lanterns swing.` |
| `talk` | `Practical haggling gesture: holds up a small bottle, shakes it once, then gestures with the thumb toward the basket.` |

## 8. Coletor da Vila dos Espinhos — aliado de escolta da M3 (`thorn_collector`)

```text
Character: an unnamed elderly male villager, around 60–70 years old, who gathers forest plants and fruits for the Thorn Village. Upright posture, weathered but healthy appearance, simple practical woven-fiber clothes in vivid green, turquoise, ochre and coral accents. He carries a woven gathering basket and a small collecting pouch with a few leaves and gathered fruits visible. No weapon and no distinctive leader's regalia; he should read as an ordinary villager who works in the forest.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Stands upright, breathes gently, adjusts the gathering basket strap and briefly checks the leaves in his pouch.` |
| `talk` | `Speaks with a small open-hand gesture, then rests his hand near the collecting pouch; keep his posture upright and calm.` |
| `walk` | `Four-frame looping walk cycle with alternating foot plants and a small opposing arm swing; keep the torso level, the posture upright and both feet anchored to a consistent ground baseline. The basket and pouch sway gently without bouncing.` |
| `hurt` | `Four-frame recoil from a hit: flinch, clutch the side, regain balance, return upright. Keep feet grounded; no blood or wounds.` |
| `death` | `Four-frame non-looping collapse: stagger, sink to one knee, lower onto the ground, then lie still. Keep the basket attached and the whole body visible.` |

---

## Checklist de aceite

- [ ] Cada morador é reconhecível **só pela silhueta** (capuz e cajado; lança; capa de folhas; cajado de pedra; manto pingando; bastão de osso; cesto enorme).
- [ ] Kauê normal **não** parece vilão (revisão de outra pessoa da equipe).
- [ ] `.json` com `directions: 4`, `view_pitch_deg: 40`.
