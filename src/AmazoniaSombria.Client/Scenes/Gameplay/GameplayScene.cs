using System.Text.Json;
using AmazoniaSombria.Client.Animation;
using AmazoniaSombria.Client.Assets;
using AmazoniaSombria.Client.Audio;
#if DEBUG
using AmazoniaSombria.Client.Debug;
#endif
using AmazoniaSombria.Client.Input;
using AmazoniaSombria.Client.Platform;
using AmazoniaSombria.Client.Presentation;
using AmazoniaSombria.Client.Presentation.Fauna;
using AmazoniaSombria.Client.Presentation.Feedback;
using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Rendering;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Lighting;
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

/// <summary>
/// Amazonian top-down gameplay scene: fixed top-down camera (D15), 2.5D movement without jump (A-3),
/// clean Amazonian forest (D17), RenderPipeline pass ordering (I-8), and live RPG loop with procedural placeholders (D2).
/// </summary>
public sealed partial class GameplayScene : IScene, IDisposable
{
    private const string ProtagonistAssetId = "char_protagonist_base";
    private const string DefaultBodyVariant = "neutral";

    /// <summary>How far out terrain chunks are kept in step with the live ground layer.</summary>
    private const float GroundRefreshRadiusMetres = 56f;

    private readonly GraphicsDevice _device;
    private readonly string _contentRoot;
    private readonly ITextProvider _text;
    private readonly BitmapFont _font;
    private readonly AmazoniaUiTheme _uiTheme;
    private readonly EventBus _events;
    private readonly AudioService _audio;
    private readonly GameDataSet? _gameData;
    private readonly AssetCatalog? _assets;
    private readonly ILog _log;
    private readonly ISaveRepository? _saves;
    private readonly string _gameVersion;
    private readonly string _defaultDifficultyId;
    private readonly int _saveSlotIndex;
    private readonly SessionSnapshot? _loadedSnapshot;
    private readonly Action<float> _onTriggerHitStop;
    private readonly Action _onOpenSettings;
    private readonly Action? _onShowEpilogue;
    private readonly Action _onReturnToMenu;
    private readonly bool _automaticSaves;
    private readonly bool _devModeEnabled;
    private readonly Func<UserSettings> _getSettings;

    private AssetScope? _scope;
    private WorldLayout _layout = null!;
    private SurfaceState _surfaceState = null!;
    private SurfaceFootstepDeposit _surfaceFootstep = SurfaceFootstepDeposit.Default;
    private FootMudTracker _footMud = new(FootMudProfile.Default);
    private FloraRegistry _flora = new(FloraProfile.Default);
    private SeasonCycle _season = new(SeasonProfile.Default);
    private float _rainAccumulator;
    private TerrainField _terrain = null!;
    private SpatialHashGrid _spatial = null!;
    private WorldBuilder _world = null!;
    private WaterFluidSimulation _waterSim = null!;
    private WaterRenderer _waterRenderer = null!;
    private MoodVignette _vignette = null!;
    private BillboardBatch _billboards = null!;
    private FeedbackDirector _feedback = null!;
    private Texture2D _actorTex = null!;
    private Texture2D _shadowTex = null!;
    private Texture2D _aimRingTex = null!;
    private Texture2D _aimLaneTex = null!;
    private TopDownCamera _camera = null!;
    private TimeOfDay _timeOfDay = null!;
    private KinematicController _player = null!;
    private LoopMixer _loopMixer = null!;
    private AmbientSoundField? _ambientSound;
    private AtmosphereField _atmosphere = null!;
    private SpriteProps? _spriteProps;
    private RenderPipeline _pipeline = null!;
    private RpgSessionController? _rpg;
    private float _combatMusicExitDelaySeconds;
    private float _combatMusicHoldRemaining;
    private string? _lastCombatMusicCue;

    /// <summary>Music is silent during exploration and plays only for active combat or an engaged boss.</summary>
    public string? MusicCue
    {
        get
        {
            if (_rpg?.CombatMusicCue is { } combatCue)
                return combatCue;
            if (_combatMusicHoldRemaining > 0f && _lastCombatMusicCue is { } heldCue)
                return heldCue;
            return null;
        }
    }

    private void UpdateCombatMusicHold(float realDeltaSeconds)
    {
        if (_rpg?.CombatMusicCue is { } cue)
        {
            _lastCombatMusicCue = cue;
            _combatMusicHoldRemaining = _combatMusicExitDelaySeconds;
            return;
        }

        _combatMusicHoldRemaining = MathF.Max(0f, _combatMusicHoldRemaining - MathF.Max(0f, realDeltaSeconds));
        if (_combatMusicHoldRemaining <= 0f)
            _lastCombatMusicCue = null;
    }
    private RpgHudOverlay? _hud;
    private readonly InputBindings? _bindings;

    /// <summary>The host's live UI size, handed to the HUD so its first input already uses the real layout.</summary>
    private readonly DisplayService? _display;
    private CombatFeedback? _combatFeedback;
    private ActorView? _playerView;
    private ActorView? _bagPreviewView; // Bornal turntable: same sheets as the player, bound to no actor
    private ActorView? _totemPreviewView; // Totem showcase: previews any class paint + weapon/gear on demand
    private readonly Dictionary<string, SpriteSheetPair> _protagonistBodyCache = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteSheetPair> _protagonistItemCache = new(StringComparer.Ordinal);
    private string? _appliedBodyVariant;
    private string? _appliedOutfitId;
    private string? _appliedTalismanId;
    private string? _appliedWeaponId;
    private string? _totemAppliedBodyVariant;
    private string? _totemAppliedOutfitId;
    private string? _totemAppliedTalismanId;
    private string? _totemAppliedWeaponId;
    private int _totemLastActionVersion;
    private WorldInteractionKey? _pendingClickInteractable;
    private readonly Dictionary<string, NpcView> _npcViews = new(StringComparer.Ordinal); // by interactable id
    private NpcView? _escortView;
    private readonly Dictionary<ActorId, EnemyView> _enemyViews = new();
    private readonly HashSet<ActorId> _activeEnemyIds = new();
    private readonly List<ActorId> _staleEnemyIds = new();
    private readonly Dictionary<string, SpriteSheet?> _enemySheets = new(StringComparer.Ordinal); // by sprite_asset_id
    private readonly Dictionary<string, BossFormSheets?> _bossFormSheets = new(StringComparer.Ordinal); // by enemy id (V106)
    private AmbientFaunaSimulation? _fauna; // V110
    private AmbientFaunaView? _faunaView;
    private readonly HashSet<string> _structureInteractables = new(StringComparer.Ordinal); // drawn as 3D structures
    private QuestPickupGlowVfx? _questPickupGlow;
    private readonly FearTraceGlowVfx _fearTraceGlow = new();
    private readonly SealStoneVfx _sealStones = new();
    private FirefliesVfx _firefliesVfx = null!;
    private float _walkSpeedMps = KinematicController.DefaultMoveSpeedMps;
    private readonly List<WorldBuilder.Canopy> _nearbyCanopies = [];
    private float _canopyRefreshTimer;
    private PortraitCache? _portraits;

    private float _stepAccumulator;
    private bool _wasInWater;
    private bool _paused;
    private int _pauseSelectedIndex;
    private Vector3 _aimWorldPoint;
    private Vector3? _moveDestination;
    private float _moveClickPulse;
    private Point _virtualCursor;
    private InputFrame _lastInputFrame;
    private int _aimingSkillSlot = -1;
    private float _aimingHeldSeconds;

    public bool BlocksUpdateBelow => true;
    public bool BlocksDrawBelow => true;

    public Vector3 PlayerPosition => _player.Position;
    public SurfaceMaterial PlayerSurface => _terrain.GetSurfaceAt(_player.Position);
    public string FormattedTime => _timeOfDay.FormattedTime;
    public int NatureInstances => _world.NatureInstanceCount;

    /// <summary>Cells of the live ground layer currently holding wetness, mud, trample or a scar.</summary>
    public int SurfaceLiveCells => _surfaceState.ActiveCellCount;

    /// <summary>Trail wear under the player in [0, 1]: hand-authored mask or earned trample, whichever is higher.</summary>
    public float SurfaceTrailWear => _terrain.GetTrailWear(_player.Position.X, _player.Position.Z);

    /// <summary>Combined wetness and tracked-in mud under the player in [0, 1].</summary>
    public float SurfaceMudLevel => _terrain.GetMudLevel(_player.Position.X, _player.Position.Z);

    /// <summary>Mud currently carried on the player's feet in [0, 1].</summary>
    public float FootMudLoad => _footMud.Load;

    /// <summary>Footprints currently on the ground.</summary>
    public int FootprintCount => _feedback.FootprintCount;

    /// <summary>Plants registered in the world.</summary>
    public int FloraCount => _flora.Count;

    /// <summary>Plants currently wounded, felled or growing back.</summary>
    public int FloraDamagedCount => _flora.DamagedCount;

    /// <summary>The season the world is in.</summary>
    public Season CurrentSeason => _season.Current;

    /// <summary>Water level offset from the base, in metres: positive in Cheia, negative in Estio.</summary>
    public float SeasonWaterOffset => _season.WaterLevelOffsetMetres;

    /// <summary>Downpour strength in [0, 1].</summary>
    public float RainIntensity => _season.RainIntensity;
    public int StaticBlockers => _spatial.BlockerCount;

    /// <summary>Positional ambience emitters placed in the zone, and how many hold a voice right now.</summary>
    public int AmbientEmitters => _ambientSound?.EmitterCount ?? 0;

    public int AmbientVoices => _ambientSound?.ActiveVoiceCount ?? 0;

    /// <summary>Live water GPU simulation metrics for DebugOverlay.</summary>
    public float WaterSimCpuMs => _waterSim?.LastStepCpuMs ?? 0f;
    public int WaterDisturbers => _waterSim?.LastDisturberCount ?? 0;
    public bool WaterNavierStokes => _waterSim?.NavierStokesEnabled ?? false;
    public bool WaterRefraction => _waterRenderer?.RefractionEnabled ?? false;
    public bool IsDevMode => _devModeEnabled;

    public GameplayScene(
        GraphicsDevice device,
        string contentRoot,
        ITextProvider text,
        BitmapFont font,
        AmazoniaUiTheme uiTheme,
        EventBus events,
        AudioService audio,
        GameDataSet? gameData,
        AssetCatalog? assets,
        ILog log,
        ISaveRepository? saves,
        string gameVersion,
        string defaultDifficultyId,
        int saveSlotIndex,
        SessionSnapshot? loadedSnapshot,
        Action<float> onTriggerHitStop,
        Action onOpenSettings,
        Action onReturnToMenu,
        Func<UserSettings> getSettings,
        InputBindings? bindings = null,
        bool automaticSaves = true,
        bool devModeEnabled = false,
        DisplayService? display = null,
        Action? onShowEpilogue = null)
    {
        _display = display;
        _onShowEpilogue = onShowEpilogue;
        _automaticSaves = automaticSaves;
        _devModeEnabled = devModeEnabled;
        _bindings = bindings;
        _getSettings = getSettings ?? throw new ArgumentNullException(nameof(getSettings));
        _device = device;
        _contentRoot = contentRoot;
        _text = text;
        _font = font;
        _uiTheme = uiTheme;
        _events = events;
        _audio = audio;
        _gameData = gameData;
        _assets = assets;
        _log = log;
        _saves = saves;
        _gameVersion = gameVersion;
        _defaultDifficultyId = defaultDifficultyId;
        _saveSlotIndex = saveSlotIndex;
        _loadedSnapshot = loadedSnapshot;
        _onTriggerHitStop = onTriggerHitStop;
        _onOpenSettings = onOpenSettings;
        _onReturnToMenu = onReturnToMenu;
    }

    private bool _isLoaded;
    private int _loadStep;
    private Task<WorldCpuPrep>? _cpuPrepTask;
    private CancellationTokenSource? _preloadCancellation;
    private bool _hasEntered;
    private WorldCpuPrep? _cpuPrep;
    private List<MapFootprint>? _pendingFootprints;

    private sealed record WorldCpuPrep(
        WorldLayout Layout,
        SurfaceState SurfaceState,
        SurfaceFootstepDeposit SurfaceFootstep,
        SeasonCycle Season,
        TerrainField Terrain,
        FootMudTracker FootMud,
        SpatialHashGrid Spatial,
        FloraRegistry Flora,
        List<ScatterPoint> Plants);

    /// <summary>Starts pure-CPU world preparation (Tiled layout, heightfield, vegetation scatter) off the main thread (§6.4, I-9).</summary>
    public void BeginPreload()
    {
        if (_isLoaded || _cpuPrepTask is not null)
            return;

        _loadStep = 0;
        _preloadCancellation = new CancellationTokenSource();
        var cancellation = _preloadCancellation.Token;
        _cpuPrepTask = Task.Run(() => PrepareWorldCpu(cancellation), cancellation);
    }

    /// <summary>
    /// Advances loading by at most one GPU stage per frame on the main thread (I-9), keeping the loading screen
    /// animated at 60 FPS. Returns true once the scene is completely initialized and ready for <see cref="Enter"/>.
    /// </summary>
    public bool AdvancePreload(out float progress, out string stageKey)
    {
        if (_isLoaded)
        {
            progress = 1f;
            stageKey = "ui.loading.stage_ready";
            return true;
        }

        if (_cpuPrepTask is null)
            BeginPreload();

        if (!_cpuPrepTask!.IsCompleted)
        {
            progress = 0.24f;
            stageKey = "ui.loading.stage_world";
            return false;
        }

        switch (_loadStep)
        {
            case 0:
                _cpuPrep = _cpuPrepTask.GetAwaiter().GetResult();
                _scope = new AssetScope("GameplayScene");
                _layout = _cpuPrep.Layout;
                _surfaceState = _cpuPrep.SurfaceState;
                _surfaceFootstep = _cpuPrep.SurfaceFootstep;
                _season = _cpuPrep.Season;
                _terrain = _cpuPrep.Terrain;
                _footMud = _cpuPrep.FootMud;
                _spatial = _cpuPrep.Spatial;
                _flora = _cpuPrep.Flora;
                var sceneryCollision = _gameData is not null
                    ? SceneryCollisionProfile.FromBalance(_gameData)
                    : SceneryCollisionProfile.Default;
                _world = _scope.Track(new WorldBuilder(
                    _device, _contentRoot, _terrain, _layout, _spatial, _flora, _assets, ResolveModelVariants, sceneryCollision,
                    _log, _cpuPrep.Plants));
                _loadStep = 1;
                progress = 0.46f;
                stageKey = "ui.loading.stage_terrain";
                return false;

            case 1:
                InitializeEnvironmentAndAudioStage();
                _loadStep = 2;
                progress = 0.64f;
                stageKey = "ui.loading.stage_water_sky";
                return false;

            case 2:
                InitializeRpgAndHudStage();
                _loadStep = 3;
                progress = 0.80f;
                stageKey = "ui.loading.stage_systems";
                return false;

            case 3:
                InitializeWorldDetailsStage();
                _loadStep = 4;
                progress = 0.93f;
                stageKey = "ui.loading.stage_world_details";
                return false;

            default:
                FinalizeGameplayStage();
                _cpuPrep = null;
                _cpuPrepTask = null;
                _pendingFootprints = null;
                _isLoaded = true;
                progress = 1f;
                stageKey = "ui.loading.stage_ready";
                return true;
        }
    }

    public void Enter()
    {
        if (!_isLoaded)
        {
            BeginPreload();
            _cpuPrepTask?.GetAwaiter().GetResult();
            while (!AdvancePreload(out _, out _))
            {
            }
        }
        _hasEntered = true;
    }

    private WorldCpuPrep PrepareWorldCpu(CancellationToken cancellation)
    {
        var layout = WorldLayoutLoader.Load(_contentRoot, _log);
        cancellation.ThrowIfCancellationRequested();

        var surfaceDecay = _gameData is not null
            ? SurfaceDecayProfile.FromBalance(_gameData)
            : SurfaceDecayProfile.Default;
        var surfaceThresholds = _gameData is not null
            ? SurfaceThresholds.FromBalance(_gameData)
            : SurfaceThresholds.Default;
        var surfaceFootstep = _gameData is not null
            ? SurfaceFootstepDeposit.FromBalance(_gameData)
            : SurfaceFootstepDeposit.Default;
        var season = new SeasonCycle(
            _gameData is not null ? SeasonProfile.FromBalance(_gameData) : SeasonProfile.Default,
            Season.Vazante);
        // A loaded profile resumes at its saved point of the flood-pulse year (V31) before terrain and water read it.
        if (_loadedSnapshot?.SeasonNormalizedYear is { } savedYear)
            season.SetNormalizedYear(savedYear);
        var surfaceState = new SurfaceState(
            MathF.Max(layout.Width, layout.Depth) * 0.5f, surfaceDecay,
            centreX: layout.Width * 0.5f, centreZ: layout.Depth * 0.5f);

        var terrain = new TerrainField(layout, surfaceState, surfaceThresholds, season);
        var footMud = new FootMudTracker(_gameData is not null
            ? FootMudProfile.FromBalance(_gameData)
            : FootMudProfile.Default);
        var spatial = new SpatialHashGrid(cellSizeMeters: 4f);
        var flora = new FloraRegistry(_gameData is not null
            ? FloraProfile.FromBalance(_gameData)
            : FloraProfile.Default);
        cancellation.ThrowIfCancellationRequested();
        var plants = VegetationScatter.Generate(layout, terrain);
        cancellation.ThrowIfCancellationRequested();

        return new WorldCpuPrep(layout, surfaceState, surfaceFootstep, season, terrain, footMud, spatial, flora, plants);
    }

    private void InitializeEnvironmentAndAudioStage()
    {
        _waterSim = _scope!.Track(new WaterFluidSimulation(_device, _contentRoot, _terrain, _layout, _log));
        _waterRenderer = _scope.Track(new WaterRenderer(_device, _contentRoot, _log));
#if DEBUG
        if (Environment.GetEnvironmentVariable("AMAZONIA_WATER_NS") == "0")
            _waterSim.NavierStokesEnabled = false;
        if (Environment.GetEnvironmentVariable("AMAZONIA_WATER_REFRACT") == "0")
            _waterRenderer.RefractionEnabled = false;
        if (Environment.GetEnvironmentVariable("AMAZONIA_TERRAIN_PBR") == "0")
            _world.TerrainNormalMapsEnabled = false;
#endif
        _walkSpeedMps = _gameData?.GetConstant(BalanceKeys.PlayerMoveSpeedMps) ?? KinematicController.DefaultMoveSpeedMps;
        _firefliesVfx = _scope.Track(new FirefliesVfx(_device,
            new FireflySwarm(FireflySwarm.CollectColonies(_layout, LoadFireflyHabitats()), _terrain.GetHeight)));
        _vignette = _scope.Track(new MoodVignette(_device));
        CreateAmbientFauna();
        _billboards = _scope.Track(new BillboardBatch(_device, _log));

        var camConfig = CameraConfig.Load(ContentFiles.CameraConfigFile(_contentRoot));
        _camera = new TopDownCamera(camConfig, _world.PlayerSpawn);

        // Single owner of event → feedback (§4.4, V37): rules publish events; it shakes the camera, stops time, flashes
        // the hit actor, floats the numbers and draws every effect.
        _feedback = _scope.Track(new FeedbackDirector(
            _device,
            _events,
            new FeedbackPorts(
                new TopDownCameraFeedback(_camera),
                _onTriggerHitStop,
                () => _rpg?.PlayerActor.Id,
                isBasicAttack => _rpg?.GetCurrentWeaponHitStopMultiplier(isBasicAttack) ?? 1f,
                _text,
                _log),
            new VfxAssetPaths(
                ResolveCataloguedPath("vfx_impact_particles"),
                ResolveCataloguedPath("vfx_five_elements"),
                Path.Combine(_contentRoot, "Shaders", "skill_vfx_surface.mgfx"),
                ResolveCataloguedPath("vfx_tools_and_dead_lights"),
                ResolveCataloguedPath(VineWhipVfx.AssetId)),
            _gameData,
            _terrain.GetHeight));
        _actorTex = _scope.Track(ProceduralTextures.ActorPlaceholder(_device));
        _shadowTex = _scope.Track(ProceduralTextures.SoftDisc(_device, 64, 0.25f));
        _aimRingTex = _scope.Track(ProceduralTextures.AimRing(_device, 128));
        _aimLaneTex = _scope.Track(ProceduralTextures.AimLane(_device, 64, 128));

        float startHour = 10.5f;
#if DEBUG
        // Debug-only start hour (R4-19): a shipped build never reads it.
        if (float.TryParse(Environment.GetEnvironmentVariable("AMAZONIA_DEBUG_TOD"), System.Globalization.CultureInfo.InvariantCulture, out float envHour))
            startHour = envHour;
#endif
        _timeOfDay = CreateTimeOfDay(startHour);
        _player = new KinematicController(
            _terrain, _spatial, _world.PlayerSpawn,
            surfaceSpeed: _gameData is not null
                ? SurfaceSpeedProfile.FromBalance(_gameData)
                : SurfaceSpeedProfile.Default,
            tuning: _gameData is not null
                ? KinematicTuning.FromBalance(_gameData.BalanceConstants)
                : KinematicTuning.Default)
        {
            Wading = _gameData is null ? null : WaterWadingRules.FromBalance(_gameData.BalanceConstants),
        };
        _loopMixer = _scope!.Track(LoopMixer.CreateAmazonForest(_audio));
        _aimWorldPoint = _world.PlayerSpawn;

        // Biome atmosphere (§8.20.11): fog, light and ambience bed blended from the Tiled Atmosphere areas.
        string atmospheresPath = ContentFiles.AtmospheresFile(_contentRoot);
        var atmospheres = File.Exists(atmospheresPath) ? AtmospherePresets.Load(atmospheresPath) : AtmospherePresets.Neutral;
        _atmosphere = new AtmosphereField(_layout.Atmospheres, atmospheres, message => _log.Warn("World", message));

        // Trunks, rocks and structures muffle whatever is behind them, so the audio asks the same static
        // blockers the movement does.
        _audio.OcclusionProbe = new StaticGeometryOcclusionProbe(_spatial);

        // Positional ambience is placed from what the world actually built: groves become roosting flocks,
        // undergrowth becomes cricket patches, and the igapó is heard from its bank (§8.24.2).
        _pendingFootprints = _world.EnumerateMapFootprints().ToList();
        _ambientSound = AmbientSoundField.CreateForWorld(_audio, _terrain, _pendingFootprints, _layout, _log);
    }

    private void InitializeRpgAndHudStage()
    {
        var footprints = _pendingFootprints ?? _world.EnumerateMapFootprints().ToList();
        if (_gameData is not null)
        {
            _combatMusicExitDelaySeconds = _gameData.GetConstant(BalanceKeys.CombatMusicExitDelaySeconds);
            _rpg = _scope!.Track(new RpgSessionController(
                _gameData, _events, _text, _terrain, _layout, _spatial, _saves, _world.PlayerSpawn, _gameVersion,
                _defaultDifficultyId, _saveSlotIndex, _loadedSnapshot,
                getTimeOfDayHours: () => _timeOfDay.WorldHours,
                getGameplayHours: () => _timeOfDay.GameplayHours,
                applyPlayerDisplacement: displacement =>
                {
                    _moveDestination = null;
                    _pendingClickInteractable = null;
                    return _player.ApplyAbilityDisplacement(displacement);
                },
                log: _log,
                automaticSaves: _automaticSaves,
                devModeEnabled: _devModeEnabled,
                getSeasonNormalizedYear: () => _season.NormalizedYear,
                // Unlike a dash, a knockback does not cancel the click-to-move destination.
                applyPlayerKnockback: displacement => _player.ApplyAbilityDisplacement(displacement)));

            var scatterCandidates = _cpuPrep!.Plants
                .Select(p => new NatureScatterCandidate(p.AssetId, p.Layer == ScatterLayer.Tree, p.Position, p.VariantRoll))
                .ToArray();
            _rpg.RegisterNatureInteractables(NatureSpecimenSelector.Select(
                _layout, scatterCandidates, _terrain.GetGroundHeight, _terrain.GetWaterSurface));

            _portraits = _scope.Track(new PortraitCache(_device, _assets, _log));

            // The terrain is a pure function and the props are already placed, so the minimap's
            // relief is baked once off-thread here rather than sampled every frame.
            var cartographer = _scope.Track(
                new MinimapCartographer(_device, _terrain.CreateStaticView(), footprints, _log));

            _hud = new RpgHudOverlay(_text, _font, _uiTheme, _events, DialogueInputGate.FromData(_gameData), _portraits,
                cartographer, _bindings, _display);
            _hud.WorldMap = _scope.Track(WorldMapImage.Build(_device, _layout));

            if (_loadedSnapshot is not null)
            {
                _player.Teleport(_rpg.InitialPlayerPosition);
                _camera.SnapTo(_rpg.InitialPlayerPosition, _device.Viewport.AspectRatio);
                _timeOfDay = CreateTimeOfDay(_loadedSnapshot.TimeOfDayHours);
            }
        }

        _combatFeedback = new CombatFeedback(_feedback.CombatText)
        {
            LootHand = LoadLootHand(),
            BossRespawnLabel = BossRespawnLabel,
            ArmoredTagLabel = _text.Get("ui.enemy.armored_tag"),
            EnemyBarHeightMeters = id => _enemyViews.TryGetValue(id, out var view)
                ? MathF.Max(CombatFeedback.MinEnemyBarHeightMeters, view.Sheet.WorldHeightMeters + 0.55f)
                : CombatFeedback.MinEnemyBarHeightMeters,
        };
    }

    /// <summary>A catalogued file, or null when the catalog is missing or lacks the entry (the effect reports it).</summary>
    private string? ResolveCataloguedPath(string assetId) =>
        _assets is not null && _assets.Entries.ContainsKey(assetId) ? _assets.ResolvePath(assetId) : null;

    /// <summary>Which map props host firefly colonies (data, Content/Rendering/fireflies.json).</summary>
    private FireflyHabitatTable LoadFireflyHabitats()
    {
        try
        {
            return FireflyHabitatTable.Load(ContentFiles.FirefliesFile(_contentRoot));
        }
        catch (InvalidDataException ex)
        {
            VfxAssetGuard.Report(_log, $"{ex.Message} Fireflies keep only their riverbank and water colonies.");
            return FireflyHabitatTable.Empty;
        }
    }

    private void InitializeWorldDetailsStage()
    {
        // Spritesheet scenery (training posts, seal stones, Fear Trace scenes) and the pickups on the ground (D28).
        if (_assets is not null)
        {
            var itemSprites = _gameData?.Items.ToDictionary(i => i.Key, i => i.Value.WorldSpriteAssetId, StringComparer.Ordinal)
                ?? new Dictionary<string, string?>(StringComparer.Ordinal);
            _spriteProps = _scope!.Track(new SpriteProps(_device, _assets, _terrain, _layout, _spatial, itemSprites, _log));
        }

        // Quest items on the ground glow in the world itself (not only as a minimap blip).
        _questPickupGlow = new QuestPickupGlowVfx(_layout.Pickups, _terrain, IsQuestPickup);

        CreateNpcViews();
        PlaceStructures();
    }

    private void FinalizeGameplayStage()
    {
#if DEBUG
        if (_rpg is not null)
        {
            DevMode.ApplyToSession(_rpg, isFreshSession: _loadedSnapshot is null);
            _log.Info("Session", $"DevMode={(_devModeEnabled ? "ON" : "OFF")} OpenAllZones={DevMode.ShouldOpenAllZones(_devModeEnabled)} Class={_rpg.Progression.ClassId ?? "none"}");
        }
#endif
        InitializePlayerView();
        _world.ApplyRootSeals(zone => _rpg?.RootSeals.IsZoneUnlocked(zone) ?? false, _spatial);
        // Every caster is placed now (scatter, structures, seals): bake the blob shadows during loading.
        _world.BakeGroundShadows(LightingState.From(_timeOfDay));
        _scope!.Track(_events.Subscribe<RootSealOpened>(e => _world.OpenRootSeals(e.ZoneId, _spatial)));
        // Camera, hit-stop, hit flash, numbers and effects are FeedbackDirector's (V37). What stays here changes the
        // world itself: the enemy hurt animation, SurfaceState deposits (scars, trample, wetness) and water disturbers.
        _scope.Track(_events.Subscribe<DamageApplied>(e =>
        {
            if (CombatFeel.HurtsTarget(e) && _enemyViews.TryGetValue(e.Target, out var hitEnemy))
                hitEnemy.NotifyHurt();
        }));
        _scope.Track(_events.Subscribe<BasicAttackResolved>(e =>
        {
            // The same strike point the swing VFX lands on, at the weapon's real reach (R8-05).
            Vector3 strikePos = _feedback.ResolveMeleeStrikePoint(e);
            bool isHeavy = string.Equals(e.HitWeight, CombatFeel.HeavyHitWeight, StringComparison.OrdinalIgnoreCase);
            if (isHeavy)
            {
                _surfaceState.Deposit(SurfaceChannel.Scar, strikePos.X, strikePos.Z, 0.34f, 1.05f);
                _surfaceState.Deposit(SurfaceChannel.Trample, strikePos.X, strikePos.Z, 0.40f, 1.35f);
            }

            if (_terrain.GetSurfaceAt(strikePos) is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
            {
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    strikePos.X, strikePos.Z,
                    e.Direction.X * (isHeavy ? 2.6f : 1.5f),
                    e.Direction.Z * (isHeavy ? 2.6f : 1.5f),
                    RadiusMeters: isHeavy ? 1.15f : 0.70f,
                    WaveStrength: isHeavy ? -1.35f : -0.65f,
                    FoamStrength: isHeavy ? 0.95f : 0.50f,
                    SedimentStrength: isHeavy ? 0.72f : 0.30f));
            }
        }));
        _scope.Track(_events.Subscribe<PlayerProjectileLaunched>(e =>
        {
            bool isHeavy = _feedback.Profiles.Resolve(e.VfxProfile, VfxProfileKind.Ranged).HeavyProjectile;
            if (_terrain.GetSurfaceAt(e.Origin) is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
            {
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    e.Origin.X, e.Origin.Z,
                    e.Direction.X * 1.8f, e.Direction.Z * 1.8f,
                    RadiusMeters: isHeavy ? 0.90f : 0.52f,
                    WaveStrength: isHeavy ? -0.85f : -0.35f,
                    FoamStrength: isHeavy ? 0.70f : 0.25f,
                    SedimentStrength: 0.25f));
            }
        }));
        _scope.Track(_events.Subscribe<PlayerProjectileImpacted>(e =>
        {
            bool isHeavy = _feedback.Profiles.Resolve(e.VfxProfile, VfxProfileKind.Ranged).HeavyProjectile;
            if (isHeavy)
                _surfaceState.Deposit(SurfaceChannel.Wetness, e.Position.X, e.Position.Z, 0.35f, 1.6f);

            if (_terrain.GetSurfaceAt(e.Position) is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
            {
                _waterSim.EnqueueDisturber(new WaterDisturber(
                    e.Position.X, e.Position.Z,
                    e.Direction.X * (isHeavy ? 2.4f : 1.0f),
                    e.Direction.Z * (isHeavy ? 2.4f : 1.0f),
                    RadiusMeters: isHeavy ? 1.35f : 0.55f,
                    WaveStrength: isHeavy ? -1.45f : -0.45f,
                    FoamStrength: isHeavy ? 1.0f : 0.35f,
                    SedimentStrength: isHeavy ? 0.65f : 0.20f));
            }
        }));
        _scope.Track(_events.Subscribe<AbilityZoneSpawned>(e =>
        {
            if (string.Equals(e.ZoneTag, ElementVfxPalette.WetZoneTag, StringComparison.OrdinalIgnoreCase))
            {
                _surfaceState.Deposit(SurfaceChannel.Wetness, e.Center.X, e.Center.Z, 0.95f, e.RadiusMeters * 1.12f);
                _surfaceState.Deposit(SurfaceChannel.MudLoad, e.Center.X, e.Center.Z, 0.72f, e.RadiusMeters * 1.05f);
                DisturbWaterDisc(e.Center, e.RadiusMeters, waveStrength: -1.15f, foamStrength: 0.90f, sedimentStrength: 0.85f);
            }
        }));
        _scope.Track(_events.Subscribe<AbilityLineStruck>(e =>
        {
            Vector3 dir = e.Direction;
            dir.Y = 0f;
            if (dir.LengthSquared() > 1e-5f) dir.Normalize();
            else dir = Vector3.UnitZ;

            int steps = Math.Max(2, (int)MathF.Ceiling(e.RangeMeters / 1.15f));
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                Vector3 sample = e.Origin + dir * (e.RangeMeters * t);
                _surfaceState.Deposit(SurfaceChannel.Scar, sample.X, sample.Z, 0.42f, MathF.Max(0.85f, e.HalfWidthMeters * 1.15f));
                if (_terrain.GetSurfaceAt(sample) is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
                {
                    _waterSim.EnqueueDisturber(new WaterDisturber(
                        sample.X, sample.Z,
                        dir.X * 2.5f, dir.Z * 2.5f,
                        RadiusMeters: MathF.Max(0.95f, e.HalfWidthMeters * 1.1f),
                        WaveStrength: -1.35f,
                        FoamStrength: 1.0f,
                        SedimentStrength: 0.55f));
                }
            }
        }));
        _scope.Track(_events.Subscribe<AbilityZoneConducted>(e =>
        {
            _surfaceState.Deposit(SurfaceChannel.Scar, e.ZoneCenter.X, e.ZoneCenter.Z, 0.35f, e.ZoneRadiusMeters * 0.85f);
            _surfaceState.Deposit(SurfaceChannel.Wetness, e.ZoneCenter.X, e.ZoneCenter.Z, 0.55f, e.ZoneRadiusMeters);
            DisturbWaterDisc(e.ZoneCenter, e.ZoneRadiusMeters, waveStrength: -1.65f, foamStrength: 1.25f, sedimentStrength: 0.90f);
        }));
        _scope.Track(_events.Subscribe<RespecPerformed>(e =>
            _log.Info("Ritual", $"Rito da Muda performed at '{e.CampfireId}' (element={e.ElementId}, refunded {e.RefundedAttributePoints} attr / {e.RefundedSkillPoints} skill).")));
        _scope.Track(_events.Subscribe<AshRitePerformed>(e =>
            _log.Info("Ritual", $"Rito das Cinzas performed to '{e.TargetZoneId}' ('{e.TargetCampfireId}').")));

        _pipeline = _scope.Track(new RenderPipeline());
        _pipeline.Register(new DelegateRenderable(RenderPass.OpaqueStatic, DrawOpaquePass));
        _pipeline.Register(new DelegateRenderable(RenderPass.GroundDecals, DrawDecalsPass));
        _pipeline.Register(new DelegateRenderable(RenderPass.SpritesCutout, DrawSpritesCutoutPass));
        _pipeline.Register(new DelegateRenderable(RenderPass.Water, DrawWaterPass));
        _pipeline.Register(new DelegateRenderable(RenderPass.TransparentSorted, DrawTransparentPass));
        _pipeline.Register(new DelegateRenderable(RenderPass.CustomEffects, DrawCustomEffectsPass));
        _pipeline.Register(new DelegateRenderable(RenderPass.Additive, DrawAdditivePass));
        _pipeline.Register(new DelegateRenderable(RenderPass.PostProcess, DrawPostProcessPass));
        _pipeline.Register(_vignette);
        _pipeline.Register(new DelegateRenderable(RenderPass.Ui, DrawHudPass));
    }

    public void Exit()
    {
        // Leaving the session (window closed, Alt+F4, back to the main menu) keeps all progress where the player
        // stands (D38); it also waits for a periodic autosave still being written. Runs once: the teardown below drops
        // _rpg, so a later Dispose finds nothing to save.
        if (_hasEntered)
            _rpg?.Saves.Save(SaveTrigger.SessionEnd);
        _hasEntered = false;
        _preloadCancellation?.Cancel();
        _preloadCancellation?.Dispose();
        _preloadCancellation = null;

        _audio.StopAll();
        _audio.Paused = false;
        _ambientSound?.Dispose();
        _ambientSound = null;
        _audio.OcclusionProbe = null;
        _scope?.Dispose();
        _scope = null;
        _isLoaded = false;
        _loadStep = 0;
        _cpuPrepTask = null;
        _cpuPrep = null;
        _pendingFootprints = null;
        _rpg = null;
        _hud = null;
        _combatFeedback = null;
        _playerView = null;
        _bagPreviewView = null;
        _totemPreviewView = null;
        _protagonistBodyCache.Clear();
        _protagonistItemCache.Clear();
        _appliedBodyVariant = null;
        _appliedOutfitId = null;
        _appliedTalismanId = null;
        _appliedWeaponId = null;
        _totemAppliedBodyVariant = null;
        _totemAppliedOutfitId = null;
        _totemAppliedTalismanId = null;
        _totemAppliedWeaponId = null;
        _totemLastActionVersion = 0;
        _pendingClickInteractable = null;
        _npcViews.Clear();
        _enemyViews.Clear();
        _presentationClock.Reset();
        _enemySheets.Clear();
        _bossFormSheets.Clear();
        _portraits = null;
    }

    public void Dispose() => Exit();
}
