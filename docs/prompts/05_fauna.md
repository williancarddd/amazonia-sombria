# 05 — Fauna Ambiente (`fauna_amazon_ambient`)

- **Destino:** `Content/Sprites/Fauna/<species>_sheet.png` + `.json` (uma folha por espécie)
- **Papel:** animais **não hostis**, para dar vida à mata e sinalizar tensão: urubus sobre corpos, coruja na Boca da Noite. Vaga-lumes são partículas (`07_vfx.md`).
- **Estilo:** animais **naturais e saudáveis**, sem corrupção (a versão corrompida da onça é a Fera-Torta). Proporções reais, leitura clara de silhueta.
- **Corte de custo:** fauna usa **4 direções** (S, E, N) ou 1, e poucas animações.

---

## 1. Onça-pintada (`fauna_jaguar`)

- **Célula:** 128 × 128 · 4 direções · `idle` 4 · `walk` 6 · `flee` 6

```text
Character: a healthy, powerful adult jaguar (onça-pintada), golden-yellow fur with crisp black rosettes, muscular shoulders, heavy head, calm amber eyes. Natural, majestic and quiet, not aggressive.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Sitting alert, tail tip flicks, ears turn.` |
| `walk` | `Slow, silent, heavy-shouldered prowl.` |
| `flee` | `Turns and bounds away in long leaps.` |

## 2. Harpia (`fauna_harpy_eagle`)

- **Célula:** 128 × 128 · **1 direção**, vista de cima (passa voando sobre a copa; o jogo gira o sprite na direção do voo) · `glide` 4 (loop) · `flap` 6 (loop) · e, opcional, `perched` 4 (4 direções)

```text
Character: a harpy eagle in flight seen from above at the 40-degree camera, huge broad wings fully spread, slate-grey back and wings with dark barring, pale head with a split crest of feathers, wings pointing left and right, flying toward the top of the image.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `glide` | `Wings spread, only the wingtip feathers flex slightly.` |
| `flap` | `One full powerful wing beat cycle.` |

## 3. Urubu-rei (`fauna_king_vulture`)

- **Célula:** 128 × 128 · `circle` 4 (1 direção, de cima, como a harpia) · `perched_feed` 4 (4 direções) · `takeoff` 6 (1 direção, S)

```text
Character: a king vulture, white and cream body with black flight feathers, bare head and neck with vivid orange, red and purple wrinkled skin, a fleshy orange caruncle on the beak. Seen from the 40-degree camera.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `circle` | `Soaring with wings spread, seen from above, slight tilt of the wings as it circles.` |
| `perched_feed` | `Standing on the ground, head dips down and pulls up, as if picking at something (do not draw any remains).` |
| `takeoff` | `Hops twice and launches into the air with heavy wing beats.` |

## 4. Coruja-rasga-mortalha (`fauna_barn_owl`)

- **Célula:** 64 × 64 · 1 direção (S, empoleirada) · `idle` 4 · `head_turn` 4 · `fly_away` 6

```text
Character: a barn owl (coruja-rasga-mortalha) perched, pale heart-shaped white face, dark eyes, golden-buff and grey back, white chest. Eerie, quiet, omen-like.
```

| Animação | `{MOTION_DESCRIPTION}` |
|---|---|
| `idle` | `Perched, slow blink, feathers ruffle slightly.` |
| `head_turn` | `Head rotates slowly to look straight at the viewer and holds.` |
| `fly_away` | `Spreads pale wings and flies off silently toward the top of the image.` |

---

## Checklist de aceite

- [ ] Animais naturais, sem traço de corrupção.
- [ ] Sprites de voo 1 direção apontam para o **alto da imagem** (o jogo rotaciona).
- [ ] `.json` com `directions` correto por animação e `view_pitch_deg: 40`.
