# AI Agent Rules — Project Guidelines

This file applies to **every AI model or coding agent** working in this repository.

## 1. Story, Lore & Narrative Validation (Mandatory)

Whenever you implement, edit, expand, or reference **anything related to the story, worldbuilding, missions, dialogues, NPCs, classes, skills, items, enemies, zones, or player-facing text**:

1. **Always consult `docs/` first** to validate against the official design before writing code or content:
   - `docs/GDD_HISTORIA.md` — Premise, 50-year entity cycle, Master's pact plot twist, protagonist & mother arc, zones.
   - `docs/GDD_ROTEIRO_MISSOES.md` — Official scripts, dialogues, fear clues, and pacing for M1–M8 (do **not** spoil or reveal the Master's twist prematurely).
   - `docs/NARRATIVA_CONTRATO.md` — Canon facts, reveal calendar and verifiable story rules (NC-1..NC-14); **after any story/dialogue/player-text change run the `story-judge` agent (`.claude/agents/story-judge.md`) and `dotnet test --filter NarrativeContinuityTests`.**
   - `docs/GDD_DICIONARIO.md` — Closed in-game lexicon (PT-BR display terms and **forbidden words** that must never be used).
   - `docs/GDD_ESQUELETO.md` — Consolidated v1 scope, mechanics, class sheets, boss count, and vertical slice roadmap.
   - `docs/GDD_ASSETS.json` — Official asset catalog and paths split between the 2 developers.
   - `docs/database_schema.sql` & `docs/DATABASE_DESIGN.md` — Authoritative SQLite schema and data rules.
   - `docs/PLANO_DESENVOLVIMENTO.md` — 4-phase development plan with mandatory pre-coding gates (docs + technical validation + asset request/validation + legacy asset cleanup).
2. **Never invent story elements, names, lore, or plot changes silently.**
3. **Request human confirmation with justification:** If you need support, encounter an ambiguity, find a gap/conflict in `docs/`, or want to propose a change or addition to the story, **stop and ask a human for explicit confirmation**, clearly stating:
   - **What** needs a decision or clarification;
   - **Why** (justification grounded in the docs or technical constraints);
   - **Recommended option(s)** so the human can approve or adjust quickly.

## 2. Language Standard (Code vs. In-Game Text)

- **Code & Database — 100% English:** All C# code, file names, classes, methods, variables, SQLite tables, columns, enums, IDs, and technical asset paths (`docs/database_schema.sql`, `docs/GDD_ASSETS.json`) must be in **English**.
- **Player-Facing Text — PT-BR Dictionary:** All UI strings, names, descriptions, and dialogues shown to the player must be in **Brazilian Portuguese**, strictly following `docs/GDD_DICIONARIO.md`.

## 3. Technical Architecture (Mandatory)

- **`docs/ESPECIFICACAO_TECNICA.md` is the authoritative technical specification.** Before writing any code, read its §0, §4.4 (single-owner responsibility map) and §14 (workflow and agent conduct rules), plus the sections listed in its §0.4 for the task type.
- Code **must** live in the module that owns the concern (§4.4) and follow the folder tree (§5). Never create files at a project root or generic `Utils/Helpers/Misc` folders.
- Adding new NuGet packages or making major structural changes (e.g., engine, database, rendering pipeline) requires **explicit human approval** before coding (and is logged in §18.1 of the spec).
- Gameplay numbers come from the database (`balance_constants`, definitions) and player-facing text from the database or `Content/Localization/pt-BR.json` — never hardcoded in C#.
- **Controls & In-Game Manual sync (V45):** every `GameAction` is described **once**, in `src/AmazoniaSombria.Client/Input/GameActionCatalog.cs`. Whenever you add or change a gameplay keybinding/command, update these sync points together:
  1. `GameActionCatalog.All` — one `GameActionInfo` row per action (label and description keys, `ManualCategory`, rebindable or fixed, shown on the Manual keyboard, `InputContext`, mouse button); plus its row in `GameActionCatalog.ManualRows` if the player sees it.
  2. `InputBindings` (`Client/Input/InputService.cs`) — the default key of a rebindable action, or the fixed key of a menu/UI action (fixed UI keys and reserved keys live there, not in scenes).
  3. `Content/Localization/pt-BR.json` — the `ui.key.*` label, the `ui.manual.*` description and Manual short label, and a `ui.keyname.*` entry for any new key name shown to the player (mouse buttons use `ui.mousename.*`).
  4. **Control hints:** every player-facing hint that names a key goes through `src/AmazoniaSombria.Client/UI/Presenters/ControlHints.cs` — one `ControlHint` row (added to `ControlHints.All`) plus a pt-BR template in `Content/Localization/pt-BR.json` with one `{n}` placeholder per key it receives. Never write a key name into the text and never build a hint in a scene.
  - **Confirm keys (V52):** `GameAction.MenuConfirm` (Enter **or** Space) is read only by the front-end menus (title, profiles, settings), the prologue and to advance a dialogue; `GameAction.Confirm` (Enter only) is read by the pause menu and every in-game modal (shop, Bornal, Rito das Cinzas, campfire, Totem, map), which also confirm by click. Space stays Jump in gameplay (D32), so a hint offers Space only where it really confirms. Menus and modals navigate with the fixed `Navigate*` actions (W/A/S/D and arrows, V26), never with the rebindable movement actions.
  - `SettingsScene` (rebind list = `GameActionCatalog.RebindableActions`) and `Scenes/Settings/ManualInputDiagram.cs` (the in-game Manual) **derive** from the catalog: do not add per-action lists there.
  - `tests/AmazoniaSombria.Client.Tests/GameActionCatalogTests.cs` fails when an action has no catalog row, a declared pt-BR key is missing, a visible action has no Manual row, a rebindable action has no default key, or a `ui.keyname.*` entry is not a real key. `ControlHintTests.cs` fails when a hint template's placeholders do not match its keys, a hint is not listed once, or an in-game modal offers Space as a confirm.
- **Code comments, identifiers and log messages are in English** (decision D7). Any remaining Portuguese comments from the original prototype are translated as code is refactored.
- Every PR follows the lean checklist in §14.5 of the spec.

## 4. Technical Handoff & Repository Discipline

- Read `docs/CONTEXTO_IA.md` before modifying engine/rendering/world code (`GameHost.cs`, `WorldBuilder.cs`, `TopDownCamera.cs`, etc.).
- Keep `dotnet build` at **0 errors and 0 warnings** (Debug and `-c Release`) and `dotnet test` green. Tests live in four projects: `tests/AmazoniaSombria.Core.Tests` (domain rules), `tests/AmazoniaSombria.Infrastructure.Tests` (SQLite, save migrations), `tests/AmazoniaSombria.Content.Tests` (data, dictionary, assets, maps; may reference Client) and `tests/AmazoniaSombria.Client.Tests` (Client-only code: input catalog and bindings, scene stack, assets and audio).
- **Plan phase is computed, never typed:** after ticking or adding items in `docs/PLANO_DESENVOLVIMENTO.md`, run `python3 -I tools/plan_status.py` to refresh its "Fase atual (calculada)" block (the lowest phase with an open exit criterion); `PlanStatusTests` fails when the block is stale.
- **Do not commit or push** unless explicitly asked by the user.
