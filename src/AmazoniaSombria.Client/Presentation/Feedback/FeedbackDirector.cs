using AmazoniaSombria.Client.Presentation.Vfx;
using AmazoniaSombria.Client.Presentation.Vfx.Profiles;
using AmazoniaSombria.Client.Rendering.Billboards;
using AmazoniaSombria.Client.Rendering.Camera;
using AmazoniaSombria.Client.Rendering.Procedural;
using AmazoniaSombria.Client.Rendering.Ui;
using AmazoniaSombria.Client.World;
using AmazoniaSombria.Core.Abstractions;
using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Inventory;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace AmazoniaSombria.Client.Presentation.Feedback;

/// <summary>What <see cref="FeedbackDirector"/> needs from the scene, as small ports (V37).</summary>
/// <param name="Camera">Screen shake and kicks.</param>
/// <param name="TriggerHitStop">Freezes simulated time for the given real seconds (<c>GameClock.HitStop</c>).</param>
/// <param name="PlayerId">The protagonist's actor id, once the session exists.</param>
/// <param name="WeaponHitStopMultiplier">Hit-stop scale of the equipped weapon (argument: is it a basic attack).</param>
public sealed record FeedbackPorts(
    ICameraFeedback Camera,
    Action<float> TriggerHitStop,
    Func<ActorId?> PlayerId,
    Func<bool, float> WeaponHitStopMultiplier,
    ITextProvider Text,
    ILog Log);

/// <summary>Files the effects load: catalogued atlases and the skill surface shader (null when not catalogued).</summary>
public sealed record VfxAssetPaths(string? ParticleAtlas, string? SkillAtlas, string? SkillShader, string? ToolsAtlas = null, string? VineWhipAtlas = null);

/// <summary>
/// The single owner of event → audiovisual feedback (§4.4, §8.26, D35, V37): it subscribes to the domain events and
/// drives hit-stop, camera trauma and kicks, the actor hit flash, floating combat numbers, particles, attack and skill
/// VFX, footprints, the respec ritual, the campfire surges and the Eco-Faminto's voice-lure ripple (V70). Game rules
/// publish what happened and never create an effect; the scene only keeps what changes the world itself
/// (<c>SurfaceState</c> deposits, water disturbers).
/// </summary>
/// <remarks>
/// Gameplay-timed visuals (skill telegraphs, zones, the staff windup) follow simulated time; the rest follows real time
/// clamped to <see cref="MaxVfxStepSeconds"/> so a stalled frame never makes emitters burst (R8-14). Ambient effects
/// (campfires, leaves) are advanced by <see cref="UpdateAmbient"/>, which the scene keeps calling while a dialogue is
/// open. Presets live in C# (D16).
/// </remarks>
public sealed class FeedbackDirector : IDisposable
{
    /// <summary>Longest real step fed to the effects, in seconds.</summary>
    public const float MaxVfxStepSeconds = 0.1f;

    /// <summary>Effects within this distance of a teleport's arrival survive it (the arrival's own burst).</summary>
    public const float TeleportKeepRadiusMeters = 10f;

    private static readonly Color DustDry = new(138, 124, 98);
    private static readonly Color DustMud = new(96, 82, 62);
    private static readonly Color DustSand = new(176, 158, 124);
    private static readonly Color DustAsh = new(144, 146, 154);
    private static readonly Color DustWater = new(156, 224, 232);
    private static readonly Color DodgeScuff = new(165, 145, 118);
    private static readonly Color HealSapText = AmazoniaUiTheme.SapBright;
    private static readonly Color HealHealthText = new(118, 224, 134);

    private const float ProjectileMoteIntervalSeconds = 0.028f;

    /// <summary>A push shorter than this (pinned against a blocker) raises no skid dust, in metres.</summary>
    public const float MinSkidDisplacementMeters = 0.05f;

    private readonly GameDataSet? _gameData;
    private readonly ITextProvider _text;
    private readonly ILog _log;
    private readonly Func<float, float, float>? _groundHeight;
    private readonly List<IDisposable> _owned = [];
    private readonly List<IDisposable> _subscriptions = new(32);

    private readonly VfxProfileRegistry _profiles;
    private readonly SkillVfxProfileCatalog _skillProfiles;
    private readonly ElementVfxPalette _palette;
    private readonly ParticleSystem _particles;
    private readonly AttackVfxSystem _attackVfx;
    private readonly VineWhipVfx _vineWhip;
    private readonly SkillVfxSystem _skillVfx;
    private readonly ActorStatusVfx _actorStatusVfx;
    private readonly FootprintDecals _footprints;
    private readonly RespecRitualVfx _ritual;
    private readonly FallbackAreaMarkers _fallbackAreas;
    private readonly VoiceLureVfx _voiceLures;
    private readonly ToolsAndDeadLightsVfx _toolsAndDeadLights;
    private readonly Texture2D _glowTex;
    private readonly CombatFeel _feel;
    private readonly Dictionary<string, float> _meleeReachByWeapon = new(StringComparer.Ordinal);
    private readonly float _defaultMeleeReach;
    private float _projectileMoteTimer;
    private readonly RegenTracker _regen = new();
    private readonly Action<Actor, RegenResource, int> _reportRegen;
    private float _drawAlpha = 1f;
    private Vector3 _lastKnownActorPosition;
    private SurfaceMaterial _lastKnownSurface = SurfaceMaterial.ForestFloor;

    public FeedbackDirector(
        GraphicsDevice device,
        EventBus events,
        FeedbackPorts ports,
        VfxAssetPaths assets,
        GameDataSet? gameData = null,
        Func<float, float, float>? sampleGroundHeight = null)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(ports);
        ArgumentNullException.ThrowIfNull(assets);

        _gameData = gameData;
        _text = ports.Text;
        _log = ports.Log;
        _groundHeight = sampleGroundHeight;
        _defaultMeleeReach = gameData?.GetConstant(BalanceKeys.BasicAttackRangeMeters) ?? 0f;

        // The hit-stop durations are read once (R4-14, V67); without a content database there is no combat to stop.
        var hitStop = gameData is not null ? HitStopTuning.FromData(gameData) : HitStopTuning.None;
        _feel = new CombatFeel(ports.Camera, ports.TriggerHitStop, in hitStop, ports.PlayerId, ports.WeaponHitStopMultiplier);
        CombatText = new FloatingCombatText();
        _reportRegen = OnRegen;
        HitFlashes = new HitFlashTracker();
        DamageVignette = new DamageVignetteTracker();

        _profiles = new VfxProfileRegistry(_log);
        _skillProfiles = new SkillVfxProfileCatalog(gameData, _log);
        _palette = new ElementVfxPalette(gameData, _log);
        _glowTex = Own(ProceduralTextures.SoftDisc(device, 64, 0.25f));

        var skillAtlas = new SkillVfxAtlas(device, assets.SkillAtlas, _log);
        var skillSurface = new SkillVfxSurfaceRenderer(device, assets.SkillShader, sampleGroundHeight, _log);
        var sheets = ParticleSheetsLoader.Load(device, assets.ParticleAtlas, skillAtlas, _glowTex, _owned, _log);
        _particles = new ParticleSystem(sheets);
        _skillVfx = Own(new SkillVfxSystem(skillAtlas, skillSurface, _particles, _palette, sampleGroundHeight));
        _attackVfx = Own(new AttackVfxSystem(device, _profiles));
        _actorStatusVfx = new ActorStatusVfx(_particles, _glowTex, skillAtlas);
        _footprints = Own(new FootprintDecals(device));
        _ritual = Own(new RespecRitualVfx(device));
        _fallbackAreas = new FallbackAreaMarkers(AmazoniaUiTheme.AmberBright);
        _voiceLures = new VoiceLureVfx(Own(ProceduralTextures.SoftRing(device, 96, innerRadius: 0.80f, outerRadius: 0.96f)),
            sampleGroundHeight);
        _vineWhip = Own(new VineWhipVfx(device, assets.VineWhipAtlas));
        _toolsAndDeadLights = Own(new ToolsAndDeadLightsVfx(device, assets.ToolsAtlas));
        Campfires = new CampfireVfx(_particles);
        Leaves = new FallingLeavesVfx(_particles);
        WaterfallMist = new WaterfallMistVfx();

        _subscriptions.Add(events.Subscribe<ActorFootstep>(OnFootstep));
        _subscriptions.Add(events.Subscribe<ActorDodged>(OnDodged));
        _subscriptions.Add(events.Subscribe<ActorJumped>(OnJumped));
        _subscriptions.Add(events.Subscribe<ActorLanded>(OnLanded));
        _subscriptions.Add(events.Subscribe<ActorEnteredWater>(OnEnteredWater));
        _subscriptions.Add(events.Subscribe<BasicAttackStarted>(OnBasicAttackStarted));
        _subscriptions.Add(events.Subscribe<BasicAttackResolved>(OnBasicAttackResolved));
        _subscriptions.Add(events.Subscribe<PlayerProjectileLaunched>(OnPlayerProjectileLaunched));
        _subscriptions.Add(events.Subscribe<PlayerProjectileImpacted>(OnPlayerProjectileImpacted));
        _subscriptions.Add(events.Subscribe<DamageApplied>(OnDamage));
        _subscriptions.Add(events.Subscribe<AbilityCast>(OnAbilityCast));
        _subscriptions.Add(events.Subscribe<AbilityTelegraphStarted>(OnAbilityTelegraphStarted));
        _subscriptions.Add(events.Subscribe<AbilityZoneSpawned>(OnAbilityZoneSpawned));
        _subscriptions.Add(events.Subscribe<AbilityZoneExpired>(OnAbilityZoneExpired));
        _subscriptions.Add(events.Subscribe<AbilityLineStruck>(OnAbilityLineStruck));
        _subscriptions.Add(events.Subscribe<AbilityDashStruck>(OnAbilityDashStruck));
        _subscriptions.Add(events.Subscribe<AbilityZoneConducted>(OnAbilityZoneConducted));
        _subscriptions.Add(events.Subscribe<ActorKilled>(OnActorKilled));
        _subscriptions.Add(events.Subscribe<EnemyStateEntered>(OnEnemyStateEntered));
        _subscriptions.Add(events.Subscribe<ItemConsumed>(OnItemConsumed));
        _subscriptions.Add(events.Subscribe<LevelUp>(OnLevelUp));
        _subscriptions.Add(events.Subscribe<RootSealOpened>(OnRootSealOpened));
        _subscriptions.Add(events.Subscribe<RespecPerformed>(OnRespecPerformed));
        _subscriptions.Add(events.Subscribe<AshRitePerformed>(OnAshRitePerformed));
        _subscriptions.Add(events.Subscribe<ToolUsed>(OnToolUsed));
        _subscriptions.Add(events.Subscribe<PlayerConcealed>(e => _particles.EmitSmokeBurst(e.Position)));
        _subscriptions.Add(events.Subscribe<SealStoneAligned>(OnSealStoneAligned));
        _subscriptions.Add(events.Subscribe<BossPhaseChanged>(OnBossPhaseChanged));
        _subscriptions.Add(events.Subscribe<KnockbackApplied>(OnKnockbackApplied));
        _subscriptions.Add(events.Subscribe<VoiceLureStarted>(OnVoiceLureStarted));
        _subscriptions.Add(events.Subscribe<VoiceLureEnded>(OnVoiceLureEnded));
        _subscriptions.Add(events.Subscribe<AmbushStruck>(OnAmbushStruck));
    }

    /// <summary>The living fires of the Fogueiras de Pedra; the scene adds one per campfire it builds.</summary>
    public CampfireVfx Campfires { get; }

    /// <summary>The ambient leaf fall (D42).</summary>
    public FallingLeavesVfx Leaves { get; }

    /// <summary>Light drifting mist at steep waterfall cascades and plunge pools.</summary>
    public WaterfallMistVfx WaterfallMist { get; }

    /// <summary>Floating combat numbers, drawn by the world overlay in the UI pass.</summary>
    public FloatingCombatText CombatText { get; }

    /// <summary>Which actors are flashing white after a hit.</summary>
    public HitFlashTracker HitFlashes { get; }

    /// <summary>Subtle crimson screen-edge vignette intensity while the player is under attack or recently hurt.</summary>
    public DamageVignetteTracker DamageVignette { get; }

    /// <summary>Current normalised [0, 1] strength of the under-attack screen vignette.</summary>
    public float DamageVignetteIntensity => DamageVignette.Intensity;

    /// <summary>The weapon looks by <c>vfx_profile</c>, shared with the scene's water ripples.</summary>
    public VfxProfileRegistry Profiles => _profiles;

    /// <summary>Footprints currently on the ground. Diagnostic for the debug overlay.</summary>
    public int FootprintCount => _footprints.ActivePrintCount;

    /// <summary>Seconds of white flash left on <paramref name="actor"/>'s sprite.</summary>
    public float GetHitFlash(ActorId actor) => HitFlashes.Remaining(actor);

    /// <summary>
    /// Keeps the player position and underfoot surface for effects whose event carries none. Pushed in rather than
    /// queried so this class never reaches into gameplay state.
    /// </summary>
    public void SetActorPosition(Vector3 position, SurfaceMaterial surface = SurfaceMaterial.ForestFloor)
    {
        _lastKnownActorPosition = position;
        _lastKnownSurface = surface;
    }

    /// <summary>Supplies persistent equipment and zone state without coupling feedback to the session controller.</summary>
    public void SetToolsWorldState(Vector3 playerPosition, bool lanternCarried, bool inCrater) =>
        _toolsAndDeadLights.SetWorldState(playerPosition, lanternCarried, inCrater);

    public void SetDeadLightsCore(Vector3? position, bool beamCharging) =>
        _toolsAndDeadLights.SetDeadLightsCore(position, beamCharging);

    public void QueueToxicSap(BillboardBatch batch, TopDownCamera camera, Vector3 position) =>
        _toolsAndDeadLights.QueueToxicSap(batch, camera, position);

    /// <summary>
    /// Advances the event effects: <paramref name="simulatedDt"/> for gameplay-timed visuals, <paramref name="realDt"/>
    /// (clamped) for the rest. Effects that follow a live projectile or actor (trails, motes, status particles) emit
    /// from where it is drawn this frame: <paramref name="interpolationAlpha"/> is the scene's draw alpha (§6.1), the
    /// same value it hands to the Queue methods, never the raw clock alpha.
    /// </summary>
    public void Update(
        float simulatedDt,
        float realDt,
        float interpolationAlpha,
        IReadOnlyList<PlayerProjectile>? liveProjectiles = null,
        IReadOnlyList<Actor>? actors = null,
        bool playerUnderAttack = false)
    {
        float dt = Math.Clamp(realDt, 0f, MaxVfxStepSeconds);
        _particles.Update(dt, ParticleCategory.Combat);
        _particles.Update(dt, ParticleCategory.Skill);
        _attackVfx.Update(dt, simulatedDt, interpolationAlpha, liveProjectiles);
        _vineWhip.Update(simulatedDt, dt, _particles);
        _skillVfx.Update(simulatedDt, dt);
        _fallbackAreas.Update(simulatedDt);
        _voiceLures.Update(simulatedDt, actors);
        _toolsAndDeadLights.Update(dt, actors);
        if (actors is not null)
            _actorStatusVfx.UpdateForActors(dt, actors, interpolationAlpha);
        else
            _actorStatusVfx.Update(dt);
        _footprints.Update(dt);
        _ritual.Update(dt);
        if (actors is not null)
        {
            _drawAlpha = interpolationAlpha;
            _regen.Update(dt, actors, _reportRegen);
        }
        CombatText.Update(dt, _lastKnownActorPosition);
        HitFlashes.Update(dt);
        DamageVignette.Update(dt, playerUnderAttack);

        if (liveProjectiles is { Count: > 0 })
        {
            _projectileMoteTimer += dt;
            if (_projectileMoteTimer >= ProjectileMoteIntervalSeconds)
            {
                _projectileMoteTimer = 0f;
                for (int i = 0; i < liveProjectiles.Count; i++)
                {
                    var p = liveProjectiles[i];
                    _particles.EmitProjectileTrailMote(p.GetInterpolatedPosition(interpolationAlpha), p.Direction,
                        _profiles.Resolve(p.VfxProfile, VfxProfileKind.Ranged).Ranged);
                }
            }
        }
    }

    /// <summary>
    /// Advances the ambient effects (campfires near <paramref name="cameraFocus"/>, falling leaves), which keep living
    /// while a dialogue or shop is open.
    /// </summary>
    public void UpdateAmbient(float simulatedDt, Vector3 cameraFocus, WindField wind, IReadOnlyList<WorldBuilder.Canopy> canopies)
    {
        Campfires.Update(simulatedDt, cameraFocus);
        Leaves.Update(simulatedDt, wind, canopies);
        WaterfallMist.Update(simulatedDt, cameraFocus);
        _particles.Update(simulatedDt, ParticleCategory.Campfire);
        _particles.Update(simulatedDt, ParticleCategory.Leaves);
    }

    /// <summary>
    /// Ground decals (GroundDecals pass): footprints, bursts, status rings, ritual rings and fallback areas. Status rings
    /// sit under each actor's drawn position (<paramref name="interpolationAlpha"/>, the scene's draw alpha, §6.1).
    /// </summary>
    public void QueueGroundDecals(BillboardBatch batch, TopDownCamera cam, float interpolationAlpha, IReadOnlyList<Actor>? actors = null)
    {
        _footprints.Queue(batch, cam);
        _attackVfx.QueueGroundDecals(batch, cam);
        if (actors is not null)
            _actorStatusVfx.QueueGroundDecals(batch, cam, actors, interpolationAlpha);
        _ritual.QueueDecals(batch, cam);
        _fallbackAreas.Queue(batch, _glowTex, cam, _groundHeight);
    }

    /// <summary>Shader-driven skill ground zones, rings, telegraphs and scorch scars (GroundDecals pass).</summary>
    public void DrawSkillSurfaceGround(TopDownCamera cam) => _skillVfx.DrawShaderGroundPass(cam);

    /// <summary>Shader-driven volumetric skill meshes: lightning pillars, shockwave collars (CustomEffects pass).</summary>
    public void DrawSkillSurfaceVolumetric(TopDownCamera cam) => _skillVfx.DrawShaderVolumetricPass(cam);

    /// <summary>
    /// Alpha-blended effects (TransparentSorted pass): particles of every category (leaves included), attack and status
    /// VFX. Projectiles and status overlays are drawn at <paramref name="interpolationAlpha"/> (the scene's draw alpha).
    /// </summary>
    public void QueueParticles(
        BillboardBatch batch,
        TopDownCamera cam,
        float interpolationAlpha,
        IReadOnlyList<PlayerProjectile>? liveProjectiles = null,
        IReadOnlyList<Actor>? actors = null)
    {
        _attackVfx.QueueAlpha(batch, cam, interpolationAlpha, liveProjectiles);
        if (actors is not null)
        {
            _actorStatusVfx.QueueAlpha(batch, cam, actors, interpolationAlpha);
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                if (actor.Health is not { IsAlive: true })
                    continue;
                var effects = actor.StatusEffects.Active;
                for (int j = 0; j < effects.Count; j++)
                {
                    var effect = effects[j];
                    if (effect.Kind == StatusEffectKind.Slow && effect.SourceId is { } source && UsesVineWhip(source))
                    {
                        _vineWhip.QueueBinding(batch, cam, actor, interpolationAlpha);
                        break;
                    }
                }
            }
        }
        _particles.QueueBillboards(batch, cam);
        WaterfallMist.Queue(batch, _glowTex, cam);
        _vineWhip.Queue(batch, cam);
        _toolsAndDeadLights.Queue(batch, cam);
    }

    /// <summary>
    /// Additive effects (Additive pass): sparks, arcs, lightning, status glows, voice-lure ripples, campfires and the
    /// ritual. Projectiles, status glows and the ripples (which follow their enemy) are drawn at
    /// <paramref name="interpolationAlpha"/> (the scene's draw alpha, §6.1).
    /// </summary>
    public void QueueAdditiveParticles(
        BillboardBatch batch,
        TopDownCamera cam,
        float nightFactor,
        float interpolationAlpha,
        IReadOnlyList<PlayerProjectile>? liveProjectiles = null,
        IReadOnlyList<Actor>? actors = null)
    {
        Campfires.Queue(batch, _glowTex, cam, nightFactor);
        _attackVfx.QueueAdditive(batch, cam, interpolationAlpha, liveProjectiles);
        _skillVfx.QueueAdditiveBillboards(batch, cam);
        if (actors is not null)
        {
            _actorStatusVfx.QueueAdditive(batch, cam, actors, interpolationAlpha);
            _voiceLures.QueueAdditive(batch, cam, actors, interpolationAlpha);
        }
        _ritual.QueueAdditive(batch, _glowTex, cam);
        _particles.QueueAdditiveBillboards(batch, cam);
    }

    /// <summary>Draws fireflies at the Tiled habitats using the same swarm positions as their simulation.</summary>
    public void QueueFireflies(BillboardBatch batch, TopDownCamera camera, FireflySwarm swarm) =>
        _toolsAndDeadLights.QueueFireflies(batch, camera, swarm);

    /// <summary>
    /// Drops every transient effect left behind by a teleport (Rito das Cinzas, respawn, mission restart): all pools are
    /// emptied except what plays within <see cref="TeleportKeepRadiusMeters"/> of <paramref name="arrival"/>.
    /// </summary>
    public void ClearTransientEffects(Vector3 arrival)
    {
        _particles.ClearAwayFrom(arrival, TeleportKeepRadiusMeters);
        _attackVfx.ClearAwayFrom(arrival, TeleportKeepRadiusMeters);
        _vineWhip.ClearAwayFrom(arrival, TeleportKeepRadiusMeters);
        _skillVfx.ClearAwayFrom(arrival, TeleportKeepRadiusMeters);
        _fallbackAreas.Clear();
        _actorStatusVfx.Clear();
        // A voice-lure ripple mirrors a lure still live in the simulation and is anchored to its enemy, so a teleport
        // keeps it (it ends with its VoiceLureEnded, its enemy or its duration); only the ambush flashes go.
        _voiceLures.ClearFlashes();
        _footprints.Clear();
        CombatText.Clear();
        _regen.Clear();
        HitFlashes.Clear();
        DamageVignette.Clear();
    }

    /// <summary>
    /// The one point where a melee swing is shown landing (R8-05): along the swing at the weapon's real reach. The
    /// scene marks the ground and the water at this same point.
    /// </summary>
    public Vector3 ResolveMeleeStrikePoint(in BasicAttackResolved e)
    {
        var flat = new Vector3(e.Direction.X, 0f, e.Direction.Z);
        var dir = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitZ;
        return e.Origin + dir * (ResolveMeleeReach(e.WeaponItemId) * VfxProfileRegistry.StrikePointReachFraction);
    }

    // ------------------------------------------------------------------------------------------- movement

    private static Color SurfaceDustColor(SurfaceMaterial surface) => surface switch
    {
        SurfaceMaterial.Mud => DustMud,
        SurfaceMaterial.Riverbed => DustSand,
        SurfaceMaterial.Ash => DustAsh,
        SurfaceMaterial.Water or SurfaceMaterial.ShallowWater => DustWater,
        _ => DustDry,
    };

    private void OnFootstep(ActorFootstep e)
    {
        if (e.Surface is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
        {
            _particles.EmitWaterSplash(e.Position, hard: e.Sprinting);
            return;
        }

        // Dirty boots kick up darker dust than dry litter does.
        var tint = e.Surface == SurfaceMaterial.Mud || e.MudLoad > 0.35f
            ? DustMud
            : Color.Lerp(DustDry, DustMud, Math.Clamp(e.MudLoad, 0f, 1f));

        _particles.EmitFootstepDust(e.Position, tint);
        _footprints.Stamp(e.Position, e.YawRadians, e.MudLoad, e.Surface);
    }

    private void OnDodged(ActorDodged e) => _particles.EmitDodgeBurst(e.Position, e.Direction, DodgeScuff);

    private void OnJumped(ActorJumped e) => _particles.EmitJumpTakeoff(e.Position, e.Direction, DustDry);

    private void OnLanded(ActorLanded e)
    {
        if (e.Surface is SurfaceMaterial.Water or SurfaceMaterial.ShallowWater)
        {
            _particles.EmitWaterSplash(e.Position, hard: true);
            return;
        }
        _particles.EmitJumpLanding(e.Position, e.Surface == SurfaceMaterial.Mud ? DustMud : DodgeScuff);
    }

    private void OnEnteredWater(ActorEnteredWater e)
    {
        // Harder entries throw more water, so the burst reads the speed that caused it.
        _particles.EmitWaterSplash(e.Position, hard: e.SpeedMetersPerSecond > 4.5f);
    }

    // ------------------------------------------------------------------------------------------- basic attacks

    private void OnBasicAttackStarted(BasicAttackStarted e)
    {
        bool ranged = WeaponCombatRangeParser.TryParse(e.CombatRange, out var range) && range == WeaponCombatRange.Ranged;
        var profile = _profiles.Resolve(e.VfxProfile, ranged ? VfxProfileKind.Ranged : VfxProfileKind.Melee);
        _attackVfx.SpawnWindupCharge(e.Origin, e.Direction, profile, e.WindupSeconds);
    }

    private void OnBasicAttackResolved(BasicAttackResolved e)
    {
        var profile = _profiles.Resolve(e.VfxProfile, VfxProfileKind.Melee);
        float reach = ResolveMeleeReach(e.WeaponItemId);
        _attackVfx.SpawnMeleeAttack(e.Origin, e.Direction, profile, e.VariationSeed, e.HitAny, reach);
        _particles.EmitWeaponSwingParticles(ResolveMeleeStrikePoint(e), e.Direction, profile.Melee, SurfaceDustColor(_lastKnownSurface));
        _feel.OnBasicAttackResolved(e);
    }

    private void OnPlayerProjectileLaunched(PlayerProjectileLaunched e)
    {
        var profile = _profiles.Resolve(e.VfxProfile, VfxProfileKind.Ranged);
        _attackVfx.SpawnProjectileLaunch(e.ProjectileId, e.Origin, e.Direction, profile);
        _particles.EmitProjectileLaunchParticles(e.Origin, e.Direction, profile.Ranged);
        _feel.OnProjectileLaunched(e, profile.HeavyProjectile);
    }

    private void OnPlayerProjectileImpacted(PlayerProjectileImpacted e)
    {
        var profile = _profiles.Resolve(e.VfxProfile, VfxProfileKind.Ranged);
        _attackVfx.SpawnProjectileImpact(e.ProjectileId, e.Position, e.Direction, profile, e.HitTarget);
        _particles.EmitProjectileImpactParticles(e.Position, profile.Ranged, e.HitTarget);
        _feel.OnProjectileImpacted(e, profile.HeavyProjectile);
    }

    /// <summary>
    /// The weapon's real reach: the same <see cref="WeaponCombatProfile.Resolve"/> over <c>basic_attack_range_m</c> that
    /// the hit test uses, cached per weapon.
    /// </summary>
    private float ResolveMeleeReach(string? weaponItemId)
    {
        if (_gameData is null)
            return _defaultMeleeReach;
        string key = weaponItemId ?? string.Empty;
        if (_meleeReachByWeapon.TryGetValue(key, out float reach))
            return reach;

        var weapon = weaponItemId is not null && _gameData.Items.TryGetValue(weaponItemId, out var def) ? def : null;
        reach = WeaponCombatProfile.Resolve(weapon, _gameData, _defaultMeleeReach).EffectiveMeleeReachMeters;
        _meleeReachByWeapon[key] = reach;
        return reach;
    }

    // ------------------------------------------------------------------------------------------- damage

    private void OnDamage(DamageApplied e)
    {
        // A hit the shield soaked entirely shows a shield glint, not a red "0", a flash and a shake (V8 N2); one a boss's
        // health gate held shows its own "the form resists" pulse instead (Q-20). The rule is CombatFeel's, the same
        // one the hurt animations follow.
        _feel.OnDamage(e);
        if (!CombatFeel.HurtsTarget(e))
        {
            if (e.HeldByHealthGate)
                _particles.EmitGateResist(e.HitPoint);
            else
                _particles.EmitShieldAbsorb(e.HitPoint);
            return;
        }

        bool targetIsPlayer = _feel.IsPlayer(e.Target);
        if (targetIsPlayer)
            DamageVignette.OnPlayerHit(e.IsCritical);

        HitFlashes.Flash(e.Target);
        CombatText.SpawnDamage(e.Target, e.HitPoint, e.Amount, e.IsCritical, targetIsPlayer);

        if (_skillProfiles.TryResolveForSkill(e.SkillId, out var skillProfile))
        {
            _particles.EmitSkillProfileTargetImpact(e.HitPoint, skillProfile, e.IsCritical);
            _skillVfx.SpawnProfileTargetAccent(e.HitPoint, skillProfile, e.IsCritical);
            return;
        }

        string? elementId = ResolveElementId(e.SkillId);
        var (primary, accent) = _palette.ResolveHitColors(elementId, e.IsCritical);
        if (e.IsCritical && elementId is not null)
            primary = Color.Lerp(primary, AmazoniaUiTheme.AmberBright, 0.40f);
        _particles.EmitHitImpact(e.HitPoint, primary, accent, e.IsCritical);
    }

    /// <summary>
    /// A hit pushed an actor (V12, "garantir vfx"): a skid of dust from where it stopped, thrown back along the push.
    /// The camera kick of the push is the hit's own (<see cref="CombatFeel.OnDamage"/>), so nothing kicks it twice.
    /// The dust takes the colour of the ground the player stands on, the only surface this class is told about; pushes
    /// happen at melee distance of her.
    /// </summary>
    private void OnKnockbackApplied(KnockbackApplied e)
    {
        if (TryGetSkidPush(e, out var push))
            _particles.EmitKnockbackSkid(e.Position, push, SurfaceDustColor(_lastKnownSurface));
    }

    /// <summary>The ground-plane push a skid is drawn along; false when the actor barely moved (pinned against a blocker).</summary>
    internal static bool TryGetSkidPush(in KnockbackApplied e, out Vector3 push)
    {
        push = new Vector3(e.Displacement.X, 0f, e.Displacement.Z);
        return push.LengthSquared() >= MinSkidDisplacementMeters * MinSkidDisplacementMeters;
    }

    // ------------------------------------------------------------------------------------------- abilities

    private void OnAbilityCast(AbilityCast e)
    {
        if (_skillProfiles.TryResolveForSkill(e.SkillId, out var profile))
            _particles.EmitSkillProfileExecution(e.TargetPoint ?? e.Origin, e.Direction, profile);
        else
            _particles.EmitAbilityCast(e.TargetPoint ?? e.Origin, e.Direction, _palette.ResolveCastRecipe(ResolveElementId(e.SkillId)));
    }

    private void OnAbilityTelegraphStarted(AbilityTelegraphStarted e)
    {
        if (UsesVineWhip(e.SkillId))
            _vineWhip.Prepare(e);
        var profile = ResolveSkillProfile(e.SkillId);
        // The rich telegraph when the skill surfaces can be drawn, the plain amber area otherwise; never both (R8-04).
        if (_skillVfx.CanDrawSurfaces)
            _skillVfx.OnTelegraphStarted(e, profile);
        else
            _fallbackAreas.OnTelegraphStarted(e);
    }

    private void OnAbilityZoneSpawned(AbilityZoneSpawned e)
    {
        var profile = ResolveSkillProfile(e.SkillId);
        if (_skillVfx.CanDrawSurfaces)
            _skillVfx.OnZoneSpawned(e, profile);
        else
            _fallbackAreas.OnZoneSpawned(e);
        _feel.OnZoneSpawned(e);
    }

    private void OnAbilityZoneExpired(AbilityZoneExpired e)
    {
        _skillVfx.OnZoneExpired(e);
        _fallbackAreas.OnZoneExpired(e);
    }

    private void OnAbilityLineStruck(AbilityLineStruck e)
    {
        var profile = ResolveSkillProfile(e.SkillId);
        if (UsesVineWhip(e.SkillId))
            _vineWhip.Strike(e);
        else
            _skillVfx.OnLineStruck(e, profile);
        _feel.OnLineStruck(e);
    }

    private void OnAbilityDashStruck(AbilityDashStruck e) => _skillVfx.OnDashStruck(e, ResolveSkillProfile(e.SkillId));

    private SkillVfxProfile? ResolveSkillProfile(string? skillId) =>
        _skillProfiles.TryResolveForSkill(skillId, out var profile) ? profile : null;

    private void OnAbilityZoneConducted(AbilityZoneConducted e)
    {
        _skillVfx.OnZoneConducted(e, ResolveElementId(e.TriggerSkillId));
        _feel.OnZoneConducted(e);
    }

    private bool UsesVineWhip(string skillId) =>
        _vineWhip.IsReady && _gameData is not null && _gameData.Skills.TryGetValue(skillId, out var skill)
        && skill.VfxAssetId == VineWhipVfx.AssetId;

    private string? ResolveElementId(string? skillId)
    {
        if (string.IsNullOrEmpty(skillId) || _gameData is null)
            return null;
        return _gameData.Skills.TryGetValue(skillId, out var skill) ? skill.ElementId : null;
    }

    // ------------------------------------------------------------------------------------------- enemy abilities

    /// <summary>The Eco-Faminto throws its voice (V70): pale rings ripple in the air where it comes from.</summary>
    private void OnVoiceLureStarted(VoiceLureStarted e) => _voiceLures.Start(in e);

    private void OnVoiceLureEnded(VoiceLureEnded e) => _voiceLures.End(e.Actor);

    /// <summary>The ambush strike of a sprung lure: one fast ring snaps out of the attacker (the hit itself is <see cref="OnDamage"/>).</summary>
    private void OnAmbushStruck(AmbushStruck e) => _voiceLures.Flash(e.Position);

    // ------------------------------------------------------------------------------------------- world events

    private void OnActorKilled(ActorKilled e)
    {
        _voiceLures.ForgetIndex(e.ActorId);
        if (string.Equals(e.DefinitionId, "void_anhanga", StringComparison.Ordinal))
            _toolsAndDeadLights.Play("ash_dissipation", e.Position, duration: 1.15f, size: 2.7f, additive: false);
        string? archetype = e.DefinitionId is not null && _gameData?.Enemies.TryGetValue(e.DefinitionId, out var enemy) == true
            ? enemy.Archetype
            : null;
        switch (DeathVfxStyles.Resolve(e.Faction, archetype))
        {
            case DeathVfx.Spirit:
                _particles.EmitHostileDeath(e.Position, toxic: false);
                break;
            case DeathVfx.Toxic:
                _particles.EmitHostileDeath(e.Position, toxic: true);
                break;
            case DeathVfx.Splinters:
                _particles.EmitSplinterBurst(e.Position);
                break;
        }
    }

    private void OnItemConsumed(ItemConsumed e)
    {
        if (_gameData is null || !_gameData.Items.TryGetValue(e.ItemId, out var item))
            return;
        if (item.HealSapAmount <= 0f && item.HealHealthAmount <= 0f)
            return;

        // What the item restores decides its look and its word, not its id (R8-09, R8-10).
        bool sap = item.HealSapAmount > item.HealHealthAmount;
        _particles.EmitExtractConsume(_lastKnownActorPosition, sap);
        string word = _text.Get(sap ? "ui.hud.extract_sap_short" : "ui.hud.extract_health_short");
        CombatText.SpawnOverPlayer("+" + word, sap ? HealSapText : HealHealthText, 0.58f, 1.0f);
    }

    private void OnRegen(Actor actor, RegenResource resource, int amount) =>
        CombatText.SpawnRegen(actor.GetInterpolatedPosition(_drawAlpha), _feel.IsPlayer(actor.Id), resource, amount,
            resource == RegenResource.Sap ? HealSapText : HealHealthText);

    private void OnLevelUp(LevelUp _) => _particles.EmitLevelUp(_lastKnownActorPosition);

    private void OnRootSealOpened(RootSealOpened e) => _particles.EmitRootSealOpened(e.Position);

    /// <summary>A tool that hides its user bursts into smoke (R8-09: by its typed effect, not by id).</summary>
    private void OnToolUsed(ToolUsed e)
    {
        if (e.HidesUser)
            _particles.EmitSmokeBurst(e.Position);
        if (string.Equals(e.ToolItemId, "smoke_gourd", StringComparison.Ordinal))
            _toolsAndDeadLights.Play("smoke_gourd", e.Position + Vector3.Up * 0.65f, duration: 0.72f, size: 2.1f, additive: false);
    }

    private void OnSealStoneAligned(SealStoneAligned e)
    {
        _particles.EmitSealStoneAligned(e.Position);
        _particles.EmitStoneGrind(e.Position);
    }

    private void OnBossPhaseChanged(BossPhaseChanged e)
    {
        switch (e.PhaseName)
        {
            case "thorn_burst":
                _particles.EmitBossThornBurst(e.Position);
                return;
            case "shadow_lunge":
                _particles.EmitBossPhaseBurst(e.Position);
                _toolsAndDeadLights.Play("escaping_flash", e.Position + Vector3.Up * 0.9f, duration: 0.45f, size: 2.2f);
                return;
            case "fear_blink":
                _toolsAndDeadLights.Play("escaping_flash", e.Position + Vector3.Up * 0.85f, duration: 0.48f, size: 2.1f);
                _toolsAndDeadLights.Play("cold_mist", e.Position + Vector3.Up * 0.5f, duration: 1.1f, size: 2.3f, additive: false);
                return;
            case "dead_lights_orbs":
                _particles.EmitBossPhaseBurst(e.Position);
                _toolsAndDeadLights.Play("dead_lights_pulse", e.Position + Vector3.Up * 2.8f, duration: 0.65f, size: 3.1f);
                return;
            case "dead_lights_beam":
                _particles.EmitBossPhaseBurst(e.Position);
                _toolsAndDeadLights.Play("dead_lights_beam", e.Position + Vector3.Up * 1.4f, duration: 0.85f, size: 3.6f);
                return;
        }
        _particles.EmitBossPhaseBurst(e.Position);
        if (string.Equals(e.BossId, "void_anhanga", StringComparison.Ordinal))
            _toolsAndDeadLights.Play("dead_lights_pulse", e.Position + Vector3.Up * 0.8f, duration: 0.75f, size: 2.4f);
    }

    private void OnEnemyStateEntered(EnemyStateEntered e)
    {
        if (string.Equals(e.EnemyDefinitionId, "void_anhanga", StringComparison.Ordinal) &&
            string.Equals(e.StateId, "Attack", StringComparison.Ordinal))
            _toolsAndDeadLights.Play("dead_lights_beam", e.Position + Vector3.Up * 1.1f, duration: 0.8f, size: 2.8f);
    }

    private void OnRespecPerformed(RespecPerformed e)
    {
        var accent = _palette.ResolveElementColor(e.ElementId);
        _ritual.Begin(e.CampfirePosition, e.PlayerPosition, accent);
        Campfires.TriggerSurge(e.CampfirePosition, accent);
        _particles.EmitRitualMolt(e.PlayerPosition, e.CampfirePosition, accent);
        _feel.OnRespecPerformed();
    }

    private void OnAshRitePerformed(AshRitePerformed e)
    {
        _footprints.Clear();
        _particles.EmitRitualMolt(e.FromPosition, e.FromPosition + Vector3.Up * 0.25f, AmazoniaUiTheme.AmberBright);
        _particles.EmitRitualMolt(e.DestinationPosition, e.DestinationPosition + Vector3.Up * 0.25f, AmazoniaUiTheme.AmberBright);
        Campfires.TriggerSurge(e.DestinationPosition, AmazoniaUiTheme.AmberBright);
        _feel.OnAshRitePerformed();
    }

    private T Own<T>(T disposable) where T : IDisposable
    {
        _owned.Add(disposable);
        return disposable;
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();

        for (int i = _owned.Count - 1; i >= 0; i--)
            _owned[i].Dispose();
        _owned.Clear();
    }
}
