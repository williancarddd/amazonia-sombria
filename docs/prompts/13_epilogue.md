# 13 — Ilustrações do Epílogo (`ui_epilogue_scenes`)

- **Destino:** `Content/UI/Epilogue/` — `epilogue_1_crater.png`, `epilogue_2_sunrise.png`, `epilogue_3_fissure.png` (1536 × 864, opacas)
- **Roteiro:** `GDD_ROTEIRO_MISSOES.md`, *Epílogo — O Nascer de Kuaracy* (3 cenas curtas). Uma ilustração por cartão da `EpilogueScene`.
- **Arte com spoiler (README §5):** mostra o fim da história. Só com OK explícito do dono; fica fora de material público até o lançamento.
- **Mesma técnica do Prólogo (D18):** Codex `image_generation`, arte crua em `content-src/art/epilogue/raw/`, recorte por `tools/pack_epilogue_scenes.py` (copia de `pack_prologue_scenes.py`: 1536×1024 → tira 80 px em cima e embaixo).
- **Referências anexadas (`-i`):** `content-src/art/prologue/raw/scene_3_trail.png` (o Calado, mesmo desenho, roupa e proporção) e `content-src/art/prologue/raw/scene_1_house.png` (o colar de sementes com pingente de madeira; o estilo geral). Frase obrigatória: "keep the boy's design, clothes and the pixel-art style identical to the references".

> **Arte estática, vida por código.** O jogo faz o empurrão lento de câmera, a bruma se dissipando, o brilho do sol e a **faísca do cartão 3**. **Não pinte** chamas, luzes sobrenaturais, olhos, brilho na fenda, a faísca nem criaturas.

---

## 1. Bloco de estilo e enquadramento

Copiar literalmente o bloco da §1 de `12_prologue.md` (pixel art, 16:9, faixa central y = 80..944, terço inferior calmo e escuro para a legenda, sem texto, sem monstros, sem olhos brilhantes, sem luzes sobrenaturais, sem chamas, sem vaga-lumes).

---

## 2. Cenas (`SCENE:` depois do bloco de estilo)

### Cartão 1 — *"As Luzes Mortas se apagaram sem um único som…"*

```text
"The lights have gone out" — the vitrified prehistoric crater at the bottom of the Amazon rainforest, seen from a slightly elevated wide view just after the fight is over. A huge bowl of black glassy melted rock with smooth, wet-looking rims and long radial cracks; at its center a deep jagged fissure, now completely dark and empty. In the foreground on the rock, small and seen from behind and slightly from the side, the quiet boy stands alone, holding a small unlit copaiba-resin lantern at his side, head lowered, utterly still. Thin pale cold mist is thinning and drifting up and away from the crater floor, leaving the air clear. Dry grey dead roots and bare hollow trunks ring the rim, with a little living green creeping back at the very edge. Cold palette: blue-black, slate grey, pale mist, a faint cold grey-blue dawn at the top of the sky; only a hint of life in the green of the rim. Absolute silence and relief, not triumph. The lower third is dark vitrified rock, calm and simple.
```

### Cartão 2 — *"Kuaracy desceu sobre a cratera…"*

```text
"The first light of Kuaracy" — the same crater at sunrise, the first warm golden sunbeam of the sun (Kuaracy) falling through the canopy opening onto the black glassy rock. In the center-left foreground, resting on the vitrified rock in the warm light, a broken bone-and-vine amulet: a small carved bone charm split in two pieces with its twisted vine cord snapped, clearly readable. Further back, small in the frame, the quiet boy walks up a worn path of the crater slope toward the living green forest at the rim, seen from behind and slightly from the side; he holds his mother's cord necklace of small red and black seeds with one carved wooden pendant against his chest with one hand (the same necklace as in the references). The mist is gone; tall samauma and brazil-nut trees above the rim are lit golden-green, with light shafts between the trunks. Warm palette: honey gold, ochre, deep forest green, the black glass catching warm highlights. Hope, quiet and tired. The lower third is darker, calm rock and shadow.
```

### Cartão 3 — *"…uma única faísca pálida pisca por meio segundo… e se apaga."*

```text
"Deep below" — an extreme-close, nearly black view straight down into the deepest part of the cracked rock under the crater, as if looking far down a narrow fissure in the vitrified stone. Layers of black glassy rock, thin cracks, a few roots of pale petrified wood and dust, getting darker toward the bottom until the lower half is pure black. Nothing is lit, nothing glows, no light source, no eyes, no creature, no faint glow at the bottom: only texture and darkness. Palette: black, very dark blue-grey, a little slate-grey on the nearest rock edges. Calm and ominous, almost empty. The lower third is pure near-black.
```

---

## 3. Conferência

- [ ] O Calado igual à referência (cabelo, tanga de palmeira, faixa de entrecasca, bolsa); **sem rosto de frente**, sempre de costas ou de lado.
- [ ] Cartão 1 sem brilho na fenda, sem criatura; lanterna apagada.
- [ ] Cartão 2: o **amuleto partido** (osso + cipó, duas peças) legível; o colar de sementes igual ao do Prólogo; nenhuma forma sinistra.
- [ ] Cartão 3 sem **nenhuma** luz pintada (a faísca é do código).
- [ ] Terço inferior calmo e escuro (legenda), em todos.
- [ ] Depois de recortar, ajustar o ponto da faísca (coordenadas do fundo da fenda) na `EpilogueScene`.
