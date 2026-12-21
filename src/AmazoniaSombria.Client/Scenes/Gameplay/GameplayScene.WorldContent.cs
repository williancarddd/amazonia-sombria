using System.Text.Json;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Presentation.Fauna;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.PostFx;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.Rendering.Water;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.Time;
using AmazoniaSombria.Core.World;
using AmazoniaSombria.Infrastructure.Settings;
using AmazoniaSombria.Infrastructure.Terrain;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class GameplayScene
{
    /// <summary>
    /// Builds the scenery of the map's `props` layer and the Fogueiras de Pedra at their campfire spots (WorldBuilder owns
    /// world visuals); campfires also get their living fire. A Samaúma without its model yet stands in as the large
    /// twisted tree; sprite props and pending 3D art keep no visual for now. Missing models keep the placeholder.
    /// </summary>
    private void PlaceStructures()
    {
        _structureInteractables.Clear();
        _sealStones.Clear();
        _feedback.Campfires.ClearFires();
        _feedback.WaterfallMist.SetRivers(_layout.Rivers);
        if (_assets is null)
            return;

        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var prop in _layout.Props)
        {
            if (string.Equals(prop.AssetId, TerrainField.BridgeAssetId, StringComparison.Ordinal))
                continue; // decks are laid by WorldBuilder over the river
            var position = new Vector3(prop.Position.X, _terrain.GetGroundHeight(prop.Position.X, prop.Position.Y), prop.Position.Y);
            var variants = ResolveModelVariants(prop.AssetId);
            if (variants.Count > 0)
            {
                string model = variants[StableHash(prop.Name) % variants.Count];
                int handle = _world.AddStructure(prop.AssetId, model, position, prop.YawRadians, prop.Scale, prop.Collides, _spatial);
                if (handle >= 0 && string.Equals(prop.AssetId, SealStoneVfx.AssetId, StringComparison.Ordinal))
                    _sealStones.Add(prop, handle, position);
                if (string.Equals(prop.AssetId, RpgSessionController.TotemAssetId, StringComparison.Ordinal))
                    _structureInteractables.Add(RpgSessionController.TotemInteractableId);
            }
            else if (string.Equals(prop.AssetId, LandmarkTreeAssetId, StringComparison.Ordinal))
            {
                _world.AddLandmarkTree(prop.Position, prop.YawRadians, prop.Scale, _spatial);
            }
            else if (_spriteProps?.IsSpriteAsset(prop.AssetId) != true && missing.Add(prop.AssetId))
            {
                _log.Info("World", $"Prop asset '{prop.AssetId}' has no 3D model and no spritesheet (pending art); not drawn yet.");
            }
        }

        if (_rpg is null)
            return;

        foreach (var item in _rpg.Interactables)
        {
            if (!StructureByKind.TryGetValue(item.Kind, out var structure))
                continue;
            try
            {
                _world.AddStructure(structure.AssetId, _assets.ResolvePath(structure.AssetId), item.Position, 0f,
                    structure.BlockerRadius, structure.BlockerHeight, _spatial);
                _structureInteractables.Add(item.Id);
                if (item.Kind == "campfire")
                {
                    _feedback.Campfires.AddFire(item.Position);
                    // The fire is heard from around it, like any other positional world sound.
                    _ambientSound?.Add(new AmbientEmitter(Cues.AmbCampfire, item.Position + Vector3.Up * 0.3f));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                           or KeyNotFoundException or FormatException)
            {
                _log.Warn("World", $"Structure '{structure.AssetId}' unavailable, keeping the placeholder: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Enemy spritesheets through enemies.sprite_asset_id (one sheet shared by every enemy of a kind, loaded once);
    /// views are created lazily so enemies respawned by a new mission get one too. Missing art keeps the placeholder.
    /// </summary>
    private void UpdateEnemyViews(float simulatedDeltaSeconds)
    {
        if (_rpg is null || _assets is null)
            return;

        // Views of retired enemies are dropped without per-frame allocations (R7-15): reused id sets.
        if (_enemyViews.Count > 0)
        {
            _activeEnemyIds.Clear();
            for (int i = 0; i < _rpg.Enemies.Count; i++)
                _activeEnemyIds.Add(_rpg.Enemies[i].Actor.Id);
            _staleEnemyIds.Clear();
            foreach (var id in _enemyViews.Keys)
            {
                if (!_activeEnemyIds.Contains(id))
                    _staleEnemyIds.Add(id);
            }
            for (int i = 0; i < _staleEnemyIds.Count; i++)
                _enemyViews.Remove(_staleEnemyIds[i]);
        }

        Vector3? deadLightsCorePos = null;
        bool deadLightsBeamCharging = false;

        for (int i = 0; i < _rpg.Enemies.Count; i++)
        {
            var e = _rpg.Enemies[i];
            if (!_enemyViews.TryGetValue(e.Actor.Id, out var view))
            {
                if (e.Definition.SpriteAssetId is not { } assetId)
                    continue;
                if (!_enemySheets.TryGetValue(assetId, out var sheet))
                {
                    sheet = TryLoadSheet(() => _assets.ResolveSpriteSheet(assetId, e.Definition.Id));
                    _enemySheets[assetId] = sheet;
                }
                if (sheet is null)
                    continue;
                view = new EnemyView(sheet, LoadBossFormSheets(e, sheet, assetId));
                if (e.Profile.PaletteTint is { } tint)
                    view.PaletteTint = new Color(tint.R, tint.G, tint.B);
                _enemyViews[e.Actor.Id] = view;
            }
            float slowRatio = e.Actor.StatusEffects.GetMaxMagnitude(StatusEffectKind.Slow);
            bool shocked = e.Actor.StatusEffects.Has(StatusEffectKind.Shocked);
            bool stunned = e.Actor.StatusEffects.Has(StatusEffectKind.Stun);
            view.Update(
                simulatedDeltaSeconds,
                e.Brain.CurrentStateId,
                e.Actor.YawRadians,
                e.Brain.Context,
                slowRatio,
                shocked,
                stunned,
                bossSpecialWindup: e.IsBossSpecialWindup,
                bossSpecialWindupSeconds: e.BossSpecialWindupDurationSeconds,
                bossStage: e.BossPhases?.CurrentPhase.Stage,
                bossForm: e.BossPhases?.CurrentPhase.Form,
                bossSpecialBeamCharge: e.IsBossSpecialBeamCharge,
                bossLunging: e.BossLungeRemainingSeconds > 0f);

            if (e.Actor.Health is { IsAlive: true } &&
                string.Equals(e.BossPhases?.CurrentPhase.Stage, "2B", StringComparison.Ordinal))
            {
                deadLightsCorePos = e.Actor.GetInterpolatedPosition(_drawAlpha) + view.VisualOffsetMeters;
                deadLightsBeamCharging = e.IsBossSpecialBeamCharge;
            }
        }

        _feedback.SetDeadLightsCore(deadLightsCorePos, deadLightsBeamCharging);
    }

#if DEBUG
    // AMAZONIA_DEBUG_COMBAT=1: puts the player next to the first living enemy once and swings at it every 0.6 s;
    // AMAZONIA_DEBUG_COMBAT=passive: puts the player between the first two enemies and never attacks (they converge).
    // AMAZONIA_DEBUG_COMBAT=seasons|seasons_night: wet zone then the conducting storm line, by day or by night;
    // AMAZONIA_DEBUG_COMBAT=seasons_gust: the "gust" zone (Dádiva das Estações, V73) re-cast whenever it is ready.
    // For capturing combat with AMAZONIA_AUTO_SCREENSHOT_S without a keyboard.
    private static readonly string? DebugCombat = Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_COMBAT");
    // AMAZONIA_DEBUG_COMBAT_TARGET=<enemy id>: the combat harness picks the first living enemy of that kind instead.
    private static readonly string? DebugCombatTarget = Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_COMBAT_TARGET");

    private bool IsDebugCombatCandidate(EnemyUnit e) =>
        e.Actor.Health is { IsAlive: true } &&
        (string.IsNullOrEmpty(DebugCombatTarget) || string.Equals(e.Definition.Id, DebugCombatTarget, StringComparison.Ordinal));
    // AMAZONIA_DEBUG_TELEPORT=x,z: moves the player to world (x, z) once, to capture other regions without a keyboard.
    private static readonly string? DebugTeleport = Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_TELEPORT");
    private bool _debugTeleported;

    // AMAZONIA_DEBUG_MODAL=map|ash_rite|bag|totem|skill_tree|loot|dialogue:<id>: opens that screen (or plays that dialogue) once, to capture it without a keyboard.
    private static readonly string? DebugModal = Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_MODAL");
    private bool _debugModalOpened;

    private void RunDebugModal()
    {
        if (_debugModalOpened || _rpg is null || string.IsNullOrEmpty(DebugModal))
            return;
        if (string.Equals(DebugModal, "map", StringComparison.OrdinalIgnoreCase))
        {
            _debugModalOpened = true;
            _rpg.ActiveModal = RpgModalKind.WorldMap;
            _rpg.ModalSelectionIndex = 0;
        }
        else if (string.Equals(DebugModal, "loot", StringComparison.OrdinalIgnoreCase))
        {
            // Opens the first body with loot once there is one (pair with AMAZONIA_DEBUG_COMBAT on a boss).
            if (_rpg.Interactables.FirstOrDefault(i => i.Kind == RpgSessionController.LootInteractableKind) is { } body)
            {
                _rpg.PlayerActor.Position = body.Position;
                _debugModalOpened = _rpg.TryInteractWith(body.Key);
            }
        }
        else if (string.Equals(DebugModal, "ash_rite", StringComparison.OrdinalIgnoreCase))
        {
            _debugModalOpened = true;
            _rpg.ActiveModal = RpgModalKind.AshRite;
            _rpg.ModalSelectionIndex = 0;
        }
        else if (string.Equals(DebugModal, "bag", StringComparison.OrdinalIgnoreCase))
        {
            _debugModalOpened = true;
            _rpg.ActiveModal = RpgModalKind.Bag;
            _rpg.ModalSelectionIndex = 0;
        }
        else if (string.Equals(DebugModal, "skill_tree", StringComparison.OrdinalIgnoreCase))
        {
            _debugModalOpened = true;
            _rpg.ActiveModal = RpgModalKind.SkillTree;
            _rpg.ModalSelectionIndex = 0;
        }
        else if (DebugModal.StartsWith("dialogue:", StringComparison.OrdinalIgnoreCase))
        {
            // dialogue:<id> plays any dialogue of the content database once (visual check of a speaker, narrator or portrait).
            _debugModalOpened = true;
            if (_rpg.Dialogue.TryStart(DebugModal["dialogue:".Length..], _rpg.Data, _events))
                _rpg.ActiveModal = RpgModalKind.Dialogue;
        }
        else if (string.Equals(DebugModal, "totem", StringComparison.OrdinalIgnoreCase)
            || string.Equals(DebugModal, "class", StringComparison.OrdinalIgnoreCase))
        {
            _debugModalOpened = true;
            _rpg.ActiveModal = RpgModalKind.ClassSelection;
            _rpg.ModalSelectionIndex = 0;
        }
    }

    private void RunDebugTeleport()
    {
        if (_debugTeleported || DebugTeleport?.Split(',') is not [var xs, var zs]
            || !float.TryParse(xs, System.Globalization.CultureInfo.InvariantCulture, out float x)
            || !float.TryParse(zs, System.Globalization.CultureInfo.InvariantCulture, out float z))
            return;
        _debugTeleported = true;
        _player.Teleport(new Vector3(x, 0f, z));
        _waterSim.Reset();
        _camera.SnapTo(_player.Position, _device.Viewport.AspectRatio);
    }
    private bool _debugCombatPlaced;
    private float _debugCombatTimer;
    private int _debugSeasonsPhase;

    private void RunDebugCombat(float dt)
    {
        if (DebugCombat is not ("1" or "passive" or "seasons" or "seasons_night" or "seasons_gust" or "flora_whip") || _rpg is null
            || _rpg.Enemies.FirstOrDefault(IsDebugCombatCandidate) is not { } target)
            return;

        if (DebugCombat is "seasons" or "seasons_night" or "seasons_gust" or "flora_whip")
        {
            RunDebugSkillShowcase(dt, whip: DebugCombat == "flora_whip", night: DebugCombat == "seasons_night", gust: DebugCombat == "seasons_gust");
            return;
        }

        if (!_debugCombatPlaced)
        {
            _debugCombatPlaced = true;
            var living = _rpg.Enemies.Where(IsDebugCombatCandidate).Take(2).ToList();
            _player.Teleport(DebugCombat == "passive" && living.Count == 2 && string.IsNullOrEmpty(DebugCombatTarget)
                ? (living[0].Actor.Position + living[1].Actor.Position) * 0.5f
                : target.Actor.Position + new Vector3(-1.6f, 0f, 0.4f));
        }

        if (DebugCombat == "passive")
            return;

        _debugCombatTimer -= dt;
        if (_debugCombatTimer <= 0f)
        {
            _debugCombatTimer = 0.6f;
            _rpg.TryBasicAttack(target.Actor.Position);
        }
    }

    private void RunDebugSkillShowcase(float dt, bool whip, bool night, bool gust)
    {
        if (_rpg is null)
            return;

        var living = _rpg.Enemies.Where(e => e.Actor.Health is { IsAlive: true }).Take(2).ToList();
        if (living.Count == 0)
            return;

        if (night)
            ApplyForcedTimeOfDay("night");

        if (!_debugCombatPlaced)
        {
            _debugCombatPlaced = true;

            // Equip the wet ground_zone and conducting line_fissure skills of the Seasons element for visual verification.
            var seasonsSkills = _rpg.Data.Skills.Values
                .Where(s => string.Equals(s.ElementId, "seasons", StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(s.SkillKind, "active", StringComparison.OrdinalIgnoreCase))
                .ToList();
            string zoneTag = gust ? ElementVfxPalette.GustZoneTag : ElementVfxPalette.WetZoneTag;
            var zoneSkill = seasonsSkills.FirstOrDefault(s => s.EffectJson.Contains($"\"{zoneTag}\"", StringComparison.Ordinal))
                ?? seasonsSkills.FirstOrDefault(s => s.EffectJson.Contains("\"ground_zone\"", StringComparison.Ordinal));
            var lineSkill = seasonsSkills.FirstOrDefault(s => s.EffectJson.Contains("\"line_fissure\"", StringComparison.Ordinal));

            if (_rpg.PlayerActor.Abilities is { } abilities)
            {
                if (whip)
                {
                    var skill = _rpg.Data.Skills.Values.Single(s => s.VfxAssetId == VineWhipVfx.AssetId);
                    abilities.Unlock(skill.Id);
                    abilities.EquipToSlot(0, skill.Id);
                }
                else if (zoneSkill is not null)
                {
                    abilities.Unlock(zoneSkill.Id);
                    abilities.EquipToSlot(0, zoneSkill.Id);
                }
                if (!whip && lineSkill is not null)
                {
                    abilities.Unlock(lineSkill.Id);
                    abilities.EquipToSlot(1, lineSkill.Id);
                }
            }

            // Place the player and two enemies in the open clearing south-east of the campfire (clear camera sightline).
            Vector3 openBase = _world.PlayerSpawn + new Vector3(-2.5f, 0f, 3.0f);
            openBase.Y = _terrain.GetHeight(openBase.X, openBase.Z);
            _player.Teleport(openBase);
            Vector3 enemyPos0 = openBase + new Vector3(4.2f, 0f, -0.6f);
            enemyPos0.Y = _terrain.GetHeight(enemyPos0.X, enemyPos0.Z);
            living[0].Actor.Position = enemyPos0;
            if (living.Count >= 2)
            {
                Vector3 enemyPos1 = openBase + new Vector3(5.6f, 0f, whip ? -0.8f : 1.3f);
                enemyPos1.Y = _terrain.GetHeight(enemyPos1.X, enemyPos1.Z);
                living[1].Actor.Position = enemyPos1;
            }
            _camera.SnapTo(_player.Position, _device.Viewport.AspectRatio);
            _debugCombatTimer = 0.25f;
            _debugSeasonsPhase = 0;
        }

        Vector3 aimCenter = living.Count >= 2
            ? (living[0].Actor.Position + living[1].Actor.Position) * 0.5f
            : living[0].Actor.Position;
        _aimWorldPoint = new Vector3(aimCenter.X, _terrain.GetHeight(aimCenter.X, aimCenter.Z), aimCenter.Z);

        _debugCombatTimer -= dt;
        if (_debugCombatTimer > 0f)
            return;

        if (_debugSeasonsPhase == 0 && (gust || whip))
        {
            _debugCombatTimer = 0.5f;
            TryCastSkillSlot(0); // Repeat a single-skill showcase as its cooldown allows.
        }
        else if (_debugSeasonsPhase == 0)
        {
            _debugSeasonsPhase = 1;
            _debugCombatTimer = 1.60f;
            TryCastSkillSlot(0); // Wet ground zone at cursor
        }
        else if (_debugSeasonsPhase == 1)
        {
            _debugSeasonsPhase = 2;
            _debugCombatTimer = 10f;
            TryCastSkillSlot(1); // Line strike through active wet zone -> conduction combo
        }
    }
#endif

    private NpcDefinition? ResolveInteractableNpc(WorldInteractable item)
    {
        if (_rpg is null)
            return null;
        string? npcId = item.Kind switch
        {
            "npc" => item.Id,
            "shop" => _rpg.Data.Shops.TryGetValue(item.Id, out var shop) ? shop.NpcId : null,
            "marker_dialogue" => _rpg.ResolveMarkerDialogueNpcId(item.Id),
            _ => null,
        };
        return npcId is not null && _rpg.Data.Npcs.TryGetValue(npcId, out var npc) ? npc : null;
    }

    private const float CursorEnemyRadiusMeters = 0.9f;
    private const float CursorInteractRadiusMeters = 1.2f;

    /// <summary>Attack cursor over a living enemy, interact cursor over an NPC/object, default elsewhere (ground aim point).</summary>
    private CursorState WorldCursorAt(Vector3 aimPoint)
    {
        if (_rpg is null || IsPlayerDying)
            return CursorState.Default;

        foreach (var e in _rpg.Enemies)
        {
            if (e.Actor.Health is { IsAlive: true } && HorizontalDistanceSquared(e.Actor.Position, aimPoint) <= CursorEnemyRadiusMeters * CursorEnemyRadiusMeters)
                return CursorState.Attack;
        }
        foreach (var prop in _rpg.DestructibleProps)
        {
            if (prop.Actor.Health is { IsAlive: true } && HorizontalDistanceSquared(prop.Actor.Position, aimPoint) <= CursorEnemyRadiusMeters * CursorEnemyRadiusMeters)
                return CursorState.Attack;
        }
        foreach (var item in _rpg.Interactables)
        {
            if (HorizontalDistanceSquared(item.Position, aimPoint) <= CursorInteractRadiusMeters * CursorInteractRadiusMeters)
                return CursorState.Interact;
        }
        return CursorState.Default;
    }

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        float dx = a.X - b.X, dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    private const float NpcFacePlayerRadiusMeters = 7f;

    /// <summary>NPCs turn toward the player when nearby and face the camera otherwise (yaw 0 = toward the viewer).</summary>
    /// <summary>
    /// Advances the ambient effects: the campfires near the camera focus and the leaf fall (D42), fed with the crowns
    /// standing around the player. Collecting them walks every tree on the map, so that runs on a cadence while the
    /// leaves already in the air settle each step.
    /// </summary>
    private void UpdateAmbientVfx(float simulatedDeltaSeconds)
    {
        const float refreshSeconds = 0.75f;
        const float radiusMetres = 34f;

        _canopyRefreshTimer -= simulatedDeltaSeconds;
        if (_canopyRefreshTimer <= 0f)
        {
            _canopyRefreshTimer = refreshSeconds;
            _world.CollectCanopiesNear(_player.Position, radiusMetres, _nearbyCanopies);
        }

        // Campfires near the camera focus and the leaf fall keep living while a dialogue is open.
        _feedback.UpdateAmbient(simulatedDeltaSeconds, _camera.Target, _world.Wind, _nearbyCanopies);
    }

    private NpcView? TryEnsureMarkerDialogueNpcView(WorldInteractable item)
    {
        if (item.Kind != "marker_dialogue" || _assets is null || _npcViews.ContainsKey(item.Id))
            return null;

        if (ResolveInteractableNpc(item) is not { SpriteAssetId: { } spriteAssetId } npc)
            return null;

        SpriteSheet? sheet = null;
        foreach (var existing in _npcViews.Values)
        {
            if (string.Equals(existing.NpcId, npc.Id, StringComparison.Ordinal))
            {
                sheet = existing.Sheet;
                break;
            }
        }
        sheet ??= TryLoadSheet(() => _assets.ResolveSpriteSheet(spriteAssetId, npc.Id));
        if (sheet is null)
            return null;

        var view = new NpcView(npc.Id, sheet);
        _npcViews[item.Id] = view;
        return view;
    }

    private void UpdateNpcViews(float simulatedDeltaSeconds)
    {
        if (_rpg is null)
            return;

        foreach (var item in _rpg.Interactables)
        {
            if (!_npcViews.TryGetValue(item.Id, out var view))
            {
                view = TryEnsureMarkerDialogueNpcView(item);
                if (view is null)
                    continue;
            }

            float dx = _player.Position.X - item.Position.X;
            float dz = _player.Position.Z - item.Position.Z;
            float yaw = dx * dx + dz * dz <= NpcFacePlayerRadiusMeters * NpcFacePlayerRadiusMeters ? MathF.Atan2(dx, dz) : 0f;
            view.Update(simulatedDeltaSeconds, yaw, IsNpcSpeaking(view.NpcId));
        }

        if (_rpg.ActiveEscort is { } escort)
        {
            bool dead = escort.Actor.Health is { IsAlive: false };
            // Walking is decided by the last fixed step's movement, which holds still on frames that run no step: a
            // per-frame position delta read "standing" on those frames and flickered above 60 Hz (W7 review).
            bool walking = escort.IsFollowing && escort.Actor.MovedLastStep(EscortWalkEpsilonMeters);
            _escortView?.Update(simulatedDeltaSeconds, escort.Actor.YawRadians, talking: false, walking: walking,
                hurt: !dead && escort.HurtAnimationRemaining > 0f, dead: dead);
        }
    }

    /// <summary>Smallest movement in one fixed step that plays the escort's walk cycle, in metres.</summary>
    private const float EscortWalkEpsilonMeters = 0.01f;

    private bool IsNpcSpeaking(string npcId) => _rpg?.ActiveModal switch
    {
        RpgModalKind.Dialogue => string.Equals(_rpg.Dialogue.CurrentLine?.SpeakerNpcId, npcId, StringComparison.Ordinal),
        RpgModalKind.Shop => _rpg.Data.Shops.TryGetValue(_rpg.ActiveShopId, out var shop)
                             && string.Equals(shop.NpcId, npcId, StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>
    /// The other sheets of a boss that changes body (<c>behavior_json.sprite_sheets</c>, V106), next to its catalogued
    /// sheet, or null for any other enemy (or if one of them cannot be read: the boss then keeps the mass sheet).
    /// </summary>
    private BossFormSheets? LoadBossFormSheets(EnemyUnit enemy, SpriteSheet mass, string spriteAssetId)
    {
        if (_assets is null || !enemy.Definition.IsBoss
            || _rpg?.GetBossEncounter(enemy.Definition.Id)?.SpriteSheets is not { } stems)
            return null;
        if (_bossFormSheets.TryGetValue(enemy.Definition.Id, out var cached))
            return cached;

        string folder = Path.GetDirectoryName(_assets.ResolveSpriteSheet(spriteAssetId, enemy.Definition.Id)) ?? string.Empty;
        var forms = TryLoadSheet(() => Path.Combine(folder, stems.Forms + ".png"));
        var transition = TryLoadSheet(() => Path.Combine(folder, stems.Transition + ".png"));
        var core = TryLoadSheet(() => Path.Combine(folder, stems.Core + ".png"));
        var sheets = forms is not null && transition is not null && core is not null
            ? new BossFormSheets(mass, forms, transition, core)
            : null;
        _bossFormSheets[enemy.Definition.Id] = sheets;
        return sheets;
    }

    private const int AmbientFaunaSeed = 110;

    /// <summary>
    /// The harpy eagle, king vulture, jaguar and barn owl (V110). They need the content database for their numbers; the
    /// species whose sheet cannot be read are raised but not drawn.
    /// </summary>
    private void CreateAmbientFauna()
    {
        if (_gameData is null)
            return;

        var sheets = new Dictionary<FaunaSpecies, SpriteSheet>();
        foreach (var (species, stem) in new[]
                 {
                     (FaunaSpecies.Jaguar, "fauna_jaguar_sheet"), (FaunaSpecies.HarpyEagle, "fauna_harpy_eagle_sheet"),
                     (FaunaSpecies.KingVulture, "fauna_king_vulture_sheet"), (FaunaSpecies.BarnOwl, "fauna_barn_owl_sheet"),
                 })
        {
            if (TryLoadSheet(() => Path.Combine(_contentRoot, "Sprites", "Fauna", stem + ".png")) is { } sheet)
                sheets[species] = sheet;
        }
        if (sheets.Count == 0)
            return;

        var tuning = new AmbientFaunaTuning(
            _gameData.GetConstant(BalanceKeys.FaunaSpawnIntervalSeconds),
            _gameData.GetConstant(BalanceKeys.FaunaFlyoverAltitudeMeters),
            _gameData.GetConstant(BalanceKeys.FaunaFlyoverSpeedMps),
            _gameData.GetConstant(BalanceKeys.FaunaGroundSpawnRadiusMeters),
            _gameData.GetConstant(BalanceKeys.FaunaDespawnRadiusMeters),
            _gameData.GetConstant(BalanceKeys.FaunaJaguarFleeRadiusMeters),
            _gameData.GetConstant(BalanceKeys.FaunaJaguarFleeSpeedMps),
            _gameData.GetConstant(BalanceKeys.FaunaOwlWatchRadiusMeters),
            _gameData.GetConstant(BalanceKeys.FaunaOwlFlyAwayRadiusMeters));
        _fauna = new AmbientFaunaSimulation(tuning, AmbientFaunaSeed, IsOpenGroundForFauna);
        _faunaView = new AmbientFaunaView(sheets);
    }

    private bool IsOpenGroundForFauna(float x, float z)
    {
        foreach (var region in _layout.Regions)
            if (region.Bounds.Contains(x, z))
                return _terrain.GetBlockingWaterDepth(x, z) < 0.1f && _spatial.QueryStaticBlockersNear(x, z, 0.6f).Count == 0;
        return false;
    }

    /// <summary>Steps the ambient fauna on simulated time; it stays quiet while the player fights or a modal is open.</summary>
    private void UpdateAmbientFauna(float simulatedDeltaSeconds)
    {
        if (_fauna is null || _faunaView is null || _rpg is null)
            return;
        var player = new Vector2(_player.Position.X, _player.Position.Z);
        bool quiet = _rpg.IsPlayerInCombat || _rpg.ActiveModal != RpgModalKind.None;
        _fauna.Update(simulatedDeltaSeconds, player, _timeOfDay.NightFactor, quiet);
        _faunaView.Update(simulatedDeltaSeconds, _fauna.Animals);
    }

    private SpriteSheet? TryLoadSheet(Func<string> resolvePath)
    {
        try
        {
            string path = resolvePath();
            var sheet = _scope!.Track(SpriteSheetLoader.Load(_device, path));
            _log.Info("Sprites", $"Loaded spritesheet {Path.GetFileName(path)} ({sheet.Clips.Count} clips, {sheet.Directions} directions).");
            return sheet;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                       or System.Text.Json.JsonException or KeyNotFoundException)
        {
            _log.Warn("Sprites", $"Spritesheet unavailable, using placeholder: {ex.Message}");
            return null;
        }
    }

    private void OpenModal(RpgModalKind modal)
    {
        if (_rpg is null) return;
        _rpg.ActiveModal = modal;
        if (modal == RpgModalKind.WorldMap)
        {
            var orderedZones = _rpg.Data.Zones.Values.OrderBy(z => z.UnlockOrder).ToArray();
            int currentIdx = Array.FindIndex(orderedZones, z => string.Equals(z.Id, _rpg.CurrentZoneId, StringComparison.Ordinal));
            _rpg.ModalSelectionIndex = currentIdx >= 0 ? currentIdx : 0;
        }
        else
        {
            _rpg.ModalSelectionIndex = 0;
        }
        _events.Publish(new UiFeedback(UiSound.Select));
    }
}
