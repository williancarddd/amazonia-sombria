# 12 — Ilustrações Animadas do Prólogo (`ui_prologue_scenes`)

- **Destino:** `Content/UI/Prologue/` — `prologue_1_house.png`, `prologue_2_igarape.png`, `prologue_3_trail.png` (1536 × 864, opacas) + `prologue_scenes.json`
- **Roteiro:** `GDD_ROTEIRO_MISSOES.md`, Prólogo — *A Boca da Noite* (3 telas). Uma ilustração por tela.
- **Decisões aprovadas (25/11/2026):** Yara aparece serena, **sempre de frente** (uma forma do chefe da M8 é "Yara de costas que se vira e não tem rosto"); Kauê aparece pequeno, em **luz morna**, com cara de mentor confiável (README §5: a forma normal nunca pode parecer vilã).

> **Arte estática, vida por código.** O jogo faz o empurrão lento de câmera, a luz de lamparina na porta e na janela, a Bruma-Fria, os vaga-lumes e a ambiência — inclusive o **Canto do Silêncio**: na tela 2 os pássaros e grilos cortam de uma vez e só depois de 2,5 s entram o igarapé e o vento. **Não pinte** chamas, vaga-lumes, olhos ou luzes sobrenaturais.

---

## 1. Bloco de estilo e enquadramento

```text
STYLE GUIDE — Medium: detailed high-resolution pixel art illustration for a game cutscene. Crisp, hard-edged pixels, no blur, no painterly brush strokes, limited palette, shading in 3 to 4 clear steps. World and mood: dark, serious Amazon-rainforest folklore with slow-burning cosmic horror. Earthy colors: deep forest greens, wet mud browns, ochre clay, urucum red, jenipapo blue-black, warm amber. People are fictional characters inspired by Amazonian rainforest cultures, drawn respectfully and realistically grounded — no caricature, no generic tribal costume, no copy of sacred regalia of any real people.
Framing: landscape 16:9 cutscene shot, flat 2D, slightly elevated wide view. Keep all important content inside the central band between y = 80 and y = 944 (the top and bottom 80 pixels will be cropped). Keep the main subjects in the upper two thirds; the lower third must be calm, darker and simple, because a text caption will be overlaid there.
Output: no text, no letters, no logo, no UI, no frame, no watermark. No monsters, no glowing eyes, no supernatural lights, no fire flames, no fireflies.
```

Gerar em **1536 × 1024** e recortar com `python3 tools/pack_prologue_scenes.py` (tira 80 px em cima e embaixo). A legenda do jogo ocupa o terço inferior, sobre um degradê escuro.

---

## 2. Cenas (`SCENE:` depois do bloco de estilo)

### Tela 1 — *"Restávamos eu, minha mãe Yara e a Mata-Mãe."*

```text
"A Boca da Noite" — dusk at a humble house on the edge of the Amazon rainforest. A small wooden house with a thick palm-thatch roof, raised on short stilts, at the left-center of the image, with warm amber light glowing from its open doorway and a small window. On the narrow porch, a woman in her late thirties sits weaving a basket: gentle and strong, long straight black hair loosely tied, warm dark eyes, faint jenipapo line paint on the cheekbones, a simple cord necklace of small red and black seeds with one carved wooden pendant; she is seen in a three-quarter FRONT view, facing the viewer, serene, with a soft tired smile (never seen from behind). Sitting on the porch steps beside her, a quiet boy of about 16 with straight black chin-length hair, a short woven palm-fiber wrap skirt, a band of undyed bark cloth across his chest and a small woven side bag, also in three-quarter front view. A round clay water jar stands by the door. Behind the house, the dark wall of the rainforest; above, a dusk sky fading from deep orange near the horizon to violet and blue-green, the first stars appearing. Both people are small in the frame. Peaceful and nostalgic, but the forest shadows are already long.
```

### Tela 2 — *"Na noite em que a mata calou…"*

```text
"The night the forest went silent" — a narrow forest stream (igarapé) at night. Black still water reflects a pale cold moon partly hidden by clouds. A cold, pale, low mist creeps over the water and across the muddy bank. In the middle of the image, on the wet mud of the bank, a round clay water jar lies on its side, shattered into a few large shards, its water spilled into the mud. Beside it, unsettling marks in the mud that belong to no known animal: long dragging grooves and irregular, too-long imprints leading toward the water. No creature is visible, no eyes, no lights, no blood. Dark tangled trees and roots lean over the stream on both sides; the forest is utterly still. Cold palette: blue-black, grey-green, pale mist, with the clay jar as the only warm color.
```

### Tela 3 — *"Três dias depois, o Velho da Clareira me encontrou na trilha…"*

```text
"Three days later" — a narrow forest trail at dawn. Soft golden morning light filters through mist between tall trunks and hanging lianas. On the left, a boy of about 16 (straight black chin-length hair, short woven palm-fiber wrap skirt, band of undyed bark cloth across his chest, small woven side bag, barefoot) sits exhausted on a big tree root, dirty and tired, in a three-quarter front view. Far along the trail, small in the frame, an elderly but tall forest elder walks calmly toward him: weathered dark-brown skin, long grey-white hair over the shoulders, short grey beard, kind and patient face lit by the warm dawn light, a long dark-brown hooded mantle of woven bark fiber with the hood up, leaning on a tall walking staff of very dark polished wood, a few small bone-and-vine amulets on his belt. He looks like a trustworthy, gentle teacher arriving to help: no dark silhouette, no face hidden in shadow, no glowing eyes, nothing sinister. Hopeful but solemn mood, warm light against cool mist.
```

---

## 3. Conferência

- [ ] Yara de frente ou 3/4 de frente, serena, com o colar de sementes de `09_portraits.md`; **nunca de costas**.
- [ ] O cântaro da tela 1 é o mesmo que aparece quebrado na tela 2.
- [ ] Tela 2 sem criatura, olhos, luzes ou sangue — só as marcas.
- [ ] Kauê com rosto bondoso iluminado, sem sombra no rosto, cicatriz invisível.
- [ ] O Calado com a aparência da referência (`01_protagonist.md`): só linhas finas de jenipapo nos antebraços e canelas.
- [ ] Terço inferior calmo e escuro (legenda).
- [ ] Depois de recortar, ajustar no `prologue_scenes.json` as luzes (`lights`: porta, janela, reflexo) para as coordenadas da arte.
