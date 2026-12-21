using System.Globalization;
using System.Text.Json;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Core.Abilities;
using AmazoniaSombria.Core.Abilities.Npc;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Dialogue;
using AmazoniaSombria.Core.Economy;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using AmazoniaSombria.Core.Missions;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Progression;
using AmazoniaSombria.Core.Session;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public enum RpgModalKind
{
    None,
    ClassSelection,
    Dialogue,
    Bag,
    WorldMap,
    SkillTree,
    Journal,
    Shop,
    Campfire,
    AshRite,
    Loot,
    NatureNote,
}

public sealed record WorldInteractable(
    string Id,
    string Kind,
    string DisplayName,
    Vector3 Position,
    Color PlaceholderColor,
    float RadiusMeters = 2.6f)
{
    public WorldInteractionKey Key => new(Kind, Id, Position);
}

public readonly record struct WorldInteractionKey(string Kind, string Id, Vector3 Position);

public sealed class EnemyUnit
{
    public Actor Actor { get; }
    public EnemyStateMachine Brain { get; }
    public EnemyDefinition Definition { get; }
    public EnemyBehaviorProfile Profile { get; }
    public AwarenessMeter Awareness { get; }
    public BossPhaseMachine? BossPhases { get; }
    public string? ActiveBossSpecialId { get; set; }
    public float BossSpecialWindupRemainingSeconds { get; set; }
    public float BossSpecialWindupDurationSeconds { get; set; }
    public Vector3 BossSpecialDirection { get; set; }
    public float BossLungeRemainingSeconds { get; set; }
    public Vector3 BossLungeVelocity { get; set; }
    public bool BossLungeHitApplied { get; set; }
    public bool IsBossSpecialWindup => BossSpecialWindupRemainingSeconds > 0f;
    public bool IsBossSpecialBeamCharge => BossSpecialWindupRemainingSeconds > 0f &&
        string.Equals(ActiveBossSpecialId, BossEncounterProfile.DeadLightsBeamAttackId, StringComparison.Ordinal);
    public Vector3 LastPoisonTrailPosition { get; set; }
    public float PoisonTrailDistanceMeters { get; set; }

    public EnemyUnit(
        Actor actor,
        EnemyStateMachine brain,
        EnemyDefinition definition,
        EnemyBehaviorProfile profile,
        AwarenessMeter awareness,
        BossPhaseMachine? bossPhases = null)
    {
        Actor = actor;
        Brain = brain;
        Definition = definition;
        Profile = profile;
        Awareness = awareness;
        BossPhases = bossPhases;
        LastPoisonTrailPosition = actor.Position;
    }
}

/// <summary>A short-lived toxic patch placed along the Anhangá's 2A walking path.</summary>
public sealed class BossPoisonTrailPatch
{
    public ActorId SourceActorId { get; }
    public Vector3 Position { get; }
    public float RadiusMeters { get; }
    public float LifetimeSeconds { get; }
    public float RemainingSeconds { get; set; }

    public BossPoisonTrailPatch(ActorId sourceActorId, Vector3 position, float radiusMeters, float lifetimeSeconds)
    {
        SourceActorId = sourceActorId;
        Position = position;
        RadiusMeters = radiusMeters;
        LifetimeSeconds = lifetimeSeconds;
        RemainingSeconds = lifetimeSeconds;
    }
}

public sealed class EnemyProjectile
{
    public ActorId SourceId { get; }
    public ActorId TargetId { get; }
    public Vector3 Position { get; set; }

    /// <summary>Position at the start of the current fixed step, for the interpolated draw (§6.1).</summary>
    public Vector3 PreviousPosition { get; private set; }
    public Vector3 Velocity { get; }
    public float Damage { get; }
    public float RemainingRangeMeters { get; set; }
    public bool IsMistBolt { get; }
    public bool IsToxicSap { get; }

    public EnemyProjectile(ActorId sourceId, ActorId targetId, Vector3 origin, Vector3 velocity, float damage, float maxRangeMeters, bool isMistBolt = false, bool isToxicSap = false)
    {
        SourceId = sourceId;
        TargetId = targetId;
        Position = origin;
        PreviousPosition = origin;
        Velocity = velocity;
        Damage = damage;
        RemainingRangeMeters = maxRangeMeters;
        IsMistBolt = isMistBolt;
        IsToxicSap = isToxicSap;
    }

    /// <summary>Called once at the start of every fixed step, before the projectile moves.</summary>
    public void BeginFixedStep() => PreviousPosition = Position;

    public Vector3 GetInterpolatedPosition(float alpha) => Vector3.Lerp(PreviousPosition, Position, Math.Clamp(alpha, 0f, 1f));
}

public sealed record DestructiblePropUnit(PropPlacement Placement, Actor Actor);

public sealed class EscortUnit
{
    public string EscortId { get; }
    public Actor Actor { get; }
    public Vector3 SpawnPosition { get; }
    public Vector3 DestinationPosition { get; }
    public bool IsFollowing { get; set; }
    public bool IsRescued { get; set; }
    public float DeathAnimationRemaining { get; set; } = -1f;
    public float WaveSpawnRemaining { get; set; }
    public IReadOnlyList<Vector3> Route { get; set; } = Array.Empty<Vector3>();
    public int RouteIndex { get; set; }
    public float RouteRetrySeconds { get; set; }
    public float HurtAnimationRemaining { get; set; }

    public EscortUnit(string escortId, Actor actor, Vector3 spawnPosition, Vector3 destinationPosition)
    {
        EscortId = escortId;
        Actor = actor;
        SpawnPosition = spawnPosition;
        DestinationPosition = destinationPosition;
    }
}

/// <summary>
/// Art-independent playable RPG controller wiring all Core domain systems to the live Client scene.
/// Renders via procedural/colored placeholders until spritesheets arrive (D2).
/// </summary>
public sealed partial class RpgSessionController : IDisposable
{
    private readonly GameDataSet _data;
    private readonly EventBus _events;
    private readonly ITextProvider _text;
    private readonly ITerrainQuery _terrain;
    private readonly WorldLayout _layout;
    private readonly RegionMap _regions;
    private readonly WaterWadingRules? _wading;
    private readonly Func<float>? _getTimeOfDayHours;
    private readonly Func<float>? _getGameplayHours;
    private readonly Func<float>? _getSeasonNormalizedYear;
    private readonly string _gameVersion;
    private readonly Random _rng = new();
    private readonly List<IDisposable> _subscriptions = new();

    public ActorRegistry Actors { get; } = new();
    public CombatResolver Combat { get; }
    public AbilityCaster AbilityCaster { get; }
    public PlayerProgressionState Progression { get; } = new();
    public Bag Bag { get; } = new(Bag.DefaultCapacity);
    public Equipment Equipment { get; } = new();
    public ToolBelt Tools { get; } = new();
    public Wallet Wallet { get; } = new(initialAmber: 50);
    public ShopState ShopState { get; } = new();

    /// <summary>Shared cooldown between extract uses (V04); the HUD reads its remaining time and progress.</summary>
    public ConsumableCooldown ExtractCooldown { get; } = new();
    public RootSealSet RootSeals { get; }
    public MissionRunner Missions { get; }
    public DialogueRunner Dialogue { get; } = new();

    /// <summary>Map pickups and Fear Traces: availability, what was taken, what is regrowing (§8.20.12).</summary>
    public CollectibleSet Collectibles { get; }

    /// <summary>Active timed gathering channel for world pickups (3–6 s random; boss drops stay instant).</summary>
    public PickupChannelState PickupChannel { get; } = new();
    public SpawnDirector Spawns { get; }

    /// <summary>Mission status lookup as one cached delegate, so per-frame callers allocate nothing.</summary>
    public Func<string, MissionStatus> MissionStatusOf { get; }

    private int _collectiblesSyncedVersion = -1;
    private int _missionStamp;
    private int _syncedMissionStamp = -1;
    private string? _lastDynamicObjectiveId;
    private readonly List<string> _pendingMissionRewards = new();
    private readonly DerivedStats _stats;
    private readonly Func<Vector3, Vector3>? _applyPlayerKnockback;

    public Actor PlayerActor { get; private set; } = null!;
    public DifficultyPresetDefinition Difficulty => Session.Difficulty;
    public bool IsDevMode { get; }
    public List<EnemyUnit> Enemies { get; } = new();
    public List<EnemyProjectile> Projectiles { get; } = new();
    public List<PlayerProjectile> PlayerProjectiles { get; } = new();
    public List<DestructiblePropUnit> DestructibleProps { get; } = new();
    public List<WorldInteractable> Interactables { get; } = new();

    private readonly Dictionary<string, DestructiblePropUnit> _destructiblePropsByName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _alignedSealStones = new(StringComparer.Ordinal);
    private readonly WorldOcclusionQuery _occlusion;
    private readonly ISpatialQuery _spatial;
    private readonly Func<Actor, Vector3, Vector3> _resolveNpcMovement;
    private bool _hasCompletedInitialSpawn;
    private readonly MissionWorldBindings _missionWorld;
    private readonly Dictionary<string, BossEncounterProfile> _bossEncounters = new(StringComparer.Ordinal);
    private string? _spawnedBossObjectiveId;
    private float _smokeGourdCooldown;
    private float _stealthSpottedToastCooldown;

    public EscortUnit? ActiveEscort { get; private set; }
    public bool PlayerIsInCover { get; private set; }
    /// <summary>Unseen by enemies: under an invisibility effect (the spore cloud) or concealed in cover (V98).</summary>
    public bool PlayerIsInvisible => PlayerActor.StatusEffects.Has(StatusEffectKind.Invisible) || IsConcealedByCover;

    /// <summary>
    /// Inside a bush and not given away: attacking, casting or being hit shows the player for
    /// <c>cover_reveal_after_action_s</c> (V98).
    /// </summary>
    public bool IsConcealedByCover =>
        PlayerIsInCover && _coverRevealRemaining <= 0f && !IsPlayerDying && PlayerActor.Health is { IsAlive: true };

    private float _coverRevealRemaining;
    private bool _wasConcealedByCover;
    private readonly float _coverRevealAfterActionSeconds;
    public float HighestEnemyAwareness { get; private set; }
    public float SmokeGourdCooldownRemaining => _smokeGourdCooldown;
    public bool IsSealStoneAligned(PropPlacement prop) => _missionWorld.IsAligned(prop, _alignedSealStones);

    /// <summary>The loaded Tiled world (§8.20): positions of fires, seals and objective markers for the map screen.</summary>
    public WorldLayout Layout => _layout;

    public RpgModalKind ActiveModal { get; set; } = RpgModalKind.None;
    public NatureEntry? ActiveNatureEntry { get; private set; }
    public int ModalSelectionIndex { get; set; }
    public string ActiveShopId { get; private set; } = string.Empty; // set by the shopkeeper the player talks to

    /// <summary>
    /// The session bookkeeping that needs no Client type (slot, profile, difficulty, played time, zone, campfires,
    /// respawn point, deaths, death countdown; <c>Core/Session/GameSession</c>, PI-1). The members below forward to it.
    /// </summary>
    public GameSession Session { get; }

    public string ActiveCampfireId => Session.ActiveCampfireId;
    public string CurrentZoneId => Session.CurrentZoneId;
    public string ProfileName => Session.ProfileName;
    public Vector3 InitialPlayerPosition => Session.InitialPlayerPosition;
    public Vector3 RespawnPosition => Session.RespawnPosition;
    public double PlayedSeconds => Session.PlayedSeconds;
    public int DeathCount => Session.DeathCount;
    public string? ToastMessage { get; private set; }
    public float ToastRemainingSeconds { get; private set; }

    /// <summary>True during the death sequence: the player lies dead and input is ignored until respawn.</summary>
    public bool IsPlayerDying => Session.IsDying;

    // Basic attack and death timings (balance_constants, read once).
    private readonly float _basicAttackDamage;
    private readonly float _basicAttackRangeMeters;
    private readonly float _basicAttackArcCos;
    private readonly float _basicAttackKnockbackMeters;
    private readonly float _basicAttackWindupSeconds;
    private readonly float _basicAttackCooldownSeconds;
    private readonly float _deathSequenceSeconds;
    private readonly float _trainingPostMaxHealth;
    private readonly float _enemyProjectileSpeedMps;
    private readonly float _enemyProjectileHitRadiusMeters;
    private readonly float _playerProjectileHitRadiusMeters;
    private readonly HitStopTuning _hitStop;
    private readonly float _stealthFillRate;
    private readonly float _stealthDecayRate;
    private readonly float _enemyProvokedMemorySeconds;
    private readonly float _escortMaxHealth;
    private readonly float _escortFollowSpeedMps;
    private readonly float _escortWaveIntervalSeconds;
    private readonly int _escortWaveMaxAlive;
    private readonly float _escortWaveMinRadius;
    private readonly float _escortWaveMaxRadius;
    private readonly float _escortDeathAnimationSeconds;
    private readonly float _escortHurtAnimationSeconds;
    private readonly float _bossScreamCooldownSeconds;
    private readonly float _bossScreamRadiusMeters;
    private readonly float _enemyAttackKnockbackMeters;
    private readonly float _slowMoveSpeedFloor;
    private readonly float _rangedBasicKnockbackMult;
    private readonly float _campfireRecoveryDelaySeconds;
    private readonly float _campfireRecoveryDurationSeconds;
    private readonly float _campfireRecoveryRadiusMeters;

    private readonly List<Actor> _separationBuffer = new();
    private readonly ActorSeparation _actorSeparation = new();
    private readonly ActivitySet _activity;
    private readonly Dictionary<string, WeaponCombatProfile> _weaponProfiles = new(StringComparer.Ordinal);
    private readonly WeaponCombatProfile _unarmedProfile;
    private float _basicAttackCooldown;
    private float _movementLockRemaining;
    private bool _autoAttackEngaged;
    private float _pendingAttackRemaining = -1f; // < 0: no swing waiting to resolve
    private Vector3 _pendingAttackDirection;
    private float _pendingAttackTargetRangeMeters;
    private Actor? _pendingAttackTarget;
    private string? _pendingAttackWeaponId;
    private WeaponCombatProfile _pendingAttackProfile;
    private int _pendingAttackVariation;
    private int _lastAttackVariation = -1;
    private int _nextPlayerProjectileId = 1;
    private Vector3? _pendingTeleportTarget;
    private Vector3? _previousCampfireRecoveryPosition;
    private float _stationaryCampfireSeconds;

    /// <summary>True while a melee attack, an unmarked ranged shot or a skill cast plants the player's feet and blocks walking.</summary>
    public bool IsActionMovementLocked => _movementLockRemaining > 0f;

    /// <summary>True while firing a ranged basic attack on the move (slows walking and disables sprint to prevent infinite kiting).</summary>
    public bool IsRangedMovingShotActive => _basicAttackCooldown > 0f && !IsActionMovementLocked;

    /// <summary>True while auto-attack is engaged on the currently marked target (started by clicking Attack on an enemy).</summary>
    public bool IsAutoAttackEngaged => _autoAttackEngaged;

    /// <summary>True when the currently equipped weapon is melee (used to disengage melee auto-attack when walking away).</summary>
    public bool IsEquippedWeaponMelee => ResolveEquippedWeaponProfile(out _).CombatRange == WeaponCombatRange.Melee;

    /// <summary>Current basic attack speed multiplier from Dexterity, weapon, and unlocked passives.</summary>
    public float CurrentAttackSpeedMultiplier
    {
        get
        {
            var profile = ResolveEquippedWeaponProfile(out _);
            float passiveBonus = PassiveModifiers.Compute(PlayerActor, AbilityCaster.Catalog, string.Empty).AttackSpeedBonus;
            return _stats.AttackSpeedMultiplier(PlayerActor.Attributes, profile.AttackSpeedBonus, passiveBonus);
        }
    }

    /// <summary>Current basic attacks per second for the Bornal character sheet.</summary>
    public float CurrentAttacksPerSecond =>
        DerivedStats.AttacksPerSecond(_basicAttackCooldownSeconds, CurrentAttackSpeedMultiplier);

    /// <summary>Stops continuous auto-attack without clearing the marked target.</summary>
    public void DisengageAutoAttack() => _autoAttackEngaged = false;

    /// <summary>Movement speed multiplier applied while firing a ranged basic attack on the move.</summary>
    public float RangedAttackMoveSpeedMult { get; private set; } = 0.60f;

    /// <summary>True while any living enemy is actively chasing, attacking, or recovering against the player.</summary>
    public bool IsPlayerInCombat
    {
        get
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                var u = Enemies[i];
                if (u.Actor.Health is { IsAlive: true } &&
                    u.Brain.CurrentStateId is EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover)
                    return true;
            }
            return false;
        }
    }

    /// <summary>Currently marked combat target (allows moving while attacking with ranged weapons).</summary>
    public ActorId? MarkedTargetId { get; private set; }

    /// <summary>Horizontal direction of the most recent basic attack.</summary>
    public Vector3 LastBasicAttackDirection { get; private set; }

    /// <summary>Releases the action movement lock immediately (e.g. when dodging or leaping).</summary>
    public void ClearMovementLock() => _movementLockRemaining = 0f;

    /// <summary>Catalog id of the Totem dos 5 Caminhos: the map's Prop with it becomes the class-choice interactable.</summary>
    public const string TotemAssetId = "str_five_paths_totem";
    public const string TotemInteractableId = "totem_paths";
    public const string NatureInteractableKind = "nature";

    /// <summary>
    /// Registers curated representative forest specimens as subtle, inspectable world interactables without polluting
    /// the map or stealing priority from gameplay interactions.
    /// </summary>
    public void RegisterNatureInteractables(IReadOnlyList<NatureSpecimen> specimens)
    {
        ArgumentNullException.ThrowIfNull(specimens);
        Interactables.RemoveAll(static i => i.Kind == NatureInteractableKind);
        for (int i = 0; i < specimens.Count; i++)
        {
            var s = specimens[i];
            if (!NatureLoreCatalog.TryGet(s.NatureId, out var entry))
                continue;
            Interactables.Add(new WorldInteractable(
                s.NatureId,
                NatureInteractableKind,
                _text.Get(entry.NameKey),
                s.Position,
                new Color(118, 172, 114),
                s.InteractionRadiusMeters));
        }
    }

    public RpgSessionController(
        GameDataSet data,
        EventBus events,
        ITextProvider text,
        ITerrainQuery terrain,
        WorldLayout layout,
        ISpatialQuery spatial,
        ISaveRepository? saves,
        Vector3 spawnPosition,
        string gameVersion,
        string? defaultDifficultyId = null,
        int saveSlotIndex = 1,
        SessionSnapshot? loadedSnapshot = null,
        Func<float>? getTimeOfDayHours = null,
        Func<float>? getGameplayHours = null,
        Func<Vector3, Vector3>? applyPlayerDisplacement = null,
        ILog? log = null,
        bool automaticSaves = true,
        bool devModeEnabled = false,
        Func<float>? getSeasonNormalizedYear = null,
        Func<Vector3, Vector3>? applyPlayerKnockback = null)
    {
        IsDevMode = devModeEnabled;
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _events = events ?? throw new ArgumentNullException(nameof(events));
        _text = text ?? throw new ArgumentNullException(nameof(text));
        _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
        _layout = layout ?? throw new ArgumentNullException(nameof(layout));
        _spatial = spatial ?? throw new ArgumentNullException(nameof(spatial));
        _resolveNpcMovement = ResolveNpcMovement;
        _regions = new RegionMap(layout.Regions);
        string? effectiveDiff = loadedSnapshot?.DifficultyId ?? defaultDifficultyId;
        var difficulty = effectiveDiff is not null && _data.DifficultyPresets.TryGetValue(effectiveDiff, out var diff)
            ? diff
            : CampaignStart.NeutralDifficulty(_data);
        // A new journey starts in the first zone, at its campfire; a loaded snapshot replaces both (ApplySnapshot).
        Session = new GameSession(
            saveSlotIndex,
            difficulty,
            CampaignStart.StartingZone(data).Id,
            CampaignStart.StartingCampfire(data).Id,
            spawnPosition);
        _wading = WaterWadingRules.FromBalance(data.BalanceConstants);
        _getTimeOfDayHours = getTimeOfDayHours;
        _getGameplayHours = getGameplayHours;
        _getSeasonNormalizedYear = getSeasonNormalizedYear;
        float autosaveInterval = data.GetConstant(BalanceKeys.AutosaveIntervalSeconds);
        Saves = new SaveService(saves, CaptureSnapshot, log, automaticSaves, autosaveInterval);
        _gameVersion = gameVersion;

        _stats = DerivedStats.FromData(_data);
        _applyPlayerKnockback = applyPlayerKnockback ?? applyPlayerDisplacement;
        _basicAttackDamage = _data.GetConstant(BalanceKeys.BasicAttackDamage);
        _basicAttackRangeMeters = _data.GetConstant(BalanceKeys.BasicAttackRangeMeters);
        _unarmedProfile = WeaponCombatProfile.Resolve(null, _data, _basicAttackRangeMeters);
        foreach (var item in _data.Items.Values)
        {
            if (item.EquipmentSlot == "weapon")
                _weaponProfiles.Add(item.Id, WeaponCombatProfile.Resolve(item, _data, _basicAttackRangeMeters));
        }
        _activity = new ActivitySet(
            _data.GetConstant(BalanceKeys.ActorActivityRadiusMeters),
            _data.GetConstant(BalanceKeys.ActorActivityHysteresisMeters));
        _basicAttackArcCos = _data.GetConstant(BalanceKeys.BasicAttackArcCos);
        _basicAttackKnockbackMeters = _data.GetConstant(BalanceKeys.BasicAttackKnockbackMeters);
        _rangedBasicKnockbackMult = _data.GetConstant(BalanceKeys.BasicAttackRangedKnockbackMult);
        _campfireRecoveryDelaySeconds = _data.GetConstant(BalanceKeys.CampfireRecoveryDelaySeconds);
        _coverRevealAfterActionSeconds = _data.GetConstant(BalanceKeys.CoverRevealAfterActionSeconds);
        _campfireRecoveryDurationSeconds = _data.GetConstant(BalanceKeys.CampfireRecoveryDurationSeconds);
        _campfireRecoveryRadiusMeters = _data.GetConstant(BalanceKeys.CampfireRecoveryRadiusMeters);
        _basicAttackWindupSeconds = _data.GetConstant(BalanceKeys.BasicAttackWindupSeconds);
        _basicAttackCooldownSeconds = _data.GetConstant(BalanceKeys.BasicAttackCooldownSeconds);
        RangedAttackMoveSpeedMult = _data.GetConstant(BalanceKeys.RangedAttackMoveSpeedMult);
        _deathSequenceSeconds = _data.GetConstant(BalanceKeys.PlayerDeathSequenceSeconds);
        _trainingPostMaxHealth = _data.GetConstant(BalanceKeys.TrainingPostMaxHealth);
        _enemyProjectileSpeedMps = _data.GetConstant(BalanceKeys.EnemyProjectileSpeedMps);
        _enemyProjectileHitRadiusMeters = _data.GetConstant(BalanceKeys.EnemyProjectileHitRadiusMeters);
        _playerProjectileHitRadiusMeters = _data.GetConstant(BalanceKeys.PlayerProjectileHitRadiusMeters);
        _hitStop = HitStopTuning.FromData(_data);
        _stealthFillRate = _data.GetConstant(BalanceKeys.StealthAwarenessFillRate);
        _stealthDecayRate = _data.GetConstant(BalanceKeys.StealthAwarenessDecayRate);
        _enemyProvokedMemorySeconds = _data.GetConstant(BalanceKeys.EnemyProvokedMemorySeconds);
        float coverRevealDist = _data.GetConstant(BalanceKeys.StealthCoverRevealDistanceMeters);
        _escortMaxHealth = _data.GetConstant(BalanceKeys.EscortMaxHealth);
        _escortFollowSpeedMps = _data.GetConstant(BalanceKeys.EscortFollowSpeedMps);
        _escortWaveIntervalSeconds = _data.GetConstant(BalanceKeys.EscortWaveIntervalSeconds);
        _escortWaveMaxAlive = (int)_data.GetConstant(BalanceKeys.EscortWaveMaxAlive);
        _escortWaveMinRadius = _data.GetConstant(BalanceKeys.EscortWaveMinRadiusMeters);
        _escortWaveMaxRadius = _data.GetConstant(BalanceKeys.EscortWaveMaxRadiusMeters);
        _escortDeathAnimationSeconds = _data.GetConstant(BalanceKeys.EscortDeathAnimationSeconds);
        _escortHurtAnimationSeconds = _data.GetConstant(BalanceKeys.EscortHurtAnimationSeconds);
        _bossScreamCooldownSeconds = _data.GetConstant(BalanceKeys.BossVoiceEchoScreamCooldownSeconds);
        _bossScreamRadiusMeters = _data.GetConstant(BalanceKeys.BossVoiceEchoScreamRadiusMeters);
        _enemyAttackKnockbackMeters = _data.GetConstant(BalanceKeys.EnemyAttackKnockbackMeters);
        _slowMoveSpeedFloor = _data.GetConstant(BalanceKeys.SlowMoveSpeedFloor);
        _occlusion = new WorldOcclusionQuery(layout.Blockers, layout.Cover, coverRevealDist, _spatial);
        // Every behavior_json parsed once (R1-10): strict in DEBUG, lenient in Release; adds and successors validated.
        _enemyBehaviors = EnemyBehaviorCatalog.Build(_data, EnemyBehaviorCatalog.DefaultMode, log);
        foreach (var (enemyId, behavior) in _enemyBehaviors.Rows)
        {
            if (behavior.Boss is { } encounter)
                _bossEncounters.Add(enemyId, encounter);
        }
        InitializeBossArenas();
        _missionWorld = new MissionWorldBindings(_data, layout, id =>
            _bossEncounters.TryGetValue(id, out var profile) && profile.SpawnOnObjective);

        Combat = new CombatResolver(_data, Actors, _events, _rng, MoveActorByKnockback);
        AbilityCaster = new AbilityCaster(_data, AbilityRegistry.CreateDefault(), _events,
            (actor, displacement) => actor == PlayerActor && applyPlayerDisplacement is not null
                ? applyPlayerDisplacement(displacement)
                : ResolveNpcMovement(actor, actor.Position + displacement),
            StrikeRaycast,
            log);
        ItemEffects = ItemEffectCatalog.Build(_data, ItemEffectCatalog.DefaultMode, log);
        _npcAbilities = new NpcAbilityDirector(
            NpcAbilityCatalog.Build(_data, NpcAbilityRegistry.CreateDefault(), SkillEffectCatalog.DefaultMode, log),
            _events,
            new NpcAbilityGround(this));
        RootSeals = new RootSealSet(_data, layout.RootSeals, _terrain.GetHeight);
        Missions = new MissionRunner(_data, _events, RootSeals, new ObjectiveGoals(_data, _missionWorld),
            new SessionObjectiveStateProbe(Progression, Bag));
        _missionClock = new MissionClock(_data);
        Collectibles = new CollectibleSet(layout.Pickups, layout.Clues, _data.GetConstant(BalanceKeys.PickupRespawnSeconds));
        Spawns = new SpawnDirector(layout.Spawners);
        Spawns.SetMissionGate(id => Missions.GetStatus(id) is MissionStatus.Active or MissionStatus.Completed);
        MissionStatusOf = Missions.GetStatus;

        InitializePlayer(spawnPosition);
        SpawnWorldContent();

        _subscriptions.Add(Missions.AttachToEventBus());
        _subscriptions.Add(_events.Subscribe<LevelUp>(_ =>
        {
            RefreshPlayerVitals(healDelta: true);
            ShowToast(_text.Get("ui.toast.level_up"));
        }));
        _subscriptions.Add(_events.Subscribe<ClueDiscovered>(_ => ShowToast(_text.Get("ui.toast.clue_added"))));
        _subscriptions.Add(_events.Subscribe<MissionStarted>(OnMissionStarted));
        _subscriptions.Add(_events.Subscribe<MissionRetried>(OnMissionRetried));
        _subscriptions.Add(_events.Subscribe<BasicAttackStarted>(e => RevealFromCover(e.Attacker)));
        _subscriptions.Add(_events.Subscribe<AbilityCast>(e => RevealFromCover(e.Caster)));
        _subscriptions.Add(_events.Subscribe<MissionCompleted>(OnMissionCompleted));
        // Mission-bound pickups and Fear Traces appear and disappear with their mission (§8.20.12).
        _subscriptions.Add(_events.Subscribe<MissionStarted>(_ => _missionStamp++));
        _subscriptions.Add(_events.Subscribe<MissionCompleted>(_ => _missionStamp++));
        _subscriptions.Add(_events.Subscribe<ActorKilled>(OnActorKilled));
        _subscriptions.Add(_events.Subscribe<DamageApplied>(OnDamageApplied));

        if (loadedSnapshot is not null)
        {
            ApplySnapshot(loadedSnapshot);
            // The initial spawn ran before the save's missions were known: fill the spawners their progress opens.
            Spawns.SetTimeOfDay(EvaluateBreu(), _isEnemyNightOnly);
            foreach (var slot in Spawns.CollectGatedSlotsToPopulate())
                SpawnSlotEnemy(slot);
        }
        else if (Missions.GetAvailableMissions().FirstOrDefault(mission => mission.IsMainStory) is { } firstMission)
            Missions.TryStartMission(firstMission.Id);

        _hasCompletedInitialSpawn = true;
    }

    public GameDataSet Data => _data;

    /// <summary>Every save of this session (campfire, session end, respawn, autosave) goes through here (D38).</summary>
    public SaveService Saves { get; }

    public void Dispose()
    {
        for (int i = 0; i < _subscriptions.Count; i++)
            _subscriptions[i].Dispose();
        _subscriptions.Clear();
    }

    public void ShowToast(string message, float seconds = 3.2f)
    {
        ToastMessage = message;
        ToastRemainingSeconds = seconds;
    }

    /// <summary>
    /// The player's KinematicController started a dodge: it owns the dodge cooldown and the i-frame length
    /// (R4-17), and the session mirrors those i-frames onto Health so CombatResolver honours them.
    /// </summary>
    public void NotifyDodgeStarted(float invulnerabilitySeconds)
    {
        PlayerActor.Health?.GrantInvulnerabilityUntil(Session.SimulatedSeconds + invulnerabilitySeconds);
        _pendingAttackRemaining = -1f; // dodging cancels a swing still in windup
    }

    public void NotifyJumpStarted()
    {
        _pendingAttackRemaining = -1f; // leaping cancels a swing still in windup
    }

    /// <summary>Blocker test between two ground points for ability hit shapes (GridRaycaster at chest height).</summary>
    private bool StrikeRaycast(Vector3 from, Vector3 to, out float hitFraction) =>
        GridRaycaster.TryGetFirstHit(_spatial, from + Vector3.Up, to + Vector3.Up, out hitFraction);

    /// <summary>Knockback goes through the movement owner so pushed actors respect collision (V12).</summary>
    private Vector3 MoveActorByKnockback(Actor actor, Vector3 displacement) =>
        actor == PlayerActor && _applyPlayerKnockback is not null
            ? _applyPlayerKnockback(displacement)
            : ResolveNpcMovement(actor, actor.Position + displacement);

    private void RevealFromCover(ActorId actor)
    {
        if (actor == PlayerActor.Id)
            _coverRevealRemaining = _coverRevealAfterActionSeconds;
    }

    private void TickCoverConcealment(float dt)
    {
        if (_coverRevealRemaining > 0f)
            _coverRevealRemaining = MathF.Max(0f, _coverRevealRemaining - dt);

        bool concealed = IsConcealedByCover;
        if (concealed && !_wasConcealedByCover)
            _events.Publish(new PlayerConcealed(PlayerActor.Position));
        _wasConcealedByCover = concealed;
    }

    private void TickCampfireRecovery(float dt, Vector3 playerPosition)
    {
        if (IsPlayerInCombat)
        {
            _stationaryCampfireSeconds = 0f;
            return;
        }

        bool nearFire = _layout.Campfires.Any(fire =>
        {
            Vector2 delta = new(playerPosition.X - fire.Position.X, playerPosition.Z - fire.Position.Y);
            return delta.LengthSquared() <= _campfireRecoveryRadiusMeters * _campfireRecoveryRadiusMeters;
        });
        bool stationary = _previousCampfireRecoveryPosition is { } previous &&
            HorizontalDistance(previous, playerPosition) <= 0.01f;
        _previousCampfireRecoveryPosition = playerPosition;

        if (!nearFire || !stationary || IsPlayerDying || PlayerActor.Health is not { IsAlive: true })
        {
            _stationaryCampfireSeconds = 0f;
            return;
        }

        _stationaryCampfireSeconds += dt;
        if (_stationaryCampfireSeconds <= _campfireRecoveryDelaySeconds)
            return;

        float rate = PlayerActor.Health.Max / _campfireRecoveryDurationSeconds;
        PlayerActor.Health.Restore(rate * dt);
        if (PlayerActor.Sap is { } sap)
            sap.Restore(sap.Max / _campfireRecoveryDurationSeconds * dt);
    }

    /// <summary>Session-step pipeline: the order lives in <see cref="GameSimulation"/> (§6.2, I-7), the phases below.</summary>
    private StepPipeline<SessionStepPhase>? _sessionStep;

    // State handed from one phase of the current session step to the next (set by Update, read by the phases).
    private Vector3 _stepPlayerPosition;
    private float _stepPlayerYaw;
    private bool _stepPlayerSprinting;
    private EquipmentBonuses _stepEquipBonuses;
    private Vector3? _stepTeleportTarget;

    private StepPipeline<SessionStepPhase> CreateSessionStepPipeline()
    {
        var pipeline = GameSimulation.CreateSessionStep()
            .Bind(SessionStepPhase.Clocks, StepClocks)
            .Bind(SessionStepPhase.Cooldowns, StepCooldowns)
            .Bind(SessionStepPhase.PlayerPlacement, StepPlayerPlacement)
            .Bind(SessionStepPhase.WorldContent, StepWorldContent)
            .Bind(SessionStepPhase.PendingBasicAttack, StepPendingBasicAttack)
            .Bind(SessionStepPhase.VitalsAndRewards, StepVitalsAndRewards)
            .Bind(SessionStepPhase.PlayerStatus, StepPlayerStatus)
            .Bind(SessionStepPhase.Abilities, StepAbilities)
            .Bind(SessionStepPhase.DisplacementSync, StepDisplacementSync)
            .Bind(SessionStepPhase.CoverConcealment, TickCoverConcealment)
            .Bind(SessionStepPhase.Enemies, StepEnemies)
            .Bind(SessionStepPhase.Projectiles, StepProjectiles)
            .Bind(SessionStepPhase.Escort, UpdateEscort)
            .Bind(SessionStepPhase.Objectives, StepObjectives)
            .Bind(SessionStepPhase.DeathDetection, StepDeathDetection)
            .Bind(SessionStepPhase.TeleportHandoff, StepTeleportHandoff)
            .Bind(SessionStepPhase.DeathCountdown, StepDeathCountdown);
        pipeline.EnsureComplete();
        return pipeline;
    }

    public void Update(float dt, Vector3 playerPosition, float playerYaw, out Vector3? teleportTarget, bool playerSprinting = false)
    {
        _stepPlayerPosition = playerPosition;
        _stepPlayerYaw = playerYaw;
        _stepPlayerSprinting = playerSprinting;
        _stepTeleportTarget = null;
        _sessionStep ??= CreateSessionStepPipeline();
        _sessionStep.Run(dt);
        teleportTarget = _stepTeleportTarget;
    }

    private void StepClocks(float dt)
    {
        Session.AdvanceTime(dt);

        // Periodic autosave (D39): held back mid-death, then taken right after the respawn.
        Saves.Tick(dt, canSaveNow: !IsPlayerDying && PlayerActor.Health is { IsAlive: true });
    }

    private void StepCooldowns(float dt)
    {
        ExtractCooldown.Tick(dt);
        TickAshRiteChannel(dt);
        if (_smokeGourdCooldown > 0f)
            _smokeGourdCooldown = MathF.Max(0f, _smokeGourdCooldown - dt);
        if (_stealthSpottedToastCooldown > 0f)
            _stealthSpottedToastCooldown = MathF.Max(0f, _stealthSpottedToastCooldown - dt);

        if (ToastRemainingSeconds > 0f)
        {
            ToastRemainingSeconds = MathF.Max(0f, ToastRemainingSeconds - dt);
            if (ToastRemainingSeconds <= 0f)
                ToastMessage = null;
        }

        if (_basicAttackCooldown > 0f)
            _basicAttackCooldown = MathF.Max(0f, _basicAttackCooldown - dt);
        if (_movementLockRemaining > 0f)
            _movementLockRemaining = MathF.Max(0f, _movementLockRemaining - dt);
    }

    private void StepPlayerPlacement(float dt)
    {
        Vector3 playerPosition = _stepPlayerPosition;
        PlayerActor.Position = playerPosition;
        PlayerActor.YawRadians = _stepPlayerYaw;
        Session.EnterZone(_regions.ZoneAt(playerPosition.X, playerPosition.Z));
        TickCampfireRecovery(dt, playerPosition);
        PlayerIsInCover = _occlusion.IsInsideCover(playerPosition);
        ValidateMarkedTarget();
    }

    private void StepWorldContent(float dt)
    {
        Collectibles.Update(dt);
        StepPickupChannel(dt);
        SyncCollectibleInteractables();
        SyncDynamicMissionContent();
        UpdateBossArenas(dt);
    }

    private void StepPendingBasicAttack(float dt)
    {
        if (_pendingAttackRemaining >= 0f)
        {
            if (_pendingAttackTarget?.Health is { IsAlive: true })
            {
                Vector3 aimDirection = _pendingAttackTarget.Position - PlayerActor.Position;
                aimDirection.Y = 0f;
                if (aimDirection.LengthSquared() > 1e-4f)
                    aimDirection.Normalize();
                else
                    aimDirection = PlayerActor.Forward;

                _pendingAttackDirection = aimDirection;
                LastBasicAttackDirection = aimDirection;
                _pendingAttackTargetRangeMeters = MathF.Max(
                    0.1f,
                    HorizontalDistance(PlayerActor.Position, _pendingAttackTarget.Position) - 0.78f);
                _events.Publish(new BasicAttackAimChanged(PlayerActor.Id, aimDirection));
            }

            _pendingAttackRemaining -= dt;
            if (_pendingAttackRemaining <= 0f)
            {
                _pendingAttackRemaining = -1f;
                ResolveBasicAttackHit(_pendingAttackDirection);
            }
        }
    }

    private void StepVitalsAndRewards(float dt)
    {
        RefreshPlayerVitals();
        DeliverPendingMissionRewards();
    }

    private void StepPlayerStatus(float dt)
    {
        _stepEquipBonuses = Equipment.ComputeActiveBonuses(_data);
        ApplyPeriodicStatusDamage(PlayerActor, dt, _stepEquipBonuses.Defense);
        PlayerActor.StatusEffects.Tick(dt, PlayerActor.Health, PlayerActor.Sap);
    }

    private void StepAbilities(float dt)
    {
        var equipBonuses = _stepEquipBonuses;

        // AbilityCaster.Tick owns skill cooldowns and Sap regeneration for every actor (§4.4, D11).
        AbilityCaster.Tick(
            dt,
            Actors,
            Combat,
            Difficulty,
            Session.SimulatedSeconds,
            attacker => attacker.Id == PlayerActor.Id ? equipBonuses.AttackPower : 0f,
            target => target.Id == PlayerActor.Id ? equipBonuses.Defense : 0f);
    }

    private void StepDisplacementSync(float dt)
    {
        if (PlayerActor.Position != _stepPlayerPosition)
        {
            _stepPlayerPosition = PlayerActor.Position;
            Session.EnterZone(_regions.ZoneAt(_stepPlayerPosition.X, _stepPlayerPosition.Z));
            PlayerIsInCover = _occlusion.IsInsideCover(_stepPlayerPosition);
        }
    }

    private void StepEnemies(float dt) => UpdateEnemies(dt, _stepEquipBonuses.Defense, _stepPlayerSprinting);

    private void StepProjectiles(float dt)
    {
        UpdateProjectiles(dt, _stepEquipBonuses.Defense);
        UpdatePlayerProjectiles(dt, _stepEquipBonuses.AttackPower);
    }

    private void StepObjectives(float dt)
    {
        CheckReachObjectives(_stepPlayerPosition);
        CheckStealthObjectives(_stepPlayerPosition);
    }

    private void StepDeathDetection(float dt)
    {
        if (!IsPlayerDying && PlayerActor.Health is { IsAlive: false })
            BeginDeathSequence();
    }

    private void StepTeleportHandoff(float dt)
    {
        if (_pendingTeleportTarget.HasValue)
        {
            _stepTeleportTarget = _pendingTeleportTarget;
            _pendingTeleportTarget = null;
        }
    }

    private void StepDeathCountdown(float dt)
    {
        // Driven by its own timer, not by Health, so nothing that touches Health mid-sequence can stall the respawn.
        if (IsPlayerDying && Session.TickDeathSequence(dt))
        {
            RespawnPlayer();
            _stepTeleportTarget = RespawnPosition;
        }
    }
}
