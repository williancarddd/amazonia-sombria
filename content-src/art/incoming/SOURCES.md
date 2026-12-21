# Incoming third-party art (downloaded 2026-11-25)

Original assets generated for this project (CC0, generated 2026-11-30):

| Folder | Source | License | Planned use |
|---|---|---|---|
| `tex_ground_igapo_mud/` | Codex image generation from the Igapó soil asset brief (2026-11-30) | CC0 | Igapó soil tile (`tex_ground_igapo_mud`) |

The generated source is retained in `tex_ground_igapo_mud/ground_igapo_mud.png`; the packaged runtime copy is `Content/Textures/ground_igapo_mud.png`.

Third-party downloads converted into `Content/` and catalogued in `docs/GDD_ASSETS.json` (§9.3: license recorded
before `status = "done"`; CC-BY needs a line in `CREDITS.md`).

| Folder | Source page | Author | License | Formats here | Planned use (catalog id) |
|---|---|---|---|---|---|
| `kenney_nature_kit/` (not stored: download again) | https://opengameart.org/content/nature-kit (Kenney Nature Kit 2.1) | Kenney | CC0 (`License.txt`) | **OBJ**, FBX, GLTF, DAE, STL (329 models) | palms `tree_palmTall*` → `nat_acai_buriti_palm`; bridges `bridge_wood*` → `str_vine_bridge`; `lily_large` → `nat_giant_water_lily`; `mushroom_tan*` → `nat_mist_fungus`; `cliff_block_rock` → `nat_quarry_rocks`; `canoe` (village kit, not catalogued) |
| `philippine_huts/` (not stored: download again) | https://sketchfab.com/3d-models/philippine-traditional-huts-16-houses-74f81317c2b747f184a0917308f3ce37 (Badjao: https://sketchfab.com/3d-models/badjao-house-philippine-traditional-huts-b13cc67314a54f778f0b916a6e2d2bb9) | Budots Media Philippines | CC Attribution (Sketchfab page) | .blend (16 huts, needs Blender 5.2+ per README), GLB (01-badjao, 04-gaddang) | Cabana de Troca `str_trade_hut` (stilts + thatch); village houses if the village kit is approved |
| `tex_forest_floor_polyhaven_brown_mud_leaves_01/` | https://polyhaven.com/a/brown_mud_leaves_01 | Poly Haven | CC0 | JPG color, EXR normal/roughness, PNG displacement (1K) | ground `forest_floor` (`tex_ground_forest`); normal + roughness → `tex_ground_forest_nr` (`tools/pack_terrain_pbr.py`) |
| `tex_basalt_ambientcg_Rock064/` | https://ambientcg.com/a/Rock064 | ambientCG | CC0 | PNG 1K (color, normal GL/DX, roughness, AO, displacement); downloaded 2026-11-29 | Casca-Funda 3D pilot: front basalt plates (`tools/make_deep_bark_3d.py`, `mob_deep_bark`) |
| `tex_bark_ambientcg_Bark006/` | https://ambientcg.com/a/Bark006 | ambientCG | CC0 | PNG 1K; downloaded 2026-11-29 | Casca-Funda 3D pilot: body bark (tinted dark brown) |
| `tex_moss_ambientcg_Moss002/` | https://ambientcg.com/a/Moss002 | ambientCG | CC0 | PNG 1K; downloaded 2026-11-29 | Casca-Funda 3D pilot: moss on the shoulders |
| `tex_root_ambientcg_Bark004/` | https://ambientcg.com/a/Bark004 | ambientCG | CC0 | PNG 1K; downloaded 2026-11-29 | Casca-Funda 3D pilot: pale root flesh in the back cracks |

Credit line needed if the huts ship: "Philippine traditional huts by Budots Media Philippines (CC BY), via Sketchfab".

## tex_ground_quarry_stone

- `ground_quarry_moss.png` — original tile generated with Codex image generation on 2026-11-30; CC0.

## vfx_tools_and_dead_lights

- `mist_and_lights_vfx.png` — original transparent VFX sheet generated with Codex image generation on 2026-11-30; CC0. Runtime sheet metadata: `Content/Vfx/mist_and_lights_vfx.json`.

- `vfx_tools_and_dead_lights/mist_and_lights_vfx.png` — original transparent animated VFX atlas generated with Codex image generation on 2026-11-30; CC0. Frame definitions are in `Content/Vfx/mist_and_lights_vfx.json`.

## prop_seal_stones (not stored here: 72 MB)

- *Dartmoor Standing Stone Menhir* by artfletch, CC BY 4.0 (also stated in the file's metadata). Page: https://sketchfab.com/3d-models/dartmoor-standing-stone-menhir-ff0e907b2b3045e78f97cbd100d77e66; direct `.glb`: https://zenodo.org/records/10273952 (`ff0e907b2b3045e78f97cbd100d77e66.glb`, sha256 `4093a427cf7f421761eef23dd2951194e9c347b883cd9bb5903b7c3ed9b32e90`), downloaded by the owner on 2026-11-30. `tools/make_seal_stone.py` rebuilds `Content/Structures/seal_stone.*` from it.
