# 07 — Efeitos Visuais (VFX)

- **Destino:** `Content/Vfx/<sheet>.png`. Os emissores são definidos em `Content/Vfx/*.json` (§8.26).
- **Bloco de estilo:** §1.3 (fundo **preto** para efeitos de luz/aditivos; **transparente** para fumaça, pedra, espinho, cinza e lama).
- **Vista:** em pé = 3/4 a 40° abaixo do horizonte; no chão = de cima a 90°. Cada linha da tabela diz qual usar.
- **Formato:** uma faixa por efeito, quadros em sequência, célula quadrada. Partículas soltas (poeira, faísca, folha) vão numa **grade de variações**, não em animação: o sistema de partículas anima.
- **Leitura:** as cores de cada elemento precisam ser distinguíveis no meio do combate.

| Elemento | Paleta |
|---|---|
| Pedra | ocre, cinza-basalto, laranja de poeira quente |
| Estações | azul-acinzentado, branco de chuva, amarelo de raio |
| Flora | verde vivo, verde-ácido de timbó, marrom de espinho |
| Mortos | cinza-claro de cinzas, preto azulado, branco frio |
| Animais | âmbar dourado, branco de rastro, vermelho urucum |

**Modelos:**

```text
EFFECT STRIP: {N} frames in a single horizontal row, left to right in time order, equal square cells, effect centered in each cell, nothing crossing into the next cell. View: {VIEW}. Background: {BACKGROUND}. Effect: {DESCRIPTION}
```

```text
PARTICLE SET: {N} small separate particle sprites in a grid with empty space between them, same pixel scale, no animation. Background: {BACKGROUND}. Particles: {DESCRIPTION}
```

---

## 1. Impacto genérico (`vfx_impact_particles`) — `impact_particles_sheet.png`

> É o mais fácil de achar pronto em pacotes CC0 (ex.: Kenney). Gere só se não houver um que combine com o estilo.

| Item | Tipo | Fundo | `{DESCRIPTION}` |
|---|---|---|---|
| Poeira | PARTICLE SET, 6 | transparente | `small puffs of brown forest dust in different sizes and shapes` |
| Faíscas | PARTICLE SET, 6 | preto | `short bright warm-white and orange spark streaks` |
| Folhas rasgadas | PARTICLE SET, 8 | transparente | `torn fragments of green and dry brown leaves, different angles` |
| Estilhaços | PARTICLE SET, 6 | transparente | `small chips of bark and stone` |
| Golpe (*hit flash*) | EFFECT STRIP, 4 · em pé | preto | `a quick star-shaped impact flash that bursts and fades` |

## 2. Os 5 elementos (`vfx_five_elements`) — `elements_vfx_sheet.png`

Um efeito por habilidade-assinatura (`GDD_ESQUELETO` Bloco 3). O visual é **proposta** a partir do nome da habilidade.

| Habilidade | Tipo · quadros · vista | Fundo | `{DESCRIPTION}` |
|---|---|---|---|
| *Pisada de Basalto* | STRIP 6 · chão 90° | transparente | `a circular shockwave of cracking ground: a ring of radial cracks spreads outward from the center, chunks of basalt lift and fall` |
| *Fenda da Serra* | STRIP 6 · chão 90° | transparente | `a straight fissure tears open across the ground from bottom to top of the cell, with jagged rock edges rising along it` |
| *Casca de Rocha* | STRIP 6 · em pé 40° | transparente | `plates of mossy stone assemble around an invisible human-sized body as a protective shell, then hold (last 2 frames loopable)` |
| *Atoleiro da Cheia* | STRIP 6 · chão 90° | transparente | `a spreading pool of thick brown flood mud with slow bubbles and ripples` |
| *Redemoinho de Vazante* | STRIP 6 · em pé 40° | transparente | `a spinning whirlwind of river water, leaves and spray, looping` |
| *Estalo de Tormenta* | STRIP 6 · em pé 40° | preto | `a single forked lightning bolt striking down from the top of the cell to the ground, bright flash on frame 2, fading after` |
| *Rajada de Espinhos* | PARTICLE SET 4 | transparente | `long sharp brown thorn projectiles, pointing right, slight motion streak` |
| *Dardo de Timbó* | PARTICLE SET 3 + STRIP 5 (nuvem) | transparente | `a thin poison dart pointing right with a green fiber tail; then a 5-frame puff of sickly green toxic mist that expands and fades` |
| *Semente-Estalo* | STRIP 6 · em pé 40° | transparente | `a large seed pod swells and bursts, scattering seeds and green fibers outward` |
| *Véu de Cinza* | STRIP 6 · em pé 40° | transparente | `grey ash swirls up from the ground and wraps a human-sized silhouette like a veil, then thins into floating flakes` |
| *Lâmina do Sussurro* | STRIP 4 · em pé 40° | preto | `a thin, cold white-blue crescent slash arc with dark smoky edges` |
| *Marca do Túmulo* | STRIP 6 · em pé 40° | preto | `a small cold-white ring sigil that appears floating above an enemy's head, pulses and stays (last 2 frames loopable)` |
| *Bote da Onça* | STRIP 4 · em pé 40° | preto | `three parallel golden-amber claw slash trails tearing across the cell diagonally` |
| *Esquiva de Serpente* | STRIP 6 · chão 90° | transparente | `a fading S-shaped afterimage trail on the ground, like a snake's path, with faint scales` |
| *Rasante de Harpia* | STRIP 4 · em pé 40° | transparente | `a fast diving streak of wind with a few grey harpy feathers spinning off` |

## 3. Ferramentas, Bruma-Fria e Luzes Mortas (`vfx_tools_and_dead_lights`) — `mist_and_lights_vfx.png`

| Efeito | Tipo · quadros · vista | Fundo | `{DESCRIPTION}` |
|---|---|---|---|
| Cabaça de Fumaça | STRIP 8 · em pé 40° | transparente | `a gourd shatters on the ground on frame 1 and a dense cloud of grey-green spore smoke billows up and spreads, thick enough to hide a person, then slowly thins` |
| Lanterna de Copaíba (halo) | STRIP 4 loop · em pé 40° | preto | `a warm golden-amber circular glow of resin flame light, soft concentric rings in 3 brightness steps, flickering gently` |
| Bruma-Fria | PARTICLE SET 6 | transparente | `large soft wisps of cold pale grey-blue mist, low to the ground, different shapes` |
| Luzes Mortas (pulso) | STRIP 6 loop · em pé 40° | preto | `a sphere of pale-orange and sickly pale-white light pulsing, with thin flickering filaments, concentric rings in 3 to 4 brightness steps` |
| Feixe das Luzes Mortas | STRIP 6 · em pé 40° | preto | `a vertical beam of pale-orange light striking down from the top of the cell onto the ground, the impact flares on frame 3` |
| Desintegração em cinza | STRIP 8 · em pé 40° | transparente | `a human-sized silhouette breaking apart into grey ash from the feet up, the ash drifting away to the right` |
| Clarão que foge | STRIP 6 · em pé 40° | preto | `a small pale-white flash that streaks away toward the top-right and shrinks to nothing` |
| Vaga-lume-branco | PARTICLE SET 4 | preto | `tiny pale-white firefly glows, 2 to 4 pixels, with a soft 1-step halo` |
| Seiva tóxica (projétil do Cuspidor) | PARTICLE SET 3 | transparente | `a glob of yellow-green toxic sap flying right, with drips` |

---

## Checklist de aceite

- [ ] Efeitos aditivos em fundo **preto puro** (o preto some no blend aditivo); os demais transparentes, sem halo.
- [ ] O laranja pálido aparece **só** nas Luzes Mortas e no feixe (identidade exclusiva da Entidade).
- [ ] Cada elemento é reconhecível pela cor em menos de meio segundo.
