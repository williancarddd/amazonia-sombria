# 08 — Ícones de Itens, Ferramentas, Equipamentos, Missão e Habilidades

- **Destino:** `Content/UI/Icons/...` (caminhos por grupo abaixo)
- **Bloco de estilo:** §1.1 com a substituição §1.2 (vista frontal)
- **Tamanho final:** 64 × 64 (emblemas: 128 × 128). Gere grande e reduza com vizinho mais próximo.
- **Lote:** use o mesmo modelo de grade de `06`, **um grupo por imagem**, para manter a coerência de luz e paleta.

```text
ICON SET: {N} separate square game inventory icons in one image, arranged in a grid with empty space between them. Each icon: one object centered, filling about 80% of its square, front view with a slight tilt, bold readable silhouette, 1-pixel dark outline, strong contrast so it reads at 64x64 pixels. No frame, no background panel, no text. Items, in order: {LIST}
```

---

## 1. Consumíveis e economia (`ico_consumables_economy`) — `Items/consumables_sheet.png`

```text
Items, in order:
1) Âmbar: a small rough nugget of translucent golden-orange fossil resin with a tiny trapped leaf inside, warm inner glow.
2) Extrato de Sangue-de-Dragão: a small round gourd flask stoppered with a wooden plug and fiber cord, filled with thick dark-red sap that drips down the side.
3) Caldo de Guaraná: a small clay cup or bottle with a red-and-black guaraná fruit painted on it, a vivid red-orange liquid at the rim.
4) Pergaminho de Benzedura: a rolled strip of pale bark cloth tied with red cord, with a small sprig of leaves tucked into the knot.
5) Pergaminho das Cinzas: a rolled strip of pale bark cloth tied with dark red cord, with a small pale ember and subtle charcoal ash emerging from the knot.
6) Cipó de Timbó (override_timbo_vine.png): a coiled bundle of twisted dark olive-green poisonous liana vine with small thorns and pale-green sap droplets.
```

## 2. Ferramentas (`ico_tools`) — `Tools/tools_sheet.png`

```text
Items, in order:
1) Cabaça de Fumaça: a small dry gourd sealed with wax, with faint grey-green spore smoke seeping out of a crack.
2) Lanterna de Copaíba: a hand lantern made of a woven fiber cage around a clay bowl of burning copaíba resin, warm amber flame.
3) Amuleto da Rasgadura: a heavy key-like amulet of fused bone and dark stone, with a thin crack running through it that leaks a faint pale-orange light.
```

## 3. Equipamentos (`ico_equipment`) — `Items/equipment_sheet.png` [ver L2]

Gere em **2 estados** por item: normal e **degradado** (durabilidade 0, D12). O degradado tem o mesmo desenho, com rachaduras, cor desbotada e partes faltando.

```text
Items, in order:
Empunhaduras: 1) Bordoana de Itaúba — heavy dark wooden war club with a flat paddle head. 2) Cajado de Tormenta — tall driftwood staff topped with vine, river stones and grey feathers. 3) Zarabatana de Tucum — long slim dark palm blowgun wrapped with cord. 4) Lâmina de Obsidiana — short glossy black volcanic glass blade with a cord-wrapped wooden handle. 5) Garra de Osso — three curved bone blades lashed to a leather hand grip. 13) Malho de Basalto (override_basalt_maul.png) — heavy dark volcanic basalt stone hammer head lashed with cord to a hardwood handle. 14) Lança dos Antigos (override_ancients_spear.png) — ancient relic spear with carved stone-and-bone spearhead, worn gold carvings, cord lashing and dark feathers. 16) Cajado do Igapó (override_igapo_staff.png) — dark waterlogged root staff cradling a turquoise river crystal with vine wrap and heron feathers. 17) Zarabatana de Paxiúba (override_paxiuba_blowgun.png) — longer dark paxiúba palm blowgun with urucum-red cord bindings and carved bone muzzle ring. 18) Adaga de Cinza-Fria (override_cold_ash_blade.png) — ash-forged ritual blade with bone crossguard and obsidian spine. 19) Garras de Harpia (override_harpia_claws.png) — three fanned harpy-eagle talon blades lashed to a dark leather knuckle grip with harpy feathers. 20) Cajado-Espinho dos Antigos (override_ancients_rod.png) — ancient relic ranged rod with gold bands, bone crescent crown and glowing amber shard.
Vestes: 6) Manto de Fibra — folded cloak of woven palm fiber. 7) Couraça de Couro-de-Jacaré — chest armor of dark caiman leather plates. 8) Capa de Folha-Seca — short cape of overlapping dry leaves. 15) Manto da Tormenta (override_igapo_storm_mantle.png) — folded cloak of deep storm-blue woven palm fibers layered with dark oiled river leaves and storm-grey feather trim.
Talismãs: 9) Dente de Onça — a jaguar fang on a cord. 10) Pedra de Rio — a smooth polished river stone with a carved spiral. 11) Semente de Samaúma — a large seed pod with white silky fibers. 12) Pluma de Harpia — a single grey-and-black barred harpy feather.
```

Depois, numa segunda mensagem (ou via `override_<id>_broken.png` para os 3 itens adicionais):

```text
Now draw the same 12 icons in their BROKEN state, in the same grid and order: same object and silhouette, but cracked, chipped, faded colors, frayed fibers and loose cords. Still clearly the same item.
```

## 4. Itens de missão (`ico_quest_clues`) — `Items/quest_items_sheet.png`

```text
Items, in order:
1) Amuleto de Osso-e-Cipó (new): a small carved bone pendant tied with fresh green vine on a cord.
2) Old Amuleto de Osso-e-Cipó: the same pendant, but cracked, yellowed and dark with age, the vine rotten.
3) Colar de Yara: a simple cord necklace of small red and black seeds with one carved wooden pendant.
4) Rastro de Medo — claw marks: four parallel claw gouges as a symbol.
5) Rastro de Medo — voice echo: a stylized open mouth made of pale mist.
6) Rastro de Medo — abandoned weapons: three weapons stuck in mud, as a symbol.
7) Rastro de Medo — hollow tree of amulets: a dead tree silhouette hung with many tiny amulets.
8) Pertences dos Caçadores (override_hunter_tracks_bundle.png): a torn dark leather-and-cloth hunting bundle tied with frayed cord, with a broken arrow shaft and a small bone charm protruding.
```

---

## 5. Emblemas dos 5 elementos (`ico_element_emblems`) — `Skills/element_emblems.png` · 128 × 128

Usados na **Escolha do Caminho**. Símbolos **originais**, de linhas simples, em estilo de pintura corporal (não copie grafismos reais de nenhum povo).

```text
ICON SET: 5 separate round emblems in one image, each a bold, simple original symbol drawn like body-paint linework in jenipapo blue-black on a disc of colored clay, 1-pixel outline, readable at 128x128. Items, in order:
1) Pedra: stacked angular blocks forming a mountain with a crack — on an ochre clay disc.
2) Estações: a circle split into four wavy segments (flood, ebb, dry sun, storm lightning) — on a grey-blue clay disc.
3) Flora: a thorny vine curling into a spiral with a single seed at the center — on a green clay disc.
4) Mortos: a closed eye with three falling lines of ash beneath it — on an ash-grey clay disc.
5) Animais: a jaguar rosette pattern formed around a single claw mark — on an urucum red clay disc.
```

## 6. Habilidades (`ico_skill_tree`) — `Skills/skills_sheet.png` · 64 × 64

Fundo do ícone: um disco na cor do elemento (para leitura rápida na barra).

```text
ICON SET: {N} square skill icons, each a single bold symbol on a round disc of {ELEMENT_COLOR} clay, readable at 64x64. Items, in order: {LIST}
```

| Elemento (`{ELEMENT_COLOR}`) | `{LIST}` |
|---|---|
| Pedra (`ochre`) | `1) Pisada de Basalto — a bare foot stomping with a ring of cracks. 2) Fenda da Serra — a long jagged fissure in rock. 3) Casca de Rocha — a human chest covered by stone plates.` |
| Estações (`grey-blue`) | `1) Atoleiro da Cheia — feet sinking in a mud pool. 2) Redemoinho de Vazante — a water whirlwind. 3) Estalo de Tormenta — a forked lightning bolt.` |
| Flora (`green`) | `1) Rajada de Espinhos — three thorns flying in a fan. 2) Dardo de Timbó — a dart dripping green poison. 3) Semente-Estalo — a bursting seed pod.` |
| Mortos (`ash-grey`) | `1) Véu de Cinza — a hooded silhouette fading into ash. 2) Lâmina do Sussurro — a black blade with a thin white slash. 3) Marca do Túmulo — a ring sigil over a skull.` |
| Animais (`urucum red`) | `1) Bote da Onça — a jaguar leaping with claws out. 2) Esquiva de Serpente — an S-shaped snake trail. 3) Rasante de Harpia — a diving harpy eagle.` |

> **L9 (concluído):** todas as 85 habilidades (5 classes × 15 nós da árvore + 5 Dádivas de Vila + 5 Maestrias) possuem ícones próprios gerados em `content-src/art/icons/raw/skills.png` e `skills_*_{a,b}.png` e empacotados em `Content/UI/Icons/Skills/skills_sheet.png` (grade 17×5).

---

## Checklist de aceite

- [ ] Todos legíveis em 64 × 64 (teste reduzindo antes de aprovar).
- [ ] Equipamentos: par normal e degradado alinhado pixel a pixel.
- [ ] Sem texto nos ícones; os nomes vêm de `pt-BR.json` e do banco.
