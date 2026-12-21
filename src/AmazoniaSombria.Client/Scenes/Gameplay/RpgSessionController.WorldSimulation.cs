using AmazoniaSombria.Core.Actors;
using AmazoniaSombria.Core.AI;
using AmazoniaSombria.Core.Combat;
using AmazoniaSombria.Core.Definitions;
using AmazoniaSombria.Core.Events;
using AmazoniaSombria.Core.Movement;
using AmazoniaSombria.Core.Navigation;
using AmazoniaSombria.Core.Perception;
using AmazoniaSombria.Core.Spatial;
using AmazoniaSombria.Core.World;
using Microsoft.Xna.Framework;

namespace AmazoniaSombria.Client.Scenes.Gameplay;

public sealed partial class RpgSessionController
{
    /// <summary>Collision radius of a common enemy; also the clearance the global navigation grid keeps (§8.9).</summary>
    private const float EnemyRadiusMeters = 0.45f;
    private const float BossRadiusMeters = 0.95f;

    /// <summary>Height of an enemy's body centre: projectile flight height and the melee strike's line of sight.</summary>
    private const float EnemyBodyHeightMeters = 0.85f;

    /// <summary>A ranged enemy's spit leaves its mouth this far ahead of its centre.</summary>
    private const float ProjectileMuzzleForwardMeters = 0.6f;

    /// <summary>Where a boss's mist bolts appear relative to its centre.</summary>
    private const float MistBoltMuzzleForwardMeters = 0.8f;
    private const float MistBoltMuzzleHeightMeters = 1.1f;

    /// <summary>Patrol shape of a map spawner: its home and a second point offset by these shares of the span.</summary>
    private const float MinPatrolSpanMeters = 2.0f;
    private const float PatrolOffsetXShare = 0.8f;
    private const float PatrolOffsetZShare = -0.55f;

    /// <summary>Navigation blocks rasterized ahead of need per simulation step, beyond the synchronous disc.</summary>
    private const int NavWarmUpBlocksPerStep = 2;

    /// <summary>
    /// Disc of navigation rasterized at once around the player at load and after a teleport (about 120 blocks), so
    /// no agent near the player fills a block on the step it first plans through it (W4 review).
    /// </summary>
    private const float NavSyncFillRadiusMeters = 40f;

    /// <summary>A player displacement larger than this between two steps is a teleport (no run or dodge covers it).</summary>
    private const float NavTeleportJumpMeters = 8f;

    /// <summary>Danger of a point outside every region: no zone, so no night danger.</summary>
    private const float NoZoneNightDangerMult = 1f;

    /// <summary>Every enemy behavior_json, parsed once at session start (R1-10): strict in DEBUG, lenient in Release.</summary>
    private readonly EnemyBehaviorCatalog _enemyBehaviors;

    private EnemyAiTuning _aiTuning = null!;
    private float _navWarmUpRadiusMeters;
    private PerceptionTuning _perception = null!;
    private NavigationService? _navigation;
    private NavigationService? _bossNavigation;
    private Vector3? _lastNavPlayerPosition;
    private IOcclusionQuery _blockerOcclusion = null!;
    private Func<string, bool> _isEnemyNightOnly = null!;
    private Func<ActorId, bool> _canNightEnemyLeave = null!;
    private readonly Dictionary<string, float> _toolLightRadius = new(StringComparer.Ordinal);

    /// <summary>Reinforcements each living boss summoned (V13): removed with the boss when a lost fight resets.</summary>
    private readonly Dictionary<ActorId, List<ActorId>> _bossAdds = new();
    private readonly List<BossPoisonTrailPatch> _bossPoisonTrailPatches = new();

    public IReadOnlyList<BossPoisonTrailPatch> BossPoisonTrailPatches => _bossPoisonTrailPatches;

    private bool? _wasBreu;
    private bool _nightReleasePending;

    /// <summary>Horizontal radius of an enemy projectile's hit test; presentation draws the spit at this size.</summary>
    public float EnemyProjectileHitRadiusMeters => _enemyProjectileHitRadiusMeters;

    /// <summary>True while the encounter is in the Breu (the deep-night phase of the hour it reads, see <see cref="EvaluateBreu"/>).</summary>
    public bool IsBreu => EvaluateBreu();

    /// <summary>What the enemy's current windup threatens, from the numbers the hit test uses (R8-02, V20).</summary>
    public EnemyThreatShape GetAttackThreat(EnemyUnit unit)
    {
        ArgumentNullException.ThrowIfNull(unit);
        if (unit.BossSpecialWindupRemainingSeconds > 0f &&
            _bossEncounters.TryGetValue(unit.Definition.Id, out var encounter))
        {
            float progress = Math.Clamp(
                1f - unit.BossSpecialWindupRemainingSeconds / MathF.Max(0.01f, unit.BossSpecialWindupDurationSeconds),
                0f, 1f);
            switch (unit.ActiveBossSpecialId)
            {
                case BossEncounterProfile.ThornBurstAttackId when encounter.ThornBurst is { } thorn:
                    return new EnemyThreatShape(EnemyThreatKind.Disc, unit.Actor.Position, thorn.RadiusMeters,
                        Vector3.Zero, 0f, progress);
                case BossEncounterProfile.ShadowLungeAttackId when encounter.ShadowLunge is { } lunge:
                    return new EnemyThreatShape(EnemyThreatKind.Lane, unit.Actor.Position, lunge.HitRadiusMeters,
                        unit.Actor.Position + unit.BossSpecialDirection * lunge.DashDistanceMeters,
                        lunge.HitRadiusMeters, progress);
                case BossEncounterProfile.FearBlinkAttackId when encounter.FearBlink is { } blink:
                    return new EnemyThreatShape(EnemyThreatKind.Disc, unit.Actor.Position, blink.PulseRadiusMeters,
                        Vector3.Zero, 0f, progress);
                case BossEncounterProfile.DeadLightsBeamAttackId when encounter.DeadLightsBeam is { } beam:
                    return new EnemyThreatShape(EnemyThreatKind.Lane, unit.Actor.Position, beam.WidthMeters * 0.5f,
                        unit.Actor.Position + unit.BossSpecialDirection * beam.RangeMeters,
                        beam.WidthMeters * 0.5f, progress);
                case BossEncounterProfile.DeadLightsOrbsAttackId when encounter.DeadLightsOrbs is { } orbs:
                    return new EnemyThreatShape(EnemyThreatKind.Disc, unit.Actor.Position,
                        MathF.Min(orbs.OrbRangeMeters * 0.35f, 4.0f), Vector3.Zero, 0f, progress);
            }
        }
        return EnemyAttackGeometry.Compute(unit.Brain, unit.Profile, _enemyProjectileHitRadiusMeters);
    }

    private void ApplyPeriodicStatusDamage(Actor target, float dt, float defenderEquipDefense)
    {
        if (target.StatusEffects.AdvancePoisonDamage(dt) is not { } tick)
            return;
        var request = new DamageRequest(tick.Source, target.Id, null, tick.Amount, target.Position, Vector3.Zero);
        Combat.Resolve(in request, Session.SimulatedSeconds, Difficulty, 0f, defenderEquipDefense);
    }

    /// <summary>
    /// Interactables and enemies from the map's `gameplay` and `props` layers (§8.20.5): named NPCs, Fogueiras de Pedra,
    /// Cabanas de Troca, the Totem dos 5 Caminhos and the Spawners.
    /// </summary>
    private void SpawnWorldContent()
    {
        InitializeWorldSimulation();

        foreach (var npc in _layout.Npcs)
        {
            Interactables.Add(new WorldInteractable(npc.NpcId, "npc",
                _data.Npcs.TryGetValue(npc.NpcId, out var def) ? def.DisplayName : npc.NpcId,
                PlaceOnGround(npc.Position.X, npc.Position.Y), new Color(145, 118, 86)));
        }

        foreach (var prop in _layout.Props.Where(p => string.Equals(p.AssetId, TotemAssetId, StringComparison.Ordinal)))
        {
            Interactables.Add(new WorldInteractable(TotemInteractableId, "totem", _text.Get("ui.interact.totem"),
                PlaceOnGround(prop.Position.X, prop.Position.Y), new Color(98, 178, 146)));
        }

        foreach (var fire in _layout.Campfires)
        {
            Interactables.Add(new WorldInteractable(fire.CampfireId, "campfire", _text.Get("ui.interact.campfire"),
                PlaceOnGround(fire.Position.X, fire.Position.Y), new Color(235, 138, 52)));
        }

        foreach (var shop in _layout.Shops)
        {
            Interactables.Add(new WorldInteractable(shop.ShopId, "shop", _text.Get("ui.interact.shop"),
                PlaceOnGround(shop.Position.X, shop.Position.Y), new Color(214, 176, 84)));
        }

        // Destructible map props (M1 training posts, D14) become neutral targetable actors.
        foreach (var prop in _layout.Props)
        {
            if (!prop.Destructible)
                continue;
            float maxHp = prop.MaxHealth > 0f ? prop.MaxHealth : _trainingPostMaxHealth;
            var actor = Actors.Register(new Actor(prop.Name, Faction.Neutral, PlaceOnGround(prop.Position.X, prop.Position.Y), radiusMeters: 0.6f)
            {
                Health = new HealthComponent(maxHp),
            });
            var unit = new DestructiblePropUnit(prop, actor);
            DestructibleProps.Add(unit);
            _destructiblePropsByName[prop.Name] = unit;
        }

        SpawnAllSpawnerEnemies();
    }

    /// <summary>
    /// Reads the AI, perception and light data once per session and parses every enemy's behavior_json, so bad data
    /// fails when the session starts rather than when the enemy first spawns.
    /// </summary>
    private void InitializeWorldSimulation()
    {
        _aiTuning = EnemyAiTuning.FromBalance(_data);
        _perception = PerceptionTuning.FromBalance(_data);
        // Agents only simulate inside the activity radius (§8.20.4), so that is the area worth warming.
        _navWarmUpRadiusMeters = _data.GetConstant(BalanceKeys.ActorActivityRadiusMeters) +
                                 _data.GetConstant(BalanceKeys.ActorActivityHysteresisMeters);
        _blockerOcclusion = new DelegateOcclusionQuery((from, to) => GridRaycaster.TryGetFirstHit(_spatial, from, to, out _));
        _isEnemyNightOnly = id => _data.Enemies.TryGetValue(id, out var enemy) && enemy.IsNightOnly;
        _canNightEnemyLeave = CanNightEnemyLeave;

        // Light sources among the tools (the Lanterna de Copaíba): the typed light_radius_m of ItemEffects.
        foreach (var item in _data.Items.Values)
        {
            if (ItemEffects.Get(item.Id).LightRadiusMeters is > 0f and float radius)
                _toolLightRadius[item.Id] = radius;
        }

        _subscriptions.Add(_events.Subscribe<RootSealOpened>(e =>
        {
            _navigation?.OpenRootSeal(e.ZoneId);
            _bossNavigation?.OpenRootSeal(e.ZoneId);
        }));
    }

    /// <summary>
    /// The global navigation grid (§8.9) at the clearance of a common enemy, created on first use so the seal state
    /// of the loaded save is already in place; blockers placed or changed later re-rasterize their blocks.
    /// </summary>
    private NavigationService Navigation => _navigation ??= CreateNavigation(EnemyRadiusMeters);

    /// <summary>The same grid at a boss's clearance (0.95 m), so a boss never plans through a gap it cannot pass.</summary>
    private NavigationService BossNavigation => _bossNavigation ??= CreateNavigation(BossRadiusMeters);

    private NavigationService CreateNavigation(float clearanceMeters)
    {
        var navigation = NavigationService.CreateForWorld(
            _terrain, _spatial, _wading, _layout.RootSeals, RootSeals.IsZoneUnlocked, clearanceMeters);
        // A felled or regrown tree, a structure placed after load: the blocks it touches are rasterized again.
        if (_spatial is SpatialHashGrid hash)
            _subscriptions.Add(hash.SubscribeBlockerChanges(box => navigation.InvalidateStaticBlocker(box)));
        return navigation;
    }

    /// <summary>
    /// The Breu is the deep-night phase of the hour the encounter rules read (pure lookup, no lighting recomputed): the
    /// mission's local period while one is imposed (V103), otherwise the world clock.
    /// </summary>
    private bool EvaluateBreu()
    {
        var read = _getGameplayHours ?? _getTimeOfDayHours;
        return read is not null && TimeOfDay.PhaseAtHour(read()) == DayPhase.DeepNight;
    }

    private void SpawnAllSpawnerEnemies()
    {
        bool isBreu = EvaluateBreu();
        Spawns.ClearBindings();
        Spawns.SetTimeOfDay(isBreu, _isEnemyNightOnly);
        foreach (var slot in Spawns.Slots)
        {
            if (Spawns.IsSlotActive(slot.SlotIndex))
                SpawnSlotEnemy(slot);
        }
        _wasBreu = isBreu;
    }

    private void SpawnSlotEnemy(SpawnSlot slot)
    {
        if (!_data.Enemies.TryGetValue(slot.Spawner.EnemyId, out var enemy))
            return;
        var unit = SpawnEnemy(enemy, PlaceOnGround(slot.PositionXZ.X, slot.PositionXZ.Y), slot.PatrolRadiusMeters);
        Spawns.BindActor(slot.SlotIndex, unit.Actor.Id);
    }

    /// <summary>
    /// Night rule of the map spawners (§8.13 <c>night_stalker</c>): night-only slots fill when the Breu begins and
    /// their enemies leave when it ends, each once its fight is over (an enemy chasing or striking at dawn finishes
    /// first, a falling body ends its fall). Mission encounters keep their own period (the mission forces the hour).
    /// </summary>
    private void UpdateNightSpawns(bool isBreu)
    {
        Spawns.SetTimeOfDay(isBreu, _isEnemyNightOnly);
        if (_wasBreu != isBreu)
        {
            _wasBreu = isBreu;
            _nightReleasePending = !isBreu;
            if (isBreu)
            {
                foreach (var slot in Spawns.CollectNightSlotsToPopulate(_isEnemyNightOnly))
                    SpawnSlotEnemy(slot);
            }
        }

        if (!_nightReleasePending)
            return;
        var leaving = Spawns.ReleaseNightSlots(_isEnemyNightOnly, _canNightEnemyLeave, out int remaining);
        for (int i = 0; i < leaving.Count; i++)
            RemoveEnemyByActorId(leaving[i]);
        _nightReleasePending = remaining > 0;
    }

    /// <summary>
    /// A night enemy leaves after the Breu unless it is still fighting (chasing, striking, recovering or provoked
    /// while simulated) or its body is still on the ground (it leaves once the corpse is retired).
    /// </summary>
    private bool CanNightEnemyLeave(ActorId id)
    {
        for (int i = 0; i < Enemies.Count; i++)
        {
            var unit = Enemies[i];
            if (unit.Actor.Id != id)
                continue;
            if (unit.Actor.Health is not { IsAlive: true })
                return false;
            if (!_activity.IsActive(id))
                return true;
            bool engaged = unit.Brain.CurrentStateId is EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover ||
                           unit.Brain.Context.IsProvoked;
            return !engaged;
        }
        return true;
    }

    /// <summary>
    /// Respawns all spawner enemies when a new mission starts (P39), clearing previous spawner actors cleanly.
    /// </summary>
    public void RespawnWorldEnemies()
    {
        // Boss bodies stay where they fell while their respawn or their loot is pending (V102).
        for (int i = Enemies.Count - 1; i >= 0; i--)
        {
            if (IsBossBody(Enemies[i].Actor.Id))
                continue;
            Actors.Remove(Enemies[i].Actor.Id);
            Enemies.RemoveAt(i);
        }
        _bossAdds.Clear();
        _defenseWave.Clear();
        _activity.Clear();
        Projectiles.Clear();
        _lastDynamicObjectiveId = null;
        _spawnedBossObjectiveId = null;
        SpawnAllSpawnerEnemies();
    }

    /// <summary>Combat music requested by any living enemy pursuing the player, with boss cues taking priority.</summary>
    public string? CombatMusicCue
    {
        get
        {
            bool engaged = false;
            for (int i = 0; i < Enemies.Count; i++)
            {
                EnemyUnit unit = Enemies[i];
                if (unit.Actor.Health is not { IsAlive: true } || !unit.Brain.Context.TargetIsPlayer ||
                    unit.Brain.CurrentStateId is not (EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover))
                    continue;

                engaged = true;
                if (!string.IsNullOrWhiteSpace(unit.Definition.MusicCue))
                    return unit.Definition.MusicCue;
            }

            return engaged && _data.Zones.TryGetValue(CurrentZoneId, out ZoneDefinition? zone)
                ? zone.CombatMusicCue
                : null;
        }
    }

    /// <summary>The local clock change the current mission needs since the last call (new period, passage or end), if any.</summary>
    public TimeOfDayRequest? ConsumePendingForcedTimeOfDay() => _missionClock.Update(Missions);

    public string? GetDestructiblePropVariant(string propName)
    {
        if (!_destructiblePropsByName.TryGetValue(propName, out var unit) || unit.Actor.Health is null)
            return null;
        if (!unit.Actor.Health.IsAlive)
            return "broken";
        return unit.Actor.Health.Current / MathF.Max(1f, unit.Actor.Health.Max) <= 0.5f ? "cracked" : "intact";
    }

    /// <summary>
    /// Returns the active mission and its current objective for HUD/Map tracking, or falls back to the next
    /// available story mission's opening objective so the player always sees where to go between missions.
    /// </summary>
    public (MissionDefinition? Mission, MissionObjectiveDefinition? Objective, bool IsAvailableNext) GetTrackedMissionForHud()
    {
        var active = Missions.GetActiveMission();
        if (active is not null)
            return (active, Missions.GetCurrentObjective(active.Id), false);

        var available = Missions.GetAvailableMissions();
        if (available.Count > 0)
        {
            var next = available[0];
            return (next, next.Objectives.OrderBy(o => o.StepOrder).FirstOrDefault(), true);
        }

        return (null, null, false);
    }

    internal EnemyUnit SpawnEnemy(EnemyDefinition def, Vector3 pos, float patrolRadiusMeters = 3.5f)
    {
        var profile = _enemyBehaviors.ProfileOf(def.Id);
        var actor = Actors.Register(new Actor(def.Id, Faction.Hostile, pos, radiusMeters: def.IsBoss ? BossRadiusMeters : EnemyRadiusMeters)
        {
            EnemyDef = def,
            Health = new HealthComponent(def.MaxHealth * Difficulty.EnemyHealthMult),
            FrontalArmorArcCos = profile.FrontalArmorArcCos,
            FrontalDamageMult = profile.FrontalDamageMult,
        });
        float patrolSpan = MathF.Max(MinPatrolSpanMeters, patrolRadiusMeters);
        var brain = new EnemyBrainContext(actor, pos, profile, _aiTuning,
            [pos, PlaceOnGround(pos.X + patrolSpan * PatrolOffsetXShare, pos.Z + patrolSpan * PatrolOffsetZShare)])
        {
            Target = PlayerActor,
        };

        BossPhaseMachine? bossPhases = null;
        if (def.IsBoss)
        {
            var encounter = _bossEncounters[def.Id];
            bossPhases = encounter.CreatePhaseMachine();
            if (encounter.MistPulse is { } mist)
                bossPhases.PrimePattern(_bossScreamCooldownSeconds * mist.InitialCooldownMult);
            else if (encounter.PatternCooldownSeconds > 0f)
                bossPhases.PrimePattern(encounter.PatternCooldownSeconds);
            // V62: gated from birth, since the player's strikes of this step resolve before the boss's first update.
            bossPhases.GateHealth(actor.Health!, BossLightLead(encounter, pos, CarriedLightRadius()));
        }

        var awareness = new AwarenessMeter(_stealthFillRate, _stealthDecayRate);
        var unit = new EnemyUnit(actor, new EnemyStateMachine(brain), def, profile, awareness, bossPhases);
        Enemies.Add(unit);
        return unit;
    }

    private bool IsActorAlive(ActorId id) => Actors.TryGet(id)?.Health is { IsAlive: true };

    /// <summary>
    /// Takes an enemy out of the world with the spit and mist bolts it still has in flight. Removing a boss also
    /// removes the reinforcements it summoned (V13), so a fight that restarts never begins with leftover adds.
    /// </summary>
    private void RemoveEnemyByActorId(ActorId id)
    {
        for (int i = Enemies.Count - 1; i >= 0; i--)
        {
            if (Enemies[i].Actor.Id != id)
                continue;
            Actors.Remove(id);
            Enemies.RemoveAt(i);
            _activity.Forget(id);
            Projectiles.RemoveAll(p => p.SourceId == id);
            if (_bossAdds.Remove(id, out var adds))
            {
                foreach (var add in adds)
                    RemoveEnemyByActorId(add);
            }
            return;
        }
    }

    /// <summary>The reinforcements a boss summoned that are still in the world (alive or falling).</summary>
    internal IReadOnlyList<ActorId> GetBossAdds(ActorId bossId) =>
        _bossAdds.TryGetValue(bossId, out var adds) ? adds.Where(id => Actors.TryGet(id) is not null).ToArray() : [];

    private Vector3 PlaceOnGround(float x, float z) => new(x, _terrain.GetHeight(x, z), z);

    private void UpdateEnemies(float dt, float playerDefense, bool playerSprinting)
    {
        TickBossPoisonTrailPatches(dt);
        bool isBreu = EvaluateBreu();
        UpdateNightSpawns(isBreu);
        PrepareNavigationAroundPlayer();

        _separationBuffer.Clear();
        HighestEnemyAwareness = 0f;

        PerceptionPosture posture = PlayerIsInCover && !playerSprinting
            ? PerceptionPosture.Crouching
            : playerSprinting
                ? PerceptionPosture.Sprinting
                : PerceptionPosture.Standing;
        float lanternRadius = CarriedLightRadius();
        var prey = PerceivablePrey();

        for (int i = 0; i < Enemies.Count; i++)
        {
            var unit = Enemies[i];
            if (unit.Actor.Health is not { IsAlive: true })
            {
                _activity.MarkInactive(unit.Actor);
                // The brain keeps counting its time in Dead so the body is retired after the death presentation.
                unit.Brain.Update(dt);
                continue;
            }
            bool huntsEscort = ActiveEscort is { IsRescued: false } escortTarget && unit.Brain.Context.Target?.Id == escortTarget.Actor.Id;
            bool wasActive = _activity.IsActive(unit.Actor.Id);
            // A mission boss is always simulated; an arena boss waiting for a challenger sleeps like anyone else (V102).
            if (!_activity.Update(unit.Actor, PlayerActor.Position,
                    (unit.Definition.IsBoss && !_bossArenas.IsFreeBoss(unit.Actor.Id)) || huntsEscort))
                continue;

            var context = unit.Brain.Context;
            context.Navigator ??= CreateNavigator(unit);
            if (!wasActive)
            {
                // Nothing ran while it slept: a voice lure it had going is over (V70), its clocks start again.
                NpcAbilities.Reset(unit.Actor);
                context.Navigator.Reset();
                if (unit.Brain.CurrentStateId == EnemyStateId.Patrol)
                {
                    unit.Actor.Position = context.HomePosition;
                    context.PatrolIndex = 0;
                }
            }
            _separationBuffer.Add(unit.Actor);

            Actor target = huntsEscort ? ActiveEscort!.Actor : PlayerActor;
            context.Target = target;
            context.TargetIsPlayer = !huntsEscort;
            unit.Actor.StatusEffects.Tick(dt, unit.Actor.Health, unit.Actor.Sap);
            TickNpcAbilities(unit, dt, isBreu, prey);

            bool rawVisible = SeesTarget(unit, target, huntsEscort, isBreu, posture, lanternRadius);

            bool bossAlreadyEngaged = unit.Definition.IsBoss &&
                unit.Brain.CurrentStateId is EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover;

            if (PlayerIsInvisible && !huntsEscort && !bossAlreadyEngaged)
            {
                // A hit from an unseen attacker still leaves LastKnownTargetPosition, so the enemy goes Alert and
                // investigates the spot instead of chasing the invisible player. Engaged bosses resist mid-fight perma-blinding.
                unit.Awareness.Reset();
                unit.Brain.ClearProvocation();
                context.TargetVisible = false;
                unit.Actor.HasDetectedPlayer = false;
            }
            else if (huntsEscort || unit.Definition.IsBoss)
            {
                context.TargetVisible = rawVisible;
            }
            else
            {
                bool alreadyEngaged = unit.Brain.CurrentStateId is EnemyStateId.Chase or EnemyStateId.Attack or EnemyStateId.Recover;
                bool detected = unit.Awareness.Update(dt, rawVisible);
                context.TargetVisible = detected || (alreadyEngaged && rawVisible);
                if (unit.Awareness.Value > HighestEnemyAwareness)
                    HighestEnemyAwareness = unit.Awareness.Value;
            }

            // Boss phases and their attack patterns, all from behavior_json (§8.13).
            if (unit.BossPhases is not null && unit.Actor.Health is { IsAlive: true })
                UpdateBossMechanics(unit, dt, playerDefense, lanternRadius);

            EnemyStateId previousState = unit.Brain.CurrentStateId;
            unit.Brain.Update(dt);
            if (unit.Brain.CurrentStateId != previousState &&
                unit.Brain.CurrentStateId is EnemyStateId.Alert or EnemyStateId.Attack)
            {
                _events.Publish(new EnemyStateEntered(
                    unit.Actor.Id,
                    unit.Definition.Id,
                    unit.Brain.CurrentStateId.ToString(),
                    unit.Actor.Position));
            }

            Vector3 dir = context.DesiredMoveDirection;
            if (dir.LengthSquared() > 1e-4f)
            {
                float phaseBoost = unit.BossPhases?.CurrentPhase.AggressionMultiplier ?? 1f;
                float speed = unit.Definition.MoveSpeed *
                              phaseBoost *
                              context.MoveSpeedMultiplier *
                              unit.Actor.StatusEffects.GetMoveSpeedMultiplier(_slowMoveSpeedFloor);
                unit.Actor.Position = ResolveNpcMovement(unit.Actor, unit.Actor.Position + dir * speed * dt);
                unit.Actor.YawRadians = MathF.Atan2(dir.X, dir.Z);
                if (unit.BossPhases is not null && _bossEncounters.TryGetValue(unit.Definition.Id, out var encounter))
                    EmitBossPoisonTrail(unit, encounter, unit.Actor.Position);
            }
            else if (unit.Brain.CurrentStateId == EnemyStateId.Attack && target.Health is { IsAlive: true })
            {
                Vector3 face = target.Position - unit.Actor.Position;
                if (face.X * face.X + face.Z * face.Z > 1e-4f)
                    unit.Actor.YawRadians = MathF.Atan2(face.X, face.Z);
            }

            if (context.AttackTriggeredThisCycle)
                ResolveEnemyAttack(unit, target, playerDefense);
        }

        ApplyBossPoisonTrailContacts();
        RetireExpiredCorpses();

        // Living enemies never stack on each other nor stand inside the player.
        _actorSeparation.Separate(_separationBuffer, PlayerActor, padding: 0.12f, resolveMove: _resolveNpcMovement);
    }

    /// <summary>
    /// One perception rule for every observer (§8.10): range R·m_luz·m_postura from data, R widened in the Breu by
    /// the night danger of the observer's zone (V54), m_luz lifted on a target inside the carried light (V59),
    /// aperture θ from behavior_json, eye-to-chest line of sight. Bosses and escort hunters see through bushes.
    /// </summary>
    private bool SeesTarget(EnemyUnit unit, Actor target, bool huntsEscort, bool isBreu, PerceptionPosture posture, float lanternRadius)
    {
        float nightDanger = isBreu ? ZoneNightDanger(unit.Actor.Position) : NoZoneNightDangerMult;
        if (huntsEscort)
        {
            // Hunting the escort: a fixed wide sweep that ignores light and the player's posture.
            var hunt = new VisionParameters(
                (unit.Definition.DetectionRadius + _aiTuning.EscortHunterDetectionBonusMeters) *
                PerceptionTuning.NightDangerRangeMultiplier(isBreu, nightDanger),
                360f, 1f, 1f, _perception.EyeHeightMeters, _perception.ChestHeightMeters);
            return VisionCone.CanSee(unit.Actor, target, in hunt, _blockerOcclusion);
        }

        bool targetLit = IsInsideCarriedLight(target.Position, lanternRadius);
        var vision = _perception.ForObserver(
            unit.Definition.DetectionRadius,
            unit.Profile.FieldOfViewDegrees,
            unit.Profile.LightMultiplier,
            isBreu,
            nightDanger,
            targetLit,
            posture);
        return VisionCone.CanSee(unit.Actor, target, in vision, unit.Definition.IsBoss ? _blockerOcclusion : _occlusion);
    }

    /// <summary>True when the point stands inside the light the player carries (the Lanterna de Copaíba lights its bearer).</summary>
    private bool IsInsideCarriedLight(Vector3 point, float lanternRadius) =>
        lanternRadius > 0f && HorizontalDistance(point, PlayerActor.Position) <= lanternRadius;

    /// <summary><c>zones.night_danger_mult</c> of the zone the point is in (P10).</summary>
    private float ZoneNightDanger(Vector3 position) =>
        _regions.ZoneAt(position.X, position.Z) is { } zone ? _data.Zones[zone].NightDangerMult : NoZoneNightDangerMult;

    /// <summary>
    /// Fills the navigation around the player at once on the first step and after a teleport (map travel, Rito das
    /// Cinzas, respawn), then keeps warming the activity radius a couple of blocks per step.
    /// </summary>
    private void PrepareNavigationAroundPlayer()
    {
        var player = PlayerActor.Position;
        if (_lastNavPlayerPosition is not { } last || HorizontalDistance(last, player) > NavTeleportJumpMeters)
            Navigation.Grid.FillAround(player, NavSyncFillRadiusMeters);
        _lastNavPlayerPosition = player;
        Navigation.Grid.WarmUp(player, _navWarmUpRadiusMeters, NavWarmUpBlocksPerStep);
    }

    /// <summary>
    /// Path steering for one enemy: a boss plans at its own clearance (its arena filled at once when it first moves);
    /// each agent's replan cadence is offset by its id so agents spawned together never search on the same step.
    /// </summary>
    private PathFollower CreateNavigator(EnemyUnit unit)
    {
        var navigation = unit.Definition.IsBoss ? BossNavigation : Navigation;
        if (unit.Definition.IsBoss)
            navigation.Grid.FillAround(unit.Actor.Position, NavSyncFillRadiusMeters);
        var id = unit.Actor.Id;
        float offset = PathFollower.PhaseOffsetFor(id.Index * 31 + id.Generation, _aiTuning.PathReplanSeconds);
        return new PathFollower(navigation, _aiTuning.PathReplanSeconds, _aiTuning.WaypointReachMeters, offset);
    }

    /// <summary>Light radius of the brightest light the player carries (Lanterna de Copaíba), or 0.</summary>
    private float CarriedLightRadius()
    {
        float radius = 0f;
        foreach (string tool in Tools.Tools)
        {
            if (_toolLightRadius.TryGetValue(tool, out float r) && r > radius)
                radius = r;
        }
        return radius;
    }

    /// <summary>
    /// The enemy's basic strike: spit for a ranged enemy, otherwise a melee hit (night danger never scales it, V54). An
    /// ambush armed by a sprung voice lure multiplies this one strike and is spent by it, hit or miss (V70).
    /// </summary>
    private void ResolveEnemyAttack(EnemyUnit unit, Actor target, float playerDefense)
    {
        float damage = unit.Definition.AttackDamage * NpcAbilities.SpendStrikeMultiplier(unit.Actor, target.Id);
        if (unit.Profile.IsRanged)
        {
            SpawnEnemyProjectile(unit, damage);
            return;
        }

        var context = unit.Brain.Context;
        if (unit.Profile.IsFastLunge)
        {
            Vector3 lungeDir = context.HorizontalDirectionTo(target.Position);
            if (lungeDir.LengthSquared() > 1e-4f)
                unit.Actor.Position = ResolveNpcMovement(unit.Actor, unit.Actor.Position + lungeDir * _aiTuning.FastLungeMeters);
        }

        var bodyOffset = Vector3.Up * EnemyBodyHeightMeters;
        if (EnemyAttackGeometry.IsInMeleeReach(context, target.Position) &&
            !GridRaycaster.TryGetFirstHit(_spatial, unit.Actor.Position + bodyOffset, target.Position + bodyOffset, out _))
        {
            Vector3 push = context.HorizontalDirectionTo(target.Position) * _enemyAttackKnockbackMeters;
            var req = new DamageRequest(unit.Actor.Id, target.Id, null, damage, target.Position, push);
            Combat.Resolve(in req, Session.SimulatedSeconds, Difficulty, 0f, target == PlayerActor ? playerDefense : 0f);
        }
    }

    /// <summary>
    /// Removes dead enemies once their body has stayed <c>enemy_corpse_s</c> (R4-16); the view fades it out over the
    /// end of that time. A defeated boss's reinforcements stay and fight on.
    /// </summary>
    private void RetireExpiredCorpses()
    {
        for (int i = Enemies.Count - 1; i >= 0; i--)
        {
            var unit = Enemies[i];
            if (unit.Brain.CurrentStateId != EnemyStateId.Dead || unit.Brain.DeadSeconds < _aiTuning.CorpseSeconds ||
                IsBossBody(unit.Actor.Id))
                continue;
            Actors.Remove(unit.Actor.Id);
            Enemies.RemoveAt(i);
            _activity.Forget(unit.Actor.Id);
            _bossAdds.Remove(unit.Actor.Id);
        }
    }

    /// <summary>
    /// Route for a scripted walker such as the M3 escort (§8.9): the global grid when the walker fits its clearance,
    /// otherwise a local grid inflated by the walker's own radius. Empty when no route exists.
    /// </summary>
    private IReadOnlyList<Vector3> FindGroundRoute(Vector3 from, Vector3 to, float radiusMeters)
    {
        if (radiusMeters > EnemyRadiusMeters)
            return GroundRoutePlanner.Find(from, to, radiusMeters, _terrain, _spatial, _wading);

        var route = new List<Vector3>();
        return Navigation.TryFindPath(from, to, route) ? route : Array.Empty<Vector3>();
    }

    private Vector3 ResolveNpcMovement(Actor actor, Vector3 destination) =>
        KinematicController.ResolveGroundMovement(actor.Position, destination, actor.RadiusMeters, _terrain, _spatial, _wading);

    private void UpdateBossMechanics(EnemyUnit boss, float dt, float playerDefense, float lanternRadius)
    {
        var phases = boss.BossPhases!;
        var encounter = _bossEncounters[boss.Definition.Id];
        // One form per step, and the health gate moved to the next threshold with the same light lead (V56, V62).
        if (phases.EvaluateHealth(boss.Actor.Health!, BossLightLead(encounter, boss.Actor.Position, lanternRadius)))
            OnBossPhaseEntered(boss, phases.CurrentPhase);

        if (boss.BossLungeRemainingSeconds > 0f)
        {
            UpdateBossShadowLunge(boss, encounter, dt, playerDefense);
            return;
        }

        bool engaged = boss.Brain.Context.TargetVisible && PlayerActor.Health is { IsAlive: true };
        if (boss.BossSpecialWindupRemainingSeconds > 0f)
        {
            boss.BossSpecialWindupRemainingSeconds = MathF.Max(0f, boss.BossSpecialWindupRemainingSeconds - dt);
            if (boss.BossSpecialWindupRemainingSeconds <= 0f)
            {
                string? active = boss.ActiveBossSpecialId;
                boss.ActiveBossSpecialId = null;
                ExecuteBossSpecial(boss, encounter, phases.CurrentPhase, active, playerDefense);
            }
            return;
        }

        float patternCooldown = encounter.PatternCooldownSeconds > 0f
            ? encounter.PatternCooldownSeconds
            : _bossScreamCooldownSeconds;
        string? attack = phases.TickPattern(dt, engaged, patternCooldown);
        if (attack is null)
            return;

        if (attack == BossEncounterProfile.MistPulseAttackId && encounter.MistPulse is { } mist)
        {
            FireMistPulse(boss, mist, phases.CurrentPhase, playerDefense);
            return;
        }

        float invAgg = 1f / MathF.Max(1f, phases.CurrentPhase.AggressionMultiplier);
        float? windup = attack switch
        {
            BossEncounterProfile.ThornBurstAttackId when encounter.ThornBurst is { } t => t.WindupSeconds * invAgg,
            BossEncounterProfile.ShadowLungeAttackId when encounter.ShadowLunge is { } l => l.WindupSeconds * invAgg,
            BossEncounterProfile.FearBlinkAttackId when encounter.FearBlink is { } b => b.WindupSeconds * invAgg,
            BossEncounterProfile.DeadLightsOrbsAttackId when encounter.DeadLightsOrbs is { } o => o.WindupSeconds * invAgg,
            BossEncounterProfile.DeadLightsBeamAttackId when encounter.DeadLightsBeam is { } bm => bm.WindupSeconds * invAgg,
            _ => null,
        };
        if (windup is not { } w)
            return;

        Vector3 toPlayer = PlayerActor.Position - boss.Actor.Position;
        toPlayer.Y = 0f;
        boss.BossSpecialDirection = toPlayer.LengthSquared() > 1e-4f
            ? Vector3.Normalize(toPlayer)
            : boss.Actor.Forward;
        boss.Actor.YawRadians = MathF.Atan2(boss.BossSpecialDirection.X, boss.BossSpecialDirection.Z);
        boss.ActiveBossSpecialId = attack;
        boss.BossSpecialWindupDurationSeconds = w;
        boss.BossSpecialWindupRemainingSeconds = w;
    }

    private void ExecuteBossSpecial(
        EnemyUnit boss,
        BossEncounterProfile encounter,
        BossPhaseDefinition phase,
        string? attack,
        float playerDefense)
    {
        switch (attack)
        {
            case BossEncounterProfile.ThornBurstAttackId when encounter.ThornBurst is { } thorn:
                FireThornBurst(boss, thorn, phase, playerDefense);
                break;
            case BossEncounterProfile.ShadowLungeAttackId when encounter.ShadowLunge is { } lunge:
                BeginBossShadowLunge(boss, lunge, phase);
                break;
            case BossEncounterProfile.FearBlinkAttackId when encounter.FearBlink is { } blink:
                FireFearBlink(boss, blink, phase, playerDefense);
                break;
            case BossEncounterProfile.DeadLightsOrbsAttackId when encounter.DeadLightsOrbs is { } orbs:
                FireDeadLightsOrbs(boss, orbs, phase);
                break;
            case BossEncounterProfile.DeadLightsBeamAttackId when encounter.DeadLightsBeam is { } beam:
                FireDeadLightsBeam(boss, beam, phase, playerDefense);
                break;
        }
    }

    private void BeginBossShadowLunge(EnemyUnit boss, ShadowLungeProfile lunge, BossPhaseDefinition phase)
    {
        Vector3 dir = boss.BossSpecialDirection.LengthSquared() > 1e-4f
            ? Vector3.Normalize(boss.BossSpecialDirection)
            : boss.Actor.Forward;
        boss.Actor.YawRadians = MathF.Atan2(dir.X, dir.Z);
        boss.BossLungeRemainingSeconds = lunge.DashDurationSeconds;
        boss.BossLungeVelocity = dir * (lunge.DashDistanceMeters / MathF.Max(0.05f, lunge.DashDurationSeconds));
        boss.BossLungeHitApplied = false;
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, BossEncounterProfile.ShadowLungeAttackId, boss.Actor.Position));
    }

    private void UpdateBossShadowLunge(EnemyUnit boss, BossEncounterProfile encounter, float dt, float playerDefense)
    {
        float step = MathF.Min(dt, boss.BossLungeRemainingSeconds);
        boss.BossLungeRemainingSeconds = MathF.Max(0f, boss.BossLungeRemainingSeconds - dt);
        Vector3 desired = boss.Actor.Position + boss.BossLungeVelocity * step;
        Vector3 moved = KinematicController.ResolveGroundMovement(
            boss.Actor.Position, desired, boss.Actor.RadiusMeters, _terrain, _spatial, _wading);
        boss.Actor.Position = moved;
        EmitBossPoisonTrail(boss, encounter, moved);

        if (!boss.BossLungeHitApplied &&
            encounter.ShadowLunge is { } lunge &&
            PlayerActor.Health is { IsAlive: true } &&
            HorizontalDistance(moved, PlayerActor.Position) <= lunge.HitRadiusMeters + PlayerActor.RadiusMeters)
        {
            boss.BossLungeHitApplied = true;
            Vector3 pushDir = boss.BossLungeVelocity.LengthSquared() > 1e-4f
                ? Vector3.Normalize(boss.BossLungeVelocity)
                : Vector3.UnitZ;
            var request = new DamageRequest(
                boss.Actor.Id, PlayerActor.Id, null,
                boss.Definition.AttackDamage * lunge.DamageMultiplier,
                PlayerActor.Position, pushDir * lunge.PushMeters);
            Combat.Resolve(in request, Session.SimulatedSeconds, Difficulty, 0f, playerDefense);
        }
    }

    private void FireFearBlink(EnemyUnit boss, FearBlinkProfile blink, BossPhaseDefinition phase, float playerDefense)
    {
        Vector3 from = boss.Actor.Position;
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, BossEncounterProfile.FearBlinkAttackId, from));

        Vector3 behindDir = -PlayerActor.Forward;
        behindDir.Y = 0f;
        if (behindDir.LengthSquared() <= 1e-4f)
            behindDir = -boss.BossSpecialDirection;
        behindDir = Vector3.Normalize(behindDir);

        Vector3 desired = PlayerActor.Position + behindDir * blink.BlinkBehindDistanceMeters;
        Vector3 landing = KinematicController.ResolveGroundMovement(
            PlayerActor.Position, desired, boss.Actor.RadiusMeters, _terrain, _spatial, _wading);
        boss.Actor.Position = landing;
        Vector3 toPlayer = PlayerActor.Position - landing;
        toPlayer.Y = 0f;
        if (toPlayer.LengthSquared() > 1e-4f)
            boss.Actor.YawRadians = MathF.Atan2(toPlayer.X, toPlayer.Z);

        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, BossEncounterProfile.FearBlinkAttackId, landing));

        if (PlayerActor.Health is { IsAlive: true } &&
            HorizontalDistance(landing, PlayerActor.Position) <= blink.PulseRadiusMeters)
        {
            Vector3 away = PlayerActor.Position - landing;
            away.Y = 0f;
            Vector3 push = away.LengthSquared() > 0.0025f ? Vector3.Normalize(away) * blink.PushMeters : Vector3.Zero;
            var request = new DamageRequest(
                boss.Actor.Id, PlayerActor.Id, null,
                boss.Definition.AttackDamage * blink.DamageMultiplier,
                PlayerActor.Position, push);
            Combat.Resolve(in request, Session.SimulatedSeconds, Difficulty, 0f, playerDefense);
        }
    }

    private void FireDeadLightsOrbs(EnemyUnit boss, DeadLightsOrbsProfile orbs, BossPhaseDefinition phase)
    {
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, BossEncounterProfile.DeadLightsOrbsAttackId, boss.Actor.Position));
        Vector3 toPlayer = PlayerActor.Position - boss.Actor.Position;
        toPlayer.Y = 0f;
        float baseAngle = toPlayer.LengthSquared() > 1e-4f
            ? MathF.Atan2(toPlayer.Z, toPlayer.X)
            : 0f;
        float step = MathF.Tau / Math.Max(1, orbs.OrbCount);
        for (int i = 0; i < orbs.OrbCount; i++)
        {
            float angle = baseAngle + i * step;
            var dir = new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle));
            Projectiles.Add(new EnemyProjectile(
                boss.Actor.Id,
                PlayerActor.Id,
                boss.Actor.Position + dir * MistBoltMuzzleForwardMeters + Vector3.Up * (MistBoltMuzzleHeightMeters + 0.5f),
                dir * orbs.OrbSpeedMetersPerSecond,
                boss.Definition.AttackDamage * orbs.DamageMultiplier,
                orbs.OrbRangeMeters,
                isMistBolt: true));
        }
    }

    private void FireDeadLightsBeam(EnemyUnit boss, DeadLightsBeamProfile beam, BossPhaseDefinition phase, float playerDefense)
    {
        Vector3 dir = boss.BossSpecialDirection.LengthSquared() > 1e-4f
            ? Vector3.Normalize(boss.BossSpecialDirection)
            : boss.Actor.Forward;
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, BossEncounterProfile.DeadLightsBeamAttackId,
            boss.Actor.Position + dir * MathF.Min(beam.RangeMeters * 0.35f, 3.2f)));

        if (PlayerActor.Health is not { IsAlive: true })
            return;

        Vector3 rel = PlayerActor.Position - boss.Actor.Position;
        rel.Y = 0f;
        float along = Vector3.Dot(rel, dir);
        if (along < -0.5f || along > beam.RangeMeters)
            return;
        Vector3 perp = rel - dir * along;
        if (perp.Length() > beam.WidthMeters * 0.5f + PlayerActor.RadiusMeters)
            return;

        var request = new DamageRequest(
            boss.Actor.Id, PlayerActor.Id, null,
            boss.Definition.AttackDamage * beam.DamageMultiplier,
            PlayerActor.Position, dir * beam.PushMeters);
        Combat.Resolve(in request, Session.SimulatedSeconds, Difficulty, 0f, playerDefense);
    }

    private void EmitBossPoisonTrail(EnemyUnit boss, BossEncounterProfile encounter, Vector3 to)
    {
        if (encounter.PoisonTrail is not { } trail || boss.BossPhases?.CurrentPhase.Stage != "2A")
        {
            boss.LastPoisonTrailPosition = to;
            boss.PoisonTrailDistanceMeters = 0f;
            return;
        }

        Vector3 delta = to - boss.LastPoisonTrailPosition;
        delta.Y = 0f;
        float remaining = delta.Length();
        if (remaining < 1e-4f)
            return;
        Vector3 direction = delta / remaining;
        while (remaining + boss.PoisonTrailDistanceMeters >= trail.EmitSpacingMeters)
        {
            float step = trail.EmitSpacingMeters - boss.PoisonTrailDistanceMeters;
            boss.LastPoisonTrailPosition = PlaceOnGround(
                boss.LastPoisonTrailPosition.X + direction.X * step,
                boss.LastPoisonTrailPosition.Z + direction.Z * step);
            _bossPoisonTrailPatches.Add(new BossPoisonTrailPatch(
                boss.Actor.Id,
                boss.LastPoisonTrailPosition,
                trail.PatchRadiusMeters,
                trail.PatchLifetimeSeconds));
            remaining -= step;
            boss.PoisonTrailDistanceMeters = 0f;
        }
        boss.PoisonTrailDistanceMeters += MathF.Max(0f, remaining);
        boss.LastPoisonTrailPosition = to;
    }

    private void TickBossPoisonTrailPatches(float dt)
    {
        for (int i = _bossPoisonTrailPatches.Count - 1; i >= 0; i--)
        {
            var patch = _bossPoisonTrailPatches[i];
            patch.RemainingSeconds -= dt;
            if (patch.RemainingSeconds <= 0f || Actors.TryGet(patch.SourceActorId) is null)
                _bossPoisonTrailPatches.RemoveAt(i);
        }
    }

    private void ApplyBossPoisonTrailContacts()
    {
        if (PlayerActor.Health is not { IsAlive: true } ||
            PlayerActor.StatusEffects.Has(StatusEffectKind.Poisoned))
            return;
        foreach (var patch in _bossPoisonTrailPatches)
        {
            if (HorizontalDistance(PlayerActor.Position, patch.Position) > patch.RadiusMeters + PlayerActor.RadiusMeters ||
                Actors.TryGet(patch.SourceActorId) is not { } source ||
                source.Health is not { IsAlive: true } ||
                source.EnemyDef is not { } enemy ||
                !_bossEncounters.TryGetValue(enemy.Id, out var encounter) ||
                encounter.PoisonTrail is not { } poison)
                continue;

            PlayerActor.StatusEffects.RefreshOrAdd(new ActiveStatusEffect(
                StatusEffectKind.Poisoned,
                poison.PoisonDurationSeconds,
                poison.PoisonDamagePerTick,
                enemy.Id,
                poison.PoisonTickIntervalSeconds,
                source.Id));
            break;
        }
    }

    private void FireThornBurst(EnemyUnit boss, ThornBurstProfile thorn, BossPhaseDefinition phase, float playerDefense)
    {
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, "thorn_burst", boss.Actor.Position));
        if (HorizontalDistance(boss.Actor.Position, PlayerActor.Position) > thorn.RadiusMeters ||
            PlayerActor.Health is not { IsAlive: true })
            return;

        Vector3 away = PlayerActor.Position - boss.Actor.Position;
        away.Y = 0f;
        Vector3 push = away.LengthSquared() > 0.0025f ? Vector3.Normalize(away) * thorn.PushMeters : Vector3.Zero;
        var request = new DamageRequest(
            boss.Actor.Id, PlayerActor.Id, null,
            boss.Definition.AttackDamage * thorn.DamageMultiplier,
            PlayerActor.Position, push);
        Combat.Resolve(in request, Session.SimulatedSeconds, Difficulty, 0f, playerDefense);
    }

    /// <summary>
    /// V56: how much the Lanterna de Copaíba shining on a boss standing at <paramref name="bossPosition"/> brings its
    /// phase changes forward (<c>light_phase_lead_ratio</c>), or 0 outside the light.
    /// </summary>
    private float BossLightLead(BossEncounterProfile encounter, Vector3 bossPosition, float lanternRadius) =>
        encounter.ReactsToLight && IsInsideCarriedLight(bossPosition, lanternRadius) ? encounter.LightPhaseLeadRatio : 0f;

    private void OnBossPhaseEntered(EnemyUnit boss, BossPhaseDefinition phase)
    {
        float invAgg = 1f / MathF.Max(1f, phase.AggressionMultiplier);
        boss.Brain.Context.AttackWindupSeconds = boss.Profile.WindupSeconds * invAgg;
        boss.Brain.Context.RecoverSeconds = boss.Profile.RecoverSeconds * invAgg;
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, phase.Name, boss.Actor.Position));

        if (phase.ToastKey is { } toastKey)
            ShowToast(_text.Get(toastKey), 4.2f);

        // Phases are entered once (forward only), so each phase's reinforcements arrive exactly once; they are
        // tracked per boss so a reset fight takes them away (V13). The catalog validated the add id at load.
        if (phase.Adds is { } adds)
        {
            var addDef = _data.Enemies[adds.EnemyId];
            if (!_bossAdds.TryGetValue(boss.Actor.Id, out var summoned))
                _bossAdds[boss.Actor.Id] = summoned = new List<ActorId>(adds.Count);
            for (int k = 0; k < adds.Count; k++)
            {
                float offsetX = adds.Count == 1 ? 0f : MathHelper.Lerp(-adds.SpreadMeters, adds.SpreadMeters, k / (float)(adds.Count - 1));
                var add = SpawnEnemy(addDef, PlaceOnGround(boss.Actor.Position.X + offsetX, boss.Actor.Position.Z + adds.OffsetZMeters),
                    adds.PatrolRadiusMeters);
                summoned.Add(add.Actor.Id);
            }
        }
    }

    /// <summary>The <c>mist_pulse</c> special: radial cold-mist scream plus a fan of spectral mist bolts.</summary>
    private void FireMistPulse(EnemyUnit boss, MistPulseProfile mist, BossPhaseDefinition phase, float playerDefense)
    {
        _events.Publish(new BossPhaseChanged(boss.Definition.Id, phase.PhaseIndex, "scream", boss.Actor.Position));
        float dist = HorizontalDistance(boss.Actor.Position, PlayerActor.Position);
        if (dist <= _bossScreamRadiusMeters)
        {
            Vector3 away = PlayerActor.Position - boss.Actor.Position;
            away.Y = 0f;
            var push = away.LengthSquared() > 0.0025f ? Vector3.Normalize(away) * mist.PushMeters : Vector3.Zero;
            var req = new DamageRequest(boss.Actor.Id, PlayerActor.Id, null, boss.Definition.AttackDamage * mist.DamageMult,
                PlayerActor.Position, push);
            Combat.Resolve(in req, Session.SimulatedSeconds, Difficulty, 0f, playerDefense);
        }

        Vector3 toPlayer = PlayerActor.Position - boss.Actor.Position;
        toPlayer.Y = 0f;
        Vector3 fwd = toPlayer.LengthSquared() > 1e-4f ? Vector3.Normalize(toPlayer) : boss.Actor.Forward;
        int bolts = phase.MistBolts;
        for (int b = 0; b < bolts; b++)
        {
            float offsetAngle = (b - (bolts - 1) * 0.5f) * mist.BoltSpreadRadians;
            float cos = MathF.Cos(offsetAngle), sin = MathF.Sin(offsetAngle);
            var boltDir = new Vector3(fwd.X * cos - fwd.Z * sin, 0f, fwd.X * sin + fwd.Z * cos);
            Projectiles.Add(new EnemyProjectile(
                boss.Actor.Id,
                PlayerActor.Id,
                boss.Actor.Position + boltDir * MistBoltMuzzleForwardMeters + Vector3.Up * MistBoltMuzzleHeightMeters,
                boltDir * (_enemyProjectileSpeedMps * mist.BoltSpeedMult),
                boss.Definition.AttackDamage * mist.BoltDamageMult,
                mist.BoltRangeMeters,
                isMistBolt: true));
        }
    }

    private void SpawnEnemyProjectile(EnemyUnit unit, float damage)
    {
        Actor target = unit.Brain.Context.Target ?? PlayerActor;
        Vector3 toTarget = target.Position - unit.Actor.Position;
        toTarget.Y = 0f;
        Vector3 dir = toTarget.LengthSquared() > 1e-4f ? Vector3.Normalize(toTarget) : unit.Actor.Forward;
        Vector3 origin = unit.Actor.Position + dir * ProjectileMuzzleForwardMeters + Vector3.Up * EnemyBodyHeightMeters;
        Projectiles.Add(new EnemyProjectile(
            unit.Actor.Id,
            target.Id,
            origin,
            dir * _enemyProjectileSpeedMps,
            damage,
            EnemyAttackGeometry.ProjectileRangeMeters(unit.Profile, _aiTuning),
            isToxicSap: string.Equals(unit.Definition.Id, "timbo_spitter", StringComparison.Ordinal)));
    }

    private void UpdateProjectiles(float dt, float playerDefense)
    {
        for (int i = Projectiles.Count - 1; i >= 0; i--)
        {
            var proj = Projectiles[i];
            Vector3 from = proj.Position;
            float speed = proj.Velocity.Length();
            if (speed <= 1e-5f)
            {
                Projectiles.RemoveAt(i);
                continue;
            }

            float distance = MathF.Min(speed * dt, proj.RemainingRangeMeters);
            Vector3 next = from + proj.Velocity * (distance / speed);
            next.Y = _terrain.GetHeight(next.X, next.Z) + EnemyBodyHeightMeters;
            bool hitBlocker = GridRaycaster.TryGetFirstHit(_spatial, from, next, out float blockerT);

            Actor? target = Actors.TryGet(proj.TargetId);
            if (target?.Health is { IsAlive: true } &&
                PlayerProjectileMath.SegmentIntersectsCircleXZ(from, next, target.Position,
                    target.RadiusMeters + _enemyProjectileHitRadiusMeters, out float targetT) &&
                (!hitBlocker || targetT < blockerT))
            {
                var impact = Vector3.Lerp(from, next, targetT);
                Vector3 push = new Vector3(proj.Velocity.X, 0f, proj.Velocity.Z) / speed * _enemyAttackKnockbackMeters;
                var req = new DamageRequest(proj.SourceId, target.Id, null, proj.Damage, impact, push);
                Combat.Resolve(in req, Session.SimulatedSeconds, Difficulty, 0f, target == PlayerActor ? playerDefense : 0f);
                Projectiles.RemoveAt(i);
                continue;
            }

            proj.RemainingRangeMeters -= distance;
            if (hitBlocker || proj.RemainingRangeMeters <= 0f)
                Projectiles.RemoveAt(i);
            else
                proj.Position = next;
        }
    }
}
