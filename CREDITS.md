# Créditos de terceiros

Licenças do próprio projeto: código em [MIT](LICENSE), arte e história em [CC BY-NC 4.0](LICENSE-ASSETS.txt). Avisos de código de terceiros: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Assets de terceiros usados no jogo (§9.3 da especificação técnica). CC0 dispensa crédito, mas fica listado para rastreabilidade; CC BY exige a atribuição abaixo. A origem de cada asset também está em `docs/GDD_ASSETS.json` (`license_or_source`).

## Modelos 3D
| Asset | Obra | Autor | Licença | Fonte |
|---|---|---|---|---|
| `str_trade_hut` (Cabana de Troca) | Badjao house (Philippine traditional huts) | Budots Media Philippines | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | https://sketchfab.com/3d-models/badjao-house-philippine-traditional-huts-b13cc67314a54f778f0b916a6e2d2bb9 |
| `prop_seal_stones` (Pedras-Selo) | Dartmoor Standing Stone Menhir (recortado e reduzido) | artfletch | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | https://sketchfab.com/3d-models/dartmoor-standing-stone-menhir-ff0e907b2b3045e78f97cbd100d77e66 |
| `str_stilt_house` (Casa de Palafita) | Gaddang house (Philippine traditional huts) | Budots Media Philippines | [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) | https://sketchfab.com/3d-models/philippine-traditional-huts-16-houses-74f81317c2b747f184a0917308f3ce37 |
| vitória-régia, cogumelos, arbustos, ponte, ruínas, altar, cercas, potes, lenha, canoa | Nature Kit 2.1 | Kenney | CC0 | https://opengameart.org/content/nature-kit |
| `char_protagonist_base` (esqueleto e animações do protagonista — ADR 0001) | Universal Animation Library 1 (Standard) | Quaternius | CC0 | https://quaternius.com/packs/universalanimationlibrary.html |
| `char_protagonist_base` (malha base do protagonista — ADR 0001) | Universal Base Characters (Standard) | Quaternius | CC0 | https://quaternius.com/packs/universalbasecharacters.html |

## Fontes
| Asset | Obra | Autor | Licença | Fonte |
|---|---|---|---|---|
| `font_ui` (atlas bitmap da interface, gerado por `tools/make_font.py`) | DejaVu Sans Bold | DejaVu Fonts (sobre a Bitstream Vera) | Licença DejaVu / Bitstream Vera — texto em [`Content/Fonts/LICENSE-DejaVu.txt`](Content/Fonts/LICENSE-DejaVu.txt) | https://dejavu-fonts.github.io/ |

## Texturas
| Uso | Obra | Autor | Licença | Fonte |
|---|---|---|---|---|
| chão da mata (`tex_ground_forest`) | brown_mud_leaves_01 | Rob Tuytel / Poly Haven | CC0 | https://polyhaven.com/a/brown_mud_leaves_01 |
| superfícies da interface | Wood060, Bark016, Leather033C, Paper005 | ambientCG | CC0 | https://ambientcg.com |
| pergaminho da interface | Old Parchment Paper | rafaelchm | CC0 | https://opengameart.org |
| modelo e folhas da Casca-Funda | Rock064, Bark006, Moss002, Bark004 | ambientCG | CC0 | https://ambientcg.com |

## Arte própria do projeto
Sprites de personagens, inimigos, chefes e fauna, retratos, ícones, ilustrações do prólogo, do epílogo e da tela de título, interface e parte das texturas e efeitos foram **gerados por IA** (Codex / GPT-image) a partir dos prompts em [`docs/prompts/`](docs/prompts/README.md) e empacotados pelos scripts de `tools/`. Os modelos 3D sem linha na tabela acima e o protagonista (sobre a base CC0 da Quaternius) foram construídos por scripts do Blender em `tools/`. O ícone do jogo (`app_icon`) também foi gerado por IA (confirmado pelo dono em 29/11/2026).

A origem de cada asset está no campo `license_or_source` de [`docs/GDD_ASSETS.json`](docs/GDD_ASSETS.json).

## Bibliotecas
[MonoGame](https://monogame.net) (Ms-PL), [NVorbis](https://github.com/NVorbis/NVorbis) (MIT), [DotTiled](https://github.com/dcronqvist/DotTiled) (MIT), [Microsoft.Data.Sqlite](https://learn.microsoft.com/dotnet/standard/data/sqlite/) (MIT) e [xUnit](https://xunit.net) (Apache 2.0).

## Áudio
Ver [`Content/Audio/CREDITS.md`](Content/Audio/CREDITS.md).

## Shaders e Simulação de Água (Open Source)
| Módulo | Obra / Referência | Autor | Licença | Fonte |
|---|---|---|---|---|
| `water_height_step.mgfx`, `water_fluid_splat.mgfx` | WebGL Water (heightfield wave solver) | Evan Wallace | [MIT](https://opensource.org/licenses/MIT) | https://github.com/evanw/webgl-water |
| `water_fluid_{advect,curl,vorticity,divergence,pressure,gradsub}.mgfx` | WebGL Fluid Simulation (2D Navier-Stokes solver) | Pavel Dobryakov | [MIT](https://opensource.org/licenses/MIT) | https://github.com/PavelDoGreat/WebGL-Fluid-Simulation |
| `water_surface.mgfx` | Water Shader (Beer-Lambert, refração, espuma de margem) | tuxalin | [MIT](https://opensource.org/licenses/MIT) | https://github.com/tuxalin/water-shader |
| `water_surface.mgfx` | Clearwater (óptica de água rasa e espalhamento) | Aureliengmz | [MIT](https://opensource.org/licenses/MIT) | https://github.com/Aureliengmz/clearwater |
