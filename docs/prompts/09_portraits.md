# 09 — Retratos de Diálogo (`ui_dialogue_portraits`)

- **Destino:** `Content/UI/Portraits/portrait_<npcs.id>.png` (retrato padrão) e `portrait_<npcs.id>_<variante>.png` (situações) · **256 × 256** · fundo transparente
- **Dados:** `npcs.portrait_asset_id = 'ui_dialogue_portraits'` (pasta do catálogo); o arquivo é escolhido pelo `npcs.id` (mesma regra de `char_village_npcs`). A variante segue o `dialogue_lines.portrait_mood` da fala (`portrait_<npcs.id>_<mood>.png`, com volta ao retrato padrão). **Exceção:** o retrato revelado de Kauê **não** usa nome de humor, porque Kauê também fala com `dark` na M6 (antes da revelação da M8)
- **Bloco de estilo:** §1.1 com a substituição §1.2 (retrato 3/4 de frente, cabeça e ombros)
- **Coerência:** **anexe o `reference.png` do sprite** do personagem (de `02_npcs.md`), para o retrato bater com o sprite do mundo.
- O protagonista **não tem retrato**: ele não fala (P12).

```text
DIALOGUE PORTRAIT: head-and-shoulders bust of the character in the attached reference, slight three-quarter front view, looking a little to the right of the viewer, shoulders cut at the bottom edge of the square. Same design, colors and outfit as the reference, but with more facial detail (this is drawn as a 256-pixel-tall pixel art portrait). Expression: {EXPRESSION}. Transparent background, no frame, no text.
```

| Arquivo | Personagem | `{EXPRESSION}` |
|---|---|---|
| `portrait_master_kaue` | Ancião Kauê (M1–M7, padrão) | `calm, wise and fatherly, a faint reassuring half-smile, eyes warm; the hood shadows the right temple so the old scar is only barely visible` |
| `portrait_master_kaue_revealed` ⚠️ | Ancião Kauê (só M8) | `hood thrown back, the deep scar on the right temple fully visible, cold contemptuous smile, eyes hard and empty, a faint pale-orange glint reflected in the eyes` |
| `portrait_shaman_jaguara` | Pajé Jaguara | `alert, dry and suspicious, hunter's narrowed eyes` |
| `portrait_guardian_araca` | Guardiã Araçá | `guarded and wary, lips tight, eyes glancing sideways` |
| `portrait_elder_itajuba` | Ancião Itajubá | `tired, troubled and honest, brows furrowed as if remembering an old tale` |
| `portrait_shaman_iaracaba` | Xamã Iaraçaba | `solemn and composed, eyes heavy with warning, damp hair framing the face` |
| `portrait_guardian_moacir` | Guardião Moacir | `serene, sorrowful, eyes half closed, almost whispering` |
| `portrait_merchant_tupiara` | Mascate Tupiara | `practical, grumpy, one eyebrow raised as if haggling` |
| `portrait_merchant_tupiara_fear` | Mascate Tupiara (M6, humor `fear`) | `panicked, out of breath, eyes wide, sweat on the forehead` |

## Yara (sem sprite de mundo — criar a referência aqui)

Yara só aparece em lembranças e ecos. Gere primeiro a versão serena; depois, a distorcida a partir dela.

```text
DIALOGUE PORTRAIT: head-and-shoulders bust, slight three-quarter front view. Character: Yara, the protagonist's mother, a woman in her late thirties from a fictional Amazon rainforest village, gentle and strong, long straight black hair loosely tied, warm dark eyes, faint jenipapo line paint on the cheekbones, a simple cord necklace of small red and black seeds with one carved wooden pendant. Expression: serene, loving, soft tired smile. Lit warmly as a fond memory. Transparent background, no frame, no text.
```

```text
Using the attached Yara portrait, create her DISTORTED ECHO version: the same face and pose, but drained of color into cold pale grey-blue mist, the edges of the hair and shoulders dissolving into fog, the eyes reduced to dark empty hollows, the mouth slightly open as if calling a name. Still recognizably her. Transparent background.
```

| Arquivo | Uso |
|---|---|
| `portrait_mother_yara` | Prólogo / lembrança (padrão) |
| `portrait_mother_yara_echo` | Ecos da Entidade (M4, M8; humor `echo`) |

> O colar do retrato de Yara é **o mesmo** do decalque e do ícone `Colar de Yara` (`06`, `08`).

---

## Checklist de aceite

- [ ] Retrato bate com o sprite do mundo (cores, roupa, adereços).
- [ ] `portrait_master_kaue` **não** sugere vilania (revisão cruzada).
- [ ] `portrait_master_kaue_revealed` e `portrait_mother_yara_echo` ficam fora de material público até o lançamento.
